using System.Windows.Forms;
using FACM.League;

namespace FACM.Presentation.Glass
{
    internal sealed partial class UnifiedWorkspaceForm
    {
        private UnifiedWorkspaceMayhemAdapter _mayhemAdapter;
        private UnifiedWorkspaceRecommendationAdapter _recommendationAdapter;

        private UnifiedWorkspaceMayhemAdapter MayhemAdapter
        {
            get
            {
                if (_mayhemAdapter == null)
                    _mayhemAdapter = new UnifiedWorkspaceMayhemAdapter(
                        delegate { return CanPublishOnRoute(LeagueHubNavigation.Mayhem); },
                        delegate(string json) { _browser.CoreWebView2.PostWebMessageAsJson(json); });
                return _mayhemAdapter;
            }
        }

        private UnifiedWorkspaceRecommendationAdapter RecommendationAdapter
        {
            get
            {
                if (_recommendationAdapter == null)
                    _recommendationAdapter = new UnifiedWorkspaceRecommendationAdapter(
                        delegate { return CanPublishOnRoute(LeagueHubNavigation.Recommendation); },
                        delegate(string json) { _browser.CoreWebView2.PostWebMessageAsJson(json); });
                return _recommendationAdapter;
            }
        }

        internal void OpenMayhemPage(bool pushHistory)
        {
            if (pushHistory) _navigation.Open(LeagueHubNavigation.Mayhem);
            _browser.Dock = DockStyle.Fill;
            ResizeForRoute(true);
            SyncWebNavigation();
            PostLeaguePageStatus("mayhem-failed", "ready");
        }

        internal void StartMayhemQuery(string query)
        {
            if (_navigation.Current == LeagueHubNavigation.Mayhem)
                MayhemAdapter.Start(LeagueHubUiBridge.UnifiedMayhem, query);
        }

        internal void StartCurrentMayhemQuery()
        {
            if (CanPublishOnRoute(LeagueHubNavigation.Mayhem))
                MayhemAdapter.StartCurrent(LeagueHubUiBridge.UnifiedMayhem, LeagueHubUiBridge.UnifiedLive);
        }

        internal void RequestMayhemAugmentIcons(string request)
        {
            if (_navigation.Current == LeagueHubNavigation.Mayhem && _mayhemAdapter != null)
                _mayhemAdapter.RequestAugmentIcons(request);
        }

        internal void CancelMayhemRead()
        {
            if (_mayhemAdapter != null) _mayhemAdapter.Cancel();
        }

        internal void OpenRecommendationPage(bool pushHistory)
        {
            if (pushHistory) _navigation.Open(LeagueHubNavigation.Recommendation);
            _browser.Dock = DockStyle.Fill;
            ResizeForRoute(true);
            SyncWebNavigation();
            PostLeaguePageStatus("recommendation-failed", "loading");
            if (_ready) StartRecommendationRead(false);
        }

        internal void StartRecommendationRead(bool force)
        {
            RecommendationAdapter.Start(LeagueHubUiBridge.UnifiedAdvisor, force);
            PublishUnifiedLoadoutDelay(null);
        }

        internal void ApplyUnifiedRecommendation(string json)
        {
            RecommendationAdapter.Apply(LeagueHubUiBridge.UnifiedAdvisor, json);
        }

        private void PublishUnifiedLoadoutDelay(bool? saved)
        {
            if (!CanPublishOnRoute(LeagueHubNavigation.Recommendation)) return;
            var module = LeagueHubUiBridge.UnifiedAdvisor;
            if (module == null) return;
            _browser.CoreWebView2.PostWebMessageAsJson(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new
            {
                type = "recommendation-timing",
                delayMs = module.UnifiedLoadoutDelayMs,
                minimum = LeagueAutoApplyCoordinator.MinimumDelayMs,
                maximum = LeagueAutoApplyCoordinator.MaximumDelayMs,
                label = LeagueAdvisorText.Get(_ui, LeagueAutoApplyUiTextKeys.Delay),
                save = LeagueAdvisorText.Get(_ui, LeagueAutoApplyUiTextKeys.DelaySave),
                feedback = !saved.HasValue ? string.Empty : LeagueAdvisorText.Get(_ui,
                    saved.Value ? LeagueAutoApplyUiTextKeys.DelaySaved : LeagueAutoApplyUiTextKeys.DelayFailed)
            }));
        }

        internal void SaveUnifiedLoadoutDelay(string json)
        {
            if (!CanPublishOnRoute(LeagueHubNavigation.Recommendation)) return;
            var module = LeagueHubUiBridge.UnifiedAdvisor;
            int delay;
            if (module == null) return;
            if (!UnifiedWorkspaceSettingsContract.TryParseLoadoutDelay(json, out delay))
            {
                PublishUnifiedLoadoutDelay(false);
                return;
            }
            try
            {
                module.SetUnifiedLoadoutDelayMs(delay);
                PublishUnifiedLoadoutDelay(true);
            }
            catch (System.Exception exception)
            {
                FACM.Services.AppLog.Error("Unified loadout delay save failed", exception);
                PublishUnifiedLoadoutDelay(false);
            }
        }

        internal void CancelRecommendationRead()
        {
            if (_recommendationAdapter != null) _recommendationAdapter.Cancel();
        }

    }
}
