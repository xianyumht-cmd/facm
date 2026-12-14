using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using FACM.AppHost.Modules;
using FACM.League;
using FACM.Online;
using FACM.Pets;
using FACM.Services;
using FACM.Theming;
#if GLASS_WORKBENCH_PREVIEW
using FACM.Presentation.Glass;
using FACM.League;
#endif

namespace FACM
{
    internal sealed class MainForm : Form
    {
        private const int BallSize = 56;
        private readonly AppSettings _settings;
        private readonly UiTextCatalog _ui;
        private readonly ToolsModule _tools;
        private readonly OnlineModule _online;
        private readonly PetsModule _pets;
        private readonly MayhemModule _mayhem;
        private readonly CleanupModule _cleanup;
        private readonly NotifyIcon _tray;
        private readonly Icon _appIcon;
        private readonly LayeredFloatingBall _layeredBall;
        private readonly DesktopEntryGameflowPolicy _gameflowVisibility = new DesktopEntryGameflowPolicy();
        private CompactMenuForm _menu;
#if GLASS_WORKBENCH_PREVIEW
        private CompactLivePilotController _compactPilot;
        private UnifiedWorkspaceForm _unifiedWorkspace;
        private bool _unifiedWorkspaceEnabled;
        private LeagueDashboardPhaseState _lastUnifiedGameflowState;
        private OnlineSnapshot _unifiedPromptSnapshot;
        private bool _unifiedPromptForce;
        private bool _unifiedPromptAutomatic;
#endif
        private bool _startCleanup;
        private bool _onlineCheckStarted;
        private bool _onlineCenterOpen;
        private OnlineSnapshot _deferredOnlineSnapshot;
        private bool _deferredOnlineForce;
        private bool _deferredOnlineAutomatic;
        private bool _petPickerOpen;
        private bool _themePickerOpen;
        private bool _mayhemOpen;
        private bool _startupWarmupStarted;
        private bool _exiting;
        private bool _animalPetActive;
        private bool _dragging;
        private bool _moved;
        private int _externalActivationPending;
        private bool _gettingStartedVisible;
        private bool _showGettingStartedOnLaunch;
        private Point _dragCursor;
        private Point _dragWindow;

        public MainForm(
            AppSettings settings,
            UiTextCatalog ui,
            ToolsModule tools,
            OnlineModule online,
            PetsModule pets,
            MayhemModule mayhem,
            CleanupModule cleanup,
            bool startCleanup = false)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _ui = ui ?? throw new ArgumentNullException(nameof(ui));
            _tools = tools ?? throw new ArgumentNullException(nameof(tools));
            _online = online ?? throw new ArgumentNullException(nameof(online));
            _pets = pets ?? throw new ArgumentNullException(nameof(pets));
            _mayhem = mayhem ?? throw new ArgumentNullException(nameof(mayhem));
            _cleanup = cleanup ?? throw new ArgumentNullException(nameof(cleanup));
            _startCleanup = startCleanup;
            _appIcon = BrandIcon.Create();

            Text = _ui.AppName;
            Icon = _appIcon;
            ShowInTaskbar = false;
            TopMost = true;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(BallSize, BallSize);
            MinimumSize = MaximumSize = Size;
            BackColor = Color.Black;
            TransparencyKey = Color.Empty;
            DoubleBuffered = false;
            Font = new Font("Microsoft YaHei UI", 9F);
            Region = null;

            _tray = new NotifyIcon
            {
                Icon = _appIcon,
                Text = string.Format(
                    _ui.Get(UiTextKeys.ShellTrayTooltipFormat),
                    _ui.AppName,
                    DisplayMajorMinorVersion()),
                Visible = true,
                ContextMenuStrip = BuildTrayMenu()
            };
            _tray.DoubleClick += delegate { EnsureMenuOpenAndActive(); };

            _layeredBall = LayeredFloatingBall.Attach(this, FacmThemeRuntime.Current);
            FacmThemeRuntime.ThemeChanged += RefreshFloatingBallSkin;

            MouseDown += BeginBallDrag;
            MouseMove += ContinueBallDrag;
            MouseUp += EndBallDrag;
            Shown += HandleShown;
            FormClosed += HandleClosed;
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Per-pixel alpha content is supplied by LayeredFloatingBall.
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // Per-pixel alpha content is supplied by LayeredFloatingBall.
        }

        internal bool GettingStartedVisible { get { return _gettingStartedVisible; } }

        internal void EnableFirstUseWelcome()
        {
            _gettingStartedVisible = true;
            _showGettingStartedOnLaunch = true;
        }

        internal void OpenGettingStarted()
        {
            if (IsDisposed || _exiting) return;
            BeginInvoke(new Action(delegate
            {
                if (IsDisposed || _exiting) return;
                _gettingStartedVisible = true;
                CloseMenu();
                EnsureMenuOpenAndActive();
            }));
        }

        internal void DismissGettingStarted(bool reopenMenu)
        {
            _gettingStartedVisible = false;
            if (!reopenMenu) return;
            CloseMenu();
            EnsureMenuOpenAndActive();
        }

        internal bool UnifiedOnlineCenterAvailable
        {
            get { return !_onlineCenterOpen && !_exiting && !IsDisposed; }
        }

        internal bool IsExiting { get { return _exiting; } }

        internal Task<OnlineSnapshot> FetchUnifiedOnlineSnapshotAsync(CancellationToken token)
        {
            if (!UnifiedOnlineCenterAvailable)
                throw new InvalidOperationException("Online center is already active.");
            return _online.FetchSnapshotAsync(token);
        }

