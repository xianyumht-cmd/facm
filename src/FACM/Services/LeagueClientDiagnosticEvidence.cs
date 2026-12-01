using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using Microsoft.Win32;

namespace FACM.Services
{
    // Explicit export only. No raw events, paths, process arguments or dump memory leave this collector.
    internal static class LeagueClientDiagnosticEvidence
    {
        private static readonly string[] ProcessNames = { "LeagueClient", "LeagueClientUx", "LeagueClientUxRender" };
        private const int EventLimit = 128, ResultLimit = 24, DumpScanLimit = 128, ProcessLimit = 32;
        private const int DumpStreamLimit = 128;
        private const string WerLocalDumpsKey = @"SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps";
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        internal static string Capture(DateTime utcNow)
        {
            var output = new StringBuilder();
            output.AppendLine("LeagueClientEvidenceSchema=3");
            output.AppendLine("CapturedUtc=" + utcNow.ToString("O", Invariant));
            AppendProcesses(output);
            LeagueClientCpuSample.Append(output, ProcessNames, ProcessLimit);
            AppendEvents(output, utcNow);
            try { AppendDumps(output, ResolveDumpSources(output), utcNow); }
            catch (Exception error) { output.AppendLine("DumpScan=unavailable_" + error.GetType().Name); }
            return output.ToString();
        }

        private static void AppendProcesses(StringBuilder output)
        {
            foreach (var name in ProcessNames)
            {
                Process[] processes = null;
                try
                {
                    processes = Process.GetProcessesByName(name);
                    output.AppendLine("ProcessGroup=" + name + ";Count=" + processes.Length.ToString(Invariant));
                    var count = 0;
                    foreach (var process in processes)
                    {
                        if (count++ >= ProcessLimit) { output.AppendLine("ProcessMetrics=limited"); break; }
                        try
                        {
                            output.AppendLine("Process=" + name +
                                ";WorkingSetBytes=" + process.WorkingSet64.ToString(Invariant) +
                                ";PeakWorkingSetBytes=" + process.PeakWorkingSet64.ToString(Invariant) +
                                ";PrivateBytes=" + process.PrivateMemorySize64.ToString(Invariant) +
                                ";TotalCpuMs=" + ((long)process.TotalProcessorTime.TotalMilliseconds).ToString(Invariant) +
                                ";UptimeMs=" + Math.Max(0L, (long)(DateTime.UtcNow - process.StartTime.ToUniversalTime()).TotalMilliseconds).ToString(Invariant) +
                                ";Threads=" + process.Threads.Count.ToString(Invariant) +
                                ";Handles=" + process.HandleCount.ToString(Invariant));
                        }
                        catch (Exception error) { output.AppendLine("Process=" + name + ";Metrics=unavailable_" + error.GetType().Name); }
                    }
                }
                catch (Exception error) { output.AppendLine("ProcessGroup=" + name + ";State=unavailable_" + error.GetType().Name); }
                finally { if (processes != null) foreach (var process in processes) process.Dispose(); }
            }
        }

        private static void AppendEvents(StringBuilder output, DateTime utcNow)
        {
            var scanned = 0; var included = 0;
            try
            {
                const string query = "*[System[TimeCreated[timediff(@SystemTime) <= 604800000] and " +
                    "((Provider[@Name='Application Error'] and EventID=1000) or " +
                    "(Provider[@Name='Application Hang'] and EventID=1002) or " +
                    "(Provider[@Name='Windows Error Reporting'] and EventID=1001))]]";
                var watch = Stopwatch.StartNew();
                using (var reader = new EventLogReader(new EventLogQuery("Application", PathType.LogName, query) { ReverseDirection = true }))
                {
                    while (scanned < EventLimit && included < ResultLimit && watch.ElapsedMilliseconds < 1500)
                    {
                        using (var record = reader.ReadEvent(TimeSpan.FromMilliseconds(200)))
                        {
                            if (record == null) { output.AppendLine("EventScan=complete"); return; }
                            scanned++;
                            var time = record.TimeCreated?.ToUniversalTime();
                            if (!time.HasValue || time.Value > utcNow.AddMinutes(1) || time.Value < utcNow.AddDays(-7)) continue;
                            var item = ProjectEvent(record.ProviderName, record.Id, record.ToXml(), time.Value);
                            if (item == null) continue;
                            output.AppendLine(item);
                            included++;
                        }
                    }
                }
                output.AppendLine("EventScan=limited");
            }
            catch (Exception error) { output.AppendLine("EventScan=unavailable_" + error.GetType().Name); }
            finally { output.AppendLine("EventScanned=" + scanned.ToString(Invariant) + ";EventIncluded=" + included.ToString(Invariant)); }
        }

