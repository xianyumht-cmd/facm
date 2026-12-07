using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;
using Microsoft.Win32;

namespace FACM.Services
{
    internal sealed class LeagueClientIncident
    {
        internal string Kind, App, Version, ExceptionCode, Module, WerType;
        internal DateTime ObservedUtc;
        internal bool Launcher;
        // Identity for local recovery only; deliberately absent from ExportLine.
        internal int FaultingProcessId;
        internal long FaultingProcessStartedUtcTicks;

        internal string ExportLine() => "Event=" + Kind + ";Utc=" + ObservedUtc.ToString("O", CultureInfo.InvariantCulture) +
            ";App=" + App + (Launcher ? ";Scope=riot_launcher" : "") + ";Version=" + Version +
            ";Exception=" + (ExceptionCode ?? "unknown") + ";Module=" + Module +
            (WerType == null ? string.Empty : ";ReportType=" + WerType);
    }

    internal sealed class LeagueClientIncidentScan
    {
        internal readonly List<LeagueClientIncident> Incidents = new List<LeagueClientIncident>();
        internal string State;
        internal int Scanned;
    }

    // Raw events, paths, process arguments and dump memory remain inside the collector.
    internal static class LeagueClientDiagnosticEvidence
    {
        private static readonly string[] ProcessNames = { "LeagueClient", "LeagueClientUx", "LeagueClientUxRender" };
        private const int EventLimit = 128, ResultLimit = 24, DumpScanLimit = 128, ProcessLimit = 32;
        internal const int RecentIncidentMinutes = 15;
        private const int DumpStreamLimit = 128;
        private const string WerLocalDumpsKey = @"SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps";
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        internal static string Capture(DateTime utcNow)
        {
            var output = new StringBuilder();
            output.AppendLine("LeagueClientEvidenceSchema=4");
            output.AppendLine("CapturedUtc=" + utcNow.ToString("O", Invariant));
            var desktop = ReadDesktopSession();
            output.AppendLine("LeagueProcessScope=current_windows_session");
            output.AppendLine("LeagueEventScope=windows_application_log_unattributed");
            AppendProcesses(output, desktop);
            LeagueClientCpuSample.Append(output, ProcessNames, ProcessLimit, desktop);
            var incidents = AppendEvents(output, utcNow);
            try
            {
                var sources = ResolveDumpSources(output, out var incompleteConfig);
                AppendDumps(output, sources, utcNow, incompleteConfig, incidents);
            }
            catch (Exception error) { output.AppendLine("DumpScan=unavailable_" + error.GetType().Name); }
            return output.ToString();
        }

        internal static int? ReadDesktopSession()
        {
            try
            {
                using (var host = Process.GetCurrentProcess())
                    return host.SessionId;
            }
            catch (Exception) { return null; }
        }

        internal static int? ReadProcessSession(Process process)
        {
            try { return process.SessionId; }
            catch (Exception) { return null; }
        }

        internal static List<T> SelectDesktopProcesses<T>(IEnumerable<T> processes, int? desktop,
            Func<T, int?> readSession, out bool complete)
        {
            var selected = new List<T>();
            complete = desktop.HasValue;
            if (!desktop.HasValue) return selected;
            foreach (var process in processes)
            {
                var session = readSession(process);
                if (session == desktop) selected.Add(process);
                else if (!session.HasValue) complete = false;
            }
            return selected;
        }

        private static void AppendProcesses(StringBuilder output, int? desktop)
        {
            var verifiedComponents = new List<long>();
            foreach (var name in ProcessNames)
            {
                Process[] processes = null;
                try
                {
                    processes = Process.GetProcessesByName(name);
                    var scoped = SelectDesktopProcesses(processes, desktop, ReadProcessSession, out var complete);
                    output.AppendLine("ProcessGroup=" + name + ";Count=" + scoped.Count.ToString(Invariant) +
                        ";ScopeState=" + (complete ? "complete" : desktop.HasValue ? "partial" : "unavailable"));
                    var privateSamples = new List<long>();
                    var count = 0;
                    foreach (var process in scoped)
                    {
                        if (count++ >= ProcessLimit) { output.AppendLine("ProcessMetrics=limited"); break; }
                        try
                        {
                            var privateBytes = process.PrivateMemorySize64;
                            if (!process.HasExited) privateSamples.Add(privateBytes);
                            output.AppendLine("Process=" + name +
                                ";WorkingSetBytes=" + process.WorkingSet64.ToString(Invariant) +
                                ";PeakWorkingSetBytes=" + process.PeakWorkingSet64.ToString(Invariant) +
                                ";PrivateBytes=" + privateBytes.ToString(Invariant) +
                                ";TotalCpuMs=" + ((long)process.TotalProcessorTime.TotalMilliseconds).ToString(Invariant) +
                                ";UptimeMs=" + Math.Max(0L, (long)(DateTime.UtcNow - process.StartTime.ToUniversalTime()).TotalMilliseconds).ToString(Invariant) +
                                ";Threads=" + process.Threads.Count.ToString(Invariant) +
                                ";Handles=" + process.HandleCount.ToString(Invariant));
                        }
                        catch (Exception error) { output.AppendLine("Process=" + name + ";Metrics=unavailable_" + error.GetType().Name); }
                    }
                    var privateTotal = VerifiedPrivateBytes(privateSamples, scoped.Count, complete);
                    if (privateTotal.HasValue) verifiedComponents.Add(privateTotal.Value);
                    output.AppendLine("ProcessMemoryGroup=" + name + ";PrivateBytesTotal=" +
                        (privateTotal?.ToString(Invariant) ?? "unknown") +
                        ";PrivateSamples=" + privateSamples.Count.ToString(Invariant));
                }
                catch (Exception error) { output.AppendLine("ProcessGroup=" + name + ";State=unavailable_" + error.GetType().Name); }
                finally { if (processes != null) foreach (var process in processes) process.Dispose(); }
            }
            AppendClientPrivateBytes(output, verifiedComponents);
        }

        private static void AppendClientPrivateBytes(StringBuilder output, IReadOnlyList<long> componentTotals)
        {
            // The total includes the three lobby client components, not the game renderer, GGman, or shared RAM.
            var total = VerifiedPrivateBytes(componentTotals, ProcessNames.Length, true);
            output.AppendLine("LeagueLobbyPrivateBytesTotal=" + (total?.ToString(Invariant) ?? "unknown") +
                ";VerifiedComponents=" + componentTotals.Count.ToString(Invariant) + "/" + ProcessNames.Length.ToString(Invariant));
        }

        // Private bytes are per-process committed memory, not a sum of shared resident pages.
        private static long? VerifiedPrivateBytes(IReadOnlyList<long> samples, int expected, bool complete)
        {
            if (!complete || samples.Count != expected) return null;
            long total = 0;
            foreach (var value in samples)
            {
                if (value < 0 || value > long.MaxValue - total) return null;
                total += value;
            }
            return total;
        }

        private static LeagueClientIncidentScan AppendEvents(StringBuilder output, DateTime utcNow)
        {
            var scan = ScanEvents(utcNow, 7 * 24 * 60, true, CancellationToken.None);
            foreach (var item in scan.Incidents) output.AppendLine(item.ExportLine());
            output.AppendLine("EventScan=" + scan.State);
            output.AppendLine("EventScanned=" + scan.Scanned.ToString(Invariant) + ";EventIncluded=" + scan.Incidents.Count.ToString(Invariant));
            return scan;
        }

