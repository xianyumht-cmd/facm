using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using FACM.League;
using FACM.Services;

namespace FACM.Mayhem
{
    internal static class MayhemBuildDetailsService
    {
        private const int MaximumCoreBuilds = 2;

        public static async Task EnrichAsync(MayhemChampionResult result, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (result == null) return;
            if (HasDetailedBuild(result))
            {
                EnsureFallbackSkillPriority(result);
                return;
            }

            if (!string.IsNullOrWhiteSpace(result.SourceUrl))
            {
                try
                {
                    var response = await LeaguePublicDataTransport.GetAsync(
                        result.SourceUrl,
                        TimeSpan.FromSeconds(1.8),
                        token,
                        true).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (response != null)
                    {
                        ApplyHtml(result, response.ReadUtf8());
                        result.BuildSourceRoute = response.Route;
                        result.BuildSourceStale = response.IsStale;
                        result.BuildSourceStatus = HasDetailedBuild(result) ? "ok" : "empty";
                    }
                }
                catch (OperationCanceledException)
                {
                    if (token.IsCancellationRequested) throw;
                    result.BuildSourceStatus = "timeout";
                }
                catch (Exception exception)
                {
                    AppLog.Info("Mayhem compact build enrichment skipped: " + exception.GetType().Name);
                    result.BuildSourceStatus = "unavailable";
                }
            }

            token.ThrowIfCancellationRequested();
            ProjectLegacyBuild(result);
            EnsureFallbackSkillPriority(result);
        }

        internal static bool HasUsableCoreBuild(MayhemChampionResult result)
        {
            return result != null && (result.CoreBuilds.Any(IsCompleteCore) ||
                result.CoreItems.Count(name => !string.IsNullOrWhiteSpace(name)) >= 3);
        }

        private static bool IsCompleteCore(MayhemBuildPath path)
        {
            return path != null && path.Items != null &&
                path.Items.Count(item => item != null && !string.IsNullOrWhiteSpace(item.Name)) >= 3;
        }

        internal static bool NeedsAramMayhemFallback(MayhemChampionResult result)
        {
            return result != null && (!HasUsableCoreBuild(result) || result.StarterItems.Count == 0 ||
                result.BootItems.Count == 0 || string.IsNullOrWhiteSpace(result.SkillOrder));
        }

        // Use the existing champion-detail transport as a text-first fallback when OP.GG is blocked.
        // Do not mix an older champion detail with the selected current-patch ranking.
        internal static int ApplyAramMayhemFallback(MayhemChampionResult result, string html)
        {
            if (result == null || string.IsNullOrWhiteSpace(html) ||
                !MayhemRankedAugmentService.IsCompatibleFallbackPatch(result, html)) return 0;

            var normalized = NormalizeEscapedHtml(html);
            var filled = 0;
            if (!HasUsableCoreBuild(result))
            {
                var core = ExtractLinkedItems(ExtractPublicSection(normalized, "Core Builds",
                    "Other completed items", 16000), 3);
                if (core.Count >= 3)
                {
                    result.CoreBuilds = new List<MayhemBuildPath> { new MayhemBuildPath { Rank = 1, Items = core } };
                    result.CoreItems = core.Select(item => item.Name).ToList();
                    result.CoreItemIconUrls = core.Select(item => item.IconUrl).ToList();
                    filled++;
                }
            }
            if (result.StarterItems.Count == 0)
            {
                var starting = ExtractLinkedItems(ExtractPublicSection(normalized, "Starting Items",
                    "Boots", 10000), 3);
                if (starting.Count > 0) { result.StarterItems = starting; filled++; }
            }
            if (result.BootItems.Count == 0)
            {
                var boots = ExtractLinkedItems(ExtractPublicSection(normalized, "Boots",
                    "Core Builds", 7000), 1);
                if (boots.Count > 0) { result.BootItems = boots; filled++; }
            }
            if (string.IsNullOrWhiteSpace(result.SkillOrder))
            {
                var priority = ExtractPublicSection(normalized, "Skill Priority",
                    "Starting Items", 4500);
                var text = Regex.Replace(Regex.Replace(priority, "<[^>]+>", " "), @"\s+", " ");
                var sequence = Regex.Match(text,
                    @"\b(?<a>[QWE])\s*>\s*(?<b>[QWE])\s*>\s*(?<c>[QWE])\b",
                    RegexOptions.IgnoreCase);
                if (sequence.Success)
                {
                    result.SkillOrder = sequence.Groups["a"].Value.ToUpperInvariant() + " > " +
                        sequence.Groups["b"].Value.ToUpperInvariant() + " > " +
                        sequence.Groups["c"].Value.ToUpperInvariant();
                    filled++;
                }
            }
            EnsureFallbackSkillPriority(result);
            return filled;
        }

