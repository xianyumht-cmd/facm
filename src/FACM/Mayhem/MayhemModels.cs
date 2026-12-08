using System;
using System.Collections.Generic;

namespace FACM.Mayhem
{
    internal sealed class MayhemTopChampion
    {
        public int Rank { get; set; }
        public string Name { get; set; }
        public string Slug { get; set; }
        public double? WinRate { get; set; }
        public string Tier { get; set; }
        internal bool TierDerived { get; set; }
        public string IconUrl { get; set; }
    }

    internal sealed class MayhemAugmentRow
    {
        public string Id { get; set; }
        public int Rank { get; set; }
        public string Name { get; set; }
        public string Slug { get; set; }
        public string Rarity { get; set; }
        public string RarityKind
        {
            get
            {
                var value = (Rarity ?? string.Empty).Trim().ToLowerInvariant();
                if (value.Contains("prism") || value.Contains("棱")) return "prism"; // ui-text-contract: allow
                if (value.Contains("gold") || value.Contains("黄金") || value == "金") return "gold"; // ui-text-contract: allow
                if (value.Contains("silver") || value.Contains("白银") || value == "银") return "silver"; // ui-text-contract: allow
                return "other";
            }
        }
        public double? WinRate { get; set; }
        public double? PickRate { get; set; }
        public int? Games { get; set; }
        public string Description { get; set; }
        public string IconUrl { get; set; }
    }

    internal sealed class MayhemDecisionRoute
    {
        public string Title { get; set; }
        public string AugmentName { get; set; }
        public string Hint { get; set; }
        public double Score { get; set; }
    }

    internal sealed class MayhemBuildItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string IconUrl { get; set; }
    }

    internal sealed class MayhemBuildPath
    {
        public int Rank { get; set; }
        public List<MayhemBuildItem> Items { get; set; } = new List<MayhemBuildItem>();
    }

    internal sealed class MayhemSkillPriority
    {
        public string Key { get; set; }
        public string Name { get; set; }
        public string IconUrl { get; set; }
    }

    internal sealed class MayhemChampionResult
    {
        public string Query { get; set; }
        public string ChampionName { get; set; }
        public string ChampionSlug { get; set; }
        public string Patch { get; set; }
        public string RankingPatch { get; set; }
        public string SelectedRankingPatch { get; set; }
        public int? Rank { get; set; }
        public string Tier { get; set; }
        internal bool RankingTierDerived { get; set; }
        internal string RankingTierSource { get; set; }
        public double? WinRate { get; set; }
        public double? PickRate { get; set; }
        public string BalanceSummary { get; set; }
        public string MayhemBalanceSummary { get; set; }
        public string BaseBalanceSummary { get; set; }
        public string BaseBalancePatch { get; set; }
        public string BaseBalanceStatus { get; set; }
        public string BaseBalanceErrorClass { get; set; }
        public bool BaseBalanceComplete { get; set; }
        public string SkillOrder { get; set; }
        public List<string> CoreItems { get; set; } = new List<string>();
        public List<MayhemBuildPath> CoreBuilds { get; set; } = new List<MayhemBuildPath>();
        public List<MayhemBuildItem> StarterItems { get; set; } = new List<MayhemBuildItem>();
        public List<MayhemBuildItem> BootItems { get; set; } = new List<MayhemBuildItem>();
        public List<MayhemBuildItem> SummonerSpells { get; set; } = new List<MayhemBuildItem>();
        public List<MayhemSkillPriority> SkillPriority { get; set; } = new List<MayhemSkillPriority>();
        public string BuildSourceStatus { get; set; }
        public string BuildSourceRoute { get; set; }
        public bool BuildSourceStale { get; set; }
        public List<string> Augments { get; set; } = new List<string>();
        public List<MayhemAugmentRow> AugmentRows { get; set; } = new List<MayhemAugmentRow>();
        public List<MayhemDecisionRoute> AugmentRoutes { get; set; } = new List<MayhemDecisionRoute>();
        public List<MayhemTopChampion> TopTen { get; set; } = new List<MayhemTopChampion>();
        public string ChampionIconUrl { get; set; }
        public string ChampionSplashUrl { get; set; }
        public Dictionary<string, string> SkillIconUrls { get; set; } = new Dictionary<string, string>();
        public List<string> CoreItemIconUrls { get; set; } = new List<string>();
        public List<string> AugmentIconUrls { get; set; } = new List<string>();
        public string SourceUrl { get; set; }
        public string RankingSourceUrl { get; set; }
        public string AugmentSourceUrl { get; set; }
        public string AugmentSourceRoute { get; set; }
        public bool AugmentSourceStale { get; set; }
        public string SourceNote { get; set; }
        public string ErrorMessage { get; set; }

        // Public query data is subsequently enriched in-place by each caller.
        // Copy every mutable branch before crossing the query cache boundary.
        internal MayhemChampionResult Copy()
        {
            var copy = (MayhemChampionResult)MemberwiseClone();
            copy.CoreItems = CopyList(CoreItems);
            copy.CoreBuilds = CopyList(CoreBuilds, path => path == null ? null : new MayhemBuildPath
            {
                Rank = path.Rank, Items = CopyList(path.Items, CopyItem)
            });
            copy.StarterItems = CopyList(StarterItems, CopyItem);
            copy.BootItems = CopyList(BootItems, CopyItem);
            copy.SummonerSpells = CopyList(SummonerSpells, CopyItem);
            copy.SkillPriority = CopyList(SkillPriority, row => row == null ? null : new MayhemSkillPriority
            {
                Key = row.Key, Name = row.Name, IconUrl = row.IconUrl
            });
            copy.Augments = CopyList(Augments);
            copy.AugmentRows = CopyList(AugmentRows, row => row == null ? null : new MayhemAugmentRow
            {
                Id = row.Id, Rank = row.Rank, Name = row.Name, Slug = row.Slug, Rarity = row.Rarity,
                WinRate = row.WinRate, PickRate = row.PickRate, Games = row.Games,
                Description = row.Description, IconUrl = row.IconUrl
            });
            copy.AugmentRoutes = CopyList(AugmentRoutes, row => row == null ? null : new MayhemDecisionRoute
            {
                Title = row.Title, AugmentName = row.AugmentName, Hint = row.Hint, Score = row.Score
            });
            copy.TopTen = CopyList(TopTen, row => row == null ? null : new MayhemTopChampion
            {
                Rank = row.Rank, Name = row.Name, Slug = row.Slug, WinRate = row.WinRate,
                Tier = row.Tier, IconUrl = row.IconUrl
            });
            copy.SkillIconUrls = SkillIconUrls == null ? null :
                new Dictionary<string, string>(SkillIconUrls, SkillIconUrls.Comparer);
            copy.CoreItemIconUrls = CopyList(CoreItemIconUrls);
            copy.AugmentIconUrls = CopyList(AugmentIconUrls);
            return copy;
        }

        private static List<string> CopyList(List<string> source) =>
            source == null ? null : new List<string>(source);

        private static List<T> CopyList<T>(List<T> source, Func<T, T> copy) =>
            source == null ? null : source.ConvertAll(item => copy(item));

        private static MayhemBuildItem CopyItem(MayhemBuildItem item) =>
            item == null ? null : new MayhemBuildItem { Id = item.Id, Name = item.Name, IconUrl = item.IconUrl };
    }
}
