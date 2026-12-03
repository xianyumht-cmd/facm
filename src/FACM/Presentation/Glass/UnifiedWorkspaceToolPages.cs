using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using FACM.League;
using FACM.Services;

namespace FACM.Presentation.Glass
{
    internal sealed partial class UnifiedWorkspaceForm
    {
        private UnifiedWorkspaceQuickToolsAdapter _quickToolsAdapter;
        private UnifiedWorkspaceSkinAdapter _skinAdapter;
        private CancellationTokenSource _startupDiagnosticRequest;

        private UnifiedWorkspaceQuickToolsAdapter QuickToolsAdapter
        {
            get
            {
                if (_quickToolsAdapter == null)
                    _quickToolsAdapter = new UnifiedWorkspaceQuickToolsAdapter(
                        delegate { return CanPublishOnRoute(LeagueHubNavigation.Efficiency) || CanPublishOnRoute(string.Empty); },
                        delegate(string json) { _browser.CoreWebView2.PostWebMessageAsJson(json); },
                        delegate { return LeagueHubUiBridge.UnifiedEfficiency; });
                return _quickToolsAdapter;
            }
        }

        private UnifiedWorkspaceSkinAdapter SkinAdapter
        {
            get
            {
                if (_skinAdapter == null)
                    _skinAdapter = new UnifiedWorkspaceSkinAdapter(
                        delegate { return Visible && _ready && !_closing && !IsDisposed && _browser.CoreWebView2 != null; },
                        delegate { return CanPublishOnRoute("appearance"); },
                        delegate(string json) { _browser.CoreWebView2.PostWebMessageAsJson(json); },
                        _settings);
                return _skinAdapter;
            }
        }

        internal void OpenQuickTools(bool pushHistory)
        {
            if (pushHistory) _navigation.Open(LeagueHubNavigation.Efficiency);
            _browser.Dock = DockStyle.Fill;
            ResizeForRoute(true);
            SyncWebNavigation();
            SyncQuickSettings();
            SyncRepairState();
        }

        internal void OpenQuickInsights() { QuickToolsAdapter.OpenInsights(); }
        internal void HandleQuickRoom(string message) { QuickToolsAdapter.HandleRoom(message); }
        internal void RefreshQuickInsights() { QuickToolsAdapter.RefreshInsights(); }
        internal void CancelQuickInsights() { if (_quickToolsAdapter != null) _quickToolsAdapter.CancelInsights(); }

        internal void ApplyQuickSetting(string request) { QuickToolsAdapter.Apply(request); }
        internal void SyncQuickSettings() { QuickToolsAdapter.Sync(); }
        internal void CloseQuickLobby() { QuickToolsAdapter.CloseLobby(); }
        internal void SaveQuickHotkeys(string json) { QuickToolsAdapter.SaveHotkeys(json); }

        internal void OpenClientStatus(bool pushHistory)
        {
            if (pushHistory) _navigation.Open("client-status");
            _browser.Dock = DockStyle.Fill;
            ResizeForRoute(true);
            SyncWebNavigation();
            SyncGameflowState();
            SyncStartupDiagnostic();
        }

        internal void SyncStartupDiagnostic()
        {
            if (CanPublishOnRoute("client-status") && _startupDiagnosticRequest == null)
                PostStartupDiagnostic(false, string.Empty);
        }

        internal async void CheckStartupDiagnostic()
        {
            if (!CanPublishOnRoute("client-status") || _startupDiagnosticRequest != null) return;
            using (var request = new CancellationTokenSource())
            {
                _startupDiagnosticRequest = request;
                try
                {
                    PostStartupDiagnostic(true, _ui.Get(UiTextKeys.LeagueStartupReading));
                    var module = LeagueHubUiBridge.UnifiedDashboard;
                    var snapshot = module == null ? new LeagueStartupProbeResult(LeagueStartupProbeOutcome.Unavailable) :
                        await module.ReadStartupDiagnosticAsync(request.Token);
                    if (_startupDiagnosticRequest != request || !CanPublishOnRoute("client-status")) return;
                    var result = new LeagueStartupDiagnosticUi(_ui, snapshot);
                    PostStartupDiagnostic(false, result.Summary, result.Rows);
                }
                catch (OperationCanceledException) when (request.IsCancellationRequested) { }
                catch (Exception exception)
                {
                    AppLog.Info("Unified workspace startup diagnosis skipped: " + exception.GetType().Name);
                    if (_startupDiagnosticRequest == request && CanPublishOnRoute("client-status"))
                        PostStartupDiagnostic(false, _ui.Get(UiTextKeys.LeagueStartupUnavailable));
                }
                finally
                {
                    if (_startupDiagnosticRequest == request) _startupDiagnosticRequest = null;
                }
            }
        }

        internal void CancelStartupDiagnostic()
        {
            var request = _startupDiagnosticRequest;
            _startupDiagnosticRequest = null;
            request?.Cancel();
        }

        private void PostStartupDiagnostic(bool busy, string summary, IReadOnlyList<string> rows = null)
        {
            try
            {
                _browser.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new
                {
                    type = "startup-diagnostic",
                    action = _ui.Get(UiTextKeys.LeagueStartupRun),
                    busy,
                    summary,
                    rows = rows ?? Array.Empty<string>()
                }));
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is COMException)
            {
                AppLog.Info("Unified workspace startup diagnosis publication skipped: " + exception.GetType().Name);
            }
        }

        internal void OpenAppearance(bool pushHistory)
        {
            if (pushHistory) _navigation.Open("appearance");
            _browser.Dock = DockStyle.Fill;
            ResizeForRoute(true);
            SyncWebNavigation();
            SyncThemeOptions();
            SyncUnifiedPetOptions();
        }

        internal void ApplyTheme(string id) { SkinAdapter.Apply(id); }
        private void SyncThemeOptions(bool applied = false) { SkinAdapter.Sync(applied); }
    }
}
