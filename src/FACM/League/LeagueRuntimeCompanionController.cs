using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using FACM.Mayhem;
using FACM.Services;

namespace FACM.League
{
    internal enum LeagueRuntimeCompanionGuideKind
    {
        None,
        AramBalance,
        Mayhem
    }

    internal static class LeagueRuntimeCompanionModePolicy
    {
        public static LeagueRuntimeCompanionGuideKind Resolve(bool sessionAvailable, int queueId, string gameMode)
        {
            // Bench availability only controls the quick-swap strip. Guide relevance comes from
            // the valid ChampSelect session and its queue/mode context.
            if (!sessionAvailable) return LeagueRuntimeCompanionGuideKind.None;
            if (LeagueQueueModePolicy.IsAramMayhem(queueId, gameMode)) return LeagueRuntimeCompanionGuideKind.Mayhem;
            if (LeagueQueueModePolicy.IsBaseAram(queueId, gameMode)) return LeagueRuntimeCompanionGuideKind.AramBalance;
            return LeagueRuntimeCompanionGuideKind.None;
        }
    }

    /// <summary>
    /// Runtime Companion orchestration boundary.
    ///
    /// It deliberately does not own Gameflow. LeagueHubModule decides when the companion exists.
    /// This controller reuses the existing Bench owner, Build Advisor owner, Build Apply owner,
    /// Item Set owner, local Player-history owner and Mayhem guide path. No raw LCU write method is
    /// exposed to the Form and no teammate/opponent history fan-out is performed.
    /// </summary>
    internal sealed class LeagueRuntimeCompanionController : IDisposable
    {
        internal static readonly TimeSpan BuildRefreshInterval = TimeSpan.FromSeconds(3);

        private readonly LeagueBenchQuickPickService _bench;
        private readonly ILeagueClientApi _leagueClient;
        private readonly LeagueBuildAdvisorDataService _advisor;
        private readonly LeagueBuildApplyService _apply;
        private readonly LeagueItemSetService _itemSet;
        private readonly LeaguePlayerDataService _player;
        private readonly Func<bool> _isChampSelect;
        private readonly LeagueDraftObservationHealth _draftHealth = new LeagueDraftObservationHealth();
        private readonly Dictionary<int, LeagueDraftChampionTraits> _compositionTraits = new Dictionary<int, LeagueDraftChampionTraits>();
        private readonly Dictionary<int, DateTime> _compositionAttempts = new Dictionary<int, DateTime>();
        private LeagueBenchQuickPickState _compositionOwner;
        private string _compositionRosterKey;
        private LeagueDraftRangeCatalog _compositionRanges;
        private DateTime _rangeAttemptUtc = DateTime.MinValue;
        private CancellationTokenSource _compositionRequest;
        private CancellationTokenSource _benchRankingRequest;
        private LeagueBenchQuickPickState _benchRankingOwner;
        private string _benchRankingMode;
        private DateTime _benchRankingAttemptUtc = DateTime.MinValue;
        private readonly Dictionary<int, DateTime> _benchRatingAttempts = new Dictionary<int, DateTime>();
        private readonly LeagueChampSelectQuitService _quitService;
        private readonly LeagueChampSelectMuteService _muteService;
        private readonly MayhemAutomaticGuideService _guide;
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private readonly SemaphoreSlim _refreshGate = new SemaphoreSlim(1, 1);
        private readonly object _stateGate = new object();

        private LeagueRuntimeCompanionSnapshot _snapshot = new LeagueRuntimeCompanionSnapshot();
        private CancellationTokenSource _guideRequest;
        private CancellationTokenSource _buildRequest;
        private CancellationTokenSource _recentRequest;
        private int _guideChampionId;
        private LeagueRuntimeCompanionGuideKind _guideKind;
        private string _guideExpectedPatch;
        private int _guideGeneration;
        private int _buildGeneration;
        private int _buildChampionHint;
        private int _recentGeneration;
        private int _recentChampionId;
        private DateTime _lastBuildStartedUtc = DateTime.MinValue;
        private bool _disposed;

        public LeagueRuntimeCompanionController(
            LeagueBenchQuickPickService bench,
            ILeagueClientApi leagueClient,
            LeagueBuildAdvisorDataService advisor = null,
            LeagueBuildApplyService apply = null,
            LeagueItemSetService itemSet = null,
            LeaguePlayerDataService player = null, Func<bool> isChampSelect = null)
        {
            _bench = bench ?? throw new ArgumentNullException(nameof(bench));
            _leagueClient = leagueClient ?? throw new ArgumentNullException(nameof(leagueClient));
            _advisor = advisor;
            _apply = apply;
            _itemSet = itemSet;
            _player = player;
            _isChampSelect = isChampSelect;
            var quitWriter = leagueClient as ILeagueChampSelectQuitWriteApi;
            _quitService = quitWriter == null ? null : new LeagueChampSelectQuitService(_leagueClient, quitWriter);
            var muteWriter = leagueClient as ILeagueChampSelectMuteWriteApi;
            _muteService = muteWriter == null ? null : new LeagueChampSelectMuteService(_leagueClient, muteWriter);
            _guide = new MayhemAutomaticGuideService(_leagueClient);
        }

        public event EventHandler<LeagueRuntimeCompanionUpdateEventArgs> SnapshotChanged;

        public bool SupportsBuildApply
        {
            get { return _apply != null && _advisor != null && !_disposed; }
        }

        public bool SupportsItemSetApply
        {
            get { return _itemSet != null && _advisor != null && !_disposed; }
        }

        public bool SupportsChampSelectQuit
        {
            get { return _quitService != null && !_disposed; }
        }

        public bool SupportsReroll { get { return !_disposed && _bench.SupportsReroll; } }
        public bool SupportsDraftSwaps { get { return !_disposed && _bench.SupportsDraftSwaps; } }

        public Task<LeagueTeamBoostQuote> ReadTeamBoostQuoteAsync(LeagueRuntimeCompanionSnapshot expected, CancellationToken token)
        {
            ThrowIfDisposed();
            return _bench.ReadTeamBoostQuoteAsync(expected?.QuickPickState, token);
        }

        public Task<LeagueDraftSwapObservation[]> ReadDraftSwapsAsync(LeagueRuntimeCompanionSnapshot expected, CancellationToken token)
        {
            ThrowIfDisposed();
            return _bench.ReadDraftSwapsAsync(expected == null ? null : expected.QuickPickState, token);
        }

        public Task<LeagueBenchSwapResult> TryHandleDraftSwapAsync(LeagueRuntimeCompanionSnapshot expected,
            LeagueDraftSwapObservation request, LeagueDraftSwapAction action, CancellationToken token)
        {
            ThrowIfDisposed();
            return _bench.TryHandleDraftSwapAsync(expected == null ? null : expected.QuickPickState, request, action, token);
        }

