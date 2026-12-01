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
        private const int DetailedPreviewLimit = 350;

        private readonly Func<bool> _canPublish;
        private readonly Action<string> _publish;
        private readonly AppSettings _settings;
        private readonly CleanupModule _cleanup;
        private readonly Action _runDriver;
        private readonly Action _exit;
        private CleanupPlan _cleanupPreview;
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
                previewActive = !string.IsNullOrEmpty(_cleanupReviewToken),
                driverStarted = _cleanupDriverStarted
            }));
        }

        internal void ResetPreview()
        {
            _cleanupGeneration++;
            _cleanupPreview = null;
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
            if (_cleanupBusy && _cleanupExecuting) return;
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
                var scan = await Task.Run(() =>
                {
                    var original = _cleanup.CreatePlan(root);
                    if (original?.Targets == null) return null;
                    var scoped = ResolveReviewPlan(original, out var logsOnly);
                    return new { Plan = scoped, LogsOnly = logsOnly, Excluded = original.Targets.Count - scoped.Targets.Count };
                });
                if (!_canPublish() || _cleanupGeneration != generation) return;
                if (scan == null)
                {
                    AppLog.Info("Unified cleanup preview unavailable: missing plan");
                    PostStatus("failed"); return;
                }
                var plan = scan.Plan;
                if (scan.LogsOnly)
                    AppLog.Info("Unified cleanup scan; stage=review; scanned=" + (plan.Targets.Count + scan.Excluded) +
                        "; eligible=" + (plan.Targets.Count - plan.BlockedCount) + "; protected=" + plan.BlockedCount +
                        "; excluded=" + scan.Excluded + "; bytes=" + plan.EstimatedBytes);
                if (plan.Targets.Count == plan.BlockedCount)
                {
                    if (scan.LogsOnly) AppLog.Info("Unified cleanup scan; stage=review; reason=no-log-targets");
                    PostStatus(scan.LogsOnly ? "no-log-targets" : "no-targets"); return;
                }
                PublishReview(plan, scan.LogsOnly, scan.Excluded);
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
            if (!_cleanup.IsAdministrator || !_cleanup.IsValidGameRoot(_settings.GamePath) ||
                !string.Equals(_cleanup.ResolveGameRoot(_settings.GamePath), plan.GameRoot,
                    StringComparison.OrdinalIgnoreCase))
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
                        failures = result.Failures.Count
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

        private static CleanupPlan ResolveReviewPlan(CleanupPlan original, out bool logsOnly)
        {
            logsOnly = original.Targets.Count > DetailedPreviewLimit;
            if (!logsOnly) return original;
            // An oversized inventory may include directories outside ordinary log maintenance.
            var logs = original.Targets.Where(target => target.Rule == CleanupRuleKind.LogFile &&
                target.Kind == CleanupTargetKind.File).ToArray();
            var eligible = logs.Where(target => !target.Blocked).ToArray();
            return new CleanupPlan
            {
                GameRoot = original.GameRoot,
                Targets = logs,
                BlockedCount = logs.Length - eligible.Length,
                FileCount = eligible.Sum(target => target.FileCount),
                EstimatedBytes = eligible.Sum(target => target.EstimatedBytes)
            };
        }

        private void PublishReview(CleanupPlan plan, bool logsOnly, int excluded)
        {
            var token = Guid.NewGuid().ToString("N");
            var message = new JavaScriptSerializer().Serialize(new
            {
                type = "cleanup-preview",
                token,
                root = plan.GameRoot,
                count = plan.Targets.Count - plan.BlockedCount,
                blocked = plan.BlockedCount,
                files = plan.FileCount,
                directories = plan.DirectoryCount,
                bytes = plan.EstimatedBytes,
                logsOnly,
                excluded,
                targets = logsOnly ? null : plan.Targets.Select(target => new
                {
                    path = target.Path,
                    group = target.Group,
                    blocked = target.Blocked,
                    detail = target.Detail,
                    bytes = target.EstimatedBytes,
                    files = target.FileCount
                }).ToArray()
            });
            _cleanupPreview = plan;
            _cleanupReviewToken = token;
            _cleanupReviewExpiresUtc = DateTime.UtcNow.AddMinutes(2);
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

            var targets = Enumerable.Range(0, 430).Select(id => new CleanupTarget
            {
                Path = "fixture-" + id + ".log",
                Rule = CleanupRuleKind.LogFile,
                Kind = CleanupTargetKind.File,
                FileCount = 1,
                EstimatedBytes = 100,
                Blocked = id == 0
            }).Concat(new[]
            {
                new CleanupTarget { Rule = CleanupRuleKind.ContainerChild, Kind = CleanupTargetKind.Directory },
                new CleanupTarget { Rule = CleanupRuleKind.LogFile, Kind = CleanupTargetKind.Directory }
            }).ToArray();
            var small = new CleanupPlan { GameRoot = "fixture-root", Targets = targets.Take(DetailedPreviewLimit).ToArray() };
            if (!ReferenceEquals(ResolveReviewPlan(small, out var smallLogsOnly), small) || smallLogsOnly)
                throw new InvalidOperationException("A bounded scan must retain its complete detailed review.");
            var empty = new CleanupPlan { GameRoot = "fixture-root", Targets = Array.Empty<CleanupTarget>() };
            if (!ReferenceEquals(ResolveReviewPlan(empty, out var emptyLogsOnly), empty) || emptyLogsOnly)
                throw new InvalidOperationException("An empty scan must stay empty.");
            var firstLarge = new CleanupPlan { GameRoot = "fixture-root", Targets = targets.Take(DetailedPreviewLimit + 1).ToArray() };
            if (ResolveReviewPlan(firstLarge, out var firstLargeLogsOnly).FileCount != DetailedPreviewLimit || !firstLargeLogsOnly)
                throw new InvalidOperationException("The first oversized scan must include all eligible logs.");
            var outside = new CleanupPlan { GameRoot = "fixture-root",
                Targets = Enumerable.Repeat(targets[targets.Length - 1], DetailedPreviewLimit).Append(targets[0]).ToArray() };
            var protectedOnly = ResolveReviewPlan(outside, out var protectedOnlyLogs);
            if (!protectedOnlyLogs || protectedOnly.Targets.Count != 1 || protectedOnly.BlockedCount != 1 ||
                protectedOnly.FileCount != 0 || protectedOnly.EstimatedBytes != 0)
                throw new InvalidOperationException("An oversized scan with only protected logs must have zero eligible files.");

            var plan = ResolveReviewPlan(new CleanupPlan { GameRoot = "fixture-root", Targets = targets }, out var logsOnly);
            if (!logsOnly || plan.Targets.Count != 430 || plan.BlockedCount != 1 || plan.FileCount != 429 ||
                plan.EstimatedBytes != 42900 || plan.Targets.Any(target => target.Rule != CleanupRuleKind.LogFile ||
                    target.Kind != CleanupTargetKind.File))
                throw new InvalidOperationException("Large cleanup preview truncated or expanded the reviewed log scope.");
            string published = null;
            var adapter = new UnifiedWorkspaceCleanupAdapter(() => true, value => published = value,
                new AppSettings(), new CleanupModule(), () => { }, () => { });
            adapter.PublishReview(plan, true, targets.Length - plan.Targets.Count);
            var canceledToken = adapter._cleanupReviewToken;
            adapter.ResetPreview();
            if (adapter.ConsumeReview(canceledToken) != null)
                throw new InvalidOperationException("Cancellation left a large log preview executable.");
            adapter.PublishReview(plan, true, targets.Length - plan.Targets.Count);
            var reviewToken = adapter._cleanupReviewToken;
            if (published == null || published.Length > 450 || published.Contains(".log") ||
                !published.Contains("\"logsOnly\":true") || !published.Contains("\"excluded\":2") ||
                !ReferenceEquals(adapter.ConsumeReview(reviewToken), plan) || adapter.ConsumeReview(reviewToken) != null)
                throw new InvalidOperationException("Large log preview must bind the complete scope to a bounded one-use review.");
        }

        private static bool IsValidReviewToken(string token, string expected, DateTime expiresUtc)
        {
            return !string.IsNullOrEmpty(token) && token.Length == 32 &&
                string.Equals(token, expected, StringComparison.Ordinal) && DateTime.UtcNow < expiresUtc;
        }
    }
}
