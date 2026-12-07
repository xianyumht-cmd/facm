using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    // Session-only consent. Scheduled by the existing dashboard observations, with no independent timer.
    internal sealed class LeagueDraftEvidenceCollector : IDisposable
    {
        private const string BuildPath = "/system/v1/builds";
        private const int DraftAttemptLimit = 24;
        private const int OutcomeAttemptLimit = 3;
        private static readonly TimeSpan ReadSpacing = TimeSpan.FromSeconds(4);
        private static readonly TimeSpan ReadBudget = TimeSpan.FromSeconds(5);
        private readonly object _sync = new object();
        private readonly ILeagueClientApi _client;
        private readonly Func<LeagueClientSession> _session;
        private readonly LeagueLiveDataService _draft;
        private readonly LeaguePlayerDataService _player;
        private readonly LeagueEndOfGameStatsService _results;
        private readonly LeagueDraftEvidenceStore _store;
        private readonly Func<DateTime> _now;
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private Task _worker;
        private bool _enabled, _disposed, _played, _historyAttempted;
        private long _generation;
        private string _phase;
        private int _draftAttempts, _outcomeAttempts;
        private DateTime _nextRead;
        private Episode _pending;
        private LeagueClientSession _consentOwner;
        private long _consentSummoner;

        private enum Observation { Draft, Scoreboard, History }

        private sealed class Episode
        {
            public readonly string Key = Guid.NewGuid().ToString("N");
            public long GameId, Summoner;
            public int Queue, ChampionId;
            public string Patch, Mode;
            public readonly Dictionary<string, DraftRow> Rows = new Dictionary<string, DraftRow>(StringComparer.Ordinal);
        }

        internal sealed class DraftRow
        {
            public string episode { get; set; }
            public string patch { get; set; }
            public int queueId { get; set; }
            public string phase { get; set; }
            public long observedAtMs { get; set; }
            public long outcomeAtMs { get; set; }
            public int?[] ally { get; set; }
            public int?[] enemy { get; set; }
            public string[] allyRoles { get; set; }
            public string[] enemyRoles { get; set; }
            public bool won { get; set; }
        }

        internal LeagueDraftEvidenceCollector(ILeagueClientApi client, Func<LeagueClientSession> session,
            LeagueLiveDataService draft, LeaguePlayerDataService player, string storage, Func<DateTime> now = null)
        {
            _client = client;
            _session = session;
            _draft = draft;
            _player = player;
            _results = new LeagueEndOfGameStatsService(client);
            _store = new LeagueDraftEvidenceStore(storage);
            _now = now ?? (() => DateTime.UtcNow);
        }

        internal bool Enabled { get { lock (_sync) return _enabled; } }
        internal Task CurrentObservation { get { lock (_sync) return _worker ?? Task.CompletedTask; } }
        internal string Describe()
        {
            var state = Enabled ? "enabled" : "off";
            var count = _store.CountRows();
            return "DraftEvidenceCollection=" + state + Environment.NewLine +
                "DraftEvidenceSavedRows=" + (count.HasValue ? count.Value.ToString(CultureInfo.InvariantCulture) : "unavailable");
        }

        internal async Task<bool> EnableAsync()
        {
            long generation;
            CancellationToken lifetime;
            lock (_sync)
            {
                if (_disposed) return false;
                if (_enabled) return true;
                generation = ++_generation;
                lifetime = _lifetime.Token;
            }
            var owner = _session();
            if (owner == null) return false;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime))
            {
                timeout.CancelAfter(ReadBudget);
                try
                {
                    var account = await ReadSummonerAsync(timeout.Token).ConfigureAwait(false);
                    if (account <= 0 || timeout.IsCancellationRequested ||
                        !LeagueEncounterReplayService.SessionMatches(owner, _session())) return false;
                    lock (_sync)
                    {
                        if (_disposed || generation != _generation) return false;
                        _consentOwner = owner;
                        _consentSummoner = account;
                        _enabled = true;
                        return true;
                    }
                }
                catch (OperationCanceledException) { return false; }
            }
        }

        internal void Disable()
        {
            lock (_sync)
            {
                if (_disposed) return;
                RevokeConsentLocked();
            }
        }

        internal void Observe(LeagueDashboardPhaseState state)
        {
            lock (_sync)
            {
                if (_disposed) return;
                if (state?.Connected != true || _enabled && !LeagueEncounterReplayService.SessionMatches(_consentOwner, _session()))
                {
                    RevokeConsentLocked();
                    return;
                }
                if (!_enabled) return;
                var phase = state.Phase;
                if (!string.Equals(_phase, phase, StringComparison.Ordinal))
                {
                    var historyWindow = IsIdle(phase) && _played && _pending != null && !_historyAttempted;
                    if (phase == "ChampSelect" || IsIdle(phase) && !historyWindow || phase == "Matchmaking" ||
                        phase == "ReadyCheck" || phase == "FailedToLaunch" || phase == "TerminatedInError" || string.IsNullOrEmpty(phase))
                        ResetLocked();
                    _phase = phase;
                    _nextRead = DateTime.MinValue;
                }

                if (_pending != null && (phase == "InProgress" || phase == "Reconnect")) _played = true;
                if (_worker != null || _now() < _nextRead) return;
                Observation kind;
                if (phase == "ChampSelect")
                {
                    if (_draftAttempts >= DraftAttemptLimit || _pending?.Rows.ContainsKey("FINALIZATION") == true) return;
                    _draftAttempts++;
                    kind = Observation.Draft;
                }
                else if (_pending != null && (phase == "PreEndOfGame" || phase == "EndOfGame"))
                {
                    if (_outcomeAttempts >= OutcomeAttemptLimit) return;
                    _outcomeAttempts++;
                    kind = Observation.Scoreboard;
                }
                else if (_pending != null && IsIdle(phase) && _played && !_historyAttempted)
                {
                    _historyAttempted = true;
                    kind = Observation.History;
                }
                else return;
                _nextRead = _now().Add(ReadSpacing);
                var generation = _generation;
                var expected = _pending;
                _worker = Task.Run(() => ReadAsync(kind, generation, expected, _lifetime.Token));
            }
        }

        private async Task ReadAsync(Observation kind, long generation, Episode expected, CancellationToken lifetime)
        {
            try
            {
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime))
                {
                    timeout.CancelAfter(ReadBudget);
                    var token = timeout.Token;
                    var owner = _session();
                    if (owner == null) return;
                    var profile = await ReadProfileAsync(token).ConfigureAwait(false);
                    var before = profile?.SummonerId ?? 0;
                    if (before <= 0 || !AcceptOwner(owner, before, generation)) return;
                    if (kind == Observation.Draft)
                    {
                        var snapshot = await ReadDraftAsync(token).ConfigureAwait(false);
                        if (!TryProject(snapshot, before, out var local, out var row)) return;
                        var patch = expected?.GameId == snapshot.GameId ? expected.Patch : await ReadPatchAsync(token).ConfigureAwait(false);
                        if (patch == null || !await SameOwnerAsync(owner, before, generation, token).ConfigureAwait(false)) return;
                        lock (_sync)
                        {
                            if (!CurrentLocked(generation, kind)) return;
                            RecordDraftLocked(snapshot, before, local, row, patch);
                        }
                    }
                    else
                    {
                        if (expected == null || expected.Summoner != before) return;
                        bool? result;
                        if (kind == Observation.History)
                        {
                            result = await ReadHistoryOutcomeAsync(profile, expected, token).ConfigureAwait(false);
                        }
                        else
                        {
                            var scoreboard = await _results.ReadAsync(token).ConfigureAwait(false);
                            result = MatchesResult(scoreboard, expected) ? scoreboard.VerifiedTeamResultWon : null;
                        }
                        if (!result.HasValue || !await SameOwnerAsync(owner, before, generation, token).ConfigureAwait(false)) return;
                        lock (_sync)
                        {
                            if (!CurrentLocked(generation, kind) || !ReferenceEquals(_pending, expected)) return;
                            CommitResultLocked(result.Value);
                        }
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                AppLog.Info("Draft evidence observation skipped: " + error.GetType().Name);
            }
            finally
            {
                lock (_sync)
                {
                    if (kind == Observation.History && generation == _generation) _pending = null;
                    _worker = null;
                }
            }
        }

        private bool AcceptOwner(LeagueClientSession owner, long summoner, long generation)
        {
            lock (_sync)
            {
                if (!_enabled || generation != _generation) return false;
                if (_consentSummoner == summoner && LeagueEncounterReplayService.SessionMatches(_consentOwner, owner))
                    return true;
                RevokeConsentLocked();
                return false;
            }
        }

        private void RevokeConsentLocked()
        {
            _enabled = false;
            _consentOwner = null;
            _consentSummoner = 0;
            _phase = null;
            ResetLocked();
        }

        private async Task<bool> SameOwnerAsync(LeagueClientSession owner, long summoner, long generation,
            CancellationToken token)
        {
            var confirmed = await ReadSummonerAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            lock (_sync)
            {
                if (!_enabled || _disposed || generation != _generation) return false;
                if (!LeagueEncounterReplayService.SessionMatches(owner, _session()) ||
                    (confirmed > 0 && confirmed != summoner))
                {
                    RevokeConsentLocked();
                    return false;
                }
                // A failed identity read vetoes this observation, but alone proves no account change.
                return confirmed == summoner;
            }
        }

        private async Task<LeagueBenchQuickPickState> ReadDraftAsync(CancellationToken token)
        {
            var snapshot = await _draft.RefreshBenchAsync(token).ConfigureAwait(false);
            if (snapshot?.SessionAvailable != true ||
                snapshot.GameId > 0 && snapshot.QueueId > 0 && !string.IsNullOrEmpty(snapshot.GameMode))
                return snapshot;
            if (snapshot.GameId <= 0 && string.IsNullOrEmpty(snapshot.SelectionId)) return null;
            var flow = await _client.TryGetBytesAsync(LeagueLiveDataService.GameflowSessionPath, token).ConfigureAwait(false);
            var confirmed = await _draft.RefreshBenchAsync(token).ConfigureAwait(false);
            if (confirmed?.SessionAvailable != true ||
                !(snapshot.GameId > 0 && confirmed.GameId == snapshot.GameId ||
                  !string.IsNullOrEmpty(snapshot.SelectionId) && confirmed.SelectionId == snapshot.SelectionId))
                return null;
            return TryApplyGameflow(confirmed, flow) ? confirmed : null;
        }

        internal static bool TryApplyGameflow(LeagueBenchQuickPickState draft, byte[] bytes)
        {
            if (draft == null || bytes == null || bytes.Length == 0 || bytes.Length > 2 * 1024 * 1024) return false;
            var root = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }
                .DeserializeObject(Encoding.UTF8.GetString(bytes)) as IDictionary<string, object>;
            if (!(GetValue(root, "phase") is string phase) || phase != "ChampSelect") return false;
            var game = GetValue(root, "gameData") as IDictionary<string, object>;
            var queue = GetValue(game, "queue") as IDictionary<string, object>;
            if (!PositiveNumber(GetValue(game, "gameId"), out var gameId) ||
                !PositiveNumber(GetValue(queue, "id"), out var queueId) || queueId > 65535 ||
                !(GetValue(queue, "gameMode") is string mode) || string.IsNullOrEmpty(mode) ||
                draft.GameId > 0 && draft.GameId != gameId ||
                draft.QueueId > 0 && draft.QueueId != queueId ||
                !string.IsNullOrEmpty(draft.GameMode) && draft.GameMode != mode) return false;
            draft.GameId = gameId;
            draft.QueueId = (int)queueId;
            draft.GameMode = mode;
            return true;
        }

        private static object GetValue(IDictionary<string, object> obj, string key) =>
            obj != null && obj.TryGetValue(key, out var value) ? value : null;

        private static bool PositiveNumber(object value, out long number)
        {
            number = 0;
            return (value is int || value is long) &&
                long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.None,
                    CultureInfo.InvariantCulture, out number) && number > 0;
        }

        private async Task<long> ReadSummonerAsync(CancellationToken token) =>
            (await ReadProfileAsync(token).ConfigureAwait(false))?.SummonerId ?? 0;

        private async Task<LeaguePlayerProfile> ReadProfileAsync(CancellationToken token)
        {
            var bytes = await _client.TryGetBytesAsync(LeaguePostGameAutomationController.CurrentSummonerPath, token)
                .ConfigureAwait(false);
            return _player.ParseProfile(bytes);
        }

        private async Task<bool?> ReadHistoryOutcomeAsync(LeaguePlayerProfile profile, Episode expected, CancellationToken token)
        {
            if (!LeagueDynamicMessageService.SafePuuid(profile.PuuId)) return null;
            var match = (await _player.LoadMatchBreakdownAsync(profile, expected.GameId, token, allowSgpFallback: false,
                loadCatalogs: false).ConfigureAwait(false))?.Match;
            if (match == null || match.DataSource != LeaguePlayerHistorySource.Lcu || match.GameId != expected.GameId ||
                match.QueueId != expected.Queue || match.GameMode != expected.Mode ||
                expected.ChampionId > 0 && match.ChampionId != expected.ChampionId) return null;
            switch (LeaguePlayerHistoryAnalysis.Outcome(match))
            {
                case LeagueHistoryOutcome.Win: return true;
                case LeagueHistoryOutcome.Loss: return false;
                default: return null;
            }
        }

        private async Task<string> ReadPatchAsync(CancellationToken token)
        {
            var bytes = await _client.TryGetBytesAsync(BuildPath, token).ConfigureAwait(false);
            if (bytes == null || bytes.Length == 0 || bytes.Length > 16384) return null;
            var root = new JavaScriptSerializer().DeserializeObject(Encoding.UTF8.GetString(bytes)) as IDictionary<string, object>;
            var raw = root != null && root.TryGetValue("version", out var version) ? version as string : null;
            return ParsePatch(raw);
        }

        internal static string ParsePatch(string build)
        {
            var pattern = Regex.Match(build ?? "", @"\A([0-9]{1,3}\.[0-9]{1,3})(?:\.[0-9]{1,8}){0,3}\z");
            return pattern.Success ? pattern.Groups[1].Value : null;
        }

        private static bool IsIdle(string phase) => phase == "None" || phase == "Lobby";

        private bool CurrentLocked(long generation, Observation kind)
        {
            if (!_enabled || _disposed || _generation != generation) return false;
            if (kind == Observation.Draft) return _phase == "ChampSelect";
            if (kind == Observation.History) return IsIdle(_phase);
            return _phase == "PreEndOfGame" || _phase == "EndOfGame";
        }

        private void ResetLocked()
        {
            _generation++;
            _pending = null;
            _nextRead = DateTime.MinValue;
            _draftAttempts = 0;
            _outcomeAttempts = 0;
            _played = false;
            _historyAttempted = false;
        }

        private void RecordDraftLocked(LeagueBenchQuickPickState snapshot, long account, LeagueLivePlayerRow local,
            DraftRow row, string patch)
        {
            if (_pending == null || _pending.GameId != snapshot.GameId || _pending.Queue != snapshot.QueueId ||
                _pending.Mode != snapshot.GameMode)
            {
                _pending = new Episode
                {
                    GameId = snapshot.GameId, Summoner = account, Queue = snapshot.QueueId,
                    Patch = patch, Mode = snapshot.GameMode
                };
            }
            if (row.phase == "FINALIZATION") _pending.ChampionId = local.ChampionId;
            row.episode = _pending.Key;
            row.patch = _pending.Patch;
            if (!_pending.Rows.ContainsKey(row.phase)) _pending.Rows.Add(row.phase, row);
        }

        private static bool MatchesResult(LeagueEndOfGameSummary result, Episode expected)
        {
            return result?.Available == true && result.GameId == expected.GameId && result.QueueId == expected.Queue &&
                result.GameMode == expected.Mode && result.VerifiedTeamResultWon.HasValue &&
                result.Players.Count(p => p.IsLocalPlayer && p.SummonerId == expected.Summoner &&
                    (expected.ChampionId == 0 || p.ChampionId == expected.ChampionId)) == 1;
        }

        private void CommitResultLocked(bool won)
        {
            var observed = new DateTimeOffset(_now()).ToUnixTimeMilliseconds();
            var rows = _pending.Rows.Values.Where(row => row.observedAtMs < observed).ToArray();
            foreach (var row in rows)
            {
                row.won = won;
                row.outcomeAtMs = observed;
            }
            if (rows.Length > 0) _store.Append(rows);
            _pending = null;
        }

        internal static bool TryProject(LeagueBenchQuickPickState snapshot, long owner, out LeagueLivePlayerRow local,
            out DraftRow row)
        {
            local = null;
            row = null;
            if (snapshot?.SessionAvailable != true || snapshot.GameId <= 0 || snapshot.QueueId <= 0 ||
                snapshot.QueueId > 65535 || snapshot.ObservedAtUtc == DateTime.MinValue ||
                snapshot.GameMode != "CLASSIC" && !LeagueQueueModePolicy.IsBaseAram(snapshot.QueueId, snapshot.GameMode) ||
                snapshot.TimerPhase != "BAN_PICK" && snapshot.TimerPhase != "FINALIZATION" ||
                LeagueQueueModePolicy.IsAramMayhem(snapshot.QueueId, snapshot.GameMode)) return false;
            var allies = snapshot.Players.Where(p => p != null && p.Side == "ally").OrderBy(p => p.CellId).ToArray();
            var enemies = snapshot.Players.Where(p => p != null && p.Side == "enemy").OrderBy(p => p.CellId).ToArray();
            var owners = allies.Where(p => p.IsLocalPlayer).ToArray();
            if (owners.Length != 1 || owner <= 0 || owners[0].SummonerId != owner || !ValidTeam(allies) || !ValidTeam(enemies))
                return false;
            // A client may omit identities for other rows; contradictory known owner identities are different.
            var ownerRow = owners[0];
            if (snapshot.Players.Any(p => p != null && !ReferenceEquals(p, ownerRow) &&
                (p.IsLocalPlayer || p.SummonerId == owner))) return false;
            local = owners[0];
            if (!allies.Any(p => p.ChampionId > 0)) return false;
            row = new DraftRow
            {
                queueId = snapshot.QueueId, phase = snapshot.TimerPhase,
                observedAtMs = new DateTimeOffset(snapshot.ObservedAtUtc).ToUnixTimeMilliseconds(),
                ally = Champions(allies), enemy = Champions(enemies),
                allyRoles = Positions(allies), enemyRoles = Positions(enemies)
            };
            return true;
        }

        private static bool ValidTeam(LeagueLivePlayerRow[] team)
        {
            return team.Length <= 5 && team.All(row => row.CellId >= 0 && row.ChampionId >= 0 && row.ChampionId <= 65535) &&
                team.Select(row => row.CellId).Distinct().Count() == team.Length &&
                team.Where(row => row.ChampionId > 0).GroupBy(row => row.ChampionId).All(group => group.Count() == 1);
        }

        private static int?[] Champions(LeagueLivePlayerRow[] team) =>
            team.Select(player => player.ChampionId > 0 ? (int?)player.ChampionId : null)
                .Concat(new int?[5 - team.Length]).ToArray();

        private static string[] Positions(LeagueLivePlayerRow[] team) =>
            team.Select(player => player.ChampionId > 0 ? Position(player.Position) : null)
                .Concat(new string[5 - team.Length]).ToArray();

        private static string Position(string position)
        {
            switch (position?.ToUpperInvariant())
            {
                case "TOP": return "TOP";
                case "JUNGLE": return "JUNGLE";
                case "MID": case "MIDDLE": return "MIDDLE";
                case "BOT": case "BOTTOM": return "BOTTOM";
                case "SUPPORT": case "UTILITY": return "UTILITY";
                default: return null;
            }
        }

        public void Dispose()
        {
            Task retiring;
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                RevokeConsentLocked();
                retiring = _worker;
            }
            _lifetime.Cancel();
            if (retiring == null) _lifetime.Dispose();
            else retiring.ContinueWith(_ => _lifetime.Dispose(), TaskScheduler.Default);
        }
    }

    internal sealed class LeagueDraftEvidenceStore
    {
        internal const int MaxRows = 1024;
        private const int MaxFileBytes = 2 * 1024 * 1024;
        private readonly string _path;

        internal LeagueDraftEvidenceStore(string path) { _path = path; }

        internal int? CountRows()
        {
            try
            {
                if (!RequirePlainFileIfPresent(_path)) return 0;
                if (!OwnedFileRetention.IsPlainDirectory(Path.GetDirectoryName(_path))) return null;
                using (var file = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                {
                    if (file.Length > MaxFileBytes) return null;
                    // Owned logs are immutable between atomic replacements. Count lines without returning their contents.
                    var count = 0;
                    var buffer = new byte[4096];
                    int read;
                    while ((read = file.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        for (var i = 0; i < read; i++)
                            if (buffer[i] == (byte)'\n' && ++count > MaxRows) return null;
                    }
                    return count;
                }
            }
            catch (FileNotFoundException) { return 0; }
            catch (DirectoryNotFoundException) { return 0; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        internal void Append(IReadOnlyList<LeagueDraftEvidenceCollector.DraftRow> rows)
        {
            if (rows == null || rows.Count == 0 || rows.Count > MaxRows)
                throw new ArgumentOutOfRangeException(nameof(rows));
            var parent = Path.GetDirectoryName(_path);
            if (!Directory.Exists(parent) && !OwnedFileRetention.IsPlainDirectory(Path.GetDirectoryName(parent)))
                throw new IOException("Draft evidence parent is unavailable.");
            Directory.CreateDirectory(parent);
            if (!OwnedFileRetention.IsPlainDirectory(parent))
                throw new IOException("Draft evidence directory is unavailable.");

            var lease = _path + ".lock";
            var stage = _path + ".pending";
            RequirePlainFileIfPresent(lease);
            using (new FileStream(lease, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                var existing = RequirePlainFileIfPresent(_path) ? ReadExisting() : Array.Empty<string>();
                var serializer = new JavaScriptSerializer();
                var keep = Math.Min(existing.Length, MaxRows - rows.Count);
                var next = existing.Skip(existing.Length - keep).Concat(rows.Select(row => serializer.Serialize(row))).ToArray();
                var content = new UTF8Encoding(false).GetBytes(string.Join("\n", next) + "\n");
                if (content.Length > MaxFileBytes) throw new InvalidDataException("Draft evidence write exceeds its limit.");
                StorageCapacity.RequireRoom(_path, content.Length, StorageCapacity.OptionalReserveBytes);
                if (RequirePlainFileIfPresent(stage)) File.Delete(stage);
                var created = false;
                try
                {
                    using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        created = true;
                        output.Write(content, 0, content.Length);
                        output.Flush(true);
                    }
                    if (RequirePlainFileIfPresent(_path)) File.Replace(stage, _path, null);
                    else File.Move(stage, _path);
                }
                finally
                {
                    if (created && RequirePlainFileIfPresent(stage)) File.Delete(stage);
                }
            }
        }

        private string[] ReadExisting()
        {
            using (var stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > MaxFileBytes) throw new InvalidDataException("Draft evidence file exceeds its limit.");
                using (var reader = new StreamReader(stream, new UTF8Encoding(false, true)))
                    return reader.ReadToEnd().Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            }
        }

        private static bool RequirePlainFileIfPresent(string path)
        {
            try
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    throw new IOException("Draft evidence path is not a regular file.");
                return true;
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }
    }
}