        private static string ExtractPublicSection(string html, string startMarker,
            string endMarker, int limit)
        {
            var start = html.IndexOf(startMarker, StringComparison.OrdinalIgnoreCase);
            if (start < 0) return string.Empty;
            var end = html.IndexOf(endMarker, start + startMarker.Length,
                StringComparison.OrdinalIgnoreCase);
            if (end < start) end = Math.Min(html.Length, start + limit);
            return html.Substring(start, Math.Min(end - start, limit));
        }

        private static List<MayhemBuildItem> ExtractLinkedItems(string html, int limit)
        {
            var output = new List<MayhemBuildItem>();
            foreach (Match match in Regex.Matches(html ?? string.Empty,
                @"<a\b[^>]*href\s*=\s*[""'][^""']*/items/[^""']+[""'][^>]*>(?<body>.*?)</a>",
                RegexOptions.IgnoreCase | RegexOptions.Singleline))
            {
                var body = match.Groups["body"].Value;
                var name = CleanValue(Regex.Replace(body, "<[^>]+>", " "));
                if (string.IsNullOrWhiteSpace(name))
                {
                    var icon = Regex.Match(body, @"\balt\s*=\s*[""'](?<n>[^""']+)[""']",
                        RegexOptions.IgnoreCase);
                    if (icon.Success) name = CleanValue(icon.Groups["n"].Value);
                }
                if (string.IsNullOrWhiteSpace(name) || output.Any(item =>
                    string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase))) continue;
                output.Add(new MayhemBuildItem { Name = name });
                if (output.Count >= limit) break;
            }
            return output;
        }

        internal static void ApplyHtmlForSmokeTest(MayhemChampionResult result, string html)
        {
            if (result == null) return;
            ApplyHtml(result, html);
            ProjectLegacyBuild(result);
            EnsureFallbackSkillPriority(result);
        }

        private static void ApplyHtml(MayhemChampionResult result, string html)
        {
            if (result == null || string.IsNullOrWhiteSpace(html)) return;
            var normalized = NormalizeEscapedHtml(html);

            var core = ExtractItemRows(normalized, "core_items", 3, 5).ToList();
            var starterRows = ExtractItemRows(normalized, "starter_items", 2, 3);
            var bootRows = ExtractItemRows(normalized, "boots", 2, 1);
            var summoner = ExtractSummonerSpells(normalized);
            var skills = ExtractSkillPriority(normalized);

            var completeCore = core.Where(IsCompleteCore).Take(MaximumCoreBuilds).ToList();
            var existingComplete = result.CoreBuilds.Count(IsCompleteCore);
            var replaceCore = completeCore.Count > 0 && completeCore.Count >= existingComplete;
            if (replaceCore) result.CoreBuilds = completeCore;
            else if (!HasUsableCoreBuild(result) && result.CoreBuilds.Count == 0 && core.Count > 0)
                result.CoreBuilds = core.Take(MaximumCoreBuilds).ToList();
            if (starterRows.Count > 0 && starterRows[0].Items.Count >= result.StarterItems.Count)
                result.StarterItems = starterRows[0].Items.Take(3).ToList();
            if (bootRows.Count > 0) result.BootItems = bootRows[0].Items.Take(1).ToList();
            if (summoner.Count > 0 && summoner.Count >= result.SummonerSpells.Count)
                result.SummonerSpells = summoner.Take(2).ToList();
            if (skills.Count > 0 && skills.Count >= result.SkillPriority.Count)
                result.SkillPriority = skills.Take(3).ToList();

            if (result.CoreBuilds.Count > 0 && (replaceCore || !HasUsableCoreBuild(result)))
            {
                var first = result.CoreBuilds[0].Items.Take(5).ToList();
                result.CoreItems = first.Select(item => item.Name).Where(value => !string.IsNullOrWhiteSpace(value)).ToList();
                result.CoreItemIconUrls = first.Select(item => item.IconUrl).ToList();
            }
        }

