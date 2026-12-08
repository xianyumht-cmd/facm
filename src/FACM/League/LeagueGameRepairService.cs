using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using FACM.Services;
using ThreadingTimer = System.Threading.Timer;

namespace FACM.League
{
    internal sealed class LeagueGameRepairResult
    {
        public bool Success { get; set; }
        public bool Changed { get; set; }
        public string State { get; set; }
        public string Message { get; set; }
        public string Diagnostic { get; set; }
    }

    internal sealed class LeagueWindowRepairPlan
    {
        public bool CurrentIsSane { get; set; }
        public Rectangle TargetBounds { get; set; }
        public string Reason { get; set; }
    }

    internal static class LeagueWindowRepairPlanner
    {
        private const double TargetAspect = 16.0 / 9.0;
        private const double AspectTolerance = 0.045;

        internal static bool IsSane(Rectangle bounds, Rectangle workingArea)
        {
            if (bounds.Width < 640 || bounds.Height < 360) return false;
            if (bounds.Width > workingArea.Width * 1.08 || bounds.Height > workingArea.Height * 1.08) return false;
            var aspect = bounds.Width / (double)Math.Max(1, bounds.Height);
            if (Math.Abs(aspect - TargetAspect) > AspectTolerance) return false;
            var visible = Rectangle.Intersect(bounds, workingArea);
            if (visible.Width <= 0 || visible.Height <= 0) return false;
            var visibleArea = (long)visible.Width * visible.Height;
            var totalArea = (long)bounds.Width * bounds.Height;
            return totalArea > 0 && visibleArea >= totalArea / 4;
        }

        internal static LeagueWindowRepairPlan Plan(
            Rectangle current,
            Rectangle workingArea,
            Size? rememberedSaneSize,
            double zoom)
        {
            if (workingArea.Width <= 0 || workingArea.Height <= 0)
                throw new ArgumentOutOfRangeException(nameof(workingArea));

            if (IsSane(current, workingArea))
            {
                return new LeagueWindowRepairPlan
                {
                    CurrentIsSane = true,
                    TargetBounds = ClampPosition(current, workingArea),
                    Reason = current == ClampPosition(current, workingArea) ? "already-sane" : "offscreen"
                };
            }

            Size target;
            string reason;
            if (rememberedSaneSize.HasValue && IsSaneSize(rememberedSaneSize.Value, workingArea))
            {
                target = Fit(rememberedSaneSize.Value, workingArea);
                reason = "remembered-sane-size";
            }
            else if (CanUseWidth(current.Width, workingArea))
            {
                target = Fit(new Size(current.Width, (int)Math.Round(current.Width / TargetAspect)), workingArea);
                reason = "preserve-current-width";
            }
            else if (CanUseHeight(current.Height, workingArea))
            {
                target = Fit(new Size((int)Math.Round(current.Height * TargetAspect), current.Height), workingArea);
                reason = "preserve-current-height";
            }
            else
            {
                var safeZoom = zoom > 0.4 && zoom < 2.1 ? zoom : 1.0;
                var zoomWidth = (int)Math.Round(1280 * safeZoom);
                var monitorWidth = (int)Math.Round(workingArea.Width * 0.78);
                var width = Math.Max(zoomWidth, monitorWidth);
                target = Fit(new Size(width, (int)Math.Round(width / TargetAspect)), workingArea);
                reason = "monitor-fallback";
            }

            var x = current.Width > 0 && current.Height > 0 && current.IntersectsWith(workingArea)
                ? current.Left
                : workingArea.Left + (workingArea.Width - target.Width) / 2;
            var y = current.Width > 0 && current.Height > 0 && current.IntersectsWith(workingArea)
                ? current.Top
                : workingArea.Top + (workingArea.Height - target.Height) / 2;

            var planned = ClampPosition(new Rectangle(x, y, target.Width, target.Height), workingArea);
            return new LeagueWindowRepairPlan
            {
                CurrentIsSane = false,
                TargetBounds = planned,
                Reason = reason
            };
        }

        private static bool IsSaneSize(Size size, Rectangle workingArea)
        {
            if (size.Width < 640 || size.Height < 360) return false;
            if (size.Width > workingArea.Width || size.Height > workingArea.Height) return false;
            return Math.Abs(size.Width / (double)Math.Max(1, size.Height) - TargetAspect) <= AspectTolerance;
        }

        private static bool CanUseWidth(int width, Rectangle workingArea)
        {
            if (width < 640 || width > workingArea.Width) return false;
            var height = (int)Math.Round(width / TargetAspect);
            return height >= 360 && height <= workingArea.Height;
        }

        private static bool CanUseHeight(int height, Rectangle workingArea)
        {
            if (height < 360 || height > workingArea.Height) return false;
            var width = (int)Math.Round(height * TargetAspect);
            return width >= 640 && width <= workingArea.Width;
        }

        private static Size Fit(Size requested, Rectangle workingArea)
        {
            var maxWidth = Math.Max(320, (int)Math.Floor(workingArea.Width * 0.96));
            var maxHeight = Math.Max(180, (int)Math.Floor(workingArea.Height * 0.96));
            var width = Math.Max(320, requested.Width);
            var height = Math.Max(180, requested.Height);
            var scale = Math.Min(1.0, Math.Min(maxWidth / (double)width, maxHeight / (double)height));
            width = Math.Max(320, (int)Math.Round(width * scale));
            height = Math.Max(180, (int)Math.Round(height * scale));
            var correctedHeight = (int)Math.Round(width / TargetAspect);
            if (correctedHeight <= maxHeight) height = correctedHeight;
            else width = (int)Math.Round(height * TargetAspect);
            return new Size(width, height);
        }

        private static Rectangle ClampPosition(Rectangle bounds, Rectangle workingArea)
        {
            var width = Math.Min(bounds.Width, workingArea.Width);
            var height = Math.Min(bounds.Height, workingArea.Height);
            var maxX = workingArea.Right - width;
            var maxY = workingArea.Bottom - height;
            var x = Math.Max(workingArea.Left, Math.Min(bounds.Left, maxX));
            var y = Math.Max(workingArea.Top, Math.Min(bounds.Top, maxY));
            return new Rectangle(x, y, width, height);
        }
    }

    /// <summary>
    /// FACM-native replacement for the legacy Fix-LCU-Window executable. Window work is local Win32;
    /// all LCU reads/writes are injected from LeagueClientModule so no second discovery/auth stack exists.
    /// Auto repair uses WinEvent location notifications with debounce/cooldown instead of a permanent
    /// 1500ms polling process.
    /// </summary>
    internal sealed class LeagueGameRepairService : IDisposable
    {
        private const uint EventObjectLocationChange = 0x800B;
        private const uint WineventOutOfContext = 0x0000;
        private const uint WineventSkipOwnProcess = 0x0002;
        private const int ObjidWindow = 0;
        private const uint GaRoot = 2;
        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpNoActivate = 0x0010;
        private static readonly TimeSpan AutoDebounce = TimeSpan.FromMilliseconds(380);
        private static readonly TimeSpan AutoCooldown = TimeSpan.FromSeconds(2);

        private readonly object _sync = new object();
        private LeagueWindowNative.WindowIdentity _managedWindow;
        private readonly LeagueWindowAttributeChange<Rectangle> _boundsChange = new LeagueWindowAttributeChange<Rectangle>();
        private readonly LeagueWindowAttributeChange<bool> _pinChange = new LeagueWindowAttributeChange<bool>();
        private readonly LeagueWindowAttributeChange _frameChange = new LeagueWindowAttributeChange();
        // TryReadOpacity returns -2 only for this verified window owner's incomplete layer.
        private readonly LeagueWindowAttributeChange<int> _opacityChange =
            new LeagueWindowAttributeChange<int>(value => value == -2);
        private long _windowChangeGeneration;
        private readonly AppSettings _settings;
        private readonly Func<LeagueDashboardPhaseState> _phase;
        private readonly LeagueQueueWindowPolicy _queueWindow = new LeagueQueueWindowPolicy();
        private readonly LeagueQueueTaskbarPolicy _queueTaskbar;
        private readonly ThreadingTimer _queueFollowup;
        private int _queueFollowupArmed;
        private const int QueueFollowupMs = 750;
        private static readonly string[] ClientIncidentProcessNames = { "LeagueClient", "LeagueClientUx", "LeagueClientUxRender" };
        private readonly ILeagueClientApi _read;
        private readonly ILeaguePostGameWriteApi _postGameWrite;
        private readonly ILeagueClientUxRepairWriteApi _uxRepairWrite;
        private readonly WinEventDelegate _winEventDelegate;
        private ThreadingTimer _debounceTimer;
        private IntPtr _winEventHook;
        private Size? _lastSaneSize;
        private long _suppressEventsUntilUtcTicks;
        private int _repairInFlight;
        private int _incidentScanActive;
        private bool _autoRepairEnabled;
        private bool _disposed;

        public LeagueGameRepairService(
            ILeagueClientApi read,
            ILeaguePostGameWriteApi postGameWrite,
            ILeagueClientUxRepairWriteApi uxRepairWrite, AppSettings settings = null,
            Func<LeagueDashboardPhaseState> phase = null)
        {
            _read = read ?? throw new ArgumentNullException(nameof(read));
            _postGameWrite = postGameWrite ?? throw new ArgumentNullException(nameof(postGameWrite));
            _uxRepairWrite = uxRepairWrite ?? throw new ArgumentNullException(nameof(uxRepairWrite));
            _winEventDelegate = HandleWinEvent;
            _settings = settings;
            _phase = phase;
            if (settings != null && phase != null)
            {
                _queueTaskbar = new LeagueQueueTaskbarPolicy(Path.Combine(RuntimePaths.RuntimeDirectory, "queue-taskbar-owner.txt"),
                    LeagueWindowNative.ParseTaskbarOwner);
                _queueFollowup = new ThreadingTimer(QueueFollowup, null, Timeout.Infinite, Timeout.Infinite);
            }
        }

