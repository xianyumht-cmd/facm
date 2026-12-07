namespace FACM.League
{
    internal interface ILeagueQueueWindow
    {
        bool Current { get; }
        bool Minimized { get; }
        bool Normal { get; }
        bool Minimize();
        bool Restore();
    }

    // Called under the native window owner's lock. Follow-ups are bounded and local.
    internal sealed class LeagueQueueWindowPolicy
    {
        private const int ObservationLimit = 3;
        private const int RestoreLimit = 2;
        private bool _attempted, _observedMinimized, _restoring, _restoreRequested, _restoreExhausted;
        private int _restoreAttempts, _resolveAttempts, _minimizeChecks, _restoreChecks;
        private ILeagueQueueWindow _owned;

        internal ILeagueQueueWindow OwnedMinimized =>
            _owned != null && !_restoring && _observedMinimized && _owned.Current && _owned.Minimized ? _owned : null;

        internal bool NeedsObservation => _owned != null
            ? (_restoring ? !_restoreExhausted : !_observedMinimized && _minimizeChecks < ObservationLimit)
            : !_attempted && _resolveAttempts > 0;

        internal string Observe(bool queue, System.Func<ILeagueQueueWindow> find, bool followup = true, bool rearm = true)
        {
            if (!queue)
            {
                if (rearm) _attempted = false;
                else if (_resolveAttempts > 0) _attempted = true;
                _resolveAttempts = 0;
            }
            if (_owned != null)
            {
                // A new queue overlapping restoration must not minimize again, even if
                // ownership is lost or the user changes the window before restore readback.
                if (queue && _restoring) _attempted = true;
                if (!_owned.Current) { Clear(); return "owner-lost"; }
                var minimized = _owned.Minimized;
                // A user-restored or maximized window no longer belongs to this operation.
                if (!minimized && (!_owned.Normal || (!_restoring && _observedMinimized)))
                { Clear(); return "manual-window-change"; }
                var justMinimized = minimized && !_observedMinimized;
                if (minimized) _observedMinimized = true;
                if (!queue) _restoring = true;
                if (_restoring)
                {
                    if (_restoreRequested)
                    {
                        if (!minimized && _observedMinimized)
                        { Clear(); return "restore-state-normal"; }
                        if (_restoreExhausted || !followup || ++_restoreChecks < ObservationLimit) return null;
                        if (!minimized)
                        {
                            // Neither asynchronous transition was observed. Normal is real;
                            // completion and ordering of the requests are not established.
                            Clear(); return "restore-normal-order-unverified";
                        }
                        if (_restoreAttempts >= RestoreLimit)
                        {
                            if (_restoreExhausted) return null;
                            _restoreExhausted = true;
                            return "restore-state-unverified";
                        }
                        _restoreRequested = false;
                    }
                    // Even a rejected request can be followed by a manual normal-state change.
                    if (!minimized && _observedMinimized)
                    { Clear(); return "restore-state-normal"; }
                    if (_restoreExhausted)
                    {
                        if (!minimized && !_observedMinimized)
                        { Clear(); return "restore-normal-order-unverified"; }
                        return null;
                    }
                    if (_restoreAttempts != 0 && !followup) return null;
                    _restoreAttempts++;
                    _restoreChecks = 0;
                    if (_owned.Restore())
                    { _restoreRequested = true; return "restore-requested"; }
                    if (_restoreAttempts >= RestoreLimit)
                    { _restoreExhausted = true; return "restore-rejected"; }
                    return "restore-rejected-retry";
                }
                if (!minimized && followup && _minimizeChecks < ObservationLimit && ++_minimizeChecks == ObservationLimit)
                    return "minimize-state-unverified";
                return justMinimized ? "minimized-observed" : null;
            }
            if (!queue || _attempted || find == null || (_resolveAttempts > 0 && !followup)) return null;
            var target = find();
            if (target == null || !target.Current)
            {
                if (++_resolveAttempts < ObservationLimit) return null;
                _attempted = true;
                return "target-unavailable";
            }
            _attempted = true;
            if (!target.Normal || target.Minimized) return null;
            if (!target.Minimize()) return "minimize-rejected";
            _owned = target;
            _observedMinimized = target.Minimized;
            return _observedMinimized ? "minimized-observed" : "minimize-requested";
        }

        internal string RequestRestore()
        {
            if (_owned == null)
            {
                if (_attempted || _resolveAttempts == 0) return "no-owned-window";
                // An explicit restore also cancels an unfinished search for a window
                // to minimize. Do not claim a restore or rearm the same queue.
                _resolveAttempts = 0;
                _attempted = true;
                return "pending-minimize-cancelled";
            }
            _attempted = true;
            // A deliberate user retry may reopen an exhausted bounded restore, never a new minimize.
            if (_restoreExhausted)
            {
                _restoreExhausted = _restoreRequested = false;
                _restoreAttempts = _restoreChecks = 0;
            }
            return Observe(false, null, false, false) ?? "restore-pending";
        }

        internal string Stop()
        {
            if (_owned == null) return null;
            if (!_owned.Current) { Clear(); return "shutdown-owner-lost"; }
            if (!_owned.Minimized && (_observedMinimized || !_owned.Normal))
            { Clear(); return "shutdown-window-normal"; }
            // The owner cannot wait for asynchronous readback during disposal.
            var accepted = _owned.Restore();
            Clear();
            return accepted ? "shutdown-restore-requested-unverified" : "shutdown-restore-rejected";
        }

        private void Clear()
        {
            _owned = null;
            _observedMinimized = _restoring = _restoreRequested = _restoreExhausted = false;
            _restoreAttempts = _minimizeChecks = _restoreChecks = 0;
        }
    }
}
