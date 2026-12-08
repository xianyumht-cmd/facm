using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Mayhem;
using FACM.Presentation.Glass;
using FACM.Services;

namespace FACM.League
{
    internal static class LeagueRuntimeCompanionBenchRanking
    {
        internal sealed class Result
        {
            internal readonly string Source, Patch;
            internal readonly IReadOnlyDictionary<int, string> Labels;
            internal Result(string source, string patch, Dictionary<int, string> labels)
            {
                Source = source; Patch = patch;
                Labels = new ReadOnlyDictionary<int, string>(labels);
            }
        }

        internal static string Mode(LeagueBenchQuickPickState state, LeagueRuntimeCompanionGuideKind kind)
        {
            if (state == null || !state.SessionAvailable || !state.BenchEnabled) return null;
            if (kind == LeagueRuntimeCompanionGuideKind.Mayhem) return "mayhem";
            if (kind == LeagueRuntimeCompanionGuideKind.AramBalance) return "aram";
            if ((state.QueueId != 420 && state.QueueId != 440) ||
                !string.Equals(state.GameMode, "CLASSIC", StringComparison.OrdinalIgnoreCase)) return null;
            var locals = state.Players.Where(p => p != null && p.IsLocalPlayer && p.Side == "ally").ToArray();
            var role = locals.Length == 1 ? CompactRiftRoleService.Normalize(locals[0].Position) : null;
            return role == null ? null : "rift:" + role;
        }

        internal static async Task<Result> ReadAsync(ILeagueClientApi client, string mode,
            IEnumerable<int> visibleIds, CancellationToken token)
        {
            var names = client.TryGetBytesAsync("/lol-game-data/assets/v1/champion-summary.json", token);
            var ranks = ReadRankingAsync(mode, token);
            await Task.WhenAll(names, ranks).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var ranking = ranks.Result;
            var projected = Project(mode, ranking, names.Result);
            if (mode != "mayhem" || !MayhemRankingSourceService.IsComplete(ranking)) return projected;

            var labels = projected == null ? new Dictionary<int, string>() :
                projected.Labels.ToDictionary(pair => pair.Key, pair => pair.Value);
            var missing = (visibleIds ?? Enumerable.Empty<int>()).Where(id => id > 0 && !labels.ContainsKey(id))
                .Distinct().Take(10).ToArray();
            if (missing.Length == 0) return projected;

            // The original guide's detail source covers heroes outside a partial roster.
            // Bounded fan-out, local identity lookup, same patch, no full guide enrichment.
            using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
            using (var gate = new SemaphoreSlim(4, 4))
            {
                budget.CancelAfter(TimeSpan.FromSeconds(6));
                var tasks = missing.Select(async id =>
                {
                    try
                    {
                        await gate.WaitAsync(budget.Token).ConfigureAwait(false);
                        try
                        {
                            var guide = new MayhemAutomaticGuideService(client);
                            var query = await guide.ResolveChampionQueryAsync(id, budget.Token).ConfigureAwait(false);
                            var detail = await OpggMayhemService.QueryChampionTierAsync(query, ranking, budget.Token).ConfigureAwait(false);
                            return new KeyValuePair<int, string>(id, detail == null ? null :
                                Label(new MayhemTopChampion { Rank = detail.Rank.GetValueOrDefault(), Tier = detail.Tier }, mode));
                        }
                        finally { gate.Release(); }
                    }
                    catch (OperationCanceledException) { return new KeyValuePair<int, string>(id, null); }
                    catch (Exception error)
                    {
                        AppLog.Info("Runtime Companion champion tier unavailable: " + error.GetType().Name);
                        return new KeyValuePair<int, string>(id, null);
                    }
                }).ToArray();
                var details = await Task.WhenAll(tasks).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                foreach (var detail in details)
                    if (detail.Value != null) labels[detail.Key] = detail.Value;
                var usedDetail = details.Any(x => x.Value != null);
                return labels.Count == 0 ? null : new Result(usedDetail ? ranking.Source + " / ARAMMayhem" : ranking.Source,
                    ranking.Patch, labels);
            }
        }

        private static async Task<MayhemRankingSnapshot> ReadRankingAsync(string mode, CancellationToken token)
        {
            if (mode == "aram")
                return await CompactOrdinaryAramRankingService.QueryAsync(CompactTraceLog.NewId(), token).ConfigureAwait(false);
            if (mode != null && mode.StartsWith("rift:", StringComparison.Ordinal))
                return await CompactRiftRankingService.QueryAsync(mode.Substring(5), CompactTraceLog.NewId(), token).ConfigureAwait(false);
            if (mode != "mayhem") return null;
            return await OpggMayhemService.QueryChampionRankingAsync(token).ConfigureAwait(false);
        }

        private static string Key(string value)
        {
            return ChampionAliases.Normalize(ChampionAliases.TryResolve(value, out var slug) ? slug : value);
        }

        private static void Add(Dictionary<string, MayhemTopChampion> index, string value, MayhemTopChampion row)
        {
            var key = Key(value);
            if (key.Length == 0) return;
            if (index.TryGetValue(key, out var previous))
            {
                if (!ReferenceEquals(previous, row)) index[key] = null;
            }
            else index.Add(key, row);
        }

