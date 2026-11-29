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

    // Called by the existing Gameflow observer under the native window owner's lock.
    internal sealed class LeagueQueueWindowPolicy
    {
        private bool _attempted, _observedMinimized, _restoreRequested;
        private int _restoreAttempts, _resolveAttempts;
        private ILeagueQueueWindow _owned;

        internal string Observe(bool queue, System.Func<ILeagueQueueWindow> find)
        {
            if (!queue) { _attempted = false; _resolveAttempts = 0; }
            if (_owned != null)
            {
                if (!_owned.Current) { Clear(); return "owner-lost"; }
                var minimized = _owned.Minimized;
                if (_restoreRequested)
                {
                    if (!minimized) { Clear(); return "restore-state-normal"; }
                    return null;
                }
                // A user-restored or maximized window no longer belongs to this operation.
                if (!minimized && (_observedMinimized || !_owned.Normal))
                { Clear(); return "manual-window-change"; }
                var justMinimized = minimized && !_observedMinimized;
                if (minimized) _observedMinimized = true;
                if (!queue && _restoreAttempts < 2)
                {
                    _restoreAttempts++;
                    // Restore also follows a pending asynchronous minimize if Gameflow left the queue
                    // before the window state caught up. No repeat after an accepted restore request.
                    if (_owned.Restore()) { _restoreRequested = true; return "restore-requested"; }
                    return _restoreAttempts == 2 ? "restore-rejected" : "restore-rejected-retry";
                }
                return justMinimized ? "minimized-observed" : null;
            }
            if (!queue || _attempted || find == null) return null;
            var target = find();
            if (target == null || !target.Current)
            {
                if (++_resolveAttempts < 3) return null;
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

        private void Clear()
        {
            _owned = null; _observedMinimized = _restoreRequested = false; _restoreAttempts = 0;
        }
    }
}
