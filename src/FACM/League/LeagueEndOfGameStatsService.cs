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
        internal bool IsBot, KillsKnown, AssistsKnown;
        internal long? NeutralMinions, DamageTaken, VisionScore, TurretDamage, ObjectiveDamage, TeammateHealing, TeammateShielding;
        internal long? WardsPlaced, WardsKilled;
        internal int? Subteam, Placement;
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
        internal bool? VerifiedTeamResultWon { get; set; }
        public IReadOnlyList<LeagueEndOfGamePlayerLine> Players { get; set; }
        internal bool CanCompareTeams, CanCompareArena;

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
            if (!Available || Players == null) return Array.Empty<string>();
            if (GameMode == "CHERRY") return ArenaComparison();
            if (!CanCompareTeams || Players.Count != 10) return Array.Empty<string>();
            var self = Players.Where(x => x.IsLocalPlayer).Take(2).ToArray();
            if (self.Length != 1 || Players.Any(x => x.SummonerId <= 0 || x.IsBot || x.TeamId != 100 && x.TeamId != 200) ||
                Players.Select(x => x.SummonerId).Distinct().Count() != Players.Count) return Array.Empty<string>();
            var allies = Players.Where(x => x.TeamId == self[0].TeamId).ToArray();
            var enemies = Players.Where(x => x.TeamId != self[0].TeamId).ToArray();
            if (allies.Length != 5 || enemies.Length != 5) return Array.Empty<string>();
            var result = new List<string>(10);
            AddComparison(result, allies, enemies, x => x.DamageKnown ? x.DamageToChampions : (decimal?)null,
                UiTextKeys.LeaguePostgameCompareDamage);
            AddComparison(result, allies, enemies, x => x.GoldKnown ? x.GoldEarned : (decimal?)null,
                UiTextKeys.LeaguePostgameCompareGold);
            AddComparison(result, allies, enemies, x => x.MinionsKnown && x.NeutralMinions.HasValue
                ? x.MinionsKilled + (decimal)x.NeutralMinions.Value : (decimal?)null, UiTextKeys.LeaguePostgameCompareCs);
            AddComparison(result, allies, enemies, x => x.DamageTaken, UiTextKeys.LeaguePostgameCompareDamageTaken);
            AddComparison(result, allies, enemies, x => x.VisionScore, UiTextKeys.LeaguePostgameCompareVision);
            if (GameMode == "CLASSIC")
            {
                AddComparison(result, allies, enemies, x => x.WardsPlaced, UiTextKeys.LeaguePostgameCompareWardsPlaced);
                AddComparison(result, allies, enemies, x => x.WardsKilled, UiTextKeys.LeaguePostgameCompareWardsKilled);
            }
            AddComparison(result, allies, enemies, x => x.KillsKnown ? x.Kills : (decimal?)null,
                UiTextKeys.LeaguePostgameCompareKills);
            AddComparison(result, allies, enemies, x => x.TurretDamage, UiTextKeys.LeaguePostgameCompareTurretDamage);
            AddComparison(result, allies, enemies, x => x.ObjectiveDamage, UiTextKeys.LeaguePostgameCompareObjectiveDamage);
            AddComparison(result, allies, enemies, x => x.TeammateHealing, UiTextKeys.LeaguePostgameCompareTeammateHealing);
            AddComparison(result, allies, enemies, x => x.TeammateShielding, UiTextKeys.LeaguePostgameCompareTeammateShielding);
            if (self[0].GoldKnown && self[0].GoldEarned >= 0)
            {
                var teamGold = SumIfKnown(allies, x => x.GoldKnown && x.GoldEarned >= 0 ? x.GoldEarned : (decimal?)null);
                var gold = self[0].GoldEarned;
                if (teamGold.HasValue && teamGold.Value > 0 && gold <= teamGold.Value)
                    result.Add(LeagueQueueText.Format(UiTextKeys.LeaguePostgameGoldShare,
                        (gold / teamGold.Value).ToString("P1", CultureInfo.CurrentCulture),
                        gold.ToString("N0", CultureInfo.CurrentCulture), teamGold.Value.ToString("N0", CultureInfo.CurrentCulture)));
            }
            if (self[0].KillsKnown && self[0].AssistsKnown)
            {
                var teamKills = SumIfKnown(allies, x => x.KillsKnown ? x.Kills : (decimal?)null);
                var involved = (long)self[0].Kills + self[0].Assists;
                if (teamKills.HasValue && teamKills.Value > 0 && involved >= 0 && involved <= teamKills.Value)
                    result.Add(LeagueQueueText.Format(UiTextKeys.LeaguePostgameKillParticipation,
                        (involved / teamKills.Value).ToString("P0", CultureInfo.CurrentCulture), involved, teamKills.Value));
            }
            if (self[0].DamageKnown)
            {
                var allyDamage = SumIfKnown(allies, x => x.DamageKnown ? x.DamageToChampions : (decimal?)null);
                var damage = self[0].DamageToChampions;
                if (allyDamage.HasValue && allyDamage.Value > 0 && damage >= 0 && damage <= allyDamage.Value)
                    result.Add(LeagueQueueText.Format(UiTextKeys.LeaguePostgameChampionDamageShare,
                        (damage / allyDamage.Value).ToString("P1", CultureInfo.CurrentCulture),
                        damage.ToString("N0", CultureInfo.CurrentCulture), allyDamage.Value.ToString("N0", CultureInfo.CurrentCulture)));
            }
            if (GameMode == "CLASSIC")
                AddContribution(result, allies, self[0], x => x.VisionScore, UiTextKeys.LeaguePostgameVisionShare);
            AddContribution(result, allies, self[0], x => x.ObjectiveDamage, UiTextKeys.LeaguePostgameObjectiveDamageShare);
            AddContribution(result, allies, self[0], x => x.TeammateHealing, UiTextKeys.LeaguePostgameTeammateHealingShare);
            AddContribution(result, allies, self[0], x => x.TeammateShielding, UiTextKeys.LeaguePostgameTeammateShieldingShare);
            return result;
        }

        private static void AddContribution(List<string> output, LeagueEndOfGamePlayerLine[] team, LeagueEndOfGamePlayerLine self,
            Func<LeagueEndOfGamePlayerLine, decimal?> read, string label)
        {
            var local = read(self);
            if (!local.HasValue || local.Value < 0) return;
            var total = SumIfKnown(team, read);
            if (!total.HasValue || total.Value <= 0 || local.Value > total.Value) return;
            var culture = CultureInfo.CurrentCulture;
            output.Add(LeagueQueueText.Format(label, (local.Value / total.Value).ToString("P1", culture),
                local.Value.ToString("N0", culture), total.Value.ToString("N0", culture)));
        }

        internal IGrouping<int, LeagueEndOfGamePlayerLine>[] VerifiedArenaSubteams()
        {
            var size = LeagueCherryTeams.SubteamSize(QueueId);
            if (GameMode != "CHERRY" || !CanCompareArena || Players == null || Players.Count < 2 * size || Players.Count > 20 ||
                Players.Any(x => x == null || x.SummonerId <= 0 ||
                x.IsBot || !x.Subteam.HasValue || !x.Placement.HasValue) || Players.Select(x => x.SummonerId).Distinct().Count() != Players.Count)
                return null;
            var groups = Players.GroupBy(x => x.Subteam.Value).ToArray();
            return groups.All(g => g.Count() == size && g.Select(x => x.Placement).Distinct().Count() == 1 &&
                g.First().Placement >= 1 && g.First().Placement <= groups.Length) ? groups : null;
        }

        private IReadOnlyList<string> ArenaComparison()
        {
            var groups = VerifiedArenaSubteams();
            if (groups == null) return Array.Empty<string>();
            var local = Players.Where(x => x.IsLocalPlayer).Take(2).ToArray();
            if (local.Length != 1)
                return Array.Empty<string>();
            var own = groups.Single(g => g.Key == local[0].Subteam.Value).ToArray();
            var position = own[0].Placement.Value;
            var result = new List<string> { LeagueQueueText.Format(UiTextKeys.LeaguePostgameArenaPlacement, position, groups.Length) };
            var other = groups.Where(g => g.Key != local[0].Subteam.Value).OrderBy(g => g.First().Placement).ToArray();
            var comparisonRank = other[0].First().Placement.Value;
            if (other.Count(g => g.First().Placement == comparisonRank) != 1) return result;
            var benchmark = other[0].ToArray();
            AddComparison(result, own, benchmark, x => x.DamageKnown ? x.DamageToChampions : (decimal?)null,
                UiTextKeys.LeaguePostgameArenaDamage, comparisonRank);
            AddComparison(result, own, benchmark, x => x.GoldKnown ? x.GoldEarned : (decimal?)null,
                UiTextKeys.LeaguePostgameArenaGold, comparisonRank);
            AddComparison(result, own, benchmark, x => x.MinionsKnown && x.NeutralMinions.HasValue
                ? x.MinionsKilled + (decimal)x.NeutralMinions.Value : (decimal?)null, UiTextKeys.LeaguePostgameArenaCs, comparisonRank);
            return result;
        }

        private static void AddComparison(List<string> output, LeagueEndOfGamePlayerLine[] allies, LeagueEndOfGamePlayerLine[] enemies,
            Func<LeagueEndOfGamePlayerLine, decimal?> read, string label, int? otherPlace = null)
        {
            var ours = SumIfKnown(allies, read);
            var theirs = SumIfKnown(enemies, read);
            if (!ours.HasValue || !theirs.HasValue) return;
            var ownTotal = ours.Value.ToString("N0", CultureInfo.CurrentCulture);
            var otherTotal = theirs.Value.ToString("N0", CultureInfo.CurrentCulture);
            output.Add(otherPlace.HasValue ? LeagueQueueText.Format(label, ownTotal, otherPlace.Value, otherTotal) :
                LeagueQueueText.Format(label, ownTotal, otherTotal));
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
        internal const string GameClientStatsPath = "/lol-end-of-game/v1/gameclient-eog-stats-block";

        private const int MaxScoreboardBytes = 2 * 1024 * 1024;
        private static readonly UTF8Encoding ScoreboardUtf8 = new UTF8Encoding(false, true);
        private readonly ILeagueClientApi _reader;

        public LeagueEndOfGameStatsService(ILeagueClientApi reader)
        {
            _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        }

        public async Task<LeagueEndOfGameSummary> ReadAsync(CancellationToken cancellationToken)
        {
            var bytes = await _reader.TryGetBytesAsync(StatsPath, cancellationToken).ConfigureAwait(false);
            var root = ParseScoreboard(bytes);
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
            var twoTeamOutcome = (mode == "CLASSIC" || mode == "ARAM") && teams?.Length == 2;
            bool? blueWon = null, redWon = null;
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
                    var teamWon = ReadBool(team, "isWinningTeam");
                    if (twoTeamOutcome && TryReadNonnegativeLong(team, "teamId", out var outcomeTeam))
                    {
                        if (outcomeTeam == 100) blueWon = teamWon;
                        else if (outcomeTeam == 200) redWon = teamWon;
                    }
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
                            KillsKnown = killsKnown,
                            Deaths = deathsKnown ? (int)deaths : 0,
                            Assists = assistsKnown ? (int)assists : 0,
                            AssistsKnown = assistsKnown,
                            KdaKnown = killsKnown && deathsKnown && assistsKnown,
                            DamageKnown = damageKnown,
                            GoldKnown = goldKnown,
                            DamageToChampions = damageKnown ? damage : 0,
                            GoldEarned = goldKnown ? gold : 0,
                            MinionsKnown = minionsKnown,
                            MinionsKilled = minionsKnown ? (int)minions : 0,
                            NeutralMinions = neutralKnown ? neutral : (long?)null,
                            DamageTaken = TryReadNonnegativeLong(stats, "TOTAL_DAMAGE_TAKEN", out var damageTaken) ? damageTaken : (long?)null,
                            VisionScore = TryReadNonnegativeLong(stats, "VISION_SCORE", out var vision) ? vision : (long?)null,
                            WardsPlaced = TryReadNonnegativeLong(stats, "WARD_PLACED", out var wardsPlaced) ? wardsPlaced : (long?)null,
                            WardsKilled = TryReadNonnegativeLong(stats, "WARD_KILLED", out var wardsKilled) ? wardsKilled : (long?)null,
                            TurretDamage = TryReadNonnegativeLong(stats, "TOTAL_DAMAGE_DEALT_TO_TURRETS", out var turretDamage)
                                ? turretDamage : (long?)null,
                            ObjectiveDamage = TryReadNonnegativeLong(stats, "TOTAL_DAMAGE_DEALT_TO_OBJECTIVES", out var objectiveDamage)
                                ? objectiveDamage : (long?)null,
                            TeammateHealing = TryReadNonnegativeLong(stats, "TOTAL_HEAL_ON_TEAMMATES", out var teammateHealing)
                                ? teammateHealing : (long?)null,
                            TeammateShielding = TryReadNonnegativeLong(stats, "TOTAL_DAMAGE_SHIELDED_ON_TEAMMATES", out var teammateShielding)
                                ? teammateShielding : (long?)null,
                            IsBot = ReadBool(member, "botPlayer") == true,
                            Subteam = mode == "CHERRY" ? LeagueCherryTeams.ValidSubteamId(ReadCount(stats, "PLAYER_SUBTEAM")) : null,
                            Placement = mode == "CHERRY" ? LeagueCherryTeams.ValidPlacement(ReadCount(stats, "PLAYER_SUBTEAM_PLACEMENT")) : null
                        };
                        if (TryReadNonnegativeLong(member, "summonerId", out var memberId)) line.SummonerId = memberId;
                        line.IsLocalPlayer = localKnown && line.SummonerId == localId;
                        localListedOnOwnTeam |= line.IsLocalPlayer && isPlayerTeam;
                        if (line.IsLocalPlayer && isPlayerTeam && ReadBool(member, "leaver") != true &&
                            ReadBool(member, "wasAfk") != true && ReadBool(stats, "WAS_AFK") != true)
                            rankedResultWon = teamWon;
                        players.Add(line);
                    }
                }
            }

            long gameId;
            if (!TryReadNonnegativeLong(root, "gameId", out gameId) || gameId == 0 || players.Count == 0)
                return LeagueEndOfGameSummary.Unavailable;
            // Older scoreboards can omit the opponent's result. When both standard
            // sides make an explicit claim, conflicting claims cannot label any model.
            var contradictoryResult = twoTeamOutcome && blueWon.HasValue && redWon.HasValue && blueWon == redWon;
            var verifiedResult = !contradictoryResult && playerTeams == 1 && players.Count(player => player.IsLocalPlayer) == 1 &&
                ReadBool(root, "invalid") == false && ReadBool(root, "gameEndedInEarlySurrender") == false
                ? rankedResultWon : null;
            var summary = new LeagueEndOfGameSummary
            {
                Available = true,
                GameId = gameId,
                GameLengthSeconds = (int)ReadDouble(root, "gameLength"),
                GameMode = mode,
                QueueId = (int)ReadDouble(root, "queueId"),
                QueueType = ReadString(root, "queueType"),
                RankedResultWon = ReadBool(root, "ranked") == true ? verifiedResult : null,
                // Draft calibration needs an unambiguous binary outcome, not only the displayed local flag.
                VerifiedTeamResultWon = twoTeamOutcome && blueWon.HasValue && redWon.HasValue && blueWon != redWon
                    ? verifiedResult : null,
                Players = players,
                CanCompareTeams = comparisonRoster && playerTeams == 1 && localListedOnOwnTeam,
                CanCompareArena = mode == "CHERRY" && ReadBool(root, "invalid") != true && ReadBool(root, "gameEndedInEarlySurrender") != true
            };
            AppLog.Info("End-of-game stats: players=" + players.Count.ToString(CultureInfo.InvariantCulture));
            return summary;
        }

        internal async Task<LeagueEndOfGameSummary> ReadArenaClientStatsAsync(long expectedGameId, string account, CancellationToken token,
            int queueId = 0)
        {
            if (expectedGameId <= 0 || !LeagueDynamicMessageService.SafePuuid(account)) return null;
            var bytes = await _reader.TryGetBytesAsync(GameClientStatsPath, token).ConfigureAwait(false);
            var root = ParseScoreboard(bytes);
            if (root == null || !root.TryGetValue("statsBlock", out var rawBlock) || !(rawBlock is Dictionary<string, object> block) ||
                !block.TryGetValue("players", out var rawPlayers) || !(rawPlayers is object[] players) ||
                players.Length < 2 * LeagueCherryTeams.SubteamSize(queueId) || players.Length > 20)
                return null;
            var hasOuterId = root.ContainsKey("gameId");
            var hasInnerId = block.ContainsKey("gameId");
            if (ReadBool(root, "invalid") == true || ReadBool(block, "invalid") == true ||
                ReadBool(root, "gameEndedInEarlySurrender") == true || ReadBool(block, "gameEndedInEarlySurrender") == true ||
                (!hasOuterId && !hasInnerId) || hasOuterId && !MatchesGame(root, expectedGameId) ||
                hasInnerId && !MatchesGame(block, expectedGameId)) return null;
            var roster = new List<LeagueEndOfGamePlayerLine>(players.Length);
            var ids = new HashSet<long>();
            var accounts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in players)
            {
                var player = entry as Dictionary<string, object>;
                var puuid = player != null && player.TryGetValue("PUUID", out var rawAccount) ? rawAccount as string : null;
                if (!LeagueDynamicMessageService.SafePuuid(puuid) || !accounts.Add(puuid) || ReadBool(player, "botPlayer") == true) return null;
                var hasSummoner = player.TryGetValue("summonerId", out var summoner) && summoner != null;
                if (!TryReadNonnegativeLong(player, "summonerId", out var id) && hasSummoner) return null;
                if ((id == 0 && (!TryReadNonnegativeLong(player, "playerId", out id) || id <= 0)) || !ids.Add(id)) return null;
                var kills = ReadCount(player, "playerKills");
                var deaths = ReadCount(player, "playerDeaths");
                var assists = ReadCount(player, "playerAssists");
                var damageKnown = TryReadNonnegativeLong(player, "damageDealtToChampions", out var damage);
                var goldKnown = TryReadNonnegativeLong(player, "goldEarned", out var gold);
                roster.Add(new LeagueEndOfGamePlayerLine { IsLocalPlayer = puuid == account, SummonerId = id,
                    Kills = kills.GetValueOrDefault(), Deaths = deaths.GetValueOrDefault(), Assists = assists.GetValueOrDefault(),
                    KdaKnown = kills.HasValue && deaths.HasValue && assists.HasValue,
                    DamageKnown = damageKnown, DamageToChampions = damageKnown ? damage : 0,
                    GoldKnown = goldKnown, GoldEarned = goldKnown ? gold : 0,
                    Subteam = LeagueCherryTeams.ValidSubteamId(ReadCount(player, "subteamId")),
                    Placement = LeagueCherryTeams.ValidPlacement(ReadCount(player, "subteamStanding")) });
            }
            return roster.Count(x => x.IsLocalPlayer) == 1 ? new LeagueEndOfGameSummary
            { Available = true, GameId = expectedGameId, GameMode = "CHERRY", QueueId = queueId, Players = roster, CanCompareArena = true } : null;
        }

        private static Dictionary<string, object> ParseScoreboard(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > MaxScoreboardBytes) return null;
            try
            {
                // Do not turn damaged player labels or other scoreboard data into plausible replacement text.
                return new JavaScriptSerializer { RecursionLimit = 32 }
                    .DeserializeObject(ScoreboardUtf8.GetString(bytes)) as Dictionary<string, object>;
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private static bool MatchesGame(Dictionary<string, object> data, long expected) =>
            TryReadNonnegativeLong(data, "gameId", out var id) && id == expected;

        private static int? ReadCount(Dictionary<string, object> data, string key) =>
            TryReadNonnegativeLong(data, key, out var value) && value <= int.MaxValue ? (int?)value : null;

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
