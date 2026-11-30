using System;
using System.Collections.Generic;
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
        private static readonly IReadOnlyList<string> ModuleDependencies = new[] { LeagueClientModule.ModuleId, PerformanceModule.ModuleId };
        private readonly LeagueClientModule _leagueClient;
        private readonly PerformanceModule _performance;
        private LeagueLiveDataService _service;
        private LeagueBenchQuickPickService _benchQuickPick;
        private LeagueChampSelectVoiceReminder _voice;

        public LeagueLiveModule(LeagueClientModule leagueClient, PerformanceModule performance)
        {
            _leagueClient = leagueClient ?? throw new ArgumentNullException(nameof(leagueClient));
            _performance = performance ?? throw new ArgumentNullException(nameof(performance));
        }

        public const string ModuleId = "league-live";
        public string Id { get { return ModuleId; } }
        public IReadOnlyList<string> Dependencies { get { return ModuleDependencies; } }

        public void Initialize()
        {
            _service = new LeagueLiveDataService(_leagueClient, _performance.Budgets,
                (ILeagueSgpGsmApi)_leagueClient, () => _leagueClient.CurrentSession);
            _benchQuickPick = new LeagueBenchQuickPickService(_service, (ILeagueBenchSwapWriteApi)_leagueClient,
                (ILeagueChampSelectActionWriteApi)_leagueClient);
            _voice = new LeagueChampSelectVoiceReminder(() => _leagueClient.CachedSession);
        }

        internal LeagueClientSession UnifiedLiveSession { get { return _leagueClient.CurrentSession; } }

        internal LeagueBenchQuickPickService UnifiedBenchQuickPick { get { return _benchQuickPick; } }

        internal async Task<LeagueLiveSnapshot> ReadUnifiedLiveAsync(bool includeSgp, CancellationToken token)
        {
            if (_service == null) return null;
            var initial = _leagueClient.CurrentSession;
            var snapshot = await _service.RefreshAsync(token);
            if (token.IsCancellationRequested || !SessionStillMatches(initial)) return null;
            if (includeSgp && snapshot != null && snapshot.Connected && snapshot.GameId > 0 &&
                string.Equals(snapshot.Phase, "InProgress", StringComparison.OrdinalIgnoreCase))
                await _service.TryRefreshSgpTeamsAsync(snapshot, token);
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

            var form = LeagueSoftGlassSkin.Apply(new LeagueLiveForm(_service, _benchQuickPick, ui));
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
            _voice?.Dispose();
            _voice = null;
            _benchQuickPick = null;
            _service = null;
        }
    }
}
