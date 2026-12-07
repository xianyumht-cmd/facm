using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal static class LeaguePostgameReviewSmokeTest
    {
        internal static void Validate()
        {
            ValidateScopedScoreboard();
            const long gameId = 4000000008L;
            var owner = new LeagueClientSession("LeagueClientUx", 10, 29010, "fixture", "https", "test", "HN1");
            var game = new LeagueEndOfGameSummary { Available = true, GameId = gameId, GameMode = "CLASSIC",
                GameLengthSeconds = 1800, QueueId = 430, Players = new[] { new LeagueEndOfGamePlayerLine { IsLocalPlayer = true, TeamId = 100, SummonerId = 41, ChampionId = 22 } } };
            var context = LeaguePostgameReviewContext.Create(owner, "owner-fixture", game, "EndOfGame");
            Require(context != null && context.GameId == gameId && context.SelfId == 41 &&
                LeaguePostgameReviewContext.Create(owner, "owner-fixture", game, "Lobby") == null &&
                LeaguePostgameReviewContext.Create(null, "owner-fixture", game, "EndOfGame") == null,
                "The current-account postgame review context must preserve the exact game ID and phase.");
            var data = new[] {
                new { type = "BUILDING_KILL", timestamp = 40000, details = "contradictory" },
                new { type = "CHAMPION_SPECIAL_KILL", timestamp = 10000, details = "one" },
                new { type = "ELITE_MONSTER_KILL", timestamp = 20000, details = "dragon" },
                new { type = "UNTRUSTED_VALUE", timestamp = 4000, details = "untrusted" },
                new { type = "ELITE_MONSTER_KILL", timestamp = 1880000, details = "late" }
            };
            var serializer = new JavaScriptSerializer();
            var timeline = LeagueMatchTimelineParser.Parse(Encoding.UTF8.GetBytes(serializer.Serialize(new { gameId,
                frames = new[] { new { timestamp = 0, events = data.Select(x => new { x.type, x.timestamp,
                    killType = x.details == "one" ? "KILL_FIRST_BLOOD" : null, monsterType = "DRAGON",
                    monsterSubType = "ELDER_DRAGON", buildingType = "TOWER_BUILDING", teamId = 100, killerTeamId = 100 }).ToArray() } }
            })), gameId, false);
            var result = LeaguePostgameReview.Project(context, timeline);
            Require(result?.EventsAtPage(1).Length == 3 && result.EventsAtPage(1)[0] == "0:10 · " + UiTextRuntime.Text(UiTextKeys.LeagueTimelineSpecialFirstBlood) +
                " · " + UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewAllied) &&
                result.EventsAtPage(1)[1].Contains(UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewElder)) &&
                result.EventsAtPage(1)[2] == "0:40 · " + UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewTower),
                "Key events must stay chronological and drop contradictory team, unrelated and implausibly late values.");
            Require(LeaguePostgameReview.Project(context, new LeagueMatchTimeline { GameId = gameId }) == null &&
                LeaguePostgameReview.Project(context, new LeagueMatchTimeline { GameId = gameId + 1 }) == null,
                "Missing or different-game timeline was projected as safe data.");
            timeline.Events.Clear();
            result = LeaguePostgameReview.Project(context, timeline);
            Require(result?.EventsAtPage(1).Length == 0 && result.PageStatus(1) == UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewEmpty),
                "A valid timeline without recognized events must remain distinguishable from an unavailable read.");
            timeline.Events.AddRange(Enumerable.Range(0, 29).Select(second => new LeagueMatchTimelineEvent {
                Type = "BUILDING_KILL", Timestamp = second * 1000,
                Data = new Dictionary<string, object> { ["buildingType"] = second == 28 ? "NEXUS_BUILDING" : "TOWER_BUILDING", ["teamId"] = 200 }
            }));
            result = LeaguePostgameReview.Project(context, timeline);
            var firstPage = result?.EventsAtPage(1);
            var lastPage = result?.EventsAtPage(2);
            Require(firstPage?.Length == LeaguePostgameReview.EventsPerPage && result.PageCount == 2 && lastPage?.Length == 5 &&
                firstPage.Last().StartsWith("0:23 · ", StringComparison.Ordinal) && lastPage.First().StartsWith("0:24 · ", StringComparison.Ordinal) &&
                lastPage.Last() == "0:28 · " + UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewNexus) + " · " + UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewAllied) &&
                result.PageStatus(2) == LeagueQueueText.Format(UiTextKeys.LeaguePostgameReviewPage, 2, 2, 25, 29, 29) &&
                result.EventsAtPage(0).Length == 0 && result.EventsAtPage(int.MaxValue).Length == 0 && result.PageStatus(3) == string.Empty,
                "All known events must remain chronological across bounded pages, including the last objective and its verified attribution.");
            timeline.Events.RemoveRange(24, 5);
            result = LeaguePostgameReview.Project(context, timeline);
            Require(result.PageCount == 1 && result.EventsAtPage(1).Length == 24 && result.PageStatus(1) == string.Empty,
                "An exact single page does not need navigation or a range summary.");
            game.GameMode = "CHERRY";
            context = LeaguePostgameReviewContext.Create(owner, "owner-fixture", game, "EndOfGame");
            Require(LeaguePostgameReview.Project(context, timeline).EventsAtPage(1)[0] == "0:00 · " + UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewTower),
                "Special modes must not inherit the standard two-team attribution.");
            game.GameMode = "CLASSIC";
            context = LeaguePostgameReviewContext.Create(owner, "owner-fixture", game, "EndOfGame");
            ValidateRatingAndLegacyFirstBlood(context);
            ValidateArenaRating(owner, gameId, 1700, 2, 8);
            ValidateArenaRating(owner, gameId, 1740, 3, 6);
        }

        private static void ValidateRatingAndLegacyFirstBlood(LeaguePostgameReviewContext context)
        {
            var members = Enumerable.Range(1, 10).Select(i => new LeaguePlayerMatchSummary
            {
                ParticipantId = i, PuuId = i == 1 ? context.Account : "test-peer-" + i, TeamId = i <= 5 ? 100 : 200,
                Kills = i == 1 ? 12 : 1, Deaths = 1, Assists = i == 1 ? 8 : 2, CreepScore = i == 1 ? 210 : 20,
                DamageDealtToChampions = i == 1 ? 9000 : 1000, DamageTaken = 1000, TotalHeal = 100,
                GoldEarned = i == 1 ? 12000 : 1300, VisionScore = 10, ParticipantResolved = true, StatisticsAvailable = true,
                WinResult = i <= 5 ? "win" : "loss"
            }).ToArray();
            var breakdown = new LeaguePlayerMatchBreakdown
            {
                Match = new LeaguePlayerMatchSummary { DataSource = LeaguePlayerHistorySource.Lcu, GameId = context.GameId,
                    GameMode = context.Mode, GameType = "MATCHED_GAME", GameDurationSeconds = context.DurationSeconds, ParticipantId = 1,
                    ParticipantRoster = members, RosterIdentitiesComplete = true },
                Participants = members.Select(x => new LeaguePlayerMatchParticipant { ParticipantId = x.ParticipantId,
                    PuuId = x.PuuId, TeamId = x.TeamId, ChampionId = x.ParticipantId == 1 ? 22 : 0, PlayerName = "Fixture " + x.ParticipantId, HasScoreInputs = true,
                    CreepScoreAvailable = true, RawBooleanStats = new Dictionary<string, bool> { ["firstBloodKill"] = x.ParticipantId == 1 }
                }).ToList(),
                Teams = new List<LeagueMatchTeamScore> { new LeagueMatchTeamScore { TeamId = 100, Win = true },
                    new LeagueMatchTeamScore { TeamId = 200, Win = false } }
            };
            var timeline = new LeagueMatchTimeline { GameId = context.GameId };
            timeline.Frames.Add(new LeagueMatchTimelineFrame { Timestamp = 0 });
            timeline.Events.Add(new LeagueMatchTimelineEvent { Type = "CHAMPION_KILL", Timestamp = 80000, KillerId = 1, VictimId = 6 });
            var goldFrame = new LeagueMatchTimelineFrame { Timestamp = 603000 };
            foreach (var member in breakdown.Participants)
                goldFrame.Participants.Add(member.ParticipantId, new Dictionary<string, object> {
                    ["totalGold"] = member.TeamId == 100 ? 2000 : 1800,
                    ["minionsKilled"] = 72, ["jungleMinionsKilled"] = 8 });
            timeline.Frames.Add(goldFrame);
            var economy = LeaguePostgameReview.Project(context, timeline, breakdown).Economy;
            Require(economy.SequenceEqual(new[] {
                LeagueQueueText.Format(UiTextKeys.LeaguePostgameEconomyCheckpoint, "10:03", 10000, 9000, "+1000") +
                LeagueQueueText.Format(UiTextKeys.LeaguePostgameEconomyCs, 80) }),
                "The exact observed checkpoint must show both team totals and verified personal farm.");
            goldFrame.Participants[1].Remove("jungleMinionsKilled");
            Require(LeaguePostgameReview.Project(context, timeline, breakdown).Economy.Single() ==
                LeagueQueueText.Format(UiTextKeys.LeaguePostgameEconomyCheckpoint, "10:03", 10000, 9000, "+1000"),
                "Missing farm must not discard independently confirmed economy or become zero.");
            goldFrame.Participants[6].Remove("totalGold");
            Require(LeaguePostgameReview.Project(context, timeline, breakdown).Economy.Length == 0 &&
                LeaguePostgameReview.Project(context, timeline).Economy.Length == 0,
                "Incomplete opponent data or unmatched roster must not yield an economy lead.");
            timeline.Frames.Remove(goldFrame);
            var review = LeaguePostgameReview.Project(context, timeline, breakdown);
            Require(review.Rating.Length == 2 && review.Rating[0].Contains("Fixture 1") && review.EventsAtPage(1).Length == 1 &&
                review.EventsAtPage(1)[0].Contains(UiTextRuntime.Text(UiTextKeys.LeagueTimelineSpecialFirstBlood)) &&
                review.EventsAtPage(1)[0].EndsWith(UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewAllied) + " · " +
                    UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewPersonal), StringComparison.Ordinal),
                "A complete match did not identify its top reference score or the corroborated legacy first blood.");
            timeline.Events.Add(new LeagueMatchTimelineEvent { Type = "ELITE_MONSTER_KILL", Timestamp = 90000, KillerId = 6,
                Data = new Dictionary<string, object> { ["monsterType"] = "DRAGON", ["killerTeamId"] = 100 } });
            Require(LeaguePostgameReview.Project(context, timeline, breakdown).EventsAtPage(1)[1] ==
                "1:30 · " + UiTextRuntime.Text(UiTextKeys.LeagueJungleDragons),
                "Conflicting event and matched history ownership must leave the event's side blank.");
            var legacyKill = timeline.Events[0];
            legacyKill.Data = new Dictionary<string, object> { ["killerTeamId"] = 200 };
            var conflictingFirstBlood = LeaguePostgameReview.Project(context, timeline, breakdown);
            Require(conflictingFirstBlood.Rating.SequenceEqual(review.Rating) &&
                conflictingFirstBlood.EventsAtPage(1).Single() == "1:30 · " + UiTextRuntime.Text(UiTextKeys.LeagueJungleDragons),
                "A conflicting killer side must suppress inferred first blood without removing independent objective or rating.");
            legacyKill.Data["killerTeamId"] = 100;
            Require(LeaguePostgameReview.Project(context, timeline, breakdown).EventsAtPage(1)[0]
                .Contains(UiTextRuntime.Text(UiTextKeys.LeagueTimelineSpecialFirstBlood)),
                "An explicit killer side that agrees with the roster must preserve inferred first blood.");
            foreach (var malformed in new object[] { -100, 100.5m, false, "not-a-team" })
            {
                legacyKill.Data["killerTeamId"] = malformed;
                var invalidSide = LeaguePostgameReview.Project(context, timeline, breakdown);
                Require(invalidSide.Rating.SequenceEqual(review.Rating) && !invalidSide.CanFilterPersonal &&
                    invalidSide.EventsAtPage(1).Single() == "1:30 · " + UiTextRuntime.Text(UiTextKeys.LeagueJungleDragons),
                    "A malformed explicit side must not silently fall back to the roster for legacy first blood.");
            }
            legacyKill.Data = null;
            var malformedTower = new LeagueMatchTimelineEvent { Type = "BUILDING_KILL", Timestamp = 95000, KillerId = 1,
                Data = new Dictionary<string, object> { ["buildingType"] = "TOWER_BUILDING", ["teamId"] = "?" } };
            timeline.Events.Add(malformedTower);
            var towerReview = LeaguePostgameReview.Project(context, timeline, breakdown);
            Require(towerReview.EventsAtPage(1).Last() == "1:35 · " + UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewTower) &&
                towerReview.EventsAtPage(1, true).Length == 1,
                "A malformed defender side keeps the tower event visible but not as a personal action.");
            malformedTower.Data.Remove("teamId");
            Require(LeaguePostgameReview.Project(context, timeline, breakdown).EventsAtPage(1, true).Length == 2,
                "An omitted side still permits the independently verified roster fallback.");
            timeline.Events.Remove(malformedTower);
            timeline.Events[1].KillerId = 1;
            timeline.Events[1].Data["killerTeamId"] = 200;
            Require(LeaguePostgameReview.Project(context, timeline, breakdown).EventsAtPage(1)[1] ==
                "1:30 · " + UiTextRuntime.Text(UiTextKeys.LeagueJungleDragons),
                "Conflicting ownership must not claim a personal objective.");
            timeline.Events[1].Data["killerTeamId"] = 100;
            var self = breakdown.Participants.Single(x => x.PuuId == context.Account);
            self.ChampionId = 51;
            var mismatched = LeaguePostgameReview.Project(context, timeline, breakdown);
            Require(!mismatched.CanFilterPersonal && mismatched.Rating.SequenceEqual(new[] {
                    UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewRatingUnavailable) }) &&
                mismatched.EventsAtPage(1).Single().Contains(UiTextRuntime.Text(UiTextKeys.LeagueJungleDragons)),
                "A conflicting local champion must suppress history-derived claims without hiding independently verified events.");
            self.ChampionId = 0;
            Require(LeaguePostgameReview.Project(context, timeline, breakdown).CanFilterPersonal,
                "An omitted historical champion is not evidence of a different match.");
            self.ChampionId = 22;
            breakdown.Match.GameDurationSeconds = context.DurationSeconds - 61;
            var durationMismatch = LeaguePostgameReview.Project(context, timeline, breakdown);
            Require(!durationMismatch.CanFilterPersonal && durationMismatch.Rating.SequenceEqual(new[] {
                    UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewRatingUnavailable) }) &&
                durationMismatch.EventsAtPage(1).Single().Contains(UiTextRuntime.Text(UiTextKeys.LeagueJungleDragons)),
                "A materially different match duration must not suppress the independent timeline or join its historical roster.");
            breakdown.Match.GameDurationSeconds = 0;
            Require(LeaguePostgameReview.Project(context, timeline, breakdown).CanFilterPersonal,
                "An omitted match duration must not be treated as conflicting evidence.");
            breakdown.Match.GameDurationSeconds = context.DurationSeconds;
            var personal = UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewPersonal);
            Require(LeaguePostgameReview.Project(context, timeline, breakdown).EventsAtPage(1)[1].EndsWith(personal, StringComparison.Ordinal) &&
                !LeaguePostgameReview.Project(context, timeline).EventsAtPage(1)[0].Contains(personal),
                "Only a matching participant in same-game history can mark a personal objective.");
            timeline.Events.Add(new LeagueMatchTimelineEvent { Type = "ELITE_MONSTER_KILL", Timestamp = 100000, KillerId = 6,
                Data = new Dictionary<string, object> { ["monsterType"] = "DRAGON", ["killerTeamId"] = 200 } });
            review = LeaguePostgameReview.Project(context, timeline, breakdown);
            Require(review.CanFilterPersonal && review.EventsAtPage(1).Length == 3 &&
                review.EventsAtPage(1, true).Length == 2 && review.EventsAtPage(1, true).All(x => x.EndsWith(personal, StringComparison.Ordinal)) &&
                !LeaguePostgameReview.Project(context, timeline).CanFilterPersonal,
                "Filtering must preserve only positively attributed personal events, never guess from team ownership.");
            var assisted = new LeagueMatchTimelineEvent { Type = "ELITE_MONSTER_KILL", Timestamp = 105000, KillerId = 2,
                Data = new Dictionary<string, object> { ["monsterType"] = "DRAGON", ["killerTeamId"] = 100,
                    ["assistingParticipantIds"] = new object[] { 1, 3 } } };
            timeline.Events.Add(assisted);
            var assistLabel = UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewPersonalAssist);
            review = LeaguePostgameReview.Project(context, timeline, breakdown);
            Require(review.EventsAtPage(1, true).Length == 3 && review.EventsAtPage(1, true).Last().EndsWith(assistLabel, StringComparison.Ordinal) &&
                !LeaguePostgameReview.Project(context, timeline).CanFilterPersonal,
                "An explicit verified allied objective assist belongs in the personal view, distinct from a finishing blow.");
            foreach (var unverified in new[] { new object[] { 1, 1 }, new object[] { "1" }, new object[] { 1, 6 },
                new object[] { 1, 2 }, new object[] { 1, 99 }, new object[] { 3 } })
            {
                assisted.Data["assistingParticipantIds"] = unverified;
                Require(LeaguePostgameReview.Project(context, timeline, breakdown).EventsAtPage(1, true).Length == 2,
                    "Malformed, conflicting or other-player assists must not count as personal.");
            }
            assisted.Data["assistingParticipantIds"] = new object[] { 1 };
            assisted.Data["killerTeamId"] = 200;
            Require(LeaguePostgameReview.Project(context, timeline, breakdown).EventsAtPage(1, true).Length == 2,
                "Conflicting objective ownership must not mark an assist.");
            timeline.Events.Remove(assisted);
            var plate = new LeagueMatchTimelineEvent { Type = "TURRET_PLATE_DESTROYED", Timestamp = 110000, KillerId = 1,
                Data = new Dictionary<string, object> { ["laneType"] = "BOT_LANE", ["teamId"] = 200 } };
            timeline.Events.Add(plate);
            var plateLabel = "1:50 · " + UiTextRuntime.Text(UiTextKeys.LeagueTimelineTurretPlate) + " · BOT";
            Require(LeaguePostgameReview.Project(context, timeline, breakdown).EventsAtPage(1, true).Last() ==
                plateLabel + " · " + UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewAllied) + " · " + personal &&
                LeaguePostgameReview.Project(context, timeline).EventsAtPage(1).Last() == plateLabel,
                "Show turret plates and source lane in the timeline, but only attribute them with verified player evidence.");
            timeline.Events.Remove(plate);
            timeline.Events.RemoveRange(1, 2);
            Require(LeaguePostgameReview.Project(context, null, breakdown).PageStatus(1) == UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewTimelineUnavailable),
                "An available rating did not survive missing timeline data.");
            members[9].VisionScore = null;
            review = LeaguePostgameReview.Project(context, timeline, breakdown);
            Require(review.Rating.SequenceEqual(new[] { UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewRatingUnavailable) }) && review.EventsAtPage(1).Length == 1,
                "Missing score input selected a winner or hid an independently verified timeline.");
            breakdown.Participants[9].RawBooleanStats.Clear();
            Require(LeaguePostgameReview.Project(context, timeline, breakdown).EventsAtPage(1).Length == 0,
                "A historical first blood was inferred from an incomplete set of source flags.");
            members[9].VisionScore = 10;
            members[0].Kills = 1; members[0].Assists = 2; members[0].CreepScore = 20;
            members[0].DamageDealtToChampions = 1000; members[0].GoldEarned = 1300;
            Require(LeaguePostgameReview.Project(context, timeline, breakdown).Rating[1] ==
                UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewRatingTied),
                "Players with equal scores at displayed precision must be presented as tied.");
            breakdown.Match.QueueId = 440;
            Require(LeaguePostgameReview.Project(context, null, breakdown) == null,
                "A known conflicting standard queue cannot verify the historical roster.");
            breakdown.Match.QueueId = context.QueueId;
            breakdown.Match.GameId++;
            Require(LeaguePostgameReview.Project(context, null, breakdown) == null,
                "Cross-game history data produced a rating.");
        }

        private static void ValidateArenaRating(LeagueClientSession owner, long gameId, int queueId, int size, int groups)
        {
            const string account = "owner-fixture";
            var members = Enumerable.Range(0, groups * size).Select(i => new LeaguePlayerMatchSummary
            {
                ParticipantId = i + 1, PuuId = i == 0 ? account : "arena-peer-" + i, TeamId = 100,
                PlayerSubteamId = i / size + 8, SubteamPlacement = i / size + 1,
                Kills = i == 0 ? 20 : 1, Deaths = 1, Assists = i == 0 ? 4 : 1,
                CreepScore = i == 0 ? 180 : 0, DamageDealtToChampions = i == 0 ? 2000 : 100, DamageTaken = 500,
                TotalHeal = 0, GoldEarned = i == 0 ? 1200 : 100, VisionScore = 0, ParticipantResolved = true,
                StatisticsAvailable = true, WinResult = i / size < 2 ? "win" : "loss"
            }).ToArray();
            var game = new LeagueEndOfGameSummary { Available = true, GameId = gameId, GameMode = "CHERRY", QueueId = queueId,
                CanCompareArena = true, Players = members.Select(m => new LeagueEndOfGamePlayerLine { SummonerId = 3000000400L + m.ParticipantId,
                    IsLocalPlayer = m.ParticipantId == 1, Subteam = m.PlayerSubteamId, Placement = m.SubteamPlacement }).ToArray() };
            var context = LeaguePostgameReviewContext.Create(owner, account, game, "EndOfGame");
            var breakdown = new LeaguePlayerMatchBreakdown
            {
                Match = new LeaguePlayerMatchSummary { DataSource = LeaguePlayerHistorySource.Lcu, GameId = gameId, QueueId = queueId,
                    GameMode = "CHERRY", GameType = "MATCHED_GAME", GameDurationSeconds = 1000, ParticipantId = 1,
                    ParticipantRoster = members, RosterIdentitiesComplete = true },
                Participants = members.Select(m => new LeaguePlayerMatchParticipant { ParticipantId = m.ParticipantId,
                    PuuId = m.PuuId, TeamId = m.TeamId, PlayerSubteamId = m.PlayerSubteamId, SubteamPlacement = m.SubteamPlacement,
                    PlayerName = "Arena player " + m.ParticipantId, HasScoreInputs = true, CreepScoreAvailable = true }).ToList(),
                Teams = members.GroupBy(m => m.PlayerSubteamId.Value).Select(g => new LeagueMatchTeamScore { TeamId = g.Key,
                    IsCherry = true, SubteamPlacement = g.First().SubteamPlacement, PlayerCount = g.Count(), Win = g.First().WinResult == "win" }).ToList()
            };
            var review = LeaguePostgameReview.Project(context, null, breakdown);
            Require(review?.Rating.Length == 2 && review.Rating[0].Contains("Arena player 1"),
                "Complete duo/trio history must rank by verified subteams and explicit win flags, including multiple winning squads.");
            var last = breakdown.Participants.Last();
            last.SubteamPlacement = 1;
            Require(LeaguePostgameReview.Project(context, null, breakdown) == null,
                "Conflicting scoreboard and historical subteam placements must suppress the rating.");
            last.SubteamPlacement = groups;
            members.Last().VisionScore = null;
            var timeline = new LeagueMatchTimeline { GameId = gameId };
            timeline.Frames.Add(new LeagueMatchTimelineFrame { Timestamp = 0 });
            timeline.Events.Add(new LeagueMatchTimelineEvent { Type = "CHAMPION_SPECIAL_KILL", Timestamp = 45000, KillerId = size + 1,
                Data = new Dictionary<string, object> { ["killType"] = "KILL_MULTI", ["multiKillLength"] = 2, ["killerTeamId"] = 100 } });
            review = LeaguePostgameReview.Project(context, timeline, breakdown);
            Require(review != null && review.Rating.SequenceEqual(new[] { UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewRatingUnavailable) }) &&
                review.EventsAtPage(1).Single().EndsWith(LeagueQueueText.Format(UiTextKeys.LeaguePostgameReviewArenaSquad, 9), StringComparison.Ordinal) &&
                !LeaguePostgameReview.Project(context, timeline).EventsAtPage(1).Single().Contains(LeagueQueueText.Format(UiTextKeys.LeaguePostgameReviewArenaSquad, 9)),
                "Unknown Arena vision must not become a known zero or hide an available timeline.");
            members.Last().VisionScore = 0;
            breakdown.Match.QueueId++;
            Require(LeaguePostgameReview.Project(context, null, breakdown) == null, "A conflicting Arena queue produced a rating.");
        }

        private static void ValidateScopedScoreboard()
        {
            const string flow = "{\"phase\":\"PreEndOfGame\",\"gameData\":{\"gameId\":8000000341,\"queue\":{\"id\":430,\"gameMode\":\"CLASSIC\"}}}";
            var matching = flow.Replace("PreEndOfGame", "EndOfGame");
            LeagueEndOfGameSummary Read(string after)
            {
                var service = new LeagueInsightService(new ScoreboardFixture(flow, after));
                return service.ReadAsync("EndOfGame", CancellationToken.None).GetAwaiter().GetResult().EndOfGame;
            }
            Require(Read(matching)?.GameId == 8000000341L,
                "A legitimate postgame phase transition lost its matching scoreboard.");
            Require(Read(matching.Replace("CLASSIC", "ARAM")) == null && Read(matching.Replace("430", "440")) == null,
                "A repeated match ID hid a conflicting postgame mode or queue.");
            Require(Read(matching.Replace(",\"queue\":{\"id\":430,\"gameMode\":\"CLASSIC\"}", "")) != null,
                "An absent queue field was incorrectly treated as a contradiction.");
        }

        private sealed class ScoreboardFixture : ILeagueClientApi
        {
            private readonly string _before, _after;
            private int _reads;

            internal ScoreboardFixture(string before, string after) { _before = before; _after = after; }

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (path == LeagueLiveDataService.GameflowSessionPath)
                    return Task.FromResult(Encoding.UTF8.GetBytes(++_reads == 1 ? _before : _after));
                if (path == LeagueEndOfGameStatsService.StatsPath)
                    return Task.FromResult(Encoding.UTF8.GetBytes(
                        "{\"gameId\":8000000341,\"gameMode\":\"CLASSIC\",\"queueId\":430,\"invalid\":false," +
                        "\"gameLength\":1800,\"localPlayer\":{\"summonerId\":41}," +
                        "\"teams\":[{\"teamId\":100,\"isPlayerTeam\":true,\"players\":[{\"summonerId\":41,\"championId\":22}]}," +
                        "{\"teamId\":200,\"isPlayerTeam\":false,\"players\":[{\"summonerId\":42,\"championId\":23}]}]}"));
                return Task.FromResult<byte[]>(null);
            }
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
