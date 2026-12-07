using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Mayhem;

namespace FACM.Services
{
    internal enum LeagueStartupProbeOutcome
    {
        Observed,
        NoConnection,
        DiscoveryTimeout,
        ConnectionChanged,
        Busy,
        Unavailable
    }

    internal enum LeagueStartupLoginEvidence
    {
        None,
        InProgress,
        LoggedInElsewhere,
        PlatformShutdownWarning,
        PlatformShutdown,
        SessionExpired,
        AccountBanned,
        UnrecognizedError
    }

    internal sealed class LeagueStartupProbeResult
    {
        internal LeagueStartupProbeOutcome Outcome { get; }
        internal IReadOnlyList<string> Stages { get; }
        internal IReadOnlyList<long?> StageElapsedMs { get; }
        internal string Assessment { get; }
        internal LeagueStartupLoginEvidence LoginEvidence { get; }
        internal LeagueLoginQueueObservation LoginQueue { get; }

        internal LeagueStartupProbeResult(LeagueStartupProbeOutcome outcome, string[] stages = null,
            LeagueStartupLoginEvidence loginEvidence = LeagueStartupLoginEvidence.None,
            LeagueLoginQueueObservation loginQueue = null, long?[] stageElapsedMs = null)
        {
            Outcome = outcome;
            Stages = stages == null ? Array.Empty<string>() : Array.AsReadOnly(stages);
            StageElapsedMs = stageElapsedMs == null ? Array.Empty<long?>() : Array.AsReadOnly(stageElapsedMs);
            Assessment = stages == null ? null : LeagueStartupDiagnostic.Assess(stages);
            LoginEvidence = loginEvidence;
            LoginQueue = loginQueue;
        }
    }

    internal sealed class LeagueLoginQueueObservation
    {
        internal (int Value, bool Capped)? Position { get; }
        internal (int Value, bool Capped)? WaitSeconds { get; }

        internal LeagueLoginQueueObservation((int, bool)? position, (int, bool)? waitSeconds)
        {
            Position = position;
            WaitSeconds = waitSeconds;
        }
    }

    internal static class LeagueStartupDiagnostic
    {
        private const string Login = "/lol-login/v1/session";
        private const string LoginQueue = "/lol-login/v1/login-queue-state";
        private const string Config = "/lol-platform-config/v1/initial-configuration-complete";
        private const string Settings = "/lol-settings/v2/ready";
        private const string Summoner = "/lol-summoner/v1/summoner-requests-ready";
        private static readonly string[] Paths = { Login, Config, Settings, Summoner };
        private static readonly string[] Labels = { "StartupLogin", "StartupPlatformConfig", "StartupSettings", "StartupSummoner" };
        private static readonly string[] LauncherNames = { "RiotClientServices", "RiotClientUx", "RiotClientUxRender" };
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        internal static string CanonicalLauncherExe(string value)
        {
            foreach (var name in LauncherNames)
                if (string.Equals(value, name + ".exe", StringComparison.OrdinalIgnoreCase)) return name + ".exe";
            return null;
        }

        internal static void AppendLauncherProcesses(StringBuilder builder)
        {
            // These are optional Riot launcher process names, not a census of Tencent launchers.
            builder.AppendLine("LauncherProcessScope=current_windows_session");
            var desktop = LeagueClientDiagnosticEvidence.ReadDesktopSession();
            foreach (var name in LauncherNames)
            {
                Process[] processes = null;
                try
                {
                    if (desktop.HasValue) processes = Process.GetProcessesByName(name);
                    var count = LauncherCount(processes ?? Array.Empty<Process>(), desktop,
                        LeagueClientDiagnosticEvidence.ReadProcessSession);
                    builder.Append("LauncherProcess=").Append(name).Append(";Count=")
                        .AppendLine(count?.ToString(CultureInfo.InvariantCulture) ?? "unknown");
                }
                catch (Exception) { builder.Append("LauncherProcess=").Append(name).AppendLine(";Count=unknown"); }
                finally { if (processes != null) foreach (var process in processes) process.Dispose(); }
            }
        }

        private static int? LauncherCount<T>(IEnumerable<T> processes, int? desktop, Func<T, int?> readSession)
        {
            var scoped = LeagueClientDiagnosticEvidence.SelectDesktopProcesses(processes, desktop, readSession, out var complete);
            return complete ? (int?)scoped.Count : null;
        }

        internal static string ClassifyBody(bool login, string body)
        {
            return ClassifyBody(login, body, out _);
        }

