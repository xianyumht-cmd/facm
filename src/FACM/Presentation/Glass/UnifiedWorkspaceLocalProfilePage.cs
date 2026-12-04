using System;
using System.Windows.Forms;
using FACM.League;
using FACM.Services;
using System.Web.Script.Serialization;

namespace FACM.Presentation.Glass
{
    internal sealed partial class UnifiedWorkspaceForm
    {
        private UnifiedWorkspaceProfileAdapter _profileAdapter;
        private LocalEscSyncService _localEscObserver;
        private Action _localEscChanged;
        private bool _localEscActionBusy;

        private UnifiedWorkspaceProfileAdapter ProfileAdapter
        {
            get
            {
                if (_profileAdapter == null)
                    _profileAdapter = new UnifiedWorkspaceProfileAdapter(
                        delegate { return CanPublishOnRoute(LeagueHubNavigation.Profile); },
                        delegate(string json) { _browser.CoreWebView2.PostWebMessageAsJson(json); },
                        DispatchObservationOnUi, SyncLocalProfile);
                return _profileAdapter;
            }
        }

        internal void UnhookLocalStats()
        {
            if (_profileAdapter != null) _profileAdapter.Stop();
            if (_localEscObserver != null && _localEscChanged != null)
                _localEscObserver.Changed -= _localEscChanged;
            _localEscObserver = null;
            _localEscChanged = null;
        }

        internal void OpenLocalProfilePage(bool pushHistory)
        {
            if (pushHistory) _navigation.Open(LeagueHubNavigation.Profile);
            _browser.Dock = DockStyle.Fill;
            ResizeForRoute(true);
            SyncWebNavigation();
            SyncLocalProfile();
        }

        internal void SyncLocalProfile()
        {
            if (!CanPublishOnRoute(LeagueHubNavigation.Profile)) return;
            ProfileAdapter.Sync(LeagueHubUiBridge.UnifiedPersonalStats, _settings.LocalOnlyMode);
            SyncLocalEsc();
        }

        private void SyncLocalEsc()
        {
            if (!CanPublishOnRoute(LeagueHubNavigation.Profile)) return;
            try
            {
                var service = LocalEscSyncService.Current;
                if (!ReferenceEquals(_localEscObserver, service))
                {
                    if (_localEscObserver != null && _localEscChanged != null)
                        _localEscObserver.Changed -= _localEscChanged;
                    _localEscObserver = service;
                    _localEscChanged = null;
                    if (service != null)
                    {
                        Action changed = null;
                        changed = () => DispatchObservationOnUi(() =>
                        {
                            if (ReferenceEquals(_localEscChanged, changed)) SyncLocalEsc();
                        });
                        _localEscChanged = changed;
                        service.Changed += changed;
                    }
                }
                var snapshot = service == null ? (object)new { type = "local-esc-state", unavailable = true } :
                    service.Snapshot();
                _browser.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(snapshot));
            }
            catch (Exception error)
            { AppLog.Info("Local ESC state publication deferred: " + error.GetType().Name); }
        }

        internal async void HandleLocalEscAction(string message)
        {
            if (!CanPublishOnRoute(LeagueHubNavigation.Profile) || _localEscActionBusy) return;
            var service = LocalEscSyncService.Current;
            if (service == null) { SyncLocalEsc(); return; }
            if (message == "local-esc-auto:true" || message == "local-esc-auto:false")
            {
                service.SetEnabled(message == "local-esc-auto:true");
                SyncLocalEsc();
                return;
            }
            if (message != "local-esc-save" && message != "local-esc-apply") return;
            _localEscActionBusy = true;
            try { await service.ExecuteAsync(message == "local-esc-save"); }
            finally
            {
                _localEscActionBusy = false;
                SyncLocalEsc();
            }
        }
    }
}
