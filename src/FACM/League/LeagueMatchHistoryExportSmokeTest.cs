using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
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

            var csv = LeagueMatchHistoryExport.SerializeCsv(detail);
            Require(csv.StartsWith("game_id,source,") && csv.Contains("9007199254740993,") &&
                csv.Contains("\"Ashe\",\"true\",\"win\",3,0,4,,,0\r\n") &&
                !csv.Contains(alias) && !csv.Contains("fixture-private-puuid") && !csv.Contains("fixture-other-name"),
                "CSV must retain exact IDs, verified zeros, missing values and participant privacy.");
            detail.ChampionNames[22] = " =1+2, \"fixture\"";
            Require(LeagueMatchHistoryExport.SerializeCsv(detail).Contains("\"' =1+2, \"\"fixture\"\"\""),
                "Spreadsheet formula-like labels and quotes must be escaped.");
            detail.ChampionNames[22] = "Ashe";

            using (var image = new MemoryStream())
            {
                LeagueMatchHistoryExport.RenderPng(image, detail, _ => "Match");
                image.Position = 0;
                using (var bitmap = Image.FromStream(image))
                    Require(bitmap.RawFormat.Equals(ImageFormat.Png) && bitmap.Width == 960 && bitmap.Height == 316,
                        "Share image must be a readable, bounded PNG.");
            }
            Task.Run(() => VerifyFilePublicationAsync(detail, json)).GetAwaiter().GetResult();

            other.IsTarget = true;
            Require(LeagueMatchHistoryExport.CanExport(detail) && !LeagueMatchHistoryExport.CanShare(detail),
                "Do not generate a card from ambiguous target evidence.");
            other.ParticipantId = player.ParticipantId;
            Require(!LeagueMatchHistoryExport.CanExport(detail),
                "Do not export ambiguous roster IDs.");
        }

        private static async Task VerifyFilePublicationAsync(LeagueEncounterMatchDetailResult detail, string json)
        {
            var directory = Path.Combine(Path.GetTempPath(), "ggman-match-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var path = Path.Combine(directory, "match.json");
                var status = await LeagueMatchHistoryExport.WriteAsync(path, detail, false, () => true, key => key);
                Require(status == "saved" && File.ReadAllText(path) == json, "Publish a complete export.");
                File.WriteAllText(path, "prior");
                var checks = 0;
                status = await LeagueMatchHistoryExport.WriteAsync(path, detail, false, () => ++checks == 1, key => key);
                Require(status == "unavailable" && File.ReadAllText(path) == "prior" &&
                    Directory.GetFiles(directory).Length == 1, "A context change must retire the staged export.");
                status = await LeagueMatchHistoryExport.WriteAsync(path, detail, false, () => true, key => key);
                Require(status == "saved" && File.ReadAllText(path) == json &&
                    Directory.GetFiles(directory).Length == 1, "Publish a complete replacement.");
                var csvPath = Path.Combine(directory, "match.csv");
                status = await LeagueMatchHistoryExport.WriteAsync(csvPath, detail, false, () => true, key => key);
                Require(status == "saved" && File.ReadAllText(csvPath) == LeagueMatchHistoryExport.SerializeCsv(detail),
                    "Publish the CSV chosen by extension without changing JSON export.");
                checks = 0;
                File.WriteAllText(csvPath, "prior CSV");
                status = await LeagueMatchHistoryExport.WriteAsync(csvPath, detail, false, () => ++checks == 1, key => key);
                Require(status == "unavailable" && File.ReadAllText(csvPath) == "prior CSV" &&
                    Directory.GetFiles(directory).Length == 2, "Retire CSV publication when the selected match changes.");
            }
            finally { Directory.Delete(directory, true); }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
