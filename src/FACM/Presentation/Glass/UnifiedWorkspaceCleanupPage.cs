using System;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using FACM.AppHost.Modules;
using FACM.Services;

namespace FACM.Presentation.Glass
{
    internal sealed partial class UnifiedWorkspaceForm
    {
        private UnifiedWorkspaceCleanupAdapter _cleanupAdapter;
        private CancellationTokenSource _storageCensusRequest;

        private UnifiedWorkspaceCleanupAdapter CleanupAdapter
        {
            get
            {
                if (_cleanupAdapter == null)
                    _cleanupAdapter = new UnifiedWorkspaceCleanupAdapter(
                        delegate { return CanPublishOnRoute("cleanup"); },
                        delegate(string json) { _browser.CoreWebView2.PostWebMessageAsJson(json); },
                        _settings, _cleanup,
                        delegate { return _ownerBall.TryRunToolA(); },
                        delegate { _ownerBall.ExitApplication(); });
                return _cleanupAdapter;
            }
        }

        internal void OpenUnifiedCleanupPage(bool pushHistory)
        {
            if (pushHistory) _navigation.Open("cleanup");
            _browser.Dock = DockStyle.Fill;
            ResizeForRoute(true);
            SyncWebNavigation();
            SyncUnifiedCleanupState();
        }

        internal void SyncUnifiedCleanupState() { CleanupAdapter.Sync(); }

        internal async void RefreshUnifiedStorageCensus()
        {
            if (!CanPublishOnRoute("cleanup")) return;
            CancelUnifiedStorageCensus();
            var request = new CancellationTokenSource();
            _storageCensusRequest = request;
            try
            {
                var snapshot = await Task.Run(() => StorageCensus.CaptureUi(request.Token), request.Token);
                if (!request.IsCancellationRequested && ReferenceEquals(_storageCensusRequest, request) &&
                    CanPublishOnRoute("cleanup"))
                    _browser.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(snapshot));
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                AppLog.Info("Storage census deferred: " + error.GetType().Name);
                if (ReferenceEquals(_storageCensusRequest, request) && CanPublishOnRoute("cleanup"))
                    _browser.CoreWebView2.PostWebMessageAsJson("{\"type\":\"storage-census\",\"unavailable\":true}");
            }
            finally
            {
                if (ReferenceEquals(_storageCensusRequest, request)) _storageCensusRequest = null;
                request.Dispose();
            }
        }

        internal async void PreviewUnifiedStorageCleanup()
        {
            if (!CanPublishOnRoute("cleanup")) return;
            await StorageManagementUi.OpenAsync(this, () => CanPublishOnRoute("cleanup"), false);
            if (CanPublishOnRoute("cleanup")) RefreshUnifiedStorageCensus();
        }

        internal void CancelUnifiedStorageCensus()
        {
            var request = _storageCensusRequest;
            _storageCensusRequest = null;
            if (request != null) request.Cancel();
        }
        internal void ResetCleanupPreview() { if (_cleanupAdapter != null) _cleanupAdapter.ResetPreview(); }
        internal void DetectUnifiedCleanupDirectory() { CleanupAdapter.DetectDirectory(); }
        internal void OpenUnifiedDriverRepair() { CleanupAdapter.OpenDriverRepair(); }
        internal void PreviewUnifiedCleanup() { CleanupAdapter.Preview(); }
        internal void ConfirmUnifiedCleanup(string token) { CleanupAdapter.Confirm(token); }
        internal void RestartUnifiedCleanupElevated() { CleanupAdapter.RestartElevated(); }
        private void PostUnifiedCleanupStatus(string status) { CleanupAdapter.PostStatus(status); }

        internal void SelectUnifiedCleanupDirectory()
        {
            if (!CanPublishOnRoute("cleanup") || CleanupAdapter.IsBusy || CleanupAdapter.IsExecuting)
                return;
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = CleanupRepairUiText.FolderDialog;
                var suggested = CleanupAdapter.SuggestedDirectory;
                if (!string.IsNullOrEmpty(suggested)) dialog.SelectedPath = suggested;
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    CleanupAdapter.SaveDirectory(dialog.SelectedPath);
            }
        }
    }
}
