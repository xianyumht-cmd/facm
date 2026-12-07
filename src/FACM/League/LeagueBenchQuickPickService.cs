using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Threading;
using System.Threading.Tasks;
using FACM.Performance;

namespace FACM.League
{
    internal enum LeagueBenchSwapStatus
    {
        Success,
        SessionUnavailable,
        BenchDisabled,
        TargetUnavailable,
        WriteRejected,
        VerificationFailed
    }

    internal sealed class LeagueBenchSwapResult
    {
        public LeagueBenchSwapStatus Status { get; set; }
        public int ChampionId { get; set; }
        public int StatusCode { get; set; }
        public long ElapsedMilliseconds { get; set; }

        public bool Success
        {
            get { return Status == LeagueBenchSwapStatus.Success; }
        }
    }

    internal static class LeagueBenchQuickPickPolling
    {
        public static TimeSpan ResolveDelay(bool benchActive, LeagueActivityLevel activity, bool minimized)
        {
            if (minimized) return TimeSpan.FromSeconds(1);
            if (activity == LeagueActivityLevel.InGame) return TimeSpan.FromSeconds(5);
            return benchActive ? TimeSpan.FromMilliseconds(100) : TimeSpan.FromMilliseconds(750);
        }
    }

    /// <summary>
    /// Manual-only quick bench swap transaction. The button itself represents the latest observed
    /// bench state, so a click goes straight to the one allowed POST instead of spending a race-
    /// sensitive round trip on a pre-read. Success is still proven by bounded read-back and the POST
    /// is never retried automatically.
    /// </summary>
    internal sealed class LeagueTeamBoostQuote
    {
        internal int Price, Balance;
        internal bool Unlocked;

        internal static LeagueTeamBoostQuote Parse(byte[] boost, byte[] wallet)
        {
            var team = Read(boost);
            if (team == null || !team.TryGetValue("unlocked", out var unlocked) || !(unlocked is bool isUnlocked))
                return null;
            if (isUnlocked) return new LeagueTeamBoostQuote { Unlocked = true };
            var funds = Read(wallet);
            if (!team.TryGetValue("price", out var price) || !(price is int cost) || cost <= 0 ||
                funds == null || !funds.TryGetValue("RP", out var rp) || !(rp is int balance) || balance < 0)
                return null;
            return new LeagueTeamBoostQuote { Price = cost, Balance = balance };
        }

        private static Dictionary<string, object> Read(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 16384) return null;
            try
            {
                return new JavaScriptSerializer { MaxJsonLength = 16384, RecursionLimit = 12 }
                    .DeserializeObject(new UTF8Encoding(false, true).GetString(bytes)) as Dictionary<string, object>;
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }
    }

    internal sealed class LeagueBenchQuickPickService
    {
        private readonly LeagueLiveDataService _live;
        private readonly ILeagueBenchSwapWriteApi _writer;
        private readonly ILeagueChampSelectActionWriteApi _actionWriter;
        private LeagueBenchQuickPickState _latest;
        private LeagueBenchQuickPickState _lastReroll;
        private LeagueBenchQuickPickState _lastSwapDraft;
        private readonly System.Collections.Generic.HashSet<string> _handledSwaps =
            new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<LeagueDraftSwapKind, int> _resolvedSwapIds =
            new Dictionary<LeagueDraftSwapKind, int>();
        private long _swapMenuEpoch;
        internal bool SupportsDraftSwaps { get { return _writer is ILeagueDraftSwapWriteApi; } }
        internal bool SupportsReroll { get { return _writer is ILeagueAramRerollWriteApi; } }
        private readonly LeagueDraftSwapArbiter _arbiter;
        private SemaphoreSlim _swapGate => _arbiter.Gate;

        public LeagueBenchQuickPickService(LeagueLiveDataService live, ILeagueBenchSwapWriteApi writer,
            ILeagueChampSelectActionWriteApi actionWriter = null)
        {
            _live = live ?? throw new ArgumentNullException(nameof(live));
            _writer = writer ?? throw new ArgumentNullException(nameof(writer));
            _arbiter = LeagueDraftSwapArbiter.For(_writer);
            _actionWriter = actionWriter;
        }

        public async Task<LeagueBenchQuickPickState> RefreshAsync(CancellationToken cancellationToken)
        {
            try
            {
                var state = await _live.RefreshBenchAsync(cancellationToken, true).ConfigureAwait(false);
                Volatile.Write(ref _latest, state);
                return state;
            }
            catch
            {
                Volatile.Write(ref _latest, null);
                throw;
            }
        }

