using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using FACM.Services;
using FACM.Online;

namespace FACM.Mayhem
{
    internal static class OpggMayhemService
    {
        private const string HexdataHeroesUrl = "https://hexdata.com.cn/heroes";
        private const string AramggRankingUrl = "https://aramgg.com/en";
        private const string OpggBaseUrl = "https://op.gg/zh-cn/lol/modes/aram-mayhem";
        private const string RankingBaseUrl = "https://arammayhem.com";
        private static readonly object Sync = new object();
        private static readonly ChampionQueryCache Cache = new ChampionQueryCache();
        private static readonly HttpClient Client = CreateClient();
        private static readonly Dictionary<string, SharedRankingPage> SharedRankingPages =
            new Dictionary<string, SharedRankingPage>(StringComparer.Ordinal)
            {
                { HexdataHeroesUrl, new SharedRankingPage(html => MayhemRankingSourceService.IsComplete(ParseHexdataFullRanking(html))) },
                { AramggRankingUrl, new SharedRankingPage(html => MayhemRankingSourceService.IsComplete(MayhemRankingSourceService.ParseAramgg(html))) },
                { RankingBaseUrl + "/", new SharedRankingPage(html => MayhemRankingSourceService.IsComplete(
                    new MayhemRankingSnapshot { Patch = MayhemRankingSourceService.ReadPatch(html), TopTen = ParseTopTen(html) })) }
            };

        // Only fixed global ranking pages are retained; per-champion pages keep their existing cache policy.
        private sealed class SharedRankingPage
        {
            private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
            private readonly Func<string, bool> _validate;
            private readonly Func<DateTime> _now;
            private string _html;
            private DateTime _fetched;
            private DateTime _retryAt;
            internal SharedRankingPage(Func<string, bool> validate, Func<DateTime> now = null)
            {
                _validate = validate;
                _now = now ?? (() => DateTime.UtcNow);
            }

            internal async Task<string> ReadAsync(Func<CancellationToken, Task<string>> fetch, CancellationToken token)
            {
                await _gate.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    token.ThrowIfCancellationRequested();
                    var now = _now();
                    var age = now - _fetched;
                    if (_html != null && age >= TimeSpan.Zero && age < TimeSpan.FromMinutes(3))
                        return _html;
                    _html = null;
                    if (now < _retryAt) return null;
                    var html = await fetch(token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (!string.IsNullOrWhiteSpace(html) && html.Length <= 2 * 1024 * 1024)
                    {
                        bool valid = false;
                        try { valid = _validate(html); }
                        catch (Exception exception)
                        {
                            AppLog.Info("Mayhem shared ranking validation skipped: " + exception.GetType().Name);
                        }
                        token.ThrowIfCancellationRequested();
                        if (valid)
                        {
                            _html = html;
                            _fetched = _now();
                            _retryAt = DateTime.MinValue;
                        }
                    }
                    return html;
                }
                finally { _gate.Release(); }
            }

            internal void ObserveUnavailable(int status)
            {
                if (status == 503 || status == 429)
                    _retryAt = _now().AddMinutes(2);
            }
        }

        private sealed class ChampionQueryCache
        {
            private sealed class Entry
            {
                internal DateTime SavedUtc;
                internal MayhemChampionResult Value;
            }

            private const int MaximumEntries = 256;
            private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
            private readonly object _sync = new object();
            private readonly Dictionary<string, Entry> _entries =
                new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

            private static bool Fresh(Entry entry, DateTime now)
            {
                var age = now - entry.SavedUtc;
                return age >= TimeSpan.Zero && age < Lifetime;
            }

            internal MayhemChampionResult TryRead(string key, DateTime now)
            {
                Entry entry;
                lock (_sync)
                {
                    if (!_entries.TryGetValue(key, out entry)) return null;
                    if (!Fresh(entry, now))
                    {
                        _entries.Remove(key);
                        return null;
                    }
                }
                return entry.Value.Copy();
            }

            internal void Store(string key, MayhemChampionResult value, DateTime now)
            {
                var entry = new Entry { SavedUtc = now, Value = value.Copy() };
                lock (_sync)
                {
                    foreach (var expired in _entries.Where(pair => !Fresh(pair.Value, now))
                        .Select(pair => pair.Key).ToArray())
                        _entries.Remove(expired);
                    _entries[key] = entry;
                    while (_entries.Count > MaximumEntries)
                    {
                        var oldest = _entries.OrderBy(pair => pair.Value.SavedUtc).First().Key;
                        _entries.Remove(oldest);
                    }
                }
            }

            internal int Count { get { lock (_sync) return _entries.Count; } }
        }

        private sealed class HexdataChampionRow
        {
            public int Rank { get; set; }
            public string Name { get; set; }
            public string Slug { get; set; }
            public double? WinRate { get; set; }
        }

        public static Task<MayhemChampionResult> QueryAsync(string input, CancellationToken token)
        {
            return QueryAsync(input, null, token);
        }

