using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FACM.AppHost.Modules;
using FACM.Services;

namespace FACM.League
{
    internal static class LeagueClientSmokeTest
    {
        public static void Validate()
        {
            ValidateLockfileParser();
            ValidateSharedLockfileRead();
            ValidateCommandLineParser();
            ValidateDiscoveryCandidateEvidence();
            ValidateSessionRefreshBoundary();
            ValidatePhaseTimeoutRecoveryBoundary();
            using (var pool = new LeagueSessionHttpClientPool())
            using (var handler = pool.CreateHandler())
                Require(!handler.UseProxy && !handler.AllowAutoRedirect,
                    "Local session traffic must not use system proxies or follow redirects.");
            ValidateLateStartRediscoveryBoundary();
            ValidateSessionHttpClientRetirementBoundary();
            ValidateDisconnectedModuleIsNonFatal();
            ValidateStartupDiagnosticCancellation();
            ValidateOptionalNoticeTransport();
        }

        private static void ValidateLockfileParser()
        {
            LeagueClientSession session;
            Require(
                LeagueClientSessionParser.TryParseLockfile(
                    "LeagueClientUx:4321:54321:secret-token:https",
                    out session),
                "LeagueClient lockfile parser rejected a valid lockfile.");
            Require(session.Port == 54321, "LeagueClient lockfile parser lost app port.");
            Require(session.ProcessId == 4321, "LeagueClient lockfile parser lost process id.");
            Require(session.BaseUri.ToString() == "https://127.0.0.1:54321/", "LeagueClient lockfile parser produced the wrong loopback BaseUri.");
            Require(session.Source == "lockfile", "LeagueClient lockfile parser lost discovery source.");

            var auth = LeagueClientSessionParser.CreateBasicAuthorizationParameter(session);
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(auth));
            Require(decoded == "riot:secret-token", "LeagueClient Basic Auth formation changed unexpectedly.");

            Require(
                !LeagueClientSessionParser.TryParseLockfile("LeagueClientUx:1:not-a-port:token:https", out session),
                "LeagueClient lockfile parser accepted an invalid port.");
            Require(
                !LeagueClientSessionParser.TryParseLockfile("LeagueClientUx:1:70000:token:https", out session),
                "LeagueClient lockfile parser accepted an out-of-range port.");
            Require(
                !LeagueClientSessionParser.TryParseLockfile("LeagueClientUx:1:12345", out session),
                "LeagueClient lockfile parser accepted a malformed lockfile.");
            Require(
                !LeagueClientSessionParser.TryParseLockfile("LeagueClientUx:1:12345:token:ftp", out session),
                "LeagueClient lockfile parser accepted an unsupported protocol.");
        }

