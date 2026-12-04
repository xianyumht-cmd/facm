using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FACM.Services;
using FACM.Online;

namespace FACM.League
{
    internal sealed class LeaguePublicDataResponse
    {
        public byte[] Bytes { get; set; }
        public string Route { get; set; }
        public bool FromCache { get; set; }
        public bool IsStale { get; set; }
        public long DurationMs { get; set; }

        public string ReadUtf8()
        {
            return Bytes == null ? null : Encoding.UTF8.GetString(Bytes);
        }
    }

    // Shared transport for public, unauthenticated LOL web data only.
    // Never route localhost/LCU traffic, credentials, cookies or writes through this class.
    internal static class LeaguePublicDataTransport
    {
        private const long MaximumBodyBytes = 12L * 1024L * 1024L;
        private static readonly TimeSpan FreshCacheAge = TimeSpan.FromMinutes(15);
        private static readonly TimeSpan StaleCacheAge = TimeSpan.FromHours(24);
        private static readonly string[] AllowedHostSuffixes =
        {
            "op.gg",
            "opgg.gg",
            "communitydragon.org",
            "arammayhem.com",
            "hexdata.com.cn"
        };
        private static readonly HttpClient Client = CreateClient();
        private static readonly ReadFlightRegistry Flights = new ReadFlightRegistry();
        private static readonly SemaphoreSlim CacheReadGate = new SemaphoreSlim(4, 4);
        private static readonly SemaphoreSlim CacheWriteGate = new SemaphoreSlim(1, 1);
        private const int MaximumCacheEntries = 512;
        private const long MaximumCacheBytes = 256L * 1024 * 1024;

        public static async Task<LeaguePublicDataResponse> GetAsync(
            string url,
            TimeSpan timeout,
            CancellationToken cancellationToken,
            bool allowStale = true)
        {
            var metrics = LeagueReadMetrics.Public;
            var started = metrics.Begin();
            var outcome = LeagueReadMetrics.Outcome.Unavailable;
            var bytes = 0;
            try
            {
                var result = await GetCoreAsync(url, timeout, cancellationToken, allowStale).ConfigureAwait(false);
                if (result != null)
                {
                    bytes = result.Bytes == null ? 0 : result.Bytes.Length;
                    if (bytes > 0)
                        outcome = result.IsStale ? LeagueReadMetrics.Outcome.Stale :
                            result.FromCache ? LeagueReadMetrics.Outcome.Fresh : LeagueReadMetrics.Outcome.Direct;
                }
                return result;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                outcome = LeagueReadMetrics.Outcome.Canceled;
                throw;
            }
            finally { metrics.Finish(started, outcome, bytes); }
        }

        private static async Task<LeaguePublicDataResponse> GetCoreAsync(
            string url, TimeSpan timeout, CancellationToken cancellationToken, bool allowStale)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || !IsApproved(uri))
                throw new InvalidDataException("LOL 公共数据地址不在允许范围内。");

            var cachePath = ResolveCachePath(uri);
            var cached = await ReadCacheAsync(cachePath, FreshCacheAge, false, cancellationToken).ConfigureAwait(false);
            if (cached != null) return cached;

