using System;
using System.Collections.Generic;
using System.Linq;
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
    internal sealed class LeagueHubModule : IFacmModule
    {
        private const int PresenceHubContentHeight = 760;

        private static readonly IReadOnlyList<string> ModuleDependencies = new[]
        {
            LeagueDashboardModule.ModuleId,
            LeaguePlayerModule.ModuleId,
            LeagueLiveModule.ModuleId,
            LeagueBuildAdvisorModule.ModuleId,
            LeagueEfficiencyModule.ModuleId,
            LeaguePersonalStatsModule.ModuleId,
            MayhemModule.ModuleId,
            LeagueGameRepairModule.ModuleId
        };

        private readonly LeagueDashboardModule _dashboard;
        private readonly LeaguePlayerModule _player;
        private readonly LeagueLiveModule _live;
        private readonly LeagueBuildAdvisorModule _advisor;
        private readonly LeagueEfficiencyModule _efficiency;
        private readonly LeaguePersonalStatsModule _personalStats;
        private readonly MayhemModule _mayhem;
        private readonly LeagueGameRepairModule _gameRepair;
        private LeagueHubForm _hubForm;
        private Timer _champSelectPopupTimer;
        private Form _automaticLivePopup;
        private bool _champSelectEpisode;
        private bool _surfacePresentedForEpisode;
        private bool _dismissedForEpisode;
        private bool _failedForEpisode;
        private bool _closingAutomaticPopup;
        private DateTime? _champSelectDisconnectedUtc;
        internal static readonly TimeSpan ChampSelectDisconnectGrace = TimeSpan.FromSeconds(12);

        public LeagueHubModule(
            LeagueDashboardModule dashboard,
            LeaguePlayerModule player,
            LeagueLiveModule live,
            LeagueBuildAdvisorModule advisor,
            LeagueEfficiencyModule efficiency,
            LeaguePersonalStatsModule personalStats,
            MayhemModule mayhem,
            LeagueGameRepairModule gameRepair)
        {
            _dashboard = dashboard ?? throw new ArgumentNullException(nameof(dashboard));
            _player = player ?? throw new ArgumentNullException(nameof(player));
            _live = live ?? throw new ArgumentNullException(nameof(live));
            _advisor = advisor ?? throw new ArgumentNullException(nameof(advisor));
            _efficiency = efficiency ?? throw new ArgumentNullException(nameof(efficiency));
            _personalStats = personalStats ?? throw new ArgumentNullException(nameof(personalStats));
            _mayhem = mayhem ?? throw new ArgumentNullException(nameof(mayhem));
            _gameRepair = gameRepair ?? throw new ArgumentNullException(nameof(gameRepair));
        }

        public const string ModuleId = "league-hub";
        internal LeagueEfficiencyModule UnifiedEfficiency { get { return _efficiency; } }
        internal LeagueDashboardModule UnifiedDashboard { get { return _dashboard; } }
        internal LeagueGameRepairService UnifiedRepair { get { return _gameRepair.ServiceForSmokeTest; } }
        internal LeagueLiveModule UnifiedLive { get { return _live; } }
        internal MayhemModule UnifiedMayhem { get { return _mayhem; } }
        internal LeagueBuildAdvisorModule UnifiedAdvisor { get { return _advisor; } }
        internal LeaguePersonalStatsModule UnifiedPersonalStats { get { return _personalStats; } }
        internal LeaguePlayerModule UnifiedPlayer { get { return _player; } }

        public string Id { get { return ModuleId; } }
        public IReadOnlyList<string> Dependencies { get { return ModuleDependencies; } }

        public void Initialize()
        {
            LeagueHubNavigation.ValidateForSmokeTest();
            LeagueHubUiBridge.Install(this);
            _dashboard.GameflowStateChanged += _advisor.ObserveLoadingGuide;
            Application.Idle += StartChampSelectPopupObserver;
        }

        public Form CreateForm(UiTextCatalog ui)
        {
            if (ui == null) throw new ArgumentNullException(nameof(ui));
            var form = LeagueSoftGlassSkin.Apply(new LeagueHubForm(
                ui,
                CreateDashboard,
                CreatePlayer,
                CreateLive,
                CreateMayhem,
                CreateProfile,
                CreateRecommendation,
                CreateEfficiency,
                CreateRepair,
                CreatePresence));
            _hubForm = form;
            form.UpdateGameflowContext(_dashboard.CurrentGameflowState);
            form.FormClosed += HandleHubFormClosed;
            return form;
        }

        private Form CreateDashboard(UiTextCatalog ui)
        {
            UsageTelemetryModule.Record("league_dashboard_open");
            return Skin(_dashboard.CreateDashboardForm(ui));
        }

        private Form CreatePlayer(UiTextCatalog ui)
        {
            UsageTelemetryModule.Record("league_player_open");
            return Skin(_player.CreatePlayerForm(ui));
        }

        private Form CreateLive(UiTextCatalog ui)
        {
            UsageTelemetryModule.Record("league_live_open");
            return _live.CreateLiveForm(ui);
        }

        private Form CreateMayhem(UiTextCatalog ui)
        {
            UsageTelemetryModule.Record("mayhem_lookup_open");
            return Skin(_mayhem.CreateLookupForm());
        }

        private Form CreateProfile(UiTextCatalog ui)
        {
            UsageTelemetryModule.Record("personal_stats_open");
            return Skin(_personalStats.CreateForm(ui));
        }

        private Form CreateRecommendation(UiTextCatalog ui)
        {
            UsageTelemetryModule.Record("opgg_advisor_open");
            return Skin(_advisor.CreateRecommendationForm(ui));
        }

        private Form CreateEfficiency(UiTextCatalog ui)
        {
            UsageTelemetryModule.Record("efficiency_open");
            return Skin(_efficiency.CreateForm(ui));
        }

        private Form CreateRepair(UiTextCatalog ui)
        {
            UsageTelemetryModule.Record("game_repair_open");
            return Skin(_gameRepair.CreateForm(_efficiency));
        }

        private Form CreatePresence(UiTextCatalog ui)
        {
            UsageTelemetryModule.Record("presence_open");
            var form = Skin(_dashboard.CreatePresenceForm(ui, null));
            ConfigurePresenceForHub(form);
            return form;
        }

        internal static void ConfigurePresenceForHub(Form form)
        {
            if (form == null) throw new ArgumentNullException(nameof(form));

            form.AutoScroll = true;
            form.AutoScrollMinSize = new System.Drawing.Size(0, PresenceHubContentHeight);
        }

        private static Form Skin(Form form)
        {
            return LeagueSoftGlassSkin.Apply(form);
        }

        private void HandleHubFormClosed(object sender, FormClosedEventArgs e)
        {
            var form = sender as LeagueHubForm;
            if (form != null) form.FormClosed -= HandleHubFormClosed;
            if (ReferenceEquals(_hubForm, form)) _hubForm = null;
        }

        private void StartChampSelectPopupObserver(object sender, EventArgs e)
        {
            Application.Idle -= StartChampSelectPopupObserver;
            if (_champSelectPopupTimer != null) return;

            _champSelectPopupTimer = new Timer { Interval = 650 };
            _champSelectPopupTimer.Tick += HandleChampSelectPopupTick;
            _champSelectPopupTimer.Start();
            HandleChampSelectPopupTick(null, EventArgs.Empty);
        }

        private void HandleChampSelectPopupTick(object sender, EventArgs e)
        {
            var state = _dashboard.CurrentGameflowState;
            if (_hubForm != null && !_hubForm.IsDisposed)
                _hubForm.UpdateGameflowContext(state);

            var unifiedWorkspaceActive = Application.OpenForms.OfType<MainForm>()
                .Any(form => !form.IsDisposed && form.UsesUnifiedWebWorkbench);
            var inChampSelect = ShouldShowRuntimeCompanion(state, unifiedWorkspaceActive);

            if (!inChampSelect)
            {
                var now = DateTime.UtcNow;
                if (_champSelectEpisode && state != null && !state.Connected &&
                    !_champSelectDisconnectedUtc.HasValue)
                    _champSelectDisconnectedUtc = now;
                if (_champSelectEpisode && CanRetainChampSelectEpisode(state, _champSelectDisconnectedUtc, now))
                {
                    if (_automaticLivePopup != null)
                    {
                        CloseAutomaticLivePopup();
                        _surfacePresentedForEpisode = false;
                        AppLog.Info("Runtime Companion suspended during a transient client disconnect.");
                    }
                    return;
                }
                _champSelectDisconnectedUtc = null;
                _champSelectEpisode = false;
                if (state != null && state.Connected && IsConfirmedVoiceExit(state.Phase))
                    _live.ResetCompanionVoice();
                _surfacePresentedForEpisode = false;
                _dismissedForEpisode = false;
                _failedForEpisode = false;
                CloseAutomaticLivePopup();
                return;
            }

            _champSelectDisconnectedUtc = null;
            if (!_champSelectEpisode)
            {
                AppLog.Info("Runtime Companion Champion Select episode observed.");
                _champSelectEpisode = true;
                _surfacePresentedForEpisode = false;
                _dismissedForEpisode = false;
                _failedForEpisode = false;
            }

            if (_hubForm != null && !_hubForm.IsDisposed &&
                string.Equals(_hubForm.CurrentViewIdForSmokeTest, LeagueHubNavigation.Live, StringComparison.Ordinal))
            {
                CloseAutomaticLivePopup();
                if (!_surfacePresentedForEpisode)
                {
                    if (!_hubForm.Visible) _hubForm.Show();
                    _hubForm.BringToFront();
                    _surfacePresentedForEpisode = true;
                    AppLog.Info("Runtime Companion presented through existing live hub.");
                }
                return;
            }

            if (_dismissedForEpisode || _failedForEpisode || _automaticLivePopup != null || _surfacePresentedForEpisode) return;
            ShowAutomaticLivePopup(unifiedWorkspaceActive);
        }

        internal static bool CanRetainChampSelectEpisode(LeagueDashboardPhaseState state,
            DateTime? disconnectedUtc, DateTime now)
        {
            return state != null && !state.Connected && state.ClientProcessDetected &&
                !state.GameProcessDetected && disconnectedUtc.HasValue &&
                now >= disconnectedUtc.Value && now - disconnectedUtc.Value < ChampSelectDisconnectGrace;
        }

        private static bool IsConfirmedVoiceExit(string phase)
        {
            switch (phase)
            {
                case "None": case "Lobby": case "Matchmaking": case "ReadyCheck":
                case "GameStart": case "InProgress": case "Reconnect": case "WaitingForStats":
                case "PreEndOfGame": case "EndOfGame": case "TerminatedInError": return true;
                default: return false;
            }
        }

        internal static bool ShouldShowRuntimeCompanion(
            LeagueDashboardPhaseState state, bool unifiedWorkspaceActive)
        {
            // The desktop workbench does not replace the transient Champion Select overlay.
            return state != null && state.Connected && state.Activity == LeagueActivityLevel.ChampSelect;
        }

        internal static bool CanReopenRuntimeCompanion(LeagueDashboardPhaseState state)
        {
            return state != null && state.Connected && !state.GameProcessDetected &&
                state.Activity == LeagueActivityLevel.ChampSelect && state.Phase == "ChampSelect";
        }

        internal bool TryReopenRuntimeCompanion()
        {
            if (!CanReopenRuntimeCompanion(_dashboard.CurrentGameflowState)) return false;
            if (_automaticLivePopup != null && !_automaticLivePopup.IsDisposed)
            {
                if (!_automaticLivePopup.Visible) _automaticLivePopup.Show();
                _automaticLivePopup.BringToFront();
                return _automaticLivePopup.Visible;
            }
            _automaticLivePopup = null;
            _dismissedForEpisode = false;
            _failedForEpisode = false;
            _surfacePresentedForEpisode = false;
            HandleChampSelectPopupTick(null, EventArgs.Empty);
            return (_automaticLivePopup != null && !_automaticLivePopup.IsDisposed && _automaticLivePopup.Visible) ||
                (_hubForm != null && !_hubForm.IsDisposed && _hubForm.Visible &&
                 _hubForm.CurrentViewIdForSmokeTest == LeagueHubNavigation.Live);
        }

        private void ShowAutomaticLivePopup(bool preferWebView2)
        {
            Form form = null;
            try
            {
                form = _live.CreateChampSelectAssistantForm(
                    _advisor.RuntimeCompanionReadService,
                    _advisor.RuntimeCompanionApplyService,
                    _advisor.RuntimeCompanionItemSetService,
                    _advisor.RuntimeCompanionSettings,
                    _player.RuntimeCompanionReadService, preferWebView2, () =>
                    {
                        var current = _dashboard.CurrentGameflowState;
                        return current != null && current.Connected && !current.GameProcessDetected && current.Phase == "ChampSelect";
                    });
#if GLASS_WORKBENCH_PREVIEW
                var browserOverlay = form as LeagueRuntimeCompanionWebForm;
                if (browserOverlay != null)
                {
                    browserOverlay.BrowserUnavailable += delegate
                    {
                        if (!ReferenceEquals(_automaticLivePopup, browserOverlay) ||
                            !_champSelectEpisode || !CanReopenRuntimeCompanion(_dashboard.CurrentGameflowState)) return;
                        CloseAutomaticLivePopup();
                        _surfacePresentedForEpisode = false;
                        ShowAutomaticLivePopup(false);
                    };
                }
#endif
                form.ShowInTaskbar = false;
                form.StartPosition = FormStartPosition.Manual;

                form.FormClosed += HandleAutomaticLivePopupClosed;
                _automaticLivePopup = form;
                _surfacePresentedForEpisode = true;
                form.Show();
                form.BringToFront();
                UsageTelemetryModule.Record("champ_select_companion_open");
                AppLog.Info("Runtime Companion opened for Champion Select episode; surface=" +
                    (preferWebView2 ? "WebView2" : "native") + ".");
            }
            catch (Exception exception)
            {
                if (form != null)
                {
                    form.FormClosed -= HandleAutomaticLivePopupClosed;
                    if (!form.IsDisposed) form.Dispose();
                }
                // A browser failure can already have transferred ownership to Native.
                if (_automaticLivePopup != null && !ReferenceEquals(_automaticLivePopup, form) &&
                    !_automaticLivePopup.IsDisposed) return;
                _automaticLivePopup = null;
                _surfacePresentedForEpisode = false;
                _failedForEpisode = true;
                AppLog.Info("Runtime Companion skipped: " + exception.GetType().Name);
                if (preferWebView2 && CanReopenRuntimeCompanion(_dashboard.CurrentGameflowState))
                {
                    _failedForEpisode = false;
                    ShowAutomaticLivePopup(false);
                }
            }
        }

        private void HandleAutomaticLivePopupClosed(object sender, FormClosedEventArgs e)
        {
            var form = sender as Form;
            if (form != null) form.FormClosed -= HandleAutomaticLivePopupClosed;
            if (ReferenceEquals(_automaticLivePopup, form)) _automaticLivePopup = null;
            if (!_closingAutomaticPopup && _champSelectEpisode)
            {
                _dismissedForEpisode = true;
                AppLog.Info("Runtime Companion dismissed during Champion Select episode.");
            }
        }

        private void CloseAutomaticLivePopup()
        {
            var form = _automaticLivePopup;
            _automaticLivePopup = null;
            if (form == null) return;

            _closingAutomaticPopup = true;
            try
            {
                form.FormClosed -= HandleAutomaticLivePopupClosed;
                if (!form.IsDisposed) form.Close();
                if (!form.IsDisposed) form.Dispose();
            }
            finally
            {
                _closingAutomaticPopup = false;
            }
        }

        public void Dispose()
        {
            Application.Idle -= StartChampSelectPopupObserver;
            _dashboard.GameflowStateChanged -= _advisor.ObserveLoadingGuide;
            if (_champSelectPopupTimer != null)
            {
                _champSelectPopupTimer.Stop();
                _champSelectPopupTimer.Tick -= HandleChampSelectPopupTick;
                _champSelectPopupTimer.Dispose();
                _champSelectPopupTimer = null;
            }

            CloseAutomaticLivePopup();
            if (_hubForm != null)
                _hubForm.FormClosed -= HandleHubFormClosed;
            _hubForm = null;
            LeagueHubUiBridge.Uninstall();
        }
    }
}
