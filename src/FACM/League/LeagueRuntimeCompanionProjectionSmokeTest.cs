using System;
using System.Collections.Generic;
using FACM.Performance;

namespace FACM.League
{
    internal static class LeagueRuntimeCompanionProjectionSmokeTest
    {
        public static void Validate()
        {
            ValidateExactPositionCounterEvidence();
            ValidateRevealedCounterWithoutPositionKeepsSourceEvidenceShape();
            ValidateNetworkFreeSpellPresentation();
            ValidateBuildContextRevision();
            ValidateDraftComposition();
        }

        private static void ValidateExactPositionCounterEvidence()
        {
            var recommendation = new LeagueBuildRecommendation();
            recommendation.Rows.Add(new LeagueBuildAdvisorRow
            {
                Category = "counters",
                Recommendation = "A · B · C",
                Evidence = "source",
                IconReferences = new[] { "/champions/11.png", "/champions/22.png", "/champions/33.png" },
                CounterStats = new[]
                {
                    new LeagueBuildCounterStat { ChampionId = 11, Games = 100, Wins = 50, HasWins = true },
                    new LeagueBuildCounterStat { ChampionId = 22, Games = 200, Wins = 120, HasWins = true },
                    new LeagueBuildCounterStat { ChampionId = 33, Games = 300, Wins = 165, HasWins = true }
                }
            });
            var build = new LeagueBuildAdvisorSnapshot
            {
                Connected = true,
                Activity = LeagueActivityLevel.ChampSelect,
                ChampionId = 1,
                Status = "ready",
                Recommendation = recommendation
            };
            var players = new List<LeagueLivePlayerRow>
            {
                new LeagueLivePlayerRow { Side = "ally", IsLocalPlayer = true, Position = "TOP", ChampionId = 1 },
                new LeagueLivePlayerRow { Side = "enemy", Position = "JUNGLE", ChampionId = 11 },
                new LeagueLivePlayerRow { Side = "enemy", Position = "TOP", ChampionId = 22 }
            };

            LeagueRuntimeCompanionSnapshot.PrioritizeRevealedEnemyCountersForSmokeTest(build, players);

            var row = recommendation.Rows[0];
            Require(row.Recommendation.StartsWith("B", StringComparison.Ordinal),
                "Exact-position revealed counter did not receive first priority.");
            Require(row.CounterStats.Count == 3 && row.CounterStats[0].ChampionId == 22,
                "Counter statistics lost alignment after exact-position ordering.");
            Require(row.IconReferences.Count == 3 && row.IconReferences[0].IndexOf("22.png", StringComparison.Ordinal) >= 0,
                "Counter icon references lost alignment after exact-position ordering.");
            Require(row.Evidence.StartsWith("TOP · ", StringComparison.Ordinal),
                "Exact-position counter evidence does not expose the verified position.");
            Require(row.Evidence.IndexOf("win 60.0%", StringComparison.Ordinal) >= 0 &&
                    row.Evidence.IndexOf("200 games", StringComparison.Ordinal) >= 0,
                "Exact-position counter evidence lost source win/sample evidence.");
        }

        private static void ValidateRevealedCounterWithoutPositionKeepsSourceEvidenceShape()
        {
            var recommendation = new LeagueBuildRecommendation();
            recommendation.Rows.Add(new LeagueBuildAdvisorRow
            {
                Category = "counters",
                Recommendation = "A · B",
                Evidence = "source",
                CounterStats = new[]
                {
                    new LeagueBuildCounterStat { ChampionId = 11, Games = 50, Wins = 20, HasWins = true },
                    new LeagueBuildCounterStat { ChampionId = 22, Games = 80, Wins = 44, HasWins = true }
                }
            });
            var build = new LeagueBuildAdvisorSnapshot { Recommendation = recommendation };
            var players = new List<LeagueLivePlayerRow>
            {
                new LeagueLivePlayerRow { Side = "ally", IsLocalPlayer = true, Position = null },
                new LeagueLivePlayerRow { Side = "enemy", Position = "TOP", ChampionId = 22 }
            };

            LeagueRuntimeCompanionSnapshot.PrioritizeRevealedEnemyCountersForSmokeTest(build, players);

            var row = recommendation.Rows[0];
            Require(row.Recommendation.StartsWith("B", StringComparison.Ordinal),
                "Revealed source counter did not receive priority when position evidence was absent.");
            Require(!row.Evidence.StartsWith("TOP · ", StringComparison.Ordinal),
                "Counter evidence invented exact-position context without local position evidence.");
            Require(row.Evidence.IndexOf("win 55.0%", StringComparison.Ordinal) >= 0 &&
                    row.Evidence.IndexOf("80 games", StringComparison.Ordinal) >= 0,
                "Revealed counter evidence lost source statistics.");
        }

