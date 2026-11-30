using System;
using System.Collections.Generic;
using System.Windows.Forms;
using FACM.AppHost;
using FACM.League;
using FACM.Services;

namespace FACM.AppHost.Modules
{
    internal sealed class LeagueGameRepairModule : IFacmModule
    {
        private static readonly IReadOnlyList<string> ModuleDependencies = new[] { LeagueClientModule.ModuleId, SettingsModule.ModuleId, LeagueDashboardModule.ModuleId };
        private readonly LeagueClientModule _leagueClient;
        private readonly SettingsModule _settings;
        private readonly LeagueDashboardModule _dashboard;
        private LeagueGameRepairService _service;

        public LeagueGameRepairModule(LeagueClientModule leagueClient, SettingsModule settings, LeagueDashboardModule dashboard)
        {
            _leagueClient = leagueClient ?? throw new ArgumentNullException(nameof(leagueClient));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _dashboard = dashboard ?? throw new ArgumentNullException(nameof(dashboard));
        }

        public const string ModuleId = "league-game-repair";
        public string Id { get { return ModuleId; } }
        public IReadOnlyList<string> Dependencies { get { return ModuleDependencies; } }

        public void Initialize()
        {
            if (_service != null) return;
            _service = new LeagueGameRepairService(
                _leagueClient,
                (ILeaguePostGameWriteApi)_leagueClient,
                (ILeagueClientUxRepairWriteApi)_leagueClient, _settings.Settings, () => _dashboard.CurrentGameflowState);
            _dashboard.GameflowStateChanged += ObserveGameflow;
            AppSettings.Saved += ObserveSettings;
            ObserveGameflow(_dashboard.CurrentGameflowState);
            AppLog.Info("League native game repair module initialized; legacy Fix-LCU-Window process is not used.");
        }

        public Form CreateForm(LeagueEfficiencyModule efficiency)
        {
            if (_service == null) throw new InvalidOperationException("League game repair module is not initialized.");
            return new LeagueGameRepairForm(_service, efficiency);
        }

        internal LeagueGameRepairService ServiceForSmokeTest
        {
            get { return _service; }
        }

        private void ObserveGameflow(LeagueDashboardPhaseState state) { _service?.ObserveQueueWindow(state); }
        private void ObserveSettings(AppSettings settings)
        {
            if (ReferenceEquals(settings, _settings.Settings)) ObserveGameflow(_dashboard.CurrentGameflowState);
        }

        public void Dispose()
        {
            _dashboard.GameflowStateChanged -= ObserveGameflow;
            AppSettings.Saved -= ObserveSettings;
            var service = _service;
            _service = null;
            if (service != null) service.Dispose();
        }
    }
}