        internal bool UsesUnifiedWebWorkbench
        {
            get
            {
#if GLASS_WORKBENCH_PREVIEW
                return _unifiedWorkspaceEnabled && !_exiting;
#else
                return false;
#endif
            }
        }

        internal bool TryNavigateUnifiedRoute(string viewId)
        {
#if GLASS_WORKBENCH_PREVIEW
            if (!_unifiedWorkspaceEnabled || IsDisposed || _exiting) return false;
            if (!string.IsNullOrWhiteSpace(viewId) && !UnifiedWorkspaceNavigation.IsAllowed(viewId))
                return false;
            ShowUnifiedWebWorkbench();
            if (!string.IsNullOrWhiteSpace(viewId) && _unifiedWorkspace != null)
                _unifiedWorkspace.OpenFromNativeRoute(viewId);
            return true;
#else
            return false;
#endif
        }

        public void CloseMenu()
        {
#if GLASS_WORKBENCH_PREVIEW
            if (_compactPilot != null) _compactPilot.Hide();
            if (_unifiedWorkspace != null && !_unifiedWorkspace.IsDisposed)
            {
                if (!_unifiedWorkspace.Dismiss()) _unifiedWorkspace.Close();
            }
#endif
            if (_menu == null) return;
            var menu = _menu;
            _menu = null;
            if (!menu.IsDisposed) menu.Close();
        }

#if GLASS_WORKBENCH_PREVIEW
        internal void EnableUnifiedWebWorkbench()
        {
            _unifiedWorkspaceEnabled = true;
        }

        private void ShowUnifiedWebWorkbench()
        {
            if (_unifiedWorkspace != null && !_unifiedWorkspace.IsDisposed)
            {
                if (!_unifiedWorkspace.Visible) _unifiedWorkspace.Show();
                _unifiedWorkspace.BringToFront();
                _unifiedWorkspace.Activate();
                _unifiedWorkspace.UpdateGameflowState(_lastUnifiedGameflowState);
                return;
            }
            _unifiedWorkspace = new UnifiedWorkspaceForm(this, _ui, _settings, _cleanup);
            _unifiedWorkspace.WorkspaceReady += delegate
            {
                if (_startCleanup) _startCleanup = false;
            };
            _unifiedWorkspace.BrowserUnavailable += delegate
            {
                var wasVisible = _unifiedWorkspace != null && _unifiedWorkspace.Visible;
                var elevatedCleanup = _startCleanup;
                var onlineSnapshot = _unifiedPromptSnapshot;
                var forceUpdate = _unifiedPromptForce;
                var automaticUpdate = _unifiedPromptAutomatic;
                _unifiedPromptSnapshot = null;
                _unifiedPromptForce = false;
                _unifiedPromptAutomatic = false;
                _unifiedWorkspaceEnabled = false;
                try
                {
                    BeginInvoke(new Action(async delegate
                    {
                        if (IsDisposed || _exiting) return;
                        if (onlineSnapshot != null)
                        {
                            await ShowOnlineCenterAsync(onlineSnapshot, forceUpdate, automaticUpdate);
                            return;
                        }
                        if (!wasVisible) return;
                        EnsureMenuOpenAndActive();
                        if (elevatedCleanup && _menu != null && !_menu.IsDisposed)
                        {
                            _startCleanup = false;
                            _menu.BeginInvoke(new Action(_menu.StartEnvironmentCleanup));
                        }
                    }));
                }
                catch (InvalidOperationException) { }
            };
            _unifiedWorkspace.FormClosed += delegate { _unifiedWorkspace = null; };
            PositionMenu(_unifiedWorkspace);
            _unifiedWorkspace.Show();
            _unifiedWorkspace.UpdateGameflowState(_lastUnifiedGameflowState);
            _unifiedWorkspace.Activate();
        }

        internal string ApplyUnifiedPetSelection(string id)
        {
            if (!_unifiedWorkspaceEnabled || IsDisposed || _exiting) return "unavailable";
            var selected = AnimalPetCatalog.Visible.FirstOrDefault(item =>
                string.Equals(item.Id, id, StringComparison.Ordinal));
            if (selected == null) return "invalid";
            var oldId = _settings.PetStyleId;
            var oldEnabled = _settings.AnimalPetEnabled;
            try
            {
                _settings.PetStyleId = selected.Id;
                _settings.AnimalPetEnabled = true;
                _settings.Save();
                ActivateAnimalPet();
                if (!_settings.AnimalPetEnabled) return "failed";
                return "enabled";
            }
            catch (Exception exception)
            {
                AppLog.Info("Native desktop pet selection failed: " + exception.GetType().Name);
                _settings.PetStyleId = oldId;
                _settings.AnimalPetEnabled = oldEnabled;
                try { _settings.Save(); } catch { }
                return "failed";
            }
        }

        internal string ApplyUnifiedPetAction(string action)
        {
            if (!_unifiedWorkspaceEnabled || IsDisposed || _exiting) return "unavailable";
            if (action == "disable")
            {
                RestoreDefaultBall();
                return "disabled";
            }
            if (action == "reset")
            {
                ResetAnimalPet();
                return "reset";
            }
            return "invalid";
        }

        internal void EnableCompactLivePilot(ILeagueClientApi league)
        {
            if (_compactPilot != null) return;
            _compactPilot = new CompactLivePilotController(this, league, PositionMenu);
            FormClosed += delegate
            {
                var pilot = _compactPilot;
                _compactPilot = null;
                if (pilot != null) pilot.Dispose();
            };
        }
#endif