        public Task<LeagueBenchSwapResult> TryChooseMasteryAsync(LeagueRuntimeCompanionSnapshot expected, CancellationToken token)
        {
            ThrowIfDisposed();
            return _bench.TryChooseMasteryAsync(expected == null ? null : expected.QuickPickState, token);
        }

        public Task<LeagueBenchSwapResult> TryRerollAsync(LeagueRuntimeCompanionSnapshot expected, CancellationToken token)
        {
            ThrowIfDisposed();
            return _bench.TryRerollAsync(expected == null ? null : expected.QuickPickState, token);
        }

        public bool SupportsChampSelectMute
        {
            get { return _muteService != null && !_disposed; }
        }

        public LeagueRuntimeCompanionSnapshot CurrentSnapshot
        {
            get
            {
                lock (_stateGate) return _snapshot.Clone();
            }
        }

        public async Task<LeagueRuntimeCompanionSnapshot> RefreshAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            await _refreshGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                LeagueBenchQuickPickState state = null;
                try
                {
                    state = await _bench.RefreshAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    // The nested LCU request deadline expired, not the companion lifetime.
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    // Build context may still be recoverable through the existing advisor owner.
                    AppLog.Info("Runtime Companion Bench refresh unavailable: " + exception.Message);
                }

                cancellationToken.ThrowIfCancellationRequested();
                var phaseObserved = false;
                try { phaseObserved = _isChampSelect?.Invoke() == true; }
                catch (Exception) { }
                var sessionAvailable = state != null && state.SessionAvailable;
                var guideKind = LeagueRuntimeCompanionModePolicy.Resolve(
                    sessionAvailable, state == null ? 0 : state.QueueId, state == null ? null : state.GameMode);
                var championHint = sessionAvailable ? state.LocalChampionId : 0;
                var championIds = new List<int>();
                if (state != null)
                {
                    foreach (var championId in state.DisplayChampionIds)
                    {
                        if (championId > 0 && !championIds.Contains(championId)) championIds.Add(championId);
                    }
                }

                var observationOwner = (_leagueClient as ILeagueClientAssetSessionSource)?.AssetSession;

                CancellationTokenSource obsoleteBuild = null;
                CancellationTokenSource obsoleteComposition, compositionRequest;
                CancellationTokenSource obsoleteRanking, rankingRequest;
                string rankingMode;
                int[] rankingIds;
                LeagueBenchQuickPickState compositionOwner;
                int[] compositionIds;
                bool readRanges;
                lock (_stateGate)
                {
                    ThrowIfDisposed();
                    var prior = _snapshot.QuickPickState;
                    if (!LeagueRuntimeCompanionSnapshot.SameBuildContext(prior, state))
                    {
                        obsoleteBuild = _buildRequest;
                        _buildRequest = null;
                        _buildGeneration++;
                        _lastBuildStartedUtc = DateTime.MinValue;
                        _snapshot.Build = null;
                        _snapshot.BuildLoading = false;
                        _snapshot.BuildError = null;
                        _snapshot.BuildRevision++;
                    }
                    if (prior == null || !prior.SameDraft(state) ||
                        (state != null && (prior.IsInitialCardSelection != state.IsInitialCardSelection ||
                            prior.LocalChampionId != state.LocalChampionId || prior.LocalPickActionId != state.LocalPickActionId ||
                            prior.RerollsRemaining != state.RerollsRemaining || prior.RerollsDisabled != state.RerollsDisabled ||
                            !string.Equals(prior.TimerPhase, state.TimerPhase, StringComparison.Ordinal))))
                        _snapshot.ChoiceRevision++;
                    _snapshot.QuickPickState = state;
                    _snapshot.SessionAvailable = sessionAvailable;
                    _snapshot.BenchEnabled = sessionAvailable && state.BenchEnabled;
                    _snapshot.GuideKind = guideKind;
                    _snapshot.LocalChampionId = championHint;
                    _snapshot.SwapRoute = state == null ? LeagueBenchSwapRoute.Legacy : state.SwapRoute;
                    _snapshot.BenchChampionIds = championIds.AsReadOnly();
                    var sameDraft = prior?.SameDraft(state) == true;
                    if (!sameDraft) _snapshot.BenchEpoch++;
                    _snapshot.BenchSlots = LeagueRuntimeCompanionSnapshot.PlaceBenchChampions(
                        sameDraft ? _snapshot.BenchSlots : Array.Empty<int>(), championIds);
                    _snapshot.TimerPhase = state == null ? null : state.TimerPhase;
                    _snapshot.TimerMillisecondsLeft = state == null ? 0 : state.TimerMillisecondsLeft;
                    _snapshot.TimerSample = sessionAvailable ? state.TimerSample : null;
                    var currentStateObserved = sessionAvailable &&
                        LeagueEncounterReplayService.SessionMatches(state.ClientSession, observationOwner);
                    var currentTimerPhase = currentStateObserved ? state.TimerPhase :
                        LeagueEncounterReplayService.SessionMatches(prior?.ClientSession, observationOwner) ? prior.TimerPhase : null;
                    _snapshot.DraftObservationInterrupted = _draftHealth.Observe(observationOwner, phaseObserved,
                        currentStateObserved, string.Equals(currentTimerPhase, "GAME_STARTING", StringComparison.Ordinal), Stopwatch.GetTimestamp());
                    _snapshot.AllyBans = CopyInts(state == null ? null : state.AllyBans);
                    _snapshot.EnemyBans = CopyInts(state == null ? null : state.EnemyBans);
                    _snapshot.Players = CopyPlayers(state == null ? null : state.Players);
                    PrepareCompositionLocked(state, out compositionOwner, out obsoleteComposition, out compositionRequest,
                        out compositionIds, out readRanges);
                    PrepareBenchRankingLocked(state, guideKind, out obsoleteRanking, out rankingRequest, out rankingMode, out rankingIds);
                    _snapshot.UpdatedAtUtc = DateTime.UtcNow;
                }

                CancelAndDispose(obsoleteRanking);
                if (rankingRequest != null) _ = LoadBenchRankingAsync(state, rankingMode, rankingIds, rankingRequest);
                CancelAndDispose(obsoleteBuild);
                CancelAndDispose(obsoleteComposition);
                if (compositionRequest != null)
                    _ = LoadCompositionAsync(compositionOwner, compositionIds, readRanges, compositionRequest);
                MaybeStartRecentChampionRequest(championHint);
                MaybeStartBuildRequest(championHint);

