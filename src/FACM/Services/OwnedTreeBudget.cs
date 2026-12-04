using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;
using System.Security.Cryptography;
using System.Globalization;

namespace FACM.Services
{
    internal static class OwnedTreeBudget
    {
        internal const int EntryLimit = 20000;
        internal const int DepthLimit = 32;
        internal const string ReceiptName = ".storage-receipt.sha256";

        internal sealed class Snapshot
        {
            internal readonly List<FileInfo> Files = new List<FileInfo>();
            internal readonly List<string> Directories = new List<string>();
            internal long Bytes;
        }

        internal static bool IsPlainDirectory(string path)
        {
            try
            {
                for (var dir = new DirectoryInfo(Path.GetFullPath(path)); dir != null; dir = dir.Parent)
                {
                    var attrs = File.GetAttributes(dir.FullName);
                    if ((attrs & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                        return false;
                }
                return true;
            }
            catch { return false; }
        }

        internal static Snapshot Inspect(string root, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            try { File.GetAttributes(root); }
            catch (FileNotFoundException) { return new Snapshot(); }
            catch (DirectoryNotFoundException) { return new Snapshot(); }
            if (!IsPlainDirectory(root)) throw new IOException("Storage directory is not a regular directory.");
            var snapshot = new Snapshot();
            var stack = new Stack<Tuple<string, int>>();
            stack.Push(Tuple.Create(Path.GetFullPath(root), 0));
            var watch = Stopwatch.StartNew();
            int count = 0;
            while (stack.Count > 0)
            {
                var item = stack.Pop();
                if (!IsPlainDirectory(item.Item1)) throw new IOException("Storage directory changed.");
                snapshot.Directories.Add(item.Item1);
                foreach (var entry in new DirectoryInfo(item.Item1).EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    if (++count > EntryLimit || watch.Elapsed > TimeSpan.FromSeconds(5))
                        throw new IOException("Storage inspection budget exceeded.");
                    var attrs = entry.Attributes;
                    if ((attrs & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("Storage directory contains a linked entry.");
                    if ((attrs & FileAttributes.Directory) != 0)
                    {
                        if (item.Item2 >= DepthLimit) throw new IOException("Storage depth limit exceeded.");
                        stack.Push(Tuple.Create(entry.FullName, item.Item2 + 1));
                    }
                    else
                    {
                        var file = (FileInfo)entry;
                        snapshot.Bytes = checked(snapshot.Bytes + file.Length);
                        snapshot.Files.Add(file);
                    }
                }
            }
            return snapshot;
        }

        internal static void RequireRoom(string directory, long requested, long maxTotal, long reserve, CancellationToken token)
        {
            var snapshot = Inspect(directory, token);
            if (requested < 0 || snapshot.Bytes > maxTotal || requested > maxTotal - snapshot.Bytes)
                throw new IOException("Component storage limit reached; existing data preserved.");
            var volume = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(directory)));
            var available = volume.AvailableFreeSpace;
            if (available < reserve || requested > available - reserve)
                throw new IOException("Component storage volume has insufficient free space.");
        }

        internal static bool TryWriteReceipt(string root, CancellationToken token)
        {
            try
            {
                var digest = DigestTree(root, token);
                using (var output = new FileStream(Path.Combine(root, ReceiptName), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var bytes = Encoding.ASCII.GetBytes(digest);
                    output.Write(bytes, 0, bytes.Length);
                    output.Flush(true);
                }
                return true;
            }
            catch (OperationCanceledException) { throw; }
            catch { return false; }
        }

        internal static bool VerifyReceipt(string root, CancellationToken token)
        {
            try
            {
                if (!IsPlainDirectory(root)) return false;
                var receipt = Path.Combine(root, ReceiptName);
                if (!File.Exists(receipt) || (File.GetAttributes(receipt) & FileAttributes.ReparsePoint) != 0 ||
                    new FileInfo(receipt).Length != 64) return false;
                return string.Equals(File.ReadAllText(receipt, Encoding.ASCII), DigestTree(root, token), StringComparison.Ordinal);
            }
            catch (OperationCanceledException) { throw; }
            catch { return false; }
        }

        private static string DigestTree(string root, CancellationToken token)
        {
            var prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var snapshot = Inspect(root, token);
            var watch = Stopwatch.StartNew();
            var summary = new StringBuilder();
            using (var sha = SHA256.Create())
            {
                foreach (var file in snapshot.Files.OrderBy(item => item.FullName, StringComparer.Ordinal))
                {
                    token.ThrowIfCancellationRequested();
                    if (watch.Elapsed > TimeSpan.FromSeconds(30)) throw new IOException("Component receipt time budget exceeded.");
                    var relative = file.FullName.Substring(prefix.Length).Replace(Path.DirectorySeparatorChar, '/');
                    if (relative == ReceiptName) continue;
                    if (!IsPlainDirectory(file.DirectoryName) || (File.GetAttributes(file.FullName) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("Component changed during receipt verification.");
                    using (var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        if (stream.Length != file.Length) throw new IOException("Component changed during receipt verification.");
                        var digest = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty);
                        summary.Append(relative.Length).Append(':').Append(relative).Append(':')
                            .Append(stream.Length.ToString(CultureInfo.InvariantCulture)).Append(':').AppendLine(digest);
                    }
                }
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(summary.ToString()))).Replace("-", string.Empty);
            }
        }

        // Caller proves ownership (version marker, expected contents and no live owner).
        // Inspect the entire tree again before removing only the verified snapshot.
        internal static bool RetireVerified(string root, Snapshot expected, CancellationToken token)
        {
            if (expected == null || expected.Directories.Count == 0) return false;
            var fresh = Inspect(root, token);
            if (expected.Bytes != fresh.Bytes || expected.Files.Count != fresh.Files.Count ||
                expected.Directories.Count != fresh.Directories.Count) return false;
            var byPath = expected.Files.ToDictionary(x => x.FullName, StringComparer.OrdinalIgnoreCase);
            foreach (var file in fresh.Files)
            {
                if (!byPath.TryGetValue(file.FullName, out var before) || before.Length != file.Length ||
                    before.LastWriteTimeUtc != file.LastWriteTimeUtc) return false;
            }
            foreach (var file in fresh.Files)
            {
                token.ThrowIfCancellationRequested();
                if (!IsPlainDirectory(file.DirectoryName) ||
                    (File.GetAttributes(file.FullName) & FileAttributes.ReparsePoint) != 0) return false;
                var actual = new FileInfo(file.FullName);
                if (actual.Length != file.Length || actual.LastWriteTimeUtc != file.LastWriteTimeUtc) return false;
                File.Delete(file.FullName);
            }
            foreach (var dir in fresh.Directories.OrderByDescending(x => x.Length))
            {
                if (!IsPlainDirectory(dir)) return false;
                Directory.Delete(dir, false);
            }
            return true;
        }

        internal static void ValidateForSmokeTest()
        {
            var root = Path.Combine(Path.GetTempPath(), "GGman-TreeBudget-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "child"));
            try
            {
                var file = Path.Combine(root, "child", "owned.bin");
                File.WriteAllBytes(file, new byte[] { 1, 2, 3 });
                if (!TryWriteReceipt(root, CancellationToken.None) || !VerifyReceipt(root, CancellationToken.None))
                    throw new InvalidOperationException("Component receipt could not be verified.");
                var before = Inspect(root, CancellationToken.None);
                if (before.Bytes != 67 || before.Files.Count != 2) throw new InvalidOperationException("Tree count drift.");
                File.WriteAllBytes(Path.Combine(root, "private.bin"), new byte[] { 1 });
                if (VerifyReceipt(root, CancellationToken.None)) throw new InvalidOperationException("Changed component passed receipt verification.");
                if (RetireVerified(root, before, CancellationToken.None) || !File.Exists(file))
                    throw new InvalidOperationException("Changed component tree was removed.");
                File.Delete(Path.Combine(root, "private.bin"));
                if (!RetireVerified(root, Inspect(root, CancellationToken.None), CancellationToken.None) || Directory.Exists(root))
                    throw new InvalidOperationException("Verified component retirement failed.");
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }
    }
}
