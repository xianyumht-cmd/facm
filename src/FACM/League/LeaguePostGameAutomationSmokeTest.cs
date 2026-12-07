using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FACM.Services;

namespace FACM.League
{
    internal static class LeaguePostGameAutomationSmokeTest
    {
        public static void Validate()
        {
            ValidateTransportFence();
            ValidateBallotCompatibility();
            ValidateDelayedBallotRefresh();
            ValidateHonorReadbackSafety();
            ValidateHonorStrategySelection();
            ValidateLimitedHonorCompletesPartialBallot();
            ValidateMultiVoteUsesFreshRetryBaseline();
            ValidateMultiVotePartyPriority();
            ValidateMultiVoteIncludesOpponents();
            ValidateMultiVoteStopsOnUnverifiedWrite();
            ValidateMultiVoteStopsOnChangedBallot();
            ValidateMultiVoteLegacySingleCompletion();
            ValidateMultiVoteCancellation();
            ValidateV2VerifiedByTeamChoices();
            ValidateV2VerifiedByNumericTeamChoices();
            ValidateResponseLostButAppliedDoesNotRetry();
            ValidateSafeRetryAfterReadbackProvesNotApplied();
            ValidateV2UnsupportedFallsBackToLegacy();
            ValidateNoVoteSkipsWrite();
            ValidateHonorDisableCancelsInFlightButPreservesReturn();
            ValidateExactlyOnceCycle();
            ValidateReturnOnly();
            ValidateReturnPhaseSafety();
            ValidateStatsDismissalAfterUnsupportedReturn();
            ValidateManualStatsDismissal();
            ValidateObservationLossDoesNotRearm();
            ValidateMissionCelebration();
            ValidateMissionRetryBudget();
            ValidateMissionChangedBeforeWrite();
            ValidatePhaseContract();
            ValidateSessionOwnerRotation();
        }

        private static void ValidateTransportFence()
        {
            Require(LeaguePostGameWriteApiClient.IsAllowedTargetForSmokeTest("POST", LeaguePostGameWriteApiClient.HonorV2Path),
                "Gate 6 transport blocked Honor V2 write.");
            Require(LeaguePostGameWriteApiClient.IsAllowedTargetForSmokeTest("POST", LeaguePostGameWriteApiClient.HonorBallotRefreshPath) &&
                    !LeaguePostGameWriteApiClient.IsAllowedTargetForSmokeTest("POST", LeaguePostGameWriteApiClient.HonorBallotRefreshPath + "?extra=1"),
                "Ballot refresh must be limited to the exact researched POST route.");
            Require(LeaguePostGameWriteApiClient.IsAllowedTargetForSmokeTest("POST", LeaguePostGameWriteApiClient.HonorPath),
                "Gate 6 transport blocked legacy honor write.");
            Require(LeaguePostGameWriteApiClient.IsAllowedTargetForSmokeTest("POST", LeaguePostGameWriteApiClient.HonorBallotSubmitPath),
                "Gate 6 transport blocked ballot submit.");
            Require(LeaguePostGameWriteApiClient.IsAllowedTargetForSmokeTest("POST", LeaguePostGameWriteApiClient.PlayAgainPath),
                "Gate 6 transport blocked play-again.");
            Require(LeaguePostGameWriteApiClient.IsAllowedTargetForSmokeTest("POST", LeaguePostGameWriteApiClient.DismissStatsPath) &&
                    !LeaguePostGameWriteApiClient.IsAllowedTargetForSmokeTest("GET", LeaguePostGameWriteApiClient.DismissStatsPath) &&
                    !LeaguePostGameWriteApiClient.IsAllowedTargetForSmokeTest("POST", LeaguePostGameWriteApiClient.DismissStatsPath + "?extra=1"),
                "Stats dismissal must use the exact sourced bodyless POST.");
            Require(LeaguePostGameWriteApiClient.IsAllowedTargetForSmokeTest("POST", LeaguePostGameWriteApiClient.SkipPreEndOfGamePath) &&
                !LeaguePostGameWriteApiClient.IsAllowedTargetForSmokeTest("GET", LeaguePostGameWriteApiClient.SkipPreEndOfGamePath),
                "Skip must use the exact researched POST route.");
            Require(LeaguePostGameWriteApiClient.IsAllowedTargetForSmokeTest("POST", LeaguePostGameWriteApiClient.CompleteMissionCelebrationPath),
                "Gate 6 transport blocked the pinned pre-end-of-game completion.");
            Require(!LeaguePostGameWriteApiClient.IsAllowedTargetForSmokeTest("POST", "/lol-pre-end-of-game/v1/complete/other"),
                "Gate 6 transport must not accept arbitrary sequence-event completion.");
            Require(!LeaguePostGameWriteApiClient.IsAllowedTargetForSmokeTest("POST", "/lol-matchmaking/v1/ready-check/accept"),
                "Gate 6 transport must hard-block ready-check accept.");
            Require(!LeaguePostGameWriteApiClient.IsAllowedTargetForSmokeTest("PATCH", "/lol-champ-select/v1/session/actions/1"),
                "Gate 6 transport must hard-block Champ Select action writes.");
            Require(!LeaguePostGameWriteApiClient.IsAllowedTargetForSmokeTest("DELETE", LeaguePostGameWriteApiClient.PlayAgainPath),
                "Gate 6 transport must reject non-POST verbs.");
        }

        private static void ValidateBallotCompatibility()
        {
            var read = new FakeReadApi();
            var write = new FakePostGameWriteApi();
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                var modern = controller.ParseBallot(Bytes(BallotJson(1, true, true, null)));
                Require(modern != null && modern.GameId == 123 && modern.Votes == 1 && modern.HasVoteCount,
                    "Current Honor V2 numVotes/gameId did not parse.");
                Require(modern.Allies.Count == 2 && modern.Allies.Any(item => item.SummonerId == 101),
                    "Current eligibleAllies/summonerId did not parse.");
                Require(modern.HonoredPuuids.Count == 0, "Empty honoredPlayers should stay empty.");

                var honored = controller.ParseBallot(Bytes(BallotJson(0, true, true, "ally-a")));
                Require(honored != null && honored.HonoredPuuids.Contains("ally-a"),
                    "Current honoredPlayers readback did not parse.");

                var legacyShape = controller.ParseBallot(Bytes(
                    "{\"gameId\":456,\"votePool\":{\"votes\":1},\"eligiblePlayers\":[{\"puuid\":\"ally-old\",\"summonerID\":202,\"botPlayer\":false}]}"));
                Require(legacyShape != null && legacyShape.GameId == 456 && legacyShape.Votes == 1 && legacyShape.HasVoteCount,
                    "Compatible votePool/eligiblePlayers ballot did not parse.");
                Require(legacyShape.Allies.Count == 1 && legacyShape.Allies[0].SummonerId == 202,
                    "eligiblePlayers/summonerID compatibility parsing failed.");
                var partial = controller.ParseBallot(Bytes(MultiBallotJson(3, "prior-player")));
                var exhausted = controller.ParseBallot(Bytes(MultiBallotJson(1, "prior-player", "ally-a")));
                Require(partial.HasVoteCount && partial.Votes == 2 && exhausted.HasVoteCount && exhausted.Votes == 0,
                    "Client vote pool is a total and must deduct already selected players.");
                var invalid = controller.ParseBallot(Bytes("{\"gameId\":456,\"votePool\":{\"votes\":1},\"honoredPlayers\":{}}"));
                Require(!invalid.HasVoteCount, "Malformed selection evidence must not create votes.");
            }
            Require(LeaguePostGameAutomationController.BallotPath == "/lol-honor-v2/v1/ballot",
                "Honor V2 ballot path must not rely on a trailing-slash redirect.");
        }

