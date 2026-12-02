using System;
using System.Globalization;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using FACM.League;

namespace FACM.Presentation.Glass
{
    internal sealed partial class UnifiedWorkspaceForm
    {
        private UnifiedWorkspaceLiveAdapter _liveAdapter;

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

        internal void StartLiveRead(bool includeSgp)
        {
            var module = LeagueHubUiBridge.UnifiedLive;
            LiveAdapter.Start(module, includeSgp);
            if (module?.Highlights != null && CanPublishOnRoute(LeagueHubNavigation.Live)) PublishHighlightStatus(module.Highlights);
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
            PublishHighlightStatus(capture);
        }

        private void PublishHighlightStatus(LeagueHighlightCapture capture)
        {
            var current = capture.Current;
            _browser.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new {
                type = "highlight-status", current.Status, current.Running, current.Saved, current.Skipped }));
        }

        internal void CancelLiveRead()
        {
            if (_liveAdapter != null) _liveAdapter.Cancel();
        }
    }
}