        // The UI supplies the observed draft and operation kind, never an arbitrary LCU action ID.
        // Initial card selection must re-read the active action and allowed choices. The fast bench
        // path keeps its single POST when the latest observation is still current.
        internal async Task<LeagueBenchSwapResult> TryChooseAsync(int championId, LeagueBenchQuickPickState expected,
            CancellationToken cancellationToken)
        {
            await _swapGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            var stopwatch = Stopwatch.StartNew();
            try
            {
                var state = Volatile.Read(ref _latest);
                if (expected == null || !expected.CanChoose(championId) || !expected.SameDraft(state))
                    return Result(LeagueBenchSwapStatus.TargetUnavailable, championId, 0, stopwatch);
                if (expected.IsInitialCardSelection || DateTime.UtcNow - state.ObservedAtUtc > TimeSpan.FromMilliseconds(750))
                {
                    state = await _live.RefreshBenchAsync(cancellationToken, true, true).ConfigureAwait(false);
                    Volatile.Write(ref _latest, state);
                }
                if (!expected.SameDraft(state) || !_live.IsQuickPickClientCurrent(state) ||
                    expected.IsInitialCardSelection != state.IsInitialCardSelection ||
                    !string.Equals(expected.TimerPhase, state.TimerPhase, StringComparison.Ordinal) ||
                    expected.LocalChampionId != state.LocalChampionId ||
                    expected.SwapRoute != state.SwapRoute ||
                    expected.LocalPickActionId != state.LocalPickActionId || !state.CanChoose(championId) || !state.HasDraftMutationTime)
                    return Result(LeagueBenchSwapStatus.TargetUnavailable, championId, 0, stopwatch);

                // Consume the observation even if the writer throws or is canceled.
                Volatile.Write(ref _latest, null);
                try
                {
                    LeagueClientWriteResponse response;
                    if (state.IsInitialCardSelection)
                    {
                        if (_actionWriter == null || !state.LocalPickActionId.HasValue)
                            return Result(LeagueBenchSwapStatus.BenchDisabled, championId, 0, stopwatch);
                        _arbiter.MarkManualMutation();
                        var scopedAction = _actionWriter as ILeagueScopedChampSelectActionWriteApi;
                        response = state.ClientSession == null
                            ? await _actionWriter.TryApplyAsync("pick", state.LocalPickActionId.Value,
                                championId, true, cancellationToken).ConfigureAwait(false)
                            : scopedAction == null ? null
                                : await scopedAction.TryApplyAsync("pick", state.LocalPickActionId.Value,
                                    championId, true, state.ClientSession, cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        _arbiter.MarkManualMutation();
                        var scopedBench = _writer as ILeagueScopedBenchSwapWriteApi;
                        response = state.ClientSession == null
                            ? await _writer.TrySwapAsync(championId, state.SwapRoute, cancellationToken).ConfigureAwait(false)
                            : scopedBench == null ? null
                                : await scopedBench.TrySwapAsync(championId, state.SwapRoute, state.ClientSession,
                                    cancellationToken).ConfigureAwait(false);
                    }
                    return await VerifyResponseAsync(response, championId, stopwatch, cancellationToken, state).ConfigureAwait(false);
                }
                finally { Volatile.Write(ref _latest, null); }
            }
            finally { stopwatch.Stop(); _swapGate.Release(); }
        }

        internal async Task<LeagueTeamBoostQuote> ReadTeamBoostQuoteAsync(LeagueBenchQuickPickState expected,
            CancellationToken token)
        {
            if (expected?.CanReadTeamBoost != true) return null;
            using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                budget.CancelAfter(TimeSpan.FromSeconds(3));
                try
                {
                    var fresh = await _live.RefreshBenchAsync(budget.Token).ConfigureAwait(false);
                    if (fresh?.CanReadTeamBoost != true || !expected.SameDraft(fresh)) return null;
                    var boost = await _live.ReadTeamBoostAsync(fresh, budget.Token).ConfigureAwait(false);
                    var result = LeagueTeamBoostQuote.Parse(boost, null);
                    if (result?.Unlocked != true && boost != null)
                        result = LeagueTeamBoostQuote.Parse(boost,
                            await _live.ReadTeamBoostWalletAsync(fresh, budget.Token).ConfigureAwait(false));
                    if (result == null) return null;
                    var latest = await _live.RefreshBenchAsync(budget.Token).ConfigureAwait(false);
                    return latest?.CanReadTeamBoost == true && fresh.SameDraft(latest) &&
                        _live.IsQuickPickClientCurrent(latest) && !budget.IsCancellationRequested ? result : null;
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
            }
        }

        internal static int SelectMasteryBenchTarget(byte[] bytes, LeagueBenchQuickPickState state)
        {
            if (state == null || state.IsSubsetPhase || !state.BenchEnabled) return 0;
            var scores = ParseMasteryScores(bytes);
            return scores == null ? 0 : state.ChampionIds.Where(id => state.CanChoose(id) && scores.ContainsKey(id))
                .OrderByDescending(id => scores[id]).ThenBy(id => id).FirstOrDefault();
        }

        internal static Dictionary<int, long> ParseMasteryScores(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 2 * 1024 * 1024) return null;
            try
            {
                var rows = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }
                    .DeserializeObject(new UTF8Encoding(false, true).GetString(bytes)) as object[];
                if (rows == null) return null;
                var scores = new Dictionary<int, long>();
                foreach (var row in rows)
                {
                    var item = row as Dictionary<string, object>;
                    object champion, points;
                    if (item == null || !item.TryGetValue("championId", out champion) || !(champion is int) ||
                        (int)champion <= 0 || !item.TryGetValue("championPoints", out points)) return null;
                    long score;
                    if (points is int) score = (int)points;
                    else if (points is long) score = (long)points;
                    else return null;
                    if (score < 0 || scores.ContainsKey((int)champion)) return null;
                    scores.Add((int)champion, score);
                }
                return scores;
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        internal async Task<LeagueBenchSwapResult> TryChooseMasteryAsync(LeagueBenchQuickPickState expected, CancellationToken token)
        {
            var watch = Stopwatch.StartNew();
            if (expected == null || expected.ClientSession == null || expected.IsSubsetPhase ||
                !expected.ChampionIds.Any(expected.CanChoose))
                return Result(LeagueBenchSwapStatus.TargetUnavailable, 0, 0, watch);

            var initial = await RefreshAsync(token).ConfigureAwait(false);
            if (!expected.SameDraft(initial) || initial.LocalChampionId != expected.LocalChampionId ||
                !_live.IsQuickPickClientCurrent(initial))
                return Result(LeagueBenchSwapStatus.TargetUnavailable, 0, 0, watch);
            var mastery = await _live.ReadLocalMasteryAsync(initial, token).ConfigureAwait(false);
            var fresh = await RefreshAsync(token).ConfigureAwait(false);
            if (!initial.SameDraft(fresh) || fresh.LocalChampionId != initial.LocalChampionId ||
                !_live.IsQuickPickClientCurrent(fresh) || fresh.IsSubsetPhase)
                return Result(LeagueBenchSwapStatus.TargetUnavailable, 0, 0, watch);
            var target = SelectMasteryBenchTarget(mastery, fresh);
            if (target <= 0) return Result(LeagueBenchSwapStatus.TargetUnavailable, 0, 0, watch);
            return await TryChooseAsync(target, fresh, token).ConfigureAwait(false);
        }

        internal async Task<LeagueBenchSwapResult> TryRerollAsync(LeagueBenchQuickPickState expected, CancellationToken token)
        {
            await _swapGate.WaitAsync(token).ConfigureAwait(false);
            var watch = Stopwatch.StartNew();
            try
            {
                var reroll = _writer as ILeagueAramRerollWriteApi;
                if (reroll == null || expected == null || !expected.CanReroll || expected.ClientSession == null)
                    return Result(LeagueBenchSwapStatus.TargetUnavailable, 0, 0, watch);
                var current = await _live.RefreshBenchAsync(token).ConfigureAwait(false);
                if (!expected.SameDraft(current) || !_live.IsQuickPickClientCurrent(current) || !current.CanReroll ||
                    current.LocalChampionId != expected.LocalChampionId ||
                    current.RerollsRemaining != expected.RerollsRemaining)
                    return Result(LeagueBenchSwapStatus.TargetUnavailable, 0, 0, watch);
                if (_lastReroll != null && _lastReroll.SameDraft(current) &&
                    _lastReroll.RerollsRemaining == current.RerollsRemaining)
                    return Result(LeagueBenchSwapStatus.VerificationFailed, 0, 0, watch);

                // One explicit click, one scoped bodyless POST; a lost response is not safe to repeat.
                if (!current.HasDraftMutationTime) return Result(LeagueBenchSwapStatus.TargetUnavailable, 0, 0, watch);
                _lastReroll = current;
                Volatile.Write(ref _latest, null);
                _arbiter.MarkManualMutation();
                var response = await reroll.TryRerollAsync(current.ClientSession, token).ConfigureAwait(false);
                if (response != null && !response.IsSuccessStatusCode && response.StatusCode < 500)
                {
                    _lastReroll = null;
                    return Result(LeagueBenchSwapStatus.WriteRejected, 0, response.StatusCode, watch);
                }
                for (var i = 0; i < 3; i++)
                {
                    await Task.Delay(60 * (i + 1), token).ConfigureAwait(false);
                    var after = await _live.RefreshBenchAsync(token).ConfigureAwait(false);
                    if (!current.SameDraft(after) || !_live.IsQuickPickClientCurrent(after)) break;
                    if (after.RerollsRemaining.HasValue && after.RerollsRemaining.Value == current.RerollsRemaining.Value - 1 &&
                        after.LocalChampionId > 0 && after.LocalChampionId != current.LocalChampionId)
                        return Result(LeagueBenchSwapStatus.Success, after.LocalChampionId, response == null ? 0 : response.StatusCode, watch);
                }
                return Result(LeagueBenchSwapStatus.VerificationFailed, 0, response == null ? 0 : response.StatusCode, watch);
            }
            finally { watch.Stop(); _swapGate.Release(); }
        }

        private static bool CanHandleDraftSwap(LeagueBenchQuickPickState state)
        {
            return state != null && state.SessionAvailable && state.ClientSession != null &&
                (state.GameId > 0 || !string.IsNullOrEmpty(state.SelectionId)) &&
                (string.Equals(state.TimerPhase, "PLANNING", StringComparison.Ordinal) ||
                 string.Equals(state.TimerPhase, "BAN_PICK", StringComparison.Ordinal) ||
                 string.Equals(state.TimerPhase, "FINALIZATION", StringComparison.Ordinal));
        }

        private const int MaxHandledSwapsPerDraft = 128;

        private bool RefreshSwapFence(LeagueBenchQuickPickState state)
        {
            if (_lastSwapDraft == null)
            {
                _lastSwapDraft = state;
                return true;
            }
            if (_lastSwapDraft.SameDraft(state)) return true;
            // An incomplete compatibility read is not evidence of a new draft.
            if (!LeagueEncounterReplayService.SessionMatches(_lastSwapDraft.ClientSession, state.ClientSession) ||
                (_lastSwapDraft.GameId > 0 && state.GameId > 0 && _lastSwapDraft.GameId != state.GameId) ||
                (!string.IsNullOrEmpty(_lastSwapDraft.SelectionId) && !string.IsNullOrEmpty(state.SelectionId) &&
                 !string.Equals(_lastSwapDraft.SelectionId, state.SelectionId, StringComparison.Ordinal)))
            {
                _handledSwaps.Clear();
                _resolvedSwapIds.Clear();
                _lastSwapDraft = state;
                return true;
            }
            return false;
        }

        private static bool SameSwapContext(LeagueBenchQuickPickState before, LeagueBenchQuickPickState after)
        {
            return CanHandleDraftSwap(before) && before.SameDraft(after) && CanHandleDraftSwap(after) &&
                before.LocalChampionId == after.LocalChampionId &&
                string.Equals(before.TimerPhase, after.TimerPhase, StringComparison.Ordinal);
        }

        private static string SwapKey(LeagueDraftSwapObservation item, LeagueDraftSwapAction action)
        {
            // Clearing a resolved transaction is independent of answering it. Neither
            // operation authorizes repeating an uncertain write.
            return item.Kind + ":" + item.Id + (action == LeagueDraftSwapAction.Clear ? ":clear" :
                action == LeagueDraftSwapAction.Request ? ":request" : ":answer");
        }

        private void RetireResolvedSwap(LeagueDraftSwapKind kind, int id)
        {
            var prefix = kind + ":" + id;
            _handledSwaps.Remove(prefix + ":request");
            _handledSwaps.Remove(prefix + ":answer");
            _handledSwaps.Remove(prefix + ":clear");
            _resolvedSwapIds.Remove(kind);
        }

        private static readonly LeagueDraftSwapKind[] SwapKinds =
            { LeagueDraftSwapKind.Champion, LeagueDraftSwapKind.Position, LeagueDraftSwapKind.PickOrder };

        private static bool CanPropose(LeagueBenchQuickPickState state)
        {
            if (!CanHandleDraftSwap(state) || state.TimerSample == null) return false;
            var remaining = state.TimerSample.RemainingAt(Stopwatch.GetTimestamp());
            return remaining.HasValue && remaining.Value > (state.TimerPhase == "PLANNING" ? 0 : 5000);
        }

        private static LeagueLivePlayerRow[] SwapRoster(LeagueBenchQuickPickState state)
        {
            if (state == null || !state.DraftSwapLocalCellKnown) return null;
            var allies = state.Players.Where(row => row.Side == "ally").ToArray();
            if (allies.Length < 2 || allies.Length > LeagueDraftSwapSlot.SlotCount ||
                allies.Count(row => row.IsLocalPlayer) != 1 ||
                !allies.Any(row => row.IsLocalPlayer && row.CellId == state.LocalPlayerCellId) ||
                allies.Any(row => !row.DraftSwapCellKnown || row.CellId < 0 || row.CellId >= LeagueDraftSwapSlot.SlotCount)) return null;
            var knownCells = state.Players.Where(row => row.DraftSwapCellKnown).Select(row => row.CellId).ToArray();
            if (knownCells.Distinct().Count() != knownCells.Length) return null;
            var aliases = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in state.Players)
                foreach (var alias in LeagueDraftSwapSlot.Aliases(row))
                    if (!aliases.Add(alias)) return null;
            return allies;
        }