        private static void ValidateDelayedBallotRefresh()
        {
            var read = StandardRead();
            read.Set(LeaguePostGameAutomationController.GameflowSessionPath, "{\"gameData\":{\"gameId\":123}}");
            read.Set(LeaguePostGameAutomationController.BallotPath, "{\"gameId\":123,\"eligibleAllies\":[]}");
            var write = new FakePostGameWriteApi();
            write.OnRefresh = () => read.Set(LeaguePostGameAutomationController.BallotPath, BallotJson(1, true, true, null));
            write.OnV2Call = count => read.Set(LeaguePostGameAutomationController.BallotPath, BallotJson(0, true, true, "ally-a"));
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                var invalid = controller.ParseBallot(Bytes("{\"gameId\":123,\"numVotes\":null,\"eligibleAllies\":[{\"puuid\":\"a\"}]}"));
                Require(invalid != null && !invalid.HasVoteCount && invalid.Votes == 0,
                    "Unknown votes must not be interpreted as a usable ballot or synthetic one vote.");
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
                Require(controller.LastHonorStatus != null && controller.LastHonorStatus.State == "success",
                    "Delayed ballot did not recover after refresh.");
            }
            Require(write.Calls.Count == 2 && write.Calls[0].Path == LeaguePostGameWriteApiClient.HonorBallotRefreshPath &&
                    write.Calls[1].Path == LeaguePostGameWriteApiClient.HonorV2Path,
                "An incomplete ballot must refresh once before voting, never vote blindly.");

