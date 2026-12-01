using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using FACM.Services;
using FACM.Theming;

namespace FACM.League
{
    internal sealed class LeagueHistoryMasteryRow
    {
        internal int ChampionId;
        internal string Name;
        internal long? Level, Points;
        internal Dictionary<string, object> Raw;
    }

    internal static class LeagueHistoryMasteryProjection
    {
        internal static List<LeagueHistoryMasteryRow> Project(
            IEnumerable<Dictionary<string, object>> source, IDictionary<int, string> names)
        {
            var seen = new HashSet<int>();
            var result = new List<LeagueHistoryMasteryRow>();
            foreach (var raw in (source ?? Enumerable.Empty<Dictionary<string, object>>()).Take(512))
            {
                var id = LeagueMatchTimelineParser.Number(raw, "championId");
                if (!id.HasValue || id.Value <= 0 || id.Value > 10000 || !seen.Add((int)id.Value)) continue;
                string name;
                if (names == null || !names.TryGetValue((int)id.Value, out name) || string.IsNullOrWhiteSpace(name))
                    name = "#" + id.Value.ToString(CultureInfo.InvariantCulture);
                result.Add(new LeagueHistoryMasteryRow
                {
                    ChampionId = (int)id.Value,
                    Name = name,
                    Level = LeagueMatchTimelineParser.Number(raw, "championLevel"),
                    Points = LeagueMatchTimelineParser.Number(raw, "championPoints"),
                    Raw = raw
                });
            }
            return result.OrderBy(row => !row.Points.HasValue)
                .ThenByDescending(row => row.Points ?? -1)
                .ThenBy(row => row.ChampionId).ToList();
        }

        internal static int FindIndex(IList<LeagueHistoryMasteryRow> rows, int championId)
        {
            if (rows == null || championId <= 0) return -1;
            for (var i = 0; i < rows.Count; i++)
                if (rows[i].ChampionId == championId) return i;
            return -1;
        }
    }

    internal enum LeagueHistoryOutcome { Unknown, Win, Loss, Remake, Abort }

    internal sealed class LeagueHistoryPositionStat
    {
        internal string Position;
        internal int Games, Wins, Kills, Deaths, Assists;
        internal double WinRate { get { return Games > 0 ? Wins * 100d / Games : 0d; } }
    }

    // Akari v1.5.1 aggregated spells and team-side evidence from confirmed matches.
    // The pinned source treats games within 4h of the latest match as an active
    // session, then follows preceding games while each start is within an 8h gap.
    internal sealed class LeagueHistoryActiveSession
    {
        internal bool Available;
        internal int Games, Wins, Losses;
        private const long LatestWindowMs = 4L * 60 * 60 * 1000;
        private const long AdjacentGapMs = 8L * 60 * 60 * 1000;

