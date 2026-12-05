using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.AppHost.Modules;
using FACM.League;
using FACM.Performance;

namespace FACM.Presentation.Glass
{
    // Called by the isolated Windows fixture, never by the running application.
    internal static class UnifiedWorkspaceRegionalDetailFixture
    {
        private const long GameId = 9007199254740993L;
        private const string Id = "9007199254740993";
        private const string RegionA = "TENCENT_HN1";
        private const string RegionB = "TENCENT_HN10";

        internal static void Run()
        {
            var session = new LeagueClientSession("Fixture", 1, 12345, "fixture",
                "https", "fixture", "HN10", "TENCENT");
            var discovery = new Discovery(session);
            var client = new LeagueClientModule(discovery);
            SetFixtureField(client, "_sessions", new LeagueClientSessionProvider(discovery));
            var performance = new PerformanceModule();
            var module = new LeaguePlayerModule(client, performance);
            var api = new OfflineApi();
            var players = new LeaguePlayerDataService(api, performance.Budgets, null, api, () => session);
            SetFixtureField(module, "_details", new LeagueEncounterMatchDetailService(players, () => session));

            var owner = new LeaguePlayerProfile { PuuId = "fixture-self" };
            var messages = new List<string>();
            var retainedRegions = new List<string>();
            string retainedRevision = null;
            var adapter = new UnifiedWorkspaceHistoryDetailAdapter(() => true, messages.Add,
                () => retainedRevision = null, () => { }, (id, detail, active, revision) =>
                {
                    Require(id == Id && ReferenceEquals(active, session), "Wrong history selection key.");
                    retainedRegions.Add(detail.Match.SgpServerId);
                    retainedRevision = revision;
                });
            var original = SynchronizationContext.Current;
            var pump = new CallbackPump();
            SynchronizationContext.SetSynchronizationContext(pump);
            try
            {
                adapter.StartRegional(module, Page(RegionA), session, owner, "fixture-target", Id);
                pump.Until(() => api.FirstRead.IsSet);
                Require(messages.Count == 0, "The first fixture response was not held.");
                adapter.StartRegional(module, Page(RegionB), session, owner, "fixture-target", Id);
                Require(api.FirstToken.IsCancellationRequested, "Switching region did not cancel A.");
                api.ReleaseA.TrySetResult(Payload("CLASSIC"));
                pump.Until(() => pump.Pending == 0);
                Require(api.Calls.ToArray().Length == 2, "Both regional reads must execute.");
                var routed = api.Calls.ToArray();
                Require(routed[0] == RegionA && routed[1] == RegionB, "The selected regional IDs were not passed through.");
                Require(messages.Count == 1 && retainedRegions.Count == 1 && retainedRegions[0] == RegionB,
                    "The delayed A callback published or replaced the B selection.");
                var message = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(messages[0]);
                Require((string)message["id"] == Id && (string)message["status"] == "Ready" &&
                    (string)message["mode"] == "ARAM" && !string.IsNullOrEmpty(retainedRevision) &&
                    (string)message["saveRevision"] == retainedRevision, "The B result or export revision is wrong.");
            }
            finally
            {
                adapter.Cancel();
                api.ReleaseA.TrySetResult(null);
                SynchronizationContext.SetSynchronizationContext(original);
            }
            ValidateOrdinaryRouteOwnership(module, performance, session);
            ValidateHiddenPublicationAndWarmResume(module, performance, session);
        }

