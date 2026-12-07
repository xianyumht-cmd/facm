using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FACM.Performance;
using FACM.Services;

namespace FACM.League
{
    internal static class LeagueGameflowReconnectSmokeTest
    {
        public static void Validate()
        {
            Require(!new AppSettings().LeagueAutoReconnectEnabled, "Automatic reconnect must default off.");
            var parsed = AppSettings.ParseLines(new[] { "LeagueAutoReconnectEnabled=True" });
            Require(parsed.LeagueAutoReconnectEnabled &&
                    string.Join("\n", parsed.BuildLines()).Contains("LeagueAutoReconnectEnabled=True"),
                "Reconnect setting did not round-trip.");
            Require(LeagueClientWriteApiClient.IsAllowedTargetForSmokeTest("POST", LeagueClientWriteApiClient.ReconnectPath),
                "Reconnect POST was not allowed.");
            Require(!LeagueClientWriteApiClient.IsAllowedTargetForSmokeTest("DELETE", LeagueClientWriteApiClient.ReconnectPath) &&
                    !LeagueClientWriteApiClient.IsAllowedTargetForSmokeTest("POST", "/lol-gameflow/v1/reconnect/other"),
                "Reconnect write escaped its exact target and method fence.");
            Require(LeagueGameflowReconnectController.IsReconnectPhase(Bytes("\"Reconnect\"")) &&
                    !LeagueGameflowReconnectController.IsReconnectPhase(Bytes("\"InProgress\"")) &&
                    !LeagueGameflowReconnectController.IsReconnectPhase(Bytes("{\"phase\":\"Reconnect\"}")),
                "Reconnect phase validation accepted ambiguous LCU data.");

            Require(LeagueGameflowReconnectController.ClassifyObservedExit(
                new LeagueDashboardPhaseState { Connected = true, Phase = "InProgress" }, true) == "in_progress_observed" &&
                LeagueGameflowReconnectController.ClassifyObservedExit(
                    new LeagueDashboardPhaseState { Connected = false, Phase = "InProgress" }, true) == "observation_lost" &&
                LeagueGameflowReconnectController.ClassifyObservedExit(
                    new LeagueDashboardPhaseState { Connected = true, Phase = "InProgress" }, false) == "session_changed" &&
                LeagueGameflowReconnectController.ClassifyObservedExit(
                    new LeagueDashboardPhaseState { Connected = true, Phase = "EndOfGame" }, true) == "left_reconnect",
                "Reconnect outcome must distinguish phase evidence, lost observation and replaced session.");

            ValidateDefaultsAndRepeatedEvents();
            ValidatePhaseCancellation();
            ValidateDisableAndFreshEpisode();
            ValidatePreflightAndFailureNoRetry();
            ValidateAutomaticContextFence();
            ValidateMissingPhaseRecovery();
            ValidateSessionReplacement();
            ValidateDisposal();
            ValidateManualRecovery();
            ValidateManualAndAutomaticShareClaim();
            ValidateLaunchObservation();
        }