        private static void ValidateNetworkFreeSpellPresentation()
        {
            Require(string.Equals(
                    LeagueRuntimeCompanionSpellPresentation.Format(4, 14),
                    "Flash/Ignite",
                    StringComparison.Ordinal),
                "Known summoner-spell IDs did not resolve to compact fallback labels.");
            Require(string.Equals(
                    LeagueRuntimeCompanionSpellPresentation.Format(4, 9999),
                    "Flash/S9999",
                    StringComparison.Ordinal),
                "Unknown summoner-spell IDs were guessed instead of remaining explicit.");
            Require(string.Equals(
                    LeagueRuntimeCompanionSpellPresentation.Format(0, 4),
                    "Flash",
                    StringComparison.Ordinal),
                "Missing summoner-spell slots should be omitted from compact presentation.");

            var sourcePlayer = new LeagueLivePlayerRow
            {
                Side = "ally",
                CellId = 1,
                IsLocalPlayer = true,
                GameName = "Me",
                TagLine = "CN1",
                ChampionId = 58,
                Spell1Id = 4,
                Spell2Id = 14
            };
            var hiddenEnemy = new LeagueLivePlayerRow
            {
                Side = "enemy",
                CellId = 7,
                ChampionId = 0,
                Spell1Id = 4,
                Spell2Id = 14
            };
            var source = new LeagueRuntimeCompanionSnapshot
            {
                SessionAvailable = true,
                LocalChampionId = 58,
                Players = new[] { sourcePlayer, hiddenEnemy }
            };
            var clone = source.Clone();

            Require(string.Equals(sourcePlayer.AccountName, "Me#CN1", StringComparison.Ordinal),
                "Runtime spell presentation leaked into the shared LeagueLive source row.");
            Require(clone.Players.Count == 2 &&
                    string.Equals(clone.Players[0].PresentationSuffix, "Flash/Ignite", StringComparison.Ordinal),
                "Runtime Companion clone did not project exposed spell IDs into a presentation suffix.");
            Require(string.Equals(clone.Players[0].AccountName, "Me#CN1 · Flash/Ignite", StringComparison.Ordinal),
                "Draft tooltip account presentation did not include the compact spell suffix.");
            Require(string.IsNullOrWhiteSpace(clone.Players[1].AccountName),
                "Spell presentation made a hidden anonymous enemy row visible by itself.");
            Require(string.Equals(clone.Players[1].PresentationSuffix, "Flash/Ignite", StringComparison.Ordinal),
                "Hidden-row fail-closed behavior unexpectedly discarded exposed spell IDs from the defensive clone.");
        }

