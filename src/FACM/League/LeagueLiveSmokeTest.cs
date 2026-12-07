using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FACM.Performance;

namespace FACM.League
{
    internal static class LeagueLiveSmokeTest
    {
        public static void Validate()
        {
            ValidateChampSelectAndCurrentGameParsing();
            ValidateCurrentMayhemBenchShape();
            ValidateTeamBuilderFallback();
            ValidatePartialAllyProjection();
            ValidateBenchQuickPick();
            ValidateSubsetCardAndBenchChoice();
            ValidateReroll();
            ValidateDraftSwaps();
            ValidateDraftSwapClear();
            ValidateDraftSwapProposals();
            ValidateMasteryBenchChoice();
            ValidatePollingBudget();
            ValidateCancellation();
            ValidateSgpLiveTeamEnrichment();
            LeagueLiveScoresSmokeTest.Validate();
            LeagueHighlightSmokeTest.Validate();
            ValidateCurrentMayhemGuideContext();
            if (!LeagueLiveUiBridge.HasTrayAccessForSmokeTest())
                throw new InvalidOperationException("League Live tray bridge lost MainForm tray access.");
        }

        private static void ValidateChampSelectAndCurrentGameParsing()
        {
            var champSelect = "{\"gameId\":123456,\"queueId\":420,\"localPlayerCellId\":1,\"benchEnabled\":true,\"benchChampionIds\":[266,55]," +
                "\"timer\":{\"phase\":\"BAN_PICK\",\"adjustedTimeLeftInPhase\":25000,\"totalTimeInPhase\":30000}," +
                "\"bans\":{\"myTeamBans\":[11,22],\"theirTeamBans\":[33]}," +
                "\"myTeam\":[" +
                "{\"cellId\":0,\"championId\":10,\"championPickIntent\":0,\"gameName\":\"Ally\",\"tagLine\":\"CQ100\",\"puuid\":\"ally-puuid\",\"assignedPosition\":\"TOP\",\"spell1Id\":4,\"spell2Id\":12,\"summonerId\":100}," +
                "{\"cellId\":1,\"championId\":22,\"championPickIntent\":99,\"gameName\":\"Me\",\"tagLine\":\"CQ100\",\"puuid\":\"local-puuid\",\"assignedPosition\":\"BOTTOM\",\"spell1Id\":4,\"spell2Id\":7,\"summonerId\":101}]," +
                "\"theirTeam\":[{\"cellId\":5,\"championId\":55,\"championPickIntent\":0,\"assignedPosition\":\"MIDDLE\",\"summonerId\":201}]," +
                "\"actions\":[[{\"actorCellId\":1,\"championId\":99,\"completed\":false,\"isInProgress\":true,\"type\":\"pick\"}]]}";

            var currentGame = "{\"phase\":\"InProgress\",\"map\":{\"id\":11,\"name\":\"Summoner's Rift\",\"gameMode\":\"CLASSIC\",\"gameModeName\":\"Classic\"}," +
                "\"gameData\":{\"gameId\":123456,\"queue\":{\"id\":420,\"name\":\"Ranked Solo\",\"gameMode\":\"CLASSIC\"}," +
                "\"teamOne\":[{\"championId\":22,\"puuid\":\"local-puuid\",\"summonerId\":101,\"summonerName\":\"Me\",\"selectedPosition\":\"BOTTOM\",\"selectedRole\":\"DUO_CARRY\"}]," +
                "\"teamTwo\":[{\"championId\":55,\"puuid\":\"enemy-puuid\",\"summonerId\":201,\"summonerName\":\"Enemy\",\"selectedPosition\":\"MIDDLE\",\"selectedRole\":\"SOLO\"}]}}";

            var api = new FixtureApi("ChampSelect", champSelect, currentGame);
            var budgets = new PerformanceBudgetProvider();
            var service = new LeagueLiveDataService(api, budgets);

            var select = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(select != null && select.Connected, "League Live Champ Select did not connect.");
            Require(select.Activity == LeagueActivityLevel.ChampSelect && budgets.Current.Name == "champ-select", "League Live did not preserve Champ Select performance budget.");
            Require(select.GameId == 123456 && select.QueueId == 420 && select.LocalPlayerCellId == 1, "Champ Select session identity did not parse.");
            Require(select.TimerPhase == "BAN_PICK" && select.TimerMillisecondsLeft == 25000, "Champ Select timer did not parse.");
            Require(select.AllyBans.Count == 2 && select.EnemyBans.Count == 1, "Champ Select bans did not parse.");
            Require(select.BenchEnabled && select.BenchChampionIds.SequenceEqual(new[] { 266, 55 }), "Legacy benchChampionIds fallback did not parse.");
            Require(select.BenchSwapRoute == LeagueBenchSwapRoute.Legacy, "Missing isLegacyChampSelect must default to the legacy route.");
            Require(select.Players.Count == 3, "Champ Select teams did not parse expected rows.");
            Require(select.Players.Exists(row => row.IsLocalPlayer && row.PuuId == "local-puuid" && row.ChampionId == 22 && row.ChampionPickIntent == 99), "Champ Select local player was not resolved by localPlayerCellId.");
            Require(select.LocalActionType == "pick" && select.LocalActionChampionId == 99, "Champ Select active local action did not parse.");
            Require(api.Paths.Count == 2 && api.Paths[0] == LeagueDashboardPhaseService.PhasePath && api.Paths[1] == LeagueLiveDataService.ChampSelectSessionPath, "Champ Select refresh must remain one phase request plus one session request.");
            Require(!api.Paths.Exists(path => path.IndexOf("match-history", StringComparison.OrdinalIgnoreCase) >= 0), "League Live must not fan out into match history.");

            var bench = service.ParseBenchState(Encoding.UTF8.GetBytes(champSelect));
            Require(bench.SessionAvailable && bench.BenchEnabled, "Bench state did not retain availability flags.");
            Require(bench.LocalPlayerCellId == 1 && bench.LocalChampionId == 22, "Bench state did not resolve the local champion.");
            Require(bench.ChampionIds.SequenceEqual(new[] { 266, 55 }), "Legacy bench ids did not preserve client order.");
            Require(bench.TimerPhase == "BAN_PICK" && bench.TimerMillisecondsLeft == 25000, "Bench-compatible draft projection lost the timer.");
            Require(bench.TimerSample != null && !bench.TimerSample.Precise && bench.TimerPayloadPresent,
                "Missing source epoch must retain only coarse timer evidence.");
            var compatibleTimer = LeagueLiveDataService.ParseBenchPayload(Encoding.UTF8.GetBytes(
                "{\"gameId\":123456,\"queueId\":420,\"localPlayerCellId\":1}"));
            LeagueLiveDataService.MergeObservedTimer(bench, compatibleTimer);
            Require(ReferenceEquals(compatibleTimer.TimerSample, bench.TimerSample),
                "Compatible draft lost the original immutable timer sample.");
            var differentTimer = LeagueLiveDataService.ParseBenchPayload(Encoding.UTF8.GetBytes(
                "{\"gameId\":123457,\"queueId\":420,\"localPlayerCellId\":1}"));
            LeagueLiveDataService.MergeObservedTimer(bench, differentTimer);
            Require(differentTimer.TimerSample == null, "Different draft received earlier timer evidence.");
            const string identity = "{\"gameId\":123456,\"queueId\":420,\"localPlayerCellId\":1,";
            const string firstActions = "\"actions\":[[{\"id\":1,\"completed\":false}],[{\"id\":2,\"completed\":false}]]";
            const string nextActions = "\"actions\":[[{\"id\":1,\"completed\":true}],[{\"id\":2,\"completed\":false}]]";
            var epoch = (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - 100)
                .ToString(System.Globalization.CultureInfo.InvariantCulture);
            var earlierTimer = LeagueLiveDataService.ParseBenchPayload(Encoding.UTF8.GetBytes(identity + firstActions +
                ",\"timer\":{\"phase\":\"BAN_PICK\",\"adjustedTimeLeftInPhase\":20000,\"internalNowInEpochMs\":" + epoch + "}}"));
            var sameSetTimer = LeagueLiveDataService.ParseBenchPayload(Encoding.UTF8.GetBytes(identity + firstActions + "}"));
            var laterSetTimer = LeagueLiveDataService.ParseBenchPayload(Encoding.UTF8.GetBytes(identity + nextActions + "}"));
            var invalidSetTimer = LeagueLiveDataService.ParseBenchPayload(Encoding.UTF8.GetBytes(identity + "\"actions\":null}"));
            LeagueLiveDataService.MergeObservedTimer(earlierTimer, sameSetTimer);
            LeagueLiveDataService.MergeObservedTimer(earlierTimer, laterSetTimer);
            LeagueLiveDataService.MergeObservedTimer(earlierTimer, invalidSetTimer);
            Require(earlierTimer.TimerSample != null && ReferenceEquals(sameSetTimer.TimerSample, earlierTimer.TimerSample) &&
                laterSetTimer.TimerSample == null && invalidSetTimer.TimerSample == null,
                "Compatibility timer crossed a changed or explicitly malformed action set.");
            var inferredOnly = LeagueLiveDataService.ParseBenchPayload(Encoding.UTF8.GetBytes(
                "{\"gameId\":123456,\"queueId\":420,\"localPlayerCellId\":1}"));
            LeagueLiveDataService.MergeObservedTimer(earlierTimer, inferredOnly);
            Require(sameSetTimer.TimerPhase == null && sameSetTimer.DraftMutationDeadlineUtcMs == null &&
                LeagueChampSelectVoiceReminder.ResolveVoicePhase(earlierTimer, earlierTimer.TimerSample) == "BAN_PICK" &&
                LeagueChampSelectVoiceReminder.ResolveVoicePhase(sameSetTimer, sameSetTimer.TimerSample) == "BAN_PICK" &&
                ReferenceEquals(inferredOnly.TimerSample, earlierTimer.TimerSample) &&
                LeagueChampSelectVoiceReminder.ResolveVoicePhase(inferredOnly, inferredOnly.TimerSample) == null &&
                LeagueChampSelectVoiceReminder.ResolveVoicePhase(laterSetTimer, earlierTimer.TimerSample) == null,
                "Voice compatibility must require a matching action set without populating the direct or mutation timer.");

            foreach (var payload in new[] { "null", "{\"phase\":\"BAN_PICK\",\"isInfinite\":true,\"adjustedTimeLeftInPhase\":10000}",
                "{\"phase\":\"UNKNOWN\",\"adjustedTimeLeftInPhase\":10000}" })
            {
                var invalidTimer = LeagueLiveDataService.ParseBenchPayload(Encoding.UTF8.GetBytes(
                    "{\"gameId\":123456,\"queueId\":420,\"localPlayerCellId\":1,\"timer\":" + payload + "}"));
                LeagueLiveDataService.MergeObservedTimer(bench, invalidTimer);
                Require(invalidTimer.TimerSample == null && invalidTimer.TimerPayloadPresent,
                    "Explicit invalid or infinite timer incorrectly fell back to previous evidence.");
            }
            Require(bench.AllyBans.SequenceEqual(new[] { 11, 22 }) && bench.EnemyBans.SequenceEqual(new[] { 33 }), "Bench-compatible draft projection lost bans.");
            Require(bench.Players.Count == 3 && bench.Players.Exists(row => row.IsLocalPlayer && row.AccountName == "Me#CQ100"),
                "Bench-compatible draft projection lost team rows or local identity.");

            api.Phase = "InProgress";
            api.Paths.Clear();
            var game = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(game != null && game.Activity == LeagueActivityLevel.InGame && budgets.Current.Name == "in-game", "League Live did not enter in-game performance budget.");
            Require(game.GameId == 123456 && game.MapId == 11 && game.QueueId == 420, "Current Game identifiers did not parse.");
            Require(game.MapName == "Summoner's Rift" && game.GameMode == "Classic" && game.QueueName == "Ranked Solo", "Current Game map/mode/queue did not parse.");
            Require(game.Players.Count == 2, "Current Game teams did not parse.");
            Require(game.Players.Exists(row => row.IsLocalPlayer && row.PuuId == "local-puuid" && row.ChampionId == 22),
                "Existing read-only consumers need the draft identity to find their cached recommendation.");
            Require(api.Paths.Count == 2 && api.Paths[0] == LeagueDashboardPhaseService.PhasePath && api.Paths[1] == LeagueLiveDataService.GameflowSessionPath, "In-game refresh must remain one phase request plus one gameflow-session request.");
            var currentRoster = service.RefreshAsync(CancellationToken.None, useDraftIdentityHint: false).GetAwaiter().GetResult();
            Require(currentRoster.Players.All(row => !row.IsLocalPlayer), "The live roster must wait for a verified current account.");
        }

