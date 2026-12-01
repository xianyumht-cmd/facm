using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueLivePlayerScore
    {
        internal int? Level, Kills, Deaths, Assists, CreepScore, WardScore;

        internal string Combat(Func<string, string> text)
        {
            var level = Metric(text, UiTextKeys.LeagueLiveScoreLevel, Level);
            var kda = Kills.HasValue && Deaths.HasValue && Assists.HasValue
                ? string.Format(CultureInfo.CurrentCulture, text(UiTextKeys.LeagueLiveScoreKda), Kills, Deaths, Assists) : null;
            return Join(level, kda);
        }

        internal string FarmAndVision(Func<string, string> text) => Join(
            Metric(text, UiTextKeys.LeagueLiveScoreCreep, CreepScore), Metric(text, UiTextKeys.LeagueLiveScoreVision, WardScore));

        private static string Metric(Func<string, string> text, string key, int? value) => value.HasValue
            ? string.Format(CultureInfo.CurrentCulture, text(key), value.Value) : null;

        internal static string Join(string first, string second) => string.IsNullOrEmpty(first) ? second ?? string.Empty :
            string.IsNullOrEmpty(second) ? first : first + " · " + second;
    }

    internal static class LeagueLiveScores
    {
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        internal sealed class Account
        {
            internal string Puuid, RiotId, InternalName;

            internal bool Matches(Account other) => other != null && string.Equals(Puuid, other.Puuid, StringComparison.Ordinal) &&
                string.Equals(RiotId, other.RiotId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(InternalName, other.InternalName, StringComparison.OrdinalIgnoreCase);
        }

        private sealed class Player
        {
            internal string RiotId, LegacyName, Team;
            internal bool Bot;
            internal LeagueLivePlayerScore Score;

            internal bool Matches(string riotId, string legacy) => RiotId != null
                ? string.Equals(riotId, RiotId, StringComparison.OrdinalIgnoreCase)
                : LegacyName != null && string.Equals(legacy, LegacyName, StringComparison.OrdinalIgnoreCase);
        }

        internal static Account ReadAccount(byte[] bytes)
        {
            var data = Parse(bytes, 64 * 1024) as Dictionary<string, object>;
            var puuid = Text(data, "puuid");
            if (!LeagueSgpMatchHistoryApiClient.SafePuuid(puuid)) return null;
            var display = Text(data, "displayName");
            return new Account { Puuid = puuid, RiotId = RiotId(Text(data, "gameName"), Text(data, "tagLine"), display),
                InternalName = Text(data, "internalName") ?? (display != null && !display.Contains("#") ? display : null) };
        }

        internal static LeagueLivePlayerRow FindLocal(LeagueLiveSnapshot snapshot, Account account)
        {
            if (account == null) return null;
            var matches = snapshot.Players.Where(row => string.Equals(row.PuuId, account.Puuid, StringComparison.Ordinal)).Take(2).ToArray();
            return matches.Length == 1 && (matches[0].Side == "team-1" || matches[0].Side == "team-2") ? matches[0] : null;
        }

        private static bool HasTwoTeams(LeagueLiveSnapshot snapshot)
        {
            var mode = snapshot.GameflowMode ?? snapshot.GameMode;
            return string.Equals(mode, "CLASSIC", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(mode, "ARAM", StringComparison.OrdinalIgnoreCase) || string.Equals(mode, "KIWI", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(mode, "ARAM_MAYHEM", StringComparison.OrdinalIgnoreCase);
        }

        internal static void Apply(LeagueLiveSnapshot snapshot, LeagueLiveSnapshot confirmed, Account account, byte[] bytes)
        {
            var local = FindLocal(snapshot, account);
            var currentLocal = FindLocal(confirmed, account);
            if (local == null || currentLocal == null || local.Side != currentLocal.Side) return;
            foreach (var row in snapshot.Players) row.IsLocalPlayer = ReferenceEquals(row, local);
            var teams = HasTwoTeams(confirmed);
            snapshot.LocalTeam = teams ? local.Side : null;

            var data = Parse(bytes, 128 * 1024) as object[];
            if (data == null || data.Length == 0 || data.Length > 24 || snapshot.Players.Count > 24 || confirmed.Players.Count > 24) return;
            var players = data.OfType<Dictionary<string, object>>().Select(ReadPlayer).ToArray();
            var self = FindPlayer(players, account.RiotId, account.InternalName);
            if (self == null || (teams && !IsSourceTeam(self.Team))) return;

            var known = confirmed.Players.Where(row => LeagueSgpMatchHistoryApiClient.SafePuuid(row.PuuId))
                .ToLookup(row => row.PuuId, StringComparer.Ordinal);
            var target = snapshot.Players.ToLookup(row => row.PuuId, StringComparer.Ordinal);
            foreach (var row in snapshot.Players)
            {
                if (row.IsLocalPlayer || (row.Side != "team-1" && row.Side != "team-2") ||
                    !LeagueSgpMatchHistoryApiClient.SafePuuid(row.PuuId) || target[row.PuuId].Count() != 1) continue;
                var membership = known[row.PuuId].Take(2).ToArray();
                if (membership.Length != 1 || membership[0].Side != row.Side) continue;
                var observed = membership[0];
                var riotId = RiotId(observed.GameName, observed.TagLine, observed.DisplayName);
                var legacy = observed.InternalName;
                if (confirmed.Players.Count(other =>
                    riotId != null && string.Equals(riotId, RiotId(other.GameName, other.TagLine, other.DisplayName), StringComparison.OrdinalIgnoreCase) ||
                    legacy != null && string.Equals(legacy, other.InternalName, StringComparison.OrdinalIgnoreCase)) != 1) continue;
                var source = FindPlayer(players, riotId, legacy);
                if (source == null || ReferenceEquals(source, self)) continue;
                if (teams && (!IsSourceTeam(source.Team) || (source.Team == self.Team) != (row.Side == local.Side))) continue;
                // Playerlist has no game ID. A second verified roster member corroborates the same local match.
                local.CurrentScore = self.Score;
                if (teams) row.CurrentScore = source.Score;
            }
        }

        private static bool IsSourceTeam(string team) => team == "ORDER" || team == "CHAOS";

        private static Player FindPlayer(IEnumerable<Player> players, string riotId, string legacy)
        {
            var matches = players.Where(player => player.Matches(riotId, legacy)).Take(2).ToArray();
            return matches.Length == 1 && !matches[0].Bot ? matches[0] : null;
        }

        private static Player ReadPlayer(Dictionary<string, object> data)
        {
            var packed = Text(data, "riotId");
            var name = Text(data, "riotIdGameName");
            var tag = Text(data, "riotIdTagLine");
            var scores = Value(data, "scores") as Dictionary<string, object>;
            var bot = Value(data, "isBot");
            return new Player { RiotId = RiotId(name, tag, packed), Team = Text(data, "team"), Bot = bot != null && !Equals(bot, false),
                LegacyName = !HasIdentityValue(data, "riotId") && !HasIdentityValue(data, "riotIdGameName") && !HasIdentityValue(data, "riotIdTagLine")
                    ? Text(data, "summonerName") : null,
                Score = new LeagueLivePlayerScore { Level = Count(data, "level", 1, 99),
                    Kills = Count(scores, "kills"), Deaths = Count(scores, "deaths"), Assists = Count(scores, "assists"),
                    CreepScore = Count(scores, "creepScore"), WardScore = Count(scores, "wardScore") } };
        }

        private static string RiotId(string name, string tag, string packed)
        {
            var split = ValidIdPart(name) && ValidIdPart(tag) ? name.Trim() + "#" + tag.Trim() : null;
            var separator = packed?.IndexOf('#') ?? -1;
            var combined = separator > 0 && ValidIdPart(packed.Substring(0, separator)) && ValidIdPart(packed.Substring(separator + 1))
                ? packed.Trim() : null;
            if (split != null && combined != null && !string.Equals(split, combined, StringComparison.OrdinalIgnoreCase)) return null;
            return split ?? combined;
        }

        private static bool ValidIdPart(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 128 &&
            !value.Contains("#") && !value.Any(char.IsControl);

        private static object Parse(byte[] bytes, int limit)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > limit) return null;
            try { return new JavaScriptSerializer { MaxJsonLength = limit, RecursionLimit = 20 }.DeserializeObject(StrictUtf8.GetString(bytes)); }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private static object Value(Dictionary<string, object> data, string key) =>
            data != null && data.TryGetValue(key, out var value) ? value : null;

        private static bool HasIdentityValue(Dictionary<string, object> data, string key)
        {
            var value = Value(data, key);
            return value != null && (!(value is string text) || !string.IsNullOrWhiteSpace(text));
        }

        private static string Text(Dictionary<string, object> data, string key)
        {
            var text = (Value(data, key) as string)?.Trim();
            return !string.IsNullOrEmpty(text) && text.Length <= 128 && !text.Any(char.IsControl) ? text : null;
        }

        private static int? Count(Dictionary<string, object> data, string key, int min = 0, int max = 100000)
        {
            var value = Value(data, key);
            if (value is int integer && integer >= min && integer <= max) return integer;
            if (value is decimal number && number >= min && number <= max && decimal.Truncate(number) == number) return (int)number;
            if (value is double floating && floating >= min && floating <= max && Math.Truncate(floating) == floating) return (int)floating;
            return null;
        }
    }
}
