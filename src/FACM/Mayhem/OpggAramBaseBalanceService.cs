using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using FACM.Services;
using FACM.League;
using FACM.Online;

namespace FACM.Mayhem
{
    internal sealed class AramBaseBalanceChange
    {
        public string Key { get; set; }
        public string Label { get; set; }
        public string Value { get; set; }
        public string Direction { get; set; }
    }

    internal sealed class AramBaseBalanceSnapshot
    {
        public string Status { get; set; }
        public string Patch { get; set; }
        public string DisplayPatch { get; set; }
        public bool Complete { get; set; }
        public bool CurrentPatchVerified { get; set; }
        public List<AramBaseBalanceChange> Changes { get; set; } = new List<AramBaseBalanceChange>();
        public string Summary { get; set; }
        public string ErrorClass { get; set; }
        public string SourceUrl { get; set; }
    }

    internal static class OpggAramBaseBalanceService
    {
        private const string LocalizedBaseUrl = "https://op.gg/zh-cn/lol/modes/aram/";
        private const string GlobalBaseUrl = "https://op.gg/lol/modes/aram/";
        private static readonly HttpClient Client = CreateClient();
        private static readonly BalanceCache Cache = new BalanceCache();

        private sealed class BalanceCache
        {
            private const int MaximumEntries = 256;
            private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
            private readonly object _sync = new object();
            private readonly ReadFlightRegistry _flights = new ReadFlightRegistry();
            private readonly Dictionary<string, CacheEntry> _entries =
                new Dictionary<string, CacheEntry>(StringComparer.Ordinal);

            private sealed class CacheEntry
            {
                internal DateTime SavedUtc;
                internal AramBaseBalanceSnapshot Snapshot;
            }

            private static bool Fresh(CacheEntry entry, DateTime now)
            {
                var age = now - entry.SavedUtc;
                return age >= TimeSpan.Zero && age < Lifetime;
            }

            private AramBaseBalanceSnapshot Read(string key, string expectedPatch, DateTime now)
            {
                lock (_sync)
                {
                    if (!_entries.TryGetValue(key, out var entry)) return null;
                    if (!Fresh(entry, now))
                    {
                        _entries.Remove(key);
                        return null;
                    }
                    if (!CachedPatchIsUsable(entry.Snapshot, expectedPatch)) return null;
                    return ForExpectedPatch(Clone(entry.Snapshot), expectedPatch);
                }
            }

            internal async Task<AramBaseBalanceSnapshot> ReadAsync(string key, string expectedPatch,
                Func<CancellationToken, Task<AramBaseBalanceSnapshot>> fetch, Func<DateTime> now, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                var cached = Read(key, expectedPatch, now());
                if (cached != null) return cached;
                using (await _flights.EnterAsync(key, token).ConfigureAwait(false))
                {
                    token.ThrowIfCancellationRequested();
                    cached = Read(key, expectedPatch, now());
                    if (cached != null) return cached;
                    var snapshot = await fetch(token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (snapshot != null) snapshot = ForExpectedPatch(snapshot, expectedPatch);
                    if (snapshot != null && snapshot.Complete)
                    {
                        var saved = now();
                        lock (_sync)
                        {
                            foreach (var expired in _entries.Where(pair => !Fresh(pair.Value, saved))
                                .Select(pair => pair.Key).ToArray())
                                _entries.Remove(expired);
                            _entries[key] = new CacheEntry { SavedUtc = saved, Snapshot = Clone(snapshot) };
                            while (_entries.Count > MaximumEntries)
                                _entries.Remove(_entries.OrderBy(pair => pair.Value.SavedUtc).First().Key);
                        }
                    }
                    return snapshot;
                }
            }

            internal int Count { get { lock (_sync) return _entries.Count; } }
        }

        private sealed class FieldRule
        {
            public string Key { get; set; }
            public string Label { get; set; }
            public string[] Aliases { get; set; }
        }

