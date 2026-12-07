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
    internal enum LeagueLobbyRoomAction { Queue, Leave, Kick, Promote, Positions, Spectator, GrantInvite, RevokeInvite, JoinFriend, InviteFriend, BotAdd, BotEdit, BotRemove, CustomCreate, CustomStart, CustomQueue, BotPosition, JoinListedRoom, InviteRecent, SwitchCustomTeam, JoinLockedListedRoom }

    internal sealed class LeagueLobbyRoomMember
    {
        internal long Id { get; set; }
        internal string Name { get; set; }
        internal bool IsLeader { get; set; }
        internal bool? CanInvite { get; set; }
    }

    internal sealed class LeagueLobbyFriendChoice
    {
        internal long Id;
        internal string Puuid, Name, Party;
        internal bool CanJoin, CanInvite;
        internal long GameId;
    }

    internal sealed class LeagueLobbyBotChoice
    {
        internal int Champion, Difficulty;
        internal string Name;
        internal long Value { get { return Champion * 100L + Difficulty; } }
    }

    internal sealed class LeagueLobbyBot
    {
        internal string Id, Uuid, Position, Name;
        internal int Team, Champion, Difficulty;
    }

    internal sealed class LeagueLobbyCustomOptions
    {
        internal string Name, Password;
        internal bool Valid
        {
            get { return !string.IsNullOrWhiteSpace(Name) && Name.Length <= 64 &&
                Name == Name.Trim() && !Name.Any(char.IsControl) &&
                Password != null && Password.Length <= 32 && !Password.Any(char.IsControl); }
        }
    }

    internal sealed class LeagueLobbyCustomQueue
    {
        internal int Map, TeamSize;
        internal string Mode, Name;
    }

    internal sealed class LeagueLobbyListedRoom
    {
        internal string Name, Party;
        internal int Players, Capacity;
        internal bool Locked;

        internal string Label => FACM.Services.UiTextRuntime.Text(FACM.Services.UiTextKeys.LeagueRoomListedRow)
            .Replace("{players}", Players.ToString(CultureInfo.InvariantCulture))
            .Replace("{capacity}", Capacity.ToString(CultureInfo.InvariantCulture))
            .Replace("{name}", Name) +
            (Locked ? FACM.Services.UiTextRuntime.Text(FACM.Services.UiTextKeys.LeagueRoomListedLocked) : "");
    }

    internal sealed class LeagueLobbyRoomSnapshot
    {
        internal LeagueClientSession Owner { get; set; }
        internal string Phase { get; set; }
        internal long SelfId { get; set; }
        internal string PartyId { get; set; }
        internal int QueueId { get; set; }
        internal bool IsLeader { get; set; }
        internal List<LeagueLobbyRoomMember> Members { get; } = new List<LeagueLobbyRoomMember>();
        internal Dictionary<int, string> QueueChoices { get; set; }
        internal Dictionary<int, LeagueLobbyCustomQueue> CustomQueues { get; set; }
        internal bool LegacyCustom;
        internal List<LeagueLobbyListedRoom> ListedRooms;
        internal bool ShowPositions { get; set; }
        internal int FirstRole { get; set; }
        internal int SecondRole { get; set; }
        internal bool? IsSpectator { get; set; }
        internal bool IsCustom { get; set; }
        internal string SpectatorPolicy { get; set; }
        internal bool CanToggleInvite { get; set; }
        internal bool CanInviteFriends { get; set; }
        internal int LobbyCapacity;
        internal List<LeagueLobbyFriendChoice> RecentInvitees;
        internal List<long> PendingInvites { get; set; }
        internal List<LeagueLobbyFriendChoice> Friends { get; set; }
        internal List<LeagueLobbyBotChoice> BotChoices { get; set; }
        internal Dictionary<int, string[]> BotRoleRecommendations { get; set; }
        internal List<LeagueLobbyBot> Bots { get; set; }
        internal int BlueCount, RedCount, MaxTeamSize, LocalCustomTeam;
        internal bool BotsEnabled, IncludesChoices, LocalCustomSpectator;
        internal int CustomMap, CustomTeamSize;
        internal string CustomName, CustomMode;
        internal bool? StartActivity;

        internal LeagueLobbyListedRoom ListedRoom(long id) =>
            ListedRooms != null && id >= 1 && id <= ListedRooms.Count ? ListedRooms[(int)id - 1] : null;

        internal bool CanJoinListedRoom(long id, bool locked = false)
        {
            var room = ListedRoom(id);
            return Phase == "None" && room != null && room.Locked == locked && room.Players < room.Capacity &&
                LeagueLobbyRoomService.SafeSegment(room.Party) && ListedRooms.Count(x => x.Party == room.Party) == 1;
        }

        internal bool CanJoinFriend(long id)
        {
            return Phase == "None" && Friends != null && Friends.Any(x => x.Id == id && x.CanJoin);
        }

        internal bool CanInviteRecent(long id)
        {
            return Phase == "Lobby" && CanInviteFriends && IsSpectator == false && LobbyCapacity > Members.Count &&
                PendingInvites != null && id > 0 && id != SelfId && !PendingInvites.Contains(id) &&
                !Members.Any(x => x.Id == id) && RecentInvitees?.Count(x => x.Id == id) == 1;
        }

        internal bool CanInviteFriend(long id)
        {
            return Phase == "Lobby" && CanInviteFriends && PendingInvites != null &&
                !PendingInvites.Contains(id) && !Members.Any(x => x.Id == id) &&
                Friends != null && Friends.Any(x => x.Id == id && x.CanInvite);
        }

        internal bool CanSwitchCustomTeam(long target)
        {
            return Phase == "Lobby" && IsCustom &&
                ((CustomMap == 11 && CustomMode == "CLASSIC") || (CustomMap == 12 && CustomMode == "ARAM")) &&
                ((IsSpectator == false && !LocalCustomSpectator && (LocalCustomTeam == 100 || LocalCustomTeam == 200)) ||
                 (IsSpectator == true && LocalCustomSpectator && LocalCustomTeam == 0)) &&
                (target == 100 || target == 200) &&
                LocalCustomTeam != target && MaxTeamSize > 0 && (target == 100 ? BlueCount : RedCount) < MaxTeamSize;
        }

        internal bool CanManageBots
        {
            get { return CanManageMembers && IsCustom && BotsEnabled && Bots != null; }
        }

        internal bool AllowsBot(LeagueLobbyRoomAction action, long value)
        {
            if (!CanManageBots || !LeagueLobbyRoomService.IsChoiceValue(action, value)) return false;
            if (action == LeagueLobbyRoomAction.BotPosition)
            {
                var bot = BotForPosition(value);
                return IsSpectator == false && bot != null &&
                    LeagueLobbyRoomService.BotRoleId(bot.Position) > 0 &&
                    bot.Position != LeagueLobbyRoomService.RoleName(value % 10) &&
                    BotChoices?.Any(x => x.Champion == bot.Champion && x.Difficulty == bot.Difficulty) == true;
            }
            var index = action == LeagueLobbyRoomAction.BotRemove ? value : value / 1000000;
            if (action == LeagueLobbyRoomAction.BotRemove) return index <= Bots.Count;
            if (BotChoices == null || action == LeagueLobbyRoomAction.BotEdit && index > Bots.Count) return false;
            var champion = (int)(value % 1000000 / 100);
            var team = (int)(value % 100 / 10) * 100;
            var difficulty = (int)(value % 10);
            if (!BotChoices.Any(x => x.Champion == champion && x.Difficulty == difficulty)) return false;
            if (action == LeagueLobbyRoomAction.BotEdit && Bots[(int)index - 1].Team == team) return true;
            return MaxTeamSize > 0 && (team == 100 ? BlueCount : RedCount) < MaxTeamSize;
        }
        internal string BotAddPosition(long value)
        {
            if (!LeagueLobbyRoomService.IsChoiceValue(LeagueLobbyRoomAction.BotAdd, value) || Bots == null ||
                BotRoleRecommendations == null ||
                !BotRoleRecommendations.TryGetValue((int)(value / 100), out var recommended)) return string.Empty;
            var team = (int)(value % 100 / 10) * 100;
            var occupied = new HashSet<string>(Bots.Where(x => x.Team == team).Select(x => x.Position), StringComparer.Ordinal);
            return recommended.FirstOrDefault(x => !occupied.Contains(x)) ?? recommended.FirstOrDefault() ?? string.Empty;
        }

        internal LeagueLobbyBot BotForPosition(long value)
        {
            if (!LeagueLobbyRoomService.IsChoiceValue(LeagueLobbyRoomAction.BotPosition, value)) return null;
            var index = (int)(value / 10) - 1;
            return Bots != null && index < Bots.Count ? Bots[index] : null;
        }

        internal bool CanSetPositions { get { return Phase == "Lobby" && ShowPositions && IsSpectator == false; } }
        internal bool CanSpectate { get { return Phase == "Lobby" && IsCustom && IsSpectator == false &&
            (SpectatorPolicy == "LobbyAllowed" || SpectatorPolicy == "FriendsAllowed" || SpectatorPolicy == "AllAllowed"); } }
        internal bool CanQueue { get { return (Phase == "None" || Phase == "Lobby" && IsLeader) &&
            QueueChoices != null && QueueChoices.Count > 0; } }
        internal string QueueName
        {
            get
            {
                string name;
                if (IsCustom && !string.IsNullOrWhiteSpace(CustomName) && CustomName.Length <= 128 && !CustomName.Any(char.IsControl))
                    return CustomName;
                return QueueChoices != null && QueueChoices.TryGetValue(QueueId, out name)
                    ? name : LeagueLobbyRoomText.QueueLabel(QueueId);
            }
        }
        internal bool CanCreateCustom { get { return Phase == "None" && LegacyCustom; } }
        internal bool CanCreateCustomQueue { get { return Phase == "None" && CustomQueues != null && CustomQueues.Count > 0; } }
        internal bool AllowsCustomQueue(long value)
        {
            LeagueLobbyCustomQueue queue;
            return CanCreateCustomQueue && LeagueLobbyRoomService.ValidCustomQueueValue(value) &&
                CustomQueues.TryGetValue((int)(value / 100), out queue) && value % 100 / 10 <= queue.TeamSize;
        }
        internal void CopyCatalog(LeagueLobbyRoomSnapshot source)
        {
            QueueChoices = source.QueueChoices; CustomQueues = source.CustomQueues; LegacyCustom = source.LegacyCustom;
        }
        internal bool CanStartCustom { get { return Phase == "Lobby" && IsCustom && IsLeader && IsSpectator == false && StartActivity == true; } }
        internal bool CanLeave { get { return Phase == "Lobby"; } }
        internal bool CanManageMembers { get { return Phase == "Lobby" && IsLeader; } }

        internal bool Allows(LeagueLobbyRoomAction action, long value)
        {
            switch (action)
            {
                case LeagueLobbyRoomAction.JoinListedRoom: return CanJoinListedRoom(value);
                case LeagueLobbyRoomAction.JoinLockedListedRoom: return CanJoinListedRoom(value, true);
                case LeagueLobbyRoomAction.JoinFriend: return CanJoinFriend(value);
                case LeagueLobbyRoomAction.InviteFriend: return CanInviteFriend(value);
                case LeagueLobbyRoomAction.InviteRecent: return CanInviteRecent(value);
                case LeagueLobbyRoomAction.BotAdd:
                case LeagueLobbyRoomAction.BotEdit:
                case LeagueLobbyRoomAction.BotRemove:
                case LeagueLobbyRoomAction.BotPosition: return AllowsBot(action, value);
                case LeagueLobbyRoomAction.CustomCreate: return CanCreateCustom && value == 5;
                case LeagueLobbyRoomAction.CustomQueue: return AllowsCustomQueue(value);
                case LeagueLobbyRoomAction.CustomStart: return CanStartCustom && value == 0;
                case LeagueLobbyRoomAction.Queue: return CanQueue && LeagueLobbyRoomService.IsQueueId(value) && QueueChoices.ContainsKey((int)value);
                case LeagueLobbyRoomAction.Leave: return CanLeave && value == 0;
                case LeagueLobbyRoomAction.Positions: return CanSetPositions && LeagueLobbyRoomService.ValidRolePair(value);
                case LeagueLobbyRoomAction.Spectator: return CanSpectate && value == 0;
                case LeagueLobbyRoomAction.SwitchCustomTeam: return CanSwitchCustomTeam(value);
                case LeagueLobbyRoomAction.GrantInvite:
                case LeagueLobbyRoomAction.RevokeInvite:
                    return CanManageMembers && CanToggleInvite && value > 0 && value != SelfId &&
                        Members.Any(x => x.Id == value && !x.IsLeader &&
                            x.CanInvite == (action == LeagueLobbyRoomAction.RevokeInvite));
                case LeagueLobbyRoomAction.Kick:
                case LeagueLobbyRoomAction.Promote:
                    return CanManageMembers && value > 0 && value != SelfId && Members.Any(x => x.Id == value);
                default: return false;
            }
        }

        internal bool SameRoom(LeagueLobbyRoomSnapshot other)
        {
            return other != null && LeagueEncounterReplayService.SessionMatches(Owner, other.Owner) &&
                SelfId == other.SelfId && Phase == other.Phase && PartyId == other.PartyId &&
                QueueId == other.QueueId && IsLeader == other.IsLeader &&
                ShowPositions == other.ShowPositions && FirstRole == other.FirstRole && SecondRole == other.SecondRole &&
                IsSpectator == other.IsSpectator && IsCustom == other.IsCustom &&
                SpectatorPolicy == other.SpectatorPolicy && CanToggleInvite == other.CanToggleInvite &&
                CustomMap == other.CustomMap && CustomTeamSize == other.CustomTeamSize && CustomMode == other.CustomMode &&
                CustomName == other.CustomName && StartActivity == other.StartActivity &&
                CanInviteFriends == other.CanInviteFriends && LobbyCapacity == other.LobbyCapacity &&
                (PendingInvites == null) == (other.PendingInvites == null) &&
                (PendingInvites ?? new List<long>()).SequenceEqual(other.PendingInvites ?? new List<long>()) &&
                BlueCount == other.BlueCount && RedCount == other.RedCount && MaxTeamSize == other.MaxTeamSize &&
                LocalCustomTeam == other.LocalCustomTeam && LocalCustomSpectator == other.LocalCustomSpectator &&
                (Bots == null) == (other.Bots == null) &&
                (Bots ?? new List<LeagueLobbyBot>()).Select(x => new { x.Id, x.Uuid, x.Team, x.Champion, x.Difficulty, x.Position })
                    .SequenceEqual((other.Bots ?? new List<LeagueLobbyBot>()).Select(x => new { x.Id, x.Uuid, x.Team, x.Champion, x.Difficulty, x.Position })) &&
                Members.OrderBy(x => x.Id).Select(x => new { x.Id, x.IsLeader, x.CanInvite }).SequenceEqual(
                    other.Members.OrderBy(x => x.Id).Select(x => new { x.Id, x.IsLeader, x.CanInvite }));
        }
    }

    internal sealed class LeagueLobbyRoomResult
    {
        internal string State { get; set; }
        internal LeagueLobbyRoomSnapshot Snapshot { get; set; }
    }

    internal sealed class LeagueLobbyRoomService
    {
        internal const string CustomGamesPath = "/lol-lobby/v1/custom-games";
        internal const string RecentSummonersPath = "/lol-match-history/v1/recently-played-summoners";
        internal const string QueueCatalogPath = "/lol-game-queues/v1/queues";
        internal const string CustomStartPath = "/lol-lobby/v1/lobby/custom/start-champ-select";
        internal const string CustomRoomName = "GGman 自定义";
        internal static bool IsListedJoin(LeagueLobbyRoomAction action) =>
            action == LeagueLobbyRoomAction.JoinListedRoom || action == LeagueLobbyRoomAction.JoinLockedListedRoom;
        internal static bool ValidJoinPassword(string value) =>
            !string.IsNullOrWhiteSpace(value) && value.Length <= 32 && !value.Any(char.IsControl);
        internal static bool IsCustomCreation(LeagueLobbyRoomAction action) { return action == LeagueLobbyRoomAction.CustomCreate || action == LeagueLobbyRoomAction.CustomQueue; }
        private static readonly string[] SpectatorPolicies = { "", "NotAllowed", "LobbyAllowed", "FriendsAllowed", "AllAllowed" };
        internal static string CustomPolicy(long id) { return id >= 1 && id <= 4 ? SpectatorPolicies[(int)id] : null; }
        internal static string CustomPolicyLabel(int id)
        {
            switch (id) { case 1: return "禁止观战"; case 2: return "房间内"; case 3: return "好友"; case 4: return "所有人"; default: return ""; }
        }
        internal static bool ValidCustomQueueValue(long value)
        {
            return value > 0 && IsQueueId(value / 100) && value % 100 / 10 >= 1 &&
                value % 100 / 10 <= 5 && CustomPolicy(value % 10) != null;
        }
        internal const string AvailableBotsPath = "/lol-lobby/v2/lobby/custom/available-bots";
        internal const string RecommendedBotPositionsPath = "/lol-perks/v1/recommended-champion-positions";
        internal const string BotsEnabledPath = "/lol-lobby/v2/lobby/custom/bots-enabled";
        private static readonly string[] BotDifficulties = { "", "NONE", "EASY", "MEDIUM", "HARD", "INTRO", "TUTORIAL", "UBER" };
        internal static string DifficultyName(int value) { return value > 0 && value < BotDifficulties.Length ? BotDifficulties[value] : null; }
        internal static string DifficultyLabel(int value)
        {
            switch (value) { case 1: return "默认"; case 2: return "新手"; case 3: return "一般"; case 4: return "困难";
                case 5: return "入门"; case 6: return "教学"; case 7: return "高级"; default: return "未知"; }
        }
        internal static bool IsChoiceAction(LeagueLobbyRoomAction action)
        {
            return action == LeagueLobbyRoomAction.JoinFriend || action == LeagueLobbyRoomAction.InviteFriend ||
                action == LeagueLobbyRoomAction.BotAdd || action == LeagueLobbyRoomAction.BotEdit || action == LeagueLobbyRoomAction.BotRemove ||
                action == LeagueLobbyRoomAction.BotPosition || IsListedJoin(action) ||
                action == LeagueLobbyRoomAction.InviteRecent;
        }
        internal static bool IsChoiceValue(LeagueLobbyRoomAction action, long value)
        {
            if (action == LeagueLobbyRoomAction.JoinFriend || action == LeagueLobbyRoomAction.InviteFriend ||
                action == LeagueLobbyRoomAction.InviteRecent) return value > 0;
            if (IsListedJoin(action)) return value >= 1 && value <= 512;
            if (action == LeagueLobbyRoomAction.BotRemove) return value > 0 && value <= 25;
            if (action == LeagueLobbyRoomAction.BotPosition)
                return value / 10 >= 1 && value / 10 <= 25 && value % 10 >= 1 && value % 10 <= 5;
            if (action != LeagueLobbyRoomAction.BotAdd && action != LeagueLobbyRoomAction.BotEdit || value <= 0 || value >= 26000000) return false;
            var index = value / 1000000;
            var champion = value % 1000000 / 100;
            var team = value % 100 / 10;
            return (action == LeagueLobbyRoomAction.BotAdd ? index == 0 : index > 0) &&
                champion > 0 && champion <= 9999 && (team == 1 || team == 2) &&
                DifficultyName((int)(value % 10)) != null;
        }
        internal static bool SafeSegment(string value)
        {
            return !string.IsNullOrEmpty(value) && value.Length <= 128 &&
                value.All(x => x >= '0' && x <= '9' || x >= 'a' && x <= 'z' || x >= 'A' && x <= 'Z' || x == '-' || x == '_');
        }
        private readonly ILeagueClientApi _read;
        private readonly ILeagueLobbyRoomWriteApi _write;
        private readonly Func<LeagueClientSession> _session;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private LeagueLobbyRoomSnapshot _uncertainRoom;

        internal LeagueLobbyRoomService(ILeagueClientApi read, ILeagueLobbyRoomWriteApi write, Func<LeagueClientSession> session)
        {
            _read = read ?? throw new ArgumentNullException(nameof(read));
            _write = write ?? throw new ArgumentNullException(nameof(write));
            _session = session ?? throw new ArgumentNullException(nameof(session));
        }

        internal static bool IsQueueId(long id) { return id > 0 && id <= 100000; }
        private static readonly string[] RoleNames = { "", "TOP", "JUNGLE", "MIDDLE", "BOTTOM", "UTILITY", "FILL" };
        internal static string RoleName(long id) { return id >= 1 && id <= 6 ? RoleNames[(int)id] : null; }
        internal static bool ValidRolePair(long value)
        {
            return value >= 11 && value <= 66 && RoleName(value / 10) != null &&
                RoleName(value % 10) != null && value / 10 != value % 10;
        }
        internal static int BotRoleId(string role)
        {
            var id = RoleId(role);
            return id <= 5 ? id : 0;
        }
        private static int RoleId(object value) { return Math.Max(0, System.Array.IndexOf(RoleNames, value as string)); }

        internal static Dictionary<int, string> ParseQueueCatalog(byte[] bytes)
        {
            Dictionary<int, LeagueLobbyCustomQueue> custom;
            bool legacy;
            return ParseQueueCatalog(bytes, out custom, out legacy);
        }

        internal static Dictionary<int, string> ParseQueueCatalog(byte[] bytes,
            out Dictionary<int, LeagueLobbyCustomQueue> custom, out bool legacy)
        {
            custom = null; legacy = false;
            if (bytes == null || bytes.Length == 0 || bytes.Length > 2 * 1024 * 1024) return null;
            object[] rows;
            try { rows = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }
                .DeserializeObject(Encoding.UTF8.GetString(bytes)) as object[]; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            if (rows == null || rows.Length > 2048) return null;
            var choices = new Dictionary<int, string>();
            var customChoices = new Dictionary<int, LeagueLobbyCustomQueue>();
            bool legacyObserved = false, modernObserved = false;
            var seen = new HashSet<int>();
            foreach (var entry in rows)
            {
                var row = entry as Dictionary<string, object>;
                if (row == null) return null;
                var rawId = Value(row, "id");
                if (!(rawId is int) && !(rawId is long)) continue;
                var id = Long(row, "id");
                if (id != 0 && !IsQueueId(id)) continue;
                if (!seen.Add((int)id)) return null;
                var isCustom = Bool(row, "isCustom");
                if (id > 0 && isCustom == true) modernObserved = true;
                var visible = Value(row, "isVisible");
                var name = Value(row, "name") as string;
                if (!string.Equals(Value(row, "queueAvailability") as string, "Available", StringComparison.Ordinal) ||
                    !(visible is bool) || !(bool)visible ||
                    string.IsNullOrWhiteSpace(name) || name.Length > 80 || name.Any(char.IsControl)) continue;
                if (isCustom == true)
                {
                    var map = Long(row, "mapId");
                    var mode = Value(row, "gameMode") as string;
                    var size = Long(row, "numPlayersPerTeam");
                    if (map != 11 && map != 12 || map == 11 && mode != "CLASSIC" || map == 12 && mode != "ARAM" ||
                        size < 1 || size > 5) continue;
                    if (id == 0) { legacyObserved = map == 11 && size == 5; continue; }
                    customChoices.Add((int)id, new LeagueLobbyCustomQueue { Map = (int)map, Mode = mode, TeamSize = (int)size, Name = name.Trim() });
                    continue;
                }
                if (id > 0) choices.Add((int)id, name.Trim());
            }
            custom = customChoices;
            legacy = legacyObserved && !modernObserved;
            return choices;
        }

        internal static List<LeagueLobbyListedRoom> ParseListedRooms(byte[] bytes)
        {
            const int limit = 1024 * 1024;
            if (bytes == null || bytes.Length == 0 || bytes.Length > limit) return null;
            object[] rows;
            try
            {
                rows = new JavaScriptSerializer { MaxJsonLength = limit }
                    .DeserializeObject(new UTF8Encoding(false, true).GetString(bytes)) as object[];
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            if (rows == null || rows.Length > 512) return null;
            var rooms = new List<LeagueLobbyListedRoom>(rows.Length);
            foreach (var entry in rows)
            {
                var row = entry as Dictionary<string, object>;
                var name = Value(row, "lobbyName") as string;
                var lockStatus = Bool(row, "hasPassword");
                var players = Long(row, "filledPlayerSlots");
                var capacity = Long(row, "maxPlayerSlots");
                if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || name.Any(ch => char.IsControl(ch) ||
                    char.GetUnicodeCategory(ch) == UnicodeCategory.Format) ||
                    !lockStatus.HasValue ||
                    !(Value(row, "filledPlayerSlots") is int || Value(row, "filledPlayerSlots") is long) ||
                    capacity < 1 || capacity > 20 || players < 0 || players > capacity) return null;
                var party = Value(row, "partyId") as string;
                rooms.Add(new LeagueLobbyListedRoom { Name = name, Party = SafeSegment(party) ? party : null, Players = (int)players,
                    Capacity = (int)capacity, Locked = lockStatus.Value });
            }
            return rooms;
        }

        private async Task ReadListedRoomsAsync(LeagueLobbyRoomSnapshot snapshot, CancellationToken token)
        {
            using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                budget.CancelAfter(TimeSpan.FromMilliseconds(1100));
                try
                {
                    snapshot.ListedRooms = ParseListedRooms(await _read.TryGetBytesAsync(CustomGamesPath,
                        budget.Token).ConfigureAwait(false));
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
                catch (Exception) when (!token.IsCancellationRequested) { }
            }
        }

        private async Task ReadQueueCatalogAsync(LeagueLobbyRoomSnapshot snapshot, CancellationToken token)
        {
            using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                budget.CancelAfter(TimeSpan.FromSeconds(2));
                try
                {
                    Dictionary<int, LeagueLobbyCustomQueue> custom;
                    bool legacy;
                    snapshot.QueueChoices = ParseQueueCatalog(await _read.TryGetBytesAsync(QueueCatalogPath, budget.Token).ConfigureAwait(false),
                        out custom, out legacy);
                    snapshot.CustomQueues = custom; snapshot.LegacyCustom = legacy;
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
                catch (Exception) when (!token.IsCancellationRequested) { }
            }
        }

        internal async Task<LeagueLobbyRoomSnapshot> ReadAsync(CancellationToken token, bool includeQueues = true)
        {
            await _gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    deadline.CancelAfter(TimeSpan.FromSeconds(5));
                    try { return await ReadCoreAsync(_session(), deadline.Token, includeQueues, includeQueues, includeRoomBrowser: includeQueues, includeRecentInvites: includeQueues).ConfigureAwait(false); }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
                }
            }
            finally { _gate.Release(); }
        }

        internal async Task<LeagueLobbyRoomResult> ApplyAsync(LeagueLobbyRoomSnapshot expected,
            LeagueLobbyRoomAction action, long value, CancellationToken token, LeagueLobbyCustomOptions options = null)
        {
            await _gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var lockedJoin = action == LeagueLobbyRoomAction.JoinLockedListedRoom;
                if (expected == null || !expected.Allows(action, value) || !Current(expected.Owner) ||
                    (lockedJoin ? options?.Name != null || !ValidJoinPassword(options?.Password) :
                        options != null && (!IsCustomCreation(action) || !options.Valid)))
                    return Result("stale", null);
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    deadline.CancelAfter(TimeSpan.FromSeconds(9));
                    var ct = deadline.Token;
                    try
                    {
                        var choiceAction = IsChoiceAction(action);
                        var needsCatalog = action == LeagueLobbyRoomAction.Queue || action == LeagueLobbyRoomAction.CustomCreate ||
                            action == LeagueLobbyRoomAction.CustomQueue;
                        var fresh = await ReadCoreAsync(expected.Owner, ct, needsCatalog, expected.IncludesChoices || choiceAction,
                            includeBotPositions: action == LeagueLobbyRoomAction.BotAdd,
                            includeRoomBrowser: IsListedJoin(action),
                            includeRecentInvites: action == LeagueLobbyRoomAction.InviteRecent).ConfigureAwait(false);
                        if (fresh != null && !needsCatalog && fresh.SelfId == expected.SelfId)
                            fresh.CopyCatalog(expected);
                        if (!expected.SameRoom(fresh) || !fresh.Allows(action, value) ||
                            action == LeagueLobbyRoomAction.CustomQueue && !SameCustomQueue(expected, fresh, value) ||
                            choiceAction && !SameChoice(expected, fresh, action, value)) return Result("stale", fresh);
                        if (action == LeagueLobbyRoomAction.Queue && fresh.Phase == "Lobby" && fresh.QueueId == value ||
                            action == LeagueLobbyRoomAction.Positions && fresh.FirstRole * 10 + fresh.SecondRole == value)
                            return Result("already", fresh);
                        if (_uncertainRoom != null && _uncertainRoom.SameRoom(fresh))
                            return Result("unverified", fresh);

                        // An unresolved mutation owns the unchanged room, including different actions.
                        ct.ThrowIfCancellationRequested();
                        var selectionWriter = _write as ILeagueLobbyRoomChoiceWriteApi;
                        var customWriter = _write as ILeagueLobbyCustomWriteApi;
                        var lockedWriter = _write as ILeagueLobbyLockedJoinWriteApi;
                        if (lockedJoin ? lockedWriter == null : choiceAction && selectionWriter == null ||
                            options != null && customWriter == null)
                            return Result("stale", fresh);
                        var uuid = action == LeagueLobbyRoomAction.BotAdd || action == LeagueLobbyRoomAction.BotEdit
                            ? Guid.NewGuid().ToString("D") : null;
                        _uncertainRoom = fresh;
                        var response = lockedJoin
                            ? await lockedWriter.TryJoinLockedRoomAsync(fresh, value, options.Password, ct).ConfigureAwait(false)
                            : options != null
                            ? await customWriter.TryCreateCustomAsync(action, value, options, fresh.Owner, ct).ConfigureAwait(false)
                            : choiceAction
                                ? await selectionWriter.TryApplyRoomChoiceAsync(fresh, action, value, uuid, ct).ConfigureAwait(false)
                                : await _write.TryApplyRoomAsync(action, value, fresh.Owner, ct).ConfigureAwait(false);
                        var confirmedState = !lockedJoin && options != null && options.Password.Length > 0 ? "password-unverified" : "confirmed";
                        if (response != null && response.StatusCode >= 400 && response.StatusCode < 500 && response.StatusCode != 408)
                        {
                            _uncertainRoom = null;
                            return Result("rejected", fresh);
                        }
                        LeagueLobbyRoomSnapshot observed = null;
                        for (var attempt = 0; attempt < 3; attempt++)
                        {
                            if (attempt > 0) await Task.Delay(350, ct).ConfigureAwait(false);
                            observed = await ReadCoreAsync(fresh.Owner, ct, allowDraft: action == LeagueLobbyRoomAction.CustomStart).ConfigureAwait(false);
                            if (observed == null || observed.SelfId != fresh.SelfId) { observed = null; break; }
                            observed.CopyCatalog(fresh);
                            if (Confirms(fresh, observed, action, value, uuid, options?.Name))
                            {
                                _uncertainRoom = null;
                                if (action == LeagueLobbyRoomAction.CustomStart) return Result(confirmedState, null);
                                if (fresh.IncludesChoices)
                                {
                                    try
                                    {
                                        var refreshed = await ReadCoreAsync(fresh.Owner, ct, includeChoices: true,
                                            includeRecentInvites: action == LeagueLobbyRoomAction.InviteRecent).ConfigureAwait(false);
                                        if (refreshed == null || refreshed.SelfId != fresh.SelfId)
                                            return Result(confirmedState, null);
                                        refreshed.CopyCatalog(fresh);
                                        observed = refreshed;
                                    }
                                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result(confirmedState, null); }
                                    catch (Exception) when (!token.IsCancellationRequested) { return Result(confirmedState, null); }
                                }
                                return Result(confirmedState, observed);
                            }
                            if (!fresh.SameRoom(observed)) break;
                        }
                        return Result("unverified", observed);
                    }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("unverified", null); }
                }
            }
            finally { _gate.Release(); }
        }

        private static bool SameCustomQueue(LeagueLobbyRoomSnapshot expected, LeagueLobbyRoomSnapshot fresh, long value)
        {
            LeagueLobbyCustomQueue a, b;
            var id = (int)(value / 100);
            return expected.CustomQueues != null && fresh.CustomQueues != null &&
                expected.CustomQueues.TryGetValue(id, out a) && fresh.CustomQueues.TryGetValue(id, out b) &&
                a.Map == b.Map && a.Mode == b.Mode && a.TeamSize == b.TeamSize;
        }

        private static bool SameChoice(LeagueLobbyRoomSnapshot expected, LeagueLobbyRoomSnapshot fresh,
            LeagueLobbyRoomAction action, long value)
        {
            if (IsListedJoin(action))
            {
                var selected = expected.ListedRoom(value);
                var current = fresh.ListedRoom(value);
                return selected != null && current != null && selected.Party == current.Party &&
                    selected.Name == current.Name && selected.Capacity == current.Capacity;
            }
            if (action == LeagueLobbyRoomAction.InviteRecent)
            {
                var selected = expected.RecentInvitees?.SingleOrDefault(x => x.Id == value);
                var current = fresh.RecentInvitees?.SingleOrDefault(x => x.Id == value);
                return selected != null && current != null && selected.Puuid == current.Puuid && selected.GameId == current.GameId;
            }
            if (action != LeagueLobbyRoomAction.JoinFriend && action != LeagueLobbyRoomAction.InviteFriend) return true;
            var old = expected.Friends.FirstOrDefault(x => x.Id == value);
            var next = fresh.Friends.FirstOrDefault(x => x.Id == value);
            return old != null && next != null && old.Puuid == next.Puuid &&
                (action != LeagueLobbyRoomAction.JoinFriend || old.Party == next.Party);
        }

        private bool Current(LeagueClientSession owner)
        {
            return LeagueEncounterReplayService.SessionMatches(owner, _session());
        }

        private async Task<LeagueLobbyRoomSnapshot> ReadCoreAsync(LeagueClientSession owner, CancellationToken token, bool includeQueues = false, bool includeChoices = false, bool allowDraft = false, bool includeBotPositions = false, bool includeRoomBrowser = false, bool includeRecentInvites = false)
        {
            if (owner == null || !Current(owner)) return null;
            var phase = await ReadPhaseAsync(token).ConfigureAwait(false);
            if (phase != "None" && phase != "Lobby" && !(allowDraft && phase == "ChampSelect")) return null;
            var account = Object(await _read.TryGetBytesAsync(LeaguePostGameAutomationController.CurrentSummonerPath, token).ConfigureAwait(false));
            var self = Long(account, "summonerId");
            if (self <= 0 || !Current(owner)) return null;
            var result = phase != "Lobby"
                ? new LeagueLobbyRoomSnapshot { Owner = owner, SelfId = self, Phase = phase }
                : ParseLobby(await _read.TryGetBytesAsync(LeagueLiveDataService.LobbyPath, token).ConfigureAwait(false), owner, self);
            if (result == null || !Current(owner)) return null;
            result.IncludesChoices = includeChoices;
            if (includeQueues)
                await ReadQueueCatalogAsync(result, token).ConfigureAwait(false);
            if (includeChoices)
            {
                using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    budget.CancelAfter(TimeSpan.FromSeconds(2));
                    try
                    {
                        if (result.Phase == "None" || result.CanInviteFriends)
                            result.Friends = ParseFriends(await _read.TryGetBytesAsync(LeagueFriendActivityService.FriendsPath,
                                budget.Token).ConfigureAwait(false), result.SelfId, result.PartyId);
                        if (result.IsCustom && result.IsLeader && result.Bots != null)
                        {
                            var enabled = await _read.TryGetBytesAsync(BotsEnabledPath, budget.Token).ConfigureAwait(false);
                            result.BotsEnabled = enabled != null && Encoding.UTF8.GetString(enabled).Trim() == "true";
                            if (result.BotsEnabled)
                            {
                                result.BotChoices = ParseBotChoices(await _read.TryGetBytesAsync(AvailableBotsPath,
                                    budget.Token).ConfigureAwait(false));
                                if (includeBotPositions && result.BotChoices?.Count > 0 && Current(owner))
                                    result.BotRoleRecommendations = ParseBotRoleRecommendations(await _read.TryGetBytesAsync(
                                        RecommendedBotPositionsPath, budget.Token).ConfigureAwait(false));
                            }
                        }
                    }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
                    catch (Exception) when (!token.IsCancellationRequested) { }
                }
            }
            if (includeRoomBrowser && phase == "None" && Current(owner))
                await ReadListedRoomsAsync(result, token).ConfigureAwait(false);
            if (includeRecentInvites && phase == "Lobby" && result.CanInviteFriends && result.IsSpectator == false &&
                result.LobbyCapacity > result.Members.Count && Current(owner))
                await ReadRecentInviteesAsync(result, token).ConfigureAwait(false);
            var finalAccount = Object(await _read.TryGetBytesAsync(LeaguePostGameAutomationController.CurrentSummonerPath, token).ConfigureAwait(false));
            var finalPhase = await ReadPhaseAsync(token).ConfigureAwait(false);
            return finalPhase == phase && Long(finalAccount, "summonerId") == self && Current(owner) ? result : null;
        }

        private async Task<string> ReadPhaseAsync(CancellationToken token)
        {
            var bytes = await _read.TryGetBytesAsync(LeaguePostGameAutomationController.GameflowPhasePath, token).ConfigureAwait(false);
            if (bytes == null || bytes.Length == 0 || bytes.Length > 256) return null;
            try { return new JavaScriptSerializer().Deserialize<string>(Encoding.UTF8.GetString(bytes)); }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        internal static LeagueLobbyRoomSnapshot ParseLobby(byte[] bytes, LeagueClientSession owner, long self)
        {
            var root = Object(bytes);
            var local = Value(root, "localMember") as Dictionary<string, object>;
            var game = Value(root, "gameConfig") as Dictionary<string, object>;
            var members = Value(root, "members") as object[];
            var party = Value(root, "partyId") as string;
            var leader = Value(local, "isLeader");
            var queue = Value(game, "queueId");
            if (self <= 0 || Long(local, "summonerId") != self || !(leader is bool) ||
                !(queue is int) || (int)queue < 0 || string.IsNullOrWhiteSpace(party) ||
                party.Length > 128 || members == null || members.Length == 0 || members.Length > 25)
                return null;
            var result = new LeagueLobbyRoomSnapshot { Owner = owner, SelfId = self, Phase = "Lobby",
                PartyId = party, QueueId = (int)queue, IsLeader = (bool)leader,
                ShowPositions = Bool(game, "showPositionSelector") == true,
                FirstRole = RoleId(Value(local, "firstPositionPreference")),
                SecondRole = RoleId(Value(local, "secondPositionPreference")),
                IsSpectator = Bool(local, "isSpectator"),
                IsCustom = Bool(game, "isCustom") == true,
                CustomMap = Long(game, "mapId") > 0 && Long(game, "mapId") <= int.MaxValue ? (int)Long(game, "mapId") : 0,
                CustomTeamSize = Long(game, "maxTeamSize") > 0 && Long(game, "maxTeamSize") <= 12 ? (int)Long(game, "maxTeamSize") : 0,
                CustomName = Value(game, "customLobbyName") as string,
                CustomMode = Value(game, "gameMode") as string,
                StartActivity = Bool(root, "canStartActivity"),
                SpectatorPolicy = Value(game, "customSpectatorPolicy") as string,
                CanToggleInvite = Bool(local, "allowedToggleInvite") == true,
                CanInviteFriends = Bool(local, "allowedInviteOthers") == true,
                LobbyCapacity = Long(game, "maxLobbySize") > 0 && Long(game, "maxLobbySize") <= 25 ? (int)Long(game, "maxLobbySize") : 0,
                PendingInvites = ParsePendingInvites(Value(root, "invitations")) };
            if (result.IsCustom) ReadCustomRoster(result, game);
            var seen = new HashSet<long>();
            foreach (var value in members)
            {
                var row = value as Dictionary<string, object>;
                if (row == null) return null;
                if (Value(row, "isBot") is bool && (bool)Value(row, "isBot")) continue;
                var id = Long(row, "summonerId");
                if (id <= 0 || !seen.Add(id)) return null;
                var name = Value(row, "summonerName") as string ?? Value(row, "gameName") as string;
                if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || name.Any(char.IsControl))
                    name = "#" + id.ToString(CultureInfo.InvariantCulture);
                result.Members.Add(new LeagueLobbyRoomMember { Id = id, Name = name,
                    IsLeader = Bool(row, "isLeader") == true, CanInvite = Bool(row, "allowedInviteOthers") });
            }
            return seen.Contains(self) ? result : null;
        }

        private static List<long> ParsePendingInvites(object value)
        {
            var rows = value as object[];
            if (rows == null || rows.Length > 1000) return null;
            var ids = new HashSet<long>();
            foreach (var item in rows)
            {
                var row = item as Dictionary<string, object>;
                var id = Long(row, "toSummonerId");
                var state = Value(row, "state") as string;
                if (id <= 0 || string.IsNullOrEmpty(state)) return null;
                if (state == "Requested" || state == "Pending" || state == "Accepted" || state == "Joined" || state == "OnHold")
                    ids.Add(id);
            }
            return ids.OrderBy(x => x).ToList();
        }

        internal static List<LeagueLobbyFriendChoice> ParseRecentInvitees(byte[] bytes, long self, IEnumerable<string> blocked)
        {
            var rows = Array(bytes);
            if (rows == null || rows.Length > 512 || blocked == null) return null;
            var excluded = new HashSet<string>(blocked, StringComparer.OrdinalIgnoreCase);
            var choices = new List<LeagueLobbyFriendChoice>();
            foreach (var item in rows)
            {
                var row = item as Dictionary<string, object>;
                var id = Long(row, "summonerId");
                var gameId = Long(row, "gameId");
                var puuid = Value(row, "puuid") as string;
                var name = Value(row, "gameName") as string ?? Value(row, "summonerName") as string;
                if (id <= 0 || id == self || gameId <= 0 || !LeagueFriendInvitationController.IsSafePuuid(puuid) ||
                    excluded.Contains(puuid) || string.IsNullOrWhiteSpace(name) || name.Length > 96 ||
                    name.Any(ch => char.IsControl(ch) || char.GetUnicodeCategory(ch) == UnicodeCategory.Format)) continue;
                choices.Add(new LeagueLobbyFriendChoice { Id = id, GameId = gameId, Puuid = puuid, Name = name });
            }
            var aliases = new HashSet<string>(choices.GroupBy(x => x.Puuid, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Select(x => x.Id).Distinct().Count() != 1).Select(group => group.Key), StringComparer.OrdinalIgnoreCase);
            return choices.GroupBy(x => x.Id).Where(group => group.Select(x => x.Puuid).Distinct(StringComparer.Ordinal).Count() == 1 &&
                !aliases.Contains(group.First().Puuid)).Select(group => group.OrderByDescending(x => x.GameId).First())
                .OrderByDescending(x => x.GameId).ThenBy(x => x.Id).Take(25).ToList();
        }

        private async Task ReadRecentInviteesAsync(LeagueLobbyRoomSnapshot result, CancellationToken token)
        {
            using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                budget.CancelAfter(TimeSpan.FromMilliseconds(1100));
                try
                {
                    var resources = await Task.WhenAll(_read.TryGetBytesAsync(RecentSummonersPath, budget.Token),
                        _read.TryGetBytesAsync(LeagueSocialManagementService.BlockedPath, budget.Token)).ConfigureAwait(false);
                    var blocked = LeagueSocialManagementService.ParseRows(resources[1], "blocked");
                    if (!budget.IsCancellationRequested && blocked != null)
                        result.RecentInvitees = ParseRecentInvitees(resources[0], result.SelfId, blocked.SelectMany(x => new[] { x.Id, x.Puuid }));
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
                catch (Exception) when (!token.IsCancellationRequested) { }
            }
        }

        internal static List<LeagueLobbyFriendChoice> ParseFriends(byte[] bytes, long self, string ownParty)
        {
            var rows = Array(bytes);
            if (rows == null || rows.Length > 3000) return null;
            var result = new List<LeagueLobbyFriendChoice>();
            var seen = new HashSet<long>();
            foreach (var entry in rows)
            {
                var row = entry as Dictionary<string, object>;
                var id = Long(row, "summonerId");
                var puuid = Value(row, "puuid") as string;
                if (id <= 0 || id == self || !LeagueFriendInvitationController.IsSafePuuid(puuid)) continue;
                if (!seen.Add(id)) return null;
                if (Value(row, "availability") as string != "chat") continue;
                var lol = Value(row, "lol") as Dictionary<string, object>;
                var pty = Value(lol, "pty") as Dictionary<string, object>;
                var ptyText = Value(lol, "pty") as string;
                if (pty == null && !string.IsNullOrWhiteSpace(ptyText) && ptyText.Length <= 4096)
                    pty = Object(Encoding.UTF8.GetBytes(ptyText));
                var party = Value(pty, "partyId") as string ?? Value(lol, "lobbyId") as string ?? Value(lol, "partyId") as string;
                var status = Value(lol, "gameStatus") as string;
                var open = string.Equals(Value(lol, "ptyType") as string, "open", StringComparison.OrdinalIgnoreCase);
                var name = Value(row, "gameName") as string ?? Value(row, "name") as string;
                if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || name.Any(char.IsControl))
                    name = "#" + id.ToString(CultureInfo.InvariantCulture);
                result.Add(new LeagueLobbyFriendChoice { Id = id, Puuid = puuid, Name = name, Party = party,
                    CanInvite = true, CanJoin = open && SafeSegment(party) && party != ownParty &&
                        (string.Equals(status, "outOfGame", StringComparison.OrdinalIgnoreCase) ||
                         status != null && status.StartsWith("hosting", StringComparison.OrdinalIgnoreCase)) });
            }
            return result.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Id).ToList();
        }

        internal static Dictionary<int, string[]> ParseBotRoleRecommendations(byte[] bytes)
        {
            var rows = Object(bytes);
            if (rows == null || rows.Count > 1000) return null;
            var result = new Dictionary<int, string[]>();
            foreach (var row in rows)
            {
                if (!int.TryParse(row.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var champion) ||
                    champion <= 0 || champion > 9999 || row.Key != champion.ToString(CultureInfo.InvariantCulture)) continue;
                var positions = Value(row.Value as Dictionary<string, object>, "recommendedPositions") as object[];
                if (positions == null || positions.Length == 0 || positions.Length > 5 ||
                    positions.Any(x => BotRoleId(x as string) == 0)) continue;
                var distinct = positions.Cast<string>().Distinct(StringComparer.Ordinal).ToArray();
                if (distinct.Length == positions.Length) result.Add(champion, distinct);
            }
            return result;
        }

        internal static List<LeagueLobbyBotChoice> ParseBotChoices(byte[] bytes)
        {
            var rows = Array(bytes);
            if (rows == null || rows.Length > 1000) return null;
            var result = new List<LeagueLobbyBotChoice>();
            var seen = new HashSet<long>();
            foreach (var entry in rows)
            {
                var row = entry as Dictionary<string, object>;
                var id = Long(row, "id");
                if (id <= 0 || id > 9999 || !seen.Add(id)) return null;
                var name = Value(row, "name") as string;
                var difficulties = Value(row, "botDifficulties") as object[];
                if (Bool(row, "active") != true || string.IsNullOrWhiteSpace(name) || name.Length > 128 ||
                    name.Any(char.IsControl) || difficulties == null || difficulties.Length > 20) continue;
                foreach (var difficulty in difficulties.Select(x => System.Array.IndexOf(BotDifficulties, x as string)).Distinct())
                    if (difficulty > 0) result.Add(new LeagueLobbyBotChoice { Champion = (int)id, Difficulty = difficulty, Name = name });
            }
            return result.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Difficulty).ToList();
        }

        private static void ReadCustomRoster(LeagueLobbyRoomSnapshot result, Dictionary<string, object> game)
        {
            var blue = Value(game, "customTeam100") as object[];
            var red = Value(game, "customTeam200") as object[];
            var max = Long(game, "maxTeamSize");
            if (blue == null || red == null || max <= 0 || max > 12 || blue.Length > max || red.Length > max) return;
            var bots = new List<LeagueLobbyBot>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var selfEntries = 0;
            var localTeam = 0;
            foreach (var team in new[] { 100, 200 })
            {
                foreach (var entry in team == 100 ? blue : red)
                {
                    var row = entry as Dictionary<string, object>;
                    var isBot = Bool(row, "isBot");
                    if (!isBot.HasValue) return;
                    if (!isBot.Value)
                    {
                        if (Long(row, "summonerId") == result.SelfId) { selfEntries++; localTeam = team; }
                        continue;
                    }
                    var id = Value(row, "botId") as string;
                    var uuid = Value(row, "botUuid") as string;
                    var champion = Long(row, "botChampionId");
                    var difficulty = System.Array.IndexOf(BotDifficulties, Value(row, "botDifficulty") as string);
                    var position = Value(row, "position") as string;
                    if (row.TryGetValue("botPosition", out var declaredPosition))
                    {
                        var officialPosition = declaredPosition as string;
                        if (officialPosition == null || !string.IsNullOrEmpty(position) && position != officialPosition) return;
                        position = officialPosition;
                    }
                    if (!SafeSegment(id) || !SafeSegment(uuid) || !seen.Add(uuid) || champion <= 0 || champion > 9999 ||
                        difficulty <= 0 || position == null || position.Length > 32 || position.Any(char.IsControl)) return;
                    bots.Add(new LeagueLobbyBot { Id = id, Uuid = uuid, Team = team, Champion = (int)champion,
                        Difficulty = difficulty, Position = position, Name = Value(row, "summonerName") as string });
                }
            }
            result.BlueCount = blue.Length; result.RedCount = red.Length; result.MaxTeamSize = (int)max;
            var spectators = Value(game, "customSpectators") as object[];
            var spectatorEntries = spectators?.Count(x => Long(x as Dictionary<string, object>, "summonerId") == result.SelfId) ?? 0;
            result.LocalCustomSpectator = spectatorEntries == 1 && selfEntries == 0 &&
                spectators.Length <= 12 && spectators.All(x => Long(x as Dictionary<string, object>, "summonerId") > 0);
            result.LocalCustomTeam = selfEntries == 1 && spectatorEntries == 0 ? localTeam : 0;
            result.Bots = bots.OrderBy(x => x.Uuid, StringComparer.Ordinal).ToList();
        }

        internal static bool Confirms(LeagueLobbyRoomSnapshot before, LeagueLobbyRoomSnapshot after,
            LeagueLobbyRoomAction action, long value, string uuid = null, string customName = null)
        {
            if (after == null || before == null || before.SelfId != after.SelfId ||
                !LeagueEncounterReplayService.SessionMatches(before.Owner, after.Owner)) return false;
            if (action == LeagueLobbyRoomAction.CustomQueue)
            {
                LeagueLobbyCustomQueue selected;
                return before.AllowsCustomQueue(value) && before.CustomQueues.TryGetValue((int)(value / 100), out selected) &&
                    after.Phase == "Lobby" && after.IsCustom && after.IsLeader && after.QueueId == value / 100 &&
                    after.CustomMap == selected.Map && after.CustomMode == selected.Mode && after.CustomTeamSize == value % 100 / 10 &&
                    after.CustomName == (customName ?? CustomRoomName) && after.SpectatorPolicy == CustomPolicy(value % 10);
            }
            if (action == LeagueLobbyRoomAction.CustomCreate)
                return before.Phase == "None" && after.Phase == "Lobby" && after.IsCustom && after.IsLeader &&
                    after.CustomMap == 11 && after.CustomMode == "CLASSIC" && after.CustomTeamSize == value &&
                    after.CustomName == (customName ?? CustomRoomName) && after.SpectatorPolicy == "NotAllowed";
            if (action == LeagueLobbyRoomAction.CustomStart)
                return before.CanStartCustom && after.Phase == "ChampSelect";
            if (action == LeagueLobbyRoomAction.Queue) return after.Phase == "Lobby" && after.QueueId == value && !after.IsCustom;
            if (action == LeagueLobbyRoomAction.Leave) return after.Phase == "None";
            if (IsListedJoin(action))
                return before.CanJoinListedRoom(value, action == LeagueLobbyRoomAction.JoinLockedListedRoom) && after.Phase == "Lobby" && after.IsCustom &&
                    after.IsSpectator == false && before.ListedRoom(value).Party == after.PartyId;
            if (action == LeagueLobbyRoomAction.JoinFriend)
                return after.Phase == "Lobby" && before.Friends != null &&
                    before.Friends.Any(x => x.Id == value && x.CanJoin && x.Party == after.PartyId);
            if (after.Phase != "Lobby" || before.PartyId != after.PartyId) return false;
            if (action == LeagueLobbyRoomAction.InviteFriend || action == LeagueLobbyRoomAction.InviteRecent)
                return after.Members.Any(x => x.Id == value) || after.PendingInvites != null && after.PendingInvites.Contains(value);
            if (action == LeagueLobbyRoomAction.BotPosition)
            {
                var prior = before.BotForPosition(value);
                return before.IsCustom && after.IsCustom && before.QueueId == after.QueueId && prior != null &&
                    after.Bots?.Any(x => x.Id == prior.Id && x.Uuid == prior.Uuid && x.Champion == prior.Champion &&
                        x.Team == prior.Team && x.Difficulty == prior.Difficulty && x.Position == RoleName(value % 10)) == true;
            }
            if (action == LeagueLobbyRoomAction.BotRemove)
                return before.Bots != null && after.Bots != null && value > 0 && value <= before.Bots.Count &&
                    !after.Bots.Any(x => x.Uuid == before.Bots[(int)value - 1].Uuid);
            if (action == LeagueLobbyRoomAction.BotAdd || action == LeagueLobbyRoomAction.BotEdit)
            {
                var index = value / 1000000;
                var requestedPosition = action == LeagueLobbyRoomAction.BotAdd ? before.BotAddPosition(value) : string.Empty;
                return after.Bots != null && SafeSegment(uuid) &&
                    after.Bots.Any(x => x.Uuid == uuid && x.Champion == value % 1000000 / 100 &&
                        x.Team == value % 100 / 10 * 100 && x.Difficulty == value % 10 &&
                        (requestedPosition.Length == 0 || x.Position == requestedPosition)) &&
                    (action != LeagueLobbyRoomAction.BotEdit || before.Bots != null && index > 0 &&
                        index <= before.Bots.Count && !after.Bots.Any(x => x.Uuid == before.Bots[(int)index - 1].Uuid));
            }
            if (action == LeagueLobbyRoomAction.Kick) return !after.Members.Any(x => x.Id == value);
            if (before.QueueId != after.QueueId) return false;
            if (action == LeagueLobbyRoomAction.Positions)
                return after.FirstRole == value / 10 && after.SecondRole == value % 10;
            if (action == LeagueLobbyRoomAction.Spectator) return after.IsSpectator == true;
            if (action == LeagueLobbyRoomAction.SwitchCustomTeam)
                return before.CanSwitchCustomTeam(value) && after.IsCustom && after.IsSpectator == false &&
                    before.QueueId == after.QueueId && before.CustomMap == after.CustomMap && before.CustomMode == after.CustomMode &&
                    after.LocalCustomTeam == value;
            if (action == LeagueLobbyRoomAction.GrantInvite || action == LeagueLobbyRoomAction.RevokeInvite)
                return after.Members.Any(x => x.Id == value && x.CanInvite == (action == LeagueLobbyRoomAction.GrantInvite));
            return action == LeagueLobbyRoomAction.Promote && !after.IsLeader &&
                after.Members.Any(x => x.Id == value && x.IsLeader);
        }

        private static LeagueLobbyRoomResult Result(string state, LeagueLobbyRoomSnapshot snapshot)
        {
            return new LeagueLobbyRoomResult { State = state, Snapshot = snapshot };
        }

        private static object[] Array(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 2 * 1024 * 1024) return null;
            try { return new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }
                .DeserializeObject(Encoding.UTF8.GetString(bytes)) as object[]; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private static Dictionary<string, object> Object(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 2 * 1024 * 1024) return null;
            try { return new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }
                .DeserializeObject(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private static object Value(Dictionary<string, object> root, string name)
        {
            object value;
            return root != null && root.TryGetValue(name, out value) ? value : null;
        }

        private static bool? Bool(Dictionary<string, object> root, string name)
        {
            var value = Value(root, name);
            return value is bool ? (bool?)value : null;
        }

        private static long Long(Dictionary<string, object> root, string name)
        {
            var value = Value(root, name);
            return value is int ? (int)value : value is long ? (long)value : 0;
        }
    }

    internal static class LeagueLobbyRoomText
    {
        internal static string ListedRoomsStatus(LeagueLobbyRoomSnapshot snapshot)
        {
            if (snapshot?.Phase != "None") return string.Empty;
            if (snapshot.ListedRooms == null)
                return FACM.Services.UiTextRuntime.Text(FACM.Services.UiTextKeys.LeagueRoomListedUnavailable);
            if (snapshot.ListedRooms.Count == 0)
                return FACM.Services.UiTextRuntime.Text(FACM.Services.UiTextKeys.LeagueRoomListedEmpty);
            return FACM.Services.UiTextRuntime.Text(FACM.Services.UiTextKeys.LeagueRoomListedCount)
                .Replace("{count}", snapshot.ListedRooms.Count.ToString(CultureInfo.InvariantCulture));
        }

        internal static string RoleLabel(int role)
        {
            switch (role)
            {
                case 1: return "上路";
                case 2: return "打野";
                case 3: return "中路";
                case 4: return "下路";
                case 5: return "辅助";
                case 6: return "补位";
                default: return "未选择";
            }
        }

        internal static string QueueLabel(int queue)
        {
            switch (queue)
            {
                case 420: return "单双排";
                case 440: return "灵活组排";
                case 430: return "匹配盲选";
                case 400: return "匹配征召";
                case 450: return "极地大乱斗";
                case 3270: return "海克斯大乱斗";
                default: return "#" + queue.ToString(CultureInfo.InvariantCulture);
            }
        }

        internal static string CatalogStatus(LeagueLobbyRoomSnapshot snapshot)
        {
            if (snapshot == null || snapshot.Phase == "Lobby" && !snapshot.IsLeader) return string.Empty;
            return snapshot.QueueChoices == null ? "队列目录暂不可用，请刷新" :
                snapshot.QueueChoices.Count == 0 ? "暂无可选队列" : string.Empty;
        }

        internal static string Status(string state)
        {
            switch (state)
            {
                case "confirmed": return "房间操作已确认";
                case "password-unverified": return "房间已创建，密码设置未核实";
                case "already": return "已是所选设置";
                case "rejected": return "客户端拒绝操作";
                case "stale": return "房间状态已变化，请刷新";
                default: return "房间操作未确认，请查看客户端";
            }
        }
    }
}
