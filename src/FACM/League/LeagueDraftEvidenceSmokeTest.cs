using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Performance;

namespace FACM.League
{
    internal static class LeagueDraftEvidenceSmokeTest
    {
        internal static void Validate() => ValidateAsync().GetAwaiter().GetResult();

        private static async Task ValidateAsync()
        {
            ValidateUnambiguousDraftOwner();
            var root = Path.Combine(Path.GetTempPath(), "ggman-draft-test-" + Guid.NewGuid().ToString("N"));
            var rows = Path.Combine(root, "draft.jsonl");
            var api = new Fixture();
            var budgets = new PerformanceBudgetProvider();
            var now = DateTime.UtcNow;
            using (var collector = new LeagueDraftEvidenceCollector(api, () => api.Session,
                new LeagueLiveDataService(api, budgets, session: () => api.Session),
                new LeaguePlayerDataService(api, budgets), rows, () => now))
            {
                try
                {
                    await Observe(collector, "ChampSelect").ConfigureAwait(false);
                    Require(api.Reads == 0 && !File.Exists(rows), "Collection ran without consent.");
                    Require(await collector.EnableAsync().ConfigureAwait(false), "Verified account consent was rejected.");
                    await Observe(collector, "ChampSelect").ConfigureAwait(false);
                    var draftReads = api.Reads;
                    await Observe(collector, "ChampSelect").ConfigureAwait(false);
                    Require(api.Reads == draftReads && !File.Exists(rows), "Duplicate or unpaired observations escaped.");
                    await Observe(collector, "GameStart").ConfigureAwait(false);
                    await Observe(collector, "InProgress").ConfigureAwait(false);
                    api.OutcomeGame = 2;
                    now = now.AddMinutes(40);
                    await Observe(collector, "PreEndOfGame").ConfigureAwait(false);
                    Require(!File.Exists(rows), "Mismatched outcome was associated.");
                    api.OutcomeGame = 1;
                    api.OpposingResult = "true";
                    await Observe(collector, "EndOfGame").ConfigureAwait(false);
                    Require(!File.Exists(rows), "Contradictory team outcomes were paired.");
                    api.OpposingResult = "false";
                    now = now.AddSeconds(5);
                    await Observe(collector, "EndOfGame").ConfigureAwait(false);
                    var line = File.ReadAllLines(rows).Single();
                    var row = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(line);
                    Require(Equals(row["won"], true) && Equals(row["patch"], "16.23") &&
                        Equals(row["queueId"], 420) && Equals(row["phase"], "FINALIZATION") &&
                        ((IEnumerable)row["ally"]).Cast<object>().SequenceEqual(new object[] { 22, null, null, null, null }) &&
                        ((IEnumerable)row["enemy"]).Cast<object>().All(champion => champion == null) &&
                        Equals(((IList)row["allyRoles"])[0], "BOTTOM") &&
                        Convert.ToInt64(row["outcomeAtMs"]) > Convert.ToInt64(row["observedAtMs"]) &&
                        !line.Contains("gameId") && !line.Contains("summoner"),
                        "Sanitized draft row was missing or malformed.");
                    await Observe(collector, "Lobby").ConfigureAwait(false);
                    api.DraftGame = 2;
                    await Observe(collector, "ChampSelect").ConfigureAwait(false);
                    await Observe(collector, "InProgress").ConfigureAwait(false);
                    now = now.AddMinutes(30);
                    api.OutcomeGame = 2;
                    api.OpposingResult = null;
                    await Observe(collector, "EndOfGame").ConfigureAwait(false);
                    Require(File.ReadAllLines(rows).Length == 1, "A one-sided scoreboard labeled the draft.");
                    await Observe(collector, "Lobby").ConfigureAwait(false);
                    var second = File.ReadAllLines(rows).Last();
                    Require(File.ReadAllLines(rows).Length == 2 && api.HistoryReads == 1 && second.Contains("\"won\":false"),
                        "Exact local history fallback did not pair the unverified scoreboard.");
                    await Observe(collector, "Lobby").ConfigureAwait(false);
                    Require(api.HistoryReads == 1, "History fallback repeated.");

                    await Observe(collector, "ChampSelect").ConfigureAwait(false);
                    await Observe(collector, "InProgress").ConfigureAwait(false);
                    now = now.AddMinutes(30);
                    api.OpposingResult = "false";
                    api.SwitchAfterScoreboard = 900;
                    await Observe(collector, "EndOfGame").ConfigureAwait(false);
                    Require(!collector.Enabled && File.ReadAllLines(rows).Length == 2,
                        "An account switch during scoreboard read kept consent or saved a result.");
                    api.Summoner = 42;
                    var readsAfterAccountReturn = api.Reads;
                    await Observe(collector, "ChampSelect").ConfigureAwait(false);
                    Require(api.Reads == readsAfterAccountReturn,
                        "Returning to the original account silently resumed collection after a confirmed switch.");
                    Require(await collector.EnableAsync().ConfigureAwait(false), "Original account could not renew consent.");
                    api.Summoner = 900;
                    await Observe(collector, "ChampSelect").ConfigureAwait(false);
                    Require(!collector.Enabled && File.ReadAllLines(rows).Length == 2, "Account switch retained consent.");
                    Require(await collector.EnableAsync().ConfigureAwait(false), "Consent could not be renewed.");
                    collector.Observe(new LeagueDashboardPhaseState { Connected = false });
                    Require(!collector.Enabled, "Disconnect did not revoke collection consent.");
                    var readsAfterDisconnect = api.Reads;
                    await Observe(collector, "ChampSelect").ConfigureAwait(false);
                    Require(api.Reads == readsAfterDisconnect && File.ReadAllLines(rows).Length == 2,
                        "Reconnection started collecting without fresh consent.");
                    var store = new LeagueDraftEvidenceStore(rows);
                    File.WriteAllLines(rows, Enumerable.Repeat(line, LeagueDraftEvidenceStore.MaxRows));
                    var batch = new[] { new LeagueDraftEvidenceCollector.DraftRow { episode = "capacity-fixture" } };
                    var stage = rows + ".pending";
                    var unrelated = rows + ".other.tmp";
                    File.WriteAllText(stage, "interrupted staging");
                    File.WriteAllText(unrelated, "unrelated");
                    using (new FileStream(rows + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        var blocked = false;
                        try { store.Append(batch); }
                        catch (IOException) { blocked = true; }
                        Require(blocked && File.ReadAllText(stage) == "interrupted staging" &&
                            File.ReadLines(rows).Last() == line, "A competing writer changed evidence.");
                    }
                    store.Append(batch);
                    Require(!File.Exists(stage) && File.ReadAllText(unrelated) == "unrelated",
                        "Recovery touched an unowned file or left staging behind.");
                    File.Delete(unrelated);
                    Require(File.ReadLines(rows).Last().Contains("capacity-fixture"), "Latest evidence was dropped.");
                    Require(store.CountRows() == LeagueDraftEvidenceStore.MaxRows &&
                        !Directory.EnumerateFiles(root, "*.tmp").Any(), "Sample storage retention or staging leaked.");
                }
                finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
            }
        }

        private static void ValidateUnambiguousDraftOwner()
        {
            var draft = new LeagueBenchQuickPickState
            {
                SessionAvailable = true, GameId = 1, QueueId = 420, GameMode = "CLASSIC",
                TimerPhase = "BAN_PICK", ObservedAtUtc = DateTime.UtcNow
            };
            var owner = new LeagueLivePlayerRow
            {
                Side = "ally", CellId = 0, SummonerId = 42, IsLocalPlayer = true, ChampionId = 22
            };
            var other = new LeagueLivePlayerRow { Side = "enemy", CellId = 5 };
            draft.Players.Add(owner);
            draft.Players.Add(other);
            Require(LeagueDraftEvidenceCollector.TryProject(draft, 42, out var local, out var row) &&
                ReferenceEquals(local, owner) && row.enemy.All(champion => champion == null),
                "Missing opponent identity should not discard a valid partial draft.");
            other.SummonerId = 42;
            Require(!LeagueDraftEvidenceCollector.TryProject(draft, 42, out _, out _),
                "A repeated active account on the opposing team was accepted.");
            other.Side = "ally";
            Require(!LeagueDraftEvidenceCollector.TryProject(draft, 42, out _, out _),
                "A repeated active account on the allied team was accepted.");
            other.Side = "enemy";
            other.SummonerId = 43;
            other.IsLocalPlayer = true;
            Require(!LeagueDraftEvidenceCollector.TryProject(draft, 42, out _, out _),
                "A second local-player marker was accepted.");
        }

        private static async Task Observe(LeagueDraftEvidenceCollector collector, string phase)
        {
            collector.Observe(new LeagueDashboardPhaseState { Connected = true, Phase = phase });
            await collector.CurrentObservation.ConfigureAwait(false);
        }

        private static void Require(bool pass, string message)
        { if (!pass) throw new InvalidOperationException(message); }

        private sealed class Fixture : ILeagueClientApi
        {
            internal readonly LeagueClientSession Session = new LeagueClientSession("LeagueClientUx", 17, 9876, "fixture", "https", "fixture");
            internal int Reads, Summoner = 42, OutcomeGame, DraftGame = 1, HistoryReads;
            internal string OpposingResult = "false";
            internal int SwitchAfterScoreboard;

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Reads++;
                string json;
                switch (path)
                {
                    case LeaguePostGameAutomationController.CurrentSummonerPath:
                        json = "{\"summonerId\":" + Summoner + ",\"puuid\":\"fixture-account\"}";
                        break;
                    case "/system/v1/builds":
                        json = "{\"version\":\"16.23.840.6595\"}";
                        break;
                    case LeagueLiveDataService.ChampSelectSessionPath:
                        json = "{\"id\":\"fixture\",\"localPlayerCellId\":0,\"timer\":{\"phase\":\"FINALIZATION\"}," +
                            "\"myTeam\":[{\"cellId\":0,\"summonerId\":42,\"championId\":22,\"assignedPosition\":\"bot\"}]," +
                            "\"theirTeam\":[{\"cellId\":5,\"championId\":0,\"championPickIntent\":99}]}";
                        break;
                    case LeagueLiveDataService.GameflowSessionPath:
                        json = "{\"phase\":\"ChampSelect\",\"gameData\":{\"gameId\":" + DraftGame + ",\"queue\":{\"id\":420,\"gameMode\":\"CLASSIC\"}}}";
                        break;
                    case LeagueEndOfGameStatsService.StatsPath:
                        json = "{\"gameId\":" + OutcomeGame + ",\"queueId\":420,\"gameMode\":\"CLASSIC\",\"invalid\":false," +
                            "\"gameEndedInEarlySurrender\":false,\"localPlayer\":{\"summonerId\":42}," +
                            "\"teams\":[{\"teamId\":100,\"isPlayerTeam\":true,\"isWinningTeam\":true," +
                            "\"players\":[{\"summonerId\":42,\"championId\":22}]}" +
                            (OpposingResult == null ? "" : ",{\"teamId\":200,\"isPlayerTeam\":false,\"isWinningTeam\":" +
                                OpposingResult + ",\"players\":[{\"summonerId\":43}]}") + "]}";
                        if (SwitchAfterScoreboard > 0)
                        {
                            Summoner = SwitchAfterScoreboard;
                            SwitchAfterScoreboard = 0;
                        }
                        break;
                    case "/lol-match-history/v1/games/2":
                        HistoryReads++;
                        json = "{\"gameId\":2,\"gameMode\":\"CLASSIC\",\"queueId\":420,\"gameDuration\":1800," +
                            "\"participantIdentities\":[{\"participantId\":1,\"player\":{\"puuid\":\"fixture-account\",\"summonerId\":42}}]," +
                            "\"participants\":[{\"participantId\":1,\"teamId\":100,\"championId\":22," +
                            "\"stats\":{\"win\":false,\"kills\":1,\"deaths\":2,\"assists\":3}}]}";
                        break;
                    default:
                        throw new InvalidOperationException("Unexpected draft fixture read.");
                }
                return Task.FromResult(Encoding.UTF8.GetBytes(json));
            }
        }
    }
}
