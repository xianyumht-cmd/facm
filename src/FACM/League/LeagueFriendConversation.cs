using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace FACM.League
{
    internal interface ILeagueFriendConversationWriteApi
    {
        Task<LeagueClientWriteResponse> TryCreateFriendConversationAsync(LeagueFriendConversation target, CancellationToken token);
    }

    internal sealed class LeagueFriendConversation
    {
        internal LeagueClientSession Owner { get; }
        internal string Self { get; }
        internal string Phase { get; }
        internal string Id { get; }
        internal string Peer { get; }
        internal string Name { get; }
        internal int? Group { get; }
        internal int Filter { get; }

        private LeagueFriendConversation(LeagueSocialSnapshot snapshot, LeagueSocialRow row, int filter)
        {
            Owner = snapshot.Owner; Self = snapshot.Self; Phase = snapshot.Phase;
            Id = row.Id; Peer = row.Puuid; Name = row.Name; Group = row.Group; Filter = filter;
        }

        internal static LeagueFriendConversation From(LeagueSocialSnapshot snapshot, int index, int filter)
        {
            var row = snapshot?.At(index);
            if (snapshot?.Owner == null || !LeagueSocialManagementService.SafeId(snapshot.Self) ||
                snapshot.Phase != "None" && snapshot.Phase != "Lobby" || row?.Kind != "friend" ||
                !LeagueChatEventStream.SafeId(row.Id) || !LeagueSocialManagementService.SafeId(row.Puuid) ||
                row.Id == snapshot.Self || row.Puuid == snapshot.Self || string.IsNullOrWhiteSpace(row.Name) ||
                !AllowsPeer(snapshot, row.Id, row.Puuid) ||
                filter < -1 || (filter >= 0 && (row.Group != filter ||
                    !snapshot.SelectableGroups().Any(x => x.Group == filter))) ||
                snapshot.Friends?.Count(x => x.Id == row.Id || x.Puuid == row.Puuid) != 1)
                return null;
            return new LeagueFriendConversation(snapshot, row, filter);
        }

        internal bool Matches(LeagueSocialSnapshot snapshot)
        {
            if (snapshot?.Self != Self || snapshot.Phase != Phase ||
                !LeagueEncounterReplayService.SessionMatches(Owner, snapshot.Owner)) return false;
            var matches = snapshot.Friends?.Where(x => x.Id == Id || x.Puuid == Peer).Take(2).ToArray();
            return matches?.Length == 1 && matches[0].Id == Id && matches[0].Puuid == Peer && matches[0].Group == Group &&
                AllowsPeer(snapshot, Id, Peer) && (Filter == -1 || snapshot.SelectableGroups().Any(x => x.Group == Filter));
        }

        private static bool AllowsPeer(LeagueSocialSnapshot snapshot, string id, string peer)
        {
            return snapshot.Blocked != null && !snapshot.Blocked.Any(x => x.Id == id || x.Id == peer || x.Puuid == peer);
        }

        internal bool MatchesOwner(LeagueConversationSnapshot snapshot)
        {
            return snapshot?.Self == Self && snapshot.Phase == Phase &&
                LeagueEncounterReplayService.SessionMatches(Owner, snapshot.Owner);
        }

        internal bool Bind(LeagueConversationSnapshot snapshot)
        {
            if (!MatchesOwner(snapshot) || snapshot.SelectedId != Id || snapshot.Messages == null ||
                snapshot.At(snapshot.IndexOf(Id))?.Type != "chat" || snapshot.Members == null) return false;
            var peers = 0;
            var selves = 0;
            foreach (var member in snapshot.Members)
            {
                if (member.Puuid == Self || member.Id == snapshot.SelfId)
                {
                    if (member.Id > 0 && member.Id != snapshot.SelfId ||
                        member.ChatId == Id || !string.IsNullOrEmpty(member.Puuid) && member.Puuid != Self ||
                        ++selves != 1) return false;
                    continue;
                }
                if (member.Puuid != Peer && (member.ChatId != Id || !string.IsNullOrEmpty(member.Puuid)) ||
                    member.ChatId != null && member.ChatId != Id) return false;
                if (++peers != 1) return false;
            }
            if (peers != 1) return false;
            var entry = snapshot.At(snapshot.IndexOf(Id));
            entry.Name = Name;
            snapshot.Entries = new System.Collections.Generic.List<LeagueConversationEntry> { entry };
            snapshot.Friend = this;
            return true;
        }

        internal string CreateBody() { return new JavaScriptSerializer().Serialize(new { id = Id, type = "chat" }); }
    }
}
