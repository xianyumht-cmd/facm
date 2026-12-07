using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using FACM.Performance;

namespace FACM.League
{
    internal enum LeagueBenchSwapRoute
    {
        Legacy,
        TeamBuilder
    }

    internal sealed class LeagueLiveSnapshot
    {
        public LeagueLiveSnapshot()
        {
            Players = new List<LeagueLivePlayerRow>();
            AllyBans = new List<int>();
            EnemyBans = new List<int>();
            BenchChampionIds = new List<int>();
            BenchSwapRoute = LeagueBenchSwapRoute.Legacy;
        }

        public bool Connected { get; set; }
        public string Phase { get; set; }
        public LeagueActivityLevel Activity { get; set; }
        public string BudgetName { get; set; }
        public DateTime UpdatedAtUtc { get; set; }

        public bool SgpEnriched { get; set; }
        public long GameId { get; set; }
        internal string SelectionId { get; set; }
        internal long? LoadoutDeadlineUtcMs { get; set; }
        public int QueueId { get; set; }
        public string QueueName { get; set; }
        public string QueueType { get; set; }
        public int MapId { get; set; }
        public string MapName { get; set; }
        public string GameMode { get; set; }
        internal string GameflowMode { get; set; }
        internal string LocalTeam { get; set; }

        internal string PlayerSide(LeagueLivePlayerRow row)
        {
            if (LocalTeam == null || (row.Side != "team-1" && row.Side != "team-2")) return row.Side;
            return row.Side == LocalTeam ? "ally" : "enemy";
        }

        public int LocalPlayerCellId { get; set; }
        public string TimerPhase { get; set; }
        public int TimerMillisecondsLeft { get; set; }
        public string LocalActionType { get; set; }
        public int LocalActionChampionId { get; set; }
        public bool BenchEnabled { get; set; }
        public LeagueBenchSwapRoute BenchSwapRoute { get; set; }

        public List<int> AllyBans { get; private set; }
        public List<int> EnemyBans { get; private set; }
        public List<int> BenchChampionIds { get; private set; }
        public List<LeagueLivePlayerRow> Players { get; private set; }
    }

    // Immutable display-only sample; never authorize actions from extrapolated time.
    internal sealed class LeagueChampSelectTimerSample
    {
        private const int MaxPhaseMs = 600000;
        private const int FreshnessMs = 3000;
        private readonly int _remaining;
        private readonly long _stamp;
        private readonly int _sourceAgeMs;
        internal bool Precise { get; }
        internal string Phase { get; }

        private LeagueChampSelectTimerSample(string phase, int remaining, long stamp, bool precise, int sourceAgeMs = 0)
        {
            Phase = phase;
            _remaining = remaining;
            _stamp = stamp;
            _sourceAgeMs = sourceAgeMs;
            Precise = precise;
        }

        internal static LeagueChampSelectTimerSample Create(string phase, object remaining, object sourceEpoch,
            long observedEpoch, long stamp)
        {
            int milliseconds;
            if ((phase != "PLANNING" && phase != "BAN_PICK" && phase != "FINALIZATION" && phase != "GAME_STARTING") ||
                !int.TryParse(Convert.ToString(remaining, CultureInfo.InvariantCulture), NumberStyles.None,
                    CultureInfo.InvariantCulture, out milliseconds) || milliseconds > MaxPhaseMs) return null;
            if (sourceEpoch == null) return new LeagueChampSelectTimerSample(phase, milliseconds, stamp, false);
            long epoch;
            if (!long.TryParse(Convert.ToString(sourceEpoch, CultureInfo.InvariantCulture), NumberStyles.None,
                    CultureInfo.InvariantCulture, out epoch) || epoch <= 0 || epoch > observedEpoch ||
                observedEpoch - epoch > MaxPhaseMs) return null;
            var sourceAge = (int)(observedEpoch - epoch);
            return new LeagueChampSelectTimerSample(phase, Math.Max(0, milliseconds - sourceAge), stamp, true, sourceAge);
        }

        private double Age(long stamp) => (stamp - (double)_stamp) * 1000d / Stopwatch.Frequency;

        internal int ValidFor(long stamp)
        {
            var age = Age(stamp);
            return age < 0 || age >= FreshnessMs ? 0 : (int)Math.Floor(FreshnessMs - age);
        }

