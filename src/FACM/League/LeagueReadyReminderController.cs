using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    // One bounded read per canonical observation, at most two per continuous ready episode.
    // This observer never accepts, declines, or starts matchmaking.
    internal sealed class LeagueReadyReminderController : IDisposable
    {
        internal const string ReadyPath = "/lol-matchmaking/v1/ready-check";
        private readonly object _sync = new object();
        private readonly ILeagueClientApi _read;
        private readonly Func<LeagueClientSession> _session;
        private readonly Func<LeagueClientSession> _cachedSession;
        private readonly Func<bool> _enabled;
        private readonly Func<LeagueDashboardPhaseState> _currentPhase;
        private readonly Action<Func<bool>> _publish;
        private readonly Func<long> _timestamp;
        private LeagueClientSession _owner;
        private bool _ready, _ownerKnown, _done, _busy, _disposed, _configuredEnabled;
        private long _generation;
        private long? _deferredGeneration;
        private int _attempts;
        private PendingDelivery _pending;

        private sealed class PendingDelivery
        {
            internal readonly long Generation, Started;
            internal PendingDelivery(long generation, long started) { Generation = generation; Started = started; }
        }

        internal LeagueReadyReminderController(ILeagueClientApi read, Func<LeagueClientSession> session,
            Func<LeagueClientSession> cachedSession, Func<bool> enabled,
            Func<LeagueDashboardPhaseState> currentPhase, Action<Func<bool>> publish,
            Func<long> timestamp = null)
        {
            _read = read ?? throw new ArgumentNullException(nameof(read));
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _cachedSession = cachedSession ?? throw new ArgumentNullException(nameof(cachedSession));
            _enabled = enabled ?? throw new ArgumentNullException(nameof(enabled));
            _configuredEnabled = _enabled();
            _currentPhase = currentPhase ?? throw new ArgumentNullException(nameof(currentPhase));
            _publish = publish ?? throw new ArgumentNullException(nameof(publish));
            _timestamp = timestamp ?? new Func<long>(Stopwatch.GetTimestamp);
        }

        private static bool IsReady(LeagueDashboardPhaseState state) =>
            state != null && state.Connected && !state.GameProcessDetected && state.Phase == "ReadyCheck";

        private static bool IsVerifiedReadyExit(LeagueDashboardPhaseState state)
        {
            if (state?.Connected != true) return false;
            switch (state.Phase)
            {
                case "None": case "Lobby": case "Matchmaking": case "ChampSelect":
                case "GameStart": case "InProgress": case "Reconnect":
                case "WaitingForStats": case "PreEndOfGame": case "EndOfGame":
                case "TerminatedInError":
                    return true;
                default:
                    return false;
            }
        }

        internal void RefreshSettings()
        {
            lock (_sync) SyncSettingsLocked();
        }

        private void SyncSettingsLocked()
        {
            if (_disposed) return;
            var enabled = _enabled();
            if (enabled == _configuredEnabled) return;
            _configuredEnabled = enabled;
            _generation++;
            if (!enabled) _ownerKnown = false;
        }

        internal async Task ObserveAsync(LeagueDashboardPhaseState state)
        {
            lock (_sync)
            {
                if (_disposed) return;
                SyncSettingsLocked();
                if (!IsReady(state))
                {
                    var current = _currentPhase();
                    // An older dispatch cannot reset deduplication for the currently observed ready check.
                    if (IsReady(current)) return;
                    if (_ready || _ownerKnown) _generation++;
                    _ready = _ownerKnown = false;
                    // An unavailable phase is not proof that the previous ready episode ended.
                    if (IsVerifiedReadyExit(state) && IsVerifiedReadyExit(current))
                    {
                        _owner = null;
                        _done = false;
                        _attempts = 0;
                    }
                    return;
                }
                _ready = true;
                if (!_configuredEnabled) return;
            }

            LeagueClientSession owner;
            try { owner = _session(); }
            catch (Exception) { owner = null; }
            long generation;
            lock (_sync)
            {
                if (_disposed || !_ready || !_enabled() || !IsReady(_currentPhase())) return;
                if (owner == null)
                {
                    if (_ownerKnown) { _generation++; _ownerKnown = false; }
                    return;
                }
                if (!LeagueMatchmakingAutomationController.SameOwner(_owner, owner))
                {
                    _generation++;
                    _owner = owner;
                    _done = false;
                    _attempts = 0;
                }
                _ownerKnown = true;
                if (_done || _attempts >= 2) return;
                if (_busy)
                {
                    if (_attempts == 0) _deferredGeneration = _generation;
                    return;
                }
                if (_pending != null && _pending.Generation == _generation && Fresh(_pending.Started)) return;
                _pending = null;
                _busy = true;
                _attempts++;
                generation = _generation;
            }

            try
            {
                // A slow read and a queued UI callback consume the same freshness budget.
                var started = _timestamp();
                int outcome;
                using (var deadline = new CancellationTokenSource(TimeSpan.FromMilliseconds(900)))
                {
                    var bytes = await _read.TryGetBytesAsync(ReadyPath, deadline.Token).ConfigureAwait(false);
                    if (deadline.IsCancellationRequested) return;
                    outcome = Parse(bytes);
                }
                var currentOwner = _session();
                var delivery = new PendingDelivery(generation, started);
                lock (_sync)
                {
                    if (!CurrentLocked(generation) ||
                        !LeagueMatchmakingAutomationController.SameOwner(owner, currentOwner) ||
                        !Fresh(started)) return;
                    if (outcome == 0) return;
                    if (outcome != 1) { _done = true; return; }
                    _pending = delivery;
                }
                _publish(() =>
                {
                    lock (_sync)
                    {
                        if (!ReferenceEquals(_pending, delivery) || !CurrentLocked(generation) || !Fresh(started)) return false;
                        // Cached ownership is nonblocking and never discovers a replacement on the UI thread.
                        try
                        {
                            if (!LeagueMatchmakingAutomationController.SameOwner(owner, _cachedSession())) return false;
                            // Only a valid delivery guard retires the reminder, not posting a callback
                            // that may never run. That guard can still cover this alert's other channels.
                            _done = true;
                            return true;
                        }
                        catch (Exception) { return false; }
                    }
                });
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { AppLog.Info("Ready reminder observation unavailable: " + error.GetType().Name); }
            finally
            {
                LeagueDashboardPhaseState deferred = null;
                lock (_sync)
                {
                    _busy = false;
                    if (_deferredGeneration == _generation && _generation != generation && _attempts == 0 &&
                        CurrentLocked(_generation))
                        deferred = _currentPhase();
                    _deferredGeneration = null;
                }
                // This confirmed replacement may emit no further phase event once the old read exits.
                if (deferred != null) await ObserveAsync(deferred).ConfigureAwait(false);
            }
        }

        private bool Fresh(long started)
        {
            var now = _timestamp();
            return now >= started && unchecked((ulong)now - (ulong)started) < (ulong)Stopwatch.Frequency;
        }

        private bool CurrentLocked(long generation) =>
            !_disposed && _ready && _ownerKnown && _generation == generation &&
            _configuredEnabled && _enabled() && IsReady(_currentPhase());

        // 0 unknown, 1 positively pending, 2 explicitly not actionable.
        internal static int Parse(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 64 * 1024) return 0;
            try
            {
                var row = new JavaScriptSerializer { MaxJsonLength = 64 * 1024, RecursionLimit = 16 }
                    .DeserializeObject(new UTF8Encoding(false, true).GetString(bytes)) as Dictionary<string, object>;
                if (row == null) return 0;
                object response, state, suppress;
                row.TryGetValue("playerResponse", out response);
                row.TryGetValue("state", out state);
                if (row.TryGetValue("suppressUx", out suppress))
                {
                    if (!(suppress is bool)) return 0;
                    if ((bool)suppress) return 2;
                }
                if (response as string == "Accepted" || response as string == "Declined") return 2;
                return state as string == "InProgress" && response as string == "None" ? 1 : 0;
            }
            catch (ArgumentException) { return 0; }
            catch (InvalidOperationException) { return 0; }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                _disposed = true;
                _generation++;
                _owner = null;
                _pending = null;
            }
        }

        private sealed class Fixture : ILeagueClientApi
        {
            internal int Reads;
            internal string Body = "{\"state\":\"InProgress\",\"playerResponse\":\"None\",\"suppressUx\":false}";
            internal TaskCompletionSource<byte[]> Pending;
            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                if (path != ReadyPath) throw new InvalidOperationException("Unexpected ready reminder path.");
                Reads++;
                return Pending?.Task ?? Task.FromResult(Encoding.UTF8.GetBytes(Body));
            }
        }

        internal static async Task ValidateForSmokeTestAsync()
        {
            var api = new Fixture();
            var owner = new LeagueClientSession("fixture", 1, 12345, "fixture", "https", "fixture", "HN1");
            var ready = new LeagueDashboardPhaseState { Connected = true, Phase = "ReadyCheck" };
            var lobby = new LeagueDashboardPhaseState { Connected = true, Phase = "Lobby" };
            var phase = lobby;
            bool enabled = false;
            int alerts = 0;
            long timestamp = 0;
            Func<bool> pendingUi = null;
            using (var observer = new LeagueReadyReminderController(api, () => owner, () => owner, () => enabled, () => phase,
                guard => { if (guard()) alerts++; pendingUi = guard; }, () => timestamp))
            {
                phase = ready;
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                if (api.Reads != 0) throw new InvalidOperationException("Disabled reminder read LCU.");
                enabled = true;
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                if (api.Reads != 1 || alerts != 1) throw new InvalidOperationException("Ready reminder did not deduplicate.");
                await observer.ObserveAsync(lobby).ConfigureAwait(false);
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                if (api.Reads != 1 || alerts != 1 || !pendingUi())
                    throw new InvalidOperationException("A stale lobby observation interrupted or repeated a current ready reminder.");
                phase = null;
                await observer.ObserveAsync(lobby).ConfigureAwait(false);
                phase = ready;
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                if (api.Reads != 1 || alerts != 1)
                    throw new InvalidOperationException("A stale verified exit rearmed a reminder while the canonical phase was unavailable.");
                enabled = false;
                observer.RefreshSettings();
                if (pendingUi()) throw new InvalidOperationException("Disabled reminder could publish late.");
                enabled = true;
                observer.RefreshSettings();
                if (pendingUi()) throw new InvalidOperationException("A rapid off/on revived an already queued reminder.");
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                if (api.Reads != 1 || alerts != 1) throw new InvalidOperationException("Toggle repeated the same reminder.");
                phase = null;
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                phase = ready;
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                if (api.Reads != 1 || alerts != 1) throw new InvalidOperationException("Unavailable phase repeated the same reminder.");
                phase = new LeagueDashboardPhaseState { Connected = true, Phase = "FutureFixturePhase" };
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                phase = ready;
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                if (api.Reads != 1 || alerts != 1)
                    throw new InvalidOperationException("An unrecognized phase rearmed an existing ready reminder.");

                phase = new LeagueDashboardPhaseState { Connected = true, Phase = "Matchmaking" };
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                phase = ready;
                api.Body = "{\"state\":\"InProgress\",\"playerResponse\":\"Accepted\"}";
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                if (api.Reads != 2 || alerts != 1) throw new InvalidOperationException("Answered ready check alerted.");

                phase = lobby;
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                phase = ready;
                api.Body = "{}";
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                if (api.Reads != 4 || alerts != 1) throw new InvalidOperationException("Unverified ready checks were not bounded.");

                phase = lobby;
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                phase = ready;
                api.Pending = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
                var late = observer.ObserveAsync(phase);
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                phase = lobby;
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                api.Pending.SetResult(Encoding.UTF8.GetBytes("{\"state\":\"InProgress\",\"playerResponse\":\"None\"}"));
                await late.ConfigureAwait(false);
                if (api.Reads != 5 || alerts != 1) throw new InvalidOperationException("Obsolete or overlapping ready reminder published.");
                api.Pending = null;
                phase = ready;
                api.Body = "{\"state\":\"InProgress\",\"playerResponse\":\"None\"}";
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                if (alerts != 2) throw new InvalidOperationException("New ready episode did not rearm.");
                var original = owner;
                owner = null;
                if (pendingUi()) throw new InvalidOperationException("Unavailable cached owner permitted late notification.");
                owner = new LeagueClientSession("fixture", 2, 12346, "fixture2", "https", "fixture", "HN1");
                if (pendingUi()) throw new InvalidOperationException("Replacement cached owner permitted late notification.");
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                if (alerts != 3) throw new InvalidOperationException("Confirmed replacement did not start its own episode.");
                owner = original;
                phase = lobby;
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                phase = ready;
                api.Pending = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
                var slow = observer.ObserveAsync(phase);
                timestamp = Stopwatch.Frequency * 3 / 4;
                api.Pending.SetResult(Encoding.UTF8.GetBytes(api.Body));
                await slow.ConfigureAwait(false);
                api.Pending = null;
                if (alerts != 4 || !pendingUi())
                    throw new InvalidOperationException("A fresh ready reminder was not eligible after a slow read.");
                timestamp = Stopwatch.Frequency;
                if (pendingUi())
                    throw new InvalidOperationException("Ready reminder renewed its freshness budget after the read.");

                phase = lobby;
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                phase = ready;
                await observer.ObserveAsync(phase).ConfigureAwait(false);
                if (alerts != 5 || !pendingUi())
                    throw new InvalidOperationException("Later ready episode did not get a new freshness budget.");
                observer.Dispose();
                if (pendingUi()) throw new InvalidOperationException("Disposed reminder allowed queued UI delivery.");
            }
            if (Parse(Encoding.UTF8.GetBytes("{\"state\":\"InProgress\",\"playerResponse\":\"None\",\"suppressUx\":true}")) != 2 ||
                Parse(Encoding.UTF8.GetBytes("{\"state\":\"InProgress\",\"playerResponse\":\"None\",\"suppressUx\":\"false\"}")) != 0 ||
                Parse(Encoding.UTF8.GetBytes("{\"state\":\"Invalid\",\"playerResponse\":\"None\"}")) != 0 ||
                Parse(Encoding.UTF8.GetBytes("{\"state\":\"InProgress\",\"playerResponse\":\"Declined\"}")) != 2)
                throw new InvalidOperationException("Ready reminder accepted invalid, suppressed or final response.");
            await ValidateDeferredDeliveryAsync(ready, owner).ConfigureAwait(false);
            await ValidateReplacementDuringReadAsync(ready, owner).ConfigureAwait(false);
        }

        private static async Task ValidateReplacementDuringReadAsync(LeagueDashboardPhaseState ready,
            LeagueClientSession owner)
        {
            var pending = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            var api = new Fixture { Pending = pending };
            var alerts = 0;
            using (var observer = new LeagueReadyReminderController(api, () => owner, () => owner, () => true,
                () => ready, guard => { if (guard()) alerts++; }, () => 0L))
            {
                var original = observer.ObserveAsync(ready);
                owner = new LeagueClientSession("fixture", 2, 12346, "fixture2", "https", "fixture", "HN1");
                await observer.ObserveAsync(ready).ConfigureAwait(false);
                if (api.Reads != 1 || alerts != 0)
                    throw new InvalidOperationException("Replacement reminder overlapped the old read.");
                api.Pending = null;
                pending.SetResult(Encoding.UTF8.GetBytes(api.Body));
                await original.ConfigureAwait(false);
                if (api.Reads != 2 || alerts != 1)
                    throw new InvalidOperationException("Confirmed replacement lost its reminder without another phase observation.");
            }
        }

        private static async Task ValidateDeferredDeliveryAsync(LeagueDashboardPhaseState ready, LeagueClientSession owner)
        {
            var api = new Fixture();
            var callbacks = new List<Func<bool>>();
            long tick = 0;
            using (var observer = new LeagueReadyReminderController(api, () => owner, () => owner, () => true,
                () => ready, callbacks.Add, () => tick))
            {
                await observer.ObserveAsync(ready).ConfigureAwait(false);
                await observer.ObserveAsync(ready).ConfigureAwait(false);
                if (api.Reads != 1 || callbacks.Count != 1)
                    throw new InvalidOperationException("A queued, fresh reminder must suppress parallel observations.");
                tick = Stopwatch.Frequency;
                await observer.ObserveAsync(ready).ConfigureAwait(false);
                if (api.Reads != 2 || callbacks.Count != 2 || callbacks[0]() || !callbacks[1]() || !callbacks[1]())
                    throw new InvalidOperationException("A stale undelivered callback must not block one fresh verified reminder.");
                tick += Stopwatch.Frequency;
                await observer.ObserveAsync(ready).ConfigureAwait(false);
                if (api.Reads != 2 || callbacks[1]())
                    throw new InvalidOperationException("Verified delivery must not reopen the read budget or extend its deadline.");
            }
        }
    }
}