        private static void ValidateSharedLockfileRead()
        {
            var path = Path.Combine(Path.GetTempPath(), "facm-league-lockfile-" + Guid.NewGuid().ToString("N") + ".txt");
            const string expected = "LeagueClientUx:4321:54321:secret-token:https";
            try
            {
                using (var owner = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.ReadWrite))
                {
                    var payload = Encoding.UTF8.GetBytes(expected);
                    owner.Write(payload, 0, payload.Length);
                    owner.Flush(true);

                    string content;
                    Require(
                        ResilientLeagueClientSessionDiscovery.TryReadSharedText(path, out content),
                        "LeagueClient active lockfile could not be read with compatible sharing.");
                    Require(content == expected, "LeagueClient active lockfile shared read changed its content.");
                }
            }
            finally
            {
                try { if (File.Exists(path)) File.Delete(path); }
                catch { }
            }
        }

        private static void ValidateCommandLineParser()
        {
            LeagueClientSession session;
            Require(
                LeagueClientSessionParser.TryParseCommandLine(
                    "LeagueClientUx.exe --app-port=55123 --remoting-auth-token=abc123 --app-pid=7711 --rso-platform-id=HN1 --region=HN1",
                    out session),
                "LeagueClient command-line parser rejected the Akari-compatible credential shape.");
            Require(session.Port == 55123, "LeagueClient command-line parser lost app port.");
            Require(session.ProcessId == 7711, "LeagueClient command-line parser lost app pid.");
            Require(session.PlatformId == "HN1", "LeagueClient command-line parser lost platform id.");
            Require(session.Region == "HN1", "LeagueClient command-line parser lost region.");
            Require(session.Source == "command-line", "LeagueClient command-line parser lost discovery source.");

            const string withRiot = "LeagueClientUx.exe --app-port=55123 --remoting-auth-token=abc123 " +
                "--riotclient-app-port=63001 --riotclient-auth-token=riot-local-token";
            LeagueClientSession riot;
            Require(LeagueClientSessionParser.TryParseRiotClientCommandLine(withRiot, out riot) &&
                    riot.Port == 63001 && riot.Protocol == "https" && riot.BaseUri.Host == "127.0.0.1" &&
                    Encoding.UTF8.GetString(Convert.FromBase64String(
                        LeagueClientSessionParser.CreateBasicAuthorizationParameter(riot))) == "riot:riot-local-token",
                "Akari Riot Client UX parameters must resolve only to authenticated loopback.");
            Require(LeagueRiotClientSessionDiscovery.TryParseMatchingCommandLine(withRiot,
                    new LeagueClientSession("LeagueClientUx", 0, 55123, "abc123", "https", "smoke"), out riot),
                "Riot Client discovery must match the active LCU credentials before accepting Riot credentials.");
            Require(!LeagueRiotClientSessionDiscovery.TryParseMatchingCommandLine(withRiot,
                    new LeagueClientSession("LeagueClientUx", 0, 55123, "other-session", "https", "smoke"), out riot),
                "A different LCU session must not reuse another Riot Client's token.");
            Require(LeagueClientSessionParser.TryParseRiotClientCommandLine(
                    "--riotclient-app-port=63001 --riotclient-auth-token=base64+/=", out riot),
                "Riot UX command-line authentication must not assume URL-safe token characters.");
            Require(!LeagueClientSessionParser.TryParseRiotClientCommandLine(
                    "--riotclient-app-port=70000 --riotclient-auth-token=abc", out riot) &&
                    !LeagueClientSessionParser.TryParseRiotClientCommandLine(
                    "--riotclient-app-port=63001 --riotclient-auth-token=\\bad", out riot) &&
                    !LeagueClientSessionParser.TryParseRiotClientCommandLine(
                    "--app-port=63001 --remoting-auth-token=lcu-only", out riot),
                "Malformed or LCU-only parameters must not fabricate Riot authentication.");
        }

        private static void ValidateDiscoveryCandidateEvidence()
        {
            var live = new HashSet<int> { 42, 43 };
            var listeners = new Dictionary<int, HashSet<int>>
            {
                { 51001, new HashSet<int> { 42 } },
                { 51002, new HashSet<int> { 99 } }
            };
            var active = new LeagueClientSession("LeagueClientUx", 43, 51001, "fixture", "https", "command-line");
            var stale = new LeagueClientSession("LeagueClient", 44, 51001, "fixture", "https", "lockfile");
            var wrongOwner = new LeagueClientSession("LeagueClient", 42, 51002, "fixture", "https", "lockfile");
            var noListener = new LeagueClientSession("LeagueClient", 42, 51003, "fixture", "https", "lockfile");
            var invalidPid = new LeagueClientSession("LeagueClient", 0, 51001, "fixture", "https", "lockfile");
            Require(ResilientLeagueClientSessionDiscovery.CandidateStatus(active, live, listeners) == "listener_owned",
                "Active LCU listener rejected.");
            Require(ResilientLeagueClientSessionDiscovery.CandidateStatus(stale, live, listeners) == "stale_pid",
                "Stale lockfile PID accepted.");
            Require(ResilientLeagueClientSessionDiscovery.CandidateStatus(wrongOwner, live, listeners) == "listener_owner_mismatch",
                "Unrelated listener accepted.");
            Require(ResilientLeagueClientSessionDiscovery.CandidateStatus(noListener, live, listeners) == "not_listening",
                "Missing listener accepted.");
            Require(ResilientLeagueClientSessionDiscovery.CandidateStatus(invalidPid, live, listeners) == "invalid_lockfile_pid",
                "Invalid lockfile PID accepted.");
            Require(ResilientLeagueClientSessionDiscovery.CandidateStatus(active, live, null) == "listener_unknown",
                "Unavailable listener enumeration was not distinguished.");
            var exception = new System.Net.Http.HttpRequestException("fixture",
                new System.Net.WebException("fixture",
                    new System.Net.Sockets.SocketException(10061), System.Net.WebExceptionStatus.ConnectFailure, null));
            var outcome = LeagueClientApiClient.DescribeConnectionFailure(exception);
            Require(outcome.Contains("ConnectFailure") && outcome.Contains("10061") && !outcome.Contains("fixture"),
                "LCU diagnostic did not preserve sanitized socket evidence.");
        }

        private static void ValidateSessionRefreshBoundary()
        {
            var first = new LeagueClientSession("LeagueClientUx", 1, 50001, "one", "https", "test");
            var second = new LeagueClientSession("LeagueClientUx", 2, 50002, "two", "https", "test");
            var discovery = new SequenceDiscovery(first, second);
            var provider = new LeagueClientSessionProvider(discovery, TimeSpan.Zero);

            var resolved = provider.GetSession();
            Require(resolved != null && resolved.Matches(first), "LeagueClient session provider did not return the first discovered session.");
            Require(discovery.Calls == 1, "LeagueClient session provider did not cache a healthy session.");
            Require(provider.GetSession().Matches(first), "LeagueClient session provider changed a cached session unexpectedly.");
            Require(discovery.Calls == 1, "LeagueClient session provider rediscovered while a cached session was still valid.");

            provider.Invalidate(first);
            var refreshed = provider.GetSession(true);
            Require(refreshed != null && refreshed.Matches(second), "LeagueClient session provider did not refresh after invalidation.");
            Require(discovery.Calls == 2, "LeagueClient session provider refresh did not invoke discovery exactly once.");
        }

        private static void ValidatePhaseTimeoutRecoveryBoundary()
        {
            var first = new LeagueClientSession("LeagueClientUx", 1, 50001, "one", "https", "test");
            var second = new LeagueClientSession("LeagueClientUx", 2, 50002, "two", "https", "test");
            var discovery = new SequenceDiscovery(first, second);
            var provider = new LeagueClientSessionProvider(discovery, TimeSpan.Zero);
            provider.GetSession();
            provider.ReportPhaseTimeout(first);
            Require(provider.GetSession().Matches(first) && discovery.Calls == 1,
                "A single phase timeout must preserve the session for recovery.");
            provider.ReportPhaseSuccess(first);
            provider.ReportPhaseTimeout(first);
            Require(provider.GetSession().Matches(first), "A successful phase read must reset timeout evidence.");
            provider.ReportPhaseTimeout(first);
            Require(provider.GetSession().Matches(second) && discovery.Calls == 2,
                "Repeated phase timeouts must allow rediscovery after a stale session.");
            provider.ReportPhaseTimeout(first);
            Require(provider.GetSession().Matches(second), "Stale timeout evidence must not affect the new session.");
        }

        private static void ValidateLateStartRediscoveryBoundary()
        {
            var later = new LeagueClientSession("LeagueClientUx", 3, 50003, "late", "https", "test-late-start");
            var discovery = new SequenceDiscovery(null, later);
            var provider = new LeagueClientSessionProvider(discovery, TimeSpan.Zero);

            var beforeLeagueStarts = provider.GetSession();
            Require(beforeLeagueStarts == null, "LeagueClient late-start smoke unexpectedly found a session before League started.");
            Require(discovery.Calls == 1, "LeagueClient late-start smoke did not perform the first discovery attempt.");

            var afterLeagueStarts = provider.GetSession();
            Require(afterLeagueStarts != null && afterLeagueStarts.Matches(later),
                "LeagueClient session provider did not rediscover after an earlier no-session result.");
            Require(discovery.Calls == 2,
                "LeagueClient late-start rediscovery did not invoke discovery exactly once after League became available.");
        }

        private static void ValidateSessionHttpClientRetirementBoundary()
        {
            var first = new LeagueClientSession("LeagueClientUx", 11, 50101, "one", "https", "lease-test");
            var second = new LeagueClientSession("LeagueClientUx", 12, 50102, "two", "https", "lease-test");
            var pool = new LeagueSessionHttpClientPool();
            try
            {
                var firstLease = pool.Acquire(first);
                Require(pool.OutstandingLeaseCountForSmokeTest == 1, "LCU client lease pool lost the first active request.");
                Require(pool.RetiredClientCountForSmokeTest == 0, "LCU client lease pool retired a healthy current client.");

                using (var secondLease = pool.Acquire(second))
                {
                    Require(pool.OutstandingLeaseCountForSmokeTest == 2, "LCU client lease pool lost an in-flight request across session rotation.");
                    Require(pool.RetiredClientCountForSmokeTest == 1, "LCU client lease pool did not retain the old client while it was still in flight.");
                }

                Require(pool.RetiredClientCountForSmokeTest == 1,
                    "LCU client lease pool disposed an old client before its final request released it.");
                firstLease.Dispose();
                Require(pool.RetiredClientCountForSmokeTest == 0,
                    "LCU client lease pool retained a drained old session client for process lifetime.");
                Require(pool.OutstandingLeaseCountForSmokeTest == 0,
                    "LCU client lease pool leaked an active lease after all requests completed.");

                var finalLease = pool.Acquire(first);
                pool.Dispose();
                Require(pool.RetiredClientCountForSmokeTest == 1,
                    "LCU client lease pool disposed an in-flight client during owner shutdown.");
                finalLease.Dispose();
                Require(pool.RetiredClientCountForSmokeTest == 0,
                    "LCU client lease pool retained a shutdown client after its final request completed.");
            }
            finally
            {
                pool.Dispose();
            }
        }

        private static void ValidateDisconnectedModuleIsNonFatal()
        {
            using (var module = new LeagueClientModule(new SequenceDiscovery((LeagueClientSession)null)))
            {
                module.Initialize();
                var bytes = module.TryGetBytesAsync(
                    "/lol-game-data/assets/v1/champion-summary.json",
                    CancellationToken.None).GetAwaiter().GetResult();
                Require(bytes == null, "LeagueClient module should return null when League is not running.");
                var diagnostic = module.ReadStartupDiagnosticAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(diagnostic.Outcome == LeagueStartupProbeOutcome.NoConnection && diagnostic.Stages.Count == 0,
                    "League startup diagnostic must distinguish absent local connections from failed readiness gates.");
            }
        }

        private static void ValidateStartupDiagnosticCancellation()
        {
            using (var release = new ManualResetEventSlim())
            using (var entered = new ManualResetEventSlim())
            using (var exited = new ManualResetEventSlim())
            using (var owner = new LeagueClientApiClient(new LeagueClientSessionProvider(
                new BlockingDiscovery(entered, release, exited))))
            using (var cancel = new CancellationTokenSource())
            {
                var request = owner.ReadStartupDiagnosticAsync(cancel.Token);
                try
                {
                    Require(entered.Wait(2000), "Startup diagnostic did not dispatch shared discovery.");
                    cancel.Cancel();
                    Require(SpinWait.SpinUntil(() => request.IsCompleted, 2000) && request.IsCanceled,
                        "Canceling startup diagnostics must release the UI while discovery is pending.");
                    var second = owner.ReadStartupDiagnosticAsync(CancellationToken.None).GetAwaiter().GetResult();
                    Require(second.Outcome == LeagueStartupProbeOutcome.Busy && second.Stages.Count == 0,
                        "A canceled diagnostic must not queue duplicate discovery while the first worker remains blocked.");
                }
                finally
                {
                    release.Set();
                    Require(exited.Wait(3000), "Startup diagnostic discovery fixture did not exit.");
                }
            }
        }

        private static void ValidateOptionalNoticeTransport()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var session = new LeagueClientSession("fixture", 1, ((IPEndPoint)listener.LocalEndpoint).Port,
                    "fixture", "http", "test");
                var provider = new LeagueClientSessionProvider(new SequenceDiscovery(session));
                using (var owner = new LeagueClientApiClient(provider))
                {
                    var rejected = ReplyToNoticeAsync(listener, "403 Forbidden", string.Empty);
                    var result = owner.TryGetServiceObservationAsync(LeagueServiceStatusService.ShutdownPath, 4096,
                        CancellationToken.None).GetAwaiter().GetResult();
                    rejected.GetAwaiter().GetResult();
                    Require(result == null && ReferenceEquals(provider.TryGetCachedSession(), session),
                        "Optional notice rejection invalidated the shared LCU owner.");

                    var oversized = ReplyToNoticeAsync(listener, "200 OK", new string('x', 4097));
                    result = owner.TryGetServiceObservationAsync(LeagueServiceStatusService.ShutdownPath, 4096,
                        CancellationToken.None).GetAwaiter().GetResult();
                    oversized.GetAwaiter().GetResult();
                    Require(result == null && ReferenceEquals(provider.TryGetCachedSession(), session),
                        "An oversized service notice escaped the transport bound or invalidated the owner.");
                }
            }
            finally { listener.Stop(); }
        }

        private static async Task ReplyToNoticeAsync(TcpListener listener, string status, string body)
        {
            var accept = listener.AcceptTcpClientAsync();
            using (var timeout = new CancellationTokenSource())
            {
                if (await Task.WhenAny(accept, Task.Delay(4000, timeout.Token)).ConfigureAwait(false) != accept)
                    throw new InvalidOperationException("Loopback notice fixture did not receive a request.");
                timeout.Cancel();
            }
            using (var connection = await accept.ConfigureAwait(false))
            {
                connection.ReceiveTimeout = 3000;
                connection.SendTimeout = 3000;
                using (var stream = connection.GetStream())
                using (var request = new StreamReader(stream, Encoding.ASCII, false, 1024, true))
                {
                    Require(request.ReadLine() == "GET " + LeagueServiceStatusService.ShutdownPath + " HTTP/1.1",
                        "Service notice fixture received an unexpected request.");
                    while (!string.IsNullOrEmpty(request.ReadLine())) { }
                    var response = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Length: " + body.Length +
                        "\r\nConnection: close\r\n\r\n" + body);
                    stream.Write(response, 0, response.Length);
                }
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class SequenceDiscovery : ILeagueClientSessionDiscovery
        {
            private readonly Queue<LeagueClientSession> _sessions;

            public SequenceDiscovery(params LeagueClientSession[] sessions)
            {
                _sessions = new Queue<LeagueClientSession>(sessions ?? new LeagueClientSession[0]);
            }

            public int Calls { get; private set; }

            public LeagueClientSession TryDiscover()
            {
                Calls++;
                return _sessions.Count == 0 ? null : _sessions.Dequeue();
            }
        }

        private sealed class BlockingDiscovery : ILeagueClientSessionDiscovery
        {
            private readonly ManualResetEventSlim _entered;
            private readonly ManualResetEventSlim _release;
            private readonly ManualResetEventSlim _exited;

            internal BlockingDiscovery(ManualResetEventSlim entered, ManualResetEventSlim release, ManualResetEventSlim exited)
            {
                _entered = entered;
                _release = release;
                _exited = exited;
            }

            public LeagueClientSession TryDiscover()
            {
                _entered.Set();
                try { _release.Wait(); return null; }
                finally { _exited.Set(); }
            }
        }
    }
}
