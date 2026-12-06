using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using FACM.AppHost.Modules;
using FACM.Services;

namespace FACM.League
{
    internal static class LeagueEfficiencySmokeTest
    {
        public static void Validate()
        {
            ValidateHotkeys();
            ValidateSettings();
            ValidateAkariGameflowTransfer();
            ValidateProcessActions();
            ValidateLobbyClose();
            ValidateUiContract();
            ValidateScrollContract();
            ValidateReadableSettingRows();
            Require(LeagueEfficiencyForm.ResolveInsightLabelWidth(400, 48, 17, 14) == 321 &&
                LeagueEfficiencyForm.ResolveInsightLabelWidth(800, 48, 17, 14) == 721 &&
                LeagueEfficiencyForm.ResolveInsightLabelWidth(20, 48, 17, 14) == 1,
                "Insight labels must wrap within the available client width without imposing a minimum horizontal extent.");
            Require(LeagueEfficiencyForm.RankedDisplayCoverageForSmokeTest(),
                "Ranked choices must have localized presentation without changing saved API values.");
            LeaguePostGameAutomationSmokeTest.Validate();
        }

        private static void ValidateHotkeys()
        {
            LeagueHotkeyBinding binding;
            string error;
            Require(LeagueHotkeyBinding.TryParse("F8", out binding, out error) && binding.Enabled && binding.ToString() == "F8",
                "Bare function-key hotkey did not round-trip.");
            Require(LeagueHotkeyBinding.TryParse("Ctrl+Alt+L", out binding, out error) && binding.ToString() == "Ctrl+Alt+L",
                "Modified hotkey did not round-trip.");
            Require(!LeagueHotkeyBinding.TryParse("A", out binding, out error), "Bare letter must be rejected.");
            Require(!LeagueHotkeyBinding.TryParse("7", out binding, out error), "Bare digit must be rejected.");
            Require(LeagueNativeHotkeyService.UsesIndependentThreadMessageQueueForSmokeTest(),
                "League hotkeys must use a dedicated native thread message queue.");
            Require(LeagueNativeHotkeyService.RegistersWithoutWindowHandleForSmokeTest(),
                "League hotkeys must not depend on any FACM window handle or foreground state.");
            Require(LeagueNativeHotkeyService.UsesAsyncKeyStateFallbackForSmokeTest(),
                "Tencent game foreground must have a non-hook key-state fallback when WM_HOTKEY is consumed.");
            Require(LeagueNativeHotkeyService.PollIntervalMillisecondsForSmokeTest() >= 15 &&
                    LeagueNativeHotkeyService.PollIntervalMillisecondsForSmokeTest() <= 50,
                "League hotkey fallback polling interval is outside the bounded low-overhead contract.");

            var backend = new FakeHotkeyBackend();
            var ids = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                { LeagueEfficiencyModule.ExitGameAction, 1 },
                { LeagueEfficiencyModule.CloseLobbyAction, 2 }
            };
            using (var manager = new LeagueHotkeyRegistrationManager(IntPtr.Zero, backend, ids))
            {
                Require(manager.TryApply(Bindings("F8", "F9"), out error), "Initial hotkey registration failed: " + error);
                Require(backend.Active.Count == 2, "Initial hotkey registration count mismatch.");
                Require(backend.LastWindowHandle == IntPtr.Zero,
                    "Thread-owned global hotkeys must register with hWnd=NULL.");
                Require(!manager.TryApply(Bindings("F10", "F10"), out error), "Duplicate FACM hotkeys must be rejected.");
                Require(backend.Active.Count == 2, "Duplicate validation must preserve old bindings.");
                backend.FailNextId = 2;
                Require(!manager.TryApply(Bindings("F6", "F7"), out error), "Backend registration failure must fail transaction.");
                Require(backend.Active.ContainsKey(1) && backend.Active[1].VirtualKey == (uint)Keys.F8,
                    "Failed hotkey transaction did not restore prior bindings.");
            }
            Require(backend.Active.Count == 0, "Disposing hotkey manager must unregister every binding.");
        }

