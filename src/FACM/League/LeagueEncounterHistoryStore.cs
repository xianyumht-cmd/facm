using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueEncounterRecord
    {
        public long GameId { get; set; }
        public string SelfPuuid { get; set; }
        public string Puuid { get; set; }
        public string Region { get; set; }
        public string PlatformId { get; set; }
        public string QueueType { get; set; }
        public DateTime UpdatedUtc { get; set; }
    }

    internal sealed class LeagueEncounterHistoryState
    {
        public int Version { get; set; } = 1;
        public List<LeagueEncounterRecord> Games { get; set; } = new List<LeagueEncounterRecord>();
    }

    internal sealed class LeagueEncounterHistoryPage
    {
        public IReadOnlyList<LeagueEncounterRecord> Records { get; set; }
        public int Total { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }

    internal static class LeagueEncounterTagProjection
    {
        // One local read for the visible roster; a game is counted once per opponent.
        internal static IReadOnlyDictionary<string, int> Project(IEnumerable<LeagueEncounterRecord> records,
            string selfPuuid, string region, string platformId, IEnumerable<string> roster,
            IEnumerable<LeagueDynamicMessagePlayer> recentPlayers = null, string currentServerId = null)
        {
            var empty = new Dictionary<string, int>(StringComparer.Ordinal);
            if (records == null || roster == null || !LeagueDynamicMessageService.SafePuuid(selfPuuid) ||
                string.IsNullOrWhiteSpace(region) || string.IsNullOrWhiteSpace(platformId) ||
                region.Length > 64 || platformId.Length > 64) return empty;
            var members = roster.Where(LeagueDynamicMessageService.SafePuuid)
                .Distinct(StringComparer.Ordinal).Take(21).ToArray();
            if (members.Length > 20 || !members.Contains(selfPuuid, StringComparer.Ordinal)) return empty;
            var allowed = new HashSet<string>(members.Where(id => id != selfPuuid), StringComparer.Ordinal);
            var games = allowed.ToDictionary(id => id, id => new HashSet<long>(), StringComparer.Ordinal);
            foreach (var record in records.Where(r => r != null && r.GameId > 0 &&
                r.SelfPuuid == selfPuuid && allowed.Contains(r.Puuid) &&
                string.Equals(r.Region, region, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(r.PlatformId, platformId, StringComparison.OrdinalIgnoreCase)))
                games[record.Puuid].Add(record.GameId);

            // Source met.tsx merges locally saved encounters with recent history.
            // Only mutually confirmed, same-server participant rosters can add an unsaved match.
            if (recentPlayers != null)
            {
                var loaded = recentPlayers.Where(p => p?.Player != null &&
                    LeagueDynamicMessageService.SafePuuid(p.Player.PuuId))
                    .GroupBy(p => p.Player.PuuId, StringComparer.Ordinal)
                    .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First(),
                        StringComparer.Ordinal);
                LeagueDynamicMessagePlayer own;
                if (loaded.TryGetValue(selfPuuid, out own) && own.History?.Matches != null)
                {
                    foreach (var otherId in allowed)
                    {
                        LeagueDynamicMessagePlayer other;
                        if (!loaded.TryGetValue(otherId, out other) || other.History?.Matches == null) continue;
                        var recent = other.History.Matches.Where(m => m != null && m.GameId > 0)
                            .GroupBy(m => m.GameId).Where(g => g.Count() == 1).Select(g => g.First())
                            .Where(m => m.PuuId == otherId && VerifiedRecent(m, selfPuuid, otherId,
                                currentServerId)).Take(LeaguePlayerDataService.MaximumMatchCount)
                            .ToDictionary(m => m.GameId, m => m);
                        foreach (var match in own.History.Matches.Where(m => m != null && m.GameId > 0)
                            .GroupBy(m => m.GameId).Where(g => g.Count() == 1).Select(g => g.First())
                            .Where(m => m.PuuId == selfPuuid && VerifiedRecent(m, selfPuuid, otherId,
                                currentServerId)).Take(LeaguePlayerDataService.MaximumMatchCount))
                        {
                            LeaguePlayerMatchSummary counterpart;
                            if (recent.TryGetValue(match.GameId, out counterpart) &&
                                string.Equals(match.SgpServerId ?? "", counterpart.SgpServerId ?? "",
                                    StringComparison.OrdinalIgnoreCase))
                                games[otherId].Add(match.GameId);
                        }
                    }
                }
            }
            return games.Where(g => g.Value.Count > 0).ToDictionary(g => g.Key,
                g => g.Value.Count, StringComparer.Ordinal);
        }

        private static bool VerifiedRecent(LeaguePlayerMatchSummary match, string selfPuuid,
            string otherPuuid, string currentServerId)
        {
            if (match == null || match.GameId <= 0 || !match.ParticipantResolved ||
                match.MatchPlayers == null || match.MatchPlayers.Length < 2 ||
                match.MatchPlayers.Length > 20 ||
                (!string.IsNullOrEmpty(match.SgpServerId) &&
                    (string.IsNullOrEmpty(currentServerId) ||
                     !string.Equals(match.SgpServerId, currentServerId, StringComparison.OrdinalIgnoreCase))))
                return false;
            var ids = match.MatchPlayers.Select(p => p?.PuuId).ToArray();
            return ids.All(LeagueDynamicMessageService.SafePuuid) &&
                ids.Distinct(StringComparer.Ordinal).Count() == ids.Length &&
                ids.Contains(selfPuuid, StringComparer.Ordinal) &&
                ids.Contains(otherPuuid, StringComparer.Ordinal);
        }
    }

    // Encounter metadata stays on this computer, separate from cloud preferences and tagged-player exchange.
    internal sealed class LeagueEncounterHistoryStore
    {
        private const int MaximumEntries = 10000;
        private const int MaximumBytes = 4 * 1024 * 1024;
        private readonly string _path;
        private readonly object _sync = new object();
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = MaximumBytes };

        internal LeagueEncounterHistoryStore(string dataDirectory)
        {
            if (string.IsNullOrWhiteSpace(dataDirectory)) throw new ArgumentException("Data directory required.", nameof(dataDirectory));
            _path = Path.Combine(Path.GetFullPath(dataDirectory), "league-encounters.json");
        }

        internal static LeagueEncounterHistoryStore CreateDefault()
        {
            return new LeagueEncounterHistoryStore(RuntimePaths.DataDirectory);
        }

        internal int SaveGame(long gameId, string selfPuuid, string region, string platformId,
            string queueType, IEnumerable<string> participants)
        {
            if (gameId <= 0 || !ValidPuuid(selfPuuid) || !ValidRegion(region) || !ValidRegion(platformId) ||
                string.IsNullOrWhiteSpace(queueType) || queueType.Length > 64 || queueType.Any(char.IsControl) ||
                participants == null) throw new ArgumentException("Invalid encountered game metadata.");
            var players = participants.Take(11).ToList();
            if (players.Count < 2 || players.Count > 10 || players.Any(p => !ValidPuuid(p)) ||
                players.Distinct(StringComparer.Ordinal).Count() != players.Count || !players.Contains(selfPuuid))
                throw new ArgumentException("Invalid encountered game participants.", nameof(participants));
            var scopeRegion = Normalize(region);
            var scopePlatform = Normalize(platformId);
            lock (_sync)
            {
                var state = ReadState();
                var existing = new HashSet<string>(state.Games.Select(Key), StringComparer.Ordinal);
                var updated = DateTime.UtcNow;
                var added = 0;
                foreach (var player in players.Where(p => p != selfPuuid))
                {
                    var record = new LeagueEncounterRecord { GameId = gameId, Puuid = player, SelfPuuid = selfPuuid,
                        Region = scopeRegion, PlatformId = scopePlatform, QueueType = queueType,
                        UpdatedUtc = updated };
                    if (existing.Add(Key(record))) { state.Games.Add(record); added++; }
                }
                if (added == 0) return 0;
                state.Games = state.Games.OrderByDescending(p => p.UpdatedUtc)
                    .ThenByDescending(p => p.GameId).Take(MaximumEntries).ToList();
                // Keep the largest prefix of recent records that fits the existing byte contract.
                SaveWithinCapacity(state);
                return added;
            }
        }

        internal IReadOnlyList<LeagueEncounterRecord> ReadPlayer(string selfPuuid, string playerPuuid,
            string region, string platformId, int maximum = 40)
        {
            return QueryPlayer(selfPuuid, playerPuuid, region, platformId, 1, maximum).Records;
        }

        internal IReadOnlyList<LeagueEncounterRecord> ReadAll()
        {
            lock (_sync)
            {
                return ReadState().Games.Select(p => new LeagueEncounterRecord
                {
                    GameId = p.GameId, SelfPuuid = p.SelfPuuid, Puuid = p.Puuid,
                    Region = p.Region, PlatformId = p.PlatformId, QueueType = p.QueueType,
                    UpdatedUtc = p.UpdatedUtc
                }).ToArray();
            }
        }

        // Mirrors Akari's player-scoped encountered-game query: optional exact queue.type,
        // stable time ordering and bounded pagination. Never returns another account's data.
        internal LeagueEncounterHistoryPage QueryPlayer(string selfPuuid, string playerPuuid,
            string region, string platformId, int page = 1, int pageSize = 40,
            string queueType = null, bool newestFirst = true)
        {
            page = Math.Max(1, Math.Min(10000, page));
            pageSize = Math.Max(1, Math.Min(100, pageSize));
            var result = new LeagueEncounterHistoryPage { Page = page, PageSize = pageSize,
                Records = new LeagueEncounterRecord[0] };
            if (!ValidPuuid(selfPuuid) || !ValidPuuid(playerPuuid) || !ValidRegion(region) || !ValidRegion(platformId))
                return result;
            if (queueType != null && (queueType.Length > 64 || queueType.Any(char.IsControl)))
                return result;
            var scopeRegion = Normalize(region);
            var scopePlatform = Normalize(platformId);
            lock (_sync)
            {
                var matches = ReadState().Games.Where(p => p.SelfPuuid == selfPuuid && p.Puuid == playerPuuid &&
                    p.Region == scopeRegion && p.PlatformId == scopePlatform &&
                    (string.IsNullOrEmpty(queueType) || p.QueueType == queueType));
                var sorted = newestFirst ? matches.OrderByDescending(p => p.UpdatedUtc).ThenByDescending(p => p.GameId) :
                    matches.OrderBy(p => p.UpdatedUtc).ThenBy(p => p.GameId);
                result.Total = matches.Count();
                result.Records = sorted.Skip((page - 1) * pageSize).Take(pageSize).ToArray();
                return result;
            }
        }

        internal bool DeleteGame(long gameId, string selfPuuid, string playerPuuid, string region, string platformId)
        {
            if (gameId <= 0 || !ValidPuuid(selfPuuid) || !ValidPuuid(playerPuuid) ||
                !ValidRegion(region) || !ValidRegion(platformId)) return false;
            var scopeRegion = Normalize(region);
            var scopePlatform = Normalize(platformId);
            lock (_sync)
            {
                var state = ReadState();
                var removed = state.Games.RemoveAll(p => p.GameId == gameId && p.SelfPuuid == selfPuuid &&
                    p.Puuid == playerPuuid && p.Region == scopeRegion && p.PlatformId == scopePlatform);
                if (removed > 0) SaveState(state);
                return removed > 0;
            }
        }

        private LeagueEncounterHistoryState ReadState()
        {
            if (!File.Exists(_path)) return new LeagueEncounterHistoryState();
            if (new FileInfo(_path).Length > MaximumBytes) throw new InvalidDataException("Encounter history is too large.");
            LeagueEncounterHistoryState state;
            try { state = _json.Deserialize<LeagueEncounterHistoryState>(File.ReadAllText(_path, Encoding.UTF8)); }
            catch (ArgumentException e) { throw new InvalidDataException("Encounter history cannot be parsed.", e); }
            catch (InvalidOperationException e) { throw new InvalidDataException("Encounter history cannot be parsed.", e); }
            if (state == null || state.Version != 1 || state.Games == null || state.Games.Count > MaximumEntries ||
                state.Games.Any(p => p == null || p.GameId <= 0 || !ValidPuuid(p.SelfPuuid) ||
                    !ValidPuuid(p.Puuid) || p.Puuid == p.SelfPuuid || !ValidRegion(p.Region) ||
                    !ValidRegion(p.PlatformId) || string.IsNullOrWhiteSpace(p.QueueType) ||
                    p.QueueType.Length > 64 || p.QueueType.Any(char.IsControl)) ||
                state.Games.GroupBy(Key, StringComparer.Ordinal).Any(g => g.Count() > 1))
                throw new InvalidDataException("Encounter history contains invalid entries.");
            return state;
        }

        private void SaveWithinCapacity(LeagueEncounterHistoryState state)
        {
            var recent = state.Games;
            var low = 1;
            var high = recent.Count;
            string best = null;
            while (low <= high)
            {
                var middle = low + (high - low) / 2;
                state.Games = recent.Take(middle).ToList();
                string text;
                try { text = _json.Serialize(state); }
                catch (InvalidOperationException) { high = middle - 1; continue; }
                if (Encoding.UTF8.GetByteCount(text) <= MaximumBytes)
                { best = text; low = middle + 1; }
                else high = middle - 1;
            }
            if (best == null) throw new InvalidOperationException("Encounter history size limit reached.");
            WriteState(best);
        }

        private void SaveState(LeagueEncounterHistoryState state)
        {
            WriteState(_json.Serialize(state));
        }

        private void WriteState(string body)
        {
            if (Encoding.UTF8.GetByteCount(body) > MaximumBytes)
                throw new InvalidOperationException("Encounter history size limit reached.");
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            var temporary = _path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temporary, body, new UTF8Encoding(false));
                if (File.Exists(_path)) File.Replace(temporary, _path, _path + ".bak", true);
                else File.Move(temporary, _path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private static string Key(LeagueEncounterRecord p)
        {
            return p.SelfPuuid + "|" + Normalize(p.Region) + "|" + Normalize(p.PlatformId) +
                "|" + p.GameId + "|" + p.Puuid;
        }

        private static string Normalize(string value) { return (value ?? string.Empty).Trim().ToUpperInvariant(); }
        private static bool ValidRegion(string value)
        {
            value = Normalize(value);
            return value.Length <= 32 && value.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_');
        }
        private static bool ValidPuuid(string value) { return LeagueDynamicMessageService.SafePuuid(value); }
    }
}
