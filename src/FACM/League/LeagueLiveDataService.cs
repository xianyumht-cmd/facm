using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Performance;

namespace FACM.League
{
    internal sealed class LeagueLiveDataService
    {
        internal const string ChampSelectSessionPath = "/lol-champ-select/v1/session";
        internal const string TeamBuilderChampSelectSessionPath = "/lol-lobby-team-builder/champ-select/v1/session";
        internal const string SubsetChampionListPath = "/lol-lobby-team-builder/champ-select/v1/subset-champion-list";
        internal const string PickableChampionIdsPath = "/lol-champ-select/v1/pickable-champion-ids";
        internal const string GameflowSessionPath = "/lol-gameflow/v1/session";
        internal const string LobbyPath = "/lol-lobby/v2/lobby";
        internal const string ChampionIconPathPrefix = "/lol-game-data/assets/v1/champion-icons/";

        private readonly ILeagueClientApi _client;
        private readonly PerformanceBudgetProvider _budgets;
        private readonly LeagueDashboardPhaseService _phaseService;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 };
        private readonly SemaphoreSlim _requestGate = new SemaphoreSlim(1, 1);
        private readonly object _iconCacheSync = new object();
        private readonly Dictionary<int, byte[]> _championIconCache = new Dictionary<int, byte[]>();
        private readonly ILeagueSgpGsmApi _sgpGsm;
        private readonly Func<LeagueClientSession> _session;
        private readonly Func<CancellationToken, Task<byte[]>> _playerList;
        private List<LeagueLivePlayerRow> _sgpRows;
        private LeagueClientSession _sgpSession;
        private string _sgpOwnerPuuid;
        private long _sgpGameId;
        private DateTime _sgpUntilUtc;
        private string _lastDraftPuuid;
        private int _lastBenchSwapRoute;
        private LeagueBenchQuickPickState _quickPickOptions;

        public LeagueLiveDataService(ILeagueClientApi client, PerformanceBudgetProvider budgets,
            ILeagueSgpGsmApi sgpGsm = null, Func<LeagueClientSession> session = null,
            Func<CancellationToken, Task<byte[]>> playerList = null)
        {
            _sgpGsm = sgpGsm;
            _session = session;
            _playerList = playerList;
            _client = client ?? throw new ArgumentNullException(nameof(client));
            _budgets = budgets ?? throw new ArgumentNullException(nameof(budgets));
            _phaseService = new LeagueDashboardPhaseService(client, budgets);
            _lastBenchSwapRoute = (int)LeagueBenchSwapRoute.Legacy;
        }

        internal async Task<LeagueLiveSnapshot> RefreshViewAsync(bool includeSgp, CancellationToken token)
        {
            var session = _session?.Invoke();
            var snapshot = await RefreshAsync(token, useDraftIdentityHint: false).ConfigureAwait(false);
            if (snapshot.Phase != "InProgress" || snapshot.GameId <= 0 || session == null) return snapshot;
            if (!LeagueEncounterReplayService.SessionMatches(session, _session())) return null;
            if (includeSgp) await TryRefreshSgpTeamsAsync(snapshot, token).ConfigureAwait(false);

            await _requestGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (!LeagueEncounterReplayService.SessionMatches(session, _session())) return null;
                var account = await ReadLiveAccountAsync(token).ConfigureAwait(false);
                var local = LeagueLiveScores.FindLocal(snapshot, account);
                if (snapshot.SgpEnriched && (local == null || !local.IsLocalPlayer)) return null;
                if (local == null)
                {
                    foreach (var row in snapshot.Players) row.IsLocalPlayer = false;
                    return snapshot;
                }

                var data = _playerList == null ? null : await LeagueInsightService.ReadGroupAsync(_playerList, token).ConfigureAwait(false);
                var confirmedFlow = LeagueInsightService.ReadGroupAsync(t => _client.TryGetBytesAsync(GameflowSessionPath, t), token);
                var confirmedAccount = ReadLiveAccountAsync(token);
                await Task.WhenAll(confirmedFlow, confirmedAccount).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (!account.Matches(confirmedAccount.Result) || !LeagueEncounterReplayService.SessionMatches(session, _session())) return null;
                var confirmed = new LeagueLiveSnapshot();
                ApplyCurrentGame(confirmed, confirmedFlow.Result);
                if (confirmed.Phase != "InProgress" || confirmed.GameId != snapshot.GameId || confirmed.QueueId != snapshot.QueueId ||
                    confirmed.MapId != snapshot.MapId || !string.Equals(snapshot.GameMode, confirmed.GameMode, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(snapshot.GameflowMode, confirmed.GameflowMode, StringComparison.OrdinalIgnoreCase) ||
                    local.Side != LeagueLiveScores.FindLocal(confirmed, account)?.Side)
                    return null;
                LeagueLiveScores.Apply(snapshot, confirmed, account, data);
                snapshot.UpdatedAtUtc = DateTime.UtcNow;
                return snapshot;
            }
            finally { _requestGate.Release(); }
        }

        private async Task<LeagueLiveScores.Account> ReadLiveAccountAsync(CancellationToken token)
        {
            var bytes = await LeagueInsightService.ReadGroupAsync(t => _client.TryGetBytesAsync(LeagueDashboardDetailsService.SummonerPath, t), token)
                .ConfigureAwait(false);
            return LeagueLiveScores.ReadAccount(bytes);
        }

        internal LeagueBenchSwapRoute LastBenchSwapRouteForQuickPick
        {
            get { return (LeagueBenchSwapRoute)Volatile.Read(ref _lastBenchSwapRoute); }
        }

