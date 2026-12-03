using System;
using System.Collections.Generic;
using FACM.Performance;

namespace FACM.League
{
    internal sealed class LeagueBuildAdvisorSnapshot
    {
        public bool Connected { get; set; }
        public string Phase { get; set; }
        public LeagueActivityLevel Activity { get; set; }
        public string BudgetName { get; set; }
        public int QueueId { get; set; }
        public string QueueType { get; set; }
        public long GameId { get; set; }
        internal string SelectionId { get; set; }
        internal string TimerPhase { get; set; }
        internal long? LoadoutDeadlineUtcMs { get; set; }
        public int ChampionId { get; set; }
        public string ChampionName { get; set; }
        public string Mode { get; set; }
        public string GameMode { get; set; }
        public string Position { get; set; }
        public string Source { get; set; }
        public string Version { get; set; }
        public string Status { get; set; }
        public bool FromCache { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
        public LeagueBuildRecommendation Recommendation { get; set; }
    }

    internal sealed class LeagueBuildRecommendation
    {
        public LeagueBuildRecommendation()
        {
            Rows = new List<LeagueBuildAdvisorRow>();
        }

        public string Tier { get; set; }
        public int Rank { get; set; }
        public double? WinRate { get; set; }
        public double? PickRate { get; set; }
        public double? BanRate { get; set; }
        public List<LeagueBuildAdvisorRow> Rows { get; private set; }
    }

    internal sealed class LeagueBuildCounterStat
    {
        public int ChampionId { get; set; }
        public int Games { get; set; }
        public int Wins { get; set; }
        public bool HasWins { get; set; }
        public double? WinRate
        {
            get
            {
                return HasWins && Games > 0 ? (double?)Wins / Games : null;
            }
        }

        public LeagueBuildCounterStat Clone()
        {
            return new LeagueBuildCounterStat
            {
                ChampionId = ChampionId,
                Games = Games,
                Wins = Wins,
                HasWins = HasWins
            };
        }
    }

    internal sealed class LeagueBuildAdvisorRow
    {
        public string Category { get; set; }
        public string Recommendation { get; set; }
        public string Evidence { get; set; }
        public IReadOnlyList<string> IconReferences { get; set; } = Array.Empty<string>();
        public IReadOnlyList<LeagueBuildCounterStat> CounterStats { get; set; } = Array.Empty<LeagueBuildCounterStat>();
    }

    internal sealed class LeagueBuildAdvisorCatalog
    {
        public LeagueBuildAdvisorCatalog()
        {
            Champions = new Dictionary<int, string>();
            Items = new Dictionary<int, string>();
            Spells = new Dictionary<int, string>();
            Perks = new Dictionary<int, string>();
            PerkEndOfGameDescriptions = new Dictionary<int, string[]>();
            PerkStyles = new Dictionary<int, string>();
            Augments = new Dictionary<int, string>();
            AugmentRarities = new Dictionary<int, string>();
            ItemIcons = new Dictionary<int, string>();
            SpellIcons = new Dictionary<int, string>();
            PerkIcons = new Dictionary<int, string>();
            PerkStyleIcons = new Dictionary<int, string>();
            AugmentIcons = new Dictionary<int, string>();
            ChampionIcons = new Dictionary<int, string>();
        }

        public Dictionary<int, string> Champions { get; private set; }
        public Dictionary<int, string> Items { get; private set; }
        public Dictionary<int, string> Spells { get; private set; }
        public Dictionary<int, string> Perks { get; private set; }
        public Dictionary<int, string[]> PerkEndOfGameDescriptions { get; private set; }
        public Dictionary<int, string> PerkStyles { get; private set; }
        public Dictionary<int, string> Augments { get; private set; }
        public Dictionary<int, string> AugmentRarities { get; private set; }
        public Dictionary<int, string> ItemIcons { get; private set; }
        public Dictionary<int, string> SpellIcons { get; private set; }
        public Dictionary<int, string> PerkIcons { get; private set; }
        public Dictionary<int, string> PerkStyleIcons { get; private set; }
        public Dictionary<int, string> AugmentIcons { get; private set; }
        public Dictionary<int, string> ChampionIcons { get; private set; }
    }
}
