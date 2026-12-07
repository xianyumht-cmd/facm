using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal interface ILeaguePostGameClock
    {
        Task Delay(TimeSpan delay, CancellationToken cancellationToken);
    }

    internal sealed class LeaguePostGameSystemClock : ILeaguePostGameClock
    {
        public Task Delay(TimeSpan delay, CancellationToken cancellationToken)
        {
            return Task.Delay(delay, cancellationToken);
        }
    }

    internal sealed class LeagueHonorCandidate
    {
        public string Puuid { get; set; }
        public long SummonerId { get; set; }
        public bool BotPlayer { get; set; }
    }

    internal sealed class LeagueHonorBallot
    {
        public long GameId { get; set; }
        public int Votes { get; set; }
        public bool HasVoteCount { get; set; }
        public int SelectedCount { get; set; }
        public List<LeagueHonorCandidate> Allies { get; private set; } = new List<LeagueHonorCandidate>();
        public List<LeagueHonorCandidate> Opponents { get; private set; } = new List<LeagueHonorCandidate>();
        public List<string> HonoredPuuids { get; private set; } = new List<string>();
    }

    internal static class LeagueHonorStrategy
    {
        internal const int MaxVoteLimit = 10;
        internal const string PreferLobbyMember = "prefer-lobby-member";
        internal const string OnlyLobbyMember = "only-lobby-member";
        internal const string AllMember = "all-member";
        internal const string OptOut = "opt-out";
        internal const string AllIncludingOpponent = "all-member-including-opponent";

        internal static readonly string[] Choices =
        {
            PreferLobbyMember, OnlyLobbyMember, AllMember, OptOut, AllIncludingOpponent
        };

        internal static string Normalize(string strategy)
        {
            return Choices.Contains(strategy, StringComparer.Ordinal) ? strategy : PreferLobbyMember;
        }

        internal static int NormalizeVoteLimit(int value)
        {
            return value >= 0 && value <= MaxVoteLimit ? value : 0;
        }
    }

    internal sealed class LeagueHonorAttemptStatus
    {
        public long GameId { get; set; }
        public string State { get; set; }
        public string Route { get; set; }
        public string Detail { get; set; }
        public int HttpStatus { get; set; }
        public int Attempts { get; set; }
        public long TargetSummonerId { get; set; }
        public string TargetPuuidSuffix { get; set; }
        public DateTime CompletedAtUtc { get; set; }

        public LeagueHonorAttemptStatus Clone()
        {
            return (LeagueHonorAttemptStatus)MemberwiseClone();
        }
    }

    internal sealed class LeagueHonorVerificationResult
    {
        public string State { get; set; }
        public string Detail { get; set; }
    }

    internal sealed class LeaguePostGameAutomationController : IDisposable
    {
        internal const string BallotPath = "/lol-honor-v2/v1/ballot";
        internal const string TeamChoicesPath = "/lol-honor-v2/v1/team-choices";
        internal const string VoteCompletionPath = "/lol-honor-v2/v1/vote-completion";
        internal const string CurrentSummonerPath = "/lol-summoner/v1/current-summoner";
        internal const string GameflowSessionPath = "/lol-gameflow/v1/session";
        internal const string GameflowPhasePath = "/lol-gameflow/v1/gameflow-phase";
        internal const string EndOfGamePartyPath = "/lol-lobby/v2/party/eog-status";
        internal const string CurrentSequenceEventPath = "/lol-pre-end-of-game/v1/currentSequenceEvent";
        private static readonly TimeSpan BallotPollInterval = TimeSpan.FromMilliseconds(600);
        private static readonly TimeSpan BallotWaitLimit = TimeSpan.FromSeconds(12);
        private static readonly TimeSpan[] VerificationDelays =
        {
            TimeSpan.FromMilliseconds(250),
            TimeSpan.FromMilliseconds(500),
            TimeSpan.FromMilliseconds(1000),
            TimeSpan.FromMilliseconds(1500),
            TimeSpan.FromMilliseconds(2250)
        };

        private readonly object _sync = new object();
        private readonly ILeagueClientApi _read;
        private readonly ILeaguePostGameWriteApi _write;
        private readonly ILeaguePostGameClock _clock;
        private readonly Func<int, int> _chooseIndex;
        private readonly Func<LeagueClientSession> _sessionProvider;
        private LeagueClientSession _episodeOwner;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 };
        private CancellationTokenSource _cycleCancellation;
        private CancellationTokenSource _honorCancellation;
        private CancellationTokenSource _missionCancellation;
        private bool _missionAttempted;
        private int _missionAttempts;
        private LeagueHonorAttemptStatus _lastHonorStatus;
        private bool _autoHonor;
        private string _honorStrategy = LeagueHonorStrategy.PreferLobbyMember;
        private int _honorVoteLimit;
        private bool _autoReturn;
        private bool _insidePostGame;
        private bool _cycleStarted;
        private bool _ballotRefreshAttempted;
        private bool _returnPending;
        private bool _dismissingStats, _manualDismissInFlight;
        private LeagueClientSession _manualDismissOwner;
        private long _manualDismissGame;
        private string _lastReturnOutcome;

        internal string LastReturnOutcome { get { lock (_sync) return _lastReturnOutcome; } }
        private bool _disposed;

        public LeaguePostGameAutomationController(ILeagueClientApi read, ILeaguePostGameWriteApi write)
            : this(read, write, new LeaguePostGameSystemClock(), CreateRandomIndex)
        {
        }

        internal LeaguePostGameAutomationController(ILeagueClientApi read, ILeaguePostGameWriteApi write,
            Func<LeagueClientSession> sessionProvider)
            : this(read, write, new LeaguePostGameSystemClock(), CreateRandomIndex, sessionProvider) { }

        internal LeaguePostGameAutomationController(
            ILeagueClientApi read, ILeaguePostGameWriteApi write,
            ILeaguePostGameClock clock, Func<int, int> chooseIndex)
            : this(read, write, clock, chooseIndex, null) { }

        internal LeaguePostGameAutomationController(
            ILeagueClientApi read, ILeaguePostGameWriteApi write,
            ILeaguePostGameClock clock, Func<int, int> chooseIndex,
            Func<LeagueClientSession> sessionProvider)
        {
            _sessionProvider = sessionProvider;
            _read = read ?? throw new ArgumentNullException(nameof(read));
            _write = write ?? throw new ArgumentNullException(nameof(write));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _chooseIndex = chooseIndex ?? throw new ArgumentNullException(nameof(chooseIndex));
        }

        public event Action<LeagueHonorAttemptStatus> HonorAttemptCompleted;

        public LeagueHonorAttemptStatus LastHonorStatus
        {
            get
            {
                lock (_sync) return _lastHonorStatus == null ? null : _lastHonorStatus.Clone();
            }
        }

        public void Configure(bool autoHonor, bool autoReturn)
        {
            Configure(autoHonor, autoReturn, _honorStrategy, _honorVoteLimit);
        }

        public void Configure(bool autoHonor, bool autoReturn, string honorStrategy, int honorVoteLimit = 0)
        {
            lock (_sync)
            {
                if (_disposed) return;
                var disableHonor = _autoHonor && !autoHonor;
                honorStrategy = LeagueHonorStrategy.Normalize(honorStrategy);
                honorVoteLimit = LeagueHonorStrategy.NormalizeVoteLimit(honorVoteLimit);
                var changeHonorStrategy = _autoHonor &&
                    (!string.Equals(_honorStrategy, honorStrategy, StringComparison.Ordinal) || _honorVoteLimit != honorVoteLimit);
                _autoHonor = autoHonor;
                _autoReturn = autoReturn;
                if (!autoReturn)
                {
                    CancelMissionLocked();
                    if (_returnPending) FinishReturnLocked("return-observation-cancelled");
                }
                _honorStrategy = honorStrategy;
                _honorVoteLimit = honorVoteLimit;
                if (!_autoHonor && !_autoReturn)
                    CancelCycleLocked();
                else if (disableHonor || changeHonorStrategy)
                    CancelHonorLocked();
            }
        }

        public void Observe(LeagueDashboardPhaseState state)
        {
            RefreshOwner(state);
            var mission = TryObserveMission(state);
            if (mission != null) mission.Forget("League pre-end-of-game sequence");
            string phase;
            CancellationToken token;
            if (!TryBeginCycle(state, out phase, out token)) return;
            RunCycleAsync(phase, token).Forget("League post-game automation");
        }

        internal async Task ObserveForSmokeTestAsync(LeagueDashboardPhaseState state)
        {
            RefreshOwner(state);
            var mission = TryObserveMission(state);
            if (mission != null) await mission.ConfigureAwait(false);
            string phase;
            CancellationToken token;
            if (!TryBeginCycle(state, out phase, out token)) return;
            await RunCycleAsync(phase, token).ConfigureAwait(false);
        }

        private void RefreshOwner(LeagueDashboardPhaseState state)
        {
            if (_sessionProvider == null) return;
            var next = state != null && state.Connected ? _sessionProvider() : null;
            lock (_sync)
            {
                if (_disposed || next == null || SameOwner(_episodeOwner, next)) return;
                CancelCycleLocked();
                CancelMissionLocked();
                _insidePostGame = false;
                _cycleStarted = false;
                _missionAttempted = false;
                _missionAttempts = 0;
                _returnPending = false;
                _dismissingStats = false;
                _lastReturnOutcome = null;
                _lastHonorStatus = null;
                _episodeOwner = next;
            }
        }

        private static bool SameOwner(LeagueClientSession first, LeagueClientSession second)
        {
            return first == null ? second == null :
                LeagueMatchmakingAutomationController.SameOwner(first, second);
        }

        private bool IsOwnerCurrentLocked()
        {
            return _sessionProvider == null ||
                LeagueMatchmakingAutomationController.SameOwner(_episodeOwner, _sessionProvider());
        }

        private Task TryObserveMission(LeagueDashboardPhaseState state)
        {
            var inPreEnd = state != null && state.Connected &&
                string.Equals(state.Phase, "PreEndOfGame", StringComparison.OrdinalIgnoreCase);
            var inPostGame = state != null && state.Connected && IsPostGamePhase(state.Phase);
            CancellationTokenSource request;
            lock (_sync)
            {
                if (_disposed) return null;
                if (!inPreEnd || !_autoReturn || !IsOwnerCurrentLocked())
                {
                    CancelMissionLocked();
                    if (!inPostGame && state?.Connected == true && IsKnownPostGameExit(state.Phase))
                    {
                        _missionAttempted = false;
                        _missionAttempts = 0;
                    }
                    return null;
                }
                if (_missionAttempted || _missionAttempts >= 3 || _missionCancellation != null) return null;
                request = new CancellationTokenSource();
                _missionCancellation = request;
            }
            return TryCompleteMissionAsync(request);
        }

        private async Task TryCompleteMissionAsync(CancellationTokenSource request)
        {
            try
            {
                var token = request.Token;
                if (!IsCurrentMission(request)) return;
                var first = await _read.TryGetBytesAsync(CurrentSequenceEventPath, token).ConfigureAwait(false);
                if (!IsMissionCelebration(first)) return;
                var current = await _read.TryGetBytesAsync(CurrentSequenceEventPath, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (!IsMissionCelebration(current)) return;
                lock (_sync)
                {
                    if (!IsCurrentMissionLocked(request)) return;
                    _missionAttempts++;
                }
                token.ThrowIfCancellationRequested();
                var response = await SendScopedAsync("POST",
                    LeaguePostGameWriteApiClient.CompleteMissionCelebrationPath, null, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (response != null && response.IsSuccessStatusCode)
                {
                    lock (_sync)
                    {
                        if (IsCurrentMissionLocked(request)) _missionAttempted = true;
                    }
                }
                AppLog.Info("League pre-end-of-game sequence: " +
                    (response != null && response.IsSuccessStatusCode ? "submitted" : "unverified"));
            }
            finally
            {
                lock (_sync)
                {
                    if (ReferenceEquals(_missionCancellation, request)) _missionCancellation = null;
                }
                request.Dispose();
            }
        }

        private bool IsCurrentMission(CancellationTokenSource request)
        {
            lock (_sync) return IsCurrentMissionLocked(request);
        }

        private bool IsCurrentMissionLocked(CancellationTokenSource request)
        {
            return !_disposed && _autoReturn && !_missionAttempted && IsOwnerCurrentLocked() &&
                   ReferenceEquals(_missionCancellation, request) && !request.IsCancellationRequested;
        }

        private static bool IsMissionCelebration(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 32768) return false;
            try
            {
                var root = new JavaScriptSerializer { MaxJsonLength = 32768 }
                    .DeserializeObject(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>;
                return string.Equals(ReadString(root, "name"), "missions-celebration", StringComparison.Ordinal);
            }
            catch { return false; }
        }

        internal async Task RunCycleForSmokeTestAsync(
            string phase,
            bool autoHonor,
            bool autoReturn,
            CancellationToken cancellationToken)
        {
            lock (_sync)
            {
                _autoHonor = autoHonor;
                _autoReturn = autoReturn;
                _insidePostGame = true;
                _returnPending = false;
                _dismissingStats = false;
                _lastReturnOutcome = null;
                _lastHonorStatus = null;
                _ballotRefreshAttempted = false;
                if (_sessionProvider != null) _episodeOwner = _sessionProvider();
            }
            await RunCycleAsync(phase, cancellationToken).ConfigureAwait(false);
        }

        private bool TryBeginCycle(LeagueDashboardPhaseState state, out string phase, out CancellationToken token)
        {
            phase = state == null ? null : state.Phase;
            token = CancellationToken.None;
            var postGame = state != null && state.Connected && IsPostGamePhase(phase);
            lock (_sync)
            {
                if (_disposed) return false;
                if (state == null || !state.Connected || (!postGame && !IsKnownPostGameExit(phase)) || !IsOwnerCurrentLocked())
                {
                    if (_returnPending) FinishReturnLocked("observation-lost");
                    CancelCycleLocked();
                    return false;
                }
                if (!postGame)
                {
                    if (_returnPending)
                        FinishReturnLocked(ResolveObservedReturn(phase, _dismissingStats));
                    _insidePostGame = false;
                    _cycleStarted = false;
                    CancelCycleLocked();
                    return false;
                }

                _insidePostGame = true;
                if (_cycleStarted || _manualDismissInFlight || (!_autoHonor && !_autoReturn)) return false;
                _cycleStarted = true;
                _returnPending = false;
                _dismissingStats = false;
                _lastReturnOutcome = null;
                _lastHonorStatus = null;
                _ballotRefreshAttempted = false;
                CancelCycleLocked();
                _cycleCancellation = new CancellationTokenSource();
                token = _cycleCancellation.Token;
                return true;
            }
        }

        private async Task RunCycleAsync(string initialPhase, CancellationToken cancellationToken)
        {
            bool honor;
            bool playAgain;
            lock (_sync)
            {
                honor = _autoHonor;
                playAgain = _autoReturn;
            }

            if (honor)
                await RunHonorAsync(cancellationToken).ConfigureAwait(false);

            if (!playAgain) return;
            if (!honor)
            {
                await _clock.Delay(ResolveReturnDelay(initialPhase), cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await _clock.Delay(TimeSpan.FromMilliseconds(350), cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (!IsStillEnabledForReturn()) return;
            await ReturnToLobbyAsync(cancellationToken).ConfigureAwait(false);
        }

        internal bool CanDismissStats(LeaguePostgameSocialSnapshot expected)
        {
            lock (_sync)
                return expected?.Owner != null && expected.GameId > 0 && expected.SelfId > 0 &&
                    LeagueSocialManagementService.SafeId(expected.Account) && _sessionProvider != null &&
                    SameOwner(expected.Owner, _sessionProvider()) && !_disposed && !_autoReturn && !_returnPending &&
                    !_manualDismissInFlight && CanSkipSequence() &&
                    (!_autoHonor || _lastHonorStatus?.GameId == expected.GameId) &&
                    (!SameOwner(_manualDismissOwner, expected.Owner) || _manualDismissGame != expected.GameId);
        }

        internal async Task<string> DismissStatsAsync(LeaguePostgameSocialSnapshot expected, CancellationToken token)
        {
            var writer = _write as ILeagueScopedPostGameWriteApi;
            lock (_sync)
            {
                if (writer == null || !CanDismissStats(expected)) return "stale";
                _manualDismissInFlight = true;
            }
            var sent = false;
            try
            {
                using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    budget.CancelAfter(TimeSpan.FromSeconds(6));
                    var ct = budget.Token;
                    var flow = ParseObject(await _read.TryGetBytesAsync(GameflowSessionPath, ct).ConfigureAwait(false));
                    var account = ParseObject(await _read.TryGetBytesAsync(CurrentSummonerPath, ct).ConfigureAwait(false));
                    if (ReadLong(ReadDictionary(flow, "gameData"), "gameId") != expected.GameId ||
                        ReadString(flow, "phase") != "EndOfGame" ||
                        ReadLong(account, "summonerId") != expected.SelfId || ReadString(account, "puuid") != expected.Account ||
                        await ReadPhaseAsync(ct).ConfigureAwait(false) != "EndOfGame") return "stale";
                    ct.ThrowIfCancellationRequested();
                    lock (_sync)
                    {
                        if (_disposed || _autoReturn || !CanSkipSequence() ||
                            (_autoHonor && _lastHonorStatus?.GameId != expected.GameId) ||
                            !SameOwner(expected.Owner, _sessionProvider())) return "stale";
                        // Reserve the exact match before the single write, including an ambiguous response.
                        _manualDismissOwner = expected.Owner;
                        _manualDismissGame = expected.GameId;
                        sent = true;
                    }
                    var response = await writer.TrySendAsync("POST", LeaguePostGameWriteApiClient.DismissStatsPath,
                        null, expected.Owner, ct).ConfigureAwait(false);
                    if (!IsSuccess(response)) return StatusCode(response) == 403 || StatusCode(response) == 409
                        ? "rejected" : "unverified";
                    for (var i = 0; i < 5; i++)
                    {
                        if (!SameOwner(expected.Owner, _sessionProvider())) return "unverified";
                        var phase = await ReadPhaseAsync(ct).ConfigureAwait(false);
                        if (!SameOwner(expected.Owner, _sessionProvider())) return "unverified";
                        if (phase == "None" || phase == "Lobby") return "confirmed";
                        if (phase != "EndOfGame") return "unverified";
                        await _clock.Delay(TimeSpan.FromMilliseconds(450), ct).ConfigureAwait(false);
                    }
                    return "unverified";
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { return sent ? "unverified" : "stale"; }
            finally { lock (_sync) _manualDismissInFlight = false; }
        }

        private async Task ReturnToLobbyAsync(CancellationToken token)
        {
            var skipAttempted = false;
            // The official skip operation and play-again are separate state transitions.
            // Do not dismiss an unresolved honor ballot or a mission celebration.
            for (var attempt = 0; attempt < 16; attempt++)
            {
                if (!IsStillEnabledForReturn()) return;
                var phase = await ReadPhaseAsync(token).ConfigureAwait(false);
                if (!IsStillEnabledForReturn()) return;
                if (string.Equals(phase, "Lobby", StringComparison.OrdinalIgnoreCase))
                {
                    lock (_sync) if (IsOwnerCurrentLocked()) FinishReturnLocked("already-lobby");
                    return;
                }
                if (string.Equals(phase, "EndOfGame", StringComparison.OrdinalIgnoreCase))
                {
                    var gameId = await ReadPostGameIdAsync(token).ConfigureAwait(false);
                    if (!IsStillEnabledForReturn() ||
                        !string.Equals(await ReadPhaseAsync(token).ConfigureAwait(false), "EndOfGame", StringComparison.OrdinalIgnoreCase))
                        continue;
                    lock (_sync)
                    {
                        if (!IsStillEnabledForReturn() || _manualDismissInFlight ||
                            (gameId > 0 && _manualDismissGame == gameId && SameOwner(_manualDismissOwner, _episodeOwner))) return;
                        _returnPending = true;
                    }
                    var response = await SendScopedAsync("POST", LeaguePostGameWriteApiClient.PlayAgainPath,
                        null, token).ConfigureAwait(false);
                    AppLog.Info("League auto return lobby: " + (IsSuccess(response) ? "submitted" : "submission-unverified"));
                    if ((StatusCode(response) == 404 || StatusCode(response) == 405) && gameId > 0 &&
                        CanSkipSequence() && IsStillEnabledForReturn() &&
                        await ReadPostGameIdAsync(token).ConfigureAwait(false) == gameId &&
                        string.Equals(await ReadPhaseAsync(token).ConfigureAwait(false), "EndOfGame", StringComparison.OrdinalIgnoreCase))
                    {
                        lock (_sync)
                        {
                            if (!_returnPending || !IsStillEnabledForReturn() || !CanSkipSequence()) return;
                            _dismissingStats = true;
                        }
                        var dismissed = await SendScopedAsync("POST", LeaguePostGameWriteApiClient.DismissStatsPath,
                            null, token).ConfigureAwait(false);
                        AppLog.Info("League end-of-game dismiss stats: " + (IsSuccess(dismissed) ? "submitted" : "unverified"));
                    }
                    // Even a lost response may have moved the client. Never repeat play-again blindly.
                    for (var check = 0; check < 10; check++)
                    {
                        await _clock.Delay(TimeSpan.FromMilliseconds(600), token).ConfigureAwait(false);
                        var observed = await ReadPhaseAsync(token).ConfigureAwait(false);
                        lock (_sync)
                        {
                            if (!_returnPending || !IsOwnerCurrentLocked()) return;
                            if (IsKnownPostGameExit(observed))
                            {
                                FinishReturnLocked(ResolveObservedReturn(observed, _dismissingStats));
                                return;
                            }
                        }
                    }
                    lock (_sync) if (_returnPending && IsOwnerCurrentLocked())
                        FinishReturnLocked(_dismissingStats ? "stats-dismiss-unverified" : "return-unverified");
                    return;
                }
                if (IsKnownPostGameExit(phase))
                {
                    lock (_sync) if (IsOwnerCurrentLocked()) FinishReturnLocked("phase-ineligible");
                    return;
                }
                if (!skipAttempted && string.Equals(phase, "PreEndOfGame", StringComparison.OrdinalIgnoreCase) &&
                    CanSkipSequence())
                {
                    var current = await _read.TryGetBytesAsync(CurrentSequenceEventPath, token).ConfigureAwait(false);
                    var sequence = ReadString(ParseObject(current), "name");
                    if (!string.IsNullOrWhiteSpace(sequence) &&
                        !string.Equals(sequence, "missions-celebration", StringComparison.Ordinal) &&
                        sequence.IndexOf("honor", StringComparison.OrdinalIgnoreCase) < 0 &&
                        CanSkipSequence() && IsStillEnabledForReturn())
                    {
                        var fresh = await ReadPhaseAsync(token).ConfigureAwait(false);
                        if (string.Equals(fresh, "PreEndOfGame", StringComparison.OrdinalIgnoreCase) &&
                            CanSkipSequence() && IsStillEnabledForReturn())
                        {
                            var confirmation = await _read.TryGetBytesAsync(CurrentSequenceEventPath, token).ConfigureAwait(false);
                            if (string.Equals(sequence, ReadString(ParseObject(confirmation), "name"), StringComparison.Ordinal) &&
                                CanSkipSequence() && IsStillEnabledForReturn())
                            {
                                skipAttempted = true;
                                var response = await SendScopedAsync("POST", LeaguePostGameWriteApiClient.SkipPreEndOfGamePath,
                                    null, token).ConfigureAwait(false);
                                AppLog.Info("League pre-end-of-game skip: " + (IsSuccess(response) ? "submitted" : "unverified"));
                            }
                        }
                    }
                }
                await _clock.Delay(TimeSpan.FromMilliseconds(600), token).ConfigureAwait(false);
            }
            lock (_sync) if (IsOwnerCurrentLocked()) FinishReturnLocked("phase-timeout");
        }

        private bool CanSkipSequence()
        {
            lock (_sync)
                return _missionCancellation == null && (!_autoHonor || _lastHonorStatus != null &&
                    (_lastHonorStatus.State == "success" || _lastHonorStatus.State == "skipped" &&
                     (_lastHonorStatus.Detail == "no-votes" || _lastHonorStatus.Detail == "strategy-opt-out")));
        }

        private async Task<string> ReadPhaseAsync(CancellationToken token)
        {
            var bytes = await _read.TryGetBytesAsync(GameflowPhasePath, token).ConfigureAwait(false);
            if (bytes == null || bytes.Length == 0 || bytes.Length > 256) return null;
            try { return new JavaScriptSerializer().Deserialize<string>(Encoding.UTF8.GetString(bytes)); }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private async Task<long> ReadPostGameIdAsync(CancellationToken token)
        {
            var gameflow = ParseObject(await _read.TryGetBytesAsync(GameflowSessionPath, token).ConfigureAwait(false));
            token.ThrowIfCancellationRequested();
            return ReadLong(ReadDictionary(gameflow, "gameData"), "gameId");
        }

        private static string ResolveObservedReturn(string phase, bool dismissing)
        {
            if (string.Equals(phase, "Lobby", StringComparison.OrdinalIgnoreCase)) return "lobby-observed";
            if (dismissing && string.Equals(phase, "None", StringComparison.OrdinalIgnoreCase))
                return "stats-dismissed-observed";
            return "phase-changed-unverified";
        }

        private void FinishReturnLocked(string outcome)
        {
            _returnPending = false;
            _dismissingStats = false;
            _lastReturnOutcome = outcome;
            AppLog.Info("League auto return lobby: " + outcome);
        }

        private async Task RunHonorAsync(CancellationToken cycleToken)
        {
            CancellationTokenSource honorCancellation;
            lock (_sync)
            {
                if (_disposed || !_insidePostGame || !_autoHonor) return;
                if (_honorCancellation != null) return;
                honorCancellation = CancellationTokenSource.CreateLinkedTokenSource(cycleToken);
                _honorCancellation = honorCancellation;
            }

            try
            {
                var cancellationToken = honorCancellation.Token;
                LeagueHonorBallot ballot;
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    deadline.CancelAfter(BallotWaitLimit);
                    try { ballot = await WaitForBallotAsync(deadline.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && deadline.IsCancellationRequested)
                    { ballot = null; }
                }
                cancellationToken.ThrowIfCancellationRequested();
                if (ballot == null)
                {
                    PublishHonorStatus(Status(0, "skipped", "none", "ballot-timeout", 0, 0, null, false), cancellationToken);
                }
                else if (ballot.GameId <= 0)
                {
                    PublishHonorStatus(Status(ballot.GameId, "skipped", "none", "invalid-game", 0, 0, null, false), cancellationToken);
                }
                else if (ballot.Votes <= 0)
                {
                    PublishHonorStatus(Status(ballot.GameId, "skipped", "none", "no-votes", 0, 0, null, false), cancellationToken);
                }
                else
                {
                    await TryHonorBallotAsync(ballot, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                if (cycleToken.IsCancellationRequested || !honorCancellation.IsCancellationRequested)
                    throw;
                AppLog.Info("League auto honor: cancelled/disabled");
            }
            finally
            {
                lock (_sync)
                {
                    if (ReferenceEquals(_honorCancellation, honorCancellation))
                        _honorCancellation = null;
                }
                honorCancellation.Dispose();
            }
        }

        private async Task<LeagueHonorBallot> WaitForBallotAsync(CancellationToken cancellationToken)
        {
            var elapsed = TimeSpan.Zero;
            while (elapsed < BallotWaitLimit)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!IsStillEnabledForHonor()) return null;
                var bytes = await _read.TryGetBytesAsync(BallotPath, cancellationToken).ConfigureAwait(false);
                var ballot = ParseBallot(bytes);
                if (ballot != null && ballot.GameId > 0 && ballot.HasVoteCount)
                {
                    var gameflow = ParseObject(await _read.TryGetBytesAsync(GameflowSessionPath, cancellationToken)
                        .ConfigureAwait(false));
                    var expectedGameId = ReadLong(ReadDictionary(gameflow, "gameData"), "gameId");
                    if ((expectedGameId == ballot.GameId || (expectedGameId <= 0 && _sessionProvider == null)) &&
                        (ballot.Votes == 0 || ballot.Allies.Concat(ballot.Opponents).Any(IsEligibleIdentity)))
                        return ballot;
                }
                if (elapsed >= BallotPollInterval)
                    await TryRefreshBallotAsync(cancellationToken).ConfigureAwait(false);

                var remaining = BallotWaitLimit - elapsed;
                var delay = remaining < BallotPollInterval ? remaining : BallotPollInterval;
                if (delay <= TimeSpan.Zero) break;
                await _clock.Delay(delay, cancellationToken).ConfigureAwait(false);
                elapsed += delay;
            }
            return null;
        }

        private async Task TryRefreshBallotAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            lock (_sync)
            {
                if (_ballotRefreshAttempted || !IsStillEnabledForHonor()) return;
                _ballotRefreshAttempted = true;
            }
            var response = await SendScopedAsync("POST", LeaguePostGameWriteApiClient.HonorBallotRefreshPath,
                null, token).ConfigureAwait(false);
            AppLog.Info("League honor ballot refresh: " + (IsSuccess(response) ? "submitted" : "unverified"));
        }

        private static bool IsEligibleIdentity(LeagueHonorCandidate candidate)
        {
            return candidate != null && !candidate.BotPlayer && !string.IsNullOrWhiteSpace(candidate.Puuid);
        }

        private async Task TryHonorBallotAsync(LeagueHonorBallot ballot, CancellationToken cancellationToken)
        {
            string strategy;
            int voteLimit;
            lock (_sync)
            {
                strategy = _honorStrategy;
                voteLimit = _honorVoteLimit;
            }
            if (strategy == LeagueHonorStrategy.OptOut)
            {
                PublishHonorStatus(Status(ballot.GameId, "skipped", "none", "strategy-opt-out", 0, 0, null, false), cancellationToken);
                return;
            }
            var selfPuuid = await TryReadSelfPuuidAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(selfPuuid))
            {
                PublishHonorStatus(Status(ballot.GameId, "skipped", "none", "self-unavailable", 0, 0, null, false), cancellationToken);
                return;
            }
            var eligibleAllies = ballot.Allies
                .Where(item => item != null && !item.BotPlayer && !string.IsNullOrWhiteSpace(item.Puuid))
                .Where(item => string.IsNullOrEmpty(selfPuuid) || !string.Equals(item.Puuid, selfPuuid, StringComparison.Ordinal))
                .Where(item => !ballot.HonoredPuuids.Contains(item.Puuid, StringComparer.Ordinal))
                .GroupBy(item => item.Puuid, StringComparer.Ordinal)
                .Select(group => group.First())
                .ToList();
            var candidates = eligibleAllies;
            var preferred = new List<LeagueHonorCandidate>();
            if (strategy == LeagueHonorStrategy.OnlyLobbyMember || strategy == LeagueHonorStrategy.PreferLobbyMember)
            {
                var party = ParsePartyMembers(await _read.TryGetBytesAsync(EndOfGamePartyPath, cancellationToken)
                    .ConfigureAwait(false));
                cancellationToken.ThrowIfCancellationRequested();
                if (party != null)
                {
                    preferred = eligibleAllies.Where(item => party.Contains(item.Puuid)).ToList();
                    if (strategy == LeagueHonorStrategy.OnlyLobbyMember)
                        candidates = preferred;
                }
                else if (strategy == LeagueHonorStrategy.OnlyLobbyMember)
                {
                    PublishHonorStatus(Status(ballot.GameId, "skipped", "none", "party-unavailable", 0, 0, null, false), cancellationToken);
                    return;
                }
            }
            else if (strategy == LeagueHonorStrategy.AllIncludingOpponent)
            {
                candidates = eligibleAllies.Concat(ballot.Opponents
                    .Where(item => item != null && !item.BotPlayer && !string.IsNullOrWhiteSpace(item.Puuid))
                    .Where(item => item.Puuid != selfPuuid && !ballot.HonoredPuuids.Contains(item.Puuid, StringComparer.Ordinal)))
                    .GroupBy(item => item.Puuid, StringComparer.Ordinal)
                    .Select(group => group.First()).ToList();
            }
            if (candidates.Count == 0)
            {
                PublishHonorStatus(Status(ballot.GameId, "skipped", "none", "no-eligible-target", 0, 0, null, false), cancellationToken);
                return;
            }

            var targets = new List<LeagueHonorCandidate>();
            var budget = Math.Min(ballot.Votes, candidates.Count);
            if (voteLimit > 0) budget = Math.Min(budget, Math.Max(0, voteLimit - ballot.SelectedCount));
            if (budget == 0)
            {
                PublishHonorStatus(Status(ballot.GameId, "skipped", "none", "vote-limit-reached", 0, 0, null, false), cancellationToken);
                return;
            }
            var submitPartialBallot = voteLimit > 0 && budget < ballot.Votes;
            if (preferred.Count > 0 && strategy == LeagueHonorStrategy.PreferLobbyMember)
                TakeRandomTargets(preferred, budget, targets);
            TakeRandomTargets(candidates, budget, targets);
            cancellationToken.ThrowIfCancellationRequested();

            if (targets.Count == 1)
            {
                var selected = targets[0];
                if (selected.SummonerId > 0)
                {
                    var v2 = await TryHonorV2Async(ballot, selected, cancellationToken).ConfigureAwait(false);
                    if (v2 != null)
                    {
                        if (v2.State == "success" && submitPartialBallot)
                            v2 = await CompleteLimitedBallotAsync(v2, targets, cancellationToken).ConfigureAwait(false);
                        PublishHonorStatus(v2, cancellationToken);
                        return;
                    }
                }
                PublishHonorStatus(await TryHonorLegacyAsync(ballot, selected, cancellationToken).ConfigureAwait(false), cancellationToken);
                return;
            }

            var confirmed = 0;
            var attempts = 0;
            var lastHttpStatus = 0;
            if (targets.All(item => item.SummonerId > 0))
            {
                foreach (var selected in targets)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var before = ballot;
                    if (confirmed > 0)
                    {
                        var current = ParseBallot(await _read.TryGetBytesAsync(BallotPath, cancellationToken)
                            .ConfigureAwait(false));
                        cancellationToken.ThrowIfCancellationRequested();
                        if (current == null || current.GameId != ballot.GameId || !current.HasVoteCount || current.Votes <= 0 ||
                            current.HonoredPuuids.Contains(selected.Puuid, StringComparer.Ordinal) ||
                            !ContainsCandidate(current, selected))
                        {
                            PublishHonorStatus(Status(ballot.GameId, "unknown", "v2",
                                "votes-confirmed=" + confirmed + "/" + targets.Count + ";ballot-changed",
                                lastHttpStatus, attempts, null, false), cancellationToken);
                            return;
                        }
                        var currentSelf = await TryReadSelfPuuidAsync(cancellationToken).ConfigureAwait(false);
                        if (!string.Equals(currentSelf, selfPuuid, StringComparison.Ordinal))
                        {
                            PublishHonorStatus(Status(ballot.GameId, "unknown", "v2",
                                "votes-confirmed=" + confirmed + "/" + targets.Count + ";account-changed",
                                lastHttpStatus, attempts, null, false), cancellationToken);
                            return;
                        }
                        before = current;
                    }
                    var result = await TryHonorV2Async(before, selected, cancellationToken).ConfigureAwait(false);
                    if (result == null)
                    {
                        if (confirmed == 0) break;
                        PublishHonorStatus(Status(ballot.GameId, "unknown", "v2",
                            "votes-confirmed=" + confirmed + "/" + targets.Count + ";route-unavailable", 404,
                            attempts + 1, null, false), cancellationToken);
                        return;
                    }

                    attempts += result.Attempts;
                    lastHttpStatus = result.HttpStatus;
                    if (result.State != "success")
                    {
                        PublishHonorStatus(Status(ballot.GameId, result.State, "v2",
                            "votes-confirmed=" + confirmed + "/" + targets.Count + ";" + result.Detail,
                            result.HttpStatus, attempts, null, false), cancellationToken);
                        return;
                    }
                    confirmed++;
                }
                if (confirmed == targets.Count)
                {
                    var result = Status(ballot.GameId, "success", "v2",
                        "votes-confirmed=" + confirmed + "/" + targets.Count,
                        lastHttpStatus, attempts, null, false);
                    if (submitPartialBallot)
                        result = await CompleteLimitedBallotAsync(result, targets, cancellationToken).ConfigureAwait(false);
                    PublishHonorStatus(result, cancellationToken);
                    return;
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            PublishHonorStatus(await TryHonorLegacyBallotAsync(ballot, targets, cancellationToken).ConfigureAwait(false), cancellationToken);
        }

        private async Task<LeagueHonorAttemptStatus> CompleteLimitedBallotAsync(LeagueHonorAttemptStatus result,
            List<LeagueHonorCandidate> confirmed, CancellationToken token)
        {
            var phase = await ReadPhaseAsync(token).ConfigureAwait(false);
            if (string.Equals(phase, "EndOfGame", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(phase, "Lobby", StringComparison.OrdinalIgnoreCase)) return result;

            var ballot = IsPostGamePhase(phase)
                ? ParseBallot(await _read.TryGetBytesAsync(BallotPath, token).ConfigureAwait(false)) : null;
            if (ballot != null && ballot.GameId == result.GameId && ballot.HasVoteCount &&
                confirmed.All(player => ballot.HonoredPuuids.Contains(player.Puuid, StringComparer.Ordinal)) &&
                await ReadPostGameIdAsync(token).ConfigureAwait(false) == result.GameId &&
                string.Equals(phase, await ReadPhaseAsync(token).ConfigureAwait(false), StringComparison.OrdinalIgnoreCase) &&
                IsStillEnabledForHonor())
            {
                token.ThrowIfCancellationRequested();
                var response = await SendScopedAsync("POST", LeaguePostGameWriteApiClient.HonorBallotSubmitPath,
                    null, token).ConfigureAwait(false);
                result.Attempts++;
                result.HttpStatus = StatusCode(response);
                foreach (var delay in VerificationDelays)
                {
                    await _clock.Delay(delay, token).ConfigureAwait(false);
                    if (!IsStillEnabledForHonor()) break;
                    phase = await ReadPhaseAsync(token).ConfigureAwait(false);
                    if (string.Equals(phase, "EndOfGame", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(phase, "Lobby", StringComparison.OrdinalIgnoreCase))
                    {
                        result.Detail += ";limited-ballot-exit-observed";
                        return result;
                    }
                    if (IsKnownPostGameExit(phase)) break;
                }
            }
            result.State = "unknown";
            result.Detail += ";limited-ballot-completion-unverified";
            return result;
        }

        private void TakeRandomTargets(
            IEnumerable<LeagueHonorCandidate> pool,
            int budget,
            List<LeagueHonorCandidate> selected)
        {
            var remaining = pool.Where(item => !selected.Any(existing => existing.Puuid == item.Puuid)).ToList();
            while (selected.Count < budget && remaining.Count > 0)
            {
                var index = _chooseIndex(remaining.Count);
                if (index < 0 || index >= remaining.Count) index = 0;
                selected.Add(remaining[index]);
                remaining.RemoveAt(index);
            }
        }

        private async Task<LeagueHonorAttemptStatus> TryHonorLegacyBallotAsync(
            LeagueHonorBallot ballot,
            List<LeagueHonorCandidate> targets,
            CancellationToken cancellationToken)
        {
            var sent = 0;
            var failedStatus = 0;
            foreach (var selected in targets)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!await CanSendHonorAsync(ballot.GameId, cancellationToken).ConfigureAwait(false)) break;
                var body = _json.Serialize(new Dictionary<string, object>
                {
                    { "puuid", selected.Puuid },
                    { "honorType", "HEART" }
                });
                var response = await SendScopedAsync("POST", LeaguePostGameWriteApiClient.HonorPath,
                    body, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (!IsSuccess(response))
                {
                    failedStatus = StatusCode(response);
                    break;
                }
                sent++;
            }

            if (sent == 0)
                return Status(ballot.GameId, failedStatus == 0 ? "unknown" : "failed", "legacy",
                    "votes-sent=0/" + targets.Count + ";honor-submit-failed", failedStatus, 1, null, false);

            cancellationToken.ThrowIfCancellationRequested();
            if (!await CanSendHonorAsync(ballot.GameId, cancellationToken).ConfigureAwait(false))
                return Status(ballot.GameId, "unknown", "legacy", "ballot-context-changed", 0, sent, null, false);
            var completed = await SendScopedAsync("POST", LeaguePostGameWriteApiClient.HonorBallotSubmitPath,
                null, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsSuccess(completed))
                return Status(ballot.GameId, "unknown", "legacy",
                    "votes-sent=" + sent + "/" + targets.Count + ";ballot-submit-unverified",
                    StatusCode(completed), sent + 1, null, false);

            var verified = await VerifyHonorBallotAsync(ballot, targets.Take(sent).ToList(), cancellationToken)
                .ConfigureAwait(false);
            var allConfirmed = verified == sent && failedStatus == 0;
            return Status(ballot.GameId, allConfirmed ? "success" : "unknown", "legacy",
                "votes-confirmed=" + verified + "/" + targets.Count + ";votes-sent=" + sent,
                StatusCode(completed), sent + 1, null, false);
        }

        private async Task<int> VerifyHonorBallotAsync(
            LeagueHonorBallot before,
            List<LeagueHonorCandidate> targets,
            CancellationToken cancellationToken)
        {
            var verified = 0;
            foreach (var delay in VerificationDelays)
            {
                await _clock.Delay(delay, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                var choicesBytes = await _read.TryGetBytesAsync(TeamChoicesPath, cancellationToken).ConfigureAwait(false);
                List<string> choices;
                string shape;
                var hasChoices = TryParseTeamChoices(choicesBytes, out choices, out shape);
                var after = ParseBallot(await _read.TryGetBytesAsync(BallotPath, cancellationToken).ConfigureAwait(false));
                var honored = after != null && after.GameId == before.GameId ? after.HonoredPuuids : new List<string>();
                verified = targets.Count(target =>
                {
                    if (honored.Contains(target.Puuid, StringComparer.Ordinal)) return true;
                    string matchedBy;
                    return after != null && after.GameId == before.GameId &&
                        hasChoices && MatchesTeamChoice(choices, target, out matchedBy);
                });
                if (verified == targets.Count) return verified;
            }
            return verified;
        }

        private HashSet<string> ParsePartyMembers(byte[] bytes)
        {
            var root = ParseObject(bytes);
            if (root == null) return null;
            var members = new HashSet<string>(StringComparer.Ordinal);
            foreach (var key in new[] { "eogPlayers", "leftPlayers", "readyPlayers" })
            {
                var values = ReadValue(root, key) as IEnumerable;
                if (values == null || values is string) continue;
                foreach (var item in values)
                {
                    var id = item as string;
                    if (!string.IsNullOrWhiteSpace(id)) members.Add(id);
                }
            }
            return members;
        }

        private async Task<LeagueHonorAttemptStatus> TryHonorV2Async(
            LeagueHonorBallot ballot,
            LeagueHonorCandidate selected,
            CancellationToken cancellationToken)
        {
            var body = _json.Serialize(new Dictionary<string, object>
            {
                { "summonerId", selected.SummonerId },
                { "puuid", selected.Puuid },
                { "honorType", "HEART" },
                { "gameId", ballot.GameId }
            });

            cancellationToken.ThrowIfCancellationRequested();
            if (!await CanSendHonorAsync(ballot.GameId, cancellationToken).ConfigureAwait(false))
                return Status(ballot.GameId, "skipped", "v2", "ballot-context-changed", 0, 0, selected, false);
            var attempts = 1;
            var response = await SendScopedAsync(
                "POST",
                LeaguePostGameWriteApiClient.HonorV2Path,
                body,
                cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            if (response != null && (response.StatusCode == 404 || response.StatusCode == 405))
            {
                AppLog.Info("League auto honor V2 unavailable; falling back to legacy honor route. status=" + response.StatusCode);
                return null;
            }

            var verification = await VerifyHonorAsync(ballot, selected, cancellationToken).ConfigureAwait(false);
            if (string.Equals(verification.State, "confirmed", StringComparison.Ordinal))
                return Status(ballot.GameId, "success", "v2", verification.Detail, StatusCode(response), attempts, selected, true);

            var safeRetry = response != null && response.StatusCode >= 500 &&
                string.Equals(verification.State, "not-applied", StringComparison.Ordinal);
            if (safeRetry)
            {
                await _clock.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (!await CanSendHonorAsync(ballot.GameId, cancellationToken).ConfigureAwait(false))
                    return Status(ballot.GameId, "unknown", "v2", "ballot-context-changed", StatusCode(response), attempts, selected, false);
                attempts++;
                response = await SendScopedAsync(
                    "POST",
                    LeaguePostGameWriteApiClient.HonorV2Path,
                    body,
                    cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                verification = await VerifyHonorAsync(ballot, selected, cancellationToken).ConfigureAwait(false);
                if (string.Equals(verification.State, "confirmed", StringComparison.Ordinal))
                    return Status(ballot.GameId, "success", "v2", verification.Detail + ";safe-retry", StatusCode(response), attempts, selected, true);
            }

            if (IsSuccess(response))
                return Status(ballot.GameId, "unknown", "v2", "submitted-unverified:" + verification.Detail, StatusCode(response), attempts, selected, true);

            return Status(ballot.GameId, response == null ? "unknown" : "failed", "v2",
                "submit-failed:" + verification.Detail, StatusCode(response), attempts, selected, true);
        }

        private async Task<LeagueHonorAttemptStatus> TryHonorLegacyAsync(
            LeagueHonorBallot ballot,
            LeagueHonorCandidate selected,
            CancellationToken cancellationToken)
        {
            var body = _json.Serialize(new Dictionary<string, object>
            {
                { "puuid", selected.Puuid },
                { "honorType", "HEART" }
            });
            cancellationToken.ThrowIfCancellationRequested();
            if (!await CanSendHonorAsync(ballot.GameId, cancellationToken).ConfigureAwait(false))
                return Status(ballot.GameId, "skipped", "legacy", "ballot-context-changed", 0, 0, selected, false);
            var honorResponse = await SendScopedAsync(
                "POST",
                LeaguePostGameWriteApiClient.HonorPath,
                body,
                cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsSuccess(honorResponse))
                return Status(ballot.GameId, "failed", "legacy", "honor-submit-failed", StatusCode(honorResponse), 1, selected, true);

            if (!await CanSendHonorAsync(ballot.GameId, cancellationToken).ConfigureAwait(false))
                return Status(ballot.GameId, "unknown", "legacy", "ballot-context-changed", 0, 1, selected, false);
            var ballotResponse = await SendScopedAsync(
                "POST",
                LeaguePostGameWriteApiClient.HonorBallotSubmitPath,
                null,
                cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsSuccess(ballotResponse))
                return Status(ballot.GameId, "unknown", "legacy", "honor-sent-ballot-submit-failed", StatusCode(ballotResponse), 1, selected, true);

            var verification = await VerifyHonorAsync(ballot, selected, cancellationToken).ConfigureAwait(false);
            if (string.Equals(verification.State, "confirmed", StringComparison.Ordinal))
                return Status(ballot.GameId, "success", "legacy", verification.Detail, StatusCode(ballotResponse), 1, selected, true);

            return Status(ballot.GameId, "unknown", "legacy", "submitted-unverified:" + verification.Detail, StatusCode(ballotResponse), 1, selected, true);
        }

        private async Task<LeagueHonorVerificationResult> VerifyHonorAsync(
            LeagueHonorBallot before,
            LeagueHonorCandidate selected,
            CancellationToken cancellationToken)
        {
            var sameGameBallotSeen = false;
            var targetStillEligibleOnLastRead = false;
            var voteCountUnchangedOnLastRead = false;
            var completionSeen = false;
            var teamChoicesRead = false;
            var teamChoicesCount = 0;
            var teamChoicesShape = "none";

            foreach (var delay in VerificationDelays)
            {
                await _clock.Delay(delay, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();

                var choicesBytes = await _read.TryGetBytesAsync(TeamChoicesPath, cancellationToken).ConfigureAwait(false);
                List<string> choices;
                string shape;
                var hasChoices = TryParseTeamChoices(choicesBytes, out choices, out shape);
                if (hasChoices)
                {
                    teamChoicesRead = true;
                    teamChoicesCount = choices.Count;
                    teamChoicesShape = shape;
                }

                var ballotBytes = await _read.TryGetBytesAsync(BallotPath, cancellationToken).ConfigureAwait(false);
                var after = ParseBallot(ballotBytes);
                targetStillEligibleOnLastRead = false;
                voteCountUnchangedOnLastRead = false;
                if (after != null && after.GameId == before.GameId)
                {
                    sameGameBallotSeen = true;
                    string matchKind;
                    if (hasChoices && MatchesTeamChoice(choices, selected, out matchKind))
                        return Verification("confirmed", "team-choices-confirmed:" + matchKind);
                    if (!string.IsNullOrWhiteSpace(selected.Puuid) &&
                        after.HonoredPuuids.Contains(selected.Puuid, StringComparer.Ordinal))
                        return Verification("confirmed", "ballot-honored-player-confirmed");

                    targetStillEligibleOnLastRead = ContainsCandidate(after, selected);
                    voteCountUnchangedOnLastRead = false;
                    if (before.HasVoteCount && after.HasVoteCount)
                    {
                        voteCountUnchangedOnLastRead = after.Votes == before.Votes;
                    }
                }

                if (targetStillEligibleOnLastRead && voteCountUnchangedOnLastRead)
                    await TryRefreshBallotAsync(cancellationToken).ConfigureAwait(false);

                var completionBytes = await _read.TryGetBytesAsync(VoteCompletionPath, cancellationToken).ConfigureAwait(false);
                long completionGameId;
                bool fullTeamVote;
                if (TryParseVoteCompletion(completionBytes, out completionGameId, out fullTeamVote) &&
                    (completionGameId == 0 || completionGameId == before.GameId))
                {
                    completionSeen = true;
                }
            }

            var diagnostic = teamChoicesRead
                ? ";team-choices-count=" + teamChoicesCount + ";team-choices-shape=" + teamChoicesShape
                : ";team-choices-unreadable";
            if (completionSeen) diagnostic += ";completion-readable";

            if (sameGameBallotSeen && targetStillEligibleOnLastRead && before.HasVoteCount && voteCountUnchangedOnLastRead)
                return Verification("not-applied", "same-game-ballot-unchanged" + diagnostic);

            return Verification("unknown", "no-authoritative-confirmation" + diagnostic);
        }

        private async Task<string> TryReadSelfPuuidAsync(CancellationToken cancellationToken)
        {
            var bytes = await _read.TryGetBytesAsync(CurrentSummonerPath, cancellationToken).ConfigureAwait(false);
            var root = ParseObject(bytes);
            object value;
            return root != null && root.TryGetValue("puuid", out value) && value != null ? Convert.ToString(value) : null;
        }

        private async Task<bool> CanSendHonorAsync(long gameId, CancellationToken token)
        {
            // Unscoped fixture/legacy callers retain the established injected-reader contract.
            if (_sessionProvider == null) return IsStillEnabledForHonor();
            return await ReadPostGameIdAsync(token).ConfigureAwait(false) == gameId &&
                IsPostGamePhase(await ReadPhaseAsync(token).ConfigureAwait(false)) && IsStillEnabledForHonor();
        }

        internal LeagueHonorBallot ParseBallot(byte[] bytes)
        {
            var root = ParseObject(bytes);
            if (root == null) return null;
            var ballot = new LeagueHonorBallot { GameId = ReadLong(root, "gameId") };

            int votes;
            var totalVotePool = root.ContainsKey("votePool");
            var rawVotes = totalVotePool
                ? ReadValue(ReadDictionary(root, "votePool"), "votes") : ReadValue(root, "numVotes");
            if (rawVotes != null && int.TryParse(Convert.ToString(rawVotes, CultureInfo.InvariantCulture),
                NumberStyles.None, CultureInfo.InvariantCulture, out votes))
            {
                ballot.HasVoteCount = true;
                ballot.Votes = votes;
            }

            var modernAllies = EnumerateDictionaries(ReadValue(root, "eligibleAllies")).ToList();
            var rows = root.ContainsKey("eligibleAllies")
                ? modernAllies
                : EnumerateDictionaries(ReadValue(root, "eligiblePlayers")).ToList();
            foreach (var row in rows)
            {
                ballot.Allies.Add(new LeagueHonorCandidate
                {
                    Puuid = ReadString(row, "puuid"),
                    SummonerId = ReadLongAny(row, "summonerId", "summonerID"),
                    BotPlayer = ReadBool(row, "botPlayer")
                });
            }

            foreach (var row in EnumerateDictionaries(ReadValue(root, "eligibleOpponents")))
            {
                ballot.Opponents.Add(new LeagueHonorCandidate
                {
                    Puuid = ReadString(row, "puuid"),
                    SummonerId = ReadLongAny(row, "summonerId", "summonerID"),
                    BotPlayer = ReadBool(row, "botPlayer")
                });
            }

            var rawHonored = ReadValue(root, "honoredPlayers");
            if (ballot.HasVoteCount && rawHonored != null)
            {
                var selections = rawHonored as object[];
                ballot.HasVoteCount = selections != null;
                ballot.SelectedCount = selections?.Length ?? 0;
                if (selections == null) ballot.Votes = 0;
                else if (totalVotePool) ballot.Votes = Math.Max(0, ballot.Votes - ballot.SelectedCount);
            }
            foreach (var row in EnumerateDictionaries(rawHonored))
            {
                var puuid = ReadString(row, "puuid");
                if (!string.IsNullOrWhiteSpace(puuid) && !ballot.HonoredPuuids.Contains(puuid, StringComparer.Ordinal))
                    ballot.HonoredPuuids.Add(puuid);
            }

            return ballot;
        }

        internal static bool IsPostGamePhase(string phase)
        {
            return string.Equals(phase, "WaitingForStats", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(phase, "PreEndOfGame", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(phase, "EndOfGame", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsKnownPostGameExit(string phase)
        {
            switch (phase?.ToUpperInvariant())
            {
                case "NONE": case "LOBBY": case "MATCHMAKING": case "READYCHECK": case "CHAMPSELECT":
                case "GAMESTART": case "INPROGRESS": case "RECONNECT": case "WATCHINPROGRESS":
                case "CHECKEDINTOTOURNAMENT": case "FAILEDTOLAUNCH": case "TERMINATEDINERROR":
                    return true;
                default: return false;
            }
        }

        internal static TimeSpan ResolveReturnDelay(string phase)
        {
            if (string.Equals(phase, "WaitingForStats", StringComparison.OrdinalIgnoreCase)) return TimeSpan.FromSeconds(10);
            if (string.Equals(phase, "PreEndOfGame", StringComparison.OrdinalIgnoreCase)) return TimeSpan.FromMilliseconds(3250);
            return TimeSpan.FromMilliseconds(1575);
        }

        private bool IsStillEnabledForHonor()
        {
            lock (_sync) return !_disposed && _insidePostGame && _autoHonor && IsOwnerCurrentLocked();
        }

        private bool IsStillEnabledForReturn()
        {
            lock (_sync) return !_disposed && _insidePostGame && _autoReturn && IsOwnerCurrentLocked();
        }

        private async Task<LeagueClientWriteResponse> SendScopedAsync(
            string method, string path, string body, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            LeagueClientSession owner;
            lock (_sync)
            {
                if (_disposed || !IsOwnerCurrentLocked()) return null;
                owner = _episodeOwner;
            }
            var scoped = _write as ILeagueScopedPostGameWriteApi;
            if (_sessionProvider != null && scoped == null) return null;
            var response = _sessionProvider == null
                ? await _write.TrySendAsync(method, path, body, token).ConfigureAwait(false)
                : await scoped.TrySendAsync(method, path, body, owner, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            lock (_sync) return !_disposed && IsOwnerCurrentLocked() ? response : null;
        }

        private void PublishHonorStatus(LeagueHonorAttemptStatus status, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (status == null) return;
            Action<LeagueHonorAttemptStatus> handler;
            lock (_sync)
            {
                if (_disposed || !IsOwnerCurrentLocked()) return;
                token.ThrowIfCancellationRequested();
                _lastHonorStatus = status.Clone();
                handler = HonorAttemptCompleted;
            }

            AppLog.Info(
                "League auto honor result: gameId=" + status.GameId +
                "; state=" + (status.State ?? string.Empty) +
                "; route=" + (status.Route ?? string.Empty) +
                "; http=" + status.HttpStatus +
                "; attempts=" + status.Attempts +
                "; detail=" + (status.Detail ?? string.Empty));

            if (handler != null)
            {
                try { handler(status.Clone()); }
                catch (Exception exception) { AppLog.Info("League honor status observer skipped: " + exception.Message); }
            }
        }

        private static LeagueHonorAttemptStatus Status(
            long gameId,
            string state,
            string route,
            string detail,
            int httpStatus,
            int attempts,
            LeagueHonorCandidate selected,
            bool includeTarget)
        {
            return new LeagueHonorAttemptStatus
            {
                GameId = gameId,
                State = state,
                Route = route,
                Detail = detail,
                HttpStatus = httpStatus,
                Attempts = attempts,
                TargetSummonerId = includeTarget && selected != null ? selected.SummonerId : 0,
                TargetPuuidSuffix = includeTarget && selected != null ? MaskPuuid(selected.Puuid) : string.Empty,
                CompletedAtUtc = DateTime.UtcNow
            };
        }

        private static LeagueHonorVerificationResult Verification(string state, string detail)
        {
            return new LeagueHonorVerificationResult { State = state, Detail = detail };
        }

        private static int StatusCode(LeagueClientWriteResponse response)
        {
            return response == null ? 0 : response.StatusCode;
        }

        private static bool IsSuccess(LeagueClientWriteResponse response)
        {
            return response != null && response.IsSuccessStatusCode;
        }

        private static bool ContainsCandidate(LeagueHonorBallot ballot, LeagueHonorCandidate selected)
        {
            if (ballot == null || selected == null) return false;
            return ballot.Allies.Concat(ballot.Opponents).Any(candidate => candidate != null && !candidate.BotPlayer &&
                !string.IsNullOrWhiteSpace(selected.Puuid) && string.Equals(candidate.Puuid, selected.Puuid, StringComparison.Ordinal) &&
                (selected.SummonerId <= 0 || candidate.SummonerId == selected.SummonerId));
        }

        private bool TryParseTeamChoices(byte[] bytes, out List<string> values, out string shape)
        {
            values = new List<string>();
            shape = "none";
            if (bytes == null || bytes.Length == 0) return false;
            try
            {
                var parsed = _json.DeserializeObject(Encoding.UTF8.GetString(bytes));
                var enumerable = parsed as IEnumerable;
                if (enumerable == null || parsed is string || parsed is IDictionary) return false;
                var numeric = 0;
                var text = 0;
                foreach (var item in enumerable)
                {
                    if (item == null) continue;
                    if (!(item is string) && !(item is int) && !(item is long)) return false;
                    var value = Convert.ToString(item, CultureInfo.InvariantCulture);
                    if (string.IsNullOrWhiteSpace(value)) continue;
                    values.Add(value);
                    long number;
                    if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) numeric++;
                    else text++;
                }
                if (values.Count == 0) shape = "empty";
                else if (numeric == values.Count) shape = "numeric";
                else if (text == values.Count) shape = "text";
                else shape = "mixed";
                return true;
            }
            catch { return false; }
        }

        private static bool MatchesTeamChoice(List<string> choices, LeagueHonorCandidate selected, out string matchKind)
        {
            matchKind = null;
            if (choices == null || selected == null) return false;
            if (!string.IsNullOrWhiteSpace(selected.Puuid) && choices.Contains(selected.Puuid, StringComparer.Ordinal))
            {
                matchKind = "puuid";
                return true;
            }
            if (selected.SummonerId > 0)
            {
                var summonerId = selected.SummonerId.ToString(CultureInfo.InvariantCulture);
                if (choices.Contains(summonerId, StringComparer.Ordinal))
                {
                    matchKind = "summoner-id";
                    return true;
                }
            }
            return false;
        }

        private bool TryParseVoteCompletion(byte[] bytes, out long gameId, out bool fullTeamVote)
        {
            gameId = 0;
            fullTeamVote = false;
            var root = ParseObject(bytes);
            if (root == null) return false;
            gameId = ReadLongAny(root, "gameId", "game_id");
            fullTeamVote = ReadBoolAny(root, "fullTeamVote", "full_team_vote");
            return true;
        }

        private Dictionary<string, object> ParseObject(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return null;
            try { return _json.DeserializeObject(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>; }
            catch { return null; }
        }

        private static object ReadValue(Dictionary<string, object> source, string key)
        {
            object value;
            return source != null && source.TryGetValue(key, out value) ? value : null;
        }

        private static Dictionary<string, object> ReadDictionary(Dictionary<string, object> source, string key)
        {
            return ReadValue(source, key) as Dictionary<string, object>;
        }

        private static string ReadString(Dictionary<string, object> source, string key)
        {
            var value = ReadValue(source, key);
            return value == null ? null : Convert.ToString(value);
        }

        private static long ReadLong(Dictionary<string, object> source, string key)
        {
            try { return Convert.ToInt64(ReadValue(source, key)); }
            catch { return 0; }
        }

        private static long ReadLongAny(Dictionary<string, object> source, params string[] keys)
        {
            if (source == null || keys == null) return 0;
            foreach (var key in keys)
            {
                if (string.IsNullOrEmpty(key) || !source.ContainsKey(key)) continue;
                try { return Convert.ToInt64(ReadValue(source, key)); }
                catch { }
            }
            return 0;
        }

        private static int ReadInt(Dictionary<string, object> source, string key)
        {
            try { return Convert.ToInt32(ReadValue(source, key)); }
            catch { return 0; }
        }

        private static bool ReadBool(Dictionary<string, object> source, string key)
        {
            try { return Convert.ToBoolean(ReadValue(source, key)); }
            catch { return false; }
        }

        private static bool ReadBoolAny(Dictionary<string, object> source, params string[] keys)
        {
            if (source == null || keys == null) return false;
            foreach (var key in keys)
            {
                if (string.IsNullOrEmpty(key) || !source.ContainsKey(key)) continue;
                try { return Convert.ToBoolean(ReadValue(source, key)); }
                catch { }
            }
            return false;
        }

        private static IEnumerable<Dictionary<string, object>> EnumerateDictionaries(object value)
        {
            var enumerable = value as IEnumerable;
            if (enumerable == null || value is string) yield break;
            foreach (var item in enumerable)
            {
                var row = item as Dictionary<string, object>;
                if (row != null) yield return row;
            }
        }

        private static int CreateRandomIndex(int count)
        {
            if (count <= 1) return 0;
            return new Random(unchecked(Environment.TickCount * 31 + Thread.CurrentThread.ManagedThreadId)).Next(count);
        }

        private static string MaskPuuid(string puuid)
        {
            var value = (puuid ?? string.Empty).Trim();
            if (value.Length == 0) return string.Empty;
            return value.Length <= 8 ? "..." + value : "..." + value.Substring(value.Length - 8);
        }

        private void CancelHonorLocked()
        {
            var cancellation = _honorCancellation;
            _honorCancellation = null;
            if (cancellation == null) return;
            try { cancellation.Cancel(); }
            catch { }
        }

        private void CancelMissionLocked()
        {
            var request = _missionCancellation;
            _missionCancellation = null;
            if (request == null) return;
            try { request.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        private void CancelCycleLocked()
        {
            var cancellation = _cycleCancellation;
            _cycleCancellation = null;
            if (cancellation != null)
            {
                try { cancellation.Cancel(); }
                catch { }
                cancellation.Dispose();
            }
            CancelHonorLocked();
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                CancelCycleLocked();
                CancelMissionLocked();
                HonorAttemptCompleted = null;
            }
        }
    }

    internal static class LeagueTaskExtensions
    {
        public static async void Forget(this Task task, string operation)
        {
            try { await task.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            catch (Exception exception) { AppLog.Error(operation + " failed", exception); }
        }
    }
}
