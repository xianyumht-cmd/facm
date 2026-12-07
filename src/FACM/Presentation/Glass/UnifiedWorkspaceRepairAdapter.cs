using System;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using FACM.League;
using FACM.AppHost.Modules;
using FACM.Services;

namespace FACM.Presentation.Glass
{
    // Per-window repair action owner. The native repair and exit services retain their operations.
    internal sealed class UnifiedWorkspaceRepairAdapter
    {
        private readonly Func<bool> _canPublish;
        private readonly Action<string> _publish;
        private readonly Func<LeagueGameRepairService> _service;
        private readonly Func<LeagueEfficiencyModule> _efficiency;
        private readonly IWin32Window _dialogOwner;
        private CancellationTokenSource _repairCancellation;
        private LeagueGameRepairService _repairServiceOwner;
        private bool _repairBusy, _crashWatching;

        internal UnifiedWorkspaceRepairAdapter(Func<bool> canPublish, Action<string> publish,
            Func<LeagueGameRepairService> service, Func<LeagueEfficiencyModule> efficiency, IWin32Window dialogOwner = null)
        {
            _canPublish = canPublish ?? throw new ArgumentNullException(nameof(canPublish));
            _publish = publish ?? throw new ArgumentNullException(nameof(publish));
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _efficiency = efficiency ?? throw new ArgumentNullException(nameof(efficiency));
            _dialogOwner = dialogOwner;
        }

        internal void Sync()
        {
            if (!_canPublish()) return;
            var service = _service();
            _publish(new JavaScriptSerializer().Serialize(new
            {
                type = "repair-state",
                available = service != null,
                busy = _repairBusy,
                auto = service != null && service.AutoRepairEnabled,
                queueMinimize = service != null && service.QueueMinimizeEnabled,
                queueTray = service != null && service.QueueTrayEnabled,
                crashWatching = _crashWatching,
                watchLabel = UiTextRuntime.Text(UiTextKeys.LeagueUxCrashWatch),
                cancelWatchLabel = UiTextRuntime.Text(UiTextKeys.LeagueUxCrashWatchCancel)
            }));
        }

        internal void Apply(string action)
        {
            if (!_canPublish()) return;
            if (action == "crash-unwatch")
            {
                if (_crashWatching)
                {
                    Cancel();
                    PostRepairResult("success", UiTextRuntime.Text(UiTextKeys.LeagueUxCrashWatchCancel));
                    Sync();
                }
                return;
            }
            if (_repairBusy) return;
            var service = _service();
            if (service == null) { PostRepairResult("unavailable", null); return; }
            if (action == "auto" || action == "queue-minimize" || action == "queue-tray")
            {
                try
                {
                    var updated = action == "auto" ? service.SetAutoRepairEnabled(!service.AutoRepairEnabled) :
                        action == "queue-tray" ? service.SetQueueTrayEnabled(!service.QueueTrayEnabled) :
                        service.SetQueueMinimizeEnabled(!service.QueueMinimizeEnabled);
                    PostRepairResult(updated != null && updated.Success ? "success" : "failed",
                        updated == null ? null : updated.Message);
                    Sync();
                }
                catch (Exception exception)
                {
                    AppLog.Info("Unified auto-repair switch failed: " + exception.GetType().Name);
                    PostRepairResult("failed", null);
                }
                return;
            }
            if (action != "window" && action != "settlement" && action != "restart" && action != "exit" &&
                action != "launch-recovery" && action != "crash-watch" && action != "client-incidents" && action != "inspect-local-dump" && !LeagueGameRepairService.IsWindowAction(action))
                return;
            var cancellation = new CancellationTokenSource();
            _repairCancellation = cancellation;
            _repairServiceOwner = service;
            _repairBusy = true;
            _crashWatching = action == "crash-watch";
            if (_crashWatching) PostRepairResult("success", UiTextRuntime.Text(UiTextKeys.LeagueUxCrashWatching));
            PublishBusyState();
            RunRepairActionAsync(action, service, cancellation);
        }

