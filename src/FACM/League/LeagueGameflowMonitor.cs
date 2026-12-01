using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using FACM.Performance;
using FACM.Services;

namespace FACM.League
{
    internal static class LeagueGameflowEventDispatcher
    {
        internal static int DispatchSafely(
            Action<LeagueDashboardPhaseState> handler,
            LeagueDashboardPhaseState state,
            string scope,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (handler == null) return 0;

            var failures = 0;
            foreach (var entry in handler.GetInvocationList())
            {
                if (cancellationToken.IsCancellationRequested) break;
                var subscriber = entry as Action<LeagueDashboardPhaseState>;
                if (subscriber == null) continue;
                try
                {
                    // Every subscriber gets its own snapshot. A UI or automation consumer that
                    // mutates its argument cannot corrupt the canonical state or another consumer.
                    subscriber(Clone(state));
                }
                catch (Exception exception)
                {
                    failures++;
                    AppLog.Info(
                        "League Gameflow subscriber failed; scope=" + (scope ?? "unknown") +
                        "; handler=" + Describe(subscriber) +
                        "; error=" + exception.GetType().Name + ": " + exception.Message);
                }
            }
            return failures;
        }

        internal static LeagueDashboardPhaseState Clone(LeagueDashboardPhaseState state)
        {
            return state == null ? null : new LeagueDashboardPhaseState
            {
                Connected = state.Connected,
                ClientProcessDetected = state.ClientProcessDetected,
                GameProcessDetected = state.GameProcessDetected,
                GameProcessObserved = state.GameProcessObserved,
                LaunchStatus = state.LaunchStatus,
                Phase = state.Phase,
                IsRankedQueue = state.IsRankedQueue,
                Activity = state.Activity,
                BudgetName = state.BudgetName,
                UpdatedAtUtc = state.UpdatedAtUtc
            };
        }

        private static string Describe(Delegate subscriber)
        {
            if (subscriber == null || subscriber.Method == null) return "unknown";
            var type = subscriber.Method.DeclaringType;
            return (type == null ? "unknown" : type.Name) + "." + subscriber.Method.Name;
        }
    }

    internal sealed class LeagueGameflowMonitor : IDisposable
    {
        private readonly object _sync = new object();
        private readonly Func<CancellationToken, Task<LeagueDashboardPhaseState>> _refresh;
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private readonly CancellationToken _token;
        private readonly LeagueQueueHistoryObserver _queueHistory;
        private readonly LeagueGameLaunchObservation _launch = new LeagueGameLaunchObservation();
        private LeagueDashboardPhaseState _current;
        private Task _worker;
        private Task _retirement;
        private bool _disposed;

        public LeagueGameflowMonitor(ILeagueClientApi client, PerformanceBudgetProvider budgets)
            : this(new LeagueDashboardPhaseService(client, budgets, true).RefreshAsync)
        {
            if (client is ILeagueClientAssetSessionSource)
                _queueHistory = new LeagueQueueHistoryObserver(client, null);
        }

        private LeagueGameflowMonitor(Func<CancellationToken, Task<LeagueDashboardPhaseState>> refresh)
        {
            _refresh = refresh ?? throw new ArgumentNullException(nameof(refresh));
            _token = _lifetime.Token;
        }

        public event Action<LeagueDashboardPhaseState> StateChanged;

        public LeagueDashboardPhaseState Current
        {
            get
            {
                lock (_sync) return LeagueGameflowEventDispatcher.Clone(_current);
            }
        }

        public void Start()
        {
            lock (_sync)
            {
                if (_worker != null || _disposed) return;
                // Publish worker ownership before Dispose can retire its token.
                _worker = Task.Run(RunAsync);
            }
        }

