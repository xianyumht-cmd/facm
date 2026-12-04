using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FACM.League;
using FACM.Services;

namespace FACM.Mayhem
{
    internal static class MayhemImageCache
    {
        private const int MaximumImageBytes = CancelableHttpContentReader.DefaultImageLimitBytes;
        private const long MaximumPixels = 4096L * 4096L;
        private const int MemoryEntryLimit = 160;
        private const long MemoryByteLimit = 48L * 1024 * 1024;
        private const int DiskEntryLimit = 180;
        private const long DiskByteLimit = 256L * 1024 * 1024;
        private static readonly TimeSpan MemoryLifetime = TimeSpan.FromMinutes(10);
        private static readonly TimeSpan DiskLifetime = TimeSpan.FromHours(6);
        private static readonly MemoryCache Cache = new MemoryCache(MemoryEntryLimit, MemoryByteLimit, MemoryLifetime);
        private static readonly SemaphoreSlim DiskReadGate = new SemaphoreSlim(4, 4);
        private static readonly SemaphoreSlim DiskWriteGate = new SemaphoreSlim(1, 1);
        private static readonly SemaphoreSlim DecodeGate = new SemaphoreSlim(4, 4);
        private static readonly ReadFlightRegistry Flights = new ReadFlightRegistry();

        // Keep only validated compressed bytes. Reads and replacements are O(1);
        // eviction is true least-recently-used and accounts for replacement bytes.
        private sealed class MemoryCache
        {
            private sealed class Entry
            {
                internal string Key;
                internal byte[] Bytes;
                internal DateTime Time;
            }

            private readonly object _sync = new object();
            private readonly Dictionary<string, LinkedListNode<Entry>> _entries =
                new Dictionary<string, LinkedListNode<Entry>>(StringComparer.Ordinal);
            private readonly LinkedList<Entry> _recent = new LinkedList<Entry>();
            private readonly int _entryLimit;
            private readonly long _byteLimit;
            private readonly TimeSpan _lifetime;
            private long _bytes;

            internal MemoryCache(int entryLimit, long byteLimit, TimeSpan lifetime)
            {
                _entryLimit = entryLimit;
                _byteLimit = byteLimit;
                _lifetime = lifetime;
            }

            internal byte[] Read(string key, DateTime now)
            {
                lock (_sync)
                {
                    LinkedListNode<Entry> node;
                    if (!_entries.TryGetValue(key, out node)) return null;
                    var age = now - node.Value.Time;
                    if (age < TimeSpan.Zero || age >= _lifetime)
                    {
                        Remove(node);
                        return null;
                    }
                    node.Value.Time = now;
                    _recent.Remove(node);
                    _recent.AddFirst(node);
                    return node.Value.Bytes;
                }
            }

            internal void Store(string key, byte[] bytes, DateTime now)
            {
                if (bytes == null || bytes.LongLength > _byteLimit) return;
                lock (_sync)
                {
                    LinkedListNode<Entry> previous;
                    if (_entries.TryGetValue(key, out previous)) Remove(previous);
                    var node = _recent.AddFirst(new Entry { Key = key, Bytes = bytes, Time = now });
                    _entries.Add(key, node);
                    _bytes += bytes.LongLength;
                    while (_entries.Count > _entryLimit || _bytes > _byteLimit)
                        Remove(_recent.Last);
                }
            }

            internal void RemoveIfSame(string key, byte[] bytes)
            {
                lock (_sync)
                {
                    LinkedListNode<Entry> node;
                    if (_entries.TryGetValue(key, out node) && ReferenceEquals(node.Value.Bytes, bytes))
                        Remove(node);
                }
            }

            private void Remove(LinkedListNode<Entry> node)
            {
                _entries.Remove(node.Value.Key);
                _recent.Remove(node);
                _bytes -= node.Value.Bytes.LongLength;
            }
        }

        public static Task<Bitmap> GetAsync(
            string reference, ILeagueClientApi leagueClient, CancellationToken token)
        {
            return GetAsync(reference, leagueClient, token, token, false);
        }

        // Card images have a short optional visual budget separate from the
        // caller's cancellation. Already-decoded pixels remain useful when only
        // optional persistence exhausts that budget.
        internal static Task<Bitmap> GetAsync(string reference, ILeagueClientApi leagueClient,
            CancellationToken budgetToken, CancellationToken callerToken, bool opportunisticDisk)
        {
            if (string.IsNullOrWhiteSpace(reference)) return Task.FromResult<Bitmap>(null);
            return GetCoreAsync(reference, Cache, Flights,
                t => ReadDiskAsync(reference, t),
                t => RiotGameDataService.DownloadImageAsync(reference, leagueClient, t),
                (bytes, t) => WriteDiskAsync(reference, bytes, t, opportunisticDisk), budgetToken, callerToken);
        }