        private static readonly FieldRule[] FieldRules =
        {
            new FieldRule { Key = "damage_dealt", Label = "造成伤害", Aliases = new[] { "Damage Dealt", "造成伤害" } },
            new FieldRule { Key = "damage_taken", Label = "承受伤害", Aliases = new[] { "Damage Taken", "Damage Received", "承受伤害", "受到伤害", "承伤" } },
            new FieldRule { Key = "attack_speed", Label = "攻击速度", Aliases = new[] { "Attack Speed", "攻击速度", "攻速" } },
            new FieldRule { Key = "ability_haste", Label = "技能急速", Aliases = new[] { "Ability Haste", "Cooldown Reduction", "技能急速", "技能加速", "冷却缩减" } },
            new FieldRule { Key = "healing", Label = "治疗", Aliases = new[] { "Healing", "Healing Done", "治疗效果", "治疗", "生命恢复" } },
            new FieldRule { Key = "shielding", Label = "护盾", Aliases = new[] { "Shield Amount", "Shielding", "护盾吸收量", "护盾效果", "护盾量", "护盾" } },
            new FieldRule { Key = "tenacity", Label = "韧性", Aliases = new[] { "Tenacity", "韧性" } },
            new FieldRule { Key = "minion_damage", Label = "对小兵伤害", Aliases = new[] { "Damage Dealt to Minions", "Damage to Minions", "Minion Damage", "对小兵伤害", "小兵伤害" } },
            new FieldRule { Key = "resource_regen", Label = "资源回复", Aliases = new[] { "Energy Regen", "Energy Regeneration", "Mana Regen", "Mana Regeneration", "能量回复", "能量恢复", "法力回复", "法力恢复" } }
        };

        private static readonly string[] SectionMarkers =
        {
            "Balance adjustment", "Balance Adjustment", "平衡调整", "平衡性调整"
        };

        private static readonly string[] EndMarkers =
        {
            "Summoner spells", "Summoner Spells", "召唤师技能", "Build", "出装", "Runes", "符文"
        };

        public static async Task EnrichAsync(MayhemChampionResult result, CancellationToken token)
        {
            if (result == null || string.IsNullOrWhiteSpace(result.ChampionSlug)) return;
            token.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(result.MayhemBalanceSummary) && string.IsNullOrWhiteSpace(result.BaseBalanceStatus))
                result.MayhemBalanceSummary = result.BalanceSummary;

            if (!CloudRouteControl.AramBalanceEnabled)
            {
                ApplySnapshot(result, Unavailable("maintenance"));
                return;
            }
            AramBaseBalanceSnapshot snapshot;
            try
            {
                snapshot = await FetchAsync(result.ChampionSlug, result.Patch, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                if (token.IsCancellationRequested) throw;
                snapshot = Unavailable("timeout");
            }
            catch (Exception exception)
            {
                AppLog.Info("Base ARAM balance enrichment skipped: " + exception.Message);
                snapshot = Unavailable(exception.GetType().Name);
            }

            token.ThrowIfCancellationRequested();
            ApplySnapshot(result, snapshot);
        }

        internal static AramBaseBalanceSnapshot ParseForSmokeTest(string html, string expectedPatch)
        {
            return ParsePage(html, expectedPatch);
        }

        private static async Task<AramBaseBalanceSnapshot> FetchAsync(string slug, string expectedPatch, CancellationToken token)
        {
            var key = (slug ?? string.Empty).Trim().ToLowerInvariant();
            token.ThrowIfCancellationRequested();
            if (key.Length == 0) return Unavailable("missing_slug");
            if (!Regex.IsMatch(key, @"^[a-z0-9][a-z0-9-]{0,79}$")) return Unavailable("invalid_slug");
            return await Cache.ReadAsync(key, expectedPatch,
                ct => FetchSourcesAsync(key, expectedPatch, ct), () => DateTime.UtcNow, token).ConfigureAwait(false);
        }