        internal static string ProjectEvent(string provider, int id, string xml, DateTime utc)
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
            return "Event=" + (crash ? "crash" : hang ? "hang" : "wer_report") +
                ";Utc=" + utc.ToString("O", Invariant) + ";App=" + app + (launcher ? ";Scope=riot_launcher" : "") +
                ";Version=" + SafeVersion(version) + ";Exception=" + (exception ?? "unknown") +
                ";Module=" + module +
                (wer ? ";ReportType=" + eventName : string.Empty);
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

        private static IEnumerable<DumpSource> ResolveDumpSources(StringBuilder output)
        {
            var sources = new Dictionary<string, DumpSource>(StringComparer.OrdinalIgnoreCase);
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(local))
            {
                var fallback = LocalDumpFolder(Path.Combine(local, "CrashDumps"));
                foreach (var name in ProcessNames) AddDumpSource(sources, fallback, name + ".exe", true);
            }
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
                        catch (Exception error) { output.AppendLine("DumpConfig=global_unavailable_" + error.GetType().Name); }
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
                                        output.AppendLine("DumpConfig=" + app + ";State=nonlocal_or_invalid");
                                    AddDumpSource(sources, folder, app, false);
                                }
                            }
                            catch (Exception error) { output.AppendLine("DumpConfig=" + app + ";State=unavailable_" + error.GetType().Name); }
                        }
                    }
                }
                catch (Exception error) { output.AppendLine("DumpConfig=unavailable_" + error.GetType().Name); }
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

        private static void AppendDumps(StringBuilder output, IEnumerable<DumpSource> sources, DateTime utcNow)
        {
            var scanned = 0; var included = 0;
            var inspected = false;
            var watch = Stopwatch.StartNew();
            foreach (var source in sources)
            {
                if (DumpBudgetReached(scanned, included, watch)) break;
                inspected = true;
                try
                {
                    var ancestors = new Stack<DirectoryInfo>();
                    for (var dir = new DirectoryInfo(source.Root); dir != null; dir = dir.Parent) ancestors.Push(dir);
                    if (ancestors.Any(dir => (File.GetAttributes(dir.FullName) & FileAttributes.ReparsePoint) != 0))
                    {
                        output.AppendLine("DumpFolder=" + source.Kind + ";State=reparse_path_skipped");
                        continue;
                    }
                    foreach (var app in source.Apps)
                    {
                        if (DumpBudgetReached(scanned, included, watch)) break;
                        foreach (var path in Directory.EnumerateFiles(source.Root, app + ".*.dmp", SearchOption.TopDirectoryOnly))
                        {
                            if (DumpBudgetReached(scanned, included, watch)) break;
                            scanned++;
                            if (DumpApp(Path.GetFileName(path)) != app) continue;
                            if (AppendDump(output, path, app, source.Kind, utcNow)) included++;
                        }
                    }
                    output.AppendLine("DumpFolder=" + source.Kind + ";State=" +
                        (DumpBudgetReached(scanned, included, watch) ? "limited" : "complete"));
                }
                catch (DirectoryNotFoundException) { output.AppendLine("DumpFolder=" + source.Kind + ";State=missing"); }
                catch (FileNotFoundException) { output.AppendLine("DumpFolder=" + source.Kind + ";State=missing"); }
                catch (Exception error) { output.AppendLine("DumpFolder=" + source.Kind + ";State=unavailable_" + error.GetType().Name); }
            }
            output.AppendLine("DumpScan=" + (!inspected ? "unavailable" :
                DumpBudgetReached(scanned, included, watch) ? "limited" : "complete"));
            output.AppendLine("DumpScanned=" + scanned.ToString(Invariant) + ";DumpIncluded=" + included.ToString(Invariant));
        }

        private static bool DumpBudgetReached(int scanned, int included, Stopwatch watch)
        {
            return scanned >= DumpScanLimit || included >= ResultLimit || watch.ElapsedMilliseconds >= 1000;
        }

        private static bool AppendDump(StringBuilder output, string path, string app, string source, DateTime utcNow)
        {
            try
            {
                var info = new FileInfo(path);
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || info.LastWriteTimeUtc < utcNow.AddDays(-7) ||
                    info.LastWriteTimeUtc > utcNow.AddMinutes(1)) return false;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var initialLength = stream.Length;
                    var initialWrite = info.LastWriteTimeUtc;
                    var evidence = InspectDump(stream);
                    info.Refresh();
                    if (!info.Exists || info.LastWriteTimeUtc != initialWrite || stream.Length != initialLength ||
                        (info.Attributes & FileAttributes.ReparsePoint) != 0)
                    { output.AppendLine("Dump=" + app + ";State=changed_during_read"); return false; }
                    output.AppendLine("Dump=" + app + ";Source=" + source + ";Utc=" + initialWrite.ToString("O", Invariant) +
                        ";Bytes=" + initialLength.ToString(Invariant) + ";" + evidence);
                    return true;
                }
            }
            catch (IOException) { output.AppendLine("Dump=" + app + ";State=unavailable"); }
            catch (UnauthorizedAccessException) { output.AppendLine("Dump=" + app + ";State=unavailable"); }
            return false;
        }

        // MINIDUMP_HEADER (32 bytes), directory entries (12 bytes), and the
        // exception code at offset 8 of MINIDUMP_EXCEPTION_STREAM only.
        internal static string InspectDump(Stream stream)
        {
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
                    uint? exceptionRva = null, exceptionBytes = null;
                    uint? moduleRva = null, moduleBytes = null;
                    var modulesAmbiguous = false;
                    for (var i = 0; i < count; i++)
                    {
                        stream.Position = (long)directory + i * 12L;
                        var type = reader.ReadUInt32(); var bytes = reader.ReadUInt32(); var rva = reader.ReadUInt32();
                        if (type == 4)
                        {
                            if (moduleRva.HasValue || !ValidDumpRange(rva, bytes, size, directory, count))
                                modulesAmbiguous = true;
                            else { moduleRva = rva; moduleBytes = bytes; }
                        }
                        if (type != 6) continue;
                        if (exceptionRva.HasValue || bytes < 168 || !ValidDumpRange(rva, bytes, size, directory, count))
                            return "Format=minidump;Exception=invalid";
                        exceptionRva = rva; exceptionBytes = bytes;
                    }
                    if (!exceptionRva.HasValue) return "Format=minidump;Exception=not_present";
                    stream.Position = (long)exceptionRva.Value + 8;
                    var code = reader.ReadUInt32();
                    stream.Position = (long)exceptionRva.Value + 24;
                    var address = reader.ReadUInt64();
                    var result = "Format=minidump;Exception=0x" + code.ToString("X8", Invariant);
                    if (modulesAmbiguous || (moduleRva.HasValue &&
                        RangesOverlap(moduleRva.Value, moduleBytes.Value, exceptionRva.Value, exceptionBytes.Value)))
                        return result + ";FaultModule=unverified";
                    if (!moduleRva.HasValue) return result + ";FaultModule=not_present";
                    return result + ";" + ProjectFaultModule(reader, moduleRva.Value, moduleBytes.Value, address, directory, count,
                        exceptionRva.Value, exceptionBytes.Value);
                }
            }
            catch (IOException) { return "Format=unavailable_or_incomplete"; }
        }

        private static bool ValidDumpRange(uint rva, uint bytes, long size, uint directory, uint count)
        {
            return rva >= 32 && bytes > 0 && (long)rva + bytes <= size &&
                ((long)rva >= (long)directory + (long)count * 12 || (long)rva + bytes <= directory);
        }

        private static bool RangesOverlap(uint a, uint aBytes, uint b, uint bBytes) =>
            (long)a < (long)b + bBytes && (long)b < (long)a + aBytes;

        // MINIDUMP_MODULE_LIST contains a count and packed 108-byte MINIDUMP_MODULE records.
        // Resolve the exception address only against non-overlapping observed image ranges.
        // Never emit an absolute address, raw module path, memory contents or arbitrary module name.
        private static string ProjectFaultModule(BinaryReader reader, uint rva, uint bytes, ulong address, uint directory, uint streams, uint exceptionRva, uint exceptionBytes)
        {
            const int moduleRecordBytes = 108;
            const int moduleLimit = 512;
            var stream = reader.BaseStream;
            if (bytes < 4 || address == 0) return "FaultModule=unverified";
            stream.Position = rva;
            var count = reader.ReadUInt32();
            if (count > moduleLimit || 4L + count * (long)moduleRecordBytes > bytes) return "FaultModule=unverified";
            uint? nameRva = null;
            ulong offset = 0;
            for (var i = 0; i < count; i++)
            {
                stream.Position = (long)rva + 4L + i * moduleRecordBytes;
                var imageBase = reader.ReadUInt64();
                var imageSize = reader.ReadUInt32();
                reader.ReadUInt32(); // Checksum.
                reader.ReadUInt32(); // TimeDateStamp.
                var name = reader.ReadUInt32();
                if (imageSize == 0 || address < imageBase || address - imageBase >= imageSize) continue;
                if (nameRva.HasValue) return "FaultModule=ambiguous";
                nameRva = name;
                offset = address - imageBase;
            }
            if (!nameRva.HasValue) return "FaultModule=not_mapped";
            if (!ValidDumpRange(nameRva.Value, 4, stream.Length, directory, streams)) return "FaultModule=unverified";
            stream.Position = nameRva.Value;
            var length = reader.ReadUInt32();
            if (length == 0 || length > 2048 || (length & 1) != 0 ||
                !ValidDumpRange(nameRva.Value, length + 4, stream.Length, directory, streams) ||
                RangesOverlap(nameRva.Value, length + 4, rva, bytes) ||
                RangesOverlap(nameRva.Value, length + 4, exceptionRva, exceptionBytes)) return "FaultModule=unverified";
            var data = reader.ReadBytes((int)length);
            if (data.Length != length) return "FaultModule=unverified";
            var path = Encoding.Unicode.GetString(data);
            var slash = Math.Max(path.LastIndexOf('\\'), path.LastIndexOf('/'));
            var label = KnownFaultModule(path.Substring(slash + 1));
            return "FaultModule=" + label + (label == "other" || label == "unknown" ? string.Empty :
                ";ModuleOffset=0x" + offset.ToString("X", Invariant));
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
                AppendDumps(output, sources.Values, now);
                var summary = output.ToString();
                Require(sources.Count == 2 && summary.Contains("DumpIncluded=2") &&
                    summary.Contains("Dump=LeagueClientUx.exe;Source=wer_registry;") &&
                    summary.Contains("Dump=LeagueClientUxRender.exe;Source=default;") &&
                    !summary.Contains("Dump=LeagueClient.exe;") && !summary.Contains("unrelated") &&
                    !summary.Contains("private-") && !summary.Contains("12345.dmp") && !summary.Contains("54321.dmp"));
                Require(LocalDumpFolder(@"\\server\share\dumps") == null && LocalDumpFolder(@"C:relative") == null &&
                    LocalDumpFolder(@"C:\folder:alternate") == null && LocalDumpFolder(@"\\?\C:\device") == null);
                if (Path.DirectorySeparatorChar == '\\' && new DriveInfo(Path.GetPathRoot(root)).DriveType == DriveType.Fixed)
                    Require(string.Equals(LocalDumpFolder(configured + "\\"), configured, StringComparison.OrdinalIgnoreCase));
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        internal static void ValidateForSmokeTest()
        {
            LeagueClientCpuSample.ValidateForSmokeTest();
            ValidateModuleProjection();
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