        private async Task<LeagueDraftSwapObservation[]> ReadProposalChoicesAsync(LeagueBenchQuickPickState state,
            int? targetCell, CancellationToken token)
        {
            if (!CanPropose(state)) return Array.Empty<LeagueDraftSwapObservation>();
            var roster = SwapRoster(state);
            if (roster == null) return Array.Empty<LeagueDraftSwapObservation>();
            var self = roster.Single(row => row.IsLocalPlayer);
            var local = LeagueDraftSwapSlot.Parse(await _live.ReadDraftSwapSlotAsync(self.CellId, state, token)
                .ConfigureAwait(false), self);
            if (local == null) return Array.Empty<LeagueDraftSwapObservation>();
            var result = new List<LeagueDraftSwapObservation>();
            foreach (var target in roster.Where(row => !row.IsLocalPlayer && (!targetCell.HasValue || row.CellId == targetCell.Value)))
            {
                if (LeagueDraftSwapSlot.Identity(target) == null) continue;
                var slot = LeagueDraftSwapSlot.Parse(await _live.ReadDraftSwapSlotAsync(target.CellId, state, token)
                    .ConfigureAwait(false), target);
                if (slot != null) result.AddRange(slot.Choices(local, target, state.TimerPhase));
            }
            return result.GroupBy(item => SwapKey(item, LeagueDraftSwapAction.Request))
                .Where(group => group.Count() == 1 && !_handledSwaps.Contains(group.Key)).Select(group => group.Single()).ToArray();
        }

