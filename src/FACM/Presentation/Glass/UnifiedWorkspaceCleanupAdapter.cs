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
        private readonly Action _runDriver;
        private readonly Action _exit;
        private CleanupPlan _cleanupPreview;
        private bool _cleanupReviewVisible;
        private string _cleanupReviewToken;
        private DateTime _cleanupReviewExpiresUtc;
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
            AppSettings settings, CleanupModule cleanup, Action runDriver, Action exit)
        {
            _canPublish = canPublish ?? throw new ArgumentNullException(nameof(canPublish));
            _publish = publish ?? throw new ArgumentNullException(nameof(publish));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _cleanup = cleanup ?? throw new ArgumentNullException(nameof(cleanup));
            _runDriver = runDriver ?? throw new ArgumentNullException(nameof(runDriver));
            _exit = exit ?? throw new ArgumentNullException(nameof(exit));
        }

        internal void Sync()
        {
            if (!_canPublish()) return;
            var valid = !string.IsNullOrWhiteSpace(_settings.GamePath) && _cleanup.IsValidGameRoot(_settings.GamePath);
            _publish(new JavaScriptSerializer().Serialize(new
            {
                type = "cleanup-state",
                configured = _cleanup.IsConfigured,
                path = valid ? _settings.GamePath : null,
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
            _cleanupGeneration++;
            _cleanupPreview = null;
            _cleanupReviewVisible = false;
            _cleanupReviewToken = null;
            _cleanupReviewExpiresUtc = DateTime.MinValue;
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
            try
            {
                _runDriver();
                _cleanupDriverStarted = true;
                PostStatus("driver-started");
            }
            catch (Exception exception)
            {
                AppLog.Info("Unified driver repair launch failed: " + exception.GetType().Name);
                PostStatus("failed");
            }
            Sync();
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
                var plan = await Task.Run(() => _cleanup.CreatePlan(root));
                if (!_canPublish() || _cleanupGeneration != generation) return;
                if (plan == null)
                {
                    AppLog.Info("Unified cleanup preview unavailable: missing plan");
                    PostStatus("failed"); return;
                }
                var summary = plan.Summary;
                AppLog.Info("Cleanup scan completed; eligible=" + summary.EligibleCount + "; protected=" +
                    summary.ProtectedCount + "; files=" + summary.FileCount + "; directories=" + summary.DirectoryCount +
                    "; bytes=" + summary.EstimatedBytes);
                PublishReview(plan);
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
            var plan = ConsumeReview(token);
            if (plan == null)
            {
                RejectConfirmation("preview-expired"); return;
            }
            if (!_cleanup.IsAdministrator || !_cleanup.MatchesSelection(plan, _settings.GamePath))
            {
                RejectConfirmation("context-changed"); return;
            }
            var running = _cleanup.GetRunningRelatedProcesses();
            if (running != null && running.Count > 0)
            {
                RejectConfirmation("game-running"); return;
            }
            _cleanupBusy = true;
            _cleanupExecuting = true;
            PostStatus("deleting");
            Sync();
            try
            {
                var result = await Task.Run(() => _cleanup.Execute(plan));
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

        private void PublishReview(CleanupPlan plan)
        {
            var summary = plan.Summary;
            var token = summary.EligibleCount > 0 ? Guid.NewGuid().ToString("N") : null;
            var message = new JavaScriptSerializer().Serialize(new
            {
                type = "cleanup-preview",
                token,
                count = summary.EligibleCount,
                blocked = summary.ProtectedCount,
                files = summary.FileCount,
                directories = summary.DirectoryCount,
                bytes = summary.EstimatedBytes
            });
            _cleanupPreview = token != null ? plan : null;
            _cleanupReviewVisible = true;
            _cleanupReviewToken = token;
            _cleanupReviewExpiresUtc = DateTime.UtcNow.Add(SafeCleanupService.ReviewLifetime);
            _publish(message);
        }

        private CleanupPlan ConsumeReview(string token)
        {
            var plan = IsValidReviewToken(token, _cleanupReviewToken, _cleanupReviewExpiresUtc)
                ? _cleanupPreview : null;
            ResetPreview();
            return plan;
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
            var token = Guid.NewGuid().ToString("N");
            if (!IsValidReviewToken(token, token, DateTime.UtcNow.AddSeconds(5)) ||
                IsValidReviewToken(token, "different", DateTime.UtcNow.AddSeconds(5)) ||
                IsValidReviewToken(token, token, DateTime.UtcNow.AddSeconds(-1)) ||
                IsValidReviewToken("short", "short", DateTime.UtcNow.AddSeconds(5)))
                throw new InvalidOperationException("Cleanup one-use confirmation token bounds changed.");

            string published = null;
            var adapter = new UnifiedWorkspaceCleanupAdapter(() => true, value => published = value,
                new AppSettings(), new CleanupModule(), () => { }, () => { });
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
                adapter.PublishReview(plan);
                var payload = new JavaScriptSerializer().DeserializeObject(published) as System.Collections.Generic.Dictionary<string, object>;
                var expected = new[] { "type", "token", "count", "blocked", "files", "directories", "bytes" };
                var eligible = targets.Count(t => !t.Blocked);
                if (published.Length > 180 || payload == null || !payload.Keys.OrderBy(x => x).SequenceEqual(expected.OrderBy(x => x)) ||
                    (int)payload["count"] != eligible || (int)payload["blocked"] != count - eligible ||
                    (int)payload["files"] != eligible || (int)payload["directories"] != targets.Count(t => !t.Blocked && t.Kind == CleanupTargetKind.Directory) ||
                    Convert.ToInt64(payload["bytes"]) != eligible * 100L || published.Contains("private"))
                    throw new InvalidOperationException("Cleanup summary did not retain aggregate counts in a constant-shaped payload.");
                var reviewToken = adapter._cleanupReviewToken;
                if (eligible == 0)
                {
                    if (payload["token"] != null || adapter._cleanupPreview != null || adapter.ConsumeReview(null) != null)
                        throw new InvalidOperationException("An empty cleanup review became executable.");
                    continue;
                }

                if (!ReferenceEquals(adapter.ConsumeReview(reviewToken), plan) || adapter.ConsumeReview(reviewToken) != null)
                    throw new InvalidOperationException("Cleanup confirmation lost the full plan or allowed replay.");
                adapter.PublishReview(plan);
                var canceledToken = adapter._cleanupReviewToken;
                adapter.ResetPreview();
                if (adapter.ConsumeReview(canceledToken) != null)
                    throw new InvalidOperationException("Cancellation left the plan executable.");
                adapter.PublishReview(plan);
                adapter._cleanupReviewExpiresUtc = DateTime.UtcNow.AddSeconds(-1);
                if (adapter.ConsumeReview(adapter._cleanupReviewToken) != null)
                    throw new InvalidOperationException("An expired confirmation left the plan executable.");
            }
        }

        private static bool IsValidReviewToken(string token, string expected, DateTime expiresUtc)
        {
            return !string.IsNullOrEmpty(token) && token.Length == 32 &&
                string.Equals(token, expected, StringComparison.Ordinal) && DateTime.UtcNow < expiresUtc;
        }
    }
}
