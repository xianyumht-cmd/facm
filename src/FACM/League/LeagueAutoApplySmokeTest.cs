using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FACM.Performance;
using FACM.Services;

namespace FACM.League
{
    internal static class LeagueAutoApplySmokeTest
    {
        public static void Validate()
        {
            ValidateSettingsPersistenceContract();
            ValidateChampionSpellPresetContracts();
            ValidateRuneEditorCatalog();
            ValidateExpandedChampionPresetCatalogs();
            ValidateAkariChampionPresetTransfer();
            ValidateStableExactlyOnceContract();
            ValidateConfigurableLoadoutDelay();
            ValidateDisableAndPhaseContract();
            ValidateSharedPayloadCache();
            ValidateResultTruthfulness();
            ValidateStatusObserverIsolation();
            ValidateUiTextDefaults();
        }

        private static void ValidateAkariChampionPresetTransfer()
        {
            const string akari = "{\"runesV2\":{\"157\":{\"ranked-top\":{\"primaryStyleId\":8000," +
                "\"subStyleId\":8100,\"selectedPerkIds\":[8005,9111,9104,8014,8139,8135,5005,5008,5001]}}}," +
                "\"summonerSpells\":{\"157\":{\"ranked-top\":{\"spell1Id\":4,\"spell2Id\":14}}}}";
            var parsed = LeagueAkariChampionPresetTransfer.Import(akari);
            Require(parsed.HasRunes && parsed.HasSpells && parsed.RuneCount == 1 && parsed.SpellCount == 1 &&
                LeagueChampionRunePresets.Resolve(parsed.Runes, 157, "ranked-top") != null &&
                LeagueChampionSpellPresets.Resolve(parsed.Spells, 157, "ranked-top").Spell2Id == 14,
                "Pinned Akari rune and spell settings must import together.");
            var exported = LeagueAkariChampionPresetTransfer.Export(
                LeagueChampionRunePresets.Parse(parsed.Runes), LeagueChampionSpellPresets.Parse(parsed.Spells));
            var roundtrip = LeagueAkariChampionPresetTransfer.Import(exported);
            Require(!roundtrip.HasEnabled && roundtrip.RuneCount == 1 && roundtrip.SpellCount == 1 &&
                LeagueChampionRunePresets.Resolve(roundtrip.Runes, 157, "ranked-top").SelectedPerkIds.Count == 9,
                "Akari clipboard export must round-trip source fields.");
            var fullRunes = Enumerable.Range(1, 256).Select(id => new LeagueChampionRunePreset
            {
                ChampionId = id, Group = "normal", PrimaryStyleId = 8000,
                SecondaryStyleId = 8100,
                SelectedPerkIds = new List<int> { 8005, 9111, 9104, 8014, 8139, 8135, 5005, 5008, 5001 }
            }).ToArray();
            var fullSpells = Enumerable.Range(1, 256).Select(id => new LeagueChampionSpellPreset
            {
                ChampionId = id, Group = "normal", Spell1Id = 4, Spell2Id = 14
            }).ToArray();
            var fullImport = LeagueAkariChampionPresetTransfer.Import(
                LeagueAkariChampionPresetTransfer.Export(fullRunes, fullSpells));
            Require(fullImport.RuneCount == 256 && fullImport.SpellCount == 256 &&
                LeagueChampionRunePresets.Parse(fullImport.Runes).Count == 256 &&
                LeagueChampionSpellPresets.Parse(fullImport.Spells).Count == 256,
                "Akari clipboard transfer must retain full 256-entry local catalogs.");
            var tooMany = false;
            try
            {
                LeagueAkariChampionPresetTransfer.Export(fullRunes.Concat(new[]
                {
                    new LeagueChampionRunePreset
                    {
                        ChampionId = 257, Group = "normal", PrimaryStyleId = 8000,
                        SecondaryStyleId = 8100,
                        SelectedPerkIds = new List<int> { 8005, 9111, 9104, 8014, 8139, 8135, 5005, 5008, 5001 }
                    }
                }), fullSpells);
            }
            catch (ArgumentException) { tooMany = true; }
            Require(tooMany, "Akari clipboard transfer must reject oversized catalogs.");
            var enabledExport = LeagueAkariChampionPresetTransfer.Export(
                LeagueChampionRunePresets.Parse(parsed.Runes),
                LeagueChampionSpellPresets.Parse(parsed.Spells), true);
            var enabledImport = LeagueAkariChampionPresetTransfer.Import(enabledExport);
            Require(enabledImport.HasEnabled && enabledImport.Enabled &&
                enabledImport.RuneCount == 1 && enabledImport.SpellCount == 1,
                "Full Akari champion settings must preserve the global enabled option.");
            var disabledOnly = LeagueAkariChampionPresetTransfer.Import("{\"enabled\":false}");
            Require(disabledOnly.HasEnabled && !disabledOnly.Enabled &&
                !disabledOnly.HasRunes && !disabledOnly.HasSpells,
                "An enabled-only Akari update must not replace either preset catalog.");
            var spellsOnly = LeagueAkariChampionPresetTransfer.Import(
                "{\"summonerSpells\":{\"157\":{\"normal\":{\"spell1Id\":4,\"spell2Id\":14}}}}");
            Require(!spellsOnly.HasRunes && spellsOnly.HasSpells && spellsOnly.SpellCount == 1,
                "Importing one Akari catalog must preserve the other local catalog.");
            var invalid = new[]
            {
                "{\"runesV2\":{\"157\":{\"ranked-top\":{\"primaryStyleId\":8000}}}}",
                "{\"summonerSpells\":{\"157\":{\"unknown\":{\"spell1Id\":4,\"spell2Id\":14}}}}",
                "{\"summonerSpells\":{\"157\":{\"normal\":{\"spell1Id\":4,\"spell2Id\":4}}}}",
                "{\"summonerSpells\":{\"abc\":{}}}",
                "{\"unrelated\":{}}",
                "{\"enabled\":1}",
                "{\"enabled\":\"true\"}"
            };
            foreach (var input in invalid)
            {
                var rejected = false;
                try { LeagueAkariChampionPresetTransfer.Import(input); }
                catch (ArgumentException) { rejected = true; }
                Require(rejected, "Malformed or unsupported Akari data must reject the entire import.");
            }
        }