        private static void ValidateCurrentMayhemBenchShape()
        {
            var mayhem = "{\"gameId\":500861493625,\"queueId\":2400,\"gameMode\":\"KIWI\",\"localPlayerCellId\":2,\"benchEnabled\":true," +
                         "\"isLegacyChampSelect\":false,\"benchChampionIds\":[]," +
                         "\"benchChampions\":[{\"championId\":266},{\"championId\":55},{\"championId\":266}]," +
                         "\"myTeam\":[{\"cellId\":2,\"championId\":58}]}";
            var service = new LeagueLiveDataService(new FixtureApi("ChampSelect", mayhem, "{}"), new PerformanceBudgetProvider());
            var state = service.ParseBenchState(Encoding.UTF8.GetBytes(mayhem));
            Require(state.SessionAvailable && state.BenchEnabled, "Mayhem bench session was not recognized.");
            Require(state.QueueId == 2400 && string.Equals(state.GameMode, "KIWI", StringComparison.OrdinalIgnoreCase),
                "Mayhem bench queue/mode context did not parse.");
            Require(LeagueQueueModePolicy.IsAramMayhem(state.QueueId, state.GameMode),
                "Parsed global Mayhem context did not reach the shared mode policy.");
            Require(state.ChampionIds.SequenceEqual(new[] { 266, 55 }), "Mayhem benchChampions did not parse/deduplicate in client order.");
            Require(state.LocalChampionId == 58, "Mayhem local champion did not parse.");
            Require(state.SwapRoute == LeagueBenchSwapRoute.TeamBuilder, "Mayhem isLegacyChampSelect=false did not select Team Builder route.");
            Require(service.LastBenchSwapRouteForQuickPick == LeagueBenchSwapRoute.TeamBuilder, "Observed Mayhem route was not retained for the click path.");
        }

        private static void ValidateTeamBuilderFallback()
        {
            var generic = "{\"queueId\":3270,\"gameMode\":\"KIWI\",\"localPlayerCellId\":1,\"benchEnabled\":true,\"isLegacyChampSelect\":false,\"benchChampions\":[],\"myTeam\":[{\"cellId\":1,\"championId\":34}]}";
            var teamBuilder = "{\"localPlayerCellId\":1,\"benchEnabled\":true,\"benchChampions\":[{\"championId\":55},{\"championId\":99}],\"myTeam\":[{\"cellId\":1,\"championId\":34}]}";
            var api = new TeamBuilderFallbackApi(generic, teamBuilder);
            var service = new LeagueLiveDataService(api, new PerformanceBudgetProvider());
            var state = service.RefreshBenchAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(state.SessionAvailable && state.BenchEnabled, "Team Builder fallback did not return a bench session.");
            Require(state.QueueId == 3270 && string.Equals(state.GameMode, "KIWI", StringComparison.OrdinalIgnoreCase),
                "Team Builder fallback lost Tencent queue/mode context from the generic session.");
            Require(LeagueQueueModePolicy.IsAramMayhem(state.QueueId, state.GameMode),
                "Team Builder fallback no longer resolves as Tencent ARAM Mayhem.");
            Require(state.ChampionIds.SequenceEqual(new[] { 55, 99 }), "Team Builder fallback did not recover bench champions.");
            Require(state.SwapRoute == LeagueBenchSwapRoute.TeamBuilder, "Team Builder fallback lost its write route.");
            Require(api.GenericReads == 1 && api.TeamBuilderReads == 1, "Team Builder fallback must be narrow and bounded to one extra GET.");
        }

        private static void ValidatePartialAllyProjection()
        {
            var generic = "{\"gameId\":100,\"queueId\":3270,\"localPlayerCellId\":0,\"benchEnabled\":true,\"isLegacyChampSelect\":false," +
                "\"myTeam\":[{\"cellId\":0,\"championId\":34,\"summonerId\":1},{\"cellId\":1,\"championId\":55,\"gameName\":\"Ally\"},{\"cellId\":2,\"championPickIntent\":99}]," +
                "\"theirTeam\":[{\"cellId\":5,\"championId\":22}]}";
            var teamBuilder = "{\"gameId\":100,\"localPlayerCellId\":0,\"benchEnabled\":true,\"benchChampions\":[{\"championId\":88}]," +
                "\"myTeam\":[{\"cellId\":0,\"championId\":58,\"summonerId\":1},{\"cellId\":1,\"championId\":0}]}";
            var api = new TeamBuilderFallbackApi(generic, teamBuilder);
            var service = new LeagueLiveDataService(api, new PerformanceBudgetProvider());
            var state = service.RefreshBenchAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(state.Players.Count == 3 && state.Players.All(x => x.Side == "ally") &&
                state.LocalChampionId == 58 && state.Players.Single(x => x.CellId == 1).ChampionId == 0 &&
                string.IsNullOrEmpty(state.Players.Single(x => x.CellId == 1).AccountName) &&
                state.Players.Single(x => x.CellId == 2).ChampionPickIntent == 99,
                "Same-draft fallback must preserve newer visible rows, append only missing allies and never restore enemy rows or anonymized names.");
            Require(api.GenericReads == 1 && api.TeamBuilderReads == 1, "Ally projection must not add requests.");
            var old = LeagueLiveDataService.ParseBenchPayload(Encoding.UTF8.GetBytes(generic));
            var other = LeagueLiveDataService.ParseBenchPayload(Encoding.UTF8.GetBytes(teamBuilder.Replace("\"gameId\":100", "\"gameId\":101")));
            LeagueLiveDataService.MergeObservedAllyRows(old, other);
            Require(other.Players.Count == 2, "Different drafts must not share roster rows.");
            var noIdentity = LeagueLiveDataService.ParseBenchPayload(Encoding.UTF8.GetBytes(teamBuilder.Replace("\"gameId\":100,", "")));
            LeagueLiveDataService.MergeObservedAllyRows(old, noIdentity);
            Require(noIdentity.Players.Count == 2, "Unproven draft identity must not merge roster rows.");
            var conflicting = LeagueLiveDataService.ParseBenchPayload(Encoding.UTF8.GetBytes(teamBuilder.Replace("\"summonerId\":1", "\"summonerId\":2")));
            LeagueLiveDataService.MergeObservedAllyRows(old, conflicting);
            Require(conflicting.Players.Count == 2, "Conflicting member identity must not merge roster rows.");
            var missingCell = LeagueLiveDataService.ParseBenchPayload(Encoding.UTF8.GetBytes(
                "{\"myTeam\":[{\"championId\":34},{\"cellId\":0,\"championId\":55}]}"));
            Require(missingCell.LocalChampionId == 0 && missingCell.Players.All(x => !x.IsLocalPlayer),
                "Absent local cell must not default to slot zero.");
            var enemyCell = LeagueLiveDataService.ParseBenchPayload(Encoding.UTF8.GetBytes(
                "{\"localPlayerCellId\":0,\"myTeam\":[{\"cellId\":0,\"championId\":34}],\"theirTeam\":[{\"cellId\":0,\"championId\":55}]}"));
            Require(enemyCell.Players.Count(x => x.IsLocalPlayer) == 1 && enemyCell.LocalChampionId == 34,
                "An enemy cell cannot be the local player.");
        }

