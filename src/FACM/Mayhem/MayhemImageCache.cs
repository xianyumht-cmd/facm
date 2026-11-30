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

        public static async Task<Bitmap> GetAsync(
            string reference, ILeagueClientApi leagueClient, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(reference)) return null;
            token.ThrowIfCancellationRequested();

            var bytes = Cache.Read(reference, DateTime.UtcNow);
            var bitmap = await DecodeAsync(bytes, token).ConfigureAwait(false);
            if (bitmap != null) return bitmap;
            if (bytes != null) Cache.RemoveIfSame(reference, bytes);

            bytes = await ReadDiskAsync(reference, token).ConfigureAwait(false);
            bitmap = await DecodeAsync(bytes, token).ConfigureAwait(false);
            if (bitmap != null)
            {
                Cache.Store(reference, bytes, DateTime.UtcNow);
                return bitmap;
            }

            // A corrupt disk entry must not mask a currently available source.
            // Never delete an unrelated newer replacement based on a failed decode.
            bytes = await RiotGameDataService.DownloadImageAsync(reference, leagueClient, token).ConfigureAwait(false);
            bitmap = await DecodeAsync(bytes, token).ConfigureAwait(false);
            if (bitmap == null) return null;
            try
            {
                Cache.Store(reference, bytes, DateTime.UtcNow);
                await WriteDiskAsync(reference, bytes, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return bitmap;
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }

        private static async Task<byte[]> ReadDiskAsync(string reference, CancellationToken token)
        {
            await DiskReadGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                return await Task.Run(() => TryReadDiskFile(GetDiskPath(reference, false), DateTime.UtcNow), token)
                    .ConfigureAwait(false);
            }
            finally { DiskReadGate.Release(); }
        }

        private static async Task WriteDiskAsync(string reference, byte[] bytes, CancellationToken token)
        {
            await DiskWriteGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                await Task.Run(delegate
                {
                    token.ThrowIfCancellationRequested();
                    TryWriteDiskFile(GetDiskPath(reference, true), bytes);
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

        private static byte[] TryReadDiskFile(string path, DateTime now)
        {
            try
            {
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
                        var read = stream.Read(bytes, offset, bytes.Length - offset);
                        if (read == 0) return null;
                        offset += read;
                    }
                    return stream.ReadByte() == -1 ? bytes : null;
                }
            }
            catch { return null; }
        }

        private static void TryWriteDiskFile(string path, byte[] bytes)
        {
            if (string.IsNullOrWhiteSpace(path) || !ValidLength(bytes)) return;
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    stream.Write(bytes, 0, bytes.Length);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                TrimDiskCache(Path.GetDirectoryName(path), DateTime.UtcNow, DiskEntryLimit, DiskByteLimit);
            }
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

        private static void TrimDiskCache(string directory, DateTime now, int entryLimit, long byteLimit)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return;
            try
            {
                var retained = new List<FileInfo>();
                long total = 0;
                foreach (var file in new DirectoryInfo(directory).GetFiles("*.img"))
                {
                    try
                    {
                        var age = now - file.LastWriteTimeUtc;
                        if (age < TimeSpan.Zero || age > DiskLifetime ||
                            file.Length < 64 || file.Length > MaximumImageBytes)
                        {
                            file.Delete();
                            continue;
                        }
                        retained.Add(file);
                        total += file.Length;
                    }
                    catch { } // One locked/unavailable file must not abort trimming the rest.
                }
                var count = retained.Count;
                foreach (var file in retained.OrderBy(f => f.LastWriteTimeUtc).ThenBy(f => f.Name, StringComparer.Ordinal))
                {
                    if (count <= entryLimit && total <= byteLimit) break;
                    try
                    {
                        var length = file.Length;
                        file.Delete();
                        total -= length;
                        count--;
                    }
                    catch { }
                }
            }
            catch { }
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
                var path = Path.Combine(directory, "one.img");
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
                var oversize = Path.Combine(directory, "oversize.img");
                using (var stream = File.Create(oversize)) stream.SetLength((long)MaximumImageBytes + 1);
                Require(TryReadDiskFile(oversize, DateTime.UtcNow) == null);
                var old = Path.Combine(directory, "old.img");
                File.WriteAllBytes(old, png);
                File.SetLastWriteTimeUtc(old, now.AddHours(-7));
                Require(TryReadDiskFile(old, now) == null);
                var second = Path.Combine(directory, "second.img");
                File.WriteAllBytes(second, png);
                File.SetLastWriteTimeUtc(path, now.AddMinutes(-2));
                File.SetLastWriteTimeUtc(second, now.AddMinutes(-1));
                TrimDiskCache(directory, DateTime.UtcNow, 2, png.Length);
                Require(!File.Exists(old) && !File.Exists(oversize) && !File.Exists(path) && File.Exists(second));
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

        private static void Require(bool valid)
        {
            if (!valid) throw new InvalidOperationException("Mayhem image cache resource contract failed.");
        }
    }
}