        public bool AutoRepairEnabled
        {
            get { lock (_sync) return _autoRepairEnabled && !_disposed; }
        }

        public bool QueueMinimizeEnabled => _settings?.LeagueQueueMinimizeEnabled == true;
        public bool QueueTrayEnabled => QueueMinimizeEnabled && _settings?.LeagueQueueTrayEnabled == true;

        public LeagueGameRepairResult SetQueueMinimizeEnabled(bool enabled)
        {
            return SetQueueWindowSettings(enabled, enabled && QueueTrayEnabled,
                enabled ? "已启用排队自动最小化" : "已关闭排队自动最小化");
        }

        public LeagueGameRepairResult SetQueueTrayEnabled(bool enabled)
        {
            return SetQueueWindowSettings(enabled || QueueMinimizeEnabled, enabled,
                UiTextRuntime.Text(enabled ? UiTextKeys.LeagueQueueTrayOn : UiTextKeys.LeagueQueueTrayOff));
        }

        private LeagueGameRepairResult SetQueueWindowSettings(bool minimize, bool tray, string message)
        {
            if (_settings == null || _phase == null)
                return Result(false, false, "unavailable", "排队窗口功能不可用", "settings-unavailable");
            bool previous, previousTray;
            lock (_sync)
            {
                if (_disposed) return Result(false, false, "disposed", "窗口服务已停止", "disposed");
                previous = _settings.LeagueQueueMinimizeEnabled;
                previousTray = _settings.LeagueQueueTrayEnabled;
                _settings.LeagueQueueMinimizeEnabled = minimize;
                _settings.LeagueQueueTrayEnabled = minimize && tray;
            }
            if (!_settings.TrySave())
            {
                lock (_sync)
                {
                    if (_settings.LeagueQueueMinimizeEnabled == minimize && _settings.LeagueQueueTrayEnabled == (minimize && tray))
                    {
                        _settings.LeagueQueueMinimizeEnabled = previous;
                        _settings.LeagueQueueTrayEnabled = previousTray;
                    }
                }
                ObserveQueueWindow(_phase());
                return Result(false, false, "settings-write-failed", "保存排队窗口设置失败", "settings-write-failed");
            }
            ObserveQueueWindow(_phase());
            return Result(true, true, "success", message, "queue-window-setting");
        }

        internal void ObserveQueueWindow(LeagueDashboardPhaseState state)
        {
            // Gameflow emits transitions, not periodic observations. Defer a busy owner
            // instead of dropping a ready-check/exit transition.
            if (!Monitor.TryEnter(_sync)) { ScheduleQueueFollowup(); return; }
            try { ObserveQueueWindowLocked(state, false); }
            finally { Monitor.Exit(_sync); }
        }

        private void ObserveQueueWindowLocked(LeagueDashboardPhaseState state, bool followup)
        {
            if (_disposed) return;
            if (_phase != null) state = _phase();
            var queue = state != null && state.Connected && state.Phase == "Matchmaking" && !state.GameProcessDetected;
            var transition = _queueWindow.Observe(QueueMinimizeEnabled && queue && _settings.AutomationCanRun(LeagueAutomation.Minimize),
                () => LeagueWindowNative.TryFindUniqueWindow(), followup, CanRearmQueueWindow(state));
            if (transition != null) AppLog.Info("League queue window: " + transition);
            var taskbarTarget = QueueTrayEnabled && queue && _settings.AutomationCanRun(LeagueAutomation.Tray) ? _queueWindow.OwnedMinimized as ILeagueQueueTaskbarWindow : null;
            if (followup && _queueTaskbar != null)
            {
                var taskbarTransition = _queueTaskbar.Observe(taskbarTarget);
                if (taskbarTransition != null) AppLog.Info("League queue taskbar: " + taskbarTransition);
            }
            // Disk and Shell COM work share the existing bounded worker, never a new poller.
            if (_queueWindow.NeedsObservation || _queueTaskbar?.NeedsWork(taskbarTarget) == true) ScheduleQueueFollowup();
        }

        internal static bool CanRearmQueueWindow(LeagueDashboardPhaseState state)
        {
            if (state == null || !state.Connected) return false;
            switch (state.Phase)
            {
                case "None": case "Lobby": case "ReadyCheck": case "ChampSelect":
                case "GameStart": case "InProgress": case "Reconnect":
                case "WaitingForStats": case "PreEndOfGame": case "EndOfGame":
                case "TerminatedInError":
                    return true;
                default:
                    return false;
            }
        }

        private void ScheduleQueueFollowup()
        {
            if (_queueFollowup == null || Interlocked.Exchange(ref _queueFollowupArmed, 1) != 0) return;
            try { _queueFollowup.Change(QueueFollowupMs, Timeout.Infinite); }
            catch (ObjectDisposedException) { Interlocked.Exchange(ref _queueFollowupArmed, 0); }
        }

        private void QueueFollowup(object ignored)
        {
            lock (_sync)
            {
                Interlocked.Exchange(ref _queueFollowupArmed, 0);
                if (_disposed) return;
                try { ObserveQueueWindowLocked(null, true); }
                catch (Exception error) { AppLog.Info("League queue window follow-up failed: " + error.GetType().Name); }
            }
        }

        internal static bool IsWindowAction(string action)
        {
            return action == "window-pin" || action == "window-unpin" || action == "window-center" ||
                action == "window-next-monitor" || action == "window-reset" || action == "window-smaller" ||
                action == "window-larger" || action == "window-save-placement" || action == "window-load-placement" ||
                action == "window-borderless" || action == "window-opacity-85" || action == "window-opacity-70" ||
                action == "window-appearance-reset" || action == "queue-restore" ||
                LeagueClientUxRepairWriteApiClient.IsUxSettingsAction(action);
        }

        internal static Rectangle? CenterWindow(Rectangle current, Rectangle area)
        {
            if (current.Width <= 0 || current.Height <= 0 || current.Width > area.Width || current.Height > area.Height) return null;
            return new Rectangle(area.Left + (area.Width - current.Width) / 2,
                area.Top + (area.Height - current.Height) / 2, current.Width, current.Height);
        }

        internal static Rectangle? CenterOnNextDisplay(Rectangle current, Rectangle area)
        {
            var sameSize = CenterWindow(current, area);
            if (sameSize.HasValue) return sameSize;
            var fitted = LeagueLobbyWindowPlacement.FitForDisplaySwitch(current.Size, area);
            return fitted.HasValue ? CenterWindow(new Rectangle(current.Location, fitted.Value), area) : null;
        }

        internal static bool ConfirmWindowPosition(Rectangle observed, Rectangle requested, Rectangle workingArea)
        {
            return observed == requested && workingArea.Contains(observed);
        }

        internal static bool ConfirmWindowOnDisplay(Rectangle observed, Rectangle requested, Rectangle workingArea,
            string observedDevice, string targetDevice)
        {
            // Identical work areas are not proof that Windows placed the window on the requested monitor.
            return !string.IsNullOrEmpty(targetDevice) && string.Equals(observedDevice, targetDevice, StringComparison.Ordinal) &&
                ConfirmWindowPosition(observed, requested, workingArea);
        }

        internal static bool ContentSizeMatches(Size client, Size content)
        {
            return client.Width > 0 && client.Height > 0 && content.Width > 0 && content.Height > 0 &&
                Math.Abs((long)client.Width - content.Width) <= 6 && Math.Abs((long)client.Height - content.Height) <= 6;
        }

        internal static bool ContentLayoutMatches(Rectangle client, Rectangle content)
        {
            return ContentSizeMatches(client.Size, content.Size) &&
                Math.Abs((long)client.Left - content.Left) <= 6 && Math.Abs((long)client.Top - content.Top) <= 6;
        }

