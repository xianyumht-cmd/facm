using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FACM.Performance;

namespace FACM.League
{
    internal static class LeagueLiveScoresSmokeTest
    {
        private const long OriginalGame = 9007199254740993L;
        private const string PlayerList = @"[
            {""riotId"":""Self#HN1"",""riotIdGameName"":""Self"",""riotIdTagLine"":""HN1"",""team"":""ORDER"",""level"":6,
             ""scores"":{""kills"":0,""deaths"":1,""assists"":2,""creepScore"":0,""wardScore"":0.0}},
            {""summonerName"":""legacy-ally"",""team"":""ORDER"",""level"":5,""scores"":{""kills"":2,""deaths"":0,""assists"":1,""creepScore"":37}},
            {""riotIdGameName"":""Enemy"",""riotIdTagLine"":""HN1"",""team"":""CHAOS"",""scores"":{""wardScore"":-1,""creepScore"":""42"",""assists"":3}},
            {""riotId"":""Conflicted#HN1"",""team"":""CHAOS"",""level"":8},
            {""riotId"":""PublicOnly#HN1"",""team"":""CHAOS"",""level"":7}
        ]";

        internal static void Validate()
        {
            var api = new CurrentGameApi();
            var session = new LeagueClientSession("LeagueClientUx", 5, 29100, "fixture", "https", "test", "HN1");
            var initial = session;
            var source = PlayerList;
            var requests = 0;
            Action beforeReadReturns = null;
            var service = new LeagueLiveDataService(api, new PerformanceBudgetProvider(), session: () => session, playerList: token =>
            {
                requests++;
                beforeReadReturns?.Invoke();
                token.ThrowIfCancellationRequested();
                return Task.FromResult(source == null ? null : Encoding.UTF8.GetBytes(source));
            });
            LeagueLiveSnapshot Read(CancellationToken token = default) => service.RefreshViewAsync(false, token).GetAwaiter().GetResult();
            var view = Read();
            var local = view.Players.Single(row => row.IsLocalPlayer);
            var ally = view.Players.Single(row => row.PuuId == "ally-puuid");
            var enemy = view.Players.Single(row => row.PuuId == "enemy-puuid");
            Require(requests == 1 && view.GameId == OriginalGame && view.LocalTeam == "team-2" &&
                view.PlayerSide(ally) == "ally" && view.PlayerSide(enemy) == "enemy" &&
                local.CurrentScore?.Level == 6 && local.CurrentScore.Kills == 0 && local.CurrentScore.CreepScore == 0 && local.CurrentScore.WardScore == 0 &&
                ally.CurrentScore?.CreepScore == 37 && ally.CurrentScore.WardScore == null && enemy.CurrentScore?.Assists == 3 &&
                enemy.CurrentScore.CreepScore == null && enemy.CurrentScore.WardScore == null &&
                view.Players.All(row => row.PuuId != "conflict-puuid" || row.CurrentScore == null) && view.Players.Count == 4,
                "Verified team-two ownership, zero-safe score fields and conservative same-roster attribution are required.");

            source = PlayerList.Replace("\"riotIdTagLine\":\"HN1\",\"team\":\"ORDER\"", "\"riotIdTagLine\":\"OTHER\",\"team\":\"ORDER\"");
            Require(Read().Players.All(row => row.CurrentScore == null),
                "Contradictory local Riot ID fields cannot authorize local or peer scores.");
            source = PlayerList.Replace("\"riotId\":\"PublicOnly#HN1\"", "\"riotId\":\"self#HN1\"");
            Require(Read().Players.All(row => row.CurrentScore == null), "Duplicated local identity cannot authorize any score.");

            source = @"[{""riotId"":""Self#HN1"",""team"":""ORDER"",""level"":18}]";
            Require(Read().Players.All(row => row.CurrentScore == null), "A loopback payload matching only the account must not certify the match.");

            source = null;
            view = Read();
            Require(view.LocalTeam == "team-2" && view.Players.All(row => row.CurrentScore == null),
                "Unavailable scores must preserve verified teams and release older score data.");

            source = PlayerList;
            api.Mode = "CHERRY";
            view = Read();
            Require(view.LocalTeam == null && view.PlayerSide(view.Players.First()) == "team-1" &&
                view.Players.Count(row => row.CurrentScore != null) == 1, "Arena faction buckets must not be labelled as fixed teams.");
            api.Mode = "CLASSIC";
            beforeReadReturns = () => api.GameId = OriginalGame + 1;
            Require(Read() == null, "An adjacent 64-bit match transition must discard all in-flight data.");
            api.GameId = OriginalGame;
            beforeReadReturns = () => api.Phase = "EndOfGame";
            Require(Read() == null, "Leaving InProgress must discard late scores.");
            api.Phase = "InProgress";
            beforeReadReturns = () => api.Account = "other-puuid";
            Require(Read() == null, "Changing the authenticated account must discard in-flight data.");
            api.Account = "local-puuid";
            beforeReadReturns = () => session = new LeagueClientSession("LeagueClientUx", 7, 29100, "fixture", "https", "test", "HN1");
            Require(Read() == null, "Replacing the client process must discard in-flight data even with the same port.");
            session = initial;

            using (var cancellation = new CancellationTokenSource())
            {
                beforeReadReturns = cancellation.Cancel;
                try { Read(cancellation.Token); throw new InvalidOperationException("Caller cancellation was swallowed."); }
                catch (OperationCanceledException) { }
            }
            beforeReadReturns = null;
            var priorRequests = requests;
            api.Account = "unlisted-puuid";
            view = Read();
            Require(requests == priorRequests && view.LocalTeam == null && view.Players.All(row => !row.IsLocalPlayer),
                "A missing authenticated roster row must suppress the optional loopback request.");
            api.Phase = "Lobby";
            Require(Read().Phase == "Lobby" && requests == priorRequests, "Idle lobby must never read the game client route.");
        }

        private sealed class CurrentGameApi : ILeagueClientApi
        {
            internal string Account = "local-puuid", Phase = "InProgress", Mode = "CLASSIC";
            internal long GameId = OriginalGame;

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                string value;
                switch (path)
                {
                    case LeagueDashboardPhaseService.PhasePath: value = "\"" + Phase + "\""; break;
                    case LeagueDashboardDetailsService.SummonerPath:
                        value = "{\"puuid\":\"" + Account + "\",\"gameName\":\"Self\",\"tagLine\":\"HN1\"}";
                        break;
                    case LeagueLiveDataService.GameflowSessionPath:
                        value = "{\"phase\":\"" + Phase + "\",\"map\":{\"id\":11,\"gameMode\":\"" + Mode + "\",\"gameModeName\":\"Local mode\"}," +
                            "\"gameData\":{\"gameId\":" + GameId + ",\"queue\":{\"id\":420},\"teamOne\":[{\"puuid\":\"enemy-puuid\",\"summonerName\":\"Enemy#HN1\"}]," +
                            "\"teamTwo\":[{\"puuid\":\"local-puuid\"},{\"puuid\":\"ally-puuid\",\"summonerInternalName\":\"legacy-ally\"}," +
                            "{\"puuid\":\"conflict-puuid\",\"summonerName\":\"Conflicted#HN1\"}]}}";
                        break;
                    default: return Task.FromResult<byte[]>(null);
                }
                return Task.FromResult(Encoding.UTF8.GetBytes(value));
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
