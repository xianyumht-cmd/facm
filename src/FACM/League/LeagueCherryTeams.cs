using System;
using System.Collections.Generic;
using System.Linq;

namespace FACM.League
{
    internal static class LeagueCherryTeams
    {
        // Tencent 16.23 match history CHERRY_SIZE_3_QUEUES.
        internal static int SubteamSize(int queueId)
        {
            switch (queueId)
            {
                case 1740: case 1750: case 1751: case 1753: case 1756: case 1759: case 1562: case 1565: return 3;
                default: return 2;
            }
        }

        internal static bool IsCherry(string mode)
        {
            return string.Equals(mode, "CHERRY", StringComparison.OrdinalIgnoreCase);
        }

        internal static int? ValidSubteamId(int? id)
        {
            return id > 0 && id <= 20 ? id : null;
        }

        internal static int? ValidPlacement(int? placement)
        {
            return placement > 0 && placement <= 20 ? placement : null;
        }

        internal static int GroupId(LeaguePlayerMatchParticipant participant, bool cherry)
        {
            return participant == null ? 0 : cherry ? participant.PlayerSubteamId.GetValueOrDefault() : participant.TeamId;
        }

        internal static int GroupId(LeaguePlayerMatchSummary participant, bool cherry)
        {
            return participant == null ? 0 : cherry
                ? ValidSubteamId(participant.PlayerSubteamId).GetValueOrDefault() : participant.TeamId;
        }

        internal static int? Placement(IEnumerable<LeaguePlayerMatchParticipant> players)
        {
            var placements = players.Select(player => player.SubteamPlacement).Distinct().ToArray();
            return placements.Length == 1 ? placements[0] : null;
        }
    }
}