        public Task<LeagueGameRepairResult> ManageWindowAsync(string action, CancellationToken token)
        {
            if (!IsWindowAction(action)) return Task.FromResult(Result(false, false, "invalid", "窗口操作无效", "invalid-action"));
            if (LeagueClientUxRepairWriteApiClient.IsUxSettingsAction(action))
            {
                lock (_sync)
                {
                    if (_disposed) return Task.FromResult(Result(false, false, "disposed", "窗口服务已停止", "disposed"));
                    var phase = _phase?.Invoke();
                    if (!LeagueClientUxRepairWriteApiClient.IsReadAction(action) && (phase == null || !phase.Connected || phase.GameProcessDetected ||
                        (phase.Phase != "None" && phase.Phase != "Lobby")))
                        return Task.FromResult(Result(false, false, "restricted", "请在空闲大厅修改客户端设置", "ux-phase"));
                }
                var settingsApi = _uxRepairWrite as ILeagueClientUxSettingsApi;
                return settingsApi == null ? Task.FromResult(Result(false, false, "unavailable", "客户端设置不可用", "ux-unavailable")) :
                    settingsApi.ApplyUxSettingAsync(action, token);
            }
            if (action == "window-save-placement") return SavePlacementAsync(token);
            return Task.Run(() =>
            {
                lock (_sync)
                {
                    token.ThrowIfCancellationRequested();
                    if (_disposed) return Result(false, false, "disposed", "窗口服务已停止", "disposed");
                    if (action == "queue-restore")
                    {
                        var taskbar = _queueTaskbar?.RequestRestore();
                        if (taskbar != null) AppLog.Info("League queue taskbar: " + taskbar);
                        var transition = _queueWindow.RequestRestore();
                        AppLog.Info("League queue window: " + transition);
                        if (_queueWindow.NeedsObservation || _queueTaskbar?.NeedsWork(null) == true) ScheduleQueueFollowup();
                        if (taskbar == "restore-rejected" || taskbar == "owner-unavailable" || taskbar == "journal-blocked" || taskbar == "journal-clear-failed")
                            return Result(false, false, "window-unverified", UiTextRuntime.Text(UiTextKeys.LeagueQueueTrayUnverified), taskbar);
                        if (taskbar == "restored" && (transition == "no-owned-window" || transition == "owner-lost"))
                            return Result(true, false, "requested", UiTextRuntime.Text(UiTextKeys.LeagueQueueTrayRestored), taskbar);
                        switch (transition)
                        {
                            case "restore-state-normal":
                            case "manual-window-change":
                                return Result(true, false, "success", UiTextRuntime.Text(UiTextKeys.LeagueQueueRestoreNormal), transition);
                            case "pending-minimize-cancelled":
                                return Result(true, false, "success", UiTextRuntime.Text(UiTextKeys.LeagueQueueRestoreCancelledMinimize), transition);
                            case "restore-requested":
                            case "restore-pending":
                                return Result(true, false, "requested", UiTextRuntime.Text(UiTextKeys.LeagueQueueRestorePending), transition);
                            case "no-owned-window":
                            case "owner-lost":
                                return Result(false, false, "unavailable", UiTextRuntime.Text(UiTextKeys.LeagueQueueRestoreUnavailable), transition);
                            default:
                                return Result(false, false, "window-unverified", UiTextRuntime.Text(UiTextKeys.LeagueQueueRestoreUnverified), transition);
                        }
                    }
                    if (action == "window-reset" && _managedWindow != null)
                        return RestoreWindowLocked(_managedWindow);
                    if (action == "window-appearance-reset" && _managedWindow != null)
                    {
                        var restored = RestoreAppearanceLocked(_managedWindow, out var changed);
                        return Result(restored, changed, restored ? "success" : "window-unverified",
                            restored ? "大厅外观已还原，保留手动变更" : "大厅外观还原未确认", "appearance-restore");
                    }
                    var target = LeagueWindowNative.TryFindUniqueWindow();
                    if (target == null) return Result(false, false, "no-client", "未找到唯一的英雄联盟客户端窗口", "window=missing-or-ambiguous");
                    if (_managedWindow != null && !_managedWindow.Same(target))
                    {
                        if (!_managedWindow.IsGone())
                        {
                            var previous = RestoreWindowLocked(_managedWindow);
                            if (!previous.Success)
                                return Result(false, previous.Changed, "window-unverified", "原大厅窗口设置还原未确认，请重试", "previous-window-unverified");
                        }
                        ClearManagedWindow();
                    }
                    // Preserve native transition ownership for the same HWND across explicit commands.
                    target = _managedWindow ?? target;
                    if (action == "window-reset")
                    {
                        if (_managedWindow == null) return Result(true, false, "healthy", "没有需要还原的窗口设置", "no-owned-changes");
                        return RestoreWindowLocked(target);
                    }
                    if (action == "window-appearance-reset")
                    {
                        var restored = RestoreAppearanceLocked(target, out var changed);
                        return Result(restored, changed, restored ? "success" : "window-unverified",
                            restored ? "大厅外观已还原，保留手动变更" : "大厅外观还原未确认", "appearance-restore");
                    }
                    if (LeagueWindowNative.IsMinimized(target.Handle) || LeagueWindowNative.IsMaximized(target.Handle))
                        return Result(false, false, "window-state", "请先将大厅恢复为普通窗口", "not-normal");
                    _managedWindow = target;
                    if (action == "window-borderless" || action == "window-opacity-85" || action == "window-opacity-70")
                        return ApplyAppearanceLocked(target, action);
                    if (action == "window-pin" || action == "window-unpin")
                    {
                        var desired = action == "window-pin";
                        if (!target.IsCurrent() || !LeagueWindowNative.Responsive(target.Handle))
                            return Result(false, false, "window-unverified", "大厅窗口无响应或已变化", "window-unresponsive");
                        var confirmed = _pinChange.Apply(desired, target.TryReadTopMost, target.SetTopMost, out var changed);
                        return Result(confirmed, changed, confirmed ? (changed ? "success" : "healthy") : "window-unverified",
                            confirmed ? (desired ? "大厅已置顶" : "大厅未置顶") : "置顶状态未确认",
                            confirmed ? "topmost-confirmed" : "topmost-unverified");
                    }
                    if (!LeagueWindowNative.TryGetBounds(target.Handle, out var before))
                        return Result(false, false, "window-read-failed", "读取大厅窗口位置失败", "bounds-unavailable");
                    var screen = Screen.FromHandle(target.Handle);
                    var screens = Screen.AllScreens.OrderBy(x => x.Bounds.Left).ThenBy(x => x.Bounds.Top)
                        .ThenBy(x => x.DeviceName, StringComparer.Ordinal).ToArray();
                    var index = Array.FindIndex(screens, x => x.DeviceName == screen.DeviceName);
                    if (action == "window-next-monitor")
                    {
                        if (screens.Length < 2 || index < 0) return Result(false, false, "no-monitor", "没有可切换的其他显示器", "monitor-unavailable");
                        screen = screens[(index + 1) % screens.Length];
                    }
                    Rectangle? bounds;
                    Rectangle targetArea;
                    string targetMonitor = null;
                    if (action == "window-load-placement")
                    {
                        var saved = LeagueLobbyWindowPlacement.Parse(_settings?.LeagueLobbyWindowPlacement);
                        if (saved == null) return Result(false, false, "no-placement", "没有有效的大厅位置记录", "placement-unavailable");
                        if (!saved.HasMonitorInterface)
                            return Result(false, false, "no-monitor", UiTextRuntime.Text(UiTextKeys.LeagueLobbySavedMonitorLegacy),
                                "saved-monitor-legacy");
                        var matching = saved.FindDisplay(Array.ConvertAll(screens, x => LeagueWindowNative.ReadMonitorKey(x.DeviceName)));
                        if (matching < 0)
                            return Result(false, false, "no-monitor", UiTextRuntime.Text(UiTextKeys.LeagueLobbySavedMonitorUnavailable),
                                "saved-monitor-unavailable");
                        screen = screens[matching];
                        targetMonitor = saved.Display;
                        targetArea = screen.WorkingArea;
                        bounds = saved.Resolve(targetArea);
                    }
                    else
                    {
                        if (action == "window-next-monitor")
                        {
                            // Device numbers can be reused after a display change, even for identical work areas.
                            targetMonitor = LeagueWindowNative.ReadMonitorKey(screen.DeviceName);
                            if (targetMonitor == null)
                                return Result(false, false, "no-monitor", "无法确认目标显示器，未移动大厅", "target-monitor-unverified");
                        }
                        targetArea = screen.WorkingArea;
                        bounds = action == "window-smaller" || action == "window-larger"
                            ? LeagueLobbyWindowPlacement.Scale(before, targetArea, action == "window-larger")
                            : action == "window-next-monitor" ? CenterOnNextDisplay(before, targetArea) : CenterWindow(before, targetArea);
                    }
                    if (!bounds.HasValue) return Result(false, false, "no-fit", "当前窗口尺寸或目标显示器空间不支持此操作", "window-does-not-fit");
                    var requested = bounds.Value;
                    bool TargetAreaIsCurrent() => IsCurrentWorkingArea(screen.DeviceName, targetArea,
                        Screen.AllScreens.Select(x => (x.DeviceName, x.WorkingArea)),
                        targetMonitor, LeagueWindowNative.ReadMonitorKey);
                    bool ConfirmTarget(Rectangle observed) =>
                        ConfirmWindowOnDisplay(observed, requested, targetArea,
                            Screen.FromHandle(target.Handle).DeviceName, screen.DeviceName) &&
                        target.IsCurrent() && TargetAreaIsCurrent();
                    if (requested == before)
                    {
                        if (!target.TryReadNormalBounds(out var unchanged) || !ConfirmTarget(unchanged))
                            return Result(false, false, "window-unverified", "无法确认大厅在目标显示器上的位置", "display-unverified");
                        return Result(true, false, "healthy", "大厅已在目标位置和尺寸", "unchanged");
                    }
                    SuppressWindowRepairLocked();
                    if (!target.IsCurrent() || !LeagueWindowNative.Responsive(target.Handle) || !target.IsCurrent() ||
                        LeagueWindowNative.IsMinimized(target.Handle) || LeagueWindowNative.IsMaximized(target.Handle) ||
                        !LeagueWindowNative.TryGetBounds(target.Handle, out var latest) || latest != before)
                        return Result(false, false, "window-unverified", "大厅窗口无响应或已变化", "window-unresponsive-or-changed");
                    var moved = _boundsChange.Apply(requested, target.TryReadNormalBounds, desired =>
                    {
                        if (!target.TryReadNormalBounds(out var actual) || actual != before ||
                            !TargetAreaIsCurrent()) return false;
                        return target.SetNormalBounds(desired);
                    }, out var geometryChanged);
                    if (!target.TryReadNormalBounds(out var after))
                        return Result(false, geometryChanged, "window-unverified", "大厅位置未确认", "move-unverified");
                    if (!moved || !ConfirmTarget(after))
                        return Result(false, geometryChanged, "window-unverified", "大厅所在显示器、位置或尺寸与目标不一致", "bounds-mismatch");
                    if (after.Size != before.Size && !LeagueWindowNative.ConfirmContentLayout(target))
                        return Result(false, true, "window-content-unverified", "大厅外框尺寸已调整，内容区尚未确认，可还原窗口设置", "content-layout-unverified");
                    return Result(true, after != before, "success", action == "window-center" ? "大厅已居中" :
                        action == "window-next-monitor" ? UiTextRuntime.Text(after.Size == before.Size
                            ? UiTextKeys.LeagueLobbyNextMonitorMoved : UiTextKeys.LeagueLobbyNextMonitorFitted) :
                        action == "window-load-placement" ? "已恢复记忆的大厅位置和尺寸" : "大厅尺寸已调整", "bounds-confirmed");
                }
            }, token);
        }

