using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Web.Script.Serialization;

namespace FACM.League
{
    internal static class LeagueAutoSelectContext
    {
        internal static string GroupFor(string mode, string queueType, bool custom)
        {
            return GroupFor(mode, queueType, custom, null);
        }

        internal static string GroupFor(string mode, string queueType, bool custom, string sgpServerId)
        {
            if (string.IsNullOrEmpty(mode) || string.IsNullOrEmpty(queueType)) return null;
            string remote;
            if (LeagueAutoSelectGroupCatalog.TryGroupFor(mode, queueType, custom, sgpServerId, out remote))
                return remote;
            if (custom) return (mode == "CLASSIC" || mode == "PRACTICETOOL") && queueType == "NORMAL" ? "custom" : null;
            switch (mode)
            {
                case "CLASSIC":
                    if (queueType == "RANKED_SOLO_5x5" || queueType == "RANKED_FLEX_SR") return "ranked";
                    return queueType == "NORMAL" ? "normal" : null;
                case "ARAM": case "KIWI": return "aram";
                case "CHERRY": return "cherry";
                case "URF": return "urf";
                case "ONEFORALL": return "oneforall";
                case "ULTBOOK": return "ultbook";
                case "SWIFTPLAY": return queueType == "RIOTSCRIPT_BOT" ? "bot" : null;
                default: return null;
            }
        }

        internal static byte[] Bind(byte[] selection, byte[] gameflow)
        {
            return Bind(selection, gameflow, null);
        }

        internal static byte[] Bind(byte[] selection, byte[] gameflow, string sgpServerId)
        {
            if (selection == null || gameflow == null || selection.Length > 2097152 || gameflow.Length > 2097152) return null;
            try
            {
                var json = new JavaScriptSerializer { MaxJsonLength = 2097152, RecursionLimit = 60 };
                var utf8 = new UTF8Encoding(false, true);
                var session = json.DeserializeObject(utf8.GetString(selection)) as Dictionary<string, object>;
                var flow = json.DeserializeObject(utf8.GetString(gameflow)) as Dictionary<string, object>;
                var data = Dictionary(flow, "gameData");
                var queue = Dictionary(data, "queue");
                var mode = Text(queue, "gameMode");
                var type = Text(queue, "type");
                var custom = Text(data, "isCustomGame").Equals("True", StringComparison.OrdinalIgnoreCase) ||
                    Text(session, "isCustomGame").Equals("True", StringComparison.OrdinalIgnoreCase);
                int id;
                var catalogRevision = LeagueAutoSelectGroupCatalog.Revision;
                var providerRevision = LeagueSgpServerCatalog.Revision;
                var group = GroupFor(mode, type, custom, sgpServerId);
                if (session == null || Text(flow, "phase") != "ChampSelect" || group == null ||
                    !int.TryParse(Text(queue, "id"), out id) || id < 0) return null;
                var role = LeagueAutoSelectGroupCatalog.RoleFor(group, sgpServerId,
                    LeagueAutoSelectProfiles.LocalAssignedRole(session));
                if (role == null || (catalogRevision != LeagueAutoSelectGroupCatalog.Revision ||
                    providerRevision != LeagueSgpServerCatalog.Revision)) return null;
                var selectionGameId = PositiveGameId(session);
                var flowGameId = PositiveGameId(data);
                if (selectionGameId > 0 && flowGameId > 0 && selectionGameId != flowGameId) return null;
                var draftId = Text(session, "id");
                if (draftId.Length > 256) return null;
                var gameId = selectionGameId > 0 ? selectionGameId : flowGameId;
                if (gameId > 0) session["gameId"] = gameId;
                session["autoSelectRole"] = role;
                session["queueId"] = id;
                session["gameMode"] = mode;
                session["autoSelectGroup"] = group == "aram" && LeagueQueueModePolicy.IsAramMayhem(id, mode) ? "mayhem" : group;
                session["autoSelectContext"] = id.ToString(CultureInfo.InvariantCulture) + ":" + mode + ":" +
                    type + ":" + custom + ":" + (sgpServerId ?? "") + ":" +
                    role + ":" + session["autoSelectGroup"] + ":" + catalogRevision + ":" + providerRevision +
                    ":game=" + gameId.ToString(CultureInfo.InvariantCulture) +
                    ":draft=" + draftId.Length.ToString(CultureInfo.InvariantCulture) + ":" + draftId;
                return Encoding.UTF8.GetBytes(json.Serialize(session));
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private static long PositiveGameId(IDictionary<string, object> source)
        {
            object value;
            if (source == null || !source.TryGetValue("gameId", out value)) return 0;
            long result = value is int ? (int)value : value is long ? (long)value : 0;
            return result > 0 ? result : 0;
        }

        // Keep a one-second scheduling reserve (already used by bench/trade timing).
        // This is a scheduling policy, not a guarantee of server response latency.
        internal const int PhaseWriteReserveMs = 1000;

        internal static bool TryGetFiniteRemaining(IDictionary<string, object> timer, long nowMs, out long remaining)
        {
            remaining = 0;
            long adjusted, internalNow;
            if (timer == null || Text(timer, "isInfinite").Equals("True", StringComparison.OrdinalIgnoreCase) ||
                !long.TryParse(Text(timer, "adjustedTimeLeftInPhase"), out adjusted) ||
                !long.TryParse(Text(timer, "internalNowInEpochMs"), out internalNow) || internalNow <= 0 ||
                adjusted < -86400000 || adjusted > 86400000 || internalNow < nowMs - 86400000 ||
                internalNow > nowMs + 60000) return false;
            remaining = adjusted - Math.Max(0, nowMs - internalNow);
            return true;
        }

        internal static bool HasActionTime(IDictionary<string, object> timer, long nowMs)
        {
            long remaining;
            // Preserve the legacy/infinite timer fallback. Only positive evidence of
            // finite expiry vetoes the write; phase/action preflight remains mandatory.
            return !TryGetFiniteRemaining(timer, nowMs, out remaining) || remaining > 0;
        }

        internal static int PhaseDelay(int configured, bool secondStage, IDictionary<string, object> timer, long nowMs)
        {
            configured = Math.Max(0, Math.Min(15000, configured));
            long remaining, total;
            if (!TryGetFiniteRemaining(timer, nowMs, out remaining) ||
                !long.TryParse(Text(timer, "totalTimeInPhase"), out total) || total <= 0 || total > 86400000)
                return configured;
            var elapsed = total - remaining;
            return (int)Math.Max(0, Math.Min(configured, Math.Min(
                configured * (secondStage ? 2L : 1L) - elapsed, remaining - PhaseWriteReserveMs)));
        }

        internal static Dictionary<string, object> Dictionary(IDictionary<string, object> source, string key)
        {
            object value;
            return source != null && source.TryGetValue(key, out value) ? value as Dictionary<string, object> : null;
        }

        internal static string Text(IDictionary<string, object> source, string key)
        {
            object value;
            return source != null && source.TryGetValue(key, out value) ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? "" : "";
        }
    }
}
