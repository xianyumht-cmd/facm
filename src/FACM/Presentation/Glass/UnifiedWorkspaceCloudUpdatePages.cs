using System;
using System.Threading;
using System.Windows.Forms;
using FACM.Online;
using FACM.Services;

namespace FACM.Presentation.Glass
{
    internal sealed partial class UnifiedWorkspaceForm
    {
        private UnifiedWorkspaceCloudSyncAdapter _cloudAdapter;
        private UnifiedWorkspaceOnlineAdapter _onlineAdapter;
        private bool _dismissAfterOnlineCancel;

        private UnifiedWorkspaceCloudSyncAdapter CloudAdapter
        {
            get
            {
                if (_cloudAdapter == null)
                    _cloudAdapter = new UnifiedWorkspaceCloudSyncAdapter(
                        delegate { return CanPublishOnRoute("cloud-sync"); },
                        delegate(string json) { _browser.CoreWebView2.PostWebMessageAsJson(json); },
                        DispatchObservationOnUi, _settings, _ui);
                return _cloudAdapter;
            }
        }

        private UnifiedWorkspaceOnlineAdapter OnlineAdapter
        {
            get
            {
                if (_onlineAdapter == null)
                    _onlineAdapter = new UnifiedWorkspaceOnlineAdapter(
                        delegate { return CanPublishOnRoute("updates"); },
                        delegate(string json) { _browser.CoreWebView2.PostWebMessageAsJson(json); },
                        delegate(CancellationToken token) { return _ownerBall.FetchUnifiedOnlineSnapshotAsync(token); },
                        delegate { return _ownerBall.UnifiedOnlineCenterAvailable; },
                        delegate { _ownerBall.ExitApplication(); }, _settings,
                        OnOnlineInstallSettled);
                return _onlineAdapter;
            }
        }

        internal bool RequiresForcedOnlineUpdate { get { return _onlineAdapter != null && _onlineAdapter.RequiresForce; } }
        private bool OnlineInstalling { get { return _onlineAdapter != null && _onlineAdapter.IsInstalling; } }

        internal static bool IsRouteAllowedDuringForcedUpdate(bool forced, string route)
        {
            return !forced || string.Equals(route, "updates", StringComparison.Ordinal);
        }

        internal void PresentOnlineSnapshot(OnlineSnapshot snapshot, bool forceMode, bool automaticPrompt)
        {
            if (IsDisposed || _closing || OnlineInstalling) return;
            if (_navigation.Current != "updates") OpenNativeRoute("updates", true);
            OnlineAdapter.Present(snapshot, forceMode, automaticPrompt);
        }

        internal void ExitForcedOnline() { if (_onlineAdapter != null) _onlineAdapter.ExitForced(); }

        internal void RequestCloseFromWeb()
        {
            if (RequiresForcedOnlineUpdate) { ExitForcedOnline(); return; }
            if (OnlineInstalling)
            {
                _dismissAfterOnlineCancel = true;
                CancelOnlineInstallation();
                return;
            }
            Dismiss();
        }

        private void OnOnlineInstallSettled()
        {
            if (!_dismissAfterOnlineCancel) return;
            _dismissAfterOnlineCancel = false;
            if (!IsDisposed && !_closing) Dismiss();
        }
        internal void OpenOnlineAnnouncementLink() { OnlineAdapter.OpenAnnouncementLink(); }

        private bool DispatchObservationOnUi(Action work)
        {
            if (IsDisposed || _closing || !IsHandleCreated) return false;
            // Always defer, including UI-thread service events, to avoid reentrant
            // rendering and let multiple changes share a single state publication.
            try { BeginInvoke(work); return true; }
            catch (InvalidOperationException) { return false; }
        }

        private void UnhookCloudEvents() { if (_cloudAdapter != null) _cloudAdapter.Unhook(); }

        internal void OpenCloudPage(bool pushHistory)
        {
            if (pushHistory) _navigation.Open("cloud-sync");
            _browser.Dock = DockStyle.Fill;
            ResizeForRoute(true);
            SyncWebNavigation();
            SyncCloudState();
        }

        internal void SyncCloudState()
        {
            if (!CanPublishOnRoute("cloud-sync")) return;
            // Also invoked by the shard's Ready path after a hidden or not-yet-ready
            // workspace becomes visible, so a suspended page can reattach correctly.
            CloudAdapter.Hook();
            CloudAdapter.Sync();
        }
        internal void ApplyCloudToggle(string request) { CloudAdapter.Toggle(request); }
        internal void PublishCloudGameProfile() { CloudAdapter.PublishGameProfile(); }
        internal void ResolveCloudConflict() { CloudAdapter.ResolveConflict(); }
        internal void LeaveCloudPage() { if (_cloudAdapter != null) _cloudAdapter.Leave(); }

        internal void OpenUpdatesPage(bool pushHistory)
        {
            if (pushHistory) _navigation.Open("updates");
            _browser.Dock = DockStyle.Fill;
            ResizeForRoute(true);
            SyncWebNavigation();
            if (_ready) StartOnlineRead();
        }

        internal void SyncOnlineInitialState() { OnlineAdapter.SyncInitialState(); }
        internal void StartOnlineRead() { OnlineAdapter.StartRead(); }
        internal void ApplyOnlineAutoSetting(string setting) { OnlineAdapter.ApplyAutoSetting(setting); }
        internal void BeginOnlineInstallation() { OnlineAdapter.Install(); }
        internal void CancelOnlineInstallation() { if (_onlineAdapter != null) _onlineAdapter.CancelInstallation(); }
        internal void CancelOnlineRead() { if (_onlineAdapter != null) _onlineAdapter.CancelRead(); }
    }
}
