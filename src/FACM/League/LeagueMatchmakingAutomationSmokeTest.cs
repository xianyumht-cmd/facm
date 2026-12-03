using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FACM.Services;

namespace FACM.League
{
    internal static class LeagueMatchmakingAutomationSmokeTest
    {
        public static void Validate()
        {
            ValidateSettings();
            ValidateTransportFence();
            ValidateImmediatePhaseReaction();
            ValidateSessionReplacement();
            ValidateLobbyRecheckBeforeWrite();
            ValidateAkariStyleAutomationPolicies();
            ValidatePendingInvitationWait();
            ValidateSourceQueueGuards();
            ValidateZeroDelayRoomNotice();
            ValidateRoomCountdownNotices();
            ValidateRoomCountdownCancellation();
            ValidateRoomCountdownSessionReplacement();
            ValidateTencentLobbyWithoutOptionalFields();
            ValidateEligibleLobbyExactlyOnce();
            ValidateAutoSearchToggleKeepsSameLobbyExactlyOnce();
            ValidateCancelledInFlightSearchKeepsSameLobbyExactlyOnce();
            ValidateFailedSearchRetriesAfterBackoff();
            ValidateAmbiguousSearchReconcilesQueueState();
            ValidateLobbyBlocks();
            ValidateTencentReadyCheckWithoutFingerprintFields();
            ValidateReadyCheckExactlyOnce();
            LeagueReadyReminderController.ValidateForSmokeTestAsync().GetAwaiter().GetResult();
            ValidateAutoAcceptToggleKeepsSameReadyCheckExactlyOnce();
            ValidateFailedReadyCheckRetries();
            ValidateExplicitReadyResponseBlocks();
            ValidateNonTargetPhase();
            LeagueLobbyInvitationSmokeTest.Validate();
        }

        private static void ValidateSettings()
        {
            var settings = new AppSettings();
            Require(!settings.LeagueReadyReminderEnabled, "Ready reminders must default off.");
            AppSettings.ApplyLineForSmokeTest(settings, "LeagueReadyReminderEnabled=True");
            Require(settings.LeagueReadyReminderEnabled, "Ready reminder setting did not parse.");
            Require(!settings.LeagueAutoMatchmakingEnabled && !settings.LeagueAutoAcceptEnabled,
                "Legacy settings must default Gate 7 OFF.");
            Require(settings.LeagueAutoMatchmakingWaitForInvitees,
                "Absent invitation-wait setting must retain Akari's default wait policy.");
            Require(!settings.LeagueAutoMatchmakingRoomNotices,
                "Room countdown notices must default off.");
            AppSettings.ApplyLineForSmokeTest(settings, "LeagueAutoMatchmakingEnabled=True");
            AppSettings.ApplyLineForSmokeTest(settings, "LeagueAutoAcceptEnabled=True");
            AppSettings.ApplyLineForSmokeTest(settings, "LeagueAutoMatchmakingWaitForInvitees=False");
            AppSettings.ApplyLineForSmokeTest(settings, "LeagueAutoMatchmakingRoomNotices=True");
            AppSettings.ApplyLineForSmokeTest(settings, "LeagueAutoMatchmakingMinPartySize=4");
            AppSettings.ApplyLineForSmokeTest(settings, "LeagueAutoMatchmakingStartDelayMs=2500");
            AppSettings.ApplyLineForSmokeTest(settings, "LeagueAutoAcceptDelayMs=750");
            Require(settings.LeagueAutoMatchmakingEnabled && settings.LeagueAutoAcceptEnabled,
                "Gate 7 settings did not parse.");
            Require(!settings.LeagueAutoMatchmakingWaitForInvitees,
                "Invitation-wait preference did not parse.");
            Require(settings.LeagueAutoMatchmakingRoomNotices, "Room-notice preference did not parse.");
            Require(settings.LeagueAutoMatchmakingMinPartySize == 4 && settings.LeagueAutoMatchmakingStartDelayMs == 2500 && settings.LeagueAutoAcceptDelayMs == 750,
                "Akari-style matchmaking policy settings did not parse.");
            var serialized = string.Join("\n", settings.BuildLinesForSmokeTest());
            Require(serialized.Contains("LeagueAutoMatchmakingEnabled=True"), "Auto-matchmaking setting did not serialize.");
            Require(serialized.Contains("LeagueAutoMatchmakingWaitForInvitees=False"), "Invitation-wait setting did not serialize.");
            Require(serialized.Contains("LeagueAutoMatchmakingRoomNotices=True"), "Room-notice setting did not serialize.");
            Require(serialized.Contains("LeagueAutoAcceptEnabled=True"), "Auto-accept setting did not serialize.");
            Require(serialized.Contains("LeagueReadyReminderEnabled=True"), "Ready reminder setting did not serialize.");
            Require(serialized.Contains("LeagueAutoMatchmakingMinPartySize=4"), "Minimum-party setting did not serialize.");
            Require(serialized.Contains("LeagueAutoMatchmakingStartDelayMs=2500"), "Matchmaking delay setting did not serialize.");
            Require(serialized.Contains("LeagueAutoAcceptDelayMs=750"), "Accept delay setting did not serialize.");
            AppSettings.ApplyLineForSmokeTest(settings, "LeagueAutoMatchmakingMinPartySize=99");
            AppSettings.ApplyLineForSmokeTest(settings, "LeagueAutoMatchmakingStartDelayMs=999999");
            AppSettings.ApplyLineForSmokeTest(settings, "LeagueAutoAcceptDelayMs=-1");
            Require(settings.LeagueAutoMatchmakingMinPartySize == 5 && settings.LeagueAutoMatchmakingStartDelayMs == 60000 && settings.LeagueAutoAcceptDelayMs == 0,
                "Akari-style matchmaking policy clamps regressed.");
        }