        private static void ValidateExpandedChampionPresetCatalogs()
        {
            var spellRows = Enumerable.Range(1, 256).Select(id => new LeagueChampionSpellPreset
            {
                ChampionId = id, Group = "ranked-default", Spell1Id = 4, Spell2Id = 14
            }).ToArray();
            var runeRows = Enumerable.Range(1, 256).Select(id => new LeagueChampionRunePreset
            {
                ChampionId = id, Group = "ranked-default", PrimaryStyleId = 8000,
                SecondaryStyleId = 8100,
                SelectedPerkIds = new List<int> { 8005, 9111, 9104, 8014, 8139, 8135, 5005, 5008, 5001 }
            }).ToArray();
            var spells = LeagueChampionSpellPresets.Serialize(spellRows);
            var runes = LeagueChampionRunePresets.Serialize(runeRows);
            Require(spells.StartsWith("z1:", StringComparison.Ordinal) &&
                runes.StartsWith("z1:", StringComparison.Ordinal) &&
                spells.Length <= 4096 && runes.Length <= 7500 &&
                LeagueChampionSpellPresets.Parse(spells).Count == 256 &&
                LeagueChampionRunePresets.Parse(runes).Count == 256,
                "Full-capacity compressed champion catalogs did not roundtrip.");
            var restored = AppSettings.ParseLines(new[]
            {
                "LeagueChampionSpellPresets=" + spells,
                "LeagueChampionRunePresets=" + runes
            });
            var cloud = CloudSettingsSnapshot.Capture(restored);
            var fromCloud = AppSettings.ParseLines(Array.Empty<string>());
            cloud.ApplyTo(fromCloud);
            Require(fromCloud.LeagueChampionSpellPresets == spells &&
                fromCloud.LeagueChampionRunePresets == runes &&
                LeagueChampionRunePresets.Resolve(fromCloud.LeagueChampionRunePresets, 256, "ranked-top") != null,
                "Compressed champion presets lost local/cloud or ranked fallback compatibility.");
            var runeLimit = false;
            var spellLimit = false;
            try
            {
                LeagueChampionRunePresets.Upsert(runes, new LeagueChampionRunePreset
                {
                    ChampionId = 257, Group = "ranked-default", PrimaryStyleId = 8000,
                    SecondaryStyleId = 8100,
                    SelectedPerkIds = new List<int> { 8005, 9111, 9104, 8014, 8139, 8135, 5005, 5008, 5001 }
                });
            }
            catch (ArgumentException) { runeLimit = true; }
            try
            {
                LeagueChampionSpellPresets.Upsert(spells, new LeagueChampionSpellPreset
                {
                    ChampionId = 257, Group = "ranked-default", Spell1Id = 4, Spell2Id = 14
                });
            }
            catch (ArgumentException) { spellLimit = true; }
            Require(runeLimit && spellLimit &&
                LeagueChampionRunePresets.Parse(runes).Count == 256 &&
                LeagueChampionSpellPresets.Parse(spells).Count == 256,
                "Full champion catalogs must reject the 257th entry without damaging saved data.");
            Require(LeagueChampionSpellPresets.Parse("z1:%%%").Count == 0 &&
                LeagueChampionRunePresets.Parse("z1:%%%").Count == 0 &&
                LeaguePresetCodec.Decode("z1:%%%", 7500) == null,
                "Malformed compressed champion presets must fail closed.");
            var runeProtected = false;
            var spellProtected = false;
            try { LeagueChampionRunePresets.Upsert("z1:%%%", runeRows[0]); }
            catch (ArgumentException) { runeProtected = true; }
            try { LeagueChampionSpellPresets.Remove("z1:%%%", 1, "ranked-default"); }
            catch (ArgumentException) { spellProtected = true; }
            Require(runeProtected && spellProtected,
                "An unreadable saved catalog must not be overwritten by editing or removal.");
            var expanded = new string('x', LeaguePresetCodec.MaxExpandedBytes + 1);
            var oversized = "z1:" + Convert.ToBase64String(CompressForSmokeTest(expanded));
            Require(LeaguePresetCodec.Decode(oversized, 7500) == null,
                "Compressed catalog expansion limit was bypassed.");
        }

