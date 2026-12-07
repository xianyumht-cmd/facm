using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FACM.AppHost;
using FACM.League;
using FACM.Services;

namespace FACM.AppHost.Modules
{
    internal sealed class LeagueClientModule : IFacmModule, ILeagueClientApi, ILeagueClientAssetSessionSource, ILeagueRiotAliasLookupApi, ILeagueSgpMatchHistoryApi, ILeagueSgpTaggedHistoryApi, ILeagueSgpPlayerChallengesApi, ILeagueSgpGsmApi, ILeagueSgpStatsEogApi, ILeagueMasteryReadApi, ILeagueClientWriteApi, ILeagueLobbyQuitApi, ILeagueGameflowReconnectWriteApi, ILeagueChampSelectActionWriteApi, ILeagueScopedChampSelectActionWriteApi, ILeaguePostGameWriteApi, ILeagueScopedPostGameWriteApi, ILeagueReplayWriteApi, ILeagueMatchmakingWriteApi, ILeagueScopedMatchmakingWriteApi, ILeagueLobbyRoomWriteApi, ILeagueLobbyRoomChoiceWriteApi, ILeagueLobbyCustomWriteApi, ILeagueSocialWriteApi, ILeagueConversationWriteApi, ILeagueFriendConversationWriteApi, ILeaguePostgameSocialWriteApi, ILeagueLobbyInviteWriteApi, ILeagueLobbyNoticeWriteApi, ILeagueChampSelectSideWriteApi, ILeaguePrivateChatWriteApi, ILeagueQuickMessageWriteApi, ILeagueTaggedPlayerNoticeWriteApi, ILeagueBenchSwapWriteApi, ILeagueScopedBenchSwapWriteApi, ILeagueAramRerollWriteApi, ILeagueChampionTradeWriteApi, ILeagueDraftSwapWriteApi, ILeagueChampSelectQuitWriteApi, ILeaguePresenceWriteApi, ILeagueScopedPresenceWriteApi, ILeagueProfileWriteApi, ILeagueRegaliaWriteApi, ILeagueChallengePreferencesWriteApi, ILeagueEmoteLoadoutWriteApi, ILeagueClientUxRepairWriteApi, ILeagueClientUxCrashRecoveryApi, ILeagueClientUxSettingsApi, ILeagueChampSelectMuteWriteApi
    {
        private static readonly IReadOnlyList<string> NoDependencies = Array.Empty<string>();
        internal SemaphoreSlim LobbyLifecycleGate { get; } = new SemaphoreSlim(1, 1);
        private readonly ILeagueClientSessionDiscovery _discovery;
        private LeagueClientSessionProvider _sessions;
        private LeagueClientApiClient _api;
        private LeagueRiotAliasLookupApiClient _riotAlias;
        private LeagueSgpMatchHistoryApiClient _sgpHistory;
        private LeagueClientWriteApiClient _writer;
        private LeaguePostGameWriteApiClient _postGameWriter;
        private LeagueReplayWriteApiClient _replayWriter;
        private LeagueMatchmakingWriteApiClient _matchmakingWriter;
        private LeagueChampSelectActionWriteApiClient _champSelectActionWriter;
        private LeagueBenchSwapWriteApiClient _benchSwapWriter;
        private LeagueChampSelectQuitWriteApiClient _champSelectQuitWriter;
        private LeagueChampSelectMuteWriteApiClient _champSelectMuteWriter;
        private LeagueInsightService _insights;
        private LeagueLootActionService _lootActions;
        private LeaguePresenceWriteApiClient _presenceWriter;
        private LeagueProfileWriteApiClient _profileWriter;
        private LeagueRegaliaWriteApiClient _regaliaWriter;
        private LeagueChallengePreferencesWriteApiClient _challengePreferencesWriter;
        private LeagueEmoteLoadoutWriteApiClient _emoteLoadoutWriter;
        private LeagueClientUxRepairWriteApiClient _uxRepairWriter;

        public LeagueClientModule() : this(new ResilientLeagueClientSessionDiscovery()) { }

