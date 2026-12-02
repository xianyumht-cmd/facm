using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.AppHost.Modules;
using FACM.League;
using FACM.Services;

namespace FACM.Presentation.Glass
{
    // Per-workspace read lifetime; LeagueLiveModule remains the only LCU/SGP owner.
    internal sealed class UnifiedWorkspaceLiveAdapter
    {
        private const string Unavailable = "{\"type\":\"live-failed\"}";
        private readonly Func<bool> _canPublish;
        private readonly Action<string> _publish;
        private CancellationTokenSource _cancellation;
        private int _generation;
        private string _observedPhase;

        internal UnifiedWorkspaceLiveAdapter(Func<bool> canPublish, Action<string> publish)
        {
            _canPublish = canPublish ?? throw new ArgumentNullException(nameof(canPublish));
            _publish = publish ?? throw new ArgumentNullException(nameof(publish));
        }

        internal void Start(LeagueLiveModule module, bool includeSgp)
        {
            Cancel();
            if (module == null) { PublishError(); return; }
            if (!_canPublish()) return;
            _publish("{\"type\":\"live-loading\"}");
            var source = new CancellationTokenSource();
            _cancellation = source;
            ReadAsync(module, includeSgp, source, _generation);
        }

        private async void ReadAsync(LeagueLiveModule module, bool includeSgp,
            CancellationTokenSource source, int generation)
        {
            try
            {
                var session = module.UnifiedLiveSession;
                string previous = null;
                while (ReadCurrent(module, session, source, generation))
                {
                    var snapshot = await module.ReadUnifiedLiveAsync(includeSgp, source.Token);
                    if (!ReadCurrent(module, session, source, generation))
                    {
                        if (ReadCurrent(module, null, source, generation, false)) PublishError();
                        return;
                    }
                    var payload = snapshot == null ? Unavailable : SerializeLive(snapshot, module.Highlights?.Current);
                    if (!string.Equals(payload, previous, StringComparison.Ordinal))
                    {
                        _publish(payload);
                        previous = payload;
                    }
                    if (snapshot?.Phase != "InProgress" && !(snapshot == null && _observedPhase == "InProgress")) return;
                    includeSgp = false;
                    await Task.Delay(LeagueLivePolling.ResolveDelay(FACM.Performance.LeagueActivityLevel.InGame, false), source.Token);
                }
                if (ReadCurrent(module, null, source, generation, false)) PublishError();
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                AppLog.Info("Unified live read skipped: " + exception.GetType().Name);
                if (ReadCurrent(module, null, source, generation, false)) PublishError();
            }
            finally
            {
                if (ReferenceEquals(_cancellation, source)) _cancellation = null;
                source.Dispose();
            }
        }

        internal void ObserveGameflow(LeagueLiveModule module, LeagueDashboardPhaseState state)
        {
            var phase = state?.Connected == true ? state.Phase : null;
            if (phase == _observedPhase) return;
            _observedPhase = phase;
            if (_canPublish()) Start(module, false);
        }

        private bool ReadCurrent(LeagueLiveModule module, LeagueClientSession session,
            CancellationTokenSource source, int generation, bool checkSession = true)
        {
            return !source.IsCancellationRequested && generation == _generation &&
                ReferenceEquals(_cancellation, source) && _canPublish() &&
                (!checkSession || (session == null ? module.UnifiedLiveSession == null :
                    LeagueEncounterReplayService.SessionMatches(session, module.UnifiedLiveSession)));
        }