        public async void ExitApplication()
        {
            if (_exiting) return;
#if GLASS_WORKBENCH_PREVIEW
            // Do not terminate the process while a confirmed filesystem cleanup is executing.
            if (_unifiedWorkspace != null && !_unifiedWorkspace.IsDisposed &&
                _unifiedWorkspace.HasActiveCleanup) return;
#endif
            _exiting = true;
            CloseMenu();
            try
            {
                var sync = GgmanAutoSyncService.Current;
                if (sync != null)
                    await Task.WhenAny(sync.FlushBeforeExitAsync(), Task.Delay(2000));
            }
            catch (Exception error)
            {
                AppLog.Info("Exit sync deferred: " + error.GetType().Name);
            }
            try { _pets.Stop(); } catch { }
            if (!IsDisposed) Close();
        }

        public void RequestExternalActivation()
        {
            if (_exiting || IsDisposed) return;
            Interlocked.Exchange(ref _externalActivationPending, 1);
            if (!IsHandleCreated) return;

            try
            {
                BeginInvoke(new Action(ShowControlCenterFromExternalActivation));
            }
            catch (ObjectDisposedException)
            {
            }
            catch (InvalidOperationException)
            {
                // The main window can be between construction and message-loop startup. HandleShown
                // consumes the pending flag so a launch during this narrow race is not lost.
            }
        }

        internal void PostReadyReminder(Func<bool> guard)
        {
            if (IsDisposed || _exiting || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed || _exiting || guard == null || !guard()) return;
                    try { _tray.ShowBalloonTip(2500, _ui.AppName, UiTextRuntime.Text(UiTextKeys.LeagueReadyReminderMessage), ToolTipIcon.Info); }
                    catch (Exception error) { AppLog.Info("Ready reminder tray unavailable: " + error.GetType().Name); }
                    if (!guard()) return;
                    try { System.Media.SystemSounds.Exclamation.Play(); }
                    catch (Exception error) { AppLog.Info("Ready reminder audio unavailable: " + error.GetType().Name); }
                    if (!guard()) return;
                    try { LeagueGameRepairService.RequestReadyWindowAttention(); }
                    catch (Exception error) { AppLog.Info("Ready reminder window unavailable: " + error.GetType().Name); }
                }));
            }
            catch (InvalidOperationException) { }
        }

        internal void PostFriendPresenceReminder(string message, Func<bool> guard)
        {
            if (IsDisposed || _exiting || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed || _exiting || guard == null || !guard()) return;
                    try { _tray.ShowBalloonTip(2500, UiTextRuntime.Text(UiTextKeys.LeagueFriendPresenceTitle), message, ToolTipIcon.Info); }
                    catch (Exception error) { AppLog.Info("Friend presence tray unavailable: " + error.GetType().Name); }
                }));
            }
            catch (InvalidOperationException) { }
        }

        public void ApplyGameflowState(LeagueDashboardPhaseState state)
        {
            if (IsDisposed || _exiting) return;
            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action(delegate { ApplyGameflowState(state); }));
                }
                catch (ObjectDisposedException)
                {
                }
                catch (InvalidOperationException)
                {
                }
                return;
            }

#if GLASS_WORKBENCH_PREVIEW
            _lastUnifiedGameflowState = state;
            if (_compactPilot != null) _compactPilot.ObserveGameflowState(state);
            if (_unifiedWorkspace != null && !_unifiedWorkspace.IsDisposed)
                _unifiedWorkspace.UpdateGameflowState(state);
