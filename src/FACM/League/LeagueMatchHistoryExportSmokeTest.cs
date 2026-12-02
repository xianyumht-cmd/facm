using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Web.Script.Serialization;

namespace FACM.League
{
    internal static class LeagueMatchHistoryExportSmokeTest
    {
        internal static void Validate()
        {
            const string alias = "fixture-account#private";
            const long gameId = 9007199254740993L;
            var player = new LeaguePlayerMatchParticipant
            {
                ParticipantId = 2, TeamId = 100, IsTarget = true, ChampionId = 22,
                PlayerName = alias, PuuId = "fixture-private-puuid",
                Kills = 3, Deaths = 0, Assists = 4, HasScoreInputs = true,
                CreepScore = 0, CreepScoreAvailable = true
            };
            var other = new LeaguePlayerMatchParticipant
            {
                ParticipantId = 7, TeamId = 200, ChampionId = 21, PlayerName = "fixture-other-name"
            };
            var detail = new LeagueEncounterMatchDetailResult
            {
                Status = LeagueEncounterMatchDetailStatus.Ready,
                Match = new LeaguePlayerMatchSummary
                {
                    GameId = gameId, GameMode = "CLASSIC", GameDurationSeconds = 1200,
                    GameCreationEpochMs = 1700000000000, QueueId = 420, MapId = 11, ChampionId = 22,
                    ParticipantResolved = true, ParticipantId = 2, StatisticsAvailable = true, WinResult = "win",
                    PuuId = "fixture-private-puuid"
                },
                Participants = new List<LeaguePlayerMatchParticipant> { player, other },
                ChampionNames = new Dictionary<int, string> { { 22, "Ashe" } }
            };
            Require(LeagueMatchHistoryExport.CanExport(detail) && LeagueMatchHistoryExport.CanShare(detail),
                "A verified match should have both file actions.");
            var json = LeagueMatchHistoryExport.Serialize(detail);
            var data = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            Require(data != null && Equals(data["gameId"], "9007199254740993") &&
                Equals(data["selectedParticipant"], 2) && Equals(data["version"], 1),
                "Match identifier precision and export schema.");
            Require(!json.Contains(alias) && !json.Contains("fixture-private-puuid") &&
                !json.Contains("fixture-other-name"), "Account and player identifiers must stay out of exports.");
            var participants = (object[])data["participants"];
            var target = (Dictionary<string, object>)participants[0];
            var opponent = (Dictionary<string, object>)participants[1];
            Require(Equals(target["champion"], "Ashe") && target["damage"] == null &&
                Equals(target["cs"], 0) && Equals(target["deaths"], 0) && opponent["kills"] == null,
                "Preserve verified values and missing statistics.");

            using (var image = new MemoryStream())
            {
                LeagueMatchHistoryExport.RenderPng(image, detail, _ => "Match");
                image.Position = 0;
                using (var bitmap = Image.FromStream(image))
                    Require(bitmap.RawFormat.Equals(ImageFormat.Png) && bitmap.Width == 960 && bitmap.Height == 316,
                        "Share image must be a readable, bounded PNG.");
            }

            other.IsTarget = true;
            Require(LeagueMatchHistoryExport.CanExport(detail) && !LeagueMatchHistoryExport.CanShare(detail),
                "Do not generate a card from ambiguous target evidence.");
            other.ParticipantId = player.ParticipantId;
            Require(!LeagueMatchHistoryExport.CanExport(detail),
                "Do not export ambiguous roster IDs.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