        private static void ValidateBenchQuickPick()
        {
            Require(LeagueBenchSwapWriteApiClient.IsValidChampionIdForSmokeTest(55), "Bench writer rejected a valid champion id.");
            Require(!LeagueBenchSwapWriteApiClient.IsValidChampionIdForSmokeTest(0), "Bench writer accepted champion id zero.");
            Require(
                LeagueBenchSwapWriteApiClient.BuildPathForSmokeTest(55, LeagueBenchSwapRoute.Legacy) == "/lol-champ-select/v1/session/bench/swap/55",
                "Legacy bench writer path drifted.");
            Require(
                LeagueBenchSwapWriteApiClient.BuildPathForSmokeTest(55, LeagueBenchSwapRoute.TeamBuilder) == "/lol-lobby-team-builder/champ-select/v1/session/bench/swap/55",
                "Team Builder bench writer path drifted.");

            var successApi = new BenchFixtureApi(10, new[] { 22, 55 }, false);
            var successWriter = new BenchFixtureWriter(successApi) { StatusCode = 204, ApplySwap = true };
            var successLive = new LeagueLiveDataService(successApi, new PerformanceBudgetProvider());
            successLive.RefreshBenchAsync(CancellationToken.None).GetAwaiter().GetResult();
            var successService = new LeagueBenchQuickPickService(successLive, successWriter);
            var readsBeforeClick = successApi.SessionReads;
            var success = successService.TrySwapAsync(55, CancellationToken.None).GetAwaiter().GetResult();
            Require(success.Success && success.Status == LeagueBenchSwapStatus.Success, "Bench swap did not verify a successful local champion change.");
            Require(successWriter.Calls == 1 && successWriter.LastChampionId == 55, "One bench click must produce exactly one swap POST.");
            Require(successWriter.LastRoute == LeagueBenchSwapRoute.TeamBuilder, "Observed Team Builder route was not used by the UI-compatible click path.");
            Require(successApi.LocalChampionId == 55, "Successful bench fixture did not settle on the target champion.");
            Require(successApi.SessionReads > readsBeforeClick, "Successful swap must read back the settled local champion.");

            var rejectedApi = new BenchFixtureApi(10, new[] { 55 }, false);
            var rejectedWriter = new BenchFixtureWriter(rejectedApi) { StatusCode = 409, ApplySwap = false };
            var rejectedLive = new LeagueLiveDataService(rejectedApi, new PerformanceBudgetProvider());
            rejectedLive.RefreshBenchAsync(CancellationToken.None).GetAwaiter().GetResult();
            var rejectedService = new LeagueBenchQuickPickService(rejectedLive, rejectedWriter);
            var rejectedReadsBeforeClick = rejectedApi.SessionReads;
            var rejected = rejectedService.TrySwapAsync(55, CancellationToken.None).GetAwaiter().GetResult();
            Require(rejected.Status == LeagueBenchSwapStatus.TargetUnavailable && rejected.StatusCode == 409, "Stale Team Builder bench write did not surface as unavailable.");
            Require(rejectedWriter.Calls == 1, "Rejected bench write must not retry the POST.");
            Require(rejectedApi.SessionReads == rejectedReadsBeforeClick, "Race-sensitive click path must not pre-read before a rejected POST.");

            var verifyApi = new BenchFixtureApi(10, new[] { 55 }, true);
            var verifyWriter = new BenchFixtureWriter(verifyApi) { StatusCode = 204, ApplySwap = false };
            var verifyLive = new LeagueLiveDataService(verifyApi, new PerformanceBudgetProvider());
            verifyLive.RefreshBenchAsync(CancellationToken.None).GetAwaiter().GetResult();
            var verifyService = new LeagueBenchQuickPickService(verifyLive, verifyWriter);
            var verify = verifyService.TrySwapAsync(55, CancellationToken.None).GetAwaiter().GetResult();
            Require(verify.Status == LeagueBenchSwapStatus.VerificationFailed, "2xx without a settled champion change must not be reported as success.");
            Require(verifyWriter.Calls == 1, "Verification failure must never retry the swap POST.");
            Require(verifyWriter.LastRoute == LeagueBenchSwapRoute.Legacy, "Legacy session did not keep the legacy writer route.");

            Require(LeagueBenchQuickPickText.DefaultsForSmokeTest().Count >= 10, "Bench quick-pick UI text defaults are incomplete.");
        }

        private static void ValidateSubsetCardAndBenchChoice()
        {
            var api = new SubsetChoiceFixture();
            var service = new LeagueBenchQuickPickService(
                new LeagueLiveDataService(api, new PerformanceBudgetProvider()), api, api);
            var initial = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(initial.IsInitialCardSelection && initial.LocalPickActionId == 0 &&
                initial.DisplayChampionIds.SequenceEqual(new[] { 22, 55, 99, 88 }),
                "The initial ARAM cards must precede the shared bench, including action ID zero.");
            Require(initial.CanChoose(22) && initial.CanChoose(55) &&
                !initial.CanChoose(99) && !initial.CanChoose(88),
                "Card selection must intersect the current subset and pickable IDs.");
            var blocked = service.TryChooseAsync(88, initial, CancellationToken.None).GetAwaiter().GetResult();
            Require(!blocked.Success && api.Picks == 0 && api.Swaps == 0,
                "An early shared bench choice must not be written as a card pick.");
            var picked = service.TryChooseAsync(55, initial, CancellationToken.None).GetAwaiter().GetResult();
            Require(picked.Success && api.Picks == 1 && api.Swaps == 0 && api.LocalChampionId == 55,
                "Initial hero choice must send exactly one local pick action and settle on the hero.");
            var final = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(!final.IsInitialCardSelection && final.CanChoose(88) && !final.CanChoose(55),
                "Finalization must expose only available shared bench choices.");
            var swapped = service.TryChooseAsync(88, final, CancellationToken.None).GetAwaiter().GetResult();
            Require(swapped.Success && api.Picks == 1 && api.Swaps == 1 && api.LocalChampionId == 88,
                "Finalization must use the separate bench write and verify the same draft.");

            api.LocalChampionId = 0;
            api.Phase = "BAN_PICK";
            api.ActionId = 3;
            var stale = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            api.ActionId = 4;
            blocked = service.TryChooseAsync(22, stale, CancellationToken.None).GetAwaiter().GetResult();
            Require(!blocked.Success && api.Picks == 1 && api.Swaps == 1,
                "A changed local pick action must reject the old click before writing.");
            var changedDraft = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            api.GameId++;
            blocked = service.TryChooseAsync(22, changedDraft, CancellationToken.None).GetAwaiter().GetResult();
            Require(!blocked.Success && api.Picks == 1 && api.Swaps == 1,
                "A new draft must reject the prior draft's action before writing.");
            api.PickablePayload = "[22,\"invalid\"]";
            var unknown = new LeagueBenchQuickPickService(
                new LeagueLiveDataService(api, new PerformanceBudgetProvider()), api, api)
                .RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(!unknown.PickableKnown && !unknown.CanChoose(22),
                "A malformed pickable list must not publish a partially writable card list.");
            api.Phase = "GAME_STARTING";
            var locked = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(!locked.CanChoose(88), "Game starting must disable every bench action.");
        }