        internal LeagueClientModule(ILeagueClientSessionDiscovery discovery)
        {
            _discovery = discovery ?? throw new ArgumentNullException(nameof(discovery));
        }

        public const string ModuleId = "league-client";
        public string Id { get { return ModuleId; } }
        public IReadOnlyList<string> Dependencies { get { return NoDependencies; } }

        public void Initialize()
        {
            if (_api != null) return;
            _sessions = new LeagueClientSessionProvider(_discovery);
            _api = new LeagueClientApiClient(_sessions);
            _riotAlias = new LeagueRiotAliasLookupApiClient(_sessions);
            _sgpHistory = new LeagueSgpMatchHistoryApiClient(_sessions, _api);
            _writer = new LeagueClientWriteApiClient(_sessions);
            _postGameWriter = new LeaguePostGameWriteApiClient(_sessions);
            _replayWriter = new LeagueReplayWriteApiClient(_sessions);
            _matchmakingWriter = new LeagueMatchmakingWriteApiClient(_sessions);
            _champSelectActionWriter = new LeagueChampSelectActionWriteApiClient(_sessions);
            _benchSwapWriter = new LeagueBenchSwapWriteApiClient(_sessions);
            _champSelectQuitWriter = new LeagueChampSelectQuitWriteApiClient(_sessions);
            _champSelectMuteWriter = new LeagueChampSelectMuteWriteApiClient(_sessions);
            _insights = new LeagueInsightService(_api);
            _lootActions = new LeagueLootActionService(_api, _matchmakingWriter, () => CurrentSession);
            _presenceWriter = new LeaguePresenceWriteApiClient(_sessions);
            _profileWriter = new LeagueProfileWriteApiClient(_sessions);
            _regaliaWriter = new LeagueRegaliaWriteApiClient(_sessions);
            _challengePreferencesWriter = new LeagueChallengePreferencesWriteApiClient(_sessions);
            _emoteLoadoutWriter = new LeagueEmoteLoadoutWriteApiClient(_sessions);
            _uxRepairWriter = new LeagueClientUxRepairWriteApiClient(_sessions, LobbyLifecycleGate);
            AppLog.Info("LeagueClient module initialized; local LCU session discovery is on-demand.");
        }

        internal Task<LeagueStartupProbeResult> ReadStartupDiagnosticAsync(CancellationToken token)
        {
            var api = _api;
            return api == null ? Task.FromResult(new LeagueStartupProbeResult(LeagueStartupProbeOutcome.Unavailable)) :
                api.ReadStartupDiagnosticAsync(token);
        }

        internal async Task<LeagueInsightSnapshot> ReadInsightsAsync(string phase, CancellationToken token)
        {
            var owner = _insights;
            if (!LeagueInsightService.IsApplicablePhase(phase)) return new LeagueInsightSnapshot();
            var session = CurrentSession;
            if (owner == null || session == null) return null;
            var before = await ReadInsightAccountAsync(token).ConfigureAwait(false);
            if (!LeagueDynamicMessageService.SafePuuid(before) || !LeagueEncounterReplayService.SessionMatches(session, CurrentSession)) return null;
            var snapshot = await owner.ReadAsync(phase, token, before).ConfigureAwait(false);
            var after = await ReadInsightAccountAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(owner, _insights) || !string.Equals(before, after, StringComparison.Ordinal) ||
                !LeagueEncounterReplayService.SessionMatches(session, CurrentSession)) return null;
            owner.RecordRankedProgress(snapshot, session, before);
            owner.ProjectRankedProgress(snapshot, session, before);
            if (snapshot != null) snapshot.PostgameReview = LeaguePostgameReviewContext.Create(session, before, snapshot.EndOfGame, phase);
            if (snapshot?.Rewards != null)
            {
                snapshot.Rewards.Owner = session; snapshot.Rewards.Account = before; snapshot.Rewards.Phase = phase;
                _lootActions?.MarkSpendingState(snapshot.Rewards);
            }
            return snapshot;
        }