        internal int? RemainingAt(long stamp)
        {
            if (ValidFor(stamp) <= 0) return null;
            return Precise ? Math.Max(0, _remaining - (int)Math.Floor(Age(stamp))) : _remaining;
        }

        internal int? VoiceRemainingAt(long stamp)
        {
            var localAge = Age(stamp);
            return Precise && localAge >= 0 && _sourceAgeMs + localAge < FreshnessMs ? RemainingAt(stamp) : null;
        }

        internal static string Format(int milliseconds, bool precise) =>
            precise ? (Math.Ceiling(milliseconds / 100d) / 10d).ToString("0.0", CultureInfo.InvariantCulture) + "s" :
                Math.Ceiling(milliseconds / 1000d).ToString(CultureInfo.InvariantCulture) + "s";

        internal static void ValidateForSmokeTest()
        {
            const long epoch = 1796083200000L;
            var start = Stopwatch.Frequency * 10L;
            var elapsed = start + Stopwatch.Frequency;
            var sample = Create("BAN_PICK", 4500, epoch - 750, epoch, start);
            if (sample == null || !sample.Precise || sample.RemainingAt(start) != 3750 ||
                sample.RemainingAt(elapsed) != 2750 || sample.ValidFor(elapsed) != 2000 ||
                sample.RemainingAt(start + Stopwatch.Frequency * 3) != null ||
                sample.RemainingAt(start - Stopwatch.Frequency) != null ||
                Format(3250, true) != "3.3s" || Format(3250, false) != "4s")
                throw new InvalidOperationException("Champ Select timer lost source correction, monotonic age or freshness.");
            var late = Create("BAN_PICK", 5500, epoch - 2500, epoch, start);
            var expired = start + Stopwatch.Frequency;
            if (late?.VoiceRemainingAt(start) != 3000 || late.VoiceRemainingAt(expired) != null ||
                late.RemainingAt(expired) != 2000 || late.VoiceRemainingAt(start - Stopwatch.Frequency) != null ||
                Create("BAN_PICK", 5500, epoch - 3000, epoch, start)?.VoiceRemainingAt(start) != null)
                throw new InvalidOperationException("A delayed source timer was still eligible for voice, or display freshness changed.");
            var fallback = Create("BAN_PICK", 4500, null, epoch, start);
            if (fallback == null || fallback.Precise || fallback.RemainingAt(elapsed) != 4500 ||
                fallback.VoiceRemainingAt(start) != null ||
                Create("BAN_PICK", 4500, epoch + 1, epoch, start) != null ||
                Create("BAN_PICK", 4500, epoch - 600001, epoch, start) != null ||
                Create("BAN_PICK", 4500, "invalid", epoch, start) != null ||
                Create("BAN_PICK", 4500.5, epoch, epoch, start) != null ||
                Create("BAN_PICK", -1, epoch, epoch, start) != null ||
                Create("BAN_PICK", 100, epoch - 200, epoch, start)?.RemainingAt(start) != 0)
                throw new InvalidOperationException("Champ Select timer accepted invalid or unsupported precision evidence.");
        }
    }

    // Prefix of fully completed action sets plus the first unfinished set.
    internal sealed class LeagueChampSelectActionSetSample
    {
        private readonly string[] _prefix;

        internal LeagueChampSelectActionSetSample(IEnumerable<string> prefix)
        {
            _prefix = prefix.ToArray();
        }

        // 0 same set, 1 verified forward progression, -1 missing/contradictory prefix.
        internal int Compare(LeagueChampSelectActionSetSample previous)
        {
            if (previous == null || _prefix.Length == 0 || _prefix.Length < previous._prefix.Length) return -1;
            for (var index = 0; index < previous._prefix.Length; index++)
                if (!string.Equals(_prefix[index], previous._prefix[index], StringComparison.Ordinal)) return -1;
            return _prefix.Length == previous._prefix.Length ? 0 : 1;
        }
    }

