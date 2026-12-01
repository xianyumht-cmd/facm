using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Online;
using FACM.League;
using System.Globalization;

namespace FACM.Mayhem
{
    internal static class RiotDataDragonService
    {
        private const string VersionsUrl = "https://ddragon.leagueoflegends.com/api/versions.json";
        private const string CdnBase = "https://ddragon.leagueoflegends.com/cdn/";
        private static readonly HttpClient Client = CreateClient();
        private static readonly MetadataCache Metadata = new MetadataCache();
        private static JavaScriptSerializer CreateJson() => new JavaScriptSerializer
        {
            MaxJsonLength = CancelableHttpContentReader.DefaultTextLimitBytes
        };

        private sealed class MetadataSnapshot
        {
            internal string Version;
            internal Dictionary<string, object> Champions;
            internal Dictionary<string, object> Items;
            internal DateTime SavedUtc;
        }

        private sealed class MetadataCache
        {
            private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
            private readonly object _sync = new object();
            private MetadataSnapshot _current;

            private MetadataSnapshot ReadFresh(DateTime now)
            {
                lock (_sync)
                {
                    if (_current == null) return null;
                    var age = now - _current.SavedUtc;
                    return age >= TimeSpan.Zero && age < TimeSpan.FromMinutes(30) ? _current : null;
                }
            }

            internal async Task<MetadataSnapshot> ReadAsync(
                Func<string, CancellationToken, Task<string>> fetch, Func<DateTime> now, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                var cached = ReadFresh(now());
                if (cached != null) return cached;
                await _gate.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    token.ThrowIfCancellationRequested();
                    cached = ReadFresh(now());
                    if (cached != null) return cached;
                    var versions = CreateJson().Deserialize<string[]>(
                        await fetch(VersionsUrl, token).ConfigureAwait(false));
                    token.ThrowIfCancellationRequested();
                    var version = versions?.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
                    Version parsedVersion;
                    if (string.IsNullOrWhiteSpace(version) || version.Length > 24 ||
                        !Version.TryParse(version, out parsedVersion) || parsedVersion.Build < 0 ||
                        parsedVersion.Revision >= 0 || parsedVersion.ToString() != version) return null;

                    var championsTask = fetch(CdnBase + version + "/data/zh_CN/champion.json", token);
                    var itemsTask = fetch(CdnBase + version + "/data/zh_CN/item.json", token);
                    await Task.WhenAll(championsTask, itemsTask).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    var champions = ReadDictionary(CreateJson().DeserializeObject(championsTask.Result)
                        as Dictionary<string, object>, "data");
                    var items = ReadDictionary(CreateJson().DeserializeObject(itemsTask.Result)
                        as Dictionary<string, object>, "data");
                    if (champions == null || champions.Count == 0 || items == null || items.Count == 0) return null;
                    token.ThrowIfCancellationRequested();
                    var snapshot = new MetadataSnapshot { Version = version, Champions = champions,
                        Items = items, SavedUtc = now() };
                    lock (_sync) _current = snapshot;
                    return snapshot;
                }
                finally { _gate.Release(); }
            }
        }