        private static void ValidateManualRecovery()
        {
            var owner = new LeagueClientSession("LeagueClientUx", 1, 2999, "fixture", "https", "test");
            var current = owner;
            var state = new LeagueDashboardPhaseState { Connected = true, Phase = "FailedToLaunch" };
            var read = new FakeRead { Phase = "\"FailedToLaunch\"", Patcher = "[{\"action\":\"Repairing\"}]" };
            var write = new FakeWrite();
            using (var controller = new LeagueGameflowReconnectController(read, write, new FakeClock(), () => current))
            {
                controller.Observe(state);
                Require(controller.RequestAsync(state, CancellationToken.None).GetAwaiter().GetResult() ==
                        LeagueReconnectOutcome.ClientRepairing && write.Count == 0 && read.Count == 0,
                    "Active client repair must block manual reconnect before phase preflight.");
                read.Patcher = "[{}]";
                Require(controller.RequestAsync(state, CancellationToken.None).GetAwaiter().GetResult() ==
                        LeagueReconnectOutcome.Unavailable && write.Count == 0,
                    "Unknown patcher evidence enabled manual reconnect.");
                read.Patcher = "[]";
                read.Phase = "\"GameStart\"";
                Require(controller.RequestAsync(state, CancellationToken.None).GetAwaiter().GetResult() ==
                        LeagueReconnectOutcome.Unavailable && write.Count == 0,
                    "A stale launch failure authorized a reconnect while the game was starting.");
                read.Phase = "\"FailedToLaunch\"";
                var firstId = 9000000001L;
                read.GameId = firstId;
                read.OnSessionRead = () => read.GameId++;
                Require(controller.RequestAsync(state, CancellationToken.None).GetAwaiter().GetResult() ==
                        LeagueReconnectOutcome.Unavailable && write.Count == 0,
                    "A same-phase replacement match authorized a stale recovery request.");
                read.GameId = firstId;
                read.OnSessionRead = () => current = new LeagueClientSession("LeagueClientUx", 2, 2999, "fixture", "https", "test");
                Require(controller.RequestAsync(state, CancellationToken.None).GetAwaiter().GetResult() ==
                        LeagueReconnectOutcome.Unavailable && write.Count == 0,
                    "Owner replacement during manual phase preflight was ignored.");
                current = owner;
                read.OnSessionRead = () => { throw new OperationCanceledException(); };
                Require(controller.RequestAsync(state, CancellationToken.None).GetAwaiter().GetResult() ==
                        LeagueReconnectOutcome.Unavailable && write.Count == 0,
                    "A cancelled preflight must not show an uncertain write receipt or claim the reconnect.");
                read.OnSessionRead = null;
                Require(controller.RequestAsync(state, CancellationToken.None).GetAwaiter().GetResult() ==
                        LeagueReconnectOutcome.Submitted && write.Count == 1 && ReferenceEquals(write.Expected, owner),
                    "Eligible FailedToLaunch did not submit the command on the observed LCU owner.");
                controller.Observe(null);
                controller.Observe(state);
                Require(controller.RequestAsync(state, CancellationToken.None).GetAwaiter().GetResult() ==
                        LeagueReconnectOutcome.AlreadyRequested && write.Count == 1,
                    "Missing observation rearmed a reconnect already submitted in this episode.");
            }
        }

