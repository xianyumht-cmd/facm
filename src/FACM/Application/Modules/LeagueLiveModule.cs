using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using FACM.AppHost;
using FACM.League;
using FACM.Performance;
using FACM.Services;
#if GLASS_WORKBENCH_PREVIEW
using FACM.Presentation.Glass;
#endif

namespace FACM.AppHost.Modules
{
    internal sealed class LeagueLiveModule : IFacmModule
    {
        private static readonly IReadOnlyList<string> ModuleDependencies = new[] { LeagueClientModule.ModuleId, PerformanceModule.ModuleId, LeagueDashboardModule.ModuleId };
        private readonly LeagueClientModule _leagueClient;
        private readonly PerformanceModule _performance;
        private readonly LeagueDashboardModule _dashboard;
        private LeagueLiveDataService _service;
        private LeagueLivePlayerListReader _playerList;
        private LeagueBenchQuickPickService _benchQuickPick;
        private LeagueChampSelectVoiceReminder _voice;
        internal LeagueHighlightCapture Highlights { get; private set; }

        public LeagueLiveModule(LeagueClientModule leagueClient, PerformanceModule performance, LeagueDashboardModule dashboard)
        {
            _leagueClient = leagueClient ?? throw new ArgumentNullException(nameof(leagueClient));
            _performance = performance ?? throw new ArgumentNullException(nameof(performance));
            _dashboard = dashboard ?? throw new ArgumentNullException(nameof(dashboard));
        }

        public const string ModuleId = "league-live";
        public string Id { get { return ModuleId; } }
        public IReadOnlyList<string> Dependencies { get { return ModuleDependencies; } }

        public void Initialize()
        {
            _playerList = new LeagueLivePlayerListReader();
            _service = new LeagueLiveDataService(_leagueClient, _performance.Budgets,
                (ILeagueSgpGsmApi)_leagueClient, () => _leagueClient.CurrentSession, _playerList.ReadAsync);
            _benchQuickPick = new LeagueBenchQuickPickService(_service, (ILeagueBenchSwapWriteApi)_leagueClient,
                (ILeagueChampSelectActionWriteApi)_leagueClient);
            _voice = new LeagueChampSelectVoiceReminder(() => _leagueClient.CachedSession);
            Highlights = new LeagueHighlightCapture(IsHighlightPhase, ReadHighlightMatchAsync, _playerList.ReadEventsAsync);
            _dashboard.GameflowStateChanged += ObserveHighlightPhase;
        }

        internal LeagueClientSession UnifiedLiveSession { get { return _leagueClient.CurrentSession; } }

        internal LeagueBenchQuickPickService UnifiedBenchQuickPick { get { return _benchQuickPick; } }

        private bool IsHighlightPhase()
        {
            var state = _dashboard.CurrentGameflowState;
            return state?.Connected == true && state.Phase == "InProgress";
        }

        private void ObserveHighlightPhase(LeagueDashboardPhaseState state)
        {
            if (state?.Connected != true || state.Phase != "InProgress") Highlights?.Stop();
        }

        private async Task<LeagueHighlightMatch> ReadHighlightMatchAsync(CancellationToken token)
        {
            if (!IsHighlightPhase()) return null;
            var session = _leagueClient.CurrentSession;
            var view = await ReadUnifiedLiveAsync(false, token).ConfigureAwait(false);
            if (view?.Phase != "InProgress" || view.GameId <= 0 || session == null || !SessionStillMatches(session) || !IsHighlightPhase()) return null;
            var self = view.Players.SingleOrDefault(player => player.IsLocalPlayer);
            return self?.CurrentScore == null ? null : new LeagueHighlightMatch { Session = session, Game = view.GameId, Account = self.PuuId };
        }

        internal async Task<LeagueLiveSnapshot> ReadUnifiedLiveAsync(bool includeSgp, CancellationToken token)
        {
            if (_service == null) return null;
            var initial = _leagueClient.CurrentSession;
            var snapshot = await _service.RefreshViewAsync(includeSgp, token);
            return !token.IsCancellationRequested && SessionStillMatches(initial) ? snapshot : null;
        }

        internal async Task<LeagueLiveSnapshot> ReadCurrentMayhemContextAsync(CancellationToken token)
        {
            var initial = _leagueClient.CurrentSession;
            if (_service == null || initial == null) return null;
            var result = await _service.ReadCurrentMayhemContextAsync(token);
            return !token.IsCancellationRequested && SessionStillMatches(initial) ? result : null;
        }

        private bool SessionStillMatches(LeagueClientSession initial)
        {
            var current = _leagueClient.CurrentSession;
            return initial == null ? current == null : LeagueEncounterReplayService.SessionMatches(initial, current);
        }

        public Form CreateLiveForm(UiTextCatalog ui)
        {
            if (_service == null || _benchQuickPick == null)
                throw new InvalidOperationException("League Live module is not initialized.");

            var form = LeagueSoftGlassSkin.Apply(new LeagueLiveForm(_service, _benchQuickPick, ui, Highlights));
            LeagueLiveDesignEnhancer.Apply(form);
            return form;
        }

        public Form CreateChampSelectAssistantForm(
            LeagueBuildAdvisorDataService advisor = null,
            LeagueBuildApplyService apply = null,
            LeagueItemSetService itemSet = null,
            AppSettings settings = null,
            LeaguePlayerDataService player = null,
            bool preferWebView2 = false, Func<bool> isChampSelect = null)
        {
            if (_service == null || _benchQuickPick == null)
                throw new InvalidOperationException("League Live module is not initialized.");

#if GLASS_WORKBENCH_PREVIEW
            if (preferWebView2)
                return new LeagueRuntimeCompanionWebForm(_benchQuickPick, _leagueClient,
                    advisor, apply, itemSet, player, settings, _voice, isChampSelect);
#endif
            var form = new LeagueRuntimeCompanionForm(_benchQuickPick, _leagueClient, advisor, apply, itemSet, player, settings, _voice, isChampSelect);
            LeagueRuntimeCompanionWindowState.Attach(form, settings);
            return form;
        }

        internal void ResetCompanionVoice() { _voice?.Reset(); }

        public void Dispose()
        {
            _dashboard.GameflowStateChanged -= ObserveHighlightPhase;
            Highlights?.Dispose();
            Highlights = null;
            _voice?.Dispose();
            _voice = null;
            _benchQuickPick = null;
            _service = null;
            _playerList?.Dispose();
            _playerList = null;
        }
    }
}
