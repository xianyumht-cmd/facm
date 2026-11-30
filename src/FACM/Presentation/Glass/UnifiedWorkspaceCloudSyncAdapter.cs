using System;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using FACM.League;
using FACM.Online;
using FACM.Services;

namespace FACM.Presentation.Glass
{
    // Owns the per-window cloud view and its event subscriptions, not the cloud transport.
    internal sealed class UnifiedWorkspaceCloudSyncAdapter
    {
        private readonly Func<bool> _canPublish;
        private readonly Action<string> _publish;
        private readonly Func<Action, bool> _onUi;
        private readonly AppSettings _settings;
        private readonly UiTextCatalog _ui;
        private readonly Action<EventHandler, bool> _setAccountSubscription;
        private readonly Func<GgmanAutoSyncService> _getObserver;
        private GgmanAutoSyncService _observer;
        private bool _hooked;
        private CompanionSnapshotDispatch _eventDispatch;
        private EventHandler _eventHandler;
        private bool _busy;
        private int _generation;

        internal UnifiedWorkspaceCloudSyncAdapter(Func<bool> canPublish, Action<string> publish,
            Func<Action, bool> onUi, AppSettings settings, UiTextCatalog ui,
            Action<EventHandler, bool> setAccountSubscription = null,
            Func<GgmanAutoSyncService> getObserver = null)
        {
            _canPublish = canPublish ?? throw new ArgumentNullException(nameof(canPublish));
            _publish = publish ?? throw new ArgumentNullException(nameof(publish));
            _onUi = onUi ?? throw new ArgumentNullException(nameof(onUi));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _ui = ui ?? throw new ArgumentNullException(nameof(ui));
            _setAccountSubscription = setAccountSubscription ?? new Action<EventHandler, bool>(SetAccountSubscription);
            _getObserver = getObserver ?? (() => GgmanAutoSyncService.Current);
        }

        private static void SetAccountSubscription(EventHandler handler, bool subscribe)
        {
            if (subscribe) GgmanAccountSession.Changed += handler;
            else GgmanAccountSession.Changed -= handler;
        }

        internal void Hook()
        {
            if (!_hooked)
            {
                var dispatch = new CompanionSnapshotDispatch();
                _eventDispatch = dispatch;
                _eventHandler = (sender, args) => HandleChanged(dispatch);
                _hooked = true;
                _setAccountSubscription(_eventHandler, true);
            }
            RefreshObserver();
        }

        private void RefreshObserver()
        {
            var current = _getObserver();
            if (ReferenceEquals(current, _observer)) return;
            if (_observer != null) _observer.StateChanged -= _eventHandler;
            _observer = current;
            if (_hooked && _observer != null) _observer.StateChanged += _eventHandler;
        }

        private void HandleChanged(CompanionSnapshotDispatch dispatch)
        {
            // Each subscription captures its own activation, including producer
            // callbacks copied before unsubscription but invoked after re-entry.
            if (!dispatch.TrySchedule()) return;
            try
            {
                if (!_onUi(delegate
                {
                    if (!dispatch.TryDrain() || !ReferenceEquals(dispatch, _eventDispatch) || !_hooked) return;
                    try { RefreshObserver(); Sync(); }
                    catch (Exception error)
                    { AppLog.Info("Unified cloud observation unavailable: " + error.GetType().Name); }
                })) dispatch.CancelScheduled();
            }
            catch (Exception error)
            {
                dispatch.CancelScheduled();
                AppLog.Info("Unified cloud dispatch unavailable: " + error.GetType().Name);
            }
        }

        internal void Unhook()
        {
            if (!_hooked) return;
            _hooked = false;
            var dispatch = _eventDispatch;
            _eventDispatch = null;
            if (dispatch != null) dispatch.Stop();
            _generation++;
            var handler = _eventHandler;
            _eventHandler = null;
            _setAccountSubscription(handler, false);
            if (_observer != null) _observer.StateChanged -= handler;
            _observer = null;
        }

        internal void Leave()
        {
            if (_hooked) Unhook();
            else _generation++;
        }

        internal void Sync()
        {
            // Rendering is best effort. It must not prevent an already accepted cloud
            // action or leave its busy flag set if WebView2 disappears during navigation.
            try { SyncCore(); }
            catch (Exception error)
            { AppLog.Info("Unified cloud state publication unavailable: " + error.GetType().Name); }
        }