            using (await Flights.EnterAsync(uri.AbsoluteUri, cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                cached = await ReadCacheAsync(cachePath, FreshCacheAge, false, cancellationToken).ConfigureAwait(false);
                if (cached != null) return cached;

                var started = Stopwatch.StartNew();
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!CloudRouteControl.PublicSourceAllowed(uri.AbsoluteUri, ref timeout))
                        throw new InvalidOperationException("Public source temporarily disabled.");
                    var bytes = await DownloadAsync(uri, timeout, cancellationToken).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    await WriteCacheAsync(cachePath, bytes, cancellationToken).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    started.Stop();
                    AppLog.Info("LOL public data source succeeded: direct; host=" + uri.Host + "; ms=" + started.ElapsedMilliseconds);
                    return new LeaguePublicDataResponse
                    {
                        Bytes = bytes,
                        Route = "direct",
                        FromCache = false,
                        IsStale = false,
                        DurationMs = started.ElapsedMilliseconds
                    };
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    started.Stop();
                    cached = allowStale
                        ? await ReadCacheAsync(cachePath, StaleCacheAge, true, cancellationToken).ConfigureAwait(false)
                        : null;
                    if (cached != null)
                    {
                        AppLog.Info("LOL public data fallback: stale-cache; host=" + uri.Host + "; ms=" + started.ElapsedMilliseconds + "; error=" + exception.GetType().Name);
                        return cached;
                    }
                    AppLog.Info("LOL public data source failed: direct; host=" + uri.Host + "; ms=" + started.ElapsedMilliseconds + "; error=" + exception.GetType().Name);
                    throw;
                }
            }
        }

        public static async Task<byte[]> TryGetBytesAsync(
            string url,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            try
            {
                var response = await GetAsync(url, timeout, cancellationToken, true).ConfigureAwait(false);
                return response == null ? null : response.Bytes;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return null;
            }
        }

        internal static void ValidateForSmokeTest()
        {
            Require(IsApproved(new Uri("https://op.gg/zh-cn/lol/modes/aram-mayhem/ashe/augments")), "OP.GG page must be allowed.");
            Require(IsApproved(new Uri("https://opgg.gg/en/champions-tier/aram")), "Ordinary ARAM source must be allowed.");
            Require(IsApproved(new Uri("https://lol-api-champion.op.gg/api/champions/ranked/1")), "OP.GG API must be allowed.");
            Require(IsApproved(new Uri("https://raw.communitydragon.org/latest/game/assets/test.png")), "CommunityDragon must be allowed.");
            Require(!IsApproved(new Uri("http://op.gg/")), "HTTP must be rejected.");
            Require(!IsApproved(new Uri("https://127.0.0.1:2999/liveclientdata/allgamedata")), "Local client traffic must be rejected.");
            Require(!IsApproved(new Uri("https://localhost:2999/")), "localhost must be rejected.");
            Require(IsApproved(new Uri("https://akari-api.yuru-yuri.com/config/v1/sgp/league-servers")), "Akari SGP catalog must use an approved HTTPS host.");
            Require(IsApproved(new Uri("https://akari-api.yuru-yuri.com/config/v1/sgp/supported-queues")),
                "Supported queue catalog must use the exact approved HTTPS resource.");
            Require(!IsApproved(new Uri("https://akari-api.yuru-yuri.com/config/v1/sgp/unknown")),
                "Unrecognized SGP public resources must remain blocked.");
            Require(IsApproved(new Uri("https://akari-api.yuru-yuri.com/config/v1/auto-select/groups")),
                "Akari auto-select group catalog must use the exact approved HTTPS resource.");
            Require(!IsApproved(new Uri("https://akari-api.yuru-yuri.com/config/v1/auto-select/other")),
                "Unknown auto-select public resources must remain blocked.");
            Require(!IsApproved(new Uri("https://child.akari-api.yuru-yuri.com/")), "Only the exact Akari API host is permitted.");
            Require(!IsApproved(new Uri("https://akari-api.yuru-yuri.com:444/config/v1/sgp/league-servers")) &&
                !IsApproved(new Uri("https://akari-api.yuru-yuri.com/config/v1/app/feature-gates")),
                "Akari catalog transport must reject unrelated ports and paths.");
            Require(!IsApproved(new Uri("https://example.com/")), "Unknown public hosts must be rejected.");
            ReadFlightRegistry.ValidateForSmokeTestAsync().GetAwaiter().GetResult();
            ValidateCacheForSmokeTest();
            ValidateRedirectsAsync().GetAwaiter().GetResult();
        }

        private static async Task<byte[]> DownloadAsync(Uri uri, TimeSpan timeout, CancellationToken cancellationToken)
        {
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                linked.CancelAfter(timeout <= TimeSpan.Zero ? TimeSpan.FromSeconds(6) : timeout);
                try
                {
                    return await DownloadApprovedAsync(Client, uri, linked.Token, LeagueReadMetrics.Public).ConfigureAwait(false);
                }
                catch (Exception exception) when (linked.IsCancellationRequested &&
                    FACM.Mayhem.CancelableHttpContentReader.IsCancellationSideEffect(exception))
                {
                    throw new OperationCanceledException("Public source request cancelled.", exception, linked.Token);
                }
            }
        }

        private static async Task<byte[]> DownloadApprovedAsync(HttpClient client, Uri uri, CancellationToken token, LeagueReadMetrics metrics = null)
        {
            const int maximumRedirects = 5;
            var visited = new HashSet<string>(StringComparer.Ordinal);
            for (var redirects = 0; redirects <= maximumRedirects; redirects++)
            {
                token.ThrowIfCancellationRequested();
                if (!IsApproved(uri) || !visited.Add(uri.AbsoluteUri))
                    throw new InvalidDataException("Public source redirect is not approved or repeats.");
                using (var request = new HttpRequestMessage(HttpMethod.Get, uri))
                {
                    request.Headers.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9,en;q=0.7");
                    if (metrics != null) metrics.HttpSend();
                    using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
                    {
                        var status = (int)response.StatusCode;
                        if (status == 301 || status == 302 || status == 303 || status == 307 || status == 308)
                        {
                            Uri next;
                            var location = response.Headers.Location;
                            if (redirects == maximumRedirects || location == null ||
                                !Uri.TryCreate(uri, location, out next) || !IsApproved(next))
                                throw new InvalidDataException("Public source redirect is not approved or exceeds the limit.");
                            uri = next;
                            continue;
                        }
                        response.EnsureSuccessStatusCode();
                        return await FACM.Mayhem.CancelableHttpContentReader.ReadBytesAsync(
                            response.Content, token, (int)MaximumBodyBytes).ConfigureAwait(false);
                    }
                }
            }
            throw new InvalidDataException("Public source redirect limit exceeded.");
        }

        private sealed class RedirectFixtureHandler : HttpMessageHandler
        {
            private readonly Func<Uri, int, HttpResponseMessage> _response;
            internal int Calls;

            internal RedirectFixtureHandler(Func<Uri, int, HttpResponseMessage> response) { _response = response; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                return Task.FromResult(_response(request.RequestUri, ++Calls));
            }
        }

        private static HttpResponseMessage Redirect(string target)
        {
            var response = new HttpResponseMessage(HttpStatusCode.Redirect);
            response.Headers.Location = new Uri(target, UriKind.RelativeOrAbsolute);
            return response;
        }

        private static async Task ValidateRedirectsAsync()
        {
            var origin = new Uri("https://op.gg/first");
            using (var handler = new RedirectFixtureHandler((uri, count) => count == 1 ? Redirect("/next") :
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[] { 7 }) }))
            using (var client = new HttpClient(handler, false))
            {
                var metrics = new LeagueReadMetrics();
                var started = metrics.Begin();
                var bytes = await DownloadApprovedAsync(client, origin, CancellationToken.None, metrics).ConfigureAwait(false);
                metrics.Finish(started, LeagueReadMetrics.Outcome.Direct, bytes.Length);
                var aggregate = new StringBuilder();
                metrics.Append(aggregate, "fixture");
                Require(handler.Calls == 2 && bytes.SequenceEqual(new byte[] { 7 }) &&
                    aggregate.ToString().Contains(";Started=1;Active=0;HttpSendAttempts=2;Direct=1;"),
                    "Approved public redirect or HTTP send accounting failed.");
            }
            foreach (var target in new[] { "http://op.gg/next", "https://127.0.0.1/next",
                "https://example.com/next", "https://user:pass@op.gg/next", "https://op.gg/first",
                "https://akari-api.yuru-yuri.com/config/v1/sgp/unknown" })
            {
                using (var handler = new RedirectFixtureHandler((uri, count) => Redirect(target)))
                using (var client = new HttpClient(handler, false))
                {
                    try
                    {
                        await DownloadApprovedAsync(client, origin, CancellationToken.None).ConfigureAwait(false);
                        throw new InvalidOperationException("Invalid public redirect accepted.");
                    }
                    catch (InvalidDataException) { }
                    Require(handler.Calls == 1, "Invalid public redirect reached its destination.");
                }
            }
            using (var handler = new RedirectFixtureHandler((uri, count) => Redirect("/hop-" + count)))
            using (var client = new HttpClient(handler, false))
            {
                try
                {
                    await DownloadApprovedAsync(client, origin, CancellationToken.None).ConfigureAwait(false);
                    throw new InvalidOperationException("Unbounded public redirect accepted.");
                }
                catch (InvalidDataException) { }
                Require(handler.Calls == 6, "Public redirect limit changed.");
            }
        }

        private static bool IsApproved(Uri uri)
        {
            if (uri == null || !uri.IsAbsoluteUri || uri.Scheme != Uri.UriSchemeHttps || uri.IsLoopback ||
                !string.IsNullOrEmpty(uri.UserInfo)) return false;
            var host = (uri.Host ?? string.Empty).TrimEnd('.').ToLowerInvariant();
            if (host.Length == 0 || IPAddress.TryParse(host, out _)) return false;
            if (host == "akari-api.yuru-yuri.com")
                return uri.Port == 443 &&
                    (uri.AbsolutePath == "/config/v1/sgp/league-servers" ||
                     uri.AbsolutePath == "/config/v1/sgp/supported-queues" ||
                     uri.AbsolutePath == "/config/v1/auto-select/groups") &&
                    uri.Query.Length == 0 && uri.Fragment.Length == 0;
            return AllowedHostSuffixes.Any(suffix =>
                string.Equals(host, suffix, StringComparison.OrdinalIgnoreCase) ||
                host.EndsWith("." + suffix, StringComparison.OrdinalIgnoreCase));
        }

        private static string ResolveCachePath(Uri uri)
        {
            try
            {
                // Resolve without touching unrelated runtime directories. Only a
                // successful download attempts to create its own cache directory.
                return Path.Combine(RuntimePaths.CacheDirectory, "league-public", CacheKey(uri.AbsoluteUri) + ".bin");
            }
            catch { return null; }
        }

        private static async Task<LeaguePublicDataResponse> ReadCacheAsync(
            string path, TimeSpan maxAge, bool stale, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(path)) return null;
            await CacheReadGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var result = await Task.Run(() => ReadCache(path, maxAge, stale, token), token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return result;
            }
            finally { CacheReadGate.Release(); }
        }

        private static LeaguePublicDataResponse ReadCache(
            string path, TimeSpan maxAge, bool stale, CancellationToken token)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                if (!File.Exists(path)) return null;
                var age = DateTime.UtcNow - File.GetLastWriteTimeUtc(path);
                if (age < TimeSpan.Zero || age > maxAge) return null;
                byte[] bytes;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                {
                    var length = stream.Length;
                    if (length <= 0 || length > MaximumBodyBytes) return null;
                    bytes = new byte[(int)length];
                    var offset = 0;
                    while (offset < bytes.Length)
                    {
                        token.ThrowIfCancellationRequested();
                        var read = stream.Read(bytes, offset, Math.Min(81920, bytes.Length - offset));
                        if (read == 0) return null;
                        offset += read;
                    }
                    if (stream.ReadByte() != -1) return null;
                }
                token.ThrowIfCancellationRequested();
                return new LeaguePublicDataResponse
                {
                    Bytes = bytes, Route = stale ? "stale-cache" : "fresh-cache",
                    FromCache = true, IsStale = stale, DurationMs = 0
                };
            }
            catch (OperationCanceledException) { throw; }
            catch { return null; }
        }

        private static async Task WriteCacheAsync(string path, byte[] bytes, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(path) || bytes == null || bytes.Length == 0 || bytes.LongLength > MaximumBodyBytes) return;
            await CacheWriteGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                await Task.Run(() => WriteCache(path, bytes, token), token).ConfigureAwait(false);
            }
            finally { CacheWriteGate.Release(); }
        }

        private static void WriteCache(string path, byte[] bytes, CancellationToken token)
        {
            var temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                token.ThrowIfCancellationRequested();
                var directory = Path.GetDirectoryName(path);
                Directory.CreateDirectory(directory);
                if (!OwnedFileRetention.IsPlainDirectory(directory) ||
                    (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)) return;
                if (!StorageCapacity.HasRoom(path, bytes.LongLength, StorageCapacity.OptionalReserveBytes)) return;
                var admission = TrimCache(directory, MaximumCacheEntries - 1, MaximumCacheBytes - bytes.LongLength, token);
                if (admission.State != "complete") return;
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    for (var offset = 0; offset < bytes.Length;)
                    {
                        token.ThrowIfCancellationRequested();
                        var count = Math.Min(81920, bytes.Length - offset);
                        stream.Write(bytes, offset, count);
                        offset += count;
                    }
                }
                token.ThrowIfCancellationRequested();
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            catch (OperationCanceledException) { throw; }
            catch { } // Persistence is optional; a valid response remains usable.
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch { }
            }
        }

        private static bool OwnedCacheName(string name)
        {
            return name.Length == 68 && name.EndsWith(".bin", StringComparison.OrdinalIgnoreCase) &&
                name.Substring(0, 64).All(Uri.IsHexDigit);
        }

        private static StorageSweepResult TrimCache(string directory, int entryLimit, long byteLimit,
            CancellationToken token = default(CancellationToken), bool preview = false, string expectedPlan = null)
        {
            var now = DateTime.UtcNow;
            return OwnedFileRetention.Sweep(directory, OwnedCacheName,
                file => now < file.LastWriteTimeUtc || now - file.LastWriteTimeUtc > StaleCacheAge ||
                    file.Length <= 0 || file.Length > MaximumBodyBytes,
                file => false, entryLimit, byteLimit, preview, token, expectedPlan);
        }

        internal static StorageSweepResult MaintainDiskCache(CancellationToken token, bool preview = false, string expectedPlan = null)
        {
            if (!CacheWriteGate.Wait(0, token)) return new StorageSweepResult { State = "writer_busy" };
            try
            {
                var directory = Path.Combine(RuntimePaths.CacheDirectory, "league-public");
                var result = TrimCache(directory, MaximumCacheEntries, MaximumCacheBytes, token, preview, expectedPlan);
                if (preview || expectedPlan != null) return result;
                var now = DateTime.UtcNow;
                var temporaryResult = OwnedFileRetention.Sweep(directory, name =>
                    name.Length == 105 && OwnedCacheName(name.Substring(0, 68)) &&
                    name.Substring(68, 5) == ".tmp-" && name.Substring(73).All(Uri.IsHexDigit),
                    file => now - file.LastWriteTimeUtc > TimeSpan.FromDays(1), file => false,
                    int.MaxValue, long.MaxValue, false, token);
                return result.Include(temporaryResult);
            }
            finally { CacheWriteGate.Release(); }
        }

        private static void ValidateCacheForSmokeTest()
        {
            var directory = Path.Combine(Path.GetTempPath(), "ggman-public-cache-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var first = Path.Combine(directory, CacheKey("first") + ".bin");
                var second = Path.Combine(directory, CacheKey("second") + ".bin");
                var unrelated = Path.Combine(directory, "unrelated.bin");
                var token = CancellationToken.None;
                WriteCache(first, new byte[] { 1, 2 }, token);
                WriteCache(first, new byte[] { 3, 4, 5 }, token);
                var result = ReadCache(first, FreshCacheAge, false, token);
                Require(result != null && result.Bytes.SequenceEqual(new byte[] { 3, 4, 5 }) &&
                    result.FromCache && !result.IsStale, "Public cache replacement failed.");
                File.SetLastWriteTimeUtc(first, DateTime.UtcNow.AddHours(-1));
                Require(ReadCache(first, FreshCacheAge, false, token) == null &&
                    ReadCache(first, StaleCacheAge, true, token).IsStale, "Public cache age contract changed.");
                WriteCache(second, new byte[] { 6, 7 }, token);
                File.WriteAllBytes(unrelated, new byte[] { 9 });
                TrimCache(directory, 2, 2);
                Require(!File.Exists(first) && File.Exists(second) && File.Exists(unrelated), "Public cache eviction failed.");
                using (var stream = File.Create(first)) stream.SetLength(MaximumBodyBytes + 1);
                Require(ReadCache(first, FreshCacheAge, false, token) == null, "Oversized public cache accepted.");
                TrimCache(directory, 2, 2);
                Require(!File.Exists(first) && Directory.GetFiles(directory, "*.tmp-*").Length == 0,
                    "Invalid public cache or temporary file retained.");
                using (var canceled = new CancellationTokenSource())
                {
                    canceled.Cancel();
                    try
                    {
                        WriteCache(second, new byte[] { 8 }, canceled.Token);
                        throw new InvalidOperationException("Canceled cache write succeeded.");
                    }
                    catch (OperationCanceledException) { }
                }
                Require(ReadCache(second, FreshCacheAge, false, token).Bytes.SequenceEqual(new byte[] { 6, 7 }),
                    "Canceled write replaced valid cache.");
                // A file occupying the parent directory is a deterministic
                // unavailable-cache fixture that needs no permission changes.
                var unavailable = Path.Combine(unrelated, "cache.bin");
                WriteCache(unavailable, new byte[] { 1 }, token);
                Require(ReadCache(unavailable, FreshCacheAge, false, token) == null,
                    "Unavailable public cache did not behave as a cache miss.");
            }
            finally { Directory.Delete(directory, true); }
        }

        private static string CacheKey(string value)
        {
            using (var algorithm = SHA256.Create())
            {
                var bytes = algorithm.ComputeHash(Encoding.UTF8.GetBytes(value ?? string.Empty));
                return BitConverter.ToString(bytes).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        private static HttpClient CreateClient()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                AllowAutoRedirect = false,
                UseCookies = false
            };
            var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "FACM/3.5 PublicData");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "*/*");
            return client;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }

    internal sealed class LeaguePublicOpggBuildApi : IOpggBuildApi
    {
        private const string BaseUrl = "https://lol-api-champion.op.gg";

        public Task<byte[]> TryGetBytesAsync(string path, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(path)) return Task.FromResult<byte[]>(null);
            var url = path.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? path
                : BaseUrl.TrimEnd('/') + "/" + path.TrimStart('/');
            return LeaguePublicDataTransport.TryGetBytesAsync(url, TimeSpan.FromSeconds(6), cancellationToken);
        }
    }
}