        internal static LeagueClientIncidentScan ReadRecentIncidents(DateTime utcNow, CancellationToken token) =>
            ScanEvents(utcNow, RecentIncidentMinutes, false, token);

        private static LeagueClientIncidentScan ScanEvents(DateTime utcNow, int minutes, bool exporting, CancellationToken token)
        {
            var scan = new LeagueClientIncidentScan { State = "limited" };
            var earliest = utcNow.AddMinutes(-minutes);
            var latest = exporting ? utcNow.AddMinutes(1) : utcNow;
            try
            {
                token.ThrowIfCancellationRequested();
                var query = "*[System[TimeCreated[timediff(@SystemTime) <= " + (minutes * 60000L).ToString(Invariant) + "] and " +
                    "((Provider[@Name='Application Error'] and EventID=1000) or (Provider[@Name='Application Hang'] and EventID=1002)" +
                    " or (Provider[@Name='Windows Error Reporting'] and EventID=1001))]]";
                var watch = Stopwatch.StartNew();
                using (var reader = new EventLogReader(new EventLogQuery("Application", PathType.LogName, query) { ReverseDirection = true }))
                {
                    while (scan.Scanned < EventLimit && scan.Incidents.Count < ResultLimit && watch.ElapsedMilliseconds < 1500)
                    {
                        token.ThrowIfCancellationRequested();
                        using (var record = reader.ReadEvent(TimeSpan.FromMilliseconds(200)))
                        {
                            token.ThrowIfCancellationRequested();
                            if (record == null) { scan.State = "complete"; break; }
                            scan.Scanned++;
                            var time = record.TimeCreated?.ToUniversalTime();
                            if (!time.HasValue || time.Value > latest || time.Value < earliest) continue;
                            var item = ParseEvent(record.ProviderName, record.Id, record.ToXml(), time.Value);
                            if (item != null && (exporting || !item.Launcher)) scan.Incidents.Add(item);
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception error) { scan.State = "unavailable_" + error.GetType().Name; }
            token.ThrowIfCancellationRequested();
            return scan;
        }

        internal static string ProjectEvent(string provider, int id, string xml, DateTime utc) =>
            ParseEvent(provider, id, xml, utc)?.ExportLine();

        internal static LeagueClientIncident ParseEvent(string provider, int id, string xml, DateTime utc)
        {
            var crash = provider == "Application Error" && id == 1000;
            var hang = provider == "Application Hang" && id == 1002;
            var wer = provider == "Windows Error Reporting" && id == 1001;
            if ((!crash && !hang && !wer) || string.IsNullOrEmpty(xml) || xml.Length > 65536) return null;
            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            string first = null;
            try
            {
                var doc = new XmlDocument { XmlResolver = null };
                using (var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings
                    { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 65536 }))
                    doc.Load(reader);
                var ns = new XmlNamespaceManager(doc.NameTable);
                ns.AddNamespace("e", "http://schemas.microsoft.com/win/2004/08/events/event");
                var data = doc.SelectNodes("/e:Event/e:EventData/e:Data", ns);
                if (data == null) return null;
                foreach (XmlElement node in data)
                {
                    if (first == null) first = node.InnerText;
                    var name = node.GetAttribute("Name");
                    if (name.Length == 0) continue;
                    if (fields.ContainsKey(name)) return null;
                    fields.Add(name, node.InnerText);
                }
            }
            catch (XmlException) { return null; }
            var eventName = Get(fields, "EventName");
            if (wer && eventName != "APPCRASH" && eventName != "BEX" && eventName != "BEX64" &&
                eventName != "AppHangB1" && eventName != "AppHangXProcB1") return null;
            var rawApp = wer ? Get(fields, "P1") : Get(fields, "AppName") ?? Get(fields, "ExeFileName") ?? first;
            var app = CanonicalExe(rawApp);
            var launcher = app == null;
            if (launcher) app = LeagueStartupDiagnostic.CanonicalLauncherExe(rawApp);
            if (app == null) return null;
            var version = Get(fields, wer ? "P2" : "AppVersion");
            var exception = crash ? SafeCode(Get(fields, "ExceptionCode")) : null;
            var module = crash ? KnownFaultModule(Get(fields, "ModuleName")) : "unknown";
            long faultPid = 0, faultStarted = 0;
            if (crash)
            {
                faultPid = ReadEventHex(Get(fields, "ProcessId"));
                var fileTime = ReadEventHex(Get(fields, "ProcessCreationTime"));
                if (fileTime > 0)
                {
                    try { faultStarted = DateTime.FromFileTimeUtc(fileTime).Ticks; }
                    catch (ArgumentOutOfRangeException) { }
                }
            }
            return new LeagueClientIncident
            {
                Kind = crash ? "crash" : hang ? "hang" : "wer_report", App = app, ObservedUtc = utc,
                Launcher = launcher, Version = SafeVersion(version), ExceptionCode = exception,
                Module = module, WerType = wer ? eventName : null,
                FaultingProcessId = faultPid > 0 && faultPid <= int.MaxValue ? (int)faultPid : 0,
                FaultingProcessStartedUtcTicks = faultStarted
            };
        }

        private static long ReadEventHex(string value)
        {
            if (value == null || value.Length < 3 || value.Length > 18 ||
                !value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return 0;
            return long.TryParse(value.Substring(2), NumberStyles.AllowHexSpecifier, Invariant, out var number) &&
                number > 0 ? number : 0;
        }

        private static string Get(Dictionary<string, string> fields, string key) =>
            fields.TryGetValue(key, out var value) ? value : null;

        private static string CanonicalExe(string name)
        {
            foreach (var process in ProcessNames)
                if (string.Equals(name, process + ".exe", StringComparison.OrdinalIgnoreCase)) return process + ".exe";
            return null;
        }

        internal static string KnownFaultModule(string value)
        {
            // Arbitrary module names can contain user-specific names. Keep only fixed diagnostic labels.
            foreach (var name in new[] { "ntdll.dll", "KERNELBASE.dll", "kernel32.dll", "ucrtbase.dll",
                "libcef.dll", "d3d11.dll", "dxgi.dll", "nvwgf2umx.dll", "atidxx64.dll", "amdxx64.dll",
                "LeagueClient.exe", "LeagueClientUx.exe", "LeagueClientUxRender.exe" })
                if (string.Equals(name, value, StringComparison.OrdinalIgnoreCase)) return name;
            return string.IsNullOrEmpty(value) ? "unknown" : "other";
        }

        private static string SafeVersion(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 32) return "unknown";
            foreach (var ch in value) if ((ch < '0' || ch > '9') && ch != '.') return "unknown";
            return value;
        }

        private static string SafeCode(string value)
        {
            if (value == null) return null;
            if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) value = value.Substring(2);
            if (value.Length != 8 || !uint.TryParse(value, NumberStyles.AllowHexSpecifier, Invariant, out var code)) return null;
            return "0x" + code.ToString("X8", Invariant);
        }

        internal static string DumpApp(string fileName)
        {
            foreach (var process in ProcessNames)
            {
                var prefix = process + ".exe.";
                if (!fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                    !fileName.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase)) continue;
                var digits = fileName.Length - prefix.Length - 4;
                if (digits <= 0 || digits > 10) return null;
                var pid = fileName.Substring(prefix.Length, digits);
                foreach (var ch in pid) if (ch < '0' || ch > '9') return null;
                return process + ".exe";
            }
            return null;
        }