        private static void ValidateSettings()
        {
            var settings = AppSettings.ParseLines(new[]
            {
                "LeagueExitGameHotkey=F8",
                "LeagueCloseLobbyHotkey=Ctrl+F9",
                "LeagueAutoHonorTeammateEnabled=True",
                "LeagueAutoReturnLobbyEnabled=True",
                "LeagueAutoMatchmakingEnabled=True",
                "LeagueAutoAcceptEnabled=True",
                "LeagueAutoReconnectEnabled=True",
                "LeagueAutoMatchmakingMinPartySize=3",
                "LeagueAutoMatchmakingStartDelayMs=2000",
                "LeagueAutoAcceptDelayMs=500"
            });
            Require(settings.LeagueExitGameHotkey == "F8", "Exit-game hotkey setting did not parse.");
            Require(settings.LeagueCloseLobbyHotkey == "Ctrl+F9", "Close-lobby hotkey setting did not parse.");
            Require(settings.LeagueAutoHonorTeammateEnabled && settings.LeagueAutoReturnLobbyEnabled,
                "Post-game automation settings did not parse.");
            Require(settings.LeagueAutoMatchmakingEnabled && settings.LeagueAutoAcceptEnabled,
                "Next-game automation settings did not parse.");
            Require(settings.LeagueAutoReconnectEnabled, "Reconnect preference did not parse.");
            Require(settings.LeagueAutoMatchmakingMinPartySize == 3 && settings.LeagueAutoMatchmakingStartDelayMs == 2000 && settings.LeagueAutoAcceptDelayMs == 500,
                "Next-game policy settings did not parse.");
            var serialized = string.Join("\n", settings.BuildLines());
            Require(serialized.Contains("LeagueExitGameHotkey=F8"), "Exit-game hotkey setting did not serialize.");
            Require(serialized.Contains("LeagueAutoAcceptEnabled=True"), "Auto-accept setting did not serialize.");
            Require(serialized.Contains("LeagueAutoReconnectEnabled=True"), "Reconnect setting did not serialize.");
            Require(serialized.IndexOf("Credential", StringComparison.OrdinalIgnoreCase) < 0 &&
                    serialized.IndexOf("password", StringComparison.OrdinalIgnoreCase) < 0 &&
                    serialized.IndexOf("account=", StringComparison.OrdinalIgnoreCase) < 0,
                "Formal settings must not contain the abandoned credential-input feature.");
        }

        internal static void ValidateAkariGameflowTransfer()
        {
            var settings = AppSettings.ParseLines(new string[0]);
            var before = LeagueAkariGameflowTransfer.Export(settings);
            Dictionary<string, object> parsed;
            string error;
            Require(LeagueAkariGameflowTransfer.TryParse(before, out parsed, out error) &&
                    parsed.Count == 19 && (double)parsed["autoMatchmakingMaximumMatchDuration"] == 0,
                "Default native gameflow must round-trip through source-shaped JSON.");
            var input = "{\"autoHonorEnabled\":true,\"autoHonorStrategy\":\"only-lobby-member\"," +
                "\"autoAcceptDelaySeconds\":1.5,\"autoMatchmakingMinimumMembers\":3," +
                "\"autoMatchmakingRematchStrategy\":\"fixed-duration\"," +
                "\"autoMatchmakingRematchFixedDuration\":42," +
                "\"invitationHandlingStrategies\":{\"<DEFAULT>\":\"ignore\",\"NORMAL\":\"accept\"}}";
            Require(LeagueAkariGameflowTransfer.TryParse(input, out parsed, out error),
                "Supported source gameflow settings must parse.");
            LeagueAkariGameflowTransfer.ApplyValidated(settings, parsed);
            Require(settings.LeagueAutoHonorTeammateEnabled &&
                    settings.LeagueAutoHonorStrategy == "only-lobby-member" &&
                    settings.LeagueAutoAcceptDelayMs == 1500 &&
                    settings.LeagueAutoMatchmakingMinPartySize == 3 &&
                    settings.LeagueAutoMatchmakingStopAfterMs == 42000 &&
                    settings.LeagueAutoMatchmakingStopPolicy == "fixed" &&
                    LeagueInvitationPolicies.Parse(settings.LeagueInvitationStrategies)["NORMAL"] == "accept" &&
                    !settings.LeagueAutoMatchmakingEnabled,
                "Partial import must apply only supplied fields without activating unrelated actions.");
            Require(LeagueAkariGameflowTransfer.TryParse(LeagueAkariGameflowTransfer.Export(settings),
                    out parsed, out error) && parsed.Count == 19,
                "Imported source settings must export as a valid full source object.");
            foreach (var invalid in new[] {
                "{\"autoAcceptEnabled\":\"true\"}",
                "{\"autoMatchmakingMaximumMatchDuration\":120}",
                "{\"autoMatchmakingMinimumMembers\":6}",
                "{\"autoAcceptDelaySeconds\":0.3}",
                "{\"autoHonorStrategy\":\"unsafe\"}",
                "{\"invitationHandlingStrategies\":{\"UNKNOWN\":\"accept\"}}",
                "{\"autoMatchmakingRoomNotices\":true}",
                "{\"autoAcceptEnabled\":true,\"autoReconnectEnabled\":null}"
            })
                Require(!LeagueAkariGameflowTransfer.TryParse(invalid, out parsed, out error),
                    "Invalid or unrepresentable source options must fail atomically.");
            Require(!settings.LeagueAutoAcceptEnabled &&
                    settings.LeagueAutoAcceptDelayMs == 1500,
                "Rejected imports must not mutate previously validated settings.");
        }