        internal static async Task<LeagueDraftRangeCatalog> ReadDraftRangesAsync(CancellationToken token)
        {
            var metadata = await Metadata.ReadAsync(GetStringAsync, () => DateTime.UtcNow, token).ConfigureAwait(false);
            if (metadata == null) return null;
            var ranges = new Dictionary<int, int>();
            foreach (var row in metadata.Champions.Values.OfType<Dictionary<string, object>>())
            {
                if (!int.TryParse(ReadString(row, "key"), NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
                    continue;
                var stats = ReadDictionary(row, "stats");
                if (stats == null || !stats.TryGetValue("attackrange", out var value) ||
                    !(value is int range) || range <= 0 || range > 2000) continue;
                if (ranges.ContainsKey(id)) return null;
                ranges[id] = range;
            }
            return ranges.Count == 0 ? null : new LeagueDraftRangeCatalog(metadata.Version, ranges);
        }

        public static async Task EnrichAsync(MayhemChampionResult result, CancellationToken token)
        {
            if (result == null || string.IsNullOrWhiteSpace(result.ChampionSlug)) return;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                var ct = timeout.Token;
                try
                {
                    var metadata = await Metadata.ReadAsync(GetStringAsync, () => DateTime.UtcNow, ct).ConfigureAwait(false);
                    ct.ThrowIfCancellationRequested();
                    if (metadata == null) return;
                    var version = metadata.Version;
                    var champions = metadata.Champions;
                    var items = metadata.Items;

                    var championPair = FindChampion(champions, result.ChampionSlug, result.ChampionName);
                    if (!string.IsNullOrWhiteSpace(championPair.Key) && championPair.Value != null)
                    {
                        var row = championPair.Value;
                        var officialName = ReadString(row, "name");
                        if (!string.IsNullOrWhiteSpace(officialName)) result.ChampionName = officialName;
                        result.ChampionIconUrl = CdnBase + version + "/img/champion/" + Uri.EscapeDataString(championPair.Key) + ".png";
                        result.ChampionSplashUrl = CdnBase + "img/champion/splash/" + Uri.EscapeDataString(championPair.Key) + "_0.jpg";
                    }

                    // Shared metadata is already available; optional champion detail
                    // must not prevent the item and ranking icon projections.
                    ct.ThrowIfCancellationRequested();
                    EnrichItems(result, version, items);
                    EnrichTopTen(result, version, champions);
                    if (!string.IsNullOrWhiteSpace(championPair.Key) && championPair.Value != null &&
                        RiotGameDataService.NeedsSkillFallback(result))
                        await EnrichSkillsAsync(result, version, championPair.Key, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    if (token.IsCancellationRequested) throw;
                }
                catch (Exception exception)
                {
                    Services.AppLog.Info("Riot Data Dragon enrichment skipped: " + exception.Message);
                }
            }
        }

        private static async Task EnrichSkillsAsync(MayhemChampionResult result, string version, string championId, CancellationToken token)
        {
            var json = await GetStringAsync(CdnBase + version + "/data/zh_CN/champion/" + Uri.EscapeDataString(championId) + ".json", token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var root = CreateJson().DeserializeObject(json) as Dictionary<string, object>;
            var data = ReadDictionary(root, "data");
            if (data == null) return;
            object detailObject;
            if (!data.TryGetValue(championId, out detailObject)) return;
            var detail = detailObject as Dictionary<string, object>;
            if (detail == null) return;
            var spells = ReadArray(detail, "spells");
            if (spells == null) return;

            var keys = new[] { "Q", "W", "E", "R" };
            for (var i = 0; i < keys.Length && i < spells.Length; i++)
            {
                var spell = spells[i] as Dictionary<string, object>;
                var image = ReadDictionary(spell, "image");
                var filename = ReadString(image, "full");
                if (!string.IsNullOrWhiteSpace(filename))
                    result.SkillIconUrls[keys[i]] = CdnBase + version + "/img/spell/" + Uri.EscapeDataString(filename);
            }
        }

        private static void EnrichItems(MayhemChampionResult result, string version, Dictionary<string, object> items)
        {
            if (items == null) return;
            var candidates = items.Values.OfType<Dictionary<string, object>>().ToArray();
            var output = new List<string>();
            for (var i = 0; i < result.CoreItems.Count; i++)
            {
                if (i < result.CoreItemIconUrls.Count && !string.IsNullOrWhiteSpace(result.CoreItemIconUrls[i]))
                {
                    output.Add(result.CoreItemIconUrls[i]);
                    continue;
                }
                var filename = RiotGameDataService.ResolveNamedIcon(candidates, result.CoreItems[i],
                    row => ReadString(ReadDictionary(row, "image"), "full"));
                output.Add(string.IsNullOrWhiteSpace(filename) ? null :
                    CdnBase + version + "/img/item/" + Uri.EscapeDataString(filename));
            }
            result.CoreItemIconUrls = output;
        }

        private static void EnrichTopTen(MayhemChampionResult result, string version, Dictionary<string, object> champions)
        {
            if (champions == null) return;
            foreach (var top in result.TopTen)
            {
                var pair = FindChampion(champions, top.Slug, top.Name);
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value == null) continue;
                top.IconUrl = CdnBase + version + "/img/champion/" + Uri.EscapeDataString(pair.Key) + ".png";
                var officialName = ReadString(pair.Value, "name");
                if (!string.IsNullOrWhiteSpace(officialName)) top.Name = officialName;
            }
        }

        private static KeyValuePair<string, Dictionary<string, object>> FindChampion(Dictionary<string, object> champions, string slug, string name)
        {
            if (champions == null) return default(KeyValuePair<string, Dictionary<string, object>>);
            var normalizedSlug = Normalize(slug);
            var normalizedName = Normalize(name);
            foreach (var pair in champions)
            {
                var row = pair.Value as Dictionary<string, object>;
                if (row == null) continue;
                var id = Normalize(ReadString(row, "id"));
                var officialName = Normalize(ReadString(row, "name"));
                var key = Normalize(pair.Key);
                if ((normalizedSlug.Length > 0 && (id == normalizedSlug || key == normalizedSlug || officialName == normalizedSlug)) ||
                    (normalizedName.Length > 0 && officialName == normalizedName))
                    return new KeyValuePair<string, Dictionary<string, object>>(pair.Key, row);
            }
            return default(KeyValuePair<string, Dictionary<string, object>>);
        }

        private static async Task<string> GetStringAsync(string url, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var budget = TimeSpan.FromSeconds(3);
            if (!CloudRouteControl.PublicSourceAllowed(url, ref budget))
                throw new InvalidOperationException("Data Dragon source temporarily disabled.");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(budget);
                using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                using (var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    return await CancelableHttpContentReader.ReadStringAsync(response.Content, deadline.Token).ConfigureAwait(false);
                }
            }
        }

        private static Dictionary<string, object> ReadDictionary(Dictionary<string, object> source, string key)
        {
            if (source == null) return null;
            object value;
            return source.TryGetValue(key, out value) ? value as Dictionary<string, object> : null;
        }

        private static object[] ReadArray(Dictionary<string, object> source, string key)
        {
            if (source == null) return null;
            object value;
            return source.TryGetValue(key, out value) ? value as object[] : null;
        }

        private static string ReadString(Dictionary<string, object> source, string key)
        {
            if (source == null) return null;
            object value;
            return source.TryGetValue(key, out value) && value != null ? Convert.ToString(value) : null;
        }

        private static string Normalize(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var builder = new StringBuilder(value.Length);
            foreach (var c in value.ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(c) || c > 127) builder.Append(c);
            }
            return builder.ToString();
        }

