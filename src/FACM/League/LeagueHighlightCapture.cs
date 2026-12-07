using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueHighlightMatch
    {
        internal LeagueClientSession Session;
        internal long Game;
        internal string Account;

        internal bool Matches(LeagueHighlightMatch other) => other != null && Game == other.Game &&
            string.Equals(Account, other.Account, StringComparison.Ordinal) && LeagueEncounterReplayService.SessionMatches(Session, other.Session);
    }

    internal sealed class LeagueHighlightCapture : IDisposable
    {
        private const int ClipFramesPerSecond = 6, ClipFrameCount = 18;
        private static readonly TimeSpan ClipFrameTolerance = TimeSpan.FromMilliseconds(350);
        internal sealed class State
        {
            internal string Status, LastSkipTextKey, LastResourceSummary;
            internal int SavedPictures, SavedClips, Skipped;
            internal int Saved => SavedPictures + SavedClips;
            internal bool Running;
        }

        private readonly object _sync = new object();
        private readonly Func<bool> _inGame;
        private readonly Func<CancellationToken, Task<LeagueHighlightMatch>> _readMatch;
        private readonly Func<CancellationToken, Task<byte[]>> _readEvents;
        private readonly LeagueHighlightStore _store = new LeagueHighlightStore();
        private CancellationTokenSource _run;
        private Task _stopSignal;
        private bool _disposed;
        private string _status = "off", _lastSkipTextKey, _lastResourceSummary;
        private int _savedPictures, _savedClips, _skipped;
        internal event Action StateChanged;

        internal LeagueHighlightCapture(Func<bool> inGame, Func<CancellationToken, Task<LeagueHighlightMatch>> readMatch,
            Func<CancellationToken, Task<byte[]>> readEvents)
        {
            _inGame = inGame; _readMatch = readMatch; _readEvents = readEvents;
        }

        internal State Current { get { lock (_sync) return new State { Status = _status, SavedPictures = _savedPictures,
            SavedClips = _savedClips, Skipped = _skipped, LastSkipTextKey = _lastSkipTextKey, LastResourceSummary = _lastResourceSummary, Running = _run != null }; } }

        internal void Arm(LeagueHighlightOptions options)
        {
            lock (_sync)
            {
                if (_disposed || _run != null || !LeagueHighlightEvents.Valid(options)) return;
                if (!_inGame()) _status = "unavailable";
                else
                {
                    var source = new CancellationTokenSource();
                    _run = source; _status = "starting"; _savedPictures = _savedClips = _skipped = 0;
                    _lastSkipTextKey = _lastResourceSummary = null;
                    _ = Task.Run(() => RunAsync(options, source));
                }
            }
            NotifyStateChanged();
        }

        internal void Stop()
        {
            lock (_sync)
            {
                if (_run == null || _status == "stopping") return;
                _status = "stopping";
                var source = _run;
                // A cancellation continuation can close a native process and pipes.
                _stopSignal = Task.Run(() => source.Cancel());
            }
            NotifyStateChanged();
        }

        internal void OpenDirectory()
        {
            try
            {
                var path = _store.PrepareDirectory();
                if (path != null) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
            }
            catch (Exception error) { AppLog.Info("Highlight directory unavailable: " + error.GetType().Name); }
        }

        private async Task RunAsync(LeagueHighlightOptions options, CancellationTokenSource source)
        {
            var token = source.Token;
            var ending = "off";
            try
            {
                token.ThrowIfCancellationRequested();
                var match = await _readMatch(token).ConfigureAwait(false);
                var window = LeagueHighlightWindow.FindUnique();
                if (match == null || window == null) { ending = "unavailable"; return; }
                lock (_sync) { if (_status != "stopping" && !token.IsCancellationRequested) _status = "armed"; }
                NotifyStateChanged();
                var events = new LeagueHighlightEvents();
                var since = Stopwatch.StartNew();
                var unavailable = 0;
                while (_inGame() && window.Exists())
                {
                    token.ThrowIfCancellationRequested();
                    var data = await _readEvents(token).ConfigureAwait(false);
                    if (since.Elapsed > TimeSpan.FromSeconds(5)) events.SkipBacklog();
                    since.Restart();
                    var observation = events.Observe(data, options, out var trigger);
                    if (observation == LeagueHighlightObservation.Ended) break;
                    if (observation == LeagueHighlightObservation.FeedChanged) { ending = "unavailable"; break; }
                    unavailable = observation == LeagueHighlightObservation.Live ? 0 : unavailable + 1;
                    if (unavailable >= 4) { ending = "unavailable"; break; }
                    if (trigger != null && window.Current())
                    {
                        if (!match.Matches(await _readMatch(token).ConfigureAwait(false))) { ending = "unavailable"; break; }
                        if (CaptureStartTimely(since.Elapsed))
                            await CaptureAsync(window, match, trigger.Id, options, since, token).ConfigureAwait(false);
                        else SkipCapture(UiTextKeys.LeagueHighlightSkipLate);
                        // Do not take late shots for events that happened while frames were being encoded.
                        events.SkipBacklog();
                    }
                    else if (trigger != null) SkipCapture(UiTextKeys.LeagueHighlightSkipWindow);
                    await Task.Delay(TimeSpan.FromSeconds(2), token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error)
            {
                ending = "unavailable";
                AppLog.Info("League highlights stopped: " + error.GetType().Name);
            }
            finally
            {
                Task stopping;
                lock (_sync)
                {
                    _status = _status == "stopping" || token.IsCancellationRequested ? "off" : ending;
                    _run = null;
                    stopping = _stopSignal;
                    _stopSignal = null;
                }
                NotifyStateChanged();
                try { if (stopping != null) await stopping.ConfigureAwait(false); }
                finally { source.Dispose(); }
            }
        }

        private async Task CaptureAsync(LeagueHighlightWindow window, LeagueHighlightMatch match, int eventId,
            LeagueHighlightOptions options, Stopwatch eventAge, CancellationToken token)
        {
            var picture = (options & LeagueHighlightOptions.Picture) != 0;
            var clip = (options & LeagueHighlightOptions.Clip) != 0;
            string pendingPicture = null, pendingClip = null;
            var work = Stopwatch.StartNew();
            long? cpuMs = null, peakBytes = null;
            try
            {
                token.ThrowIfCancellationRequested();
                using (var worker = await LeagueHighlightWorker.StartAsync(window, token).ConfigureAwait(false))
                {
                    try
                    {
                        var request = !clip ? LeagueHighlightFrameRequest.Picture : picture ? LeagueHighlightFrameRequest.Both : LeagueHighlightFrameRequest.Clip;
                        if (!CaptureStartTimely(eventAge.Elapsed)) { SkipCapture(UiTextKeys.LeagueHighlightSkipLate); return; }
                        var frame = worker == null ? null : await worker.ReadFrameAsync(request, token).ConfigureAwait(false);
                        if (!CaptureStartTimely(eventAge.Elapsed)) { SkipCapture(UiTextKeys.LeagueHighlightSkipLate); return; }
                        if (!_inGame()) { SkipCapture(UiTextKeys.LeagueHighlightSkipWindow); return; }
                        if (frame == null) { SkipCapture(UiTextKeys.LeagueHighlightSkipFrame); return; }
                        var elapsed = Stopwatch.StartNew();
                        if (clip && frame.Jpeg != null)
                            pendingClip = await StageMediaAsync(_store,
                                output => WriteClipAsync(worker, frame, output, elapsed, token), token).ConfigureAwait(false);
                        if (picture && frame.Png != null)
                            pendingPicture = await StageMediaAsync(_store, output =>
                            {
                                output.Write(frame.Png, 0, frame.Png.Length);
                                return Task.FromResult(true);
                            }, token).ConfigureAwait(false);
                    }
                    finally
                    {
                        if (worker != null) (cpuMs, peakBytes) = worker.ReadResourceSample();
                    }
                }
                if (!window.Current() || !match.Matches(await _readMatch(token).ConfigureAwait(false)) || !window.Current())
                { SkipCapture(UiTextKeys.LeagueHighlightSkipWindow); return; }
                bool PublishInForeground(Action move) => PublishFile(move, window.Current);
                if (picture) CommitAndCount(_store, pendingPicture, match.Game, eventId, true, token, PublishInForeground);
                if (clip) CommitAndCount(_store, pendingClip, match.Game, eventId, false, token, PublishInForeground);
            }
            catch (IOException) { SkipCapture(UiTextKeys.LeagueHighlightSkipMedia); }
            catch (UnauthorizedAccessException) { SkipCapture(UiTextKeys.LeagueHighlightSkipMedia); }
            finally
            {
                _store.Abandon(pendingPicture);
                _store.Abandon(pendingClip);
                lock (_sync) _lastResourceSummary = DescribeResourceSample(work.ElapsedMilliseconds, cpuMs, peakBytes);
                NotifyStateChanged();
            }
        }

        internal static string DescribeResourceSample(long elapsedMs, long? cpuMs, long? peakBytes)
        {
            var culture = System.Globalization.CultureInfo.CurrentCulture;
            return string.Format(culture, UiTextRuntime.Text(UiTextKeys.LeagueHighlightResourceSample), elapsedMs,
                cpuMs.HasValue && cpuMs.Value >= 0 ? cpuMs.Value.ToString(culture) + " ms" : "未知",
                peakBytes.HasValue && peakBytes.Value > 0 ? (peakBytes.Value / 1048576d).ToString("0.0", culture) + " MiB" : "未知");
        }

        internal bool CommitAndCount(LeagueHighlightStore store, string pending, long game, int eventId,
            bool picture, CancellationToken token, Func<Action, bool> publish = null)
        {
            var scopeRejected = false;
            bool ObservePublication(Action move)
            {
                var allowed = publish(move);
                scopeRejected = !allowed;
                return allowed;
            }
            var saved = TryCommitMedia(store, pending, game, eventId, picture ? ".png" : ".avi", token,
                publish == null ? null : new Func<Action, bool>(ObservePublication));
            if (!saved) SkipCapture(scopeRejected ? UiTextKeys.LeagueHighlightSkipWindow : UiTextKeys.LeagueHighlightSkipMedia);
            else
            {
                lock (_sync) { if (picture) _savedPictures++; else _savedClips++; }
                NotifyStateChanged();
            }
            return saved;
        }

        internal static bool TryCommitMedia(LeagueHighlightStore store, string pending, long game, int eventId,
            string extension, CancellationToken token, Func<Action, bool> publish = null)
        {
            token.ThrowIfCancellationRequested();
            if (pending == null) return false;
            // One failed final move must not discard the already staged sibling format.
            try { return store.Commit(pending, game, eventId, extension, token, publish); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        internal static async Task<string> StageMediaAsync(LeagueHighlightStore store, Func<Stream, Task<bool>> write,
            CancellationToken token)
        {
            string temporary = null;
            var staged = false;
            try
            {
                token.ThrowIfCancellationRequested();
                temporary = store.Begin();
                if (temporary == null) return null;
                bool complete;
                using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    complete = await write(output).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                staged = complete;
                return staged ? temporary : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            finally { if (!staged) store.Abandon(temporary); }
        }

        private bool PublishFile(Action move, Func<bool> ownsForeground)
        {
            lock (_sync)
            {
                if (_status == "stopping" || _disposed || !_inGame()) return false;
                return PublishIfForeground(move, ownsForeground);
            }
        }

        // Storage admission can take time; verify window scope at the final move of each format.
        internal static bool PublishIfForeground(Action move, Func<bool> ownsForeground)
        {
            if (!ownsForeground()) return false;
            move();
            return true;
        }

        private async Task<bool> WriteClipAsync(LeagueHighlightWorker worker, LeagueHighlightFrame first, Stream output, Stopwatch elapsed, CancellationToken token)
        {
            using (var writer = new LeagueHighlightAviWriter(output, first.Width, first.Height, ClipFramesPerSecond))
            {
                writer.AddFrame(first.Jpeg);
                for (var i = 1; i < ClipFrameCount; i++)
                {
                    var delay = ClipFrameDue(i) - elapsed.Elapsed;
                    if (delay > TimeSpan.Zero) await Task.Delay(delay, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (!_inGame() || !ClipFrameTimely(i, elapsed.Elapsed)) return false;
                    var next = await worker.ReadFrameAsync(LeagueHighlightFrameRequest.Clip, token).ConfigureAwait(false);
                    if (next == null || next.Width != first.Width || next.Height != first.Height ||
                        !ClipFrameTimely(i, elapsed.Elapsed)) return false;
                    writer.AddFrame(next.Jpeg);
                }
                if (elapsed.Elapsed > TimeSpan.FromSeconds(4)) return false;
                writer.Complete();
                return true;
            }
        }

        private static TimeSpan ClipFrameDue(int index) => TimeSpan.FromSeconds((double)index / ClipFramesPerSecond);

        // AVI playback has a fixed cadence. Do not turn a blocked capture into a burst
        // of later frames that will play as if they were collected at regular intervals.
        internal static bool CaptureStartTimely(TimeSpan elapsed) =>
            elapsed >= TimeSpan.Zero && elapsed <= TimeSpan.FromSeconds(4);

        internal static bool ClipFrameTimely(int index, TimeSpan elapsed) =>
            index > 0 && index < ClipFrameCount && elapsed >= TimeSpan.Zero &&
            elapsed <= ClipFrameDue(index) + ClipFrameTolerance;

        private void SkipCapture(string textKey)
        {
            lock (_sync) { _skipped++; _lastSkipTextKey = textKey; }
            NotifyStateChanged();
        }

        private void NotifyStateChanged()
        {
            var listeners = StateChanged;
            if (listeners == null) return;
            foreach (Action listener in listeners.GetInvocationList())
            {
                try { listener(); }
                catch (Exception error) { AppLog.Info("Highlight state observer skipped: " + error.GetType().Name); }
            }
        }

        public void Dispose()
        {
            lock (_sync) _disposed = true;
            Stop();
        }
    }
}