        private static string SerializeLive(LeagueLiveSnapshot snapshot, LeagueHighlightCapture.State capture = null)
        {
            return new JavaScriptSerializer().Serialize(new
            {
                type = "live-details",
                connected = snapshot.Connected,
                phase = snapshot.Phase,
                queue = snapshot.QueueName,
                mode = snapshot.GameMode,
                map = snapshot.MapName,
                gameId = snapshot.GameId.ToString(CultureInfo.InvariantCulture),
                capture = capture == null ? null : new { capture.Status, capture.Running, capture.Saved, capture.Skipped },
                timer = snapshot.TimerMillisecondsLeft,
                sgp = snapshot.SgpEnriched,
                allyBans = snapshot.AllyBans.ToArray(),
                enemyBans = snapshot.EnemyBans.ToArray(),
                players = snapshot.Players.Select(player => new
                {
                    side = snapshot.PlayerSide(player),
                    name = player.AccountName,
                    position = player.Position,
                    champion = player.ChampionId,
                    local = player.IsLocalPlayer,
                    score = snapshot.Phase == "InProgress" && player.CurrentScore != null ?
                        LeagueLivePlayerScore.Join(player.CurrentScore.Combat(UiTextRuntime.Text), player.CurrentScore.FarmAndVision(UiTextRuntime.Text)) : null
                }).Take(24).ToArray()
            });
        }

        private void PublishError()
        {
            if (_canPublish()) _publish(Unavailable);
        }

        internal void Cancel()
        {
            _generation++;
            var previous = _cancellation;
            _cancellation = null;
            if (previous != null && !previous.IsCancellationRequested) previous.Cancel();
        }

        internal static void ValidateForSmokeTest()
        {
            if (!UnifiedWorkspaceForm.RecognizesHighlightCommand("live-highlight-arm:15") ||
                !UnifiedWorkspaceForm.RecognizesHighlightCommand("live-highlight-stop") ||
                !UnifiedWorkspaceForm.RecognizesHighlightCommand("live-highlight-folder") ||
                UnifiedWorkspaceForm.RecognizesHighlightCommand("live-highlight-arm:7") ||
                UnifiedWorkspaceForm.RecognizesHighlightCommand("live-highlight-arm:32") ||
                UnifiedWorkspaceForm.RecognizesHighlightCommand("live-highlight-arm:+9"))
                throw new InvalidOperationException("The live capture bridge must require an explicit supported trigger and format.");
            var snapshot = new LeagueLiveSnapshot
            {
                Connected = true, QueueName = "ARAM", GameMode = "ARAM",
                SgpEnriched = true, GameId = 9007199254740993L, Phase = "InProgress", LocalTeam = "team-2"
            };
            for (var index = 0; index < 26; index++)
                snapshot.Players.Add(new LeagueLivePlayerRow
                {
                    Side = index < 2 ? "team-2" : "team-1", DisplayName = "Test" + index, ChampionId = index + 1,
                    CurrentScore = index == 0 ? new LeagueLivePlayerScore { Kills = 0, Deaths = 1, Assists = 2 } : null
                });
            var json = SerializeLive(snapshot);
            if (!json.Contains("\"type\":\"live-details\"") ||
                !json.Contains("\"queue\":\"ARAM\"") ||
                !json.Contains("\"sgp\":true") ||
                !json.Contains("\"gameId\":\"9007199254740993\"") || !json.Contains("\"side\":\"ally\"") ||
                !json.Contains("\"side\":\"enemy\"") || !json.Contains("\"score\":\"" +
                    string.Format(CultureInfo.CurrentCulture, UiTextRuntime.Text(UiTextKeys.LeagueLiveScoreKda), 0, 1, 2) + "\"") ||
                json.Split(new[] { "\"champion\":" }, StringSplitOptions.None).Length != 25)
                throw new InvalidOperationException("Live shard JSON contract or 24-player bound changed.");
            var firstPosts = 0;
            var secondPosts = 0;
            var first = new UnifiedWorkspaceLiveAdapter(() => true,
                delegate { firstPosts++; });
            var second = new UnifiedWorkspaceLiveAdapter(() => true,
                delegate { secondPosts++; });
            first.Start(null, false);
            second.Start(null, false);
            first.Cancel();
            second.Start(null, true);
            if (firstPosts != 1 || secondPosts != 2)
                throw new InvalidOperationException("Live request adapters leaked state across owners.");
        }
    }
}
