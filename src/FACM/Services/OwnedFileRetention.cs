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
    internal sealed class StorageSweepResult
    {
        internal string State = "complete";
        internal int Examined;
        internal int ObservedFiles;
        internal long ObservedBytes;
        internal int PlannedFiles;
        internal long PlannedBytes;
        internal int DeletedFiles;
        internal long DeletedBytes;
        internal int Skipped;
        internal string PlanHash;

        internal StorageSweepResult Include(StorageSweepResult other)
        {
            if (other.State != "complete" && other.State != "not_present")
                State = other.State;
            Examined += other.Examined;
            ObservedFiles += other.ObservedFiles;
            ObservedBytes += other.ObservedBytes;
            PlannedFiles += other.PlannedFiles;
            PlannedBytes += other.PlannedBytes;
            DeletedFiles += other.DeletedFiles;
            DeletedBytes += other.DeletedBytes;
            Skipped += other.Skipped;
            return this;
        }
    }

    // A caller must own the directory and hold its writer gate. No recursion, wildcards
    // over unrelated paths, or destructive decisions from incomplete enumerations.
    internal static class OwnedFileRetention
    {
        internal const int ScanLimit = 4096;
        internal const int DeleteLimit = 128;
        private static readonly TimeSpan WorkLimit = TimeSpan.FromSeconds(3);

        private sealed class Entry
        {
            internal string Path;
            internal string Name;
            internal long Bytes;
            internal DateTime Modified;
            internal bool Expired;
            internal bool Protected;
        }

        internal static bool IsPlainDirectory(string directory)
        {
            try
            {
                for (var current = new DirectoryInfo(Path.GetFullPath(directory));
                    current != null; current = current.Parent)
                {
                    var attributes = File.GetAttributes(current.FullName);
                    if ((attributes & FileAttributes.ReparsePoint) != 0 ||
                        (attributes & FileAttributes.Directory) == 0) return false;
                }
                return true;
            }
            catch { return false; }
        }

        internal static StorageSweepResult Sweep(string directory, Func<string, bool> owns,
            Func<FileInfo, bool> expired, Func<FileInfo, bool> protect, int maxFiles, long maxBytes,
            bool preview, CancellationToken token, string expectedPlan = null)
        {
            if (owns == null || expired == null || protect == null || maxFiles < 0 || maxBytes < 0)
                throw new ArgumentException("Invalid storage retention policy.");
            var result = new StorageSweepResult();
            var watch = Stopwatch.StartNew();
            var entries = new List<Entry>();
            try
            {
                token.ThrowIfCancellationRequested();
                var attributes = File.GetAttributes(directory);
                if ((attributes & FileAttributes.Directory) == 0 || !IsPlainDirectory(directory))
                { result.State = "unsafe_directory"; return result; }

                foreach (var item in new DirectoryInfo(directory).EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    if (result.Examined >= ScanLimit || watch.Elapsed >= WorkLimit)
                    { result.State = "partial_scan_budget"; return result; }
                    result.Examined++;
                    if (!owns(item.Name)) continue;
                    try
                    {
                        if (!(item is FileInfo file) ||
                            (file.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                        { result.Skipped++; result.State = "partial_metadata"; continue; }
                        var entry = new Entry
                        {
                            Path = file.FullName, Name = file.Name,
                            Bytes = file.Length, Modified = file.LastWriteTimeUtc,
                            Expired = expired(file), Protected = protect(file)
                        };
                        entries.Add(entry);
                        result.ObservedFiles++;
                        result.ObservedBytes = checked(result.ObservedBytes + entry.Bytes);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { result.Skipped++; result.State = "partial_metadata"; }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (DirectoryNotFoundException)
            { result.State = result.Examined == 0 ? "not_present" : "partial_metadata"; return result; }
            catch (FileNotFoundException)
            { result.State = result.Examined == 0 ? "not_present" : "partial_metadata"; return result; }
            catch { result.State = "unavailable"; return result; }
            if (result.State != "complete") return result;

            var count = result.ObservedFiles;
            var bytes = result.ObservedBytes;
            var plan = new List<Entry>();
            foreach (var entry in entries.Where(x => !x.Protected)
                .OrderByDescending(x => x.Expired).ThenBy(x => x.Modified)
                .ThenBy(x => x.Name, StringComparer.Ordinal))
            {
                token.ThrowIfCancellationRequested();
                if (!entry.Expired && count <= maxFiles && bytes <= maxBytes) break;
                if (plan.Count >= DeleteLimit || watch.Elapsed >= WorkLimit)
                { result.State = "partial_delete_budget"; break; }
                plan.Add(entry);
                count--;
                bytes -= entry.Bytes;
                result.PlannedFiles++;
                result.PlannedBytes += entry.Bytes;
            }
            if (result.State == "complete" && (count > maxFiles || bytes > maxBytes))
                result.State = "protected_over_budget";
            using (var sha = SHA256.Create())
            {
                var signature = new StringBuilder();
                foreach (var entry in plan)
                    signature.Append(entry.Name.Length).Append(':').Append(entry.Name).Append(':')
                        .Append(entry.Bytes.ToString(CultureInfo.InvariantCulture)).Append(':')
                        .Append(entry.Modified.Ticks.ToString(CultureInfo.InvariantCulture)).AppendLine();
                result.PlanHash = Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(signature.ToString())));
            }
            if (preview) return result;
            if (expectedPlan != null && !string.Equals(expectedPlan, result.PlanHash, StringComparison.Ordinal))
            {
                result.State = "plan_changed";
                result.Skipped = result.PlannedFiles;
                return result;
            }
            foreach (var entry in plan)
            {
                token.ThrowIfCancellationRequested();
                if (watch.Elapsed >= WorkLimit) { result.State = "partial_delete_budget"; break; }
                try
                {
                    if (!IsPlainDirectory(directory))
                    { result.State = "unsafe_directory"; break; }
                    var file = new FileInfo(entry.Path);
                    if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0 ||
                        file.Length != entry.Bytes || file.LastWriteTimeUtc != entry.Modified ||
                        !owns(file.Name) || protect(file))
                    { result.Skipped++; result.State = "partial_changed"; continue; }
                    file.Delete();
                    result.DeletedFiles++;
                    result.DeletedBytes += entry.Bytes;
                }
                catch { result.Skipped++; result.State = "partial_delete"; }
            }
            return result;
        }

        internal static void ValidateForSmokeTest()
        {
            var root = Path.Combine(Path.GetTempPath(), "GGman-Retention-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var now = DateTime.UtcNow;
                var old = Path.Combine(root, "owned-old.bin");
                var recent = Path.Combine(root, "owned-recent.bin");
                var pinned = Path.Combine(root, "owned-pinned.bin");
                var unrelated = Path.Combine(root, "private.bin");
                foreach (var path in new[] { old, recent, pinned, unrelated }) File.WriteAllBytes(path, new byte[10]);
                File.SetLastWriteTimeUtc(old, now.AddDays(-10));
                File.SetLastWriteTimeUtc(pinned, now.AddDays(-10));
                Func<string, bool> owns = name => name == "owned-old.bin" || name == "owned-recent.bin" || name == "owned-pinned.bin";
                Func<FileInfo, bool> expired = file => file.LastWriteTimeUtc < now.AddDays(-7);
                Func<FileInfo, bool> protect = file => file.Name == "owned-pinned.bin";
                var preview = Sweep(root, owns, expired, protect, 2, 20, true, CancellationToken.None);
                if (preview.State != "complete" || preview.ObservedFiles != 3 || preview.ObservedBytes != 30 ||
                    preview.PlannedFiles != 1 || preview.DeletedFiles != 0 || !File.Exists(old))
                    throw new InvalidOperationException("Storage retention preview contract failed.");
                File.AppendAllText(old, "changed");
                var changed = Sweep(root, owns, expired, protect, 2, 20, false, CancellationToken.None, preview.PlanHash);
                if (changed.State != "plan_changed" || changed.DeletedFiles != 0 || !File.Exists(old))
                    throw new InvalidOperationException("Storage confirmation accepted changed files.");
                File.WriteAllBytes(old, new byte[10]);
                File.SetLastWriteTimeUtc(old, now.AddDays(-10));
                preview = Sweep(root, owns, expired, protect, 2, 20, true, CancellationToken.None);
                var actual = Sweep(root, owns, expired, protect, 2, 20, false, CancellationToken.None, preview.PlanHash);
                if (actual.DeletedFiles != 1 || actual.DeletedBytes != 10 || File.Exists(old) ||
                    !File.Exists(pinned) || !File.Exists(recent) || !File.Exists(unrelated))
                    throw new InvalidOperationException("Storage retention touched protected or unrelated files.");
                var repeat = Sweep(root, owns, expired, protect, 2, 20, false, CancellationToken.None);
                if (repeat.PlannedFiles != 0 || repeat.DeletedFiles != 0)
                    throw new InvalidOperationException("Storage retention is not idempotent.");
                using (var locked = new FileStream(recent, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    var blocked = Sweep(root, owns, expired, protect, 0, 0, false, CancellationToken.None);
                    if (blocked.DeletedFiles != 0 || blocked.Skipped == 0 || blocked.State == "complete")
                        throw new InvalidOperationException("Storage retention reported a locked file deleted.");
                }
                using (var stopped = new CancellationTokenSource())
                {
                    stopped.Cancel();
                    try
                    {
                        Sweep(root, owns, expired, protect, 0, 0, false, stopped.Token);
                        throw new InvalidOperationException("Storage retention ignored cancellation.");
                    }
                    catch (OperationCanceledException) { }
                }
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