        private async Task RunAsync()
        {
            var clock = Stopwatch.StartNew();
            while (!_token.IsCancellationRequested)
            {
                LeagueDashboardPhaseState next = null;
                LeagueClientSession queueOwner = null;
                try
                {
                    try { queueOwner = _queueHistory?.Owner; }
                    catch (Exception error) { AppLog.Info("Queue history owner unavailable: " + error.GetType().Name); }
                    next = await _refresh(_token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    if (_token.IsCancellationRequested) return;
                }
                catch (Exception exception)
                {
                    AppLog.Info("League Gameflow monitor refresh skipped: " + exception.Message);
                }

                if (_token.IsCancellationRequested) return;
                var launchOwner = queueOwner;
                if (next != null && next.Connected && string.Equals(next.Phase, "GameStart", StringComparison.OrdinalIgnoreCase) &&
                    launchOwner != null)
                {
                    try
                    {
                        if (!LeagueMatchmakingAutomationController.SameOwner(launchOwner, _queueHistory.Owner))
                            launchOwner = null;
                    }
                    catch (Exception error)
                    {
                        launchOwner = null;
                        AppLog.Info("Game launch owner unavailable: " + error.GetType().Name);
                    }
                }
                var launchStatus = _launch.Observe(next, launchOwner, clock.Elapsed);
                if (next != null)
                {
                    next.LaunchStatus = launchStatus;
                    bool changed;
                    lock (_sync)
                    {
                        if (_disposed) return;
                        changed = _current == null || _current.Connected != next.Connected ||
                            _current.Activity != next.Activity ||
                            !string.Equals(_current.Phase, next.Phase, StringComparison.OrdinalIgnoreCase) ||
                            _current.ClientProcessDetected != next.ClientProcessDetected ||
                            _current.GameProcessDetected != next.GameProcessDetected ||
                            _current.GameProcessObserved != next.GameProcessObserved ||
                            _current.LaunchStatus != next.LaunchStatus;
                        _current = LeagueGameflowEventDispatcher.Clone(next);
                    }
                    if (changed)
                        AppLog.Info("Gameflow health; connected=" + next.Connected +
                            "; phase=" + next.Phase + "; activity=" + next.Activity + "; clientProcess=" + next.ClientProcessDetected +
                            "; gameProcess=" + (next.GameProcessObserved.HasValue ? next.GameProcessObserved.Value.ToString() : "unknown") +
                            "; launch=" + next.LaunchStatus);
                    if (_token.IsCancellationRequested) return;
                    LeagueGameflowEventDispatcher.DispatchSafely(StateChanged, next, "monitor", _token);
                    if (_queueHistory != null && !_token.IsCancellationRequested)
                    {
                        try { await _queueHistory.ObserveAsync(next, queueOwner, _token).ConfigureAwait(false); }
                        catch (OperationCanceledException) when (_token.IsCancellationRequested) { return; }
                        catch (Exception error) { AppLog.Info("Queue history observation skipped: " + error.GetType().Name); }
                    }
                }
                else if (_queueHistory != null)
                {
                    try { _queueHistory.Observe(null, null, null); }
                    catch (Exception error) { AppLog.Info("Queue history retirement skipped: " + error.GetType().Name); }
                }

                try
                {
                    await Task.Delay(ResolveDelay(next), _token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        internal static TimeSpan ResolveDelay(LeagueDashboardPhaseState state)
        {
            // A disconnected/not-yet-running client is exactly where a long sleep is most
            // noticeable: startup and reconnect automation cannot react until this monitor
            // observes the new session. Match the established lightweight recovery cadence.
            if (state == null || !state.Connected) return TimeSpan.FromSeconds(3);
            if (string.Equals(state.Phase, "Reconnect", StringComparison.OrdinalIgnoreCase))
                return TimeSpan.FromSeconds(3);
            switch (state.Activity)
            {
                case LeagueActivityLevel.ChampSelect: return TimeSpan.FromSeconds(2);
                case LeagueActivityLevel.Queueing: return TimeSpan.FromSeconds(3);
                case LeagueActivityLevel.InGame: return TimeSpan.FromSeconds(10);
                default: return TimeSpan.FromSeconds(5);
            }
        }

        public void Dispose()
        {
            Task worker;
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                _current = null;
                StateChanged = null;
                worker = _worker;
            }
            // Do not block the UI or a reentrant subscriber waiting for the worker.
            // Keep the source alive until both cancellation and all token consumers settle.
            try { _lifetime.Cancel(); }
            catch (AggregateException error)
            { AppLog.Info("League Gameflow cancellation callback failed: " + error.GetType().Name); }
            finally
            {
                _retirement = (worker ?? Task.CompletedTask).ContinueWith(task =>
                {
                    try
                    {
                        if (task.IsFaulted)
                            AppLog.Info("League Gameflow worker ended unexpectedly: " + task.Exception.GetType().Name);
                    }
                    finally { _lifetime.Dispose(); }
                }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
        }

        internal static async Task ValidateLifetimeForSmokeTestAsync()
        {
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var late = new TaskCompletionSource<LeagueDashboardPhaseState>(TaskCreationOptions.RunContinuationsAsynchronously);
            var calls = 0;
            var publications = 0;
            CancellationToken observed = default(CancellationToken);
            var monitor = new LeagueGameflowMonitor(token =>
            {
                observed = token;
                Interlocked.Increment(ref calls);
                started.TrySetResult(true);
                return late.Task; // Simulate a transport completing after cancellation.
            });
            monitor.StateChanged += delegate { Interlocked.Increment(ref publications); };
            try
            {
                monitor.Start();
                monitor.Start();
                await RequireCompletion(started.Task).ConfigureAwait(false);
                monitor.Dispose();
                monitor.Dispose();
                monitor.Start();
                if (!observed.IsCancellationRequested || monitor._retirement == null || monitor._retirement.IsCompleted)
                    throw new InvalidOperationException("Gameflow disposed the source before its worker settled.");
                // In-flight consumers may still register cancellation callbacks.
                using (observed.Register(delegate { })) { }
                late.TrySetResult(new LeagueDashboardPhaseState { Connected = true, Phase = "Lobby" });
                await RequireCompletion(monitor._retirement).ConfigureAwait(false);
                if (calls != 1 || publications != 0 || monitor.Current != null)
                    throw new InvalidOperationException("Disposed Gameflow monitor accepted a late observation.");
            }
            finally
            {
                late.TrySetResult(null);
                monitor.Dispose();
            }

            var neverStarted = new LeagueGameflowMonitor(token =>
                { throw new InvalidOperationException("Disposed monitor started."); });
            neverStarted.Dispose();
            neverStarted.Start();
            await RequireCompletion(neverStarted._retirement).ConfigureAwait(false);
            if (neverStarted._worker != null) throw new InvalidOperationException("Disposed monitor worker was created.");

            var published = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var reentrant = new LeagueGameflowMonitor(token => Task.FromResult(
                new LeagueDashboardPhaseState { Connected = true, Phase = "Lobby" }));
            var lateSubscriber = 0;
            reentrant.StateChanged += delegate
            {
                reentrant.Dispose();
                published.TrySetResult(true);
            };
            reentrant.StateChanged += delegate { Interlocked.Increment(ref lateSubscriber); };
            try
            {
                reentrant.Start();
                await RequireCompletion(published.Task).ConfigureAwait(false);
                await RequireCompletion(reentrant._retirement).ConfigureAwait(false);
                if (lateSubscriber != 0)
                    throw new InvalidOperationException("Gameflow continued dispatch after reentrant disposal.");
            }
            finally { reentrant.Dispose(); }
        }

        private static async Task RequireCompletion(Task task)
        {
            if (task == null || await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(5))).ConfigureAwait(false) != task)
                throw new InvalidOperationException("Gameflow lifetime fixture did not settle.");
            await task.ConfigureAwait(false);
        }
    }
}
