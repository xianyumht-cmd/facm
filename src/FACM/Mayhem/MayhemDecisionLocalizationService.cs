using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.League;
using FACM.Online;
using FACM.Services;

namespace FACM.Mayhem
{
    internal static class MayhemDecisionLocalizationService
    {
        private const string ZhGameDataBase = "https://raw.communitydragon.org/latest/plugins/rcp-be-lol-game-data/global/zh_cn/v1/";
        private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(20);
        private static readonly MetadataCache LocalCache = new MetadataCache(true);
        private static readonly MetadataCache PublicCache = new MetadataCache(false);
        private static readonly ReadFlightRegistry Flights = new ReadFlightRegistry();
        private static readonly HttpClient Client = CreateClient();

        private sealed class MetadataCache
        {
            private const int Capacity = 20;
            private readonly bool _local;
            private readonly object _sync = new object();
            private readonly Dictionary<string, CacheEntry> _entries =
                new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);
            private LeagueClientSession _session;

            private sealed class CacheEntry
            {
                internal DateTime Time;
                internal object Value;
            }

            internal MetadataCache(bool local) { _local = local; }

            private bool SelectScope(LeagueClientSession session)
            {
                if (!_local) return true;
                if (!LeagueEncounterReplayService.SessionMatches(_session, session))
                {
                    _entries.Clear();
                    _session = session;
                }
                return session != null;
            }

            private static bool Fresh(CacheEntry entry, DateTime now)
            {
                var age = now - entry.Time;
                return age >= TimeSpan.Zero && age < CacheLifetime;
            }

            internal object Read(string key, LeagueClientSession session, DateTime now)
            {
                lock (_sync)
                {
                    if (!SelectScope(session) || !_entries.TryGetValue(key, out var entry)) return null;
                    if (Fresh(entry, now)) return entry.Value;
                    _entries.Remove(key);
                    return null;
                }
            }

            internal void Store(string key, LeagueClientSession session, object value, DateTime now)
            {
                if (value == null) return;
                lock (_sync)
                {
                    if (!SelectScope(session)) return;
                    foreach (var expired in _entries.Where(pair => !Fresh(pair.Value, now))
                        .Select(pair => pair.Key).ToArray()) _entries.Remove(expired);
                    _entries[key] = new CacheEntry { Time = now, Value = value };
                    while (_entries.Count > Capacity)
                        _entries.Remove(_entries.OrderBy(pair => pair.Value.Time).First().Key);
                }
            }

            internal int Count { get { lock (_sync) return _entries.Count; } }
        }

