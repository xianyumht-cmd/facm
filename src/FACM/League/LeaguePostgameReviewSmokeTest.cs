using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal static class LeaguePostgameReviewSmokeTest
    {
        internal static void Validate()
        {
            const long gameId = 4000000008L;
            var owner = new LeagueClientSession("LeagueClientUx", 10, 29010, "fixture", "https", "test", "HN1");
            var game = new LeagueEndOfGameSummary { Available = true, GameId = gameId, GameMode = "CLASSIC",
                GameLengthSeconds = 1800, Players = new[] { new LeagueEndOfGamePlayerLine { IsLocalPlayer = true, TeamId = 100, SummonerId = 41 } } };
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
            Require(result?.Total == 3 && result.Events[0] == "0:10 · " + UiTextRuntime.Text(UiTextKeys.LeagueTimelineSpecialFirstBlood) +
                " · " + UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewAllied) &&
                result.Events[1].Contains(UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewElder)) &&
                result.Events[2] == "0:40 · " + UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewTower),
                "Key events must stay chronological and drop contradictory team, unrelated and implausibly late values.");
            Require(LeaguePostgameReview.Project(context, new LeagueMatchTimeline { GameId = gameId }) == null &&
                LeaguePostgameReview.Project(context, new LeagueMatchTimeline { GameId = gameId + 1 }) == null,
                "Missing or different-game timeline was projected as safe data.");
            timeline.Events.Clear();
            result = LeaguePostgameReview.Project(context, timeline);
            Require(result?.Events.Length == 0 && result.Status == UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewEmpty),
                "A valid timeline without recognized events must remain distinguishable from an unavailable read.");
            var known = new LeagueMatchTimelineEvent { Type = "BUILDING_KILL", Timestamp = 150,
                Data = new System.Collections.Generic.Dictionary<string, object> { ["buildingType"] = "NEXUS_BUILDING", ["teamId"] = 200 } };
            timeline.Events.AddRange(Enumerable.Repeat(known, 29));
            result = LeaguePostgameReview.Project(context, timeline);
            Require(result?.Events.Length == LeaguePostgameReview.EventLimit && result.Total == 29 && !string.IsNullOrEmpty(result.Status) &&
                result.Events[0].EndsWith(UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewAllied), StringComparison.Ordinal),
                "The bounded view must disclose omitted events and retain positive objective attribution.");
            game.GameMode = "CHERRY";
            context = LeaguePostgameReviewContext.Create(owner, "owner-fixture", game, "EndOfGame");
            Require(LeaguePostgameReview.Project(context, timeline).Events[0] == "0:00 · " + UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewNexus),
                "Special modes must not inherit the standard two-team attribution.");
            game.GameMode = "CLASSIC";
            context = LeaguePostgameReviewContext.Create(owner, "owner-fixture", game, "EndOfGame");
            ValidateRatingAndLegacyFirstBlood(context);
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
                    GameMode = context.Mode, GameType = "MATCHED_GAME", GameDurationSeconds = 1200, ParticipantId = 1,
                    ParticipantRoster = members, RosterIdentitiesComplete = true },
                Participants = members.Select(x => new LeaguePlayerMatchParticipant { ParticipantId = x.ParticipantId,
                    PuuId = x.PuuId, TeamId = x.TeamId, PlayerName = "Fixture " + x.ParticipantId, HasScoreInputs = true,
                    CreepScoreAvailable = true, RawBooleanStats = new Dictionary<string, bool> { ["firstBloodKill"] = x.ParticipantId == 1 }
                }).ToList(),
                Teams = new List<LeagueMatchTeamScore> { new LeagueMatchTeamScore { TeamId = 100, Win = true },
                    new LeagueMatchTeamScore { TeamId = 200, Win = false } }
            };
            var timeline = new LeagueMatchTimeline { GameId = context.GameId };
            timeline.Frames.Add(new LeagueMatchTimelineFrame { Timestamp = 0 });
            timeline.Events.Add(new LeagueMatchTimelineEvent { Type = "CHAMPION_KILL", Timestamp = 80000, KillerId = 1, VictimId = 6 });
            var review = LeaguePostgameReview.Project(context, timeline, breakdown);
            Require(review.Rating.Length == 2 && review.Rating[0].Contains("Fixture 1") && review.Events.Length == 1 &&
                review.Events[0].Contains(UiTextRuntime.Text(UiTextKeys.LeagueTimelineSpecialFirstBlood)),
                "A complete match did not identify its top reference score or the corroborated legacy first blood.");
            Require(LeaguePostgameReview.Project(context, null, breakdown).Status == UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewTimelineUnavailable),
                "An available rating did not survive missing timeline data.");
            members[9].VisionScore = null;
            review = LeaguePostgameReview.Project(context, timeline, breakdown);
            Require(review.Rating.SequenceEqual(new[] { UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewRatingUnavailable) }) && review.Events.Length == 1,
                "Missing score input selected a winner or hid an independently verified timeline.");
            breakdown.Participants[9].RawBooleanStats.Clear();
            Require(LeaguePostgameReview.Project(context, timeline, breakdown).Events.Length == 0,
                "A historical first blood was inferred from an incomplete set of source flags.");
            members[9].VisionScore = 10;
            members[0].Kills = 1; members[0].Assists = 2; members[0].CreepScore = 20;
            members[0].DamageDealtToChampions = 1000; members[0].GoldEarned = 1300;
            Require(LeaguePostgameReview.Project(context, timeline, breakdown).Rating[1] ==
                UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewRatingTied),
                "Players with equal scores at displayed precision must be presented as tied.");
            breakdown.Match.GameId++;
            Require(LeaguePostgameReview.Project(context, null, breakdown) == null,
                "Cross-game history data produced a rating.");
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