        private static void ValidateProcessActions()
        {
            using (var current = System.Diagnostics.Process.GetCurrentProcess())
            {
                var process = new WindowsLeagueDesktopPlatform().GetProcesses(new[] { current.ProcessName })
                    ?.SingleOrDefault(row => row.Id == current.Id);
                Require(process != null && process.StartedUtcTicks == current.StartTime.ToUniversalTime().Ticks,
                    "The Windows inventory must report a stable process identity for the current desktop session.");
            }

            var platform = new FakeDesktopPlatform();
            platform.AddProcess(10, "League of Legends(TM)");
            platform.AddProcess(20, "LeagueClient");
            platform.AddProcess(21, "LeagueClientUx");
            platform.AddProcess(30, "notepad");
            using (var service = new LeagueEfficiencyActionService(platform, waitForObservation: _ => Task.CompletedTask))
            {
                var lobby = service.CloseLobbyAsync().GetAwaiter().GetResult();
                Require(lobby.Status == "success" && !platform.IsProcessAlive(20) && !platform.IsProcessAlive(21),
                    "Close-lobby hotkey must close the League lobby even while the game is running.");
                Require(platform.IsProcessAlive(10), "Close-lobby hotkey must not close the game process.");

                var exit = service.ExitGameAsync().GetAwaiter().GetResult();
                Require(exit.Status == "success" && !platform.IsProcessAlive(10),
                    "Exit-game hotkey must kill Tencent League of Legends(TM).");
                Require(platform.IsProcessAlive(30), "Efficiency process actions touched an unrelated process.");
            }
        }

