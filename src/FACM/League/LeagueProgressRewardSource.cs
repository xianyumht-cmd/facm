using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace FACM.League
{
    internal sealed class LeagueProgressTrackDefinition
    {
        internal string Id, Name, Prerequisite;
        internal bool Locked;
    }

    internal sealed class LeagueProgressTrackState
    {
        internal long Counter;
        internal LeagueProgressMilestone[] Milestones;
    }

    internal sealed class LeagueProgressMilestone
    {
        internal string GroupId;
        internal long Required;
        internal bool Visible;
        internal string[] Boons;
    }

    internal sealed class LeagueProgressSelection
    {
        internal string GrantId, GroupId, Fingerprint, Label;
        internal string[] RewardIds;
    }

    internal sealed class LeagueProgressGrant
    {
        internal string Id, GroupId, Status, Title;
        internal LeagueProgressSelection Selection;
    }

    // Kiwi Hub 16.23: static track definitions, counters, reward options and actual pending grants.
    internal static class LeagueProgressRewardSource
    {
        internal const string ConfigPath = "/lol-game-data/assets/v1/kiwi-hub.json";
        internal const string GroupsPath = "/lol-rewards/v1/groups";
        internal const string GrantsPath = "/lol-rewards/v1/grants";
        internal const string SelectPath = "/lol-rewards/v1/select-bulk";
        internal const string Pending = "PENDING_SELECTION";
        internal const int MaxTracks = 16, MaxGroups = 128, MaxRewardIds = 1024;
        private const int MaxJsonBytes = 4 * 1024 * 1024;

        internal static string RegisterPath(string id) { return "/lol-reward-track/register/" + id; }
        internal static string CounterPath(string id) { return "/lol-progression/v1/groups/" + id + "/instanceData"; }
        internal static string ItemsPath(string id) { return "/lol-reward-track/" + id + "/reward-track/items"; }

        private static object Json(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > MaxJsonBytes) return null;
            try { return Serializer().DeserializeObject(Encoding.UTF8.GetString(bytes)); }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }
        private static JavaScriptSerializer Serializer() { return new JavaScriptSerializer { MaxJsonLength = MaxJsonBytes }; }
        private static object Field(Dictionary<string, object> row, string key)
        { return row != null && row.TryGetValue(key, out var value) ? value : null; }
        private static Dictionary<string, object> Object(Dictionary<string, object> row, string key)
        { return Field(row, key) as Dictionary<string, object>; }
        private static Dictionary<string, object>[] Rows(object raw, int max)
        {
            var items = raw as object[];
            return items != null && items.Length <= max && items.All(x => x is Dictionary<string, object>) ?
                items.Cast<Dictionary<string, object>>().ToArray() : null;
        }
        private static string Text(Dictionary<string, object> row, string key, int max = 128)
        {
            var value = Field(row, key) as string;
            return !string.IsNullOrWhiteSpace(value) && value.Length <= max && !value.Any(char.IsControl) ? value : null;
        }
        private static string Id(Dictionary<string, object> row, string key)
        {
            var value = Text(row, key);
            return LeagueLobbyRoomService.SafeSegment(value) ? value : null;
        }
        private static long? Count(Dictionary<string, object> row, string key)
        {
            var raw = Field(row, key);
            long value = raw is int ? (int)raw : raw is long ? (long)raw : -1;
            return value >= 0 && value <= int.MaxValue ? (long?)value : null;
        }

        internal static LeagueProgressTrackDefinition[] ParseDefinitions(byte[] bytes)
        {
            var roots = Rows(Json(bytes), 32);
            if (roots == null || roots.Length == 0) return null;
            var root = roots[0];
            var main = Id(Object(root, "progressTrack"), "id");
            var groups = Rows(Field(Object(root, "modesObjectiveGroupList"), "ModesObjectiveGroups"), MaxTracks - 1);
            if (main == null || groups == null) return null;
            var seen = new HashSet<string>(StringComparer.Ordinal) { main };
            var result = new List<LeagueProgressTrackDefinition>
            {
                new LeagueProgressTrackDefinition { Id = main, Name = "总进度" }
            };
            foreach (var group in groups)
            {
                var display = Object(group, "displayData");
                var id = Id(Object(display, "progressTrack"), "id");
                var locked = Field(group, "locked");
                var prerequisite = Field(group, "prerequisiteBoon");
                var boon = Id(prerequisite as Dictionary<string, object>, "id");
                if (id == null || !seen.Add(id) || locked != null && !(locked is bool) ||
                    prerequisite != null && boon == null) return null;
                result.Add(new LeagueProgressTrackDefinition { Id = id,
                    Name = Text(display, "name", 160) ?? "进度轨道 " + result.Count,
                    Locked = locked is bool && (bool)locked, Prerequisite = boon });
            }
            return result.ToArray();
        }

        internal static LeagueProgressTrackState ParseTrack(byte[] counterBytes, byte[] itemsBytes)
        {
            var counters = Rows(Field(Json(counterBytes) as Dictionary<string, object>, "counters"), 128);
            var count = counters == null || counters.Length == 0 ? null : Count(counters[0], "counterValue");
            var items = Rows(Json(itemsBytes), 512);
            if (!count.HasValue || items == null) return null;
            var milestones = new List<LeagueProgressMilestone>();
            foreach (var item in items)
            {
                var required = Count(item, "progressRequired");
                var options = Rows(Field(item, "rewardOptions"), 128);
                var group = options == null || options.Length == 0 ? null : Id(options[0], "rewardGroupId");
                if (!required.HasValue || required <= 0 || group == null) return null;
                milestones.Add(new LeagueProgressMilestone { GroupId = group, Required = required.Value,
                    Visible = !string.IsNullOrWhiteSpace(Field(options[0], "thumbIconPath") as string),
                    Boons = options.Select(x => Id(x, "rewardItemId")).Where(x => x != null).Distinct(StringComparer.Ordinal).ToArray() });
            }
            return new LeagueProgressTrackState { Counter = count.Value, Milestones = milestones.ToArray() };
        }

        private static string[] RewardIds(Dictionary<string, object>[] rows)
        {
            if (rows == null || rows.Length == 0) return null;
            var ids = rows.Select(x => Id(x, "id")).ToArray();
            return ids.All(x => x != null) && ids.Distinct(StringComparer.Ordinal).Count() == ids.Length ? ids : null;
        }

        internal static Dictionary<string, LeagueProgressGrant> ParseGrants(byte[] bytes)
        {
            var rows = Rows(Json(bytes), 10000);
            if (rows == null) return null;
            var grants = new Dictionary<string, LeagueProgressGrant>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                var info = Object(row, "info");
                var id = Id(info, "id");
                var group = Id(info, "rewardGroupId");
                var status = Text(info, "status", 64);
                if (id == null || group == null || status == null || grants.ContainsKey(id)) return null;
                var rewards = Rows(Field(Object(row, "rewardGroup"), "rewards"), 128);
                var ids = RewardIds(rewards);
                var selection = ids == null || status != Pending ? null : new LeagueProgressSelection
                {
                    GrantId = id, GroupId = group, RewardIds = ids,
                    Fingerprint = Serializer().Serialize(new { id, group, rewards }),
                    Label = string.Join(" · ", rewards.Select(x => Text(Object(x, "localizations"), "title", 160) ??
                        Text(x, "itemType", 64) ?? Id(x, "id")).Take(8))
                };
                grants.Add(id, new LeagueProgressGrant { Id = id, GroupId = group, Status = status, Selection = selection,
                    Title = Text(Object(Object(row, "rewardGroup"), "localizations"), "title", 160) });
            }
            return grants;
        }

        internal static Dictionary<string, string[]> ParseGroups(byte[] bytes)
        {
            var rows = Rows(Json(bytes), 10000);
            if (rows == null) return null;
            var result = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                var id = Id(row, "id");
                if (id == null || result.ContainsKey(id)) return null;
                result.Add(id, RewardIds(Rows(Field(row, "rewards"), 128)));
            }
            return result;
        }

        internal static bool ValidSelections(LeagueProgressSelection[] rows)
        {
            return rows != null && rows.Length > 0 && rows.Length <= MaxGroups && rows.All(x => x != null &&
                LeagueLobbyRoomService.SafeSegment(x.GrantId) && LeagueLobbyRoomService.SafeSegment(x.GroupId) &&
                x.RewardIds != null && x.RewardIds.Length > 0 && x.RewardIds.Length <= 128 &&
                x.RewardIds.All(LeagueLobbyRoomService.SafeSegment) &&
                x.RewardIds.Distinct(StringComparer.Ordinal).Count() == x.RewardIds.Length) &&
                rows.Select(x => x.GrantId).Distinct(StringComparer.Ordinal).Count() == rows.Length &&
                rows.Select(x => x.GroupId).Distinct(StringComparer.Ordinal).Count() == rows.Length &&
                rows.Sum(x => x.RewardIds.Length) <= MaxRewardIds;
        }

        internal static LeagueRewardDetail[] BuildGrantCatalog(Dictionary<string, LeagueProgressGrant> grants,
            HashSet<string> trackGroups, HashSet<string> pending, int capacity, out int total)
        {
            total = 0;
            if (grants == null) return null;
            var matches = grants.Values.Where(x => x.Status == Pending && !trackGroups.Contains(x.GroupId))
                .OrderBy(x => x.Title ?? x.GroupId, StringComparer.Ordinal).ThenBy(x => x.Id, StringComparer.Ordinal).ToArray();
            total = matches.Length;
            return matches.Take(Math.Max(0, capacity)).Select(x => new LeagueRewardDetail
            {
                Name = x.Title ?? "奖励组 " + x.GroupId, Category = "待选奖励",
                Status = pending.Contains(x.Id) ? "领取结果待核对" : x.Selection == null ? "奖励明细待核对" : "待选择 · 请在游戏大厅领取",
                Progress = "奖励 " + (x.Selection == null ? "数量未知" : x.Selection.RewardIds.Length + " 项"),
                Reward = x.Selection?.Label
            }).ToArray();
        }

        internal static LeagueRewardDetail[] BuildRows(LeagueProgressTrackDefinition[] definitions,
            Dictionary<string, LeagueProgressTrackState> states, Dictionary<string, LeagueProgressGrant> grants,
            Dictionary<string, string[]> groups, HashSet<string> pending, int remaining)
        {
            if (definitions == null || states == null) return null;
            var reachedBoons = new HashSet<string>(states.Values.Where(x => x != null).SelectMany(x =>
                x.Milestones.Where(m => m.Required <= x.Counter).SelectMany(m => m.Boons)), StringComparer.Ordinal);
            var byGroup = grants?.Values.ToLookup(x => x.GroupId, StringComparer.Ordinal);
            var result = new List<LeagueRewardDetail>();
            foreach (var definition in definitions)
            {
                states.TryGetValue(definition.Id, out var state);
                var row = new LeagueRewardDetail { Name = definition.Name, Category = "进度奖励", ProgressTrackId = definition.Id,
                    Status = "数据不可用" };
                result.Add(row);
                if (state == null) continue;
                row.Progress = state.Counter.ToString();
                if (definition.Locked || definition.Prerequisite != null && !reachedBoons.Contains(definition.Prerequisite))
                { row.Status = "未解锁"; continue; }
                if (byGroup == null || groups == null) continue;
                var selections = new List<LeagueProgressSelection>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var uncertain = false;
                var invalid = false;
                foreach (var milestone in state.Milestones.Where(x => x.Visible && x.Required <= state.Counter))
                {
                    if (!seen.Add(milestone.GroupId)) { invalid = true; break; }
                    var matches = byGroup[milestone.GroupId].ToArray();
                    if (matches.Length == 0) { uncertain = true; continue; }
                    if (matches.Length != 1) { invalid = true; break; }
                    var grant = matches[0];
                    if (grant.Status != Pending) continue;
                    if (grant.Selection == null || !groups.TryGetValue(milestone.GroupId, out var groupIds) || groupIds == null ||
                        !new HashSet<string>(groupIds, StringComparer.Ordinal).SetEquals(grant.Selection.RewardIds))
                    { invalid = true; break; }
                    selections.Add(grant.Selection);
                }
                var selected = selections.ToArray();
                row.Reward = selected.Length == 0 ? null : string.Join(" · ", selected.Select(x => x.Label).Take(6)) +
                    (selected.Length > 6 ? " · 另 " + (selected.Length - 6) + " 组" : "");
                if (invalid || selected.Length > 0 && !ValidSelections(selected)) { row.Status = "奖励明细待核对"; continue; }
                if (selected.Length == 0) { row.Status = uncertain ? "部分领取状态未知" : "暂无待领取奖励"; continue; }
                if (selected.Length > remaining || selected.Any(x => pending.Contains(x.GrantId)))
                { row.Status = "领取结果待核对"; continue; }
                row.Status = "可领取 " + selected.Length + " 组" + (uncertain ? " · 部分状态未知" : "");
                row.ProgressSelections = selected;
                row.ProgressClaimKey = Serializer().Serialize(new { definition.Id, state.Counter,
                    groups = selected.Select(x => new { x.GrantId, x.GroupId, x.Fingerprint }).ToArray() });
            }
            return result.ToArray();
        }
    }
}
