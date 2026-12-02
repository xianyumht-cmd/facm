using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace FACM.League
{
    internal interface ILeagueClientWriteApi
    {
        Task<LeagueClientWriteResponse> TrySendJsonAsync(
            string method,
            string path,
            string json,
            CancellationToken cancellationToken);
    }

    internal sealed class LeagueClientWriteResponse
    {
        public int StatusCode { get; set; }
        public byte[] Body { get; set; }

        public bool IsSuccessStatusCode
        {
            get { return StatusCode >= 200 && StatusCode <= 299; }
        }
    }

    internal interface ILeagueLobbyQuitApi
    {
        Task<LeagueClientWriteResponse> TryQuitLobbyAsync(LeagueClientSession expected, CancellationToken token);
    }

    /// <summary>
    /// Minimal authenticated LCU write transport. It deliberately shares the exact same
    /// LeagueClientSessionProvider as the read client, so Gate 2 does not introduce a second
    /// discovery/auth connector. The transport itself hard-fences the only Gate 2 write targets;
    /// forbidden Champ Select actions cannot be reached even if a future caller misuses the API.
    /// </summary>
    internal sealed class LeagueClientWriteApiClient : ILeagueClientWriteApi, IDisposable
    {
        internal const string ReconnectPath = "/lol-gameflow/v1/reconnect";
        private const string QuitLobbyPath = "/process-control/v1/process/quit";
        private const string MySelectionPath = "/lol-champ-select/v1/session/my-selection";
        private const string PerkPagesPath = "/lol-perks/v1/pages";
        private const string PerkCreatePath = "/lol-perks/v1/pages/";
        private const string PerkCurrentPagePath = "/lol-perks/v1/currentpage";

        private readonly LeagueClientSessionProvider _sessions;
        private readonly LeagueSessionHttpClientPool _clients = new LeagueSessionHttpClientPool();
        private bool _disposed;

        public LeagueClientWriteApiClient(LeagueClientSessionProvider sessions)
        {
            _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        }

        public Task<LeagueClientWriteResponse> TrySendJsonAsync(
            string method,
            string path,
            string json,
            CancellationToken cancellationToken)
        {
            return SendAsync(method, path, json, null, cancellationToken);
        }

        internal Task<LeagueClientWriteResponse> TryReconnectAsync(LeagueClientSession expected, CancellationToken cancellationToken)
        {
            return expected == null ? Task.FromResult<LeagueClientWriteResponse>(null)
                : SendAsync("POST", ReconnectPath, null, expected, cancellationToken);
        }

        internal Task<LeagueClientWriteResponse> TryQuitLobbyAsync(LeagueClientSession expected, CancellationToken token)
        {
            return expected == null ? Task.FromResult<LeagueClientWriteResponse>(null)
                : SendAsync("POST", QuitLobbyPath, null, expected, token);
        }

        private async Task<LeagueClientWriteResponse> SendAsync(
            string method, string path, string json, LeagueClientSession expected, CancellationToken cancellationToken)
        {
            var verb = (method ?? string.Empty).Trim().ToUpperInvariant();
            var normalizedPath = NormalizePath(path);
            var quitLobby = normalizedPath == QuitLobbyPath;
            if (quitLobby ? expected == null || verb != "POST" : !IsAllowedTarget(verb, normalizedPath))
                throw new ArgumentException("LCU write target is not allowed by the Gate 2 transport.", nameof(path));

            cancellationToken.ThrowIfCancellationRequested();
            var session = _sessions.GetSession();
            if (session == null || (expected != null && !(quitLobby
                ? LeagueEncounterReplayService.SessionMatches(expected, session)
                : LeagueMatchmakingAutomationController.SameOwner(expected, session)))) return null;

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
                    using (var request = new HttpRequestMessage(new HttpMethod(verb), normalizedPath))
                    {
                        var bodyless = quitLobby || normalizedPath == ReconnectPath;
                        if (!bodyless)
                            request.Content = new StringContent(json ?? string.Empty, Encoding.UTF8, "application/json");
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
                                Body = bodyless ? null : await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false)
                            };
                        }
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

        internal static bool IsAllowedTargetForSmokeTest(string method, string path)
        {
            return IsAllowedTarget(
                (method ?? string.Empty).Trim().ToUpperInvariant(),
                NormalizePath(path));
        }

        private static bool IsAllowedTarget(string verb, string normalizedPath)
        {
            if (string.Equals(verb, "POST", StringComparison.Ordinal) &&
                string.Equals(normalizedPath, ReconnectPath, StringComparison.Ordinal))
                return true;

            if (string.Equals(verb, "PATCH", StringComparison.Ordinal) &&
                string.Equals(normalizedPath, MySelectionPath, StringComparison.Ordinal))
                return true;

            if (string.Equals(verb, "POST", StringComparison.Ordinal) &&
                string.Equals(normalizedPath, PerkCreatePath, StringComparison.Ordinal))
                return true;

            if (string.Equals(verb, "PUT", StringComparison.Ordinal) &&
                string.Equals(normalizedPath, PerkCurrentPagePath, StringComparison.Ordinal))
                return true;

            if (!string.Equals(verb, "PUT", StringComparison.Ordinal) ||
                !normalizedPath.StartsWith(PerkPagesPath + "/", StringComparison.Ordinal))
                return false;

            var suffix = normalizedPath.Substring((PerkPagesPath + "/").Length);
            int pageId;
            return suffix.Length > 0 &&
                   suffix.IndexOfAny(new[] { '/', '?', '#' }) < 0 &&
                   int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out pageId) &&
                   pageId > 0;
        }

        private static string NormalizePath(string path)
        {
            var value = (path ?? string.Empty).Trim();
            if (value.Length == 0) return "/";
            return value.StartsWith("/", StringComparison.Ordinal) ? value : "/" + value;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _clients.Dispose();
        }
    }
}
