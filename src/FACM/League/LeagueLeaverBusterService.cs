using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueLeaverBusterEntry
    {
        public string Type { get; set; }
        public string Reason { get; set; }
        public bool RemainingKnown { get; set; }
        public double PenaltySecondsRemaining { get; set; }
        public double PenaltySeconds { get; set; }
    }

    internal sealed class LeagueLeaverBusterStatus
    {
        public static readonly LeagueLeaverBusterStatus Unknown = new LeagueLeaverBusterStatus { Available = false };

        public bool Available { get; set; }
        public bool ScopeVerified { get; set; }
        public bool Incomplete { get; set; }
        public bool HasPenalty { get; set; }
        public double MaxSecondsRemaining { get; set; }
        public IReadOnlyList<LeagueLeaverBusterEntry> Entries { get; set; }

        public string Summary
        {
            get
            {
                if (!Available || (!ScopeVerified && !HasPenalty))
                    return UiTextRuntime.Text(UiTextKeys.LeagueQueueRestrictionUnknown);
                if (!ScopeVerified)
                    return UiTextRuntime.Text(UiTextKeys.LeagueQueueRestrictionUnscoped);
                if (!HasPenalty)
                    return UiTextRuntime.Text(UiTextKeys.LeagueQueueRestrictionClear);
                var total = (long)Math.Ceiling(MaxSecondsRemaining);
                var text = total > 0
                    ? LeagueQueueText.Format(UiTextKeys.LeagueQueueRestrictionTimed, total / 60, total % 60)
                    : UiTextRuntime.Text(UiTextKeys.LeagueQueueRestrictionUntimed);
                if (Incomplete || (Entries != null && Entries.Any(x => !x.RemainingKnown)))
                    text += " · " + UiTextRuntime.Text(UiTextKeys.LeagueQueueRestrictionPartial);
                return text;
            }
        }
    }

    internal sealed class LeagueMatchmakingRoomEvidence
    {
        internal int QueueId;
        internal LeagueLeaverBusterStatus Restriction;
    }

    // The lobby search-state reports errors for party members; the matchmaking search
    // reports elapsed/estimate. Do not attribute an unscoped search error to the current party.
    internal sealed class LeagueLeaverBusterService
    {
        internal const string SearchPath = LeagueQueueStatusService.SearchPath;
        internal const string PartySearchPath = "/lol-lobby/v2/lobby/matchmaking/search-state";
        private readonly ILeagueClientApi _reader;

        private sealed class RoomScope
        {
            internal string Party;
            internal int Queue;
            internal long Self;
            internal HashSet<long> Members;

            internal bool Matches(RoomScope other)
            {
                return other != null && Queue == other.Queue && Self == other.Self &&
                    string.Equals(Party, other.Party, StringComparison.Ordinal) && Members.SetEquals(other.Members);
            }
        }

        public LeagueLeaverBusterService(ILeagueClientApi reader)
        {
            _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        }

        public async Task<LeagueLeaverBusterStatus> ReadAsync(CancellationToken cancellationToken)
        {
            var scoped = await ReadRoomEvidenceAsync(cancellationToken).ConfigureAwait(false);
            if (scoped?.Restriction?.Available == true) return scoped.Restriction;
            var bytes = await _reader.TryGetBytesAsync(SearchPath, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return ParseSearch(bytes);
        }

        internal async Task<LeagueMatchmakingRoomEvidence> ReadRoomEvidenceAsync(CancellationToken token)
        {
            try { return await ReadRoomEvidenceCoreAsync(token).ConfigureAwait(false); }
            catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); return null; }
            catch (Exception error)
            {
                token.ThrowIfCancellationRequested();
                AppLog.Info("League party restriction evidence unavailable: " + error.GetType().Name);
                return null;
            }
        }

        private async Task<LeagueMatchmakingRoomEvidence> ReadRoomEvidenceCoreAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var source = _reader as ILeagueClientAssetSessionSource;
            var expected = source?.AssetSession;
            if (source != null && expected == null) return null;
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromMilliseconds(1500));
                var before = ParseRoom(await ReadOptionalAsync(LeagueMatchmakingAutomationController.LobbyPath, deadline.Token, token).ConfigureAwait(false));
                if (before == null || deadline.IsCancellationRequested || !Current(source, expected)) return null;
                var errors = await ReadOptionalAsync(PartySearchPath, deadline.Token, token).ConfigureAwait(false);
                if (deadline.IsCancellationRequested || !Current(source, expected)) return null;
                var after = ParseRoom(await ReadOptionalAsync(LeagueMatchmakingAutomationController.LobbyPath, deadline.Token, token).ConfigureAwait(false));
                token.ThrowIfCancellationRequested();
                if (deadline.IsCancellationRequested || !Current(source, expected) || !before.Matches(after)) return null;
                return new LeagueMatchmakingRoomEvidence { QueueId = after.Queue,
                    Restriction = ParseErrors(errors, after.Members) };
            }
        }

        private static bool Current(ILeagueClientAssetSessionSource source, LeagueClientSession expected)
        {
            return source == null || LeagueEncounterReplayService.SessionMatches(expected, source.AssetSession);
        }

        private async Task<byte[]> ReadOptionalAsync(string path, CancellationToken deadline, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (deadline.IsCancellationRequested) return null;
            try
            {
                var bytes = await _reader.TryGetBytesAsync(path, deadline).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return deadline.IsCancellationRequested ? null : bytes;
            }
            catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); return null; }
            catch (Exception) { token.ThrowIfCancellationRequested(); return null; }
        }

        internal static LeagueLeaverBusterStatus ParseSearch(byte[] bytes)
        {
            return ParseErrors(bytes, null);
        }

        internal static LeagueLeaverBusterStatus ParsePartySearch(byte[] errors, byte[] lobby)
        {
            var scope = ParseRoom(lobby);
            return scope == null ? LeagueLeaverBusterStatus.Unknown : ParseErrors(errors, scope.Members);
        }

        private static LeagueLeaverBusterStatus ParseErrors(byte[] bytes, HashSet<long> members)
        {
            var root = Object(bytes);
            var items = Value(root, "errors") as object[];
            if (items == null || items.Length > 128) return LeagueLeaverBusterStatus.Unknown;
            var entries = new List<LeagueLeaverBusterEntry>();
            var incomplete = false;
            double maxRemaining = 0;
            foreach (var item in items)
            {
                var entry = item as Dictionary<string, object>;
                if (members != null)
                {
                    long target;
                    if (!TryId(Value(entry, "penalizedSummonerId"), out target))
                    { incomplete = true; continue; }
                    if (!members.Contains(target)) continue;
                }
                var type = Value(entry, "errorType") as string;
                if (string.IsNullOrWhiteSpace(type) || type.Length > 128)
                { incomplete = true; continue; }

                double remaining, penalty;
                var remainingKnown = TryDuration(Value(entry, "penaltyTimeRemaining"), out remaining);
                TryDuration(Value(entry, "penaltyTime"), out penalty);
                entries.Add(new LeagueLeaverBusterEntry
                {
                    Type = type,
                    Reason = Value(entry, "reason") as string,
                    RemainingKnown = remainingKnown,
                    PenaltySecondsRemaining = remaining,
                    PenaltySeconds = penalty
                });
                if (remainingKnown && remaining > maxRemaining) maxRemaining = remaining;
            }
            return new LeagueLeaverBusterStatus
            {
                Available = !incomplete || entries.Count > 0,
                ScopeVerified = members != null,
                Incomplete = incomplete,
                HasPenalty = entries.Count > 0,
                MaxSecondsRemaining = maxRemaining,
                Entries = entries
            };
        }

        private static RoomScope ParseRoom(byte[] bytes)
        {
            var root = Object(bytes);
            var party = Value(root, "partyId") as string;
            var members = Value(root, "members") as object[];
            var game = Value(root, "gameConfig") as Dictionary<string, object>;
            var local = Value(root, "localMember") as Dictionary<string, object>;
            long self, queue;
            if (string.IsNullOrWhiteSpace(party) || party.Length > 128 || members == null ||
                members.Length == 0 || members.Length > 25 || !TryId(Value(local, "summonerId"), out self) ||
                !long.TryParse(Convert.ToString(Value(game, "queueId"), CultureInfo.InvariantCulture),
                    NumberStyles.None, CultureInfo.InvariantCulture, out queue) || queue < 0 || queue > int.MaxValue) return null;
            var ids = new HashSet<long>();
            foreach (var value in members)
            {
                var row = value as Dictionary<string, object>;
                if (row == null) return null;
                if (Value(row, "isBot") is bool && (bool)Value(row, "isBot")) continue;
                long id;
                if (!TryId(Value(row, "summonerId"), out id) || !ids.Add(id)) return null;
            }
            return ids.Contains(self) ? new RoomScope { Party = party, Queue = (int)queue, Self = self, Members = ids } : null;
        }

        private static Dictionary<string, object> Object(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 256 * 1024) return null;
            try
            {
                return new JavaScriptSerializer { MaxJsonLength = 256 * 1024, RecursionLimit = 32 }
                    .DeserializeObject(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>;
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private static object Value(Dictionary<string, object> row, string key)
        {
            object result;
            return row != null && row.TryGetValue(key, out result) ? result : null;
        }

        private static bool TryId(object value, out long result)
        {
            return long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.None,
                CultureInfo.InvariantCulture, out result) && result > 0;
        }

        private static bool TryDuration(object value, out double result)
        {
            double number;
            result = 0;
            if (!double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float,
                CultureInfo.InvariantCulture, out number) || double.IsNaN(number) || double.IsInfinity(number) ||
                number < 0 || number > int.MaxValue) return false;
            result = number;
            return true;
        }
    }
}
