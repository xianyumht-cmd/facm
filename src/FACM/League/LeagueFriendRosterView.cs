using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal enum LeagueFriendRosterSort { Default, Name, Presence, Rank, ObservationSpan }

    // Two online observations are not proof of uninterrupted online time. Only compare
    // consecutive complete roster reads by this account, within the same observed lobby scope.
    internal sealed class LeagueFriendObservationSpan
    {
        private LeagueClientSession _client;
        private string _account, _phase;
        private long _seenAt;
        private Dictionary<string, (string Id, long First)> _online =
            new Dictionary<string, (string Id, long First)>(StringComparer.Ordinal);

        internal void Observe(LeagueSocialSnapshot snapshot, long now)
        {
            var frequency = System.Diagnostics.Stopwatch.Frequency;
            var rows = snapshot?.Friends;
            if (rows != null)
                foreach (var row in rows) row.ObservedOnlineSpanSeconds = null;
            var previous = _online;
            _online = new Dictionary<string, (string Id, long First)>(StringComparer.Ordinal);
            var same = rows != null && snapshot.Owner != null && !string.IsNullOrEmpty(snapshot.Self) &&
                LeagueEncounterReplayService.SessionMatches(_client, snapshot.Owner) &&
                _account == snapshot.Self && _phase == snapshot.Phase && now > _seenAt && now - _seenAt <= 300L * frequency;
            _client = rows == null ? null : snapshot.Owner;
            _account = rows == null ? null : snapshot.Self;
            _phase = rows == null ? null : snapshot.Phase;
            _seenAt = now;
            if (rows == null || snapshot.Owner == null || string.IsNullOrEmpty(snapshot.Self)) return;

            var eligible = rows.Where(row => row.Kind == "friend" && LeagueSocialManagementService.SafeId(row.Id) &&
                LeagueSocialManagementService.SafeId(row.Puuid) && row.Id != snapshot.Self && row.Puuid != snapshot.Self).ToArray();
            var duplicateIds = new HashSet<string>(eligible.GroupBy(row => row.Id, StringComparer.Ordinal)
                .Where(group => group.Count() > 1).Select(group => group.Key), StringComparer.Ordinal);
            foreach (var group in eligible.GroupBy(row => row.Puuid, StringComparer.Ordinal))
            {
                if (group.Count() != 1) continue;
                var row = group.First();
                if (duplicateIds.Contains(row.Id) || LeagueFriendPresenceReminder.IsOnline(row.Availability) != true) continue;
                var first = now;
                if (same && previous.TryGetValue(row.Puuid, out var prior) && prior.Id == row.Id)
                {
                    first = prior.First;
                    var seconds = (now - first) / frequency;
                    if (seconds > 0 && seconds <= 86400) row.ObservedOnlineSpanSeconds = (int)seconds;
                    if (seconds > 86400) first = now;
                }
                _online.Add(row.Puuid, (row.Id, first));
            }
        }
    }

    internal sealed class LeagueFriendRosterView
    {
        private readonly LeagueSocialRow[] _rows;
        private readonly int[][] _orders;

        internal LeagueFriendRosterView(LeagueSocialSnapshot snapshot)
        {
            _rows = snapshot?.Rows.ToArray() ?? Array.Empty<LeagueSocialRow>();
            var all = Enumerable.Range(1, _rows.Length).ToArray();
            var friends = all.Where(i => _rows[i - 1].Kind == "friend").ToArray();
            var others = all.Where(i => _rows[i - 1].Kind != "friend").ToArray();
            var names = friends.OrderBy(i => string.IsNullOrWhiteSpace(_rows[i - 1].Name))
                .ThenBy(i => _rows[i - 1].Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(i => _rows[i - 1].Tag, StringComparer.OrdinalIgnoreCase).ToArray();
            _orders = new[]
            {
                all, names.Concat(others).ToArray(),
                names.OrderBy(i => LeagueFriendRosterActivity.PresenceOrder(_rows[i - 1].Availability)).Concat(others).ToArray(),
                names.OrderByDescending(i => _rows[i - 1].Activity?.Rank ?? 0).Concat(others).ToArray(),
                names.OrderByDescending(i => _rows[i - 1].ObservedOnlineSpanSeconds ?? 0).Concat(others).ToArray()
            };
        }

        internal int[] Order(LeagueFriendRosterSort sort) { return _orders[(int)sort]; }
        internal LeagueSocialRow At(int index) { return _rows[index - 1]; }

        internal static int ResolveSelection(LeagueSocialSnapshot prior, LeagueSocialSnapshot current, LeagueSocialRow intended)
        {
            if (intended?.Kind != "friend" || string.IsNullOrWhiteSpace(intended.Id) ||
                string.IsNullOrWhiteSpace(intended.Puuid) || string.IsNullOrWhiteSpace(prior?.Self) ||
                prior.SameOwner(current) != true || UniqueFriendIndex(prior.Friends, intended) == 0)
                return 0;

            return UniqueFriendIndex(current.Friends, intended);
        }

        private static int UniqueFriendIndex(IReadOnlyList<LeagueSocialRow> friends, LeagueSocialRow intended)
        {
            if (friends == null) return 0;
            var selected = 0;
            for (var i = 0; i < friends.Count; i++)
            {
                var row = friends[i];
                if (row == null || (row.Id != intended.Id && row.Puuid != intended.Puuid)) continue;
                if (row.Id != intended.Id || row.Puuid != intended.Puuid || selected != 0) return 0;
                selected = i + 1;
            }
            return selected;
        }

        internal IEnumerable<int> Filter(LeagueFriendRosterSort sort, int group, string query, bool onlineOnly = false)
        {
            query = LeagueSearchText.FoldWidth(query).Trim();
            var pastedRiotId = CompactRiotId(query);
            return Order(sort).Where(index =>
            {
                var row = _rows[index - 1];
                if (group >= 0 && (row.Kind != "friend" || row.Group != group)) return false;
                if (onlineOnly && (row.Kind != "friend" || LeagueFriendPresenceReminder.IsOnline(row.Availability) != true)) return false;
                if (query.Length == 0) return true;
                if (row.Kind != "friend") return false;
                var identity = LeagueSearchText.FoldWidth(row.DisplayIdentity);
                return identity.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (pastedRiotId != null && !string.IsNullOrWhiteSpace(row.Name) && !string.IsNullOrEmpty(row.Tag) &&
                        string.Equals(identity, pastedRiotId, StringComparison.OrdinalIgnoreCase)) ||
                    LeagueSearchText.FoldWidth(row.Note).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
            });
        }

        // Pasting a displayed Name # Tag may include spaces around the separator.
        // Apply the shortcut to a complete Riot ID only, never to notes or action keys.
        private static string CompactRiotId(string query)
        {
            var separator = query.IndexOf('#');
            if (separator <= 0 || query.IndexOf('#', separator + 1) >= 0) return null;
            var name = query.Substring(0, separator).TrimEnd();
            var tag = query.Substring(separator + 1).TrimStart();
            return name.Length == 0 || tag.Length == 0 ||
                name.Length + tag.Length + 1 == query.Length ? null : name + "#" + tag;
        }
    }

    internal sealed class LeagueFriendRosterActivity
    {
        private static readonly string[] Tiers =
        {
            "IRON", "BRONZE", "SILVER", "GOLD", "PLATINUM", "EMERALD", "DIAMOND", "MASTER", "GRANDMASTER", "CHALLENGER"
        };
        private static readonly string[] Divisions = { "IV", "III", "II", "I" };

        internal string Status, Mode, Queue, Party, Tier, Division, RankedQueue;
        internal int? Champion, Level, Map, GameElapsedSecondsAtRead;
        private string _partyOccupancy;
        private int? _openPartyQueue;
        internal int Rank
        {
            get
            {
                if (Tier == "UNRANKED") return 1;
                var tier = Array.IndexOf(Tiers, Tier);
                return tier < 0 ? 0 : 5 * (tier + 1) + Array.IndexOf(Divisions, Division) + 1;
            }
        }

        internal static LeagueFriendRosterActivity Parse(Dictionary<string, object> friend, string availability,
            long? observedAtMs = null)
        {
            var lol = Value(friend, "lol") as Dictionary<string, object>;
            var tier = Code(lol, "rankedLeagueTier");
            var tierIndex = Array.IndexOf(Tiers, tier);
            var division = Code(lol, "rankedLeagueDivision");
            var result = new LeagueFriendRosterActivity
            {
                Tier = tierIndex >= 0 || tier == "UNRANKED" ? tier : null,
                Division = tierIndex >= 0 && tierIndex <= 6 && Array.IndexOf(Divisions, division) >= 0 ? division : null,
                RankedQueue = Code(lol, "rankedLeagueQueue"),
                Level = Positive(lol, "level") ?? Positive(friend, "summonerLevel")
            };
            // Offline and unknown presence can contain leftover activity from a prior session.
            if (LeagueFriendPresenceReminder.IsOnline(availability) != true || availability == "mobile") return result;
            var status = Code(lol, "gameStatus");
            var hosting = status != null && status.StartsWith("hosting_", StringComparison.Ordinal) && status.Length > 8;
            var inMatch = status == "championSelect" || status == "inGame" || status == "spectating";
            if (inMatch) result.Champion = Positive(lol, "championId");
            if (status == "inGame" && observedAtMs.HasValue)
                result.GameElapsedSecondsAtRead = ReadGameElapsed(Value(lol, "timeStamp"), observedAtMs.Value);
            if (inMatch || status == "inQueue" || hosting)
            {
                result.Mode = Code(lol, "gameMode");
                result.Queue = Code(lol, "gameQueueType");
                result.Map = Positive(lol, "mapId");
            }
            result.Status = hosting ? "hosting" : status;
            var party = Code(lol, "ptyType");
            if ((hosting || status == "outOfGame") && (party == "open" || party == "closed"))
            {
                var partyData = ReadParty(Value(lol, "pty") as string);
                if (partyData != null && partyData.Count != 0)
                {
                    result.Party = party;
                    // The party's queue comes from the same nested row as occupancy,
                    // not the outer activity's possibly unrelated gameQueueType.
                    if (party == "open" && Value(partyData, "queueId") is int partyQueue && partyQueue > 0)
                        result._openPartyQueue = partyQueue;
                    var maximum = Value(partyData, "maxPlayers");
                    if (party == "open" && maximum is int capacity && capacity > 0 && capacity <= 20 &&
                        Value(partyData, "summoners") is object[] members && members.Length > 0 &&
                        members.Length <= capacity && PartySlotsConsistent(members))
                        result._partyOccupancy = members.Length.ToString(CultureInfo.InvariantCulture) + "/" +
                            capacity.ToString(CultureInfo.InvariantCulture);
                }
            }
            return result;
        }

        private static bool PartySlotsConsistent(object[] members)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var member in members)
            {
                // Some payloads expose handles, others expose structured slots. Reject
                // demonstrable duplicates without extracting identities from unknown shapes.
                if (member is string id)
                {
                    if (string.IsNullOrWhiteSpace(id) || id != id.Trim() || id.Any(char.IsControl) || !seen.Add(id))
                        return false;
                }
                else if (!(member is Dictionary<string, object> slot) || slot.Count == 0 ||
                    !slot.Values.Any(value => value != null && (!(value is string text) || !string.IsNullOrWhiteSpace(text))))
                    return false;
            }
            return true;
        }

        internal static void ValidatePartySlotsForSmokeTest()
        {
            var activity = new Dictionary<string, object> { ["gameStatus"] = "outOfGame", ["ptyType"] = "open" };
            var friend = new Dictionary<string, object> { ["lol"] = activity };
            activity["pty"] = "{\"summoners\":[\"one\",\"two\"],\"maxPlayers\":5,\"queueId\":450}";
            if (Parse(friend, "chat")._partyOccupancy != "2/5")
                throw new InvalidOperationException("Distinct party slots did not show occupancy.");
            activity["pty"] = "{\"summoners\":[\"one\",\"one\"],\"maxPlayers\":5,\"queueId\":450}";
            var conflicting = Parse(friend, "chat");
            if (conflicting._partyOccupancy != null || conflicting._openPartyQueue != 450 || conflicting.Party != "open")
                throw new InvalidOperationException("Duplicate membership must not erase independently reported party state.");
            foreach (var invalid in new[] { "true", "{}", "{\"name\":null}", "{\"name\":\" \"}", "\" one \"" })
            {
                activity["pty"] = "{\"summoners\":[\"one\"," + invalid + "],\"maxPlayers\":5,\"queueId\":450}";
                var partial = Parse(friend, "chat");
                if (partial._partyOccupancy != null || partial._openPartyQueue != 450 || partial.Party != "open")
                    throw new InvalidOperationException("A placeholder slot must not count as a member or erase verified party context.");
            }
            activity["pty"] = "{\"summoners\":[\"one\",{\"name\":\"two\"}],\"maxPlayers\":5}";
            if (Parse(friend, "chat")._partyOccupancy != "2/5")
                throw new InvalidOperationException("The roster should retain populated structured party slots.");
        }

        private static int? ReadGameElapsed(object value, long observedAtMs)
        {
            // The social panel subtracts the reported lol.timeStamp from its own Unix-millisecond clock.
            long start;
            if (value is long number) start = number;
            else if (!(value is string text) || text.Length > 15 ||
                !long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out start)) return null;
            if (start <= 0 || start > observedAtMs || observedAtMs - start > 5400000) return null;
            return (int)((observedAtMs - start) / 1000);
        }

        private static Dictionary<string, object> ReadParty(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > 16384) return null;
            try
            {
                return new JavaScriptSerializer { MaxJsonLength = 16384, RecursionLimit = 16 }
                    .DeserializeObject(text) as Dictionary<string, object>;
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private static object Value(Dictionary<string, object> row, string key)
        {
            return row != null && row.TryGetValue(key, out var value) ? value : null;
        }

        private static string Code(Dictionary<string, object> row, string key)
        {
            var value = Value(row, key) as string;
            return !string.IsNullOrEmpty(value) && value.Length <= 48 && value.All(c =>
                (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_') ? value : null;
        }

        private static int? Positive(Dictionary<string, object> row, string key)
        {
            var value = Value(row, key);
            if (value is int number) return number > 0 ? (int?)number : null;
            var text = value as string;
            return text != null && text.Length <= 10 &&
                int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number > 0 ? (int?)number : null;
        }

        internal static int PresenceOrder(string value)
        {
            switch (value)
            {
                case "chat": case "online": case "available": return 0;
                case "dnd": case "spectating": return 1;
                case "mobile": return 2;
                case "away": return 3;
                case "offline": return 4;
                default: return 5;
            }
        }

        internal string RosterCaption(string availability) =>
            ActivityLabel() ?? AvailabilityLabel(availability);

        private string ActivityLabel()
        {
            switch (Status)
            {
                case "championSelect": return Text(UiTextKeys.LeagueSocialSelecting);
                case "inQueue": return Text(UiTextKeys.LeagueSocialInQueue);
                case "inGame": return Text(UiTextKeys.LeagueSocialInGame);
                case "hosting": return Text(UiTextKeys.LeagueSocialHosting);
                case "spectating": return Text(UiTextKeys.LeagueSocialSpectating);
                default: return null;
            }
        }

        private static string AvailabilityLabel(string availability)
        {
            switch (availability)
            {
                case "chat": case "online": case "available": return Text(UiTextKeys.LeagueSocialOnline);
                case "dnd": return Text(UiTextKeys.LeagueSocialBusy);
                case "spectating": return Text(UiTextKeys.LeagueSocialSpectating);
                case "mobile": return Text(UiTextKeys.LeagueSocialMobile);
                case "away": return Text(UiTextKeys.LeagueSocialAway);
                case "offline": return Text(UiTextKeys.LeagueSocialOffline);
                default: return Text(UiTextKeys.LeagueSocialUnknownPresence);
            }
        }

        internal string Describe(string availability)
        {
            var labels = new List<string> { AvailabilityLabel(availability) };
            var activity = ActivityLabel();
            if (activity != null && (Status != "spectating" || availability != "spectating"))
                labels.Add(activity);
            if (GameElapsedSecondsAtRead.HasValue)
                labels.Add(LeagueQueueText.Format(UiTextKeys.LeagueSocialGameElapsedAtRead,
                    GameElapsedSecondsAtRead.Value / 60,
                    (GameElapsedSecondsAtRead.Value % 60).ToString("00", CultureInfo.InvariantCulture)));
            if (Mode != null) labels.Add(ModeDescription(Mode));
            if (Queue != null && Queue != Mode)
                labels.Add(Text(UiTextKeys.LeagueLiveQueue) + " " + QueueDescription(Queue));
            if (Champion.HasValue) labels.Add(Text(UiTextKeys.LeagueLiveChampion) + " #" + Champion.Value);
            if (Map.HasValue) labels.Add(Text(UiTextKeys.LeagueSocialMap) + " #" + Map.Value);
            if (Level.HasValue) labels.Add(Text(UiTextKeys.LeagueDashboardLevel) + " " + Level.Value);
            if (Rank > 0) labels.Add(Text(UiTextKeys.LeagueSocialReportedRank) + " " +
                string.Join(" ", new[] { QueueDescription(RankedQueue), Tier == "UNRANKED" ? Text(UiTextKeys.LeagueProfileUnranked) :
                    LeagueRankedQueueLine.TierLabel(Tier), Division }.Where(x => x != null)));
            if (Party == "open") labels.Add(Text(UiTextKeys.LeagueSocialPartyOpen) +
                (_partyOccupancy == null ? string.Empty : " " + _partyOccupancy) +
                (_openPartyQueue.HasValue ? " · " + Text(UiTextKeys.LeagueLiveQueue) + " " +
                    LeagueLobbyRoomText.QueueLabel(_openPartyQueue.Value) : string.Empty));
            if (Party == "closed") labels.Add(Text(UiTextKeys.LeagueSocialPartyClosed));
            return string.Join(" · ", labels);
        }

        private static string ModeDescription(string mode)
        {
            switch (mode)
            {
                case "CLASSIC": return Text(UiTextKeys.LeagueSocialModeClassic);
                case "ARAM": return Text(UiTextKeys.LeagueSocialModeAram);
                case "CHERRY": return Text(UiTextKeys.LeagueSocialModeArena);
                default: return mode;
            }
        }

        private static string QueueDescription(string code)
        {
            // Activity and profile rank use separate observed fields. Never infer one from the other.
            switch (code)
            {
                case "RANKED_SOLO_5x5": return LeaguePresenceText.Get(null, LeaguePresenceUiTextKeys.RankedQueueSolo);
                case "RANKED_FLEX_SR": return LeaguePresenceText.Get(null, LeaguePresenceUiTextKeys.RankedQueueFlex);
                case "RANKED_FLEX_TT": return LeaguePresenceText.Get(null, LeaguePresenceUiTextKeys.RankedQueueFlex3v3);
                case "RANKED_TFT": return LeaguePresenceText.Get(null, LeaguePresenceUiTextKeys.RankedQueueTft);
                case "RANKED_TFT_DOUBLE_UP": return LeaguePresenceText.Get(null, LeaguePresenceUiTextKeys.RankedQueueTftDoubleUp);
                default: return code;
            }
        }

        private static string Text(string key) { return UiTextRuntime.Text(key); }
    }
}
