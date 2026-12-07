using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueHighlightStore
    {
        private static readonly Regex MediaName = new Regex(@"^capture-[0-9]{17}-[0-9]+-[0-9]+-[0-9a-f]{32}\.(png|avi)$", RegexOptions.CultureInvariant);
        private static readonly Regex PendingName = new Regex(@"^\.pending-[0-9a-f]{32}$", RegexOptions.CultureInvariant);
        private static readonly object Gate = new object();
        private static readonly HashSet<string> Pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal const int MaxFiles = 60;
        internal const long MaxBytes = 256L * 1024 * 1024;
        private readonly string _directory;
        private readonly string _legacy;

        internal LeagueHighlightStore(string directory = null)
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            _directory = directory ?? Path.Combine(RuntimePaths.DataDirectory, "highlights");
            _legacy = directory == null && !string.IsNullOrWhiteSpace(local) ? Path.Combine(local, "GGman", "Highlights") : null;
        }

        internal string ExistingDirectory => OwnedFileRetention.IsPlainDirectory(_directory) ? _directory : null;

        internal string PrepareDirectory()
        {
            lock (Gate)
            {
                var parent = Path.GetDirectoryName(_directory);
                if (!OwnedFileRetention.IsPlainDirectory(parent)) return null;
                Directory.CreateDirectory(_directory);
                return ExistingDirectory;
            }
        }

        internal string Begin()
        {
            lock (Gate)
            {
                var directory = PrepareDirectory();
                if (directory == null || !StorageCapacity.HasRoom(directory, MaxBytes, StorageCapacity.OptionalReserveBytes)) return null;
                SweepPending(directory, DateTime.UtcNow, CancellationToken.None);
                var path = Path.Combine(directory, ".pending-" + Guid.NewGuid().ToString("N"));
                Pending.Add(path);
                return path;
            }
        }

        internal void Abandon(string temporary)
        {
            if (temporary == null) return;
            lock (Gate)
            {
                if (!Pending.Remove(temporary)) return;
                try
                {
                    if (OwnedFileRetention.IsPlainDirectory(_directory) && File.Exists(temporary) &&
                        (File.GetAttributes(temporary) & FileAttributes.ReparsePoint) == 0) File.Delete(temporary);
                }
                catch { }
            }
        }

        internal bool Commit(string temporary, long game, int eventId, string extension, CancellationToken token,
            Func<Action, bool> publish = null)
        {
            lock (Gate)
            {
                token.ThrowIfCancellationRequested();
                // An invalid provenance ID would create a name the retention policy never owns.
                if (game <= 0 || eventId < 0 || ExistingDirectory == null || !Pending.Contains(temporary) ||
                    (extension != ".png" && extension != ".avi") ||
                    (File.GetAttributes(temporary) & FileAttributes.ReparsePoint) != 0) return false;
                var length = new FileInfo(temporary).Length;
                if (length <= 0 || length > MaxBytes) return false;
                var now = DateTime.UtcNow;
                // Stage admission without deleting history until this capture has actually
                // passed the final foreground gate and its atomic move has succeeded.
                var admission = SweepMedia(_directory, now, MaxFiles - 1, MaxBytes - length, token, preview: true);
                if (admission.State != "complete") return false;
                var name = string.Format(CultureInfo.InvariantCulture, "capture-{0}-{1}-{2}-{3}{4}",
                    now.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture), game, eventId, Guid.NewGuid().ToString("N"), extension);
                var target = Path.Combine(_directory, name);
                var moved = false;
                void Move()
                {
                    token.ThrowIfCancellationRequested();
                    File.Move(temporary, target);
                    Pending.Remove(temporary);
                    moved = true;
                }
                if (publish != null)
                {
                    if (!publish(Move) || !moved) return false;
                }
                else Move();

                // The move is now committed; finish enforcing the existing capacity even
                // if the capture is stopped. A changed plan does not authorize new deletions.
                if (SweepMedia(_directory, now, MaxFiles - 1, MaxBytes - length, CancellationToken.None,
                    excludedName: name, expectedPlan: admission.PlanHash).State == "complete") return true;
                if (ExistingDirectory != null && File.Exists(target) &&
                    (File.GetAttributes(target) & FileAttributes.ReparsePoint) == 0) File.Delete(target);
                return false;
            }
        }

        private static bool TryMediaTime(string name, out DateTime time)
        {
            time = default(DateTime);
            return MediaName.IsMatch(name) && DateTime.TryParseExact(name.Substring(8, 17), "yyyyMMddHHmmssfff",
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out time);
        }

        private static StorageSweepResult SweepMedia(string directory, DateTime now, int count, long bytes, CancellationToken token,
            bool preview = false, string excludedName = null, string expectedPlan = null)
        {
            return OwnedFileRetention.Sweep(directory, name =>
                !string.Equals(name, excludedName, StringComparison.OrdinalIgnoreCase) && TryMediaTime(name, out _),
                file => TryMediaTime(file.Name, out var stamp) && stamp < now.AddDays(-7),
                file => TryMediaTime(file.Name, out var stamp) && stamp > now,
                count, bytes, preview, token, expectedPlan);
        }

        private static StorageSweepResult SweepPending(string directory, DateTime now, CancellationToken token)
        {
            return OwnedFileRetention.Sweep(directory, name => PendingName.IsMatch(name),
                file => file.LastWriteTimeUtc < now.AddHours(-1),
                file => Pending.Contains(file.FullName) || file.LastWriteTimeUtc > now,
                int.MaxValue, long.MaxValue, false, token);
        }

        internal static StorageSweepResult MaintainHighlights(CancellationToken token)
        {
            if (!Monitor.TryEnter(Gate)) return new StorageSweepResult { State = "writer_busy" };
            try
            {
                var store = new LeagueHighlightStore();
                var now = DateTime.UtcNow;
                var result = SweepMedia(store._directory, now, MaxFiles, MaxBytes, token)
                    .Include(SweepPending(store._directory, now, token));
                if (string.IsNullOrEmpty(store._legacy) || !Directory.Exists(store._legacy)) return result;
                result.Include(SweepMedia(store._legacy, now, MaxFiles, MaxBytes, token));
                result.Include(SweepPending(store._legacy, now, token));
                if (store.PrepareDirectory() == null || !OwnedFileRetention.IsPlainDirectory(store._legacy)) return result;
                // Bound each maintenance pass; old media that does not fit remains in its original directory.
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var examined = 0;
                foreach (var file in new DirectoryInfo(store._legacy).EnumerateFiles())
                {
                    token.ThrowIfCancellationRequested();
                    if (++examined > OwnedFileRetention.ScanLimit || watch.Elapsed > TimeSpan.FromSeconds(3))
                    { result.State = "partial_scan_budget"; break; }
                    if (!TryMediaTime(file.Name, out _) || (file.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    var target = Path.Combine(store._directory, file.Name);
                    var census = OwnedFileRetention.Sweep(store._directory, name => TryMediaTime(name, out _),
                        item => false, item => true, MaxFiles, MaxBytes, true, token);
                    if (census.State != "complete" || (!File.Exists(target) &&
                        (census.ObservedFiles >= MaxFiles || census.ObservedBytes + file.Length > MaxBytes)))
                    { result.State = "protected_over_budget"; continue; }
                    if (!PortableFileMigration.MoveVerified(file.FullName, target, MaxBytes, token))
                    { result.Skipped++; result.State = "partial_migration"; }
                }
                return result;
            }
            catch (OperationCanceledException) { throw; }
            catch { return new StorageSweepResult { State = "unavailable" }; }
            finally { Monitor.Exit(Gate); }
        }
    }
}