        private static void ValidateTransportFence()
        {
            Require(LeagueMatchmakingWriteApiClient.IsAllowedTargetForSmokeTest("POST", LeagueMatchmakingWriteApiClient.SearchPath),
                "Gate 7 transport blocked matchmaking search.");
            Require(LeagueMatchmakingWriteApiClient.IsAllowedTargetForSmokeTest("POST", LeagueMatchmakingWriteApiClient.AcceptPath),
                "Gate 7 transport blocked ready-check accept.");
            Require(LeagueMatchmakingWriteApiClient.IsAllowedTargetForSmokeTest("DELETE", LeagueMatchmakingWriteApiClient.SearchPath),
                "Gate 7 transport blocked configured matchmaking cancellation.");
            Require(!LeagueMatchmakingWriteApiClient.IsAllowedTargetForSmokeTest("POST", "/lol-matchmaking/v1/ready-check/decline"),
                "Gate 7 transport must hard-block ready-check decline.");
            Require(!LeagueMatchmakingWriteApiClient.IsAllowedTargetForSmokeTest("POST", "/lol-champ-select/v1/session/actions/1"),
                "Gate 7 transport must hard-block Champ Select writes.");
            Require(!LeagueMatchmakingWriteApiClient.IsAllowedTargetForSmokeTest("POST", LeaguePostGameWriteApiClient.PlayAgainPath),
                "Gate 7 transport must not inherit Gate 6 play-again permission.");
        }

        private static void ValidateImmediatePhaseReaction()
        {
            var lobbyRead = new FakeReadApi();
            lobbyRead.Set(LeagueMatchmakingAutomationController.LobbyPath,
                LobbyJson(420, true, true, true, new[] { "self" }, false));
            var lobbyWrite = new FakeWriteApi();
            var lobbyClock = new FakeClock();
            using (var controller = new LeagueMatchmakingAutomationController(lobbyRead, lobbyWrite, lobbyClock))
            {
                controller.Configure(true, false);
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "Lobby" });
                Require(lobbyWrite.WaitForCall(TimeSpan.FromSeconds(1)),
                    "Lobby phase did not trigger matchmaking promptly.");
                Require(lobbyClock.DelayCalls == 0,
                    "Lobby automation inserted a fixed delay before its first matchmaking attempt.");
            }

