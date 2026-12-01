using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeaguePostgameReviewContext
    {
        internal readonly LeagueClientSession Owner;
        internal readonly string Account;
        internal readonly long GameId, SelfId;
        internal readonly string Mode;
        internal readonly int TeamId, DurationSeconds;

        private LeaguePostgameReviewContext(LeagueClientSession owner, string account, LeagueEndOfGameSummary game,
            LeagueEndOfGamePlayerLine local)
        {
            Owner = owner;
            Account = account;
            GameId = game.GameId;
            Mode = game.GameMode;
            TeamId = local.TeamId;
            SelfId = local.SummonerId;
            DurationSeconds = game.GameLengthSeconds;
        }

        internal static LeaguePostgameReviewContext Create(LeagueClientSession owner, string account,
            LeagueEndOfGameSummary game, string phase)
        {
            if (phase != "EndOfGame" || owner == null || !LeagueDynamicMessageService.SafePuuid(account) ||
                game?.Available != true || game.GameId <= 0 || game.Players == null) return null;
            var local = game.Players.Where(x => x != null && x.IsLocalPlayer).Take(2).ToArray();
            if (local.Length != 1 || local[0].SummonerId <= 0 || local[0].IsBot) return null;
            return new LeaguePostgameReviewContext(owner, account, game, local[0]);
        }

        internal bool IsStandardTeams => (Mode == "CLASSIC" || Mode == "ARAM") && (TeamId == 100 || TeamId == 200);
    }

    internal sealed class LeaguePostgameReview
    {
        internal const int EventLimit = 24;
        internal string[] Events;
        internal int Total;
        internal bool HasTimeline;
        internal string[] Rating;

        internal static LeaguePostgameReview Project(LeaguePostgameReviewContext context, LeagueMatchTimeline timeline,
            LeaguePlayerMatchBreakdown breakdown = null)
        {
            if (context == null) return null;
            var rating = ProjectRating(context, breakdown);
            var hasTimeline = timeline != null && timeline.GameId == context.GameId && timeline.Frames.Count > 0;
            if (!hasTimeline && rating == null) return null;
            var until = context.DurationSeconds > 0 ? (context.DurationSeconds + 60L) * 1000L : TimeSpan.FromHours(12).TotalMilliseconds;
            var rows = new List<string>(EventLimit);
            var total = 0;
            var events = hasTimeline ? timeline.Events.Where(item => item != null && item.Timestamp >= 0 && item.Timestamp <= until) :
                Enumerable.Empty<LeagueMatchTimelineEvent>();
            var legacyFirstBlood = ReadLegacyFirstBlood(context, breakdown, events);
            foreach (var item in events)
            {
                var label = ReferenceEquals(item, legacyFirstBlood) ? UiTextRuntime.Text(UiTextKeys.LeagueTimelineSpecialFirstBlood) : EventLabel(item);
                if (label == null) continue;
                total++;
                if (rows.Count == EventLimit) continue;
                var team = Team(item, context);
                var row = LeagueMatchTimelineParser.Time(item.Timestamp) + " · " + label;
                if (team.HasValue)
                    row += " · " + UiTextRuntime.Text(team.Value == context.TeamId ? UiTextKeys.LeaguePostgameReviewAllied : UiTextKeys.LeaguePostgameReviewEnemy);
                rows.Add(row);
            }
            return new LeaguePostgameReview { Events = rows.ToArray(), Total = total, HasTimeline = hasTimeline,
                Rating = rating ?? (context.IsStandardTeams
                    ? new[] { UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewRatingUnavailable) } : Array.Empty<string>()) };
        }

        private static LeagueMatchTimelineEvent ReadLegacyFirstBlood(LeaguePostgameReviewContext context,
            LeaguePlayerMatchBreakdown breakdown, IEnumerable<LeagueMatchTimelineEvent> events)
        {
            if (!HasStandardHistoryRoster(context, breakdown) || events.Any(x => x.Type == "CHAMPION_SPECIAL_KILL" &&
                LeagueMatchTimelineParser.Text(x.Data, "killType") == "KILL_FIRST_BLOOD")) return null;
            var players = breakdown.Participants;
            if (players.Any(p => p.RawBooleanStats == null || !p.RawBooleanStats.ContainsKey("firstBloodKill"))) return null;
            var winners = players.Where(p => p.RawBooleanStats["firstBloodKill"]).Take(2).ToArray();
            if (winners.Length != 1) return null;
            var first = events.FirstOrDefault(x => x.Type == "CHAMPION_KILL" && x.KillerId > 0 && x.VictimId > 0);
            var victim = first == null ? null : players.FirstOrDefault(p => p.ParticipantId == first.VictimId);
            return first != null && first.KillerId == winners[0].ParticipantId && victim != null && victim.TeamId != winners[0].TeamId ? first : null;
        }

        private static bool HasStandardHistoryRoster(LeaguePostgameReviewContext context, LeaguePlayerMatchBreakdown breakdown)
        {
            var match = breakdown?.Match;
            var players = breakdown?.Participants;
            return context.IsStandardTeams && match != null && match.GameId == context.GameId && match.GameMode == context.Mode &&
                match.DataSource == LeaguePlayerHistorySource.Lcu && match.RosterIdentitiesComplete && players?.Count == 10 &&
                players.All(p => p != null && p.ParticipantId > 0 && p.ParticipantId <= 20 && !(p.PlayerSubteamId > 0) &&
                    LeagueDynamicMessageService.SafePuuid(p.PuuId)) && players.Count(p => p.TeamId == 100) == 5 &&
                players.Count(p => p.TeamId == 200) == 5 && players.Select(p => p.ParticipantId).Distinct().Count() == 10 &&
                players.Select(p => p.PuuId).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 10 &&
                players.Count(p => p.PuuId == context.Account && p.TeamId == context.TeamId && p.ParticipantId == match.ParticipantId) == 1;
        }

        private static string[] ProjectRating(LeaguePostgameReviewContext context, LeaguePlayerMatchBreakdown breakdown)
        {
            if (!HasStandardHistoryRoster(context, breakdown)) return null;
            var match = breakdown.Match;
            var players = breakdown.Participants;
            var teams = breakdown.Teams;
            if (match.ParticipantRoster?.Length != 10 || teams?.Count != 2 || teams.Any(t => t == null || !t.Win.HasValue) ||
                teams.Count(t => t.Win == true) != 1 || !teams.Select(x => x.TeamId).OrderBy(x => x).SequenceEqual(new[] { 100, 200 }) ||
                players.Any(p => !p.CreepScoreAvailable || !p.HasScoreInputs)) return null;

            var scores = players.Select(p => new { Player = p, Score = LeagueHistoryAkariScore.CalculateSingle(match, p, teams, false) }).ToArray();
            if (scores.Any(x => x.Score == null)) return null;
            var max = scores.Max(x => Math.Round(x.Score.Total, 2, MidpointRounding.AwayFromZero));
            var top = scores.Where(x => Math.Round(x.Score.Total, 2, MidpointRounding.AwayFromZero) == max).ToArray();
            var names = top.Select(x => DisplayName(x.Player)).ToArray();
            if (names.Any(string.IsNullOrWhiteSpace) || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length) return null;
            var namesLabel = string.Join("、", names.Take(3));
            if (names.Length > 3) namesLabel = LeagueQueueText.Format(UiTextKeys.LeaguePostgameReviewRatingMore, namesLabel, names.Length);
            var scoreLabel = LeagueQueueText.Format(UiTextKeys.LeaguePostgameReviewRating, namesLabel, RatingNumber(max));
            if (top.Length > 1) return new[] { scoreLabel, UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewRatingTied) };
            var score = top[0].Score;
            return new[] { scoreLabel, LeagueQueueText.Format(UiTextKeys.LeaguePostgameReviewRatingFactors,
                RatingNumber(score.Kda), RatingNumber(score.WinRate), RatingNumber(score.Damage), RatingNumber(score.DamageTaken),
                RatingNumber(score.Healing), RatingNumber(score.Cs), RatingNumber(score.Gold), RatingNumber(score.Participation), RatingNumber(score.Vision)) };
        }

        private static string DisplayName(LeaguePlayerMatchParticipant player)
        {
            var label = player.PlayerName;
            return !string.IsNullOrWhiteSpace(label) && label.Length <= 128 && !label.Any(char.IsControl) ? label : null;
        }

        private static string RatingNumber(double value) => value.ToString("0.00", CultureInfo.CurrentCulture);

        private static long? Team(LeagueMatchTimelineEvent entry, LeaguePostgameReviewContext context)
        {
            if (!context.IsStandardTeams) return null;
            var killer = LeagueMatchTimelineParser.Number(entry.Data, "killerTeamId");
            var defending = entry.Type == "BUILDING_KILL" ? LeagueMatchTimelineParser.Number(entry.Data, "teamId") : null;
            var attacker = defending == 100 || defending == 200 ? 300 - defending : null;
            if (killer == 100 || killer == 200)
                return !attacker.HasValue || attacker == killer ? killer : null;
            return !killer.HasValue ? attacker : null;
        }

        private static string EventLabel(LeagueMatchTimelineEvent entry)
        {
            if (entry.Type == "CHAMPION_SPECIAL_KILL")
                return LeagueMatchTimelineParser.SpecialEventDetail(entry, UiTextRuntime.Text);
            if (entry.Type == "ELITE_MONSTER_KILL")
            {
                switch (LeagueMatchTimelineParser.Text(entry.Data, "monsterType"))
                {
                    case "DRAGON":
                        return UiTextRuntime.Text(LeagueMatchTimelineParser.Text(entry.Data, "monsterSubType") == "ELDER_DRAGON"
                            ? UiTextKeys.LeaguePostgameReviewElder : UiTextKeys.LeagueJungleDragons);
                    case "BARON_NASHOR": return UiTextRuntime.Text(UiTextKeys.LeagueJungleBarons);
                    case "RIFTHERALD": return UiTextRuntime.Text(UiTextKeys.LeagueJungleHeralds);
                    case "HORDE": return UiTextRuntime.Text(UiTextKeys.LeagueJungleGrubs);
                    case "VILEMAW": return UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewVilemaw);
                    default: return null;
                }
            }
            if (entry.Type != "BUILDING_KILL") return null;
            switch (LeagueMatchTimelineParser.Text(entry.Data, "buildingType"))
            {
                case "TOWER_BUILDING": return UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewTower);
                case "INHIBITOR_BUILDING": return UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewInhibitor);
                case "NEXUS_BUILDING": return UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewNexus);
                default: return null;
            }
        }

        internal string Status => !HasTimeline ? UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewTimelineUnavailable) :
            Events.Length == 0 ? UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewEmpty) :
            Total > Events.Length ? LeagueQueueText.Format(UiTextKeys.LeaguePostgameReviewLimited, Events.Length, Total) : string.Empty;
    }
}