    internal sealed class LeagueBenchQuickPickState
    {
        public string AutoSelectGroup { get; set; }
        public string AutoSelectContext { get; set; }
        public LeagueBenchQuickPickState()
        {
            ChampionIds = new List<int>();
            AllyBans = new List<int>();
            EnemyBans = new List<int>();
            Players = new List<LeagueLivePlayerRow>();
            SwapRoute = LeagueBenchSwapRoute.Legacy;
        }

        public bool SessionAvailable { get; set; }
        public bool ShowQuitButton { get; set; }
        public int? RerollsRemaining { get; set; }
        public bool? RerollsDisabled { get; set; }
        public bool CanReroll
        {
            get
            {
                return SessionAvailable && BenchEnabled && !AllowsSubsetChampionPicks &&
                    (QueueId == 450 || string.Equals(GameMode, "ARAM", StringComparison.OrdinalIgnoreCase)) &&
                    LocalChampionId > 0 && RerollsRemaining.GetValueOrDefault() > 0 &&
                    RerollsDisabled == false && string.Equals(TimerPhase, "FINALIZATION", StringComparison.Ordinal) &&
                    (GameId > 0 || !string.IsNullOrEmpty(SelectionId));
            }
        }
        public bool BenchEnabled { get; set; }
        public bool AllowsSubsetChampionPicks { get; set; }
        public long GameId { get; set; }
        public string SelectionId { get; set; }
        internal LeagueClientSession ClientSession { get; set; }
        public int? LocalPickActionId { get; set; }
        public List<int> SubsetChampionIds { get; } = new List<int>();
        public List<int> PickableChampionIds { get; } = new List<int>();
        public bool PickableKnown { get; set; }
        public DateTime ObservedAtUtc { get; set; }
        public bool IsSubsetPhase
        {
            get { return AllowsSubsetChampionPicks && string.Equals(TimerPhase, "BAN_PICK", StringComparison.Ordinal); }
        }
        public bool IsInitialCardSelection { get { return IsSubsetPhase && LocalChampionId <= 0; } }

        public IEnumerable<int> DisplayChampionIds
        {
            get { return (IsSubsetPhase ? SubsetChampionIds.Concat(ChampionIds) : ChampionIds)
                .Where(id => id > 0 && id != LocalChampionId).Distinct(); }
        }

        public bool CanChoose(int championId)
        {
            if (!SessionAvailable || !BenchEnabled || championId <= 0 || championId == LocalChampionId) return false;
            if (IsSubsetPhase)
                return PickableKnown && PickableChampionIds.Contains(championId) &&
                    SubsetChampionIds.Contains(championId) && (!IsInitialCardSelection || LocalPickActionId.HasValue);
            return string.Equals(TimerPhase, "FINALIZATION", StringComparison.Ordinal) &&
                ChampionIds.Contains(championId) &&
                (PickableKnown ? PickableChampionIds.Contains(championId) : !AllowsSubsetChampionPicks);
        }

        public bool SameDraft(LeagueBenchQuickPickState other)
        {
            if (other == null || !SessionAvailable || !other.SessionAvailable ||
                LocalPlayerCellId != other.LocalPlayerCellId || QueueId != other.QueueId) return false;
            if ((ClientSession != null || other.ClientSession != null) &&
                (ClientSession == null || other.ClientSession == null ||
                !LeagueEncounterReplayService.SessionMatches(ClientSession, other.ClientSession))) return false;
            if (GameId > 0 && other.GameId > 0 && GameId != other.GameId) return false;
            if (!string.IsNullOrEmpty(SelectionId) && !string.IsNullOrEmpty(other.SelectionId))
                return string.Equals(SelectionId, other.SelectionId, StringComparison.Ordinal);
            return GameId > 0 && GameId == other.GameId;
        }