        private static void ValidateBuildContextRevision()
        {
            var state = new LeagueBenchQuickPickState
            {
                SessionAvailable = true, GameId = 123, SelectionId = "draft-a",
                QueueId = 420, GameMode = "CLASSIC", LocalChampionId = 58, LocalPlayerCellId = 1
            };
            state.Players.Add(new LeagueLivePlayerRow { IsLocalPlayer = true, CellId = 1, Position = "TOP" });
            var build = new LeagueBuildAdvisorSnapshot
            {
                Connected = true, Activity = LeagueActivityLevel.ChampSelect,
                GameId = 123, SelectionId = "draft-a", QueueId = 420, GameMode = "CLASSIC",
                ChampionId = 58, Mode = "ranked", Position = "top", Version = "16.23",
                Source = "OP.GG", Status = "ready", Recommendation = new LeagueBuildRecommendation()
            };
            Require(LeagueRuntimeCompanionSnapshot.MatchesObservedBuild(build, state),
                "Matching draft recommendation was rejected.");
            Require(LeagueRuntimeCompanionSnapshot.SameBuildContext(state, state),
                "Read-only observation without an owner must not continuously invalidate itself.");
            var snapshot = new LeagueRuntimeCompanionSnapshot
            {
                SessionAvailable = true, LocalChampionId = 58, Build = build,
                QuickPickState = state, BuildRevision = 12
            };
            Require(snapshot.HasBuild && !snapshot.CanApplyBuild && snapshot.Clone().BuildRevision == 12,
                "Read-only recommendation must remain visible without gaining mutation authority.");
            var next = LeagueRuntimeCompanionSnapshot.CloneBuild(build);
            next.Version = "16.24";
            Require(!LeagueRuntimeCompanionSnapshot.SameBuildSelection(build, next),
                "A different recommendation patch must invalidate the displayed revision.");
            next.GameId = 124;
            Require(!LeagueRuntimeCompanionSnapshot.MatchesObservedBuild(next, state),
                "A delayed result from another draft must not be presented.");
            next.GameId = 123;
            next.Position = "mid";
            Require(!LeagueRuntimeCompanionSnapshot.MatchesObservedBuild(next, state),
                "A delayed result from another assigned role must not be presented.");
            var newState = new LeagueBenchQuickPickState
            {
                SessionAvailable = true, GameId = 124, SelectionId = "draft-b",
                QueueId = 420, GameMode = "CLASSIC", LocalChampionId = 58, LocalPlayerCellId = 1
            };
            newState.Players.Add(new LeagueLivePlayerRow { IsLocalPlayer = true, CellId = 1, Position = "TOP" });
            Require(!LeagueRuntimeCompanionSnapshot.SameBuildContext(state, newState),
                "Same-champion draft replacement must invalidate the recommendation context.");
        }

