using System;
using System.Web.Script.Serialization;
using FACM.League;
using FACM.Services;

namespace FACM.Presentation.Glass
{
    internal sealed class UnifiedWorkspaceGameflowAdapter
    {
        private readonly Func<bool> _canPublish;
        private readonly Action<string> _publish;
        private StatusProjection _state = StatusProjection.From(null);
        private StatusProjection _published;
        private bool _hasPublished;

        // Compare only the actual browser contract; heartbeat timestamps, budget
        // changes and ranked-queue evidence remain available to other consumers.
        private struct StatusProjection
        {
            internal bool Connected, Observed, ClientProcess, GameProcess, LaunchDelayed, RankedLoading;
            internal string Phase;
            internal LeagueGameLaunchStatus LaunchStatus;

            internal static StatusProjection From(LeagueDashboardPhaseState state)
            {
                var connected = state != null && state.Connected;
                return new StatusProjection
                {
                    Connected = connected, Observed = state != null,
                    ClientProcess = state != null && state.ClientProcessDetected,
                    GameProcess = state != null && state.GameProcessDetected,
                    LaunchStatus = connected && string.Equals(state.Phase, "GameStart", StringComparison.OrdinalIgnoreCase)
                        ? state.LaunchStatus : LeagueGameLaunchStatus.None,
                    LaunchDelayed = connected && string.Equals(state.Phase, "GameStart", StringComparison.OrdinalIgnoreCase) &&
                        state.LaunchStatus == LeagueGameLaunchStatus.ProcessMissing,
                    RankedLoading = connected && string.Equals(state.Phase, "GameStart", StringComparison.OrdinalIgnoreCase) &&
                        state.IsRankedQueue == true,
                    Phase = connected ? (state.Phase ?? string.Empty) : string.Empty
                };
            }

            internal bool SameAs(StatusProjection other)
            {
                return Connected == other.Connected && Observed == other.Observed &&
                    ClientProcess == other.ClientProcess && GameProcess == other.GameProcess && LaunchDelayed == other.LaunchDelayed &&
                    RankedLoading == other.RankedLoading && LaunchStatus == other.LaunchStatus &&
                    string.Equals(Phase, other.Phase, StringComparison.Ordinal);
            }

            internal string ToJson()
            {
                return new JavaScriptSerializer().Serialize(new
                {
                    type = "status", connected = Connected, phase = Phase,
                    observed = Observed, clientProcess = ClientProcess, gameProcess = GameProcess,
                    launchDelayed = LaunchDelayed, launchStatus = LaunchStatus.ToString(), rankedLoading = RankedLoading
                });
            }
        }

        internal UnifiedWorkspaceGameflowAdapter(Func<bool> canPublish, Action<string> publish)
        {
            _canPublish = canPublish ?? throw new ArgumentNullException(nameof(canPublish));
            _publish = publish ?? throw new ArgumentNullException(nameof(publish));
        }

        internal void Update(LeagueDashboardPhaseState state)
        {
            _state = StatusProjection.From(state);
            PublishState(false);
        }

        internal void Sync()
        {
            // Explicit hydration is unconditional, including same-state reopen
            // and recovery after a best-effort WebView suspension.
            PublishState(true);
        }

        private void PublishState(bool force)
        {
            try
            {
                if (!_canPublish())
                {
                    _hasPublished = false;
                    return;
                }
                var state = _state;
                if (!force && _hasPublished && _published.SameAs(state)) return;
                _publish(state.ToJson());
                _published = state;
                _hasPublished = true;
            }
            catch (Exception error)
            {
                // Failed bridge delivery must not suppress retry or interrupt
                // the separate quick-tools phase observer.
                _hasPublished = false;
                AppLog.Info("Unified workspace gameflow publication unavailable: " + error.GetType().Name);
            }
        }

        internal void PostPageStatus(string type, string status)
        {
            if (_canPublish()) _publish(new JavaScriptSerializer().Serialize(new { type, status }));
        }

        private static string Serialize(LeagueDashboardPhaseState state)
        {
            return StatusProjection.From(state).ToJson();
        }

