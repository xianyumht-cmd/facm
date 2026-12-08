using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FACM.Mayhem;

namespace FACM.League
{
    internal enum LeagueRuntimeCompanionApplyTarget
    {
        Runes,
        SummonerSpells
    }

    internal sealed class LeagueRuntimeCompanionApplyPreparation
    {
        public LeagueRuntimeCompanionApplyTarget Target { get; set; }
        public LeagueBuildApplyPlan Plan { get; set; }
        public LeagueBuildAdvisorSnapshot SourceSnapshot { get; set; }
        public int BuildRevision { get; set; }

        public bool IsUsable
        {
            get
            {
                if (Plan == null || SourceSnapshot == null) return false;
                return Target == LeagueRuntimeCompanionApplyTarget.Runes ? Plan.HasRunes : Plan.HasSpells;
            }
        }
    }

    internal sealed class LeagueRuntimeCompanionRecentChampion
    {
        public string Status { get; set; }
        public int ChampionId { get; set; }
        public int SampleMatches { get; set; }
        public int ResolvedMatches { get; set; }
        public int ChampionGames { get; set; }
        public int Wins { get; set; }
        public int Losses { get; set; }
        public double AverageKills { get; set; }
        public double AverageDeaths { get; set; }
        public double AverageAssists { get; set; }
        public DateTime UpdatedAtUtc { get; set; }

        public bool HasStats
        {
            get
            {
                return ChampionGames > 0 && string.Equals(Status, "ready", StringComparison.OrdinalIgnoreCase);
            }
        }

        public LeagueRuntimeCompanionRecentChampion Clone()
        {
            return new LeagueRuntimeCompanionRecentChampion
            {
                Status = Status,
                ChampionId = ChampionId,
                SampleMatches = SampleMatches,
                ResolvedMatches = ResolvedMatches,
                ChampionGames = ChampionGames,
                Wins = Wins,
                Losses = Losses,
                AverageKills = AverageKills,
                AverageDeaths = AverageDeaths,
                AverageAssists = AverageAssists,
                UpdatedAtUtc = UpdatedAtUtc
            };
        }
    }

    internal static class LeagueRuntimeCompanionRecentChampionProjection
    {
        public static LeagueRuntimeCompanionRecentChampion Project(LeaguePlayerMatchPage page, int championId)
        {
            if (championId <= 0) return null;
            if (page == null)
            {
                return new LeagueRuntimeCompanionRecentChampion
                {
                    Status = "unavailable",
                    ChampionId = championId,
                    UpdatedAtUtc = DateTime.UtcNow
                };
            }

            var result = new LeagueRuntimeCompanionRecentChampion
            {
                Status = "empty",
                ChampionId = championId,
                SampleMatches = page.Matches == null ? 0 : page.Matches.Count,
                UpdatedAtUtc = DateTime.UtcNow
            };
            if (page.Matches == null || page.Matches.Count == 0) return result;

            var kills = 0;
            var deaths = 0;
            var assists = 0;
            foreach (var match in page.Matches)
            {
                if (match == null || !match.ParticipantResolved) continue;
                result.ResolvedMatches++;
                if (match.ChampionId != championId) continue;
                result.ChampionGames++;
                if (match.Win) result.Wins++;
                kills += match.Kills;
                deaths += match.Deaths;
                assists += match.Assists;
            }

            if (result.ChampionGames <= 0) return result;
            result.Losses = Math.Max(0, result.ChampionGames - result.Wins);
            result.AverageKills = (double)kills / result.ChampionGames;
            result.AverageDeaths = (double)deaths / result.ChampionGames;
            result.AverageAssists = (double)assists / result.ChampionGames;
            result.Status = "ready";
            return result;
        }
    }

    /// <summary>
    /// Network-free fallback labels for summoner-spell IDs already exposed by ChampSelect.
    /// This deliberately does not own or fetch Riot game-data. Unknown IDs remain explicit tokens
    /// instead of being guessed, and richer icon/name projection can reuse a shared catalog later.
    /// </summary>
    internal static class LeagueRuntimeCompanionSpellPresentation
    {
        public static string Format(int spell1Id, int spell2Id)
        {
            var labels = new List<string>(2);
            Add(labels, spell1Id);
            Add(labels, spell2Id);
            return string.Join("/", labels);
        }

        private static void Add(ICollection<string> labels, int spellId)
        {
            if (labels == null || spellId <= 0) return;
            labels.Add(Resolve(spellId));
        }

