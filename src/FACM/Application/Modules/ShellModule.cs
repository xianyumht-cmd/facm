using System;
using System.Collections.Generic;
using System.Windows.Forms;
using FACM.AppHost;
using FACM.League;
using FACM.Theming;

namespace FACM.AppHost.Modules
{
    internal sealed class ShellModule : IFacmModule
    {
        private static readonly IReadOnlyList<string> ModuleDependencies = new[]
        {
            CompactMenuEnhancerModule.ModuleId,
            SettingsModule.ModuleId,
            ToolsModule.ModuleId,
            OnlineModule.ModuleId,
            PetsModule.ModuleId,
            LeagueDashboardModule.ModuleId,
            LeagueEfficiencyModule.ModuleId,
            LeaguePlayerModule.ModuleId,
            LeagueLiveModule.ModuleId,
            LeagueBuildAdvisorModule.ModuleId,
            LeagueHubModule.ModuleId,
            MayhemModule.ModuleId,
            CleanupModule.ModuleId
        };
        private readonly bool _startCleanup;
        private readonly SettingsModule _settings;
        private readonly ToolsModule _tools;
        private readonly OnlineModule _online;
        private readonly PetsModule _pets;
        private readonly LeagueDashboardModule _leagueDashboard;
        private readonly LeagueEfficiencyModule _leagueEfficiency;
        private readonly LeaguePlayerModule _leaguePlayer;
        private readonly LeagueLiveModule _leagueLive;
        private readonly MayhemModule _mayhem;
        private readonly CleanupModule _cleanup;

        public ShellModule(
            bool startCleanup,
            SettingsModule settings,
            ToolsModule tools,
            OnlineModule online,
            PetsModule pets,
            LeagueDashboardModule leagueDashboard,
            LeaguePlayerModule leaguePlayer,
            LeagueLiveModule leagueLive,
            MayhemModule mayhem,
            CleanupModule cleanup,
            LeagueEfficiencyModule leagueEfficiency)
        {
            _startCleanup = startCleanup;
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _tools = tools ?? throw new ArgumentNullException(nameof(tools));
            _online = online ?? throw new ArgumentNullException(nameof(online));
            _pets = pets ?? throw new ArgumentNullException(nameof(pets));
            _leagueDashboard = leagueDashboard ?? throw new ArgumentNullException(nameof(leagueDashboard));
            _leagueEfficiency = leagueEfficiency ?? throw new ArgumentNullException(nameof(leagueEfficiency));
            _leaguePlayer = leaguePlayer ?? throw new ArgumentNullException(nameof(leaguePlayer));
            _leagueLive = leagueLive ?? throw new ArgumentNullException(nameof(leagueLive));
            _mayhem = mayhem ?? throw new ArgumentNullException(nameof(mayhem));
            _cleanup = cleanup ?? throw new ArgumentNullException(nameof(cleanup));
        }

        public const string ModuleId = "shell";

        public string Id
        {
            get { return ModuleId; }
        }

        public IReadOnlyList<string> Dependencies
        {
            get { return ModuleDependencies; }
        }

        public MainForm MainForm { get; private set; }

        public void Initialize()
        {
            if (_settings.Settings == null || _settings.UiText == null)
                throw new InvalidOperationException("Settings module must initialize before shell.");

            FacmWindowChrome.InstallGlobal();
            FacmBorderlessOutsideClose.InstallGlobal();

            MainForm = new MainForm(
                _settings.Settings,
                _settings.UiText,
                _tools,
                _online,
                _pets,
                _mayhem,
                _cleanup,
                _startCleanup);

            MainForm.MouseDown += HandleDesktopEntryMouseDown;
            MainForm.MouseUp += HandleDesktopEntryMouseUp;
            _leagueDashboard.GameflowStateChanged += HandleGameflowStateChanged;
            _leagueEfficiency.ReadyReminder += HandleReadyReminder;
            _leagueEfficiency.FriendPresenceReminder += HandleFriendPresenceReminder;

            var initialState = _leagueDashboard.CurrentGameflowState;
            LeagueShellContextState.Update(initialState);
            MainForm.ApplyGameflowState(initialState);
        }

        private void HandleDesktopEntryMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
                DesktopLauncherEnhancer.ArmContextualOpen();
        }

        private void HandleDesktopEntryMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
                DesktopLauncherEnhancer.CancelContextualOpen();
        }

        private void HandleGameflowStateChanged(LeagueDashboardPhaseState state)
        {
            LeagueShellContextState.Update(state);
            var form = MainForm;
            if (form == null || form.IsDisposed) return;
            form.ApplyGameflowState(state);
        }

        private void HandleReadyReminder(Func<bool> guard)
        {
            MainForm?.PostReadyReminder(guard);
        }

        private void HandleFriendPresenceReminder(string message, Func<bool> guard)
        {
            MainForm?.PostFriendPresenceReminder(message, guard);
        }

        public void Dispose()
        {
            _leagueEfficiency.ReadyReminder -= HandleReadyReminder;
            _leagueEfficiency.FriendPresenceReminder -= HandleFriendPresenceReminder;
            _leagueDashboard.GameflowStateChanged -= HandleGameflowStateChanged;
            LeagueShellContextState.Clear();

            var form = MainForm;
            MainForm = null;
            if (form == null || form.IsDisposed) return;
            form.MouseDown -= HandleDesktopEntryMouseDown;
            form.MouseUp -= HandleDesktopEntryMouseUp;
            form.Dispose();
        }
    }
}
