using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal enum LeagueConversationAction { View, Activate, Deactivate, Send }
    internal enum LeagueConversationArchiveAction { Save, Search, Export, Clear, ClearMatches }

    internal sealed class LeagueConversationEntry
    {
        internal string Id, Type, Name;
        internal long Unread;
        internal string Label
        {
            get
            {
                var key = Type == "chat" ? UiTextKeys.LeagueConversationPrivate :
                    Type == "customGame" ? UiTextKeys.LeagueConversationCustom :
                    Type == "championSelect" ? UiTextKeys.LeagueConversationDraft :
                    Type == "postGame" ? UiTextKeys.LeagueConversationPostgame : UiTextKeys.LeagueConversationOther;
                var label = UiTextRuntime.Text(key);
                return label + " · " + (string.IsNullOrWhiteSpace(Name) ? UiTextRuntime.Text(UiTextKeys.LeagueConversationUnnamed) : Name) +
                    (Unread > 0 ? " (" + Unread.ToString(CultureInfo.InvariantCulture) + ")" : "");
            }
        }
    }

    internal sealed class LeagueConversationMessage
    {
        internal string Id, Body, SenderPuuid;
        internal long Sender;
        internal DateTimeOffset? Time;
        internal bool? Historical;
        internal bool IsSelf(LeagueConversationSnapshot state)
        {
            return state != null && (Sender > 0 || !string.IsNullOrEmpty(SenderPuuid)) &&
                (Sender <= 0 || Sender == state.SelfId) &&
                (string.IsNullOrEmpty(SenderPuuid) || SenderPuuid == state.Self);
        }
    }

    internal sealed class LeagueConversationMember
    {
        internal long Id;
        internal string Puuid, Name, ChatId;
    }

    internal sealed class LeagueConversationSnapshot
    {
        internal const int DisplayKeywordLimit = 120;

        internal static string[] DisplayKeywords(string text)
        {
            return (text ?? string.Empty).Split(',', '，').Select(term => term.Trim(' ', '\t', '\u3000'))
                .Where(term => term.Length > 0).ToArray();
        }

        internal static bool HidesDisplayBody(string body, string[] keywords)
        {
            return keywords.Any(term => body.IndexOf(term, StringComparison.Ordinal) >= 0);
        }

        internal LeagueClientSession Owner;
        internal string Self, Phase, ActiveId, SelectedId;
        internal long SelfId;
        internal bool ActiveKnown;
        internal LeagueFriendConversation Friend;
        internal List<LeagueConversationEntry> Entries;
        internal List<LeagueConversationMessage> Messages;
        internal List<LeagueConversationMember> Members;
        internal LeagueConversationEntry At(int index) { return Entries != null && index > 0 && index <= Entries.Count ? Entries[index - 1] : null; }
        internal int IndexOf(string id) { return Entries == null || id == null ? 0 : Entries.FindIndex(x => x.Id == id) + 1; }
        internal bool SameOwner(LeagueConversationSnapshot next)
        {
            return next != null && Self == next.Self && SelfId == next.SelfId && Phase == next.Phase &&
                LeagueEncounterReplayService.SessionMatches(Owner, next.Owner);
        }
        internal bool Allows(LeagueConversationAction action, string id)
        {
            var entry = Entries?.FirstOrDefault(x => x.Id == id);
            if (entry == null || !LeagueChatEventStream.SafeId(id)) return false;
            if (Friend != null) return Friend.Id == id && (action == LeagueConversationAction.View || action == LeagueConversationAction.Send);
            if (action == LeagueConversationAction.View) return true;
            if (action == LeagueConversationAction.Deactivate) return ActiveKnown && ActiveId == id;
            if (entry.Type != "chat" && !(entry.Type == "customGame" && Phase == "Lobby") &&
                !(entry.Type == "championSelect" && Phase == "ChampSelect") &&
                !(entry.Type == "postGame" && LeagueConversationService.IsPostgame(Phase))) return false;
            return action == LeagueConversationAction.Activate || action == LeagueConversationAction.Send;
        }
        internal IEnumerable<LeagueConversationMessage> VisibleMessages()
        {
            return Messages == null ? Enumerable.Empty<LeagueConversationMessage>() : Messages.Skip(Math.Max(0, Messages.Count - 80));
        }
        internal string SenderLabel(LeagueConversationMessage message)
        {
            if (message.IsSelf(this)) return UiTextRuntime.Text(UiTextKeys.LeagueConversationSelf);
            var member = Members?.FirstOrDefault(x =>
                (message.Sender > 0 && x.Id == message.Sender ||
                    !string.IsNullOrEmpty(message.SenderPuuid) && x.Puuid == message.SenderPuuid) &&
                (message.Sender <= 0 || x.Id <= 0 || x.Id == message.Sender) &&
                (string.IsNullOrEmpty(message.SenderPuuid) || string.IsNullOrEmpty(x.Puuid) || x.Puuid == message.SenderPuuid));
            return member == null || string.IsNullOrWhiteSpace(member.Name)
                ? UiTextRuntime.Text(UiTextKeys.LeagueConversationUnknownMember) : member.Name;
        }
        internal string ActiveLabel
        {
            get
            {
                if (Friend != null) return At(IndexOf(Friend.Id))?.Label ?? string.Empty;
                if (!ActiveKnown) return UiTextRuntime.Text(UiTextKeys.LeagueConversationActiveUnknown);
                if (ActiveId == "") return UiTextRuntime.Text(UiTextKeys.LeagueConversationInactive);
                var entry = At(IndexOf(ActiveId));
                return entry == null ? UiTextRuntime.Text(UiTextKeys.LeagueConversationActiveUnknown) :
                    UiTextRuntime.Text(UiTextKeys.LeagueConversationActive) + " · " + entry.Label;
            }
        }
    }

    internal sealed class LeagueConversationResult
    {
        internal string State;
        internal LeagueConversationSnapshot Snapshot;
        internal LeagueConversationArchive.View Archive;
    }

    internal interface ILeagueConversationWriteApi
    {
        Task<LeagueClientWriteResponse> TryApplyConversationAsync(LeagueConversationSnapshot expected,
            LeagueConversationAction action, string id, string message, CancellationToken token);
    }

    internal sealed class LeagueConversationService
    {
        internal const string Path = "/lol-chat/v1/conversations";
        internal const string ActivePath = Path + "/active";
        private readonly ILeagueClientApi _read;
        private readonly ILeagueConversationWriteApi _write;
        private readonly Func<LeagueClientSession> _session;
        private readonly LeagueConversationArchive _archive;
        private readonly ILeagueFriendConversationWriteApi _friendWriter;
        private readonly Func<CancellationToken, Task<LeagueSocialSnapshot>> _readSocial;
        private readonly Func<TimeSpan> _clock;
        private readonly HashSet<string> _pendingCreations = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<FriendSend> _friendSends = new List<FriendSend>();
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private LeagueClientSession _pendingOwner;
        private string _pendingSelf;
        private readonly Dictionary<string, PendingSend> _pending = new Dictionary<string, PendingSend>(StringComparer.Ordinal);
        private sealed class PendingSend
        {
            internal string Fingerprint;
            internal HashSet<string> PriorIds;
        }
        private sealed class FriendSend
        {
            internal string Account, Peer;
            internal TimeSpan At;
        }
        internal LeagueConversationService(ILeagueClientApi read, ILeagueConversationWriteApi write, Func<LeagueClientSession> session,
            LeagueConversationArchive archive = null, ILeagueFriendConversationWriteApi friendWriter = null,
            Func<CancellationToken, Task<LeagueSocialSnapshot>> readSocial = null, Func<TimeSpan> clock = null)
        {
            _read = read ?? throw new ArgumentNullException(nameof(read));
            _write = write ?? throw new ArgumentNullException(nameof(write));
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _archive = archive ?? new LeagueConversationArchive();
            _friendWriter = friendWriter;
            _readSocial = readSocial;
            var watch = Stopwatch.StartNew();
            _clock = clock ?? (() => watch.Elapsed);
        }
        internal static bool IsPostgame(string phase)
        {
            return phase == "WaitingForStats" || phase == "PreEndOfGame" || phase == "EndOfGame";
        }
        internal static bool IsAvailablePhase(string phase)
        {
            return phase == "None" || phase == "Lobby" || phase == "Matchmaking" || phase == "ReadyCheck" ||
                phase == "ChampSelect" || IsPostgame(phase);
        }
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        private static object Parse(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 2 * 1024 * 1024) return null;
            try { return new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024, RecursionLimit = 30 }
                .DeserializeObject(StrictUtf8.GetString(bytes)); }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }
        private static object Value(Dictionary<string, object> row, string key)
        {
            object value;
            return row != null && row.TryGetValue(key, out value) ? value : null;
        }
        private static string Str(Dictionary<string, object> row, string key) { return Value(row, key) as string; }
        private static long Long(Dictionary<string, object> row, string key)
        {
            var value = Value(row, key);
            return value is int ? (int)value : value is long ? (long)value : 0;
        }
        private static string Clean(string value, int max)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return new string(value.Where(x => !char.IsControl(x)).Take(max).ToArray());
        }
        private static string Name(Dictionary<string, object> row)
        {
            var name = Clean(Str(row, "gameName"), 100);
            if (name.Length == 0) name = Clean(Str(row, "name"), 100);
            var tag = Clean(Str(row, "gameTag"), 24);
            return name.Length == 0 || tag.Length == 0 ? name : name + "#" + tag;
        }
        internal static List<LeagueConversationEntry> ParseEntries(byte[] bytes)
        {
            var rows = Parse(bytes) as object[];
            if (rows == null || rows.Length > 1000) return null;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var result = new List<LeagueConversationEntry>();
            foreach (var item in rows)
            {
                var row = item as Dictionary<string, object>;
                var id = Str(row, "id"); var type = Str(row, "type");
                if (!LeagueChatEventStream.SafeId(id) || !seen.Add(id) || string.IsNullOrEmpty(type) ||
                    type.Length > 64 || type.Any(char.IsControl)) return null;
                result.Add(new LeagueConversationEntry { Id = id, Type = type, Name = Name(row),
                    Unread = Math.Max(0, Long(row, "unreadMessageCount")) });
            }
            return result;
        }
        internal static bool TryParseActive(byte[] bytes, out string id)
        {
            id = Str(Parse(bytes) as Dictionary<string, object>, "id");
            return id != null && (id.Length == 0 || LeagueChatEventStream.SafeId(id));
        }
        internal static List<LeagueConversationMessage> ParseMessages(byte[] bytes)
        {
            var rows = Parse(bytes) as object[];
            if (rows == null || rows.Length > 3000) return null;
            var result = new List<LeagueConversationMessage>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in rows)
            {
                var row = item as Dictionary<string, object>;
                if (row == null) return null;
                var type = Str(row, "type");
                if (string.IsNullOrEmpty(type) || type.Length > 64 || type.Any(char.IsControl)) return null;
                if (type != "chat" && type != "groupchat") continue;
                var id = Str(row, "id"); var body = Str(row, "body"); var puuid = Str(row, "fromPuuid");
                if (!LeagueChatEventStream.SafeId(id) || !ids.Add(id) || body == null || body.Length > 4096 ||
                    !string.IsNullOrEmpty(puuid) && !LeagueSocialManagementService.SafeId(puuid)) return null;
                DateTimeOffset time;
                var timestamp = Str(row, "timestamp");
                var historical = Value(row, "isHistorical");
                result.Add(new LeagueConversationMessage { Id = id, Body = body, Sender = Long(row, "fromSummonerId"),
                    SenderPuuid = puuid, Historical = historical is bool ? (bool?)historical : null,
                    Time = DateTimeOffset.TryParse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out time)
                        ? (DateTimeOffset?)time : null });
            }
            return result.OrderBy(x => x.Time ?? DateTimeOffset.MinValue).ToList();
        }
        internal static List<LeagueConversationMember> ParseMembers(byte[] bytes)
        {
            var rows = Parse(bytes) as object[];
            if (rows == null || rows.Length > 100) return null;
            var result = new List<LeagueConversationMember>();
            foreach (var item in rows)
            {
                var row = item as Dictionary<string, object>;
                if (row == null) return null;
                var puuid = Str(row, "puuid");
                if (!string.IsNullOrEmpty(puuid) && !LeagueSocialManagementService.SafeId(puuid)) return null;
                var chatId = Str(row, "id");
                result.Add(new LeagueConversationMember { Id = Long(row, "summonerId"), Puuid = puuid, Name = Name(row),
                    ChatId = LeagueChatEventStream.SafeId(chatId) ? chatId : null });
            }
            return result;
        }
        internal static string DisplayBody(string body)
        {
            if (body == null) return string.Empty;
            var cleaned = new string(body.Where(x => !char.IsControl(x) || x == '\n' || x == '\t').ToArray());
            return cleaned.Length <= 1000 ? cleaned : cleaned.Substring(0, 1000) + "…";
        }
        internal static bool TryBuild(LeagueConversationSnapshot snapshot, LeagueConversationAction action,
            string id, string message, out string method, out string path, out string body)
        {
            method = path = body = null;
            if (snapshot == null || snapshot.Owner == null || !IsAvailablePhase(snapshot.Phase) ||
                !LeagueSocialManagementService.SafeId(snapshot.Self) || snapshot.SelfId <= 0 ||
                !snapshot.Allows(action, id)) return false;
            if (action == LeagueConversationAction.Activate)
            {
                method = "PUT"; path = ActivePath; body = new JavaScriptSerializer().Serialize(new { id }); return true;
            }
            if (action == LeagueConversationAction.Deactivate)
            {
                method = "DELETE"; path = ActivePath; return true;
            }
            if (action != LeagueConversationAction.Send || snapshot.SelectedId != id || snapshot.Messages == null ||
                string.IsNullOrEmpty(message) || LeagueQuickMessagePresets.NormalizeMessage(message) != message) return false;
            method = "POST"; path = Path + "/" + Uri.EscapeDataString(id) + "/messages";
            body = new JavaScriptSerializer().Serialize(new { body = message, fromPid = "", fromSummonerId = 0,
                id, isHistorical = false, timestamp = "", type = "chat" });
            return true;
        }
        private bool Current(LeagueClientSession owner)
        {
            return owner != null && LeagueEncounterReplayService.SessionMatches(owner, _session());
        }
        private async Task<byte[]> OptionalAsync(string path, CancellationToken token)
        {
            using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                budget.CancelAfter(TimeSpan.FromSeconds(2));
                try { return await _read.TryGetBytesAsync(path, budget.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
                catch (Exception) when (!token.IsCancellationRequested) { return null; }
            }
        }
        private async Task<LeagueConversationSnapshot> ReadCoreAsync(LeagueClientSession owner, string selected, CancellationToken token,
            LeagueConversationSnapshot expected = null)
        {
            if (!Current(owner)) return null;
            var phase = Parse(await _read.TryGetBytesAsync(LeaguePostGameAutomationController.GameflowPhasePath, token).ConfigureAwait(false)) as string;
            token.ThrowIfCancellationRequested();
            if (!IsAvailablePhase(phase) || !Current(owner)) return null;
            var self = Parse(await _read.TryGetBytesAsync(LeaguePostGameAutomationController.CurrentSummonerPath, token).ConfigureAwait(false)) as Dictionary<string, object>;
            var puuid = Str(self, "puuid"); var selfId = Long(self, "summonerId");
            if (!LeagueSocialManagementService.SafeId(puuid) || selfId <= 0 || !Current(owner) ||
                expected != null && (expected.Self != puuid || expected.SelfId != selfId || expected.Phase != phase)) return null;
            var listTask = OptionalAsync(Path, token); var activeTask = OptionalAsync(ActivePath, token);
            await Task.WhenAll(listTask, activeTask).ConfigureAwait(false);
            var entries = ParseEntries(listTask.Result);
            if (entries == null || !Current(owner)) return null;
            string active;
            var state = new LeagueConversationSnapshot { Owner = owner, Phase = phase, Self = puuid, SelfId = selfId,
                Entries = entries, ActiveKnown = TryParseActive(activeTask.Result, out active), ActiveId = active };
            if (selected != null && state.IndexOf(selected) > 0)
            {
                if (expected != null && (expected.IndexOf(selected) == 0 ||
                    expected.At(expected.IndexOf(selected)).Type != state.At(state.IndexOf(selected)).Type)) return null;
                state.SelectedId = selected;
                var prefix = Path + "/" + Uri.EscapeDataString(selected);
                var history = OptionalAsync(prefix + "/messages", token);
                var participants = OptionalAsync(prefix + "/participants", token);
                await Task.WhenAll(history, participants).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (!Current(owner)) return null;
                state.Messages = ParseMessages(history.Result); state.Members = ParseMembers(participants.Result);
                var detail = Parse(await OptionalAsync(prefix, token).ConfigureAwait(false)) as Dictionary<string, object>;
                if (Str(detail, "id") != selected || Str(detail, "type") != state.At(state.IndexOf(selected)).Type) return null;
            }
            token.ThrowIfCancellationRequested();
            if (!Current(owner)) return null;
            var after = Parse(await _read.TryGetBytesAsync(LeaguePostGameAutomationController.CurrentSummonerPath, token).ConfigureAwait(false)) as Dictionary<string, object>;
            token.ThrowIfCancellationRequested();
            if (Str(after, "puuid") != puuid || Long(after, "summonerId") != selfId || !Current(owner)) return null;
            var lastPhase = Parse(await _read.TryGetBytesAsync(LeaguePostGameAutomationController.GameflowPhasePath, token).ConfigureAwait(false)) as string;
            token.ThrowIfCancellationRequested();
            if (lastPhase != phase || !Current(owner)) return null;
            if (_pendingSelf != puuid || !LeagueEncounterReplayService.SessionMatches(_pendingOwner, owner))
            { _pending.Clear(); _pendingSelf = puuid; _pendingOwner = owner; }
            return state;
        }
        private static string MessageFingerprint(string message)
        {
            using (var hash = System.Security.Cryptography.SHA256.Create())
                return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(message ?? string.Empty)));
        }
        private static bool Seen(LeagueConversationSnapshot state, PendingSend pending)
        {
            return state != null && state.Messages != null && state.Messages.Any(x => !pending.PriorIds.Contains(x.Id) &&
                x.Historical == false && x.IsSelf(state) && MessageFingerprint(x.Body) == pending.Fingerprint);
        }
        internal async Task<LeagueConversationSnapshot> ReadAsync(CancellationToken token)
        {
            await _gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    budget.CancelAfter(TimeSpan.FromSeconds(6));
                    try { return await ReadCoreAsync(_session(), null, budget.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
                }
            }
            finally { _gate.Release(); }
        }
        internal async Task<LeagueConversationResult> ApplyAsync(LeagueConversationSnapshot expected, LeagueConversationAction action,
            int index, string message, CancellationToken token)
        {
            await _gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var target = expected?.At(index);
                if (target == null || !expected.Allows(action, target.Id) || !Current(expected.Owner)) return Result("stale", null);
                using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    budget.CancelAfter(TimeSpan.FromSeconds(12));
                    var ct = budget.Token;
                    try
                    {
                        if (expected.Friend != null && (_readSocial == null ||
                            !expected.Friend.Matches(await _readSocial(ct).ConfigureAwait(false))))
                            return Result("stale", null);
                        var fresh = await ReadCoreAsync(expected.Owner, target.Id, ct, expected).ConfigureAwait(false);
                        if (!expected.SameOwner(fresh)) return Result("stale", null);
                        if (fresh.IndexOf(target.Id) == 0 ||
                            fresh.At(fresh.IndexOf(target.Id)).Type != target.Type || !fresh.Allows(action, target.Id))
                            return Result("stale", expected.Friend == null ? fresh : null);
                        if (expected.Friend != null && !expected.Friend.Bind(fresh))
                            return Result("stale", null);
                        PendingSend previous;
                        if (_pending.TryGetValue(target.Id, out previous) && Seen(fresh, previous))
                        {
                            _pending.Remove(target.Id);
                            // A delayed observation of the same draft resolves the old send instead of resending it.
                            if (action == LeagueConversationAction.Send && previous.Fingerprint == MessageFingerprint(message))
                                return Result("observed", fresh);
                        }
                        if (action == LeagueConversationAction.View)
                            return Result(fresh.Messages == null ? "unavailable" : "loaded", fresh);
                        if (action == LeagueConversationAction.Activate && fresh.ActiveKnown && fresh.ActiveId == target.Id)
                            return Result("already", fresh);
                        string method, path, body;
                        if (!TryBuild(fresh, action, target.Id, message, out method, out path, out body))
                            return Result("unavailable", fresh);
                        PendingSend pending = null;
                        ct.ThrowIfCancellationRequested();
                        if (action == LeagueConversationAction.Send)
                        {
                            if (_pending.ContainsKey(target.Id) || _pending.Count >= 64) return Result("pending", fresh);
                            if (fresh.Friend != null && !ReserveFriendSend(fresh.Friend)) return Result("friend-chat-rate", fresh);
                            pending = new PendingSend { Fingerprint = MessageFingerprint(message),
                                PriorIds = new HashSet<string>(fresh.Messages.Select(x => x.Id), StringComparer.Ordinal) };
                            _pending.Add(target.Id, pending);
                        }
                        ct.ThrowIfCancellationRequested();
                        var response = await _write.TryApplyConversationAsync(fresh, action, target.Id, message, ct).ConfigureAwait(false);
                        if (response != null && response.StatusCode >= 400 && response.StatusCode < 500 && response.StatusCode != 408)
                        {
                            if (pending != null) _pending.Remove(target.Id);
                            return Result("rejected", fresh);
                        }
                        LeagueConversationSnapshot observed = null;
                        for (var attempt = 0; attempt < 2; attempt++)
                        {
                            if (attempt > 0) await Task.Delay(350, ct).ConfigureAwait(false);
                            observed = await ReadCoreAsync(fresh.Owner, target.Id, ct, fresh).ConfigureAwait(false);
                            if (!fresh.SameOwner(observed)) { observed = null; break; }
                            if (fresh.Friend != null && !fresh.Friend.Bind(observed)) { observed = null; break; }
                            if (pending != null && Seen(observed, pending))
                            {
                                _pending.Remove(target.Id);
                                return Result("observed", observed);
                            }
                            if (pending == null && observed.ActiveKnown &&
                                (action == LeagueConversationAction.Activate ? observed.ActiveId == target.Id : observed.ActiveId == ""))
                                return Result("confirmed", observed);
                        }
                        return Result("unverified", observed);
                    }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("unverified", null); }
                }
            }
            finally { _gate.Release(); }
        }

        private bool ReserveFriendSend(LeagueFriendConversation target)
        {
            var now = _clock();
            _friendSends.RemoveAll(x => now - x.At >= TimeSpan.FromMinutes(1));
            if (_friendSends.Count >= 64 || _friendSends.Count(x => x.Account == target.Self) >= 6 ||
                _friendSends.Count(x => x.Account == target.Self && x.Peer == target.Peer) >= 3) return false;
            _friendSends.Add(new FriendSend { Account = target.Self, Peer = target.Peer, At = now });
            return true;
        }

        internal async Task<LeagueConversationResult> OpenFriendAsync(LeagueFriendConversation target, CancellationToken token)
        {
            if (target == null || _readSocial == null || _friendWriter == null) return Result("stale", null);
            await _gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    budget.CancelAfter(TimeSpan.FromSeconds(12));
                    var ct = budget.Token;
                    if (!target.Matches(await _readSocial(ct).ConfigureAwait(false))) return Result("stale", null);
                    var state = await ReadCoreAsync(target.Owner, target.Id, ct).ConfigureAwait(false);
                    if (!target.MatchesOwner(state) || !Current(target.Owner)) return Result("stale", null);
                    var key = target.Self + "/" + target.Peer;
                    if (state.IndexOf(target.Id) != 0)
                    {
                        if (!target.Bind(state)) return Result("friend-chat-unverified", null);
                        _pendingCreations.Remove(key);
                        return Result("friend-chat-open", state);
                    }
                    if (_pendingCreations.Count >= 64 || !_pendingCreations.Add(key)) return Result("friend-chat-pending", null);
                    ct.ThrowIfCancellationRequested();
                    var response = await _friendWriter.TryCreateFriendConversationAsync(target, ct).ConfigureAwait(false);
                    if (response != null && response.StatusCode >= 400 && response.StatusCode < 500 && response.StatusCode != 408)
                    {
                        _pendingCreations.Remove(key);
                        return Result("rejected", null);
                    }
                    for (var attempt = 0; attempt < 2; attempt++)
                    {
                        if (attempt > 0) await Task.Delay(350, ct).ConfigureAwait(false);
                        state = await ReadCoreAsync(target.Owner, target.Id, ct).ConfigureAwait(false);
                        if (!target.MatchesOwner(state)) return Result("stale", null);
                        if (!target.Bind(state)) continue;
                        if (!target.Matches(await _readSocial(ct).ConfigureAwait(false)) || !Current(target.Owner))
                            return Result("stale", null);
                        _pendingCreations.Remove(key);
                        return Result("friend-chat-open", state);
                    }
                    return Result("friend-chat-unverified", null);
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("friend-chat-unverified", null); }
            finally { _gate.Release(); }
        }
        private static LeagueConversationResult Result(string state, LeagueConversationSnapshot snapshot)
        { return new LeagueConversationResult { State = state, Snapshot = snapshot }; }

        private async Task<bool> VerifyArchiveOwnerAsync(LeagueConversationSnapshot expected, CancellationToken token)
        {
            if (!Current(expected.Owner)) return false;
            var self = Parse(await _read.TryGetBytesAsync(LeaguePostGameAutomationController.CurrentSummonerPath,
                token).ConfigureAwait(false)) as Dictionary<string, object>;
            token.ThrowIfCancellationRequested();
            if (Str(self, "puuid") != expected.Self || Long(self, "summonerId") != expected.SelfId ||
                !Current(expected.Owner)) return false;
            var phase = Parse(await _read.TryGetBytesAsync(LeaguePostGameAutomationController.GameflowPhasePath,
                token).ConfigureAwait(false)) as string;
            token.ThrowIfCancellationRequested();
            return phase == expected.Phase && IsAvailablePhase(phase) && Current(expected.Owner);
        }

        internal async Task<LeagueConversationResult> ArchiveAsync(LeagueConversationSnapshot expected, LeagueConversationArchiveAction action,
            int index, string query, string exportPath, CancellationToken token, string deleteStamp = null)
        {
            var platform = LeagueQueueHistory.Platform(expected?.Owner);
            if (!LeagueConversationArchive.Supports(platform, expected?.Self) || !LeagueConversationArchive.ValidQuery(query) ||
                !Enum.IsDefined(typeof(LeagueConversationArchiveAction), action) ||
                (action == LeagueConversationArchiveAction.ClearMatches) != (deleteStamp != null) ||
                action == LeagueConversationArchiveAction.ClearMatches && string.IsNullOrWhiteSpace(query) ||
                (action == LeagueConversationArchiveAction.Export) != (exportPath != null) ||
                exportPath != null && !string.Equals(System.IO.Path.GetExtension(exportPath), ".json", StringComparison.OrdinalIgnoreCase))
                return Result("stale", null);
            var save = action == LeagueConversationArchiveAction.Save;
            var selected = save ? expected.At(index)?.Id : null;
            if (save ? selected == null || expected.SelectedId != selected || (expected.Messages?.Count ?? 0) == 0 : index != 0)
                return Result("stale", null);
            await _gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    budget.CancelAfter(TimeSpan.FromSeconds(10));
                    LeagueConversationSnapshot fresh = null;
                    if (save)
                    {
                        fresh = await ReadCoreAsync(expected.Owner, selected, budget.Token, expected).ConfigureAwait(false);
                        if (!expected.SameOwner(fresh) || !Current(expected.Owner)) return Result("stale", null);
                        if (fresh.SelectedId != selected || (fresh.Messages?.Count ?? 0) == 0) return Result("unavailable", fresh);
                        if (expected.Friend != null && !expected.Friend.Bind(fresh)) return Result("stale", null);
                    }
                    else if (!await VerifyArchiveOwnerAsync(expected, budget.Token).ConfigureAwait(false)) return Result("stale", null);
                    var view = await Task.Run(() =>
                    {
                        if (!Current(expected.Owner)) return null;
                        return _archive.Apply(platform, expected.Self, fresh, query,
                            action == LeagueConversationArchiveAction.Clear, exportPath, budget.Token, deleteStamp);
                    }, budget.Token).ConfigureAwait(false);
                    if (view == null || !await VerifyArchiveOwnerAsync(expected, budget.Token).ConfigureAwait(false))
                        return Result("stale", null);
                    var state = save ? ArchiveSaveState(view) :
                        action == LeagueConversationArchiveAction.Clear ? "archive-cleared" :
                        action == LeagueConversationArchiveAction.ClearMatches ? (view.Removed > 0 ? "archive-matches-cleared" : "archive-matches-changed") :
                        action == LeagueConversationArchiveAction.Export && view.Matched > 0 ? "archive-exported" : "archive-loaded";
                    return new LeagueConversationResult { State = state, Snapshot = fresh ?? expected, Archive = view };
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("archive-failed", null); }
            catch (Exception e) when (e is System.IO.IOException || e is System.IO.InvalidDataException || e is UnauthorizedAccessException ||
                e is System.Security.Cryptography.CryptographicException || e is InvalidOperationException || e is ArgumentException)
            { return Result("archive-failed", null); }
            finally { _gate.Release(); }
        }

        internal static string ArchiveSaveState(LeagueConversationArchive.View view)
        {
            if (view.OmittedByCapacity > 0) return "archive-capacity";
            if (view.PreservedVerifiedRows) return "archive-preserved";
            return view.Saved > 0 ? "archive-saved" : "archive-expired";
        }

        internal static string Status(string state)
        {
            switch (state)
            {
                case "loaded": return UiTextRuntime.Text(UiTextKeys.LeagueConversationLoaded);
                case "confirmed": return UiTextRuntime.Text(UiTextKeys.LeagueConversationConfirmed);
                case "already": return UiTextRuntime.Text(UiTextKeys.LeagueConversationAlready);
                case "observed": return UiTextRuntime.Text(UiTextKeys.LeagueConversationObserved);
                case "rejected": return UiTextRuntime.Text(UiTextKeys.LeagueConversationRejected);
                case "stale": return UiTextRuntime.Text(UiTextKeys.LeagueConversationStale);
                case "pending": return UiTextRuntime.Text(UiTextKeys.LeagueConversationPending);
                case "unavailable": return UiTextRuntime.Text(UiTextKeys.LeagueConversationHistoryUnknown);
                case "archive-saved": return UiTextRuntime.Text(UiTextKeys.LeagueArchiveSaved);
                case "archive-preserved": return UiTextRuntime.Text(UiTextKeys.LeagueArchivePreserved);
                case "archive-capacity": return UiTextRuntime.Text(UiTextKeys.LeagueArchiveCapacity);
                case "archive-expired": return UiTextRuntime.Text(UiTextKeys.LeagueArchiveExpired);
                case "archive-cleared": return UiTextRuntime.Text(UiTextKeys.LeagueArchiveCleared);
                case "archive-matches-cleared": return UiTextRuntime.Text(UiTextKeys.LeagueArchiveMatchesCleared);
                case "archive-matches-changed": return UiTextRuntime.Text(UiTextKeys.LeagueArchiveMatchesChanged);
                case "archive-exported": return UiTextRuntime.Text(UiTextKeys.LeagueArchiveExported);
                case "archive-failed": return UiTextRuntime.Text(UiTextKeys.LeagueArchiveFailed);
                case "archive-loaded": return "";
                case "friend-chat-open": return UiTextRuntime.Text(UiTextKeys.LeagueFriendChatOpened);
                case "friend-chat-unverified": return UiTextRuntime.Text(UiTextKeys.LeagueFriendChatUnverified);
                case "friend-chat-pending": return UiTextRuntime.Text(UiTextKeys.LeagueFriendChatPending);
                case "friend-chat-rate": return UiTextRuntime.Text(UiTextKeys.LeagueFriendChatRate);
                default: return UiTextRuntime.Text(UiTextKeys.LeagueConversationUnverified);
            }
        }
    }
}
