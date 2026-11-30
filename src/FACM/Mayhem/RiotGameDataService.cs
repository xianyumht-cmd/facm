using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.League;
using FACM.Services;
using FACM.Online;

namespace FACM.Mayhem
{
    internal static class RiotGameDataService
    {
        private const string CommunityDragonBase = "https://raw.communitydragon.org/latest/plugins/rcp-be-lol-game-data/global/zh_cn/v1/";
        private const string CommunityDragonAssetBase = "https://raw.communitydragon.org/latest/plugins/rcp-be-lol-game-data/global/default/";
        private static readonly HttpClient PublicClient = CreatePublicClient();
        private static JavaScriptSerializer CreateJson() => new JavaScriptSerializer
        {
            MaxJsonLength = CancelableHttpContentReader.DefaultTextLimitBytes
        };

        public static async Task EnrichAsync(
            MayhemChampionResult result,
            ILeagueClientApi leagueClient,
            CancellationToken token)
        {
            if (result == null || string.IsNullOrWhiteSpace(result.ChampionSlug)) return;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(5));
                var ct = timeout.Token;
                var started = new List<Task>();
                try
                {
                    // Base ARAM balance is supplementary and independent from the
                    // Mayhem ranking pipeline. Start it before visual metadata so
                    // the added complete-state lookup does not extend the critical path.
                    var baseBalanceTask = OpggAramBaseBalanceService.EnrichAsync(result, ct);
                    started.Add(baseBalanceTask);
                    await RiotDataDragonService.EnrichAsync(result, ct).ConfigureAwait(false);
                    ct.ThrowIfCancellationRequested();

                    var needChampionFallback = string.IsNullOrWhiteSpace(result.ChampionIconUrl) ||
                                               string.IsNullOrWhiteSpace(result.ChampionSplashUrl) ||
                                               NeedsSkillFallback(result) ||
                                               result.TopTen.Any(item => string.IsNullOrWhiteSpace(item.IconUrl));
                    var needItemFallback = NeedsItemFallback(result);

                    var championsTask = needChampionFallback
                        ? ReadGameDataAsync("champion-summary.json", leagueClient, ct)
                        : Task.FromResult<object>(null);
                    var itemsTask = needItemFallback
                        ? ReadGameDataAsync("items.json", leagueClient, ct)
                        : Task.FromResult<object>(null);
                    var augmentsTask = result.Augments.Count > 0
                        ? ReadGameDataAsync("cherry-augments.json", leagueClient, ct)
                        : Task.FromResult<object>(null);
                    started.Add(championsTask);
                    started.Add(itemsTask);
                    started.Add(augmentsTask);
                    await Task.WhenAll(championsTask, itemsTask, augmentsTask, baseBalanceTask).ConfigureAwait(false);
                    ct.ThrowIfCancellationRequested();

                    var champions = AsArray(championsTask.Result);
                    if (champions != null)
                    {
                        var champion = FindChampion(champions, result.ChampionSlug, result.ChampionName);
                        if (champion != null)
                        {
                            if (string.IsNullOrWhiteSpace(result.ChampionName))
                            {
                                var officialName = ReadString(champion, "name");
                                if (!string.IsNullOrWhiteSpace(officialName)) result.ChampionName = officialName;
                            }
                            if (string.IsNullOrWhiteSpace(result.ChampionIconUrl))
                                result.ChampionIconUrl = AssetReference(ReadString(champion, "squarePortraitPath"));

                            var id = ReadInt(champion, "id");
                            if (id > 0 && (string.IsNullOrWhiteSpace(result.ChampionSplashUrl) || NeedsSkillFallback(result)))
                            {
                                var detail = await ReadGameDataAsync(
                                    "champions/" + id + ".json",
                                    leagueClient,
                                    ct).ConfigureAwait(false) as Dictionary<string, object>;
                                ct.ThrowIfCancellationRequested();
                                if (ReadInt(detail, "id") == id) EnrichChampionDetailFallback(result, detail);
                            }
                        }
                        EnrichTopTenFallback(result, champions);
                    }

                    EnrichItemsFallback(result, AsArray(itemsTask.Result));
                    EnrichAugments(result, AsArray(augmentsTask.Result));
                }
                catch (OperationCanceledException)
                {
                    if (token.IsCancellationRequested) throw;
                    AppLog.Info("Mayhem visual metadata enrichment timed out; card will use available images.");
                }
                catch (Exception exception)
                {
                    AppLog.Info("Mayhem visual metadata enrichment skipped: " + exception.Message);
                }
                finally
                {
                    await CancelableHttpContentReader.CancelAndObserveSourcesAsync(timeout, started).ConfigureAwait(false);
                }
                token.ThrowIfCancellationRequested();
            }
        }

        public static async Task<string> ResolveChampionNameAsync(
            int championId,
            ILeagueClientApi leagueClient,
            CancellationToken token)
        {
            if (championId <= 0) return null;
            try
            {
                var detail = await ReadGameDataAsync(
                    "champions/" + championId + ".json", leagueClient, token).ConfigureAwait(false) as Dictionary<string, object>;
                var name = ReadString(detail, "name");
                return string.IsNullOrWhiteSpace(name) ? null : name.Trim();
            }
            catch (OperationCanceledException) { throw; }
            catch { return null; }
        }

        public static async Task<byte[]> DownloadImageAsync(
            string reference,
            ILeagueClientApi leagueClient,
            CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(reference)) return null;
            if (reference.StartsWith("lcu:", StringComparison.OrdinalIgnoreCase))
            {
                var path = reference.Substring(4);
                var local = leagueClient == null
                    ? null
                    : await leagueClient.TryGetBytesAsync(path, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (local != null && local.Length > 0 &&
                    local.Length <= CancelableHttpContentReader.DefaultImageLimitBytes) return local;
                reference = ToPublicAssetUrl(path);
            }

            try
            {
                token.ThrowIfCancellationRequested();
                var budget = TimeSpan.FromSeconds(5);
                if (!CloudRouteControl.PublicSourceAllowed(reference, ref budget)) return null;
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    deadline.CancelAfter(budget);
                    using (var request = new HttpRequestMessage(HttpMethod.Get, reference))
                    using (var response = await PublicClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode) return null;
                        return await CancelableHttpContentReader.ReadBytesAsync(
                            response.Content, deadline.Token, CancelableHttpContentReader.DefaultImageLimitBytes).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                if (token.IsCancellationRequested) throw;
                return null;
            }
            catch
            {
                return null;
            }
        }

        private static async Task<object> ReadGameDataAsync(
            string relativePath,
            ILeagueClientApi leagueClient,
            CancellationToken token)
        {
            var lcuPath = "/lol-game-data/assets/v1/" + relativePath.TrimStart('/');
            var local = await TryReadLcuTextAsync(lcuPath, leagueClient, token).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(local))
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    if (local.Length <= CancelableHttpContentReader.DefaultTextLimitBytes)
                    {
                        var parsed = CreateJson().DeserializeObject(local);
                        if (parsed != null) return parsed;
                    }
                }
                catch { }
            }

            try
            {
                token.ThrowIfCancellationRequested();
                var url = CommunityDragonBase + relativePath;
                var budget = TimeSpan.FromSeconds(5);
                if (!CloudRouteControl.PublicSourceAllowed(url, ref budget)) return null;
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    deadline.CancelAfter(budget);
                    using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                    using (var response = await PublicClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode) return null;
                        var text = await CancelableHttpContentReader.ReadStringAsync(response.Content, deadline.Token).ConfigureAwait(false);
                        deadline.Token.ThrowIfCancellationRequested();
                        return CreateJson().DeserializeObject(text);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                if (token.IsCancellationRequested) throw;
                return null;
            }
            catch
            {
                return null;
            }
        }

        private static async Task<string> TryReadLcuTextAsync(
            string path,
            ILeagueClientApi leagueClient,
            CancellationToken token)
        {
            if (leagueClient == null) return null;
            var bytes = await leagueClient.TryGetBytesAsync(path, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return bytes == null || bytes.Length > CancelableHttpContentReader.DefaultTextLimitBytes ?
                null : Encoding.UTF8.GetString(bytes);
        }

        private static Dictionary<string, object> FindChampion(object[] champions, string slug, string name)
        {
            if (champions == null) return null;
            var normalizedSlug = Normalize(slug);
            var normalizedName = Normalize(name);
            return champions.OfType<Dictionary<string, object>>().FirstOrDefault(item =>
            {
                var alias = Normalize(ReadString(item, "alias"));
                var itemName = Normalize(ReadString(item, "name"));
                return (normalizedSlug.Length > 0 && (alias == normalizedSlug || itemName == normalizedSlug)) ||
                    (normalizedName.Length > 0 && itemName == normalizedName);
            });
        }

        private static void EnrichChampionDetailFallback(MayhemChampionResult result, Dictionary<string, object> detail)
        {
            if (detail == null) return;
            if (string.IsNullOrWhiteSpace(result.ChampionSplashUrl))
            {
                var skins = AsArray(ReadObject(detail, "skins"));
                if (skins != null && skins.Length > 0)
                {
                    var skin = skins[0] as Dictionary<string, object>;
                    result.ChampionSplashUrl = AssetReference(
                        First(ReadString(skin, "uncenteredSplashPath"), ReadString(skin, "splashPath"), ReadString(skin, "loadScreenPath")));
                }
            }

            var spells = AsArray(ReadObject(detail, "spells"));
            if (spells == null) return;
            foreach (var spell in spells.OfType<Dictionary<string, object>>())
            {
                var key = (ReadString(spell, "spellKey") ?? string.Empty).ToUpperInvariant();
                if (key != "Q" && key != "W" && key != "E" && key != "R") continue;
                if (result.SkillIconUrls.ContainsKey(key) && !string.IsNullOrWhiteSpace(result.SkillIconUrls[key])) continue;
                var path = AssetReference(First(ReadString(spell, "abilityIconPath"), ReadString(spell, "iconPath")));
                if (!string.IsNullOrWhiteSpace(path)) result.SkillIconUrls[key] = path;
            }
        }

        internal static bool NeedsSkillFallback(MayhemChampionResult result)
        {
            foreach (var key in new[] { "Q", "W", "E", "R" })
                if (result.SkillIconUrls == null || !result.SkillIconUrls.TryGetValue(key, out var icon) ||
                    string.IsNullOrWhiteSpace(icon)) return true;
            return false;
        }

        // Exact names take priority. Duplicate rows are acceptable only when
        // their available icon references agree; ambiguous partial names are not evidence.
        internal static string ResolveNamedIcon(IEnumerable<Dictionary<string, object>> candidates,
            string requested, Func<Dictionary<string, object>, string> readIcon)
        {
            var normalized = Normalize(requested);
            if (normalized.Length == 0 || candidates == null) return null;
            string exact = null, partial = null;
            var exactSeen = false;
            var exactConflict = false;
            var partialNames = new HashSet<string>(StringComparer.Ordinal);
            var partialConflict = false;
            foreach (var row in candidates)
            {
                var name = Normalize(ReadString(row, "name"));
                if (name.Length == 0) continue;
                if (name == normalized)
                {
                    exactSeen = true;
                    var icon = readIcon(row);
                    if (string.IsNullOrWhiteSpace(icon)) continue;
                    if (exact != null && !string.Equals(exact, icon, StringComparison.Ordinal)) exactConflict = true;
                    else exact = icon;
                }
                else if (name.Contains(normalized) || normalized.Contains(name))
                {
                    partialNames.Add(name);
                    var icon = readIcon(row);
                    if (string.IsNullOrWhiteSpace(icon)) continue;
                    if (partial != null && !string.Equals(partial, icon, StringComparison.Ordinal)) partialConflict = true;
                    else partial = icon;
                }
            }
            return exactSeen ? (exactConflict ? null : exact) :
                (partialNames.Count == 1 && !partialConflict ? partial : null);
        }

        private static bool NeedsItemFallback(MayhemChampionResult result)
        {
            for (var i = 0; i < result.CoreItems.Count; i++)
                if (i >= result.CoreItemIconUrls.Count || string.IsNullOrWhiteSpace(result.CoreItemIconUrls[i]))
                    return true;
            return false;
        }

        private static void EnrichItemsFallback(MayhemChampionResult result, object[] items)
        {
            if (!NeedsItemFallback(result)) return;
            var output = new List<string>();
            var candidates = items?.OfType<Dictionary<string, object>>().ToArray();
            for (var i = 0; i < result.CoreItems.Count; i++)
            {
                if (i < result.CoreItemIconUrls.Count && !string.IsNullOrWhiteSpace(result.CoreItemIconUrls[i]))
                {
                    output.Add(result.CoreItemIconUrls[i]);
                    continue;
                }
                output.Add(ResolveNamedIcon(candidates, result.CoreItems[i],
                    row => AssetReference(ReadString(row, "iconPath"))));
            }
            result.CoreItemIconUrls = output;
        }

        internal static void ValidateItemFallbackForSmokeTest()
        {
            var result = new MayhemChampionResult
            {
                CoreItems = new List<string> { "First", "Boots", "Blade", "?" },
                CoreItemIconUrls = new List<string> { "preserved", null, "", null }
            };
            var items = new object[] {
                new Dictionary<string, object> { { "name", "Boots Plus" }, { "iconPath", "/wrong.png" } },
                new Dictionary<string, object> { { "name", "Boots" }, { "iconPath", "/right.png" } },
                new Dictionary<string, object> { { "name", "Blade One" }, { "iconPath", "/one.png" } },
                new Dictionary<string, object> { { "name", "Blade Two" }, { "iconPath", "/two.png" } }
            };
            if (!NeedsItemFallback(result)) throw new InvalidOperationException("Missing item icon slots were considered complete.");
            EnrichItemsFallback(result, items);
            if (result.CoreItemIconUrls.Count != 4 || result.CoreItemIconUrls[0] != "preserved" ||
                result.CoreItemIconUrls[1] != "lcu:/right.png" || result.CoreItemIconUrls[2] != null ||
                result.CoreItemIconUrls[3] != null)
                throw new InvalidOperationException("Item icon fallback lost alignment or selected an ambiguous identity.");
            result.CoreItems.RemoveRange(2, 2);
            if (NeedsItemFallback(result)) throw new InvalidOperationException("Complete item icons triggered redundant fallback.");

            result.SkillIconUrls = new Dictionary<string, string>
            {
                { "Q", "q" }, { "W", "w" }, { "E", "e" }, { "Passive", "p" }, { "R", "" }
            };
            if (!NeedsSkillFallback(result)) throw new InvalidOperationException("Invalid skill slots were considered complete.");
            result.SkillIconUrls["R"] = "r";
            if (NeedsSkillFallback(result)) throw new InvalidOperationException("Complete skills triggered redundant fallback.");

            result.Augments = new List<string> { "Boots", "Blade" };
            result.AugmentIconUrls = new List<string> { "existing", null };
            EnrichAugments(result, items);
            if (result.AugmentIconUrls.Count != 2 || result.AugmentIconUrls[0] != "existing" ||
                result.AugmentIconUrls[1] != null)
                throw new InvalidOperationException("Augment projection overwrote a known icon or guessed an ambiguous one.");
            var duplicate = new[] {
                new Dictionary<string, object> { { "name", "Same" }, { "iconPath", "/one.png" } },
                new Dictionary<string, object> { { "name", "Same" }, { "iconPath", "/two.png" } }
            };
            if (ResolveNamedIcon(duplicate, "Same", row => ReadString(row, "iconPath")) != null)
                throw new InvalidOperationException("Conflicting exact icon identities were accepted.");
            duplicate[1]["iconPath"] = "/one.png";
            if (ResolveNamedIcon(duplicate, "Same", row => ReadString(row, "iconPath")) != "/one.png")
                throw new InvalidOperationException("Equivalent duplicate icon rows were rejected.");
        }

        private static void EnrichAugments(MayhemChampionResult result, object[] augments)
        {
            var candidates = augments?.OfType<Dictionary<string, object>>().ToArray();
            var output = new List<string>();
            for (var i = 0; i < result.Augments.Count; i++)
            {
                if (i < result.AugmentIconUrls.Count && !string.IsNullOrWhiteSpace(result.AugmentIconUrls[i]))
                    output.Add(result.AugmentIconUrls[i]);
                else
                    output.Add(ResolveNamedIcon(candidates, result.Augments[i],
                        row => AssetReference(ReadString(row, "iconPath"))));
            }
            result.AugmentIconUrls = output;
        }

        private static void EnrichTopTenFallback(MayhemChampionResult result, object[] champions)
        {
            if (champions == null) return;
            foreach (var top in result.TopTen)
            {
                if (!string.IsNullOrWhiteSpace(top.IconUrl)) continue;
                var row = FindChampion(champions, top.Slug, top.Name);
                if (row == null) continue;
                top.IconUrl = AssetReference(ReadString(row, "squarePortraitPath"));
                if (string.IsNullOrWhiteSpace(top.Name))
                {
                    var officialName = ReadString(row, "name");
                    if (!string.IsNullOrWhiteSpace(officialName)) top.Name = officialName;
                }
            }
        }

        private static string AssetReference(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return path;
            if (!path.StartsWith("/", StringComparison.Ordinal)) path = "/lol-game-data/assets/" + path.TrimStart('/');
            return "lcu:" + path;
        }

        private static string ToPublicAssetUrl(string path)
        {
            const string prefix = "/lol-game-data/assets/";
            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return CommunityDragonAssetBase + path.Substring(prefix.Length).TrimStart('/').ToLowerInvariant();
            return CommunityDragonAssetBase + path.TrimStart('/').ToLowerInvariant();
        }

        private static object[] AsArray(object value)
        {
            return value as object[];
        }

        private static object ReadObject(Dictionary<string, object> source, string key)
        {
            object value;
            return source != null && source.TryGetValue(key, out value) ? value : null;
        }

        private static string ReadString(Dictionary<string, object> source, string key)
        {
            var value = ReadObject(source, key);
            return value == null ? null : Convert.ToString(value);
        }

        private static int ReadInt(Dictionary<string, object> source, string key)
        {
            var value = ReadObject(source, key);
            int result;
            return value != null && int.TryParse(Convert.ToString(value), out result) ? result : 0;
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

        private static string First(params string[] values)
        {
            return values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        }

        private static HttpClient CreatePublicClient()
        {
            var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate };
            var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("FACM/3.1");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9,en;q=0.6");
            return client;
        }
    }
}