        public static async Task<MayhemChampionResult> QueryAsync(string input, IProgress<string> progress, CancellationToken token)
        {
            var query = (input ?? string.Empty).Trim();
            if (query.Length == 0) return new MayhemChampionResult { ErrorMessage = "请输入英雄名称或别名。" };

            var result = new MayhemChampionResult { Query = query };
            if (token.IsCancellationRequested)
            {
                result.ErrorMessage = "查询已取消。";
                return result;
            }
            var cached = Cache.TryRead(query, DateTime.UtcNow);
            if (cached != null)
            {
                if (token.IsCancellationRequested)
                {
                    result.ErrorMessage = "查询已取消。";
                    return result;
                }
                Report(progress, "已命中 10 分钟本地缓存");
                return cached;
            }
            using (var overall = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                overall.CancelAfter(TimeSpan.FromSeconds(5.5));
                var requestToken = overall.Token;
                var started = new List<Task>();
                try
                {
                    Report(progress, "正在读取国内排行与国服版本...");
                    var hexdataTask = GetQuerySourceAsync(HexdataHeroesUrl, TimeSpan.FromSeconds(2.8), requestToken, token);
                    var officialTask = CancelableHttpContentReader.AwaitOptionalSourceAsync(
                        TencentMayhemPatchService.FetchLatestAsync(requestToken), token);
                    started.Add(hexdataTask);
                    started.Add(officialTask);

                    string slug;
                    string hexdataHtml = null;
                    if (!ChampionAliases.TryResolve(query, out slug))
                    {
                        hexdataHtml = await hexdataTask.ConfigureAwait(false);
                        slug = ResolveSlugFromHexdata(hexdataHtml, query);
                        if (string.IsNullOrWhiteSpace(slug))
                        {
                            var opggIndex = await GetQuerySourceAsync(OpggBaseUrl, TimeSpan.FromSeconds(1.5), requestToken, token).ConfigureAwait(false);
                            slug = ResolveSlugFromOpgg(opggIndex, query);
                        }
                    }

                    if (string.IsNullOrWhiteSpace(slug))
                    {
                        token.ThrowIfCancellationRequested();
                        result.ErrorMessage = requestToken.IsCancellationRequested
                            ? "查询超时，暂未识别到英雄。"
                            : "没有识别到这个英雄，请尝试官方中文名、英文名或常见简称。";
                        return result;
                    }

                    result.ChampionSlug = slug;
                    result.SourceUrl = OpggBaseUrl + "/" + slug + "/build";
                    result.RankingSourceUrl = RankingBaseUrl + "/build/" + slug + "/";

                    Report(progress, "正在并行读取排行、平衡与攻略补充...");
                    var rankingTask = GetQuerySourceAsync(result.RankingSourceUrl, TimeSpan.FromSeconds(3.8), requestToken, token);
                    var rankingTopTask = GetQuerySourceAsync(RankingBaseUrl + "/", TimeSpan.FromSeconds(3.4), requestToken, token);
                    var aramggTask = GetQuerySourceAsync(AramggRankingUrl, TimeSpan.FromSeconds(3.4), requestToken, token);
                    var opggTask = GetQuerySourceAsync(result.SourceUrl, TimeSpan.FromSeconds(2.2), requestToken, token);

                    started.AddRange(new Task[] { rankingTask, rankingTopTask, aramggTask, opggTask });
                    if (hexdataHtml == null) hexdataHtml = await hexdataTask.ConfigureAwait(false);
                    await Task.WhenAll(rankingTask, rankingTopTask, aramggTask, opggTask).ConfigureAwait(false);
                    var rankingHtml = rankingTask.Result;
                    var rankingTopHtml = rankingTopTask.Result;
                    var aramggHtml = aramggTask.Result;
                    var opggHtml = opggTask.Result;

                    token.ThrowIfCancellationRequested();
                    Report(progress, "正在合并国内排行、当前平衡和攻略字段...");
                    var hexRows = ParseHexdataRows(hexdataHtml);
                    var hexChampion = new MayhemChampionResult();
                    var hexTargetFound = ApplyHexdata(hexRows, slug, query, hexChampion);
                    ParseRankingChampion(rankingHtml, result);

                    var ranking = MayhemRankingSourceService.Select(
                        new MayhemRankingSnapshot
                        {
                            Source = "Hexdata", Patch = MayhemRankingSourceService.ReadPatch(hexdataHtml),
                            TopTen = hexChampion.TopTen
                        },
                        MayhemRankingSourceService.ParseAramgg(aramggHtml),
                        new MayhemRankingSnapshot
                        {
                            Source = "ARAMMayhem",
                            Patch = MayhemRankingSourceService.ReadPatch(rankingTopHtml),
                            TopTen = ParseTopTen(rankingTopHtml)
                        });
                    ApplyChampionRanking(result, ranking, hexChampion, hexTargetFound, slug, query);
                    ParseOpggChampion(opggHtml, result);

                    if (string.IsNullOrWhiteSpace(result.ChampionName)) result.ChampionName = Title(slug);

                    TencentMayhemPatchSnapshot official = null;
                    try { official = await officialTask.ConfigureAwait(false); }
                    catch (OperationCanceledException) { if (token.IsCancellationRequested) throw; }
                    token.ThrowIfCancellationRequested();
                    ApplyOfficialPatch(result, official, !string.IsNullOrWhiteSpace(rankingHtml), query);

                    var anyPrimary = ranking != null || result.Rank.HasValue ||
                        result.CoreItems.Count > 0 || !string.IsNullOrWhiteSpace(result.BalanceSummary);
                    if (!anyPrimary && string.IsNullOrWhiteSpace(result.BalanceSummary))
                    {
                        result.ErrorMessage = token.IsCancellationRequested
                            ? "查询已取消。"
                            : "暂时没有读取到可用排行，请稍后重试。";
                        return result;
                    }

                    if (string.IsNullOrWhiteSpace(result.Tier) && result.Rank.HasValue)
                    {
                        result.Tier = InferTier(result.Rank.Value);
                        result.RankingTierDerived = true;
                    }

                    result.SourceNote = BuildSourceNote(
                        ranking, !string.IsNullOrWhiteSpace(rankingHtml),
                        !string.IsNullOrWhiteSpace(opggHtml), official);
                    if (ranking != null && string.IsNullOrWhiteSpace(result.RankingPatch) &&
                        result.Rank.HasValue)
                        result.SourceNote += "；英雄个人排名：来源版本未核验";

                    var cacheable = ranking != null &&
                        (official == null || MayhemRankingSourceService.SamePatch(ranking.Patch, official.Patch));
                    token.ThrowIfCancellationRequested();
                    if (cacheable)
                        Cache.Store(query, result, DateTime.UtcNow);
                    AppLog.Info("Mayhem ranking selection: " +
                        (ranking == null ? "incomplete" : ranking.Source + " " + ranking.Patch) +
                        "; cache=" + (cacheable ? "yes" : "no"));
                    Report(progress, "查询完成");
                    return result;
                }
                catch (OperationCanceledException)
                {
                    result.ErrorMessage = token.IsCancellationRequested
                        ? "查询已取消。"
                        : "查询超过 5.5 秒，已返回前仍未得到可用结果。";
                    return result;
                }
                catch (Exception exception)
                {
                    AppLog.Error("Mayhem resilient query failed", exception);
                    result.ErrorMessage = "读取数据失败：" + exception.Message;
                    return result;
                }
                finally
                {
                    await CancelableHttpContentReader.CancelAndObserveSourcesAsync(overall, started).ConfigureAwait(false);
                }
            }
        }

        private static void ApplyChampionRanking(MayhemChampionResult result,
            MayhemRankingSnapshot selected, MayhemChampionResult hexChampion,
            bool hexTargetFound, string slug, string query)
        {
            if (result == null || selected == null) return;
            result.TopTen = selected.TopTen;
            result.SelectedRankingPatch = selected.Patch;

            var detailPatchKnown = !string.IsNullOrWhiteSpace(result.RankingPatch);
            var detailMatches = detailPatchKnown &&
                MayhemRankingSourceService.SamePatch(result.RankingPatch, selected.Patch);
            if (detailPatchKnown && !detailMatches)
            {
                result.Rank = null;
                result.WinRate = null;
                result.Tier = null;
                result.RankingTierSource = null;
                result.RankingTierDerived = false;
                result.PickRate = null;
            }

            if (selected.Source == "Hexdata" && hexTargetFound && hexChampion != null)
            {
                result.ChampionName = hexChampion.ChampionName;
                result.Rank = hexChampion.Rank;
                result.WinRate = hexChampion.WinRate;
                result.Tier = hexChampion.Tier;
                result.RankingTierSource = "Hexdata";
                result.RankingTierDerived = hexChampion.RankingTierDerived;
            }

            var current = selected.TopTen.FirstOrDefault(item =>
                string.Equals(ChampionAliases.Normalize(item.Slug), ChampionAliases.Normalize(slug),
                    StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ChampionAliases.Normalize(item.Name), ChampionAliases.Normalize(query),
                    StringComparison.OrdinalIgnoreCase));
            if (current != null)
            {
                result.Rank = current.Rank;
                result.WinRate = current.WinRate;
                result.Tier = current.Tier;
                result.RankingTierSource = selected.Source;
                result.RankingTierDerived = current.TierDerived;
            }
        }