        private static void ValidateOrdinaryRouteOwnership(LeaguePlayerModule module, PerformanceModule performance,
            LeagueClientSession session)
        {
            var api = new HeldPageApi();
            SetFixtureField(module, "_service", new LeaguePlayerDataService(api, performance.Budgets,
                null, null, () => session));
            var messages = new List<string>();
            var adapter = new UnifiedWorkspaceHistoryAdapter(() => true, () => false,
                messages.Add, () => { }, () => { });
            // The cancellation path only touches the already-created adapter. No WebView
            // or window is initialized by this fixture.
            var workspace = (UnifiedWorkspaceForm)System.Runtime.Serialization.FormatterServices
                .GetUninitializedObject(typeof(UnifiedWorkspaceForm));
            SetFixtureField(workspace, "_historyAdapter", adapter);
            var shard = new PlayerHistoryShard();
            var original = SynchronizationContext.Current;
            var pump = new CallbackPump();
            SynchronizationContext.SetSynchronizationContext(pump);
            try
            {
                adapter.Start(module, 10, true);
                pump.Until(() => api.PageCalls == 1);
                shard.CancelOutside(workspace, "player-advanced");
                Require(!api.PageToken.IsCancellationRequested,
                    "Advanced history must keep the ordinary page request it can reuse.");
                shard.CancelOutside(workspace, "dashboard");
                Require(api.PageToken.IsCancellationRequested,
                    "Leaving both history routes must cancel the ordinary read.");
                api.Release.TrySetResult(null);
                pump.Until(() => pump.Pending == 0);
                Require(api.PageCalls == 1 && messages.Count == 0 && adapter.Snapshot == null,
                    "Leaving history caused a retry or published an old response.");
                Console.WriteLine("Glass ordinary history router ownership fixture passed: one read, no retry or stale publish.");
            }
            finally
            {
                adapter.Cancel();
                api.Release.TrySetResult(null);
                // The shell never initialized this form, so it has no window resources to release.
                GC.SuppressFinalize(workspace);
                SynchronizationContext.SetSynchronizationContext(original);
            }
        }

        private static void ValidateHiddenPublicationAndWarmResume(LeaguePlayerModule module,
            PerformanceModule performance, LeagueClientSession session)
        {
            var api = new HeldPageApi();
            SetFixtureField(module, "_service", new LeaguePlayerDataService(api, performance.Budgets,
                null, null, () => session));
            var messages = new List<string>();
            var visible = true;
            // Model only the visibility component of the production form's
            // _canPublish predicate. Do not claim a real WebView was hidden.
            var adapter = new UnifiedWorkspaceHistoryAdapter(() => visible, () => false,
                messages.Add, () => { }, () => { });
            var oldContext = SynchronizationContext.Current;
            var pump = new CallbackPump();
            SynchronizationContext.SetSynchronizationContext(pump);
            try
            {
                adapter.Start(module, 10, true);
                pump.Until(() => api.PageCalls == 1);
                visible = false;
                Require(!api.PageToken.IsCancellationRequested, "The in-flight read was not held.");
                api.Release.TrySetResult(Encoding.UTF8.GetBytes("{\"games\":{\"gameCount\":0,\"games\":[]}}"));
                pump.Until(() => pump.Pending == 0);
                Require(api.PageCalls == 1 && messages.Count == 0 && adapter.Snapshot == null,
                    "A hidden result published or caused another list read.");
                visible = true;
                adapter.Start(module, 10, false);
                pump.Until(() => pump.Pending == 0);
                Require(api.PageCalls == 1 && messages.Count == 1 &&
                    messages[0].Contains("\"type\":\"history-details\"") && adapter.Snapshot != null,
                    "The warm visible refresh did not publish without another list read.");
                Console.WriteLine("Glass history visibility predicate fixture passed: hidden publish 0, warm list reads 0.");
            }
            finally
            {
                adapter.Cancel();
                api.Release.TrySetResult(null);
                SynchronizationContext.SetSynchronizationContext(oldContext);
            }
        }

        private sealed class HeldPageApi : ILeagueClientApi
        {
            private int _pageCalls;
            internal int PageCalls { get { return Volatile.Read(ref _pageCalls); } }
            internal CancellationToken PageToken;
            internal readonly TaskCompletionSource<byte[]> Release =
                new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                if (path == LeagueDashboardDetailsService.SummonerPath)
                    return Task.FromResult(Encoding.UTF8.GetBytes("{\"puuid\":\"fixture-self\"}"));
                if (!path.StartsWith("/lol-match-history/v1/products/lol/fixture-self/matches?", StringComparison.Ordinal))
                    return Task.FromResult<byte[]>(null);
                PageToken = token;
                Interlocked.Increment(ref _pageCalls);
                return Release.Task;
            }
        }