        private static async Task<AramBaseBalanceSnapshot> FetchSourcesAsync(string key, string expectedPatch,
            CancellationToken token, Func<string, string, CancellationToken, Task<AramBaseBalanceSnapshot>> read = null)
        {
            var urls = new[]
            {
                LocalizedBaseUrl + key + "/build",
                GlobalBaseUrl + key + "/build"
            };
            read = read ?? ReadSourceAsync;
            AramBaseBalanceSnapshot lastUnavailable = null;
            AramBaseBalanceSnapshot partial = null;
            AramBaseBalanceSnapshot syncing = null;
            AramBaseBalanceSnapshot unverified = null;

            foreach (var url in urls)
            {
                token.ThrowIfCancellationRequested();
                var parsed = await read(url, expectedPatch, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (parsed == null) parsed = Unavailable("missing_snapshot");
                if (parsed.ErrorClass == "maintenance") return parsed;
                if (parsed.Status == "syncing")
                {
                    if (syncing == null) syncing = parsed;
                    continue;
                }
                if (parsed.Complete)
                {
                    if (parsed.CurrentPatchVerified || string.IsNullOrWhiteSpace(expectedPatch))
                        return parsed;
                    if (unverified == null) unverified = parsed;
                    continue;
                }
                if (parsed.Changes.Count > 0 || !string.IsNullOrWhiteSpace(parsed.Patch))
                    partial = parsed;
                lastUnavailable = parsed;
            }

            return syncing ?? unverified ?? partial ?? lastUnavailable ?? Unavailable("unavailable");
        }

        private static async Task<AramBaseBalanceSnapshot> ReadSourceAsync(string url, string expectedPatch, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var budget = TimeSpan.FromSeconds(2.2);
            if (!CloudRouteControl.PublicSourceAllowed(url, ref budget)) return Unavailable("maintenance");
            using (var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                requestTimeout.CancelAfter(budget);
                try
                {
                    using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                    {
                        request.Headers.Referrer = new Uri("https://op.gg/zh-cn/lol/modes/aram");
                        using (var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, requestTimeout.Token).ConfigureAwait(false))
                        {
                            if (!response.IsSuccessStatusCode)
                            {
                                var error = "http_" + (int)response.StatusCode;
                                AppLog.Info("Base ARAM balance source returned " + error + ": " + url);
                                return Unavailable(error);
                            }

                            var html = await CancelableHttpContentReader.ReadStringAsync(response.Content, requestTimeout.Token).ConfigureAwait(false);
                            requestTimeout.Token.ThrowIfCancellationRequested();
                            var parsed = ParsePage(html, expectedPatch);
                            requestTimeout.Token.ThrowIfCancellationRequested();
                            parsed.SourceUrl = url;
                            if (parsed.Status == "unavailable")
                                AppLog.Info("Base ARAM balance source parse skipped: " + parsed.ErrorClass + "; " + url);
                            return parsed;
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    if (token.IsCancellationRequested) throw;
                    AppLog.Info("Base ARAM balance source timed out: " + url);
                    return Unavailable("timeout");
                }
                catch (Exception exception)
                {
                    token.ThrowIfCancellationRequested();
                    AppLog.Info("Base ARAM balance source request failed: " + url + "; " + exception.GetType().Name);
                    return Unavailable(exception.GetType().Name);
                }
            }
        }

        private static AramBaseBalanceSnapshot ParsePage(string html, string expectedPatch)
        {
            var text = CleanVisibleText(html);
            var pagePatch = ExtractPatch(text);
            var section = ExtractSection(text);
            if (section.Length == 0)
                return Unavailable("balance_section_missing", pagePatch);

            var changes = new List<AramBaseBalanceChange>();
            var recognizedSignedValues = 0;
            var recognizedFields = 0;
            foreach (var rule in FieldRules)
            {
                var aliases = string.Join("|", rule.Aliases.OrderByDescending(value => value.Length).Select(Regex.Escape));
                var matches = Regex.Matches(
                    section,
                    "(?:" + aliases + ")\\s*[:：]?\\s*(?<v>(?:[+-]\\s*)?[0-9]+(?:\\.[0-9]+)?%?(?![0-9.,%])|-(?=\\s|$))",
                    RegexOptions.IgnoreCase);
                if (matches.Count == 0) continue;
                recognizedFields++;
                string raw = null;
                foreach (Match match in matches)
                {
                    var value = Regex.Replace(match.Groups["v"].Value.Trim(), "^([+-])\\s+", "$1");
                    if (value.StartsWith("+", StringComparison.Ordinal) ||
                        (value.StartsWith("-", StringComparison.Ordinal) && value.Length > 1))
                        recognizedSignedValues++;
                    if (raw != null && raw != value)
                        return Unavailable("conflicting_balance_values", pagePatch, changes);
                    raw = value;
                }

                if (raw == "-") continue;
                double numeric;
                if (!TryNumeric(raw, out numeric) || double.IsNaN(numeric) || double.IsInfinity(numeric))
                    return Unavailable("invalid_balance_value", pagePatch, changes);
                if (Direction(rule.Key, raw) == "neutral") continue;

                changes.Add(new AramBaseBalanceChange
                {
                    Key = rule.Key,
                    Label = rule.Label,
                    Value = raw,
                    Direction = Direction(rule.Key, raw)
                });
            }

            // The page contains unrelated unsigned statistics (for example pick/win
            // rates) near the balance card. Only signed values are strong evidence of
            // a balance modifier, so use them as the completeness guard. This keeps
            // unknown +X/-X modifiers fail-closed without turning ordinary page stats
            // into false parser failures.
            var signedTokens = Regex.Matches(section, "(?<![\\d.])[+-]\\s*\\d+(?:\\.\\d+)?%?")
                .Cast<Match>()
                .Select(match => match.Value)
                .ToArray();
            if (signedTokens.Length > recognizedSignedValues)
                return Unavailable("unparsed_balance_values", pagePatch, changes);

            if (recognizedFields == 0)
                return Unavailable("balance_fields_missing", pagePatch);
            // A single neutral row is not evidence that the entire balance card is neutral.
            if (changes.Count == 0 && recognizedFields < 8)
                return Unavailable("neutral_balance_incomplete", pagePatch);

            return ForExpectedPatch(new AramBaseBalanceSnapshot
            {
                Patch = pagePatch,
                DisplayPatch = DisplayPatch(pagePatch),
                Complete = true,
                Changes = changes,
                Summary = changes.Count == 0
                    ? "当前无英雄专属基础平衡修正"
                    : string.Join(" · ", changes.Select(item => item.Label + " " + item.Value))
            }, expectedPatch);
        }

        // The same source evidence can be viewed against different requested patches.
        private static AramBaseBalanceSnapshot ForExpectedPatch(AramBaseBalanceSnapshot snapshot, string expectedPatch)
        {
            if (!snapshot.Complete) return snapshot;
            var displayPatch = snapshot.DisplayPatch;
            if (!string.IsNullOrWhiteSpace(expectedPatch) && !string.IsNullOrWhiteSpace(displayPatch) &&
                !PatchesMatch(displayPatch, expectedPatch))
            {
                return new AramBaseBalanceSnapshot
                {
                    Status = "syncing",
                    Patch = snapshot.Patch,
                    DisplayPatch = displayPatch,
                    SourceUrl = snapshot.SourceUrl,
                    Complete = false,
                    CurrentPatchVerified = false,
                    Changes = new List<AramBaseBalanceChange>(),
                    Summary = "当前版本 " + expectedPatch + "，基础 ARAM 页面仍为 " + displayPatch + "，旧完整数值已隐藏。",
                    ErrorClass = "patch_mismatch"
                };
            }

            snapshot.CurrentPatchVerified = !string.IsNullOrWhiteSpace(expectedPatch) &&
                !string.IsNullOrWhiteSpace(displayPatch) && PatchesMatch(displayPatch, expectedPatch);
            snapshot.Status = !snapshot.CurrentPatchVerified ? "unverified" :
                snapshot.Changes.Count > 0 ? "ok" : "none";
            snapshot.ErrorClass = snapshot.CurrentPatchVerified ? string.Empty : "patch_unverified";
            return snapshot;
        }

        private static void ApplySnapshot(MayhemChampionResult result, AramBaseBalanceSnapshot snapshot)
        {
            snapshot = snapshot ?? Unavailable("missing_snapshot");
            result.BaseBalancePatch = snapshot.DisplayPatch;
            result.BaseBalanceStatus = snapshot.Status;
            result.BaseBalanceErrorClass = snapshot.ErrorClass;
            result.BaseBalanceComplete = snapshot.Complete;

            string baseText;
            switch ((snapshot.Status ?? string.Empty).ToLowerInvariant())
            {
                case "ok":
                    baseText = "基础 ARAM（完整）：" + snapshot.Summary;
                    break;
                case "none":
                    baseText = "基础 ARAM（完整）：当前无英雄专属修正";
                    break;
                case "unverified":
                    baseText = "基础 ARAM（完整，版本未校验）：" + snapshot.Summary;
                    break;
                case "syncing":
                    baseText = "基础 ARAM：" + snapshot.Summary;
                    break;
                default:
                    baseText = "基础 ARAM：完整平衡暂不可用（不等于无修正）";
                    break;
            }

            result.BaseBalanceSummary = baseText;
            var mayhem = string.IsNullOrWhiteSpace(result.MayhemBalanceSummary)
                ? "Mayhem：当前未发现英雄专属修正"
                : "Mayhem：" + result.MayhemBalanceSummary;
            result.BalanceSummary = baseText + "\r\n" + mayhem;

            if (string.IsNullOrWhiteSpace(result.SourceNote))
                result.SourceNote = "基础平衡：OP.GG ARAM";
            else if (result.SourceNote.IndexOf("基础平衡：", StringComparison.OrdinalIgnoreCase) < 0)
                result.SourceNote += "；基础平衡：OP.GG ARAM";
        }

        private static bool CachedPatchIsUsable(AramBaseBalanceSnapshot snapshot, string expectedPatch)
        {
            if (snapshot == null || !snapshot.Complete) return false;
            if (string.IsNullOrWhiteSpace(expectedPatch)) return true;
            if (string.IsNullOrWhiteSpace(snapshot.DisplayPatch)) return false;
            return PatchesMatch(snapshot.DisplayPatch, expectedPatch);
        }

        private static AramBaseBalanceSnapshot Unavailable(
            string errorClass,
            string pagePatch = null,
            List<AramBaseBalanceChange> partial = null)
        {
            return new AramBaseBalanceSnapshot
            {
                Status = "unavailable",
                Patch = pagePatch,
                DisplayPatch = DisplayPatch(pagePatch),
                Complete = false,
                CurrentPatchVerified = false,
                Changes = partial ?? new List<AramBaseBalanceChange>(),
                Summary = string.Empty,
                ErrorClass = errorClass ?? string.Empty
            };
        }

        private static AramBaseBalanceSnapshot Clone(AramBaseBalanceSnapshot source)
        {
            return new AramBaseBalanceSnapshot
            {
                Status = source.Status,
                Patch = source.Patch,
                DisplayPatch = source.DisplayPatch,
                Complete = source.Complete,
                CurrentPatchVerified = source.CurrentPatchVerified,
                Summary = source.Summary,
                ErrorClass = source.ErrorClass,
                SourceUrl = source.SourceUrl,
                Changes = (source.Changes ?? new List<AramBaseBalanceChange>()).Select(item => new AramBaseBalanceChange
                {
                    Key = item.Key,
                    Label = item.Label,
                    Value = item.Value,
                    Direction = item.Direction
                }).ToList()
            };
        }

        private static string CleanVisibleText(string html)
        {
            var text = html ?? string.Empty;
            text = text.Replace("\\u003c", "<")
                .Replace("\\u003e", ">")
                .Replace("\\u0026", "&")
                .Replace("\\/", "/")
                .Replace("\\\"", "\"")
                .Replace("\\n", " ")
                .Replace('–', '-')
                .Replace('—', '-')
                .Replace('−', '-');
            text = Regex.Replace(text, "<(script|style)\\b[^>]*>.*?</\\1>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            text = Regex.Replace(text, "<[^>]+>", " ");
            return Regex.Replace(WebUtility.HtmlDecode(text), "\\s+", " ").Trim();
        }

        private static string ExtractPatch(string text)
        {
            var source = text ?? string.Empty;
            var match = Regex.Match(source, "\\bPatch\\s*:?\\s*(?<v>\\d{1,2}\\.\\d{1,2})\\b", RegexOptions.IgnoreCase);
            if (!match.Success)
                match = Regex.Match(source, "\\bVer(?:sion)?\\s*[:：]?\\s*(?<v>\\d{1,2}\\.\\d{1,2})\\b", RegexOptions.IgnoreCase);
            if (!match.Success)
                match = Regex.Match(source, "\\b(?<v>\\d{1,2}\\.\\d{1,2})\\s*版本\\b", RegexOptions.IgnoreCase);
            if (!match.Success)
                match = Regex.Match(source, "版本(?:号)?\\s*[:：]?\\s*(?<v>\\d{1,2}\\.\\d{1,2})\\b", RegexOptions.IgnoreCase);
            return match.Success ? match.Groups["v"].Value : null;
        }

        private static string ExtractSection(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            var heading = SectionMarkers.Select(marker => new
                {
                    Index = text.IndexOf(marker, StringComparison.OrdinalIgnoreCase), Length = marker.Length
                })
                .Where(item => item.Index >= 0).OrderBy(item => item.Index).ThenByDescending(item => item.Length)
                .FirstOrDefault();
            if (heading == null) return string.Empty;
            var start = heading.Index;
            var length = Math.Min(2200, text.Length - start);
            var section = text.Substring(start, length);
            var ends = EndMarkers
                .Select(marker => section.IndexOf(marker, heading.Length, StringComparison.OrdinalIgnoreCase))
                .Where(index => index > 0)
                .ToArray();
            return ends.Length == 0 ? section : section.Substring(0, ends.Min());
        }

        private static string Direction(string key, string raw)
        {
            double numeric;
            if (!TryNumeric(raw, out numeric)) return "neutral";

            var signed = raw.StartsWith("+", StringComparison.Ordinal) || raw.StartsWith("-", StringComparison.Ordinal);
            var delta = signed ? numeric : (raw.EndsWith("%", StringComparison.Ordinal) ? numeric - 100D : numeric);
            if (Math.Abs(delta) < 0.0001) return "neutral";

            if (string.Equals(key, "damage_taken", StringComparison.OrdinalIgnoreCase))
                return delta > 0 ? "debuff" : "buff";
            return delta > 0 ? "buff" : "debuff";
        }

        private static bool TryNumeric(string raw, out double value)
        {
            value = 0D;
            var match = Regex.Match(raw ?? string.Empty, "[+-]?\\s*\\d+(?:\\.\\d+)?");
            if (!match.Success) return false;
            var normalized = Regex.Replace(match.Value, "\\s+", string.Empty);
            return double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static string DisplayPatch(string patch)
        {
            if (string.IsNullOrWhiteSpace(patch)) return null;
            var parts = patch.Split('.');
            int major;
            int minor;
            if (parts.Length < 2 || !int.TryParse(parts[0], out major) || !int.TryParse(parts[1], out minor)) return patch;
            if (major >= 10 && major <= 19) major += 10;
            return major.ToString(CultureInfo.InvariantCulture) + "." + minor.ToString(CultureInfo.InvariantCulture);
        }

        private static bool PatchesMatch(string first, string second)
        {
            Version a;
            Version b;
            return Version.TryParse(DisplayPatch(first), out a) && Version.TryParse(DisplayPatch(second), out b) && a.Equals(b);
        }

        private static async Task<AramBaseBalanceSnapshot> ReadFixtureAsync(Task<AramBaseBalanceSnapshot> task) =>
            Clone(await task.ConfigureAwait(false));

        internal static async Task ValidateCacheForSmokeTestAsync()
        {
            const string html = "Patch 16.23 Balance adjustment Damage Dealt +5% Damage Taken - Summoner spells";
            var cache = new BalanceCache();
            var now = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);
            var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<AramBaseBalanceSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
            var calls = 0;
            Func<CancellationToken, Task<AramBaseBalanceSnapshot>> fetch = token =>
            {
                Interlocked.Increment(ref calls);
                entered.TrySetResult(true);
                return ReadFixtureAsync(release.Task);
            };
            using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
            using (var canceled = new CancellationTokenSource())
            {
                var first = cache.ReadAsync("fixture", null, fetch, () => now, deadline.Token);
                try
                {
                    await entered.Task.ConfigureAwait(false);
                    var peer = cache.ReadAsync("fixture", "26.23", fetch, () => now, deadline.Token);
                    var abandoned = cache.ReadAsync("fixture", "26.23", fetch, () => now, canceled.Token);
                    canceled.Cancel();
                    var observed = false;
                    try { await abandoned.ConfigureAwait(false); }
                    catch (OperationCanceledException) { observed = true; }
                    release.TrySetResult(ParsePage(html, null));
                    var results = await Task.WhenAll(first, peer).ConfigureAwait(false);
                    if (!observed || calls != 1 || results[0].CurrentPatchVerified ||
                        !results[1].CurrentPatchVerified || results[1].Status != "ok" ||
                        ReferenceEquals(results[0], results[1]))
                        throw new InvalidOperationException("Balance cache lost waiter or expected-patch isolation.");
                    results[0].Changes.Clear();
                    results[1].Changes[0].Value = "changed";
                    var unknown = await cache.ReadAsync("fixture", null, fetch, () => now, deadline.Token).ConfigureAwait(false);
                    if (unknown.CurrentPatchVerified || unknown.Status != "unverified" ||
                        unknown.Changes.Count != 1 || unknown.Changes[0].Value != "+5%" || calls != 1)
                        throw new InvalidOperationException("Caller-specific balance evidence leaked into cache.");
                    var mismatch = await cache.ReadAsync("fixture", "26.24",
                        ct => Task.FromResult(ParsePage(html, "26.24")), () => now, deadline.Token).ConfigureAwait(false);
                    if (mismatch.Complete || mismatch.CurrentPatchVerified || mismatch.Changes.Count != 0)
                        throw new InvalidOperationException("Old balance cache became verified for another patch.");
                    var refreshed = await cache.ReadAsync("fixture", "26.23", fetch,
                        () => now.AddMinutes(10), deadline.Token).ConfigureAwait(false);
                    if (!refreshed.Complete || !refreshed.CurrentPatchVerified || calls != 2)
                        throw new InvalidOperationException("Expired balance cache did not refresh.");
                    for (var i = 0; i < 257; i++)
                        await cache.ReadAsync("alias-" + i, null, fetch, () => now.AddMinutes(11).AddSeconds(i),
                            deadline.Token).ConfigureAwait(false);
                    if (cache.Count != 256) throw new InvalidOperationException("Balance cache exceeded its capacity.");
                }
                finally { release.TrySetResult(ParsePage(html, null)); }
            }
        }

        internal static async Task ValidateSourceSelectionForSmokeTestAsync()
        {
            const string current = "Patch 16.23 Balance adjustment Damage Taken -10% Summoner spells";
            const string old = "Patch 16.22 Balance adjustment Damage Taken +10% Summoner spells";
            var calls = 0;
            using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
            {
                var result = await FetchSourcesAsync("fixture", "26.23", deadline.Token, (url, patch, ct) =>
                {
                    calls++;
                    var parsed = ParsePage(calls == 1 ? old : current, patch);
                    parsed.SourceUrl = url;
                    return Task.FromResult(parsed);
                }).ConfigureAwait(false);
                if (calls != 2 || !result.CurrentPatchVerified || result.Status != "ok" ||
                    result.Changes[0].Value != "-10%" || result.SourceUrl != GlobalBaseUrl + "fixture/build")
                    throw new InvalidOperationException("Current alternate locale did not displace outdated balance data.");

                calls = 0;
                result = await FetchSourcesAsync("fixture", "26.23", deadline.Token, (url, patch, ct) =>
                {
                    calls++;
                    return Task.FromResult(calls == 1 ? ParsePage(current, patch) : Unavailable("timeout"));
                }).ConfigureAwait(false);
                if (calls != 1 || !result.CurrentPatchVerified)
                    throw new InvalidOperationException("Verified primary balance triggered redundant alternate read.");

                calls = 0;
                result = await FetchSourcesAsync("fixture", "26.23", deadline.Token, (url, patch, ct) =>
                {
                    calls++;
                    return Task.FromResult(calls == 1 ? ParsePage(old, patch) :
                        ParsePage(current.Replace("Patch 16.23 ", string.Empty), patch));
                }).ConfigureAwait(false);
                if (calls != 2 || result.Status != "syncing" || result.Complete || result.Changes.Count != 0)
                    throw new InvalidOperationException("Unversioned alternate hid a known patch mismatch.");

                calls = 0;
                result = await FetchSourcesAsync("fixture", "26.23", deadline.Token, (url, patch, ct) =>
                {
                    calls++;
                    return Task.FromResult(calls == 1 ?
                        ParsePage("Patch 16.23 Balance adjustment Damage Taken -10% Unknown -15% Summoner spells", patch) :
                        Unavailable("timeout"));
                }).ConfigureAwait(false);
                if (calls != 2 || result.Complete || result.ErrorClass != "unparsed_balance_values" ||
                    result.Changes.Count != 1)
                    throw new InvalidOperationException("Alternate network failure overwrote actual parser evidence.");
            }
            using (var canceled = new CancellationTokenSource())
            {
                calls = 0;
                var observed = false;
                try
                {
                    await FetchSourcesAsync("fixture", "26.23", canceled.Token, (url, patch, ct) =>
                    {
                        calls++;
                        canceled.Cancel();
                        return Task.FromResult(ParsePage(current, patch));
                    }).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { observed = true; }
                if (!observed || calls != 1)
                    throw new InvalidOperationException("Canceled source read published late balance evidence.");
            }
        }

        private static HttpClient CreateClient()
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                AllowAutoRedirect = true
            };
            var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/151.0 Safari/537.36 FACM/3.1");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9,en-US;q=0.8,en;q=0.7");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
            return client;
        }
    }
}