        private static byte[] CompressForSmokeTest(string text)
        {
            using (var stream = new System.IO.MemoryStream())
            {
                using (var compressor = new System.IO.Compression.DeflateStream(
                    stream, System.IO.Compression.CompressionLevel.Optimal, true))
                {
                    var bytes = System.Text.Encoding.UTF8.GetBytes(text);
                    compressor.Write(bytes, 0, bytes.Length);
                }
                return stream.ToArray();
            }
        }

        private static void ValidateRuneEditorCatalog()
        {
            const string styles = @"{""schemaVersion"":2,""styles"":[{""id"":8000,""name"":""Precision"",""allowedSubStyles"":[8100],""slots"":[{""type"":""kKeyStone"",""perks"":[8005,8008]},{""type"":""kMixedRegularSplashable"",""perks"":[9111]},{""type"":""kMixedRegularSplashable"",""perks"":[9104]},{""type"":""kMixedRegularSplashable"",""perks"":[8014]},{""type"":""kStatMod"",""perks"":[5008,5005]},{""type"":""kStatMod"",""perks"":[5008,5002]},{""type"":""kStatMod"",""perks"":[5001,5011]}]},{""id"":8100,""name"":""Domination"",""allowedSubStyles"":[8000],""slots"":[{""type"":""kKeyStone"",""perks"":[8112]},{""type"":""kMixedRegularSplashable"",""perks"":[8126,8139]},{""type"":""kMixedRegularSplashable"",""perks"":[8135]},{""type"":""kMixedRegularSplashable"",""perks"":[8105]},{""type"":""kStatMod"",""perks"":[5008,5005]},{""type"":""kStatMod"",""perks"":[5008,5002]},{""type"":""kStatMod"",""perks"":[5001,5011]}]}]}";
            const string perks = "[{\"id\":8005,\"name\":\"Press\"},{\"id\":8008,\"name\":\"Lethal\"},{\"id\":9111,\"name\":\"Triumph\"},{\"id\":9104,\"name\":\"Legend\"},{\"id\":8014,\"name\":\"Coup\"},{\"id\":8112,\"name\":\"Electro\"},{\"id\":8126,\"name\":\"Sudden\"},{\"id\":8139,\"name\":\"Taste\"},{\"id\":8135,\"name\":\"Hunter\"},{\"id\":8105,\"name\":\"Relentless\"},{\"id\":5008,\"name\":\"Adaptive\"},{\"id\":5005,\"name\":\"Speed\"},{\"id\":5002,\"name\":\"Movement\"},{\"id\":5001,\"name\":\"Health\"},{\"id\":5011,\"name\":\"Scaling\"}]";
            var catalog = LeagueRuneCatalog.Parse(
                System.Text.Encoding.UTF8.GetBytes(styles), System.Text.Encoding.UTF8.GetBytes(perks));
            var champions = LeagueRuneCatalog.ParseChampions(System.Text.Encoding.UTF8.GetBytes(
                "[{\"id\":157,\"name\":\"Yasuo\"},{\"id\":145,\"name\":\"KaiSa\"}]"));
            Require(champions.Count == 2 && champions.Any(row => row.Id == 157) &&
                LeagueRuneCatalog.ParseChampions(System.Text.Encoding.UTF8.GetBytes(
                    "[{\"id\":157,\"name\":\"Yasuo\"},{\"id\":157,\"name\":\"Duplicate\"}]")).Count == 0,
                "Champion preset manager must use a validated local LCU champion directory.");
            var spellOptions = LeagueRuneCatalog.ParseSummonerSpells(System.Text.Encoding.UTF8.GetBytes(
                "[{\"id\":4,\"name\":\"Flash\",\"gameModes\":[\"CLASSIC\",\"ARAM\"]},{\"id\":14,\"name\":\"Ignite\",\"gameModes\":[\"CLASSIC\"]}]"));
            Require(spellOptions.Count == 2 &&
                spellOptions.Single(option => option.Id == 4).SupportsGroup("aram") &&
                !spellOptions.Single(option => option.Id == 14).SupportsGroup("aram") &&
                spellOptions.Single(option => option.Id == 14).SupportsGroup("ranked-middle") &&
                spellOptions.Any(option => option.Id == 4) &&
                LeagueRuneCatalog.ParseSummonerSpells(System.Text.Encoding.UTF8.GetBytes(
                    "[{\"id\":4,\"name\":\"Flash\"},{\"id\":4,\"name\":\"Duplicate\"}]")).Count == 0,
                "Manual spell editor must reject a malformed LCU spell directory.");
            Require(LeagueChampionSpellPresets.KnownGroups.Contains("ranked-utility") &&
                LeagueChampionSpellPresets.KnownGroups.Contains("aram"),
                "Champion preset manager lost supported source mode groups.");
            Require(LeagueRuneCatalog.Parse(
                    System.Text.Encoding.UTF8.GetBytes(styles.Replace(
                        "\"schemaVersion\":2", "\"schemaVersion\":3")),
                    System.Text.Encoding.UTF8.GetBytes(perks)) == null,
                "Unsupported rune schema versions must fail closed.");
            Require(catalog != null && catalog.Styles.Count == 2 &&
                catalog.Choices(new[] { 8005 }).Single().Name == "Press",
                "Rune editor did not load the current LCU perk catalog.");
            var preset = new LeagueChampionRunePreset
            {
                ChampionId = 157, Group = "ranked-top", PrimaryStyleId = 8000,
                SecondaryStyleId = 8100,
                SelectedPerkIds = new List<int> { 8005, 9111, 9104, 8014, 8139, 8135, 5008, 5002, 5001 }
            };
            Require(catalog.Valid(preset) && catalog.StatChoices(8000, 1).Any(option => option.Id == 5002),
                "Source-pinned typed stat-mod slots or valid nine-slot rune selection were rejected.");
            preset.SelectedPerkIds[5] = 8126;
            Require(!catalog.Valid(preset), "Two secondary perks from the same row were accepted.");
            preset.SelectedPerkIds[5] = 8135;
            preset.SelectedPerkIds[8] = 5008;
            Require(!catalog.Valid(preset), "Invalid stat shard row was accepted.");
            preset.SelectedPerkIds[8] = 5001;
            preset.SecondaryStyleId = 8000;
            Require(!catalog.Valid(preset), "Primary style was accepted as its own secondary.");
            Require(LeagueRuneCatalog.Parse(new byte[2 * 1024 * 1024 + 1],
                System.Text.Encoding.UTF8.GetBytes(perks)) == null,
                "Oversized LCU perk catalog was accepted.");
        }

