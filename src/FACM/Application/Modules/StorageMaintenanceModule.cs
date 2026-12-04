using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using FACM.League;
using FACM.Mayhem;
using FACM.Online;
using FACM.Pets;
using FACM.Services;

namespace FACM.AppHost.Modules
{
    internal sealed class StorageMaintenanceModule : IFacmModule
    {
        private static readonly IReadOnlyList<string> ModuleDependencies = new[] { SettingsModule.ModuleId };
        private static readonly object StatusGate = new object();
        private static string _lastSummary = "StorageMaintenance=not_run";
        private static string _lastMaintenanceUtc;
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private System.Threading.Timer _timer;
        private int _running;
        private int _retryCount;

        public string Id { get { return "storage-maintenance"; } }
        public IReadOnlyList<string> Dependencies { get { return ModuleDependencies; } }

        public void Initialize()
        {
            var token = _lifetime.Token;
            // Keep the startup path free of directory enumeration.
            _timer = new System.Threading.Timer(_ => Run(token), null, TimeSpan.FromMinutes(1), Timeout.InfiniteTimeSpan);
        }

        private void Run(CancellationToken token)
        {
            if (token.IsCancellationRequested || Interlocked.CompareExchange(ref _running, 1, 0) != 0) return;
            var retry = false;
            try
            {
                var reports = new List<string>();
                RunLane(reports, "daily-logs", () => AppLog.MaintainDailyLogs(
                    RuntimePaths.LogsDirectory, DateTime.Now, false, token), token);
                RunLane(reports, "public-cache", () => LeaguePublicDataTransport.MaintainDiskCache(token), token);
                RunLane(reports, "ranking-cache", () => MayhemCompactRankingCache.MaintainCache(token), token);
                RunLane(reports, "mayhem-images", () => MayhemImageCache.MaintainDiskCache(token), token);
                RunLane(reports, "diagnostic-zips", () => DiagnosticsExportService.MaintainManagedBundles(
                    RuntimePaths.DiagnosticsDirectory, DateTime.UtcNow, null, false, token), token);
                RunLane(reports, "nvidia-pet-downloads", () => NvidiaDesktopPetCompatibility.MaintainDownloads(token), token);
                RunLane(reports, "desktop-pet-downloads", () => DesktopHomunculusManager.MaintainDownloads(token), token);
                RunLane(reports, "pet-host-bundles", () => PetHostBundleLoader.MaintainBundles(token), token);
                RunLane(reports, "animal-art", () => AnimalPetArtService.MaintainCache(token), token);
                RunLane(reports, "animal-sprites", () => SpritePetAssetService.MaintainCache(token), token);
                RunLane(reports, "highlights", () => LeagueHighlightStore.MaintainHighlights(token), token);
                RunLane(reports, "conversation-archive", () => LeagueConversationArchive.MaintainArchives(token), token);
                RunLane(reports, "update-packages", () => UpdateInstaller.MaintainDownloadedPackages(token), token);
                retry = reports.Exists(report => !report.Contains("State=complete;") &&
                    !report.Contains("State=not_present;") && !report.Contains("State=protected_over_budget;"));
                var census = StorageCensus.Capture(RuntimePaths.BaseDirectory,
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), token);
                var summary = "StorageMaintenanceUtc=" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) +
                    Environment.NewLine + string.Join(Environment.NewLine, reports) + Environment.NewLine + census;
                lock (StatusGate)
                {
                    _lastSummary = summary;
                    _lastMaintenanceUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
                }
                AppLog.Info("Storage maintenance pass completed; lanes=" + reports.Count);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                lock (StatusGate) _lastSummary = "StorageMaintenance=unavailable";
                AppLog.Info("Storage maintenance deferred: " + error.GetType().Name);
            }
            finally
            {
                Interlocked.Exchange(ref _running, 0);
                if (!token.IsCancellationRequested)
                {
                    var interval = retry && _retryCount++ < 3 ? TimeSpan.FromMinutes(15) : TimeSpan.FromHours(24);
                    if (interval == TimeSpan.FromHours(24)) _retryCount = 0;
                    try { _timer?.Change(interval, Timeout.InfiniteTimeSpan); }
                    catch (ObjectDisposedException) { }
                }
            }
        }

        private static void RunLane(List<string> reports, string name, Func<StorageSweepResult> sweep,
            CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var result = sweep();
                reports.Add(string.Format(CultureInfo.InvariantCulture,
                    "StorageLane={0};State={1};Examined={2};ObservedFiles={3};ObservedBytes={4};DeletedFiles={5};DeletedBytes={6};Skipped={7}",
                    name, result.State, result.Examined, result.ObservedFiles, result.ObservedBytes,
                    result.DeletedFiles, result.DeletedBytes, result.Skipped));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { reports.Add("StorageLane=" + name + ";State=unavailable"); }
        }

        internal static string LastMaintenanceUtc
        {
            get { lock (StatusGate) return _lastMaintenanceUtc; }
        }

        internal static string LastSummary
        {
            get { lock (StatusGate) return _lastSummary; }
        }

        public void Dispose()
        {
            _lifetime.Cancel();
            var timer = Interlocked.Exchange(ref _timer, null);
            if (timer != null) timer.Dispose();
            // The already-captured token remains valid for a retiring callback.
            _lifetime.Dispose();
        }
    }
}