        private sealed class DumpSource
        {
            internal string Root;
            internal bool Default;
            internal readonly HashSet<string> Apps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            internal string Kind => Default ? "default" : "wer_registry";
        }

        private static IEnumerable<DumpSource> ResolveDumpSources(StringBuilder output, out bool incomplete)
        {
            var sources = new Dictionary<string, DumpSource>(StringComparer.OrdinalIgnoreCase);
            incomplete = false;
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(local))
            {
                var fallback = LocalDumpFolder(Path.Combine(local, "CrashDumps"));
                incomplete = fallback == null;
                foreach (var name in ProcessNames) AddDumpSource(sources, fallback, name + ".exe", true);
            }
            else incomplete = true;
            var views = Environment.Is64BitOperatingSystem
                ? new[] { RegistryView.Registry64, RegistryView.Registry32 } : new[] { RegistryView.Default };
            foreach (var view in views)
            {
                try
                {
                    using (var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (var settings = hive.OpenSubKey(WerLocalDumpsKey, writable: false))
                    {
                        if (settings == null) continue;
                        string global = null;
                        try { global = DumpFolderValue(settings); }
                        catch (Exception error)
                        {
                            incomplete = true;
                            output.AppendLine("DumpConfig=global_unavailable_" + error.GetType().Name);
                        }
                        foreach (var name in ProcessNames)
                        {
                            var app = name + ".exe";
                            try
                            {
                                using (var overrideKey = settings.OpenSubKey(app, writable: false))
                                {
                                    var configured = DumpFolderValue(overrideKey) ?? global;
                                    var folder = LocalDumpFolder(configured);
                                    if (configured != null && folder == null)
                                    {
                                        incomplete = true;
                                        output.AppendLine("DumpConfig=" + app + ";State=nonlocal_or_invalid");
                                    }
                                    AddDumpSource(sources, folder, app, false);
                                }
                            }
                            catch (Exception error)
                            {
                                incomplete = true;
                                output.AppendLine("DumpConfig=" + app + ";State=unavailable_" + error.GetType().Name);
                            }
                        }
                    }
                }
                catch (Exception error)
                {
                    incomplete = true;
                    output.AppendLine("DumpConfig=unavailable_" + error.GetType().Name);
                }
            }
            return sources.Values.OrderBy(x => x.Default);
        }