        private static void ValidateChampionSpellPresetContracts()
        {
            var defaults = AppSettings.ParseLines(Array.Empty<string>());
            Require(!defaults.LeagueChampionSpellPresetsEnabled &&
                    LeagueChampionSpellPresets.Parse(defaults.LeagueChampionSpellPresets).Count == 0 &&
                    LeagueChampionRunePresets.Parse(defaults.LeagueChampionRunePresets).Count == 0,
                "Champion spell presets must default off and empty.");

            var rankedTop = LeagueChampionSpellPresets.GroupFor(420, "ranked", "top");
            var rankedSupport = LeagueChampionSpellPresets.GroupFor(440, "ranked", "support");
            Require(rankedTop == "ranked-top" && rankedSupport == "ranked-utility" &&
                    LeagueChampionSpellPresets.GroupFor(400, "ranked", "top") == "normal" &&
                    LeagueChampionSpellPresets.GroupFor(450, "aram", "none") == "aram" &&
                    LeagueChampionSpellPresets.GroupFor(1700, null, "none", "NEXUSBLITZ") == "nexusblitz" &&
                    LeagueChampionSpellPresets.GroupFor(1700, null, "none", "ULTBOOK") == "ultbook" &&
                    LeagueChampionSpellPresets.GroupFor(3270, null, "none", "ARAM") == null &&
                    LeagueChampionSpellPresets.GroupFor(3270, null, "none") == null &&
                    LeagueChampionSpellPresets.GroupFor(9999, "ranked", "jungle", "CLASSIC",
                        "RANKED_EXPERIMENTAL") == "ranked-jungle" &&
                    LeagueChampionSpellPresets.GroupFor(9999, "ranked", "top", "CLASSIC",
                        "NORMAL") == "normal" &&
                    LeagueChampionSpellPresets.GroupFor(9999, "ranked", "top", "ARAM",
                        "RANKED_EXPERIMENTAL") == null,
                "Champion spell preset mode / queue isolation regressed.");

            var encoded = LeagueChampionSpellPresets.Serialize(new[]
            {
                new LeagueChampionSpellPreset
                {
                    ChampionId = 157, Group = "ranked-default", Spell1Id = 4, Spell2Id = 14
                }
            });
            var fallback = LeagueChampionSpellPresets.Resolve(encoded, 157, rankedTop);
            Require(fallback != null && fallback.Group == "ranked-default" && fallback.Spell2Id == 14,
                "Ranked champion default spell fallback was lost.");

            encoded = LeagueChampionSpellPresets.Upsert(encoded, new LeagueChampionSpellPreset
            {
                ChampionId = 157, Group = rankedTop, Spell1Id = 4, Spell2Id = 11
            });
            Require(LeagueChampionSpellPresets.Resolve(encoded, 157, rankedTop).Spell2Id == 11 &&
                    LeagueChampionSpellPresets.Resolve(encoded, 157, rankedSupport).Spell2Id == 14,
                "Lane-specific preset did not override ranked default only for its own lane.");
            Require(LeagueChampionSpellPresets.Parse("[{\"ChampionId\":157,\"Group\":\"normal\",\"Spell1Id\":4,\"Spell2Id\":4}]").Count == 0 &&
                    LeagueChampionSpellPresets.Parse(new string('x', 4097)).Count == 0,
                "Invalid or oversized champion spell presets must fail closed.");

            var runePreset = new LeagueChampionRunePreset
            {
                ChampionId = 157, Group = "ranked-default", PrimaryStyleId = 8000,
                SecondaryStyleId = 8100,
                SelectedPerkIds = new List<int> { 8005, 9111, 9104, 8014, 8139, 8135, 5005, 5008, 5001 }
            };
            var runeJson = LeagueChampionRunePresets.Serialize(new[] { runePreset });
            Require(LeagueChampionRunePresets.Resolve(runeJson, 157, rankedTop).SelectedPerkIds.SequenceEqual(runePreset.SelectedPerkIds) &&
                    LeagueChampionRunePresets.Resolve(runeJson, 157, "aram") == null &&
                    LeagueChampionRunePresets.Parse(new string('x', 7501)).Count == 0 &&
                    LeagueChampionRunePresets.Parse("[{\"ChampionId\":157,\"Group\":\"aram\",\"PrimaryStyleId\":8000,\"SecondaryStyleId\":8100,\"SelectedPerkIds\":[8005]}]").Count == 0,
                "Champion rune preset serialization, ranked fallback or malformed inputs regressed.");

            var restored = AppSettings.ParseLines(new[]
            {
                "LeagueChampionSpellPresetsEnabled=True",
                "LeagueChampionSpellPresets=" + encoded,
                "LeagueChampionRunePresets=" + runeJson,
                "LeagueAutoApplyRecommended=True"
            });
            Require(restored.LeagueChampionSpellPresetsEnabled && !restored.LeagueAutoApplyRecommended &&
                    LeagueChampionSpellPresets.Parse(restored.LeagueChampionSpellPresets).Count == 2 &&
                    LeagueChampionRunePresets.Parse(restored.LeagueChampionRunePresets).Count == 1 &&
                    restored.BuildLines().Any(line => line == "LeagueChampionSpellPresets=" + encoded),
                "Preset settings roundtrip or OP.GG mutual exclusion failed.");
            var cloud = CloudSettingsSnapshot.Capture(restored);
            var fromCloud = AppSettings.ParseLines(Array.Empty<string>());
            cloud.ApplyTo(fromCloud);
            Require(fromCloud.LeagueChampionRunePresets == runeJson &&
                    fromCloud.LeagueChampionSpellPresets == encoded &&
                    fromCloud.LeagueChampionSpellPresetsEnabled && !fromCloud.LeagueAutoApplyRecommended,
                "Cloud settings snapshot must restore both champion preset catalogs and their mutual exclusion.");

            var coordinator = new LeagueChampionSpellPresetCoordinator();
            var now = new DateTime(2026, 10, 25, 0, 0, 0, DateTimeKind.Utc);
            var snapshot = CreateSnapshot(157, "Yasuo");
            snapshot.GameId = 100;
            snapshot.Position = "top";
            snapshot.QueueType = "RANKED_SOLO_5x5";
            var combined = LeagueAutoApplyController.MakePresetPlan(snapshot, fallback, runePreset);
            Require(combined.QueueType == snapshot.QueueType && combined.PresetGroup == rankedTop,
                "Saved champion loadout must preserve the selected ranked queue and group.");
            Require(combined.HasSpells && combined.HasRunes && combined.GetSelectedPerkIds().SequenceEqual(runePreset.SelectedPerkIds),
                "Combined LCU preset lost saved rune selection or summoner spells.");
            Require(LeagueAutoApplyController.MakePresetPlan(snapshot,
                    new LeagueChampionSpellPreset { ChampionId = 157, Group = "aram", Spell1Id = 4, Spell2Id = 14 },
                    null) == null,
                "A different game-mode preset must never be bound to this draft.");
            Require(LeagueAutoApplyController.MakePresetPlan(snapshot, null, runePreset).HasRunes &&
                    !LeagueAutoApplyController.MakePresetPlan(snapshot, null, runePreset).HasSpells,
                "Rune-only preset should apply without a summoner-spell preset.");
            Require(!coordinator.Observe(snapshot, combined, true, now).ShouldExecute,
                "Preset must wait for stable champion context.");
            Require(coordinator.Observe(snapshot, combined, true, now.AddSeconds(2)).ShouldExecute &&
                    !coordinator.Observe(snapshot, combined, true, now.AddSeconds(4)).ShouldExecute,
                "Preset must apply once per stable game/champion/group.");
            snapshot.Position = "jungle";
            Require(!coordinator.Observe(snapshot, combined, true, now.AddSeconds(4)).ShouldExecute &&
                    LeagueAutoApplyController.MakePresetPlan(snapshot, fallback, runePreset) != null,
                "Ranked-default fallback should remain available without reusing the old role plan.");
            snapshot.Position = "top";
            snapshot.GameId = 101;
            Require(!coordinator.Observe(snapshot, combined, true, now.AddSeconds(5)).ShouldExecute &&
                    coordinator.Observe(snapshot, combined, true, now.AddSeconds(7)).ShouldExecute,
                "A new game must restore a previously used champion's preset again.");
            snapshot.Activity = LeagueActivityLevel.InGame;
            Require(!coordinator.Observe(snapshot, combined, true, now.AddSeconds(8)).ShouldExecute,
                "Presets must never apply during InProgress.");
            snapshot.Activity = LeagueActivityLevel.ChampSelect;
            Require(!coordinator.Observe(snapshot, combined, false, now.AddSeconds(9)).ShouldExecute,
                "Disabled presets must not issue writes.");
            Require(LeagueChampionSpellPresets.Parse(
                LeagueChampionSpellPresets.Remove(encoded, 157, rankedTop)).Count == 1,
                "Removing a lane-specific preset unexpectedly deleted other configurations.");
        }