                if (championHint <= 0 || guideKind == LeagueRuntimeCompanionGuideKind.None)
                {
                    ClearGuideSurface();
                }
                else if (guideKind == LeagueRuntimeCompanionGuideKind.Mayhem)
                {
                    if (!GuideContextMatches(championHint, guideKind, null))
                        StartGuideRequest(championHint, guideKind, null);
                }
                else
                {
                    // Base ARAM waits for Build Advisor's version-bound snapshot so the balance
                    // parser can fail closed on patch mismatch instead of accepting stale values.
                    var expectedPatch = ResolveAramPatchHint(championHint);
                    if (string.IsNullOrWhiteSpace(expectedPatch))
                    {
                        if (!GuideContextMatches(championHint, guideKind, null)) ClearGuideSurface();
                    }
                    else if (!GuideContextMatches(championHint, guideKind, expectedPatch))
                    {
                        StartGuideRequest(championHint, guideKind, expectedPatch);
                    }
                }
                PublishSnapshot();
                return CurrentSnapshot;
            }
            finally
            {
                _refreshGate.Release();
            }
        }

        public Task<LeagueBenchSwapResult> TryChooseAsync(
            int championId, LeagueRuntimeCompanionSnapshot expected, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            return _bench.TryChooseAsync(championId, expected == null ? null : expected.QuickPickState, cancellationToken);
        }

        public Task<byte[]> LoadBenchChampionIconAsync(int championId, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            return _bench.LoadChampionIconAsync(championId, cancellationToken);
        }

        public Task<byte[]> LoadGuideChampionIconAsync(string reference, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            return RiotGameDataService.DownloadImageAsync(reference, _leagueClient, cancellationToken);
        }

        public Task<Bitmap> LoadGuideAssetAsync(string reference, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            return MayhemImageCache.GetAsync(reference, _leagueClient, cancellationToken);
        }

        public Task<string> ResolveChampionNameAsync(int championId, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            return RiotGameDataService.ResolveChampionNameAsync(championId, _leagueClient, cancellationToken);
        }

        public async Task<LeagueRuntimeCompanionApplyPreparation> PrepareApplyAsync(
            LeagueRuntimeCompanionApplyTarget target,
            int expectedRevision,
            CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (_apply == null) return null;

            var snapshot = CurrentSnapshot;
            var build = snapshot.Build;
            if (build == null || !snapshot.CanApplyBuild || snapshot.BuildRevision != expectedRevision ||
                (target == LeagueRuntimeCompanionApplyTarget.Runes && !snapshot.AllowsRunes)) return null;

            var plan = await _apply.PrepareAsync(build, cancellationToken).ConfigureAwait(false);
            if (plan == null || !CanApplyRevision(expectedRevision)) return null;
            if (plan.GameId <= 0) plan.GameId = snapshot.QuickPickState.GameId;
            if (string.IsNullOrEmpty(plan.SelectionId)) plan.SelectionId = snapshot.QuickPickState.SelectionId;
            TrimPlanForTarget(plan, target);
            var preparation = new LeagueRuntimeCompanionApplyPreparation
            {
                Target = target,
                Plan = plan,
                SourceSnapshot = LeagueRuntimeCompanionSnapshot.CloneBuild(build),
                BuildRevision = expectedRevision
            };
            return preparation.IsUsable ? preparation : null;
        }

        public Task<LeagueBuildApplyResult> ApplyPreparedAsync(
            LeagueRuntimeCompanionApplyPreparation preparation,
            CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (_apply == null || preparation == null || !preparation.IsUsable)
                throw new InvalidOperationException("Runtime Companion apply preparation is not usable.");
            // LeagueBuildApplyService re-reads phase/champion/queue and verifies settled state after
            // writes. This call intentionally does not duplicate those rules in presentation code.
            if (!CanApplyRevision(preparation.BuildRevision))
                return Task.FromResult(new LeagueBuildApplyResult { Status = "blocked", BlockReason = "draft-changed" });
            return _apply.ApplyAsync(preparation.Plan, cancellationToken);
        }

        private bool CanApplyRevision(int revision)
        {
            lock (_stateGate)
                return !_disposed && _snapshot.CanApplyBuild && _snapshot.BuildRevision == revision;
        }

        public async Task<LeagueItemSetPlan> PrepareItemSetAsync(int expectedRevision, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (_itemSet == null) return null;
            var snapshot = CurrentSnapshot;
            if (!snapshot.CanApplyBuild || snapshot.BuildRevision != expectedRevision) return null;
            var plan = await _itemSet.PrepareAsync(snapshot.Build, cancellationToken).ConfigureAwait(false);
            if (plan == null || !CanApplyRevision(expectedRevision)) return null;
            if (plan.GameId <= 0) plan.GameId = snapshot.QuickPickState.GameId;
            if (string.IsNullOrEmpty(plan.SelectionId)) plan.SelectionId = snapshot.QuickPickState.SelectionId;
            return plan;
        }

        public Task<LeagueItemSetWriteResult> ApplyItemSetAsync(
            LeagueItemSetPlan plan,
            int expectedRevision,
            CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (_itemSet == null || plan == null || !plan.HasItems)
                throw new InvalidOperationException("Runtime Companion item-set plan is not usable.");
            // LeagueItemSetService rechecks live phase/champion/queue before the first disk write,
            // writes only FACM-owned recommendation files and verifies the committed JSON.
            if (!CanApplyRevision(expectedRevision))
                return Task.FromResult(new LeagueItemSetWriteResult { Status = "blocked" });
            return _itemSet.ApplyAsync(plan, cancellationToken);
        }

        public Task<LeagueChampSelectQuitResult> QuitChampSelectAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (_quitService == null)
                throw new InvalidOperationException("Runtime Companion Champion Select quit owner is unavailable.");
            return _quitService.QuitAsync(cancellationToken);
        }

        public Task<LeagueChampSelectMuteResult> MuteAllChampSelectAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (_muteService == null)
                throw new InvalidOperationException("Runtime Companion Champion Select mute owner is unavailable.");
            var state = CurrentSnapshot.QuickPickState;
            if (state == null || state.ClientSession == null)
                return Task.FromResult(new LeagueChampSelectMuteResult { StateUnavailable = true });
            return _muteService.MuteAllAsync(cancellationToken, state.ClientSession, state);
        }

        internal static void TrimPlanForTarget(
            LeagueBuildApplyPlan plan,
            LeagueRuntimeCompanionApplyTarget target)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (target == LeagueRuntimeCompanionApplyTarget.Runes)
            {
                plan.Spell1Id = 0;
                plan.Spell2Id = 0;
                plan.SpellPreview = null;
                return;
            }

            plan.PrimaryStyleId = 0;
            plan.SecondaryStyleId = 0;
            plan.PrimaryRuneIds.Clear();
            plan.SecondaryRuneIds.Clear();
            plan.StatModIds.Clear();
            plan.PresetPerkIds.Clear();
            plan.RunePreview = null;
        }

        private static IReadOnlyList<int> CopyInts(IReadOnlyList<int> source)
        {
            return source == null || source.Count == 0
                ? Array.Empty<int>()
                : new List<int>(source).AsReadOnly();
        }

        private static IReadOnlyList<LeagueLivePlayerRow> CopyPlayers(IReadOnlyList<LeagueLivePlayerRow> source)
        {
            if (source == null || source.Count == 0) return Array.Empty<LeagueLivePlayerRow>();
            var rows = new List<LeagueLivePlayerRow>(source.Count);
            foreach (var row in source)
            {
                if (row == null) continue;
                rows.Add(new LeagueLivePlayerRow
                {
                    Side = row.Side, CellId = row.CellId, IsLocalPlayer = row.IsLocalPlayer,
                    GameName = row.GameName, TagLine = row.TagLine, DisplayName = row.DisplayName,
                    PuuId = row.PuuId, SummonerId = row.SummonerId, Position = row.Position, Role = row.Role,
                    ChampionId = row.ChampionId, ChampionPickIntent = row.ChampionPickIntent,
                    Spell1Id = row.Spell1Id, Spell2Id = row.Spell2Id
                });
            }
            return rows.AsReadOnly();
        }

        private bool CompositionOwnerCurrent(LeagueBenchQuickPickState state)
        {
            try
            {
                var source = _leagueClient as ILeagueClientAssetSessionSource;
                return state?.ClientSession != null && source != null &&
                    LeagueEncounterReplayService.SessionMatches(state.ClientSession, source.AssetSession);
            }
            catch (Exception) { return false; }
        }

        // Publish roster and derived composition under one lock.
        private void PrepareCompositionLocked(LeagueBenchQuickPickState state, out LeagueBenchQuickPickState owner,
            out CancellationTokenSource obsolete, out CancellationTokenSource request, out int[] ids, out bool readRanges)
        {
            obsolete = null; request = null; ids = Array.Empty<int>(); readRanges = false;
            var rows = LeagueDraftComposition.Roster(state);
            owner = rows != null && state.ClientSession != null &&
                (state.GameId > 0 || !string.IsNullOrEmpty(state.SelectionId)) ? state : null;
            if (_compositionOwner != null && !_compositionOwner.SameDraft(owner))
            {
                obsolete = _compositionRequest;
                _compositionRequest = null;
                _compositionTraits.Clear();
                _compositionAttempts.Clear();
                _compositionRanges = null;
                _compositionRosterKey = null;
                _rangeAttemptUtc = DateTime.MinValue;
            }
            _compositionOwner = owner;
            var key = LeagueDraftComposition.RosterKey(owner);
            if (!string.Equals(_compositionRosterKey, key, StringComparison.Ordinal))
            {
                _compositionRosterKey = key;
                _snapshot.Composition = LeagueDraftComposition.Project(owner, _compositionTraits, _compositionRanges);
            }
            if (owner == null)
            {
                _snapshot.Composition = null;
                return;
            }
            if (_compositionRequest != null) return;
            var now = DateTime.UtcNow;
            var heroes = rows.Select(LeagueDraftComposition.Hero).Where(id => id > 0).Distinct().ToArray();
            ids = heroes.Where(id => !_compositionTraits.ContainsKey(id) &&
                (!_compositionAttempts.TryGetValue(id, out var last) || now < last ||
                 now - last >= TimeSpan.FromSeconds(30))).ToArray();
            readRanges = heroes.Length != 0 && _compositionRanges == null &&
                (now < _rangeAttemptUtc || now - _rangeAttemptUtc >= TimeSpan.FromSeconds(30));
            if (ids.Length == 0 && !readRanges) return;
            foreach (var id in ids) _compositionAttempts[id] = now;
            if (readRanges) _rangeAttemptUtc = now;
            _compositionRequest = request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            request.CancelAfter(TimeSpan.FromSeconds(8));
        }

        private async Task LoadCompositionAsync(LeagueBenchQuickPickState owner, int[] ids, bool readRanges, CancellationTokenSource request)
        {
            var found = new Dictionary<int, LeagueDraftChampionTraits>();
            LeagueDraftRangeCatalog ranges = null;
            try
            {
                var token = request.Token;
                if (!CompositionOwnerCurrent(owner)) return;
                foreach (var id in ids)
                {
                    token.ThrowIfCancellationRequested();
                    if (!CompositionOwnerCurrent(owner)) break;
                    var bytes = await _leagueClient.TryGetBytesAsync("/lol-game-data/assets/v1/champions/" +
                        id.ToString(CultureInfo.InvariantCulture) + ".json", token).ConfigureAwait(false);
                    if (!CompositionOwnerCurrent(owner)) break;
                    var value = LeagueDraftChampionTraits.Parse(id, bytes);
                    if (value != null) found[id] = value;
                }
                if (readRanges && CompositionOwnerCurrent(owner))
                    ranges = await RiotDataDragonService.ReadDraftRangesAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { AppLog.Info("Draft composition metadata unavailable: " + error.GetType().Name); }
            finally
            {
                var publish = false;
                var currentOwner = CompositionOwnerCurrent(owner);
                lock (_stateGate)
                {
                    if (ReferenceEquals(_compositionRequest, request))
                    {
                        _compositionRequest = null;
                        if (!_disposed && currentOwner && owner.SameDraft(_compositionOwner) &&
                            _compositionOwner.SameDraft(_snapshot.QuickPickState))
                        {
                            foreach (var pair in found) _compositionTraits[pair.Key] = pair.Value;
                            if (ranges != null) _compositionRanges = ranges;
                            _snapshot.Composition = LeagueDraftComposition.Project(_compositionOwner, _compositionTraits, _compositionRanges);
                            publish = true;
                        }
                    }
                }
                request.Dispose();
                if (publish) PublishSnapshot();
            }
        }

        private void PrepareBenchRankingLocked(LeagueBenchQuickPickState state, LeagueRuntimeCompanionGuideKind kind,
            out CancellationTokenSource obsolete, out CancellationTokenSource request, out string mode, out int[] ids)
        {
            obsolete = null; request = null; ids = null;
            mode = state?.ClientSession != null && state.SameDraft(state)
                ? LeagueRuntimeCompanionBenchRanking.Mode(state, kind) : null;
            if (_benchRankingOwner != null && (!_benchRankingOwner.SameDraft(state) || _benchRankingMode != mode))
            {
                obsolete = _benchRankingRequest;
                _benchRankingRequest = null;
                _snapshot.BenchRanking = null;
                _benchRankingAttemptUtc = DateTime.MinValue;
                _benchRatingAttempts.Clear();
            }
            _benchRankingOwner = mode == null ? null : state;
            _benchRankingMode = mode;
            if (mode == null || _benchRankingRequest != null) return;
            var candidates = _snapshot.BenchChampionIds.Concat(new[] { _snapshot.LocalChampionId })
                .Where(id => id > 0).Distinct().ToArray();
            if (candidates.Length == 0) return;
            var now = DateTime.UtcNow;
            var sinceLast = now - _benchRankingAttemptUtc;
            if (sinceLast >= TimeSpan.Zero && sinceLast < TimeSpan.FromSeconds(_snapshot.BenchRanking == null ? 15 : 2)) return;
            if (mode == "mayhem")
            {
                ids = candidates.Where(id => _snapshot.BenchRankLabel(id) == null &&
                    (_benchRatingAttempts.TryGetValue(id, out var previous)
                        ? now - previous >= TimeSpan.FromMinutes(1)
                        : _benchRatingAttempts.Count < 40)).Take(10).ToArray();
                foreach (var id in ids) _benchRatingAttempts[id] = now;
            }
            else ids = Array.Empty<int>();
            if (ids.Length == 0 && sinceLast >= TimeSpan.Zero && sinceLast < TimeSpan.FromMinutes(1)) return;
            _benchRankingAttemptUtc = now;
            _benchRankingRequest = request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            request.CancelAfter(TimeSpan.FromSeconds(12));
        }

        private async Task LoadBenchRankingAsync(LeagueBenchQuickPickState owner, string mode, int[] ids, CancellationTokenSource request)
        {
            LeagueRuntimeCompanionBenchRanking.Result result = null;
            try
            {
                if (CompositionOwnerCurrent(owner))
                    result = await LeagueRuntimeCompanionBenchRanking.ReadAsync(_leagueClient, mode,
                        ids, request.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { AppLog.Info("Runtime Companion bench ranking unavailable: " + error.GetType().Name); }
            finally
            {
                var publish = false;
                var current = CompositionOwnerCurrent(owner);
                lock (_stateGate)
                {
                    if (ReferenceEquals(_benchRankingRequest, request))
                    {
                        _benchRankingRequest = null;
                        if (!_disposed && current && !request.IsCancellationRequested && _benchRankingMode == mode &&
                            owner.SameDraft(_benchRankingOwner) && owner.SameDraft(_snapshot.QuickPickState))
                        {
                            var previous = _snapshot.BenchRanking;
                            _snapshot.BenchRanking = LeagueRuntimeCompanionBenchRanking.Merge(previous, result);
                            publish = result != null;
                            if (previous != null && result != null &&
                                !MayhemRankingSourceService.SamePatch(previous.Patch, result.Patch)) _benchRatingAttempts.Clear();
                            AppLog.Info("Runtime Companion bench tiers: mode=" + mode +
                                "; visible=" + _snapshot.BenchChampionIds.Count +
                                "; covered=" + _snapshot.BenchChampionIds.Count(id => _snapshot.BenchRankLabel(id) != null) +
                                "; source=" + (_snapshot.BenchRanking?.Source ?? "none") + "; patch=" + (_snapshot.BenchRanking?.Patch ?? "unknown") +
                                "; derived=" + _snapshot.BenchChampionIds.Count(id => _snapshot.BenchRating(id)?.Derived == true));
                        }
                    }
                }
                request.Dispose();
                if (publish) PublishSnapshot();
            }
        }

        private void MaybeStartRecentChampionRequest(int championId)
        {
            if (_player == null || _disposed)
            {
                if (championId <= 0) ClearRecentChampionSurface();
                return;
            }
            if (championId <= 0)
            {
                ClearRecentChampionSurface();
                return;
            }

            CancellationTokenSource previous = null;
            CancellationTokenSource request = null;
            int generation = 0;
            lock (_stateGate)
            {
                var current = _snapshot.RecentChampion;
                if (_recentChampionId == championId &&
                    (_recentRequest != null || (current != null && current.ChampionId == championId)))
                    return;

                previous = _recentRequest;
                _recentRequest = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
                _recentRequest.CancelAfter(TimeSpan.FromSeconds(10));
                request = _recentRequest;
                _recentChampionId = championId;
                generation = ++_recentGeneration;
                _snapshot.RecentChampion = new LeagueRuntimeCompanionRecentChampion
                {
                    Status = "loading",
                    ChampionId = championId,
                    UpdatedAtUtc = DateTime.UtcNow
                };
                _snapshot.UpdatedAtUtc = DateTime.UtcNow;
            }

            CancelAndDispose(previous);
            PublishSnapshot();
            _ = LoadRecentChampionAsync(generation, championId, request);
        }

        private async Task LoadRecentChampionAsync(
            int generation,
            int championId,
            CancellationTokenSource request)
        {
            LeagueRuntimeCompanionRecentChampion result = null;
            try
            {
                var profile = await _player.LoadProfileAsync(false, request.Token).ConfigureAwait(false);
                if (profile == null || string.IsNullOrWhiteSpace(profile.PuuId))
                {
                    result = new LeagueRuntimeCompanionRecentChampion
                    {
                        Status = "unavailable",
                        ChampionId = championId,
                        UpdatedAtUtc = DateTime.UtcNow
                    };
                }
                else
                {
                    var page = await _player.LoadRecentMatchesAsync(
                        profile,
                        0,
                        LeaguePlayerDataService.MaximumMatchCount,
                        false,
                        request.Token).ConfigureAwait(false);
                    if (page != null)
                        page = await _player.EnrichIncompleteMatchesAsync(profile, page, request.Token).ConfigureAwait(false);
                    result = LeagueRuntimeCompanionRecentChampionProjection.Project(page, championId);
                }
            }
            catch (OperationCanceledException)
            {
                result = new LeagueRuntimeCompanionRecentChampion
                {
                    Status = "unavailable",
                    ChampionId = championId,
                    UpdatedAtUtc = DateTime.UtcNow
                };
            }
            catch (Exception exception)
            {
                AppLog.Info("Runtime Companion local recent champion context failed: " + exception.Message);
                result = new LeagueRuntimeCompanionRecentChampion
                {
                    Status = "unavailable",
                    ChampionId = championId,
                    UpdatedAtUtc = DateTime.UtcNow
                };
            }

            var publish = false;
            lock (_stateGate)
            {
                if (!_disposed && generation == _recentGeneration && championId == _recentChampionId &&
                    ReferenceEquals(_recentRequest, request) && _snapshot.LocalChampionId == championId)
                {
                    _snapshot.RecentChampion = result;
                    _snapshot.UpdatedAtUtc = DateTime.UtcNow;
                    _recentRequest = null;
                    publish = true;
                }
            }

            request.Dispose();
            if (publish) PublishSnapshot();
        }

        private void ClearRecentChampionSurface()
        {
            CancellationTokenSource request = null;
            var changed = false;
            lock (_stateGate)
            {
                if (_recentRequest == null && _recentChampionId == 0 && _snapshot.RecentChampion == null) return;
                request = _recentRequest;
                _recentRequest = null;
                _recentChampionId = 0;
                _recentGeneration++;
                _snapshot.RecentChampion = null;
                _snapshot.UpdatedAtUtc = DateTime.UtcNow;
                changed = true;
            }
            CancelAndDispose(request);
            if (changed) PublishSnapshot();
        }

        private void MaybeStartBuildRequest(int championHint)
        {
            if (_advisor == null || _disposed) return;

            CancellationTokenSource previous = null;
            CancellationTokenSource request = null;
            int generation = 0;
            var now = DateTime.UtcNow;

            lock (_stateGate)
            {
                var championChanged = championHint != _buildChampionHint;
                if (_buildRequest != null && !championChanged) return;
                if (!championChanged && now - _lastBuildStartedUtc < BuildRefreshInterval) return;

                previous = _buildRequest;
                _buildRequest = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
                _buildRequest.CancelAfter(TimeSpan.FromSeconds(12));
                request = _buildRequest;
                generation = ++_buildGeneration;
                _buildChampionHint = championHint;
                _lastBuildStartedUtc = now;
                if (championChanged && _snapshot.Build != null)
                {
                    _snapshot.Build = null;
                    _snapshot.BuildRevision++;
                }
                _snapshot.BuildLoading = true;
                _snapshot.BuildError = null;
                _snapshot.UpdatedAtUtc = now;
            }

            CancelAndDispose(previous);
            PublishSnapshot();
            _ = LoadBuildAsync(generation, request);
        }

        private async Task LoadBuildAsync(int generation, CancellationTokenSource request)
        {
            LeagueBuildAdvisorSnapshot result = null;
            string error = null;
            try
            {
                result = await _advisor.RefreshAsync(false, request.Token).ConfigureAwait(false);
                if (result == null)
                    error = "unavailable";
                else if (string.Equals(result.Status, "timeout", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(result.Status, "opgg-unavailable", StringComparison.OrdinalIgnoreCase))
                    error = result.Status;
            }
            catch (OperationCanceledException)
            {
                if (!_lifetime.IsCancellationRequested && generation == Volatile.Read(ref _buildGeneration))
                    error = "timeout";
            }
            catch (Exception exception)
            {
                AppLog.Info("Runtime Companion build refresh failed: " + exception.Message);
                error = "failed";
            }

            var publish = false;
            lock (_stateGate)
            {
                if (!_disposed && generation == _buildGeneration && ReferenceEquals(_buildRequest, request))
                {
                    _snapshot.BuildLoading = false;
                    var accepted = LeagueRuntimeCompanionSnapshot.MatchesObservedBuild(result, _snapshot.QuickPickState)
                        ? result : null;
                    if (!LeagueRuntimeCompanionSnapshot.SameBuildSelection(_snapshot.Build, accepted))
                        _snapshot.BuildRevision++;
                    _snapshot.Build = accepted;
                    _snapshot.BuildError = result != null && accepted == null ? "context-changed" : error;
                    _snapshot.UpdatedAtUtc = DateTime.UtcNow;
                    _buildRequest = null;
                    publish = true;
                }
            }

            request.Dispose();
            if (publish) PublishSnapshot();
        }

        private string ResolveAramPatchHint(int championId)
        {
            lock (_stateGate)
            {
                var build = _snapshot.Build;
                if (build == null || build.ChampionId != championId ||
                    !string.Equals(build.Mode, "aram", StringComparison.OrdinalIgnoreCase)) return null;
                return build.Version;
            }
        }

        private bool GuideContextMatches(
            int championId,
            LeagueRuntimeCompanionGuideKind kind,
            string expectedPatch)
        {
            lock (_stateGate)
            {
                return _guideChampionId == championId &&
                       _guideKind == kind &&
                       string.Equals(_guideExpectedPatch ?? string.Empty, expectedPatch ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            }
        }

        private void ClearGuideSurface()
        {
            CancelGuideForContextLoss();
            lock (_stateGate)
            {
                _snapshot.GuideLoading = false;
                _snapshot.GuideChampionId = 0;
                _snapshot.Guide = null;
                _snapshot.GuideError = null;
            }
        }

        private void StartGuideRequest(
            int championId,
            LeagueRuntimeCompanionGuideKind kind,
            string expectedPatch)
        {
            CancellationTokenSource previous;
            CancellationTokenSource request;
            int generation;

            lock (_stateGate)
            {
                previous = _guideRequest;
                _guideRequest = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
                _guideRequest.CancelAfter(TimeSpan.FromSeconds(15));
                request = _guideRequest;
                _guideChampionId = championId;
                _guideKind = kind;
                _guideExpectedPatch = expectedPatch;
                generation = ++_guideGeneration;
                _snapshot.GuideLoading = true;
                _snapshot.GuideChampionId = championId;
                _snapshot.Guide = null;
                _snapshot.GuideError = null;
                _snapshot.UpdatedAtUtc = DateTime.UtcNow;
            }

            CancelAndDispose(previous);
            PublishSnapshot();
            _ = LoadGuideAsync(generation, championId, kind, expectedPatch, request);
        }

        private async Task LoadGuideAsync(
            int generation,
            int championId,
            LeagueRuntimeCompanionGuideKind kind,
            string expectedPatch,
            CancellationTokenSource request)
        {
            MayhemChampionResult result = null;
            string error = null;
            try
            {
                result = kind == LeagueRuntimeCompanionGuideKind.AramBalance
                    ? await _guide.QueryAramBalanceForChampionIdAsync(championId, expectedPatch, request.Token).ConfigureAwait(false)
                    : await _guide.QueryForChampionIdAsync(championId, request.Token).ConfigureAwait(false);
                if (result == null)
                    error = MayhemUiCopy.NoData;
                else if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
                    error = result.ErrorMessage;
            }
            catch (OperationCanceledException)
            {
                if (!_lifetime.IsCancellationRequested && generation == Volatile.Read(ref _guideGeneration))
                    error = MayhemUiCopy.TimeoutShort;
            }
            catch (Exception exception)
            {
                AppLog.Info("Runtime Companion automatic guide failed: " + exception.Message);
                error = MayhemUiCopy.Failed;
            }

            var publish = false;
            lock (_stateGate)
            {
                if (!_disposed && generation == _guideGeneration && championId == _guideChampionId &&
                    kind == _guideKind &&
                    string.Equals(_guideExpectedPatch ?? string.Empty, expectedPatch ?? string.Empty, StringComparison.OrdinalIgnoreCase) &&
                    ReferenceEquals(_guideRequest, request))
                {
                    _snapshot.GuideLoading = false;
                    _snapshot.GuideChampionId = championId;
                    _snapshot.Guide = string.IsNullOrWhiteSpace(error) ? result : null;
                    _snapshot.GuideError = error;
                    _snapshot.UpdatedAtUtc = DateTime.UtcNow;
                    _guideRequest = null;
                    publish = true;
                }
            }

            request.Dispose();
            if (publish) PublishSnapshot();
        }

        private void CancelGuideForContextLoss()
        {
            CancellationTokenSource request;
            lock (_stateGate)
            {
                if (_guideRequest == null && _guideChampionId == 0 && _guideKind == LeagueRuntimeCompanionGuideKind.None) return;
                request = _guideRequest;
                _guideRequest = null;
                _guideChampionId = 0;
                _guideKind = LeagueRuntimeCompanionGuideKind.None;
                _guideExpectedPatch = null;
                _guideGeneration++;
            }
            CancelAndDispose(request);
        }

        private void PublishSnapshot()
        {
            var handler = SnapshotChanged;
            if (handler == null || _disposed) return;
            var snapshot = CurrentSnapshot;
            try
            {
                handler(this, new LeagueRuntimeCompanionUpdateEventArgs(snapshot));
            }
            catch (Exception exception)
            {
                AppLog.Info("Runtime Companion snapshot subscriber failed: " + exception.Message);
            }
        }

        private static void CancelAndDispose(CancellationTokenSource request)
        {
            if (request == null) return;
            try { request.Cancel(); }
            catch { }
            request.Dispose();
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(LeagueRuntimeCompanionController));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            SnapshotChanged = null;
            try { _lifetime.Cancel(); }
            catch { }

            CancellationTokenSource guideRequest;
            CancellationTokenSource buildRequest;
            CancellationTokenSource recentRequest;
            CancellationTokenSource compositionRequest;
            CancellationTokenSource rankingRequest;
            lock (_stateGate)
            {
                guideRequest = _guideRequest;
                buildRequest = _buildRequest;
                recentRequest = _recentRequest;
                compositionRequest = _compositionRequest;
                rankingRequest = _benchRankingRequest;
                _benchRankingRequest = null;
                _benchRankingOwner = null;
                _compositionRequest = null;
                _compositionOwner = null;
                _guideRequest = null;
                _buildRequest = null;
                _recentRequest = null;
                _guideGeneration++;
                _buildGeneration++;
                _recentGeneration++;
            }
            CancelAndDispose(guideRequest);
            CancelAndDispose(buildRequest);
            CancelAndDispose(recentRequest);
            CancelAndDispose(compositionRequest);
            CancelAndDispose(rankingRequest);

            // Do not dispose _refreshGate here. A canceled in-flight RefreshAsync still executes its
            // finally block and must be able to Release() safely. It becomes collectible with this
            // controller after pending work exits.
            _lifetime.Dispose();
        }

        internal static void ValidateForSmokeTest()
        {
            LeagueRuntimeCompanionBenchRanking.ValidateForSmokeTest();
            var stable = LeagueRuntimeCompanionSnapshot.PlaceBenchChampions(Array.Empty<int>(), new[] { 1, 2, 3, 4, 5, 6 });
            stable = LeagueRuntimeCompanionSnapshot.PlaceBenchChampions(stable, new[] { 6, 1, 3, 4, 5 });
            if (!stable.SequenceEqual(new[] { 1, 0, 3, 4, 5, 6 }) ||
                !LeagueRuntimeCompanionSnapshot.PlaceBenchChampions(stable, new[] { 9, 6, 3, 1, 4, 5 })
                    .SequenceEqual(new[] { 1, 9, 3, 4, 5, 6 }))
                throw new InvalidOperationException("Bench candidate slots moved during replacement.");
            LeagueChampSelectQuitSmokeTest.Validate();
            if (!LeagueLiveDataService.ParseBenchPayload(System.Text.Encoding.UTF8.GetBytes("{\"showQuitButton\":true}")).ShowQuitButton ||
                LeagueLiveDataService.ParseBenchPayload(System.Text.Encoding.UTF8.GetBytes("{\"showQuitButton\":false}")).ShowQuitButton ||
                LeagueLiveDataService.ParseBenchPayload(System.Text.Encoding.UTF8.GetBytes("{}")).ShowQuitButton)
                throw new InvalidOperationException("Champion Select eligibility projection regressed.");
            if (BuildRefreshInterval < TimeSpan.FromSeconds(2))
                throw new InvalidOperationException("Runtime Companion build refresh became too aggressive.");
            if (LeagueRuntimeCompanionModePolicy.Resolve(true, 450, "ARAM") != LeagueRuntimeCompanionGuideKind.AramBalance)
                throw new InvalidOperationException("Runtime Companion base ARAM routing regressed.");
            if (LeagueRuntimeCompanionModePolicy.Resolve(true, 2400, null) != LeagueRuntimeCompanionGuideKind.Mayhem ||
                LeagueRuntimeCompanionModePolicy.Resolve(true, 3270, "KIWI") != LeagueRuntimeCompanionGuideKind.Mayhem)
                throw new InvalidOperationException("Runtime Companion ARAM Mayhem routing regressed.");
            if (LeagueRuntimeCompanionModePolicy.Resolve(true, 420, "CLASSIC") != LeagueRuntimeCompanionGuideKind.None ||
                LeagueRuntimeCompanionModePolicy.Resolve(false, 3270, "KIWI") != LeagueRuntimeCompanionGuideKind.None)
                throw new InvalidOperationException("Runtime Companion guide routing leaked into an unsupported context.");

            var build = new LeagueBuildAdvisorSnapshot
            {
                Connected = true,
                Activity = Performance.LeagueActivityLevel.ChampSelect,
                ChampionId = 58,
                ChampionName = "Renekton",
                Mode = "ranked",
                Position = "top",
                Version = "16.18",
                Status = "ready",
                Recommendation = new LeagueBuildRecommendation()
            };
            build.Recommendation.Rows.Add(new LeagueBuildAdvisorRow
            {
                Category = "runes",
                Recommendation = "Conqueror",
                Evidence = "pick 60.0%"
            });

            var recent = BuildRecentChampionSmokeProjection();
            if (recent == null || !recent.HasStats || recent.SampleMatches != 20 || recent.ResolvedMatches != 19 ||
                recent.ChampionGames != 3 || recent.Wins != 2 || recent.Losses != 1 ||
                Math.Abs(recent.AverageKills - 6d) > 0.001d ||
                Math.Abs(recent.AverageDeaths - 3d) > 0.001d ||
                Math.Abs(recent.AverageAssists - 8d) > 0.001d)
                throw new InvalidOperationException("Runtime Companion local recent-champion projection is invalid.");

            var emptyPage = new LeaguePlayerMatchPage { RequestedCount = 20 };
            emptyPage.Matches.Add(new LeaguePlayerMatchSummary
            {
                ChampionId = 22, ParticipantResolved = true, Win = true, Kills = 5, Deaths = 2, Assists = 7
            });
            var emptyRecent = LeagueRuntimeCompanionRecentChampionProjection.Project(emptyPage, 58);
            if (emptyRecent == null || !string.Equals(emptyRecent.Status, "empty", StringComparison.Ordinal) ||
                emptyRecent.ChampionGames != 0 || emptyRecent.Wins != 0)
                throw new InvalidOperationException("Runtime Companion zero-use recent sample did not fail closed.");

            LeagueChampSelectTimerSample.ValidateForSmokeTest();
            LeagueChampSelectVoiceReminder.ValidateForSmokeTest();
            var source = new LeagueRuntimeCompanionSnapshot
            {
                SessionAvailable = true,
                BenchEnabled = false,
                LocalChampionId = 58,
                SwapRoute = LeagueBenchSwapRoute.TeamBuilder,
                BenchChampionIds = new List<int> { 266, 55 }.AsReadOnly(),
                TimerPhase = "BAN_PICK",
                TimerMillisecondsLeft = 25000,
                AllyBans = new List<int> { 11, 22 }.AsReadOnly(),
                EnemyBans = new List<int> { 33 }.AsReadOnly(),
                Players = new List<LeagueLivePlayerRow>
                {
                    new LeagueLivePlayerRow { Side = "ally", CellId = 1, IsLocalPlayer = true, GameName = "Me", TagLine = "CN1", ChampionId = 58, Position = "TOP" }
                }.AsReadOnly(),
                RecentChampion = recent,
                Build = build,
                GuideLoading = false,
                GuideChampionId = 0,
                UpdatedAtUtc = DateTime.UtcNow
            };
            var clone = source.Clone();
            if (!clone.SessionAvailable || clone.LocalChampionId != 58 || !clone.HasBuild)
                throw new InvalidOperationException("Runtime Companion snapshot clone lost ranked context fields.");
            if (clone.HasBenchSurface || !clone.AllowsRunes)
                throw new InvalidOperationException("Ranked mode must not reserve the ARAM bench or disable runes.");
            var mayhem = source.Clone();
            mayhem.GuideKind = LeagueRuntimeCompanionGuideKind.Mayhem;
            if (!mayhem.Clone().HasBenchSurface || mayhem.Clone().AllowsRunes)
                throw new InvalidOperationException("Mayhem must reserve the bench before it fills and hide ordinary runes.");
            mayhem.LocalChampionId = 22;
            if (mayhem.HasBuild)
                throw new InvalidOperationException("A previous champion build must not be writable after a swap.");
            if (clone.BenchChampionIds == null || clone.BenchChampionIds.Count != 2 || clone.BenchChampionIds[0] != 266)
                throw new InvalidOperationException("Runtime Companion snapshot clone lost Bench order.");
            if (clone.TimerMillisecondsLeft != 25000 || clone.AllyBans.Count != 2 || clone.EnemyBans.Count != 1 ||
                clone.Players.Count != 1 || clone.Players[0].AccountName != "Me#CN1")
                throw new InvalidOperationException("Runtime Companion snapshot clone lost projected draft context.");
            if (ReferenceEquals(clone.Players[0], source.Players[0]))
                throw new InvalidOperationException("Runtime Companion draft players were not defensively cloned.");
            if (clone.RecentChampion == null || clone.RecentChampion.ChampionGames != 3 ||
                ReferenceEquals(clone.RecentChampion, source.RecentChampion))
                throw new InvalidOperationException("Runtime Companion recent champion context was not defensively cloned.");
            if (clone.Build == source.Build || clone.Build.Recommendation == source.Build.Recommendation)
                throw new InvalidOperationException("Runtime Companion build snapshot was not defensively cloned.");
            if (clone.Build.Recommendation.Rows.Count != 1 || clone.Build.Recommendation.Rows[0].Category != "runes")
                throw new InvalidOperationException("Runtime Companion build rows were not cloned.");

            var fullPlan = CreateSmokePlan();
            TrimPlanForTarget(fullPlan, LeagueRuntimeCompanionApplyTarget.Runes);
            if (!fullPlan.HasRunes || fullPlan.HasSpells)
                throw new InvalidOperationException("Runtime Companion rune-only plan trimming is unsafe.");

            fullPlan = CreateSmokePlan();
            fullPlan.PresetPerkIds.Add(8005);
            TrimPlanForTarget(fullPlan, LeagueRuntimeCompanionApplyTarget.SummonerSpells);
            if (fullPlan.HasRunes || !fullPlan.HasSpells || fullPlan.PresetPerkIds.Count != 0)
                throw new InvalidOperationException("Runtime Companion spell-only plan trimming is unsafe.");
        }

        private static LeagueRuntimeCompanionRecentChampion BuildRecentChampionSmokeProjection()
        {
            var page = new LeaguePlayerMatchPage { RequestedCount = 20 };
            page.Matches.Add(new LeaguePlayerMatchSummary { ChampionId = 58, ParticipantResolved = true, Win = true, Kills = 6, Deaths = 2, Assists = 8 });
            page.Matches.Add(new LeaguePlayerMatchSummary { ChampionId = 58, ParticipantResolved = true, Win = false, Kills = 3, Deaths = 5, Assists = 6 });
            page.Matches.Add(new LeaguePlayerMatchSummary { ChampionId = 58, ParticipantResolved = true, Win = true, Kills = 9, Deaths = 2, Assists = 10 });
            page.Matches.Add(new LeaguePlayerMatchSummary { ChampionId = 58, ParticipantResolved = false, Win = true, Kills = 99, Deaths = 0, Assists = 99 });
            for (var index = page.Matches.Count; index < 20; index++)
            {
                page.Matches.Add(new LeaguePlayerMatchSummary
                {
                    ChampionId = 22,
                    ParticipantResolved = true,
                    Win = (index % 2) == 0,
                    Kills = 4,
                    Deaths = 4,
                    Assists = 4
                });
            }
            return LeagueRuntimeCompanionRecentChampionProjection.Project(page, 58);
        }

        private static LeagueBuildApplyPlan CreateSmokePlan()
        {
            var plan = new LeagueBuildApplyPlan
            {
                ChampionId = 58,
                QueueId = 420,
                PrimaryStyleId = 8000,
                SecondaryStyleId = 8100,
                Spell1Id = 4,
                Spell2Id = 12,
                RunePreview = "runes",
                SpellPreview = "spells"
            };
            plan.PrimaryRuneIds.Add(8005);
            plan.SecondaryRuneIds.Add(8139);
            plan.StatModIds.Add(5008);
            return plan;
        }
    }
}
