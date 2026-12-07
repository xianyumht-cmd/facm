using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace FACM.League
{
    internal static class LeagueRankedProgressSmokeTest
    {
        internal static void Validate()
        {
            var client = new SettlementClient();
            var service = new LeagueInsightService(client);
            var state = Read(service);
            Require(state.RankedReceipt?.LeaguePointsDelta == 24 && state.EndOfGame?.RankedResultWon == true &&
                client.Paths.SequenceEqual(new[] { LeagueLiveDataService.GameflowSessionPath, LeagueEndOfGameStatsService.StatsPath,
                    LeagueRankedStatusService.LpChangePath, LeagueLiveDataService.GameflowSessionPath }),
                "A same-game ranked receipt must follow one bounded pre-read, stats, receipt and readback sequence.");
            var session = new LeagueClientSession("LeagueClientUx", 1, 51001, "fixture", "https", "test", "HN1");
            var account = "fixture-account";
            Require(service.RecordRankedProgress(state, session, account), "A valid LP receipt was dropped.");
            service.ProjectRankedProgress(state, session, account);
            var text = LeagueInsightPresentation.Project(state, "EndOfGame")["postgame"];
            Require(text.Contains("+24 LP") && text.Contains("1 胜") &&
                !LeagueInsightPresentation.Project(state, "Lobby")["postgame"].Contains("+24 LP"),
                "Exact LP and model evidence must stay scoped to the displayed postgame.");

            client.Reset();
            client.Receipt = client.Receipt.Replace("5000000001", "5000000002");
            state = Read(service);
            Require(state.EndOfGame != null && state.RankedReceipt == null,
                "A previous game's receipt must not replace current stats.");
            client.Reset();
            client.After = client.Before.Replace("EndOfGame", "Lobby");
            state = Read(service);
            Require(state.EndOfGame == null && state.RankedReceipt == null, "A departed scoreboard retained ranked data.");
            client.Reset();
            client.After = client.Before.Replace("420", "440");
            state = Read(service);
            Require(state.EndOfGame != null && state.RankedReceipt == null, "Queue replacement accepted old LP.");
            client.Reset();
            client.Before = client.Before.Replace("420", "450");
            state = Read(service);
            Require(state.RankedReceipt == null && !client.Paths.Contains(LeagueRankedStatusService.LpChangePath),
                "An unranked queue queried a ranked receipt.");
            client.Reset();
            client.Eog = client.Eog.Replace("\"invalid\":false", "\"invalid\":true");
            state = Read(service);
            Require(state.RankedReceipt != null && !state.EndOfGame.RankedResultWon.HasValue,
                "An invalid match may show its verified LP receipt but must not supply an estimate outcome.");

            client.Reset();
            client.Eog = "{\"gameId\":5000000001,\"queueId\":420,\"queueType\":\"RANKED_SOLO_5x5\",\"gameMode\":\"CLASSIC\",\"ranked\":true," +
                "\"invalid\":false,\"gameEndedInEarlySurrender\":false,\"localPlayer\":{\"summonerId\":1}," +
                "\"teams\":[{\"teamId\":100,\"isPlayerTeam\":true,\"isWinningTeam\":true,\"players\":[{\"summonerId\":1,\"stats\":{}}]}," +
                "{\"teamId\":200,\"isPlayerTeam\":false,\"isWinningTeam\":true,\"players\":[{\"summonerId\":2,\"stats\":{}}]}]}";
            state = Read(service);
            Require(state.RankedReceipt?.LeaguePointsDelta == 24 && state.EndOfGame?.Players.Count == 2 &&
                state.EndOfGame.RankedResultWon == null && state.EndOfGame.VerifiedTeamResultWon == null,
                "Contradictory team outcomes must not train the model or hide the scoreboard and exact LP receipt.");
            client.Eog = client.Eog.Replace("\"teamId\":200,\"isPlayerTeam\":false,\"isWinningTeam\":true",
                "\"teamId\":200,\"isPlayerTeam\":false,\"isWinningTeam\":false");
            state = Read(service);
            Require(state.RankedReceipt?.LeaguePointsDelta == 24 && state.EndOfGame?.RankedResultWon == true &&
                state.EndOfGame.VerifiedTeamResultWon == true, "Complementary sides should preserve the verified ranked result and receipt.");

            client.Reset();
            client.Receipt = client.Receipt.Replace("\"leaguePointsDelta\":24", "\"leaguePointsDelta\":2.4e1");
            Require(Read(service).RankedReceipt == null, "An exponent-form receipt delta is not an exact settlement integer.");
            client.Reset();
            client.Receipt = client.Receipt.Replace("\"leaguePointsDelta\":24", "\"leaguePointsDelta\":\"24\"");
            Require(Read(service).RankedReceipt?.LeaguePointsDelta == 24, "Retain older receipts with integer strings.");
            client.Reset();
            client.Receipt = client.Receipt.Replace("GOLD", "@OLD");
            var broken = Encoding.UTF8.GetBytes(client.Receipt);
            broken[Array.IndexOf(broken, (byte)'@')] = 0xff;
            client.ReceiptBytes = broken;
            state = Read(service);
            Require(state.EndOfGame != null && state.RankedReceipt == null,
                "Invalid UTF-8 in a receipt must not corrupt its independent end-of-game result.");
            client.Reset();
            client.Receipt += new string(' ', 16 * 1024);
            Require(Read(service).RankedReceipt == null, "Oversized settlements must be unavailable.");

            ValidateEstimates();
            ValidateRetention();
        }

        private static void ValidateRetention()
        {
            long tick = 10;
            var model = new LeagueRankedProgress(() => tick);
            var queue = LeagueRankedProgress.Solo;
            var game = new LeagueEndOfGameSummary { Available = true, QueueType = queue, QueueId = 420,
                RankedResultWon = true, GameId = 6000000100L };
            var notice = new LeagueLpChangeNotice
            {
                Available = true, QueueType = queue, Tier = "GOLD", Division = "II", LeaguePoints = 50,
                LeaguePointsDelta = 20, GameId = game.GameId, ProvisionalGamesRemaining = 0, AfkPenalty = 0, Consolation = 0
            };
            model.Record("HN1", "fixture-account", game, notice);
            tick += 7L * 24 * 60 * 60 * Stopwatch.Frequency - 1;
            Require(model.Describe("HN1", "fixture-account", queue, "GOLD", false)?.Contains("1 胜 / 0 负") == true,
                "The LP context must remain available up to its elapsed retention boundary.");
            tick++;
            Require(model.Describe("HN1", "fixture-account", queue, "GOLD", false) == null,
                "A scope must not display elapsed LP evidence past its retention boundary.");
            game.GameId = notice.GameId = 6000000101L;
            game.RankedResultWon = false;
            notice.LeaguePointsDelta = -20;
            model.Record("HN1", "fixture-account", game, notice);
            Require(model.Describe("HN1", "fixture-account", queue, "GOLD", false)?.Contains("0 胜 / 1 负") == true,
                "A new LP receipt must not revive expired evidence.");
        }

        private static void ValidateEstimates()
        {
            var model = new LeagueRankedProgress();
            var queue = LeagueRankedProgress.Solo;
            var game = new LeagueEndOfGameSummary { Available = true, QueueType = queue, QueueId = 420 };
            var notice = new LeagueLpChangeNotice
            {
                Available = true, QueueType = queue, Tier = "GOLD", Division = "II", LeaguePoints = 50,
                ProvisionalGamesRemaining = 0, AfkPenalty = 0, Consolation = 0
            };
            var deltas = new[] { 20, -20, 20, -20, 20, -20, 20, -20, 28, -16, 30, -18, 32, -20, 34, -22 };
            for (var i = 0; i < deltas.Length; i++)
            {
                game.GameId = notice.GameId = 6000000000L + i;
                notice.LeaguePointsDelta = deltas[i];
                game.RankedResultWon = deltas[i] > 0;
                model.Record("HN1", "account-a", game, notice);
                model.Record("HN1", "account-a", game, notice);
            }
            var estimate = model.Describe("HN1", "account-a", queue, "GOLD", false);
            Require(estimate.Contains("+12 LP") && estimate.Contains("+9 至 +15") &&
                estimate.Contains("4 胜 / 4 负") && estimate.Contains("较上一组变化 +12") &&
                estimate.Contains("官方隐藏分未知") && !estimate.Contains("600000"),
                "The two sample windows lost their median, spread, movement, or evidence limits.");
            Require(model.Describe("HN1", "account-b", queue, "GOLD", false) == null &&
                model.Describe("HN2", "account-a", queue, "GOLD", false) == null &&
                model.Describe("HN1", "account-a", LeagueRankedProgress.Flex, "GOLD", false) == null &&
                model.Describe("HN1", "account-a", queue, "PLATINUM", false) == null,
                "An estimate appeared on a different account, platform, queue or tier.");
            game.GameId = notice.GameId = 6000000016;
            notice.Consolation = 10;
            model.Record("HN1", "account-a", game, notice);
            notice.Consolation = 0;
            notice.AfkPenalty = -5;
            model.Record("HN1", "account-a", game, notice);
            notice.AfkPenalty = null;
            model.Record("HN1", "account-a", game, notice);
            notice.AfkPenalty = 0;
            notice.ProvisionalGamesRemaining = 1;
            model.Record("HN1", "account-a", game, notice);
            notice.ProvisionalGamesRemaining = 0;
            notice.LeaguePoints = 0;
            model.Record("HN1", "account-a", game, notice);
            Require(model.Describe("HN1", "account-a", queue, "GOLD", false) == estimate,
                "Correction, missing penalty state, placement or boundary LP entered the model.");
            notice.Tier = "PLATINUM";
            model.Record("HN1", "account-a", game, notice);
            notice.Promoted = true;
            notice.Demoted = true;
            model.Record("HN1", "account-a", game, notice);
            Require(model.Describe("HN1", "account-a", queue, "GOLD", false) == estimate &&
                model.Describe("HN1", "account-a", queue, "PLATINUM", false) == null,
                "An excluded cross-tier receipt or conflicting transition flags erased the prior estimate.");
            notice.Demoted = false;
            game.RankedResultWon = null;
            model.Record("HN1", "account-a", game, notice);
            game.RankedResultWon = false;
            model.Record("HN1", "account-a", game, notice);
            Require(model.Describe("HN1", "account-a", queue, "GOLD", false) == estimate &&
                model.Describe("HN1", "account-a", queue, "PLATINUM", false) == null,
                "A promotion without a verified win must not clear the model.");
            game.RankedResultWon = true;
            notice.Consolation = 10;
            model.Record("HN1", "account-a", game, notice);
            notice.Consolation = 0;
            notice.Reason = "LEAGUE_POINTS_UPDATE_SKIPPED_FIXTURE";
            model.Record("HN1", "account-a", game, notice);
            notice.Reason = null;
            notice.AfkPenalty = null;
            model.Record("HN1", "account-a", game, notice);
            Require(LeagueRankedProgress.ReceiptMatches(game, notice) &&
                model.Describe("HN1", "account-a", queue, "GOLD", false) == estimate &&
                model.Describe("HN1", "account-a", queue, "PLATINUM", false) == null,
                "Corrected, skipped or incomplete promotions may show exact LP but must not discard the previous estimate.");
            notice.AfkPenalty = 0;
            model.Record("HN1", "account-a", game, notice);
            Require(model.Describe("HN1", "account-a", queue, "GOLD", false) == null &&
                model.Describe("HN1", "account-a", queue, "PLATINUM", true).Contains("0 胜 / 0 负"),
                "A promotion reused the earlier tier's samples.");
            notice.Promoted = false;
            notice.LeaguePoints = 52;
            game.GameId = notice.GameId = 6000000017L;
            notice.LeaguePointsDelta = 22;
            game.RankedResultWon = true;
            model.Record("HN1", "account-a", game, notice);
            var platinum = model.Describe("HN1", "account-a", queue, "PLATINUM", false);
            Require(platinum?.Contains("1 胜 / 0 负") == true, "A new tier must accept a genuinely new valid receipt.");
            notice.Tier = "GOLD";
            game.GameId = notice.GameId = 6000000000L;
            notice.LeaguePointsDelta = 20;
            model.Record("HN1", "account-a", game, notice);
            Require(model.Describe("HN1", "account-a", queue, "PLATINUM", false) == platinum &&
                model.Describe("HN1", "account-a", queue, "GOLD", false) == null,
                "A duplicate earlier-tier receipt must not replace evidence from the current tier.");
            game.GameId = notice.GameId = 6000000018L;
            notice.Demoted = true;
            model.Record("HN1", "account-a", game, notice);
            Require(model.Describe("HN1", "account-a", queue, "PLATINUM", false) == platinum,
                "A demotion reported with a verified win must leave the model intact.");
            game.RankedResultWon = false;
            model.Record("HN1", "account-a", game, notice);
            Require(model.Describe("HN1", "account-a", queue, "PLATINUM", false) == null &&
                model.Describe("HN1", "account-a", queue, "GOLD", true).Contains("0 胜 / 0 负"),
                "A verified demotion must discard samples from the previous tier.");
        }

        private static LeagueInsightSnapshot Read(LeagueInsightService owner)
        {
            return owner.ReadAsync("EndOfGame", CancellationToken.None).GetAwaiter().GetResult();
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class SettlementClient : ILeagueClientApi
        {
            private const string Flow = "{\"phase\":\"EndOfGame\",\"gameData\":{\"gameId\":5000000001,\"queue\":{\"id\":420,\"type\":\"RANKED_SOLO_5x5\"}}}";
            private const string Stats = "{\"gameId\":5000000001,\"queueId\":420,\"queueType\":\"RANKED_SOLO_5x5\",\"ranked\":true," +
                "\"invalid\":false,\"gameEndedInEarlySurrender\":false,\"localPlayer\":{\"summonerId\":1}," +
                "\"teams\":[{\"isPlayerTeam\":true,\"isWinningTeam\":true,\"players\":[{\"summonerId\":1,\"stats\":{}}]}]}";
            private const string Lp = "{\"gameId\":5000000001,\"queueType\":\"RANKED_SOLO_5x5\",\"leaguePointsDelta\":24,\"leaguePoints\":50," +
                "\"tier\":\"GOLD\",\"division\":\"II\",\"provisionalGamesRemaining\":0,\"afkLpPenaltyAmount\":0,\"consolationLpUsed\":0}";
            internal string Before = Flow, After = Flow, Eog = Stats, Receipt = Lp;
            internal byte[] ReceiptBytes;
            internal readonly List<string> Paths = new List<string>();

            internal void Reset()
            {
                Paths.Clear();
                Before = After = Flow;
                Eog = Stats;
                Receipt = Lp;
                ReceiptBytes = null;
            }

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Paths.Add(path);
                string body;
                if (path == LeagueLiveDataService.GameflowSessionPath) body = Paths.Count == 1 ? Before : After;
                else if (path == LeagueEndOfGameStatsService.StatsPath) body = Eog;
                else if (path == LeagueRankedStatusService.LpChangePath)
                    return Task.FromResult(ReceiptBytes ?? Encoding.UTF8.GetBytes(Receipt));
                else throw new InvalidOperationException("Unexpected ranked progress read");
                return Task.FromResult(Encoding.UTF8.GetBytes(body));
            }
        }
    }
}
