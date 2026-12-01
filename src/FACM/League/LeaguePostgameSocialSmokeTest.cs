using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace FACM.League
{
    internal static class LeaguePostgameSocialSmokeTest
    {
        private const long Game = 7654321001L;
        private const long Self = 3000000081L, First = 3000000082L, Other = 3000000083L;
        private const string Account = "own-puuid", Peer = "peer-puuid", Alternate = "other-puuid";
        private static readonly string[] ReportReasons = { "LEAVING_AFK", "VERBAL_ABUSE" };

        internal static async Task ValidateAsync()
        {
            var token = CancellationToken.None;
            var api = new Fixture();
            var service = new LeaguePostgameSocialService(api, api, () => api.Owner);
            var first = (await service.ReadAsync(token).ConfigureAwait(false)).Snapshot;
            Require(first?.GameId == Game && first.Players.Length == 2 && first.At(1)?.Puuid == Peer && first.At(1).CanRequest &&
                first.At(1).CanBlock && first.At(1).CanReport && !first.At(1).CanUnblock && api.Writes == 0,
                "Postgame roster must omit the self and bot rows, keep 64-bit identities and remain read-only.");
            Require(!LeaguePostgameSocialService.TryBuild(first, 1, LeaguePostgameSocialAction.Report, new[] { "COMMS_ABUSE_VOICE" }, "", out _, out _, out _) &&
                !LeaguePostgameSocialService.ValidReport(new[] { "LEAVING_AFK", "LEAVING_AFK" }, "", false) &&
                !LeaguePostgameSocialService.ValidReport(ReportReasons, new string('x', 256), false),
                "Report accepted an unavailable reason, a repeated category or an oversized comment.");

            api.Reverse = true;
            var sent = await service.ApplyAsync(first, 1, LeaguePostgameSocialAction.Request, null, "", token).ConfigureAwait(false);
            Require(sent.Status == "confirmed" && sent.Snapshot.At(2)?.CanRequest == false && api.LastPath == LeagueSocialManagementService.RequestsPath &&
                api.LastBody == "{\"direction\":\"out\",\"puuid\":\"peer-puuid\"}",
                "Reordered scoreboard redirected a request, or its exact outgoing readback was not observed.");
            sent = await service.ApplyAsync(sent.Snapshot, 2, LeaguePostgameSocialAction.Block, null, "", token).ConfigureAwait(false);
            Require(sent.Status == "confirmed" && sent.Snapshot.At(2)?.CanUnblock == true && api.LastBody == "{\"summonerId\":3000000082}",
                "Block must use the displayed player's native summoner ID and confirm the block record.");
            sent = await service.ApplyAsync(sent.Snapshot, 2, LeaguePostgameSocialAction.Unblock, null, "", token).ConfigureAwait(false);
            Require(sent.Status == "confirmed" && sent.Snapshot.At(2)?.CanBlock == true && api.LastMethod == "DELETE" &&
                api.LastPath == LeagueSocialManagementService.BlockedPath + "/blocked%40chat" && api.LastBody == null,
                "Unblock must delete the exact blocked record and observe its disappearance.");
            sent = await service.ApplyAsync(sent.Snapshot, 2, LeaguePostgameSocialAction.Report, ReportReasons, "Details", token).ConfigureAwait(false);
            Require(sent.Status == "confirmed" && sent.Snapshot.At(2)?.CanReport == false && api.Writes == 4 &&
                api.LastPath == LeaguePostgameSocialService.ReportPath && api.LastBody.Contains("\"gameId\":7654321001") &&
                api.LastBody.Contains("\"offenderSummonerId\":3000000082") && api.LastBody.Contains("\"offenderPuuid\":\"peer-puuid\"") &&
                api.LastBody.Contains("\"categories\":[\"LEAVING_AFK\",\"VERBAL_ABUSE\"]") && api.LastBody.Contains("\"comment\":\"Details\""),
                "Report must use the postgame contract and game-specific PUUID readback.");

            api.Custom = true;
            var custom = (await service.ReadAsync(token).ConfigureAwait(false)).Snapshot;
            Require(custom != null && custom.Players.All(x => !x.CanReport), "Custom games exposed the report action.");
            api.Custom = false;
            api.Voice = true;
            var voice = (await service.ReadAsync(token).ConfigureAwait(false)).Snapshot;
            Require(voice.VoiceCategory && LeaguePostgameSocialService.ValidReport(new[] { "COMMS_ABUSE_VOICE" }, "", voice.VoiceCategory),
                "The original voice availability did not control the voice reporting reason.");

            api.ChangeContextOnRead = api.FlowReads + 2;
            var stale = await service.ApplyAsync(voice, 1, LeaguePostgameSocialAction.Report, ReportReasons, "", token).ConfigureAwait(false);
            Require(stale.Status == "stale" && stale.Snapshot == null && api.Writes == 4,
                "Account/game change during fresh scoreboard reads reached the writer.");
            api.GameId = Game;
            api.Reverse = false;
            api.Phase = "Lobby";
            var beforeRoster = api.RosterReads;
            Require((await service.ReadAsync(token).ConfigureAwait(false)).Snapshot == null && api.RosterReads == beforeRoster,
                "A non-scoreboard phase must not read player lists.");
            api.Phase = "EndOfGame";
            api.Duplicate = true;
            Require((await service.ReadAsync(token).ConfigureAwait(false)).Snapshot == null,
                "Conflicting scoreboard identities published a writable roster.");
            api.Duplicate = false;
            api.ConflictingBlock = true;
            var conflict = (await service.ReadAsync(token).ConfigureAwait(false)).Snapshot;
            Require(conflict != null && !conflict.At(1).CanBlock && !conflict.At(1).CanUnblock && !conflict.At(1).CanRequest,
                "Contradictory block identity was treated as clear or authorized for removal.");

            var ambiguous = new Fixture { Apply = false, NoResponse = true };
            service = new LeaguePostgameSocialService(ambiguous, ambiguous, () => ambiguous.Owner);
            first = (await service.ReadAsync(token).ConfigureAwait(false)).Snapshot;
            sent = await service.ApplyAsync(first, 1, LeaguePostgameSocialAction.Report, ReportReasons, "", token).ConfigureAwait(false);
            var repeated = await service.ApplyAsync(first, 1, LeaguePostgameSocialAction.Report, ReportReasons, "", token).ConfigureAwait(false);
            Require(sent.Status == "unverified" && repeated.Status == "unverified" && ambiguous.Writes == 1 &&
                (await service.ReadAsync(token).ConfigureAwait(false)).Snapshot.At(1)?.CanReport == false,
                "An uncertain report could be replayed before positive confirmation.");
            ambiguous.Apply = true;
            sent = await service.ApplyAsync(first, 1, LeaguePostgameSocialAction.Block, null, "", token).ConfigureAwait(false);
            Require(sent.Status == "confirmed" && sent.Snapshot.At(1)?.CanUnblock == true && ambiguous.Writes == 2,
                "A missing HTTP response did not reconcile from authoritative block readback.");

            var rejecting = new Fixture { Rejection = 403 };
            service = new LeaguePostgameSocialService(rejecting, rejecting, () => rejecting.Owner);
            first = (await service.ReadAsync(token).ConfigureAwait(false)).Snapshot;
            sent = await service.ApplyAsync(first, 1, LeaguePostgameSocialAction.Request, null, "", token).ConfigureAwait(false);
            Require(sent.Status == "rejected" && sent.Snapshot == null && rejecting.Writes == 1 &&
                (await service.ReadAsync(token).ConfigureAwait(false)).Snapshot.At(1)?.CanRequest == true,
                "A definitive rejection was reported as a confirmed or pending request.");
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }

        private sealed class Fixture : ILeagueClientApi, ILeaguePostgameSocialWriteApi
        {
            internal readonly LeagueClientSession Owner = new LeagueClientSession("LeagueClientUx", 41, 29999, "fixture", "https", "test", "HN1");
            internal long GameId = Game;
            internal string Phase = "EndOfGame";
            internal bool Custom, Voice, Reverse, Duplicate, ConflictingBlock, NoResponse;
            internal bool Apply = true;
            internal int Writes, FlowReads, RosterReads, ChangeContextOnRead, Rejection;
            internal string LastMethod, LastPath, LastBody;
            private string _requested, _blocked, _reported;

            private static byte[] Json(object value) => Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(value));
            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                switch (path)
                {
                    case LeaguePostGameAutomationController.GameflowSessionPath:
                        if (++FlowReads == ChangeContextOnRead) GameId++;
                        return Task.FromResult(Json(new { phase = Phase, gameData = new { gameId = GameId, isCustomGame = Custom, queue = new { gameMode = "CLASSIC" } } }));
                    case LeaguePostGameAutomationController.CurrentSummonerPath:
                        return Task.FromResult(Json(new { summonerId = Self, puuid = Account }));
                    case LeagueEndOfGameStatsService.StatsPath:
                        RosterReads++;
                        var own = new { summonerId = Self, puuid = Account, riotIdGameName = "Fixture self", botPlayer = false };
                        var peer = new { summonerId = First, puuid = Peer, riotIdGameName = "Fixture peer", botPlayer = false };
                        var other = new { summonerId = Other, puuid = Duplicate ? Peer : Alternate, riotIdGameName = "Fixture other", botPlayer = false };
                        var bot = new { summonerId = 0L, puuid = "", riotIdGameName = "Fixture bot", botPlayer = true };
                        var roster = Reverse ? new[] { own, other, peer, bot } : new[] { own, peer, other, bot };
                        return Task.FromResult(Json(new { gameId = GameId, localPlayer = own, teams = new[] { new { players = roster } } }));
                    case LeagueSocialManagementService.FriendsPath:
                        return Task.FromResult(Json(new object[0]));
                    case LeagueSocialManagementService.RequestsPath:
                        return Task.FromResult(Json(_requested == null ? new object[0] : new object[] { new { puuid = _requested, direction = "out" } }));
                    case LeagueSocialManagementService.BlockedPath:
                        return Task.FromResult(Json(ConflictingBlock ? new object[] { new { id = "blocked@chat", puuid = Peer, summonerId = Other } } :
                            _blocked == null ? new object[0] : new object[] { new { id = "blocked@chat", puuid = _blocked } }));
                    case LeaguePostgameSocialService.TeamVoicePath:
                        return Task.FromResult(Json(Voice));
                    default:
                        if (path == LeaguePostgameSocialService.ReportedPrefix + GameId)
                            return Task.FromResult(Json(_reported == null ? new string[0] : new[] { _reported }));
                        throw new InvalidOperationException("Unexpected postgame fixture read route.");
                }
            }

            public Task<LeagueClientWriteResponse> TryApplyPostgameSocialAsync(LeaguePostgameSocialSnapshot snapshot,
                int index, LeaguePostgameSocialAction action, string[] categories, string comment, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Require(LeaguePostgameSocialService.TryBuild(snapshot, index, action, categories, comment,
                    out LastMethod, out LastPath, out LastBody), "Postgame execution bypassed the typed writer.");
                Writes++;
                if (Rejection != 0) return Task.FromResult(new LeagueClientWriteResponse { StatusCode = Rejection });
                if (Apply)
                {
                    var peer = snapshot.At(index).Puuid;
                    switch (action)
                    {
                        case LeaguePostgameSocialAction.Request: _requested = peer; break;
                        case LeaguePostgameSocialAction.Block: _blocked = peer; break;
                        case LeaguePostgameSocialAction.Unblock: _blocked = null; break;
                        case LeaguePostgameSocialAction.Report: _reported = peer; break;
                    }
                }
                return Task.FromResult(NoResponse ? null : new LeagueClientWriteResponse { StatusCode = 204 });
            }
        }
    }
}