        internal static LeagueHistoryActiveSession Calculate(
            IEnumerable<LeaguePlayerMatchSummary> matches, DateTimeOffset now)
        {
            var result = new LeagueHistoryActiveSession();
            var rows = (matches ?? Enumerable.Empty<LeaguePlayerMatchSummary>())
                .Where(m => m != null &&
                    (LeaguePlayerHistoryAnalysis.Outcome(m) == LeagueHistoryOutcome.Win ||
                     LeaguePlayerHistoryAnalysis.Outcome(m) == LeagueHistoryOutcome.Loss) &&
                    (string.IsNullOrWhiteSpace(m.GameType) ||
                     string.Equals(m.GameType, "MATCHED_GAME", StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(m => m.GameCreationEpochMs).ToList();
            if (rows.Count == 0) return result;
            var nowMs = now.ToUnixTimeMilliseconds();
            long lastEnd;
            if (!TryEnd(rows[0], nowMs, out lastEnd) ||
                lastEnd > nowMs || nowMs - lastEnd >= LatestWindowMs)
                return result;
            var first = rows[0];
            foreach (var row in rows)
            {
                if (!string.Equals(row.PuuId, first.PuuId, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(row.SgpServerId, first.SgpServerId, StringComparison.OrdinalIgnoreCase)) break;
                long ended;
                if (!TryEnd(row, nowMs, out ended)) break;
                var gap = lastEnd - row.GameCreationEpochMs;
                if (result.Games > 0 && (gap < 0 || gap > AdjacentGapMs)) break;
                result.Games++;
                if (LeaguePlayerHistoryAnalysis.Outcome(row) == LeagueHistoryOutcome.Win) result.Wins++;
                else result.Losses++;
                lastEnd = ended;
            }
            result.Available = result.Games > 0;
            return result;
        }

        private static bool TryEnd(LeaguePlayerMatchSummary match, long nowMs, out long end)
        {
            end = 0;
            if (match.GameCreationEpochMs < 1262304000000L ||
                match.GameCreationEpochMs > nowMs || match.GameDurationSeconds <= 0 ||
                match.GameDurationSeconds > 24 * 60 * 60) return false;
            end = match.GameCreationEpochMs + match.GameDurationSeconds * 1000L;
            return end >= match.GameCreationEpochMs && end <= nowMs;
        }
    }

    internal sealed class LeagueHistorySourcePreferences
    {
        internal int TotalGames, SpellSamples, FlashOnD, FlashOnF;
        internal int SideSamples, BlueSide, RedSide;

        internal static LeagueHistorySourcePreferences Calculate(IEnumerable<LeaguePlayerMatchSummary> matches)
        {
            var result = new LeagueHistorySourcePreferences();
            foreach (var match in matches ?? Enumerable.Empty<LeaguePlayerMatchSummary>())
            {
                if (match == null || (LeaguePlayerHistoryAnalysis.Outcome(match) != LeagueHistoryOutcome.Win &&
                    LeaguePlayerHistoryAnalysis.Outcome(match) != LeagueHistoryOutcome.Loss) ||
                    (!string.IsNullOrWhiteSpace(match.GameType) &&
                     !string.Equals(match.GameType, "MATCHED_GAME", StringComparison.OrdinalIgnoreCase)))
                    continue;
                result.TotalGames++;
                if (match.SpellIds != null && match.SpellIds.Length == 2 &&
                    match.SpellIds[0] > 0 && match.SpellIds[1] > 0)
                {
                    result.SpellSamples++;
                    if (match.SpellIds[0] == 4) result.FlashOnD++;
                    if (match.SpellIds[1] == 4) result.FlashOnF++;
                }
                if (match.TeamId == 100) { result.SideSamples++; result.BlueSide++; }
                else if (match.TeamId == 200) { result.SideSamples++; result.RedSide++; }
            }
            return result;
        }
    }

    internal sealed class LeagueHistoryChampionBreakdown
    {
        internal int NormalGames, NormalWins, CherryGames, CherryWins, UnknownModeGames;
        internal int CherryFirstPlaces, CherryKnownPlacements, CherryPlacementSum;
        internal int CherryTopHalfFinishes, CherryKnownTopHalfGames;
        internal int NormalStreak, CherryStreak;
        internal LeagueHistoryOutcome NormalStreakOutcome, CherryStreakOutcome;
        internal double? CsPerMinute, DamageShare, DamageTakenShare, GoldShare, KillParticipation;
        internal double? KillDamageEfficiency;
        internal List<LeagueHistoryPositionStat> Positions = new List<LeagueHistoryPositionStat>();
        internal LeagueHistorySourcePreferences Preferences;
        internal LeagueHistoryActiveSession ActiveSession;
        internal double? AverageCherryPlacement { get { return CherryKnownPlacements > 0
            ? (double?)CherryPlacementSum / CherryKnownPlacements : null; } }
    }


    // Pinned Akari 1.5.1 aggregate scoring: no score unless all nine components
    // have evidence from the selected participant and a complete team roster.
    internal sealed class LeagueHistoryAkariScore
    {
        internal int Games;
        internal double Kda, WinRate, Damage, DamageTaken, Healing, Cs, Gold, Participation, Vision;
        internal double Total { get { return Kda + WinRate + Damage + DamageTaken + Healing +
            Cs + Gold + Participation + Vision; } }
        internal bool Outstanding { get { return Games >= 5 && Total >= 6.5; } }
        internal bool Extraordinary { get { return Games >= 8 && Total >= 8; } }

        private static double Linear(double value, double min, double max, double weight)
        {
            return Math.Max(0d, Math.Min(1d, (value - min) / (max - min))) * weight;
        }

        private static double Contribution(double personal, double team, int teamCount)
        {
            return teamCount <= 1 ? 0d : personal / Math.Max(1d, team) * teamCount;
        }

        private static bool Valid(double? value)
        {
            return value.HasValue && value.Value >= 0d &&
                !double.IsNaN(value.Value) && !double.IsInfinity(value.Value);
        }

        // The pinned source scores each participant separately. Use the original
        // nullable roster stats, not the scoreboard's display-zero fallbacks.
        internal static LeagueHistoryAkariScore CalculateSingle(
            LeaguePlayerMatchSummary match, LeaguePlayerMatchParticipant player,
            IEnumerable<LeagueMatchTeamScore> teams, bool cherry)
        {
            if (match == null || player == null || match.GameId <= 0 || match.GameDurationSeconds <= 0 ||
                !string.Equals(match.GameType, "MATCHED_GAME", StringComparison.OrdinalIgnoreCase) ||
                !match.RosterIdentitiesComplete || match.ParticipantRoster == null ||
                match.ParticipantRoster.Length < 2 || match.ParticipantRoster.Length > 20 ||
                player.ParticipantId <= 0) return null;
            var members = match.ParticipantRoster.Where(p => p != null &&
                p.ParticipantId == player.ParticipantId).Take(2).ToList();
            if (members.Count != 1) return null;
            var self = members[0];
            if (!self.ParticipantResolved || !self.StatisticsAvailable ||
                self.Kills < 0 || self.Deaths < 0 || self.Assists < 0 || self.CreepScore < 0 ||
                self.TeamId != player.TeamId ||
                (cherry && self.PlayerSubteamId != player.PlayerSubteamId) ||
                (!string.IsNullOrWhiteSpace(self.PuuId) && !string.IsNullOrWhiteSpace(player.PuuId) &&
                 !string.Equals(self.PuuId, player.PuuId, StringComparison.OrdinalIgnoreCase)))
                return null;
            var groupId = LeagueCherryTeams.GroupId(player, cherry);
            var matching = (teams ?? Enumerable.Empty<LeagueMatchTeamScore>())
                .Where(team => team != null && team.TeamId == groupId).Take(2).ToList();
            if (groupId <= 0 || matching.Count != 1 || !matching[0].Win.HasValue)
                return null;
            var rosterOutcome = LeaguePlayerHistoryAnalysis.Outcome(self);
            if (rosterOutcome != LeagueHistoryOutcome.Unknown &&
                rosterOutcome != (matching[0].Win.Value
                    ? LeagueHistoryOutcome.Win : LeagueHistoryOutcome.Loss))
                return null;
            var candidate = new LeaguePlayerMatchSummary {
                GameId = match.GameId, GameType = match.GameType,
                GameDurationSeconds = match.GameDurationSeconds,
                ParticipantId = self.ParticipantId, TeamId = self.TeamId,
                PlayerSubteamId = self.PlayerSubteamId,
                ParticipantResolved = true, StatisticsAvailable = true,
                WinResult = matching[0].Win.Value ? "win" : "loss",
                Kills = self.Kills, Deaths = self.Deaths, Assists = self.Assists,
                CreepScore = self.CreepScore, ParticipantRoster = match.ParticipantRoster
            };
            return Calculate(new[] { candidate });
        }

        internal static LeagueHistoryAkariScore Calculate(IEnumerable<LeaguePlayerMatchSummary> matches)
        {
            var included = new List<LeaguePlayerMatchSummary>();
            var sums = new double[7];
            foreach (var match in matches ?? Enumerable.Empty<LeaguePlayerMatchSummary>())
            {
                if (LeaguePlayerHistoryAnalysis.Outcome(match) != LeagueHistoryOutcome.Win &&
                    LeaguePlayerHistoryAnalysis.Outcome(match) != LeagueHistoryOutcome.Loss)
                    continue;
                if (match.ParticipantId <= 0 || match.GameDurationSeconds <= 0 ||
                    match.ParticipantRoster == null || match.ParticipantRoster.Length == 0) continue;
                var roster = match.ParticipantRoster;
                var hasSubteam = match.PlayerSubteamId.HasValue && match.PlayerSubteamId.Value > 0;
                if (!hasSubteam && (match.TeamId <= 0 || roster.Any(p => p != null &&
                    p.PlayerSubteamId.HasValue && p.PlayerSubteamId.Value > 0))) continue;
                var self = roster.FirstOrDefault(p => p != null && p.ParticipantId == match.ParticipantId);
                if (self == null || (hasSubteam ? self.PlayerSubteamId != match.PlayerSubteamId :
                    self.TeamId != match.TeamId) || roster.Count(p => p != null &&
                    p.ParticipantId == match.ParticipantId) != 1) continue;
                var members = roster.Where(p => p != null && (hasSubteam ?
                    p.PlayerSubteamId == match.PlayerSubteamId : p.TeamId == match.TeamId)).ToList();
                if (members.Count == 0 || members.Count > 5 ||
                    !members.Contains(self) || members.Any(p => !p.StatisticsAvailable ||
                    !Valid(p.DamageDealtToChampions) || !Valid(p.DamageTaken) ||
                    !Valid(p.GoldEarned) || !Valid(p.VisionScore)) ||
                    !Valid(self.TotalHeal))
                    continue;
                double damage = members.Sum(p => p.DamageDealtToChampions.Value);
                double taken = members.Sum(p => p.DamageTaken.Value);
                double gold = members.Sum(p => p.GoldEarned.Value);
                double vision = members.Sum(p => p.VisionScore.Value);
                var n = members.Count;
                var participation = ((long)self.Kills + self.Assists) /
                    (double)Math.Max(1L, members.Sum(p => (long)p.Kills));
                var csPerMinute = match.CreepScore * 60d / match.GameDurationSeconds;
                var healing = self.TotalHeal.Value / Math.Max(1d, taken / n);
                var individual = new[]
                {
                    Linear(Contribution(self.DamageDealtToChampions.Value, damage, n), 1d, 2d, 3d),
                    Linear(Contribution(self.DamageTaken.Value, taken, n), 1d, 2d, 2d),
                    Linear(healing, .2d, n == 1 ? 1d : 1.4d, 2d),
                    Linear(csPerMinute, 5d, 10d, 2d),
                    Linear(Contribution(self.GoldEarned.Value, gold, n), 1d, 1.5d, 2d),
                    Linear(participation, .3d, 1d, 2d),
                    Linear(Contribution(self.VisionScore.Value, vision, n), 1d, 2d, 2d)
                };
                for (int i = 0; i < sums.Length; i++) sums[i] += individual[i];
                included.Add(match);
            }
            if (included.Count == 0) return null;
            var score = new LeagueHistoryAkariScore { Games = included.Count };
            var count = (double)included.Count;
            score.Damage = sums[0] / count;
            score.DamageTaken = sums[1] / count;
            score.Healing = sums[2] / count;
            score.Cs = sums[3] / count;
            score.Gold = sums[4] / count;
            score.Participation = sums[5] / count;
            score.Vision = sums[6] / count;
            double kda = (included.Sum(p => (long)p.Kills) + included.Sum(p => (long)p.Assists)) /
                (double)Math.Max(1L, included.Sum(p => (long)p.Deaths));
            score.Kda = Math.Min(1d, Math.Sqrt(Math.Max(0d, kda - 2d)) * 3d / 7d);
            score.WinRate = Linear(included.Count(p =>
                LeaguePlayerHistoryAnalysis.Outcome(p) == LeagueHistoryOutcome.Win) / count, .5d, 1d, 1d);
            return score;
        }
    }


    // Source-aligned five-role distribution, derived only from the already loaded match snapshot.
    internal sealed class LeagueHistoryPositionChart : Control
    {
        private static readonly string[] Roles = { "TOP", "JUNGLE", "MIDDLE", "BOTTOM", "UTILITY" };
        private static readonly Color[] Colors = {
            Color.FromArgb(224, 107, 107), Color.FromArgb(85, 168, 121),
            Color.FromArgb(215, 168, 77), Color.FromArgb(93, 142, 214),
            Color.FromArgb(155, 121, 198)
        };
        private readonly UiTextCatalog _ui;
        private List<LeagueHistoryPositionStat> _positions = new List<LeagueHistoryPositionStat>();

        internal LeagueHistoryPositionChart(UiTextCatalog ui)
        {
            _ui = ui;
            Dock = DockStyle.Fill;
            BackColor = FacmDesignSystem.Surface;
            ForeColor = FacmDesignSystem.Text;
            AccessibleName = ui.Get(UiTextKeys.LeaguePlayerAnalysisPositions);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        internal static List<LeagueHistoryPositionStat> Project(IEnumerable<LeagueHistoryPositionStat> positions)
        {
            return (positions ?? Enumerable.Empty<LeagueHistoryPositionStat>())
                .Where(p => p != null && p.Games > 0 && Roles.Contains(p.Position))
                .GroupBy(p => p.Position, StringComparer.Ordinal)
                .Select(g => g.OrderByDescending(p => p.Games).First())
                .OrderByDescending(p => p.Games).ThenBy(p => Array.IndexOf(Roles, p.Position))
                .ToList();
        }

        internal void SetPositions(IEnumerable<LeagueHistoryPositionStat> positions)
        {
            _positions = Project(positions);
            var total = _positions.Sum(p => (long)p.Games);
            AccessibleDescription = string.Join(Environment.NewLine, _positions.Select(p =>
                LeaguePlayerHistoryAnalysis.PositionName(_ui, p.Position) + ": " +
                p.Games.ToString(CultureInfo.CurrentCulture) + " · " +
                (p.Games * 100d / total).ToString("0", CultureInfo.CurrentCulture) + "%"));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_positions.Count == 0) return;
            var bounds = ClientRectangle;
            if (bounds.Width < 130 || bounds.Height < 120) return;
            var sideBySide = bounds.Width >= 390;
            var diameter = Math.Min(192, Math.Min(
                sideBySide ? bounds.Width / 2 - 20 : bounds.Width - 30,
                sideBySide ? bounds.Height - 30 : bounds.Height - 170));
            if (diameter < 56) return;
            var circle = new Rectangle(sideBySide ? 12 : (bounds.Width - diameter) / 2,
                sideBySide ? (bounds.Height - diameter) / 2 : 12, diameter, diameter);
            var total = _positions.Sum(p => (long)p.Games);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var start = -90f;
            for (var i = 0; i < _positions.Count; i++)
            {
                var sweep = i == _positions.Count - 1 ? 270f - start :
                    (float)(_positions[i].Games * 360d / total);
                using (var brush = new SolidBrush(Colors[Array.IndexOf(Roles, _positions[i].Position)]))
                    e.Graphics.FillPie(brush, circle, start, sweep);
                start += sweep;
            }
            var inner = new Rectangle(circle.X + diameter * 29 / 100,
                circle.Y + diameter * 29 / 100, diameter * 42 / 100, diameter * 42 / 100);
            using (var background = new SolidBrush(BackColor))
                e.Graphics.FillEllipse(background, inner);
            TextRenderer.DrawText(e.Graphics, total.ToString(CultureInfo.CurrentCulture),
                Font, inner, ForeColor, TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            var left = sideBySide ? circle.Right + 16 : 14;
            var top = sideBySide ? Math.Max(10, (bounds.Height - _positions.Count * 31) / 2) :
                circle.Bottom + 12;
            var available = Math.Max(0, bounds.Right - left - 12);
            for (var i = 0; i < _positions.Count; i++)
            {
                var role = _positions[i];
                var y = top + i * 31;
                if (y + 25 > bounds.Bottom) break;
                using (var brush = new SolidBrush(Colors[Array.IndexOf(Roles, role.Position)]))
                    e.Graphics.FillRectangle(brush, left, y + 8, 10, 10);
                var label = LeaguePlayerHistoryAnalysis.PositionName(_ui, role.Position) +
                    "  " + role.Games.ToString(CultureInfo.CurrentCulture) + " · " +
                    (role.Games * 100d / total).ToString("0", CultureInfo.CurrentCulture) + "%";
                TextRenderer.DrawText(e.Graphics, label, Font,
                    new Rectangle(left + 17, y, Math.Max(0, available - 17), 26),
                    ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                    TextFormatFlags.NoPrefix);
            }
        }
    }

    internal static class LeagueOngoingPlayerTagProjection
    {
        // Pinned v1.5.1 player-card thresholds, evaluated only from the loaded history owner.
        internal static IReadOnlyList<string> Project(LeaguePlayerMatchPage history,
            LeagueDynamicMessageOptions options = null, double? earlyGankAverage = null,
            bool currentJungler = false, bool? isPrivate = null)
        {
            var tags = new List<string>();
            options = options ?? new LeagueDynamicMessageOptions();
            if (options.ShowPrivacyTag && isPrivate == true)
                tags.Add(LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.OngoingPrivacyPrivate));
            if (history == null || history.Matches == null || history.Matches.Count == 0) return tags;
            var source = history.Matches.Where(m => m != null && m.GameId > 0)
                .Take(LeaguePlayerDataService.MaximumMatchCount).ToArray();
            if (source.Length == 0) return tags;
            var analysis = LeaguePlayerHistoryAnalysis.Calculate(source);
            if (options.ShowWinningStreakTag && analysis.Streak >= 3 && analysis.StreakOutcome == LeagueHistoryOutcome.Win)
                tags.Add(LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.OngoingWinStreak)
                    .Replace("{0}", analysis.Streak.ToString(CultureInfo.InvariantCulture)));
            if (options.ShowLosingStreakTag && analysis.Streak >= 3 && analysis.StreakOutcome == LeagueHistoryOutcome.Loss)
                tags.Add(LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.OngoingLossStreak)
                    .Replace("{0}", analysis.Streak.ToString(CultureInfo.InvariantCulture)));
            if (options.ShowWinRateTeamTag && analysis.Wins + analysis.Losses >= 16 &&
                (double)analysis.Wins / (analysis.Wins + analysis.Losses) >= 0.85)
                tags.Add(LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.OngoingHighWinRate));
            var soloKills = source.AsEnumerable()
                .Where(m => m != null && m.SoloKills.HasValue && m.SoloKills.Value >= 0 &&
                    (LeaguePlayerHistoryAnalysis.Outcome(m) == LeagueHistoryOutcome.Win ||
                     LeaguePlayerHistoryAnalysis.Outcome(m) == LeagueHistoryOutcome.Loss))
                .Select(m => m.SoloKills.Value).ToArray();
            if (options.ShowSoloKillsTag && soloKills.Length > 0 && soloKills.Average() > 0)
                tags.Add(LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.OngoingSoloKills)
                    .Replace("{0}", soloKills.Average().ToString("0.0", CultureInfo.InvariantCulture)));
            if (options.ShowSuspiciousFlashPositionTag && analysis.Preferences != null && analysis.Preferences.FlashOnD > 0 &&
                analysis.Preferences.FlashOnF > 0)
                tags.Add(LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.OngoingMixedFlash));
            if (options.ShowAverageTeamDamageTag)
                AddPercent(tags, LeagueEfficiencyUiTextKeys.DynamicDamage, analysis.DamageShare);
            if (options.ShowAverageTeamDamageTakenTag)
                AddPercent(tags, LeagueEfficiencyUiTextKeys.DynamicTaken, analysis.DamageTakenShare);
            if (options.ShowAverageTeamGoldTag)
                AddPercent(tags, LeagueEfficiencyUiTextKeys.DynamicGold, analysis.GoldShare);
            if (options.ShowAverageCsPerMinuteTag)
                AddNumber(tags, LeagueEfficiencyUiTextKeys.DynamicCs, analysis.CsPerMinute, 1000);
            var played = source.Where(m => LeaguePlayerHistoryAnalysis.Outcome(m) == LeagueHistoryOutcome.Win ||
                LeaguePlayerHistoryAnalysis.Outcome(m) == LeagueHistoryOutcome.Loss).ToArray();
            if (options.ShowAverageDamageGoldEfficiencyTag)
                AddPercent(tags, LeagueEfficiencyUiTextKeys.DynamicEfficiency,
                    KnownMean(played.Select(m => m.DamageGoldEfficiency), 100), 100);
            if (options.ShowEasyGankTag)
            {
                var gankLabel = LeagueEarlyJungleDeathAnalysis.Classify(earlyGankAverage, currentJungler);
                if (gankLabel != null) tags.Add(LeagueEfficiencyText.Get(null, gankLabel));
            }
            if (options.ShowAverageKillDamageEfficiencyTag)
            {
                var efficiency = analysis.KillDamageEfficiency;
                if (efficiency > 1.35)
                    tags.Add(LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.OngoingKillDamageHigh));
                else if (efficiency < 0.65)
                    tags.Add(LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.OngoingKillDamageLow));
            }
            if (options.ShowAverageEnemyMissingPingsTag)
                AddNumber(tags, LeagueEfficiencyUiTextKeys.OngoingMissingPings,
                    KnownMean(played.Select(m => m.EnemyMissingPings), 10000, true), 10000);
            if (options.ShowAverageVisionScoreTag)
                AddNumber(tags, LeagueEfficiencyUiTextKeys.DynamicVision,
                    KnownMean(played.Select(m => m.VisionScore), 10000), 10000);
            if (analysis.AkariScore != null)
            {
                if (options.ShowGreatPerformanceTag && analysis.AkariScore.Extraordinary)
                    tags.Add(LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.OngoingExtraordinaryPerformance));
                else if (options.ShowGreatPerformanceTag && analysis.AkariScore.Outstanding)
                    tags.Add(LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.OngoingGreatPerformance));
                if (options.ShowAkariScoreTag)
                    tags.Add(LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.OngoingAkariScore) + " " +
                        analysis.AkariScore.Total.ToString("0.00", CultureInfo.InvariantCulture));
            }
            return tags;
        }

        // Pinned single/summary.ts: kill share divided by champion-damage share.
        // Incomplete team evidence cannot be used to classify a player's efficiency.
        internal static double? KillDamageEfficiency(LeaguePlayerMatchSummary match)
        {
            if (match == null || !match.ParticipantResolved || !match.StatisticsAvailable ||
                match.ParticipantId <= 0 || match.Kills < 0 || match.ParticipantRoster == null ||
                match.ParticipantRoster.Length > 20) return null;
            var cherry = LeagueCherryTeams.IsCherry(match.GameMode);
            var groupId = LeagueCherryTeams.GroupId(match, cherry);
            if (groupId <= 0) return null;
            var members = match.ParticipantRoster.Where(p => p != null &&
                LeagueCherryTeams.GroupId(p, cherry) == groupId).ToArray();
            if (members.Length != (cherry ? 2 : 5) ||
                members.Select(p => p.ParticipantId).Distinct().Count() != members.Length ||
                members.Select(p => p.PuuId).Distinct(StringComparer.Ordinal).Count() != members.Length ||
                members.Any(p => p.ParticipantId <= 0 || string.IsNullOrEmpty(p.PuuId) ||
                    !p.StatisticsAvailable || p.Kills < 0 || p.Kills > 200 ||
                    !p.DamageDealtToChampions.HasValue || double.IsNaN(p.DamageDealtToChampions.Value) ||
                    double.IsInfinity(p.DamageDealtToChampions.Value) ||
                    p.DamageDealtToChampions.Value < 0 || p.DamageDealtToChampions.Value > 100000000))
                return null;
            var self = members.SingleOrDefault(p => p.ParticipantId == match.ParticipantId);
            if (self == null || self.Kills != match.Kills ||
                (match.DamageDealtToChampions.HasValue &&
                    match.DamageDealtToChampions != self.DamageDealtToChampions) ||
                (!string.IsNullOrEmpty(match.PuuId) && self.PuuId != match.PuuId))
                return null;
            var kills = members.Sum(p => p.Kills);
            var damage = members.Sum(p => p.DamageDealtToChampions.Value);
            if (kills == 0 || damage == 0) return 1;
            var share = self.DamageDealtToChampions.Value / damage;
            var result = self.Kills / (double)kills / (share == 0 ? 1 : share);
            return double.IsNaN(result) || double.IsInfinity(result) || result > 1000
                ? (double?)null : result;
        }

        internal static double? CompleteKillDamageEfficiency(IEnumerable<LeaguePlayerMatchSummary> matches)
        {
            var samples = (matches ?? Enumerable.Empty<LeaguePlayerMatchSummary>())
                .Select(KillDamageEfficiency).ToArray();
            return samples.Length == 0 || samples.Any(v => !v.HasValue ||
                double.IsNaN(v.Value) || double.IsInfinity(v.Value) || v.Value < 0 || v.Value > 1000)
                ? (double?)null : samples.Average(v => v.Value);
        }

        private static double? KnownMean(IEnumerable<double?> values, double max, bool requireAll = false)
        {
            var supplied = values.ToArray();
            var known = supplied.Where(v => v.HasValue && !double.IsNaN(v.Value) &&
                !double.IsInfinity(v.Value) && v.Value >= 0 && v.Value <= max)
                .Select(v => v.Value).ToArray();
            return known.Length == 0 || requireAll && known.Length != supplied.Length
                ? (double?)null : known.Average();
        }

        private static void AddPercent(List<string> tags, string key, double? ratio, double max = 1)
        {
            if (!ratio.HasValue || double.IsNaN(ratio.Value) || double.IsInfinity(ratio.Value) ||
                ratio.Value < 0 || ratio.Value > max) return;
            tags.Add(LeagueEfficiencyText.Get(null, key) + " " +
                (ratio.Value * 100).ToString("0", CultureInfo.InvariantCulture) + "%");
        }

        private static void AddNumber(List<string> tags, string key, double? value, double max)
        {
            if (!value.HasValue || double.IsNaN(value.Value) || double.IsInfinity(value.Value) ||
                value.Value < 0 || value.Value > max) return;
            tags.Add(LeagueEfficiencyText.Get(null, key) + " " +
                value.Value.ToString("0.0", CultureInfo.InvariantCulture));
        }
    }

    internal sealed class LeaguePlayerHistoryAnalysis
    {
        internal int Loaded, Wins, Losses, Remakes, Aborts, Unknowns, Other;
        internal int Streak;
        internal LeagueHistoryOutcome StreakOutcome;
        internal double? Kills, Deaths, Assists, CsPerMinute, DamageShare, GoldShare;
        internal double? KillParticipation, DamageTakenShare, KillDamageEfficiency;
        internal double? RecentFiveWinRate, PreviousFiveWinRate;
        internal LeagueHistoryAkariScore AkariScore;
        internal LeagueHistoryChampionBreakdown OverallModeBreakdown;
        internal LeagueHistorySourcePreferences Preferences;
        internal LeagueHistoryActiveSession ActiveSession;
        internal List<LeagueHistoryPositionStat> Positions = new List<LeagueHistoryPositionStat>();
        internal List<LeaguePlayerChampionStat> Champions = new List<LeaguePlayerChampionStat>();
        internal List<LeaguePlayerChampionStat> AllChampions = new List<LeaguePlayerChampionStat>();
        internal Dictionary<int, LeagueHistoryAkariScore> ChampionScores =
            new Dictionary<int, LeagueHistoryAkariScore>();
        internal Dictionary<int, LeagueHistoryChampionBreakdown> ChampionBreakdowns =
            new Dictionary<int, LeagueHistoryChampionBreakdown>();

        internal static LeagueHistoryOutcome Outcome(LeaguePlayerMatchSummary m)
        {
            if (m == null || !m.ParticipantResolved)
                return LeagueHistoryOutcome.Unknown;
            var result = (m.WinResult ?? "").Trim().ToLowerInvariant();
            if (result == "remake") return LeagueHistoryOutcome.Remake;
            if (result == "abort") return LeagueHistoryOutcome.Abort;
            if (!m.StatisticsAvailable) return LeagueHistoryOutcome.Unknown;
            if (result == "win") return LeagueHistoryOutcome.Win;
            if (result == "loss") return LeagueHistoryOutcome.Loss;
            return LeagueHistoryOutcome.Unknown;
        }

        internal static List<LeaguePlayerMatchSummary> LoadedMatches(IEnumerable<LeaguePlayerMatchSummary> matches)
        {
            if (matches == null) return new List<LeaguePlayerMatchSummary>();
            return matches.Where(m => m != null)
                .GroupBy(m => (m.SgpServerId ?? "") + ":" + m.GameId.ToString(CultureInfo.InvariantCulture),
                    StringComparer.Ordinal)
                .Select(g => g.OrderByDescending(m => m.StatisticsAvailable && m.ParticipantResolved).First())
                .OrderByDescending(m => m.GameCreationLocal).ToList();
        }

        internal static LeaguePlayerHistoryAnalysis Calculate(IEnumerable<LeaguePlayerMatchSummary> matches)
        {
            var result = new LeaguePlayerHistoryAnalysis();
            if (matches == null) return result;
            var rows = LoadedMatches(matches);
            result.Loaded = rows.Count;
            var played = new List<LeaguePlayerMatchSummary>();
            foreach (var m in rows)
            {
                if (!string.IsNullOrWhiteSpace(m.GameType) &&
                    !string.Equals(m.GameType, "MATCHED_GAME", StringComparison.OrdinalIgnoreCase))
                {
                    result.Other++;
                    continue;
                }
                switch (Outcome(m))
                {
                    case LeagueHistoryOutcome.Win: result.Wins++; played.Add(m); break;
                    case LeagueHistoryOutcome.Loss: result.Losses++; played.Add(m); break;
                    case LeagueHistoryOutcome.Remake: result.Remakes++; break;
                    case LeagueHistoryOutcome.Abort: result.Aborts++; break;
                    default: result.Unknowns++; break;
                }
            }
            result.Preferences = LeagueHistorySourcePreferences.Calculate(played);
            result.ActiveSession = LeagueHistoryActiveSession.Calculate(played, DateTimeOffset.UtcNow);
            result.AkariScore = LeagueHistoryAkariScore.Calculate(played);
            result.OverallModeBreakdown = BuildModeBreakdown(played);
            result.Kills = Mean(played.Select(m => (double?)m.Kills));
            result.Deaths = Mean(played.Select(m => (double?)m.Deaths));
            result.Assists = Mean(played.Select(m => (double?)m.Assists));
            result.CsPerMinute = Mean(played.Where(m => m.GameDurationSeconds > 0)
                .Select(m => (double?)m.CreepScore * 60d / m.GameDurationSeconds));
            result.DamageShare = Mean(played.Select(m => m.ChampionDamageShare));
            result.GoldShare = Mean(played.Select(m => m.GoldShare));
            result.KillParticipation = Mean(played.Select(m => m.KillParticipation));
            result.DamageTakenShare = Mean(played.Select(m => m.DamageTakenShare));
            result.KillDamageEfficiency = LeagueOngoingPlayerTagProjection.CompleteKillDamageEfficiency(played);
            result.Positions = BuildPositions(played);
            var dated = played.Where(m => m.GameCreationLocal != DateTime.MinValue)
                .OrderByDescending(m => m.GameCreationLocal).ToList();
            if (dated.Count >= 10)
            {
                result.RecentFiveWinRate = dated.Take(5).Count(m => Outcome(m) == LeagueHistoryOutcome.Win) * 20d;
                result.PreviousFiveWinRate = dated.Skip(5).Take(5)
                    .Count(m => Outcome(m) == LeagueHistoryOutcome.Win) * 20d;
            }
            var championGroups = played.Where(m => m.ChampionId > 0).GroupBy(m => m.ChampionId).ToList();
            foreach (var group in championGroups)
            {
                result.ChampionScores[group.Key] = LeagueHistoryAkariScore.Calculate(group);
                var breakdown = BuildModeBreakdown(group);
                breakdown.Preferences = LeagueHistorySourcePreferences.Calculate(group);
                breakdown.ActiveSession = LeagueHistoryActiveSession.Calculate(group, DateTimeOffset.UtcNow);
                breakdown.Positions = BuildPositions(group);
                breakdown.CsPerMinute = Mean(group.Where(m => m.GameDurationSeconds > 0)
                    .Select(m => (double?)m.CreepScore * 60d / m.GameDurationSeconds));
                breakdown.DamageShare = Mean(group.Select(m => m.ChampionDamageShare));
                breakdown.DamageTakenShare = Mean(group.Select(m => m.DamageTakenShare));
                breakdown.GoldShare = Mean(group.Select(m => m.GoldShare));
                breakdown.KillParticipation = Mean(group.Select(m => m.KillParticipation));
                breakdown.KillDamageEfficiency = LeagueOngoingPlayerTagProjection.CompleteKillDamageEfficiency(group);
                result.ChampionBreakdowns[group.Key] = breakdown;
            }
            result.AllChampions = championGroups.Select(g => new LeaguePlayerChampionStat {
                    ChampionId = g.Key, ChampionName = g.Select(m => m.ChampionName)
                        .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)),
                    Games = g.Count(), Wins = g.Count(m => Outcome(m) == LeagueHistoryOutcome.Win),
                    Kills = g.Sum(m => m.Kills), Deaths = g.Sum(m => m.Deaths),
                    Assists = g.Sum(m => m.Assists)
                }).OrderByDescending(c => c.Games).ThenBy(c => c.ChampionId).ToList();
            result.Champions = result.AllChampions.Take(5).ToList();
            foreach (var m in rows)
            {
                if (m.GameCreationLocal == DateTime.MinValue) break;
                var outcome = Outcome(m);
                if (outcome != LeagueHistoryOutcome.Win && outcome != LeagueHistoryOutcome.Loss) break;
                if (result.Streak == 0) result.StreakOutcome = outcome;
                if (result.StreakOutcome != outcome) break;
                result.Streak++;
            }
            return result;
        }

        private static List<LeagueHistoryPositionStat> BuildPositions(IEnumerable<LeaguePlayerMatchSummary> matches)
        {
            return matches.Select(m => new { Match = m, Position = NormalizePosition(m.Position) })
                .Where(row => row.Position != null).GroupBy(row => row.Position, StringComparer.Ordinal)
                .Select(g => new LeagueHistoryPositionStat {
                    Position = g.Key, Games = g.Count(),
                    Wins = g.Count(row => Outcome(row.Match) == LeagueHistoryOutcome.Win),
                    Kills = g.Sum(row => row.Match.Kills), Deaths = g.Sum(row => row.Match.Deaths),
                    Assists = g.Sum(row => row.Match.Assists)
                }).OrderByDescending(s => s.Games).ThenBy(s => s.Position, StringComparer.Ordinal).ToList();
        }

        // Source all/normal/CHERRY aggregates; never invent placement evidence.
        internal static LeagueHistoryChampionBreakdown BuildModeBreakdown(
            IEnumerable<LeaguePlayerMatchSummary> matches)
        {
            var result = new LeagueHistoryChampionBreakdown();
            var rows = (matches ?? Enumerable.Empty<LeaguePlayerMatchSummary>())
                .Where(m => Outcome(m) == LeagueHistoryOutcome.Win ||
                    Outcome(m) == LeagueHistoryOutcome.Loss)
                .OrderByDescending(m => m.GameCreationLocal).ToList();
            foreach (var match in rows)
            {
                if (string.IsNullOrWhiteSpace(match.GameMode))
                {
                    result.UnknownModeGames++;
                    continue;
                }
                if (!LeagueCherryTeams.IsCherry(match.GameMode))
                {
                    result.NormalGames++;
                    if (Outcome(match) == LeagueHistoryOutcome.Win) result.NormalWins++;
                    continue;
                }
                result.CherryGames++;
                if (Outcome(match) == LeagueHistoryOutcome.Win) result.CherryWins++;
                var placement = LeagueCherryTeams.ValidPlacement(match.SubteamPlacement);
                if (!placement.HasValue) continue;
                result.CherryKnownPlacements++;
                result.CherryPlacementSum += placement.Value;
                if (placement.Value == 1) result.CherryFirstPlaces++;
                var teamCount = ReliableCherryTeamCount(match);
                if (!teamCount.HasValue) continue;
                result.CherryKnownTopHalfGames++;
                if (placement.Value <= teamCount.Value / 2) result.CherryTopHalfFinishes++;
            }
            result.NormalStreak = ModeStreak(rows.Where(m => !string.IsNullOrWhiteSpace(m.GameMode) &&
                !LeagueCherryTeams.IsCherry(m.GameMode)), out result.NormalStreakOutcome);
            result.CherryStreak = ModeStreak(rows.Where(m => LeagueCherryTeams.IsCherry(m.GameMode)),
                out result.CherryStreakOutcome);
            return result;
        }

        private static int ModeStreak(IEnumerable<LeaguePlayerMatchSummary> rows,
            out LeagueHistoryOutcome outcome)
        {
            outcome = LeagueHistoryOutcome.Unknown;
            var count = 0;
            string owner = null, region = null;
            foreach (var match in rows)
            {
                if (match.GameCreationLocal == DateTime.MinValue) break;
                if (count == 0)
                {
                    owner = match.PuuId;
                    region = match.SgpServerId;
                }
                else if (!string.Equals(owner, match.PuuId, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(region, match.SgpServerId, StringComparison.OrdinalIgnoreCase))
                    break;
                var current = Outcome(match);
                if (outcome == LeagueHistoryOutcome.Unknown) outcome = current;
                if (current != outcome) break;
                count++;
            }
            return count;
        }

        private static int? ReliableCherryTeamCount(LeaguePlayerMatchSummary match)
        {
            var roster = match.ParticipantRoster;
            if (!match.RosterIdentitiesComplete || roster == null || roster.Length < 4 ||
                roster.Any(p => p == null || !p.PlayerSubteamId.HasValue || p.PlayerSubteamId.Value <= 0 ||
                    !p.SubteamPlacement.HasValue || p.SubteamPlacement.Value <= 0)) return null;
            var groups = roster.GroupBy(p => p.PlayerSubteamId.Value).ToList();
            if (groups.Count < 2 || !groups.Any(g => g.Key == match.PlayerSubteamId) ||
                groups.Any(g => g.Select(p => p.SubteamPlacement.Value).Distinct().Count() != 1)) return null;
            var self = roster.Where(p => p.ParticipantId == match.ParticipantId).ToList();
            if (self.Count != 1 || self[0].PlayerSubteamId != match.PlayerSubteamId ||
                self[0].SubteamPlacement != match.SubteamPlacement) return null;
            return groups.Count;
        }

        private static string NormalizePosition(string raw)
        {
            switch ((raw ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "TOP": return "TOP";
                case "JUNGLE": return "JUNGLE";
                case "MIDDLE":
                case "MID": return "MIDDLE";
                case "BOTTOM":
                case "BOT": return "BOTTOM";
                case "UTILITY":
                case "SUPPORT": return "UTILITY";
                default: return null;
            }
        }

        private static double? Mean(IEnumerable<double?> values)
        {
            var known = values.Where(v => v.HasValue && !double.IsNaN(v.Value) &&
                !double.IsInfinity(v.Value)).Select(v => v.Value).ToList();
            return known.Count == 0 ? (double?)null : known.Average();
        }

        internal static string OutcomeText(UiTextCatalog ui, LeaguePlayerMatchSummary match)
        {
            switch (Outcome(match))
            {
                case LeagueHistoryOutcome.Win: return ui.Get(UiTextKeys.LeaguePlayerWin);
                case LeagueHistoryOutcome.Loss: return ui.Get(UiTextKeys.LeaguePlayerLoss);
                case LeagueHistoryOutcome.Remake: return ui.Get(UiTextKeys.LeaguePlayerRemake);
                case LeagueHistoryOutcome.Abort: return ui.Get(UiTextKeys.LeaguePlayerAbort);
                default: return ui.Get(UiTextKeys.LeaguePlayerUnknown);
            }
        }

        private static string Number(double? v, bool fraction = false)
        {
            return v.HasValue ? (v.Value * (fraction ? 100d : 1d))
                .ToString("0.0", CultureInfo.CurrentCulture) + (fraction ? "%" : "") : "--";
        }

        internal static string PositionName(UiTextCatalog ui, string position)
        {
            var key = position == "TOP" ? UiTextKeys.LeaguePlayerAnalysisPositionTop :
                position == "JUNGLE" ? UiTextKeys.LeaguePlayerAnalysisPositionJungle :
                position == "MIDDLE" ? UiTextKeys.LeaguePlayerAnalysisPositionMiddle :
                position == "BOTTOM" ? UiTextKeys.LeaguePlayerAnalysisPositionBottom :
                UiTextKeys.LeaguePlayerAnalysisPositionUtility;
            return ui.Get(key);
        }

        private static void AppendRating(List<string> lines, UiTextCatalog ui,
            LeagueHistoryAkariScore score, int eligibleGames)
        {
            if (score == null)
            {
                lines.Add(ui.Get(UiTextKeys.LeaguePlayerAnalysisAkariUnavailable));
                return;
            }
            lines.Add(string.Format(CultureInfo.CurrentCulture,
                ui.Get(UiTextKeys.LeaguePlayerAnalysisAkariTotal),
                score.Total.ToString("0.00", CultureInfo.CurrentCulture), score.Games,
                eligibleGames, score.Extraordinary ?
                    ui.Get(UiTextKeys.LeaguePlayerAnalysisAkariExtraordinary) :
                    score.Outstanding ? ui.Get(UiTextKeys.LeaguePlayerAnalysisAkariOutstanding) :
                    ui.Get(UiTextKeys.LeaguePlayerAnalysisAkariNormal)));
            var keys = new[] { UiTextKeys.LeaguePlayerAnalysisAkariKda,
                UiTextKeys.LeaguePlayerAnalysisAkariWinRate, UiTextKeys.LeaguePlayerAnalysisAkariDamage,
                UiTextKeys.LeaguePlayerAnalysisAkariDamageTaken, UiTextKeys.LeaguePlayerAnalysisAkariHealing,
                UiTextKeys.LeaguePlayerAnalysisAkariCs, UiTextKeys.LeaguePlayerAnalysisAkariGold,
                UiTextKeys.LeaguePlayerAnalysisAkariParticipation,
                UiTextKeys.LeaguePlayerAnalysisAkariVision };
            var values = new[] { score.Kda, score.WinRate, score.Damage,
                score.DamageTaken, score.Healing, score.Cs, score.Gold,
                score.Participation, score.Vision };
            var maxima = new[] { 1, 1, 3, 2, 2, 2, 2, 2, 2 };
            for (var i = 0; i < keys.Length; i++)
                lines.Add(string.Format(CultureInfo.CurrentCulture,
                    ui.Get(UiTextKeys.LeaguePlayerAnalysisAkariPart),
                    ui.Get(keys[i]), values[i].ToString("0.00", CultureInfo.CurrentCulture), maxima[i]));
        }

        internal static string ActiveSessionLine(UiTextCatalog ui, LeagueHistoryActiveSession session)
        {
            return string.Format(CultureInfo.CurrentCulture,
                ui.Get(UiTextKeys.LeaguePlayerAnalysisActiveSession),
                session != null && session.Available ? session.Wins.ToString(CultureInfo.CurrentCulture) : "--",
                session != null && session.Available ? session.Losses.ToString(CultureInfo.CurrentCulture) : "--",
                session != null && session.Available ? session.Games.ToString(CultureInfo.CurrentCulture) : "0");
        }

        internal static IEnumerable<string> PreferenceLines(UiTextCatalog ui,
            LeagueHistorySourcePreferences preferences)
        {
            var p = preferences ?? new LeagueHistorySourcePreferences();
            yield return string.Format(CultureInfo.CurrentCulture,
                ui.Get(UiTextKeys.LeaguePlayerAnalysisFlashPreference),
                p.SpellSamples == 0 ? "--" : p.FlashOnD.ToString(CultureInfo.CurrentCulture),
                p.SpellSamples == 0 ? "--" : p.FlashOnF.ToString(CultureInfo.CurrentCulture),
                p.SpellSamples, p.TotalGames);
            yield return string.Format(CultureInfo.CurrentCulture,
                ui.Get(UiTextKeys.LeaguePlayerAnalysisSidePreference),
                p.SideSamples == 0 ? "--" : p.BlueSide.ToString(CultureInfo.CurrentCulture),
                p.SideSamples == 0 ? "--" : p.RedSide.ToString(CultureInfo.CurrentCulture),
                p.SideSamples, p.TotalGames);
        }

        internal static List<string> ModeLines(UiTextCatalog ui, LeagueHistoryChampionBreakdown b)
        {
            var lines = new List<string>();
            if (b == null) return lines;
            if (b.NormalGames > 0)
                lines.Add(string.Format(CultureInfo.CurrentCulture,
                    ui.Get(UiTextKeys.LeaguePlayerAnalysisHeroModeRow),
                    ui.Get(UiTextKeys.LeaguePlayerAnalysisHeroNormal), b.NormalGames, b.NormalWins));
            if (b.CherryGames > 0)
            {
                lines.Add(string.Format(CultureInfo.CurrentCulture,
                    ui.Get(UiTextKeys.LeaguePlayerAnalysisHeroModeRow),
                    ui.Get(UiTextKeys.LeaguePlayerAnalysisHeroCherry), b.CherryGames, b.CherryWins));
                lines.Add(string.Format(CultureInfo.CurrentCulture,
                    ui.Get(UiTextKeys.LeaguePlayerAnalysisHeroCherryPlacement),
                    b.CherryKnownPlacements == 0 ? "--" :
                        b.CherryFirstPlaces + "/" + b.CherryKnownPlacements,
                    b.CherryKnownTopHalfGames == 0 ? "--" :
                        b.CherryTopHalfFinishes + "/" + b.CherryKnownTopHalfGames,
                    Number(b.AverageCherryPlacement)));
            }
            if (b.UnknownModeGames > 0)
                lines.Add(string.Format(CultureInfo.CurrentCulture,
                    ui.Get(UiTextKeys.LeaguePlayerAnalysisHeroUnknownMode), b.UnknownModeGames));
            if (b.NormalStreak >= 2)
                lines.Add(ui.Get(UiTextKeys.LeaguePlayerAnalysisHeroNormal) + " · " +
                    string.Format(CultureInfo.CurrentCulture, ui.Get(UiTextKeys.LeaguePlayerAnalysisStreak),
                        ui.Get(b.NormalStreakOutcome == LeagueHistoryOutcome.Win
                            ? UiTextKeys.LeaguePlayerWin : UiTextKeys.LeaguePlayerLoss) + " × " + b.NormalStreak));
            if (b.CherryStreak >= 2)
                lines.Add(ui.Get(UiTextKeys.LeaguePlayerAnalysisHeroCherry) + " · " +
                    string.Format(CultureInfo.CurrentCulture, ui.Get(UiTextKeys.LeaguePlayerAnalysisStreak),
                        ui.Get(b.CherryStreakOutcome == LeagueHistoryOutcome.Win
                            ? UiTextKeys.LeaguePlayerWin : UiTextKeys.LeaguePlayerLoss) + " × " + b.CherryStreak));
            return lines;
        }

        private static List<string> ReportLines(UiTextCatalog ui, LeaguePlayerHistoryAnalysis a)
        {
            var lines = new List<string> {
                ui.Get(UiTextKeys.LeaguePlayerAnalysisScope), "",
                string.Format(CultureInfo.CurrentCulture, ui.Get(UiTextKeys.LeaguePlayerAnalysisTotals),
                    a.Loaded, a.Wins, a.Losses, a.Remakes, a.Aborts, a.Unknowns, a.Other),
                string.Format(CultureInfo.CurrentCulture, ui.Get(UiTextKeys.LeaguePlayerAnalysisWinRate),
                    a.Wins + a.Losses == 0 ? "--" :
                    (100d * a.Wins / (a.Wins + a.Losses)).ToString("0.0", CultureInfo.CurrentCulture) + "%"),
                string.Format(CultureInfo.CurrentCulture, ui.Get(UiTextKeys.LeaguePlayerAnalysisKda),
                    Number(a.Kills), Number(a.Deaths), Number(a.Assists)),
                string.Format(CultureInfo.CurrentCulture, ui.Get(UiTextKeys.LeaguePlayerAnalysisCs),
                    Number(a.CsPerMinute)),
                string.Format(CultureInfo.CurrentCulture, ui.Get(UiTextKeys.LeaguePlayerAnalysisShares),
                    Number(a.DamageShare, true), Number(a.GoldShare, true)),
                string.Format(CultureInfo.CurrentCulture, ui.Get(UiTextKeys.LeaguePlayerAnalysisExtraShares),
                    Number(a.KillParticipation, true), Number(a.DamageTakenShare, true)),
                string.Format(CultureInfo.CurrentCulture, ui.Get(UiTextKeys.LeaguePlayerAnalysisRecentCompare),
                    Number(a.RecentFiveWinRate.HasValue ? a.RecentFiveWinRate / 100d : null, true),
                    Number(a.PreviousFiveWinRate.HasValue ? a.PreviousFiveWinRate / 100d : null, true)),
                string.Format(CultureInfo.CurrentCulture, ui.Get(UiTextKeys.LeaguePlayerAnalysisStreak),
                    a.Streak == 0 ? "--" :
                    ui.Get(a.StreakOutcome == LeagueHistoryOutcome.Win ? UiTextKeys.LeaguePlayerWin :
                        UiTextKeys.LeaguePlayerLoss) + " × " + a.Streak),
            };
            lines.Add(LeagueEfficiencyText.Get(ui, LeagueEfficiencyUiTextKeys.OngoingKillDamageTag) +
                " " + Number(a.KillDamageEfficiency, true));
            lines.AddRange(ModeLines(ui, a.OverallModeBreakdown));
            lines.Add(string.Empty);
            lines.Add(ui.Get(UiTextKeys.LeaguePlayerAnalysisTopChampions));
            lines.AddRange(PreferenceLines(ui, a.Preferences));
            lines.Add(ActiveSessionLine(ui, a.ActiveSession));
            foreach (var c in a.Champions)
                lines.Add(string.Format(CultureInfo.CurrentCulture,
                    ui.Get(UiTextKeys.LeaguePlayerAnalysisChampionRow),
                    string.IsNullOrWhiteSpace(c.ChampionName) ? "#" + c.ChampionId : c.ChampionName,
                    c.Games, c.WinRate.ToString("0", CultureInfo.CurrentCulture)));
            lines.Add(string.Empty);
            lines.Add(ui.Get(UiTextKeys.LeaguePlayerAnalysisAkariTitle));
            AppendRating(lines, ui, a.AkariScore, a.Wins + a.Losses);
            lines.Add(string.Empty);
            lines.Add(ui.Get(UiTextKeys.LeaguePlayerAnalysisPositions));
            foreach (var role in a.Positions)
            {
                lines.Add(string.Format(CultureInfo.CurrentCulture,
                    ui.Get(UiTextKeys.LeaguePlayerAnalysisPositionRow),
                    PositionName(ui, role.Position), role.Games, role.WinRate.ToString("0", CultureInfo.CurrentCulture),
                    role.Kills, role.Deaths, role.Assists));
            }
            return lines;
        }

        internal static async Task ShowAsync(Form owner, UiTextCatalog ui,
            IEnumerable<LeaguePlayerMatchSummary> matches, LeaguePlayerDataService service,
            string selfPuuid, string targetPuuid, LeagueClientSession session, CancellationToken parentToken)
        {
            var snapshot = (matches ?? Enumerable.Empty<LeaguePlayerMatchSummary>()).Take(1000).ToList();
            var a = Calculate(snapshot);
            var lines = ReportLines(ui, a);
            var attempted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var jungleAttempted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var jungleSamples = new List<LeagueJungleHistorySample>();
            var earlyAttempted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var earlySamples = new List<LeagueEarlyJungleDeathSample>();
            var objectiveAttempted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var objectiveSamples = new List<LeagueObjectiveHistorySample>();
            Task pending = Task.CompletedTask;
            using (var lifetime = CancellationTokenSource.CreateLinkedTokenSource(parentToken))
            using (var dialog = new Form {
                Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisAction),
                StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false,
                MinimumSize = new Size(420, 330), Size = new Size(520, 430),
                BackColor = FacmDesignSystem.Canvas, ForeColor = FacmDesignSystem.Text
            })
            {
                var tabs = new TabControl { Dock = DockStyle.Fill };
                var overviewTab = new TabPage(ui.Get(UiTextKeys.LeaguePlayerOverviewTitle));
                var overview = new LeagueHistoryChampionOverviewView(ui);
                overviewTab.Controls.Add(overview);
                var reportTab = new TabPage(ui.Get(UiTextKeys.LeaguePlayerAnalysisAction));
                var comparisonTab = new TabPage(ui.Get(UiTextKeys.LeaguePlayerCompareTitle));
                var positionTab = new TabPage(ui.Get(UiTextKeys.LeaguePlayerAnalysisPositions));
                var positionChart = new LeagueHistoryPositionChart(ui);
                var positionHeading = new Label { Dock = DockStyle.Top, Height = 36,
                    Padding = new Padding(12, 6, 6, 4),
                    TextAlign = ContentAlignment.MiddleLeft, ForeColor = FacmDesignSystem.Text,
                    Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisHeroAll) };
                positionTab.Controls.Add(positionChart);
                positionTab.Controls.Add(positionHeading);
                var masteryTab = new TabPage(ui.Get(UiTextKeys.LeagueProfileMastery));
                var masteryLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
                masteryLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
                masteryLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                masteryLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 90));
                var masteryHeader = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
                masteryHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                masteryHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
                var masteryStatus = new Label { Dock = DockStyle.Fill, AutoEllipsis = true,
                    TextAlign = ContentAlignment.MiddleLeft, ForeColor = FacmDesignSystem.Text };
                var masteryAll = new CheckBox { Dock = DockStyle.Fill,
                    Text = ui.Get(UiTextKeys.LeagueProfileMasteryAll) };
                masteryHeader.Controls.Add(masteryStatus, 0, 0);
                masteryHeader.Controls.Add(masteryAll, 1, 0);
                var masteryList = new ListView { Dock = DockStyle.Fill, View = View.Details,
                    FullRowSelect = true, HideSelection = false, MultiSelect = false,
                    ShowItemToolTips = true, BackColor = FacmDesignSystem.SurfaceRaised,
                    ForeColor = FacmDesignSystem.Text };
                masteryList.Columns.Add(ui.Get(UiTextKeys.LeaguePlayerChampion), 170);
                masteryList.Columns.Add(ui.Get(UiTextKeys.LeagueProfileMasteryLevel), 110);
                masteryList.Columns.Add(ui.Get(UiTextKeys.LeagueProfileMasteryPoints), 135);
                var masteryDetails = new TextBox { Dock = DockStyle.Fill, ReadOnly = true,
                    Multiline = true, ScrollBars = ScrollBars.Vertical, TabStop = true,
                    BackColor = FacmDesignSystem.SurfaceRaised, ForeColor = FacmDesignSystem.Text };
                masteryLayout.Controls.Add(masteryHeader, 0, 0);
                masteryLayout.Controls.Add(masteryList, 0, 1);
                masteryLayout.Controls.Add(masteryDetails, 0, 2);
                masteryTab.Controls.Add(masteryLayout);
                var masteryRows = new List<LeagueHistoryMasteryRow>();
                var masteryLoaded = false;
                var masteryBusy = false;
                var selectedMasteryChampion = 0;
                Action<int> selectHeroFromMastery = null;
                Action<int> syncMasterySelection = championId =>
                {
                    selectedMasteryChampion = championId;
                    var index = LeagueHistoryMasteryProjection.FindIndex(masteryRows, championId);
                    if (index < 0 || index >= masteryList.Items.Count) return;
                    if (!masteryList.Items[index].Selected)
                        masteryList.Items[index].Selected = true;
                };
                masteryList.SelectedIndexChanged += (sender, args) =>
                {
                    if (masteryList.SelectedItems.Count != 1) { masteryDetails.Clear(); return; }
                    var selected = masteryList.SelectedItems[0].Tag as LeagueHistoryMasteryRow;
                    if (selected == null) return;
                    masteryDetails.Text = LeaguePlayerProfileDialog.MasteryDetailText(ui, selected.Raw);
                    if (selected.ChampionId != selectedMasteryChampion)
                    {
                        selectedMasteryChampion = selected.ChampionId;
                        selectHeroFromMastery?.Invoke(selected.ChampionId);
                    }
                };
                Func<Task> loadMastery = async () =>
                {
                    if (masteryLoaded || masteryBusy || lifetime.IsCancellationRequested ||
                        dialog.IsDisposed || service == null) return;
                    masteryBusy = true;
                    masteryAll.Enabled = false;
                    masteryStatus.Text = ui.Get(UiTextKeys.LeaguePlayerRemoteLoading);
                    masteryList.Items.Clear();
                    masteryRows.Clear();
                    masteryDetails.Clear();
                    try
                    {
                        var result = await service.LoadPlayerMasteriesAsync(selfPuuid, targetPuuid,
                            session, null, lifetime.Token, !masteryAll.Checked);
                        if (dialog.IsDisposed || lifetime.IsCancellationRequested) return;
                        if (result.Status != LeaguePlayerDetailsStatus.Ready)
                        {
                            masteryStatus.Text = ui.Get(result.Status == LeaguePlayerDetailsStatus.AccountChanged
                                ? UiTextKeys.LeaguePlayerRemoteAccountChanged
                                : result.Status == LeaguePlayerDetailsStatus.UnsupportedRegion
                                    ? UiTextKeys.LeagueProfileUnsupported
                                    : UiTextKeys.LeaguePlayerRemoteHistoryUnavailable);
                            return;
                        }
                        masteryRows = LeagueHistoryMasteryProjection.Project(result.Masteries,
                            service.TryGetCachedChampionNames());
                        foreach (var row in masteryRows)
                        {
                            var item = new ListViewItem(row.Name) { Tag = row,
                                ToolTipText = LeaguePlayerProfileDialog.MasteryDetailText(ui, row.Raw) };
                            item.SubItems.Add(row.Level.HasValue ? row.Level.Value.ToString(CultureInfo.CurrentCulture) : "—");
                            item.SubItems.Add(row.Points.HasValue ? row.Points.Value.ToString("N0", CultureInfo.CurrentCulture) : "—");
                            masteryList.Items.Add(item);
                        }
                        masteryStatus.Text = ui.Get(UiTextKeys.LeagueProfileReady) + " · " +
                            masteryRows.Count.ToString(CultureInfo.CurrentCulture);
                        if (result.Score.HasValue)
                            masteryStatus.Text += " · " + ui.Get(UiTextKeys.LeagueProfileMasteryScore)
                                .Replace("{0}", result.Score.Value.ToString(CultureInfo.CurrentCulture));
                        masteryLoaded = true;
                        syncMasterySelection(selectedMasteryChampion);
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception)
                    {
                        if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                            masteryStatus.Text = ui.Get(UiTextKeys.LeaguePlayerRemoteHistoryUnavailable);
                    }
                    finally
                    {
                        masteryBusy = false;
                        if (!dialog.IsDisposed) masteryAll.Enabled = true;
                    }
                };
                masteryAll.CheckedChanged += async (sender, args) =>
                {
                    masteryLoaded = false;
                    if (tabs.SelectedTab == masteryTab) await loadMastery();
                };
                tabs.SelectedIndexChanged += async (sender, args) =>
                {
                    if (tabs.SelectedTab == masteryTab) await loadMastery();
                };
                var jungleTab = new TabPage(ui.Get(UiTextKeys.LeagueJungleHistoryTitle));
                var comparison = new LeagueHistoryChampionComparisonView(ui);
                comparisonTab.Controls.Add(comparison);
                tabs.TabPages.Add(overviewTab);
                tabs.TabPages.Add(reportTab);
                tabs.TabPages.Add(comparisonTab);
                tabs.TabPages.Add(masteryTab);
                tabs.TabPages.Add(jungleTab);
                var earlyTab = new TabPage(ui.Get(UiTextKeys.LeaguePlayerAnalysisEarlyJungleTitle));
                var earlyReport = new TextBox { Dock = DockStyle.Fill, Multiline = true,
                    ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None,
                    BackColor = FacmDesignSystem.Surface, ForeColor = FacmDesignSystem.Text,
                    Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisEarlyJungleScope) };
                earlyTab.Controls.Add(earlyReport);
                tabs.TabPages.Add(earlyTab);
                var objectiveTab = new TabPage(ui.Get(UiTextKeys.LeaguePlayerAnalysisObjectivesTitle));
                var objectiveReport = new TextBox { Dock = DockStyle.Fill, Multiline = true,
                    ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None,
                    BackColor = FacmDesignSystem.Surface, ForeColor = FacmDesignSystem.Text,
                    Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisObjectivesScope) };
                objectiveTab.Controls.Add(objectiveReport);
                tabs.TabPages.Add(objectiveTab);
                dialog.Controls.Add(tabs);
                comparison.RefreshData(snapshot, earlySamples);
                overview.RefreshData(snapshot, earlySamples);
                var jungleLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
                jungleLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));
                jungleLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                var jungleSelector = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList,
                    BackColor = FacmDesignSystem.Surface, ForeColor = FacmDesignSystem.Text };
                var jungleReport = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
                    ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None,
                    BackColor = FacmDesignSystem.Surface, ForeColor = FacmDesignSystem.Text,
                    Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 10f) };
                var jungleViews = new TabControl { Dock = DockStyle.Fill };
                var jungleTextPage = new TabPage(ui.Get(UiTextKeys.LeagueJungleHistoryReportTab));
                var jungleMapPage = new TabPage(ui.Get(UiTextKeys.LeagueJungleMapTitle));
                jungleTextPage.Controls.Add(jungleReport);
                jungleViews.TabPages.Add(jungleTextPage);
                jungleViews.TabPages.Add(jungleMapPage);
                var mapLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
                mapLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));
                mapLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                var mapStatus = new Label { Dock = DockStyle.Fill, AutoEllipsis = true,
                    TextAlign = ContentAlignment.MiddleLeft, ForeColor = FacmDesignSystem.Text };
                var mapHeader = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3,
                    RowCount = 1, Margin = Padding.Empty, Padding = Padding.Empty };
                mapHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
                mapHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112f));
                mapHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                var mapSideSelector = new ComboBox { Dock = DockStyle.Fill,
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    BackColor = FacmDesignSystem.Surface, ForeColor = FacmDesignSystem.Text,
                    AccessibleName = ui.Get(UiTextKeys.LeagueJungleMapSideFilter) };
                mapSideSelector.Items.Add(ui.Get(UiTextKeys.LeagueJungleMapAllSides));
                mapSideSelector.Items.Add(ui.Get(UiTextKeys.LeagueJungleBlueSide));
                mapSideSelector.Items.Add(ui.Get(UiTextKeys.LeagueJungleRedSide));
                mapSideSelector.SelectedIndex = 0;
                var heatmapToggle = new CheckBox { AutoSize = true,
                    Text = ui.Get(UiTextKeys.LeagueJungleMapHeatmapToggle),
                    AccessibleName = ui.Get(UiTextKeys.LeagueJungleMapHeatmapToggle) };
                var campToggle = new CheckBox { AutoSize = true,
                    Text = ui.Get(UiTextKeys.LeagueJungleMapCampToggle),
                    AccessibleName = ui.Get(UiTextKeys.LeagueJungleMapCampToggle) };
                var mapModes = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true,
                    WrapContents = false, Margin = Padding.Empty, Padding = Padding.Empty };
                mapModes.Controls.Add(heatmapToggle);
                mapModes.Controls.Add(campToggle);
                mapHeader.Controls.Add(mapStatus, 0, 0);
                mapHeader.Controls.Add(mapSideSelector, 1, 0);
                mapHeader.Controls.Add(mapModes, 2, 0);
                mapLayout.Controls.Add(mapHeader, 0, 0);
                jungleMapPage.Controls.Add(mapLayout);
                LeagueEventMap mapView = null;
                Action refreshJungle = () =>
                {
                    var selected = jungleSelector.SelectedIndex <= 0 ? 0 :
                        ((KeyValuePair<int, string>)jungleSelector.SelectedItem).Key;
                    var coverage = LeagueJungleHistoryAnalysis.Coverage(snapshot, targetPuuid,
                        jungleAttempted, selected);
                    jungleReport.Text = LeagueJungleHistoryAnalysis.Report(ui, jungleSamples,
                        coverage.Item1, coverage.Item2, selected);
                    if (mapView != null)
                    {
                        var side = mapSideSelector.SelectedIndex == 1 ? 100 :
                            mapSideSelector.SelectedIndex == 2 ? 200 : 0;
                        var mapSamples = LeagueJungleHistoryAnalysis.MapSamples(jungleSamples, selected, side);
                        var projection = LeagueJungleHistoryAggregate.Calculate(mapSamples);
                        if (campToggle.Checked)
                        {
                            mapView.SetFirstCampMap(projection, projection?.Level3KillPositions,
                                projection?.Level4KillPositions);
                            mapStatus.Text = string.Format(CultureInfo.CurrentCulture,
                                ui.Get(UiTextKeys.LeagueJungleMapCampCoverage),
                                projection?.FirstCampGames ?? 0, projection?.Games ?? 0, mapView.CampMarkerCount);
                        }
                        else
                        {
                            mapView.SetPointCloud(projection?.MinutePositions, projection?.GankPositions,
                                projection?.Level3KillPositions, projection?.Level4KillPositions,
                                projection?.MinuteLanes, projection?.GankLanes);
                            mapStatus.Text = string.Format(CultureInfo.CurrentCulture,
                                ui.Get(UiTextKeys.LeagueJungleMapCoverage),
                                projection?.MinutePositions.Count ?? 0, projection?.GankPositions.Count ?? 0,
                                projection?.Level3KillPositions.Count ?? 0, projection?.Level4KillPositions.Count ?? 0,
                                (projection?.OmittedGankMapPoints ?? 0) + (projection?.OmittedEarlyMapPoints ?? 0));
                        }
                    }
                };
                heatmapToggle.CheckedChanged += (sender, args) => mapView?.SetHeatmapMode(heatmapToggle.Checked);
                campToggle.CheckedChanged += (sender, args) =>
                {
                    heatmapToggle.Enabled = !campToggle.Checked;
                    if (campToggle.Checked) heatmapToggle.Checked = false;
                    refreshJungle();
                };
                mapSideSelector.SelectedIndexChanged += (sender, args) => refreshJungle();
                jungleSelector.SelectedIndexChanged += (sender, args) => refreshJungle();
                jungleViews.SelectedIndexChanged += (sender, args) =>
                {
                    if (jungleViews.SelectedTab != jungleMapPage || mapView != null || dialog.IsDisposed) return;
                    mapView = new LeagueEventMap(ui, 11);
                    mapView.SetHeatmapMode(heatmapToggle.Checked);
                    mapLayout.Controls.Add(mapView, 0, 1);
                    refreshJungle();
                };
                jungleLayout.Controls.Add(jungleSelector, 0, 0);
                jungleLayout.Controls.Add(jungleViews, 0, 1);
                jungleTab.Controls.Add(jungleLayout);
                Action rebuildJungleSelector = () =>
                {
                    var previous = jungleSelector.SelectedIndex > 0 ?
                        ((KeyValuePair<int, string>)jungleSelector.SelectedItem).Key : 0;
                    jungleSelector.Items.Clear();
                    jungleSelector.Items.Add(ui.Get(UiTextKeys.LeaguePlayerAnalysisHeroAll));
                    var selectedIndex = 0;
                    foreach (var group in LeagueJungleHistoryAnalysis.Candidates(snapshot, targetPuuid)
                        .GroupBy(s => s.ChampionId).OrderBy(g => g.Key))
                    {
                        var match = group.First();
                        jungleSelector.Items.Add(new KeyValuePair<int, string>(group.Key,
                            (string.IsNullOrWhiteSpace(match.ChampionName) ? "#" + group.Key : match.ChampionName) +
                            " (#" + group.Key.ToString(CultureInfo.InvariantCulture) + ")"));
                        if (group.Key == previous) selectedIndex = jungleSelector.Items.Count - 1;
                    }
                    jungleSelector.SelectedIndex = selectedIndex;
                };
                jungleSelector.Format += (sender, args) =>
                {
                    if (args.ListItem is KeyValuePair<int, string>)
                        args.Value = ((KeyValuePair<int, string>)args.ListItem).Value;
                };
                jungleSelector.FormattingEnabled = true;
                rebuildJungleSelector();
                var report = new TextBox {
                    Multiline = true, ReadOnly = true, Dock = DockStyle.Fill,
                    ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None,
                    BackColor = FacmDesignSystem.Surface, ForeColor = FacmDesignSystem.Text,
                    Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 10f),
                    Text = string.Join(Environment.NewLine, lines)
                };
                {
                    var layout = new TableLayoutPanel {
                        Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
                        Margin = Padding.Empty, Padding = Padding.Empty
                    };
                    layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));
                    layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                    var header = new Panel { Dock = DockStyle.Fill,
                        BackColor = FacmDesignSystem.Canvas, Padding = new Padding(8, 6, 8, 4) };
                    var selector = new ComboBox {
                        Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
                        BackColor = FacmDesignSystem.Surface, ForeColor = FacmDesignSystem.Text,
                        AccessibleName = ui.Get(UiTextKeys.LeaguePlayerAnalysisHeroSelect)
                    };
                    Action rebuildSelector = () =>
                    {
                        selector.Items.Clear();
                        selector.Items.Add(ui.Get(UiTextKeys.LeaguePlayerAnalysisHeroAll));
                        foreach (var champion in a.AllChampions)
                            selector.Items.Add((string.IsNullOrWhiteSpace(champion.ChampionName) ?
                                "#" + champion.ChampionId : champion.ChampionName) +
                                " (#" + champion.ChampionId.ToString(CultureInfo.InvariantCulture) + ")");
                        selector.SelectedIndex = 0;
                    };
                    Action refreshEarly = () =>
                    {
                        var championId = selector.SelectedIndex > 0 &&
                            selector.SelectedIndex <= a.AllChampions.Count
                            ? a.AllChampions[selector.SelectedIndex - 1].ChampionId : 0;
                        earlyReport.Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisEarlyJungleScope) +
                            Environment.NewLine + Environment.NewLine +
                            LeagueEarlyJungleDeathAnalysis.Report(ui, earlySamples, snapshot,
                                targetPuuid, earlyAttempted, championId);
                    };
                    Action refreshObjectives = () =>
                    {
                        var championId = selector.SelectedIndex > 0 &&
                            selector.SelectedIndex <= a.AllChampions.Count
                            ? a.AllChampions[selector.SelectedIndex - 1].ChampionId : 0;
                        objectiveReport.Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisObjectivesScope) +
                            Environment.NewLine + Environment.NewLine +
                            LeagueObjectiveHistoryAnalysis.Report(ui, objectiveSamples, snapshot,
                                targetPuuid, objectiveAttempted, championId);
                    };
                    Action<int> selectHero = championId =>
                    {
                        var index = championId <= 0 ? -1 :
                            a.AllChampions.FindIndex(c => c.ChampionId == championId);
                        if (selector.SelectedIndex != index + 1) selector.SelectedIndex = index + 1;
                    };
                    selectHeroFromMastery = championId =>
                    {
                        if (a.AllChampions.Any(candidate => candidate.ChampionId == championId))
                            selectHero(championId);
                    };
                    overview.ChampionChanged += selectHero;
                    comparison.LeftChampionChanged += selectHero;
                    jungleSelector.SelectedIndexChanged += (sender, args) =>
                    {
                        if (jungleSelector.SelectedIndex > 0)
                            selectHero(((KeyValuePair<int, string>)jungleSelector.SelectedItem).Key);
                    };
                    Action refreshPositions = () =>
                    {
                        var championId = selector.SelectedIndex > 0 &&
                            selector.SelectedIndex <= a.AllChampions.Count
                            ? a.AllChampions[selector.SelectedIndex - 1].ChampionId : 0;
                        LeagueHistoryChampionBreakdown breakdown;
                        var positions = championId > 0 &&
                            a.ChampionBreakdowns.TryGetValue(championId, out breakdown)
                            ? breakdown.Positions : a.Positions;
                        positionChart.SetPositions(positions);
                        positionHeading.Text = selector.SelectedItem == null
                            ? ui.Get(UiTextKeys.LeaguePlayerAnalysisHeroAll)
                            : selector.SelectedItem.ToString();
                        if (LeagueHistoryPositionChart.Project(positions).Count > 0)
                        {
                            if (!tabs.TabPages.Contains(positionTab)) tabs.TabPages.Add(positionTab);
                        }
                        else if (tabs.TabPages.Contains(positionTab)) tabs.TabPages.Remove(positionTab);
                    };
                    selector.SelectedIndexChanged += (sender, args) =>
                    {
                        refreshPositions();
                        var selectedChampionId = selector.SelectedIndex > 0 &&
                            selector.SelectedIndex <= a.AllChampions.Count
                            ? a.AllChampions[selector.SelectedIndex - 1].ChampionId : 0;
                        overview.SelectChampion(selectedChampionId);
                        comparison.SelectLeftChampion(selectedChampionId);
                        syncMasterySelection(selectedChampionId);
                        var jungleIndex = 0;
                        for (var i = 1; i < jungleSelector.Items.Count; i++)
                        {
                            if (((KeyValuePair<int, string>)jungleSelector.Items[i]).Key != selectedChampionId)
                                continue;
                            jungleIndex = i;
                            break;
                        }
                        if (jungleSelector.SelectedIndex != jungleIndex)
                            jungleSelector.SelectedIndex = jungleIndex;
                        var updated = new List<string>(lines);
                        if (selector.SelectedIndex > 0 && selector.SelectedIndex <= a.AllChampions.Count)
                        {
                            var champion = a.AllChampions[selector.SelectedIndex - 1];
                            updated.Add(string.Empty);
                            updated.Add(string.Format(CultureInfo.CurrentCulture,
                                ui.Get(UiTextKeys.LeaguePlayerAnalysisHeroRating),
                                string.IsNullOrWhiteSpace(champion.ChampionName) ?
                                    "#" + champion.ChampionId : champion.ChampionName,
                                champion.Games, champion.WinRate.ToString("0", CultureInfo.CurrentCulture)));
                            LeagueHistoryAkariScore score;
                            a.ChampionScores.TryGetValue(champion.ChampionId, out score);
                            AppendRating(updated, ui, score, champion.Games);
                            LeagueHistoryChampionBreakdown breakdown;
                            if (a.ChampionBreakdowns.TryGetValue(champion.ChampionId, out breakdown))
                            {
                                updated.Add(string.Empty);
                                updated.Add(ui.Get(UiTextKeys.LeaguePlayerAnalysisHeroBreakdown));
                                updated.AddRange(ModeLines(ui, breakdown));
                                updated.Add(string.Format(CultureInfo.CurrentCulture,
                                    ui.Get(UiTextKeys.LeaguePlayerAnalysisCs), Number(breakdown.CsPerMinute)));
                                updated.Add(string.Format(CultureInfo.CurrentCulture,
                                    ui.Get(UiTextKeys.LeaguePlayerAnalysisShares),
                                    Number(breakdown.DamageShare, true), Number(breakdown.GoldShare, true)));
                                updated.Add(string.Format(CultureInfo.CurrentCulture,
                                    ui.Get(UiTextKeys.LeaguePlayerAnalysisExtraShares),
                                    Number(breakdown.KillParticipation, true), Number(breakdown.DamageTakenShare, true)));
                                updated.Add(LeagueEfficiencyText.Get(ui, LeagueEfficiencyUiTextKeys.OngoingKillDamageTag) +
                                    " " + Number(breakdown.KillDamageEfficiency, true));
                                foreach (var role in breakdown.Positions)
                                    updated.Add(string.Format(CultureInfo.CurrentCulture,
                                        ui.Get(UiTextKeys.LeaguePlayerAnalysisPositionRow),
                                        PositionName(ui, role.Position), role.Games,
                                        role.WinRate.ToString("0", CultureInfo.CurrentCulture),
                                        role.Kills, role.Deaths, role.Assists));
                            }
                        }
                        refreshEarly(); refreshObjectives();
                        report.Text = string.Join(Environment.NewLine, updated);
                        report.SelectionStart = 0;
                        report.ScrollToCaret();
                    };
                    header.Controls.Add(selector);
                    var label = new Label {
                        Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisHeroSelect),
                        Dock = DockStyle.Left, Width = 105, AutoEllipsis = true,
                        TextAlign = ContentAlignment.MiddleLeft, ForeColor = FacmDesignSystem.Text
                    };
                    header.Controls.Add(label);
                    layout.Controls.Add(header, 0, 0);
                    layout.Controls.Add(report, 0, 1);
                    reportTab.Controls.Add(layout);
                    rebuildSelector();
                    var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true,
                        Padding = new Padding(6), WrapContents = true };
                    var hydrate = new Button { AutoSize = true,
                        Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisHydrate) };
                    var loadJungle = new Button { AutoSize = true,
                        Text = ui.Get(UiTextKeys.LeagueJungleHistoryLoad) };
                    var loadEarly = new Button { AutoSize = true,
                        Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisEarlyJungleLoad) };
                    var loadObjectives = new Button { AutoSize = true,
                        Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisObjectivesLoad) };
                    var stop = new Button { AutoSize = true, Enabled = false,
                        Text = ui.Get(UiTextKeys.LeaguePlayerCollectStop) };
                    var status = new Label { AutoSize = true, MaximumSize = new Size(460, 0),
                        Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisHydrateScope) };
                    CancellationTokenSource operation = null;
                    bool stale = false;
                    Action refreshAction = () =>
                    {
                        hydrate.Enabled = !stale && service != null && operation == null &&
                            snapshot.Any(m => LeaguePlayerDataService.NeedsAnalysisDetail(m) &&
                                !attempted.Contains(LeaguePlayerDataService.HistoryDetailKey(m)));
                        loadJungle.Enabled = !stale && service != null && session != null && operation == null &&
                            LeagueJungleHistoryAnalysis.PendingBatch(snapshot, targetPuuid,
                                jungleAttempted, jungleSamples.Count).Count > 0;
                        loadEarly.Enabled = !stale && service != null && session != null && operation == null &&
                            LeagueEarlyJungleDeathAnalysis.PendingBatch(snapshot, targetPuuid,
                                earlyAttempted, earlySamples.Count).Count > 0;
                        loadObjectives.Enabled = !stale && service != null && session != null && operation == null &&
                            LeagueObjectiveHistoryAnalysis.PendingBatch(snapshot, targetPuuid,
                                objectiveAttempted, objectiveSamples.Count).Count > 0;
                    };
                    Func<Task> hydrateAsync = async () =>
                    {
                        hydrate.Enabled = false; loadJungle.Enabled = false; loadEarly.Enabled = false;
                        loadObjectives.Enabled = false;
                        stop.Enabled = true;
                        operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                        status.Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisHydrating);
                        try
                        {
                            var result = await service.HydrateAnalysisAsync(selfPuuid, targetPuuid,
                                session, snapshot, attempted, operation.Token);
                            if (dialog.IsDisposed || lifetime.IsCancellationRequested) return;
                            attempted.UnionWith(result.Attempted);
                            snapshot = result.Matches;
                            stale = result.AccountChanged;
                            if (stale) { earlySamples.Clear(); earlyAttempted.Clear();
                                jungleSamples.Clear(); jungleAttempted.Clear();
                                objectiveSamples.Clear(); objectiveAttempted.Clear(); }
                            var previousChampionId = selector.SelectedIndex > 0 &&
                                selector.SelectedIndex <= a.AllChampions.Count
                                ? a.AllChampions[selector.SelectedIndex - 1].ChampionId : 0;
                            a = Calculate(snapshot);
                            comparison.RefreshData(snapshot, earlySamples);
                            overview.RefreshData(snapshot, earlySamples);
                            lines = ReportLines(ui, a);
                            rebuildSelector();
                            if (previousChampionId > 0)
                            {
                                var index = a.AllChampions.FindIndex(c => c.ChampionId == previousChampionId);
                                if (index >= 0) selector.SelectedIndex = index + 1;
                            }
                            rebuildJungleSelector();
                            refreshEarly(); refreshObjectives();
                            status.Text = stale ? ui.Get(UiTextKeys.LeaguePlayerRemoteAccountChanged) :
                                string.Format(CultureInfo.CurrentCulture,
                                    ui.Get(UiTextKeys.LeaguePlayerAnalysisHydrated),
                                    result.Updated, result.Attempted.Count,
                                    result.TimedOut ? ui.Get(UiTextKeys.LeaguePlayerAnalysisHydrateTimeout) : "");
                        }
                        catch (OperationCanceledException)
                        {
                            if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                status.Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisHydrateStopped);
                        }
                        catch (Exception)
                        {
                            if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                status.Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisHydrateFailed);
                        }
                        finally
                        {
                            operation.Dispose();
                            operation = null;
                            if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                            { stop.Enabled = false; refreshAction(); }
                        }
                    };
                    Func<Task> jungleAsync = async () =>
                    {
                        hydrate.Enabled = false; loadJungle.Enabled = false; loadEarly.Enabled = false;
                        loadObjectives.Enabled = false;
                        stop.Enabled = true;
                        operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                        status.Text = ui.Get(UiTextKeys.LeagueJungleHistoryLoading);
                        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(operation.Token))
                        {
                            deadline.CancelAfter(TimeSpan.FromSeconds(48));
                            try
                            {
                                var staged = new List<LeagueJungleHistorySample>();
                                var stagedAttempts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                foreach (var match in LeagueJungleHistoryAnalysis.PendingBatch(snapshot,
                                    targetPuuid, jungleAttempted, jungleSamples.Count))
                                {
                                    if (jungleSamples.Count >= LeagueJungleHistoryAnalysis.MaximumSamples) break;
                                    deadline.Token.ThrowIfCancellationRequested();
                                    var timeline = await service.LoadMatchTimelineAsync(selfPuuid, match,
                                        deadline.Token, session);
                                    if (dialog.IsDisposed || lifetime.IsCancellationRequested) return;
                                    deadline.Token.ThrowIfCancellationRequested();
                                    stagedAttempts.Add(LeaguePlayerDataService.HistoryDetailKey(match));
                                    var analysis = LeagueJungleAnalysis.Calculate(timeline, match);
                                    if (analysis != null)
                                        staged.Add(new LeagueJungleHistorySample { Match = match, Analysis = analysis });
                                }
                                deadline.Token.ThrowIfCancellationRequested();
                                if (!await service.VerifyTimelineOwnerAsync(selfPuuid, session, deadline.Token))
                                {
                                    stale = true;
                                    jungleSamples.Clear(); jungleAttempted.Clear();
                                    earlySamples.Clear(); earlyAttempted.Clear();
                                    objectiveSamples.Clear(); objectiveAttempted.Clear();
                                    if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                    {
                                        refreshJungle(); refreshEarly(); refreshObjectives();
                                        comparison.RefreshData(snapshot, earlySamples);
                                        overview.RefreshData(snapshot, earlySamples);
                                        status.Text = ui.Get(UiTextKeys.LeaguePlayerRemoteAccountChanged);
                                    }
                                }
                                else if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                {
                                    jungleAttempted.UnionWith(stagedAttempts);
                                    jungleSamples.AddRange(staged);
                                    refreshJungle();
                                    status.Text = string.Format(CultureInfo.CurrentCulture,
                                        ui.Get(UiTextKeys.LeagueJungleHistoryDone),
                                        jungleSamples.Count, jungleAttempted.Count);
                                }
                            }
                            catch (OperationCanceledException)
                            {
                                if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                    status.Text = deadline.IsCancellationRequested && !operation.IsCancellationRequested ?
                                        ui.Get(UiTextKeys.LeaguePlayerAnalysisHydrateTimeout) :
                                        ui.Get(UiTextKeys.LeaguePlayerAnalysisHydrateStopped);
                            }
                            catch (Exception)
                            {
                                if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                    status.Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisHydrateFailed);
                            }
                            finally
                            {
                                if (!dialog.IsDisposed && !lifetime.IsCancellationRequested) rebuildJungleSelector();
                                operation.Dispose();
                                operation = null;
                                if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                { stop.Enabled = false; refreshAction(); }
                            }
                        }
                    };
                    Func<Task> earlyAsync = async () =>
                    {
                        hydrate.Enabled = false; loadJungle.Enabled = false; loadEarly.Enabled = false;
                        loadObjectives.Enabled = false;
                        stop.Enabled = true;
                        operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                        status.Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisEarlyJungleLoading);
                        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(operation.Token))
                        {
                            deadline.CancelAfter(TimeSpan.FromSeconds(48));
                            try
                            {
                                var staged = new List<LeagueEarlyJungleDeathSample>();
                                var stagedAttempts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                foreach (var match in LeagueEarlyJungleDeathAnalysis.PendingBatch(
                                    snapshot, targetPuuid, earlyAttempted, earlySamples.Count))
                                {
                                    if (earlySamples.Count >= LeagueEarlyJungleDeathAnalysis.MaximumSamples) break;
                                    deadline.Token.ThrowIfCancellationRequested();
                                    var timeline = await service.LoadMatchTimelineAsync(selfPuuid, match,
                                        deadline.Token, session);
                                    if (dialog.IsDisposed || lifetime.IsCancellationRequested) return;
                                    deadline.Token.ThrowIfCancellationRequested();
                                    stagedAttempts.Add(LeaguePlayerDataService.HistoryDetailKey(match));
                                    var deaths = LeagueEarlyJungleDeathAnalysis.Calculate(timeline, match);
                                    if (deaths.HasValue)
                                        staged.Add(new LeagueEarlyJungleDeathSample {
                                            Match = match, Deaths = deaths.Value });
                                }
                                deadline.Token.ThrowIfCancellationRequested();
                                if (!await service.VerifyTimelineOwnerAsync(selfPuuid, session, deadline.Token))
                                {
                                    stale = true;
                                    earlySamples.Clear(); earlyAttempted.Clear();
                                    jungleSamples.Clear(); jungleAttempted.Clear();
                                    objectiveSamples.Clear(); objectiveAttempted.Clear();
                                    if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                        status.Text = ui.Get(UiTextKeys.LeaguePlayerRemoteAccountChanged);
                                }
                                else if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                {
                                    earlyAttempted.UnionWith(stagedAttempts);
                                    earlySamples.AddRange(staged);
                                    status.Text = string.Format(CultureInfo.CurrentCulture,
                                        ui.Get(UiTextKeys.LeaguePlayerAnalysisEarlyJungleDone),
                                        earlySamples.Count, earlyAttempted.Count);
                                }
                                if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                {
                                    if (stale) refreshJungle();
                                    refreshEarly(); refreshObjectives();
                                    comparison.RefreshData(snapshot, earlySamples);
                                    overview.RefreshData(snapshot, earlySamples);
                                }
                            }
                            catch (OperationCanceledException)
                            {
                                if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                    status.Text = deadline.IsCancellationRequested && !operation.IsCancellationRequested ?
                                        ui.Get(UiTextKeys.LeaguePlayerAnalysisHydrateTimeout) :
                                        ui.Get(UiTextKeys.LeaguePlayerAnalysisHydrateStopped);
                            }
                            catch (Exception)
                            {
                                if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                    status.Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisHydrateFailed);
                            }
                            finally
                            {
                                operation.Dispose();
                                operation = null;
                                if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                { stop.Enabled = false; refreshAction(); }
                            }
                        }
                    };
                    Func<Task> objectiveAsync = async () =>
                    {
                        hydrate.Enabled = false; loadJungle.Enabled = false; loadEarly.Enabled = false;
                        loadObjectives.Enabled = false; stop.Enabled = true;
                        operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                        status.Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisObjectivesLoading);
                        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(operation.Token))
                        {
                            deadline.CancelAfter(TimeSpan.FromSeconds(48));
                            try
                            {
                                var staged = new List<LeagueObjectiveHistorySample>();
                                var stagedAttempts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                foreach (var match in LeagueObjectiveHistoryAnalysis.PendingBatch(
                                    snapshot, targetPuuid, objectiveAttempted, objectiveSamples.Count))
                                {
                                    deadline.Token.ThrowIfCancellationRequested();
                                    var timeline = await service.LoadMatchTimelineAsync(selfPuuid, match,
                                        deadline.Token, session);
                                    if (dialog.IsDisposed || lifetime.IsCancellationRequested) return;
                                    deadline.Token.ThrowIfCancellationRequested();
                                    stagedAttempts.Add(LeaguePlayerDataService.HistoryDetailKey(match));
                                    var objective = LeagueJungleAnalysis.ObjectivesForAnyRole(timeline, match);
                                    if (objective != null)
                                        staged.Add(new LeagueObjectiveHistorySample {
                                            Match = match, Objectives = objective });
                                }
                                deadline.Token.ThrowIfCancellationRequested();
                                if (!await service.VerifyTimelineOwnerAsync(selfPuuid, session, deadline.Token))
                                {
                                    stale = true;
                                    objectiveSamples.Clear(); objectiveAttempted.Clear();
                                    jungleSamples.Clear(); jungleAttempted.Clear();
                                    earlySamples.Clear(); earlyAttempted.Clear();
                                    if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                    {
                                        refreshJungle(); refreshEarly();
                                        comparison.RefreshData(snapshot, earlySamples);
                                        overview.RefreshData(snapshot, earlySamples);
                                        status.Text = ui.Get(UiTextKeys.LeaguePlayerRemoteAccountChanged);
                                    }
                                }
                                else if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                {
                                    objectiveSamples.AddRange(staged);
                                    objectiveAttempted.UnionWith(stagedAttempts);
                                    status.Text = string.Format(CultureInfo.CurrentCulture,
                                        ui.Get(UiTextKeys.LeaguePlayerAnalysisObjectivesDone),
                                        objectiveSamples.Count, objectiveAttempted.Count);
                                }
                                if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                    refreshObjectives();
                            }
                            catch (OperationCanceledException)
                            {
                                if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                    status.Text = deadline.IsCancellationRequested && !operation.IsCancellationRequested ?
                                        ui.Get(UiTextKeys.LeaguePlayerAnalysisHydrateTimeout) :
                                        ui.Get(UiTextKeys.LeaguePlayerAnalysisHydrateStopped);
                            }
                            catch (Exception)
                            {
                                if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                    status.Text = ui.Get(UiTextKeys.LeaguePlayerAnalysisHydrateFailed);
                            }
                            finally
                            {
                                operation.Dispose(); operation = null;
                                if (!dialog.IsDisposed && !lifetime.IsCancellationRequested)
                                { stop.Enabled = false; refreshAction(); }
                            }
                        }
                    };
                    hydrate.Click += (sender, args) => { if (operation == null) pending = hydrateAsync(); };
                    loadJungle.Click += (sender, args) =>
                    {
                        if (operation != null) return;
                        tabs.SelectedTab = jungleTab;
                        pending = jungleAsync();
                    };
                    loadEarly.Click += (sender, args) =>
                    {
                        if (operation != null) return;
                        tabs.SelectedTab = earlyTab;
                        pending = earlyAsync();
                    };
                    loadObjectives.Click += (sender, args) =>
                    {
                        if (operation != null) return;
                        tabs.SelectedTab = objectiveTab;
                        pending = objectiveAsync();
                    };
                    stop.Click += (sender, args) => operation?.Cancel();
                    dialog.FormClosed += (sender, args) => lifetime.Cancel();
                    actions.Controls.Add(hydrate);
                    actions.Controls.Add(loadJungle);
                    actions.Controls.Add(loadEarly);
                    actions.Controls.Add(loadObjectives);
                    actions.Controls.Add(stop);
                    actions.Controls.Add(status);
                    dialog.Controls.Add(actions);
                    actions.BringToFront();
                    refreshEarly(); refreshObjectives();
                    refreshAction();
                }
                dialog.ShowDialog(owner);
                lifetime.Cancel();
                await pending;
            }
        }
    }
}
