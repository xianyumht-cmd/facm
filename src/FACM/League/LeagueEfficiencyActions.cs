using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueProcessSnapshot
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public long StartedUtcTicks { get; set; }

        internal bool Matches(LeagueProcessSnapshot other)
        {
            return other != null && Id == other.Id && StartedUtcTicks > 0 && StartedUtcTicks == other.StartedUtcTicks &&
                string.Equals(Name, other.Name, StringComparison.OrdinalIgnoreCase);
        }

        internal static LeagueProcessSnapshot[] ValidateInventory(IReadOnlyList<LeagueProcessSnapshot> rows,
            IReadOnlyCollection<string> names)
        {
            if (rows == null || rows.Count > 64 || rows.Any(row => row == null || row.Id <= 0 ||
                row.StartedUtcTicks <= 0 || !names.Contains(row.Name, StringComparer.OrdinalIgnoreCase)) ||
                rows.Select(row => row.Id).Distinct().Count() != rows.Count)
                return null;
            return rows.ToArray();
        }
    }

    internal interface ILeagueDesktopPlatform
    {
        IReadOnlyList<LeagueProcessSnapshot> GetProcesses(IReadOnlyCollection<string> names);
        bool Kill(LeagueProcessSnapshot target);
    }

    internal sealed class WindowsLeagueDesktopPlatform : ILeagueDesktopPlatform
    {
        private static readonly Lazy<int> DesktopSession = new Lazy<int>(GetDesktopSession);

        private static int GetDesktopSession()
        {
            try
            {
                using (var current = Process.GetCurrentProcess()) return current.SessionId;
            }
            catch (InvalidOperationException) { return -1; }
            catch (System.ComponentModel.Win32Exception) { return -1; }
        }

        public IReadOnlyList<LeagueProcessSnapshot> GetProcesses(IReadOnlyCollection<string> names)
        {
            var session = DesktopSession.Value;
            if (session < 0) return null;
            Process[] processes;
            try { processes = Process.GetProcesses(); }
            catch (InvalidOperationException) { return null; }
            catch (System.ComponentModel.Win32Exception) { return null; }
            var result = new List<LeagueProcessSnapshot>();
            try
            {
                foreach (var process in processes)
                {
                    var name = process.ProcessName;
                    if (!names.Contains(name, StringComparer.OrdinalIgnoreCase) || process.SessionId != session ||
                        process.HasExited) continue;
                    result.Add(new LeagueProcessSnapshot { Id = process.Id, Name = name,
                        StartedUtcTicks = process.StartTime.ToUniversalTime().Ticks });
                }
            }
            catch (InvalidOperationException) { return null; }
            catch (System.ComponentModel.Win32Exception) { return null; }
            finally { foreach (var process in processes) process.Dispose(); }
            return result;
        }

        public bool Kill(LeagueProcessSnapshot target)
        {
            var session = DesktopSession.Value;
            if (session < 0) return false;
            try
            {
                using (var process = Process.GetProcessById(target.Id))
                {
                    // Keep the reopened process handle while checking identity and issuing the termination.
                    var handle = process.SafeHandle;
                    if (handle.IsInvalid || process.HasExited || process.SessionId != session || !target.Matches(new LeagueProcessSnapshot
                    {
                        Id = process.Id, Name = process.ProcessName, StartedUtcTicks = process.StartTime.ToUniversalTime().Ticks
                    })) return false;
                    process.Kill();
                    return true;
                }
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }
    }

    internal sealed class LeagueEfficiencyActionResult
    {
        public string Status { get; set; }
        public string Detail { get; set; }
        public int AffectedProcesses { get; set; }

        internal string LobbyMessage
        {
            get
            {
                switch (Status)
                {
                    case "success": return UiTextRuntime.Text(UiTextKeys.LeagueLobbyCloseConfirmed);
                    case "no-target": return UiTextRuntime.Text(UiTextKeys.LeagueLobbyCloseAbsent);
                    case "busy": return UiTextRuntime.Text(UiTextKeys.LeagueLobbyLifecycleBusy);
                    case "restarted": return UiTextRuntime.Text(UiTextKeys.LeagueLobbyCloseRestarted);
                    case "partial": return UiTextRuntime.Text(UiTextKeys.LeagueLobbyClosePartial);
                    case "still-running": return UiTextRuntime.Text(UiTextKeys.LeagueLobbyCloseStillRunning);
                    case "rejected": return UiTextRuntime.Text(UiTextKeys.LeagueLobbyCloseRejected);
                    case "changed": return UiTextRuntime.Text(UiTextKeys.LeagueLobbyCloseChanged);
                    case "unavailable": return UiTextRuntime.Text(UiTextKeys.LeagueLobbyCloseUnavailable);
                    default: return UiTextRuntime.Text(UiTextKeys.LeagueLobbyCloseUnconfirmed);
                }
            }
        }
    }

    internal sealed class LeagueEfficiencyActionService : IDisposable
    {
        private static readonly string[] GameProcessNames = { "League of Legends(TM)", "League of Legends" };
        private static readonly string[] LobbyProcessNames = { "LeagueClient", "LeagueClientUx", "LeagueClientUxRender" };
        private static readonly string[] ExitProcessNames = LobbyProcessNames.Concat(GameProcessNames).ToArray();
        private readonly ILeagueDesktopPlatform _platform;
        private readonly ILeagueLobbyQuitApi _quit;
        private readonly Func<LeagueClientSession> _session;
        private readonly Func<CancellationToken, Task> _waitForObservation;
        private readonly SemaphoreSlim _lobbyLifecycleGate;
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private readonly CancellationToken _token;
        private int _disposed;

        internal LeagueEfficiencyActionService(ILeagueDesktopPlatform platform, ILeagueLobbyQuitApi quit = null,
            Func<LeagueClientSession> session = null, Func<CancellationToken, Task> waitForObservation = null,
            SemaphoreSlim lobbyLifecycleGate = null)
        {
            _platform = platform ?? throw new ArgumentNullException(nameof(platform));
            _quit = quit;
            _session = session;
            _waitForObservation = waitForObservation ?? (token => Task.Delay(200, token));
            _lobbyLifecycleGate = lobbyLifecycleGate ?? new SemaphoreSlim(1, 1);
            _token = _lifetime.Token;
        }

        public Task<LeagueEfficiencyActionResult> ExitGameAsync()
        {
            if (_token.IsCancellationRequested) return Task.FromResult(Result("unavailable", "game-exit"));
            var targets = ReadProcesses(GameProcessNames);
            if (targets == null) return Task.FromResult(Result("unavailable", "game-exit"));
            if (targets.Length == 0) return Task.FromResult(Result("no-target", "game-not-running"));
            var affected = targets.Count(target => !_token.IsCancellationRequested && _platform.Kill(target));
            return Task.FromResult(Result(affected > 0 ? "success" : "failed", "game-exit", affected));
        }

        public async Task<LeagueEfficiencyActionResult> CloseLobbyAsync()
        {
            if (_token.IsCancellationRequested) return Result("unavailable", "lobby-exit");
            if (!_lobbyLifecycleGate.Wait(0)) return Result("busy", "lobby-exit");
            try
            {
                var result = await Task.Run(CloseLobbyCoreAsync, _token).ConfigureAwait(false);
                AppLog.Info("League lobby close: " + result.Status + "/" + result.Detail +
                    "; observed exits=" + result.AffectedProcesses);
                return result;
            }
            catch (OperationCanceledException) when (_token.IsCancellationRequested)
            {
                return Result("unavailable", "lobby-exit");
            }
            finally { _lobbyLifecycleGate.Release(); }
        }

        private async Task<LeagueEfficiencyActionResult> CloseLobbyCoreAsync()
        {
            var targets = ReadProcesses(LobbyProcessNames);
            if (targets == null) return Result("unavailable", "lobby-scan");
            if (targets.Length == 0) return Result("no-target", "lobby-not-running");

            var owner = _session?.Invoke();
            var acceptedWithSurvivors = false;
            if (owner != null)
            {
                var current = ReadProcesses(ExitProcessNames);
                if (current == null || !targets.Any(process => process.Id == owner.ProcessId) ||
                    !SameProcesses(targets, current.Where(IsLobbyProcess).ToArray()))
                    return Result("changed", "lobby-scope");
                if (current.All(IsLobbyProcess))
                {
                    var response = await RequestQuitAsync(owner).ConfigureAwait(false);
                    var status = response?.StatusCode ?? 0;
                    if (status != 405 && status != 501)
                    {
                        if (status >= 400 && status < 500 && status != 408)
                            return Result("rejected", "lobby-quit");
                        var observed = await ObserveLobbyExitAsync(targets, "lobby-quit").ConfigureAwait(false);
                        acceptedWithSurvivors = response?.IsSuccessStatusCode == true &&
                            (observed.Status == "partial" || observed.Status == "still-running");
                        if (!acceptedWithSurvivors) return observed;
                    }
                }
            }

            var liveOwner = _session?.Invoke();
            if (liveOwner != null && !LeagueEncounterReplayService.SessionMatches(owner, liveOwner) ||
                owner != null && liveOwner == null && !acceptedWithSurvivors)
                return Result("changed", "lobby-scope");
            var remaining = ReadProcesses(LobbyProcessNames);
            if (remaining == null || remaining.Any(process => !targets.Any(process.Matches)) ||
                !acceptedWithSurvivors && !SameProcesses(targets, remaining))
                return Result("changed", "lobby-scope");

            foreach (var target in remaining.OrderBy(process =>
                string.Equals(process.Name, "LeagueClient", StringComparison.OrdinalIgnoreCase) ? 0 : 1))
            {
                _token.ThrowIfCancellationRequested();
                // The backend can relaunch while closing the original set. Never
                // proceed to another process once that scope changes or is unreadable.
                var live = ReadProcesses(LobbyProcessNames);
                if (live == null) return Result("unconfirmed", "lobby-process-scope-unavailable");
                if (live.Any(process => !targets.Any(process.Matches)))
                    return Result("restarted", "lobby-process-exit", targets.Count(original => !live.Any(original.Matches)));
                if (live.Any(target.Matches)) _platform.Kill(target);
            }
            return await ObserveLobbyExitAsync(targets, "lobby-process-exit").ConfigureAwait(false);
        }

        private async Task<LeagueClientWriteResponse> RequestQuitAsync(LeagueClientSession owner)
        {
            if (_quit == null) return null;
            using (var request = CancellationTokenSource.CreateLinkedTokenSource(_token))
            {
                request.CancelAfter(TimeSpan.FromSeconds(2));
                try { return await _quit.TryQuitLobbyAsync(owner, request.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!_token.IsCancellationRequested) { return null; }
            }
        }

        private async Task<LeagueEfficiencyActionResult> ObserveLobbyExitAsync(LeagueProcessSnapshot[] targets, string detail)
        {
            var empty = 0;
            var affected = 0;
            var observedRunning = false;
            for (var i = 0; i < 16; i++)
            {
                _token.ThrowIfCancellationRequested();
                var current = ReadProcesses(LobbyProcessNames);
                if (current == null)
                {
                    empty = 0;
                    affected = 0;
                    observedRunning = false;
                }
                else
                {
                    affected = targets.Count(target => !current.Any(target.Matches));
                    if (current.Any(process => !targets.Any(process.Matches)))
                        return Result("restarted", detail, affected);
                    empty = current.Length == 0 ? empty + 1 : 0;
                    observedRunning = current.Length > 0;
                    if (empty >= 3) return Result("success", detail, affected);
                }
                if (i < 15) await _waitForObservation(_token).ConfigureAwait(false);
            }
            if (!observedRunning) return Result("unconfirmed", detail);
            return Result(affected > 0 ? "partial" : "still-running", detail, affected);
        }

        private static bool IsLobbyProcess(LeagueProcessSnapshot process) =>
            LobbyProcessNames.Contains(process.Name, StringComparer.OrdinalIgnoreCase);

        private LeagueProcessSnapshot[] ReadProcesses(IReadOnlyCollection<string> names) =>
            LeagueProcessSnapshot.ValidateInventory(_platform.GetProcesses(names), names);

        private static bool SameProcesses(LeagueProcessSnapshot[] first, LeagueProcessSnapshot[] next)
        {
            return next != null && first.Length == next.Length && first.All(row => next.Any(row.Matches));
        }

        private static LeagueEfficiencyActionResult Result(string status, string detail, int affected = 0)
        {
            return new LeagueEfficiencyActionResult { Status = status, Detail = detail, AffectedProcesses = affected };
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            _lifetime.Cancel();
            _lifetime.Dispose();
        }
    }
}