        private void SyncCore()
        {
            if (!_canPublish()) return;
            var service = GgmanAutoSyncService.Current;
            var account = GgmanAccountSession.Current;
            var status = service == null ? _ui.Get(UiTextKeys.AutoSyncWaiting) : _ui.Get(service.StatusKey);
            if (service != null && !string.IsNullOrWhiteSpace(service.ConflictCategory))
            {
                var category = service.ConflictCategory == "app" ? UiTextKeys.UnifiedSyncSettings :
                    service.ConflictCategory == "text" ? UiTextKeys.UnifiedSyncText : UiTextKeys.UnifiedSyncEsc;
                status = string.Format(status, _ui.Get(category));
            }
            _publish(new JavaScriptSerializer().Serialize(new
            {
                type = "cloud-state", localOnly = _settings.LocalOnlyMode,
                loggedIn = account != null, account = account == null ? null : account.Email,
                autoSync = _settings.AutoConfigSyncEnabled,
                autoGameRestore = _settings.GameAutoRestoreEnabled,
                status, busy = _busy || (service != null && service.IsBusy),
                available = service != null,
                conflict = service == null ? null : service.ConflictCategory,
                conflictHasRemote = service != null && service.ConflictHasRemote
            }));
        }

        internal void Toggle(string request)
        {
            if (!_canPublish()) return;
            if (_busy) { Sync(); PostResult("busy"); return; }
            if (_settings.LocalOnlyMode) { Sync(); PostResult("local-only"); return; }
            var parts = (request ?? string.Empty).Split(':');
            if (parts.Length != 2 || (parts[1] != "true" && parts[1] != "false"))
            { Sync(); PostResult("invalid"); return; }
            var service = GgmanAutoSyncService.Current;
            if (service == null || service.IsBusy) { Sync(); PostResult("busy"); return; }
            try
            {
                if (parts[0] == "config") service.SetEnabled(parts[1] == "true");
                else if (parts[0] == "game") service.SetGameAutoRestoreEnabled(parts[1] == "true");
                else { Sync(); PostResult("invalid"); return; }
                Sync();
                PostResult("saved");
            }
            catch (Exception exception)
            {
                AppLog.Info("Unified cloud preference update failed: " + exception.GetType().Name);
                PostResult("failed");
                Sync();
            }
        }

        internal async void PublishGameProfile()
        {
            if (!_canPublish() || _busy) return;
            if (_settings.LocalOnlyMode) { PostResult("local-only"); return; }
            var service = GgmanAutoSyncService.Current;
            var account = GgmanAccountSession.Current;
            if (account == null || service == null || service.IsBusy)
            { PostResult("unavailable"); return; }
            _busy = true;
            var generation = _generation;
            Sync();
            try
            {
                var version = await service.PublishGameProfileAsync();
                if (!GgmanAccountSession.IsCurrent(account))
                { PostResultIfCurrent(generation, "context-changed"); return; }
                PostResultIfCurrent(generation, "published", version);
            }
            catch (OperationCanceledException) { PostResultIfCurrent(generation, "context-changed"); }
            catch (Exception exception)
            {
                AppLog.Info("Unified game profile upload failed: " + exception.GetType().Name);
                PostResultIfCurrent(generation, "failed");
            }
            finally { _busy = false; Sync(); }
        }

        internal async void ResolveConflict()
        {
            if (!_canPublish() || _busy) return;
            if (_settings.LocalOnlyMode) { PostResult("local-only"); return; }
            var service = GgmanAutoSyncService.Current;
            var account = GgmanAccountSession.Current;
            if (service == null || account == null || service.IsBusy ||
                string.IsNullOrEmpty(service.ConflictCategory))
            { PostResult("unavailable"); return; }
            if (service.ConflictCategory == "text" && UiTextEditorPanel.HasPendingVisibleChanges)
            { PostResult("unsaved"); return; }
            _busy = true;
            var generation = _generation;
            Sync();
            try
            {
                await service.ResolveConflictAsync(true);
                if (!GgmanAccountSession.IsCurrent(account))
                { PostResultIfCurrent(generation, "context-changed"); return; }
                PostResultIfCurrent(generation,
                    string.IsNullOrEmpty(service.ConflictCategory) ? "resolved" : "failed");
            }
            catch (Exception exception)
            {
                AppLog.Info("Unified cloud conflict resolution failed: " + exception.GetType().Name);
                PostResultIfCurrent(generation, "failed");
            }
            finally { _busy = false; Sync(); }
        }

        private void PostResultIfCurrent(int generation, string status, long version = 0)
        {
            if (generation == _generation) PostResult(status, version);
        }

        private void PostResult(string status, long version = 0)
        {
            try
            {
                if (_canPublish())
                    _publish(new JavaScriptSerializer().Serialize(new { type = "cloud-result", status, version }));
            }
            catch (Exception error)
            { AppLog.Info("Unified cloud result publication unavailable: " + error.GetType().Name); }
        }