        private async Task<LeagueGameRepairResult> SavePlacementAsync(CancellationToken token)
        {
            if (_settings == null) return Result(false, false, "unavailable", "本机窗口设置不可用", "settings-unavailable");
            var result = await Task.Run<(string Placement, bool MonitorUnverified)>(() =>
            {
                lock (_sync)
                {
                    token.ThrowIfCancellationRequested();
                    if (_disposed) return (null, false);
                    var owner = LeagueWindowNative.TryFindUniqueWindow();
                    if (owner == null || !owner.TryReadNormalBounds(out var bounds)) return (null, false);
                    var screen = Screen.FromHandle(owner.Handle);
                    var area = screen.WorkingArea;
                    var display = LeagueWindowNative.ReadMonitorKey(screen.DeviceName);
                    if (!CanSaveLobbyPlacement(screen.DeviceName, area, display,
                        Screen.AllScreens.Select(x => (x.DeviceName, x.WorkingArea)), LeagueWindowNative.ReadMonitorKey))
                        return (null, true);
                    if (!owner.TryReadNormalBounds(out var observed) || observed != bounds) return (null, false);
                    return (LeagueLobbyWindowPlacement.Capture(display, bounds, area)?.Encode(), false);
                }
            }, token);
            if (result.MonitorUnverified)
                return Result(false, false, "no-monitor", UiTextRuntime.Text(UiTextKeys.LeagueLobbyPlacementSaveMonitorUnverified),
                    "placement-save-monitor-unverified");
            var saved = result.Placement;
            if (saved == null) return Result(false, false, "no-placement", "请先将大厅恢复为完整可见的普通窗口", "capture-unavailable");
            string previous;
            lock (_sync)
            {
                token.ThrowIfCancellationRequested();
                if (_disposed) return Result(false, false, "disposed", "窗口服务已停止", "disposed");
                previous = _settings.LeagueLobbyWindowPlacement;
                _settings.LeagueLobbyWindowPlacement = saved;
            }
            if (_settings.TrySave()) return Result(true, previous != saved, "success", "已记住本机大厅位置和尺寸", "placement-saved");
            lock (_sync)
                if (_settings.LeagueLobbyWindowPlacement == saved) _settings.LeagueLobbyWindowPlacement = previous;
            return Result(false, false, "settings-write-failed", "保存大厅位置失败", "settings-write-failed");
        }

        private void SuppressWindowRepairLocked()
        {
            _windowChangeGeneration++;
            Interlocked.Exchange(ref _suppressEventsUntilUtcTicks, DateTime.UtcNow.Add(AutoCooldown).Ticks);
        }

        private void ClearManagedWindow()
        {
            _managedWindow = null; _boundsChange.Clear(); _pinChange.Clear();
            _frameChange.Clear(); _opacityChange.Clear();
        }

        private LeagueGameRepairResult ApplyAppearanceLocked(LeagueWindowNative.WindowIdentity owner, string action)
        {
            if (!owner.IsCurrent() || !LeagueWindowNative.Responsive(owner.Handle))
                return Result(false, false, "window-unverified", "大厅窗口无响应或已变化", "window-unresponsive");
            SuppressWindowRepairLocked();
            bool ok, changed;
            if (action == "window-borderless")
                ok = _frameChange.Apply(0, owner.TryReadFrame, owner.SetFrame, out changed);
            else
                ok = _opacityChange.Apply(action == "window-opacity-85" ? 217 : 179,
                    owner.TryReadOpacity, owner.SetOpacity, out changed);
            return Result(ok, changed, ok ? "success" : "window-unverified",
                ok ? (action == "window-borderless" ? "大厅无边框状态已确认" : "大厅不透明度已调整") :
                    "大厅外观不支持此操作或状态未确认，可尝试还原", "appearance-readback");
        }

        private bool RestoreAppearanceLocked(LeagueWindowNative.WindowIdentity owner, out bool changed)
        {
            changed = false;
            if (!_frameChange.Pending && !_opacityChange.Pending) return true;
            if (owner == null) return false;
            if (owner.IsGone()) { _frameChange.Clear(); _opacityChange.Clear(); return true; }
            if (!owner.IsCurrent(false) || !LeagueWindowNative.Responsive(owner.Handle)) return false;
            SuppressWindowRepairLocked();
            var opacity = _opacityChange.Restore(owner.TryReadOpacity, owner.SetOpacity, out var opacityChanged);
            var frame = _frameChange.Restore(owner.TryReadFrame, owner.SetFrame, out var frameChanged);
            changed = opacityChanged || frameChanged;
            return opacity && frame;
        }

        private bool RestorePinLocked(out bool changed)
        {
            changed = false;
            var owner = _managedWindow;
            if (!_pinChange.Pending) return true;
            if (owner == null) return false;
            if (owner.IsGone()) { _pinChange.Clear(); return true; }
            if (!owner.IsCurrent(false) || !LeagueWindowNative.Responsive(owner.Handle)) return false;
            return _pinChange.Restore(owner.TryReadTopMost, owner.SetTopMost, out changed);
        }

        private LeagueGameRepairResult RestoreWindowLocked(LeagueWindowNative.WindowIdentity owner)
        {
            if (owner.IsGone())
            {
                ClearManagedWindow();
                return Result(true, false, "healthy", "原大厅窗口已关闭", "owner-gone");
            }
            var pin = RestorePinLocked(out var pinChanged);
            var appearance = RestoreAppearanceLocked(owner, out var appearanceChanged);
            var bounds = true;
            var geometryChanged = false;
            if (_boundsChange.Pending)
            {
                bounds = owner.IsCurrent() && LeagueWindowNative.Responsive(owner.Handle);
                if (bounds)
                {
                    SuppressWindowRepairLocked();
                    bounds = _boundsChange.Restore(owner.TryReadNormalBounds, original =>
                        Screen.AllScreens.Any(x => x.WorkingArea.Contains(original)) && owner.SetNormalBounds(original),
                        out geometryChanged);
                }
            }
            var ok = pin && appearance && bounds;
            if (ok) ClearManagedWindow();
            return Result(ok, pinChanged || appearanceChanged || geometryChanged, ok ? "success" : "window-unverified",
                ok ? "已还原窗口设置，保留手动调整" : "大厅窗口设置还原未确认，请恢复普通窗口后重试", "owned-restore");
        }

        public async Task<LeagueGameRepairResult> RepairWindowAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            long generation;
            lock (_sync)
            {
                if (_disposed) return Result(false, false, "disposed", "窗口服务已停止", "disposed");
                generation = _windowChangeGeneration;
            }
            var handles = LeagueWindowNative.TryFindClientWindow();
            if (handles.Main == IntPtr.Zero)
                return Result(false, false, "no-client", "未检测到英雄联盟客户端窗口", "window=missing");
            if (LeagueWindowNative.IsMinimized(handles.Main) || LeagueWindowNative.IsMaximized(handles.Main))
                return Result(true, false, "window-state", "客户端不是普通窗口，本次不调整", "window=not-normal");

            Rectangle current;
            if (!LeagueWindowNative.TryGetBounds(handles.Main, out current))
                return Result(false, false, "window-read-failed", "读取客户端窗口位置失败", "GetWindowRect=false");

            var screen = Screen.FromHandle(handles.Main);
            var workingArea = screen == null ? Screen.PrimaryScreen.WorkingArea : screen.WorkingArea;
            var dpi = LeagueWindowNative.GetDpi(handles.Main);
            var currentSane = LeagueWindowRepairPlanner.IsSane(current, workingArea);
            if (currentSane)
            {
                lock (_sync) _lastSaneSize = current.Size;
            }

            var cefSane = LeagueWindowNative.ConfirmContentLayout(handles.Identity);
            var cefKnown = handles.Cef != IntPtr.Zero;

            var clampedCurrent = LeagueWindowRepairPlanner.Plan(current, workingArea, current.Size, 1.0);
            var positionNeedsRepair = clampedCurrent.TargetBounds.Location != current.Location;
            if (currentSane && !positionNeedsRepair && (cefSane || !cefKnown))
            {
                return Result(cefSane, false, cefSane ? "healthy" : "window-content-unverified",
                    cefSane ? "客户端窗口尺寸正常，无需修复" : "大厅外框正常，内容区尚未确认",
                    Diagnostic(current, current, workingArea, dpi, cefSane ? "already-sane" : "content-unknown", cefKnown));
            }

            var zoom = 1.0;
            if (!currentSane)
                zoom = await TryReadZoomAsync(cancellationToken).ConfigureAwait(false);

            Size? remembered;
            lock (_sync) remembered = _lastSaneSize;
            var plan = LeagueWindowRepairPlanner.Plan(current, workingArea, remembered, zoom);
            var target = plan.TargetBounds;

