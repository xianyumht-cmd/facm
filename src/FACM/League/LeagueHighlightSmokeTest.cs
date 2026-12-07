using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace FACM.League
{
    internal static class LeagueHighlightSmokeTest
    {
        private const LeagueHighlightOptions Enabled = LeagueHighlightOptions.FirstBlood | LeagueHighlightOptions.Ace |
            LeagueHighlightOptions.Objective | LeagueHighlightOptions.Picture | LeagueHighlightOptions.Clip;

        internal static void Validate()
        {
            var sampled = LeagueHighlightCapture.DescribeResourceSample(3100, 0, 2 * 1048576L);
            var unavailable = LeagueHighlightCapture.DescribeResourceSample(50, null, null);
            Require(sampled.Contains("3100 ms") && sampled.Contains("CPU 时间 0 ms") &&
                sampled.Contains("MiB") && unavailable.Contains("CPU 时间 未知") && unavailable.Contains("峰值工作集 未知"),
                "Capture telemetry must distinguish real zero CPU time from unavailable helper measurements.");
            Require(LeagueHighlightEvents.Valid(Enabled) && !LeagueHighlightEvents.Valid((LeagueHighlightOptions)64) &&
                LeagueHighlightEvents.Valid(LeagueHighlightOptions.Multikill | LeagueHighlightOptions.Picture) &&
                !LeagueHighlightEvents.Valid(LeagueHighlightOptions.Multikill) &&
                !LeagueHighlightEvents.Valid(LeagueHighlightOptions.Clip) && !LeagueHighlightEvents.Valid(LeagueHighlightOptions.FirstBlood),
                "Highlight consent requires a supported event and media format.");
            var feed = new LeagueHighlightEvents();
            const string start = "{\"EventID\":0,\"EventTime\":0.25,\"EventName\":\"GameStart\"}";
            const string blood = "{\"EventID\":1,\"EventTime\":250.25,\"EventName\":\"FirstBlood\"}";
            const string baron = "{\"EventID\":2,\"EventTime\":1450.5,\"EventName\":\"BaronKill\"}";
            const string ace = "{\"EventID\":3,\"EventTime\":1452.5,\"EventName\":\"Ace\"}";
            const string end = "{\"EventID\":4,\"EventTime\":1453,\"EventName\":\"GameEnd\"}";
            Require(feed.Observe(Bytes(start, blood), Enabled, out var result) == LeagueHighlightObservation.Live && result == null,
                "An already observed first blood must be a baseline, even when enabled.");
            Require(feed.Observe(Bytes(start, blood, baron, ace), Enabled, out result) == LeagueHighlightObservation.Live && result?.Id == 3,
                "A batch of simultaneous highlights must yield one newest enabled trigger.");
            Require(feed.Observe(Bytes(start, blood, baron, ace), Enabled, out result) == LeagueHighlightObservation.Live && result == null,
                "Duplicate reads must never retrigger media capture.");
            Require(feed.Observe(Bytes(start, blood, baron, ace, end), Enabled, out result) == LeagueHighlightObservation.Ended && result == null,
                "Positive game end must stop capture before the postgame screen.");
            Require(feed.Observe(Bytes(start, blood.Replace("250.25", "252")), Enabled, out result) == LeagueHighlightObservation.FeedChanged,
                "Replaced endpoints must retire the armed event baseline.");
            feed = new LeagueHighlightEvents();
            Require(feed.Observe(Bytes(start, blood), Enabled, out _) == LeagueHighlightObservation.Live &&
                feed.Observe(Bytes(start.Replace("0.25", "0.50"), blood, baron), Enabled, out result) ==
                    LeagueHighlightObservation.FeedChanged && result == null,
                "An identical cursor must not authorize capture after the start of the timeline changes.");
            feed = new LeagueHighlightEvents();
            Require(feed.Observe(Bytes(start, blood, start.Replace("ID\":0", "ID\":2").Replace("0.25", "251")), Enabled, out result) ==
                    LeagueHighlightObservation.Unavailable && result == null,
                "A repeated game-start marker is an ambiguous capture timeline.");
            feed = new LeagueHighlightEvents();
            Require(feed.Observe(Bytes(start), Enabled, out _) == LeagueHighlightObservation.Live &&
                feed.Observe(new byte[] { 0xff, 0xfe }, Enabled, out _) == LeagueHighlightObservation.Unavailable &&
                feed.Observe(Bytes(start, blood), Enabled, out result) == LeagueHighlightObservation.Live && result == null,
                "Malformed bytes must not replay a missed trigger after recovery.");
            Require(feed.Observe(Bytes(start, blood, blood), Enabled, out _) == LeagueHighlightObservation.Unavailable &&
                feed.Observe(Bytes(blood), Enabled, out _) == LeagueHighlightObservation.Unavailable,
                "Event IDs must be unique and the stream must identify a game start.");
            feed = new LeagueHighlightEvents();
            feed.Observe(Bytes(start, blood), LeagueHighlightOptions.Ace | LeagueHighlightOptions.Clip, out _);
            Require(feed.Observe(Bytes(start, blood, baron), LeagueHighlightOptions.Ace | LeagueHighlightOptions.Clip, out result) == LeagueHighlightObservation.Live && result == null,
                "An unselected objective must never be captured.");
            var multikill = LeagueHighlightOptions.Multikill | LeagueHighlightOptions.Picture;
            const string two = "{\"EventID\":1,\"EventTime\":300,\"EventName\":\"Multikill\",\"KillStreak\":2}";
            const string invalid = "{\"EventID\":2,\"EventTime\":301,\"EventName\":\"Multikill\",\"KillStreak\":\"3\"}";
            const string three = "{\"EventID\":3,\"EventTime\":302,\"EventName\":\"Multikill\",\"KillStreak\":3}";
            feed = new LeagueHighlightEvents();
            feed.Observe(Bytes(start), multikill, out _);
            Require(feed.Observe(Bytes(start, two, invalid), multikill, out result) == LeagueHighlightObservation.Live && result == null &&
                feed.Observe(Bytes(start, two, invalid, three), multikill, out result) == LeagueHighlightObservation.Live && result?.Id == 3 &&
                feed.Observe(Bytes(start, two, invalid, three), multikill, out result) == LeagueHighlightObservation.Live && result == null,
                "Multikill capture requires an explicit supported numeric streak and cannot repeat on a cumulative read.");
            feed = new LeagueHighlightEvents();
            feed.Observe(Bytes(start), Enabled, out _);
            Require(feed.Observe(Bytes(start, two, invalid, three), Enabled, out result) == LeagueHighlightObservation.Live && result == null,
                "The opt-in multikill option must not change default capture triggers.");
            ValidateStoreAndAvi();
            Require(LeagueHighlightCapture.CaptureStartTimely(TimeSpan.FromSeconds(4)) &&
                !LeagueHighlightCapture.CaptureStartTimely(TimeSpan.FromMilliseconds(4001)) &&
                !LeagueHighlightCapture.CaptureStartTimely(TimeSpan.FromTicks(-1)),
                "Worker startup and first-frame readback must share the event's original capture window.");
            Require(LeagueHighlightCapture.ClipFrameTimely(6, TimeSpan.FromMilliseconds(1200)) &&
                LeagueHighlightCapture.ClipFrameTimely(6, TimeSpan.FromMilliseconds(1350)) &&
                !LeagueHighlightCapture.ClipFrameTimely(6, TimeSpan.FromMilliseconds(1351)) &&
                !LeagueHighlightCapture.ClipFrameTimely(6, TimeSpan.FromMilliseconds(2200)) &&
                !LeagueHighlightCapture.ClipFrameTimely(18, TimeSpan.FromSeconds(3)),
                "A stopped capture must not catch up by putting delayed frames into a regular-rate clip.");
            ValidateWorkerAsync().GetAwaiter().GetResult();
            ValidateCaptureLifecycleAsync().GetAwaiter().GetResult();
            ValidateIndependentMediaAsync().GetAwaiter().GetResult();
        }

        private static async Task ValidateIndependentMediaAsync()
        {
            var root = Path.Combine(Path.GetTempPath(), "ggman-highlight-media-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var directory = Path.Combine(root, "highlights");
            var store = new LeagueHighlightStore(directory);
            try
            {
                var failed = await LeagueHighlightCapture.StageMediaAsync(store, stream =>
                {
                    stream.WriteByte(1);
                    throw new IOException("Fixture clip write interruption.");
                }, CancellationToken.None).ConfigureAwait(false);
                Require(failed == null && Directory.GetFiles(directory).Length == 0,
                    "A failed clip stage must abandon partial bytes.");
                var picture = await LeagueHighlightCapture.StageMediaAsync(store, stream =>
                {
                    stream.WriteByte(2);
                    return Task.FromResult(true);
                }, CancellationToken.None).ConfigureAwait(false);
                try
                {
                    Require(picture != null && File.ReadAllBytes(picture).SequenceEqual(new byte[] { 2 }),
                        "A stage failure for one format must not prevent staging the other.");
                }
                finally { store.Abandon(picture); }
                var png = await LeagueHighlightCapture.StageMediaAsync(store, stream =>
                {
                    stream.WriteByte(4);
                    return Task.FromResult(true);
                }, CancellationToken.None).ConfigureAwait(false);
                var clip = await LeagueHighlightCapture.StageMediaAsync(store, stream =>
                {
                    stream.WriteByte(5);
                    return Task.FromResult(true);
                }, CancellationToken.None).ConfigureAwait(false);
                try
                {
                    using (var capture = new LeagueHighlightCapture(() => false, null, null))
                    {
                        Require(png != null && clip != null &&
                            !capture.CommitAndCount(store, png, 42, 1, true, CancellationToken.None,
                                _ => throw new IOException("Fixture final picture move failed.")) &&
                            capture.CommitAndCount(store, clip, 42, 1, false, CancellationToken.None) &&
                            Directory.GetFiles(directory, "*.png").Length == 0 &&
                            File.ReadAllBytes(Directory.GetFiles(directory, "*.avi").Single()).SequenceEqual(new byte[] { 5 }),
                            "An independent final move failure must not discard the other format.");
                        var counts = capture.Current;
                        Require(counts.SavedPictures == 0 && counts.SavedClips == 1 && counts.Skipped == 1 && counts.Saved == 1 &&
                            counts.LastSkipTextKey == FACM.Services.UiTextKeys.LeagueHighlightSkipMedia,
                            "Only a committed file may increment the success count for its own format.");
                    }
                }
                finally
                {
                    store.Abandon(png);
                    store.Abandon(clip);
                    foreach (var saved in Directory.GetFiles(directory, "*.avi")) File.Delete(saved);
                }

                png = await LeagueHighlightCapture.StageMediaAsync(store, stream =>
                {
                    stream.WriteByte(6);
                    return Task.FromResult(true);
                }, CancellationToken.None).ConfigureAwait(false);
                clip = await LeagueHighlightCapture.StageMediaAsync(store, stream =>
                {
                    stream.WriteByte(7);
                    return Task.FromResult(true);
                }, CancellationToken.None).ConfigureAwait(false);
                try
                {
                    var focus = true;
                    bool Publish(Action move) => LeagueHighlightCapture.PublishIfForeground(move, () => focus);
                    using (var capture = new LeagueHighlightCapture(() => false, null, null))
                    {
                        Require(capture.CommitAndCount(store, png, 42, 2, true, CancellationToken.None, Publish),
                            "The armed game window must allow the first format to be committed.");
                        focus = false;
                        Require(!capture.CommitAndCount(store, clip, 42, 2, false, CancellationToken.None, Publish) &&
                            File.ReadAllBytes(Directory.GetFiles(directory, "*.png").Single()).SequenceEqual(new byte[] { 6 }) &&
                            Directory.GetFiles(directory, "*.avi").Length == 0,
                            "A focus change between final saves must not publish the second format or discard the first.");
                        var counts = capture.Current;
                        Require(counts.SavedPictures == 1 && counts.SavedClips == 0 && counts.Skipped == 1 &&
                            counts.LastSkipTextKey == FACM.Services.UiTextKeys.LeagueHighlightSkipWindow,
                            "A final foreground rejection must not be reported as a disk or media encoding failure.");
                    }
                }
                finally
                {
                    store.Abandon(png);
                    store.Abandon(clip);
                    foreach (var saved in Directory.GetFiles(directory, "*.png")) File.Delete(saved);
                }

                using (var canceled = new CancellationTokenSource())
                {
                    try
                    {
                        await LeagueHighlightCapture.StageMediaAsync(store, stream =>
                        {
                            stream.WriteByte(3);
                            canceled.Cancel();
                            return Task.FromResult(true);
                        }, canceled.Token).ConfigureAwait(false);
                        throw new InvalidOperationException("A stop request was ignored during staging.");
                    }
                    catch (OperationCanceledException)
                    {
                        Require(Directory.GetFiles(directory).Length == 0, "Canceled media must not leave pending bytes.");
                    }
                }
            }
            finally { Directory.Delete(root, true); }
        }

        private static async Task ValidateCaptureLifecycleAsync()
        {
            var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var stopped = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var networkUsed = false;
            using (var capture = new LeagueHighlightCapture(() => true, async token =>
            {
                entered.TrySetResult(true);
                await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
                return null;
            }, _ => { networkUsed = true; return Task.FromResult(Array.Empty<byte>()); }))
            {
                capture.StateChanged += () => { if (capture.Current.Status == "off") stopped.TrySetResult(true); };
                capture.Arm(Enabled);
                Require(await Task.WhenAny(entered.Task, Task.Delay(3000)).ConfigureAwait(false) == entered.Task,
                    "Opt-in capture must resolve the match before reading events.");
                capture.Stop();
                Require(await Task.WhenAny(stopped.Task, Task.Delay(3000)).ConfigureAwait(false) == stopped.Task &&
                    !capture.Current.Running && !networkUsed,
                    "Stopping during authorization must publish the retired capture state independently of any roster read.");
            }
        }

        private static async Task ValidateWorkerAsync()
        {
            var png = new byte[] { 0x89, 0x50, 0x4e, 0x47, 13, 10, 26, 10 };
            var jpeg = new byte[] { 0xff, 0xd8, 0xff, 0xd9 };
            using (var stream = Packet(960, 540, png.Length, jpeg.Length, png, jpeg))
            {
                var frame = await LeagueHighlightWorker.ReadPacketAsync(stream, LeagueHighlightFrameRequest.Both).ConfigureAwait(false);
                Require(frame != null && frame.Width == 960 && frame.Height == 540 && frame.Png.SequenceEqual(png) && frame.Jpeg.SequenceEqual(jpeg),
                    "The frame worker must relay both encodings of the same sized capture.");
            }
            using (var stream = Packet(960, 540, png.Length, 0, png, Array.Empty<byte>()))
            {
                var frame = await LeagueHighlightWorker.ReadPacketAsync(stream, LeagueHighlightFrameRequest.Both).ConfigureAwait(false);
                Require(frame != null && frame.Png.SequenceEqual(png) && frame.Jpeg == null,
                    "A missing clip encoding must not discard the same-frame screenshot.");
            }
            using (var stream = Packet(960, 540, 0, jpeg.Length, Array.Empty<byte>(), jpeg))
            {
                var frame = await LeagueHighlightWorker.ReadPacketAsync(stream, LeagueHighlightFrameRequest.Both).ConfigureAwait(false);
                Require(frame != null && frame.Png == null && frame.Jpeg.SequenceEqual(jpeg),
                    "A missing screenshot encoding must not discard the clip's first frame.");
            }
            using (var stream = Packet(960, 540, 0, 0, Array.Empty<byte>(), Array.Empty<byte>()))
                Require(await LeagueHighlightWorker.ReadPacketAsync(stream, LeagueHighlightFrameRequest.Both).ConfigureAwait(false) == null,
                    "A packet without either requested encoding is not media.");
            using (var stream = Packet(960, 540, png.Length, jpeg.Length, png, Array.Empty<byte>()))
                Require(await LeagueHighlightWorker.ReadPacketAsync(stream, LeagueHighlightFrameRequest.Both).ConfigureAwait(false) == null,
                    "Truncated worker packets must not publish a partial capture.");
            using (var stream = Packet(960, 540, int.MaxValue, 0, Array.Empty<byte>(), Array.Empty<byte>()))
                Require(await LeagueHighlightWorker.ReadPacketAsync(stream, LeagueHighlightFrameRequest.Picture).ConfigureAwait(false) == null && stream.Position == 16,
                    "The worker packet length must be checked before allocating its payload.");
            using (var stream = Packet(1920, 1080, 0, jpeg.Length, Array.Empty<byte>(), jpeg))
                Require(await LeagueHighlightWorker.ReadPacketAsync(stream, LeagueHighlightFrameRequest.Clip).ConfigureAwait(false) == null,
                    "A picture-sized packet must not escape the smaller clip bounds.");

            var retired = 0;
            var unresponsive = new TaskCompletionSource<int>();
            var timeout = await LeagueHighlightWorker.AwaitDeadlineAsync(unresponsive.Task, 30, CancellationToken.None, () => retired++).ConfigureAwait(false);
            Require(timeout == 0 && retired == 1 && !unresponsive.Task.IsCompleted, "An unresponsive frame must retire its owner at the deadline.");
            using (var cancel = new CancellationTokenSource())
            {
                var pending = LeagueHighlightWorker.AwaitDeadlineAsync(unresponsive.Task, 30000, cancel.Token, () => retired++);
                cancel.Cancel();
                try { await pending.ConfigureAwait(false); throw new InvalidOperationException("The frame must be canceled."); }
                catch (OperationCanceledException) { }
            }
            Require(retired == 2 && await LeagueHighlightWorker.AwaitDeadlineAsync(Task.FromResult(7), 1000, CancellationToken.None,
                () => retired++).ConfigureAwait(false) == 7 && retired == 2, "Cancellation retires the worker while a completed frame keeps it alive.");

            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                Require(await LeagueHighlightWorker.VerifyTransportOnWindowsAsync().ConfigureAwait(false),
                    "The Windows executable must start an owned capture worker, relay one request and exit cleanly without a game.");
        }

        private static MemoryStream Packet(int width, int height, int pictureLength, int clipLength, byte[] picture, byte[] clip)
        {
            var data = new MemoryStream();
            using (var writer = new BinaryWriter(data, Encoding.ASCII, true))
            {
                writer.Write(width); writer.Write(height); writer.Write(pictureLength); writer.Write(clipLength);
                writer.Write(picture); writer.Write(clip);
            }
            data.Position = 0;
            return data;
        }

        private static byte[] Bytes(params string[] rows) => Encoding.UTF8.GetBytes("{\"Events\":[" + string.Join(",", rows) + "]}");

        private static void ValidateStoreAndAvi()
        {
            var directory = Path.Combine(Path.GetTempPath(), "ggman-capture-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LeagueHighlightStore(directory);
                var temporary = store.Begin();
                var expired = Path.Combine(directory, "capture-20000101000000000-3-0-11111111111111111111111111111111.png");
                var unrelated = Path.Combine(directory, "my-picture.png");
                File.WriteAllBytes(expired, new byte[] { 1 });
                File.WriteAllBytes(unrelated, new byte[] { 2 });
                byte[] file;
                // Structural fixture deliberately uses marker bytes. Playback is checked independently with real JPEGs.
                using (var output = new MemoryStream())
                {
                    using (var writer = new LeagueHighlightAviWriter(output, 640, 360, 6))
                    {
                        writer.AddFrame(new byte[] { 0xff, 0xd8, 0xff, 0xd9 });
                        writer.AddFrame(new byte[] { 0xff, 0xd8, 0, 0xff, 0xd9 });
                        writer.Complete();
                    }
                    file = output.ToArray();
                }
                var tags = Encoding.ASCII.GetString(file);
                Require(tags.StartsWith("RIFF", StringComparison.Ordinal) && tags.Contains("AVI ") && tags.Contains("MJPG") &&
                    tags.Contains("movi") && tags.Contains("idx1") && BitConverter.ToInt32(file, 4) == file.Length - 8,
                    "Single-stream AVI must finalize its RIFF sizes and frame index.");
                File.WriteAllBytes(temporary, file);
                using (var canceled = new CancellationTokenSource())
                {
                    canceled.Cancel();
                    try { store.Commit(temporary, 9007199254740993L, 3, ".avi", canceled.Token); throw new InvalidOperationException("Canceled media was committed."); }
                    catch (OperationCanceledException) { }
                }
                var attemptedInvalidPublication = false;
                bool InvalidPublisher(Action move)
                {
                    attemptedInvalidPublication = true;
                    move();
                    return true;
                }
                Require(!store.Commit(temporary, -42, 3, ".avi", CancellationToken.None, InvalidPublisher) &&
                    !store.Commit(temporary, 0, 3, ".avi", CancellationToken.None, InvalidPublisher) &&
                    !store.Commit(temporary, 42, -1, ".avi", CancellationToken.None, InvalidPublisher) &&
                    !attemptedInvalidPublication && File.Exists(temporary) && File.Exists(expired) &&
                    Directory.GetFiles(directory, "*.avi").Length == 0,
                    "Invalid provenance must not publish unretained media or remove old files.");
                Require(!store.Commit(temporary, 9007199254740993L, 3, ".avi", CancellationToken.None, _ => false) &&
                    File.Exists(temporary) && File.Exists(expired) && Directory.GetFiles(directory, "*.avi").Length == 0,
                    "An inactive capture must not publish or evict previously saved media.");
                Require(!LeagueHighlightCapture.TryCommitMedia(store, temporary, 9007199254740993L, 3, ".avi",
                        CancellationToken.None, _ => throw new IOException("Fixture denied the final move.")) &&
                    File.Exists(temporary) && File.Exists(expired),
                    "A failed final move must leave previously saved media intact.");
                Require(!store.Commit(temporary, 9007199254740993L, 3, ".avi", CancellationToken.None, move =>
                    {
                        File.AppendAllText(expired, "changed during publication");
                        move();
                        return true;
                    }) && File.Exists(expired) && File.Exists(unrelated) && Directory.GetFiles(directory, "*.avi").Length == 0,
                    "A changed retention plan must leave old media intact and withdraw only the just-published capture.");
                temporary = store.Begin();
                File.WriteAllBytes(temporary, file);
                Require(store.Commit(temporary, 9007199254740993L, 3, ".avi", CancellationToken.None) && !File.Exists(temporary) &&
                    !File.Exists(expired) && File.Exists(unrelated) && Directory.GetFiles(directory, "*.avi").Single().Contains("9007199254740993"),
                    "Capture retention must commit the exact match's file and exclude unrelated user files from cleanup.");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