        public static async Task EnrichAsync(MayhemChampionResult result, ILeagueClientApi leagueClient, CancellationToken token)
        {
            if (result == null) return;
            token.ThrowIfCancellationRequested();
            var sessionSource = leagueClient as ILeagueClientAssetSessionSource;
            var session = sessionSource?.AssetSession;

            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                timeout.CancelAfter(TimeSpan.FromMilliseconds(1650));
                var budget = timeout.Token;

                var itemsTask = ReadJsonBestEffortAsync("items.json", leagueClient, sessionSource, session, budget, token);
                var augmentsTask = ReadJsonBestEffortAsync("cherry-augments.json", leagueClient, sessionSource, session, budget, token);
                var summonersTask = ReadJsonBestEffortAsync("summoner-spells.json", leagueClient, sessionSource, session, budget, token);
                var championsTask = ReadJsonBestEffortAsync("champion-summary.json", leagueClient, sessionSource, session, budget, token);

                await Task.WhenAll(itemsTask, augmentsTask, summonersTask, championsTask).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (!ScopeCurrent(sessionSource, session)) return;

                ApplyItems(result, AsArray(itemsTask.Result));
                ApplyAugments(result, AsArray(augmentsTask.Result));
                ApplySummoners(result, AsArray(summonersTask.Result));

                var champion = FindChampion(AsArray(championsTask.Result), result.ChampionSlug, result.ChampionName);
                if (champion != null)
                {
                    var championId = ReadInt(champion, "id");
                    var portrait = FirstText(champion, "squarePortraitPath", "iconPath");
                    if (!string.IsNullOrWhiteSpace(portrait)) result.ChampionIconUrl = AssetReference(portrait);
                    else if (championId > 0) result.ChampionIconUrl = "lcu:/lol-game-data/assets/v1/champion-icons/" + championId + ".png";

                    if (championId > 0 && !budget.IsCancellationRequested)
                    {
                        var detail = await ReadJsonBestEffortAsync("champions/" + championId + ".json", leagueClient,
                            sessionSource, session, budget, token).ConfigureAwait(false) as Dictionary<string, object>;
                        token.ThrowIfCancellationRequested();
                        if (ScopeCurrent(sessionSource, session) && ReadInt(detail, "id") == championId)
                            ApplyChampionSkills(result, detail);
                    }
                }

                ReprojectLegacyLists(result);
            }
        }

        internal static void ApplyFixtureForSmokeTest(
            MayhemChampionResult result,
            string itemsJson,
            string augmentsJson,
            string summonersJson,
            string championSummaryJson,
            string championDetailJson)
        {
            if (result == null) return;
            ApplyItems(result, ParseArray(itemsJson));
            ApplyAugments(result, ParseArray(augmentsJson));
            ApplySummoners(result, ParseArray(summonersJson));
            var champion = FindChampion(ParseArray(championSummaryJson), result.ChampionSlug, result.ChampionName);
            if (champion != null)
            {
                var portrait = FirstText(champion, "squarePortraitPath", "iconPath");
                if (!string.IsNullOrWhiteSpace(portrait)) result.ChampionIconUrl = AssetReference(portrait);
            }
            var detail = ParseDictionary(championDetailJson);
            if (champion != null && ReadInt(champion, "id") > 0 &&
                ReadInt(detail, "id") == ReadInt(champion, "id")) ApplyChampionSkills(result, detail);
            ReprojectLegacyLists(result);
        }

        private static bool ScopeCurrent(ILeagueClientAssetSessionSource source, LeagueClientSession expected)
        {
            if (source == null) return true;
            var current = source.AssetSession;
            return expected == null ? current == null : LeagueEncounterReplayService.SessionMatches(expected, current);
        }

        private static async Task<object> ReadJsonBestEffortAsync(
            string relativePath, ILeagueClientApi leagueClient, ILeagueClientAssetSessionSource sessionSource,
            LeagueClientSession session, CancellationToken budgetToken, CancellationToken userToken)
        {
            userToken.ThrowIfCancellationRequested();
            try
            {
                if (!ScopeCurrent(sessionSource, session)) return null;
                var cached = LocalCache.Read(relativePath, session, DateTime.UtcNow);
                if (cached != null) return cached;
                using (await Flights.EnterAsync(relativePath, budgetToken).ConfigureAwait(false))
                {
                    budgetToken.ThrowIfCancellationRequested();
                    if (!ScopeCurrent(sessionSource, session)) return null;
                    cached = LocalCache.Read(relativePath, session, DateTime.UtcNow);
                    if (cached != null) return cached;
                    if (leagueClient != null && (sessionSource == null || session != null))
                    {
                        try
                        {
                            var localPath = "/lol-game-data/assets/v1/" + relativePath.TrimStart('/');
                            var bytes = await leagueClient.TryGetBytesAsync(localPath, budgetToken).ConfigureAwait(false);
                            budgetToken.ThrowIfCancellationRequested();
                            if (!ScopeCurrent(sessionSource, session)) return null;
                            var local = ParseMetadata(relativePath, bytes == null ||
                                bytes.Length > CancelableHttpContentReader.DefaultTextLimitBytes ? null : Encoding.UTF8.GetString(bytes));
                            if (local != null)
                            {
                                budgetToken.ThrowIfCancellationRequested();
                                LocalCache.Store(relativePath, session, local, DateTime.UtcNow);
                                return local;
                            }
                        }
                        catch (OperationCanceledException) { throw; }
                        catch { budgetToken.ThrowIfCancellationRequested(); }
                    }

                    var url = ZhGameDataBase + relativePath.TrimStart('/');
                    var sourceBudget = TimeSpan.FromMilliseconds(1650);
                    if (!CloudRouteControl.PublicSourceAllowed(url, ref sourceBudget)) return null;
                    cached = PublicCache.Read(relativePath, null, DateTime.UtcNow);
                    if (cached != null) return cached;
                    using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(budgetToken))
                    {
                        deadline.CancelAfter(sourceBudget);
                        using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                        using (var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false))
                        {
                            if (!response.IsSuccessStatusCode) return null;
                            var text = await CancelableHttpContentReader.ReadStringAsync(response.Content, deadline.Token).ConfigureAwait(false);
                            deadline.Token.ThrowIfCancellationRequested();
                            var value = ParseMetadata(relativePath, text);
                            deadline.Token.ThrowIfCancellationRequested();
                            if (value != null) PublicCache.Store(relativePath, null, value, DateTime.UtcNow);
                            return value;
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                if (userToken.IsCancellationRequested) throw;
                return null;
            }
            catch (Exception exception)
            {
                userToken.ThrowIfCancellationRequested();
                AppLog.Info("Mayhem localized game-data skipped: " + relativePath + "; " + exception.GetType().Name);
                return null;
            }
        }

        private static object ParseMetadata(string relativePath, string text)
        {
            var value = TryDeserialize(text);
            if (relativePath.StartsWith("champions/", StringComparison.Ordinal))
            {
                var detail = value as Dictionary<string, object>;
                var file = relativePath.Substring("champions/".Length);
                int expected;
                return file.EndsWith(".json", StringComparison.Ordinal) &&
                    int.TryParse(file.Substring(0, file.Length - 5), out expected) && expected > 0 &&
                    ReadInt(detail, "id") == expected && AsArray(ReadObject(detail, "spells")) != null ? detail : null;
            }
            var rows = AsArray(value);
            return rows != null && rows.OfType<Dictionary<string, object>>().Any(row =>
                !string.IsNullOrWhiteSpace(FirstText(row, "id", "name", "nameTRA", "alias", "apiName"))) ? value : null;
        }

        private static void ApplyItems(MayhemChampionResult result, object[] catalog)
        {
            if (result == null || catalog == null) return;
            foreach (var build in result.CoreBuilds ?? new List<MayhemBuildPath>()) LocalizeItemList(build == null ? null : build.Items, catalog);
            LocalizeItemList(result.StarterItems, catalog);
            LocalizeItemList(result.BootItems, catalog);
        }

        private static void LocalizeItemList(IList<MayhemBuildItem> values, object[] catalog)
        {
            if (values == null) return;
            foreach (var item in values)
            {
                if (item == null) continue;
                var row = FindItem(catalog, item);
                if (row == null) continue;
                var name = FirstText(row, "nameTRA", "name");
                var icon = FirstText(row, "iconPath", "icon");
                if (!string.IsNullOrWhiteSpace(name) && ContainsCjk(name)) item.Name = name.Trim();
                if (!string.IsNullOrWhiteSpace(icon)) item.IconUrl = AssetReference(icon);
                if (string.IsNullOrWhiteSpace(item.Id)) item.Id = ReadString(row, "id");
            }
        }

        private static Dictionary<string, object> FindItem(object[] catalog, MayhemBuildItem item)
        {
            if (catalog == null || item == null) return null;
            var id = FirstNonEmpty(item.Id, ExtractNumericId(item.IconUrl));
            if (!string.IsNullOrWhiteSpace(id))
            {
                var byId = catalog.OfType<Dictionary<string, object>>().FirstOrDefault(row => string.Equals(ReadString(row, "id"), id, StringComparison.OrdinalIgnoreCase));
                return byId;
            }
            var key = NormalizeKey(item.Name);
            var matches = catalog.OfType<Dictionary<string, object>>().Where(row =>
                (NormalizeKey(ReadString(row, "name")) == key || NormalizeKey(ReadString(row, "nameTRA")) == key) && key.Length > 0)
                .Take(2).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }

        private static void ApplyAugments(MayhemChampionResult result, object[] catalog)
        {
            if (result == null || catalog == null || result.AugmentRows == null) return;
            var renamed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in result.AugmentRows)
            {
                if (row == null || string.IsNullOrWhiteSpace(row.Name)) continue;
                var oldName = row.Name;
                var localized = FindAugment(catalog, row);
                if (localized == null) continue;

                var name = FirstText(localized, "nameTRA", "name");
                var rarity = FirstText(localized, "rarity");
                var icon = FirstText(
                    localized,
                    "augmentSmallIconPath",
                    "augmentIconPath",
                    "augmentLargeIconPath",
                    "iconSmall",
                    "iconLarge",
                    "smallIconPath",
                    "iconPath",
                    "icon");
                var description = CleanDescription(FirstText(
                    localized,
                    "descTRA",
                    "descriptionTRA",
                    "description",
                    "desc",
                    "tooltip"));
                if (!string.IsNullOrWhiteSpace(name) && ContainsCjk(name)) row.Name = name.Trim();
                if (!string.IsNullOrWhiteSpace(rarity)) row.Rarity = rarity.Trim();
                if (!string.IsNullOrWhiteSpace(icon)) row.IconUrl = AssetReference(icon);
                if (!string.IsNullOrWhiteSpace(description)) row.Description = description;
                if (string.IsNullOrWhiteSpace(row.Id)) row.Id = FirstText(localized, "id", "augmentId", "apiName");
                if (!string.Equals(oldName, row.Name, StringComparison.OrdinalIgnoreCase)) renamed[oldName] = row.Name;
            }

            if (result.AugmentRoutes != null)
            {
                foreach (var route in result.AugmentRoutes)
                {
                    if (route == null || string.IsNullOrWhiteSpace(route.AugmentName)) continue;
                    string localized;
                    if (renamed.TryGetValue(route.AugmentName, out localized)) route.AugmentName = localized;
                }
            }
        }

        private static Dictionary<string, object> FindAugment(object[] catalog, MayhemAugmentRow row)
        {
            if (catalog == null || row == null) return null;
            if (!string.IsNullOrWhiteSpace(row.Id))
            {
                var byId = catalog.OfType<Dictionary<string, object>>().FirstOrDefault(candidate =>
                    string.Equals(FirstText(candidate, "id", "augmentId"), row.Id, StringComparison.OrdinalIgnoreCase));
                if (byId != null) return byId;
            }

            var sourceKeys = new[]
            {
                NormalizeKey(row.Slug),
                NormalizeKey(row.Name)
            }
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
            if (sourceKeys.Length == 0) return null;

            Dictionary<string, object> exact = null, partial = null;
            var exactCount = 0;
            var partialCount = 0;
            foreach (var candidate in catalog.OfType<Dictionary<string, object>>())
            {
                var candidateKeys = new[]
                {
                    NormalizeKey(FirstText(candidate, "apiName", "internalName", "slug")),
                    NormalizeKey(ReadString(candidate, "name")),
                    NormalizeKey(ReadString(candidate, "nameTRA")),
                    NormalizeKey(FileToken(FirstText(candidate, "augmentSmallIconPath", "augmentIconPath",
                        "augmentLargeIconPath", "iconSmall", "iconLarge", "smallIconPath", "iconPath", "icon")))
                }.Where(value => value.Length > 0).ToArray();

                if (candidateKeys.Any(key => sourceKeys.Contains(key, StringComparer.OrdinalIgnoreCase)))
                {
                    exact = candidate;
                    exactCount++;
                }
                else if (sourceKeys.Any(sourceKey => sourceKey.Length >= 5 &&
                    candidateKeys.Any(key => key.Length >= 5 &&
                        (key.IndexOf(sourceKey, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            sourceKey.EndsWith(key, StringComparison.OrdinalIgnoreCase)))))
                {
                    partial = candidate;
                    partialCount++;
                }
            }
            return exactCount > 0 ? (exactCount == 1 ? exact : null) :
                (partialCount == 1 ? partial : null);
        }

        private static void ApplySummoners(MayhemChampionResult result, object[] catalog)
        {
            if (result == null || catalog == null || result.SummonerSpells == null) return;
            foreach (var spell in result.SummonerSpells)
            {
                if (spell == null) continue;
                var fileKey = NormalizeKey(FileToken(spell.IconUrl));
                var sourceName = NormalizeKey(spell.Name);
                var localized = catalog.OfType<Dictionary<string, object>>().FirstOrDefault(candidate =>
                {
                    var iconKey = NormalizeKey(FileToken(FirstText(candidate, "iconPath", "icon")));
                    var apiKey = NormalizeKey(FirstText(candidate, "apiName", "alias", "name"));
                    return (fileKey.Length > 0 && iconKey == fileKey) || (sourceName.Length > 0 && apiKey == sourceName);
                });
                if (localized == null) continue;
                var name = FirstText(localized, "nameTRA", "name");
                var icon = FirstText(localized, "iconPath", "icon");
                if (!string.IsNullOrWhiteSpace(name) && ContainsCjk(name)) spell.Name = name.Trim();
                if (!string.IsNullOrWhiteSpace(icon)) spell.IconUrl = AssetReference(icon);
            }
        }

        private static void ApplyChampionSkills(MayhemChampionResult result, Dictionary<string, object> detail)
        {
            if (result == null || detail == null) return;
            var spells = AsArray(ReadObject(detail, "spells"));
            if (spells == null) return;
            foreach (var spell in spells.OfType<Dictionary<string, object>>())
            {
                var key = (ReadString(spell, "spellKey") ?? string.Empty).Trim().ToUpperInvariant();
                if (key != "Q" && key != "W" && key != "E" && key != "R") continue;
                var icon = FirstText(spell, "abilityIconPath", "iconPath");
                var name = FirstText(spell, "nameTRA", "name");
                if (!string.IsNullOrWhiteSpace(icon)) result.SkillIconUrls[key] = AssetReference(icon);
                if (result.SkillPriority == null) continue;
                foreach (var priority in result.SkillPriority.Where(value => value != null && string.Equals(value.Key, key, StringComparison.OrdinalIgnoreCase)))
                {
                    if (!string.IsNullOrWhiteSpace(icon)) priority.IconUrl = AssetReference(icon);
                    if (!string.IsNullOrWhiteSpace(name) && ContainsCjk(name)) priority.Name = name.Trim();
                }
            }
        }

        private static Dictionary<string, object> FindChampion(object[] champions, string slug, string name)
        {
            if (champions == null) return null;
            var slugKey = NormalizeKey(slug);
            var nameKey = NormalizeKey(name);
            return champions.OfType<Dictionary<string, object>>().FirstOrDefault(row =>
            {
                var alias = NormalizeKey(ReadString(row, "alias"));
                var display = NormalizeKey(FirstText(row, "nameTRA", "name"));
                return (slugKey.Length > 0 && alias == slugKey) || (nameKey.Length > 0 && display == nameKey);
            });
        }

        private static void ReprojectLegacyLists(MayhemChampionResult result)
        {
            if (result == null) return;
            if (result.CoreBuilds != null && result.CoreBuilds.Count > 0 && result.CoreBuilds[0] != null)
            {
                var first = (result.CoreBuilds[0].Items ?? new List<MayhemBuildItem>())
                    .Where(item => item != null && !string.IsNullOrWhiteSpace(item.Name)).Take(5).ToList();
                if (first.Count > 0 && (first.Count >= 3 || result.CoreItems.Count < 3))
                {
                    result.CoreItems = first.Select(item => item.Name).ToList();
                    result.CoreItemIconUrls = first.Select(item => item.IconUrl).ToList();
                }
            }
            if (result.AugmentRows != null && result.AugmentRows.Count > 0)
            {
                var rows = result.AugmentRows.Where(row => row != null && !string.IsNullOrWhiteSpace(row.Name))
                    .Take(5).ToList();
                if (rows.Count > 0)
                {
                    result.Augments = rows.Select(row => row.Name).ToList();
                    result.AugmentIconUrls = rows.Select(row => row.IconUrl).ToList();
                }
            }
        }

        private static object TryDeserialize(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > CancelableHttpContentReader.DefaultTextLimitBytes) return null;
            try { return new JavaScriptSerializer { MaxJsonLength = CancelableHttpContentReader.DefaultTextLimitBytes }.DeserializeObject(text); }
            catch { return null; }
        }

        private static object[] ParseArray(string json) { return AsArray(TryDeserialize(json)); }
        private static Dictionary<string, object> ParseDictionary(string json) { return TryDeserialize(json) as Dictionary<string, object>; }
        private static object[] AsArray(object value)
        {
            var array = value as object[];
            if (array != null) return array;
            var dictionary = value as Dictionary<string, object>;
            return dictionary == null ? null : dictionary.Values.ToArray();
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
            int value;
            return int.TryParse(ReadString(source, key), out value) ? value : 0;
        }

        private static string FirstText(Dictionary<string, object> source, params string[] keys)
        {
            foreach (var key in keys)
            {
                var value = ReadString(source, key);
                if (!string.IsNullOrWhiteSpace(value)) return value;
            }
            return null;
        }

        private static string FirstNonEmpty(params string[] values)
        {
            return values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? string.Empty;
        }

        private static string ExtractNumericId(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var match = Regex.Match(value, "(?:item[/_-]?|/)(?<id>\\d{3,6})(?:\\.png|\\?|/|$)", RegexOptions.IgnoreCase);
            return match.Success ? match.Groups["id"].Value : null;
        }

        private static string FileToken(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var clean = value.Split('?')[0].TrimEnd('/');
            var index = clean.LastIndexOf('/');
            if (index >= 0) clean = clean.Substring(index + 1);
            var dot = clean.LastIndexOf('.');
            return dot > 0 ? clean.Substring(0, dot) : clean;
        }

        private static string NormalizeKey(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var builder = new StringBuilder(value.Length);
            foreach (var c in value.ToLowerInvariant())
                if (char.IsLetterOrDigit(c)) builder.Append(c);
            return builder.ToString();
        }

        private static bool ContainsCjk(string value)
        {
            return !string.IsNullOrWhiteSpace(value) && value.Any(c => c >= 0x3400 && c <= 0x9fff);
        }

        private static string CleanDescription(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var text = Regex.Replace(value, "<[^>]+>", " ");
            text = WebUtility.HtmlDecode(text);
            text = Regex.Replace(text, "\\s+", " ").Trim();
            return text;
        }

        private static string AssetReference(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            var value = path.Trim().Replace('\\', '/');
            if (value.StartsWith("lcu:", StringComparison.OrdinalIgnoreCase)) return value;

            if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                var marker = "/game/assets/";
                var index = value.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (index < 0)
                {
                    marker = "/global/default/";
                    index = value.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                }
                if (index < 0) return value;
                value = value.Substring(index + marker.Length);
            }

            value = value.TrimStart('/');
            if (value.StartsWith("lol-game-data/assets/", StringComparison.OrdinalIgnoreCase))
                return "lcu:/" + value;
            if (value.StartsWith("assets/", StringComparison.OrdinalIgnoreCase))
                value = value.Substring("assets/".Length);
            return "lcu:/lol-game-data/assets/" + value;
        }

        internal static void ValidateMetadataCacheForSmokeTest()
        {
            var local = new MetadataCache(true);
            var shared = new MetadataCache(false);
            var first = new LeagueClientSession("fixture", 1, 12345, "fixture-a", "https", "fixture");
            var second = new LeagueClientSession("fixture", 2, 12345, "fixture-b", "https", "fixture");
            var now = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);
            var value = ParseMetadata("items.json", "[{\"id\":1,\"name\":\"item\"}]");
            if (value == null || ParseMetadata("items.json", "{}") != null ||
                ParseMetadata("items.json", "[]") != null ||
                ParseMetadata("champions/157.json", "{\"id\":1,\"spells\":[]}") != null ||
                ParseMetadata("champions/157.json", "{\"id\":157,\"spells\":[]}") == null)
                throw new InvalidOperationException("Localized metadata accepted malformed or wrong-champion content.");
            local.Store("items.json", first, value, now);
            if (!ReferenceEquals(local.Read("items.json", first, now), value) ||
                local.Read("items.json", second, now) != null || local.Count != 0)
                throw new InvalidOperationException("Localized cache crossed client sessions.");
            local.Store("items.json", null, value, now);
            if (local.Count != 0) throw new InvalidOperationException("Unknown local source was cached.");
            shared.Store("items.json", null, value, now);
            if (shared.Read("items.json", null, now.AddMinutes(20)) != null)
                throw new InvalidOperationException("Expired localized metadata remained fresh.");
            for (var index = 0; index < 21; index++)
                shared.Store("fixture-" + index, null, value, now.AddSeconds(index));
            if (shared.Count != 20 || shared.Read("fixture-0", null, now.AddSeconds(21)) != null ||
                shared.Read("fixture-20", null, now.AddSeconds(21)) == null)
                throw new InvalidOperationException("Localized metadata capacity was not enforced.");
            if (shared.Read("fixture-20", null, now) != null)
                throw new InvalidOperationException("Clock rollback kept future metadata fresh.");
        }

        private static HttpClient CreateClient()
        {
            var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate };
            var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("FACM/3.5 MayhemDecisionCard");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9");
            return client;
        }
    }
}
