using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.Net.Http;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using FACM.League;
using FACM.Mayhem;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace FACM.Services
{
    internal sealed class DiagnosticsExportReceipt
    {
        public string BundlePath { get; set; }
        public long BundleBytes { get; set; }
        public int LogFilesIncluded { get; set; }
        public int LogFilesSkipped { get; set; }
    }

    /// <summary>
    /// Lightweight FACM 3.5 adaptation of the bounded/redacted FACM 4 diagnostics exporter.
    /// It only reads an explicit today/yesterday FACM log allowlist (including one bounded rotated
    /// backup per day), never enumerates user folders, scrubs credentials/local paths, and atomically
    /// publishes a bounded ZIP.
    /// </summary>
    internal static class DiagnosticsExportService
    {
        private const long MaxLogFileBytes = AppLog.MaxLogBytes;
        private const long MaxTotalInputBytes = 8 * 1024 * 1024;
        private const long MaxBundleBytes = 8 * 1024 * 1024;
        private const int MaxManagedBundles = 10;
        private const long ManagedBundleBudget = MaxManagedBundles * MaxBundleBytes;
        private static readonly object ManagedExportGate = new object();
        private static readonly Regex ManagedBundleName = new Regex(
            @"^facm-diagnostics-([0-9]{8}T[0-9]{9}Z)-[0-9a-f]{8}\.zip$", RegexOptions.CultureInvariant);
        private const int MaxSummaryChars = 64 * 1024;

        private const string LogRecordHeader = @"[0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2}\.[0-9]{3} \[(?:INFO|WARN|ERROR)\] ";
        private static readonly Regex LegacyCleanupDetailRegex = new Regex(
            "^(?<header>" + LogRecordHeader + @")(?:Preserved configured directory: [^\r\n]*|" +
            @"(?:Failed to delete|Deleted) configured cleanup target: [^\r\n]*|" +
            @"(?:Cleanup/repair flow failed|Resolve configured game root failed)(?=\r?$))" +
            @"(?:\r?\n(?!" + LogRecordHeader + @")[^\r\n]*)*",
            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.Multiline);

        private static readonly Regex AuthorizationRegex = new Regex(
            @"(?i)\b(Basic|Bearer)\s+[A-Za-z0-9._~+/=-]+",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex SensitiveAssignmentRegex = new Regex(
            @"(?i)\b(token|password|passwd|secret|authorization|api[-_]?key)\s*[:=]\s*[^\s;,\r\n]+",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex JsonSensitiveRegex = new Regex(
            @"(?i)""(?:token|password|passwd|secret|authorization|api[-_]?key|access[-_]?token|refresh[-_]?token|remoting-auth-token|cookie|puuid|obfuscatedPuuid|summonerId|obfuscatedSummonerId)""\s*:\s*(?:""(?:\\.|[^""\\])*""|[^,}\]\s]+)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex UrlQueryRegex = new Regex(
            @"(?i)\bhttps?://[^\s""<>?#]+[?#][^\s""<>]*",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex UrlUserInfoRegex = new Regex(
            @"(?i)(https?://)[^/\s""<>@]+@",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex WindowsPathRegex = new Regex(
            @"(?i)(?<![A-Za-z0-9])[A-Z]:\\(?:[^\\/:*?<>|\r\n]+\\)*[^\\/:*?<>|\r\n]*",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex UncPathRegex = new Regex(
            @"\\\\[^\\\s]+\\[^\r\n;,|<>]+",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static DiagnosticsExportReceipt ExportCurrent()
        {
            RuntimePaths.Initialize();
            Directory.CreateDirectory(RuntimePaths.DiagnosticsDirectory);
            lock (ManagedExportGate)
            {
                var receipt = Export(
                    RuntimePaths.LogsDirectory, RuntimePaths.DiagnosticsDirectory, DateTime.Now,
                    ResolveAppVersion(), CaptureHealth(), LeagueClientDiagnosticEvidence.Capture(DateTime.UtcNow));
                MaintainManagedBundles(RuntimePaths.DiagnosticsDirectory, DateTime.UtcNow,
                    Path.GetFileName(receipt.BundlePath), false, CancellationToken.None);
                return receipt;
            }
        }

        private static bool TryManagedBundleTime(string name, out DateTime time)
        {
            var match = ManagedBundleName.Match(name ?? string.Empty);
            time = default(DateTime);
            return match.Success && DateTime.TryParseExact(match.Groups[1].Value, "yyyyMMdd'T'HHmmssfff'Z'",
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out time);
        }

        internal static StorageSweepResult MaintainManagedBundles(string directory, DateTime utcNow,
            string protectedName, bool preview, CancellationToken token, string expectedPlan = null)
        {
            lock (ManagedExportGate)
                return OwnedFileRetention.Sweep(directory, name => TryManagedBundleTime(name, out _),
                    file => TryManagedBundleTime(file.Name, out var time) && time < utcNow.AddDays(-30),
                    file => string.Equals(file.Name, protectedName, StringComparison.Ordinal) ||
                        (TryManagedBundleTime(file.Name, out var time) && time > utcNow),
                    MaxManagedBundles, ManagedBundleBudget, preview, token, expectedPlan);
        }

        public static DiagnosticsExportReceipt ExportFieldCurrent(string lobbyEvidence)
        {
            RuntimePaths.Initialize();
            return Export(RuntimePaths.LogsDirectory, RuntimePaths.DiagnosticsDirectory, DateTime.Now,
                ResolveAppVersion(), CaptureHealth(includeConnectionDetails: false),
                LeagueClientDiagnosticEvidence.Capture(DateTime.UtcNow) + Environment.NewLine + lobbyEvidence,
                includeLogs: false);
        }

        internal static DiagnosticsExportReceipt Export(
            string logsDirectory,
            string outputDirectory,
            DateTime localNow,
            string appVersion,
            string health = null, string leagueEvidence = null, bool includeLogs = true)
        {
            if (string.IsNullOrWhiteSpace(logsDirectory)) throw new ArgumentException("Logs directory is required.", nameof(logsDirectory));
            if (string.IsNullOrWhiteSpace(outputDirectory)) throw new ArgumentException("Diagnostics output directory is required.", nameof(outputDirectory));

            var logsRoot = Path.GetFullPath(logsDirectory);
            var outputRoot = Path.GetFullPath(outputDirectory);
            Directory.CreateDirectory(outputRoot);

            var selectedLogs = new List<KeyValuePair<string, string>>();
            var skipped = 0;
            long totalInput = 0;

            // Fixed priority allowlist. Current-day evidence wins when the 8 MiB aggregate bound is reached.
            foreach (var name in includeLogs ? BuildAllowedLogNames(localNow) : Enumerable.Empty<string>())
            {
                var path = Path.Combine(logsRoot, name);
                if (!File.Exists(path)) continue;

                try
                {
                    var info = new FileInfo(path);
                    if (info.Length < 0 || info.Length > MaxLogFileBytes || totalInput + info.Length > MaxTotalInputBytes)
                    {
                        skipped++;
                        continue;
                    }

                    string text;
                    long actualBytes;
                    using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        var limit = Math.Min(MaxLogFileBytes, MaxTotalInputBytes - totalInput);
                        text = ReadBoundedLog(stream, limit, out actualBytes);
                    }
                    if (text == null) { skipped++; continue; }
                    totalInput += actualBytes;
                    selectedLogs.Add(new KeyValuePair<string, string>(name, ScrubText(text)));
                }
                catch (IOException)
                {
                    skipped++;
                }
                catch (UnauthorizedAccessException)
                {
                    skipped++;
                }
            }

            var summary = BuildSummary(localNow, appVersion, selectedLogs.Count, skipped, totalInput) +
                (includeLogs ? string.Empty : "FieldEvidence=observation_only" + Environment.NewLine +
                    "PromotionVisibility=manual_observation_pending" + Environment.NewLine +
                    "CosmeticPreview=manual_observation_pending" + Environment.NewLine) +
                (health ?? "HealthProbe=not_run" + Environment.NewLine);
            if (summary.Length > MaxSummaryChars)
                summary = summary.Substring(0, MaxSummaryChars - 24) + Environment.NewLine + "[summary-truncated]";

            var suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
            var fileName = "facm-diagnostics-" + localNow.ToUniversalTime().ToString("yyyyMMddTHHmmssfffZ", CultureInfo.InvariantCulture) + "-" + suffix + ".zip";
            var finalPath = Path.Combine(outputRoot, fileName);
            var tempPath = Path.Combine(outputRoot, ".facm-diagnostics-" + Guid.NewGuid().ToString("N") + ".tmp");

            try
            {
                using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
                    {
                        WriteTextEntry(archive, "summary.txt", ScrubText(summary));
                        if (!string.IsNullOrEmpty(leagueEvidence))
                            WriteTextEntry(archive, "league-client-evidence.txt", ScrubText(leagueEvidence.Length <= MaxSummaryChars ? leagueEvidence : leagueEvidence.Substring(0, MaxSummaryChars)));
                        foreach (var log in selectedLogs)
                            WriteTextEntry(archive, "logs/" + log.Key, log.Value);
                    }
                    stream.Flush(true);
                }

                var bundleBytes = new FileInfo(tempPath).Length;
                if (bundleBytes > MaxBundleBytes)
                    throw new InvalidDataException("Diagnostics ZIP exceeds the output size bound.");

                File.Move(tempPath, finalPath);
                return new DiagnosticsExportReceipt
                {
                    BundlePath = finalPath,
                    BundleBytes = bundleBytes,
                    LogFilesIncluded = selectedLogs.Count,
                    LogFilesSkipped = skipped
                };
            }
            catch
            {
                TryDelete(tempPath);
                throw;
            }
        }

        private static IEnumerable<string> BuildAllowedLogNames(DateTime localNow)
        {
            foreach (var date in new[] { localNow.Date, localNow.Date.AddDays(-1) })
            {
                var current = "facm-" + date.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log";
                yield return current;
                var compact = "compact-" + date.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log";
                yield return compact;
                yield return Path.GetFileName(AppLog.RotatedPath(current));
                yield return Path.GetFileName(AppLog.RotatedPath(compact));
            }
        }

        private static string ReadBoundedLog(Stream stream, long limit, out long actualBytes)
        {
            actualBytes = 0;
            using (var buffer = new MemoryStream())
            {
                var chunk = new byte[8192];
                while (true)
                {
                    var remaining = limit - actualBytes;
                    var read = stream.Read(chunk, 0, (int)Math.Min(chunk.Length, remaining + 1));
                    if (read == 0) break;
                    actualBytes += read;
                    if (actualBytes > limit) return null;
                    buffer.Write(chunk, 0, read);
                }
                buffer.Position = 0;
                using (var reader = new StreamReader(buffer, Encoding.UTF8, true))
                    return reader.ReadToEnd();
            }
        }

        internal static string ScrubText(string value)
        {
            var safe = LegacyCleanupDetailRegex.Replace(value ?? string.Empty, "${header}[legacy cleanup detail omitted]");
            safe = AuthorizationRegex.Replace(safe, delegate(Match match)
            {
                return match.Groups[1].Value + " [redacted]";
            });
            safe = SensitiveAssignmentRegex.Replace(safe, delegate(Match match)
            {
                return match.Groups[1].Value + "=[redacted]";
            });
            safe = JsonSensitiveRegex.Replace(safe, "\"[redacted-field]\":\"[redacted]\"");
            safe = UrlUserInfoRegex.Replace(safe, "$1[redacted]@");
            safe = UrlQueryRegex.Replace(safe, delegate(Match match)
            {
                var index = match.Value.IndexOfAny(new[] { '?', '#' });
                return match.Value.Substring(0, index) + "?[redacted]";
            });
            safe = WindowsPathRegex.Replace(safe, "[path]");
            safe = UncPathRegex.Replace(safe, "[path]");
            return safe;
        }

        private static string CaptureHealth(bool includeConnectionDetails = true)
        {
            var builder = new StringBuilder();
            builder.AppendLine("HealthSchema=3");
            builder.Append("HealthCapturedUtc=").AppendLine(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            try
            {
                using (var process = Process.GetCurrentProcess())
                {
                    builder.Append("WorkingSetBytes=").AppendLine(process.WorkingSet64.ToString(CultureInfo.InvariantCulture));
                    builder.Append("PeakWorkingSetBytes=").AppendLine(process.PeakWorkingSet64.ToString(CultureInfo.InvariantCulture));
                    builder.Append("PrivateMemoryBytes=").AppendLine(process.PrivateMemorySize64.ToString(CultureInfo.InvariantCulture));
                    builder.Append("ThreadCount=").AppendLine(process.Threads.Count.ToString(CultureInfo.InvariantCulture));
                    builder.Append("HandleCount=").AppendLine(process.HandleCount.ToString(CultureInfo.InvariantCulture));
                    builder.Append("ProcessUptimeMs=").AppendLine(Math.Max(0L, (long)(DateTime.UtcNow - process.StartTime.ToUniversalTime()).TotalMilliseconds).ToString(CultureInfo.InvariantCulture));
                    builder.Append("TotalCpuMs=").AppendLine(((long)process.TotalProcessorTime.TotalMilliseconds).ToString(CultureInfo.InvariantCulture));
                }
            }
            catch (Exception exception)
            {
                builder.Append("ProcessMetrics=unavailable_").AppendLine(exception.GetType().Name);
            }
            DiagnosticsProcessTree.AppendWebViewMetrics(builder);
            LeagueReadMetrics.AppendDiagnostics(builder);
            LeagueCacheDiagnostic.Append(builder);
            builder.AppendLine(FACM.AppHost.Modules.StorageMaintenanceModule.LastSummary);
            builder.Append(StorageCensus.Capture(RuntimePaths.BaseDirectory,
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), CancellationToken.None));
            LeagueStartupDiagnostic.AppendLauncherProcesses(builder);
            builder.Append("ToolBundleIntegrity=").AppendLine(ToolBundleLoader.InspectIntegrity());
            builder.Append("ToolBundleSecurityState=").AppendLine(ToolBundleLoader.SecurityState);
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    builder.Append("UserProxyEnabled=").AppendLine((key != null && Convert.ToInt32(key.GetValue("ProxyEnable", 0)) != 0).ToString());
                    builder.Append("UserProxyPacPresent=").AppendLine((key != null && !string.IsNullOrWhiteSpace(key.GetValue("AutoConfigURL") as string)).ToString());
                }
            }
            catch (Exception exception)
            {
                builder.Append("UserProxySettings=unavailable_").AppendLine(exception.GetType().Name);
            }
            builder.AppendLine("LCUProbeTransport=direct_loopback");
            builder.AppendLine("LCUProbeDiscovery=validated_runtime_candidates");
            var watch = Stopwatch.StartNew();
            try { CaptureLcuHealthAsync(builder, includeConnectionDetails).GetAwaiter().GetResult(); }
            finally { builder.Append("LCUProbeElapsedMs=").AppendLine(watch.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture)); }
            return builder.ToString();
        }

        private static async Task CaptureLcuHealthAsync(StringBuilder builder, bool includeConnectionDetails)
        {
            try
            {
                var clientDetected = LeagueDashboardPhaseService.IsAnyProcessRunning(
                    new[] { "LeagueClientUx", "LeagueClient" });
                builder.Append("LCUClientProcessDetected=").AppendLine(clientDetected.ToString());
                builder.Append("LeagueGameProcessDetected=").AppendLine(LeagueDashboardPhaseService.IsAnyProcessRunning(
                    new[] { "League of Legends" }).ToString());
                if (!clientDetected)
                {
                    builder.AppendLine("LCUProbe=client_not_running");
                    builder.AppendLine("StartupProbe=not_run_client_not_running");
                    return;
                }

                var discovery = new ResilientLeagueClientSessionDiscovery();
                var session = discovery.TryDiscover();
                builder.Append("LCUProbeCandidateEvidence=").AppendLine(discovery.LastEvidence);
                if (session == null)
                {
                    builder.AppendLine("LCUProbe=no_valid_candidate");
                    builder.AppendLine("StartupProbe=not_run_no_valid_candidate");
                    return;
                }
                builder.Append("LCUProbeSource=").AppendLine(session.Source);
                var startupOwnerStamp = ReadLcuStartupOwnerStamp(session);
                if (includeConnectionDetails)
                {
                    builder.Append("LCUProbePort=").AppendLine(session.Port.ToString(CultureInfo.InvariantCulture));
                    builder.Append("LCUProbePid=").AppendLine(session.ProcessId.ToString(CultureInfo.InvariantCulture));
                }
                if (discovery.LastEvidence == "listener_owned")
                    builder.Append("LCUProbeTcp=").AppendLine(await ProbeLoopbackTcpAsync(session.Port).ConfigureAwait(false));
                else builder.AppendLine("LCUProbeTcp=not_run_owner_unconfirmed");
                using (var pool = new LeagueSessionHttpClientPool(TimeSpan.FromMilliseconds(2500)))
                using (var lease = pool.Acquire(session))
                {
                    // Phase and startup readiness are independent observations. A missing Gameflow
                    // endpoint during startup must not prevent the readiness probe.
                    try
                    {
                        using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3)))
                        using (var response = await lease.Client.GetAsync(LeagueDashboardPhaseService.PhasePath,
                            HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false))
                        {
                            builder.Append("LCUProbeHttpStatus=").AppendLine(((int)response.StatusCode).ToString(CultureInfo.InvariantCulture));
                            if (!response.IsSuccessStatusCode)
                            {
                                builder.AppendLine("LCUProbe=http_error");
                                if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
                                {
                                    builder.AppendLine("StartupProbe=not_run_authorization_rejected");
                                    return;
                                }
                            }
                            else
                            {
                                var body = await CancelableHttpContentReader.ReadStringAsync(response.Content, deadline.Token, 1024)
                                    .ConfigureAwait(false);
                                var phase = ClassifyProbePhase(body);
                                builder.Append("LCUProbe=").AppendLine(phase == "unknown" ? "unexpected_phase" : "ok");
                                builder.Append("LCUProbePhase=").AppendLine(phase);
                            }
                        }
                    }
                    catch (OperationCanceledException) { builder.AppendLine("LCUProbe=timeout"); }
                    catch (HttpRequestException exception)
                    { builder.Append("LCUProbe=").AppendLine(LeagueClientApiClient.DescribeConnectionFailure(exception)); }
                    catch (Exception exception) { builder.Append("LCUProbe=error_").AppendLine(exception.GetType().Name); }

                    if (!startupOwnerStamp.HasValue)
                    {
                        builder.AppendLine("StartupProbe=not_run_owner_unconfirmed");
                        return;
                    }
                    using (var startupDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(4)))
                    {
                        var result = await LeagueStartupDiagnostic.ObserveAsync(lease.Client, startupDeadline.Token,
                            () => startupOwnerStamp == ReadLcuStartupOwnerStamp(session), builder).ConfigureAwait(false);
                        if (result.Outcome == LeagueStartupProbeOutcome.ConnectionChanged)
                            builder.AppendLine("StartupProbe=not_run_owner_changed");
                    }
                }
            }
            catch (OperationCanceledException) { builder.AppendLine("LCUProbe=timeout"); }
            catch (HttpRequestException exception)
            {
                builder.Append("LCUProbe=").AppendLine(LeagueClientApiClient.DescribeConnectionFailure(exception));
            }
            catch (Exception exception)
            {
                builder.Append("LCUProbe=error_").AppendLine(exception.GetType().Name);
            }
        }

        private static long? ReadLcuStartupOwnerStamp(LeagueClientSession session)
        {
            try
            {
                using (var process = Process.GetProcessById(session.ProcessId))
                    return !process.HasExited && string.Equals(process.ProcessName, session.ProcessName,
                        StringComparison.OrdinalIgnoreCase) ? (long?)process.StartTime.ToUniversalTime().Ticks : null;
            }
            catch (Exception error) when (error is ArgumentException || error is InvalidOperationException ||
                error is System.ComponentModel.Win32Exception) { return null; }
        }

        private static async Task<string> ProbeLoopbackTcpAsync(int port)
        {
            using (var client = new TcpClient(AddressFamily.InterNetwork))
            {
                try
                {
                    var pending = client.ConnectAsync(IPAddress.Loopback, port);
                    if (await Task.WhenAny(pending, Task.Delay(750)).ConfigureAwait(false) != pending)
                    {
                        client.Close();
                        // Observe the socket completion after closing, without delaying export.
                        _ = pending.ContinueWith(task => { var ignored = task.Exception; },
                            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                            TaskScheduler.Default);
                        return "timeout";
                    }
                    await pending.ConfigureAwait(false);
                    return "connected";
                }
                catch (SocketException error)
                {
                    return "socket_" + error.SocketErrorCode + "_" + error.NativeErrorCode;
                }
                catch (Exception error) { return "error_" + error.GetType().Name; }
            }
        }

        internal static string ClassifyProbePhase(string body)
        {
            var phase = (body ?? string.Empty).Trim();
            switch (phase)
            {
                case "\"None\"": return "None";
                case "\"Lobby\"": return "Lobby";
                case "\"Matchmaking\"": return "Matchmaking";
                case "\"ReadyCheck\"": return "ReadyCheck";
                case "\"ChampSelect\"": return "ChampSelect";
                case "\"GameStart\"": return "GameStart";
                case "\"InProgress\"": return "InProgress";
                case "\"Reconnect\"": return "Reconnect";
                case "\"WaitingForStats\"": return "WaitingForStats";
                case "\"PreEndOfGame\"": return "PreEndOfGame";
                case "\"EndOfGame\"": return "EndOfGame";
                case "\"TerminatedInError\"": return "TerminatedInError";
                default: return "unknown";
            }
        }

        private static string BuildSummary(DateTime localNow, string appVersion, int included, int skipped, long inputBytes)
        {
            var builder = new StringBuilder();
            builder.AppendLine("FACM Diagnostics Summary");
            builder.Append("GeneratedUtc=").AppendLine(localNow.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
            builder.Append("AppVersion=").AppendLine(appVersion ?? string.Empty);
            builder.Append("OS=").AppendLine(Environment.OSVersion.VersionString);
            builder.Append("CLR=").AppendLine(Environment.Version.ToString());
            builder.Append("Process64Bit=").AppendLine(Environment.Is64BitProcess ? "True" : "False");
            builder.Append("ProcessorCount=").AppendLine(Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture));
            builder.AppendLine("DistributionDirectory=[path]");
            builder.Append("LogsIncluded=").AppendLine(included.ToString(CultureInfo.InvariantCulture));
            builder.Append("LogsSkipped=").AppendLine(skipped.ToString(CultureInfo.InvariantCulture));
            builder.Append("InputBytes=").AppendLine(inputBytes.ToString(CultureInfo.InvariantCulture));
            builder.Append("SettingsPresent=").AppendLine(File.Exists(RuntimePaths.SettingsPath) ? "True" : "False");
            builder.Append("SettingsRecoveryPresent=").AppendLine(File.Exists(RuntimePaths.SettingsRecoveryPath) ? "True" : "False");
            return builder.ToString();
        }

        private static void WriteTextEntry(ZipArchive archive, string name, string text)
        {
            var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
            using (var stream = entry.Open())
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                writer.Write(text ?? string.Empty);
        }

        private static string ResolveAppVersion()
        {
            try
            {
                var version = Assembly.GetExecutingAssembly().GetName().Version;
                return version == null ? string.Empty : version.ToString();
            }
            catch
            {
                return string.Empty;
            }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch { }
        }

        private static void ValidateManagedBundleRetention()
        {
            var root = Path.Combine(Path.GetTempPath(), "GGman-DiagnosticRetention-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var now = new DateTime(2026, 12, 4, 8, 0, 0, DateTimeKind.Utc);
                var old = Path.Combine(root, "facm-diagnostics-20261001T080000000Z-aaaaaaaa.zip");
                var fresh = Path.Combine(root, "facm-diagnostics-20261204T080000000Z-bbbbbbbb.zip");
                var external = Path.Combine(root, "private.zip");
                foreach (var path in new[] { old, fresh, external }) File.WriteAllBytes(path, new byte[4]);
                var preview = MaintainManagedBundles(root, now, null, true, CancellationToken.None);
                var actual = MaintainManagedBundles(root, now, null, false, CancellationToken.None);
                if (preview.PlannedFiles != 1 || actual.DeletedFiles != 1 || File.Exists(old) ||
                    !File.Exists(fresh) || !File.Exists(external))
                    throw new InvalidOperationException("Diagnostic retention did not preserve the managed filename boundary.");
            }
            finally { Directory.Delete(root, true); }
        }

        internal static void ValidateForSmokeTest()
        {
            ValidateManagedBundleRetention();
            DiagnosticsProcessTree.ValidateForSmokeTest();
            LeagueReadMetrics.ValidateForSmokeTest();
            LeagueCacheDiagnostic.ValidateForSmokeTest();
            LeagueClientDiagnosticEvidence.ValidateForSmokeTest();
            LeagueStartupDiagnostic.ValidateForSmokeTest();
            LeagueLobbyFieldEvidence.ValidateForSmokeTest();
            long readBytes;
            using (var oversized = new MemoryStream(new byte[9]))
                if (ReadBoundedLog(oversized, 8, out readBytes) != null || readBytes != 9)
                    throw new InvalidOperationException("Growing diagnostic log escaped byte limit.");
            var legacyCleanup = ScrubText("2026-12-03 12:00:00.000 [ERROR] Failed to delete configured cleanup target: private-target.log\r\n" +
                "old exception with a relative private-target.log\r\n" +
                "2026-12-03 12:00:00.001 [INFO] next aggregate");
            if (legacyCleanup.Contains("private-target") || !legacyCleanup.Contains("next aggregate"))
                throw new InvalidOperationException("Legacy cleanup detail redaction did not preserve the next log record.");
            var scrubbed = ScrubText("{\"access_token\":\"fixture-json\",\"puuid\":\"fixture-id\"} https://fixture-user:fixture-pass@example.org/a?sig=fixture-query");
            foreach (var secret in new[] { "fixture-json", "fixture-id", "fixture-user", "fixture-pass", "fixture-query" })
                if (scrubbed.Contains(secret)) throw new InvalidOperationException("Diagnostics structured redaction regressed.");
            var root = Path.Combine(Path.GetTempPath(), "FACM-Diagnostics-" + Guid.NewGuid().ToString("N"));
            var logs = Path.Combine(root, "logs");
            var output = Path.Combine(root, "out");
            Directory.CreateDirectory(logs);
            Directory.CreateDirectory(output);
            try
            {
                var now = new DateTime(2026, 9, 3, 12, 34, 56, DateTimeKind.Local);
                File.WriteAllText(
                    Path.Combine(logs, "facm-20260903.log"),
                    "Authorization: Bearer abc.def.123\r\ntoken=super-secret\r\npath=C:\\Users\\Alice\\Desktop\\FACM\\settings.ini\r\n",
                    new UTF8Encoding(false));
                File.WriteAllText(
                    Path.Combine(logs, "facm-20260903.1.log"),
                    "rotated today password=older-secret\r\n",
                    new UTF8Encoding(false));
                File.WriteAllText(
                    Path.Combine(logs, "facm-20260902.log"),
                    "previous log \\\\server\\private\\share\r\n",
                    new UTF8Encoding(false));

                File.WriteAllText(Path.Combine(logs, "compact-20260903.log"),
                    "trace=a12345678912 component=aram step=query outcome=failed_Timeout ms=3000\r\n",
                    new UTF8Encoding(false));
                if (ClassifyProbePhase("\"ChampSelect\"") != "ChampSelect" ||
                    ClassifyProbePhase("\"private-account-data\"") != "unknown")
                    throw new InvalidOperationException("Diagnostics phase probe must classify only known phases.");
                var field = Export(logs, output, now, "3.5.93-smoke", "HealthSchema=3",
                    "LeagueClientEvidenceSchema=4", includeLogs: false);
                if (field.LogFilesIncluded != 0 || field.LogFilesSkipped != 0)
                    throw new InvalidOperationException("Field evidence export included app logs.");
                using (var fieldStream = File.OpenRead(field.BundlePath))
                using (var fieldZip = new ZipArchive(fieldStream, ZipArchiveMode.Read, false))
                {
                    if (fieldZip.Entries.Count != 2 || fieldZip.GetEntry("league-client-evidence.txt") == null ||
                        fieldZip.GetEntry("summary.txt") == null)
                        throw new InvalidOperationException("Field evidence ZIP included unexpected files.");
                }
                var aggregates = new StringBuilder();
                LeagueReadMetrics.AppendDiagnostics(aggregates);
                var receipt = Export(logs, output, now, "3.5.19-smoke",
                    aggregates.ToString() + "HealthSchema=3\r\nLCUProbe=timeout\r\nToolBundleIntegrity=hash_match\r\n" +
                    "StartupLogin=succeeded\r\nStartupPlatformConfig=not_ready\r\nStartupPlatformConfigElapsedMs=35\r\n" +
                    "StartupProbe=complete\r\nStartupAssessment=platform_config_not_ready\r\n",
                    "LeagueClientEvidenceSchema=4\r\nEvent=crash;App=LeagueClient.exe;Exception=0xC0000005\r\n" +
                    "CpuGroup=LeagueClient;State=complete;MachineCpuPercent=12.50\r\n" +
                    "CpuGroup=GGmanHost;State=complete;MachineCpuPercent=1.00\r\n" +
                    "CpuGroup=GGmanWebView;State=complete;MachineCpuPercent=2.00\r\n" +
                    "Dump=LeagueClient.exe;FaultAccess=write;FaultThread=present;FaultStackBytes=128;" +
                    "FaultModule=libcef.dll;ModuleOffset=0x10;ModuleTimestamp=0x56123456;ModuleImageBytes=4096\r\n" +
                    "Event=crash;App=RiotClientServices.exe;Scope=riot_launcher\r\n");
                if (!File.Exists(receipt.BundlePath) || receipt.LogFilesIncluded != 4 || receipt.LogFilesSkipped != 0)
                    throw new InvalidOperationException("Diagnostics export smoke receipt is invalid.");
                if (receipt.BundleBytes <= 0 || receipt.BundleBytes > MaxBundleBytes)
                    throw new InvalidOperationException("Diagnostics export smoke bundle size is invalid.");

                using (var stream = File.OpenRead(receipt.BundlePath))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, false))
                {
                    if (archive.Entries.Count != 6)
                        throw new InvalidOperationException("Diagnostics export contains unexpected entries.");

                    var expectedEntries = new HashSet<string>(StringComparer.Ordinal)
                    {
                        "summary.txt",
                        "league-client-evidence.txt",
                        "logs/facm-20260903.log",
                        "logs/compact-20260903.log",
                        "logs/facm-20260903.1.log",
                        "logs/facm-20260902.log"
                    };
                    var allText = new StringBuilder();
                    foreach (var entry in archive.Entries.OrderBy(value => value.FullName, StringComparer.Ordinal))
                    {
                        if (!expectedEntries.Remove(entry.FullName))
                            throw new InvalidOperationException("Diagnostics export escaped its entry allowlist.");
                        using (var reader = new StreamReader(entry.Open(), Encoding.UTF8, true))
                            allText.AppendLine(reader.ReadToEnd());
                    }
                    if (expectedEntries.Count != 0)
                        throw new InvalidOperationException("Diagnostics export lost an expected allowlisted entry.");

                    var exported = allText.ToString();
                    if (!exported.Contains("ReadAggregateSchema=1") ||
                        !exported.Contains("ReadAggregate=shared-lcu-read;Scope=since_first_use") ||
                        !exported.Contains("ReadAggregate=public-data-read;Scope=since_first_use") ||
                        !exported.Contains("HealthSchema=3") || !exported.Contains("LCUProbe=timeout") ||
                        !exported.Contains("StartupLogin=succeeded") || !exported.Contains("StartupAssessment=platform_config_not_ready") ||
                        !exported.Contains("StartupPlatformConfigElapsedMs=35") || !exported.Contains("StartupProbe=complete") ||
                        !exported.Contains("App=RiotClientServices.exe;Scope=riot_launcher") ||
                        !exported.Contains("ToolBundleIntegrity=hash_match") ||
                        !exported.Contains("LeagueClientEvidenceSchema=4") ||
                        !exported.Contains("MachineCpuPercent=12.50") ||
                        !exported.Contains("CpuGroup=GGmanHost;State=complete;MachineCpuPercent=1.00") ||
                        !exported.Contains("CpuGroup=GGmanWebView;State=complete;MachineCpuPercent=2.00") ||
                        !exported.Contains("FaultModule=libcef.dll;ModuleOffset=0x10") ||
                        !exported.Contains("FaultAccess=write;FaultThread=present;FaultStackBytes=128") ||
                        !exported.Contains("ModuleTimestamp=0x56123456;ModuleImageBytes=4096") ||
                        !exported.Contains("Event=crash;App=LeagueClient.exe;Exception=0xC0000005"))
                        throw new InvalidOperationException("Diagnostics export lost the health snapshot.");
                    if (exported.IndexOf("abc.def.123", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        exported.IndexOf("super-secret", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        exported.IndexOf("older-secret", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        exported.IndexOf("Alice", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        exported.IndexOf("server", StringComparison.OrdinalIgnoreCase) >= 0)
                        throw new InvalidOperationException("Diagnostics export leaked a smoke-test secret or local path.");
                    if (exported.IndexOf("[redacted]", StringComparison.Ordinal) < 0 ||
                        exported.IndexOf("[path]", StringComparison.Ordinal) < 0)
                        throw new InvalidOperationException("Diagnostics export did not preserve redaction markers.");
                }

                if (Directory.GetFiles(output, "*.tmp").Length != 0)
                    throw new InvalidOperationException("Diagnostics export left a temporary file behind.");
            }
            finally
            {
                try { Directory.Delete(root, true); }
                catch { }
            }
        }
    }
}
