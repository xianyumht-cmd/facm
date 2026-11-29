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
        internal string LootId;
        internal bool? IsNew;
        public override string ToString()
        {
            return Name + " · " + Category + (Count.HasValue ? " ×" + Count.Value : Progress == null ? " · 数量未知" : "") +
                (Progress == null ? "" : " · " + Progress) + " · " + Status + (Reward == null ? "" : " · " + Reward);
        }
    }

    internal sealed class LeagueRewardsOverview
    {
        public static readonly LeagueRewardsOverview Unavailable = new LeagueRewardsOverview { Available = false };
        internal LeagueClientSession Owner;
        internal string Account, Phase;
        internal bool CanRefresh { get { return Owner != null && LeagueDynamicMessageService.SafePuuid(Account) && (Phase == "Lobby" || Phase == "None"); } }
        internal bool CanAcknowledge(LeagueRewardDetail row) { return CanRefresh && !LootDetailsLimited && row != null && Loot != null &&
            Loot.Contains(row) && row.Count > 0 && row.IsNew == true && LeagueLobbyRoomService.SafeSegment(row.LootId); }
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
                    (LootDetailsLimited || MissionDetailsLimited ? " · 明细受限" : "");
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

    internal enum LeagueLootAction { Refresh, Acknowledge }

    internal interface ILeagueLootWriteApi
    {
        Task<LeagueClientWriteResponse> TryApplyLootAsync(LeagueLootAction action, string id,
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
                    case "confirmed": return "已清除新增标记";
                    case "already": return "新增标记已清除";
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
        private LeagueClientSession _pendingOwner;
        private string _pendingAccount, _pendingId;
        private long? _pendingCount;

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
            { ClearPending(); return; }
            if (observed == null || !observed.LootAvailable || observed.LootDetailsLimited) return;
            var row = Find(observed, _pendingId);
            if (row == null || row.IsNew == false || row.Count.HasValue && row.Count != _pendingCount) ClearPending();
        }
        private void ClearPending()
        { _pendingOwner = null; _pendingAccount = _pendingId = null; _pendingCount = null; }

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
            LeagueRewardDetail selected, CancellationToken token)
        {
            await _gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (!Current(expected) || action != LeagueLootAction.Refresh && action != LeagueLootAction.Acknowledge ||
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
                                return Result("already", await ReadBack(expected, ct).ConfigureAwait(false));
                            if (PendingAccount(expected)) return Result("unverified");
                            _pendingOwner = expected.Owner; _pendingAccount = expected.Account; _pendingId = id; _pendingCount = row.Count;
                        }
                        ct.ThrowIfCancellationRequested();
                        var response = await _writer.TryApplyLootAsync(action, id, expected.Owner, ct).ConfigureAwait(false);
                        if (response != null && response.StatusCode >= 400 && response.StatusCode < 500 && response.StatusCode != 408)
                        {
                            if (id != null) ClearPending();
                            return Result("rejected");
                        }
                        var observed = await ReadBack(expected, ct).ConfigureAwait(false);
                        if (observed == null || !observed.LootAvailable) return Result("unverified", observed);
                        ReconcilePending(expected, observed);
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

        private static LeagueRewardDetail Find(LeagueRewardsOverview data, string id)
        {
            return data != null && !data.LootDetailsLimited && data.Loot != null ?
                data.Loot.SingleOrDefault(x => x.LootId == id) : null;
        }
        private async Task<LeagueRewardsOverview> ReadBack(LeagueRewardsOverview expected, CancellationToken token)
        {
            if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            var result = await _overview.ReadAsync(token).ConfigureAwait(false);
            if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            result.Owner = expected.Owner; result.Account = expected.Account; result.Phase = expected.Phase;
            return result;
        }
    }

    internal sealed class LeagueRewardsOverviewService
    {
        internal const string PlayerLootPath = "/lol-loot/v1/player-loot";
        internal const string RefreshPath = "/lol-loot/v1/refresh";
        internal const string MissionsPath = "/lol-missions/v1/missions";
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
                    var count = ReadCount(entry, "count");
                    var type = ReadString(entry, "type", 64);
                    var status = ReadString(entry, "redeemableStatus", 64);
                    var isNew = ReadBool(entry, "isNew");
                    if (!count.HasValue) countsKnown = false;
                    else { units += count.Value; if (count.Value > 0) kinds++; }
                    if (!count.HasValue || status != "REDEEMABLE" && status != "REDEEMABLE_RENTAL" &&
                        status != "NOT_REDEEMABLE" && status != "NOT_REDEEMABLE_RENTAL" &&
                        status != "ALREADY_OWNED" && status != "ALREADY_RENTED" &&
                        status != "CHAMPION_NOT_OWNED" && status != "SKIN_NOT_OWNED") redeemKnown = false;
                    else if (status == "REDEEMABLE" && count.Value > 0) redeemable++;
                    if (!isNew.HasValue || !count.HasValue) newKnown = false;
                    else if (isNew.Value && count.Value > 0) newItems++;
                    // Loot ownership is not an entitlement catalog; do not infer owned skins.
                    if (count == 0) continue;
                    details.Add(new LeagueRewardDetail { Name = ReadString(entry, "localizedName", 160) ?? id,
                        Category = LootCategory(type), Count = count, Status = LootStatus(status, isNew), LootId = id, IsNew = isNew });
                }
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