        private static bool ProposalStillCurrent(LeagueDraftSwapObservation request, LeagueBenchQuickPickState state)
        {
            var roster = SwapRoster(state);
            return CanPropose(state) && roster != null &&
                request.MatchesTarget(roster.SingleOrDefault(row => !row.IsLocalPlayer && row.CellId == request.TargetCellId));
        }

        private async Task<bool> AllSwapsEmptyAsync(LeagueBenchQuickPickState state, CancellationToken token)
        {
            foreach (var kind in SwapKinds)
                if (!LeagueDraftSwapObservation.IsExplicitlyEmpty(
                    await _live.ReadDraftSwapAsync(kind, state, token).ConfigureAwait(false))) return false;
            return _live.IsQuickPickClientCurrent(state);
        }

        internal async Task<LeagueDraftSwapObservation[]> ReadDraftSwapsAsync(LeagueBenchQuickPickState expected, CancellationToken token)
        {
            await _swapGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var epoch = ++_swapMenuEpoch;
                if (!SupportsDraftSwaps || !CanHandleDraftSwap(expected)) return Array.Empty<LeagueDraftSwapObservation>();
                var fresh = await _live.RefreshBenchAsync(token).ConfigureAwait(false);
                if (!SameSwapContext(expected, fresh) || !_live.IsQuickPickClientCurrent(fresh) ||
                    !RefreshSwapFence(fresh) || _handledSwaps.Count >= MaxHandledSwapsPerDraft)
                    return Array.Empty<LeagueDraftSwapObservation>();
                var items = new System.Collections.Generic.List<LeagueDraftSwapObservation>();
                var allEmpty = true;
                var emptyKinds = new List<LeagueDraftSwapKind>();
                var resolved = new List<LeagueDraftSwapObservation>();
                foreach (var kind in SwapKinds)
                {
                    var bytes = await _live.ReadDraftSwapAsync(kind, fresh, token).ConfigureAwait(false);
                    var empty = LeagueDraftSwapObservation.IsExplicitlyEmpty(bytes);
                    allEmpty &= empty;
                    var item = LeagueDraftSwapObservation.Parse(bytes, kind);
                    // Defer state retirement until the enclosing draft has been rechecked.
                    if (empty) emptyKinds.Add(kind);
                    if (item != null && item.CanClear) resolved.Add(item);
                    if (item != null &&
                        ((item.CanAnswer || item.CanCancel) &&
                         !_handledSwaps.Contains(SwapKey(item, LeagueDraftSwapAction.Cancel)) ||
                         item.CanClear && !_handledSwaps.Contains(SwapKey(item, LeagueDraftSwapAction.Clear))))
                        items.Add(item);
                }
                // Terminal -> explicit empty is the only rearm signal for reused IDs.
                var observed = await _live.RefreshBenchAsync(token).ConfigureAwait(false);
                if (!SameSwapContext(fresh, observed) || !_live.IsQuickPickClientCurrent(observed))
                    return Array.Empty<LeagueDraftSwapObservation>();
                foreach (var kind in emptyKinds)
                {
                    int id;
                    if (_resolvedSwapIds.TryGetValue(kind, out id)) RetireResolvedSwap(kind, id);
                    if (kind == LeagueDraftSwapKind.Champion) _arbiter.ObserveEmpty(observed);
                }
                foreach (var item in resolved)
                {
                    _resolvedSwapIds[item.Kind] = item.Id;
                    if (item.Kind == LeagueDraftSwapKind.Champion) _arbiter.ObserveResolved(observed, item.Id);
                }
                if (allEmpty && CanPropose(observed))
                {
                    using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
                    {
                        budget.CancelAfter(TimeSpan.FromSeconds(8));
                        try
                        {
                            items.AddRange(await ReadProposalChoicesAsync(observed, null, budget.Token).ConfigureAwait(false));
                            if (items.Any(item => item.IsProposal) &&
                                !await AllSwapsEmptyAsync(observed, budget.Token).ConfigureAwait(false))
                                items.RemoveAll(item => item.IsProposal);
                        }
                        catch (OperationCanceledException) when (!token.IsCancellationRequested)
                        {
                            items.RemoveAll(item => item.IsProposal);
                        }
                    }
                }
                // Discard a menu whose enclosing draft changed during the reads.
                var after = allEmpty && items.Any(item => item.IsProposal)
                    ? await _live.RefreshBenchAsync(token).ConfigureAwait(false) : observed;
                if (!SameSwapContext(fresh, after) || !_live.IsQuickPickClientCurrent(after))
                    return Array.Empty<LeagueDraftSwapObservation>();
                var available = items.Where(item => !item.IsProposal || ProposalStillCurrent(item, after)).ToArray();
                foreach (var item in available) item.MenuEpoch = epoch;
                return available;
            }
            finally { _swapGate.Release(); }
        }