#endif
            var action = _gameflowVisibility.Observe(state, IsDesktopEntryVisible());
            if (action == DesktopEntryGameflowAction.Hide)
            {
                CloseMenu();
                try
                {
                    if (_settings.AnimalPetEnabled) _pets.SetVisible(false);
                }
                catch (Exception exception)
                {
                    AppLog.Info("Desktop pet gameflow hide skipped: " + exception.Message);
                }
                HideBuiltInBall();
                AppLog.Info("GGman desktop entry hidden for in-game Gameflow.");
                return;
            }

            if (action == DesktopEntryGameflowAction.Restore)
            {
                RestoreDesktopEntryAfterGameflow();
                if (_deferredOnlineSnapshot != null)
                {
                    var pending = _deferredOnlineSnapshot;
                    var forced = _deferredOnlineForce;
                    var automatic = _deferredOnlineAutomatic;
                    _deferredOnlineSnapshot = null;
                    _deferredOnlineForce = false;
                    _deferredOnlineAutomatic = false;
                    try
                    {
                        BeginInvoke(new Action(async delegate
                        {
                            if (IsDisposed || _exiting) return;
                            await ShowOnlineCenterAsync(pending, forced, automatic);
                        }));
                    }
                    catch (InvalidOperationException) { }
                }
                AppLog.Info("GGman desktop entry restored after in-game Gameflow.");
            }
        }

        private void RefreshFloatingBallSkin(object sender, EventArgs e)
        {
            if (IsDisposed || _exiting) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(delegate { RefreshFloatingBallSkin(sender, e); })); }
                catch (InvalidOperationException) { }
                return;
            }
            _layeredBall.SetTheme(FacmThemeRuntime.Current);
            AppLog.Info("GGman floating-ball skin applied: " + FacmThemeRuntime.Current.Id);
        }

        internal string FloatingBallSkinIdForSmokeTest
        {
            get { return _layeredBall.CurrentSkinIdForSmokeTest; }
        }

        public void ApplyThemeSelection()
        {
            CloseMenu();
            BeginInvoke(new Action(delegate
            {
                if (IsDisposed || _menu != null) return;
                ToggleMenu();
            }));
        }

        public void OpenPanelThemeSelector()
        {
#if GLASS_WORKBENCH_PREVIEW
            if (TryNavigateUnifiedRoute("appearance")) return;
#endif
            if (_themePickerOpen || IsDisposed) return;
            _themePickerOpen = true;
            try
            {
                CloseMenu();
                using (var picker = new ThemePickerForm(_settings.ThemeId))
                {
                    picker.TopMost = true;
                    if (picker.ShowDialog() != DialogResult.OK) return;
                    _settings.ThemeId = picker.SelectedThemeId;
                    _settings.Save();
                }
                ApplyThemeSelection();
            }
            finally
            {
                _themePickerOpen = false;
            }
        }

        public void OpenPetSelector()
        {
#if GLASS_WORKBENCH_PREVIEW
            if (TryNavigateUnifiedRoute("appearance")) return;
#endif
            if (_petPickerOpen || IsDisposed) return;
            _petPickerOpen = true;
            try
            {
                CloseMenu();
                using (var picker = new AnimalPetPickerForm(_settings.PetStyleId))
                {
                    picker.TopMost = true;
                    if (picker.ShowDialog() != DialogResult.OK) return;
                    _settings.PetStyleId = AnimalPetCatalog.Get(picker.SelectedPetId).Id;
                    _settings.AnimalPetEnabled = true;
                    _settings.Save();
                    ActivateAnimalPet();
                }
            }
            catch (Exception exception)
            {
                AppLog.Error("Animal pet selector failed", exception);
                _settings.AnimalPetEnabled = false;
                _settings.Save();
                _animalPetActive = false;
                ShowBuiltInBall();
                MessageBox.Show("桌宠暂时无法启用，已保留默认悬浮入口。", _ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information); // ui-text-contract: allow
            }
            finally
            {
                _petPickerOpen = false;
            }
        }

        public void ResetAnimalPet()
        {
            try
            {
                if (_pets.IsActive)
                {
                    _pets.ResetToPrimaryScreen();
                    return;
                }

                if (_settings.AnimalPetEnabled)
                {
                    ActivateAnimalPet();
                    _pets.ResetToPrimaryScreen();
                    return;
                }

                ResetBuiltInBallPosition();
            }
            catch (Exception exception)
            {
                AppLog.Info("Animal pet reset skipped: " + exception.Message);
                ShowBuiltInBall();
            }
        }

        public void RestoreDefaultBall()
        {
            try { _pets.Stop(); } catch { }
            _settings.AnimalPetEnabled = false;
            _settings.Save();
            _animalPetActive = false;
            ShowBuiltInBall();
        }

        public void OpenMayhemLookup()
        {
#if GLASS_WORKBENCH_PREVIEW
            if (TryNavigateUnifiedRoute(LeagueHubNavigation.Mayhem)) return;
#endif
            if (_mayhemOpen || IsDisposed) return;
            _mayhemOpen = true;
            try
            {
                CloseMenu();
                using (var form = _mayhem.CreateLookupForm())
                {
                    form.TopMost = true;
                    form.ShowDialog();
                }
            }
            finally
            {
                _mayhemOpen = false;
            }
        }

        public void RunToolA() { TryRunToolA(); }

        internal bool TryRunToolA()
        {
            try
            {
                _tools.RunStandaloneToolA();
                return true;
            }
            catch (Exception exception)
            {
                AppLog.Error("Built-in tool A failed", exception);
                MessageBox.Show("启动内置工具失败：" + exception.Message, _ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error); // ui-text-contract: allow
                return false;
            }
        }

        public void RunToolMode(int mode)
        {
            try
            {
                _tools.RunFixLcu(mode);
            }
            catch (Exception exception)
            {
                AppLog.Error("Built-in mode failed", exception);
                MessageBox.Show("启动内置工具失败：" + exception.Message, _ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error); // ui-text-contract: allow
            }
        }

        public async void OpenUpdateCenter()
        {
#if GLASS_WORKBENCH_PREVIEW
            if (TryNavigateUnifiedRoute("updates")) return;
#endif
            await OpenOnlineCenterAsync();
        }

        public void OpenLogFile()
        {
            try
            {
                var path = AppLog.CurrentLogPath;
                var directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                if (!File.Exists(path)) File.WriteAllText(path, string.Empty);
                Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
            }
            catch (Exception exception)
            {
                MessageBox.Show("无法打开日志：" + exception.Message, _ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error); // ui-text-contract: allow
            }
        }

        internal bool ShowShellGroup(string groupName, Control anchor, Action onClosed)
        {
            if (IsDisposed || _tray == null || _tray.ContextMenuStrip == null) return false;
            var group = ShellMenuGroups.FindGroup(_tray.ContextMenuStrip, groupName);
            if (group == null || group.DropDownItems.Count == 0) return false;

            var dropDown = group.DropDown;
            ToolStripDropDownClosedEventHandler closed = null;
            closed = delegate
            {
                dropDown.Closed -= closed;
                if (onClosed != null) onClosed();
            };
            dropDown.Closed += closed;

            var point = anchor != null && !anchor.IsDisposed
                ? anchor.PointToScreen(new Point(0, anchor.Height + 4))
                : Cursor.Position;
            UiTextRuntime.Apply(_tray.ContextMenuStrip);
            dropDown.Show(point);
            return true;
        }

        private void HandleShown(object sender, EventArgs e)
        {
            RestoreBallPosition();
            ShowBuiltInBall();

            // GGman Shell is the first visible product surface. Keep the default path light: optional
            // VPet payloads are only warmed when the user has actually enabled a desktop pet.
            BeginBackgroundWarmup();

            if (_settings.AnimalPetEnabled)
                BeginInvoke(new Action(ActivateAnimalPet));

            if (Interlocked.CompareExchange(ref _externalActivationPending, 0, 0) != 0)
                BeginInvoke(new Action(ShowControlCenterFromExternalActivation));
            else if (_showGettingStartedOnLaunch && !_startCleanup && !_gameflowVisibility.IsSuppressed)
            {
                _showGettingStartedOnLaunch = false;
                BeginInvoke(new Action(EnsureMenuOpenAndActive));
            }

            if (_startCleanup)
            {
#if GLASS_WORKBENCH_PREVIEW
                if (_unifiedWorkspaceEnabled)
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed || _exiting) return;
                        ShowUnifiedWebWorkbench();
                        if (_unifiedWorkspace != null && !_unifiedWorkspace.IsDisposed)
                            _unifiedWorkspace.OpenFromNativeRoute("cleanup");
                    }));
                    return;
                }
