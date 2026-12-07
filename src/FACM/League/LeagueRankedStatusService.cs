using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace FACM.League
{
    internal sealed class LeagueRankedQueueLine
    {
        public string QueueType { get; set; }
        public string Tier { get; set; }
        public string Division { get; set; }
        public int LeaguePoints { get; set; }
        public bool LeaguePointsKnown { get; set; }
        public bool RecordKnown { get; set; }
        public int Wins { get; set; }
        public int Losses { get; set; }

        public string Display
        {
            get
            {
                var queue = QueueType == "RANKED_SOLO_5x5" ? LeaguePresenceText.Get(null, LeaguePresenceUiTextKeys.RankedQueueSolo) :
                    QueueType == "RANKED_FLEX_SR" ? LeaguePresenceText.Get(null, LeaguePresenceUiTextKeys.RankedQueueFlex) : "其他队列";
                if (string.Equals(Tier, "UNRANKED", StringComparison.OrdinalIgnoreCase)) return queue + " 未定级";
                var tier = TierLabel(Tier);
                if (tier == null) return queue + " 段位未知";
                var division = Division == "I" || Division == "II" || Division == "III" || Division == "IV" ? " " + Division : string.Empty;
                return queue + " " + tier + division +
                    (LeaguePointsKnown ? " " + LeaguePoints + " LP" : " · 胜点未知") +
                    (RecordKnown ? " (" + Wins + "胜" + Losses + "负)" : string.Empty);
            }
        }

        internal static string TierLabel(string tier)
        {
            string key;
            switch (tier)
            {
                case "IRON": key = LeaguePresenceUiTextKeys.RankedTierIron; break;
                case "BRONZE": key = LeaguePresenceUiTextKeys.RankedTierBronze; break;
                case "SILVER": key = LeaguePresenceUiTextKeys.RankedTierSilver; break;
                case "GOLD": key = LeaguePresenceUiTextKeys.RankedTierGold; break;
                case "PLATINUM": key = LeaguePresenceUiTextKeys.RankedTierPlatinum; break;
                case "EMERALD": key = LeaguePresenceUiTextKeys.RankedTierEmerald; break;
                case "DIAMOND": key = LeaguePresenceUiTextKeys.RankedTierDiamond; break;
                case "MASTER": key = LeaguePresenceUiTextKeys.RankedTierMaster; break;
                case "GRANDMASTER": key = LeaguePresenceUiTextKeys.RankedTierGrandmaster; break;
                case "CHALLENGER": key = LeaguePresenceUiTextKeys.RankedTierChallenger; break;
                default: return null;
            }
            return LeaguePresenceText.Get(null, key);
        }
    }

    internal sealed class LeagueRankedSnapshot
    {
        public static readonly LeagueRankedSnapshot Unavailable = new LeagueRankedSnapshot { Available = false };

        public bool Available { get; set; }
        public IReadOnlyList<LeagueRankedQueueLine> Queues { get; set; }
    }

    internal sealed class LeagueLpChangeNotice
    {
        public static readonly LeagueLpChangeNotice None = new LeagueLpChangeNotice();

        public bool Available { get; set; }
        public long GameId { get; set; }
        public int LeaguePointsDelta { get; set; }
        public int? LeaguePoints { get; set; }
        public int? ProvisionalGamesRemaining { get; set; }
        public int? AfkPenalty { get; set; }
        public int? Consolation { get; set; }
        public string Reason { get; set; }
        public bool InOrUnknownMiniseries { get; set; }
        public string QueueType { get; set; }
        public string Tier { get; set; }
        public string Division { get; set; }
        public bool Promoted { get; set; }
        public bool Demoted { get; set; }

        public string Summary
        {
            get
            {
                if (!Available) return "胜点变化未知";
                var sign = LeaguePointsDelta >= 0 ? "+" : string.Empty;
                var text = QueueType + " " + sign + LeaguePointsDelta + " LP";
                if (Promoted) text += " · 晋级";
                else if (Demoted) text += " · 降级";
                return text;
            }
        }
    }

    /// <summary>
    /// Reads ranked standings from the local client and polls the LP-change notice that the stock
    /// client only flashes for a moment after a game.
    /// </summary>
    internal sealed class LeagueRankedStatusService
    {
        internal const string StatsPath = "/lol-ranked/v1/current-ranked-stats";
        internal const string LpChangePath = "/lol-ranked/v1/current-lp-change-notification";

        private const int StandingsLimit = 256 * 1024;
        private const int ReceiptLimit = 16 * 1024;
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private readonly ILeagueClientApi _reader;

        public LeagueRankedStatusService(ILeagueClientApi reader)
        {
            _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        }

        public async Task<LeagueRankedSnapshot> ReadRankedAsync(CancellationToken cancellationToken)
        {
            var bytes = await _reader.TryGetBytesAsync(StatsPath, cancellationToken).ConfigureAwait(false);
            if (bytes == null || bytes.Length == 0 || bytes.Length > StandingsLimit) return LeagueRankedSnapshot.Unavailable;

            Dictionary<string, object> root;
            try
            {
                root = new JavaScriptSerializer { MaxJsonLength = StandingsLimit, RecursionLimit = 32 }
                    .DeserializeObject(StrictUtf8.GetString(bytes))
                    as Dictionary<string, object>;
            }
            catch (ArgumentException) { return LeagueRankedSnapshot.Unavailable; }
            catch (InvalidOperationException) { return LeagueRankedSnapshot.Unavailable; }
            if (root == null) return LeagueRankedSnapshot.Unavailable;

            var queues = new List<LeagueRankedQueueLine>();
            object queuesRaw;
            var queueMap = root.TryGetValue("queueMap", out queuesRaw)
                ? queuesRaw as Dictionary<string, object> : null;
            if (queueMap == null) return LeagueRankedSnapshot.Unavailable;
            {
                foreach (var pair in queueMap)
                {
                    var entry = pair.Value as Dictionary<string, object>;
                    if (entry == null) return LeagueRankedSnapshot.Unavailable;
                    int lp, wins, losses;
                    var lpKnown = TryReadNonnegativeInt(entry, "leaguePoints", out lp);
                    var winsKnown = TryReadNonnegativeInt(entry, "wins", out wins);
                    var lossesKnown = TryReadNonnegativeInt(entry, "losses", out losses);
                    queues.Add(new LeagueRankedQueueLine
                    {
                        QueueType = pair.Key,
                        Tier = ReadString(entry, "tier"),
                        Division = ReadString(entry, "division"),
                        LeaguePoints = lp,
                        LeaguePointsKnown = lpKnown,
                        RecordKnown = winsKnown && lossesKnown,
                        Wins = wins,
                        Losses = losses
                    });
                }
            }

            return new LeagueRankedSnapshot { Available = true, Queues = queues };
        }

        public async Task<LeagueLpChangeNotice> ReadLpChangeAsync(CancellationToken cancellationToken)
        {
            var bytes = await _reader.TryGetBytesAsync(LpChangePath, cancellationToken).ConfigureAwait(false);
            if (bytes == null || bytes.Length == 0 || bytes.Length > ReceiptLimit) return LeagueLpChangeNotice.None;

            Dictionary<string, object> root;
            try
            {
                root = new JavaScriptSerializer { MaxJsonLength = ReceiptLimit, RecursionLimit = 32 }
                    .DeserializeObject(StrictUtf8.GetString(bytes))
                    as Dictionary<string, object>;
            }
            catch (ArgumentException) { return LeagueLpChangeNotice.None; }
            catch (InvalidOperationException) { return LeagueLpChangeNotice.None; }
            int delta;
            long gameId;
            var queue = ReadString(root, "queueType");
            if (root == null || string.IsNullOrWhiteSpace(queue) ||
                !long.TryParse(ReadIntegerText(root, "gameId"), NumberStyles.None, CultureInfo.InvariantCulture, out gameId) || gameId <= 0 ||
                !int.TryParse(ReadIntegerText(root, "leaguePointsDelta"), NumberStyles.Integer, CultureInfo.InvariantCulture, out delta) ||
                delta < -1000 || delta > 1000)
                return LeagueLpChangeNotice.None;

            var reason = ReadString(root, "notifyReason");
            object series;
            return new LeagueLpChangeNotice
            {
                Available = true,
                GameId = gameId,
                LeaguePointsDelta = delta,
                LeaguePoints = ReadInt(root, "leaguePoints"),
                ProvisionalGamesRemaining = ReadInt(root, "provisionalGamesRemaining"),
                AfkPenalty = ReadInt(root, "afkLpPenaltyAmount"),
                Consolation = ReadInt(root, "consolationLpUsed"),
                Reason = reason,
                InOrUnknownMiniseries = root.TryGetValue("miniseriesProgress", out series) &&
                    series != null && !(series is string text && text.Length == 0) &&
                    !(series is object[] rows && rows.Length == 0),
                QueueType = queue,
                Tier = ReadString(root, "tier"),
                Division = ReadString(root, "division"),
                Promoted = reason == "LEAGUE_PROMOTED" || ReadBool(root, "promoted"),
                Demoted = reason == "LEAGUE_DEMOTED" || ReadBool(root, "demoted")
            };
        }

        private static bool TryReadNonnegativeInt(Dictionary<string, object> value, string key, out int result)
        {
            return int.TryParse(ReadIntegerText(value, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out result) && result >= 0;
        }

        private static bool ReadBool(Dictionary<string, object> value, string key)
        {
            object entry;
            return value != null && value.TryGetValue(key, out entry) && entry is bool && (bool)entry;
        }

        private static string ReadString(Dictionary<string, object> value, string key)
        {
            object entry;
            return value != null && value.TryGetValue(key, out entry) ? entry as string : null;
        }

        private static string ReadIntegerText(Dictionary<string, object> value, string key)
        {
            if (value == null || !value.TryGetValue(key, out var entry)) return null;
            return entry is int || entry is long ? Convert.ToString(entry, CultureInfo.InvariantCulture) : entry as string;
        }

        private static int? ReadInt(Dictionary<string, object> value, string key)
        {
            int parsed;
            return int.TryParse(ReadIntegerText(value, key), NumberStyles.Integer, CultureInfo.InvariantCulture,
                out parsed) ? (int?)parsed : null;
        }
    }
}