        private static List<MayhemBuildPath> ExtractItemRows(string html, string prefix, int limit, int maxItems)
        {
            var output = new List<MayhemBuildPath>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(html)) return output;

            for (var index = 0; index < limit; index++)
            {
                var marker = prefix + "_" + index;
                var start = html.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (start < 0) continue;
                var nextMarker = prefix + "_" + (index + 1);
                var next = html.IndexOf(nextMarker, start + marker.Length, StringComparison.OrdinalIgnoreCase);
                // A final row must not consume equipment from the next section.
                foreach (var boundary in new[] { "core_items_", "starter_items_", "boots_", "SummonerSpells Table", "SkillOrder Table" })
                {
                    if (boundary == prefix + "_") continue;
                    var at = html.IndexOf(boundary, start + marker.Length, StringComparison.OrdinalIgnoreCase);
                    if (at > start && (next < 0 || at < next)) next = at;
                }
                var length = next > start ? next - start : Math.Min(9000, html.Length - start);
                if (length <= 0) continue;
                var segment = html.Substring(start, Math.Min(length, 9000));
                var items = ExtractJsonItems(segment, maxItems);
                if (items.Count == 0) items = ExtractHtmlItems(segment, maxItems, true);
                if (items.Count == 0) continue;

                var signature = string.Join("|", items.Select(item => FirstNonEmpty(item.Id, item.Name, item.IconUrl)));
                if (signature.Length == 0 || !seen.Add(signature)) continue;
                output.Add(new MayhemBuildPath { Rank = index + 1, Items = items });
            }
            return output;
        }

        private static List<MayhemBuildItem> ExtractJsonItems(string segment, int maxItems)
        {
            var output = new List<MayhemBuildItem>();
            foreach (Match match in Regex.Matches(
                segment ?? string.Empty,
                "\"metaId\"\\s*:\\s*(?<id>\\d+).*?\"src\"\\s*:\\s*\"(?<src>[^\"]+)\".*?\"alt\"\\s*:\\s*\"(?<name>[^\"]+)\"",
                RegexOptions.IgnoreCase | RegexOptions.Singleline))
            {
                var item = BuildItem(match.Groups["id"].Value, match.Groups["name"].Value, match.Groups["src"].Value);
                if (!IsUsefulItem(item, true) || ContainsItem(output, item)) continue;
                output.Add(item);
                if (output.Count >= maxItems) break;
            }
            return output;
        }

        private static List<MayhemBuildItem> ExtractHtmlItems(string segment, int maxItems, bool requireItemUrl)
        {
            var output = new List<MayhemBuildItem>();
            foreach (Match tag in Regex.Matches(segment ?? string.Empty, @"<img\b[^>]*>",
                RegexOptions.IgnoreCase | RegexOptions.Singleline))
            {
                var src = Regex.Match(tag.Value, @"(?:^|\s)src\s*=\s*[""'](?<v>[^""']+)[""']", RegexOptions.IgnoreCase);
                var alt = Regex.Match(tag.Value, @"(?:^|\s)alt\s*=\s*[""'](?<v>[^""']+)[""']", RegexOptions.IgnoreCase);
                if (!src.Success || !alt.Success) continue;
                var item = BuildItem(null, alt.Groups["v"].Value, src.Groups["v"].Value);
                if (!IsUsefulItem(item, requireItemUrl) || ContainsItem(output, item)) continue;
                output.Add(item);
                if (output.Count >= maxItems) break;
            }
            return output;
        }

        private static List<MayhemBuildItem> ExtractSummonerSpells(string html)
        {
            var output = new List<MayhemBuildItem>();
            var segment = SegmentAfter(html, new[] { "SummonerSpells Table", "Summoner Spells", "召唤师技能" }, 7000);
            if (string.IsNullOrWhiteSpace(segment)) return output;

            foreach (var item in ExtractHtmlItems(segment, 12, false))
            {
                if (item.IconUrl.IndexOf("/spell/Summoner", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (ContainsItem(output, item)) continue;
                output.Add(item);
                if (output.Count >= 2) break;
            }

            if (output.Count < 2)
            {
                foreach (Match match in Regex.Matches(
                    segment,
                    "\"src\"\\s*:\\s*\"(?<src>[^\"]*/spell/Summoner[^\"]+)\".*?\"alt\"\\s*:\\s*\"(?<name>[^\"]+)\"",
                    RegexOptions.IgnoreCase | RegexOptions.Singleline))
                {
                    var item = BuildItem(null, match.Groups["name"].Value, match.Groups["src"].Value);
                    if (!IsUsefulItem(item, false) || ContainsItem(output, item)) continue;
                    output.Add(item);
                    if (output.Count >= 2) break;
                }
            }
            return output;
        }

        private static List<MayhemSkillPriority> ExtractSkillPriority(string html)
        {
            var output = new List<MayhemSkillPriority>();
            var segment = SegmentAfter(html, new[] { "SkillOrder Table", "Skill Order", "技能加点" }, 19000);
            if (string.IsNullOrWhiteSpace(segment)) return output;

            AddSkillMatches(output, segment,
                "<img\\b[^>]*alt\\s*=\\s*[\\\"'](?<name>[^\\\"']+)[\\\"'][^>]*src\\s*=\\s*[\\\"'](?<src>[^\\\"']*/spell/[^\\\"']+)[\\\"'][^>]*>.*?<strong[^>]*>\\s*(?<key>[QWER])\\s*</strong>");
            if (output.Count < 3)
            {
                AddSkillMatches(output, segment,
                    "<img\\b[^>]*src\\s*=\\s*[\\\"'](?<src>[^\\\"']*/spell/[^\\\"']+)[\\\"'][^>]*alt\\s*=\\s*[\\\"'](?<name>[^\\\"']+)[\\\"'][^>]*>.*?<strong[^>]*>\\s*(?<key>[QWER])\\s*</strong>");
            }
            if (output.Count < 3) AddSerializedSkillRows(output, segment);
            if (output.Count < 3)
            {
                AddSkillMatches(output, segment,
                    "\"src\"\\s*:\\s*\"(?<src>[^\"]*/spell/[^\"]+)\".*?\"alt\"\\s*:\\s*\"(?<name>[^\"]+)\".*?\"children\"\\s*:\\s*\"(?<key>[QWER])\"");
            }
            return output.Take(3).ToList();
        }

        private static void AddSerializedSkillRows(List<MayhemSkillPriority> output, string segment)
        {
            for (var index = 0; index < 3 && output.Count < 3; index++)
            {
                var marker = "skill_" + index;
                var start = segment.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (start < 0) continue;
                var nextMarker = "skill_" + (index + 1);
                var next = segment.IndexOf(nextMarker, start + marker.Length, StringComparison.OrdinalIgnoreCase);
                var length = next > start ? next - start : Math.Min(2800, segment.Length - start);
                if (length <= 0) continue;
                var part = segment.Substring(start, Math.Min(length, 2800));
                var keyMatch = Regex.Match(part, "\"extraData\"\\s*:\\s*\"(?<key>[QWER])\"", RegexOptions.IgnoreCase);
                var iconMatch = Regex.Match(
                    part,
                    "\"src\"\\s*:\\s*\"(?<src>[^\"]*/spell/[^\"]+)\".*?\"alt\"\\s*:\\s*\"(?<name>[^\"]+)\"",
                    RegexOptions.IgnoreCase | RegexOptions.Singleline);
                if (!keyMatch.Success || !iconMatch.Success) continue;
                AddSkill(output, keyMatch.Groups["key"].Value, iconMatch.Groups["name"].Value, iconMatch.Groups["src"].Value);
            }
        }

        private static void AddSkillMatches(List<MayhemSkillPriority> output, string segment, string pattern)
        {
            foreach (Match match in Regex.Matches(segment ?? string.Empty, pattern, RegexOptions.IgnoreCase | RegexOptions.Singleline))
            {
                AddSkill(output, match.Groups["key"].Value, match.Groups["name"].Value, match.Groups["src"].Value);
                if (output.Count >= 3) return;
            }
        }

        private static void AddSkill(List<MayhemSkillPriority> output, string keyValue, string name, string src)
        {
            var key = (keyValue ?? string.Empty).Trim().ToUpperInvariant();
            if (key == "R" || (key != "Q" && key != "W" && key != "E")) return;
            if (output.Any(item => string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase))) return;
            output.Add(new MayhemSkillPriority
            {
                Key = key,
                Name = CleanValue(name),
                IconUrl = CleanUrl(src)
            });
        }

        private static string SegmentAfter(string html, string[] markers, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(html)) return null;
            var start = -1;
            foreach (var marker in markers)
            {
                var index = html.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (index >= 0 && (start < 0 || index < start)) start = index;
            }
            if (start < 0) return null;
            return html.Substring(start, Math.Min(maxLength, html.Length - start));
        }

        private static MayhemBuildItem BuildItem(string id, string name, string url)
        {
            return new MayhemBuildItem
            {
                Id = CleanValue(id),
                Name = CleanValue(name),
                IconUrl = CleanUrl(url)
            };
        }

        private static bool IsUsefulItem(MayhemBuildItem item, bool requireItemUrl)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.IconUrl)) return false;
            if (requireItemUrl && item.IconUrl.IndexOf("item", StringComparison.OrdinalIgnoreCase) < 0) return false;
            var lower = item.Name.ToLowerInvariant();
            return !lower.Contains("logo") && !lower.Contains("advert") && !lower.Contains("op.gg");
        }

        private static bool ContainsItem(IEnumerable<MayhemBuildItem> values, MayhemBuildItem item)
        {
            return values.Any(value =>
                (!string.IsNullOrWhiteSpace(item.Id) && string.Equals(value.Id, item.Id, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(item.IconUrl) && string.Equals(value.IconUrl, item.IconUrl, StringComparison.OrdinalIgnoreCase)));
        }

        private static void ProjectLegacyBuild(MayhemChampionResult result)
        {
            if (result == null || result.CoreItems.Count == 0 || result.CoreBuilds.Any(IsCompleteCore)) return;
            if (result.CoreBuilds.Count > 0 && result.CoreItems.Count(name => !string.IsNullOrWhiteSpace(name)) < 3) return;
            var items = new List<MayhemBuildItem>();
            for (var i = 0; i < result.CoreItems.Count && i < 5; i++)
            {
                items.Add(new MayhemBuildItem
                {
                    Name = result.CoreItems[i],
                    IconUrl = i < result.CoreItemIconUrls.Count ? result.CoreItemIconUrls[i] : null
                });
            }
            if (items.Count > 0)
                result.CoreBuilds = new List<MayhemBuildPath> { new MayhemBuildPath { Rank = 1, Items = items } };
        }

        private static void EnsureFallbackSkillPriority(MayhemChampionResult result)
        {
            if (result == null || result.SkillPriority.Count >= 3 || string.IsNullOrWhiteSpace(result.SkillOrder)) return;
            var seen = new HashSet<string>(result.SkillPriority.Where(item => item != null)
                .Select(item => item.Key), StringComparer.OrdinalIgnoreCase);
            foreach (Match match in Regex.Matches(result.SkillOrder.ToUpperInvariant(), "[QWER]"))
            {
                var key = match.Value;
                if (key == "R" || !seen.Add(key)) continue;
                string icon;
                result.SkillIconUrls.TryGetValue(key, out icon);
                result.SkillPriority.Add(new MayhemSkillPriority { Key = key, Name = key, IconUrl = icon });
                if (result.SkillPriority.Count >= 3) break;
            }
        }

        internal static bool HasDetailedBuild(MayhemChampionResult result)
        {
            return HasUsableCoreBuild(result) && result.CoreBuilds.Any(IsCompleteCore) &&
                result.StarterItems.Count > 0 && result.BootItems.Count > 0 &&
                result.SummonerSpells.Count >= 2 && result.SkillPriority.Where(item => item != null &&
                    (item.Key == "Q" || item.Key == "W" || item.Key == "E")).Select(item => item.Key).Distinct().Count() == 3;
        }

        private static string CleanValue(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : WebUtility.HtmlDecode(value).Trim();
        }

        private static string CleanUrl(string value)
        {
            var clean = CleanValue(value);
            if (string.IsNullOrWhiteSpace(clean)) return null;
            clean = clean.Replace("\\/", "/");
            var imageIndex = clean.IndexOf("?image=", StringComparison.OrdinalIgnoreCase);
            return imageIndex > 0 ? clean.Substring(0, imageIndex) : clean;
        }

        private static string FirstNonEmpty(params string[] values)
        {
            return values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? string.Empty;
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
    }
}