        internal async Task<LeagueBenchSwapResult> TryHandleDraftSwapAsync(LeagueBenchQuickPickState expected,
            LeagueDraftSwapObservation request, LeagueDraftSwapAction action, CancellationToken token)
        {
            await _swapGate.WaitAsync(token).ConfigureAwait(false);
            var watch = Stopwatch.StartNew();
            try
            {
                var writer = _writer as ILeagueDraftSwapWriteApi;
                if (writer == null || !CanHandleDraftSwap(expected) || request == null ||
                    request.MenuEpoch <= 0 || request.MenuEpoch != _swapMenuEpoch || !request.Allows(action))
                    return Result(LeagueBenchSwapStatus.TargetUnavailable, 0, 0, watch);
                var fresh = await _live.RefreshBenchAsync(token).ConfigureAwait(false);
                if (!SameSwapContext(expected, fresh) || !_live.IsQuickPickClientCurrent(fresh) ||
                    !RefreshSwapFence(fresh))
                    return Result(LeagueBenchSwapStatus.TargetUnavailable, 0, 0, watch);
                var key = SwapKey(request, action);
                if (_handledSwaps.Count >= MaxHandledSwapsPerDraft || _handledSwaps.Contains(key))
                    return Result(LeagueBenchSwapStatus.VerificationFailed, 0, 0, watch);
                LeagueDraftSwapObservation current;
                if (action == LeagueDraftSwapAction.Request)
                {
                    if (!ProposalStillCurrent(request, fresh) || !await AllSwapsEmptyAsync(fresh, token).ConfigureAwait(false))
                        return Result(LeagueBenchSwapStatus.TargetUnavailable, 0, 0, watch);
                    // Refresh after checking all three ongoing resources; then re-observe
                    // the source-provided target eligibility immediately before writing.
                    var proposalDraft = await _live.RefreshBenchAsync(token).ConfigureAwait(false);
                    if (!SameSwapContext(fresh, proposalDraft) || !ProposalStillCurrent(request, proposalDraft))
                        return Result(LeagueBenchSwapStatus.TargetUnavailable, 0, 0, watch);
                    var candidates = await ReadProposalChoicesAsync(proposalDraft, request.TargetCellId, token).ConfigureAwait(false);
                    current = candidates.SingleOrDefault(request.SameRequest);
                    if (current == null || !await AllSwapsEmptyAsync(proposalDraft, token).ConfigureAwait(false))
                        return Result(LeagueBenchSwapStatus.TargetUnavailable, 0, 0, watch);
                }
                else
                    current = LeagueDraftSwapObservation.Parse(
                        await _live.ReadDraftSwapAsync(request.Kind, fresh, token).ConfigureAwait(false), request.Kind);
                if (!request.SameRequest(current) || !current.Allows(action) || !_live.IsQuickPickClientCurrent(fresh))
                    return Result(LeagueBenchSwapStatus.TargetUnavailable, 0, 0, watch);
                // Owner identity alone cannot distinguish consecutive selections.
                var beforeWrite = await _live.RefreshBenchAsync(token).ConfigureAwait(false);
                if (!SameSwapContext(fresh, beforeWrite) || !_live.IsQuickPickClientCurrent(beforeWrite) ||
                    action == LeagueDraftSwapAction.Request && !ProposalStillCurrent(request, beforeWrite))
                    return Result(LeagueBenchSwapStatus.TargetUnavailable, 0, 0, watch);
                if (action != LeagueDraftSwapAction.Clear && !beforeWrite.HasDraftMutationTime)
                    return Result(LeagueBenchSwapStatus.TargetUnavailable, 0, 0, watch);
                if (current.Kind == LeagueDraftSwapKind.Champion &&
                    (action == LeagueDraftSwapAction.Accept || action == LeagueDraftSwapAction.Decline) &&
                    !_arbiter.TryClaimAnswer(beforeWrite, current.Id, this, false))
                    return Result(LeagueBenchSwapStatus.VerificationFailed, 0, 0, watch);
                _handledSwaps.Add(key);
                _arbiter.MarkManualMutation();
                var response = await writer.TryHandleSwapAsync(current.Kind, current.Id, action,
                    beforeWrite.ClientSession, token).ConfigureAwait(false);
                if (response != null && !response.IsSuccessStatusCode && response.StatusCode < 500)
                    return Result(LeagueBenchSwapStatus.WriteRejected, 0, response.StatusCode, watch);
                for (var i = 0; i < 3; i++)
                {
                    await Task.Delay(60 * (i + 1), token).ConfigureAwait(false);
                    var after = await _live.RefreshBenchAsync(token).ConfigureAwait(false);
                    if (!fresh.SameDraft(after) || !_live.IsQuickPickClientCurrent(after)) break;
                    var bytes = await _live.ReadDraftSwapAsync(current.Kind, after, token).ConfigureAwait(false);
                    if (action == LeagueDraftSwapAction.Request
                        ? !current.ConfirmsProposal(bytes, fresh.LocalPlayerCellId)
                        : !LeagueDraftSwapObservation.Confirms(bytes, current.Kind, current.Id, action)) continue;
                    // The terminal state and champion readback must belong to the same draft.
                    var confirmed = await _live.RefreshBenchAsync(token).ConfigureAwait(false);
                    if (!fresh.SameDraft(confirmed) || !_live.IsQuickPickClientCurrent(confirmed)) break;
                    if (action == LeagueDraftSwapAction.Request)
                    {
                        var roster = SwapRoster(confirmed);
                        if (roster == null || !current.MatchesTarget(roster.SingleOrDefault(row =>
                            !row.IsLocalPlayer && row.CellId == current.TargetCellId))) break;
                    }
                    if (action != LeagueDraftSwapAction.Accept || current.Kind != LeagueDraftSwapKind.Champion ||
                        current.RequestedChampionId > 0 && confirmed.LocalChampionId == current.RequestedChampionId)
                    {
                        if (action == LeagueDraftSwapAction.Clear)
                        {
                            RetireResolvedSwap(current.Kind, current.Id);
                            if (current.Kind == LeagueDraftSwapKind.Champion)
                            {
                                _arbiter.ObserveResolved(confirmed, current.Id);
                                _arbiter.ObserveEmpty(confirmed);
                            }
                            ++_swapMenuEpoch;
                        }
                        else if (action != LeagueDraftSwapAction.Request)
                        {
                            _resolvedSwapIds[current.Kind] = current.Id;
                            if (current.Kind == LeagueDraftSwapKind.Champion) _arbiter.ObserveResolved(confirmed, current.Id);
                        }
                        return Result(LeagueBenchSwapStatus.Success, confirmed.LocalChampionId, response == null ? 0 : response.StatusCode, watch);
                    }
                }
                return Result(LeagueBenchSwapStatus.VerificationFailed, 0, response == null ? 0 : response.StatusCode, watch);
            }
            finally { watch.Stop(); _swapGate.Release(); }
        }

