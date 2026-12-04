using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace FACM.Services
{
    internal sealed class StorageGroupObservation
    {
        public string Id { get; set; }
        public string State { get; set; }
        public int Files { get; set; }
        public long Bytes { get; set; }
    }

    // Metadata only. Unknown or incomplete groups are never represented as zero.
    internal static class StorageCensus
    {
        private const int EntryLimit = 2048;
        private const int DepthLimit = 16;
        private static readonly TimeSpan WorkLimit = TimeSpan.FromSeconds(2);

        private sealed class Census
        {
            internal string State = "complete";
            internal long Bytes;
            internal int Files;
            internal int Examined;
            internal DateTime? OldestUtc;
        }

        internal static string Capture(string root, string local, CancellationToken token,
            List<StorageGroupObservation> observations = null)
        {
            var output = new StringBuilder("StorageCensusSchema=1");
            output.AppendLine();
            output.Append("StorageCensusUtc=").AppendLine(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            var watch = Stopwatch.StartNew();
            var groups = new[]
            {
                new { Id = "app-config", Paths = new[] { Path.Combine(root, "settings.ini"), Path.Combine(root, "ui-text.ini"),
                    Path.Combine(root, "esc-primary.json"), Path.Combine(root, "esc-recovery.json") } },
                new { Id = "app-data", Paths = new[] { Path.Combine(root, "data") } },
                new { Id = "app-logs", Paths = new[] { Path.Combine(root, "logs") } },
                new { Id = "app-runtime", Paths = new[] { Path.Combine(root, "runtime") } },
                new { Id = "legacy-chat", Paths = Legacy(local, "GGman", "ConversationArchive") },
                new { Id = "legacy-highlights", Paths = Legacy(local, "GGman", "Highlights") },
                new { Id = "legacy-ranking", Paths = Legacy(local, "GGman", Path.Combine("cache", "mayhem-top10-v1.json")) },
                new { Id = "legacy-reminders", Paths = Legacy(local, "GGman", "friend-presence.txt") },
                new { Id = "legacy-webview", Paths = Legacy(local, "FACM", "UnifiedWorkspaceWebView2") },
                new { Id = "legacy-webview-native", Paths = Legacy(local, "FACM", "WebView2Native") },
                new { Id = "legacy-pethost", Paths = Legacy(local, "FACM", "PetHost") },
                new { Id = "legacy-webview-preview", Paths = Legacy(local, "FACM", "GlassPreviewWebView2") }
            };
            foreach (var group in groups)
            {
                token.ThrowIfCancellationRequested();
                var census = new Census();
                if (group.Paths.Length == 0) census.State = "unavailable";
                else
                {
                    var present = false;
                    foreach (var path in group.Paths)
                    {
                        if (watch.Elapsed >= WorkLimit)
                        { census.State = "partial_budget"; break; }
                        Observe(path, 0, census, watch, token, ref present);
                    }
                    if (!present && census.State == "complete") census.State = "not_present";
                }
                observations?.Add(new StorageGroupObservation
                {
                    Id = group.Id, State = census.State, Files = census.Files, Bytes = census.Bytes
                });
                output.AppendFormat(CultureInfo.InvariantCulture,
                    "StorageGroup={0};State={1};ObservedFiles={2};ObservedBytes={3};Examined={4};OldestUtc={5}",
                    group.Id, census.State, census.Files, census.Bytes, census.Examined,
                    census.OldestUtc.HasValue ? census.OldestUtc.Value.ToString("O", CultureInfo.InvariantCulture) : "unknown")
                    .AppendLine();
            }
            AppendVolume(output, "app", root);
            AppendVolume(output, "legacy", local);
            return output.ToString();
        }

        internal static object CaptureUi(CancellationToken token)
        {
            var root = RuntimePaths.BaseDirectory;
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var groups = new List<StorageGroupObservation>();
            Capture(root, local, token, groups);
            long? free = null;
            try { free = new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace; }
            catch { }
            return new
            {
                type = "storage-census", groups, availableBytes = free,
                maintainedUtc = FACM.AppHost.Modules.StorageMaintenanceModule.LastMaintenanceUtc,
                capturedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)
            };
        }

        private static string[] Legacy(string local, string owner, string name)
        {
            return string.IsNullOrWhiteSpace(local) ? Array.Empty<string>() : new[] { Path.Combine(local, owner, name) };
        }

        private static void Observe(string path, int depth, Census census, Stopwatch watch,
            CancellationToken token, ref bool present)
        {
            token.ThrowIfCancellationRequested();
            if (census.Examined >= EntryLimit || depth > DepthLimit || watch.Elapsed >= WorkLimit)
            { census.State = "partial_budget"; return; }
            census.Examined++;
            try
            {
                var attributes = File.GetAttributes(path);
                present = true;
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                { census.State = "partial_link"; return; }
                if ((attributes & FileAttributes.Directory) == 0)
                {
                    if (!OwnedFileRetention.IsPlainDirectory(Path.GetDirectoryName(path)))
                    { census.State = "partial_link"; return; }
                    var file = new FileInfo(path);
                    var time = file.LastWriteTimeUtc;
                    census.Bytes = checked(census.Bytes + file.Length);
                    census.Files++;
                    if (!census.OldestUtc.HasValue || time < census.OldestUtc.Value)
                        census.OldestUtc = time;
                    return;
                }
                if (!OwnedFileRetention.IsPlainDirectory(path))
                { census.State = "partial_link"; return; }

                foreach (var entry in Directory.EnumerateFileSystemEntries(path))
                {
                    if (depth >= DepthLimit || census.Examined >= EntryLimit || watch.Elapsed >= WorkLimit)
                    { census.State = "partial_budget"; break; }
                    Observe(entry, depth + 1, census, watch, token, ref present);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (FileNotFoundException) { if (depth > 0) census.State = "partial_changed"; }
            catch (DirectoryNotFoundException) { if (depth > 0) census.State = "partial_changed"; }
            catch { census.State = "partial_metadata"; }
        }

        private static void AppendVolume(StringBuilder output, string label, string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path)) throw new IOException();
                var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path)));
                output.AppendFormat(CultureInfo.InvariantCulture, "StorageVolume={0};AvailableBytes={1};TotalBytes={2}",
                    label, drive.AvailableFreeSpace, drive.TotalSize).AppendLine();
            }
            catch { output.AppendLine("StorageVolume=" + label + ";State=unavailable"); }
        }

        internal static void ValidateForSmokeTest()
        {
            var root = Path.Combine(Path.GetTempPath(), "GGman-Census-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "data", "nested"));
            try
            {
                File.WriteAllBytes(Path.Combine(root, "settings.ini"), new byte[3]);
                File.WriteAllBytes(Path.Combine(root, "esc-primary.json"), new byte[7]);
                File.WriteAllBytes(Path.Combine(root, "data", "nested", "private-name.bin"), new byte[11]);
                var report = Capture(root, null, CancellationToken.None);
                if (!report.Contains("StorageGroup=app-config;State=complete;ObservedFiles=2;ObservedBytes=10;") ||
                    !report.Contains("StorageGroup=app-data;State=complete;ObservedFiles=1;ObservedBytes=11;") ||
                    !report.Contains("StorageGroup=legacy-chat;State=unavailable;") ||
                    report.Contains("private-name") || report.Contains(root))
                    throw new InvalidOperationException("Storage census lost count accuracy or exposed paths.");

                var local = Path.Combine(root, "local");
                var rankCache = Path.Combine(local, "GGman", "cache");
                Directory.CreateDirectory(rankCache);
                File.WriteAllBytes(Path.Combine(rankCache, "another-owner.bin"), new byte[99]);
                var noRanking = Capture(root, local, CancellationToken.None);
                if (!noRanking.Contains("StorageGroup=legacy-ranking;State=not_present;ObservedFiles=0;ObservedBytes=0;"))
                    throw new InvalidOperationException("Storage census included an unrelated legacy cache file.");
                File.WriteAllBytes(Path.Combine(rankCache, "mayhem-top10-v1.json"), new byte[5]);

                var deep = Path.Combine(root, "data");
                for (var i = 0; i < DepthLimit; i++) deep = Path.Combine(deep, "d");
                Directory.CreateDirectory(deep);
                File.WriteAllBytes(Path.Combine(deep, "excluded-private.bin"), new byte[100]);
                var limited = Capture(root, local, CancellationToken.None);
                if (!limited.Contains("StorageGroup=legacy-ranking;State=complete;ObservedFiles=1;ObservedBytes=5;") ||
                    !limited.Contains("StorageGroup=app-data;State=partial_budget;ObservedFiles=1;ObservedBytes=11;") ||
                    limited.Contains("excluded-private"))
                    throw new InvalidOperationException("Storage census crossed its depth or ownership boundary.");
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