        private static string ClassifyBody(bool login, string body, out LeagueStartupLoginEvidence evidence)
        {
            evidence = LeagueStartupLoginEvidence.None;
            if (string.IsNullOrWhiteSpace(body) || body.Length > 32768) return "unknown";
            if (!login)
            {
                var text = body.Trim();
                return text == "true" ? "ready" : text == "false" ? "not_ready" : "unknown";
            }
            try
            {
                var data = new JavaScriptSerializer { MaxJsonLength = 32768, RecursionLimit = 24 }
                    .DeserializeObject(body) as Dictionary<string, object>;
                if (data == null) return "unknown";
                var state = data.TryGetValue("state", out var raw) ? raw as string : null;
                evidence = ClassifyLoginEvidence(data, state);
                if (string.IsNullOrWhiteSpace(state)) return "unknown";
                // This is a diagnostic, not the client's navigation gate: conflicting terminal
                // evidence cannot certify that the whole startup is ready.
                if (state == "SUCCEEDED")
                {
                    switch (evidence)
                    {
                        case LeagueStartupLoginEvidence.LoggedInElsewhere:
                        case LeagueStartupLoginEvidence.PlatformShutdown:
                        case LeagueStartupLoginEvidence.SessionExpired:
                        case LeagueStartupLoginEvidence.AccountBanned:
                            return "not_succeeded";
                        case LeagueStartupLoginEvidence.UnrecognizedError:
                            return "unknown";
                        default:
                            return "succeeded";
                    }
                }
                return state == "FAILED" || state == "IN_PROGRESS" ? "not_succeeded" : "unknown";
            }
            catch (ArgumentException) { return "unknown"; }
            catch (InvalidOperationException) { return "unknown"; }
        }

        private static LeagueStartupLoginEvidence ClassifyLoginEvidence(Dictionary<string, object> data, string state)
        {
            if (data.TryGetValue("error", out var raw) && raw != null)
            {
                if (!(raw is Dictionary<string, object> error) ||
                    !error.TryGetValue("messageId", out var rawId) || !(rawId is string messageId) ||
                    string.IsNullOrWhiteSpace(messageId))
                    return LeagueStartupLoginEvidence.UnrecognizedError;
                switch (messageId)
                {
                    case "LOGGED_IN_ELSEWHERE": return LeagueStartupLoginEvidence.LoggedInElsewhere;
                    case "PLATFORM_SHUT_DOWN_WARNING": return LeagueStartupLoginEvidence.PlatformShutdownWarning;
                    case "PLATFORM_SHUT_DOWN": return LeagueStartupLoginEvidence.PlatformShutdown;
                    case "LEAGUE_TOKEN_EXPIRED": return LeagueStartupLoginEvidence.SessionExpired;
                    case "ACCOUNT_BANNED": return LeagueStartupLoginEvidence.AccountBanned;
                    default: return LeagueStartupLoginEvidence.UnrecognizedError;
                }
            }
            return state == "IN_PROGRESS" ? LeagueStartupLoginEvidence.InProgress : LeagueStartupLoginEvidence.None;
        }