        public int QueueId { get; set; }
        public string GameMode { get; set; }
        public int LocalPlayerCellId { get; set; }
        internal bool DraftSwapLocalCellKnown { get; set; }
        public int LocalChampionId { get; set; }
        public string TimerPhase { get; set; }
        public int TimerMillisecondsLeft { get; set; }
        internal LeagueChampSelectTimerSample TimerSample { get; set; }
        internal bool TimerPayloadPresent { get; set; }
        internal long? DraftMutationDeadlineUtcMs { get; set; }
        internal bool HasDraftMutationTime => !DraftMutationDeadlineUtcMs.HasValue ||
            DraftMutationDeadlineUtcMs.Value > DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        internal bool TimerActionSetsPresent { get; set; }
        internal bool AllowsTeamBoost { get; set; }
        internal bool CanReadTeamBoost => SessionAvailable && ClientSession != null && DraftSwapLocalCellKnown &&
            AllowsTeamBoost && TimerPhase == "FINALIZATION" && DraftMutationDeadlineUtcMs.HasValue && HasDraftMutationTime;
        internal LeagueChampSelectActionSetSample TimerActionSet { get; set; }
        public LeagueBenchSwapRoute SwapRoute { get; set; }
        public List<int> ChampionIds { get; private set; }
        public List<int> AllyBans { get; private set; }
        public List<int> EnemyBans { get; private set; }
        public List<LeagueLivePlayerRow> Players { get; private set; }
    }

    internal sealed class LeagueLivePlayerRow
    {
        public string Side { get; set; }
        public int CellId { get; set; }
        public bool IsLocalPlayer { get; set; }
        public string GameName { get; set; }
        public string TagLine { get; set; }
        public string DisplayName { get; set; }
        internal string InternalName { get; set; }
        internal LeagueLivePlayerScore CurrentScore { get; set; }
        public string PuuId { get; set; }
        public long SummonerId { get; set; }
        internal string DraftSwapPuuid { get; set; }
        internal long DraftSwapSummonerId { get; set; }
        internal bool DraftSwapCellKnown { get; set; }
        internal string ObfuscatedPuuid { get; set; }
        internal long ObfuscatedSummonerId { get; set; }
        public string Position { get; set; }
        public string Role { get; set; }
        public int ChampionId { get; set; }
        public int ChampionPickIntent { get; set; }
        public int Spell1Id { get; set; }
        public int Spell2Id { get; set; }

        // Optional presentation-only suffix used by defensively cloned consumers such as the
        // Runtime Companion. Source LeagueLive rows leave this empty, so account identity semantics
        // in the shared Live owner do not change.
        public string PresentationSuffix { get; set; }

        public string AccountName
        {
            get
            {
                string name;
                if (!string.IsNullOrWhiteSpace(GameName))
                    name = string.IsNullOrWhiteSpace(TagLine) ? GameName : GameName + "#" + TagLine;
                else
                    name = DisplayName;

                if (string.IsNullOrWhiteSpace(PresentationSuffix)) return name;
                if (!string.IsNullOrWhiteSpace(name)) return name + " · " + PresentationSuffix;

                // Do not let presentation-only spell text make a previously hidden/anonymous enemy
                // row visible by itself. The suffix may stand alone only when the champion is already
                // revealed by the client (or this is the signed-in local player).
                return ChampionId > 0 || IsLocalPlayer ? PresentationSuffix : name;
            }
        }
    }

    internal static class LeagueQueueModePolicy
    {
        internal const int BaseAramQueueId = 450;
        internal const int GlobalAramMayhemQueueId = 2400;
        internal const int TencentAramMayhemQueueId = 3270;

        public static bool IsAramMayhem(int queueId, string gameMode)
        {
            if (queueId == GlobalAramMayhemQueueId || queueId == TencentAramMayhemQueueId) return true;
            return string.Equals(gameMode, "KIWI", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(gameMode, "ARAM_MAYHEM", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsBaseAram(int queueId, string gameMode)
        {
            if (IsAramMayhem(queueId, gameMode)) return false;
            return queueId == BaseAramQueueId || string.Equals(gameMode, "ARAM", StringComparison.OrdinalIgnoreCase);
        }
    }

    internal static class LeagueLivePolling
    {
        public static TimeSpan ResolveDelay(LeagueActivityLevel activity, bool minimized)
        {
            if (minimized) return TimeSpan.FromSeconds(10);
            if (activity == LeagueActivityLevel.ChampSelect) return TimeSpan.FromSeconds(2);
            if (activity == LeagueActivityLevel.InGame) return TimeSpan.FromSeconds(10);
            if (activity == LeagueActivityLevel.Queueing) return TimeSpan.FromSeconds(5);
            if (activity == LeagueActivityLevel.Client) return TimeSpan.FromSeconds(5);
            return TimeSpan.FromSeconds(10);
        }
    }
}