        private static async Task<Bitmap> GetCoreAsync(
            string reference, MemoryCache cache, ReadFlightRegistry flights,
            Func<CancellationToken, Task<byte[]>> diskRead,
            Func<CancellationToken, Task<byte[]>> download,
            Func<byte[], CancellationToken, Task> diskWrite, CancellationToken token, CancellationToken callerToken)
        {
            callerToken.ThrowIfCancellationRequested();
            token.ThrowIfCancellationRequested();
            var bitmap = await ReadMemoryAsync(reference, cache, token).ConfigureAwait(false);
            if (bitmap != null) return bitmap;

            // Serialize only cache misses for the same exact reference. Different
            // images retain independent work; each caller owns its decoded bitmap.
            using (await flights.EnterAsync(reference, token).ConfigureAwait(false))
            {
                bitmap = await ReadMemoryAsync(reference, cache, token).ConfigureAwait(false);
                if (bitmap != null) return bitmap;
                var bytes = await diskRead(token).ConfigureAwait(false);
                bitmap = await DecodeAsync(bytes, token).ConfigureAwait(false);
                if (bitmap != null)
                {
                    cache.Store(reference, bytes, DateTime.UtcNow);
                    return bitmap;
                }

                // A corrupt disk entry must not mask a currently available source.
                bytes = await download(token).ConfigureAwait(false);
                bitmap = await DecodeAsync(bytes, token).ConfigureAwait(false);
                if (bitmap == null) return null;
                try
                {
                    cache.Store(reference, bytes, DateTime.UtcNow);
                    try
                    {
                        await diskWrite(bytes, token).ConfigureAwait(false);
                        token.ThrowIfCancellationRequested();
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested && !callerToken.IsCancellationRequested)
                    {
                        // The visual deadline is soft only after a valid bitmap
                        // exists. Do not discard it due to best-effort disk IO.
                    }
                    callerToken.ThrowIfCancellationRequested();
                    return bitmap;
                }
                catch
                {
                    bitmap.Dispose();
                    throw;
                }
            }
        }

        private static async Task<Bitmap> ReadMemoryAsync(string reference, MemoryCache cache, CancellationToken token)
        {
            var bytes = cache.Read(reference, DateTime.UtcNow);
            var bitmap = await DecodeAsync(bytes, token).ConfigureAwait(false);
            if (bitmap == null && bytes != null) cache.RemoveIfSame(reference, bytes);
            return bitmap;
        }

        private static async Task<byte[]> ReadDiskAsync(string reference, CancellationToken token)
        {
            await DiskReadGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                return await Task.Run(() => TryReadDiskFile(GetDiskPath(reference, false), DateTime.UtcNow, token), token)
                    .ConfigureAwait(false);
            }
            finally { DiskReadGate.Release(); }
        }

