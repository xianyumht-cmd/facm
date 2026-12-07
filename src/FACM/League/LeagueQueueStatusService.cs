using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal static class LeagueQueueText
    {
        internal static string Format(string key, params object[] values)
        {
            try { return string.Format(CultureInfo.CurrentCulture, UiTextRuntime.Text(key), values); }
            catch (FormatException)
            {
                return string.Format(CultureInfo.CurrentCulture,
                    UiTextCatalog.DefaultEntries.First(x => x.Key == key).Value, values);
            }
        }
    }

    internal sealed class LeagueQueueStatus
    {
        public static readonly LeagueQueueStatus Unavailable = new LeagueQueueStatus { Available = false };

        public bool Available { get; set; }
        public bool InQueue { get; set; }
        public bool ElapsedKnown { get; set; }
        public bool EstimateKnown { get; set; }
        internal bool EstimateUsesCompatibilityField { get; set; }
        public double EstimatedSeconds { get; set; }
        public double SecondsInQueue { get; set; }
        public int QueueId { get; set; }
        public bool QueueIdMalformed { get; set; }
        internal bool RoomQueueConflict { get; set; }
        public double PenaltySecondsRemaining { get; set; }
        public bool PenaltyRemainingKnown { get; set; }
        public bool ReportedLowPriority { get; set; }
        public bool LowPriorityMalformed { get; set; }
        public string SearchState { get; set; }
        public string HistorySummary { get; set; }
        public DateTime? ObservedAtUtc { get; set; }
        public long? LocalReadMilliseconds { get; set; }

        public string Summary
        {
            get
            {
                if (!Available) return SearchState == "Error"
                    ? AppendReadEvidence(UiTextRuntime.Text(UiTextKeys.LeagueQueueSearchReportedError))
                    : UiTextRuntime.Text(UiTextKeys.LeagueQueueStatusUnknown);
                if (RoomQueueConflict) return AppendReadEvidence(UiTextRuntime.Text(UiTextKeys.LeagueQueueRoomConflict));
                var found = SearchState == "Found";
                // Show elapsed whole seconds without jumping ahead of the observed wait.
                var queued = (int)Math.Floor(SecondsInQueue);
                var estimate = (int)Math.Ceiling(EstimatedSeconds);
                var elapsedMinutes = queued / 60;
                var elapsedSeconds = (queued % 60).ToString("00", CultureInfo.InvariantCulture);
                var text = found ? (ElapsedKnown ? LeagueQueueText.Format(UiTextKeys.LeagueQueueStatusFoundElapsed,
                    elapsedMinutes, elapsedSeconds) : UiTextRuntime.Text(UiTextKeys.LeagueQueueStatusFound)) :
                    !InQueue ? UiTextRuntime.Text(UiTextKeys.LeagueQueueStatusIdle) :
                    ElapsedKnown ? LeagueQueueText.Format(UiTextKeys.LeagueQueueStatusElapsed,
                        elapsedMinutes, elapsedSeconds) :
                    UiTextRuntime.Text(UiTextKeys.LeagueQueueStatusSearching);
                if (!found && InQueue)
                    text += " · " + (EstimateKnown && estimate > 0 ?
                        LeagueQueueText.Format(EstimateUsesCompatibilityField
                            ? UiTextKeys.LeagueQueueCompatibilityEstimate : UiTextKeys.LeagueQueueOfficialEstimate, estimate) :
                        UiTextRuntime.Text(UiTextKeys.LeagueQueueEstimateUnknown));
                if ((InQueue || found) && LowPriorityMalformed)
                    text += " · " + UiTextRuntime.Text(UiTextKeys.LeagueQueueLowPriorityMalformed);
                else if ((InQueue || found) && ReportedLowPriority)
                    text += " · " + (!PenaltyRemainingKnown ?
                        UiTextRuntime.Text(UiTextKeys.LeagueQueueLowPriorityUnknown) :
                        PenaltySecondsRemaining > 0 ?
                            LeagueQueueText.Format(UiTextKeys.LeagueQueueLowPriorityRemaining, (long)Math.Ceiling(PenaltySecondsRemaining)) :
                            UiTextRuntime.Text(UiTextKeys.LeagueQueueLowPriorityElapsed));
                if (!string.IsNullOrEmpty(HistorySummary)) text += " · " + HistorySummary;
                return AppendReadEvidence(text);
            }
        }

        private string AppendReadEvidence(string text)
        {
            if (LocalReadMilliseconds.HasValue)
                text += " · " + LeagueQueueText.Format(UiTextKeys.LeagueQueueLocalReadTime, LocalReadMilliseconds.Value);
            if (ObservedAtUtc.HasValue)
                text += " · " + LeagueQueueText.Format(UiTextKeys.LeagueQueueStatusObservedAt,
                    ObservedAtUtc.Value.ToLocalTime().ToString("MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            return text;
        }
    }

    /// <summary>
    /// Reads the live matchmaking search document. The stock client hides the estimate and the
    /// low-priority penalty behind a vague status line, but both fields ship in this payload.
    /// </summary>
    internal sealed class LeagueQueueStatusService
    {
        internal const string SearchPath = "/lol-matchmaking/v1/search";

        private readonly ILeagueClientApi _reader;

        public LeagueQueueStatusService(ILeagueClientApi reader)
        {
            _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        }

        public async Task<LeagueQueueStatus> ReadAsync(CancellationToken cancellationToken)
        {
            var sample = await ReadSampleAsync(_reader, cancellationToken).ConfigureAwait(false);
            return ParseSearch(sample.Item1, sample.Item2, sample.Item3);
        }

        internal static async Task<Tuple<byte[], DateTime, long>> ReadSampleAsync(ILeagueClientApi reader, CancellationToken token)
        {
            var watch = Stopwatch.StartNew();
            var bytes = await reader.TryGetBytesAsync(SearchPath, token).ConfigureAwait(false);
            watch.Stop();
            token.ThrowIfCancellationRequested();
            return Tuple.Create(bytes, DateTime.UtcNow, watch.ElapsedMilliseconds);
        }

        internal static LeagueQueueStatus ParseSearch(byte[] bytes, DateTime? observedAtUtc = null, long? localReadMilliseconds = null)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 256 * 1024) return LeagueQueueStatus.Unavailable;

            System.Collections.Generic.Dictionary<string, object> root;
            try
            {
                root = new JavaScriptSerializer { MaxJsonLength = 256 * 1024, RecursionLimit = 32 }.DeserializeObject(new UTF8Encoding(false, true).GetString(bytes))
                    as System.Collections.Generic.Dictionary<string, object>;
            }
            catch (ArgumentException) { return LeagueQueueStatus.Unavailable; }
            catch (InvalidOperationException) { return LeagueQueueStatus.Unavailable; }
            if (root == null) return LeagueQueueStatus.Unavailable;
            object rawState;
            root.TryGetValue("searchState", out rawState);
            var searchState = rawState as string;
            var readDuration = observedAtUtc.HasValue && localReadMilliseconds.HasValue && localReadMilliseconds.Value >= 0
                ? localReadMilliseconds : null;
            // The client skips Error search updates; retain only the response receipt, not queue fields.
            if (searchState == "Error") return new LeagueQueueStatus
            {
                SearchState = searchState, ObservedAtUtc = observedAtUtc, LocalReadMilliseconds = readDuration
            };
            if (rawState != null && string.IsNullOrWhiteSpace(searchState)) return LeagueQueueStatus.Unavailable;
            var recognizedActive = searchState == "Searching" || searchState == "Found";
            object inQueue;
            var hasRawQueueFlag = root.TryGetValue("isCurrentlyInQueue", out inQueue) && inQueue != null;
            var hasQueueFlag = inQueue is bool;
            if ((hasRawQueueFlag && !hasQueueFlag) ||
                (!hasQueueFlag && !recognizedActive) ||
                (hasQueueFlag && !(bool)inQueue && searchState == "Searching") ||
                (hasQueueFlag && (bool)inQueue && searchState != null && !recognizedActive))
                return LeagueQueueStatus.Unavailable;
            var active = hasQueueFlag ? (bool)inQueue : true;
            double elapsed, estimate, alternative = 0;
            var elapsedKnown = TryReadDuration(root, "timeInQueue", out elapsed);
            var estimateKnown = TryReadDuration(root, "estimatedQueueTime", out estimate);
            // A present canonical field owns the estimate, including an explicit zero
            // or an invalid value. Only a missing value permits the legacy fallback.
            var compatibilityEstimate = !HasValue(root, "estimatedQueueTime") &&
                TryReadDuration(root, "estimatedQueueTimeInSeconds", out alternative);
            if (compatibilityEstimate)
            {
                estimate = alternative;
                estimateKnown = true;
            }

            object lowRaw;
            var low = root.TryGetValue("lowPriorityData", out lowRaw)
                ? lowRaw as System.Collections.Generic.Dictionary<string, object> : null;

            int queueId;
            object rawQueue;
            var hasQueue = root.TryGetValue("queueId", out rawQueue) && rawQueue != null;
            var queueValid = TryReadQueueId(rawQueue, out queueId);
            var malformedQueue = hasQueue && !queueValid;
            if (!queueValid) queueId = 0;
            double penalty, originalPenalty;
            var penaltyKnown = TryReadDuration(low, "penaltyTimeRemaining", out penalty);
            var originalKnown = TryReadDuration(low, "penaltyTime", out originalPenalty);
            object reasonRaw;
            var malformedReason = low != null && low.TryGetValue("reason", out reasonRaw) &&
                reasonRaw != null && !(reasonRaw is string);
            var lowMalformed = (lowRaw != null && low == null) || malformedReason ||
                (HasValue(low, "penaltyTimeRemaining") && !penaltyKnown) ||
                (HasValue(low, "penaltyTime") && !originalKnown);
            return new LeagueQueueStatus
            {
                Available = true,
                InQueue = active,
                ElapsedKnown = elapsedKnown,
                EstimateKnown = estimateKnown,
                EstimateUsesCompatibilityField = compatibilityEstimate,
                EstimatedSeconds = estimate,
                SecondsInQueue = elapsed,
                QueueId = queueId,
                QueueIdMalformed = malformedQueue,
                PenaltySecondsRemaining = penalty,
                PenaltyRemainingKnown = penaltyKnown,
                ReportedLowPriority = penalty > 0 || originalPenalty > 0 ||
                    string.Equals(ReadString(low, "reason"), "QUEUE_DELAY", StringComparison.Ordinal),
                LowPriorityMalformed = lowMalformed,
                SearchState = searchState,
                ObservedAtUtc = observedAtUtc,
                LocalReadMilliseconds = readDuration
            };
        }

        internal static bool TryReadQueueId(object raw, out int queueId)
        {
            // A floating-point token can stringify as a whole number. It is still
            // not a queue identifier and must not feed the history bucket.
            if (raw is int integer) { queueId = integer; return queueId >= 0; }
            if (raw is long wide && wide >= 0 && wide <= int.MaxValue)
            { queueId = (int)wide; return true; }
            queueId = 0;
            return raw is string text && int.TryParse(text, NumberStyles.None,
                CultureInfo.InvariantCulture, out queueId) && queueId >= 0;
        }

        private static bool TryReadDuration(System.Collections.Generic.Dictionary<string, object> value, string key, out double result)
        {
            result = 0;
            var raw = ReadString(value, key);
            double parsed;
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) ||
                double.IsNaN(parsed) || double.IsInfinity(parsed) || parsed < 0 || parsed > int.MaxValue) return false;
            result = parsed;
            return true;
        }

        private static bool HasValue(System.Collections.Generic.Dictionary<string, object> value, string key)
        {
            object entry;
            return value != null && value.TryGetValue(key, out entry) && entry != null;
        }

        private static string ReadString(System.Collections.Generic.Dictionary<string, object> value, string key)
        {
            object entry;
            return value != null && value.TryGetValue(key, out entry) && entry != null
                ? Convert.ToString(entry, CultureInfo.InvariantCulture) : null;
        }

    }
}
