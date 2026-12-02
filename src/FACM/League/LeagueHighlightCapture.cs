using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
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
        internal sealed class State
        {
            internal string Status;
            internal int Saved, Skipped;
            internal bool Running;
        }

        private readonly object _sync = new object();
        private readonly Func<bool> _inGame;
        private readonly Func<CancellationToken, Task<LeagueHighlightMatch>> _readMatch;
        private readonly Func<CancellationToken, Task<byte[]>> _readEvents;
        private readonly LeagueHighlightStore _store = new LeagueHighlightStore();
        private CancellationTokenSource _run;
        private bool _disposed;
        private string _status = "off";
        private int _saved, _skipped;

        internal LeagueHighlightCapture(Func<bool> inGame, Func<CancellationToken, Task<LeagueHighlightMatch>> readMatch,
            Func<CancellationToken, Task<byte[]>> readEvents)
        {
            _inGame = inGame; _readMatch = readMatch; _readEvents = readEvents;
        }

        internal State Current { get { lock (_sync) return new State { Status = _status, Saved = _saved, Skipped = _skipped, Running = _run != null }; } }

        internal void Arm(LeagueHighlightOptions options)
        {
            lock (_sync)
            {
                if (_disposed || _run != null || !LeagueHighlightEvents.Valid(options)) return;
                if (!_inGame()) { _status = "unavailable"; return; }
                var source = new CancellationTokenSource();
                _run = source; _status = "starting"; _saved = _skipped = 0;
                _ = Task.Run(() => RunAsync(options, source));
            }
        }

        internal void Stop()
        {
            lock (_sync)
            {
                if (_run == null) return;
                _status = "stopping";
                _run.Cancel();
            }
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
                lock (_sync) { if (!token.IsCancellationRequested) _status = "armed"; }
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
                        if (since.Elapsed <= TimeSpan.FromSeconds(4))
                            await CaptureAsync(window, match, trigger.Id, options, token).ConfigureAwait(false);
                        else Increment(false);
                        // Do not take late shots for events that happened while frames were being encoded.
                        events.SkipBacklog();
                    }
                    else if (trigger != null) Increment(false);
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
                lock (_sync)
                {
                    _status = token.IsCancellationRequested ? "off" : ending;
                    _run = null;
                    source.Dispose();
                }
            }
        }

        private async Task CaptureAsync(LeagueHighlightWindow window, LeagueHighlightMatch match, int eventId,
            LeagueHighlightOptions options, CancellationToken token)
        {
            var picture = (options & LeagueHighlightOptions.Picture) != 0;
            var clip = (options & LeagueHighlightOptions.Clip) != 0;
            string pendingPicture = null, pendingClip = null;
            try
            {
                token.ThrowIfCancellationRequested();
                using (var frame = window.ReadFrame(clip ? 960 : 1920, clip ? 540 : 1080))
                {
                    if (frame == null || !_inGame()) { Increment(false); return; }
                    var elapsed = Stopwatch.StartNew();
                    if (picture)
                    {
                        pendingPicture = _store.Begin();
                        if (pendingPicture != null)
                            using (var output = OpenPending(pendingPicture)) frame.Save(output, ImageFormat.Png);
                    }
                    if (clip)
                    {
                        pendingClip = _store.Begin();
                        if (pendingClip != null)
                        {
                            bool complete;
                            using (var output = OpenPending(pendingClip))
                                complete = await WriteClipAsync(window, frame, output, elapsed, token).ConfigureAwait(false);
                            if (!complete) { DeletePending(pendingClip); pendingClip = null; }
                        }
                    }
                }
                if (!window.Current() || !match.Matches(await _readMatch(token).ConfigureAwait(false)) || !window.Current())
                { Increment(false); return; }
                lock (_sync)
                {
                    if (!_inGame()) return;
                    if (picture) Increment(pendingPicture != null && _store.Commit(pendingPicture, match.Game, eventId, ".png", token));
                    if (clip) Increment(pendingClip != null && _store.Commit(pendingClip, match.Game, eventId, ".avi", token));
                }
            }
            catch (IOException) { Increment(false); }
            catch (UnauthorizedAccessException) { Increment(false); }
            catch (System.Runtime.InteropServices.ExternalException) { Increment(false); }
            finally { DeletePending(pendingPicture); DeletePending(pendingClip); }
        }

        private static FileStream OpenPending(string path) => new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);

        private static void DeletePending(string path)
        {
            if (path == null) return;
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private async Task<bool> WriteClipAsync(LeagueHighlightWindow window, Bitmap first, Stream output, Stopwatch elapsed, CancellationToken token)
        {
            const int fps = 6;
            using (var writer = new LeagueHighlightAviWriter(output, first.Width, first.Height, fps))
            {
                AddJpeg(writer, first);
                for (var i = 1; i < 18; i++)
                {
                    var delay = TimeSpan.FromSeconds((double)i / fps) - elapsed.Elapsed;
                    if (delay > TimeSpan.Zero) await Task.Delay(delay, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (!_inGame() || elapsed.Elapsed > TimeSpan.FromSeconds(4)) return false;
                    using (var next = window.ReadFrame(960, 540))
                    {
                        if (next == null || next.Size != first.Size) return false;
                        AddJpeg(writer, next);
                    }
                }
                if (elapsed.Elapsed > TimeSpan.FromSeconds(4)) return false;
                writer.Complete();
                return true;
            }
        }

        private static void AddJpeg(LeagueHighlightAviWriter writer, Bitmap frame)
        {
            using (var encoded = new MemoryStream())
            {
                frame.Save(encoded, ImageFormat.Jpeg);
                writer.AddFrame(encoded.ToArray());
            }
        }

        private void Increment(bool saved) { lock (_sync) { if (saved) _saved++; else _skipped++; } }

        public void Dispose()
        {
            lock (_sync) { _disposed = true; Stop(); }
        }
    }
}