        private sealed class SubsetChoiceFixture : ILeagueClientApi, ILeagueBenchSwapWriteApi,
            ILeagueChampSelectActionWriteApi
        {
            public int GameId = 100;
            public int ActionId;
            public int LocalChampionId;
            public string Phase = "BAN_PICK";
            public string PickablePayload = "[22,55,88]";
            public int Picks;
            public int Swaps;
            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (path == LeagueLiveDataService.SubsetChampionListPath)
                    return Task.FromResult(Encoding.UTF8.GetBytes("[22,55,99]"));
                if (path == LeagueLiveDataService.PickableChampionIdsPath)
                    return Task.FromResult(Encoding.UTF8.GetBytes(PickablePayload));
                if (path != LeagueLiveDataService.ChampSelectSessionPath &&
                    path != LeagueLiveDataService.TeamBuilderChampSelectSessionPath)
                    return Task.FromResult<byte[]>(null);
                var json = "{\"gameId\":" + GameId + ",\"id\":\"draft-" + GameId +
                    "\",\"queueId\":3270,\"localPlayerCellId\":1,\"benchEnabled\":true," +
                    "\"allowSubsetChampionPicks\":true,\"isLegacyChampSelect\":false," +
                    "\"timer\":{\"phase\":\"" + Phase + "\"},\"benchChampions\":[{\"championId\":88}]," +
                    "\"myTeam\":[{\"cellId\":1,\"championId\":" + LocalChampionId + "}]," +
                    "\"actions\":[[{\"id\":99,\"actorCellId\":2,\"type\":\"pick\",\"isInProgress\":true,\"completed\":false}," +
                    "{\"id\":" + ActionId + ",\"actorCellId\":1,\"type\":\"pick\",\"isInProgress\":true,\"completed\":false}]]}";
                return Task.FromResult(Encoding.UTF8.GetBytes(json));
            }
            public Task<LeagueClientWriteResponse> TryApplyAsync(string actionType, int actionId, int championId,
                bool completed, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Require(actionType == "pick" && actionId == ActionId && completed && LocalChampionId == 0,
                    "The manual card picker used a foreign or completed action.");
                Picks++;
                LocalChampionId = championId;
                Phase = "FINALIZATION";
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = 204 });
            }
            public Task<LeagueClientWriteResponse> TryIntentAsync(int actionId, int championId, CancellationToken token)
            {
                throw new InvalidOperationException("The manual card picker must not send an intent-only write.");
            }
            public Task<LeagueClientWriteResponse> TrySwapAsync(int championId, LeagueBenchSwapRoute route, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Require(Phase == "FINALIZATION" && route == LeagueBenchSwapRoute.TeamBuilder,
                    "The bench writer used an unverified route or phase.");
                Swaps++;
                LocalChampionId = championId;
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = 204 });
            }
        }

        private static void ValidateReroll()
        {
            var api = new RerollFixture();
            var live = new LeagueLiveDataService(api, new PerformanceBudgetProvider(), session: () => api.Owner);
            var service = new LeagueBenchQuickPickService(live, api);
            var initial = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(initial.CanReroll && initial.RerollsRemaining == 2, "Eligible ARAM reroll must be exposed.");
            var result = service.TryRerollAsync(initial, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Success && result.ChampionId == 55 && api.Writes == 1 && api.Remaining == 1,
                "Reroll requires a confirmed new champion and one consumed reroll.");
            result = service.TryRerollAsync(initial, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Success && api.Writes == 1, "Old reroll snapshot must not spend another reroll.");
            var fresh = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            api.Apply = false;
            result = service.TryRerollAsync(fresh, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Success && api.Writes == 2, "Unchanged state must not confirm success.");
            fresh = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            result = service.TryRerollAsync(fresh, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Success && api.Writes == 2, "Unknown result must not repeat at the same reroll count.");
            api.Disabled = true;
            Require(!service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult().CanReroll,
                "Explicitly disabled reroll must be unavailable.");
            api.Disabled = null;
            Require(!service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult().CanReroll,
                "Unknown reroll eligibility must not be invented.");
        }

        private sealed class RerollFixture : ILeagueClientApi, ILeagueBenchSwapWriteApi, ILeagueAramRerollWriteApi
        {
            public LeagueClientSession Owner = new LeagueClientSession("LeagueClientUx", 42, 5001, "fixture",
                "https", "smoke", "HN1", "TENCENT");
            public int Remaining = 2;
            public int Champion = 22;
            public int Writes;
            public bool? Disabled = false;
            public bool Apply = true;
            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (path == LeagueLiveDataService.PickableChampionIdsPath)
                    return Task.FromResult(Encoding.UTF8.GetBytes("[22,55]"));
                if (path != LeagueLiveDataService.ChampSelectSessionPath &&
                    path != LeagueLiveDataService.TeamBuilderChampSelectSessionPath)
                    return Task.FromResult<byte[]>(null);
                return Task.FromResult(Encoding.UTF8.GetBytes("{\"id\":\"fixture-draft\",\"gameId\":100," +
                    "\"queueId\":450,\"gameMode\":\"ARAM\",\"localPlayerCellId\":1,\"benchEnabled\":true," +
                    "\"isLegacyChampSelect\":true,\"rerollsRemaining\":" + Remaining +
                    (Disabled.HasValue ? ",\"rerollsDisabled\":" + (Disabled.Value ? "true" : "false") : "") +
                    ",\"timer\":{\"phase\":\"FINALIZATION\"},\"myTeam\":[{\"cellId\":1,\"championId\":" +
                    Champion + "}]}"));
            }
            public Task<LeagueClientWriteResponse> TrySwapAsync(int id, LeagueBenchSwapRoute route, CancellationToken token)
            {
                throw new InvalidOperationException("Reroll must not use bench swap.");
            }
            public Task<LeagueClientWriteResponse> TryRerollAsync(LeagueClientSession expected, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Require(LeagueEncounterReplayService.SessionMatches(Owner, expected), "Reroll must be scoped.");
                Writes++;
                if (Apply) { Remaining--; Champion = 55; }
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = 204 });
            }
        }

        private static void ValidateMasteryBenchChoice()
        {
            var api = new MasteryChoiceFixture();
            var service = new LeagueBenchQuickPickService(
                new LeagueLiveDataService(api, new PerformanceBudgetProvider(), session: () => api.Owner), api);
            var draft = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(LeagueBenchQuickPickService.SelectMasteryBenchTarget(Encoding.UTF8.GetBytes(api.Mastery), draft) == 55,
                "Only eligible bench champions with known mastery should be ranked.");
            Require(LeagueBenchQuickPickService.SelectMasteryBenchTarget(Encoding.UTF8.GetBytes("not-json"), draft) == 0,
                "Unparseable mastery must not choose an arbitrary hero.");
            var malformedMastery = Encoding.UTF8.GetBytes("[{\"championId\":55,\"championPoints\":100,\"unused\":\"x\"}]");
            malformedMastery[malformedMastery.Length - 4] = 0xff;
            Require(LeagueBenchQuickPickService.SelectMasteryBenchTarget(malformedMastery, draft) == 0,
                "Malformed UTF-8 must not authorize a mastery selection.");
            var result = service.TryChooseMasteryAsync(draft, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Success && api.Writes == 1 && api.Champion == 55,
                "Mastery action must use the same scoped verified bench writer.");
            result = service.TryChooseMasteryAsync(draft, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Success && api.Writes == 1, "Stale held champion must veto a second mastery choice.");
        }

        private sealed class MasteryChoiceFixture : ILeagueClientApi, ILeagueBenchSwapWriteApi, ILeagueScopedBenchSwapWriteApi
        {
            public LeagueClientSession Owner = new LeagueClientSession("LeagueClientUx", 42, 5001, "fixture",
                "https", "smoke", "HN1", "TENCENT");
            public int Champion = 22;
            public int Writes;
            public string Mastery = "[{\"championId\":55,\"championPoints\":150000},{\"championId\":67,\"championPoints\":90000},{\"championId\":99,\"championPoints\":999999}]";
            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (path == LeagueLiveDataService.LocalMasteryPath) return Task.FromResult(Encoding.UTF8.GetBytes(Mastery));
                if (path == LeagueLiveDataService.PickableChampionIdsPath) return Task.FromResult(Encoding.UTF8.GetBytes("[55,67]"));
                if (path != LeagueLiveDataService.ChampSelectSessionPath) return Task.FromResult<byte[]>(null);
                return Task.FromResult(Encoding.UTF8.GetBytes("{\"gameId\":100,\"queueId\":450,\"gameMode\":\"ARAM\"," +
                    "\"localPlayerCellId\":1,\"benchEnabled\":true,\"isLegacyChampSelect\":true,\"benchChampionIds\":[55,67]," +
                    "\"timer\":{\"phase\":\"FINALIZATION\"},\"myTeam\":[{\"cellId\":1,\"championId\":" + Champion + "}]}"));
            }
            public Task<LeagueClientWriteResponse> TrySwapAsync(int id, LeagueBenchSwapRoute route, CancellationToken token)
            { throw new InvalidOperationException("Mastery choice must use scoped bench write."); }
            public Task<LeagueClientWriteResponse> TrySwapAsync(int id, LeagueBenchSwapRoute route, LeagueClientSession expected, CancellationToken token)
            {
                Require(LeagueEncounterReplayService.SessionMatches(Owner, expected), "Mastery owner mismatch.");
                Writes++;
                Champion = id;
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = 204 });
            }
        }

        private static void ValidateDraftSwaps()
        {
            var api = new DraftSwapFixture();
            var service = new LeagueBenchQuickPickService(
                new LeagueLiveDataService(api, new PerformanceBudgetProvider(), session: () => api.Owner), api);
            var draft = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            var items = service.ReadDraftSwapsAsync(draft, CancellationToken.None).GetAwaiter().GetResult();
            Require(items.Length == 3 && items[0].CanAnswer && items[1].CanCancel && items[2].CanAnswer,
                "Three swap families must retain independent direction and eligibility.");
            Require(LeagueBenchSwapWriteApiClient.BuildDraftSwapPath(LeagueDraftSwapKind.Position, 2, LeagueDraftSwapAction.Cancel) ==
                "/lol-champ-select/v1/session/position-swaps/2/cancel" &&
                LeagueBenchSwapWriteApiClient.BuildDraftSwapPath(LeagueDraftSwapKind.PickOrder, 3, LeagueDraftSwapAction.Decline) ==
                "/lol-champ-select/v1/session/pick-order-swaps/3/decline" &&
                LeagueBenchSwapWriteApiClient.BuildDraftSwapPath((LeagueDraftSwapKind)99, 3, LeagueDraftSwapAction.Decline) == "",
                "Draft swap routes must be limited to the three researched kinds and known actions.");
            var wrong = service.TryHandleDraftSwapAsync(draft, items[1], LeagueDraftSwapAction.Accept, CancellationToken.None).GetAwaiter().GetResult();
            Require(!wrong.Success && api.Writes == 0, "An outgoing request cannot be accepted.");
            var result = service.TryHandleDraftSwapAsync(draft, items[1], LeagueDraftSwapAction.Cancel, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Success && api.Writes == 1, "Outgoing position cancellation needs explicit same-id confirmation.");
            api.Apply = false;
            result = service.TryHandleDraftSwapAsync(draft, items[2], LeagueDraftSwapAction.Decline, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Success && api.Writes == 2, "An unchanged swap cannot confirm success.");
            result = service.TryHandleDraftSwapAsync(draft, items[2], LeagueDraftSwapAction.Decline, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Success && api.Writes == 2, "An uncertain swap cannot be replayed.");
            api.GameId++;
            result = service.TryHandleDraftSwapAsync(draft, items[0], LeagueDraftSwapAction.Accept, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Success && api.Writes == 2, "Old draft request must not reach the new selection.");

            var invalidChampion = Encoding.UTF8.GetBytes("{\"id\":1,\"type\":\"CHAMPION\",\"state\":\"RECEIVED\",\"initiatedByLocalPlayer\":false,\"unused\":\"x\"}");
            var unknownChampion = LeagueDraftSwapObservation.Parse(invalidChampion, LeagueDraftSwapKind.Champion);
            Require(unknownChampion != null && unknownChampion.Allows(LeagueDraftSwapAction.Decline) &&
                !unknownChampion.Allows(LeagueDraftSwapAction.Accept),
                "A champion trade without a verifiable target may be declined, not accepted.");
            invalidChampion[invalidChampion.Length - 3] = 0xff;
            Require(LeagueDraftSwapObservation.Parse(invalidChampion, LeagueDraftSwapKind.Champion) == null,
                "Malformed UTF-8 cannot authorize a draft swap.");

            var race = new DraftSwapFixture();
            var raceService = new LeagueBenchQuickPickService(
                new LeagueLiveDataService(race, new PerformanceBudgetProvider(), session: () => race.Owner), race);
            var raceDraft = raceService.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            var raceItems = raceService.ReadDraftSwapsAsync(raceDraft, CancellationToken.None).GetAwaiter().GetResult();
            race.ChangePhaseOnRead = true;
            result = raceService.TryHandleDraftSwapAsync(raceDraft, raceItems[1], LeagueDraftSwapAction.Cancel,
                CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Success && race.Writes == 0, "Phase drift during the ongoing-swap read must veto the write.");

            race.Phase = "BAN_PICK";
            raceDraft = raceService.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            race.ChangePhaseOnRead = true;
            Require(raceService.ReadDraftSwapsAsync(raceDraft, CancellationToken.None).GetAwaiter().GetResult().Length == 0,
                "A menu read spanning a phase change must not publish stale actions.");

            race.Phase = "BAN_PICK";
            raceDraft = raceService.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            raceItems = raceService.ReadDraftSwapsAsync(raceDraft, CancellationToken.None).GetAwaiter().GetResult();
            race.ChangeDraftOnReceipt = true;
            result = raceService.TryHandleDraftSwapAsync(raceDraft, raceItems[1], LeagueDraftSwapAction.Cancel,
                CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Success && race.Writes == 1,
                "Terminal swap state from a read spanning draft replacement must not confirm success.");
        }

        private static void ValidateDraftSwapClear()
        {
            var token = CancellationToken.None;
            var api = new DraftSwapFixture();
            var service = new LeagueBenchQuickPickService(
                new LeagueLiveDataService(api, new PerformanceBudgetProvider(), session: () => api.Owner), api);
            var draft = service.RefreshAsync(token).GetAwaiter().GetResult();
            var items = service.ReadDraftSwapsAsync(draft, token).GetAwaiter().GetResult();
            Require(!items[1].Allows(LeagueDraftSwapAction.Clear),
                "Active swaps must never expose a clear action.");
            var result = service.TryHandleDraftSwapAsync(draft, items[1], LeagueDraftSwapAction.Cancel, token).GetAwaiter().GetResult();
            Require(result.Success && api.Writes == 1, "Clear fixture must first resolve its pending request.");
            var resolved = service.ReadDraftSwapsAsync(draft, token).GetAwaiter().GetResult()
                .Single(item => item.Kind == LeagueDraftSwapKind.Position);
            Require(resolved.CanClear && !resolved.CanCancel && !resolved.CanAnswer,
                "Terminal exchange must expose clear independently of the consumed answer.");
            Require(LeagueBenchSwapWriteApiClient.BuildDraftSwapPath(LeagueDraftSwapKind.Position, 2, LeagueDraftSwapAction.Clear) ==
                "/lol-champ-select/v1/ongoing-position-swap/2/clear" &&
                LeagueBenchSwapWriteApiClient.BuildDraftSwapPath((LeagueDraftSwapKind)99, 2, LeagueDraftSwapAction.Clear) == "" &&
                LeagueBenchSwapWriteApiClient.BuildDraftSwapPath(LeagueDraftSwapKind.Position, 0, LeagueDraftSwapAction.Clear) == "",
                "Clear uses only the source-specific ongoing route and positive observed id.");
            Require(!LeagueDraftSwapObservation.Confirms(null, LeagueDraftSwapKind.Position, 2, LeagueDraftSwapAction.Clear) &&
                !LeagueDraftSwapObservation.Confirms(Encoding.UTF8.GetBytes("undefined"), LeagueDraftSwapKind.Position, 2, LeagueDraftSwapAction.Clear) &&
                LeagueDraftSwapObservation.Confirms(Encoding.UTF8.GetBytes("null"), LeagueDraftSwapKind.Position, 2, LeagueDraftSwapAction.Clear),
                "A successful explicit JSON null is inactive; a missing or malformed body cannot prove a clear.");
            result = service.TryHandleDraftSwapAsync(draft, resolved, LeagueDraftSwapAction.Clear, token).GetAwaiter().GetResult();
            Require(result.Success && api.Writes == 2, "Clear must verify a positively empty ongoing state.");
            result = service.TryHandleDraftSwapAsync(draft, resolved, LeagueDraftSwapAction.Clear, token).GetAwaiter().GetResult();
            Require(!result.Success && api.Writes == 2, "An old clear menu cannot repeat the write.");

            var uncertain = new DraftSwapFixture();
            var other = new LeagueBenchQuickPickService(
                new LeagueLiveDataService(uncertain, new PerformanceBudgetProvider(), session: () => uncertain.Owner), uncertain);
            var current = other.RefreshAsync(token).GetAwaiter().GetResult();
            var outgoing = other.ReadDraftSwapsAsync(current, token).GetAwaiter().GetResult()[1];
            Require(other.TryHandleDraftSwapAsync(current, outgoing, LeagueDraftSwapAction.Cancel, token).GetAwaiter().GetResult().Success,
                "Uncertain clear fixture requires a resolved swap.");
            resolved = other.ReadDraftSwapsAsync(current, token).GetAwaiter().GetResult()
                .Single(item => item.Kind == LeagueDraftSwapKind.Position);
            uncertain.Apply = false;
            result = other.TryHandleDraftSwapAsync(current, resolved, LeagueDraftSwapAction.Clear, token).GetAwaiter().GetResult();
            Require(!result.Success && uncertain.Writes == 2 &&
                !other.ReadDraftSwapsAsync(current, token).GetAwaiter().GetResult().Any(item => item.Kind == LeagueDraftSwapKind.Position),
                "An unverified clear must not be offered or repeated automatically.");
        }

        private static void ValidateDraftSwapProposals()
        {
            var token = CancellationToken.None;
            var api = new ProposalFixture();
            var service = new LeagueBenchQuickPickService(
                new LeagueLiveDataService(api, new PerformanceBudgetProvider(), session: () => api.Owner), api);
            var draft = service.RefreshAsync(token).GetAwaiter().GetResult();
            var choices = service.ReadDraftSwapsAsync(draft, token).GetAwaiter().GetResult();
            Require(choices.Length == 2 && choices.All(item => item.IsProposal && item.TargetCellId == 2 &&
                item.Allows(LeagueDraftSwapAction.Request) && !item.Allows(LeagueDraftSwapAction.Accept)) &&
                choices.Any(item => item.Kind == LeagueDraftSwapKind.Position && item.Id == 81) &&
                choices.Any(item => item.Kind == LeagueDraftSwapKind.PickOrder && item.Id == 82),
                "Planning must expose the source-reported position and pick-order IDs, not a roster cell ID.");
            var choice = choices.Single(item => item.Kind == LeagueDraftSwapKind.PickOrder);
            api.AllowPickOrder = false;
            var result = service.TryHandleDraftSwapAsync(draft, choice, LeagueDraftSwapAction.Request, token).GetAwaiter().GetResult();
            Require(!result.Success && api.Writes == 0, "A revoked slot flag must prevent the request.");
            api.AllowPickOrder = true;
            result = service.TryHandleDraftSwapAsync(draft, choice, LeagueDraftSwapAction.Request, token).GetAwaiter().GetResult();
            Require(result.Success && api.Writes == 1, "The same eligible slot must confirm a scoped SENT receipt.");
            result = service.TryHandleDraftSwapAsync(draft, choice, LeagueDraftSwapAction.Request, token).GetAwaiter().GetResult();
            Require(!result.Success && api.Writes == 1, "The original request must not be replayed.");
            var outgoing = service.ReadDraftSwapsAsync(draft, token).GetAwaiter().GetResult().Single();
            Require(outgoing.CanCancel, "A SENT proposal must be cancellable.");
            Require(service.TryHandleDraftSwapAsync(draft, outgoing, LeagueDraftSwapAction.Cancel, token).GetAwaiter().GetResult().Success,
                "Proposal lifecycle must allow cancellation.");
            var terminal = service.ReadDraftSwapsAsync(draft, token).GetAwaiter().GetResult().Single();
            Require(service.TryHandleDraftSwapAsync(draft, terminal, LeagueDraftSwapAction.Clear, token).GetAwaiter().GetResult().Success,
                "The same swap id must be retireable after its terminal state.");
            choices = service.ReadDraftSwapsAsync(draft, token).GetAwaiter().GetResult();
            var renewed = choices.Single(item => item.Kind == LeagueDraftSwapKind.PickOrder);
            Require(!service.TryHandleDraftSwapAsync(draft, choice, LeagueDraftSwapAction.Request, token).GetAwaiter().GetResult().Success &&
                api.Writes == 3 && renewed.Id == choice.Id,
                "A cleared id may be available again but the previous menu cannot authorize it.");
            Require(service.TryHandleDraftSwapAsync(draft, renewed, LeagueDraftSwapAction.Request, token).GetAwaiter().GetResult().Success &&
                api.Writes == 4, "A newly rendered proposal may reuse a positively retired id.");

            var second = new ProposalFixture { Phase = "FINALIZATION", Done = true };
            var next = new LeagueBenchQuickPickService(
                new LeagueLiveDataService(second, new PerformanceBudgetProvider(), session: () => second.Owner), second);
            draft = next.RefreshAsync(token).GetAwaiter().GetResult();
            choices = next.ReadDraftSwapsAsync(draft, token).GetAwaiter().GetResult();
            Require(choices.Any(item => item.Kind == LeagueDraftSwapKind.Champion && item.Id == 83) &&
                !choices.Any(item => item.Kind == LeagueDraftSwapKind.PickOrder),
                "Completed picks must expose champion trade, not pick-order exchange.");
            choice = choices.Single(item => item.Kind == LeagueDraftSwapKind.Champion);
            second.WrongIdentity = true;
            result = next.TryHandleDraftSwapAsync(draft, choice, LeagueDraftSwapAction.Request, token).GetAwaiter().GetResult();
            Require(!result.Success && second.Writes == 0, "A different slot identity must veto the request.");
            second.WrongIdentity = false;
            second.Remaining = 4500;
            Require(next.ReadDraftSwapsAsync(draft, token).GetAwaiter().GetResult().Length == 0,
                "The source's five-second boundary must prevent new proposals.");
            second.Remaining = 20000;
            second.MalformedRoster = true;
            Require(next.ReadDraftSwapsAsync(draft, token).GetAwaiter().GetResult().Length == 0,
                "A string-valued roster identity must not authorize a slot write.");
            second.MalformedRoster = false;
            choices = next.ReadDraftSwapsAsync(draft, token).GetAwaiter().GetResult();
            choice = choices.Single(item => item.Kind == LeagueDraftSwapKind.Champion);
            second.StartSwapOnSlotRead = true;
            result = next.TryHandleDraftSwapAsync(draft, choice, LeagueDraftSwapAction.Request, token).GetAwaiter().GetResult();
            Require(!result.Success && second.Writes == 0,
                "A pending swap appearing during slot eligibility read must veto the new proposal.");
            second.UnknownOngoing = true;
            Require(next.ReadDraftSwapsAsync(draft, token).GetAwaiter().GetResult().Length == 0,
                "Unknown ongoing swap state must not be treated as permission to propose.");
            Require(LeagueBenchSwapWriteApiClient.BuildDraftSwapPath(LeagueDraftSwapKind.Champion, 83, LeagueDraftSwapAction.Request) ==
                "/lol-champ-select/v1/session/champion-swaps/83/request" &&
                LeagueBenchSwapWriteApiClient.BuildDraftSwapPath(LeagueDraftSwapKind.PickOrder, 82, LeagueDraftSwapAction.Request) ==
                "/lol-champ-select/v1/session/pick-order-swaps/82/request",
                "The writer must use the source-specific request routes.");
        }

        private sealed class ProposalFixture : ILeagueClientApi, ILeagueBenchSwapWriteApi, ILeagueDraftSwapWriteApi
        {
            public LeagueClientSession Owner = new LeagueClientSession("LeagueClientUx", 42, 5001, "fixture",
                "https", "smoke", "HN1", "TENCENT");
            public string Phase = "PLANNING";
            public int Remaining = 20000;
            public bool Done;
            public bool AllowPickOrder = true;
            public bool WrongIdentity;
            public bool UnknownOngoing;
            public bool MalformedRoster;
            public bool StartSwapOnSlotRead;
            public int Writes;
            private LeagueDraftSwapKind _sentKind;
            private int _sentId;
            private string _sentState;
            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (path == LeagueLiveDataService.ChampSelectSessionPath)
                    return Task.FromResult(Encoding.UTF8.GetBytes("{\"gameId\":100,\"queueId\":420,\"localPlayerCellId\":1," +
                        "\"timer\":{\"phase\":\"" + Phase + "\",\"adjustedTimeLeftInPhase\":" + Remaining + "},\"myTeam\":[" +
                        "{\"cellId\":1,\"summonerId\":1001,\"championId\":22}," +
                        "{\"cellId\":2,\"summonerId\":" + (MalformedRoster ? "\"1002\"" : "1002") +
                        ",\"championId\":55}],\"theirTeam\":[]}"));
                if (path == "/lol-champ-select/v1/summoners/1" || path == "/lol-champ-select/v1/summoners/2")
                {
                    var self = path.EndsWith("/1", StringComparison.Ordinal);
                    if (!self && StartSwapOnSlotRead)
                    {
                        StartSwapOnSlotRead = false;
                        _sentKind = LeagueDraftSwapKind.Position;
                        _sentId = 999;
                        _sentState = "SENT";
                    }
                    var json = "{\"slotId\":" + (self ? 1 : 2) + ",\"isSelf\":" + (self ? "true" : "false") +
                        ",\"isHumanoid\":true,\"isDonePicking\":" + (Done ? "true" : "false") +
                        ",\"summonerId\":" + (self ? 1001 : WrongIdentity ? 9999 : 1002) +
                        ",\"showTrades\":true,\"tradeId\":83,\"showPositionSwaps\":true,\"positionSwapId\":81," +
                        "\"showSwaps\":" + (AllowPickOrder ? "true" : "false") + ",\"swapId\":82}";
                    return Task.FromResult(Encoding.UTF8.GetBytes(json));
                }
                foreach (var kind in new[] { LeagueDraftSwapKind.Champion, LeagueDraftSwapKind.Position, LeagueDraftSwapKind.PickOrder })
                {
                    if (path != LeagueBenchSwapWriteApiClient.OngoingSwapPath(kind)) continue;
                    if (UnknownOngoing) return Task.FromResult<byte[]>(null);
                    if (_sentState == null || kind != _sentKind) return Task.FromResult(Encoding.UTF8.GetBytes("null"));
                    var type = kind == LeagueDraftSwapKind.Champion ? "CHAMPION" :
                        kind == LeagueDraftSwapKind.Position ? "POSITION" : "PICK_ORDER";
                    return Task.FromResult(Encoding.UTF8.GetBytes("{\"id\":" + _sentId + ",\"type\":\"" + type +
                        "\",\"state\":\"" + _sentState + "\",\"initiatedByLocalPlayer\":true,\"requestorIndex\":1,\"responderIndex\":2}"));
                }
                return Task.FromResult<byte[]>(null);
            }
            public Task<LeagueClientWriteResponse> TrySwapAsync(int id, LeagueBenchSwapRoute route, CancellationToken token)
            { throw new InvalidOperationException("A proposal must not use a bench POST."); }
            public Task<LeagueClientWriteResponse> TryHandleSwapAsync(LeagueDraftSwapKind kind, int id,
                LeagueDraftSwapAction action, LeagueClientSession expected, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Require(LeagueEncounterReplayService.SessionMatches(Owner, expected),
                    "Proposal must use the explicit scoped action.");
                Writes++;
                if (action == LeagueDraftSwapAction.Request)
                {
                    _sentKind = kind;
                    _sentId = id;
                    _sentState = "SENT";
                }
                else
                {
                    Require(kind == _sentKind && id == _sentId, "Existing proposal identity changed.");
                    if (action == LeagueDraftSwapAction.Cancel) _sentState = "CANCELLED";
                    else if (action == LeagueDraftSwapAction.Clear) _sentState = null;
                    else throw new InvalidOperationException("Unexpected fixture action.");
                }
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = 204 });
            }
        }

        private sealed class DraftSwapFixture : ILeagueClientApi, ILeagueBenchSwapWriteApi, ILeagueDraftSwapWriteApi
        {
            public LeagueClientSession Owner = new LeagueClientSession("LeagueClientUx", 42, 5001, "fixture",
                "https", "smoke", "HN1", "TENCENT");
            public int GameId = 100;
            public int Writes;
            public bool Apply = true;
            public string Phase = "BAN_PICK";
            public bool ChangePhaseOnRead;
            public bool ChangeDraftOnReceipt;
            private readonly string[] _states = { "RECEIVED", "SENT", "RECEIVED" };
            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (path == LeagueLiveDataService.ChampSelectSessionPath)
                    return Task.FromResult(Encoding.UTF8.GetBytes("{\"gameId\":" + GameId + ",\"queueId\":420," +
                        "\"localPlayerCellId\":1,\"timer\":{\"phase\":\"" + Phase + "\"},\"myTeam\":[{\"cellId\":1,\"championId\":22}]}"));
                foreach (var kind in new[] { LeagueDraftSwapKind.Champion, LeagueDraftSwapKind.Position, LeagueDraftSwapKind.PickOrder })
                {
                    if (path != LeagueBenchSwapWriteApiClient.OngoingSwapPath(kind)) continue;
                    if (ChangePhaseOnRead) { ChangePhaseOnRead = false; Phase = "GAME_STARTING"; }
                    if (ChangeDraftOnReceipt && Writes > 0) { ChangeDraftOnReceipt = false; GameId++; }
                    var i = (int)kind;
                    if (_states[i] == null) return Task.FromResult(Encoding.UTF8.GetBytes("{}"));
                    var type = i == 0 ? "CHAMPION" : i == 1 ? "POSITION" : "PICK_ORDER";
                    return Task.FromResult(Encoding.UTF8.GetBytes("{\"id\":" + (i + 1) + ",\"type\":\"" + type +
                        "\",\"state\":\"" + _states[i] + "\",\"initiatedByLocalPlayer\":" + (i == 1 ? "true" : "false") +
                        ",\"requesterChampionId\":55}"));
                }
                return Task.FromResult<byte[]>(null);
            }
            public Task<LeagueClientWriteResponse> TrySwapAsync(int championId, LeagueBenchSwapRoute route, CancellationToken token)
            { throw new InvalidOperationException("Draft swaps must not call bench swap."); }
            public Task<LeagueClientWriteResponse> TryHandleSwapAsync(LeagueDraftSwapKind kind, int id,
                LeagueDraftSwapAction action, LeagueClientSession expected, CancellationToken token)
            {
                Require(LeagueEncounterReplayService.SessionMatches(Owner, expected) && id == (int)kind + 1,
                    "Swap target or owner changed.");
                Writes++;
                if (Apply) _states[(int)kind] = action == LeagueDraftSwapAction.Clear ? null :
                    action == LeagueDraftSwapAction.Cancel ? "CANCELLED" :
                    action == LeagueDraftSwapAction.Accept ? "ACCEPTED" : "DECLINED";
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = 204 });
            }
        }

        private static void ValidatePollingBudget()
        {
            Require(LeagueLivePolling.ResolveDelay(LeagueActivityLevel.ChampSelect, false) >= TimeSpan.FromSeconds(2), "Normal Champ Select live polling became too aggressive.");
            Require(LeagueLivePolling.ResolveDelay(LeagueActivityLevel.InGame, false) >= TimeSpan.FromSeconds(10), "In-game visible polling must remain low frequency.");
            Require(LeagueLivePolling.ResolveDelay(LeagueActivityLevel.Client, false) >= TimeSpan.FromSeconds(5), "Client live polling became too aggressive.");
            Require(LeagueLivePolling.ResolveDelay(LeagueActivityLevel.ChampSelect, true) >= TimeSpan.FromSeconds(10), "Minimized League Live must throttle normal polling.");

            var quick = LeagueBenchQuickPickPolling.ResolveDelay(true, LeagueActivityLevel.ChampSelect, false);
            Require(quick >= TimeSpan.FromMilliseconds(90) && quick <= TimeSpan.FromMilliseconds(125), "Active bench quick-pick polling must stay inside its bounded low-latency window.");
            Require(LeagueBenchQuickPickPolling.ResolveDelay(false, LeagueActivityLevel.Client, false) >= TimeSpan.FromMilliseconds(750), "Inactive bench probing became too aggressive.");
            Require(LeagueBenchQuickPickPolling.ResolveDelay(true, LeagueActivityLevel.InGame, false) >= TimeSpan.FromSeconds(5), "Bench probing must throttle in game.");
            Require(LeagueBenchQuickPickPolling.ResolveDelay(true, LeagueActivityLevel.ChampSelect, true) >= TimeSpan.FromSeconds(1), "Minimized bench probing must throttle.");
        }

        private static void ValidateCancellation()
        {
            var api = new FixtureApi("ChampSelect", "{}", "{}");
            var service = new LeagueLiveDataService(api, new PerformanceBudgetProvider());
            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                try
                {
                    service.RefreshAsync(cancellation.Token).GetAwaiter().GetResult();
                    throw new InvalidOperationException("Canceled League Live request unexpectedly completed.");
                }
                catch (OperationCanceledException)
                {
                    // Expected: form-close cancellation must stop queued live work.
                }
            }
            Require(api.Paths.Count == 0, "Canceled League Live refresh must not start LCU requests.");
        }


        private static void ValidateSgpLiveTeamEnrichment()
        {
            var ownerSession = new LeagueClientSession("LeagueClientUx", 1, 12345,
                "fixture", "https", "synthetic", "HN10", "TENCENT");
            var api = new SgpLiveFixtureApi();
            var sgp = new SgpLiveFixture();
            var service = new LeagueLiveDataService(api, new PerformanceBudgetProvider(), sgp,
                () => ownerSession);
            var snapshot = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(snapshot.Activity == LeagueActivityLevel.InGame && !snapshot.SgpEnriched,
                "Normal Live polling must remain local-only.");
            Require(service.TryRefreshSgpTeamsAsync(snapshot, CancellationToken.None)
                .GetAwaiter().GetResult(), "Valid pinned GSM response did not enrich Live.");
            Require(snapshot.SgpEnriched && snapshot.Players.Count == 2 &&
                snapshot.Players.Exists(p => p.IsLocalPlayer && p.PuuId == "local-puuid" &&
                    p.Spell1Id == 4 && p.Spell2Id == 7) &&
                snapshot.Players.Exists(p => p.PuuId == "enemy-puuid" &&
                    p.Spell1Id == 4 && p.Spell2Id == 12),
                "SGP team, champion and positional summoner spells did not reach Live rows.");
            var cached = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(cached.SgpEnriched && sgp.Calls == 1,
                "Normal Live polling must reuse bounded verified data without repeated SGP HTTP.");

            api.Puuid = "switched-puuid";
            var switched = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(!switched.SgpEnriched && switched.Players.All(p => p.Spell1Id == 0),
                "Account change must invalidate cached GSM spells and team data.");

            api.Puuid = "local-puuid";
            sgp.AfterRead = () => api.Puuid = "switched-puuid";
            var pending = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(!service.TryRefreshSgpTeamsAsync(pending, CancellationToken.None)
                .GetAwaiter().GetResult() && !pending.SgpEnriched,
                "Account replacement during remote GSM read must fail closed.");
            sgp.AfterRead = null;
            api.Puuid = "local-puuid";
            sgp.Json = sgp.Json.Replace(@"""gameId"":123456", @"""gameId"":654321");
            var wrongGame = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(!service.TryRefreshSgpTeamsAsync(wrongGame, CancellationToken.None)
                .GetAwaiter().GetResult() && !wrongGame.SgpEnriched,
                "Mismatched GSM game identity must not be displayed.");
            sgp.Json = SgpLiveFixture.ValidJson;
            sgp.AfterRead = () => ownerSession = new LeagueClientSession("LeagueClientUx", 2, 12346,
                "fixture-2", "https", "synthetic", "HN1", "TENCENT");
            var replaced = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(!service.TryRefreshSgpTeamsAsync(replaced, CancellationToken.None)
                .GetAwaiter().GetResult(), "Region/session replacement must reject in-flight GSM.");
            sgp.AfterRead = null;

            api.Phase = "Lobby";
            var exited = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            api.Phase = "InProgress";
            var reentered = service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(!exited.SgpEnriched && !reentered.SgpEnriched,
                "Gameflow exit must clear SGP enrichment instead of replaying a previous episode.");

            var anonymousBot = SgpLiveFixture.ValidJson.Replace(
                @"""teamTwo"":[{""puuid"":""enemy-puuid""", @"""teamTwo"":[{""puuid"":""""");
            var parsedBots = LeagueLiveDataService.ParseSgpGame(
                Encoding.UTF8.GetBytes(anonymousBot), 123456, "local-puuid");
            Require(parsedBots != null && parsedBots.Count == 1 &&
                parsedBots[0].IsLocalPlayer && parsedBots[0].CellId == -1 &&
                parsedBots[0].Spell1Id == 4,
                "Anonymous bot slots must not suppress verified local GSM team data.");

            var oversizedSelections = string.Join(",", Enumerable.Range(1, 41)
                .Select(id => "{\"puuid\":\"extra-" + id + "\",\"spell1Id\":4}"));
            var oversizedGame = SgpLiveFixture.ValidJson.Replace(
                @"""playerChampionSelections"":[", @"""playerChampionSelections"":[" + oversizedSelections + ",");
            Require(LeagueLiveDataService.ParseSgpGame(
                Encoding.UTF8.GetBytes(oversizedGame), 123456, "local-puuid") == null,
                "Oversized GSM selection sets must fail within the bounded parser budget.");

            Require(LeagueLiveDataService.ParseSgpGame(
                Encoding.UTF8.GetBytes(SgpLiveFixture.ValidJson.Replace(
                    @"""puuid"":""enemy-puuid""", @"""puuid"":""local-puuid""")),
                123456, "local-puuid") == null,
                "Duplicate GSM team identities must be rejected.");
        }

        private static void ValidateCurrentMayhemGuideContext()
        {
            var api = new SgpLiveFixtureApi { QueueId = 3270 };
            var service = new LeagueLiveDataService(api, new PerformanceBudgetProvider());
            var context = service.ReadCurrentMayhemContextAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(context != null && context.GameId == 123456 &&
                context.Players.Count(row => row.IsLocalPlayer) == 1 &&
                context.Players.Single(row => row.IsLocalPlayer).ChampionId == 22,
                "Current Mayhem guide must resolve the authenticated player without prior draft observation.");
            api.QueueId = 450;
            Require(service.ReadCurrentMayhemContextAsync(CancellationToken.None).GetAwaiter().GetResult() == null,
                "Base ARAM must not be treated as Mayhem.");
            api.QueueId = 2400;
            api.Phase = "Lobby";
            Require(service.ReadCurrentMayhemContextAsync(CancellationToken.None).GetAwaiter().GetResult() == null,
                "Current Mayhem guide must require an active match.");
            api.Phase = "InProgress";
            api.Puuid = "missing-puuid";
            Require(service.ReadCurrentMayhemContextAsync(CancellationToken.None).GetAwaiter().GetResult() == null,
                "Missing owner must not fall back to another player's champion.");
            api.Puuid = "local-puuid";
            api.ChangeOwnerAfterGameRead = true;
            Require(service.ReadCurrentMayhemContextAsync(CancellationToken.None).GetAwaiter().GetResult() == null,
                "Account replacement during gameflow read must reject current hero context.");
        }

        private sealed class SgpLiveFixtureApi : ILeagueClientApi
        {
            internal string Puuid = "local-puuid";
            internal string Phase = "InProgress";
            internal int QueueId = 420;
            internal bool ChangeOwnerAfterGameRead;
            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (path == LeagueDashboardPhaseService.PhasePath)
                    return Task.FromResult(Encoding.UTF8.GetBytes("\"" + Phase + "\""));
                if (path == LeagueDashboardDetailsService.SummonerPath)
                    return Task.FromResult(Encoding.UTF8.GetBytes("{\"puuid\":\"" + Puuid + "\"}"));
                if (path == LeagueLiveDataService.GameflowSessionPath)
                {
                    if (ChangeOwnerAfterGameRead) Puuid = "switched-puuid";
                    return Task.FromResult(Encoding.UTF8.GetBytes(
                        "{\"phase\":\"" + Phase + "\",\"gameData\":{\"gameId\":123456,\"queue\":{\"id\":" + QueueId + "}," +
                        "\"teamOne\":[{\"puuid\":\"local-puuid\",\"championId\":22}]," +
                        "\"teamTwo\":[{\"puuid\":\"enemy-puuid\",\"championId\":55}]}}"));
                }
                return Task.FromResult<byte[]>(null);
            }
        }

        private sealed class SgpLiveFixture : ILeagueSgpGsmApi
        {
            internal const string ValidJson = @"{""playerCredentials"":{""gameId"":123456,""puuid"":""local-puuid""},""game"":{""id"":123456,""teamOne"":[{""puuid"":""local-puuid"",""championId"":22,""summonerName"":""Me"",""selectedPosition"":""BOTTOM""}],""teamTwo"":[{""puuid"":""enemy-puuid"",""championId"":55,""summonerName"":""Enemy"",""selectedPosition"":""MIDDLE""}],""playerChampionSelections"":[{""puuid"":""local-puuid"",""spell1Id"":4,""spell2Id"":7},{""puuid"":""enemy-puuid"",""spell1Id"":4,""spell2Id"":12}]}}";
            internal string Json = ValidJson;
            internal int Calls;
            internal Action AfterRead;
            public Task<byte[]> TryGetGsmByPuuidAsync(string puuid, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Calls++;
                AfterRead?.Invoke();
                return Task.FromResult(Encoding.UTF8.GetBytes(Json));
            }
            public Task<byte[]> TryGetGsmByGameIdAsync(long gameId, CancellationToken token)
            {
                throw new InvalidOperationException("Live must not query GSM by gameId.");
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class FixtureApi : ILeagueClientApi
        {
            private readonly byte[] _champSelect;
            private readonly byte[] _currentGame;

            public FixtureApi(string phase, string champSelect, string currentGame)
            {
                Phase = phase;
                _champSelect = Encoding.UTF8.GetBytes(champSelect ?? string.Empty);
                _currentGame = Encoding.UTF8.GetBytes(currentGame ?? string.Empty);
                Paths = new List<string>();
            }

            public string Phase { get; set; }
            public List<string> Paths { get; private set; }

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Paths.Add(path);
                if (string.Equals(path, LeagueDashboardPhaseService.PhasePath, StringComparison.Ordinal))
                    return Task.FromResult(Encoding.UTF8.GetBytes("\"" + (Phase ?? string.Empty) + "\""));
                if (string.Equals(path, LeagueLiveDataService.ChampSelectSessionPath, StringComparison.Ordinal))
                    return Task.FromResult(_champSelect);
                if (string.Equals(path, LeagueLiveDataService.GameflowSessionPath, StringComparison.Ordinal))
                    return Task.FromResult(_currentGame);
                return Task.FromResult<byte[]>(null);
            }
        }

        private sealed class TeamBuilderFallbackApi : ILeagueClientApi
        {
            private readonly byte[] _generic;
            private readonly byte[] _teamBuilder;

            public TeamBuilderFallbackApi(string generic, string teamBuilder)
            {
                _generic = Encoding.UTF8.GetBytes(generic ?? string.Empty);
                _teamBuilder = Encoding.UTF8.GetBytes(teamBuilder ?? string.Empty);
            }

            public int GenericReads { get; private set; }
            public int TeamBuilderReads { get; private set; }

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.Equals(path, LeagueLiveDataService.ChampSelectSessionPath, StringComparison.Ordinal))
                {
                    GenericReads++;
                    return Task.FromResult(_generic);
                }
                if (string.Equals(path, LeagueLiveDataService.TeamBuilderChampSelectSessionPath, StringComparison.Ordinal))
                {
                    TeamBuilderReads++;
                    return Task.FromResult(_teamBuilder);
                }
                return Task.FromResult<byte[]>(null);
            }
        }

        private sealed class BenchFixtureApi : ILeagueClientApi
        {
            private readonly bool _legacy;

            public BenchFixtureApi(int localChampionId, IEnumerable<int> benchChampionIds, bool legacy)
            {
                LocalChampionId = localChampionId;
                BenchChampionIds = new List<int>(benchChampionIds ?? new int[0]);
                _legacy = legacy;
            }

            public int LocalChampionId { get; set; }
            public List<int> BenchChampionIds { get; private set; }
            public int SessionReads { get; private set; }

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!string.Equals(path, LeagueLiveDataService.ChampSelectSessionPath, StringComparison.Ordinal) &&
                    !string.Equals(path, LeagueLiveDataService.TeamBuilderChampSelectSessionPath, StringComparison.Ordinal))
                    return Task.FromResult<byte[]>(null);

                SessionReads++;
                var benchObjects = string.Join(",", BenchChampionIds.Select(id => "{\"championId\":" + id + "}"));
                var json = "{\"localPlayerCellId\":1,\"benchEnabled\":true,\"isLegacyChampSelect\":" + (_legacy ? "true" : "false") + "," +
                           "\"benchChampions\":[" + benchObjects + "]," +
                           "\"myTeam\":[{\"cellId\":1,\"championId\":" + LocalChampionId + "}]}";
                return Task.FromResult(Encoding.UTF8.GetBytes(json));
            }

            public void Apply(int championId)
            {
                LocalChampionId = championId;
                BenchChampionIds.Remove(championId);
            }
        }

        private sealed class BenchFixtureWriter : ILeagueBenchSwapWriteApi
        {
            private readonly BenchFixtureApi _api;

            public BenchFixtureWriter(BenchFixtureApi api)
            {
                _api = api;
            }

            public int Calls { get; private set; }
            public int LastChampionId { get; private set; }
            public LeagueBenchSwapRoute LastRoute { get; private set; }
            public int StatusCode { get; set; }
            public bool ApplySwap { get; set; }

            public Task<LeagueClientWriteResponse> TrySwapAsync(int championId, LeagueBenchSwapRoute route, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Calls++;
                LastChampionId = championId;
                LastRoute = route;
                if (StatusCode >= 200 && StatusCode <= 299 && ApplySwap) _api.Apply(championId);
                return Task.FromResult(new LeagueClientWriteResponse
                {
                    StatusCode = StatusCode,
                    Body = new byte[0]
                });
            }
        }
    }
}
