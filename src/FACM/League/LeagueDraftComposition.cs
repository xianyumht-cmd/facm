using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace FACM.League
{
    // Observation loss is not proof of another player's connection state or intent.
    internal sealed class LeagueDraftObservationHealth
    {
        private LeagueClientSession _owner;
        private bool _observed;
        private static readonly long LossThreshold = 6L * Stopwatch.Frequency;
        private long? _missingSince;
        private long _lastMissing;

        internal bool Observe(LeagueClientSession owner, bool inChampSelect, bool available, bool starting, long stamp)
        {
            if (!LeagueEncounterReplayService.SessionMatches(_owner, owner))
            {
                _owner = owner;
                _observed = false;
                _missingSince = null;
            }
            if (owner == null || !inChampSelect || starting)
            {
                _observed = false;
                _missingSince = null;
                return false;
            }
            if (available)
            {
                _observed = true;
                _missingSince = null;
                return false;
            }
            if (!_observed) return false;
            // A suspended observer cannot prove that data was missing between two distant polls.
            if (!_missingSince.HasValue || stamp < _lastMissing ||
                unchecked((ulong)stamp - (ulong)_lastMissing) > (ulong)LossThreshold)
                _missingSince = stamp;
            _lastMissing = stamp;
            return unchecked((ulong)stamp - (ulong)_missingSince.Value) >= (ulong)LossThreshold;
        }
    }

    internal sealed class LeagueDraftChampionTraits
    {
        internal string Damage { get; private set; }
        internal int? Durability { get; private set; }
        internal int? Control { get; private set; }

        internal static LeagueDraftChampionTraits Parse(int id, byte[] bytes)
        {
            if (id <= 0 || bytes == null || bytes.Length == 0 || bytes.Length > 1024 * 1024) return null;
            try
            {
                var root = new JavaScriptSerializer { MaxJsonLength = 1024 * 1024, RecursionLimit = 40 }
                    .DeserializeObject(new UTF8Encoding(false, true).GetString(bytes)) as Dictionary<string, object>;
                if (root == null || !root.TryGetValue("id", out var rawId) || !(rawId is int actual) || actual != id)
                    return null;
                var tactical = ObjectAt(root, "tacticalInfo");
                var playstyle = ObjectAt(root, "playstyleInfo");
                var damage = tactical != null && tactical.TryGetValue("damageType", out var raw) ? raw as string : null;
                switch (damage?.ToLowerInvariant())
                {
                    case "kphysical": case "physical": damage = "physical"; break;
                    case "kmagic": case "magic": case "kmagical": case "magical": damage = "magic"; break;
                    case "kmixed": case "mixed": damage = "mixed"; break;
                    default: damage = null; break;
                }
                var result = new LeagueDraftChampionTraits
                {
                    Damage = damage, Durability = Rating(playstyle, "durability"), Control = Rating(playstyle, "crowdControl")
                };
                return result.Damage != null || result.Durability.HasValue || result.Control.HasValue ? result : null;
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private static Dictionary<string, object> ObjectAt(Dictionary<string, object> parent, string key) =>
            parent != null && parent.TryGetValue(key, out var value) ? value as Dictionary<string, object> : null;

        private static int? Rating(Dictionary<string, object> value, string key) =>
            value != null && value.TryGetValue(key, out var raw) && raw is int number && number >= 1 && number <= 3
                ? (int?)number : null;
    }

    internal sealed class LeagueDraftRangeCatalog
    {
        private readonly Dictionary<int, int> _ranges;
        internal string Version { get; }
        internal LeagueDraftRangeCatalog(string version, Dictionary<int, int> ranges)
        {
            Version = version;
            _ranges = new Dictionary<int, int>(ranges);
        }
        internal int? Range(int id) => _ranges.TryGetValue(id, out var range) ? (int?)range : null;
    }

    // All counts are champion metadata proxies, not predictions of damage dealt or player performance.
    internal sealed class LeagueDraftComposition
    {
        internal string Summary { get; private set; }
        internal string Evidence { get; private set; }
        internal string Warnings { get; private set; }

        internal static List<LeagueLivePlayerRow> Roster(LeagueBenchQuickPickState state)
        {
            if (state == null || !state.SessionAvailable ||
                (!string.Equals(state.GameMode, "CLASSIC", StringComparison.OrdinalIgnoreCase) &&
                 !LeagueQueueModePolicy.IsBaseAram(state.QueueId, state.GameMode) &&
                 !LeagueQueueModePolicy.IsAramMayhem(state.QueueId, state.GameMode))) return null;
            var rows = state.Players.Where(p => p != null && p.Side == "ally").ToList();
            if (rows.Count == 0 || rows.Count > 5 || rows.Any(p => p.CellId < 0) ||
                rows.Select(p => p.CellId).Distinct().Count() != rows.Count) return null;
            return rows;
        }

        internal static string RosterKey(LeagueBenchQuickPickState state)
        {
            var roster = Roster(state);
            if (roster == null) return null;
            return state.QueueId.ToString(CultureInfo.InvariantCulture) + "|" + state.GameMode + "|" +
                string.Join(";", roster.OrderBy(p => p.CellId).Select(p =>
                    p.CellId.ToString(CultureInfo.InvariantCulture) + ":" +
                    p.ChampionId.ToString(CultureInfo.InvariantCulture) + ":" +
                    Hero(p).ToString(CultureInfo.InvariantCulture) + ":" + NormalizeRole(p.Position)));
        }

        internal static int Hero(LeagueLivePlayerRow row) =>
            row.ChampionId > 0 ? row.ChampionId : Math.Max(0, row.ChampionPickIntent);

        internal static LeagueDraftComposition Project(LeagueBenchQuickPickState state,
            IReadOnlyDictionary<int, LeagueDraftChampionTraits> traits, LeagueDraftRangeCatalog ranges)
        {
            var roster = Roster(state);
            if (roster == null) return null;
            var physical = 0; var magic = 0; var mixed = 0; var durability = 0; var control = 0;
            var ranged = 0; var durabilityKnown = 0; var controlKnown = 0; var rangeKnown = 0;
            var selected = 0; var intended = 0;
            foreach (var row in roster)
            {
                var id = Hero(row);
                if (id <= 0) continue;
                if (row.ChampionId > 0) selected++; else intended++;
                if (traits != null && traits.TryGetValue(id, out var profile) && profile != null)
                {
                    if (profile.Damage == "physical") physical++;
                    else if (profile.Damage == "magic") magic++;
                    else if (profile.Damage == "mixed") mixed++;
                    if (profile.Durability.HasValue) { durabilityKnown++; if (profile.Durability == 3) durability++; }
                    if (profile.Control.HasValue) { controlKnown++; if (profile.Control == 3) control++; }
                }
                var range = ranges?.Range(id);
                if (range.HasValue) { rangeKnown++; if (range.Value >= 450) ranged++; }
            }
            var damageKnown = physical + magic + mixed;
            var gaps = new List<string>();
            // Only infer absence when every slot has explicit selected metadata.
            var complete = roster.Count == 5 && selected == 5;
            if (complete && damageKnown == 5)
            {
                if (physical == 5) gaps.Add("偏物理");
                if (magic == 5) gaps.Add("偏魔法");
            }
            if (complete && durabilityKnown == 5 && durability == 0) gaps.Add("缺高耐久前排候选");
            if (complete && controlKnown == 5 && control == 0) gaps.Add("缺高控制英雄");
            // The catalog version is not linked to the observed client build.
            // Range counts remain reference-only and cannot establish a live draft gap.

            var roles = "";
            if (string.Equals(state.GameMode, "CLASSIC", StringComparison.OrdinalIgnoreCase))
            {
                var known = new[] { "TOP", "JUNGLE", "MIDDLE", "BOTTOM", "UTILITY" };
                var positions = roster.Select(p => NormalizeRole(p.Position)).Where(p => p != null).ToArray();
                if (roster.Count == 5 && positions.Length == 5)
                {
                    var absent = known.Where(p => !positions.Contains(p)).Select(RoleLabel).ToArray();
                    roles = absent.Length == 0 ? "位置齐全" : "位置缺口：" + string.Join("、", absent);
                }
                else roles = "位置已知 " + positions.Length + "/5";
            }
            var summary = "物理 " + physical + " / 魔法 " + magic + " / 混合 " + mixed + "（" + damageKnown + "/5）\n" +
                "高耐久 " + durability + "/" + durabilityKnown + " · 高控制 " + control + "/" + controlKnown +
                "\n长普攻参考 " + ranged + "/" + rangeKnown + (roles.Length == 0 ? "" : " · " + roles);
            var evidence = "已选 " + selected + "/5 · 预选 " + intended + " · 本机英雄资料" +
                (ranges == null ? " · 普攻距离未知" : " · 普攻距离 Data Dragon " + ranges.Version + "（未确认与本机版本一致，不参与缺口判定）") +
                "；耐久/控制为原生评级3，长普攻≥450；仅为英雄属性提示，不代表实际出装、技能射程或对局结果。";
            return new LeagueDraftComposition { Summary = summary, Evidence = evidence,
                Warnings = gaps.Count == 0 ? (complete && damageKnown == 5 && durabilityKnown == 5 && controlKnown == 5
                    ? "未触发伤害、耐久或控制缺口规则" : "阵容或属性未齐，不判定缺口") : string.Join(" · ", gaps) };
        }

        private static string NormalizeRole(string value)
        {
            switch (value?.ToUpperInvariant())
            {
                case "TOP": return "TOP";
                case "JUNGLE": return "JUNGLE";
                case "MID": case "MIDDLE": return "MIDDLE";
                case "BOT": case "BOTTOM": return "BOTTOM";
                case "SUPPORT": case "UTILITY": return "UTILITY";
                default: return null;
            }
        }

        private static string RoleLabel(string value)
        {
            switch (value)
            {
                case "TOP": return "上单";
                case "JUNGLE": return "打野";
                case "MIDDLE": return "中单";
                case "BOTTOM": return "下路";
                default: return "辅助";
            }
        }
    }
}