        private static string Resolve(int spellId)
        {
            switch (spellId)
            {
                case 1: return "Cleanse";
                case 3: return "Exhaust";
                case 4: return "Flash";
                case 6: return "Ghost";
                case 7: return "Heal";
                case 11: return "Smite";
                case 12: return "Teleport";
                case 13: return "Clarity";
                case 14: return "Ignite";
                case 21: return "Barrier";
                case 32: return "Mark";
                default: return "S" + spellId.ToString(CultureInfo.InvariantCulture);
            }
        }
    }

    internal sealed class LeagueRuntimeCompanionSnapshot
    {
        public bool SessionAvailable { get; set; }
        internal bool DraftObservationInterrupted { get; set; }
        internal LeagueDraftComposition Composition { get; set; }
        public bool CanQuit { get { return SessionAvailable && QuickPickState != null && QuickPickState.ShowQuitButton; } }
        public bool CanReroll { get { return QuickPickState != null && QuickPickState.CanReroll; } }
        public bool CanChooseMastery
        {
            get
            {
                return QuickPickState != null && QuickPickState.ClientSession != null &&
                    !QuickPickState.IsSubsetPhase && QuickPickState.ChampionIds.Exists(QuickPickState.CanChoose);
            }
        }
        public int RerollsRemaining { get { return QuickPickState == null ? 0 : QuickPickState.RerollsRemaining.GetValueOrDefault(); } }
        public bool BenchEnabled { get; set; }
        public LeagueRuntimeCompanionGuideKind GuideKind { get; set; }
        public bool HasBenchSurface { get { return BenchEnabled || GuideKind != LeagueRuntimeCompanionGuideKind.None; } }
        public bool AllowsRunes { get { return SessionAvailable && GuideKind != LeagueRuntimeCompanionGuideKind.Mayhem; } }
        public int LocalChampionId { get; set; }
        public LeagueBenchSwapRoute SwapRoute { get; set; }
        public IReadOnlyList<int> BenchChampionIds { get; set; } = Array.Empty<int>();
        internal LeagueRuntimeCompanionBenchRanking.Result BenchRanking { get; set; }
        internal IReadOnlyList<int> BenchSlots { get; set; } = Array.Empty<int>();

        internal LeagueRuntimeCompanionBenchRanking.Rating BenchRating(int id)
        {
            return BenchRanking != null && BenchRanking.Labels.TryGetValue(id, out var rating) ? rating : null;
        }

        internal string BenchRankLabel(int id) => BenchRating(id)?.Tier;

        internal string CurrentChampionTier
        {
            get
            {
                if (!SessionAvailable || LocalChampionId <= 0) return null;
                var buildTier = HasBuild ? Build.Recommendation?.Tier : null;
                if (!string.IsNullOrWhiteSpace(buildTier)) return buildTier;
                if (HasGuide && !string.IsNullOrWhiteSpace(Guide.Tier)) return Guide.Tier;
                return BenchRankLabel(LocalChampionId);
            }
        }

        internal static IReadOnlyList<int> PlaceBenchChampions(IReadOnlyList<int> previous, IList<int> champions)
        {
            var remaining = new HashSet<int>(champions);
            var slots = previous.Select(id => remaining.Remove(id) ? id : 0).ToList();
            var vacant = 0;
            foreach (var id in champions)
            {
                if (!remaining.Remove(id)) continue;
                while (vacant < slots.Count && slots[vacant] != 0) vacant++;
                if (vacant == slots.Count) slots.Add(id);
                else slots[vacant] = id;
            }
            while (slots.Count > 0 && slots[slots.Count - 1] == 0) slots.RemoveAt(slots.Count - 1);
            return slots.AsReadOnly();
        }
        internal LeagueBenchQuickPickState QuickPickState { get; set; }
        internal int BenchEpoch { get; set; }
        public int ChoiceRevision { get; set; }
        public int BuildRevision { get; set; }
        public bool InitialCardSelection { get { return QuickPickState != null && QuickPickState.IsInitialCardSelection; } }
        public bool CanChoose(int id) { return QuickPickState != null && QuickPickState.CanChoose(id); }
        public string TimerPhase { get; set; }
        public int TimerMillisecondsLeft { get; set; }
        internal LeagueChampSelectTimerSample TimerSample { get; set; }
        public IReadOnlyList<int> AllyBans { get; set; } = Array.Empty<int>();
        public IReadOnlyList<int> EnemyBans { get; set; } = Array.Empty<int>();
        public IReadOnlyList<LeagueLivePlayerRow> Players { get; set; } = Array.Empty<LeagueLivePlayerRow>();
        public LeagueRuntimeCompanionRecentChampion RecentChampion { get; set; }

