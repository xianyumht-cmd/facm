using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueQueueHistorySummary
    {
        internal int Completed, Interrupted;
        internal int MedianLow, MedianHigh, QuartileLow, QuartileHigh;
        internal bool HasRange, Exceeded;
        internal bool RemainingApplicable, HasRemainingRange;
        internal int RemainingCompleted, RemainingUncertain, RemainingLow, RemainingHigh;
    }

    // Aggregate local observations only; no account, party, match, or session identity is persisted.
    internal sealed class LeagueQueueHistory
    {
        private const int Capacity = 256;
        private const int BucketCapacity = 48;
        private const int MaximumSeconds = 7200;
        private static readonly TimeSpan Retention = TimeSpan.FromDays(14);
        private static readonly Lazy<LeagueQueueHistory> Default = new Lazy<LeagueQueueHistory>(
            () => new LeagueQueueHistory(Path.Combine(RuntimePaths.DataDirectory, "queue-history.txt")));
        internal static LeagueQueueHistory Shared => Default.Value;
        private readonly object _sync = new object();
        private readonly string _path;
        private readonly List<Sample> _samples = new List<Sample>();

        private sealed class Sample
        {
            internal string Platform;
            internal int Queue;
            internal DateTime Day;
            internal int Lower, Upper;
            internal bool Completed;
        }

        internal LeagueQueueHistory(string path)
        {
            _path = path;
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists || file.Length > 64 * 1024) return;
                foreach (var line in File.ReadLines(path).Take(Capacity))
                {
                    var fields = line.Split('|');
                    int queue, lower, upper;
                    long ticks;
                    if (fields.Length != 6 || !ValidPlatform(fields[0]) ||
                        !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out queue) || queue <= 0 ||
                        !long.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out ticks) ||
                        ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks || ticks % TimeSpan.TicksPerDay != 0 ||
                        !int.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out lower) ||
                        !int.TryParse(fields[4], NumberStyles.None, CultureInfo.InvariantCulture, out upper) ||
                        lower <= 0 || upper < lower || upper > MaximumSeconds ||
                        (fields[5] != "0" && fields[5] != "1") ||
                        (fields[5] == "0" && lower != upper) || (fields[5] == "1" && upper - lower > 10)) continue;
                    _samples.Add(new Sample { Platform = fields[0], Queue = queue,
                        Day = new DateTime(ticks, DateTimeKind.Utc), Lower = lower, Upper = upper,
                        Completed = fields[5] == "1" });
                }
            }
            catch { _samples.Clear(); }
        }

        internal static string Platform(LeagueClientSession session)
        {
            var value = session?.PlatformId?.Trim().ToUpperInvariant();
            return ValidPlatform(value) ? value : null;
        }

        private static bool ValidPlatform(string value)
        {
            return !string.IsNullOrEmpty(value) && value.Length <= 16 &&
                value.All(ch => (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == '_' || ch == '-');
        }

        internal static bool ValidDuration(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0 && value <= MaximumSeconds;
        }

        private void Prune(DateTime now)
        {
            var day = now.Date;
            _samples.RemoveAll(x => day - x.Day >= Retention);
            foreach (var bucket in _samples.GroupBy(x => x.Platform + "|" + x.Queue).ToArray())
                foreach (var old in NewestFirst(bucket).Skip(BucketCapacity).ToArray()) _samples.Remove(old);
            if (_samples.Count > Capacity)
                foreach (var old in NewestFirst(_samples).Skip(Capacity).ToArray()) _samples.Remove(old);
        }

        private static IEnumerable<Sample> NewestFirst(IEnumerable<Sample> rows) =>
            // Prefer the latest UTC day even if the system clock rolled back; break same-day ties by observation order.
            rows.Reverse().OrderByDescending(row => row.Day);

        internal void Record(string platform, int queue, DateTime now, double seconds, double gap, bool completed)
        {
            if (!ValidPlatform(platform) || queue <= 0 || !ValidDuration(seconds) || seconds < 1 ||
                (completed && (double.IsNaN(gap) || double.IsInfinity(gap) || gap < 0 || gap > 8))) return;
            var lower = (int)Math.Floor(seconds);
            var upper = completed ? (int)Math.Ceiling(seconds + gap) : lower;
            if (upper > MaximumSeconds)
            {
                // We observed the wait, but cannot bound its completion inside the supported range.
                completed = false;
                upper = lower;
            }
            lock (_sync)
            {
                Prune(now);
                _samples.Add(new Sample { Platform = platform, Queue = queue, Day = now.Date,
                    Lower = lower, Upper = upper, Completed = completed });
                Prune(now);
                Persist();
            }
        }

        private void Persist()
        {
            if (string.IsNullOrEmpty(_path)) return;
            var temp = _path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                File.WriteAllLines(temp, _samples.Select(x => string.Join("|", x.Platform,
                    x.Queue.ToString(CultureInfo.InvariantCulture), x.Day.Ticks.ToString(CultureInfo.InvariantCulture),
                    x.Lower.ToString(CultureInfo.InvariantCulture), x.Upper.ToString(CultureInfo.InvariantCulture),
                    x.Completed ? "1" : "0")), Encoding.UTF8);
                if (File.Exists(_path)) File.Replace(temp, _path, null);
                else File.Move(temp, _path);
            }
            catch { } // A read-only installation can still use its in-memory observations.
            finally { try { if (File.Exists(temp)) File.Delete(temp); } catch { } }
        }

        internal LeagueQueueHistorySummary Summarize(string platform, int queue, DateTime now, double? elapsed)
        {
            if (!ValidPlatform(platform) || queue <= 0) return null;
            Sample[] rows;
            lock (_sync)
            {
                // A read after a wall-clock correction must not erase observations made on a later day.
                var day = now.Date;
                rows = NewestFirst(_samples.Where(x => x.Platform == platform && x.Queue == queue &&
                    x.Day <= day && day - x.Day < Retention)).Take(BucketCapacity).ToArray();
            }
            var completed = rows.Where(x => x.Completed).ToArray();
            var summary = new LeagueQueueHistorySummary
            {
                Completed = completed.Length,
                Interrupted = rows.Length - completed.Length
            };
            if (elapsed.HasValue && ValidDuration(elapsed.Value))
            {
                summary.RemainingApplicable = true;
                var survivors = completed.Where(x => x.Lower > elapsed.Value).ToArray();
                summary.RemainingCompleted = survivors.Length;
                // A completed interval crossing the current wait has unknown membership.
                // An interruption never proves when the match would have been found.
                summary.RemainingUncertain = summary.Interrupted +
                    completed.Count(x => x.Lower <= elapsed.Value && x.Upper > elapsed.Value);
                if (survivors.Length >= 5 && summary.RemainingUncertain <= survivors.Length)
                {
                    var remainingLower = survivors.Select(x => (int)Math.Floor(x.Lower - elapsed.Value)).OrderBy(x => x).ToArray();
                    var remainingUpper = survivors.Select(x => (int)Math.Ceiling(x.Upper - elapsed.Value)).OrderBy(x => x).ToArray();
                    summary.HasRemainingRange = true;
                    summary.RemainingLow = Quantile(remainingLower, 0.25);
                    summary.RemainingHigh = Quantile(remainingUpper, 0.75);
                }
            }
            if (summary.Completed < 5 || summary.Interrupted > summary.Completed) return summary;
            // Descriptive observed bounds only; interrupted waits are not exchangeable completed samples.
            var lower = completed.Select(x => x.Lower).OrderBy(x => x).ToArray();
            var upper = completed.Select(x => x.Upper).OrderBy(x => x).ToArray();
            summary.HasRange = true;
            summary.MedianLow = Quantile(lower, 0.5);
            summary.MedianHigh = Quantile(upper, 0.5);
            summary.QuartileLow = Quantile(lower, 0.25);
            summary.QuartileHigh = Quantile(upper, 0.75);
            summary.Exceeded = elapsed.HasValue && ValidDuration(elapsed.Value) && elapsed.Value > summary.QuartileHigh;
            return summary;
        }

        internal string Describe(string platform, int queue, DateTime now, double? elapsed)
        {
            var summary = Summarize(platform, queue, now, elapsed);
            if (summary == null) return null;
            string text;
            if (!summary.HasRange)
                text = LeagueQueueText.Format(UiTextKeys.LeagueQueueHistoryInsufficient, summary.Completed, summary.Interrupted);
            else
            {
                var median = summary.MedianLow.ToString(CultureInfo.InvariantCulture) +
                    (summary.MedianLow == summary.MedianHigh ? "" : "–" + summary.MedianHigh.ToString(CultureInfo.InvariantCulture));
                text = LeagueQueueText.Format(UiTextKeys.LeagueQueueHistoryRange, median, summary.QuartileLow,
                    summary.QuartileHigh, summary.Completed, summary.Interrupted);
                if (summary.Exceeded) text += " · " + UiTextRuntime.Text(UiTextKeys.LeagueQueueHistoryExceeded);
            }
            if (summary.RemainingApplicable)
                text += " · " + (summary.HasRemainingRange
                    ? LeagueQueueText.Format(UiTextKeys.LeagueQueueHistoryRemainingRange, summary.RemainingLow,
                        summary.RemainingHigh, summary.RemainingCompleted, summary.RemainingUncertain)
                    : LeagueQueueText.Format(UiTextKeys.LeagueQueueHistoryRemainingInsufficient,
                        summary.RemainingCompleted, summary.RemainingUncertain));
            return text;
        }

        private static int Quantile(int[] sorted, double probability)
        {
            return sorted[(int)Math.Ceiling(sorted.Length * probability) - 1];
        }

        internal static int ParseLobbyQueue(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 256 * 1024) return 0;
            try
            {
                var root = new JavaScriptSerializer { MaxJsonLength = 256 * 1024, RecursionLimit = 32 }
                    .DeserializeObject(new UTF8Encoding(false, true).GetString(bytes)) as Dictionary<string, object>;
                object raw, id, custom;
                var game = root != null && root.TryGetValue("gameConfig", out raw) ? raw as Dictionary<string, object> : null;
                // The lobby also reports a queue ID for custom contexts. An explicit
                // custom (or undecodable) flag cannot prove ordinary matchmaking.
                if (game == null || game.TryGetValue("isCustom", out custom) && (!(custom is bool) || (bool)custom))
                    return 0;
                int queue;
                return game.TryGetValue("queueId", out id) &&
                    LeagueQueueStatusService.TryReadQueueId(id, out queue) && queue > 0 ? queue : 0;
            }
            catch (ArgumentException) { return 0; }
            catch (InvalidOperationException) { return 0; }
        }
    }

    // Owned by the canonical Gameflow worker; no independent timer or in-game request.
    internal sealed class LeagueQueueHistoryObserver
    {
        private readonly ILeagueClientApi _client;
        private readonly ILeagueClientAssetSessionSource _sessions;
        private readonly LeagueQueueHistory _history;
        private readonly Func<DateTime> _utcNow;
        private LeagueClientSession _owner;
        private int _queue, _resolvedQueue;
        private bool _suppressResumedSearch, _completionEvidenceInterrupted, _queueFromLobby;
        private int _lobbyReadAttempts;
        private double _elapsed;
        private DateTime _observed;

        internal LeagueQueueHistoryObserver(ILeagueClientApi client, LeagueQueueHistory history, Func<DateTime> utcNow = null)
        {
            _client = client;
            _sessions = client as ILeagueClientAssetSessionSource;
            _history = history;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        private LeagueQueueHistory History => _history ?? LeagueQueueHistory.Shared;
        internal LeagueClientSession Owner => _sessions?.AssetSession;

        internal async Task ObserveAsync(LeagueDashboardPhaseState state, LeagueClientSession before, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var owner = Owner;
            if (!LeagueEncounterReplayService.SessionMatches(before, owner))
            {
                Observe(null, null, null);
                return;
            }
            var now = state?.UpdatedAtUtc ?? _utcNow();
            TransitionOwner(owner, now);
            LeagueQueueStatus status = null;
            var verifyFoundMode = false;
            var queueFromLobby = false;
            if (state != null && state.Connected && state.Phase == "Matchmaking" &&
                LeagueQueueHistory.Platform(owner) != null && !_suppressResumedSearch)
            {
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    deadline.CancelAfter(TimeSpan.FromMilliseconds(900));
                    try
                    {
                        var bytes = await _client.TryGetBytesAsync(LeagueQueueStatusService.SearchPath, deadline.Token).ConfigureAwait(false);
                        token.ThrowIfCancellationRequested();
                        // Search time is evidence at the response boundary, not the earlier Gameflow tick.
                        now = _utcNow();
                        if (!LeagueEncounterReplayService.SessionMatches(owner, Owner))
                        {
                            Observe(null, null, null);
                            return;
                        }
                        if (!deadline.IsCancellationRequested) status = LeagueQueueStatusService.ParseSearch(bytes, now);
                        if (UsableSearch(status) && !status.ReportedLowPriority && !status.LowPriorityMalformed)
                        {
                            if (ImplausibleAdvance(status, now))
                            {
                                Finish(now, false);
                                ResetIdentity();
                                status = null;
                            }
                        }
                        if (UsableSearch(status) && !status.ReportedLowPriority && !status.LowPriorityMalformed)
                        {
                            // Refresh cached lobby identity across a break before deciding whether this is a separate wait.
                            if (Discontinuous(status, now)) ResetIdentity();
                            verifyFoundMode = status.SearchState == "Found" && status.QueueId == 0;
                            if (status.QueueId > 0) _resolvedQueue = status.QueueId;
                            else if (!deadline.IsCancellationRequested &&
                                (verifyFoundMode || (_resolvedQueue == 0 && _lobbyReadAttempts < 2)))
                            {
                                _lobbyReadAttempts++;
                                var lobby = await _client.TryGetBytesAsync(LeagueMatchmakingAutomationController.LobbyPath, deadline.Token).ConfigureAwait(false);
                                token.ThrowIfCancellationRequested();
                                if (!LeagueEncounterReplayService.SessionMatches(owner, Owner))
                                {
                                    Observe(null, null, null);
                                    return;
                                }
                                if (!deadline.IsCancellationRequested) _resolvedQueue = LeagueQueueHistory.ParseLobbyQueue(lobby);
                            }
                            if (!deadline.IsCancellationRequested && status.QueueId == 0)
                            {
                                status.QueueId = _resolvedQueue;
                                queueFromLobby = status.QueueId > 0;
                            }
                        }
                        if (deadline.IsCancellationRequested) status = null;
                    }
                    catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); status = null; }
                    catch (Exception) { token.ThrowIfCancellationRequested(); status = null; }
                }
            }
            else if (state?.Connected == true && state.Phase == "ReadyCheck" && _queue > 0 &&
                !_completionEvidenceInterrupted && _queueFromLobby && now >= _observed &&
                (now - _observed).TotalSeconds <= 8)
            {
                if (!await VerifyReadyLobbyAsync(owner, _queue, token).ConfigureAwait(false))
                    MarkUnavailable();
            }
            token.ThrowIfCancellationRequested();
            if (!LeagueEncounterReplayService.SessionMatches(owner, Owner))
            {
                Observe(null, null, null);
                return;
            }
            if (verifyFoundMode && (status == null || status.QueueId <= 0 || (_queue > 0 && status.QueueId != _queue)))
            {
                // Found proves completion, not the queue identity. ReadyCheck must not turn the old
                // cached lobby into a verified match when the fresh queue is unavailable or disagrees.
                Finish(now, false);
                ResetIdentity();
                _suppressResumedSearch = true;
                return;
            }
            Observe(state, owner, status, queueFromLobby);
        }

        private async Task<bool> VerifyReadyLobbyAsync(LeagueClientSession owner, int queue, CancellationToken token)
        {
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromMilliseconds(900));
                try
                {
                    var lobby = await _client.TryGetBytesAsync(LeagueMatchmakingAutomationController.LobbyPath, deadline.Token)
                        .ConfigureAwait(false);
                    return !deadline.IsCancellationRequested && LeagueEncounterReplayService.SessionMatches(owner, Owner) &&
                        LeagueQueueHistory.ParseLobbyQueue(lobby) == queue;
                }
                catch (Exception) { token.ThrowIfCancellationRequested(); return false; }
            }
        }

        private static bool UsableSearch(LeagueQueueStatus status)
        {
            return status?.Available == true && !status.QueueIdMalformed && status.ElapsedKnown &&
                LeagueQueueHistory.ValidDuration(status.SecondsInQueue) &&
                ((status.InQueue && status.SearchState == "Searching") || status.SearchState == "Found");
        }

        private bool ImplausibleAdvance(LeagueQueueStatus status, DateTime now)
        {
            var gap = (now - _observed).TotalSeconds;
            return _queue != 0 && (status.QueueId == 0 || status.QueueId == _queue) &&
                gap >= 0 && gap <= 8 && status.SecondsInQueue - _elapsed > gap + 2;
        }

        private bool Discontinuous(LeagueQueueStatus status, DateTime now)
        {
            return _queue != 0 && (HasSearchBoundary(status) || now < _observed || (now - _observed).TotalSeconds > 8);
        }

        private bool HasSearchBoundary(LeagueQueueStatus status)
        {
            return (status.QueueId > 0 && _queue != status.QueueId) || status.SecondsInQueue + 1 < _elapsed;
        }

        private void ResetIdentity()
        {
            _resolvedQueue = 0;
            _lobbyReadAttempts = 0;
        }

        private void TransitionOwner(LeagueClientSession owner, DateTime now)
        {
            if (LeagueEncounterReplayService.SessionMatches(_owner, owner)) return;
            Finish(now, false);
            _suppressResumedSearch = false;
            ResetIdentity();
            _owner = owner;
        }

        internal void Observe(LeagueDashboardPhaseState state, LeagueClientSession owner, LeagueQueueStatus status,
            bool queueFromLobby = false)
        {
            var now = status?.ObservedAtUtc ?? state?.UpdatedAtUtc ?? _utcNow();
            if (owner == null)
            {
                MarkUnavailable();
                return;
            }
            TransitionOwner(owner, now);
            var phase = state?.Connected == true ? state.Phase : null;
            if (phase != "Matchmaking" && phase != "ReadyCheck" && !IsConfirmedExit(phase))
            {
                MarkUnavailable();
                return;
            }
            if (phase == "ReadyCheck")
            {
                Finish(now, !_completionEvidenceInterrupted);
                _suppressResumedSearch = true;
                return;
            }
            if (phase != "Matchmaking")
            {
                Finish(now, false);
                _suppressResumedSearch = false;
                ResetIdentity();
                return;
            }
            if (_suppressResumedSearch || LeagueQueueHistory.Platform(owner) == null) return;
            if (status?.ReportedLowPriority == true || status?.LowPriorityMalformed == true)
            {
                // Late penalty evidence invalidates this ordinary-search candidate, even as a censored sample.
                ClearPending();
                ResetIdentity();
                _suppressResumedSearch = true;
                return;
            }
            if (!UsableSearch(status) || status.QueueId <= 0)
            {
                // An explicit unexpected search state is not evidence of an uninterrupted wait.
                if (status?.Available == true && (status.QueueIdMalformed ||
                    (status.SearchState != "Searching" && status.SearchState != "Found")))
                {
                    Finish(now, false);
                    ResetIdentity();
                }
                else MarkUnavailable();
                return;
            }
            if (ImplausibleAdvance(status, now))
            {
                Finish(now, false);
                ResetIdentity();
                return;
            }
            if (_queue == status.QueueId && status.SearchState == "Searching" &&
                status.SecondsInQueue <= _elapsed && !HasSearchBoundary(status) && now >= _observed)
            {
                // Repeated or slightly backward timers do not refresh the last advancing observation.
                // A prolonged stall makes ReadyCheck-only completion unverified.
                if ((now - _observed).TotalSeconds > 8) MarkUnavailable();
                return;
            }
            if (Discontinuous(status, now))
            {
                if (HasSearchBoundary(status)) Finish(now, false);
                else ClearPending(); // A timing gap alone does not prove two waits. Keep only the fresh observation.
            }
            _queue = status.QueueId;
            _queueFromLobby = queueFromLobby;
            _elapsed = status.SecondsInQueue;
            _observed = now;
            _completionEvidenceInterrupted = false;
            // The original matchmaking UI explicitly recognizes Found as match-found.
            if (status.SearchState == "Found")
            {
                Finish(now, true);
                _suppressResumedSearch = true;
            }
        }

        private static bool IsConfirmedExit(string phase)
        {
            switch (phase)
            {
                case "None": case "Lobby": case "ChampSelect": case "GameStart":
                case "InProgress": case "Reconnect": case "WaitingForStats":
                case "PreEndOfGame": case "EndOfGame": case "TerminatedInError":
                    return true;
                default:
                    return false;
            }
        }

        private void MarkUnavailable()
        {
            // Unknown phase/owner evidence cannot rearm a found or penalized search.
            // A pending observation may recover only from a fresh continuous sample.
            if (_queue != 0 && !_completionEvidenceInterrupted)
            {
                _completionEvidenceInterrupted = true;
                ResetIdentity();
            }
        }

        private void Finish(DateTime now, bool completed)
        {
            if (_queue == 0) return;
            var gap = (now - _observed).TotalSeconds;
            History.Record(LeagueQueueHistory.Platform(_owner), _queue, _observed, _elapsed,
                gap, completed && gap >= 0 && gap <= 8);
            ClearPending();
        }

        private void ClearPending()
        {
            _queue = 0;
            _queueFromLobby = false;
            _elapsed = 0;
            _completionEvidenceInterrupted = false;
        }

        internal static void ValidateForSmokeTest()
        {
            var directory = Path.Combine(Path.GetTempPath(), "ggman-queue-history-" + Guid.NewGuid().ToString("N"));
            var path = Path.Combine(directory, "history.txt");
            try
            {
                var now = new DateTime(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc);
                ValidateDurationBoundary(Path.Combine(directory, "duration-boundary.txt"), now);
                ValidateClockRollback(Path.Combine(directory, "clock-rollback.txt"), now);
                var history = new LeagueQueueHistory(path);
                var owner = new LeagueClientSession("fixture", 1, 12345, "fixture", "https", "fixture", "HN1");
                var observer = new LeagueQueueHistoryObserver(null, history);
                Func<string, DateTime, LeagueDashboardPhaseState> phase = (name, time) =>
                    new LeagueDashboardPhaseState { Connected = true, Phase = name, UpdatedAtUtc = time };
                Func<int, double, LeagueQueueStatus> sample = (queue, elapsed) => new LeagueQueueStatus
                    { Available = true, InQueue = true, SearchState = "Searching", ElapsedKnown = true, QueueId = queue, SecondsInQueue = elapsed };
                for (var index = 0; index < 5; index++)
                {
                    var start = now.AddMinutes(index);
                    observer.Observe(phase("Matchmaking", start), owner, sample(450, 30 + index));
                    observer.Observe(phase("ReadyCheck", start.AddSeconds(3)), owner, null);
                    observer.Observe(phase("ReadyCheck", start.AddSeconds(4)), owner, null);
                    observer.Observe(phase("Matchmaking", start.AddSeconds(5)), owner, sample(450, 36));
                    observer.Observe(phase("Lobby", start.AddSeconds(6)), owner, null);
                }
                observer.Observe(phase("Matchmaking", now.AddMinutes(6)), owner, sample(450, 60));
                observer.Observe(phase("Lobby", now.AddMinutes(6).AddSeconds(2)), owner, null);
                var stats = new LeagueQueueHistory(path).Summarize("HN1", 450, now.AddHours(1), 99);
                if (stats == null || !stats.HasRange || stats.Completed != 5 || stats.Interrupted != 1 ||
                    stats.MedianLow != 32 || stats.MedianHigh != 35 || !stats.Exceeded)
                    throw new InvalidOperationException("Queue history interval, persistence, duplicate or censoring contract failed.");
                if (history.Summarize("HN2", 450, now, null).Completed != 0 ||
                    history.Summarize("HN1", 420, now, null).Completed != 0 ||
                    history.Summarize("HN1", 450, now.AddDays(14), null).Completed != 0)
                    throw new InvalidOperationException("Queue history mixed region, mode or expired samples.");
                if (LeagueQueueHistory.ParseLobbyQueue(Encoding.UTF8.GetBytes("{\"gameConfig\":{\"queueId\":450}}")) != 450 ||
                    LeagueQueueHistory.ParseLobbyQueue(Encoding.UTF8.GetBytes("{\"gameConfig\":{\"queueId\":450.5}}")) != 0)
                    throw new InvalidOperationException("Queue history accepted invalid lobby mode identity.");
                ValidateEpisodeLoss(now, owner);
                ValidateObservationAsync(now, owner).GetAwaiter().GetResult();
                ValidateLateSearchAsync(now, owner).GetAwaiter().GetResult();
                ValidateCustomLobbyFallbackAsync(now, owner).GetAwaiter().GetResult();
                ValidateResponseTimeAsync(now, owner).GetAwaiter().GetResult();
                ValidateRemainingAsync(owner).GetAwaiter().GetResult();
                for (var index = 0; index < 60; index++) history.Record("HN1", 450, now, 15, 1, true);
                if (history.Summarize("HN1", 450, now, null).Completed != 48)
                    throw new InvalidOperationException("Queue history bucket exceeded its retention bound.");
                var malformed = LeagueQueueStatusService.ParseSearch(Encoding.UTF8.GetBytes(
                    "{\"isCurrentlyInQueue\":true,\"queueId\":450.5,\"timeInQueue\":12,\"searchState\":\"Searching\"}"));
                if (!malformed.QueueIdMalformed || malformed.QueueId != 0)
                    throw new InvalidOperationException("Malformed explicit queue identity permitted fallback.");
                foreach (var invalidId in new[] { "450.0", "4.5e2", "true", "2147483648" })
                {
                    var invalidSearch = LeagueQueueStatusService.ParseSearch(Encoding.UTF8.GetBytes(
                        "{\"isCurrentlyInQueue\":true,\"queueId\":" + invalidId + ",\"timeInQueue\":12,\"searchState\":\"Searching\"}"));
                    if (!invalidSearch.Available || !invalidSearch.QueueIdMalformed || invalidSearch.QueueId != 0 ||
                        LeagueQueueHistory.ParseLobbyQueue(Encoding.UTF8.GetBytes(
                            "{\"gameConfig\":{\"queueId\":" + invalidId + "}}")) != 0)
                        throw new InvalidOperationException("A non-integral or invalid queue token gained a queue identity.");
                }
                if (LeagueQueueHistory.ParseLobbyQueue(Encoding.UTF8.GetBytes("{\"gameConfig\":{\"queueId\":\"450\"}}")) != 450)
                    throw new InvalidOperationException("The legacy integer-string queue identity was not preserved.");
                var penalty = LeagueQueueStatusService.ParseSearch(Encoding.UTF8.GetBytes(
                    "{\"isCurrentlyInQueue\":true,\"lowPriorityData\":{\"penaltyTime\":10,\"penaltyTimeRemaining\":0}}"));
                if (!penalty.ReportedLowPriority)
                    throw new InvalidOperationException("Completed low-priority delay was treated as an ordinary search.");
                var malformedPenalty = LeagueQueueStatusService.ParseSearch(Encoding.UTF8.GetBytes(
                    "{\"searchState\":\"Searching\",\"lowPriorityData\":{\"penaltyTimeRemaining\":\"NaN\"}}"));
                if (!malformedPenalty.Available || !malformedPenalty.LowPriorityMalformed)
                    throw new InvalidOperationException("Malformed penalty was presented as ordinary wait evidence.");

                var reasonOnlyPenalty = LeagueQueueStatusService.ParseSearch(Encoding.UTF8.GetBytes(
                    "{\"searchState\":\"Searching\",\"timeInQueue\":12,\"queueId\":450,\"lowPriorityData\":{\"reason\":\"QUEUE_DELAY\"}}"));
                if (!reasonOnlyPenalty.Available || !reasonOnlyPenalty.ReportedLowPriority || reasonOnlyPenalty.PenaltyRemainingKnown)
                    throw new InvalidOperationException("Source queue-delay reason was treated as an ordinary wait.");
                var delayedHistory = new LeagueQueueHistory(null);
                var delayedObserver = new LeagueQueueHistoryObserver(null, delayedHistory);
                delayedObserver.Observe(phase("Matchmaking", now), owner, reasonOnlyPenalty);
                delayedObserver.Observe(phase("Matchmaking", now.AddSeconds(3)), owner, sample(450, 15));
                delayedObserver.Observe(phase("ReadyCheck", now.AddSeconds(4)), owner, null);
                if (delayedHistory.Summarize("HN1", 450, now, null).Completed != 0)
                    throw new InvalidOperationException("Queue delay leaked into ordinary wait history.");
                var malformedReason = LeagueQueueStatusService.ParseSearch(Encoding.UTF8.GetBytes(
                    "{\"searchState\":\"Searching\",\"timeInQueue\":12,\"queueId\":450,\"lowPriorityData\":{\"reason\":42}}"));
                if (!malformedReason.Available || !malformedReason.LowPriorityMalformed)
                    throw new InvalidOperationException("Malformed penalty reason was treated as ordinary queue evidence.");
                foreach (var latePenalty in new[] { reasonOnlyPenalty, malformedPenalty, malformedReason })
                {
                    delayedObserver.Observe(phase("Lobby", now.AddSeconds(5)), owner, null);
                    delayedObserver.Observe(phase("Matchmaking", now.AddSeconds(10)), owner, sample(450, 10));
                    delayedObserver.Observe(phase("Matchmaking", now.AddSeconds(12)), owner, latePenalty);
                    delayedObserver.Observe(phase("Matchmaking", now.AddSeconds(14)), owner, sample(450, 14));
                    delayedObserver.Observe(phase("ReadyCheck", now.AddSeconds(15)), owner, null);
                }
                var excluded = delayedHistory.Summarize("HN1", 450, now, null);
                if (excluded.Completed != 0 || excluded.Interrupted != 0)
                    throw new InvalidOperationException("Late or malformed penalty polluted ordinary completed or interrupted history.");
                delayedObserver.Observe(phase("Lobby", now.AddSeconds(16)), owner, null);
                delayedObserver.Observe(phase("Matchmaking", now.AddSeconds(20)), owner, sample(450, 10));
                delayedObserver.Observe(phase("ReadyCheck", now.AddSeconds(21)), owner, null);
                if (delayedHistory.Summarize("HN1", 450, now, null).Completed != 1)
                    throw new InvalidOperationException("Penalty suppression did not retire at the next independent search.");

                var isolated = new LeagueQueueHistory(null);
                var observer2 = new LeagueQueueHistoryObserver(null, isolated);
                observer2.Observe(phase("Matchmaking", now), owner, sample(450, 10));
                var jumped = sample(450, 100);
                jumped.SearchState = "Found";
                observer2.Observe(phase("Matchmaking", now.AddSeconds(3)), owner, jumped);
                observer2.Observe(phase("ReadyCheck", now.AddSeconds(4)), owner, null);
                if (isolated.Summarize("HN1", 450, now, null).Completed != 0 ||
                    isolated.Summarize("HN1", 450, now, null).Interrupted != 1)
                    throw new InvalidOperationException("Implausible duration jump was accepted as a completed search.");

                var interrupted = new LeagueQueueHistory(null);
                var observer3 = new LeagueQueueHistoryObserver(null, interrupted);
                observer3.Observe(phase("Matchmaking", now), owner, sample(450, 10));
                observer3.Observe(phase("Matchmaking", now.AddSeconds(2)), owner, LeagueQueueStatus.Unavailable);
                observer3.Observe(phase("ReadyCheck", now.AddSeconds(3)), owner, null);
                var uncertain = interrupted.Summarize("HN1", 450, now, null);
                if (uncertain.Completed != 0 || uncertain.Interrupted != 1)
                    throw new InvalidOperationException("ReadyCheck confirmed a search across an unavailable observation.");
                observer3.Observe(phase("Lobby", now.AddSeconds(4)), owner, null);
                observer3.Observe(phase("Matchmaking", now.AddSeconds(10)), owner, sample(450, 10));
                observer3.Observe(phase("Matchmaking", now.AddSeconds(12)), owner, LeagueQueueStatus.Unavailable);
                observer3.Observe(phase("Matchmaking", now.AddSeconds(14)), owner, sample(450, 14));
                observer3.Observe(phase("ReadyCheck", now.AddSeconds(15)), owner, null);
                var recovered = interrupted.Summarize("HN1", 450, now, null);
                if (recovered.Completed != 1 || recovered.Interrupted != 1)
                    throw new InvalidOperationException("A fresh continuous observation did not recover the queue episode.");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }
        private static void ValidateClockRollback(string path, DateTime now)
        {
            var history = new LeagueQueueHistory(path);
            history.Record("HN1", 450, now, 21, 1, true);
            var earlier = now.AddDays(-1);
            if (history.Summarize("HN1", 450, earlier, null).Completed != 0)
                throw new InvalidOperationException("An observation after the current day was used in queue history.");
            history.Record("HN1", 450, earlier, 31, 1, true);
            var restored = new LeagueQueueHistory(path);
            if (restored.Summarize("HN1", 450, earlier, null).Completed != 1 ||
                restored.Summarize("HN1", 450, now, null).Completed != 2 ||
                restored.Summarize("HN1", 450, now.AddDays(14), null).Completed != 0 ||
                restored.Summarize("HN1", 450, now, null).Completed != 2)
                throw new InvalidOperationException("Clock corrections lost bounded queue history or bypassed its visibility window.");

            // Capacity is a bound, not permission for a run of backdated samples to erase a later day.
            for (var i = 0; i < 48; i++) restored.Record("HN1", 450, now, 20, 0, true);
            for (var i = 0; i < 48; i++) restored.Record("HN1", 450, earlier, 110, 0, true);
            var full = new LeagueQueueHistory(path).Summarize("HN1", 450, now, null);
            if (full.Completed != 48 || full.MedianLow != 20 || full.MedianHigh != 20)
                throw new InvalidOperationException("Backdated samples displaced newer queue observations at the bucket limit.");

            var global = new LeagueQueueHistory(null);
            for (var queue = 1; queue <= 6; queue++)
                for (var i = 0; i < 40; i++) global.Record("HN1", queue, now, 20, 0, true);
            for (var i = 0; i < 48; i++) global.Record("HN1", 450, earlier, 110, 0, true);
            if (global.Summarize("HN1", 1, now, null).Completed != 40 ||
                global.Summarize("HN1", 450, earlier, null).Completed != 16)
                throw new InvalidOperationException("Backdated samples displaced newer observations at the global limit.");
        }

        private static void ValidateDurationBoundary(string path, DateTime now)
        {
            var history = new LeagueQueueHistory(path);
            history.Record("HN1", 450, now, 7199.5, 1, true);
            history.Record("HN1", 450, now, 7200, 0, true);
            history.Record("HN1", 450, now, 7200.1, 0, true);
            var restored = new LeagueQueueHistory(path).Summarize("HN1", 450, now, null);
            if (restored.Completed != 1 || restored.Interrupted != 1 || restored.HasRange)
                throw new InvalidOperationException("Queue duration boundary lost an observed wait or claimed unverified completion.");
        }

        private static void ValidateEpisodeLoss(DateTime now, LeagueClientSession owner)
        {
            var history = new LeagueQueueHistory(null);
            var observer = new LeagueQueueHistoryObserver(null, history);
            Func<string, int, LeagueDashboardPhaseState> phase = (name, sec) =>
                new LeagueDashboardPhaseState { Connected = true, Phase = name, UpdatedAtUtc = now.AddSeconds(sec) };
            Func<string, double, LeagueQueueStatus> search = (name, seconds) => new LeagueQueueStatus
            {
                Available = true, InQueue = name == "Searching", SearchState = name,
                QueueId = 450, ElapsedKnown = true, SecondsInQueue = seconds
            };

            observer.Observe(phase("Matchmaking", 0), owner, search("Found", 10));
            observer.Observe(null, null, null);
            observer.Observe(phase("Unknown", 1), owner, null);
            observer.Observe(phase("Matchmaking", 2), owner, search("Found", 10));
            observer.Observe(phase("ReadyCheck", 3), owner, null);
            var result = history.Summarize("HN1", 450, now, null);
            if (result.Completed != 1 || result.Interrupted != 0)
                throw new InvalidOperationException("Unavailable phase or owner duplicated a matched search.");

            observer.Observe(phase("Lobby", 4), owner, null);
            var penalized = search("Searching", 12);
            penalized.ReportedLowPriority = true;
            observer.Observe(phase("Matchmaking", 5), owner, penalized);
            observer.Observe(null, null, null);
            observer.Observe(phase("Matchmaking", 6), owner, search("Found", 13));
            observer.Observe(phase("ReadyCheck", 7), owner, null);
            result = history.Summarize("HN1", 450, now, null);
            if (result.Completed != 1 || result.Interrupted != 0)
                throw new InvalidOperationException("Unavailable owner rearmed a penalized search.");

            observer.Observe(phase("Lobby", 8), owner, null);
            observer.Observe(phase("Matchmaking", 9), owner, search("Searching", 10));
            observer.Observe(null, null, null);
            observer.Observe(phase("ReadyCheck", 11), owner, null);
            result = history.Summarize("HN1", 450, now, null);
            if (result.Completed != 1 || result.Interrupted != 1)
                throw new InvalidOperationException("ReadyCheck completed a wait across unavailable owner evidence.");

            observer.Observe(phase("Lobby", 12), owner, null);
            observer.Observe(phase("Matchmaking", 13), owner, search("Searching", 10));
            observer.Observe(phase("Unknown", 14), owner, null);
            observer.Observe(phase("Matchmaking", 15), owner, search("Searching", 12));
            observer.Observe(phase("ReadyCheck", 16), owner, null);
            result = history.Summarize("HN1", 450, now, null);
            if (result.Completed != 2 || result.Interrupted != 1)
                throw new InvalidOperationException("Fresh continuous evidence did not recover after unknown phase.");

            foreach (var intermediate in new[] { 10.0, 9.5 })
            {
                var frozenHistory = new LeagueQueueHistory(null);
                var frozenObserver = new LeagueQueueHistoryObserver(null, frozenHistory);
                frozenObserver.Observe(phase("Matchmaking", 20), owner, search("Searching", 10));
                frozenObserver.Observe(phase("Matchmaking", 24), owner, search("Searching", intermediate));
                frozenObserver.Observe(phase("Matchmaking", 29), owner, search("Searching", 10));
                frozenObserver.Observe(phase("ReadyCheck", 30), owner, null);
                var frozen = frozenHistory.Summarize("HN1", 450, now, null);
                if (frozen.Completed != 0 || frozen.Interrupted != 1)
                    throw new InvalidOperationException("A stuck or oscillating queue timer renewed an old completion observation.");
            }

            var replacement = new LeagueClientSession("fixture", 2, 12346, "fixture-b", "https", "fixture", "HN2");
            observer.Observe(null, null, null);
            observer.Observe(phase("Matchmaking", 17), replacement, search("Found", 15));
            if (history.Summarize("HN2", 450, now, null).Completed != 1)
                throw new InvalidOperationException("Confirmed replacement owner did not rearm observation.");
        }

        private static async Task ValidateRemainingAsync(LeagueClientSession owner)
        {
            var now = DateTime.UtcNow;
            var history = new LeagueQueueHistory(null);
            foreach (var seconds in new[] { 10, 20, 30, 40, 50, 60, 70, 80 })
                history.Record("HN1", 450, now, seconds, 2, true);
            history.Record("HN1", 450, now, 35, 2, true);
            history.Record("HN1", 450, now, 45, 0, false);
            history.Record("HN2", 450, now, 100, 2, true);
            history.Record("HN1", 420, now, 100, 2, true);
            var remaining = history.Summarize("HN1", 450, now, 35.5);
            if (!remaining.HasRemainingRange || remaining.RemainingCompleted != 5 || remaining.RemainingUncertain != 2 ||
                remaining.RemainingLow != 14 || remaining.RemainingHigh != 37)
                throw new InvalidOperationException("Conditional queue range mixed completed, interrupted, ambiguous or foreign samples.");
            var longWait = history.Summarize("HN1", 450, now, 75);
            if (!longWait.RemainingApplicable || longWait.HasRemainingRange || longWait.RemainingCompleted != 1 ||
                history.Summarize("HN1", 450, now, double.NaN).RemainingApplicable ||
                history.Summarize("HN1", 450, now, null).RemainingApplicable)
                throw new InvalidOperationException("Conditional queue range extrapolated beyond available evidence.");

            var api = new QueueFixture { Session = owner,
                Search = "{\"searchState\":\"Searching\",\"queueId\":450,\"timeInQueue\":35.5}" };
            var service = new LeagueInsightService(api, history);
            var snapshot = await service.ReadAsync("Matchmaking", CancellationToken.None).ConfigureAwait(false);
            var expected = LeagueQueueText.Format(UiTextKeys.LeagueQueueHistoryRemainingRange, 14, 37, 5, 2);
            if (snapshot.Queue?.HistorySummary == null || !snapshot.Queue.ObservedAtUtc.HasValue ||
                snapshot.Queue.ObservedAtUtc.Value < now || snapshot.Queue.ObservedAtUtc.Value > DateTime.UtcNow)
                throw new InvalidOperationException("Queue projection omitted conditional remaining history or observation timestamp.");
            var displayed = LeagueInsightPresentation.Project(snapshot, "Matchmaking")["queue"];
            var observed = LeagueQueueText.Format(UiTextKeys.LeagueQueueStatusObservedAt,
                snapshot.Queue.ObservedAtUtc.Value.ToLocalTime().ToString("MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            if (!displayed.Contains(expected) || !displayed.Contains(observed))
                throw new InvalidOperationException("Shared queue presentation lost the remaining reference or its snapshot time.");
            api.Search = "{\"searchState\":\"Found\",\"queueId\":450,\"timeInQueue\":35.5}";
            snapshot = await service.ReadAsync("ReadyCheck", CancellationToken.None).ConfigureAwait(false);
            if (snapshot.Queue?.HistorySummary == null || snapshot.Queue.HistorySummary.Contains(expected))
                throw new InvalidOperationException("Found queue still presented an active remaining estimate.");
            api.Search = "{\"searchState\":\"Searching\",\"queueId\":450,\"timeInQueue\":35.5,\"lowPriorityData\":{\"reason\":\"QUEUE_DELAY\"}}";
            snapshot = await service.ReadAsync("Matchmaking", CancellationToken.None).ConfigureAwait(false);
            if (snapshot.Queue?.HistorySummary != null)
                throw new InvalidOperationException("Low-priority search received ordinary queue history.");
            for (var index = 0; index < 4; index++) history.Record("HN1", 450, now, 12, 0, false);
            remaining = history.Summarize("HN1", 450, now, 35.5);
            if (remaining.HasRemainingRange || remaining.RemainingUncertain != 6)
                throw new InvalidOperationException("Conditional range ignored excessive unresolved observations.");
        }

        private static async Task ValidateResponseTimeAsync(DateTime now, LeagueClientSession owner)
        {
            var history = new LeagueQueueHistory(null);
            var api = new QueueFixture { Session = owner };
            var clock = now;
            var observer = new LeagueQueueHistoryObserver(api, history, () => clock);
            for (var index = 0; index < 5; index++)
            {
                var tick = now.AddMinutes(index);
                clock = tick.AddMilliseconds(800);
                await observer.ObserveAsync(new LeagueDashboardPhaseState
                {
                    Connected = true, Phase = "Matchmaking", UpdatedAtUtc = tick
                }, owner, CancellationToken.None).ConfigureAwait(false);
                observer.Observe(new LeagueDashboardPhaseState
                {
                    Connected = true, Phase = "ReadyCheck", UpdatedAtUtc = tick.AddMilliseconds(1100)
                }, owner, null);
                observer.Observe(new LeagueDashboardPhaseState
                {
                    Connected = true, Phase = "Lobby", UpdatedAtUtc = tick.AddSeconds(2)
                }, owner, null);
            }
            var result = history.Summarize("HN1", 450, now, null);
            if (!result.HasRange || result.Completed != 5 || result.MedianLow != 10 || result.MedianHigh != 11)
                throw new InvalidOperationException("Queue history interval used the earlier phase tick instead of search response time.");

            // A malformed UTF-8 payload is not a trustworthy observation, even when numeric fields survive decoding.
            var malformed = Encoding.UTF8.GetBytes("{\"searchState\":\"Searching\",\"queueId\":450,\"timeInQueue\":10,\"x\":\"?\"}");
            malformed[Array.IndexOf(malformed, (byte)'?')] = 0xff;
            if (LeagueQueueStatusService.ParseSearch(malformed).Available)
                throw new InvalidOperationException("Malformed UTF-8 search evidence was accepted.");
            var invalidLobby = Encoding.UTF8.GetBytes("{\"gameConfig\":{\"queueId\":450},\"x\":\"?\"}");
            invalidLobby[Array.IndexOf(invalidLobby, (byte)'?')] = 0xff;
            if (LeagueQueueHistory.ParseLobbyQueue(invalidLobby) != 0)
                throw new InvalidOperationException("Malformed UTF-8 lobby fallback was accepted.");
        }

        private sealed class QueueFixture : ILeagueClientApi, ILeagueClientAssetSessionSource
        {
            internal LeagueClientSession Session;
            internal int LobbyReads;
            internal int Mode = 450;
            internal string CustomFlag;
            internal string Search = "{\"isCurrentlyInQueue\":true,\"searchState\":\"Searching\",\"timeInQueue\":10}";
            internal Action OnSearch;
            public LeagueClientSession AssetSession => Session;
            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (path == LeagueMatchmakingAutomationController.LobbyPath)
                {
                    LobbyReads++;
                    return Task.FromResult(Encoding.UTF8.GetBytes("{\"gameConfig\":{\"queueId\":" + Mode +
                        (CustomFlag == null ? "" : ",\"isCustom\":" + CustomFlag) + "}}"));
                }
                OnSearch?.Invoke();
                return Task.FromResult(Encoding.UTF8.GetBytes(Search));
            }
        }

        private static async Task ValidateCustomLobbyFallbackAsync(DateTime now, LeagueClientSession owner)
        {
            foreach (var invalidFlag in new[] { "true", "\"false\"", "null" })
            {
                var history = new LeagueQueueHistory(null);
                var client = new QueueFixture { Session = owner, CustomFlag = "false" };
                var clock = now;
                var observer = new LeagueQueueHistoryObserver(client, history, () => clock);
                await observer.ObserveAsync(new LeagueDashboardPhaseState { Connected = true,
                    Phase = "Matchmaking", UpdatedAtUtc = clock }, owner, CancellationToken.None).ConfigureAwait(false);
                client.CustomFlag = invalidFlag;
                clock = now.AddSeconds(2);
                await observer.ObserveAsync(new LeagueDashboardPhaseState { Connected = true,
                    Phase = "ReadyCheck", UpdatedAtUtc = clock }, owner, CancellationToken.None).ConfigureAwait(false);
                var counts = history.Summarize("HN1", 450, now, null);
                if (client.LobbyReads != 2 || counts.Completed != 0 || counts.Interrupted != 1)
                    throw new InvalidOperationException("A custom or unverified same-ID lobby cannot confirm ordinary queue completion.");
            }
        }

        private static async Task ValidateLateSearchAsync(DateTime now, LeagueClientSession owner)
        {
            var history = new LeagueQueueHistory(null);
            var client = new QueueFixture { Session = owner };
            var clock = now;
            var observer = new LeagueQueueHistoryObserver(client, history, () => clock);
            async Task Observe(string phase, int seconds)
            {
                clock = now.AddSeconds(seconds);
                await observer.ObserveAsync(new LeagueDashboardPhaseState
                {
                    Connected = true, Phase = phase, UpdatedAtUtc = clock
                }, owner, CancellationToken.None).ConfigureAwait(false);
            }

            await Observe("Matchmaking", 0).ConfigureAwait(false);
            client.Search = "{\"searchState\":\"Found\",\"timeInQueue\":22}";
            await Observe("Matchmaking", 12).ConfigureAwait(false);
            await Observe("ReadyCheck", 13).ConfigureAwait(false);
            var counts = history.Summarize("HN1", 450, now, null);
            if (client.LobbyReads != 2 || counts.Completed != 1 || counts.Interrupted != 0)
                throw new InvalidOperationException("A delayed same-mode search observation was counted twice or reused stale mode identity.");

            await Observe("Lobby", 15).ConfigureAwait(false);
            client.Search = "{\"searchState\":\"Searching\",\"timeInQueue\":20}";
            await Observe("Matchmaking", 18).ConfigureAwait(false);
            client.Search = "{\"searchState\":\"Searching\",\"timeInQueue\":3}";
            await Observe("Matchmaking", 30).ConfigureAwait(false);
            await Observe("ReadyCheck", 32).ConfigureAwait(false);
            counts = history.Summarize("HN1", 450, now, null);
            if (client.LobbyReads != 5 || counts.Completed != 2 || counts.Interrupted != 1)
                throw new InvalidOperationException("A verified wait reset lost its separately interrupted search.");
        }

        private static async Task ValidateObservationAsync(DateTime now, LeagueClientSession first)
        {
            var history = new LeagueQueueHistory(null);
            var api = new QueueFixture { Session = first };
            var sampleTime = now;
            var observer = new LeagueQueueHistoryObserver(api, history, () => sampleTime);
            Func<string, int, LeagueDashboardPhaseState> phase = (name, sec) =>
            {
                sampleTime = now.AddSeconds(sec);
                return new LeagueDashboardPhaseState { Connected = true, Phase = name, UpdatedAtUtc = sampleTime };
            };
            await observer.ObserveAsync(phase("Matchmaking", 0), first, CancellationToken.None).ConfigureAwait(false);
            api.Search = "{\"isCurrentlyInQueue\":true,\"searchState\":\"Searching\",\"timeInQueue\":13}";
            await observer.ObserveAsync(phase("Matchmaking", 3), first, CancellationToken.None).ConfigureAwait(false);
            if (api.LobbyReads != 1) throw new InvalidOperationException("Queue fallback repeated for a stable search.");
            var second = new LeagueClientSession("fixture", 2, 12346, "fixture-b", "https", "fixture", "HN2");
            api.Session = second;
            api.Mode = 420;
            await observer.ObserveAsync(phase("Matchmaking", 6), second, CancellationToken.None).ConfigureAwait(false);
            api.Search = "{\"isCurrentlyInQueue\":false,\"searchState\":\"Found\",\"timeInQueue\":16}";
            await observer.ObserveAsync(phase("Matchmaking", 9), second, CancellationToken.None).ConfigureAwait(false);
            await observer.ObserveAsync(phase("ReadyCheck", 10), second, CancellationToken.None).ConfigureAwait(false);
            if (api.LobbyReads != 3 || history.Summarize("HN1", 450, now, null).Interrupted != 1 ||
                history.Summarize("HN2", 420, now, null).Completed != 1 ||
                history.Summarize("HN2", 450, now, null).Completed != 0)
                throw new InvalidOperationException("Queue history reused mode across sessions or duplicated Found/ReadyCheck.");
            await observer.ObserveAsync(phase("Lobby", 11), second, CancellationToken.None).ConfigureAwait(false);
            api.Search = "{\"isCurrentlyInQueue\":true,\"searchState\":\"Searching\",\"timeInQueue\":12}";
            api.OnSearch = () => api.Session = first;
            await observer.ObserveAsync(phase("Matchmaking", 12), second, CancellationToken.None).ConfigureAwait(false);
            api.OnSearch = null;
            await observer.ObserveAsync(phase("ReadyCheck", 15), first, CancellationToken.None).ConfigureAwait(false);
            if (history.Summarize("HN2", 420, now, null).Completed != 1 ||
                history.Summarize("HN1", 450, now, null).Completed != 0)
                throw new InvalidOperationException("Queue data published after the session changed during transport.");

            var changedModeHistory = new LeagueQueueHistory(null);
            var changedModeApi = new QueueFixture { Session = first };
            var changedModeObserver = new LeagueQueueHistoryObserver(changedModeApi, changedModeHistory, () => sampleTime);
            await changedModeObserver.ObserveAsync(phase("Matchmaking", 0), first, CancellationToken.None).ConfigureAwait(false);
            changedModeApi.Search = "{}";
            await changedModeObserver.ObserveAsync(phase("Matchmaking", 2), first, CancellationToken.None).ConfigureAwait(false);
            changedModeApi.Mode = 420;
            changedModeApi.Search = "{\"searchState\":\"Searching\",\"timeInQueue\":12}";
            await changedModeObserver.ObserveAsync(phase("Matchmaking", 4), first, CancellationToken.None).ConfigureAwait(false);
            await changedModeObserver.ObserveAsync(phase("ReadyCheck", 5), first, CancellationToken.None).ConfigureAwait(false);
            var previousMode = changedModeHistory.Summarize("HN1", 450, now, null);
            var nextMode = changedModeHistory.Summarize("HN1", 420, now, null);
            if (changedModeApi.LobbyReads != 3 || previousMode.Completed != 0 || previousMode.Interrupted != 1 ||
                nextMode.Completed != 1 || nextMode.Interrupted != 0)
                throw new InvalidOperationException("Queue fallback identity survived an unverified observation.");

            foreach (var modeAtFound in new[] { 0, 420 })
            {
                var unknownTerminalHistory = new LeagueQueueHistory(null);
                var terminalApi = new QueueFixture { Session = first };
                var terminalObserver = new LeagueQueueHistoryObserver(terminalApi, unknownTerminalHistory, () => sampleTime);
                await terminalObserver.ObserveAsync(phase("Matchmaking", 0), first, CancellationToken.None).ConfigureAwait(false);
                terminalApi.Mode = modeAtFound;
                terminalApi.Search = "{\"searchState\":\"Found\",\"timeInQueue\":13}";
                await terminalObserver.ObserveAsync(phase("Matchmaking", 3), first, CancellationToken.None).ConfigureAwait(false);
                await terminalObserver.ObserveAsync(phase("ReadyCheck", 4), first, CancellationToken.None).ConfigureAwait(false);
                var priorQueue = unknownTerminalHistory.Summarize("HN1", 450, now, null);
                if (terminalApi.LobbyReads != 2 || priorQueue.Completed != 0 || priorQueue.Interrupted != 1 ||
                    unknownTerminalHistory.Summarize("HN1", 420, now, null).Completed != 0)
                    throw new InvalidOperationException("Found without its own mode must not finalize an unverified or conflicting lobby queue.");

                var readyHistory = new LeagueQueueHistory(null);
                var readyApi = new QueueFixture { Session = first };
                var readyObserver = new LeagueQueueHistoryObserver(readyApi, readyHistory, () => sampleTime);
                await readyObserver.ObserveAsync(phase("Matchmaking", 0), first, CancellationToken.None).ConfigureAwait(false);
                readyApi.Mode = modeAtFound;
                await readyObserver.ObserveAsync(phase("ReadyCheck", 3), first, CancellationToken.None).ConfigureAwait(false);
                var readyQueue = readyHistory.Summarize("HN1", 450, now, null);
                if (readyApi.LobbyReads != 2 || readyQueue.Completed != 0 || readyQueue.Interrupted != 1)
                    throw new InvalidOperationException("ReadyCheck alone must not certify a stale lobby-derived queue.");
            }
        }

    }
}
