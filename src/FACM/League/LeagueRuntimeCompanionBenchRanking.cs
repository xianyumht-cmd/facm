using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
        internal sealed class Rating
        {
            internal Rating(string tier, int rank, string source, string patch, bool derived)
            { Tier = tier; Rank = rank; Source = source; Patch = patch; Derived = derived; }

            internal string Tier { get; }
            internal int Rank { get; }
            internal string Source { get; }
            internal string Patch { get; }
            internal bool Derived { get; }
            internal string Detail => string.Join(" · ", new[] { Tier, Rank > 0 ? "#" + Rank : null,
                Source, Patch, Derived ? "按排名换算" : "来源评级" }.Where(part => !string.IsNullOrWhiteSpace(part)));
        }

        internal sealed class Result
        {
            internal readonly string Source, Patch;
            internal readonly IReadOnlyDictionary<int, Rating> Labels;
            internal Result(string source, string patch, Dictionary<int, Rating> labels)
            {
                Source = source; Patch = patch;
                Labels = new ReadOnlyDictionary<int, Rating>(labels);
            }
        }

        internal static Result Merge(Result previous, Result next)
        {
            if (next == null) return previous;
            if (previous == null || !MayhemRankingSourceService.SamePatch(previous.Patch, next.Patch) ||
                previous.Source != next.Source) return next;
            var labels = previous.Labels.ToDictionary(entry => entry.Key, entry => entry.Value);
            foreach (var entry in next.Labels) labels[entry.Key] = entry.Value;
            return new Result(next.Source, next.Patch, labels);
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

            var labels = projected == null ? new Dictionary<int, Rating>() :
                projected.Labels.ToDictionary(pair => pair.Key, pair => pair.Value);
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(7));
                await FillMissingAsync(labels, visibleIds, async (id, ct) =>
                {
                    var query = await new MayhemAutomaticGuideService(client).ResolveChampionQueryAsync(id, ct).ConfigureAwait(false);
                    var detail = await OpggMayhemService.QueryChampionTierAsync(query, ranking, ct).ConfigureAwait(false);
                    return detail == null ? null : MakeRating(new MayhemTopChampion
                    {
                        Rank = detail.Rank.GetValueOrDefault(), Tier = detail.Tier, TierDerived = detail.RankingTierDerived
                    }, mode, detail.RankingTierSource ?? "ARAMMayhem", detail.RankingPatch);
                }, deadline.Token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            return new Result(ranking.Source, ranking.Patch, labels);
        }

        private static async Task FillMissingAsync(Dictionary<int, Rating> labels, IEnumerable<int> visibleIds,
            Func<int, CancellationToken, Task<Rating>> read, CancellationToken token)
        {
            var missing = (visibleIds ?? Enumerable.Empty<int>()).Where(id => id > 0 && !labels.ContainsKey(id))
                .Distinct().Take(10).ToArray();
            using (var gate = new SemaphoreSlim(4, 4))
            {
                var details = await Task.WhenAll(missing.Select(async id =>
                {
                    Rating rating = null;
                    try
                    {
                        await gate.WaitAsync(token).ConfigureAwait(false);
                        try { rating = await read(id, token).ConfigureAwait(false); }
                        finally { gate.Release(); }
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception error)
                    { AppLog.Info("Runtime Companion champion tier unavailable: " + error.GetType().Name); }
                    return new KeyValuePair<int, Rating>(id, rating);
                })).ConfigureAwait(false);
                foreach (var pair in details)
                    if (pair.Value != null) labels[pair.Key] = pair.Value;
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

        private static Rating MakeRating(MayhemTopChampion row, string mode, string source, string patch)
        {
            if (row == null || row.Rank < 0 || row.Rank > 200) return null;
            var tier = (row.Tier ?? string.Empty).Trim().ToUpperInvariant();
            switch (tier)
            {
                case "S+": case "S": case "A+": case "A": case "B+": case "B":
                case "C+": case "C": case "D": case "E": case "F":
                case "T0": case "T1": case "T2": case "T3": case "T4": case "T5":
                    return new Rating(tier, row.Rank, source, patch, row.TierDerived);
                default:
                    return mode == "mayhem" && row.Rank > 0 ? new Rating(OpggMayhemService.InferTier(row.Rank), row.Rank, source, patch, true) : null;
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
            var labels = new Dictionary<int, Rating>();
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
                    var label = MakeRating(a ?? n, mode, ranking.Source, ranking.Patch);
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
            if (result == null || result.Labels.Count != 2 || result.Labels[11].Tier != "S+" ||
                result.Labels[12].Tier != "B" || result.Patch != "16.23" || Project("mayhem", ranks, bytes) != null)
                throw new InvalidOperationException("Bench ranking identity or mode isolation failed.");
            // Existing Mayhem rank conversion is the sole fallback, including non-TOP10 rows.
            ranks.ModeKey = null;
            ranks.Source = "Hexdata";
            rows[11].Tier = null;
            var mayhem = Project("mayhem", ranks, bytes);
            if (mayhem == null || mayhem.Labels[12].Tier != "S" || !mayhem.Labels[12].Derived ||
                MakeRating(new MayhemTopChampion { Rank = 74 }, "aram", "fixture", ranks.Patch) != null)
                throw new InvalidOperationException("Mayhem candidate tier diverged from the original guide.");
            var boundaries = new[] { 1, 10, 11, 30, 31, 60, 61, 100, 101, 200 };
            var expected = new[] { "S+", "S+", "S", "S", "A", "A", "B", "B", "C", "C" };
            if (!boundaries.Select(rank => MakeRating(new MayhemTopChampion { Rank = rank }, "mayhem",
                "fixture", ranks.Patch).Tier).SequenceEqual(expected))
                throw new InvalidOperationException("Mayhem tier boundaries changed.");
            var labels = mayhem.Labels.ToDictionary(pair => pair.Key, pair => pair.Value);
            var calls = 0;
            FillMissingAsync(labels, new[] { 11, 20, 20, 21 }, (id, token) =>
            {
                Interlocked.Increment(ref calls);
                if (id == 21) throw new OperationCanceledException();
                return Task.FromResult(MakeRating(new MayhemTopChampion { Rank = 82 }, "mayhem", "detail", "16.23"));
            }, CancellationToken.None).GetAwaiter().GetResult();
            if (calls != 2 || labels[20]?.Tier != "B" || !labels.ContainsKey(11) || labels.ContainsKey(21) ||
                Merge(mayhem, new Result(mayhem.Source, "16.24", new Dictionary<int, Rating>())).Labels.Count != 0)
                throw new InvalidOperationException("Partial ratings, fallback deduplication or patch isolation failed.");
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