        internal async Task<bool> ObserveRankedProgressAsync(LeagueClientSession session, CancellationToken token)
        {
            var owner = _insights;
            if (owner == null || LeagueQueueHistory.Platform(session) == null ||
                !LeagueEncounterReplayService.SessionMatches(session, CurrentSession)) return false;
            var before = await ReadInsightAccountAsync(token).ConfigureAwait(false);
            if (!LeagueDynamicMessageService.SafePuuid(before) ||
                !LeagueEncounterReplayService.SessionMatches(session, CurrentSession)) return false;
            var snapshot = new LeagueInsightSnapshot();
            await owner.ReadPostgameAsync(snapshot, true, token).ConfigureAwait(false);
            if (snapshot.RankedReceipt == null) return false;
            var after = await ReadInsightAccountAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return ReferenceEquals(owner, _insights) && string.Equals(before, after, StringComparison.Ordinal) &&
                LeagueEncounterReplayService.SessionMatches(session, CurrentSession) &&
                owner.RecordRankedProgress(snapshot, session, before);
        }

        internal Task<LeagueLootActionResult> ApplyLootActionAsync(LeagueRewardsOverview expected, LeagueLootAction action,
            LeagueRewardDetail selected, CancellationToken token, int recipeIndex = 0, int repeat = 0,
            IReadOnlyDictionary<int, int> materialSelection = null)
        {
            var owner = _lootActions;
            return owner == null ? Task.FromResult(new LeagueLootActionResult { State = "stale" }) :
                owner.ApplyAsync(expected, action, selected, token, recipeIndex, repeat, materialSelection);
        }

        internal async Task<bool> IsCurrentPostgameReviewAsync(LeaguePostgameReviewContext context, CancellationToken token)
        {
            if (context == null || !LeagueEncounterReplayService.SessionMatches(context.Owner, CurrentSession)) return false;
            var flow = LeagueInsightService.ReadGroupAsync(t => TryGetBytesAsync(LeagueLiveDataService.GameflowSessionPath, t), token);
            var account = ReadInsightAccountAsync(token, context.SelfId);
            await Task.WhenAll(flow, account).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return string.Equals(account.Result, context.Account, StringComparison.Ordinal) &&
                LeagueInsightService.ParsePostgameScope(flow.Result, out _, "EndOfGame") == context.GameId &&
                LeagueEncounterReplayService.SessionMatches(context.Owner, CurrentSession);
        }

