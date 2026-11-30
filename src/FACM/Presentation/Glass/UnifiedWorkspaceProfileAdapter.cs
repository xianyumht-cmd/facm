using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using FACM.AppHost.Modules;
using FACM.League;
using FACM.Services;

namespace FACM.Presentation.Glass
{
    internal sealed class UnifiedWorkspaceProfileAdapter
    {
        private readonly Func<bool> _canPublish;
        private readonly Action<string> _publish;
        private readonly Func<Action, bool> _scheduleRefresh;
        private readonly Action _refresh;
        private LeaguePersonalStatsModule _observer;
        private CompanionSnapshotDispatch _eventDispatch;
        private Action _detachObserver;

        internal UnifiedWorkspaceProfileAdapter(Func<bool> canPublish,
            Action<string> publish, Func<Action, bool> scheduleRefresh, Action refresh)
        {
            _canPublish = canPublish ?? throw new ArgumentNullException(nameof(canPublish));
            _publish = publish ?? throw new ArgumentNullException(nameof(publish));
            _scheduleRefresh = scheduleRefresh ?? throw new ArgumentNullException(nameof(scheduleRefresh));
            _refresh = refresh ?? throw new ArgumentNullException(nameof(refresh));
        }

        internal void Observe(LeaguePersonalStatsModule module)
        {
            if (ReferenceEquals(_observer, module)) return;
            Stop();
            _observer = module;
            if (module != null)
                AttachObservation(handler => module.StatsChanged += handler, handler => module.StatsChanged -= handler);
        }

        private void AttachObservation(Action<Action> subscribe, Action<Action> unsubscribe)
        {
            var dispatch = new CompanionSnapshotDispatch();
            // Capture the activation itself, not the current observer, so a late event
            // from a detached module can never schedule work for its replacement.
            Action changed = () => OnStatsChanged(dispatch);
            _eventDispatch = dispatch;
            _detachObserver = () => unsubscribe(changed);
            subscribe(changed);
        }

        private void OnStatsChanged(CompanionSnapshotDispatch dispatch)
        {
            if (!dispatch.TrySchedule()) return;
            try
            {
                if (!_scheduleRefresh(delegate
                {
                    if (!dispatch.TryDrain() || !ReferenceEquals(dispatch, _eventDispatch)) return;
                    try { _refresh(); }
                    catch (Exception error)
                    { AppLog.Info("Unified personal stats refresh unavailable: " + error.GetType().Name); }
                })) dispatch.CancelScheduled();
            }
            catch (Exception error)
            {
                dispatch.CancelScheduled();
                AppLog.Info("Unified personal stats dispatch unavailable: " + error.GetType().Name);
            }
        }

        internal void Sync(LeaguePersonalStatsModule module, bool localOnly)
        {
            try
            {
                if (!_canPublish()) return;
                Observe(module);
                if (module == null)
                {
                    _publish("{\"type\":\"local-profile-unavailable\"}");
                    return;
                }
                _publish(Serialize(module.GetSnapshot(), localOnly));
            }
            catch (Exception error)
            { AppLog.Info("Unified personal stats publication unavailable: " + error.GetType().Name); }
        }

        private static string Serialize(LeaguePersonalStatsViewSnapshot snapshot, bool localOnly)
        {
            return new JavaScriptSerializer().Serialize(new
            {
                type = "local-profile",
                localOnly,
                played = snapshot.PlayedAccounts,
                activeDays = snapshot.ActiveDays,
                streak = snapshot.CurrentStreakDays,
                recent7 = snapshot.Recent7ActiveDays,
                recent30 = snapshot.Recent30ActiveDays,
                newThisMonth = snapshot.NewAccountsThisMonth,
                firstSeen = snapshot.FirstSeenUtc.HasValue
                    ? snapshot.FirstSeenUtc.Value.ToLocalTime().ToString("yyyy-MM-dd") : null,
                lastSeen = snapshot.LastSeenUtc.HasValue
                    ? snapshot.LastSeenUtc.Value.ToLocalTime().ToString("yyyy-MM-dd") : null,
                accounts = snapshot.RecentAccounts == null ? new object[0] :
                    snapshot.RecentAccounts.Take(30).Select(item => new
                    {
                        name = item.DisplayName,
                        region = item.Region,
                        seen = item.SeenCount,
                        first = item.FirstSeenUtc.HasValue
                            ? item.FirstSeenUtc.Value.ToLocalTime().ToString("yyyy-MM-dd") : null,
                        last = item.LastSeenUtc.HasValue
                            ? item.LastSeenUtc.Value.ToLocalTime().ToString("yyyy-MM-dd") : null
                    }).ToArray()
            });
        }