        private async void RunRepairActionAsync(string action,
            LeagueGameRepairService service, CancellationTokenSource cancellation)
        {
            try
            {
                if (cancellation.IsCancellationRequested) return;
                if (action == "exit")
                {
                    var efficiency = _efficiency();
                    var result = efficiency == null ? null : await efficiency.RunExitGameAsync();
                    if (IsCurrentRepairOperation(cancellation))
                        PostRepairResult(result == null ? "failed" : result.Status, null);
                }
                else
                {
                    LeagueGameRepairResult result;
                    if (action == "window") result = await service.RepairWindowAsync(cancellation.Token);
                    else if (LeagueGameRepairService.IsWindowAction(action)) result = await service.ManageWindowAsync(action, cancellation.Token);
                    else if (action == "settlement") result = await service.SkipSettlementAsync(cancellation.Token);
                    else if (action == "crash-watch") result = await service.WatchForClientUxCrashAsync(cancellation.Token);
                    else if (action == "client-incidents") result = await service.ReadRecentClientIncidentsAsync(cancellation.Token);
                    else if (action == "inspect-local-dump")
                    {
                        // WebView2 cannot enter a modal loop inside its message callback.
                        await System.Threading.Tasks.Task.Yield();
                        if (!IsCurrentRepairOperation(cancellation)) return;
                        result = await service.InspectLocalDumpAsync(_dialogOwner, cancellation.Token);
                    }
                    else if (action == "launch-recovery")
                    {
                        var efficiency = _efficiency();
                        result = efficiency == null ? null : await efficiency.RunLaunchRecoveryAsync(cancellation.Token);
                    }
                    else result = await service.RestartClientUxAsync(cancellation.Token);
                    if (IsCurrentRepairOperation(cancellation))
                        PostRepairResult(result != null && result.Success ? "success" : "failed",
                            result == null ? null : result.Message);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                AppLog.Info("Unified repair action failed: " + exception.GetType().Name);
                if (IsCurrentRepairOperation(cancellation)) PostRepairResult("failed", null);
            }
            finally
            {
                if (ReferenceEquals(_repairCancellation, cancellation))
                {
                    _repairCancellation = null;
                    _repairServiceOwner = null;
                    _repairBusy = false;
                    _crashWatching = false;
                    PublishBusyState();
                }
                cancellation.Dispose();
            }
        }

        private void PublishBusyState()
        {
            // A WebView navigation or disposal can invalidate the bridge while the action owns its token.
            try { Sync(); }
            catch (Exception exception) { AppLog.Info("Unified repair state publish failed: " + exception.GetType().Name); }
        }

        private bool IsCurrentRepairOperation(CancellationTokenSource cancellation)
        {
            return _canPublish() && !cancellation.IsCancellationRequested &&
                ReferenceEquals(_repairCancellation, cancellation) &&
                ReferenceEquals(_service(), _repairServiceOwner);
        }

        internal void Cancel()
        {
            _repairBusy = false;
            _crashWatching = false;
            _repairServiceOwner = null;
            var cancellation = _repairCancellation;
            _repairCancellation = null;
            if (cancellation != null && !cancellation.IsCancellationRequested) cancellation.Cancel();
        }

        private void PostRepairResult(string status, string message)
        {
            if (!_canPublish()) return;
            _publish(new JavaScriptSerializer().Serialize(new
            {
                type = "repair-result", status = status, message = message
            }));
        }

        internal static void ValidateForSmokeTest()
        {
            var posted = 0;
            var adapter = new UnifiedWorkspaceRepairAdapter(() => true,
                delegate(string json) { if (json.Contains("repair-state")) posted++; },
                () => null, () => null);
            adapter.Sync();
            adapter.Cancel();
            var inactive = new UnifiedWorkspaceRepairAdapter(() => false,
                delegate { throw new InvalidOperationException("Inactive repair adapter published."); },
                () => null, () => null);
            inactive.Sync();
            var brokenBridge = new UnifiedWorkspaceRepairAdapter(() => true,
                delegate { throw new InvalidOperationException("Closed bridge"); }, () => null, () => null);
            brokenBridge.PublishBusyState();
            brokenBridge.Cancel();
            if (posted != 1 || adapter._repairBusy || inactive._repairBusy)
                throw new InvalidOperationException("Repair adapter route isolation changed.");
        }

    }
}
