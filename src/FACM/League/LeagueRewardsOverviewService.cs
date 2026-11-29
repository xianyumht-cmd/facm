using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace FACM.League
{
    internal sealed class LeagueRewardDetail
    {
        public string Name { get; set; }
        public string Category { get; set; }
        public string Status { get; set; }
        public string Progress { get; set; }
        public string Reward { get; set; }
        public long? Count { get; set; }
        internal string LootId, LootName, LootType, Ownership, RedeemStatus;
        internal long? StoreItemId, UpgradeCost;
        internal bool? IsRental;
        internal bool? IsNew;
        internal bool PermanentRedeemable { get { return Count > 0 && RedeemStatus == "REDEEMABLE" &&
            IsRental == false && UpgradeCost == 0 && StoreItemId > 0 && (Ownership == "NONE" || Ownership == "FREE") &&
            (LootType == "SKIN" || LootType == "CHAMPION" || LootType == "SUMMONERICON" || LootType == "SUMMONER_ICON") &&
            LeagueLobbyRoomService.SafeSegment(LootId) && LeagueLobbyRoomService.SafeSegment(LootName); } }
        internal bool SameRedeemItem(LeagueRewardDetail other) { return other != null && LootId == other.LootId &&
            LootName == other.LootName && StoreItemId == other.StoreItemId && LootType == other.LootType; }
        public override string ToString()
        {
            return Name + " · " + Category + (Count.HasValue ? " ×" + Count.Value : Progress == null ? " · 数量未知" : "") +
                (Progress == null ? "" : " · " + Progress) + " · " + Status + (Reward == null ? "" : " · " + Reward);
        }
    }

    internal sealed class LeagueLootRecipe
    {
        internal string Id, Name, Type, Requirement;
        internal Dictionary<string, long> Inputs, Outputs;
        internal string[] SlotIds;
        internal Dictionary<string, string> MaterialNames;
        internal int MaxRepeat;
        internal string Description;
        internal long CostPer { get { return Inputs != null && Inputs.Count == 1 ? Inputs.Values.Single() : 0; } }
        public override string ToString() { return Name + " · " + Description +
            (MaxRepeat > 0 ? " · 最多 " + MaxRepeat + " 次" : " · 暂不可操作"); }
        internal bool SameRecipe(LeagueLootRecipe other)
        {
            return other != null && Id == other.Id && Name == other.Name && Type == other.Type &&
                Requirement == other.Requirement && Description == other.Description &&
                SlotIds != null && other.SlotIds != null && SlotIds.SequenceEqual(other.SlotIds, StringComparer.Ordinal) &&
                SameCounts(Inputs, other.Inputs) && SameCounts(Outputs, other.Outputs);
        }
        private static bool SameCounts(Dictionary<string, long> a, Dictionary<string, long> b)
        {
            return a != null && b != null && a.Count == b.Count &&
                a.All(x => b.TryGetValue(x.Key, out var count) && count == x.Value);
        }
    }

    internal sealed class LeagueRewardsOverview
    {
        public static readonly LeagueRewardsOverview Unavailable = new LeagueRewardsOverview { Available = false };
        internal LeagueClientSession Owner;
        internal string Account, Phase;
        internal Dictionary<string, long> LootCounts;
        internal Dictionary<string, string> LootNames;
        internal Dictionary<string, LeagueRewardDetail> LootRows;
        internal HashSet<string> AmbiguousLootNames;
        internal bool SpendingBlocked;
        internal string RecipeSource;
        internal LeagueLootRecipe[] Recipes;
        internal bool RecipeDetailsLimited;
        internal bool MilestonesLoaded, MilestoneDetailsLimited;
        internal LeagueRewardDetail[] Milestones;
        internal bool CanRefresh { get { return Owner != null && LeagueDynamicMessageService.SafePuuid(Account) && (Phase == "Lobby" || Phase == "None"); } }
        internal bool CanAcknowledge(LeagueRewardDetail row) { return CanInspectRecipe(row) && row.IsNew == true; }
        internal bool CanInspectRecipe(LeagueRewardDetail row) { return CanRefresh && LootCounts != null && LootRows != null &&
            row != null && Loot != null && Loot.Contains(row) && row.Count > 0 && LeagueLobbyRoomService.SafeSegment(row.LootId) &&
            LootRows.TryGetValue(row.LootId, out var actual) && ReferenceEquals(row, actual); }
        internal bool CanRedeem(LeagueRewardDetail row) { return Loot != null && Loot.Contains(row) && RedeemEligible(row); }
        internal bool RedeemEligible(LeagueRewardDetail row) { return CanRefresh && !SpendingBlocked && LootCounts != null &&
            row != null && row.PermanentRedeemable && LootRows != null &&
            LootRows.TryGetValue(row.LootId, out var actual) && ReferenceEquals(row, actual) &&
            AmbiguousLootNames != null && !AmbiguousLootNames.Contains(row.LootName); }
        internal bool CanCraft(int index, int repeat)
        {
            return CanRefresh && !SpendingBlocked && LootCounts != null && !RecipeDetailsLimited && Recipes != null &&
                index > 0 && index <= Recipes.Length && repeat > 0 && repeat <= LeagueRewardsOverviewService.MaxCraftRepeat &&
                repeat <= Recipes[index - 1].MaxRepeat;
        }
        public bool Available { get; set; }
        public bool LootAvailable { get; set; }
        public bool MissionsAvailable { get; set; }
        public bool MissionStatusKnown { get; set; }
        public int MissionItemCount { get; set; }
        public int LootItemCount { get; set; }
        public int? LootKinds { get; set; }
        public int MissionsCompleted { get; set; }
        public int MissionsInProgress { get; set; }
        public long? LootUnits { get; set; }
        public int? RedeemableKinds { get; set; }
        public int? NewLootKinds { get; set; }
        public LeagueRewardDetail[] Loot { get; set; }
        public LeagueRewardDetail[] Missions { get; set; }
        public bool LootDetailsLimited { get; set; }
        public bool MissionDetailsLimited { get; set; }

        public string DetailSummary
        {
            get
            {
                if (!Available) return "奖励数据不可用";
                return "可兑换种类 " + (RedeemableKinds.HasValue ? RedeemableKinds.Value.ToString(CultureInfo.InvariantCulture) : "未知") +
                    " · 新增种类 " + (NewLootKinds.HasValue ? NewLootKinds.Value.ToString(CultureInfo.InvariantCulture) : "未知") +
                    (LootDetailsLimited || MissionDetailsLimited || RecipeDetailsLimited || MilestoneDetailsLimited ? " · 明细受限" : "") +
                    (SpendingBlocked ? " · 待核对资产变化" : "") +
                    (Recipes != null && RecipeSource != null ? " · 配方 " +
                        (LootNames != null && LootNames.TryGetValue(RecipeSource, out var name) ? name : RecipeSource) : "");
            }
        }

        public string Summary
        {
            get
            {
                if (!Available) return "奖励数据不可用";
                return (LootAvailable ? (LootKinds.HasValue ? "战利品 " + LootKinds.Value + " 种" : "战利品记录 " + LootItemCount + " 项") +
                    (LootUnits.HasValue ? " · 共 " + LootUnits.Value + " 件" : " · 数量未知") : "战利品未知") + " · " +
                    (MissionsAvailable ? (MissionStatusKnown ? "已完成任务 " + MissionsCompleted + " · 进行中 " + MissionsInProgress :
                    "任务 " + MissionItemCount + " 项 · 状态未知") : "任务未知");
            }
        }
    }

    internal enum LeagueLootAction { Refresh, Acknowledge, Recipes, Craft, Redeem, Milestones }

    internal interface ILeagueLootWriteApi
    {
        Task<LeagueClientWriteResponse> TryApplyLootAsync(LeagueLootAction action, string id,
            LeagueClientSession expected, CancellationToken token);
    }

    internal interface ILeagueLootCraftWriteApi
    {
        Task<LeagueClientWriteResponse> TryCraftLootAsync(LeagueLootRecipe recipe, int repeat,
            LeagueClientSession expected, CancellationToken token);
    }

    internal sealed class LeagueLootActionResult
    {
        internal string State;
        internal LeagueRewardsOverview Rewards;
        internal string Message
        {
            get
            {
                switch (State)
                {
                    case "refreshed": return "刷新请求成功，已重新读取库存";
                    case "milestones": return "已读取里程碑目标和奖励，领取状态未知";
                    case "milestones-unavailable": return "里程碑数据不可用";
                    case "confirmed": return "已清除新增标记";
                    case "already": return "新增标记已清除";
                    case "recipes": return "已读取配方";
                    case "crafted": return "合成完成，材料和产出数量已确认";
                    case "craft-observed": return "已观察到预期库存变化，客户端响应未确认";
                    case "recipe-unavailable": return "配方数据不可用";
                    case "craft-unverified": return "合成结果未确认，请核对库存后再操作";
                    case "redeemed": return "兑换成功，已确认物品所有权";
                    case "redeem-observed": return "已观察到兑换后的库存和所有权，兑换回执未确认";
                    case "redeem-unverified": return "兑换结果未确认，请核对库存后再操作";
                    case "rejected": return "客户端拒绝操作";
                    case "unverified": return "操作结果未确认";
                    default: return "资产状态已变化，请刷新";
                }
            }
        }
    }

    internal sealed class LeagueLootActionService
    {
        private readonly ILeagueClientApi _reader;
        private readonly ILeagueLootWriteApi _writer;
        private readonly Func<LeagueClientSession> _session;
        private readonly LeagueRewardsOverviewService _overview;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private const int PendingMarkLimit = 128;
        private LeagueClientSession _pendingOwner;
        private string _pendingAccount;
        private readonly Dictionary<string, long> _pendingMarks = new Dictionary<string, long>(StringComparer.Ordinal);
        private LeagueClientSession _craftOwner;
        private string _craftAccount;
        private Dictionary<string, long> _craftExpected;
        private LeagueClientSession _redeemOwner;
        private string _redeemAccount;
        private LeagueRewardDetail _redeemPending;

        internal LeagueLootActionService(ILeagueClientApi reader, ILeagueLootWriteApi writer, Func<LeagueClientSession> session)
        {
            _reader = reader; _writer = writer; _session = session;
            _overview = new LeagueRewardsOverviewService(reader);
        }

        private static LeagueLootActionResult Result(string state, LeagueRewardsOverview rewards = null)
        { return new LeagueLootActionResult { State = state, Rewards = rewards }; }

        private bool Current(LeagueRewardsOverview expected)
        { return expected != null && expected.CanRefresh && LeagueEncounterReplayService.SessionMatches(expected.Owner, _session()); }

        private bool PendingAccount(LeagueRewardsOverview expected)
        {
            return _pendingOwner != null && expected != null &&
                LeagueEncounterReplayService.SessionMatches(_pendingOwner, expected.Owner) && _pendingAccount == expected.Account;
        }
        private void ReconcilePending(LeagueRewardsOverview expected, LeagueRewardsOverview observed)
        {
            if (!PendingAccount(expected))
            {
                _pendingMarks.Clear();
                _pendingOwner = expected.Owner; _pendingAccount = expected.Account;
                return;
            }
            if (observed?.LootCounts == null || observed.LootRows == null) return;
            foreach (var pair in _pendingMarks.ToArray())
            {
                var row = Find(observed, pair.Key);
                // Missing rows do not establish whether an earlier request cleared a mark.
                if (row != null && (row.IsNew == false || row.Count.HasValue && row.Count != pair.Value))
                    _pendingMarks.Remove(pair.Key);
            }
        }

        private async Task<bool> ContextAsync(LeagueRewardsOverview expected, CancellationToken token)
        {
            if (!Current(expected)) return false;
            var phase = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(
                LeaguePostGameAutomationController.GameflowPhasePath, t), token).ConfigureAwait(false);
            var account = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(
                LeaguePostGameAutomationController.CurrentSummonerPath, t), token).ConfigureAwait(false);
            if (LeagueRewardsOverviewService.ReadPhase(phase) != expected.Phase ||
                LeagueRewardsOverviewService.ReadAccount(account) != expected.Account || !Current(expected)) return false;
            var finalPhase = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(
                LeaguePostGameAutomationController.GameflowPhasePath, t), token).ConfigureAwait(false);
            return LeagueRewardsOverviewService.ReadPhase(finalPhase) == expected.Phase && Current(expected);
        }

        internal async Task<LeagueLootActionResult> ApplyAsync(LeagueRewardsOverview expected, LeagueLootAction action,
            LeagueRewardDetail selected, CancellationToken token, int recipeIndex = 0, int repeat = 0)
        {
            await _gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (action == LeagueLootAction.Milestones)
                    return selected == null && recipeIndex == 0 && repeat == 0 ?
                        await ReadMilestonesAsync(expected, token).ConfigureAwait(false) : Result("stale");
                if (action == LeagueLootAction.Redeem)
                    return recipeIndex == 0 && repeat == 0 ? await RedeemAsync(expected, selected, token).ConfigureAwait(false) : Result("stale");
                if (action == LeagueLootAction.Recipes || action == LeagueLootAction.Craft)
                    return await RecipeActionAsync(expected, action, selected, recipeIndex, repeat, token).ConfigureAwait(false);
                if (recipeIndex != 0 || repeat != 0 || !Current(expected) || action != LeagueLootAction.Refresh && action != LeagueLootAction.Acknowledge ||
                    action == LeagueLootAction.Refresh && selected != null ||
                    action == LeagueLootAction.Acknowledge && !expected.CanAcknowledge(selected)) return Result("stale");
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    deadline.CancelAfter(TimeSpan.FromSeconds(12));
                    var ct = deadline.Token;
                    try
                    {
                        if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale");
                        var id = action == LeagueLootAction.Acknowledge ? selected.LootId : null;
                        if (id != null)
                        {
                            var bytes = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(
                                LeagueRewardsOverviewService.PlayerLootPath, t), ct).ConfigureAwait(false);
                            var before = LeagueRewardsOverviewService.Parse(bytes, null);
                            var row = Find(before, id);
                            if (row == null || row.Count != selected.Count || !row.IsNew.HasValue ||
                                !await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale");
                            ReconcilePending(expected, before);
                            if (row.IsNew == false)
                            {
                                var existing = await ReadBack(expected, ct).ConfigureAwait(false);
                                if (existing != null) existing.SpendingBlocked = !ReconcileSpending(expected, existing);
                                return Result("already", existing);
                            }
                            if (_pendingMarks.ContainsKey(id) || _pendingMarks.Count >= PendingMarkLimit)
                                return Result("unverified");
                            _pendingMarks.Add(id, row.Count.Value);
                        }
                        ct.ThrowIfCancellationRequested();
                        var response = await _writer.TryApplyLootAsync(action, id, expected.Owner, ct).ConfigureAwait(false);
                        if (response != null && new[] { 400, 401, 403, 404, 422 }.Contains(response.StatusCode))
                        {
                            if (id != null) _pendingMarks.Remove(id);
                            return Result("rejected");
                        }
                        var observed = await ReadBack(expected, ct).ConfigureAwait(false);
                        if (observed == null || !observed.LootAvailable) return Result("unverified", observed);
                        ReconcilePending(expected, observed);
                        observed.SpendingBlocked = !ReconcileSpending(expected, observed);
                        if (id == null)
                            return Result(response != null && response.StatusCode >= 200 && response.StatusCode < 300 ?
                                "refreshed" : "unverified", observed);
                        var after = Find(observed, id);
                        if (after != null && after.Count == selected.Count && after.IsNew == false)
                            return Result("confirmed", observed);
                        return Result("unverified", observed);
                    }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("unverified"); }
                }
            }
            finally { _gate.Release(); }
        }

        private async Task<LeagueLootActionResult> ReadMilestonesAsync(LeagueRewardsOverview expected, CancellationToken token)
        {
            if (!Current(expected)) return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(15));
                var ct = deadline.Token;
                try
                {
                    var fresh = await ReadBack(expected, ct).ConfigureAwait(false);
                    if (fresh == null) return Result("stale");
                    var bytes = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(
                        LeagueRewardsOverviewService.MilestonesPath, t), ct).ConfigureAwait(false);
                    if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale");
                    fresh.Milestones = LeagueRewardsOverviewService.ParseMilestones(bytes, out var limited);
                    fresh.MilestonesLoaded = true;
                    fresh.MilestoneDetailsLimited = limited;
                    fresh.Available |= fresh.Milestones != null;
                    fresh.SpendingBlocked = HasPendingSpending(fresh);
                    return Result(fresh.Milestones == null ? "milestones-unavailable" : "milestones", fresh);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                { return Result("milestones-unavailable"); }
            }
        }

        private bool HasPendingSpending(LeagueRewardsOverview snapshot)
        {
            return (_craftExpected != null && _craftAccount == snapshot.Account &&
                LeagueEncounterReplayService.SessionMatches(_craftOwner, snapshot.Owner)) ||
                (_redeemPending != null && _redeemAccount == snapshot.Account &&
                LeagueEncounterReplayService.SessionMatches(_redeemOwner, snapshot.Owner));
        }

        internal void MarkSpendingState(LeagueRewardsOverview snapshot)
        {
            if (snapshot == null || !snapshot.CanRefresh) return;
            // Ordinary insight reads must not reconcile a transaction from a potentially older snapshot.
            // Do not wait behind a write on the ordinary read path.
            if (!_gate.Wait(0)) { snapshot.SpendingBlocked = true; return; }
            try
            {
                snapshot.SpendingBlocked = HasPendingSpending(snapshot);
            }
            finally { _gate.Release(); }
        }

        private bool ReconcileSpending(LeagueRewardsOverview expected, LeagueRewardsOverview observed)
        {
            var craft = ReconcileCraft(expected, observed);
            if (_redeemPending != null && (!LeagueEncounterReplayService.SessionMatches(_redeemOwner, expected.Owner) ||
                _redeemAccount != expected.Account || RedeemObserved(_redeemPending, observed))) ClearRedeem();
            return craft && _redeemPending == null;
        }
        private void ClearRedeem() { _redeemPending = null; _redeemOwner = null; _redeemAccount = null; }
        private static bool RedeemObserved(LeagueRewardDetail before, LeagueRewardsOverview observed)
        {
            LeagueRewardDetail row;
            return observed?.LootCounts != null && observed.LootRows != null &&
                observed.AmbiguousLootNames != null && !observed.AmbiguousLootNames.Contains(before.LootName) &&
                observed.LootRows.TryGetValue(before.LootId, out row) && before.SameRedeemItem(row) &&
                row.Count == before.Count - 1 && row.Ownership == "OWNED" && row.RedeemStatus == "ALREADY_OWNED";
        }
        private async Task<LeagueLootActionResult> RedeemAsync(LeagueRewardsOverview expected, LeagueRewardDetail selected, CancellationToken token)
        {
            if (!Current(expected) || !expected.CanRedeem(selected)) return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(15));
                var ct = deadline.Token;
                try
                {
                    var fresh = await ReadBack(expected, ct).ConfigureAwait(false);
                    if (fresh == null) return Result("stale");
                    fresh.SpendingBlocked = !ReconcileSpending(expected, fresh);
                    if (fresh.SpendingBlocked) return Result("redeem-unverified", fresh);
                    LeagueRewardDetail row = null;
                    fresh.LootRows?.TryGetValue(selected.LootId, out row);
                    if (!fresh.RedeemEligible(row) || !selected.SameRedeemItem(row) || selected.Count != row.Count ||
                        selected.Ownership != row.Ownership || !await ContextAsync(expected, ct).ConfigureAwait(false))
                        return Result("stale", fresh);
                    ct.ThrowIfCancellationRequested();
                    _redeemOwner = expected.Owner; _redeemAccount = expected.Account; _redeemPending = row;
                    var response = await _writer.TryApplyLootAsync(LeagueLootAction.Redeem, row.LootName, expected.Owner, ct).ConfigureAwait(false);
                    if (response != null && new[] { 400, 401, 403, 404, 422 }.Contains(response.StatusCode))
                    { ClearRedeem(); return Result("rejected"); }
                    var observed = await ReadBack(expected, ct).ConfigureAwait(false);
                    if (!RedeemObserved(row, observed))
                    {
                        if (observed != null) observed.SpendingBlocked = true;
                        return Result("redeem-unverified", observed);
                    }
                    ClearRedeem();
                    return Result(response != null && response.StatusCode >= 200 && response.StatusCode < 300 &&
                        LeagueRewardsOverviewService.ConfirmsRedeemDelta(response.Body, row) ? "redeemed" : "redeem-observed", observed);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("redeem-unverified"); }
            }
        }

        private bool ReconcileCraft(LeagueRewardsOverview expected, LeagueRewardsOverview observed)
        {
            if (_craftExpected == null) return true;
            if (!LeagueEncounterReplayService.SessionMatches(_craftOwner, expected.Owner) || _craftAccount != expected.Account ||
                MatchesCounts(observed, _craftExpected))
            { ClearCraft(); return true; }
            return false;
        }
        private void ClearCraft() { _craftOwner = null; _craftAccount = null; _craftExpected = null; }

        private static long Count(LeagueRewardsOverview data, string id)
        {
            long count;
            return data.LootCounts.TryGetValue(id, out count) ? count : 0;
        }
        private static bool MatchesCounts(LeagueRewardsOverview data, Dictionary<string, long> expected)
        {
            return data != null && data.LootCounts != null && expected != null &&
                expected.All(x => Count(data, x.Key) == x.Value);
        }

        private async Task<LeagueLootActionResult> RecipeActionAsync(LeagueRewardsOverview expected, LeagueLootAction action,
            LeagueRewardDetail selected, int recipeIndex, int repeat, CancellationToken token)
        {
            if (!Current(expected) || (action == LeagueLootAction.Recipes ?
                !expected.CanInspectRecipe(selected) || recipeIndex != 0 || repeat != 0 :
                selected != null || !expected.CanCraft(recipeIndex, repeat))) return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(15));
                var ct = deadline.Token;
                try
                {
                    var source = action == LeagueLootAction.Recipes ? selected.LootId : expected.RecipeSource;
                    if (!LeagueLobbyRoomService.SafeSegment(source)) return Result("stale");
                    var fresh = await ReadBack(expected, ct).ConfigureAwait(false);
                    if (fresh == null || fresh.LootCounts == null) return Result("recipe-unavailable", fresh);
                    if (action == LeagueLootAction.Recipes && Count(fresh, source) != selected.Count)
                        return Result("stale", fresh);
                    var bytes = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(
                        LeagueRewardsOverviewService.RecipePath + source, t), ct).ConfigureAwait(false);
                    fresh.Recipes = LeagueRewardsOverviewService.ParseRecipes(bytes, fresh, source, out var limited);
                    fresh.RecipeSource = source; fresh.RecipeDetailsLimited = limited;
                    if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale");
                    fresh.SpendingBlocked = !ReconcileSpending(expected, fresh);
                    if (fresh.Recipes == null) return Result("recipe-unavailable", fresh);
                    if (fresh.SpendingBlocked)
                    {
                        foreach (var item in fresh.Recipes) item.MaxRepeat = 0;
                        return Result("craft-unverified", fresh);
                    }
                    if (action == LeagueLootAction.Recipes) return Result("recipes", fresh);
                    var recipe = expected.Recipes[recipeIndex - 1];
                    var current = fresh.Recipes.SingleOrDefault(x => x.Id == recipe.Id);
                    if (fresh.RecipeDetailsLimited || current == null || !recipe.SameRecipe(current) ||
                        repeat > current.MaxRepeat) return Result("stale", fresh);
                    var ids = recipe.Inputs.Keys.Concat(recipe.Outputs.Keys).Distinct(StringComparer.Ordinal).ToArray();
                    if (ids.Any(id => Count(expected, id) != Count(fresh, id))) return Result("stale", fresh);
                    var writer = _writer as ILeagueLootCraftWriteApi;
                    if (writer == null) return Result("stale", fresh);
                    var afterCounts = ids.ToDictionary(id => id, id => Count(fresh, id), StringComparer.Ordinal);
                    foreach (var pair in recipe.Inputs) afterCounts[pair.Key] -= pair.Value * repeat;
                    foreach (var pair in recipe.Outputs) afterCounts[pair.Key] += pair.Value * repeat;
                    if (afterCounts.Any(x => x.Value < 0 || x.Value > int.MaxValue)) return Result("stale", fresh);
                    ct.ThrowIfCancellationRequested();
                    _craftOwner = expected.Owner; _craftAccount = expected.Account; _craftExpected = afterCounts;
                    var response = await writer.TryCraftLootAsync(current, repeat, expected.Owner, ct).ConfigureAwait(false);
                    if (response != null && new[] { 400, 401, 403, 404, 422 }.Contains(response.StatusCode))
                    { ClearCraft(); return Result("rejected"); }
                    var observed = await ReadBack(expected, ct).ConfigureAwait(false);
                    if (!MatchesCounts(observed, afterCounts))
                    {
                        if (observed != null) observed.SpendingBlocked = true;
                        return Result("craft-unverified", observed);
                    }
                    ClearCraft();
                    return Result(response != null && response.StatusCode >= 200 && response.StatusCode < 300 ?
                        "crafted" : "craft-observed", observed);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("craft-unverified"); }
            }
        }

        private static LeagueRewardDetail Find(LeagueRewardsOverview data, string id)
        {
            LeagueRewardDetail row;
            return data?.LootCounts != null && data.LootRows != null && id != null &&
                data.LootRows.TryGetValue(id, out row) ? row : null;
        }
        private async Task<LeagueRewardsOverview> ReadBack(LeagueRewardsOverview expected, CancellationToken token)
        {
            if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            var result = await _overview.ReadAsync(token).ConfigureAwait(false);
            if (_redeemPending != null && _redeemAccount == expected.Account &&
                LeagueEncounterReplayService.SessionMatches(_redeemOwner, expected.Owner) &&
                result.LootCounts != null && result.LootRows != null && !result.LootRows.ContainsKey(_redeemPending.LootId))
            {
                var bytes = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(
                    LeagueRewardsOverviewService.PlayerLootPath + "/" + _redeemPending.LootId, t), token).ConfigureAwait(false);
                var row = LeagueRewardsOverviewService.ParseLootItem(bytes);
                if (row != null && row.Count == 0 && _redeemPending.SameRedeemItem(row) &&
                    !result.LootRows.Values.Any(x => x.LootName == row.LootName))
                    result.LootRows.Add(row.LootId, row);
            }
            if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            result.Owner = expected.Owner; result.Account = expected.Account; result.Phase = expected.Phase;
            return result;
        }
    }

    internal sealed class LeagueRewardsOverviewService
    {
        internal const string PlayerLootPath = "/lol-loot/v1/player-loot";
        internal const string RefreshPath = "/lol-loot/v1/refresh";
        internal const string RecipePath = "/lol-loot/v1/recipes/initial-item/";
        internal const int MaxCraftRepeat = 20;
        internal const string MissionsPath = "/lol-missions/v1/missions";
        internal const string MilestonesPath = "/lol-loot/v1/milestones?minimizeResponse=false";
        internal const string DetailUnavailable = "数据不可用";
        internal const string DetailEmpty = "无匹配记录";
        private const int DetailLimit = 500;
        private readonly ILeagueClientApi _reader;

        public LeagueRewardsOverviewService(ILeagueClientApi reader)
        {
            _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        }

        public async Task<LeagueRewardsOverview> ReadAsync(CancellationToken cancellationToken)
        {
            var loot = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(PlayerLootPath, t), cancellationToken).ConfigureAwait(false);
            var missions = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(MissionsPath, t), cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return Parse(loot, missions);
        }

        internal static LeagueRewardsOverview Parse(byte[] loot, byte[] missions)
        {
            var overview = new LeagueRewardsOverview();
            var lootItems = ParseArray(loot);
            if (lootItems != null)
            {
                overview.LootAvailable = true;
                overview.LootItemCount = lootItems.Length;
                var details = new List<LeagueRewardDetail>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var counts = new Dictionary<string, long>(StringComparer.Ordinal);
                var names = new Dictionary<string, string>(StringComparer.Ordinal);
                var allRows = new Dictionary<string, LeagueRewardDetail>(StringComparer.Ordinal);
                var lootNames = new HashSet<string>(StringComparer.Ordinal);
                var ambiguousNames = new HashSet<string>(StringComparer.Ordinal);
                long units = 0;
                int redeemable = 0, newItems = 0, kinds = 0;
                bool countsKnown = true, redeemKnown = true, newKnown = true;
                foreach (var entry in lootItems)
                {
                    var id = ReadString(entry, "lootId", 128);
                    if (id == null || !seen.Add(id))
                    {
                        countsKnown = redeemKnown = newKnown = false;
                        continue;
                    }
                    var name = ReadString(entry, "localizedName", 160) ?? id;
                    names.Add(id, name);
                    var count = ReadCount(entry, "count");
                    var type = ReadString(entry, "type", 64);
                    var status = ReadString(entry, "redeemableStatus", 64);
                    var isNew = ReadBool(entry, "isNew");
                    if (!count.HasValue) countsKnown = false;
                    else { counts.Add(id, count.Value); units += count.Value; if (count.Value > 0) kinds++; }
                    if (!count.HasValue || status != "REDEEMABLE" && status != "REDEEMABLE_RENTAL" &&
                        status != "NOT_REDEEMABLE" && status != "NOT_REDEEMABLE_RENTAL" &&
                        status != "ALREADY_OWNED" && status != "ALREADY_RENTED" &&
                        status != "CHAMPION_NOT_OWNED" && status != "SKIN_NOT_OWNED") redeemKnown = false;
                    else if (status == "REDEEMABLE" && count.Value > 0) redeemable++;
                    if (!isNew.HasValue || !count.HasValue) newKnown = false;
                    else if (isNew.Value && count.Value > 0) newItems++;
                    var detail = LootItem(entry);
                    allRows.Add(id, detail);
                    if (detail.LootName != null && !lootNames.Add(detail.LootName)) ambiguousNames.Add(detail.LootName);
                    // Zero-count rows are retained for identity/ownership readback, not displayed as holdings.
                    if (count == 0) continue;
                    details.Add(detail);
                }
                overview.LootCounts = countsKnown ? counts : null;
                overview.LootNames = names;
                overview.LootRows = allRows;
                overview.AmbiguousLootNames = ambiguousNames;
                overview.LootUnits = countsKnown ? (long?)units : null;
                overview.LootKinds = countsKnown ? (int?)kinds : null;
                overview.RedeemableKinds = redeemKnown ? (int?)redeemable : null;
                overview.NewLootKinds = newKnown ? (int?)newItems : null;
                overview.LootDetailsLimited = details.Count > DetailLimit || seen.Count != lootItems.Length;
                overview.Loot = details.OrderBy(x => x.Category, StringComparer.Ordinal).ThenBy(x => x.Name, StringComparer.Ordinal)
                    .Take(DetailLimit).ToArray();
            }
            var missionItems = ParseArray(missions);
            if (missionItems != null)
            {
                overview.MissionsAvailable = true;
                overview.MissionStatusKnown = true;
                overview.MissionItemCount = missionItems.Length;
                var details = new List<LeagueRewardDetail>();
                foreach (var entry in missionItems)
                {
                    var status = ReadString(entry, "status", 64);
                    if (string.Equals(status, "COMPLETED", StringComparison.OrdinalIgnoreCase)) overview.MissionsCompleted++;
                    else if (string.Equals(status, "IN_PROGRESS", StringComparison.OrdinalIgnoreCase)) overview.MissionsInProgress++;
                    else overview.MissionStatusKnown = false;
                    var name = ReadString(entry, "title", 160) ?? ReadString(entry, "name", 160) ??
                        ReadString(entry, "internalName", 160) ?? "未命名任务";
                    var reward = ReadObject(entry, "rewardsStatus");
                    var claim = ReadBool(reward, "requiresClaim");
                    var rewardState = ReadString(reward, "status", 64);
                    var text = string.Equals(status, "COMPLETED", StringComparison.OrdinalIgnoreCase) ? "已完成" :
                        string.Equals(status, "IN_PROGRESS", StringComparison.OrdinalIgnoreCase) ? "进行中" : "状态未知";
                    if (claim == true) text += " · 奖励需领取";
                    if (rewardState != null) text += " · " + RewardStatus(rewardState);
                    details.Add(new LeagueRewardDetail { Name = name, Category = ReadString(entry, "seriesName", 100) ?? "任务",
                        Status = text, Progress = Progress(entry), Reward = RewardDescription(reward) });
                }
                overview.MissionDetailsLimited = details.Count > DetailLimit;
                overview.Missions = details.OrderBy(x => x.Status.StartsWith("进行中", StringComparison.Ordinal) ? 0 : 1)
                    .ThenBy(x => x.Name, StringComparer.Ordinal).Take(DetailLimit).ToArray();
            }
            overview.Available = overview.LootAvailable || overview.MissionsAvailable;
            return overview;
        }

        internal static LeagueRewardDetail[] ParseMilestones(byte[] bytes, out bool limited)
        {
            limited = false;
            if (bytes == null || bytes.Length == 0 || bytes.Length > 4 * 1024 * 1024) return null;
            object root;
            try
            {
                root = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }.DeserializeObject(Encoding.UTF8.GetString(bytes));
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            var groups = root as object[];
            if (groups == null && root is Dictionary<string, object> map)
            {
                // A keyed projection is usable only when each key matches its explicit group identity.
                if (map.Any(x => x.Key != ReadString(x.Value as Dictionary<string, object>, "id", 128))) return null;
                groups = map.Values.ToArray();
            }
            if (groups == null || groups.Length > 1000) return null;
            var result = new List<LeagueRewardDetail>();
            var groupIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var raw in groups)
            {
                var group = raw as Dictionary<string, object>;
                var id = ReadString(group, "id", 128);
                if (id == null || !groupIds.Add(id)) return null;
                object rawRows;
                var rows = group.TryGetValue("milestones", out rawRows) ? rawRows as object[] : null;
                if (rows == null || rows.Length > 1000) return null;
                var ids = new HashSet<string>(StringComparer.Ordinal);
                var title = ReadString(group, "storeGroupTitle", 160) ?? "奖励组";
                var active = ReadBool(group, "active");
                var cacheError = ReadBool(group, "errorCachingMilestoneSet");
                var status = cacheError == true ? "配置读取异常" : active == true ? "活动已启用" :
                    active == false ? "活动未启用" : "活动状态未知";
                foreach (var rawRow in rows)
                {
                    var row = rawRow as Dictionary<string, object>;
                    var rowId = ReadString(row, "id", 128);
                    if (rowId == null || !ids.Add(rowId)) return null;
                    if (result.Count >= DetailLimit) { limited = true; continue; }
                    var threshold = ReadCount(row, "threshold");
                    result.Add(new LeagueRewardDetail
                    {
                        Name = title, Category = "里程碑", Status = status + " · 领取状态未知",
                        Progress = threshold.HasValue ? "目标 " + threshold.Value.ToString(CultureInfo.InvariantCulture) : "目标未知",
                        Reward = MilestoneRewardDescription(row)
                    });
                }
            }
            return result.ToArray();
        }

        private static string MilestoneRewardDescription(Dictionary<string, object> row)
        {
            object raw;
            var rewards = row.TryGetValue("rewards", out raw) ? raw as object[] : null;
            if (rewards == null || rewards.Length == 0 || rewards.Length > 32) return "奖励明细未知";
            var labels = new List<string>();
            foreach (var entry in rewards)
            {
                var reward = entry as Dictionary<string, object>;
                var item = ReadObject(reward, "lootItem");
                var itemId = ReadCount(reward, "itemId");
                var name = ReadString(item, "localizedName", 160) ??
                    (itemId > 0 ? "物品 #" + itemId.Value.ToString(CultureInfo.InvariantCulture) : null);
                var quantity = ReadCount(reward, "quantity");
                if (name == null || quantity == null || quantity <= 0) return "奖励明细未知";
                labels.Add(name + " ×" + quantity.Value.ToString(CultureInfo.InvariantCulture));
            }
            return "奖励 " + string.Join(" · ", labels.Take(8)) +
                (labels.Count > 8 ? " · 另有 " + (labels.Count - 8) + " 项" : "");
        }

        private static string LootLabel(LeagueRewardsOverview inventory, string id)
        {
            string name;
            return inventory.LootNames != null && inventory.LootNames.TryGetValue(id, out name) ? name : id;
        }

        internal static LeagueLootRecipe[] ParseRecipes(byte[] bytes, LeagueRewardsOverview inventory, string source, out bool limited)
        {
            limited = false;
            var rows = ParseArray(bytes);
            if (rows == null || inventory?.LootCounts == null || !LeagueLobbyRoomService.SafeSegment(source)) return null;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var recipes = new List<LeagueLootRecipe>();
            foreach (var row in rows)
            {
                var id = ReadString(row, "recipeName", 128);
                if (!LeagueLobbyRoomService.SafeSegment(id) || !seen.Add(id)) { limited = true; continue; }
                var name = ReadString(row, "contextMenuText", 160) ?? ReadString(row, "description", 160) ?? id;
                var type = ReadString(row, "type", 64);
                object raw;
                var requirement = row.TryGetValue("requirementText", out raw) ? raw as string : null;
                if (requirement != null && (requirement.Length > 160 || requirement.Any(char.IsControl))) requirement = null;
                var slots = row.TryGetValue("slots", out raw) ? raw as object[] : null;
                var outputRows = row.TryGetValue("outputs", out raw) ? raw as object[] : null;
                var recipe = new LeagueLootRecipe { Id = id, Name = name, Type = type, Requirement = requirement,
                    Inputs = new Dictionary<string, long>(StringComparer.Ordinal), Outputs = new Dictionary<string, long>(StringComparer.Ordinal) };
                var inputLabels = new List<string>();
                var outputLabels = new List<string>();
                bool known = slots != null && slots.Length > 0 && slots.Length <= 8 &&
                    outputRows != null && outputRows.Length > 0 && outputRows.Length <= 8;
                var slotNumbers = new HashSet<long>();
                recipe.SlotIds = slots != null && slots.Length <= 8 ? new string[slots.Length] : null;
                if (slots != null && slots.Length <= 8)
                foreach (var value in slots)
                {
                    var slot = value as Dictionary<string, object>;
                    var quantity = ReadCount(slot, "quantity");
                    var number = ReadCount(slot, "slotNumber");
                    var ids = slot != null && slot.TryGetValue("lootIds", out raw) ? raw as object[] : null;
                    if (!quantity.HasValue || quantity.Value <= 0 || !number.HasValue || !slotNumbers.Add(number.Value) ||
                        ids == null || ids.Length == 0 || ids.Length > 16 ||
                        ids.Any(x => !LeagueLobbyRoomService.SafeSegment(x as string)))
                    { known = false; continue; }
                    var names = ids.Cast<string>().ToArray();
                    inputLabels.Add(string.Join(" / ", names.Take(3).Select(x => LootLabel(inventory, x))) +
                        (names.Length > 3 ? " …" : "") + " ×" + quantity.Value);
                    var tags = slot.TryGetValue("tags", out raw) ? raw as string : "";
                    if (names.Length != 1 || number.Value >= slots.Length || tags != "") { known = false; continue; }
                    recipe.SlotIds[(int)number.Value] = names[0];
                    long previous;
                    recipe.Inputs.TryGetValue(names[0], out previous);
                    recipe.Inputs[names[0]] = previous + quantity.Value;
                }
                if (outputRows != null && outputRows.Length <= 8)
                foreach (var value in outputRows)
                {
                    var output = value as Dictionary<string, object>;
                    var outputId = ReadString(output, "lootName", 128);
                    var quantity = ReadCount(output, "quantity");
                    if (!LeagueLobbyRoomService.SafeSegment(outputId) || !quantity.HasValue || quantity.Value <= 0)
                    { known = false; continue; }
                    outputLabels.Add(LootLabel(inventory, outputId) + " ×" + quantity.Value);
                    if (outputId.StartsWith("LOOTTABLE", StringComparison.OrdinalIgnoreCase) ||
                        recipe.Inputs.ContainsKey(outputId) || recipe.Outputs.ContainsKey(outputId))
                    { known = false; continue; }
                    recipe.Outputs.Add(outputId, quantity.Value);
                }
                // Only fixed, explicitly enumerated slots and inventory outputs are writable.
                // Entitlement-changing upgrades and randomized/choice recipes need separate readback contracts.
                recipe.MaterialNames = recipe.Inputs.Keys.ToDictionary(x => x, x => LootLabel(inventory, x), StringComparer.Ordinal);
                if (known && recipe.SlotIds.All(x => x != null) && recipe.Inputs.ContainsKey(source) &&
                    recipe.Outputs.Count > 0 && requirement == "" && (type == "FORGE" || type == "DISENCHANT"))
                {
                    long max = MaxCraftRepeat;
                    foreach (var input in recipe.Inputs)
                    {
                        long available; inventory.LootCounts.TryGetValue(input.Key, out available);
                        max = Math.Min(max, available / input.Value);
                    }
                    foreach (var output in recipe.Outputs)
                    {
                        long count; inventory.LootCounts.TryGetValue(output.Key, out count);
                        max = Math.Min(max, (int.MaxValue - count) / output.Value);
                    }
                    recipe.MaxRepeat = (int)Math.Max(0, max);
                }
                recipe.Description = "每次消耗 " + (inputLabels.Count == 0 ? "未知" : string.Join(" · ", inputLabels)) +
                    " → 产出 " + (outputLabels.Count == 0 ? "未知" : string.Join(" · ", outputLabels)) +
                    (!string.IsNullOrEmpty(requirement) ? " · " + requirement : "");
                recipes.Add(recipe);
            }
            if (recipes.Count > 100) limited = true;
            if (limited) foreach (var recipe in recipes) recipe.MaxRepeat = 0;
            return recipes.Take(100).ToArray();
        }

        internal static LeagueRewardDetail ParseLootItem(byte[] bytes)
        {
            var row = ReadJson(bytes) as Dictionary<string, object>;
            return row == null ? null : LootItem(row);
        }

        private static LeagueRewardDetail LootItem(Dictionary<string, object> row)
        {
            var id = ReadString(row, "lootId", 128);
            var type = ReadString(row, "type", 64);
            var status = ReadString(row, "redeemableStatus", 64);
            var isNew = ReadBool(row, "isNew");
            return new LeagueRewardDetail { LootId = id, LootName = ReadString(row, "lootName", 128),
                Name = ReadString(row, "localizedName", 160) ?? id, Category = LootCategory(type),
                Count = ReadCount(row, "count"), Status = LootStatus(status, isNew), IsNew = isNew,
                LootType = type?.ToUpperInvariant(), Ownership = ReadString(row, "itemStatus", 32),
                RedeemStatus = status, StoreItemId = ReadCount(row, "storeItemId"),
                UpgradeCost = ReadCount(row, "upgradeEssenceValue"), IsRental = ReadBool(row, "isRental") };
        }

        internal static bool ConfirmsRedeemDelta(byte[] bytes, LeagueRewardDetail selected)
        {
            var root = ReadJson(bytes) as Dictionary<string, object>;
            object raw;
            var rows = root != null && root.TryGetValue("redeemed", out raw) ? raw as object[] : null;
            if (selected == null || rows == null || rows.Length != 1) return false;
            var delta = rows[0] as Dictionary<string, object>;
            var item = ReadObject(delta, "playerLoot");
            if (item == null || !selected.SameRedeemItem(LootItem(item))) return false;
            // The legacy schema defines a signed delta, without specifying the sign for redemption.
            if (!delta.TryGetValue("deltaCount", out raw)) return false;
            return raw is int && Math.Abs((long)(int)raw) == 1 || raw is long && ((long)raw == 1 || (long)raw == -1);
        }

        private static string RewardDescription(Dictionary<string, object> reward)
        {
            object raw;
            var rows = reward != null && reward.TryGetValue("rewards", out raw) ? raw as object[] : null;
            if (rows == null || rows.Length == 0 || rows.Length > 32) return null;
            var labels = new List<string>();
            foreach (var rawRow in rows)
            {
                var row = rawRow as Dictionary<string, object>;
                var name = ReadString(row, "localizedName", 128) ?? ReadString(row, "currencyId", 64) ??
                    ReadString(row, "itemId", 64);
                var amount = ReadCount(row, "quantity") ?? ReadCount(row, "amount");
                if (name == null || !amount.HasValue || amount.Value <= 0) return null;
                labels.Add(name + " ×" + amount.Value.ToString(CultureInfo.InvariantCulture));
            }
            return "奖励 " + string.Join(" · ", labels.Take(8)) + (labels.Count > 8 ? " · 另有 " + (labels.Count - 8) + " 项" : "");
        }

        private static string Progress(Dictionary<string, object> entry)
        {
            object raw;
            var rows = entry.TryGetValue("objectives", out raw) ? raw as object[] : null;
            if (rows == null || rows.Length == 0 || rows.Length > 32) return "进度未知";
            var progress = new List<string>();
            foreach (var rawRow in rows)
            {
                var row = rawRow as Dictionary<string, object>;
                var current = ReadCount(row, "currentValue");
                var goal = ReadCount(row, "goal");
                if (!current.HasValue || !goal.HasValue || goal.Value <= 0) return "进度未知";
                progress.Add(current.Value.ToString(CultureInfo.InvariantCulture) + "/" + goal.Value.ToString(CultureInfo.InvariantCulture));
            }
            return string.Join(" · ", progress);
        }

        private static string LootCategory(string type)
        {
            switch (type?.ToUpperInvariant())
            {
                case "CHAMPION": return "英雄战利品";
                case "CHAMPION_SKIN": case "SKIN": case "SKIN_RENTAL": return "皮肤战利品";
                case "MATERIAL": return "材料";
                case "CURRENCY": return "货币";
                case "CHEST": return "宝箱";
                case "SUMMONER_ICON": case "SUMMONERICON": return "头像";
                default: return "其他";
            }
        }
        private static string LootStatus(string status, bool? isNew)
        {
            string label;
            switch (status)
            {
                case "REDEEMABLE": label = "可兑换"; break;
                case "REDEEMABLE_RENTAL": label = "可租用"; break;
                case "ALREADY_OWNED": label = "已拥有对应物品"; break;
                case "ALREADY_RENTED": label = "已租用"; break;
                case "NOT_REDEEMABLE": case "NOT_REDEEMABLE_RENTAL": label = "不可直接兑换"; break;
                case "CHAMPION_NOT_OWNED": label = "未拥有英雄"; break;
                case "SKIN_NOT_OWNED": label = "未拥有皮肤"; break;
                default: label = "兑换状态未知"; break;
            }
            return isNew == true ? label + " · 新增" : label;
        }
        private static string RewardStatus(string status)
        {
            switch (status)
            {
                case "CLAIMED": return "已领取";
                case "UNCLAIMED": return "未领取";
                default: return "奖励状态未知";
            }
        }

        internal static string ReadPhase(byte[] bytes) { return ReadJson(bytes) as string; }
        internal static string ReadAccount(byte[] bytes)
        {
            return ReadString(ReadJson(bytes) as Dictionary<string, object>, "puuid", 128);
        }
        private static object ReadJson(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 65536) return null;
            try { return new JavaScriptSerializer().DeserializeObject(Encoding.UTF8.GetString(bytes)); }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }
        private static Dictionary<string, object>[] ParseArray(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 4 * 1024 * 1024) return null;
            try
            {
                var items = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }.DeserializeObject(Encoding.UTF8.GetString(bytes)) as object[];
                if (items == null || items.Length > 10000 || items.Any(x => !(x is Dictionary<string, object>))) return null;
                return items.Cast<Dictionary<string, object>>().ToArray();
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }
        private static Dictionary<string, object> ReadObject(Dictionary<string, object> row, string key)
        {
            object raw;
            return row != null && row.TryGetValue(key, out raw) ? raw as Dictionary<string, object> : null;
        }
        private static string ReadString(Dictionary<string, object> row, string key, int limit)
        {
            object raw;
            var text = row != null && row.TryGetValue(key, out raw) ? raw as string : null;
            return !string.IsNullOrWhiteSpace(text) && text.Length <= limit && !text.Any(char.IsControl) ? text : null;
        }
        private static long? ReadCount(Dictionary<string, object> row, string key)
        {
            object raw;
            if (row == null || !row.TryGetValue(key, out raw)) return null;
            long value = raw is int ? (int)raw : raw is long ? (long)raw : -1;
            return value >= 0 && value <= int.MaxValue ? (long?)value : null;
        }
        private static bool? ReadBool(Dictionary<string, object> row, string key)
        {
            object raw;
            return row != null && row.TryGetValue(key, out raw) && raw is bool ? (bool?)raw : null;
        }
    }
}
