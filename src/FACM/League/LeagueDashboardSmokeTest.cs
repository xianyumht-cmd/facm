using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FACM.AppHost.Modules;
using FACM.League;
using FACM.Performance;

namespace FACM
{
    internal static class LeagueDashboardSmokeTest
    {
        public static int Run()
        {
            try
            {
                Validate();
                Console.WriteLine("FACM League Dashboard smoke passed.");
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                return 4;
            }
        }

        internal static void Validate()
        {
            ValidateAsync().GetAwaiter().GetResult();
        }

        private static async Task ValidateAsync()
        {
            Require(LeagueGameflowActivityMapper.Map(null, false) == LeagueActivityLevel.None, "Disconnected mapping failed.");
            Require(LeagueGameflowActivityMapper.Map(null, false, true, false) == LeagueActivityLevel.Client, "Client-process fallback mapping failed.");
            Require(LeagueGameflowActivityMapper.Map(null, false, true, true) == LeagueActivityLevel.InGame, "Game-process fallback mapping failed.");
            Require(LeagueGameflowActivityMapper.Map("None", true) == LeagueActivityLevel.Client, "Connected idle mapping failed.");
            Require(LeagueGameflowActivityMapper.Map("Lobby", true) == LeagueActivityLevel.Client, "Lobby mapping failed.");
            Require(LeagueGameflowActivityMapper.Map("Matchmaking", true) == LeagueActivityLevel.Queueing, "Matchmaking mapping failed.");
            Require(LeagueGameflowActivityMapper.Map("ReadyCheck", true) == LeagueActivityLevel.Queueing, "ReadyCheck mapping failed.");
            Require(LeagueGameflowActivityMapper.Map("ChampSelect", true) == LeagueActivityLevel.ChampSelect, "ChampSelect mapping failed.");
#if GLASS_WORKBENCH_PREVIEW
            using (var html = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(
                "FACM.Presentation.Glass.GGman-Runtime-Companion.html"))
            {
                Require(html != null, "WebView2 Champion Select companion HTML is not embedded.");
                using (var reader = new System.IO.StreamReader(html))
                {
                    var markup = reader.ReadToEnd();
                    Require(markup.Contains("shell-ready") && markup.Contains("swap:") &&
                        markup.Contains("send('apply:'+id+':'+snapshot.buildRevision)") &&
                        markup.Contains("Number.isInteger(snapshot.buildRevision)") &&
                        !markup.Contains("send('confirm:yes')") &&
                        markup.Contains("quit:yes") && markup.Contains("augmentFilters"),
                        "WebView2 Champion Select companion command contract is incomplete.");
                }
            }
#endif
            var selection = new LeagueDashboardPhaseState { Connected = true, Activity = LeagueActivityLevel.ChampSelect };
            Require(LeagueHubModule.ShouldShowRuntimeCompanion(selection, false) &&
                    LeagueHubModule.ShouldShowRuntimeCompanion(selection, true),
                "Unified WebView2 workbench must not suppress the Champion Select Runtime Companion.");
            Require(!LeagueHubModule.ShouldShowRuntimeCompanion(
                    new LeagueDashboardPhaseState { Connected = true, Activity = LeagueActivityLevel.InGame }, true) &&
                    !LeagueHubModule.ShouldShowRuntimeCompanion(
                    new LeagueDashboardPhaseState { Connected = false, Activity = LeagueActivityLevel.ChampSelect }, true),
                "Runtime Companion must remain limited to an active Champion Select episode.");
            Require(LeagueGameflowActivityMapper.Map("InProgress", true) == LeagueActivityLevel.InGame, "InProgress mapping failed.");
            Require(LeagueGameflowActivityMapper.Map("WatchInProgress", true) == LeagueActivityLevel.InGame, "Watch mapping failed.");
            Require(LeagueGameflowActivityMapper.Map("Reconnect", true) == LeagueActivityLevel.InGame, "Reconnect mapping failed.");
            Require(LeagueGameflowActivityMapper.Map("GameStart", true) == LeagueActivityLevel.InGame, "GameStart mapping failed.");

            Require(
                LeagueGameflowMonitor.ResolveDelay(new LeagueDashboardPhaseState { Connected = true, Activity = LeagueActivityLevel.InGame }) >= TimeSpan.FromSeconds(8),
                "In-game Gameflow monitor became too aggressive.");
            Require(
                LeagueGameflowMonitor.ResolveDelay(new LeagueDashboardPhaseState { Connected = true, Activity = LeagueActivityLevel.ChampSelect }) <= TimeSpan.FromSeconds(3),
                "Champ-select Gameflow monitor became too slow.");
            Require(
                LeagueGameflowMonitor.ResolveDelay(null) == TimeSpan.FromSeconds(3),
                "Disconnected Gameflow recovery cadence regressed.");
            Require(
                LeagueGameflowMonitor.ResolveDelay(new LeagueDashboardPhaseState { Connected = false, Activity = LeagueActivityLevel.None }) == TimeSpan.FromSeconds(3),
                "Disconnected client Gameflow recovery cadence regressed.");
            Require(
                LeagueGameflowMonitor.ResolveDelay(new LeagueDashboardPhaseState { Connected = true, Activity = LeagueActivityLevel.Queueing }) == TimeSpan.FromSeconds(3),
                "Queueing Gameflow cadence contract regressed.");

            LeagueQueueHistoryObserver.ValidateForSmokeTest();
            ValidateGameflowSubscriberIsolation();
            await LeagueGameflowMonitor.ValidateLifetimeForSmokeTestAsync().ConfigureAwait(false);
            await ValidateCanceledPhaseReadAsync().ConfigureAwait(false);
            await ValidateRankedQueueCaptureAsync().ConfigureAwait(false);
            await ValidateGameProcessObservationAsync().ConfigureAwait(false);
            var disconnectedAt = DateTime.UtcNow;
            var transient = new LeagueDashboardPhaseState { Connected = false, ClientProcessDetected = true };
            Require(LeagueHubModule.CanRetainChampSelectEpisode(transient, disconnectedAt, disconnectedAt.AddSeconds(5)),
                "Short disconnect must preserve manual dismissal and episode ownership.");
            Require(!LeagueHubModule.CanRetainChampSelectEpisode(transient, disconnectedAt, disconnectedAt.AddSeconds(13)),
                "Disconnect grace must be bounded.");
            transient.GameProcessDetected = true;
            Require(!LeagueHubModule.CanRetainChampSelectEpisode(transient, disconnectedAt, disconnectedAt.AddSeconds(1)),
                "Game process must terminate the retained draft episode.");
            ValidateDesktopEntryGameflowPolicy();
            ValidateLeagueHubResponsiveLayout();
            LeagueChampSelectAssistantForm.ValidateForSmokeTest();
            LeagueRuntimeCompanionForm.ValidateForSmokeTest();
            LeagueDodgeProbeService.ValidateForSmokeTest();
            LeagueMatchmakingAutomationSmokeTest.Validate();
            LeagueMatchmakingStopSmokeTest.Validate();
            Require(LeagueGameflowMonitor.ResolveDelay(new LeagueDashboardPhaseState
                { Connected = true, Phase = "Reconnect", Activity = LeagueActivityLevel.InGame }) == TimeSpan.FromSeconds(3),
                "Reconnect must use the recovery cadence rather than the ordinary in-game cadence.");
            LeagueGameflowReconnectSmokeTest.Validate();
            LeagueRespawnTimerSmokeTest.Validate();
            LeagueAutoPickBanSmokeTest.Validate();

            var budgets = new PerformanceBudgetProvider();
            var api = new FakeLeagueClientApi();
            var phaseService = new LeagueDashboardPhaseService(api, budgets);
            var phase = await phaseService.RefreshAsync(CancellationToken.None).ConfigureAwait(false);
            Require(phase.Connected && phase.Phase == "ChampSelect", "Phase read failed.");
            Require(phase.ClientProcessDetected, "Connected phase should imply client presence.");
            Require(budgets.Current.Name == "champ-select", "Performance budget was not driven by Gameflow.");

            var details = new LeagueDashboardDetailsService(api, budgets);
            var snapshot = await details.LoadAsync(phase, CancellationToken.None).ConfigureAwait(false);
            Require(snapshot.ClientProcessDetected, "Dashboard details lost client-process presence state.");
            Require(snapshot.AccountName == "FACM测试#CN1", "Summoner name parsing failed.");
            Require(snapshot.SummonerLevel == 88, "Summoner level parsing failed.");
            Require(snapshot.PlatformId == "HN1", "Platform id parsing failed.");
            Require(snapshot.PlatformName == "测试区服", "Platform name parsing failed.");
            Require(api.MaxConcurrent <= budgets.Current.NetworkConcurrency, "Dashboard exceeded current network budget.");

            var fallback = new LeagueDashboardSnapshot();
            details.ApplyChatMe(fallback, Encoding.UTF8.GetBytes("{\"platformId\":\"TENCENT_TEST\"}"));
            Require(fallback.PlatformId == "TENCENT_TEST", "Chat platform fallback parsing failed.");

            budgets.UpdateLeagueActivity(LeagueActivityLevel.InGame);
            api.ResetConcurrency();
            var inGamePhase = new LeagueDashboardPhaseState
            {
                Connected = true,
                ClientProcessDetected = true,
                GameProcessDetected = true,
                Phase = "InProgress",
                Activity = LeagueActivityLevel.InGame,
                BudgetName = budgets.Current.Name
            };
            await details.LoadAsync(inGamePhase, CancellationToken.None).ConfigureAwait(false);
            Require(api.MaxConcurrent == 1, "In-game Dashboard details must be sequential.");

            var module = new LeagueDashboardModule(new LeagueClientModule(), new PerformanceModule());
            Require(Contains(module.Dependencies, LeagueClientModule.ModuleId), "Dashboard must depend on LeagueClient.");
            Require(Contains(module.Dependencies, PerformanceModule.ModuleId), "Dashboard must depend on Performance.");
            Require(LeagueDashboardUiBridge.HasTrayAccessForSmokeTest(), "Dashboard tray bridge lost the MainForm tray contract.");
        }