        private static void ValidateLobbyClose()
        {
            var owner = new LeagueClientSession("LeagueClient", 20, 3010, "fixture", "https", "fixture");
            FakeDesktopPlatform Desktop()
            {
                var desktop = new FakeDesktopPlatform();
                desktop.AddProcess(20, "LeagueClient");
                desktop.AddProcess(21, "LeagueClientUx");
                return desktop;
            }
            LeagueEfficiencyActionResult Close(FakeDesktopPlatform desktop, FakeQuit writer,
                Func<LeagueClientSession> session = null)
            {
                using (var service = new LeagueEfficiencyActionService(desktop, writer,
                    session ?? (() => owner), _ => Task.CompletedTask))
                    return service.CloseLobbyAsync().GetAwaiter().GetResult();
            }

            var platform = Desktop();
            var quit = new FakeQuit { OnSend = () => { platform.Remove(20); platform.Remove(21); } };
            var result = Close(platform, quit);
            Require(result.Status == "success" && result.AffectedProcesses == 2 &&
                ReferenceEquals(quit.Owner, owner) && quit.Calls == 1 && platform.Kills.Count == 0,
                "Scoped graceful close must observe the whole lobby exit.");

            platform = Desktop();
            platform.AddProcess(30, "League of Legends");
            quit = new FakeQuit();
            result = Close(platform, quit);
            Require(result.Status == "success" && platform.IsProcessAlive(30) && quit.Calls == 0 &&
                platform.Kills.SequenceEqual(new[] { 20, 21 }),
                "An active game must keep the existing lobby-only process close independent from the client quit endpoint.");

            platform = Desktop();
            platform.KeepRunning = true;
            result = Close(platform, new FakeQuit());
            Require(result.Status == "still-running" && platform.Kills.SequenceEqual(new[] { 20, 21 }),
                "A successful HTTP receipt is not proof of process exit.");
            platform = Desktop();
            result = Close(platform, new FakeQuit { StatusCode = 403 });
            Require(result.Status == "rejected" && platform.Kills.Count == 0,
                "An explicit rejection must not trigger process fallback.");
            result = Close(platform, new FakeQuit { StatusCode = 404 });
            Require(result.Status == "rejected" && platform.Kills.Count == 0,
                "An ambiguous not-found status must not authorize fallback.");
            result = Close(platform, new FakeQuit { StatusCode = 0 });
            Require(result.Status == "still-running" && platform.Kills.Count == 0,
                "A disconnected response alone must not repeat the action with process termination.");

            platform = Desktop();
            result = Close(platform, new FakeQuit { StatusCode = 0,
                OnSend = () => { platform.Remove(20); platform.Remove(21); } });
            Require(result.Status == "success" && platform.Kills.Count == 0,
                "Loss of the HTTP receipt is compatible with a verified process exit.");

            platform = Desktop();
            result = Close(platform, new FakeQuit { StatusCode = 0, OnSend = () => platform.Remove(21) });
            Require(result.Status == "partial" && result.AffectedProcesses == 1 && platform.Kills.Count == 0,
                "A renderer-only exit with an uncertain receipt must not trigger fallback or confirm full closure.");
            platform = Desktop();
            result = Close(platform, new FakeQuit { OnSend = () => platform.Remove(21) });
            Require(result.Status == "success" && result.AffectedProcesses == 2 && platform.Kills.SequenceEqual(new[] { 20 }),
                "An accepted partial exit can close only the verified original survivors.");

            platform = Desktop();
            result = Close(platform, new FakeQuit { StatusCode = 405 });
            Require(result.Status == "success" && platform.Kills.SequenceEqual(new[] { 20, 21 }),
                "A positively unsupported method can use only the observed lobby processes.");

            platform = Desktop();
            result = Close(platform, new FakeQuit { StatusCode = 405, OnSend = () => platform.AddProcess(20, "LeagueClient") });
            Require(result.Status == "changed" && platform.Kills.Count == 0,
                "A reused process ID must invalidate the captured fallback target.");
            result = Close(platform, new FakeQuit { OnSend = () => platform.AddProcess(20, "LeagueClient") });
            Require(result.Status == "restarted" && platform.Kills.Count == 0,
                "A replacement process during verification must remain running.");

            var midCloseDesktop = Desktop();
            midCloseDesktop.AfterKill = processId =>
            {
                if (processId == 20) midCloseDesktop.AddProcess(22, "LeagueClient");
            };
            result = Close(midCloseDesktop, new FakeQuit { StatusCode = 405 });
            Require(result.Status == "restarted" && result.AffectedProcesses == 1 &&
                midCloseDesktop.Kills.SequenceEqual(new[] { 20 }) &&
                midCloseDesktop.IsProcessAlive(21) && midCloseDesktop.IsProcessAlive(22),
                "A backend appearing during compatibility close must leave all remaining processes alone.");

            platform = Desktop();
            var replacement = new LeagueClientSession("LeagueClient", 20, 3011, "fixture-next", "https", "fixture");
            var session = owner;
            result = Close(platform, new FakeQuit { StatusCode = 405, OnSend = () => session = replacement }, () => session);
            Require(result.Status == "changed" && platform.Kills.Count == 0,
                "A replacement LCU owner must invalidate the fallback.");
            platform.Unobservable = true;
            Require(Close(platform, new FakeQuit()).Status == "unavailable",
                "An unreachable process inventory must not confirm an empty lobby.");

            platform = Desktop();
            var waiting = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task Wait(CancellationToken token)
            {
                var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                using (token.Register(() => release.TrySetCanceled()))
                {
                    waiting.TrySetResult(true);
                    await release.Task.ConfigureAwait(false);
                }
            }
            quit = new FakeQuit();
            using (var service = new LeagueEfficiencyActionService(platform, quit, () => owner, Wait))
            {
                var running = service.CloseLobbyAsync();
                Require(waiting.Task.Wait(TimeSpan.FromSeconds(5)), "Lobby close did not enter observation.");
                Require(service.CloseLobbyAsync().GetAwaiter().GetResult().Status == "busy" && quit.Calls == 1,
                    "The button and shortcut share a single active close operation.");
                service.Dispose();
                Require(running.GetAwaiter().GetResult().Status == "unavailable" && platform.Kills.Count == 0,
                    "Disposal must cancel active observation without dispatching a fallback.");
            }

            platform = Desktop();
            quit = new FakeQuit();
            using (var lifecycle = new SemaphoreSlim(1, 1))
            using (var service = new LeagueEfficiencyActionService(platform, quit, () => owner, Wait,
                lobbyLifecycleGate: lifecycle))
            using (var recovery = new LeagueClientUxRepairWriteApiClient(
                new LeagueClientSessionProvider(new ResilientLeagueClientSessionDiscovery()), lifecycle))
            {
                lifecycle.Wait();
                try
                {
                    Require(service.CloseLobbyAsync().GetAwaiter().GetResult().Status == "busy" && quit.Calls == 0 && platform.Kills.Count == 0,
                        "Lobby close dispatched while a recovery owned the lifecycle gate.");
                }
                finally { lifecycle.Release(); }

                waiting = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var closing = service.CloseLobbyAsync();
                Require(waiting.Task.Wait(TimeSpan.FromSeconds(5)), "Shared lifecycle gate fixture did not reach close readback.");
                Require(recovery.TryRestartUxAsync(CancellationToken.None).GetAwaiter().GetResult().State == "busy" && quit.Calls == 1,
                    "Interface recovery bypassed a lobby close waiting for process readback.");
                service.Dispose();
                Require(closing.GetAwaiter().GetResult().Status == "unavailable" && lifecycle.CurrentCount == 1,
                    "Cancellation did not return the shared lifecycle gate.");
                Require(recovery.TryRestartUxAsync(CancellationToken.None).GetAwaiter().GetResult().State == "unavailable" && lifecycle.CurrentCount == 1,
                    "Unavailable recovery did not return the lifecycle gate.");
            }

            Require(!LeagueClientWriteApiClient.IsAllowedTargetForSmokeTest("POST", "/process-control/v1/process/quit"),
                "Only the typed session-bound path may request a lobby exit.");
        }