        private static LeagueRemotePlayerHistoryResult Page(string region)
        {
            var page = new LeaguePlayerMatchPage();
            page.Matches.Add(new LeaguePlayerMatchSummary
            {
                GameId = GameId, SgpServerId = region, DataSource = LeaguePlayerHistorySource.Sgp,
                PreferredSource = LeaguePlayerHistorySource.Sgp
            });
            return new LeagueRemotePlayerHistoryResult { Page = page };
        }

        private static void SetFixtureField(object owner, string name, object value)
        {
            owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(owner, value);
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        private static byte[] Payload(string mode)
        {
            return Encoding.UTF8.GetBytes("{\"json\":{\"gameId\":" + Id + ",\"gameMode\":\"" + mode +
                "\",\"gameDuration\":1200,\"queueId\":450,\"mapId\":12,\"participants\":[{" +
                "\"participantId\":1,\"puuid\":\"fixture-target\",\"teamId\":100,\"championId\":22," +
                "\"win\":true,\"kills\":5,\"deaths\":2,\"assists\":9}]}}");
        }

        private sealed class Discovery : ILeagueClientSessionDiscovery
        {
            private readonly LeagueClientSession _session;
            internal Discovery(LeagueClientSession session) { _session = session; }
            public LeagueClientSession TryDiscover() { return _session; }
        }

        private sealed class OfflineApi : ILeagueClientApi, ILeagueSgpMatchHistoryApi
        {
            internal readonly ConcurrentQueue<string> Calls = new ConcurrentQueue<string>();
            internal readonly ManualResetEventSlim FirstRead = new ManualResetEventSlim();
            internal readonly TaskCompletionSource<byte[]> ReleaseA =
                new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            internal CancellationToken FirstToken;

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                return Task.FromResult(path == LeagueDashboardDetailsService.SummonerPath
                    ? Encoding.UTF8.GetBytes("{\"puuid\":\"fixture-self\"}") : null);
            }

            public Task<byte[]> TryGetGameSummaryAsync(long gameId, CancellationToken token, string serverId = null)
            {
                Require(gameId == GameId && (serverId == RegionA || serverId == RegionB), "Unexpected offline request.");
                Calls.Enqueue(serverId);
                if (serverId == RegionB) return Task.FromResult(Payload("ARAM"));
                FirstToken = token;
                FirstRead.Set();
                // A dependency may complete despite cancellation. Deliberately do not observe it here.
                return ReleaseA.Task;
            }

            public Task<byte[]> TryGetSummaryAsync(string puuid, int start, int count, CancellationToken token,
                string serverId = null) { return Task.FromResult<byte[]>(null); }
            public Task<byte[]> TryGetGameDetailsAsync(long id, CancellationToken token, string serverId = null)
                { return Task.FromResult<byte[]>(null); }
            public Task<byte[]> TryGetSummonerAsync(string puuid, CancellationToken token, string serverId = null)
                { return Task.FromResult<byte[]>(null); }
        }

        private sealed class CallbackPump : SynchronizationContext
        {
            private readonly ConcurrentQueue<Action> _callbacks = new ConcurrentQueue<Action>();
            private int _pending;
            internal int Pending { get { return Volatile.Read(ref _pending); } }
            public override void OperationStarted() { Interlocked.Increment(ref _pending); }
            public override void OperationCompleted() { Interlocked.Decrement(ref _pending); }
            public override void Post(SendOrPostCallback callback, object state)
            {
                _callbacks.Enqueue(() => callback(state));
            }

            internal void Until(Func<bool> done)
            {
                var deadline = Stopwatch.StartNew();
                do
                {
                    Action work;
                    while (_callbacks.TryDequeue(out work)) work();
                    if (done()) return;
                    Thread.Sleep(5);
                } while (deadline.Elapsed < TimeSpan.FromSeconds(4));
                throw new TimeoutException("The regional detail fixture did not drain its callbacks.");
            }
        }
    }
}
