using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FACM.League;

namespace FACM.Mayhem
{
    internal static class MayhemSourceSmokeTest
    {
        public static int Run()
        {
            try
            {
                LeaguePublicDataTransport.ValidateForSmokeTest();
                MayhemImageCache.ValidateForSmokeTest();
                MayhemThumbnailProjection.ValidateForSmokeTest();
                MayhemCardRenderer.ValidateImageOwnershipForSmokeTest();
                MayhemLookupForm.ValidateQueryLifetimeForSmokeTest();
                RiotDataDragonService.ValidateMetadataCacheForSmokeTestAsync().GetAwaiter().GetResult();
                RiotGameDataService.ValidateItemFallbackForSmokeTest();
                OpggAramBaseBalanceService.ValidateCacheForSmokeTestAsync().GetAwaiter().GetResult();
                OpggAramBaseBalanceService.ValidateSourceSelectionForSmokeTestAsync().GetAwaiter().GetResult();
                MayhemRankingSourceService.ValidateForSmokeTest();
                OpggMayhemService.ValidateChampionRankingForSmokeTest();
                OpggMayhemService.ValidateChampionCacheForSmokeTest();
                OpggMayhemService.ValidateSharedRankingPagesForSmokeTest();
                MayhemRankedAugmentService.ValidatePartialAugmentFallbackForSmokeTest();
                ValidateRankingHomeFixture();
                ValidateRichAugmentFixture();
                ValidateAugmentIntegrityFixture();
                ValidateAugmentCoverageFixture();
                ValidateBuildDetailsFixture();
                ValidatePublicCompanionFallbackFixture();
                ValidateLocalizedProjectionFixture();
                MayhemDecisionLocalizationService.ValidateMetadataCacheForSmokeTest();

                var noLeagueClient = new NoLeagueClientApi();
                using (var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(35)))
                {
                    var sourcesTask = OpggMayhemService.ProbeRankingSourcesAsync(cancellation.Token);
                    var result = OpggMayhemService.QueryAsync("yasuo", cancellation.Token).GetAwaiter().GetResult();
                    var sources = sourcesTask.GetAwaiter().GetResult();
                    var official = TencentMayhemPatchService.FetchLatestAsync(cancellation.Token)
                        .GetAwaiter().GetResult();
                    var officialPatch = official == null ? null : official.Patch;
                    var complete = 0;
                    var current = 0;
                    foreach (var source in sources)
                    {
                        var valid = MayhemRankingSourceService.IsComplete(source);
                        var samePatch = valid && MayhemRankingSourceService.SamePatch(source.Patch, officialPatch);
                        if (valid) complete++;
                        if (samePatch) current++;
                        Console.WriteLine("Mayhem ranking source: name=" + source.Source +
                            "; patch=" + (source.Patch ?? "unknown") +
                            "; rows=" + (source.TopTen == null ? 0 : source.TopTen.Count) +
                            "; complete=" + valid +
                            "; official_patch_match=" + (officialPatch == null ? "unknown" : samePatch.ToString()));
                    }
                    var selected = MayhemRankingSourceService.Select(sources.ToArray());
                    Console.WriteLine("Mayhem ranking redundancy: complete=" + complete +
                        "/" + sources.Count + "; official_patch=" + (officialPatch ?? "unknown") +
                        "; current_patch=" + current +
                        "; selected=" + (selected == null ? "none" : selected.Source));
                    if (complete < 2 || (officialPatch != null && current < 2))
                        Console.WriteLine("Mayhem ranking redundancy degraded; check individual sources above.");
                    if (result == null) throw new InvalidOperationException("Mayhem query returned null.");
                    if (!string.IsNullOrWhiteSpace(result.ErrorMessage)) throw new InvalidOperationException(result.ErrorMessage);
                    if (string.IsNullOrWhiteSpace(result.ChampionName)) throw new InvalidOperationException("Champion name is missing.");
                    if (string.IsNullOrWhiteSpace(result.Patch)) throw new InvalidOperationException("Patch is missing.");
                    if (string.IsNullOrWhiteSpace(result.Tier)) throw new InvalidOperationException("Tier is missing.");
                    if (!result.WinRate.HasValue) throw new InvalidOperationException("Win rate is missing.");
                    if (!result.Rank.HasValue) throw new InvalidOperationException("Rank is missing.");
                    if (string.IsNullOrWhiteSpace(result.SkillOrder) || result.SkillOrder.IndexOf("Q", StringComparison.OrdinalIgnoreCase) < 0)
                        throw new InvalidOperationException("Skill order is missing.");
                    if (result.CoreItems == null || result.CoreItems.Count < 3)
                        throw new InvalidOperationException("Core items are incomplete.");
                    if (result.TopTen == null || result.TopTen.Count < 10)
                        throw new InvalidOperationException("Top-ten ranking is incomplete.");

                    for (var attempt = 0; attempt < 3; attempt++)
                    {
                        RiotGameDataService.EnrichAsync(result, noLeagueClient, cancellation.Token).GetAwaiter().GetResult();
                        var skillsReady = result.SkillIconUrls != null &&
                                          result.SkillIconUrls.Count >= 4 &&
                                          new[] { "Q", "W", "E", "R" }.All(key =>
                                              result.SkillIconUrls.ContainsKey(key) &&
                                              !string.IsNullOrWhiteSpace(result.SkillIconUrls[key]));
                        if (skillsReady) break;
                        if (attempt < 2) Thread.Sleep(450);
                    }

                    var baseProbe = new MayhemChampionResult
                    {
                        ChampionName = "萨勒芬妮",
                        ChampionSlug = "seraphine",
                        Patch = result.Patch,
                        BalanceSummary = "Mayhem probe"
                    };
                    OpggAramBaseBalanceService.EnrichAsync(baseProbe, cancellation.Token).GetAwaiter().GetResult();
                    if (string.IsNullOrWhiteSpace(baseProbe.BaseBalanceStatus) ||
                        string.Equals(baseProbe.BaseBalanceStatus, "unavailable", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException(
                            "Live Seraphine base ARAM balance source is unavailable or no longer parseable. " +
                            "status=" + (baseProbe.BaseBalanceStatus ?? "<null>") +
                            "; error=" + (baseProbe.BaseBalanceErrorClass ?? "<null>"));
                    if (!string.Equals(baseProbe.BaseBalanceStatus, "syncing", StringComparison.OrdinalIgnoreCase) && !baseProbe.BaseBalanceComplete)
                        throw new InvalidOperationException(
                            "Live Seraphine base ARAM balance source returned a non-complete state. " +
                            "status=" + baseProbe.BaseBalanceStatus +
                            "; error=" + (baseProbe.BaseBalanceErrorClass ?? "<null>"));
                    if (string.IsNullOrWhiteSpace(baseProbe.BaseBalanceSummary) ||
                        baseProbe.BalanceSummary.IndexOf("基础 ARAM", StringComparison.OrdinalIgnoreCase) < 0)
                        throw new InvalidOperationException("Base ARAM balance was not composed into the card summary.");

                    MayhemRankedAugmentService.EnrichAsync(result, cancellation.Token).GetAwaiter().GetResult();

                    if (string.IsNullOrWhiteSpace(result.ChampionIconUrl))
                        throw new InvalidOperationException("Champion image URL is missing.");
                    if (result.SkillIconUrls == null ||
                        result.SkillIconUrls.Count < 4 ||
                        !new[] { "Q", "W", "E", "R" }.All(key =>
                            result.SkillIconUrls.ContainsKey(key) &&
                            !string.IsNullOrWhiteSpace(result.SkillIconUrls[key])))
                        throw new InvalidOperationException("Skill image URLs are incomplete after retries.");
                    if (result.TopTen.Count(item => !string.IsNullOrWhiteSpace(item.IconUrl)) < 8)
                        throw new InvalidOperationException("Top-ten champion image URLs are incomplete.");
                    if (result.Augments == null || result.Augments.Count < 5 || result.Augments.Any(string.IsNullOrWhiteSpace))
                        throw new InvalidOperationException("Ranked augment names are incomplete.");
                    if (result.AugmentRows == null || result.AugmentRows.Count < 5)
                        throw new InvalidOperationException("Rich ranked augment rows are incomplete.");

                    var fullStats = result.AugmentRows.Count(row => row != null && row.WinRate.HasValue && row.PickRate.HasValue);
                    if (fullStats >= 3 && (result.AugmentRoutes == null || result.AugmentRoutes.Count != 3))
                        throw new InvalidOperationException("Augment decision routes are incomplete despite full statistics.");
                    ValidateDecisionRouteEvidence(result);
                    if (result.AugmentRoutes != null &&
                        result.AugmentRoutes.Select(route => route.AugmentName).Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase).Count() != result.AugmentRoutes.Count)
                        throw new InvalidOperationException("Augment decision routes must not repeat the same augment.");

                    if (result.AugmentIconUrls == null || result.AugmentIconUrls.Count < 5 || result.AugmentIconUrls.Any(string.IsNullOrWhiteSpace))
                        throw new InvalidOperationException("Ranked augment image URLs are incomplete.");

                    var liveStrength = MayhemCardRenderer.BuildStrengthTextForSmokeTest(result);
                    if (string.IsNullOrWhiteSpace(liveStrength) || liveStrength.IndexOf("#", StringComparison.Ordinal) < 0)
                        throw new InvalidOperationException("Decision-card strength projection is incomplete.");
                    var liveCore = MayhemCardRenderer.BuildCorePathTextForSmokeTest(result);
                    if (string.IsNullOrWhiteSpace(liveCore) || string.Equals(liveCore, MayhemUiCopy.NoCoreBuild, StringComparison.Ordinal))
                        throw new InvalidOperationException("Decision-card core-build projection is incomplete.");

                    using (var image = MayhemCardRenderer.RenderForSmokeTest(result))
                    {
                        if (image.Width != MayhemCardRenderer.CardWidth || image.Height < 650 || image.Height > 1750)
                            throw new InvalidOperationException(
                                "Mayhem compact image card dimensions are invalid: " + image.Width + "x" + image.Height + ".");
                        using (var stream = new MemoryStream())
                        {
                            image.Save(stream, ImageFormat.Png);
                            if (stream.Length < 20000)
                                throw new InvalidOperationException("Mayhem image card PNG is unexpectedly empty.");
                        }
                    }
                }
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                return 5;
            }
        }