        private static void ValidateUiContract()
        {
            foreach (var pair in LeagueEfficiencyText.DefaultsForSmokeTest())
            {
                Require(!string.IsNullOrWhiteSpace(pair.Key) && !string.IsNullOrWhiteSpace(pair.Value),
                    "League Efficiency UI text contract contains an empty key/default.");
                Require(pair.Key.IndexOf("Credential", StringComparison.OrdinalIgnoreCase) < 0,
                    "Abandoned credential UI key must not ship.");
            }
        }

        private static void ValidateReadableSettingRows()
        {
            Require(LeagueEfficiencyForm.RequiredSettingRowHeightForSmokeTest(35, 18) >= 82 &&
                LeagueEfficiencyForm.RequiredSettingRowHeightForSmokeTest(35, 42) >= 107 &&
                LeagueEfficiencyForm.RequiredSettingRowHeightForSmokeTest(27, 58) >= 115,
                "Settings rows must grow to contain wrapped descriptions instead of clipping text.");
        }

        private static void ValidateScrollContract()
        {
            using (var root = new TableLayoutPanel
            {
                Padding = new Padding(17),
                AutoScroll = false
            })
            {
                root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
                root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
                root.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
                root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

                LeagueSoftGlassSkin.ConfigureEfficiencyScrollSurfaceForSmokeTest(root);

                Require(root.AutoScroll, "League Efficiency embedded content must remain vertically scrollable.");
                Require(root.AutoScrollMinSize.Width == 0,
                    "League Efficiency scroll contract must not force a horizontal scroll range.");
                Require(root.AutoScrollMinSize.Height == root.Padding.Vertical + 34 + 48 + 43,
                    "League Efficiency scroll extent must be derived from compacted absolute rows plus padding.");
            }
        }

