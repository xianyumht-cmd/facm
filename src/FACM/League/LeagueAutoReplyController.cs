using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal interface ILeaguePrivateChatWriteApi
    {
        Task<LeagueClientWriteResponse> TryReplyAsync(LeagueClientSession session, string conversationId, string text, CancellationToken token);
    }

    internal sealed class LeagueAutoReplyController : IDisposable
    {
        private readonly ILeagueClientApi _reader;
        private readonly ILeaguePrivateChatWriteApi _writer;
        private readonly Func<LeagueClientSession> _session;
        private readonly LeagueOfflineStatusLockController _offlineLock;
        private readonly LeagueFriendPresenceReminder _friendPresence;
        private LeagueFriendPresenceReminder.Observer _presenceObserver;
        private readonly object _sync = new object();
        private readonly object _replyGate = new object();
        private readonly Func<TimeSpan> _clock;
        private CancellationTokenSource _active;
        private Task _running;
        private LeagueClientSession _observed;
        private bool _enabled, _awayOnly, _lockOffline, _disposed;
        private string _text = "";
        private DateTime _retryAfter;
        private readonly HashSet<string> _seen = new HashSet<string>(StringComparer.Ordinal);
        private readonly Queue<string> _seenOrder = new Queue<string>();
        private readonly List<ReplyAttempt> _recentAttempts = new List<ReplyAttempt>();
        private static readonly TimeSpan ReplyWindow = TimeSpan.FromMinutes(1);

        internal sealed class ReplyIdentity
        {
            internal readonly long SummonerId;
            internal readonly string Account;
            internal ReplyIdentity(long summonerId, string account) { SummonerId = summonerId; Account = account; }
        }
        private sealed class ReplyAttempt
        {
            internal string Account, Conversation;
            internal TimeSpan At;
        }

        internal LeagueAutoReplyController(ILeagueClientApi reader, ILeaguePrivateChatWriteApi writer, Func<LeagueClientSession> session,
            LeagueOfflineStatusLockController offlineLock = null, LeagueFriendPresenceReminder friendPresence = null,
            Func<TimeSpan> clock = null)
        {
            _reader = reader; _writer = writer; _session = session; _offlineLock = offlineLock; _friendPresence = friendPresence;
            var watch = Stopwatch.StartNew();
            _clock = clock ?? (() => watch.Elapsed);
        }

        internal static string NormalizeText(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > 500) return "";
            foreach (var c in text) if (char.IsControl(c)) return "";
            return text.Trim();
        }

        internal void Configure(bool enabled, bool awayOnly, string text, bool lockOffline = false)
        {
            text = NormalizeText(text);
            lock (_sync)
            {
                if (_enabled == enabled && _awayOnly == awayOnly && _text == text && _lockOffline == lockOffline) return;
                _enabled = enabled; _awayOnly = awayOnly; _text = text; _lockOffline = lockOffline;
                _active?.Cancel();
            }
        }

        internal void Observe(LeagueDashboardPhaseState state)
        {
            lock (_sync)
            {
                if (_disposed) return;
                _offlineLock?.ObserveInitial(state);
                var session = state != null && state.Connected &&
                    (_enabled && _text.Length > 0 || _lockOffline || _friendPresence?.HasPreferences == true) ? _session() : null;
                if (session == null || _observed != null && !LeagueEncounterReplayService.SessionMatches(_observed, session)) _active?.Cancel();
                if (_running != null && !_running.IsCompleted || session == null || DateTime.UtcNow < _retryAfter) return;
                _observed = session;
                _active = new CancellationTokenSource();
                var active = _active;
                var text = _text;
                var away = _awayOnly;
                var replyEnabled = _enabled && text.Length > 0;
                var lockOffline = _lockOffline;
                var presence = _friendPresence == null ? null : new LeagueFriendPresenceReminder.Observer(_friendPresence, session);
                _presenceObserver = presence;
                _running = Task.Run(async () =>
                {
                    ReplyIdentity replyIdentity = null;
                    try
                    {
                        _offlineLock?.ResetEventBaseline();
                        using (var presenceLifetime = CancellationTokenSource.CreateLinkedTokenSource(active.Token))
                        {
                            var monitor = presence?.RunAsync(presenceLifetime.Token) ?? Task.CompletedTask;
                            try
                            {
                                await LeagueChatEventStream.RunAsync(session, async (message, token) =>
                                {
                                    if (!LeagueEncounterReplayService.SessionMatches(session, _session())) { active.Cancel(); return; }
                                    if (message.FriendsChanged)
                                    {
                                        if (_friendPresence?.HasPreferences == true) presence.Signal();
                                        return;
                                    }
                                    if (message.Availability != null)
                                    {
                                        if (_friendPresence?.HasPreferences == true) presence.VerifyAccount(message.SelfAccountBoundary);
                                        if (message.Availability.Length == 0) replyIdentity = null;
                                        else if (replyEnabled && replyIdentity == null)
                                            replyIdentity = await BindReplyIdentityAsync(token).ConfigureAwait(false);
                                        if (lockOffline && _offlineLock != null)
                                            await _offlineLock.ObserveEventAsync(message.Availability, token, session).ConfigureAwait(false);
                                        return;
                                    }
                                    if (replyIdentity != null)
                                        await ProcessAsync(session, replyIdentity, message, text, away, token, active.Cancel).ConfigureAwait(false);
                                    else if (replyEnabled)
                                        active.Cancel();
                                }, active.Token, async token =>
                                {
                                    presence?.Signal(ready: true, sample: _friendPresence.HasPreferences);
                                    if (replyEnabled) replyIdentity = await BindReplyIdentityAsync(token).ConfigureAwait(false);
                                    if (!lockOffline || _offlineLock == null) return;
                                    var selfPresence = await ReadAsync("/lol-chat/v1/me", token).ConfigureAwait(false);
                                    if (LeagueEncounterReplayService.SessionMatches(session, _session()))
                                        await _offlineLock.ObserveEventAsync(LeagueChatEventStream.Text(selfPresence, "availability"), token, session).ConfigureAwait(false);
                                }, () => _friendPresence?.HasPreferences == true).ConfigureAwait(false);
                            }
                            finally
                            {
                                presenceLifetime.Cancel();
                                await monitor.ConfigureAwait(false);
                            }
                        }
                    }
                    catch (Exception exception)
                    {
                        if (!active.IsCancellationRequested) AppLog.Info("League chat event stream stopped: " + exception.GetType().Name);
                    }
                    finally
                    {
                        lock (_sync)
                        {
                            if (ReferenceEquals(_active, active)) _active = null;
                            _presenceObserver = null;
                            _retryAfter = DateTime.UtcNow.AddSeconds(10);
                        }
                        active.Dispose();
                        presence?.Dispose();
                    }
                });
            }
        }

        internal void RefreshFriendPresence()
        {
            lock (_sync)
            {
                if (_disposed) return;
                _retryAfter = DateTime.MinValue;
                if (_friendPresence?.HasPreferences == true) _presenceObserver?.Signal();
            }
        }

        internal async Task ProcessAsync(LeagueClientSession session, ReplyIdentity identity, LeagueChatMessageEvent incoming,
            string text, bool awayOnly, CancellationToken token, Action identityChanged = null)
        {
            token.ThrowIfCancellationRequested();
            if (identity == null || incoming == null || !LeagueChatEventStream.SafeId(incoming.ConversationId) ||
                !LeagueChatEventStream.SafeId(incoming.MessageId) || incoming.SenderId <= 0 ||
                incoming.SenderId == identity.SummonerId || NormalizeText(text) != text || string.IsNullOrEmpty(text) ||
                NormalizeText(incoming.Body) == text || !LeagueEncounterReplayService.SessionMatches(session, _session()) ||
                !ClaimMessage(identity.Account, incoming.ConversationId, incoming.MessageId) ||
                !CheckReplyBudget(identity.Account, incoming.ConversationId, reserve: false)) return;
            using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                budget.CancelAfter(TimeSpan.FromSeconds(5));
                try
                {
                    var ct = budget.Token;
                    var path = "/lol-chat/v1/conversations/" + Uri.EscapeDataString(incoming.ConversationId);
                    if (!SameIdentity(identity, await ReadReplyIdentityAsync(ct).ConfigureAwait(false), identityChanged)) return;
                    for (var pass = 0; pass < 2; pass++)
                    {
                        var conversation = await ReadAsync(path, ct).ConfigureAwait(false);
                        if (LeagueChatEventStream.Text(conversation, "type") != "chat" ||
                            LeagueChatEventStream.Text(conversation, "id") != incoming.ConversationId) return;
                        if (awayOnly)
                        {
                            var presence = await ReadAsync("/lol-chat/v1/me", ct).ConfigureAwait(false);
                            if (LeagueChatEventStream.Text(presence, "availability") != "away") return;
                        }
                    }
                    if (!SameIdentity(identity, await ReadReplyIdentityAsync(ct).ConfigureAwait(false), identityChanged) ||
                        !LeagueEncounterReplayService.SessionMatches(session, _session())) return;
                    ct.ThrowIfCancellationRequested();
                    if (!CheckReplyBudget(identity.Account, incoming.ConversationId, reserve: true)) return;
                    var response = await _writer.TryReplyAsync(session, incoming.ConversationId, text, ct).ConfigureAwait(false);
                    AppLog.Info("League private auto-reply: " + (response != null && response.StatusCode >= 200 && response.StatusCode < 300 ? "submitted" : "unverified"));
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
            }
        }

        private bool ClaimMessage(string account, string conversation, string message)
        {
            lock (_replyGate)
            {
                var key = account + "/" + conversation + "/" + message;
                if (!_seen.Add(key)) return false;
                _seenOrder.Enqueue(key);
                if (_seenOrder.Count > 512) _seen.Remove(_seenOrder.Dequeue());
                return true;
            }
        }

        private bool CheckReplyBudget(string account, string conversation, bool reserve)
        {
            lock (_replyGate)
            {
                var now = _clock();
                _recentAttempts.RemoveAll(x => now - x.At >= ReplyWindow);
                if (_recentAttempts.Count >= 64) return false;
                var attempts = 0;
                foreach (var item in _recentAttempts)
                    if (item.Account == account && (item.Conversation == conversation || ++attempts >= 4)) return false;
                if (reserve) _recentAttempts.Add(new ReplyAttempt { Account = account, Conversation = conversation, At = now });
                return true;
            }
        }

        private async Task<ReplyIdentity> BindReplyIdentityAsync(CancellationToken token)
        {
            using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                budget.CancelAfter(TimeSpan.FromSeconds(2));
                try { return await ReadReplyIdentityAsync(budget.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception error)
                {
                    AppLog.Info("League private auto-reply identity unavailable: " + error.GetType().Name);
                    return null;
                }
            }
        }

        private async Task<ReplyIdentity> ReadReplyIdentityAsync(CancellationToken token)
        {
            var self = await ReadAsync(LeaguePostGameAutomationController.CurrentSummonerPath, token).ConfigureAwait(false);
            var account = self != null && self.TryGetValue("puuid", out var raw) ? raw as string : null;
            return LeagueSocialManagementService.SafeId(account) &&
                long.TryParse(LeagueChatEventStream.Text(self, "summonerId"), NumberStyles.None, CultureInfo.InvariantCulture,
                    out var id) && id > 0 ? new ReplyIdentity(id, account) : null;
        }

        private static bool SameIdentity(ReplyIdentity expected, ReplyIdentity current, Action changed)
        {
            if (current == null) return false;
            if (expected.SummonerId == current.SummonerId && expected.Account == current.Account) return true;
            changed?.Invoke();
            return false;
        }

        private async Task<Dictionary<string, object>> ReadAsync(string path, CancellationToken token)
        {
            var bytes = await _reader.TryGetBytesAsync(path, token).ConfigureAwait(false);
            if (bytes == null || bytes.Length > 65536) return null;
            try { return new JavaScriptSerializer { MaxJsonLength = 65536, RecursionLimit = 20 }.DeserializeObject(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>; }
            catch (ArgumentException) { return null; }
        }

        public void Dispose()
        {
            lock (_sync) { _disposed = true; _active?.Cancel(); }
        }
    }
}