        public Task<byte[]> LoadChampionIconAsync(int championId, CancellationToken cancellationToken)
        {
            return _live.LoadChampionIconAsync(championId, cancellationToken);
        }

        public Task<LeagueBenchSwapResult> TrySwapAsync(int championId, CancellationToken cancellationToken)
        {
            return TrySwapAsync(championId, _live.LastBenchSwapRouteForQuickPick, cancellationToken);
        }

        internal async Task<LeagueBenchSwapResult> TrySwapAsync(
            int championId,
            LeagueBenchSwapRoute route,
            CancellationToken cancellationToken)
        {
            if (championId <= 0) throw new ArgumentOutOfRangeException(nameof(championId));

            await _swapGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            var stopwatch = Stopwatch.StartNew();
            try
            {
                _arbiter.MarkManualMutation();
                var response = await _writer.TrySwapAsync(championId, route, cancellationToken).ConfigureAwait(false);
                return await VerifyResponseAsync(response, championId, stopwatch, cancellationToken, null).ConfigureAwait(false);
            }
            finally
            {
                stopwatch.Stop();
                _swapGate.Release();
            }
        }

        private async Task<LeagueBenchSwapResult> VerifyResponseAsync(LeagueClientWriteResponse response,
            int championId, Stopwatch stopwatch, CancellationToken cancellationToken, LeagueBenchQuickPickState expected)
        {
            if (response == null)
                return Result(LeagueBenchSwapStatus.SessionUnavailable, championId, 0, stopwatch);
            if (!response.IsSuccessStatusCode)
            {
                var status = response.StatusCode == 404 || response.StatusCode == 409
                    ? LeagueBenchSwapStatus.TargetUnavailable
                    : LeagueBenchSwapStatus.WriteRejected;
                return Result(status, championId, response.StatusCode, stopwatch);
            }

            // LCU can acknowledge before the Champ Select model settles. Verification is read-
            // only and bounded; a single click still produces exactly one POST.
            var settled = await VerifyChampionAsync(championId, TimeSpan.FromMilliseconds(35), cancellationToken, expected).ConfigureAwait(false);
            if (!settled)
                settled = await VerifyChampionAsync(championId, TimeSpan.FromMilliseconds(70), cancellationToken, expected).ConfigureAwait(false);
            if (!settled)
                settled = await VerifyChampionAsync(championId, TimeSpan.FromMilliseconds(140), cancellationToken, expected).ConfigureAwait(false);

            return Result(
                settled ? LeagueBenchSwapStatus.Success : LeagueBenchSwapStatus.VerificationFailed,
                championId,
                response.StatusCode,
                stopwatch);
        }

        private async Task<bool> VerifyChampionAsync(int championId, TimeSpan delay, CancellationToken cancellationToken,
            LeagueBenchQuickPickState expected)
        {
            if (delay > TimeSpan.Zero) await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            var state = await _live.RefreshBenchAsync(cancellationToken).ConfigureAwait(false);
            return state != null && state.SessionAvailable && state.LocalChampionId == championId &&
                (expected == null || expected.SameDraft(state) && _live.IsQuickPickClientCurrent(state));
        }

        private static LeagueBenchSwapResult Result(
            LeagueBenchSwapStatus status,
            int championId,
            int statusCode,
            Stopwatch stopwatch)
        {
            return new LeagueBenchSwapResult
            {
                Status = status,
                ChampionId = championId,
                StatusCode = statusCode,
                ElapsedMilliseconds = Math.Max(0L, stopwatch == null ? 0L : stopwatch.ElapsedMilliseconds)
            };
        }
    }
}