            lock (_sync)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_disposed || generation != _windowChangeGeneration || handles.Identity == null || !handles.Identity.IsCurrent() ||
                    !LeagueWindowNative.Responsive(handles.Main) || !handles.Identity.TryReadNormalBounds(out var latest) || latest != current)
                    return Result(false, false, "stale", "大厅窗口状态已变化，请重新修复", "window-changed");
                // Automatic repair must not overwrite a deliberate session-owned layout.
                if (_managedWindow != null && _managedWindow.Same(handles.Identity) && _boundsChange.Pending && target != current)
                    return Result(false, false, "window-unverified", "大厅已有自定义位置或尺寸，请先还原窗口设置", "owned-geometry");
                SuppressWindowRepairLocked();
                var sent = target == current || handles.Identity.SetNormalBounds(target);
                if (!handles.Identity.TryReadNormalBounds(out var observed))
                    return Result(false, false, "window-unverified", "客户端窗口尺寸尚未确认", "repair-readback-unavailable");
                var changed = observed != current;
                if (!sent || !ConfirmWindowPosition(observed, target, workingArea))
                    return Result(false, changed, "window-unverified", "客户端窗口位置或尺寸未恢复到目标",
                        Diagnostic(current, observed, workingArea, dpi, "repair-bounds-mismatch", cefKnown));

