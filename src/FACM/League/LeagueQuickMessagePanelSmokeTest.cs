using System;
using System.Linq;
using FACM.Services;

namespace FACM.League
{
    internal static class LeagueQuickMessagePanelSmokeTest
    {
        private static void Require(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException("Quick-message panel: " + description);
        }

        internal static void Validate()
        {
            var slots = Enumerable.Range(0, 10).Select(i => "  队友 & <" + i + ">!”  ").ToArray();
            slots[9] = new string('好', 120);
            slots[2] = "\"\\";
            var json = LeagueQuickMessagePanelPresets.Save(slots);
            Require(LeagueQuickMessagePanelPresets.Parse(json).SequenceEqual(slots.Select(s => s.Trim())) &&
                LeagueQuickMessagePanelPresets.NormalizeJson(json) == json, "ten-slot roundtrip");
            foreach (var invalid in new[] { "a\r", "b\nc", "\tx", "", null, new string('好', 121) })
                Require(LeagueQuickMessagePanelPresets.NormalizeMessage(invalid) == "", "invalid line");
            foreach (var bad in new[] { null, "", "bad", "[]", "[1,2]", new string('x', 4001) })
                Require(LeagueQuickMessagePanelPresets.Parse(bad).SequenceEqual(Enumerable.Repeat("", 10)), "invalid JSON");
            var rejected = false;
            try { LeagueQuickMessagePanelPresets.Save(new string[9]); }
            catch (ArgumentException) { rejected = true; }
            Require(rejected, "invalid slot count");

            LeagueQuickMessagePanelKey key;
            string error;
            var names = new[] { "", "Ctrl", "Alt", "Shift", "~", "Oemtilde" };
            var codes = new uint[] { 0, 17, 18, 16, 192, 192 };
            for (var i = 0; i < names.Length; i++)
                Require(LeagueQuickMessagePanelKey.TryParse(" " + names[i].ToLowerInvariant(), out key, out error) &&
                    key.Vk == codes[i] && key.Enabled == (i != 0) && key.IsModifier == (i > 0 && i < 4) &&
                    key.ToString() == (i == 5 ? "~" : names[i]), "key " + i);
            foreach (var bad in new[] { "a", "1", "Ctrl+A", "F8", "???" })
                Require(!LeagueQuickMessagePanelKey.TryParse(bad, out key, out error) && error.Length > 0, "bad key");

            ValidateState();
            ValidateRandomMessages();
            var styles = LeagueQuickMessagePanelForm.PanelStyles;
            Require((styles & 0x080000A8) == 0x08000088, "non-activating clickable tool window");
            ValidateSettings(json);
        }

        private static void ValidateRandomMessages()
        {
            var random = new LeagueRandomMessages();
            Require(random.Pressed(true) && !random.Pressed(true) && !random.Pressed(false) && random.Pressed(true),
                "random hotkey must be edge-triggered");
            Require(LeagueRandomMessages.VirtualKey("F1") == 112 && LeagueRandomMessages.VirtualKey("F12") == 123 &&
                LeagueRandomMessages.VirtualKey("F13") == 0 && LeagueRandomMessages.VirtualKey("") == 0, "random keys");
            string[] pool;
            Require(LeagueRandomMessages.TryRead("", out pool) && pool.Length == 0, "no built-in library");
            pool = new[] { "A", "B" };
            var last = random.Pick(pool);
            for (var i = 0; i < 100; i++)
            {
                var next = random.Pick(pool);
                Require(pool.Contains(next) && next != last, "immediate duplicate");
                last = next;
            }
            Require(random.Pick(new string[0]) == null && random.Pick(new[] { "only" }) == "only", "small library");
            var library = "[\" A01 \",\"A01\",\"A02\",\"a=b\"]";
            Require(LeagueRandomMessages.TryRead(library, out pool) && pool.SequenceEqual(new[] { "A01", "A02", "a=b" }),
                "import priority and deduplication");
            string[] items;
            foreach (var malformed in new[] { "null", "{}", "[1]", "[\"a\\nb\"]", "[\"\"]", new string('a', 8001),
                "[\"" + new string('x', 121) + "\"]", "[" + string.Join(",", Enumerable.Repeat("\"a\"", 501)) + "]" })
                Require(!LeagueRandomMessages.TryRead(malformed, out items), "invalid library accepted");
            var settings = new AppSettings { LeagueRandomMessageKey = "f8", LeagueRandomMessageLibrary = library };
            var restored = AppSettings.ParseLines(settings.BuildLinesForSmokeTest());
            Require(restored.LeagueRandomMessageKey == "F8" &&
                restored.LeagueRandomMessageLibrary == LeagueRandomMessages.NormalizeJson(library) &&
                AppSettingsRecovery.ContainsKnownSetting(new[] { "LeagueRandomMessageKey=F8" }) &&
                AppSettingsRecovery.ContainsKnownSetting(new[] { "LeagueRandomMessageLibrary=[]" }), "local library recovery");
            CloudSettingsSnapshot.Capture(new AppSettings()).ApplyTo(restored);
            Require(restored.LeagueRandomMessageKey == "F8" && restored.LeagueRandomMessageLibrary.Contains("A01"),
                "cloud restore must preserve local library");
        }

