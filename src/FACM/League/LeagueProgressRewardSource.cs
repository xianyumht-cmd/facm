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
        internal LeagueGenericGrantChoice Choice;
        internal string[] SelectedIds;
    }

    internal sealed class LeagueGenericGrantFollowup
    {
        internal LeagueProgressSelection Selection;
        internal string Title, TerminalState;
        internal long Order;
    }

    internal sealed class LeagueGenericGrantChoice
    {
        internal string GrantId, GroupId, GroupKey, ChoiceKey;
        internal int Minimum, Maximum;
        internal bool AllRewards;
        internal string[] RewardIds, Labels;

        internal LeagueProgressSelection Select(IReadOnlyDictionary<int, int> choices)
        {
            if (choices == null || RewardIds == null || Labels == null || Labels.Length != RewardIds.Length ||
                AllRewards && (Minimum != RewardIds.Length || Maximum != RewardIds.Length || choices.Count != RewardIds.Length) ||
                choices.Count < Minimum || choices.Count > Maximum ||
                choices.Any(x => x.Key < 1 || x.Key > RewardIds.Length || x.Value != 1)) return null;
            var ordered = choices.Keys.OrderBy(x => x).ToArray();
            var selection = new LeagueProgressSelection { GrantId = GrantId, GroupId = GroupId, Fingerprint = ChoiceKey,
                RewardIds = ordered.Select(x => RewardIds[x - 1]).ToArray(),
                Label = string.Join(" · ", ordered.Take(8).Select(x => Labels[x - 1])) +
                    (ordered.Length > 8 ? " · 另 " + (ordered.Length - 8) + " 项" : "") };
            return LeagueProgressRewardSource.ValidSelections(new[] { selection }) ? selection : null;
        }
    }

    // Kiwi Hub 16.23: static track definitions, counters, reward options and actual pending grants.
    internal static class LeagueProgressRewardSource
    {
        internal const string ConfigPath = "/lol-game-data/assets/v1/kiwi-hub.json";
        internal const string GroupsPath = "/lol-rewards/v1/groups";
        internal const string GrantsPath = "/lol-rewards/v1/grants";
        internal const string SelectPath = "/lol-rewards/v1/select-bulk";
        internal static string SingleSelectPath(string id) { return GrantsPath + "/" + id + "/select"; }
        internal const string Pending = "PENDING_SELECTION";
        internal const string EventsPath = "/lol-event-hub/v1/events";
        internal const int MaxEvents = 128, MaxEventCatalog = 10000, EventPageSize = 16;
        private static readonly HashSet<string> EventRewardTypes = new HashSet<string>(StringComparer.Ordinal)
        { "kEventShop", "kHallOfLegends", "kSeasonPass", "kActivityCenterMilestones", "kDemaciaPass" };

        internal static string EventRewardPath(string id, bool claim)
        {
            return LeagueLobbyRoomService.SafeSegment(id) ? EventsPath + "/" + id + "/reward-track/" +
                (claim ? "claim-all" : "unclaimed-rewards") : null;
        }

        internal static LeagueRewardDetail[] ParseEvents(byte[] bytes)
        {
            var rows = Rows(Json(bytes), MaxEventCatalog);
            if (rows == null) return null;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var result = new List<LeagueRewardDetail>();
            foreach (var row in rows)
            {
                var id = Id(row, "eventId");
                if (id == null)
                {
                    var numeric = Count(row, "eventId");
                    if (numeric > 0) id = numeric.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
                if (!LeagueLobbyRoomService.SafeSegment(id) || !seen.Add(id)) return null;
                var info = Object(row, "eventInfo");
                var type = Text(info, "eventType", 64);
                if (type == null || !EventRewardTypes.Contains(type)) continue;
                // A count-only claim is scoped to the exact event identity and observed definition.
                var key = Serializer().Serialize(new { id, type, start = Field(info, "startDate"), end = Field(info, "endDate"),
                    subtype = Text(info, "seasonPassSubType", 64) });
                result.Add(new LeagueRewardDetail { EventId = id, EventKey = key, Category = "活动奖励",
                    Name = Text(info, "localizedShortName", 160) ?? "活动 " + id, Status = "待领取数量未知" });
            }
            return result.OrderBy(x => x.EventId, StringComparer.Ordinal).ToArray();
        }

        internal const int EventDetailPageSize = 100, MaxEventDetailRows = 10000;

        internal static string EventTrackPath(string id, string resource)
        {
            if (!LeagueLobbyRoomService.SafeSegment(id) ||
                !new[] { "progress", "items", "bonus-progress", "bonus-items", "xp" }.Contains(resource)) return null;
            return EventsPath + "/" + id + "/reward-track/" + resource;
        }

        internal static LeagueRewardDetail[] ParseEventTrack(byte[] bytes, bool bonus, out bool partial)
        {
            partial = false;
            var tiers = Json(bytes) as object[];
            if (tiers == null) { partial = true; return null; }
            var result = new List<LeagueRewardDetail>();
            partial = tiers.Length > MaxEventDetailRows;
            foreach (var rawTier in tiers.Take(MaxEventDetailRows))
            {
                var tier = rawTier as Dictionary<string, object>;
                var threshold = Count(tier, "threshold");
                if (!threshold.HasValue)
                {
                    var raw = Text(tier, "threshold", 16);
                    if (long.TryParse(raw, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value) &&
                        value >= 0 && value <= int.MaxValue) threshold = value;
                }
                var options = Field(tier, "rewardOptions") as object[];
                if (!threshold.HasValue || options == null || options.Length == 0) { partial = true; continue; }
                if (options.Length > 128) partial = true;
                foreach (var rawOption in options.Take(128))
                {
                    if (result.Count >= MaxEventDetailRows) { partial = true; return result.ToArray(); }
                    var option = rawOption as Dictionary<string, object>;
                    var type = Text(option, "rewardItemType", 64);
                    var item = Id(option, "rewardItemId");
                    var number = Count(option, "rewardItemId");
                    if (item == null && number.HasValue) item = number.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    var state = Text(option, "state", 32);
                    if (type == null || item == null) { partial = true; continue; }
                    var label = Text(option, "rewardName", 160) ?? type + " " + item;
                    var description = Text(option, "rewardDescription", 480);
                    if (description != null && (description.Contains("<") || description.Contains(">"))) description = null;
                    var status = state == "Locked" ? "未解锁" : state == "Unlocked" ? "已解锁" : state == "Unselected" ? "待选择" :
                        state == "Selected" ? "已选择（非到账证明）" : null;
                    if (status == null) partial = true;
                    result.Add(new LeagueRewardDetail { Name = label, Category = bonus ? "额外奖励" : "活动奖励",
                        Progress = "等级 " + threshold.Value, Status = status ?? "状态未知", Reward = description });
                }
            }
            return result.ToArray();
        }

        internal static string ParseEventTrackProgress(byte[] bytes)
        {
            var row = Json(bytes) as Dictionary<string, object>;
            var level = Count(row, "level"); var total = Count(row, "totalLevels");
            return level.HasValue && total.HasValue && level <= total ? "等级 " + level.Value + "/" + total.Value : null;
        }

        internal static string ParseEventTrackXp(byte[] bytes)
        {
            var row = Json(bytes) as Dictionary<string, object>;
            var level = Count(row, "currentLevel"); var current = Count(row, "currentLevelXP"); var total = Count(row, "totalLevelXP");
            return level.HasValue && current.HasValue && total > 0 ? "等级 " + level.Value + " · 经验 " + current.Value + "/" + total.Value : null;
        }

        internal static long? ParseEventRewardCount(byte[] bytes)
        {
            return Count(Json(bytes) as Dictionary<string, object>, "rewardsCount");
        }
        internal const int MaxTracks = 16, MaxGroups = 128, MaxRewardIds = 1024, MaxObservedGrants = 10000;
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

        private static string[] SelectedRewardIds(Dictionary<string, object> info)
        {
            var raw = Field(info, "selectedIds") as object[];
            if (raw == null || raw.Length > 128 || raw.Any(x => !(x is string) || !LeagueLobbyRoomService.SafeSegment((string)x))) return null;
            var ids = raw.Cast<string>().ToArray();
            return ids.Distinct(StringComparer.Ordinal).Count() == ids.Length ? ids : null;
        }

        // The shared-components bridge forwards a SelectionRequestDTO. The supplemental API schema
        // defines the SELECTION strategy and explicit min/max bounds; never guess them from row count.
        private static LeagueGenericGrantChoice ParseGenericGroup(Dictionary<string, object> group)
        {
            var id = Id(group, "id");
            var children = Field(group, "childRewardGroupIds") as object[];
            var strategy = Object(group, "selectionStrategyConfig");
            var minimum = Count(strategy, "minSelectionsAllowed"); var maximum = Count(strategy, "maxSelectionsAllowed");
            var rewards = Rows(Field(group, "rewards"), 128);
            var ids = RewardIds(rewards);
            var strategyName = Text(group, "rewardStrategy");
            var all = strategyName == "ALL";
            if (id == null || !Equals(Field(group, "active"), true) || (strategyName != "SELECTION" && !all) ||
                children == null || children.Length != 0 || ids == null) return null;
            if (all)
            {
                // No discretionary selection: submit every observed reward identity.
                // Contradictory explicit selection bounds must not authorize a write.
                if (strategy != null && (minimum != ids.Length || maximum != ids.Length)) return null;
                if (strategy == null && Field(group, "selectionStrategyConfig") != null) return null;
                minimum = maximum = ids.Length;
            }
            if (!minimum.HasValue || !maximum.HasValue || minimum < 1 || maximum < minimum || maximum > ids.Length) return null;
            var labels = new List<string>();
            var signatures = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var reward in rewards)
            {
                var rewardId = Id(reward, "id"); var quantity = Count(reward, "quantity");
                var rawItem = Field(reward, "itemId");
                var item = Text(reward, "itemId");
                var numericItem = Count(reward, "itemId");
                if (item == null && numericItem.HasValue) item = numericItem.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var type = Text(reward, "itemType", 64);
                var source = Text(reward, "fulfillmentSource");
                if (rawItem != null && item == null || Field(reward, "itemType") != null && type == null ||
                    Field(reward, "fulfillmentSource") != null && source == null) return null;
                var label = Text(Object(reward, "localizations"), "title", 160) ?? (item != null && type != null ? type + " " + item : null);
                if (!quantity.HasValue || quantity <= 0 || label == null) return null;
                labels.Add(label + " ×" + quantity.Value);
                signatures.Add(rewardId, Serializer().Serialize(new { rewardId, item = rawItem, type, quantity, label, source }));
            }
            var key = Serializer().Serialize(new { id, strategyName, minimum, maximum, rewards = signatures.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Value).ToArray() });
            return new LeagueGenericGrantChoice { GroupId = id, GroupKey = key, Minimum = (int)minimum.Value, Maximum = (int)maximum.Value,
                RewardIds = ids, Labels = labels.ToArray(), AllRewards = all };
        }

        internal static Dictionary<string, LeagueGenericGrantChoice> ParseGenericGroups(byte[] bytes)
        {
            var rows = Rows(Json(bytes), 10000);
            if (rows == null) return null;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var result = new Dictionary<string, LeagueGenericGrantChoice>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                var id = Id(row, "id");
                if (id == null || !seen.Add(id)) return null;
                var choice = ParseGenericGroup(row);
                if (choice != null) result.Add(id, choice);
            }
            return result;
        }

        internal static string GenericGrantState(LeagueProgressGrant grant, LeagueProgressSelection selected)
        {
            if (grant == null || selected == null || grant.Id != selected.GrantId || grant.GroupId != selected.GroupId) return null;
            if (grant.Status == "FAILED") return "grant-failed";
            if (grant.SelectedIds == null || !new HashSet<string>(grant.SelectedIds, StringComparer.Ordinal).SetEquals(selected.RewardIds)) return null;
            return grant.Status == "FULFILLED" ? "grant-fulfilled" : grant.Status == "PENDING_FULFILLMENT" ? "grant-submitted" : null;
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
                var selectedIds = SelectedRewardIds(info);
                var selection = ids == null || status != Pending || info.ContainsKey("selectedIds") && selectedIds?.Length != 0 ? null : new LeagueProgressSelection
                {
                    GrantId = id, GroupId = group, RewardIds = ids,
                    Fingerprint = Serializer().Serialize(new { id, group, rewards }),
                    Label = string.Join(" · ", rewards.Select(x => Text(Object(x, "localizations"), "title", 160) ??
                        Text(x, "itemType", 64) ?? Id(x, "id")).Take(8))
                };
                var choice = status == Pending && selectedIds != null && selectedIds.Length == 0 ? ParseGenericGroup(Object(row, "rewardGroup")) : null;
                if (choice != null && choice.GroupId == group)
                {
                    choice.GrantId = id;
                    choice.ChoiceKey = Serializer().Serialize(new { id, choice.GroupKey, choice.RewardIds });
                }
                else choice = null;
                grants.Add(id, new LeagueProgressGrant { Id = id, GroupId = group, Status = status, Selection = selection,
                    Title = Text(Object(Object(row, "rewardGroup"), "localizations"), "title", 160), SelectedIds = selectedIds, Choice = choice });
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

        private static LeagueRewardDetail FollowupRow(LeagueGenericGrantFollowup entry, Dictionary<string, LeagueProgressGrant> grants)
        {
            LeagueProgressGrant grant = null;
            grants?.TryGetValue(entry.Selection.GrantId, out grant);
            var state = GenericGrantState(grant, entry.Selection);
            var status = state == "grant-submitted" ? "奖励发放中" : "领取结果待核对";
            if (entry.TerminalState != null)
            {
                status = entry.TerminalState == "grant-fulfilled" ? "已发放（服务端状态）" : "奖励发放失败";
                if (state != entry.TerminalState) status += " · 当前状态待核对";
            }
            return new LeagueRewardDetail { Name = entry.Title ?? "奖励组 " + entry.Selection.GroupId,
                Category = "奖励结果", Status = status, Progress = "已提交 " + entry.Selection.RewardIds.Length + " 项",
                Reward = entry.Selection.Label };
        }

        internal static LeagueGenericGrantChoice ConfirmGenericChoice(LeagueProgressGrant grant, HashSet<string> trackGroups,
            Dictionary<string, LeagueGenericGrantChoice> confirmedGroups, bool completeTrackDiscovery)
        {
            return grant?.Choice != null && grant.Status == Pending && completeTrackDiscovery && trackGroups != null && !trackGroups.Contains(grant.GroupId) &&
                confirmedGroups != null && confirmedGroups.TryGetValue(grant.GroupId, out var group) && group.GroupKey == grant.Choice.GroupKey ? grant.Choice : null;
        }

        internal static LeagueRewardDetail[] BuildGrantCatalog(Dictionary<string, LeagueProgressGrant> grants,
            HashSet<string> trackGroups, HashSet<string> pending, int capacity, out int total,
            Dictionary<string, LeagueGenericGrantChoice> confirmedGroups = null, bool completeTrackDiscovery = false, int remaining = 0,
            Dictionary<string, LeagueGenericGrantFollowup> followups = null, int offset = 0)
        {
            var history = followups == null ? Array.Empty<LeagueGenericGrantFollowup>() : followups.Values
                .OrderBy(x => x.TerminalState != null).ThenByDescending(x => x.Order).ToArray();
            total = history.Length;
            if (grants == null && history.Length == 0) return null;
            var matches = grants == null ? Array.Empty<LeagueProgressGrant>() : grants.Values
                .Where(x => x.Status == Pending && !trackGroups.Contains(x.GroupId) && (followups == null || !followups.ContainsKey(x.Id)))
                .OrderBy(x => x.Title ?? x.GroupId, StringComparer.Ordinal).ThenBy(x => x.Id, StringComparer.Ordinal).ToArray();
            total += matches.Length;
            offset = Math.Max(0, offset);
            var rows = history.Skip(offset).Take(Math.Max(0, capacity)).Select(x => FollowupRow(x, grants)).ToArray();
            return rows.Concat(matches.Skip(Math.Max(0, offset - history.Length)).Take(Math.Max(0, capacity - rows.Length)).Select(x =>
            {
                var choice = !pending.Contains(x.Id) && remaining > 0 ?
                    ConfirmGenericChoice(x, trackGroups, confirmedGroups, completeTrackDiscovery) : null;
                return new LeagueRewardDetail
                {
                    Name = x.Title ?? "奖励组 " + x.GroupId, Category = "待选奖励",
                    Status = pending.Contains(x.Id) ? "领取结果待核对" : choice != null ? choice.AllRewards ? "可领取全部 " + choice.Maximum + " 项" :
                        "可选 " + choice.Minimum + "–" + choice.Maximum + " 项" :
                        x.Selection == null ? "奖励明细待核对" : "待选择 · 请在游戏大厅领取",
                    Progress = "奖励 " + (x.Selection == null ? "数量未知" : x.Selection.RewardIds.Length + " 项"),
                    Reward = x.Selection?.Label, GenericChoice = choice, GrantInspectId = x.Id, GrantInspectGroup = x.GroupId
                };
            })).ToArray();
        }

        private const int GrantDetailLimit = 500, GrantDetailDepth = 8;

        private static string[] GroupChildren(Dictionary<string, object> group)
        {
            var raw = Field(group, "childRewardGroupIds") as object[];
            if (raw == null || raw.Length > MaxGroups || raw.Any(x => !(x is string) || !LeagueLobbyRoomService.SafeSegment((string)x))) return null;
            var ids = raw.Cast<string>().ToArray();
            return ids.Distinct(StringComparer.Ordinal).Count() == ids.Length ? ids : null;
        }

        private static Dictionary<string, Dictionary<string, object>> GroupDefinitions(byte[] bytes)
        {
            var rows = Rows(Json(bytes), MaxObservedGrants);
            if (rows == null) return null;
            var result = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                var id = Id(row, "id");
                if (id == null || result.ContainsKey(id)) return null;
                result.Add(id, row);
            }
            return result;
        }

        private static bool AddGrantDetail(List<LeagueRewardDetail> rows, LeagueRewardDetail row, ref bool limited)
        {
            if (rows.Count >= GrantDetailLimit) { limited = true; return false; }
            rows.Add(row); return true;
        }

        private static void GrantDetailIssue(List<LeagueRewardDetail> rows, string name, string status, ref bool limited)
        {
            limited = true;
            AddGrantDetail(rows, new LeagueRewardDetail { Name = name, Category = "奖励明细", Status = status, Progress = "仅供查看" }, ref limited);
        }

        // Only the selected pending grant is expanded; directory descendants are definitions, not granted items.
        internal static LeagueRewardDetail[] InspectGrant(byte[] grantBytes, byte[] groupBytes, string grantId, string groupId, out bool limited)
        {
            limited = false;
            if (!LeagueLobbyRoomService.SafeSegment(grantId) || !LeagueLobbyRoomService.SafeSegment(groupId)) return null;
            var grants = Rows(Json(grantBytes), MaxObservedGrants);
            var matches = grants?.Where(x => Id(Object(x, "info"), "id") == grantId).ToArray();
            if (matches == null || matches.Length != 1) return null;
            var info = Object(matches[0], "info");
            var root = Object(matches[0], "rewardGroup");
            if (Id(info, "rewardGroupId") != groupId || Text(info, "status", 64) != Pending || root == null ||
                Field(root, "id") != null && Id(root, "id") != groupId) return null;
            var groups = GroupDefinitions(groupBytes);
            var children = GroupChildren(root);
            Dictionary<string, object> definition = null;
            groups?.TryGetValue(groupId, out definition);
            var definedChildren = GroupChildren(definition);
            var directoryChildren = false;
            var conflictingChildren = children != null && definedChildren != null &&
                !new HashSet<string>(children, StringComparer.Ordinal).SetEquals(definedChildren);
            if (children == null && !root.ContainsKey("childRewardGroupIds") && definedChildren != null)
            {
                children = definedChildren; directoryChildren = true;
            }
            var rows = new List<LeagueRewardDetail>();
            AppendGrantGroup(rows, groups, root, groupId, null, conflictingChildren ? Array.Empty<string>() : children,
                directoryChildren, 0, new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal), ref limited);
            if (conflictingChildren)
                GrantDetailIssue(rows, "子奖励组", "奖励与目录定义不一致", ref limited);
            return rows.ToArray();
        }

        private static void AppendGrantGroup(List<LeagueRewardDetail> rows, Dictionary<string, Dictionary<string, object>> groups,
            Dictionary<string, object> group, string id, string parent, string[] children, bool directoryChildren, int depth,
            HashSet<string> path, HashSet<string> seen, ref bool limited)
        {
            if (depth > GrantDetailDepth) { GrantDetailIssue(rows, id, "子组层级超出查看范围", ref limited); return; }
            if (path.Contains(id)) { GrantDetailIssue(rows, id, "子组引用循环", ref limited); return; }
            if (group == null) { GrantDetailIssue(rows, id, "子组定义不可用", ref limited); return; }
            if (!seen.Add(id))
            {
                AddGrantDetail(rows, new LeagueRewardDetail { Name = id, Category = "子奖励组 · " + parent,
                    Status = "重复引用，内容已展示", Progress = "目录定义" }, ref limited);
                return;
            }
            path.Add(id);
            var name = Text(Object(group, "localizations"), "title", 160) ?? "奖励组 " + id;
            var strategy = Text(group, "rewardStrategy", 64);
            var status = strategy == "ALL" ? "全部奖励" : strategy == "RANDOM" ? "随机奖励" : strategy == "SELECTION" ? "选择奖励" : "策略未知";
            if (strategy != "ALL" && strategy != "RANDOM" && strategy != "SELECTION") limited = true;
            var bounds = Object(group, "selectionStrategyConfig");
            var minimum = Count(bounds, "minSelectionsAllowed"); var maximum = Count(bounds, "maxSelectionsAllowed");
            if (strategy == "SELECTION")
            {
                if (minimum.HasValue && maximum.HasValue && minimum <= maximum)
                    status += " · " + minimum.Value + "–" + maximum.Value + " 项";
                else { status += " · 选择数量未知"; limited = true; }
            }
            if (Field(group, "active") is bool active) status += active ? " · 启用" : " · 未启用";
            if (!AddGrantDetail(rows, new LeagueRewardDetail { Name = name, Category = parent == null ? "待选奖励组" : "子奖励组 · " + parent,
                Status = status, Progress = parent == null ? "当前奖励定义" + (directoryChildren ? " · 子组来自目录" : "") : "目录定义，非发放确认" }, ref limited))
            { path.Remove(id); return; }
            var rewards = Rows(Field(group, "rewards"), MaxGroups);
            if (rewards == null) GrantDetailIssue(rows, name, "奖励列表不可用", ref limited);
            else
            {
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var reward in rewards)
                {
                    var rewardId = Id(reward, "id");
                    if (rewardId == null || !ids.Add(rewardId))
                    { GrantDetailIssue(rows, name, "奖励身份无效或重复", ref limited); continue; }
                    var type = Text(reward, "itemType", 64);
                    var item = Text(reward, "itemId") ?? Count(reward, "itemId")?.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    var label = Text(Object(reward, "localizations"), "title", 160) ?? (type == null ? rewardId : type + " " + (item ?? rewardId));
                    var quantity = Count(reward, "quantity");
                    if (!quantity.HasValue) limited = true;
                    if (!AddGrantDetail(rows, new LeagueRewardDetail { Name = label, Category = name, Count = quantity,
                        Status = "奖励定义，非发放确认" }, ref limited)) break;
                }
            }
            if (children == null) GrantDetailIssue(rows, name, "子组列表不可用", ref limited);
            else foreach (var child in children)
            {
                if (rows.Count >= GrantDetailLimit) { limited = true; break; }
                Dictionary<string, object> childGroup = null;
                groups?.TryGetValue(child, out childGroup);
                AppendGrantGroup(rows, groups, childGroup, child, name, GroupChildren(childGroup), false, depth + 1, path, seen, ref limited);
            }
            path.Remove(id);
        }

        internal static LeagueRewardDetail[] BuildRows(LeagueProgressTrackDefinition[] definitions,
            Dictionary<string, LeagueProgressTrackState> states, Dictionary<string, LeagueProgressGrant> grants,
            Dictionary<string, string[]> groups, HashSet<string> pending, int remaining, HashSet<string> settled = null)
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
                var awaiting = false;
                var failed = false;
                var invalid = false;
                var regressed = false;
                foreach (var milestone in state.Milestones.Where(x => x.Visible && x.Required <= state.Counter))
                {
                    if (!seen.Add(milestone.GroupId)) { invalid = true; break; }
                    var matches = byGroup[milestone.GroupId].ToArray();
                    if (matches.Length == 0) { uncertain = true; continue; }
                    if (matches.Length != 1) { invalid = true; break; }
                    var grant = matches[0];
                    if (grant.Status != Pending)
                    {
                        awaiting |= pending.Contains(grant.Id) || grant.Status == "PENDING_FULFILLMENT";
                        failed |= grant.Status == "FAILED";
                        uncertain |= grant.Status != "PENDING_FULFILLMENT" && grant.Status != "FULFILLED" && grant.Status != "FAILED";
                        continue;
                    }
                    if (settled != null && settled.Contains(grant.Id)) { regressed = true; continue; }
                    if (grant.Selection == null || !groups.TryGetValue(milestone.GroupId, out var groupIds) || groupIds == null ||
                        !new HashSet<string>(groupIds, StringComparer.Ordinal).SetEquals(grant.Selection.RewardIds))
                    { invalid = true; break; }
                    selections.Add(grant.Selection);
                }
                var selected = selections.ToArray();
                row.Reward = selected.Length == 0 ? null : string.Join(" · ", selected.Select(x => x.Label).Take(6)) +
                    (selected.Length > 6 ? " · 另 " + (selected.Length - 6) + " 组" : "");
                if (regressed) { row.Status = "领取结果待核对"; continue; }
                if (invalid || selected.Length > 0 && !ValidSelections(selected)) { row.Status = "奖励明细待核对"; continue; }
                if (selected.Length == 0)
                {
                    row.Status = awaiting ? "领取结果待核对" : failed ? "奖励发放失败" : uncertain ? "部分领取状态未知" : "暂无待领取奖励";
                    continue;
                }
                if (selected.Length > remaining || selected.Any(x => pending.Contains(x.GrantId)))
                { row.Status = "领取结果待核对"; continue; }
                row.Status = "可领取 " + selected.Length + " 组" +
                    (awaiting ? " · 部分待核对" : failed ? " · 部分发放失败" : uncertain ? " · 部分状态未知" : "");
                row.ProgressSelections = selected;
                row.ProgressClaimKey = Serializer().Serialize(new { definition.Id, state.Counter,
                    groups = selected.Select(x => new { x.GrantId, x.GroupId, x.Fingerprint }).ToArray() });
            }
            return result.ToArray();
        }
    }
}
