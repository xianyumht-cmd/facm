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
        public override string ToString()
        {
            return Name + " · " + Category + (Count.HasValue ? " ×" + Count.Value : Progress == null ? " · 数量未知" : "") +
                (Progress == null ? "" : " · " + Progress) + " · " + Status + (Reward == null ? "" : " · " + Reward);
        }
    }

    internal sealed class LeagueRewardsOverview
    {
        public static readonly LeagueRewardsOverview Unavailable = new LeagueRewardsOverview { Available = false };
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

    internal sealed class LeagueRewardsOverviewService
    {
        internal const string PlayerLootPath = "/lol-loot/v1/player-loot";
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
                        Category = LootCategory(type), Count = count, Status = LootStatus(status, isNew) });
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
            switch (type)
            {
                case "CHAMPION": return "英雄战利品";
                case "CHAMPION_SKIN": case "SKIN": return "皮肤战利品";
                case "MATERIAL": return "材料";
                case "CURRENCY": return "货币";
                case "CHEST": return "宝箱";
                case "SUMMONER_ICON": return "头像";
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