        internal static async Task ValidateMetadataCacheForSmokeTestAsync()
        {
            var model = new MayhemChampionResult
            {
                CoreItems = new List<string> { "Boots", "Existing", "Blade" },
                CoreItemIconUrls = new List<string> { null, "preserved", null }
            };
            Func<string, string, object> item = (name, icon) => new Dictionary<string, object>
            {
                { "name", name }, { "image", new Dictionary<string, object> { { "full", icon } } }
            };
            EnrichItems(model, "16.23.1", new Dictionary<string, object>
            {
                { "1", item("Boots Plus", "wrong.png") }, { "2", item("Boots", "right.png") },
                { "3", item("Blade One", "one.png") }, { "4", item("Blade Two", "two.png") }
            });
            if (model.CoreItemIconUrls[0] != CdnBase + "16.23.1/img/item/right.png" ||
                model.CoreItemIconUrls[1] != "preserved" || model.CoreItemIconUrls[2] != null)
                throw new InvalidOperationException("Data Dragon primary item icon matched a wrong or ambiguous row.");

            var cache = new MetadataCache();
            var now = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);
            var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var versionReads = 0;
            var dataReads = 0;
            Func<string, CancellationToken, Task<string>> fetch = (url, token) =>
            {
                token.ThrowIfCancellationRequested();
                if (url == VersionsUrl)
                {
                    Interlocked.Increment(ref versionReads);
                    entered.TrySetResult(true);
                    return release.Task;
                }
                Interlocked.Increment(ref dataReads);
                return Task.FromResult("{\"data\":{\"fixture\":{\"name\":\"fixture\"}}}");
            };
            using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
            using (var canceled = new CancellationTokenSource())
            {
                var first = cache.ReadAsync(fetch, () => now, deadline.Token);
                try
                {
                    await entered.Task.ConfigureAwait(false);
                    var peer = cache.ReadAsync(fetch, () => now, deadline.Token);
                    var abandoned = cache.ReadAsync(fetch, () => now, canceled.Token);
                    canceled.Cancel();
                    var observed = false;
                    try { await abandoned.ConfigureAwait(false); }
                    catch (OperationCanceledException) { observed = true; }
                    release.TrySetResult("[\"16.23.1\"]");
                    var snapshots = await Task.WhenAll(first, peer).ConfigureAwait(false);
                    if (!observed || versionReads != 1 || dataReads != 2 || snapshots[0] == null ||
                        !ReferenceEquals(snapshots[0], snapshots[1]))
                        throw new InvalidOperationException("Data Dragon metadata refresh duplicated or lost waiter isolation.");
                    if (await cache.ReadAsync(fetch, () => now.AddMinutes(29), deadline.Token).ConfigureAwait(false) != snapshots[0])
                        throw new InvalidOperationException("Fresh Data Dragon metadata was not reused.");
                    var refreshed = await cache.ReadAsync(fetch, () => now.AddMinutes(30), deadline.Token).ConfigureAwait(false);
                    if (refreshed == null || ReferenceEquals(refreshed, snapshots[0]) || versionReads != 2 || dataReads != 4)
                        throw new InvalidOperationException("Expired metadata was not refreshed exactly once.");
                    var invalid = new MetadataCache();
                    var invalidResult = await invalid.ReadAsync((url, token) => Task.FromResult(url == VersionsUrl ?
                        "[\"16.23.1\"]" : "{\"data\":{}}"), () => now, deadline.Token).ConfigureAwait(false);
                    if (invalidResult != null ||
                        await invalid.ReadAsync(fetch, () => now, deadline.Token).ConfigureAwait(false) == null)
                        throw new InvalidOperationException("Incomplete metadata poisoned future refresh.");
                }
                finally { release.TrySetResult("[\"16.23.1\"]"); }
            }
        }

        private static HttpClient CreateClient()
        {
            var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate };
            var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("FACM/3.1");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9,en;q=0.5");
            return client;
        }
    }
}
