using System;
using System.Collections.Generic;
using System.Linq;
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
            var platform = new FakeDesktopPlatform();
            platform.AddProcess(10, "League of Legends(TM)");
            platform.AddProcess(20, "LeagueClient");
            platform.AddProcess(21, "LeagueClientUx");
            platform.AddProcess(30, "notepad");
            var service = new LeagueEfficiencyActionService(platform);

            var lobby = service.CloseLobbyAsync().GetAwaiter().GetResult();
            Require(lobby.Status == "success" && !platform.IsProcessAlive(20) && !platform.IsProcessAlive(21),
                "Close-lobby hotkey must close the League lobby even while the game is running.");
            Require(platform.IsProcessAlive(10), "Close-lobby hotkey must not close the game process.");

            var exit = service.ExitGameAsync().GetAwaiter().GetResult();
            Require(exit.Status == "success" && !platform.IsProcessAlive(10),
                "Exit-game hotkey must kill Tencent League of Legends(TM).");
            Require(platform.IsProcessAlive(30), "Efficiency process actions touched an unrelated process.");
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
            private readonly Dictionary<int, string> _alive = new Dictionary<int, string>();
            public void AddProcess(int id, string name) { _alive[id] = name; }
            public IReadOnlyList<LeagueProcessSnapshot> GetProcesses()
            {
                return _alive.Select(pair => new LeagueProcessSnapshot { Id = pair.Key, Name = pair.Value }).ToArray();
            }
            public bool IsProcessAlive(int processId) { return _alive.ContainsKey(processId); }
            public bool Kill(int processId) { return _alive.Remove(processId); }
        }
    }
}