        public bool BuildLoading { get; set; }
        public string BuildError { get; set; }
        public LeagueBuildAdvisorSnapshot Build { get; set; }

        public bool GuideLoading { get; set; }
        public int GuideChampionId { get; set; }
        public MayhemChampionResult Guide { get; set; }
        public string GuideError { get; set; }
        public DateTime UpdatedAtUtc { get; set; }

        public bool HasBuild
        {
            get
            {
                return Build != null &&
                       Build.Connected &&
                       Build.Activity == Performance.LeagueActivityLevel.ChampSelect &&
                       SessionAvailable && LocalChampionId > 0 &&
                       Build.ChampionId == LocalChampionId &&
                       MatchesObservedBuild(Build, QuickPickState) &&
                       Build.Recommendation != null &&
                       string.Equals(Build.Status, "ready", StringComparison.OrdinalIgnoreCase);
            }
        }

        public bool CanApplyBuild
        {
            get
            {
                return HasBuild && QuickPickState != null && QuickPickState.ClientSession != null &&
                    QuickPickState.HasDraftMutationTime &&
                    !string.Equals(TimerPhase, "GAME_STARTING", StringComparison.OrdinalIgnoreCase);
            }
        }

        internal static bool MatchesObservedBuild(LeagueBuildAdvisorSnapshot build, LeagueBenchQuickPickState state)
        {
            if (build == null) return false;
            if (state == null || !state.SessionAvailable) return true;
            if (state.LocalChampionId > 0 && build.ChampionId != state.LocalChampionId ||
                state.QueueId > 0 && build.QueueId > 0 && state.QueueId != build.QueueId ||
                state.GameId > 0 && build.GameId > 0 && state.GameId != build.GameId ||
                !string.IsNullOrEmpty(state.SelectionId) && !string.IsNullOrEmpty(build.SelectionId) &&
                    !string.Equals(state.SelectionId, build.SelectionId, StringComparison.Ordinal))
                return false;
            if (!string.IsNullOrWhiteSpace(state.GameMode) && !string.IsNullOrWhiteSpace(build.GameMode) &&
                !string.Equals(state.GameMode, build.GameMode, StringComparison.OrdinalIgnoreCase))
                return false;
            var local = state.Players.Find(row => row != null && row.IsLocalPlayer);
            var position = LeagueBuildAdvisorDataService.ResolveOpggPosition(local?.Position, build.Mode);
            return !string.Equals(build.Mode, "ranked", StringComparison.OrdinalIgnoreCase) ||
                position == "all" || string.Equals(position, build.Position, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool SameBuildContext(LeagueBenchQuickPickState before, LeagueBenchQuickPickState after)
        {
            if (before == null || after == null) return before == after;
            if (before.SessionAvailable != after.SessionAvailable ||
                before.LocalChampionId != after.LocalChampionId || before.QueueId != after.QueueId ||
                before.LocalPlayerCellId != after.LocalPlayerCellId ||
                !string.Equals(before.GameMode, after.GameMode, StringComparison.OrdinalIgnoreCase)) return false;
            if (!before.SessionAvailable) return true;
            if ((before.ClientSession != null || after.ClientSession != null) &&
                (before.ClientSession == null || after.ClientSession == null ||
                !LeagueEncounterReplayService.SessionMatches(before.ClientSession, after.ClientSession))) return false;
            if ((before.GameId > 0 || after.GameId > 0 ||
                !string.IsNullOrEmpty(before.SelectionId) || !string.IsNullOrEmpty(after.SelectionId)) &&
                !before.SameDraft(after)) return false;
            var oldLocal = before.Players.Find(row => row != null && row.IsLocalPlayer);
            var newLocal = after.Players.Find(row => row != null && row.IsLocalPlayer);
            return string.Equals(oldLocal?.Position, newLocal?.Position, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool SameBuildSelection(LeagueBuildAdvisorSnapshot before, LeagueBuildAdvisorSnapshot after)
        {
            if (before == null || after == null) return before == after;
            return before.Connected == after.Connected && before.Activity == after.Activity &&
                before.ChampionId == after.ChampionId && before.GameId == after.GameId &&
                before.QueueId == after.QueueId &&
                string.Equals(before.SelectionId, after.SelectionId, StringComparison.Ordinal) &&
                string.Equals(before.QueueType, after.QueueType, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(before.GameMode, after.GameMode, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(before.Mode, after.Mode, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(before.Position, after.Position, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(before.Version, after.Version, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(before.Source, after.Source, StringComparison.Ordinal) &&
                string.Equals(before.Status, after.Status, StringComparison.OrdinalIgnoreCase) &&
                (before.Recommendation == null) == (after.Recommendation == null);
        }

        public bool HasGuide
        {
            get { return Guide != null && LocalChampionId > 0 && GuideChampionId == LocalChampionId &&
                string.IsNullOrWhiteSpace(GuideError); }
        }

        public bool HasVisibleChampSelectContext
        {
            get
            {
                if (SessionAvailable) return true;
                return Build != null && Build.Connected && Build.Activity == Performance.LeagueActivityLevel.ChampSelect;
            }
        }

        public LeagueRuntimeCompanionSnapshot Clone()
        {
            var players = ClonePlayers(Players);
            var build = CloneBuild(Build);
            PrioritizeRevealedEnemyCounters(build, players);

            return new LeagueRuntimeCompanionSnapshot
            {
                SessionAvailable = SessionAvailable,
                DraftObservationInterrupted = DraftObservationInterrupted,
                Composition = Composition,
                BenchEnabled = BenchEnabled,
                GuideKind = GuideKind,
                LocalChampionId = LocalChampionId,
                SwapRoute = SwapRoute,
                BenchChampionIds = BenchChampionIds == null
                    ? Array.Empty<int>()
                    : new List<int>(BenchChampionIds).AsReadOnly(),
                BenchRanking = BenchRanking,
                BenchSlots = BenchSlots,
                BenchEpoch = BenchEpoch,
                QuickPickState = QuickPickState,
                ChoiceRevision = ChoiceRevision,
                BuildRevision = BuildRevision,
                TimerPhase = TimerPhase,
                TimerMillisecondsLeft = TimerMillisecondsLeft,
                TimerSample = TimerSample,
                AllyBans = AllyBans == null ? Array.Empty<int>() : new List<int>(AllyBans).AsReadOnly(),
                EnemyBans = EnemyBans == null ? Array.Empty<int>() : new List<int>(EnemyBans).AsReadOnly(),
                Players = players,
                RecentChampion = RecentChampion == null ? null : RecentChampion.Clone(),
                BuildLoading = BuildLoading,
                BuildError = BuildError,
                Build = build,
                GuideLoading = GuideLoading,
                GuideChampionId = GuideChampionId,
                Guide = Guide,
                GuideError = GuideError,
                UpdatedAtUtc = UpdatedAtUtc
            };
        }

        private static IReadOnlyList<LeagueLivePlayerRow> ClonePlayers(IReadOnlyList<LeagueLivePlayerRow> source)
        {
            if (source == null || source.Count == 0) return Array.Empty<LeagueLivePlayerRow>();
            var rows = new List<LeagueLivePlayerRow>(source.Count);
            foreach (var row in source)
            {
                if (row == null) continue;
                rows.Add(new LeagueLivePlayerRow
                {
                    Side = row.Side,
                    CellId = row.CellId,
                    IsLocalPlayer = row.IsLocalPlayer,
                    GameName = row.GameName,
                    TagLine = row.TagLine,
                    DisplayName = row.DisplayName,
                    PuuId = row.PuuId,
                    SummonerId = row.SummonerId,
                    Position = row.Position,
                    Role = row.Role,
                    ChampionId = row.ChampionId,
                    ChampionPickIntent = row.ChampionPickIntent,
                    Spell1Id = row.Spell1Id,
                    Spell2Id = row.Spell2Id,
                    PresentationSuffix = LeagueRuntimeCompanionSpellPresentation.Format(row.Spell1Id, row.Spell2Id)
                });
            }
            return rows.AsReadOnly();
        }

        internal static LeagueBuildAdvisorSnapshot CloneBuild(LeagueBuildAdvisorSnapshot source)
        {
            if (source == null) return null;
            return new LeagueBuildAdvisorSnapshot
            {
                Connected = source.Connected,
                Phase = source.Phase,
                Activity = source.Activity,
                BudgetName = source.BudgetName,
                QueueId = source.QueueId,
                QueueType = source.QueueType,
                GameId = source.GameId,
                GameMode = source.GameMode,
                SelectionId = source.SelectionId,
                TimerPhase = source.TimerPhase,
                LoadoutDeadlineUtcMs = source.LoadoutDeadlineUtcMs,
                ChampionId = source.ChampionId,
                ChampionName = source.ChampionName,
                Mode = source.Mode,
                Position = source.Position,
                Source = source.Source,
                Version = source.Version,
                Status = source.Status,
                FromCache = source.FromCache,
                UpdatedAtUtc = source.UpdatedAtUtc,
                Recommendation = CloneRecommendation(source.Recommendation)
            };
        }

        private static LeagueBuildRecommendation CloneRecommendation(LeagueBuildRecommendation source)
        {
            if (source == null) return null;
            var clone = new LeagueBuildRecommendation
            {
                Tier = source.Tier,
                Rank = source.Rank,
                WinRate = source.WinRate,
                PickRate = source.PickRate,
                BanRate = source.BanRate
            };
            foreach (var row in source.Rows)
            {
                if (row == null) continue;
                clone.Rows.Add(new LeagueBuildAdvisorRow
                {
                    Category = row.Category,
                    Recommendation = row.Recommendation,
                    Evidence = row.Evidence,
                    IconReferences = row.IconReferences == null
                        ? Array.Empty<string>()
                        : new List<string>(row.IconReferences).AsReadOnly(),
                    CounterStats = CloneCounterStats(row.CounterStats)
                });
            }
            return clone;
        }

        private static IReadOnlyList<LeagueBuildCounterStat> CloneCounterStats(IReadOnlyList<LeagueBuildCounterStat> source)
        {
            if (source == null || source.Count == 0) return Array.Empty<LeagueBuildCounterStat>();
            var output = new List<LeagueBuildCounterStat>(source.Count);
            foreach (var item in source)
            {
                if (item != null) output.Add(item.Clone());
            }
            return output.AsReadOnly();
        }

        internal static void PrioritizeRevealedEnemyCountersForSmokeTest(
            LeagueBuildAdvisorSnapshot build,
            IReadOnlyList<LeagueLivePlayerRow> players)
        {
            PrioritizeRevealedEnemyCounters(build, players);
        }

        private static void PrioritizeRevealedEnemyCounters(
            LeagueBuildAdvisorSnapshot build,
            IReadOnlyList<LeagueLivePlayerRow> players)
        {
            if (build == null || build.Recommendation == null || build.Recommendation.Rows == null ||
                players == null || players.Count == 0) return;

            string localPosition = null;
            var revealedEnemies = new Dictionary<int, string>();
            foreach (var player in players)
            {
                if (player == null) continue;
                if (player.IsLocalPlayer)
                {
                    localPosition = NormalizeDraftPosition(player.Position);
                    continue;
                }
                if (player.ChampionId <= 0 ||
                    !string.Equals(player.Side, "enemy", StringComparison.OrdinalIgnoreCase)) continue;
                revealedEnemies[player.ChampionId] = NormalizeDraftPosition(player.Position);
            }
            if (revealedEnemies.Count == 0) return;

            foreach (var row in build.Recommendation.Rows)
            {
                if (row == null || !string.Equals(row.Category, "counters", StringComparison.OrdinalIgnoreCase) ||
                    string.IsNullOrWhiteSpace(row.Recommendation)) continue;

                var labels = row.Recommendation.Split(new[] { " · " }, StringSplitOptions.None);
                var icons = row.IconReferences ?? Array.Empty<string>();
                var stats = row.CounterStats ?? Array.Empty<LeagueBuildCounterStat>();
                var count = Math.Max(labels.Length, Math.Max(icons.Count, stats.Count));
                if (count <= 0) continue;

                var entries = new List<CounterEntry>(count);
                var hasRevealedCounter = false;
                for (var index = 0; index < count; index++)
                {
                    var reference = index < icons.Count ? icons[index] : null;
                    var stat = index < stats.Count ? stats[index] : null;
                    var championId = stat != null && stat.ChampionId > 0
                        ? stat.ChampionId
                        : ExtractChampionId(reference);
                    string enemyPosition = null;
                    var matched = championId > 0 && revealedEnemies.TryGetValue(championId, out enemyPosition);
                    var laneMatched = matched &&
                                      !string.IsNullOrWhiteSpace(localPosition) &&
                                      !string.IsNullOrWhiteSpace(enemyPosition) &&
                                      string.Equals(localPosition, enemyPosition, StringComparison.OrdinalIgnoreCase);
                    hasRevealedCounter |= matched;
                    entries.Add(new CounterEntry
                    {
                        Label = index < labels.Length ? labels[index] : string.Empty,
                        IconReference = reference,
                        CounterStat = stat == null ? null : stat.Clone(),
                        RevealedEnemy = matched,
                        LaneMatched = laneMatched,
                        MatchPosition = laneMatched ? localPosition : null,
                        SourceIndex = index
                    });
                }
                if (!hasRevealedCounter) continue;

                entries.Sort(delegate(CounterEntry left, CounterEntry right)
                {
                    if (left.LaneMatched != right.LaneMatched)
                        return left.LaneMatched ? -1 : 1;
                    if (left.RevealedEnemy != right.RevealedEnemy)
                        return left.RevealedEnemy ? -1 : 1;
                    return left.SourceIndex.CompareTo(right.SourceIndex);
                });

                var orderedLabels = new List<string>();
                var orderedIcons = new List<string>();
                var orderedStats = new List<LeagueBuildCounterStat>();
                CounterEntry leadingMatch = null;
                foreach (var entry in entries)
                {
                    if (!string.IsNullOrWhiteSpace(entry.Label)) orderedLabels.Add(entry.Label);
                    orderedIcons.Add(entry.IconReference);
                    if (entry.CounterStat != null) orderedStats.Add(entry.CounterStat.Clone());
                    if (leadingMatch == null && entry.RevealedEnemy) leadingMatch = entry;
                }
                if (orderedLabels.Count > 0) row.Recommendation = string.Join(" · ", orderedLabels);
                row.IconReferences = orderedIcons.AsReadOnly();
                row.CounterStats = orderedStats.AsReadOnly();
                var focusedEvidence = BuildCounterEvidence(leadingMatch);
                if (!string.IsNullOrWhiteSpace(focusedEvidence)) row.Evidence = focusedEvidence;
            }
        }

        private static string BuildCounterEvidence(CounterEntry entry)
        {
            if (entry == null) return string.Empty;
            var parts = new List<string>();
            if (entry.LaneMatched && !string.IsNullOrWhiteSpace(entry.MatchPosition))
                parts.Add(entry.MatchPosition.ToUpperInvariant());
            var stat = entry.CounterStat;
            if (stat != null && stat.WinRate.HasValue)
                parts.Add("win " + (stat.WinRate.Value * 100.0).ToString("0.0", CultureInfo.InvariantCulture) + "%");
            if (stat != null && stat.Games > 0)
                parts.Add(stat.Games.ToString("N0", CultureInfo.InvariantCulture) + " games");
            return string.Join(" · ", parts);
        }

        private static string NormalizeDraftPosition(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            switch (value.Trim().ToUpperInvariant())
            {
                case "TOP": return "top";
                case "JUNGLE": return "jungle";
                case "MIDDLE":
                case "MID": return "mid";
                case "BOTTOM":
                case "ADC": return "adc";
                case "UTILITY":
                case "SUPPORT": return "support";
                default: return null;
            }
        }

        private sealed class CounterEntry
        {
            public string Label { get; set; }
            public string IconReference { get; set; }
            public LeagueBuildCounterStat CounterStat { get; set; }
            public bool RevealedEnemy { get; set; }
            public bool LaneMatched { get; set; }
            public string MatchPosition { get; set; }
            public int SourceIndex { get; set; }
        }

        private static int ExtractChampionId(string reference)
        {
            if (string.IsNullOrWhiteSpace(reference)) return 0;
            var value = reference.Trim();
            var query = value.IndexOfAny(new[] { '?', '#' });
            if (query >= 0) value = value.Substring(0, query);
            var slash = value.LastIndexOf('/');
            var start = slash >= 0 ? slash + 1 : 0;
            var dot = value.LastIndexOf('.');
            var end = dot > start ? dot : value.Length;
            if (end <= start) return 0;
            int championId;
            return int.TryParse(value.Substring(start, end - start), out championId) && championId > 0
                ? championId
                : 0;
        }
    }

    internal sealed class LeagueRuntimeCompanionUpdateEventArgs : EventArgs
    {
        public LeagueRuntimeCompanionUpdateEventArgs(LeagueRuntimeCompanionSnapshot snapshot)
        {
            Snapshot = snapshot == null ? null : snapshot.Clone();
        }

        public LeagueRuntimeCompanionSnapshot Snapshot { get; private set; }
    }
}