        private static void ValidateRankingHomeFixture()
        {
            var html = "<section><h2>TOP 10 Top Ranked Champions Patch 26.20</h2>";
            for (var index = 1; index <= 10; index++)
            {
                html += "<a href='/build/champion" + index + "/'>" + index +
                    " Champion " + index + " S+ ▲1 " + (52 + index) + ".25%</a>";
            }
            html += "</section><h2>Highest Win Rate Augments</h2>";
            var top = OpggMayhemService.ParseTopTenForSmokeTest(html);
            if (top.Count != 10 || top[0].Rank != 1 || top[9].Rank != 10 ||
                top[9].Tier != "S+" || !top[0].WinRate.HasValue)
                throw new InvalidOperationException("Tier-bearing homepage top ten was not parsed.");
        }

        private static void ValidateRichAugmentFixture()
        {
            const string html = "<script>{\"augments\":[" +
                "{\"id\":\"1001\",\"rank\":1,\"name\":\"测试棱彩\",\"rarity\":\"prismatic\",\"performance\":0.6123,\"popular\":0.2234,\"games\":12345,\"description\":\"造成额外伤害\",\"largeIcon\":\"https://raw.communitydragon.org/latest/game/assets/test.png\"}," +
                "{\"id\":\"1002\",\"rank\":2,\"name\":\"测试黄金\",\"rarity\":\"gold\",\"performance\":57.2,\"popular\":19.8,\"sampleCount\":8888,\"description\":\"获得额外属性\",\"smallIcon\":\"https://raw.communitydragon.org/latest/game/assets/test2.png\"}," +
                "{\"id\":\"1003\",\"rank\":3,\"name\":\"测试白银\",\"rarity\":\"silver\",\"performance\":0.544,\"popular\":0.31,\"totalGames\":6000,\"description\":\"提高容错\",\"icon\":\"https://raw.communitydragon.org/latest/game/assets/test3.png\"}]} </script>";
            var rows = MayhemRankedAugmentService.ParseOpggRowsForSmokeTest(html);
            if (rows.Count != 3) throw new InvalidOperationException("Rich augment fixture did not parse three rows.");
            if (rows[0].Rarity != "棱彩" || !rows[0].WinRate.HasValue || Math.Abs(rows[0].WinRate.Value - 61.23) > 0.01)
                throw new InvalidOperationException("Rich augment rarity or percentage normalization failed.");
            if (string.IsNullOrWhiteSpace(rows[0].IconUrl) || string.IsNullOrWhiteSpace(rows[1].IconUrl) || rows[1].Games != 8888 || rows[2].Games != 6000)
                throw new InvalidOperationException("Rich augment OP.GG icon or sample aliases failed.");
            var result = new MayhemChampionResult
            {
                Tier = "S+",
                Rank = 6,
                WinRate = 55.83
            };
            if (MayhemRankedAugmentService.ApplyFromHtmlForSmokeTest(result, html) != 3)
                throw new InvalidOperationException("Rich augment fixture was not applied.");
            if (result.AugmentRoutes.Count != 3 || result.Augments[0] != "测试棱彩")
                throw new InvalidOperationException("Rich augment decision routes or names are invalid.");
            if (result.AugmentRoutes.Select(route => route.AugmentName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3)
                throw new InvalidOperationException("Rich augment fixture routes are not distinct.");

            var primary = MayhemCardRenderer.BuildPrimaryAugmentTextForSmokeTest(result);
            if (primary.IndexOf("测试棱彩", StringComparison.Ordinal) < 0 || primary.IndexOf("61.23%", StringComparison.Ordinal) < 0)
                throw new InvalidOperationException("Decision-card primary augment projection lost the top statistical augment.");
            var strength = MayhemCardRenderer.BuildStrengthTextForSmokeTest(result);
            if (strength.IndexOf("S+", StringComparison.Ordinal) < 0 || strength.IndexOf("#6", StringComparison.Ordinal) < 0 || strength.IndexOf("55.83%", StringComparison.Ordinal) < 0)
                throw new InvalidOperationException("Decision-card strength projection lost source-backed tier/rank/winrate.");
        }

        private static void ValidateDecisionRouteEvidence(MayhemChampionResult result)
        {
            var rows = result.AugmentRows;
            var routes = result.AugmentRoutes;
            if (routes == null) throw new InvalidOperationException("Decision routes are missing.");
            if (rows.Any(row => row != null && (row.WinRate.HasValue || row.PickRate.HasValue)) && routes.Count == 0)
                throw new InvalidOperationException("Available statistical evidence produced no decision route.");
            foreach (var route in routes)
            {
                var row = rows.FirstOrDefault(candidate => candidate != null && candidate.Name == route.AugmentName);
                if (row == null ||
                    (route.Title == MayhemUiCopy.StableRoute && (!row.WinRate.HasValue || !row.PickRate.HasValue)) ||
                    (route.Title == MayhemUiCopy.HighWinRoute && !row.WinRate.HasValue) ||
                    (route.Title == MayhemUiCopy.PopularRoute && !row.PickRate.HasValue))
                    throw new InvalidOperationException("Decision route lacks the claimed statistical evidence.");
            }
        }

        private static void ValidateAugmentIntegrityFixture()
        {
            const string one = "{\"id\":\"1\",\"name\":\"One\",\"rarity\":\"gold\",\"winRate\":\"0.25%\",\"pickRate\":\"100%\",\"icon\":\"https://example.invalid/aram-augment/one.png\"}";
            const string two = "{\"id\":\"2\",\"name\":\"Two\",\"rarity\":\"silver\",\"winRate\":\"101%\",\"pickRate\":\"NaN\",\"rank\":4,\"games\":-3,\"icon\":\"https://example.invalid/aram-augment/two.png\"}";
            const string three = "{\"id\":\"3\",\"name\":\"Three\",\"rarity\":\"gold\",\"winRate\":0.55,\"icon\":\"https://example.invalid/aram-augment/three.png\"}";
            var html = "{\"data\":[" + string.Join(",", Enumerable.Repeat(one, 8)) +
                "],\"augments\":[" + one + "," + two + "," + three + "]}";
            var rows = MayhemRankedAugmentService.ParseOpggRowsForSmokeTest(html);
            if (rows.Count != 3 || rows[0].WinRate != 0.25 || rows[0].PickRate != 100 ||
                rows[1].WinRate.HasValue || rows[1].PickRate.HasValue || rows[1].Rank != 0 ||
                rows[1].Games.HasValue || !rows[2].WinRate.HasValue ||
                Math.Abs(rows[2].WinRate.Value - 55d) > 0.000001d)
                throw new InvalidOperationException("Augment percentage, duplicate scoring or invalid-stat boundary failed.");
            var onlyWin = new MayhemChampionResult();
            MayhemRankedAugmentService.ApplyFromHtmlForSmokeTest(onlyWin, "{\"augments\":[" + three + "]}");
            ValidateDecisionRouteEvidence(onlyWin);
            if (onlyWin.AugmentRoutes.Count != 1 || onlyWin.AugmentRoutes[0].Title != MayhemUiCopy.HighWinRoute)
                throw new InvalidOperationException("Win-only evidence produced an unsupported popularity or stable route.");
            var nested = MayhemRankedAugmentService.ParseOpggRowsForSmokeTest(
                "{\"data\":[{\"augments\":[" + one + "," + three + "]}]}");
            if (nested.Count != 2) throw new InvalidOperationException("Nested named augment data was skipped.");
        }

        private static void ValidateAugmentCoverageFixture()
        {
            var rows = Enumerable.Range(1, 26).Select(index =>
                "{\"id\":\"" + index + "\",\"rank\":" + index +
                ",\"name\":\"Augment " + index + "\",\"rarity\":\"" +
                (index <= 20 ? "gold" : index <= 23 ? "silver" : "prismatic") +
                "\",\"winRate\":0.55,\"pickRate\":0.005,\"icon\":\"https://example.invalid/aram-augment/" +
                index + ".png\"}").ToArray();
            var unrelated = Enumerable.Range(1, 100).Select(index =>
                "{\"name\":\"Item " + index + "\",\"icon\":\"https://example.invalid/items/" + index + ".png\"}");
            var html = "<script>{\"data\":[" + string.Join(",", unrelated) +
                "],\"augments\":[" + string.Join(",", rows) + "]}</script>";
            var result = new MayhemChampionResult();
            MayhemRankedAugmentService.ApplyFromHtmlForSmokeTest(result, html);
            if (result.AugmentRows.Count != 26 ||
                result.AugmentRows.Count(row => row.RarityKind == "silver") != 3 ||
                result.AugmentRows.Count(row => row.RarityKind == "prism") != 3 ||
                result.AugmentRows.Last().Rank != 26 || result.Augments.Count != 5 ||
                Math.Abs(result.AugmentRows.Last().PickRate.GetValueOrDefault() - 0.5) > 0.001)
                throw new InvalidOperationException("The retained ranking lost late rarity rows or percentage precision.");
            MayhemAutomaticGuideService.Sanitize(result);
            if (result.AugmentRows.Count != 26)
                throw new InvalidOperationException("Automatic guide sanitized away valid rarity coverage.");
            var catalog = new MayhemChampionResult();
            MayhemRankedAugmentService.ApplyFromHtmlForSmokeTest(catalog,
                "<img src='https://example.invalid/aram-augment/test.png' alt='Catalog only'>");
            if (catalog.AugmentRows.Count != 1 || catalog.AugmentRows[0].Rank != 0 ||
                catalog.AugmentRows[0].WinRate.HasValue || catalog.AugmentRoutes.Count != 0)
                throw new InvalidOperationException("An unranked rendered catalog must not invent statistical ranks.");
        }

        private static void ValidateBuildDetailsFixture()
        {
            const string html =
                "core_items_0" +
                "<img src=\"https://opgg-static.akamaized.net/item/3072.png\" alt=\"Bloodthirster\">" +
                "<img src=\"https://opgg-static.akamaized.net/item/3031.png\" alt=\"Infinity Edge\">" +
                "<img src=\"https://opgg-static.akamaized.net/item/3006.png\" alt=\"Berserker Greaves\">" +
                "core_items_1" +
                "<img src=\"https://opgg-static.akamaized.net/item/6673.png\" alt=\"Immortal Shieldbow\">" +
                "<img src=\"https://opgg-static.akamaized.net/item/3031.png\" alt=\"Infinity Edge\">" +
                "<img src=\"https://opgg-static.akamaized.net/item/3072.png\" alt=\"Bloodthirster\">" +
                "starter_items_0" +
                "<img src=\"https://opgg-static.akamaized.net/item/1055.png\" alt=\"Doran Blade\">" +
                "<img src=\"https://opgg-static.akamaized.net/item/2003.png\" alt=\"Health Potion\">" +
                "boots_0" +
                "<img src=\"https://opgg-static.akamaized.net/item/3006.png\" alt=\"Berserker Greaves\">" +
                "SummonerSpells Table" +
                "<img src=\"https://opgg-static.akamaized.net/images/lol/spell/SummonerFlash.png\" alt=\"Flash\">" +
                "<img src=\"https://opgg-static.akamaized.net/images/lol/spell/SummonerSnowball.png\" alt=\"Mark\">" +
                "SkillOrder Table" +
                "<img alt=\"Steel Tempest\" src=\"https://opgg-static.akamaized.net/images/lol/spell/YasuoQ.png\"><strong>Q</strong>" +
                "<img alt=\"Sweeping Blade\" src=\"https://opgg-static.akamaized.net/images/lol/spell/YasuoE.png\"><strong>E</strong>" +
                "<img alt=\"Wind Wall\" src=\"https://opgg-static.akamaized.net/images/lol/spell/YasuoW.png\"><strong>W</strong>";

            var result = new MayhemChampionResult { SkillOrder = "Q > E > W" };
            MayhemBuildDetailsService.ApplyHtmlForSmokeTest(result, html);
            if (result.CoreBuilds == null || result.CoreBuilds.Count != 2 || result.CoreBuilds.Any(build => build.Items.Count < 3))
                throw new InvalidOperationException("Compact build fixture did not parse two core paths.");
            if (result.StarterItems.Count < 2 || result.BootItems.Count != 1 || result.SummonerSpells.Count != 2)
                throw new InvalidOperationException("Compact build fixture starter/boots/summoner projection is incomplete.");
            if (result.SkillPriority.Count != 3 || string.Join(string.Empty, result.SkillPriority.Select(skill => skill.Key)) != "QEW")
                throw new InvalidOperationException("Compact build fixture skill priority is incomplete.");

            var partial = new MayhemChampionResult
            {
                CoreItems = new List<string> { "A", "B", "C" },
                SkillOrder = "Q > E > W",
                SkillPriority = new List<MayhemSkillPriority> { new MayhemSkillPriority { Key = "Q" } }
            };
            MayhemBuildDetailsService.ApplyHtmlForSmokeTest(partial,
                "core_items_0<img src='https://example.invalid/item/1.png' alt='Only one'>" +
                "starter_items_0<img src='https://example.invalid/item/2.png' alt='Starter'>" +
                "boots_0<img src='https://example.invalid/item/3.png' alt='Boot'>");
            if (partial.CoreItems.Count != 3 || partial.CoreItems[0] != "A" ||
                partial.SkillPriority.Select(item => item.Key).Distinct().Count() != 3 ||
                MayhemBuildDetailsService.HasDetailedBuild(partial))
                throw new InvalidOperationException("Partial build displaced complete core or blocked recovery.");
            var isolated = new MayhemChampionResult();
            MayhemBuildDetailsService.ApplyHtmlForSmokeTest(isolated,
                "core_items_0<img src='https://example.invalid/item/1.png' alt='Only one'>" +
                "starter_items_0<img src='https://example.invalid/item/2.png' alt='Starter'>" +
                "boots_0<img src='https://example.invalid/item/3.png' alt='Boot'>");
            if (MayhemBuildDetailsService.HasUsableCoreBuild(isolated))
                throw new InvalidOperationException("Cross-section equipment was counted as a complete core build.");

            var ordered = new MayhemChampionResult();
            MayhemBuildDetailsService.ApplyHtmlForSmokeTest(ordered,
                "core_items_0<img alt='First' src='https://example.invalid/item/1.png'>" +
                "<img src='https://example.invalid/item/2.png' alt='Second'>" +
                "<img alt='Third' src='https://example.invalid/item/3.png'>");
            if (string.Join(",", ordered.CoreItems) != "First,Second,Third")
                throw new InvalidOperationException("Mixed image attribute order changed source build order.");
            var alreadyUsable = new MayhemChampionResult
            {
                CoreItems = new List<string> { "A", "B", "C" },
                CoreBuilds = new List<MayhemBuildPath> { new MayhemBuildPath {
                    Rank = 1, Items = new List<MayhemBuildItem> { new MayhemBuildItem { Name = "Partial" } } } },
                StarterItems = new List<MayhemBuildItem> { new MayhemBuildItem { Name = "Starter" } },
                BootItems = new List<MayhemBuildItem> { new MayhemBuildItem { Name = "Boot" } },
                SkillOrder = "Q > E > W"
            };
            MayhemBuildDetailsService.ApplyHtmlForSmokeTest(alreadyUsable, string.Empty);
            if (alreadyUsable.CoreBuilds[0].Items.Count != 3 ||
                MayhemBuildDetailsService.NeedsAramMayhemFallback(alreadyUsable))
                throw new InvalidOperationException("Usable legacy core failed projection or triggered a source unable to fill missing fields.");

            var coreText = MayhemCardRenderer.BuildCorePathTextForSmokeTest(result);
            if (coreText.IndexOf("Bloodthirster", StringComparison.OrdinalIgnoreCase) < 0 || coreText.IndexOf("Infinity Edge", StringComparison.OrdinalIgnoreCase) < 0)
                throw new InvalidOperationException("Decision-card core path must remain readable even when item images are unavailable.");

            using (var image = MayhemCardRenderer.RenderForSmokeTest(result))
            {
                if (image.Width != MayhemCardRenderer.CardWidth || image.Height < 650 || image.Height > 1750)
                    throw new InvalidOperationException("Decision-card build fixture rendered invalid dimensions.");
            }
        }

        private static void ValidatePublicCompanionFallbackFixture()
        {
            const string html =
                "<h1>Vladimir ARAM Mayhem Build</h1><p>Patch: 26.20</p>" +
                "<h2>Best Augments for Vladimir</h2><h3>Prismatic Augments</h3>" +
                "<a href='/augments/eureka/'>Eureka S · #1 Overall S · #4 Appearance rate: 12.71% Win rate: 58.25%</a>" +
                "<a href='/augments/goliath/'>Goliath S · #2 Overall S · #10 Appearance rate: 6.56% Win rate: 57.46%</a>" +
                "<h3>Gold Augments</h3>" +
                "<a href='/augments/recursion/'>Recursion S · #1 Overall S · #2 Appearance rate: 14.81% Win rate: 61.19%</a>" +
                "<a href='/augments/tank-engine/'>Tank Engine S · #2 Overall S · #3 Appearance rate: 14.07% Win rate: 60.08%</a>" +
                "<h3>Silver Augments</h3>" +
                "<a href='/augments/adapt/'>ADAPt S · #1 Overall S · #7 Appearance rate: 11.67% Win rate: 55.85%</a>" +
                "<a href='/augments/escape-plan/'>Escape Plan S · #2 Overall S · #20 Appearance rate: 4.67% Win rate: 57.75%</a>" +
                "<h2>Augment Combos</h2><h2>Skill Priority</h2>Q>E>W" +
                "<h2>Starting Items</h2><a href='/items/amplifying-tome/'>Amplifying Tome</a>" +
                "<a href='/items/guardians-orb/'>Guardian's Orb</a>" +
                "<h2>Boots</h2><a href='/items/sorcerers-shoes/'>Sorcerer's Shoes</a>" +
                "<h2>Core Builds</h2>" +
                "<a href='/items/heartsteel/'>Heartsteel</a>›" +
                "<a href='/items/riftmaker/'>Riftmaker</a>›" +
                "<a href='/items/spirit-visage/'>Spirit Visage</a>" +
                "<span>Pick Rate 5.95% Win Rate 45.52%</span><h2>Other completed items</h2>";
            var result = new MayhemChampionResult
            {
                ChampionSlug = "vladimir", SelectedRankingPatch = "26.20"
            };
            var rows = MayhemRankedAugmentService.ParseAramMayhemForSmokeTest(result, html);
            if (rows.Count < 5 || rows[0].Name != "Eureka" || rows[0].RarityKind != "prism" ||
                Math.Abs((rows[0].WinRate ?? 0) - 58.25) > 0.01 ||
                Math.Abs((rows[0].PickRate ?? 0) - 12.71) > 0.01 ||
                result.AugmentRoutes.Count < 2)
                throw new InvalidOperationException("Current-patch public augment fallback is incomplete.");
            var fields = MayhemBuildDetailsService.ApplyAramMayhemFallback(result, html);
            if (fields < 3 || result.CoreBuilds.Count != 1 ||
                result.CoreBuilds[0].Items.Count != 3 ||
                result.StarterItems.Count != 2 || result.BootItems.Count != 1 ||
                result.SkillOrder != "Q > E > W")
                throw new InvalidOperationException("Current-patch public build fallback is incomplete.");

            var stale = new MayhemChampionResult { SelectedRankingPatch = "26.21" };
            if (MayhemRankedAugmentService.ParseAramMayhemForSmokeTest(stale, html).Count != 0 ||
                MayhemBuildDetailsService.ApplyAramMayhemFallback(stale, html) != 0)
                throw new InvalidOperationException("Old-patch companion data was accepted as current.");
            var richer = new MayhemChampionResult { SelectedRankingPatch = "26.20" };
            MayhemRankedAugmentService.ParseAramMayhemForSmokeTest(richer, html);
            if (richer.AugmentRows.Count < 5)
                throw new InvalidOperationException("OP.GG blocked fallback did not fill ranked augments.");
        }

        private static void ValidateLocalizedProjectionFixture()
        {
            var result = new MayhemChampionResult
            {
                ChampionName = "亚索",
                ChampionSlug = "yasuo",
                CoreBuilds = new List<MayhemBuildPath>
                {
                    new MayhemBuildPath
                    {
                        Rank = 1,
                        Items = new List<MayhemBuildItem>
                        {
                            new MayhemBuildItem { Id = "3031", Name = "Infinity Edge", IconUrl = "https://opgg-static.akamaized.net/item/3031.png" }
                        }
                    }
                },
                StarterItems = new List<MayhemBuildItem>
                {
                    new MayhemBuildItem { Id = "3031", Name = "Infinity Edge", IconUrl = "https://opgg-static.akamaized.net/item/3031.png" }
                },
                SummonerSpells = new List<MayhemBuildItem>
                {
                    new MayhemBuildItem { Name = "Flash", IconUrl = "https://opgg-static.akamaized.net/images/lol/spell/SummonerFlash.png" }
                },
                SkillPriority = new List<MayhemSkillPriority>
                {
                    new MayhemSkillPriority { Key = "Q", Name = "Steel Tempest", IconUrl = "https://opgg-static.akamaized.net/images/lol/spell/YasuoQ.png" }
                },
                AugmentRows = new List<MayhemAugmentRow>
                {
                    new MayhemAugmentRow
                    {
                        Id = "195",
                        Rank = 1,
                        Name = "Draw Your Sword",
                        Slug = "draw-your-sword",
                        WinRate = 63.38,
                        IconUrl = "https://opgg-static.akamaized.net/augment/draw-your-sword.png"
                    }
                },
                AugmentRoutes = new List<MayhemDecisionRoute>
                {
                    new MayhemDecisionRoute { Title = MayhemUiCopy.StableRoute, AugmentName = "Draw Your Sword" }
                }
            };

            const string itemsJson = "[{\"id\":3031,\"name\":\"无尽之刃\",\"iconPath\":\"/lol-game-data/assets/v1/items/icons2d/3031.png\"}]";
            const string augmentsJson = "[{\"id\":195,\"apiName\":\"Augment_DrawYourSword\",\"name\":\"拔剑出鞘\",\"desc\":\"测试中文说明\",\"iconLarge\":\"assets/ux/kiwi/augments/icons/drawyoursword.png\"}]";
            const string summonersJson = "[{\"id\":4,\"name\":\"闪现\",\"iconPath\":\"/lol-game-data/assets/v1/summoner-spells/icons2d/summonerflash.png\"}]";
            const string championSummaryJson = "[{\"id\":157,\"alias\":\"Yasuo\",\"name\":\"亚索\",\"squarePortraitPath\":\"/lol-game-data/assets/v1/champion-icons/157.png\"}]";
            const string championDetailJson = "{\"id\":157,\"spells\":[{\"spellKey\":\"Q\",\"name\":\"斩钢闪\",\"abilityIconPath\":\"/lol-game-data/assets/ASSETS/Characters/Yasuo/HUD/Icons2D/YasuoQ.png\"}]}";

            MayhemDecisionLocalizationService.ApplyFixtureForSmokeTest(
                result,
                itemsJson,
                augmentsJson,
                summonersJson,
                championSummaryJson,
                championDetailJson);

            if (result.CoreBuilds[0].Items[0].Name != "无尽之刃" || !result.CoreBuilds[0].Items[0].IconUrl.StartsWith("lcu:", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Localized item projection did not replace the OP.GG English item and icon.");
            if (result.AugmentRows[0].Name != "拔剑出鞘" || !result.AugmentRows[0].IconUrl.StartsWith("lcu:/lol-game-data/assets/ux/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Localized augment projection did not use zh_CN name and normalized LCU iconLarge path.");
            if (result.AugmentRoutes[0].AugmentName != "拔剑出鞘")
                throw new InvalidOperationException("Localized augment route kept the stale English augment name.");
            if (result.SummonerSpells[0].Name != "闪现" || !result.SummonerSpells[0].IconUrl.StartsWith("lcu:", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Localized summoner spell projection is incomplete.");
            if (!result.ChampionIconUrl.StartsWith("lcu:", StringComparison.OrdinalIgnoreCase) ||
                !result.SkillIconUrls.ContainsKey("Q") || !result.SkillIconUrls["Q"].StartsWith("lcu:", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Localized champion or skill image projection is incomplete.");
            if (result.Augments.Count == 0 || result.Augments[0] != "拔剑出鞘" || result.AugmentIconUrls.Count == 0 || !result.AugmentIconUrls[0].StartsWith("lcu:", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Localized legacy augment projection was not synchronized for rendering.");

            var ambiguous = new MayhemChampionResult
            {
                ChampionSlug = "yasuo", ChampionName = "亚索",
                CoreBuilds = new List<MayhemBuildPath> { new MayhemBuildPath {
                    Items = new List<MayhemBuildItem> { null, new MayhemBuildItem { Name = "Item", Id = "9999", IconUrl = "original" } } } },
                AugmentRows = new List<MayhemAugmentRow> { null,
                    new MayhemAugmentRow { Name = "Sword", Slug = "sword", IconUrl = "original" } }
            };
            MayhemDecisionLocalizationService.ApplyFixtureForSmokeTest(ambiguous,
                "[{\"id\":1,\"name\":\"Item\",\"iconPath\":\"wrong\"}]",
                "[{\"apiName\":\"GreatSword\",\"name\":\"错误一\",\"iconPath\":\"wrong1\"}," +
                "{\"apiName\":\"OtherSword\",\"name\":\"错误二\",\"iconPath\":\"wrong2\"}]",
                "[]", championSummaryJson, championDetailJson.Replace("157", "999"));
            if (ambiguous.CoreItems.Count != 1 || ambiguous.CoreItemIconUrls.Count != 1 ||
                ambiguous.CoreItemIconUrls[0] != "original" || ambiguous.Augments.Count != 1 ||
                ambiguous.AugmentIconUrls.Count != 1 || ambiguous.AugmentIconUrls[0] != "original" ||
                ambiguous.SkillIconUrls.ContainsKey("Q"))
                throw new InvalidOperationException("Localization crossed identity or misaligned name/icon slots.");
        }

        private sealed class NoLeagueClientApi : ILeagueClientApi
        {
            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<byte[]>(null);
            }
        }
    }
}
