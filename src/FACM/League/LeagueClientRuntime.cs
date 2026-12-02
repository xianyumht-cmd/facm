using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FACM.Mayhem;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueClientSession
    {
        public LeagueClientSession(
            string processName,
            int processId,
            int port,
            string password,
            string protocol,
            string source,
            string platformId = null,
            string region = null)
        {
            ProcessName = string.IsNullOrWhiteSpace(processName) ? "LeagueClientUx" : processName.Trim();
            ProcessId = processId;
            Port = port;
            Password = password ?? string.Empty;
            Protocol = string.IsNullOrWhiteSpace(protocol) ? "https" : protocol.Trim().ToLowerInvariant();
            Source = string.IsNullOrWhiteSpace(source) ? "unknown" : source.Trim();
            PlatformId = string.IsNullOrWhiteSpace(platformId) ? null : platformId.Trim();
            Region = string.IsNullOrWhiteSpace(region) ? null : region.Trim();
            BaseUri = new Uri(Protocol + "://127.0.0.1:" + Port + "/", UriKind.Absolute);
        }

        public string ProcessName { get; private set; }
        public int ProcessId { get; private set; }
        public int Port { get; private set; }
        public string Password { get; private set; }
        public string Protocol { get; private set; }
        public string Source { get; private set; }
        public string PlatformId { get; private set; }
        public string Region { get; private set; }
        public Uri BaseUri { get; private set; }

        internal string IdentityKey
        {
            get { return Protocol + ":" + Port + ":" + Password; }
        }

        internal bool Matches(LeagueClientSession other)
        {
            return other != null && string.Equals(IdentityKey, other.IdentityKey, StringComparison.Ordinal);
        }
    }

    internal static class LeagueClientSessionParser
    {
        public static bool TryParseLockfile(string content, out LeagueClientSession session)
        {
            session = null;
            if (string.IsNullOrWhiteSpace(content)) return false;

            var parts = content.Trim().Split(':');
            if (parts.Length < 5) return false;

            int port;
            if (!int.TryParse(parts[2], out port) || port <= 0 || port > 65535) return false;
            if (string.IsNullOrWhiteSpace(parts[3])) return false;

            var protocol = string.IsNullOrWhiteSpace(parts[4]) ? "https" : parts[4].Trim().ToLowerInvariant();
            if (protocol != "https" && protocol != "http") return false;

            int processId;
            if (!int.TryParse(parts[1], out processId) || processId < 0) processId = 0;

            try
            {
                session = new LeagueClientSession(parts[0], processId, port, parts[3], protocol, "lockfile");
                return true;
            }
            catch
            {
                session = null;
                return false;
            }
        }

        public static bool TryParseCommandLine(string commandLine, out LeagueClientSession session)
        {
            session = null;
            if (string.IsNullOrWhiteSpace(commandLine)) return false;

            var portText = ReadArgument(commandLine, "--app-port");
            var token = ReadArgument(commandLine, "--remoting-auth-token");
            int port;
            if (!int.TryParse(portText, out port) || port <= 0 || port > 65535 || string.IsNullOrWhiteSpace(token))
                return false;

            var processIdText = ReadArgument(commandLine, "--app-pid");
            int processId;
            if (!int.TryParse(processIdText, out processId) || processId < 0) processId = 0;

            var platformId = FirstNonEmpty(
                ReadArgument(commandLine, "--rso_platform_id"),
                ReadArgument(commandLine, "--rso-platform-id"));
            var region = ReadArgument(commandLine, "--region");

            try
            {
                session = new LeagueClientSession(
                    "LeagueClientUx",
                    processId,
                    port,
                    token,
                    "https",
                    "command-line",
                    platformId,
                    region);
                return true;
            }
            catch
            {
                session = null;
                return false;
            }
        }

        internal static bool TryParseRiotClientCommandLine(string commandLine, out LeagueClientSession session)
        {
            session = null;
            var portText = ReadArgument(commandLine, "--riotclient-app-port");
            var token = ReadArgument(commandLine, "--riotclient-auth-token");
            int port;
            if (!int.TryParse(portText, out port) || port <= 0 || port > 65535 ||
                string.IsNullOrEmpty(token) || token.Length > 512 ||
                token.Any(c => c < '!' || c > '~' || c == '"' || c == '\\')) return false;
            session = new LeagueClientSession("RiotClient", 0, port, token, "https", "riot-ux-command-line");
            return true;
        }

        public static string CreateBasicAuthorizationParameter(LeagueClientSession session)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            return Convert.ToBase64String(Encoding.UTF8.GetBytes("riot:" + session.Password));
        }

        private static string ReadArgument(string commandLine, string key)
        {
            if (string.IsNullOrWhiteSpace(commandLine) || string.IsNullOrWhiteSpace(key)) return null;
            var marker = key + "=";
            var index = commandLine.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (index < 0) return null;

            var start = index + marker.Length;
            if (start >= commandLine.Length) return null;
            if (commandLine[start] == '"')
            {
                var endQuote = commandLine.IndexOf('"', start + 1);
                return endQuote > start ? commandLine.Substring(start + 1, endQuote - start - 1) : null;
            }

            var end = start;
            while (end < commandLine.Length && !char.IsWhiteSpace(commandLine[end])) end++;
            return commandLine.Substring(start, end - start).Trim().Trim('"');
        }

        private static string FirstNonEmpty(params string[] values)
        {
            if (values == null) return null;
            foreach (var value in values)
            {
                if (!string.IsNullOrWhiteSpace(value)) return value;
            }
            return null;
        }
    }

    internal interface ILeagueClientSessionDiscovery
    {
        LeagueClientSession TryDiscover();
    }

    internal sealed class ProcessLockfileLeagueClientSessionDiscovery : ILeagueClientSessionDiscovery
    {
        private static readonly string[] ProcessNames = { "LeagueClientUx", "LeagueClient" };

        public LeagueClientSession TryDiscover()
        {
            foreach (var processName in ProcessNames)
            {
                foreach (var process in Process.GetProcessesByName(processName))
                {
                    try
                    {
                        var executable = process.MainModule == null ? null : process.MainModule.FileName;
                        var directory = string.IsNullOrWhiteSpace(executable) ? null : Path.GetDirectoryName(executable);
                        var lockfile = string.IsNullOrWhiteSpace(directory) ? null : Path.Combine(directory, "lockfile");
                        if (string.IsNullOrWhiteSpace(lockfile) || !File.Exists(lockfile)) continue;

                        LeagueClientSession session;
                        string content;
                        if (ResilientLeagueClientSessionDiscovery.TryReadSharedText(lockfile, out content) &&
                            LeagueClientSessionParser.TryParseLockfile(content, out session))
                            return session;
                    }
                    catch
                    {
                        // League Client can exit or deny process-module access while discovery is running.
                    }
                    finally
                    {
                        process.Dispose();
                    }
                }
            }
            return null;
        }
    }

    internal sealed class LeagueClientSessionProvider
    {
        private readonly object _sync = new object();
        private readonly ILeagueClientSessionDiscovery _discovery;
        private readonly TimeSpan _retryInterval;
        private LeagueClientSession _session;
        private DateTime _lastDiscoveryAttemptUtc = DateTime.MinValue;
        private string _lastLoggedSessionKey;
        private string _lastInvalidatedSessionKey;
        private bool _phaseTimeoutObserved;

        public LeagueClientSessionProvider(ILeagueClientSessionDiscovery discovery, TimeSpan? retryInterval = null)
        {
            _discovery = discovery ?? throw new ArgumentNullException(nameof(discovery));
            _retryInterval = retryInterval ?? TimeSpan.FromMilliseconds(750);
        }

        public LeagueClientSession GetSession(bool forceRefresh = false)
        {
            lock (_sync)
            {
                if (!forceRefresh && _session != null) return _session;

                var now = DateTime.UtcNow;
                if (!forceRefresh && now - _lastDiscoveryAttemptUtc < _retryInterval) return null;
                _lastDiscoveryAttemptUtc = now;

                var discovered = _discovery.TryDiscover();
                _session = discovered;
                _phaseTimeoutObserved = false;
                if (discovered != null && !string.Equals(_lastLoggedSessionKey, discovered.IdentityKey, StringComparison.Ordinal))
                {
                    _lastLoggedSessionKey = discovered.IdentityKey;
                    AppLog.Info(
                        "League client session discovered; source=" + discovered.Source +
                        "; protocol=" + discovered.Protocol +
                        "; port=" + discovered.Port +
                        "; pid=" + discovered.ProcessId +
                        (string.IsNullOrWhiteSpace(discovered.PlatformId) ? string.Empty : "; platform=" + discovered.PlatformId));
                }
                return _session;
            }
        }

        // A UI publication guard must not trigger discovery or wait for a discovery lock.
        internal LeagueClientSession TryGetCachedSession()
        {
            if (!Monitor.TryEnter(_sync)) return null;
            try { return _session; }
            finally { Monitor.Exit(_sync); }
        }

        internal void ReportPhaseSuccess(LeagueClientSession expected)
        {
            lock (_sync)
            {
                if (_session != null && _session.Matches(expected)) _phaseTimeoutObserved = false;
            }
        }

        internal void ReportPhaseTimeout(LeagueClientSession expected)
        {
            lock (_sync)
            {
                if (_session == null || !_session.Matches(expected)) return;
                if (_phaseTimeoutObserved) ReportConnectionFailure(expected);
                else _phaseTimeoutObserved = true;
            }
        }

        internal void ReportConnectionFailure(LeagueClientSession expected)
        {
            lock (_sync)
            {
                if (_session == null || !_session.Matches(expected)) return;
                var resilient = _discovery as ResilientLeagueClientSessionDiscovery;
                if (resilient != null) resilient.ReportConnectionFailure(expected);
                Invalidate(expected);
            }
        }

        public void Invalidate(LeagueClientSession expected)
        {
            if (expected == null) return;
            lock (_sync)
            {
                if (_session == null || !_session.Matches(expected)) return;
                _session = null;
                _phaseTimeoutObserved = false;
                _lastDiscoveryAttemptUtc = DateTime.UtcNow;
                if (!string.Equals(_lastInvalidatedSessionKey, expected.IdentityKey, StringComparison.Ordinal))
                {
                    _lastInvalidatedSessionKey = expected.IdentityKey;
                    AppLog.Info(
                        "League client session invalidated; source=" + expected.Source +
                        "; protocol=" + expected.Protocol +
                        "; port=" + expected.Port);
                }
            }
        }
    }

    /// <summary>
    /// Owns the HttpClient for the current LCU session. A client from a previous League process is
    /// retired as soon as the last request using it releases its lease, instead of being retained
    /// for the full FACM process lifetime. This keeps reconnect/restart handling safe for in-flight
    /// requests without accumulating handlers across many League restarts.
    /// </summary>
    internal sealed class LeagueSessionHttpClientPool : IDisposable
    {
        internal sealed class Lease : IDisposable
        {
            private LeagueSessionHttpClientPool _owner;
            private Entry _entry;

            internal Lease(LeagueSessionHttpClientPool owner, Entry entry)
            {
                _owner = owner;
                _entry = entry;
            }

            public HttpClient Client
            {
                get
                {
                    var entry = _entry;
                    if (entry == null) throw new ObjectDisposedException(nameof(Lease));
                    return entry.Client;
                }
            }

            public void Dispose()
            {
                var owner = _owner;
                var entry = _entry;
                _owner = null;
                _entry = null;
                if (owner != null && entry != null) owner.Release(entry);
            }
        }

        internal sealed class Entry
        {
            public LeagueClientSession Session;
            public HttpClient Client;
            public int LeaseCount;
            public bool Retired;
            public bool Disposed;
        }

        private readonly object _sync = new object();
        private readonly List<Entry> _retired = new List<Entry>();
        private readonly TimeSpan _timeout;
        private readonly bool _disableProxy;
        private Entry _current;
        private bool _disposed;

        internal LeagueSessionHttpClientPool(TimeSpan? timeout = null, bool disableProxy = true)
        {
            _timeout = timeout ?? TimeSpan.FromSeconds(2);
            _disableProxy = disableProxy;
        }

        public Lease Acquire(LeagueClientSession session)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            lock (_sync)
            {
                if (_disposed) throw new ObjectDisposedException(nameof(LeagueSessionHttpClientPool));
                if (_current == null || _current.Session == null || !_current.Session.Matches(session))
                {
                    RetireCurrentLocked();
                    _current = new Entry
                    {
                        Session = session,
                        Client = CreateClient(session)
                    };
                    DisposeUnusedRetiredLocked();
                }

                _current.LeaseCount++;
                return new Lease(this, _current);
            }
        }

        internal int RetiredClientCountForSmokeTest
        {
            get { lock (_sync) return _retired.Count; }
        }

        internal int OutstandingLeaseCountForSmokeTest
        {
            get
            {
                lock (_sync)
                {
                    var count = _current == null ? 0 : _current.LeaseCount;
                    foreach (var entry in _retired) count += entry.LeaseCount;
                    return count;
                }
            }
        }

        internal HttpClientHandler CreateHandler()
        {
            return new HttpClientHandler { UseProxy = !_disableProxy, AllowAutoRedirect = false };
        }

        private HttpClient CreateClient(LeagueClientSession session)
        {
            var handler = CreateHandler();
            handler.ServerCertificateCustomValidationCallback = delegate { return true; };
            var client = new HttpClient(handler)
            {
                BaseAddress = session.BaseUri,
                Timeout = _timeout
            };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Basic",
                LeagueClientSessionParser.CreateBasicAuthorizationParameter(session));
            return client;
        }

        private void RetireCurrentLocked()
        {
            if (_current == null) return;
            _current.Retired = true;
            _retired.Add(_current);
            _current = null;
        }

        private void Release(Entry entry)
        {
            lock (_sync)
            {
                if (entry == null || entry.Disposed) return;
                if (entry.LeaseCount > 0) entry.LeaseCount--;
                if (entry.Retired && entry.LeaseCount == 0)
                {
                    DisposeEntryLocked(entry);
                    _retired.Remove(entry);
                }
            }
        }

        private void DisposeUnusedRetiredLocked()
        {
            for (var i = _retired.Count - 1; i >= 0; i--)
            {
                var entry = _retired[i];
                if (entry.LeaseCount != 0) continue;
                DisposeEntryLocked(entry);
                _retired.RemoveAt(i);
            }
        }

        private static void DisposeEntryLocked(Entry entry)
        {
            if (entry == null || entry.Disposed) return;
            entry.Disposed = true;
            if (entry.Client != null) entry.Client.Dispose();
            entry.Client = null;
            entry.Session = null;
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                RetireCurrentLocked();
                DisposeUnusedRetiredLocked();
                // Entries with an active request stay alive until their final lease is released.
            }
        }
    }

    internal interface ILeagueClientApi
    {
        Task<byte[]> TryGetBytesAsync(string path, CancellationToken cancellationToken);
    }

    // Asset metadata caches can reuse only a verified local client session.
    internal interface ILeagueClientAssetSessionSource
    {
        LeagueClientSession AssetSession { get; }
    }

    internal interface ILeagueMasteryReadApi
    {
        Task<byte[]> TryGetMasteryTopAsync(LeagueClientSession expected, string targetPuuid, CancellationToken token);
    }

    internal sealed class LeagueClientApiClient : ILeagueClientApi, ILeagueClientAssetSessionSource, ILeagueMasteryReadApi, IDisposable
    {
        private readonly LeagueClientSessionProvider _sessions;
        private readonly LeagueSessionHttpClientPool _clients = new LeagueSessionHttpClientPool(TimeSpan.FromMilliseconds(2500));
        private readonly object _phaseLogSync = new object();
        private string _lastPhaseOutcome;
        private volatile bool _disposed;
        private int _startupProbeActive;

        LeagueClientSession ILeagueClientAssetSessionSource.AssetSession => _disposed ? null : _sessions.GetSession();

        public LeagueClientApiClient(LeagueClientSessionProvider sessions)
        {
            _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        }

        public Task<byte[]> TryGetBytesAsync(string path, CancellationToken cancellationToken)
        {
            return SendReadAsync(path, null, null, cancellationToken);
        }

        internal Task<byte[]> TryGetServiceObservationAsync(string path, int maxBytes, CancellationToken token)
        {
            return SendReadAsync(path, null, null, token, affectsSession: false, maxBytes: maxBytes);
        }

        internal async Task<LeagueStartupProbeResult> ReadStartupDiagnosticAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (_disposed) return new LeagueStartupProbeResult(LeagueStartupProbeOutcome.Unavailable);
            if (Interlocked.CompareExchange(ref _startupProbeActive, 1, 0) != 0)
                return new LeagueStartupProbeResult(LeagueStartupProbeOutcome.Busy);

            var discoveryFinishesAfterRequest = false;
            try
            {
                var discovery = Task.Run(() => _sessions.GetSession(), token);
                using (var wait = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    var limit = Task.Delay(TimeSpan.FromSeconds(3), wait.Token);
                    if (await Task.WhenAny(discovery, limit).ConfigureAwait(false) != discovery)
                    {
                        // The shared discovery can be blocked in Windows WMI. Keep its slot
                        // occupied until it exits so retries cannot queue more discovery work.
                        discoveryFinishesAfterRequest = true;
                        _ = discovery.ContinueWith(task =>
                        {
                            var ignored = task.Exception;
                            Volatile.Write(ref _startupProbeActive, 0);
                        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                        token.ThrowIfCancellationRequested();
                        return new LeagueStartupProbeResult(LeagueStartupProbeOutcome.DiscoveryTimeout);
                    }
                    wait.Cancel();
                }
                var session = await discovery.ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (session == null) return new LeagueStartupProbeResult(LeagueStartupProbeOutcome.NoConnection);

                bool IsCurrent() => !_disposed && LeagueEncounterReplayService.SessionMatches(
                    session, _sessions.TryGetCachedSession());
                if (!IsCurrent()) return new LeagueStartupProbeResult(LeagueStartupProbeOutcome.ConnectionChanged);
                using (var lease = _clients.Acquire(session))
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    deadline.CancelAfter(TimeSpan.FromSeconds(4));
                    var result = await LeagueStartupDiagnostic.ObserveAsync(lease.Client, deadline.Token, IsCurrent)
                        .ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    return result;
                }
            }
            catch (ObjectDisposedException) when (_disposed)
            {
                return new LeagueStartupProbeResult(LeagueStartupProbeOutcome.Unavailable);
            }
            finally
            {
                if (!discoveryFinishesAfterRequest) Volatile.Write(ref _startupProbeActive, 0);
            }
        }

        public Task<byte[]> TryGetMasteryTopAsync(LeagueClientSession expected, string targetPuuid, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (expected == null || !LeagueSgpMatchHistoryApiClient.SafePuuid(targetPuuid)) return Task.FromResult<byte[]>(null);
            return SendReadAsync("/lol-champion-mastery/v1/" + targetPuuid + "/champion-mastery/top?count=9",
                "{\"skipCache\":true}", expected, token);
        }

        private async Task<byte[]> SendReadAsync(string path, string body, LeagueClientSession expected,
            CancellationToken cancellationToken, bool affectsSession = true,
            int maxBytes = CancelableHttpContentReader.DefaultImageLimitBytes)
        {
            var metrics = LeagueReadMetrics.Local;
            var started = metrics.Begin();
            var outcome = LeagueReadMetrics.Outcome.Unavailable;
            var bytes = 0;
            try
            {
                var result = await SendReadCoreAsync(path, body, expected, cancellationToken, affectsSession, maxBytes)
                    .ConfigureAwait(false);
                bytes = result == null ? 0 : result.Length;
                if (bytes > 0) outcome = LeagueReadMetrics.Outcome.Direct;
                return result;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                outcome = LeagueReadMetrics.Outcome.Canceled;
                throw;
            }
            finally { metrics.Finish(started, outcome, bytes); }
        }

        private async Task<byte[]> SendReadCoreAsync(string path, string body, LeagueClientSession expected,
            CancellationToken cancellationToken, bool affectsSession, int maxBytes)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            cancellationToken.ThrowIfCancellationRequested();

            var phaseRead = string.Equals(path, LeagueDashboardPhaseService.PhasePath, StringComparison.Ordinal);
            var watch = phaseRead ? Stopwatch.StartNew() : null;
            var session = _sessions.GetSession();
            if (session == null)
            {
                RecordPhaseRead(watch, "no_session");
                return null;
            }
            if (expected != null && !LeagueEncounterReplayService.SessionMatches(expected, session)) return null;

            LeagueSessionHttpClientPool.Lease lease;
            try
            {
                lease = _clients.Acquire(session);
            }
            catch (ObjectDisposedException)
            {
                return null;
            }

            using (lease)
            {
                try
                {
                    using (var request = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, NormalizePath(path)))
                    {
                        if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                        LeagueReadMetrics.Local.HttpSend();
                        using (var response = await lease.Client.SendAsync(request,
                            HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
                        {
                            if (affectsSession && (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden))
                                _sessions.Invalidate(session);
                            if (!response.IsSuccessStatusCode)
                            {
                                RecordPhaseRead(watch, "http_" + (int)response.StatusCode);
                                return null;
                            }
                            var bytes = await CancelableHttpContentReader.ReadBytesAsync(
                                response.Content, cancellationToken, maxBytes).ConfigureAwait(false);
                            if (phaseRead && bytes.Length > 0) _sessions.ReportPhaseSuccess(session);
                            RecordPhaseRead(watch, bytes.Length == 0 ? "empty_response" : "ok");
                            return expected == null || LeagueEncounterReplayService.SessionMatches(expected, _sessions.GetSession()) ? bytes : null;
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        RecordPhaseRead(watch, "caller_cancelled");
                        throw;
                    }
                    RecordPhaseRead(watch, "timeout");
                    if (affectsSession)
                    {
                        if (phaseRead) _sessions.ReportPhaseTimeout(session);
                        else _sessions.Invalidate(session);
                    }
                    return null;
                }
                catch (HttpRequestException exception)
                {
                    RecordPhaseRead(watch, DescribeConnectionFailure(exception));
                    if (affectsSession) _sessions.ReportConnectionFailure(session);
                    return null;
                }
                catch (ObjectDisposedException)
                {
                    return null;
                }
                catch (Exception exception)
                {
                    RecordPhaseRead(watch, "error_" + exception.GetType().Name);
                    if (affectsSession) _sessions.Invalidate(session);
                    return null;
                }
            }
        }

        internal static string DescribeConnectionFailure(Exception exception)
        {
            var outcome = "http_request_error";
            for (var inner = exception; inner != null; inner = inner.InnerException)
            {
                var socket = inner as SocketException;
                if (socket != null) return outcome + "_socket_" + socket.SocketErrorCode + "_" + socket.NativeErrorCode;
                var web = inner as WebException;
                if (web != null) outcome = "web_" + web.Status;
                if (inner is AuthenticationException) outcome += "_tls_authentication";
            }
            return outcome;
        }

        private void RecordPhaseRead(Stopwatch watch, string outcome)
        {
            if (watch == null) return;
            lock (_phaseLogSync)
            {
                if (string.Equals(_lastPhaseOutcome, outcome, StringComparison.Ordinal)) return;
                _lastPhaseOutcome = outcome;
                AppLog.Info("LCU phase read; outcome=" + outcome +
                    "; elapsedMs=" + watch.ElapsedMilliseconds + "; transport=direct-loopback");
            }
        }

        private static string NormalizePath(string path)
        {
            var value = (path ?? string.Empty).Trim();
            if (value.Length == 0) return "/";
            return value.StartsWith("/", StringComparison.Ordinal) ? value : "/" + value;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _clients.Dispose();
        }
    }
}