        internal static void ValidateForSmokeTest()
        {
            if (!Serialize(null).Contains("\"connected\":false") ||
                !Serialize(null).Contains("\"phase\":\"\""))
                throw new InvalidOperationException("Disconnected gameflow status contract changed.");
            if (!Serialize(new LeagueDashboardPhaseState { Connected = true, Phase = "ChampSelect" })
                    .Contains("\"phase\":\"ChampSelect\"") ||
                !Serialize(new LeagueDashboardPhaseState { Connected = false, Phase = "ChampSelect" })
                    .Contains("\"phase\":\"\""))
                throw new InvalidOperationException("Gameflow status retained a disconnected phase.");
            var runningDisconnected = Serialize(new LeagueDashboardPhaseState
            {
                Connected = false, ClientProcessDetected = true, GameProcessDetected = false
            });
            if (!runningDisconnected.Contains("\"observed\":true") ||
                !runningDisconnected.Contains("\"clientProcess\":true") ||
                !Serialize(null).Contains("\"observed\":false"))
                throw new InvalidOperationException("Gameflow must distinguish initial detection, idle and a running disconnected client.");
            var launch = new LeagueDashboardPhaseState { Connected = true, Phase = "GameStart", LaunchStatus = LeagueGameLaunchStatus.Unobservable };
            if (!Serialize(launch).Contains("\"launchStatus\":\"Unobservable\"") ||
                !Serialize(launch).Contains("\"launchDelayed\":false"))
                throw new InvalidOperationException("Unknown launch evidence was projected as a delay.");
            launch.LaunchStatus = LeagueGameLaunchStatus.ProcessPresent;
            if (!Serialize(launch).Contains("\"launchStatus\":\"ProcessPresent\""))
                throw new InvalidOperationException("Verified process presence was not delivered to Glass.");
            launch.Phase = "Lobby";
            if (!Serialize(launch).Contains("\"launchStatus\":\"None\""))
                throw new InvalidOperationException("Stale launch status crossed into the lobby.");
            var canPublish = false;
            string latest = null;
            var retained = new UnifiedWorkspaceGameflowAdapter(() => canPublish, json => latest = json);
            retained.Update(new LeagueDashboardPhaseState { Connected = true, Phase = "Lobby" });
            if (latest != null) throw new InvalidOperationException("Hidden workspace published gameflow.");
            retained.Update(new LeagueDashboardPhaseState { Connected = true, Phase = "ChampSelect" });
            canPublish = true;
            retained.Sync();
            if (latest == null || !latest.Contains("ChampSelect") || latest.Contains("Lobby"))
                throw new InvalidOperationException("Reopened workspace did not publish the latest gameflow.");
            var posted = 0;
            var hidden = new UnifiedWorkspaceGameflowAdapter(() => false,
                delegate { throw new InvalidOperationException("Hidden gameflow status published."); });
            var visible = new UnifiedWorkspaceGameflowAdapter(() => true,
                delegate(string json)
                {
                    if (!json.Contains("\"type\":\"status\"") &&
                        !json.Contains("\"type\":\"mayhem-failed\""))
                        throw new InvalidOperationException("Gameflow status message type changed.");
                    posted++;
                });
            hidden.Sync();
            visible.Sync();
            hidden.PostPageStatus("mayhem-failed", "ready");
            visible.PostPageStatus("mayhem-failed", "ready");
            if (posted != 2) throw new InvalidOperationException("Gameflow adapter instance isolation failed.");

            var count = 0;
            var fail = false;
            var open = true;
            var adapter = new UnifiedWorkspaceGameflowAdapter(() => open, json =>
            {
                if (fail) throw new InvalidOperationException("Fixture bridge unavailable.");
                count++;
            });
            var state = new LeagueDashboardPhaseState { Connected = true, Phase = "Lobby" };
            adapter.Update(state);
            for (var i = 0; i < 1000; i++)
            {
                state.UpdatedAtUtc = DateTime.UtcNow.AddSeconds(i);
                state.IsRankedQueue = i % 2 == 0;
                adapter.Update(state);
            }
            if (count != 1) throw new InvalidOperationException("Unchanged gameflow heartbeats were serialized.");
            state.Phase = "ChampSelect";
            adapter.Update(state);
            state.GameProcessDetected = true;
            adapter.Update(state);
            state.ClientProcessDetected = true;
            adapter.Update(state);
            state.Connected = false;
            adapter.Update(state);
            state.Phase = "ignored-disconnected-phase";
            adapter.Update(state);
            if (count != 5) throw new InvalidOperationException("Gameflow projection lost a display transition.");
            open = false;
            adapter.Update(state);
            open = true;
            adapter.Update(state);
            adapter.Sync();
            if (count != 7) throw new InvalidOperationException("Gameflow visibility or explicit hydration lost state.");
            fail = true;
            adapter.Sync();
            fail = false;
            adapter.Update(state);
            if (count != 8) throw new InvalidOperationException("Failed gameflow delivery suppressed retry.");
            adapter.Update(null);
            if (count != 9) throw new InvalidOperationException("Gameflow initial observation transition was lost.");
        }
    }
}
