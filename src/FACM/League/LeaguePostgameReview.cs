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
        internal readonly int TeamId, DurationSeconds, QueueId, ChampionId;
        internal readonly int? ArenaSubteam;
        internal readonly IReadOnlyDictionary<int, int> ArenaPlacements;

        private LeaguePostgameReviewContext(LeagueClientSession owner, string account, LeagueEndOfGameSummary game,
            LeagueEndOfGamePlayerLine local)
        {
            Owner = owner;
            Account = account;
            GameId = game.GameId;
            Mode = game.GameMode;
            TeamId = local.TeamId;
            ChampionId = local.ChampionId;
            SelfId = local.SummonerId;
            DurationSeconds = game.GameLengthSeconds;
            QueueId = game.QueueId;
            ArenaSubteam = local.Subteam;
            ArenaPlacements = game.VerifiedArenaSubteams()?.ToDictionary(group => group.Key, group => group.First().Placement.Value);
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
        internal bool IsArena => Mode == "CHERRY";
        internal bool CanReadMatchDetails => IsStandardTeams || IsArena && ArenaSubteam.HasValue && ArenaPlacements != null;
    }

    internal sealed class LeaguePostgameReview
    {
        internal const int EventsPerPage = 24;
        private const int DurationToleranceSeconds = 60;
        private readonly string[] _events, _personalEvents;
        private readonly bool _hasTimeline;
        internal readonly string[] Rating, Economy;

        private LeaguePostgameReview(string[] events, string[] personalEvents, bool hasTimeline, string[] rating, string[] economy)
        {
            _events = events;
            _personalEvents = personalEvents;
            _hasTimeline = hasTimeline;
            Rating = rating;
            Economy = economy;
        }

        internal bool CanFilterPersonal => _personalEvents.Length > 0;
        internal int PageCount => PageCountFor(false);

        internal int PageCountFor(bool personalOnly) =>
            Math.Max(1, ((personalOnly ? _personalEvents : _events).Length + EventsPerPage - 1) / EventsPerPage);

        internal string[] EventsAtPage(int page, bool personalOnly = false)
        {
            var selected = personalOnly ? _personalEvents : _events;
            if (page < 1 || page > PageCountFor(personalOnly)) return Array.Empty<string>();
            var start = (page - 1) * EventsPerPage;
            var rows = new string[Math.Min(EventsPerPage, selected.Length - start)];
            Array.Copy(selected, start, rows, 0, rows.Length);
            return rows;
        }

        internal string PageStatus(int page, bool personalOnly = false)
        {
            var pages = PageCountFor(personalOnly);
            var count = (personalOnly ? _personalEvents : _events).Length;
            if (page < 1 || page > pages) return string.Empty;
            if (!_hasTimeline) return UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewTimelineUnavailable);
            if (count == 0) return UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewEmpty);
            if (pages == 1) return string.Empty;
            return LeagueQueueText.Format(UiTextKeys.LeaguePostgameReviewPage, page, pages,
                (page - 1) * EventsPerPage + 1, Math.Min(page * EventsPerPage, count), count);
        }

        internal static LeaguePostgameReview Project(LeaguePostgameReviewContext context, LeagueMatchTimeline timeline,
            LeaguePlayerMatchBreakdown breakdown = null)
        {
            if (context == null) return null;
            var history = HasHistoryRoster(context, breakdown) ? breakdown : null;
            var rating = ProjectRating(context, history);
            var hasTimeline = timeline != null && timeline.GameId == context.GameId && timeline.Frames.Count > 0;
            if (!hasTimeline && rating == null) return null;
            var until = context.DurationSeconds > 0 ? (context.DurationSeconds + (long)DurationToleranceSeconds) * 1000L : TimeSpan.FromHours(12).TotalMilliseconds;
            var rows = new List<string>(EventsPerPage);
            var personal = new List<string>();
            var events = hasTimeline ? timeline.Events.Where(item => item != null && item.Timestamp >= 0 && item.Timestamp <= until) :
                Enumerable.Empty<LeagueMatchTimelineEvent>();
            var legacyFirstBlood = ReadLegacyFirstBlood(context, history, events);
            var participants = hasTimeline ? history?.Participants.ToDictionary(p => p.ParticipantId) : null;
            foreach (var item in events)
            {
                var label = ReferenceEquals(item, legacyFirstBlood) ? UiTextRuntime.Text(UiTextKeys.LeagueTimelineSpecialFirstBlood) : EventLabel(item);
                if (label == null) continue;
                LeaguePlayerMatchParticipant killer = null;
                participants?.TryGetValue(item.KillerId, out killer);
                var team = TeamLabel(item, context, killer);
                var row = LeagueMatchTimelineParser.Time(item.Timestamp) + " · " + label;
                if (team != null)
                {
                    row += " · " + team;
                    if (context.IsStandardTeams && killer?.PuuId == context.Account)
                    {
                        row += " · " + UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewPersonal);
                        personal.Add(row);
                    }
                    else if (context.IsStandardTeams && killer?.TeamId == context.TeamId &&
                        IsVerifiedObjectiveAssist(item, context.TeamId, history.Match.ParticipantId, participants))
                    {
                        row += " · " + UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewPersonalAssist);
                        personal.Add(row);
                    }
                }
                rows.Add(row);
            }
            return new LeaguePostgameReview(rows.ToArray(), personal.ToArray(), hasTimeline, rating ?? (context.IsStandardTeams || context.IsArena
                ? new[] { UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewRatingUnavailable) } : Array.Empty<string>()),
                ProjectEconomy(context, history, hasTimeline ? timeline : null));
        }

        private static string[] ProjectEconomy(LeaguePostgameReviewContext context, LeaguePlayerMatchBreakdown history,
            LeagueMatchTimeline timeline)
        {
            if (context.Mode != "CLASSIC" || history == null || timeline == null || context.DurationSeconds <= 0)
                return Array.Empty<string>();
            var result = new List<string>(3);
            var durationMs = 1000L * context.DurationSeconds;
            foreach (var minute in new[] { 10, 15, 20 })
            {
                var mark = minute * 60000L;
                var frame = timeline.Frames.FirstOrDefault(f => f != null && f.Timestamp >= mark &&
                    f.Timestamp <= mark + 10000 && f.Timestamp <= durationMs);
                if (frame == null || timeline.Frames.Count(f => f?.Timestamp == frame.Timestamp) != 1 ||
                    frame.Participants.Count != history.Participants.Count) continue;
                long ally = 0, enemy = 0;
                Dictionary<string, object> self = null;
                foreach (var player in history.Participants)
                {
                    if (!frame.Participants.TryGetValue(player.ParticipantId, out var stats) ||
                        !TryEconomyNumber(stats, "totalGold", 1000000, out var gold) || gold <= 0)
                    { ally = 0; break; }
                    if (player.TeamId == context.TeamId) ally += gold;
                    else enemy += gold;
                    if (player.ParticipantId == history.Match.ParticipantId) self = stats;
                }
                if (ally <= 0 || enemy <= 0 || self == null) continue;
                var difference = (ally - enemy).ToString("+0;-0;0", CultureInfo.InvariantCulture);
                var text = LeagueQueueText.Format(UiTextKeys.LeaguePostgameEconomyCheckpoint,
                    LeagueMatchTimelineParser.Time(frame.Timestamp), ally, enemy, difference);
                if (TryEconomyNumber(self, "minionsKilled", 10000, out var lane) &&
                    TryEconomyNumber(self, "jungleMinionsKilled", 10000, out var jungle))
                    text += LeagueQueueText.Format(UiTextKeys.LeaguePostgameEconomyCs, lane + jungle);
                result.Add(text);
            }
            return result.ToArray();
        }

        private static bool TryEconomyNumber(Dictionary<string, object> row, string key, long maximum, out long number)
        {
            number = -1;
            if (row == null || !row.TryGetValue(key, out var raw)) return false;
            if (raw is int i) number = i;
            else if (raw is long l) number = l;
            return number >= 0 && number <= maximum;
        }

        private static bool IsVerifiedObjectiveAssist(LeagueMatchTimelineEvent entry, int team, int selfId,
            IReadOnlyDictionary<int, LeaguePlayerMatchParticipant> participants)
        {
            if (entry.Type != "ELITE_MONSTER_KILL" || entry.Data == null ||
                !entry.Data.TryGetValue("assistingParticipantIds", out var raw) || !(raw is object[] ids) ||
                ids.Length == 0 || ids.Length > 4) return false;
            var seen = new HashSet<int>();
            foreach (var value in ids)
            {
                if (!(value is int id) || id == entry.KillerId || !seen.Add(id) ||
                    !participants.TryGetValue(id, out var player) || player.TeamId != team) return false;
            }
            return seen.Contains(selfId);
        }

        private static LeagueMatchTimelineEvent ReadLegacyFirstBlood(LeaguePostgameReviewContext context,
            LeaguePlayerMatchBreakdown breakdown, IEnumerable<LeagueMatchTimelineEvent> events)
        {
            if (!context.IsStandardTeams || breakdown == null || events.Any(x => x.Type == "CHAMPION_SPECIAL_KILL" &&
                LeagueMatchTimelineParser.Text(x.Data, "killType") == "KILL_FIRST_BLOOD")) return null;
            var players = breakdown.Participants;
            if (players.Any(p => p.RawBooleanStats == null || !p.RawBooleanStats.ContainsKey("firstBloodKill"))) return null;
            var winners = players.Where(p => p.RawBooleanStats["firstBloodKill"]).Take(2).ToArray();
            if (winners.Length != 1) return null;
            var first = events.FirstOrDefault(x => x.Type == "CHAMPION_KILL" && x.KillerId > 0 && x.VictimId > 0);
            var victim = first == null ? null : players.FirstOrDefault(p => p.ParticipantId == first.VictimId);
            var winner = winners[0];
            return first != null && first.KillerId == winner.ParticipantId && victim != null && victim.TeamId != winner.TeamId &&
                TeamLabel(first, context, winner) != null ? first : null;
        }

        private static bool HasHistoryRoster(LeaguePostgameReviewContext context, LeaguePlayerMatchBreakdown breakdown)
        {
            var match = breakdown?.Match;
            var players = breakdown?.Participants;
            if (!context.CanReadMatchDetails || match == null || match.GameId != context.GameId || match.GameMode != context.Mode ||
                match.DataSource != LeaguePlayerHistorySource.Lcu || !match.RosterIdentitiesComplete || players == null ||
                players.Count < 4 || players.Count > 20 || players.Any(p => p == null || p.ParticipantId <= 0 || p.ParticipantId > 20 ||
                    !LeagueDynamicMessageService.SafePuuid(p.PuuId)) || players.Select(p => p.ParticipantId).Distinct().Count() != players.Count ||
                players.Select(p => p.PuuId).Distinct(StringComparer.OrdinalIgnoreCase).Count() != players.Count) return false;
            var self = players.SingleOrDefault(p => p.PuuId == context.Account && p.ParticipantId == match.ParticipantId);
            if (self == null || (context.ChampionId > 0 && self.ChampionId > 0 &&
                context.ChampionId != self.ChampionId)) return false;
            if (context.QueueId > 0 && match.QueueId > 0 && context.QueueId != match.QueueId) return false;
            // Both sources can round differently. A material disagreement still
            // cannot safely corroborate the history roster for this finished match.
            if (context.DurationSeconds > 0 && match.GameDurationSeconds > 0 &&
                Math.Abs((long)context.DurationSeconds - match.GameDurationSeconds) > DurationToleranceSeconds) return false;
            if (context.IsStandardTeams)
                return players.Count == 10 && self.TeamId == context.TeamId && players.All(p => !(p.PlayerSubteamId > 0)) &&
                    players.Count(p => p.TeamId == 100) == 5 && players.Count(p => p.TeamId == 200) == 5;
            if (context.QueueId > 0 && context.QueueId != match.QueueId || self.PlayerSubteamId != context.ArenaSubteam) return false;
            var groups = players.GroupBy(p => p.PlayerSubteamId.GetValueOrDefault()).ToArray();
            var size = LeagueCherryTeams.SubteamSize(context.QueueId);
            return groups.Length == context.ArenaPlacements.Count && groups.All(group =>
                context.ArenaPlacements.TryGetValue(group.Key, out var placement) && group.Count() == size &&
                group.All(p => p.SubteamPlacement == placement));
        }

        private static string[] ProjectRating(LeaguePostgameReviewContext context, LeaguePlayerMatchBreakdown breakdown)
        {
            if (breakdown == null) return null;
            var match = breakdown.Match;
            var players = breakdown.Participants;
            var teams = breakdown.Teams;
            if (match.ParticipantRoster?.Length != players.Count || teams == null || teams.Any(t => t == null || !t.Win.HasValue) ||
                players.Any(p => !p.CreepScoreAvailable || !p.HasScoreInputs)) return null;
            if (context.IsArena)
            {
                if (teams.Count != context.ArenaPlacements.Count || teams.Select(t => t.TeamId).Distinct().Count() != teams.Count ||
                    teams.Any(t => !t.IsCherry || !context.ArenaPlacements.TryGetValue(t.TeamId, out var placement) ||
                        t.SubteamPlacement != placement || t.PlayerCount != LeagueCherryTeams.SubteamSize(context.QueueId)) ||
                    !teams.Any(t => t.Win == true) || !teams.Any(t => t.Win == false)) return null;
            }
            else if (teams.Count != 2 || teams.Count(t => t.Win == true) != 1 ||
                !teams.Select(t => t.TeamId).OrderBy(id => id).SequenceEqual(new[] { 100, 200 })) return null;

            var scores = players.Select(p => new { Player = p, Score = LeagueHistoryAkariScore.CalculateSingle(match, p, teams, context.IsArena) }).ToArray();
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

        private static string TeamLabel(LeagueMatchTimelineEvent entry, LeaguePostgameReviewContext context,
            LeaguePlayerMatchParticipant killer)
        {
            if (context.IsArena && killer?.PlayerSubteamId is int squad)
                return squad == context.ArenaSubteam ? UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewAllied) :
                    LeagueQueueText.Format(UiTextKeys.LeaguePostgameReviewArenaSquad, squad);
            if (!context.IsStandardTeams) return null;
            if (!TryStandardSide(entry.Data, "killerTeamId", out var reported)) return null;
            long? defending = null;
            if (entry.Type == "BUILDING_KILL" && !TryStandardSide(entry.Data, "teamId", out defending)) return null;
            var attacker = defending.HasValue ? 300 - defending : null;
            var inferred = (long?)killer?.TeamId;
            var team = reported ?? attacker ?? inferred;
            if (!team.HasValue || attacker.HasValue && team != attacker || inferred.HasValue && team != inferred) return null;
            return UiTextRuntime.Text(team == context.TeamId ? UiTextKeys.LeaguePostgameReviewAllied : UiTextKeys.LeaguePostgameReviewEnemy);
        }

        // An absent side can use the verified roster fallback; a reported but
        // malformed side cannot corroborate a player or their personal timeline.
        private static bool TryStandardSide(Dictionary<string, object> data, string key, out long? side)
        {
            side = null;
            if (data == null || !data.TryGetValue(key, out var raw) || raw == null) return true;
            side = LeagueMatchTimelineParser.Number(data, key);
            return side == 100 || side == 200;
        }

        private static string EventLabel(LeagueMatchTimelineEvent entry)
        {
            if (entry.Type == "CHAMPION_SPECIAL_KILL" || entry.Type == "TURRET_PLATE_DESTROYED")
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
    }
}