        private static void ValidateSettingsPersistenceContract()
        {
            var defaults = AppSettings.ParseLines(new string[0]);
            Require(!defaults.LeagueAutoApplyRecommended,
                "Gate 4 auto apply must default OFF for existing users.");

            var enabled = AppSettings.ParseLines(new[]
            {
                "GamePath=C:\\Games\\League",
                "LeagueAutoApplyRecommended=True"
            });
            Require(enabled.LeagueAutoApplyRecommended,
                "Gate 4 did not restore the enabled auto apply setting.");
            Require(enabled.BuildLines().Any(line =>
                    string.Equals(line, "LeagueAutoApplyRecommended=True", StringComparison.OrdinalIgnoreCase)),
                "Gate 4 enabled setting was not serialized back to settings.ini.");

            var disabled = AppSettings.ParseLines(new[] { "LeagueAutoApplyRecommended=False" });
            Require(!disabled.LeagueAutoApplyRecommended,
                "Gate 4 explicit disabled setting was not restored.");
            Require(disabled.BuildLines().Any(line =>
                    string.Equals(line, "LeagueAutoApplyRecommended=False", StringComparison.OrdinalIgnoreCase)),
                "Gate 4 disabled setting was not serialized back to settings.ini.");
        }

        private static void ValidateStableExactlyOnceContract()
        {
            var coordinator = new LeagueAutoApplyCoordinator(TimeSpan.FromMilliseconds(1500));
            var t0 = new DateTime(2026, 8, 15, 0, 0, 0, DateTimeKind.Utc);
            var yasuo = CreateSnapshot(157, "疾风剑豪");

            Require(!coordinator.Observe(yasuo, true, t0).ShouldExecute,
                "Gate 4 executed immediately before the context was stable.");
            Require(!coordinator.Observe(yasuo, true, t0.AddSeconds(1)).ShouldExecute,
                "Gate 4 ignored its stability window.");
            var first = coordinator.Observe(yasuo, true, t0.AddSeconds(2));
            Require(first.ShouldExecute && !string.IsNullOrWhiteSpace(first.Fingerprint),
                "Gate 4 did not execute once after a stable context.");
            Require(!coordinator.Observe(yasuo, true, t0.AddSeconds(4)).ShouldExecute,
                "Gate 4 repeated the same stable fingerprint.");
            Require(!coordinator.Observe(yasuo, true, t0.AddSeconds(8)).ShouldExecute,
                "Gate 4 entered a retry storm for an unchanged fingerprint.");

            var kaisa = CreateSnapshot(145, "卡莎");
            Require(!coordinator.Observe(kaisa, true, t0.AddSeconds(9)).ShouldExecute,
                "Champion change must restart stability instead of writing immediately.");
            Require(coordinator.Observe(kaisa, true, t0.AddSeconds(11)).ShouldExecute,
                "A new stable champion fingerprint did not receive exactly one apply opportunity.");

            var changedRecommendation = CreateSnapshot(145, "卡莎");
            changedRecommendation.Recommendation.Rows[0].Recommendation = "治疗术 · 闪现";
            Require(!coordinator.Observe(changedRecommendation, true, t0.AddSeconds(12)).ShouldExecute,
                "Recommendation change must establish a new stable fingerprint first.");
            Require(coordinator.Observe(changedRecommendation, true, t0.AddSeconds(14)).ShouldExecute,
                "Changed recommendation content was not recognized as a new fingerprint.");
            changedRecommendation.GameId = 9876543210L;
            Require(!coordinator.Observe(changedRecommendation, true, t0.AddSeconds(15)).ShouldExecute &&
                    coordinator.Observe(changedRecommendation, true, t0.AddSeconds(17)).ShouldExecute,
                "The same champion and recommendation in a new draft must receive a new apply opportunity.");
        }