        internal void Stop()
        {
            var dispatch = _eventDispatch;
            _eventDispatch = null;
            if (dispatch != null) dispatch.Stop();
            var detach = _detachObserver;
            _detachObserver = null;
            _observer = null;
            if (detach != null) detach();
        }

        internal static void ValidateForSmokeTest()
        {
            var json = Serialize(new LeaguePersonalStatsViewSnapshot(), true);
            if (!json.Contains("\"type\":\"local-profile\"") ||
                !json.Contains("\"localOnly\":true"))
                throw new InvalidOperationException("Local profile JSON contract changed.");
            var first = 0;
            var second = 0;
            var hidden = new UnifiedWorkspaceProfileAdapter(() => false,
                delegate { first++; }, work => false, () => { });
            var shown = new UnifiedWorkspaceProfileAdapter(() => true,
                delegate { second++; }, work => false, () => { });
            hidden.Sync(null, true);
            shown.Sync(null, false);
            hidden.Stop();
            shown.Stop();
            if (first != 0 || second != 1)
                throw new InvalidOperationException("Profile adapters leaked state across workbenches.");

            var pending = new Queue<Action>();
            var refreshes = 0;
            var attachCount = 0;
            var detachCount = 0;
            var accept = true;
            var fail = false;
            Action callback = null;
            Action<Action> attach = handler =>
            {
                if (callback != null) throw new InvalidOperationException("Duplicate personal stats subscription.");
                callback = handler;
                attachCount++;
            };
            Action<Action> detach = handler =>
            {
                if (callback != handler) throw new InvalidOperationException("Wrong personal stats subscription removed.");
                callback = null;
                detachCount++;
            };
            var lifecycle = new UnifiedWorkspaceProfileAdapter(() => true, delegate { },
                work =>
                {
                    if (fail) throw new InvalidOperationException("synthetic dispatch failure");
                    if (!accept) return false;
                    pending.Enqueue(work);
                    return true;
                }, () => refreshes++);
            lifecycle.AttachObservation(attach, detach);
            var oldCallback = callback;
            for (var i = 0; i < 1000; i++) oldCallback();
            if (pending.Count != 1) throw new InvalidOperationException("Personal stats dispatch burst was not coalesced.");
            lifecycle.Stop();
            lifecycle.AttachObservation(attach, detach);
            oldCallback();
            if (pending.Count != 1) throw new InvalidOperationException("Detached stats observer scheduled a new activation.");
            callback();
            pending.Dequeue()();
            if (refreshes != 0 || pending.Count != 1)
                throw new InvalidOperationException("Old personal stats callback was not fenced.");
            pending.Dequeue()();
            if (refreshes != 1) throw new InvalidOperationException("New personal stats refresh was lost.");
            accept = false;
            callback();
            accept = true;
            fail = true;
            callback();
            fail = false;
            callback();
            if (pending.Count != 1) throw new InvalidOperationException("Personal stats dispatch slot was retained on failure.");
            lifecycle.Stop();
            lifecycle.Stop();
            pending.Dequeue()();
            if (refreshes != 1 || attachCount != 2 || detachCount != 2 || callback != null)
                throw new InvalidOperationException("Personal stats observer did not stop cleanly.");
            var failures = 0;
            var unavailable = new UnifiedWorkspaceProfileAdapter(() => true,
                delegate { failures++; throw new InvalidOperationException("synthetic bridge failure"); },
                work => false, () => { });
            unavailable.Sync(null, true);
            unavailable.Sync(null, false);
            if (failures != 2) throw new InvalidOperationException("Personal stats publication could not recover.");
        }
    }
}