        private static string DumpFolderValue(RegistryKey key)
        {
            var value = key?.GetValue("DumpFolder", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            return value == null ? null : value as string ?? string.Empty;
        }

        private static string LocalDumpFolder(string configured)
        {
            if (string.IsNullOrWhiteSpace(configured) || configured.Length > 512) return null;
            try
            {
                var expanded = Environment.ExpandEnvironmentVariables(configured.Trim());
                if (expanded.Length < 3 || expanded.Length > 512 || expanded[1] != ':' ||
                    expanded[2] != '\\' && expanded[2] != '/' || expanded.IndexOf(':', 2) >= 0 ||
                    expanded.IndexOf('%') >= 0 || !IsDriveLetter(expanded[0])) return null;
                var path = Path.GetFullPath(expanded);
                var volume = Path.GetPathRoot(path);
                var type = new DriveInfo(volume).DriveType;
                if (type != DriveType.Fixed && type != DriveType.Removable) return null;
                return path.Length == volume.Length ? path : path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        private static bool IsDriveLetter(char value)
        { return value >= 'A' && value <= 'Z' || value >= 'a' && value <= 'z'; }

        private static void AddDumpSource(Dictionary<string, DumpSource> sources, string root, string app, bool isDefault)
        {
            if (root == null) return;
            if (!sources.TryGetValue(root, out var source))
            {
                source = new DumpSource { Root = root, Default = isDefault };
                sources.Add(root, source);
            }
            source.Apps.Add(app);
        }

        private static void AppendDumps(StringBuilder output, IEnumerable<DumpSource> sources, DateTime utcNow,
            bool incompleteConfig = false, LeagueClientIncidentScan incidents = null)
        {
            var scanned = 0; var included = 0;
            var observedRoot = false;
            var incomplete = incompleteConfig;
            var watch = Stopwatch.StartNew();
            foreach (var source in sources)
            {
                if (DumpBudgetReached(scanned, included, watch)) break;
                var folderIncomplete = false;
                var beganEnumeration = false;
                try
                {
                    var ancestors = new Stack<DirectoryInfo>();
                    for (var dir = new DirectoryInfo(source.Root); dir != null; dir = dir.Parent) ancestors.Push(dir);
                    if (ancestors.Any(dir => (File.GetAttributes(dir.FullName) & FileAttributes.ReparsePoint) != 0))
                    {
                        incomplete = true;
                        output.AppendLine("DumpFolder=" + source.Kind + ";State=reparse_path_skipped");
                        continue;
                    }
                    beganEnumeration = true;
                    foreach (var app in source.Apps)
                    {
                        if (DumpBudgetReached(scanned, included, watch)) break;
                        foreach (var path in Directory.EnumerateFiles(source.Root, app + ".*.dmp", SearchOption.TopDirectoryOnly))
                        {
                            if (DumpBudgetReached(scanned, included, watch)) break;
                            scanned++;
                            if (DumpApp(Path.GetFileName(path)) != app) continue;
                            if (AppendDump(output, path, app, source.Kind, utcNow, out var unreadable, incidents)) included++;
                            folderIncomplete |= unreadable;
                            incomplete |= unreadable;
                        }
                    }
                    observedRoot = true;
                    output.AppendLine("DumpFolder=" + source.Kind + ";State=" +
                        (DumpBudgetReached(scanned, included, watch) ? "limited" : folderIncomplete ? "partial" : "complete"));
                }
                catch (IOException error) when (!beganEnumeration &&
                    (error is DirectoryNotFoundException || error is FileNotFoundException))
                {
                    observedRoot = true;
                    output.AppendLine("DumpFolder=" + source.Kind + ";State=missing");
                }
                catch (Exception error)
                {
                    incomplete = true;
                    output.AppendLine("DumpFolder=" + source.Kind + ";State=unavailable_" + error.GetType().Name);
                }
            }
            output.AppendLine("DumpScan=" + DumpScanState(observedRoot || included > 0, incomplete,
                DumpBudgetReached(scanned, included, watch)));
            output.AppendLine("DumpScanned=" + scanned.ToString(Invariant) + ";DumpIncluded=" + included.ToString(Invariant));
        }

        private static string DumpScanState(bool observed, bool incomplete, bool limited) =>
            limited ? "limited" : !observed ? "unavailable" : incomplete ? "partial" : "complete";

        private static bool DumpBudgetReached(int scanned, int included, Stopwatch watch)
        {
            return scanned >= DumpScanLimit || included >= ResultLimit || watch.ElapsedMilliseconds >= 1000;
        }

        private static bool AppendDump(StringBuilder output, string path, string app, string source, DateTime utcNow,
            out bool unreadable, LeagueClientIncidentScan incidents)
        {
            unreadable = false;
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    unreadable = true;
                    output.AppendLine("Dump=" + app + ";State=unavailable");
                    return false;
                }
                if (info.LastWriteTimeUtc < utcNow.AddDays(-7)) return false;
                if (info.LastWriteTimeUtc > utcNow.AddMinutes(1))
                {
                    // A clock correction can put a recent dump outside the trusted age window.
                    // Do not describe the folder as completely observed or read the uncertain file.
                    unreadable = true;
                    output.AppendLine("Dump=" + app + ";State=timestamp_unverified");
                    return false;
                }
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    var initialLength = stream.Length;
                    var initialWrite = info.LastWriteTimeUtc;
                    var evidence = InspectDump(stream, out var coreMetadataVerified);
                    info.Refresh();
                    if (!info.Exists || info.LastWriteTimeUtc != initialWrite || stream.Length != initialLength ||
                        (info.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        unreadable = true;
                        output.AppendLine("Dump=" + app + ";State=changed_during_read");
                        return false;
                    }
                    unreadable = !coreMetadataVerified;
                    output.AppendLine("Dump=" + app + ";Source=" + source + ";Utc=" + initialWrite.ToString("O", Invariant) +
                        ";Bytes=" + initialLength.ToString(Invariant) + ";" + evidence +
                        (coreMetadataVerified ? string.Empty : ";Metadata=partial") +
                        NearbyCrashEvidence(incidents, app, initialWrite, evidence));
                    return true;
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                unreadable = true;
                output.AppendLine("Dump=" + app + ";State=unavailable");
            }
            return false;
        }

        private static string NearbyCrashEvidence(LeagueClientIncidentScan scan, string app, DateTime dumpWrittenUtc, string evidence)
        {
            if (scan == null) return string.Empty;
            var code = evidence.Split(';').FirstOrDefault(field => field.StartsWith("Exception=0x", StringComparison.Ordinal));
            if (code == null) return ";NearbyCrash=not_comparable";
            code = code.Substring("Exception=".Length);
            // A matching time, application and exception are only corroboration, never process identity.
            var matches = scan.Incidents.Where(x => x.Kind == "crash" && !x.Launcher &&
                string.Equals(x.App, app, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(x.ExceptionCode, code, StringComparison.OrdinalIgnoreCase) &&
                (x.ObservedUtc - dumpWrittenUtc).Duration() <= TimeSpan.FromMinutes(2)).Take(2).ToArray();
            if (matches.Length > 1) return ";NearbyCrash=ambiguous";
            if (matches.Length == 0) return scan.State == "complete"
                ? ";NearbyCrash=not_observed" : ";NearbyCrash=log_coverage_incomplete";
            return ";NearbyCrash=possible_time_and_code_match;NearbyCrashUtc=" +
                matches[0].ObservedUtc.ToString("O", Invariant) +
                (scan.State == "complete" ? string.Empty : ";NearbyCrashLogCoverage=partial");
        }

        private enum DumpStreamType : uint { ThreadList = 3, ModuleList = 4, Exception = 6, SystemInfo = 7 }

        private sealed class DumpEntry
        {
            internal DumpStreamType Type;
            internal uint Rva, Bytes;
        }

        internal static string InspectSelectedDump(string rawPath, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(rawPath) || rawPath.IndexOf('%') >= 0) return null;
            var path = LocalDumpFolder(rawPath);
            if (path == null || !path.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase)) return null;
            try
            {
                var info = new FileInfo(path);
                var ancestors = new Stack<DirectoryInfo>();
                for (var folder = info.Directory; folder != null; folder = folder.Parent) ancestors.Push(folder);
                if (ancestors.Any(folder => (folder.Attributes & FileAttributes.ReparsePoint) != 0) ||
                    !info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0) return null;
                var lastWrite = info.LastWriteTimeUtc;
                var length = info.Length;
                if (length < 32 || length > 2L * 1024 * 1024 * 1024) return null;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (stream.Length != length) return null;
                    token.ThrowIfCancellationRequested();
                    var result = InspectDump(stream, out var verified);
                    token.ThrowIfCancellationRequested();
                    info.Refresh();
                    if (!info.Exists || info.Length != length || info.LastWriteTimeUtc != lastWrite ||
                        (info.Attributes & FileAttributes.ReparsePoint) != 0 ||
                        !result.StartsWith("Format=minidump;", StringComparison.Ordinal)) return null;
                    return result + (verified ? string.Empty : ";Metadata=partial");
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                error is ArgumentException || error is NotSupportedException || error is System.Security.SecurityException)
            { return null; }
        }

        internal static string InspectDump(Stream stream) => InspectDump(stream, out _);

        private static string InspectDump(Stream stream, out bool coreMetadataVerified)
        {
            coreMetadataVerified = false;
            try
            {
                using (var reader = new BinaryReader(stream, Encoding.UTF8, true))
                {
                    var size = stream.Length;
                    if (size < 32) return "Format=unknown_or_incomplete";
                    stream.Position = 0;
                    if (reader.ReadUInt32() != 0x504d444d) return "Format=unknown_or_incomplete";
                    var version = reader.ReadUInt32();
                    if ((version & 0xffff) != 0xa793) return "Format=unsupported_minidump_version";
                    var count = reader.ReadUInt32(); var directory = reader.ReadUInt32();
                    if (count > DumpStreamLimit) return "Format=minidump;Directory=limited";
                    if (directory < 32 || (long)directory + (long)count * 12 > size) return "Format=minidump;Directory=invalid";

                    var entries = new List<DumpEntry>((int)count);
                    stream.Position = directory;
                    for (var i = 0; i < count; i++)
                        entries.Add(new DumpEntry { Type = (DumpStreamType)reader.ReadUInt32(), Bytes = reader.ReadUInt32(), Rva = reader.ReadUInt32() });

                    var exception = UniqueStream(entries, DumpStreamType.Exception, 168, size, directory, count, out var exceptionPresent);
                    if (exceptionPresent && exception == null) return "Format=minidump;Exception=invalid";
                    var system = ProjectSystemArchitecture(reader, entries, directory, count, out var systemMetadataReadable);
                    if (!exceptionPresent)
                    {
                        coreMetadataVerified = systemMetadataReadable;
                        return "Format=minidump;Exception=not_present" + system;
                    }
                    if (OverlapsOtherEntry(entries, exception))
                        return "Format=minidump;Exception=invalid" + system + ";FaultModule=unverified";
                    stream.Position = (long)exception.Rva + 8;
                    var code = reader.ReadUInt32();
                    stream.Position = (long)exception.Rva + 24;
                    var address = reader.ReadUInt64();
                    coreMetadataVerified = systemMetadataReadable;
                    var result = "Format=minidump;Exception=0x" + code.ToString("X8", Invariant) + system;
                    result += ProjectFaultAccess(reader, exception, code);
                    result += ProjectFaultThread(reader, entries, exception, directory, count);

                    var modules = UniqueStream(entries, DumpStreamType.ModuleList, 4, size, directory, count, out var modulesPresent);
                    if (!modulesPresent) return result + ";FaultModule=not_present";
                    if (modules == null || OverlapsOtherEntry(entries, modules)) return result + ";FaultModule=unverified";
                    return result + ";" + ProjectFaultModule(reader, modules, address, directory, count, entries);
                }
            }
            catch (IOException) { coreMetadataVerified = false; return "Format=unavailable_or_incomplete"; }
        }

        private static DumpEntry UniqueStream(List<DumpEntry> entries, DumpStreamType type, uint minimum, long size,
            uint directory, uint streams, out bool present)
        {
            var matches = entries.Where(entry => entry.Type == type).Take(2).ToArray();
            present = matches.Length > 0;
            return matches.Length == 1 && matches[0].Bytes >= minimum &&
                ValidDumpRange(matches[0].Rva, matches[0].Bytes, size, directory, streams) ? matches[0] : null;
        }

        private static bool OverlapsOtherEntry(List<DumpEntry> entries, DumpEntry target) =>
            entries.Any(entry => !ReferenceEquals(entry, target) && entry.Bytes > 0 &&
                RangesOverlap(entry.Rva, entry.Bytes, target.Rva, target.Bytes));

        private static bool IsPayloadRange(List<DumpEntry> entries, uint rva, uint bytes, long size, uint directory,
            uint streams) => ValidDumpRange(rva, bytes, size, directory, streams) &&
                !entries.Any(entry => entry.Bytes > 0 && RangesOverlap(entry.Rva, entry.Bytes, rva, bytes));

        private static string ProjectSystemArchitecture(BinaryReader reader, List<DumpEntry> entries,
            uint directory, uint streams, out bool metadataReadable)
        {
            var info = UniqueStream(entries, DumpStreamType.SystemInfo, 56, reader.BaseStream.Length, directory, streams, out var present);
            // An optional stream may be absent. If declared but unreadable, preserve other
            // verified evidence while marking the dump metadata partial.
            metadataReadable = !present || (info != null && !OverlapsOtherEntry(entries, info));
            if (!present) return string.Empty;
            if (!metadataReadable) return ";SystemArch=unverified";
            reader.BaseStream.Position = info.Rva;
            switch (reader.ReadUInt16())
            {
                case 0: return ";SystemArch=x86";
                case 5: return ";SystemArch=arm";
                case 9: return ";SystemArch=x64";
                case 12: return ";SystemArch=arm64";
                default: return ";SystemArch=unknown";
            }
        }

        private static string ProjectFaultAccess(BinaryReader reader, DumpEntry exception, uint code)
        {
            if (code != 0xc0000005 && code != 0xc0000006) return string.Empty;
            reader.BaseStream.Position = (long)exception.Rva + 32;
            var parameters = reader.ReadUInt32();
            if (parameters == 0) return string.Empty;
            if (parameters < (code == 0xc0000006 ? 3 : 2) || parameters > 15) return ";FaultAccess=unverified";
            reader.BaseStream.Position = (long)exception.Rva + 40;
            switch (reader.ReadUInt64())
            {
                case 0: return ";FaultAccess=read";
                case 1: return ";FaultAccess=write";
                case 8: return ";FaultAccess=execute";
                default: return ";FaultAccess=unknown";
            }
        }

        private static string ProjectFaultThread(BinaryReader reader, List<DumpEntry> entries, DumpEntry exception,
            uint directory, uint streams)
        {
            const int recordBytes = 48;
            var stream = reader.BaseStream;
            var threads = UniqueStream(entries, DumpStreamType.ThreadList, 4, stream.Length, directory, streams, out var present);
            if (!present) return string.Empty;
            if (threads == null || OverlapsOtherEntry(entries, threads)) return ";FaultThread=unverified";
            stream.Position = exception.Rva;
            var id = reader.ReadUInt32();
            stream.Position = threads.Rva;
            var count = reader.ReadUInt32();
            if (id == 0 || count > 1024 || 4L + count * (long)recordBytes > threads.Bytes)
                return ";FaultThread=unverified";
            long match = -1;
            for (var i = 0; i < count; i++)
            {
                var record = (long)threads.Rva + 4L + i * recordBytes;
                stream.Position = record;
                if (reader.ReadUInt32() != id) continue;
                if (match >= 0) return ";FaultThread=ambiguous";
                match = record;
            }
            if (match < 0) return ";FaultThread=not_in_list";

            // Only descriptor lengths and file ranges are inspected. Context, stack and addresses stay private.
            var output = ";FaultThread=present";
            stream.Position = match + 32;
            var stackBytes = reader.ReadUInt32(); var stackRva = reader.ReadUInt32();
            if (stackBytes > 0)
                output += IsPayloadRange(entries, stackRva, stackBytes, stream.Length, directory, streams)
                    ? ";FaultStackBytes=" + stackBytes.ToString(Invariant) : ";FaultStack=unverified";
            stream.Position = (long)exception.Rva + 160;
            var contextBytes = reader.ReadUInt32(); var contextRva = reader.ReadUInt32();
            if (contextBytes > 0)
                output += IsPayloadRange(entries, contextRva, contextBytes, stream.Length, directory, streams) &&
                    !RangesOverlap(contextRva, contextBytes, stackRva, stackBytes)
                    ? ";FaultContext=present" : ";FaultContext=unverified";
            return output;
        }

        private static bool ValidDumpRange(uint rva, uint bytes, long size, uint directory, uint count)
        {
            return rva >= 32 && bytes > 0 && (long)rva + bytes <= size &&
                ((long)rva >= (long)directory + (long)count * 12 || (long)rva + bytes <= directory);
        }

        private static bool RangesOverlap(uint a, uint aBytes, uint b, uint bBytes) =>
            aBytes > 0 && bBytes > 0 && (long)a < (long)b + bBytes && (long)b < (long)a + aBytes;

        // MINIDUMP_MODULE_LIST contains a count and packed 108-byte MINIDUMP_MODULE records.
        // Resolve the exception address only against non-overlapping observed image ranges.
        // Never emit an absolute address, raw module path, memory contents or arbitrary module name.
        private static string ProjectFaultModule(BinaryReader reader, DumpEntry modules, ulong address, uint directory,
            uint streams, List<DumpEntry> entries)
        {
            const int moduleRecordBytes = 108;
            const int moduleLimit = 512;
            var stream = reader.BaseStream;
            if (address == 0) return "FaultModule=unverified";
            stream.Position = modules.Rva;
            var count = reader.ReadUInt32();
            if (count > moduleLimit || 4L + count * (long)moduleRecordBytes > modules.Bytes) return "FaultModule=unverified";
            uint? nameRva = null;
            ulong offset = 0;
            uint timestamp = 0, matchedImageSize = 0;
            for (var i = 0; i < count; i++)
            {
                stream.Position = (long)modules.Rva + 4L + i * moduleRecordBytes;
                var imageBase = reader.ReadUInt64();
                var imageSize = reader.ReadUInt32();
                reader.ReadUInt32(); // Checksum.
                var imageTimestamp = reader.ReadUInt32();
                var name = reader.ReadUInt32();
                if (imageBase == 0 || imageSize == 0 || address < imageBase || address - imageBase >= imageSize) continue;
                if (nameRva.HasValue) return "FaultModule=ambiguous";
                nameRva = name;
                offset = address - imageBase;
                timestamp = imageTimestamp;
                matchedImageSize = imageSize;
            }
            if (!nameRva.HasValue) return "FaultModule=not_mapped";
            if (!IsPayloadRange(entries, nameRva.Value, 4, stream.Length, directory, streams)) return "FaultModule=unverified";
            stream.Position = nameRva.Value;
            var length = reader.ReadUInt32();
            if (length == 0 || length > 2048 || (length & 1) != 0 ||
                !IsPayloadRange(entries, nameRva.Value, length + 4, stream.Length, directory, streams)) return "FaultModule=unverified";
            var data = reader.ReadBytes((int)length);
            if (data.Length != length) return "FaultModule=unverified";
            var path = Encoding.Unicode.GetString(data);
            var slash = Math.Max(path.LastIndexOf('\\'), path.LastIndexOf('/'));
            var label = KnownFaultModule(path.Substring(slash + 1));
            if (label == "other" || label == "unknown") return "FaultModule=" + label;
            return "FaultModule=" + label + ";ModuleOffset=0x" + offset.ToString("X", Invariant) +
                (timestamp == 0 ? string.Empty : ";ModuleTimestamp=0x" + timestamp.ToString("X8", Invariant) +
                    ";ModuleImageBytes=" + matchedImageSize.ToString(Invariant));
        }

        private static void ValidateModuleProjection()
        {
            using (var stream = new MemoryStream(new byte[1024]))
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                writer.Write(0x504d444du); writer.Write(0xa793u); writer.Write(2u); writer.Write(32u);
                stream.Position = 32; writer.Write(6u); writer.Write(168u); writer.Write(64u);
                writer.Write(4u); writer.Write(220u); writer.Write(256u);
                stream.Position = 72; writer.Write(0xc0000005u);
                stream.Position = 88; writer.Write(0x100010UL);
                stream.Position = 256; writer.Write(1u);
                writer.Write(0x100000UL); writer.Write(0x1000u); writer.Write(0u); writer.Write(0u); writer.Write(600u);
                stream.Position = 600;
                var path = Encoding.Unicode.GetBytes(@"C:\private\libcef.dll");
                writer.Write((uint)path.Length); writer.Write(path);
                Require(InspectDump(stream) == "Format=minidump;Exception=0xC0000005;FaultModule=libcef.dll;ModuleOffset=0x10");
                stream.Position = 600; path = Encoding.Unicode.GetBytes(@"C:\private\unknown.dll");
                writer.Write((uint)path.Length); writer.Write(path);
                Require(InspectDump(stream).EndsWith(";FaultModule=other", StringComparison.Ordinal));
                stream.Position = 256; writer.Write(2u);
                stream.Position = 368; writer.Write(0x100000UL); writer.Write(0x1000u); writer.Write(0u); writer.Write(0u); writer.Write(600u);
                Require(InspectDump(stream).EndsWith(";FaultModule=ambiguous", StringComparison.Ordinal));
                stream.Position = 256; writer.Write(uint.MaxValue);
                Require(InspectDump(stream).EndsWith(";FaultModule=unverified", StringComparison.Ordinal));
                stream.Position = 52; writer.Write(128u);
                Require(InspectDump(stream).EndsWith(";FaultModule=unverified", StringComparison.Ordinal));
            }
        }

