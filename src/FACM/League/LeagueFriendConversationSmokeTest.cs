using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace FACM.League
{
    internal static class LeagueFriendConversationSmokeTest
    {
        internal static async Task ValidateAsync()
        {
            var api = new Fixture();
            var now = TimeSpan.Zero;
            var service = Create(api, () => now);
            var token = CancellationToken.None;
            Require(LeagueFriendConversation.From(api.Social(), 1, 8) == null &&
                LeagueFriendConversation.From(api.Social(), 2, 7) == null &&
                !LeagueMatchmakingWriteApiClient.IsAllowedTargetForSmokeTest("POST", LeagueConversationService.Path),
                "Invalid group selection, a non-friend, or a generic creation route was allowed.");
            var target = LeagueFriendConversation.From(api.Social(), 1, 7);
            var openedTogether = await Task.WhenAll(service.OpenFriendAsync(target, token),
                service.OpenFriendAsync(target, token)).ConfigureAwait(false);
            var opened = openedTogether[0];
            var createBody = api.CreateBody == null ? null :
                new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(api.CreateBody);
            Require(opened.State == "friend-chat-open" && opened.Snapshot.Entries.Count == 1 &&
                opened.Snapshot.At(1).Id == "friend@chat" && openedTogether[1].State == "friend-chat-open" &&
                api.Creates == 1 && api.Sends == 0 &&
                createBody?.Count == 2 && createBody.TryGetValue("id", out var createdId) && createdId == "friend@chat" &&
                createBody.TryGetValue("type", out var createdType) && createdType == "chat",
                "Opening did not verify the exact peer with one typed request or unexpectedly sent a message.");
            opened = await service.OpenFriendAsync(target, token).ConfigureAwait(false);
            Require(opened.State == "friend-chat-open" && api.Creates == 1, "An existing private chat was recreated.");
            api.Group = 8;
            var send = await service.ApplyAsync(opened.Snapshot, LeagueConversationAction.Send, 1, "moved", token).ConfigureAwait(false);
            Require(send.State == "stale" && api.Sends == 0, "A moved friend remained authorized by a stale group.");
            api.Group = 7;
            api.Blocked = true;
            send = await service.ApplyAsync(opened.Snapshot, LeagueConversationAction.Send, 1, "blocked", token).ConfigureAwait(false);
            Require(send.State == "stale" && api.Sends == 0, "A newly blocked friend remained eligible.");
            api.Blocked = false;
            api.Peer = "unexpected-puuid";
            send = await service.ApplyAsync(opened.Snapshot, LeagueConversationAction.Send, 1, "wrong peer", token).ConfigureAwait(false);
            Require(send.State == "stale" && send.Snapshot == null && api.Sends == 0,
                "Conflicting participant identity did not revoke the composer.");
            api.Peer = "friend-puuid";
            api.Self = "other-puuid";
            send = await service.ApplyAsync(opened.Snapshot, LeagueConversationAction.Send, 1, "wrong account", token).ConfigureAwait(false);
            Require(send.State == "stale" && api.Sends == 0, "An account switch retained sending authority.");
            api.Self = "self-puuid";
            var composer = opened.Snapshot;
            for (var i = 0; i < 3; i++)
            {
                send = await service.ApplyAsync(composer, LeagueConversationAction.Send, 1, "fixture " + i, token).ConfigureAwait(false);
                Require(send.State == "observed" && send.Snapshot.Friend == target && send.Snapshot.Entries.Count == 1,
                    "A confirmed send lost its scoped composer or failed readback.");
                composer = send.Snapshot;
            }
            send = await service.ApplyAsync(composer, LeagueConversationAction.Send, 1, "rate limit", token).ConfigureAwait(false);
            Require(send.State == "friend-chat-rate" && api.Sends == 3, "Per-recipient send limit was not enforced.");
            api.FriendId = "second@chat";
            api.Peer = api.RosterPeer = "second-puuid";
            var second = await service.OpenFriendAsync(LeagueFriendConversation.From(api.Social(), 1, 7), token).ConfigureAwait(false);
            composer = second.Snapshot;
            for (var i = 0; i < 3; i++)
            {
                send = await service.ApplyAsync(composer, LeagueConversationAction.Send, 1, "second " + i, token).ConfigureAwait(false);
                Require(send.State == "observed", "A different selected friend lost its per-recipient budget.");
                composer = send.Snapshot;
            }
            api.FriendId = "third@chat";
            api.Peer = api.RosterPeer = "third-puuid";
            var third = await service.OpenFriendAsync(LeagueFriendConversation.From(api.Social(), 1, 7), token).ConfigureAwait(false);
            composer = third.Snapshot;
            send = await service.ApplyAsync(composer, LeagueConversationAction.Send, 1, "account limit", token).ConfigureAwait(false);
            Require(send.State == "friend-chat-rate" && api.Sends == 6, "The account budget was not shared across selected friends.");
            now += TimeSpan.FromMinutes(1);
            send = await service.ApplyAsync(composer, LeagueConversationAction.Send, 1, "next window", token).ConfigureAwait(false);
            Require(send.State == "observed" && api.Sends == 7, "The rolling rate window did not expire.");
            Require(api.RequestReads == 0, "Opening a friend chat loaded unrelated friend requests.");

            api = new Fixture { CreateApplies = false };
            service = Create(api, () => now);
            target = LeagueFriendConversation.From(api.Social(), 1, 7);
            opened = await service.OpenFriendAsync(target, token).ConfigureAwait(false);
            var repeat = await service.OpenFriendAsync(target, token).ConfigureAwait(false);
            Require(opened.State == "friend-chat-unverified" && repeat.State == "friend-chat-pending" && api.Creates == 1,
                "Uncertain creation was treated as verified or blindly replayed.");
            api.HasChat = true;
            opened = await service.OpenFriendAsync(target, token).ConfigureAwait(false);
            Require(opened.State == "friend-chat-open" && api.Creates == 1 && api.Sends == 0,
                "The observed late creation was not reconciled.");
        }

        private static LeagueConversationService Create(Fixture api, Func<TimeSpan> clock)
        {
            var social = new LeagueSocialManagementService(api, api, () => api.Owner);
            return new LeagueConversationService(api, api, () => api.Owner,
                friendWriter: api, readSocial: social.ReadFriendDirectoryAsync, clock: clock);
        }

        private static void Require(bool condition, string error)
        { if (!condition) throw new InvalidOperationException(error); }

        private sealed class Fixture : ILeagueClientApi, ILeagueConversationWriteApi, ILeagueFriendConversationWriteApi, ILeagueSocialWriteApi
        {
            internal readonly LeagueClientSession Owner = new LeagueClientSession("LeagueClientUx", 42, 5001, "fixture", "https", "smoke", "HN1", "TENCENT");
            internal string Self = "self-puuid", Peer = "friend-puuid", RosterPeer = "friend-puuid", FriendId = "friend@chat", CreateBody;
            internal int Group = 7, Creates, Sends, RequestReads;
            internal bool CreateApplies = true, HasChat;
            internal bool Blocked;
            private readonly List<object> _messages = new List<object>();
            private readonly JavaScriptSerializer _json = new JavaScriptSerializer();

            internal LeagueSocialSnapshot Social()
            {
                return new LeagueSocialSnapshot
                {
                    Owner = Owner, Self = Self, Phase = "Lobby",
                    Friends = new List<LeagueSocialRow> { new LeagueSocialRow { Kind = "friend", Id = FriendId,
                        Puuid = RosterPeer, Name = "Friend", Group = Group } },
                    Groups = new List<LeagueSocialRow> { new LeagueSocialRow { Kind = "group", Id = "7", Group = 7, Meta = false },
                        new LeagueSocialRow { Kind = "group", Id = "8", Group = 8, Meta = false } },
                    Blocked = Blocked ? new List<LeagueSocialRow> { new LeagueSocialRow { Kind = "blocked", Id = RosterPeer } } :
                        new List<LeagueSocialRow>()
                };
            }

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                string body = null;
                if (path == LeaguePostGameAutomationController.GameflowPhasePath) body = "\"Lobby\"";
                if (path == LeaguePostGameAutomationController.CurrentSummonerPath) body = _json.Serialize(new { puuid = Self, summonerId = 11 });
                if (path == LeagueSocialManagementService.FriendsPath)
                    body = _json.Serialize(new[] { new { id = FriendId, puuid = RosterPeer, gameName = "Friend", groupId = Group } });
                if (path == LeagueSocialManagementService.GroupsPath)
                    body = "[{\"id\":7,\"name\":\"Party\",\"isMetaGroup\":false},{\"id\":8,\"name\":\"Other\",\"isMetaGroup\":false}]";
                if (path == LeagueSocialManagementService.BlockedPath)
                    body = Blocked ? _json.Serialize(new[] { new { id = RosterPeer } }) : "[]";
                if (path == LeagueSocialManagementService.RequestsPath)
                {
                    RequestReads++;
                    body = "[]";
                }
                if (path == LeagueConversationService.Path)
                    body = "[{\"id\":\"another@chat\",\"type\":\"chat\"}" +
                        (HasChat ? "," + _json.Serialize(new { id = FriendId, type = "chat" }) : "") + "]";
                if (path == LeagueConversationService.ActivePath) body = "{\"id\":\"\"}";
                if (path.EndsWith("/messages", StringComparison.Ordinal)) body = _json.Serialize(_messages);
                if (path.EndsWith("/participants", StringComparison.Ordinal))
                    body = _json.Serialize(new[] { new { puuid = Peer, id = FriendId, summonerId = 22 } });
                if (path.EndsWith("/" + Uri.EscapeDataString(FriendId), StringComparison.Ordinal))
                    body = _json.Serialize(new { id = FriendId, type = "chat" });
                return Task.FromResult(body == null ? null : Encoding.UTF8.GetBytes(body));
            }

            public async Task<LeagueClientWriteResponse> TryCreateFriendConversationAsync(LeagueFriendConversation target, CancellationToken token)
            {
                await Task.Delay(1, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                CreateBody = target.CreateBody();
                Creates++; HasChat = CreateApplies;
                return new LeagueClientWriteResponse { StatusCode = CreateApplies ? 201 : 503 };
            }

            public Task<LeagueClientWriteResponse> TryApplyConversationAsync(LeagueConversationSnapshot expected,
                LeagueConversationAction action, string id, string message, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Require(expected.Friend?.Id == id && action == LeagueConversationAction.Send &&
                    LeagueConversationService.TryBuild(expected, action, id, message, out _, out _, out _),
                    "An unscoped send reached the writer.");
                Sends++;
                _messages.Add(new { id = "sent-" + Sends, body = message, type = "chat", fromSummonerId = 11,
                    fromPuuid = Self, isHistorical = false });
                return Task.FromResult(new LeagueClientWriteResponse { StatusCode = 204 });
            }

            public Task<LeagueClientWriteResponse> TryApplySocialAsync(LeagueSocialSnapshot expected,
                LeagueSocialAction action, int index, int group, string text, CancellationToken token)
            { throw new InvalidOperationException("A friend chat must not modify the social roster."); }
        }
    }
}