        private static async Task WriteDiskAsync(string reference, byte[] bytes, CancellationToken token, bool opportunistic)
        {
            if (opportunistic)
            {
                // A short-lived card must not queue behind unrelated cache writes.
                // Validated bytes already reside in the bounded memory cache.
                if (!await DiskWriteGate.WaitAsync(0, token).ConfigureAwait(false)) return;
            }
            else await DiskWriteGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                await Task.Run(delegate
                {
                    token.ThrowIfCancellationRequested();
                    TryWriteDiskFile(GetDiskPath(reference, true), bytes, token);
                }, token).ConfigureAwait(false);
            }
            finally { DiskWriteGate.Release(); }
        }

        private static async Task<Bitmap> DecodeAsync(byte[] bytes, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!ValidLength(bytes)) return null;
            await DecodeGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                return await Task.Run(delegate
                {
                    token.ThrowIfCancellationRequested();
                    var image = Decode(bytes);
                    if (token.IsCancellationRequested)
                    {
                        if (image != null) image.Dispose();
                        token.ThrowIfCancellationRequested();
                    }
                    return image;
                }, token).ConfigureAwait(false);
            }
            finally { DecodeGate.Release(); }
        }

        private static bool ValidLength(byte[] bytes)
        {
            return bytes != null && bytes.Length >= 64 && bytes.Length <= MaximumImageBytes;
        }

        private static bool ValidDimensions(int width, int height)
        {
            return width > 0 && height > 0 && (long)width * height <= MaximumPixels;
        }

        private static Bitmap Decode(byte[] bytes)
        {
            if (!ValidLength(bytes)) return null;
            try
            {
                using (var stream = new MemoryStream(bytes, false))
                using (var original = Image.FromStream(stream, true, true))
                {
                    if (!ValidDimensions(original.Width, original.Height)) return null;
                    return new Bitmap(original);
                }
            }
            catch { return null; }
        }

        private static byte[] TryReadDiskFile(string path, DateTime now, CancellationToken token = default(CancellationToken))
        {
            try
            {
                token.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
                var age = now - File.GetLastWriteTimeUtc(path);
                if (age < TimeSpan.Zero || age > DiskLifetime) return null;
                // Check the opened file, not only a path-level size snapshot. Sharing
                // deletion permits an atomic replacement while a reader owns old bytes.
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                {
                    var length = stream.Length;
                    if (length < 64 || length > MaximumImageBytes) return null;
                    var bytes = new byte[(int)length];
                    var offset = 0;
                    while (offset < bytes.Length)
                    {
                        token.ThrowIfCancellationRequested();
                        var read = stream.Read(bytes, offset, Math.Min(81920, bytes.Length - offset));
                        if (read == 0) return null;
                        offset += read;
                    }
                    token.ThrowIfCancellationRequested();
                    return stream.ReadByte() == -1 ? bytes : null;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { return null; }
        }

        private static void TryWriteDiskFile(string path, byte[] bytes, CancellationToken token = default(CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(path) || !ValidLength(bytes)) return;
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                token.ThrowIfCancellationRequested();
                if (!OwnedFileRetention.IsPlainDirectory(Path.GetDirectoryName(path)) ||
                    (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)) return;
                if (!StorageCapacity.HasRoom(path, bytes.LongLength, StorageCapacity.OptionalReserveBytes)) return;
                var admission = TrimDiskCache(Path.GetDirectoryName(path), DateTime.UtcNow,
                    DiskEntryLimit - 1, DiskByteLimit - bytes.LongLength, token);
                if (admission.State != "complete") return;
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    for (var offset = 0; offset < bytes.Length;)
                    {
                        token.ThrowIfCancellationRequested();
                        var count = Math.Min(81920, bytes.Length - offset);
                        stream.Write(bytes, offset, count);
                        offset += count;
                    }
                }
                token.ThrowIfCancellationRequested();
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            catch (OperationCanceledException) { throw; }
            catch { }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch { }
            }
        }

        private static string GetDiskPath(string reference, bool createDirectory)
        {
            try
            {
                var directory = Path.Combine(RuntimePaths.CacheDirectory, "mayhem-images");
                if (createDirectory && !Directory.Exists(directory)) Directory.CreateDirectory(directory);
                if (!Directory.Exists(directory) && !createDirectory) return null;
                return Path.Combine(directory, Hash(reference) + ".img");
            }
            catch { return null; } // No fallback to another user's temporary directory.
        }

        private static string Hash(string value)
        {
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(value ?? string.Empty));
                var builder = new StringBuilder(bytes.Length * 2);
                foreach (var b in bytes) builder.Append(b.ToString("x2"));
                return builder.ToString();
            }
        }

        private static bool OwnedCacheName(string name)
        {
            return name.Length == 68 && name.EndsWith(".img", StringComparison.OrdinalIgnoreCase) &&
                name.Substring(0, 64).All(Uri.IsHexDigit);
        }

        private static StorageSweepResult TrimDiskCache(string directory, DateTime now, int entryLimit, long byteLimit,
            CancellationToken token = default(CancellationToken), bool preview = false, string expectedPlan = null)
        {
            return OwnedFileRetention.Sweep(directory, OwnedCacheName,
                file => now < file.LastWriteTimeUtc || now - file.LastWriteTimeUtc > DiskLifetime ||
                    file.Length < 64 || file.Length > MaximumImageBytes,
                file => false, entryLimit, byteLimit, preview, token, expectedPlan);
        }

        internal static StorageSweepResult MaintainDiskCache(CancellationToken token, bool preview = false, string expectedPlan = null)
        {
            if (!DiskWriteGate.Wait(0, token)) return new StorageSweepResult { State = "writer_busy" };
            try
            {
                var directory = Path.Combine(RuntimePaths.CacheDirectory, "mayhem-images");
                var now = DateTime.UtcNow;
                var result = TrimDiskCache(directory, now, DiskEntryLimit, DiskByteLimit, token, preview, expectedPlan);
                if (preview || expectedPlan != null) return result;
                var temporaryResult = OwnedFileRetention.Sweep(directory, name =>
                    name.Length == 105 && OwnedCacheName(name.Substring(0, 68)) &&
                    name[68] == '.' && name.Substring(69, 32).All(Uri.IsHexDigit) &&
                    name.EndsWith(".tmp", StringComparison.Ordinal),
                    file => now - file.LastWriteTimeUtc > TimeSpan.FromDays(1), file => false,
                    int.MaxValue, long.MaxValue, false, token);
                return result.Include(temporaryResult);
            }
            finally { DiskWriteGate.Release(); }
        }

        internal static void ValidateForSmokeTest()
        {
            var now = DateTime.UtcNow;
            var memory = new MemoryCache(3, 12, TimeSpan.FromMinutes(10));
            var a = new byte[4];
            var b = new byte[4];
            var c = new byte[4];
            memory.Store("a", a, now);
            memory.Store("b", b, now);
            memory.Store("c", c, now);
            Require(ReferenceEquals(memory.Read("a", now), a));
            memory.Store("d", new byte[4], now);
            Require(memory.Read("b", now) == null && ReferenceEquals(memory.Read("a", now), a));
            var replacement = new byte[8];
            memory.Store("a", replacement, now);
            memory.RemoveIfSame("a", a);
            Require(ReferenceEquals(memory.Read("a", now), replacement) && memory.Read("c", now) == null);
            memory.Store("too-large", new byte[13], now);
            Require(memory.Read("too-large", now) == null && memory.Read("A", now) == null);
            Require(memory.Read("a", now.AddMinutes(10)) == null);
            Require(!ValidDimensions(0, 10) && !ValidDimensions(int.MaxValue, int.MaxValue) &&
                ValidDimensions(4096, 4096) && !ValidDimensions(4097, 4096));

            var directory = Path.Combine(Path.GetTempPath(), "ggman-image-cache-fixture-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                byte[] png;
                using (var image = new Bitmap(16, 16))
                using (var output = new MemoryStream())
                {
                    image.Save(output, ImageFormat.Png);
                    png = output.ToArray();
                }
                using (var decoded = Decode(png))
                    Require(decoded != null && decoded.Width == 16 && decoded.Height == 16);
                Require(Decode(new byte[128]) == null);
                var path = Path.Combine(directory, Hash("one") + ".img");
                TryWriteDiskFile(path, png);
                var persisted = TryReadDiskFile(path, DateTime.UtcNow);
                Require(persisted != null && persisted.SequenceEqual(png));
                byte[] replacementPng;
                using (var image = new Bitmap(16, 16))
                using (var output = new MemoryStream())
                {
                    image.SetPixel(0, 0, Color.Red);
                    image.Save(output, ImageFormat.Png);
                    replacementPng = output.ToArray();
                }
                TryWriteDiskFile(path, replacementPng);
                persisted = TryReadDiskFile(path, DateTime.UtcNow);
                Require(persisted != null && persisted.SequenceEqual(replacementPng) && !persisted.SequenceEqual(png));
                Require(Directory.GetFiles(directory, "*.tmp").Length == 0);
                var oversize = Path.Combine(directory, Hash("oversize") + ".img");
                using (var stream = File.Create(oversize)) stream.SetLength((long)MaximumImageBytes + 1);
                Require(TryReadDiskFile(oversize, DateTime.UtcNow) == null);
                var old = Path.Combine(directory, Hash("old") + ".img");
                File.WriteAllBytes(old, png);
                File.SetLastWriteTimeUtc(old, now.AddHours(-7));
                Require(TryReadDiskFile(old, now) == null);
                var second = Path.Combine(directory, Hash("second") + ".img");
                File.WriteAllBytes(second, png);
                File.SetLastWriteTimeUtc(path, now.AddMinutes(-2));
                File.SetLastWriteTimeUtc(second, now.AddMinutes(-1));
                var unrelated = Path.Combine(directory, "unrelated.img");
                File.WriteAllBytes(unrelated, new byte[] { 7 });
                TrimDiskCache(directory, DateTime.UtcNow, 2, png.Length);
                Require(!File.Exists(old) && !File.Exists(oversize) && !File.Exists(path) && File.Exists(second) &&
                    File.Exists(unrelated));
                ValidateFlightAsync(png).GetAwaiter().GetResult();
                ValidatePersistenceBudgetAsync(png).GetAwaiter().GetResult();
                using (var canceled = new CancellationTokenSource())
                {
                    canceled.Cancel();
                    try
                    {
                        DecodeAsync(png, canceled.Token).GetAwaiter().GetResult();
                        throw new InvalidOperationException("Canceled image decode returned.");
                    }
                    catch (OperationCanceledException) { }
                }
            }
            finally { Directory.Delete(directory, true); }
        }

        private static async Task ValidateFlightAsync(byte[] png)
        {
            var memory = new MemoryCache(8, 1024 * 1024, TimeSpan.FromMinutes(10));
            var flights = new ReadFlightRegistry();
            var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            var reads = 0;
            var writes = 0;
            Func<CancellationToken, Task<byte[]>> download = token =>
            {
                Interlocked.Increment(ref reads);
                entered.TrySetResult(true);
                return release.Task;
            };
            Func<CancellationToken, Task<Bitmap>> get = token => GetCoreAsync("fixture", memory, flights,
                t => Task.FromResult<byte[]>(null), download,
                (bytes, t) => { Interlocked.Increment(ref writes); return Task.CompletedTask; }, token, token);
            using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
            using (var canceled = new CancellationTokenSource())
            {
                var first = get(deadline.Token);
                var peers = new Task<Bitmap>[8];
                Task<Bitmap> waiting = null;
                try
                {
                    if (await Task.WhenAny(entered.Task, Task.Delay(5000)).ConfigureAwait(false) != entered.Task)
                        throw new InvalidOperationException("Image cache fixture did not start.");
                    for (var i = 0; i < peers.Length; i++) peers[i] = get(deadline.Token);
                    waiting = get(canceled.Token);
                    canceled.Cancel();
                    try
                    {
                        await waiting.ConfigureAwait(false);
                        throw new InvalidOperationException("Canceled image flight waiter returned.");
                    }
                    catch (OperationCanceledException) { }
                    release.TrySetResult(png);
                    await Task.WhenAll(peers.Concat(new[] { first })).ConfigureAwait(false);
                    Require(reads == 1 && writes == 1 && first.Result != null &&
                        peers.All(x => x.Result != null && !ReferenceEquals(x.Result, first.Result)));
                }
                finally
                {
                    release.TrySetResult(png);
                    var all = peers.Concat(new[] { first, waiting }).Where(x => x != null).ToArray();
                    try { await Task.WhenAll(all).ConfigureAwait(false); }
                    catch { }
                    foreach (var task in all)
                        if (task.Status == TaskStatus.RanToCompletion && task.Result != null) task.Result.Dispose();
                }
            }
        }

        private static async Task ValidatePersistenceBudgetAsync(byte[] png)
        {
            foreach (var cancelCaller in new[] { false, true })
            {
                using (var caller = new CancellationTokenSource())
                using (var budget = CancellationTokenSource.CreateLinkedTokenSource(caller.Token))
                {
                    var memory = new MemoryCache(4, 1024 * 1024, TimeSpan.FromMinutes(10));
                    var task = GetCoreAsync("fixture", memory, new ReadFlightRegistry(),
                        t => Task.FromResult<byte[]>(null), t => Task.FromResult(png),
                        (bytes, t) =>
                        {
                            if (cancelCaller) caller.Cancel();
                            else budget.Cancel();
                            t.ThrowIfCancellationRequested();
                            return Task.CompletedTask;
                        }, budget.Token, caller.Token);
                    try
                    {
                        using (var image = await task.ConfigureAwait(false))
                            Require(!cancelCaller && image != null && image.Width == 16);
                    }
                    catch (OperationCanceledException)
                    {
                        Require(cancelCaller);
                    }
                    Require(memory.Read("fixture", DateTime.UtcNow) != null);
                }
            }

            // Hold the real disk gate: the short-budget caller must finish
            // without waiting or creating an asynchronous persistence backlog.
            await DiskWriteGate.WaitAsync().ConfigureAwait(false);
            try
            {
                using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2)))
                    await WriteDiskAsync("fixture-not-persisted", png, timeout.Token, true).ConfigureAwait(false);
            }
            finally { DiskWriteGate.Release(); }
        }

        private static void Require(bool valid)
        {
            if (!valid) throw new InvalidOperationException("Mayhem image cache resource contract failed.");
        }
    }
}
