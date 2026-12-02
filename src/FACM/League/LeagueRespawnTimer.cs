using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace FACM.League
{
    internal sealed class LeagueRespawnTimerSample
    {
        public bool IsDead { get; set; }
        public double TimeLeftSeconds { get; set; }
        public double TotalTimeSeconds { get; set; }
    }

    internal sealed class LeagueRespawnTimerIdentity
    {
        internal string AccountName;
        internal string InternalName;
    }

    internal static class LeagueRespawnTimerProjection
    {
        internal static string ReadCurrentAccount(byte[] currentSummoner)
        {
            var identity = ReadCurrentIdentity(currentSummoner);
            return identity == null ? null : identity.AccountName;
        }

        internal static LeagueRespawnTimerIdentity ReadCurrentIdentity(byte[] currentSummoner)
        {
            if (currentSummoner == null || currentSummoner.Length == 0 || currentSummoner.Length > 65536)
                return null;
            try
            {
                var data = new JavaScriptSerializer { MaxJsonLength = 65536, RecursionLimit = 12 }
                    .DeserializeObject(Encoding.UTF8.GetString(currentSummoner)) as Dictionary<string, object>;
                if (data == null) return null;
                var gameName = ReadString(data, "gameName");
                var tagLine = ReadString(data, "tagLine");
                var internalName = ReadString(data, "internalName");
                var displayName = ReadString(data, "displayName");
                var account = !string.IsNullOrWhiteSpace(gameName) && !string.IsNullOrWhiteSpace(tagLine)
                    ? gameName.Trim() + "#" + tagLine.Trim()
                    : !string.IsNullOrWhiteSpace(displayName) ? displayName.Trim()
                    : internalName?.Trim();
                if (string.IsNullOrWhiteSpace(account) || account.Length > 128) return null;
                return new LeagueRespawnTimerIdentity
                {
                    AccountName = account,
                    InternalName = !string.IsNullOrWhiteSpace(internalName) && internalName.Trim().Length <= 128
                        ? internalName.Trim() : null
                };
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        internal static LeagueRespawnTimerSample Project(byte[] playerList, string accountName,
            LeagueRespawnTimerSample previous, string internalName = null)
        {
            if (playerList == null || playerList.Length == 0 || playerList.Length > 131072 ||
                string.IsNullOrWhiteSpace(accountName)) return null;

            object parsed;
            try
            {
                parsed = new JavaScriptSerializer { MaxJsonLength = 131072, RecursionLimit = 20 }
                    .DeserializeObject(Encoding.UTF8.GetString(playerList));
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }

            var players = parsed as object[];
            if (players == null) return null;
            Dictionary<string, object> selected = null;
            foreach (var entry in players)
            {
                var player = entry as Dictionary<string, object>;
                if (player == null) continue;
                var riotId = ReadString(player, "riotId");
                var summonerName = ReadString(player, "summonerName");
                var matches = !string.IsNullOrWhiteSpace(riotId)
                    ? SameName(riotId, accountName)
                    : SameName(summonerName, accountName) || SameName(summonerName, internalName);
                if (!matches) continue;
                if (selected != null) return null;
                selected = player;
            }
            if (selected == null) return null;
            object deadValue;
            object timerValue;
            if (!selected.TryGetValue("isDead", out deadValue) || !(deadValue is bool) ||
                !selected.TryGetValue("respawnTimer", out timerValue)) return null;
            double seconds;
            if (!double.TryParse(Convert.ToString(timerValue, CultureInfo.InvariantCulture),
                NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) ||
                double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0 || seconds > 3600) return null;
            if (!(bool)deadValue) return new LeagueRespawnTimerSample();
            var total = previous != null && previous.IsDead
                ? Math.Max(previous.TotalTimeSeconds, seconds) : seconds;
            return new LeagueRespawnTimerSample
            {
                IsDead = true,
                TimeLeftSeconds = seconds,
                TotalTimeSeconds = total
            };
        }

        private static string ReadString(Dictionary<string, object> value, string name)
        {
            object result;
            return value.TryGetValue(name, out result) ? result as string : null;
        }

        private static bool SameName(string candidate, string expected)
        {
            return !string.IsNullOrWhiteSpace(candidate) && !string.IsNullOrWhiteSpace(expected) &&
                string.Equals(candidate.Trim(), expected.Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Read-only loopback Live Client Data endpoint; no LCU credentials or global TLS changes.</summary>
    internal sealed class LeagueLivePlayerListReader : IDisposable
    {
        internal static readonly Uri PlayerListUri = new Uri("https://127.0.0.1:2999/liveclientdata/playerlist");
        internal static readonly Uri EventsUri = new Uri("https://127.0.0.1:2999/liveclientdata/eventdata");
        private readonly HttpClient _client;

        internal LeagueLivePlayerListReader()
        {
            var handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false };
            handler.ServerCertificateCustomValidationCallback = (request, certificate, chain, errors) =>
                request != null && (request.RequestUri == PlayerListUri || request.RequestUri == EventsUri);
            _client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(2), MaxResponseContentBufferSize = 131072 };
        }

        internal Task<byte[]> ReadAsync(CancellationToken token) => ReadAsync(PlayerListUri, 128 * 1024, token);

        internal Task<byte[]> ReadEventsAsync(CancellationToken token) => ReadAsync(EventsUri, 512 * 1024, token);

        private async Task<byte[]> ReadAsync(Uri endpoint, int limit, CancellationToken cancellationToken)
        {
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            try
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(2));
                using (var response = await _client.GetAsync(endpoint, HttpCompletionOption.ResponseHeadersRead,
                    deadline.Token).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > limit) return null;
                    using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var memory = new System.IO.MemoryStream())
                    {
                        var buffer = new byte[4096];
                        int read;
                        while ((read = await stream.ReadAsync(buffer, 0, buffer.Length, deadline.Token).ConfigureAwait(false)) > 0)
                        {
                            if (memory.Length + read > limit) return null;
                            memory.Write(buffer, 0, read);
                        }
                        deadline.Token.ThrowIfCancellationRequested();
                        return memory.ToArray();
                    }
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return null; }
            catch (HttpRequestException) { return null; }
            catch (System.IO.IOException) { return null; }
            catch (ObjectDisposedException) { return null; }
        }

        public void Dispose() { _client.Dispose(); }
    }
}