        private async Task<string> ReadInsightAccountAsync(CancellationToken token, long expectedSummoner = 0)
        {
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(3));
                try
                {
                    var bytes = await TryGetBytesAsync("/lol-summoner/v1/current-summoner", deadline.Token).ConfigureAwait(false);
                    if (bytes == null || bytes.Length == 0) return null;
                    var root = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(
                        System.Text.Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>;
                    if (expectedSummoner > 0 && LeagueMatchTimelineParser.Number(root, "summonerId") != expectedSummoner) return null;
                    object value;
                    return root != null && root.TryGetValue("puuid", out value) ? value as string : null;
                }
                catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); return null; }
                catch (ArgumentException) { return null; }
                catch (InvalidOperationException) { return null; }
            }
        }

        public Task<byte[]> TryGetBytesAsync(string path, CancellationToken cancellationToken)
        {
            var api = _api;
            return api == null ? Task.FromResult<byte[]>(null) : api.TryGetBytesAsync(path, cancellationToken);
        }

        Task<byte[]> ILeagueRiotAliasLookupApi.TryLookupAsync(
            string gameName, string tagLine, CancellationToken cancellationToken)
        {
            var api = _riotAlias;
            return api == null ? Task.FromResult<byte[]>(null) :
                api.TryLookupAsync(gameName, tagLine, cancellationToken);
        }

        Task<byte[]> ILeagueMasteryReadApi.TryGetMasteryTopAsync(LeagueClientSession expected,
            string targetPuuid, CancellationToken token)
        {
            var api = _api;
            return api == null ? Task.FromResult<byte[]>(null) : api.TryGetMasteryTopAsync(expected, targetPuuid, token);
        }

        Task<byte[]> ILeagueSgpPlayerChallengesApi.TryGetChallengesAsync(string targetPuuid,
            CancellationToken token, string serverId)
        {
            var api = _sgpHistory;
            return api == null ? Task.FromResult<byte[]>(null) : api.TryGetChallengesAsync(targetPuuid, token, serverId);
        }

        Task<byte[]> ILeagueSgpMatchHistoryApi.TryGetSummaryAsync(
            string targetPuuid, int startIndex, int count, CancellationToken cancellationToken, string serverId)
        {
            var api = _sgpHistory;
            return api == null ? Task.FromResult<byte[]>(null) :
                api.TryGetSummaryAsync(targetPuuid, startIndex, count, cancellationToken, serverId);
        }

        Task<byte[]> ILeagueSgpTaggedHistoryApi.TryGetTaggedSummaryAsync(
            string targetPuuid, int startIndex, int count, CancellationToken token, string serverId, string tag)
        {
            var api = _sgpHistory;
            return api == null ? Task.FromResult<byte[]>(null) :
                api.TryGetTaggedSummaryAsync(targetPuuid, startIndex, count, token, serverId, tag);
        }

        Task<byte[]> ILeagueSgpMatchHistoryApi.TryGetGameSummaryAsync(long gameId, CancellationToken token, string serverId)
        {
            var api = _sgpHistory;
            return api == null ? Task.FromResult<byte[]>(null) : api.TryGetGameSummaryAsync(gameId, token, serverId);
        }

        Task<byte[]> ILeagueSgpMatchHistoryApi.TryGetGameDetailsAsync(long gameId, CancellationToken token, string serverId)
        {
            var api = _sgpHistory;
            return api == null ? Task.FromResult<byte[]>(null) : api.TryGetGameDetailsAsync(gameId, token, serverId);
        }

        Task<byte[]> ILeagueSgpMatchHistoryApi.TryGetSummonerAsync(string puuid, CancellationToken token, string serverId)
        {
            var api = _sgpHistory;
            return api == null ? Task.FromResult<byte[]>(null) : api.TryGetSummonerAsync(puuid, token, serverId);
        }

        Task<byte[]> ILeagueSgpGsmApi.TryGetGsmByPuuidAsync(string puuid, CancellationToken token)
        {
            return _sgpHistory == null ? Task.FromResult<byte[]>(null) :
                _sgpHistory.TryGetGsmByPuuidAsync(puuid, token);
        }

        Task<byte[]> ILeagueSgpGsmApi.TryGetGsmByGameIdAsync(long gameId, CancellationToken token)
        {
            return _sgpHistory == null ? Task.FromResult<byte[]>(null) :
                _sgpHistory.TryGetGsmByGameIdAsync(gameId, token);
        }

        Task<byte[]> ILeagueSgpStatsEogApi.TryGetStatsEogAsync(long gameId, string puuid, CancellationToken token)
        {
            return _sgpHistory == null ? Task.FromResult<byte[]>(null) :
                _sgpHistory.TryGetStatsEogAsync(gameId, puuid, token);
        }

        public Task<LeagueClientWriteResponse> TrySendJsonAsync(string method, string path, string json, CancellationToken cancellationToken)
        {
            var writer = _writer;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) : writer.TrySendJsonAsync(method, path, json, cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeagueLobbyQuitApi.TryQuitLobbyAsync(
            LeagueClientSession expected, CancellationToken token)
        {
            var writer = _writer;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) : writer.TryQuitLobbyAsync(expected, token);
        }

        Task<LeagueClientWriteResponse> ILeagueGameflowReconnectWriteApi.TryReconnectAsync(
            LeagueClientSession expected, CancellationToken cancellationToken)
        {
            var writer = _writer;
            return writer == null
                ? Task.FromResult<LeagueClientWriteResponse>(null)
                : writer.TryReconnectAsync(expected, cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeaguePostGameWriteApi.TrySendAsync(string method, string path, string json, CancellationToken cancellationToken)
        {
            var writer = _postGameWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) : writer.TrySendAsync(method, path, json, cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeagueScopedPostGameWriteApi.TrySendAsync(
            string method, string path, string json, LeagueClientSession expected, CancellationToken cancellationToken)
        {
            var writer = _postGameWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                writer.TrySendAsync(method, path, json, expected, cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeagueReplayWriteApi.TryCreateMetadataAsync(
            LeagueClientSession session, LeaguePlayerMatchSummary match, string gameVersion, CancellationToken token)
        {
            return _replayWriter == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                _replayWriter.TryCreateMetadataAsync(session, match, gameVersion, token);
        }

        Task<LeagueClientWriteResponse> ILeagueReplayWriteApi.TryReplayAsync(
            LeagueClientSession session, long gameId, bool watch, CancellationToken token)
        {
            return _replayWriter == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                _replayWriter.TryReplayAsync(session, gameId, watch, token);
        }

        Task<LeagueClientWriteResponse> ILeagueMatchmakingWriteApi.TrySendAsync(string method, string path, CancellationToken cancellationToken)
        {
            var writer = _matchmakingWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) : writer.TrySendAsync(method, path, cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeagueScopedMatchmakingWriteApi.TrySendScopedAsync(string method,
            string path, LeagueClientSession expected, CancellationToken token)
        {
            var writer = _matchmakingWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                writer.TrySendScopedAsync(method, path, expected, token);
        }

        Task<LeagueClientWriteResponse> ILeagueScopedMatchmakingWriteApi.TrySendScopedNoticeAsync(string conversationId,
            string message, LeagueClientSession expected, CancellationToken token)
        {
            var writer = _matchmakingWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                writer.TrySendScopedNoticeAsync(conversationId, message, expected, token);
        }

        Task<LeagueClientWriteResponse> ILeagueLobbyRoomWriteApi.TryApplyRoomAsync(LeagueLobbyRoomAction action,
            long value, LeagueClientSession expected, CancellationToken token)
        {
            var writer = _matchmakingWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                writer.TryApplyRoomAsync(action, value, expected, token);
        }

        Task<LeagueClientWriteResponse> ILeagueLobbyCustomWriteApi.TryCreateCustomAsync(LeagueLobbyRoomAction action, long value,
            LeagueLobbyCustomOptions options, LeagueClientSession expected, CancellationToken token)
        {
            var writer = _matchmakingWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                writer.TryCreateCustomAsync(action, value, options, expected, token);
        }

        Task<LeagueClientWriteResponse> ILeagueLobbyRoomChoiceWriteApi.TryApplyRoomChoiceAsync(LeagueLobbyRoomSnapshot snapshot,
            LeagueLobbyRoomAction action, long value, string uuid, CancellationToken token)
        {
            var writer = _matchmakingWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                writer.TryApplyRoomChoiceAsync(snapshot, action, value, uuid, token);
        }

        Task<LeagueClientWriteResponse> ILeagueConversationWriteApi.TryApplyConversationAsync(LeagueConversationSnapshot expected,
            LeagueConversationAction action, string id, string message, CancellationToken token)
        {
            var writer = _matchmakingWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                writer.TryApplyConversationAsync(expected, action, id, message, token);
        }

        Task<LeagueClientWriteResponse> ILeaguePostgameSocialWriteApi.TryApplyPostgameSocialAsync(LeaguePostgameSocialSnapshot snapshot,
            int index, LeaguePostgameSocialAction action, string[] categories, string comment, CancellationToken token)
        {
            return _matchmakingWriter?.TryApplyPostgameSocialAsync(snapshot, index, action, categories, comment, token)
                ?? Task.FromResult<LeagueClientWriteResponse>(null);
        }

        Task<LeagueClientWriteResponse> ILeagueFriendConversationWriteApi.TryCreateFriendConversationAsync(
            LeagueFriendConversation target, CancellationToken token)
        {
            var writer = _matchmakingWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                writer.TryCreateFriendConversationAsync(target, token);
        }

        Task<LeagueClientWriteResponse> ILeagueSocialWriteApi.TryApplySocialAsync(LeagueSocialSnapshot expected,
            LeagueSocialAction action, int index, int group, string text, CancellationToken token)
        {
            var writer = _matchmakingWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                writer.TryApplySocialAsync(expected, action, index, group, text, token);
        }

        Task<LeagueClientWriteResponse> ILeagueLobbyInviteWriteApi.TryInviteAsync(long summonerId, CancellationToken cancellationToken)
        {
            var writer = _matchmakingWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) : writer.TryInviteAsync(summonerId, cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeagueLobbyNoticeWriteApi.TrySendNoticeAsync(
            string conversationId, string message, CancellationToken cancellationToken)
        {
            var writer = _matchmakingWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                writer.TrySendNoticeAsync(conversationId, message, cancellationToken);
        }

        internal LeagueClientSession CurrentSession { get { return _sessions?.GetSession(); } }
        internal LeagueClientSession CachedSession { get { return _sessions?.TryGetCachedSession(); } }
        LeagueClientSession ILeagueClientAssetSessionSource.AssetSession => CurrentSession;

        Task<LeagueClientWriteResponse> ILeaguePrivateChatWriteApi.TryReplyAsync(LeagueClientSession session,
            string conversationId, string text, CancellationToken token)
        {
            return _matchmakingWriter == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                _matchmakingWriter.TryReplyAsync(session, conversationId, text, token);
        }

        Task<LeagueClientWriteResponse> ILeagueQuickMessageWriteApi.TrySendQuickMessageAsync(
            LeagueClientSession session, string conversationId, string message, CancellationToken token)
        {
            var writer = _matchmakingWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                writer.TrySendQuickMessageAsync(session, conversationId, message, token);
        }

        Task<LeagueClientWriteResponse> ILeagueTaggedPlayerNoticeWriteApi.TrySendTaggedNoticeAsync(
            LeagueClientSession session, string conversationId, string message, CancellationToken token)
        {
            return _matchmakingWriter == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                _matchmakingWriter.TrySendTaggedNoticeAsync(session, conversationId, message, token);
        }

        Task<LeagueClientWriteResponse> ILeagueChampSelectSideWriteApi.TrySendSideAsync(
            string conversationId, string message, bool visibleToTeam, CancellationToken cancellationToken)
        {
            var writer = _matchmakingWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                writer.TrySendSideAsync(conversationId, message, visibleToTeam, cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeagueChampSelectActionWriteApi.TryApplyAsync(
            string actionType, int actionId, int championId, bool completed, CancellationToken cancellationToken)
        {
            var writer = _champSelectActionWriter;
            return writer == null
                ? Task.FromResult<LeagueClientWriteResponse>(null)
                : writer.TryApplyAsync(actionType, actionId, championId, completed, cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeagueChampSelectActionWriteApi.TryIntentAsync(
            int actionId, int championId, CancellationToken cancellationToken)
        {
            var writer = _champSelectActionWriter;
            return writer == null
                ? Task.FromResult<LeagueClientWriteResponse>(null)
                : writer.TryIntentAsync(actionId, championId, cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeagueScopedChampSelectActionWriteApi.TryApplyAsync(
            string actionType, int actionId, int championId, bool completed, LeagueClientSession expected, CancellationToken token)
        {
            var writer = _champSelectActionWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                writer.TryApplyAsync(actionType, actionId, championId, completed, expected, token);
        }

        Task<LeagueClientWriteResponse> ILeagueScopedChampSelectActionWriteApi.TryIntentAsync(
            int actionId, int championId, LeagueClientSession expected, CancellationToken token)
        {
            var writer = _champSelectActionWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                writer.TryIntentAsync(actionId, championId, expected, token);
        }

        Task<LeagueClientWriteResponse> ILeagueBenchSwapWriteApi.TrySwapAsync(int championId, LeagueBenchSwapRoute route, CancellationToken cancellationToken)
        {
            var writer = _benchSwapWriter;
            return writer == null
                ? Task.FromResult<LeagueClientWriteResponse>(null)
                : writer.TrySwapAsync(championId, route, cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeagueScopedBenchSwapWriteApi.TrySwapAsync(int championId,
            LeagueBenchSwapRoute route, LeagueClientSession expected, CancellationToken token)
        {
            var writer = _benchSwapWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                writer.TrySwapAsync(championId, route, expected, token);
        }

        Task<LeagueClientWriteResponse> ILeagueDraftSwapWriteApi.TryHandleSwapAsync(LeagueDraftSwapKind kind,
            int id, LeagueDraftSwapAction action, LeagueClientSession expected, CancellationToken token)
        {
            var writer = _benchSwapWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                writer.TryHandleSwapAsync(kind, id, action, expected, token);
        }

        Task<LeagueClientWriteResponse> ILeagueAramRerollWriteApi.TryRerollAsync(LeagueClientSession expected, CancellationToken token)
        {
            var writer = _benchSwapWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) : writer.TryRerollAsync(expected, token);
        }

        Task<LeagueClientWriteResponse> ILeagueChampionTradeWriteApi.TryAnswerAsync(
            int tradeId, bool accept, CancellationToken cancellationToken)
        {
            var writer = _benchSwapWriter;
            return writer == null
                ? Task.FromResult<LeagueClientWriteResponse>(null)
                : writer.TryAnswerAsync(tradeId, accept, cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeagueChampSelectQuitWriteApi.TryQuitAsync(CancellationToken cancellationToken)
        {
            var writer = _champSelectQuitWriter;
            return writer == null
                ? Task.FromResult<LeagueClientWriteResponse>(null)
                : writer.TryQuitAsync(cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeagueChampSelectMuteWriteApi.TryToggleAsync(
            string identityJson, LeagueClientSession expected, CancellationToken cancellationToken)
        {
            var writer = _champSelectMuteWriter;
            return writer == null
                ? Task.FromResult<LeagueClientWriteResponse>(null)
                : writer.TryToggleAsync(identityJson, expected, cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeagueChampSelectQuitWriteApi.TryRequestLobbyAsync(CancellationToken cancellationToken)
        {
            var writer = _champSelectQuitWriter;
            return writer == null
                ? Task.FromResult<LeagueClientWriteResponse>(null)
                : writer.TryRequestLobbyAsync(cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeaguePresenceWriteApi.TrySetPresenceAsync(string json, CancellationToken cancellationToken)
        {
            var writer = _presenceWriter;
            return writer == null
                ? Task.FromResult<LeagueClientWriteResponse>(null)
                : writer.TrySetPresenceAsync(json, cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeagueScopedPresenceWriteApi.TrySetPresenceAsync(
            string json, LeagueClientSession expected, CancellationToken cancellationToken)
        {
            var writer = _presenceWriter;
            return writer == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                writer.TrySetPresenceAsync(json, expected, cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeagueProfileWriteApi.TrySetSummonerProfileAsync(string json, CancellationToken cancellationToken)
        {
            var writer = _profileWriter;
            return writer == null
                ? Task.FromResult<LeagueClientWriteResponse>(null)
                : writer.TrySetSummonerProfileAsync(json, cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeagueRegaliaWriteApi.TrySetRegaliaAsync(string json, CancellationToken cancellationToken)
        {
            var writer = _regaliaWriter;
            return writer == null
                ? Task.FromResult<LeagueClientWriteResponse>(null)
                : writer.TrySetRegaliaAsync(json, cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeagueChallengePreferencesWriteApi.TryUpdatePlayerPreferencesAsync(
            string json,
            CancellationToken cancellationToken)
        {
            var writer = _challengePreferencesWriter;
            return writer == null
                ? Task.FromResult<LeagueClientWriteResponse>(null)
                : writer.TryUpdatePlayerPreferencesAsync(json, cancellationToken);
        }

        Task<LeagueClientWriteResponse> ILeagueEmoteLoadoutWriteApi.TryPatchEmotesAsync(
            string loadoutId,
            string json,
            CancellationToken cancellationToken)
        {
            var writer = _emoteLoadoutWriter;
            return writer == null
                ? Task.FromResult<LeagueClientWriteResponse>(null)
                : writer.TryPatchEmotesAsync(loadoutId, json, cancellationToken);
        }

        Task<LeagueGameRepairResult> ILeagueClientUxRepairWriteApi.TryRestartUxAsync(CancellationToken cancellationToken)
        {
            var writer = _uxRepairWriter;
            return writer == null
                ? Task.FromResult(LeagueClientUxRecovery.Result("unavailable"))
                : writer.TryRestartUxAsync(cancellationToken);
        }

        Task<LeagueGameRepairResult> ILeagueClientUxCrashRecoveryApi.WatchForUxCrashAsync(CancellationToken token)
        {
            return _uxRepairWriter?.WatchForUxCrashAsync(token) ??
                Task.FromResult(LeagueClientUxRecovery.Result("unavailable"));
        }

        Task<LeagueGameRepairResult> ILeagueClientUxSettingsApi.ApplyUxSettingAsync(string action, CancellationToken token)
        {
            var writer = _uxRepairWriter;
            return writer == null ? Task.FromResult(new LeagueGameRepairResult { State = "unavailable", Message = "客户端未连接" }) :
                writer.ApplyUxSettingAsync(action, token);
        }

        public void Dispose()
        {
            var uxRepairWriter = _uxRepairWriter;
            var emoteLoadoutWriter = _emoteLoadoutWriter;
            var challengePreferencesWriter = _challengePreferencesWriter;
            var regaliaWriter = _regaliaWriter;
            var profileWriter = _profileWriter;
            var presenceWriter = _presenceWriter;
            var benchSwapWriter = _benchSwapWriter;
            var champSelectQuitWriter = _champSelectQuitWriter;
            var champSelectMuteWriter = _champSelectMuteWriter;
            var matchmakingWriter = _matchmakingWriter;
            var champSelectActionWriter = _champSelectActionWriter;
            var postGameWriter = _postGameWriter;
            var replayWriter = _replayWriter;
            var writer = _writer;
            var api = _api;
            var riotAlias = _riotAlias;
            var sgpHistory = _sgpHistory;
            _uxRepairWriter = null;
            _emoteLoadoutWriter = null;
            _challengePreferencesWriter = null;
            _regaliaWriter = null;
            _profileWriter = null;
            _presenceWriter = null;
            _benchSwapWriter = null;
            _champSelectQuitWriter = null;
            _champSelectMuteWriter = null;
            _insights = null;
            _lootActions = null;
            _matchmakingWriter = null;
            _champSelectActionWriter = null;
            _postGameWriter = null;
            _replayWriter = null;
            _writer = null;
            _api = null;
            _riotAlias = null;
            _sgpHistory = null;
            _sessions = null;
            if (uxRepairWriter != null) uxRepairWriter.Dispose();
            if (emoteLoadoutWriter != null) emoteLoadoutWriter.Dispose();
            if (challengePreferencesWriter != null) challengePreferencesWriter.Dispose();
            if (regaliaWriter != null) regaliaWriter.Dispose();
            if (profileWriter != null) profileWriter.Dispose();
            if (presenceWriter != null) presenceWriter.Dispose();
            if (benchSwapWriter != null) benchSwapWriter.Dispose();
            if (champSelectQuitWriter != null) champSelectQuitWriter.Dispose();
            if (champSelectMuteWriter != null) champSelectMuteWriter.Dispose();
            if (matchmakingWriter != null) matchmakingWriter.Dispose();
            if (champSelectActionWriter != null) champSelectActionWriter.Dispose();
            if (postGameWriter != null) postGameWriter.Dispose();
            if (replayWriter != null) replayWriter.Dispose();
            if (writer != null) writer.Dispose();
            if (api != null) api.Dispose();
            if (riotAlias != null) riotAlias.Dispose();
            if (sgpHistory != null) sgpHistory.Dispose();
        }
    }
}
