using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal enum LeagueSocialAction
    {
        Request, Accept, Reject, Cancel, CreateGroup, RenameGroup, RemoveGroup,
        MoveFriend, SetNote, RemoveFriend, Block, Unblock, ToggleGroup, FriendPresenceOn, FriendPresenceOff, OpenFriendChat, PrioritizeGroup
    }

    internal sealed class LeagueSocialRow
    {
        internal string Kind, Id, Puuid, Name, Tag, Note, Direction, Availability;
        internal int? Group;
        internal long SummonerId;
        internal bool? Meta, Localized, Collapsed;
        internal bool? PresenceReminder;
        internal LeagueFriendRosterActivity Activity;
        internal int? Priority;
        internal string Label => FormatLabel(null);
        internal int? ObservedOnlineSpanSeconds;
        internal string RosterLabel => FormatLabel(Kind == "friend" ? Activity?.RosterCaption(Availability) : null) +
            (Kind == "friend" && ObservedOnlineSpanSeconds.HasValue ? " · " +
                LeagueQueueText.Format(UiTextKeys.LeagueSocialObservedOnline, ObservedOnlineSpanSeconds.Value) : "");

        internal string DisplayIdentity => (string.IsNullOrWhiteSpace(Name) ? Id : Name) +
            (string.IsNullOrEmpty(Tag) ? "" : "#" + Tag);

        private string FormatLabel(string caption)
        {
            return (Kind == "request" ? (Direction == "in" ? "收到 · " : "发出 · ") :
                Kind == "blocked" ? "屏蔽 · " : Kind == "group" ? "分组 · " : "好友 · ") + DisplayIdentity +
                (caption == null ? "" : " · " + caption) +
                (Kind == "friend" && !string.IsNullOrEmpty(Note) ? " · " + Note : "");
        }
    }

    internal sealed class LeagueSocialSnapshot
    {
        internal LeagueClientSession Owner;
        internal string Self, Phase;
        internal List<LeagueSocialRow> Friends, Requests, Groups, Blocked;
        internal IEnumerable<LeagueSocialRow> Rows
        {
            get
            {
                return (Friends ?? new List<LeagueSocialRow>()).Concat(Requests ?? new List<LeagueSocialRow>())
                    .Concat(Groups ?? new List<LeagueSocialRow>()).Concat(Blocked ?? new List<LeagueSocialRow>());
            }
        }
        internal LeagueSocialRow At(int index) { return index <= 0 ? null : Rows.Skip(index - 1).FirstOrDefault(); }
        internal IEnumerable<LeagueSocialRow> SelectableGroups()
        {
            return (Groups ?? new List<LeagueSocialRow>()).Where(x => x.Meta == false && x.Group.HasValue)
                .OrderBy(x => !x.Priority.HasValue).ThenByDescending(x => x.Priority).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Group);
        }
        internal bool CanEditNote(LeagueSocialRow row)
        {
            return row != null && row.Kind == "friend" && row.Group.HasValue && row.Note != null &&
                SelectableGroups().Any(x => x.Group == row.Group);
        }
        internal string Fingerprint()
        {
            return new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 }.Serialize(new
            {
                Phase, friends = Friends != null, requests = Requests != null, groups = Groups != null, blocked = Blocked != null,
                rows = Rows.Select(x => new { x.Kind, x.Id, x.Puuid, x.Name, x.Tag, x.Note, x.Direction, x.Group, x.Meta, x.Localized, x.Collapsed, x.Priority })
            });
        }
        internal bool SameOwner(LeagueSocialSnapshot next)
        {
            return next != null && Self == next.Self && Phase == next.Phase && LeagueEncounterReplayService.SessionMatches(Owner, next.Owner);
        }
    }

    internal sealed class LeagueSocialResult
    {
        internal string State;
        internal LeagueSocialSnapshot Snapshot;
        internal LeagueConversationSnapshot Conversation;
    }

    internal sealed class LeagueFriendRemovalResult
    {
        internal int Requested, Removed;
        internal string State;
        internal LeagueSocialSnapshot Snapshot;

        internal string Status()
        {
            return LeagueQueueText.Format(UiTextKeys.LeagueSocialBatchProgress, Removed, Requested) + " · " +
                LeagueSocialManagementService.Status(State);
        }
    }

    internal interface ILeagueSocialWriteApi
    {
        Task<LeagueClientWriteResponse> TryApplySocialAsync(LeagueSocialSnapshot expected,
            LeagueSocialAction action, int index, int group, string text, CancellationToken token);
    }

    internal sealed class LeagueSocialManagementService
    {
        internal const int MaximumBatchRemoval = 8;
        internal const string FriendsPath = "/lol-chat/v1/friends";
        internal const string RequestsPath = "/lol-chat/v2/friend-requests";
        internal const string GroupsPath = "/lol-chat/v1/friend-groups";
        internal const string BlockedPath = "/lol-chat/v1/blocked-players";
        private readonly ILeagueClientApi _read;
        private readonly ILeagueSocialWriteApi _write;
        private readonly Func<LeagueClientSession> _session;
        private readonly LeagueFriendPresenceReminder _presence;
        private readonly LeagueFriendObservationSpan _rosterSpan = new LeagueFriendObservationSpan();
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private LeagueSocialSnapshot _uncertain;
 
        internal LeagueSocialManagementService(ILeagueClientApi read, ILeagueSocialWriteApi write, Func<LeagueClientSession> session,
            LeagueFriendPresenceReminder presence = null)
        {
            _read = read ?? throw new ArgumentNullException(nameof(read));
            _write = write ?? throw new ArgumentNullException(nameof(write));
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _presence = presence;
        }

        internal static bool SafeId(string value)
        {
            return !string.IsNullOrWhiteSpace(value) && value.Length <= 128 && value != "." && value != ".." &&
                value.All(x => x >= '0' && x <= '9' || x >= 'a' && x <= 'z' || x >= 'A' && x <= 'Z' ||
                    x == '-' || x == '_' || x == '@' || x == '.');
        }
        private static bool Text(string value, int max, bool empty = false)
        {
            return value != null && value.Length <= max && (empty || !string.IsNullOrWhiteSpace(value)) && !value.Any(char.IsControl);
        }
        private static bool NameEquals(string x, string y) { return string.Equals(x, y, StringComparison.OrdinalIgnoreCase); }
        private static object Value(Dictionary<string, object> row, string key)
        {
            object value;
            return row != null && row.TryGetValue(key, out value) ? value : null;
        }
        private static int? Int(Dictionary<string, object> row, string key)
        {
            var value = Value(row, key);
            return value is int ? (int?)value : null;
        }
        private static bool? Bool(Dictionary<string, object> row, string key)
        {
            var value = Value(row, key);
            return value is bool ? (bool?)value : null;
        }
        private static string Str(Dictionary<string, object> row, string key) { return Value(row, key) as string; }
        private static object Parse(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 2 * 1024 * 1024) return null;
            try { return new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }.DeserializeObject(Encoding.UTF8.GetString(bytes)); }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        internal static List<LeagueSocialRow> ParseRows(byte[] bytes, string kind, bool includeActivity = false)
        {
            var entries = Parse(bytes) as object[];
            if (entries == null || entries.Length > 3000) return null;
            var result = new List<LeagueSocialRow>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            long? observedAtMs = includeActivity && kind == "friend" ? (long?)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() : null;
            foreach (var entry in entries)
            {
                var row = entry as Dictionary<string, object>;
                if (row == null) return null;
                var group = kind == "group" ? Int(row, "id") : Int(row, "groupId");
                var puuid = Str(row, "puuid");
                var id = kind == "group" ? (group.HasValue && group >= 0 ? group.Value.ToString(CultureInfo.InvariantCulture) : null) :
                    kind == "request" ? puuid : Str(row, "id");
                var name = kind == "group" ? Str(row, "name") : Str(row, "gameName") ?? Str(row, "name");
                var tag = Str(row, "tagLine") ?? Str(row, "gameTag");
                var note = Str(row, "note");
                var direction = Str(row, "direction");
                if (!SafeId(id) || !ids.Add(id) ||
                    puuid != null && puuid.Length != 0 && !SafeId(puuid) ||
                    name != null && !Text(name, 128, true) || tag != null && !Text(tag, 32, true) ||
                    note != null && !Text(note, 512, true)) return null;
                if (kind == "request" && direction != "in" && direction != "out") return null;
                if (kind == "group" && !Text(name, 128)) return null;
                var summoner = Value(row, "summonerId");
                long.TryParse(Convert.ToString(summoner, CultureInfo.InvariantCulture), NumberStyles.None, CultureInfo.InvariantCulture, out var summonerId);
                var availability = Str(row, "availability");
                result.Add(new LeagueSocialRow { Kind = kind, Id = id, Puuid = puuid, Name = name, Tag = tag, Note = note, SummonerId = summonerId,
                    Direction = direction, Group = group, Meta = Bool(row, "isMetaGroup"), Localized = Bool(row, "isLocalized"),
                    Collapsed = Bool(row, "collapsed"), Priority = Int(row, "priority"), Availability = availability,
                    Activity = includeActivity && kind == "friend" ? LeagueFriendRosterActivity.Parse(row, availability, observedAtMs) : null });
            }
            return result.OrderBy(x => x.Id, StringComparer.Ordinal).ToList();
        }

        private static bool MatchesName(LeagueSocialRow row, string name, string tag)
        {
            return NameEquals(row.Name, name) && NameEquals(row.Tag, tag);
        }

        private static bool SamePlayer(LeagueSocialRow row, string puuid)
        {
            return !string.IsNullOrEmpty(puuid) && (row.Puuid == puuid || row.Id == puuid);
        }

        internal static int? PriorityForTop(LeagueSocialSnapshot snapshot, LeagueSocialRow row)
        {
            if (row?.Kind != "group" || row.Group.GetValueOrDefault() <= 0 ||
                row.Meta != false || row.Localized != false || !row.Collapsed.HasValue ||
                !row.Priority.HasValue || !Text(row.Name, 128) || snapshot?.Groups == null)
                return null;
            // Only compare user-created groups; system groups retain their own placement.
            if (snapshot.Groups.Any(x => x.Group > 0 &&
                (x.Meta == null || x.Meta == false && x.Localized == null))) return null;
            var peers = snapshot.Groups.Where(x => x.Group > 0 && x.Meta == false && x.Localized == false && x.Id != row.Id).ToArray();
            if (peers.Length == 0 || peers.Any(x => !x.Priority.HasValue)) return null;
            var highest = peers.Max(x => x.Priority.Value);
            return highest < 0 || highest == int.MaxValue || row.Priority > highest ? (int?)null : highest + 1;
        }

        internal static bool TryBuild(LeagueSocialSnapshot snapshot, LeagueSocialAction action, int index, int group,
            string text, out string method, out string path, out string body)
        {
            method = path = body = null;
            if (snapshot == null || snapshot.Owner == null || !SafeId(snapshot.Self) ||
                snapshot.Phase != "None" && snapshot.Phase != "Lobby") return false;
            var row = snapshot.At(index);
            var json = new JavaScriptSerializer();
            if (action == LeagueSocialAction.Request)
            {
                if (snapshot.Requests == null || snapshot.Friends == null || !Text(text, 65)) return false;
                var split = text.Trim().Split('#');
                if (split.Length != 2 || !Text(split[0], 32) || !Text(split[1], 16) ||
                    split[0] != split[0].Trim() || split[1] != split[1].Trim() ||
                    snapshot.Friends.Any(x => MatchesName(x, split[0], split[1])) ||
                    snapshot.Requests.Any(x => MatchesName(x, split[0], split[1]))) return false;
                method = "POST"; path = RequestsPath; body = json.Serialize(new { gameName = split[0], tagLine = split[1] }); return true;
            }
            if (action == LeagueSocialAction.CreateGroup)
            {
                if (snapshot.Groups == null || !Text(text, 40) || text != text.Trim() ||
                    snapshot.Groups.Any(x => NameEquals(x.Name, text))) return false;
                method = "POST"; path = GroupsPath; body = json.Serialize(new { name = text }); return true;
            }
            if (row == null || !SafeId(row.Id) || SamePlayer(row, snapshot.Self)) return false;
            var segment = Uri.EscapeDataString(row.Id);
            switch (action)
            {
                case LeagueSocialAction.Accept:
                case LeagueSocialAction.Reject:
                case LeagueSocialAction.Cancel:
                    if (row.Kind != "request" || row.Direction != (action == LeagueSocialAction.Cancel ? "out" : "in") ||
                        snapshot.Friends == null || snapshot.Friends.Any(x => SamePlayer(x, row.Puuid))) return false;
                    method = action == LeagueSocialAction.Accept ? "PUT" : "DELETE";
                    path = RequestsPath + "/" + segment; return true;
                case LeagueSocialAction.PrioritizeGroup:
                    var priority = PriorityForTop(snapshot, row);
                    if (!priority.HasValue) return false;
                    method = "PUT"; path = GroupsPath + "/" + segment;
                    body = json.Serialize(new { name = row.Name, collapsed = row.Collapsed.Value, priority = priority.Value });
                    return true;
                case LeagueSocialAction.ToggleGroup:
                    if (row.Kind != "group" || !row.Group.HasValue || row.Group < 0 || row.Meta != false ||
                        !row.Collapsed.HasValue || !row.Priority.HasValue || !Text(row.Name, 128)) return false;
                    method = "PUT"; path = GroupsPath + "/" + segment;
                    body = json.Serialize(new { name = row.Name, collapsed = !row.Collapsed.Value, priority = row.Priority.Value });
                    return true;
                case LeagueSocialAction.RenameGroup:
                case LeagueSocialAction.RemoveGroup:
                    if (row.Kind != "group" || !row.Group.HasValue || row.Group <= 0 ||
                        row.Meta != false || row.Localized != false) return false;
                    path = GroupsPath + "/" + segment;
                    if (action == LeagueSocialAction.RemoveGroup)
                    {
                        if (snapshot.Friends == null || snapshot.Friends.Any(x => !x.Group.HasValue || x.Group == row.Group)) return false;
                        method = "DELETE"; return true;
                    }
                    if (!Text(text, 40) || text != text.Trim() || !row.Collapsed.HasValue || !row.Priority.HasValue ||
                        snapshot.Groups.Any(x => NameEquals(x.Name, text))) return false;
                    method = "PUT"; body = json.Serialize(new { name = text, collapsed = row.Collapsed.Value, priority = row.Priority.Value }); return true;
                case LeagueSocialAction.MoveFriend:
                case LeagueSocialAction.SetNote:
                    if (row.Kind != "friend" || !row.Group.HasValue || row.Note == null || snapshot.Groups == null) return false;
                    var nextGroup = action == LeagueSocialAction.MoveFriend ? group : row.Group.Value;
                    var nextNote = action == LeagueSocialAction.SetNote ? text : row.Note;
                    if (!snapshot.SelectableGroups().Any(x => x.Group == nextGroup) ||
                        !Text(nextNote, action == LeagueSocialAction.SetNote ? 128 : 512, true) ||
                        nextGroup == row.Group && nextNote == row.Note) return false;
                    method = "PUT"; path = FriendsPath + "/" + segment;
                    body = json.Serialize(new { groupId = nextGroup, note = nextNote }); return true;
                case LeagueSocialAction.RemoveFriend:
                    if (row.Kind != "friend") return false;
                    method = "DELETE"; path = FriendsPath + "/" + segment; return true;
                case LeagueSocialAction.Block:
                    if (row.Kind != "friend" && row.Kind != "request" || !SafeId(row.Puuid) || snapshot.Blocked == null ||
                        snapshot.Blocked.Any(x => SamePlayer(x, row.Puuid))) return false;
                    method = "POST"; path = BlockedPath; body = json.Serialize(new { id = row.Puuid }); return true;
                case LeagueSocialAction.Unblock:
                    if (row.Kind != "blocked") return false;
                    method = "DELETE"; path = BlockedPath + "/" + segment; return true;
                default: return false;
            }
        }

        internal static bool IsPresenceAction(LeagueSocialAction action)
        { return action == LeagueSocialAction.FriendPresenceOn || action == LeagueSocialAction.FriendPresenceOff; }

        internal static bool CanSetPresence(LeagueSocialRow row, LeagueSocialAction action)
        {
            return IsPresenceAction(action) && row?.Kind == "friend" && row.PresenceReminder.HasValue &&
                row.PresenceReminder.Value != (action == LeagueSocialAction.FriendPresenceOn);
        }

        internal static bool Confirms(LeagueSocialSnapshot before, LeagueSocialSnapshot after,
            LeagueSocialAction action, int index, int group, string text)
        {
            if (!before.SameOwner(after)) return false;
            var row = before.At(index);
            if (action == LeagueSocialAction.Request)
            {
                var split = text.Split('#');
                return split.Length == 2 && (after.Requests != null && after.Requests.Any(x => x.Direction == "out" && MatchesName(x, split[0], split[1])) ||
                    after.Friends != null && after.Friends.Any(x => MatchesName(x, split[0], split[1])));
            }
            if (action == LeagueSocialAction.CreateGroup)
                return after.Groups != null && after.Groups.Any(x => x.Name == text && !before.Groups.Any(y => y.Id == x.Id));
            if (row == null) return false;
            switch (action)
            {
                case LeagueSocialAction.Accept:
                    return after.Requests != null && after.Requests.All(x => x.Id != row.Id) &&
                        after.Friends != null && after.Friends.Any(x => SamePlayer(x, row.Puuid));
                case LeagueSocialAction.Reject:
                case LeagueSocialAction.Cancel:
                    return after.Requests != null && after.Requests.All(x => x.Id != row.Id) &&
                        after.Friends != null && after.Friends.All(x => !SamePlayer(x, row.Puuid));
                case LeagueSocialAction.PrioritizeGroup:
                    var priority = PriorityForTop(before, row);
                    return priority.HasValue && after.Groups != null && after.Groups.Any(x => x.Id == row.Id &&
                        x.Group == row.Group && x.Name == row.Name && x.Priority == priority && x.Collapsed == row.Collapsed &&
                        x.Meta == row.Meta && x.Localized == row.Localized) &&
                        after.Groups.All(x => x.Id == row.Id || x.Group <= 0 || x.Meta == true ||
                            x.Meta == false && (x.Localized == true || x.Localized == false && x.Priority < priority));
                case LeagueSocialAction.ToggleGroup:
                    return row.Collapsed.HasValue && after.Groups != null && after.Groups.Any(x => x.Id == row.Id &&
                        x.Name == row.Name && x.Priority == row.Priority && x.Collapsed == !row.Collapsed.Value);
                case LeagueSocialAction.RenameGroup:
                    return row.Priority.HasValue && row.Collapsed.HasValue && after.Groups != null && after.Groups.Any(x => x.Id == row.Id &&
                        x.Name == text && x.Priority == row.Priority && x.Collapsed == row.Collapsed && x.Meta == row.Meta && x.Localized == row.Localized);
                case LeagueSocialAction.RemoveGroup:
                    return after.Groups != null && after.Groups.All(x => x.Id != row.Id);
                case LeagueSocialAction.MoveFriend:
                case LeagueSocialAction.SetNote:
                    return after.Friends != null && after.Friends.Any(x => x.Id == row.Id && x.Puuid == row.Puuid &&
                        x.Group == (action == LeagueSocialAction.MoveFriend ? group : row.Group) &&
                        x.Note == (action == LeagueSocialAction.SetNote ? text : row.Note));
                case LeagueSocialAction.RemoveFriend:
                    return after.Friends != null && after.Friends.All(x => x.Id != row.Id && !SamePlayer(x, row.Puuid));
                case LeagueSocialAction.Block:
                    return after.Blocked != null && after.Blocked.Any(x => SamePlayer(x, row.Puuid));
                case LeagueSocialAction.Unblock:
                    return after.Blocked != null && after.Blocked.All(x => x.Id != row.Id && !SamePlayer(x, row.Puuid));
                default: return false;
            }
        }

        private bool Current(LeagueClientSession owner) { return owner != null && LeagueEncounterReplayService.SessionMatches(owner, _session()); }
        private async Task<string> AccountAsync(CancellationToken token)
        {
            return Str(Parse(await _read.TryGetBytesAsync(LeaguePostGameAutomationController.CurrentSummonerPath, token).ConfigureAwait(false))
                as Dictionary<string, object>, "puuid");
        }
        private async Task<string> PhaseAsync(CancellationToken token)
        {
            return Parse(await _read.TryGetBytesAsync(LeaguePostGameAutomationController.GameflowPhasePath, token).ConfigureAwait(false)) as string;
        }
        private async Task<List<LeagueSocialRow>> RowsAsync(string path, string kind, CancellationToken token,
            bool includeActivity = false)
        {
            using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                budget.CancelAfter(TimeSpan.FromSeconds(2));
                try { return ParseRows(await _read.TryGetBytesAsync(path, budget.Token).ConfigureAwait(false), kind, includeActivity); }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
                catch (Exception) when (!token.IsCancellationRequested) { return null; }
            }
        }
        private async Task<LeagueSocialSnapshot> ReadCoreAsync(LeagueClientSession owner, CancellationToken token,
            LeagueSocialSnapshot expected = null, bool friendDirectory = false)
        {
            if (!Current(owner)) return null;
            var phase = await PhaseAsync(token).ConfigureAwait(false);
            if (phase != "None" && phase != "Lobby") return null;
            var self = await AccountAsync(token).ConfigureAwait(false);
            if (!SafeId(self) || !Current(owner) ||
                expected != null && (expected.Self != self || expected.Phase != phase)) return null;
            var friends = RowsAsync(FriendsPath, "friend", token, includeActivity: !friendDirectory);
            var requests = friendDirectory ? Task.FromResult<List<LeagueSocialRow>>(null) : RowsAsync(RequestsPath, "request", token);
            var groups = RowsAsync(GroupsPath, "group", token);
            var blocked = RowsAsync(BlockedPath, "blocked", token);
            await Task.WhenAll(friends, requests, groups, blocked).ConfigureAwait(false);
            var after = await AccountAsync(token).ConfigureAwait(false);
            var finalPhase = await PhaseAsync(token).ConfigureAwait(false);
            if (after != self || phase != finalPhase || !Current(owner)) return null;
            var snapshot = new LeagueSocialSnapshot { Owner = owner, Self = self, Phase = phase, Friends = friends.Result,
                Requests = requests.Result, Groups = groups.Result, Blocked = blocked.Result };
            if (!friendDirectory) _presence?.Populate(snapshot);
            return snapshot;
        }
        internal Task<LeagueSocialSnapshot> ReadAsync(CancellationToken token) => ReadSnapshotAsync(token, false);
        internal Task<LeagueSocialSnapshot> ReadFriendDirectoryAsync(CancellationToken token) => ReadSnapshotAsync(token, true);

        private async Task<LeagueSocialSnapshot> ReadSnapshotAsync(CancellationToken token, bool friendDirectory)
        {
            await _gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    budget.CancelAfter(TimeSpan.FromSeconds(6));
                    try
                    {
                        var snapshot = await ReadCoreAsync(_session(), budget.Token, friendDirectory: friendDirectory).ConfigureAwait(false);
                        if (!friendDirectory) _rosterSpan.Observe(snapshot, System.Diagnostics.Stopwatch.GetTimestamp());
                        return snapshot;
                    }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested)
                    {
                        if (!friendDirectory) _rosterSpan.Observe(null, System.Diagnostics.Stopwatch.GetTimestamp());
                        return null;
                    }
                }
            }
            finally { _gate.Release(); }
        }

        internal async Task<LeagueSocialResult> ApplyAsync(LeagueSocialSnapshot expected, LeagueSocialAction action,
            int index, int group, string text, CancellationToken token)
        {
            await _gate.WaitAsync(token).ConfigureAwait(false);
            try { return await ApplyUnderGateAsync(expected, action, index, group, text, token).ConfigureAwait(false); }
            finally { _gate.Release(); }
        }

        internal static bool HasRemovalIdentity(LeagueSocialSnapshot snapshot, LeagueSocialRow row)
        {
            return snapshot != null && row?.Kind == "friend" && SafeId(row.Id) && SafeId(row.Puuid) &&
                row.Puuid != snapshot.Self && row.Id != snapshot.Self && !string.IsNullOrWhiteSpace(row.Name);
        }

        internal static bool CanQueueRemoval(LeagueSocialSnapshot snapshot, LeagueSocialRow row)
        {
            return HasRemovalIdentity(snapshot, row) && snapshot.Friends?.Count(friend => friend.Puuid == row.Puuid) == 1;
        }

        internal async Task<LeagueFriendRemovalResult> RemoveFriendsAsync(LeagueSocialSnapshot expected,
            int[] indices, CancellationToken token)
        {
            var result = new LeagueFriendRemovalResult { Requested = indices?.Length ?? 0, State = "stale" };
            if (expected?.Friends == null || indices == null || indices.Length == 0 ||
                indices.Length > MaximumBatchRemoval || indices.Distinct().Count() != indices.Length)
                return result;
            var targets = indices.Select(expected.At).ToArray();
            if (targets.Any(row => !CanQueueRemoval(expected, row))) return result;

            await _gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    budget.CancelAfter(TimeSpan.FromSeconds(25));
                    var current = expected;
                    foreach (var target in targets)
                    {
                        budget.Token.ThrowIfCancellationRequested();
                        var index = current.Friends?.FindIndex(row => row.Id == target.Id && row.Puuid == target.Puuid) ?? -1;
                        if (index < 0 || !CanQueueRemoval(current, current.Friends[index]))
                        {
                            result.State = "stale";
                            break;
                        }
                        // Each step uses the ordinary fresh-state and readback checks.
                        var removed = await ApplyUnderGateAsync(current, LeagueSocialAction.RemoveFriend,
                            index + 1, -1, string.Empty, budget.Token).ConfigureAwait(false);
                        result.State = removed.State;
                        result.Snapshot = removed.Snapshot;
                        if (removed.State != "confirmed") break;
                        result.Removed++;
                        current = removed.Snapshot;
                    }
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                result.State = "unverified";
                result.Snapshot = null;
            }
            catch (Exception exception) when (!token.IsCancellationRequested)
            {
                AppLog.Info("Friend batch removal stopped: " + exception.GetType().Name);
                result.State = "unverified";
                result.Snapshot = null;
            }
            finally { _gate.Release(); }
            return result;
        }

        private async Task<LeagueSocialResult> ApplyUnderGateAsync(LeagueSocialSnapshot expected, LeagueSocialAction action,
            int index, int group, string text, CancellationToken token)
        {
            if (IsPresenceAction(action))
                return group == -1 && text == string.Empty
                    ? await SetPresenceAsync(expected, action, index, token).ConfigureAwait(false) : Result("stale", null);
            string method, path, body;
            if (!TryBuild(expected, action, index, group, text, out method, out path, out body) || !Current(expected.Owner))
                return Result("stale", null);
            using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                budget.CancelAfter(TimeSpan.FromSeconds(12));
                var ct = budget.Token;
                try
                {
                    var fresh = await ReadCoreAsync(expected.Owner, ct, expected).ConfigureAwait(false);
                    if (!expected.SameOwner(fresh)) return Result("stale", null);
                    if (expected.Fingerprint() != fresh.Fingerprint() ||
                        !TryBuild(fresh, action, index, group, text, out method, out path, out body))
                        return Result("stale", fresh);
                    if (_uncertain != null && _uncertain.SameOwner(fresh) && _uncertain.Fingerprint() == fresh.Fingerprint())
                        return Result("unverified", fresh);
                    ct.ThrowIfCancellationRequested();
                    _uncertain = fresh;
                    var response = await _write.TryApplySocialAsync(fresh, action, index, group, text, ct).ConfigureAwait(false);
                    if (response != null && response.StatusCode >= 400 && response.StatusCode < 500 && response.StatusCode != 408)
                    { _uncertain = null; return Result("rejected", fresh); }
                    LeagueSocialSnapshot observed = null;
                    for (var i = 0; i < 3; i++)
                    {
                        if (i > 0) await Task.Delay(350, ct).ConfigureAwait(false);
                        observed = await ReadCoreAsync(fresh.Owner, ct, fresh).ConfigureAwait(false);
                        if (!fresh.SameOwner(observed)) { observed = null; break; }
                        if (Confirms(fresh, observed, action, index, group, text))
                        { _uncertain = null; return Result("confirmed", observed); }
                    }
                    return Result("unverified", observed);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("unverified", null); }
            }
        }

        private async Task<LeagueSocialResult> SetPresenceAsync(LeagueSocialSnapshot expected, LeagueSocialAction action,
            int index, CancellationToken token)
        {
            var selected = expected?.At(index);
            if (_presence == null || !CanSetPresence(selected, action)) return Result("stale", null);
            using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                budget.CancelAfter(TimeSpan.FromSeconds(6));
                try
                {
                    var fresh = await ReadCoreAsync(expected.Owner, budget.Token, expected).ConfigureAwait(false);
                    if (!expected.SameOwner(fresh)) return Result("stale", null);
                    var row = fresh.Friends?.Find(x => x.Id == selected.Id && x.Puuid == selected.Puuid);
                    if (!CanSetPresence(row, action)) return Result("stale", fresh);
                    var enabled = action == LeagueSocialAction.FriendPresenceOn;
                    if (!_presence.Save(fresh, row, enabled, budget.Token)) return Result("presence-failed", fresh);
                    row.PresenceReminder = enabled;
                    return Current(fresh.Owner) ? Result("confirmed", fresh) : Result("stale", null);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("presence-failed", null); }
            }
        }
        private static LeagueSocialResult Result(string state, LeagueSocialSnapshot snapshot)
        {
            return new LeagueSocialResult { State = state, Snapshot = snapshot };
        }
        internal static string Status(string state)
        {
            switch (state)
            {
                case "confirmed": return "操作已确认";
                case "rejected": return "客户端拒绝操作";
                case "stale": return "社交状态已变化，请刷新";
                case "presence-failed": return FACM.Services.UiTextRuntime.Text(FACM.Services.UiTextKeys.LeagueFriendPresenceSaveFailed);
                case "friend-chat-open": case "friend-chat-unverified": case "friend-chat-pending":
                    return LeagueConversationService.Status(state);
                default: return "操作未确认，请查看客户端";
            }
        }
    }
}
