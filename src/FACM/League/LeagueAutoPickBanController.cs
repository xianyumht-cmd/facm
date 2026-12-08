using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueAutoSelectAction
    {
        public int Id { get; set; }
        public int ChampionId { get; set; }
        public string Type { get; set; }
        public bool Completed { get; set; }
        public int QueueId { get; set; }
        public int LocalCellId { get; set; }
        public bool AllowSubsetPicks { get; set; }
        public string GameMode { get; set; }
        public string Role { get; set; }
        public string Group { get; set; }
        public string ContextKey { get; set; }
        public Dictionary<string, object> Timer { get; set; }
        public int TimeLeftMs { get; set; }
        public HashSet<int> TeammateIntentIds { get; set; } = new HashSet<int>();
    }

    internal sealed class LeagueAutoBenchEpisodeGuard
    {
        private int _heldChampion;
        private bool _blocked;
        internal bool MasteryReadAttempted;
        internal Dictionary<int, long> MasteryScores;
        internal bool MasterySwapAttempted;
        private readonly Dictionary<int, long> _benchFirstSeen = new Dictionary<int, long>();
        private readonly Dictionary<string, long> _tradeFirstSeen = new Dictionary<string, long>(StringComparer.Ordinal);

        internal int RemainingTradeDelayMs(string tradeKey, int configuredMs, int phaseTimeLeftMs, long timestamp)
        {
            if (string.IsNullOrEmpty(tradeKey)) return 0;
            long firstSeen;
            if (!_tradeFirstSeen.TryGetValue(tradeKey, out firstSeen))
            {
                if (_tradeFirstSeen.Count >= 32) _tradeFirstSeen.Clear();
                firstSeen = timestamp;
                _tradeFirstSeen.Add(tradeKey, firstSeen);
            }
            var elapsed = timestamp >= firstSeen
                ? (timestamp - firstSeen) * 1000d / Stopwatch.Frequency : 0d;
            var remaining = (int)Math.Max(0d, Math.Ceiling(
                Math.Max(0, Math.Min(15000, configuredMs)) - elapsed));
            return phaseTimeLeftMs > 0
                ? Math.Min(remaining, Math.Max(0, phaseTimeLeftMs - 1000)) : remaining;
        }

        internal void ClearTradeTiming() { _tradeFirstSeen.Clear(); }

        internal void ObserveBench(IReadOnlyList<int> championIds, long timestamp)
        {
            if (championIds == null) return;
            var visible = new HashSet<int>(championIds.Where(id => id > 0));
            foreach (var id in _benchFirstSeen.Keys.Where(id => !visible.Contains(id)).ToArray())
                _benchFirstSeen.Remove(id);
            foreach (var id in visible)
                if (!_benchFirstSeen.ContainsKey(id)) _benchFirstSeen.Add(id, timestamp);
        }

        internal int RemainingCooldownMs(int championId, int configuredMs, long timestamp)
        {
            if (configuredMs <= 0) return 0;
            long firstSeen;
            if (!_benchFirstSeen.TryGetValue(championId, out firstSeen)) return configuredMs;
            var elapsedTicks = Math.Max(0L, timestamp - firstSeen);
            var elapsedMs = elapsedTicks * 1000.0 / Stopwatch.Frequency;
            return (int)Math.Max(0, Math.Ceiling(configuredMs - elapsedMs));
        }

        internal bool AcceptObservedChampion(int id)
        {
            if (_blocked || id <= 0) return false;
            if (_heldChampion == 0) _heldChampion = id;
            if (_heldChampion == id) return true;
            _blocked = true; // A manual swap during this episode always takes precedence.
            return false;
        }

        internal void AcceptAutomaticSwap(int id) { _heldChampion = id; }
        internal void BlockUncertainWrite() { _blocked = true; }
    }

    internal sealed class LeagueChampionTradeRequest
    {
        public int Id { get; set; }
        public int RequestedChampionId { get; set; }
    }

    internal sealed class LeagueAutoPickBanController : IDisposable
    {
        internal const string SessionPath = "/lol-champ-select/v1/session";
        internal const string PickablePath = "/lol-champ-select/v1/pickable-champion-ids";
        internal const string BannablePath = "/lol-champ-select/v1/bannable-champion-ids";
        internal const string SubsetPath = "/lol-lobby-team-builder/champ-select/v1/subset-champion-list";
        internal const string OngoingChampionTradePath = "/lol-champ-select/v1/ongoing-champion-swap";
        internal static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

        private readonly ILeagueClientApi _read;
        private readonly ILeagueChampSelectActionWriteApi _write;
        private readonly ILeagueBenchSwapWriteApi _benchWrite;
        private readonly ILeagueChampionTradeWriteApi _tradeWrite;
        private readonly LeagueDraftSwapArbiter _swapArbiter;
        private readonly ILeagueMatchmakingClock _clock;
        private readonly Func<LeagueClientSession> _session;
        private readonly object _sync = new object();
        private CancellationTokenSource _episode;
        private LeagueClientSession _episodeOwner;
        private string _episodeGroupRevision;
        private string _episodeProviderRevision;
        private Task _running;
        private bool _inChampSelect;
        private bool _autoPick;
        private bool _autoBan;
        private bool _temporarilyDisabled;
        private int _pickId;
        private int _banId;
        private string _profilesJson = string.Empty;
        private IReadOnlyList<LeagueAutoSelectProfile> _profiles = Array.Empty<LeagueAutoSelectProfile>();
        private bool _disposed;

        public LeagueAutoPickBanController(ILeagueClientApi read, ILeagueChampSelectActionWriteApi write)
            : this(read, write, null, null, new LeagueMatchmakingSystemClock())
        {
        }

        public LeagueAutoPickBanController(ILeagueClientApi read,
            ILeagueChampSelectActionWriteApi write, ILeagueBenchSwapWriteApi benchWrite)
            : this(read, write, benchWrite, null, new LeagueMatchmakingSystemClock())
        {
        }

        public LeagueAutoPickBanController(ILeagueClientApi read,
            ILeagueChampSelectActionWriteApi write, ILeagueBenchSwapWriteApi benchWrite,
            ILeagueChampionTradeWriteApi tradeWrite)
            : this(read, write, benchWrite, tradeWrite, new LeagueMatchmakingSystemClock())
        {
        }

        internal LeagueAutoPickBanController(
            ILeagueClientApi read,
            ILeagueChampSelectActionWriteApi write,
            ILeagueMatchmakingClock clock)
            : this(read, write, null, null, clock)
        {
        }

        internal LeagueAutoPickBanController(
            ILeagueClientApi read,
            ILeagueChampSelectActionWriteApi write,
            ILeagueBenchSwapWriteApi benchWrite,
            ILeagueMatchmakingClock clock)
            : this(read, write, benchWrite, null, clock)
        {
        }

        public LeagueAutoPickBanController(ILeagueClientApi read,
            ILeagueChampSelectActionWriteApi write, ILeagueBenchSwapWriteApi benchWrite,
            ILeagueChampionTradeWriteApi tradeWrite, Func<LeagueClientSession> session)
            : this(read, write, benchWrite, tradeWrite, new LeagueMatchmakingSystemClock(), session)
        {
        }

        internal LeagueAutoPickBanController(
            ILeagueClientApi read,
            ILeagueChampSelectActionWriteApi write,
            ILeagueBenchSwapWriteApi benchWrite,
            ILeagueChampionTradeWriteApi tradeWrite,
            ILeagueMatchmakingClock clock)
            : this(read, write, benchWrite, tradeWrite, clock, null)
        {
        }

        internal LeagueAutoPickBanController(
            ILeagueClientApi read,
            ILeagueChampSelectActionWriteApi write,
            ILeagueBenchSwapWriteApi benchWrite,
            ILeagueChampionTradeWriteApi tradeWrite,
            ILeagueMatchmakingClock clock,
            Func<LeagueClientSession> session)
        {
            _session = session;
            _read = read ?? throw new ArgumentNullException(nameof(read));
            _write = write ?? throw new ArgumentNullException(nameof(write));
            _benchWrite = benchWrite;
            _tradeWrite = tradeWrite;
            _swapArbiter = LeagueDraftSwapArbiter.For((object)benchWrite ?? tradeWrite);
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        public void Configure(bool autoPick, int pickId, bool autoBan, int banId)
        {
            Configure(autoPick, pickId, autoBan, banId, string.Empty);
        }

        public void Configure(bool autoPick, int pickId, bool autoBan, int banId, string profilesJson, bool startCurrent = true)
        {
            pickId = Math.Max(0, Math.Min(10000, pickId));
            banId = Math.Max(0, Math.Min(10000, banId));
            profilesJson = profilesJson ?? string.Empty;
            var parsedProfiles = LeagueAutoSelectProfiles.Parse(profilesJson);
            CancellationTokenSource previous;
            lock (_sync)
            {
                if (_disposed || (_autoPick == autoPick && _autoBan == autoBan &&
                    _pickId == pickId && _banId == banId && _profilesJson == profilesJson)) return;
                _autoPick = autoPick;
                _autoBan = autoBan;
                _pickId = pickId;
                _banId = banId;
                _profilesJson = profilesJson;
                _profiles = parsedProfiles;
                previous = _episode;
                _episode = null;
                _episodeOwner = null;
            }
            Cancel(previous);
            if (startCurrent) StartIfEligible();
        }

        public void Observe(LeagueDashboardPhaseState state)
        {
            var active = state != null && state.Connected &&
                string.Equals(state.Phase, "ChampSelect", StringComparison.OrdinalIgnoreCase);
            CancellationTokenSource previous = null;
            lock (_sync)
            {
                if (_disposed) return;
                var owner = _session == null ? null : _session();
                var ownerChanged = _session != null &&
                    !LeagueMatchmakingAutomationController.SameOwner(_episodeOwner, owner);
                var catalogChanged = _episode != null &&
                    (_episodeGroupRevision != LeagueAutoSelectGroupCatalog.Revision ||
                     _episodeProviderRevision != LeagueSgpServerCatalog.Revision);
                _inChampSelect = active;
                if (!active || ownerChanged || catalogChanged)
                {
                    previous = _episode;
                    _episode = null;
                    _episodeOwner = null;
                }
            }
            Cancel(previous);
            if (active) StartIfEligible();
        }

        public void SetTemporarilyDisabled(bool disabled)
        {
            CancellationTokenSource previous = null;
            lock (_sync)
            {
                if (_disposed || _temporarilyDisabled == disabled) return;
                _temporarilyDisabled = disabled;
                if (disabled)
                {
                    previous = _episode;
                    _episode = null;
                    _episodeOwner = null;
                }
            }
            Cancel(previous);
            if (!disabled) StartIfEligible();
        }

        private void StartIfEligible()
        {
            CancellationTokenSource episode;
            lock (_sync)
            {
                if (_disposed || _temporarilyDisabled || !_inChampSelect || _episode != null ||
                    (!_autoPick || _pickId <= 0 && !_profiles.Any(p => p.Picks.Count > 0 || p.BenchHandleTradeEnabled || p.PickEnabled && p.BenchAutoSwapEnabled && p.BenchUseMastery)) &&
                    (!_autoBan || _banId <= 0 && !_profiles.Any(p => p.Bans.Count > 0))) return;
                var owner = _session == null ? null : _session();
                if (_session != null && owner == null) return;
                episode = new CancellationTokenSource();
                _episode = episode;
                _episodeOwner = owner;
                _episodeGroupRevision = LeagueAutoSelectGroupCatalog.Revision;
                _episodeProviderRevision = LeagueSgpServerCatalog.Revision;
            }
            var running = RunEpisodeAsync(episode);
            lock (_sync) if (ReferenceEquals(_episode, episode)) _running = running;
        }

        private async Task RunEpisodeAsync(CancellationTokenSource episode)
        {
            var trace = CompactTraceLog.NewId();
            var attempted = new HashSet<string>(StringComparer.Ordinal);
            var reported = new HashSet<string>(StringComparer.Ordinal);
            var benchGuard = new LeagueAutoBenchEpisodeGuard();
            CompactTraceLog.Record(trace, "autoselect", "phase", "armed", 0);
            try
            {
                while (IsCurrent(episode))
                {
                    try { await TryStepAsync(episode, attempted, reported, trace, benchGuard).ConfigureAwait(false); }
                    catch (OperationCanceledException) when (episode.IsCancellationRequested) { break; }
                    catch (Exception exception)
                    {
                        var reason = "failed_" + exception.GetType().Name;
                        if (reported.Add(reason))
                        {
                            CompactTraceLog.Record(trace, "autoselect", "step", reason, 0);
                            AppLog.Info("Auto-select step skipped: " + exception.GetType().Name);
                        }
                    }
                    if (!IsCurrent(episode)) break;
                    await _clock.Delay(PollInterval, episode.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (episode.IsCancellationRequested) { }
            catch (Exception exception)
            {
                CompactTraceLog.Record(trace, "autoselect", "loop", "failed_" + exception.GetType().Name, 0);
            }
            finally
            {
                lock (_sync)
                    if (ReferenceEquals(_episode, episode))
                    {
                        _episode = null;
                        _episodeOwner = null;
                    }
                CompactTraceLog.Record(trace, "autoselect", "phase", "stopped", 0);
                episode.Dispose();
            }
        }

        private bool IsCurrent(CancellationTokenSource episode)
        {
            lock (_sync)
                return !_disposed && _inChampSelect && ReferenceEquals(_episode, episode) &&
                    !episode.IsCancellationRequested &&
                    _episodeGroupRevision == LeagueAutoSelectGroupCatalog.Revision &&
                    _episodeProviderRevision == LeagueSgpServerCatalog.Revision &&
                    (_session == null || LeagueMatchmakingAutomationController.SameOwner(
                        _episodeOwner, _session()));
        }

        private async Task TryStepAsync(CancellationTokenSource episode, HashSet<string> attempted,
            HashSet<string> reported, string trace, LeagueAutoBenchEpisodeGuard benchGuard)
        {
            bool pick;
            bool ban;
            int pickId;
            int banId;
            IReadOnlyList<LeagueAutoSelectProfile> profiles;
            lock (_sync)
            {
                pick = _autoPick;
                ban = _autoBan;
                pickId = _pickId;
                banId = _banId;
                profiles = _profiles;
            }
            var session = await ReadSelectionSessionAsync(episode.Token).ConfigureAwait(false);
            if (!IsCurrent(episode)) return;
            if (session == null)
            {
                RecordOnce(reported, trace, "session", "unavailable");
                return;
            }
            if (pick && _benchWrite != null && profiles.Any(p => p.BenchAutoSwapEnabled))
            {
                // Observe bench arrivals even while the local pick action is still active.
                var visibleBench = LeagueLiveDataService.ParseBenchPayload(session);
                if (visibleBench.SessionAvailable && visibleBench.BenchEnabled)
                    benchGuard.ObserveBench(visibleBench.ChampionIds, Stopwatch.GetTimestamp());
            }
            var action = ParseCurrentAction(session);
            if (action == null)
            {
                if (pick && profiles.Any(p => p.ShowPickIntent) &&
                    await TryPickIntentAsync(episode, session, profiles, pickId,
                        attempted, reported, trace).ConfigureAwait(false)) return;
                if (pick && _tradeWrite != null && profiles.Any(p => p.BenchHandleTradeEnabled) &&
                    await TryTradeAsync(episode, session, profiles, pickId,
                        attempted, reported, trace, benchGuard).ConfigureAwait(false)) return;
                // Bench swaps happen after the draft's pick action is over. Reuse this same
                // already-read ChampSelect response and phase-scoped task, never another poller.
                if (pick && _benchWrite != null && profiles.Any(p => p.BenchAutoSwapEnabled))
                    await TryBenchSwapAsync(episode, session, profiles, pickId,
                        attempted, reported, trace, benchGuard).ConfigureAwait(false);
                else RecordOnce(reported, trace, "turn", "not_local");
                return;
            }
            var isPick = string.Equals(action.Type, "pick", StringComparison.Ordinal);
            if (action.Completed || isPick && !pick || !isPick && !ban ||
                !LeagueAutoSelectContext.HasActionTime(action.Timer, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())) return;
            var mode = action.Group ?? LeagueAutoSelectProfiles.ModeFor(action.QueueId, action.GameMode);
            var profile = LeagueAutoSelectProfiles.ResolveStrategy(profiles, mode, action.Role);
            var candidates = LeagueAutoSelectGroupCatalog.FilterSpecials(
                LeagueAutoSelectProfiles.Candidates(profiles, mode, action.Role, isPick,
                    isPick ? pickId : banId), mode,
                _session == null ? null : LeagueSgpMatchHistoryApiClient.CurrentServerId(_session()), isPick);
            if (candidates.Count == 0 || isPick && !profile.PickEnabled || !isPick && !profile.BanEnabled) return;
            if (action.ChampionId > 0 && !candidates.Contains(action.ChampionId))
            {
                RecordOnce(reported, trace, "turn", "manual_choice");
                return;
            }
            // Akari's just-show strategy never rewrites an action already showing a champion.
            // The sentinel values for empty ban and Arena bravery are also deliberate choices.
            var strategy = isPick ? profile.PickStrategy : profile.BanStrategy;
            if (strategy == "just-show" && action.ChampionId != 0) return;

            var key = action.Type + ":" + action.Id.ToString(CultureInfo.InvariantCulture);
            var staged = (isPick ? profile.PickStrategy : profile.BanStrategy) == "show-and-lock-in" &&
                !(isPick && action.AllowSubsetPicks);
            var shownKey = key + ":shown";
            var lockedKey = key + ":locked";
            if (attempted.Contains(key) || staged && attempted.Contains(lockedKey)) return;
            var shownChampionId = 0;
            if (staged && attempted.Contains(shownKey))
            {
                shownChampionId = candidates.FirstOrDefault(id =>
                    attempted.Contains(shownKey + ":" + id.ToString(CultureInfo.InvariantCulture)));
                if (shownChampionId == 0 ||
                    action.ChampionId > 0 && action.ChampionId != shownChampionId)
                {
                    // A manual choice or changed profile cannot be locked as our old intent.
                    attempted.Add(lockedKey);
                    RecordOnce(reported, trace, "turn", "manual_choice_after_show");
                    return;
                }
            }

            var watch = Stopwatch.StartNew();
            var availabilityPath = isPick ? PickablePath : BannablePath;
            var available = await _read.TryGetBytesAsync(availabilityPath, episode.Token).ConfigureAwait(false);
            if (!IsCurrent(episode)) return;
            var availableIds = ParseAvailableIds(available);
            if (isPick && action.AllowSubsetPicks)
            {
                var subset = await _read.TryGetBytesAsync(SubsetPath, episode.Token).ConfigureAwait(false);
                if (!IsCurrent(episode)) return;
                availableIds.IntersectWith(ParseAvailableIds(subset));
            }
            var desired = shownChampionId != 0
                ? (CandidateAvailable(availableIds, shownChampionId, action.Type, mode)
                    ? shownChampionId : 0)
                : action.ChampionId != 0 && CandidateAvailable(availableIds, action.ChampionId, action.Type, mode)
                    ? action.ChampionId : candidates.FirstOrDefault(id =>
                        CandidateAvailable(availableIds, id, action.Type, mode) &&
                        (profile.IgnoreTeammateIntent || !action.TeammateIntentIds.Contains(id)));
            if (desired == 0)
            {
                CompactTraceLog.Record(trace, "autoselect", "eligibility", "unavailable", watch.ElapsedMilliseconds);
                return;
            }

            // The source's subset-pick move always completes immediately; showing alone cannot finalize a draw.
            if (isPick && action.AllowSubsetPicks) strategy = "lock-in-immediately";
            var delayMs = isPick ? profile.PickDelayMs : profile.BanDelayMs;
            delayMs = LeagueAutoSelectContext.PhaseDelay(delayMs, false, action.Timer, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (delayMs > 0)
            {
                CompactTraceLog.Record(trace, "autoselect", "delay", "scheduled", 0);
                await _clock.Delay(TimeSpan.FromMilliseconds(delayMs), episode.Token).ConfigureAwait(false);
                if (!IsCurrent(episode)) return;
                var recheckedAvailable = await _read.TryGetBytesAsync(availabilityPath, episode.Token).ConfigureAwait(false);
                if (!IsCurrent(episode) || !IsAvailable(recheckedAvailable, desired, action.Type, mode)) return;
            }

            // Recheck the active local action: a manual user choice or turn transition wins.
            if (!await CheckPreflightAsync(episode, action, desired,
                    profile.IgnoreTeammateIntent).ConfigureAwait(false))
            {
                CompactTraceLog.Record(trace, "autoselect", "preflight", "phase_mismatch", watch.ElapsedMilliseconds);
                return;
            }

            // A temporarily empty pickable/subset list or a stale preflight must not consume
            // this action for the whole draft. Only a verified write gets the one-shot fence.
            CompactTraceLog.Record(trace, "autoselect", "preflight", "ok", watch.ElapsedMilliseconds);
            var lockImmediately = strategy == "lock-in-immediately" ||
                staged && attempted.Contains(shownKey);
            var stageKey = staged ? (lockImmediately ? lockedKey : shownKey) : key;
            var result = await SendActionAsync(episode, action, desired, lockImmediately, false).ConfigureAwait(false);
            RecordAttempt(attempted, stageKey, result);
            var submitted = result != null && result.IsSuccessStatusCode;
            if (submitted && staged && !lockImmediately)
                attempted.Add(shownKey + ":" + desired.ToString(CultureInfo.InvariantCulture));
            byte[] shownBytes = null;
            if ((submitted || result == null) && IsCurrent(episode))
                shownBytes = await ReadSelectionSessionAsync(episode.Token).ConfigureAwait(false);
            CompactTraceLog.Record(trace, "autoselect", "write",
                DescribeActionOutcome(result, shownBytes, action, desired, lockImmediately),
                watch.ElapsedMilliseconds);
            if (!staged || lockImmediately || !submitted || !IsCurrent(episode)) return;

            var shown = ParseCurrentAction(shownBytes);
            if (shown == null || shown.Id != action.Id || shown.ContextKey != action.ContextKey) return;
            var lockDelay = LeagueAutoSelectContext.PhaseDelay(isPick ? profile.PickDelayMs : profile.BanDelayMs,
                true, shown.Timer, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (lockDelay > 0) await _clock.Delay(TimeSpan.FromMilliseconds(lockDelay), episode.Token).ConfigureAwait(false);
            if (!await CheckPreflightAsync(episode, action, desired,
                    profile.IgnoreTeammateIntent).ConfigureAwait(false))
            {
                CompactTraceLog.Record(trace, "autoselect", "lock_preflight", "stale", watch.ElapsedMilliseconds);
                return;
            }
            var locked = await SendActionAsync(episode, action, desired, true, false).ConfigureAwait(false);
            RecordAttempt(attempted, lockedKey, locked);
            var settled = IsCurrent(episode) && (locked == null || locked.IsSuccessStatusCode)
                ? await ReadSelectionSessionAsync(episode.Token).ConfigureAwait(false) : null;
            CompactTraceLog.Record(trace, "autoselect", "lock",
                DescribeActionOutcome(locked, settled, action, desired, true), watch.ElapsedMilliseconds);
        }

        private async Task<bool> TryPickIntentAsync(CancellationTokenSource episode, byte[] session,
            IReadOnlyList<LeagueAutoSelectProfile> profiles, int pickId,
            HashSet<string> attempted, HashSet<string> reported, string trace)
        {
            var intent = ParsePickIntentAction(session);
            if (intent == null || intent.ChampionId != 0) return false;
            if (!LeagueAutoSelectContext.HasActionTime(intent.Timer, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()))
                return true;
            var mode = intent.Group ?? LeagueAutoSelectProfiles.ModeFor(intent.QueueId, intent.GameMode);
            var profile = LeagueAutoSelectProfiles.ResolveStrategy(profiles, mode, intent.Role);
            if (!profile.PickEnabled || !profile.ShowPickIntent) return false;
            var candidates = LeagueAutoSelectGroupCatalog.FilterSpecials(
                LeagueAutoSelectProfiles.Candidates(profiles, mode, intent.Role, true, pickId), mode,
                _session == null ? null : LeagueSgpMatchHistoryApiClient.CurrentServerId(_session()), true);
            if (candidates.Count == 0) return true;

            var available = await _read.TryGetBytesAsync(PickablePath, episode.Token).ConfigureAwait(false);
            if (!IsCurrent(episode)) return true;
            var availableIds = ParseAvailableIds(available);
            if (intent.AllowSubsetPicks)
            {
                var subset = await _read.TryGetBytesAsync(SubsetPath, episode.Token).ConfigureAwait(false);
                if (!IsCurrent(episode)) return true;
                availableIds.IntersectWith(ParseAvailableIds(subset));
            }
            var desired = candidates.FirstOrDefault(id => CandidateAvailable(availableIds, id, "pick", mode) &&
                (profile.IgnoreTeammateIntent || !intent.TeammateIntentIds.Contains(id)));
            if (desired == 0)
            {
                RecordOnce(reported, trace, "intent_eligibility", "no_available_candidate");
                return true;
            }
            if (attempted.Contains("intent:" + intent.Id)) return true;
            var watch = Stopwatch.StartNew();
            var delay = LeagueAutoSelectContext.PhaseDelay(profile.PickDelayMs, false, intent.Timer, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (delay > 0)
            {
                await _clock.Delay(TimeSpan.FromMilliseconds(delay), episode.Token).ConfigureAwait(false);
                if (!IsCurrent(episode)) return true;
            }
            var freshBytes = await ReadSelectionSessionAsync(episode.Token).ConfigureAwait(false);
            if (!IsCurrent(episode)) return true;
            var fresh = ParsePickIntentAction(freshBytes);
            if (fresh == null || fresh.Id != intent.Id || fresh.LocalCellId != intent.LocalCellId ||
                fresh.QueueId != intent.QueueId || fresh.GameMode != intent.GameMode || fresh.ContextKey != intent.ContextKey ||
                fresh.AllowSubsetPicks != intent.AllowSubsetPicks ||
                fresh.Role != intent.Role || fresh.ChampionId != 0 ||
                !LeagueAutoSelectContext.HasActionTime(fresh.Timer, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) ||
                ParseCurrentAction(freshBytes) != null ||
                !profile.IgnoreTeammateIntent && fresh.TeammateIntentIds.Contains(desired))
            {
                CompactTraceLog.Record(trace, "autoselect-intent", "preflight", "stale_or_reserved",
                    watch.ElapsedMilliseconds);
                return true;
            }
            var ready = await _read.TryGetBytesAsync(PickablePath, episode.Token).ConfigureAwait(false);
            if (!IsCurrent(episode) || !IsAvailable(ready, desired, "pick", mode)) return true;
            if (intent.AllowSubsetPicks && desired > 0)
            {
                var subset = await _read.TryGetBytesAsync(SubsetPath, episode.Token).ConfigureAwait(false);
                if (!IsCurrent(episode) || !ParseAvailableIds(subset).Contains(desired)) return true;
            }
            if (!LeagueAutoSelectContext.HasActionTime(fresh.Timer, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())) return true;
            var result = await SendActionAsync(episode, intent, desired, false, true).ConfigureAwait(false);
            RecordAttempt(attempted, "intent:" + intent.Id, result);
            var settled = IsCurrent(episode) && (result == null || result.IsSuccessStatusCode)
                ? await ReadSelectionSessionAsync(episode.Token).ConfigureAwait(false) : null;
            CompactTraceLog.Record(trace, "autoselect-intent", "write",
                DescribeActionOutcome(result, settled, intent, desired, false), watch.ElapsedMilliseconds);
            return true;
        }

        private Task<LeagueClientWriteResponse> SendActionAsync(CancellationTokenSource episode,
            LeagueAutoSelectAction action, int championId, bool completed, bool intent)
        {
            LeagueClientSession owner;
            lock (_sync)
            {
                if (!IsCurrent(episode)) return Task.FromResult<LeagueClientWriteResponse>(null);
                owner = _episodeOwner;
            }
            if (_session == null)
                return intent ? _write.TryIntentAsync(action.Id, championId, episode.Token) :
                    _write.TryApplyAsync(action.Type, action.Id, championId, completed, episode.Token);
            var scoped = _write as ILeagueScopedChampSelectActionWriteApi;
            if (scoped == null || owner == null) return Task.FromResult<LeagueClientWriteResponse>(null);
            return intent ? scoped.TryIntentAsync(action.Id, championId, owner, episode.Token) :
                scoped.TryApplyAsync(action.Type, action.Id, championId, completed, owner, episode.Token);
        }

        private static void RecordAttempt(HashSet<string> attempted, string key, LeagueClientWriteResponse response)
        {
            // One retry for an explicit server failure, after normal fresh preflight.
            // Lost responses, rejections and accepted writes must not be blindly replayed.
            if (response == null || response.IsSuccessStatusCode || response.StatusCode < 500 ||
                !attempted.Add(key + ":retry"))
                attempted.Add(key);
        }

        private static string DescribeActionOutcome(LeagueClientWriteResponse response, byte[] session,
            LeagueAutoSelectAction expected, int desired, bool completed)
        {
            if (ActionMatchesReadback(session, expected, desired, completed)) return "confirmed";
            return response == null ? "unverified_transport" :
                response.IsSuccessStatusCode ? "submitted_unverified" : "failed_http_" + response.StatusCode;
        }

        internal static bool ActionMatchesReadback(byte[] session, LeagueAutoSelectAction expected,
            int desired, bool completed)
        {
            if (expected == null || session == null || session.Length == 0 || session.Length > 2 * 1024 * 1024)
                return false;
            try
            {
                var root = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }
                    .DeserializeObject(new UTF8Encoding(false, true).GetString(session)) as Dictionary<string, object>;
                object groups, cell;
                if (root == null || !root.TryGetValue("localPlayerCellId", out cell) || !(cell is int) ||
                    (int)cell != expected.LocalCellId ||
                    ReadString(root, "autoSelectContext") != (expected.ContextKey ?? string.Empty) ||
                    !root.TryGetValue("actions", out groups)) return false;
                foreach (var group in groups as IEnumerable ?? Array.Empty<object>())
                foreach (var value in group as IEnumerable ?? Array.Empty<object>())
                {
                    var action = value as Dictionary<string, object>;
                    object id, actor, champion, done;
                    if (action != null && action.TryGetValue("id", out id) && id is int &&
                        (int)id == expected.Id && action.TryGetValue("actorCellId", out actor) && actor is int &&
                        (int)actor == expected.LocalCellId && ReadString(action, "type") == expected.Type &&
                        action.TryGetValue("championId", out champion) && champion is int && (int)champion == desired &&
                        action.TryGetValue("completed", out done) && done is bool && (bool)done == completed)
                        return true;
                }
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            return false;
        }

        internal static LeagueAutoSelectAction ParsePickIntentAction(byte[] session)
        {
            if (session == null || session.Length == 0 || session.Length > 2 * 1024 * 1024) return null;
            try
            {
                var root = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }
                    .DeserializeObject(new UTF8Encoding(false, true).GetString(session)) as Dictionary<string, object>;
                int cell;
                if (root == null || !TryReadTypedInt(root, "localPlayerCellId", out cell)) return null;
                var timerPhase = ReadString(root, "timer.phase");
                if (timerPhase != "PLANNING" && timerPhase != "BAN_PICK") return null;
                object groups;
                if (cell < 0 || !root.TryGetValue("actions", out groups)) return null;
                foreach (var group in groups as IEnumerable ?? Array.Empty<object>())
                    foreach (var value in group as IEnumerable ?? Array.Empty<object>())
                    {
                        var action = value as Dictionary<string, object>;
                        int id, actor, champion;
                        object completed;
                        if (action == null || !action.TryGetValue("completed", out completed) || !(completed is bool) ||
                            !TryReadTypedInt(action, "actorCellId", out actor) || actor < 0 ||
                            !TryReadTypedInt(action, "id", out id) || id < 0 ||
                            !TryReadTypedInt(action, "championId", out champion)) return null;
                        if ((bool)completed || actor != cell || ReadString(action, "type") != "pick") continue;
                        var next = new LeagueAutoSelectAction
                        {
                            Id = id,
                            Type = "pick",
                            ChampionId = champion,
                            LocalCellId = cell,
                            AllowSubsetPicks = ReadBool(root, "allowSubsetChampionPicks"),
                            QueueId = ReadInt(root, "queueId"),
                            GameMode = ReadString(root, "gameMode"),
                            Group = ReadString(root, "autoSelectGroup"),
                            ContextKey = ReadString(root, "autoSelectContext"),
                            Timer = LeagueAutoSelectContext.Dictionary(root, "timer"),
                            Role = root.ContainsKey("autoSelectRole") ? ReadString(root, "autoSelectRole") :
                                 LeagueAutoSelectProfiles.LocalAssignedRole(root),
                            TimeLeftMs = ReadTimerRemaining(root)
                        };
                        AppendTeammateIntents(root, cell, next.TeammateIntentIds);
                        return next;
                    }
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (InvalidCastException) { }
            return null;
        }

        private static int ReadTimerRemaining(Dictionary<string, object> root)
        {
            object value;
            return root.TryGetValue("timer", out value) && value is Dictionary<string, object>
                ? ReadInt((Dictionary<string, object>)value, "adjustedTimeLeftInPhase") : 0;
        }

        private static void AppendTeammateIntents(Dictionary<string, object> root,
            int localCellId, HashSet<int> destination)
        {
            object team;
            if (root == null || destination == null || !root.TryGetValue("myTeam", out team)) return;
            foreach (var memberValue in team as IEnumerable ?? Array.Empty<object>())
            {
                var member = memberValue as Dictionary<string, object>;
                if (member == null || !member.ContainsKey("cellId") ||
                    ReadInt(member, "cellId") == localCellId) continue;
                var reservation = ReadInt(member, "championPickIntent");
                if (reservation > 0) destination.Add(reservation);
            }
        }

        private async Task<bool> TryTradeAsync(CancellationTokenSource episode, byte[] session,
            IReadOnlyList<LeagueAutoSelectProfile> profiles, int pickId,
            HashSet<string> attempted, HashSet<string> reported, string trace,
            LeagueAutoBenchEpisodeGuard guard)
        {
            var manualRevision = _swapArbiter.ManualRevision;
            var state = LeagueLiveDataService.ParseBenchPayload(session);
            if (!state.SessionAvailable || !state.BenchEnabled || state.LocalChampionId <= 0 ||
                !LeagueQueueModePolicy.IsBaseAram(state.QueueId, state.GameMode) &&
                !LeagueQueueModePolicy.IsAramMayhem(state.QueueId, state.GameMode) ||
                !string.Equals(state.TimerPhase, "FINALIZATION", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(state.TimerPhase, "BAN_PICK", StringComparison.OrdinalIgnoreCase)) return false;

            var mode = state.AutoSelectGroup ?? LeagueAutoSelectProfiles.ModeFor(state.QueueId, state.GameMode);
            var role = BenchAssignedRole(state);
            var profile = LeagueAutoSelectProfiles.ResolveStrategy(profiles, mode, role);
            if (!profile.BenchHandleTradeEnabled) return false;

            // Only profiles with explicitly enabled trade handling generate this extra read;
            // all observation still happens in the same phase-scoped selection task.
            var response = await _read.TryGetBytesAsync(OngoingChampionTradePath, episode.Token).ConfigureAwait(false);
            if (!IsCurrent(episode)) return true;
            if (response == null)
            {
                RecordOnce(reported, trace, "trade", "unavailable");
                return true; // Do not auto-swap the bench while trade status is unknown.
            }
            var incoming = ParseIncomingChampionTrade(response);
            if (incoming == null)
            {
                // An unreadable or still-received trade must not be mistaken for an empty
                // trade and allow an automatic bench swap over a pending manual decision.
                if (!IsKnownInactiveTrade(response))
                {
                    RecordOnce(reported, trace, "trade", "unknown_state");
                    return true;
                }
                if (_session != null)
                {
                    if (!await _swapArbiter.Gate.WaitAsync(0, episode.Token).ConfigureAwait(false)) return true;
                    try
                    {
                        if (!_swapArbiter.HasTrackedAnswers)
                        {
                            guard.ClearTradeTiming();
                            return false;
                        }
                        var bytes = await _read.TryGetBytesAsync(OngoingChampionTradePath, episode.Token).ConfigureAwait(false);
                        var observed = LeagueLiveDataService.ParseBenchPayload(
                            await ReadSelectionSessionAsync(episode.Token).ConfigureAwait(false));
                        if (!IsCurrent(episode) || !SameBenchIdentity(state, observed) ||
                            !IsKnownInactiveTrade(bytes)) return true;
                        lock (_sync) observed.ClientSession = _episodeOwner;
                        if (!IsCurrent(episode)) return true;
                        if (LeagueDraftSwapObservation.IsExplicitlyEmpty(bytes))
                            _swapArbiter.ObserveEmpty(observed);
                        else
                        {
                            var terminal = LeagueDraftSwapObservation.Parse(bytes, LeagueDraftSwapKind.Champion);
                            if (terminal != null && terminal.CanClear) _swapArbiter.ObserveResolved(observed, terminal.Id);
                        }
                    }
                    finally { _swapArbiter.Gate.Release(); }
                }
                guard.ClearTradeTiming();
                return false;
            }
            var key = "trade:" + incoming.Id + ":" + incoming.RequestedChampionId;
            if (_session == null && attempted.Contains(key)) return true;
            var priorities = LeagueAutoSelectGroupCatalog.FilterSpecials(
                LeagueAutoSelectProfiles.Candidates(profiles, mode, role, true, pickId), mode,
                _session == null ? null : LeagueSgpMatchHistoryApiClient.CurrentServerId(_session()), true);
            var accept = SelectBenchTarget(priorities, state.LocalChampionId,
                new[] { incoming.RequestedChampionId }, profile.BenchPreferHigherPriority) == incoming.RequestedChampionId;
            var watch = Stopwatch.StartNew();
            // The source counts from the first observed trade, not from each retry.
            // A transient 5xx must not restart the full delay on every phase tick.
            var delay = guard.RemainingTradeDelayMs(key, profile.PickDelayMs,
                state.TimerMillisecondsLeft, Stopwatch.GetTimestamp());
            if (delay > 0)
            {
                CompactTraceLog.Record(trace, "autoselect-trade", "delay", "scheduled", 0);
                await _clock.Delay(TimeSpan.FromMilliseconds(delay), episode.Token).ConfigureAwait(false);
                if (!IsCurrent(episode)) return true;
            }

            if (!await _swapArbiter.Gate.WaitAsync(0, episode.Token).ConfigureAwait(false)) return true;
            try
            {
                var confirmedSession = await ReadSelectionSessionAsync(episode.Token).ConfigureAwait(false);
                if (!IsCurrent(episode)) return true;
                var current = LeagueLiveDataService.ParseBenchPayload(confirmedSession);
                if (!SameBenchIdentity(state, current) || current.LocalChampionId != state.LocalChampionId)
                {
                    CompactTraceLog.Record(trace, "autoselect-trade", "preflight", "phase_or_hero_changed",
                        watch.ElapsedMilliseconds);
                    return true;
                }
                var freshTrade = await _read.TryGetBytesAsync(OngoingChampionTradePath, episode.Token).ConfigureAwait(false);
                if (!IsCurrent(episode)) return true;
                var incomingNow = ParseIncomingChampionTrade(freshTrade);
                if (incomingNow == null || incomingNow.Id != incoming.Id ||
                    incomingNow.RequestedChampionId != incoming.RequestedChampionId)
                {
                    CompactTraceLog.Record(trace, "autoselect-trade", "preflight", "trade_changed",
                        watch.ElapsedMilliseconds);
                    return true;
                }
                // The incoming-trade GET is a separate asynchronous observation. Recheck the
                // enclosing draft afterwards so a reused trade id cannot authorize a stale answer.
                var last = LeagueLiveDataService.ParseBenchPayload(
                    await ReadSelectionSessionAsync(episode.Token).ConfigureAwait(false));
                if (!IsCurrent(episode) || !last.HasDraftMutationTime || manualRevision != _swapArbiter.ManualRevision ||
                    !SameBenchIdentity(current, last) ||
                    current.LocalChampionId != last.LocalChampionId ||
                    !string.Equals(current.TimerPhase, last.TimerPhase, StringComparison.OrdinalIgnoreCase))
                {
                    CompactTraceLog.Record(trace, "autoselect-trade", "preflight", "draft_changed_after_trade_read",
                        watch.ElapsedMilliseconds);
                    return true;
                }
                CompactTraceLog.Record(trace, "autoselect-trade", "preflight", "ok", watch.ElapsedMilliseconds);
                LeagueClientSession owner;
                lock (_sync) owner = _episodeOwner;
                if (!IsCurrent(episode)) return true;
                var scoped = _tradeWrite as ILeagueDraftSwapWriteApi;
                last.ClientSession = owner;
                if (_session != null && (scoped == null || owner == null ||
                    !_swapArbiter.TryClaimAnswer(last, incoming.Id, this, true, incoming.RequestedChampionId, accept))) return true;
                var written = _session == null
                    ? await _tradeWrite.TryAnswerAsync(incoming.Id, accept, episode.Token).ConfigureAwait(false)
                    : scoped == null || owner == null ? null
                        : await scoped.TryHandleSwapAsync(LeagueDraftSwapKind.Champion, incoming.Id,
                            accept ? LeagueDraftSwapAction.Accept : LeagueDraftSwapAction.Decline, owner, episode.Token).ConfigureAwait(false);
                RecordAttempt(attempted, key, written);
                if (_session != null)
                    _swapArbiter.AllowServerRetry(last, incoming.Id, this, written);
                var outcome = written == null ? "unverified_transport" :
                    written.IsSuccessStatusCode ? "submitted_unverified" : "failed_http_" + written.StatusCode;
                if ((written == null || written.IsSuccessStatusCode) && IsCurrent(episode))
                {
                    var after = LeagueLiveDataService.ParseBenchPayload(
                        await ReadSelectionSessionAsync(episode.Token).ConfigureAwait(false));
                    if (IsCurrent(episode) && SameBenchIdentity(state, after))
                    {
                        var status = await _read.TryGetBytesAsync(OngoingChampionTradePath, episode.Token).ConfigureAwait(false);
                        if (IsCurrent(episode) &&
                            LeagueDraftSwapObservation.Confirms(status, LeagueDraftSwapKind.Champion, incoming.Id,
                                accept ? LeagueDraftSwapAction.Accept : LeagueDraftSwapAction.Decline))
                        {
                            var verified = LeagueLiveDataService.ParseBenchPayload(
                                await ReadSelectionSessionAsync(episode.Token).ConfigureAwait(false));
                            if (IsCurrent(episode) && SameBenchIdentity(after, verified) &&
                                (!accept || verified.LocalChampionId == incoming.RequestedChampionId))
                            {
                                outcome = "confirmed";
                                verified.ClientSession = owner;
                                if (_session != null) _swapArbiter.ObserveResolved(verified, incoming.Id);
                            }
                        }
                    }
                    if (outcome != "confirmed") guard.BlockUncertainWrite();
                }
                CompactTraceLog.Record(trace, "autoselect-trade", "write", outcome, watch.ElapsedMilliseconds);
                return true;
            }
            finally { _swapArbiter.Gate.Release(); }
        }

        internal static bool IsKnownInactiveTrade(byte[] response)
        {
            if (LeagueDraftSwapObservation.IsExplicitlyEmpty(response)) return true;
            if (response == null || response.Length == 0 || response.Length > 32768) return false;
            try
            {
                var data = new JavaScriptSerializer().DeserializeObject(
                    new UTF8Encoding(false, true).GetString(response)) as Dictionary<string, object>;
                if (data == null) return false;
                var state = ReadString(data, "state");
                return state == "ACCEPTED" || state == "DECLINED" ||
                    state == "CANCELLED" || state == "CANCELED" || state == "EXPIRED";
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        internal static LeagueChampionTradeRequest ParseIncomingChampionTrade(byte[] response)
        {
            if (response == null || response.Length == 0 || response.Length > 32768) return null;
            try
            {
                var data = new JavaScriptSerializer().DeserializeObject(
                    new UTF8Encoding(false, true).GetString(response)) as Dictionary<string, object>;
                object initiatedByLocal;
                if (data == null || ReadString(data, "state") != "RECEIVED" ||
                    ReadString(data, "type") != "CHAMPION" ||
                    !data.TryGetValue("initiatedByLocalPlayer", out initiatedByLocal) ||
                    !(initiatedByLocal is bool) || (bool)initiatedByLocal) return null;
                int id, champion;
                if (!TryReadTypedInt(data, "id", out id) ||
                    !TryReadTypedInt(data, "requesterChampionId", out champion)) return null;
                return id > 0 && champion > 0 && champion <= 10000
                    ? new LeagueChampionTradeRequest { Id = id, RequestedChampionId = champion }
                    : null;
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (FormatException) { }
            catch (InvalidCastException) { }
            return null;
        }

        private async Task TryBenchSwapAsync(CancellationTokenSource episode, byte[] session,
            IReadOnlyList<LeagueAutoSelectProfile> profiles, int pickId,
            HashSet<string> attempted, HashSet<string> reported, string trace,
            LeagueAutoBenchEpisodeGuard guard)
        {
            var manualRevision = _swapArbiter.ManualRevision;
            var state = await ReadBenchAsync(session, episode.Token).ConfigureAwait(false);
            if (!IsCurrent(episode)) return;
            if (!state.SessionAvailable || !state.BenchEnabled || state.LocalChampionId <= 0 ||
                !LeagueQueueModePolicy.IsBaseAram(state.QueueId, state.GameMode) &&
                !LeagueQueueModePolicy.IsAramMayhem(state.QueueId, state.GameMode) ||
                !string.Equals(state.TimerPhase, "BAN_PICK", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(state.TimerPhase, "FINALIZATION", StringComparison.OrdinalIgnoreCase)) return;

            var mode = state.AutoSelectGroup ?? LeagueAutoSelectProfiles.ModeFor(state.QueueId, state.GameMode);
            var role = BenchAssignedRole(state);
            var profile = LeagueAutoSelectProfiles.ResolveStrategy(profiles, mode, role);
            if (!profile.PickEnabled || !profile.BenchAutoSwapEnabled) return;
            guard.ObserveBench(state.ChampionIds, Stopwatch.GetTimestamp());
            if (!guard.AcceptObservedChampion(state.LocalChampionId))
            {
                RecordOnce(reported, trace, "bench", "manual_choice_guard");
                return;
            }
            if (profile.BenchUseMastery)
            {
                if (guard.MasterySwapAttempted || state.IsSubsetPhase ||
                    !string.Equals(state.TimerPhase, "FINALIZATION", StringComparison.Ordinal) ||
                    state.ChampionIds.Count == 0) return;
                if (!guard.MasteryReadAttempted)
                {
                    guard.MasteryReadAttempted = true;
                    var mastery = await _read.TryGetBytesAsync(LeagueLiveDataService.LocalMasteryPath, episode.Token).ConfigureAwait(false);
                    if (!IsCurrent(episode)) return;
                    guard.MasteryScores = LeagueBenchQuickPickService.ParseMasteryScores(mastery);
                }
                if (guard.MasteryScores == null)
                {
                    RecordOnce(reported, trace, "bench_mastery", "unavailable");
                    return;
                }
            }
            var candidates = profile.BenchUseMastery ? null : LeagueAutoSelectGroupCatalog.FilterSpecials(
                LeagueAutoSelectProfiles.Candidates(profiles, mode, role, true, pickId), mode,
                _session == null ? null : LeagueSgpMatchHistoryApiClient.CurrentServerId(_session()), true);
            var desired = profile.BenchUseMastery
                ? SelectMasteryTarget(guard.MasteryScores, state, profile.BenchMinMasteryPoints, profile.BenchPreferHigherPriority)
                : SelectBenchTarget(candidates, state.LocalChampionId, state.ChampionIds, profile.BenchPreferHigherPriority);
            if (desired <= 0) return;

            var key = "bench:" + state.LocalChampionId + ":" + desired;
            if (attempted.Contains(key)) return;
            var watch = Stopwatch.StartNew();
            // The cooldown belongs to this bench appearance, not the current tick.
            // A returning champion begins a fresh cooldown; an existing one does not.
            var remainingCooldown = guard.RemainingCooldownMs(desired,
                profile.BenchSwapDelayMs, Stopwatch.GetTimestamp());
            var delay = LimitDelay(remainingCooldown, state.TimerMillisecondsLeft);
            if (delay > 0)
            {
                CompactTraceLog.Record(trace, "autoselect-bench", "delay", "scheduled", 0);
                await _clock.Delay(TimeSpan.FromMilliseconds(delay), episode.Token).ConfigureAwait(false);
                if (!IsCurrent(episode)) return;
            }

            // Never hold the shared mutation gate during the configured cooldown.
            if (!await _swapArbiter.Gate.WaitAsync(0, episode.Token).ConfigureAwait(false)) return;
            try
            {
                // A single bounded fresh read verifies both the user's held champion and the
                // bench listing. An intervening manual swap or phase change cancels this write.
                var confirmation = await ReadSelectionSessionAsync(episode.Token).ConfigureAwait(false);
                if (!IsCurrent(episode)) return;
                var fresh = await ReadBenchAsync(confirmation, episode.Token).ConfigureAwait(false);
                if (!IsCurrent(episode)) return;
                var freshTarget = profile.BenchUseMastery
                    ? SelectMasteryTarget(guard.MasteryScores, fresh, profile.BenchMinMasteryPoints, profile.BenchPreferHigherPriority)
                    : SelectBenchTarget(candidates, fresh.LocalChampionId, fresh.ChampionIds, profile.BenchPreferHigherPriority);
                if (!SameBenchContext(state, fresh, desired) || freshTarget != desired || !fresh.HasDraftMutationTime ||
                    manualRevision != _swapArbiter.ManualRevision)
                {
                    CompactTraceLog.Record(trace, "autoselect-bench", "preflight", "stale", watch.ElapsedMilliseconds);
                    return;
                }
                if (_session != null && profile.BenchHandleTradeEnabled)
                {
                    var activeTrade = await _read.TryGetBytesAsync(OngoingChampionTradePath, episode.Token).ConfigureAwait(false);
                    var last = LeagueLiveDataService.ParseBenchPayload(await ReadSelectionSessionAsync(episode.Token).ConfigureAwait(false));
                    if (!IsCurrent(episode) || !IsKnownInactiveTrade(activeTrade) || !SameBenchIdentity(fresh, last) ||
                        fresh.LocalChampionId != last.LocalChampionId || !last.HasDraftMutationTime) return;
                }
                CompactTraceLog.Record(trace, "autoselect-bench", "preflight", "ok", watch.ElapsedMilliseconds);
                // A stale preflight may recover on the next phase tick. Fence only an actual POST.
                attempted.Add(key);
                if (profile.BenchUseMastery) guard.MasterySwapAttempted = true;
                LeagueClientSession owner;
                lock (_sync) owner = _episodeOwner;
                if (!IsCurrent(episode)) return;
                var scoped = _benchWrite as ILeagueScopedBenchSwapWriteApi;
                var response = _session == null
                    ? await _benchWrite.TrySwapAsync(desired, fresh.SwapRoute, episode.Token).ConfigureAwait(false)
                    : scoped == null || owner == null ? null
                        : await scoped.TrySwapAsync(desired, fresh.SwapRoute, owner, episode.Token).ConfigureAwait(false);
                CompactTraceLog.Record(trace, "autoselect-bench", "write",
                    response == null ? "failed_unavailable" :
                    response.IsSuccessStatusCode ? "submitted" : "failed_http_" + response.StatusCode,
                    watch.ElapsedMilliseconds);
                if (!IsCurrent(episode)) return;
                if (response != null && !response.IsSuccessStatusCode)
                {
                    if (response.StatusCode >= 500) guard.BlockUncertainWrite();
                    return;
                }

                // Do not retry the POST when the client has acknowledged it but state has not settled.
                // A confirmed new champion is the only permitted continuation of an automatic sequence.
                await _clock.Delay(TimeSpan.FromMilliseconds(250), episode.Token).ConfigureAwait(false);
                var result = await ReadSelectionSessionAsync(episode.Token).ConfigureAwait(false);
                if (!IsCurrent(episode)) return;
                var settled = await ReadBenchAsync(result, episode.Token).ConfigureAwait(false);
                if (!IsCurrent(episode)) return;
                if (SameBenchIdentity(state, settled) && settled.LocalChampionId == desired)
                {
                    guard.AcceptAutomaticSwap(desired);
                    CompactTraceLog.Record(trace, "autoselect-bench", "readback", "confirmed", watch.ElapsedMilliseconds);
                }
                else
                {
                    guard.BlockUncertainWrite();
                    CompactTraceLog.Record(trace, "autoselect-bench", "readback", "unconfirmed", watch.ElapsedMilliseconds);
                }
            }
            finally { _swapArbiter.Gate.Release(); }
        }

        private async Task<LeagueBenchQuickPickState> ReadBenchAsync(byte[] session,
            CancellationToken cancellationToken)
        {
            var primary = LeagueLiveDataService.ParseBenchPayload(session);
            if (!primary.SessionAvailable || !primary.BenchEnabled ||
                primary.SwapRoute != LeagueBenchSwapRoute.TeamBuilder || primary.ChampionIds.Count > 0)
                return primary;

            // Tencent/Team Builder can expose the bench only on the companion endpoint.
            // Do not read it unless automatic bench handling is explicitly active.
            var extra = await _read.TryGetBytesAsync(
                LeagueLiveDataService.TeamBuilderChampSelectSessionPath, cancellationToken).ConfigureAwait(false);
            var fallback = LeagueLiveDataService.ParseBenchPayload(extra);
            if (!fallback.SessionAvailable || !fallback.BenchEnabled || fallback.ChampionIds.Count == 0 ||
                fallback.LocalPlayerCellId != primary.LocalPlayerCellId ||
                fallback.LocalChampionId != primary.LocalChampionId ||
                HasConflictingBenchIdentity(primary, fallback) ||
                (fallback.QueueId > 0 && primary.QueueId > 0 && fallback.QueueId != primary.QueueId) ||
                (!string.IsNullOrWhiteSpace(fallback.TimerPhase) &&
                 !string.Equals(primary.TimerPhase, fallback.TimerPhase, StringComparison.OrdinalIgnoreCase)))
                return primary;
            fallback.QueueId = primary.QueueId;
            fallback.GameMode = primary.GameMode;
            fallback.AutoSelectGroup = primary.AutoSelectGroup;
            fallback.AutoSelectContext = primary.AutoSelectContext;
            if (fallback.GameId <= 0) fallback.GameId = primary.GameId;
            if (string.IsNullOrEmpty(fallback.SelectionId)) fallback.SelectionId = primary.SelectionId;
            if (primary.DraftMutationDeadlineUtcMs.HasValue &&
                (!fallback.DraftMutationDeadlineUtcMs.HasValue || primary.DraftMutationDeadlineUtcMs.Value < fallback.DraftMutationDeadlineUtcMs.Value))
                fallback.DraftMutationDeadlineUtcMs = primary.DraftMutationDeadlineUtcMs;
            if (!PreservePrimaryBenchRole(primary, fallback)) return primary;
            fallback.SwapRoute = LeagueBenchSwapRoute.TeamBuilder;
            if (!fallback.TimerPayloadPresent)
            {
                fallback.TimerPhase = primary.TimerPhase;
                fallback.TimerMillisecondsLeft = primary.TimerMillisecondsLeft;
            }
            return fallback;
        }

        internal static bool PreservePrimaryBenchRole(LeagueBenchQuickPickState primary,
            LeagueBenchQuickPickState fallback)
        {
            var local = primary == null ? null : primary.Players.FirstOrDefault(p => p.IsLocalPlayer);
            if (local == null || fallback == null) return false;
            var other = fallback.Players.FirstOrDefault(p => p.IsLocalPlayer);
            if (other == null)
            {
                fallback.Players.AddRange(primary.Players);
                return true;
            }
            var originalRole = BenchAssignedRole(primary);
            var fallbackRole = BenchAssignedRole(fallback);
            if (originalRole != null && fallbackRole != null && originalRole != fallbackRole)
                return false;
            other.Position = local.Position;
            return true;
        }

        internal static string BenchAssignedRole(LeagueBenchQuickPickState state)
        {
            var local = state == null ? null : state.Players.FirstOrDefault(p => p.IsLocalPlayer);
            switch ((local?.Position ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "TOP": return "top";
                case "JUNGLE": case "JG": return "jungle";
                case "MIDDLE": case "MID": return "middle";
                case "BOTTOM": case "BOT": case "ADC": return "bottom";
                case "UTILITY": case "SUPPORT": case "SUP": return "support";
                default: return null;
            }
        }

        internal static int SelectMasteryTarget(Dictionary<int, long> scores, LeagueBenchQuickPickState state,
            int minimum, bool upgrade)
        {
            if (scores == null || state == null || state.IsSubsetPhase || !state.BenchEnabled ||
                state.LocalChampionId <= 0 || minimum < 0 ||
                !string.Equals(state.TimerPhase, "FINALIZATION", StringComparison.Ordinal)) return 0;
            long heldScore = 0;
            if (upgrade && !scores.TryGetValue(state.LocalChampionId, out heldScore)) return 0;
            return state.ChampionIds.Where(id => state.CanChoose(id) && scores.ContainsKey(id) &&
                    scores[id] >= minimum && (!upgrade || scores[id] > heldScore))
                .OrderByDescending(id => scores[id]).ThenBy(id => id).FirstOrDefault();
        }

        internal static int SelectBenchTarget(IReadOnlyList<int> priorities, int held,
            IReadOnlyList<int> bench, bool upgrade)
        {
            if (held <= 0 || priorities == null || bench == null) return 0;
            var currentIndex = -1;
            for (var i = 0; i < priorities.Count; i++)
                if (priorities[i] == held) { currentIndex = i; break; }
            if (currentIndex == 0) return 0;
            for (var i = 0; i < priorities.Count; i++)
            {
                if (!bench.Contains(priorities[i]) || priorities[i] == held) continue;
                if (currentIndex < 0 || upgrade && i < currentIndex) return priorities[i];
                return 0;
            }
            return 0;
        }

        private static bool HasConflictingBenchIdentity(LeagueBenchQuickPickState expected,
            LeagueBenchQuickPickState fresh)
        {
            return (expected.GameId > 0 && fresh.GameId > 0 && expected.GameId != fresh.GameId) ||
                (!string.IsNullOrEmpty(expected.SelectionId) && !string.IsNullOrEmpty(fresh.SelectionId) &&
                 !string.Equals(expected.SelectionId, fresh.SelectionId, StringComparison.Ordinal));
        }

        private static bool SameBenchIdentity(LeagueBenchQuickPickState expected,
            LeagueBenchQuickPickState fresh)
        {
            return expected.SessionAvailable && fresh.SessionAvailable && fresh.BenchEnabled &&
                expected.QueueId == fresh.QueueId && expected.GameMode == fresh.GameMode &&
                expected.AutoSelectContext == fresh.AutoSelectContext &&
                !HasConflictingBenchIdentity(expected, fresh) &&
                expected.LocalPlayerCellId == fresh.LocalPlayerCellId &&
                string.Equals(BenchAssignedRole(expected), BenchAssignedRole(fresh), StringComparison.Ordinal) &&
                expected.SwapRoute == fresh.SwapRoute &&
                (string.Equals(fresh.TimerPhase, "BAN_PICK", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(fresh.TimerPhase, "FINALIZATION", StringComparison.OrdinalIgnoreCase));
        }

        private static bool SameBenchContext(LeagueBenchQuickPickState expected,
            LeagueBenchQuickPickState fresh, int desired)
        {
            return SameBenchIdentity(expected, fresh) && fresh.LocalChampionId == expected.LocalChampionId &&
                fresh.ChampionIds.Contains(desired);
        }

        private async Task<bool> CheckPreflightAsync(
            CancellationTokenSource episode, LeagueAutoSelectAction expected, int desired,
            bool ignoreTeammateIntent)
        {
            var confirmation = await ReadSelectionSessionAsync(episode.Token).ConfigureAwait(false);
            if (!IsCurrent(episode)) return false;
            var fresh = ParseCurrentAction(confirmation);
            if (fresh == null || fresh.Id != expected.Id || fresh.Type != expected.Type ||
                fresh.LocalCellId != expected.LocalCellId ||
                fresh.QueueId != expected.QueueId || fresh.Role != expected.Role ||
                fresh.GameMode != expected.GameMode || fresh.ContextKey != expected.ContextKey || fresh.Completed ||
                fresh.AllowSubsetPicks != expected.AllowSubsetPicks ||
                !LeagueAutoSelectContext.HasActionTime(fresh.Timer, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) ||
                fresh.ChampionId != 0 && fresh.ChampionId != desired ||
                fresh.TeammateIntentIds.Contains(desired) && !ignoreTeammateIntent &&
                (fresh.Type == "ban" || fresh.ChampionId != desired)) return false;
            if (fresh.Type == "pick" && fresh.AllowSubsetPicks && desired > 0)
            {
                var subset = await _read.TryGetBytesAsync(SubsetPath, episode.Token).ConfigureAwait(false);
                return IsCurrent(episode) && ParseAvailableIds(subset).Contains(desired) &&
                    LeagueAutoSelectContext.HasActionTime(fresh.Timer, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            }
            return true;
        }

        private async Task<byte[]> ReadSelectionSessionAsync(CancellationToken token)
        {
            LeagueClientSession expected;
            lock (_sync) expected = _episodeOwner;
            if (_session != null && !LeagueMatchmakingAutomationController.SameOwner(
                    expected, _session())) return null;
            var serverId = expected == null ? null : LeagueSgpMatchHistoryApiClient.CurrentServerId(expected);
            var selection = await _read.TryGetBytesAsync(SessionPath, token).ConfigureAwait(false);
            if (selection == null) return null;
            var gameflow = await _read.TryGetBytesAsync(LeagueLiveDataService.GameflowSessionPath, token).ConfigureAwait(false);
            if (_session != null)
            {
                var current = _session();
                if (!LeagueMatchmakingAutomationController.SameOwner(expected, current) ||
                    serverId != LeagueSgpMatchHistoryApiClient.CurrentServerId(current)) return null;
            }
            return LeagueAutoSelectContext.Bind(selection, gameflow, serverId);
        }

        private static int LimitDelay(int configuredMs, int timeLeftMs)
        {
            if (configuredMs <= 0) return 0;
            return timeLeftMs > 0 ? Math.Min(configuredMs, Math.Max(0, timeLeftMs - 1000)) : configuredMs;
        }

        private static void RecordOnce(HashSet<string> reported, string trace, string stage, string result)
        {
            if (reported.Add(stage + ":" + result)) CompactTraceLog.Record(trace, "autoselect", stage, result, 0);
        }

        internal Task RunOnceForSmokeTestAsync(CancellationToken cancellationToken)
        {
            // Exercises the production planner and transport with the same preflight, but without a timer.
            var episode = new CancellationTokenSource();
            lock (_sync)
            {
                _inChampSelect = true;
                _episode = episode;
                _episodeOwner = _session == null ? null : _session();
                _episodeGroupRevision = LeagueAutoSelectGroupCatalog.Revision;
                _episodeProviderRevision = LeagueSgpServerCatalog.Revision;
            }
            return RunOnceAndDisposeAsync(episode, cancellationToken);
        }

        internal Task RunningForSmokeTest
        {
            get { lock (_sync) return _running ?? Task.FromResult(0); }
        }

        private async Task RunOnceAndDisposeAsync(CancellationTokenSource episode, CancellationToken cancellationToken)
        {
            using (cancellationToken.Register(() => Cancel(episode)))
            {
                try
                {
                    await TryStepAsync(episode, new HashSet<string>(StringComparer.Ordinal),
                        new HashSet<string>(StringComparer.Ordinal), CompactTraceLog.NewId(),
                        new LeagueAutoBenchEpisodeGuard()).ConfigureAwait(false);
                }
                finally
                {
                    lock (_sync)
                        if (ReferenceEquals(_episode, episode))
                        {
                            _episode = null;
                            _episodeOwner = null;
                        }
                    Cancel(episode);
                    episode.Dispose();
                }
            }
        }

        internal static LeagueAutoSelectAction ParseCurrentAction(byte[] session)
        {
            if (session == null || session.Length == 0 || session.Length > 2 * 1024 * 1024) return null;
            try
            {
                var json = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 };
                var root = json.DeserializeObject(new UTF8Encoding(false, true).GetString(session)) as Dictionary<string, object>;
                if (root == null || !ReadString(root, "timer.phase").Equals("BAN_PICK", StringComparison.OrdinalIgnoreCase))
                    return null;
                int myCell;
                if (!TryReadTypedInt(root, "localPlayerCellId", out myCell) || myCell < 0) return null;
                object groups;
                if (!root.TryGetValue("actions", out groups)) return null;
                foreach (var group in groups as IEnumerable ?? Array.Empty<object>())
                {
                    var actions = new List<Dictionary<string, object>>();
                    var completeGroup = true;
                    foreach (var value in group as IEnumerable ?? Array.Empty<object>())
                    {
                        var item = value as Dictionary<string, object>;
                        object completed;
                        if (item == null || !item.TryGetValue("completed", out completed) || !(completed is bool)) return null;
                        actions.Add(item);
                        if (!(bool)completed) completeGroup = false;
                    }
                    if (completeGroup) continue;
                    foreach (var action in actions)
                    {
                        int actor, id, champion;
                        object active;
                        if (!TryReadTypedInt(action, "actorCellId", out actor) || actor < 0 ||
                            !TryReadTypedInt(action, "id", out id) || id < 0 ||
                            !TryReadTypedInt(action, "championId", out champion) ||
                            !action.TryGetValue("isInProgress", out active) || !(active is bool)) return null;
                        if (actor != myCell || ReadBool(action, "completed") || !(bool)active) continue;
                        var type = ReadString(action, "type");
                        if (type != "pick" && type != "ban") continue;
                        var localAction = new LeagueAutoSelectAction
                        {
                            Id = id,
                            Type = type,
                            ChampionId = champion,
                            Completed = false,
                            QueueId = ReadInt(root, "queueId"),
                            LocalCellId = myCell,
                            AllowSubsetPicks = ReadBool(root, "allowSubsetChampionPicks"),
                            GameMode = ReadString(root, "gameMode"),
                            Group = ReadString(root, "autoSelectGroup"),
                            ContextKey = ReadString(root, "autoSelectContext"),
                            Timer = LeagueAutoSelectContext.Dictionary(root, "timer"),
                            Role = root.ContainsKey("autoSelectRole") ? ReadString(root, "autoSelectRole") :
                                 LeagueAutoSelectProfiles.LocalAssignedRole(root),
                            TimeLeftMs = ReadInt((Dictionary<string, object>)root["timer"],
                                "adjustedTimeLeftInPhase")
                        };
                        AppendTeammateIntents(root, myCell, localAction.TeammateIntentIds);
                        return localAction;
                    }
                    return null; // Only the first unfinished action group can contain our current turn.
                }
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            return null;
        }

        internal static bool IsAvailable(byte[] bytes, int championId)
        {
            return championId > 0 && ParseAvailableIds(bytes).Contains(championId);
        }

        internal static bool IsAvailable(byte[] bytes, int championId, string actionType, string group)
        {
            return CandidateAvailable(ParseAvailableIds(bytes), championId, actionType, group);
        }

        private static bool CandidateAvailable(HashSet<int> available, int championId, string actionType, string group)
        {
            if (championId == -3)
                return actionType == "pick" && LeagueAutoSelectGroupCatalog.IsArenaGroup(group);
            if (championId == -1)
                return actionType == "ban" && available.Contains(-1);
            return championId > 0 && available.Contains(championId);
        }

        private static HashSet<int> ParseAvailableIds(byte[] bytes)
        {
            var available = new HashSet<int>();
            if (bytes == null || bytes.Length > 65536) return available;
            try
            {
                var ids = new JavaScriptSerializer().DeserializeObject(
                    new UTF8Encoding(false, true).GetString(bytes)) as object[];
                if (ids == null) return available;
                foreach (var value in ids)
                {
                    if (!(value is int)) return new HashSet<int>();
                    var id = (int)value;
                    if (id == -1 || id > 0 && id <= 10000) available.Add(id);
                }
            }
            catch (ArgumentException) { }
            catch (FormatException) { }
            catch (InvalidCastException) { }
            catch (OverflowException) { }
            catch (InvalidOperationException) { }
            return available;
        }

        private static bool TryReadTypedInt(Dictionary<string, object> row, string key, out int result)
        {
            result = 0;
            object value;
            if (row == null || !row.TryGetValue(key, out value) || !(value is int)) return false;
            result = (int)value;
            return true;
        }

        private static int ReadInt(Dictionary<string, object> row, string key)
        {
            object value;
            if (!row.TryGetValue(key, out value)) return 0;
            try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
            catch (FormatException) { return 0; }
            catch (InvalidCastException) { return 0; }
            catch (OverflowException) { return 0; }
        }

        private static bool ReadBool(Dictionary<string, object> row, string key)
        {
            object value;
            return row.TryGetValue(key, out value) && value is bool && (bool)value;
        }

        private static string ReadString(Dictionary<string, object> row, string key)
        {
            if (key == "timer.phase")
            {
                object timer;
                return row.TryGetValue("timer", out timer) && timer is Dictionary<string, object>
                    ? ReadString((Dictionary<string, object>)timer, "phase") : string.Empty;
            }
            object value;
            return row.TryGetValue(key, out value) ? value as string ?? string.Empty : string.Empty;
        }

        private static void Cancel(CancellationTokenSource value)
        {
            if (value == null) return;
            try { value.Cancel(); }
            catch (ObjectDisposedException) { }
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
                _episodeOwner = null;
            }
            Cancel(previous);
        }
    }
}
