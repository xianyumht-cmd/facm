using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueClientUxRecovery
    {
        internal const string RestartPath = "/riotclient/kill-and-restart-ux";
        internal const string StopPath = "/riotclient/kill-ux";
        internal const string LaunchPath = "/riotclient/launch-ux";
        internal const int NotSubmitted = 0;
        private const string Backend = "LeagueClient";
        private const string Ux = "LeagueClientUx";
        private static readonly string[] Names = { Backend, Ux, "League of Legends", "League of Legends(TM)" };
        private readonly ILeagueDesktopPlatform _platform;
        private readonly Func<CancellationToken, Task> _wait;
        private readonly Func<LeagueProcessSnapshot, bool> _windowObserved;

        internal LeagueClientUxRecovery(ILeagueDesktopPlatform platform, Func<CancellationToken, Task> wait = null,
            Func<LeagueProcessSnapshot, bool> windowObserved = null)
        {
            _platform = platform;
            _wait = wait ?? (token => Task.Delay(450, token));
            _windowObserved = windowObserved;
        }

        internal async Task<LeagueGameRepairResult> RunAsync(LeagueClientSession session,
            Func<bool> current, Func<CancellationToken, Task<string>> readPhase,
            Func<string, CancellationToken, Task<int?>> send, CancellationToken beforeDispatch,
            CancellationToken operation, LeagueProcessSnapshot crashBackend = null)
        {
            beforeDispatch.ThrowIfCancellationRequested();
            var before = Observe();
            if (before?.GameActive == true) return Result("protected");
            if (session == null || before?.Backend == null ||
                (session.ProcessId != before.Backend.Id && session.ProcessId != before.Ux?.Id) || !current())
                return Result("unavailable");

            if (crashBackend != null && (!crashBackend.Matches(before.Backend) || before.Ux != null ||
                session.ProcessId != before.Backend.Id)) return Result("changed");
            var phase = (await readPhase(beforeDispatch).ConfigureAwait(false))?.Trim();
            if (phase == null) return Result("unavailable");
            if (!IsIdle(phase)) return Result("protected");
            beforeDispatch.ThrowIfCancellationRequested();
            var latest = Observe();
            if (latest?.GameActive == true) return Result("protected");
            if (!before.Backend.Matches(latest?.Backend) || !SameUx(before.Ux, latest?.Ux) || !current())
                return Result("changed");

            var launch = before.Ux == null;
            var staged = !launch && session.ProcessId == before.Backend.Id;
            beforeDispatch.ThrowIfCancellationRequested();
            var code = await send(launch ? LaunchPath : staged ? StopPath : RestartPath, operation).ConfigureAwait(false);
            if (code == NotSubmitted) return Result("changed");
            if (DefinitivelyRejected(code)) return Result("rejected", code);
            var transition = await WaitForTransitionAsync(before, staged, operation).ConfigureAwait(false);
            if (transition != "absent")
                return IsReplacement(transition)
                    ? Result(launch ? "started" : "restarted", code, transition == "window")
                    : Result(transition, code);

            // A timeout receipt warrants readback, not a new command.
            if (code == 408) return Result("incomplete", code);

            // Finish an explicit restart after its first command even if the view has closed.
            // The second command still requires fresh evidence from the original backend.
            try
            {
                if (!current() || !IsIdle(await readPhase(operation).ConfigureAwait(false))) return Result("incomplete", code);
                var stopped = Observe();
                if (!before.Backend.Matches(stopped?.Backend) || stopped.GameActive || !current())
                    return Result("incomplete", code);
                if (stopped.Ux == null)
                {
                    code = await send(LaunchPath, operation).ConfigureAwait(false);
                    if (code == NotSubmitted || DefinitivelyRejected(code)) return Result("incomplete", code);
                }
                var completed = await WaitForTransitionAsync(before, false, operation).ConfigureAwait(false);
                return IsReplacement(completed) ? Result("restarted", code, completed == "window") : Result("incomplete", code);
            }
            catch (Exception error) when (error is OperationCanceledException || error is HttpRequestException ||
                error is IOException || error is InvalidDataException || error is InvalidOperationException)
            { return Result("incomplete", code); }
        }

        private async Task<string> WaitForTransitionAsync(Snapshot before, bool observeAbsence, CancellationToken token)
        {
            LeagueProcessSnapshot replacement = null;
            var absent = false;
            var stable = false;
            var sawReplacement = false;
            for (var attempt = 0; attempt < 8; attempt++)
            {
                await _wait(token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                var after = Observe();
                if (after != null && (!before.Backend.Matches(after.Backend) || after.GameActive))
                    return "changed";
                var candidate = after?.Ux;
                var missing = after != null && candidate == null;
                if (observeAbsence && !sawReplacement && missing && absent) return "absent";
                absent = missing;
                if (candidate == null || candidate.StartedUtcTicks <= (before.Ux ?? before.Backend).StartedUtcTicks)
                {
                    replacement = null;
                    stable = false;
                    continue;
                }
                // Even an unstable replacement means the backend may already have
                // attempted a launch. Keep watching, but never issue a second launch.
                sawReplacement = true;
                stable = candidate.Matches(replacement);
                if (stable)
                {
                    if (_windowObserved == null) return "new";
                    if (_windowObserved(candidate)) return "window";
                    // A process often starts before its visible window. Reuse the existing
                    // readback budget; never launch again after detecting a stable replacement.
                }
                replacement = candidate;
            }
            return stable ? "new" : "unconfirmed";
        }

        internal sealed class CrashWatch
        {
            internal LeagueProcessSnapshot Backend, Ux;
            internal DateTime ArmedUtc;
        }

        internal CrashWatch ArmCrashWatch(LeagueClientSession session, DateTime now)
        {
            var snapshot = Observe();
            if (snapshot == null || snapshot.GameActive || snapshot.Backend == null || snapshot.Ux == null ||
                session == null || (session.ProcessId != snapshot.Backend.Id && session.ProcessId != snapshot.Ux.Id))
                return null;
            return new CrashWatch { Backend = snapshot.Backend, Ux = snapshot.Ux, ArmedUtc = now };
        }

        internal bool CanLaunchAfterCrash(LeagueProcessSnapshot expected)
        {
            var actual = Observe();
            return actual != null && !actual.GameActive && actual.Ux == null && expected?.Matches(actual.Backend) == true;
        }

        internal static bool IsMatchingCrash(LeagueClientIncident item, CrashWatch watch, DateTime now) =>
            item != null && watch?.Ux != null && item.Kind == "crash" && !item.Launcher &&
            string.Equals(item.App, "LeagueClientUx.exe", StringComparison.OrdinalIgnoreCase) &&
            item.FaultingProcessId == watch.Ux.Id && item.FaultingProcessStartedUtcTicks == watch.Ux.StartedUtcTicks &&
            item.ObservedUtc >= watch.ArmedUtc && item.ObservedUtc <= now && now - item.ObservedUtc <= TimeSpan.FromSeconds(20);

        internal async Task<string> WaitForWatchedCrashAsync(CrashWatch watch,
            Func<DateTime, CancellationToken, LeagueClientIncidentScan> scan, Func<DateTime> clock,
            Func<CancellationToken, Task> delay, CancellationToken token)
        {
            // The window is deliberately short and opt-in. Read the event log only
            // when the exact process that was present at arm time has disappeared.
            var missing = 0;
            for (var count = 0; count < 60; count++)
            {
                await delay(token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                var now = clock();
                var snapshot = Observe();
                if (now < watch.ArmedUtc || snapshot == null || snapshot.GameActive || !watch.Backend.Matches(snapshot.Backend))
                    return "changed";
                if (snapshot.Ux != null)
                {
                    if (missing > 0 || !watch.Ux.Matches(snapshot.Ux)) return "changed";
                    continue;
                }
                if (++missing > 8) return "watch-ended";
                if (scan(now, token)?.Incidents.Any(item => IsMatchingCrash(item, watch, now)) == true)
                    return "crash-observed";
            }
            return "watch-ended";
        }

        internal static bool IsIdlePhase(string phase) => IsIdle(phase);

        private static bool DefinitivelyRejected(int? code) => code >= 400 && code < 500 && code != 408;
        private static bool IsReplacement(string transition) => transition == "new" || transition == "window";
        private static bool IsIdle(string phase) => phase?.Trim() == "\"None\"" || phase?.Trim() == "\"Lobby\"";
        private static bool SameUx(LeagueProcessSnapshot before, LeagueProcessSnapshot after) =>
            before == null ? after == null : before.Matches(after);

        private Snapshot Observe()
        {
            var rows = LeagueProcessSnapshot.ValidateInventory(_platform.GetProcesses(Names), Names);
            if (rows == null) return null;
            var backend = rows.Where(row => string.Equals(row.Name, Backend, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            var ux = rows.Where(row => string.Equals(row.Name, Ux, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            var game = rows.Any(row =>
                !string.Equals(row.Name, Backend, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(row.Name, Ux, StringComparison.OrdinalIgnoreCase));
            if (game) return new Snapshot { GameActive = true };
            if (backend.Length > 1 || ux.Length > 1) return null;
            return new Snapshot { Backend = backend.FirstOrDefault(), Ux = ux.FirstOrDefault() };
        }

        private sealed class Snapshot
        {
            internal LeagueProcessSnapshot Backend, Ux;
            internal bool GameActive;
        }

        internal static LeagueGameRepairResult Result(string state, int? code = null, bool windowObserved = false)
        {
            var success = state == "started" || state == "restarted";
            string key;
            switch (state)
            {
                case "started": key = UiTextKeys.LeagueUxRecoveryStarted; break;
                case "restarted": key = UiTextKeys.LeagueUxRecoveryRestarted; break;
                case "protected": key = UiTextKeys.LeagueUxRecoveryProtected; break;
                case "changed": key = UiTextKeys.LeagueUxRecoveryChanged; break;
                case "rejected": key = UiTextKeys.LeagueUxRecoveryRejected; break;
                case "unconfirmed": key = UiTextKeys.LeagueUxRecoveryUnconfirmed; break;
                case "incomplete": key = UiTextKeys.LeagueUxRecoveryIncomplete; break;
                case "busy": key = UiTextKeys.LeagueUxRecoveryBusy; break;
                case "watch-ended": key = UiTextKeys.LeagueUxCrashWatchEnded; break;
                default: key = UiTextKeys.LeagueUxRecoveryUnavailable; break;
            }
            return new LeagueGameRepairResult
            {
                State = state, Success = success, Changed = success || state == "incomplete",
                Message = UiTextRuntime.Text(success && windowObserved ? UiTextKeys.LeagueUxRecoveryWindowObserved : key),
                Diagnostic = "ux-recovery=" + state + ";http=" + (code ?? 0) +
                    (success ? ";window=" + (windowObserved ? "observed" : "unconfirmed") : string.Empty)
            };
        }
    }
}
