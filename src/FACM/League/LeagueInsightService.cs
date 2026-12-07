using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueInsightSnapshot
    {
        public LeagueLeaverBusterStatus Leaver { get; set; }
        public LeagueQueueStatus Queue { get; set; }
        public LeagueServiceStatus ServiceStatus { get; set; }
        public LeagueClientMaintenanceNotice MaintenanceNotice { get; set; }
        public LeagueFriendActivitySnapshot Friends { get; set; }
        public int? BlockedPlayerCount { get; set; }
        public LeagueRewardsOverview Rewards { get; set; }
        public LeagueRankedSnapshot Ranked { get; set; }
        public LeagueEndOfGameSummary EndOfGame { get; set; }
        public LeagueLpChangeNotice RankedReceipt { get; set; }
        public Dictionary<string, string> RankedEstimates { get; set; }
        internal LeaguePostgameReviewContext PostgameReview;
    }

    internal static class LeagueInsightPresentation
    {
        internal static Dictionary<string, string> Project(LeagueInsightSnapshot data, string phase)
        {
            var lobby = phase == "Lobby" || phase == "None";
            var queue = phase == "Matchmaking" || phase == "ReadyCheck";
            var postgame = phase == "WaitingForStats" || phase == "PreEndOfGame" || phase == "EndOfGame";
            var other = string.IsNullOrEmpty(phase) ? "等待客户端连接" : "当前阶段不适用";
            var ranked = data == null ? null : data.Ranked;
            var rankedText = "段位数据未知";
            if (ranked != null && ranked.Available && ranked.Queues != null)
            {
                var rows = ranked.Queues.Where(x => x != null &&
                    (x.QueueType == "RANKED_SOLO_5x5" || x.QueueType == "RANKED_FLEX_SR")).Take(2)
                    .Select(x => data.RankedEstimates != null && data.RankedEstimates.TryGetValue(x.QueueType, out var estimate)
                        ? x.Display + " · " + estimate : x.Display).ToArray();
                rankedText = rows.Length == 0 ? "未报告单双排或灵活段位" : string.Join(" · ", rows);
            }
            var game = data == null ? null : data.EndOfGame;
            var gameText = "本局统计未确认";
            if (game != null && game.Available && game.Players != null)
            {
                var local = game.Players.Where(x => x.IsLocalPlayer).Take(2).ToArray();
                if (local.Length == 1)
                {
                    var p = local[0];
                    var fields = new List<string>();
                    if (p.KdaKnown) fields.Add(p.Kills + "/" + p.Deaths + "/" + p.Assists);
                    if (p.DamageKnown) fields.Add("伤害 " + p.DamageToChampions);
                    if (p.GoldKnown) fields.Add("经济 " + p.GoldEarned);
                    if (p.MinionsKnown) fields.Add("补刀 " + p.MinionsKilled);
                    if (fields.Count > 0) gameText = string.Join(" · ", fields);
                }
                var receipt = data.RankedReceipt;
                if (LeagueRankedProgress.ReceiptMatches(game, receipt))
                {
                    gameText += " · " + LeagueQueueText.Format(UiTextKeys.LeagueRankedMatchLp,
                        LeagueRankedProgress.QueueLabel(receipt.QueueType),
                        receipt.LeaguePointsDelta.ToString("+0;-0;0", System.Globalization.CultureInfo.InvariantCulture));
                    if (data.RankedEstimates != null && data.RankedEstimates.TryGetValue(receipt.QueueType, out var estimate))
                        gameText += " · " + estimate;
                }
                if (postgame)
                {
                    var comparison = game.TeamComparison();
                    if (comparison.Count > 0) gameText += "\n" + string.Join("\n", comparison);
                }
            }
            var server = other;
            if (lobby || queue)
            {
                server = data?.ServiceStatus?.Summary ?? UiTextRuntime.Text(UiTextKeys.LeagueServiceNoticeUnknown);
                if (data?.MaintenanceNotice != null) server = data.MaintenanceNotice.Summary + " · " + server;
            }
            return new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "penalty", lobby || queue ? (data?.Leaver?.Summary ?? "排队限制状态未知") : other },
                { "queue", lobby || queue ? (data?.Queue?.Summary ?? "队列状态未知") : other },
                { "server", server },
                { "friends", lobby ? (data?.Friends?.Summary ?? "好友状态未知") +
                    (data?.BlockedPlayerCount.HasValue == true ? " · 屏蔽 " + data.BlockedPlayerCount.Value + " 人" : " · 屏蔽名单未知") : other },
                { "rewards", lobby ? (data?.Rewards?.Summary ?? "奖励数据未知") : other },
                { "ranked", lobby ? rankedText : other },
                { "postgame", postgame ? gameText : other }
            };
        }
    }

    internal sealed class LeagueInsightService
    {
        private readonly ILeagueClientApi _reader;
        private readonly LeagueFriendActivityService _friends;
        private readonly LeagueRewardsOverviewService _rewards;
        private readonly LeagueRankedStatusService _ranked;
        private readonly LeagueEndOfGameStatsService _endOfGame;
        private readonly LeagueLeaverBusterService _restrictions;
        private readonly LeagueQueueHistory _queueHistory;
        private readonly LeagueServiceStatusService _serviceStatus;
        private readonly LeagueRankedProgress _rankedProgress = new LeagueRankedProgress();
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

        public LeagueInsightService(ILeagueClientApi reader, LeagueQueueHistory queueHistory = null)
        {
            _reader = reader ?? throw new ArgumentNullException(nameof(reader));
            _queueHistory = queueHistory;
            _friends = new LeagueFriendActivityService(reader);
            _rewards = new LeagueRewardsOverviewService(reader);
            _ranked = new LeagueRankedStatusService(reader);
            _endOfGame = new LeagueEndOfGameStatsService(reader);
            _restrictions = new LeagueLeaverBusterService(reader);
            _serviceStatus = new LeagueServiceStatusService(reader);
        }

        internal static bool IsApplicablePhase(string phase)
        {
            return phase == "Lobby" || phase == "None" || phase == "Matchmaking" || phase == "ReadyCheck" ||
                phase == "WaitingForStats" || phase == "PreEndOfGame" || phase == "EndOfGame";
        }

        public async Task<LeagueInsightSnapshot> ReadAsync(string phase, CancellationToken cancellationToken, string account = null)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var result = new LeagueInsightSnapshot();
                var lobby = phase == "Lobby" || phase == "None";
                var queue = phase == "Matchmaking" || phase == "ReadyCheck";
                var postgame = phase == "WaitingForStats" || phase == "PreEndOfGame" || phase == "EndOfGame";
                var sessionSource = lobby || queue ? _reader as ILeagueClientAssetSessionSource : null;
                var queueOwner = ReadQueueOwner(sessionSource);
                if (lobby || queue)
                {
                    // One live search lane and one bounded, sequential party-evidence lane.
                    var searchTask = ReadGroupAsync(t => LeagueQueueStatusService.ReadSampleAsync(_reader, t), cancellationToken);
                    var roomTask = phase == "None" ? Task.FromResult<LeagueMatchmakingRoomEvidence>(null) :
                        _restrictions.ReadRoomEvidenceAsync(cancellationToken);
                    var serviceTask = ReadGroupAsync(_serviceStatus.ReadAsync, cancellationToken);
                    var maintenanceTask = ReadGroupAsync(_serviceStatus.ReadMaintenanceAsync, cancellationToken);
                    await Task.WhenAll(searchTask, roomTask, serviceTask, maintenanceTask).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    var currentOwner = ReadQueueOwner(sessionSource);
                    if (QueueOwnerChanged(queueOwner, currentOwner)) return result;
                    var room = roomTask.Result;
                    result.ServiceStatus = serviceTask.Result;
                    result.MaintenanceNotice = maintenanceTask.Result;
                    var search = searchTask.Result;
                    result.Queue = LeagueQueueStatusService.ParseSearch(search?.Item1, search?.Item2, search?.Item3);
                    result.Leaver = room?.Restriction?.Available == true ? room.Restriction :
                        LeagueLeaverBusterService.ParseSearch(search?.Item1);
                    if (result.Queue.Available && (result.Queue.InQueue || result.Queue.SearchState == "Found") &&
                        result.Queue.QueueId > 0 && room?.QueueId > 0 && room.QueueId != result.Queue.QueueId)
                        result.Queue.RoomQueueConflict = true;
                    var platform = LeagueQueueHistory.Platform(queueOwner);
                    if (result.Queue.Available && !result.Queue.RoomQueueConflict && !result.Queue.QueueIdMalformed && !result.Queue.ReportedLowPriority &&
                        !result.Queue.LowPriorityMalformed && platform != null &&
                        LeagueEncounterReplayService.SessionMatches(queueOwner, currentOwner))
                    {
                        if (result.Queue.QueueId == 0 && room != null) result.Queue.QueueId = room.QueueId;
                        if (room == null || room.QueueId == 0 || room.QueueId == result.Queue.QueueId)
                            result.Queue.HistorySummary = (_queueHistory ?? LeagueQueueHistory.Shared).Describe(platform, result.Queue.QueueId,
                                DateTime.UtcNow, phase == "Matchmaking" && result.Queue.SearchState == "Searching" &&
                                    result.Queue.InQueue && result.Queue.ElapsedKnown ? (double?)result.Queue.SecondsInQueue : null);
                    }
                }
                if (lobby)
                {
                    result.Friends = await ReadGroupAsync(_friends.ReadAsync, cancellationToken).ConfigureAwait(false);
                    var blocked = await ReadGroupAsync(t => _reader.TryGetBytesAsync(LeagueBlockedPlayersService.BlockedPlayersPath, t),
                        cancellationToken).ConfigureAwait(false);
                    result.BlockedPlayerCount = LeagueBlockedPlayersService.ParseCount(blocked);
                    result.Ranked = await ReadGroupAsync(_ranked.ReadRankedAsync, cancellationToken).ConfigureAwait(false);
                    result.Rewards = await _rewards.ReadAsync(cancellationToken).ConfigureAwait(false);
                }
                if (postgame)
                {
                    await ReadPostgameAsync(result, false, cancellationToken, phase == "EndOfGame" ? account : null).ConfigureAwait(false);
                }
                cancellationToken.ThrowIfCancellationRequested();
                if (lobby && QueueOwnerChanged(queueOwner, ReadQueueOwner(sessionSource)))
                    return new LeagueInsightSnapshot();
                return result;
            }
            finally { _gate.Release(); }
        }

        internal async Task ReadPostgameAsync(LeagueInsightSnapshot result, bool rankedOnly, CancellationToken token, string arenaAccount = null)
        {
            var sessionSource = _reader as ILeagueClientAssetSessionSource;
            var expectedSession = ReadQueueOwner(sessionSource);
            var before = await ReadGroupAsync(t => _reader.TryGetBytesAsync(LeagueLiveDataService.GameflowSessionPath, t),
                token).ConfigureAwait(false);
            if (QueueOwnerChanged(expectedSession, ReadQueueOwner(sessionSource))) return;
            var gameId = ParsePostgameScope(before, out var queue, out var mode, out var queueId);
            if (gameId <= 0) return;
            if (rankedOnly && queue == null) return;
            var stats = await ReadGroupAsync(_endOfGame.ReadAsync, token).ConfigureAwait(false);
            var arenaFallback = !rankedOnly && stats?.Available != true && mode == "CHERRY" &&
                LeagueDynamicMessageService.SafePuuid(arenaAccount) && ParsePostgameScope(before, out _, "EndOfGame") == gameId;
            if (QueueOwnerChanged(expectedSession, ReadQueueOwner(sessionSource))) return;
            if (arenaFallback)
                stats = await ReadGroupAsync(t => _endOfGame.ReadArenaClientStatsAsync(gameId, arenaAccount, t, queueId), token).ConfigureAwait(false);
            if (stats?.Available != true || stats.GameId != gameId ||
                QueueOwnerChanged(expectedSession, ReadQueueOwner(sessionSource))) return;
            LeagueLpChangeNotice receipt = null;
            if (queue != null && stats.QueueType == queue)
                receipt = await ReadGroupAsync(_ranked.ReadLpChangeAsync, token).ConfigureAwait(false);
            var after = await ReadGroupAsync(t => _reader.TryGetBytesAsync(LeagueLiveDataService.GameflowSessionPath, t),
                token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (QueueOwnerChanged(expectedSession, ReadQueueOwner(sessionSource)) ||
                ParsePostgameScope(after, out var afterQueue, out var afterMode, out var afterQueueId, arenaFallback ? "EndOfGame" : null) != gameId ||
                arenaFallback && afterMode != "CHERRY") return;
            // A repeated match ID does not make conflicting mode or queue evidence interchangeable.
            if (stats.GameMode == "CLASSIC" || stats.GameMode == "ARAM")
            {
                if (Conflicts(stats.GameMode, mode) || Conflicts(stats.GameMode, afterMode) ||
                    Conflicts(queueId, afterQueueId) || Conflicts(stats.QueueId, queueId) ||
                    Conflicts(stats.QueueId, afterQueueId)) return;
            }
            stats.CanCompareArena &= mode == "CHERRY" && afterMode == "CHERRY" && queueId == afterQueueId &&
                (queueId == 0 || stats.QueueId == 0 || stats.QueueId == queueId);
            if (stats.CanCompareArena && stats.QueueId == 0) stats.QueueId = queueId;
            result.EndOfGame = stats;
            if (queue != null && afterQueue == queue &&
                LeagueRankedProgress.ReceiptMatches(stats, receipt))
                result.RankedReceipt = receipt;
        }

        private static bool Conflicts(string first, string second) =>
            !string.IsNullOrEmpty(first) && !string.IsNullOrEmpty(second) &&
                !string.Equals(first, second, StringComparison.Ordinal);

        private static bool Conflicts(int first, int second) => first > 0 && second > 0 && first != second;

        internal bool RecordRankedProgress(LeagueInsightSnapshot snapshot, LeagueClientSession session, string account)
        {
            if (snapshot?.RankedReceipt == null) return false;
            _rankedProgress.Record(LeagueQueueHistory.Platform(session), account, snapshot.EndOfGame, snapshot.RankedReceipt);
            return true;
        }

        internal void ProjectRankedProgress(LeagueInsightSnapshot snapshot, LeagueClientSession session, string account)
        {
            if (snapshot == null || (snapshot.Ranked == null && snapshot.RankedReceipt == null)) return;
            var platform = LeagueQueueHistory.Platform(session);
            if (platform == null) return;
            var currentQueue = snapshot.RankedReceipt?.QueueType;
            var estimates = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var queue in new[] { LeagueRankedProgress.Solo, LeagueRankedProgress.Flex })
            {
                var tier = queue == currentQueue ? snapshot.RankedReceipt.Tier :
                    snapshot.Ranked?.Queues?.FirstOrDefault(row => row?.QueueType == queue)?.Tier;
                var text = _rankedProgress.Describe(platform, account, queue, tier, queue == currentQueue);
                if (text != null) estimates.Add(queue, text);
            }
            snapshot.RankedEstimates = estimates;
        }

        private static bool QueueOwnerChanged(LeagueClientSession expected, LeagueClientSession current)
        {
            // Two unavailable probes still allow independent search-only data. An observed
            // boundary cannot be treated as continuous, even if discovery only fails on one side.
            if (expected == null || current == null) return expected != current;
            return !LeagueEncounterReplayService.SessionMatches(expected, current);
        }

        private static LeagueClientSession ReadQueueOwner(ILeagueClientAssetSessionSource source)
        {
            try { return source?.AssetSession; }
            catch (Exception) { return null; }
        }

        internal static long ParsePostgameScope(byte[] bytes, out string queueType, string requiredPhase = null) =>
            ParsePostgameScope(bytes, out queueType, out _, out _, requiredPhase);

        private static long ParsePostgameScope(byte[] bytes, out string queueType, out string gameMode, out int observedQueue,
            string requiredPhase = null)
        {
            queueType = null;
            gameMode = null;
            observedQueue = 0;
            if (bytes == null || bytes.Length == 0) return 0;
            try
            {
                var root = new JavaScriptSerializer().DeserializeObject(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>;
                object raw, id;
                var game = root != null && root.TryGetValue("gameData", out raw) ? raw as Dictionary<string, object> : null;
                object phase;
                if (root == null || !root.TryGetValue("phase", out phase) ||
                    !LeaguePostGameAutomationController.IsPostGamePhase(phase as string) ||
                    requiredPhase != null && !Equals(phase, requiredPhase) ||
                    game == null || !game.TryGetValue("gameId", out id) ||
                    !long.TryParse(Convert.ToString(id, System.Globalization.CultureInfo.InvariantCulture),
                        System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value) || value <= 0)
                    return 0;
                if (game.TryGetValue("queue", out raw) && raw is Dictionary<string, object> queue)
                {
                    if (queue.TryGetValue("gameMode", out raw)) gameMode = raw as string;
                    if (queue.TryGetValue("id", out id) && int.TryParse(Convert.ToString(id, System.Globalization.CultureInfo.InvariantCulture),
                        System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var queueId) && queueId > 0)
                    {
                        observedQueue = queueId;
                        var expected = LeagueRankedProgress.Queue(queueId);
                        if (!queue.TryGetValue("type", out raw) || (raw as string) == expected)
                            queueType = expected;
                    }
                }
                return value;
            }
            catch (ArgumentException) { return 0; }
            catch (InvalidOperationException) { return 0; }
        }

        internal static async Task<T> ReadGroupAsync<T>(Func<CancellationToken, Task<T>> read, CancellationToken token)
            where T : class
        {
            token.ThrowIfCancellationRequested();
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(3));
                try
                {
                    var result = await read(deadline.Token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    return deadline.IsCancellationRequested ? null : result;
                }
                catch (OperationCanceledException)
                {
                    token.ThrowIfCancellationRequested();
                    return null;
                }
                catch (Exception e)
                {
                    token.ThrowIfCancellationRequested();
                    AppLog.Info("League insight group unavailable: " + e.GetType().Name);
                    return null;
                }
            }
        }

        public Task<LeagueLpChangeNotice> ReadLpChangeAsync(CancellationToken cancellationToken)
        {
            return _ranked.ReadLpChangeAsync(cancellationToken);
        }
    }
}