            read = StandardRead();
            read.Set(LeaguePostGameAutomationController.GameflowSessionPath, "{\"gameData\":{\"gameId\":456}}");
            write = new FakePostGameWriteApi();
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count == 1 && write.Calls[0].Path == LeaguePostGameWriteApiClient.HonorBallotRefreshPath &&
                        controller.LastHonorStatus != null && controller.LastHonorStatus.Detail == "ballot-timeout",
                    "A stale game ballot must not receive a vote.");
            }
        }

        private static void ValidateHonorReadbackSafety()
        {
            var read = StandardRead();
            var write = new FakePostGameWriteApi();
            write.OnV2Call = count => read.Set(LeaguePostGameAutomationController.BallotPath, BallotJson(0, true, true, null));
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
                Require(controller.LastHonorStatus != null && controller.LastHonorStatus.State == "unknown",
                    "A reduced vote count alone cannot confirm the selected recipient.");
            }

            read = StandardRead();
            write = new FakePostGameWriteApi();
            write.OnV2Call = count =>
            {
                read.Set(LeaguePostGameAutomationController.BallotPath, BallotJson(0, true, true, null).Replace("123", "456"));
                read.Set(LeaguePostGameAutomationController.TeamChoicesPath, "[101]");
            };
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
                Require(controller.LastHonorStatus != null && controller.LastHonorStatus.State == "unknown",
                    "Another game's team choices must not confirm an honor.");
            }

            read = StandardRead();
            write = new FakePostGameWriteApi();
            write.V2Statuses.Enqueue(null);
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeaguePostGameWriteApiClient.HonorV2Path) == 1 &&
                        controller.LastHonorStatus != null && controller.LastHonorStatus.State == "unknown",
                    "A lost response without target confirmation must not trigger another vote.");
            }
        }

        private static void ValidateHonorStrategySelection()
        {
            Require(LeagueHonorStrategy.Normalize("unknown") == LeagueHonorStrategy.PreferLobbyMember &&
                    LeagueHonorStrategy.Choices.Length == 5,
                "Honor strategy must reject unknown persisted policy values.");
            var settings = AppSettings.ParseLines(new[] { "LeagueAutoHonorStrategy=only-lobby-member" });
            Require(settings.LeagueAutoHonorStrategy == LeagueHonorStrategy.OnlyLobbyMember &&
                    settings.BuildLines().Any(line => line == "LeagueAutoHonorStrategy=only-lobby-member"),
                "Honor strategy setting was not restored.");
            var restored = AppSettings.ParseLines(Array.Empty<string>());
            CloudSettingsSnapshot.Capture(settings).ApplyTo(restored);
            Require(restored.LeagueAutoHonorStrategy == LeagueHonorStrategy.OnlyLobbyMember,
                "Cloud settings must retain the chosen honor strategy.");

            AssertHonorSelection(LeagueHonorStrategy.PreferLobbyMember, "ally-b", true, 0);
            AssertHonorSelection(LeagueHonorStrategy.OnlyLobbyMember, "ally-b", true, 0);
            AssertHonorSelection(LeagueHonorStrategy.AllMember, "ally-a", true, 0);
            AssertHonorSelection(LeagueHonorStrategy.AllIncludingOpponent, "enemy", true, 99);
            AssertHonorSelection(LeagueHonorStrategy.OptOut, null, true, 0);
            AssertHonorSelection(LeagueHonorStrategy.OnlyLobbyMember, null, false, 0);
        }

        private static void AssertHonorSelection(string strategy, string expectedPuuid, bool partyReadable, int selectedIndex)
        {
            var read = StandardRead();
            read.Set(LeaguePostGameAutomationController.BallotPath,
                "{\"gameId\":123,\"numVotes\":1,\"eligibleAllies\":[{" +
                "\"puuid\":\"self\",\"summonerId\":100},{\"puuid\":\"ally-a\",\"summonerId\":101}," +
                "{\"puuid\":\"ally-b\",\"summonerId\":102}]," +
                "\"eligibleOpponents\":[{\"puuid\":\"enemy\",\"summonerId\":777}]} ");
            if (partyReadable)
                read.Set(LeaguePostGameAutomationController.EndOfGamePartyPath,
                    "{\"eogPlayers\":[\"ally-b\"],\"leftPlayers\":[],\"readyPlayers\":[]}");
            var write = new FakePostGameWriteApi();
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(),
                count => Math.Min(count - 1, selectedIndex)))
            {
                controller.Configure(true, false, strategy);
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
            }
            var votes = write.Calls.Where(call => call.Path == LeaguePostGameWriteApiClient.HonorV2Path).ToList();
            Require(expectedPuuid == null ? votes.Count == 0 :
                    votes.Count == 1 && votes[0].Json.Contains("\"puuid\":\"" + expectedPuuid + "\""),
                "Honor strategy selected the wrong target or wrote when opt-out/party-only is unavailable: " + strategy);
        }

        private static void ValidateMultiVotePartyPriority()
        {
            var read = StandardRead();
            read.Set(LeaguePostGameAutomationController.BallotPath, MultiBallotJson(2));
            read.Set(LeaguePostGameAutomationController.EndOfGamePartyPath,
                "{\"eogPlayers\":[\"ally-b\"],\"leftPlayers\":[],\"readyPlayers\":[]}");
            var write = new FakePostGameWriteApi();
            write.OnV2Call = count => read.Set(LeaguePostGameAutomationController.TeamChoicesPath,
                count == 1 ? "[102]" : "[102,101]");
            LeagueHonorAttemptStatus result = null;
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.HonorAttemptCompleted += status => result = status;
                controller.Configure(true, false, LeagueHonorStrategy.PreferLobbyMember);
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
            }
            var votes = write.Calls.Where(call => call.Path == LeaguePostGameWriteApiClient.HonorV2Path).ToList();
            Require(votes.Count == 2 && votes[0].Json.Contains("\"puuid\":\"ally-b\"") &&
                    votes[1].Json.Contains("\"puuid\":\"ally-a\""),
                "Party-preferred multi-vote must exhaust eligible party allies before other allies without repetition.");
            Require(result != null && result.State == "success" && result.Detail == "votes-confirmed=2/2",
                "Party-preferred multi-vote did not confirm the full ballot.");
        }

        private static void ValidateLimitedHonorCompletesPartialBallot()
        {
            var settings = AppSettings.ParseLines(new[] { "LeagueAutoHonorVoteLimit=1", "LeagueAutoHonorVoteLimit=-1" });
            Require(settings.LeagueAutoHonorVoteLimit == 1 && settings.BuildLines().Contains("LeagueAutoHonorVoteLimit=1"),
                "Stored honor limit must roundtrip and reject a malformed replacement.");
            var restored = new AppSettings();
            CloudSettingsSnapshot.Capture(settings).ApplyTo(restored);
            new CloudSettingsSnapshot().ApplyTo(restored);
            Require(restored.LeagueAutoHonorVoteLimit == 1, "Cloud roundtrip or absent legacy field lost the honor limit.");

            var read = StandardRead();
            read.Set(LeaguePostGameAutomationController.GameflowPhasePath, "\"PreEndOfGame\"");
            read.Set(LeaguePostGameAutomationController.GameflowSessionPath, "{\"gameData\":{\"gameId\":123}}");
            read.Set(LeaguePostGameAutomationController.BallotPath, MultiBallotJson(3, "prior-player"));
            var write = new FakePostGameWriteApi();
            write.OnV2Call = count => read.Set(LeaguePostGameAutomationController.BallotPath,
                MultiBallotJson(3, "prior-player", "ally-a"));
            write.OnBallotSubmit = () => read.Set(LeaguePostGameAutomationController.GameflowPhasePath, "\"EndOfGame\"");
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.Configure(true, false, LeagueHonorStrategy.AllMember, 2);
                controller.RunCycleForSmokeTestAsync("PreEndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
                Require(controller.LastHonorStatus?.State == "success" &&
                        controller.LastHonorStatus.Detail.Contains("limited-ballot-exit-observed"),
                    "Limited ballot must observe the exit after completing confirmed selections.");
            }
            Require(write.Calls.Select(call => call.Path).SequenceEqual(new[]
                { LeaguePostGameWriteApiClient.HonorV2Path, LeaguePostGameWriteApiClient.HonorBallotSubmitPath }) &&
                write.Calls[0].Json.Contains("\"puuid\":\"ally-a\"") && write.Calls[1].Json == null,
                "A two-selection limit with one prior vote must vote once and complete the partial ballot once.");
        }

        private static void ValidateMultiVoteUsesFreshRetryBaseline()
        {
            var read = StandardRead();
            read.Set(LeaguePostGameAutomationController.BallotPath, MultiBallotJson(2));
            var write = new FakePostGameWriteApi();
            write.V2Statuses.Enqueue(204);
            write.V2Statuses.Enqueue(500);
            write.V2Statuses.Enqueue(204);
            write.OnV2Call = count =>
            {
                if (count != 2) read.Set(LeaguePostGameAutomationController.BallotPath,
                    count == 1 ? MultiBallotJson(2, "ally-a") : MultiBallotJson(2, "ally-a", "ally-b"));
            };
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.Configure(true, false, LeagueHonorStrategy.AllMember);
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
                Require(controller.LastHonorStatus?.State == "success" && controller.LastHonorStatus.Attempts == 3,
                    "The second vote must compare failed submissions against the fresh remaining count.");
            }
            var votes = write.Calls.Where(call => call.Path == LeaguePostGameWriteApiClient.HonorV2Path).ToArray();
            Require(votes.Length == 3 && votes[1].Json == votes[2].Json && votes[0].Json != votes[1].Json,
                "Retry must be limited to the current confirmed recipient identity.");
        }

        private static void ValidateMultiVoteIncludesOpponents()
        {
            var read = StandardRead();
            read.Set(LeaguePostGameAutomationController.BallotPath, MultiBallotJson(5));
            var write = new FakePostGameWriteApi();
            write.OnV2Call = count => read.Set(LeaguePostGameAutomationController.TeamChoicesPath,
                count == 1 ? "[101]" : count == 2 ? "[101,102]" : "[101,102,777]");
            LeagueHonorAttemptStatus result = null;
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.HonorAttemptCompleted += status => result = status;
                controller.Configure(true, false, LeagueHonorStrategy.AllIncludingOpponent);
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
            }
            var votes = write.Calls.Where(call => call.Path == LeaguePostGameWriteApiClient.HonorV2Path).ToList();
            Require(votes.Count == 3 && votes.Select(call => call.Json).Distinct().Count() == 3 &&
                    votes.Any(call => call.Json.Contains("\"puuid\":\"enemy\"")),
                "Multi-vote must not repeat players or exceed the eligible roster; opponent needs explicit opt-in.");
            Require(result != null && result.State == "success" && result.Detail == "votes-confirmed=3/3",
                "Multi-vote did not report the bounded confirmed recipient count.");
        }

        private static void ValidateMultiVoteStopsOnUnverifiedWrite()
        {
            var read = StandardRead();
            read.Set(LeaguePostGameAutomationController.BallotPath, MultiBallotJson(3));
            var write = new FakePostGameWriteApi();
            LeagueHonorAttemptStatus result = null;
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.HonorAttemptCompleted += status => result = status;
                controller.Configure(true, false, LeagueHonorStrategy.AllIncludingOpponent);
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
            }
            Require(write.Calls.Count(call => call.Path == LeaguePostGameWriteApiClient.HonorV2Path) == 1 &&
                    write.Calls.All(call => call.Path != LeaguePostGameWriteApiClient.HonorPath),
                "An HTTP-successful but unverified multi-vote must stop instead of voting blindly or retrying by legacy.");
            Require(result != null && result.State == "unknown" && result.Detail.Contains("votes-confirmed=0/3"),
                "An unverified multi-vote must be reported as unknown, not a confirmed success.");
        }

        private static void ValidateMultiVoteStopsOnChangedBallot()
        {
            var read = StandardRead();
            read.Set(LeaguePostGameAutomationController.BallotPath, MultiBallotJson(3));
            var write = new FakePostGameWriteApi();
            write.OnV2Call = count =>
            {
                read.Set(LeaguePostGameAutomationController.TeamChoicesPath, "[101]");
                read.Set(LeaguePostGameAutomationController.BallotPath, MultiBallotJson(0));
            };
            LeagueHonorAttemptStatus result = null;
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.HonorAttemptCompleted += status => result = status;
                controller.Configure(true, false, LeagueHonorStrategy.AllIncludingOpponent);
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
            }
            Require(write.Calls.Count(call => call.Path == LeaguePostGameWriteApiClient.HonorV2Path) == 1 &&
                    result != null && result.State == "unknown" && result.Detail.Contains("ballot-changed"),
                "When the ballot is exhausted after a confirmed vote, the remaining targets must not be written.");
        }

        private static void ValidateMultiVoteLegacySingleCompletion()
        {
            var read = StandardRead();
            read.Set(LeaguePostGameAutomationController.BallotPath, MultiBallotJson(3));
            var write = new FakePostGameWriteApi();
            write.V2Statuses.Enqueue(404);
            write.OnBallotSubmit = () => read.Set(LeaguePostGameAutomationController.TeamChoicesPath, "[101,102,777]");
            LeagueHonorAttemptStatus result = null;
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.HonorAttemptCompleted += status => result = status;
                controller.Configure(true, false, LeagueHonorStrategy.AllIncludingOpponent);
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
            }
            Require(write.Calls.Count(call => call.Path == LeaguePostGameWriteApiClient.HonorV2Path) == 1 &&
                    write.Calls.Count(call => call.Path == LeaguePostGameWriteApiClient.HonorPath) == 3 &&
                    write.Calls.Count(call => call.Path == LeaguePostGameWriteApiClient.HonorBallotSubmitPath) == 1,
                "Legacy multi-vote must send each honor once and finish the ballot exactly once.");
            Require(result != null && result.State == "success" && result.Route == "legacy" &&
                    result.Detail.Contains("votes-confirmed=3/3"),
                "Legacy multi-vote completion was not verified against individual recipients.");
        }

        private static void ValidateMultiVoteCancellation()
        {
            var read = StandardRead();
            read.Set(LeaguePostGameAutomationController.BallotPath, MultiBallotJson(3));
            var write = new FakePostGameWriteApi();
            LeagueHonorAttemptStatus result = null;
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.HonorAttemptCompleted += status => result = status;
                write.OnV2Call = count =>
                {
                    read.Set(LeaguePostGameAutomationController.TeamChoicesPath, "[101]");
                    controller.Configure(false, false);
                };
                controller.Configure(true, false, LeagueHonorStrategy.AllIncludingOpponent);
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
            }
            Require(write.Calls.Count(call => call.Path == LeaguePostGameWriteApiClient.HonorV2Path) == 1 && result == null,
                "Disabling automatic honor during multi-vote must prevent following writes and false completion.");
        }

        private static void ValidateV2VerifiedByTeamChoices()
        {
            var read = StandardRead();
            var write = new FakePostGameWriteApi();
            write.OnV2Call = count =>
            {
                if (count == 1) read.Set(LeaguePostGameAutomationController.TeamChoicesPath, "[\"ally-a\"]");
            };
            LeagueHonorAttemptStatus result = null;
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.HonorAttemptCompleted += status => result = status;
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
            }

            var calls = write.Calls.Where(call => call.Path == LeaguePostGameWriteApiClient.HonorV2Path).ToList();
            Require(calls.Count == 1, "Honor V2 success must emit exactly one write.");
            Require(calls[0].Json.Contains("\"summonerId\":101") && calls[0].Json.Contains("\"gameId\":123"),
                "Honor V2 request lost summonerId/gameId context.");
            Require(calls[0].Json.Contains("\"puuid\":\"ally-a\"") && calls[0].Json.Contains("\"honorType\":\"HEART\""),
                "Honor V2 request lost puuid or honor category.");
            Require(write.Calls.All(call => call.Path != LeaguePostGameWriteApiClient.HonorPath),
                "Verified Honor V2 must not also write the legacy route.");
            Require(result != null && result.State == "success" && result.Route == "v2" && result.Attempts == 1 &&
                    result.Detail == "team-choices-confirmed:puuid",
                "PUUID team-choices verification did not produce a confirmed Honor V2 result.");
        }

        private static void ValidateV2VerifiedByNumericTeamChoices()
        {
            var read = StandardRead();
            var write = new FakePostGameWriteApi();
            write.OnV2Call = count =>
            {
                if (count == 1) read.Set(LeaguePostGameAutomationController.TeamChoicesPath, "[101]");
            };
            LeagueHonorAttemptStatus result = null;
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.HonorAttemptCompleted += status => result = status;
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
            }

            Require(write.Calls.Count(call => call.Path == LeaguePostGameWriteApiClient.HonorV2Path) == 1,
                "Numeric team-choices verification must not duplicate Honor V2 writes.");
            Require(result != null && result.State == "success" && result.Route == "v2" &&
                    result.Detail == "team-choices-confirmed:summoner-id",
                "Numeric summonerId team-choices verification did not confirm the Honor V2 vote.");
        }

        private static void ValidateResponseLostButAppliedDoesNotRetry()
        {
            var read = StandardRead();
            var write = new FakePostGameWriteApi();
            write.V2Statuses.Enqueue(null);
            write.OnV2Call = count =>
            {
                if (count == 1) read.Set(LeaguePostGameAutomationController.BallotPath, BallotJson(0, true, true, "ally-a"));
            };
            LeagueHonorAttemptStatus result = null;
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.HonorAttemptCompleted += status => result = status;
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
            }

            Require(write.Calls.Count(call => call.Path == LeaguePostGameWriteApiClient.HonorV2Path) == 1,
                "A lost HTTP response with positive ballot readback must never trigger a duplicate vote.");
            Require(result != null && result.State == "success" && result.HttpStatus == 0 && result.Detail == "ballot-honored-player-confirmed",
                "Positive ballot readback must win over an ambiguous transport result.");
        }

        private static void ValidateSafeRetryAfterReadbackProvesNotApplied()
        {
            var read = StandardRead();
            var write = new FakePostGameWriteApi();
            write.V2Statuses.Enqueue(500);
            write.V2Statuses.Enqueue(204);
            write.OnV2Call = count =>
            {
                if (count == 2) read.Set(LeaguePostGameAutomationController.BallotPath, BallotJson(0, true, true, "ally-a"));
            };
            LeagueHonorAttemptStatus result = null;
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.HonorAttemptCompleted += status => result = status;
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
            }

            Require(write.Calls.Count(call => call.Path == LeaguePostGameWriteApiClient.HonorV2Path) == 2,
                "Explicit failed submit plus unchanged same-game ballot must get exactly one safe retry.");
            Require(result != null && result.State == "success" && result.Attempts == 2 && result.Detail.Contains("safe-retry"),
                "Safe retry did not finish as a verified success.");
        }

        private static void ValidateV2UnsupportedFallsBackToLegacy()
        {
            var read = StandardRead();
            var write = new FakePostGameWriteApi();
            write.V2Statuses.Enqueue(404);
            write.OnBallotSubmit = delegate
            {
                read.Set(LeaguePostGameAutomationController.BallotPath, BallotJson(0, true, true, "ally-a"));
            };
            LeagueHonorAttemptStatus result = null;
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.HonorAttemptCompleted += status => result = status;
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
            }

            Require(write.Calls.Count(call => call.Path == LeaguePostGameWriteApiClient.HonorV2Path) == 1,
                "Unsupported Honor V2 route must be attempted once.");
            var legacy = write.Calls.Single(call => call.Path == LeaguePostGameWriteApiClient.HonorPath);
            Require(legacy.Json.Contains("\"puuid\":\"ally-a\"") && !legacy.Json.Contains("recipientPuuid"),
                "Legacy fallback must use the current V3 puuid + honorType body shape.");
            Require(write.Calls.Count(call => call.Path == LeaguePostGameWriteApiClient.HonorBallotSubmitPath) == 1,
                "Legacy fallback must submit its ballot once.");
            Require(result != null && result.State == "success" && result.Route == "legacy",
                "Legacy fallback was not verified successfully.");
        }

        private static void ValidateNoVoteSkipsWrite()
        {
            var read = StandardRead();
            read.Set(LeaguePostGameAutomationController.BallotPath, BallotJson(0, true, true, null));
            var write = new FakePostGameWriteApi();
            LeagueHonorAttemptStatus result = null;
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.HonorAttemptCompleted += status => result = status;
                controller.RunCycleForSmokeTestAsync("EndOfGame", true, false, CancellationToken.None).GetAwaiter().GetResult();
            }
            Require(write.Calls.Count == 0, "numVotes=0 ballot must not emit any honor write.");
            Require(result != null && result.State == "skipped" && result.Detail == "no-votes",
                "No-vote ballot did not produce an observable skipped result.");
        }

        private static void ValidateHonorDisableCancelsInFlightButPreservesReturn()
        {
            var read = StandardRead();
            var clock = new FakeClock();
            LeagueHonorAttemptStatus result = null;
            using (var write = new BlockingHonorWriteApi())
            using (var controller = new LeaguePostGameAutomationController(read, write, clock, count => 0))
            {
                controller.HonorAttemptCompleted += status => result = status;
                controller.Configure(true, true);
                var task = controller.ObserveForSmokeTestAsync(State("EndOfGame"));
                Require(write.HonorStarted.Wait(TimeSpan.FromSeconds(1)),
                    "Auto honor did not reach the in-flight write needed for cancellation smoke.");

                controller.Configure(false, true);
                task.GetAwaiter().GetResult();

                Require(write.HonorCancellationObserved,
                    "Disabling auto honor did not cancel the in-flight honor write.");
                Require(write.Paths.Count(path => path == LeaguePostGameWriteApiClient.HonorV2Path) == 1,
                    "Disabling auto honor caused a duplicate Honor V2 write.");
                Require(write.Paths.All(path => path != LeaguePostGameWriteApiClient.HonorPath &&
                                                path != LeaguePostGameWriteApiClient.HonorBallotSubmitPath),
                    "Disabling auto honor allowed legacy fallback/ballot writes to continue.");
                Require(write.Paths.Count(path => path == LeaguePostGameWriteApiClient.PlayAgainPath) == 1,
                    "Disabling auto honor incorrectly cancelled the independently enabled auto-return action.");
                Require(result == null,
                    "A cancelled honor transaction published a false completion result.");
            }
        }

        private static void ValidateExactlyOnceCycle()
        {
            var read = StandardRead();
            var write = new FakePostGameWriteApi();
            write.OnV2Call = count => read.Set(LeaguePostGameAutomationController.TeamChoicesPath, "[101]");
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.Configure(true, false);
                var end = State("EndOfGame");
                controller.ObserveForSmokeTestAsync(end).GetAwaiter().GetResult();
                var afterFirst = write.Calls.Count;
                controller.ObserveForSmokeTestAsync(State("PreEndOfGame")).GetAwaiter().GetResult();
                controller.ObserveForSmokeTestAsync(State("EndOfGame")).GetAwaiter().GetResult();
                Require(write.Calls.Count == afterFirst,
                    "Repeated post-game phase observations must not start a second honor transaction in the same game.");

                controller.ObserveForSmokeTestAsync(State("Lobby")).GetAwaiter().GetResult();
                read.Set(LeaguePostGameAutomationController.TeamChoicesPath, "[]");
                controller.ObserveForSmokeTestAsync(end).GetAwaiter().GetResult();
                Require(write.Calls.Count > afterFirst,
                    "Leaving post-game must reset the exactly-once cycle for the next game.");
            }
        }

        private static void ValidateSessionOwnerRotation()
        {
            var first = new LeagueClientSession("LeagueClientUx", 55, 2999, "test",
                "https", "fixture", "HN1", "HN1");
            var second = new LeagueClientSession("LeagueClientUx", 56, 2999, "test",
                "https", "fixture", "HN1", "HN1");
            var current = first;
            var read = new FakeReadApi();
            var write = new FakePostGameWriteApi();
            var clock = new FakeClock { OnDelay = delay => current = second };
            using (var controller = new LeaguePostGameAutomationController(
                read, write, clock, count => 0, () => current))
            {
                controller.Configure(false, true);
                controller.ObserveForSmokeTestAsync(State("EndOfGame")).GetAwaiter().GetResult();
                Require(write.Calls.Count == 0,
                    "A replaced LCU process with reused credentials must not receive old play-again.");
                clock.OnDelay = null;
                controller.ObserveForSmokeTestAsync(State("EndOfGame")).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeaguePostGameWriteApiClient.PlayAgainPath) == 1,
                    "A new same-phase LCU owner must start its own post-game cycle.");
                Require(write.ExpectedOwners.Count == 1 &&
                    LeagueEncounterReplayService.SessionMatches(second, write.ExpectedOwners[0]),
                    "Replacement episode must pass its exact owner to the scoped transport.");
            }

            current = first;
            read = StandardRead();
            write = new FakePostGameWriteApi();
            read.OnRead = (path, count) =>
            {
                if (path == LeaguePostGameAutomationController.BallotPath) current = second;
                return null;
            };
            using (var controller = new LeaguePostGameAutomationController(
                read, write, new FakeClock(), count => 0, () => current))
            {
                controller.Configure(true, false);
                controller.ObserveForSmokeTestAsync(State("EndOfGame")).GetAwaiter().GetResult();
                Require(write.Calls.Count == 0 && controller.LastHonorStatus == null,
                    "Old account honor ballot must not write or publish after an LCU owner replacement.");
            }

            current = first;
            read = new FakeReadApi();
            read.Set(LeaguePostGameAutomationController.CurrentSequenceEventPath,
                "{\"name\":\"missions-celebration\"}");
            read.OnRead = (path, count) =>
            {
                if (path == LeaguePostGameAutomationController.CurrentSequenceEventPath && count == 2)
                    current = second;
                return null;
            };
            write = new FakePostGameWriteApi();
            using (var controller = new LeaguePostGameAutomationController(
                read, write, new FakeClock(), count => 0, () => current))
            {
                controller.Configure(false, true);
                controller.ObserveForSmokeTestAsync(State("PreEndOfGame")).GetAwaiter().GetResult();
                Require(write.Calls.Count == 0,
                    "Pre-end mission completion must not write after a replaced LCU owner.");
                read.OnRead = null;
                controller.ObserveForSmokeTestAsync(State("PreEndOfGame")).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path ==
                    LeaguePostGameWriteApiClient.CompleteMissionCelebrationPath) == 1,
                    "A new LCU owner must independently complete its verified pre-end mission.");
            }
        }

        private static void ValidateReturnOnly()
        {
            var read = new FakeReadApi();
            read.Set(LeaguePostGameAutomationController.GameflowPhasePath, "\"PreEndOfGame\"");
            read.Set(LeaguePostGameAutomationController.CurrentSequenceEventPath, "{\"name\":\"animation\"}");
            var write = new FakePostGameWriteApi();
            write.OnWrite = path =>
            {
                if (path == LeaguePostGameWriteApiClient.SkipPreEndOfGamePath)
                    read.Set(LeaguePostGameAutomationController.GameflowPhasePath, "\"EndOfGame\"");
                if (path == LeaguePostGameWriteApiClient.PlayAgainPath)
                    read.Set(LeaguePostGameAutomationController.GameflowPhasePath, "\"Lobby\"");
            };
            var clock = new FakeClock();
            using (var controller = new LeaguePostGameAutomationController(read, write, clock, count => 0))
            {
                controller.RunCycleForSmokeTestAsync("PreEndOfGame", false, true, CancellationToken.None).GetAwaiter().GetResult();
                Require(controller.LastReturnOutcome == "lobby-observed", "Return must verify actual lobby phase.");
            }
            Require(read.Paths.All(path => !path.StartsWith("/lol-honor", StringComparison.Ordinal)),
                "Return-only mode must not poll honor endpoints.");
            Require(write.Calls.Select(call => call.Path).SequenceEqual(new[] {
                LeaguePostGameWriteApiClient.SkipPreEndOfGamePath, LeaguePostGameWriteApiClient.PlayAgainPath }),
                "Skip and play-again must follow the real phase in order.");
            Require(clock.Delays[0] == TimeSpan.FromMilliseconds(3250), "Initial return delay changed.");
        }

        private static void ValidateStatsDismissalAfterUnsupportedReturn()
        {
            foreach (var code in new int?[] { 404, 409, null })
            {
                var read = new FakeReadApi();
                read.Set(LeaguePostGameAutomationController.GameflowSessionPath, "{\"gameData\":{\"gameId\":9000000001}}");
                var write = new FakePostGameWriteApi { PlayAgainStatus = code };
                write.OnWrite = path =>
                {
                    if (path == LeaguePostGameWriteApiClient.DismissStatsPath)
                        read.Set(LeaguePostGameAutomationController.GameflowPhasePath, "\"None\"");
                };
                using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
                {
                    controller.RunCycleForSmokeTestAsync("EndOfGame", false, true, CancellationToken.None).GetAwaiter().GetResult();
                    var expected = code == 404 ? "stats-dismissed-observed" : "return-unverified";
                    Require(controller.LastReturnOutcome == expected &&
                            write.Calls.Count(call => call.Path == LeaguePostGameWriteApiClient.DismissStatsPath) == (code == 404 ? 1 : 0),
                        "Only positive unsupported return permits the verified same-match dismissal.");
                }
            }
            var replacement = new FakeReadApi();
            replacement.Set(LeaguePostGameAutomationController.GameflowSessionPath, "{\"gameData\":{\"gameId\":123}}");
            var changed = new FakePostGameWriteApi { PlayAgainStatus = 405 };
            changed.OnWrite = path => replacement.Set(LeaguePostGameAutomationController.GameflowSessionPath, "{\"gameData\":{\"gameId\":456}}");
            using (var controller = new LeaguePostGameAutomationController(replacement, changed, new FakeClock(), count => 0))
                controller.RunCycleForSmokeTestAsync("EndOfGame", false, true, CancellationToken.None).GetAwaiter().GetResult();
            Require(changed.Calls.Count == 1, "A replacement match must not receive the fallback dismissal.");
        }

        private static void ValidateManualStatsDismissal()
        {
            var owner = new LeagueClientSession("LeagueClientUx", 11, 2999, "fixture", "https", "test");
            var expected = new LeaguePostgameSocialSnapshot { Owner = owner, GameId = 9000000001L,
                Account = "local-self", SelfId = 110 };
            var read = new FakeReadApi();
            read.Set(LeaguePostGameAutomationController.GameflowSessionPath,
                "{\"phase\":\"EndOfGame\",\"gameData\":{\"gameId\":9000000001}}");
            read.Set(LeaguePostGameAutomationController.CurrentSummonerPath, "{\"puuid\":\"other\",\"summonerId\":110}");
            var write = new FakePostGameWriteApi();
            write.OnWrite = _ => read.Set(LeaguePostGameAutomationController.GameflowPhasePath, "\"None\"");
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), _ => 0, () => owner))
            {
                controller.Configure(false, true);
                Require(!controller.CanDismissStats(expected), "Manual dismissal cannot race automatic return.");
                controller.Configure(false, false);
                Require(controller.DismissStatsAsync(expected, CancellationToken.None).GetAwaiter().GetResult() == "stale" &&
                    write.Calls.Count == 0, "A changed account cannot dismiss a different scoreboard.");
                read.Set(LeaguePostGameAutomationController.CurrentSummonerPath,
                    "{\"puuid\":\"local-self\",\"summonerId\":110}");
                Require(controller.DismissStatsAsync(expected, CancellationToken.None).GetAwaiter().GetResult() == "confirmed" &&
                    write.Calls.Count == 1 && write.Calls[0].Path == LeaguePostGameWriteApiClient.DismissStatsPath &&
                    write.Calls[0].Json == null && write.ExpectedOwners[0] == owner,
                    "Explicit dismissal uses the exact original route, no play-again, and observes exit.");
                read.Set(LeaguePostGameAutomationController.GameflowPhasePath, "\"EndOfGame\"");
                Require(!controller.CanDismissStats(expected), "Same match must not re-arm an already dispatched dismissal.");
            }
        }

        private static void ValidateObservationLossDoesNotRearm()
        {
            var read = StandardRead();
            var write = new FakePostGameWriteApi();
            var owner = new LeagueClientSession("LeagueClientUx", 11, 2999, "fixture", "https", "test");
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0, () => owner))
            {
                controller.Configure(false, true);
                controller.ObserveForSmokeTestAsync(State("EndOfGame")).GetAwaiter().GetResult();
                controller.ObserveForSmokeTestAsync(null).GetAwaiter().GetResult();
                controller.ObserveForSmokeTestAsync(State("UnrecognizedPhase")).GetAwaiter().GetResult();
                controller.ObserveForSmokeTestAsync(State("EndOfGame")).GetAwaiter().GetResult();
                Require(write.Calls.Count == 1, "Observation loss rearmed play-again for the same owner.");
                controller.ObserveForSmokeTestAsync(State("Lobby")).GetAwaiter().GetResult();
                controller.ObserveForSmokeTestAsync(State("EndOfGame")).GetAwaiter().GetResult();
                Require(write.Calls.Count == 2, "Observed exit must rearm the next postgame episode.");
            }
        }

        private static void ValidateReturnPhaseSafety()
        {
            var read = new FakeReadApi();
            var write = new FakePostGameWriteApi();
            read.Set(LeaguePostGameAutomationController.GameflowPhasePath, "\"Matchmaking\"");
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.RunCycleForSmokeTestAsync("EndOfGame", false, true, CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count == 0 && controller.LastReturnOutcome == "phase-ineligible",
                    "Stale postgame phase must never issue play-again.");
            }
            read = new FakeReadApi();
            write = new FakePostGameWriteApi();
            read.Set(LeaguePostGameAutomationController.GameflowPhasePath, "\"PreEndOfGame\"");
            read.Set(LeaguePostGameAutomationController.CurrentSequenceEventPath, "{\"name\":\"missions-celebration\"}");
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.RunCycleForSmokeTestAsync("PreEndOfGame", false, true, CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count == 0 && controller.LastReturnOutcome == "phase-timeout",
                    "Unfinished mission sequence must not be skipped or followed by premature play-again.");
            }
            read = new FakeReadApi();
            write = new FakePostGameWriteApi();
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.RunCycleForSmokeTestAsync("EndOfGame", false, true, CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count == 1 && controller.LastReturnOutcome == "return-unverified",
                    "Unchanged phase after play-again must not be reported as success or repeated.");
            }
        }

        private static void ValidateMissionCelebration()
        {
            var read = new FakeReadApi();
            read.Set(LeaguePostGameAutomationController.CurrentSequenceEventPath,
                "{\"name\":\"missions-celebration\"}");
            var write = new FakePostGameWriteApi();
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.Configure(false, false);
                controller.ObserveForSmokeTestAsync(State("PreEndOfGame")).GetAwaiter().GetResult();
                Require(read.RequestCount == 0 && write.Calls.Count == 0,
                    "Disabled auto return must incur zero sequence reads and writes.");

                controller.Configure(false, true);
                controller.ObserveForSmokeTestAsync(State("PreEndOfGame")).GetAwaiter().GetResult();
                Require(read.Paths.Count(path => path == LeaguePostGameAutomationController.CurrentSequenceEventPath) == 2,
                    "Mission completion must confirm the current event before writing.");
                Require(write.Calls.Count(call => call.Path == LeaguePostGameWriteApiClient.CompleteMissionCelebrationPath) == 1,
                    "Mission celebration must be completed once alongside automatic return.");
                controller.ObserveForSmokeTestAsync(State("PreEndOfGame")).GetAwaiter().GetResult();
                controller.ObserveForSmokeTestAsync(State("EndOfGame")).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeaguePostGameWriteApiClient.CompleteMissionCelebrationPath) == 1,
                    "Repeated post-game observations must not repeat mission completion.");
            }
        }

        internal static void ValidateMissionRetryBudget()
        {
            var read = new FakeReadApi();
            read.Set(LeaguePostGameAutomationController.CurrentSequenceEventPath,
                "{\"name\":\"missions-celebration\"}");
            var write = new FakePostGameWriteApi();
            write.MissionStatuses.Enqueue(503);
            write.MissionStatuses.Enqueue(204);
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.Configure(false, true);
                controller.ObserveForSmokeTestAsync(State("PreEndOfGame")).GetAwaiter().GetResult();
                controller.ObserveForSmokeTestAsync(State("PreEndOfGame")).GetAwaiter().GetResult();
                controller.ObserveForSmokeTestAsync(State("PreEndOfGame")).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path ==
                    LeaguePostGameWriteApiClient.CompleteMissionCelebrationPath) == 2,
                    "A transient mission completion failure must retry once, then stop after success.");
            }
            read = new FakeReadApi();
            read.Set(LeaguePostGameAutomationController.CurrentSequenceEventPath,
                "{\"name\":\"missions-celebration\"}");
            write = new FakePostGameWriteApi();
            write.MissionStatuses.Enqueue(503);
            write.MissionStatuses.Enqueue(503);
            write.MissionStatuses.Enqueue(503);
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.Configure(false, true);
                for (var i = 0; i < 5; i++)
                    controller.ObserveForSmokeTestAsync(State("PreEndOfGame")).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path ==
                    LeaguePostGameWriteApiClient.CompleteMissionCelebrationPath) == 3,
                    "Persistent mission failure must stop after the bounded phase budget.");
            }
        }

        private static void ValidateMissionChangedBeforeWrite()
        {
            var read = new FakeReadApi();
            read.Set(LeaguePostGameAutomationController.CurrentSequenceEventPath,
                "{\"name\":\"missions-celebration\"}");
            read.OnRead = (path, count) =>
                path == LeaguePostGameAutomationController.CurrentSequenceEventPath && count == 2
                    ? Bytes("{\"name\":\"other\"}") : null;
            var write = new FakePostGameWriteApi();
            using (var controller = new LeaguePostGameAutomationController(read, write, new FakeClock(), count => 0))
            {
                controller.Configure(false, true);
                controller.ObserveForSmokeTestAsync(State("PreEndOfGame")).GetAwaiter().GetResult();
                Require(write.Calls.All(call => call.Path != LeaguePostGameWriteApiClient.CompleteMissionCelebrationPath),
                    "A changed sequence event must not be completed using stale state.");
                controller.Configure(false, false);
                controller.ObserveForSmokeTestAsync(State("Lobby")).GetAwaiter().GetResult();
                Require(write.Calls.All(call => call.Path != LeaguePostGameWriteApiClient.CompleteMissionCelebrationPath),
                    "Disabling return or leaving post-game must not schedule mission completion.");
            }
        }

        private static void ValidatePhaseContract()
        {
            Require(LeaguePostGameAutomationController.IsPostGamePhase("WaitingForStats"), "WaitingForStats must be post-game.");
            Require(LeaguePostGameAutomationController.IsPostGamePhase("PreEndOfGame"), "PreEndOfGame must be post-game.");
            Require(LeaguePostGameAutomationController.IsPostGamePhase("EndOfGame"), "EndOfGame must be post-game.");
            Require(!LeaguePostGameAutomationController.IsPostGamePhase("InProgress"), "InProgress must never run Gate 6.");
            Require(!LeaguePostGameAutomationController.IsPostGamePhase("ReadyCheck"), "ReadyCheck must never run Gate 6.");
            Require(!LeaguePostGameAutomationController.IsPostGamePhase("ChampSelect"), "ChampSelect must never run Gate 6.");
            Require(!LeaguePostGameAutomationController.IsPostGamePhase("Lobby"), "Lobby must not be treated as post-game.");
        }

        private static FakeReadApi StandardRead()
        {
            var read = new FakeReadApi();
            read.Set(LeaguePostGameAutomationController.BallotPath, BallotJson(1, true, true, null));
            read.Set(LeaguePostGameAutomationController.CurrentSummonerPath, "{\"puuid\":\"self\"}");
            read.Set(LeaguePostGameAutomationController.TeamChoicesPath, "[]");
            read.Set(LeaguePostGameAutomationController.VoteCompletionPath, "{\"fullTeamVote\":false,\"gameId\":123}");
            read.Set(LeaguePostGameAutomationController.GameflowSessionPath, "{\"gameData\":{\"gameId\":123}}");
            return read;
        }

        private static LeagueDashboardPhaseState State(string phase)
        {
            return new LeagueDashboardPhaseState { Connected = true, Phase = phase };
        }

        private static string BallotJson(int votes, bool includeSelf, bool includeAlly, string honoredPuuid)
        {
            var rows = new List<string>();
            if (includeSelf) rows.Add("{\"puuid\":\"self\",\"summonerId\":100,\"summonerName\":\"self\",\"championName\":\"A\",\"skinSplashPath\":\"\"}");
            if (includeAlly) rows.Add("{\"puuid\":\"ally-a\",\"summonerId\":101,\"summonerName\":\"ally\",\"championName\":\"B\",\"skinSplashPath\":\"\"}");
            var honored = string.IsNullOrWhiteSpace(honoredPuuid)
                ? string.Empty
                : "{\"puuid\":\"" + honoredPuuid + "\",\"honorType\":\"HEART\"}";
            return "{" +
                "\"gameId\":123," +
                "\"numVotes\":" + votes + "," +
                "\"eligibleAllies\":[" + string.Join(",", rows) + "]," +
                "\"eligibleOpponents\":[{\"puuid\":\"enemy\",\"summonerId\":777}]," +
                "\"honoredPlayers\":[" + honored + "]" +
                "}";
        }

        private static string MultiBallotJson(int votes, params string[] honored)
        {
            return "{\"gameId\":123,\"votePool\":{\"votes\":" + votes + "}," +
                   "\"eligibleAllies\":[{\"puuid\":\"self\",\"summonerId\":100}," +
                   "{\"puuid\":\"ally-a\",\"summonerId\":101}," +
                   "{\"puuid\":\"ally-b\",\"summonerId\":102}]," +
                   "\"eligibleOpponents\":[{\"puuid\":\"enemy\",\"summonerId\":777}]," +
                   "\"honoredPlayers\":[" + string.Join(",", honored.Select(player => "{\"puuid\":\"" + player + "\"}")) + "]}";
        }

        private static byte[] Bytes(string json)
        {
            return Encoding.UTF8.GetBytes(json ?? string.Empty);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class FakeReadApi : ILeagueClientApi
        {
            private readonly Dictionary<string, byte[]> _responses = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            public int RequestCount;
            public readonly List<string> Paths = new List<string>();
            public Func<string, int, byte[]> OnRead;

            public FakeReadApi()
            {
                Set(LeaguePostGameAutomationController.GameflowPhasePath, "\"EndOfGame\"");
            }

            public void Set(string path, string json) { _responses[path] = Bytes(json); }
            public void Set(string path, byte[] bytes) { _responses[path] = bytes; }

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RequestCount++;
                Paths.Add(path);
                var overrideResult = OnRead == null ? null : OnRead(path, RequestCount);
                if (overrideResult != null) return Task.FromResult(overrideResult);
                byte[] value;
                _responses.TryGetValue(path, out value);
                return Task.FromResult(value);
            }
        }

        private sealed class FakePostGameWriteApi : ILeaguePostGameWriteApi, ILeagueScopedPostGameWriteApi
        {
            internal sealed class Call
            {
                public string Method;
                public string Path;
                public string Json;
            }

            public readonly List<Call> Calls = new List<Call>();
            public readonly Queue<int?> V2Statuses = new Queue<int?>();
            public readonly Queue<int> MissionStatuses = new Queue<int>();
            public int? PlayAgainStatus = 204;
            public Action<int> OnV2Call;
            public Action OnBallotSubmit;
            public Action OnRefresh;
            public Action<string> OnWrite;
            private int _v2Calls;
            public readonly List<LeagueClientSession> ExpectedOwners = new List<LeagueClientSession>();

            public Task<LeagueClientWriteResponse> TrySendAsync(
                string method, string path, string json, LeagueClientSession expected, CancellationToken token)
            {
                Require(expected != null, "Scoped postgame write requires the episode owner.");
                ExpectedOwners.Add(expected);
                return TrySendAsync(method, path, json, token);
            }

            public Task<LeagueClientWriteResponse> TrySendAsync(
                string method,
                string path,
                string json,
                CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Calls.Add(new Call { Method = method, Path = path, Json = json });
                if (OnWrite != null) OnWrite(path);
                if (path == LeaguePostGameWriteApiClient.HonorV2Path)
                {
                    _v2Calls++;
                    if (OnV2Call != null) OnV2Call(_v2Calls);
                    if (V2Statuses.Count > 0)
                    {
                        var code = V2Statuses.Dequeue();
                        if (!code.HasValue) return Task.FromResult<LeagueClientWriteResponse>(null);
                        return Task.FromResult(Response(code.Value));
                    }
                    return Task.FromResult(Response(204));
                }
                if (path == LeaguePostGameWriteApiClient.CompleteMissionCelebrationPath && MissionStatuses.Count > 0)
                    return Task.FromResult(Response(MissionStatuses.Dequeue()));
                if (path == LeaguePostGameWriteApiClient.PlayAgainPath)
                    return Task.FromResult(PlayAgainStatus.HasValue ? Response(PlayAgainStatus.Value) : null);
                if (path == LeaguePostGameWriteApiClient.HonorBallotSubmitPath && OnBallotSubmit != null)
                    OnBallotSubmit();
                if (path == LeaguePostGameWriteApiClient.HonorBallotRefreshPath && OnRefresh != null)
                    OnRefresh();
                return Task.FromResult(Response(204));
            }

            private static LeagueClientWriteResponse Response(int status)
            {
                return new LeagueClientWriteResponse { StatusCode = status, Body = new byte[0] };
            }
        }

        private sealed class BlockingHonorWriteApi : ILeaguePostGameWriteApi, IDisposable
        {
            public readonly List<string> Paths = new List<string>();
            public readonly ManualResetEventSlim HonorStarted = new ManualResetEventSlim(false);
            public bool HonorCancellationObserved;

            public async Task<LeagueClientWriteResponse> TrySendAsync(
                string method,
                string path,
                string json,
                CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                lock (Paths) Paths.Add(path);
                if (path == LeaguePostGameWriteApiClient.HonorV2Path)
                {
                    HonorStarted.Set();
                    try
                    {
                        await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        HonorCancellationObserved = true;
                        throw;
                    }
                }
                return new LeagueClientWriteResponse { StatusCode = 204, Body = new byte[0] };
            }

            public void Dispose()
            {
                HonorStarted.Dispose();
            }
        }

        private sealed class FakeClock : ILeaguePostGameClock
        {
            public readonly List<TimeSpan> Delays = new List<TimeSpan>();
            public Action<TimeSpan> OnDelay;
            public Task Delay(TimeSpan delay, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Delays.Add(delay);
                if (OnDelay != null) OnDelay(delay);
                return Task.CompletedTask;
            }
        }
    }
}