        internal static void ValidateSharedRankingPagesForSmokeTest()
        {
            var now = new DateTime(2026, 11, 29, 0, 0, 0, DateTimeKind.Utc);
            var page = new SharedRankingPage(html => html == "valid", () => now);
            var calls = 0;
            Func<CancellationToken, Task<string>> valid = ct => { calls++; return Task.FromResult("valid"); };
            Func<CancellationToken, Task<string>> unavailable = ct =>
            {
                calls++;
                page.ObserveUnavailable(503);
                return Task.FromResult<string>(null);
            };
            if (page.ReadAsync(valid, CancellationToken.None).GetAwaiter().GetResult() != "valid" ||
                page.ReadAsync(valid, CancellationToken.None).GetAwaiter().GetResult() != "valid" || calls != 1)
                throw new InvalidOperationException("Shared rankings must reuse a validated fresh page.");
            now = now.AddMinutes(3);
            if (page.ReadAsync(unavailable, CancellationToken.None).GetAwaiter().GetResult() != null ||
                page.ReadAsync(valid, CancellationToken.None).GetAwaiter().GetResult() != null || calls != 2)
                throw new InvalidOperationException("HTTP 503 cooldown must suppress repeated global fetches.");
            now = now.AddMinutes(2);
            if (page.ReadAsync(valid, CancellationToken.None).GetAwaiter().GetResult() != "valid" || calls != 3)
                throw new InvalidOperationException("Expired source cooldown must allow recovery.");
            now = now.AddMinutes(3);
            page.ReadAsync(ct => { calls++; return Task.FromResult("invalid"); }, CancellationToken.None).GetAwaiter().GetResult();
            if (page.ReadAsync(valid, CancellationToken.None).GetAwaiter().GetResult() != "valid" || calls != 5)
                throw new InvalidOperationException("Invalid HTTP success must not poison shared ranking cache.");

            now = now.AddMinutes(3);
            var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var first = page.ReadAsync(ct => { calls++; return pending.Task; }, CancellationToken.None);
            using (var cancel = new CancellationTokenSource())
            {
                var abandoned = page.ReadAsync(valid, cancel.Token);
                var second = page.ReadAsync(valid, CancellationToken.None);
                cancel.Cancel();
                var cancelled = false;
                try { abandoned.GetAwaiter().GetResult(); }
                catch (OperationCanceledException) { cancelled = true; }
                pending.SetResult("valid");
                if (!cancelled || first.GetAwaiter().GetResult() != "valid" ||
                    second.GetAwaiter().GetResult() != "valid" || calls != 6)
                    throw new InvalidOperationException("Shared ranking gate must deduplicate without cancelling another caller.");
            }
        }

        internal static void ValidateChampionCacheForSmokeTest()
        {
            var cache = new ChampionQueryCache();
            var now = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);
            var item = new MayhemBuildItem { Id = "1001", Name = "Boots", IconUrl = "original" };
            var model = new MayhemChampionResult
            {
                ChampionName = "Hero",
                CoreItems = new List<string> { "Core" },
                CoreBuilds = new List<MayhemBuildPath> { new MayhemBuildPath {
                    Rank = 1, Items = new List<MayhemBuildItem> { item } } },
                StarterItems = new List<MayhemBuildItem> { item },
                BootItems = new List<MayhemBuildItem> { item },
                SummonerSpells = new List<MayhemBuildItem> { item },
                SkillPriority = new List<MayhemSkillPriority> { new MayhemSkillPriority { Key = "Q", Name = "Skill" } },
                Augments = new List<string> { "Augment" },
                AugmentRows = new List<MayhemAugmentRow> { new MayhemAugmentRow { Name = "Row", Rank = 1 } },
                AugmentRoutes = new List<MayhemDecisionRoute> { new MayhemDecisionRoute { Hint = "Hint" } },
                TopTen = new List<MayhemTopChampion> { new MayhemTopChampion { Name = "Top", Rank = 1 } },
                SkillIconUrls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Q", "skill" } },
                CoreItemIconUrls = new List<string> { "core" },
                AugmentIconUrls = new List<string> { "augment" }
            };
            cache.Store("Hero", model, now);
            item.Name = "caller-owned";
            model.CoreItems.Clear();
            model.TopTen[0].Name = "caller-owned";
            var first = cache.TryRead("hero", now);
            if (first == null || first.CoreItems[0] != "Core" || first.CoreBuilds[0].Items[0].Name != "Boots" ||
                first.TopTen[0].Name != "Top" || first.SkillIconUrls["q"] != "skill")
                throw new InvalidOperationException("Mutable caller data escaped into the raw query cache.");
            first.CoreBuilds[0].Items[0].Name = first.StarterItems[0].Name = first.BootItems[0].Name =
                first.SummonerSpells[0].Name = first.SkillPriority[0].Name = first.AugmentRows[0].Name = "changed";
            first.AugmentRoutes[0].Hint = first.TopTen[0].Name = "changed";
            first.CoreItems.Clear();
            first.Augments.Clear();
            first.SkillIconUrls.Clear();
            first.CoreItemIconUrls.Clear();
            first.AugmentIconUrls.Clear();
            var second = cache.TryRead("Hero", now.AddMinutes(1));
            if (second == null || second.CoreItems[0] != "Core" || second.CoreBuilds[0].Items[0].Name != "Boots" ||
                second.StarterItems[0].Name != "Boots" || second.BootItems[0].Name != "Boots" ||
                second.SummonerSpells[0].Name != "Boots" || second.SkillPriority[0].Name != "Skill" ||
                second.Augments[0] != "Augment" || second.AugmentRows[0].Name != "Row" ||
                second.AugmentRoutes[0].Hint != "Hint" || second.TopTen[0].Name != "Top" ||
                second.SkillIconUrls["q"] != "skill" || second.CoreItemIconUrls[0] != "core" ||
                second.AugmentIconUrls[0] != "augment")
                throw new InvalidOperationException("Query cache returned shared nested guide state.");
            if (cache.TryRead("Hero", now.AddMinutes(10)) != null || cache.Count != 0)
                throw new InvalidOperationException("Expired guide cache was retained.");
            cache.Store("future", model, now);
            if (cache.TryRead("future", now.AddSeconds(-1)) != null)
                throw new InvalidOperationException("Clock rollback reused a future guide cache entry.");
            for (var i = 0; i < 257; i++)
                cache.Store("alias-" + i, model, now.AddSeconds(i));
            if (cache.Count != 256 || cache.TryRead("alias-0", now.AddSeconds(257)) != null ||
                cache.TryRead("alias-256", now.AddSeconds(257)) == null)
                throw new InvalidOperationException("Guide cache capacity or oldest-entry eviction failed.");
            cache.Store("new", model, now.AddMinutes(15));
            if (cache.Count != 1 || cache.TryRead("new", now.AddMinutes(15)) == null)
                throw new InvalidOperationException("Expired alias cache entries accumulated.");
            using (var cancelled = new CancellationTokenSource())
            {
                cancelled.Cancel();
                var result = QueryAsync("Hero", cancelled.Token).GetAwaiter().GetResult();
                if (result == null || string.IsNullOrEmpty(result.ErrorMessage))
                    throw new InvalidOperationException("Pre-canceled guide query returned a successful result.");
            }
        }