        private static Dictionary<string, LeagueHotkeyBinding> Bindings(string exit, string lobby)
        {
            string error;
            LeagueHotkeyBinding a;
            LeagueHotkeyBinding b;
            Require(LeagueHotkeyBinding.TryParse(exit, out a, out error), error);
            Require(LeagueHotkeyBinding.TryParse(lobby, out b, out error), error);
            return new Dictionary<string, LeagueHotkeyBinding>(StringComparer.Ordinal)
            {
                { LeagueEfficiencyModule.ExitGameAction, a },
                { LeagueEfficiencyModule.CloseLobbyAction, b }
            };
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class FakeHotkeyBackend : ILeagueHotkeyBackend
        {
            internal sealed class Registered
            {
                public uint Modifiers;
                public uint VirtualKey;
            }

            public readonly Dictionary<int, Registered> Active = new Dictionary<int, Registered>();
            public int FailNextId = -1;
            public IntPtr LastWindowHandle = new IntPtr(-1);

            public bool Register(IntPtr windowHandle, int id, uint modifiers, uint virtualKey)
            {
                LastWindowHandle = windowHandle;
                if (id == FailNextId)
                {
                    FailNextId = -1;
                    return false;
                }
                Active[id] = new Registered { Modifiers = modifiers, VirtualKey = virtualKey };
                return true;
            }

            public bool Unregister(IntPtr windowHandle, int id)
            {
                Active.Remove(id);
                return true;
            }
        }

        private sealed class FakeDesktopPlatform : ILeagueDesktopPlatform
        {
            private readonly Dictionary<int, LeagueProcessSnapshot> _alive = new Dictionary<int, LeagueProcessSnapshot>();
            private long _start;
            internal bool Unobservable, KeepRunning;
            internal Action<int> AfterKill;
            internal readonly List<int> Kills = new List<int>();
            public void AddProcess(int id, string name)
            {
                _alive[id] = new LeagueProcessSnapshot { Id = id, Name = name, StartedUtcTicks = ++_start };
            }
            public IReadOnlyList<LeagueProcessSnapshot> GetProcesses(IReadOnlyCollection<string> names)
                => Unobservable ? null : _alive.Values.Where(process => names.Contains(process.Name)).ToArray();
            public bool IsProcessAlive(int processId) { return _alive.ContainsKey(processId); }
            internal void Remove(int id) { _alive.Remove(id); }
            public bool Kill(LeagueProcessSnapshot target)
            {
                Kills.Add(target.Id);
                var removed = !KeepRunning && _alive.TryGetValue(target.Id, out var current) &&
                    target.Matches(current) && _alive.Remove(target.Id);
                if (removed) AfterKill?.Invoke(target.Id);
                return removed;
            }
        }

        private sealed class FakeQuit : ILeagueLobbyQuitApi
        {
            internal int StatusCode = 204, Calls;
            internal LeagueClientSession Owner;
            internal Action OnSend;
            public Task<LeagueClientWriteResponse> TryQuitLobbyAsync(LeagueClientSession expected, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Owner = expected;
                Calls++;
                OnSend?.Invoke();
                return Task.FromResult(StatusCode == 0 ? null : new LeagueClientWriteResponse { StatusCode = StatusCode });
            }
        }
    }
}