        private static void ValidateState()
        {
            var state = new LeagueQuickMessagePanelState();
            var digits = new bool[10];
            digits[0] = true;
            Require(!state.Tick(true, false, digits).Show && state.Tick(true, true, digits).SelectedSlot == -1 &&
                !state.Visible, "held outside game");
            Require(state.Tick(false, true, digits).Hide, "release");
            var first = state.Tick(true, true, digits);
            Require(first.Show && first.SelectedSlot == 0 && state.Visible, "open");
            for (var i = 0; i < 10; i++)
            {
                Require(LeagueQuickMessagePanelState.Digit(i) == "1234567890"[i] - '0', "digit mapping");
                Array.Clear(digits, 0, digits.Length);
                state.Tick(true, true, digits);
                digits[i] = true;
                Require(state.Tick(true, true, digits).SelectedSlot == i &&
                    state.Tick(true, true, digits).SelectedSlot == -1, "edge " + i);
            }
            digits[1] = digits[2] = true;
            Require(state.Tick(true, true, digits).SelectedSlot == 1 &&
                state.Tick(true, true, digits).SelectedSlot == -1, "simultaneous edges");
            Require(state.Tick(true, false, digits).Hide && !state.Tick(true, true, digits).Show &&
                !state.Visible, "focus loss");
            state.Tick(false, false, digits);
            Require(state.Tick(true, true, digits).SelectedSlot == 1 && state.Tick(false, true, digits).Hide &&
                !state.Visible, "release resets edges");
            var phase = new LeagueDashboardPhaseState { Connected = true };
            foreach (var name in new[] { "Lobby", "ChampSelect", "EndOfGame", "InProgress" })
            {
                phase.Phase = name;
                Require(LeagueQuickMessagePanelHost.InGame(phase) == (name == "InProgress"), "phase " + name);
            }
            phase.Connected = false;
            Require(!LeagueQuickMessagePanelHost.InGame(phase) && !LeagueQuickMessagePanelHost.InGame(null), "disconnected");
        }

        private static void ValidateSettings(string json)
        {
            var lines = new[] { "leaguequickmessagepanelkey= oEmTiLde ", "LeagueQuickMessagePanelPresets=" + json };
            foreach (var line in lines)
                Require(AppSettingsRecovery.ContainsKnownSetting(new[] { line }), "recovery key");
            var settings = AppSettings.ParseLines(lines);
            var restored = AppSettings.ParseLines(settings.BuildLinesForSmokeTest());
            Require(restored.LeagueQuickMessagePanelKey == "~" && restored.LeagueQuickMessagePanelPresets == json, "INI");
            var snapshot = CloudSettingsSnapshot.Capture(restored);
            GgmanPortableSettingsStore.Validate(new GgmanPortableSettingsProfile { Settings = snapshot });
            var target = new AppSettings();
            snapshot.ApplyTo(target);
            Require(target.LeagueQuickMessagePanelKey == "~" && target.LeagueQuickMessagePanelPresets == json, "cloud");
            snapshot.LeagueQuickMessagePanelKey = snapshot.LeagueQuickMessagePanelPresets = null;
            GgmanPortableSettingsStore.Validate(new GgmanPortableSettingsProfile { Settings = snapshot });
            snapshot.ApplyTo(target);
            Require(target.LeagueQuickMessagePanelKey == "" && target.LeagueQuickMessagePanelPresets == "", "legacy settings");
        }
    }
}