        public async Task<LeagueLiveSnapshot> RefreshAsync(CancellationToken cancellationToken, bool useDraftIdentityHint = true)
        {
            await _requestGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var phase = await _phaseService.RefreshAsync(cancellationToken).ConfigureAwait(false);
                var snapshot = new LeagueLiveSnapshot
                {
                    Connected = phase.Connected,
                    Phase = phase.Phase,
                    Activity = phase.Activity,
                    BudgetName = phase.BudgetName,
                    UpdatedAtUtc = phase.UpdatedAtUtc
                };

                if (!phase.Connected)
                {
                    ClearSgpCache();
                    return snapshot;
                }

                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(4));
                    if (phase.Activity == LeagueActivityLevel.ChampSelect)
                    {
                        var bytes = await _client.TryGetBytesAsync(ChampSelectSessionPath, timeout.Token).ConfigureAwait(false);
                        ApplyChampSelect(snapshot, bytes);
                    }
                    else if (phase.Activity == LeagueActivityLevel.InGame)
                    {
                        var bytes = await _client.TryGetBytesAsync(GameflowSessionPath, timeout.Token).ConfigureAwait(false);
                        ApplyCurrentGame(snapshot, bytes);
                        if (useDraftIdentityHint && _lastDraftPuuid != null)
                        {
                            var candidates = snapshot.Players.Where(row => string.Equals(row.PuuId, _lastDraftPuuid, StringComparison.Ordinal)).Take(2).ToArray();
                            if (candidates.Length == 1) candidates[0].IsLocalPlayer = true;
                        }
                    }
                }

                if (phase.Activity == LeagueActivityLevel.InGame)
                    await ApplyCachedSgpAsync(snapshot, cancellationToken).ConfigureAwait(false);
                else
                    ClearSgpCache();

                snapshot.BudgetName = _budgets.Current.Name;
                snapshot.UpdatedAtUtc = DateTime.UtcNow;
                return snapshot;
            }
            finally
            {
                _requestGate.Release();
            }
        }


        // Explicit current-hero guide lookup: never infer ownership from a prior draft.
        internal Task<LeagueLiveSnapshot> ReadCurrentMayhemContextAsync(CancellationToken token)
        {
            return ReadCurrentGameGuideContextAsync("InProgress", true, token);
        }

        internal async Task<LeagueLiveSnapshot> ReadCurrentGameGuideContextAsync(string phase, bool mayhemOnly,
            CancellationToken token)
        {
            await _requestGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    deadline.CancelAfter(TimeSpan.FromSeconds(4));
                    var owner = await ReadLocalPuuidAsync(deadline.Token).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(owner)) return null;
                    var snapshot = new LeagueLiveSnapshot();
                    ApplyCurrentGame(snapshot, await _client.TryGetBytesAsync(GameflowSessionPath, deadline.Token).ConfigureAwait(false));
                    if (!string.Equals(snapshot.Phase, phase, StringComparison.OrdinalIgnoreCase) || snapshot.GameId <= 0 ||
                        (mayhemOnly && !LeagueQueueModePolicy.IsAramMayhem(snapshot.QueueId, snapshot.GameMode))) return null;
                    var local = snapshot.Players.Where(row => string.Equals(row.PuuId, owner, StringComparison.Ordinal)).ToArray();
                    if (local.Length != 1 || local[0].ChampionId <= 0) return null;
                    var after = await ReadLocalPuuidAsync(deadline.Token).ConfigureAwait(false);
                    deadline.Token.ThrowIfCancellationRequested();
                    if (!string.Equals(owner, after, StringComparison.Ordinal)) return null;
                    foreach (var row in snapshot.Players) row.IsLocalPlayer = ReferenceEquals(row, local[0]);
                    snapshot.Connected = true;
                    snapshot.Activity = LeagueActivityLevel.InGame;
                    snapshot.BudgetName = _budgets.Current.Name;
                    return snapshot;
                }
            }
            catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); return null; }
            finally { _requestGate.Release(); }
        }

        // SGP is explicitly requested from the visible Live refresh button. The normal phase
        // observer never performs a remote SGP request.
        internal async Task<bool> TryRefreshSgpTeamsAsync(LeagueLiveSnapshot snapshot, CancellationToken token)
        {
            if (snapshot == null || snapshot.Activity != LeagueActivityLevel.InGame ||
                snapshot.GameId <= 0 || _sgpGsm == null || _session == null) return false;
            await _requestGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                ClearSgpCache();
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(12));
                    try
                    {
                        var ownerSession = _session();
                        if (ownerSession == null || LeagueSgpMatchHistoryApiClient.ResolveServer(ownerSession) == null)
                            return false;
                        var owner = await ReadLocalPuuidAsync(timeout.Token).ConfigureAwait(false);
                        if (!LeagueSgpMatchHistoryApiClient.SafePuuid(owner) || !SameSgpSession(ownerSession))
                            return false;

                        var payload = await _sgpGsm.TryGetGsmByPuuidAsync(owner, timeout.Token).ConfigureAwait(false);
                        var rows = ParseSgpGame(payload, snapshot.GameId, owner);
                        if (rows == null || !SameSgpSession(ownerSession)) return false;

                        var after = await ReadLocalPuuidAsync(timeout.Token).ConfigureAwait(false);
                        if (!string.Equals(owner, after, StringComparison.Ordinal) || !SameSgpSession(ownerSession))
                            return false;

                        var gameflow = await _client.TryGetBytesAsync(GameflowSessionPath, timeout.Token)
                            .ConfigureAwait(false);
                        var current = new LeagueLiveSnapshot();
                        ApplyCurrentGame(current, gameflow);
                        if (current.GameId != snapshot.GameId ||
                            !string.Equals(current.Phase, "InProgress", StringComparison.OrdinalIgnoreCase) ||
                            !SameSgpSession(ownerSession))
                            return false;
                        if (!MergeSgpRows(snapshot, rows, owner)) return false;

                        _sgpRows = rows;
                        _sgpSession = ownerSession;
                        _sgpOwnerPuuid = owner;
                        _sgpGameId = snapshot.GameId;
                        _sgpUntilUtc = DateTime.UtcNow.AddSeconds(90);
                        snapshot.SgpEnriched = true;
                        return true;
                    }
                    catch (OperationCanceledException)
                    {
                        if (token.IsCancellationRequested) throw;
                        return false;
                    }
                    catch (Exception) { return false; }
                }
            }
            finally { _requestGate.Release(); }
        }

        private async Task ApplyCachedSgpAsync(LeagueLiveSnapshot snapshot, CancellationToken token)
        {
            if (_sgpRows == null) return;
            if (snapshot.GameId <= 0 || snapshot.GameId != _sgpGameId ||
                DateTime.UtcNow >= _sgpUntilUtc || !SameSgpSession(_sgpSession))
            {
                ClearSgpCache();
                return;
            }
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(2));
                try
                {
                    var owner = await ReadLocalPuuidAsync(deadline.Token).ConfigureAwait(false);
                    if (!string.Equals(owner, _sgpOwnerPuuid, StringComparison.Ordinal) ||
                        !MergeSgpRows(snapshot, _sgpRows, owner))
                        ClearSgpCache();
                    else
                        snapshot.SgpEnriched = true;
                }
                catch (OperationCanceledException)
                {
                    if (token.IsCancellationRequested) throw;
                    ClearSgpCache();
                }
                catch (Exception) { ClearSgpCache(); }
            }
        }

        private async Task<string> ReadLocalPuuidAsync(CancellationToken token)
        {
            var bytes = await _client.TryGetBytesAsync(
                LeagueDashboardDetailsService.SummonerPath, token).ConfigureAwait(false);
            if (bytes == null || bytes.Length == 0 || bytes.Length > 64 * 1024) return null;
            try
            {
                var root = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 }
                    .DeserializeObject(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>;
                var puuid = ReadString(root, "puuid");
                return LeagueSgpMatchHistoryApiClient.SafePuuid(puuid) ? puuid : null;
            }
            catch (Exception) { return null; }
        }

        private bool SameSgpSession(LeagueClientSession expected)
        {
            var current = _session == null ? null : _session();
            return expected != null && expected.Matches(current) &&
                string.Equals(LeagueSgpMatchHistoryApiClient.CurrentServerId(expected),
                    LeagueSgpMatchHistoryApiClient.CurrentServerId(current), StringComparison.Ordinal);
        }

        private void ClearSgpCache()
        {
            _sgpRows = null;
            _sgpSession = null;
            _sgpOwnerPuuid = null;
            _sgpGameId = 0;
            _sgpUntilUtc = DateTime.MinValue;
        }

        internal static List<LeagueLivePlayerRow> ParseSgpGame(byte[] bytes, long gameId, string owner)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 2 * 1024 * 1024 ||
                gameId <= 0 || !LeagueSgpMatchHistoryApiClient.SafePuuid(owner)) return null;
            try
            {
                var root = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }
                    .DeserializeObject(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>;
                var credentials = ReadDictionary(root, "playerCredentials");
                var game = ReadDictionary(root, "game");
                if (ReadLong(credentials, "gameId") != gameId ||
                    !string.Equals(ReadString(credentials, "puuid"), owner, StringComparison.Ordinal) ||
                    ReadLong(game, "id") != gameId) return null;

                var rows = new List<LeagueLivePlayerRow>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var side in new[] { "teamOne", "teamTwo" })
                {
                    var count = 0;
                    foreach (var member in EnumerateDictionaries(ReadValue(game, side)))
                    {
                        if (++count > 20) return null;
                        var puuid = ReadString(member, "puuid");
                        // Bot/anonymous slots have no stable PUUID and must never be merged
                        // with a real player by name, cell or summoner ID.
                        if (string.IsNullOrWhiteSpace(puuid)) continue;
                        if (!LeagueSgpMatchHistoryApiClient.SafePuuid(puuid) || !seen.Add(puuid))
                            return null;
                        rows.Add(new LeagueLivePlayerRow
                        {
                            Side = side == "teamOne" ? "team-1" : "team-2",
                            CellId = -1,
                            PuuId = puuid,
                            SummonerId = ReadLong(member, "summonerId"),
                            DisplayName = ReadString(member, "summonerName"),
                            Position = ReadString(member, "selectedPosition"),
                            Role = ReadString(member, "selectedRole"),
                            ChampionId = ReadInt(member, "championId"),
                            IsLocalPlayer = string.Equals(puuid, owner, StringComparison.Ordinal)
                        });
                    }
                }
                if (rows.Count == 0 || !seen.Contains(owner)) return null;
                var selected = new HashSet<string>(StringComparer.Ordinal);
                var choiceCount = 0;
                foreach (var choice in EnumerateDictionaries(ReadValue(game, "playerChampionSelections")))
                {
                    if (++choiceCount > 40) return null;
                    var puuid = ReadString(choice, "puuid");
                    if (!LeagueSgpMatchHistoryApiClient.SafePuuid(puuid) || !selected.Add(puuid))
                        return null;
                    var row = rows.Find(item => string.Equals(item.PuuId, puuid, StringComparison.Ordinal));
                    if (row == null) continue;
                    if (row.ChampionId == 0) row.ChampionId = ReadInt(choice, "championId");
                    row.Spell1Id = ReadInt(choice, "spell1Id");
                    row.Spell2Id = ReadInt(choice, "spell2Id");
                }
                return rows;
            }
            catch (Exception) { return null; }
        }

        private static bool MergeSgpRows(LeagueLiveSnapshot snapshot,
            IEnumerable<LeagueLivePlayerRow> rows, string owner)
        {
            var incoming = rows.ToList();
            foreach (var row in incoming)
            {
                var existing = snapshot.Players.Find(item =>
                    string.Equals(item.PuuId, row.PuuId, StringComparison.Ordinal));
                if (existing != null && !string.Equals(existing.Side, row.Side, StringComparison.Ordinal))
                    return false;
            }
            foreach (var item in snapshot.Players)
                item.IsLocalPlayer = !string.IsNullOrEmpty(item.PuuId) &&
                    string.Equals(item.PuuId, owner, StringComparison.Ordinal);
            foreach (var row in incoming)
            {
                var existing = snapshot.Players.Find(item =>
                    string.Equals(item.PuuId, row.PuuId, StringComparison.Ordinal));
                if (existing == null)
                {
                    snapshot.Players.Add(row);
                    continue;
                }
                if (string.IsNullOrWhiteSpace(existing.DisplayName)) existing.DisplayName = row.DisplayName;
                if (string.IsNullOrWhiteSpace(existing.Position)) existing.Position = row.Position;
                if (string.IsNullOrWhiteSpace(existing.Role)) existing.Role = row.Role;
                if (existing.ChampionId <= 0) existing.ChampionId = row.ChampionId;
                if (existing.Spell1Id <= 0) existing.Spell1Id = row.Spell1Id;
                if (existing.Spell2Id <= 0) existing.Spell2Id = row.Spell2Id;
            }
            return true;
        }

        /// <summary>
        /// Lightweight Champ Select bench probe used only by the visible quick-pick row. Current
        /// ARAM/Mayhem sessions expose benchChampions; old clients may expose benchChampionIds.
        /// Team Builder is queried only as a narrow compatibility fallback when the generic session
        /// identifies a Team Builder bench but does not expose the actual bench list.
        /// </summary>
        public async Task<LeagueBenchQuickPickState> RefreshBenchAsync(CancellationToken cancellationToken,
            bool includeSelectionOptions = false, bool forceSelectionOptions = false)
        {
            await _requestGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(2));
                    var startSession = _session == null ? null : _session();
                    var bytes = await _client.TryGetBytesAsync(ChampSelectSessionPath, timeout.Token).ConfigureAwait(false);
                    var state = ParseBenchState(bytes);

                    var shouldTryTeamBuilder = state == null ||
                                               !state.SessionAvailable ||
                                               (state.BenchEnabled &&
                                                state.SwapRoute == LeagueBenchSwapRoute.TeamBuilder &&
                                                state.ChampionIds.Count == 0 && !state.IsSubsetPhase);
                    if (!shouldTryTeamBuilder)
                        return await CompleteQuickPickStateAsync(state, startSession, includeSelectionOptions,
                            forceSelectionOptions, timeout.Token).ConfigureAwait(false);

                    var teamBuilderBytes = await _client.TryGetBytesAsync(
                        TeamBuilderChampSelectSessionPath,
                        timeout.Token).ConfigureAwait(false);
                    var teamBuilderState = ParseBenchState(teamBuilderBytes);
                    if (teamBuilderState != null && teamBuilderState.SessionAvailable)
                    {
                        if (ConflictingDraftIdentity(state, teamBuilderState))
                            return new LeagueBenchQuickPickState();
                        // Merge only explicitly visible ally rows from these two reads, before
                        // filling compatibility fields that cannot prove the draft identity.
                        MergeObservedAllyRows(state, teamBuilderState);
                        MergeObservedTimer(state, teamBuilderState);
                        // Some Team Builder session shapes expose the bench roster but omit the
                        // queue/mode fields present on the generic ChampSelect session. Preserve
                        // that already-read context so Runtime Companion mode routing does not
                        // silently degrade to an unknown guide kind after the compatibility GET.
                        if (teamBuilderState.QueueId <= 0 && state != null)
                            teamBuilderState.QueueId = state.QueueId;
                        if (string.IsNullOrWhiteSpace(teamBuilderState.GameMode) && state != null)
                            teamBuilderState.GameMode = state.GameMode;
                        if (state != null)
                        {
                            if (teamBuilderState.GameId <= 0) teamBuilderState.GameId = state.GameId;
                            if (string.IsNullOrEmpty(teamBuilderState.SelectionId)) teamBuilderState.SelectionId = state.SelectionId;
                            teamBuilderState.AllowsSubsetChampionPicks |= state.AllowsSubsetChampionPicks;
                            if (!teamBuilderState.LocalPickActionId.HasValue)
                                teamBuilderState.LocalPickActionId = state.LocalPickActionId;
                            if (string.IsNullOrWhiteSpace(teamBuilderState.TimerPhase))
                                teamBuilderState.TimerPhase = state.TimerPhase;
                            if (teamBuilderState.TimerMillisecondsLeft <= 0)
                                teamBuilderState.TimerMillisecondsLeft = state.TimerMillisecondsLeft;
                            if (state.DraftMutationDeadlineUtcMs.HasValue &&
                                (!teamBuilderState.DraftMutationDeadlineUtcMs.HasValue ||
                                 state.DraftMutationDeadlineUtcMs.Value < teamBuilderState.DraftMutationDeadlineUtcMs.Value))
                                teamBuilderState.DraftMutationDeadlineUtcMs = state.DraftMutationDeadlineUtcMs;
                            if (teamBuilderState.AllyBans.Count == 0)
                                foreach (var value in state.AllyBans) teamBuilderState.AllyBans.Add(value);
                            if (teamBuilderState.EnemyBans.Count == 0)
                                foreach (var value in state.EnemyBans) teamBuilderState.EnemyBans.Add(value);
                         }
                        teamBuilderState.SwapRoute = LeagueBenchSwapRoute.TeamBuilder;
                        RememberBenchSwapRoute(LeagueBenchSwapRoute.TeamBuilder);
                        return await CompleteQuickPickStateAsync(teamBuilderState, startSession, includeSelectionOptions,
                            forceSelectionOptions, timeout.Token).ConfigureAwait(false);
                    }

                    return await CompleteQuickPickStateAsync(state ?? new LeagueBenchQuickPickState(), startSession,
                        includeSelectionOptions, forceSelectionOptions, timeout.Token).ConfigureAwait(false);
                }
            }
            finally
            {
                _requestGate.Release();
            }
        }

        private static bool ConflictingDraftIdentity(LeagueBenchQuickPickState first, LeagueBenchQuickPickState second)
        {
            return first != null && second != null && first.SessionAvailable && second.SessionAvailable &&
                (first.GameId > 0 && second.GameId > 0 && first.GameId != second.GameId ||
                 !string.IsNullOrEmpty(first.SelectionId) && !string.IsNullOrEmpty(second.SelectionId) &&
                    !string.Equals(first.SelectionId, second.SelectionId, StringComparison.Ordinal) ||
                 first.QueueId > 0 && second.QueueId > 0 && first.QueueId != second.QueueId ||
                 first.LocalPlayerCellId >= 0 && second.LocalPlayerCellId >= 0 &&
                    first.LocalPlayerCellId != second.LocalPlayerCellId);
        }

        internal static void MergeObservedTimer(LeagueBenchQuickPickState first, LeagueBenchQuickPickState second)
        {
            if (first == null || second == null || !first.SessionAvailable || !second.SessionAvailable ||
                first.TimerSample == null || second.TimerPayloadPresent || ConflictingDraftIdentity(first, second) ||
                first.LocalPlayerCellId < 0 || first.LocalPlayerCellId != second.LocalPlayerCellId) return;
            if (!(first.GameId > 0 && first.GameId == second.GameId) &&
                (string.IsNullOrEmpty(first.SelectionId) ||
                 !string.Equals(first.SelectionId, second.SelectionId, StringComparison.Ordinal))) return;
            // A later positively different action set cannot inherit an earlier countdown.
            if (first.TimerPhase == "BAN_PICK" && second.TimerActionSetsPresent &&
                (first.TimerActionSet != null || second.TimerActionSet != null) &&
                (first.TimerActionSet == null || second.TimerActionSet == null ||
                    second.TimerActionSet.Compare(first.TimerActionSet) != 0)) return;
            // Keep the original timestamp. A compatibility read cannot refresh earlier evidence.
            second.TimerSample = first.TimerSample;
            if (!second.TimerActionSetsPresent) second.TimerActionSet = first.TimerActionSet;
        }

        internal static void MergeObservedAllyRows(LeagueBenchQuickPickState first, LeagueBenchQuickPickState second)
        {
            if (first == null || second == null || !first.SessionAvailable || !second.SessionAvailable ||
                ConflictingDraftIdentity(first, second) || first.LocalPlayerCellId < 0 ||
                first.LocalPlayerCellId != second.LocalPlayerCellId) return;
            if (!(first.GameId > 0 && first.GameId == second.GameId) &&
                (string.IsNullOrEmpty(first.SelectionId) ||
                 !string.Equals(first.SelectionId, second.SelectionId, StringComparison.Ordinal))) return;

            var earlier = first.Players.Where(x => x != null && x.Side == "ally").ToArray();
            var current = second.Players.Where(x => x != null && x.Side == "ally").ToArray();
            if (earlier.Length > 5 || current.Length > 5 ||
                earlier.Any(x => x.CellId < 0) || current.Any(x => x.CellId < 0) ||
                earlier.Select(x => x.CellId).Distinct().Count() != earlier.Length ||
                current.Select(x => x.CellId).Distinct().Count() != current.Length) return;
            // Require the same observed local slot and reject contradictory member identities.
            if (!earlier.Any(x => x.IsLocalPlayer) || !current.Any(x => x.IsLocalPlayer)) return;
            foreach (var row in current)
            {
                var previous = earlier.FirstOrDefault(x => x.CellId == row.CellId);
                if (previous == null) continue;
                if (previous.SummonerId > 0 && row.SummonerId > 0 && previous.SummonerId != row.SummonerId ||
                    !string.IsNullOrWhiteSpace(previous.PuuId) && !string.IsNullOrWhiteSpace(row.PuuId) &&
                    !string.Equals(previous.PuuId, row.PuuId, StringComparison.Ordinal)) return;
            }
            var missing = earlier.Where(x => !x.IsLocalPlayer && !current.Any(y => y.CellId == x.CellId)).ToArray();
            if (current.Length + missing.Length > 5) return;
            foreach (var row in missing)
                second.Players.Add(row);
        }

        // Option reads are only for the visible manual quick picker; the normal live/automation
        // parser keeps its existing request budget. Cache successful options briefly within one draft.
        private async Task<LeagueBenchQuickPickState> CompleteQuickPickStateAsync(LeagueBenchQuickPickState state,
            LeagueClientSession startSession, bool includeOptions, bool force, CancellationToken token)
        {
            state.ClientSession = _session == null ? null : _session();
            if (startSession != null && (state.ClientSession == null ||
                !LeagueEncounterReplayService.SessionMatches(startSession, state.ClientSession)))
                return new LeagueBenchQuickPickState();
            state.ObservedAtUtc = DateTime.UtcNow;
            if (!includeOptions) return state;
            if (!state.SessionAvailable || !state.BenchEnabled ||
                (!state.IsSubsetPhase && !string.Equals(state.TimerPhase, "FINALIZATION", StringComparison.Ordinal)))
            {
                _quickPickOptions = null;
                return state;
            }
            var previous = _quickPickOptions;
            if (!force && previous != null && previous.SameDraft(state) &&
                string.Equals(previous.TimerPhase, state.TimerPhase, StringComparison.Ordinal) &&
                previous.LocalChampionId == state.LocalChampionId && previous.LocalPickActionId == state.LocalPickActionId &&
                DateTime.UtcNow - previous.ObservedAtUtc < TimeSpan.FromMilliseconds(400))
            {
                state.SubsetChampionIds.AddRange(previous.SubsetChampionIds);
                state.PickableChampionIds.AddRange(previous.PickableChampionIds);
                state.PickableKnown = previous.PickableKnown;
                return state;
            }
            if (state.IsSubsetPhase)
                ReadQuickPickIds(await _client.TryGetBytesAsync(SubsetChampionListPath, token).ConfigureAwait(false),
                    state.SubsetChampionIds);
            state.PickableKnown = ReadQuickPickIds(
                await _client.TryGetBytesAsync(PickableChampionIdsPath, token).ConfigureAwait(false), state.PickableChampionIds);
            if (_session != null && (state.ClientSession == null ||
                !LeagueEncounterReplayService.SessionMatches(state.ClientSession, _session())))
            {
                _quickPickOptions = null;
                return new LeagueBenchQuickPickState();
            }
            state.ObservedAtUtc = DateTime.UtcNow;
            _quickPickOptions = state;
            return state;
        }

        private static bool ReadQuickPickIds(byte[] bytes, ICollection<int> ids)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 65536) return false;
            try
            {
                var parsed = new JavaScriptSerializer { MaxJsonLength = 65536 }
                    .DeserializeObject(Encoding.UTF8.GetString(bytes)) as object[];
                if (parsed == null) return false;
                var ordered = new List<int>();
                var unique = new HashSet<int>();
                foreach (var item in parsed)
                {
                    int id;
                    if (item == null || !int.TryParse(Convert.ToString(item), out id) || id <= 0 || id > 10000)
                        return false;
                    if (unique.Add(id)) ordered.Add(id);
                }
                foreach (var id in ordered) ids.Add(id);
                return true;
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        internal const string LocalMasteryPath = "/lol-champion-mastery/v1/local-player/champion-mastery";

        internal Task<byte[]> ReadTeamBoostAsync(LeagueBenchQuickPickState expected, CancellationToken token) =>
            ReadScopedQuickPickDataAsync("/lol-champ-select/v1/team-boost", expected, token);

        internal Task<byte[]> ReadTeamBoostWalletAsync(LeagueBenchQuickPickState expected, CancellationToken token) =>
            ReadScopedQuickPickDataAsync("/lol-inventory/v1/wallet/RP", expected, token);

        internal Task<byte[]> ReadLocalMasteryAsync(LeagueBenchQuickPickState expected, CancellationToken token)
        {
            return ReadScopedQuickPickDataAsync(LocalMasteryPath, expected, token);
        }

        internal Task<byte[]> ReadDraftSwapAsync(LeagueDraftSwapKind kind, LeagueBenchQuickPickState expected, CancellationToken token)
        {
            return ReadScopedQuickPickDataAsync(LeagueBenchSwapWriteApiClient.OngoingSwapPath(kind), expected, token);
        }

        internal Task<byte[]> ReadDraftSwapSlotAsync(int slot, LeagueBenchQuickPickState expected, CancellationToken token)
        {
            if (expected == null || slot < 0 || slot >= LeagueDraftSwapSlot.SlotCount ||
                !expected.Players.Any(row => row.Side == "ally" && row.CellId == slot))
                return Task.FromResult<byte[]>(null);
            return ReadScopedQuickPickDataAsync("/lol-champ-select/v1/summoners/" +
                slot.ToString(System.Globalization.CultureInfo.InvariantCulture), expected, token);
        }

        private async Task<byte[]> ReadScopedQuickPickDataAsync(string path, LeagueBenchQuickPickState expected, CancellationToken token)
        {
            if (string.IsNullOrEmpty(path) || expected == null || expected.ClientSession == null) return null;
            await _requestGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (!IsQuickPickClientCurrent(expected)) return null;
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(2));
                    try
                    {
                        var bytes = await _client.TryGetBytesAsync(path, timeout.Token).ConfigureAwait(false);
                        token.ThrowIfCancellationRequested();
                        return !timeout.IsCancellationRequested && IsQuickPickClientCurrent(expected) ? bytes : null;
                    }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
                }
            }
            finally { _requestGate.Release(); }
        }

        internal bool IsQuickPickClientCurrent(LeagueBenchQuickPickState state)
        {
            if (state == null) return false;
            if (_session == null) return true; // deterministic fixture / local read-only service
            var current = _session();
            return state.ClientSession != null && current != null &&
                LeagueEncounterReplayService.SessionMatches(state.ClientSession, current);
        }

        /// <summary>
        /// Loads a local LCU champion portrait only after that champion is actually visible on the
        /// bench. Bytes are cached for the lifetime of the Live service; there is no external image
        /// request or background prefetch.
        /// </summary>
        public async Task<byte[]> LoadChampionIconAsync(int championId, CancellationToken cancellationToken)
        {
            if (championId <= 0) return null;

            byte[] cached;
            lock (_iconCacheSync)
            {
                if (_championIconCache.TryGetValue(championId, out cached)) return cached;
            }

            await _requestGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                lock (_iconCacheSync)
                {
                    if (_championIconCache.TryGetValue(championId, out cached)) return cached;
                }

                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(2));
                    var bytes = await _client.TryGetBytesAsync(
                        ChampionIconPathPrefix + championId + ".png",
                        timeout.Token).ConfigureAwait(false);
                    if (bytes == null || bytes.Length == 0 || bytes.Length > 2 * 1024 * 1024) return null;

                    lock (_iconCacheSync) _championIconCache[championId] = bytes;
                    return bytes;
                }
            }
            finally
            {
                _requestGate.Release();
            }
        }

        internal void ApplyChampSelect(LeagueLiveSnapshot snapshot, byte[] bytes)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            var data = ParseObject(bytes);
            if (data == null) return;

            snapshot.GameId = ReadLong(data, "gameId");
            snapshot.QueueId = ReadInt(data, "queueId");
            snapshot.SelectionId = ReadString(data, "id");
            snapshot.GameMode = FirstNonEmpty(ReadString(data, "gameMode"), ReadString(data, "gameModeName"));
            snapshot.LocalPlayerCellId = ReadCellId(data, "localPlayerCellId");

            var timer = ReadDictionary(data, "timer");
            snapshot.TimerPhase = ReadString(timer, "phase");
            snapshot.TimerMillisecondsLeft = ReadInt(timer, "adjustedTimeLeftInPhase");
            var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            long remaining;
            if (LeagueAutoSelectContext.TryGetFiniteRemaining(timer, nowMs, out remaining))
                snapshot.LoadoutDeadlineUtcMs = nowMs + remaining;

            var bans = ReadDictionary(data, "bans");
            AppendInts(snapshot.AllyBans, ReadValue(bans, "myTeamBans"));
            AppendInts(snapshot.EnemyBans, ReadValue(bans, "theirTeamBans"));

            snapshot.BenchEnabled = ReadBool(data, "benchEnabled");
            snapshot.BenchSwapRoute = ResolveBenchSwapRoute(data);
            RememberBenchSwapRoute(snapshot.BenchSwapRoute);
            AppendBenchChampionIds(snapshot.BenchChampionIds, data);

            AppendChampSelectTeam(snapshot, ReadValue(data, "myTeam"), "ally");
            AppendChampSelectTeam(snapshot, ReadValue(data, "theirTeam"), "enemy");
            ApplyLocalAction(snapshot, ReadValue(data, "actions"));
            _lastDraftPuuid = snapshot.Players.FirstOrDefault(row => row.IsLocalPlayer &&
                LeagueSgpMatchHistoryApiClient.SafePuuid(row.PuuId))?.PuuId;
        }

        internal LeagueBenchQuickPickState ParseBenchState(byte[] bytes)
        {
            var state = ParseBenchPayload(bytes);
            if (state.SessionAvailable) RememberBenchSwapRoute(state.SwapRoute);
            return state;
        }

        // The phase-owned automatic selector can project an already-read session without
        // introducing a second League Live service, read loop or session owner.
        internal static LeagueBenchQuickPickState ParseBenchPayload(byte[] bytes)
        {
            var stamp = Stopwatch.GetTimestamp();
            var observedEpoch = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var state = new LeagueBenchQuickPickState();
            if (bytes == null || bytes.Length == 0 || bytes.Length > 2 * 1024 * 1024) return state;
            Dictionary<string, object> data;
            try
            {
                data = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }
                    .DeserializeObject(new UTF8Encoding(false, true).GetString(bytes)) as Dictionary<string, object>;
            }
            catch (ArgumentException) { return state; }
            catch (InvalidOperationException) { return state; }
            if (data == null) return state;

            state.SessionAvailable = true;
            state.ShowQuitButton = ReadValue(data, "showQuitButton") is bool && (bool)ReadValue(data, "showQuitButton");
            var rerolls = ReadValue(data, "rerollsRemaining");
            if (rerolls is int && (int)rerolls >= 0) state.RerollsRemaining = (int)rerolls;
            var rerollsDisabled = ReadValue(data, "rerollsDisabled");
            if (rerollsDisabled is bool) state.RerollsDisabled = (bool)rerollsDisabled;
            state.BenchEnabled = ReadBool(data, "benchEnabled");
            state.AllowsSubsetChampionPicks = ReadBool(data, "allowSubsetChampionPicks");
            state.AllowsTeamBoost = ReadValue(data, "allowBattleBoost") is bool canBoost && canBoost;
            state.GameId = ReadLong(data, "gameId");
            state.SelectionId = ReadString(data, "id");
            state.AutoSelectGroup = ReadString(data, "autoSelectGroup");
            state.AutoSelectContext = ReadString(data, "autoSelectContext");
            state.QueueId = ReadInt(data, "queueId");
            state.GameMode = FirstNonEmpty(ReadString(data, "gameMode"), ReadString(data, "gameModeName"));
            state.LocalPlayerCellId = ReadCellId(data, "localPlayerCellId");
            state.DraftSwapLocalCellKnown = ReadValue(data, "localPlayerCellId") is int && state.LocalPlayerCellId >= 0;
            state.SwapRoute = ResolveBenchSwapRoute(data);
            AppendBenchChampionIds(state.ChampionIds, data);

            var timer = ReadDictionary(data, "timer");
            state.TimerPhase = ReadString(timer, "phase");
            state.TimerMillisecondsLeft = ReadInt(timer, "adjustedTimeLeftInPhase");
            long mutationRemaining;
            if (LeagueAutoSelectContext.TryGetFiniteRemaining(timer, observedEpoch, out mutationRemaining))
                state.DraftMutationDeadlineUtcMs = observedEpoch + mutationRemaining;
            state.TimerPayloadPresent = data.ContainsKey("timer");
            state.TimerActionSetsPresent = data.ContainsKey("actions");
            if (state.TimerPhase == "BAN_PICK" || !state.TimerPayloadPresent)
                state.TimerActionSet = ParseTimerActionSet(ReadValue(data, "actions"));
            var infinite = ReadValue(timer, "isInfinite");
            if (infinite == null || infinite is bool && !(bool)infinite)
                state.TimerSample = LeagueChampSelectTimerSample.Create(state.TimerPhase,
                    ReadValue(timer, "adjustedTimeLeftInPhase"), ReadValue(timer, "internalNowInEpochMs"),
                    observedEpoch, stamp);
            if (state.IsSubsetPhase && state.LocalPlayerCellId >= 0)
            {
                foreach (var group in EnumerateValues(ReadValue(data, "actions")))
                {
                    foreach (var action in EnumerateDictionaries(group))
                    {
                        int actor, actionId;
                        if (!int.TryParse(ReadString(action, "actorCellId"), out actor) ||
                            actor != state.LocalPlayerCellId ||
                            !string.Equals(ReadString(action, "type"), "pick", StringComparison.Ordinal) ||
                            ReadBool(action, "completed") || !ReadBool(action, "isInProgress") ||
                            !int.TryParse(ReadString(action, "id"), out actionId) || actionId < 0) continue;
                        state.LocalPickActionId = actionId;
                        break;
                    }
                    if (state.LocalPickActionId.HasValue) break;
                }
            }

            var bans = ReadDictionary(data, "bans");
            AppendInts(state.AllyBans, ReadValue(bans, "myTeamBans"));
            AppendInts(state.EnemyBans, ReadValue(bans, "theirTeamBans"));

            // Reuse the same parser as League Live so the compact quick state can project draft
            // context without a second ChampSelect GET or a second Gameflow owner.
            var projected = new LeagueLiveSnapshot { LocalPlayerCellId = state.LocalPlayerCellId };
            AppendChampSelectTeam(projected, ReadValue(data, "myTeam"), "ally");
            AppendChampSelectTeam(projected, ReadValue(data, "theirTeam"), "enemy");
            foreach (var member in projected.Players) state.Players.Add(member);

            foreach (var member in state.Players)
            {
                if (!member.IsLocalPlayer) continue;
                state.LocalChampionId = member.ChampionId;
                break;
            }
            return state;
        }

        internal void ApplyLobby(LeagueLiveSnapshot snapshot, byte[] bytes)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            var data = ParseObject(bytes);
            var config = ReadDictionary(data, "gameConfig");
            if (config == null) return;
            snapshot.QueueId = ReadInt(config, "queueId");
            snapshot.GameMode = ReadString(config, "gameMode");
            foreach (var member in EnumerateDictionaries(ReadValue(data, "members")))
            {
                if (ReadBool(member, "isBot") || ReadBool(member, "isSpectator")) continue;
                snapshot.Players.Add(new LeagueLivePlayerRow
                {
                    Side = "ally",
                    PuuId = ReadString(member, "puuid"),
                    SummonerId = ReadLong(member, "summonerId"),
                    DisplayName = ReadString(member, "summonerName"),
                    Position = ReadString(member, "firstPositionPreference")
                });
                if (snapshot.Players.Count > 20) return;
            }
        }

        internal void ApplyCurrentGame(LeagueLiveSnapshot snapshot, byte[] bytes)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            var data = ParseObject(bytes);
            if (data == null) return;

            var phase = ReadString(data, "phase");
            if (!string.IsNullOrWhiteSpace(phase)) snapshot.Phase = phase;

            var map = ReadDictionary(data, "map");
            snapshot.MapId = ReadInt(map, "id");
            snapshot.MapName = FirstNonEmpty(ReadString(map, "name"), ReadString(map, "mapStringId"));
            snapshot.GameMode = FirstNonEmpty(ReadString(map, "gameModeName"), ReadString(map, "gameMode"));

            var gameData = ReadDictionary(data, "gameData");
            snapshot.GameId = ReadLong(gameData, "gameId");
            var queue = ReadDictionary(gameData, "queue");
            snapshot.QueueId = ReadInt(queue, "id");
            snapshot.QueueName = FirstNonEmpty(ReadString(queue, "name"), ReadString(queue, "shortName"));
            snapshot.QueueType = ReadString(queue, "type");
            snapshot.GameflowMode = FirstNonEmpty(ReadString(map, "gameMode"), ReadString(queue, "gameMode"));
            if (string.IsNullOrWhiteSpace(snapshot.GameMode))
                snapshot.GameMode = FirstNonEmpty(ReadString(queue, "gameMode"), ReadString(gameData, "gameName"));

            AppendCurrentGameTeam(snapshot, ReadValue(gameData, "teamOne"), "team-1");
            AppendCurrentGameTeam(snapshot, ReadValue(gameData, "teamTwo"), "team-2");
        }

        private static void AppendChampSelectTeam(LeagueLiveSnapshot snapshot, object value, string side)
        {
            foreach (var member in EnumerateDictionaries(value))
            {
                var cellId = ReadCellId(member, "cellId");
                snapshot.Players.Add(new LeagueLivePlayerRow
                {
                    Side = side,
                    CellId = cellId,
                    IsLocalPlayer = side == "ally" && cellId >= 0 && cellId == snapshot.LocalPlayerCellId,
                    GameName = ReadString(member, "gameName"),
                    TagLine = ReadString(member, "tagLine"),
                    DisplayName = FirstNonEmpty(ReadString(member, "playerAlias"), ReadString(member, "internalName")),
                    PuuId = ReadString(member, "puuid"),
                    SummonerId = ReadLong(member, "summonerId"),
                    DraftSwapPuuid = ReadValue(member, "puuid") as string,
                    DraftSwapSummonerId = LeagueDraftSwapSlot.PositiveId(ReadValue(member, "summonerId")),
                    DraftSwapCellKnown = ReadValue(member, "cellId") is int && cellId >= 0,
                    ObfuscatedPuuid = ReadValue(member, "obfuscatedPuuid") as string,
                    ObfuscatedSummonerId = LeagueDraftSwapSlot.PositiveId(ReadValue(member, "obfuscatedSummonerId")),
                    Position = ReadString(member, "assignedPosition"),
                    ChampionId = ReadInt(member, "championId"),
                    ChampionPickIntent = ReadInt(member, "championPickIntent"),
                    Spell1Id = ReadInt(member, "spell1Id"),
                    Spell2Id = ReadInt(member, "spell2Id")
                });
            }
        }

        private void AppendCurrentGameTeam(LeagueLiveSnapshot snapshot, object value, string side)
        {
            foreach (var member in EnumerateDictionaries(value))
            {
                var puuid = ReadString(member, "puuid");
                snapshot.Players.Add(new LeagueLivePlayerRow
                {
                    Side = side, CellId = -1,
                    PuuId = puuid,
                    SummonerId = ReadLong(member, "summonerId"),
                    DisplayName = FirstNonEmpty(ReadString(member, "summonerName"), ReadString(member, "summonerInternalName")),
                    GameName = ReadValue(member, "gameName") as string,
                    TagLine = ReadValue(member, "tagLine") as string,
                    InternalName = ReadValue(member, "summonerInternalName") as string,
                    Position = ReadString(member, "selectedPosition"),
                    Role = ReadString(member, "selectedRole"),
                    ChampionId = ReadInt(member, "championId")
                });
            }
        }

        private static void ApplyLocalAction(LeagueLiveSnapshot snapshot, object actionsValue)
        {
            foreach (var group in EnumerateValues(actionsValue))
            {
                foreach (var action in EnumerateDictionaries(group))
                {
                    if (ReadInt(action, "actorCellId") != snapshot.LocalPlayerCellId) continue;
                    if (!ReadBool(action, "isInProgress")) continue;
                    snapshot.LocalActionType = ReadString(action, "type");
                    snapshot.LocalActionChampionId = ReadInt(action, "championId");
                    return;
                }
            }
        }

        private void RememberBenchSwapRoute(LeagueBenchSwapRoute route)
        {
            Volatile.Write(ref _lastBenchSwapRoute, (int)route);
        }

        private static LeagueBenchSwapRoute ResolveBenchSwapRoute(Dictionary<string, object> source)
        {
            object value;
            if (source != null && source.TryGetValue("isLegacyChampSelect", out value))
            {
                bool isLegacy;
                if (value != null && bool.TryParse(Convert.ToString(value), out isLegacy))
                    return isLegacy ? LeagueBenchSwapRoute.Legacy : LeagueBenchSwapRoute.TeamBuilder;
            }
            return LeagueBenchSwapRoute.Legacy;
        }

        private static void AppendBenchChampionIds(ICollection<int> target, Dictionary<string, object> source)
        {
            if (target == null || source == null) return;
            var seen = new HashSet<int>(target);

            foreach (var benchChampion in EnumerateDictionaries(ReadValue(source, "benchChampions")))
            {
                var championId = ReadInt(benchChampion, "championId");
                if (championId > 0 && seen.Add(championId)) target.Add(championId);
            }

            foreach (var value in EnumerateValues(ReadValue(source, "benchChampionIds")))
            {
                int championId;
                if (value != null && int.TryParse(Convert.ToString(value), out championId) && championId > 0 && seen.Add(championId))
                    target.Add(championId);
            }
        }

        private Dictionary<string, object> ParseObject(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return null;
            try { return _json.DeserializeObject(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>; }
            catch { return null; }
        }

        private static object ReadValue(Dictionary<string, object> source, string key)
        {
            object value;
            return source != null && source.TryGetValue(key, out value) ? value : null;
        }

        private static Dictionary<string, object> ReadDictionary(Dictionary<string, object> source, string key)
        {
            return ReadValue(source, key) as Dictionary<string, object>;
        }

        private static string ReadString(Dictionary<string, object> source, string key)
        {
            var value = ReadValue(source, key);
            return value == null ? null : Convert.ToString(value);
        }

        private static int ReadCellId(Dictionary<string, object> source, string key)
        {
            int id;
            return int.TryParse(ReadString(source, key), out id) && id >= 0 ? id : -1;
        }

        private static int ReadInt(Dictionary<string, object> source, string key)
        {
            var value = ReadValue(source, key);
            int result;
            return value != null && int.TryParse(Convert.ToString(value), out result) ? result : 0;
        }

        private static long ReadLong(Dictionary<string, object> source, string key)
        {
            var value = ReadValue(source, key);
            long result;
            return value != null && long.TryParse(Convert.ToString(value), out result) ? result : 0L;
        }

        private static bool ReadBool(Dictionary<string, object> source, string key)
        {
            var value = ReadValue(source, key);
            bool result;
            return value != null && bool.TryParse(Convert.ToString(value), out result) && result;
        }

        private static IEnumerable<object> EnumerateValues(object value)
        {
            if (value == null) yield break;
            var array = value as object[];
            if (array != null)
            {
                foreach (var item in array) yield return item;
                yield break;
            }
            var list = value as ArrayList;
            if (list != null)
            {
                foreach (var item in list) yield return item;
            }
        }

        internal static LeagueChampSelectActionSetSample ParseTimerActionSet(object value)
        {
            if (!(value is object[]) && !(value is ArrayList)) return null;
            var groups = EnumerateValues(value).Take(65).ToArray();
            if (groups.Length == 0 || groups.Length > 64) return null;
            var allIds = new HashSet<int>();
            var prefix = new List<string>();
            var found = false;
            foreach (var group in groups)
            {
                if (!(group is object[]) && !(group is ArrayList)) return null;
                var rows = EnumerateValues(group).Take(17).ToArray();
                if (rows.Length > 16) return null;
                var ids = new List<int>();
                var allCompleted = true;
                foreach (var row in rows)
                {
                    var action = row as Dictionary<string, object>;
                    var id = ReadValue(action, "id");
                    var completed = ReadValue(action, "completed");
                    if (!(id is int) || (int)id < 0 || !(completed is bool) || !allIds.Add((int)id) || allIds.Count > 256)
                        return null;
                    ids.Add((int)id);
                    allCompleted &= (bool)completed;
                }
                if (!found)
                {
                    prefix.Add(string.Join(",", ids.OrderBy(x => x)));
                    if (ids.Count > 0 && !allCompleted) found = true;
                }
            }
            return found ? new LeagueChampSelectActionSetSample(prefix) : null;
        }

        private static IEnumerable<Dictionary<string, object>> EnumerateDictionaries(object value)
        {
            foreach (var item in EnumerateValues(value))
            {
                var dictionary = item as Dictionary<string, object>;
                if (dictionary != null) yield return dictionary;
            }
        }

        private static void AppendInts(ICollection<int> target, object value)
        {
            foreach (var item in EnumerateValues(value))
            {
                int parsed;
                if (item != null && int.TryParse(Convert.ToString(item), out parsed) && parsed > 0) target.Add(parsed);
            }
        }

        private static string FirstNonEmpty(string first, string second)
        {
            return string.IsNullOrWhiteSpace(first) ? second : first;
        }
    }
}
