using System.Linq;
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
        private bool _fieldDiagnosticBusy;
        private bool _draftConsentPending;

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

        internal void ApplyQuickSetting(string request)
        {
            var refreshPreview = CanPublishOnRoute(LeagueHubNavigation.Efficiency);
            if (QuickToolsAdapter.Apply(request) && refreshPreview)
                SyncAutomationPresets(previewOnly: true);
        }
        internal void SyncQuickSettings()
        {
            QuickToolsAdapter.Sync();
            SyncAutomationPresets();
        }

        private void SyncAutomationPresets(string result = "", bool previewOnly = false)
        {
            if (!CanPublishOnRoute(LeagueHubNavigation.Efficiency, previewOnly ? null : string.Empty)) return;
            var module = LeagueHubUiBridge.UnifiedEfficiency;
            if (module == null) return;
            var rows = LeagueAutomationPresets.Keys.Select(module.PreviewAutomationPreset)
                .Where(choice => choice != null).Select(choice => new
                {
                    key = choice.Key, name = choice.Name, changed = choice.Changed,
                    preview = LeagueAutomationPresets.Describe(choice)
                }).ToArray();
            var current = module.AutomationPresetName;
            object payload = previewOnly
                ? (object)new { type = "automation-presets", current, rows, previewOnly }
                : new { type = "automation-presets", current, rows, result };
            _browser.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(payload));
        }

        internal void ApplyAutomationPreset(string key)
        {
            if (!CanPublishOnRoute(LeagueHubNavigation.Efficiency) || HasActiveCleanup || OnlineInstalling) return;
            var module = LeagueHubUiBridge.UnifiedEfficiency;
            if (module == null || Array.IndexOf(LeagueAutomationPresets.Keys, key) < 0) return;
            var result = module.ApplyAutomationPreset(key, preview =>
                MessageBox.Show(this, LeagueAutomationPresets.Confirmation + Environment.NewLine +
                    LeagueAutomationPresets.Describe(preview), UiTextRuntime.Text(UiTextKeys.AutomationPresetApply), MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes &&
                CanPublishOnRoute(LeagueHubNavigation.Efficiency) && !RequiresForcedOnlineUpdate &&
                !HasActiveCleanup && !OnlineInstalling);
            SyncQuickSettings();
            SyncRepairState();
            SyncAutomationPresets(result);
        }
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
            PostFieldDiagnostic(string.Empty);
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

        internal async void ExportFieldDiagnostic()
        {
            if (!CanPublishOnRoute("client-status") || _fieldDiagnosticBusy) return;
            _fieldDiagnosticBusy = true;
            PostFieldDiagnostic(_ui.Get(UiTextKeys.LeagueFieldCapturePending));
            var message = UiTextKeys.LeagueFieldCaptureFailed;
            try
            {
                var report = await DiagnosticsShellAction.ExportFieldAsync();
                if (report == null)
                {
                    message = UiTextKeys.LeagueFieldCapturePending;
                    return;
                }
                if (CanPublishOnRoute("client-status"))
                    DiagnosticsShellAction.RevealInExplorer(report.BundlePath);
                message = UiTextKeys.LeagueFieldCaptureSaved;
            }
            catch (Exception exception)
            {
                AppLog.Info("League field evidence export failed: " + exception.GetType().Name);
            }
            finally
            {
                _fieldDiagnosticBusy = false;
                PostFieldDiagnostic(_ui.Get(message));
            }
        }

        private void PostFieldDiagnostic(string summary)
        {
            if (!CanPublishOnRoute("client-status")) return;
            try
            {
                _browser.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new
                {
                    type = "field-diagnostic",
                    action = _ui.Get(UiTextKeys.LeagueFieldCaptureRun),
                    busy = _fieldDiagnosticBusy,
                    summary,
                    collectionBusy = _draftConsentPending,
                    collectionEnabled = LeagueHubUiBridge.UnifiedDashboard?.DraftEvidenceEnabled == true,
                    collectionAction = _ui.Get(LeagueHubUiBridge.UnifiedDashboard?.DraftEvidenceEnabled == true
                        ? UiTextKeys.LeagueDraftEvidenceStop : UiTextKeys.LeagueDraftEvidenceStart)
                }));
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is COMException)
            {
                AppLog.Info("Unified workspace field evidence publication skipped: " + exception.GetType().Name);
            }
        }

        internal void ToggleDraftEvidence()
        {
            var dashboard = LeagueHubUiBridge.UnifiedDashboard;
            if (dashboard == null || !CanPublishOnRoute("client-status") || _draftConsentPending) return;
            if (dashboard.DraftEvidenceEnabled)
            {
                dashboard.DisableDraftEvidence();
                PostFieldDiagnostic(string.Empty);
                return;
            }
            _draftConsentPending = true;
            try { BeginInvoke(new Action(ConfirmDraftEvidenceAsync)); }
            catch (InvalidOperationException) { _draftConsentPending = false; }
        }

        private async void ConfirmDraftEvidenceAsync()
        {
            var message = string.Empty;
            try
            {
                if (!CanPublishOnRoute("client-status")) return;
                if (MessageBox.Show(this, _ui.Get(UiTextKeys.LeagueDraftEvidenceConsent),
                    _ui.Get(UiTextKeys.LeagueDraftEvidenceStart), MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes ||
                    !CanPublishOnRoute("client-status")) return;
                var dashboard = LeagueHubUiBridge.UnifiedDashboard;
                if (dashboard == null || !await dashboard.EnableDraftEvidenceAsync())
                    message = _ui.Get(UiTextKeys.LeagueDraftEvidenceUnavailable);
            }
            catch (Exception exception)
            {
                AppLog.Info("Draft evidence consent unavailable: " + exception.GetType().Name);
                message = _ui.Get(UiTextKeys.LeagueDraftEvidenceUnavailable);
            }
            finally
            {
                _draftConsentPending = false;
                PostFieldDiagnostic(message);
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