#endif
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed) return;
                    if (_menu == null) ToggleMenu();
                    if (_menu != null && !_menu.IsDisposed)
                        _menu.BeginInvoke(new Action(_menu.StartEnvironmentCleanup));
                    _startCleanup = false;
                }));
                return;
            }

            BeginInvoke(new Action(StartOnlineCheck));
        }

        private void BeginBackgroundWarmup()
        {
            if (_startupWarmupStarted || IsDisposed || _exiting) return;
            _startupWarmupStarted = true;
            var warmPetHost = _settings.AnimalPetEnabled;

            Task.Run(async delegate
            {
                await Task.Delay(180).ConfigureAwait(false);

                try
                {
                    await _tools.WarmupAsync().ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    AppLog.Error("Tool bundle background warmup failed", exception);
                }

                if (!warmPetHost) return;

                try
                {
                    await _pets.WarmupAsync().ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    AppLog.Error("PetHost background warmup failed", exception);
                }
            });
        }

        private void HandleClosed(object sender, FormClosedEventArgs e)
        {
            try { _pets.Stop(); } catch { }
            FacmThemeRuntime.ThemeChanged -= RefreshFloatingBallSkin;
            if (_layeredBall != null) _layeredBall.Dispose();
            _tray.Visible = false;
            var trayMenu = _tray.ContextMenuStrip;
            _tray.ContextMenuStrip = null;
            _tray.Dispose();
            if (trayMenu != null) trayMenu.Dispose();
            if (_menu != null) _menu.Dispose();
#if GLASS_WORKBENCH_PREVIEW
            if (_unifiedWorkspace != null && !_unifiedWorkspace.IsDisposed) _unifiedWorkspace.Dispose();
#endif
            _appIcon.Dispose();
        }

        private ContextMenuStrip BuildTrayMenu()
        {
            var menu = new ContextMenuStrip
            {
                Font = new Font("Microsoft YaHei UI", 9F),
                ShowImageMargin = false
            };

            var open = new ToolStripMenuItem(_ui.Get(UiTextKeys.Open) + _ui.ControlCenter)
            {
                Name = ShellMenuGroups.OpenRootName
            };
            open.Click += delegate { EnsureMenuOpenAndActive(); };

            var cleanup = new ToolStripMenuItem(_ui.Cleanup)
            {
                Name = ShellMenuGroups.CleanupRootName
            };
            cleanup.Click += delegate
            {
                if (_menu == null) ToggleMenu();
                if (_menu != null && !_menu.IsDisposed)
                    _menu.BeginInvoke(new Action(_menu.StartEnvironmentCleanup));
            };

            var league = ShellMenuGroups.CreateRootGroup(
                ShellMenuGroups.LeagueGroupName,
                _ui.Get(UiTextKeys.ShellLeague));
            var more = ShellMenuGroups.CreateRootGroup(
                ShellMenuGroups.MoreGroupName,
                _ui.Get(UiTextKeys.ShellMore));

            var exit = new ToolStripMenuItem(_ui.Exit)
            {
                Name = ShellMenuGroups.ExitRootName
            };
            exit.Click += delegate { ExitApplication(); };

            menu.Items.Add(open);
            menu.Items.Add(cleanup);
            menu.Items.Add(league);
            menu.Items.Add(more);
            menu.Items.Add(exit);

            ShellMenuGroups.AddMoreAction(menu, ShellMenuGroups.MayhemActionName,
                _ui.Get(UiTextKeys.MayhemRanking), 5,
                delegate { OpenMayhemLookup(); });

            ShellMenuGroups.AddMoreAction(menu, "FACM.More.AutomationPresets", _ui.Get(UiTextKeys.AutomationPresetTitle), 8,
                delegate { LeagueHubUiBridge.RequestOpen(this, LeagueHubNavigation.Efficiency); });

            ShellMenuGroups.AddMoreAction(menu, "FACM.More.PanelTheme", _ui.Get(UiTextKeys.PanelTheme), 10,
                delegate { OpenPanelThemeSelector(); });
            ShellMenuGroups.AddMoreAction(menu, "FACM.More.DesktopPet", _ui.Get(UiTextKeys.DesktopPet), 20,
                delegate { OpenPetSelector(); });
            ShellMenuGroups.AddMoreAction(menu, "FACM.More.QueueRestore", _ui.Get(UiTextKeys.LeagueQueueRestoreTitle), 25,
                async delegate
                {
                    var service = LeagueHubUiBridge.UnifiedRepair;
                    if (service == null || IsDisposed || _exiting) return;
                    try
                    {
                        var result = await service.ManageWindowAsync("queue-restore", CancellationToken.None);
                        if (!IsDisposed && !_exiting && result != null)
                            _tray.ShowBalloonTip(2500, _ui.AppName, result.Message, result.Success ? ToolTipIcon.Info : ToolTipIcon.Warning);
                    }
                    catch (Exception error) { AppLog.Info("League queue restore unavailable: " + error.GetType().Name); }
                });
            ShellMenuGroups.AddMoreAction(menu, "FACM.More.RestoreShell", _ui.Get(UiTextKeys.RestoreFloatingBall), 30,
                delegate { RestoreDefaultBall(); });
            ShellMenuGroups.AddMoreAction(menu, "FACM.More.ResetDesktop", _ui.Get(UiTextKeys.PetReset), 40,
                delegate { ResetAnimalPet(); });
            ShellMenuGroups.AddMoreAction(menu, "FACM.More.GettingStarted",
                _ui.Get(UiTextKeys.ShellGettingStartedMenu), 55,
                delegate { OpenGettingStarted(); });
            ShellMenuGroups.AddMoreAction(menu, "FACM.More.Update", _ui.CheckUpdate, 60,
                delegate { OpenUpdateCenter(); });
            ShellMenuGroups.AddMoreAction(menu, "FACM.More.Log", _ui.OpenLog, 70,
                delegate { OpenLogFile(); });

            return menu;
        }

        private void ActivateAnimalPet()
        {
            if (IsDisposed || _exiting || !_settings.AnimalPetEnabled) return;
            try
            {
                _animalPetActive = false;
                ShowBuiltInBall();

                _pets.Activate(
                    _settings.PetStyleId,
                    delegate
                    {
                        if (IsDisposed || _exiting) return;
                        try
                        {
                            BeginInvoke(new Action(delegate
                            {
                                if (!_exiting && !IsDisposed) ToggleMenu();
                            }));
                        }
                        catch { }
                    },
                    delegate
                    {
                        if (IsDisposed || _exiting) return;
                        try
                        {
                            BeginInvoke(new Action(delegate
                            {
                                if (_tray.ContextMenuStrip != null)
                                    _tray.ContextMenuStrip.Show(Cursor.Position);
                            }));
                        }
                        catch { }
                    },
                    delegate
                    {
                        if (IsDisposed || _exiting) return;
                        try
                        {
                            BeginInvoke(new Action(delegate
                            {
                                if (IsDisposed || _exiting || !_settings.AnimalPetEnabled) return;
                                _animalPetActive = true;
                                HideBuiltInBall();
                                if (_gameflowVisibility.IsSuppressed)
                                    _pets.SetVisible(false);
                            }));
                        }
                        catch { }
                    });

                if (_gameflowVisibility.IsSuppressed)
                    _pets.SetVisible(false);
            }
            catch (Exception exception)
            {
                AppLog.Error("Built-in animal pet activation failed", exception);
                _settings.AnimalPetEnabled = false;
                _settings.Save();
                _animalPetActive = false;
                ShowBuiltInBall();
            }
        }

        private bool IsDesktopEntryVisible()
        {
            return Visible || _pets.IsVisible;
        }

        private void RestoreDesktopEntryAfterGameflow()
        {
            if (IsDisposed || _exiting) return;
            try
            {
                if (_settings.AnimalPetEnabled)
                {
                    // SetVisible(true) also records the desired state while VPetHost is still
                    // starting. Keep the lightweight ball visible until the pet reports ready.
                    _pets.SetVisible(true);
                    if (_pets.IsActive)
                    {
                        _animalPetActive = true;
                        HideBuiltInBall();
                        return;
                    }
                }
            }
            catch (Exception exception)
            {
                AppLog.Info("Desktop pet gameflow restore skipped: " + exception.Message);
            }

            ShowBuiltInBall();
        }

        private void BeginBallDrag(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                _tray.ContextMenuStrip.Show(Cursor.Position);
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            _dragging = true;
            _moved = false;
            _dragCursor = Cursor.Position;
            _dragWindow = Location;
            Capture = true;
        }

        private void ContinueBallDrag(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            var delta = new Size(Cursor.Position.X - _dragCursor.X, Cursor.Position.Y - _dragCursor.Y);
            if (Math.Abs(delta.Width) + Math.Abs(delta.Height) > 4) _moved = true;
            var proposed = _dragWindow + delta;
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            proposed.X = Math.Max(area.Left - Width / 3, Math.Min(proposed.X, area.Right - Width * 2 / 3));
            proposed.Y = Math.Max(area.Top, Math.Min(proposed.Y, area.Bottom - Height));
            Location = proposed;
            CloseMenu();
        }

        private void EndBallDrag(object sender, MouseEventArgs e)
        {
            if (!_dragging || e.Button != MouseButtons.Left) return;
            _dragging = false;
            Capture = false;
            if (_moved) SaveBallPosition();
            else ToggleMenu();
        }

        private void RestoreBallPosition()
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            if (_settings.BallX == int.MinValue || _settings.BallY == int.MinValue)
            {
                Location = new Point(area.Right - Width - 18, area.Top + (area.Height - Height) / 2);
                return;
            }

            var saved = new Point(_settings.BallX, _settings.BallY);
            var screen = Screen.FromPoint(saved);
            area = screen.WorkingArea;
            Location = new Point(
                Math.Max(area.Left - Width / 3, Math.Min(saved.X, area.Right - Width * 2 / 3)),
                Math.Max(area.Top, Math.Min(saved.Y, area.Bottom - Height)));
        }

        private void ResetBuiltInBallPosition()
        {
            _settings.BallX = int.MinValue;
            _settings.BallY = int.MinValue;
            _settings.Save();
            RestoreBallPosition();
            ShowBuiltInBall();
            AppLog.Info("GGman shell reset to default position: " + Left + "," + Top);
        }

        private void SaveBallPosition()
        {
            _settings.BallX = Left;
            _settings.BallY = Top;
            _settings.Save();
        }

        private void ShowBuiltInBall()
        {
            if (IsDisposed || _exiting) return;
            if (_gameflowVisibility.IsSuppressed)
            {
                if (Visible) HideBuiltInBall();
                return;
            }
            _animalPetActive = false;
            RestoreBallPosition();
            if (!Visible) Show();
            TopMost = true;
        }

        private void HideBuiltInBall()
        {
            if (IsDisposed || _exiting) return;
            SaveBallPosition();
            if (Visible) Hide();
        }

        private async void StartOnlineCheck()
        {
            if (_onlineCheckStarted || IsDisposed) return;
            _onlineCheckStarted = true;

            try
            {
                await Task.Delay(900);
                if (IsDisposed) return;

                var snapshot = await _online.FetchSnapshotAsync(CancellationToken.None);
                if (IsDisposed || _exiting || snapshot == null) return;
                if (!string.IsNullOrWhiteSpace(snapshot.ErrorMessage) && snapshot.Announcement == null) return;

                if (!snapshot.UpdateAvailable && !snapshot.ForceUpdateRequired &&
                    snapshot.AnnouncementPending != null)
                {
                    snapshot.Announcement = await snapshot.AnnouncementPending;
                    snapshot.AnnouncementPending = null;
                    if (IsDisposed || _exiting) return;
                }

                var announcement = snapshot.Announcement;
                var newPopupAnnouncement = announcement != null &&
                                           announcement.Enabled &&
                                           announcement.Popup &&
                                           !string.IsNullOrWhiteSpace(announcement.Id) &&
                                           !string.Equals(announcement.Id, _settings.LastAnnouncementId, StringComparison.Ordinal);

                if (snapshot.ForceUpdateRequired)
                {
                    await ShowOnlineCenterAsync(snapshot, true, false);
                    return;
                }

                if (snapshot.UpdateAvailable && _settings.AutoUpdateEnabled)
                {
                    await ShowOnlineCenterAsync(snapshot, false, true);
                    return;
                }

                if (newPopupAnnouncement && string.IsNullOrWhiteSpace(snapshot.ErrorMessage))
                {
                    _settings.LastAnnouncementId = announcement.Id;
                    _settings.Save();
                    await ShowOnlineCenterAsync(snapshot, false, false);
                    return;
                }

                if (snapshot.UpdateAvailable)
                {
                    _tray.ShowBalloonTip(6000, _ui.AppName, "检测到可用的新版本，可点击“" + _ui.CheckUpdate + "”处理。", ToolTipIcon.Info); // ui-text-contract: allow
                }
                else if (announcement != null && announcement.Enabled &&
                         !string.IsNullOrWhiteSpace(announcement.Id) &&
                         !string.Equals(announcement.Id, _settings.LastAnnouncementId, StringComparison.Ordinal))
                {
                    _settings.LastAnnouncementId = announcement.Id;
                    _settings.Save();
                    _tray.ShowBalloonTip(
                        6000,
                        string.IsNullOrWhiteSpace(announcement.Title) ? _ui.AppName + " 公告" : announcement.Title, // ui-text-contract: allow
                        TrimBalloonText(announcement.Body),
                        ToolTipIcon.Info);
                }
            }
            catch (Exception exception)
            {
                AppLog.Error("Startup online check failed", exception);
            }
        }

        private async Task OpenOnlineCenterAsync()
        {
            if (_onlineCenterOpen || IsDisposed) return;
            try
            {
                _tray.ShowBalloonTip(1800, _ui.AppName, "正在读取更新与公告...", ToolTipIcon.Info); // ui-text-contract: allow
                var snapshot = await _online.FetchSnapshotAsync(CancellationToken.None);
                await ShowOnlineCenterAsync(snapshot, snapshot.ForceUpdateRequired, false);
            }
            catch (Exception exception)
            {
                AppLog.Error("Open update center failed", exception);
                MessageBox.Show("检查更新失败：" + exception.Message, _ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error); // ui-text-contract: allow
            }
        }

        private Task ShowOnlineCenterAsync(OnlineSnapshot snapshot, bool forceMode, bool automaticPrompt)
        {
            if (_onlineCenterOpen || IsDisposed || _exiting) return Task.CompletedTask;
            if (_gameflowVisibility.IsSuppressed)
            {
                // No automatic update, forced-update or announcement modal may
                // steal foreground from an ongoing match. Preserve the validated
                // online snapshot and reopen after desktop entry restoration.
                _deferredOnlineSnapshot = snapshot;
                _deferredOnlineForce = forceMode;
                _deferredOnlineAutomatic = automaticPrompt;
                return Task.CompletedTask;
            }
#if GLASS_WORKBENCH_PREVIEW
            if (_unifiedWorkspaceEnabled)
            {
                if (_unifiedPromptForce && !forceMode && _unifiedPromptSnapshot != null)
                    snapshot = _unifiedPromptSnapshot;
                _unifiedPromptSnapshot = snapshot;
                _unifiedPromptForce |= forceMode;
                _unifiedPromptAutomatic = !_unifiedPromptForce && automaticPrompt;
                ShowUnifiedWebWorkbench();
                if (_unifiedWorkspace != null && !_unifiedWorkspace.IsDisposed)
                    _unifiedWorkspace.PresentOnlineSnapshot(snapshot, _unifiedPromptForce, _unifiedPromptAutomatic);
                return Task.CompletedTask;
            }
#endif
            _onlineCenterOpen = true;
            try
            {
                CloseMenu();
                using (var form = new OnlineCenterForm(this, _settings, snapshot, forceMode))
                {
                    if (automaticPrompt)
                        form.Shown += async delegate { await form.BeginAutomaticUpdateAsync(); };
                    form.ShowDialog();
                }
            }
            finally
            {
                _onlineCenterOpen = false;
            }
            return Task.CompletedTask;
        }

        private void ShowControlCenterFromExternalActivation()
        {
            if (Interlocked.Exchange(ref _externalActivationPending, 0) == 0 || IsDisposed || _exiting) return;
            EnsureMenuOpenAndActive();
        }

        private void EnsureMenuOpenAndActive()
        {
            if (IsDisposed || _exiting) return;

#if GLASS_WORKBENCH_PREVIEW
            if (_unifiedWorkspaceEnabled)
            {
                ShowUnifiedWebWorkbench();
                return;
            }
            if (_compactPilot != null)
            {
                _compactPilot.Show();
                return;
            }
#endif

            if (_menu != null && !_menu.IsDisposed)
            {
                if (!_menu.Visible) _menu.Show();
                _menu.TopMost = true;
                _menu.BringToFront();
                _menu.Activate();
                return;
            }

            _menu = new CompactMenuForm(this, _settings, _ui, _cleanup);
            _menu.FormClosed += delegate { _menu = null; };

            // DesktopLauncherEnhancer trims the legacy 680px shell down to the compact launcher.
            // Prepare that geometry before positioning or showing the window so Windows never has to
            // display the old full-height surface and then erase the cropped area on the desktop.
            DesktopLauncherEnhancer.Apply(_menu);
            PositionMenu(_menu);
            _menu.Show();
            _menu.Activate();
        }

        private void ToggleMenu()
        {
#if GLASS_WORKBENCH_PREVIEW
            if (_unifiedWorkspaceEnabled)
            {
                if (_unifiedWorkspace != null && !_unifiedWorkspace.IsDisposed &&
                    _unifiedWorkspace.RequiresForcedOnlineUpdate)
                {
                    _unifiedWorkspace.BringToFront();
                    _unifiedWorkspace.Activate();
                    return;
                }
                if (_unifiedWorkspace != null && _unifiedWorkspace.Visible)
                    _unifiedWorkspace.Dismiss();
                else ShowUnifiedWebWorkbench();
                return;
            }
            if (_compactPilot != null)
            {
                if (_compactPilot.Visible) _compactPilot.Hide();
                else _compactPilot.Show();
                return;
            }
#endif
            if (_menu != null)
            {
                CloseMenu();
                return;
            }

            EnsureMenuOpenAndActive();
        }

        internal void PositionUnifiedWorkspace(Form window)
        {
            if (window == null || window.IsDisposed) return;
            PositionMenu(window);
        }

        private void PositionMenu(Form menu)
        {
            if (Visible && !_animalPetActive)
            {
                var area = Screen.FromControl(this).WorkingArea;
                var openLeft = Left > area.Left + area.Width / 2;
                var x = openLeft ? Left - menu.Width - 14 : Right + 14;
                var y = Top + Height / 2 - menu.Height / 2;
                x = Math.Max(area.Left + 8, Math.Min(x, area.Right - menu.Width - 8));
                y = Math.Max(area.Top + 8, Math.Min(y, area.Bottom - menu.Height - 8));
                menu.Location = new Point(x, y);
                return;
            }

            var cursor = Cursor.Position;
            var cursorArea = Screen.FromPoint(cursor).WorkingArea;
            var cursorX = cursor.X + 18;
            if (cursorX + menu.Width > cursorArea.Right - 8) cursorX = cursor.X - menu.Width - 18;
            var cursorY = cursor.Y - menu.Height / 2;
            cursorX = Math.Max(cursorArea.Left + 8, Math.Min(cursorX, cursorArea.Right - menu.Width - 8));
            cursorY = Math.Max(cursorArea.Top + 8, Math.Min(cursorY, cursorArea.Bottom - menu.Height - 8));
            menu.Location = new Point(cursorX, cursorY);
        }

        internal static string DisplayMajorMinorVersion()
        {
            Version version;
            if (Version.TryParse(Application.ProductVersion, out version))
                return version.Major + "." + version.Minor;
            return Application.ProductVersion ?? string.Empty;
        }

        private static string TrimBalloonText(string value)
        {
            var text = (value ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
            return text.Length <= 240 ? text : text.Substring(0, 237) + "...";
        }
    }
}
