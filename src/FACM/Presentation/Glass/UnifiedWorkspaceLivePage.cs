using System;
using System.Globalization;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using FACM.League;
using FACM.Services;

namespace FACM.Presentation.Glass
{
    internal sealed partial class UnifiedWorkspaceForm
    {
        private UnifiedWorkspaceLiveAdapter _liveAdapter;
        private LeagueHighlightCapture _observedHighlights;

        private UnifiedWorkspaceLiveAdapter LiveAdapter
        {
            get
            {
                if (_liveAdapter == null)
                    _liveAdapter = new UnifiedWorkspaceLiveAdapter(
                        delegate { return CanPublishOnRoute(LeagueHubNavigation.Live); },
                        delegate(string json) { _browser.CoreWebView2.PostWebMessageAsJson(json); });
                return _liveAdapter;
            }
        }

        internal void OpenLivePage(bool pushHistory)
        {
            if (pushHistory) _navigation.Open(LeagueHubNavigation.Live);
            _browser.Dock = DockStyle.Fill;
            ResizeForRoute(true);
            SyncWebNavigation();
            if (_ready) StartLiveRead(false);
        }

        internal void ReopenRuntimeCompanion()
        {
            if (!CanPublishOnRoute(LeagueHubNavigation.Live)) return;
            bool opened = false;
            try { opened = LeagueHubUiBridge.TryReopenRuntimeCompanion(); }
            catch (Exception exception)
            {
                FACM.Services.AppLog.Info("Runtime Companion manual open failed: " + exception.GetType().Name);
            }
            if (CanPublishOnRoute(LeagueHubNavigation.Live))
                _browser.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new
                { type = "companion-reopen-result", opened }));
        }

        internal void StartLiveRead(bool includeSgp)
        {
            var module = LeagueHubUiBridge.UnifiedLive;
            LiveAdapter.Start(module, includeSgp);
            WatchHighlights(CanPublishOnRoute(LeagueHubNavigation.Live) ? module?.Highlights : null);
            PublishHighlightStatus();
        }

        internal static bool RecognizesHighlightCommand(string message) => message == "live-highlight-stop" || message == "live-highlight-folder" ||
            TryHighlightOptions(message, out _);

        private static bool TryHighlightOptions(string message, out LeagueHighlightOptions options)
        {
            options = 0;
            const string prefix = "live-highlight-arm:";
            if (message == null || message.Length > prefix.Length + 2 || !message.StartsWith(prefix, StringComparison.Ordinal) ||
                !int.TryParse(message.Substring(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return false;
            options = (LeagueHighlightOptions)value;
            return LeagueHighlightEvents.Valid(options);
        }

        internal void HandleHighlightCommand(string message)
        {
            var capture = LeagueHubUiBridge.UnifiedLive?.Highlights;
            if (capture == null || !CanPublishOnRoute(LeagueHubNavigation.Live)) return;
            if (message == "live-highlight-stop") capture.Stop();
            else if (message == "live-highlight-folder") capture.OpenDirectory();
            else if (TryHighlightOptions(message, out var options)) capture.Arm(options);
            PublishHighlightStatus();
        }

        private void WatchHighlights(LeagueHighlightCapture capture)
        {
            if (ReferenceEquals(_observedHighlights, capture)) return;
            if (_observedHighlights != null) _observedHighlights.StateChanged -= HighlightStateChanged;
            _observedHighlights = capture;
            if (capture != null) capture.StateChanged += HighlightStateChanged;
        }

        private void HighlightStateChanged() { DispatchObservationOnUi(PublishHighlightStatus); }

        private void PublishHighlightStatus()
        {
            if (_observedHighlights == null || !CanPublishOnRoute(LeagueHubNavigation.Live)) return;
            var current = _observedHighlights.Current;
            _browser.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new {
                type = "highlight-status", current.Status, current.Running, current.Saved,
                current.SavedPictures, current.SavedClips, current.Skipped, current.LastResourceSummary,
                LastSkip = current.LastSkipTextKey == null ? null : UiTextRuntime.Text(current.LastSkipTextKey) }));
        }

        internal void CancelLiveRead()
        {
            WatchHighlights(null);
            if (_liveAdapter != null) _liveAdapter.Cancel();
        }
    }
}