        private static void ValidateDraftComposition()
        {
            var start = System.Diagnostics.Stopwatch.Frequency * 10L;
            var health = new LeagueDraftObservationHealth();
            var owner = new LeagueClientSession("LeagueClientUx", 123, 48001, "fixture", "https", "test", "HN1");
            var replacement = new LeagueClientSession("LeagueClientUx", 456, 48002, "fixture", "https", "test", "HN1");
            Require(!health.Observe(owner, true, false, false, start) &&
                !health.Observe(owner, true, true, false, start) &&
                !health.Observe(owner, true, false, false, start) &&
                !health.Observe(owner, true, false, false, start + 5 * System.Diagnostics.Stopwatch.Frequency) &&
                health.Observe(owner, true, false, false, start + 6 * System.Diagnostics.Stopwatch.Frequency) &&
                !health.Observe(replacement, true, false, false, start + 7 * System.Diagnostics.Stopwatch.Frequency) &&
                !health.Observe(replacement, true, false, false, start + 14 * System.Diagnostics.Stopwatch.Frequency),
                "Only sustained loss after an observed draft in the same client session may raise a local warning.");
            Require(!health.Observe(replacement, true, true, false, start) &&
                !health.Observe(replacement, true, false, false, start) &&
                health.Observe(replacement, true, false, false, start + 6 * System.Diagnostics.Stopwatch.Frequency) &&
                !health.Observe(replacement, true, true, false, start + 7 * System.Diagnostics.Stopwatch.Frequency) &&
                !health.Observe(replacement, false, false, false, start + 8 * System.Diagnostics.Stopwatch.Frequency),
                "The replacement can raise its own warning, which clears on recovery and phase exit.");
            var oneSecond = (long)System.Diagnostics.Stopwatch.Frequency;
            Require(!health.Observe(owner, true, true, false, start) &&
                !health.Observe(owner, true, false, false, start + oneSecond) &&
                !health.Observe(owner, true, false, false, start + 30 * oneSecond) &&
                !health.Observe(owner, true, false, false, start + 34 * oneSecond) &&
                health.Observe(owner, true, false, false, start + 36 * oneSecond),
                "A paused observer must earn a fresh sustained loss window after it resumes.");
            var state = new LeagueBenchQuickPickState { SessionAvailable = true, GameMode = "CLASSIC", QueueId = 420 };
            var traits = new Dictionary<int, LeagueDraftChampionTraits>();
            var ranges = new Dictionary<int, int>();
            var positions = new[] { "TOP", "JUNGLE", "MIDDLE", "BOTTOM", "UTILITY" };
            for (var i = 1; i <= 5; i++)
            {
                state.Players.Add(new LeagueLivePlayerRow { Side = "ally", CellId = i, ChampionId = i, Position = positions[i - 1] });
                var bytes = System.Text.Encoding.UTF8.GetBytes("{\"id\":" + i +
                    ",\"tacticalInfo\":{\"damageType\":\"kPhysical\"},\"playstyleInfo\":{\"durability\":1,\"crowdControl\":2}}");
                traits[i] = LeagueDraftChampionTraits.Parse(i, bytes);
                Require(traits[i] != null && LeagueDraftChampionTraits.Parse(i + 1, bytes) == null,
                    "Champion metadata must be tied to the requested ID.");
                ranges[i] = 125;
            }
            var catalog = new LeagueDraftRangeCatalog("16.23.1", ranges);
            var rosterKey = LeagueDraftComposition.RosterKey(state);
            state.Players.Reverse();
            Require(LeagueDraftComposition.RosterKey(state) == rosterKey,
                "Roster identity must be independent of response row order.");
            state.Players.Reverse();
            var full = LeagueDraftComposition.Project(state, traits, catalog);
            Require(full.Warnings.Contains("偏物理") && full.Warnings.Contains("缺高耐久") &&
                full.Warnings.Contains("缺高控制") && !full.Warnings.Contains("缺长普攻") &&
                full.Summary.Contains("长普攻参考 0/5") && full.Summary.Contains("位置齐全") &&
                full.Evidence.Contains("16.23.1") && full.Evidence.Contains("不参与缺口判定"),
                "Reference range cannot create a warning, even for complete all-short-range catalog data.");
            var nativeOnly = new Dictionary<int, LeagueDraftChampionTraits>(traits)
            {
                [1] = LeagueDraftChampionTraits.Parse(1, System.Text.Encoding.UTF8.GetBytes(
                    "{\"id\":1,\"tacticalInfo\":{\"damageType\":\"kMagic\"},\"playstyleInfo\":{\"durability\":3,\"crowdControl\":3}}"))
            };
            Require(LeagueDraftComposition.Project(state, nativeOnly, null).Warnings == "未触发伤害、耐久或控制缺口规则",
                "Missing reference range cannot block a complete conclusion about verified native traits.");
            state.Players[4].ChampionId = 0; state.Players[4].ChampionPickIntent = 5;
            Require(LeagueDraftComposition.RosterKey(state) != rosterKey,
                "Selected-to-intent transition must invalidate derived presentation.");
            var intent = LeagueDraftComposition.Project(state, traits, catalog);
            Require(!intent.Warnings.Contains("缺") || intent.Warnings == "阵容或属性未齐，不判定缺口",
                "Tentative selection cannot establish a complete composition gap.");
            state.Players[4].ChampionId = 5;
            traits.Remove(5);
            Require(LeagueDraftComposition.RosterKey(state) == rosterKey,
                "An intent attached to an already selected hero must not change the roster key.");
            var partial = LeagueDraftComposition.Project(state, traits, null);
            Require(!partial.Warnings.Contains("偏物理") && !partial.Warnings.Contains("缺高耐久") &&
                partial.Summary.Contains("4/5") && partial.Evidence.Contains("普攻距离未知"),
                "Unknown fields must not be coerced into absence.");
            state.Players[4].Position = "TOP";
            Require(LeagueDraftComposition.Project(state, traits, catalog).Summary.Contains("位置缺口：辅助"),
                "Assigned-position gaps must be distinct from champion classes.");
            state.Players[4].CellId = 1;
            Require(LeagueDraftComposition.Project(state, traits, catalog) == null,
                "Conflicting visible slots cannot be treated as a complete roster.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}