        private static async Task ValidateCanceledPhaseReadAsync()
        {
            foreach (var optionalSession in new[] { false, true })
            {
                var budgets = new PerformanceBudgetProvider();
                var api = new DeferredPhaseClient(optionalSession);
                var processProbes = 0;
                var service = new LeagueDashboardPhaseService(api, budgets, optionalSession, names =>
                {
                    processProbes++;
                    return false;
                });
                using (var source = new CancellationTokenSource())
                {
                    var refresh = service.RefreshAsync(source.Token);
                    source.Cancel();
                    api.Late.TrySetResult(Encoding.UTF8.GetBytes(optionalSession ?
                        "{\"gameData\":{\"queue\":{\"id\":420}}}" : "\"ChampSelect\""));
                    try
                    {
                        await refresh.ConfigureAwait(false);
                        throw new InvalidOperationException("Canceled Gameflow read published state.");
                    }
                    catch (OperationCanceledException) { }
                    Require(processProbes == 0 && budgets.Current.Name == "desktop",
                        "Canceled Gameflow read changed process or performance observation.");
                }
                if (optionalSession)
                {
                    var recovered = await service.RefreshAsync(CancellationToken.None).ConfigureAwait(false);
                    Require(api.SessionReads == 2 && recovered.IsRankedQueue == false,
                        "Canceled queue evidence consumed the next eligible observation.");
                }
            }
        }

