using System;

namespace FACM.League
{
    internal enum LeagueGameLaunchStatus { None, Observing, ProcessPresent, ProcessMissing, Unobservable }

    internal sealed class LeagueGameLaunchObservation
    {
        private static readonly TimeSpan MissingThreshold = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan MaximumObservationGap = TimeSpan.FromSeconds(20);
        private LeagueClientSession _owner;
        private TimeSpan? _firstMissing;
        private TimeSpan _lastMissing;

        internal LeagueGameLaunchStatus Observe(LeagueDashboardPhaseState state, LeagueClientSession owner, TimeSpan now)
        {
            if (state == null || !state.Connected ||
                !string.Equals(state.Phase, "GameStart", StringComparison.OrdinalIgnoreCase))
            {
                _firstMissing = null;
                _owner = null;
                return LeagueGameLaunchStatus.None;
            }

            if (owner == null || state.GameProcessObserved != false)
            {
                _firstMissing = null;
                _owner = null;
                // A desktop-wide process observation can overlap a client handoff. It
                // remains a separate process observation, not current-client launch evidence.
                return owner != null && state.GameProcessObserved == true
                    ? LeagueGameLaunchStatus.ProcessPresent : LeagueGameLaunchStatus.Unobservable;
            }

            if (!_firstMissing.HasValue || !LeagueMatchmakingAutomationController.SameOwner(_owner, owner) ||
                now < _lastMissing || now - _lastMissing > MaximumObservationGap)
            {
                _firstMissing = now;
                _owner = owner;
            }
            _lastMissing = now;
            return now - _firstMissing.Value >= MissingThreshold
                ? LeagueGameLaunchStatus.ProcessMissing : LeagueGameLaunchStatus.Observing;
        }
    }
}