                var contentConfirmed = LeagueWindowNative.ConfirmContentLayout(handles.Identity);
                if (!contentConfirmed && handles.Cef != IntPtr.Zero)
                {
                    var repaired = LeagueWindowNative.TryRepairContentLayout(handles.Identity, handles.Cef, out var contentChanged);
                    changed |= contentChanged;
                    contentConfirmed = repaired;
                }
                if (!contentConfirmed)
                    return Result(false, changed, "window-content-unverified", "大厅外框已确认，内容区修复尚未确认",
                        Diagnostic(current, observed, workingArea, dpi, "repair-content-unverified", cefKnown));
                if (!handles.Identity.TryReadNormalBounds(out var final) || final != observed)
                    return Result(false, changed, "window-unverified", "客户端窗口状态已变化，修复尚未确认", "repair-final-bounds-changed");
                _lastSaneSize = final.Size;
                var diagnostic = Diagnostic(current, final, workingArea, dpi, plan.Reason, cefKnown);
                AppLog.Info("League native window repair: changed=" + changed + "; " + diagnostic);
                return Result(true, changed, changed ? "repaired" : "healthy",
                    changed ? "客户端窗口已恢复到合理尺寸" : "客户端窗口尺寸正常，无需修复", diagnostic);
            }
        }

        public async Task<LeagueGameRepairResult> SkipSettlementAsync(CancellationToken cancellationToken)
        {
            var response = await _postGameWrite.TrySendAsync(
                "POST",
                LeaguePostGameWriteApiClient.PlayAgainPath,
                null,
                cancellationToken).ConfigureAwait(false);
            var success = response != null && response.IsSuccessStatusCode;
            var code = response == null ? 0 : response.StatusCode;
            AppLog.Info("League manual skip settlement: success=" + success + "; http=" + code);
            return Result(success, success, success ? "success" : "failed",
                success ? "已向客户端发送跳过结算指令" : "跳过结算失败，请确认客户端已连接",
                "route=play-again;http=" + code);
        }

        public async Task<LeagueGameRepairResult> RestartClientUxAsync(CancellationToken cancellationToken)
        {
            var result = await _uxRepairWrite.TryRestartUxAsync(cancellationToken).ConfigureAwait(false);
            AppLog.Info("League manual client UX recovery: " + result.Diagnostic);
            return result;
        }

        internal Task<LeagueGameRepairResult> WatchForClientUxCrashAsync(CancellationToken token) =>
            (_uxRepairWrite as ILeagueClientUxCrashRecoveryApi)?.WatchForUxCrashAsync(token) ??
            Task.FromResult(LeagueClientUxRecovery.Result("unavailable"));

        internal async Task<LeagueGameRepairResult> InspectLocalDumpAsync(IWin32Window owner, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (owner == null || Interlocked.CompareExchange(ref _incidentScanActive, 1, 0) != 0)
                return Result(false, false, "busy", UiTextRuntime.Text(UiTextKeys.LeagueIncidentBusy), "dump=busy");
            try
            {
                string path;
                using (var picker = new OpenFileDialog { Title = UiTextRuntime.Text(UiTextKeys.LeagueDumpOpen),
                    Filter = UiTextRuntime.Text(UiTextKeys.LeagueDumpFilter), CheckFileExists = true,
                    CheckPathExists = true, Multiselect = false, DereferenceLinks = false, RestoreDirectory = true })
                {
                    if (picker.ShowDialog(owner) != DialogResult.OK)
                        return Result(true, false, "cancelled", UiTextRuntime.Text(UiTextKeys.LeagueDumpCancelled), "dump=cancelled");
                    path = picker.FileName;
                }
                token.ThrowIfCancellationRequested();
                var report = await Task.Run(() => LeagueClientDiagnosticEvidence.InspectSelectedDump(path, token), token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return report == null
                    ? Result(false, false, "unavailable", UiTextRuntime.Text(UiTextKeys.LeagueDumpUnavailable), "dump=unavailable")
                    : Result(true, false, "observed", UiTextRuntime.Text(UiTextKeys.LeagueDumpSummary) + "\n" +
                        string.Join("\n", report.Split(';')), "dump=observed");
            }
            finally { Volatile.Write(ref _incidentScanActive, 0); }
        }

        internal async Task<LeagueGameRepairResult> ReadRecentClientIncidentsAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (Interlocked.CompareExchange(ref _incidentScanActive, 1, 0) != 0)
                return Result(false, false, "busy", UiTextRuntime.Text(UiTextKeys.LeagueIncidentBusy), "incident=busy");
            try
            {
                var (scan, processes) = await Task.Run(() =>
                {
                    var incidents = LeagueClientDiagnosticEvidence.ReadRecentIncidents(DateTime.UtcNow, token);
                    token.ThrowIfCancellationRequested();
                    return (incidents, ReadIncidentDesktopProcesses());
                }, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return ProjectIncidentScan(scan, processes);
            }
            finally { Volatile.Write(ref _incidentScanActive, 0); }
        }

        private static IReadOnlyList<LeagueProcessSnapshot> ReadIncidentDesktopProcesses()
        {
            try { return new WindowsLeagueDesktopPlatform().GetProcesses(ClientIncidentProcessNames); }
            catch (Exception error) when (error is NotSupportedException || error is System.Security.SecurityException)
            { return null; }
        }

        internal static LeagueGameRepairResult ProjectIncidentScan(LeagueClientIncidentScan scan,
            IReadOnlyList<LeagueProcessSnapshot> processes = null)
        {
            var known = scan.Incidents.Where(item => !item.Launcher && IncidentAppLabel(item.App) != null)
                .OrderByDescending(item => item.ObservedUtc).ToArray();
            var direct = known.Where(item => item.Kind == "crash" || item.Kind == "hang")
                .GroupBy(item => (item.App, item.Kind))
                .Select(group => (Item: group.First(), Records: group.Count())).ToArray();
            var directlyObserved = new HashSet<(string App, string Kind)>(direct.Select(x => (x.Item.App, x.Item.Kind)));
            // A WER report only supplements a missing event of its own kind; its timestamp still describes the report.
            var reports = known.Where(item => item.Kind == "wer_report")
                .Select(item => (Item: item, Kind: IncidentReportKind(item.WerType)))
                .Where(report => report.Kind != null && !directlyObserved.Contains((report.Item.App, report.Kind)))
                .GroupBy(report => (report.Item.App, report.Kind)).Select(group => (Item: group.First().Item, Records: 1));
            var latest = direct.Concat(reports).OrderByDescending(x => x.Item.ObservedUtc).ToArray();
            var inventory = LeagueProcessSnapshot.ValidateInventory(processes, ClientIncidentProcessNames);
            var lines = new List<string> { DescribeDesktopProcesses(inventory) };
            if (latest.Length == 0 && scan.State.StartsWith("unavailable", StringComparison.Ordinal))
            {
                lines.Add(UiTextRuntime.Text(UiTextKeys.LeagueIncidentUnavailable));
                return Result(false, false, "unavailable", string.Join(Environment.NewLine, lines), "incident=unavailable");
            }
            lines.Add(LeagueQueueText.Format(UiTextKeys.LeagueIncidentRecent, LeagueClientDiagnosticEvidence.RecentIncidentMinutes));
            foreach (var (item, records) in latest)
            {
                var line = UiTextRuntime.Text(IncidentAppLabel(item.App)) + " · " +
                    UiTextRuntime.Text(item.Kind == "crash" ? UiTextKeys.LeagueIncidentCrash :
                        item.Kind == "hang" ? UiTextKeys.LeagueIncidentHang :
                        IncidentReportKind(item.WerType) == "hang" ? UiTextKeys.LeagueIncidentHangReport :
                        UiTextKeys.LeagueIncidentCrashReport) +
                    " · " + item.ObservedUtc.ToLocalTime().ToString("MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                if (records > 1)
                    line += " · " + LeagueQueueText.Format(UiTextKeys.LeagueIncidentRecordCount, records);
                var name = item.App.Substring(0, item.App.Length - ".exe".Length);
                var peers = inventory?.Where(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (item.Kind != "wer_report" && peers?.Length > 0 && peers.All(p => p.StartedUtcTicks > item.ObservedUtc.Ticks))
                    line += " · " + UiTextRuntime.Text(UiTextKeys.LeagueIncidentProcessesNewer);
                lines.Add(line);
            }
            var complete = scan.State == "complete";
            if (!complete) lines.Add(UiTextRuntime.Text(UiTextKeys.LeagueIncidentLimited));
            else if (latest.Length == 0) lines.Add(UiTextRuntime.Text(UiTextKeys.LeagueIncidentNone));
            var state = complete ? (latest.Length == 0 ? "none" : "observed") : "limited";
            return Result(complete || latest.Length != 0, false, state, string.Join(Environment.NewLine, lines), "incident=" + state);
        }

        private static string IncidentReportKind(string type)
        {
            switch (type)
            {
                case "APPCRASH": case "BEX": case "BEX64": return "crash";
                case "AppHangB1": case "AppHangXProcB1": return "hang";
                default: return null;
            }
        }

        internal static bool CanSaveLobbyPlacement(string device, Rectangle expected, string monitorKey,
            IEnumerable<(string Device, Rectangle Area)> screens, Func<string, string> readMonitorKey)
        {
            // GDI device names remain readable for legacy records, but cannot identify a new saved monitor.
            return monitorKey != null && IsCurrentWorkingArea(device, expected, screens, monitorKey, readMonitorKey);
        }

        internal static bool IsCurrentWorkingArea(string device, Rectangle expected,
            IEnumerable<(string Device, Rectangle Area)> screens, string monitorKey = null, Func<string, string> readMonitorKey = null)
        {
            var attached = screens.ToArray();
            var matching = attached.Where(x => string.Equals(x.Device, device, StringComparison.Ordinal)).Take(2).ToArray();
            if (matching.Length != 1 || matching[0].Area != expected) return false;
            if (monitorKey == null) return true;
            if (readMonitorKey == null) return false;
            var physical = attached.Where(x => string.Equals(readMonitorKey(x.Device), monitorKey, StringComparison.Ordinal))
                .Take(2).ToArray();
            return physical.Length == 1 && string.Equals(physical[0].Device, device, StringComparison.Ordinal);
        }

        private static string DescribeDesktopProcesses(LeagueProcessSnapshot[] inventory)
        {
            if (inventory == null)
                return UiTextRuntime.Text(UiTextKeys.LeagueIncidentDesktopUnknown);
            var counts = ClientIncidentProcessNames.Select(name =>
                inventory.Count(row => string.Equals(name, row.Name, StringComparison.OrdinalIgnoreCase))).ToArray();
            return LeagueQueueText.Format(UiTextKeys.LeagueIncidentDesktopCounts, counts[0], counts[1], counts[2]);
        }

        private static string IncidentAppLabel(string app)
        {
            switch (app)
            {
                case "LeagueClient.exe": return UiTextKeys.LeagueIncidentBackend;
                case "LeagueClientUx.exe": return UiTextKeys.LeagueIncidentUx;
                case "LeagueClientUxRender.exe": return UiTextKeys.LeagueIncidentRenderer;
                default: return null;
            }
        }

        public LeagueGameRepairResult SetAutoRepairEnabled(bool enabled)
        {
            lock (_sync)
            {
                if (_disposed) return Result(false, false, "disposed", "游戏修复服务已停止", "disposed=true");
                if (_autoRepairEnabled == enabled)
                    return Result(true, false, enabled ? "auto-on" : "auto-off",
                        enabled ? "自动修复窗口已开启" : "自动修复窗口已关闭", "unchanged=true");

                if (!enabled)
                {
                    StopAutoLocked();
                    return Result(true, true, "auto-off", "自动修复窗口已关闭", "hook=stopped");
                }

                _winEventHook = SetWinEventHook(
                    EventObjectLocationChange,
                    EventObjectLocationChange,
                    IntPtr.Zero,
                    _winEventDelegate,
                    0,
                    0,
                    WineventOutOfContext | WineventSkipOwnProcess);
                if (_winEventHook == IntPtr.Zero)
                    return Result(false, false, "hook-failed", "自动修复窗口启动失败，请查看日志", "SetWinEventHook=0");

                _debounceTimer = new ThreadingTimer(HandleDebounceTimer, null, Timeout.Infinite, Timeout.Infinite);
                _autoRepairEnabled = true;
            }

            QueueAutoRepair();
            AppLog.Info("League native auto window repair enabled; event-driven=true; debounceMs=" + (int)AutoDebounce.TotalMilliseconds);
            return Result(true, true, "auto-on", "自动修复窗口已开启", "event-driven=true");
        }

        private async Task<double> TryReadZoomAsync(CancellationToken cancellationToken)
        {
            try
            {
                var bytes = await _read.TryGetBytesAsync("/riotclient/zoom-scale", cancellationToken).ConfigureAwait(false);
                if (bytes == null || bytes.Length == 0) return 1.0;
                var text = Encoding.UTF8.GetString(bytes).Trim().Trim('"');
                double zoom;
                return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out zoom) && zoom > 0.4 && zoom < 2.1
                    ? zoom
                    : 1.0;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception exception)
            {
                AppLog.Info("League repair zoom read skipped: " + exception.Message);
                return 1.0;
            }
        }

        private void HandleWinEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint eventThread, uint eventTime)
        {
            if (hwnd == IntPtr.Zero || idObject != ObjidWindow) return;
            if (DateTime.UtcNow.Ticks < Interlocked.Read(ref _suppressEventsUntilUtcTicks)) return;
            if (!LeagueWindowNative.BelongsToLeagueClientWindow(hwnd)) return;
            QueueAutoRepair();
        }

        private void QueueAutoRepair()
        {
            lock (_sync)
            {
                if (_disposed || !_autoRepairEnabled || _debounceTimer == null) return;
                _debounceTimer.Change(AutoDebounce, Timeout.InfiniteTimeSpan);
            }
        }

        private async void HandleDebounceTimer(object state)
        {
            lock (_sync)
            {
                if (_disposed || !_autoRepairEnabled) return;
            }
            if (Interlocked.Exchange(ref _repairInFlight, 1) != 0) return;
            try
            {
                var result = await RepairWindowAsync(CancellationToken.None).ConfigureAwait(false);
                if (result != null && result.Changed)
                    AppLog.Info("League native auto repair applied: " + result.Diagnostic);
            }
            catch (Exception exception)
            {
                AppLog.Info("League native auto repair skipped: " + exception.Message);
            }
            finally
            {
                Interlocked.Exchange(ref _repairInFlight, 0);
            }
        }

        private void StopAutoLocked()
        {
            _autoRepairEnabled = false;
            if (_winEventHook != IntPtr.Zero)
            {
                UnhookWinEvent(_winEventHook);
                _winEventHook = IntPtr.Zero;
            }
            if (_debounceTimer != null)
            {
                _debounceTimer.Dispose();
                _debounceTimer = null;
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                StopAutoLocked();
                _queueFollowup?.Dispose();
                var taskbarShutdown = _queueTaskbar?.RequestRestore();
                if (taskbarShutdown != null) AppLog.Info("League queue taskbar shutdown: " + taskbarShutdown);
                var queueShutdown = _queueWindow.Stop();
                if (queueShutdown != null) AppLog.Info("League queue window: " + queueShutdown);
                if (_managedWindow != null && !RestoreWindowLocked(_managedWindow).Success)
                    AppLog.Info("League lobby window restoration unverified.");
                ClearManagedWindow();
            }
        }

        private static LeagueGameRepairResult Result(bool success, bool changed, string state, string message, string diagnostic)
        {
            return new LeagueGameRepairResult
            {
                Success = success,
                Changed = changed,
                State = state,
                Message = message,
                Diagnostic = diagnostic
            };
        }

        private static string Diagnostic(Rectangle before, Rectangle after, Rectangle work, int dpi, string reason, bool cefFound)
        {
            return "before=" + before.Width + "x" + before.Height + "@" + before.Left + "," + before.Top +
                   ";after=" + after.Width + "x" + after.Height + "@" + after.Left + "," + after.Top +
                   ";work=" + work.Width + "x" + work.Height + "@" + work.Left + "," + work.Top +
                   ";dpi=" + dpi + ";reason=" + reason + ";cef=" + (cefFound ? "found" : "missing");
        }

        private delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint eventThread, uint eventTime);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr eventHookAssembly, WinEventDelegate callback, uint processId, uint threadId, uint flags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWinEvent(IntPtr hook);

        internal static void RequestReadyWindowAttention()
        {
            LeagueWindowNative.TryFindUniqueWindow()?.RequestAttention();
        }

        internal static bool ObserveRecoveredUxWindow(LeagueProcessSnapshot candidate)
        {
            var window = LeagueWindowNative.TryFindUniqueWindow();
            return candidate != null && window != null && window.ProcessId == (uint)candidate.Id &&
                window.Started == candidate.StartedUtcTicks && window.IsNonMinimized();
        }

        private static class LeagueWindowNative
        {
            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            private struct MonitorDevice
            {
                internal int Size;
                [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string Name;
                [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Description;
                internal uint Flags;
                [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string DeviceId;
                [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string DeviceKey;
            }

            [DllImport("user32.dll", EntryPoint = "EnumDisplayDevicesW", CharSet = CharSet.Unicode, ExactSpelling = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool EnumMonitorDevices(string adapter, uint index, ref MonitorDevice device, uint flags);

            internal static string ReadMonitorKey(string adapter)
            {
                const uint activeMonitor = 1, getDeviceInterfaceName = 1;
                if (string.IsNullOrWhiteSpace(adapter)) return null;
                string key = null;
                for (uint i = 0; i < 16; i++)
                {
                    var device = new MonitorDevice { Size = Marshal.SizeOf(typeof(MonitorDevice)) };
                    if (!EnumMonitorDevices(adapter, i, ref device, getDeviceInterfaceName)) return key;
                    if ((device.Flags & activeMonitor) == 0) continue;
                    var current = LeagueLobbyWindowPlacement.MonitorKey(device.DeviceId);
                    if (current == null || key != null) return null;
                    key = current;
                }
                return null;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct FlashInfo
            {
                internal uint Size;
                internal IntPtr Window;
                internal uint Flags, Count, Timeout;
            }

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool FlashWindowEx(ref FlashInfo info);

            internal sealed class WindowHandles
            {
                public IntPtr Main;
                public IntPtr Cef;
                public WindowIdentity Identity;
            }

            internal sealed class WindowIdentity : ILeagueQueueWindow, ILeagueQueueTaskbarWindow
            {
                internal IntPtr Handle;
                internal uint ProcessId;
                internal long Started;
                private bool _ownsUninitializedLayer;
                internal bool Same(WindowIdentity other) => other != null && Handle == other.Handle && ProcessId == other.ProcessId && Started == other.Started;
                internal bool IsCurrent(bool requireVisible = true) => Same(ReadIdentity(Handle, requireVisible));
                internal bool IsNonMinimized() => !IsIconic(Handle) && IsCurrent();

                internal void RequestAttention()
                {
                    if (!IsCurrent()) return;
                    var info = new FlashInfo { Size = (uint)Marshal.SizeOf(typeof(FlashInfo)), Window = Handle,
                        Flags = 2, Count = 3 };
                    FlashWindowEx(ref info);
                }

                internal bool TryReadTopMost(out bool value)
                {
                    value = false;
                    return IsCurrent(false) && LeagueWindowNative.TryGetTopMost(Handle, out value) && IsCurrent(false);
                }

                internal bool SetTopMost(bool value) => IsCurrent(false) && LeagueWindowNative.SetTopMost(Handle, value);

                internal bool TryReadNormalBounds(out Rectangle value)
                {
                    value = Rectangle.Empty;
                    return IsCurrent() && !IsIconic(Handle) && !IsZoomed(Handle) &&
                        TryGetBounds(Handle, out value) && IsCurrent();
                }

                internal bool SetNormalBounds(Rectangle value)
                {
                    if (!TryReadNormalBounds(out var before)) return false;
                    return value.Size == before.Size ? Move(Handle, value.Location) :
                        SetBounds(Handle, value.Left, value.Top, value.Width, value.Height, SwpNoZOrder | SwpNoActivate);
                }

                internal bool TryReadFrame(out int value)
                {
                    value = 0;
                    if (!IsCurrent(false) || !TryReadStyle(Handle, -16, out var style)) return false;
                    value = style & FrameMask;
                    return true;
                }

                internal bool SetFrame(int value)
                {
                    if ((value & ~FrameMask) != 0 || !IsCurrent(false) ||
                        !TryReadStyle(Handle, -16, out var before)) return false;
                    if ((before & FrameMask) == value) return true;
                    if (!TryWriteStyle(Handle, -16, (before & ~FrameMask) | value)) return false;
                    if (IsCurrent(false) && RefreshFrame(Handle)) return true;
                    // Restore only the frame bits we just changed; do not overwrite unrelated flags.
                    if (IsCurrent(false) && TryReadStyle(Handle, -16, out var after) && (after & FrameMask) == value)
                    {
                        TryWriteStyle(Handle, -16, (after & ~FrameMask) | (before & FrameMask));
                        RefreshFrame(Handle);
                    }
                    return false;
                }

                internal bool TryReadOpacity(out int value)
                {
                    value = -1; // Original ordinary window, not a 100% alpha layered window.
                    if (!IsCurrent(false) || !TryReadStyle(Handle, -20, out var style)) return false;
                    if ((style & LayeredStyle) == 0) { _ownsUninitializedLayer = false; return true; }
                    if (!GetLayeredWindowAttributes(Handle, out _, out var alpha, out var flags))
                    {
                        // Only the exact instance that added the layer may identify an incomplete alpha initialization.
                        if (!_ownsUninitializedLayer || !IsCurrent(false)) return false;
                        value = -2;
                        return true;
                    }
                    _ownsUninitializedLayer = false;
                    if (flags != 2) return false;
                    value = alpha;
                    return true;
                }

                internal bool SetOpacity(int value)
                {
                    if (value < -1 || value > 255 || !IsCurrent(false) || !TryReadOpacity(out var before) ||
                        !TryReadStyle(Handle, -20, out var style)) return false;
                    if (value == before) return true;
                    if (value == -1)
                    {
                        if (!IsCurrent(false) || !TryWriteStyle(Handle, -20, style & ~LayeredStyle)) return false;
                        if (IsCurrent(false)) RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, 0x0485);
                        // Readback clears ownership once the ordinary style is observed.
                        return true;
                    }
                    var added = before == -1;
                    if (added)
                    {
                        SetLastError(0);
                        var classStyle = GetClassLong(Handle, -26);
                        if ((classStyle == 0 && Marshal.GetLastWin32Error() != 0) || (classStyle & 0xE0) != 0) return false;
                        if (!IsCurrent(false) || !TryWriteStyle(Handle, -20, style | LayeredStyle)) return false;
                        _ownsUninitializedLayer = true;
                    }
                    if (IsCurrent(false) && SetLayeredWindowAttributes(Handle, 0, (byte)value, 2))
                    {
                        _ownsUninitializedLayer = false;
                        return true;
                    }
                    // Roll back only an incomplete layer installed by this owner. If rollback fails,
                    // the ledger can observe -2 and retry restoration on the same window.
                    if (_ownsUninitializedLayer && IsCurrent(false) && TryReadOpacity(out var partial) && partial == -2 &&
                        TryReadStyle(Handle, -20, out var after) && (after & LayeredStyle) != 0 &&
                        IsCurrent(false))
                    {
                        TryWriteStyle(Handle, -20, after & ~LayeredStyle);
                        RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, 0x0485);
                    }
                    return false;
                }
                bool ILeagueQueueWindow.Current => IsCurrent();
                bool ILeagueQueueWindow.Minimized => IsIconic(Handle);
                bool ILeagueQueueWindow.Normal => IsCurrent() && !IsIconic(Handle) && !IsZoomed(Handle);
                bool ILeagueQueueWindow.Minimize() => IsCurrent() && !IsIconic(Handle) && !IsZoomed(Handle) && ShowWindowAsync(Handle, 7);
                bool ILeagueQueueWindow.Restore() => IsCurrent() && ShowWindowAsync(Handle, 4);
                string ILeagueQueueTaskbarWindow.Identity => new LeagueQueueTaskbarIdentity(Handle.ToInt64(), ProcessId, Started).Encode();
                bool ILeagueQueueTaskbarWindow.Current => IsCurrent();
                bool ILeagueQueueTaskbarWindow.Gone => IsGone();
                bool ILeagueQueueTaskbarWindow.Eligible => CanRemoveTaskbarTab();
                LeagueTaskbarRemoval ILeagueQueueTaskbarWindow.RemoveTab() => ChangeTaskbarTab(true);
                bool ILeagueQueueTaskbarWindow.AddTab() => ChangeTaskbarTab(false) == LeagueTaskbarRemoval.Accepted;

                private bool CanRemoveTaskbarTab()
                {
                    return IsCurrent() && IsIconic(Handle) && GetWindow(Handle, 4) == IntPtr.Zero &&
                        TryReadStyle(Handle, -20, out var style) && (style & 0x80) == 0 && IsCurrent();
                }

                private LeagueTaskbarRemoval ChangeTaskbarTab(bool remove)
                {
                    object instance = null;
                    var attempted = false;
                    try
                    {
                        if (!IsCurrent() || (remove && !CanRemoveTaskbarTab())) return LeagueTaskbarRemoval.NotAttempted;
                        instance = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("56FDF344-FD6D-11D0-958A-006097C9A090")));
                        var taskbar = instance as ITaskbarList;
                        if (taskbar == null || taskbar.HrInit() != 0 || !IsCurrent() || (remove && !CanRemoveTaskbarTab()))
                            return LeagueTaskbarRemoval.NotAttempted;
                        attempted = true;
                        return (remove ? taskbar.DeleteTab(Handle) : taskbar.AddTab(Handle)) == 0
                            ? LeagueTaskbarRemoval.Accepted : LeagueTaskbarRemoval.Unverified;
                    }
                    catch (Exception error)
                    {
                        AppLog.Info("League Shell taskbar operation unavailable: " + error.GetType().Name);
                        return attempted ? LeagueTaskbarRemoval.Unverified : LeagueTaskbarRemoval.NotAttempted;
                    }
                    finally
                    {
                        if (instance != null && Marshal.IsComObject(instance))
                            try { Marshal.FinalReleaseComObject(instance); } catch (Exception) { }
                    }
                }

                internal bool IsGone()
                {
                    if (!IsWindow(Handle) || !ClassEquals(Handle, "RCLIENT") || GetAncestor(Handle, GaRoot) != Handle) return true;
                    GetWindowThreadProcessId(Handle, out var pid);
                    if (pid != ProcessId) return true;
                    var current = ReadIdentity(Handle, false);
                    return current != null && !Same(current);
                }
            }

            [ComImport, Guid("56FDF342-FD6D-11D0-958A-006097C9A090"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface ITaskbarList
            {
                [PreserveSig] int HrInit();
                [PreserveSig] int AddTab(IntPtr hwnd);
                [PreserveSig] int DeleteTab(IntPtr hwnd);
                [PreserveSig] int ActivateTab(IntPtr hwnd);
                [PreserveSig] int SetActiveAlt(IntPtr hwnd);
            }

            [DllImport("user32.dll")]
            private static extern IntPtr GetWindow(IntPtr hwnd, uint command);

            internal static ILeagueQueueTaskbarWindow ParseTaskbarOwner(string value)
            {
                var identity = LeagueQueueTaskbarIdentity.Parse(value);
                if (identity == null || (IntPtr.Size == 4 && (identity.Handle < int.MinValue || identity.Handle > int.MaxValue))) return null;
                return new WindowIdentity { Handle = new IntPtr(identity.Handle), ProcessId = identity.ProcessId, Started = identity.Started };
            }

            private static WindowIdentity ReadIdentity(IntPtr hwnd, bool requireVisible = true)
            {
                if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || requireVisible && !IsWindowVisible(hwnd) ||
                    !ClassEquals(hwnd, "RCLIENT") || GetAncestor(hwnd, GaRoot) != hwnd) return null;
                GetWindowThreadProcessId(hwnd, out var pid);
                try
                {
                    using (var process = Process.GetProcessById((int)pid))
                    {
                        if (process.HasExited || !string.Equals(process.ProcessName, "LeagueClientUx", StringComparison.OrdinalIgnoreCase)) return null;
                        return new WindowIdentity { Handle = hwnd, ProcessId = pid, Started = process.StartTime.ToUniversalTime().Ticks };
                    }
                }
                catch { return null; }
            }

            internal static WindowIdentity TryFindUniqueWindow()
            {
                WindowIdentity result = null; bool ambiguous = false;
                var completed = EnumWindows(delegate(IntPtr hwnd, IntPtr state)
                {
                    var identity = ReadIdentity(hwnd);
                    if (identity == null) return true;
                    if (result != null) { ambiguous = true; return false; }
                    result = identity; return true;
                }, IntPtr.Zero);
                return ambiguous || !completed ? null : result;
            }

            internal static WindowHandles TryFindClientWindow()
            {
                var result = new WindowHandles();
                result.Identity = TryFindUniqueWindow();
                result.Main = result.Identity?.Handle ?? IntPtr.Zero;
                result.Cef = FindUniqueContent(result.Identity);
                return result;
            }

            private static IntPtr FindUniqueContent(WindowIdentity owner)
            {
                if (owner == null || !owner.IsCurrent()) return IntPtr.Zero;
                IntPtr child = IntPtr.Zero;
                var ambiguous = false;
                EnumChildWindows(owner.Handle, delegate(IntPtr hwnd, IntPtr state)
                {
                    if (!IsWindowVisible(hwnd) || !IsChildOf(owner.Handle, hwnd)) return true;
                    if (child != IntPtr.Zero) { ambiguous = true; return false; }
                    child = hwnd;
                    return true;
                }, IntPtr.Zero);
                return ambiguous || !owner.IsCurrent() ? IntPtr.Zero : child;
            }

            private static bool TryGetClientBounds(WindowIdentity owner, out Rectangle bounds)
            {
                bounds = Rectangle.Empty;
                if (owner == null || !owner.IsCurrent() || !GetClientRect(owner.Handle, out var client)) return false;
                var origin = new NativePoint();
                if (!ClientToScreen(owner.Handle, ref origin) || !owner.IsCurrent()) return false;
                bounds = new Rectangle(origin.X, origin.Y, client.Right - client.Left, client.Bottom - client.Top);
                return bounds.Width > 0 && bounds.Height > 0;
            }

            internal static bool ConfirmContentLayout(WindowIdentity owner)
            {
                var child = FindUniqueContent(owner);
                return child != IntPtr.Zero && TryGetClientBounds(owner, out var client) &&
                    TryGetBounds(child, out var content) && ContentLayoutMatches(client, content) &&
                    FindUniqueContent(owner) == child;
            }

            internal static bool TryRepairContentLayout(WindowIdentity owner, IntPtr child, out bool changed)
            {
                changed = false;
                // Only a unique visible direct child uses root-client coordinates.
                if (child == IntPtr.Zero || FindUniqueContent(owner) != child || GetAncestor(child, 1) != owner.Handle ||
                    !TryGetClientBounds(owner, out var client) || !TryGetBounds(child, out var before) ||
                    !Responsive(child) || FindUniqueContent(owner) != child || GetAncestor(child, 1) != owner.Handle ||
                    !TryGetClientBounds(owner, out var latest) || latest != client ||
                    !TryGetBounds(child, out var current) || current != before) return false;
                if (ContentLayoutMatches(client, before)) return true;
                var sent = SetBounds(child, 0, 0, client.Width, client.Height, SwpNoZOrder | SwpNoActivate);
                if (FindUniqueContent(owner) != child || !TryGetBounds(child, out var after)) return false;
                changed = before != after;
                return sent && ConfirmContentLayout(owner);
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct NativePoint { public int X; public int Y; }

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool ClientToScreen(IntPtr hwnd, ref NativePoint point);

            internal static bool BelongsToLeagueClientWindow(IntPtr hwnd)
            {
                var root = GetAncestor(hwnd, GaRoot);
                if (root == IntPtr.Zero) root = hwnd;
                if (!ClassEquals(root, "RCLIENT")) return false;
                uint pid;
                GetWindowThreadProcessId(root, out pid);
                return IsLeagueClientUxProcess(pid);
            }

            internal static bool IsMinimized(IntPtr hwnd) { return IsIconic(hwnd); }
            internal static bool IsMaximized(IntPtr hwnd) { return IsZoomed(hwnd); }
            internal static bool IsChildOf(IntPtr root, IntPtr child) => GetAncestor(child, GaRoot) == root && ClassEquals(child, "CefBrowserWindow");
            private const int FrameMask = 0x00C40000;
            private const int LayeredStyle = 0x00080000;
            private static bool TryReadStyle(IntPtr hwnd, int index, out int value)
            {
                SetLastError(0);
                value = GetWindowLong(hwnd, index);
                return value != 0 || Marshal.GetLastWin32Error() == 0;
            }
            private static bool TryWriteStyle(IntPtr hwnd, int index, int value)
            {
                SetLastError(0);
                var previous = SetWindowLong(hwnd, index, value);
                return previous != 0 || Marshal.GetLastWin32Error() == 0;
            }
            private static bool RefreshFrame(IntPtr hwnd) => SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
                SwpNoActivate | SwpNoZOrder | 0x0001 | 0x0002 | 0x0020);

            internal static bool TryGetTopMost(IntPtr hwnd, out bool value)
            {
                var ok = TryReadStyle(hwnd, -20, out var style);
                value = (style & 8) != 0;
                return ok;
            }

            [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
            private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

            [DllImport("user32.dll", EntryPoint = "GetClassLongW", SetLastError = true)]
            private static extern uint GetClassLong(IntPtr hwnd, int index);

            [DllImport("user32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);

            [DllImport("user32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool GetLayeredWindowAttributes(IntPtr hwnd, out uint key, out byte alpha, out uint flags);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool RedrawWindow(IntPtr hwnd, IntPtr updateRect, IntPtr updateRegion, uint flags);
            internal static bool Responsive(IntPtr hwnd) =>
                SendMessageTimeout(hwnd, 0, IntPtr.Zero, IntPtr.Zero, 0x0002 | 0x0001, 200, out _) != IntPtr.Zero;

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool IsWindow(IntPtr hwnd);

            [DllImport("user32.dll", SetLastError = true)]
            private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam,
                uint flags, uint timeout, out IntPtr result);

            [DllImport("kernel32.dll")]
            private static extern void SetLastError(uint error);
            internal static bool SetTopMost(IntPtr hwnd, bool enabled) =>
                SetWindowPos(hwnd, new IntPtr(enabled ? -1 : -2), 0, 0, 0, 0, SwpNoActivate | 0x0001 | 0x0002);
            internal static bool Move(IntPtr hwnd, Point point) =>
                SetWindowPos(hwnd, IntPtr.Zero, point.X, point.Y, 0, 0, SwpNoActivate | SwpNoZOrder | 0x0001);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool ShowWindowAsync(IntPtr hwnd, int command);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool IsZoomed(IntPtr hwnd);

            [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
            private static extern int GetWindowLong(IntPtr hwnd, int index);

            internal static bool TryGetBounds(IntPtr hwnd, out Rectangle rectangle)
            {
                NativeRect rect;
                if (!GetWindowRect(hwnd, out rect))
                {
                    rectangle = Rectangle.Empty;
                    return false;
                }
                rectangle = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
                return rectangle.Width > 0 && rectangle.Height > 0;
            }

            internal static bool SetBounds(IntPtr hwnd, int x, int y, int width, int height, uint flags)
            {
                return SetWindowPos(hwnd, IntPtr.Zero, x, y, width, height, flags);
            }

            internal static int GetDpi(IntPtr hwnd)
            {
                try
                {
                    var dpi = GetDpiForWindow(hwnd);
                    return dpi > 0 ? (int)dpi : 96;
                }
                catch (EntryPointNotFoundException) { return 96; }
                catch { return 96; }
            }

            private static bool ClassEquals(IntPtr hwnd, string expected)
            {
                var builder = new StringBuilder(128);
                return GetClassName(hwnd, builder, builder.Capacity) > 0 &&
                       string.Equals(builder.ToString(), expected, StringComparison.Ordinal);
            }

            private static bool IsLeagueClientUxProcess(uint pid)
            {
                if (pid == 0) return false;
                try
                {
                    using (var process = Process.GetProcessById((int)pid))
                        return string.Equals(process.ProcessName, "LeagueClientUx", StringComparison.OrdinalIgnoreCase);
                }
                catch { return false; }
            }

            private delegate bool EnumWindowProc(IntPtr hwnd, IntPtr state);

            [StructLayout(LayoutKind.Sequential)]
            private struct NativeRect
            {
                public int Left;
                public int Top;
                public int Right;
                public int Bottom;
            }

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool EnumWindows(EnumWindowProc callback, IntPtr state);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool EnumChildWindows(IntPtr parent, EnumWindowProc callback, IntPtr state);

            [DllImport("user32.dll", CharSet = CharSet.Unicode)]
            private static extern int GetClassName(IntPtr hwnd, StringBuilder className, int maxCount);

            [DllImport("user32.dll")]
            private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool GetClientRect(IntPtr hwnd, out NativeRect rect);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool IsIconic(IntPtr hwnd);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool IsWindowVisible(IntPtr hwnd);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

            [DllImport("user32.dll")]
            private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

            [DllImport("user32.dll")]
            private static extern uint GetDpiForWindow(IntPtr hwnd);
        }
    }
}
