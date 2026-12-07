using System;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FACM.Services;

namespace FACM.League
{
    internal static class LeagueResearchIntegrationSmokeTest
    {
        public static void Validate()
        {
            LeagueRankedProgressSmokeTest.Validate();
            LeaguePostgameSocialSmokeTest.ValidateAsync().GetAwaiter().GetResult();
            ValidatePostgameComparison();
            ValidateArenaPostgame();
            LeaguePostgameReviewSmokeTest.Validate();
            var someOtherPhase = Bytes("{\"phase\":\"PreEndOfGame\",\"gameData\":{\"gameId\":4000000008}}");
            Require(LeagueInsightService.ParsePostgameScope(someOtherPhase, out _) == 4000000008L &&
                LeagueInsightService.ParsePostgameScope(someOtherPhase, out _, "EndOfGame") == 0,
                "Review eligible phase must be stricter than an ordinary scoreboard read.");
            ValidateLobbyRoom();
            ValidateTeamBoostQuote();
            ValidateSocialManagement();
            ValidateFriendRosterPresentation();
            ValidateFriendObservationSpan();
            ValidateFriendBatchRemoval();
            LeagueFriendPresenceSmokeTest.ValidateAsync().GetAwaiter().GetResult();
            ValidateSocialTransactions();
            ValidateConversationManagement();
            LeagueFriendConversationSmokeTest.ValidateAsync().GetAwaiter().GetResult();
            ValidateConversationArchive();
            ValidateRewardDetails();
            ValidateLootActions();
            ValidateLootPaging();
            ValidateLootRejectionReadback();
            ValidateAssetOverview();
            ValidateLootMapAcknowledgement();
            ValidateLootMarkBatch();
            ValidateLootRecipes();
            ValidateRecipePaging();
            ValidateForcedMaximumForge();
            ValidateCraftReceiptsAndMap();
            ValidateFreeSlotPicker();
            ValidateBlueWallet();
            ValidateLootRedeem();
            ValidateRentalRedeem();
            ValidateLootMilestones();
            ValidateMilestoneClaims();
            ValidateMilestoneNavigation();
            ValidateMassDisenchant();
            ValidateOfficialMissions();
            ValidateMissionChoices();
            ValidateMissionClaimBatch();
            ValidateGroupedMissionPaging();
            ValidateMissionViewedBatch();
            ValidateMissionSeriesCatalog();
            ValidateSeriesOpt();
            ValidateTargetedSeriesDetails();
            ValidateSeriesIdentityRaces();
            ValidateIndependentSeriesCatalog();
            ValidateSeriesPaging();
            ValidateReadOnlyAssetOverview();
            ValidateProgressRewards();
            ValidateGenericGrantCatalog();
            ValidateGenericGrantPaging();
            ValidateGenericGrantDetails();
            ValidateGenericGrantChoice();
            ValidateAllGrant();
            ValidateEventRewards();
            ValidateEventRewardDetails();
            ValidateStoreCatalog();
            ValidateStorePurchase();
            ValidateStorePrerequisites();
            ValidateJadeQuantityPurchase();
            ValidateJadeEntitlementPurchase();
            ValidateMythicGrantPurchase();
            ValidateSkinBundlePurchase();
            ValidateJadeBundlePurchase();
            Require(typeof(ILeagueLobbyCustomWriteApi).IsAssignableFrom(typeof(FACM.AppHost.Modules.LeagueClientModule)),
                "Production client module must forward the custom room writer, not just the transport and fixtures.");
            var fixture = new FakeClient();
            fixture.Muted.Add(First);
            var service = new LeagueChampSelectMuteService(fixture, fixture);
            var result = service.MuteAllAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Requested == 1 && result.Succeeded == 1 && result.AlreadyMuted == 1 &&
                    fixture.Writes == 1 && fixture.Muted.Contains(First) && fixture.Muted.Contains(Second),
                "Mute-all changed an already-muted target or failed to preserve a large identity.");
            result = service.MuteAllAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Requested == 0 && result.AlreadyMuted == 2 && fixture.Writes == 1,
                "Repeated mute-all was not idempotent.");

            var unavailable = new FakeClient { MutedOverride = "{}" };
            result = new LeagueChampSelectMuteService(unavailable, unavailable)
                .MuteAllAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(result.StateUnavailable && unavailable.Writes == 0,
                "Invalid mute state allowed a blind toggle.");

            var lobby = new FakeClient { Phase = "Lobby" };
            result = new LeagueChampSelectMuteService(lobby, lobby)
                .MuteAllAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(result.NotInChampSelect && lobby.Writes == 0,
                "Mute action escaped the champion-select phase.");

            var changed = new FakeClient { ChangeRoster = true };
            result = new LeagueChampSelectMuteService(changed, changed)
                .MuteAllAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(result.StateUnavailable && changed.Writes == 0,
                "Mute action continued after roster changed.");

            var uncertain = new FakeClient { UncertainWrite = true };
            result = new LeagueChampSelectMuteService(uncertain, uncertain)
                .MuteAllAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(result.StateUnavailable && uncertain.Writes == 1,
                "Uncertain toggle was retried or followed by another write.");

            ValidateScopedMute();
            var cancelled = new FakeClient();
            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                try
                {
                    new LeagueChampSelectMuteService(cancelled, cancelled)
                        .MuteAllAsync(cancellation.Token).GetAwaiter().GetResult();
                    throw new InvalidOperationException("Canceled mute completed.");
                }
                catch (OperationCanceledException) { }
            }
            Require(cancelled.Writes == 0, "Canceled mute wrote to the client.");

            var penalty = LeagueLeaverBusterService.ParseSearch(Bytes(
                "{\"errors\":[{\"errorType\":\"QUEUE_DODGER\",\"penaltyTimeRemaining\":39233.063}]}"));
            Require(penalty.Available && penalty.HasPenalty && penalty.MaxSecondsRemaining > 39233 &&
                    penalty.Entries[0].Type == "QUEUE_DODGER",
                "Active matchmaking restriction was not recognized.");
            var clean = LeagueLeaverBusterService.ParseSearch(Bytes("{\"errors\":[]}"));
            Require(clean.Available && !clean.HasPenalty, "Empty errors should mean no reported restriction.");
            Require(!LeagueLeaverBusterService.ParseSearch(Bytes("{}")).Available &&
                    !LeagueLeaverBusterService.ParseSearch(Bytes("[]")).Available &&
                    !LeagueLeaverBusterService.ParseSearch(Bytes("{\"errors\":[{}]}")).Available,
                "Missing or malformed matchmaking errors were presented as clean.");
            ValidatePartyRestrictionEvidence();

            var rewards = new LeagueRewardsOverviewService(new FakeClient())
                .ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(rewards.Available && rewards.LootAvailable && !rewards.MissionsAvailable &&
                    rewards.LootItemCount == 0, "Partial reward availability collapsed into numeric zero.");

            var lootFailure = new LeagueRewardsOverviewService(new FakeClient { LootFailure = true, MissionBody = "[]" })
                .ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(lootFailure.Available && !lootFailure.LootAvailable && lootFailure.MissionsAvailable &&
                    lootFailure.MissionStatusKnown, "Loot failure discarded healthy missions.");
            var missionFailure = new LeagueRewardsOverviewService(new FakeClient { MissionFailure = true })
                .ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(missionFailure.Available && missionFailure.LootAvailable && !missionFailure.MissionsAvailable,
                "Mission failure discarded healthy loot.");
            var unknownStatus = new LeagueRewardsOverviewService(new FakeClient { MissionBody = "[{}]" })
                .ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(unknownStatus.MissionsAvailable && !unknownStatus.MissionStatusKnown && unknownStatus.MissionItemCount == 1,
                "Unknown mission status was counted as a known zero.");
            var postgame = new LeagueInsightSnapshot
            {
                EndOfGame = new LeagueEndOfGameSummary
                {
                    Available = true,
                    Players = new[] { new LeagueEndOfGamePlayerLine { IsLocalPlayer = true, MinionsKnown = true, MinionsKilled = 0 } }
                }
            };
            var withMinions = LeagueInsightPresentation.Project(postgame, "EndOfGame")["postgame"];
            postgame.EndOfGame.Players[0].MinionsKnown = false;
            Require(withMinions != LeagueInsightPresentation.Project(postgame, "EndOfGame")["postgame"],
                "Known zero CS and missing CS rendered identically.");

            Require(LeagueBlockedPlayersService.ParseCount(Bytes("[]")) == 0 &&
                    LeagueBlockedPlayersService.ParseCount(Bytes("[{\"id\":\"fixture-a\"},{\"id\":\"fixture-a\"}]")) == 1 &&
                    !LeagueBlockedPlayersService.ParseCount(Bytes("[{}]")).HasValue &&
                    !LeagueBlockedPlayersService.ParseCount(Bytes("{}")).HasValue &&
                    !LeagueBlockedPlayersService.ParseCount(null).HasValue,
                "Blocked list count confused absent state with a validated collection.");
            var rank = new LeagueRankedQueueLine { QueueType = "RANKED_SOLO_5x5", Tier = "EMERALD", Division = "II" };
            Require(rank.Display.Contains("翡翠") && !rank.Display.Contains("EMERALD") && rank.Display.Contains("胜点未知"),
                "Rank display exposed raw enum or invented LP.");
            rank.Tier = null;
            Require(!rank.Display.Contains("未定级"), "Absent tier was presented as unranked.");
            var invalidLocal = new LeagueEndOfGameStatsService(new FakeClient
            {
                EogBody = "{\"gameId\":123,\"localPlayer\":{\"summonerId\":0},\"teams\":[{\"players\":[{\"summonerId\":0,\"stats\":{}}]}]}"
            }).ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(invalidLocal.Available && !invalidLocal.Players[0].IsLocalPlayer,
                "Zero summoner identity was attributed to the local player.");

            ValidateServiceNoticeEvidence();
            var reads = new FakeClient { FriendFailure = true, BlockedBody = "[]",
                ServiceNoticeBody = "[{\"severity\":\"warn\",\"heading\":\"Fixture maintenance\"}]" };
            var insights = new LeagueInsightService(reads);
            var idle = insights.ReadAsync("InProgress", CancellationToken.None).GetAwaiter().GetResult();
            Require(reads.Reads.Count == 0 && idle.Queue == null, "In-game insight loaded lobby data.");
            var overview = insights.ReadAsync("Lobby", CancellationToken.None).GetAwaiter().GetResult();
            Require(reads.SearchReads == 1 && reads.PartySearchReads == 1 && reads.LobbyReads == 2 &&
                    overview.Leaver.HasPenalty && overview.Leaver.ScopeVerified && overview.Queue.Available &&
                    reads.ServiceNoticeReads == 1 && reads.ShutdownReads == 1 && overview.ServiceStatus?.WarningCount == 1 &&
                    overview.Friends == null && overview.BlockedPlayerCount == 0 && overview.Rewards != null && overview.Rewards.LootAvailable,
                "Insight aggregation repeated search or lost a healthy group after another failed.");
            var rendered = LeagueInsightPresentation.Project(overview, "Lobby");
            Require(rendered.Count == 7 && rendered["penalty"] == overview.Leaver.Summary &&
                    rendered["server"] == overview.ServiceStatus.Summary &&
                    overview.Queue.LocalReadMilliseconds.HasValue && overview.Queue.LocalReadMilliseconds.Value >= 0 &&
                    rendered["queue"].Contains(LeagueQueueText.Format(UiTextKeys.LeagueQueueLocalReadTime,
                        overview.Queue.LocalReadMilliseconds.Value)) &&
                    rendered["postgame"] == LeagueInsightPresentation.Project(null, "Lobby")["postgame"],
                "Shared insight projection lost a group or exposed postgame data in lobby.");
            var disconnected = LeagueInsightPresentation.Project(overview, null);
            foreach (var value in disconnected.Values)
                Require(value == disconnected["queue"], "Disconnected insight retained phase data.");
            var estimated = LeagueQueueStatusService.ParseSearch(Bytes("{\"isCurrentlyInQueue\":true}"));
            Require(estimated.Available && estimated.InQueue && !estimated.EstimateKnown && !estimated.ElapsedKnown &&
                !estimated.LocalReadMilliseconds.HasValue &&
                !LeagueQueueStatusService.ParseSearch(Bytes("{}"), DateTime.UtcNow, 10).LocalReadMilliseconds.HasValue &&
                !LeagueQueueStatusService.ParseSearch(Bytes("{\"searchState\":\"Searching\"}"), DateTime.UtcNow, -1).LocalReadMilliseconds.HasValue,
                "Missing queue durations were presented as numeric data.");
            var fractional = LeagueQueueStatusService.ParseSearch(Bytes(
                @"{""searchState"":""Searching"",""timeInQueue"":59.9,""estimatedQueueTime"":0.25}"));
            Require(fractional.ElapsedKnown && fractional.EstimateKnown &&
                fractional.Summary.Contains(LeagueQueueText.Format(UiTextKeys.LeagueQueueStatusElapsed, 0, "59")) &&
                fractional.Summary.Contains(LeagueQueueText.Format(UiTextKeys.LeagueQueueOfficialEstimate, 1)) &&
                !fractional.Summary.Contains(UiTextRuntime.Text(UiTextKeys.LeagueQueueEstimateUnknown)),
                "Queue display must not advance the observed elapsed time or round a positive estimate into unknown.");
            var compatible = LeagueQueueStatusService.ParseSearch(Bytes(
                @"{""searchState"":""Searching"",""timeInQueue"":9,""estimatedQueueTimeInSeconds"":60}"));
            var canonical = LeagueQueueStatusService.ParseSearch(Bytes(
                @"{""searchState"":""Searching"",""timeInQueue"":9,""estimatedQueueTime"":30,""estimatedQueueTimeInSeconds"":60}"));
            Require(compatible.EstimateUsesCompatibilityField && compatible.EstimateKnown &&
                compatible.Summary.Contains(LeagueQueueText.Format(UiTextKeys.LeagueQueueCompatibilityEstimate, 60)) &&
                !canonical.EstimateUsesCompatibilityField && canonical.EstimatedSeconds == 30 &&
                canonical.Summary.Contains(LeagueQueueText.Format(UiTextKeys.LeagueQueueOfficialEstimate, 30)),
                "A compatibility-only queue estimate must not be presented as the canonical client field or override it.");
            var canonicalZero = LeagueQueueStatusService.ParseSearch(Bytes(
                @"{""searchState"":""Searching"",""timeInQueue"":9,""estimatedQueueTime"":0,""estimatedQueueTimeInSeconds"":60}"));
            var canonicalMalformed = LeagueQueueStatusService.ParseSearch(Bytes(
                @"{""searchState"":""Searching"",""timeInQueue"":9,""estimatedQueueTime"":{},""estimatedQueueTimeInSeconds"":60}"));
            var canonicalNull = LeagueQueueStatusService.ParseSearch(Bytes(
                @"{""searchState"":""Searching"",""timeInQueue"":9,""estimatedQueueTime"":null,""estimatedQueueTimeInSeconds"":60}"));
            Require(canonicalZero.Available && canonicalZero.EstimateKnown && canonicalZero.EstimatedSeconds == 0 &&
                !canonicalZero.EstimateUsesCompatibilityField &&
                canonicalMalformed.Available && !canonicalMalformed.EstimateKnown &&
                !canonicalMalformed.EstimateUsesCompatibilityField && canonicalMalformed.ElapsedKnown &&
                canonicalZero.Summary.Contains(UiTextRuntime.Text(UiTextKeys.LeagueQueueEstimateUnknown)) &&
                canonicalMalformed.Summary.Contains(UiTextRuntime.Text(UiTextKeys.LeagueQueueEstimateUnknown)) &&
                canonicalNull.EstimateUsesCompatibilityField && canonicalNull.EstimatedSeconds == 60,
                "Compatibility estimates should fill absent values, not override an explicit zero or unreadable canonical value.");
            var found = LeagueQueueStatusService.ParseSearch(Bytes(
                "{\"searchState\":\"Found\",\"estimatedQueueTimeInSeconds\":12,\"lowPriorityData\":{\"penaltyTime\":3,\"penaltyTimeRemaining\":0}}"));
            Require(found.Available && found.SearchState == "Found" && found.EstimateKnown &&
                found.EstimatedSeconds == 12 && found.ReportedLowPriority && found.PenaltyRemainingKnown &&
                found.PenaltySecondsRemaining == 0, "Queue-state or alternative estimate/penalty evidence was lost.");
            Require(!LeagueQueueStatusService.ParseSearch(Bytes(
                "{\"searchState\":\"Searching\",\"isCurrentlyInQueue\":false}")).Available &&
                !LeagueQueueStatusService.ParseSearch(Bytes(
                "{\"searchState\":\"Found\",\"isCurrentlyInQueue\":\"false\"}")).Available &&
                !LeagueQueueStatusService.ParseSearch(Bytes(
                "{\"searchState\":\"Abandoned\",\"isCurrentlyInQueue\":true}")).Available &&
                !LeagueQueueStatusService.ParseSearch(Bytes(
                "{\"searchState\":42,\"isCurrentlyInQueue\":true}")).Available,
                "Conflicting or malformed active queue evidence was presented as known.");
            var ended = LeagueQueueStatusService.ParseSearch(Bytes(
                "{\"searchState\":\"Abandoned\",\"isCurrentlyInQueue\":false}"));
            Require(ended.Available && !ended.InQueue, "Explicit inactive evidence was lost.");
            const string searchError = "{\"searchState\":\"Error\",\"isCurrentlyInQueue\":false,\"timeInQueue\":15,\"estimatedQueueTime\":30}";
            var reportedError = LeagueQueueStatusService.ParseSearch(Bytes(searchError));
            Require(!reportedError.Available && !reportedError.ElapsedKnown && !reportedError.EstimateKnown &&
                reportedError.Summary == UiTextRuntime.Text(UiTextKeys.LeagueQueueSearchReportedError),
                "An explicit client queue error must not display idle or residual queue timings.");
            var reportedAt = new DateTime(2026, 12, 6, 22, 30, 0, DateTimeKind.Utc);
            var timestampedError = LeagueQueueStatusService.ParseSearch(Bytes(searchError), reportedAt, 23);
            var readEvidence = LeagueQueueText.Format(UiTextKeys.LeagueQueueLocalReadTime, 23);
            Require(timestampedError.ObservedAtUtc == reportedAt && timestampedError.LocalReadMilliseconds == 23 &&
                timestampedError.Summary == reportedError.Summary + " · " + readEvidence + " · " +
                    LeagueQueueText.Format(UiTextKeys.LeagueQueueStatusObservedAt,
                        reportedAt.ToLocalTime().ToString("MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)) &&
                LeagueQueueStatusService.ParseSearch(Bytes(searchError), reportedAt, -1).LocalReadMilliseconds == null,
                "A client error can prove when it was read, but not any queue wait or estimate.");
            var faultyQueue = new LeagueInsightService(new FakeClient { SearchBody = searchError,
                ServiceNoticeBody = "[]" }).ReadAsync("Matchmaking", CancellationToken.None).GetAwaiter().GetResult();
            Require(!faultyQueue.Queue.Available && faultyQueue.Queue.ObservedAtUtc.HasValue &&
                faultyQueue.Leaver.Available && faultyQueue.ServiceStatus.Available &&
                LeagueInsightPresentation.Project(faultyQueue, "Matchmaking")["queue"] == faultyQueue.Queue.Summary &&
                faultyQueue.Queue.Summary.StartsWith(reportedError.Summary + " · ", StringComparison.Ordinal),
                "A fresh queue error receipt must reach the UI without suppressing independent restrictions or notices.");
        }

        private static void ValidateServiceNoticeEvidence()
        {
            var now = new DateTime(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc);
            var notices = LeagueServiceStatusService.Parse(Bytes(
                "[{\"severity\":\"info\",\"heading\":\"Info\"},{\"severity\":\"warn\",\"message\":\"Maintenance\"}," +
                "{\"severity\":\"error\",\"heading\":\"Error\"},{\"severity\":\"future\",\"heading\":\"Unknown\"}]"), now);
            Require(notices.Available && notices.InfoCount == 1 && notices.WarningCount == 1 &&
                notices.ErrorCount == 1 && notices.UnknownCount == 1 && notices.ObservedAtUtc == now &&
                notices.Labels.Select(x => x.Value).SequenceEqual(new[] { "Error", "Maintenance" }) &&
                notices.Summary.Contains(LeagueQueueText.Format(UiTextKeys.LeagueServiceErrorLabel, "Error")) &&
                notices.Summary.Contains(LeagueQueueText.Format(UiTextKeys.LeagueServiceWarningLabel, "Maintenance")),
                "Client service notices lost severity order, partial evidence or sample time.");
            var empty = LeagueServiceStatusService.Parse(Bytes("[]"), now);
            Require(empty.Available && empty.ErrorCount == 0 && empty.WarningCount == 0 &&
                empty.Summary.Contains(UiTextRuntime.Text(UiTextKeys.LeagueServiceNoticeNone)),
                "An empty notice feed was not distinguished from unknown service state.");
            var invalid = LeagueServiceStatusService.Parse(Bytes("[{},null,{\"severity\":\"future\"}]"), now);
            Require(!invalid.Available && invalid.UnknownCount == 3 &&
                !LeagueServiceStatusService.Parse(Bytes("{}"), now).Available &&
                !LeagueServiceStatusService.Parse(Bytes("null"), now).Available &&
                !LeagueServiceStatusService.Parse(null, now).Available &&
                !LeagueServiceStatusService.Parse(Bytes("[" + string.Join(",", Enumerable.Repeat("{}", 129)) + "]"), now).Available,
                "Malformed or oversized notice feed was presented as available.");
            var markup = LeagueServiceStatusService.Parse(Bytes(
                "[{\"severity\":\"error\",\"heading\":\"<b>unsafe</b>\",\"message\":\"Plain notice\"}," +
                "{\"severity\":\"warn\",\"heading\":\"" + new string('a', 100) + "\"}]"), now);
            Require(markup.Available && markup.Labels[0].Value == "Plain notice" && markup.Labels[1].Value.Length <= 81 &&
                !markup.Summary.Contains("<b>"), "Unbounded or markup-bearing incident text reached presentation.");
            var sameHeading = LeagueServiceStatusService.Parse(Bytes(
                "[{\"severity\":\"warn\",\"heading\":\"Maintenance\",\"message\":\"Queue delayed\"}," +
                "{\"severity\":\"warn\",\"heading\":\"Maintenance\",\"message\":\"Sign-in paused\"}," +
                "{\"severity\":\"info\",\"heading\":\"Maintenance\",\"message\":\"Queue delayed\"}]"), now);
            Require(sameHeading.WarningCount == 2 && sameHeading.InfoCount == 1 &&
                sameHeading.Labels.Select(x => x.Value).SequenceEqual(new[] { "Maintenance：Queue delayed", "Maintenance：Sign-in paused" }),
                "Distinct notice details must survive a shared title without duplicating identical labels.");
            var noDuplicateDetail = LeagueServiceStatusService.Parse(Bytes(
                "[{\"severity\":\"warn\",\"heading\":\"维护\",\"message\":\"维护\"}," +
                "{\"severity\":\"info\",\"heading\":\"Status\",\"message\":\"<b>markup</b>\"}]"), now);
            Require(noDuplicateDetail.Labels.Select(x => x.Value).SequenceEqual(new[] { "维护", "Status" }),
                "An identical or non-plain detail must not duplicate or replace its title.");
            var scalar = char.ConvertFromUtf32(0x20000);
            var unicode = LeagueServiceStatusService.Parse(Bytes(
                "[{\"severity\":\"info\",\"heading\":\"A" + scalar + "\\u202eB\"}]"), now);
            Require(unicode.Available && unicode.Labels.Single().Value == "A" + scalar + "B",
                "Valid Unicode notice text was lost or directional controls escaped sanitization.");
            var noErrorText = LeagueServiceStatusService.Parse(Bytes(
                "[{\"severity\":\"error\"},{\"severity\":\"warn\",\"heading\":\"same\"}," +
                "{\"severity\":\"info\",\"heading\":\"same\"},{\"severity\":\"info\",\"heading\":\"different\"}]"), now);
            Require(noErrorText.ErrorCount == 1 && noErrorText.Labels.Select(x => x.Value).SequenceEqual(new[] { "same", "different" }) &&
                noErrorText.Summary.Contains(LeagueQueueText.Format(UiTextKeys.LeagueServiceWarningLabel, "same")) &&
                !noErrorText.Summary.Contains(LeagueQueueText.Format(UiTextKeys.LeagueServiceErrorLabel, "same")),
                "A missing error caption or repeated label must not misattribute another notice's warning.");
            var corrupt = Bytes("[{\"severity\":\"info\",\"heading\":\"X\"}]");
            corrupt[Array.IndexOf(corrupt, (byte)'X')] = 0xff;
            Require(!LeagueServiceStatusService.Parse(corrupt, now).Available,
                "Invalid UTF-8 was treated as a valid notice feed.");
            var failed = new FakeClient { ServiceNoticeFailure = true };
            var result = new LeagueInsightService(failed).ReadAsync("Matchmaking", CancellationToken.None).GetAwaiter().GetResult();
            Require(failed.ServiceNoticeReads == 1 && result.ServiceStatus == null && result.Queue.Available &&
                result.Leaver.Available && LeagueInsightPresentation.Project(result, "Matchmaking")["server"] ==
                    UiTextRuntime.Text(UiTextKeys.LeagueServiceNoticeUnknown),
                "Optional service notice failure suppressed independent matchmaking evidence.");

            var upcoming = LeagueServiceStatusService.ParseMaintenance(Bytes("{\"reason\":\"platformmaintenance\",\"countdown\":0.25}"), now);
            var due = LeagueServiceStatusService.ParseMaintenance(Bytes("{\"countdown\":0}"), now);
            Require(upcoming?.Upcoming == true && upcoming.ObservedAtUtc == now && upcoming.RemainingSecondsAtObservation == 1 &&
                upcoming.Summary.Contains(LeagueQueueText.Format(UiTextKeys.LeagueServiceMaintenanceRemainingAtRead, 1)) &&
                due?.Upcoming == false && !due.RemainingSecondsAtObservation.HasValue &&
                LeagueServiceStatusService.ParseMaintenance(Bytes("{\"countdown\":2147483648}"), now) == null &&
                LeagueServiceStatusService.ParseMaintenance(Bytes("{\"reason\":null,\"countdown\":-1}"), now)?.Upcoming == false &&
                LeagueServiceStatusService.ParseMaintenance(Bytes("{\"reason\":\"LcuAlphaDisabled\",\"countdown\":0}"), now) == null &&
                LeagueServiceStatusService.ParseMaintenance(Bytes("{\"reason\":true,\"countdown\":0}"), now) == null &&
                LeagueServiceStatusService.ParseMaintenance(Bytes("{\"countdown\":\"0\"}"), now) == null &&
                LeagueServiceStatusService.ParseMaintenance(Bytes("{\"reason\":\"PlatformMaintenance\"}"), now) == null &&
                LeagueServiceStatusService.ParseMaintenance(Bytes("null"), now) == null,
                "Client-maintenance parsing treated a missing, malformed or unrelated notification as platform maintenance.");

            var independent = new FakeClient { ServiceNoticeFailure = true, ShutdownBody = "{\"countdown\":20}" };
            result = new LeagueInsightService(independent).ReadAsync("Matchmaking", CancellationToken.None).GetAwaiter().GetResult();
            Require(independent.ShutdownReads == 1 && result.MaintenanceNotice?.RemainingSecondsAtObservation == 20 && result.ServiceStatus == null &&
                result.Queue.Available && LeagueInsightPresentation.Project(result, "Matchmaking")["server"].StartsWith(result.MaintenanceNotice.Summary, StringComparison.Ordinal) &&
                !LeagueInsightPresentation.Project(result, "EndOfGame")["server"].Contains(result.MaintenanceNotice.Summary),
                "A failed ticker suppressed an independent maintenance notice or leaked it to the postgame surface.");

            var replacement = new LeagueInsightService(new QueueOwnerReplacementFixture { ReplaceOnPath = LeagueServiceStatusService.ShutdownPath })
                .ReadAsync("Matchmaking", CancellationToken.None).GetAwaiter().GetResult();
            Require(replacement.MaintenanceNotice == null && replacement.Queue == null,
                "Maintenance evidence survived a client-owner replacement.");
        }

        private static void ValidatePartyRestrictionEvidence()
        {
            const string room = "{\"partyId\":\"fixture-party\",\"gameConfig\":{\"queueId\":450}," +
                "\"localMember\":{\"summonerId\":1},\"members\":[{\"summonerId\":1},{\"summonerId\":2}]}";
            const string errors = "{\"errors\":[{\"penalizedSummonerId\":1,\"errorType\":\"QUEUE_DODGER\",\"penaltyTimeRemaining\":12.3}," +
                "{\"penalizedSummonerId\":99,\"errorType\":\"QUEUE_DODGER\",\"penaltyTimeRemaining\":999}," +
                "{\"penalizedSummonerId\":2,\"errorType\":\"QUEUE_DODGER\",\"penaltyTimeRemaining\":\"NaN\"}]}";
            var scoped = LeagueLeaverBusterService.ParsePartySearch(Bytes(errors), Bytes(room));
            Require(scoped.Available && scoped.ScopeVerified && scoped.Entries.Count == 2 &&
                scoped.MaxSecondsRemaining == 12.3 && !scoped.Entries[1].RemainingKnown,
                "Restrictions included unrelated members or invented a missing duration.");
            var unknown = LeagueLeaverBusterService.ParsePartySearch(Bytes("{\"errors\":[{\"errorType\":\"QUEUE_DODGER\"}]}"), Bytes(room));
            Require(!unknown.Available, "Unidentified penalty was presented as a clean party.");
            var clean = LeagueLeaverBusterService.ParsePartySearch(Bytes(
                "{\"errors\":[{\"penalizedSummonerId\":99,\"errorType\":\"QUEUE_DODGER\"}]}"), Bytes(room));
            Require(clean.Available && clean.ScopeVerified && !clean.HasPenalty, "Unrelated penalty contaminated current party.");
            var fixture = new FakeClient { PartyRoomBody = room, PartyErrorBody = errors, ChangeParty = true };
            var evidence = new LeagueLeaverBusterService(fixture).ReadRoomEvidenceAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(evidence == null && fixture.LobbyReads == 2 && fixture.PartySearchReads == 1,
                "Changed party membership accepted stale restriction data.");
            var fallback = new FakeClient { PartyRoomBody = room, PartyErrorBody = null, ChangeParty = false };
            var overview = new LeagueInsightService(fallback).ReadAsync("Matchmaking", CancellationToken.None).GetAwaiter().GetResult();
            Require(overview.Queue.Available && overview.Leaver.HasPenalty && !overview.Leaver.ScopeVerified,
                "Optional party restriction failure suppressed valid search or claimed scoped fallback.");
            var queueChange = new FakeClient { PartyRoomBody = room, SearchBody =
                "{\"searchState\":\"Searching\",\"queueId\":420,\"timeInQueue\":48,\"estimatedQueueTime\":112}" };
            var duringChange = new LeagueInsightService(queueChange).ReadAsync("Matchmaking", CancellationToken.None)
                .GetAwaiter().GetResult();
            Require(duringChange.Queue.RoomQueueConflict && duringChange.Queue.HistorySummary == null &&
                duringChange.Queue.ObservedAtUtc.HasValue &&
                duringChange.Queue.Summary.StartsWith(UiTextRuntime.Text(UiTextKeys.LeagueQueueRoomConflict) + " · ", StringComparison.Ordinal) &&
                !duringChange.Queue.Summary.Contains(LeagueQueueText.Format(UiTextKeys.LeagueQueueOfficialEstimate, 112)) &&
                queueChange.SearchReads == 1 && duringChange.Leaver.ScopeVerified,
                "Conflicting search and room queues must not display the wrong duration, while scoped restrictions stay visible.");
            queueChange.SearchBody = queueChange.SearchBody.Replace("420", "450");
            var aligned = new LeagueInsightService(queueChange).ReadAsync("Matchmaking", CancellationToken.None)
                .GetAwaiter().GetResult();
            Require(!aligned.Queue.RoomQueueConflict && aligned.Queue.Summary.Contains(
                LeagueQueueText.Format(UiTextKeys.LeagueQueueOfficialEstimate, 112)),
                "Agreement between search and the room keeps the client estimate.");
            var discoveryFailure = new LeagueInsightService(new QueueDiscoveryFailureFixture())
                .ReadAsync("Matchmaking", CancellationToken.None).GetAwaiter().GetResult();
            Require(discoveryFailure.Queue.Available && !discoveryFailure.Leaver.ScopeVerified,
                "Optional party scope discovery failure discarded independent search evidence.");
            var replaced = new LeagueInsightService(new QueueOwnerReplacementFixture())
                .ReadAsync("Matchmaking", CancellationToken.None).GetAwaiter().GetResult();
            Require(replaced.Queue == null && replaced.Leaver == null,
                "Known session replacement published stale search or restriction evidence.");
            var replacedDuringLobby = new LeagueInsightService(new QueueOwnerReplacementFixture
                { ReplaceOnPath = LeagueBlockedPlayersService.BlockedPlayersPath })
                .ReadAsync("Lobby", CancellationToken.None).GetAwaiter().GetResult();
            Require(replacedDuringLobby.Queue == null && replacedDuringLobby.Leaver == null &&
                replacedDuringLobby.BlockedPlayerCount == null && replacedDuringLobby.Rewards == null,
                "Lobby insight mixed results from distinct known sessions.");
            var disconnectedDuringLobby = new LeagueInsightService(new QueueOwnerReplacementFixture
                { ReplaceOnPath = LeagueBlockedPlayersService.BlockedPlayersPath, Disconnect = true })
                .ReadAsync("Lobby", CancellationToken.None).GetAwaiter().GetResult();
            Require(disconnectedDuringLobby.Queue == null && disconnectedDuringLobby.Friends == null &&
                disconnectedDuringLobby.BlockedPlayerCount == null && disconnectedDuringLobby.Rewards == null,
                "A lost owner must invalidate a partially assembled lobby overview.");
            var discoveredDuringQueue = new LeagueInsightService(new QueueOwnerReplacementFixture { StartUnknown = true })
                .ReadAsync("Matchmaking", CancellationToken.None).GetAwaiter().GetResult();
            Require(discoveredDuringQueue.Queue == null && discoveredDuringQueue.Leaver == null,
                "A newly discovered owner must not receive measurements from a previously unscoped read.");
            using (var canceled = new CancellationTokenSource())
            {
                canceled.Cancel();
                try
                {
                    new LeagueLeaverBusterService(fixture).ReadRoomEvidenceAsync(canceled.Token).GetAwaiter().GetResult();
                    throw new InvalidOperationException("Canceled party read returned a result.");
                }
                catch (OperationCanceledException) { }
            }
        }

        private sealed class QueueOwnerReplacementFixture : ILeagueClientApi, ILeagueClientAssetSessionSource
        {
            private LeagueClientSession _session = new LeagueClientSession("fixture", 1, 12345, "fixture", "https", "fixture", "HN1");
            private readonly LeagueClientSession _replacement = new LeagueClientSession("fixture", 2, 12346, "fixture-b", "https", "fixture", "HN2");
            internal string ReplaceOnPath = LeagueQueueStatusService.SearchPath;
            internal bool Disconnect, StartUnknown;
            public LeagueClientSession AssetSession => StartUnknown ? null : _session;

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (path == ReplaceOnPath)
                {
                    _session = Disconnect ? null : _replacement;
                    StartUnknown = false;
                }
                return Task.FromResult(path == LeagueQueueStatusService.SearchPath ?
                    Bytes("{\"searchState\":\"Searching\",\"queueId\":450,\"timeInQueue\":12,\"errors\":[]}") :
                    path == LeagueServiceStatusService.ShutdownPath ? Bytes("{\"countdown\":20}") : null);
            }
        }

        private sealed class QueueDiscoveryFailureFixture : ILeagueClientApi, ILeagueClientAssetSessionSource
        {
            public LeagueClientSession AssetSession { get { throw new InvalidOperationException("Fixture scope unavailable."); } }
            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                return Task.FromResult(path == LeagueQueueStatusService.SearchPath ?
                    Bytes("{\"isCurrentlyInQueue\":false,\"errors\":[]}") : null);
            }
        }

        private static void ValidateFriendObservationSpan()
        {
            var owner = new RoomFixture().Owner;
            var span = new LeagueFriendObservationSpan();
            var tick = System.Diagnostics.Stopwatch.Frequency;
            LeagueSocialRow Row(string id, string puuid, string name, string state) =>
                new LeagueSocialRow { Kind = "friend", Id = id, Puuid = puuid, Name = name, Availability = state };
            var longer = Row("friend-a", "player-a", "Z", "chat");
            var newer = Row("friend-b", "player-b", "A", "chat");
            var snapshot = new LeagueSocialSnapshot { Owner = owner, Self = "owner", Phase = "Lobby",
                Friends = new List<LeagueSocialRow> { longer } };
            span.Observe(snapshot, tick);
            Require(!longer.ObservedOnlineSpanSeconds.HasValue, "First observation is not online duration.");
            snapshot.Friends.Add(newer);
            span.Observe(snapshot, 31L * tick);
            Require(longer.ObservedOnlineSpanSeconds == 30 && !newer.ObservedOnlineSpanSeconds.HasValue &&
                new LeagueFriendRosterView(snapshot).Order(LeagueFriendRosterSort.ObservationSpan).SequenceEqual(new[] { 1, 2 }),
                "Known spans sort before newer unknown observations.");
            longer.Availability = "offline";
            span.Observe(snapshot, 61L * tick);
            Require(!longer.ObservedOnlineSpanSeconds.HasValue && newer.ObservedOnlineSpanSeconds == 30,
                "An offline update breaks the observed span.");
            longer.Availability = "chat";
            span.Observe(snapshot, 361L * tick + 1);
            Require(!longer.ObservedOnlineSpanSeconds.HasValue && !newer.ObservedOnlineSpanSeconds.HasValue,
                "Long gaps cannot connect two online samples.");
            snapshot.Friends.Add(Row("conflict", "player-b", "Other", "chat"));
            span.Observe(snapshot, 370L * tick);
            Require(!newer.ObservedOnlineSpanSeconds.HasValue, "A PUUID alias collision cannot retain an observed span.");
            snapshot.Self = "second-owner";
            span.Observe(snapshot, 380L * tick);
            Require(!longer.ObservedOnlineSpanSeconds.HasValue, "Accounts do not share passive observations.");
            span.Observe(null, 382L * tick);
            span.Observe(snapshot, 385L * tick);
            Require(!longer.ObservedOnlineSpanSeconds.HasValue, "Missing evidence clears the next roster baseline.");
        }

        private static void ValidateFriendRosterPresentation()
        {
            var friends = LeagueSocialManagementService.ParseRows(Bytes("[" +
                "{\"id\":\"a\",\"gameName\":\"Zulu\",\"tagLine\":\"CN1\",\"groupId\":1,\"note\":\"Weekly duo\",\"availability\":\"chat\"," +
                "\"lol\":{\"gameStatus\":\"inGame\",\"gameMode\":\"CLASSIC\",\"gameQueueType\":\"RANKED_SOLO_5x5\"," +
                "\"mapId\":\"11\",\"championId\":\"22\",\"level\":\"180\",\"rankedLeagueTier\":\"GOLD\",\"rankedLeagueDivision\":\"I\"}}," +
                "{\"id\":\"b\",\"gameName\":\"Alpha\",\"groupId\":2,\"availability\":\"offline\",\"summonerLevel\":183," +
                "\"lol\":{\"gameStatus\":\"inGame\",\"championId\":1,\"mapId\":11,\"rankedLeagueTier\":\"DIAMOND\",\"rankedLeagueDivision\":\"IV\"}}," +
                "{\"id\":\"c\",\"gameName\":\"Beta\",\"groupId\":1,\"availability\":\"future\",\"lol\":{\"gameStatus\":\"hosting_Custom\",\"championId\":5}}," +
                "{\"id\":\"d\",\"gameName\":\"Gamma\",\"groupId\":1,\"availability\":\"away\",\"lol\":{\"gameStatus\":\"hosting_Custom\",\"ptyType\":\"open\",\"pty\":\"{\\\"summoners\\\":[\\\"one\\\",\\\"two\\\"],\\\"maxPlayers\\\":5}\"}}" +
                "]"), "friend", includeActivity: true);
            var groups = LeagueSocialManagementService.ParseRows(Bytes("[{\"id\":1,\"name\":\"Team\"}]"), "group");
            var snapshot = new LeagueSocialSnapshot { Friends = friends, Groups = groups };
            var view = new LeagueFriendRosterView(snapshot);
            Require(view.Order(LeagueFriendRosterSort.Name).SequenceEqual(new[] { 2, 3, 4, 1, 5 }) &&
                view.Order(LeagueFriendRosterSort.Presence).SequenceEqual(new[] { 1, 4, 2, 3, 5 }) &&
                view.Order(LeagueFriendRosterSort.Rank).SequenceEqual(new[] { 2, 1, 3, 4, 5 }),
                "Friend sort must preserve stable command indices and keep non-friends reachable.");
            Require(view.Filter(LeagueFriendRosterSort.Name, 1, "weekly DUO").SequenceEqual(new[] { 1 }) &&
                view.Filter(LeagueFriendRosterSort.Rank, -1, "Zulu#CN1").SequenceEqual(new[] { 1 }) &&
                view.Filter(LeagueFriendRosterSort.Name, -1, "Zulu＃cn1").SequenceEqual(new[] { 1 }) &&
                view.Filter(LeagueFriendRosterSort.Name, -1, "　Ｚｕｌｕ＃ＣＮ１　").SequenceEqual(new[] { 1 }) &&
                view.Filter(LeagueFriendRosterSort.Name, 1, "　Ｚｕｌｕ　＃　ＣＮ１　", onlineOnly: true).SequenceEqual(new[] { 1 }) &&
                !view.Filter(LeagueFriendRosterSort.Name, 2, "Zulu # CN1").Any() &&
                !view.Filter(LeagueFriendRosterSort.Name, -1, "ulu # CN1").Any() &&
                !view.Filter(LeagueFriendRosterSort.Name, -1, "Zulu # # CN1").Any() &&
                !view.Filter(LeagueFriendRosterSort.Name, -1, "Zulu #").Any() &&
                view.Filter(LeagueFriendRosterSort.Name, -1, "Ｗｅｅｋｌｙ　ＤＵＯ").SequenceEqual(new[] { 1 }) &&
                !view.Filter(LeagueFriendRosterSort.Name, -1, "好友").Any() &&
                !view.Filter(LeagueFriendRosterSort.Name, -1, "CN1 · Weekly").Any() &&
                !view.Filter(LeagueFriendRosterSort.Default, 2, "Weekly").Any() &&
                !view.Filter(LeagueFriendRosterSort.Default, -1, "Team").Any() &&
                snapshot.At(1).Id == "a" && snapshot.At(2).Id == "b",
                "Name, notes and group filtering must never remap a social operation.");
            Require(view.Filter(LeagueFriendRosterSort.Presence, 1, "", onlineOnly: true).SequenceEqual(new[] { 1, 4 }) &&
                !view.Filter(LeagueFriendRosterSort.Default, 2, "", onlineOnly: true).Any(),
                "Only explicitly online friends match; offline, unknown and group rows must not shift action indices.");
            Require(friends[0].Activity.Status == "inGame" && friends[0].Activity.Champion == 22 &&
                friends[0].Activity.Level == 180 && friends[0].Activity.Map == 11 &&
                friends[0].Activity.Queue == "RANKED_SOLO_5x5" &&
                friends[1].Activity.Level == 183 && friends[1].Activity.Status == null &&
                !friends[1].Activity.Champion.HasValue && !friends[1].Activity.Map.HasValue &&
                friends[2].Activity.Status == null && !friends[2].Activity.Champion.HasValue &&
                friends[3].Activity.Status == "hosting" && friends[3].Activity.Party == "open",
                "Only display game context from recognized current presence, preserving independent rank and level.");
            var queueLabel = UiTextRuntime.Text(UiTextKeys.LeagueLiveQueue) + " ";
            var soloLabel = LeaguePresenceText.Get(null, LeaguePresenceUiTextKeys.RankedQueueSolo);
            var flexLabel = LeaguePresenceText.Get(null, LeaguePresenceUiTextKeys.RankedQueueFlex);
            Require(friends[0].Activity.Describe("chat").Contains(queueLabel + soloLabel) &&
                !friends[0].Activity.Describe("chat").Contains("RANKED_SOLO_5x5"),
                "The current friend queue should use its known readable title without changing the stored queue.");
            var distinctQueues = new Dictionary<string, object>
            {
                { "gameStatus", "inGame" }, { "gameMode", "CLASSIC" },
                { "gameQueueType", "FUTURE_QUEUE" },
                { "rankedLeagueQueue", "RANKED_FLEX_SR" },
                { "rankedLeagueTier", "GOLD" }
            };
            var separateFriend = new Dictionary<string, object> { { "lol", distinctQueues } };
            var separateDetails = LeagueFriendRosterActivity.Parse(separateFriend, "chat").Describe("chat");
            Require(separateDetails.Contains(UiTextRuntime.Text(UiTextKeys.LeagueSocialModeClassic)) &&
                !separateDetails.Contains("CLASSIC") && separateDetails.Contains(queueLabel + "FUTURE_QUEUE") && separateDetails.Contains(
                    UiTextRuntime.Text(UiTextKeys.LeagueSocialReportedRank) + " " + flexLabel) &&
                !LeagueFriendRosterActivity.Parse(separateFriend, "offline").Describe("offline").Contains("FUTURE_QUEUE"),
                "Unknown live queues remain literal, and displayed rank is not a substitute for current activity.");
            distinctQueues["gameMode"] = "ARAM";
            Require(LeagueFriendRosterActivity.Parse(separateFriend, "chat").Describe("chat")
                .Contains(UiTextRuntime.Text(UiTextKeys.LeagueSocialModeAram)), "ARAM is a mode, not evidence of an ordinary queue.");
            distinctQueues["gameMode"] = "FUTURE_MODE";
            Require(LeagueFriendRosterActivity.Parse(separateFriend, "chat").Describe("chat")
                .Contains("FUTURE_MODE"), "Unmapped modes must not be assigned a known mode label.");
            distinctQueues.Remove("gameQueueType");
            Require(!LeagueFriendRosterActivity.Parse(separateFriend, "chat").Describe("chat").Contains(queueLabel + flexLabel),
                "Missing current activity queue must not be filled with the friend's displayed rank queue.");
            Require(friends[3].Activity.Describe("away").Contains("2/5"),
                "The explicit current open-party occupancy should appear in the friend detail.");
            const long observed = 1780000000000L;
            var game = new Dictionary<string, object> { { "gameStatus", "inGame" }, { "timeStamp", "1779999876500" } };
            var activeFriend = new Dictionary<string, object> { { "lol", game } };
            var activity = LeagueFriendRosterActivity.Parse(activeFriend, "chat", observed);
            Require(activity.GameElapsedSecondsAtRead == 123 && activity.Describe("chat").Contains(
                    LeagueQueueText.Format(UiTextKeys.LeagueSocialGameElapsedAtRead, 2, "03")) &&
                !LeagueFriendRosterActivity.Parse(activeFriend, "offline", observed).GameElapsedSecondsAtRead.HasValue &&
                !LeagueFriendRosterActivity.Parse(activeFriend, "mobile", observed).GameElapsedSecondsAtRead.HasValue,
                "A friend game duration requires current desktop presence and a verified timestamp.");
            game["gameStatus"] = "championSelect";
            Require(!LeagueFriendRosterActivity.Parse(activeFriend, "chat", observed).GameElapsedSecondsAtRead.HasValue,
                "Champion selection must not show a game duration.");
            game["gameStatus"] = "inGame";
            foreach (var invalidTime in new object[] { null, "1779999876500.5", observed + 1, observed - 5400001, 1780000000L })
            {
                game["timeStamp"] = invalidTime;
                Require(!LeagueFriendRosterActivity.Parse(activeFriend, "chat", observed).GameElapsedSecondsAtRead.HasValue,
                    "Missing, malformed or implausible game timestamps must not turn into a duration.");
            }
            game["timeStamp"] = observed;
            Require(LeagueFriendRosterActivity.Parse(activeFriend, "chat", observed).GameElapsedSecondsAtRead == 0,
                "An observed start at the poll time is a known zero duration.");
            var party = new Dictionary<string, object> { { "gameStatus", "outOfGame" }, { "ptyType", "open" }, { "pty", "not-json" } };
            var partyFriend = new Dictionary<string, object> { { "lol", party } };
            Require(LeagueFriendRosterActivity.Parse(partyFriend, "chat").Party == null,
                "Malformed party details must not display an open party.");
            party["pty"] = "{\"summoners\":[\"one\",\"two\"],\"maxPlayers\":1}";
            Require(!LeagueFriendRosterActivity.Parse(partyFriend, "chat").Describe("chat").Contains("2/1"),
                "An impossible member count must not be shown.");
            party["pty"] = "{\"summoners\":[\"one\",\"two\"]}";
            Require(!LeagueFriendRosterActivity.Parse(partyFriend, "chat").Describe("chat").Contains("2/"),
                "Missing capacity must not be guessed from another queue.");
            party["pty"] = "{\"queueId\":450}";
            Require(LeagueFriendRosterActivity.Parse(partyFriend, "chat").Describe("chat").Contains("极地大乱斗"),
                "An explicit open-party queue is useful even if the friend does not expose occupancy.");
            party["pty"] = "{\"queueId\":9999}";
            Require(LeagueFriendRosterActivity.Parse(partyFriend, "chat").Describe("chat").Contains("#9999"),
                "A future party queue must show only its confirmed ID, not a guessed mode name.");
            party["pty"] = "{\"queueId\":\"450\"}";
            Require(!LeagueFriendRosterActivity.Parse(partyFriend, "chat").Describe("chat").Contains("极地大乱斗"),
                "An invalid queue ID type must not be interpreted as a known queue.");
            party["pty"] = "{\"queueId\":450}";
            party["ptyType"] = "closed";
            Require(!LeagueFriendRosterActivity.Parse(partyFriend, "chat").Describe("chat").Contains("极地大乱斗"),
                "The official open-party queue context is not inferred for closed parties.");
            party["ptyType"] = "open";
            Require(LeagueFriendRosterActivity.Parse(partyFriend, "offline").Party == null,
                "Offline friend data must not show retained party details.");
            snapshot.Owner = new RoomFixture().Owner; snapshot.Self = "self";
            friends[0].Puuid = "friend-a"; friends[1].Puuid = "friend-b";
            var reordered = new LeagueSocialSnapshot { Owner = snapshot.Owner, Self = snapshot.Self,
                Friends = new List<LeagueSocialRow> { friends[1], friends[0] } };
            Require(LeagueFriendRosterView.ResolveSelection(snapshot, reordered, friends[0]) == 2,
                "The same verified friend must stay selected after roster order changes.");
            var ambiguousPrior = new LeagueSocialSnapshot { Owner = snapshot.Owner, Self = snapshot.Self,
                Friends = new List<LeagueSocialRow> { friends[0], friends[1],
                    new LeagueSocialRow { Id = friends[0].Id, Puuid = "different-puuid" } } };
            Require(LeagueFriendRosterView.ResolveSelection(ambiguousPrior, reordered, friends[0]) == 0,
                "A clean refresh must not turn an ambiguous original friend selection into a ready-to-use target.");
            reordered.Self = "other-account";
            Require(LeagueFriendRosterView.ResolveSelection(snapshot, reordered, friends[0]) == 0,
                "A shared friend must not carry selection across accounts.");
            reordered.Self = snapshot.Self;
            reordered.Friends.Add(new LeagueSocialRow { Id = "replacement", Puuid = friends[0].Puuid });
            Require(LeagueFriendRosterView.ResolveSelection(snapshot, reordered, friends[0]) == 0,
                "A conflicting friend identity must clear the selection.");
            reordered.Friends.RemoveRange(1, 2);
            Require(LeagueFriendRosterView.ResolveSelection(snapshot, reordered, friends[0]) == 0,
                "A vanished friend must not select a replacement row.");
            var inGame = UiTextRuntime.Text(UiTextKeys.LeagueSocialInGame);
            Require(friends[0].RosterLabel.Contains("Zulu#CN1 · " + inGame + " · Weekly duo") &&
                !friends[0].Label.Contains(inGame) &&
                friends[1].RosterLabel.Contains(UiTextRuntime.Text(UiTextKeys.LeagueSocialOffline)) &&
                !friends[1].RosterLabel.Contains(inGame) &&
                friends[2].RosterLabel.Contains(UiTextRuntime.Text(UiTextKeys.LeagueSocialUnknownPresence)) &&
                groups[0].RosterLabel == groups[0].Label &&
                !view.Filter(LeagueFriendRosterSort.Default, -1, inGame).Any(),
                "Compact roster activity must not change searchable labels, indices, or offline evidence.");
            Require(LeagueSocialManagementService.ParseRows(Bytes("[{\"id\":\"a\",\"availability\":\"chat\"}]"),
                "friend")[0].Activity == null, "Background friend consumers must avoid the management projection.");
        }

        private static void ValidateSocialManagement()
        {
            var owner = new RoomFixture().Owner;
            var snapshot = new LeagueSocialSnapshot { Owner = owner, Self = "self-puuid", Phase = "None",
                Friends = LeagueSocialManagementService.ParseRows(Bytes("[{\"id\":\"friend-1@chat\",\"puuid\":\"friend-puuid\",\"gameName\":\"Ally\",\"gameTag\":\"CN1\",\"groupId\":0,\"note\":\"old\"}]"), "friend"),
                Requests = LeagueSocialManagementService.ParseRows(Bytes("[{\"puuid\":\"request-in\",\"gameName\":\"Incoming\",\"tagLine\":\"CN1\",\"direction\":\"in\"},{\"puuid\":\"request-out\",\"gameName\":\"Outgoing\",\"tagLine\":\"CN1\",\"direction\":\"out\"}]"), "request"),
                Groups = LeagueSocialManagementService.ParseRows(Bytes("[{\"id\":0,\"name\":\"Default\",\"isMetaGroup\":false,\"isLocalized\":true},{\"id\":2,\"name\":\"Team\",\"isMetaGroup\":false,\"isLocalized\":false,\"collapsed\":false,\"priority\":1}]"), "group"),
                Blocked = LeagueSocialManagementService.ParseRows(Bytes("[{\"id\":\"blocked-1\",\"puuid\":\"blocked-puuid\",\"gameName\":\"Blocked\"}]"), "blocked") };
            string method, path, body;
            Require(snapshot.Rows.Count() == 6, "Social roster projection failed.");
            Require(snapshot.SelectableGroups().Select(x => x.Group.Value).SequenceEqual(new[] { 2, 0 }) &&
                snapshot.At(4).Group == 0 && snapshot.At(5).Group == 2, "Group display order must not change command indices.");
            Require(snapshot.CanEditNote(snapshot.At(1)), "Existing group must allow note edits.");
            snapshot.At(1).Group = 42;
            Require(!snapshot.CanEditNote(snapshot.At(1)) &&
                !LeagueSocialManagementService.TryBuild(snapshot, LeagueSocialAction.SetNote, 1, -1, "new", out method, out path, out body) &&
                !LeagueSocialManagementService.TryBuild(snapshot, LeagueSocialAction.MoveFriend, 1, -1, "", out method, out path, out body),
                "Missing original group must not select an implicit move target or authorize note edits.");
            snapshot.At(1).Group = 0;
            Require(LeagueSocialManagementService.TryBuild(snapshot, LeagueSocialAction.SetNote, 1, -1, " new ", out method, out path, out body) &&
                body.Contains("\"note\":\" new \""), "Explicit note whitespace must be preserved.");
            Require(LeagueSocialManagementService.TryBuild(snapshot, LeagueSocialAction.Request, 0, -1, "New#CN1", out method, out path, out body) &&
                method == "POST" && path == LeagueSocialManagementService.RequestsPath && body.Contains("\"tagLine\":\"CN1\""),
                "Friend request must use explicit Riot ID.");
            Require(!LeagueSocialManagementService.TryBuild(snapshot, LeagueSocialAction.Request, 0, -1, "Ally#CN1", out method, out path, out body),
                "Existing friend must not be requested again.");
            Require(LeagueSocialManagementService.TryBuild(snapshot, LeagueSocialAction.Accept, 2, -1, "", out method, out path, out body) &&
                method == "PUT" && path.EndsWith("/request-in") &&
                !LeagueSocialManagementService.TryBuild(snapshot, LeagueSocialAction.Accept, 3, -1, "", out method, out path, out body),
                "Only incoming requests may be accepted.");
            Require(LeagueSocialManagementService.TryBuild(snapshot, LeagueSocialAction.Cancel, 3, -1, "", out method, out path, out body) &&
                method == "DELETE" && path.EndsWith("/request-out"), "Outgoing cancellation contract drifted.");
            Require(LeagueSocialManagementService.TryBuild(snapshot, LeagueSocialAction.MoveFriend, 1, 2, "", out method, out path, out body) &&
                body.Contains("\"groupId\":2") && body.Contains("\"note\":\"old\"") && path.EndsWith("/friend-1%40chat"),
                "Move must preserve note and escape the observed friend ID.");
            Require(LeagueSocialManagementService.TryBuild(snapshot, LeagueSocialAction.SetNote, 1, -1, "new", out method, out path, out body) &&
                body.Contains("\"groupId\":0") && body.Contains("\"note\":\"new\""), "Note write must preserve group zero.");
            Require(!LeagueSocialManagementService.TryBuild(snapshot, LeagueSocialAction.RemoveGroup, 4, -1, "", out method, out path, out body) &&
                LeagueSocialManagementService.TryBuild(snapshot, LeagueSocialAction.RemoveGroup, 5, -1, "", out method, out path, out body),
                "Only an explicitly editable empty group may be deleted.");
            Require(LeagueSocialManagementService.TryBuild(snapshot, LeagueSocialAction.Block, 1, -1, "", out method, out path, out body) &&
                method == "POST" && body.Contains("\"id\":\"friend-puuid\""), "Block must use observed PUUID.");
            Require(LeagueSocialManagementService.TryBuild(snapshot, LeagueSocialAction.Unblock, 6, -1, "", out method, out path, out body) &&
                method == "DELETE" && path.EndsWith("/blocked-1") && body == null, "Unblock must carry identity in path.");
            var observed = new LeagueSocialSnapshot { Owner = owner, Self = snapshot.Self, Phase = "None",
                Friends = LeagueSocialManagementService.ParseRows(Bytes("[{\"id\":\"friend-1@chat\",\"puuid\":\"friend-puuid\",\"groupId\":2,\"note\":\"old\"}]"), "friend"),
                Blocked = new List<LeagueSocialRow>() };
            Require(LeagueSocialManagementService.Confirms(snapshot, observed, LeagueSocialAction.MoveFriend, 1, 2, "") &&
                LeagueSocialManagementService.Confirms(snapshot, observed, LeagueSocialAction.Unblock, 6, -1, "") &&
                !LeagueSocialManagementService.Confirms(snapshot, observed, LeagueSocialAction.Cancel, 3, -1, ""),
                "Readback must distinguish absent collection from confirmed removal.");
            Require(LeagueSocialManagementService.TryBuild(snapshot, LeagueSocialAction.ToggleGroup, 5, -1, "", out method, out path, out body) &&
                body.Contains("\"collapsed\":true") && body.Contains("\"priority\":1"),
                "Group toggle must preserve name and priority.");
            observed.Groups = new List<LeagueSocialRow> { new LeagueSocialRow { Id = "2", Name = "New name",
                Meta = false, Localized = false, Collapsed = false, Priority = 2 } };
            Require(!LeagueSocialManagementService.Confirms(snapshot, observed, LeagueSocialAction.RenameGroup, 5, -1, "New name"),
                "Rename must not confirm when the paired priority changed.");
            observed.Groups[0].Priority = 1;
            Require(LeagueSocialManagementService.Confirms(snapshot, observed, LeagueSocialAction.RenameGroup, 5, -1, "New name"),
                "Rename must confirm the exact name and preserved fields.");
            var otherGroup = new LeagueSocialRow { Kind = "group", Id = "3", Group = 3, Name = "Friends",
                Meta = false, Localized = false, Collapsed = true, Priority = 5 };
            snapshot.Groups.Add(otherGroup);
            Require(snapshot.SelectableGroups().First().Id == "3" && snapshot.At(5).Id == "2" &&
                LeagueSocialManagementService.TryBuild(snapshot, LeagueSocialAction.PrioritizeGroup, 5, -1, "", out method, out path, out body) &&
                method == "PUT" && path == LeagueSocialManagementService.GroupsPath + "/2" &&
                body.Contains("\"name\":\"Team\"") && body.Contains("\"collapsed\":false") && body.Contains("\"priority\":6") &&
                !LeagueSocialManagementService.TryBuild(snapshot, LeagueSocialAction.PrioritizeGroup, 4, -1, "", out method, out path, out body) &&
                !LeagueSocialManagementService.TryBuild(snapshot, LeagueSocialAction.PrioritizeGroup, 6, -1, "", out method, out path, out body),
                "Group priority uses one observed custom ID, preserves its other fields, and skips default or already-first groups.");
            observed.Groups = new List<LeagueSocialRow> {
                new LeagueSocialRow { Kind = "group", Id = "2", Group = 2, Name = "Team",
                    Meta = false, Localized = false, Collapsed = false, Priority = 6 },
                new LeagueSocialRow { Kind = "group", Id = "3", Group = 3, Name = "Friends",
                    Meta = false, Localized = false, Collapsed = true, Priority = 5 } };
            Require(LeagueSocialManagementService.Confirms(snapshot, observed, LeagueSocialAction.PrioritizeGroup, 5, -1, "") &&
                observed.SelectableGroups().First().Id == "2", "Priority receipt must confirm and display the new order.");
            observed.Groups[1].Priority = 6;
            Require(!LeagueSocialManagementService.Confirms(snapshot, observed, LeagueSocialAction.PrioritizeGroup, 5, -1, ""),
                "A competing move must not falsely confirm sole first rank.");
            snapshot.Groups.Remove(otherGroup);
            observed.Groups = new List<LeagueSocialRow> { new LeagueSocialRow { Id = "2", Name = "New name",
                Meta = false, Localized = false, Collapsed = false, Priority = 1 } };
            observed.Phase = "Lobby";
            Require(!LeagueSocialManagementService.Confirms(snapshot, observed, LeagueSocialAction.RenameGroup, 5, -1, "New name"),
                "Changed phase must not confirm social mutation.");
            observed.Phase = "None";
            observed.Requests = new List<LeagueSocialRow>();
            observed.Friends.Add(new LeagueSocialRow { Kind = "friend", Id = "request-out", Puuid = "request-out" });
            Require(!LeagueSocialManagementService.Confirms(snapshot, observed, LeagueSocialAction.Cancel, 3, -1, ""),
                "Request disappearing because it became a friend must not confirm cancellation.");
            observed.Self = "different";
            Require(!LeagueSocialManagementService.Confirms(snapshot, observed, LeagueSocialAction.Unblock, 6, -1, ""),
                "Changed account must not confirm a mutation.");
            Require(LeagueSocialManagementService.ParseRows(Bytes("[{\"id\":\"../bad\"}]"), "friend") == null &&
                LeagueSocialManagementService.ParseRows(Bytes("[{\"puuid\":\"request-in\",\"direction\":\"unknown\"}]"), "request") == null,
                "Invalid identities and unknown request directions must not authorize writes.");
        }

        private static void ValidateSocialTransactions()
        {
            var api = new SocialFixture();
            var service = new LeagueSocialManagementService(api, api, () => api.Owner);
            var snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(snapshot != null && snapshot.Rows.Count() == 3, "Social transaction initial catalog unavailable.");
            var result = service.ApplyAsync(snapshot, LeagueSocialAction.ToggleGroup, 3, -1, "", CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Snapshot.At(3).Collapsed == true && api.Writes == 1,
                "Group expand/collapse must read back the new state.");
            api.Apply = false;
            result = service.ApplyAsync(result.Snapshot, LeagueSocialAction.SetNote, 1, -1, "pending", CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && api.Writes == 2, "HTTP success alone must not confirm a social write.");
            result = service.ApplyAsync(result.Snapshot, LeagueSocialAction.ToggleGroup, 3, -1, "", CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && api.Writes == 2,
                "A different social mutation must not overwrite an unresolved unchanged transaction.");
            api.Note = "external";
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            api.StatusCode = 403;
            result = service.ApplyAsync(snapshot, LeagueSocialAction.SetNote, 1, -1, "next", CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "rejected" && api.Writes == 3, "Explicit client rejection must remain distinguishable.");
            api.StatusCode = 204; api.Apply = true;
            result = service.ApplyAsync(snapshot, LeagueSocialAction.SetNote, 1, -1, "next", CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Snapshot.At(1).Note == "next" && api.Writes == 4,
                "A new explicit action after rejection must confirm its exact note.");
            snapshot = result.Snapshot;
            var reads = api.CatalogReads;
            api.Self = "other-puuid";
            result = service.ApplyAsync(snapshot, LeagueSocialAction.SetNote, 1, -1, "wrong account", CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Snapshot == null && api.CatalogReads == reads && api.Writes == 4,
                "Changed account must not receive a stale social catalog read or write.");
        }

        private static void ValidateFriendBatchRemoval()
        {
            var api = new SocialFixture();
            api.FriendIds.AddRange(new[] { "friend-2", "friend-3" });
            var service = new LeagueSocialManagementService(api, api, () => api.Owner);
            var snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            var invalid = service.RemoveFriendsAsync(snapshot, new[] { 1, 1 }, CancellationToken.None).GetAwaiter().GetResult();
            Require(invalid.State == "stale" && api.Writes == 0, "Duplicate selected friends must be rejected before any write.");
            var result = service.RemoveFriendsAsync(snapshot, new[] { 1, 3 }, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Removed == 2 && result.Requested == 2 &&
                api.RemovalAttempts.SequenceEqual(new[] { "friend-1", "friend-3" }) &&
                result.Snapshot.Friends.Select(row => row.Id).SequenceEqual(new[] { "friend-2" }),
                "Removing an earlier friend must not retarget the next selected index.");

            api = new SocialFixture { RejectRemoval = "friend-2" };
            api.FriendIds.AddRange(new[] { "friend-2", "friend-3" });
            service = new LeagueSocialManagementService(api, api, () => api.Owner);
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            result = service.RemoveFriendsAsync(snapshot, new[] { 1, 2, 3 }, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "rejected" && result.Removed == 1 && result.Requested == 3 &&
                api.RemovalAttempts.SequenceEqual(new[] { "friend-1", "friend-2" }),
                "A confirmed partial batch must stop on rejection and preserve exact progress.");
            api.Self = "next-account";
            result = service.RemoveFriendsAsync(result.Snapshot, new[] { 2 }, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Removed == 0 && api.RemovalAttempts.Count == 2,
                "A changed account must receive none of the pending writes.");

            api = new SocialFixture { Apply = false };
            api.FriendIds.Add("friend-2");
            service = new LeagueSocialManagementService(api, api, () => api.Owner);
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            result = service.RemoveFriendsAsync(snapshot, new[] { 1, 2 }, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && result.Removed == 0 && api.RemovalAttempts.Count == 1,
                "An unobserved receipt must stop subsequent deletes.");
            result = service.RemoveFriendsAsync(snapshot, new[] { 1, 2 }, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && api.RemovalAttempts.Count == 1,
                "Retrying an unchanged unverified batch must not duplicate a delete.");

            api = new SocialFixture();
            api.FriendIds.AddRange(new[] { "friend-2", "friend-3" });
            api.AfterRemoval = () => api.FriendIds.Remove("friend-2");
            service = new LeagueSocialManagementService(api, api, () => api.Owner);
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            result = service.RemoveFriendsAsync(snapshot, new[] { 1, 2, 3 }, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Removed == 1 && api.RemovalAttempts.Count == 1 &&
                result.Snapshot.Friends.Single().Id == "friend-3",
                "A disappearance outside the batch must not count as a deletion or retarget later work.");

            using (var cancellation = new CancellationTokenSource())
            {
                api = new SocialFixture { AfterRemoval = cancellation.Cancel };
                api.FriendIds.Add("friend-2");
                service = new LeagueSocialManagementService(api, api, () => api.Owner);
                snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
                var canceled = false;
                try { service.RemoveFriendsAsync(snapshot, new[] { 1, 2 }, cancellation.Token).GetAwaiter().GetResult(); }
                catch (OperationCanceledException) { canceled = true; }
                Require(canceled && api.RemovalAttempts.SequenceEqual(new[] { "friend-1" }) &&
                    api.FriendIds.SequenceEqual(new[] { "friend-2" }),
                    "Closing the social surface must not let the batch dispatch another removal.");
            }
        }

        private sealed class SocialFixture : ILeagueClientApi, ILeagueSocialWriteApi
        {
            internal LeagueClientSession Owner = new RoomFixture().Owner;
            internal string Self = "self-puuid", Note = "old";
            internal bool Apply = true, Collapsed;
            internal int Writes, CatalogReads, StatusCode = 204;
            internal readonly List<string> FriendIds = new List<string> { "friend-1" };
            internal readonly List<string> RemovalAttempts = new List<string>();
            internal string RejectRemoval;
            internal Action AfterRemoval;
            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                var json = new System.Web.Script.Serialization.JavaScriptSerializer();
                if (path == LeaguePostGameAutomationController.GameflowPhasePath) return Task.FromResult(Bytes("\"None\""));
                if (path == LeaguePostGameAutomationController.CurrentSummonerPath)
                    return Task.FromResult(Bytes(json.Serialize(new { puuid = Self })));
                CatalogReads++;
                if (path == LeagueSocialManagementService.FriendsPath)
                    return Task.FromResult(Bytes(json.Serialize(FriendIds.Select(id => new
                    { id, puuid = id == "friend-1" ? "friend-puuid" : "peer-" + id, gameName = "Ally", groupId = 0, note = Note }))));
                if (path == LeagueSocialManagementService.GroupsPath)
                    return Task.FromResult(Bytes(json.Serialize(new[] {
                        new { id = 0, name = "Default", isMetaGroup = false, isLocalized = true, collapsed = false, priority = 0 },
                        new { id = 2, name = "Team", isMetaGroup = false, isLocalized = false, collapsed = Collapsed, priority = 1 }
                    })));
                if (path == LeagueSocialManagementService.RequestsPath || path == LeagueSocialManagementService.BlockedPath)
                    return Task.FromResult(Bytes("[]"));
                return Task.FromResult<byte[]>(null);
            }
            public Task<LeagueClientWriteResponse> TryApplySocialAsync(LeagueSocialSnapshot expected,
                LeagueSocialAction action, int index, int group, string text, CancellationToken token)
            {
                Require(expected.Self == Self && LeagueEncounterReplayService.SessionMatches(expected.Owner, Owner),
                    "Social writer received a changed owner.");
                Writes++;
                if (action == LeagueSocialAction.RemoveFriend)
                {
                    var id = expected.At(index).Id;
                    RemovalAttempts.Add(id);
                    if (id == RejectRemoval) return Task.FromResult(new LeagueClientWriteResponse { StatusCode = 403 });
                    if (Apply && StatusCode == 204)
                    {
                        FriendIds.Remove(id);
                        AfterRemoval?.Invoke();
                    }
                }
                if (Apply && StatusCode == 204)
                {
                    if (action == LeagueSocialAction.ToggleGroup) Collapsed = !Collapsed;
                    if (action == LeagueSocialAction.SetNote) Note = text;
                }
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = StatusCode });
            }
        }

        private static void ValidatePostgameComparison()
        {
            var fixture = new FakeClient();
            var reader = new LeagueEndOfGameStatsService(fixture);
            var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
            object BuildTeam(int team, bool own, bool missingGold = false, bool duplicate = false, bool invalidVision = false, bool missingKills = false, int localAssists = -1, bool positiveTeamKills = false, int localDamage = -1, bool missingAllyDamage = false, int localGold = -1, bool missingAllyGold = false,
                int? turretDamage = null, bool incompleteTurretDamage = false, int? teammateHealing = null,
                int? teammateShielding = null, bool incompleteHealing = false, int? localHealing = null,
                int? objectiveDamage = null, int? localObjectiveDamage = null, int? wardsPlaced = null, int? wardsKilled = null,
                bool alliedVision = false)
            {
                return new { teamId = team, isPlayerTeam = own, players = Enumerable.Range(0, 5).Select(i =>
                {
                    var stats = new Dictionary<string, long> { ["TOTAL_DAMAGE_DEALT_TO_CHAMPIONS"] = own ? 0 : 4,
                        ["MINIONS_KILLED"] = own ? 6 : 5, ["NEUTRAL_MINIONS_KILLED"] = own ? 2 : 1,
                        ["TOTAL_DAMAGE_TAKEN"] = own ? 10 : 12, ["VISION_SCORE"] = invalidVision && i == 0 ? -1 : own ? (alliedVision ? (i == 0 ? 8 : 3) : 0) : 3 };
                    if (own && localDamage >= 0) stats["TOTAL_DAMAGE_DEALT_TO_CHAMPIONS"] = i == 0 ? localDamage : 2;
                    if (wardsPlaced.HasValue) stats["WARD_PLACED"] = wardsPlaced.Value;
                    if (wardsKilled.HasValue) stats["WARD_KILLED"] = wardsKilled.Value;
                    if (turretDamage.HasValue && (!incompleteTurretDamage || i < 4))
                        stats["TOTAL_DAMAGE_DEALT_TO_TURRETS"] = turretDamage.Value;
                    if (objectiveDamage.HasValue)
                        stats["TOTAL_DAMAGE_DEALT_TO_OBJECTIVES"] = own && i == 0 && localObjectiveDamage.HasValue
                            ? localObjectiveDamage.Value : objectiveDamage.Value;
                    if (teammateHealing.HasValue && (!incompleteHealing || i < 4))
                        stats["TOTAL_HEAL_ON_TEAMMATES"] = own && i == 0 && localHealing.HasValue
                            ? localHealing.Value : teammateHealing.Value;
                    if (teammateShielding.HasValue)
                        stats["TOTAL_DAMAGE_SHIELDED_ON_TEAMMATES"] = teammateShielding.Value;
                    // Total healing includes other sources and must not be used as a fallback.
                    stats["TOTAL_HEAL"] = 100;
                    if (own && missingAllyDamage && i == 4) stats.Remove("TOTAL_DAMAGE_DEALT_TO_CHAMPIONS");
                    if ((!missingGold || i > 0) && (!own || !missingAllyGold || i != 4))
                        stats.Add("GOLD_EARNED", own ? (i == 0 && localGold >= 0 ? localGold : 10) : 8);
                    if (!missingKills || i > 0) stats.Add("CHAMPIONS_KILLED", own ? (positiveTeamKills ? 1 : 0) : i);
                    if (own && i == 0 && localAssists >= 0) stats.Add("ASSISTS", localAssists);
                    return new { summonerId = duplicate && i == 4 ? 3000000100L : 3000000000L + team + i,
                        summonerName = own && i == 0 ? "fixture-player-marker" : null, botPlayer = false, stats };
                }).ToArray() };
            }
            LeagueEndOfGameSummary Read(object first, object second, string mode = "CLASSIC", bool early = false)
            {
                fixture.EogBody = serializer.Serialize(new { gameId = 8000000341L, gameMode = mode, invalid = false,
                    gameEndedInEarlySurrender = early, localPlayer = new { summonerId = 3000000100L }, teams = new[] { first, second } });
                return reader.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            }
            var result = Read(BuildTeam(200, false), BuildTeam(100, true));
            var teamSummary = result.TeamComparison();
            var cleanBody = fixture.EogBody;
            const string fixtureName = "fixture-player-marker", unicodeName = "\u6D4B\u8BD5";
            fixture.EogBytes = Encoding.UTF8.GetBytes(cleanBody.Replace(fixtureName, unicodeName));
            var unicodeScoreboard = reader.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(unicodeScoreboard.Players.Single(player => player.IsLocalPlayer).DisplayName == unicodeName &&
                unicodeScoreboard.TeamComparison().SequenceEqual(teamSummary),
                "A Unicode player label must preserve both the name and verified comparisons.");
            var damaged = Encoding.UTF8.GetBytes(cleanBody);
            damaged[cleanBody.IndexOf(fixtureName, StringComparison.Ordinal)] = 0xff;
            fixture.EogBytes = damaged;
            Require(!reader.ReadAsync(CancellationToken.None).GetAwaiter().GetResult().Available,
                "An unreadable scoreboard must not publish partial text or a verified comparison.");
            fixture.EogBytes = Encoding.UTF8.GetBytes(cleanBody + new string(' ', 2 * 1024 * 1024));
            Require(!reader.ReadAsync(CancellationToken.None).GetAwaiter().GetResult().Available,
                "An oversized scoreboard must remain unavailable.");
            fixture.EogBytes = null;
            var expectedGoldShare = LeagueQueueText.Format(UiTextKeys.LeaguePostgameGoldShare,
                0.2m.ToString("P1", System.Globalization.CultureInfo.CurrentCulture), "10", "50");
            var zeroGoldShare = LeagueQueueText.Format(UiTextKeys.LeaguePostgameGoldShare,
                0m.ToString("P1", System.Globalization.CultureInfo.CurrentCulture), "0", "40");

            Require(teamSummary.SequenceEqual(new[] { LeagueQueueText.Format(UiTextKeys.LeaguePostgameCompareDamage, "0", "20"),
                LeagueQueueText.Format(UiTextKeys.LeaguePostgameCompareGold, "50", "40"),
                LeagueQueueText.Format(UiTextKeys.LeaguePostgameCompareCs, "40", "30"),
                LeagueQueueText.Format(UiTextKeys.LeaguePostgameCompareDamageTaken, "50", "60"),
                LeagueQueueText.Format(UiTextKeys.LeaguePostgameCompareVision, "0", "15"),
                LeagueQueueText.Format(UiTextKeys.LeaguePostgameCompareKills, "0", "10"), expectedGoldShare }),
                "Postgame comparisons did not retain sorted team identity, known zero or total lane and jungle CS.");
            var insight = new LeagueInsightSnapshot { EndOfGame = result };
            Require(LeagueInsightPresentation.Project(insight, "EndOfGame")["postgame"].EndsWith(string.Join("\n", teamSummary), StringComparison.Ordinal) &&
                !LeagueInsightPresentation.Project(insight, "Lobby")["postgame"].Contains(teamSummary[0]),
                "Postgame team comparison escaped its phase or did not reach the shared insights presentation.");
            var visionShare = LeagueQueueText.Format(UiTextKeys.LeaguePostgameVisionShare,
                0.4m.ToString("P1", System.Globalization.CultureInfo.CurrentCulture), "8", "20");
            var alliedVisionOnly = Read(BuildTeam(200, false, invalidVision: true), BuildTeam(100, true, alliedVision: true));
            Require(alliedVisionOnly.TeamComparison().Contains(visionShare) &&
                LeagueInsightPresentation.Project(new LeagueInsightSnapshot { EndOfGame = alliedVisionOnly }, "EndOfGame")
                    ["postgame"].Contains(visionShare) &&
                !Read(BuildTeam(200, false), BuildTeam(100, true, invalidVision: true, alliedVision: true))
                    .TeamComparison().Contains(visionShare) &&
                !Read(BuildTeam(200, false), BuildTeam(100, true, alliedVision: true), "ARAM")
                    .TeamComparison().Contains(visionShare),
                "Only a complete allied CLASSIC roster supports personal vision share; enemy data is not required.");
            var placedLine = LeagueQueueText.Format(UiTextKeys.LeaguePostgameCompareWardsPlaced, "10", "15");
            var killedLine = LeagueQueueText.Format(UiTextKeys.LeaguePostgameCompareWardsKilled, "5", "0");
            var withWards = Read(BuildTeam(200, false, wardsPlaced: 3, wardsKilled: 0),
                BuildTeam(100, true, wardsPlaced: 2, wardsKilled: 1));
            Require(withWards.TeamComparison().SequenceEqual(teamSummary.Take(5)
                    .Concat(new[] { placedLine, killedLine }).Concat(teamSummary.Skip(5))) &&
                LeagueInsightPresentation.Project(new LeagueInsightSnapshot { EndOfGame = withWards }, "EndOfGame")["postgame"]
                    .Contains(killedLine),
                "A verified CLASSIC scoreboard must retain placement and clearing as independent of vision score.");
            Require(Read(BuildTeam(200, false, wardsPlaced: -1, wardsKilled: 0),
                    BuildTeam(100, true, wardsPlaced: 2, wardsKilled: 1)).TeamComparison()
                    .SequenceEqual(teamSummary.Take(5).Concat(new[] { killedLine }).Concat(teamSummary.Skip(5))) &&
                Read(BuildTeam(200, false, wardsPlaced: 3, wardsKilled: 0),
                    BuildTeam(100, true, wardsPlaced: 2, wardsKilled: 1), "ARAM").TeamComparison().SequenceEqual(teamSummary),
                "Invalid ward counts must not erase the other metric or add unrelated metrics to ARAM.");
            var turretLine = LeagueQueueText.Format(UiTextKeys.LeaguePostgameCompareTurretDamage, "0", "15");
            var withTurrets = Read(BuildTeam(200, false, turretDamage: 3), BuildTeam(100, true, turretDamage: 0), "ARAM");
            Require(withTurrets.TeamComparison().SequenceEqual(teamSummary.Take(6).Concat(new[] { turretLine, expectedGoldShare })) &&
                LeagueInsightPresentation.Project(new LeagueInsightSnapshot { EndOfGame = withTurrets }, "EndOfGame")["postgame"]
                    .Contains(turretLine),
                "Confirmed turret damage must preserve zero and remain separate from damage to champions.");
            Require(Read(BuildTeam(200, false, turretDamage: 3, incompleteTurretDamage: true),
                    BuildTeam(100, true, turretDamage: 0)).TeamComparison().SequenceEqual(teamSummary) &&
                Read(BuildTeam(200, false, turretDamage: -1),
                    BuildTeam(100, true, turretDamage: 0)).TeamComparison().SequenceEqual(teamSummary),
                "Missing or invalid turret damage must suppress only that line.");
            var objectiveLine = LeagueQueueText.Format(UiTextKeys.LeaguePostgameCompareObjectiveDamage, "12", "0");
            var objectiveShare = LeagueQueueText.Format(UiTextKeys.LeaguePostgameObjectiveDamageShare,
                0m.ToString("P1", System.Globalization.CultureInfo.CurrentCulture), "0", "12");
            var withObjectives = Read(BuildTeam(200, false, turretDamage: 3, objectiveDamage: 0),
                BuildTeam(100, true, turretDamage: 0, objectiveDamage: 3, localObjectiveDamage: 0), "ARAM");
            Require(withObjectives.TeamComparison().SequenceEqual(teamSummary.Take(6)
                    .Concat(new[] { turretLine, objectiveLine, expectedGoldShare, objectiveShare })) &&
                LeagueInsightPresentation.Project(new LeagueInsightSnapshot { EndOfGame = withObjectives }, "EndOfGame")["postgame"]
                    .Contains(objectiveLine),
                "Map-objective damage must use its own scoreboard field and preserve a verified zero.");
            Require(Read(BuildTeam(200, false), BuildTeam(100, true, objectiveDamage: 3, localObjectiveDamage: 0))
                    .TeamComparison().SequenceEqual(teamSummary.Concat(new[] { objectiveShare })) &&
                Read(BuildTeam(200, false, objectiveDamage: 0), BuildTeam(100, true, objectiveDamage: 3, localObjectiveDamage: -1))
                    .TeamComparison().SequenceEqual(teamSummary) &&
                Read(BuildTeam(200, false, objectiveDamage: 0), BuildTeam(100, true, objectiveDamage: 3), "CHERRY")
                    .TeamComparison().Count == 0,
                "Missing opposing evidence must not erase a verified ally share; invalid allies or Arena must not report one.");
            var healingLine = LeagueQueueText.Format(UiTextKeys.LeaguePostgameCompareTeammateHealing, "0", "15");
            var shieldingLine = LeagueQueueText.Format(UiTextKeys.LeaguePostgameCompareTeammateShielding, "20", "0");
            var withSupport = Read(BuildTeam(200, false, teammateHealing: 3, teammateShielding: 0),
                BuildTeam(100, true, teammateHealing: 0, teammateShielding: 4), "ARAM");
            var supportComparison = withSupport.TeamComparison();
            var shieldingShare = LeagueQueueText.Format(UiTextKeys.LeaguePostgameTeammateShieldingShare,
                0.2m.ToString("P1", System.Globalization.CultureInfo.CurrentCulture), "4", "20");
            var zeroHealingShare = LeagueQueueText.Format(UiTextKeys.LeaguePostgameTeammateHealingShare,
                0m.ToString("P1", System.Globalization.CultureInfo.CurrentCulture), "0", "8");
            Require(supportComparison.SequenceEqual(teamSummary.Take(6).Concat(new[] { healingLine, shieldingLine, expectedGoldShare, shieldingShare })) &&
                LeagueInsightPresentation.Project(new LeagueInsightSnapshot { EndOfGame = withSupport }, "EndOfGame")["postgame"]
                    .EndsWith(string.Join("\n", supportComparison), StringComparison.Ordinal),
                "Postgame teammate support should distinguish healing, shielding, and verified zeros from total healing.");
            Require(Read(BuildTeam(200, false, teammateHealing: 3, teammateShielding: 0, incompleteHealing: true),
                    BuildTeam(100, true, teammateHealing: 0, teammateShielding: 4)).TeamComparison()
                    .SequenceEqual(teamSummary.Take(6).Concat(new[] { shieldingLine, expectedGoldShare, shieldingShare })) &&
                Read(BuildTeam(200, false, teammateHealing: 3, teammateShielding: -1),
                    BuildTeam(100, true, teammateHealing: 0, teammateShielding: 4)).TeamComparison()
                    .SequenceEqual(teamSummary.Take(6).Concat(new[] { healingLine, expectedGoldShare, shieldingShare })),
                "An unavailable opposing metric should suppress only the team comparison, not a verified personal share.");
            Require(Read(BuildTeam(200, false), BuildTeam(100, true, teammateHealing: 2, localHealing: 0)).TeamComparison()
                    .SequenceEqual(teamSummary.Concat(new[] { zeroHealingShare })) &&
                Read(BuildTeam(200, false), BuildTeam(100, true, teammateHealing: 2, localHealing: 0, incompleteHealing: true))
                    .TeamComparison().SequenceEqual(teamSummary),
                "A true zero share requires a complete positive own-team denominator, not opposing team data.");
            result = Read(BuildTeam(200, false, missingGold: true), BuildTeam(100, true), "ARAM");
            Require(result.TeamComparison().SequenceEqual(new[] { teamSummary[0], teamSummary[2], teamSummary[3], teamSummary[4], teamSummary[5], expectedGoldShare }),
                "One missing stat must suppress only that metric, with no fabricated zero total.");
            Require(Read(BuildTeam(200, false, invalidVision: true), BuildTeam(100, true)).TeamComparison()
                    .SequenceEqual(teamSummary.Take(4).Concat(teamSummary.Skip(5))), "An invalid vision value must leave the other verified totals unchanged.");
            Require(Read(BuildTeam(200, false, missingKills: true), BuildTeam(100, true)).TeamComparison()
                    .SequenceEqual(teamSummary.Take(5).Concat(new[] { expectedGoldShare })), "A missing kill value must not appear as a confirmed zero.");
            Require(Read(BuildTeam(200, false), BuildTeam(100, true, localGold: 0), "ARAM").TeamComparison().Contains(zeroGoldShare) &&
                Read(BuildTeam(200, false), BuildTeam(100, true, missingAllyGold: true)).TeamComparison()
                    .SequenceEqual(teamSummary.Where((_, i) => i != 1 && i != 6)),
                "Known zero earned gold is valid; missing allied gold suppresses both the combined and personal gold lines.");
            Require(!result.Players[0].KdaKnown && result.Players[0].KillsKnown,
                "Missing death and assist fields must not erase directly verified kills.");
            var ownWithAssists = BuildTeam(100, true, localAssists: 2, positiveTeamKills: true);
            var ownWithContradictoryAssists = BuildTeam(100, true, localAssists: 5, positiveTeamKills: true);
            var expectedParticipation = LeagueQueueText.Format(UiTextKeys.LeaguePostgameKillParticipation,
                0.6m.ToString("P0", System.Globalization.CultureInfo.CurrentCulture), 3, 5);
            var withParticipation = Read(BuildTeam(200, false), ownWithAssists, "ARAM");
            Require(withParticipation.TeamComparison().Last() == expectedParticipation &&
                LeagueInsightPresentation.Project(new LeagueInsightSnapshot { EndOfGame = withParticipation }, "EndOfGame")["postgame"]
                    .EndsWith(expectedParticipation, StringComparison.Ordinal) &&
                !Read(BuildTeam(200, false), ownWithContradictoryAssists).TeamComparison().Contains(expectedParticipation) &&
                Read(BuildTeam(200, false), ownWithContradictoryAssists).TeamComparison().Count == 7 &&
                Read(BuildTeam(200, false), BuildTeam(100, true, localAssists: 0)).TeamComparison().Count == 7,
                "Kill participation needs a verified positive team total and a consistent local numerator.");
            var expectedShare = LeagueQueueText.Format(UiTextKeys.LeaguePostgameChampionDamageShare,
                0.5m.ToString("P1", System.Globalization.CultureInfo.CurrentCulture), "8", "16");
            var expectedZero = LeagueQueueText.Format(UiTextKeys.LeaguePostgameChampionDamageShare,
                0m.ToString("P1", System.Globalization.CultureInfo.CurrentCulture), "0", "8");
            Require(Read(BuildTeam(200, false), BuildTeam(100, true, localDamage: 8)).TeamComparison().Last() == expectedShare &&
                Read(BuildTeam(200, false), BuildTeam(100, true, localDamage: 0), "ARAM").TeamComparison().Last() == expectedZero &&
                Read(BuildTeam(200, false), BuildTeam(100, true, localDamage: 8, missingAllyDamage: true)).TeamComparison().Count == 6 &&
                !teamSummary.Contains(expectedZero), "Only a complete, positive team damage total establishes a personal share.");
            Require(Read(BuildTeam(100, true), BuildTeam(200, false, duplicate: true)).TeamComparison().Count == 0 &&
                Read(BuildTeam(100, true), BuildTeam(200, false), "CHERRY").TeamComparison().Count == 0 &&
                Read(BuildTeam(100, true), BuildTeam(200, false), early: true).TeamComparison().Count == 0,
                "Duplicate identities, other team layouts or early remakes cannot produce a regular two-team projection.");
        }

        private sealed class PostgameSessionFixture : ILeagueClientApi, ILeagueClientAssetSessionSource
        {
            private readonly FakeClient _inner;
            private readonly bool _disconnect;
            internal PostgameSessionFixture(FakeClient inner, bool disconnect = false)
            {
                _inner = inner;
                _disconnect = disconnect;
            }

            public LeagueClientSession AssetSession { get; private set; } =
                new LeagueClientSession("fixture", 1, 12345, "fixture", "https", "fixture", "HN1");

            public async Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                var bytes = await _inner.TryGetBytesAsync(path, token).ConfigureAwait(false);
                if (_disconnect && path == LeagueEndOfGameStatsService.GameClientStatsPath)
                    AssetSession = null;
                return bytes;
            }
        }

        private static void ValidateArenaPostgame()
        {
            const long gameId = 8000000342L;
            const string account = "fixture-local";
            var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
            var fixture = new FakeClient { ArenaFlow = "{\"phase\":\"EndOfGame\",\"gameData\":{\"gameId\":8000000342,\"queue\":{\"gameMode\":\"CHERRY\"}}}" };
            object[] ArenaPlayers(bool tie = false) => Enumerable.Range(0, 6).Select(i => (object)new
            {
                PUUID = i == 0 ? account : "fixture-arena-" + i, playerId = 3000000200L + i,
                subteamId = new[] { 5, 9, 7 }[i / 2], subteamStanding = new[] { 2, 1, tie ? 1 : 3 }[i / 2],
                playerKills = 0, playerDeaths = 1, playerAssists = 2, damageDealtToChampions = i < 2 ? 5 : 0,
                goldEarned = i < 2 ? 10 : 20
            }).ToArray();
            fixture.ArenaBody = serializer.Serialize(new { statsBlock = new { gameId, players = ArenaPlayers() } });
            var insightService = new LeagueInsightService(fixture);
            var result = insightService.ReadAsync("EndOfGame", CancellationToken.None, account).GetAwaiter().GetResult();
            var rows = result.EndOfGame?.TeamComparison();
            Require(rows != null && rows.SequenceEqual(new[] { LeagueQueueText.Format(UiTextKeys.LeaguePostgameArenaPlacement, 2, 3),
                LeagueQueueText.Format(UiTextKeys.LeaguePostgameArenaDamage, "10", 1, "0"),
                LeagueQueueText.Format(UiTextKeys.LeaguePostgameArenaGold, "20", 1, "40") }) &&
                result.EndOfGame.Players.Single(p => p.IsLocalPlayer).KdaKnown && result.RankedReceipt == null,
                "Arena fallback must group source subteams and retain zero totals and a verified local participant.");
            fixture.Reads.Clear();
            Require(new LeagueInsightService(new PostgameSessionFixture(fixture))
                    .ReadAsync("EndOfGame", CancellationToken.None, account).GetAwaiter().GetResult().EndOfGame?.Available == true,
                "A stable client session must preserve the Arena scoreboard.");
            fixture.Reads.Clear();
            Require(new LeagueInsightService(new PostgameSessionFixture(fixture, disconnect: true))
                    .ReadAsync("EndOfGame", CancellationToken.None, account).GetAwaiter().GetResult().EndOfGame == null,
                "A disconnected client must not publish its in-flight Arena scoreboard even with a matching game ID.");
            fixture.ArenaBody = serializer.Serialize(new { gameId, statsBlock = new { players = ArenaPlayers(true) } });
            result = insightService.ReadAsync("EndOfGame", CancellationToken.None, account).GetAwaiter().GetResult();
            Require(result.EndOfGame?.TeamComparison().Count == 1, "Tied comparison ranks must retain placement without choosing a benchmark.");
            fixture.ArenaBody = serializer.Serialize(new { gameId = gameId + 1, statsBlock = new { gameId, players = ArenaPlayers() } });
            Require(insightService.ReadAsync("EndOfGame", CancellationToken.None, account).GetAwaiter().GetResult().EndOfGame == null,
                "Conflicting nested and outer Arena game IDs were accepted.");
            fixture.ArenaBody = serializer.Serialize(new { gameId, statsBlock = new { players = ArenaPlayers() } });
            Require(insightService.ReadAsync("EndOfGame", CancellationToken.None, "other-account").GetAwaiter().GetResult().EndOfGame == null,
                "An Arena scoreboard was published without finding the current account.");
            fixture.Reads.Clear();
            fixture.ArenaAfter = fixture.ArenaFlow.Replace("EndOfGame", "Lobby");
            Require(insightService.ReadAsync("EndOfGame", CancellationToken.None, account).GetAwaiter().GetResult().EndOfGame == null,
                "Arena fallback remained visible after the verified scoreboard phase ended.");
            fixture.ArenaAfter = null;
            fixture.ArenaFlow = fixture.ArenaFlow.Replace("CHERRY", "CLASSIC");
            fixture.Reads.Clear();
            Require(insightService.ReadAsync("EndOfGame", CancellationToken.None, account).GetAwaiter().GetResult().EndOfGame == null &&
                !fixture.Reads.Contains(LeagueEndOfGameStatsService.GameClientStatsPath), "A standard-mode scoreboard attempted Arena fallback.");
            fixture.ArenaFlow = fixture.ArenaFlow.Replace("CLASSIC", "CHERRY");
            var legacy = Enumerable.Range(0, 4).Select(i => new { summonerId = 3000000200L + i,
                stats = new Dictionary<string, int> { ["PLAYER_SUBTEAM"] = i < 2 ? 5 : 9, ["PLAYER_SUBTEAM_PLACEMENT"] = i < 2 ? 2 : 1,
                    ["TOTAL_DAMAGE_DEALT_TO_CHAMPIONS"] = 10, ["GOLD_EARNED"] = 20, ["MINIONS_KILLED"] = 5, ["NEUTRAL_MINIONS_KILLED"] = 0 }
            }).ToArray();
            fixture.EogBody = serializer.Serialize(new { gameId, gameMode = "CHERRY", invalid = false, localPlayer = new { summonerId = 3000000200L },
                teams = new[] { new { teamId = 100, players = legacy.Take(2).ToArray() }, new { teamId = 200, players = legacy.Skip(2).ToArray() } } });
            fixture.Reads.Clear();
            result = insightService.ReadAsync("EndOfGame", CancellationToken.None, account).GetAwaiter().GetResult();
            Require(result.EndOfGame?.TeamComparison().Last() == LeagueQueueText.Format(UiTextKeys.LeaguePostgameArenaCs, "10", 1, "10") &&
                !fixture.Reads.Contains(LeagueEndOfGameStatsService.GameClientStatsPath), "A valid legacy Arena scoreboard was replaced or lost independent CS data.");

            fixture.EogBody = null;
            fixture.ArenaFlow = fixture.ArenaFlow.Replace("\"gameMode\":\"CHERRY\"", "\"gameMode\":\"CHERRY\",\"id\":1740");
            var trios = Enumerable.Range(0, 18).Select(i => new { PUUID = i == 0 ? account : "fixture-trio-" + i,
                playerId = 3000000200L + i, subteamId = i / 3 + 1, subteamStanding = i / 3 + 1,
                damageDealtToChampions = 6 - i / 3, goldEarned = 10 });
            fixture.ArenaBody = serializer.Serialize(new { gameId, statsBlock = new { players = trios } });
            result = insightService.ReadAsync("EndOfGame", CancellationToken.None, account).GetAwaiter().GetResult();
            Require(result.EndOfGame?.QueueId == 1740 && result.EndOfGame.TeamComparison().SequenceEqual(new[]
            {
                LeagueQueueText.Format(UiTextKeys.LeaguePostgameArenaPlacement, 1, 6),
                LeagueQueueText.Format(UiTextKeys.LeaguePostgameArenaDamage, "18", 2, "15"),
                LeagueQueueText.Format(UiTextKeys.LeaguePostgameArenaGold, "30", 2, "30")
            }), "The Arena fallback must use verified queue identity to form all six trios.");
            fixture.Reads.Clear();
            fixture.ArenaAfter = fixture.ArenaFlow.Replace("1740", "1700");
            result = insightService.ReadAsync("EndOfGame", CancellationToken.None, account).GetAwaiter().GetResult();
            Require(result.EndOfGame?.TeamComparison().Count == 0, "Conflicting queue identity must prevent subteam comparison.");
        }

        private static void ValidateConversationManagement()
        {
            var api = new ConversationFixture();
            var service = new LeagueConversationService(api, api, () => api.Owner);
            var state = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(state != null && state.Entries.Count == 2 && state.ActiveKnown && state.ActiveId == "friend@chat" &&
                state.Messages == null && api.DetailReads == 0, "Initial conversation list must not read every history.");
            var view = service.ApplyAsync(state, LeagueConversationAction.View, 1, "", CancellationToken.None).GetAwaiter().GetResult();
            Require(view.State == "loaded" && view.Snapshot.Messages.Count == 1 &&
                view.Snapshot.Members.Count == 1 && view.Snapshot.Messages[0].Sender == 3000000002L &&
                api.Writes == 0, "Viewing a selected conversation must be read-only and preserve large sender IDs.");
            var changing = new ConversationFixture { ReplaceOnParticipants = true };
            var changingService = new LeagueConversationService(changing, changing, () => changing.Owner);
            var changingState = changingService.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            var staleView = changingService.ApplyAsync(changingState, LeagueConversationAction.View, 1, "", CancellationToken.None)
                .GetAwaiter().GetResult();
            Require(staleView.State == "stale" && staleView.Snapshot == null && changing.DetailReads == 1 &&
                changing.MetadataReads == 0 && changing.Writes == 0,
                "A replaced conversation owner must not receive the former owner's next metadata request.");
            var validUnicode = Bytes(@"[{""id"":""fixture"",""type"":""chat"",""body"":""你好🐝�""}]");
            var damaged = Bytes(@"[{""id"":""fixture"",""type"":""chat"",""body"":""~""}]");
            damaged[Array.IndexOf(damaged, (byte)'~')] = 0xff;
            Require(LeagueConversationService.ParseMessages(validUnicode)?.Single().Body == "你好🐝�" &&
                LeagueConversationService.ParseMessages(damaged) == null,
                "A damaged chat response must not rewrite the transmitted body or erase valid Unicode.");
            var displayBody = LeagueConversationService.DisplayBody(view.Snapshot.Messages[0].Body);
            var keywords = LeagueConversationSnapshot.DisplayKeywords(" , previous ， 关键词 ,, ");
            Require(keywords.SequenceEqual(new[] { "previous", "关键词" }) &&
                LeagueConversationSnapshot.HidesDisplayBody(displayBody, keywords) &&
                LeagueConversationSnapshot.HidesDisplayBody("测试关键词", keywords) &&
                !LeagueConversationSnapshot.HidesDisplayBody("PREVIOUS", keywords) &&
                !LeagueConversationSnapshot.HidesDisplayBody(displayBody, LeagueConversationSnapshot.DisplayKeywords(" , ， ")) &&
                view.Snapshot.VisibleMessages().Single().Body == "previous" && api.Writes == 0,
                "Keyword filtering must match displayed bodies literally without changing the transcript or writing to the client.");
            var result = service.ApplyAsync(view.Snapshot, LeagueConversationAction.Activate, 2, "", CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Snapshot.ActiveId == "room-chat" && api.Writes == 1,
                "Active conversation must confirm exact selected ID.");
            result = service.ApplyAsync(result.Snapshot, LeagueConversationAction.Deactivate, 2, "", CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Snapshot.ActiveKnown && result.Snapshot.ActiveId == "" && api.Writes == 2,
                "Deactivate must confirm an explicitly empty active ID.");
            result = service.ApplyAsync(result.Snapshot, LeagueConversationAction.Send, 1, "hello", CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "observed" && result.Snapshot.Messages.Last().IsSelf(result.Snapshot) && api.Writes == 3,
                "Send must read back a new self-authored nonhistorical message.");
            api.Apply = false;
            result = service.ApplyAsync(result.Snapshot, LeagueConversationAction.Send, 1, "another", CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && api.Writes == 4, "HTTP success without a new message must remain unverified.");
            result = service.ApplyAsync(result.Snapshot, LeagueConversationAction.Send, 1, "another", CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "pending" && api.Writes == 4, "Unconfirmed message must not be blindly resent.");
            api.AppendMessage("another", 3000000001L, api.Self);
            result = service.ApplyAsync(result.Snapshot, LeagueConversationAction.Send, 1, "another", CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "observed" && api.Writes == 4,
                "A delayed confirmation of the same message must not send it again.");
            var previous = result.Snapshot;
            var readsBeforeChange = api.DetailReads;
            api.Self = "other-puuid";
            result = service.ApplyAsync(previous, LeagueConversationAction.Send, 1, "wrong account", CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Snapshot == null && api.Writes == 4 && api.DetailReads == readsBeforeChange,
                "Changed account must not receive a stale conversation write or history read.");
            string method, path, body;
            Require(!LeagueConversationService.TryBuild(previous, LeagueConversationAction.Send, "../bad", "hello", out method, out path, out body) &&
                !LeagueConversationService.TryBuild(previous, LeagueConversationAction.Send, "friend@chat", "\u0001", out method, out path, out body),
                "Conversation write contract must reject arbitrary targets and invalid message text.");
            Require(LeagueConversationService.ParseMessages(Bytes("{}")) == null &&
                LeagueConversationService.ParseMessages(Bytes("[]")).Count == 0 &&
                LeagueConversationService.ParseEntries(Bytes("[{\"id\":\"../bad\",\"type\":\"chat\"}]")) == null,
                "Missing collections must not masquerade as empty chat history.");
            api.Phase = "InProgress";
            Require(service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult() == null,
                "Conversation panel must not load while the game is in progress.");
        }

        private static void ValidateConversationArchive()
        {
            var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ggman-chat-test-" + Guid.NewGuid().ToString("N"));
            var clock = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
            var archive = new LeagueConversationArchive(root, () => clock);
            var api = new ConversationFixture();
            var service = new LeagueConversationService(api, api, () => api.Owner, archive);
            var token = CancellationToken.None;
            var selected = service.ReadAsync(token).GetAwaiter().GetResult();
            var viewed = service.ApplyAsync(selected, LeagueConversationAction.View, 1, "", token).GetAwaiter().GetResult().Snapshot;
            var platform = LeagueQueueHistory.Platform(viewed.Owner);
            try
            {
                Require(archive.Apply(platform, api.Self, null, "", false, null, token).Count == 0,
                    "A new profile must report an empty archive.");
                var result = service.ArchiveAsync(viewed, LeagueConversationArchiveAction.Save, 1, "", null, token).GetAwaiter().GetResult();
                Require(result.State == "archive-saved" && result.Archive.Count == 1 && api.Writes == 0,
                    "Explicit archive failed or wrote to the chat client.");
                var encrypted = System.IO.Directory.GetFiles(root, "*.bin");
                Require(encrypted.Length == 1 && !Encoding.UTF8.GetString(System.IO.File.ReadAllBytes(encrypted[0])).Contains("previous"),
                    "Archived chat was stored as plaintext.");
                var originalCiphertext = System.IO.File.ReadAllBytes(encrypted[0]);
                System.IO.File.SetLastWriteTimeUtc(encrypted[0], new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
                var beforeDuplicate = System.IO.File.GetLastWriteTimeUtc(encrypted[0]);
                result = service.ArchiveAsync(viewed, LeagueConversationArchiveAction.Save, 1, "PREVIOUS", null, token).GetAwaiter().GetResult();
                Require(result.State == "archive-saved" && result.Archive.Count == 1 && result.Archive.Matched == 1 &&
                    result.Archive.Saved == 1 && System.IO.File.GetLastWriteTimeUtc(encrypted[0]) == beforeDuplicate &&
                    System.IO.File.ReadAllBytes(encrypted[0]).SequenceEqual(originalCiphertext),
                    "Duplicate save must confirm the existing row without rewriting the encrypted file.");
                var fullWidthSearch = archive.Apply(platform, api.Self, null, "　ＰＲＥＶＩＯＵＳ　", false, null, token);
                Require(fullWidthSearch.Matched == 1 && fullWidthSearch.Rows[0].Body == "previous" &&
                    fullWidthSearch.Query == "ＰＲＥＶＩＯＵＳ" &&
                    System.IO.File.ReadAllBytes(encrypted[0]).SequenceEqual(originalCiphertext),
                    "Full-width input must find archived text without changing the query label or stored content.");
                var detailReads = api.DetailReads;
                var export = System.IO.Path.Combine(root, "history.json");
                result = service.ArchiveAsync(viewed, LeagueConversationArchiveAction.Export, 0, "Ａｌｌｙ", export, token).GetAwaiter().GetResult();
                var json = System.IO.File.ReadAllText(export);
                Require(result.State == "archive-exported" && api.DetailReads == detailReads && json.Contains("previous") &&
                    !json.Contains("old-message") && !json.Contains("self-puuid"),
                    "Export must include matching chat content without raw identifiers or extra history reads.");
                var rolledBackExport = System.IO.Path.Combine(root, "rolled-back.json");
                var correctTime = clock;
                clock = clock.AddDays(-3); // The verified message was sent two days before correctTime.
                var rolledBack = archive.Apply(platform, api.Self, null, "", false, rolledBackExport, token);
                Require(rolledBack.Count == 0 && rolledBack.Matched == 0 &&
                    !System.IO.File.Exists(rolledBackExport) && System.IO.File.Exists(encrypted[0]),
                    "A rolled-back clock must hide future archive rows without exporting or deleting them.");
                clock = correctTime;
                Require(archive.Apply(platform, api.Self, null, "", false, null, token).Rows[0].Body == "previous",
                    "Restoring the correct time must recover display of the preserved chat row.");
                clock = clock.AddMinutes(1);
                api.ReplaceFirstBody("changed");
                result = service.ArchiveAsync(viewed, LeagueConversationArchiveAction.Save, 1, "", null, token).GetAwaiter().GetResult();
                Require(result.Archive.Count == 1 && result.Archive.Rows[0].Body == "changed" &&
                    result.Archive.Rows[0].ObservedChange != null &&
                    !System.IO.File.ReadAllBytes(encrypted[0]).SequenceEqual(originalCiphertext),
                    "A same-ID body change must mark and persist the existing archived row.");
                api.SuppressHistory = true;
                result = service.ArchiveAsync(viewed, LeagueConversationArchiveAction.Save, 1, "", null, token).GetAwaiter().GetResult();
                Require(result.State == "unavailable" &&
                    archive.Apply(platform, api.Self, null, "", false, null, token).Rows[0].Body == "changed",
                    "An omitted message must not be treated as an observed deletion.");
                api.SuppressHistory = false;
                api.Self = "other-puuid";
                var phaseReads = api.PhaseReads;
                result = service.ArchiveAsync(viewed, LeagueConversationArchiveAction.Clear, 0, "", null, token).GetAwaiter().GetResult();
                Require(result.State == "stale" && api.PhaseReads == phaseReads && System.IO.File.Exists(encrypted[0]) &&
                    archive.Apply(platform, api.Self, null, "", false, null, token).Count == 0,
                    "An account replacement reached a phase read or cleared the earlier account's history.");
                api.Self = "self-puuid";
                var originalOwner = api.Owner;
                api.ReplaceOnIdentity = true;
                var staleExport = System.IO.Path.Combine(root, "stale-export.json");
                result = service.ArchiveAsync(viewed, LeagueConversationArchiveAction.Export, 0, "", staleExport, token).GetAwaiter().GetResult();
                Require(result.State == "stale" && api.PhaseReads == phaseReads &&
                    !System.IO.File.Exists(staleExport) && System.IO.File.Exists(encrypted[0]),
                    "A connection replaced during identity verification must not read phase or export history.");
                api.Owner = originalOwner;
                api.ReplaceOnIdentity = false;
                result = service.ArchiveAsync(viewed, LeagueConversationArchiveAction.Clear, 0, "", null, token).GetAwaiter().GetResult();
                Require(result.State == "archive-cleared" && !System.IO.File.Exists(encrypted[0]) && System.IO.File.Exists(export),
                    "Deleting one account's local history changed the export or left the archive.");
                service.ArchiveAsync(viewed, LeagueConversationArchiveAction.Save, 1, "", null, token).GetAwaiter().GetResult();
                clock = clock.AddDays(31);
                Require(archive.Apply(platform, api.Self, null, "", false, null, token).Count == 0 &&
                    !System.IO.File.Exists(encrypted[0]), "Expired archive rows remained on disk after access.");
                result = service.ArchiveAsync(viewed, LeagueConversationArchiveAction.Save, 1, "", null, token).GetAwaiter().GetResult();
                Require(result.State == "archive-expired" && !System.IO.File.Exists(encrypted[0]),
                    "Reopening an old chat reintroduced expired messages.");
            }
            finally { if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root, true); }
        }

        private sealed class ConversationFixture : ILeagueClientApi, ILeagueConversationWriteApi
        {
            internal LeagueClientSession Owner = new RoomFixture().Owner;
            internal string Self = "self-puuid", Phase = "Lobby", Active = "friend@chat";
            internal bool Apply = true;
            internal bool SuppressHistory, ReplaceOnParticipants, ReplaceOnIdentity;
            internal int Writes, DetailReads, MetadataReads, PhaseReads;
            private readonly List<object> _messages = new List<object>
            {
                new { id = "old-message", body = "previous", type = "chat", fromSummonerId = 3000000002L,
                    fromPuuid = "friend-puuid", timestamp = "2026-11-29T00:00:00Z", isHistorical = false }
            };
            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                var json = new System.Web.Script.Serialization.JavaScriptSerializer();
                if (path == LeaguePostGameAutomationController.GameflowPhasePath)
                {
                    PhaseReads++;
                    return Task.FromResult(Bytes(json.Serialize(Phase)));
                }
                if (path == LeaguePostGameAutomationController.CurrentSummonerPath)
                {
                    if (ReplaceOnIdentity)
                        Owner = new LeagueClientSession("LeagueClientUx", Owner.ProcessId, 45099, "replacement", "https", "fixture", "HN1");
                    return Task.FromResult(Bytes(json.Serialize(new { puuid = Self, summonerId = 3000000001L })));
                }
                if (path == LeagueConversationService.Path)
                    return Task.FromResult(Bytes("[{\"id\":\"friend@chat\",\"type\":\"chat\",\"gameName\":\"Ally\"},{\"id\":\"room-chat\",\"type\":\"customGame\",\"name\":\"Room\"}]"));
                if (path == LeagueConversationService.ActivePath) return Task.FromResult(Bytes(json.Serialize(new { id = Active })));
                if (path.EndsWith("/messages", StringComparison.Ordinal))
                {
                    DetailReads++;
                    return Task.FromResult(Bytes(path.Contains("friend%40chat") && !SuppressHistory ? json.Serialize(_messages) : "[]"));
                }
                if (path.EndsWith("/participants", StringComparison.Ordinal))
                {
                    if (ReplaceOnParticipants)
                        Owner = new LeagueClientSession("LeagueClientUx", Owner.ProcessId, 45099, "replacement", "https", "fixture", "HN1");
                    return Task.FromResult(Bytes("[{\"summonerId\":3000000002,\"puuid\":\"friend-puuid\",\"gameName\":\"Ally\"}]"));
                }
                if (path.EndsWith("/friend%40chat", StringComparison.Ordinal))
                {
                    MetadataReads++;
                    return Task.FromResult(Bytes("{\"id\":\"friend@chat\",\"type\":\"chat\"}"));
                }
                if (path.EndsWith("/room-chat", StringComparison.Ordinal))
                    return Task.FromResult(Bytes("{\"id\":\"room-chat\",\"type\":\"customGame\"}"));
                return Task.FromResult<byte[]>(null);
            }
            internal void AppendMessage(string message, long sender, string puuid)
            {
                _messages.Add(new { id = "new-" + _messages.Count, body = message, type = "chat", fromSummonerId = sender,
                    fromPuuid = puuid, timestamp = "2026-11-29T00:01:00Z", isHistorical = false });
            }
            internal void ReplaceFirstBody(string body)
            {
                _messages[0] = new { id = "old-message", body, type = "chat", fromSummonerId = 3000000002L,
                    fromPuuid = "friend-puuid", timestamp = "2026-11-29T00:00:00Z", isHistorical = false };
            }
            public Task<LeagueClientWriteResponse> TryApplyConversationAsync(LeagueConversationSnapshot expected,
                LeagueConversationAction action, string id, string message, CancellationToken token)
            {
                Require(LeagueEncounterReplayService.SessionMatches(expected.Owner, Owner) && expected.Self == Self,
                    "Conversation owner changed before write.");
                string method, path, body;
                Require(LeagueConversationService.TryBuild(expected, action, id, message, out method, out path, out body),
                    "Conversation fixture received invalid typed request.");
                Writes++;
                if (Apply)
                {
                    if (action == LeagueConversationAction.Activate) Active = id;
                    if (action == LeagueConversationAction.Deactivate) Active = "";
                    if (action == LeagueConversationAction.Send) AppendMessage(message, 3000000001L, Self);
                }
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = 204 });
            }
        }

        private static void ValidateRewardDetails()
        {
            var loot = "[{\"lootId\":\"MATERIAL_1\",\"localizedName\":\"Essence\",\"type\":\"MATERIAL\",\"count\":23,\"redeemableStatus\":\"NOT_REDEEMABLE\",\"isNew\":false}," +
                "{\"lootId\":\"SKIN_1\",\"localizedName\":\"Skin shard\",\"type\":\"CHAMPION_SKIN\",\"count\":2,\"redeemableStatus\":\"REDEEMABLE\",\"isNew\":true}," +
                "{\"lootId\":\"CHEST_0\",\"type\":\"CHEST\",\"count\":0,\"redeemableStatus\":\"NOT_REDEEMABLE\",\"isNew\":false}]";
            var missions = "[{\"title\":\"Active task\",\"status\":\"IN_PROGRESS\",\"objectives\":[{\"currentValue\":0,\"goal\":5},{\"currentValue\":3,\"goal\":8}]}," +
                "{\"name\":\"Completed task\",\"status\":\"COMPLETED\",\"rewardsStatus\":{\"requiresClaim\":true,\"status\":\"UNCLAIMED\",\"rewards\":[{\"currencyId\":\"BE\",\"quantity\":100}]}}]";
            var result = LeagueRewardsOverviewService.Parse(Bytes(loot), Bytes(missions));
            Require(result.Available && result.LootAvailable && result.MissionsAvailable &&
                result.LootItemCount == 3 && result.LootKinds == 2 && result.LootUnits == 25 &&
                result.NewLootKinds == 1 && result.RedeemableKinds == 1 && result.Loot.Length == 2 &&
                result.Loot.Any(x => x.Name == "Skin shard" && x.Category == "皮肤战利品" && x.Count == 2),
                "Reward inventory must distinguish positive holdings, zero-count rows and actual loot quantities.");
            Require(result.MissionsCompleted == 1 && result.MissionsInProgress == 1 && result.MissionStatusKnown &&
                result.Missions[0].Name == "Active task" && result.Missions[0].Progress == "0/5 · 3/8" &&
                result.Missions[1].Status.Contains("奖励需领取") && result.Missions[1].Reward == "奖励 BE ×100",
                "Mission details must retain observed objectives and reward information.");
            result = LeagueRewardsOverviewService.Parse(Bytes("[{\"lootId\":\"a\",\"count\":\"5\",\"redeemableStatus\":\"unexpected\",\"isNew\":true}]"),
                Bytes("[{\"title\":\"Unknown\",\"status\":\"IN_PROGRESS\",\"objectives\":[{\"goal\":5}]}]"));
            Require(result.LootAvailable && !result.LootUnits.HasValue && !result.LootKinds.HasValue &&
                !result.RedeemableKinds.HasValue && !result.NewLootKinds.HasValue && result.Loot[0].Count == null &&
                result.Missions[0].Progress == "进度未知", "Missing or malformed fields must not become a known zero.");
            result = LeagueRewardsOverviewService.Parse(Bytes("[{\"lootId\":\"a\",\"count\":5},{\"lootId\":\"a\",\"count\":7}]"), null);
            Require(result.LootAvailable && !result.LootUnits.HasValue && result.LootDetailsLimited && result.Loot.Length == 1 &&
                !result.MissionsAvailable && result.Missions == null, "Duplicate identities must not inflate inventory.");
            result = LeagueRewardsOverviewService.Parse(Bytes("[]"), Bytes("[]"));
            Require(result.LootKinds == 0 && result.LootUnits == 0 && result.NewLootKinds == 0 &&
                result.RedeemableKinds == 0 && result.Loot.Length == 0 && result.Missions.Length == 0,
                "An observed empty collection must remain distinguishable from a missing one.");
            result = LeagueRewardsOverviewService.Parse(Bytes("[" + string.Join(",", Enumerable.Range(1, 501)
                .Select(i => "{\"lootId\":\"item_" + i + "\",\"count\":1}")) + "]"), null);
            Require(result.LootUnits == 501 && result.LootKinds == 501 && result.Loot.Length == 500 &&
                result.LootDetailsLimited, "Bound presentation without truncating valid aggregate counts.");
        }

        private static string ObjectivesFixture(string status = "SELECT_REWARDS", bool isNew = true, bool duplicate = false, bool multiple = false, bool choices = false, int extraCount = 0)
        {
            var row = "{\"id\":\"mission1\",\"title\":\"Fixture task\",\"status\":\"" + status +
                "\",\"startTime\":0,\"endTime\":4102444800000,\"isNew\":" + (isNew ? "true" : "false") +
                ",\"objectives\":[{\"progress\":{\"currentProgress\":2,\"totalCount\":5}}]," +
                "\"rewards\":[" + (choices ? "{\"sequence\":2,\"rewardGroup\":\"second\",\"rewardType\":\"CURRENCY\",\"description\":\"Second\",\"quantity\":2}," : "") +
                "{\"sequence\":1,\"rewardGroup\":\"first\",\"rewardType\":\"CURRENCY\",\"description\":\"First\",\"quantity\":3}]}";
            return "[{\"objectivesCategories\":[{\"startDate\":0,\"endDate\":4102444800000,\"objectives\":[" +
                "{\"startDate\":0,\"endDate\":4102444800000,\"localizedTag\":\"Fixture group\",\"missions\":[" +
                row + (duplicate ? "," + row : multiple ? "," + row.Replace("mission1", "mission2") : "") +
                string.Concat(Enumerable.Range(2, extraCount).Select(i => "," + row.Replace("mission1", "mission" + i))) + "]}]}]}]";
        }

        private static void ValidateOfficialMissions()
        {
            string path, body;
            Require(typeof(ILeagueMissionWriteApi).IsAssignableFrom(typeof(LeagueMatchmakingWriteApiClient)) &&
                LeagueMatchmakingWriteApiClient.TryBuildMissionRequest(LeagueLootAction.MissionClaim, "mission1", "first", out path, out body) &&
                path == "/lol-missions/v1/player/mission1" && body == "{\"rewardGroups\":[\"first\"]}" &&
                LeagueMatchmakingWriteApiClient.TryBuildMissionRequest(LeagueLootAction.MissionViewed, "mission1", null, out path, out body) &&
                path == "/lol-missions/v1/player" && body == "{\"missionIds\":[\"mission1\"],\"seriesIds\":[]}" &&
                !LeagueMatchmakingWriteApiClient.TryBuildMissionRequest(LeagueLootAction.MissionClaim, "../bad", "first", out path, out body) &&
                !LeagueMatchmakingWriteApiClient.TryBuildMissionRequest(LeagueLootAction.MissionViewed, "mission1", "first", out path, out body),
                "Mission transport must match the official selection and viewed contracts.");
            bool limited;
            var rows = LeagueRewardsOverviewService.ParseObjectives(Bytes(ObjectivesFixture()), 1000, out limited);
            Require(rows != null && rows.Length == 1 && !limited && rows[0].MissionGroup == "first" &&
                rows[0].Progress == "2/5" && rows[0].Reward == "奖励 First ×3" && rows[0].MissionState == "SELECT_REWARDS",
                "Use official nested mission data and sequence-ordered reward group.");
            Require(LeagueRewardsOverviewService.ParseObjectives(Bytes(ObjectivesFixture(duplicate: true)), 1000, out limited) == null &&
                LeagueRewardsOverviewService.ParseObjectives(Bytes(ObjectivesFixture()), 4102444800001, out limited).Length == 0,
                "Duplicate identities and expired cards must not authorize actions.");
            var api = new LootFixture { ObjectivesBody = ObjectivesFixture() };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = api.Snapshot();
            var result = service.ApplyAsync(expected, LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "objectives" && result.Rewards.CanClaimMission(result.Rewards.Missions[0]) &&
                result.Rewards.CanMarkMission(result.Rewards.Missions[0]) && api.Writes == 0, "Explicit official task read.");
            expected = result.Rewards;
            api.ObjectivesBody = ObjectivesFixture().Replace("First", "Changed");
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaim, expected.Missions[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Changed reward must invalidate a visible selection.");
            api.ObjectivesBody = ObjectivesFixture(); api.Apply = false;
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaim, expected.Missions[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "mission-unverified" && api.Writes == 1 && !result.Rewards.CanClaimMission(result.Rewards.Missions[0]),
                "HTTP success without observed status cannot confirm or permit repeat.");
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaim, expected.Missions[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "Reopening a stale claim cannot repeat an unresolved write.");
            api.Apply = true;
            result = service.ApplyAsync(expected, LeagueLootAction.MissionViewed, expected.Missions[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "mission-viewed" && api.Writes == 2 && !result.Rewards.CanMarkMission(result.Rewards.Missions[0]),
                "Viewed marking is independent of reward claiming.");
            api.ObjectivesBody = ObjectivesFixture("REWARDS_PENDING", false);
            result = service.ApplyAsync(expected, LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Rewards.CanClaimMission(result.Rewards.Missions[0]), "Pending rewards must not be claimable.");
            api = new LootFixture { ObjectivesBody = ObjectivesFixture() };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaim, expected.Missions[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "mission-pending" && api.Writes == 1, "Pending is not a completed reward.");
            api.ObjectivesBody = ObjectivesFixture();
            result = service.ApplyAsync(expected, LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Rewards.CanClaimMission(result.Rewards.Missions[0]) &&
                result.Rewards.Missions[0].Status.StartsWith("领取结果待核对", StringComparison.Ordinal), "Pending fulfillment cannot reopen a transient selection.");
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaim, expected.Missions[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "Never replay the unresolved reward.");
            api.ObjectivesBody = ObjectivesFixture("COMPLETED", false);
            result = service.ApplyAsync(expected, LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Rewards.Missions[0].MissionClaimBlocked && !result.Rewards.CanClaimMission(result.Rewards.Missions[0]),
                "Only completion reconciles the pending mission without reopening its action.");
            api.ObjectivesBody = ObjectivesFixture();
            result = service.ApplyAsync(expected, LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Rewards.CanClaimMission(result.Rewards.Missions[0]) && result.Rewards.MissionClaimBatch.Length == 0,
                "A terminal observation cannot reopen the same mission window on a stale selection regression.");
            api.ObjectivesBody = ObjectivesFixture().Replace("\"startTime\":0", "\"startTime\":1");
            result = service.ApplyAsync(expected, LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.CanClaimMission(result.Rewards.Missions[0]), "A genuinely new mission window is distinct from a settled old window.");

            api = new LootFixture { ObjectivesBody = ObjectivesFixture(), Apply = false, WriteStatus = 403 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaim, expected.Missions[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "rejected" && api.Writes == 1 && result.Rewards.CanClaimMission(result.Rewards.Missions[0]) &&
                result.Rewards.Missions[0].Status.StartsWith("可领取", StringComparison.Ordinal), "A confirmed rejection restores only the matching fresh choice.");

            api = new LootFixture { ObjectivesBody = ObjectivesFixture(), Apply = false, WriteStatus = 403, ChangeAccountOnWrite = true };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaim, expected.Missions[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "mission-unverified" && result.Rewards == null && api.Writes == 1,
                "Even a rejected write cannot publish an old account's snapshot.");

            api = new LootFixture { ObjectivesBody = ObjectivesFixture(), ChangeAccountOnWrite = true };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaim, expected.Missions[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "mission-unverified" && result.Rewards == null && api.Writes == 1, "Account change must suppress another account's result.");
        }

        private static void ValidateMissionChoices()
        {
            var original = ObjectivesFixture(choices: true);
            var rows = LeagueRewardsOverviewService.ParseObjectives(Bytes(original), 1000, out var limited);
            Require(rows != null && rows.Length == 2 && !limited && rows[0].MissionId == rows[1].MissionId &&
                rows[0].MissionGroup == "first" && rows[0].Reward == "奖励 First ×3" &&
                rows[1].MissionGroup == "second" && rows[1].Reward == "奖励 Second ×2",
                "Expose every observed selectable reward group in sequence order.");
            var shared = original.Replace("\"rewards\":[", "\"rewards\":[{\"sequence\":3,\"rewardGroup\":\"\",\"rewardType\":\"CURRENCY\",\"description\":\"Shared\",\"quantity\":1},");
            rows = LeagueRewardsOverviewService.ParseObjectives(Bytes(shared), 1000, out limited);
            Require(rows.All(x => x.Reward.Contains("Shared ×1")), "Unconditional reward details remain visible in every choice.");
            var api = new LootFixture { ObjectivesBody = original, ExpectedMissionGroup = "second", ExpectedViewedMissionIds = new[] { "mission1" } };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(expected.MissionItemCount == 1 && expected.MissionViewBatch.Length == 1 &&
                expected.Missions.All(expected.CanClaimMission), "Choice rows do not inflate mission or viewed counts.");
            var selected = expected.Missions.Single(x => x.MissionGroup == "second");
            api.ObjectivesBody = original.Replace("Second", "Changed");
            var result = service.ApplyAsync(expected, LeagueLootAction.MissionClaim, selected, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Changed alternative invalidates the selection.");
            api.ObjectivesBody = original;
            api.Apply = false;
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaim, selected, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "mission-unverified" && api.Writes == 1 && result.Rewards.Missions.All(x => !result.Rewards.CanClaimMission(x)),
                "Unresolved selection blocks all groups of the same mission.");
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaim, expected.Missions[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "A different reward group cannot replay a pending mission.");
            api.Apply = true;
            result = service.ApplyAsync(expected, LeagueLootAction.MissionViewedAll, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "missions-viewed" && result.Detail == "1/1" && api.LastViewedMissionIds.SequenceEqual(new[] { "mission1" }),
                "Viewed batching sends one identity for a multi-choice mission.");

            api = new LootFixture { ObjectivesBody = original, ExpectedMissionGroup = "second" };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaim, expected.Missions.Single(x => x.MissionGroup == "second"), CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "mission-pending" && api.Writes == 1 && result.Rewards.Missions.Length == 1 &&
                !result.Rewards.CanClaimMission(result.Rewards.Missions[0]), "A pending mission collapses choices without claiming completion.");
            api.ObjectivesBody = original;
            result = service.ApplyAsync(expected, LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.Missions.Length == 2 && result.Rewards.Missions.All(x => !result.Rewards.CanClaimMission(x)),
                "A pending mission blocks all reward alternatives on a transient response.");
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaim, expected.Missions[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "Do not allow switching reward choices while fulfillment is unresolved.");
            var malformed = original.Replace("\"rewardGroup\":\"second\"", "\"rewardGroup\":\"  \"");
            rows = LeagueRewardsOverviewService.ParseObjectives(Bytes(malformed), 1000, out limited);
            Require(rows.Length == 1 && rows[0].MissionGroup == null, "Malformed alternatives cannot authorize a partial selection.");
        }

        private static void ValidateMissionClaimBatch()
        {
            var api = new LootFixture { ObjectivesBody = ObjectivesFixture(multiple: true), ExpectedClaimMissionIds = new[] { "mission1", "mission2" } };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(expected.MissionClaimBatch.Select(x => x.MissionId).SequenceEqual(api.ExpectedClaimMissionIds) &&
                api.Writes == 0, "One explicit batch contains only uniquely selectable missions.");
            api.ObjectivesBody = ObjectivesFixture(multiple: true, choices: true);
            var result = service.ApplyAsync(expected, LeagueLootAction.MissionClaimBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0 && result.Rewards.MissionClaimBatch.Length == 0 &&
                result.Rewards.Missions.All(result.Rewards.CanClaimMission), "Changed multi-choice missions must retain manual selection only.");
            api.ObjectivesBody = ObjectivesFixture(multiple: true);
            var inventoryReads = api.LootMapReads;
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaimBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "missions-claim-observed" && result.Detail == "2/2" && api.Writes == 2 &&
                result.Rewards.MissionClaimBatch.Length == 0 && api.LootMapReads == inventoryReads + 1,
                "Send the existing single mission PUT for each exact choice once; refresh inventory only for the final presentation.");
            api.ObjectivesBody = ObjectivesFixture(multiple: true);
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaimBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 2, "Pending fulfillment cannot reopen a batch.");

            api = new LootFixture { ObjectivesBody = ObjectivesFixture(multiple: true), ExpectedClaimMissionIds = new[] { "mission1", "mission2" }, Apply = false };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaimBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "missions-claim-unverified" && result.Detail == "0/2" && api.Writes == 1 &&
                result.Rewards.MissionClaimBatch.Single().MissionId == "mission2", "Stop on ambiguous write; unrelated remaining task stays actionable.");

            api = new LootFixture { ObjectivesBody = ObjectivesFixture(multiple: true), ExpectedClaimMissionIds = new[] { "mission1", "mission2" }, MissionApplyLimit = 1 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaimBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "missions-claim-unverified" && result.Detail == "1/2" && api.Writes == 2 &&
                result.Rewards.MissionClaimBatch.Length == 0, "A partially accepted batch reports the exact count and fences the ambiguous mission.");

            api = new LootFixture { ObjectivesBody = ObjectivesFixture(multiple: true), ExpectedClaimMissionIds = new[] { "mission1", "mission2" }, ChangeSecondMissionOnFirstWrite = true };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaimBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "missions-claim-unverified" && result.Detail == "1/2" && api.Writes == 1 &&
                result.Rewards.MissionClaimBatch.Single().MissionGroup == "changed",
                "A new reward definition stops the current batch and remains available only for fresh intent.");

            api = new LootFixture { ObjectivesBody = ObjectivesFixture(extraCount: 8),
                ExpectedClaimMissionIds = Enumerable.Range(1, 9).Select(i => "mission" + i).ToArray() };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(expected.MissionClaimBatch.Length == 8, "The counted preview exposes the bounded first eight tasks.");
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaimBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "missions-claim-observed" && result.Detail == "8/8" && api.Writes == 8 &&
                result.Rewards.MissionClaimBatch.Single().MissionId == "mission9", "Remaining tasks are accessible after the bounded batch.");
            result = service.ApplyAsync(result.Rewards, LeagueLootAction.MissionClaimBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "missions-claim-observed" && result.Detail == "1/1" && api.Writes == 9, "The next explicit click can collect the remaining task.");

            api = new LootFixture { ObjectivesBody = ObjectivesFixture(multiple: true), ExpectedClaimMissionIds = new[] { "mission1", "mission2" }, ChangeAccountOnWrite = true };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.MissionClaimBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "missions-claim-unverified" && result.Rewards == null && api.Writes == 1, "Account transition stops all remaining writes.");
        }

        private static void ValidateGroupedMissionPaging()
        {
            var api = new LootFixture { ObjectivesBody = ObjectivesFixture(extraCount: 500) };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var data = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.MissionItemCount == 501 && data.GroupedMissionRows.Length == 501 && data.MissionPage == 1 &&
                data.MissionPageCount == 2 && data.Missions.Length == 500 && !data.MissionDetailsLimited && data.MissionStatusKnown &&
                data.MissionClaimBatch.Length == 8 && data.MissionViewBatch.Length == 128 && data.MissionViewBatchTotal == 501,
                "Full grouped authority is separate from bounded presentation; counted operations use the complete observed collection.");
            var result = service.ApplyAsync(data, LeagueLootAction.MissionPagePrevious, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale", "Cannot page before the first objective page.");
            var lateId = data.GroupedMissionRows.Last().MissionId;
            data = service.ApplyAsync(data, LeagueLootAction.MissionPageNext, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            var row = data.Missions.Single();
            Require(data.MissionPage == 2 && row.MissionId == lateId && data.CanClaimMission(row) && !data.CanPageMissions(1) &&
                data.MissionClaimBatch.Length == 8, "Late page retains exact individual and global counted actions.");
            api.ExpectedClaimMissionIds = new[] { lateId };
            result = service.ApplyAsync(data, LeagueLootAction.MissionClaim, row, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "mission-pending" && api.Writes == 1 &&
                result.Rewards.GroupedMissionRows.Single(x => x.MissionId == lateId).MissionState == "REWARDS_PENDING",
                "Claim a late-page exact identity using full fresh readback, not the first page.");

            api = new LootFixture { ObjectivesBody = ObjectivesFixture(choices: true, extraCount: 250) };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            data = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.MissionItemCount == 251 && data.Missions.Length == 500 && data.MissionClaimBatch.Length == 0 &&
                data.MissionViewBatchTotal == 251, "Count mission identities, not reward choice rows.");
            data = service.ApplyAsync(data, LeagueLootAction.MissionPageNext, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.Missions.Length == 2 && data.Missions[0].MissionId == data.Missions[1].MissionId &&
                data.Missions.All(data.CanClaimMission), "All reward choices of a mission stay together on a page.");

            api = new LootFixture { ObjectivesBody = ObjectivesFixture(extraCount: 500) };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            data = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            var first = data.MissionViewBatch.Select(x => x.MissionId).ToArray();
            api.ExpectedViewedMissionIds = first;
            result = service.ApplyAsync(data, LeagueLootAction.MissionViewedAll, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "missions-viewed" && result.Detail == "128/128" && result.Rewards.MissionViewBatchTotal == 373 &&
                result.Rewards.MissionViewBatch.Length == 128 && !result.Rewards.MissionViewBatch.Any(x => first.Contains(x.MissionId)),
                "Large viewed collections use an exact counted chunk, not a silently disabled all-or-nothing operation.");
            api.ExpectedViewedMissionIds = result.Rewards.MissionViewBatch.Select(x => x.MissionId).ToArray();
            result = service.ApplyAsync(result.Rewards, LeagueLootAction.MissionViewedAll, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "missions-viewed" && result.Rewards.MissionViewBatchTotal == 245 && api.Writes == 2,
                "The next explicit click processes the next bounded set without replay.");
            data = service.ApplyAsync(result.Rewards, LeagueLootAction.MissionPageNext, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            api.ObjectivesBody = ObjectivesFixture();
            data = service.ApplyAsync(data, LeagueLootAction.MissionPagePrevious, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.MissionPage == 1 && data.MissionPageCount == 1 && data.Missions.Length == 1, "A shrinking objective catalog clamps page navigation.");

            var typed = ObjectivesFixture().Replace("\"quantity\":3", "\"quantity\":3,\"itemId\":123");
            api = new LootFixture { ObjectivesBody = typed };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            data = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            api.ObjectivesBody = typed.Replace("\"itemId\":123", "\"itemId\":\"123\"");
            result = service.ApplyAsync(data, LeagueLootAction.MissionClaim, data.Missions[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "A typed reward identity change invalidates a visually identical selection.");

            api = new LootFixture { ObjectivesBody = ObjectivesFixture(), Apply = false, ExpectedViewedMissionIds = new[] { "mission1" } };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            data = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(data, LeagueLootAction.MissionClaim, data.Missions[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "mission-unverified", "Fixture retains an ambiguous claim.");
            result = service.ApplyAsync(data, LeagueLootAction.MissionViewedAll, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "missions-view-unverified", "Fixture retains an ambiguous viewed request.");
            api.ObjectivesBody = ObjectivesFixture("COMPLETED", false).Replace("\"startTime\":0", "\"startTime\":1");
            result = service.ApplyAsync(data, LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.MissionClaimPendingCount == 1 && result.Rewards.MissionViewPendingCount == 1,
                "A different time window cannot reconcile the old pending claim or viewed write.");
            api.ObjectivesBody = ObjectivesFixture();
            result = service.ApplyAsync(data, LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Rewards.CanClaimMission(result.Rewards.Missions[0]) && !result.Rewards.CanMarkMission(result.Rewards.Missions[0]) &&
                result.Rewards.MissionClaimBatch.Length == 0 && result.Rewards.MissionViewBatch.Length == 0 && api.Writes == 2,
                "Unresolved old-window writes remain fenced after a transient different-window response.");
        }

        private static void ValidateMissionSeriesCatalog()
        {
            const string catalog = "[{\"id\":\"series1\",\"internalName\":\"event_one\",\"title\":\"Event One\"}]";
            var api = new LootFixture { ObjectivesBody = ObjectivesFixture(choices: true), SeriesBody = catalog,
                SeriesMissionsBody = "[{\"id\":\"mission1\",\"status\":\"COMPLETED\"},{\"id\":\"mission2\",\"status\":\"PENDING\",\"title\":\"Scoped task\",\"objectives\":[{\"currentValue\":2,\"goal\":5}]}]" };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult();
            var data = result.Rewards;
            var series = data.Missions.Single(x => x.SeriesId != null);
            Require(result.State == "objectives" && data.SeriesCatalogLoaded && !data.SeriesCatalogLimited &&
                data.SeriesCount == 1 && data.MissionItemCount == 1 && data.MissionViewBatch.Length == 1 &&
                series.Name == "Event One" && series.Progress == "任务 2 项 · 已完成 1 项" &&
                !data.CanClaimMission(series) && !data.CanMarkMission(series) && api.Writes == 0 && api.SeriesReads == 1,
                "Series catalog uses the observed internal name for detail reads, without duplicating mission counts or authorizing writes.");
            var scoped = data.Missions.Single(x => x.SeriesMissionId != null);
            Require(scoped.SeriesMissionId == "mission2" && scoped.Name == "Scoped task" && scoped.Category == "Event One" &&
                scoped.Progress == "2/5" && scoped.Status == "进行中" && !data.CanMarkMission(scoped) &&
                !data.CanClaimMission(scoped) && !data.CanOptSeries(scoped), "Display scoped mission progress without duplicate objective rows or write authority.");
            result = service.ApplyAsync(data, LeagueLootAction.MissionClaim, scoped, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "A series-only row cannot authorize a claim.");
            api.SeriesMissionsBody = "{}";
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.SeriesCatalogLimited && result.Rewards.Missions.Single(x => x.SeriesId != null).Progress == "任务明细未知",
                "Malformed series detail remains unknown.");
            Require(LeagueRewardsOverviewService.ParseMissionSeries(Bytes("[]")).Length == 0 &&
                LeagueRewardsOverviewService.ParseMissionSeries(Bytes(catalog.Replace("event_one", "../bad"))) == null &&
                LeagueRewardsOverviewService.ParseMissionSeries(Bytes(catalog.TrimEnd(']') + "," + catalog.TrimStart('['))) == null,
                "Empty series is valid; unsafe or duplicate identities are not.");
            api.ObjectivesBody = "{}";
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "objectives" && result.Rewards.SeriesCatalogLoaded && !result.Rewards.MissionsAvailable &&
                result.Rewards.MissionViewBatch.Length == 0 && result.Rewards.Missions.All(x => !result.Rewards.CanClaimMission(x)),
                "Series query remains independent when the objectives resource fails.");
            api.SeriesMissionsBody = "[{\"id\":\"mission2\",\"status\":\"PENDING\"}]";
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.Missions.Any(x => x.SeriesMissionId == "mission2") && result.Rewards.MissionViewBatch.Length == 0,
                "Series-only details remain visible when the grouped resource fails.");
            Require(LeagueRewardsOverviewService.ParseSeriesMissionDetails(series, Bytes("[{\"id\":\"same\",\"status\":\"COMPLETED\"},{\"id\":\"same\",\"status\":\"PENDING\"}]")) == null,
                "Reject malformed duplicate scoped identities.");
            api.ChangeAccountOnSeries = true;
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Rewards == null && api.Writes == 0,
                "Never display another account's series catalog.");
        }

        private static void ValidateSeriesOpt()
        {
            Require(typeof(ILeagueSeriesOptWriteApi).IsAssignableFrom(typeof(LeagueMatchmakingWriteApiClient)), "Production series writer required.");
            Require(LeagueMatchmakingWriteApiClient.TryBuildSeriesOptRequest("series1", false, out var body) &&
                body == @"{""option"":""OPT_IN"",""seriesId"":""series1""}" &&
                LeagueMatchmakingWriteApiClient.TryBuildSeriesOptRequest("123", true, out body) &&
                body == @"{""option"":""OPT_IN"",""seriesId"":123}" &&
                !LeagueMatchmakingWriteApiClient.TryBuildSeriesOptRequest("../bad", false, out body) &&
                !LeagueMatchmakingWriteApiClient.TryBuildSeriesOptRequest("0123", true, out body), "Preserve observed wire identity type.");
            var api = new LootFixture { ObjectivesBody = ObjectivesFixture(),
                SeriesBody = @"[{""id"":""series1"",""internalName"":""event_one""},{""id"":""series2"",""internalName"":""other""}]",
                SeriesMissionsBody = "[]", TftEventsBody = @"{""subNavTabs"":[{""dailyLoginSeriesId"":""event_one""}]}" };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            var row = expected.Missions.Single(x => x.SeriesId == "series1");
            Require(expected.CanOptSeries(row) && !expected.CanOptSeries(expected.Missions.Single(x => x.SeriesId == "series2")) && api.Writes == 0,
                "Only a currently configured daily event series is actionable; catalog read never opts in.");
            var config = api.TftEventsBody; api.TftEventsBody = @"{""subNavTabs"":[]}";
            var result = service.ApplyAsync(expected, LeagueLootAction.SeriesOpt, row, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Changed event mapping blocks an old selection.");
            api.TftEventsBody = config; api.WriteStatus = 409;
            result = service.ApplyAsync(expected, LeagueLootAction.SeriesOpt, row, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "series-unverified" && !result.Rewards.CanOptSeries(result.Rewards.Missions.Single(x => x.SeriesId == "series1")) && api.Writes == 1,
                "Ambiguous response fences the series across refresh.");
            result = service.ApplyAsync(expected, LeagueLootAction.SeriesOpt, row, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "Never repeat uncertain participation requests.");
            service = new LeagueLootActionService(api, api, () => api.Owner); api.WriteStatus = 204;
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.SeriesOpt, expected.Missions.Single(x => x.SeriesId == "series1"), CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "series-submitted" && api.Writes == 2 &&
                result.Rewards.Missions.Single(x => x.SeriesId == "series1").Status == "参与请求已接受", "HTTP acceptance is not proof of enrolled state.");
            service = new LeagueLootActionService(api, api, () => api.Owner); api.ChangeAccountOnWrite = true;
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.SeriesOpt, expected.Missions.Single(x => x.SeriesId == "series1"), CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "series-unverified" && result.Rewards == null && api.Writes == 3, "Do not expose next account after participation.");
        }

        private static void ValidateTargetedSeriesDetails()
        {
            var api = new LootFixture { ObjectivesBody = ObjectivesFixture(),
                SeriesBody = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(Enumerable.Range(0, 18).Select(i => new { id = "series_" + i, internalName = "event_" + i.ToString("D2") }).ToArray()) };
            var route = LeagueRewardsOverviewService.SeriesMissionsPath + "event_17";
            api.StoreBodies[route] = @"[{""id"":""mission_scoped"",""status"":""PENDING"",""title"":""Late series task"",""objectives"":[{""currentValue"":1,""goal"":3}]}]";
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            var selected = expected.Missions.Single(x => x.SeriesId == "series_17");
            Require(expected.SeriesCatalogLimited && expected.CanInspectSeries(selected) && !expected.Missions.Any(x => x.SeriesMissionId == "mission_scoped"), "Series outside initial fan-out remain individually inspectable.");
            var result = service.ApplyAsync(expected, LeagueLootAction.SeriesDetails, selected, CancellationToken.None).GetAwaiter().GetResult();
            var scoped = result.Rewards.Missions.Single(x => x.SeriesMissionId != null);
            Require(result.State == "series-details" && scoped.Name == "Late series task" && scoped.Progress == "1/3" &&
                result.Rewards.MissionViewBatch.Length == 0 && !result.Rewards.CanClaimMission(scoped) && api.Writes == 0, "Selected series reads exact current identity without granting grouped write authority.");
            api.SeriesBody = api.SeriesBody.Replace("event_17", "changed_17");
            result = service.ApplyAsync(expected, LeagueLootAction.SeriesDetails, selected, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "A changed series identity cannot select another resource.");
        }

        private static void ValidateSeriesIdentityRaces()
        {
            const string catalog = "[{\"id\":\"series1\",\"internalName\":\"event_one\"}]";
            const string config = "{\"subNavTabs\":[{\"dailyLoginSeriesId\":\"event_one\"}]}";
            const string missions = "[{\"id\":\"scoped_a\",\"status\":\"PENDING\"}]";
            var api = new LootFixture { ObjectivesBody = ObjectivesFixture(), SeriesBody = catalog,
                SeriesMissionsBody = missions, TftEventsBody = config };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var data = service.ApplyAsync(api.Snapshot(), LeagueLootAction.SeriesCatalog, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            var selected = data.Missions.Single(x => x.SeriesId == "series1");
            api.SeriesBodyAfterChild = catalog.Replace("event_one", "event_changed");
            var result = service.ApplyAsync(data, LeagueLootAction.SeriesDetails, selected, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Rewards == null && api.Writes == 0,
                "An internal-name change during child reads cannot publish old series details.");
            api.SeriesBody = catalog;
            api.SeriesBodyAfterChild = catalog.Replace("event_one", "event_changed");
            result = service.ApplyAsync(data, LeagueLootAction.SeriesOpt, selected, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Changed identity during preflight cannot opt in.");
            api.SeriesBody = catalog; api.SeriesBodyAfterChild = catalog.Replace("event_one", "event_changed");
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.SeriesCatalogLimited && result.Rewards.Missions.All(x => x.SeriesId == null && x.SeriesMissionId == null),
                "Grouped objectives retain their own authority without publishing changed series data.");
            var twoSeries = catalog.Substring(0, catalog.Length - 1) + ",{\"id\":\"series2\",\"internalName\":\"event_two\"}]";
            api.SeriesBody = twoSeries;
            api.StoreBodies[LeagueRewardsOverviewService.SeriesMissionsPath + "event_two"] = missions;
            api.SeriesBodyAfterChild = twoSeries.Replace("event_one", "event_changed");
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.Missions.Single(x => x.SeriesMissionId == "scoped_a").Category == "event_two" &&
                result.Rewards.Missions.Any(x => x.SeriesId == "series2") && result.Rewards.Missions.All(x => x.SeriesId != "series1"),
                "A removed unstable series cannot consume the stable series' duplicate child or display capacity.");
            api.SeriesBody = catalog;
            api.TftEventsBodyAfterRead = "{\"subNavTabs\":[]}";
            result = service.ApplyAsync(data, LeagueLootAction.SeriesOpt, selected, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0 && !result.Rewards.CanOptSeries(result.Rewards.Missions[0]),
                "Event mapping removal during preflight invalidates opt-in.");
            api.TftEventsBody = config; api.SeriesMissionsBody = "{}";
            result = service.ApplyAsync(data, LeagueLootAction.SeriesOpt, selected, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0 && !result.Rewards.CanOptSeries(result.Rewards.Missions[0]),
                "Unavailable scoped mission list cannot authorize participation.");
            api.SeriesMissionsBody = missions; api.WriteStatus = 403;
            api.SeriesBodyAfterWrite = catalog.Replace("event_one", "event_changed");
            result = service.ApplyAsync(data, LeagueLootAction.SeriesOpt, selected, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "series-unverified" && result.Rewards == null && api.Writes == 1,
                "Changed identity after explicit rejection cannot release the participation fence.");
            api.SeriesBody = catalog;
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.SeriesCatalog, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Rewards.CanOptSeries(result.Rewards.Missions[0]), "Returning identity remains fenced after ambiguous rejection readback.");
        }

        private static void ValidateIndependentSeriesCatalog()
        {
            const string catalog = "[{\"id\":\"series1\",\"internalName\":\"event_one\"},{\"id\":\"series2\",\"internalName\":\"event_two\"}]";
            var api = new LootFixture { ObjectivesBody = "{}", SeriesBody = catalog, SeriesMissionsBody = "[]",
                TftEventsBody = "{\"subNavTabs\":[{\"dailyLoginSeriesId\":\"event_one\"}]}" };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.SeriesCatalog, null, CancellationToken.None).GetAwaiter().GetResult();
            var data = result.Rewards;
            Require(result.State == "series-catalog" && data.SeriesCatalogLoaded && data.SeriesCount == 2 &&
                data.Missions.Length == 2 && data.Missions.All(data.CanInspectSeries) && data.MissionClaimBatch.Length == 0 &&
                data.MissionViewBatch.Length == 0 && api.SeriesReads == 0 && api.Writes == 0,
                "Independent series catalog never consumes grouped objective display capacity or fans out child reads.");
            var selected = data.Missions.Single(x => x.SeriesId == "series1");
            Require(data.CanOptSeries(selected), "Configured event mapping remains actionable.");
            result = service.ApplyAsync(data, LeagueLootAction.SeriesDetails, selected, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "series-details" && api.SeriesReads == 1 && result.Rewards.CanOptSeries(result.Rewards.Missions[0]),
                "Selected child details reuse the existing exact identity route.");
            api.WriteStatus = 403;
            result = service.ApplyAsync(data, LeagueLootAction.SeriesOpt, selected, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "rejected" && api.Writes == 1 && result.Rewards.CanOptSeries(result.Rewards.Missions[0]),
                "Confirmed rejection restores only a refreshed configured series.");
            api.ChangeEventOnSeriesWrite = true;
            result = service.ApplyAsync(result.Rewards, LeagueLootAction.SeriesOpt, result.Rewards.Missions[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "series-unverified" && api.Writes == 2 && !result.Rewards.CanOptSeries(result.Rewards.Missions[0]),
                "A rejected write with changed event mapping remains fenced.");
            api.TftEventsBody = "{\"subNavTabs\":[{\"dailyLoginSeriesId\":\"event_one\"}]}";
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.SeriesCatalog, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Rewards.CanOptSeries(result.Rewards.Missions.Single(x => x.SeriesId == "series1")), "Changed mapping cannot silently reopen a rejected write.");
            api.SeriesBody = "{}";
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.SeriesCatalog, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "series-catalog-unavailable" && result.Rewards.Missions == null, "Malformed catalog is not an empty catalog.");
            api.SeriesBody = catalog; api.ChangeAccountOnSeries = true;
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.SeriesCatalog, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Rewards == null, "Do not publish a different account's series list.");
        }

        private static void ValidateSeriesPaging()
        {
            var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
            var api = new LootFixture { ObjectivesBody = "{}", SeriesBody = serializer.Serialize(Enumerable.Range(0, 1001)
                .Select(i => new { id = "series_" + i.ToString("D4"), internalName = "event_" + i.ToString("D4") }).ToArray()) };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var data = service.ApplyAsync(api.Snapshot(), LeagueLootAction.SeriesCatalog, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.SeriesPage == 1 && data.SeriesPageCount == 3 && data.Missions.Length == 500 && !data.CanPageSeries(-1) && data.CanPageSeries(1) &&
                !data.SeriesDetailPaged && !data.SeriesCatalogLimited, "The independent directory exposes bounded pages, not a truncated catalog.");
            var result = service.ApplyAsync(data, LeagueLootAction.SeriesPagePrevious, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale", "A directory cannot page before its beginning.");
            data = service.ApplyAsync(data, LeagueLootAction.SeriesPageNext, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.SeriesPage == 2 && data.Missions[0].SeriesId == "series_0500" && data.Missions.Length == 500 && data.CanPageSeries(-1), "Second page has the next exact series identities.");
            data = service.ApplyAsync(data, LeagueLootAction.SeriesPageNext, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.SeriesPage == 3 && data.Missions.Length == 1 && data.Missions[0].SeriesId == "series_1000" && !data.CanPageSeries(1), "The last series is individually accessible.");
            var route = LeagueRewardsOverviewService.SeriesMissionsPath + "event_1000";
            api.StoreBodies[route] = serializer.Serialize(Enumerable.Range(0, 1000).Select(i => new { id = "task_" + i, status = "PENDING" }).ToArray());
            data = service.ApplyAsync(data, LeagueLootAction.SeriesDetails, data.Missions[0], CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.SeriesDetailPaged && data.SeriesPage == 1 && data.SeriesPageCount == 3 && data.Missions.Length == 500 &&
                data.Missions[0].SeriesId == "series_1000" && data.MissionClaimBatch.Length == 0 && data.MissionViewBatch.Length == 0,
                "Scoped details preserve their series header and remain read-only.");
            data = service.ApplyAsync(data, LeagueLootAction.SeriesPageNext, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.SeriesPage == 2 && data.Missions[1].SeriesMissionId == "task_499" && !data.CanClaimMission(data.Missions[1]), "Second detail page keeps scoped identity and no grouped authority.");
            data = service.ApplyAsync(data, LeagueLootAction.SeriesPageNext, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.SeriesPage == 3 && data.Missions.Length == 3 && data.Missions[2].SeriesMissionId == "task_999", "All observed child rows are accessible.");
            var lastDetail = data;
            api.SeriesBody = api.SeriesBody.Replace("event_1000", "changed_1000");
            result = service.ApplyAsync(lastDetail, LeagueLootAction.SeriesPagePrevious, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Rewards == null, "A changed series identity cannot page into another series.");
            api.SeriesBody = api.SeriesBody.Replace("changed_1000", "event_1000");
            api.StoreBodies[route] = "[]";
            data = service.ApplyAsync(data, LeagueLootAction.SeriesPagePrevious, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.SeriesPage == 1 && data.SeriesPageCount == 1 && data.Missions.Length == 1 && !data.CanPageSeries(-1) && !data.CanPageSeries(1), "A shrinking response clamps to its current last page.");
            data = service.ApplyAsync(data, LeagueLootAction.SeriesCatalog, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.SeriesPage == 3 && data.Missions[0].SeriesId == "series_1000" && !data.SeriesDetailPaged, "Returning from detail restores the originating catalog page.");
            api.StoreBodies[route] = "{}";
            data = service.ApplyAsync(data, LeagueLootAction.SeriesDetails, data.Missions[0], CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.SeriesCatalogLimited && data.SeriesPageCount == 0 && !data.CanPageSeries(1), "An unavailable child list does not present fake pages.");
            data = service.ApplyAsync(data, LeagueLootAction.SeriesCatalog, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.SeriesPage == 3 && data.Missions[0].SeriesId == "series_1000", "Unavailable detail still retains the return page.");
            data = service.ApplyAsync(api.Snapshot(), LeagueLootAction.SeriesCatalog, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            api.ChangeAccountOnSeries = true;
            result = service.ApplyAsync(data, LeagueLootAction.SeriesPageNext, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Rewards == null && api.Writes == 0, "Paging never writes or exposes a changed account.");
        }

        private static void ValidateReadOnlyAssetOverview()
        {
            var api = new LootFixture { CurrencyConfig = "{}", ExtraRows = @",{""lootId"":""CURRENCY_champion"",""count"":55,""type"":""CURRENCY""},{""lootId"":""CURRENCY_cosmetic"",""localizedName"":""橙色精萃"",""count"":7,""type"":""CURRENCY""}" };
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("CHAMPION")] = "[]";
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("CHAMPION_SKIN")] = "[]";
            api.StoreBodies[LeagueStoreCatalogSource.WalletPath("RP")] = @"{""RP"":0}";
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = api.Snapshot();
            var result = service.ApplyAsync(expected, LeagueLootAction.AssetOverview, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.AssetViewRequested && result.Rewards.AssetRows.Contains("点券 · 0") &&
                result.Rewards.AssetRows.Contains("蓝色精萃 · 55") && result.Rewards.AssetRows.Contains("橙色精萃 · 7") &&
                api.Writes == 0, "Overview reads source-backed balances and counts without the loot refresh POST.");
            Require(result.State == "asset-partial" && result.Rewards.AssetRows.Contains("已拥有头像 · 未知") &&
                !result.Rewards.CollectionCountsComplete, "Unavailable collection inventory is not an owned count of zero.");
            foreach (var type in LeagueRewardsOverviewService.CollectionAssetTypes)
                api.StoreBodies[LeagueStoreCatalogSource.InventoryPath(type.Key)] = "[]";
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("SUMMONER_ICON")] =
                "[{\"itemId\":11,\"ownershipType\":\"OWNED\"},{\"itemId\":11,\"ownershipType\":\"OWNED\"},{\"itemId\":12,\"ownershipType\":\"RENTED\"}]";
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("WARD_SKIN")] =
                "[{\"itemId\":21,\"ownershipType\":\"OWNED\"}]";
            result = service.ApplyAsync(expected, LeagueLootAction.AssetOverview, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "asset-partial" && result.Rewards.CollectionCountsComplete &&
                result.Rewards.AssetRows.Contains("可兑换种类 · 未知") && result.Rewards.AssetRows.Contains("新增种类 · 未知") &&
                result.Rewards.AssetRows.Contains("已拥有头像 · 1"),
                "Missing loot indicators must not turn a partial read into a complete overview.");

            api.ExtraRows = api.ExtraRows.Replace(@"""type"":""CURRENCY""}",
                @"""type"":""CURRENCY"",""isNew"":false,""redeemableStatus"":""NOT_REDEEMABLE""}");
            api.AssetMissionBody = @"[{""title"":""Mission without status""}]";
            result = service.ApplyAsync(expected, LeagueLootAction.AssetOverview, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "asset-partial" && result.Rewards.AssetRows.Contains("任务 · 1") &&
                result.Rewards.AssetRows.Contains("已完成任务 · 未知") && result.Rewards.AssetRows.Contains("进行中任务 · 未知"),
                "An observed mission count does not prove the completed or in-progress counts.");
            api.AssetMissionBody = @"[{""title"":""Known mission"",""status"":""COMPLETED""}]";
            result = service.ApplyAsync(expected, LeagueLootAction.AssetOverview, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "asset-overview" && result.Rewards.CollectionCountsComplete &&
                result.Rewards.AssetRows.Contains("已拥有头像 · 1") && result.Rewards.AssetRows.Contains("已拥有表情 · 0") &&
                result.Rewards.AssetRows.Contains("已拥有守卫 · 1") && result.Rewards.AssetRows.Contains("已拥有旗帜 · 0") &&
                result.Rewards.AssetRows.Contains("已完成任务 · 1") && result.Rewards.AssetRows.Contains("可兑换种类 · 0") && api.Writes == 0,
                "Collection overview counts distinct permanent ownership only, preserving known zero.");
            var classifiedRows = api.ExtraRows;
            api.ExtraRows += @",{""lootId"":""UNCLASSIFIED"",""count"":3,""isNew"":false,""redeemableStatus"":""NOT_REDEEMABLE""}";
            result = service.ApplyAsync(expected, LeagueLootAction.AssetOverview, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "asset-partial" && result.Rewards.LootUnits.HasValue &&
                result.Rewards.AssetRows.Contains("其他战利品货币 · 部分未知") &&
                result.Rewards.AssetRows.Contains("橙色精萃 · 7") && api.Writes == 0,
                "A known loot quantity without classification cannot establish complete currency coverage.");
            api.ExtraRows = classifiedRows;
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("EMOTE")] = "[{\"ownershipType\":\"OWNED\"}]";
            result = service.ApplyAsync(expected, LeagueLootAction.AssetOverview, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "asset-partial" && result.Rewards.AssetRows.Contains("已拥有表情 · 未知") &&
                result.Rewards.AssetRows.Contains("已拥有头像 · 1"), "Malformed collection does not suppress other asset counts.");
            var icons = LeagueStoreCatalogSource.InventoryPath("SUMMONER_ICON");
            var initialIcons = api.StoreBodies[icons];
            api.StoreBodies[icons] =
                @"[{""itemId"":11,""ownershipType"":""RENTED""},{""itemId"":11,""ownershipType"":""OWNED""}]";
            result = service.ApplyAsync(expected, LeagueLootAction.AssetOverview, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "asset-partial" && result.Rewards.AssetRows.Contains("已拥有头像 · 未知") &&
                result.Rewards.AssetRows.Contains("已拥有守卫 · 1") && api.Writes == 0 &&
                LeagueStoreCatalogSource.ParseOwnedContent(Bytes(api.StoreBodies[icons])).Contains(11),
                "Conflicting display data must not change the separate store parser or hide verified categories.");
            api.StoreBodies[icons] = initialIcons;
            var originalCurrencyRows = api.ExtraRows;
            api.ExtraRows += @",{""lootId"":""UNKNOWN_SHARD_COUNT"",""type"":""CHAMPION""}";
            result = service.ApplyAsync(expected, LeagueLootAction.AssetOverview, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "asset-partial" && result.Rewards.LootCounts == null &&
                result.Rewards.AssetRows.Contains("战利品数量 · 未知") &&
                !result.Rewards.AssetRows.Contains("其他战利品货币 · 部分未知") &&
                result.Rewards.AssetRows.Contains("橙色精萃 · 7") && api.Writes == 0,
                "Unknown noncurrency quantities must not imply unknown currency coverage.");
            api.ExtraRows = originalCurrencyRows;
            api.ExtraRows += @",{""lootId"":""UNKNOWN_count"",""localizedName"":""待核实令牌"",""type"":""CURRENCY""}";
            result = service.ApplyAsync(expected, LeagueLootAction.AssetOverview, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "asset-partial" && result.Rewards.LootCounts == null &&
                result.Rewards.AssetRows.Contains("蓝色精萃 · 55") && result.Rewards.AssetRows.Contains("战利品数量 · 未知") &&
                result.Rewards.AssetRows.Contains("其他战利品货币 · 部分未知") &&
                result.Rewards.AssetRows.Contains("待核实令牌 · 未知") && api.Writes == 0,
                "Show known currency identities with unknown balances without authorizing a spend on partial inventory.");
            api.ExtraRows = originalCurrencyRows + @",{""lootId"":""CURRENCY_champion"",""count"":9,""type"":""CURRENCY""}";
            result = service.ApplyAsync(expected, LeagueLootAction.AssetOverview, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "asset-partial" && result.Rewards.AssetRows.Contains("蓝色精萃 · 未知") &&
                result.Rewards.AssetRows.Contains("橙色精萃 · 7") && api.Writes == 0,
                "A contradictory legacy blue balance cannot be selected by row order.");
            api.ExtraRows = originalCurrencyRows;
            result = service.ApplyAsync(expected, LeagueLootAction.AssetOverview, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Asset overview accepts no selected item or mutation arguments.");
            api.LegacyLootUnavailable = true;
            result = service.ApplyAsync(expected, LeagueLootAction.AssetOverview, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "asset-partial" && result.Rewards.AssetRows.Contains("其他战利品货币 · 未知") && api.Writes == 0,
                "Known wallet remains visible alongside unknown inventory.");
            api.ChangeAccountOnAssets = true;
            api.CurrencyConfig = @"{""currenciesUsingCapWallets"":[""CURRENCY_champion""]}";
            while (api.AssetOverviewReadPaths.TryDequeue(out _)) { }
            result = service.ApplyAsync(expected, LeagueLootAction.AssetOverview, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Rewards == null && api.Writes == 0 &&
                api.AssetOverviewReadPaths.Contains(LeagueStoreCatalogSource.InventoryPath("CHAMPION")) &&
                !api.AssetOverviewReadPaths.Contains(LeagueRewardsOverviewService.BlueWalletPath) &&
                !api.AssetOverviewReadPaths.Contains(LeagueStoreCatalogSource.InventoryPath("SUMMONER_ICON")),
                "An account changed during the base read must suppress optional wallet and collection requests.");
            api.Account = expected.Account;
            api.ChangeAccountOnAssets = false;
            api.ChangeAccountOnAssetPath = LeagueStoreCatalogSource.InventoryPath("WARD_SKIN");
            while (api.AssetOverviewReadPaths.TryDequeue(out _)) { }
            result = service.ApplyAsync(expected, LeagueLootAction.AssetOverview, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Rewards == null && api.Writes == 0 &&
                api.AssetOverviewReadPaths.Contains(api.ChangeAccountOnAssetPath) &&
                !api.AssetOverviewReadPaths.Contains(LeagueStoreCatalogSource.InventoryPath("NEXUS_FINISHER")),
                "An account changed during a collection batch must stop the next batch and discard the result.");
        }

        private static void ValidateMissionViewedBatch()
        {
            string path, body;
            Require(LeagueMatchmakingWriteApiClient.TryBuildMissionViewedRequest(new[] { "mission1", "mission2" }, out path, out body) &&
                path == "/lol-missions/v1/player" && body == "{\"missionIds\":[\"mission1\",\"mission2\"],\"seriesIds\":[]}" &&
                !LeagueMatchmakingWriteApiClient.TryBuildMissionViewedRequest(new[] { "mission1", "mission1" }, out path, out body) &&
                !LeagueMatchmakingWriteApiClient.TryBuildMissionViewedRequest(new[] { "../bad" }, out path, out body) &&
                !LeagueMatchmakingWriteApiClient.TryBuildMissionViewedRequest(new string[0], out path, out body) &&
                !LeagueMatchmakingWriteApiClient.TryBuildMissionViewedRequest(Enumerable.Range(0, 129).Select(x => "mission" + x).ToArray(), out path, out body),
                "Official viewed batching uses a single bounded missionIds array and no invented series IDs.");
            var api = new LootFixture { ObjectivesBody = ObjectivesFixture(multiple: true) };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(expected.MissionViewBatch.Length == 2 && api.Writes == 0, "A complete task snapshot exposes the exact viewed batch.");
            api.ObjectivesBody = ObjectivesFixture();
            var result = service.ApplyAsync(expected, LeagueLootAction.MissionViewedAll, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "A changed task set must not silently replace the selected batch.");
            api.ObjectivesBody = ObjectivesFixture(multiple: true);
            result = service.ApplyAsync(expected, LeagueLootAction.MissionViewedAll, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "missions-viewed" && result.Detail == "2/2" && api.Writes == 1 &&
                api.LastViewedMissionIds.SequenceEqual(new[] { "mission1", "mission2" }) &&
                result.Rewards.MissionViewBatch.Length == 0 && result.Rewards.Missions.All(x => x.IsNew == false),
                "One batch write confirms every selected mission and retains individual claim eligibility.");
            Require(result.Rewards.Missions.All(result.Rewards.CanClaimMission), "Viewed marking is not reward claiming.");
            result = service.ApplyAsync(expected, LeagueLootAction.MissionViewedAll, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "A stale batch cannot replay after successful readback.");

            api = new LootFixture { ObjectivesBody = ObjectivesFixture(multiple: true), PartialMissionView = true };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.MissionViewedAll, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "missions-view-unverified" && result.Detail == "1/2" && api.Writes == 1 &&
                result.Rewards.MissionViewBatch.Length == 0 && !result.Rewards.CanMarkMission(result.Rewards.Missions.Single(x => x.MissionId == "mission2")),
                "Partial readback keeps the unresolved mission blocked, not silently retried.");
            result = service.ApplyAsync(expected, LeagueLootAction.MissionViewedAll, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "Pending batch cannot be replayed.");
            api.ObjectivesBody = ObjectivesFixture(isNew: false, multiple: true);
            result = service.ApplyAsync(expected, LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.MissionViewCapacity == LeagueRewardsOverviewService.MaxMissionBatch,
                "Later observed flags reconcile pending identities.");
            api = new LootFixture { ObjectivesBody = ObjectivesFixture(multiple: true), Apply = false, WriteStatus = 403 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.MissionViewedAll, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "rejected" && result.Rewards.MissionViewBatch.Length == 2 && api.Writes == 1,
                "An explicit rejection restores the unchanged batch for a new user action.");
            api = new LootFixture { ObjectivesBody = ObjectivesFixture(multiple: true), Apply = false, WriteStatus = 403, ChangeAccountOnWrite = true };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.MissionViewedAll, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "missions-view-unverified" && result.Rewards == null && api.Writes == 1,
                "A rejected batch cannot publish the previous account's mission rows.");
            api = new LootFixture { ObjectivesBody = ObjectivesFixture(multiple: true), ChangeAccountOnWrite = true };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Objectives, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.MissionViewedAll, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "missions-view-unverified" && result.Rewards == null && api.Writes == 1,
                "An account change must not expose another account's batch state.");
        }

        private static LootFixture ProgressFixture()
        {
            var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
            var api = new LootFixture();
            api.ProgressConfig = "[{\"progressTrack\":{\"id\":\"main-track\"},\"modesObjectiveGroupList\":{\"ModesObjectiveGroups\":[" +
                "{\"displayData\":{\"name\":\"Mode\",\"progressTrack\":{\"id\":\"mode-track\"}},\"prerequisiteBoon\":{\"id\":\"boon-open\"}}," +
                "{\"displayData\":{\"name\":\"Locked\",\"progressTrack\":{\"id\":\"locked-track\"}},\"locked\":true}," +
                "{\"displayData\":{\"name\":\"Waiting\",\"progressTrack\":{\"id\":\"waiting-track\"}},\"prerequisiteBoon\":{\"id\":\"boon-missing\"}}]}}]";
            var groups = new[] { "group_a", "group_b", "group_future", "group_hidden", "group_mode" };
            var rewards = new[] { new[] { "reward_a", "reward_b" }, new[] { "reward_c" }, new[] { "reward_future" },
                new[] { "reward_hidden" }, new[] { "reward_mode" } };
            api.ProgressGroups = serializer.Serialize(groups.Select((group, i) => new
            {
                id = group, rewards = rewards[i].Select(id => new { id, localizations = new { title = "Reward " + id } }).ToArray()
            }).ToArray());
            api.ProgressGrants = serializer.Serialize(groups.Select((group, i) => new
            {
                info = new { id = "grant_" + group.Substring(6), rewardGroupId = group, status = LeagueProgressRewardSource.Pending, selectedIds = Array.Empty<string>() },
                rewardGroup = new { rewards = rewards[i].Select(id => new { id, localizations = new { title = "Reward " + id } }).ToArray() }
            }).ToArray());
            api.ProgressItems["main-track"] = "[{\"progressRequired\":2,\"rewardOptions\":[{\"rewardGroupId\":\"group_a\",\"rewardItemId\":\"boon-open\",\"thumbIconPath\":\"a\"}]}," +
                "{\"progressRequired\":3,\"rewardOptions\":[{\"rewardGroupId\":\"group_b\",\"thumbIconPath\":\"b\"}]}," +
                "{\"progressRequired\":9,\"rewardOptions\":[{\"rewardGroupId\":\"group_future\",\"thumbIconPath\":\"future\"}]}," +
                "{\"progressRequired\":1,\"rewardOptions\":[{\"rewardGroupId\":\"group_hidden\"}]}]";
            foreach (var track in new[] { "mode-track", "locked-track", "waiting-track" })
                api.ProgressItems[track] = "[{\"progressRequired\":1,\"rewardOptions\":[{\"rewardGroupId\":\"group_mode\",\"thumbIconPath\":\"mode\"}]}]";
            foreach (var track in api.ProgressItems.Keys) api.ProgressCounters[track] = "{\"counters\":[{\"counterValue\":5}]}";
            return api;
        }

        private static void ValidateStoreCatalog()
        {
            Require(typeof(ILeagueStoreCatalogWriteApi).IsAssignableFrom(typeof(LeagueMatchmakingWriteApiClient)),
                "The production transport must provide the scoped catalog refresh.");
            var api = new LootFixture();
            var catalog = @"[{""id"":""store_a"",""displayMetadata"":{""shoppefront"":{""categories"":[""SKINS""]}},""catalogEntries"":[{""id"":""entry_a"",""endTime"":""2099-01-01T00:00:00Z"",""purchaseUnits"":[{""fulfillment"":{""itemTypeId"":""d620ae7b-cf87-496c-96c5-893c99dc2791"",""itemId"":""skin_a"",""name"":""Fixture Skin""},""paymentOptions"":[{""key"":""rp"",""payments"":[{""name"":""RP"",""finalDelta"":100}]}]}],""purchaseLimits"":[{""ruleId"":""rule_a""}],""prerequisites"":[]}]}]";
            foreach (var store in LeagueStoreCatalogSource.Stores)
                api.StoreBodies[LeagueStoreCatalogSource.CatalogPath(store)] = "[]";
            api.StoreBodies[LeagueStoreCatalogSource.CatalogPath(LeagueStoreCatalogSource.Stores[0])] = catalog;
            api.StoreBodies[LeagueStoreCatalogSource.WalletPath("RP")] = @"{""RP"":500}";
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("CHAMPION_SKIN")] = @"[{""ownershipType"":""OWNED"",""uuid"":""skin_a""}]";
            api.StoreBodies[LeagueStoreCatalogSource.VelocityPath] = @"{""rule_a"":{""availableTokens"":2}}";
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.StoreCatalog, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "store-catalog" && result.Rewards.StoreCatalogLoaded &&
                api.StoreRefreshes == 1 && api.Writes == 0 &&
                result.Rewards.StoreCatalog.Any(x => x.Name == "Fixture Skin" && x.Status.Contains("已拥有") &&
                    x.Reward.Contains("100") && x.Reward.Contains("500")), "Catalog projects ownership and actual quoted cost without purchasing.");
            api.StoreBodies.Remove(LeagueStoreCatalogSource.WalletPath("RP"));
            api.StoreBodies[LeagueStoreCatalogSource.CatalogPath(LeagueStoreCatalogSource.Stores[1])] = "{}";
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.StoreCatalog, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "store-catalog-partial" && result.Rewards.StoreCatalog.Any(x => x.Name == "Fixture Skin") &&
                api.Writes == 0, "Partial reads retain observed offers, without spending.");
            api.ChangeAccountOnWrite = true;
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.StoreCatalog, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Rewards == null && api.Writes == 0, "Never publish the next account's catalog.");
        }

        private static LootFixture StorePurchaseFixture()
        {
            var api = new LootFixture();
            foreach (var store in LeagueStoreCatalogSource.Stores)
                api.StoreBodies[LeagueStoreCatalogSource.CatalogPath(store)] = "[]";
            api.StoreBodies[LeagueStoreCatalogSource.CatalogPath("MYTHIC_SHOP")] =
                @"[{""id"":""store_a"",""catalogEntries"":[{""id"":""entry_a"",""endTime"":""2099-01-01T00:00:00Z"",""purchaseUnits"":[{""fulfillment"":{""itemTypeId"":""bb69c4a5-35a6-423c-a61a-a1eb4ca1aae7"",""itemId"":""icon_a"",""name"":""raw_icon"",""delta"":1},""paymentOptions"":[{""key"":""rp_option"",""payments"":[{""name"":""RP"",""finalDelta"":100}]},{""key"":""be_option"",""payments"":[{""name"":""BE"",""finalDelta"":50}]}]}],""purchaseLimits"":[{""ruleId"":""rule_a""}],""prerequisites"":[]}]}]";
            api.StoreBodies[LeagueStoreCatalogSource.GameDataPath("icon_a")] = @"{""gipName"":""Fixture Icon""}";
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("SUMMONER_ICON")] = "[]";
            api.StoreBodies[LeagueStoreCatalogSource.WalletPath("RP")] = @"{""RP"":500}";
            api.StoreBodies[LeagueStoreCatalogSource.WalletPath("BE")] = @"{""BE"":200}";
            api.StoreBodies[LeagueStoreCatalogSource.VelocityPath] = @"{""rule_a"":{""availableTokens"":2}}";
            api.StoreBodies[LeagueStoreCatalogSource.ReceiptPath("receipt_a")] = @"{""status"":""Success""}";
            return api;
        }

        private static LeagueRewardsOverview OpenStorePreview(LootFixture api, LeagueLootActionService service)
        {
            var catalog = service.ApplyAsync(api.Snapshot(), LeagueLootAction.StoreCatalog, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            var selected = catalog.StoreCatalog.Single(x => x.StoreOffer != null);
            Require(catalog.CanPreviewStore(selected) && !catalog.CanBuyStore(selected), "Catalog alone cannot authorize spending.");
            return service.ApplyAsync(catalog, LeagueLootAction.StorePreview, selected, CancellationToken.None).GetAwaiter().GetResult().Rewards;
        }

        private static void ValidateStorePurchase()
        {
            Require(typeof(ILeagueStorePurchaseWriteApi).IsAssignableFrom(typeof(LeagueMatchmakingWriteApiClient)),
                "The production transport must implement the scoped store purchase.");
            var api = StorePurchaseFixture();
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var preview = OpenStorePreview(api, service);
            Require(preview.StoreCatalog.Length == 2 && preview.StoreCatalog.All(x => preview.CanBuyStore(x) && x.Name == "Fixture Icon"),
                "Each observed affordable payment option has its own explicit localized quote.");
            var rp = preview.StoreCatalog.Single(x => x.StorePlan.Price.Key == "rp_option");
            string body;
            Require(LeagueStoreCatalogSource.TryBuildRequest(rp.StorePlan, out body) &&
                body == "{\"purchaseItems\":[{\"catalogEntryId\":\"entry_a\",\"paymentOptions\":[\"rp_option\"],\"quantity\":1,\"storeId\":\"store_a\"}],\"purchaseTimeOut\":10000}",
                "Use the exact selected payment key and source quantity in the typed body.");
            var path = LeagueStoreCatalogSource.CatalogPath("MYTHIC_SHOP");
            var original = api.StoreBodies[path];
            api.StoreBodies[path] = original.Replace("\"finalDelta\":100", "\"finalDelta\":120");
            var result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, rp, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.StorePurchaseWrites == 0, "Changed price must not silently spend.");
            api.StoreBodies[path] = original;
            api.StoreBodies[LeagueStoreCatalogSource.VelocityPath] = @"{""rule_a"":{""availableTokens"":0}}";
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, rp, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.StorePurchaseWrites == 0, "A depleted limit cannot authorize purchase.");
            api.StoreBodies[LeagueStoreCatalogSource.VelocityPath] = @"{""rule_a"":{""availableTokens"":2}}";
            api.StoreBodies[LeagueStoreCatalogSource.WalletPath("RP")] = @"{""RP"":99}";
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, rp, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.StorePurchaseWrites == 0, "Insufficient balance cannot authorize purchase.");
            api.StoreBodies[LeagueStoreCatalogSource.WalletPath("RP")] = @"{""RP"":500}";
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, rp, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "store-purchased" && api.StorePurchaseWrites == 1 &&
                result.Rewards.StoreCatalog.All(x => !result.Rewards.CanBuyStore(x)), "Success requires terminal receipt and refreshed ownership.");
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, rp, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.StorePurchaseWrites == 1, "Already owned item must not be purchased again.");

            api = StorePurchaseFixture(); api.StoreDelayedOwnership = true;
            service = new LeagueLootActionService(api, api, () => api.Owner);
            preview = OpenStorePreview(api, service); rp = preview.StoreCatalog[0];
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, rp, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "store-purchased-pending" && result.Rewards.SpendingBlocked && api.StorePurchaseWrites == 1,
                "Successful receipt with delayed ownership remains fenced.");
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, rp, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.StorePurchaseWrites == 1, "Do not resubmit before ownership propagation.");
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("SUMMONER_ICON")] = @"[{""ownershipType"":""OWNED"",""uuid"":""icon_a""}]";
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.StoreCatalog, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "store-purchased" && !result.Rewards.SpendingBlocked && api.StorePurchaseWrites == 1,
                "Explicit catalog refresh reconciles the original receipt and ownership.");

            api = StorePurchaseFixture(); api.StoreMissingReceipt = true;
            service = new LeagueLootActionService(api, api, () => api.Owner);
            preview = OpenStorePreview(api, service); rp = preview.StoreCatalog[0];
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, rp, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "store-unverified" && result.Rewards.SpendingBlocked && api.StorePurchaseWrites == 1,
                "A successful HTTP status without a valid token is not a receipt.");
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, rp, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.StorePurchaseWrites == 1, "No automatic retry of ambiguous purchase.");

            api = StorePurchaseFixture(); api.StoreDelayedOwnership = true;
            api.StoreBodies[LeagueStoreCatalogSource.ReceiptPath("receipt_a")] = @"{""status"":""Failure""}";
            service = new LeagueLootActionService(api, api, () => api.Owner);
            preview = OpenStorePreview(api, service);
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, preview.StoreCatalog[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "store-failed" && !result.Rewards.SpendingBlocked && api.StorePurchaseWrites == 1,
                "Authoritative failure releases the pending fence; another purchase requires a new explicit preview.");
            Require(LeagueStoreCatalogSource.ParseReceiptToken(Bytes("\"bad/path\"")) == null &&
                LeagueStoreCatalogSource.ParseReceiptStatus(Bytes("{\"status\":\"Pending\"}")) == null,
                "Receipt token and terminal status are validated.");
        }

        private static LootFixture StorePrerequisiteFixture()
        {
            var api = StorePurchaseFixture();
            var path = LeagueStoreCatalogSource.CatalogPath("MYTHIC_SHOP");
            api.StoreBodies[path] = @"[{""id"":""store_a"",""catalogEntries"":[
              {""id"":""chroma_entry"",""endTime"":""2099-01-01T00:00:00Z"",""purchaseUnits"":[{""fulfillment"":{""itemTypeId"":""d620ae7b-cf87-496c-96c5-893c99dc2791"",""itemId"":""chroma_a"",""delta"":1},""paymentOptions"":[{""key"":""chroma_rp"",""payments"":[{""name"":""RP"",""finalDelta"":100}]}]}],""purchaseLimits"":[{""ruleId"":""rule_a""}],""prerequisites"":[{""catalogEntryId"":""skin_entry""},{""catalogEntryId"":""champ_entry""}]}],
              ""prerequisiteCatalogEntries"":[
              {""id"":""skin_entry"",""endTime"":""2099-01-01T00:00:00Z"",""purchaseUnits"":[{""fulfillment"":{""itemTypeId"":""d620ae7b-cf87-496c-96c5-893c99dc2791"",""itemId"":""skin_a"",""delta"":1},""paymentOptions"":[{""key"":""skin_rp"",""payments"":[{""name"":""RP"",""finalDelta"":300}]},{""key"":""skin_be"",""payments"":[{""name"":""BE"",""finalDelta"":50}]}]}],""purchaseLimits"":[{""ruleId"":""rule_a""}],""prerequisites"":[]},
              {""id"":""champ_entry"",""endTime"":""2099-01-01T00:00:00Z"",""purchaseUnits"":[{""fulfillment"":{""itemTypeId"":""7fdbb3e4-c36f-4b3c-9088-b794ff127ff3"",""itemId"":""champ_a"",""delta"":1},""paymentOptions"":[{""key"":""champ_be"",""payments"":[{""name"":""BE"",""finalDelta"":100}]}]}],""purchaseLimits"":[],""prerequisites"":[]}]}]";
            api.StoreBodies[LeagueStoreCatalogSource.GameDataPath("chroma_a")] = @"{""gipName"":""Fixture Chroma"",""id"":103002,""parentSkinId"":103001}";
            api.StoreBodies[LeagueStoreCatalogSource.GameDataPath("skin_a")] = @"{""gipName"":""Fixture Skin"",""id"":103001}";
            api.StoreBodies[LeagueStoreCatalogSource.GameDataPath("champ_a")] = @"{""gipName"":""Fixture Champion"",""id"":103}";
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("CHAMPION_SKIN")] = "[]";
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("CHAMPION")] = "[]";
            return api;
        }

        private static void ValidateStorePrerequisites()
        {
            var api = StorePrerequisiteFixture();
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var preview = OpenStorePreview(api, service);
            Require(preview.StoreCatalog.Length == 2 && preview.StoreCatalog.All(x =>
                preview.CanBuyStore(x) && x.StorePlan.Lines.Length == 3 && x.Reward.Contains("Fixture Skin") &&
                x.Reward.Contains("Fixture Champion")), "Both source-linked prerequisites appear in every complete quote.");
            var mixed = preview.StoreCatalog.Single(x => x.StorePlan.Lines[1].Price.Key == "skin_be");
            Require(mixed.StorePlan.Label.Contains("100") && mixed.StorePlan.Label.Contains("150") &&
                LeagueStoreCatalogSource.TryBuildRequest(mixed.StorePlan, out var body) &&
                body.Contains("\"catalogEntryId\":\"chroma_entry\"") && body.Contains("\"catalogEntryId\":\"skin_entry\"") &&
                body.Contains("\"catalogEntryId\":\"champ_entry\"") && body.Contains("\"skin_be\""),
                "The exact three selected payment keys and aggregate currency amounts form one explicit request.");
            api.StoreBodies[LeagueStoreCatalogSource.WalletPath("BE")] = @"{""BE"":149}";
            var result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, mixed, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.StorePurchaseWrites == 0, "Aggregate currency cost, not just individual affordability, is rechecked.");
            api.StoreBodies[LeagueStoreCatalogSource.WalletPath("BE")] = @"{""BE"":200}";
            api.StoreBodies[LeagueStoreCatalogSource.VelocityPath] = @"{""rule_a"":{""availableTokens"":1}}";
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, mixed, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.StorePurchaseWrites == 0, "A shared limit must cover all purchased lines.");
            api.StoreBodies[LeagueStoreCatalogSource.VelocityPath] = @"{""rule_a"":{""availableTokens"":2}}";
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("CHAMPION")] = @"[{""ownershipType"":""OWNED"",""uuid"":""champ_a"",""itemId"":103}]";
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, mixed, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.StorePurchaseWrites == 0, "Acquiring a prerequisite independently invalidates the old quote.");
            var next = result.Rewards;
            mixed = next.StoreCatalog.Single(x => x.StorePlan != null && x.StorePlan.Lines[1].Price.Key == "skin_be");
            Require(mixed.StorePlan.Lines.Length == 2, "Already-owned prerequisite is omitted from the new request.");
            api.StoreDelayedOwnership = true;
            result = service.ApplyAsync(next, LeagueLootAction.StorePurchase, mixed, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "store-purchased-pending" && result.Rewards.SpendingBlocked && api.StorePurchaseWrites == 1,
                "A receipt alone cannot reconcile a multi-entitlement transaction.");
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("CHAMPION_SKIN")] = @"[{""ownershipType"":""OWNED"",""uuid"":""chroma_a"",""itemId"":103002}]";
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.StoreCatalog, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "store-purchased-pending" && result.Rewards.SpendingBlocked,
                "Ownership of only the main item is insufficient.");
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("CHAMPION_SKIN")] = @"[{""ownershipType"":""OWNED"",""uuid"":""chroma_a"",""itemId"":103002},{""ownershipType"":""OWNED"",""uuid"":""skin_a"",""itemId"":103001}]";
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.StoreCatalog, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "store-purchased" && !result.Rewards.SpendingBlocked && api.StorePurchaseWrites == 1,
                "Only complete observed ownership releases the batch fence.");

            api = StorePrerequisiteFixture();
            service = new LeagueLootActionService(api, api, () => api.Owner);
            api.StoreBodies[LeagueStoreCatalogSource.GameDataPath("skin_a")] = @"{""gipName"":""Wrong Skin"",""id"":103009}";
            preview = OpenStorePreview(api, service);
            Require(preview.StoreCatalog.All(x => !preview.CanBuyStore(x)) && api.StorePurchaseWrites == 0,
                "A linked offer for the wrong numeric parent skin is not a valid prerequisite.");
            api.StoreBodies[LeagueStoreCatalogSource.GameDataPath("skin_a")] = @"{""gipName"":""Fixture Skin"",""id"":103001}";
            api.StoreBodies[LeagueStoreCatalogSource.GameDataPath("champ_a")] = @"{""gipName"":""Wrong Champion"",""id"":104}";
            preview = OpenStorePreview(api, service);
            Require(preview.StoreCatalog.All(x => !preview.CanBuyStore(x)), "An unrelated linked champion cannot satisfy the skin requirement.");
            var path = LeagueStoreCatalogSource.CatalogPath("MYTHIC_SHOP");
            var original = api.StoreBodies[path];
            api.StoreBodies[path] = original.Replace("[{\"catalogEntryId\":\"skin_entry\"},{\"catalogEntryId\":\"champ_entry\"}]", "[]");
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("CHAMPION")] = @"[{""ownershipType"":""OWNED"",""uuid"":""different_champ_uuid"",""itemId"":103}]";
            preview = OpenStorePreview(api, service);
            Require(preview.StoreCatalog.All(x => !preview.CanBuyStore(x)), "Chroma without an owned or explicitly purchased parent skin stays unavailable.");
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("CHAMPION_SKIN")] = @"[{""ownershipType"":""OWNED"",""uuid"":""different_skin_uuid"",""itemId"":103001}]";
            preview = OpenStorePreview(api, service);
            Require(preview.StoreCatalog.Length == 1 && preview.CanBuyStore(preview.StoreCatalog[0]) &&
                preview.StoreCatalog[0].StorePlan.Lines.Length == 1, "Direct chroma purchase uses numeric champion and parent ownership, not UUID equality.");
            api.StoreBodies[path] = original.Replace("\"catalogEntryId\":\"skin_entry\"", "\"catalogEntryId\":\"missing_entry\"");
            var catalog = service.ApplyAsync(api.Snapshot(), LeagueLootAction.StoreCatalog, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(catalog.StoreCatalog.Where(x => x.StoreOffer != null).All(x => !catalog.CanPreviewStore(x)),
                "Unresolved prerequisite links keep the item read-only.");
        }

        private static LootFixture JadeQuantityFixture(bool page = false)
        {
            var api = StorePurchaseFixture();
            api.StoreBodies[LeagueStoreCatalogSource.CatalogPath("MYTHIC_SHOP")] = "[]";
            var catalog = @"[{""id"":""store_a"",""catalogEntries"":[{""id"":""rune_entry"",""endTime"":""2099-01-01T00:00:00Z"",""purchaseUnits"":[{""fulfillment"":{""itemTypeId"":""59247521-1066-4b04-8540-571b7cdd373b"",""itemId"":""rune_a"",""delta"":2,""maxQuantity"":9},""paymentOptions"":[{""key"":""rune_ip"",""payments"":[{""name"":""lol_jade_ip"",""finalDelta"":20}]}]}],""purchaseLimits"":[{""ruleId"":""rule_a""}],""prerequisites"":[]}]}]";
            if (page) catalog = catalog.Replace("59247521-1066-4b04-8540-571b7cdd373b", "fee1e5cb-4d1c-4626-a883-4301c3c55cc7")
                .Replace("\"maxQuantity\":9", "\"maxQuantity\":30");
            api.StoreBodies[LeagueStoreCatalogSource.CatalogPath("JADE_SHOP")] = catalog;
            api.StoreBodies[LeagueStoreCatalogSource.GameDataPath("rune_a")] = @"{""gipName"":""Fixture Rune"",""id"":1001}";
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath(page ? "JADE_RUNE_PAGE" : "JADE_RUNE_MARK")] =
                @"[{""itemId"":1001,""quantity"":2},{""itemId"":1002,""quantity"":1},{""itemId"":1001,""quantity"":1}]";
            api.StoreBodies[LeagueStoreCatalogSource.WalletPath("lol_jade_ip")] = @"{""lol_jade_ip"":100}";
            api.StoreBodies[LeagueStoreCatalogSource.VelocityPath] = @"{""rule_a"":{""availableTokens"":4}}";
            return api;
        }

        private static void ValidateJadeQuantityPurchase()
        {
            var api = JadeQuantityFixture();
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var preview = OpenStorePreview(api, service);
            Require(preview.StoreCatalog.Length == 4 && preview.StoreCatalog.All(x => preview.CanBuyStore(x) &&
                x.StorePlan.Lines[0].CountBefore == 3 && x.StorePlan.Lines[0].OwnedLimit == 9),
                "Rune quantities aggregate matching content ID only and respect remaining velocity tokens.");
            var selected = preview.StoreCatalog.Single(x => x.StorePlan.Lines[0].Quantity == 3);
            Require(selected.StorePlan.Label.Contains("60") && selected.StorePlan.Label.Contains("3 件") &&
                LeagueStoreCatalogSource.TryBuildRequest(selected.StorePlan, out var body) &&
                body.Contains("\"quantity\":3") && body.Contains("\"rune_ip\""),
                "The Jade request uses selected count, not fulfillment delta, and shows total price.");
            var inv = LeagueStoreCatalogSource.InventoryPath("JADE_RUNE_MARK");
            api.StoreBodies[inv] = @"[{""itemId"":1001,""quantity"":7}]";
            var result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, selected, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.StorePurchaseWrites == 0, "Changed ownership and cap invalidate the original quantity quote.");
            api.StoreBodies[inv] = @"[{""itemId"":1001,""quantity"":3}]";
            api.StoreBodies[LeagueStoreCatalogSource.WalletPath("lol_jade_ip")] = @"{""lol_jade_ip"":59}";
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, selected, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.StorePurchaseWrites == 0, "Quantity total must be affordable.");
            api.StoreBodies[LeagueStoreCatalogSource.WalletPath("lol_jade_ip")] = @"{""lol_jade_ip"":100}";
            api.StoreDelayedOwnership = true;
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, selected, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "store-purchased-pending" && result.Rewards.SpendingBlocked && api.StorePurchaseWrites == 1,
                "A quantity receipt must not release the pending fence before the full count is observed.");
            api.StoreBodies.Remove(LeagueStoreCatalogSource.ReceiptPath("receipt_a"));
            api.StoreBodies[inv] = @"[{""itemId"":1001,""quantity"":5}]";
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.StoreCatalog, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "store-purchased-pending" && result.Rewards.SpendingBlocked, "Partial rune count increase is insufficient.");
            api.StoreBodies[inv] = @"[{""itemId"":1001,""quantity"":6}]";
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.StoreCatalog, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "store-purchased" && !result.Rewards.SpendingBlocked && api.StorePurchaseWrites == 1,
                "Full quantity increase reconciles the receipt.");

            api = JadeQuantityFixture(true);
            service = new LeagueLootActionService(api, api, () => api.Owner);
            preview = OpenStorePreview(api, service);
            Require(preview.StoreCatalog.All(x => x.StorePlan.Lines[0].CountBefore == 7 && x.StorePlan.Lines[0].OwnedLimit == 30),
                "Rune pages aggregate all inventory quantities plus three source-defined free pages.");
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("JADE_RUNE_PAGE")] = @"[{""itemId"":1001,""quantity"":27}]";
            preview = OpenStorePreview(api, service);
            Require(preview.StoreCatalog.All(x => !preview.CanBuyStore(x)), "Free pages count toward maximum ownership.");
            var catalogPath = LeagueStoreCatalogSource.CatalogPath("JADE_SHOP");
            var raw = api.StoreBodies[catalogPath];
            api.StoreBodies[catalogPath] = raw.Replace("fee1e5cb-4d1c-4626-a883-4301c3c55cc7", "9b6851d0-b44d-4a82-a1c0-512b5f4f82ec")
                .Replace(",\"maxQuantity\":30", "");
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("JADE_RUNE_QUINTESSENCE")] = @"[{""itemId"":1001}]";
            preview = OpenStorePreview(api, service);
            Require(preview.StoreCatalog.Length == 2 && preview.StoreCatalog.All(x => x.StorePlan.Lines[0].OwnedLimit == 3 &&
                x.StorePlan.Lines[0].CountBefore == 1), "Source-default quintessence cap and missing quantity fallback are preserved.");
            Require(LeagueStoreCatalogSource.ParseQuantityInventory(Bytes("[{\"itemId\":1001,\"quantity\":-1}]")) == null,
                "Malformed inventory quantity must not become free capacity.");
        }

        private static LootFixture JadeEntitlementFixture()
        {
            var api = StorePurchaseFixture();
            var mythic = LeagueStoreCatalogSource.CatalogPath("MYTHIC_SHOP");
            api.StoreBodies[LeagueStoreCatalogSource.CatalogPath("JADE_SHOP")] = api.StoreBodies[mythic];
            api.StoreBodies[mythic] = "[]";
            return api;
        }

        private static void ValidateJadeEntitlementPurchase()
        {
            var api = JadeEntitlementFixture();
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var path = LeagueStoreCatalogSource.CatalogPath("JADE_SHOP");
            var raw = api.StoreBodies[path].Replace(",\"endTime\":\"2099-01-01T00:00:00Z\"", "");
            api.StoreBodies[path] = raw;
            var preview = OpenStorePreview(api, service);
            Require(preview.StoreCatalog.Length == 2 && preview.StoreCatalog.All(x => preview.CanBuyStore(x)),
                "Active untagged Jade entitlements with no configured expiry have explicit wallet quotes.");
            var rp = preview.StoreCatalog.Single(x => x.StorePlan.Price.Key == "rp_option");
            api.StoreBodies[path] = raw.Replace("\"catalogEntries\":", "\"displayMetadata\":{\"rowMetadata\":{\"entry_a\":{\"tags\":[\"sku:fixture\"]}}},\"catalogEntries\":");
            var result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, rp, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.StorePurchaseWrites == 0 &&
                result.Rewards.StoreCatalog.All(x => !result.Rewards.CanBuyStore(x)), "A newly tagged SKU cannot use the stale wallet quote.");
            api.StoreBodies[path] = raw.Replace("\"catalogEntries\":", "\"displayMetadata\":{\"slotMetadata\":[{\"rowMetadata\":{\"entry_a\":{\"tags\":[\"sku:fixture\"]}}}]},\"catalogEntries\":");
            var catalog = service.ApplyAsync(api.Snapshot(), LeagueLootAction.StoreCatalog, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(catalog.StoreCatalog.Where(x => x.StoreOffer != null).All(x => !catalog.CanPreviewStore(x) && x.StoreOffer.HasSku),
                "Slot row SKU tags use the same non-wallet routing.");
            api.StoreBodies[path] = raw.Replace("\"catalogEntries\":", "\"displayMetadata\":{\"rowMetadata\":{\"entry_a\":{\"tags\":[\"chase:fixture\"]}}},\"catalogEntries\":");
            catalog = service.ApplyAsync(api.Snapshot(), LeagueLootAction.StoreCatalog, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(catalog.StoreCatalog.Where(x => x.StoreOffer != null).All(x => !catalog.CanPreviewStore(x) && x.StoreOffer.HasChaseTag),
                "Special choice rewards do not become ordinary wallet items.");
            api.StoreBodies[path] = raw.Replace("\"prerequisites\":[]", "\"prerequisites\":[{\"status\":\"NOT_SATISFIED\"}]");
            catalog = service.ApplyAsync(api.Snapshot(), LeagueLootAction.StoreCatalog, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(catalog.StoreCatalog.Where(x => x.StoreOffer != null).All(x => !catalog.CanPreviewStore(x)),
                "Unresolved server prerequisite stays unavailable.");
            api.StoreBodies[path] = raw;
            preview = OpenStorePreview(api, service);
            rp = preview.StoreCatalog.Single(x => x.StorePlan.Price.Key == "rp_option");
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, rp, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "store-purchased" && api.StorePurchaseWrites == 1 && !result.Rewards.SpendingBlocked,
                "Ordinary Jade purchase shares the existing receipt and inventory reconciliation.");

            api = StorePrerequisiteFixture();
            service = new LeagueLootActionService(api, api, () => api.Owner);
            raw = api.StoreBodies[LeagueStoreCatalogSource.CatalogPath("MYTHIC_SHOP")];
            api.StoreBodies[LeagueStoreCatalogSource.CatalogPath("MYTHIC_SHOP")] = "[]";
            api.StoreBodies[path] = raw.Replace("[{\"catalogEntryId\":\"skin_entry\"},{\"catalogEntryId\":\"champ_entry\"}]", "[]");
            api.StoreBodies[LeagueStoreCatalogSource.GameDataPath("chroma_a")] = @"{""gipName"":""Jade Chroma"",""id"":60103002,""parentSkinId"":60103001}";
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("CHAMPION")] = @"[{""ownershipType"":""OWNED"",""uuid"":""classic_champion"",""itemId"":103}]";
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("CHAMPION_SKIN")] = @"[{""ownershipType"":""OWNED"",""uuid"":""jade_skin"",""itemId"":60103001}]";
            preview = OpenStorePreview(api, service);
            Require(preview.StoreCatalog.Length == 1 && preview.CanBuyStore(preview.StoreCatalog[0]),
                "Jade skin champion ownership accepts the exact 60000 source offset and still requires the parent skin.");
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("CHAMPION")] = @"[{""ownershipType"":""OWNED"",""uuid"":""wrong_champion"",""itemId"":104}]";
            preview = OpenStorePreview(api, service);
            Require(preview.StoreCatalog.All(x => !preview.CanBuyStore(x)), "The offset does not authorize an unrelated champion.");

            var extra = new[] { "f559e052-8ce5-4b09-baa8-dc36b296842b", "2a858302-542f-454c-8bfc-5dbddbc7ff8b",
                "87753db8-162d-4238-9299-ff35aae4b790", "a093c683-eb2d-499c-a381-3ae50ddfe3c0" };
            foreach (var type in extra)
            {
                var body = JadeEntitlementFixture().StoreBodies[path].Replace("bb69c4a5-35a6-423c-a61a-a1eb4ca1aae7", type);
                Require(LeagueStoreCatalogSource.CanPreview(LeagueStoreCatalogSource.ParseCatalog(Bytes(body), "JADE_SHOP").Single()) &&
                    LeagueStoreCatalogSource.CanPreview(LeagueStoreCatalogSource.ParseCatalog(Bytes(body), "MYTHIC_SHOP").Single()),
                    "Source-defined ordinary title, finisher, portrait and banner use entitlement checkout.");
            }
        }

        private static LootFixture MythicGrantFixture(bool loot)
        {
            var api = StorePurchaseFixture();
            var fulfillment = loot ? @"{""target"":""LOOT_LOOT_SERVER"",""payload"":{""lootName"":""MATERIAL_fixture""},""delta"":5}" :
                @"{""currencyId"":""currency_fixture"",""delta"":5}";
            api.StoreBodies[LeagueStoreCatalogSource.CatalogPath("MYTHIC_SHOP")] =
                @"[{""id"":""store_a"",""catalogEntries"":[{""id"":""grant_entry"",""displayMetadata"":{""shoppefront"":{""multiPurchase"":{""enabled"":true,""maxQuantity"":4}}},""purchaseUnits"":[{""fulfillment"":" +
                fulfillment + @",""paymentOptions"":[{""key"":""rp_grant"",""payments"":[{""name"":""RP"",""finalDelta"":40}]}]}],""purchaseLimits"":[{""ruleId"":""rule_a""}],""prerequisites"":[]}]}]";
            api.StoreBodies[LeagueStoreCatalogSource.CurrencyDataPath] =
                @"[{""capCurrencyId"":""currency_fixture"",""lolCurrencyId"":""fixture_currency"",""title"":""Fixture Currency""}]";
            api.StoreBodies[LeagueStoreCatalogSource.WalletPath("fixture_currency")] = @"{""fixture_currency"":10}";
            api.StoreBodies[LeagueStoreCatalogSource.VelocityPath] = @"{""rule_a"":{""availableTokens"":3}}";
            api.InventoryOverride = GrantLootInventory(10);
            api.StoreDelayedOwnership = true;
            return api;
        }

        private static string GrantLootInventory(int count, string id = "MATERIAL_fixture")
        {
            return "[{\"lootId\":\"" + id + "\",\"lootName\":\"MATERIAL_fixture\",\"localizedName\":\"Fixture Material\",\"type\":\"MATERIAL\",\"count\":" +
                count + ",\"redeemableStatus\":\"NOT_REDEEMABLE\",\"isNew\":false}]";
        }

        private static void ValidateMythicGrantPurchase()
        {
            foreach (var loot in new[] { false, true })
            {
                var api = MythicGrantFixture(loot);
                var service = new LeagueLootActionService(api, api, () => api.Owner);
                var preview = OpenStorePreview(api, service);
                Require(preview.StoreCatalog.Length == 3 && preview.StoreCatalog.All(x => preview.CanBuyStore(x)),
                    "Grant package counts are capped by available velocity.");
                var selected = preview.StoreCatalog.Single(x => x.StorePlan.Lines[0].Quantity == 2);
                Require(selected.StorePlan.Lines[0].GrantAmount == 10 && selected.StorePlan.Lines[0].TotalCost == 80 &&
                    selected.StorePlan.Lines[0].GrantBefore == 10 && selected.StorePlan.Label.Contains("2 份") &&
                    LeagueStoreCatalogSource.TryBuildRequest(selected.StorePlan, out var body) && body.Contains("\"quantity\":10"),
                    "Two packages of five grant units cost twice the unit price and send ten grant units.");
                var path = LeagueStoreCatalogSource.CatalogPath("MYTHIC_SHOP");
                var original = api.StoreBodies[path];
                api.StoreBodies[path] = original.Replace("\"delta\":5", "\"delta\":6");
                var result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, selected, CancellationToken.None).GetAwaiter().GetResult();
                Require(result.State == "stale" && api.StorePurchaseWrites == 0, "Changed grant amount invalidates the quote.");
                api.StoreBodies[path] = original;
                api.StoreBodies[LeagueStoreCatalogSource.WalletPath("RP")] = @"{""RP"":79}";
                result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, selected, CancellationToken.None).GetAwaiter().GetResult();
                Require(result.State == "stale" && api.StorePurchaseWrites == 0, "Package total must be affordable.");
                api.StoreBodies[LeagueStoreCatalogSource.WalletPath("RP")] = @"{""RP"":500}";
                if (loot) api.InventoryOverride = GrantLootInventory(11);
                else api.StoreBodies[LeagueStoreCatalogSource.WalletPath("fixture_currency")] = @"{""fixture_currency"":11}";
                result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, selected, CancellationToken.None).GetAwaiter().GetResult();
                Require(result.State == "stale" && api.StorePurchaseWrites == 0, "Changed destination balance invalidates the quote.");
                if (loot) api.InventoryOverride = GrantLootInventory(10);
                else api.StoreBodies[LeagueStoreCatalogSource.WalletPath("fixture_currency")] = @"{""fixture_currency"":10}";
                result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, selected, CancellationToken.None).GetAwaiter().GetResult();
                Require(result.State == "store-purchased-pending" && result.Rewards.SpendingBlocked && api.StorePurchaseWrites == 1,
                    "Successful receipt does not prove delivery.");
                api.StoreBodies[path] = "[]";
                api.StoreBodies.Remove(LeagueStoreCatalogSource.ReceiptPath("receipt_a"));
                if (loot) api.InventoryOverride = GrantLootInventory(19);
                else api.StoreBodies[LeagueStoreCatalogSource.WalletPath("fixture_currency")] = @"{""fixture_currency"":19}";
                result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.StoreCatalog, null, CancellationToken.None).GetAwaiter().GetResult();
                Require(result.State == "store-purchased-pending" && result.Rewards.SpendingBlocked,
                    "Partial arrival does not release the fence even if the original listing disappears.");
                if (loot)
                {
                    api.InventoryOverride = GrantLootInventory(20, "MATERIAL_other");
                    result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.StoreCatalog, null, CancellationToken.None).GetAwaiter().GetResult();
                    Require(result.State == "store-purchased-pending" && result.Rewards.SpendingBlocked, "Different loot identity cannot reconcile a grant.");
                    api.InventoryOverride = GrantLootInventory(20);
                }
                else api.StoreBodies[LeagueStoreCatalogSource.WalletPath("fixture_currency")] = @"{""fixture_currency"":20}";
                result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.StoreCatalog, null, CancellationToken.None).GetAwaiter().GetResult();
                Require(result.State == "store-purchased" && !result.Rewards.SpendingBlocked && api.StorePurchaseWrites == 1,
                    "Full grant amount reconciles without requiring a still-listed offer.");
            }

            var missing = MythicGrantFixture(false);
            var svc = new LeagueLootActionService(missing, missing, () => missing.Owner);
            missing.StoreBodies[LeagueStoreCatalogSource.CurrencyDataPath] = "[]";
            var unavailable = OpenStorePreview(missing, svc);
            Require(unavailable.StoreCatalog.All(x => !unavailable.CanBuyStore(x)), "Unknown currency ID cannot be guessed.");
            missing.StoreBodies[LeagueStoreCatalogSource.CurrencyDataPath] =
                @"[{""capCurrencyId"":""currency_fixture"",""lolCurrencyId"":""RP"",""title"":""RP""}]";
            unavailable = OpenStorePreview(missing, svc);
            Require(unavailable.StoreCatalog.All(x => !unavailable.CanBuyStore(x)), "Same debit and credit wallet remains unsupported.");

            missing = MythicGrantFixture(true);
            svc = new LeagueLootActionService(missing, missing, () => missing.Owner);
            missing.InventoryOverride = "[]";
            unavailable = OpenStorePreview(missing, svc);
            Require(unavailable.StoreCatalog.All(x => !unavailable.CanBuyStore(x)), "Absent loot is not assumed to have zero count.");
            missing.StoreBodies[LeagueRewardsOverviewService.PlayerLootPath + "/MATERIAL_fixture"] = GrantLootInventory(0).Trim('[', ']');
            var zero = OpenStorePreview(missing, svc);
            Require(zero.StoreCatalog.Length == 3 && zero.StoreCatalog.All(x => zero.CanBuyStore(x) &&
                x.StorePlan.Lines[0].GrantBefore == 0), "Verified zero-count definition supports a first acquisition.");
        }

        private static LootFixture SkinBundleFixture()
        {
            var api = StorePurchaseFixture();
            api.StoreBodies[LeagueStoreCatalogSource.CatalogPath("MYTHIC_SHOP")] =
                @"[{""id"":""store_a"",""catalogEntries"":[{""id"":""bundle_entry"",""displayMetadata"":{""shoppefront"":{""bundleType"":""SKIN_WITH_BORDER_ICON""}},""purchaseUnits"":[{""fulfillment"":{""itemTypeId"":""d620ae7b-cf87-496c-96c5-893c99dc2791"",""itemId"":""skin_a"",""delta"":1},""paymentOptions"":[{""key"":""bundle_rp"",""payments"":[{""name"":""RP"",""finalDelta"":300}]}]},{""fulfillment"":{""itemTypeId"":""bb69c4a5-35a6-423c-a61a-a1eb4ca1aae7"",""itemId"":""icon_a"",""delta"":1},""paymentOptions"":[]}],""purchaseLimits"":[{""ruleId"":""rule_a""}],""prerequisites"":[]}]}]";
            api.StoreBodies[LeagueStoreCatalogSource.GameDataPath("skin_a")] = @"{""gipName"":""Fixture Skin"",""id"":103001}";
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("CHAMPION")] = @"[{""ownershipType"":""OWNED"",""uuid"":""champ_a"",""itemId"":103}]";
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("CHAMPION_SKIN")] = "[]";
            api.StoreDelayedOwnership = true;
            return api;
        }

        private static void ValidateSkinBundlePurchase()
        {
            var api = SkinBundleFixture();
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var preview = OpenStorePreview(api, service);
            var paid = preview.StoreCatalog.Single();
            Require(preview.CanBuyStore(paid) && paid.StorePlan.Lines.Length == 1 &&
                paid.StorePlan.Lines[0].TotalCost == 300 && paid.Reward.Contains("Fixture Skin") &&
                paid.Reward.Contains("Fixture Icon"), "The bundle is quoted as one catalog purchase with both entitlement names.");
            var skinPath = LeagueStoreCatalogSource.InventoryPath("CHAMPION_SKIN");
            var iconPath = LeagueStoreCatalogSource.InventoryPath("SUMMONER_ICON");
            api.StoreBodies[skinPath] = @"[{""ownershipType"":""OWNED"",""uuid"":""skin_a"",""itemId"":103001}]";
            var result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, paid, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.StorePurchaseWrites == 0, "Acquiring the primary skin invalidates the paid quote.");
            api.StoreBodies[LeagueStoreCatalogSource.WalletPath("RP")] = @"{""RP"":0}";
            preview = OpenStorePreview(api, service);
            var free = preview.StoreCatalog.Single();
            Require(preview.CanBuyStore(free) && free.StorePlan.Lines[0].TotalCost == 0 &&
                free.StorePlan.Price.Cost == 300 && free.StorePlan.Label == "0 点券" &&
                LeagueStoreCatalogSource.TryBuildRequest(free.StorePlan, out var body) &&
                body == "{\"purchaseItems\":[{\"catalogEntryId\":\"bundle_entry\",\"paymentOptions\":[\"bundle_rp\"],\"quantity\":1,\"storeId\":\"store_a\"}],\"purchaseTimeOut\":10000}",
                "Source-defined owned-skin price adjustment retains the original payment key and catalog ID.");
            api.StoreBodies[iconPath] = @"[{""ownershipType"":""OWNED"",""uuid"":""icon_a""}]";
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, free, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.StorePurchaseWrites == 0, "Fully owned bundles cannot be purchased again.");
            api.StoreBodies[iconPath] = "[]";
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, free, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "store-purchased-pending" && result.Rewards.SpendingBlocked && api.StorePurchaseWrites == 1,
                "A skin alone does not reconcile a multi-entitlement receipt.");
            api.StoreBodies[LeagueStoreCatalogSource.CatalogPath("MYTHIC_SHOP")] = "[]";
            api.StoreBodies[iconPath] = @"[{""ownershipType"":""OWNED"",""uuid"":""icon_a""}]";
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.StoreCatalog, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "store-purchased" && !result.Rewards.SpendingBlocked && api.StorePurchaseWrites == 1,
                "All bundle components are reconciled even when the catalog entry disappears.");

            api = SkinBundleFixture();
            service = new LeagueLootActionService(api, api, () => api.Owner);
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("CHAMPION")] = "[]";
            preview = OpenStorePreview(api, service);
            Require(preview.StoreCatalog.All(x => !preview.CanBuyStore(x)), "An unowned skin still requires the exact champion.");
            var path = LeagueStoreCatalogSource.CatalogPath("MYTHIC_SHOP");
            var raw = api.StoreBodies[path];
            foreach (var malformed in new[] {
                raw.Replace("SKIN_WITH_BORDER_ICON", "UNKNOWN_BUNDLE"),
                raw.Replace("\"paymentOptions\":[]", "\"paymentOptions\":[{\"key\":\"extra\",\"payments\":[{\"name\":\"RP\",\"finalDelta\":1}]}]"),
                raw.Replace("\"itemId\":\"icon_a\"", "\"itemId\":\"skin_a\"")
            })
            {
                var offer = LeagueStoreCatalogSource.ParseCatalog(Bytes(malformed), "MYTHIC_SHOP").Single();
                Require(!LeagueStoreCatalogSource.CanPreview(offer), "Unknown bundle, ambiguous secondary charge or duplicate member stays unavailable.");
            }
            Require(!LeagueStoreCatalogSource.CanPreview(LeagueStoreCatalogSource.ParseCatalog(Bytes(raw), "JADE_SHOP").Single()),
                "Jade multi-unit purchase uses the separate modal contract.");
        }

        private static LootFixture JadeBundleFixture()
        {
            var api = SkinBundleFixture();
            var mythic = LeagueStoreCatalogSource.CatalogPath("MYTHIC_SHOP");
            var jade = LeagueStoreCatalogSource.CatalogPath("JADE_SHOP");
            api.StoreBodies[jade] = api.StoreBodies[mythic]
                .Replace("\"paymentOptions\":[]", "\"paymentOptions\":[{\"key\":\"icon_rp\",\"payments\":[{\"name\":\"RP\",\"finalDelta\":80}]}]")
                .Replace("\"bundle_entry\"", "\"jade_bundle_entry\"");
            api.StoreBodies[mythic] = "[]";
            return api;
        }

        private static void ValidateJadeBundlePurchase()
        {
            var api = JadeBundleFixture();
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var path = LeagueStoreCatalogSource.CatalogPath("JADE_SHOP");
            var skinPath = LeagueStoreCatalogSource.InventoryPath("CHAMPION_SKIN");
            var iconPath = LeagueStoreCatalogSource.InventoryPath("SUMMONER_ICON");
            var raw = api.StoreBodies[path];
            var preview = OpenStorePreview(api, service);
            var paid = preview.StoreCatalog.Single();
            Require(preview.CanBuyStore(paid) && paid.StorePlan.Lines.Length == 1 &&
                paid.StorePlan.Lines[0].TotalCost == 380 &&
                paid.StorePlan.Label == "380 点券 · 同意不可退款" &&
                paid.Reward.Contains("Fixture Skin") && paid.Reward.Contains("Fixture Icon"),
                "Jade uses the sum of component prices, not the Mythic primary price.");
            api.StoreBodies[skinPath] = @"[{""ownershipType"":""OWNED"",""uuid"":""skin_a"",""itemId"":103001}]";
            var result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, paid, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.StorePurchaseWrites == 0, "Ownership changes invalidate the full-price quote.");
            preview = OpenStorePreview(api, service);
            var discounted = preview.StoreCatalog.Single();
            Require(preview.CanBuyStore(discounted) && discounted.StorePlan.Lines[0].TotalCost == 80 &&
                discounted.StorePlan.Label == "80 点券 · 同意不可退款" &&
                LeagueStoreCatalogSource.TryBuildRequest(discounted.StorePlan, out var body) &&
                body == "{\"purchaseItems\":[{\"catalogEntryId\":\"jade_bundle_entry\",\"paymentOptions\":[\"bundle_rp\"],\"quantity\":1,\"storeId\":\"store_a\"}],\"purchaseTimeOut\":10000}",
                "Source-defined Jade credit keeps the root payment key and quantity one.");
            api.StoreBodies[path] = raw.Replace("\"finalDelta\":80", "\"finalDelta\":81");
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, discounted, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.StorePurchaseWrites == 0, "A secondary price change invalidates the root quote.");
            api.StoreBodies[path] = raw;
            api.StoreBodies[LeagueStoreCatalogSource.WalletPath("RP")] = @"{""RP"":79}";
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, discounted, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.StorePurchaseWrites == 0, "Net bundle price must be affordable without opening a top-up.");
            api.StoreBodies[LeagueStoreCatalogSource.WalletPath("RP")] = @"{""RP"":80}";
            result = service.ApplyAsync(preview, LeagueLootAction.StorePurchase, discounted, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "store-purchased-pending" && result.Rewards.SpendingBlocked && api.StorePurchaseWrites == 1,
                "Successful RP receipt still requires delivery of the remaining icon.");
            api.StoreBodies[path] = "[]";
            api.StoreBodies[iconPath] = @"[{""ownershipType"":""OWNED"",""uuid"":""icon_a""}]";
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.StoreCatalog, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "store-purchased" && !result.Rewards.SpendingBlocked && api.StorePurchaseWrites == 1,
                "Full Jade bundle ownership clears the pending fence after removal.");

            api = JadeBundleFixture();
            service = new LeagueLootActionService(api, api, () => api.Owner);
            api.StoreBodies[iconPath] = @"[{""ownershipType"":""OWNED"",""uuid"":""icon_a""}]";
            preview = OpenStorePreview(api, service);
            Require(preview.StoreCatalog.Single().StorePlan.Lines[0].TotalCost == 300,
                "Ownership credit applies to any member, not only the first skin.");
            api.StoreBodies[skinPath] = @"[{""ownershipType"":""OWNED"",""uuid"":""skin_a"",""itemId"":103001}]";
            preview = OpenStorePreview(api, service);
            Require(preview.StoreCatalog.All(x => !preview.CanBuyStore(x)), "Fully owned Jade bundles cannot be purchased again.");

            api = JadeBundleFixture();
            service = new LeagueLootActionService(api, api, () => api.Owner);
            api.StoreBodies[LeagueStoreCatalogSource.InventoryPath("CHAMPION")] = "[]";
            preview = OpenStorePreview(api, service);
            Require(preview.StoreCatalog.All(x => !preview.CanBuyStore(x)), "Unowned skin requires its champion.");
            raw = api.StoreBodies[path];
            foreach (var malformed in new[] {
                raw.Replace("\"name\":\"RP\",\"finalDelta\":80", "\"name\":\"BE\",\"finalDelta\":80"),
                raw.Replace("\"itemId\":\"icon_a\"", "\"itemId\":\"skin_a\""),
                raw.Replace("\"itemId\":\"icon_a\",\"delta\":1", "\"itemId\":\"icon_a\",\"delta\":2"),
                raw.Replace("\"prerequisites\":[]", "\"prerequisites\":[{\"catalogEntryId\":\"missing\"}]")
            })
            {
                var offer = LeagueStoreCatalogSource.ParseCatalog(Bytes(malformed), "JADE_SHOP").Single();
                Require(!LeagueStoreCatalogSource.CanPreview(offer), "Mixed payment, repeated member, stack or unresolved prerequisite stays unavailable.");
            }
            var tagged = raw.Replace("\"catalogEntries\":", "\"displayMetadata\":{\"rowMetadata\":{\"jade_bundle_entry\":{\"tags\":[\"sku:fixture\"]}}},\"catalogEntries\":");
            var skuOffer = LeagueStoreCatalogSource.ParseCatalog(Bytes(tagged), "JADE_SHOP").Single();
            Require(skuOffer.HasSku && LeagueStoreCatalogSource.JadeBundleOffer(skuOffer),
                "A SKU-tagged bundle may retain the explicit source RP path, not a cash payment.");
        }

        private static void ValidateGenericGrantCatalog()
        {
            var api = ProgressFixture();
            const string extra = @"{""info"":{""id"":""generic_grant"",""rewardGroupId"":""generic_group"",""status"":""PENDING_SELECTION""},""rewardGroup"":{""localizations"":{""title"":""Event reward""},""rewards"":[{""id"":""reward_generic"",""localizations"":{""title"":""Choice""}}]}}";
            api.ProgressGrants = api.ProgressGrants.TrimEnd(']') + "," + extra + "]";
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            var data = result.Rewards;
            var row = data.ProgressRewards.Single(x => x.Name == "Event reward");
            Require(data.GrantCatalogLoaded && data.GrantCatalogCount == 1 && !data.GrantCatalogLimited &&
                data.ProgressRewards.Length == 5 && data.CanClaimProgress(data.ProgressRewards[0]) &&
                !data.CanClaimProgress(row) && row.Reward == "Choice" && api.Writes == 0,
                "A generic pending grant is visible but cannot bypass track selection rules.");
            result = service.ApplyAsync(data, LeagueLootAction.ProgressClaim, row, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Do not submit a generic grant through the bulk track writer.");
            api.ProgressConfig = "{}";
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "progress-rewards" && result.Rewards.GrantCatalogCount == 6 &&
                result.Rewards.ProgressRewards.All(x => !result.Rewards.CanClaimProgress(x)) && api.Writes == 0,
                "Independent generic grant catalog remains visible without static track configuration.");
            var grants = LeagueProgressRewardSource.ParseGrants(Bytes(api.ProgressGrants));
            var limited = LeagueProgressRewardSource.BuildGrantCatalog(grants, new HashSet<string>(), new HashSet<string>(), 1, out var total);
            Require(total == 6 && limited.Length == 1, "Bound the displayed grant rows without losing the actual count.");
        }

        private static void ValidateGenericGrantPaging()
        {
            var api = GenericChoiceFixture();
            var original = api.ProgressGrants;
            var filler = Enumerable.Range(0, 500).Select(i => new { info = new { id = "filler_" + i.ToString("D4"),
                rewardGroupId = "other_" + i.ToString("D4"), status = LeagueProgressRewardSource.Pending },
                rewardGroup = new { localizations = new { title = "A filler " + i.ToString("D4") }, rewards = new[] { new { id = "filler_reward" } } } });
            var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
            var largeCatalog = original.TrimEnd(']') + "," + serializer.Serialize(filler.ToArray()).TrimStart('[');
            api.ProgressGrants = largeCatalog;
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var data = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.GrantCatalogCount == 501 && data.GrantPage == 1 && data.GrantPageCount == 2 && data.ProgressRewards.Length == 500 &&
                !data.CanPageGrants(-1) && data.CanPageGrants(1) && data.ProgressRewards.All(x => x.GenericChoice == null) &&
                data.CanClaimProgress(data.ProgressRewards[0]), "First page retains track actions and bounded generic rows.");
            var result = service.ApplyAsync(data, LeagueLootAction.GrantPagePrevious, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale", "Cannot page before the first grant page.");
            data = service.ApplyAsync(data, LeagueLootAction.GrantPageNext, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            var row = data.ProgressRewards.Single(x => x.GenericChoice != null);
            var choices = new Dictionary<int, int> { { 1, 1 }, { 3, 1 } };
            Require(data.GrantPage == 2 && data.ProgressRewards.Length == 9 && data.CanPageGrants(-1) && !data.CanPageGrants(1) &&
                data.CanClaimGeneric(row, choices) && data.CanClaimProgress(data.ProgressRewards[0]) && api.ProgressRegistrations == 4 && api.Writes == 0,
                "Late grant is selectable without registering tracks again or bypassing track authority.");
            for (var i = 0; i < 10; i++) api.ProgressGrants = api.ProgressGrants.Replace("A filler " + i.ToString("D4"), "Z filler " + i.ToString("D4"));
            result = service.ApplyAsync(data, LeagueLootAction.GenericGrantClaim, row, CancellationToken.None, materialSelection: choices).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Rewards.GrantPage == 2 && api.Writes == 0,
                "If the selected row moves off the current page, its old ordinal cannot write another grant.");
            api.ProgressGrants = largeCatalog;
            api.Apply = false; api.WriteStatus = 403;
            result = service.ApplyAsync(data, LeagueLootAction.GenericGrantClaim, row, CancellationToken.None, materialSelection: choices).GetAwaiter().GetResult();
            Require(result.State == "rejected" && result.Rewards.GrantPage == 2 && result.Rewards.ProgressRewards.Any(x => x.GenericChoice != null) && api.Writes == 1,
                "Confirmed late-page rejection restores its current page and selection.");
            api.Apply = true; api.WriteStatus = 200;
            result = service.ApplyAsync(result.Rewards, LeagueLootAction.GenericGrantClaim, result.Rewards.ProgressRewards.Single(x => x.GenericChoice != null),
                CancellationToken.None, materialSelection: choices).GetAwaiter().GetResult();
            Require(result.State == "grant-fulfilled" && result.Rewards.GrantPage == 1 && result.Rewards.ProgressRewards.Any(x => x.Category == "奖励结果") && api.Writes == 2,
                "Claim from a later page uses the exact grant identity and returns its visible result on page one.");
            var fulfilledPage = result.Rewards;
            api.ProgressGrants = null;
            data = service.ApplyAsync(fulfilledPage, LeagueLootAction.GrantPageNext, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(!data.GrantCatalogLoaded && data.GrantCatalogLimited && !data.CanPageGrants(1) &&
                data.ProgressRewards.Any(x => x.Category == "奖励结果") && data.DetailSummary.Contains("奖励目录不可用"),
                "Unavailable grant catalog retains observed result but never reports empty or usable pages.");
            api.ProgressGrants = original;
            data = service.ApplyAsync(fulfilledPage, LeagueLootAction.GrantPageNext, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.GrantPage == 1 && data.GrantPageCount == 1 && !data.CanPageGrants(1) && data.ProgressRewards.All(x => x.GenericChoice == null),
                "Shrink clamps to current page and settled grant remains fenced.");
            api.ProgressGrants = largeCatalog;
            data = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            api.ChangeAccountOnProgressGrants = true;
            result = service.ApplyAsync(data, LeagueLootAction.GrantPageNext, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Rewards == null && api.Writes == 2, "A page request cannot publish a different account.");
        }

        private static void ValidateGenericGrantDetails()
        {
            var api = GenericChoiceFixture();
            api.ProgressGroups = api.ProgressGroups.Replace("\"SELECTION\"", "\"RANDOM\"")
                .Replace("\"childRewardGroupIds\":[]", "\"childRewardGroupIds\":[\"nested\"]");
            api.ProgressGrants = api.ProgressGrants.Replace("\"SELECTION\"", "\"RANDOM\"")
                .Replace("\"childRewardGroupIds\":[]", "\"childRewardGroupIds\":[\"nested\"]");
            const string child = @"{""id"":""nested"",""active"":true,""rewardStrategy"":""ALL"",""childRewardGroupIds"":[],""localizations"":{""title"":""Nested group""},""rewards"":[{""id"":""child_reward"",""quantity"":4,""localizations"":{""title"":""Child item""}}]}";
            var originalGroups = api.ProgressGroups;
            api.ProgressGroups = originalGroups.TrimEnd(']') + "," + child + "]";
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var data = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            var row = data.ProgressRewards.Single(x => x.GrantInspectId == "generic_grant");
            Require(data.CanInspectGeneric(row) && !data.CanChooseGeneric(row), "A nested random group has a real detail entry but no inferred selection authority.");
            var result = service.ApplyAsync(data, LeagueLootAction.GenericGrantDetails, row, CancellationToken.None).GetAwaiter().GetResult();
            var details = result.Rewards;
            Require(result.State == "grant-details" && details.GrantDetailsLoaded && details.GrantDetailReturnPage == 1 &&
                details.ProgressRewards.Length == 6 && details.ProgressRewards[0].Status.Contains("随机奖励") &&
                details.ProgressRewards.Any(x => x.Name == "Nested group" && x.Progress.Contains("非发放确认")) &&
                details.ProgressRewards.Any(x => x.Name == "Child item" && x.Count == 4) &&
                details.ProgressRewards.All(x => !details.CanInspectGeneric(x) && !details.CanChooseGeneric(x) && !details.CanClaimProgress(x)),
                "Show actual root and independent child definitions with quantities, never claim ownership or write authority.");
            data = service.ApplyAsync(details, LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.GrantDetailReturnPage == 0 && data.ProgressRewards.Any(data.CanInspectGeneric) && api.ProgressRegistrations == 4 && api.Writes == 0,
                "Returning to the original catalog is read-only and does not register the tracks again.");
            row = data.ProgressRewards.Single(x => x.GrantInspectId == "generic_grant");
            api.ProgressGroups = originalGroups;
            result = service.ApplyAsync(data, LeagueLootAction.GenericGrantDetails, row, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "grant-details-partial" && result.Rewards.ProgressRewards.Any(x => x.Status == "子组定义不可用"),
                "Missing child definitions remain explicitly unknown.");
            api.ProgressGroups = originalGroups.TrimEnd(']') + "," + child.Replace("\"childRewardGroupIds\":[]", "\"childRewardGroupIds\":[\"generic_group\"]") + "]";
            result = service.ApplyAsync(data, LeagueLootAction.GenericGrantDetails, row, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "grant-details-partial" && result.Rewards.ProgressRewards.Any(x => x.Status == "子组引用循环"), "Cycle detection terminates traversal.");
            api.ProgressGroups = originalGroups.Replace("\"childRewardGroupIds\":[\"nested\"]", "\"childRewardGroupIds\":[\"different\"]");
            result = service.ApplyAsync(data, LeagueLootAction.GenericGrantDetails, row, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "grant-details-partial" && result.Rewards.ProgressRewards.Any(x => x.Status == "奖励与目录定义不一致"),
                "Conflicting root child IDs cannot be presented as matching definitions.");
            var originalGrants = api.ProgressGrants;
            api.ProgressGrants = originalGrants.Replace("\"rewardGroupId\":\"generic_group\"", "\"rewardGroupId\":\"different_group\"");
            result = service.ApplyAsync(data, LeagueLootAction.GenericGrantDetails, row, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Rewards.GrantDetailReturnPage == 0 && api.Writes == 0, "Changed grant group cannot open the old selected detail.");
            api.ProgressGrants = originalGrants.Replace(",\"childRewardGroupIds\":[\"nested\"]", "");
            api.ProgressGroups = originalGroups.TrimEnd(']') + "," + child + "]";
            result = service.ApplyAsync(data, LeagueLootAction.GenericGrantDetails, row, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "grant-details" && result.Rewards.ProgressRewards[0].Progress.Contains("子组来自目录"),
                "A directory-only child link is distinctly labeled, never inferred as a granted item.");
            api.ProgressGrants = originalGrants;
            api.ProgressGroups = originalGroups.TrimEnd(']') + "," + child.Replace("\"quantity\":4,", "") + "]";
            result = service.ApplyAsync(data, LeagueLootAction.GenericGrantDetails, row, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "grant-details-partial" && result.Rewards.ProgressRewards.Any(x => x.Name == "Child item" && !x.Count.HasValue),
                "Missing quantity remains unknown rather than zero or a granted amount.");
            api.ProgressGroups = originalGroups.TrimEnd(']') + "," + child + "]";
            api.ChangeAccountOnProgressGrants = true;
            result = service.ApplyAsync(data, LeagueLootAction.GenericGrantDetails, row, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Rewards == null && api.Writes == 0, "Selected detail cannot publish another account.");

            var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
            var children = Enumerable.Range(0, 4).Select(i => "large_" + i).ToArray();
            var many = children.Select(id => new { id, active = true, rewardStrategy = "ALL", childRewardGroupIds = Array.Empty<string>(),
                rewards = Enumerable.Range(0, 128).Select(i => new { id = "reward_" + i, quantity = 1, itemType = "MATERIAL", itemId = i.ToString() }).ToArray() }).ToArray();
            var childIds = serializer.Serialize(children);
            var largeGrants = originalGrants.Replace("[\"nested\"]", childIds);
            var largeGroups = originalGroups.Replace("[\"nested\"]", childIds).TrimEnd(']') + "," + serializer.Serialize(many).TrimStart('[');
            var bounded = LeagueProgressRewardSource.InspectGrant(Bytes(largeGrants), Bytes(largeGroups), "generic_grant", "generic_group", out var limited);
            Require(limited && bounded.Length == 500, "Nested traversal stops at the presentation budget and discloses omitted rows.");
            var sharedChild = child.Replace("\"id\":\"nested\"", "\"id\":\"shared\"");
            var sharedIds = "[\"nested\",\"shared\"]";
            var sharedGrants = originalGrants.Replace("[\"nested\"]", sharedIds);
            var sharedGroups = originalGroups.Replace("[\"nested\"]", sharedIds).TrimEnd(']') + "," +
                child.Replace("\"childRewardGroupIds\":[]", "\"childRewardGroupIds\":[\"shared\"]") + "," + sharedChild + "]";
            var shared = LeagueProgressRewardSource.InspectGrant(Bytes(sharedGrants), Bytes(sharedGroups), "generic_grant", "generic_group", out limited);
            Require(!limited && shared.Count(x => x.Status == "重复引用，内容已展示") == 1 && shared.Count(x => x.Name == "Child item") == 2,
                "Shared descendants are displayed once per group, not mistaken for a cycle or counted twice.");
        }

        private static LootFixture GenericChoiceFixture()
        {
            var api = ProgressFixture();
            const string group = @"{""id"":""generic_group"",""active"":true,""rewardStrategy"":""SELECTION"",""childRewardGroupIds"":[],""selectionStrategyConfig"":{""minSelectionsAllowed"":2,""maxSelectionsAllowed"":2},""localizations"":{""title"":""Event choice""},""rewards"":[{""id"":""reward_x"",""quantity"":1,""localizations"":{""title"":""First""}},{""id"":""reward_y"",""quantity"":2,""localizations"":{""title"":""Second""}},{""id"":""reward_z"",""quantity"":3,""localizations"":{""title"":""Third""}}]}";
            api.ProgressGroups = api.ProgressGroups.TrimEnd(']') + "," + group + "]";
            api.ProgressGrants = api.ProgressGrants.TrimEnd(']') + @",{""info"":{""id"":""generic_grant"",""rewardGroupId"":""generic_group"",""status"":""PENDING_SELECTION"",""selectedIds"":[]},""rewardGroup"":" + group + "}]";
            return api;
        }

        private static LootFixture AllGrantFixture()
        {
            var api = GenericChoiceFixture();
            api.ProgressGroups = api.ProgressGroups.Replace("\"SELECTION\"", "\"ALL\"")
                .Replace(",\"selectionStrategyConfig\":{\"minSelectionsAllowed\":2,\"maxSelectionsAllowed\":2}", "");
            api.ProgressGrants = api.ProgressGrants.Replace("\"SELECTION\"", "\"ALL\"")
                .Replace(",\"selectionStrategyConfig\":{\"minSelectionsAllowed\":2,\"maxSelectionsAllowed\":2}", "");
            api.ExpectedGenericChoices = new[] { "reward_x", "reward_y", "reward_z" };
            return api;
        }

        private static void ValidateAllGrant()
        {
            var api = AllGrantFixture();
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            var row = expected.ProgressRewards.Single(x => x.GenericChoice != null);
            var all = new Dictionary<int, int> { { 1, 1 }, { 2, 1 }, { 3, 1 } };
            Require(row.GenericChoice.AllRewards && row.GenericChoice.Minimum == 3 && row.GenericChoice.Maximum == 3 &&
                expected.CanClaimGeneric(row, all) && !expected.CanClaimGeneric(row, new Dictionary<int, int> { { 1, 1 }, { 3, 1 } }) &&
                !expected.CanClaimProgress(row) && api.Writes == 0, "ALL has one complete explicit intent; no partial or track-bypass submission.");
            var definition = api.ProgressGroups;
            api.ProgressGroups = definition.Replace("\"ALL\"", "\"RANDOM\"");
            var result = service.ApplyAsync(expected, LeagueLootAction.GenericGrantClaim, row, CancellationToken.None, materialSelection: all).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Changed strategy cannot authorize an old all-reward intent.");
            api.ProgressGroups = definition.Replace("\"childRewardGroupIds\":[]", "\"childRewardGroupIds\":[\"nested\"]");
            result = service.ApplyAsync(expected, LeagueLootAction.GenericGrantClaim, row, CancellationToken.None, materialSelection: all).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Nested rewards do not inherit flat ALL authorization.");
            api.ProgressGroups = definition.Replace("\"childRewardGroupIds\":[]", "\"childRewardGroupIds\":[],\"selectionStrategyConfig\":{\"minSelectionsAllowed\":1,\"maxSelectionsAllowed\":3}");
            result = service.ApplyAsync(expected, LeagueLootAction.GenericGrantClaim, row, CancellationToken.None, materialSelection: all).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Contradictory bounds are not an ALL contract.");
            api.ProgressGroups = definition;
            result = service.ApplyAsync(expected, LeagueLootAction.GenericGrantClaim, row, CancellationToken.None, materialSelection: all).GetAwaiter().GetResult();
            Require(result.State == "grant-fulfilled" && api.Writes == 1 && api.LastGenericChoices.SequenceEqual(api.ExpectedGenericChoices) &&
                result.Rewards.ProgressRewards.Single(x => x.Category == "奖励结果").Reward == "First ×1 · Second ×2 · Third ×3",
                "ALL uses the existing exact single grant request, terminal observation and follow-up display.");
            result = service.ApplyAsync(expected, LeagueLootAction.GenericGrantClaim, row, CancellationToken.None, materialSelection: all).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "No replay of a fulfilled ALL grant.");
            api = AllGrantFixture(); api.GenericWrongSelection = true;
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.GenericGrantClaim, expected.ProgressRewards.Single(x => x.GenericChoice != null),
                CancellationToken.None, materialSelection: all).GetAwaiter().GetResult();
            Require(result.State == "grant-unverified" && api.Writes == 1 && result.Rewards.ProgressRewards.All(x => x.GenericChoice == null),
                "Incomplete selected IDs cannot confirm ALL fulfillment.");

            api = AllGrantFixture();
            api.ProgressGroups = api.ProgressGroups.Replace("\"id\":\"reward_x\"", "\"id\":\"reward_x\",\"itemId\":123");
            api.ProgressGrants = api.ProgressGrants.Replace("\"id\":\"reward_x\"", "\"id\":\"reward_x\",\"itemId\":123");
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            row = expected.ProgressRewards.Single(x => x.GenericChoice != null);
            api.ProgressGroups = api.ProgressGroups.Replace("\"itemId\":123", "\"itemId\":456");
            api.ProgressGrants = api.ProgressGrants.Replace("\"itemId\":123", "\"itemId\":456");
            result = service.ApplyAsync(expected, LeagueLootAction.GenericGrantClaim, row, CancellationToken.None, materialSelection: all).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Numeric item identity change invalidates the original preview even if its label is unchanged.");
            api = AllGrantFixture(); api.Apply = false; api.WriteStatus = 403;
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.GenericGrantClaim, expected.ProgressRewards.Single(x => x.GenericChoice != null),
                CancellationToken.None, materialSelection: all).GetAwaiter().GetResult();
            Require(result.State == "rejected" && api.Writes == 1 && result.Rewards.ProgressRewards.Single(x => x.GenericChoice != null).GenericChoice.AllRewards,
                "A confirmed rejection restores the complete ALL preview.");
            api.ChangeAccountOnWrite = true;
            result = service.ApplyAsync(result.Rewards, LeagueLootAction.GenericGrantClaim, result.Rewards.ProgressRewards.Single(x => x.GenericChoice != null),
                CancellationToken.None, materialSelection: all).GetAwaiter().GetResult();
            Require(result.State == "grant-unverified" && result.Rewards == null && api.Writes == 2,
                "Account transition cannot publish an ALL result.");
        }

        private static void ValidateGenericGrantChoice()
        {
            Require(typeof(ILeagueGenericGrantWriteApi).IsAssignableFrom(typeof(LeagueMatchmakingWriteApiClient)), "Production transport must implement scoped generic reward selection.");
            var api = GenericChoiceFixture();
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            var row = expected.ProgressRewards.Single(x => x.GenericChoice != null);
            var choices = new Dictionary<int, int> { { 1, 1 }, { 3, 1 } };
            Require(expected.CanChooseGeneric(row) && expected.CanClaimGeneric(row, choices) && !expected.CanClaimGeneric(row, new Dictionary<int, int> { { 1, 1 } }) &&
                !expected.CanClaimGeneric(row, new Dictionary<int, int> { { 1, 1 }, { 4, 1 } }) && !expected.CanClaimProgress(row) && api.Writes == 0,
                "Only explicit valid selection ordinals and configured quantity can authorize the separate single grant operation.");
            var selection = row.GenericChoice.Select(choices);
            Require(LeagueMatchmakingWriteApiClient.TryBuildGenericGrantRequest(selection, out var path, out var body) && path == "/lol-rewards/v1/grants/generic_grant/select" &&
                body == @"{""grantId"":""generic_grant"",""rewardGroupId"":""generic_group"",""selections"":[""reward_x"",""reward_z""]}" &&
                !LeagueMatchmakingWriteApiClient.TryBuildGenericGrantRequest(new LeagueProgressSelection { GrantId = "../bad", GroupId = "generic_group", RewardIds = new[] { "reward_x" } }, out path, out body),
                "Single grant uses exact typed path and SelectionRequestDTO, not bulk.");
            var group = api.ProgressGroups; api.ProgressGroups = group.Replace("maxSelectionsAllowed\":2", "maxSelectionsAllowed\":3");
            var result = service.ApplyAsync(expected, LeagueLootAction.GenericGrantClaim, row, CancellationToken.None, materialSelection: choices).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Changed group strategy invalidates stale selection.");
            api.ProgressGroups = group; api.GenericStatus = "PENDING_FULFILLMENT";
            result = service.ApplyAsync(expected, LeagueLootAction.GenericGrantClaim, row, CancellationToken.None, materialSelection: choices).GetAwaiter().GetResult();
            Require(result.State == "grant-submitted" && api.Writes == 1 && api.LastGenericChoices.SequenceEqual(new[] { "reward_x", "reward_z" }) && api.ProgressRegistrations == 4,
                "Observe exact selected IDs and pending fulfillment; do not register again or claim ownership.");
            var followup = result.Rewards.ProgressRewards.Single(x => x.Category == "奖励结果");
            Require(followup.Name == "Event choice" && followup.Status == "奖励发放中" && followup.Reward == "First ×1 · Third ×3" &&
                !result.Rewards.CanChooseGeneric(followup), "The submitted grant stays visible with only the explicitly selected rewards.");
            var submittedGrants = api.ProgressGrants;
            api.ProgressGrants = ProgressFixture().ProgressGrants;
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.ProgressRewards.Single(x => x.Category == "奖励结果").Status == "领取结果待核对",
                "A missing grant remains visible without claiming success or enabling another write.");
            api.ProgressGrants = submittedGrants;
            result = service.ApplyAsync(expected, LeagueLootAction.GenericGrantClaim, row, CancellationToken.None, materialSelection: choices).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "Do not replay consumed selection.");
            api.ProgressGrants = GenericChoiceFixture().ProgressGrants;
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.ProgressRewards.All(x => x.GenericChoice == null), "A transient return to selection after pending fulfillment must not reopen the grant.");
            result = service.ApplyAsync(expected, LeagueLootAction.GenericGrantClaim, row, CancellationToken.None, materialSelection: choices).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "Pending fulfillment retains its duplicate-submission fence.");
            api.ProgressGrants = submittedGrants.Replace("PENDING_FULFILLMENT", "FULFILLED");
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.ProgressRewards.Single(x => x.Category == "奖励结果").Status == "已发放（服务端状态）",
                "Exact terminal fulfillment remains visible in the current account session.");
            api.ProgressGrants = GenericChoiceFixture().ProgressGrants;
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.ProgressRewards.Single(x => x.Category == "奖励结果").Status.Contains("当前状态待核对") &&
                result.Rewards.ProgressRewards.All(x => x.GenericChoice == null), "A terminal grant never reopens from transient stale pending data.");
            api.ProgressGrants = null;
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.ProgressRewards.Single(x => x.Category == "奖励结果").Status.Contains("当前状态待核对"),
                "An unavailable grant resource does not remove previously observed terminal history.");
            api = GenericChoiceFixture(); api.Apply = false; api.WriteStatus = 403;
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.GenericGrantClaim, expected.ProgressRewards.Single(x => x.GenericChoice != null), CancellationToken.None, materialSelection: choices).GetAwaiter().GetResult();
            Require(result.State == "rejected" && result.Rewards.ProgressRewards.Count(x => x.GenericChoice != null) == 1 &&
                result.Rewards.ProgressRewards.All(x => x.Category != "奖励结果"), "A confirmed rejection restores exactly one selectable row, without a false history item.");

            api = GenericChoiceFixture(); api.Apply = false; api.WriteStatus = 403; api.ChangeGroupOnGenericWrite = true;
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            var originalGroups = api.ProgressGroups;
            result = service.ApplyAsync(expected, LeagueLootAction.GenericGrantClaim, expected.ProgressRewards.Single(x => x.GenericChoice != null), CancellationToken.None, materialSelection: choices).GetAwaiter().GetResult();
            Require(result.State == "grant-unverified" && api.Writes == 1 && result.Rewards.ProgressRewards.All(x => x.GenericChoice == null),
                "A rejected grant with a changed independent group definition remains fenced.");
            api.ProgressGroups = originalGroups;
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.ProgressRewards.All(x => x.GenericChoice == null), "A later restored group definition cannot silently reopen the rejected request.");

            api = GenericChoiceFixture(); api.Apply = false; api.WriteStatus = 409;
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            row = expected.ProgressRewards.Single(x => x.GenericChoice != null);
            result = service.ApplyAsync(expected, LeagueLootAction.GenericGrantClaim, row, CancellationToken.None, materialSelection: choices).GetAwaiter().GetResult();
            Require(result.State == "grant-unverified" && api.Writes == 1 && result.Rewards.ProgressRewards.All(x => x.GenericChoice == null), "Uncertain grant shares the pending fence.");
            result = service.ApplyAsync(expected, LeagueLootAction.GenericGrantClaim, row, CancellationToken.None, materialSelection: choices).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "Do not replay an ambiguous grant.");
            api = GenericChoiceFixture(); api.GenericWrongSelection = true;
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.GenericGrantClaim, expected.ProgressRewards.Single(x => x.GenericChoice != null), CancellationToken.None, materialSelection: choices).GetAwaiter().GetResult();
            Require(result.State == "grant-unverified" && api.Writes == 1, "A fulfilled status for different reward IDs is not proof of selected fulfillment.");
            api = GenericChoiceFixture(); api.ProgressConfig = "{}";
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(expected.ProgressRewards.All(x => x.GenericChoice == null) && api.Writes == 0, "Without track discovery, generic selection cannot bypass track eligibility.");
            api = GenericChoiceFixture(); api.ChangeAccountOnWrite = true;
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.GenericGrantClaim, expected.ProgressRewards.Single(x => x.GenericChoice != null), CancellationToken.None, materialSelection: choices).GetAwaiter().GetResult();
            Require(result.State == "grant-unverified" && result.Rewards == null && api.Writes == 1, "Generic reward readback cannot publish another account.");
        }

        private static void ValidateEventRewards()
        {
            const string events = "[{\"eventId\":\"event_a\",\"eventInfo\":{\"eventType\":\"kActivityCenterMilestones\",\"localizedShortName\":\"Activity\",\"startDate\":\"2026-01-01\"}},{\"eventId\":\"event_b\",\"eventInfo\":{\"eventType\":\"kSeasonPass\"}},{\"eventId\":\"unknown\",\"eventInfo\":{\"eventType\":\"Unknown\"}}]";
            Require(typeof(ILeagueEventRewardWriteApi).IsAssignableFrom(typeof(LeagueMatchmakingWriteApiClient)) &&
                LeagueProgressRewardSource.EventRewardPath("event_a", true) == "/lol-event-hub/v1/events/event_a/reward-track/claim-all" &&
                LeagueProgressRewardSource.EventRewardPath("../bad", true) == null &&
                LeagueProgressRewardSource.ParseEvents(Bytes(events)).Length == 2 &&
                LeagueProgressRewardSource.ParseEvents(Bytes(events.Replace("event_b", "event_a"))) == null &&
                LeagueProgressRewardSource.ParseEventRewardCount(Bytes("{\"rewardsCount\":0}")) == 0 &&
                !LeagueProgressRewardSource.ParseEventRewardCount(Bytes("{\"rewardsCount\":-1}")).HasValue &&
                !LeagueProgressRewardSource.ParseEventRewardCount(Bytes("{}")).HasValue,
                "Use only source-discovered event identities, known track types and explicit nonnegative counts.");
            var api = new LootFixture { EventCatalog = events, EventCount = 3 };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.EventRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            var row = expected.ProgressRewards.Single(x => x.EventId == "event_a");
            Require(expected.CanClaimEvent(row) && row.EventRewardCount == 3 && expected.ProgressRewards.Length == 2 &&
                !expected.CanClaimEvent(expected.ProgressRewards[1]) && api.Writes == 0 && api.ProgressRegistrations == 0,
                "Independent activity reward read does not register Kiwi tracks, purchase or claim.");
            api.EventCount = 4;
            var result = service.ApplyAsync(expected, LeagueLootAction.EventClaim, row, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Changed count invalidates the preview.");
            api.EventCount = 3; api.EventCatalog = events.Replace("2026-01-01", "2026-02-01");
            result = service.ApplyAsync(expected, LeagueLootAction.EventClaim, row, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Changed event definition invalidates the preview.");
            api.EventCatalog = events;
            var inventoryReads = api.LootMapReads;
            result = service.ApplyAsync(expected, LeagueLootAction.EventClaim, row, CancellationToken.None).GetAwaiter().GetResult();
            Require(api.LootMapReads == inventoryReads + 1, "Selected event preflight avoids a redundant full inventory read.");
            Require(result.State == "event-claim-observed" && result.Rewards.ProgressRewards.Length == 2 && result.Rewards.ProgressRewards.Single(x => x.EventId == "event_a").EventRewardCount == 0 &&
                !result.Rewards.CanClaimEvent(result.Rewards.ProgressRewards[0]) && api.Writes == 1, "Observe the selected event's zero remaining count, not item ownership.");

            var changed = events.Replace("2026-01-01", "2026-02-01");
            api = new LootFixture { EventCatalog = events, EventCount = 3, EventCatalogAfterCount = changed };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.EventRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(!expected.CanClaimEvent(expected.ProgressRewards[0]) && !expected.ProgressRewards[0].EventRewardCount.HasValue,
                "A count sampled during a changed event definition has no authority.");
            api.EventCatalog = events;
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.EventRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            api.EventCatalogAfterCount = changed;
            result = service.ApplyAsync(expected, LeagueLootAction.EventClaim, expected.ProgressRewards[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Event definition changes during selected count preflight prevent a write.");
            api.EventCatalog = events;
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.EventRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            api.EventCatalogAfterWriteCount = changed;
            result = service.ApplyAsync(expected, LeagueLootAction.EventClaim, expected.ProgressRewards[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "event-claim-unverified" && api.Writes == 1 &&
                !result.Rewards.CanClaimEvent(result.Rewards.ProgressRewards[0]), "A zero sampled during an event change cannot settle the pending claim.");
            api.EventCatalog = events; api.EventCount = 3;
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.EventRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Rewards.CanClaimEvent(result.Rewards.ProgressRewards[0]), "Changed-definition zero cannot release the original event fence.");
            api.EventCount = 0;
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.EventRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.ProgressRewards[0].Status == "暂无待领取奖励", "Matching zero still reconciles the pending claim.");

            api = new LootFixture { EventCatalog = events, EventCount = 3, EventRemainingAfterWrite = 1 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.EventRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.EventClaim, expected.ProgressRewards[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "event-claim-unverified" && result.Detail == "剩余 1 项" && api.Writes == 1 &&
                !result.Rewards.CanClaimEvent(result.Rewards.ProgressRewards[0]), "A partial count change remains fenced.");
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.EventRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Rewards.CanClaimEvent(result.Rewards.ProgressRewards[0]), "Refresh does not replay an unresolved claim.");
            api.EventCount = 0;
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.EventRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.ProgressRewards[0].Status == "暂无待领取奖励", "Later zero reconciles the exact pending event.");
            api.EventCount = 2;
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.EventRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.CanClaimEvent(result.Rewards.ProgressRewards[0]), "New rewards can be collected after reconciliation.");

            api = new LootFixture { EventCatalog = events, EventCount = 3, Apply = false, WriteStatus = 403 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.EventRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.EventClaim, expected.ProgressRewards[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "rejected" && api.Writes == 1 && result.Rewards.CanClaimEvent(result.Rewards.ProgressRewards[0]),
                "Explicit rejection and unchanged event count restore an explicit action.");
            api.ChangeAccountOnWrite = true;
            result = service.ApplyAsync(result.Rewards, LeagueLootAction.EventClaim, result.Rewards.ProgressRewards[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "event-claim-unverified" && result.Rewards == null && api.Writes == 2,
                "Account change suppresses even rejected activity claim readback.");

            var manyEvents = "[" + string.Join(",", Enumerable.Range(0, 144).Select(i =>
                "{\"eventId\":\"a" + i.ToString("D3") + "\",\"eventInfo\":{\"eventType\":\"kActivityCenterMilestones\"}}")) + "," +
                events.Substring(1);
            api = new LootFixture { EventCatalog = manyEvents, EventCount = 3 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.EventRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(expected.EventCatalogCount == 146 && expected.EventPage == 1 && expected.EventPageCount == 10 &&
                expected.ProgressRewards.Length == 16 && expected.CanPageEvents(1) && !expected.CanPageEvents(-1) &&
                api.EventCountReads == 16 && api.Writes == 0, "Large event directory reads only one bounded page.");
            for (var i = 2; i <= 10; i++)
            {
                result = service.ApplyAsync(expected, LeagueLootAction.EventPageNext, null, CancellationToken.None).GetAwaiter().GetResult();
                expected = result.Rewards;
                Require(result.State == "event-rewards" && expected.EventPage == i && api.Writes == 0, "Event navigation is read-only.");
            }
            row = expected.ProgressRewards.Single(x => x.EventId == "event_a");
            Require(expected.CanClaimEvent(row) && !expected.CanPageEvents(1) && api.EventCountReads == 146,
                "The complete directory includes the late event without fan-out across off-page rows.");
            result = service.ApplyAsync(expected, LeagueLootAction.EventClaim, row, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "event-claim-observed" && api.Writes == 1 && result.Rewards.EventPage == 10 &&
                result.Rewards.ProgressRewards.Length == 2 && api.EventCountReads == 149, "Claim preserves the selected page and refreshes its other event.");
            api.EventCatalog = events;
            result = service.ApplyAsync(result.Rewards, LeagueLootAction.EventPagePrevious, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.EventPage == 1 && result.Rewards.EventPageCount == 1 && api.Writes == 1,
                "A shrinking directory clamps navigation to the last valid page.");
        }

        private static void ValidateEventRewardDetails()
        {
            const string events = "[{\"eventId\":\"event_a\",\"eventInfo\":{\"eventType\":\"kActivityCenterMilestones\",\"startDate\":\"2026-01-01\"}}]";
            const string option = "{\"rewardItemType\":\"CHAMPION_SKIN_UUID\",\"rewardItemId\":\"skin_a\",\"state\":\"Unselected\",\"rewardName\":\"Skin name\",\"rewardDescription\":\"Reward description\"}";
            var items = "[" + string.Join(",", Enumerable.Range(1, 101).Select(i =>
                "{\"threshold\":" + i + ",\"rewardOptions\":[" + option + "]}")) + "]";
            Require(LeagueProgressRewardSource.EventTrackPath("../bad", "items") == null &&
                LeagueProgressRewardSource.EventTrackPath("event_a", "claim-all") == null &&
                LeagueProgressRewardSource.ParseEventTrack(Bytes(items), false, out var complete).Length == 101 && !complete &&
                LeagueProgressRewardSource.ParseEventTrack(Bytes("[{\"threshold\":1,\"rewardOptions\":[{}]}]"), false, out var malformed).Length == 0 && malformed &&
                LeagueProgressRewardSource.ParseEventTrack(Bytes("[{\"threshold\":\"4\",\"rewardOptions\":[" + option + "]}]"), true, out var parsedPartial)[0].Progress == "等级 4" && !parsedPartial,
                "Event details use only reviewed read routes and observed reward option identities.");
            var mixed = LeagueProgressRewardSource.ParseEventTrack(Bytes("[null,{\"threshold\":1,\"rewardOptions\":[" + option + ",{}," +
                option.Replace("Unselected", "Unknown").Replace("Reward description", "<b>markup</b>") + "]}]"), false, out var mixedPartial);
            Require(mixedPartial && mixed.Length == 2 && mixed[0].Name == "Skin name" && mixed[0].Reward == "Reward description" &&
                mixed[1].Status == "状态未知" && mixed[1].Reward == null, "Partial read-only details preserve known rewards and source names without markup.");
            var api = new LootFixture { EventCatalog = events, EventCount = 3 };
            api.EventTrackBodies["progress"] = "{\"level\":4,\"totalLevels\":101}";
            api.EventTrackBodies["items"] = items;
            api.EventTrackBodies["bonus-progress"] = "{\"level\":1,\"totalLevels\":5}";
            api.EventTrackBodies["bonus-items"] = "[{\"threshold\":1,\"rewardOptions\":[" + option.Replace("Unselected", "Selected") + "]}]";
            api.EventTrackBodies["xp"] = "{\"currentLevel\":4,\"currentLevelXP\":20,\"totalLevelXP\":100}";
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var data = service.ApplyAsync(api.Snapshot(), LeagueLootAction.EventRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.CanInspectEvent(data.ProgressRewards[0]) && api.EventTrackReads == 0, "Event details are explicit, not directory fan-out.");
            var result = service.ApplyAsync(data, LeagueLootAction.EventDetails, data.ProgressRewards[0], CancellationToken.None).GetAwaiter().GetResult();
            data = result.Rewards;
            Require(result.State == "event-details" && data.EventDetailReturnPage == 1 && data.EventPageCount == 2 &&
                data.ProgressRewards.Length == 101 && data.ProgressRewards[0].Progress == "等级 4/101" &&
                data.ProgressRewards[0].Reward.Contains("经验 20/100") &&
                data.ProgressRewards.All(x => !data.CanClaimEvent(x) && !data.CanInspectEvent(x)) &&
                api.EventTrackReads == 5 && api.Writes == 0, "Selected details retain progress, expose no claim authority and use five scoped reads.");
            result = service.ApplyAsync(data, LeagueLootAction.EventPageNext, null, CancellationToken.None).GetAwaiter().GetResult();
            data = result.Rewards;
            Require(data.EventPage == 2 && data.ProgressRewards.Length == 3 &&
                data.ProgressRewards[2].Category == "额外奖励" && data.ProgressRewards[2].Status == "已选择（非到账证明）" &&
                api.EventTrackReads == 10 && api.Writes == 0, "Late main and bonus options remain accessible.");
            result = service.ApplyAsync(data, LeagueLootAction.EventRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            data = result.Rewards;
            Require(data.EventDetailReturnPage == 0 && data.EventPage == 1 && data.CanClaimEvent(data.ProgressRewards[0]), "Return restores directory authority from fresh counts.");
            api.EventRemainingAfterWrite = 1;
            result = service.ApplyAsync(data, LeagueLootAction.EventClaim, data.ProgressRewards[0], CancellationToken.None).GetAwaiter().GetResult();
            data = result.Rewards;
            Require(result.State == "event-claim-unverified" && api.Writes == 1 && !data.CanClaimEvent(data.ProgressRewards[0]),
                "Fixture establishes an unresolved event claim before inspecting it.");
            api.EventTrackBodies.Remove("bonus-items");
            result = service.ApplyAsync(data, LeagueLootAction.EventDetails, data.ProgressRewards[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "event-details-partial" && result.Rewards.EventDetailReturnPage == 1 &&
                result.Rewards.ProgressRewards.Length == 101 && result.Rewards.ProgressRewards[0].Status.Contains("领取结果待核对"),
                "Unavailable bonus details preserve known main items, pending claim status and return path.");
            data = service.ApplyAsync(result.Rewards, LeagueLootAction.EventRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            api.EventCatalogAfterTrack = events.Replace("2026-01-01", "2026-02-01");
            result = service.ApplyAsync(data, LeagueLootAction.EventDetails, data.ProgressRewards[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Rewards.EventDetailReturnPage == 0 && api.Writes == 1,
                "Changed event definition cannot publish previously sampled track details or trigger another write.");
        }

        private static void ValidateProgressRewards()
        {
            Require(typeof(ILeagueProgressRewardWriteApi).IsAssignableFrom(typeof(LeagueMatchmakingWriteApiClient)),
                "The real scoped writer must implement progress reward selection.");
            var api = ProgressFixture();
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            var expected = result.Rewards;
            var main = expected.ProgressRewards[0];
            Require(result.State == "progress-rewards" && expected.ProgressRewards.Length == 4 &&
                expected.CanClaimProgress(main) && main.ProgressSelections.Length == 2 &&
                expected.CanClaimProgress(expected.ProgressRewards[1]) && !expected.CanClaimProgress(expected.ProgressRewards[2]) &&
                !expected.CanClaimProgress(expected.ProgressRewards[3]) && api.ProgressRegistrations == 4 && api.Writes == 0,
                "Discover all official tracks; reached visible pending grants only, with locks and prerequisite boons.");
            string body;
            Require(LeagueMatchmakingWriteApiClient.TryBuildProgressRewardRequest(main.ProgressSelections, out body) &&
                body == "[{\"grantId\":\"grant_a\",\"rewardGroupId\":\"group_a\",\"selections\":[\"reward_a\",\"reward_b\"]},{\"grantId\":\"grant_b\",\"rewardGroupId\":\"group_b\",\"selections\":[\"reward_c\"]}]" &&
                !LeagueMatchmakingWriteApiClient.TryBuildProgressRewardRequest(new[] { main.ProgressSelections[0], main.ProgressSelections[0] }, out body) &&
                !LeagueMatchmakingWriteApiClient.TryBuildProgressRewardRequest(new[] { new LeagueProgressSelection
                    { GrantId = "bad/id", GroupId = "group_a", RewardIds = new[] { "reward_a" } } }, out body),
                "Use the exact source-derived array of grantId, rewardGroupId and selections.");
            api.ProgressCounters["main-track"] = "{\"counters\":[{\"counterValue\":6}]}";
            result = service.ApplyAsync(expected, LeagueLootAction.ProgressClaim, main, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0 && api.ProgressRegistrations == 4,
                "Revalidate current track progress without registering again on a claim.");
            api.ProgressCounters["main-track"] = "{\"counters\":[{\"counterValue\":5}]}";
            result = service.ApplyAsync(expected, LeagueLootAction.ProgressClaim, main, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "progress-claim-observed" && result.Detail == "2/2" && api.Writes == 1 &&
                api.LastProgressGroups.SequenceEqual(new[] { "group_a", "group_b" }) &&
                !result.Rewards.CanClaimProgress(result.Rewards.ProgressRewards[0]) && api.ProgressRegistrations == 4,
                "Submit all eligible grants in the chosen track once and observe exact grant status changes.");
            result = service.ApplyAsync(expected, LeagueLootAction.ProgressClaim, main, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "The previous track preview cannot repeat a completed selection.");
            api.ProgressGrants = ProgressFixture().ProgressGrants;
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Rewards.CanClaimProgress(result.Rewards.ProgressRewards[0]) &&
                result.Rewards.CanClaimProgress(result.Rewards.ProgressRewards[1]), "A stale terminal track grant cannot reopen; unrelated tracks remain usable.");

            api = ProgressFixture(); api.PartialProgressClaim = true;
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.ProgressClaim, expected.ProgressRewards[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "progress-claim-unverified" && result.Detail == "1/2" && api.Writes == 1 &&
                !result.Rewards.CanClaimProgress(result.Rewards.ProgressRewards[0]) &&
                result.Rewards.CanClaimProgress(result.Rewards.ProgressRewards[1]),
                "A partially observed batch blocks unresolved grant replay, without blocking an unrelated track.");
            result = service.ApplyAsync(expected, LeagueLootAction.ProgressClaim, expected.ProgressRewards[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "Do not resend an uncertain bulk selection.");

            api = ProgressFixture(); api.ProgressStatus = "PENDING_FULFILLMENT";
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            main = expected.ProgressRewards[0];
            result = service.ApplyAsync(expected, LeagueLootAction.ProgressClaim, main, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "progress-claim-observed" && result.Detail == "2/2" && api.Writes == 1 &&
                result.Rewards.ProgressRewards[0].Status == "领取结果待核对", "Accepted selections are not yet fulfilled.");
            var submittedGrants = api.ProgressGrants;
            api.ProgressGrants = ProgressFixture().ProgressGrants;
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Rewards.CanClaimProgress(result.Rewards.ProgressRewards[0]) && result.Rewards.CanClaimProgress(result.Rewards.ProgressRewards[1]),
                "A transient pending-selection response cannot reopen submitted grants or block an unrelated track.");
            result = service.ApplyAsync(expected, LeagueLootAction.ProgressClaim, main, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "Never replay the same batch during fulfillment.");
            api.ProgressGrants = submittedGrants.Replace("PENDING_FULFILLMENT", "FULFILLED");
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.ProgressRewards[0].Status == "暂无待领取奖励", "Matching terminal status reconciles the pending batch.");

            foreach (var status in new[] { "FAILED", "UNKNOWN_STATUS", "FULFILLED" })
            {
                api = ProgressFixture(); api.ProgressStatus = status; api.ProgressWrongSelection = status == "FULFILLED";
                service = new LeagueLootActionService(api, api, () => api.Owner);
                expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
                result = service.ApplyAsync(expected, LeagueLootAction.ProgressClaim, expected.ProgressRewards[0], CancellationToken.None).GetAwaiter().GetResult();
                Require(result.State == "progress-claim-unverified" && result.Detail == "0/2" && api.Writes == 1,
                    "Failed, unknown or mismatched selected reward IDs do not count as observed acceptance.");
                if (status == "FAILED") Require(result.Rewards.ProgressRewards[0].Status == "奖励发放失败", "Expose the observed failure.");
                else
                {
                    api.ProgressGrants = ProgressFixture().ProgressGrants;
                    result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult();
                    Require(!result.Rewards.CanClaimProgress(result.Rewards.ProgressRewards[0]), "Ambiguous readback retains the submission fence.");
                }
            }

            api = ProgressFixture(); api.Apply = false; api.WriteStatus = 403;
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.ProgressClaim, expected.ProgressRewards[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "rejected" && api.Writes == 1 && result.Rewards.CanClaimProgress(result.Rewards.ProgressRewards[0]),
                "An explicit rejection and unchanged empty selections restore the current preview without automatic retry.");

            api = ProgressFixture();
            api.ProgressGroups = api.ProgressGroups.Replace("\"reward_c\"", "\"wrong_reward\"");
            service = new LeagueLootActionService(api, api, () => api.Owner);
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(!result.Rewards.CanClaimProgress(result.Rewards.ProgressRewards[0]) && api.Writes == 0,
                "Mismatch between the observed group and the actual grant prevents a partial or guessed claim.");
            api = ProgressFixture(); api.ChangeAccountOnWrite = true;
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.ProgressRewards, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.ProgressClaim, expected.ProgressRewards[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "progress-claim-unverified" && result.Rewards == null && api.Writes == 1,
                "An account transition cannot expose another account's grants.");
            Require(LeagueProgressRewardSource.ParseDefinitions(Bytes("[{}]")) == null &&
                LeagueProgressRewardSource.ParseTrack(Bytes("{}"), Bytes("[]")) == null &&
                LeagueProgressRewardSource.ParseGrants(Bytes("[{\"info\":{\"id\":\"grant\",\"rewardGroupId\":\"group\"}}]")) == null,
                "Missing static, counter or grant identities do not create writable plans.");
        }

        private static void ValidateMassDisenchant()
        {
            const string inventory = "[{\"lootId\":\"SHARD_A\",\"lootName\":\"NAME_A\",\"localizedName\":\"A\",\"count\":3,\"type\":\"CHAMPION\",\"tags\":\"rarity_epic\",\"isRental\":false,\"redeemableStatus\":\"REDEEMABLE\",\"displayCategories\":\"CHAMPION\",\"disenchantRecipeName\":\"DE_A\",\"disenchantValue\":20}," +
                "{\"lootId\":\"SHARD_B\",\"lootName\":\"NAME_B\",\"localizedName\":\"B\",\"count\":2,\"type\":\"CHAMPION\",\"tags\":\"rarity_legendary\",\"isRental\":false,\"redeemableStatus\":\"ALREADY_OWNED\",\"displayCategories\":\"CHAMPION\",\"disenchantRecipeName\":\"DE_B\",\"disenchantValue\":30}," +
                "{\"lootId\":\"ESSENCE_ID\",\"lootName\":\"ESSENCE_NAME\",\"localizedName\":\"Essence\",\"count\":10,\"type\":\"CURRENCY\"}]";
            const string config = "{\"enabled\":true,\"maxLootItemsSizeMassCraft\":3}";
            const string recipes = "[{\"recipeName\":\"DE_A\",\"outputs\":[{\"lootName\":\"ESSENCE_NAME\"}]},{\"recipeName\":\"DE_B\",\"outputs\":[{\"lootName\":\"ESSENCE_NAME\"}]}]";
            const string categories = "[\"CHAMPION\"]";
            var snapshot = LeagueRewardsOverviewService.Parse(Bytes(inventory), Bytes("[]"));
            var plans = LeagueRewardsOverviewService.ParseMassPlans(Bytes(config), Bytes(recipes), Bytes(categories), snapshot);
            Require(plans != null && plans.Length == 1 && plans[0].Inputs["SHARD_A"] == 2 &&
                plans[0].Inputs["SHARD_B"] == 1 && plans[0].Outputs["ESSENCE_ID"] == 70 &&
                plans[0].MaxRepeat == 1, "Preserve unowned last shard, enforce cap and map currency name to observed ID.");
            var edited = LeagueRewardsOverviewService.SelectMassPlan(plans[0], snapshot, new Dictionary<int, int> { { 2, 2 } });
            Require(edited != null && edited.Inputs.Count == 1 && edited.Inputs["SHARD_B"] == 2 && edited.Outputs["ESSENCE_ID"] == 60 &&
                LeagueRewardsOverviewService.SelectMassPlan(plans[0], snapshot, new Dictionary<int, int> { { 1, 3 } }) == null &&
                LeagueRewardsOverviewService.SelectMassPlan(plans[0], snapshot, new Dictionary<int, int> { { 1, 2 }, { 2, 2 } }) == null &&
                LeagueRewardsOverviewService.SelectMassPlan(plans[0], snapshot, new Dictionary<int, int> { { 3, 1 } }) == null &&
                LeagueRewardsOverviewService.SelectMassPlan(plans[0], snapshot, new Dictionary<int, int>()) == null,
                "Edited plans must permit alternative quantities while retaining last shard, cap and identity checks.");
            var small = LeagueRewardsOverviewService.ParseMassPlans(Bytes(config.Replace(":3", ":1")), Bytes(recipes), Bytes(categories), snapshot);
            Require(small[0].MassOptions.Length == 2 && small[0].MassOptions[1].Repeat == 0 &&
                LeagueRewardsOverviewService.SelectMassPlan(small[0], snapshot, new Dictionary<int, int> { { 2, 1 } }).Outputs["ESSENCE_ID"] == 30,
                "Items beyond the default cap must be selectable.");
            string body;
            Require(LeagueMatchmakingWriteApiClient.TryBuildMassRequest(edited, out body) &&
                body == "[{\"recipeName\":\"DE_B\",\"lootNames\":[\"SHARD_B\"],\"repeat\":2}]",
                "Edited request contains only chosen materials and quantities.");
            Require(LeagueMatchmakingWriteApiClient.TryBuildMassRequest(plans[0], out body) &&
                body == "[{\"recipeName\":\"DE_A\",\"lootNames\":[\"SHARD_A\"],\"repeat\":2},{\"recipeName\":\"DE_B\",\"lootNames\":[\"SHARD_B\"],\"repeat\":1}]",
                "Mass lootNames must use the original FE inventory-map keys.");
            Require(LeagueRewardsOverviewService.ConfirmsMassCurrency(Bytes("{\"added\":[{\"deltaCount\":70,\"playerLoot\":{\"lootId\":\"ESSENCE_ID\"}}]}"), plans[0]) &&
                !LeagueRewardsOverviewService.ConfirmsMassCurrency(Bytes("{\"added\":[{\"deltaCount\":69,\"playerLoot\":{\"lootId\":\"ESSENCE_ID\"}}]}"), plans[0]),
                "Exact currency receipt required for confirmed response.");
            plans[0].MassEntries[0].Repeat = 4;
            Require(!LeagueMatchmakingWriteApiClient.TryBuildMassRequest(plans[0], out body), "Mutated preview must not serialize.");
            Require(LeagueRewardsOverviewService.ParseMassPlans(Bytes(config.Replace("true", "false")), Bytes(recipes), Bytes(categories), snapshot) == null &&
                LeagueRewardsOverviewService.ParseMassPlans(Bytes(config), Bytes(recipes.Replace("ESSENCE_NAME", "MISSING")), Bytes(categories), snapshot).Length == 0,
                "Disabled configuration or unknown output cannot authorize a spend.");
            var api = new LootFixture { InventoryOverride = inventory, MassConfig = config, MassRecipes = recipes, MassCategories = categories };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.MassPreview, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "mass-preview" && result.Rewards.CanCraft(1, 1) && api.Writes == 0, "Preview must not spend.");
            var expected = result.Rewards;
            api.MassConfig = config.Replace(":3", ":2");
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Changed batch cap must invalidate preview.");
            api.MassConfig = config;
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "mass-confirmed" && api.Writes == 1 && result.Rewards.LootCounts["SHARD_A"] == 1 &&
                result.Rewards.LootCounts["ESSENCE_ID"] == 80, "Confirm both consumed shards and gained currency.");
            api = new LootFixture { InventoryOverride = inventory, MassConfig = config, MassRecipes = recipes, MassCategories = categories };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.MassPreview, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1,
                new Dictionary<int, int> { { 1, 3 } }).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Forged last-shard quantity must be rejected.");
            api.InventoryOverride = inventory.Replace("\"count\":2", "\"count\":1");
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1,
                new Dictionary<int, int> { { 2, 2 } }).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Changed catalog must invalidate edited selection.");
            api.InventoryOverride = inventory;
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1,
                new Dictionary<int, int> { { 2, 2 } }).GetAwaiter().GetResult();
            Require(result.State == "mass-confirmed" && api.Writes == 1 && result.Rewards.LootCounts["SHARD_A"] == 3 &&
                result.Rewards.LootCounts["SHARD_B"] == 0 && result.Rewards.LootCounts["ESSENCE_ID"] == 70,
                "Edited batch consumes only selected shards and verifies exact currency gain.");
            api = new LootFixture { InventoryOverride = inventory, MassConfig = config, MassRecipes = recipes, MassCategories = categories, Apply = false };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.MassPreview, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "craft-unverified" && result.Rewards.SpendingBlocked && api.Writes == 1, "Unresolved batch shares spending fence.");
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "craft-unverified" && api.Writes == 1, "No repeat of unresolved batch.");
            api = new LootFixture { InventoryOverride = inventory, MassConfig = config, MassRecipes = recipes, MassCategories = categories, Apply = false, MassStatus = 403 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.MassPreview, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "rejected" && !result.Rewards.SpendingBlocked && api.Writes == 1, "Batch rejection requires fresh unchanged inventory.");
            api.Apply = true;
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "mass-observed" && !result.Rewards.SpendingBlocked && api.Writes == 2, "Exact mass deltas contradict an HTTP rejection.");
        }

        private static void ValidateMilestoneNavigation()
        {
            const string tier = @"{""id"":""tier1"",""threshold"":1,""rewards"":[{""quantity"":1,""lootItem"":{""localizedName"":""Key""}}]}";
            const string group = @"{""id"":""group1"",""active"":true,""milestones"":[" + tier + "]}";
            var api = new LootFixture { MilestoneBody = "[" + string.Join(",", Enumerable.Range(1, 33).Select(i => group.Replace("group1", "group_" + i))) + "]" };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var data = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Milestones, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.MilestoneDirectoryKind == 1 && data.Milestones.Length == 33 && data.Milestones.All(data.CanInspectMilestone) &&
                data.Milestones.All(x => !data.CanClaimMilestone(x)) && api.Writes == 0, "Large catalog has all group identities, without counter fan-out or inferred claim.");
            const string target = "group_33";
            api.MilestoneBodies[LeagueRewardsOverviewService.MilestoneGroupPath + target] = group.Replace("group1", target);
            api.MilestoneBodies[LeagueRewardsOverviewService.MilestoneGroupPath + target + "/counter"] =
                @"{""lootMilestonesId"":""group_33"",""counterValue"":1,""readyToClaimMilestones"":[""tier1""]}";
            var result = service.ApplyAsync(data, LeagueLootAction.MilestoneInspect, data.Milestones.Single(x => x.MilestoneGroup == target), CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "milestones" && result.Rewards.MilestoneGroupSource == target && result.Rewards.CanClaimMilestone(result.Rewards.Milestones.Single()),
                "Selected late group obtains independent actual definition and counter.");
            result = service.ApplyAsync(result.Rewards, LeagueLootAction.MilestoneClaim, result.Rewards.Milestones.Single(), CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "milestone-claimed" && api.LastMilestoneGroup == target && api.Writes == 1 &&
                result.Rewards.Milestones.Single().Status == "已领取", "Late group uses the exact whole-group claim and verified receipt.");
            data = service.ApplyAsync(result.Rewards, LeagueLootAction.Milestones, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.MilestoneDirectoryKind == 1 && data.Milestones.Length == 33, "Return to original group directory.");

            var large = group.Replace(tier, string.Join(",", Enumerable.Range(1, 501).Select(i => tier.Replace("tier1", "tier_" + i))));
            large = large.Replace("Key", new string('K', 120));
            Require(Bytes(large).Length > 65536, "Large directory fixture crosses the small response limit.");
            api = new LootFixture { MilestoneBody = "[" + large + "]", MilestoneDefinition = large,
                MilestoneCounter = @"{""lootMilestonesId"":""group1"",""counterValue"":1,""readyToClaimMilestones"":[""tier_1"",""tier_501""]}" };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            data = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Milestones, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            data = service.ApplyAsync(data, LeagueLootAction.MilestoneInspect, data.Milestones.Single(), CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.MilestoneAuthorityRows.Length == 501 && data.Milestones.Length == 500 && data.MilestonePageCount == 2 &&
                data.CanPageMilestones(1) && data.Milestones.Single(x => x.MilestoneId == "tier_1").MilestoneClaimCount == 2, "Full group authority is not split by presentation.");
            data = service.ApplyAsync(data, LeagueLootAction.MilestonePageNext, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.MilestonePage == 2 && data.Milestones.Single().MilestoneId == "tier_501" && data.Milestones.Single().MilestoneClaimCount == 2,
                "Second page retains the full ready set.");
            api.MilestoneBodies[LeagueRewardsOverviewService.MilestoneGroupPath + "group1"] = large;
            api.MilestoneBodies[LeagueRewardsOverviewService.MilestoneGroupPath + "group1/counter"] = api.MilestoneCounter;
            result = service.ApplyAsync(data, LeagueLootAction.MilestoneClaim, data.Milestones.Single(), CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "milestone-claimed" && result.Rewards.MilestonePage == 2 && result.Rewards.MilestoneAuthorityRows.All(x => x.Status == "已领取") &&
                api.Writes == 1, "Claim all exact ready tiers even when the displayed page contains only one.");

            var items = Enumerable.Range(1, 501).Select(i => "item_" + i.ToString("D4")).ToArray();
            api = new LootFixture { MilestoneBody = "null", MilestoneItems = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(items) };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            data = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Milestones, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.MilestoneDirectoryKind == 2 && data.MilestonePageCount == 2 && data.Milestones.Length == 500, "Every observed fallback item is accessible.");
            data = service.ApplyAsync(data, LeagueLootAction.MilestonePageNext, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            var item = data.Milestones.Single();
            Require(item.MilestoneItemId == "item_0501", "Late item identity is retained.");
            api.MilestoneBodies[LeagueRewardsOverviewService.RecipePath + item.MilestoneItemId] = @"[{""lootMilestoneIds"":[""group_a"",""ignored""]},{""lootMilestoneIds"":[""group_b""]}]";
            data = service.ApplyAsync(data, LeagueLootAction.MilestoneInspect, item, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.MilestoneRootPage == 2 && data.Milestones.Select(x => x.MilestoneGroup).SequenceEqual(new[] { "group_a", "group_b" }),
                "Use the first actual group of each selected item recipe, not arbitrary child IDs.");
            api.MilestoneBodies[LeagueRewardsOverviewService.MilestoneGroupPath + "group_b"] = group.Replace("group1", "group_b");
            api.MilestoneBodies[LeagueRewardsOverviewService.MilestoneGroupPath + "group_b/counter"] =
                @"{""lootMilestonesId"":""group_b"",""counterValue"":1,""readyToClaimMilestones"":[""tier1""]}";
            data = service.ApplyAsync(data, LeagueLootAction.MilestoneInspect, data.Milestones.Single(x => x.MilestoneGroup == "group_b"), CancellationToken.None).GetAwaiter().GetResult().Rewards;
            api.MilestoneBodies[LeagueRewardsOverviewService.RecipePath + item.MilestoneItemId] = @"[{""lootMilestoneIds"":[""group_a""]}]";
            result = service.ApplyAsync(data, LeagueLootAction.MilestoneClaim, data.Milestones.Single(), CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "A changed recipe association cannot authorize a selected group claim.");
            data = service.ApplyAsync(data, LeagueLootAction.Milestones, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.MilestoneDirectoryKind == 2 && data.MilestonePage == 2, "Return to the originating item page.");
        }

        private static void ValidateMilestoneClaims()
        {
            string method, path;
            Require(LeagueMatchmakingWriteApiClient.TryBuildLootRequest(LeagueLootAction.MilestoneClaim, "group1", out method, out path) &&
                method == "POST" && path == "/lol-loot/v1/milestones/group1/claim" &&
                !LeagueMatchmakingWriteApiClient.TryBuildLootRequest(LeagueLootAction.MilestoneClaim, "../bad", out method, out path),
                "Claim must target the observed group, not a tier or an arbitrary route.");
            const string group = "{\"id\":\"group1\",\"active\":true,\"milestones\":[{\"id\":\"tier1\",\"threshold\":10,\"rewards\":[{\"quantity\":2,\"lootItem\":{\"localizedName\":\"Chest\"}}]},{\"id\":\"tier2\",\"threshold\":20,\"rewards\":[{\"quantity\":1,\"lootItem\":{\"localizedName\":\"Key\"}}]}]}";
            const string counter = "{\"lootMilestonesId\":\"group1\",\"counterValue\":20,\"readyToClaimMilestones\":[\"tier1\",\"tier2\"]}";
            var rows = LeagueRewardsOverviewService.ParseMilestoneGroup(Bytes(group), "group1");
            Require(LeagueRewardsOverviewService.ApplyMilestoneCounter(rows, Bytes(counter), true) &&
                rows.All(x => x.MilestoneReady && x.MilestoneClaimCount == 2) && rows[0].Progress == "20/10",
                "Both eligible tiers must project a group-wide claim.");
            Require(!LeagueRewardsOverviewService.ApplyMilestoneCounter(rows, Bytes(counter.Replace("group1", "other")), true) &&
                !LeagueRewardsOverviewService.ApplyMilestoneCounter(rows, Bytes(counter.Replace("tier2", "unknown")), true),
                "Reject mismatched identity or unknown ready tier.");
            Require(rows.All(x => !x.MilestoneReady && x.MilestoneClaimKey == null), "Invalid counters must clear previous authorization.");
            Require(!LeagueRewardsOverviewService.ConfirmsMilestoneReceipt(Bytes("{\"status\":\"COMPLETED\",\"claimedMilestones\":[\"tier1\"]}"), new[] { "tier1", "tier2" }),
                "A partial receipt is not a group confirmation.");
            var api = new LootFixture { MilestoneBody = "[" + group + "]", MilestoneDefinition = group, MilestoneCounter = counter };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Milestones, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(expected.CanClaimMilestone(expected.Milestones[0]), "Fresh counter must authorize group claim.");
            api.MilestoneCounter = counter.Replace("\"tier1\",\"tier2\"", "\"tier1\"");
            var result = service.ApplyAsync(expected, LeagueLootAction.MilestoneClaim, expected.Milestones[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Changed ready set must invalidate selection.");
            api.MilestoneCounter = counter;
            result = service.ApplyAsync(expected, LeagueLootAction.MilestoneClaim, expected.Milestones[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "milestone-claimed" && api.Writes == 1 && result.Rewards.Milestones.All(x => x.Status == "已领取"),
                "Only completed exact receipt and counter readback confirm group claim.");
            result = service.ApplyAsync(expected, LeagueLootAction.MilestoneClaim, expected.Milestones[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "Completed group cannot be repeated from a stale view.");
            api.MilestoneCounter = counter;
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Milestones, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.Milestones.All(x => !result.Rewards.CanClaimMilestone(x) && x.Status == "领取结果待核对"),
                "A regressed ready set must not reauthorize settled tiers.");
            result = service.ApplyAsync(expected, LeagueLootAction.MilestoneClaim, expected.Milestones[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "A regressed counter cannot repeat a completed write.");
            api = new LootFixture { MilestoneBody = "[" + group + "]", MilestoneDefinition = group, MilestoneCounter = counter, Apply = false };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Milestones, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.MilestoneClaim, expected.Milestones[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "milestone-unverified" && api.Writes == 1 && result.Rewards.Milestones.All(x => !result.Rewards.CanClaimMilestone(x)),
                "Missing receipt must preserve an unresolved group fence.");
            result = service.ApplyAsync(expected, LeagueLootAction.MilestoneClaim, expected.Milestones[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "Stale snapshot must not repeat unresolved claim.");
            api.MilestoneDefinition = group.Replace("Chest", "Changed");
            api.MilestoneBody = "[" + api.MilestoneDefinition + "]";
            api.MilestoneReceipt = "{\"status\":\"COMPLETED\",\"claimedMilestones\":[\"tier1\",\"tier2\"]}";
            api.MilestoneCounter = counter.Replace("\"tier1\",\"tier2\"", "");
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Milestones, null, CancellationToken.None).GetAwaiter().GetResult();
            api.MilestoneCounter = counter;
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Milestones, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.Milestones.All(x => !result.Rewards.CanClaimMilestone(x)),
                "A changed reward definition cannot reconcile the old pending claim.");
            api = new LootFixture { MilestoneBody = "[" + group + "]", MilestoneDefinition = group, MilestoneCounter = counter, Apply = false, WriteStatus = 403 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Milestones, null, CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.MilestoneClaim, expected.Milestones[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "rejected" && api.Writes == 1 && result.Rewards.CanClaimMilestone(result.Rewards.Milestones[0]),
                "Explicit rejection and unchanged fresh source restore claim authority.");
            api = new LootFixture { MilestoneBody = "null", MilestoneDefinition = group, MilestoneCounter = counter,
                MilestoneItems = "[\"CHEST_1\"]", RecipeBody = "[{\"lootMilestoneIds\":[\"group1\"]}]" };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Milestones, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "milestones" && result.Rewards.CanClaimMilestone(result.Rewards.Milestones[0]),
                "Official item-to-recipe-to-group discovery must work when catalog is unavailable.");
        }

        private static void ValidateLootMilestones()
        {
            string method, path;
            Require(!LeagueMatchmakingWriteApiClient.TryBuildLootRequest(LeagueLootAction.Milestones, null, out method, out path),
                "Milestone catalog reads must never be routed to the mutation transport.");
            var row = "{\"id\":\"tier1\",\"threshold\":10,\"rewards\":[{\"quantity\":2,\"lootItem\":{\"localizedName\":\"Fixture chest\"}}]}";
            var group = "{\"id\":\"group1\",\"storeGroupTitle\":\"Fixture event\",\"active\":true,\"errorCachingMilestoneSet\":false,\"milestones\":[" + row + "]}";
            bool limited;
            var rows = LeagueRewardsOverviewService.ParseMilestones(Bytes("[" + group + "]"), out limited);
            Require(rows != null && rows.Length == 1 && !limited && rows[0].Name == "Fixture event" &&
                rows[0].Progress == "目标 10" && rows[0].Reward == "奖励 Fixture chest ×2" &&
                rows[0].Status.Contains("领取状态未知"), "Milestone configuration must not imply claim eligibility.");
            rows = LeagueRewardsOverviewService.ParseMilestones(Bytes("{\"group1\":" + group + "}"), out limited);
            Require(rows != null && rows.Length == 1, "A keyed catalog must agree with its own identity.");
            Require(LeagueRewardsOverviewService.ParseMilestones(Bytes("{\"wrong\":" + group + "}"), out limited) == null &&
                LeagueRewardsOverviewService.ParseMilestones(Bytes("[" + group + "," + group + "]"), out limited) == null &&
                LeagueRewardsOverviewService.ParseMilestones(Bytes("[" + group.Replace(row, row + "," + row) + "]"), out limited) == null,
                "Reject ambiguous milestone and group identities.");
            rows = LeagueRewardsOverviewService.ParseMilestones(Bytes("[]"), out limited);
            Require(rows != null && rows.Length == 0 && !limited, "An empty catalog is not an unavailable catalog.");
            rows = LeagueRewardsOverviewService.ParseMilestones(Bytes("[" + group.Replace("\"threshold\":10", "\"threshold\":-1")
                .Replace("\"quantity\":2", "\"quantity\":-1") + "]"), out limited);
            Require(rows != null && rows[0].Progress == "目标未知" && rows[0].Reward == "奖励明细未知",
                "Invalid threshold and reward amounts must not appear as known zero.");
            rows = LeagueRewardsOverviewService.ParseMilestones(Bytes("[" + group.Replace(row, string.Join(",", Enumerable.Range(1, 501)
                .Select(i => row.Replace("tier1", "tier_" + i)))) + "]"), out limited);
            Require(rows != null && rows.Length == 500 && limited, "Milestone display has a bounded detail projection.");
            var api = new LootFixture { MilestoneBody = "[" + group + "]" };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = api.Snapshot();
            var result = service.ApplyAsync(expected, LeagueLootAction.Milestones, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "milestones" && result.Rewards.MilestonesLoaded &&
                result.Rewards.Milestones.Length == 1 && api.MilestoneReads == 1 && api.Writes == 0,
                "Explicit milestone catalog action must be read only.");
            result = service.ApplyAsync(expected, LeagueLootAction.Milestones, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.MilestoneReads == 1, "Unexpected selected row cannot be used for a catalog request.");
            api.MilestoneBody = "{}";
            result = service.ApplyAsync(expected, LeagueLootAction.Milestones, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "milestones" && result.Rewards.Milestones.Length == 0, "An empty keyed catalog remains known empty.");
            api.MilestoneBody = "null";
            result = service.ApplyAsync(expected, LeagueLootAction.Milestones, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "milestones-unavailable" && result.Rewards.MilestonesLoaded && result.Rewards.Milestones == null,
                "Unavailable catalog must not erase other reward details or masquerade as empty.");
            api.ChangeAccountOnMilestones = true;
            result = service.ApplyAsync(expected, LeagueLootAction.Milestones, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Rewards == null && api.Writes == 0,
                "Account changes during the catalog read must suppress stale results.");
        }

        private static void ValidateAssetOverview()
        {
            var damagedConfig = Bytes("{\"@urrenciesUsingCapWallets\":[\"CURRENCY_champion\"]}");
            damagedConfig[Array.IndexOf(damagedConfig, (byte)'@')] = 0xff;
            var damagedWallet = Bytes("{\"RP\":0,\"label\":\"@\"}");
            damagedWallet[Array.IndexOf(damagedWallet, (byte)'@')] = 0xff;
            Require(LeagueRewardsOverviewService.ReadBlueWalletMode(damagedConfig) == null &&
                LeagueRewardsOverviewService.ReadBlueWalletMode(Bytes("{}")) == false &&
                LeagueStoreCatalogSource.ParseWallet(damagedWallet, "RP", strictUtf8: true) == null &&
                LeagueStoreCatalogSource.ParseWallet(Bytes("{\"RP\":0,\"label\":\"余额\"}"), "RP", strictUtf8: true) == 0,
                "Malformed asset text cannot select the legacy wallet or display a verified zero; valid legacy and zero remain supported.");
            var partial = LeagueRewardsOverviewService.Parse(Bytes(
                @"[{""lootId"":""CURRENCY_confirmed"",""count"":7,""type"":""CURRENCY""}," +
                @"{""lootId"":""CURRENCY_duplicate"",""count"":1,""type"":""CURRENCY""}," +
                @"{""lootId"":""CURRENCY_duplicate"",""count"":2,""type"":""CURRENCY""}," +
                @"{""lootId"":""CURRENCY_unknown"",""type"":""CURRENCY""}]"), Bytes("[]"));
            partial.AssetOverviewLoaded = true;
            Require(partial.LootCounts == null && partial.LootUnits == null && !partial.AssetOverviewComplete &&
                partial.AssetRows.Any(x => x.EndsWith(" · 7", StringComparison.Ordinal)) &&
                !partial.AssetRows.Any(x => x.EndsWith(" · 1", StringComparison.Ordinal) || x.EndsWith(" · 2", StringComparison.Ordinal)) &&
                partial.AssetRows.Contains("其他战利品货币 · 部分未知"),
                "Partial assets must keep confirmed currency balances without treating duplicate rows as known.");

            var aliases = LeagueRewardsOverviewService.Parse(Bytes(
                @"[{""lootId"":""token_a"",""lootName"":""CURRENCY_shared"",""count"":14,""type"":""CURRENCY""}," +
                @"{""lootId"":""token_b"",""lootName"":""CURRENCY_shared"",""count"":20,""type"":""CURRENCY""}," +
                @"{""lootId"":""token_c"",""lootName"":""CURRENCY_unique"",""count"":9,""type"":""CURRENCY""}]"), Bytes("[]"));
            aliases.AssetOverviewLoaded = true;
            Require(aliases.LootCounts.Count == 3 && aliases.LootUnits == 43 &&
                aliases.AssetRows.Contains("其他战利品货币 · 部分未知") &&
                aliases.AssetRows.Any(x => x.EndsWith(" · 9", StringComparison.Ordinal)) &&
                !aliases.AssetRows.Any(x => x.EndsWith(" · 14", StringComparison.Ordinal) || x.EndsWith(" · 20", StringComparison.Ordinal)),
                "Different inventory keys with the same currency identity must not present two verified balances; inventory totals stay intact.");

            var api = new LootFixture { CurrencyConfig = @"{""currenciesUsingCapWallets"":[""CURRENCY_champion""]}", BlueWallet = 1234 };
            var notCurrent = new LeagueRewardsOverview();
            var denied = new LeagueRewardsOverviewService(api).ReadAssetOverviewAsync(notCurrent, CancellationToken.None,
                includeCollection: true, confirmAccount: _ => Task.FromResult(false)).GetAwaiter().GetResult();
            Require(!denied && api.AssetOverviewReadPaths.IsEmpty && !notCurrent.AssetOverviewLoaded,
                "A stale account must stop before the first asset inventory or wallet request.");
            var champions = LeagueStoreCatalogSource.InventoryPath("CHAMPION");
            var skins = LeagueStoreCatalogSource.InventoryPath("CHAMPION_SKIN");
            api.StoreBodies[champions] = @"[{""itemId"":1,""ownershipType"":""OWNED""},{""itemId"":1,""ownershipType"":""OWNED""},{""itemId"":2,""ownershipType"":""RENTED""}]";
            api.StoreBodies[skins] = "[]";
            api.StoreBodies[LeagueStoreCatalogSource.WalletPath("RP")] = @"{""RP"":0}";
            var staged = new LeagueRewardsOverview { OwnedChampions = 42, RiotPoints = 15 };
            var confirmations = 0;
            var replaced = new LeagueRewardsOverviewService(api).ReadAssetOverviewAsync(staged, CancellationToken.None,
                includeCollection: true, confirmAccount: _ => Task.FromResult(++confirmations < 5)).GetAwaiter().GetResult();
            Require(!replaced && confirmations == 5 && !staged.AssetOverviewLoaded && !staged.Available &&
                staged.OwnedChampions == 42 && staged.RiotPoints == 15 && !staged.AssetBlueEssence.HasValue &&
                staged.OwnedCollectionCounts == null,
                "Losing the account after the last asset wave must leave its prior snapshot untouched.");
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Refresh, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "refreshed" && result.Rewards.AssetOverviewLoaded && result.Rewards.OwnedChampions == 1 &&
                result.Rewards.OwnedSkins == 0 && result.Rewards.RiotPoints == 0 && result.Rewards.AssetBlueEssence == 1234 &&
                result.Rewards.OwnedCollectionCounts == null &&
                result.Rewards.LootUnits == 2 && result.Rewards.DetailSummary.Contains("蓝色精萃 1234") && api.Writes == 1,
                "Display actual distinct owned items, zero balances and configured blue wallet without changing spend inventory.");
            api.StoreBodies[champions] = "{}"; api.StoreBodies.Remove(skins); api.CurrencyConfig = "{}";
            api.ExtraRows = @",{""lootId"":""CURRENCY_champion"",""count"":55,""type"":""CURRENCY""}";
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Refresh, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Rewards.OwnedChampions == null && result.Rewards.OwnedSkins == null && result.Rewards.RiotPoints == 0 &&
                result.Rewards.AssetBlueEssence == 55, "Independent asset failures remain unknown; the verified legacy balance is retained.");
            api.LegacyLootUnavailable = true;
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Refresh, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && !result.Rewards.LootAvailable && result.Rewards.AssetOverviewLoaded &&
                result.Rewards.RiotPoints == 0 && result.Rewards.AssetBlueEssence == null && result.Rewards.DetailSummary.Contains("点券 0"),
                "Asset reads remain independent from failed loot inventory, without claiming a successful loot refresh.");
            api.LegacyLootUnavailable = false;
            api.ChangeAccountOnAssets = true;
            api.CurrencyConfig = @"{""currenciesUsingCapWallets"":[""CURRENCY_champion""]}";
            while (api.AssetOverviewReadPaths.TryDequeue(out _)) { }
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Refresh, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && result.Rewards == null &&
                api.AssetOverviewReadPaths.Contains(LeagueStoreCatalogSource.InventoryPath("CHAMPION")) &&
                !api.AssetOverviewReadPaths.Contains(LeagueRewardsOverviewService.BlueWalletPath),
                "Refresh must not read another account's optional wallet or publish its results.");
        }

        private static void ValidateLootRejectionReadback()
        {
            var api = new LootFixture { Count = 5, RecipeBody = "[" + RecipeFixture() + "]", Apply = false, CraftStatus = 403 };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var data = api.Snapshot();
            var preview = service.ApplyAsync(data, LeagueLootAction.Recipes, data.Loot[0], CancellationToken.None).GetAwaiter().GetResult().Rewards;
            var result = service.ApplyAsync(preview, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "rejected" && result.Rewards != null && !result.Rewards.SpendingBlocked && result.Rewards.LootUnits == 5 && api.Writes == 1,
                "A definitive rejection only clears a spend after a fresh unchanged inventory.");
            api.Apply = true;
            result = service.ApplyAsync(preview, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "craft-observed" && result.Rewards.LootCounts["CHEST_1"] == 3 && api.Writes == 2,
                "A contradictory rejection with exact deterministic deltas is observed, not a safe failed write.");
            api = new LootFixture { Count = 5, RecipeBody = "[" + RecipeFixture(1, "OPEN", "LOOTTABLE_random") + "]",
                CraftStatus = 403, CraftOutputUnits = 2 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            data = api.Snapshot();
            preview = service.ApplyAsync(data, LeagueLootAction.Recipes, data.Loot[0], CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(preview, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "craft-receipt-unverified" && result.Rewards.SpendingBlocked && api.Writes == 1,
                "A rejected random craft with observed consumption cannot reopen without a valid receipt.");
            data = api.Snapshot(); service.MarkSpendingState(data);
            Require(data.SpendingBlocked, "Reopening the view preserves the unresolved receipt fence.");
            api = new LootFixture { Count = 5, RecipeBody = "[" + RecipeFixture() + "]", Apply = false, CraftStatus = 403, ChangeAccountOnWrite = true };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            data = api.Snapshot();
            preview = service.ApplyAsync(data, LeagueLootAction.Recipes, data.Loot[0], CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(preview, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "craft-unverified" && result.Rewards == null && api.Writes == 1, "Rejected craft cannot publish another account.");

            var redeem = new RedeemFixture { Apply = false, WriteStatus = 403 };
            service = new LeagueLootActionService(redeem, redeem, () => redeem.Owner);
            data = redeem.Snapshot();
            result = service.ApplyAsync(data, LeagueLootAction.Redeem, data.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "rejected" && result.Rewards.CanRedeem(result.Rewards.Loot[0]) && redeem.Writes == 1,
                "Unchanged matching redemption readback restores a fresh action.");
            redeem.Apply = true;
            result = service.ApplyAsync(result.Rewards, LeagueLootAction.Redeem, result.Rewards.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "redeem-observed" && result.Rewards.LootUnits == 0 && redeem.Writes == 2,
                "A rejection with actual ownership and consumption is not a failed redemption.");
            redeem = new RedeemFixture { Apply = true, WriteStatus = 403, HideDetail = true };
            service = new LeagueLootActionService(redeem, redeem, () => redeem.Owner);
            data = redeem.Snapshot();
            result = service.ApplyAsync(data, LeagueLootAction.Redeem, data.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "redeem-unverified" && result.Rewards.SpendingBlocked && redeem.Writes == 1,
                "A rejection with an unavailable consumed-item detail retains the spend fence.");
        }

        private static void ValidateLootPaging()
        {
            var api = new LootFixture { UseLootMap = true, InventoryOverride = "[" + string.Join(",", Enumerable.Range(1, 501).Select(i =>
                "{\"lootId\":\"item_" + i.ToString("D4") + "\",\"lootName\":\"item_" + i.ToString("D4") + "\",\"localizedName\":\"Item\",\"type\":\"CHEST\",\"count\":1,\"isNew\":true}")) + "]" };
            var original = api.InventoryOverride;
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var data = api.Snapshot();
            Require(data.LootPage == 1 && data.LootPageCount == 2 && data.Loot.Length == 500 && data.LootKinds == 501 &&
                data.CanPageLoot(1) && !data.CanPageLoot(-1), "Full inventory counts and stable identity ordering survive bounded presentation.");
            var result = service.ApplyAsync(data, LeagueLootAction.LootPagePrevious, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Cannot navigate before the first inventory page.");
            result = service.ApplyAsync(data, LeagueLootAction.LootPageNext, null, CancellationToken.None).GetAwaiter().GetResult();
            var second = result.Rewards;
            var row = second.Loot.Single();
            Require(result.State == "loot-page" && second.LootPage == 2 && row.LootId == "item_0501" && second.CanAcknowledge(row) &&
                second.CanInspectRecipe(row) && second.LootMarkBatch.Length == 8 && !second.CanPageLoot(1) && api.Writes == 0,
                "Late holdings have their real action identity and retain the full-inventory batch.");
            result = service.ApplyAsync(second, LeagueLootAction.Acknowledge, row, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Rewards.LootPage == 2 && result.Rewards.Loot.Single().IsNew == false && api.Writes == 1,
                "Late-page acknowledgement uses exact identity and preserves the page on readback.");
            api.InventoryOverride = original.Replace("\"lootName\":\"item_0501\"", "\"lootName\":\"changed\"");
            result = service.ApplyAsync(second, LeagueLootAction.Recipes, row, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "Same quantity does not authorize a recipe for a changed material identity.");
            api.InventoryOverride = "[]";
            result = service.ApplyAsync(second, LeagueLootAction.LootPagePrevious, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "loot-page" && result.Rewards.LootPage == 1 && result.Rewards.LootPageCount == 1 && result.Rewards.Loot.Length == 0,
                "Empty or shrinking inventory clamps to the current page.");
            api.Account = "other-account";
            result = service.ApplyAsync(second, LeagueLootAction.LootPagePrevious, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Rewards == null && api.Writes == 1, "Page read cannot cross accounts.");
        }

        private static void ValidateLootActions()
        {
            string method, path;
            Require(LeagueMatchmakingWriteApiClient.TryBuildLootRequest(LeagueLootAction.Refresh, null, out method, out path) &&
                method == "POST" && path == LeagueRewardsOverviewService.RefreshPath &&
                LeagueMatchmakingWriteApiClient.TryBuildLootRequest(LeagueLootAction.Acknowledge, "CHEST_1", out method, out path) &&
                method == "DELETE" && path == "/lol-loot/v1/player-loot/CHEST_1/new-notification" &&
                !LeagueMatchmakingWriteApiClient.TryBuildLootRequest(LeagueLootAction.Acknowledge, "../CHEST_1", out method, out path) &&
                !LeagueMatchmakingWriteApiClient.TryBuildLootRequest(LeagueLootAction.Refresh, "CHEST_1", out method, out path),
                "Refresh and acknowledgement must retain their exact scoped request contracts.");
            Require(typeof(ILeagueLootWriteApi).IsAssignableFrom(typeof(LeagueMatchmakingWriteApiClient)),
                "The production scoped transport must implement the loot writer.");
            var api = new LootFixture();
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = api.Snapshot();
            Require(expected.CanRefresh && expected.CanAcknowledge(expected.Loot[0]) &&
                expected.Loot[0].Category == "宝箱", "A known new loot row must use the actual selected identity and category.");
            var result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Rewards.Loot[0].IsNew == false &&
                result.Rewards.LootUnits == 2 && api.Writes == 1, "Acknowledgement must confirm the same quantity and cleared mark.");
            result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "already" && api.Writes == 1, "Do not re-acknowledge an already cleared mark.");
            result = service.ApplyAsync(result.Rewards, LeagueLootAction.Refresh, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "refreshed" && api.Writes == 2 && result.Rewards.LootUnits == 2,
                "Refresh confirms the response and inventory read, not a fabricated inventory change.");
            api.New = true; expected = api.Snapshot(); api.Count = 3;
            result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 2, "Changed inventory quantity must invalidate the visible selection.");
            api.Count = 2; expected = api.Snapshot(); api.Apply = false;
            result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && api.Writes == 3, "Unchanged mark must not be confirmed by HTTP success.");
            result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && api.Writes == 3, "Unresolved unchanged mark must not be written again.");
            api.Account = "other-account";
            result = service.ApplyAsync(expected, LeagueLootAction.Refresh, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 3, "Account changes invalidate even a refresh.");
            api.Account = "fixture-account"; api.Phase = "ChampSelect";
            result = service.ApplyAsync(expected, LeagueLootAction.Refresh, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 3, "Loot mutations must not execute during champion selection.");
            api.Phase = "Lobby"; api.Duplicate = true; expected = api.Snapshot();
            Require(!expected.CanAcknowledge(expected.Loot[0]), "Ambiguous inventory identities must not be actionable.");
            api = new LootFixture { ExtraRows = string.Concat(Enumerable.Range(1, 500).Select(i =>
                ",{\"lootId\":\"extra_" + i + "\",\"localizedName\":\"zz" + i + "\",\"type\":\"CHEST\",\"count\":1,\"isNew\":false}")) };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            var selected = expected.Loot.Single(x => x.LootId == "CHEST_1");
            Require(expected.LootDetailsLimited && expected.CanAcknowledge(selected),
                "A display limit must not disable a known selected row in the complete inventory.");
            result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, selected, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Rewards.LootUnits == 502 && api.Writes == 1,
                "Acknowledge must verify the selected row independently of the display limit.");

            api = new LootFixture { Apply = false, WriteStatus = 409,
                ExtraRows = ",{\"lootId\":\"OTHER_1\",\"type\":\"CHEST\",\"count\":1,\"isNew\":true}" };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            selected = expected.Loot.Single(x => x.LootId == "CHEST_1");
            var other = expected.Loot.Single(x => x.LootId == "OTHER_1");
            result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, selected, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && api.Writes == 1, "Conflict is not proof that a mark write did not happen.");
            result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, other, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && api.Writes == 2, "An unresolved mark must not block unrelated item identities.");
            api.HideChest = true;
            result = service.ApplyAsync(expected, LeagueLootAction.Refresh, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && api.Writes == 3, "Refresh conflict remains unverified.");
            api.WriteStatus = 204;
            result = service.ApplyAsync(expected, LeagueLootAction.Refresh, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "refreshed" && api.Writes == 4, "A successful partial refresh can observe a missing row.");
            api.HideChest = false;
            result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, selected, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && api.Writes == 4, "An absent row must not erase its pending mark.");
            api.New = false;
            result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, selected, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "already" && api.Writes == 4, "Explicit cleared state reconciles the pending mark without writing.");
            api.New = true; api.Apply = true;
            result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, selected, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && api.Writes == 5, "A new observed mark can be acknowledged after reconciliation.");

            api = new LootFixture { Apply = false, WriteStatus = 403 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "rejected" && result.Rewards.CanAcknowledge(result.Rewards.Loot[0]) && api.Writes == 1,
                "Explicit single rejection restores only a fresh unchanged mark.");
            api.ChangeAccountOnWrite = true;
            result = service.ApplyAsync(result.Rewards, LeagueLootAction.Acknowledge, result.Rewards.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && result.Rewards == null && api.Writes == 2, "Rejected write cannot publish old account inventory.");

            api = new LootFixture { ChangeAccountOnWrite = true };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && result.Rewards == null && api.Writes == 1,
                "A changed account after mutation must not publish another account's inventory.");
        }

        private static void ValidateLootMapAcknowledgement()
        {
            var api = new LootFixture { UseLootMap = true, LegacyLootUnavailable = true };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = api.Snapshot();
            var result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, expected.Loot[0],
                CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Rewards.Loot[0].IsNew == false &&
                result.Rewards.LootUnits == 2 && api.Writes == 1 && api.LootMapReads == 2 && api.LegacyLootReads == 0,
                "Map-only inventory must support acknowledgement with the same source before and after writing.");
            result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, expected.Loot[0],
                CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "already" && api.Writes == 1 && api.LegacyLootReads == 0,
                "An already cleared mark in the official map must not be written again.");
            result = service.ApplyAsync(result.Rewards, LeagueLootAction.Refresh, null,
                CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "refreshed" && api.Writes == 2 && api.LegacyLootReads == 0,
                "Refresh must use the same map-only inventory source.");

            api = new LootFixture { UseLootMap = true };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            api.LootMapOverride = "{\"CHEST_1\":{\"lootId\":\"CHEST_1\",\"count\":3,\"isNew\":true}}";
            result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, expected.Loot[0],
                CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0 && api.LegacyLootReads == 0,
                "A stale legacy list must not override a newer map quantity.");
            api.LootMapOverride = "{}";
            result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, expected.Loot[0],
                CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0 && api.LegacyLootReads == 0,
                "An authoritative empty map is not a reason to fall back to a stale legacy list.");
            api.LootMapOverride = "{\"WRONG\":{\"lootId\":\"CHEST_1\",\"count\":2,\"isNew\":true}}";
            result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, expected.Loot[0],
                CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0 && api.LegacyLootReads == 0,
                "Malformed nonempty map identities must not authorize a legacy-list write.");
            api.LootMapOverride = "{\"CHEST_1\":{\"lootId\":\"CHEST_1\",\"type\":\"MATERIAL\",\"count\":2,\"isNew\":true}}";
            result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, expected.Loot[0],
                CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0 && api.LegacyLootReads == 0,
                "Changed loot type invalidates the selected identity even at the same quantity.");
            api.LootMapOverride = "{\"CHEST_1\":{\"lootId\":\"CHEST_1\",\"type\":\"Chest\",\"count\":2,\"isNew\":false}}";
            result = service.ApplyAsync(expected, LeagueLootAction.Acknowledge, expected.Loot[0],
                CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "already" && api.Writes == 0 && api.LegacyLootReads == 0,
                "The map's cleared mark takes precedence over a legacy list that still reports it as new.");
        }

        private static void ValidateLootMarkBatch()
        {
            const string inventory = "[{\"lootId\":\"A\",\"count\":2,\"isNew\":true},{\"lootId\":\"B\",\"count\":1,\"isNew\":true},{\"lootId\":\"C\",\"count\":1,\"isNew\":false}]";
            var api = new LootFixture { UseLootMap = true, LegacyLootUnavailable = true, InventoryOverride = inventory };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = api.Snapshot();
            Require(expected.LootMarkBatch.Select(x => x.LootId).SequenceEqual(new[] { "A", "B" }), "Only known positive new marks enter the batch.");
            api.InventoryOverride = inventory.Replace("\"count\":2", "\"count\":3");
            var result = service.ApplyAsync(expected, LeagueLootAction.AcknowledgeBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Changed inventory invalidates the counted batch.");
            api.InventoryOverride = inventory;
            result = service.ApplyAsync(expected, LeagueLootAction.AcknowledgeBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "marks-batch-confirmed" && result.Detail == "2/2" && api.Writes == 2 &&
                result.Rewards.LootMarkBatch.Length == 0 && result.Rewards.LootUnits == 4 && api.LegacyLootReads == 0,
                "Two scoped DELETE requests clear exactly the two selected marks, not inventory quantities.");
            api = new LootFixture { InventoryOverride = inventory, MarkApplyLimit = 1 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            result = service.ApplyAsync(expected, LeagueLootAction.AcknowledgeBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "marks-batch-unverified" && result.Detail == "1/2" && api.Writes == 2 &&
                result.Rewards.LootMarkBatch.Length == 0 && !result.Rewards.CanAcknowledge(result.Rewards.Loot.Single(x => x.LootId == "B")),
                "Partial completion keeps the unresolved mark unavailable for replay.");
            result = service.ApplyAsync(expected, LeagueLootAction.AcknowledgeBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 2, "An old batch cannot repeat an unresolved write.");
            api = new LootFixture { InventoryOverride = inventory, Apply = false, WriteStatus = 403 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            result = service.ApplyAsync(expected, LeagueLootAction.AcknowledgeBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "marks-batch-unverified" && result.Detail == "0/2" && api.Writes == 1 &&
                result.Rewards.LootMarkBatch.Length == 2, "An explicit rejection and unchanged identity restores intent, without replay.");
            api = new LootFixture { InventoryOverride = inventory, ChangeSecondMarkOnFirstWrite = true };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.AcknowledgeBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "marks-batch-unverified" && result.Detail == "1/2" && api.Writes == 1 &&
                result.Rewards.LootMarkBatch.Single().Count == 3, "Changed second item stops the batch; new intent is required.");

            api = new LootFixture { UseLootMap = true, InventoryOverride = inventory, MarkRegressionRead = 4 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.AcknowledgeBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "marks-batch-unverified" && result.Detail == "1/2" && api.Writes == 2 &&
                result.Rewards.LootMarkBatch.Length == 0 && result.Rewards.LootMarkPending.Contains("A"),
                "Final contradictory same-quantity flag is not reported as fully cleared or immediately replayable.");

            api = new LootFixture { InventoryOverride = inventory, ChangeAccountOnWrite = true };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.AcknowledgeBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "marks-batch-unverified" && result.Rewards == null && api.Writes == 1, "Account change stops the batch.");
            api = new LootFixture { InventoryOverride = "[" + string.Join(",", Enumerable.Range(1, 9).Select(i =>
                "{\"lootId\":\"mark_" + i + "\",\"count\":1,\"isNew\":true}")) + "]" };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            Require(expected.LootMarkBatch.Length == 8, "The explicit batch is bounded.");
            result = service.ApplyAsync(expected, LeagueLootAction.AcknowledgeBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "marks-batch-confirmed" && api.Writes == 8 && result.Rewards.LootMarkBatch.Length == 1, "Remaining mark is available for another click.");
            result = service.ApplyAsync(result.Rewards, LeagueLootAction.AcknowledgeBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "marks-batch-confirmed" && api.Writes == 9 && result.Rewards.LootMarkBatch.Length == 0, "Continuation clears the remaining mark.");

            api = new LootFixture { UseLootMap = true, InventoryOverride = "[" + string.Join(",", Enumerable.Range(1, 501).Select(i =>
                "{\"lootId\":\"item_" + i.ToString("D3") + "\",\"localizedName\":\"item_" + i.ToString("D3") +
                "\",\"count\":1,\"isNew\":" + (i == 501 ? "true" : "false") + "}")) + "]" };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            Require(expected.LootDetailsLimited && expected.Loot.All(x => x.LootId != "item_501") &&
                expected.LootMarkBatch.Single().LootId == "item_501", "Counted batch is not truncated to the display list.");
            result = service.ApplyAsync(expected, LeagueLootAction.AcknowledgeBatch, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "marks-batch-confirmed" && api.Writes == 1 && result.Rewards.LootUnits == 501 &&
                result.Rewards.LootMarkBatch.Length == 0, "Clear the explicitly counted hidden row without consuming inventory.");
        }

        private static string RecipeFixture(int cost = 2, string type = "FORGE", string output = "MATERIAL_1",
            string materials = "\"CHEST_1\"", string requirement = "")
        {
            return "{\"recipeName\":\"FIXTURE_FORGE\",\"contextMenuText\":\"Fixture material\",\"type\":\"" + type +
                "\",\"requirementText\":\"" + requirement + "\",\"slots\":[{\"slotNumber\":0,\"quantity\":" + cost +
                ",\"lootIds\":[" + materials + "]}],\"outputs\":[{\"lootName\":\"" + output + "\",\"quantity\":3}]}";
        }

        private static void ValidateRecipePaging()
        {
            var recipes = Enumerable.Range(1, 101).Select(i => RecipeFixture().Replace("FIXTURE_FORGE", "FORGE_" + i.ToString("D3"))).ToArray();
            var original = "[" + string.Join(",", recipes) + "]";
            var api = new LootFixture { Count = 5, RecipeBody = original };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var data = api.Snapshot();
            data = service.ApplyAsync(data, LeagueLootAction.Recipes, data.Loot[0], CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data.RecipePage == 1 && data.RecipePageCount == 2 && data.Recipes.Length == 100 &&
                data.CanPageRecipes(1) && !data.CanPageRecipes(-1) && !data.RecipeDetailsLimited, "All unique recipes remain accessible.");
            var result = service.ApplyAsync(data, LeagueLootAction.RecipePageNext, null, CancellationToken.None).GetAwaiter().GetResult();
            var late = result.Rewards;
            Require(result.State == "recipes" && late.RecipePage == 2 && late.Recipes.Single().Id == "FORGE_101" &&
                late.CanCraft(1, 2) && !late.CanPageRecipes(1) && api.Writes == 0, "Late-page recipe has the original exact definition and ordinal.");
            api.RecipeBody = "[" + string.Join(",", recipes.Reverse()) + "]";
            result = service.ApplyAsync(late, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Changed page order cannot redirect a craft.");
            api.RecipeBody = original.TrimEnd(']') + "," + recipes[0] + "]";
            result = service.ApplyAsync(late, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "stale" && result.Rewards.RecipeDetailsLimited && !result.Rewards.CanCraft(1, 1) && api.Writes == 0,
                "A duplicate anywhere in the full recipe list blocks writes, even if outside the selected page.");
            api.RecipeBody = original;
            result = service.ApplyAsync(late, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "crafted" && result.Rewards.LootCounts["CHEST_1"] == 3 && api.LastCraftRecipe == "FORGE_101" && api.Writes == 1,
                "The late-page recipe is actually crafted through its exact source-backed request.");
            api.Count = 5; api.OutputCount = 0; api.RecipeBody = "[" + recipes[0] + "]";
            result = service.ApplyAsync(data, LeagueLootAction.RecipePageNext, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "recipes" && result.Rewards.RecipePage == 1 && result.Rewards.RecipePageCount == 1, "Shrink clamps recipe navigation.");
            api.RecipeBody = original;
            data = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Recipes, api.Snapshot().Loot[0], CancellationToken.None).GetAwaiter().GetResult().Rewards;
            Require(data == null, "A foreign snapshot cannot authorize even a recipe read.");

            const string holdings = "[{\"lootId\":\"CHEST_1\",\"lootName\":\"CHEST_NAME\",\"count\":5,\"type\":\"CHEST\"}," +
                "{\"lootId\":\"ALT_1\",\"lootName\":\"ALT_NAME\",\"count\":5,\"type\":\"MATERIAL\"}]";
            var multi = RecipeFixture().Replace("\"lootIds\":[\"CHEST_1\"]", "\"lootIds\":[\"CHEST_1\",\"ALT_1\"]");
            api = new LootFixture { InventoryOverride = holdings, RecipeBody = "[" + multi + "]" };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            data = api.Snapshot();
            data = service.ApplyAsync(data, LeagueLootAction.Recipes, data.Loot.Single(x => x.LootId == "CHEST_1"), CancellationToken.None).GetAwaiter().GetResult().Rewards;
            api.InventoryOverride = holdings.Replace("ALT_NAME", "CHANGED_NAME");
            result = service.ApplyAsync(data, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1,
                new Dictionary<int, int> { { 1, 2 } }).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Identical count and display label cannot authorize a changed alternative material identity.");
        }

        private static void ValidateLootRecipes()
        {
            var api = new LootFixture { Count = 5, RecipeBody = "[" + RecipeFixture() + "]" };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = api.Snapshot();
            var result = service.ApplyAsync(expected, LeagueLootAction.Recipes, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "recipes" && result.Rewards.Recipes.Length == 1 && result.Rewards.CanCraft(1, 2) &&
                !result.Rewards.CanCraft(1, 3) && result.Rewards.Recipes[0].CostPer == 2 && api.Writes == 0,
                "Preview must read the selected item's recipes and calculate a bounded quantity without writing.");
            expected = result.Rewards;
            string path, body;
            Require(LeagueMatchmakingWriteApiClient.TryBuildCraftRequest(expected.Recipes[0], 2, out path, out body) &&
                path == "/lol-loot/v1/recipes/FIXTURE_FORGE/craft?repeat=2" && body == "[\"CHEST_1\"]" &&
                !LeagueMatchmakingWriteApiClient.TryBuildCraftRequest(expected.Recipes[0], 3, out path, out body),
                "Craft request must preserve the actual fixed input ID and explicit bounded repeat.");
            Require(typeof(ILeagueLootCraftWriteApi).IsAssignableFrom(typeof(LeagueMatchmakingWriteApiClient)),
                "Production scoped transport must implement the crafting writer.");
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 2).GetAwaiter().GetResult();
            Require(result.State == "crafted" && api.Writes == 1 && api.LastCraftRepeat == 2 &&
                result.Rewards.LootCounts["CHEST_1"] == 1 && result.Rewards.LootCounts["MATERIAL_1"] == 6,
                "Confirm exact material consumption and outputs after one batch request.");
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 2).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "A spent preview must not be used again.");

            api = new LootFixture { Count = 8, RecipeBody = "[" + RecipeFixture() + "]" };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            expected = service.ApplyAsync(expected, LeagueLootAction.Recipes, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult().Rewards;
            api.RecipeBody = "[" + RecipeFixture(1) + "]";
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "A changed recipe cost must invalidate the preview.");
            api.RecipeBody = "[" + RecipeFixture() + "]";
            api.OutputCount = 1;
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "A changed output balance must invalidate the preview.");
            api.OutputCount = 0; api.Apply = false;
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "craft-unverified" && api.Writes == 1, "HTTP success without exact observed changes must not confirm.");
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "craft-unverified" && api.Writes == 1, "Unresolved spending must not repeat.");
            var preview = api.Snapshot();
            result = service.ApplyAsync(preview, LeagueLootAction.Recipes, preview.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "craft-unverified" && !result.Rewards.CanCraft(1, 1) && api.Writes == 1,
                "Unresolved craft must disable the visible actions even after refreshing the preview.");
            api.Count = 6; api.OutputCount = 3;
            preview = api.Snapshot();
            result = service.ApplyAsync(preview, LeagueLootAction.Recipes, preview.Loot.Single(x => x.LootId == "CHEST_1"),
                CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "recipes" && result.Rewards.CanCraft(1, 1) && api.Writes == 1,
                "A later exact observed outcome may reconcile the unresolved request.");

            bool limited;
            var inventory = api.Snapshot();
            var rows = LeagueRewardsOverviewService.ParseRecipes(Bytes("[" + RecipeFixture(materials: "\"CHEST_1\",\"MATERIAL_2\"") + "]"),
                inventory, "CHEST_1", out limited);
            Require(!limited && rows.Length == 1 && rows[0].MaxRepeat == 3 && rows[0].SlotIds[0] == "CHEST_1", "A source-compatible explicit material choice must be writable.");
            var multi = "[{\"recipeName\":\"FIXTURE_MULTI\",\"type\":\"FORGE\",\"requirementText\":\"\",\"slots\":[" +
                "{\"slotNumber\":1,\"quantity\":1,\"lootIds\":[\"MATERIAL_1\"]}," +
                "{\"slotNumber\":0,\"quantity\":2,\"lootIds\":[\"CHEST_1\"]}]," +
                "\"outputs\":[{\"lootName\":\"MATERIAL_2\",\"quantity\":3}]}]";
            rows = LeagueRewardsOverviewService.ParseRecipes(Bytes(multi), inventory, "CHEST_1", out limited);
            Require(!limited && rows.Length == 1 && rows[0].MaxRepeat == 3 &&
                LeagueMatchmakingWriteApiClient.TryBuildCraftRequest(rows[0], 2, out path, out body) &&
                body == "[\"MATERIAL_1\",\"CHEST_1\"]", "Use wire-array order rather than sorting by slotNumber.");
            rows = LeagueRewardsOverviewService.ParseRecipes(Bytes(multi.Replace("\"slotNumber\":1", "\"slotNumber\":0")),
                inventory, "CHEST_1", out limited);
            Require(rows[0].MaxRepeat == 0, "Ambiguous slot numbers must remain preview-only.");
            rows = LeagueRewardsOverviewService.ParseRecipes(Bytes("[" + RecipeFixture(type: "UPGRADE") + "]"),
                inventory, "CHEST_1", out limited);
            Require(rows.Length == 1 && rows[0].MaxRepeat == 1 && rows[0].ReceiptDriven, "Upgrade uses a single receipt-driven transaction.");
            rows = LeagueRewardsOverviewService.ParseRecipes(Bytes("[" + RecipeFixture(output: "LOOTTABLE_random") + "]"),
                inventory, "CHEST_1", out limited);
            Require(rows.Length == 1 && rows[0].MaxRepeat == 1 && rows[0].ReceiptDriven,
                "Explicit table-only FORGE must use a single receipt-driven transaction.");
            rows = LeagueRewardsOverviewService.ParseRecipes(Bytes("[" + RecipeFixture(requirement: "Locked") + "]"),
                inventory, "CHEST_1", out limited);
            Require(rows.Length == 1 && rows[0].MaxRepeat == 0, "Explicit recipe requirements must block writing.");
            rows = LeagueRewardsOverviewService.ParseRecipes(Bytes("[" + RecipeFixture() + "," + RecipeFixture() + "]"),
                inventory, "CHEST_1", out limited);
            Require(limited && rows.Length == 1 && rows[0].MaxRepeat == 0, "Duplicate recipe identity must block writing.");
            api.Count = 1000; inventory = api.Snapshot();
            rows = LeagueRewardsOverviewService.ParseRecipes(Bytes("[" + RecipeFixture() + "]"), inventory, "CHEST_1", out limited);
            Require(rows[0].MaxRepeat == LeagueRewardsOverviewService.MaxCraftRepeat, "Craft quantity must be bounded independently of inventory.");
            api = new LootFixture { Count = 5, RecipeBody = "[" + RecipeFixture() + "]", ChangeAccountOnWrite = true };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            expected = service.ApplyAsync(expected, LeagueLootAction.Recipes, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "craft-unverified" && result.Rewards == null && api.Writes == 1,
                "A changed account after crafting must not publish another account's inventory.");
        }

        private static void ValidateForcedMaximumForge()
        {
            var body = "[" + RecipeFixture().Replace("FIXTURE_FORGE", "MATERIAL_key_fragment_forge") + "]";
            var api = new LootFixture { Count = 75, RecipeBody = body };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = api.Snapshot();
            expected = service.ApplyAsync(expected, LeagueLootAction.Recipes, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult().Rewards;
            var plan = expected.Recipes.Single();
            string path, wire;
            Require(plan.ForceMaximum && plan.MaxRepeat == 37 && !expected.CanCraft(1, 20) && expected.CanCraft(1, 37) &&
                !LeagueMatchmakingWriteApiClient.TryBuildCraftRequest(plan, 20, out path, out wire) &&
                LeagueMatchmakingWriteApiClient.TryBuildCraftRequest(plan, 37, out path, out wire) &&
                path == "/lol-loot/v1/recipes/MATERIAL_key_fragment_forge/craft?repeat=37" && wire == "[\"CHEST_1\"]",
                "Only the exact full key-fragment repeat may pass, including amounts beyond the ordinary cap.");
            var partial = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 20).GetAwaiter().GetResult();
            Require(partial.State == "stale" && api.Writes == 0, "A forced-maximum preview cannot authorize a partial craft.");
            api.Count = 77;
            var stale = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 37).GetAwaiter().GetResult();
            Require(stale.State == "stale" && api.Writes == 0, "Changing the maximum invalidates the user's selected plan.");
            api.Count = 75;
            var result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 37).GetAwaiter().GetResult();
            Require(result.State == "crafted" && api.Writes == 1 && api.LastCraftRepeat == 37 &&
                result.Rewards.LootCounts["CHEST_1"] == 1 && result.Rewards.LootCounts["MATERIAL_1"] == 111,
                "A full forge must confirm the exact remaining fragments and resulting units.");

            bool limited;
            var capped = new LootFixture { Count = 75, OutputCount = int.MaxValue - 1 };
            var rows = LeagueRewardsOverviewService.ParseRecipes(Bytes(body), capped.Snapshot(), "CHEST_1", out limited);
            Require(rows.Single().MaxRepeat == 0, "Do not silently truncate a forced-maximum craft when output capacity is insufficient.");
            rows = LeagueRewardsOverviewService.ParseRecipes(Bytes(body.Replace("\"CHEST_1\"", "\"CHEST_1\",\"ALT\"")),
                capped.Snapshot(), "CHEST_1", out limited);
            Require(rows.Single().MaxRepeat == 0, "An unexpected variable key-fragment recipe remains preview-only.");
            rows = LeagueRewardsOverviewService.ParseRecipes(Bytes(body.Replace("\"type\":\"FORGE\"", "\"type\":\"OPEN\"")),
                capped.Snapshot(), "CHEST_1", out limited);
            Require(rows.Single().MaxRepeat == 0, "Contradictory type cannot change the special recipe into a regular craft.");
            rows = LeagueRewardsOverviewService.ParseRecipes(Bytes(body.Replace("MATERIAL_key_fragment_forge", "OTHER_FORGE")),
                api.Snapshot(), "CHEST_1", out limited);
            Require(!rows.Single().ForceMaximum, "The rule applies to the exact source recipe identity only.");
        }

        private static void ValidateFreeSlotPicker()
        {
            var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
            var materials = Enumerable.Range(1, 150).Select(i => "ALT_" + i.ToString("D3")).ToArray();
            var inventoryRows = materials.Select(id => new { lootId = id, lootName = id, localizedName = id, count = 4, type = "MATERIAL" })
                .Concat(new[] { new { lootId = "CHEST_1", lootName = "CHEST_1", localizedName = "Chest", count = 10, type = "CHEST" },
                    new { lootId = "MATERIAL_1", lootName = "MATERIAL_1", localizedName = "Output", count = 0, type = "MATERIAL" } }).ToArray();
            var inventoryText = serializer.Serialize(inventoryRows);
            var recipeText = serializer.Serialize(new[] { new { recipeName = "FIXTURE_FREE", type = "FORGE", requirementText = "",
                slots = new[] { new { slotNumber = 2, quantity = 2, lootIds = materials },
                    new { slotNumber = 1, quantity = 1, lootIds = materials },
                    new { slotNumber = 0, quantity = 1, lootIds = new[] { "CHEST_1" } } },
                outputs = new[] { new { lootName = "MATERIAL_1", quantity = 3 } } } });
            var snapshot = LeagueRewardsOverviewService.Parse(Bytes(inventoryText), Bytes("[]"));
            var recipes = LeagueRewardsOverviewService.ParseRecipes(Bytes(recipeText), snapshot, "CHEST_1", out var limited);
            Require(!limited && recipes.Length == 1 && recipes[0].SlotChoices[0].Length == 150 && recipes[0].SlotChoices[1].Length == 150,
                "Do not enumerate or truncate 22500 possible combinations into the recipe list.");
            var replaceable = LeagueRewardsOverviewService.ParseRecipes(Bytes("[" +
                RecipeFixture(5, materials: "\"ALT_001\",\"CHEST_1\"") + "]"), snapshot, "ALT_001", out limited);
            Require(replaceable.Length == 1 && replaceable[0].SlotIds.SequenceEqual(new[] { "CHEST_1" }) &&
                replaceable[0].MaxRepeat == 2, "The discovered recipe may use an alternate legal material when the discovery item has insufficient quantity.");
            var selected = new Dictionary<int, int> { { 1, 150 }, { 2, 150 }, { 3, 1 } };
            var plan = LeagueRewardsOverviewService.SelectSlotPlan(recipes[0], snapshot, selected);
            Require(plan != null && plan.MaxRepeat == 1 && plan.Inputs["ALT_150"] == 3 && plan.Inputs["CHEST_1"] == 1 &&
                plan.SlotIds.SequenceEqual(new[] { "ALT_150", "ALT_150", "CHEST_1" }),
                "Shared material quantity must aggregate across slots in source wire order.");
            var different = new Dictionary<int, int> { { 1, 149 }, { 2, 150 }, { 3, 1 } };
            var alternative = LeagueRewardsOverviewService.SelectSlotPlan(recipes[0], snapshot, different);
            Require(alternative.MaxRepeat == 2 &&
                LeagueRewardsOverviewService.SelectSlotPlan(recipes[0], snapshot, new Dictionary<int, int> { { 1, 150 }, { 2, 1 } }) == null &&
                LeagueRewardsOverviewService.SelectSlotPlan(recipes[0], snapshot, new Dictionary<int, int> { { 1, 151 }, { 2, 1 }, { 3, 1 } }) == null,
                "Reject incomplete and out-of-range choices, recompute repeat by aggregate inventory.");
            var api = new LootFixture { InventoryOverride = inventoryText, RecipeBody = recipeText };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = api.Snapshot();
            var result = service.ApplyAsync(expected, LeagueLootAction.Recipes, expected.Loot.Single(x => x.LootId == "CHEST_1"),
                CancellationToken.None).GetAwaiter().GetResult();
            expected = result.Rewards;
            Require(expected.Recipes.Length == 1 && expected.Recipes[0].HasSlotPicker && api.Writes == 0,
                "Catalog preview must not spend.");
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Cannot submit an unselected catalog.");
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 2, selected).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Reject over-consumption of shared material.");
            api.InventoryOverride = serializer.Serialize(inventoryRows.Where(x => x.lootId != "ALT_001").ToArray());
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1, selected).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Option index drift cannot select another material.");
            api.InventoryOverride = inventoryText;
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1, selected).GetAwaiter().GetResult();
            Require(result.State == "crafted" && api.Writes == 1 && result.Rewards.LootCounts["ALT_150"] == 1 &&
                result.Rewards.LootCounts["ALT_149"] == 4 && result.Rewards.LootCounts["CHEST_1"] == 9 &&
                result.Rewards.LootCounts["MATERIAL_1"] == 3, "Only the chosen ordered materials are consumed.");
        }

        private static void ValidateBlueWallet()
        {
            const string config = "{\"currenciesUsingCapWallets\":[\"CURRENCY_champion\"]}";
            Require(LeagueRewardsOverviewService.ReadBlueWalletMode(Bytes(config)) == true &&
                LeagueRewardsOverviewService.ReadBlueWalletMode(Bytes("{\"currenciesUsingCapWallets\":[]}")) == false &&
                LeagueRewardsOverviewService.ReadBlueWalletMode(Bytes("{\"currenciesUsingCapWallets\":false}")) == null,
                "Use explicit wallet configuration rather than assuming blue essence is a loot balance.");
            var snapshot = LeagueRewardsOverviewService.Parse(Bytes("[{\"lootId\":\"CURRENCY_champion\",\"lootName\":\"CURRENCY_champion\",\"count\":1,\"type\":\"CURRENCY\"}]"), Bytes("[]"));
            Require(LeagueRewardsOverviewService.ApplyBlueWallet(snapshot, Bytes("{\"lol_blue_essence\":500}")) &&
                snapshot.LootCounts["CURRENCY_champion"] == 500 && snapshot.LootUnits == 500 &&
                snapshot.LootRows["CURRENCY_champion"].LootName == "CURRENCY_champion", "Wallet replaces stale map balance, not adds to it.");
            Require(!LeagueRewardsOverviewService.ApplyBlueWallet(snapshot, Bytes("{\"lol_blue_essence\":-1}")), "Malformed wallet balance is not zero.");
            var api = new LootFixture { Count = 5, RecipeBody = "[" + RecipeFixture(1, "FORGE", "CURRENCY_champion") + "]",
                CurrencyConfig = config, BlueWallet = 10 };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = api.Snapshot();
            var result = service.ApplyAsync(expected, LeagueLootAction.Recipes, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "recipes" && result.Rewards.BlueWalletMode == true &&
                result.Rewards.LootCounts["CURRENCY_champion"] == 10 && api.Writes == 0, "Explicit preview reads the current wallet.");
            expected = result.Rewards;
            api.BlueWallet = 11;
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Wallet drift invalidates selected recipe.");
            api.BlueWallet = 10;
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "crafted" && api.Writes == 1 && result.Rewards.LootCounts["CURRENCY_champion"] == 13 &&
                result.Rewards.LootCounts["CHEST_1"] == 4, "Read back actual wallet gain independently of loot-map balance.");
            api.BlueWallet = -1;
            expected = api.Snapshot();
            result = service.ApplyAsync(expected, LeagueLootAction.Recipes, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "recipe-unavailable" && result.Rewards.WalletBalanceUnavailable && result.Rewards.LootCounts == null,
                "Configured but unavailable wallet must not authorize spending.");
            api.BlueWallet = 10; api.CurrencyConfig = "{\"currenciesUsingCapWallets\":false}";
            result = service.ApplyAsync(api.Snapshot(), LeagueLootAction.Recipes, api.Snapshot().Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            // The selected row belongs to a different snapshot, so this must not even start a transaction.
            Require(result.State == "stale" && api.Writes == 1, "Reject a selection from another snapshot.");
            expected = api.Snapshot();
            result = service.ApplyAsync(expected, LeagueLootAction.Recipes, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "recipe-unavailable" && result.Rewards.WalletBalanceUnavailable && api.Writes == 1,
                "Malformed nonempty currency configuration must not silently fall back to stale balances.");
        }

        private static void ValidateCraftReceiptsAndMap()
        {
            const string map = "{\"CHEST_1\":{\"lootId\":\"CHEST_1\",\"lootName\":\"CHEST_NAME\",\"itemDesc\":\"Fixture chest\",\"count\":30,\"type\":\"CHEST\"}," +
                "\"ALT_A\":{\"lootId\":\"ALT_A\",\"lootName\":\"A\",\"count\":2,\"type\":\"MATERIAL\"}," +
                "\"ALT_B\":{\"lootId\":\"ALT_B\",\"lootName\":\"B\",\"count\":5,\"type\":\"MATERIAL\"}}";
            var inventory = LeagueRewardsOverviewService.Parse(Bytes(map), Bytes("[]"));
            Require(inventory.LootCounts["CHEST_1"] == 30 && inventory.LootRows["CHEST_1"].Name == "Fixture chest",
                "Read official keyed loot map and its itemDesc label.");
            Require(!LeagueRewardsOverviewService.Parse(Bytes(map.Replace("\"ALT_A\":", "\"BAD\":")), Bytes("[]")).LootAvailable,
                "Mismatched map key cannot authorize inventory actions.");
            const string recipe = "{\"recipeName\":\"CHEST_OPEN\",\"type\":\"OPEN\",\"requirementText\":\"\",\"singleOpen\":false," +
                "\"slots\":[{\"slotNumber\":1,\"quantity\":1,\"lootIds\":[\"ALT_A\",\"ALT_B\"]},{\"slotNumber\":0,\"quantity\":2,\"lootIds\":[\"CHEST_1\"]}]}";
            bool limited;
            var options = LeagueRewardsOverviewService.ParseRecipes(Bytes("[" + recipe + "]"), inventory, "CHEST_1", out limited);
            Require(!limited && options.Length == 1 && options[0].HasSlotPicker && options[0].SlotChoices[0].Length == 2,
                "One source recipe contains both explicit slot choices.");
            var first = LeagueRewardsOverviewService.SelectSlotPlan(options[0], inventory, new Dictionary<int, int> { { 1, 1 }, { 2, 1 } });
            var second = LeagueRewardsOverviewService.SelectSlotPlan(options[0], inventory, new Dictionary<int, int> { { 1, 2 }, { 2, 1 } });
            Require(first.SlotIds.SequenceEqual(new[] { "ALT_A", "CHEST_1" }) &&
                second.SlotIds.SequenceEqual(new[] { "ALT_B", "CHEST_1" }) && first.MaxRepeat == 2 && second.MaxRepeat == 5,
                "Selected choices preserve source array order and actual material cap.");
            string path, body;
            Require(!LeagueMatchmakingWriteApiClient.TryBuildCraftRequest(options[0], 1, out path, out body) &&
                LeagueMatchmakingWriteApiClient.TryBuildCraftRequest(second, 5, out path, out body) &&
                body == "[\"ALT_B\",\"CHEST_1\"]", "Only a complete chosen slot plan may serialize.");
            var many = LeagueRewardsOverviewService.ParseRecipes(Bytes("[" + RecipeFixture(1, "OPEN", "LOOTTABLE_random") + "]"),
                inventory, "CHEST_1", out limited);
            Require(many[0].MaxRepeat == 10 && many[0].ReceiptDriven, "Official open-multiple cap.");
            var single = LeagueRewardsOverviewService.ParseRecipes(Bytes("[" + RecipeFixture(1, "OPEN").Replace("FIXTURE_FORGE", "CHEST_222_OPEN") + "]"),
                inventory, "CHEST_1", out limited);
            Require(single[0].MaxRepeat == 1 && !LeagueMatchmakingWriteApiClient.TryBuildCraftRequest(single[0], 2, out path, out body),
                "Source single-open exclusion applies at transport.");
            var reroll = LeagueRewardsOverviewService.ParseRecipes(Bytes("[" + recipe.Replace("OPEN", "REROLL") + "]"), inventory, "CHEST_1", out limited);
            Require(reroll.Length == 1 && reroll[0].HasSlotPicker && reroll[0].MaxRepeat == 1 && reroll[0].ReceiptDriven,
                "Re-roll consumes only a single explicit selection.");
            const string receipt = "{\"added\":[{\"deltaCount\":4,\"playerLoot\":{\"lootId\":\"MATERIAL_1\",\"lootName\":\"MATERIAL_1\",\"itemDesc\":\"Actual reward\"}}]," +
                "\"redeemed\":[{\"deltaCount\":1,\"playerLoot\":{\"lootId\":\"SKIN_1\",\"lootName\":\"SKIN_1\",\"itemDesc\":\"Auto reward\"}}]}";
            Dictionary<string, long> gained; string detail;
            Require(LeagueRewardsOverviewService.TryReadCraftReceipt(Bytes(receipt), many[0], 2, out gained, out detail) &&
                gained.Count == 1 && gained["MATERIAL_1"] == 4 && detail.Contains("Auto reward") && detail.Contains("自动兑换回执") &&
                !LeagueRewardsOverviewService.TryReadCraftReceipt(Bytes("{}"), many[0], 2, out gained, out detail) &&
                !LeagueRewardsOverviewService.TryReadCraftReceipt(Bytes(receipt.Replace("\"deltaCount\":4", "\"deltaCount\":0")), many[0], 2, out gained, out detail),
                "Actual added gains and auto-redeemed receipts are distinct; malformed or empty results are not confirmation.");
            var api = new LootFixture { Count = 5, RecipeBody = "[" + RecipeFixture(1, "OPEN", "LOOTTABLE_random") + "]",
                CraftReceiptBody = receipt, CraftOutputUnits = 2 };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = api.Snapshot();
            expected = service.ApplyAsync(expected, LeagueLootAction.Recipes, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult().Rewards;
            var result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 2).GetAwaiter().GetResult();
            Require(result.State == "craft-receipt" && result.Message.Contains("Actual reward") &&
                result.Rewards.LootCounts["CHEST_1"] == 3 && result.Rewards.LootCounts["MATERIAL_1"] == 4 && api.Writes == 1,
                "Random results require actual receipt and exact inventory changes.");
            api = new LootFixture { Count = 5, RecipeBody = "[" + RecipeFixture(1, "OPEN", "LOOTTABLE_random") + "]",
                CraftReceiptBody = "{}", CraftOutputUnits = 2 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            expected = service.ApplyAsync(expected, LeagueLootAction.Recipes, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 2).GetAwaiter().GetResult();
            Require(result.State == "craft-receipt-unverified" && result.Rewards.SpendingBlocked && api.Writes == 1,
                "Input decrement without a valid reward receipt must leave spending unresolved.");
            var reopened = api.Snapshot();
            result = service.ApplyAsync(reopened, LeagueLootAction.Recipes, reopened.Loot.Single(x => x.LootId == "CHEST_1"), CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "craft-unverified" && api.Writes == 1, "Unverified random craft cannot be replayed after reopening.");
            var randomForge = "[" + RecipeFixture(1, "FORGE", "LOOTTABLE_random") + "]";
            var random = LeagueRewardsOverviewService.ParseRecipes(Bytes(randomForge), inventory, "CHEST_1", out limited).Single();
            Require(random.ReceiptDriven && random.MaxRepeat == 1 &&
                LeagueMatchmakingWriteApiClient.TryBuildCraftRequest(random, 1, out path, out body) &&
                !LeagueMatchmakingWriteApiClient.TryBuildCraftRequest(random, 2, out path, out body) &&
                !LeagueRewardsOverviewService.TryReadCraftReceipt(Bytes(receipt.Replace("MATERIAL_1", "LOOTTABLE_random")), random, 1, out gained, out detail),
                "A random forge is a single explicit transaction and a loot table is never a concrete receipt item.");
            var mixedForge = randomForge.Replace("{\"lootName\":\"LOOTTABLE_random\",\"quantity\":3}",
                "{\"lootName\":\"LOOTTABLE_random\",\"quantity\":3},{\"lootName\":\"MATERIAL_1\",\"quantity\":2}");
            var mixed = LeagueRewardsOverviewService.ParseRecipes(Bytes(mixedForge), inventory, "CHEST_1", out limited).Single();
            Require(mixed.ReceiptDriven && mixed.ReceiptAllowsAdditionalOutputs && mixed.MaxRepeat == 1 &&
                mixed.ReceiptOutputs["MATERIAL_1"] == 2 && mixed.Description.Contains("随机奖励") &&
                LeagueMatchmakingWriteApiClient.TryBuildCraftRequest(mixed, 1, out path, out body) &&
                LeagueRewardsOverviewService.TryReadCraftReceipt(Bytes(receipt), mixed, 1, out gained, out detail) &&
                gained["MATERIAL_1"] == 4 &&
                !LeagueRewardsOverviewService.TryReadCraftReceipt(Bytes(receipt.Replace("\"deltaCount\":4", "\"deltaCount\":1")), mixed, 1, out gained, out detail) &&
                !LeagueRewardsOverviewService.TryReadCraftReceipt(Bytes(receipt.Replace("MATERIAL_1", "OTHER_MATERIAL")), mixed, 1, out gained, out detail),
                "A mixed forge requires its named minimum in concrete receipts, allowing additional random results.");
            const string aliasReceipt = "{\"added\":[{\"deltaCount\":1,\"playerLoot\":{\"lootId\":\"MATERIAL_1\",\"lootName\":\"MATERIAL_1\"}}]," +
                "\"redeemed\":[{\"deltaCount\":1,\"playerLoot\":{\"lootId\":\"ALIAS_1\",\"lootName\":\"MATERIAL_1\"}}]}";
            const string repeatedReceipt = "{\"added\":[{\"deltaCount\":1,\"playerLoot\":{\"lootId\":\"MATERIAL_1\",\"lootName\":\"MATERIAL_1\"}}," +
                "{\"deltaCount\":1,\"playerLoot\":{\"lootId\":\"MATERIAL_1\",\"lootName\":\"MATERIAL_1\"}}]}";
            Require(!LeagueRewardsOverviewService.TryReadCraftReceipt(Bytes(aliasReceipt), mixed, 1, out gained, out detail) &&
                LeagueRewardsOverviewService.TryReadCraftReceipt(Bytes(repeatedReceipt), mixed, 1, out gained, out detail) &&
                gained["MATERIAL_1"] == 2,
                "Different inventory IDs cannot satisfy the same named minimum; repeated deltas of one exact identity can aggregate.");
            foreach (var malformedMixed in new[] {
                mixedForge.Replace("\"quantity\":2}", "\"quantity\":0}"),
                mixedForge.Replace("\"lootName\":\"MATERIAL_1\"", "\"lootName\":\"LOOTTABLE_random\"")
            })
                Require(LeagueRewardsOverviewService.ParseRecipes(Bytes(malformedMixed), inventory, "CHEST_1", out limited).Single().MaxRepeat == 0,
                    "Malformed mixed outputs remain non-writable.");
            api = new LootFixture { Count = 5, RecipeBody = mixedForge, CraftReceiptBody = receipt, CraftOutputUnits = 4 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            expected = service.ApplyAsync(expected, LeagueLootAction.Recipes, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "craft-receipt" && api.Writes == 1 && result.Rewards.LootCounts["CHEST_1"] == 4 &&
                result.Rewards.LootCounts["MATERIAL_1"] == 4, "Mixed forge verifies actual receipt and balance, not a predicted table reward.");
            api = new LootFixture { Count = 5, RecipeBody = mixedForge,
                CraftReceiptBody = receipt.Replace("\"deltaCount\":4", "\"deltaCount\":1"), CraftOutputUnits = 1 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            expected = service.ApplyAsync(expected, LeagueLootAction.Recipes, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "craft-receipt-unverified" && result.Rewards.SpendingBlocked && api.Writes == 1,
                "Missing declared named output stays unresolved even when input and reported actual balance changed.");
            var empty = randomForge.Replace("[{\"lootName\":\"LOOTTABLE_random\",\"quantity\":3}]", "[]");
            Require(LeagueRewardsOverviewService.ParseRecipes(Bytes(empty), inventory, "CHEST_1", out limited).Single().ReceiptDriven,
                "An explicit empty output list uses the flexible crafter's reveal path.");
            var malformed = randomForge.Replace("\"quantity\":3", "\"quantity\":0");
            Require(LeagueRewardsOverviewService.ParseRecipes(Bytes(malformed), inventory, "CHEST_1", out limited).Single().MaxRepeat == 0,
                "Malformed output definitions must not become random by accident.");
            api = new LootFixture { Count = 5, RecipeBody = randomForge, CraftReceiptBody = receipt, CraftOutputUnits = 4 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            expected = service.ApplyAsync(expected, LeagueLootAction.Recipes, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "craft-receipt" && api.Writes == 1 && result.Rewards.LootCounts["CHEST_1"] == 4 &&
                result.Rewards.LootCounts["MATERIAL_1"] == 4, "Random forge confirms the receipt and actual balances.");
            api = new LootFixture { Count = 5, RecipeBody = randomForge, CraftReceiptBody = "{}", CraftOutputUnits = 4 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            expected = service.ApplyAsync(expected, LeagueLootAction.Recipes, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult().Rewards;
            result = service.ApplyAsync(expected, LeagueLootAction.Craft, null, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(result.State == "craft-receipt-unverified" && result.Rewards.SpendingBlocked && api.Writes == 1,
                "Missing random forge receipt cannot authorize a second spend.");
            var upgrade = LeagueRewardsOverviewService.ParseRecipes(Bytes("[" + RecipeFixture(1, "UPGRADE", "SKIN_1").Replace("\"quantity\":3", "\"quantity\":1") + "]"),
                inventory, "CHEST_1", out limited);
            Require(upgrade[0].ReceiptDriven && upgrade[0].MaxRepeat == 1 &&
                LeagueRewardsOverviewService.TryReadCraftReceipt(Bytes("{\"redeemed\":[{\"deltaCount\":1,\"playerLoot\":{\"lootId\":\"SKIN_1\",\"lootName\":\"SKIN_1\"}}]}"), upgrade[0], 1, out gained, out detail) &&
                gained.Count == 0 && !LeagueRewardsOverviewService.TryReadCraftReceipt(Bytes(receipt), upgrade[0], 1, out gained, out detail),
                "Upgrade receipt must match its declared output, and auto-redemption is not an inventory gain.");
        }

        private static void ValidateLootRedeem()
        {
            string method, path;
            Require(LeagueMatchmakingWriteApiClient.TryBuildLootRequest(LeagueLootAction.Redeem, "SKIN_NAME", out method, out path) &&
                method == "POST" && path == "/lol-loot/v1/player-loot/SKIN_NAME/redeem" &&
                !LeagueMatchmakingWriteApiClient.TryBuildLootRequest(LeagueLootAction.Redeem, "skin/name", out method, out path),
                "Direct redemption must use a scoped bodyless request with the actual loot name.");
            var api = new RedeemFixture();
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = api.Snapshot();
            Require(expected.CanRedeem(expected.Loot[0]), "Only an explicit permanent zero-essence redeemable item may be selected.");
            var result = service.ApplyAsync(expected, LeagueLootAction.Redeem, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "redeemed" && api.Writes == 1 && api.LastName == "SKIN_NAME" &&
                result.Rewards.LootUnits == 0 && result.Rewards.Loot.Length == 0 &&
                result.Rewards.LootRows["SKIN_ID"].Ownership == "OWNED" && api.DetailReads == 1,
                "A last-item redemption must verify the actual identity, delta and targeted zero-count ownership.");
            result = service.ApplyAsync(expected, LeagueLootAction.Redeem, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "Do not redeem a consumed preview again.");

            api = new RedeemFixture { Count = 2, IncludeZero = true, WrongDelta = true };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            result = service.ApplyAsync(expected, LeagueLootAction.Redeem, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "redeem-observed" && result.Rewards.LootUnits == 1 && api.Writes == 1,
                "Ownership and quantity alone must not confirm the mismatched redemption receipt.");
            api = new RedeemFixture { Apply = false };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            result = service.ApplyAsync(expected, LeagueLootAction.Redeem, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "redeem-unverified" && result.Rewards.SpendingBlocked && !result.Rewards.CanRedeem(result.Rewards.Loot[0]),
                "An unchanged inventory must block further spending despite a successful response.");
            result = service.ApplyAsync(expected, LeagueLootAction.Redeem, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "redeem-unverified" && api.Writes == 1, "Uncertain redemption must not be retried.");
            var reopened = api.Snapshot();
            service.MarkSpendingState(reopened);
            Require(reopened.SpendingBlocked && !reopened.CanRedeem(reopened.Loot[0]),
                "Reopening the reward view must not re-enable unresolved spending.");
            reopened.Recipes = new[] { new LeagueLootRecipe { MaxRepeat = 1 } };
            Require(!reopened.CanCraft(1, 1), "An unresolved redemption must also block crafting.");
            api.Count = 0; api.Ownership = "OWNED";
            result = service.ApplyAsync(expected, LeagueLootAction.Refresh, null, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "refreshed" && !result.Rewards.SpendingBlocked && api.Writes == 2,
                "An exact later readback may resolve the pending redemption.");
            api = new RedeemFixture { HideDetail = true };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            result = service.ApplyAsync(expected, LeagueLootAction.Redeem, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "redeem-unverified" && result.Rewards.SpendingBlocked,
                "Disappearance of the last item alone does not establish ownership.");
            api = new RedeemFixture { ChangeAccount = true };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            result = service.ApplyAsync(expected, LeagueLootAction.Redeem, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "redeem-unverified" && result.Rewards == null && api.Writes == 1,
                "Never publish another account's asset state after redemption.");

            api = new RedeemFixture { Rental = true };
            expected = api.Snapshot();
            Require(!expected.CanRedeem(expected.Loot[0]), "Rental inventory cannot be permanently redeemed.");
            api.Rental = false; api.UpgradeCost = 100;
            expected = api.Snapshot();
            Require(!expected.CanRedeem(expected.Loot[0]), "Essence-consuming upgrade cannot be a direct redemption.");
            api.UpgradeCost = 0; api.DuplicateName = true;
            expected = api.Snapshot();
            Require(expected.Loot.All(x => !expected.CanRedeem(x)), "Ambiguous loot names must never be writable.");
            api.DuplicateName = false; expected = api.Snapshot(); api.Count = 2;
            service = new LeagueLootActionService(api, api, () => api.Owner);
            result = service.ApplyAsync(expected, LeagueLootAction.Redeem, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Changed quantity must invalidate the preview.");
        }

        private static void ValidateRentalRedeem()
        {
            var api = new RedeemFixture { Rental = true, RentalEligible = true, RentalSeconds = 604800, UpgradeCost = 100 };
            var service = new LeagueLootActionService(api, api, () => api.Owner);
            var expected = api.Snapshot();
            Require(expected.CanRedeem(expected.Loot[0]) && expected.Loot[0].RentalRedeemable &&
                !expected.Loot[0].PermanentRedeemable && expected.Loot[0].Reward == "7 天",
                "Rental selection must disclose its duration and distinguish rental from permanent upgrade.");
            var result = service.ApplyAsync(expected, LeagueLootAction.Redeem, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "rented" && api.Writes == 1 && api.MenuReads == 1 && api.DetailReads == 1 &&
                result.Rewards.LootRows["SKIN_ID"].RedeemStatus == "ALREADY_RENTED" &&
                result.Rewards.LootRows["SKIN_ID"].Ownership == "NONE",
                "Rental requires a fresh enabled menu, exact receipt and zero-count rental status, not permanent ownership.");

            api = new RedeemFixture { Rental = true, RentalEligible = true, RentalGames = 3, RentalSeconds = 604800, Count = 2 };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            Require(expected.Loot[0].Reward == "3 局", "Source uses game-count duration before time duration.");
            api.MenuEnabled = false;
            result = service.ApplyAsync(expected, LeagueLootAction.Redeem, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "rent-unavailable" && api.Writes == 0, "Disabled official rental action must not be sent.");
            api.MenuEnabled = true; api.MenuEssenceQuantity = -20;
            result = service.ApplyAsync(expected, LeagueLootAction.Redeem, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "rent-unavailable" && api.Writes == 0, "Do not charge an unexpected rental currency cost.");
            api.MenuEssenceQuantity = 0; api.RentalGames = 4;
            result = service.ApplyAsync(expected, LeagueLootAction.Redeem, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Changed rental duration invalidates the selected item.");
            api.RentalGames = 3; api.WrongDelta = true;
            result = service.ApplyAsync(expected, LeagueLootAction.Redeem, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "rent-observed" && api.Writes == 1 && result.Rewards.LootUnits == 1 &&
                !result.Rewards.CanRedeem(result.Rewards.Loot[0]), "An observed rental is not a confirmed receipt or a second rental.");
            api = new RedeemFixture { Rental = true, RentalEligible = true, RentalSeconds = 86400, HideDetail = true };
            service = new LeagueLootActionService(api, api, () => api.Owner);
            expected = api.Snapshot();
            result = service.ApplyAsync(expected, LeagueLootAction.Redeem, expected.Loot[0], CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "redeem-unverified" && result.Rewards.SpendingBlocked && api.Writes == 1,
                "Disappearance without targeted rental status leaves the shared spend fence active.");
            Require(!LeagueRewardsOverviewService.HasRentalAction(Bytes("[{\"actionType\":\"redeem_rental\",\"enabled\":true},{\"actionType\":\"redeem_rental\",\"enabled\":true}]")) &&
                !LeagueRewardsOverviewService.HasRentalAction(Bytes("[{\"actionType\":\"redeem_rental\",\"enabled\":true,\"essenceType\":\"CURRENCY_cosmetic\"}]")) &&
                LeagueRewardsOverviewService.HasRentalAction(Bytes("[{\"actionType\":\"redeem_rental\",\"enabled\":true}]")),
                "Require one enabled, explicitly free or currency-free rental menu entry.");
        }

        private sealed class RedeemFixture : ILeagueClientApi, ILeagueLootWriteApi
        {
            internal LeagueClientSession Owner = new LeagueClientSession("LeagueClientUx", 42, 5001, "fixture",
                "https", "smoke", "HN1", "TENCENT");
            internal string Account = "fixture-account", Ownership = "NONE", LastName;
            internal int Count = 1, UpgradeCost, Writes, DetailReads, MenuReads, MenuEssenceQuantity, RentalGames = -1, RentalSeconds = -1, WriteStatus = 200;
            internal bool Rental, RentalEligible, Rented, MenuEnabled = true, IncludeZero, WrongDelta, DuplicateName, HideDetail, ChangeAccount, Apply = true;
            private string Item()
            {
                return "{\"lootId\":\"SKIN_ID\",\"lootName\":\"SKIN_NAME\",\"localizedName\":\"Permanent skin\"," +
                    "\"type\":\"" + (RentalEligible ? "SKIN_RENTAL" : "Skin") + "\",\"storeItemId\":123,\"count\":" + Count + ",\"isNew\":false,\"isRental\":" +
                    (Rental ? "true" : "false") + ",\"upgradeEssenceValue\":" + UpgradeCost + ",\"itemStatus\":\"" + Ownership +
                    "\",\"rentalGames\":" + RentalGames + ",\"rentalSeconds\":" + RentalSeconds +
                    ",\"redeemableStatus\":\"" + (RentalEligible ? Rented ? "ALREADY_RENTED" : "REDEEMABLE_RENTAL" :
                        Ownership == "OWNED" ? "ALREADY_OWNED" : "REDEEMABLE") + "\"}";
            }
            private string Inventory()
            {
                if (Count == 0 && !IncludeZero) return "[]";
                var row = Item();
                return "[" + row + (DuplicateName ? "," + row.Replace("\"SKIN_ID\"", "\"OTHER_ID\"") : "") + "]";
            }
            internal LeagueRewardsOverview Snapshot()
            {
                var result = LeagueRewardsOverviewService.Parse(Bytes(Inventory()), Bytes("[]"));
                result.Owner = Owner; result.Account = Account; result.Phase = "Lobby";
                return result;
            }
            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (path == LeagueRewardsOverviewService.PlayerLootPath) return Task.FromResult(Bytes(Inventory()));
                if (path == LeagueRewardsOverviewService.PlayerLootPath + "/SKIN_ID")
                { DetailReads++; return Task.FromResult(HideDetail ? null : Bytes(Item())); }
                if (path == LeagueRewardsOverviewService.PlayerLootPath + "/SKIN_ID/context-menu")
                {
                    MenuReads++;
                    return Task.FromResult(Bytes("[{\"actionType\":\"redeem_rental\",\"enabled\":" + (MenuEnabled ? "true" : "false") +
                        ",\"essenceQuantity\":" + MenuEssenceQuantity + "}]"));
                }
                if (path == LeagueRewardsOverviewService.MissionsPath) return Task.FromResult(Bytes("[]"));
                if (path == LeaguePostGameAutomationController.GameflowPhasePath) return Task.FromResult(Bytes("\"Lobby\""));
                if (path == LeaguePostGameAutomationController.CurrentSummonerPath) return Task.FromResult(Bytes("{\"puuid\":\"" + Account + "\"}"));
                return Task.FromResult<byte[]>(null);
            }
            public Task<LeagueClientWriteResponse> TryApplyLootAsync(LeagueLootAction action, string id,
                LeagueClientSession expected, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Require(LeagueEncounterReplayService.SessionMatches(expected, Owner), "Redemption owner changed.");
                Writes++;
                if (action == LeagueLootAction.Refresh) return Task.FromResult(new LeagueClientWriteResponse { StatusCode = 204 });
                Require(action == LeagueLootAction.Redeem && id == "SKIN_NAME", "Redemption must address lootName, not lootId.");
                LastName = id;
                if (Apply) { Count--; if (RentalEligible) Rented = true; else Ownership = "OWNED"; }
                if (ChangeAccount) Account = "other-account";
                var item = WrongDelta ? Item().Replace("\"SKIN_ID\"", "\"WRONG_ID\"") : Item();
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = WriteStatus,
                    Body = Bytes("{\"redeemed\":[{\"deltaCount\":1,\"playerLoot\":" + item + "}]}") });
            }
        }

        private sealed class LootFixture : ILeagueClientApi, ILeagueLootWriteApi, ILeagueLootCraftWriteApi, ILeagueMissionWriteApi, ILeagueSeriesOptWriteApi, ILeagueProgressRewardWriteApi, ILeagueGenericGrantWriteApi, ILeagueEventRewardWriteApi, ILeagueMassDisenchantWriteApi, ILeagueStoreCatalogWriteApi, ILeagueStorePurchaseWriteApi
        {
            internal readonly Dictionary<string, string> StoreBodies = new Dictionary<string, string>(StringComparer.Ordinal);
            internal int StoreRefreshes, StorePurchaseWrites;
            internal bool StoreDelayedOwnership, StoreMissingReceipt;
            internal LeagueClientSession Owner = new LeagueClientSession("LeagueClientUx", 42, 5001, "fixture",
                "https", "smoke", "HN1", "TENCENT");
            internal string Account = "fixture-account", Phase = "Lobby";
            internal bool New = true, Apply = true, Duplicate, ChangeAccountOnWrite, HideChest;
            internal bool UseLootMap, LegacyLootUnavailable;
            internal int LootMapReads, LegacyLootReads;
            internal string LootMapOverride;
            internal int Count = 2, Writes, OutputCount, LastCraftRepeat, WriteStatus = 204, CraftStatus, MassStatus = 200;
            internal int MarkApplyLimit = int.MaxValue, MarkRegressionRead;
            internal bool ChangeSecondMarkOnFirstWrite;
            internal string RecipeBody, LastCraftRecipe, ExtraRows = "", MilestoneBody, ObjectivesBody;
            internal string SeriesBody, SeriesMissionsBody, TftEventsBody, AssetMissionBody;
            internal int SeriesReads;
            internal bool ChangeAccountOnSeries, ChangeAccountOnAssets, ChangeEventOnSeriesWrite, ChangeAccountOnProgressGrants;
            internal string ChangeAccountOnAssetPath;
            internal readonly System.Collections.Concurrent.ConcurrentQueue<string> AssetOverviewReadPaths =
                new System.Collections.Concurrent.ConcurrentQueue<string>();
            internal string SeriesBodyAfterChild, SeriesBodyAfterWrite, TftEventsBodyAfterRead;
            internal string ExpectedMissionGroup = "first";
            internal string[] ExpectedClaimMissionIds;
            internal int MissionApplyLimit = int.MaxValue;
            internal bool ChangeSecondMissionOnFirstWrite;
            internal string[] LastViewedMissionIds;
            internal bool PartialMissionView;
            internal string ProgressConfig, ProgressGroups, ProgressGrants;
            internal string EventCatalog, EventCatalogAfterCount, EventCatalogAfterWriteCount;
            internal long? EventCount;
            internal int EventCountReads, EventTrackReads;
            internal string EventCatalogAfterTrack;
            internal readonly Dictionary<string, string> EventTrackBodies = new Dictionary<string, string>(StringComparer.Ordinal);
            internal long EventRemainingAfterWrite;
            internal readonly Dictionary<string, string> ProgressItems = new Dictionary<string, string>(StringComparer.Ordinal);
            internal readonly Dictionary<string, string> ProgressCounters = new Dictionary<string, string>(StringComparer.Ordinal);
            internal string[] LastProgressGroups;
            internal bool PartialProgressClaim, GenericWrongSelection, ProgressWrongSelection, ChangeGroupOnGenericWrite;
            internal string ProgressStatus = "FULFILLED";
            internal string GenericStatus = "FULFILLED";
            internal string[] LastGenericChoices;
            internal string[] ExpectedGenericChoices = new[] { "reward_x", "reward_z" };
            internal int ProgressRegistrations;
            internal string MilestoneDefinition, MilestoneCounter, MilestoneReceipt, MilestoneItems, LastMilestoneGroup;
            internal readonly Dictionary<string, string> MilestoneBodies = new Dictionary<string, string>(StringComparer.Ordinal);
            internal string InventoryOverride, MassConfig, MassRecipes, MassCategories, CraftReceiptBody;
            internal int CraftOutputUnits;
            internal string CurrencyConfig;
            internal int BlueWallet;
            internal int MilestoneReads;
            internal bool ChangeAccountOnMilestones;
            private string Inventory()
            {
                if (InventoryOverride != null) return InventoryOverride;
                var row = "{\"lootId\":\"CHEST_1\",\"localizedName\":\"Chest\",\"type\":\"Chest\",\"count\":" + Count +
                    ",\"redeemableStatus\":\"NOT_REDEEMABLE\",\"isNew\":" + (New ? "true" : "false") + "}";
                var rows = (HideChest ? "" : row + (Duplicate ? "," + row : "")) + ExtraRows +
                    (OutputCount > 0 ? ",{\"lootId\":\"MATERIAL_1\",\"localizedName\":\"Output\",\"type\":\"MATERIAL\",\"count\":" +
                        OutputCount + ",\"redeemableStatus\":\"NOT_REDEEMABLE\",\"isNew\":false}" : "");
                return "[" + rows.TrimStart(',') + "]";
            }
            internal LeagueRewardsOverview Snapshot()
            {
                var result = LeagueRewardsOverviewService.Parse(Bytes(Inventory()), Bytes("[]"));
                result.Owner = Owner; result.Account = Account; result.Phase = Phase;
                return result;
            }
            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (path == LeagueRewardsOverviewService.PlayerLootMapPath)
                {
                    LootMapReads++;
                    if (MarkRegressionRead > 0 && LootMapReads == MarkRegressionRead)
                    {
                        var regressionSerializer = new System.Web.Script.Serialization.JavaScriptSerializer();
                        var items = (object[])regressionSerializer.DeserializeObject(InventoryOverride);
                        items.Cast<Dictionary<string, object>>().Single(x => (string)x["lootId"] == "A")["isNew"] = true;
                        InventoryOverride = regressionSerializer.Serialize(items);
                    }
                    if (LootMapOverride != null) return Task.FromResult(Bytes(LootMapOverride));
                    if (!UseLootMap) return Task.FromResult<byte[]>(null);
                    var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
                    var rows = (object[])serializer.DeserializeObject(Inventory());
                    var map = rows.Cast<Dictionary<string, object>>().ToDictionary(
                        row => (string)row["lootId"], row => row, StringComparer.Ordinal);
                    return Task.FromResult(Bytes(serializer.Serialize(map)));
                }
                if (path == LeagueRewardsOverviewService.PlayerLootPath)
                {
                    LegacyLootReads++;
                    return Task.FromResult(LegacyLootUnavailable ? null : Bytes(Inventory()));
                }
                if (path == LeagueRewardsOverviewService.MissionsPath) return Task.FromResult(Bytes(AssetMissionBody ?? "[]"));
                if (path == LeagueRewardsOverviewService.ObjectivesPath) return Task.FromResult(Bytes(ObjectivesBody));
                if (path == LeagueRewardsOverviewService.TftEventsPath)
                {
                    var body = Bytes(TftEventsBody);
                    if (TftEventsBodyAfterRead != null) { TftEventsBody = TftEventsBodyAfterRead; TftEventsBodyAfterRead = null; }
                    return Task.FromResult(body);
                }
                if (path == LeagueRewardsOverviewService.SeriesPath)
                {
                    if (ChangeAccountOnSeries) Account = "other-account";
                    return Task.FromResult(Bytes(SeriesBody));
                }
                if (path == LeagueRewardsOverviewService.SeriesMissionsPath + "event_one")
                {
                    SeriesReads++;
                    if (SeriesBodyAfterChild != null) { SeriesBody = SeriesBodyAfterChild; SeriesBodyAfterChild = null; }
                    return Task.FromResult(Bytes(SeriesMissionsBody));
                }
                if (path == LeagueStoreCatalogSource.InventoryPath("CHAMPION") || path == LeagueRewardsOverviewService.BlueWalletPath ||
                    LeagueRewardsOverviewService.CollectionAssetTypes.Any(x => path == LeagueStoreCatalogSource.InventoryPath(x.Key)))
                    AssetOverviewReadPaths.Enqueue(path);
                if ((ChangeAccountOnAssets && path == LeagueStoreCatalogSource.InventoryPath("CHAMPION")) || path == ChangeAccountOnAssetPath) Account = "other-account";
                if (StoreBodies.TryGetValue(path, out var storeBody)) return Task.FromResult(Bytes(storeBody));
                if (path == LeagueProgressRewardSource.EventsPath) return Task.FromResult(Bytes(EventCatalog));
                foreach (var resource in new[] { "progress", "items", "bonus-progress", "bonus-items", "xp" })
                {
                    if (path != LeagueProgressRewardSource.EventTrackPath("event_a", resource)) continue;
                    Interlocked.Increment(ref EventTrackReads);
                    if (EventCatalogAfterTrack != null) { EventCatalog = EventCatalogAfterTrack; EventCatalogAfterTrack = null; }
                    return Task.FromResult(EventTrackBodies.TryGetValue(resource, out var eventBody) ? Bytes(eventBody) : null);
                }
                if (path.StartsWith(LeagueProgressRewardSource.EventsPath + "/", StringComparison.Ordinal) &&
                    path.EndsWith("/reward-track/unclaimed-rewards", StringComparison.Ordinal))
                    Interlocked.Increment(ref EventCountReads);
                if (path == LeagueProgressRewardSource.EventRewardPath("event_a", false))
                {
                    var body = EventCount.HasValue ? "{\"rewardsCount\":" + EventCount.Value + "}" : "{}";
                    if (EventCatalogAfterCount != null) { EventCatalog = EventCatalogAfterCount; EventCatalogAfterCount = null; }
                    return Task.FromResult(Bytes(body));
                }
                if (path == LeagueProgressRewardSource.ConfigPath) return Task.FromResult(Bytes(ProgressConfig));
                if (path == LeagueProgressRewardSource.GroupsPath) return Task.FromResult(Bytes(ProgressGroups));
                if (path == LeagueProgressRewardSource.GrantsPath)
                {
                    if (ChangeAccountOnProgressGrants) Account = "other-account";
                    return Task.FromResult(Bytes(ProgressGrants));
                }
                foreach (var track in ProgressItems)
                {
                    if (path == LeagueProgressRewardSource.RegisterPath(track.Key))
                    { Interlocked.Increment(ref ProgressRegistrations); return Task.FromResult(Bytes("{}")); }
                    if (path == LeagueProgressRewardSource.ItemsPath(track.Key)) return Task.FromResult(Bytes(track.Value));
                    if (path == LeagueProgressRewardSource.CounterPath(track.Key))
                        return Task.FromResult(Bytes(ProgressCounters[track.Key]));
                }
                if (path == LeagueRewardsOverviewService.MassConfigPath) return Task.FromResult(Bytes(MassConfig));
                if (path == LeagueRewardsOverviewService.CurrencyConfigurationPath) return Task.FromResult(Bytes(CurrencyConfig));
                if (path == LeagueRewardsOverviewService.BlueWalletPath)
                    return Task.FromResult(Bytes("{\"lol_blue_essence\":" + BlueWallet + "}"));
                if (path == LeagueRewardsOverviewService.MassRecipesPath) return Task.FromResult(Bytes(MassRecipes));
                if (path == LeagueRewardsOverviewService.MassCategoriesPath) return Task.FromResult(Bytes(MassCategories));
                if (MilestoneBodies.TryGetValue(path, out var milestoneBody)) return Task.FromResult(Bytes(milestoneBody));
                if (path == LeagueRewardsOverviewService.MilestoneItemsPath) return Task.FromResult(Bytes(MilestoneItems));
                if (path == LeagueRewardsOverviewService.MilestoneGroupPath + "group1") return Task.FromResult(Bytes(MilestoneDefinition));
                if (path == LeagueRewardsOverviewService.MilestoneGroupPath + "group1/counter") return Task.FromResult(Bytes(MilestoneCounter));
                if (path == LeagueRewardsOverviewService.MilestoneGroupPath + "group1/claimProgress") return Task.FromResult(Bytes(MilestoneReceipt));
                if (path == LeagueRewardsOverviewService.MilestonesPath)
                {
                    MilestoneReads++;
                    if (ChangeAccountOnMilestones) Account = "other-account";
                    return Task.FromResult(Bytes(MilestoneBody));
                }
                if (path == LeagueRewardsOverviewService.RecipePath + "CHEST_1") return Task.FromResult(Bytes(RecipeBody));
                if (path == LeaguePostGameAutomationController.GameflowPhasePath) return Task.FromResult(Bytes("\"" + Phase + "\""));
                if (path == LeaguePostGameAutomationController.CurrentSummonerPath) return Task.FromResult(Bytes("{\"puuid\":\"" + Account + "\"}"));
                return Task.FromResult<byte[]>(null);
            }
            public Task<LeagueClientWriteResponse> TryMassDisenchantAsync(LeagueLootRecipe plan, LeagueClientSession expected, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Require(LeagueEncounterReplayService.SessionMatches(expected, Owner) &&
                    LeagueMatchmakingWriteApiClient.TryBuildMassRequest(plan, out _), "Wrong mass selection or session.");
                Writes++;
                var gain = plan.Outputs["ESSENCE_ID"];
                if (Apply)
                {
                    var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
                    var rows = (object[])serializer.DeserializeObject(InventoryOverride);
                    foreach (Dictionary<string, object> row in rows)
                    {
                        var id = (string)row["lootId"];
                        var count = Convert.ToInt64(row["count"]);
                        if (plan.Inputs.TryGetValue(id, out var used)) count -= used;
                        if (plan.Outputs.TryGetValue(id, out var added)) count += added;
                        row["count"] = count;
                    }
                    InventoryOverride = serializer.Serialize(rows);
                }
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = MassStatus,
                    Body = Bytes("{\"added\":[{\"deltaCount\":" + gain + ",\"playerLoot\":{\"lootId\":\"ESSENCE_ID\"}}]}") });
            }
            public Task<LeagueClientWriteResponse> TryOptSeriesAsync(string id, bool numeric, LeagueClientSession expected, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Require(LeagueEncounterReplayService.SessionMatches(expected, Owner) && id == "series1" && !numeric, "Exact observed series identity required.");
                Writes++;
                if (ChangeEventOnSeriesWrite) TftEventsBody = "{\"subNavTabs\":[]}";
                if (SeriesBodyAfterWrite != null) { SeriesBody = SeriesBodyAfterWrite; SeriesBodyAfterWrite = null; }
                if (ChangeAccountOnWrite) Account = "other-account";
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = WriteStatus });
            }
            public Task<LeagueClientWriteResponse> TryApplyMissionAsync(LeagueLootAction action, string id, string group,
                LeagueClientSession expected, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Require(LeagueEncounterReplayService.SessionMatches(expected, Owner) &&
                    (ExpectedClaimMissionIds == null ? id == "mission1" :
                        Writes < ExpectedClaimMissionIds.Length && id == ExpectedClaimMissionIds[Writes]), "Mission owner or identity changed.");
                Require(action == LeagueLootAction.MissionClaim ? group == ExpectedMissionGroup : group == null, "Wrong reward group.");
                Writes++;
                if (Apply && (action != LeagueLootAction.MissionClaim || Writes <= MissionApplyLimit))
                {
                    if (action == LeagueLootAction.MissionClaim)
                    {
                        var prefix = "{\"id\":\"" + id + "\",\"title\":\"Fixture task\",\"status\":\"";
                        ObjectivesBody = ObjectivesBody.Replace(prefix + "SELECT_REWARDS", prefix + "REWARDS_PENDING");
                        if (ChangeSecondMissionOnFirstWrite && Writes == 1)
                        {
                            var at = ObjectivesBody.IndexOf("{\"id\":\"mission2\"", StringComparison.Ordinal);
                            Require(at >= 0, "Expected second mission.");
                            ObjectivesBody = ObjectivesBody.Substring(0, at) +
                                ObjectivesBody.Substring(at).Replace("\"rewardGroup\":\"first\"", "\"rewardGroup\":\"changed\"");
                        }
                    }
                    else ObjectivesBody = ObjectivesBody.Replace("\"isNew\":true", "\"isNew\":false");
                }
                if (ChangeAccountOnWrite) Account = "other-account";
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = WriteStatus });
            }
            public Task<LeagueClientWriteResponse> TryPurchaseStoreAsync(LeagueStorePurchasePlan plan, LeagueClientSession expected, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Require(LeagueEncounterReplayService.SessionMatches(expected, Owner) &&
                    plan.Offer.StoreId == "store_a" &&
                    (plan.Offer.Id == "entry_a" && plan.Price.Key == "rp_option" && plan.Price.Cost == 100 ||
                     plan.Offer.Id == "chroma_entry" && plan.Price.Key == "chroma_rp" && plan.Price.Cost == 100 &&
                     plan.Lines.Length == 2 && plan.Lines[1].Offer.Id == "skin_entry" && plan.Lines[1].Price.Key == "skin_be" ||
                     plan.Offer.Id == "rune_entry" && plan.Price.Key == "rune_ip" && plan.Lines[0].Quantity == 3 &&
                     plan.Lines[0].CountBefore == 3 ||
                     plan.Offer.Id == "grant_entry" && plan.Price.Key == "rp_grant" && plan.Lines[0].Quantity == 2 &&
                     plan.Lines[0].GrantAmount == 10 && plan.Lines[0].GrantBefore == 10 ||
                     plan.Offer.Id == "bundle_entry" && plan.Price.Key == "bundle_rp" && plan.Lines.Length == 1 &&
                     plan.Lines[0].BundleOwned.SequenceEqual(new[] { true, false }) && plan.Lines[0].TotalCost == 0 ||
                     plan.Offer.Id == "jade_bundle_entry" && plan.Price.Key == "bundle_rp" && plan.Lines.Length == 1 &&
                     plan.Lines[0].BundleOwned.SequenceEqual(new[] { true, false }) && plan.Lines[0].TotalCost == 80) &&
                    LeagueStoreCatalogSource.TryBuildRequest(plan, out _),
                    "Only the current exact selected offer reaches the fixture writer.");
                StorePurchaseWrites++;
                if (!StoreDelayedOwnership && !StoreMissingReceipt)
                    StoreBodies[LeagueStoreCatalogSource.InventoryPath("SUMMONER_ICON")] = @"[{""ownershipType"":""OWNED"",""uuid"":""icon_a""}]";
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = 200, Body = Bytes(StoreMissingReceipt ? "{}" : "\"receipt_a\"") });
            }

            public Task<LeagueClientWriteResponse> TryRefreshStoreCatalogAsync(LeagueClientSession expected, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Require(LeagueEncounterReplayService.SessionMatches(expected, Owner), "Store refresh must match the owner.");
                StoreRefreshes++;
                if (ChangeAccountOnWrite) Account += "-changed";
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = 204 });
            }

            public Task<LeagueClientWriteResponse> TryClaimEventRewardsAsync(string id, LeagueClientSession expected, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Require(LeagueEncounterReplayService.SessionMatches(expected, Owner) && id == "event_a", "Exact selected event identity required.");
                Writes++;
                if (Apply) EventCount = EventRemainingAfterWrite;
                if (EventCatalogAfterWriteCount != null) { EventCatalogAfterCount = EventCatalogAfterWriteCount; EventCatalogAfterWriteCount = null; }
                if (ChangeAccountOnWrite) Account = "other-account";
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = WriteStatus });
            }

            public Task<LeagueClientWriteResponse> TrySelectGrantAsync(LeagueProgressSelection selected, LeagueClientSession expected, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Require(LeagueEncounterReplayService.SessionMatches(expected, Owner) && selected.GrantId == "generic_grant" && selected.GroupId == "generic_group" &&
                    selected.RewardIds.SequenceEqual(ExpectedGenericChoices), "Generic writer receives exactly the chosen IDs.");
                Writes++; LastGenericChoices = selected.RewardIds;
                if (ChangeGroupOnGenericWrite) ProgressGroups = ProgressGroups.Replace("maxSelectionsAllowed\":2", "maxSelectionsAllowed\":3");
                if (Apply)
                {
                    var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
                    var rows = (object[])serializer.DeserializeObject(ProgressGrants);
                    foreach (Dictionary<string, object> row in rows)
                    {
                        var info = (Dictionary<string, object>)row["info"];
                        if ((string)info["id"] != selected.GrantId) continue;
                        info["status"] = GenericStatus;
                        info["selectedIds"] = GenericWrongSelection ? new[] { "reward_y" } : selected.RewardIds;
                    }
                    ProgressGrants = serializer.Serialize(rows);
                }
                if (ChangeAccountOnWrite) Account = "other-account";
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = WriteStatus });
            }
            public Task<LeagueClientWriteResponse> TryClaimProgressRewardsAsync(LeagueProgressSelection[] selections,
                LeagueClientSession expected, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Require(LeagueEncounterReplayService.SessionMatches(expected, Owner) &&
                    selections.Select(x => x.GroupId).SequenceEqual(new[] { "group_a", "group_b" }),
                    "Only the explicit current track selection may reach the writer.");
                Writes++; LastProgressGroups = selections.Select(x => x.GroupId).ToArray();
                if (Apply)
                {
                    var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
                    var rows = (object[])serializer.DeserializeObject(ProgressGrants);
                    var selected = selections.Take(PartialProgressClaim ? 1 : selections.Length).ToDictionary(x => x.GrantId, StringComparer.Ordinal);
                    foreach (Dictionary<string, object> row in rows)
                    {
                        var info = (Dictionary<string, object>)row["info"];
                        if (!selected.TryGetValue((string)info["id"], out var entry)) continue;
                        info["status"] = ProgressStatus;
                        info["selectedIds"] = ProgressWrongSelection ? new[] { "different_reward" } : entry.RewardIds;
                    }
                    ProgressGrants = serializer.Serialize(rows);
                }
                if (ChangeAccountOnWrite) Account = "other-account";
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = WriteStatus });
            }
            public string[] ExpectedViewedMissionIds = { "mission1", "mission2" };
            public Task<LeagueClientWriteResponse> TryMarkMissionsViewedAsync(string[] ids, LeagueClientSession expected, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Require(LeagueEncounterReplayService.SessionMatches(expected, Owner) && ids.SequenceEqual(ExpectedViewedMissionIds),
                    "Batch transport requires the exact selected identities.");
                Writes++; LastViewedMissionIds = ids.ToArray();
                if (Apply)
                {
                    var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
                    var selectedIds = new HashSet<string>(ids.Take(PartialMissionView ? 1 : ids.Length), StringComparer.Ordinal);
                    var roots = (object[])serializer.DeserializeObject(ObjectivesBody);
                    foreach (Dictionary<string, object> root in roots)
                        foreach (Dictionary<string, object> category in (object[])root["objectivesCategories"])
                            foreach (Dictionary<string, object> group in (object[])category["objectives"])
                                foreach (Dictionary<string, object> row in (object[])group["missions"])
                                    if (selectedIds.Contains((string)row["id"])) row["isNew"] = false;
                    ObjectivesBody = serializer.Serialize(roots);
                }
                if (ChangeAccountOnWrite) Account = "other-account";
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = WriteStatus });
            }
            public Task<LeagueClientWriteResponse> TryCraftLootAsync(LeagueLootRecipe recipe, int repeat,
                LeagueClientSession expected, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Require(LeagueEncounterReplayService.SessionMatches(expected, Owner) && recipe.Inputs.ContainsKey("CHEST_1"),
                    "Craft transport owner or material changed.");
                Writes++; LastCraftRepeat = repeat; LastCraftRecipe = recipe.Id;
                if (Apply && InventoryOverride != null)
                {
                    var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
                    var rows = (object[])serializer.DeserializeObject(InventoryOverride);
                    foreach (Dictionary<string, object> row in rows)
                    {
                        var id = (string)row["lootId"];
                        var count = Convert.ToInt64(row["count"]);
                        if (recipe.Inputs.TryGetValue(id, out var used)) count -= used * repeat;
                        if (recipe.Outputs.TryGetValue(id, out var added)) count += added * repeat;
                        row["count"] = count;
                    }
                    InventoryOverride = serializer.Serialize(rows);
                }
                else if (Apply)
                {
                    Count -= (int)recipe.Inputs["CHEST_1"] * repeat;
                    if (recipe.Outputs.TryGetValue(LeagueRewardsOverviewService.BlueCurrencyId, out var gain))
                        BlueWallet += (int)gain * repeat;
                    else OutputCount += (recipe.ReceiptDriven ? CraftOutputUnits : (int)recipe.Outputs["MATERIAL_1"]) * repeat;
                }
                if (ChangeAccountOnWrite) Account = "other-account";
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = CraftStatus != 0 ? CraftStatus : recipe.ReceiptDriven ? 200 : 204, Body = Bytes(CraftReceiptBody) });
            }
            public Task<LeagueClientWriteResponse> TryApplyLootAsync(LeagueLootAction action, string id,
                LeagueClientSession expected, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Require(LeagueEncounterReplayService.SessionMatches(expected, Owner), "Loot transport owner changed.");
                Writes++;
                if (Apply && action == LeagueLootAction.Acknowledge && Writes <= MarkApplyLimit)
                {
                    if (id == "CHEST_1") New = false;
                    if (InventoryOverride != null)
                    {
                        var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
                        var rows = (object[])serializer.DeserializeObject(InventoryOverride);
                        var row = rows.Cast<Dictionary<string, object>>().Single(x => (string)x["lootId"] == id);
                        row["isNew"] = false;
                        if (ChangeSecondMarkOnFirstWrite && Writes == 1)
                            rows.Cast<Dictionary<string, object>>().Single(x => (string)x["lootId"] == "B")["count"] = 3;
                        InventoryOverride = serializer.Serialize(rows);
                    }
                }
                if (action == LeagueLootAction.MilestoneClaim)
                {
                    LastMilestoneGroup = id;
                    var counterPath = LeagueRewardsOverviewService.MilestoneGroupPath + id + "/counter";
                    if (Apply && MilestoneBodies.TryGetValue(counterPath, out var counterBody))
                    {
                        var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
                        var counter = (Dictionary<string, object>)serializer.DeserializeObject(counterBody);
                        var claimed = (object[])counter["readyToClaimMilestones"];
                        counter["readyToClaimMilestones"] = new string[0];
                        MilestoneBodies[counterPath] = serializer.Serialize(counter);
                        MilestoneBodies[LeagueRewardsOverviewService.MilestoneGroupPath + id + "/claimProgress"] =
                            serializer.Serialize(new { status = "COMPLETED", claimedMilestones = claimed });
                    }
                    else if (Apply && id == "group1")
                    {
                        MilestoneCounter = "{\"lootMilestonesId\":\"group1\",\"counterValue\":20,\"readyToClaimMilestones\":[]}";
                        MilestoneReceipt = "{\"status\":\"COMPLETED\",\"claimedMilestones\":[\"tier1\",\"tier2\"]}";
                    }
                }
                if (ChangeAccountOnWrite) Account = "other-account";
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = WriteStatus });
            }
        }

        private static void ValidateListedCustomRooms()
        {
            const string row = "{\"lobbyName\":\"Friendly match\",\"filledPlayerSlots\":3,\"maxPlayerSlots\":10,\"hasPassword\":true}";
            var parsed = LeagueLobbyRoomService.ParseListedRooms(Bytes("[" + row + "]"));
            Require(parsed?.Count == 1 && parsed[0].Name == "Friendly match" && parsed[0].Locked &&
                parsed[0].Players == 3 && parsed[0].Capacity == 10, "Custom room listing must preserve observed public fields.");
            Require(LeagueLobbyRoomService.ParseListedRooms(Bytes("[]"))?.Count == 0 &&
                LeagueLobbyRoomService.ParseListedRooms(Bytes("[{}]")) == null &&
                LeagueLobbyRoomService.ParseListedRooms(Bytes("[" + row.Replace(":3,", ":11,") + "]")) == null,
                "An unavailable or contradictory listing is not an empty listing.");
            var api = new RoomFixture { ListedGames = "[" + row + "]" };
            var service = new LeagueLobbyRoomService(api, api, () => api.Owner);
            var snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(snapshot?.ListedRooms?.Count == 1 && api.ListedGameReads == 1 && api.Writes == 0,
                "Explicit room refresh should read the catalog once without a write.");
            api.Phase = "Lobby";
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(snapshot?.ListedRooms == null && api.ListedGameReads == 1, "Do not fetch custom rooms from inside a lobby.");
            api.Phase = "None";
            api.ChangeAccountOnRead = api.AccountReads + 2;
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(snapshot == null && api.ListedGameReads == 2 && api.Writes == 0,
                "A catalog observed across an account change must not be published.");
            var openRow = row.Replace("true", "false").Insert(1, "\"partyId\":\"fixture-party\",");
            api = new RoomFixture { ListedGames = "[" + openRow + "]" };
            service = new LeagueLobbyRoomService(api, api, () => api.Owner);
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            string method, path, body;
            Require(LeagueMatchmakingWriteApiClient.TryBuildRoomChoiceRequest(snapshot, LeagueLobbyRoomAction.JoinListedRoom, 1, null,
                 out method, out path, out body) && method == "POST" && path == "/lol-lobby/v2/party/fixture-party/join" &&
                 body == "{\"asSpectator\":false}", "Selected public room must join as a player through its catalog party ID.");
            api.ListedGames = api.ListedGames.Replace("fixture-party", "replacement");
            var result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.JoinListedRoom, 1, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Replacement at the same catalog position must not be joined.");
            api.ListedGames = "[" + openRow + "," + openRow + "]";
            var duplicate = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(!duplicate.CanJoinListedRoom(1), "Duplicate party IDs do not authorize a join.");
            api.ListedGames = "[" + openRow.Replace(":false", ":true") + "]";
            var locked = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(!locked.CanJoinListedRoom(1) && locked.CanJoinListedRoom(1, true) &&
                !LeagueMatchmakingWriteApiClient.TryBuildLockedRoomJoin(locked, 1, "", out path, out body) &&
                !LeagueMatchmakingWriteApiClient.TryBuildRoomChoiceRequest(locked, LeagueLobbyRoomAction.JoinLockedListedRoom, 1,
                    null, out method, out path, out body) &&
                LeagueMatchmakingWriteApiClient.TryBuildLockedRoomJoin(locked, 1, "fixture-password", out path, out body) &&
                path == "/lol-lobby/v2/party/fixture-party/join" && body.Contains("\"lobbyPassword\":\"fixture-password\"") &&
                body.Contains("\"asSpectator\":false"), "Protected rooms use exactly one user-provided password in a scoped request.");
            api.ListedGames = "[" + openRow + "]";
            result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.JoinListedRoom, 1, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Snapshot.PartyId == "fixture-party" && api.Writes == 1,
                "Join confirmation requires the exact observed custom party and player slot.");

        }

        private static void ValidateLobbyRoom()
        {
            ValidateDynamicRoomCatalog();
            ValidateExtendedRoomActions();
            ValidateCustomRoomLifecycle();
            ValidateListedCustomRooms();
            ValidateCustomQueueCatalog();
            ValidateCustomRoomOptions();
            ValidateRoomChoices();
            ValidateRecentRoomInvites();
            ValidateCustomTeamChange();
            var api = new RoomFixture();
            var service = new LeagueLobbyRoomService(api, api, () => api.Owner);
            string method, path, body;
            Require(LeagueMatchmakingWriteApiClient.TryBuildRoomRequest(LeagueLobbyRoomAction.Queue, 430,
                out method, out path, out body) && method == "POST" && path == LeagueLiveDataService.LobbyPath &&
                body == "{\"queueId\":430}", "Lobby creation must use the researched POST rather than PUT.");
            Require(!LeagueMatchmakingWriteApiClient.TryBuildRoomRequest(LeagueLobbyRoomAction.Queue, 999999,
                out method, out path, out body), "Invalid queue identifier must not produce a request.");
            Require(LeagueMatchmakingWriteApiClient.TryBuildRoomRequest(LeagueLobbyRoomAction.Kick, 3000000002,
                out method, out path, out body) && path == "/lol-lobby/v2/lobby/members/3000000002/kick" &&
                body == null, "Member action must preserve a 64-bit identity.");
            var snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(snapshot != null && snapshot.CanQueue && !snapshot.CanLeave, "No-lobby phase must expose creation only.");
            var result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.Queue, 450, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Snapshot.QueueId == 450 && api.Writes == 1,
                "Creation must confirm the new queue.");
            var lobby = result.Snapshot;
            result = service.ApplyAsync(lobby, LeagueLobbyRoomAction.Kick, 3000000001, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "Room action must not target self.");
            result = service.ApplyAsync(lobby, LeagueLobbyRoomAction.Promote, 3000000002, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && !result.Snapshot.IsLeader && api.Writes == 2,
                "Promotion must observe the new leader.");
            result = service.ApplyAsync(lobby, LeagueLobbyRoomAction.Kick, 3000000002, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 2, "Former leader snapshot must not kick after promotion.");
            lobby = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            result = service.ApplyAsync(lobby, LeagueLobbyRoomAction.Leave, 0, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Snapshot.Phase == "None" && api.Writes == 3,
                "Leave must verify None rather than merely HTTP success.");
            snapshot = result.Snapshot;
            api.Apply = false;
            result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.Queue, 440, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && api.Writes == 4, "Unchanged queue must not confirm.");
            result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.Queue, 440, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && api.Writes == 4, "Unknown room write must not repeat.");
            result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.Queue, 430, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && api.Writes == 4, "A different action must not overwrite an unresolved room mutation.");
            api.Phase = "Lobby";
            api.Queue = 440;
            api.Leader = true;
            lobby = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            api.StatusCode = 408;
            result = service.ApplyAsync(lobby, LeagueLobbyRoomAction.Leave, 0, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && api.Writes == 5, "HTTP 408 is not definitive rejection.");
            result = service.ApplyAsync(lobby, LeagueLobbyRoomAction.Promote, 3000000002, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && api.Writes == 5, "A timed-out leave must fence another room mutation.");
            api.Queue = 450;
            lobby = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            api.StatusCode = 403;
            result = service.ApplyAsync(lobby, LeagueLobbyRoomAction.Leave, 0, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "rejected" && api.Writes == 6, "Definitive rejection must remain distinguishable.");
            api.StatusCode = 204;
            api.Apply = true;
            result = service.ApplyAsync(lobby, LeagueLobbyRoomAction.Leave, 0, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && api.Writes == 7, "A new explicit action after rejection may proceed.");
            api.Phase = "Matchmaking";
            Require(service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult() == null,
                "Room management must not act during matchmaking.");
        }

        private static void ValidateTeamBoostQuote()
        {
            var locked = Bytes("{\"unlocked\":false,\"price\":95}");
            var quote = LeagueTeamBoostQuote.Parse(locked, Bytes("{\"RP\":0}"));
            Require(quote != null && quote.Price == 95 && quote.Balance == 0 && !quote.Unlocked &&
                LeagueTeamBoostQuote.Parse(Bytes("{\"unlocked\":true}"), null)?.Unlocked == true,
                "Team boost can quote an observed zero balance or an already unlocked team.");
            Require(LeagueTeamBoostQuote.Parse(locked, Bytes("{}")) == null &&
                LeagueTeamBoostQuote.Parse(locked, Bytes("{\"RP\":\"20\"}")) == null &&
                LeagueTeamBoostQuote.Parse(Bytes("{\"price\":95}"), Bytes("{\"RP\":100}")) == null,
                "Missing or mistyped wallet and unlock data are not affordability facts.");
            var owner = new RoomFixture().Owner;
            var state = LeagueLiveDataService.ParseBenchPayload(Bytes("{\"localPlayerCellId\":1,\"allowBattleBoost\":true}"));
            state.ClientSession = owner;
            state.TimerPhase = "FINALIZATION";
            state.DraftMutationDeadlineUtcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 30000;
            Require(state.CanReadTeamBoost, "Only a known client and eligible finalization offer a quote.");
            state.TimerPhase = "BAN_PICK";
            Require(!state.CanReadTeamBoost, "Other draft phases cannot access quote controls.");
        }

        private static void ValidateCustomTeamChange()
        {
            var owner = new RoomFixture().Owner;
            const long self = 3000000001;
            const string local = "{\"isBot\":false,\"summonerId\":3000000001}";
            const string guest = "{\"isBot\":false,\"summonerId\":3000000002}";
            Func<string, string, string, bool, LeagueLobbyRoomSnapshot> room = (blue, red, spectators, observing) => LeagueLobbyRoomService.ParseLobby(Bytes(
                "{\"partyId\":\"fixture-party\",\"gameConfig\":{\"queueId\":0,\"isCustom\":true,\"mapId\":11,\"gameMode\":\"CLASSIC\",\"maxTeamSize\":1," +
                "\"customTeam100\":[" + blue + "],\"customTeam200\":[" + red + "],\"customSpectators\":[" + spectators + "]}," +
                "\"localMember\":{\"summonerId\":3000000001,\"isLeader\":true,\"isSpectator\":" + (observing ? "true" : "false") + "}," +
                "\"members\":[{\"summonerId\":3000000001,\"isLeader\":true}]}"), owner, self);
            var prior = room(local, "", "", false);
            var after = room("", local, "", false);
            string method, path, body;
            Require(prior?.LocalCustomTeam == 100 && prior.CanSwitchCustomTeam(200) && !prior.CanSwitchCustomTeam(100) &&
                LeagueMatchmakingWriteApiClient.TryBuildRoomRequest(LeagueLobbyRoomAction.SwitchCustomTeam, 200,
                    out method, out path, out body) && method == "POST" && path == "/lol-lobby/v2/lobby/team/TEAM2" && body == null,
                "Only a different supported team may generate the original switch request.");
            Require(!room(local, guest, "", false).CanSwitchCustomTeam(200) && !room(local, local, "", false).CanSwitchCustomTeam(200) &&
                LeagueLobbyRoomService.Confirms(prior, after, LeagueLobbyRoomAction.SwitchCustomTeam, 200),
                "Full teams, contradictory local membership and exact same-lobby readback must be distinct.");
            var spectator = room("", "", local, true);
            Require(spectator.CanSwitchCustomTeam(100) && spectator.CanSwitchCustomTeam(200) &&
                LeagueLobbyRoomService.Confirms(spectator, after, LeagueLobbyRoomAction.SwitchCustomTeam, 200) &&
                !LeagueLobbyRoomService.Confirms(spectator, after, LeagueLobbyRoomAction.SwitchCustomTeam, 100),
                "An exact spectator can choose a free playing seat, confirmed only for the requested team.");
            Require(!room("", guest, local, true).CanSwitchCustomTeam(200) &&
                !room("", "", "", true).CanSwitchCustomTeam(200) &&
                !room(local, "", local, true).CanSwitchCustomTeam(200) &&
                !room("", "", local + "," + local, true).CanSwitchCustomTeam(200) &&
                !room("", "", local, false).CanSwitchCustomTeam(200) &&
                !LeagueLobbyRoomService.Confirms(spectator, room("", local, local, false), LeagueLobbyRoomAction.SwitchCustomTeam, 200),
                "Full seats, stale flags and missing or contradictory roster evidence cannot authorize or confirm return.");
            after.PartyId = "replacement";
            Require(!LeagueLobbyRoomService.Confirms(prior, after, LeagueLobbyRoomAction.SwitchCustomTeam, 200),
                "Changing to another room must not confirm the requested move.");
        }

        private static void ValidateRecentRoomInvites()
        {
            var owner = new RoomFixture().Owner;
            var rows = LeagueLobbyRoomService.ParseRecentInvitees(Bytes(
                "[{\"summonerId\":3000000002,\"gameId\":701,\"puuid\":\"peer-alpha\",\"gameName\":\"Recent\"}," +
                "{\"summonerId\":3000000003,\"gameId\":702,\"puuid\":\"peer-blocked\",\"gameName\":\"Blocked\"}," +
                "{\"summonerId\":3000000004,\"gameId\":703,\"puuid\":\"peer-conflict\",\"gameName\":\"Conflict\"}," +
                "{\"summonerId\":3000000005,\"gameId\":704,\"puuid\":\"peer-conflict\",\"gameName\":\"Alias\"}]"),
                3000000001, new[] { "peer-blocked" });
            var room = new LeagueLobbyRoomSnapshot { Owner = owner, Phase = "Lobby", SelfId = 3000000001, PartyId = "room1",
                IsSpectator = false, CanInviteFriends = true, LobbyCapacity = 5, PendingInvites = new List<long>(), RecentInvitees = rows };
            room.Members.Add(new LeagueLobbyRoomMember { Id = room.SelfId });
            string method, path, body;
            Require(rows?.Count == 1 && room.CanInviteRecent(3000000002) &&
                LeagueMatchmakingWriteApiClient.TryBuildRoomChoiceRequest(room, LeagueLobbyRoomAction.InviteRecent, 3000000002, null,
                    out method, out path, out body) && method == "POST" && path.EndsWith("/invitations", StringComparison.Ordinal) &&
                body == "[{\"toSummonerId\":3000000002}]", "Invite must use one verified recent player, not an alias or blocked ID.");
            room.PendingInvites.Add(3000000002);
            Require(!room.CanInviteRecent(3000000002), "An existing invite must not be resent.");
            room.PendingInvites.Clear(); room.LobbyCapacity = 1;
            Require(!room.CanInviteRecent(3000000002), "A full lobby cannot invite a recent player.");
        }

        private static void ValidateRoomChoices()
        {
            var owner = new RoomFixture().Owner;
            var friends = LeagueLobbyRoomService.ParseFriends(Bytes("[{\"summonerId\":3000000002,\"puuid\":\"friend-123\",\"gameName\":\"Friend\",\"availability\":\"chat\",\"lol\":{\"ptyType\":\"open\",\"gameStatus\":\"outOfGame\",\"pty\":\"{\\\"partyId\\\":\\\"party-abc\\\"}\"}},{\"summonerId\":3000000003,\"puuid\":\"friend-456\",\"availability\":\"chat\",\"lol\":{\"ptyType\":\"closed\",\"gameStatus\":\"outOfGame\",\"partyId\":\"party-closed\"}}]"), 3000000001, null);
            var snapshot = new LeagueLobbyRoomSnapshot { Owner = owner, SelfId = 3000000001, Phase = "None", Friends = friends };
            string method, path, body;
            Require(snapshot.CanJoinFriend(3000000002) && !snapshot.CanJoinFriend(3000000003) &&
                LeagueMatchmakingWriteApiClient.TryBuildRoomChoiceRequest(snapshot, LeagueLobbyRoomAction.JoinFriend, 3000000002,
                    null, out method, out path, out body) && path == "/lol-lobby/v2/party/party-abc/join",
                "Only a selected explicitly open friend party may produce a join request.");
            var observed = new LeagueLobbyRoomSnapshot { Owner = owner, SelfId = snapshot.SelfId, Phase = "Lobby", PartyId = "party-abc" };
            Require(LeagueLobbyRoomService.Confirms(snapshot, observed, LeagueLobbyRoomAction.JoinFriend, 3000000002),
                "Join must confirm the exact selected party.");
            observed.PartyId = "wrong";
            Require(!LeagueLobbyRoomService.Confirms(snapshot, observed, LeagueLobbyRoomAction.JoinFriend, 3000000002),
                "Different party must not confirm join.");
            snapshot.Phase = "Lobby"; snapshot.PartyId = "own-party"; snapshot.CanInviteFriends = true;
            snapshot.PendingInvites = new List<long>();
            Require(LeagueMatchmakingWriteApiClient.TryBuildRoomChoiceRequest(snapshot, LeagueLobbyRoomAction.InviteFriend, 3000000002,
                null, out method, out path, out body) && body.Contains("3000000002"), "Friend invite must retain 64-bit identity.");
            snapshot.PendingInvites.Add(3000000002);
            Require(!snapshot.CanInviteFriend(3000000002), "Pending invitation must not be repeated.");
            snapshot.IsLeader = true; snapshot.IsCustom = true; snapshot.BotsEnabled = true;
            snapshot.BlueCount = 1; snapshot.RedCount = 5; snapshot.MaxTeamSize = 5;
            snapshot.Bots = new List<LeagueLobbyBot> { new LeagueLobbyBot { Id = "bot-1", Uuid = "old-uuid", Team = 100,
                Champion = 22, Difficulty = 2, Position = "" } };
            snapshot.BotChoices = LeagueLobbyRoomService.ParseBotChoices(Bytes("[{\"id\":22,\"name\":\"Ashe\",\"active\":true,\"botDifficulties\":[\"EASY\"]},{\"id\":55,\"name\":\"Katarina\",\"active\":false,\"botDifficulties\":[\"HARD\"]}]"));
            var uuid = "11111111-1111-4111-8111-111111111111";
            Require(snapshot.BotChoices.Count == 1 && snapshot.AllowsBot(LeagueLobbyRoomAction.BotAdd, 2212) &&
                !snapshot.AllowsBot(LeagueLobbyRoomAction.BotAdd, 2222) && !snapshot.AllowsBot(LeagueLobbyRoomAction.BotAdd, 2214),
                "Bot selection must respect live catalog difficulty and team capacity.");
            Require(LeagueMatchmakingWriteApiClient.TryBuildRoomChoiceRequest(snapshot, LeagueLobbyRoomAction.BotAdd, 2212,
                uuid, out method, out path, out body) && path == "/lol-lobby/v1/lobby/custom/bots" &&
                body.Contains(uuid) && body.Contains("\"botDifficulty\":\"EASY\""), "Bot add request contract drifted.");
            Require(LeagueMatchmakingWriteApiClient.TryBuildRoomChoiceRequest(snapshot, LeagueLobbyRoomAction.BotEdit, 1002212,
                uuid, out method, out path, out body) && path.EndsWith("/bot-1/old-uuid"), "Bot edit must use both observed identities.");
            Require(LeagueMatchmakingWriteApiClient.TryBuildRoomChoiceRequest(snapshot, LeagueLobbyRoomAction.BotRemove, 1,
                null, out method, out path, out body) && method == "DELETE" && path.EndsWith("/bot-1/old-uuid/100"),
                "Bot remove must use both observed identities and team.");
            observed.PartyId = snapshot.PartyId;
            observed.Bots = new List<LeagueLobbyBot> { new LeagueLobbyBot { Uuid = uuid, Team = 100, Champion = 22, Difficulty = 2 } };
            Require(LeagueLobbyRoomService.Confirms(snapshot, observed, LeagueLobbyRoomAction.BotEdit, 1002212, uuid) &&
                LeagueLobbyRoomService.Confirms(snapshot, observed, LeagueLobbyRoomAction.BotRemove, 1),
                "Bot mutation must confirm exact UUID and old identity removal.");
            snapshot.Bots[0].Position = "TOP";
            snapshot.BotRoleRecommendations = LeagueLobbyRoomService.ParseBotRoleRecommendations(Bytes(
                "{\"22\":{\"recommendedPositions\":[\"TOP\",\"BOTTOM\"]},\"55\":{\"recommendedPositions\":[\"FILL\"]}}"));
            Require(snapshot.BotRoleRecommendations.Count == 1 && snapshot.BotAddPosition(2212) == "BOTTOM" &&
                LeagueMatchmakingWriteApiClient.TryBuildRoomChoiceRequest(snapshot, LeagueLobbyRoomAction.BotAdd, 2212,
                    uuid, out method, out path, out body) && body.Contains("\"position\":\"BOTTOM\""),
                "New bots prefer an observed recommendation that is not occupied by the team's existing bots.");
            observed.Bots[0].Position = "TOP";
            Require(!LeagueLobbyRoomService.Confirms(snapshot, observed, LeagueLobbyRoomAction.BotAdd, 2212, uuid),
                "A mismatching observed placement must not confirm the add.");
            observed.Bots[0].Position = "BOTTOM";
            Require(LeagueLobbyRoomService.Confirms(snapshot, observed, LeagueLobbyRoomAction.BotAdd, 2212, uuid),
                "A supported position and exact new bot UUID must be confirmed.");
            snapshot.ShowPositions = true; snapshot.IsSpectator = false; snapshot.Bots[0].Position = "TOP";
            Require(!snapshot.AllowsBot(LeagueLobbyRoomAction.BotPosition, 11) &&
                !snapshot.AllowsBot(LeagueLobbyRoomAction.BotPosition, 16) &&
                LeagueMatchmakingWriteApiClient.TryBuildRoomChoiceRequest(snapshot, LeagueLobbyRoomAction.BotPosition, 13,
                    null, out method, out path, out body) && method == "POST" && path.EndsWith("/bot-1/old-uuid") &&
                    body.Contains("\"position\":\"MIDDLE\"") && body.Contains("\"botUuid\":\"old-uuid\""),
                "Position selection must preserve the current bot UUID and reject unchanged or unsupported roles.");
            observed.IsCustom = true;
            observed.Bots = new List<LeagueLobbyBot> { new LeagueLobbyBot { Id = "bot-1", Uuid = "old-uuid",
                Team = 100, Champion = 22, Difficulty = 2, Position = "MIDDLE" } };
            Require(LeagueLobbyRoomService.Confirms(snapshot, observed, LeagueLobbyRoomAction.BotPosition, 13),
                "The exact existing bot and requested position must be confirmed.");
            observed.Bots[0].Uuid = uuid;
            Require(!LeagueLobbyRoomService.Confirms(snapshot, observed, LeagueLobbyRoomAction.BotPosition, 13),
                "A different bot occupying the requested role is not a confirmation.");
            Require(!LeagueLobbyRoomService.Confirms(snapshot, snapshot, LeagueLobbyRoomAction.BotAdd, 2212, uuid),
                "Unchanged room cannot confirm an add.");
        }

        private static void ValidateCustomRoomLifecycle()
        {
            var api = new RoomFixture();
            var service = new LeagueLobbyRoomService(api, api, () => api.Owner);
            string method, path, body;
            Require(LeagueMatchmakingWriteApiClient.TryBuildRoomRequest(LeagueLobbyRoomAction.CustomCreate, 5,
                out method, out path, out body) && method == "POST" && path == LeagueLiveDataService.LobbyPath &&
                body.Contains("\"customGameLobby\":") && body.Contains("\"gameMode\":\"CLASSIC\"") &&
                body.Contains("\"mapId\":11") && body.Contains("\"teamSize\":5") &&
                body.Contains("\"spectatorPolicy\":\"NotAllowed\"") && body.Contains("\"lobbyPassword\":null"),
                "Custom creation must use the explicit ordinary Rift preset.");
            Require(!LeagueMatchmakingWriteApiClient.TryBuildRoomRequest(LeagueLobbyRoomAction.CustomCreate, 6,
                out method, out path, out body) &&
                LeagueMatchmakingWriteApiClient.TryBuildRoomRequest(LeagueLobbyRoomAction.CustomStart, 0,
                    out method, out path, out body) && path == LeagueLobbyRoomService.CustomStartPath && body == null,
                "Custom room action contract drifted.");
            var snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(snapshot.CanCreateCustom && !snapshot.CanStartCustom && snapshot.Friends != null,
                "Only the ordinary creation preset is available without a room.");
            var result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.CustomCreate, 5, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Snapshot.IsCustom && result.Snapshot.CustomMap == 11 &&
                result.Snapshot.CustomName == LeagueLobbyRoomService.CustomRoomName &&
                result.Snapshot.Friends != null && result.Snapshot.BotChoices != null && api.Writes == 1,
                "Custom creation must confirm the configuration and refresh on-demand choices.");
            snapshot = result.Snapshot;
            Require(!snapshot.CanCreateCustom && !snapshot.CanStartCustom &&
                !snapshot.Allows(LeagueLobbyRoomAction.CustomStart, 0), "Do not replace an existing room or start without eligibility.");
            result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.CustomStart, 0, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "Ineligible start must not emit a request.");
            api.CanStart = true;
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(snapshot.CanStartCustom, "Eligible ordinary custom lobby must expose start.");
            api.Leader = false;
            result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.CustomStart, 0, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 1, "Former leader must not start the room.");
            api.Leader = true;
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            api.Apply = false;
            result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.CustomStart, 0, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && api.Writes == 2, "HTTP success alone must not confirm start.");
            result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.CustomStart, 0, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified" && api.Writes == 2, "Unknown start must not be repeated.");
            api.Phase = "ChampSelect";
            Require(service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult() == null,
                "Ordinary room reads must stay unavailable in champion select.");

            api = new RoomFixture { Phase = "Lobby", Extended = true, Custom = true, CanStart = true };
            service = new LeagueLobbyRoomService(api, api, () => api.Owner);
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.CustomStart, 0, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Snapshot == null && api.Phase == "ChampSelect" && api.Writes == 1,
                "Start must observe champion selection and clear the room controls.");

            api = new RoomFixture { CustomName = "Wrong room" };
            service = new LeagueLobbyRoomService(api, api, () => api.Owner);
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.CustomCreate, 5, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "unverified", "A different custom configuration must not confirm creation.");
            api = new RoomFixture { ChangeAccountOnRead = 2 };
            service = new LeagueLobbyRoomService(api, api, () => api.Owner);
            Require(service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult() == null && api.Writes == 0,
                "Changed account during catalog read must invalidate the snapshot.");
        }

        private static void ValidateCustomRoomOptions()
        {
            var options = new LeagueLobbyCustomOptions { Name = "周末 \"好友\" 房", Password = "test:123" };
            string method, path, body;
            Require(LeagueMatchmakingWriteApiClient.TryBuildRoomRequest(LeagueLobbyRoomAction.CustomQueue, 123551,
                out method, out path, out body, options) && method == "POST" && path == LeagueLiveDataService.LobbyPath,
                "Explicit room settings must build a scoped custom request.");
            var parsed = new System.Web.Script.Serialization.JavaScriptSerializer()
                .DeserializeObject(body) as Dictionary<string, object>;
            var custom = parsed["customGameLobby"] as Dictionary<string, object>;
            Require((string)custom["lobbyName"] == options.Name && (string)custom["lobbyPassword"] == options.Password,
                "Room name and password must be serialized exactly without delimiter corruption.");
            Require(!LeagueMatchmakingWriteApiClient.TryBuildRoomRequest(LeagueLobbyRoomAction.Queue, 430,
                out method, out path, out body, options), "Custom settings must not apply to matchmaking.");
            Require(!new LeagueLobbyCustomOptions { Name = " ", Password = "" }.Valid &&
                !new LeagueLobbyCustomOptions { Name = "room", Password = "x\n" }.Valid &&
                !new LeagueLobbyCustomOptions { Name = "room", Password = new string('x', 33) }.Valid,
                "Reject invalid or oversized custom settings before writing.");
            var api = new RoomFixture();
            var service = new LeagueLobbyRoomService(api, api, () => api.Owner);
            var snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            var result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.CustomCreate, 5, CancellationToken.None,
                new LeagueLobbyCustomOptions { Name = "Named room", Password = "test" }).GetAwaiter().GetResult();
            Require(result.State == "password-unverified" && result.Snapshot.CustomName == "Named room" && api.Writes == 1,
                "Verify the named room but never claim password protection without readback.");
            api = new RoomFixture { Catalog = "[" + CustomQueueEntry(1235, 11, "CLASSIC", 5, "Available", true) + "]" };
            service = new LeagueLobbyRoomService(api, api, () => api.Owner);
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.CustomQueue, 123551, CancellationToken.None,
                new LeagueLobbyCustomOptions { Name = "Modern room", Password = "" }).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Snapshot.CustomName == "Modern room" && api.Writes == 1,
                "Named modern creation must confirm the selected name and configuration.");
            api = new RoomFixture();
            service = new LeagueLobbyRoomService(api, api, () => api.Owner);
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.CustomCreate, 5, CancellationToken.None,
                new LeagueLobbyCustomOptions { Name = "", Password = "" }).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Invalid room settings must not write.");
        }

        private static void ValidateCustomQueueCatalog()
        {
            var modern = CustomQueueEntry(1234, 11, "CLASSIC", 5, "Available", true);
            var aram = CustomQueueEntry(1235, 12, "ARAM", 3, "Available", true);
            var legacy = CustomQueueEntry(0, 11, "CLASSIC", 5, "Available", true);
            var hidden = CustomQueueEntry(1236, 11, "CLASSIC", 5, "Available", false);
            var restricted = CustomQueueEntry(1237, 11, "CLASSIC", 5, "PlatformDisabled", true);
            var practice = CustomQueueEntry(1238, 11, "PRACTICETOOL", 5, "Available", true);
            var api = new RoomFixture { Catalog = "[" + string.Join(",", new[] {
                QueueEntry(430, "Available", true), modern, aram, legacy, hidden, restricted, practice }) + "]" };
            var service = new LeagueLobbyRoomService(api, api, () => api.Owner);
            var snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(snapshot.CanCreateCustomQueue && !snapshot.CanCreateCustom && snapshot.CustomQueues.Count == 2 &&
                snapshot.QueueChoices.Count == 1 && snapshot.QueueChoices.ContainsKey(430) &&
                !snapshot.Allows(LeagueLobbyRoomAction.Queue, 1234) &&
                !snapshot.AllowsCustomQueue(123551) && snapshot.AllowsCustomQueue(123533) &&
                !snapshot.AllowsCustomQueue(123651) && !snapshot.AllowsCustomQueue(123751),
                "Modern custom queues must be separated, available, visible, ordinary and capacity bounded.");
            string method, path, body;
            Require(LeagueMatchmakingWriteApiClient.TryBuildRoomRequest(LeagueLobbyRoomAction.CustomQueue, 123533,
                out method, out path, out body) && method == "POST" && path == LeagueLiveDataService.LobbyPath &&
                body.Contains("\"queueId\":1235") && body.Contains("\"teamSize\":3") &&
                body.Contains("\"spectatorPolicy\":\"FriendsAllowed\"") && !body.Contains("\"mapId\""),
                "Modern room creation must select the actual custom queue and explicit options.");
            api.Catalog = "[" + CustomQueueEntry(1235, 12, "ARAM", 4, "Available", true) + "]";
            var result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.CustomQueue, 123533, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0, "Changed catalog configuration must invalidate selection.");
            api.Catalog = "[" + aram + "]";
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            api.CustomMap = 12; api.CustomMode = "ARAM";
            result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.CustomQueue, 123533, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Snapshot.QueueId == 1235 &&
                result.Snapshot.CustomTeamSize == 3 && result.Snapshot.SpectatorPolicy == "FriendsAllowed" &&
                api.Writes == 1, "Confirm the selected modern room queue and all requested options.");
            api = new RoomFixture { Catalog = "[" + legacy + "," + restricted + "]" };
            service = new LeagueLobbyRoomService(api, api, () => api.Owner);
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(!snapshot.CanCreateCustom && !snapshot.CanCreateCustomQueue,
                "An unavailable modern custom queue must not enable legacy fallback.");
            api.Catalog = "[" + modern + "," + modern + "]";
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(snapshot.QueueChoices == null && !snapshot.CanCreateCustomQueue && !snapshot.CanCreateCustom,
                "Duplicate queue identity must invalidate both catalogs.");
        }

        private static string CustomQueueEntry(int id, int map, string mode, int size, string availability, bool visible)
        {
            var entry = QueueEntry(id, availability, visible);
            return entry.Substring(0, entry.Length - 1) + ",\"isCustom\":true,\"mapId\":" + map +
                ",\"gameMode\":\"" + mode + "\",\"numPlayersPerTeam\":" + size + "}";
        }

        private static void ValidateExtendedRoomActions()
        {
            var api = new RoomFixture { Phase = "Lobby", Queue = 420, Extended = true };
            var service = new LeagueLobbyRoomService(api, api, () => api.Owner);
            string method, path, body;
            Require(LeagueMatchmakingWriteApiClient.TryBuildRoomRequest(LeagueLobbyRoomAction.Positions, 35,
                out method, out path, out body) && method == "PUT" &&
                path == "/lol-lobby/v1/lobby/members/localMember/position-preferences" &&
                body.Contains("\"firstPreference\":\"MIDDLE\"") && body.Contains("\"secondPreference\":\"UTILITY\""),
                "Role request must use the exact documented body and path.");
            Require(!LeagueMatchmakingWriteApiClient.TryBuildRoomRequest(LeagueLobbyRoomAction.Positions, 33,
                out method, out path, out body), "Duplicate preferred positions must not be sent.");
            Require(LeagueMatchmakingWriteApiClient.TryBuildRoomRequest(LeagueLobbyRoomAction.GrantInvite, 3000000002L,
                out method, out path, out body) && path.EndsWith("/3000000002/grant-invite"), "Grant invite route mismatch.");
            Require(LeagueMatchmakingWriteApiClient.TryBuildRoomRequest(LeagueLobbyRoomAction.RevokeInvite, 3000000002L,
                out method, out path, out body) && path.EndsWith("/3000000002/revoke-invite"), "Revoke invite route mismatch.");
            Require(LeagueMatchmakingWriteApiClient.TryBuildRoomRequest(LeagueLobbyRoomAction.Spectator, 0,
                out method, out path, out body) && path.EndsWith("/team/SPECTATOR"), "Spectator route mismatch.");
            var snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(snapshot.CanSetPositions && !snapshot.CanSpectate &&
                snapshot.Allows(LeagueLobbyRoomAction.GrantInvite, 3000000002L) &&
                !snapshot.Allows(LeagueLobbyRoomAction.RevokeInvite, 3000000002L), "Initial explicit capabilities mismatch.");
            var result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.Positions, 35, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Snapshot.FirstRole == 3 && result.Snapshot.SecondRole == 5,
                "Both selected roles must be read back.");
            result = service.ApplyAsync(result.Snapshot, LeagueLobbyRoomAction.GrantInvite, 3000000002L, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Snapshot.Allows(LeagueLobbyRoomAction.RevokeInvite, 3000000002L),
                "Grant must confirm the target permission.");
            result = service.ApplyAsync(result.Snapshot, LeagueLobbyRoomAction.RevokeInvite, 3000000002L, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && api.Writes == 3, "Revoke must confirm the target permission.");
            api.Custom = true;
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(!snapshot.CanSpectate, "NotAllowed policy must prohibit spectator transition.");
            api.Policy = "LobbyAllowed";
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(snapshot.CanSpectate, "Eligible custom lobby must expose spectator transition.");
            result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.Spectator, 0, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Snapshot.IsSpectator == true && !result.Snapshot.CanSpectate &&
                !result.Snapshot.CanSetPositions && api.Writes == 4, "Spectator transition must verify the local member.");
            api.Extended = false;
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(!snapshot.CanSetPositions && !snapshot.CanSpectate &&
                !snapshot.Allows(LeagueLobbyRoomAction.GrantInvite, 3000000002L),
                "Absent permission and eligibility fields must never authorize new actions.");
        }

        private static void ValidateDynamicRoomCatalog()
        {
            var api = new RoomFixture
            {
                Catalog = "[" + QueueEntry(1090, "Available", true) + "," +
                    QueueEntry(420, "PlatformDisabled", true) + "," + QueueEntry(450, "Available", false) + "]"
            };
            var service = new LeagueLobbyRoomService(api, api, () => api.Owner);
            var snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(snapshot != null && snapshot.QueueChoices.Count == 1 &&
                snapshot.Allows(LeagueLobbyRoomAction.Queue, 1090) &&
                !snapshot.Allows(LeagueLobbyRoomAction.Queue, 420) &&
                !snapshot.Allows(LeagueLobbyRoomAction.Queue, 450),
                "Only currently visible and available queues may be selected.");
            api.Catalog = "[]";
            var result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.Queue, 1090, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "stale" && api.Writes == 0 && !result.Snapshot.CanQueue,
                "A removed queue must not be written using a stale UI snapshot.");
            api.Catalog = "[" + QueueEntry(1090, "Available", true) + "]";
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.Queue, 1090, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && result.Snapshot.QueueId == 1090 && api.Writes == 1,
                "A newly observed non-preset queue must use the same verified creation transaction.");
            api.Catalog = null;
            snapshot = service.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(snapshot != null && snapshot.QueueChoices == null && !snapshot.CanQueue && snapshot.CanLeave,
                "Unavailable catalog must not disable unrelated lobby actions or enable unverified queue writes.");
            result = service.ApplyAsync(snapshot, LeagueLobbyRoomAction.Leave, 0, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.State == "confirmed" && api.Writes == 2, "Leaving must not depend on catalog availability.");
            Require(LeagueLobbyRoomService.ParseQueueCatalog(Bytes("[" + QueueEntry(1090, "Available", true) +
                "," + QueueEntry(1090, "PlatformDisabled", true) + "]")) == null,
                "Conflicting duplicate queue identities must fail closed.");
        }

        private static string QueueEntry(int id, string availability, bool visible)
        {
            return "{\"id\":" + id + ",\"name\":\"队列 " + id + "\",\"queueAvailability\":\"" +
                availability + "\",\"isVisible\":" + (visible ? "true" : "false") + "}";
        }

        private sealed class RoomFixture : ILeagueClientApi, ILeagueLobbyRoomWriteApi, ILeagueLobbyCustomWriteApi, ILeagueLobbyRoomChoiceWriteApi
        {
            internal LeagueClientSession Owner = new LeagueClientSession("LeagueClientUx", 42, 5001, "fixture",
                "https", "smoke", "HN1", "TENCENT");
            internal string Phase = "None";
            internal bool Apply = true;
            internal bool Leader = true;
            internal int Queue;
            internal int Writes;
            internal int StatusCode = 204;
            internal bool Extended, Custom, Spectator, Invite, CanStart;
            internal string CustomName = LeagueLobbyRoomService.CustomRoomName, CustomMode = "CLASSIC";
            internal int CustomMap = 11, CustomSize = 5;
            internal int AccountReads, ChangeAccountOnRead;
            internal string ListedGames = "[]";
            internal int ListedGameReads;
            internal int FirstRole = 1, SecondRole = 2;
            internal string Policy = "NotAllowed";
            private static string Flag(bool value) { return value ? "true" : "false"; }
            internal string Catalog = "[" + string.Join(",", new[] { 420, 440, 430, 400, 450, 3270 }
                .Select(id => QueueEntry(id, "Available", true))) + "," + CustomQueueEntry(0, 11, "CLASSIC", 5, "Available", true) + "]";
            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (path == LeagueLobbyRoomService.CustomGamesPath)
                {
                    ListedGameReads++;
                    return Task.FromResult(Bytes(ListedGames));
                }
                if (path == LeagueLobbyRoomService.QueueCatalogPath)
                    return Task.FromResult(Bytes(Catalog));
                if (path == LeaguePostGameAutomationController.GameflowPhasePath)
                    return Task.FromResult(Bytes("\"" + Phase + "\""));
                if (path == LeaguePostGameAutomationController.CurrentSummonerPath)
                {
                    AccountReads++;
                    return Task.FromResult(Bytes(ChangeAccountOnRead > 0 && AccountReads >= ChangeAccountOnRead
                        ? "{\"summonerId\":3000000009}" : "{\"summonerId\":3000000001}"));
                }
                if (path == LeagueFriendActivityService.FriendsPath)
                    return Task.FromResult(Bytes("[{\"summonerId\":3000000003,\"puuid\":\"friend-123\",\"gameName\":\"Friend\",\"availability\":\"chat\",\"lol\":{}}]"));
                if (path == LeagueLobbyRoomService.BotsEnabledPath) return Task.FromResult(Bytes("true"));
                if (path == LeagueLobbyRoomService.AvailableBotsPath)
                    return Task.FromResult(Bytes("[{\"id\":22,\"name\":\"Ashe\",\"active\":true,\"botDifficulties\":[\"EASY\"]}]"));
                if (path == LeagueLiveDataService.LobbyPath && Phase == "Lobby" && Extended)
                    return Task.FromResult(Bytes("{\"partyId\":\"fixture-party\",\"canStartActivity\":" + Flag(CanStart) + ",\"gameConfig\":{\"queueId\":" + Queue +
                        ",\"showPositionSelector\":" + Flag(!Custom) + ",\"isCustom\":" + Flag(Custom) +
                        ",\"mapId\":" + CustomMap + ",\"gameMode\":\"" + CustomMode + "\",\"maxTeamSize\":" + CustomSize + ",\"customLobbyName\":\"" + CustomName +
                        "\",\"customTeam100\":[{\"isBot\":false}],\"customTeam200\":[{\"isBot\":false}],\"customSpectatorPolicy\":\"" + Policy +
                        "\"},\"invitations\":[],\"localMember\":{\"summonerId\":3000000001,\"isLeader\":" +
                        Flag(Leader) + ",\"isSpectator\":" + Flag(Spectator) + ",\"allowedInviteOthers\":true,\"allowedToggleInvite\":true,\"firstPositionPreference\":\"" +
                        LeagueLobbyRoomService.RoleName(FirstRole) + "\",\"secondPositionPreference\":\"" +
                        LeagueLobbyRoomService.RoleName(SecondRole) + "\"},\"members\":[{\"summonerId\":3000000001,\"isLeader\":" +
                        Flag(Leader) + "},{\"summonerId\":3000000002,\"isLeader\":" + Flag(!Leader) +
                        ",\"allowedInviteOthers\":" + Flag(Invite) + "}]}"));
                if (path == LeagueLiveDataService.LobbyPath && Phase == "Lobby")
                    return Task.FromResult(Bytes("{\"partyId\":\"fixture-party\",\"gameConfig\":{\"queueId\":" + Queue +
                        "},\"localMember\":{\"summonerId\":3000000001,\"isLeader\":" + (Leader ? "true" : "false") +
                        "},\"members\":[{\"summonerId\":3000000001,\"isLeader\":" + (Leader ? "true" : "false") +
                        "},{\"summonerId\":3000000002,\"isLeader\":" + (Leader ? "false" : "true") + "}]}"));
                return Task.FromResult<byte[]>(null);
            }
            public Task<LeagueClientWriteResponse> TryApplyRoomChoiceAsync(LeagueLobbyRoomSnapshot snapshot,
                LeagueLobbyRoomAction action, long value, string uuid, CancellationToken token)
            {
                Require(action == LeagueLobbyRoomAction.JoinListedRoom && snapshot.CanJoinListedRoom(value),
                    "Only the observed, selected public room is permitted by this fixture.");
                return TryApplyRoomAsync(action, value, snapshot.Owner, token);
            }
            public Task<LeagueClientWriteResponse> TryCreateCustomAsync(LeagueLobbyRoomAction action, long value,
                LeagueLobbyCustomOptions options, LeagueClientSession expected, CancellationToken token)
            {
                if (Apply) CustomName = options.Name;
                return TryApplyRoomAsync(action, value, expected, token);
            }
            public Task<LeagueClientWriteResponse> TryApplyRoomAsync(LeagueLobbyRoomAction action, long value,
                LeagueClientSession expected, CancellationToken token)
            {
                Require(LeagueEncounterReplayService.SessionMatches(expected, Owner), "Room transport owner changed.");
                Writes++;
                if (Apply)
                {
                    if (action == LeagueLobbyRoomAction.Queue) { Phase = "Lobby"; Queue = (int)value; Custom = false; }
                    if (action == LeagueLobbyRoomAction.CustomCreate) { Phase = "Lobby"; Extended = Custom = true; Queue = 0; Policy = "NotAllowed"; }
                    if (action == LeagueLobbyRoomAction.CustomQueue)
                    {
                        Phase = "Lobby"; Extended = Custom = true; Queue = (int)(value / 100);
                        CustomSize = (int)(value % 100 / 10); Policy = LeagueLobbyRoomService.CustomPolicy(value % 10);
                    }
                    if (action == LeagueLobbyRoomAction.CustomStart) Phase = "ChampSelect";
                    if (action == LeagueLobbyRoomAction.JoinListedRoom) { Phase = "Lobby"; Extended = Custom = true; }
                    if (action == LeagueLobbyRoomAction.Promote) Leader = false;
                    if (action == LeagueLobbyRoomAction.Leave) Phase = "None";
                    if (action == LeagueLobbyRoomAction.Positions) { FirstRole = (int)(value / 10); SecondRole = (int)(value % 10); }
                    if (action == LeagueLobbyRoomAction.GrantInvite) Invite = true;
                    if (action == LeagueLobbyRoomAction.RevokeInvite) Invite = false;
                    if (action == LeagueLobbyRoomAction.Spectator) Spectator = true;
                }
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = StatusCode });
            }
        }

        private const string First = "{\"summonerId\":3000000001,\"puuid\":\"fixture-a\",\"obfuscatedSummonerId\":0,\"obfuscatedPuuid\":\"\"}";
        private const string Second = "{\"summonerId\":3000000002,\"puuid\":\"fixture-b\",\"obfuscatedSummonerId\":0,\"obfuscatedPuuid\":\"\"}";
        private static byte[] Bytes(string value) { return value == null ? null : Encoding.UTF8.GetBytes(value); }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void ValidateScopedMute()
        {
            var owner = new LeagueClientSession("fixture", 1, 12345, "fixture-a", "https", "fixture", "HN1");
            var expected = new LeagueBenchQuickPickState
                { SessionAvailable = true, GameId = 123, LocalPlayerCellId = 0, ClientSession = owner };
            var fixture = new ScopedMuteFixture { Owner = owner };
            var result = new LeagueChampSelectMuteService(fixture, fixture)
                .MuteAllAsync(CancellationToken.None, owner, expected).GetAwaiter().GetResult();
            Require(result.Succeeded == 1 && result.Unidentified == 1 && fixture.Writes == 1,
                "Mute did not distinguish one visible identity and one unidentified player.");
            foreach (var mode in new[] { "changed-draft", "after-state", "owner-change", "duplicate-cell", "unknown-draft",
                "alias-conflict", "duplicate-alias", "malformed-muted", "invalid-id" })
            {
                fixture = new ScopedMuteFixture { Owner = owner, Mode = mode };
                result = new LeagueChampSelectMuteService(fixture, fixture)
                    .MuteAllAsync(CancellationToken.None, owner, expected).GetAwaiter().GetResult();
                Require(result.StateUnavailable && fixture.Writes == 0, "Mute wrote across invalid scope: " + mode);
            }
            fixture = new ScopedMuteFixture { Owner = owner, Mode = "rejected" };
            result = new LeagueChampSelectMuteService(fixture, fixture)
                .MuteAllAsync(CancellationToken.None, owner, expected).GetAwaiter().GetResult();
            Require(result.StateUnavailable && result.Failed == 1 && fixture.Writes == 1,
                "Rejected mute did not stop the remaining batch.");
            fixture = new ScopedMuteFixture { Owner = owner, Mode = "legacy" };
            result = new LeagueChampSelectMuteService(fixture, fixture)
                .MuteAllAsync(CancellationToken.None, owner, expected).GetAwaiter().GetResult();
            Require(result.Succeeded == 1 && fixture.Writes == 1 && fixture.LegacyReads > 1,
                "Legacy read fallback was not retained within the scoped operation.");
        }

        private sealed class ScopedMuteFixture : ILeagueClientApi, ILeagueChampSelectMuteWriteApi, ILeagueClientAssetSessionSource
        {
            public LeagueClientSession Owner;
            public LeagueClientSession AssetSession => Owner;
            public string Mode;
            public int Writes, LegacyReads;
            private bool _muted, _readMute;

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (path == LeagueChampSelectMuteService.PhasePath) return Task.FromResult(Bytes("\"ChampSelect\""));
                if (path == LeagueChampSelectMuteService.MutedPlayersPath)
                {
                    _readMute = true;
                    if (Mode == "owner-change") Owner = null;
                    if (Mode == "alias-conflict") return Task.FromResult(Bytes("[" + First.Replace("fixture-a", "different-alias") + "]"));
                    if (Mode == "malformed-muted") return Task.FromResult(Bytes("[" + First.Replace("\"fixture-a\"", "true") + "]"));
                    return Task.FromResult(Bytes(_muted ? "[" + First + "]" : "[]"));
                }
                if (path == LeagueChampSelectMuteService.SessionPath && Mode == "legacy")
                    return Task.FromResult<byte[]>(null);
                if (path == LeagueLiveDataService.ChampSelectSessionPath) LegacyReads++;
                var game = Mode == "unknown-draft" ? 0 : Mode == "changed-draft" || Mode == "after-state" && _readMute ? 124 : 123;
                var cell = Mode == "duplicate-cell" ? 1 : 2;
                var first = Mode == "invalid-id" ? First.Replace("3000000001", "\"3000000001\"") : First;
                var other = Mode == "duplicate-alias" ? ",\"summonerId\":3000000001" : Mode == "rejected" ? "," + Second.Substring(1, Second.Length - 2) : "";
                if (Mode == "invalid-id")
                    return Task.FromResult(Bytes("{\"gameId\":" + game + ",\"localPlayerCellId\":\"0\",\"myTeam\":[],\"theirTeam\":[]}"));
                return Task.FromResult(Bytes("{\"gameId\":" + game + ",\"localPlayerCellId\":0,\"myTeam\":[{\"cellId\":0},{\"cellId\":1," +
                    first.Substring(1) + "],\"theirTeam\":[{\"cellId\":" + cell + other + "}]}"));
            }

            public Task<LeagueClientWriteResponse> TryToggleAsync(string identityJson, LeagueClientSession expected, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Writes++;
                if (Mode == "rejected") return Task.FromResult(new LeagueClientWriteResponse { StatusCode = 409 });
                _muted = !_muted;
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = 204 });
            }
        }

        private sealed class FakeClient : ILeagueClientApi, ILeagueChampSelectMuteWriteApi
        {
            public string Phase = "ChampSelect";
            public string MutedOverride;
            public bool ChangeRoster;
            public bool UncertainWrite;
            public bool FriendFailure;
            public bool LootFailure;
            public bool MissionFailure;
            public string MissionBody;
            public string BlockedBody;
            public string EogBody, ArenaBody, ArenaFlow, ArenaAfter;
            public byte[] EogBytes;
            public int SearchReads;
            public int PartySearchReads, LobbyReads, ServiceNoticeReads, ShutdownReads;
            public string ServiceNoticeBody, ShutdownBody, SearchBody;
            public bool ServiceNoticeFailure;
            public bool ChangeParty;
            public string PartyRoomBody = "{\"partyId\":\"fixture-party\",\"gameConfig\":{\"queueId\":450},\"localMember\":{\"summonerId\":1},\"members\":[{\"summonerId\":1}]}";
            public string PartyErrorBody = "{\"errors\":[{\"penalizedSummonerId\":1,\"errorType\":\"QUEUE_DODGER\",\"penaltyTimeRemaining\":39233.063}]}";
            public readonly List<string> Reads = new List<string>();
            public int Writes;
            private int _sessionReads;
            public readonly HashSet<string> Muted = new HashSet<string>(StringComparer.Ordinal);

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Reads.Add(path);
                string body = null;
                if (path == LeagueQueueStatusService.SearchPath)
                {
                    SearchReads++;
                    body = SearchBody ?? "{\"isCurrentlyInQueue\":false,\"errors\":[{\"errorType\":\"QUEUE_DODGER\",\"penaltyTimeRemaining\":39233.063}]}";
                }
                if (path == LeagueLeaverBusterService.PartySearchPath)
                { PartySearchReads++; body = PartyErrorBody; }
                if (path == LeagueServiceStatusService.TickerPath)
                {
                    ServiceNoticeReads++;
                    if (ServiceNoticeFailure) throw new InvalidOperationException("Fixture notice feed failure");
                    body = ServiceNoticeBody;
                }
                if (path == LeagueServiceStatusService.ShutdownPath)
                { ShutdownReads++; body = ShutdownBody; }
                if (path == LeagueMatchmakingAutomationController.LobbyPath)
                {
                    LobbyReads++;
                    body = ChangeParty && LobbyReads > 1 ? PartyRoomBody.Replace("fixture-party", "changed-party") : PartyRoomBody;
                }
                if (path == LeagueBlockedPlayersService.BlockedPlayersPath) body = BlockedBody;
                if (path == LeagueEndOfGameStatsService.StatsPath) return Task.FromResult(EogBytes ?? Bytes(EogBody));
                if (path == LeagueEndOfGameStatsService.GameClientStatsPath) body = ArenaBody;
                if (path == LeagueLiveDataService.GameflowSessionPath)
                {
                    body = ArenaFlow;
                    if (ArenaAfter != null && Reads.Count(x => x == path) % 2 == 0) body = ArenaAfter;
                }
                if (path == LeagueFriendActivityService.FriendsPath && FriendFailure) throw new InvalidOperationException("Fixture failure");
                if (path == LeagueChampSelectMuteService.PhasePath) body = "\"" + Phase + "\"";
                if (path == LeagueChampSelectMuteService.SessionPath)
                {
                    _sessionReads++;
                    body = "{\"localPlayerCellId\":0,\"gameId\":123,\"myTeam\":[{\"cellId\":0}," +
                           "{\"cellId\":1," + First.Substring(1) +
                           (ChangeRoster && _sessionReads > 1 ? "" : ",{\"cellId\":2," + Second.Substring(1)) +
                           "],\"theirTeam\":[]}";
                }
                if (path == LeagueChampSelectMuteService.MutedPlayersPath)
                    body = MutedOverride ?? ("[" + string.Join(",", Muted) + "]");
                if (path == LeagueRewardsOverviewService.PlayerLootPath)
                {
                    if (LootFailure) throw new InvalidOperationException("Fixture loot failure");
                    body = "[]";
                }
                if (path == LeagueRewardsOverviewService.MissionsPath)
                {
                    if (MissionFailure) throw new InvalidOperationException("Fixture mission failure");
                    body = MissionBody;
                }
                return Task.FromResult(Bytes(body));
            }

            public Task<LeagueClientWriteResponse> TryToggleAsync(string identityJson, LeagueClientSession expected, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Writes++;
                if (UncertainWrite) return Task.FromResult<LeagueClientWriteResponse>(null);
                if (!Muted.Add(identityJson)) Muted.Remove(identityJson);
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = 204 });
            }
        }
    }
}