            var readyRead = new FakeReadApi();
            readyRead.Set(LeagueMatchmakingAutomationController.SearchStatePath,
                "{\"readyCheck\":{\"state\":\"InProgress\",\"playerResponse\":\"None\"}}");
            var readyWrite = new FakeWriteApi();
            var readyClock = new FakeClock();
            using (var controller = new LeagueMatchmakingAutomationController(readyRead, readyWrite, readyClock))
            {
                controller.Configure(false, true);
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "ReadyCheck" });
                Require(readyWrite.WaitForCall(TimeSpan.FromSeconds(1)),
                    "ReadyCheck phase did not trigger accept promptly.");
                Require(readyClock.DelayCalls == 0,
                    "ReadyCheck automation inserted a fixed delay before its first accept attempt.");
            }
        }

        private static void ValidateSessionReplacement()
        {
            var owner = new LeagueClientSession("LeagueClientUx", 1, 12345, "fixture",
                "https", "fixture", "HN10", "TENCENT");
            var replacement = new LeagueClientSession("LeagueClientUx", 2, 12345, "fixture",
                "https", "fixture", "HN10", "TENCENT");
            Require(!LeagueMatchmakingAutomationController.SameOwner(owner, replacement),
                "A new LCU process with reused credentials must be treated as a new automation episode.");

            var lobbyRead = new FakeReadApi();
            lobbyRead.Set(LeagueMatchmakingAutomationController.LobbyPath,
                LobbyJson(420, true, true, true, new[] { "self" }, false));
            var lobbyWrite = new FakeWriteApi();
            var lobbyClock = new FakeClock { BlockFirstDelay = true };
            using (var controller = new LeagueMatchmakingAutomationController(
                lobbyRead, lobbyWrite, null, lobbyClock, () => owner))
            {
                controller.Configure(true, false, 1, 1500, 0);
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "Lobby" });
                Require(SpinWait.SpinUntil(() => lobbyClock.DelayCalls > 0, 1000),
                    "Original lobby episode did not enter its pending start delay.");
                owner = replacement;
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "Lobby" });
                Require(lobbyWrite.WaitForCall(TimeSpan.FromSeconds(1)) &&
                    lobbyWrite.Calls.Count == 1,
                    "A replacement lobby session must cancel the old delay and start only its own search.");
            }

            var readyRead = new FakeReadApi();
            readyRead.Set(LeagueMatchmakingAutomationController.SearchStatePath,
                "{\"readyCheck\":{\"state\":\"InProgress\",\"playerResponse\":\"None\"}}");
            var readyWrite = new FakeWriteApi();
            var readyClock = new FakeClock { BlockFirstDelay = true };
            owner = replacement;
            using (var controller = new LeagueMatchmakingAutomationController(
                readyRead, readyWrite, null, readyClock, () => owner))
            {
                controller.Configure(false, true, 1, 0, 750);
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "ReadyCheck" });
                Require(SpinWait.SpinUntil(() => readyClock.DelayCalls > 0, 1000),
                    "Original ready-check episode did not enter its pending accept delay.");
                owner = new LeagueClientSession("LeagueClientUx", 3, 12345, "fixture",
                    "https", "fixture", "HN10", "TENCENT");
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "ReadyCheck" });
                Require(readyWrite.WaitForCall(TimeSpan.FromSeconds(1)) &&
                    readyWrite.Calls.Count == 1,
                    "A replacement ready-check session must cancel the old delay and accept only once.");
            }
        }

        private static void ValidateLobbyRecheckBeforeWrite()
        {
            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.LobbyPath,
                LobbyJson(420, true, true, true, new[] { "self", "ally" }, false));
            var lobbyReads = 0;
            read.OnRead = path =>
            {
                if (path != LeagueMatchmakingAutomationController.LobbyPath ||
                    Interlocked.Increment(ref lobbyReads) != 2) return;
                read.Set(LeagueMatchmakingAutomationController.LobbyPath,
                    LobbyJson(420, true, true, false, new[] { "self", "ally" }, false));
            };
            var write = new FakeWriteApi();
            using (var controller = new LeagueMatchmakingAutomationController(read, write, new FakeClock()))
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(lobbyReads == 2 && write.Calls.Count == 0,
                "Losing lobby leadership between preflight and search must suppress the POST.");

            var changedParty = new FakeReadApi();
            changedParty.Set(LeagueMatchmakingAutomationController.LobbyPath,
                LobbyJson(420, true, true, true, new[] { "self", "ally" }, false));
            var partyReads = 0;
            changedParty.OnRead = path =>
            {
                if (path != LeagueMatchmakingAutomationController.LobbyPath ||
                    Interlocked.Increment(ref partyReads) != 2) return;
                changedParty.Set(LeagueMatchmakingAutomationController.LobbyPath,
                    LobbyJson(420, true, true, true, new[] { "self" }, false));
            };
            var changedWrite = new FakeWriteApi();
            using (var controller = new LeagueMatchmakingAutomationController(
                changedParty, changedWrite, new FakeClock()))
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(partyReads == 2 && changedWrite.Calls.Count == 0,
                "A changed party fingerprint must suppress stale automatic matchmaking.");
        }

        private static void ValidateAkariStyleAutomationPolicies()
        {
            var lobbyRead = new FakeReadApi();
            lobbyRead.Set(LeagueMatchmakingAutomationController.LobbyPath,
                LobbyJson(420, true, true, true, new[] { "self", "ally" }, false));
            var lobbyWrite = new FakeWriteApi();
            var lobbyClock = new FakeClock();
            using (var controller = new LeagueMatchmakingAutomationController(lobbyRead, lobbyWrite, lobbyClock))
            {
                controller.Configure(true, false, 3, 1500, 0);
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "Lobby" });
                Thread.Sleep(40);
                Require(lobbyWrite.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.SearchPath) == 0,
                    "Minimum party size did not block auto matchmaking.");
                Require(lobbyClock.Delays.Any(value => value == TimeSpan.FromMilliseconds(1500)),
                    "Configured matchmaking start delay was not observed exactly at episode start.");

                lobbyRead.Set(LeagueMatchmakingAutomationController.LobbyPath,
                    LobbyJson(420, true, true, true, new[] { "self", "ally", "ally2" }, false));
                Require(lobbyWrite.WaitForCall(TimeSpan.FromSeconds(1)),
                    "Reaching the configured minimum party size did not allow matchmaking.");
            }

            var readyRead = new FakeReadApi();
            readyRead.Set(LeagueMatchmakingAutomationController.SearchStatePath,
                "{\"readyCheck\":{\"state\":\"InProgress\",\"playerResponse\":\"None\"}}");
            var readyWrite = new FakeWriteApi();
            var readyClock = new FakeClock();
            using (var controller = new LeagueMatchmakingAutomationController(readyRead, readyWrite, readyClock))
            {
                controller.Configure(false, true, 1, 0, 750);
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "ReadyCheck" });
                Require(readyWrite.WaitForCall(TimeSpan.FromSeconds(1)),
                    "Configured delayed ReadyCheck did not eventually accept.");
                Require(readyClock.Delays.Any(value => value == TimeSpan.FromMilliseconds(750)),
                    "Configured auto-accept delay was not applied before the first accept attempt.");
            }
        }

        private static void ValidateTencentLobbyWithoutOptionalFields()
        {
            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.LobbyPath,
                LobbyJson(0, true, false, true, new[] { "self" }, true));
            var write = new FakeWriteApi();
            using (var controller = new LeagueMatchmakingAutomationController(read, write, new FakeClock()))
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.SearchPath) == 1,
                "Tencent Lobby without partyId/queueId/allowedStartActivity must still start matchmaking when canStartActivity+leader are true.");
        }

        private static void ValidatePendingInvitationWait()
        {
            var read = new FakeReadApi();
            var write = new FakeWriteApi();
            var baseline = LobbyJson(420, true, true, true,
                new[] { "self" }, false);
            var pending = baseline.Replace("\"restrictions\":",
                "\"invitations\":[{\"state\":\"Pending\"}],\"restrictions\":");
            var settled = baseline.Replace("\"restrictions\":",
                "\"invitations\":[{\"state\":\"Accepted\"}],\"restrictions\":");
            read.Set(LeagueMatchmakingAutomationController.LobbyPath, pending);
            using (var controller = new LeagueMatchmakingAutomationController(read, write, new FakeClock()))
            {
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count == 0,
                    "Pending lobby invitations must defer automatic matchmaking.");

                read.Set(LeagueMatchmakingAutomationController.LobbyPath, settled);
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.SearchPath) == 1,
                    "Settled invitations must allow the existing Lobby to queue once.");
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count == 1,
                    "Invitation settlement caused a duplicate matchmaking write.");
            }

            AssertLobbyBlocked(pending.Replace("Pending", "pEnDiNg"),
                "Pending invitation state matching must be case-insensitive");
            var noWaitRead = new FakeReadApi();
            noWaitRead.Set(LeagueMatchmakingAutomationController.LobbyPath, pending);
            var noWaitWrite = new FakeWriteApi();
            using (var controller = new LeagueMatchmakingAutomationController(noWaitRead, noWaitWrite, new FakeClock()))
            {
                controller.Configure(false, false, 1, 0, 0, false);
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(noWaitWrite.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.SearchPath) == 1,
                    "Disabling invitation waiting must allow an otherwise eligible lobby to queue.");
            }
            var switchRead = new FakeReadApi();
            switchRead.Set(LeagueMatchmakingAutomationController.LobbyPath, pending);
            var switchWrite = new FakeWriteApi();
            using (var controller = new LeagueMatchmakingAutomationController(switchRead, switchWrite, new FakeClock()))
            {
                controller.Configure(true, false, 1, 0, 0, true);
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "Lobby" });
                Thread.Sleep(40);
                Require(switchWrite.Calls.Count == 0, "Default invitation waiting must block automatic queue entry.");
                controller.Configure(true, false, 1, 0, 0, false);
                Require(switchWrite.WaitForCall(TimeSpan.FromSeconds(1)),
                    "Changing invitation-wait policy must restart the existing Lobby observer.");
                Require(switchWrite.Calls.Count == 1,
                    "Invitation policy change caused duplicate matchmaking writes.");
            }
            var noWaitMinRead = new FakeReadApi();
            noWaitMinRead.Set(LeagueMatchmakingAutomationController.LobbyPath, pending);
            var noWaitMinWrite = new FakeWriteApi();
            using (var controller = new LeagueMatchmakingAutomationController(noWaitMinRead, noWaitMinWrite, new FakeClock()))
            {
                controller.Configure(false, false, 2, 0, 0, false);
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(noWaitMinWrite.Calls.Count == 0,
                    "Disabling invitation waiting must not bypass the configured minimum party size.");
            }
            var irrelevant = baseline.Replace("\"restrictions\":",
                "\"invitations\":[{\"state\":\"Declined\"}],\"restrictions\":");
            var secondRead = new FakeReadApi();
            secondRead.Set(LeagueMatchmakingAutomationController.LobbyPath, irrelevant);
            var secondWrite = new FakeWriteApi();
            using (var controller = new LeagueMatchmakingAutomationController(secondRead, secondWrite, new FakeClock()))
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(secondWrite.Calls.Count == 1,
                "An already declined invitation must not block automatic matchmaking.");
        }

        private static void ValidateSourceQueueGuards()
        {
            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.LobbyPath,
                LobbyJson(420, true, true, true, new[] { "self" }, false));
            read.Set(LeagueMatchmakingAutomationController.GameflowSessionPath,
                "{\"gameData\":{\"isCustomGame\":true}}");
            read.Set(LeagueMatchmakingAutomationController.SearchStatePath, "{\"errors\":[]}");
            var write = new FakeWriteApi();
            using (var controller = new LeagueMatchmakingAutomationController(read, write, new FakeClock()))
            {
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count == 0, "Custom gameflow session must not enter matchmaking.");

                read.Set(LeagueMatchmakingAutomationController.GameflowSessionPath,
                    "{\"gameData\":{\"isCustomGame\":false}}");
                read.Set(LeagueMatchmakingAutomationController.SearchStatePath,
                    "{\"errors\":[{\"penaltyTimeRemaining\":7}]}");
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count == 0, "Active queue penalty must defer matchmaking.");

                read.Set(LeagueMatchmakingAutomationController.SearchStatePath,
                    "{\"errors\":[{\"penaltyTimeRemaining\":0}]}");
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count == 1, "Cleared penalty must allow an otherwise eligible Lobby to queue.");
            }
        }

        private static void ValidateZeroDelayRoomNotice()
        {
            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.LobbyPath,
                LobbyJson(420, true, true, true, new[] { "self" }, false));
            read.Set(LeagueFriendInvitationController.ConversationsPath,
                "[{\"type\":\"customGame\",\"id\":\"room-1\"}]");
            var write = new FakeWriteApi();
            var notices = new FakeRoomNoticeApi();
            using (var controller = new LeagueMatchmakingAutomationController(read, write, notices, new FakeClock()))
            {
                controller.Configure(true, false, 1, 0, 0, true, true);
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "Lobby" });
                Require(write.WaitForCall(TimeSpan.FromSeconds(1)), "Immediate queue entry was blocked by room announcement.");
                Require(notices.Messages.Count == 1 && notices.Messages.Single().Contains("即将自动排队"),
                    "Zero-delay room notice must announce once before the queue write.");
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(notices.Messages.Count == 1, "Same Lobby must not repeat immediate room announcement.");
            }
        }

        private static void ValidateRoomCountdownNotices()
        {
            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.LobbyPath,
                LobbyJson(420, true, true, true, new[] { "self" }, false));
            read.Set(LeagueFriendInvitationController.ConversationsPath,
                "[{\"type\":\"customGame\",\"id\":\"room-1\"}]");
            var write = new FakeWriteApi();
            var notices = new FakeRoomNoticeApi();
            using (var controller = new LeagueMatchmakingAutomationController(read, write, notices, new FakeClock()))
            {
                controller.Configure(true, false, 1, 2500, 0, true, false);
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "Lobby" });
                Require(write.WaitForCall(TimeSpan.FromSeconds(1)), "Disabled room notices changed queue startup.");
                Require(notices.Messages.Count == 0, "Room notices must remain completely silent by default.");
            }

            var enabledWrite = new FakeWriteApi();
            var enabledNotices = new FakeRoomNoticeApi();
            using (var controller = new LeagueMatchmakingAutomationController(read, enabledWrite, enabledNotices, new FakeClock()))
            {
                controller.Configure(true, false, 1, 2500, 0, true, true);
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "Lobby" });
                Require(enabledWrite.WaitForCall(TimeSpan.FromSeconds(1)), "Countdown must not prevent queue startup.");
                Require(enabledNotices.Messages.Count == 3 &&
                    enabledNotices.Messages.First().Contains("3 秒") &&
                    enabledNotices.Messages.Last().Contains("1 秒"),
                    "The optional room countdown must follow the configured seconds without extra timers.");
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "Matchmaking" });
                Require(enabledNotices.Messages.Count == 3, "Leaving Lobby must not emit a false cancellation after queue startup.");
            }
        }

        private static void ValidateRoomCountdownCancellation()
        {
            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.LobbyPath,
                LobbyJson(420, true, true, true, new[] { "self" }, false));
            read.Set(LeagueFriendInvitationController.ConversationsPath,
                "[{\"type\":\"customGame\",\"id\":\"room-1\"}]");
            var write = new FakeWriteApi();
            var notices = new FakeRoomNoticeApi();
            var clock = new FakeClock { BlockFirstDelay = true };
            using (var controller = new LeagueMatchmakingAutomationController(read, write, notices, clock))
            {
                controller.Configure(true, false, 1, 4000, 0, true, true);
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "Lobby" });
                Require(SpinWait.SpinUntil(() => notices.Messages.Count == 1, 1000),
                    "Room countdown did not emit its initial message.");
                controller.Configure(false, false, 1, 4000, 0, true, true);
                Require(SpinWait.SpinUntil(() => notices.Messages.Count == 2, 1000),
                    "Cancelling an announced countdown must send one room notification.");
                Require(notices.Messages.Last().Contains("已取消") && write.Calls.Count == 0,
                    "Cancellation must suppress the matchmaking POST and avoid duplicate chat writes.");
            }
        }

        private static void ValidateRoomCountdownSessionReplacement()
        {
            var owner = new LeagueClientSession("LeagueClientUx", 10, 12345, "fixture",
                "https", "fixture", "HN10", "TENCENT");
            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.LobbyPath,
                LobbyJson(420, true, true, true, new[] { "self" }, false));
            read.Set(LeagueFriendInvitationController.ConversationsPath,
                "[{\"type\":\"customGame\",\"id\":\"room-1\"}]");
            var notices = new FakeRoomNoticeApi();
            var clock = new FakeClock { BlockFirstDelay = true };
            using (var controller = new LeagueMatchmakingAutomationController(
                read, new FakeWriteApi(), notices, clock, () => owner))
            {
                controller.Configure(true, false, 1, 4000, 0, true, true);
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "Lobby" });
                Require(SpinWait.SpinUntil(() => notices.Messages.Count >= 1, 1000),
                    "Original session did not start its room countdown.");
                owner = new LeagueClientSession("LeagueClientUx", 11, 12345, "fixture",
                    "https", "fixture", "HN10", "TENCENT");
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "Lobby" });
                Require(SpinWait.SpinUntil(() => notices.Messages.Count >= 2, 1000),
                    "Replacement session did not start its own room countdown.");
                Thread.Sleep(30);
                Require(!notices.Messages.Any(message => message.Contains("已取消")),
                    "Old-session cancellation must not send a room notice to the replacement account.");
            }
        }

        private static void ValidateEligibleLobbyExactlyOnce()
        {
            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.LobbyPath,
                LobbyJson(420, true, true, true, new[] { "self", "ally" }, false));
            var write = new FakeWriteApi();
            using (var controller = new LeagueMatchmakingAutomationController(read, write, new FakeClock()))
            {
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.SearchPath) == 1,
                    "Eligible Lobby must start matchmaking exactly once.");
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.SearchPath) == 1,
                    "Same Lobby fingerprint must not repeat matchmaking search.");

                read.Set(LeagueMatchmakingAutomationController.LobbyPath,
                    LobbyJson(420, true, true, true, new[] { "self", "ally", "ally2" }, false));
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.SearchPath) == 2,
                    "Changed member context should allow one new matchmaking attempt.");
            }
        }

        private static void ValidateAutoSearchToggleKeepsSameLobbyExactlyOnce()
        {
            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.LobbyPath,
                LobbyJson(420, true, true, true, new[] { "self", "ally" }, false));
            var write = new FakeWriteApi();
            using (var controller = new LeagueMatchmakingAutomationController(read, write, new FakeClock()))
            {
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.SearchPath) == 1,
                    "Initial same-Lobby search was not emitted.");

                controller.Configure(false, false);
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.SearchPath) == 1,
                    "Toggling auto matchmaking OFF/ON in the same Lobby forgot a confirmed fingerprint and duplicated search.");

                read.Set(LeagueMatchmakingAutomationController.LobbyPath,
                    LobbyJson(420, true, true, true, new[] { "self", "ally", "ally2" }, false));
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.SearchPath) == 2,
                    "Preserving the same-Lobby fingerprint blocked a genuinely changed member context.");

                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "Matchmaking" });
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.SearchPath) == 3,
                    "Leaving Lobby did not reset the search fingerprint for a new Lobby episode.");
            }
        }

        private static void ValidateCancelledInFlightSearchKeepsSameLobbyExactlyOnce()
        {
            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.LobbyPath,
                LobbyJson(420, true, true, true, new[] { "self", "ally" }, false));
            using (var write = new BlockingSearchWriteApi())
            using (var controller = new LeagueMatchmakingAutomationController(read, write, new FakeClock()))
            {
                controller.Configure(true, false);
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "Lobby" });
                Require(write.SearchStarted.Wait(TimeSpan.FromSeconds(1)),
                    "Auto matchmaking did not reach the in-flight search needed for cancellation smoke.");

                controller.Configure(false, false);
                Require(write.SearchCancelled.Wait(TimeSpan.FromSeconds(1)),
                    "Disabling auto matchmaking did not cancel the in-flight search write.");

                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Paths.Count(path => path == LeagueMatchmakingWriteApiClient.SearchPath) == 1,
                    "Cancellation-ambiguous search lost its Lobby claim and duplicated after same-Lobby re-enable.");

                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "Matchmaking" });
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Paths.Count(path => path == LeagueMatchmakingWriteApiClient.SearchPath) == 2,
                    "A real Lobby phase boundary did not reset the cancellation-ambiguous search claim.");
            }
        }

        private static void ValidateFailedSearchRetriesAfterBackoff()
        {
            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.LobbyPath,
                LobbyJson(420, true, true, true, new[] { "self", "ally" }, false));
            var write = new FakeWriteApi { StatusCode = 500 };
            using (var controller = new LeagueMatchmakingAutomationController(read, write, new FakeClock()))
            {
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.SearchPath) == 1,
                    "Failed matchmaking attempt was not emitted.");

                write.StatusCode = 204;
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.SearchPath) == 2,
                    "A true failed matchmaking POST incorrectly consumed the Lobby fingerprint and blocked retry.");

                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.SearchPath) == 2,
                    "Successful retry did not commit the Lobby fingerprint exactly once.");
            }
        }

        private static void ValidateAmbiguousSearchReconcilesQueueState()
        {
            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.LobbyPath,
                LobbyJson(420, true, true, true, new[] { "self", "ally" }, false));
            read.Set(LeagueMatchmakingAutomationController.SearchStatePath,
                "{\"isCurrentlyInQueue\":true,\"readyCheck\":{\"state\":\"None\",\"playerResponse\":\"None\"}}");
            var write = new FakeWriteApi { ReturnNull = true };
            using (var controller = new LeagueMatchmakingAutomationController(read, write, new FakeClock()))
            {
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.SearchPath) == 1,
                    "Ambiguous matchmaking write was not attempted exactly once.");
                Require(read.Paths.Count(path => path == LeagueMatchmakingAutomationController.SearchStatePath) == 2,
                    "Ambiguous matchmaking write must read penalty state once and reconcile queue state once.");

                write.ReturnNull = false;
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.SearchPath) == 1,
                    "Authoritative queue=true reconciliation did not fence a duplicate matchmaking POST.");
            }
        }

        private static void ValidateLobbyBlocks()
        {
            AssertLobbyBlocked(LobbyJson(420, false, true, true, new[] { "self" }, false), "canStartActivity=false");
            AssertLobbyBlocked(LobbyJson(420, true, true, false, new[] { "self" }, false), "not leader");
            AssertLobbyBlocked(LobbyJson(420, true, true, true, new string[0], false), "no real members");
        }

        private static void ValidateTencentReadyCheckWithoutFingerprintFields()
        {
            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.SearchStatePath,
                "{\"isCurrentlyInQueue\":true,\"readyCheck\":{\"state\":\"InProgress\",\"playerResponse\":\"None\"}}");
            var write = new FakeWriteApi();
            using (var controller = new LeagueMatchmakingAutomationController(read, write, new FakeClock()))
                controller.EvaluateReadyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.AcceptPath) == 1,
                "Tencent ReadyCheck without lobbyId/queueId must still accept once.");

            read = new FakeReadApi();
            write = new FakeWriteApi();
            using (var controller = new LeagueMatchmakingAutomationController(read, write, new FakeClock()))
                controller.EvaluateReadyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.AcceptPath) == 1,
                "Unavailable /lol-matchmaking/v1/search must be best-effort and must not block ReadyCheck accept.");
        }

        private static void ValidateReadyCheckExactlyOnce()
        {
            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.SearchStatePath,
                "{\"readyCheck\":{\"state\":\"InProgress\",\"playerResponse\":\"None\"}}");
            var write = new FakeWriteApi();
            using (var controller = new LeagueMatchmakingAutomationController(read, write, new FakeClock()))
            {
                controller.EvaluateReadyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                controller.EvaluateReadyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
            }
            Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.AcceptPath) == 1,
                "Same continuous ReadyCheck episode must accept exactly once.");
        }

        private static void ValidateAutoAcceptToggleKeepsSameReadyCheckExactlyOnce()
        {
            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.SearchStatePath,
                "{\"readyCheck\":{\"state\":\"InProgress\",\"playerResponse\":\"None\"}}");
            var write = new FakeWriteApi();
            using (var controller = new LeagueMatchmakingAutomationController(read, write, new FakeClock()))
            {
                controller.EvaluateReadyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.AcceptPath) == 1,
                    "Initial ReadyCheck accept was not emitted.");

                controller.Configure(false, false);
                controller.EvaluateReadyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.AcceptPath) == 1,
                    "Toggling auto accept OFF/ON in the same ReadyCheck forgot the episode claim and duplicated accept.");

                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "Matchmaking" });
                controller.EvaluateReadyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.AcceptPath) == 2,
                    "Leaving ReadyCheck did not reset the accept claim for a new ReadyCheck episode.");
            }
        }

        private static void ValidateFailedReadyCheckRetries()
        {
            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.SearchStatePath,
                "{\"readyCheck\":{\"state\":\"InProgress\",\"playerResponse\":\"None\"}}");
            var write = new FakeWriteApi { StatusCode = 500 };
            using (var controller = new LeagueMatchmakingAutomationController(read, write, new FakeClock()))
            {
                controller.EvaluateReadyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.AcceptPath) == 1,
                    "Failed ReadyCheck accept attempt was not emitted.");

                write.StatusCode = 204;
                controller.EvaluateReadyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.AcceptPath) == 2,
                    "A true failed ReadyCheck accept incorrectly consumed the episode and blocked retry.");

                controller.EvaluateReadyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.AcceptPath) == 2,
                    "Successful ReadyCheck retry did not consume the episode exactly once.");
            }
        }

        private static void ValidateExplicitReadyResponseBlocks()
        {
            AssertReadyBlocked("{\"readyCheck\":{\"state\":\"InProgress\",\"playerResponse\":\"Accepted\"}}", "already accepted");
            AssertReadyBlocked("{\"readyCheck\":{\"state\":\"InProgress\",\"playerResponse\":\"Declined\"}}", "user declined");

            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.SearchStatePath,
                "{\"readyCheck\":{\"state\":\"None\",\"playerResponse\":\"None\"}}");
            var write = new FakeWriteApi();
            using (var controller = new LeagueMatchmakingAutomationController(read, write, new FakeClock()))
                controller.EvaluateReadyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(write.Calls.Count(call => call.Path == LeagueMatchmakingWriteApiClient.AcceptPath) == 1,
                "Search-state shape/state must not be a hard prerequisite once Gameflow is ReadyCheck.");
        }

        private static void ValidateNonTargetPhase()
        {
            var read = new FakeReadApi();
            var write = new FakeWriteApi();
            using (var controller = new LeagueMatchmakingAutomationController(read, write, new FakeClock()))
            {
                controller.Configure(true, true);
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "InProgress" });
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "ChampSelect" });
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "EndOfGame" });
            }
            Require(read.RequestCount == 0 && write.Calls.Count == 0,
                "Non Lobby/ReadyCheck phases must cause zero Gate 7 read/write work.");
        }

        private static void AssertLobbyBlocked(string lobbyJson, string reason)
        {
            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.LobbyPath, lobbyJson);
            var write = new FakeWriteApi();
            using (var controller = new LeagueMatchmakingAutomationController(read, write, new FakeClock()))
                controller.EvaluateLobbyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(write.Calls.Count == 0, "Blocked Lobby emitted search: " + reason);
        }

        private static void AssertReadyBlocked(string searchJson, string reason)
        {
            var read = new FakeReadApi();
            read.Set(LeagueMatchmakingAutomationController.SearchStatePath, searchJson);
            var write = new FakeWriteApi();
            using (var controller = new LeagueMatchmakingAutomationController(read, write, new FakeClock()))
                controller.EvaluateReadyOnceForSmokeTestAsync(CancellationToken.None).GetAwaiter().GetResult();
            Require(write.Calls.Count == 0, "Blocked ReadyCheck emitted accept: " + reason);
        }

        private static string LobbyJson(int queueId, bool canStart, bool allowed, bool leader, string[] members, bool noisyMetadata)
        {
            var memberJson = string.Join(",", (members ?? new string[0]).Select(value =>
                "{\"puuid\":\"" + value + "\",\"summonerId\":123,\"isBot\":false,\"isSpectator\":false}"));
            var metadata = noisyMetadata ? "[{\"code\":\"informational\"}]" : "[]";
            return "{" +
                   "\"canStartActivity\":" + canStart.ToString().ToLowerInvariant() + "," +
                   "\"localMember\":{\"allowedStartActivity\":" + allowed.ToString().ToLowerInvariant() + ",\"isLeader\":" + leader.ToString().ToLowerInvariant() + "}," +
                   "\"gameConfig\":{\"queueId\":" + queueId + "}," +
                   "\"members\":[" + memberJson + "]," +
                   "\"restrictions\":" + metadata + ",\"warnings\":" + metadata + "}";
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class FakeReadApi : ILeagueClientApi
        {
            private readonly Dictionary<string, byte[]> _responses = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            public int RequestCount;
            public Action<string> OnRead;
            public readonly System.Collections.Concurrent.ConcurrentQueue<string> Paths =
                new System.Collections.Concurrent.ConcurrentQueue<string>();
            public void Set(string path, string json) { _responses[path] = Encoding.UTF8.GetBytes(json); }
            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Interlocked.Increment(ref RequestCount);
                Paths.Enqueue(path);
                OnRead?.Invoke(path);
                byte[] value;
                _responses.TryGetValue(path, out value);
                return Task.FromResult(value);
            }
        }

        private sealed class FakeWriteApi : ILeagueMatchmakingWriteApi
        {
            internal sealed class Call { public string Method; public string Path; }
            public readonly List<Call> Calls = new List<Call>();
            private readonly ManualResetEventSlim _called = new ManualResetEventSlim(false);
            public int StatusCode = 204;
            public bool ReturnNull;

            public bool WaitForCall(TimeSpan timeout)
            {
                return _called.Wait(timeout);
            }

            public Task<LeagueClientWriteResponse> TrySendAsync(string method, string path, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                lock (Calls) Calls.Add(new Call { Method = method, Path = path });
                _called.Set();
                if (ReturnNull) return Task.FromResult<LeagueClientWriteResponse>(null);
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = StatusCode, Body = new byte[0] });
            }
        }

        private sealed class BlockingSearchWriteApi : ILeagueMatchmakingWriteApi, IDisposable
        {
            public readonly List<string> Paths = new List<string>();
            public readonly ManualResetEventSlim SearchStarted = new ManualResetEventSlim(false);
            public readonly ManualResetEventSlim SearchCancelled = new ManualResetEventSlim(false);
            private int _searchCalls;

            public async Task<LeagueClientWriteResponse> TrySendAsync(
                string method,
                string path,
                CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                lock (Paths) Paths.Add(path);
                if (string.Equals(path, LeagueMatchmakingWriteApiClient.SearchPath, StringComparison.Ordinal) &&
                    Interlocked.Increment(ref _searchCalls) == 1)
                {
                    SearchStarted.Set();
                    try
                    {
                        await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        SearchCancelled.Set();
                        throw;
                    }
                }

                return new LeagueClientWriteResponse { StatusCode = 204, Body = new byte[0] };
            }

            public void Dispose()
            {
                SearchStarted.Dispose();
                SearchCancelled.Dispose();
            }
        }

        private sealed class FakeClock : ILeagueMatchmakingClock
        {
            public int DelayCalls;
            public bool BlockFirstDelay;
            public readonly System.Collections.Concurrent.ConcurrentQueue<TimeSpan> Delays = new System.Collections.Concurrent.ConcurrentQueue<TimeSpan>();

            public Task Delay(TimeSpan delay, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var number = Interlocked.Increment(ref DelayCalls);
                Delays.Enqueue(delay);
                if (BlockFirstDelay && number == 1) return Task.Delay(Timeout.Infinite, cancellationToken);
                return Task.Delay(1, cancellationToken);
            }
        }

        private sealed class FakeRoomNoticeApi : ILeagueLobbyNoticeWriteApi
        {
            public readonly System.Collections.Concurrent.ConcurrentQueue<string> Messages =
                new System.Collections.Concurrent.ConcurrentQueue<string>();

            public Task<LeagueClientWriteResponse> TrySendNoticeAsync(string conversationId, string message, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (conversationId != "room-1") throw new InvalidOperationException("Room notice used the wrong conversation.");
                Messages.Enqueue(message);
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = 204, Body = new byte[0] });
            }
        }
    }
}