        private static void ValidateConfigurableLoadoutDelay()
        {
            var settings = AppSettings.ParseLines(new[] { "LeagueAutoLoadoutDelayMs=5000" });
            Require(settings.LeagueAutoLoadoutDelayMs == 5000 &&
                AppSettings.ParseLines(new[] { "LeagueAutoLoadoutDelayMs=-1" }).LeagueAutoLoadoutDelayMs == 1000 &&
                AppSettings.ParseLines(new[] { "LeagueAutoLoadoutDelayMs=99999" }).LeagueAutoLoadoutDelayMs == 15000 &&
                AppSettings.ParseLines(new string[0]).LeagueAutoLoadoutDelayMs == 1500,
                "Loadout delay must persist with legacy default and bounded limits.");
            var restored = new AppSettings();
            CloudSettingsSnapshot.Capture(settings).ApplyTo(restored);
            Require(restored.LeagueAutoLoadoutDelayMs == 5000, "Loadout delay must survive cloud roundtrip.");
            new CloudSettingsSnapshot().ApplyTo(restored);
            Require(restored.LeagueAutoLoadoutDelayMs == 5000, "Legacy cloud data must not reset a new delay preference.");
            var now = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
            var snapshot = CreateSnapshot(157, "Yasuo");
            var coordinator = new LeagueAutoApplyCoordinator();
            var five = TimeSpan.FromSeconds(5);
            Require(!coordinator.Observe(snapshot, true, now, five).ShouldExecute &&
                !coordinator.Observe(snapshot, true, now.AddSeconds(4), five).ShouldExecute,
                "Custom delay must not be bypassed by the default window.");
            var two = TimeSpan.FromSeconds(2);
            Require(!coordinator.Observe(snapshot, true, now.AddSeconds(5), two).ShouldExecute &&
                coordinator.Observe(snapshot, true, now.AddSeconds(7), two).ShouldExecute &&
                !coordinator.Observe(snapshot, true, now.AddSeconds(20), five).ShouldExecute,
                "Changing delay restarts pending stability but never rearms consumed attempts.");
            snapshot.GameId = 100;
            snapshot.TimerPhase = "FINALIZATION";
            snapshot.LoadoutDeadlineUtcMs = new DateTimeOffset(now.AddSeconds(4)).ToUnixTimeMilliseconds();
            Require(!coordinator.Observe(snapshot, true, now, five).ShouldExecute &&
                coordinator.Observe(snapshot, true, now.AddSeconds(3), five).Reason == "selection-closed",
                "Known deadline must not be overridden by custom delay.");
            var preset = new LeagueChampionSpellPresetCoordinator();
            var plan = new LeagueBuildApplyPlan { ChampionId = snapshot.ChampionId, QueueId = snapshot.QueueId,
                QueueType = snapshot.QueueType, Spell1Id = 4, Spell2Id = 14 };
            Require(preset.Observe(snapshot, plan, true, now, five).Reason == "selection-closed",
                "Preset automation must share the deadline policy.");
            snapshot.LoadoutDeadlineUtcMs = null;
            Require(!preset.Observe(snapshot, plan, true, now, five).ShouldExecute &&
                !preset.Observe(snapshot, plan, true, now.AddSeconds(4), five).ShouldExecute &&
                preset.Observe(snapshot, plan, true, now.AddSeconds(5), five).ShouldExecute,
                "Preset automation must respect the same configurable delay.");
            Require(!preset.Observe(null, null, true, now.AddSeconds(6), five).ShouldExecute &&
                !preset.Observe(snapshot, plan, true, now.AddSeconds(12), five).ShouldExecute,
                "A missing preset observation must not rearm an already attempted draft.");
        }