        private static void ValidateManualAndAutomaticShareClaim()
        {
            var owner = new LeagueClientSession("LeagueClientUx", 1, 2999, "fixture", "https", "test");
            var clock = new FakeClock();
            var read = new FakeRead();
            var write = new FakeWrite();
            using (var controller = new LeagueGameflowReconnectController(read, write, clock, () => owner))
            {
                var reconnect = Reconnecting();
                controller.Configure(true);
                controller.Observe(reconnect);
                var receipt = new TaskCompletionSource<LeagueClientWriteResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
                write.Pending = receipt.Task;
                var request = controller.RequestAsync(reconnect, CancellationToken.None);
                Require(write.Count == 1 && !request.IsCompleted, "Manual reconnect did not hold the shared claim.");
                clock.Release(0);
                controller.PendingForSmokeTest.GetAwaiter().GetResult();
                Require(write.Count == 1 && controller.RequestAsync(reconnect, CancellationToken.None).GetAwaiter().GetResult() ==
                    LeagueReconnectOutcome.AlreadyRequested, "Concurrent automatic or manual reconnect duplicated the POST.");
                receipt.SetResult(null);
                Require(request.GetAwaiter().GetResult() == LeagueReconnectOutcome.Unconfirmed,
                    "Lost reconnect receipt was reported as a success.");
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "InProgress" });
                controller.Observe(reconnect);
                write.Pending = null;
                write.StatusCode = 409;
                Require(controller.RequestAsync(reconnect, CancellationToken.None).GetAwaiter().GetResult() ==
                        LeagueReconnectOutcome.Rejected && write.Count == 2,
                    "A positively new recovery episode failed to submit or lost the rejection.");
            }
        }

        private static void ValidateLaunchObservation()
        {
            var owner = new LeagueClientSession("LeagueClientUx", 1, 2999, "fixture", "https", "test");
            var replacement = new LeagueClientSession("LeagueClientUx", 2, 2999, "fixture", "https", "test");
            var state = new LeagueDashboardPhaseState { Connected = true, Phase = "GameStart", GameProcessObserved = false };
            var observation = new LeagueGameLaunchObservation();
            Require(observation.Observe(state, owner, TimeSpan.Zero) == LeagueGameLaunchStatus.Observing &&
                    observation.Observe(state, owner, TimeSpan.FromSeconds(15)) == LeagueGameLaunchStatus.Observing &&
                    observation.Observe(state, owner, TimeSpan.FromSeconds(30)) == LeagueGameLaunchStatus.ProcessMissing,
                "Launch diagnosis requires consecutive timed observations.");
            Require(observation.Observe(state, replacement, TimeSpan.FromSeconds(31)) == LeagueGameLaunchStatus.Observing &&
                    observation.Observe(state, replacement, TimeSpan.FromSeconds(61)) == LeagueGameLaunchStatus.Observing,
                "A client replacement or gap inherited stale launch-duration evidence.");
            state.GameProcessObserved = null;
            Require(observation.Observe(state, replacement, TimeSpan.FromSeconds(62)) == LeagueGameLaunchStatus.Unobservable,
                "Unavailable process enumeration was treated as process absence.");
            state.GameProcessObserved = true;
            Require(observation.Observe(state, replacement, TimeSpan.FromSeconds(63)) == LeagueGameLaunchStatus.ProcessPresent,
                "A present game process was not distinguished from a missing process.");
            Require(observation.Observe(state, null, TimeSpan.FromSeconds(64)) == LeagueGameLaunchStatus.Unobservable &&
                state.GameProcessObserved == true,
                "A desktop process must not become evidence of the current launch after losing the client owner.");
            state.GameProcessObserved = false;
            Require(observation.Observe(state, replacement, TimeSpan.FromSeconds(65)) == LeagueGameLaunchStatus.Observing,
                "Reconnecting to a verified owner must begin a new launch observation window.");
            state.Phase = "InProgress";
            Require(observation.Observe(state, replacement, TimeSpan.FromSeconds(66)) == LeagueGameLaunchStatus.None,
                "Launch evidence remained after exit.");
        }

        private static void ValidateDefaultsAndRepeatedEvents()
        {
            var clock = new FakeClock();
            var read = new FakeRead();
            var write = new FakeWrite();
            using (var controller = new LeagueGameflowReconnectController(read, write, clock))
            {
                controller.Observe(Reconnecting());
                Require(clock.Pending.Count == 0, "Reconnect scheduled without consent.");
                controller.Configure(true);
                var task = controller.PendingForSmokeTest;
                controller.Observe(Reconnecting());
                Require(clock.Pending.Count == 1 && clock.Pending[0].Delay == LeagueGameflowReconnectController.ReconnectDelay,
                    "Reconnect repeated schedule or lost the ten-second delay.");
                clock.Release(0);
                task.GetAwaiter().GetResult();
                Require(read.Count == 1 && write.Count == 1, "Reconnect should preflight and send exactly once.");
                controller.Observe(Reconnecting());
                Require(clock.Pending.Count == 1 && write.Count == 1, "Reconnect repeated a submitted write.");
            }
        }

        private static void ValidatePhaseCancellation()
        {
            var clock = new FakeClock();
            var write = new FakeWrite();
            var read = new FakeRead();
            using (var controller = new LeagueGameflowReconnectController(read, write, clock))
            {
                controller.Configure(true);
                controller.Observe(Reconnecting());
                var task = controller.PendingForSmokeTest;
                controller.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = "InProgress" });
                task.GetAwaiter().GetResult();
                Require(clock.Pending[0].Cancelled && read.Count == 0 && write.Count == 0,
                    "Leaving Reconnect did not cancel its delayed command.");
                controller.Observe(Reconnecting());
                Require(clock.Pending.Count == 2, "A later Reconnect episode did not schedule again.");
                clock.Release(1);
                controller.PendingForSmokeTest.GetAwaiter().GetResult();
                Require(write.Count == 1, "A later Reconnect episode did not submit its one write.");
            }
        }

        private static void ValidateDisableAndFreshEpisode()
        {
            var clock = new FakeClock();
            var write = new FakeWrite();
            using (var controller = new LeagueGameflowReconnectController(new FakeRead(), write, clock))
            {
                controller.Configure(true);
                controller.Observe(Reconnecting());
                var previous = controller.PendingForSmokeTest;
                controller.Configure(false);
                previous.GetAwaiter().GetResult();
                Require(clock.Pending[0].Cancelled && write.Count == 0,
                    "Disabling reconnect failed to cancel the pending operation.");
                controller.Configure(true);
                Require(clock.Pending.Count == 2, "Enabling reconnect in the active phase did not reschedule.");
                clock.Release(1);
                controller.PendingForSmokeTest.GetAwaiter().GetResult();
                Require(write.Count == 1, "Re-enabled reconnect did not run once.");
            }
        }

        private static void ValidatePreflightAndFailureNoRetry()
        {
            var clock = new FakeClock();
            var read = new FakeRead { Phase = "\"InProgress\"" };
            var write = new FakeWrite { StatusCode = 403 };
            using (var controller = new LeagueGameflowReconnectController(read, write, clock))
            {
                controller.Configure(true);
                controller.Observe(Reconnecting());
                clock.Release(0);
                controller.PendingForSmokeTest.GetAwaiter().GetResult();
                Require(write.Count == 0, "Stale Reconnect status allowed a write.");
                controller.Observe(new LeagueDashboardPhaseState { Connected = false, Phase = "Reconnect" });
                read.Phase = "\"Reconnect\"";
                controller.Observe(Reconnecting());
                clock.Release(1);
                controller.PendingForSmokeTest.GetAwaiter().GetResult();
                controller.Observe(Reconnecting());
                Require(write.Count == 1 && clock.Pending.Count == 2,
                    "Failed HTTP reconnect must not blindly retry inside the same phase.");
            }
        }

        private static void ValidateAutomaticContextFence()
        {
            var owner = new LeagueClientSession("LeagueClientUx", 1, 2999, "fixture", "https", "test");
            int Run(FakeRead read, bool replaceOwnerOnSessionRead = false)
            {
                var clock = new FakeClock();
                var current = owner;
                var write = new FakeWrite();
                if (replaceOwnerOnSessionRead)
                    read.OnSessionRead = () =>
                        current = new LeagueClientSession("LeagueClientUx", 2, 2999, "fixture", "https", "test");
                using (var controller = new LeagueGameflowReconnectController(read, write, clock, () => current))
                {
                    controller.Configure(true);
                    controller.Observe(Reconnecting());
                    clock.Release(0);
                    controller.PendingForSmokeTest.GetAwaiter().GetResult();
                    controller.Observe(Reconnecting());
                    if (!replaceOwnerOnSessionRead)
                        Require(clock.Pending.Count == 1, "A failed automatic preflight rearmed the same observation.");
                    return write.Count;
                }
            }

            Require(Run(new FakeRead { Patcher = "[{\"action\":\"Repairing\"}]" }) == 0 &&
                Run(new FakeRead { Patcher = "[{}]" }) == 0 && Run(new FakeRead { GameId = 0 }) == 0,
                "Automatic reconnect dispatched without a match and verified non-repairing patcher state.");
            var changing = new FakeRead();
            changing.OnSessionRead = () => changing.GameId++;
            Require(Run(changing) == 0 && Run(new FakeRead(), true) == 0,
                "Automatic reconnect did not reject a replaced game or session.");
            Require(Run(new FakeRead()) == 1, "A stable automatic reconnect should dispatch once.");
        }

        private static void ValidateMissingPhaseRecovery()
        {
            var clock = new FakeClock { AutoReleaseShortDelays = true };
            var read = new FakeRead { MissingReads = 1 };
            var write = new FakeWrite();
            using (var controller = new LeagueGameflowReconnectController(read, write, clock))
            {
                controller.Configure(true);
                controller.Observe(Reconnecting());
                clock.Release(0);
                controller.PendingForSmokeTest.GetAwaiter().GetResult();
                Require(read.Count == 2 && write.Count == 1 && clock.ShortDelayCount == 1,
                    "A single missing LCU phase snapshot permanently disabled automatic reconnect.");
            }

            clock = new FakeClock { AutoReleaseShortDelays = true };
            read = new FakeRead { MissingReads = 10 };
            write = new FakeWrite();
            using (var controller = new LeagueGameflowReconnectController(read, write, clock))
            {
                controller.Configure(true);
                controller.Observe(Reconnecting());
                clock.Release(0);
                controller.PendingForSmokeTest.GetAwaiter().GetResult();
                controller.Observe(Reconnecting());
                Require(read.Count == LeagueGameflowReconnectController.MaxPhasePreflightAttempts &&
                    write.Count == 0 && clock.ShortDelayCount == 2 && clock.Pending.Count == 1,
                    "Missing phase preflight retried without a bound or submitted an unverified reconnect.");
            }

            clock = new FakeClock();
            read = new FakeRead { MissingReads = 1 };
            write = new FakeWrite();
            using (var controller = new LeagueGameflowReconnectController(read, write, clock))
            {
                controller.Configure(true);
                controller.Observe(Reconnecting());
                clock.Release(0);
                Require(System.Threading.SpinWait.SpinUntil(() => clock.Pending.Count >= 2, 2000),
                    "Missing phase did not schedule its bounded retry.");
                var task = controller.PendingForSmokeTest;
                controller.Observe(new LeagueDashboardPhaseState { Connected = false, Phase = "Reconnect" });
                task.GetAwaiter().GetResult();
                Require(clock.Pending[1].Cancelled && write.Count == 0,
                    "Disconnect did not cancel a pending reconnect phase retry.");
            }
        }

        private static void ValidateSessionReplacement()
        {
            var first = new LeagueClientSession("LeagueClientUx", 1, 2999, "first", "https", "test");
            var second = new LeagueClientSession("LeagueClientUx", 2, 2999, "first", "https", "test");
            var current = first;
            var clock = new FakeClock();
            var read = new FakeRead { OnRead = () => current = second };
            var write = new FakeWrite();
            using (var controller = new LeagueGameflowReconnectController(read, write, clock, () => current))
            {
                controller.Configure(true);
                controller.Observe(Reconnecting());
                clock.Release(0);
                controller.PendingForSmokeTest.GetAwaiter().GetResult();
                Require(read.Count == 1 && write.Count == 0,
                    "A same-port LCU process replacement must cancel the previous reconnect write.");
                read.OnRead = null;
                controller.Observe(Reconnecting());
                Require(clock.Pending.Count == 2,
                    "A same-phase LCU process replacement did not rearm its own reconnect episode.");
                clock.Release(1);
                controller.PendingForSmokeTest.GetAwaiter().GetResult();
                Require(write.Count == 1,
                    "The new LCU session did not receive its one eligible reconnect write.");
            }
        }

        private static void ValidateDisposal()
        {
            var clock = new FakeClock();
            var write = new FakeWrite();
            var controller = new LeagueGameflowReconnectController(new FakeRead(), write, clock);
            controller.Configure(true);
            controller.Observe(Reconnecting());
            var task = controller.PendingForSmokeTest;
            controller.Dispose();
            task.GetAwaiter().GetResult();
            Require(clock.Pending[0].Cancelled && write.Count == 0, "Disposal left a reconnect write armed.");
        }

        private static LeagueDashboardPhaseState Reconnecting()
        {
            return new LeagueDashboardPhaseState
            {
                Connected = true,
                Phase = "Reconnect",
                Activity = LeagueActivityLevel.InGame
            };
        }

        private static byte[] Bytes(string value) { return Encoding.UTF8.GetBytes(value); }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class FakeRead : ILeagueClientApi
        {
            public string Phase = "\"Reconnect\"";
            public string Patcher = "[]";
            public int Count;
            public int MissingReads;
            public Action OnRead;
            public Action OnSessionRead;
            public long GameId = 9000000001L;

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (path == LeagueGameflowReconnectController.PatcherPath) return Task.FromResult(Bytes(Patcher));
                if (path == LeagueGameflowReconnectController.SessionPath)
                {
                    var result = Bytes("{\"phase\":" + Phase + ",\"gameData\":{\"gameId\":" +
                        GameId.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}}");
                    OnSessionRead?.Invoke();
                    return Task.FromResult(result);
                }
                Require(path == LeagueGameflowReconnectController.PhasePath, "Unexpected reconnect preflight path.");
                Count++;
                OnRead?.Invoke();
                if (MissingReads-- > 0) return Task.FromResult<byte[]>(null);
                return Task.FromResult(Bytes(Phase));
            }
        }

        private sealed class FakeWrite : ILeagueGameflowReconnectWriteApi
        {
            public int Count;
            public int StatusCode = 204;
            public LeagueClientSession Expected;
            public Task<LeagueClientWriteResponse> Pending;

            public Task<LeagueClientWriteResponse> TryReconnectAsync(LeagueClientSession expected, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Count++;
                Expected = expected;
                return Pending ?? Task.FromResult(new LeagueClientWriteResponse { StatusCode = StatusCode });
            }
        }

        private sealed class FakeClock : ILeagueMatchmakingClock
        {
            internal sealed class PendingDelay
            {
                public TimeSpan Delay;
                public TaskCompletionSource<bool> Completion =
                    new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                public bool Cancelled;
            }

            public readonly List<PendingDelay> Pending = new List<PendingDelay>();
            public bool AutoReleaseShortDelays;
            public int ShortDelayCount;

            public Task Delay(TimeSpan delay, CancellationToken cancellationToken)
            {
                if (AutoReleaseShortDelays && delay == LeagueGameflowReconnectController.MissingPhaseRetryDelay)
                {
                    ShortDelayCount++;
                    return Task.CompletedTask;
                }
                var item = new PendingDelay { Delay = delay };
                Pending.Add(item);
                cancellationToken.Register(() =>
                {
                    item.Cancelled = true;
                    item.Completion.TrySetCanceled();
                });
                return item.Completion.Task;
            }

            public void Release(int index)
            {
                Require(index < Pending.Count, "Expected reconnect delay was not scheduled.");
                Pending[index].Completion.TrySetResult(true);
            }
        }
    }
}
