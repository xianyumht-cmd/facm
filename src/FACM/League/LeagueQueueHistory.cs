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
            _samples.RemoveAll(x => x.Day > day || day - x.Day >= Retention);
            foreach (var bucket in _samples.GroupBy(x => x.Platform + "|" + x.Queue).ToArray())
                foreach (var old in bucket.Reverse().Skip(BucketCapacity).ToArray()) _samples.Remove(old);
            if (_samples.Count > Capacity) _samples.RemoveRange(0, _samples.Count - Capacity);
        }

        internal void Record(string platform, int queue, DateTime now, double seconds, double gap, bool completed)
        {
            if (!ValidPlatform(platform) || queue <= 0 || !ValidDuration(seconds) || seconds < 1 ||
                (completed && (double.IsNaN(gap) || double.IsInfinity(gap) || gap < 0 || gap > 8))) return;
            var lower = (int)Math.Floor(seconds);
            var upper = completed ? (int)Math.Ceiling(seconds + gap) : lower;
            if (upper > MaximumSeconds) return;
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

        internal string Describe(string platform, int queue, DateTime now, double? elapsed)
        {
            if (!ValidPlatform(platform) || queue <= 0) return null;
            Sample[] rows;
            lock (_sync)
            {
                Prune(now);
                rows = _samples.Where(x => x.Platform == platform && x.Queue == queue).ToArray();
            }
            var completed = rows.Where(x => x.Completed).ToArray();
            var interrupted = rows.Length - completed.Length;
            var count = "近14天 " + completed.Length + " 次匹配 / " + interrupted + " 次中断";
            if (completed.Length < 5 || interrupted > completed.Length)
                return "本地排队样本不足（" + count + "）";
            // Observed interval bounds, not a calibrated confidence interval or remaining-time guarantee.
            var lower = completed.Select(x => x.Lower).OrderBy(x => x).ToArray();
            var upper = completed.Select(x => x.Upper).OrderBy(x => x).ToArray();
            var medianLow = Quantile(lower, 0.5);
            var medianHigh = Quantile(upper, 0.5);
            var shortWait = Quantile(lower, 0.25);
            var longWait = Quantile(upper, 0.75);
            var text = "本地历史中位 " + medianLow + (medianHigh == medianLow ? "" : "–" + medianHigh) +
                " 秒 · 常见 " + shortWait + "–" + longWait + " 秒（" + count + "，仅已匹配样本）";
            if (elapsed.HasValue && ValidDuration(elapsed.Value) && elapsed.Value > longWait)
                text += " · 本次已超过历史常见范围";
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
                    .DeserializeObject(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>;
                object raw, id;
                var game = root != null && root.TryGetValue("gameConfig", out raw) ? raw as Dictionary<string, object> : null;
                int queue;
                return game != null && game.TryGetValue("queueId", out id) &&
                    int.TryParse(Convert.ToString(id, CultureInfo.InvariantCulture), NumberStyles.None,
                        CultureInfo.InvariantCulture, out queue) && queue > 0 ? queue : 0;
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
        private LeagueClientSession _owner;
        private int _queue, _resolvedQueue;
        private bool _lobbyReadAttempted, _suppressResumedSearch;
        private double _elapsed;
        private DateTime _observed;

        internal LeagueQueueHistoryObserver(ILeagueClientApi client, LeagueQueueHistory history)
        {
            _client = client;
            _sessions = client as ILeagueClientAssetSessionSource;
            _history = history;
        }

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
            LeagueQueueStatus status = null;
            if (state != null && state.Connected && state.Phase == "Matchmaking" &&
                LeagueQueueHistory.Platform(owner) != null && !_suppressResumedSearch)
            {
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    deadline.CancelAfter(TimeSpan.FromMilliseconds(900));
                    try
                    {
                        var bytes = await _client.TryGetBytesAsync(LeagueQueueStatusService.SearchPath, deadline.Token).ConfigureAwait(false);
                        if (!deadline.IsCancellationRequested) status = LeagueQueueStatusService.ParseSearch(bytes);
                        if (status?.Available == true && status.InQueue && status.QueueId == 0 &&
                            !_lobbyReadAttempted && !deadline.IsCancellationRequested)
                        {
                            _lobbyReadAttempted = true;
                            var lobby = await _client.TryGetBytesAsync(LeagueMatchmakingAutomationController.LobbyPath, deadline.Token).ConfigureAwait(false);
                            if (!deadline.IsCancellationRequested) _resolvedQueue = LeagueQueueHistory.ParseLobbyQueue(lobby);
                        }
                        if (status?.Available == true && status.QueueId == 0) status.QueueId = _resolvedQueue;
                    }
                    catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); status = null; }
                    catch (Exception) { token.ThrowIfCancellationRequested(); status = null; }
                }
            }
            token.ThrowIfCancellationRequested();
            if (!LeagueEncounterReplayService.SessionMatches(owner, Owner))
            {
                Observe(null, null, null);
                return;
            }
            Observe(state, owner, status);
        }

        internal void Observe(LeagueDashboardPhaseState state, LeagueClientSession owner, LeagueQueueStatus status)
        {
            var now = state?.UpdatedAtUtc ?? DateTime.UtcNow;
            if (!LeagueEncounterReplayService.SessionMatches(_owner, owner))
            {
                Finish(now, false);
                _suppressResumedSearch = false;
                _resolvedQueue = 0;
                _lobbyReadAttempted = false;
                _owner = owner;
            }
            var phase = state?.Connected == true ? state.Phase : null;
            if (phase == "ReadyCheck")
            {
                Finish(now, true);
                _suppressResumedSearch = true;
                return;
            }
            if (phase != "Matchmaking")
            {
                Finish(now, false);
                _suppressResumedSearch = false;
                _resolvedQueue = 0;
                _lobbyReadAttempted = false;
                return;
            }
            if (_suppressResumedSearch || LeagueQueueHistory.Platform(owner) == null) return;
            if (status?.Available != true || !status.InQueue || !status.ElapsedKnown ||
                status.QueueId <= 0 || !LeagueQueueHistory.ValidDuration(status.SecondsInQueue)) return;
            if (status.PenaltySecondsRemaining > 0)
            {
                Finish(now, false);
                _suppressResumedSearch = true;
                return;
            }
            if (_queue != 0 && (_queue != status.QueueId || status.SecondsInQueue + 1 < _elapsed ||
                now < _observed || (now - _observed).TotalSeconds > 8))
                Finish(now, false);
            _queue = status.QueueId;
            _elapsed = status.SecondsInQueue;
            _observed = now;
        }

        private void Finish(DateTime now, bool completed)
        {
            if (_queue == 0) return;
            var gap = (now - _observed).TotalSeconds;
            _history.Record(LeagueQueueHistory.Platform(_owner), _queue, _observed, _elapsed,
                gap, completed && gap >= 0 && gap <= 8);
            _queue = 0;
            _elapsed = 0;
        }

        internal static void ValidateForSmokeTest()
        {
            var directory = Path.Combine(Path.GetTempPath(), "ggman-queue-history-" + Guid.NewGuid().ToString("N"));
            var path = Path.Combine(directory, "history.txt");
            try
            {
                var now = new DateTime(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc);
                var history = new LeagueQueueHistory(path);
                var owner = new LeagueClientSession("fixture", 1, 12345, "fixture", "https", "fixture", "HN1");
                var observer = new LeagueQueueHistoryObserver(null, history);
                Func<string, DateTime, LeagueDashboardPhaseState> phase = (name, time) =>
                    new LeagueDashboardPhaseState { Connected = true, Phase = name, UpdatedAtUtc = time };
                Func<int, double, LeagueQueueStatus> sample = (queue, elapsed) => new LeagueQueueStatus
                    { Available = true, InQueue = true, ElapsedKnown = true, QueueId = queue, SecondsInQueue = elapsed };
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
                var text = new LeagueQueueHistory(path).Describe("HN1", 450, now.AddHours(1), 99);
                if (text == null || !text.Contains("5 次匹配 / 1 次中断") ||
                    !text.Contains("32–35") || !text.Contains("超过历史常见范围"))
                    throw new InvalidOperationException("Queue history interval, persistence, duplicate or censoring contract failed.");
                if (!history.Describe("HN2", 450, now, null).Contains("0 次匹配") ||
                    !history.Describe("HN1", 420, now, null).Contains("0 次匹配") ||
                    !history.Describe("HN1", 450, now.AddDays(14), null).Contains("0 次匹配"))
                    throw new InvalidOperationException("Queue history mixed region, mode or expired samples.");
                if (LeagueQueueHistory.ParseLobbyQueue(Encoding.UTF8.GetBytes("{\"gameConfig\":{\"queueId\":450}}")) != 450 ||
                    LeagueQueueHistory.ParseLobbyQueue(Encoding.UTF8.GetBytes("{\"gameConfig\":{\"queueId\":450.5}}")) != 0)
                    throw new InvalidOperationException("Queue history accepted invalid lobby mode identity.");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }
    }
}