        private static void ValidateDisableAndPhaseContract()
        {
            var coordinator = new LeagueAutoApplyCoordinator(TimeSpan.FromMilliseconds(1500));
            var t0 = new DateTime(2026, 8, 15, 0, 0, 0, DateTimeKind.Utc);
            var snapshot = CreateSnapshot(157, "疾风剑豪");

            Require(!coordinator.Observe(snapshot, false, t0).ShouldExecute,
                "Gate 4 OFF state produced an auto apply decision.");
            Require(!coordinator.Observe(snapshot, true, t0.AddSeconds(1)).ShouldExecute,
                "Gate 4 should start a fresh stability window after enabling.");
            Require(!coordinator.Observe(snapshot, false, t0.AddSeconds(2)).ShouldExecute,
                "Disabling Gate 4 produced an auto apply decision.");
            Require(!coordinator.Observe(snapshot, true, t0.AddSeconds(3)).ShouldExecute,
                "Re-enabling after a cancelled pending context must stabilize again.");
            Require(coordinator.Observe(snapshot, true, t0.AddSeconds(5)).ShouldExecute,
                "Gate 4 did not recover after a disable/re-enable cycle.");

            var inGame = CreateSnapshot(157, "疾风剑豪");
            inGame.Activity = LeagueActivityLevel.InGame;
            inGame.Phase = "InProgress";
            Require(!coordinator.Observe(inGame, true, t0.AddSeconds(7)).ShouldExecute,
                "Gate 4 must never auto apply in game.");

            var notReady = CreateSnapshot(157, "疾风剑豪");
            notReady.Status = "opgg-unavailable";
            Require(!coordinator.Observe(notReady, true, t0.AddSeconds(9)).ShouldExecute,
                "Gate 4 must not write from an unavailable OP.GG recommendation.");

            Require(LeagueAutoApplyController.PollInterval >= TimeSpan.FromSeconds(2),
                "Gate 4 observer poll interval became more aggressive than the frozen Champ Select plan.");
            Require(LeagueAutoApplyCoordinator.DefaultStabilityWindow >= TimeSpan.FromSeconds(1),
                "Gate 4 stability window became too short for a novice-facing automatic write.");

            var budgets = new PerformanceBudgetProvider();
            Require(!LeagueAutoApplyController.ShouldObserveForBudget(budgets.Current),
                "Gate 4 must not run its own advisor observer while League is idle.");
            budgets.UpdateLeagueActivity(LeagueActivityLevel.Queueing);
            Require(!LeagueAutoApplyController.ShouldObserveForBudget(budgets.Current),
                "Gate 4 must not run its own advisor observer while queueing.");
            budgets.UpdateLeagueActivity(LeagueActivityLevel.ChampSelect);
            Require(LeagueAutoApplyController.ShouldObserveForBudget(budgets.Current),
                "Gate 4 did not activate its observer in the global Champ Select budget.");
            budgets.UpdateLeagueActivity(LeagueActivityLevel.InGame);
            Require(!LeagueAutoApplyController.ShouldObserveForBudget(budgets.Current),
                "Gate 4 must stop its own advisor observer in game.");
        }

