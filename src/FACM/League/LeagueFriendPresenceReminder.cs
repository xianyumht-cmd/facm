using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueFriendPresenceReminder
    {
        private const int MaxPreferences = 128;
        private const int KeyLength = 44;
        private readonly string _path;
        private readonly bool _migrationReady;
        private readonly object _gate = new object();
        private readonly ILeagueClientApi _read;
        private readonly Func<LeagueClientSession> _current;
        private readonly Func<LeagueClientSession> _cached;
        private readonly Action<string, Func<bool>> _notify;
        private readonly Func<long> _monotonicTicks;
        private HashSet<string> _preferences;
        private int _revision;

        internal LeagueFriendPresenceReminder(ILeagueClientApi read, Func<LeagueClientSession> current,
            Func<LeagueClientSession> cached, Action<string, Func<bool>> notify, string path = null,
            Func<long> monotonicTicks = null)
        {
            _read = read; _current = current; _cached = cached; _notify = notify;
            _monotonicTicks = monotonicTicks ?? Stopwatch.GetTimestamp;
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var legacy = string.IsNullOrEmpty(local) ? null : Path.Combine(local, "GGman", "friend-presence.txt");
            _path = path ?? Path.Combine(RuntimePaths.DataDirectory, "friend-presence.txt");
            _migrationReady = path != null || PortableFileMigration.CopyIfAbsent(legacy, _path, MaxPreferences * 92);
            _preferences = Load(_migrationReady ? _path : legacy);
            if (!_migrationReady) AppLog.Warning("Friend reminder legacy migration deferred; preferences are read-only.");
        }

        internal bool HasPreferences
        {
            get { lock (_gate) return _preferences.Count != 0; }
        }

        internal void Populate(LeagueSocialSnapshot snapshot)
        {
            var scope = Scope(snapshot?.Owner, snapshot?.Self);
            if (scope == null || snapshot.Friends == null || _path == null) return;
            var preferences = PreferencesFor(scope, out _);
            foreach (var group in snapshot.Friends.Where(x => LeagueSocialManagementService.SafeId(x.Puuid) && x.Puuid != snapshot.Self)
                .GroupBy(x => x.Puuid, StringComparer.Ordinal))
                if (group.Count() == 1 && !string.IsNullOrWhiteSpace(group.First().Name))
                    group.First().PresenceReminder = preferences.Count != 0 && preferences.Contains(Hash(group.Key));
        }

        internal bool Save(LeagueSocialSnapshot snapshot, LeagueSocialRow row, bool enabled, CancellationToken token)
        {
            var scope = Scope(snapshot?.Owner, snapshot?.Self);
            if (scope == null || !Eligible(snapshot, row) || _path == null || !_migrationReady) return false;
            var preference = Preference(scope, row.Puuid);
            lock (_gate)
            {
                token.ThrowIfCancellationRequested();
                if (!LeagueEncounterReplayService.SessionMatches(snapshot.Owner, _cached())) return false;
                if (_preferences.Contains(preference) == enabled) return true;
                if (enabled && _preferences.Count >= MaxPreferences) return false;
                var updated = new HashSet<string>(_preferences, StringComparer.Ordinal);
                if (enabled) updated.Add(preference); else updated.Remove(preference);
                var temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(_path));
                    File.WriteAllLines(temp, updated.OrderBy(x => x, StringComparer.Ordinal), Encoding.ASCII);
                    token.ThrowIfCancellationRequested();
                    if (!LeagueEncounterReplayService.SessionMatches(snapshot.Owner, _cached())) return false;
                    if (File.Exists(_path)) File.Replace(temp, _path, null);
                    else File.Move(temp, _path);
                    _preferences = updated;
                    Interlocked.Increment(ref _revision);
                    return true;
                }
                catch (IOException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
                finally
                {
                    try { if (File.Exists(temp)) File.Delete(temp); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        private static bool Eligible(LeagueSocialSnapshot snapshot, LeagueSocialRow row)
        {
            return row?.Kind == "friend" && !string.IsNullOrWhiteSpace(row.Name) &&
                LeagueSocialManagementService.SafeId(row.Puuid) && row.Puuid != snapshot.Self &&
                snapshot.Friends?.Count(x => x.Puuid == row.Puuid) == 1;
        }

        internal sealed class Observer : IDisposable
        {
            private readonly LeagueFriendPresenceReminder _owner;
            private readonly LeagueClientSession _session;
            private readonly SemaphoreSlim _signal = new SemaphoreSlim(0, 1);
            private readonly object _signalGate = new object();
            private bool _pending, _ready;
            private int _delivery, _accountEpoch, _previousEpoch;
            private Reading _previous;

            internal Observer(LeagueFriendPresenceReminder owner, LeagueClientSession session)
            { _owner = owner; _session = session; }

            internal void Signal(bool ready = false, bool sample = true)
            {
                lock (_signalGate)
                {
                    if (ready) _ready = true;
                    if (!_ready || !sample || _pending) return;
                    _pending = true;
                    _signal.Release();
                }
            }

            internal void VerifyAccount(bool resetBaseline = false)
            {
                if (resetBaseline) Interlocked.Increment(ref _accountEpoch);
                Interlocked.Increment(ref _delivery);
                Signal();
            }

            internal async Task RunAsync(CancellationToken token)
            {
                try
                {
                    while (true)
                    {
                        await _signal.WaitAsync(token).ConfigureAwait(false);
                        await Task.Delay(750, token).ConfigureAwait(false);
                        lock (_signalGate) _pending = false;
                        await SampleAsync(token).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            }

            internal async Task SampleAsync(CancellationToken token)
            {
                var epoch = Volatile.Read(ref _accountEpoch);
                Reading next = null;
                using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    budget.CancelAfter(TimeSpan.FromSeconds(3));
                    try
                    {
                        next = await _owner.ReadAsync(_session, budget.Token).ConfigureAwait(false);
                        // A late provider can return data despite cancellation. It must not seed comparison or delivery.
                        if (budget.IsCancellationRequested) next = null;
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                    catch (Exception error) { AppLog.Info("Friend presence observation unavailable: " + error.GetType().Name); }
                }
                token.ThrowIfCancellationRequested();
                if (epoch != Volatile.Read(ref _accountEpoch)) return;
                var previous = _previousEpoch == epoch ? _previous : null;
                _previous = next;
                _previousEpoch = epoch;
                if (next == null)
                {
                    Interlocked.Increment(ref _delivery);
                    return;
                }
                if (previous?.Scope != next.Scope || previous?.Revision != next.Revision)
                {
                    Interlocked.Increment(ref _delivery);
                    return;
                }
                var changed = next.Friends.Where(x => previous.Friends.TryGetValue(x.Key, out var old) &&
                    old.Online != x.Value.Online).Select(x => x.Value).ToArray();
                if (changed.Length == 0)
                {
                    if (previous.Friends.Keys.Any(x => !next.Friends.ContainsKey(x))) Interlocked.Increment(ref _delivery);
                    return;
                }
                var delivery = Interlocked.Increment(ref _delivery);
                var observed = _owner._monotonicTicks();
                var lines = changed.Take(3).Select(x => LeagueQueueText.Format(x.Online ?
                    UiTextKeys.LeagueFriendPresenceOnline : UiTextKeys.LeagueFriendPresenceOffline, x.Name)).ToList();
                if (changed.Length > 3) lines.Add(LeagueQueueText.Format(UiTextKeys.LeagueFriendPresenceMore, changed.Length - 3));
                _owner._notify(string.Join(Environment.NewLine, lines), () =>
                    !token.IsCancellationRequested && epoch == Volatile.Read(ref _accountEpoch) &&
                    Volatile.Read(ref _delivery) == delivery &&
                    LeagueEncounterReplayService.SessionMatches(_session, _owner._cached()) &&
                    _owner.CurrentRevision(next.Revision) && _owner.DeliveryFresh(observed));
            }

            public void Dispose()
            {
                Interlocked.Increment(ref _delivery);
                _signal.Dispose();
            }
        }

        private bool DeliveryFresh(long observed)
        {
            // A blocked or resumed desktop may process an otherwise valid queued callback much later.
            var current = _monotonicTicks();
            return current >= observed && current - observed < 5L * Stopwatch.Frequency;
        }

        private sealed class Reading
        {
            internal string Scope;
            internal int Revision;
            internal Dictionary<string, Presence> Friends = new Dictionary<string, Presence>(StringComparer.Ordinal);
        }
        private sealed class Presence
        {
            internal string Name;
            internal bool Online;
        }

        private async Task<Reading> ReadAsync(LeagueClientSession session, CancellationToken token)
        {
            if (!LeagueEncounterReplayService.SessionMatches(session, _current())) return null;
            var account = await ReadAccountAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!LeagueEncounterReplayService.SessionMatches(session, _current())) return null;
            var scope = Scope(session, account);
            if (scope == null) return null;
            var watched = PreferencesFor(scope, out var revision);
            if (watched.Count == 0) return null;
            var friends = LeagueSocialManagementService.ParseRows(await _read.TryGetBytesAsync(
                LeagueSocialManagementService.FriendsPath, token).ConfigureAwait(false), "friend");
            token.ThrowIfCancellationRequested();
            if (friends == null || !LeagueEncounterReplayService.SessionMatches(session, _current()) ||
                account != await ReadAccountAsync(token).ConfigureAwait(false) ||
                !LeagueEncounterReplayService.SessionMatches(session, _current()) || !CurrentRevision(revision)) return null;
            var result = new Reading { Scope = scope, Revision = revision };
            foreach (var group in friends.Where(x => LeagueSocialManagementService.SafeId(x.Puuid) && x.Puuid != account)
                .GroupBy(x => x.Puuid, StringComparer.Ordinal))
            {
                if (group.Count() != 1) continue;
                var friend = group.First();
                var online = IsOnline(friend.Availability);
                if (!online.HasValue || !watched.Contains(Hash(friend.Puuid)) || string.IsNullOrWhiteSpace(friend.Name)) continue;
                var name = NotificationLabel(friend.Name, friend.Tag);
                if (name == null) continue;
                result.Friends.Add(friend.Puuid, new Presence { Name = name, Online = online.Value });
            }
            return result;
        }

        internal static string NotificationLabel(string name, string tag)
        {
            const int limit = 48;
            var label = new StringBuilder(limit);
            AppendPlainLabel(label, name, limit);
            if (label.Length == 0) return null;
            var suffix = new StringBuilder();
            AppendPlainLabel(suffix, tag, limit - label.Length - 1);
            if (suffix.Length > 0) label.Append('#').Append(suffix);
            return label.ToString();
        }

        private static void AppendPlainLabel(StringBuilder output, string text, int limit)
        {
            if (string.IsNullOrEmpty(text) || limit <= 0) return;
            for (var i = 0; i < text.Length;)
            {
                var ch = text[i];
                var length = char.IsHighSurrogate(ch) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]) ? 2 : 1;
                if (length == 1 && char.IsSurrogate(ch)) { i++; continue; }
                var category = CharUnicodeInfo.GetUnicodeCategory(text, i);
                if (char.IsWhiteSpace(ch))
                {
                    if (output.Length > 0 && output.Length < limit && output[output.Length - 1] != ' ') output.Append(' ');
                }
                else if (category != UnicodeCategory.Control &&
                    (category != UnicodeCategory.Format || ch == '\u200c' || ch == '\u200d'))
                {
                    if (output.Length + length > limit) break;
                    output.Append(text, i, length);
                }
                i += length;
            }
            while (output.Length > 0 && output[output.Length - 1] == ' ') output.Length--;
        }

        private HashSet<string> PreferencesFor(string scope, out int revision)
        {
            var prefix = scope + ".";
            lock (_gate)
            {
                revision = _revision;
                return new HashSet<string>(_preferences.Where(x => x.StartsWith(prefix, StringComparison.Ordinal))
                    .Select(x => x.Substring(prefix.Length)), StringComparer.Ordinal);
            }
        }

        internal static bool? IsOnline(string value)
        {
            switch (value)
            {
                case "offline": return false;
                case "chat": case "online": case "available": case "away":
                case "mobile": case "dnd": case "spectating": return true;
                default: return null;
            }
        }

        private bool CurrentRevision(int revision)
        { return revision == Volatile.Read(ref _revision); }

        private async Task<string> ReadAccountAsync(CancellationToken token)
        {
            var bytes = await _read.TryGetBytesAsync(LeaguePostGameAutomationController.CurrentSummonerPath, token).ConfigureAwait(false);
            if (bytes == null || bytes.Length == 0 || bytes.Length > 65536) return null;
            var root = new JavaScriptSerializer { MaxJsonLength = 65536, RecursionLimit = 12 }
                .DeserializeObject(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>;
            return root != null && root.TryGetValue("puuid", out var value) ? value as string : null;
        }

        private static HashSet<string> Load(string path)
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            if (path == null) return result;
            try
            {
                var file = new FileInfo(path);
                if (file.Exists && file.Length <= MaxPreferences * 92)
                    foreach (var line in File.ReadLines(path, Encoding.ASCII).Take(MaxPreferences))
                        if (line.Length == 2 * KeyLength + 1 && line[KeyLength] == '.' &&
                            line.All(x => x >= 'a' && x <= 'z' || x >= 'A' && x <= 'Z' || x >= '0' && x <= '9' ||
                                x == '+' || x == '/' || x == '=' || x == '.')) result.Add(line);
            }
            catch (IOException) { result.Clear(); }
            catch (UnauthorizedAccessException) { result.Clear(); }
            return result;
        }
        private static string Scope(LeagueClientSession owner, string account)
        {
            var platform = LeagueQueueHistory.Platform(owner);
            return platform != null && LeagueSocialManagementService.SafeId(account) ? Hash(platform + "\n" + account) : null;
        }
        private static string Preference(string scope, string friend) { return scope + "." + Hash(friend); }
        private static string Hash(string value)
        {
            using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(value)));
        }
    }
}
