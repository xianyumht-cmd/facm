using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueEndOfGamePlayerLine
    {
        public int TeamId { get; set; }
        public int ChampionId { get; set; }
        public string DisplayName { get; set; }
        public int Kills { get; set; }
        public int Deaths { get; set; }
        public int Assists { get; set; }
        public bool KdaKnown { get; set; }
        public bool DamageKnown { get; set; }
        public bool GoldKnown { get; set; }
        public long DamageToChampions { get; set; }
        public long GoldEarned { get; set; }
        public int MinionsKilled { get; set; }
        public bool MinionsKnown { get; set; }
        public bool IsLocalPlayer { get; set; }
        internal long SummonerId;
        internal bool IsBot;
        internal long? NeutralMinions;
    }

    internal sealed class LeagueEndOfGameSummary
    {
        public static readonly LeagueEndOfGameSummary Unavailable = new LeagueEndOfGameSummary();

        public bool Available { get; set; }
        public long GameId { get; set; }
        public int GameLengthSeconds { get; set; }
        public string GameMode { get; set; }
        public int QueueId { get; set; }
        public string QueueType { get; set; }
        public bool? RankedResultWon { get; set; }
        public IReadOnlyList<LeagueEndOfGamePlayerLine> Players { get; set; }
        internal bool CanCompareTeams;

        public string DurationText
        {
            get
            {
                if (GameLengthSeconds <= 0) return "-";
                return GameLengthSeconds / 60 + ":" + (GameLengthSeconds % 60).ToString("00", CultureInfo.InvariantCulture);
            }
        }

        internal IReadOnlyList<string> TeamComparison()
        {
            if (!Available || !CanCompareTeams || Players == null || Players.Count != 10) return Array.Empty<string>();
            var self = Players.Where(x => x.IsLocalPlayer).Take(2).ToArray();
            if (self.Length != 1 || Players.Any(x => x.SummonerId <= 0 || x.IsBot || x.TeamId != 100 && x.TeamId != 200) ||
                Players.Select(x => x.SummonerId).Distinct().Count() != Players.Count) return Array.Empty<string>();
            var allies = Players.Where(x => x.TeamId == self[0].TeamId).ToArray();
            var enemies = Players.Where(x => x.TeamId != self[0].TeamId).ToArray();
            if (allies.Length != 5 || enemies.Length != 5) return Array.Empty<string>();
            var result = new List<string>(3);
            AddComparison(result, allies, enemies, x => x.DamageKnown ? x.DamageToChampions : (decimal?)null,
                UiTextKeys.LeaguePostgameCompareDamage);
            AddComparison(result, allies, enemies, x => x.GoldKnown ? x.GoldEarned : (decimal?)null,
                UiTextKeys.LeaguePostgameCompareGold);
            AddComparison(result, allies, enemies, x => x.MinionsKnown && x.NeutralMinions.HasValue
                ? x.MinionsKilled + (decimal)x.NeutralMinions.Value : (decimal?)null, UiTextKeys.LeaguePostgameCompareCs);
            return result;
        }

        private static void AddComparison(List<string> output, LeagueEndOfGamePlayerLine[] allies, LeagueEndOfGamePlayerLine[] enemies,
            Func<LeagueEndOfGamePlayerLine, decimal?> read, string label)
        {
            var ours = SumIfKnown(allies, read);
            var theirs = SumIfKnown(enemies, read);
            if (ours.HasValue && theirs.HasValue)
                output.Add(LeagueQueueText.Format(label, ours.Value.ToString("N0", CultureInfo.CurrentCulture),
                    theirs.Value.ToString("N0", CultureInfo.CurrentCulture)));
        }

        private static decimal? SumIfKnown(IEnumerable<LeagueEndOfGamePlayerLine> players, Func<LeagueEndOfGamePlayerLine, decimal?> read)
        {
            decimal sum = 0;
            foreach (var player in players)
            {
                var value = read(player);
                if (!value.HasValue) return null;
                sum += value.Value;
            }
            return sum;
        }
    }

    /// <summary>
    /// Reads the post-game stats block that the stock client only surfaces as a basic table.
    /// The payload shape changes across queues, so every field is optional and parsed defensively.
    /// </summary>
    internal sealed class LeagueEndOfGameStatsService
    {
        internal const string StatsPath = "/lol-end-of-game/v1/eog-stats-block";

        private readonly ILeagueClientApi _reader;

        public LeagueEndOfGameStatsService(ILeagueClientApi reader)
        {
            _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        }

        public async Task<LeagueEndOfGameSummary> ReadAsync(CancellationToken cancellationToken)
        {
            var bytes = await _reader.TryGetBytesAsync(StatsPath, cancellationToken).ConfigureAwait(false);
            if (bytes == null || bytes.Length == 0) return LeagueEndOfGameSummary.Unavailable;

            Dictionary<string, object> root;
            try
            {
                root = new JavaScriptSerializer().DeserializeObject(Encoding.UTF8.GetString(bytes))
                    as Dictionary<string, object>;
            }
            catch (ArgumentException) { return LeagueEndOfGameSummary.Unavailable; }
            catch (InvalidOperationException) { return LeagueEndOfGameSummary.Unavailable; }
            if (root == null) return LeagueEndOfGameSummary.Unavailable;

            var localPlayer = root.ContainsKey("localPlayer") ? root["localPlayer"] as Dictionary<string, object> : null;
            long localId;
            var localKnown = TryReadNonnegativeLong(localPlayer, "summonerId", out localId) && localId > 0;

            var players = new List<LeagueEndOfGamePlayerLine>();
            var playerTeams = 0;
            var localListedOnOwnTeam = false;
            bool? rankedResultWon = null;
            var teams = root.ContainsKey("teams") ? root["teams"] as object[] : null;
            var mode = ReadString(root, "gameMode");
            var comparisonRoster = (mode == "CLASSIC" || mode == "ARAM") && teams?.Length == 2 &&
                ReadBool(root, "invalid") == false && ReadBool(root, "gameEndedInEarlySurrender") != true;
            if (teams != null)
            {
                foreach (var teamItem in teams)
                {
                    var team = teamItem as Dictionary<string, object>;
                    if (team == null) continue;
                    var isPlayerTeam = ReadBool(team, "isPlayerTeam") == true;
                    if (isPlayerTeam) playerTeams++;
                    var teamId = (int)ReadDouble(team, "teamId");
                    var members = team.ContainsKey("players") ? team["players"] as object[] : null;
                    comparisonRoster &= members?.Length == 5 && TryReadNonnegativeLong(team, "teamId", out var strictTeamId) &&
                        (strictTeamId == 100 || strictTeamId == 200);
                    if (members == null) continue;
                    foreach (var memberItem in members)
                    {
                        var member = memberItem as Dictionary<string, object>;
                        if (member == null) continue;
                        var stats = member.ContainsKey("stats") ? member["stats"] as Dictionary<string, object> : null;
                        long kills, deaths, assists, damage, gold, minions;
                        var killsKnown = TryReadNonnegativeLong(stats, "CHAMPIONS_KILLED", out kills) && kills <= int.MaxValue;
                        var deathsKnown = TryReadNonnegativeLong(stats, "NUM_DEATHS", out deaths) && deaths <= int.MaxValue;
                        var assistsKnown = TryReadNonnegativeLong(stats, "ASSISTS", out assists) && assists <= int.MaxValue;
                        var damageKnown = TryReadNonnegativeLong(stats, "TOTAL_DAMAGE_DEALT_TO_CHAMPIONS", out damage);
                        var goldKnown = TryReadNonnegativeLong(stats, "GOLD_EARNED", out gold);
                        var minionsKnown = TryReadNonnegativeLong(stats, "MINIONS_KILLED", out minions) && minions <= int.MaxValue;
                        var neutralKnown = TryReadNonnegativeLong(stats, "NEUTRAL_MINIONS_KILLED", out var neutral) && neutral <= int.MaxValue;
                        var line = new LeagueEndOfGamePlayerLine
                        {
                            TeamId = teamId,
                            ChampionId = (int)ReadDouble(member, "championId"),
                            DisplayName = ReadString(member, "summonerName") ?? ReadString(member, "riotIdGameName"),
                            Kills = killsKnown ? (int)kills : 0,
                            Deaths = deathsKnown ? (int)deaths : 0,
                            Assists = assistsKnown ? (int)assists : 0,
                            KdaKnown = killsKnown && deathsKnown && assistsKnown,
                            DamageKnown = damageKnown,
                            GoldKnown = goldKnown,
                            DamageToChampions = damageKnown ? damage : 0,
                            GoldEarned = goldKnown ? gold : 0,
                            MinionsKnown = minionsKnown,
                            MinionsKilled = minionsKnown ? (int)minions : 0,
                            NeutralMinions = neutralKnown ? neutral : (long?)null,
                            IsBot = ReadBool(member, "botPlayer") == true
                        };
                        if (TryReadNonnegativeLong(member, "summonerId", out var memberId)) line.SummonerId = memberId;
                        line.IsLocalPlayer = localKnown && line.SummonerId == localId;
                        localListedOnOwnTeam |= line.IsLocalPlayer && isPlayerTeam;
                        if (line.IsLocalPlayer && isPlayerTeam && ReadBool(member, "leaver") != true &&
                            ReadBool(member, "wasAfk") != true && ReadBool(stats, "WAS_AFK") != true)
                            rankedResultWon = ReadBool(team, "isWinningTeam");
                        players.Add(line);
                    }
                }
            }

            long gameId;
            if (!TryReadNonnegativeLong(root, "gameId", out gameId) || gameId == 0 || players.Count == 0)
                return LeagueEndOfGameSummary.Unavailable;
            var summary = new LeagueEndOfGameSummary
            {
                Available = true,
                GameId = gameId,
                GameLengthSeconds = (int)ReadDouble(root, "gameLength"),
                GameMode = mode,
                QueueId = (int)ReadDouble(root, "queueId"),
                QueueType = ReadString(root, "queueType"),
                RankedResultWon = playerTeams == 1 && players.FindAll(player => player.IsLocalPlayer).Count == 1 &&
                    ReadBool(root, "ranked") == true && ReadBool(root, "invalid") == false &&
                    ReadBool(root, "gameEndedInEarlySurrender") == false ? rankedResultWon : null,
                Players = players,
                CanCompareTeams = comparisonRoster && playerTeams == 1 && localListedOnOwnTeam
            };
            AppLog.Info("End-of-game stats: players=" + players.Count.ToString(CultureInfo.InvariantCulture));
            return summary;
        }

        private static string ReadString(Dictionary<string, object> value, string key)
        {
            object entry;
            return value != null && value.TryGetValue(key, out entry) && entry != null
                ? Convert.ToString(entry, CultureInfo.InvariantCulture)
                : null;
        }

        private static double ReadDouble(Dictionary<string, object> value, string key)
        {
            object entry;
            if (value == null || !value.TryGetValue(key, out entry) || entry == null) return 0;
            double parsed;
            return double.TryParse(Convert.ToString(entry, CultureInfo.InvariantCulture),
                NumberStyles.Any, CultureInfo.InvariantCulture, out parsed) ? parsed : 0;
        }

        private static bool? ReadBool(Dictionary<string, object> value, string key)
        {
            object entry;
            return value != null && value.TryGetValue(key, out entry) && entry is bool ? (bool?)entry : null;
        }

        private static bool TryReadNonnegativeLong(Dictionary<string, object> value, string key, out long result)
        {
            return long.TryParse(ReadString(value, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out result) && result >= 0;
        }

        private static double ReadStat(Dictionary<string, object> stats, string key)
        {
            return ReadDouble(stats, key);
        }
    }
}
