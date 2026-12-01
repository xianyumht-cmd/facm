using System;
using System.Collections.Generic;
using System.Windows.Forms;
using FACM.AppHost;
using FACM.League;
using FACM.Performance;
using FACM.Services;

namespace FACM.AppHost.Modules
{
    internal sealed class LeagueBuildAdvisorModule : IFacmModule
    {
        private static readonly IReadOnlyList<string> ModuleDependencies = new[]
        {
            SettingsModule.ModuleId,
            LeagueClientModule.ModuleId,
            PerformanceModule.ModuleId
        };

        private readonly SettingsModule _settings;
        private readonly LeagueClientModule _leagueClient;
        private readonly PerformanceModule _performance;
        private CachingOpggBuildApi _sharedOpgg;
        private LeagueBuildAdvisorDataService _service;
        private LeagueBuildApplyService _applyService;
        private LeagueItemSetService _itemSetService;
        private LeagueAutoApplyController _autoApply;

        public LeagueBuildAdvisorModule(
            SettingsModule settings,
            LeagueClientModule leagueClient,
            PerformanceModule performance)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _leagueClient = leagueClient ?? throw new ArgumentNullException(nameof(leagueClient));
            _performance = performance ?? throw new ArgumentNullException(nameof(performance));
        }

        public const string ModuleId = "league-build-advisor";
        public string Id { get { return ModuleId; } }
        public IReadOnlyList<string> Dependencies { get { return ModuleDependencies; } }

        internal LeagueClientSession UnifiedRecommendationSession { get { return _leagueClient.CurrentSession; } }
        internal int UnifiedLoadoutDelayMs => _autoApply == null ? 1500 : _autoApply.LoadoutDelayMs;
        internal void SetUnifiedLoadoutDelayMs(int value)
        {
            if (_autoApply == null) throw new InvalidOperationException("Loadout automation unavailable.");
            _autoApply.SetLoadoutDelayMs(value);
        }

        internal LeagueBuildAdvisorDataService RuntimeCompanionReadService
        {
            get
            {
                if (_service == null) throw new InvalidOperationException("League Build Advisor module is not initialized.");
                return _service;
            }
        }

        internal LeagueBuildApplyService RuntimeCompanionApplyService
        {
            get
            {
                if (_applyService == null) throw new InvalidOperationException("League Build Apply module is not initialized.");
                return _applyService;
            }
        }

        internal LeagueItemSetService RuntimeCompanionItemSetService
        {
            get
            {
                if (_itemSetService == null) throw new InvalidOperationException("League Item Set module is not initialized.");
                return _itemSetService;
            }
        }

        internal AppSettings RuntimeCompanionSettings
        {
            get
            {
                if (_settings.Settings == null) throw new InvalidOperationException("Settings module is not initialized.");
                return _settings.Settings;
            }
        }

        public void Initialize()
        {
            if (_settings.Settings == null)
                throw new InvalidOperationException("Settings module must initialize before League Build Advisor.");

            // OP.GG is public web data. Keep it on the shared public-data transport so the
            // recommendation, apply and item-set flows all benefit from the same disk cache
            // and stale fallback without ever touching the authenticated local LCU channel.
            _sharedOpgg = new CachingOpggBuildApi(new LeaguePublicOpggBuildApi(), true);
            _service = new LeagueBuildAdvisorDataService(
                _leagueClient,
                _performance.Budgets,
                _sharedOpgg,
                false);
            _applyService = new LeagueBuildApplyService(
                _leagueClient,
                _leagueClient,
                _performance.Budgets,
                _sharedOpgg,
                false);
            _itemSetService = new LeagueItemSetService(
                _leagueClient,
                _performance.Budgets,
                _sharedOpgg,
                new LeagueItemSetPhysicalFileSystem(),
                false);
            var executor = new LeagueAutoApplyExecutor(
                _applyService,
                _itemSetService,
                _sharedOpgg,
                false);
            _autoApply = new LeagueAutoApplyController(
                _settings.Settings,
                _performance.Budgets,
                _service,
                executor,
                new LeagueAutoApplyCoordinator(),
                new LeagueLiveDataService(_leagueClient, _performance.Budgets),
                _applyService);
            _autoApply.Start();
        }

        public Form CreateRecommendationForm(UiTextCatalog ui)
        {
            if (_service == null || _applyService == null || _itemSetService == null || _autoApply == null)
                throw new InvalidOperationException("League recommendation module is not initialized.");

            var form = new LeagueRecommendationForm(_service, _applyService, _itemSetService, _autoApply, ui);
            LeagueRecommendationDesignEnhancer.Apply(form);
            return form;
        }

        public Form CreateForm(UiTextCatalog ui)
        {
            if (_service == null) throw new InvalidOperationException("League Build Advisor module is not initialized.");
            return new LeagueBuildAdvisorForm(_service, ui);
        }

        public Form CreateApplyForm(UiTextCatalog ui)
        {
            if (_service == null || _applyService == null || _autoApply == null)
                throw new InvalidOperationException("League Build Apply module is not initialized.");
            return new LeagueBuildApplyForm(_service, _applyService, _autoApply, ui);
        }

        public Form CreateItemSetForm(UiTextCatalog ui)
        {
            if (_service == null || _itemSetService == null)
                throw new InvalidOperationException("League item-set module is not initialized.");
            return new LeagueItemSetForm(_service, _itemSetService, ui);
        }

        public void Dispose()
        {
            var autoApply = _autoApply;
            var itemSetService = _itemSetService;
            var applyService = _applyService;
            var service = _service;
            var sharedOpgg = _sharedOpgg;
            _autoApply = null;
            _itemSetService = null;
            _applyService = null;
            _service = null;
            _sharedOpgg = null;

            if (autoApply != null) autoApply.Dispose();
            if (itemSetService != null) itemSetService.Dispose();
            if (applyService != null) applyService.Dispose();
            if (service != null) service.Dispose();
            if (sharedOpgg != null) sharedOpgg.Dispose();
        }
    }
}
