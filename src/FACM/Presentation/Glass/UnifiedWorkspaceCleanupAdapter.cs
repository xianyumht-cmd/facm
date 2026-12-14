using System;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.AppHost.Modules;
using FACM.Services;

namespace FACM.Presentation.Glass
{
    // Per-workspace plan and one-use confirmation state, without a second cleanup engine.
    internal sealed class UnifiedWorkspaceCleanupAdapter
    {
        private readonly Func<bool> _canPublish;
        private readonly Action<string> _publish;
        private readonly AppSettings _settings;
        private readonly CleanupModule _cleanup;
        private readonly Func<bool> _runDriver;
        private readonly Action _exit;
        private readonly CleanupReviewSession _review;
        private bool _cleanupReviewVisible;
        private int _cleanupGeneration;
        private bool _cleanupBusy;
        private bool _cleanupExecuting;
        private bool _cleanupDriverStarted;

        internal bool IsBusy { get { return _cleanupBusy; } }
        internal bool IsExecuting { get { return _cleanupExecuting; } }
        internal string SuggestedDirectory
        {
            get { return _cleanup.IsValidGameRoot(_settings.GamePath) ? _settings.GamePath : null; }
        }

        internal UnifiedWorkspaceCleanupAdapter(Func<bool> canPublish, Action<string> publish,
            AppSettings settings, CleanupModule cleanup, Func<bool> runDriver, Action exit)
        {
            _canPublish = canPublish ?? throw new ArgumentNullException(nameof(canPublish));
            _publish = publish ?? throw new ArgumentNullException(nameof(publish));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _cleanup = cleanup ?? throw new ArgumentNullException(nameof(cleanup));
            _runDriver = runDriver ?? throw new ArgumentNullException(nameof(runDriver));
            _exit = exit ?? throw new ArgumentNullException(nameof(exit));
            _review = _cleanup.CreateReviewSession();
        }

        internal void Sync()
        {
            if (!_canPublish()) return;
            var valid = !string.IsNullOrWhiteSpace(_settings.GamePath) && _cleanup.IsValidGameRoot(_settings.GamePath);
            _publish(new JavaScriptSerializer().Serialize(new
            {
                type = "cleanup-state",
                configured = _cleanup.IsConfigured,
                path = valid && !_cleanupReviewVisible ? _settings.GamePath : null,
                valid,
                administrator = _cleanup.IsAdministrator,
                busy = _cleanupBusy,
                executing = _cleanupExecuting,
                previewActive = _cleanupReviewVisible,
                driverStarted = _cleanupDriverStarted
            }));
        }

        internal void ResetPreview()
        {
            _cleanupGeneration = _review.Reset();
            _cleanupReviewVisible = false;
        }

        internal async void DetectDirectory()
        {
            if (!_canPublish() || _cleanupBusy || _cleanupExecuting) return;
            ResetPreview();
            _cleanupBusy = true;
            Sync();
            try
            {
                var found = await Task.Run(() => _cleanup.FindGameRoot());
                if (_canPublish()) SaveDirectory(found);
            }
            catch (Exception exception)
            {
                AppLog.Info("Unified cleanup location detection failed: " + exception.GetType().Name);
                PostStatus("detect-failed");
            }
            finally
            {
                _cleanupBusy = false;
                Sync();
            }
        }

        internal void SaveDirectory(string directory)
        {
            if (_cleanupExecuting) return;
            try
            {
                var root = _cleanup.ResolveGameRoot(directory);
                if (string.IsNullOrWhiteSpace(root) || !_cleanup.IsValidGameRoot(root))
                {
                    PostStatus("invalid-directory");
                    return;
                }
                ResetPreview();
                _settings.GamePath = root;
                _settings.Save();
                PostStatus("directory-saved");
                Sync();
            }
            catch (Exception exception)
            {
                AppLog.Info("Unified cleanup directory save failed: " + exception.GetType().Name);
                PostStatus("invalid-directory");
            }
        }

        internal void OpenDriverRepair()
        {
            if (!_canPublish() || _cleanupBusy || _cleanupExecuting) return;
            PublishDriverLaunch();
            Sync();
        }

        private void PublishDriverLaunch()
        {
            var started = false;
            try { started = _runDriver(); }
            catch (Exception exception)
            {
                AppLog.Info("Unified driver repair launch failed: " + exception.GetType().Name);
            }
            if (started) _cleanupDriverStarted = true;
            PostStatus(started ? "driver-started" : _cleanupDriverStarted ? "driver-retry-failed" : "driver-failed");
        }

