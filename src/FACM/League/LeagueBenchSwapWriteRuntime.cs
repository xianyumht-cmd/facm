using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Text;
using System.Web.Script.Serialization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace FACM.League
{
    /// <summary>
    /// Dedicated minimal writer for the ARAM / ARAM Mayhem bench.
    /// Callers provide only a champion id plus the already-observed Champ Select route; the
    /// transport still constructs the endpoint itself and cannot be reused for arbitrary writes.
    /// </summary>
    internal interface ILeagueBenchSwapWriteApi
    {
        Task<LeagueClientWriteResponse> TrySwapAsync(
            int championId,
            LeagueBenchSwapRoute route,
            CancellationToken cancellationToken);
    }

    internal interface ILeagueChampionTradeWriteApi
    {
        Task<LeagueClientWriteResponse> TryAnswerAsync(
            int tradeId, bool accept, CancellationToken cancellationToken);
    }

    internal interface ILeagueScopedBenchSwapWriteApi
    {
        Task<LeagueClientWriteResponse> TrySwapAsync(int championId, LeagueBenchSwapRoute route,
            LeagueClientSession expected, CancellationToken token);
    }

    // Both consumers receive the same writer from LeagueClientModule. Weak ownership
    // keeps arbitration bound to that writer's lifetime, not to the process.
    internal sealed class LeagueDraftSwapArbiter
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, LeagueDraftSwapArbiter> Owners =
            new System.Runtime.CompilerServices.ConditionalWeakTable<object, LeagueDraftSwapArbiter>();
        internal static LeagueDraftSwapArbiter For(object writer) =>
            writer == null ? new LeagueDraftSwapArbiter() : Owners.GetValue(writer, _ => new LeagueDraftSwapArbiter());

        internal readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
        private LeagueBenchQuickPickState _draft;
        private readonly Dictionary<int, object> _answers = new Dictionary<int, object>();
        private readonly HashSet<int> _retry = new HashSet<int>();
        private readonly HashSet<int> _retryGranted = new HashSet<int>();
        private readonly Dictionary<int, string> _answerIdentity = new Dictionary<int, string>();
        private long _manualRevision;
        internal long ManualRevision => Interlocked.Read(ref _manualRevision);
        internal void MarkManualMutation() => Interlocked.Increment(ref _manualRevision);
        internal bool HasTrackedAnswers => _answers.Count != 0;
        private readonly HashSet<int> _resolved = new HashSet<int>();

        // Called only under Gate. An incomplete read is not a new draft.
        private bool Bind(LeagueBenchQuickPickState state)
        {
            if (state == null || !state.SessionAvailable || state.ClientSession == null ||
                (state.GameId <= 0 && string.IsNullOrEmpty(state.SelectionId))) return false;
            if (_draft == null || !_draft.SameDraft(state))
            {
                if (_draft != null &&
                    LeagueEncounterReplayService.SessionMatches(_draft.ClientSession, state.ClientSession) &&
                    !(_draft.GameId > 0 && state.GameId > 0 && _draft.GameId != state.GameId) &&
                    !(!string.IsNullOrEmpty(_draft.SelectionId) && !string.IsNullOrEmpty(state.SelectionId) &&
                        !string.Equals(_draft.SelectionId, state.SelectionId, StringComparison.Ordinal))) return false;
                _draft = new LeagueBenchQuickPickState { SessionAvailable = true, ClientSession = state.ClientSession,
                    GameId = state.GameId, SelectionId = state.SelectionId, QueueId = state.QueueId,
                    LocalPlayerCellId = state.LocalPlayerCellId };
                _answers.Clear();
                _retry.Clear();
                _retryGranted.Clear();
                _answerIdentity.Clear();
                _resolved.Clear();
            }
            else
            {
                if (_draft.GameId <= 0) _draft.GameId = state.GameId;
                if (string.IsNullOrEmpty(_draft.SelectionId)) _draft.SelectionId = state.SelectionId;
            }
            return true;
        }

        internal bool TryClaimAnswer(LeagueBenchQuickPickState state, int id, object actor, bool allowRetry,
            int requestedChampion = 0, bool accept = false)
        {
            if (id <= 0 || actor == null || !Bind(state)) return false;
            var identity = requestedChampion.ToString(CultureInfo.InvariantCulture) + ":" + accept;
            object previous;
            if (_answers.TryGetValue(id, out previous))
                return allowRetry && ReferenceEquals(previous, actor) && _answerIdentity[id] == identity && _retry.Remove(id);
            if (_answers.Count >= 128) return false;
            _answers.Add(id, actor);
            _answerIdentity.Add(id, identity);
            return true;
        }

        internal void AllowServerRetry(LeagueBenchQuickPickState state, int id, object actor, LeagueClientWriteResponse response)
        {
            object previous;
            if (response != null && response.StatusCode >= 500 && Bind(state) &&
                _answers.TryGetValue(id, out previous) && ReferenceEquals(previous, actor) &&
                !_resolved.Contains(id) && _retryGranted.Add(id))
                _retry.Add(id);
        }

        internal void ObserveResolved(LeagueBenchQuickPickState state, int id)
        {
            if (Bind(state) && _answers.ContainsKey(id))
            {
                _resolved.Add(id);
                _retry.Remove(id);
            }
        }

        internal void ObserveEmpty(LeagueBenchQuickPickState state)
        {
            if (!Bind(state)) return;
            foreach (var id in _resolved)
            {
                _answers.Remove(id);
                _retry.Remove(id);
                _retryGranted.Remove(id);
                _answerIdentity.Remove(id);
            }
            _resolved.Clear();
        }
    }

    internal enum LeagueDraftSwapKind { Champion, Position, PickOrder }
    internal enum LeagueDraftSwapAction { Accept, Decline, Cancel, Clear, Request }

    internal interface ILeagueDraftSwapWriteApi
    {
        Task<LeagueClientWriteResponse> TryHandleSwapAsync(LeagueDraftSwapKind kind, int id,
            LeagueDraftSwapAction action, LeagueClientSession expected, CancellationToken token);
    }

    internal interface ILeagueAramRerollWriteApi
    {
        Task<LeagueClientWriteResponse> TryRerollAsync(LeagueClientSession expected, CancellationToken token);
    }

    internal sealed class LeagueDraftSwapObservation
    {
        internal LeagueDraftSwapKind Kind { get; private set; }
        internal int Id { get; private set; }
        internal string State { get; private set; }
        internal bool LocalInitiated { get; private set; }
        internal int RequestedChampionId { get; private set; }
        internal int TargetCellId { get; private set; } = -1;
        internal string TargetIdentity { get; private set; }
        internal string TargetName { get; private set; }
        internal int RequestorIndex { get; private set; } = -1;
        internal int ResponderIndex { get; private set; } = -1;
        internal long MenuEpoch { get; set; }
        internal bool IsProposal { get { return State == "AVAILABLE" && TargetCellId >= 0 &&
            !string.IsNullOrEmpty(TargetIdentity); } }
        internal bool CanAnswer { get { return State == "RECEIVED" && !LocalInitiated; } }
        internal bool CanCancel { get { return State == "SENT" && LocalInitiated; } }
        internal bool CanClear
        {
            get { return State == "ACCEPTED" || State == "DECLINED" || State == "CANCELLED" ||
                State == "CANCELED" || State == "BUSY"; }
        }

        internal bool Allows(LeagueDraftSwapAction action)
        {
            if (action == LeagueDraftSwapAction.Request) return IsProposal;
            if (action == LeagueDraftSwapAction.Clear) return CanClear;
            if (action == LeagueDraftSwapAction.Cancel) return CanCancel;
            if (action == LeagueDraftSwapAction.Decline) return CanAnswer;
            return action == LeagueDraftSwapAction.Accept && CanAnswer &&
                (Kind != LeagueDraftSwapKind.Champion || RequestedChampionId > 0);
        }

        internal bool SameRequest(LeagueDraftSwapObservation other)
        {
            return other != null && Kind == other.Kind && Id == other.Id && State == other.State &&
                LocalInitiated == other.LocalInitiated && RequestedChampionId == other.RequestedChampionId &&
                TargetCellId == other.TargetCellId && TargetIdentity == other.TargetIdentity &&
                RequestorIndex == other.RequestorIndex && ResponderIndex == other.ResponderIndex;
        }

        internal static LeagueDraftSwapObservation Parse(byte[] bytes, LeagueDraftSwapKind kind)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 32768) return null;
            try
            {
                var root = new System.Web.Script.Serialization.JavaScriptSerializer()
                    .DeserializeObject(new System.Text.UTF8Encoding(false, true).GetString(bytes)) as Dictionary<string, object>;
                object id, type, state, local, champion;
                var expectedType = kind == LeagueDraftSwapKind.Champion ? "CHAMPION" :
                    kind == LeagueDraftSwapKind.Position ? "POSITION" :
                    kind == LeagueDraftSwapKind.PickOrder ? "PICK_ORDER" : "";
                if (root == null || expectedType.Length == 0 ||
                    !root.TryGetValue("id", out id) || !(id is int) || (int)id <= 0 ||
                    !root.TryGetValue("type", out type) || !string.Equals(type as string, expectedType, StringComparison.Ordinal) ||
                    !root.TryGetValue("state", out state) || !(state is string) ||
                    !root.TryGetValue("initiatedByLocalPlayer", out local) || !(local is bool)) return null;
                root.TryGetValue("requesterChampionId", out champion);
                object requestor, responder;
                root.TryGetValue("requestorIndex", out requestor);
                root.TryGetValue("responderIndex", out responder);
                return new LeagueDraftSwapObservation { Kind = kind, Id = (int)id, State = (string)state,
                    LocalInitiated = (bool)local, RequestedChampionId = champion is int ? (int)champion : 0,
                    RequestorIndex = requestor is int ? (int)requestor : -1,
                    ResponderIndex = responder is int ? (int)responder : -1 };
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        internal static LeagueDraftSwapObservation Proposal(LeagueDraftSwapKind kind, int id, LeagueLivePlayerRow target)
        {
            return new LeagueDraftSwapObservation
            {
                Kind = kind, Id = id, State = "AVAILABLE",
                TargetCellId = target.CellId, TargetIdentity = LeagueDraftSwapSlot.Identity(target),
                TargetName = target.AccountName, RequestedChampionId = kind == LeagueDraftSwapKind.Champion ? target.ChampionId : 0
            };
        }

        internal bool MatchesTarget(LeagueLivePlayerRow target)
        {
            return IsProposal && target != null && target.CellId == TargetCellId &&
                TargetIdentity == LeagueDraftSwapSlot.Identity(target) &&
                (Kind != LeagueDraftSwapKind.Champion || target.ChampionId == RequestedChampionId);
        }

        internal bool ConfirmsProposal(byte[] bytes, int localCell)
        {
            var observed = Parse(bytes, Kind);
            return IsProposal && observed != null && observed.Id == Id && observed.LocalInitiated &&
                observed.State == "SENT" && observed.RequestorIndex == localCell &&
                observed.ResponderIndex == TargetCellId;
        }

        internal static bool IsExplicitlyEmpty(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 32768) return false;
            try
            {
                // The original binding assigns a null notification as no active swap.
                // Only an explicit successful JSON body counts; missing bytes do not.
                var json = new UTF8Encoding(false, true).GetString(bytes);
                if (string.Equals(json.Trim(), "null", StringComparison.Ordinal)) return true;
                var root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
                return root != null && root.Count == 0;
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        internal static bool Confirms(byte[] bytes, LeagueDraftSwapKind kind, int id, LeagueDraftSwapAction action)
        {
            if (id <= 0) return false;
            if (action == LeagueDraftSwapAction.Clear)
                return IsExplicitlyEmpty(bytes);
            var result = Parse(bytes, kind);
            if (result == null || result.Id != id) return false;
            switch (action)
            {
                case LeagueDraftSwapAction.Accept: return result.State == "ACCEPTED";
                case LeagueDraftSwapAction.Decline: return result.State == "DECLINED";
                case LeagueDraftSwapAction.Cancel: return result.State == "CANCELLED" || result.State == "CANCELED";
                default: return false;
            }
        }
    }

    // The source subscribes to /v1/summoners/{slot}; its show* flags and swap IDs
    // belong to that slot resource, not to an inferred champion or roster index.
    internal sealed class LeagueDraftSwapSlot
    {
        internal const int SlotCount = 18;
        internal bool? DonePicking { get; private set; }
        internal int TradeId { get; private set; }
        internal int PositionSwapId { get; private set; }
        internal int PickOrderSwapId { get; private set; }

        private static string SafeAlias(string value)
        {
            return !string.IsNullOrWhiteSpace(value) && value.Length <= 128 && !value.Any(char.IsControl) &&
                !string.Equals(value, "00000000-0000-0000-0000-000000000000", StringComparison.OrdinalIgnoreCase)
                ? value : null;
        }

        internal static string[] Aliases(LeagueLivePlayerRow row)
        {
            if (row == null) return Array.Empty<string>();
            var aliases = new List<string>();
            var puuid = SafeAlias(row.DraftSwapPuuid);
            var hidden = SafeAlias(row.ObfuscatedPuuid);
            if (puuid != null) aliases.Add("puuid:" + puuid);
            if (hidden != null) aliases.Add("obfuscatedPuuid:" + hidden);
            if (row.DraftSwapSummonerId > 0) aliases.Add("summonerId:" + row.DraftSwapSummonerId.ToString(CultureInfo.InvariantCulture));
            if (row.ObfuscatedSummonerId > 0) aliases.Add("obfuscatedSummonerId:" + row.ObfuscatedSummonerId.ToString(CultureInfo.InvariantCulture));
            return aliases.ToArray();
        }

        internal static string Identity(LeagueLivePlayerRow row)
        {
            var aliases = Aliases(row);
            return aliases.Length == 0 ? null : string.Join("\n", aliases);
        }

        private static object Value(Dictionary<string, object> root, string key)
        {
            object value;
            return root.TryGetValue(key, out value) ? value : null;
        }

        internal static long PositiveId(object value)
        {
            long id = value is int ? (int)value : value is long ? (long)value : 0;
            return id > 0 ? id : 0;
        }

        private static bool True(Dictionary<string, object> root, string key)
        {
            return Value(root, key) is bool && (bool)Value(root, key);
        }

        private static int EligibleId(Dictionary<string, object> root, string flag, string field)
        {
            var value = Value(root, field);
            return True(root, flag) && value is int && (int)value > 0 ? (int)value : 0;
        }

        internal static LeagueDraftSwapSlot Parse(byte[] bytes, LeagueLivePlayerRow roster)
        {
            if (roster == null || roster.CellId < 0 || roster.CellId >= SlotCount ||
                bytes == null || bytes.Length == 0 || bytes.Length > 32768) return null;
            try
            {
                var root = new JavaScriptSerializer().DeserializeObject(new UTF8Encoding(false, true).GetString(bytes))
                    as Dictionary<string, object>;
                if (root == null || !roster.DraftSwapCellKnown ||
                    !(Value(root, "slotId") is int) || (int)Value(root, "slotId") != roster.CellId ||
                    !(Value(root, "isSelf") is bool) || (bool)Value(root, "isSelf") != roster.IsLocalPlayer ||
                    !True(root, "isHumanoid") || True(root, "isPlaceholder") || True(root, "isCustomBot") ||
                    (root.ContainsKey("isPlaceholder") && !(Value(root, "isPlaceholder") is bool)) ||
                    (root.ContainsKey("isCustomBot") && !(Value(root, "isCustomBot") is bool))) return null;
                var actual = new LeagueLivePlayerRow
                {
                    DraftSwapPuuid = Value(root, "puuid") as string,
                    ObfuscatedPuuid = Value(root, "obfuscatedPuuid") as string,
                    DraftSwapSummonerId = PositiveId(Value(root, "summonerId")),
                    ObfuscatedSummonerId = PositiveId(Value(root, "obfuscatedSummonerId"))
                };
                var expectedAliases = Aliases(roster);
                var actualAliases = Aliases(actual);
                if (!expectedAliases.Intersect(actualAliases, StringComparer.Ordinal).Any()) return null;
                // A shared alias must not hide a contradictory second identity.
                foreach (var expected in expectedAliases)
                {
                    var field = expected.Substring(0, expected.IndexOf(':') + 1);
                    if (actualAliases.Any(alias => alias.StartsWith(field, StringComparison.Ordinal) &&
                        !string.Equals(alias, expected, StringComparison.Ordinal))) return null;
                }
                var done = Value(root, "isDonePicking");
                return new LeagueDraftSwapSlot
                {
                    DonePicking = done is bool ? (bool?)done : null,
                    TradeId = EligibleId(root, "showTrades", "tradeId"),
                    PositionSwapId = EligibleId(root, "showPositionSwaps", "positionSwapId"),
                    PickOrderSwapId = EligibleId(root, "showSwaps", "swapId")
                };
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        internal IEnumerable<LeagueDraftSwapObservation> Choices(LeagueDraftSwapSlot local, LeagueLivePlayerRow target, string phase)
        {
            if (local == null || target == null || target.IsLocalPlayer) yield break;
            if (PositionSwapId > 0)
                yield return LeagueDraftSwapObservation.Proposal(LeagueDraftSwapKind.Position, PositionSwapId, target);
            if (TradeId > 0 && DonePicking == true && local.DonePicking == true && target.ChampionId > 0 &&
                (phase == "BAN_PICK" || phase == "FINALIZATION"))
                yield return LeagueDraftSwapObservation.Proposal(LeagueDraftSwapKind.Champion, TradeId, target);
            if (PickOrderSwapId > 0 && DonePicking == false && local.DonePicking == false &&
                (phase == "PLANNING" || phase == "BAN_PICK"))
                yield return LeagueDraftSwapObservation.Proposal(LeagueDraftSwapKind.PickOrder, PickOrderSwapId, target);
        }
    }

    internal sealed class LeagueBenchSwapWriteApiClient : ILeagueBenchSwapWriteApi, ILeagueScopedBenchSwapWriteApi, ILeagueChampionTradeWriteApi, ILeagueDraftSwapWriteApi, ILeagueAramRerollWriteApi, IDisposable
    {
        internal const string RerollPath = "/lol-champ-select/v1/session/my-selection/reroll";
        internal const string LegacySwapPathPrefix = "/lol-champ-select/v1/session/bench/swap/";
        internal const string TeamBuilderSwapPathPrefix = "/lol-lobby-team-builder/champ-select/v1/session/bench/swap/";
        internal const string ChampionTradePathPrefix = "/lol-champ-select/v1/session/champion-swaps/";

        private readonly LeagueClientSessionProvider _sessions;
        private readonly LeagueSessionHttpClientPool _clients = new LeagueSessionHttpClientPool();
        private bool _disposed;

        public LeagueBenchSwapWriteApiClient(LeagueClientSessionProvider sessions)
        {
            _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        }

        public Task<LeagueClientWriteResponse> TrySwapAsync(
            int championId,
            LeagueBenchSwapRoute route,
            CancellationToken cancellationToken)
        {
            if (!IsValidChampionIdForSmokeTest(championId))
                throw new ArgumentOutOfRangeException(nameof(championId), "Champion id must be positive.");

            return SendBodylessPostAsync(BuildPathForSmokeTest(championId, route), cancellationToken);
        }

        public Task<LeagueClientWriteResponse> TrySwapAsync(int championId, LeagueBenchSwapRoute route,
            LeagueClientSession expected, CancellationToken token)
        {
            if (championId <= 0 || expected == null) return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendBodylessPostAsync(BuildPathForSmokeTest(championId, route), token, expected);
        }

        internal static string OngoingSwapPath(LeagueDraftSwapKind kind)
        {
            switch (kind)
            {
                case LeagueDraftSwapKind.Champion: return "/lol-champ-select/v1/ongoing-champion-swap";
                case LeagueDraftSwapKind.Position: return "/lol-champ-select/v1/ongoing-position-swap";
                case LeagueDraftSwapKind.PickOrder: return "/lol-champ-select/v1/ongoing-pick-order-swap";
                default: return string.Empty;
            }
        }

        internal static string BuildDraftSwapPath(LeagueDraftSwapKind kind, int id, LeagueDraftSwapAction action)
        {
            if (id <= 0) return string.Empty;
            if (action == LeagueDraftSwapAction.Clear)
            {
                var ongoing = OngoingSwapPath(kind);
                return ongoing.Length == 0 ? string.Empty : ongoing + "/" +
                    id.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/clear";
            }
            string prefix;
            switch (kind)
            {
                case LeagueDraftSwapKind.Champion: prefix = ChampionTradePathPrefix; break;
                case LeagueDraftSwapKind.Position: prefix = "/lol-champ-select/v1/session/position-swaps/"; break;
                case LeagueDraftSwapKind.PickOrder: prefix = "/lol-champ-select/v1/session/pick-order-swaps/"; break;
                default: return string.Empty;
            }
            string suffix;
            switch (action)
            {
                case LeagueDraftSwapAction.Accept: suffix = "/accept"; break;
                case LeagueDraftSwapAction.Decline: suffix = "/decline"; break;
                case LeagueDraftSwapAction.Cancel: suffix = "/cancel"; break;
                case LeagueDraftSwapAction.Request: suffix = "/request"; break;
                default: return string.Empty;
            }
            return prefix + id.ToString(System.Globalization.CultureInfo.InvariantCulture) + suffix;
        }

        public Task<LeagueClientWriteResponse> TryHandleSwapAsync(LeagueDraftSwapKind kind, int id,
            LeagueDraftSwapAction action, LeagueClientSession expected, CancellationToken token)
        {
            var path = BuildDraftSwapPath(kind, id, action);
            if (expected == null || path.Length == 0) return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendBodylessPostAsync(path, token, expected);
        }

        public Task<LeagueClientWriteResponse> TryAnswerAsync(
            int tradeId, bool accept, CancellationToken cancellationToken)
        {
            if (tradeId <= 0) throw new ArgumentOutOfRangeException(nameof(tradeId));
            return SendBodylessPostAsync(BuildTradePathForSmokeTest(tradeId, accept), cancellationToken);
        }

        public Task<LeagueClientWriteResponse> TryRerollAsync(LeagueClientSession expected, CancellationToken token)
        {
            return expected == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                SendBodylessPostAsync(RerollPath, token, expected);
        }

        private async Task<LeagueClientWriteResponse> SendBodylessPostAsync(
            string path, CancellationToken cancellationToken, LeagueClientSession expected = null)
        {

            cancellationToken.ThrowIfCancellationRequested();
            var session = _sessions.GetSession();
            if (session == null || expected != null && !LeagueEncounterReplayService.SessionMatches(expected, session)) return null;

            LeagueSessionHttpClientPool.Lease lease;
            try
            {
                lease = _clients.Acquire(session);
            }
            catch (ObjectDisposedException)
            {
                return null;
            }

            using (lease)
            {
                try
                {
                    using (var request = new HttpRequestMessage(HttpMethod.Post, path))
                    using (var response = await lease.Client.SendAsync(
                        request,
                        HttpCompletionOption.ResponseHeadersRead,
                        cancellationToken).ConfigureAwait(false))
                    {
                        if (response.StatusCode == HttpStatusCode.Unauthorized ||
                            response.StatusCode == HttpStatusCode.Forbidden)
                            _sessions.Invalidate(session);

                        return new LeagueClientWriteResponse
                        {
                            StatusCode = (int)response.StatusCode,
                            Body = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false)
                        };
                    }
                }
                catch (OperationCanceledException)
                {
                    if (cancellationToken.IsCancellationRequested) throw;
                    _sessions.Invalidate(session);
                    return null;
                }
                catch (HttpRequestException)
                {
                    _sessions.Invalidate(session);
                    return null;
                }
                catch (ObjectDisposedException)
                {
                    return null;
                }
                catch
                {
                    _sessions.Invalidate(session);
                    return null;
                }
            }
        }

        internal static bool IsValidChampionIdForSmokeTest(int championId)
        {
            return championId > 0;
        }

        internal static string BuildPathForSmokeTest(int championId, LeagueBenchSwapRoute route)
        {
            if (championId <= 0) return string.Empty;
            return (route == LeagueBenchSwapRoute.TeamBuilder
                ? TeamBuilderSwapPathPrefix
                : LegacySwapPathPrefix) + championId;
        }

        internal static string BuildTradePathForSmokeTest(int tradeId, bool accept)
        {
            if (tradeId <= 0) return string.Empty;
            return ChampionTradePathPrefix + tradeId + (accept ? "/accept" : "/decline");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _clients.Dispose();
        }
    }
}