        internal static void ValidateChampionRankingForSmokeTest()
        {
            var selected = new MayhemRankingSnapshot
            {
                Source = "ARAMGG", Patch = "26.20",
                TopTen = Enumerable.Range(1, 10).Select(rank => new MayhemTopChampion
                {
                    Rank = rank, Name = "Champion" + rank, Slug = "champion" + rank,
                    WinRate = 50 + rank, Tier = "S"
                }).ToList()
            };
            var tierOnly = new MayhemChampionResult();
            ParseRankingChampion("Patch: 16.23 Rank: 74", tierOnly, true);
            if (tierOnly.Rank != 74 || tierOnly.RankingPatch != "16.23" || tierOnly.RankingTierSource != "ARAMMayhem" ||
                tierOnly.Augments.Count != 0 || InferTier(tierOnly.Rank.Value) != "B")
                throw new InvalidOperationException("Bounded champion rating detail parsing changed.");
            var boundaryHome = ParseTopTen("TOP 10 1 HeroOne S+ 100% 2 HeroTwo S+ 0.25%");
            if (boundaryHome.Count != 2 || boundaryHome[0].WinRate != 100 || boundaryHome[1].WinRate != 0.25 ||
                ParseTopTen("TOP 10 1 HeroOne S+ 150%").Count != 0)
                throw new InvalidOperationException("Homepage percentages must not be truncated or converted from ratios.");
            var boundaryHex = ParseHexdataRows("<a href='/hero/1-heroone'>HeroOne</a> 胜率0.25% 样本");
            if (boundaryHex.Count != 1 || boundaryHex[0].WinRate != 0.25)
                throw new InvalidOperationException("Hexdata percentage was incorrectly scaled.");
            var outsideTopTen = new MayhemChampionResult
            {
                ChampionSlug = "vladimir", RankingPatch = "16.20",
                Rank = 74, WinRate = 48.5, Tier = "B", PickRate = 6.4
            };
            ApplyChampionRanking(outsideTopTen, selected, null, false, "vladimir", "vladimir");
            if (outsideTopTen.Rank != 74 || outsideTopTen.WinRate != 48.5 ||
                outsideTopTen.Tier != "B" || outsideTopTen.PickRate != 6.4)
                throw new InvalidOperationException("Non-top-ten current hero statistics were dropped.");

            var unverified = new MayhemChampionResult
            {
                RankingPatch = null, Rank = 99, WinRate = 42.5, Tier = "C"
            };
            ApplyChampionRanking(unverified, selected, null, false, "kalista", "kalista");
            if (unverified.Rank != 99 || unverified.WinRate != 42.5)
                throw new InvalidOperationException("Unverified hero statistics were silently discarded.");

            var stale = new MayhemChampionResult
            {
                RankingPatch = "16.19", Rank = 74, WinRate = 48.5, Tier = "B", PickRate = 6.4
            };
            ApplyChampionRanking(stale, selected, null, false, "vladimir", "vladimir");
            if (stale.Rank.HasValue || stale.WinRate.HasValue ||
                stale.PickRate.HasValue || !string.IsNullOrWhiteSpace(stale.Tier))
                throw new InvalidOperationException("Known stale hero statistics were accepted.");

            var topTen = new MayhemChampionResult
            {
                RankingPatch = "16.19", Rank = 83, WinRate = 40, Tier = "C"
            };
            ApplyChampionRanking(topTen, selected, null, false, "champion3", "champion3");
            if (topTen.Rank != 3 || topTen.WinRate != 53 || topTen.Tier != "S")
                throw new InvalidOperationException("Current top-ten hero statistics were not restored.");
        }

        private static MayhemRankingSnapshot _compactRanking;
        private static DateTime _compactRankingFetchedUtc;
        private static bool _compactDiskChecked;
        private static readonly SemaphoreSlim CompactRankingGate = new SemaphoreSlim(1, 1);

        // Small file, loaded once per process. This is a public-data cache, never an
        // account or session cache, and never advertised as the latest CN version.
        internal static MayhemRankingSnapshot GetCachedCompactRanking(out bool stale)
        {
            stale = true;
            lock (Sync)
            {
                if (!_compactDiskChecked)
                {
                    _compactDiskChecked = true;
                    var disk = MayhemCompactRankingCache.TryLoad();
                    if (disk != null)
                    {
                        _compactRanking = disk.Ranking;
                        _compactRankingFetchedUtc = disk.SavedUtc;
                    }
                }
                if (!MayhemRankingSourceService.IsComplete(_compactRanking))
                    return null;
                var age = DateTime.UtcNow - _compactRankingFetchedUtc;
                if (age < TimeSpan.FromMinutes(-5) ||
                    age > MayhemCompactRankingCache.MaximumAge) return null;
                stale = age < TimeSpan.Zero || age > MayhemCompactRankingCache.FreshFor;
                return _compactRanking;
            }
        }

        // Lightweight read-only rank path. Never blocks the UI on OP.GG build/augment pages.
        // One cached full ranking serves every visible champion and tier label.
        internal static async Task<MayhemRankingSnapshot> QueryCompactRankingAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            bool stale;
            var existing = GetCachedCompactRanking(out stale);
            if (existing != null && !stale) return existing;

