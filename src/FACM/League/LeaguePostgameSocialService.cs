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
    internal enum LeaguePostgameSocialAction { Request, Block, Unblock, Report }

    internal interface ILeaguePostgameSocialWriteApi
    {
        Task<LeagueClientWriteResponse> TryApplyPostgameSocialAsync(LeaguePostgameSocialSnapshot snapshot,
            int index, LeaguePostgameSocialAction action, string[] categories, string comment, CancellationToken token);
    }

    internal sealed class LeaguePostgameSocialPlayer
    {
        internal long SummonerId;
        internal string Puuid, Label, BlockId;
        internal bool CanRequest, CanBlock, CanUnblock, CanReport;

        internal bool Allows(LeaguePostgameSocialAction action)
        {
            switch (action)
            {
                case LeaguePostgameSocialAction.Request: return CanRequest;
                case LeaguePostgameSocialAction.Block: return CanBlock;
                case LeaguePostgameSocialAction.Unblock: return CanUnblock;
                case LeaguePostgameSocialAction.Report: return CanReport;
                default: return false;
            }
        }
    }

    internal sealed class LeaguePostgameSocialSnapshot
    {
        internal LeagueClientSession Owner;
        internal long GameId, SelfId;
        internal string Account;
        internal bool CanReport, VoiceCategory;
        internal LeaguePostgameSocialPlayer[] Players = Array.Empty<LeaguePostgameSocialPlayer>();

        internal LeaguePostgameSocialPlayer At(int index) => index > 0 && index <= Players.Length ? Players[index - 1] : null;
        internal bool SameMatch(LeaguePostgameSocialSnapshot other) => other != null && GameId == other.GameId &&
            SelfId == other.SelfId && Account == other.Account && LeagueEncounterReplayService.SessionMatches(Owner, other.Owner);
    }

    internal sealed class LeaguePostgameSocialResult
    {
        internal string Status;
        internal LeaguePostgameSocialSnapshot Snapshot;
    }

    internal sealed class LeaguePostgameSocialService
    {
        internal const string ReportPath = "/lol-player-report-sender/v1/end-of-game-reports";
        internal const string ReportedPrefix = "/lol-player-report-sender/v1/reported-players/gameId/";
        internal const string TeamVoicePath = "/lol-client-config/v3/client-config/lol.client_settings.team_voice.enabled";
        internal const int CommentLimit = 255;
        internal const int PlayerLimit = 32;
        private const string VoiceCategoryId = "COMMS_ABUSE_VOICE";
        private static readonly string[] CategoryIds = { "LEAVING_AFK", "ASSISTING_ENEMY_TEAM", "THIRD_PARTY_TOOLS",
            "RANK_MANIPULATION", "BOTTING", "VERBAL_ABUSE", "INAPPROPRIATE_NAME", VoiceCategoryId };
        private readonly ILeagueClientApi _reader;
        private readonly ILeaguePostgameSocialWriteApi _writer;
        private readonly Func<LeagueClientSession> _session;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly Dictionary<Tuple<string, string, long, string, LeaguePostgameSocialAction>, DateTime> _pending =
            new Dictionary<Tuple<string, string, long, string, LeaguePostgameSocialAction>, DateTime>();

        internal LeaguePostgameSocialService(ILeagueClientApi reader, ILeaguePostgameSocialWriteApi writer, Func<LeagueClientSession> session)
        { _reader = reader; _writer = writer; _session = session; }

        internal static IEnumerable<string> Categories(bool includeVoice) => CategoryIds.Where(x => includeVoice || x != VoiceCategoryId);
        internal static bool ValidReport(string[] categories, string comment, bool includeVoice) => categories != null &&
            categories.Length > 0 && categories.Length <= 3 && categories.Distinct(StringComparer.Ordinal).Count() == categories.Length &&
            categories.All(x => Categories(includeVoice).Contains(x, StringComparer.Ordinal)) && ValidComment(comment);

        internal static bool ValidComment(string comment) => comment != null &&
            comment.Length <= CommentLimit && !comment.Any(c => char.IsControl(c) && c != '\n' && c != '\r' && c != '\t');

        private static bool ValidInput(LeaguePostgameSocialAction action, string[] categories, string comment, bool includeVoice) =>
            action == LeaguePostgameSocialAction.Report ? ValidReport(categories, comment, includeVoice) :
            (categories == null || categories.Length == 0) && comment == string.Empty;

        internal static bool TryBuild(LeaguePostgameSocialSnapshot snapshot, int index, LeaguePostgameSocialAction action,
            string[] categories, string comment, out string method, out string path, out string body)
        {
            method = path = body = null;
            var row = snapshot?.At(index);
            if (snapshot?.Owner == null || snapshot.GameId <= 0 || snapshot.SelfId <= 0 || row?.Allows(action) != true ||
                row.SummonerId <= 0 || row.SummonerId == snapshot.SelfId || !LeagueSocialManagementService.SafeId(row.Puuid) ||
                !LeagueSocialManagementService.SafeId(snapshot.Account) || row.Puuid == snapshot.Account ||
                !ValidInput(action, categories, comment, snapshot.VoiceCategory)) return false;
            var writer = new JavaScriptSerializer();
            method = "POST";
            switch (action)
            {
                case LeaguePostgameSocialAction.Request:
                    path = LeagueSocialManagementService.RequestsPath;
                    body = writer.Serialize(new { direction = "out", puuid = row.Puuid });
                    return true;
                case LeaguePostgameSocialAction.Block:
                    path = LeagueSocialManagementService.BlockedPath;
                    body = writer.Serialize(new { summonerId = row.SummonerId });
                    return true;
                case LeaguePostgameSocialAction.Unblock:
                    if (!LeagueSocialManagementService.SafeId(row.BlockId)) return false;
                    method = "DELETE";
                    path = LeagueSocialManagementService.BlockedPath + "/" + Uri.EscapeDataString(row.BlockId);
                    return true;
                case LeaguePostgameSocialAction.Report:
                    if (!snapshot.CanReport) return false;
                    path = ReportPath;
                    body = writer.Serialize(new { comment, gameId = snapshot.GameId, categories,
                        offenderSummonerId = row.SummonerId, offenderPuuid = row.Puuid });
                    return true;
                default: return false;
            }
        }

        private static object Decode(byte[] data)
        {
            if (data == null || data.Length == 0 || data.Length > 2 * 1024 * 1024) return null;
            try { return new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024, RecursionLimit = 32 }
                .DeserializeObject(Encoding.UTF8.GetString(data)); }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private static object Field(object value, string key) => value is Dictionary<string, object> data &&
            data.TryGetValue(key, out var field) ? field : null;

        private static long Id(object value, string key)
        {
            var raw = Field(value, key);
            if (raw is int small) return small;
            if (raw is long large) return large;
            return raw is string text && long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0;
        }

        private static HashSet<string> ParseReported(byte[] bytes)
        {
            var rows = Decode(bytes) as object[];
            if (rows == null || rows.Length > PlayerLimit) return null;
            var result = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in rows)
                if (!(item is string id) || !LeagueSocialManagementService.SafeId(id) || !result.Add(id)) return null;
            return result;
        }

        private bool Current(LeagueClientSession owner) => owner != null && LeagueEncounterReplayService.SessionMatches(owner, _session());

        private async Task<LeaguePostgameSocialSnapshot> ReadContextAsync(LeagueClientSession owner, CancellationToken token)
        {
            if (!Current(owner)) return null;
            var account = _reader.TryGetBytesAsync(LeaguePostGameAutomationController.CurrentSummonerPath, token);
            var flow = _reader.TryGetBytesAsync(LeaguePostGameAutomationController.GameflowSessionPath, token);
            await Task.WhenAll(account, flow).ConfigureAwait(false);
            var player = Decode(account.Result);
            var state = Decode(flow.Result);
            var data = Field(state, "gameData");
            var puuid = Field(player, "puuid") as string;
            var selfId = Id(player, "summonerId");
            var gameId = Id(data, "gameId");
            if (!Current(owner) || !LeagueSocialManagementService.SafeId(puuid) || selfId <= 0 || gameId <= 0 ||
                !Equals(Field(state, "phase"), "EndOfGame")) return null;
            var mode = Field(Field(data, "queue"), "gameMode") as string;
            return new LeaguePostgameSocialSnapshot { Owner = owner, Account = puuid, SelfId = selfId, GameId = gameId,
                CanReport = Equals(Field(data, "isCustomGame"), false) && !string.IsNullOrWhiteSpace(mode) &&
                    !string.Equals(mode, "TFT", StringComparison.OrdinalIgnoreCase) };
        }

        private static bool Matches(LeagueSocialRow row, LeaguePostgameSocialPlayer player) => row.Puuid == player.Puuid ||
            row.Id == player.Puuid || row.SummonerId == player.SummonerId ||
            row.Id == player.SummonerId.ToString(CultureInfo.InvariantCulture);

        private static bool ConsistentIdentity(LeagueSocialRow row, LeaguePostgameSocialPlayer player) =>
            (string.IsNullOrEmpty(row.Puuid) || row.Puuid == player.Puuid) &&
            (row.SummonerId <= 0 || row.SummonerId == player.SummonerId);

        private static bool Identifiable(LeagueSocialRow row) => !string.IsNullOrEmpty(row.Puuid) || row.SummonerId > 0 ||
            long.TryParse(row.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var numeric) && numeric > 0;

        private static LeaguePostgameSocialPlayer[] ReadPlayers(object stats, LeaguePostgameSocialSnapshot match)
        {
            if (Id(stats, "gameId") != match.GameId || Id(Field(stats, "localPlayer"), "summonerId") != match.SelfId ||
                !(Field(stats, "teams") is object[] teams) || teams.Length == 0 || teams.Length > 16) return null;
            var ownPuuid = Field(Field(stats, "localPlayer"), "puuid");
            if (ownPuuid != null && !Equals(ownPuuid, match.Account)) return null;
            var result = new List<LeaguePostgameSocialPlayer>();
            var ids = new HashSet<long>();
            var puuids = new HashSet<string>(StringComparer.Ordinal);
            var selfSeen = false;
            var scanned = 0;
            foreach (var team in teams)
            {
                if (!(Field(team, "players") is object[] players)) return null;
                foreach (var row in players)
                {
                    if (++scanned > PlayerLimit) return null;
                    var id = Id(row, "summonerId");
                    var puuid = Field(row, "puuid") as string;
                    var bot = Field(row, "botPlayer");
                    var local = Field(row, "isLocalPlayer");
                    if (Equals(bot, true))
                    {
                        if (id == match.SelfId || puuid == match.Account || Equals(local, true)) return null;
                        continue;
                    }
                    if (id <= 0 || !LeagueSocialManagementService.SafeId(puuid) ||
                        bot != null && !(bot is bool) || local != null && !(local is bool) ||
                        !ids.Add(id) || !puuids.Add(puuid)) return null;
                    if (id == match.SelfId || puuid == match.Account || Equals(local, true))
                    {
                        if (id != match.SelfId || puuid != match.Account || Equals(local, false)) return null;
                        selfSeen = true;
                        continue;
                    }
                    var name = Field(row, "riotIdGameName") as string;
                    if (string.IsNullOrWhiteSpace(name)) name = Field(row, "summonerName") as string;
                    if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || name.Any(char.IsControl)) continue;
                    var tag = Field(row, "riotIdTagLine") as string;
                    if (!string.IsNullOrWhiteSpace(tag) && tag.Length <= 32 && !tag.Any(char.IsControl)) name += "#" + tag;
                    result.Add(new LeaguePostgameSocialPlayer { SummonerId = id, Puuid = puuid, Label = name });
                }
            }
            if (!selfSeen) return null;
            var ambiguous = new HashSet<string>(result.GroupBy(x => x.Label, StringComparer.OrdinalIgnoreCase)
                .Where(x => x.Count() != 1).Select(x => x.Key), StringComparer.OrdinalIgnoreCase);
            return result.Where(x => !ambiguous.Contains(x.Label)).ToArray();
        }

        private async Task<LeaguePostgameSocialSnapshot> ReadCoreAsync(LeagueClientSession owner, CancellationToken token,
            LeaguePostgameSocialSnapshot expected = null)
        {
            var match = await ReadContextAsync(owner, token).ConfigureAwait(false);
            if (match == null || expected != null && !expected.SameMatch(match)) return null;
            var stats = _reader.TryGetBytesAsync(LeagueEndOfGameStatsService.StatsPath, token);
            var friends = _reader.TryGetBytesAsync(LeagueSocialManagementService.FriendsPath, token);
            var requests = _reader.TryGetBytesAsync(LeagueSocialManagementService.RequestsPath, token);
            var blocked = _reader.TryGetBytesAsync(LeagueSocialManagementService.BlockedPath, token);
            var reported = match.CanReport ? _reader.TryGetBytesAsync(ReportedPrefix + match.GameId.ToString(CultureInfo.InvariantCulture), token)
                : Task.FromResult<byte[]>(null);
            var voice = match.CanReport ? _reader.TryGetBytesAsync(TeamVoicePath, token) : Task.FromResult<byte[]>(null);
            await Task.WhenAll(stats, friends, requests, blocked, reported, voice).ConfigureAwait(false);
            var roster = ReadPlayers(Decode(stats.Result), match);
            var after = await ReadContextAsync(owner, token).ConfigureAwait(false);
            if (roster == null || !match.SameMatch(after) || match.CanReport != after.CanReport) return null;
            var friendRows = LeagueSocialManagementService.ParseRows(friends.Result, "friend");
            var requestRows = LeagueSocialManagementService.ParseRows(requests.Result, "request");
            var blockRows = LeagueSocialManagementService.ParseRows(blocked.Result, "blocked");
            var blocksKnown = blockRows?.All(Identifiable) == true;
            var friendsKnown = friendRows?.All(Identifiable) == true;
            var reportIds = ParseReported(reported.Result);
            match.VoiceCategory = Equals(Decode(voice.Result), true);
            match.Players = roster;
            foreach (var row in roster)
            {
                var blocks = blockRows?.Where(x => Matches(x, row)).Take(2).ToArray();
                if (blocks?.Length == 1 && ConsistentIdentity(blocks[0], row)) row.BlockId = blocks[0].Id;
                row.CanBlock = blocksKnown && blocks?.Length == 0;
                row.CanUnblock = row.BlockId != null;
                row.CanRequest = row.CanBlock && friendsKnown && requestRows != null &&
                    !friendRows.Any(x => Matches(x, row)) && !requestRows.Any(x => Matches(x, row));
                row.CanReport = match.CanReport && reportIds != null && !reportIds.Contains(row.Puuid);
            }
            return match;
        }

        private static Tuple<string, string, long, string, LeaguePostgameSocialAction> Key(LeaguePostgameSocialSnapshot match,
            LeaguePostgameSocialPlayer player, LeaguePostgameSocialAction action) =>
            Tuple.Create(LeagueQueueHistory.Platform(match.Owner) ?? string.Empty, match.Account, match.GameId, player.Puuid, action);

        private void ApplyPending(LeaguePostgameSocialSnapshot snapshot)
        {
            if (snapshot == null) return;
            foreach (var row in snapshot.Players)
            {
                if (_pending.ContainsKey(Key(snapshot, row, LeaguePostgameSocialAction.Report))) row.CanReport = false;
                if (_pending.ContainsKey(Key(snapshot, row, LeaguePostgameSocialAction.Request))) row.CanRequest = false;
                var block = Key(snapshot, row, LeaguePostgameSocialAction.Block);
                var unblock = Key(snapshot, row, LeaguePostgameSocialAction.Unblock);
                if (row.CanUnblock) _pending.Remove(block);
                if (row.CanBlock) _pending.Remove(unblock);
                if (_pending.ContainsKey(block)) row.CanBlock = false;
                if (_pending.ContainsKey(unblock)) row.CanUnblock = false;
            }
        }

        private void ExpireAttempts(DateTime now)
        {
            foreach (var expired in _pending.Where(x => x.Value < now.AddDays(-1)).Select(x => x.Key).ToArray())
                _pending.Remove(expired);
        }

        private static LeaguePostgameSocialResult Result(string status, LeaguePostgameSocialSnapshot snapshot = null) =>
            new LeaguePostgameSocialResult { Status = status, Snapshot = snapshot };

        internal async Task<LeaguePostgameSocialResult> ReadAsync(CancellationToken token)
        {
            if (!await _gate.WaitAsync(0, token).ConfigureAwait(false)) return Result("busy");
            try
            {
                using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    budget.CancelAfter(TimeSpan.FromSeconds(8));
                    var snapshot = await ReadCoreAsync(_session(), budget.Token).ConfigureAwait(false);
                    ExpireAttempts(DateTime.UtcNow);
                    ApplyPending(snapshot);
                    return Result(snapshot == null ? "unavailable" : "ready", snapshot);
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("unavailable"); }
            finally { _gate.Release(); }
        }

        internal async Task<LeaguePostgameSocialResult> ApplyAsync(LeaguePostgameSocialSnapshot expected, int selected,
            LeaguePostgameSocialAction action, string[] categories, string comment, CancellationToken token)
        {
            if (!await _gate.WaitAsync(0, token).ConfigureAwait(false)) return Result("busy");
            var dispatched = false;
            var confirmed = false;
            try
            {
                if (!TryBuild(expected, selected, action, categories, comment, out _, out _, out _)) return Result("stale");
                using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    budget.CancelAfter(TimeSpan.FromSeconds(12));
                    var ct = budget.Token;
                    var chosen = expected.At(selected);
                    var fresh = await ReadCoreAsync(expected.Owner, ct, expected).ConfigureAwait(false);
                    var index = fresh == null ? -1 : Array.FindIndex(fresh.Players, x => x.Puuid == chosen.Puuid && x.SummonerId == chosen.SummonerId);
                    if (index < 0) return Result("stale");
                    var target = fresh.Players[index];
                    var key = Key(fresh, target, action);
                    var now = DateTime.UtcNow;
                    ExpireAttempts(now);
                    if (_pending.ContainsKey(key)) { ApplyPending(fresh); return Result("unverified", fresh); }
                    if (!TryBuild(fresh, index + 1, action, categories, comment, out _, out _, out _) ||
                        action == LeaguePostgameSocialAction.Unblock && chosen.BlockId != target.BlockId)
                    { ApplyPending(fresh); return Result("stale", fresh); }
                    ct.ThrowIfCancellationRequested();
                    if (!Current(fresh.Owner)) return Result("stale");
                    if (_pending.Count >= 512) { ApplyPending(fresh); return Result("busy", fresh); }
                    _pending.Add(key, now);
                    dispatched = true;
                    var response = await _writer.TryApplyPostgameSocialAsync(fresh, index + 1, action, categories, comment, ct).ConfigureAwait(false);
                    if (response != null && response.StatusCode >= 400 && response.StatusCode < 500 && response.StatusCode != 408)
                    {
                        _pending.Remove(key);
                        return Result("rejected");
                    }
                    for (var attempt = 0; attempt < 2; attempt++)
                    {
                        if (attempt > 0) await Task.Delay(350, ct).ConfigureAwait(false);
                        if (await ObservedAsync(fresh, target, action, ct).ConfigureAwait(false))
                        {
                            confirmed = true;
                            if (action == LeaguePostgameSocialAction.Block || action == LeaguePostgameSocialAction.Unblock) _pending.Remove(key);
                            var settled = await ReadCoreAsync(fresh.Owner, ct, fresh).ConfigureAwait(false);
                            ApplyPending(settled);
                            return Result("confirmed", settled);
                        }
                    }
                    return Result("unverified");
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            { return Result(confirmed ? "confirmed" : dispatched ? "unverified" : "unavailable"); }
            finally { _gate.Release(); }
        }

        private async Task<bool> ObservedAsync(LeaguePostgameSocialSnapshot match, LeaguePostgameSocialPlayer row,
            LeaguePostgameSocialAction action, CancellationToken token)
        {
            if (!Current(match.Owner)) return false;
            bool observed;
            if (action == LeaguePostgameSocialAction.Report)
                observed = ParseReported(await _reader.TryGetBytesAsync(ReportedPrefix + match.GameId.ToString(CultureInfo.InvariantCulture), token)
                    .ConfigureAwait(false))?.Contains(row.Puuid) == true;
            else if (action == LeaguePostgameSocialAction.Request)
            {
                var requests = _reader.TryGetBytesAsync(LeagueSocialManagementService.RequestsPath, token);
                var friends = _reader.TryGetBytesAsync(LeagueSocialManagementService.FriendsPath, token);
                await Task.WhenAll(requests, friends).ConfigureAwait(false);
                observed = LeagueSocialManagementService.ParseRows(requests.Result, "request")?.Any(x => Matches(x, row) &&
                    ConsistentIdentity(x, row) && x.Direction == "out") == true ||
                    LeagueSocialManagementService.ParseRows(friends.Result, "friend")?.Any(x => Matches(x, row) && ConsistentIdentity(x, row)) == true;
            }
            else
            {
                var blocks = LeagueSocialManagementService.ParseRows(await _reader.TryGetBytesAsync(LeagueSocialManagementService.BlockedPath, token)
                    .ConfigureAwait(false), "blocked");
                var matching = blocks?.Where(x => Matches(x, row)).Take(2).ToArray();
                observed = action == LeaguePostgameSocialAction.Block ? matching?.Length == 1 && ConsistentIdentity(matching[0], row) :
                    matching?.Length == 0 && blocks.All(Identifiable);
            }
            return observed && match.SameMatch(await ReadContextAsync(match.Owner, token).ConfigureAwait(false));
        }

        internal static string CategoryText(string category)
        {
            switch (category)
            {
                case "LEAVING_AFK": return UiTextRuntime.Text(UiTextKeys.LeaguePostgameSocialLeaving);
                case "ASSISTING_ENEMY_TEAM": return UiTextRuntime.Text(UiTextKeys.LeaguePostgameSocialAssisting);
                case "THIRD_PARTY_TOOLS": return UiTextRuntime.Text(UiTextKeys.LeaguePostgameSocialTools);
                case "RANK_MANIPULATION": return UiTextRuntime.Text(UiTextKeys.LeaguePostgameSocialRank);
                case "BOTTING": return UiTextRuntime.Text(UiTextKeys.LeaguePostgameSocialBotting);
                case "VERBAL_ABUSE": return UiTextRuntime.Text(UiTextKeys.LeaguePostgameSocialVerbal);
                case "INAPPROPRIATE_NAME": return UiTextRuntime.Text(UiTextKeys.LeaguePostgameSocialName);
                case VoiceCategoryId: return UiTextRuntime.Text(UiTextKeys.LeaguePostgameSocialVoice);
                default: return string.Empty;
            }
        }

        internal static string StatusText(string status)
        {
            switch (status)
            {
                case "ready": return string.Empty;
                case "confirmed": return UiTextRuntime.Text(UiTextKeys.LeaguePostgameSocialConfirmed);
                case "unverified": return UiTextRuntime.Text(UiTextKeys.LeaguePostgameSocialUnverified);
                case "rejected": return UiTextRuntime.Text(UiTextKeys.LeaguePostgameSocialRejected);
                case "busy": return UiTextRuntime.Text(UiTextKeys.LeagueSocialLoading);
                case "stale": return LeagueConversationService.Status("stale");
                default: return UiTextRuntime.Text(UiTextKeys.LeaguePostgameSocialUnavailable);
            }
        }
    }
}