        internal static string Label(MayhemTopChampion row, string mode)
        {
            if (row == null || row.Rank < 1 || row.Rank > 200) return null;
            var tier = (row.Tier ?? string.Empty).Trim().ToUpperInvariant();
            switch (tier)
            {
                case "S+": case "S": case "A+": case "A": case "B+": case "B":
                case "C+": case "C": case "D": case "E": case "F":
                case "T0": case "T1": case "T2": case "T3": case "T4": case "T5":
                    return tier;
                default: return mode == "mayhem" ? OpggMayhemService.InferTier(row.Rank) : null;
            }
        }

        internal static Result Project(string mode, MayhemRankingSnapshot ranking, byte[] summary)
        {
            if (string.IsNullOrEmpty(mode) || !MayhemRankingSourceService.IsComplete(ranking) ||
                !(string.Equals(ranking.ModeKey, mode, StringComparison.Ordinal) ||
                  (mode == "mayhem" && string.IsNullOrEmpty(ranking.ModeKey))) ||
                summary == null || summary.Length == 0 || summary.Length > 3 * 1024 * 1024) return null;
            var index = new Dictionary<string, MayhemTopChampion>(StringComparer.Ordinal);
            var rows = MayhemRankingSourceService.IsExpandedValid(ranking) ? ranking.AllChampions : ranking.TopTen;
            foreach (var row in rows)
            {
                Add(index, row.Name, row);
                Add(index, row.Slug, row);
            }
            var labels = new Dictionary<int, string>();
            var seen = new HashSet<int>();
            try
            {
                var catalog = new JavaScriptSerializer { MaxJsonLength = 3 * 1024 * 1024, RecursionLimit = 24 }
                    .DeserializeObject(new UTF8Encoding(false, true).GetString(summary)) as object[];
                if (catalog == null || catalog.Length > 512) return null;
                foreach (var item in catalog)
                {
                    var member = item as IDictionary<string, object>;
                    if (member == null || !member.TryGetValue("id", out var rawId) ||
                        !(rawId is int id) || id <= 0) continue;
                    if (!seen.Add(id)) { labels.Remove(id); continue; }
                    member.TryGetValue("alias", out var alias);
                    member.TryGetValue("name", out var name);
                    var aliasKnown = index.TryGetValue(Key(alias as string), out var a);
                    var nameKnown = index.TryGetValue(Key(name as string), out var n);
                    if ((aliasKnown && a == null) || (nameKnown && n == null) ||
                        (a != null && n != null && !ReferenceEquals(a, n))) continue;
                    var label = Label(a ?? n, mode);
                    if (label != null) labels[id] = label;
                }
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            return labels.Count == 0 ? null : new Result(ranking.Source, ranking.Patch, labels);
        }

        internal static void ValidateForSmokeTest()
        {
            var rows = Enumerable.Range(1, 12).Select(i => new MayhemTopChampion
            {
                Rank = i, Name = "Hero" + i, Slug = "hero" + i,
                WinRate = 50, Tier = i == 1 ? "S+" : i == 12 ? "B" : null
            }).ToList();
            var ranks = new MayhemRankingSnapshot { ModeKey = "aram", Source = "fixture", Patch = "16.23",
                TopTen = rows.Take(10).ToList(), AllChampions = rows };
            var bytes = Encoding.UTF8.GetBytes("[{\"id\":11,\"alias\":\"Hero1\"},{\"id\":12,\"alias\":\"Hero12\"}," +
                "{\"id\":13,\"alias\":\"Unknown\"},{\"id\":14,\"alias\":\"Hero2\",\"name\":\"Hero3\"}]");
            var result = Project("aram", ranks, bytes);
            if (result == null || result.Labels.Count != 2 || result.Labels[11] != "S+" ||
                result.Labels[12] != "B" || result.Patch != "16.23" || Project("mayhem", ranks, bytes) != null)
                throw new InvalidOperationException("Bench ranking identity or mode isolation failed.");
            // Existing Mayhem rank conversion is the sole fallback, including non-TOP10 rows.
            ranks.ModeKey = null;
            ranks.Source = "Hexdata";
            rows[11].Tier = null;
            var mayhem = Project("mayhem", ranks, bytes);
            if (mayhem == null || mayhem.Labels[12] != "S" ||
                Label(new MayhemTopChampion { Rank = 74 }, "mayhem") != "B" ||
                Label(new MayhemTopChampion { Rank = 110 }, "mayhem") != "C" ||
                Label(new MayhemTopChampion { Rank = 74 }, "aram") != null)
                throw new InvalidOperationException("Mayhem candidate tier diverged from the original guide.");
            ranks.ModeKey = "aram";
            ranks.AllChampions = null;
            if (Project("aram", ranks, bytes)?.Labels.ContainsKey(12) != false)
                throw new InvalidOperationException("Missing expanded ranking was invented.");
            var state = new LeagueBenchQuickPickState { SessionAvailable = true, BenchEnabled = true, QueueId = 420, GameMode = "CLASSIC" };
            if (Mode(state, LeagueRuntimeCompanionGuideKind.None) != null)
                throw new InvalidOperationException("Unassigned draft role produced a ranking.");
            state.Players.Add(new LeagueLivePlayerRow { IsLocalPlayer = true, Side = "ally", Position = "top" });
            if (Mode(state, LeagueRuntimeCompanionGuideKind.None) != "rift:top")
                throw new InvalidOperationException("Assigned draft role did not select a ranking.");
        }
    }
}
