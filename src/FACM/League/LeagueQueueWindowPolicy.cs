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
        private int _restoreAttempts;
        private ILeagueQueueWindow _owned;

        internal void Observe(bool queue, System.Func<ILeagueQueueWindow> find)
        {
            if (!queue) _attempted = false;
            if (_owned != null)
            {
                if (!_owned.Current) Clear();
                else
                {
                    var minimized = _owned.Minimized;
                    if (_restoreRequested)
                    {
                        if (!minimized) Clear();
                        return;
                    }
                    if (minimized) _observedMinimized = true;
                    else if (_observedMinimized) { Clear(); return; } // Manual restore wins.
                    if (!queue && _restoreAttempts < 2)
                    {
                        _restoreAttempts++;
                        // Restore also cancels a previously accepted asynchronous minimize if its
                        // visible state had not yet caught up when Gameflow left the queue.
                        if (_owned.Restore()) _restoreRequested = true;
                    }
                    return;
                }
            }
            if (!queue || _attempted || find == null) return;
            _attempted = true;
            var target = find();
            if (target == null || !target.Current || !target.Normal || target.Minimized) return;
            if (target.Minimize())
            {
                _owned = target;
                _observedMinimized = target.Minimized;
            }
        }

        private void Clear()
        {
            _owned = null; _observedMinimized = _restoreRequested = false; _restoreAttempts = 0;
        }
    }
}