        internal async void Preview()
        {
            if (!_canPublish() || _cleanupBusy || _cleanupExecuting) return;
            ResetPreview();
            if (!_cleanup.IsConfigured || !_cleanup.IsValidGameRoot(_settings.GamePath))
            {
                PostStatus("invalid-directory"); return;
            }
            if (!_cleanup.IsAdministrator)
            {
                PostStatus("need-admin"); return;
            }
            var running = _cleanup.GetRunningRelatedProcesses();
            if (running != null && running.Count > 0)
            {
                PostStatus("game-running"); return;
            }
            var generation = _cleanupGeneration;
            var root = _settings.GamePath;
            _cleanupBusy = true;
            PostStatus("scanning");
            Sync();
            try
            {
                // The original cleanup engine uses its own WinForms modal progress window
                // on the UI thread; do not open it inside the unified HTML workspace.
                var receipt = await Task.Run(() => _review.Prepare(root, generation));
                if (!_canPublish() || _cleanupGeneration != generation) return;
                if (receipt == null)
                {
                    AppLog.Info("Unified cleanup preview unavailable: missing plan");
                    PostStatus("failed"); return;
                }
                var summary = receipt.Summary;
                AppLog.Info("Cleanup scan completed; eligible=" + summary.EligibleCount + "; protected=" +
                    summary.ProtectedCount + "; files=" + summary.FileCount + "; directories=" + summary.DirectoryCount +
                    "; bytes=" + summary.EstimatedBytes);
                PublishReview(receipt);
            }
            catch (Exception exception)
            {
                if (_cleanupGeneration == generation) ResetPreview();
                AppLog.Info("Unified cleanup preview failed: " + exception.GetType().Name);
                PostStatus("failed");
            }
            finally
            {
                _cleanupBusy = false;
                Sync();
            }
        }

        internal async void Confirm(string token)
        {
            if (!_canPublish() || _cleanupBusy || _cleanupExecuting) return;
            var root = _settings.GamePath;
            _cleanupReviewVisible = false;
            _cleanupBusy = true;
            _cleanupExecuting = true;
            PostStatus("deleting");
            Sync();
            try
            {
                var confirmation = await Task.Run(() => _review.Confirm(token, root));
                if (confirmation.Rejection != null)
                {
                    RejectConfirmation(confirmation.Rejection);
                    return;
                }
                var result = confirmation.Result;
                if (result == null)
                {
                    PostStatus("failed");
                    return;
                }
                if (_canPublish())
                {
                    _publish(new JavaScriptSerializer().Serialize(new
                    {
                        type = "cleanup-complete",
                        deletedFiles = result.DeletedFiles,
                        deletedDirectories = result.DeletedDirectories,
                        failures = result.FailedTargets,
                        protectedCount = result.ProtectedTargets,
                        missing = result.MissingTargets,
                        partial = result.IsPartial
                    }));
                }
            }
            catch (Exception exception)
            {
                AppLog.Info("Unified cleanup execution failed: " + exception.GetType().Name);
                PostStatus("failed");
            }
            finally
            {
                _cleanupExecuting = false;
                _cleanupBusy = false;
                Sync();
            }
        }

        private void PublishReview(CleanupReviewReceipt receipt)
        {
            var summary = receipt.Summary;
            var message = new JavaScriptSerializer().Serialize(new
            {
                type = "cleanup-preview",
                token = receipt.Token,
                count = summary.EligibleCount,
                blocked = summary.ProtectedCount,
                files = summary.FileCount,
                directories = summary.DirectoryCount,
                bytes = summary.EstimatedBytes
            });
            _cleanupReviewVisible = true;
            _publish(message);
        }

        private void RejectConfirmation(string reason)
        {
            AppLog.Info("Unified cleanup scan; stage=confirm; reason=" + reason);
            PostStatus(reason);
        }

        internal void RestartElevated()
        {
            if (!_canPublish() || _cleanupBusy || _cleanupExecuting ||
                _cleanup.IsAdministrator) return;
            if (_cleanup.RestartElevatedForCleanup()) _exit();
            else PostStatus("elevation-failed");
        }

        internal void PostStatus(string status)
        {
            if (!_canPublish()) return;
            _publish(new JavaScriptSerializer().Serialize(new
            {
                type = "cleanup-result", status
            }));
        }