        private static void ValidateSharedPayloadCache()
        {
            var inner = new CountingOpggApi();
            using (var cache = new CachingOpggBuildApi(inner, false, TimeSpan.FromMinutes(10)))
            {
                var first = cache.TryGetBytesAsync("/same", CancellationToken.None).GetAwaiter().GetResult();
                var second = cache.TryGetBytesAsync("/same", CancellationToken.None).GetAwaiter().GetResult();
                Require(first != null && second != null,
                    "Gate 4 shared OP.GG cache lost a successful payload.");
                Require(inner.RequestCount == 1,
                    "Advisor + auto apply would duplicate the same OP.GG build request.");
                Require(cache.CachedEntryCount == 1,
                    "Gate 4 shared OP.GG cache did not retain the first build payload.");

                cache.TryGetBytesAsync("/different", CancellationToken.None).GetAwaiter().GetResult();
                Require(inner.RequestCount == 2,
                    "Gate 4 shared OP.GG cache incorrectly reused a payload across paths.");
                Require(cache.CachedEntryCount == 2,
                    "Gate 4 shared OP.GG cache did not track distinct build paths.");
            }
        }

        private static void ValidateResultTruthfulness()
        {
            var fullBuild = new LeagueBuildApplyResult
            {
                Status = "success",
                RunesApplied = true,
                SpellsApplied = true
            };
            var fullItems = new LeagueItemSetWriteResult { Status = "success" };
            Require(LeagueAutoApplyAttemptResult.Aggregate(true, fullBuild, true, fullItems).Status == "success",
                "Gate 4 lost full-success aggregation.");

            var partialBuild = new LeagueBuildApplyResult
            {
                Status = "partial",
                RunesApplied = true,
                SpellsApplied = false
            };
            Require(LeagueAutoApplyAttemptResult.Aggregate(true, partialBuild, true, fullItems).Status == "partial",
                "Gate 4 falsely upgraded partial runes/spells to full success.");

            var failedBuild = new LeagueBuildApplyResult { Status = "failed" };
            var failedItems = new LeagueItemSetWriteResult { Status = "failed" };
            Require(LeagueAutoApplyAttemptResult.Aggregate(true, failedBuild, true, failedItems).Status == "failed",
                "Gate 4 failed result was not preserved.");

            Require(LeagueAutoApplyAttemptResult.Aggregate(false, null, true, fullItems).Status == "success",
                "Gate 4 must allow a valid item-set-only recommendation to report success.");
        }

        private static void ValidateStatusObserverIsolation()
        {
            var delivered = 0;
            EventHandler<LeagueAutoApplyStatusChangedEventArgs> handlers = delegate
            {
                throw new InvalidOperationException("intentional auto-apply status observer failure");
            };
            handlers += delegate(object sender, LeagueAutoApplyStatusChangedEventArgs args)
            {
                delivered++;
                Require(args != null && args.Status == "applying" && args.Fingerprint == "stable-fingerprint",
                    "Gate 4 status dispatcher changed the status payload after an earlier observer failed.");
            };

            var failures = LeagueAutoApplyStatusDispatcher.DispatchSafely(
                new object(),
                handlers,
                "applying",
                "stable-fingerprint");

            Require(failures == 1,
                "Gate 4 status dispatcher did not isolate exactly one throwing observer.");
            Require(delivered == 1,
                "A throwing Gate 4 status observer blocked a later observer from receiving status.");
            Require(LeagueAutoApplyStatusDispatcher.DispatchSafely(null, null, "waiting", null) == 0,
                "Gate 4 status dispatcher changed the no-subscriber contract.");
        }

        private static void ValidateUiTextDefaults()
        {
            foreach (var key in LeagueAutoApplyUiTextKeys.AllKeys)
            {
                string value;
                Require(LeagueAutoApplyUiTextKeys.TryGetDefault(key, out value) && !string.IsNullOrWhiteSpace(value),
                    "Gate 4 UI text key has no runtime default: " + key);
            }
        }

        private static LeagueBuildAdvisorSnapshot CreateSnapshot(int championId, string championName)
        {
            var recommendation = new LeagueBuildRecommendation();
            recommendation.Rows.Add(new LeagueBuildAdvisorRow
            {
                Category = "summoner-spells",
                Recommendation = "引燃 · 闪现"
            });
            recommendation.Rows.Add(new LeagueBuildAdvisorRow
            {
                Category = "runes",
                Recommendation = "致命节奏 · 凯旋"
            });
            recommendation.Rows.Add(new LeagueBuildAdvisorRow
            {
                Category = "core-items",
                Recommendation = "破败王者之刃 · 无尽之刃"
            });

            return new LeagueBuildAdvisorSnapshot
            {
                Connected = true,
                Phase = "ChampSelect",
                Activity = LeagueActivityLevel.ChampSelect,
                BudgetName = "champ-select",
                QueueId = 420,
                ChampionId = championId,
                ChampionName = championName,
                Mode = "ranked",
                Position = "mid",
                Source = "OP.GG Global",
                Version = "16.16",
                Status = "ready",
                Recommendation = recommendation
            };
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class CountingOpggApi : IOpggBuildApi
        {
            public int RequestCount { get; private set; }

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RequestCount++;
                return Task.FromResult(Encoding.UTF8.GetBytes(path ?? string.Empty));
            }
        }
    }
}