        private sealed class DeferredPhaseClient : ILeagueClientApi
        {
            private readonly bool _optionalSession;
            internal int SessionReads;
            internal readonly TaskCompletionSource<byte[]> Late =
                new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);

            internal DeferredPhaseClient(bool optionalSession) { _optionalSession = optionalSession; }

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken cancellationToken)
            {
                if (_optionalSession && path == LeagueDashboardPhaseService.PhasePath)
                    return Task.FromResult(Encoding.UTF8.GetBytes("\"ChampSelect\""));
                if (_optionalSession && path == LeagueDashboardPhaseService.SessionPath &&
                    Interlocked.Increment(ref SessionReads) > 1)
                    return Task.FromResult(Encoding.UTF8.GetBytes("{\"gameData\":{\"queue\":{\"id\":450}}}"));
                return Late.Task;
            }
        }

        private static async Task ValidateGameProcessObservationAsync()
        {
            Require(LeagueDashboardPhaseService.ClassifyDesktopPresence(new int?[] { 4, 7 }, 3, x => x) == false &&
                LeagueDashboardPhaseService.ClassifyDesktopPresence(new int?[] { 4, null }, 3, x => x) == null &&
                LeagueDashboardPhaseService.ClassifyDesktopPresence(new int?[] { 4, null, 3 }, 3, x => x) == true &&
                LeagueDashboardPhaseService.ClassifyDesktopPresence(new int?[] { 3 }, null, x => x) == null,
                "Another Windows session must not hide a missing game, and unreadable process scope must remain unknown.");

            var api = new FakeLeagueClientApi { PhaseName = "InProgress" };
            bool? game = true;
            var gameProbes = 0;
            var clientProbes = 0;
            var service = new LeagueDashboardPhaseService(api, new PerformanceBudgetProvider(), false, names =>
            {
                if (names.Length == 1 && names[0] == "League of Legends")
                {
                    gameProbes++;
                    return game;
                }
                clientProbes++;
                return true;
            });
            var state = await service.RefreshAsync(CancellationToken.None).ConfigureAwait(false);
            Require(state.Connected && state.GameProcessDetected && state.GameProcessObserved == true &&
                state.Activity == LeagueActivityLevel.InGame && clientProbes == 0 && gameProbes == 1,
                "Connected Gameflow must independently observe the game executable without re-probing client presence.");
            game = false;
            state = await service.RefreshAsync(CancellationToken.None).ConfigureAwait(false);
            Require(!state.GameProcessDetected && state.GameProcessObserved == false && state.Activity == LeagueActivityLevel.InGame,
                "Missing executable must not override an authoritative connected in-game phase.");
            game = null;
            state = await service.RefreshAsync(CancellationToken.None).ConfigureAwait(false);
            Require(!state.GameProcessDetected && !state.GameProcessObserved.HasValue &&
                !LeagueGameflowEventDispatcher.Clone(state).GameProcessObserved.HasValue,
                "Unavailable process evidence must remain unknown across dispatch.");
            game = true;
            api.PhaseName = null;
            state = await service.RefreshAsync(CancellationToken.None).ConfigureAwait(false);
            Require(!state.Connected && state.ClientProcessDetected && state.GameProcessDetected &&
                state.Activity == LeagueActivityLevel.InGame && clientProbes == 1 && gameProbes == 4 &&
                api.QueueSessionReads == 0, "Disconnected process fallback or network budget changed.");
        }

        private static async Task ValidateRankedQueueCaptureAsync()
        {
            Func<string, byte[]> bytes = value => Encoding.UTF8.GetBytes(value);
            Require(LeagueDashboardPhaseService.ParseRankedQueue(bytes(
                    "{\"gameData\":{\"queue\":{\"id\":420,\"type\":\"RANKED_SOLO_5x5\"}}}")) == true &&
                    LeagueDashboardPhaseService.ParseRankedQueue(bytes(
                    "{\"gameData\":{\"queue\":{\"id\":440,\"type\":\"RANKED_FLEX_SR\"}}}")) == true &&
                    LeagueDashboardPhaseService.ParseRankedQueue(bytes(
                    "{\"gameData\":{\"queue\":{\"type\":\"RANKED_FLEX_SR\"}}}")) == true &&
                    LeagueDashboardPhaseService.ParseRankedQueue(bytes(
                    "{\"gameData\":{\"queue\":{\"id\":450,\"type\":\"ARAM\"}}}")) == false &&
                    LeagueDashboardPhaseService.ParseRankedQueue(bytes(
                    "{\"gameData\":{\"queue\":{\"id\":450,\"type\":\"RANKED_SOLO_5x5\"}}}")) == false &&
                    LeagueDashboardPhaseService.ParseRankedQueue(bytes(
                    "{\"gameData\":{\"queue\":{}}}")) == null &&
                    LeagueDashboardPhaseService.ParseRankedQueue(bytes("{")) == null,
                "Ranked queue parsing must accept 420/440, refuse conflicting/nonranked evidence and preserve unknown.");

            var api = new FakeLeagueClientApi
            {
                PhaseName = "ChampSelect",
                QueueSessionBytes = bytes("{\"gameData\":{\"queue\":{\"id\":440,\"type\":\"RANKED_FLEX_SR\"}}}")
            };
            var service = new LeagueDashboardPhaseService(api, new PerformanceBudgetProvider(), true);
            var first = await service.RefreshAsync(CancellationToken.None).ConfigureAwait(false);
            Require(first.IsRankedQueue == true && api.QueueSessionReads == 1,
                "The first select snapshot must capture queue evidence once.");
            api.PhaseName = "InProgress";
            var game = await service.RefreshAsync(CancellationToken.None).ConfigureAwait(false);
            api.PhaseName = "EndOfGame";
            var ended = await service.RefreshAsync(CancellationToken.None).ConfigureAwait(false);
            Require(game.IsRankedQueue == true && ended.IsRankedQueue == true && api.QueueSessionReads == 1,
                "Phase transitions must reuse the queue without additional session reads.");
            api.PhaseName = "Lobby";
            Require(!(await service.RefreshAsync(CancellationToken.None).ConfigureAwait(false)).IsRankedQueue.HasValue,
                "Lobby entry must clear the previous game's queue.");
            api.QueueSessionBytes = bytes("{\"gameData\":{\"queue\":{\"id\":450}}}");
            api.PhaseName = "ChampSelect";
            var next = await service.RefreshAsync(CancellationToken.None).ConfigureAwait(false);
            Require(next.IsRankedQueue == false && api.QueueSessionReads == 2,
                "A new game must not reuse the last ranked game's queue.");
        }

        private static void ValidateGameflowSubscriberIsolation()
        {
            var source = new LeagueDashboardPhaseState
            {
                Connected = true,
                ClientProcessDetected = true,
                Phase = "Lobby",
                Activity = LeagueActivityLevel.Client,
                BudgetName = "desktop",
                UpdatedAtUtc = DateTime.UtcNow
            };
            var delivered = 0;
            string observedPhase = null;
            Action<LeagueDashboardPhaseState> handlers = null;
            handlers += state =>
            {
                state.Phase = "mutated-by-faulty-subscriber";
                throw new InvalidOperationException("expected subscriber fault");
            };
            handlers += state =>
            {
                delivered++;
                observedPhase = state == null ? null : state.Phase;
            };

            var failures = LeagueGameflowEventDispatcher.DispatchSafely(handlers, source, "smoke");
            Require(failures == 1, "Gameflow dispatch did not isolate exactly one faulty subscriber.");
            Require(delivered == 1, "A faulty Gameflow subscriber starved a later subscriber.");
            Require(string.Equals(observedPhase, "Lobby", StringComparison.Ordinal),
                "Gameflow subscribers no longer receive isolated state snapshots.");
            Require(string.Equals(source.Phase, "Lobby", StringComparison.Ordinal),
                "A Gameflow subscriber mutated the canonical state snapshot.");
            Require(LeagueGameflowEventDispatcher.DispatchSafely(null, source, "smoke-null") == 0,
                "Gameflow dispatch should tolerate an empty subscriber list.");
        }

        private static void ValidateLeagueHubResponsiveLayout()
        {
            Require(LeagueHubForm.ResolveSidebarWidthForSmokeTest(900) <
                    LeagueHubForm.ResolveSidebarWidthForSmokeTest(1120),
                "LOL Hub navigation rail must compact when the workbench is narrow.");
            Require(LeagueHubForm.ResolveSidebarWidthForSmokeTest(900) <= 180,
                "LOL Hub compact rail leaves too little room for main page content.");
            var routes = LeagueHubForm.VisibleRoutesForSmokeTest();
            Require(routes.Count == LeagueHubNavigation.Views.Count,
                "Every LOL workbench feature must remain reachable from the primary navigation.");
            Require(routes.Distinct(StringComparer.Ordinal).Count() == routes.Count &&
                    routes.All(id => LeagueHubNavigation.Views.Any(view =>
                        string.Equals(view.Id, id, StringComparison.Ordinal))),
                "LOL workbench primary navigation includes missing or duplicate routes.");
            foreach (var route in routes)
            {
                Require(string.Equals(LeagueHubForm.ResolveInitialViewForSmokeTest(route), route, StringComparison.Ordinal),
                    "Contextual workbench launch lost its requested initial route: " + route);
            }
            Require(LeagueHubForm.ResolveInitialViewForSmokeTest("not-a-workbench-route") ==
                    LeagueHubNavigation.Dashboard &&
                    LeagueHubForm.ResolveInitialViewForSmokeTest(string.Empty) == LeagueHubNavigation.Dashboard,
                "Unknown or empty workbench route must fall back to Dashboard before first page creation.");
            Require(LeagueHubUiBridge.ContextNavigationAvailableForSmokeTest(),
                "Contextual workbench navigation bridge lost its typed startup route.");

            Require(routes[0] == LeagueHubNavigation.Dashboard,
                "LOL workbench must open with a clear current-state entry.");
            Require(routes[routes.Count - 1] == LeagueHubNavigation.Profile,
                "Player history must remain directly accessible at the end of the navigation.");
        }

        private static void ValidateDesktopEntryGameflowPolicy()
        {
            var visibility = new DesktopEntryGameflowPolicy();
            var hide = visibility.Observe(
                new LeagueDashboardPhaseState
                {
                    Connected = true,
                    Phase = "GameStart",
                    Activity = LeagueActivityLevel.InGame
                },
                true);
            Require(
                hide == DesktopEntryGameflowAction.Hide && visibility.IsSuppressed && visibility.HiddenByGameflow,
                "Visible desktop entry was not hidden on GameStart.");

            var repeated = visibility.Observe(
                new LeagueDashboardPhaseState
                {
                    Connected = true,
                    Phase = "InProgress",
                    Activity = LeagueActivityLevel.InGame
                },
                false);
            Require(repeated == DesktopEntryGameflowAction.None,
                "Repeated in-game observations must not repeat desktop visibility transitions.");

            var restore = visibility.Observe(
                new LeagueDashboardPhaseState
                {
                    Connected = true,
                    Phase = "WaitingForStats",
                    Activity = LeagueActivityLevel.Client
                },
                false);
            Require(restore == DesktopEntryGameflowAction.Restore && !visibility.IsSuppressed,
                "Gameflow-hidden desktop entry was not restored after leaving game.");

            var manuallyHidden = new DesktopEntryGameflowPolicy();
            Require(
                manuallyHidden.Observe(
                    new LeagueDashboardPhaseState
                    {
                        Connected = true,
                        Phase = "Reconnect",
                        Activity = LeagueActivityLevel.InGame
                    },
                    false) == DesktopEntryGameflowAction.Hide,
                "Entering in-game suppression must emit one hide action so a transient control center cannot remain open.");
            Require(manuallyHidden.IsSuppressed && !manuallyHidden.HiddenByGameflow,
                "Already-hidden desktop entry lost its manual-hidden ownership contract.");
            Require(
                manuallyHidden.Observe(
                    new LeagueDashboardPhaseState
                    {
                        Connected = true,
                        Phase = "InProgress",
                        Activity = LeagueActivityLevel.InGame
                    },
                    false) == DesktopEntryGameflowAction.None,
                "Repeated in-game observations must not close a control center that the user explicitly reopened.");
            Require(
                manuallyHidden.Observe(
                    new LeagueDashboardPhaseState
                    {
                        Connected = true,
                        Phase = "EndOfGame",
                        Activity = LeagueActivityLevel.Client
                    },
                    false) == DesktopEntryGameflowAction.None,
                "Manually hidden desktop entry must not be restored by Gameflow.");
        }

        private static bool Contains(IReadOnlyList<string> values, string expected)
        {
            foreach (var value in values) if (string.Equals(value, expected, StringComparison.Ordinal)) return true;
            return false;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class FakeLeagueClientApi : ILeagueClientApi
        {
            private int _concurrent;
            private int _maxConcurrent;
            public int MaxConcurrent { get { return _maxConcurrent; } }
            public string PhaseName = "ChampSelect";
            public byte[] QueueSessionBytes;
            public int QueueSessionReads;

            public void ResetConcurrency()
            {
                _concurrent = 0;
                _maxConcurrent = 0;
            }

            public async Task<byte[]> TryGetBytesAsync(string path, CancellationToken cancellationToken)
            {
                var current = Interlocked.Increment(ref _concurrent);
                while (true)
                {
                    var observed = _maxConcurrent;
                    if (current <= observed || Interlocked.CompareExchange(ref _maxConcurrent, current, observed) == observed) break;
                }
                try
                {
                    await Task.Delay(20, cancellationToken).ConfigureAwait(false);
                    if (path == LeagueDashboardPhaseService.PhasePath) return PhaseName == null ? null : Utf8("\"" + PhaseName + "\"");
                    if (path == LeagueDashboardDetailsService.SummonerPath)
                        return Utf8("{\"gameName\":\"FACM测试\",\"tagLine\":\"CN1\",\"summonerLevel\":88,\"profileIconId\":123}");
                    if (path == LeagueDashboardDetailsService.SessionPath)
                    {
                        QueueSessionReads++;
                        return QueueSessionBytes ?? Utf8("{\"map\":{\"platformId\":\"HN1\",\"platformName\":\"测试区服\"}}");
                    }
                    if (path == LeagueDashboardDetailsService.ChatMePath)
                        return Utf8("{\"platformId\":\"HN1\"}");
                    return null;
                }
                finally
                {
                    Interlocked.Decrement(ref _concurrent);
                }
            }

            private static byte[] Utf8(string value) { return Encoding.UTF8.GetBytes(value); }
        }
    }
}