        private static async Task<(string Status, LeagueStartupLoginEvidence Evidence, bool QueueEligible, int? Http, string Shape)> ReadAsync(
            HttpClient client, int index, CancellationToken token, bool includeShape)
        {
            const LeagueStartupLoginEvidence none = LeagueStartupLoginEvidence.None;
            int? http = null;
            try
            {
                using (var response = await client.GetAsync(Paths[index], HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
                {
                    http = (int)response.StatusCode;
                    if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
                        return ("authorization_rejected", none, false, http, "not_read");
                    if (response.StatusCode == HttpStatusCode.NotFound) return ("endpoint_unavailable", none, false, http, "not_read");
                    if (!response.IsSuccessStatusCode) return ("http_error", none, false, http, "not_read");
                    if (response.Content == null) return ("unknown", none, false, http, "empty");
                    var body = await ReadLocalJsonAsync(response.Content, 32768, token).ConfigureAwait(false);
                    var status = ClassifyBody(index == 0, body, out var evidence);
                    var queueEligible = index == 0 && (evidence == LeagueStartupLoginEvidence.InProgress ||
                        evidence == none && (status == "not_succeeded" || body.Trim() == "null"));
                    return (status, evidence, queueEligible, http, includeShape ? ResponseShape(body) : null);
                }
            }
            catch (OperationCanceledException) { return ("timeout", none, false, http, "unreadable"); }
            catch (HttpRequestException) { return ("transport_error", none, false, http, "unreadable"); }
            catch (Exception) { return ("unknown", none, false, http, "unreadable"); }
        }

        private static async Task<(LeagueLoginQueueObservation Observation, int? Http, string Shape)> ReadLoginQueueAsync(
            HttpClient client, CancellationToken token, bool includeShape)
        {
            int? http = null;
            try
            {
                using (var response = await client.GetAsync(LoginQueue, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
                {
                    http = (int)response.StatusCode;
                    if (!response.IsSuccessStatusCode) return (null, http, "not_read");
                    if (response.Content == null) return (null, http, "empty");
                    var body = await ReadLocalJsonAsync(response.Content, 4096, token).ConfigureAwait(false);
                    return (ParseLoginQueue(body), http, includeShape ? ResponseShape(body) : null);
                }
            }
            catch (Exception error) when (error is OperationCanceledException || error is HttpRequestException ||
                error is IOException || error is InvalidDataException || error is InvalidOperationException ||
                error is DecoderFallbackException) { return (null, http, "unreadable"); }
        }

        private static string ResponseShape(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return "empty";
            try
            {
                var value = new JavaScriptSerializer { MaxJsonLength = 32768, RecursionLimit = 24 }.DeserializeObject(body);
                return value == null ? "null" : value is Dictionary<string, object> ? "object" :
                    value is object[] ? "array" : value is bool ? "boolean" : "scalar";
            }
            catch (ArgumentException) { return "invalid_json"; }
            catch (InvalidOperationException) { return "invalid_json"; }
        }

        private static void AppendRequestEvidence(StringBuilder report, string fixedRoute, int? http, long elapsedMs, string shape)
        {
            report.Append("StartupRequest=GET;Route=").Append(fixedRoute).Append(";HttpStatus=")
                .Append(http?.ToString(CultureInfo.InvariantCulture) ?? "unavailable")
                .Append(";ElapsedMs=").Append(elapsedMs.ToString(CultureInfo.InvariantCulture))
                .Append(";Shape=").AppendLine(shape);
        }

        private static async Task<string> ReadLocalJsonAsync(HttpContent content, int limit, CancellationToken token)
        {
            var bytes = await CancelableHttpContentReader.ReadBytesAsync(content, token, limit).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var offset = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf ? 3 : 0;
            // A repaired replacement character could turn a damaged response into apparently valid evidence.
            return StrictUtf8.GetString(bytes, offset, bytes.Length - offset);
        }

        private static LeagueLoginQueueObservation ParseLoginQueue(string body)
        {
            if (string.IsNullOrWhiteSpace(body) || body.Length > 4096) return null;
            try
            {
                var row = new JavaScriptSerializer { MaxJsonLength = 4096, RecursionLimit = 8 }
                    .DeserializeObject(body) as Dictionary<string, object>;
                if (row == null) return null;
                var position = QueueMetric(row, "estimatedPositionInQueue", "maxDisplayedPosition", true);
                var wait = QueueMetric(row, "approximateWaitTimeSeconds", "maxDisplayedWaitTimeSeconds", false);
                return position.HasValue || wait.HasValue ? new LeagueLoginQueueObservation(position, wait) : null;
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private static (int, bool)? QueueMetric(Dictionary<string, object> row, string field, string limit, bool whole)
        {
            var actual = QueueNumber(row, field, whole);
            if (!actual.HasValue) return null;
            var cap = QueueNumber(row, limit, whole);
            if (cap.HasValue && actual.Value > cap.Value) return ((int)Math.Floor(cap.Value), true);
            return ((int)Math.Ceiling(actual.Value), false);
        }

        private static double? QueueNumber(Dictionary<string, object> row, string key, bool whole)
        {
            if (!row.TryGetValue(key, out var raw) || !(raw is int || raw is long || raw is decimal || raw is double)) return null;
            var value = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
            return value >= 0 && value <= int.MaxValue && (!whole || value == Math.Truncate(value)) ? (double?)value : null;
        }

        internal static async Task CaptureAsync(HttpClient client, StringBuilder builder, CancellationToken token)
        {
            await ObserveAsync(client, token, report: builder).ConfigureAwait(false);
        }

        internal static async Task<LeagueStartupProbeResult> ObserveAsync(HttpClient client,
            CancellationToken token, Func<bool> isCurrent = null, StringBuilder report = null)
        {
            var results = new string[Paths.Length];
            var elapsed = new long?[Paths.Length];
            var requestEvidence = report == null ? null : new StringBuilder();
            const LeagueStartupLoginEvidence none = LeagueStartupLoginEvidence.None;
            var loginEvidence = none;
            var queueEligible = false;
            var blocked = false;
            var observed = 0;
            var watch = Stopwatch.StartNew();
            for (var index = 0; index < Paths.Length; index++)
            {
                if (isCurrent != null && !isCurrent())
                    return new LeagueStartupProbeResult(LeagueStartupProbeOutcome.ConnectionChanged);
                var attempted = !blocked && !token.IsCancellationRequested;
                var started = watch.ElapsedMilliseconds;
                var (result, evidence, canReadQueue, http, shape) = attempted ?
                    await ReadAsync(client, index, token, requestEvidence != null).ConfigureAwait(false) :
                    (blocked ? "not_run_authorization_rejected" : "not_run_deadline", none, false, (int?)null, (string)null);
                if (index == 0) { loginEvidence = evidence; queueEligible = canReadQueue; }
                if (result == "authorization_rejected") blocked = true;
                if (result == "succeeded" || result == "not_succeeded" || result == "ready" || result == "not_ready") observed++;
                results[index] = result;
                if (attempted)
                {
                    var duration = watch.ElapsedMilliseconds - started;
                    elapsed[index] = duration;
                    if (requestEvidence != null) AppendRequestEvidence(requestEvidence, Paths[index], http, duration, shape);
                }
            }
            if (isCurrent != null && !isCurrent())
                return new LeagueStartupProbeResult(LeagueStartupProbeOutcome.ConnectionChanged);
            LeagueLoginQueueObservation loginQueue = null;
            if (queueEligible && !blocked && !token.IsCancellationRequested)
            {
                var started = watch.ElapsedMilliseconds;
                var (queue, http, shape) = await ReadLoginQueueAsync(client, token, requestEvidence != null).ConfigureAwait(false);
                loginQueue = queue;
                if (requestEvidence != null) AppendRequestEvidence(requestEvidence, LoginQueue, http, watch.ElapsedMilliseconds - started, shape);
                if (isCurrent != null && !isCurrent())
                    return new LeagueStartupProbeResult(LeagueStartupProbeOutcome.ConnectionChanged);
            }
            var snapshot = new LeagueStartupProbeResult(LeagueStartupProbeOutcome.Observed, results, loginEvidence, loginQueue, elapsed);
            if (report != null)
            {
                // A connection change discards the whole observation, including
                // per-stage text; do not leave stale partial rows in the report.
                for (var index = 0; index < results.Length; index++)
                {
                    report.Append(Labels[index]).Append('=').AppendLine(results[index]);
                    report.Append(Labels[index]).Append("ElapsedMs=").AppendLine(
                        elapsed[index]?.ToString(CultureInfo.InvariantCulture) ?? "unknown");
                }
                report.Append(requestEvidence);
                report.Append("StartupProbe=").AppendLine(blocked ? "authorization_rejected" :
                    observed == Paths.Length ? "complete" : "partial");
                report.Append("StartupAssessment=").AppendLine(snapshot.Assessment);
                if (loginEvidence != none) report.Append("StartupLoginEvidence=").AppendLine(loginEvidence.ToString());
                if (loginQueue != null) report.AppendLine("StartupLoginQueue=reported");
                report.Append("StartupProbeElapsedMs=").AppendLine(watch.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture));
            }
            return snapshot;
        }

        internal static string Assess(string[] results)
        {
            if (results == null || results.Length != 4) return "insufficient_evidence";
            foreach (var result in results)
                if (result == "authorization_rejected") return "authorization_rejected";
            if (results[0] == "not_succeeded") return "login_not_succeeded";
            if (results[0] != "succeeded") return "login_unconfirmed";
            if (results[1] == "not_ready") return "platform_config_not_ready";
            if (results[1] != "ready") return "platform_config_unconfirmed";
            if (results[2] == "not_ready") return "settings_not_ready";
            if (results[2] != "ready") return "settings_unconfirmed";
            if (results[3] == "not_ready") return "summoner_not_ready";
            if (results[3] != "ready") return "summoner_unconfirmed";
            return "readiness_observed";
        }

        private sealed class FixtureHandler : HttpMessageHandler
        {
            internal readonly List<string> Seen = new List<string>();
            internal bool Reject;
            internal bool MissingConfig, RejectConfig, OversizedLogin, AllReady;
            internal string LoginBody, QueueBody;
            internal byte[] LoginBytes, QueueBytes;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Require(request.Method == HttpMethod.Get && request.Content == null);
                Seen.Add(request.RequestUri.AbsolutePath);
                var response = new HttpResponseMessage(Reject || RejectConfig && request.RequestUri.AbsolutePath == Config ? HttpStatusCode.Unauthorized :
                    MissingConfig && request.RequestUri.AbsolutePath == Config ? HttpStatusCode.NotFound : HttpStatusCode.OK);
                response.Content = new StringContent(request.RequestUri.AbsolutePath == LoginQueue ? QueueBody ?? "null" :
                    OversizedLogin && Seen.Count == 1 ? new string('x', 32769) : Seen.Count == 1 ?
                    LoginBody ?? "{\"state\":\"SUCCEEDED\",\"puuid\":\"fixture-private\",\"token\":\"fixture-secret\"}" :
                    Seen.Count == 2 && !AllReady ? "false" : "true");
                var raw = request.RequestUri.AbsolutePath == Login ? LoginBytes :
                    request.RequestUri.AbsolutePath == LoginQueue ? QueueBytes : null;
                if (raw != null)
                {
                    response.Content.Dispose();
                    response.Content = new ByteArrayContent(raw);
                }
                return Task.FromResult(response);
            }
        }

        internal static void ValidateForSmokeTest()
        {
            Require(LauncherCount(new int?[] { 1, 2, 1 }, 1, value => value) == 2 &&
                LauncherCount(new int?[] { 2, 3 }, 1, value => value) == 0 &&
                LauncherCount(new int?[] { 1, null }, 1, value => value) == null &&
                LauncherCount(Array.Empty<int?>(), null, value => value) == null);
            Require(ClassifyBody(true, "{\"state\":\"SUCCEEDED\"}") == "succeeded");
            Require(ClassifyBody(true, "{\"state\":\"unknown-private-value\"}") == "unknown" &&
                ClassifyBody(true, "{\"state\":\"FAILED\"}") == "not_succeeded");
            Require(ClassifyBody(true, "{\"state\":true}") == "unknown");
            Require(ClassifyBody(false, "\"true\"") == "unknown" && ClassifyBody(false, "false") == "not_ready");
            Require(ClassifyBody(true, "{\"state\":\"IN_PROGRESS\"}", out var evidence) == "not_succeeded" &&
                evidence == LeagueStartupLoginEvidence.InProgress);
            Require(ClassifyBody(true, "{\"state\":\"SUCCEEDED\",\"error\":{\"messageId\":\"PLATFORM_SHUT_DOWN_WARNING\"}}", out evidence) == "succeeded" &&
                evidence == LeagueStartupLoginEvidence.PlatformShutdownWarning);
            Require(ClassifyBody(true, "{\"state\":\"IN_PROGRESS\",\"error\":{\"messageId\":\"ACCOUNT_BANNED\"}}", out evidence) == "not_succeeded" &&
                evidence == LeagueStartupLoginEvidence.AccountBanned);
            Require(ClassifyBody(true, "{\"error\":{\"messageId\":\"LEAGUE_TOKEN_EXPIRED\"}}", out evidence) == "unknown" &&
                evidence == LeagueStartupLoginEvidence.SessionExpired);
            Require(ClassifyBody(false, "{\"error\":{\"messageId\":\"LEAGUE_TOKEN_EXPIRED\"}}", out evidence) == "unknown" &&
                evidence == LeagueStartupLoginEvidence.None);
            Require(ClassifyBody(true, "{\"error\":{\"messageId\":\"PLATFORM_SHUT_DOWN\"}}", out evidence) == "unknown" &&
                evidence == LeagueStartupLoginEvidence.PlatformShutdown);
            foreach (var gate in new[] { "LOGGED_IN_ELSEWHERE", "PLATFORM_SHUT_DOWN", "LEAGUE_TOKEN_EXPIRED", "ACCOUNT_BANNED" })
            {
                var body = "{\"state\":\"SUCCEEDED\",\"error\":{\"messageId\":\"" + gate + "\"}}";
                var status = ClassifyBody(true, body);
                Require(status == "not_succeeded" &&
                    Assess(new[] { status, "ready", "ready", "ready" }) == "login_not_succeeded");
            }
            Require(ClassifyBody(true, "{\"state\":\"SUCCEEDED\",\"error\":{}}") == "unknown" &&
                ClassifyBody(true, "{\"state\":\"SUCCEEDED\",\"error\":null}") == "succeeded");
            Require(Assess(new[] { "succeeded", "ready", "ready", "ready" }) == "readiness_observed");
            Require(Assess(new[] { "succeeded", "ready", "not_ready", "unknown" }) == "settings_not_ready");
            Require(Assess(new[] { "unknown", "ready", "ready", "ready" }) == "login_unconfirmed");
            using (var handler = new FixtureHandler())
            using (var client = new HttpClient(handler) { BaseAddress = new Uri("https://127.0.0.1/") })
            {
                var output = new StringBuilder();
                CaptureAsync(client, output, CancellationToken.None).GetAwaiter().GetResult();
                var text = output.ToString();
                Require(handler.Seen.Count == 4 && handler.Seen[0] == Login && handler.Seen[3] == Summoner &&
                    text.Contains("StartupAssessment=platform_config_not_ready") && !text.Contains("fixture-private") &&
                    !text.Contains("fixture-secret") && text.Contains("StartupProbe=complete") &&
                    text.Contains("StartupPlatformConfigElapsedMs="));
                handler.Seen.Clear(); handler.MissingConfig = true; output.Clear();
                CaptureAsync(client, output, CancellationToken.None).GetAwaiter().GetResult();
                Require(handler.Seen.Count == 4 && output.ToString().Contains("StartupPlatformConfig=endpoint_unavailable") &&
                    output.ToString().Contains("StartupAssessment=platform_config_unconfirmed") &&
                    output.ToString().Contains("StartupProbe=partial"));
                handler.Seen.Clear(); handler.MissingConfig = false; handler.OversizedLogin = true; output.Clear();
                CaptureAsync(client, output, CancellationToken.None).GetAwaiter().GetResult();
                Require(handler.Seen.Count == 4 && output.ToString().Contains("StartupLogin=unknown") &&
                    output.ToString().Contains("StartupAssessment=login_unconfirmed"));
                handler.Seen.Clear(); handler.OversizedLogin = false; handler.Reject = true; output.Clear();
                CaptureAsync(client, output, CancellationToken.None).GetAwaiter().GetResult();
                Require(handler.Seen.Count == 1 && output.ToString().Contains("StartupAssessment=authorization_rejected"));
                handler.Seen.Clear(); output.Clear();
                CaptureAsync(client, output, new CancellationToken(true)).GetAwaiter().GetResult();
                Require(handler.Seen.Count == 0 && output.ToString().Contains("not_run_deadline") &&
                    output.ToString().Contains("StartupLoginElapsedMs=unknown"));

                handler.Reject = false;
                var changed = ObserveAsync(client, CancellationToken.None, () => handler.Seen.Count == 0)
                    .GetAwaiter().GetResult();
                Require(handler.Seen.Count == 1 && changed.Outcome == LeagueStartupProbeOutcome.ConnectionChanged &&
                    changed.Stages.Count == 0);

                handler.Seen.Clear();
                var changedReport = new StringBuilder("existing diagnostic rows");
                changed = ObserveAsync(client, CancellationToken.None, () => handler.Seen.Count < 4, changedReport)
                    .GetAwaiter().GetResult();
                Require(handler.Seen.Count == 4 && changed.Outcome == LeagueStartupProbeOutcome.ConnectionChanged &&
                    changed.Stages.Count == 0 && changedReport.ToString() == "existing diagnostic rows");

                handler.Seen.Clear(); handler.AllReady = true;
                var ready = ObserveAsync(client, CancellationToken.None, () => true).GetAwaiter().GetResult();
                Require(ready.Outcome == LeagueStartupProbeOutcome.Observed && ready.Assessment == "readiness_observed" &&
                    ready.Stages.Count == 4 && ready.Stages[0] == "succeeded" && ready.Stages[3] == "ready" &&
                    ready.StageElapsedMs.Count == 4 && ready.StageElapsedMs[0].HasValue && ready.StageElapsedMs[3].HasValue);

                handler.Seen.Clear();
                handler.LoginBytes = Encoding.UTF8.GetBytes("\uFEFF{\"state\":\"SUCCEEDED\",\"details\":\"正常🐝�\"}");
                Require(ObserveAsync(client, CancellationToken.None).GetAwaiter().GetResult().Assessment == "readiness_observed");
                handler.Seen.Clear();
                handler.LoginBytes = Encoding.UTF8.GetBytes("{\"state\":\"SUCCEEDED\",\"details\":\"~\"}");
                handler.LoginBytes[Array.IndexOf(handler.LoginBytes, (byte)'~')] = 0xff;
                var damaged = ObserveAsync(client, CancellationToken.None).GetAwaiter().GetResult();
                Require(handler.Seen.Count == 4 && damaged.Assessment == "login_unconfirmed" &&
                    damaged.LoginQueue == null && damaged.Stages[3] == "ready");
                handler.LoginBytes = null;

                handler.Seen.Clear(); output.Clear();
                handler.LoginBody = "{\"state\":\"FAILED\",\"error\":{\"messageId\":\"LOGGED_IN_ELSEWHERE\",\"details\":\"fixture-secret\"}}";
                var failure = ObserveAsync(client, CancellationToken.None, () => true, output).GetAwaiter().GetResult();
                Require(failure.Assessment == "login_not_succeeded" && failure.LoginEvidence == LeagueStartupLoginEvidence.LoggedInElsewhere &&
                    output.ToString().Contains("StartupLoginEvidence=LoggedInElsewhere") && !output.ToString().Contains("fixture-secret"));

                handler.Seen.Clear(); output.Clear();
                handler.LoginBody = "{\"state\":\"fixture-state\",\"error\":{\"messageId\":\"fixture-message-id\"}}";
                CaptureAsync(client, output, CancellationToken.None).GetAwaiter().GetResult();
                Require(output.ToString().Contains("StartupLoginEvidence=UnrecognizedError") &&
                    !output.ToString().Contains("fixture-message-id") && !output.ToString().Contains("fixture-state"));
                Require(handler.Seen.Count == 4);

                handler.Seen.Clear(); output.Clear();
                handler.LoginBody = "{\"state\":\"future-fixture-phase\"}";
                handler.QueueBody = "{\"estimatedPositionInQueue\":42}";
                var future = ObserveAsync(client, CancellationToken.None, () => true, output).GetAwaiter().GetResult();
                Require(handler.Seen.Count == 4 && future.Assessment == "login_unconfirmed" &&
                    future.LoginQueue == null && !output.ToString().Contains("future-fixture-phase"));

                foreach (var malformed in new[] { "{}", "{\"messageId\":42}", "\"fixture-malformed-error\"" })
                {
                    handler.Seen.Clear(); output.Clear();
                    handler.LoginBody = "{\"state\":\"IN_PROGRESS\",\"error\":" + malformed + "}";
                    var uncertain = ObserveAsync(client, CancellationToken.None, () => true, output).GetAwaiter().GetResult();
                    Require(handler.Seen.Count == 4 && uncertain.LoginEvidence == LeagueStartupLoginEvidence.UnrecognizedError &&
                        uncertain.LoginQueue == null && !output.ToString().Contains("fixture-malformed-error"));
                }

                handler.Seen.Clear(); output.Clear();
                handler.LoginBody = "{\"state\":\"IN_PROGRESS\",\"error\":null}";
                handler.QueueBody = "{\"estimatedPositionInQueue\":432123,\"maxDisplayedPosition\":1000," +
                    "\"approximateWaitTimeSeconds\":72.5,\"puuid\":\"fixture-secret\"}";
                var queued = ObserveAsync(client, CancellationToken.None, () => true, output).GetAwaiter().GetResult();
                Require(handler.Seen.Count == 5 && handler.Seen[4] == LoginQueue && queued.Stages.Count == 4 &&
                    queued.LoginQueue?.Position?.Value == 1000 && queued.LoginQueue.Position.Value.Capped &&
                    queued.LoginQueue.WaitSeconds?.Value == 73 && !queued.LoginQueue.WaitSeconds.Value.Capped &&
                    queued.Assessment == "login_not_succeeded" && output.ToString().Contains("StartupLoginQueue=reported") &&
                    output.ToString().Contains("StartupRequest=GET;Route=" + LoginQueue + ";HttpStatus=200;ElapsedMs=") &&
                    output.ToString().Contains(";Shape=object") &&
                    !output.ToString().Contains("432123") && !output.ToString().Contains("fixture-secret"));

                handler.Seen.Clear();
                handler.QueueBytes = Encoding.UTF8.GetBytes("{\"estimatedPositionInQueue\":42,\"details\":\"~\"}");
                handler.QueueBytes[Array.IndexOf(handler.QueueBytes, (byte)'~')] = 0xff;
                queued = ObserveAsync(client, CancellationToken.None).GetAwaiter().GetResult();
                Require(handler.Seen.Count == 5 && queued.Assessment == "login_not_succeeded" &&
                    queued.LoginQueue == null && queued.LoginEvidence == LeagueStartupLoginEvidence.InProgress);
                handler.QueueBytes = null;

                handler.Seen.Clear(); handler.LoginBody = "null";
                handler.QueueBody = "{\"estimatedPositionInQueue\":\"72\",\"approximateWaitTimeSeconds\":90.7,\"maxDisplayedWaitTimeSeconds\":60.5}";
                queued = ObserveAsync(client, CancellationToken.None).GetAwaiter().GetResult();
                Require(handler.Seen.Count == 5 && queued.Assessment == "login_unconfirmed" &&
                    !queued.LoginQueue.Position.HasValue && queued.LoginQueue.WaitSeconds?.Value == 60 &&
                    queued.LoginQueue.WaitSeconds.Value.Capped);

                handler.Seen.Clear();
                changed = ObserveAsync(client, CancellationToken.None, () => handler.Seen.Count < 5, changedReport).GetAwaiter().GetResult();
                Require(handler.Seen.Count == 5 && changed.Outcome == LeagueStartupProbeOutcome.ConnectionChanged &&
                    changed.LoginQueue == null && changedReport.ToString() == "existing diagnostic rows");

                handler.Seen.Clear(); handler.RejectConfig = true;
                queued = ObserveAsync(client, CancellationToken.None).GetAwaiter().GetResult();
                Require(handler.Seen.Count == 2 && queued.Assessment == "authorization_rejected" && queued.LoginQueue == null &&
                    queued.StageElapsedMs[0].HasValue && queued.StageElapsedMs[1].HasValue &&
                    !queued.StageElapsedMs[2].HasValue && !queued.StageElapsedMs[3].HasValue);
                var ui = UiTextCatalog.Load();
                var projected = new FACM.League.LeagueStartupDiagnosticUi(ui, queued);
                var untimed = new FACM.League.LeagueStartupDiagnosticUi(ui,
                    new LeagueStartupProbeResult(LeagueStartupProbeOutcome.Observed,
                        new[] { "unknown", "authorization_rejected", "not_run_authorization_rejected", "not_run_authorization_rejected" }));
                var budget = new FACM.League.LeagueStartupDiagnosticUi(ui,
                    new LeagueStartupProbeResult(LeagueStartupProbeOutcome.Observed,
                        new[] { "succeeded", "ready", "not_run_deadline", "not_run_deadline" }));
                Require(projected.Rows[0] != untimed.Rows[0] && projected.Rows[3] == untimed.Rows[3] &&
                    projected.Rows[3].EndsWith(ui.Get(UiTextKeys.LeagueStartupSkippedAfterRejection), StringComparison.Ordinal) &&
                    budget.Rows[3].EndsWith(ui.Get(UiTextKeys.LeagueStartupSkippedDeadline), StringComparison.Ordinal) &&
                    budget.Summary == ui.Get(UiTextKeys.LeagueStartupBudgetExhausted));

                output.Clear();
                handler.Seen.Clear();
                CaptureAsync(client, output, CancellationToken.None).GetAwaiter().GetResult();
                var rejection = output.ToString();
                Require(rejection.Contains("StartupRequest=GET;Route=" + Login + ";HttpStatus=200;ElapsedMs=") &&
                    rejection.Contains(";Shape=null") &&
                    rejection.Contains("StartupRequest=GET;Route=" + Config + ";HttpStatus=401;ElapsedMs=") &&
                    rejection.Contains(";Shape=not_read") &&
                    !rejection.Contains("StartupRequest=GET;Route=" + Settings) &&
                    !rejection.Contains("StartupRequest=GET;Route=" + LoginQueue));

                handler.Seen.Clear(); handler.RejectConfig = false; handler.QueueBody = new string('x', 4097);
                queued = ObserveAsync(client, CancellationToken.None).GetAwaiter().GetResult();
                Require(handler.Seen.Count == 5 && queued.Assessment == "login_unconfirmed" && queued.LoginQueue == null);
            }
            Require(ParseLoginQueue("{}") == null && ParseLoginQueue("null") == null &&
                ParseLoginQueue("{\"estimatedPositionInQueue\":-1,\"approximateWaitTimeSeconds\":true}") == null &&
                ParseLoginQueue("{\"estimatedPositionInQueue\":2147483648,\"approximateWaitTimeSeconds\":\"15\"}") == null &&
                ParseLoginQueue("{\"estimatedPositionInQueue\":0,\"approximateWaitTimeSeconds\":0}").Position?.Value == 0);
        }

        private static void Require(bool condition)
        {
            if (!condition) throw new InvalidOperationException("League startup diagnostic projection failed.");
        }
    }
}
