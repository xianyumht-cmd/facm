using System;
using System.Drawing;
using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using FACM.League;
using FACM.AppHost.Modules;
using FACM.Services;
using FACM.Theming;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace FACM.Presentation.Glass
{
    // One native shell and one WebView2 owner for all business routes.
    internal sealed partial class UnifiedWorkspaceForm : Form
    {
        private const string HtmlResource = "FACM.Presentation.Glass.GGman-Unified-Workspace.html";
        private const int StartupTimeoutMs = 20000;
        private const int WmNcLButtonDown = 0x00A1;
        private const int HtCaption = 2;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

        private readonly UnifiedWorkspaceNavigation _navigation = new UnifiedWorkspaceNavigation();
        private readonly MainForm _ownerBall;
        private readonly UiTextCatalog _ui;
        private readonly AppSettings _settings;
        private readonly CleanupModule _cleanup;
        private readonly WebView2 _browser;
        private readonly Panel _loadingSurface;
        private readonly System.Windows.Forms.Timer _startupTimer;
        private readonly System.Windows.Forms.Timer _storageBrowserTimer;
        private readonly Stopwatch _startupStopwatch = new Stopwatch();
        private bool _starting;
        private bool _resourcesReleased;
        private Task<CoreWebView2Environment> _environmentCreation;
        private bool _ready;
        private bool _navigationSucceeded;
        private bool _documentReady;
        private bool _embeddedNavigationPending;
        private bool _embeddedNavigationStarted;
        private ulong _embeddedNavigationId;
        private bool _closing;
        private bool _browserUnavailable;
        private bool _userMovedWindow;
        private Size _roundedRegionSize;
        private bool _sidebarOpen = true;
        private int _roundedRegionArc;
        private readonly UnifiedWorkspaceIdleBrowser _idleBrowser = new UnifiedWorkspaceIdleBrowser();
        internal event Action BrowserUnavailable;
        internal event Action WorkspaceReady;

        internal UnifiedWorkspaceForm(MainForm ownerBall, UiTextCatalog ui,
            AppSettings settings, CleanupModule cleanup)
        {
            _ownerBall = ownerBall ?? throw new ArgumentNullException(nameof(ownerBall));
            _ui = ui ?? throw new ArgumentNullException(nameof(ui));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _cleanup = cleanup ?? throw new ArgumentNullException(nameof(cleanup));
            Text = ui.AppName;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;
            BackColor = FacmDesignSystem.Canvas;
            ForeColor = FacmDesignSystem.Text;
            Font = new Font("Microsoft YaHei UI", 9F);
            TopMost = true;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = UnifiedWorkspaceNavigation.ResolveSidebarSize(Screen.PrimaryScreen.WorkingArea, string.Empty, 1F, _sidebarOpen);

            var palette = FacmThemeRuntime.Current;
            _browser = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = palette.Background
            };
            _loadingSurface = CreateLoadingSurface(ui, palette);
            _storageBrowserTimer = new System.Windows.Forms.Timer { Interval = 60000 };
            _storageBrowserTimer.Tick += async delegate
            {
                if (!_ready || _closing || IsDisposed || _browserUnavailable || !Visible) return;
                var core = _browser.CoreWebView2;
                if (core != null && !core.IsSuspended) await UnifiedWebView2Bundle.MaintainProfileCacheAsync(core);
            };
            _startupTimer = new System.Windows.Forms.Timer { Interval = StartupTimeoutMs };
            _startupTimer.Tick += delegate
            {
                if (!Visible) { _startupTimer.Stop(); return; }
                FailWebWorkspace("startup timeout; content handshake not received within " +
                    StartupTimeoutMs + "ms", null);
            };
            Controls.Add(_browser);
            Controls.Add(_loadingSurface);
            _loadingSurface.BringToFront();
            Resize += delegate { ApplyRoundedRegion(); };
            DpiChanged += delegate
            {
                if (!IsHandleCreated || IsDisposed || _closing) return;
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed || _closing) return;
                        ResizeForRoute(!_navigation.IsHome);
                        ApplyRoundedRegion();
                    }));
                }
                catch (InvalidOperationException) { }
            };
            Shown += async delegate
            {
                ApplyRoundedRegion();
                ResumeStartupBudget();
                await InitializeAsync();
            };
            FormClosing += HandleClosing;
            VisibleChanged += HandleWorkspaceVisibility;
            FormClosed += delegate { ReleaseWorkspaceResources(); };
        }

        private void ResumeStartupBudget()
        {
            if (!Visible || _ready || _closing || _browserUnavailable || _resourcesReleased) return;
            _startupStopwatch.Start();
            _startupTimer.Interval = RemainingStartupBudget(_startupStopwatch.ElapsedMilliseconds);
            _startupTimer.Start();
        }

        internal static int RemainingStartupBudget(long elapsed)
        {
            return (int)Math.Max(1L, StartupTimeoutMs - Math.Max(0L, elapsed));
        }

        private void HandleWorkspaceVisibility(object sender, EventArgs args)
        {
            if (_closing || _resourcesReleased || IsDisposed) return;
            if (!Visible)
            {
                _startupTimer.Stop();
                _startupStopwatch.Stop();
                CancelLiveRead();
                CancelStartupDiagnostic();
                UnhookCloudEvents();
                UnhookLocalStats();
                _idleBrowser.VisibilityChanged(false);
                QueueIdleSuspend();
                return;
            }
            _idleBrowser.VisibilityChanged(true);
            ResumeIdleBrowser();
            if (!_ready)
            {
                if (_starting) ResumeStartupBudget();
                return;
            }
            SyncWebNavigation();
            SyncGameflowState();
            SyncThemeOptions();
            UnifiedWorkspaceShardCatalog.Ready(this, _navigation.Current);
        }

        private bool CanSuspendIdleBrowser()
        {
            return !Visible && _ready && !_closing && !_resourcesReleased && !_browserUnavailable && !IsDisposed &&
                _navigation.IsHome && !RequiresForcedOnlineUpdate && !OnlineInstalling && !HasActiveCleanup &&
                _browser.CoreWebView2 != null;
        }

        private void QueueIdleSuspend()
        {
            try
            {
                if (!CanSuspendIdleBrowser() || !IsHandleCreated || !_idleBrowser.TryQueue()) return;
                // Let WinForms propagate the hidden state to the native controller first.
                BeginInvoke(new Action(RunIdleSuspend));
            }
            catch (Exception error)
            {
                _idleBrowser.CancelQueued();
                AppLog.Info("Unified workspace idle scheduling unavailable: " + error.GetType().Name);
            }
        }

        private async void RunIdleSuspend()
        {
            bool eligible;
            try { eligible = CanSuspendIdleBrowser(); }
            catch (Exception error)
            {
                _idleBrowser.CancelQueued();
                AppLog.Info("Unified workspace idle eligibility unavailable: " + error.GetType().Name);
                return;
            }
            if (!_idleBrowser.TryBegin(eligible, out var generation)) return;
            var accepted = false;
            try
            {
                var core = _browser.CoreWebView2;
                if (core != null) accepted = core.IsSuspended || await core.TrySuspendAsync();
                if (CanSuspendIdleBrowser())
                    AppLog.Info(accepted ? "Unified workspace browser idle suspension accepted." :
                        "Unified workspace browser idle suspension declined.");
            }
            catch (Exception error) { AppLog.Info("Unified workspace idle suspension unavailable: " + error.GetType().Name); }
            finally
            {
                var action = _idleBrowser.Complete(generation);
                if (!_closing && !_resourcesReleased && !_browserUnavailable && !IsDisposed)
                {
                    try
                    {
                        if (action == UnifiedWorkspaceIdleBrowser.Completion.Resume || !CanSuspendIdleBrowser())
                        {
                            ResumeIdleBrowser();
                            if (Visible && _ready)
                            {
                                SyncWebNavigation();
                                SyncGameflowState();
                                SyncThemeOptions();
                            }
                        }
                        else if (action == UnifiedWorkspaceIdleBrowser.Completion.QueueAgain) QueueIdleSuspend();
                    }
                    catch (Exception error) { AppLog.Info("Unified workspace idle reconciliation unavailable: " + error.GetType().Name); }
                }
            }
        }

        private void ResumeIdleBrowser()
        {
            if (!_ready || _closing || _resourcesReleased || _browserUnavailable || IsDisposed) return;
            try
            {
                var core = _browser.CoreWebView2;
                if (core != null && core.IsSuspended) core.Resume();
            }
            catch (Exception error) { AppLog.Info("Unified workspace idle resume unavailable: " + error.GetType().Name); }
        }

        private void ReleaseWorkspaceResources()
        {
            if (_resourcesReleased) return;
            _resourcesReleased = true;
            UiTextRuntime.CatalogChanged -= SyncGroupInvite;
            _closing = true;
            _idleBrowser.Stop();
            VisibleChanged -= HandleWorkspaceVisibility;
            _startupTimer.Stop();
            _startupTimer.Dispose();
            _storageBrowserTimer.Stop();
            _storageBrowserTimer.Dispose();
            UnifiedWorkspaceShardCatalog.CancelOutside(this, null);
            UnhookCloudEvents();
            UnhookLocalStats();
            try
            {
                var core = _browser.CoreWebView2;
                if (core != null) { core.WebMessageReceived -= HandleWebMessage; core.Stop(); }
            }
            catch (Exception exception) { AppLog.Info("Unified workspace WebView2 shutdown: " + exception.GetType().Name); }
            _browser.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ReleaseWorkspaceResources();
            base.Dispose(disposing);
        }

        private static Panel CreateLoadingSurface(UiTextCatalog ui, ThemeDefinition palette)
        {
            var surface = new Panel { Dock = DockStyle.Fill, BackColor = palette.Background };
            var title = new Label
            {
                AutoSize = true,
                Text = ui.AppName,
                Font = new Font("Microsoft YaHei UI", 17F, FontStyle.Bold),
                ForeColor = palette.TextPrimary,
                BackColor = Color.Transparent
            };
            var status = new Label
            {
                AutoSize = true,
                Text = UiTextRuntime.Text(UiTextKeys.UnifiedWorkspaceOpening),
                Font = new Font("Microsoft YaHei UI", 9F),
                ForeColor = palette.TextMuted,
                BackColor = Color.Transparent
            };
            surface.Controls.Add(title);
            surface.Controls.Add(status);
            surface.Resize += delegate
            {
                title.Location = new Point(Math.Max(0, (surface.ClientSize.Width - title.Width) / 2),
                    Math.Max(0, (surface.ClientSize.Height - title.Height) / 2 - 18));
                status.Location = new Point(Math.Max(0, (surface.ClientSize.Width - status.Width) / 2),
                    title.Bottom + 12);
            };
            surface.PerformLayout();
            title.Location = new Point(Math.Max(0, (surface.ClientSize.Width - title.Width) / 2),
                Math.Max(0, (surface.ClientSize.Height - title.Height) / 2 - 18));
            status.Location = new Point(Math.Max(0, (surface.ClientSize.Width - status.Width) / 2), title.Bottom + 12);
            return surface;
        }

        internal bool HasActiveCleanup { get { return _cleanupAdapter != null && _cleanupAdapter.IsExecuting; } }

        private async Task InitializeAsync()
        {
            if (_starting || IsDisposed) return;
            _starting = true;
            AppLog.Info("Unified workspace WebView2 initialization started.");
            try
            {
                _environmentCreation = UnifiedWebView2Bundle.GetEnvironmentAsync();
                var environment = await _environmentCreation;
                if (IsDisposed || _browserUnavailable) return;
                await _browser.EnsureCoreWebView2Async(environment);
                if (IsDisposed || _browserUnavailable || _browser.CoreWebView2 == null) return;

                AppLog.Info("Unified workspace WebView2 environment ready; runtime=" +
                    environment.BrowserVersionString);

                var core = _browser.CoreWebView2;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreHostObjectsAllowed = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsWebMessageEnabled = true;
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                core.NavigationStarting += delegate(object sender, CoreWebView2NavigationStartingEventArgs args)
                {
                    if (IsExpectedEmbeddedNavigation(_embeddedNavigationPending, _embeddedNavigationStarted))
                    {
                        _embeddedNavigationStarted = true;
                        _embeddedNavigationId = args.NavigationId;
                        AppLog.Info("Unified workspace embedded HTML navigation started; id=" +
                            args.NavigationId + "; uri=" + DescribeNavigationUri(args.Uri));
                        return;
                    }
                    args.Cancel = true;
                    AppLog.Info("Unified workspace blocked external navigation; id=" +
                        args.NavigationId + "; uri=" + DescribeNavigationUri(args.Uri));
                };
                core.NewWindowRequested += delegate(object sender, CoreWebView2NewWindowRequestedEventArgs args)
                {
                    args.Handled = true;
                };
                core.PermissionRequested += delegate(object sender, CoreWebView2PermissionRequestedEventArgs args)
                {
                    args.State = CoreWebView2PermissionState.Deny;
                };
                core.DownloadStarting += delegate(object sender, CoreWebView2DownloadStartingEventArgs args)
                {
                    args.Cancel = true;
                };
                core.WebMessageReceived += HandleWebMessage;
                core.ProcessFailed += delegate(object sender, CoreWebView2ProcessFailedEventArgs args)
                {
                    if (IsDisposed || _browserUnavailable) return;
                    AppLog.Info("Unified workspace WebView2 process failure: " + args.ProcessFailedKind);
                    if (args.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited ||
                        args.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited ||
                        args.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
                        FailWebWorkspace("browser or renderer process failed", null);
                };
                core.NavigationCompleted += delegate(object sender, CoreWebView2NavigationCompletedEventArgs args)
                {
                    if (IsDisposed || _browserUnavailable) return;
                    if (!IsExpectedNavigationCompletion(_embeddedNavigationStarted,
                        _embeddedNavigationId, args.NavigationId))
                    {
                        if (!args.IsSuccess)
                            AppLog.Info("Unified workspace ignored unrelated navigation completion; id=" +
                                args.NavigationId + "; status=" + args.WebErrorStatus);
                        return;
                    }
                    _embeddedNavigationPending = false;
                    if (!args.IsSuccess)
                    {
                        FailWebWorkspace("navigation failed: " + args.WebErrorStatus, null);
                        return;
                    }
                    _navigationSucceeded = true;
                    CompleteWebWorkspaceReady();
                };
                _embeddedNavigationPending = true;
                core.NavigateToString(ReadEmbeddedHtml());
            }
            catch (Exception exception)
            {
                FailWebWorkspace("initialization failed", exception);
            }
        }

        private void CompleteWebWorkspaceReady()
        {
            if (!HasCompletedStartup(_navigationSucceeded, _documentReady) || _ready || IsDisposed ||
                _browserUnavailable || _closing) return;
            _startupTimer.Stop();
            _startupStopwatch.Stop();
            _ready = true;
            UiTextRuntime.CatalogChanged += SyncGroupInvite;
            _storageBrowserTimer.Start();
            _loadingSurface.Hide();
            AppLog.Info("Unified workspace WebView2 HTML content ready; startup=" +
                _startupStopwatch.ElapsedMilliseconds + "ms.");
            if (WorkspaceReady != null) WorkspaceReady();
            SyncWebNavigation();
            SyncGameflowState();
            SyncThemeOptions();
            if (Visible) UnifiedWorkspaceShardCatalog.Ready(this, _navigation.Current);
            else QueueIdleSuspend();
        }

        private static bool HasCompletedStartup(bool navigationSucceeded, bool documentReady)
        {
            return navigationSucceeded && documentReady;
        }

        private bool DispatchObservationOnUi(Action work)
        {
            if (IsDisposed || _closing || !IsHandleCreated) return false;
            // Always defer, including UI-thread service events, to avoid reentrant
            // rendering and let multiple changes share a single state publication.
            try { BeginInvoke(work); return true; }
            catch (InvalidOperationException) { return false; }
        }

        private bool CanPublishOnRoute(string route, string relatedRoute = null)
        {
            return Visible && !IsDisposed && !_closing && _ready && _browser.CoreWebView2 != null &&
                (_navigation.Current == route ||
                 (relatedRoute != null && _navigation.Current == relatedRoute));
        }

        private static bool IsExpectedEmbeddedNavigation(bool pending, bool alreadyStarted)
        {
            return pending && !alreadyStarted;
        }

        private static bool IsExpectedNavigationCompletion(bool started, ulong expectedId, ulong completedId)
        {
            return started && expectedId == completedId;
        }

        private static string DescribeNavigationUri(string value)
        {
            Uri uri;
            if (!Uri.TryCreate(value, UriKind.Absolute, out uri)) return "<invalid>";
            if (string.Equals(uri.Scheme, "about", StringComparison.OrdinalIgnoreCase))
                return value.Length <= 96 ? value : value.Substring(0, 96);
            if (string.Equals(uri.Scheme, "data", StringComparison.OrdinalIgnoreCase))
                return "data:<embedded-content;length=" + value.Length + ">";
            if (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                // Never record a URL's query, fragment or credentials in application logs.
                var safe = uri.Scheme + "://" + uri.Host +
                    (uri.IsDefaultPort ? string.Empty : ":" + uri.Port) + uri.AbsolutePath;
                return safe.Length <= 192 ? safe : safe.Substring(0, 192);
            }
            return uri.Scheme + ":<redacted>";
        }

        private void FailWebWorkspace(string reason, Exception exception)
        {
            if (IsDisposed || _browserUnavailable || _closing) return;
            _startupTimer.Stop();
            _browserUnavailable = true;
            _ready = false;
            UnifiedWebView2Bundle.InvalidateEnvironment(_environmentCreation);
            if (exception == null)
                AppLog.Info("Unified workspace WebView2 fallback: " + reason);
            else
                AppLog.Error("Unified workspace WebView2 fallback: " + reason, exception);
            if (BrowserUnavailable != null) BrowserUnavailable();
            Close();
        }

        // The orb dismisses the desktop UI without tearing down the browser engine.
        // Returning home cancels page-owned reads; the League service modules keep running.
        internal bool Dismiss()
        {
            if (IsDisposed || _closing || !CanDismiss(_browserUnavailable, _ownerBall.IsExiting,
                RequiresForcedOnlineUpdate, OnlineInstalling, HasActiveCleanup)) return false;
            ReturnHome();
            Hide();
            return true;
        }

        private static bool CanDismiss(bool browserUnavailable, bool exiting, bool forceRequired,
            bool installing, bool cleaning)
        {
            return !browserUnavailable && !exiting && !forceRequired && !installing && !cleaning;
        }

        private void HandleWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (IsDisposed || _closing || _browserUnavailable) return;
            string message;
            try { message = e.TryGetWebMessageAsString(); }
            catch { return; }
            if (message == "shell-ready")
            {
                _documentReady = true;
                CompleteWebWorkspaceReady();
                return;
            }
            if (!_ready || !Visible) return;
            if (message == "close")
            {
                RequestCloseFromWeb();
                return;
            }
            if (message == "drag")
            {
                if (WindowState != FormWindowState.Normal) return;
                _userMovedWindow = true;
                ReleaseCapture();
                SendMessage(Handle, WmNcLButtonDown, new IntPtr(HtCaption), IntPtr.Zero);
                return;
            }
            if (RequiresForcedOnlineUpdate && message != "updates-refresh" &&
                message != "updates-install" && message != "updates-stop" && message != "updates-exit" &&
                message != "updates-link") return;
            // Required updates own the interaction even if a previous page was still active.
            if (message == "sidebar:open" || message == "sidebar:close")
            {
                if (HasActiveCleanup || OnlineInstalling) return;
                _sidebarOpen = message == "sidebar:open";
                ResizeForRoute(!_navigation.IsHome);
                SyncSidebarState();
                return;
            }
            if (message != null && message.StartsWith("open-section:", StringComparison.Ordinal))
            {
                if (HasActiveCleanup || OnlineInstalling) return;
                var destination = message.Substring("open-section:".Length);
                if (!UnifiedWorkspaceNavigation.TryResolveSection(destination, out var route)) return;
                OpenRoute(route);
                if (_navigation.Current == route && CanPublishOnRoute(route))
                    _browser.CoreWebView2.PostWebMessageAsString("section:" + destination);
                return;
            }
            if (_navigation.IsHome && !RequiresForcedOnlineUpdate && !HasActiveCleanup && !OnlineInstalling)
            {
                if (message != null && message.StartsWith("toggle:", StringComparison.Ordinal))
                {
                    var request = message.Substring("toggle:".Length);
                    if (UnifiedWorkspaceQuickToolsAdapter.IsHomeSetting(request)) ApplyQuickSetting(request);
                    return;
                }
                if (message == "join-ggking" || message == "join-ggking-web")
                {
                    OpenGroupInvite(message == "join-ggking-web");
                    return;
                }
                if (message == "quick-action:close-lobby") { CloseQuickLobby(); return; }
                if (message == "repair-action:window" || message == "repair-action:restart")
                { ApplyRepairAction(message.Substring("repair-action:".Length)); return; }
            }
            var activeRoute = RequiresForcedOnlineUpdate ? "updates" : _navigation.Current;
            if (UnifiedWorkspaceShardCatalog.TryHandle(this, activeRoute, message)) return;
            if (message == "back")
            {
                NavigateBack();
                return;
            }
            if (message == "home")
            {
                ReturnHome();
                return;
            }
            if (message != null && message.StartsWith("open:", StringComparison.Ordinal))
                OpenRoute(message.Substring(5));
        }

        internal void OpenFromNativeRoute(string route)
        {
            if (IsDisposed || _closing || !IsRouteAllowedDuringForcedUpdate(RequiresForcedOnlineUpdate, route) ||
                !UnifiedWorkspaceNavigation.IsAllowed(route)) return;
            OpenNativeRoute(route, true, revealTarget: true);
        }

        private void OpenRoute(string route)
        {
            OpenNativeRoute(route, true);
        }

        private void OpenNativeRoute(string route, bool pushHistory, bool revealTarget = false)
        {
            if (!UnifiedWorkspaceNavigation.IsAllowed(route)) return;
            if (!IsRouteAllowedDuringForcedUpdate(RequiresForcedOnlineUpdate, route) || OnlineInstalling) return;
            if (HasActiveCleanup) { PostUnifiedCleanupStatus("deleting"); return; }
            // A native menu entry has no sidebar tile click to dismiss a narrow overlay.
            if (revealTarget && _sidebarOpen && !RequiresForcedOnlineUpdate &&
                UnifiedWorkspaceNavigation.SidebarCoversPage(Screen.FromControl(this).WorkingArea, route, DeviceDpi / 96F))
                _sidebarOpen = false;
            if (_navigation.Current == LeagueHubNavigation.Efficiency && route == LeagueHubNavigation.Efficiency)
                CancelQuickInsights();
            UnifiedWorkspaceShardCatalog.CancelOutside(this, route);
            if (UnifiedWorkspaceShardCatalog.TryOpen(this, route, pushHistory)) return;
            // An allowed but unregistered route is a contract failure, never a native dialog.
            AppLog.Info("Unified workspace rejected an unmapped route: " + route);
        }

        private void NavigateBack()
        {
            if (RequiresForcedOnlineUpdate || OnlineInstalling) return;
            if (HasActiveCleanup) { PostUnifiedCleanupStatus("deleting"); return; }
            if (_navigation.IsHome) return;
            UnifiedWorkspaceShardCatalog.CancelOutside(this, null);
            _navigation.Back();
            if (_navigation.IsHome) ShowHome();
            else OpenNativeRoute(_navigation.Current, false);
        }

        private void ReturnHome()
        {
            if (RequiresForcedOnlineUpdate || OnlineInstalling) return;
            if (HasActiveCleanup) { PostUnifiedCleanupStatus("deleting"); return; }
            UnifiedWorkspaceShardCatalog.CancelOutside(this, null);
            _navigation.Home();
            ShowHome();
        }

        private void ShowHome()
        {
            _browser.Dock = DockStyle.Fill;
            ResizeForRoute(false);
            SyncWebNavigation();
        }

        private void ResizeForRoute(bool detail)
        {
            if (IsDisposed) return;
            var area = Screen.FromControl(this).WorkingArea;
            var size = UnifiedWorkspaceNavigation.ResolveSidebarSize(area,
                detail ? _navigation.Current : string.Empty,
                Math.Max(1F, DeviceDpi / 96F), _sidebarOpen && !RequiresForcedOnlineUpdate);
            var original = Location;
            MinimumSize = Size.Empty;
            ClientSize = size;
            // A route can change radius without raising Resize if dimensions match.
            ApplyRoundedRegion();
            if (!_userMovedWindow && _ownerBall.Visible)
            {
                _ownerBall.PositionUnifiedWorkspace(this);
                return;
            }
            Location = new Point(
                Math.Max(area.Left + 2, Math.Min(original.X, area.Right - Width - 2)),
                Math.Max(area.Top + 2, Math.Min(original.Y, area.Bottom - Height - 2)));
        }

        private static int ResolveRoundedRegionArc(Size size, bool home, float scale)
        {
            if (size.Width < 30 || size.Height < 30) return 0;
            var radius = Math.Max(8, (int)Math.Round((home ? 16 : 12) * Math.Max(1F, scale)));
            return Math.Min(radius * 2, Math.Min(size.Width, size.Height) / 2);
        }

        private void ApplyRoundedRegion()
        {
            if (IsDisposed || _closing) return;
            var size = Size;
            var arc = ResolveRoundedRegionArc(size, _navigation.IsHome, DeviceDpi / 96F);
            if (arc == 0 || (_roundedRegionSize == size && _roundedRegionArc == arc && Region != null)) return;
            using (var path = new GraphicsPath())
            {
                path.AddArc(0, 0, arc, arc, 180, 90);
                path.AddArc(size.Width - arc - 1, 0, arc, arc, 270, 90);
                path.AddArc(size.Width - arc - 1, size.Height - arc - 1, arc, arc, 0, 90);
                path.AddArc(0, size.Height - arc - 1, arc, arc, 90, 90);
                path.CloseFigure();
                var previous = Region;
                Region = new Region(path);
                _roundedRegionSize = size;
                _roundedRegionArc = arc;
                if (previous != null) previous.Dispose();
            }
        }

        private void SyncSidebarState()
        {
            if (!Visible || !_ready || IsDisposed || _browser.CoreWebView2 == null) return;
            _browser.CoreWebView2.PostWebMessageAsString(_sidebarOpen && !RequiresForcedOnlineUpdate ? "sidebar:open" : "sidebar:close");
        }

        private void SyncWebNavigation()
        {
            if (!Visible || !_ready || IsDisposed || _browser.CoreWebView2 == null) return;
            _browser.CoreWebView2.PostWebMessageAsString(
                _navigation.IsHome ? "home" : "detail:" + _navigation.Current);
            SyncSidebarState();
            if (_navigation.IsHome) { SyncGroupInvite(); SyncQuickSettings(); SyncRepairState(); }
        }

        private void HandleClosing(object sender, FormClosingEventArgs e)
        {
            if (OnlineInstalling && !_ownerBall.IsExiting && !_browserUnavailable)
            {
                e.Cancel = true;
                return;
            }
            if (HasActiveCleanup)
            {
                e.Cancel = true;
                PostUnifiedCleanupStatus("deleting");
                return;
            }
            if (_closing) return;
            if (RequiresForcedOnlineUpdate && !_browserUnavailable && !_ownerBall.IsExiting)
            {
                e.Cancel = true;
                try { _ownerBall.BeginInvoke(new Action(_ownerBall.ExitApplication)); }
                catch (InvalidOperationException) { }
                return;
            }
            _closing = true;
            UnifiedWorkspaceShardCatalog.CancelOutside(this, null);
        }

        internal static string ReadEmbeddedHtml()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(HtmlResource))
            {
                if (stream == null) throw new InvalidOperationException("Unified workspace HTML resource missing.");
                using (var reader = new StreamReader(stream, new UTF8Encoding(false), true))
                    return reader.ReadToEnd();
            }
        }

        internal static void ValidateForSmokeTest()
        {
            UnifiedWorkspaceNavigation.ValidateForSmokeTest();
            GgKingGroupInvite.ValidateForSmokeTest();
            UnifiedWorkspaceIdleBrowser.ValidateForSmokeTest();
            CompanionSnapshotDispatch.ValidateForSmokeTest();
            CompanionVisualRequestScope.ValidateForSmokeTest();
            CompanionVisualCatalog.ValidateForSmokeTest();
            var roundedSize = new Size(400, 360);
            if (ResolveRoundedRegionArc(roundedSize, true, 1F) != 32 ||
                ResolveRoundedRegionArc(roundedSize, false, 1F) != 24 ||
                ResolveRoundedRegionArc(roundedSize, true, 1.5F) != 48 ||
                ResolveRoundedRegionArc(new Size(30, 30), true, 2F) != 15 ||
                ResolveRoundedRegionArc(new Size(29, 360), true, 1F) != 0)
                throw new InvalidOperationException("Workspace region must follow dimensions, route and DPI.");
            UnifiedWorkspaceShardCatalog.ValidateForSmokeTest();
            UnifiedWorkspaceDashboardAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceLiveAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceHistoryAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceMayhemAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceRecommendationAdapter.ValidateForSmokeTest();
            UnifiedWorkspacePresenceAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceProfileAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceHistoryDetailAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceRegionalHistoryAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceHistoryExtrasAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceProfileCustomizationAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceQuickMessageAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceAdvancedToolsAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceAutomationAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceLiveBenchAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceRepairAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceCloudSyncAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceOnlineAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceCleanupAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceQuickToolsAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceSkinAdapter.ValidateForSmokeTest();
            UnifiedWorkspacePetAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceGameflowAdapter.ValidateForSmokeTest();
            UnifiedWorkspaceSettingsContract.ValidateForSmokeTest();
            UnifiedWorkspaceAdvancedContract.ValidateForSmokeTest();
            UnifiedWorkspaceQuickMessageContract.ValidateForSmokeTest();
            if (HasCompletedStartup(false, false) || HasCompletedStartup(false, true) ||
                HasCompletedStartup(true, false) || !HasCompletedStartup(true, true))
                throw new InvalidOperationException("WebView2 startup requires both navigation and HTML readiness.");
            if (IsExpectedEmbeddedNavigation(false, false) ||
                IsExpectedEmbeddedNavigation(true, true) ||
                !IsExpectedEmbeddedNavigation(true, false) ||
                IsExpectedNavigationCompletion(false, 7UL, 7UL) ||
                IsExpectedNavigationCompletion(true, 7UL, 8UL) ||
                !IsExpectedNavigationCompletion(true, 7UL, 7UL))
                throw new InvalidOperationException("Only the initiated HTML navigation may complete startup.");
            if (DescribeNavigationUri("https://user:pass@example.org/app?access_token=secret#fragment")
                .Contains("secret") ||
                DescribeNavigationUri("https://user:pass@example.org/app").Contains("pass") ||
                DescribeNavigationUri("data:text/html,<secret>").Contains("secret"))
                throw new InvalidOperationException("Navigation logs must redact embedded content and URL secrets.");
            var html = ReadEmbeddedHtml();
            if (!html.Contains("post(\"shell-ready\")"))
                throw new InvalidOperationException("Unified workspace HTML must acknowledge complete script initialization.");
            if (!html.Contains("requestAnimationFrame(function(){requestAnimationFrame(function(){post(\"shell-ready\");});});"))
                throw new InvalidOperationException("Unified workspace must wait for a render opportunity before hiding its native startup surface.");
            if (RemainingStartupBudget(0) != StartupTimeoutMs || RemainingStartupBudget(1500) != StartupTimeoutMs - 1500 ||
                RemainingStartupBudget(StartupTimeoutMs + 1L) != 1)
                throw new InvalidOperationException("Hidden startup must preserve the remaining visible-time budget.");
            if (!CanDismiss(false, false, false, false, false) ||
                CanDismiss(true, false, false, false, false) ||
                CanDismiss(false, true, false, false, false) ||
                CanDismiss(false, false, true, false, false) ||
                CanDismiss(false, false, false, true, false) ||
                CanDismiss(false, false, false, false, true))
                throw new InvalidOperationException("Workspace reuse must not bypass browser failure, exit, update or cleanup lifetimes.");
            if (!html.Contains("id=\"advancedRegionalResults\"") ||
                !html.Contains("data-action=\"history-region-search\""))
                throw new InvalidOperationException("Regional Riot ID history must be a native-backed HTML feature.");
            if (!html.Contains("id=\"advancedHistoryTimeline\"") ||
                !html.Contains("id=\"advancedHistoryRadar\"") ||
                !html.Contains("data-action=\"history-replay\""))
                throw new InvalidOperationException("History timeline, radar and replay must be real HTML controls.");
            if (!html.Contains("id=\"advancedHistoryPage\"") ||
                !html.Contains("data-action=\"history-advanced-refresh\""))
                throw new InvalidOperationException("Historical match detail must be available inside HTML.");
            if (!html.Contains("id=\"profileCustomizationPage\"") ||
                !html.Contains("data-profile-action=\"crest\""))
                throw new InvalidOperationException("LOL profile customization must be a native-backed HTML page.");
            if (!html.Contains("id=\"advancedDashboardPage\"") ||
                !html.Contains("data-action=\"dashboard-respawn-refresh\""))
                throw new InvalidOperationException("Full dashboard must be an HTML route.");
            if (!html.Contains("id=\"benchPage\"") || !html.Contains("data-action=\"bench-refresh\""))
                throw new InvalidOperationException("Advanced ARAM bench must be HTML-backed.");
            if (!html.Contains("id=\"quickMessagePage\""))
                throw new InvalidOperationException("Unified quick message presets must be HTML-backed.");
            if (!html.Contains("id=\"advancedToolsPage\"") ||
                !html.Contains("data-action=\"advanced-save\""))
                throw new InvalidOperationException("Unified advanced settings route is not HTML-backed.");
            if (!html.Contains("id=\"profilePage\""))
                throw new InvalidOperationException("Unified local profile page is missing.");
            if (!html.Contains("id=\"cleanupPage\"") ||
                !html.Contains("data-action=\"cleanup-preview\"") ||
                !html.Contains("data-action=\"cleanup-confirm\""))
                throw new InvalidOperationException("Unified cleanup route must preserve plan review and confirmation.");
            if (!IsRouteAllowedDuringForcedUpdate(false, "player") ||
                IsRouteAllowedDuringForcedUpdate(true, "player") ||
                !IsRouteAllowedDuringForcedUpdate(true, "updates"))
                throw new InvalidOperationException("Forced online update must lock native route navigation.");
            if (!html.Contains("id=\"updateForcedBanner\"") ||
                !html.Contains("data-action=\"updates-exit\"") ||
                !html.Contains("data-action=\"updates-stop\"") ||
                !html.Contains("data-action=\"updates-link\"") ||
                !html.Contains("data-action=\"updates-install\"") ||
                !html.Contains("data-force-update"))
                throw new InvalidOperationException("Unified online page lacks force, download cancel or announcement controls.");
            // V2 replaces the former branded card launcher with a persistent sidebar.
            var homeMarkup = System.Text.RegularExpressions.Regex.Match(html, @"<section id=""home"">[\s\S]*?</section>").Value;
            var sidebarMarkup = System.Text.RegularExpressions.Regex.Match(html, @"<section id=""other""[^>]*>[\s\S]*?</section>").Value;
            var primaryEntries = System.Text.RegularExpressions.Regex.Matches(sidebarMarkup, @"<button class=""tile"" data-route=""([^""]+)""")
                .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).ToArray();
            var sectionEntries = System.Text.RegularExpressions.Regex.Matches(sidebarMarkup, @"<button class=""tile subroute"" data-route=""([^""]+)"" data-section=""([^""]+)""")
                .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value + "#" + m.Groups[2].Value).ToArray();
            var compactEntries = System.Text.RegularExpressions.Regex.Matches(homeMarkup, @"<button class=""tile"" data-route=""([^""]+)""")
                .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).ToArray();
            var homeSettings = System.Text.RegularExpressions.Regex.Matches(homeMarkup, @"data-setting=""([^""]+)""")
                .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).ToArray();
            if (!html.Contains("Microsoft YaHei UI") ||
                html.Contains("class=\"brand-name\"") || html.Contains("class=\"brand-icon\"") ||
                html.Contains("class=\"section-caption\"") ||
                !html.Contains("id=\"sidebarToggle\"") || !html.Contains("data-action=\"sidebar-toggle\"") ||
                !html.Contains("id=\"toolSearch\"") || !html.Contains("id=\"sidebarList\"") ||
                !html.Contains("data-sidebar=\"open\"") || !html.Contains("data-mode=\"home\"") ||
                !homeMarkup.Contains("id=\"homeSessionTitle\"") || !homeMarkup.Contains("id=\"homeAutomation\"") ||
                !homeMarkup.Contains("id=\"homeQuickActions\"") || !homeMarkup.Contains("id=\"homeActionResult\"") ||
                !compactEntries.SequenceEqual(new[] { "live", "player", "mayhem", "cleanup" }) ||
                !homeSettings.SequenceEqual(new[] { "autoAccept", "autoPick", "autoHonor", "autoReturn" }) ||
                primaryEntries.Length != 23 || primaryEntries.Distinct(StringComparer.Ordinal).Count() != 23 ||
                primaryEntries.Any(route => !UnifiedWorkspaceNavigation.IsAllowed(route)) ||
                sectionEntries.Length != 14 || sectionEntries.Distinct(StringComparer.Ordinal).Count() != 14 ||
                sectionEntries.Any(destination => !UnifiedWorkspaceNavigation.TryResolveSection(destination, out _)))
                throw new InvalidOperationException("Unified V2 sidebar, live dashboard or compact shortcuts contract is missing.");
            if (!html.Contains("data-quick-action=\"close-lobby\"") ||
                !html.Contains("id=\"exitGameHotkey\"") || !html.Contains("id=\"closeLobbyHotkey\"") ||
                !html.Contains("data-action=\"hotkeys-save\"") ||
                !html.Contains("data-repair-action=\"restart\"") ||
                !html.Contains("data-repair-action=\"window\"") ||
                html.Contains("id=\"updateConfirm\"") || html.Contains("id=\"cloudConfirm\"") ||
                html.Contains("id=\"repairExitConfirm\"") ||
                html.Contains("id=\"profileCustomizationConfirm\"") ||
                html.Contains("id=\"recommendationConfirm\""))
                throw new InvalidOperationException("Compact quick actions or single-click command contract changed.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (System.Text.RegularExpressions.Match match in
                System.Text.RegularExpressions.Regex.Matches(html, @"id=""([^""]+)"""))
            {
                if (!ids.Add(match.Groups[1].Value))
                    throw new InvalidOperationException("Duplicate static HTML id: " + match.Groups[1].Value);
            }
            foreach (var view in LeagueHubNavigation.Views)
            {
                if (html.IndexOf("data-route=\"" + view.Id + "\"", StringComparison.Ordinal) < 0)
                    throw new InvalidOperationException("Unified workspace HTML lost a native route.");
            }
            foreach (var setting in new[]
            {
                "autoSearch", "autoAccept", "autoReconnect", "autoHonor", "autoReturn"
            })
            {
                if (!html.Contains("data-setting=\"" + setting + "\""))
                    throw new InvalidOperationException("Unified HTML lost a real quick setting.");
            }
            if (!html.Contains("data-route=\"cleanup\"") ||
                !html.Contains("data-route=\"appearance\"") ||
                !html.Contains("data-route=\"client-status\"") ||
                !html.Contains("id=\"statusConnection\"") ||
                !html.Contains("data-route=\"efficiency-advanced\"") ||
                !html.Contains("id=\"saveMatchmaking\"") ||
                !html.Contains("id=\"saveAutoSelection\"") ||
                !html.Contains("id=\"savePostgame\"") ||
                !html.Contains("data-route=\"postgame-settings\"") ||
                !html.Contains("data-route=\"matchmaking-settings\"") ||
                !html.Contains("data-route=\"dashboard-advanced\"") ||
                !html.Contains("data-route=\"auto-selection\"") ||
                !html.Contains("id=\"presencePage\"") ||
                !html.Contains("id=\"repairPage\"") ||
                !html.Contains("id=\"livePage\"") ||
                !html.Contains("id=\"historyPage\"") ||
                !html.Contains("id=\"cloudSyncPage\"") ||
                !html.Contains("id=\"updatesPage\"") ||
                !html.Contains("data-action=\"cloud-refresh\"") ||
                !html.Contains("data-action=\"updates-refresh\"") ||
                !html.Contains("id=\"mayhemPage\"") ||
                !html.Contains("id=\"recommendationPage\"") ||
                !html.Contains("data-action=\"mayhem-query\"") ||
                !html.Contains("data-action=\"recommendation-refresh\"") ||
                !html.Contains("data-action=\"recommendation-apply\"") ||
                !html.Contains("id=\"historyRefresh\"") ||
                !html.Contains("id=\"historyMore\"") ||
                !html.Contains("data-route=\"player-advanced\"") ||
                !html.Contains("id=\"liveRefresh\"") ||
                !html.Contains("id=\"liveSgpRefresh\"") ||
                !html.Contains("data-route=\"live-advanced\"") ||
                !html.Contains("data-repair-action=\"window\"") ||
                !html.Contains("data-repair-action=\"settlement\"") ||
                !html.Contains("data-repair-action=\"restart\"") ||
                !html.Contains("data-repair-action=\"exit\"") ||
                !html.Contains("data-presence-mode=\"Online\"") ||
                !html.Contains("id=\"presenceSaveSignature\"") ||
                !html.Contains("id=\"presenceSaveRank\"") ||
                !html.Contains("data-route=\"presence-advanced\"") ||
                !html.Contains("id=\"refreshDashboard\"") ||
                !html.Contains("data-route=\"dashboard-advanced\"") ||
                !html.Contains("id=\"themeList\"") ||
                !html.Contains("Content-Security-Policy") ||
                !html.Contains("data-action=\"back\"") || !html.Contains("data-action=\"home\"") ||
                !html.Contains("data-action=\"close\""))
                throw new InvalidOperationException("Unified workspace HTML lost back/home/close navigation.");
        }
    }
}