        private static void ValidateDumpSources()
        {
            var root = Path.Combine(Path.GetTempPath(), "ggman-private-dump-fixture-" + Guid.NewGuid().ToString("N"));
            var configured = Path.Combine(root, "custom");
            var fallback = Path.Combine(root, "default");
            var now = DateTime.UtcNow;
            try
            {
                Directory.CreateDirectory(configured);
                Directory.CreateDirectory(fallback);
                File.WriteAllBytes(Path.Combine(configured, "LeagueClientUx.exe.12345.dmp"), new byte[32]);
                File.WriteAllText(Path.Combine(configured, "LeagueClient.exe.88888.dmp"), "private-raw-content");
                File.WriteAllText(Path.Combine(configured, "unrelated.exe.4321.dmp"), "private-unrelated-content");
                var old = Path.Combine(configured, "LeagueClientUx.exe.98765.dmp");
                File.WriteAllBytes(old, new byte[32]);
                File.SetLastWriteTimeUtc(old, now.AddDays(-8));
                File.WriteAllBytes(Path.Combine(fallback, "LeagueClientUxRender.exe.54321.dmp"), new byte[32]);

                var sources = new Dictionary<string, DumpSource>(StringComparer.OrdinalIgnoreCase);
                AddDumpSource(sources, configured, "LeagueClientUx.exe", false);
                AddDumpSource(sources, configured.ToUpperInvariant(), "LeagueClientUx.exe", false);
                AddDumpSource(sources, fallback, "LeagueClientUxRender.exe", true);
                var output = new StringBuilder();
                const string exception = "Format=minidump;Exception=0xC0000005";
                var incidents = new LeagueClientIncidentScan { State = "complete" };
                incidents.Incidents.Add(new LeagueClientIncident { Kind = "hang", App = "LeagueClientUx.exe",
                    ExceptionCode = "0xC0000005", ObservedUtc = now });
                Require(NearbyCrashEvidence(incidents, "LeagueClientUx.exe", now, exception) == ";NearbyCrash=not_observed");
                incidents.Incidents.Add(new LeagueClientIncident { Kind = "crash", App = "LeagueClientUx.exe",
                    ExceptionCode = "0xC0000005", ObservedUtc = now.AddSeconds(-15) });
                Require(NearbyCrashEvidence(incidents, "LeagueClientUx.exe", now, exception)
                    .Contains("possible_time_and_code_match") &&
                    NearbyCrashEvidence(incidents, "LeagueClient.exe", now, exception) == ";NearbyCrash=not_observed" &&
                    NearbyCrashEvidence(incidents, "LeagueClientUx.exe", now.AddMinutes(3), exception) == ";NearbyCrash=not_observed");
                incidents.State = "limited";
                Require(NearbyCrashEvidence(incidents, "LeagueClientUx.exe", now, exception).Contains("LogCoverage=partial") &&
                    NearbyCrashEvidence(incidents, "LeagueClient.exe", now, exception) == ";NearbyCrash=log_coverage_incomplete");
                incidents.Incidents.Add(new LeagueClientIncident { Kind = "crash", App = "LeagueClientUx.exe",
                    ExceptionCode = "0xC0000005", ObservedUtc = now.AddSeconds(-4) });
                Require(NearbyCrashEvidence(incidents, "LeagueClientUx.exe", now, exception) == ";NearbyCrash=ambiguous" &&
                    NearbyCrashEvidence(incidents, "LeagueClientUx.exe", now, "Format=minidump;Exception=not_present") ==
                    ";NearbyCrash=not_comparable");
                AppendDumps(output, sources.Values, now);
                var summary = output.ToString();
                Require(sources.Count == 2 && summary.Contains("DumpIncluded=2") &&
                    summary.Contains("Dump=LeagueClientUx.exe;Source=wer_registry;") &&
                    summary.Contains("Dump=LeagueClientUxRender.exe;Source=default;") &&
                    summary.Contains("Format=unknown_or_incomplete;Metadata=partial") && summary.Contains("DumpScan=partial") &&
                    !summary.Contains("Dump=LeagueClient.exe;") && !summary.Contains("unrelated") &&
                    !summary.Contains("private-") && !summary.Contains("12345.dmp") && !summary.Contains("54321.dmp"));
                output.Clear();
                AppendDumps(output, sources.Values, now, incompleteConfig: true);
                Require(output.ToString().Contains("DumpScan=partial") && output.ToString().Contains("DumpIncluded=2"));
                output.Clear();
                AppendDumps(output, Array.Empty<DumpSource>(), now, incompleteConfig: true);
                Require(output.ToString().Contains("DumpScan=unavailable"));
                using (new FileStream(Path.Combine(configured, "LeagueClientUx.exe.12345.dmp"), FileMode.Open,
                    FileAccess.Read, FileShare.None))
                {
                    output.Clear();
                    AppendDumps(output, sources.Values, now);
                    Require(output.ToString().Contains("DumpFolder=wer_registry;State=partial") &&
                        output.ToString().Contains("DumpScan=partial") && output.ToString().Contains("DumpIncluded=1"));
                }
                output.Clear();
                var valid = Path.Combine(root, "valid");
                Directory.CreateDirectory(valid);
                using (var writer = new BinaryWriter(File.Create(Path.Combine(valid, "LeagueClientUx.exe.1.dmp"))))
                {
                    writer.Write(0x504d444du); writer.Write(0xa793u);
                    writer.Write(0u); writer.Write(32u); writer.Write(new byte[16]);
                }
                var validSources = new Dictionary<string, DumpSource>(StringComparer.OrdinalIgnoreCase);
                AddDumpSource(validSources, valid, "LeagueClientUx.exe", true);
                AppendDumps(output, validSources.Values, now);
                Require(output.ToString().Contains("Exception=not_present") &&
                    output.ToString().Contains("DumpScan=complete") && !output.ToString().Contains("Metadata=partial"));
                var second = Path.Combine(valid, "LeagueClientUx.exe.3.dmp");
                using (var stream = File.Create(second))
                using (var writer = new BinaryWriter(stream))
                {
                    stream.SetLength(256);
                    writer.Write(0x504d444du); writer.Write(0xa793u);
                    writer.Write(2u); writer.Write(32u); stream.Position = 32;
                    writer.Write(6u); writer.Write(168u); writer.Write(64u);
                    writer.Write(7u); writer.Write(56u); writer.Write(240u); // truncated architecture stream
                    stream.Position = 72; writer.Write(0xc0000005u);
                }
                output.Clear();
                AppendDumps(output, validSources.Values, now);
                var partialSystem = output.ToString();
                Require(partialSystem.Contains("Exception=0xC0000005;SystemArch=unverified;") &&
                    partialSystem.Contains("Metadata=partial") && partialSystem.Contains("DumpScan=partial") &&
                    partialSystem.Contains("DumpIncluded=2") && !partialSystem.Contains(".3.dmp"));
                File.Delete(second);
                output.Clear();
                var absent = new Dictionary<string, DumpSource>(StringComparer.OrdinalIgnoreCase);
                AddDumpSource(absent, Path.Combine(root, "not-created"), "LeagueClientUx.exe", true);
                AppendDumps(output, absent.Values, now);
                Require(output.ToString().Contains("DumpFolder=default;State=missing") &&
                    output.ToString().Contains("DumpScan=complete") && output.ToString().Contains("DumpIncluded=0"));
                Require(DumpScanState(true, false, true) == "limited" && DumpScanState(true, false, false) == "complete");
                Require(LocalDumpFolder(@"\\server\share\dumps") == null && LocalDumpFolder(@"C:relative") == null &&
                    LocalDumpFolder(@"C:\folder:alternate") == null && LocalDumpFolder(@"\\?\C:\device") == null);
                if (Path.DirectorySeparatorChar == '\\' && new DriveInfo(Path.GetPathRoot(root)).DriveType == DriveType.Fixed)
                    Require(string.Equals(LocalDumpFolder(configured + "\\"), configured, StringComparison.OrdinalIgnoreCase));
                var future = Path.Combine(valid, "LeagueClientUx.exe.2.dmp");
                File.WriteAllText(future, "must-not-be-read");
                File.SetLastWriteTimeUtc(future, now.AddMinutes(15));
                output.Clear();
                AppendDumps(output, validSources.Values, now);
                var withFuture = output.ToString();
                Require(withFuture.Contains("Dump=LeagueClientUx.exe;State=timestamp_unverified") &&
                    withFuture.Contains("DumpScan=partial") && withFuture.Contains("DumpIncluded=1") &&
                    !withFuture.Contains("must-not-be-read") && !withFuture.Contains(".2.dmp"));
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        private static void ValidateFaultContext()
        {
            using (var stream = new MemoryStream(new byte[2048]))
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                void WriteAt(long position, params uint[] values)
                {
                    stream.Position = position;
                    foreach (var value in values) writer.Write(value);
                }

                WriteAt(0, 0x504d444d, 0xa793, 4, 32);
                WriteAt(32, 6, 168, 128, 3, 100, 320, 4, 112, 448, 7, 56, 576);
                WriteAt(128, 223344, 0, 0xc0000005, 0, 0, 0, 0x70000010, 0, 2, 0, 1, 0, 0xdeadbeef, 0);
                WriteAt(288, 256, 800);
                WriteAt(320, 2, 223344);
                WriteAt(356, 128, 640);
                WriteAt(372, 991111);
                WriteAt(448, 1, 0x70000000, 0, 0x1000, 0, 0x56123456, 1100);
                WriteAt(576, 9);
                stream.Position = 640; writer.Write(Encoding.ASCII.GetBytes("fixture-private-stack"));
                stream.Position = 800; writer.Write(Encoding.ASCII.GetBytes("fixture-private-context"));
                stream.Position = 1100;
                var file = Encoding.Unicode.GetBytes(@"C:\fixture-private-path\libcef.dll");
                writer.Write((uint)file.Length); writer.Write(file);

                var result = InspectDump(stream);
                Require(result == "Format=minidump;Exception=0xC0000005;SystemArch=x64;FaultAccess=write;" +
                    "FaultThread=present;FaultStackBytes=128;FaultContext=present;FaultModule=libcef.dll;" +
                    "ModuleOffset=0x10;ModuleTimestamp=0x56123456;ModuleImageBytes=4096");
                Require(!result.Contains("fixture-private") && !result.Contains("223344") &&
                    !result.Contains("DEADBEEF") && !result.Contains("70000010"));

                WriteAt(136, 0xc0000006);
                WriteAt(160, 3, 0, 8, 0);
                Require(InspectDump(stream).Contains("FaultAccess=execute"));
                WriteAt(160, 16);
                Require(InspectDump(stream).Contains("FaultAccess=unverified"));
                WriteAt(160, 3, 0, 7, 0);
                Require(InspectDump(stream).Contains("FaultAccess=unknown"));
                WriteAt(372, 223344);
                result = InspectDump(stream);
                Require(result.Contains("FaultThread=ambiguous") && !result.Contains("FaultStackBytes"));
                WriteAt(372, 991111);
                WriteAt(356, 128, 322);
                WriteAt(288, 256, 4096);
                result = InspectDump(stream);
                Require(result.Contains("FaultStack=unverified") && result.Contains("FaultContext=unverified") &&
                    result.Contains("FaultModule=libcef.dll"));

                WriteAt(320, uint.MaxValue);
                Require(InspectDump(stream).Contains("FaultThread=unverified"));
                WriteAt(320, 2);
                WriteAt(128, 889900);
                Require(InspectDump(stream).Contains("FaultThread=not_in_list"));
                WriteAt(8, 5);
                WriteAt(80, 7, 56, 1536);
                Require(InspectDump(stream).Contains("SystemArch=unverified"));
                WriteAt(8, 4);
                WriteAt(76, 128);
                result = InspectDump(stream);
                Require(result.Contains("Exception=invalid;SystemArch=unverified") && !result.Contains("FaultAccess=") &&
                    result.EndsWith(";FaultModule=unverified", StringComparison.Ordinal));
            }
        }

        internal static void ValidateForSmokeTest()
        {
            LeagueClientCpuSample.ValidateForSmokeTest();
            Require(VerifiedPrivateBytes(new long[] { 2048, 1024 }, 2, true) == 3072);
            Require(VerifiedPrivateBytes(Array.Empty<long>(), 0, true) == 0);
            Require(!VerifiedPrivateBytes(new long[] { 1024 }, 2, true).HasValue &&
                !VerifiedPrivateBytes(Array.Empty<long>(), 0, false).HasValue &&
                !VerifiedPrivateBytes(new long[] { long.MaxValue, 1 }, 2, true).HasValue);
            var combinedMemory = new StringBuilder();
            AppendClientPrivateBytes(combinedMemory, new long[] { 2048, 1024, 0 });
            AppendClientPrivateBytes(combinedMemory, new long[] { 2048, 1024 });
            AppendClientPrivateBytes(combinedMemory, new long[] { 0, 0, 0 });
            Require(combinedMemory.ToString() ==
                "LeagueLobbyPrivateBytesTotal=3072;VerifiedComponents=3/3" + Environment.NewLine +
                "LeagueLobbyPrivateBytesTotal=unknown;VerifiedComponents=2/3" + Environment.NewLine +
                "LeagueLobbyPrivateBytesTotal=0;VerifiedComponents=3/3" + Environment.NewLine);
            var peers = SelectDesktopProcesses(new int?[] { 4, 0, null, 7, 4 }, 4, value => value, out var complete);
            Require(!complete && peers.SequenceEqual(new int?[] { 4, 4 }));
            Require(SelectDesktopProcesses(new[] { 4, 7 }, 4, value => value, out complete).Count == 1 && complete);
            Require(SelectDesktopProcesses(new[] { 4 }, null, value => value, out complete).Count == 0 && !complete);
            ValidateModuleProjection();
            ValidateFaultContext();
            ValidateDumpSources();
            const string begin = "<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><EventData>";
            const string end = "</EventData></Event>";
            var now = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);
            var item = ProjectEvent("Application Error", 1000, begin +
                "<Data Name='AppName'>LeagueClientUxRender.exe</Data><Data Name='ExceptionCode'>c0000005</Data>" +
                "<Data Name='AppVersion'>16.23.0</Data><Data Name='AppPath'>private-path</Data>" +
                "<Data Name='ModuleName'>private-module.dll</Data>" + end, now);
            Require(item != null && item.Contains("Event=crash") && item.Contains("Exception=0xC0000005") &&
                item.Contains("Module=other") && !item.Contains("private-path") && !item.Contains("private-module"));
            Require(ProjectEvent("Application Error", 1000, begin + "<Data Name='AppName'>LeagueClientUx.exe</Data>" +
                "<Data Name='ModuleName'>libcef.dll</Data>" + end, now).Contains("Module=libcef.dll"));
            Require(ProjectEvent("Application Error", 1000, begin + "<Data Name='AppName'>other.exe</Data>" + end, now) == null);
            var launcher = ProjectEvent("Application Error", 1000, begin +
                "<Data Name='AppName'>RiotClientServices.exe</Data><Data Name='AppPath'>fixture-private</Data>" + end, now);
            Require(launcher != null && launcher.Contains("App=RiotClientServices.exe;Scope=riot_launcher") &&
                !launcher.Contains("fixture-private"));
            Require(ProjectEvent("Application Error", 1000, begin +
                "<Data Name='AppName'>RiotClientServices-other.exe</Data>" + end, now) == null);
            Require(DumpApp("RiotClientServices.exe.123.dmp") == null);
            Require(ProjectEvent("Application Hang", 1002, begin + "<Data>LeagueClient.exe</Data>" + end, now).Contains("Event=hang"));
            Require(ProjectEvent("Windows Error Reporting", 1001, begin + "<Data Name='P1'>LeagueClient.exe</Data>" +
                "<Data Name='EventName'>APPCRASH</Data><Data Name='P2'>secret</Data>" + end, now).Contains("Version=unknown"));
            Require(ProjectEvent("Application Error", 1000, "<!DOCTYPE Event [<!ENTITY x SYSTEM 'file:///secret'>]>" + begin + end, now) == null);
            Require(DumpApp("LeagueClientUx.exe.123.dmp") == "LeagueClientUx.exe" && DumpApp("LeagueClientUx.exe.private.dmp") == null &&
                DumpApp("LeagueClientUxRender.exe.123.dmp") == "LeagueClientUxRender.exe" && DumpApp("other.exe.1.dmp") == null &&
                DumpApp("LeagueClient.exe.dmp") == null && DumpApp("LeagueClient.exe..dmp") == null);
            using (var stream = new MemoryStream(new byte[256]))
            {
                using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
                {
                    writer.Write(0x504d444du); writer.Write(0xa793u); writer.Write(1u); writer.Write(32u);
                    stream.Position = 32; writer.Write(6u); writer.Write(168u); writer.Write(64u);
                    stream.Position = 72; writer.Write(0xc0000005u);
                }
                Require(InspectDump(stream) == "Format=minidump;Exception=0xC0000005;FaultModule=not_present");
                var path = Path.Combine(Path.GetTempPath(), "ggman-dump-smoke-" + Guid.NewGuid().ToString("N") + ".dmp");
                try
                {
                    File.WriteAllBytes(path, stream.ToArray());
                    Require(InspectSelectedDump(path, CancellationToken.None) ==
                        "Format=minidump;Exception=0xC0000005;FaultModule=not_present");
                    Require(InspectSelectedDump(Path.ChangeExtension(path, ".txt"), CancellationToken.None) == null);
                    var malformed = stream.ToArray();
                    Array.Clear(malformed, 0, 4);
                    File.WriteAllBytes(path, malformed);
                    Require(InspectSelectedDump(path, CancellationToken.None) == null);
                }
                finally { if (File.Exists(path)) File.Delete(path); }
                stream.Position = 40;
                using (var writer = new BinaryWriter(stream, Encoding.UTF8, true)) writer.Write(uint.MaxValue);
                Require(InspectDump(stream) == "Format=minidump;Exception=invalid");
            }
            using (var stream = new MemoryStream(new byte[8])) Require(InspectDump(stream) == "Format=unknown_or_incomplete");
        }

        private static void Require(bool condition)
        {
            if (!condition) throw new InvalidOperationException("League diagnostic evidence projection failed.");
        }
    }
}