        internal static void ValidateForSmokeTest()
        {
            var posts = 0;
            var adapter = new UnifiedWorkspaceCloudSyncAdapter(() => false,
                delegate { posts++; }, delegate(Action work) { work(); return true; },
                new AppSettings(), UiTextCatalog.Load());
            adapter.Toggle("config:true");
            adapter.PublishGameProfile();
            adapter.ResolveConflict();
            adapter.Leave();
            if (posts != 0 || adapter._generation != 1)
                throw new InvalidOperationException("Cloud adapter route and generation isolation changed.");

            var pending = new Queue<Action>();
            var enqueueAvailable = true;
            var observations = 0;
            var subscribed = 0;
            var unsubscribed = 0;
            var throwOnEnqueue = false;
            var signalOnDrain = false;
            EventHandler subscription = null;
            var lifecycle = new UnifiedWorkspaceCloudSyncAdapter(
                () =>
                {
                    observations++;
                    if (signalOnDrain)
                    {
                        signalOnDrain = false;
                        subscription(null, EventArgs.Empty);
                    }
                    return false;
                }, delegate { throw new InvalidOperationException(); },
                work =>
                {
                    if (throwOnEnqueue) throw new InvalidOperationException("synthetic enqueue failure");
                    if (!enqueueAvailable) return false;
                    pending.Enqueue(work);
                    return true;
                },
                new AppSettings(), UiTextCatalog.Load(),
                (handler, attach) =>
                {
                    if (attach)
                    {
                        if (subscription != null) throw new InvalidOperationException("Duplicate account observer.");
                        subscription = handler;
                        subscribed++;
                    }
                    else
                    {
                        if (subscription != handler) throw new InvalidOperationException("Incorrect account observer removal.");
                        subscription = null;
                        unsubscribed++;
                    }
                }, () => null);
            try
            {
                lifecycle.Hook();
                lifecycle.Hook();
                for (var i = 0; i < 1000; i++) subscription(null, EventArgs.Empty);
                if (pending.Count != 1 || subscribed != 1)
                    throw new InvalidOperationException("Cloud event burst was not coalesced.");
                var previouslyCaptured = subscription;
                lifecycle.Leave();
                previouslyCaptured(null, EventArgs.Empty);
                if (lifecycle._hooked || lifecycle._eventDispatch != null || pending.Count != 1 ||
                    subscription != null || unsubscribed != 1)
                    throw new InvalidOperationException("Cloud route retained an observation after leaving.");
                lifecycle.Hook();
                previouslyCaptured(null, EventArgs.Empty);
                if (pending.Count != 1)
                    throw new InvalidOperationException("Detached cloud producer entered a new activation.");
                subscription(null, EventArgs.Empty);
                if (pending.Count != 2) throw new InvalidOperationException("Cloud route did not rearm.");
                pending.Dequeue()();
                if (observations != 0) throw new InvalidOperationException("Old cloud activation drained into a new route.");
                pending.Dequeue()();
                if (observations != 1 || subscribed != 2)
                    throw new InvalidOperationException("New cloud observation did not drain.");
                enqueueAvailable = false;
                subscription(null, EventArgs.Empty);
                enqueueAvailable = true;
                throwOnEnqueue = true;
                subscription(null, EventArgs.Empty);
                throwOnEnqueue = false;
                subscription(null, EventArgs.Empty);
                if (pending.Count != 1) throw new InvalidOperationException("Rejected cloud enqueue retained its slot.");
                signalOnDrain = true;
                pending.Dequeue()();
                if (observations != 2 || pending.Count != 1)
                    throw new InvalidOperationException("Cloud state change during drain did not rearm.");
                lifecycle.Unhook();
                lifecycle.Unhook();
                pending.Dequeue()();
                if (observations != 2 || unsubscribed != 2 || subscription != null)
                    throw new InvalidOperationException("Hidden cloud route published a queued observation.");
            }
            finally { lifecycle.Unhook(); }

            var attempts = 0;
            var unavailableBridge = new UnifiedWorkspaceCloudSyncAdapter(() => true,
                delegate { attempts++; throw new InvalidOperationException("synthetic bridge unavailable"); },
                work => false, new AppSettings(), UiTextCatalog.Load());
            unavailableBridge.PostResult("failed");
            unavailableBridge.PostResult("saved");
            if (attempts != 2) throw new InvalidOperationException("Cloud result publication did not recover after failure.");
            // Even eligibility checks may fail while the native browser is being released.
            var unavailableState = new UnifiedWorkspaceCloudSyncAdapter(
                () => { throw new InvalidOperationException("synthetic eligibility failure"); },
                delegate { throw new InvalidOperationException(); },
                work => false, new AppSettings(), UiTextCatalog.Load());
            unavailableState.Sync();
            unavailableState.PostResult("failed");
        }
    }
}
