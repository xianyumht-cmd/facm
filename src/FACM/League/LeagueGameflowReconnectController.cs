using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal interface ILeagueGameflowReconnectWriteApi
    {
        Task<LeagueClientWriteResponse> TryReconnectAsync(LeagueClientSession expected, CancellationToken cancellationToken);
    }

    internal enum LeagueReconnectOutcome { Unavailable, ClientRepairing, AlreadyRequested, Submitted, Rejected, Unconfirmed }

    internal sealed class LeagueGameflowReconnectController : IDisposable
    {
        internal const string PhasePath = "/lol-gameflow/v1/gameflow-phase";
        internal const string SessionPath = "/lol-gameflow/v1/session";
        internal const string PatcherPath = "/patcher/v1/product-state";
        internal static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(10);
        internal static readonly TimeSpan MissingPhaseRetryDelay = TimeSpan.FromSeconds(2);
        internal const int MaxPhasePreflightAttempts = 3;
        private static readonly TimeSpan ContextBudget = TimeSpan.FromSeconds(5);
        private enum ContextCheck { Ready, MatchUnavailable, PatcherUnavailable, ClientRepairing, MatchChanged }


        private readonly ILeagueClientApi _read;
        private readonly ILeagueGameflowReconnectWriteApi _write;
        private readonly ILeagueMatchmakingClock _clock;
        private readonly Func<LeagueClientSession> _sessionProvider;
        private readonly object _sync = new object();
        private CancellationTokenSource _episode;
        private LeagueClientSession _episodeSession;
        private LeagueClientSession _observedSession;
        private string _observedPhase;
        private int _observationRevision;
        private Task _pending;
        private bool _enabled;
        private bool _inReconnect;
        private bool _writeAttemptedThisPhase;
        private bool _writeInFlight;
        private bool _manualPending;
        private bool _disposed;
        private string _trace;

        public LeagueGameflowReconnectController(ILeagueClientApi read, ILeagueGameflowReconnectWriteApi write)
            : this(read, write, new LeagueMatchmakingSystemClock(), null)
        {
        }

        public LeagueGameflowReconnectController(ILeagueClientApi read, ILeagueGameflowReconnectWriteApi write,
            Func<LeagueClientSession> sessionProvider)
            : this(read, write, new LeagueMatchmakingSystemClock(), sessionProvider)
        {
        }

        internal LeagueGameflowReconnectController(
            ILeagueClientApi read,
            ILeagueGameflowReconnectWriteApi write,
            ILeagueMatchmakingClock clock)
            : this(read, write, clock, null)
        {
        }

        internal LeagueGameflowReconnectController(
            ILeagueClientApi read,
            ILeagueGameflowReconnectWriteApi write,
            ILeagueMatchmakingClock clock,
            Func<LeagueClientSession> sessionProvider)
        {
            _read = read ?? throw new ArgumentNullException(nameof(read));
            _write = write ?? throw new ArgumentNullException(nameof(write));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _sessionProvider = sessionProvider;
        }

        public void Configure(bool enabled, bool startCurrent = true)
        {
            CancellationTokenSource previous = null;
            lock (_sync)
            {
                if (_disposed || _enabled == enabled) return;
                _enabled = enabled;
                if (!enabled)
                {
                    previous = _episode;
                    _episode = null;
                    _episodeSession = null;
                }
            }
            Cancel(previous);
            if (enabled && startCurrent) StartIfEligible();
        }

        public void Observe(LeagueDashboardPhaseState state)
        {
            var phase = state != null && state.Connected ? state.Phase : null;
            var reconnect = string.Equals(phase, "Reconnect", StringComparison.OrdinalIgnoreCase);
            var session = _sessionProvider?.Invoke();
            CancellationTokenSource previous = null;
            string previousTrace = null;
            string previousOutcome = null;
            lock (_sync)
            {
                if (_disposed) return;
                var sessionChanged = _observedSession != null && session != null &&
                    !LeagueMatchmakingAutomationController.SameOwner(_observedSession, session);
                var ownerUnavailable = _sessionProvider != null && session == null;
                if (sessionChanged || ownerUnavailable || !string.Equals(_observedPhase, phase, StringComparison.OrdinalIgnoreCase))
                    _observationRevision++;
                if (!reconnect || sessionChanged || ownerUnavailable)
                {
                    previous = _episode;
                    _episode = null;
                    _episodeSession = null;
                }
                var claimEnded = sessionChanged || (!ownerUnavailable && IsConfirmedExit(phase));
                var observationLost = _observedPhase != null && phase == null;
                if (_writeAttemptedThisPhase && (claimEnded || observationLost))
                {
                    previousTrace = _trace;
                    previousOutcome = ClassifyObservedExit(state, !sessionChanged);
                    if (claimEnded) _writeAttemptedThisPhase = false;
                }
                if (session != null) _observedSession = session;
                _observedPhase = phase;
                _inReconnect = reconnect && !ownerUnavailable;
            }
            Cancel(previous);
            if (previousTrace != null)
                CompactTraceLog.Record(previousTrace, "reconnect", "phase", previousOutcome, 0);
            if (reconnect) StartIfEligible();
        }

        internal async Task<LeagueReconnectOutcome> RequestAsync(LeagueDashboardPhaseState state, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            LeagueClientSession expected;
            var expectedPhase = state?.Phase;
            string trace;
            int revision;
            lock (_sync)
            {
                if (_disposed || state == null || !state.Connected || !IsManualPhase(expectedPhase) ||
                    !string.Equals(_observedPhase, expectedPhase, StringComparison.OrdinalIgnoreCase))
                    return LeagueReconnectOutcome.Unavailable;
                expected = _observedSession;
                if (expected == null || !LeagueMatchmakingAutomationController.SameOwner(expected, _sessionProvider?.Invoke()))
                    return LeagueReconnectOutcome.Unavailable;
                if (_writeAttemptedThisPhase || _writeInFlight || _manualPending)
                    return LeagueReconnectOutcome.AlreadyRequested;
                _manualPending = true;
                revision = _observationRevision;
            }

            var dispatchClaimed = false;
            try
            {
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    deadline.CancelAfter(ContextBudget);
                    var context = await CheckContextAsync(expectedPhase, deadline.Token).ConfigureAwait(false);
                    if (context == ContextCheck.ClientRepairing) return LeagueReconnectOutcome.ClientRepairing;
                    if (context != ContextCheck.Ready) return LeagueReconnectOutcome.Unavailable;
                    lock (_sync)
                    {
                        if (_disposed || revision != _observationRevision ||
                            !LeagueMatchmakingAutomationController.SameOwner(expected, _sessionProvider?.Invoke()))
                            return LeagueReconnectOutcome.Unavailable;
                        if (_writeAttemptedThisPhase || _writeInFlight) return LeagueReconnectOutcome.AlreadyRequested;
                        deadline.Token.ThrowIfCancellationRequested();
                        trace = CompactTraceLog.NewId();
                        ClaimWrite(trace);
                        dispatchClaimed = true;
                    }
                    return await SubmitAsync(expected, trace, deadline.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                return dispatchClaimed ? LeagueReconnectOutcome.Unconfirmed : LeagueReconnectOutcome.Unavailable;
            }
            finally
            {
                lock (_sync) _manualPending = false;
            }
        }

        private void StartIfEligible()
        {
            var session = _sessionProvider == null ? null : _sessionProvider();
            if (_sessionProvider != null && session == null) return;
            CancellationTokenSource episode;
            string trace;
            lock (_sync)
            {
                if (_disposed || !_enabled || !_inReconnect || _episode != null || _writeAttemptedThisPhase)
                    return;
                if (_sessionProvider != null && !LeagueMatchmakingAutomationController.SameOwner(_observedSession, session))
                    return;
                _episode = new CancellationTokenSource();
                _episodeSession = session;
                episode = _episode;
                trace = CompactTraceLog.NewId();
            }
            CompactTraceLog.Record(trace, "reconnect", "schedule", "armed", 0);
            var operation = RunAsync(episode, session, trace);
            lock (_sync) _pending = operation;
        }

        private async Task RunAsync(CancellationTokenSource episode, LeagueClientSession expected, string trace)
        {
            var watch = Stopwatch.StartNew();
            try
            {
                await _clock.Delay(ReconnectDelay, episode.Token).ConfigureAwait(false);
                if (!IsCurrent(episode)) return;

                // The shared Gameflow observer may be on an in-game power-saving cadence.
                // Check the current LCU phase before issuing an irreversible write.
                byte[] phase = null;
                for (var attempt = 0; attempt < MaxPhasePreflightAttempts; attempt++)
                {
                    phase = await _read.TryGetBytesAsync(PhasePath, episode.Token).ConfigureAwait(false);
                    if (!IsCurrent(episode)) return;
                    if (phase != null) break;
                    if (attempt + 1 < MaxPhasePreflightAttempts)
                        await _clock.Delay(MissingPhaseRetryDelay, episode.Token).ConfigureAwait(false);
                }
                if (!IsCurrent(episode)) return;
                if (!IsReconnectPhase(phase))
                {
                    CompactTraceLog.Record(trace, "reconnect", "preflight",
                        phase == null ? "failed_unavailable" : "phase_mismatch", watch.ElapsedMilliseconds);
                    return;
                }
                using (var preflight = CancellationTokenSource.CreateLinkedTokenSource(episode.Token))
                {
                    preflight.CancelAfter(ContextBudget);
                    ContextCheck context;
                    try { context = await CheckContextAsync("Reconnect", preflight.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) when (!episode.IsCancellationRequested)
                    {
                        CompactTraceLog.Record(trace, "reconnect", "preflight", "context_timeout", watch.ElapsedMilliseconds);
                        return;
                    }
                    if (context != ContextCheck.Ready)
                    {
                        CompactTraceLog.Record(trace, "reconnect", "preflight", context.ToString(), watch.ElapsedMilliseconds);
                        return;
                    }
                    lock (_sync)
                    {
                        if (_disposed || !_enabled || !_inReconnect || !ReferenceEquals(_episode, episode) ||
                            !SameEpisodeSession() || preflight.IsCancellationRequested) return;
                        if (_writeAttemptedThisPhase || _writeInFlight || _manualPending) return;
                        ClaimWrite(trace);
                    }
                }

                CompactTraceLog.Record(trace, "reconnect", "preflight", "ok", watch.ElapsedMilliseconds);
                await SubmitAsync(expected, trace, episode.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (episode.IsCancellationRequested)
            {
                CompactTraceLog.Record(trace, "reconnect", "task", "cancelled", watch.ElapsedMilliseconds);
            }
            catch (Exception exception)
            {
                CompactTraceLog.Record(trace, "reconnect", "task", "failed_exception", watch.ElapsedMilliseconds);
                AppLog.Info("League reconnect skipped: " + exception.GetType().Name);
            }
            finally
            {
                episode.Dispose();
            }
        }

        private void ClaimWrite(string trace)
        {
            _trace = trace;
            _writeAttemptedThisPhase = true;
            _writeInFlight = true;
        }

        private async Task<LeagueReconnectOutcome> SubmitAsync(LeagueClientSession expected, string trace, CancellationToken token)
        {
            var watch = Stopwatch.StartNew();
            try
            {
                var response = await _write.TryReconnectAsync(expected, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                var current = _sessionProvider?.Invoke();
                if ((current != null && !LeagueMatchmakingAutomationController.SameOwner(expected, current)) ||
                    (current == null && _sessionProvider != null && response?.IsSuccessStatusCode == true))
                    response = null;
                CompactTraceLog.Record(trace, "reconnect", "write", response == null ? "unconfirmed" :
                    response.IsSuccessStatusCode ? "submitted" : "failed_http_" + response.StatusCode,
                    watch.ElapsedMilliseconds);
                if (response?.IsSuccessStatusCode == true) return LeagueReconnectOutcome.Submitted;
                if (response != null && response.StatusCode >= 400 && response.StatusCode < 500 && response.StatusCode != 408)
                    return LeagueReconnectOutcome.Rejected;
                return LeagueReconnectOutcome.Unconfirmed;
            }
            finally
            {
                lock (_sync) _writeInFlight = false;
            }
        }

        private bool IsCurrent(CancellationTokenSource episode)
        {
            lock (_sync)
                return !_disposed && _enabled && _inReconnect && ReferenceEquals(_episode, episode) &&
                    !episode.IsCancellationRequested && SameEpisodeSession();
        }

        private bool SameEpisodeSession()
        {
            return _sessionProvider == null ||
                LeagueMatchmakingAutomationController.SameOwner(_episodeSession, _sessionProvider());
        }

        internal static string ClassifyObservedExit(LeagueDashboardPhaseState state, bool sameSession)
        {
            if (!sameSession) return "session_changed";
            if (state == null || !state.Connected) return "observation_lost";
            if (string.Equals(state.Phase, "InProgress", StringComparison.OrdinalIgnoreCase))
                return "in_progress_observed";
            return "left_reconnect";
        }

        internal static bool IsReconnectPhase(byte[] payload)
        {
            return IsPhase(payload, "Reconnect");
        }

        private static bool IsPhase(byte[] payload, string expected)
        {
            if (payload == null || payload.Length < 2 || payload.Length > 64) return false;
            var phase = Encoding.UTF8.GetString(payload).Trim();
            return string.Equals(phase, "\"" + expected + "\"", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsManualPhase(string phase)
        {
            return string.Equals(phase, "Reconnect", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(phase, "FailedToLaunch", StringComparison.OrdinalIgnoreCase);
        }

        private static bool? ParseRepairing(byte[] bytes)
        {
            var rows = ParseJson(bytes, 64 * 1024) as object[];
            if (rows == null) return null;
            var unknown = false;
            foreach (var row in rows)
            {
                var product = row as Dictionary<string, object>;
                object action;
                if (product == null || !product.TryGetValue("action", out action) || !(action is string) ||
                    string.IsNullOrWhiteSpace((string)action))
                    unknown = true;
                else if (string.Equals((string)action, "Repairing", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return unknown ? (bool?)null : false;
        }

        private async Task<ContextCheck> CheckContextAsync(string phase, CancellationToken token)
        {
            var initialGame = await ReadGameIdAsync(phase, token).ConfigureAwait(false);
            if (initialGame <= 0) return ContextCheck.MatchUnavailable;
            var repairing = ParseRepairing(await _read.TryGetBytesAsync(PatcherPath, token).ConfigureAwait(false));
            token.ThrowIfCancellationRequested();
            if (!repairing.HasValue) return ContextCheck.PatcherUnavailable;
            if (repairing.Value) return ContextCheck.ClientRepairing;
            var latestGame = await ReadGameIdAsync(phase, token).ConfigureAwait(false);
            return latestGame == initialGame ? ContextCheck.Ready : ContextCheck.MatchChanged;
        }

        private async Task<long> ReadGameIdAsync(string phase, CancellationToken token)
        {
            var bytes = await _read.TryGetBytesAsync(SessionPath, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var session = ParseJson(bytes, 256 * 1024) as Dictionary<string, object>;
            object phaseValue, dataValue, gameId;
            if (session == null || !session.TryGetValue("phase", out phaseValue) ||
                !string.Equals(phaseValue as string, phase, StringComparison.OrdinalIgnoreCase) ||
                !session.TryGetValue("gameData", out dataValue)) return 0;
            var gameData = dataValue as Dictionary<string, object>;
            if (gameData == null || !gameData.TryGetValue("gameId", out gameId)) return 0;
            return gameId is int ? (int)gameId : gameId is long ? (long)gameId : 0;
        }

        private static object ParseJson(byte[] bytes, int maxLength)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > maxLength) return null;
            try
            {
                return new JavaScriptSerializer { MaxJsonLength = maxLength, RecursionLimit = 32 }
                    .DeserializeObject(new UTF8Encoding(false, true).GetString(bytes));
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private static bool IsConfirmedExit(string phase)
        {
            switch (phase?.ToUpperInvariant())
            {
                case "NONE": case "LOBBY": case "MATCHMAKING": case "READYCHECK": case "CHAMPSELECT":
                case "INPROGRESS": case "PREENDOFGAME": case "WAITINGFORSTATS": case "ENDOFGAME":
                case "TERMINATEDINERROR": return true;
                default: return false;
            }
        }

        internal Task PendingForSmokeTest
        {
            get { lock (_sync) return _pending ?? Task.FromResult(0); }
        }

        private static void Cancel(CancellationTokenSource source)
        {
            if (source == null) return;
            try { source.Cancel(); }
            catch (ObjectDisposedException) { }
            // Dispose after any in-flight transport has finished using its token.
        }

        public void Dispose()
        {
            CancellationTokenSource previous;
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                previous = _episode;
                _episode = null;
                _episodeSession = null;
            }
            Cancel(previous);
        }
    }
}