        internal static void ValidateForSmokeTest()
        {
            string published = null;
            var launched = false;
            var adapter = new UnifiedWorkspaceCleanupAdapter(() => true, value => published = value,
                new AppSettings(), new CleanupModule(), () => launched, () => { });
            // Exercise the receipt only: no real launcher or environment probe.
            adapter.PublishDriverLaunch();
            if (adapter._cleanupDriverStarted || !published.Contains("\"driver-failed\""))
                throw new InvalidOperationException("A failed launch was reported as started.");
            launched = true;
            adapter.PublishDriverLaunch();
            if (!adapter._cleanupDriverStarted || !published.Contains("\"driver-started\""))
                throw new InvalidOperationException("A successful launch was not acknowledged.");
            launched = false;
            adapter.PublishDriverLaunch();
            if (!adapter._cleanupDriverStarted || !published.Contains("\"driver-retry-failed\""))
                throw new InvalidOperationException("A failed retry misreported an earlier launch.");
            foreach (var count in new[] { 0, 4, 350, 351, 432, 1000, 10000 })
            {
                var targets = Enumerable.Range(0, count).Select(id => new CleanupTarget
                {
                    Path = "private-fixture-" + id + ".log",
                    Rule = id % 3 == 0 ? CleanupRuleKind.ContainerChild : CleanupRuleKind.LogFile,
                    Kind = id % 3 == 0 ? CleanupTargetKind.Directory : CleanupTargetKind.File,
                    FileCount = 1,
                    DirectoryCount = id % 3 == 0 ? 1 : 0,
                    EstimatedBytes = 100,
                    Blocked = id % 10 == 1
                }).ToArray();
                var plan = new CleanupPlan("private-root", targets);
                var now = DateTime.UtcNow;
                var administrator = true;
                var gameRunning = false;
                CleanupPlan executed = null;
                var review = new CleanupReviewSession(_ => plan, path => path, () => administrator, () => gameRunning,
                    received => { executed = received; return new CleanupResult(); }, () => now);
                var receipt = review.Prepare(plan.GameRoot, review.Reset());
                adapter.PublishReview(receipt);
                var payload = new JavaScriptSerializer().DeserializeObject(published) as System.Collections.Generic.Dictionary<string, object>;
                var expected = new[] { "type", "token", "count", "blocked", "files", "directories", "bytes" };
                var eligible = targets.Count(t => !t.Blocked);
                if (published.Length > 180 || payload == null || !payload.Keys.OrderBy(x => x).SequenceEqual(expected.OrderBy(x => x)) ||
                    (int)payload["count"] != eligible || (int)payload["blocked"] != count - eligible ||
                    (int)payload["files"] != eligible || (int)payload["directories"] != targets.Count(t => !t.Blocked && t.Kind == CleanupTargetKind.Directory) ||
                    Convert.ToInt64(payload["bytes"]) != eligible * 100L || published.Contains("private"))
                    throw new InvalidOperationException("Cleanup summary did not retain aggregate counts in a constant-shaped payload.");
                if (eligible == 0)
                {
                    if (payload["token"] != null || review.Confirm(null, plan.GameRoot).Result != null)
                        throw new InvalidOperationException("An empty cleanup review became executable.");
                    continue;
                }

                if (review.Confirm(receipt.Token, plan.GameRoot).Result == null || !ReferenceEquals(executed, plan) ||
                    review.Confirm(receipt.Token, plan.GameRoot).Result != null)
                    throw new InvalidOperationException("Cleanup confirmation lost the full plan or allowed replay.");
                receipt = review.Prepare(plan.GameRoot, review.Reset());
                var staleRevision = review.Reset();
                review.Reset();
                if (review.Prepare(plan.GameRoot, staleRevision) != null ||
                    review.Confirm(receipt.Token, plan.GameRoot).Result != null)
                    throw new InvalidOperationException("Cancellation left the plan executable.");
                receipt = review.Prepare(plan.GameRoot, review.Reset());
                now = now.Add(SafeCleanupService.ReviewLifetime);
                if (review.Confirm(receipt.Token, plan.GameRoot).Rejection != CleanupConfirmation.Expired)
                    throw new InvalidOperationException("An expired confirmation left the plan executable.");
                receipt = review.Prepare(plan.GameRoot, review.Reset());
                administrator = false;
                if (review.Confirm(receipt.Token, plan.GameRoot).Rejection != CleanupConfirmation.ContextChanged)
                    throw new InvalidOperationException("A changed administrator context was accepted.");
                administrator = true;
                gameRunning = true;
                receipt = review.Prepare(plan.GameRoot, review.Reset());
                if (review.Confirm(receipt.Token, plan.GameRoot).Rejection != CleanupConfirmation.GameRunning)
                    throw new InvalidOperationException("A related process did not block confirmation.");
            }
        }
    }
}