            await CompactRankingGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                existing = GetCachedCompactRanking(out stale);
                if (existing != null && !stale) return existing;

                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(3.2));
                    var ct = timeout.Token;
                    var hexTask = GetSafeAsync(HexdataHeroesUrl, TimeSpan.FromSeconds(1.9), ct);
                    var aramTask = GetSafeAsync(AramggRankingUrl, TimeSpan.FromSeconds(2.6), ct);
                    var mayhemTask = GetSafeAsync(RankingBaseUrl + "/", TimeSpan.FromSeconds(3.0), ct);
                    var candidates = new List<MayhemRankingSnapshot>();

                    // Return promptly when a full, patch-labeled source is available. No per-avatar HTTP.
                    var tasks = new List<Task<string>> { hexTask, aramTask, mayhemTask };
                    try
                    {
                    while (tasks.Count > 0)
                    {
                        Task<string> done;
                        try { done = await Task.WhenAny(tasks).ConfigureAwait(false); }
                        catch (OperationCanceledException) { break; }
                        tasks.Remove(done);
                        string html = null;
                        try { html = await done.ConfigureAwait(false); }
                        catch (OperationCanceledException) { if (token.IsCancellationRequested) throw; }
                        catch (Exception) { }
                        token.ThrowIfCancellationRequested();
                        MayhemRankingSnapshot candidate;
                        if (ReferenceEquals(done, hexTask))
                        {
                            candidate = ParseHexdataFullRanking(html);
                        }
                        else if (ReferenceEquals(done, aramTask))
                            candidate = MayhemRankingSourceService.ParseAramgg(html);
                        else
                            candidate = new MayhemRankingSnapshot
                            {
                                Source = "ARAMMayhem",
                                Patch = MayhemRankingSourceService.ReadPatch(html),
                                TopTen = ParseTopTen(html)
                            };
                        if (MayhemRankingSourceService.IsComplete(candidate))
                        {
                            candidates.Add(candidate);
                            var selected = MayhemRankingSourceService.Select(candidates.ToArray());
                            var now = DateTime.UtcNow;
                            lock (Sync)
                            {
                                _compactRanking = selected;
                                _compactRankingFetchedUtc = now;
                                _compactDiskChecked = true;
                            }
                            // Best-effort atomic save; never hold back the primary UI result on disk failure.
                            MayhemCompactRankingCache.TrySave(selected, null, now);
                            // Release outstanding CDN requests as soon as one valid ranking is available.
                            return selected;
                        }
                        if (ct.IsCancellationRequested) break;
                    }
                    token.ThrowIfCancellationRequested();
                    }
                    finally
                    {
                        await CancelableHttpContentReader.CancelAndObserveSourcesAsync(timeout,
                            new Task[] { hexTask, aramTask, mayhemTask }).ConfigureAwait(false);
                    }
                }
                return null;
            }
            finally { CompactRankingGate.Release(); }
        }

        // Best-effort second stage. A complete top-ten can paint immediately, then
        // a CN full ranking may fill the other champion badges without blocking first paint.
        internal static async Task<MayhemRankingSnapshot> QueryCompactFullRosterAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            bool stale;
            var current = GetCachedCompactRanking(out stale);
            if (MayhemRankingSourceService.IsExpandedValid(current)) return current;

            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(2.4));
                string html;
                try
                {
                    html = await GetSafeAsync(HexdataHeroesUrl,
                        TimeSpan.FromSeconds(2.2), timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { if (token.IsCancellationRequested) throw; return null; }
                var candidate = ParseHexdataFullRanking(html);
                if (!MayhemRankingSourceService.IsExpandedValid(candidate)) return null;

                await CompactRankingGate.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    token.ThrowIfCancellationRequested();
                    current = GetCachedCompactRanking(out stale);
                    var winner = MayhemRankingSourceService.Select(current, candidate);
                    if (!ReferenceEquals(winner, candidate)) return null;
                    var now = DateTime.UtcNow;
                    lock (Sync)
                    {
                        _compactRanking = winner;
                        _compactRankingFetchedUtc = now;
                        _compactDiskChecked = true;
                    }
                    MayhemCompactRankingCache.TrySave(winner, null, now);
                    return winner;
                }
                finally { CompactRankingGate.Release(); }
            }
        }

        // Use the same three shared ranking pages and selection policy as the champion guide.
        // A quick TOP10 result must not prevent reading a complete roster from another page.
        internal static async Task<MayhemRankingSnapshot> QueryChampionRankingAsync(CancellationToken token)
        {
            var sources = await ProbeRankingSourcesAsync(token).ConfigureAwait(false);
            return MayhemRankingSourceService.Select(sources.ToArray());
        }

        // Only the existing champion ranking detail is needed when the selected ranking
        // lacks a row. Do not fetch augments, equipment, balance or visual assets.
        private static readonly Dictionary<string, Tuple<DateTime, MayhemChampionResult>> TierCache =
            new Dictionary<string, Tuple<DateTime, MayhemChampionResult>>(StringComparer.Ordinal);
        private static readonly SemaphoreSlim TierReads = new SemaphoreSlim(4, 4);

        internal static async Task<MayhemChampionResult> QueryChampionTierAsync(
            string query, MayhemRankingSnapshot ranking, CancellationToken token)
        {
            if (!MayhemRankingSourceService.IsComplete(ranking) ||
                !ChampionAliases.TryResolve(query, out var slug) ||
                !Regex.IsMatch(slug, @"^[a-z0-9-]{1,40}$")) return null;
            var cached = Cache.TryRead(query, DateTime.UtcNow);
            if (cached != null && MayhemRankingSourceService.SamePatch(cached.RankingPatch, ranking.Patch) &&
                MayhemRankingSourceService.SamePatch(cached.SelectedRankingPatch, ranking.Patch) &&
                (UsableRank(cached.Rank) || !string.IsNullOrWhiteSpace(cached.Tier)) &&
                (cached.RankingTierSource == "ARAMMayhem" || cached.RankingTierSource == ranking.Source))
                return cached;
            var key = slug + ":" + MayhemRankingSourceService.PatchOrder(ranking.Patch);
            await TierReads.WaitAsync(token).ConfigureAwait(false);
            try
            {
                lock (TierCache)
                {
                    if (TierCache.TryGetValue(key, out var entry) && entry.Item1 > DateTime.UtcNow)
                        return entry.Item2;
                }
                var html = await GetSafeAsync(RankingBaseUrl + "/build/" + slug + "/",
                    TimeSpan.FromSeconds(2.8), token).ConfigureAwait(false);
                var result = new MayhemChampionResult { Query = query, ChampionSlug = slug };
                ParseRankingChampion(html, result, true);
                token.ThrowIfCancellationRequested();
                if (!MayhemRankingSourceService.SamePatch(result.RankingPatch, ranking.Patch) ||
                    (!UsableRank(result.Rank) && string.IsNullOrWhiteSpace(result.Tier))) result = null;
                else if (!UsableRank(result.Rank)) result.Rank = null;
                lock (TierCache)
                {
                    if (TierCache.Count >= 128 && !TierCache.ContainsKey(key))
                        TierCache.Remove(TierCache.OrderBy(pair => pair.Value.Item1).First().Key);
                    TierCache[key] = Tuple.Create(DateTime.UtcNow.AddMinutes(result == null ? 1 : 10), result);
                }
                return result;
            }
            finally { TierReads.Release(); }
        }

        private static bool UsableRank(int? rank) => rank.HasValue && rank.Value >= 1 && rank.Value <= 200;

        internal static async Task<IList<MayhemRankingSnapshot>> ProbeRankingSourcesAsync(CancellationToken token)
        {
            var hexdataTask = GetSafeAsync(HexdataHeroesUrl, TimeSpan.FromSeconds(3.5), token);
            var aramggTask = GetSafeAsync(AramggRankingUrl, TimeSpan.FromSeconds(3.5), token);
            var mayhemTask = GetSafeAsync(RankingBaseUrl + "/", TimeSpan.FromSeconds(3.5), token);
            await Task.WhenAll(hexdataTask, aramggTask, mayhemTask).ConfigureAwait(false);

            var hexdataHtml = await hexdataTask.ConfigureAwait(false);
            var mayhemHtml = await mayhemTask.ConfigureAwait(false);
            return new[]
            {
                ParseHexdataFullRanking(hexdataHtml),
                MayhemRankingSourceService.ParseAramgg(await aramggTask.ConfigureAwait(false)),
                new MayhemRankingSnapshot
                {
                    Source = "ARAMMayhem",
                    Patch = MayhemRankingSourceService.ReadPatch(mayhemHtml),
                    TopTen = ParseTopTen(mayhemHtml)
                }
            };
        }

        private static MayhemRankingSnapshot ParseHexdataFullRanking(string html)
        {
            var rows = ParseHexdataRows(html);
            var ranked = rows.Select(row => new MayhemTopChampion
            {
                Rank = row.Rank,
                Name = row.Name,
                Slug = row.Slug,
                WinRate = row.WinRate,
                // The source supplies ranks, not tier labels. Do not fabricate T0/T1.
                Tier = null
            }).ToList();
            return new MayhemRankingSnapshot
            {
                Source = "Hexdata",
                Patch = MayhemRankingSourceService.ReadPatch(html),
                TopTen = ranked.Take(10).ToList(),
                AllChampions = ranked.Count > 10 ? ranked : null
            };
        }

        private static bool ApplyHexdata(IList<HexdataChampionRow> rows, string slug, string query, MayhemChampionResult result)
        {
            if (rows == null || rows.Count == 0) return false;

            result.TopTen = rows.Take(10).Select(row => new MayhemTopChampion
            {
                Rank = row.Rank,
                Name = row.Name,
                Slug = row.Slug,
                WinRate = row.WinRate,
                Tier = InferTier(row.Rank), TierDerived = true
            }).ToList();

            var normalizedQuery = ChampionAliases.Normalize(query);
            var target = rows.FirstOrDefault(row => string.Equals(row.Slug, slug, StringComparison.OrdinalIgnoreCase));
            if (target == null)
            {
                target = rows.FirstOrDefault(row =>
                {
                    var name = ChampionAliases.Normalize(row.Name);
                    return normalizedQuery.Length > 0 && (name.Contains(normalizedQuery) || normalizedQuery.Contains(name));
                });
            }
            if (target == null) return false;

            result.ChampionName = target.Name;
            result.Rank = target.Rank;
            result.WinRate = target.WinRate;
            result.Tier = InferTier(target.Rank);
            result.RankingTierSource = "Hexdata";
            result.RankingTierDerived = true;
            return true;
        }

        private static List<HexdataChampionRow> ParseHexdataRows(string html)
        {
            var output = new List<HexdataChampionRow>();
            if (string.IsNullOrWhiteSpace(html)) return output;
            var normalized = NormalizeEscapedHtml(html);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var anchors = Regex.Matches(
                normalized,
                "<a\\b[^>]*href\\s*=\\s*[\"'](?<href>[^\"']*/hero/(?<id>\\d+)-(?<slug>[a-z0-9-]+))[^\"']*[\"'][^>]*>(?<body>.*?)</a>",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);

            foreach (Match anchor in anchors)
            {
                var slug = WebUtility.HtmlDecode(anchor.Groups["slug"].Value).Trim();
                var name = ExtractPreferredChampionName(CleanText(anchor.Groups["body"].Value));
                if (string.IsNullOrWhiteSpace(slug) || string.IsNullOrWhiteSpace(name) ||
                    string.Equals(name, "查看详情", StringComparison.OrdinalIgnoreCase) || seen.Contains(slug)) continue;

                var windowLength = Math.Min(700, normalized.Length - anchor.Index);
                var window = CleanText(normalized.Substring(anchor.Index, windowLength));
                var winText = First(
                    Match(window, "胜率\\s*(?<v>[0-9]{1,3}(?:\\.[0-9]+)?)%", false),
                    Match(window, "(?<![0-9.+-])(?<v>[0-9]{1,3}(?:\\.[0-9]+)?)%\\s*[·•]?\\s*样本", false));
                double winRate;
                if (!MayhemRankingSourceService.TryParsePercent(winText + "%", out winRate)) continue;

                seen.Add(slug);
                output.Add(new HexdataChampionRow
                {
                    Rank = output.Count + 1,
                    Name = name,
                    Slug = slug,
                    WinRate = winRate
                });
            }
            return output;
        }

        private static string ResolveSlugFromHexdata(string html, string query)
        {
            var target = ChampionAliases.Normalize(query);
            if (target.Length == 0) return null;
            foreach (var row in ParseHexdataRows(html))
            {
                var name = ChampionAliases.Normalize(row.Name);
                if (name == target || name.Contains(target) || target.Contains(name)) return row.Slug;
            }
            return null;
        }

        private static void ApplyOfficialPatch(
            MayhemChampionResult result,
            TencentMayhemPatchSnapshot official,
            bool fullStateFetched,
            string query)
        {
            if (official == null)
            {
                if (fullStateFetched && string.IsNullOrWhiteSpace(result.BalanceSummary))
                    result.BalanceSummary = "当前版本未发现英雄专属平衡修正。";
                return;
            }

            result.Patch = official.Patch;
            var changes = official.FindChampionChanges(result.ChampionName, query);
            var rankingPatch = result.RankingPatch;
            var fullStateCurrent = fullStateFetched &&
                                   !string.IsNullOrWhiteSpace(rankingPatch) &&
                                   PatchesMatch(rankingPatch, official.Patch);

            if (fullStateFetched && !string.IsNullOrWhiteSpace(rankingPatch) && !fullStateCurrent)
            {
                result.RankingPatch = null;
                result.BalanceSummary = changes.Count > 0
                    ? "国服 " + official.Patch + " 本版本官方改动（完整当前状态同步中）：" + string.Join(" · ", changes)
                    : "国服 " + official.Patch + " 平衡状态正在同步，暂不展示 " + rankingPatch + " 的旧数值。";
                return;
            }

            if (fullStateCurrent)
            {
                if (string.IsNullOrWhiteSpace(result.BalanceSummary))
                    result.BalanceSummary = "当前版本：无英雄专属修正。";
                return;
            }

            if (string.IsNullOrWhiteSpace(result.BalanceSummary) && changes.Count > 0)
            {
                result.BalanceSummary = "国服 " + official.Patch + " 本版本官方改动（非完整当前状态）：" + string.Join(" · ", changes);
            }
        }

        private static bool PatchesMatch(string first, string second)
        {
            return MayhemRankingSourceService.SamePatch(first, second);
        }

        private static string BuildSourceNote(MayhemRankingSnapshot selected,
            bool detailAvailable, bool opgg, TencentMayhemPatchSnapshot official)
        {
            var parts = new List<string>();
            parts.Add(selected == null ? "排行：完整榜单暂不可用" :
                "排行：" + selected.Source + " · " + selected.Patch +
                (official != null && !MayhemRankingSourceService.SamePatch(selected.Patch, official.Patch)
                    ? "（与国服版本不一致）" : string.Empty));
            parts.Add(opgg ? "攻略：OP.GG 已补充" : "攻略：OP.GG 未连接也可查询");
            parts.Add(detailAvailable ? "平衡：ARAMMayhem 详情已连接" : "平衡：完整状态未连接");
            parts.Add(official != null ? "国服版本：腾讯官网已校验" : "国服版本：本次未校验");
            return string.Join("；", parts);
        }

        private static Task<string> GetQuerySourceAsync(string url, TimeSpan budget,
            CancellationToken deadline, CancellationToken caller)
        {
            return CancelableHttpContentReader.AwaitOptionalSourceAsync(
                GetSafeAsync(url, budget, deadline), caller);
        }

        private static Task<string> GetSafeAsync(string url, TimeSpan budget, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            SharedRankingPage shared;
            if (SharedRankingPages.TryGetValue(url, out shared))
                return shared.ReadAsync(ct => FetchSourceAsync(url, budget, shared, ct), token);
            return FetchSourceAsync(url, budget, null, token);
        }

        private static async Task<string> FetchSourceAsync(string url, TimeSpan budget,
            SharedRankingPage shared, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!CloudRouteControl.PublicSourceAllowed(url, ref budget)) return null;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                timeout.CancelAfter(budget);
                var watch = Stopwatch.StartNew();
                try
                {
                    using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                    using (var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                        {
                            token.ThrowIfCancellationRequested();
                            var status = (int)response.StatusCode;
                            if (shared != null) shared.ObserveUnavailable(status);
                            AppLog.Info("Mayhem source returned HTTP " + status + ": " + url + "; ms=" + watch.ElapsedMilliseconds);
                            return null;
                        }
                        var text = await CancelableHttpContentReader.ReadStringAsync(response.Content, timeout.Token).ConfigureAwait(false);
                        AppLog.Info("Mayhem source response: " + url + "; ms=" + watch.ElapsedMilliseconds +
                            "; chars=" + text.Length);
                        return text;
                    }
                }
                catch (OperationCanceledException)
                {
                    AppLog.Info("Mayhem source budget expired: " + url + "; ms=" + watch.ElapsedMilliseconds);
                    if (token.IsCancellationRequested) throw;
                    return null;
                }
                catch (Exception exception)
                {
                    token.ThrowIfCancellationRequested();
                    if (timeout.IsCancellationRequested && CancelableHttpContentReader.IsCancellationSideEffect(exception))
                    {
                        AppLog.Info("Mayhem source budget expired: " + url + "; ms=" + watch.ElapsedMilliseconds);
                        return null;
                    }
                    AppLog.Info("Mayhem source request failed: " + url + "; ms=" + watch.ElapsedMilliseconds + "; " + exception.GetType().Name);
                    return null;
                }
            }
        }

        private static HttpClient CreateClient()
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/151.0 FACM/3.1");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9,en;q=0.7");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/json;q=0.9,*/*;q=0.7");
            return client;
        }

        private static void ParseOpggChampion(string html, MayhemChampionResult result)
        {
            if (string.IsNullOrWhiteSpace(html)) return;
            var normalized = NormalizeEscapedHtml(html);
            var text = CleanText(normalized);
            var h1 = Match(normalized, "<h1[^>]*>(?<v>.*?)</h1>", true);

            if (string.IsNullOrWhiteSpace(result.ChampionName))
                result.ChampionName = First(CleanName(h1), result.ChampionName);
            if (string.IsNullOrWhiteSpace(result.Patch))
                result.Patch = First(
                    Match(text, "(?:在|Patch\\s*)?(?<v>\\d{1,2}\\.\\d{1,2})\\s*(?:版本|Patch)", false),
                    Match(text, "(?:版本|Patch)\\s*(?<v>\\d{1,2}\\.\\d{1,2})", false),
                    result.Patch);
            if (string.IsNullOrWhiteSpace(result.SkillOrder)) result.SkillOrder = ExtractSkillOrder(text);

            var items = ExtractAltSection(
                normalized,
                new[] { "核心装备", "核心出装", "Builds Table", "Core builds", "Core Items" },
                new[] { "广告", "增幅装置", "Augments", "召唤师技能", "Summoner" },
                4);
            if (items.Count > 0) result.CoreItems = items;

            var augments = ExtractAltSection(
                normalized,
                new[] { " 增幅装置", "增幅装置", "强化符文", "Augments" },
                new[] { "召唤师技能", "Summoner", "技能加点", "Skills" },
                8);
            if (augments.Count > 0) result.Augments = augments;
        }

        private static void ParseRankingChampion(string html, MayhemChampionResult result, bool ratingOnly = false)
        {
            if (string.IsNullOrWhiteSpace(html)) return;
            var text = CleanText(NormalizeEscapedHtml(html));
            var augmentsStart = text.IndexOf("Best Augments for", StringComparison.OrdinalIgnoreCase);
            var overview = text.Substring(0, Math.Min(1100, augmentsStart >= 0 ? augmentsStart : text.Length));
            var overviewRank = Match(overview, @"\b(?:S\+|S|A|B|C|D|F)\s*#(?<v>\d{1,3})\s*Rank", false);
            int currentRank;
            if (int.TryParse(overviewRank, out currentRank) && currentRank > 0)
            {
                result.Rank = currentRank;
                result.RankingTierSource = "ARAMMayhem";
                result.RankingTierDerived = false;
            }
            var overviewTier = Match(overview, @"\b(?<v>S\+|S|A|B|C|D|F)\s*#\d{1,3}\s*Rank", false);
            if (!string.IsNullOrWhiteSpace(overviewTier)) result.Tier = overviewTier;

            result.RankingPatch = First(
                Match(text, "Patch\\s*:\\s*(?<v>\\d{1,2}\\.\\d{1,2})", false),
                Match(text, "patch\\s*(?<v>\\d{1,2}\\.\\d{1,2})", false),
                result.RankingPatch);
            if (string.IsNullOrWhiteSpace(result.Tier))
                result.Tier = Match(text, "\\b(?<v>S\\+|S|A|B|C|D|F)\\s+Tier\\s+ARAM", false);
            if (!result.Rank.HasValue)
            {
                int rank;
                var rankText = Match(text, "Rank\\s*:\\s*(?<v>\\d{1,3})", false);
                if (int.TryParse(rankText, NumberStyles.Integer, CultureInfo.InvariantCulture, out rank)) result.Rank = rank;
            }

            if (result.Rank.HasValue) result.RankingTierSource = "ARAMMayhem";
            if (ratingOnly) return;
            if (!result.WinRate.HasValue)
                result.WinRate = FirstRate(
                    Match(text, "(?<v>\\d{1,2}(?:\\.\\d+)?)%\\s*WR", false),
                    Match(text, "win rate\\s*(?<v>\\d{1,2}(?:\\.\\d+)?)%", false),
                    result.WinRate);
            result.PickRate = FirstRate(
                Match(text, "(?<v>\\d{1,2}(?:\\.\\d+)?)%\\s*PR", false),
                Match(text, "pick rate\\s*(?<v>\\d{1,2}(?:\\.\\d+)?)%", false),
                result.PickRate);

            result.BalanceSummary = ParseBalanceAdjustments(text);
            if (result.Augments.Count == 0) result.Augments = ParseRankingAugments(text, 8);
        }

        internal static IList<MayhemTopChampion> ParseTopTenForSmokeTest(string html)
        {
            return ParseTopTen(html);
        }

        private static List<MayhemTopChampion> ParseTopTen(string html)
        {
            var output = new List<MayhemTopChampion>();
            if (string.IsNullOrWhiteSpace(html)) return output;
            var text = CleanText(NormalizeEscapedHtml(html));
            var marker = text.IndexOf("TOP 10 Highest Win Rate Champions", StringComparison.OrdinalIgnoreCase);
            if (marker < 0) marker = text.IndexOf("TOP 10", StringComparison.OrdinalIgnoreCase);
            var section = marker < 0 ? text : text.Substring(marker, Math.Min(2200, text.Length - marker));

            foreach (Match match in Regex.Matches(
                section,
                "(?<!\\d)(?<r>10|[1-9])\\s+(?<n>[A-Za-z][A-Za-z0-9' .-]{1,30}?)\\s+(?:(?<t>S\\+|S|A|B|C)\\s*(?:[▲▼]\\s*\\d+)?\\s*)?(?<w>[0-9]{1,3}(?:\\.[0-9]{1,2})?)%",
                RegexOptions.IgnoreCase))
            {
                int rank;
                if (!int.TryParse(match.Groups["r"].Value, out rank)) continue;
                var name = match.Groups["n"].Value.Trim();
                double win;
                if (!MayhemRankingSourceService.TryParsePercent(match.Groups["w"].Value + "%", out win) ||
                    output.Any(item => item.Rank == rank)) continue;
                output.Add(new MayhemTopChampion
                {
                    Rank = rank,
                    Name = name,
                    Slug = ChampionAliases.Slugify(name),
                    WinRate = win,
                    Tier = First(match.Groups["t"].Value, InferTier(rank)), TierDerived = !match.Groups["t"].Success
                });
            }
            return output.OrderBy(item => item.Rank).Take(10).ToList();
        }

        private static string ResolveSlugFromOpgg(string html, string query)
        {
            var target = ChampionAliases.Normalize(query);
            var normalized = NormalizeEscapedHtml(html ?? string.Empty);
            foreach (Match match in Regex.Matches(normalized, "/aram-mayhem/(?<slug>[^/\"'?]+)/build", RegexOptions.IgnoreCase))
            {
                var slug = match.Groups["slug"].Value;
                var start = Math.Max(0, match.Index - 300);
                var length = Math.Min(normalized.Length - start, 700);
                var window = normalized.Substring(start, length);
                if (ChampionAliases.Normalize(slug) == target || ChampionAliases.Normalize(CleanText(window)).Contains(target)) return slug;
            }
            return null;
        }

        private static string ExtractSkillOrder(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var start = IndexOfAny(text, new[] { "技能加点", "Skill order", "SkillOrder Table" }, 0);
            var section = start < 0 ? text : text.Substring(start, Math.Min(700, text.Length - start));
            var match = Regex.Match(section, "(?<v>(?:\\b[QWER]\\b[\\s>→·,/|-]*){10,18})", RegexOptions.IgnoreCase);
            if (!match.Success) return null;
            var letters = Regex.Matches(match.Groups["v"].Value.ToUpperInvariant(), "[QWER]")
                .Cast<Match>()
                .Select(item => item.Value)
                .Take(18)
                .ToArray();
            return letters.Length < 8 ? null : string.Join(" → ", letters);
        }

        private static List<string> ExtractAltSection(string html, string[] startMarkers, string[] endMarkers, int max)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(html)) return result;
            var start = IndexOfAny(html, startMarkers, 0);
            if (start < 0) return result;
            var end = IndexOfAny(html, endMarkers, start + 2);
            if (end < 0 || end <= start) end = Math.Min(html.Length, start + 18000);
            var section = html.Substring(start, Math.Min(end - start, 18000));

            foreach (Match match in Regex.Matches(
                section,
                "(?:alt\\s*=\\s*[\"']|\"alt\"\\s*:\\s*\")(?<v>[^\"']{1,100})[\"']",
                RegexOptions.IgnoreCase))
            {
                var value = WebUtility.HtmlDecode(match.Groups["v"].Value).Trim();
                if (!IsUsefulName(value)) continue;
                if (result.Any(item => string.Equals(item, value, StringComparison.OrdinalIgnoreCase))) continue;
                result.Add(value);
                if (result.Count >= max) break;
            }
            return result;
        }

        private static bool IsUsefulName(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length < 2) return false;
            var lower = value.ToLowerInvariant();
            if (lower.Contains("logo") || lower.Contains("advert") || lower.Contains("op.gg") || lower == "image") return false;
            if (Regex.IsMatch(value, "^(技能|装备|出装|强化|增幅|表格|table|闪现|标记)$", RegexOptions.IgnoreCase)) return false;
            if (Regex.IsMatch(value, "^[QWER]$", RegexOptions.IgnoreCase)) return false;
            return true;
        }

        private static List<string> ParseRankingAugments(string text, int max)
        {
            var output = new List<string>();
            var start = text.IndexOf("Best Augments for", StringComparison.OrdinalIgnoreCase);
            if (start < 0) return output;
            var end = text.IndexOf("Augment Combos", start, StringComparison.OrdinalIgnoreCase);
            if (end < 0) end = Math.Min(text.Length, start + 1200);
            var section = text.Substring(start, Math.Min(end - start, 1200));
            foreach (Match match in Regex.Matches(section, "(?<n>[A-Za-z][A-Za-z' :+-]{2,44}?)(?:\\d{1,2}(?:\\.\\d+)?)%"))
            {
                var name = Regex.Replace(match.Groups["n"].Value, "^Best Augments for\\s+[A-Za-z' .-]+", string.Empty, RegexOptions.IgnoreCase).Trim();
                if (name.Length < 2 || output.Contains(name)) continue;
                output.Add(name);
                if (output.Count >= max) break;
            }
            return output;
        }

        private static string ParseBalanceAdjustments(string text)
        {
            var values = new List<string>();
            var pattern = "(?<name>Damage\\s+Dealt|Damage\\s+Taken|Attack\\s+Speed|Ability\\s+Haste|Cooldown\\s+Reduction|Healing|Shielding|Tenacity|Minion\\s+Damage)\\s*(?<v>[+-]?\\d+(?:\\.\\d+)?%?)";
            foreach (Match match in Regex.Matches(text ?? string.Empty, pattern, RegexOptions.IgnoreCase))
            {
                var translated = TranslateBalanceName(match.Groups["name"].Value);
                var item = translated + " " + match.Groups["v"].Value;
                if (!values.Any(value => string.Equals(value, item, StringComparison.OrdinalIgnoreCase))) values.Add(item);
                if (values.Count >= 10) break;
            }
            return values.Count == 0 ? null : string.Join("  ·  ", values);
        }

        private static string TranslateBalanceName(string value)
        {
            switch (Regex.Replace((value ?? string.Empty).Trim().ToLowerInvariant(), "\\s+", " "))
            {
                case "attack speed": return "攻击速度";
                case "damage dealt": return "造成伤害";
                case "damage taken": return "承受伤害";
                case "ability haste":
                case "cooldown reduction": return "技能急速";
                case "healing": return "治疗";
                case "shielding": return "护盾";
                case "tenacity": return "韧性";
                case "minion damage": return "对小兵伤害";
                default: return value.Trim();
            }
        }

        private static string ExtractPreferredChampionName(string value)
        {
            var text = (value ?? string.Empty).Trim();
            var match = Regex.Match(text, "[（(](?<v>[^）)]+)[）)]");
            return match.Success ? match.Groups["v"].Value.Trim() : text;
        }

        internal static string InferTier(int rank)
        {
            if (rank <= 10) return "S+";
            if (rank <= 30) return "S";
            if (rank <= 60) return "A";
            if (rank <= 100) return "B";
            return "C";
        }

        private static string NormalizeEscapedHtml(string value)
        {
            return (value ?? string.Empty)
                .Replace("\\u003c", "<")
                .Replace("\\u003e", ">")
                .Replace("\\u0026", "&")
                .Replace("\\\"", "\"")
                .Replace("\\/", "/");
        }

        private static int IndexOfAny(string text, IEnumerable<string> markers, int startIndex)
        {
            var indexes = markers
                .Where(marker => !string.IsNullOrWhiteSpace(marker))
                .Select(marker => text.IndexOf(marker, Math.Max(0, startIndex), StringComparison.OrdinalIgnoreCase))
                .Where(index => index >= 0)
                .ToArray();
            return indexes.Length == 0 ? -1 : indexes.Min();
        }

        private static string Match(string source, string pattern, bool strip)
        {
            var match = Regex.Match(source ?? string.Empty, pattern, RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (!match.Success) return null;
            return strip ? CleanText(match.Groups["v"].Value) : WebUtility.HtmlDecode(match.Groups["v"].Value).Trim();
        }

        private static string CleanText(string html)
        {
            var text = Regex.Replace(html ?? string.Empty, "<(script|style)[^>]*>.*?</\\1>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            text = Regex.Replace(text, "<[^>]+>", " ");
            return Regex.Replace(WebUtility.HtmlDecode(text), "\\s+", " ").Trim();
        }

        private static string CleanName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return value;
            var name = Regex.Replace(value, "\\s*(极地大乱斗|ARAM|Build|构建|出装).*$", string.Empty, RegexOptions.IgnoreCase).Trim();
            return Regex.Replace(name, "^(Image:|图片:)\\s*", string.Empty, RegexOptions.IgnoreCase).Trim();
        }

        private static string First(params string[] values)
        {
            return values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        }

        private static double? FirstRate(string first, string second, double? fallback)
        {
            return Rate(first) ?? Rate(second) ?? fallback;
        }

        private static double? Rate(string value)
        {
            double number;
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) return null;
            if (number > 0 && number <= 1) number *= 100D;
            return number >= 0 && number <= 100 ? (double?)number : null;
        }

        private static string Title(string slug)
        {
            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase((slug ?? string.Empty).Replace("-", " "));
        }

        private static void Report(IProgress<string> progress, string message)
        {
            if (progress != null) progress.Report(message);
        }
    }
}
