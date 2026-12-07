using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace FACM.League
{
    internal sealed class LeagueRewardDetail
    {
        public string Name { get; set; }
        public string Category { get; set; }
        public string Status { get; set; }
        public string Progress { get; set; }
        public string Reward { get; set; }
        public long? Count { get; set; }
        internal string LootId, LootName, LootType, Ownership, RedeemStatus;
        internal string MissionId, MissionState, MissionGroup, MissionFingerprint;
        internal string SeriesId, SeriesName, SeriesMissionId;
        internal bool SeriesNumericId, SeriesOptAvailable;
        internal bool MissionClaimBlocked, MissionViewedBlocked;
        internal long MissionStart, MissionEnd;
        internal string MilestoneGroup, MilestoneId, MilestoneFingerprint, MilestoneItemId;
        internal long? MilestoneTarget;
        internal bool MilestoneReady;
        internal string MilestoneClaimKey;
        internal int MilestoneClaimCount;
        internal string ProgressTrackId, ProgressClaimKey;
        internal string EventId, EventKey;
        internal long? EventRewardCount;
        internal bool EventClaimReady;
        internal LeagueProgressSelection[] ProgressSelections;
        internal LeagueGenericGrantChoice GenericChoice;
        internal string GrantInspectId, GrantInspectGroup;
        internal LeagueStoreOffer StoreOffer;
        internal LeagueStorePurchasePlan StorePlan;
        internal long? StoreItemId, UpgradeCost, DisenchantValue, RentalGames, RentalSeconds;
        internal string DisenchantRecipe, DisplayCategory, Tags;
        internal bool? IsRental;
        internal bool? IsNew;
        internal bool PermanentRedeemable { get { return Count > 0 && RedeemStatus == "REDEEMABLE" &&
            IsRental == false && UpgradeCost == 0 && StoreItemId > 0 && (Ownership == "NONE" || Ownership == "FREE") &&
            (LootType == "SKIN" || LootType == "CHAMPION" || LootType == "SUMMONERICON" || LootType == "SUMMONER_ICON") &&
            LeagueLobbyRoomService.SafeSegment(LootId) && LeagueLobbyRoomService.SafeSegment(LootName); } }
        internal bool RentalRedeemable { get { return Count > 0 && RedeemStatus == "REDEEMABLE_RENTAL" &&
            IsRental == true && (RentalGames > 0 || RentalSeconds > 0) && StoreItemId > 0 &&
            (Ownership == "NONE" || Ownership == "FREE") &&
            (LootType == "SKIN_RENTAL" || LootType == "CHAMPION_RENTAL" || LootType == "CHROMA_RENTAL" || LootType == "WARDSKIN_RENTAL") &&
            LeagueLobbyRoomService.SafeSegment(LootId) && LeagueLobbyRoomService.SafeSegment(LootName); } }
        internal bool SameRedeemItem(LeagueRewardDetail other) { return other != null && LootId == other.LootId &&
            LootName == other.LootName && StoreItemId == other.StoreItemId && LootType == other.LootType &&
            (IsRental != true || other.IsRental == true && RentalGames == other.RentalGames && RentalSeconds == other.RentalSeconds); }
        public override string ToString()
        {
            return Name + " · " + Category + (Count.HasValue ? " ×" + Count.Value : Progress == null ? " · 数量未知" : "") +
                (Progress == null ? "" : " · " + Progress) + " · " + Status + (Reward == null ? "" : " · " + Reward);
        }
    }

    internal sealed class LeagueMassDisenchantEntry
    {
        internal string LootId, LootName, RecipeName, CurrencyId;
        internal int Repeat, Maximum;
        internal string Name, CurrencyName;
        internal long UnitValue;
        internal bool SameOption(LeagueMassDisenchantEntry other)
        {
            return other != null && LootId == other.LootId && LootName == other.LootName &&
                RecipeName == other.RecipeName && CurrencyId == other.CurrencyId &&
                UnitValue == other.UnitValue && Maximum == other.Maximum &&
                Name == other.Name && CurrencyName == other.CurrencyName;
        }
    }

    internal sealed class LeagueLootSlotOption
    {
        internal string Id, Name;
        internal long Count;
    }

    internal sealed class LeagueLootRecipe
    {
        internal LeagueLootSlotOption[][] SlotChoices;
        internal long[] SlotQuantities;
        internal string SlotOutputLabel;
        internal bool HasSlotPicker { get { return SlotChoices != null; } }
        internal string Id, Name, Type, Requirement, DefinitionKey;
        internal bool ReceiptDriven;
        internal Dictionary<string, long> ReceiptOutputs;
        internal bool ReceiptAllowsAdditionalOutputs;
        internal Dictionary<string, long> Inputs, Outputs;
        internal string[] SlotIds;
        internal Dictionary<string, string> MaterialNames;
        internal int MaxRepeat;
        internal bool ForceMaximum { get { return Id == "MATERIAL_key_fragment_forge"; } }
        internal bool AcceptsRepeat(int repeat)
        {
            return repeat > 0 && repeat <= MaxRepeat &&
                (ForceMaximum ? !HasSlotPicker && repeat == MaxRepeat : repeat <= LeagueRewardsOverviewService.MaxCraftRepeat);
        }
        internal string Description;
        internal LeagueMassDisenchantEntry[] MassEntries, MassOptions;
        internal int MassCap;
        internal bool SameMassCatalog(LeagueLootRecipe other)
        {
            return other != null && Id == other.Id && MassCap == other.MassCap && MassOptions != null &&
                other.MassOptions != null && MassOptions.Length == other.MassOptions.Length &&
                MassOptions.Select((entry, i) => entry.SameOption(other.MassOptions[i])).All(x => x);
        }
        internal bool IsMass { get { return MassEntries != null; } }
        internal string MassKey { get { return MassEntries == null ? null :
            new JavaScriptSerializer().Serialize(MassEntries.Select(x => new { x.LootId, x.LootName, x.RecipeName, x.Repeat, x.UnitValue, x.CurrencyId }).ToArray()); } }
        internal long CostPer { get { return Inputs != null && Inputs.Count == 1 ? Inputs.Values.Single() : 0; } }
        public override string ToString() { return IsMass ? Name + " · " + MassOptions.Length + " 种" :
            HasSlotPicker ? Name + " · " + SlotChoices.Length + " 个材料槽位 · " + SlotOutputLabel :
            Name + " · " + Description + (MaxRepeat > 0 ? " · 最多 " + MaxRepeat + " 次" : " · 暂不可操作"); }
        internal bool SameRecipe(LeagueLootRecipe other)
        {
            return other != null && Id == other.Id && Name == other.Name && Type == other.Type &&
                Requirement == other.Requirement && Description == other.Description && MassKey == other.MassKey &&
                DefinitionKey == other.DefinitionKey && ReceiptDriven == other.ReceiptDriven &&
                ReceiptAllowsAdditionalOutputs == other.ReceiptAllowsAdditionalOutputs &&
                (ReceiptOutputs == null && other.ReceiptOutputs == null || SameCounts(ReceiptOutputs, other.ReceiptOutputs)) &&
                SlotIds != null && other.SlotIds != null && SlotIds.SequenceEqual(other.SlotIds, StringComparer.Ordinal) &&
                SameCounts(Inputs, other.Inputs) && SameCounts(Outputs, other.Outputs);
        }
        private static bool SameCounts(Dictionary<string, long> a, Dictionary<string, long> b)
        {
            return a != null && b != null && a.Count == b.Count &&
                a.All(x => b.TryGetValue(x.Key, out var count) && count == x.Value);
        }
    }

    internal sealed class LeagueRewardsOverview
    {
        public static readonly LeagueRewardsOverview Unavailable = new LeagueRewardsOverview { Available = false };
        internal LeagueClientSession Owner;
        internal string Account, Phase;
        internal Dictionary<string, long> LootCounts;
        internal Dictionary<string, string> LootNames;
        internal Dictionary<string, LeagueRewardDetail> LootRows;
        internal int LootPage, LootPageCount;
        internal bool LootIdentityIncomplete, AssetLootRowsIdentified;
        internal bool CanPageLoot(int direction) { return CanRefresh && LootAvailable && LootRows != null && Loot != null &&
            LootPage > 0 && LootPage <= LootPageCount && (direction == -1 && LootPage > 1 || direction == 1 && LootPage < LootPageCount); }
        internal HashSet<string> AmbiguousLootNames, AmbiguousLootIds;
        internal bool SpendingBlocked, WalletBalanceUnavailable;
        internal bool? BlueWalletMode;
        internal bool AssetOverviewLoaded, AssetViewRequested;
        internal int?[] OwnedCollectionCounts;
        internal bool CollectionCountsComplete => OwnedCollectionCounts != null &&
            OwnedCollectionCounts.Length == LeagueRewardsOverviewService.CollectionAssetTypes.Length && OwnedCollectionCounts.All(x => x.HasValue);
        private bool AssetCurrencyCoverageComplete => AssetLootRowsIdentified && LootRows != null &&
            LootRows.Values.All(row => !string.IsNullOrEmpty(row.LootType) &&
                (!IsOtherAssetCurrency(row) || row.Count.HasValue && !AmbiguousAssetCurrency(row)));

        private static bool IsOtherAssetCurrency(LeagueRewardDetail row) =>
            row.LootType == "CURRENCY" && row.LootId != LeagueRewardsOverviewService.BlueCurrencyId &&
            row.LootName != LeagueRewardsOverviewService.BlueCurrencyId;

        private bool AmbiguousAssetCurrency(LeagueRewardDetail row) =>
            AmbiguousLootIds?.Contains(row.LootId) == true ||
            (row.LootName != null && AmbiguousLootNames?.Contains(row.LootName) == true);
        internal bool AssetOverviewComplete => AssetOverviewLoaded && OwnedChampions.HasValue && OwnedSkins.HasValue &&
            RiotPoints.HasValue && AssetBlueEssence.HasValue && AssetCurrencyCoverageComplete &&
            LootKinds.HasValue && LootUnits.HasValue && RedeemableKinds.HasValue && NewLootKinds.HasValue &&
            MissionsAvailable && MissionStatusKnown && CollectionCountsComplete;
        internal string[] AssetRows
        {
            get
            {
                if (!AssetOverviewLoaded) return null;
                var rows = new List<string> { "已拥有英雄 · " + AssetValue(OwnedChampions),
                    "已拥有皮肤 · " + AssetValue(OwnedSkins), "点券 · " + AssetValue(RiotPoints),
                    "蓝色精萃 · " + AssetValue(AssetBlueEssence), "战利品种类 · " + AssetValue(LootKinds),
                    "战利品数量 · " + AssetValue(LootUnits), "可兑换种类 · " + AssetValue(RedeemableKinds),
                    "新增种类 · " + AssetValue(NewLootKinds),
                    "任务 · " + AssetValue(MissionsAvailable ? (long?)MissionItemCount : null),
                    "已完成任务 · " + AssetValue(MissionStatusKnown ? (long?)MissionsCompleted : null),
                    "进行中任务 · " + AssetValue(MissionStatusKnown ? (long?)MissionsInProgress : null) };
                if (OwnedCollectionCounts != null)
                    for (var i = 0; i < LeagueRewardsOverviewService.CollectionAssetTypes.Length; i++)
                        rows.Add(LeagueRewardsOverviewService.CollectionAssetTypes[i].Value + " · " + AssetValue(
                            i < OwnedCollectionCounts.Length ? OwnedCollectionCounts[i] : null));
                if (LootRows == null) { rows.Add("其他战利品货币 · 未知"); return rows.ToArray(); }
                if (!AssetCurrencyCoverageComplete) rows.Add("其他战利品货币 · 部分未知");
                var currencies = LootRows.Values.Where(x => IsOtherAssetCurrency(x) && !AmbiguousAssetCurrency(x))
                    .OrderBy(x => x.Name, StringComparer.Ordinal).ThenBy(x => x.LootId, StringComparer.Ordinal).ToArray();
                rows.AddRange(currencies.Take(480).Select(x => x.Name + " · " + AssetValue(x.Count)));
                if (currencies.Length > 480) rows.Add("其他货币明细受限 · 共 " + currencies.Length + " 种");
                return rows.ToArray();
            }
        }
        internal int? OwnedChampions, OwnedSkins;
        internal long? RiotPoints, AssetBlueEssence;
        private static string AssetValue(long? value) { return value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "未知"; }
        internal string AssetSummary { get { return !AssetOverviewLoaded ? null :
            "英雄 " + AssetValue(OwnedChampions) + " · 皮肤 " + AssetValue(OwnedSkins) +
            " · 点券 " + AssetValue(RiotPoints) + " · 蓝色精萃 " + AssetValue(AssetBlueEssence); } }
        internal string RecipeSource;
        internal LeagueLootRecipe[] Recipes;
        internal bool RecipeDetailsLimited;
        internal int RecipePage, RecipePageCount;
        internal bool CanPageRecipes(int direction) { return CanRefresh && Recipes != null && LeagueLobbyRoomService.SafeSegment(RecipeSource) &&
            RecipeSource != LeagueRewardsOverviewService.MassSource && RecipePage > 0 && RecipePage <= RecipePageCount &&
            (direction == -1 && RecipePage > 1 || direction == 1 && RecipePage < RecipePageCount); }
        internal bool MilestonesLoaded, MilestoneDetailsLimited, ObjectivesLoaded;
        internal LeagueRewardDetail[] GroupedMissionRows;
        internal int MissionPage, MissionPageCount;
        internal bool CanPageMissions(int direction) { return CanRefresh && ObjectivesLoaded && GroupedMissionRows != null &&
            MissionPage > 0 && MissionPage <= MissionPageCount && (direction == -1 && MissionPage > 1 || direction == 1 && MissionPage < MissionPageCount); }
        internal bool MissionClaimEligible(LeagueRewardDetail row) { return CanRefresh && ObjectivesLoaded && row != null &&
            row.MissionState == "SELECT_REWARDS" && row.MissionGroup != null && row.MissionFingerprint != null && !row.MissionClaimBlocked; }
        internal bool CanClaimMission(LeagueRewardDetail row) { return Missions != null && Missions.Contains(row) && MissionClaimEligible(row); }
        internal bool MissionViewEligible(LeagueRewardDetail row) { return CanRefresh && ObjectivesLoaded && row != null &&
            row.MissionId != null && row.IsNew == true && !row.MissionViewedBlocked; }
        internal bool CanMarkMission(LeagueRewardDetail row) { return Missions != null && Missions.Contains(row) && MissionViewEligible(row); }
        internal int MissionViewCapacity, MissionClaimCapacity, MissionClaimPendingCount, MissionViewPendingCount;
        internal LeagueRewardDetail[] MissionClaimBatch { get; private set; } = Array.Empty<LeagueRewardDetail>();
        internal LeagueRewardDetail[] MissionViewBatch { get; private set; } = Array.Empty<LeagueRewardDetail>();
        internal int MissionViewBatchTotal { get; private set; }

        internal void RebuildMissionBatches()
        {
            MissionClaimBatch = MissionViewBatch = Array.Empty<LeagueRewardDetail>();
            MissionViewBatchTotal = 0;
            if (!CanRefresh || !ObjectivesLoaded || MissionDetailsLimited || GroupedMissionRows == null) return;
            if (MissionClaimCapacity > 0)
                MissionClaimBatch = GroupedMissionRows.Where(x => x.MissionId != null && x.MissionState == "SELECT_REWARDS")
                    .GroupBy(x => x.MissionId, StringComparer.Ordinal).Where(x => x.Count() == 1)
                    .Select(x => x.First()).Where(MissionClaimEligible).OrderBy(x => x.MissionEnd)
                    .ThenBy(x => x.MissionId, StringComparer.Ordinal)
                    .Take(Math.Min(MissionClaimCapacity, LeagueRewardsOverviewService.MaxMissionClaimBatch)).ToArray();
            if (MissionViewCapacity <= 0) return;
            var viewed = GroupedMissionRows.Where(MissionViewEligible).GroupBy(x => x.MissionId, StringComparer.Ordinal)
                .Select(x => x.First()).OrderBy(x => x.MissionId, StringComparer.Ordinal).ToArray();
            MissionViewBatchTotal = viewed.Length;
            MissionViewBatch = viewed.Take(Math.Min(MissionViewCapacity, LeagueRewardsOverviewService.MaxMissionBatch)).ToArray();
        }
        internal bool SeriesCatalogLoaded, SeriesCatalogLimited;
        internal int SeriesCount, SeriesPage, SeriesPageCount, SeriesCatalogReturnPage;
        internal bool SeriesDetailPaged;
        internal bool CanPageSeries(int direction) { return CanRefresh && ObjectivesLoaded && SeriesCatalogLoaded && Missions != null &&
            SeriesPage > 0 && SeriesPage <= SeriesPageCount && (direction == -1 && SeriesPage > 1 || direction == 1 && SeriesPage < SeriesPageCount); }
        internal bool CanInspectSeries(LeagueRewardDetail row) { return CanRefresh && ObjectivesLoaded && SeriesCatalogLoaded &&
            row != null && Missions != null && Missions.Contains(row) && LeagueLobbyRoomService.SafeSegment(row.SeriesId) &&
            LeagueLobbyRoomService.SafeSegment(row.SeriesName); }
        internal bool CanOptSeries(LeagueRewardDetail row) { return CanRefresh && ObjectivesLoaded && SeriesCatalogLoaded &&
            row != null && Missions != null && Missions.Contains(row) && row.SeriesId != null && row.SeriesOptAvailable; }
        internal bool StoreCatalogLoaded;
        internal LeagueRewardDetail[] StoreCatalog;
        internal bool CanPreviewStore(LeagueRewardDetail row) { return CanRefresh && string.Equals(Owner.Region, "TENCENT", StringComparison.OrdinalIgnoreCase) && StoreCatalogLoaded && StoreCatalog != null &&
            row != null && StoreCatalog.Contains(row) && LeagueStoreCatalogSource.CanPreview(row.StoreOffer); }
        internal bool CanBuyStore(LeagueRewardDetail row) { return !SpendingBlocked && CanPreviewStore(row) && row.StorePlan != null; }
        internal bool ProgressRewardsLoaded, GrantCatalogLoaded, GrantCatalogLimited;
        internal int GrantCatalogCount, GrantPage, GrantPageCount, GrantDetailReturnPage;
        internal bool GrantDetailsLoaded, GrantDetailsLimited;
        internal bool CanInspectGeneric(LeagueRewardDetail row) { return CanRefresh && ProgressRewardsLoaded && GrantCatalogLoaded && GrantDetailReturnPage == 0 &&
            row != null && ProgressRewards != null && ProgressRewards.Contains(row) && LeagueLobbyRoomService.SafeSegment(row.GrantInspectId) &&
            LeagueLobbyRoomService.SafeSegment(row.GrantInspectGroup); }
        internal bool CanPageGrants(int direction) { return CanRefresh && ProgressRewardsLoaded && GrantCatalogLoaded && ProgressRewards != null &&
            GrantPage > 0 && GrantPage <= GrantPageCount && (direction == -1 && GrantPage > 1 || direction == 1 && GrantPage < GrantPageCount); }
        internal LeagueRewardDetail[] ProgressRewards;
        internal Dictionary<string, LeagueProgressGrant> ProgressGrantStates;
        internal Dictionary<string, string> PendingGenericRecheck;
        internal bool EventCatalogLoaded;
        internal int EventCatalogCount, EventPage, EventPageCount, EventDetailReturnPage;
        internal LeagueRewardDetail EventDetailSource;
        internal bool CanInspectEvent(LeagueRewardDetail row) { return CanRefresh && ProgressRewardsLoaded && EventCatalogLoaded &&
            EventDetailReturnPage == 0 && row != null && ProgressRewards != null && ProgressRewards.Contains(row) &&
            row.EventKey != null && LeagueLobbyRoomService.SafeSegment(row.EventId); }
        internal bool CanPageEvents(int direction) { return CanRefresh && ProgressRewardsLoaded && EventCatalogLoaded && ProgressRewards != null &&
            EventPage > 0 && EventPage <= EventPageCount && (direction == -1 && EventPage > 1 || direction == 1 && EventPage < EventPageCount); }
        internal bool CanClaimEvent(LeagueRewardDetail row) { return CanRefresh && ProgressRewardsLoaded && EventCatalogLoaded && EventDetailReturnPage == 0 &&
            row != null && ProgressRewards != null && ProgressRewards.Contains(row) && row.EventClaimReady &&
            row.EventRewardCount > 0 && row.EventKey != null && LeagueLobbyRoomService.SafeSegment(row.EventId); }
        internal bool CanChooseGeneric(LeagueRewardDetail row) { return CanRefresh && ProgressRewardsLoaded && ProgressRewards != null &&
            row != null && ProgressRewards.Contains(row) && row.GenericChoice != null; }
        internal bool CanClaimGeneric(LeagueRewardDetail row, IReadOnlyDictionary<int, int> choices)
        { return CanChooseGeneric(row) && row.GenericChoice.Select(choices) != null; }
        internal bool CanClaimProgress(LeagueRewardDetail row)
        {
            return CanRefresh && ProgressRewardsLoaded && ProgressRewards != null && row != null &&
                ProgressRewards.Contains(row) && row.ProgressClaimKey != null &&
                LeagueProgressRewardSource.ValidSelections(row.ProgressSelections);
        }
        internal LeagueRewardDetail[] Milestones, MilestoneAuthorityRows;
        internal int MilestoneDirectoryKind, MilestonePage, MilestonePageCount, MilestoneRootPage;
        internal string MilestoneItemSource, MilestoneGroupSource;
        internal bool CanPageMilestones(int direction) { return CanRefresh && MilestonesLoaded && Milestones != null &&
            MilestonePage > 0 && MilestonePage <= MilestonePageCount && (direction == -1 && MilestonePage > 1 || direction == 1 && MilestonePage < MilestonePageCount); }
        internal bool CanInspectMilestone(LeagueRewardDetail row) { return CanRefresh && MilestonesLoaded && Milestones != null &&
            row != null && Milestones.Contains(row) && (MilestoneDirectoryKind == 1 && row.MilestoneId == null &&
            LeagueLobbyRoomService.SafeSegment(row.MilestoneGroup) || MilestoneDirectoryKind == 2 && LeagueLobbyRoomService.SafeSegment(row.MilestoneItemId)); }
        internal bool CanClaimMilestone(LeagueRewardDetail row) { return CanRefresh && MilestonesLoaded &&
            !MilestoneDetailsLimited && Milestones != null && row != null && Milestones.Contains(row) &&
            row.MilestoneReady && row.MilestoneClaimCount > 0 && row.MilestoneClaimKey != null; }
        internal bool CanRefresh { get { return Owner != null && LeagueDynamicMessageService.SafePuuid(Account) && (Phase == "Lobby" || Phase == "None"); } }
        internal HashSet<string> LootMarkPending;
        internal int LootMarkCapacity = 128;
        internal bool CanAcknowledge(LeagueRewardDetail row) { return CanInspectRecipe(row) && row.IsNew == true &&
            LootMarkCapacity > 0 && (LootMarkPending == null || !LootMarkPending.Contains(row.LootId)); }
        internal LeagueRewardDetail[] LootMarkBatch
        {
            get
            {
                if (!CanRefresh || LootCounts == null || LootRows == null || LootMarkCapacity <= 0)
                    return Array.Empty<LeagueRewardDetail>();
                return LootRows.Values.Where(x => x.IsNew == true && x.Count > 0 &&
                    LeagueLobbyRoomService.SafeSegment(x.LootId) &&
                    (LootMarkPending == null || !LootMarkPending.Contains(x.LootId)))
                    .OrderBy(x => x.LootId, StringComparer.Ordinal)
                    .Take(Math.Min(LootMarkCapacity, LeagueRewardsOverviewService.MaxLootMarkBatch)).ToArray();
            }
        }
        internal bool CanInspectRecipe(LeagueRewardDetail row) { return CanRefresh && LootCounts != null && LootRows != null &&
            row != null && Loot != null && Loot.Contains(row) && row.Count > 0 && LeagueLobbyRoomService.SafeSegment(row.LootId) &&
            LootRows.TryGetValue(row.LootId, out var actual) && ReferenceEquals(row, actual); }
        internal bool CanRedeem(LeagueRewardDetail row) { return Loot != null && Loot.Contains(row) && RedeemEligible(row); }
        internal bool RedeemEligible(LeagueRewardDetail row) { return CanRefresh && !SpendingBlocked && LootCounts != null &&
            row != null && (row.PermanentRedeemable || row.RentalRedeemable) && LootRows != null &&
            LootRows.TryGetValue(row.LootId, out var actual) && ReferenceEquals(row, actual) &&
            AmbiguousLootNames != null && !AmbiguousLootNames.Contains(row.LootName); }
        internal bool CanCraft(int index, int repeat)
        {
            return CanRefresh && !SpendingBlocked && LootCounts != null && Recipes != null &&
                index > 0 && index <= Recipes.Length && Recipes[index - 1].AcceptsRepeat(repeat);
        }
        public bool Available { get; set; }
        public bool LootAvailable { get; set; }
        public bool MissionsAvailable { get; set; }
        public bool MissionStatusKnown { get; set; }
        public int MissionItemCount { get; set; }
        public int LootItemCount { get; set; }
        public int? LootKinds { get; set; }
        public int MissionsCompleted { get; set; }
        public int MissionsInProgress { get; set; }
        public long? LootUnits { get; set; }
        public int? RedeemableKinds { get; set; }
        public int? NewLootKinds { get; set; }
        public LeagueRewardDetail[] Loot { get; set; }
        public LeagueRewardDetail[] Missions { get; set; }
        public bool LootDetailsLimited { get; set; }
        public bool MissionDetailsLimited { get; set; }

        public string DetailSummary
        {
            get
            {
                if (!Available) return "奖励数据不可用";
                return "可兑换种类 " + (RedeemableKinds.HasValue ? RedeemableKinds.Value.ToString(CultureInfo.InvariantCulture) : "未知") +
                    " · 新增种类 " + (NewLootKinds.HasValue ? NewLootKinds.Value.ToString(CultureInfo.InvariantCulture) : "未知") +
                    (LootMarkPending != null && LootMarkPending.Count > 0 ? " · 新增标记待核对 " + LootMarkPending.Count + " 项" : "") +
                    (AssetOverviewLoaded ? " · " + AssetSummary : "") +
                    (LootIdentityIncomplete || MissionDetailsLimited || RecipeDetailsLimited || MilestoneDetailsLimited ? " · 明细受限" : "") +
                    (LootPageCount > 1 ? " · 战利品 " + LootPage + "/" + LootPageCount + " 页" : "") +
                    (RecipePageCount > 1 ? " · 配方目录 " + RecipePage + "/" + RecipePageCount + " 页" : "") +
                    (MilestonePageCount > 1 ? " · 里程碑 " + MilestonePage + "/" + MilestonePageCount + " 页" : "") +
                    (MissionPageCount > 1 ? " · 任务目录 " + MissionPage + "/" + MissionPageCount + " 页" : "") +
                    (MissionClaimPendingCount > 0 ? " · 任务领取待核对 " + MissionClaimPendingCount + " 项" : "") +
                    (MissionViewPendingCount > 0 ? " · 任务查看待核对 " + MissionViewPendingCount + " 项" : "") +
                    (SeriesCatalogLoaded ? " · 系列 " + SeriesCount + " 项" + (SeriesCatalogLimited ? "（明细受限）" : "") : "") +
                    (SeriesPageCount > 1 ? (SeriesDetailPaged ? " · 系列明细 " : " · 系列目录 ") + SeriesPage + "/" + SeriesPageCount + " 页" : "") +
                    (GrantCatalogLoaded ? " · 其他奖励 " + GrantCatalogCount + " 组" : GrantCatalogLimited ? " · 奖励目录不可用" : "") +
                    (GrantPageCount > 1 ? " · 奖励目录 " + GrantPage + "/" + GrantPageCount + " 页" : "") +
                    (EventCatalogLoaded ? " · 活动 " + EventCatalogCount + " 项" : "") +
                    (EventPageCount > 1 ? (EventDetailReturnPage > 0 ? " · 活动明细 " : " · 活动目录 ") + EventPage + "/" + EventPageCount + " 页" : "") +
                    (GrantDetailReturnPage > 0 ? GrantDetailsLoaded && !GrantDetailsLimited ? " · 奖励组明细" : " · 奖励组明细不完整" : "") +
                    (SpendingBlocked ? " · 待核对资产变化" : "") +
                    (WalletBalanceUnavailable ? " · 蓝色精萃余额不可用" : "") +
                    (Recipes != null && RecipeSource == LeagueRewardsOverviewService.MassSource ? " · 批量分解清单" :
                    Recipes != null && RecipeSource != null ? " · 配方 " +
                        (LootNames != null && LootNames.TryGetValue(RecipeSource, out var name) ? name : RecipeSource) : "");
            }
        }

        public string Summary
        {
            get
            {
                if (!Available) return "奖励数据不可用";
                return (LootAvailable ? (LootKinds.HasValue ? "战利品 " + LootKinds.Value + " 种" : "战利品记录 " + LootItemCount + " 项") +
                    (LootUnits.HasValue ? " · 共 " + LootUnits.Value + " 件" : " · 数量未知") : "战利品未知") + " · " +
                    (MissionsAvailable ? (MissionStatusKnown ? "已完成任务 " + MissionsCompleted + " · 进行中 " + MissionsInProgress :
                    "任务 " + MissionItemCount + " 项 · 状态未知") : "任务未知");
            }
        }
    }

    internal enum LeagueLootAction { Refresh, Acknowledge, Recipes, Craft, Redeem, Milestones, Objectives, MissionClaim, MissionViewed, MilestoneClaim, MassPreview, MissionViewedAll, ProgressRewards, ProgressClaim, StoreCatalog, StorePreview, StorePurchase, SeriesOpt, AssetOverview, SeriesDetails, GenericGrantClaim, MissionClaimBatch, EventRewards, EventClaim, AcknowledgeBatch, SeriesCatalog, SeriesPagePrevious, SeriesPageNext, GrantPagePrevious, GrantPageNext, GenericGrantDetails, MissionPagePrevious, MissionPageNext, LootPagePrevious, LootPageNext, RecipePagePrevious, RecipePageNext, MilestoneInspect, MilestonePagePrevious, MilestonePageNext, EventPagePrevious, EventPageNext, EventDetails }

    internal interface ILeagueLootWriteApi
    {
        Task<LeagueClientWriteResponse> TryApplyLootAsync(LeagueLootAction action, string id,
            LeagueClientSession expected, CancellationToken token);
    }

    internal interface ILeagueMissionWriteApi
    {
        Task<LeagueClientWriteResponse> TryApplyMissionAsync(LeagueLootAction action, string id, string group,
            LeagueClientSession expected, CancellationToken token);
        Task<LeagueClientWriteResponse> TryMarkMissionsViewedAsync(string[] ids, LeagueClientSession expected, CancellationToken token);
    }

    internal interface ILeagueSeriesOptWriteApi
    {
        Task<LeagueClientWriteResponse> TryOptSeriesAsync(string id, bool numeric, LeagueClientSession expected, CancellationToken token);
    }

    internal interface ILeagueStoreCatalogWriteApi
    {
        Task<LeagueClientWriteResponse> TryRefreshStoreCatalogAsync(LeagueClientSession expected, CancellationToken token);
    }

    internal interface ILeagueStorePurchaseWriteApi
    {
        Task<LeagueClientWriteResponse> TryPurchaseStoreAsync(LeagueStorePurchasePlan plan, LeagueClientSession expected, CancellationToken token);
    }

    internal interface ILeagueProgressRewardWriteApi
    {
        Task<LeagueClientWriteResponse> TryClaimProgressRewardsAsync(LeagueProgressSelection[] selections,
            LeagueClientSession expected, CancellationToken token);
    }

    internal interface ILeagueEventRewardWriteApi
    {
        Task<LeagueClientWriteResponse> TryClaimEventRewardsAsync(string id, LeagueClientSession expected, CancellationToken token);
    }

    internal interface ILeagueGenericGrantWriteApi
    {
        Task<LeagueClientWriteResponse> TrySelectGrantAsync(LeagueProgressSelection selected, LeagueClientSession expected, CancellationToken token);
    }

    internal interface ILeagueMassDisenchantWriteApi
    {
        Task<LeagueClientWriteResponse> TryMassDisenchantAsync(LeagueLootRecipe plan, LeagueClientSession expected, CancellationToken token);
    }

    internal interface ILeagueLootCraftWriteApi
    {
        Task<LeagueClientWriteResponse> TryCraftLootAsync(LeagueLootRecipe recipe, int repeat,
            LeagueClientSession expected, CancellationToken token);
    }

    internal sealed class LeagueLootActionResult
    {
        internal string State, Detail;
        internal LeagueRewardsOverview Rewards;
        internal string Message
        {
            get
            {
                switch (State)
                {
                    case "refreshed": return "刷新请求成功，已重新读取库存";
                    case "grant-fulfilled": return "奖励已发放（服务端状态）";
                    case "grant-submitted": return "奖励选择已提交，等待发放";
                    case "grant-failed": return "奖励发放失败，请查看游戏大厅";
                    case "grant-unverified": return "奖励选择结果待核对，请勿重复提交";
                    case "grant-details": return "已读取奖励组明细";
                    case "grant-details-partial": return "部分奖励组明细不可用";
                    case "grant-details-unavailable": return "奖励组明细不可用";
                    case "asset-overview": return "已读取资产总览";
                    case "asset-partial": return "部分资产数据不可用";
                    case "series-catalog": return "已读取系列任务目录";
                    case "series-catalog-unavailable": return "系列任务目录不可用";
                    case "series-details": return "已读取所选系列任务";
                    case "series-details-unavailable": return "系列任务明细不可用";
                    case "milestones": return "已读取里程碑";
                    case "milestone-claimed": return "已领取本组奖励";
                    case "milestone-unverified": return "领取结果未确认，请刷新核对";
                    case "milestones-unavailable": return "里程碑数据不可用";
                    case "objectives": return "已读取官方任务页";
                    case "objectives-unavailable": return "官方任务页数据不可用";
                    case "series-submitted": return "活动任务参与请求已接受，请核对任务状态";
                    case "series-unverified": return "活动任务参与结果待核对";
                    case "mission-claimed": return "任务奖励已领取";
                    case "mission-pending": return "奖励已提交，等待发放";
                    case "mission-viewed": return "任务已标记为查看";
                    case "missions-claim-observed": return "任务奖励提交已核对（含发放中） · " + Detail;
                    case "missions-claim-unverified": return "批量领取已停止，请核对任务 · " + Detail;
                    case "missions-viewed": return "已标记全部所选任务为查看" + (string.IsNullOrEmpty(Detail) ? "" : " · " + Detail);
                    case "missions-view-unverified": return "部分任务查看状态待核对" + (string.IsNullOrEmpty(Detail) ? "" : " · " + Detail);
                    case "store-catalog": return "已读取商城目录";
                    case "store-catalog-partial": return "部分商城数据待核对" + (string.IsNullOrEmpty(Detail) ? "" : " · " + Detail);
                    case "store-unavailable": return "商城数据不可用";
                    case "store-preview": return "已核对商品及支付方式";
                    case "store-purchased": return "商城交易成功（客户端回执）";
                    case "store-purchased-pending": return "商城交易成功，库存待同步";
                    case "store-failed": return "商城交易失败（客户端回执）";
                    case "store-unverified": return "商城交易结果待核对，请查看商城刷新回执";
                    case "event-rewards": return "已读取活动奖励";
                    case "event-details": return "已读取活动奖励明细";
                    case "event-details-partial": return "活动奖励明细不完整";
                    case "event-rewards-unavailable": return "活动奖励数据不可用";
                    case "event-claim-observed": return "活动待领取数量已清零（不代表资产已到账）";
                    case "event-claim-unverified": return "活动领取结果待核对" + (string.IsNullOrEmpty(Detail) ? "" : " · " + Detail);
                    case "progress-rewards": return "已读取进度奖励";
                    case "progress-unavailable": return "进度奖励数据不可用";
                    case "progress-claim-observed": return "已观察到奖励组领取状态更新" + (string.IsNullOrEmpty(Detail) ? "" : " · " + Detail);
                    case "progress-claim-unverified": return "进度奖励领取结果待核对" + (string.IsNullOrEmpty(Detail) ? "" : " · " + Detail);
                    case "mission-unverified": return "任务操作结果未确认，请刷新核对";
                    case "confirmed": return "已清除新增标记";
                    case "marks-batch-confirmed": return "已清除新增标记 · " + Detail;
                    case "marks-batch-unverified": return "批量清除已停止，请核对库存 · " + Detail;
                    case "already": return "新增标记已清除";
                    case "loot-page": return "已读取战利品";
                    case "loot-page-unavailable": return "战利品数据不可用";
                    case "recipes": return "已读取配方";
                    case "mass-preview": return "已生成分解清单";
                    case "mass-unavailable": return "批量分解数据不可用";
                    case "mass-confirmed": return "批量分解完成，库存与精粹已核对";
                    case "mass-observed": return "已观察到分解变化，客户端回执未确认";
                    case "crafted": return "合成完成，材料和产出数量已确认";
                    case "craft-receipt": return "已确认材料与奖励回执" + (string.IsNullOrEmpty(Detail) ? "" : " · " + Detail);
                    case "craft-receipt-unverified": return "奖励回执或库存变化未确认，请核对库存" + (string.IsNullOrEmpty(Detail) ? "" : " · " + Detail);
                    case "craft-observed": return "已观察到预期库存变化，客户端响应未确认";
                    case "recipe-unavailable": return "配方数据不可用";
                    case "craft-unverified": return "合成结果未确认，请核对库存后再操作";
                    case "rented": return "租用成功，已确认租用状态和回执";
                    case "rent-observed": return "已观察到租用后的库存和状态，租用回执未确认";
                    case "rent-unavailable": return "当前租用操作不可用";
                    case "redeemed": return "兑换成功，已确认物品所有权";
                    case "redeem-observed": return "已观察到兑换后的库存和所有权，兑换回执未确认";
                    case "redeem-unverified": return "兑换结果未确认，请核对库存后再操作";
                    case "rejected": return "客户端拒绝操作";
                    case "unverified": return "操作结果未确认";
                    default: return "资产状态已变化，请刷新";
                }
            }
        }
    }

    internal sealed class LeagueLootActionService
    {
        private readonly ILeagueClientApi _reader;
        private readonly ILeagueLootWriteApi _writer;
        private readonly Func<LeagueClientSession> _session;
        private readonly LeagueRewardsOverviewService _overview;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private const int PendingMarkLimit = 128;
        private LeagueClientSession _pendingOwner;
        private string _pendingAccount;
        private readonly Dictionary<string, LeagueRewardDetail> _pendingMarks = new Dictionary<string, LeagueRewardDetail>(StringComparer.Ordinal);
        private LeagueClientSession _craftOwner;
        private string _craftAccount;
        private Dictionary<string, long> _craftExpected;
        private bool _craftNeedsReceipt;
        private bool? _craftWalletMode;
        private LeagueClientSession _redeemOwner;
        private string _redeemAccount;
        private LeagueRewardDetail _redeemPending;
        private LeagueClientSession _milestoneOwner;
        private string _milestoneAccount;
        private readonly Dictionary<string, string[]> _pendingMilestoneClaims = new Dictionary<string, string[]>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _pendingMilestoneKeys = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly HashSet<string> _settledMilestoneClaims = new HashSet<string>(StringComparer.Ordinal);
        private const int MaxMilestoneClaimHistory = 10000;
        private LeagueClientSession _missionOwner;
        private string _missionAccount;
        private readonly Dictionary<string, LeagueRewardDetail> _pendingMissionClaims = new Dictionary<string, LeagueRewardDetail>(StringComparer.Ordinal);
        private readonly Dictionary<string, LeagueRewardDetail> _pendingMissionViews = new Dictionary<string, LeagueRewardDetail>(StringComparer.Ordinal);
        private readonly HashSet<string> _settledMissionClaims = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, bool> _seriesOptRequests = new Dictionary<string, bool>(StringComparer.Ordinal);
        private LeagueClientSession _storeOwner;
        private string _storeAccount, _storeReceipt;
        private bool _storePending, _storeSucceeded;
        private LeagueStorePurchaseLine[] _storePurchasedLines;
        private LeagueClientSession _progressOwner;
        private string _progressAccount;
        private readonly Dictionary<string, string> _pendingProgressClaims = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, LeagueProgressSelection> _pendingGrantSelections = new Dictionary<string, LeagueProgressSelection>(StringComparer.Ordinal);
        private readonly HashSet<string> _settledProgressClaims = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, LeagueGenericGrantFollowup> _genericGrantFollowups = new Dictionary<string, LeagueGenericGrantFollowup>(StringComparer.Ordinal);
        private long _genericGrantOrder;
        private readonly Dictionary<string, LeagueRewardDetail> _pendingEventClaims = new Dictionary<string, LeagueRewardDetail>(StringComparer.Ordinal);

        internal LeagueLootActionService(ILeagueClientApi reader, ILeagueLootWriteApi writer, Func<LeagueClientSession> session)
        {
            _reader = reader; _writer = writer; _session = session;
            _overview = new LeagueRewardsOverviewService(reader);
        }

        private static LeagueLootActionResult Result(string state, LeagueRewardsOverview rewards = null)
        { return new LeagueLootActionResult { State = state, Rewards = rewards }; }

        private bool Current(LeagueRewardsOverview expected)
        { return expected != null && expected.CanRefresh && LeagueEncounterReplayService.SessionMatches(expected.Owner, _session()); }

        private bool PendingAccount(LeagueRewardsOverview expected)
        {
            return _pendingOwner != null && expected != null &&
                LeagueEncounterReplayService.SessionMatches(_pendingOwner, expected.Owner) && _pendingAccount == expected.Account;
        }
        private void ReconcilePending(LeagueRewardsOverview expected, LeagueRewardsOverview observed)
        {
            if (!PendingAccount(expected))
            {
                _pendingMarks.Clear();
                _pendingOwner = expected.Owner; _pendingAccount = expected.Account;
                return;
            }
            if (observed?.LootCounts == null || observed.LootRows == null) return;
            foreach (var pair in _pendingMarks.ToArray())
            {
                var row = Find(observed, pair.Key);
                // Missing or changed identities do not establish whether the earlier request cleared a mark.
                if (row != null && row.LootName == pair.Value.LootName && row.LootType == pair.Value.LootType &&
                    (row.IsNew == false || row.Count.HasValue && row.Count != pair.Value.Count))
                    _pendingMarks.Remove(pair.Key);
            }
        }

        private void MarkLootState(LeagueRewardsOverview snapshot)
        {
            if (snapshot == null) return;
            var same = PendingAccount(snapshot);
            snapshot.LootMarkPending = same ? new HashSet<string>(_pendingMarks.Keys, StringComparer.Ordinal) : null;
            snapshot.LootMarkCapacity = same ? Math.Max(0, PendingMarkLimit - _pendingMarks.Count) : PendingMarkLimit;
        }

        private static bool SameLootMark(LeagueRewardDetail row, LeagueRewardDetail choice)
        {
            return row != null && choice != null && row.LootId == choice.LootId &&
                row.Count == choice.Count && row.LootName == choice.LootName && row.LootType == choice.LootType;
        }

        private async Task<LeagueRewardsOverview> ReadLootMarkSnapshotAsync(LeagueRewardsOverview expected, CancellationToken token)
        {
            if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            var bytes = await _overview.ReadLootBytesAsync(token).ConfigureAwait(false);
            if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            var fresh = LeagueRewardsOverviewService.Parse(bytes, null);
            fresh.Owner = expected.Owner; fresh.Account = expected.Account; fresh.Phase = expected.Phase;
            ReconcilePending(expected, fresh);
            MarkLootState(fresh);
            return fresh;
        }

        private async Task<LeagueLootActionResult> AcknowledgeBatchAsync(LeagueRewardsOverview expected, CancellationToken token)
        {
            if (!Current(expected)) return Result("stale");
            var choices = expected.LootMarkBatch;
            if (choices.Length == 0) return Result("stale");
            var confirmed = new List<LeagueRewardDetail>();
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(60));
                var ct = deadline.Token;
                try
                {
                    var fresh = await ReadLootMarkSnapshotAsync(expected, ct).ConfigureAwait(false);
                    if (fresh == null) return Result("stale");
                    var rows = fresh.LootMarkBatch;
                    if (rows.Length != choices.Length || rows.Where((row, i) => !SameLootMark(row, choices[i])).Any())
                        return Result("stale", await ReadBack(expected, ct).ConfigureAwait(false));
                    foreach (var choice in choices)
                    {
                        var row = Find(fresh, choice.LootId);
                        if (!SameLootMark(row, choice) || !row.IsNew.HasValue) break;
                        if (row.IsNew == false) { confirmed.Add(choice); continue; }
                        if (_pendingMarks.ContainsKey(row.LootId) || _pendingMarks.Count >= PendingMarkLimit ||
                            !await ContextAsync(expected, ct).ConfigureAwait(false)) break;
                        ct.ThrowIfCancellationRequested();
                        _pendingMarks.Add(row.LootId, row);
                        var response = await _writer.TryApplyLootAsync(LeagueLootAction.Acknowledge, row.LootId, expected.Owner, ct).ConfigureAwait(false);
                        fresh = await ReadLootMarkSnapshotAsync(expected, ct).ConfigureAwait(false);
                        if (fresh == null) break;
                        var after = Find(fresh, row.LootId);
                        if (SameLootMark(after, row) && after.IsNew == false) { confirmed.Add(choice); continue; }
                        if (SameLootMark(after, row) && after.IsNew == true && response != null &&
                            new[] { 400, 401, 403, 404, 422 }.Contains(response.StatusCode))
                            _pendingMarks.Remove(row.LootId);
                        break;
                    }
                    var observed = fresh == null ? null : await ReadBack(expected, ct).ConfigureAwait(false);
                    var verified = confirmed.Count;
                    if (observed != null)
                    {
                        verified = 0;
                        foreach (var choice in confirmed)
                        {
                            var after = Find(observed, choice.LootId);
                            if (!SameLootMark(after, choice)) continue;
                            if (after.IsNew == false) verified++;
                            else if (after.IsNew == true && !_pendingMarks.ContainsKey(choice.LootId) && _pendingMarks.Count < PendingMarkLimit)
                                _pendingMarks.Add(choice.LootId, choice);
                        }
                        MarkLootState(observed);
                        observed.SpendingBlocked = !ReconcileSpending(expected, observed);
                    }
                    return new LeagueLootActionResult { State = observed?.LootCounts != null && verified == choices.Length ?
                        "marks-batch-confirmed" : "marks-batch-unverified", Rewards = observed, Detail = verified + "/" + choices.Length };
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                { return new LeagueLootActionResult { State = "marks-batch-unverified", Detail = confirmed.Count + "/" + choices.Length }; }
            }
        }

        private async Task<bool> ConfirmAssetAccountAsync(LeagueRewardsOverview expected, CancellationToken token)
        {
            if (!Current(expected)) return false;
            var account = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(
                LeaguePostGameAutomationController.CurrentSummonerPath, t), token).ConfigureAwait(false);
            return LeagueRewardsOverviewService.ReadAccount(account) == expected.Account && Current(expected);
        }

        private async Task<bool> ContextAsync(LeagueRewardsOverview expected, CancellationToken token)
        {
            if (!Current(expected)) return false;
            var phase = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(
                LeaguePostGameAutomationController.GameflowPhasePath, t), token).ConfigureAwait(false);
            var account = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(
                LeaguePostGameAutomationController.CurrentSummonerPath, t), token).ConfigureAwait(false);
            if (LeagueRewardsOverviewService.ReadPhase(phase) != expected.Phase ||
                LeagueRewardsOverviewService.ReadAccount(account) != expected.Account || !Current(expected)) return false;
            var finalPhase = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(
                LeaguePostGameAutomationController.GameflowPhasePath, t), token).ConfigureAwait(false);
            return LeagueRewardsOverviewService.ReadPhase(finalPhase) == expected.Phase && Current(expected);
        }

        private const int MaxSelectionEntries = LeagueRewardsOverviewService.MaxCraftRepeat;

        internal async Task<LeagueLootActionResult> ApplyAsync(LeagueRewardsOverview expected, LeagueLootAction action,
            LeagueRewardDetail selected, CancellationToken token, int recipeIndex = 0, int repeat = 0,
            IReadOnlyDictionary<int, int> materialSelection = null)
        {
            // Snapshot bounded caller input before crossing an async gate.
            if (materialSelection != null && materialSelection.Count > (action == LeagueLootAction.GenericGrantClaim ? 128 : MaxSelectionEntries)) return Result("stale");
            var selection = materialSelection == null ? null : materialSelection.ToDictionary(x => x.Key, x => x.Value);
            await _gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (selection != null && action != LeagueLootAction.Craft && action != LeagueLootAction.GenericGrantClaim) return Result("stale");
                if (action == LeagueLootAction.GenericGrantClaim)
                    return recipeIndex == 0 && repeat == 0 ? await GenericGrantActionAsync(expected, selected, selection, token).ConfigureAwait(false) : Result("stale");
                if (action == LeagueLootAction.StorePreview || action == LeagueLootAction.StorePurchase)
                    return recipeIndex == 0 && repeat == 0 ?
                        await StoreOfferActionAsync(expected, action, selected, token).ConfigureAwait(false) : Result("stale");
                if (action == LeagueLootAction.StoreCatalog)
                    return recipeIndex == 0 && repeat == 0 && selected == null ?
                        await StoreCatalogActionAsync(expected, token).ConfigureAwait(false) : Result("stale");
                if (action == LeagueLootAction.EventRewards || action == LeagueLootAction.EventClaim ||
                    action == LeagueLootAction.EventPagePrevious || action == LeagueLootAction.EventPageNext || action == LeagueLootAction.EventDetails)
                    return recipeIndex == 0 && repeat == 0 ?
                        await EventRewardActionAsync(expected, action, selected, token).ConfigureAwait(false) : Result("stale");
                if (action == LeagueLootAction.ProgressRewards || action == LeagueLootAction.ProgressClaim ||
                    action == LeagueLootAction.GrantPagePrevious || action == LeagueLootAction.GrantPageNext || action == LeagueLootAction.GenericGrantDetails)
                    return recipeIndex == 0 && repeat == 0 ?
                        await ProgressRewardActionAsync(expected, action, selected, token).ConfigureAwait(false) : Result("stale");
                if (action == LeagueLootAction.AssetOverview)
                    return recipeIndex == 0 && repeat == 0 && selected == null ? await AssetOverviewAsync(expected, token).ConfigureAwait(false) : Result("stale");
                if (action == LeagueLootAction.SeriesCatalog)
                    return recipeIndex == 0 && repeat == 0 && selected == null ?
                        await SeriesCatalogAsync(expected, token, Math.Max(1, expected?.SeriesCatalogReturnPage ?? 0)).ConfigureAwait(false) : Result("stale");
                if (action == LeagueLootAction.SeriesPagePrevious || action == LeagueLootAction.SeriesPageNext)
                {
                    var direction = action == LeagueLootAction.SeriesPagePrevious ? -1 : 1;
                    if (recipeIndex != 0 || repeat != 0 || selected != null || !Current(expected) || !expected.CanPageSeries(direction)) return Result("stale");
                    var page = expected.SeriesPage + direction;
                    return expected.SeriesDetailPaged ? await SeriesDetailsAsync(expected, expected.Missions.FirstOrDefault(), token, page: page).ConfigureAwait(false) :
                        await SeriesCatalogAsync(expected, token, page).ConfigureAwait(false);
                }
                if (action == LeagueLootAction.SeriesDetails)
                    return recipeIndex == 0 && repeat == 0 ? await SeriesDetailsAsync(expected, selected, token).ConfigureAwait(false) : Result("stale");
                if (action == LeagueLootAction.SeriesOpt)
                    return recipeIndex == 0 && repeat == 0 ? await SeriesOptAsync(expected, selected, token).ConfigureAwait(false) : Result("stale");
                if (action == LeagueLootAction.AcknowledgeBatch)
                    return recipeIndex == 0 && repeat == 0 && selected == null ?
                        await AcknowledgeBatchAsync(expected, token).ConfigureAwait(false) : Result("stale");
                if (action == LeagueLootAction.MissionClaimBatch)
                    return recipeIndex == 0 && repeat == 0 && selected == null ?
                        await ClaimMissionBatchAsync(expected, token).ConfigureAwait(false) : Result("stale");
                if (action == LeagueLootAction.MissionViewedAll)
                    return recipeIndex == 0 && repeat == 0 && selected == null ?
                        await MarkAllMissionsViewedAsync(expected, token).ConfigureAwait(false) : Result("stale");
                if (action == LeagueLootAction.Objectives || action == LeagueLootAction.MissionClaim || action == LeagueLootAction.MissionViewed ||
                    action == LeagueLootAction.MissionPagePrevious || action == LeagueLootAction.MissionPageNext)
                    return recipeIndex == 0 && repeat == 0 ?
                        await MissionActionAsync(expected, action, selected, token).ConfigureAwait(false) : Result("stale");
                if (action == LeagueLootAction.Milestones || action == LeagueLootAction.MilestoneClaim || action == LeagueLootAction.MilestoneInspect ||
                    action == LeagueLootAction.MilestonePagePrevious || action == LeagueLootAction.MilestonePageNext)
                    return recipeIndex == 0 && repeat == 0 ?
                        await MilestoneActionAsync(expected, action, selected, token).ConfigureAwait(false) : Result("stale");
                if (action == LeagueLootAction.LootPagePrevious || action == LeagueLootAction.LootPageNext)
                    return recipeIndex == 0 && repeat == 0 && selected == null ?
                        await LootPageAsync(expected, action == LeagueLootAction.LootPagePrevious ? -1 : 1, token).ConfigureAwait(false) : Result("stale");
                if (action == LeagueLootAction.Redeem)
                    return recipeIndex == 0 && repeat == 0 ? await RedeemAsync(expected, selected, token).ConfigureAwait(false) : Result("stale");
                if (action == LeagueLootAction.MassPreview || action == LeagueLootAction.Craft && expected?.RecipeSource == LeagueRewardsOverviewService.MassSource)
                    return await MassDisenchantAsync(expected, action, selected, recipeIndex, repeat, token, selection).ConfigureAwait(false);
                if (action == LeagueLootAction.Recipes || action == LeagueLootAction.Craft ||
                    action == LeagueLootAction.RecipePagePrevious || action == LeagueLootAction.RecipePageNext)
                    return await RecipeActionAsync(expected, action, selected, recipeIndex, repeat, token, selection).ConfigureAwait(false);
                if (recipeIndex != 0 || repeat != 0 || !Current(expected) || action != LeagueLootAction.Refresh && action != LeagueLootAction.Acknowledge ||
                    action == LeagueLootAction.Refresh && selected != null ||
                    action == LeagueLootAction.Acknowledge && !expected.CanAcknowledge(selected)) return Result("stale");
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    deadline.CancelAfter(TimeSpan.FromSeconds(12));
                    var ct = deadline.Token;
                    try
                    {
                        if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale");
                        var id = action == LeagueLootAction.Acknowledge ? selected.LootId : null;
                        if (id != null)
                        {
                            var before = await ReadLootMarkSnapshotAsync(expected, ct).ConfigureAwait(false);
                            var row = Find(before, id);
                            if (!SameLootMark(row, selected) || !row.IsNew.HasValue) return Result("stale");
                            if (row.IsNew == false)
                            {
                                var existing = await ReadBack(expected, ct).ConfigureAwait(false);
                                if (existing != null) existing.SpendingBlocked = !ReconcileSpending(expected, existing);
                                var cleared = Find(existing, id);
                                return Result(SameLootMark(cleared, selected) && cleared.IsNew == false ? "already" : "unverified", existing);
                            }
                            if (_pendingMarks.ContainsKey(id) || _pendingMarks.Count >= PendingMarkLimit)
                                return Result("unverified");
                            _pendingMarks.Add(id, row);
                        }
                        ct.ThrowIfCancellationRequested();
                        var response = await _writer.TryApplyLootAsync(action, id, expected.Owner, ct).ConfigureAwait(false);
                        var rejected = response != null && new[] { 400, 401, 403, 404, 422 }.Contains(response.StatusCode);
                        if (id == null && rejected) return Result("rejected");
                        var observed = await ReadBack(expected, ct).ConfigureAwait(false);
                        if (observed == null || id != null && !observed.LootAvailable) return Result("unverified", observed);
                        observed.SpendingBlocked = !ReconcileSpending(expected, observed);
                        if (id == null)
                        {
                            if (!await _overview.ReadAssetOverviewAsync(observed, ct,
                                confirmAccount: t => ConfirmAssetAccountAsync(expected, t)).ConfigureAwait(false) ||
                                !await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("unverified");
                            return Result(observed.LootAvailable && response != null && response.StatusCode >= 200 && response.StatusCode < 300 ?
                                "refreshed" : "unverified", observed);
                        }
                        var after = Find(observed, id);
                        if (SameLootMark(after, selected))
                        {
                            if (after.IsNew == false) return Result("confirmed", observed);
                            if (after.IsNew == true && rejected)
                            {
                                _pendingMarks.Remove(id);
                                MarkLootState(observed);
                                return Result("rejected", observed);
                            }
                        }
                        return Result("unverified", observed);
                    }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("unverified"); }
                }
            }
            finally { _gate.Release(); }
        }

        private void MarkMissionState(LeagueRewardsOverview snapshot)
        {
            if (!LeagueEncounterReplayService.SessionMatches(_missionOwner, snapshot.Owner) || _missionAccount != snapshot.Account)
            {
                _pendingMissionClaims.Clear(); _pendingMissionViews.Clear(); _settledMissionClaims.Clear(); _seriesOptRequests.Clear();
                _missionOwner = snapshot.Owner; _missionAccount = snapshot.Account;
            }
            var rows = snapshot.GroupedMissionRows;
            if (rows != null)
                foreach (var row in rows)
                {
                    if (row.MissionId == null) continue;
                    if (row.MissionState == "COMPLETED" && _pendingMissionClaims.TryGetValue(row.MissionId, out var claim) &&
                        SameMissionWindow(row, claim))
                    {
                        _settledMissionClaims.Add(MissionWindowKey(row));
                        _pendingMissionClaims.Remove(row.MissionId);
                    }
                    if (row.IsNew == false && _pendingMissionViews.TryGetValue(row.MissionId, out var view) && SameMissionWindow(row, view))
                        _pendingMissionViews.Remove(row.MissionId);
                }
            snapshot.MissionClaimPendingCount = _pendingMissionClaims.Count;
            snapshot.MissionViewPendingCount = _pendingMissionViews.Count;
            if (rows == null) return;
            snapshot.MissionViewCapacity = Math.Max(0, LeagueRewardsOverviewService.MaxMissionBatch - _pendingMissionViews.Count);
            snapshot.MissionClaimCapacity = Math.Max(0, Math.Min(128 - _pendingMissionClaims.Count,
                LeagueRewardsOverviewService.MaxObjectiveRows - _pendingMissionClaims.Count - _settledMissionClaims.Count));
            foreach (var row in rows)
            {
                if (row.MissionId == null) continue;
                var uncertain = _pendingMissionClaims.ContainsKey(row.MissionId) ||
                    row.MissionState == "SELECT_REWARDS" && _settledMissionClaims.Contains(MissionWindowKey(row));
                row.MissionClaimBlocked = uncertain || snapshot.MissionClaimCapacity == 0;
                if (row.MissionState == "SELECT_REWARDS" && uncertain)
                    row.Status = "领取结果待核对" + (row.IsNew == true ? " · 新增" : "");
                row.MissionViewedBlocked = _pendingMissionViews.ContainsKey(row.MissionId) || snapshot.MissionViewCapacity == 0;
            }
            snapshot.RebuildMissionBatches();
        }

        private async Task<LeagueLootActionResult> AssetOverviewAsync(LeagueRewardsOverview expected, CancellationToken token)
        {
            if (!Current(expected)) return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(30));
                var ct = deadline.Token;
                try
                {
                    var fresh = await ReadBack(expected, ct).ConfigureAwait(false);
                    if (fresh == null) return Result("stale");
                    if (!await _overview.ReadAssetOverviewAsync(fresh, ct, includeCollection: true,
                        confirmAccount: t => ConfirmAssetAccountAsync(expected, t)).ConfigureAwait(false)) return Result("stale");
                    if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale");
                    fresh.AssetViewRequested = true;
                    fresh.SpendingBlocked = !ReconcileSpending(expected, fresh);
                    return Result(fresh.AssetOverviewComplete ? "asset-overview" : "asset-partial", fresh);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("asset-partial"); }
            }
        }

        private static bool SameSeriesIdentity(LeagueRewardDetail first, LeagueRewardDetail second)
        {
            return first != null && second != null && first.SeriesId == second.SeriesId &&
                first.SeriesName == second.SeriesName && first.SeriesNumericId == second.SeriesNumericId;
        }

        private async Task<LeagueLootActionResult> SeriesCatalogAsync(LeagueRewardsOverview expected, CancellationToken token, int page = 1)
        {
            if (!Current(expected)) return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(25));
                var ct = deadline.Token;
                try
                {
                    var fresh = await ReadBack(expected, ct).ConfigureAwait(false);
                    if (fresh == null) return Result("stale");
                    MarkMissionState(fresh);
                    var resources = await Task.WhenAll(ReadMilestoneResource(LeagueRewardsOverviewService.SeriesPath, ct),
                        ReadMilestoneResource(LeagueRewardsOverviewService.TftEventsPath, ct)).ConfigureAwait(false);
                    if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale");
                    var catalog = LeagueRewardsOverviewService.ParseMissionSeries(resources[0]);
                    var events = LeagueRewardsOverviewService.ParseDailyLoginSeries(resources[1]);
                    fresh.ObjectivesLoaded = true;
                    fresh.MissionViewCapacity = fresh.MissionClaimCapacity = 0;
                    fresh.Missions = null;
                    if (catalog == null) return Result("series-catalog-unavailable", fresh);
                    fresh.SeriesCatalogLoaded = true;
                    fresh.SeriesCount = catalog.Length;
                    fresh.SeriesPageCount = Math.Max(1, (catalog.Length + LeagueRewardsOverviewService.SeriesPageSize - 1) / LeagueRewardsOverviewService.SeriesPageSize);
                    fresh.SeriesPage = Math.Min(page, fresh.SeriesPageCount);
                    fresh.Missions = catalog.Skip((fresh.SeriesPage - 1) * LeagueRewardsOverviewService.SeriesPageSize)
                        .Take(LeagueRewardsOverviewService.SeriesPageSize).ToArray();
                    foreach (var row in fresh.Missions) ApplySeriesOptState(row, events);
                    fresh.Available = true;
                    fresh.SpendingBlocked = HasPendingSpending(fresh);
                    return Result("series-catalog", fresh);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("series-catalog-unavailable"); }
            }
        }

        private async Task<LeagueLootActionResult> SeriesDetailsAsync(LeagueRewardsOverview expected, LeagueRewardDetail selected, CancellationToken token,
            bool reconcileRejection = false, int page = 1)
        {
            if (!Current(expected) || !expected.CanInspectSeries(selected)) return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(25));
                var ct = deadline.Token;
                try
                {
                    var fresh = await ReadBack(expected, ct).ConfigureAwait(false);
                    if (fresh == null) return Result("stale");
                    MarkMissionState(fresh);
                    var catalog = LeagueRewardsOverviewService.ParseMissionSeries(await ReadMilestoneResource(
                        LeagueRewardsOverviewService.SeriesPath, ct).ConfigureAwait(false));
                    var row = catalog?.SingleOrDefault(x => x.SeriesId == selected.SeriesId);
                    if (!SameSeriesIdentity(row, selected)) return Result("stale");
                    var resources = await Task.WhenAll(ReadMilestoneResource(LeagueRewardsOverviewService.SeriesMissionsPath +
                        Uri.EscapeDataString(row.SeriesName), ct), ReadMilestoneResource(LeagueRewardsOverviewService.TftEventsPath, ct)).ConfigureAwait(false);
                    // Re-resolve the source identity after the scoped read; the internal name is the resource key.
                    var latest = await Task.WhenAll(ReadMilestoneResource(LeagueRewardsOverviewService.SeriesPath, ct),
                        ReadMilestoneResource(LeagueRewardsOverviewService.TftEventsPath, ct)).ConfigureAwait(false);
                    if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale");
                    catalog = LeagueRewardsOverviewService.ParseMissionSeries(latest[0]);
                    var current = catalog?.SingleOrDefault(x => x.SeriesId == selected.SeriesId);
                    if (!SameSeriesIdentity(row, current)) return Result("stale");
                    row = current;
                    var children = LeagueRewardsOverviewService.ParseSeriesMissionDetails(row, resources[0]);
                    var events = LeagueRewardsOverviewService.ParseDailyLoginSeries(resources[1]);
                    var currentEvents = LeagueRewardsOverviewService.ParseDailyLoginSeries(latest[1]);
                    if (events != null && currentEvents != null) events.IntersectWith(currentEvents);
                    else events = null;
                    if (reconcileRejection && children != null && events != null && events.Contains(row.SeriesName))
                        _seriesOptRequests.Remove(row.SeriesId);
                    ApplySeriesOptState(row, events);
                    // Unavailable child data does not establish a fresh participation preview.
                    if (children == null && row.SeriesOptAvailable)
                    { row.SeriesOptAvailable = false; row.Status = "参与状态未知"; }
                    fresh.ObjectivesLoaded = fresh.SeriesCatalogLoaded = true;
                    fresh.SeriesCount = catalog.Length;
                    fresh.SeriesCatalogLimited = children == null;
                    fresh.SeriesCatalogReturnPage = expected.SeriesCatalogReturnPage > 0 ? expected.SeriesCatalogReturnPage :
                        !expected.SeriesDetailPaged && expected.SeriesPage > 0 ? expected.SeriesPage : 1;
                    if (children != null)
                    {
                        fresh.SeriesDetailPaged = true;
                        fresh.SeriesPageCount = Math.Max(1, (children.Length + LeagueRewardsOverviewService.SeriesChildPageSize - 1) / LeagueRewardsOverviewService.SeriesChildPageSize);
                        fresh.SeriesPage = Math.Min(page, fresh.SeriesPageCount);
                    }
                    fresh.Missions = new[] { row }.Concat((children ?? Array.Empty<LeagueRewardDetail>())
                        .Skip(Math.Max(0, fresh.SeriesPage - 1) * LeagueRewardsOverviewService.SeriesChildPageSize)
                        .Take(LeagueRewardsOverviewService.SeriesChildPageSize)).ToArray();
                    fresh.MissionViewCapacity = fresh.MissionClaimCapacity = 0;
                    fresh.Available = true;
                    fresh.SpendingBlocked = HasPendingSpending(fresh);
                    return Result(children == null ? "series-details-unavailable" : "series-details", fresh);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("series-details-unavailable"); }
            }
        }

        private void ApplySeriesOptState(LeagueRewardDetail row, HashSet<string> events)
        {
            if (_seriesOptRequests.TryGetValue(row.SeriesId, out var accepted))
                row.Status = accepted ? "参与请求已接受" : "参与结果待核对";
            else if (events != null && events.Contains(row.SeriesName) && _seriesOptRequests.Count < 128)
            { row.SeriesOptAvailable = true; row.Status = "活动每日任务 · 可申请参与"; }
        }

        private async Task<LeagueRewardsOverview> ReadObjectivesAsync(LeagueRewardsOverview expected, CancellationToken token,
            bool includeSeries = true, bool missionOnly = false, int page = 0)
        {
            LeagueRewardsOverview fresh;
            if (missionOnly)
            {
                if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
                fresh = new LeagueRewardsOverview { Owner = expected.Owner, Account = expected.Account, Phase = expected.Phase };
            }
            else fresh = await ReadBack(expected, token).ConfigureAwait(false);
            if (fresh == null) return null;
            var bytes = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(
                LeagueRewardsOverviewService.ObjectivesPath, t), token).ConfigureAwait(false);
            if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            fresh.ObjectivesLoaded = true;
            fresh.GroupedMissionRows = LeagueRewardsOverviewService.ParseObjectives(bytes, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), out var limited);
            fresh.Missions = fresh.GroupedMissionRows;
            fresh.MissionDetailsLimited = limited;
            fresh.MissionsAvailable = fresh.GroupedMissionRows != null;
            fresh.MissionStatusKnown = fresh.GroupedMissionRows != null && !limited;
            if (fresh.GroupedMissionRows != null)
            {
                var unique = fresh.GroupedMissionRows.GroupBy(x => x.MissionId, StringComparer.Ordinal).Select(x => x.First()).ToArray();
                fresh.MissionItemCount = unique.Length;
                fresh.MissionsCompleted = unique.Count(x => x.MissionState == "COMPLETED");
                fresh.MissionsInProgress = unique.Count(x => x.MissionState == "PENDING" || x.MissionState == "UPCOMING");
                if (!missionOnly)
                {
                    var pages = LeagueRewardsOverviewService.GroupedMissionPages(fresh.GroupedMissionRows);
                    fresh.MissionPageCount = pages.Length;
                    fresh.MissionPage = Math.Min(page > 0 ? page : Math.Max(1, expected.MissionPage), pages.Length);
                    fresh.Missions = pages[fresh.MissionPage - 1];
                }
            }
            fresh.Available = fresh.LootAvailable || fresh.MissionsAvailable;
            fresh.SpendingBlocked = HasPendingSpending(fresh);
            MarkMissionState(fresh);
            if (includeSeries)
            {
                var series = LeagueRewardsOverviewService.ParseMissionSeries(await ReadMilestoneResource(
                    LeagueRewardsOverviewService.SeriesPath, token).ConfigureAwait(false));
                if (series != null)
                {
                    fresh.SeriesCatalogLoaded = true;
                    fresh.SeriesCount = series.Length;
                    var missionRows = fresh.Missions ?? Array.Empty<LeagueRewardDetail>();
                    var capacity = Math.Max(0, 500 - missionRows.Length);
                    var visible = series.Take(capacity).ToArray();
                    fresh.SeriesCatalogLimited = series.Length > capacity || series.Length > LeagueRewardsOverviewService.MaxSeriesDetails;
                    var scoped = new List<LeagueRewardDetail>();
                    var scopedBySeries = new Dictionary<string, LeagueRewardDetail[]>(StringComparer.Ordinal);
                    // Query the bounded first page even if additional series exist. The count and limited flag
                    // describe the full observed catalog; only grouped objectives can authorize mission writes.
                    var detailRows = visible.Take(LeagueRewardsOverviewService.MaxSeriesDetails).ToArray();
                    for (int start = 0; start < detailRows.Length; start += 4)
                    {
                        var batch = detailRows.Skip(start).Take(4).ToArray();
                        var details = await Task.WhenAll(batch.Select(row => ReadMilestoneResource(
                            LeagueRewardsOverviewService.SeriesMissionsPath + Uri.EscapeDataString(row.SeriesName), token))).ConfigureAwait(false);
                        for (int i = 0; i < batch.Length; i++)
                        {
                            var children = LeagueRewardsOverviewService.ParseSeriesMissionDetails(batch[i], details[i]);
                            if (children == null) { fresh.SeriesCatalogLimited = true; continue; }
                            scopedBySeries[batch[i].SeriesId] = children;
                        }
                    }
                    if (visible.Length > 0)
                    {
                        var events = LeagueRewardsOverviewService.ParseDailyLoginSeries(await ReadMilestoneResource(
                            LeagueRewardsOverviewService.TftEventsPath, token).ConfigureAwait(false));
                        var current = LeagueRewardsOverviewService.ParseMissionSeries(await ReadMilestoneResource(
                            LeagueRewardsOverviewService.SeriesPath, token).ConfigureAwait(false));
                        if (current == null)
                        {
                            fresh.SeriesCatalogLoaded = false; fresh.SeriesCatalogLimited = true;
                            visible = Array.Empty<LeagueRewardDetail>(); scoped.Clear();
                        }
                        else
                        {
                            var byId = current.ToDictionary(x => x.SeriesId, StringComparer.Ordinal);
                            var stable = visible.Where(x => byId.TryGetValue(x.SeriesId, out var latest) && SameSeriesIdentity(x, latest)).ToArray();
                            if (stable.Length != visible.Length || current.Length != series.Length) fresh.SeriesCatalogLimited = true;
                            visible = stable; fresh.SeriesCount = current.Length;
                            // Deduplicate and allocate display capacity only after unstable series have been discarded.
                            var shown = new HashSet<string>((fresh.GroupedMissionRows ?? missionRows)
                                .Where(x => x.MissionId != null).Select(x => x.MissionId), StringComparer.Ordinal);
                            foreach (var row in visible)
                            {
                                ApplySeriesOptState(row, events);
                                if (!scopedBySeries.TryGetValue(row.SeriesId, out var children)) continue;
                                foreach (var child in children)
                                {
                                    if (!shown.Add(child.SeriesMissionId)) continue;
                                    if (scoped.Count >= capacity - visible.Length) { fresh.SeriesCatalogLimited = true; break; }
                                    scoped.Add(child);
                                }
                            }
                        }
                    }
                    fresh.Missions = missionRows.Concat(visible).Concat(scoped).ToArray();
                    fresh.Available = fresh.Available || fresh.SeriesCatalogLoaded;
                }
                if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            }
            return fresh;
        }

        private async Task<LeagueLootActionResult> SeriesOptAsync(LeagueRewardsOverview expected, LeagueRewardDetail selected, CancellationToken token)
        {
            if (!Current(expected) || !expected.CanOptSeries(selected)) return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(30));
                var ct = deadline.Token;
                try
                {
                    var fresh = (await SeriesDetailsAsync(expected, selected, ct).ConfigureAwait(false)).Rewards;
                    var row = fresh?.Missions?.SingleOrDefault(x => x.SeriesId == selected.SeriesId);
                    if (fresh == null || !fresh.CanOptSeries(row) || row.SeriesName != selected.SeriesName ||
                        row.SeriesNumericId != selected.SeriesNumericId || !await ContextAsync(expected, ct).ConfigureAwait(false))
                        return Result("stale", fresh);
                    var writer = _writer as ILeagueSeriesOptWriteApi;
                    if (writer == null) return Result("stale", fresh);
                    ct.ThrowIfCancellationRequested();
                    _seriesOptRequests.Add(row.SeriesId, false);
                    var response = await writer.TryOptSeriesAsync(row.SeriesId, row.SeriesNumericId, expected.Owner, ct).ConfigureAwait(false);
                    if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("series-unverified");
                    if (response != null && new[] { 400, 401, 403, 404, 422 }.Contains(response.StatusCode))
                    {
                        var rejected = (await SeriesDetailsAsync(expected, selected, ct, true).ConfigureAwait(false)).Rewards;
                        var current = rejected?.Missions?.SingleOrDefault(x => x.SeriesId == row.SeriesId);
                        return Result(rejected != null && rejected.CanOptSeries(current) ? "rejected" : "series-unverified", rejected);
                    }
                    var accepted = response != null && response.StatusCode >= 200 && response.StatusCode < 300;
                    _seriesOptRequests[row.SeriesId] = accepted;
                    var observed = (await SeriesDetailsAsync(expected, selected, ct).ConfigureAwait(false)).Rewards;
                    return Result(accepted && observed != null ? "series-submitted" : "series-unverified", observed);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("series-unverified"); }
            }
        }

        private static string MissionWindowKey(LeagueRewardDetail row)
        {
            return row.MissionId + "\n" + row.MissionStart.ToString(CultureInfo.InvariantCulture) + "\n" +
                row.MissionEnd.ToString(CultureInfo.InvariantCulture);
        }

        private static bool SameMissionWindow(LeagueRewardDetail first, LeagueRewardDetail second)
        {
            return first != null && second != null && first.MissionId == second.MissionId &&
                first.MissionStart == second.MissionStart && first.MissionEnd == second.MissionEnd;
        }

        private static bool SameMissionChoice(LeagueRewardDetail first, LeagueRewardDetail second)
        {
            return SameMissionWindow(first, second) && first.MissionGroup == second.MissionGroup &&
                first.MissionFingerprint == second.MissionFingerprint;
        }

        private async Task<LeagueLootActionResult> ClaimMissionBatchAsync(LeagueRewardsOverview expected, CancellationToken token)
        {
            if (!Current(expected)) return Result("stale");
            var selected = expected.MissionClaimBatch;
            if (selected.Length == 0) return Result("stale");
            var accepted = 0;
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(90));
                var ct = deadline.Token;
                try
                {
                    var fresh = await ReadObjectivesAsync(expected, ct, false, true).ConfigureAwait(false);
                    var rows = fresh?.MissionClaimBatch;
                    if (fresh == null) return Result("stale");
                    if (rows == null || rows.Length != selected.Length ||
                        rows.Where((row, i) => !SameMissionChoice(row, selected[i])).Any())
                        return Result("stale", await ReadObjectivesAsync(expected, ct, false).ConfigureAwait(false));
                    foreach (var choice in selected)
                    {
                        ct.ThrowIfCancellationRequested();
                        var candidates = fresh.Missions?.Where(x => x.MissionId == choice.MissionId).ToArray();
                        if (candidates == null || candidates.Length != 1 || !SameMissionChoice(candidates[0], choice) ||
                            !fresh.CanClaimMission(candidates[0])) break;
                        var result = await MissionActionAsync(fresh, LeagueLootAction.MissionClaim, candidates[0], ct, true).ConfigureAwait(false);
                        fresh = result.Rewards;
                        if (result.State != "mission-claimed" && result.State != "mission-pending") break;
                        accepted++;
                        if (fresh == null) break;
                    }
                    // Refresh the complete presentation once, not on every internal claim read.
                    if (fresh != null) fresh = await ReadObjectivesAsync(expected, ct, false).ConfigureAwait(false);
                    return new LeagueLootActionResult { State = fresh?.MissionsAvailable == true && accepted == selected.Length ? "missions-claim-observed" : "missions-claim-unverified",
                        Rewards = fresh, Detail = accepted + "/" + selected.Length };
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                { return new LeagueLootActionResult { State = "missions-claim-unverified", Detail = accepted + "/" + selected.Length }; }
            }
        }

        private async Task<LeagueLootActionResult> MarkAllMissionsViewedAsync(LeagueRewardsOverview expected, CancellationToken token)
        {
            if (!Current(expected)) return Result("stale");
            var selected = expected.MissionViewBatch;
            if (selected.Length == 0) return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(15));
                var ct = deadline.Token;
                try
                {
                    var fresh = await ReadObjectivesAsync(expected, ct, false).ConfigureAwait(false);
                    if (fresh?.GroupedMissionRows == null) return Result("objectives-unavailable", fresh);
                    var rows = fresh.MissionViewBatch;
                    if (rows.Length != selected.Length || rows.Where((row, i) =>
                        row.MissionId != selected[i].MissionId || row.MissionStart != selected[i].MissionStart ||
                        row.MissionEnd != selected[i].MissionEnd).Any()) return Result("stale", fresh);
                    var writer = _writer as ILeagueMissionWriteApi;
                    if (writer == null || !await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale", fresh);
                    var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    if (rows.Any(x => now < x.MissionStart || now > x.MissionEnd)) return Result("stale", fresh);
                    ct.ThrowIfCancellationRequested();
                    var ids = rows.Select(x => x.MissionId).ToArray();
                    foreach (var row in rows) _pendingMissionViews.Add(row.MissionId, row);
                    var response = await writer.TryMarkMissionsViewedAsync(ids, expected.Owner, ct).ConfigureAwait(false);
                    var observed = await ReadObjectivesAsync(expected, ct, false).ConfigureAwait(false);
                    if (observed?.GroupedMissionRows == null) return Result("missions-view-unverified", observed);
                    if (response != null && new[] { 400, 401, 403, 404, 422 }.Contains(response.StatusCode) &&
                        rows.All(row => observed.GroupedMissionRows.Any(x => x.MissionId == row.MissionId &&
                            x.MissionStart == row.MissionStart && x.MissionEnd == row.MissionEnd && x.IsNew == true)))
                    {
                        foreach (var id in ids) _pendingMissionViews.Remove(id);
                        MarkMissionState(observed);
                        return Result("rejected", observed);
                    }
                    var count = rows.Count(row => observed.GroupedMissionRows.Any(x => x.MissionId == row.MissionId &&
                        x.MissionStart == row.MissionStart && x.MissionEnd == row.MissionEnd && x.IsNew == false));
                    return new LeagueLootActionResult { State = count == rows.Length ? "missions-viewed" : "missions-view-unverified",
                        Rewards = observed, Detail = count + "/" + rows.Length };
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("missions-view-unverified"); }
            }
        }

        private async Task<LeagueLootActionResult> MissionActionAsync(LeagueRewardsOverview expected, LeagueLootAction action,
            LeagueRewardDetail selected, CancellationToken token, bool requireSingleChoice = false)
        {
            var direction = action == LeagueLootAction.MissionPagePrevious ? -1 : action == LeagueLootAction.MissionPageNext ? 1 : 0;
            var read = action == LeagueLootAction.Objectives || direction != 0;
            if (!Current(expected) || (read ? selected != null :
                action == LeagueLootAction.MissionClaim ? !expected.CanClaimMission(selected) : !expected.CanMarkMission(selected)) ||
                direction != 0 && !expected.CanPageMissions(direction)) return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(15));
                var ct = deadline.Token;
                try
                {
                    var page = direction != 0 ? expected.MissionPage + direction : action == LeagueLootAction.Objectives ? 1 : Math.Max(1, expected.MissionPage);
                    var fresh = await ReadObjectivesAsync(expected, ct, action == LeagueLootAction.Objectives, requireSingleChoice, page).ConfigureAwait(false);
                    if (fresh == null) return Result("stale");
                    if (read) return Result(fresh.Missions == null ? "objectives-unavailable" : "objectives", fresh);
                    if (!fresh.MissionsAvailable) return Result("objectives-unavailable", fresh);
                    var claim = action == LeagueLootAction.MissionClaim;
                    var row = fresh.GroupedMissionRows.FirstOrDefault(x => x.MissionId == selected.MissionId &&
                        (!claim || x.MissionGroup == selected.MissionGroup));
                    if (row == null || row.MissionStart != selected.MissionStart || row.MissionEnd != selected.MissionEnd ||
                        requireSingleChoice && (fresh.MissionDetailsLimited || fresh.GroupedMissionRows.Count(x => x.MissionId == selected.MissionId) != 1))
                        return Result("stale", fresh);
                    if (claim && (row.MissionGroup != selected.MissionGroup || row.MissionFingerprint != selected.MissionFingerprint ||
                        !fresh.MissionClaimEligible(row)) || !claim && !fresh.MissionViewEligible(row))
                        return Result("stale", fresh);
                    var writer = _writer as ILeagueMissionWriteApi;
                    if (writer == null || !await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale", fresh);
                    var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    if (now < row.MissionStart || now > row.MissionEnd) return Result("stale", fresh);
                    ct.ThrowIfCancellationRequested();
                    if (claim) _pendingMissionClaims.Add(row.MissionId, row);
                    else _pendingMissionViews.Add(row.MissionId, row);
                    var response = await writer.TryApplyMissionAsync(action, row.MissionId, claim ? row.MissionGroup : null,
                        expected.Owner, ct).ConfigureAwait(false);
                    var observed = await ReadObjectivesAsync(expected, ct, false, requireSingleChoice).ConfigureAwait(false);
                    var after = observed?.GroupedMissionRows?.FirstOrDefault(x => x.MissionId == row.MissionId &&
                        x.MissionStart == row.MissionStart && x.MissionEnd == row.MissionEnd);
                    if (response != null && new[] { 400, 401, 403, 404, 422 }.Contains(response.StatusCode) && after != null &&
                        (claim ? observed.GroupedMissionRows.Any(x => x.MissionId == row.MissionId && x.MissionStart == row.MissionStart &&
                            x.MissionEnd == row.MissionEnd && x.MissionState == "SELECT_REWARDS" && x.MissionGroup == row.MissionGroup &&
                            x.MissionFingerprint == row.MissionFingerprint) : after.IsNew == true))
                    {
                        if (claim) _pendingMissionClaims.Remove(row.MissionId); else _pendingMissionViews.Remove(row.MissionId);
                        MarkMissionState(observed);
                        if (claim) foreach (var item in observed.GroupedMissionRows.Where(x => x.MissionId == row.MissionId && x.MissionState == "SELECT_REWARDS"))
                            item.Status = "可领取" + (item.IsNew == true ? " · 新增" : "");
                        return Result("rejected", observed);
                    }
                    if (after != null)
                    {
                        if (claim && after.MissionState == "COMPLETED")
                            return Result("mission-claimed", observed);
                        if (claim && after.MissionState == "REWARDS_PENDING")
                            return Result("mission-pending", observed);
                        if (!claim && after.IsNew == false)
                            return Result("mission-viewed", observed);
                    }
                    return Result("mission-unverified", observed);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result(read ? "objectives-unavailable" : "mission-unverified"); }
            }
        }

        private async Task<LeagueLootActionResult> StoreCatalogActionAsync(LeagueRewardsOverview expected, CancellationToken token)
        {
            if (!Current(expected)) return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(45));
                var ct = deadline.Token;
                try
                {
                    var fresh = await ReadBack(expected, ct).ConfigureAwait(false);
                    if (fresh == null) return Result("stale");
                    fresh.StoreCatalogLoaded = true;
                    var reconciled = await ReadStoreReceiptAsync(expected, ct).ConfigureAwait(false);
                    if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale");
                    fresh.SpendingBlocked = HasPendingSpending(fresh);
                    if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale");
                    var writer = _writer as ILeagueStoreCatalogWriteApi;
                    var response = writer == null ? null :
                        await writer.TryRefreshStoreCatalogAsync(expected.Owner, ct).ConfigureAwait(false);
                    if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale");
                    var stores = LeagueStoreCatalogSource.Stores;
                    var reads = await Task.WhenAll(stores.Select(x => ReadMilestoneResource(
                        LeagueStoreCatalogSource.CatalogPath(x), ct)).Concat(new[] {
                            ReadMilestoneResource(LeagueStoreCatalogSource.VelocityPath, ct) })).ConfigureAwait(false);
                    var offers = new List<LeagueStoreOffer>();
                    var rows = new List<LeagueRewardDetail>();
                    int available = 0;
                    for (int i = 0; i < stores.Length; i++)
                    {
                        var parsed = LeagueStoreCatalogSource.ParseCatalog(reads[i], stores[i]);
                        if (parsed == null || offers.Count + parsed.Length > LeagueStoreCatalogSource.MaxEntries)
                        {
                            rows.Add(new LeagueRewardDetail { Name = LeagueStoreCatalogSource.StoreTitle(stores[i]), Status = "目录不可用" });
                            continue;
                        }
                        available++;
                        offers.AddRange(parsed);
                        if (parsed.Length == 0)
                            rows.Add(new LeagueRewardDetail { Name = LeagueStoreCatalogSource.StoreTitle(stores[i]), Status = "暂无商品" });
                    }
                    if (available == 0) return await ContextAsync(expected, ct).ConfigureAwait(false) ?
                        Result("store-unavailable", fresh) : Result("stale");
                    var wallets = new Dictionary<string, long?>(StringComparer.Ordinal);
                    var ownership = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
                    var quantityInventory = new Dictionary<string, Dictionary<long, long>>(StringComparer.Ordinal);
                    var currencies = offers.SelectMany(x => new[] { x }.Concat(x.Prerequisites ?? Array.Empty<LeagueStoreOffer>())).Where(x => x.Prices != null).SelectMany(x => x.Prices)
                        .Select(x => x.Currency)
                        .Concat(PendingGrantWallets(expected)).Distinct(StringComparer.Ordinal).ToArray();
                    var types = offers.SelectMany(x => new[] { x }.Concat(x.Prerequisites ?? Array.Empty<LeagueStoreOffer>()))
                        .SelectMany(LeagueStoreCatalogSource.Entitlements).Select(x => x.Type)
                        .Concat(StorePending(expected) && _storeSucceeded && _storePurchasedLines != null ?
                            _storePurchasedLines.SelectMany(x => LeagueStoreCatalogSource.Entitlements(x.Offer)).Select(x => x.Type) : Array.Empty<string>())
                        .Where(x => x != null).Distinct(StringComparer.Ordinal).ToArray();
                    if (currencies.Length <= LeagueStoreCatalogSource.MaxCurrencies)
                        for (int i = 0; i < currencies.Length; i += 4)
                        {
                            if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale");
                            var batch = currencies.Skip(i).Take(4).ToArray();
                            var values = await Task.WhenAll(batch.Select(x => ReadMilestoneResource(
                                LeagueStoreCatalogSource.WalletPath(x), ct))).ConfigureAwait(false);
                            for (int j = 0; j < batch.Length; j++)
                                wallets.Add(batch[j], LeagueStoreCatalogSource.ParseWallet(values[j], batch[j]));
                        }
                    for (int i = 0; i < types.Length; i += 4)
                    {
                        if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale");
                        var batch = types.Skip(i).Take(4).ToArray();
                        var values = await Task.WhenAll(batch.Select(x => ReadMilestoneResource(
                            LeagueStoreCatalogSource.InventoryPath(x), ct))).ConfigureAwait(false);
                        for (int j = 0; j < batch.Length; j++)
                        {
                            if (LeagueStoreCatalogSource.IsJadeQuantityType(batch[j]))
                                quantityInventory.Add(batch[j], LeagueStoreCatalogSource.ParseQuantityInventory(values[j]));
                            else ownership.Add(batch[j], LeagueStoreCatalogSource.ParseOwned(values[j]));
                        }
                    }
                    if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale");
                    ReconcileStoreOwnership(expected, fresh, wallets, ownership, quantityInventory);
                    fresh.SpendingBlocked = HasPendingSpending(fresh);
                    if (reconciled == "store-purchased" && StorePending(expected)) reconciled = "store-purchased-pending";
                    var velocity = LeagueStoreCatalogSource.ParseVelocity(reads[stores.Length]);
                    var now = DateTimeOffset.UtcNow;
                    rows.AddRange(offers.Select(x => LeagueStoreCatalogSource.ToRow(x, wallets, ownership, velocity, now)));
                    fresh.StoreCatalog = rows.ToArray();
                    fresh.Available = true;
                    bool complete = available == stores.Length && response != null &&
                        response.StatusCode >= 200 && response.StatusCode < 300 &&
                        currencies.All(x => wallets.TryGetValue(x, out var balance) && balance.HasValue) &&
                        types.All(x => LeagueStoreCatalogSource.IsJadeQuantityType(x) ?
                            quantityInventory.TryGetValue(x, out var counts) && counts != null :
                            ownership.TryGetValue(x, out var ids) && ids != null) &&
                        offers.All(x => x.Rules != null && (x.Rules.Length == 0 || velocity != null));
                    return new LeagueLootActionResult { State = reconciled ?? (StorePending(expected) ? "store-unverified" : complete ? "store-catalog" : "store-catalog-partial"),
                        Detail = available + "/" + stores.Length, Rewards = fresh };
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("store-unavailable"); }
            }
        }

        private bool StorePending(LeagueRewardsOverview expected)
        {
            return _storePending && expected != null && _storeAccount == expected.Account &&
                LeagueEncounterReplayService.SessionMatches(_storeOwner, expected.Owner);
        }

        private void ClearStorePending()
        {
            _storePending = _storeSucceeded = false; _storeOwner = null; _storeAccount = null; _storeReceipt = null; _storePurchasedLines = null;
        }

        private IEnumerable<string> PendingGrantWallets(LeagueRewardsOverview expected)
        {
            return StorePending(expected) && _storeSucceeded && _storePurchasedLines != null ?
                _storePurchasedLines.Select(x => x.GrantWallet).Where(x => x != null) : Array.Empty<string>();
        }

        private static LeagueRewardDetail FindGrantLoot(LeagueRewardsOverview snapshot, string name)
        {
            if (snapshot?.LootCounts == null || snapshot.LootRows == null || snapshot.AmbiguousLootNames == null ||
                snapshot.AmbiguousLootNames.Contains(name)) return null;
            var row = snapshot.LootRows.Values.SingleOrDefault(x => x.LootName == name);
            return row != null && LeagueLobbyRoomService.SafeSegment(row.LootId) &&
                row.Count.HasValue && (row.LootType == "CHEST" || row.LootType == "MATERIAL") ? row : null;
        }

        private static long? GrantLootCount(LeagueRewardsOverview snapshot, string name, string id)
        {
            var row = FindGrantLoot(snapshot, name);
            return row == null || row.LootId != id ? null : row.Count;
        }

        private void ReconcileStoreOwnership(LeagueRewardsOverview expected, LeagueRewardsOverview fresh,
            Dictionary<string, long?> wallets, Dictionary<string, HashSet<string>> owned,
            Dictionary<string, Dictionary<long, long>> quantityInventory)
        {
            if (StorePending(expected) && _storeSucceeded && _storePurchasedLines != null &&
                _storePurchasedLines.All(x => x.GrantBefore.HasValue ?
                    (x.GrantWallet != null ? wallets.TryGetValue(x.GrantWallet, out var balance) && balance >= x.GrantBefore.Value + x.GrantAmount :
                        GrantLootCount(fresh, x.GrantLoot, x.GrantLootId) >= x.GrantBefore.Value + x.GrantAmount) :
                    x.CountBefore.HasValue ?
                    quantityInventory.TryGetValue(x.Offer.ItemType, out var counts) &&
                    LeagueStoreCatalogSource.QuantityOwned(x.Offer.ItemType, x.OwnedContentId.Value, counts) >= x.CountBefore.Value + x.Quantity :
                    LeagueStoreCatalogSource.BundleFullyOwned(x.Offer, owned)))
                ClearStorePending();
        }

        private async Task<string> ReadStoreReceiptAsync(LeagueRewardsOverview expected, CancellationToken token)
        {
            if (!StorePending(expected) || _storeReceipt == null || !await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            if (_storeSucceeded) return "store-purchased";
            var bytes = await ReadMilestoneResource(LeagueStoreCatalogSource.ReceiptPath(_storeReceipt), token).ConfigureAwait(false);
            if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            var status = LeagueStoreCatalogSource.ParseReceiptStatus(bytes);
            if (status == null) return null;
            if (status == "Success") { _storeSucceeded = true; return "store-purchased"; }
            ClearStorePending();
            return "store-failed";
        }

        private async Task<LeagueRewardsOverview> ReadStorePreviewAsync(LeagueRewardsOverview expected,
            LeagueStoreOffer selected, CancellationToken token)
        {
            var fresh = await ReadBack(expected, token).ConfigureAwait(false);
            if (fresh == null) return null;
            fresh.StoreCatalogLoaded = true;
            fresh.SpendingBlocked = HasPendingSpending(fresh);
            var pair = await Task.WhenAll(ReadMilestoneResource(LeagueStoreCatalogSource.CatalogPath(selected.Store), token),
                ReadMilestoneResource(LeagueStoreCatalogSource.VelocityPath, token)).ConfigureAwait(false);
            if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            var offer = LeagueStoreCatalogSource.ParseCatalog(pair[0], selected.Store)?.SingleOrDefault(x =>
                x.StoreId == selected.StoreId && x.Id == selected.Id && x.ItemType == selected.ItemType && x.ItemInstance == selected.ItemInstance &&
                x.GrantCurrencyId == selected.GrantCurrencyId && x.GrantLootName == selected.GrantLootName);
            if (offer == null) return fresh;
            if (!LeagueStoreCatalogSource.CanPreview(offer))
            {
                var unavailable = LeagueStoreCatalogSource.ToRow(offer,
                    new Dictionary<string, long?>(StringComparer.Ordinal),
                    new Dictionary<string, HashSet<string>>(StringComparer.Ordinal),
                    LeagueStoreCatalogSource.ParseVelocity(pair[1]), DateTimeOffset.UtcNow);
                unavailable.Status += " · 当前不可购买";
                fresh.StoreCatalog = new[] { unavailable };
                fresh.Available = true;
                return fresh;
            }
            if (LeagueStoreCatalogSource.GrantOffer(offer))
                return await ReadGrantPreviewAsync(expected, fresh, offer, LeagueStoreCatalogSource.ParseVelocity(pair[1]), token).ConfigureAwait(false);
            var group = new[] { offer }.Concat(offer.Prerequisites).ToArray();
            var entitlements = group.SelectMany(LeagueStoreCatalogSource.Entitlements).ToArray();
            var game = new Dictionary<string, LeagueStoreGameItem>(StringComparer.Ordinal);
            for (int i = 0; i < entitlements.Length; i += 4)
            {
                if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
                var batch = entitlements.Skip(i).Take(4).ToArray();
                var data = await Task.WhenAll(batch.Select(x => ReadMilestoneResource(
                    LeagueStoreCatalogSource.GameDataPath(x.Instance), token))).ConfigureAwait(false);
                for (int j = 0; j < batch.Length; j++)
                    game.Add(batch[j].Instance, LeagueStoreCatalogSource.ParseGameItem(data[j]));
            }
            var name = game[offer.ItemInstance]?.Name;
            var ownership = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            var content = new Dictionary<string, HashSet<long>>(StringComparer.Ordinal);
            var quantityInventory = new Dictionary<string, Dictionary<long, long>>(StringComparer.Ordinal);
            var types = entitlements.Select(x => x.Type)
                .Concat(entitlements.Any(x => x.Type == "CHAMPION_SKIN") ? new[] { "CHAMPION", "CHAMPION_SKIN" } : Array.Empty<string>())
                .Concat(StorePending(expected) && _storeSucceeded && _storePurchasedLines != null ?
                    _storePurchasedLines.SelectMany(x => LeagueStoreCatalogSource.Entitlements(x.Offer)).Select(x => x.Type) : Array.Empty<string>())
                .Where(x => x != null).Distinct(StringComparer.Ordinal).ToArray();
            for (int i = 0; i < types.Length; i += 4)
            {
                if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
                var batch = types.Skip(i).Take(4).ToArray();
                var data = await Task.WhenAll(batch.Select(x => ReadMilestoneResource(
                    LeagueStoreCatalogSource.InventoryPath(x), token))).ConfigureAwait(false);
                for (int j = 0; j < batch.Length; j++)
                {
                    if (LeagueStoreCatalogSource.IsJadeQuantityType(batch[j]))
                        quantityInventory.Add(batch[j], LeagueStoreCatalogSource.ParseQuantityInventory(data[j]));
                    else ownership.Add(batch[j], LeagueStoreCatalogSource.ParseOwned(data[j]));
                    if (batch[j] == "CHAMPION" || batch[j] == "CHAMPION_SKIN")
                        content.Add(batch[j], LeagueStoreCatalogSource.ParseOwnedContent(data[j]));
                }
            }
            var wallets = new Dictionary<string, long?>(StringComparer.Ordinal);
            var currencies = group.SelectMany(x => x.Prices).Select(x => x.Currency).Concat(PendingGrantWallets(expected)).Distinct(StringComparer.Ordinal).ToArray();
            if (currencies.Length > LeagueStoreCatalogSource.MaxCurrencies) return fresh;
            for (int i = 0; i < currencies.Length; i += 4)
            {
                if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
                var batch = currencies.Skip(i).Take(4).ToArray();
                var balances = await Task.WhenAll(batch.Select(x => ReadMilestoneResource(
                    LeagueStoreCatalogSource.WalletPath(x), token))).ConfigureAwait(false);
                for (int j = 0; j < batch.Length; j++)
                    wallets.Add(batch[j], LeagueStoreCatalogSource.ParseWallet(balances[j], batch[j]));
            }
            if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            ReconcileStoreOwnership(expected, fresh, wallets, ownership, quantityInventory);
            fresh.SpendingBlocked = HasPendingSpending(fresh);
            var velocity = LeagueStoreCatalogSource.ParseVelocity(pair[1]);
            var now = DateTimeOffset.UtcNow;
            var plans = LeagueStoreCatalogSource.BuildPlans(offer, game, wallets, ownership, content, quantityInventory, velocity, now);
            if (plans.Length > 0 && !fresh.SpendingBlocked)
                fresh.StoreCatalog = plans.Select(LeagueStoreCatalogSource.PurchaseRow).ToArray();
            else
            {
                var row = LeagueStoreCatalogSource.ToRow(offer, wallets, ownership, velocity, now);
                if (name != null) row.Name = name;
                if (LeagueStoreCatalogSource.IsJadeQuantityType(offer.ItemType) && game[offer.ItemInstance]?.Id > 0 &&
                    quantityInventory.TryGetValue(offer.ItemType, out var counts))
                {
                    var held = LeagueStoreCatalogSource.QuantityOwned(offer.ItemType, game[offer.ItemInstance].Id.Value, counts);
                    if (held.HasValue) row.Status += " · 已拥有 " + held.Value + "/" + LeagueStoreCatalogSource.QuantityCap(offer);
                }
                row.Status += fresh.SpendingBlocked ? " · 交易待核对" : " · 当前不可购买";
                fresh.StoreCatalog = new[] { row };
            }
            fresh.Available = true;
            return fresh;
        }

        private async Task<LeagueRewardsOverview> ReadGrantPreviewAsync(LeagueRewardsOverview expected, LeagueRewardsOverview fresh,
            LeagueStoreOffer offer, Dictionary<string, object> velocity, CancellationToken token)
        {
            string name = null, grantWallet = null, grantLoot = null, grantLootId = null;
            long? before = null;
            if (offer.GrantCurrencyId != null)
            {
                var currencyData = await ReadMilestoneResource(LeagueStoreCatalogSource.CurrencyDataPath, token).ConfigureAwait(false);
                if (!LeagueStoreCatalogSource.TryResolveCurrency(currencyData, offer.GrantCurrencyId, out grantWallet, out name))
                    grantWallet = name = null;
            }
            else
            {
                grantLoot = offer.GrantLootName;
                var row = FindGrantLoot(fresh, grantLoot);
                if (row == null && fresh.LootCounts != null && fresh.LootRows != null && fresh.AmbiguousLootNames != null &&
                    !fresh.AmbiguousLootNames.Contains(grantLoot))
                {
                    var definition = LeagueRewardsOverviewService.ParseLootItem(await ReadMilestoneResource(
                        LeagueRewardsOverviewService.PlayerLootPath + "/" + grantLoot, token).ConfigureAwait(false));
                    if (definition != null && definition.LootName == grantLoot && definition.Count == 0 &&
                        (definition.LootType == "CHEST" || definition.LootType == "MATERIAL") &&
                        LeagueLobbyRoomService.SafeSegment(definition.LootId) && !fresh.LootRows.ContainsKey(definition.LootId))
                        row = definition;
                }
                if (row != null) { name = row.Name; before = row.Count; grantLootId = row.LootId; }
            }
            var wallets = new Dictionary<string, long?>(StringComparer.Ordinal);
            var currencies = offer.Prices.Select(x => x.Currency).Concat(PendingGrantWallets(expected))
                .Concat(grantWallet == null ? Array.Empty<string>() : new[] { grantWallet }).Distinct(StringComparer.Ordinal).ToArray();
            if (currencies.Length > LeagueStoreCatalogSource.MaxCurrencies) return fresh;
            for (int i = 0; i < currencies.Length; i += 4)
            {
                if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
                var batch = currencies.Skip(i).Take(4).ToArray();
                var data = await Task.WhenAll(batch.Select(x => ReadMilestoneResource(
                    LeagueStoreCatalogSource.WalletPath(x), token))).ConfigureAwait(false);
                for (int j = 0; j < batch.Length; j++)
                    wallets.Add(batch[j], LeagueStoreCatalogSource.ParseWallet(data[j], batch[j]));
            }
            if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            if (grantWallet != null) before = wallets[grantWallet];
            var ownership = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            ReconcileStoreOwnership(expected, fresh, wallets, ownership, new Dictionary<string, Dictionary<long, long>>(StringComparer.Ordinal));
            fresh.SpendingBlocked = HasPendingSpending(fresh);
            var plans = LeagueStoreCatalogSource.BuildGrantPlans(offer, name, grantWallet, grantLoot, grantLootId, before, wallets, velocity, DateTimeOffset.UtcNow);
            if (!fresh.SpendingBlocked && plans.Length > 0)
                fresh.StoreCatalog = plans.Select(LeagueStoreCatalogSource.PurchaseRow).ToArray();
            else
            {
                var row = LeagueStoreCatalogSource.ToRow(offer, wallets, ownership, velocity, DateTimeOffset.UtcNow);
                if (name != null) row.Name = name;
                if (before.HasValue) row.Status += " · 当前 " + before.Value;
                row.Status += fresh.SpendingBlocked ? " · 交易待核对" : " · 当前不可购买";
                fresh.StoreCatalog = new[] { row };
            }
            fresh.Available = true;
            return fresh;
        }

        private async Task<LeagueLootActionResult> StoreOfferActionAsync(LeagueRewardsOverview expected, LeagueLootAction action,
            LeagueRewardDetail selected, CancellationToken token)
        {
            var buy = action == LeagueLootAction.StorePurchase;
            if (!Current(expected) || (buy ? !expected.CanBuyStore(selected) : !expected.CanPreviewStore(selected))) return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(55));
                var ct = deadline.Token;
                try
                {
                    var fresh = await ReadStorePreviewAsync(expected, selected.StoreOffer, ct).ConfigureAwait(false);
                    if (fresh == null) return Result("stale");
                    if (fresh.StoreCatalog == null) return Result("store-unavailable", fresh);
                    if (!buy) return Result("store-preview", fresh);
                    var row = fresh.StoreCatalog.SingleOrDefault(x => x.StorePlan != null && selected.StorePlan.SameQuote(x.StorePlan));
                    var writer = _writer as ILeagueStorePurchaseWriteApi;
                    if (!fresh.CanBuyStore(row) || writer == null || !await ContextAsync(expected, ct).ConfigureAwait(false) ||
                        row.StorePlan.Lines.Any(x => x.Offer.End <= DateTimeOffset.UtcNow)) return Result("stale", fresh);
                    ct.ThrowIfCancellationRequested();
                    _storeOwner = expected.Owner; _storeAccount = expected.Account; _storeReceipt = null; _storePending = true;
                    _storeSucceeded = false; _storePurchasedLines = row.StorePlan.Lines.ToArray();
                    var response = await writer.TryPurchaseStoreAsync(row.StorePlan, expected.Owner, ct).ConfigureAwait(false);
                    if (response != null && response.StatusCode >= 200 && response.StatusCode < 300)
                        _storeReceipt = LeagueStoreCatalogSource.ParseReceiptToken(response.Body);
                    if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("store-unverified");
                    if (response != null && new[] { 400, 401, 403, 404, 422 }.Contains(response.StatusCode))
                    {
                        ClearStorePending();
                        return Result("rejected", await ReadStorePreviewAsync(expected, selected.StoreOffer, ct).ConfigureAwait(false));
                    }
                    string terminal = null;
                    if (_storeReceipt != null)
                    {
                        using (var wait = CancellationTokenSource.CreateLinkedTokenSource(ct))
                        {
                            wait.CancelAfter(TimeSpan.FromSeconds(12));
                            try
                            {
                                while (terminal == null && !wait.IsCancellationRequested)
                                {
                                    terminal = await ReadStoreReceiptAsync(expected, wait.Token).ConfigureAwait(false);
                                    if (terminal != null) break;
                                    if (!await ContextAsync(expected, wait.Token).ConfigureAwait(false)) return Result("store-unverified");
                                    await Task.Delay(1000, wait.Token).ConfigureAwait(false);
                                }
                            }
                            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
                        }
                    }
                    var observed = await ReadStorePreviewAsync(expected, selected.StoreOffer, ct).ConfigureAwait(false);
                    // An authoritative terminal receipt is separate from balance/ownership propagation.
                    // Never leave the just-submitted quote actionable in the returned snapshot.
                    if (observed?.StoreCatalog != null)
                        foreach (var item in observed.StoreCatalog) item.StorePlan = null;
                    return Result(terminal == "store-purchased" && StorePending(expected) ? "store-purchased-pending" : terminal ?? "store-unverified", observed);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                { return Result(buy && StorePending(expected) ? "store-unverified" : "store-unavailable"); }
            }
        }

        private void EnsureProgressScope(LeagueRewardsOverview expected)
        {
            if (LeagueEncounterReplayService.SessionMatches(_progressOwner, expected.Owner) && _progressAccount == expected.Account) return;
            _pendingProgressClaims.Clear(); _pendingGrantSelections.Clear(); _pendingEventClaims.Clear();
            _settledProgressClaims.Clear(); _genericGrantFollowups.Clear(); _genericGrantOrder = 0;
            _progressOwner = expected.Owner; _progressAccount = expected.Account;
        }

        private void MarkEventRewardState(LeagueRewardDetail row)
        {
            row.EventClaimReady = false;
            if (_pendingEventClaims.TryGetValue(row.EventId, out var pending))
            {
                if (pending.EventKey == row.EventKey && row.EventRewardCount == 0) _pendingEventClaims.Remove(row.EventId);
                else
                {
                    row.Status = "领取结果待核对";
                    return;
                }
            }
            if (!row.EventRewardCount.HasValue) row.Status = "待领取数量未知";
            else if (row.EventRewardCount == 0) row.Status = "暂无待领取奖励";
            else if (_pendingEventClaims.Count >= LeagueProgressRewardSource.MaxEvents) row.Status = "领取结果待核对";
            else { row.Status = "可领取"; row.EventClaimReady = true; }
        }

        private static LeagueRewardDetail[] EventPageRows(LeagueRewardDetail[] catalog, int requestedPage, string selectedId,
            bool eventOnly, out int page, out int pages)
        {
            pages = Math.Max(1, (catalog.Length + LeagueProgressRewardSource.EventPageSize - 1) / LeagueProgressRewardSource.EventPageSize);
            page = Math.Min(Math.Max(1, requestedPage), pages);
            if (selectedId != null)
            {
                var index = Array.FindIndex(catalog, x => x.EventId == selectedId);
                if (index >= 0) page = index / LeagueProgressRewardSource.EventPageSize + 1;
                if (eventOnly) return index < 0 ? Array.Empty<LeagueRewardDetail>() : new[] { catalog[index] };
            }
            return catalog.Skip((page - 1) * LeagueProgressRewardSource.EventPageSize).Take(LeagueProgressRewardSource.EventPageSize).ToArray();
        }

        private async Task<LeagueRewardsOverview> ReadEventRewardsAsync(LeagueRewardsOverview expected, string selectedId, CancellationToken token,
            bool eventOnly = false, int requestedPage = 0)
        {
            if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            var catalog = LeagueProgressRewardSource.ParseEvents(await ReadMilestoneResource(
                LeagueProgressRewardSource.EventsPath, token).ConfigureAwait(false));
            var page = 0; var pages = 0;
            var requested = requestedPage > 0 ? requestedPage : Math.Max(1, expected.EventPage);
            var rows = catalog == null ? null : EventPageRows(catalog, requested, selectedId, eventOnly, out page, out pages);
            if (rows != null)
            {
                for (var start = 0; start < rows.Length; start += 4)
                {
                    if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
                    var batch = rows.Skip(start).Take(4).ToArray();
                    var values = await Task.WhenAll(batch.Select(row => ReadMilestoneResource(
                        LeagueProgressRewardSource.EventRewardPath(row.EventId, false), token))).ConfigureAwait(false);
                    for (var i = 0; i < batch.Length; i++)
                        batch[i].EventRewardCount = LeagueProgressRewardSource.ParseEventRewardCount(values[i]);
                }
            }
            // Selected preflight does not depend on the unrelated inventory or mission catalog.
            var fresh = eventOnly
                ? new LeagueRewardsOverview { Owner = expected.Owner, Account = expected.Account, Phase = expected.Phase }
                : await ReadBack(expected, token).ConfigureAwait(false);
            if (fresh == null) return null;
            if (rows != null)
            {
                catalog = LeagueProgressRewardSource.ParseEvents(await ReadMilestoneResource(
                    LeagueProgressRewardSource.EventsPath, token).ConfigureAwait(false));
                if (catalog == null) rows = null;
                else
                {
                    var counts = rows.ToDictionary(x => x.EventId, StringComparer.Ordinal);
                    rows = EventPageRows(catalog, requested, selectedId, eventOnly, out page, out pages);
                    foreach (var row in rows)
                        if (counts.TryGetValue(row.EventId, out var before) && before.EventKey == row.EventKey)
                            row.EventRewardCount = before.EventRewardCount;
                }
            }
            if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            EnsureProgressScope(expected);
            fresh.ProgressRewardsLoaded = true;
            fresh.SpendingBlocked = HasPendingSpending(fresh);
            if (rows != null)
            {
                fresh.EventCatalogLoaded = true;
                fresh.EventCatalogCount = catalog.Length;
                fresh.EventPage = page; fresh.EventPageCount = pages;
                foreach (var row in rows)
                {
                    row.Progress = row.EventRewardCount.HasValue ? "待领取 " + row.EventRewardCount.Value + " 项" : null;
                    MarkEventRewardState(row);
                }
                fresh.Available = true;
            }
            fresh.ProgressRewards = rows;
            return fresh;
        }

        private async Task<LeagueLootActionResult> EventDetailsAsync(LeagueRewardsOverview expected, LeagueRewardDetail selected,
            int requestedPage, CancellationToken token)
        {
            if (selected == null || !await ContextAsync(expected, token).ConfigureAwait(false)) return Result("stale");
            var catalog = LeagueProgressRewardSource.ParseEvents(await ReadMilestoneResource(
                LeagueProgressRewardSource.EventsPath, token).ConfigureAwait(false));
            var row = catalog?.SingleOrDefault(x => x.EventId == selected.EventId && x.EventKey == selected.EventKey);
            if (row == null) return Result("stale", await ReadEventRewardsAsync(expected, null, token,
                requestedPage: expected.EventDetailReturnPage > 0 ? expected.EventDetailReturnPage : expected.EventPage).ConfigureAwait(false));
            var paths = new[] { "progress", "items", "bonus-progress", "bonus-items", "xp" };
            var values = await Task.WhenAll(paths.Select(path => ReadMilestoneResource(
                LeagueProgressRewardSource.EventTrackPath(row.EventId, path), token))).ConfigureAwait(false);
            var fresh = await ReadBack(expected, token).ConfigureAwait(false);
            if (fresh == null) return Result("stale");
            catalog = LeagueProgressRewardSource.ParseEvents(await ReadMilestoneResource(
                LeagueProgressRewardSource.EventsPath, token).ConfigureAwait(false));
            if (!await ContextAsync(expected, token).ConfigureAwait(false)) return Result("stale");
            if (catalog?.Any(x => x.EventId == row.EventId && x.EventKey == row.EventKey) != true)
                return Result("stale", await ReadEventRewardsAsync(expected, null, token,
                    requestedPage: expected.EventDetailReturnPage > 0 ? expected.EventDetailReturnPage : expected.EventPage).ConfigureAwait(false));
            var main = LeagueProgressRewardSource.ParseEventTrack(values[1], false, out var mainPartial);
            var bonus = LeagueProgressRewardSource.ParseEventTrack(values[3], true, out var bonusPartial);
            var progress = LeagueProgressRewardSource.ParseEventTrackProgress(values[0]);
            var bonusProgress = LeagueProgressRewardSource.ParseEventTrackProgress(values[2]);
            var xp = LeagueProgressRewardSource.ParseEventTrackXp(values[4]);
            var details = (main ?? Array.Empty<LeagueRewardDetail>()).Concat(bonus ?? Array.Empty<LeagueRewardDetail>()).ToArray();
            var partial = mainPartial || bonusPartial || progress == null ||
                bonus != null && bonus.Length > 0 && bonusProgress == null ||
                values[4] != null && values[4].Length > 0 && xp == null;
            row.Status = partial ? "奖励明细不完整" : "奖励轨道明细";
            if (LeagueEncounterReplayService.SessionMatches(_progressOwner, expected.Owner) && _progressAccount == expected.Account &&
                _pendingEventClaims.ContainsKey(row.EventId)) row.Status += " · 领取结果待核对";
            row.Progress = progress ?? "等级未知";
            row.Reward = string.Join(" · ", new[] { bonusProgress == null ? null : "额外 " + bonusProgress, xp }.Where(x => x != null));
            if (row.Reward.Length == 0) row.Reward = null;
            fresh.EventDetailSource = row;
            fresh.EventDetailReturnPage = Math.Max(1, expected.EventDetailReturnPage > 0 ? expected.EventDetailReturnPage : expected.EventPage);
            fresh.EventCatalogCount = catalog.Length; fresh.EventCatalogLoaded = true; fresh.ProgressRewardsLoaded = true;
            fresh.EventPageCount = Math.Max(1, (details.Length + LeagueProgressRewardSource.EventDetailPageSize - 1) / LeagueProgressRewardSource.EventDetailPageSize);
            fresh.EventPage = Math.Min(Math.Max(1, requestedPage), fresh.EventPageCount);
            fresh.ProgressRewards = new[] { row }.Concat(details.Skip((fresh.EventPage - 1) * LeagueProgressRewardSource.EventDetailPageSize)
                .Take(LeagueProgressRewardSource.EventDetailPageSize)).ToArray();
            fresh.Available = true; fresh.SpendingBlocked = HasPendingSpending(fresh);
            return Result(partial ? "event-details-partial" : "event-details", fresh);
        }

        private async Task<LeagueLootActionResult> EventRewardActionAsync(LeagueRewardsOverview expected, LeagueLootAction action,
            LeagueRewardDetail selected, CancellationToken token)
        {
            var claim = action == LeagueLootAction.EventClaim;
            var inspect = action == LeagueLootAction.EventDetails;
            var direction = action == LeagueLootAction.EventPagePrevious ? -1 : action == LeagueLootAction.EventPageNext ? 1 : 0;
            if (!Current(expected) || (claim ? !expected.CanClaimEvent(selected) : inspect ? !expected.CanInspectEvent(selected) : selected != null) ||
                direction != 0 && !expected.CanPageEvents(direction)) return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(45));
                var ct = deadline.Token;
                try
                {
                    if (inspect || direction != 0 && expected.EventDetailReturnPage > 0)
                        return await EventDetailsAsync(expected, inspect ? selected : expected.EventDetailSource,
                            inspect ? 1 : expected.EventPage + direction, ct).ConfigureAwait(false);
                    var fresh = await ReadEventRewardsAsync(expected, claim ? selected.EventId : null, ct, eventOnly: claim,
                        requestedPage: direction != 0 ? expected.EventPage + direction : expected.EventDetailReturnPage).ConfigureAwait(false);
                    if (fresh == null) return Result("stale");
                    if (!claim) return Result(fresh.ProgressRewards == null ? "event-rewards-unavailable" : "event-rewards", fresh);
                    var row = fresh.ProgressRewards?.SingleOrDefault();
                    var writer = _writer as ILeagueEventRewardWriteApi;
                    if (!fresh.CanClaimEvent(row) || row.EventKey != selected.EventKey || row.EventRewardCount != selected.EventRewardCount ||
                        writer == null || !await ContextAsync(expected, ct).ConfigureAwait(false))
                        return Result("stale", await ReadEventRewardsAsync(expected, selected.EventId, ct).ConfigureAwait(false));
                    ct.ThrowIfCancellationRequested();
                    _pendingEventClaims.Add(row.EventId, row);
                    var response = await writer.TryClaimEventRewardsAsync(row.EventId, expected.Owner, ct).ConfigureAwait(false);
                    var observed = await ReadEventRewardsAsync(expected, row.EventId, ct).ConfigureAwait(false);
                    var after = observed?.ProgressRewards?.SingleOrDefault(x => x.EventId == row.EventId);
                    if (after != null && after.EventKey == row.EventKey)
                    {
                        if (after.EventRewardCount == 0) return Result("event-claim-observed", observed);
                        if (response != null && new[] { 400, 401, 403, 404, 422 }.Contains(response.StatusCode) &&
                            after.EventRewardCount == row.EventRewardCount)
                        {
                            _pendingEventClaims.Remove(row.EventId);
                            MarkEventRewardState(after);
                            return Result("rejected", observed);
                        }
                    }
                    return new LeagueLootActionResult { State = "event-claim-unverified", Rewards = observed,
                        Detail = after != null && after.EventKey == row.EventKey && after.EventRewardCount.HasValue ?
                            "剩余 " + after.EventRewardCount.Value + " 项" : null };
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                { return Result(claim ? "event-claim-unverified" : "event-rewards-unavailable"); }
            }
        }

        private async Task<LeagueRewardsOverview> ReadProgressRewardsAsync(LeagueRewardsOverview expected, bool register, CancellationToken token, int page = 1,
            LeagueRewardDetail inspect = null)
        {
            var fresh = await ReadBack(expected, token).ConfigureAwait(false);
            if (fresh == null) return null;
            EnsureProgressScope(expected);
            fresh.ProgressRewardsLoaded = true;
            fresh.SpendingBlocked = HasPendingSpending(fresh);
            var config = await ReadMilestoneResource(LeagueProgressRewardSource.ConfigPath, token).ConfigureAwait(false);
            var definitions = LeagueProgressRewardSource.ParseDefinitions(config);
            var states = new Dictionary<string, LeagueProgressTrackState>(StringComparer.Ordinal);
            // Bound concurrency and discover track identities exclusively from the official static data.
            for (var i = 0; definitions != null && i < definitions.Length; i += 4)
            {
                if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
                var batch = definitions.Skip(i).Take(4).ToArray();
                var results = await Task.WhenAll(batch.Select(async definition =>
                {
                    if (register)
                        await ReadMilestoneResource(LeagueProgressRewardSource.RegisterPath(definition.Id), token).ConfigureAwait(false);
                    var pair = await Task.WhenAll(
                        ReadMilestoneResource(LeagueProgressRewardSource.CounterPath(definition.Id), token),
                        ReadMilestoneResource(LeagueProgressRewardSource.ItemsPath(definition.Id), token)).ConfigureAwait(false);
                    return LeagueProgressRewardSource.ParseTrack(pair[0], pair[1]);
                })).ConfigureAwait(false);
                for (var j = 0; j < batch.Length; j++) states.Add(batch[j].Id, results[j]);
            }
            var resources = await Task.WhenAll(ReadMilestoneResource(LeagueProgressRewardSource.GrantsPath, token),
                ReadMilestoneResource(LeagueProgressRewardSource.GroupsPath, token)).ConfigureAwait(false);
            if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            var grants = LeagueProgressRewardSource.ParseGrants(resources[0]);
            var groups = LeagueProgressRewardSource.ParseGroups(resources[1]);
            fresh.ProgressGrantStates = grants;
            if (grants != null)
                foreach (var entry in _pendingProgressClaims.ToArray())
                    if (grants.TryGetValue(entry.Key, out var grant) && grant.GroupId == entry.Value && grant.Status != LeagueProgressRewardSource.Pending)
                    {
                        if (!_pendingGrantSelections.TryGetValue(entry.Key, out var selection)) continue;
                        var state = LeagueProgressRewardSource.GenericGrantState(grant, selection);
                        if (state != "grant-fulfilled" && state != "grant-failed") continue;
                        _settledProgressClaims.Add(entry.Key);
                        if (_genericGrantFollowups.TryGetValue(entry.Key, out var followup)) followup.TerminalState = state;
                        _pendingProgressClaims.Remove(entry.Key); _pendingGrantSelections.Remove(entry.Key);
                    }
            var pending = new HashSet<string>(_pendingProgressClaims.Keys, StringComparer.Ordinal);
            var remaining = Math.Max(0, Math.Min(LeagueProgressRewardSource.MaxGroups - pending.Count,
                LeagueProgressRewardSource.MaxObservedGrants - pending.Count - _settledProgressClaims.Count));
            fresh.ProgressRewards = LeagueProgressRewardSource.BuildRows(definitions, states, grants, groups,
                pending, remaining, _settledProgressClaims);
            var knownGroups = new HashSet<string>(states.Values.Where(x => x != null)
                .SelectMany(x => x.Milestones.Select(m => m.GroupId)), StringComparer.Ordinal);
            var tracks = fresh.ProgressRewards ?? Array.Empty<LeagueRewardDetail>();
            pending.UnionWith(_settledProgressClaims);
            var capacity = 500 - tracks.Length;
            var confirmedGroups = LeagueProgressRewardSource.ParseGenericGroups(resources[1]);
            var completeTrackDiscovery = definitions != null && states.Count == definitions.Length && states.Values.All(x => x != null);
            fresh.PendingGenericRecheck = new Dictionary<string, string>(StringComparer.Ordinal);
            if (grants != null)
                foreach (var entry in _genericGrantFollowups.Values.Where(x => x.TerminalState == null))
                    if (grants.TryGetValue(entry.Selection.GrantId, out var grant))
                    {
                        var choice = LeagueProgressRewardSource.ConfirmGenericChoice(grant, knownGroups, confirmedGroups, completeTrackDiscovery);
                        if (choice != null) fresh.PendingGenericRecheck.Add(grant.Id, choice.ChoiceKey);
                    }
            var requestedPage = grants == null ? 1 : Math.Max(1, page);
            var catalog = LeagueProgressRewardSource.BuildGrantCatalog(grants, knownGroups, pending, capacity, out var total,
                confirmedGroups, completeTrackDiscovery, remaining, _genericGrantFollowups, (requestedPage - 1) * capacity);
            if (grants != null)
            {
                fresh.GrantCatalogLoaded = true;
                fresh.GrantCatalogCount = total;
                fresh.GrantPageCount = Math.Max(1, (total + capacity - 1) / capacity);
                fresh.GrantPage = Math.Min(requestedPage, fresh.GrantPageCount);
                if (fresh.GrantPage != requestedPage)
                    catalog = LeagueProgressRewardSource.BuildGrantCatalog(grants, knownGroups, pending, capacity, out total,
                        confirmedGroups, completeTrackDiscovery, remaining, _genericGrantFollowups, (fresh.GrantPage - 1) * capacity);
            }
            fresh.GrantCatalogLimited = grants == null && catalog != null;
            if (catalog != null) fresh.ProgressRewards = tracks.Concat(catalog).ToArray();
            if (inspect != null && fresh.ProgressRewards != null)
            {
                var selected = fresh.ProgressRewards.SingleOrDefault(x => x.GrantInspectId == inspect.GrantInspectId && x.GrantInspectGroup == inspect.GrantInspectGroup);
                if (fresh.CanInspectGeneric(selected))
                {
                    var details = LeagueProgressRewardSource.InspectGrant(resources[0], resources[1], selected.GrantInspectId, selected.GrantInspectGroup, out var limited);
                    fresh.GrantDetailReturnPage = fresh.GrantPage;
                    fresh.GrantPage = fresh.GrantPageCount = 0;
                    fresh.GrantDetailsLoaded = details != null;
                    fresh.GrantDetailsLimited = limited;
                    if (details != null && details.Length > 0 && (_pendingProgressClaims.ContainsKey(selected.GrantInspectId) || _settledProgressClaims.Contains(selected.GrantInspectId)))
                        details[0].Status += " · 领取结果待核对";
                    if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
                    fresh.ProgressRewards = details ?? new[] { new LeagueRewardDetail { Name = selected.Name, Category = "奖励明细",
                        Status = "数据不可用", Progress = "仅供查看" } };
                }
            }
            fresh.Available = fresh.Available || fresh.ProgressRewards != null;
            return fresh;
        }

        private async Task<LeagueLootActionResult> GenericGrantActionAsync(LeagueRewardsOverview expected, LeagueRewardDetail selected,
            IReadOnlyDictionary<int, int> choices, CancellationToken token)
        {
            if (!Current(expected) || !expected.CanClaimGeneric(selected, choices)) return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(45));
                var ct = deadline.Token;
                try
                {
                    var fresh = await ReadProgressRewardsAsync(expected, false, ct, Math.Max(1, expected.GrantPage)).ConfigureAwait(false);
                    var row = fresh?.ProgressRewards?.SingleOrDefault(x => x.GenericChoice?.GrantId == selected.GenericChoice.GrantId);
                    if (fresh == null || !fresh.CanClaimGeneric(row, choices) || row.GenericChoice.ChoiceKey != selected.GenericChoice.ChoiceKey)
                        return Result("stale", fresh);
                    var writer = _writer as ILeagueGenericGrantWriteApi;
                    if (writer == null || !await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale", fresh);
                    var selection = row.GenericChoice.Select(choices);
                    if (_genericGrantFollowups.Count >= LeagueProgressRewardSource.MaxGroups)
                    {
                        var oldest = _genericGrantFollowups.Values.Where(x => x.TerminalState != null).OrderBy(x => x.Order).FirstOrDefault();
                        if (oldest == null) return Result("stale", fresh);
                        _genericGrantFollowups.Remove(oldest.Selection.GrantId);
                    }
                    ct.ThrowIfCancellationRequested();
                    _pendingProgressClaims.Add(selection.GrantId, selection.GroupId);
                    _pendingGrantSelections.Add(selection.GrantId, selection);
                    _genericGrantFollowups.Add(selection.GrantId, new LeagueGenericGrantFollowup
                    { Selection = selection, Title = row.Name, Order = ++_genericGrantOrder });
                    var response = await writer.TrySelectGrantAsync(selection, expected.Owner, ct).ConfigureAwait(false);
                    var observed = await ReadProgressRewardsAsync(expected, false, ct).ConfigureAwait(false);
                    LeagueProgressGrant grant = null;
                    observed?.ProgressGrantStates?.TryGetValue(selection.GrantId, out grant);
                    var state = LeagueProgressRewardSource.GenericGrantState(grant, selection);
                    if (state != null) return Result(state, observed);
                    if (response != null && new[] { 400, 401, 403, 404, 422 }.Contains(response.StatusCode) &&
                        grant != null && grant.GroupId == selection.GroupId && grant.Status == LeagueProgressRewardSource.Pending && grant.SelectedIds?.Length == 0 &&
                        observed.PendingGenericRecheck != null && observed.PendingGenericRecheck.TryGetValue(selection.GrantId, out var fingerprint) &&
                        fingerprint == selection.Fingerprint)
                    {
                        _pendingProgressClaims.Remove(selection.GrantId); _pendingGrantSelections.Remove(selection.GrantId);
                        _genericGrantFollowups.Remove(selection.GrantId);
                        return Result("rejected", await ReadProgressRewardsAsync(expected, false, ct, Math.Max(1, expected.GrantPage)).ConfigureAwait(false));
                    }
                    return Result("grant-unverified", observed);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("grant-unverified"); }
            }
        }

        private async Task<LeagueLootActionResult> ProgressRewardActionAsync(LeagueRewardsOverview expected, LeagueLootAction action,
            LeagueRewardDetail selected, CancellationToken token)
        {
            var claim = action == LeagueLootAction.ProgressClaim;
            var inspect = action == LeagueLootAction.GenericGrantDetails;
            var direction = action == LeagueLootAction.GrantPagePrevious ? -1 : action == LeagueLootAction.GrantPageNext ? 1 : 0;
            if (!Current(expected) || (claim ? !expected.CanClaimProgress(selected) : inspect ? !expected.CanInspectGeneric(selected) : selected != null) ||
                direction != 0 && !expected.CanPageGrants(direction)) return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(45));
                var ct = deadline.Token;
                try
                {
                    var returning = action == LeagueLootAction.ProgressRewards && expected.GrantDetailReturnPage > 0;
                    var page = direction != 0 ? expected.GrantPage + direction : claim || inspect ? Math.Max(1, expected.GrantPage) :
                        returning ? expected.GrantDetailReturnPage : 1;
                    var fresh = await ReadProgressRewardsAsync(expected, !claim && !inspect && !returning && direction == 0, ct, page,
                        inspect ? selected : null).ConfigureAwait(false);
                    if (fresh == null) return Result("stale");
                    if (inspect) return Result(fresh.GrantDetailReturnPage == 0 ? "stale" : !fresh.GrantDetailsLoaded ? "grant-details-unavailable" :
                        fresh.GrantDetailsLimited ? "grant-details-partial" : "grant-details", fresh);
                    if (fresh.ProgressRewards == null) return Result("progress-unavailable", fresh);
                    if (!claim) return Result("progress-rewards", fresh);
                    var row = fresh.ProgressRewards.SingleOrDefault(x => x.ProgressTrackId != null && x.ProgressTrackId == selected.ProgressTrackId);
                    if (!fresh.CanClaimProgress(row) || row.ProgressClaimKey != selected.ProgressClaimKey) return Result("stale", fresh);
                    var writer = _writer as ILeagueProgressRewardWriteApi;
                    if (writer == null || !await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale", fresh);
                    ct.ThrowIfCancellationRequested();
                    var selections = row.ProgressSelections;
                    foreach (var entry in selections)
                    {
                        _pendingProgressClaims.Add(entry.GrantId, entry.GroupId);
                        _pendingGrantSelections.Add(entry.GrantId, entry);
                    }
                    var response = await writer.TryClaimProgressRewardsAsync(selections, expected.Owner, ct).ConfigureAwait(false);
                    var observed = await ReadProgressRewardsAsync(expected, false, ct, page).ConfigureAwait(false);
                    var grants = observed?.ProgressGrantStates;
                    var changed = grants == null ? 0 : selections.Count(entry =>
                    {
                        if (!grants.TryGetValue(entry.GrantId, out var grant)) return false;
                        var state = LeagueProgressRewardSource.GenericGrantState(grant, entry);
                        return state == "grant-submitted" || state == "grant-fulfilled";
                    });
                    // A bulk call can be partially applied. Do not replay unresolved grants after an ambiguous response.
                    if (response != null && new[] { 400, 401, 403, 404, 422 }.Contains(response.StatusCode) &&
                        grants != null && selections.All(entry => grants.TryGetValue(entry.GrantId, out var grant) &&
                            grant.GroupId == entry.GroupId && grant.Status == LeagueProgressRewardSource.Pending && grant.SelectedIds?.Length == 0))
                    {
                        foreach (var entry in selections)
                        {
                            _pendingProgressClaims.Remove(entry.GrantId); _pendingGrantSelections.Remove(entry.GrantId);
                        }
                        return Result("rejected", await ReadProgressRewardsAsync(expected, false, ct, page).ConfigureAwait(false));
                    }
                    return new LeagueLootActionResult
                    {
                        State = changed == selections.Length ? "progress-claim-observed" : "progress-claim-unverified",
                        Rewards = observed, Detail = changed + "/" + selections.Length
                    };
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                { return Result(claim ? "progress-claim-unverified" : inspect ? "grant-details-unavailable" : "progress-unavailable"); }
            }
        }

        private void EnsureMilestoneScope(LeagueRewardsOverview expected)
        {
            if (LeagueEncounterReplayService.SessionMatches(_milestoneOwner, expected.Owner) && _milestoneAccount == expected.Account) return;
            _pendingMilestoneClaims.Clear(); _pendingMilestoneKeys.Clear(); _settledMilestoneClaims.Clear();
            _milestoneOwner = expected.Owner; _milestoneAccount = expected.Account;
        }

        private Task<byte[]> ReadMilestoneResource(string path, CancellationToken token)
        { return LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(path, t), token); }

        private static string MilestoneTierKey(string group, string tier) { return group + "\n" + tier; }

        private void ClearPendingMilestone(string id)
        {
            _pendingMilestoneClaims.Remove(id); _pendingMilestoneKeys.Remove(id);
        }

        private async Task ReadMilestoneGroupStateAsync(LeagueRewardDetail[] rows, CancellationToken token)
        {
            if (rows == null || rows.Length == 0) return;
            var id = rows[0].MilestoneGroup;
            var counter = await ReadMilestoneResource(LeagueRewardsOverviewService.MilestoneGroupPath + id + "/counter", token).ConfigureAwait(false);
            if (!LeagueRewardsOverviewService.ApplyMilestoneCounter(rows, counter, false)) return;
            if (_pendingMilestoneClaims.TryGetValue(id, out var pending))
            {
                var receipt = await ReadMilestoneResource(LeagueRewardsOverviewService.MilestoneGroupPath + id + "/claimProgress", token).ConfigureAwait(false);
                if (LeagueRewardsOverviewService.ConfirmsMilestoneReceipt(receipt, pending) &&
                    _pendingMilestoneKeys.TryGetValue(id, out var key) &&
                    LeagueRewardsOverviewService.MilestoneSelectionKey(rows, pending) == key &&
                    pending.All(x => rows.Any(y => y.MilestoneId == x && !y.MilestoneReady && y.Status == "已领取")))
                {
                    foreach (var tier in pending) _settledMilestoneClaims.Add(MilestoneTierKey(id, tier));
                    ClearPendingMilestone(id);
                }
            }
            var ready = rows.Where(x => x.MilestoneReady).ToArray();
            var blocked = _pendingMilestoneClaims.ContainsKey(id) ||
                ready.Any(x => _settledMilestoneClaims.Contains(MilestoneTierKey(id, x.MilestoneId))) ||
                _pendingMilestoneClaims.Count >= 128 ||
                _settledMilestoneClaims.Count + _pendingMilestoneClaims.Values.Sum(x => x.Length) + ready.Length > MaxMilestoneClaimHistory;
            if (blocked)
            {
                foreach (var row in ready) row.Status = "领取结果待核对";
                return;
            }
            var claimKey = LeagueRewardsOverviewService.MilestoneReadyKey(rows);
            foreach (var row in ready)
            {
                row.MilestoneClaimKey = claimKey;
                row.MilestoneClaimCount = claimKey == null ? 0 : ready.Length;
                if (claimKey == null) row.Status = "奖励明细待核对";
            }
        }

        private static void ProjectMilestonePage(LeagueRewardsOverview fresh, LeagueRewardDetail[] rows, int page)
        {
            if (rows == null) { fresh.Milestones = null; return; }
            const int size = 500;
            fresh.MilestonePageCount = Math.Max(1, (rows.Length + size - 1) / size);
            fresh.MilestonePage = Math.Max(1, Math.Min(page, fresh.MilestonePageCount));
            fresh.Milestones = rows.Skip((fresh.MilestonePage - 1) * size).Take(size).ToArray();
        }

        private async Task<LeagueRewardsOverview> ReadMilestoneCatalogAsync(LeagueRewardsOverview expected, CancellationToken token,
            int page = 1, string item = null, string group = null, int rootPage = 0, bool afterWrite = false)
        {
            var fresh = await ReadBack(expected, token).ConfigureAwait(false);
            if (fresh == null) return null;
            EnsureMilestoneScope(expected);
            fresh.MilestonesLoaded = true;
            fresh.MilestoneRootPage = rootPage;
            fresh.MilestoneItemSource = item;
            fresh.MilestoneGroupSource = group;
            LeagueRewardDetail[] rows = null;
            string[] knownItems = null;
            if (item == null && group == null)
            {
                var bytes = await ReadMilestoneResource(LeagueRewardsOverviewService.MilestonesPath, token).ConfigureAwait(false);
                var directory = LeagueRewardsOverviewService.ParseMilestoneDirectory(bytes);
                var limited = false;
                var tiers = directory != null && directory.Length <= 8
                    ? LeagueRewardsOverviewService.ParseMilestones(bytes, out limited) : null;
                if (tiers != null && !limited && directory != null && directory.Length <= 8)
                {
                    rows = tiers;
                    fresh.MilestoneAuthorityRows = tiers;
                    foreach (var entry in tiers.GroupBy(x => x.MilestoneGroup, StringComparer.Ordinal))
                        await ReadMilestoneGroupStateAsync(entry.ToArray(), token).ConfigureAwait(false);
                }
                else if (directory != null)
                {
                    rows = directory; fresh.MilestoneDirectoryKind = 1;
                }
                else
                {
                    var items = knownItems = LeagueRewardsOverviewService.ParseMilestoneItems(await ReadMilestoneResource(
                        LeagueRewardsOverviewService.MilestoneItemsPath, token).ConfigureAwait(false));
                    if (items != null && items.Length == 1)
                    {
                        // The original client follows the recipe's first associated group.
                        item = items[0]; fresh.MilestoneItemSource = item; fresh.MilestoneRootPage = 1;
                    }
                    else if (items != null)
                    {
                        fresh.MilestoneDirectoryKind = 2;
                        rows = items.OrderBy(x => x, StringComparer.Ordinal).Select(id => new LeagueRewardDetail {
                            Name = fresh.LootNames != null && fresh.LootNames.TryGetValue(id, out var name) ? name : id,
                            Category = "里程碑物品", Status = "查看奖励组", MilestoneItemId = id }).ToArray();
                    }
                }
            }
            if (item != null && !afterWrite)
            {
                if (!LeagueLobbyRoomService.SafeSegment(item)) return null;
                var items = knownItems ?? LeagueRewardsOverviewService.ParseMilestoneItems(await ReadMilestoneResource(
                    LeagueRewardsOverviewService.MilestoneItemsPath, token).ConfigureAwait(false));
                if (items == null || !items.Contains(item)) return null;
                var ids = LeagueRewardsOverviewService.ParseRecipeMilestoneIds(await ReadMilestoneResource(
                    LeagueRewardsOverviewService.RecipePath + item, token).ConfigureAwait(false));
                if (ids != null)
                {
                    if (group != null && !ids.Contains(group)) return null;
                    if (group == null && ids.Length == 1) group = ids[0];
                    if (group == null)
                    {
                        fresh.MilestoneDirectoryKind = 1;
                        rows = ids.OrderBy(x => x, StringComparer.Ordinal).Select(id => new LeagueRewardDetail {
                            Name = "奖励组 " + id, Category = "里程碑奖励组", Status = "查看明细", MilestoneGroup = id }).ToArray();
                    }
                }
                else if (group != null) return null;
            }
            else if (group != null && !afterWrite)
            {
                var directory = LeagueRewardsOverviewService.ParseMilestoneDirectory(await ReadMilestoneResource(
                    LeagueRewardsOverviewService.MilestonesPath, token).ConfigureAwait(false));
                if (directory == null || !directory.Any(x => x.MilestoneGroup == group)) return null;
            }
            if (group != null)
            {
                if (!LeagueLobbyRoomService.SafeSegment(group)) return null;
                fresh.MilestoneGroupSource = group;
                fresh.MilestoneDirectoryKind = 0;
                rows = LeagueRewardsOverviewService.ParseMilestoneGroup(await ReadMilestoneResource(
                    LeagueRewardsOverviewService.MilestoneGroupPath + group, token).ConfigureAwait(false), group);
                fresh.MilestoneAuthorityRows = rows;
                if (rows != null) await ReadMilestoneGroupStateAsync(rows, token).ConfigureAwait(false);
            }
            if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            ProjectMilestonePage(fresh, rows, page);
            fresh.Available |= rows != null;
            fresh.SpendingBlocked = HasPendingSpending(fresh);
            return fresh;
        }

        private async Task<LeagueLootActionResult> MilestoneActionAsync(LeagueRewardsOverview expected, LeagueLootAction action,
            LeagueRewardDetail selected, CancellationToken token)
        {
            var claim = action == LeagueLootAction.MilestoneClaim;
            var inspect = action == LeagueLootAction.MilestoneInspect;
            var direction = action == LeagueLootAction.MilestonePagePrevious ? -1 : action == LeagueLootAction.MilestonePageNext ? 1 : 0;
            if (!Current(expected) || (claim ? !expected.CanClaimMilestone(selected) : inspect ? !expected.CanInspectMilestone(selected) : selected != null) ||
                direction != 0 && !expected.CanPageMilestones(direction)) return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(25));
                var ct = deadline.Token;
                try
                {
                    var item = claim || inspect || direction != 0 ? expected.MilestoneItemSource : null;
                    var group = claim ? selected.MilestoneGroup : direction != 0 ? expected.MilestoneGroupSource : null;
                    var page = direction != 0 ? expected.MilestonePage + direction : claim && expected.MilestoneGroupSource != null ? expected.MilestonePage :
                        action == LeagueLootAction.Milestones ? Math.Max(1, expected.MilestoneRootPage) : 1;
                    var rootPage = claim || inspect ? expected.MilestoneRootPage > 0 ? expected.MilestoneRootPage : Math.Max(1, expected.MilestonePage) :
                        direction != 0 ? expected.MilestoneRootPage : 0;
                    if (inspect)
                    {
                        if (expected.MilestoneDirectoryKind == 2) item = selected.MilestoneItemId;
                        else group = selected.MilestoneGroup;
                    }
                    var fresh = await ReadMilestoneCatalogAsync(expected, ct, page, item, group, rootPage).ConfigureAwait(false);
                    if (fresh == null) return Result("stale");
                    if (!claim) return Result(fresh.Milestones == null ? "milestones-unavailable" : "milestones", fresh);
                    var row = fresh.Milestones?.SingleOrDefault(x => x.MilestoneGroup == selected.MilestoneGroup && x.MilestoneId == selected.MilestoneId);
                    if (!fresh.CanClaimMilestone(row) || row.MilestoneClaimKey != selected.MilestoneClaimKey) return Result("stale", fresh);
                    var id = row.MilestoneGroup;
                    var ids = fresh.MilestoneAuthorityRows.Where(x => x.MilestoneGroup == id && x.MilestoneReady).Select(x => x.MilestoneId).ToArray();
                    if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale");
                    ct.ThrowIfCancellationRequested();
                    _pendingMilestoneClaims.Add(id, ids);
                    _pendingMilestoneKeys.Add(id, row.MilestoneClaimKey);
                    var response = await _writer.TryApplyLootAsync(action, id, expected.Owner, ct).ConfigureAwait(false);
                    if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("milestone-unverified");
                    if (ExplicitLootRejection(response))
                    {
                        var observed = await ReadMilestoneCatalogAsync(expected, ct, page, item, id, rootPage, true).ConfigureAwait(false);
                        if (observed != null && !_pendingMilestoneClaims.ContainsKey(id)) return Result("milestone-claimed", observed);
                        var current = await ReadMilestoneCatalogAsync(expected, ct, page, item, id, rootPage).ConfigureAwait(false);
                        if (current != null && !_pendingMilestoneClaims.ContainsKey(id)) return Result("milestone-claimed", current);
                        var receipt = await ReadMilestoneResource(LeagueRewardsOverviewService.MilestoneGroupPath + id + "/claimProgress", ct).ConfigureAwait(false);
                        if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("milestone-unverified");
                        if (current?.MilestoneAuthorityRows != null &&
                            LeagueRewardsOverviewService.MilestoneReadyKey(current.MilestoneAuthorityRows) == row.MilestoneClaimKey &&
                            !LeagueRewardsOverviewService.ConfirmsMilestoneReceipt(receipt, ids))
                        {
                            ClearPendingMilestone(id);
                            return Result("rejected", await ReadMilestoneCatalogAsync(expected, ct, page, item, id, rootPage).ConfigureAwait(false));
                        }
                        return Result("milestone-unverified", current);
                    }
                    // The FE observes claimProgress; use bounded on-demand reads of the exact group.
                    for (var attempt = 0; attempt < 4; attempt++)
                    {
                        if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("milestone-unverified");
                        var receipt = await ReadMilestoneResource(LeagueRewardsOverviewService.MilestoneGroupPath + id + "/claimProgress", ct).ConfigureAwait(false);
                        if (LeagueRewardsOverviewService.ConfirmsMilestoneReceipt(receipt, ids))
                        {
                            var observed = await ReadMilestoneCatalogAsync(expected, ct, page, item, id, rootPage, true).ConfigureAwait(false);
                            if (observed != null && !_pendingMilestoneClaims.ContainsKey(id))
                                return Result("milestone-claimed", observed);
                        }
                        if (attempt < 3) await Task.Delay(350, ct).ConfigureAwait(false);
                    }
                    return Result("milestone-unverified", await ReadMilestoneCatalogAsync(expected, ct, page, item, id, rootPage, true).ConfigureAwait(false));
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                { return Result(claim ? "milestone-unverified" : "milestones-unavailable"); }
            }
        }

        private bool HasPendingSpending(LeagueRewardsOverview snapshot)
        {
            return StorePending(snapshot) || (_craftExpected != null && _craftAccount == snapshot.Account &&
                LeagueEncounterReplayService.SessionMatches(_craftOwner, snapshot.Owner)) ||
                (_redeemPending != null && _redeemAccount == snapshot.Account &&
                LeagueEncounterReplayService.SessionMatches(_redeemOwner, snapshot.Owner));
        }

        internal void MarkSpendingState(LeagueRewardsOverview snapshot)
        {
            if (snapshot == null || !snapshot.CanRefresh) return;
            // Ordinary insight reads must not reconcile a transaction from a potentially older snapshot.
            // Do not wait behind a write on the ordinary read path.
            if (!_gate.Wait(0)) { snapshot.SpendingBlocked = true; snapshot.LootMarkCapacity = 0; return; }
            try
            {
                snapshot.SpendingBlocked = HasPendingSpending(snapshot);
                MarkLootState(snapshot);
            }
            finally { _gate.Release(); }
        }

        private bool ReconcileSpending(LeagueRewardsOverview expected, LeagueRewardsOverview observed)
        {
            var craft = ReconcileCraft(expected, observed);
            if (_redeemPending != null && (!LeagueEncounterReplayService.SessionMatches(_redeemOwner, expected.Owner) ||
                _redeemAccount != expected.Account || RedeemObserved(_redeemPending, observed))) ClearRedeem();
            return craft && _redeemPending == null && !StorePending(expected);
        }
        private void ClearRedeem() { _redeemPending = null; _redeemOwner = null; _redeemAccount = null; }
        private static bool ExplicitLootRejection(LeagueClientWriteResponse response)
        { return response != null && new[] { 400, 401, 403, 404, 422 }.Contains(response.StatusCode); }

        private static bool SameRedeemBefore(LeagueRewardDetail before, LeagueRewardsOverview observed)
        {
            var row = Find(observed, before.LootId);
            return row != null && SameLootMark(row, before) && before.SameRedeemItem(row) &&
                before.Ownership == row.Ownership && before.RedeemStatus == row.RedeemStatus && before.IsRental == row.IsRental &&
                before.UpgradeCost == row.UpgradeCost && observed.AmbiguousLootNames != null && !observed.AmbiguousLootNames.Contains(row.LootName);
        }

        private static bool RedeemObserved(LeagueRewardDetail before, LeagueRewardsOverview observed)
        {
            LeagueRewardDetail row;
            return observed?.LootCounts != null && observed.LootRows != null &&
                observed.AmbiguousLootNames != null && !observed.AmbiguousLootNames.Contains(before.LootName) &&
                observed.LootRows.TryGetValue(before.LootId, out row) && before.SameRedeemItem(row) &&
                row.Count == before.Count - 1 &&
                (before.IsRental == true ? row.RedeemStatus == "ALREADY_RENTED" :
                    row.Ownership == "OWNED" && row.RedeemStatus == "ALREADY_OWNED");
        }
        private async Task<LeagueLootActionResult> LootPageAsync(LeagueRewardsOverview expected, int direction, CancellationToken token)
        {
            if (!Current(expected) || !expected.CanPageLoot(direction)) return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(15));
                try
                {
                    var fresh = await ReadBack(expected, deadline.Token).ConfigureAwait(false);
                    if (fresh == null) return Result("stale");
                    if (!fresh.LootAvailable) return Result("loot-page-unavailable", fresh);
                    LeagueRewardsOverviewService.ProjectLootPage(fresh, expected.LootPage + direction);
                    fresh.SpendingBlocked = !ReconcileSpending(expected, fresh);
                    return Result("loot-page", fresh);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("loot-page-unavailable"); }
            }
        }

        private async Task<LeagueLootActionResult> RedeemAsync(LeagueRewardsOverview expected, LeagueRewardDetail selected, CancellationToken token)
        {
            if (!Current(expected) || !expected.CanRedeem(selected)) return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(15));
                var ct = deadline.Token;
                try
                {
                    var fresh = await ReadBack(expected, ct).ConfigureAwait(false);
                    if (fresh == null) return Result("stale");
                    fresh.SpendingBlocked = !ReconcileSpending(expected, fresh);
                    if (fresh.SpendingBlocked) return Result("redeem-unverified", fresh);
                    LeagueRewardDetail row = null;
                    fresh.LootRows?.TryGetValue(selected.LootId, out row);
                    if (!fresh.RedeemEligible(row) || !selected.SameRedeemItem(row) || selected.Count != row.Count ||
                        selected.Ownership != row.Ownership || selected.IsRental != row.IsRental ||
                        selected.RedeemStatus != row.RedeemStatus || !await ContextAsync(expected, ct).ConfigureAwait(false))
                        return Result("stale", fresh);
                    if (row.RentalRedeemable)
                    {
                        var menu = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(
                            LeagueRewardsOverviewService.PlayerLootPath + "/" + row.LootId + "/context-menu", t), ct).ConfigureAwait(false);
                        if (!LeagueRewardsOverviewService.HasRentalAction(menu)) return Result("rent-unavailable", fresh);
                        if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale");
                    }
                    ct.ThrowIfCancellationRequested();
                    _redeemOwner = expected.Owner; _redeemAccount = expected.Account; _redeemPending = row;
                    var response = await _writer.TryApplyLootAsync(LeagueLootAction.Redeem, row.LootName, expected.Owner, ct).ConfigureAwait(false);
                    var observed = await ReadBack(expected, ct).ConfigureAwait(false);
                    if (ExplicitLootRejection(response) && SameRedeemBefore(row, observed))
                    {
                        ClearRedeem();
                        observed.SpendingBlocked = !ReconcileSpending(expected, observed);
                        return Result("rejected", observed);
                    }
                    if (!RedeemObserved(row, observed))
                    {
                        if (observed != null) observed.SpendingBlocked = true;
                        return Result("redeem-unverified", observed);
                    }
                    ClearRedeem();
                    var confirmed = response != null && response.StatusCode >= 200 && response.StatusCode < 300 &&
                        LeagueRewardsOverviewService.ConfirmsRedeemDelta(response.Body, row);
                    return Result(row.IsRental == true ? confirmed ? "rented" : "rent-observed" :
                        confirmed ? "redeemed" : "redeem-observed", observed);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result("redeem-unverified"); }
            }
        }

        private bool ReconcileCraft(LeagueRewardsOverview expected, LeagueRewardsOverview observed)
        {
            if (_craftExpected == null) return true;
            if (!LeagueEncounterReplayService.SessionMatches(_craftOwner, expected.Owner) || _craftAccount != expected.Account ||
                !_craftNeedsReceipt && MatchesCraftCounts(observed))
            { ClearCraft(); return true; }
            return false;
        }
        private void ClearCraft() { _craftOwner = null; _craftAccount = null; _craftExpected = null; _craftNeedsReceipt = false; _craftWalletMode = null; }

        private bool MatchesCraftCounts(LeagueRewardsOverview observed)
        {
            return observed != null && _craftExpected != null &&
                (!_craftExpected.ContainsKey(LeagueRewardsOverviewService.BlueCurrencyId) || observed.BlueWalletMode == _craftWalletMode) &&
                MatchesCounts(observed, _craftExpected);
        }

        private static long Count(LeagueRewardsOverview data, string id)
        {
            long count;
            return data.LootCounts.TryGetValue(id, out count) ? count : 0;
        }
        private static bool MatchesCounts(LeagueRewardsOverview data, Dictionary<string, long> expected)
        {
            return data != null && data.LootCounts != null && expected != null &&
                expected.All(x => Count(data, x.Key) == x.Value);
        }

        private static bool SameCraftBalance(LeagueRewardsOverview before, LeagueRewardsOverview after, string id)
        {
            if (Count(before, id) != Count(after, id)) return false;
            var first = Find(before, id); var second = Find(after, id);
            if (first == null || second == null) return first == null && second == null;
            return SameLootMark(first, second) && first.Ownership == second.Ownership && first.RedeemStatus == second.RedeemStatus &&
                first.StoreItemId == second.StoreItemId && first.IsRental == second.IsRental;
        }

        private static bool UnchangedCraftInventory(LeagueRewardsOverview before, LeagueRewardsOverview after)
        {
            if (before?.LootCounts == null || after?.LootCounts == null || before.LootRows == null || after.LootRows == null ||
                before.BlueWalletMode != after.BlueWalletMode) return false;
            // A rejected random craft may have produced an unexpected item; compare the entire positive inventory.
            var ids = before.LootCounts.Where(x => x.Value > 0).Select(x => x.Key)
                .Union(after.LootCounts.Where(x => x.Value > 0).Select(x => x.Key), StringComparer.Ordinal);
            return ids.All(id => SameCraftBalance(before, after, id));
        }

        private async Task<LeagueLootActionResult> MassDisenchantAsync(LeagueRewardsOverview expected, LeagueLootAction action,
            LeagueRewardDetail selected, int recipeIndex, int repeat, CancellationToken token, IReadOnlyDictionary<int, int> massSelection)
        {
            var preview = action == LeagueLootAction.MassPreview;
            if (!Current(expected) || selected != null || (preview ? recipeIndex != 0 || repeat != 0 :
                repeat != 1 || !expected.CanCraft(recipeIndex, repeat) || !expected.Recipes[recipeIndex - 1].IsMass))
                return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(15));
                var ct = deadline.Token;
                try
                {
                    var fresh = await ReadBack(expected, ct, true).ConfigureAwait(false);
                    if (fresh == null || fresh.LootCounts == null) return Result("mass-unavailable", fresh);
                    var config = await ReadMilestoneResource(LeagueRewardsOverviewService.MassConfigPath, ct).ConfigureAwait(false);
                    var recipes = await ReadMilestoneResource(LeagueRewardsOverviewService.MassRecipesPath, ct).ConfigureAwait(false);
                    var categories = await ReadMilestoneResource(LeagueRewardsOverviewService.MassCategoriesPath, ct).ConfigureAwait(false);
                    fresh.Recipes = LeagueRewardsOverviewService.ParseMassPlans(config, recipes, categories, fresh);
                    fresh.RecipeSource = LeagueRewardsOverviewService.MassSource;
                    if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale");
                    fresh.SpendingBlocked = !ReconcileSpending(expected, fresh);
                    if (fresh.Recipes == null) return Result("mass-unavailable", fresh);
                    if (fresh.SpendingBlocked) return Result("craft-unverified", fresh);
                    if (preview) return Result("mass-preview", fresh);
                    var chosen = expected.Recipes[recipeIndex - 1];
                    var current = fresh.Recipes.SingleOrDefault(x => x.Id == chosen.Id);
                    if (current == null || !chosen.SameMassCatalog(current) || current.MaxRepeat != 1) return Result("stale", fresh);
                    if (massSelection != null)
                    {
                        chosen = LeagueRewardsOverviewService.SelectMassPlan(chosen, expected, massSelection);
                        current = LeagueRewardsOverviewService.SelectMassPlan(current, fresh, massSelection);
                    }
                    if (chosen == null || current == null || !chosen.SameRecipe(current)) return Result("stale", fresh);
                    var ids = current.Inputs.Keys.Concat(current.Outputs.Keys).Distinct(StringComparer.Ordinal).ToArray();
                    if (expected.LootCounts == null || expected.BlueWalletMode != fresh.BlueWalletMode ||
                        ids.Any(id => !SameCraftBalance(expected, fresh, id))) return Result("stale", fresh);
                    var writer = _writer as ILeagueMassDisenchantWriteApi;
                    if (writer == null || !await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale", fresh);
                    var after = ids.ToDictionary(id => id, id => Count(fresh, id), StringComparer.Ordinal);
                    foreach (var pair in current.Inputs) after[pair.Key] -= pair.Value;
                    foreach (var pair in current.Outputs) after[pair.Key] += pair.Value;
                    if (after.Any(x => x.Value < 0 || x.Value > int.MaxValue)) return Result("stale", fresh);
                    ct.ThrowIfCancellationRequested();
                    _craftOwner = expected.Owner; _craftAccount = expected.Account; _craftExpected = after; _craftWalletMode = fresh.BlueWalletMode;
                    var response = await writer.TryMassDisenchantAsync(current, expected.Owner, ct).ConfigureAwait(false);
                    if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("craft-unverified");
                    var observed = await ReadBack(expected, ct, true).ConfigureAwait(false);
                    if (ExplicitLootRejection(response) && UnchangedCraftInventory(fresh, observed))
                    {
                        ClearCraft();
                        observed.SpendingBlocked = !ReconcileSpending(expected, observed);
                        return Result("rejected", observed);
                    }
                    if (!MatchesCraftCounts(observed))
                    {
                        if (observed != null) observed.SpendingBlocked = true;
                        return Result("craft-unverified", observed);
                    }
                    ClearCraft();
                    return Result(response != null && response.StatusCode >= 200 && response.StatusCode < 300 &&
                        LeagueRewardsOverviewService.ConfirmsMassCurrency(response.Body, current) ? "mass-confirmed" : "mass-observed", observed);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                { return Result(preview ? "mass-unavailable" : "craft-unverified"); }
            }
        }

        private async Task<LeagueLootActionResult> RecipeActionAsync(LeagueRewardsOverview expected, LeagueLootAction action,
            LeagueRewardDetail selected, int recipeIndex, int repeat, CancellationToken token, IReadOnlyDictionary<int, int> selection)
        {
            var direction = action == LeagueLootAction.RecipePagePrevious ? -1 : action == LeagueLootAction.RecipePageNext ? 1 : 0;
            var read = action == LeagueLootAction.Recipes || direction != 0;
            if (!Current(expected) || (action == LeagueLootAction.Recipes ?
                !expected.CanInspectRecipe(selected) || recipeIndex != 0 || repeat != 0 :
                direction != 0 ? selected != null || recipeIndex != 0 || repeat != 0 || !expected.CanPageRecipes(direction) :
                selected != null || !expected.CanCraft(recipeIndex, repeat))) return Result("stale");
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(15));
                var ct = deadline.Token;
                try
                {
                    var source = action == LeagueLootAction.Recipes ? selected.LootId : expected.RecipeSource;
                    if (!LeagueLobbyRoomService.SafeSegment(source)) return Result("stale");
                    var fresh = await ReadBack(expected, ct, true).ConfigureAwait(false);
                    if (fresh == null || fresh.LootCounts == null) return Result("recipe-unavailable", fresh);
                    var originalSource = action == LeagueLootAction.Recipes ? selected : Find(expected, source);
                    var currentSource = Find(fresh, source);
                    if (!SameLootMark(currentSource, originalSource))
                    {
                        fresh.SpendingBlocked = !ReconcileSpending(expected, fresh);
                        return Result(fresh.SpendingBlocked ? "craft-unverified" : "stale", fresh);
                    }
                    var bytes = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(
                        LeagueRewardsOverviewService.RecipePath + source, t), ct).ConfigureAwait(false);
                    var page = action == LeagueLootAction.Recipes ? 1 : Math.Max(1, expected.RecipePage + direction);
                    fresh.Recipes = LeagueRewardsOverviewService.ParseRecipePage(bytes, fresh, source, page, out var limited,
                        out var actualPage, out var pageCount);
                    fresh.RecipePage = actualPage; fresh.RecipePageCount = pageCount;
                    fresh.RecipeSource = source; fresh.RecipeDetailsLimited = limited;
                    if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale");
                    fresh.SpendingBlocked = !ReconcileSpending(expected, fresh);
                    if (fresh.Recipes == null) return Result("recipe-unavailable", fresh);
                    if (fresh.SpendingBlocked)
                    {
                        foreach (var item in fresh.Recipes) item.MaxRepeat = 0;
                        return Result("craft-unverified", fresh);
                    }
                    if (read) return Result("recipes", fresh);
                    var recipe = expected.Recipes[recipeIndex - 1];
                    var current = fresh.Recipes.SingleOrDefault(x => x.Id == recipe.Id);
                    if (current == null || current.HasSlotPicker != recipe.HasSlotPicker) return Result("stale", fresh);
                    if (recipe.HasSlotPicker)
                    {
                        recipe = LeagueRewardsOverviewService.SelectSlotPlan(recipe, expected, selection);
                        current = LeagueRewardsOverviewService.SelectSlotPlan(current, fresh, selection);
                    }
                    else if (selection != null) return Result("stale", fresh);
                    if (recipe == null || current == null || !recipe.SameRecipe(current) ||
                        !recipe.AcceptsRepeat(repeat) || !current.AcceptsRepeat(repeat)) return Result("stale", fresh);
                    var ids = recipe.Inputs.Keys.Concat(recipe.Outputs.Keys).Distinct(StringComparer.Ordinal).ToArray();
                    if (expected.BlueWalletMode != fresh.BlueWalletMode ||
                        ids.Any(id => !SameCraftBalance(expected, fresh, id))) return Result("stale", fresh);
                    var writer = _writer as ILeagueLootCraftWriteApi;
                    if (writer == null) return Result("stale", fresh);
                    var afterCounts = ids.ToDictionary(id => id, id => Count(fresh, id), StringComparer.Ordinal);
                    foreach (var pair in recipe.Inputs) afterCounts[pair.Key] -= pair.Value * repeat;
                    foreach (var pair in recipe.Outputs) afterCounts[pair.Key] += pair.Value * repeat;
                    if (afterCounts.Any(x => x.Value < 0 || x.Value > int.MaxValue)) return Result("stale", fresh);
                    if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("stale", fresh);
                    ct.ThrowIfCancellationRequested();
                    _craftOwner = expected.Owner; _craftAccount = expected.Account; _craftExpected = afterCounts; _craftWalletMode = fresh.BlueWalletMode;
                    _craftNeedsReceipt = current.ReceiptDriven;
                    var response = await writer.TryCraftLootAsync(current, repeat, expected.Owner, ct).ConfigureAwait(false);
                    if (!await ContextAsync(expected, ct).ConfigureAwait(false)) return Result("craft-unverified");
                    if (ExplicitLootRejection(response))
                    {
                        var rejectedReadback = await ReadBack(expected, ct, true).ConfigureAwait(false);
                        if (UnchangedCraftInventory(fresh, rejectedReadback))
                        {
                            ClearCraft();
                            rejectedReadback.SpendingBlocked = !ReconcileSpending(expected, rejectedReadback);
                            return Result("rejected", rejectedReadback);
                        }
                        if (!current.ReceiptDriven && MatchesCraftCounts(rejectedReadback))
                        {
                            ClearCraft();
                            return Result("craft-observed", rejectedReadback);
                        }
                        if (rejectedReadback != null) rejectedReadback.SpendingBlocked = true;
                        return Result(current.ReceiptDriven ? "craft-receipt-unverified" : "craft-unverified", rejectedReadback);
                    }
                    if (current.ReceiptDriven)
                    {
                        // A successful input decrement is not enough for random or auto-redeemed results.
                        Dictionary<string, long> gained;
                        string detail = null;
                        if (response != null && response.StatusCode >= 200 && response.StatusCode < 300 &&
                            LeagueRewardsOverviewService.TryReadCraftReceipt(response.Body, current, repeat, out gained, out detail))
                        {
                            var totals = new Dictionary<string, long>(afterCounts, StringComparer.Ordinal);
                            foreach (var pair in gained)
                            {
                                long before;
                                if (!totals.TryGetValue(pair.Key, out before)) before = Count(fresh, pair.Key);
                                totals[pair.Key] = before + pair.Value;
                            }
                            if (totals.All(x => x.Value >= 0 && x.Value <= int.MaxValue))
                            { _craftExpected = totals; _craftNeedsReceipt = false; }
                        }
                        var result = await ReadBack(expected, ct, true).ConfigureAwait(false);
                        if (!_craftNeedsReceipt && MatchesCraftCounts(result))
                        {
                            ClearCraft();
                            return new LeagueLootActionResult { State = "craft-receipt", Rewards = result, Detail = detail };
                        }
                        if (result != null) result.SpendingBlocked = true;
                        return new LeagueLootActionResult { State = "craft-receipt-unverified", Rewards = result, Detail = detail };
                    }
                    var observed = await ReadBack(expected, ct, true).ConfigureAwait(false);
                    if (!MatchesCraftCounts(observed))
                    {
                        if (observed != null) observed.SpendingBlocked = true;
                        return Result("craft-unverified", observed);
                    }
                    ClearCraft();
                    return Result(response != null && response.StatusCode >= 200 && response.StatusCode < 300 ?
                        "crafted" : "craft-observed", observed);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Result(read ? "recipe-unavailable" : "craft-unverified"); }
            }
        }

        private static LeagueRewardDetail Find(LeagueRewardsOverview data, string id)
        {
            LeagueRewardDetail row;
            return data?.LootCounts != null && data.LootRows != null && id != null &&
                data.LootRows.TryGetValue(id, out row) ? row : null;
        }
        private async Task<LeagueRewardsOverview> ReadBack(LeagueRewardsOverview expected, CancellationToken token, bool readWallet = false)
        {
            if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            var result = await _overview.ReadAsync(token).ConfigureAwait(false);
            if (readWallet || _craftExpected != null && _craftExpected.ContainsKey(LeagueRewardsOverviewService.BlueCurrencyId) &&
                _craftAccount == expected.Account && LeagueEncounterReplayService.SessionMatches(_craftOwner, expected.Owner))
            {
                var config = await ReadMilestoneResource(LeagueRewardsOverviewService.CurrencyConfigurationPath, token).ConfigureAwait(false);
                result.BlueWalletMode = LeagueRewardsOverviewService.ReadBlueWalletMode(config);
                if (config != null && config.Length > 0 && !result.BlueWalletMode.HasValue)
                {
                    result.WalletBalanceUnavailable = true;
                    result.LootCounts = null; result.LootKinds = null; result.LootUnits = null;
                }
                else if (result.BlueWalletMode == true)
                {
                    var wallet = await ReadMilestoneResource(LeagueRewardsOverviewService.BlueWalletPath, token).ConfigureAwait(false);
                    if (!LeagueRewardsOverviewService.ApplyBlueWallet(result, wallet))
                    {
                        result.WalletBalanceUnavailable = true;
                        result.LootCounts = null; result.LootKinds = null; result.LootUnits = null;
                    }
                }
            }
            if (_redeemPending != null && _redeemAccount == expected.Account &&
                LeagueEncounterReplayService.SessionMatches(_redeemOwner, expected.Owner) &&
                result.LootCounts != null && result.LootRows != null && !result.LootRows.ContainsKey(_redeemPending.LootId))
            {
                var bytes = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(
                    LeagueRewardsOverviewService.PlayerLootPath + "/" + _redeemPending.LootId, t), token).ConfigureAwait(false);
                var row = LeagueRewardsOverviewService.ParseLootItem(bytes);
                if (row != null && row.Count == 0 && _redeemPending.SameRedeemItem(row) &&
                    !result.LootRows.Values.Any(x => x.LootName == row.LootName))
                    result.LootRows.Add(row.LootId, row);
            }
            if (!await ContextAsync(expected, token).ConfigureAwait(false)) return null;
            result.Owner = expected.Owner; result.Account = expected.Account; result.Phase = expected.Phase;
            ReconcilePending(expected, result);
            MarkLootState(result);
            LeagueRewardsOverviewService.ProjectLootPage(result, Math.Max(1, expected.LootPage));
            return result;
        }
    }

    internal sealed class LeagueRewardsOverviewService
    {
        internal const string PlayerLootPath = "/lol-loot/v1/player-loot";
        internal const string PlayerLootMapPath = "/lol-loot/v1/player-loot-map";
        internal const string BlueCurrencyId = "CURRENCY_champion";
        internal const string CurrencyConfigurationPath = "/lol-loot/v1/currency-configuration";
        internal const string BlueWalletPath = "/lol-inventory/v1/wallet/lol_blue_essence";
        internal const string RefreshPath = "/lol-loot/v1/refresh";
        internal const string RecipePath = "/lol-loot/v1/recipes/initial-item/";
        internal const int MaxCraftRepeat = 20;
        internal const int MaxLootMarkBatch = 8;
        internal const string MassSource = "mass-disenchant";
        internal const string MassConfigPath = "/lol-loot/v1/mass-disenchant/configuration";
        internal const string MassRecipesPath = "/lol-loot/v1/mass-disenchant-recipes";
        internal const string MassCategoriesPath = "/lol-loot/v1/player-display-categories";
        internal const string MissionsPath = "/lol-missions/v1/missions";
        internal const string ObjectivesPath = "/lol-objectives/v1/objectives/lol";
        internal const string SeriesPath = "/lol-missions/v1/series";
        internal const string TftEventsPath = "/lol-tft/v1/tft/events";
        internal const string SeriesOptPath = "/lol-missions/v2/player/opt";
        internal const string SeriesMissionsPath = "/lol-missions/v1/missions/series/";
        internal const int MaxSeriesDetails = 16;
        internal const int SeriesPageSize = 500;
        internal const int SeriesChildPageSize = SeriesPageSize - 1;
        internal const int MaxMissionBatch = 128;
        internal const int MaxMissionClaimBatch = 8;
        internal const int MaxObjectiveRows = 10000;
        internal const string MilestonesPath = "/lol-loot/v1/milestones?minimizeResponse=false";
        internal const string MilestoneGroupPath = "/lol-loot/v1/milestones/";
        internal const string MilestoneItemsPath = "/lol-loot/v1/milestones/items";
        internal const string DetailUnavailable = "数据不可用";
        internal const string DetailEmpty = "无匹配记录";
        private const int DetailLimit = 500;
        private static readonly UTF8Encoding StrictAssetUtf8 = new UTF8Encoding(false, true);
        private readonly ILeagueClientApi _reader;

        public LeagueRewardsOverviewService(ILeagueClientApi reader)
        {
            _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        }

        internal async Task<byte[]> ReadLootBytesAsync(CancellationToken cancellationToken)
        {
            var loot = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(PlayerLootMapPath, t), cancellationToken).ConfigureAwait(false);
            if (loot == null || loot.Length == 0)
                loot = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(PlayerLootPath, t), cancellationToken).ConfigureAwait(false);
            return loot;
        }

        public async Task<LeagueRewardsOverview> ReadAsync(CancellationToken cancellationToken)
        {
            var loot = await ReadLootBytesAsync(cancellationToken).ConfigureAwait(false);
            var missions = await LeagueInsightService.ReadGroupAsync(t => _reader.TryGetBytesAsync(MissionsPath, t), cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return Parse(loot, missions);
        }

        // Explicit reward refresh only. The separate display values never authorize a spend.
        internal static readonly KeyValuePair<string, string>[] CollectionAssetTypes =
        {
            new KeyValuePair<string, string>("SUMMONER_ICON", "已拥有头像"),
            new KeyValuePair<string, string>("EMOTE", "已拥有表情"),
            new KeyValuePair<string, string>("WARD_SKIN", "已拥有守卫"),
            new KeyValuePair<string, string>("ACHIEVEMENT_TITLE", "已拥有称号"),
            new KeyValuePair<string, string>("NEXUS_FINISHER", "已拥有终结特效"),
            new KeyValuePair<string, string>("PORTRAIT", "已拥有肖像"),
            new KeyValuePair<string, string>("REGALIA_BANNER", "已拥有旗帜")
        };

        internal async Task<bool> ReadAssetOverviewAsync(LeagueRewardsOverview snapshot, CancellationToken token,
            bool includeCollection = false, Func<CancellationToken, Task<bool>> confirmAccount = null)
        {
            if (snapshot == null || (confirmAccount != null && !await confirmAccount(token).ConfigureAwait(false)))
                return false;
            token.ThrowIfCancellationRequested();
            var paths = new[] { LeagueStoreCatalogSource.InventoryPath("CHAMPION"),
                LeagueStoreCatalogSource.InventoryPath("CHAMPION_SKIN"), LeagueStoreCatalogSource.WalletPath("RP"),
                CurrencyConfigurationPath };
            var values = await Task.WhenAll(paths.Select(path => LeagueInsightService.ReadGroupAsync(
                ct => _reader.TryGetBytesAsync(path, ct), token))).ConfigureAwait(false);
            var champions = LeagueStoreCatalogSource.ParseOwnedContent(values[0], requireConsistentOwnership: true)?.Count;
            var skins = LeagueStoreCatalogSource.ParseOwnedContent(values[1], requireConsistentOwnership: true)?.Count;
            var rp = LeagueStoreCatalogSource.ParseWallet(values[2], "RP", strictUtf8: true);
            long? blue = null;
            var mode = ReadBlueWalletMode(values[3]);
            if (mode == true)
            {
                if (confirmAccount != null && !await confirmAccount(token).ConfigureAwait(false)) return false;
                blue = LeagueStoreCatalogSource.ParseWallet(await LeagueInsightService.ReadGroupAsync(
                    ct => _reader.TryGetBytesAsync(BlueWalletPath, ct), token).ConfigureAwait(false), "lol_blue_essence", strictUtf8: true);
            }
            else if (mode == false && snapshot.LootRows != null &&
                snapshot.LootRows.TryGetValue(BlueCurrencyId, out var currency) && currency.LootType == "CURRENCY" &&
                snapshot.AmbiguousLootIds?.Contains(BlueCurrencyId) != true &&
                !snapshot.LootRows.Values.Any(row => row.LootId != BlueCurrencyId && row.LootName == BlueCurrencyId))
                blue = currency.Count;
            int?[] collection = null;
            if (includeCollection)
            {
                var counts = new int?[CollectionAssetTypes.Length];
                for (var start = 0; start < counts.Length; start += 4)
                {
                    // Do not open another inventory wave once the explicitly requested account no longer matches.
                    if (confirmAccount != null && !await confirmAccount(token).ConfigureAwait(false)) return false;
                    var batch = CollectionAssetTypes.Skip(start).Take(4).ToArray();
                    var bodies = await Task.WhenAll(batch.Select(type => LeagueInsightService.ReadGroupAsync(
                        ct => _reader.TryGetBytesAsync(LeagueStoreCatalogSource.InventoryPath(type.Key), ct), token))).ConfigureAwait(false);
                    for (var i = 0; i < batch.Length; i++)
                        counts[start + i] = LeagueStoreCatalogSource.ParseOwnedContent(bodies[i], requireConsistentOwnership: true)?.Count;
                }
                collection = counts;
            }
            // Publish the staged values only after the last request is bound to the same account.
            if (confirmAccount != null && !await confirmAccount(token).ConfigureAwait(false)) return false;
            token.ThrowIfCancellationRequested();
            snapshot.OwnedChampions = champions;
            snapshot.OwnedSkins = skins;
            snapshot.RiotPoints = rp;
            snapshot.AssetBlueEssence = blue;
            if (includeCollection) snapshot.OwnedCollectionCounts = collection;
            snapshot.AssetOverviewLoaded = true;
            snapshot.Available |= snapshot.OwnedChampions.HasValue || snapshot.OwnedSkins.HasValue ||
                snapshot.RiotPoints.HasValue || snapshot.AssetBlueEssence.HasValue ||
                snapshot.OwnedCollectionCounts?.Any(x => x.HasValue) == true;
            return true;
        }

        internal static bool? ReadBlueWalletMode(byte[] bytes)
        {
            // An unreadable config must not silently select the legacy loot balance.
            var config = ReadJson(bytes, strictUtf8: true) as Dictionary<string, object>;
            if (config == null) return null;
            object raw;
            if (!config.TryGetValue("currenciesUsingCapWallets", out raw) || raw == null) return false;
            var ids = ReadIdentityArray(raw);
            return ids == null ? (bool?)null : ids.Contains(BlueCurrencyId);
        }

        internal static bool ApplyBlueWallet(LeagueRewardsOverview snapshot, byte[] wallet)
        {
            var value = ReadCount(ReadJson(wallet) as Dictionary<string, object>, "lol_blue_essence");
            if (snapshot?.LootCounts == null || snapshot.LootRows == null || snapshot.LootNames == null ||
                snapshot.AmbiguousLootNames == null || !value.HasValue ||
                snapshot.LootRows.Values.Any(x => x.LootId != BlueCurrencyId && x.LootName == BlueCurrencyId)) return false;
            var row = new LeagueRewardDetail { Name = "蓝色精萃", Category = "货币", Status = "不可直接兑换",
                Count = value, LootId = BlueCurrencyId, LootName = BlueCurrencyId, LootType = "CURRENCY",
                Ownership = "NONE", RedeemStatus = "NOT_REDEEMABLE", IsRental = false, IsNew = false };
            snapshot.LootCounts[BlueCurrencyId] = value.Value;
            snapshot.LootNames[BlueCurrencyId] = row.Name;
            snapshot.LootRows[BlueCurrencyId] = row;
            snapshot.LootItemCount = snapshot.LootRows.Count;
            snapshot.LootUnits = snapshot.LootCounts.Values.Sum();
            snapshot.LootKinds = snapshot.LootCounts.Values.Count(x => x > 0);
            ProjectLootPage(snapshot, Math.Max(1, snapshot.LootPage));
            return true;
        }

        internal static void ProjectLootPage(LeagueRewardsOverview snapshot, int page)
        {
            if (snapshot?.LootRows == null || !snapshot.LootAvailable) return;
            var holdings = snapshot.LootRows.Values.Where(x => x.Count != 0).OrderBy(x => x.Category, StringComparer.Ordinal)
                .ThenBy(x => x.Name, StringComparer.Ordinal).ThenBy(x => x.LootId, StringComparer.Ordinal).ToArray();
            snapshot.LootPageCount = Math.Max(1, (holdings.Length + DetailLimit - 1) / DetailLimit);
            snapshot.LootPage = Math.Max(1, Math.Min(page, snapshot.LootPageCount));
            snapshot.LootDetailsLimited = snapshot.LootIdentityIncomplete || snapshot.LootPageCount > 1;
            snapshot.Loot = holdings.Skip((snapshot.LootPage - 1) * DetailLimit).Take(DetailLimit).ToArray();
        }

        internal static LeagueRewardsOverview Parse(byte[] loot, byte[] missions)
        {
            var overview = new LeagueRewardsOverview();
            var lootItems = ParseLootRows(loot);
            if (lootItems != null)
            {
                overview.LootAvailable = true;
                overview.LootItemCount = lootItems.Length;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var counts = new Dictionary<string, long>(StringComparer.Ordinal);
                var names = new Dictionary<string, string>(StringComparer.Ordinal);
                var allRows = new Dictionary<string, LeagueRewardDetail>(StringComparer.Ordinal);
                var lootNames = new HashSet<string>(StringComparer.Ordinal);
                var ambiguousNames = new HashSet<string>(StringComparer.Ordinal);
                var ambiguousIds = new HashSet<string>(StringComparer.Ordinal);
                long units = 0;
                int redeemable = 0, newItems = 0, kinds = 0;
                bool countsKnown = true, redeemKnown = true, newKnown = true;
                foreach (var entry in lootItems)
                {
                    var id = ReadString(entry, "lootId", 128);
                    if (id == null || !seen.Add(id))
                    {
                        if (id != null) ambiguousIds.Add(id);
                        countsKnown = redeemKnown = newKnown = false;
                        continue;
                    }
                    var name = LootDisplayName(entry, id);
                    names.Add(id, name);
                    var count = ReadCount(entry, "count");
                    var type = ReadString(entry, "type", 64);
                    var status = ReadString(entry, "redeemableStatus", 64);
                    var isNew = ReadBool(entry, "isNew");
                    if (!count.HasValue) countsKnown = false;
                    else { counts.Add(id, count.Value); units += count.Value; if (count.Value > 0) kinds++; }
                    if (!count.HasValue || status != "REDEEMABLE" && status != "REDEEMABLE_RENTAL" &&
                        status != "NOT_REDEEMABLE" && status != "NOT_REDEEMABLE_RENTAL" &&
                        status != "ALREADY_OWNED" && status != "ALREADY_RENTED" &&
                        status != "CHAMPION_NOT_OWNED" && status != "SKIN_NOT_OWNED") redeemKnown = false;
                    else if (status == "REDEEMABLE" && count.Value > 0) redeemable++;
                    if (!isNew.HasValue || !count.HasValue) newKnown = false;
                    else if (isNew.Value && count.Value > 0) newItems++;
                    var detail = LootItem(entry);
                    allRows.Add(id, detail);
                    if (detail.LootName != null && !lootNames.Add(detail.LootName)) ambiguousNames.Add(detail.LootName);
                    // Zero-count rows remain available for identity and ownership readback.
                }
                overview.LootCounts = countsKnown ? counts : null;
                overview.LootNames = names;
                overview.LootRows = allRows;
                overview.AmbiguousLootNames = ambiguousNames;
                overview.AmbiguousLootIds = ambiguousIds;
                overview.LootUnits = countsKnown ? (long?)units : null;
                overview.LootKinds = countsKnown ? (int?)kinds : null;
                overview.RedeemableKinds = redeemKnown ? (int?)redeemable : null;
                overview.NewLootKinds = newKnown ? (int?)newItems : null;
                overview.AssetLootRowsIdentified = seen.Count == lootItems.Length;
                overview.LootIdentityIncomplete = !overview.AssetLootRowsIdentified || !countsKnown;
                ProjectLootPage(overview, 1);
            }
            var missionItems = ParseArray(missions);
            if (missionItems != null)
            {
                overview.MissionsAvailable = true;
                overview.MissionStatusKnown = true;
                overview.MissionItemCount = missionItems.Length;
                var details = new List<LeagueRewardDetail>();
                foreach (var entry in missionItems)
                {
                    var status = ReadString(entry, "status", 64);
                    if (string.Equals(status, "COMPLETED", StringComparison.OrdinalIgnoreCase)) overview.MissionsCompleted++;
                    else if (string.Equals(status, "IN_PROGRESS", StringComparison.OrdinalIgnoreCase)) overview.MissionsInProgress++;
                    else overview.MissionStatusKnown = false;
                    var name = ReadString(entry, "title", 160) ?? ReadString(entry, "name", 160) ??
                        ReadString(entry, "internalName", 160) ?? "未命名任务";
                    var reward = ReadObject(entry, "rewardsStatus");
                    var claim = ReadBool(reward, "requiresClaim");
                    var rewardState = ReadString(reward, "status", 64);
                    var text = string.Equals(status, "COMPLETED", StringComparison.OrdinalIgnoreCase) ? "已完成" :
                        string.Equals(status, "IN_PROGRESS", StringComparison.OrdinalIgnoreCase) ? "进行中" : "状态未知";
                    if (claim == true) text += " · 奖励需领取";
                    if (rewardState != null) text += " · " + RewardStatus(rewardState);
                    details.Add(new LeagueRewardDetail { Name = name, Category = ReadString(entry, "seriesName", 100) ?? "任务",
                        Status = text, Progress = Progress(entry), Reward = RewardDescription(reward) });
                }
                overview.MissionDetailsLimited = details.Count > DetailLimit;
                overview.Missions = details.OrderBy(x => x.Status.StartsWith("进行中", StringComparison.Ordinal) ? 0 : 1)
                    .ThenBy(x => x.Name, StringComparer.Ordinal).Take(DetailLimit).ToArray();
            }
            overview.Available = overview.LootAvailable || overview.MissionsAvailable;
            return overview;
        }

        internal static LeagueRewardDetail[] ParseMissionSeries(byte[] bytes)
        {
            var rows = ParseArray(bytes);
            if (rows == null) return null;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.Ordinal);
            var result = new List<LeagueRewardDetail>();
            foreach (var row in rows)
            {
                var id = ReadString(row, "id", 128);
                var isNumeric = false;
                if (id == null && ReadCount(row, "id") is long numeric && numeric > 0)
                { id = numeric.ToString(CultureInfo.InvariantCulture); isNumeric = true; }
                var name = ReadString(row, "internalName", 128);
                if (!LeagueLobbyRoomService.SafeSegment(id) || !LeagueLobbyRoomService.SafeSegment(name) ||
                    !ids.Add(id) || !names.Add(name)) return null;
                result.Add(new LeagueRewardDetail { SeriesId = id, SeriesName = name, SeriesNumericId = isNumeric,
                    Name = ReadString(row, "title", 160) ?? name, Category = "系列任务",
                    Status = "参与状态未知", Progress = "任务明细未知" });
            }
            return result.OrderBy(x => x.SeriesName, StringComparer.Ordinal).ToArray();
        }

        internal static HashSet<string> ParseDailyLoginSeries(byte[] bytes)
        {
            var root = ReadJson(bytes) as Dictionary<string, object>;
            var tabs = ReadRows(root, "subNavTabs");
            if (tabs == null || tabs.Length > 128) return null;
            var result = new HashSet<string>(StringComparer.Ordinal);
            foreach (var tab in tabs)
            {
                if (!tab.TryGetValue("dailyLoginSeriesId", out var raw) || raw == null || raw is string && (string)raw == "") continue;
                var name = ReadString(tab, "dailyLoginSeriesId", 128);
                if (!LeagueLobbyRoomService.SafeSegment(name) || !result.Add(name)) return null;
            }
            return result;
        }

        internal static LeagueRewardDetail[] ParseSeriesMissionDetails(LeagueRewardDetail series, byte[] bytes)
        {
            var rows = ParseArray(bytes);
            if (series == null || series.SeriesId == null || rows == null) return null;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var result = new List<LeagueRewardDetail>();
            var completed = 0;
            foreach (var row in rows)
            {
                var id = ReadString(row, "id", 128);
                if (!LeagueLobbyRoomService.SafeSegment(id) || !ids.Add(id)) return null;
                var status = ReadString(row, "status", 64);
                if (status == null) return null;
                if (status == "COMPLETED") completed++;
                var reward = ReadObject(row, "rewardsStatus");
                var text = status == "COMPLETED" ? "已完成" : status == "IN_PROGRESS" || status == "PENDING" ? "进行中" :
                    status == "UPCOMING" ? "即将开始" : status == "SELECT_REWARDS" ? "奖励待选择" :
                    status == "REWARDS_PENDING" ? "奖励发放中" : "状态未知";
                // Keep the source identity distinct from an actionable objective identity.
                result.Add(new LeagueRewardDetail { SeriesMissionId = id,
                    Name = ReadString(row, "title", 160) ?? ReadString(row, "name", 160) ??
                        ReadString(row, "internalName", 160) ?? "未命名任务",
                    Category = series.Name, Status = text,
                    Progress = Progress(row), Reward = RewardDescription(reward) });
            }
            series.Progress = "任务 " + rows.Length + " 项 · 已完成 " + completed + " 项";
            return result.ToArray();
        }

        internal static LeagueRewardDetail[][] GroupedMissionPages(LeagueRewardDetail[] rows)
        {
            var pages = new List<LeagueRewardDetail[]>();
            var page = new List<LeagueRewardDetail>();
            foreach (var group in rows.GroupBy(x => x.MissionId, StringComparer.Ordinal))
            {
                var choices = group.ToArray();
                if (page.Count > 0 && page.Count + choices.Length > DetailLimit)
                { pages.Add(page.ToArray()); page.Clear(); }
                page.AddRange(choices);
            }
            pages.Add(page.ToArray());
            return pages.ToArray();
        }

        // The official objectives controller filters time windows before exposing mission cards.
        internal static LeagueRewardDetail[] ParseObjectives(byte[] bytes, long now, out bool limited)
        {
            limited = false;
            var roots = ParseArray(bytes);
            if (roots == null) return null;
            var result = new List<LeagueRewardDetail>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var root in roots)
            {
                var categories = ReadRows(root, "objectivesCategories");
                if (categories == null) return null;
                foreach (var category in categories)
                {
                    if (!InWindow(category, "startDate", "endDate", now)) continue;
                    var groups = ReadRows(category, "objectives");
                    if (groups == null) return null;
                    foreach (var group in groups)
                    {
                        if (!InWindow(group, "startDate", "endDate", now)) continue;
                        var missions = ReadRows(group, "missions");
                        if (missions == null) return null;
                        foreach (var row in missions)
                        {
                            if (!InWindow(row, "startTime", "endTime", now)) continue;
                            var state = ReadString(row, "status", 64);
                            if (state != "PENDING" && state != "UPCOMING" && state != "SELECT_REWARDS" &&
                                state != "COMPLETED" && state != "REWARDS_PENDING") continue;
                            var id = ReadString(row, "id", 128);
                            if (!LeagueLobbyRoomService.SafeSegment(id) || !seen.Add(id)) return null;
                            var rewards = ReadRows(row, "rewards");
                            var choices = OfficialRewardGroups(rewards, out var fingerprint, out var label);
                            var selectable = state == "SELECT_REWARDS" && choices != null && choices.Length > 0;
                            var count = selectable ? choices.Length : 1;
                            if (result.Count + count > MaxObjectiveRows) { limited = true; continue; }
                            var isNew = ReadBool(row, "isNew");
                            var status = state == "SELECT_REWARDS" ? selectable ? "可领取" : "奖励明细待核对" : state == "REWARDS_PENDING" ? "发放中" :
                                state == "COMPLETED" ? "已完成" : state == "UPCOMING" ? "即将开始" : "进行中";
                            var title = ReadString(row, "title", 160) ?? "未命名任务";
                            var progress = OfficialMissionProgress(row);
                            for (int index = 0; index < count; index++)
                                result.Add(new LeagueRewardDetail
                                {
                                    MissionId = id, MissionState = state,
                                    MissionGroup = selectable ? choices[index].Key : null,
                                    MissionFingerprint = selectable ? fingerprint : null,
                                    MissionStart = ReadTime(row, "startTime").Value, MissionEnd = ReadTime(row, "endTime").Value,
                                    Name = title + (selectable && count > 1 ? " · 奖励 " + (index + 1) + "/" + count : ""),
                                    Category = ReadString(group, "localizedTag", 100) ?? ReadString(category, "categoryName", 100) ?? "任务",
                                    Status = status + (isNew == true ? " · 新增" : ""),
                                    IsNew = isNew, Progress = progress,
                                    Reward = selectable ? choices[index].Value : label
                                });
                        }
                    }
                }
            }
            return result.OrderBy(x => x.MissionState == "SELECT_REWARDS" ? 0 : x.MissionState == "COMPLETED" ? 2 : 1)
                .ThenBy(x => x.MissionEnd).ThenBy(x => x.MissionId, StringComparer.Ordinal).ToArray();
        }

        private static Dictionary<string, object>[] ReadRows(Dictionary<string, object> row, string key)
        {
            object raw;
            var values = row != null && row.TryGetValue(key, out raw) ? raw as object[] : null;
            return values != null && values.Length <= 10000 && values.All(x => x is Dictionary<string, object>) ?
                values.Cast<Dictionary<string, object>>().ToArray() : null;
        }
        private static long? ReadTime(Dictionary<string, object> row, string key)
        {
            object raw;
            if (row == null || !row.TryGetValue(key, out raw)) return null;
            long value = raw is int ? (int)raw : raw is long ? (long)raw : -1;
            return value >= 0 ? (long?)value : null;
        }
        private static bool InWindow(Dictionary<string, object> row, string startKey, string endKey, long now)
        {
            var start = ReadTime(row, startKey); var end = ReadTime(row, endKey);
            return start.HasValue && end.HasValue && start <= now && end >= now;
        }
        private static KeyValuePair<string, string>[] OfficialRewardGroups(Dictionary<string, object>[] rewards, out string fingerprint, out string label)
        {
            fingerprint = null; label = "奖励明细未知";
            if (rewards == null || rewards.Length == 0 || rewards.Length > 32 ||
                rewards.Any(x => !ReadCount(x, "sequence").HasValue) ||
                rewards.Select(x => ReadCount(x, "sequence")).Distinct().Count() != rewards.Length) return null;
            var ordered = rewards.OrderBy(x => ReadCount(x, "sequence")).ToArray();
            var labels = new List<KeyValuePair<string, string>>(); var keys = new List<object>();
            foreach (var reward in ordered)
            {
                object rawGroup;
                if (!reward.TryGetValue("rewardGroup", out rawGroup) || !(rawGroup is string)) return null;
                var g = (string)rawGroup;
                if (g.Length > 128 || g.Any(char.IsControl) || g.Length > 0 && string.IsNullOrWhiteSpace(g)) return null;
                var type = ReadString(reward, "rewardType", 64);
                var name = ReadString(reward, "description", 160);
                var quantity = ReadCount(reward, "quantity");
                if (type == null || name == null || !quantity.HasValue || quantity <= 0) return null;
                reward.TryGetValue("itemId", out var rawItem);
                var itemId = ReadString(reward, "itemId", 128) ?? ReadCount(reward, "itemId")?.ToString(CultureInfo.InvariantCulture);
                if (rawItem != null && itemId == null) return null;
                labels.Add(new KeyValuePair<string, string>(g, name + " ×" + quantity.Value.ToString(CultureInfo.InvariantCulture)));
                keys.Add(new { sequence = ReadCount(reward, "sequence"), group = g, type, name, quantity, itemId = rawItem });
            }
            var groups = labels.Select(x => x.Key).Where(x => x.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
            var choices = groups.Select(g => new KeyValuePair<string, string>(g,
                "奖励 " + string.Join(" · ", labels.Where(x => x.Key == g || x.Key.Length == 0).Select(x => x.Value)))).ToArray();
            label = choices.Length == 1 ? choices[0].Value : choices.Length > 1 ? "奖励组 " + choices.Length + " 项" :
                "奖励 " + string.Join(" · ", labels.Select(x => x.Value));
            fingerprint = new JavaScriptSerializer().Serialize(keys);
            return choices;
        }

        private static string OfficialMissionProgress(Dictionary<string, object> row)
        {
            var objectives = ReadRows(row, "objectives");
            if (objectives == null || objectives.Length == 0 || objectives.Length > 32) return "进度未知";
            var values = new List<string>(); var completed = 0;
            foreach (var objective in objectives)
            {
                var progress = ReadObject(objective, "progress");
                var current = ReadCount(progress, "currentProgress"); var total = ReadCount(progress, "totalCount");
                if (!current.HasValue || !total.HasValue || total <= 0) return "进度未知";
                if (current == total) completed++;
                values.Add(current.Value.ToString(CultureInfo.InvariantCulture) + "/" + total.Value.ToString(CultureInfo.InvariantCulture));
            }
            var expression = ReadString(row, "completionExpression", 256);
            if (expression != null && expression.IndexOf(" of ", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var minimum = ReadCount(ReadObject(row, "metadata"), "minRequired");
                if (minimum > 0 && minimum <= objectives.Length)
                    return Math.Min(completed, minimum.Value).ToString(CultureInfo.InvariantCulture) + "/" + minimum.Value.ToString(CultureInfo.InvariantCulture);
            }
            return string.Join(" · ", values);
        }

        internal static LeagueRewardDetail[] ParseMilestones(byte[] bytes, out bool limited, int rowLimit = DetailLimit)
        {
            limited = false;
            if (bytes == null || bytes.Length == 0 || bytes.Length > 4 * 1024 * 1024) return null;
            object root;
            try
            {
                root = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }.DeserializeObject(Encoding.UTF8.GetString(bytes));
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            var groups = root as object[];
            if (groups == null && root is Dictionary<string, object> map)
            {
                // A keyed projection is usable only when each key matches its explicit group identity.
                if (map.Any(x => x.Key != ReadString(x.Value as Dictionary<string, object>, "id", 128))) return null;
                groups = map.Values.ToArray();
            }
            if (groups == null || groups.Length > 1000) return null;
            var result = new List<LeagueRewardDetail>();
            var groupIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var raw in groups)
            {
                var group = raw as Dictionary<string, object>;
                var id = ReadString(group, "id", 128);
                if (!LeagueLobbyRoomService.SafeSegment(id) || !groupIds.Add(id)) return null;
                object rawRows;
                var rows = group.TryGetValue("milestones", out rawRows) ? rawRows as object[] : null;
                if (rows == null || rows.Length > 1000) return null;
                var ids = new HashSet<string>(StringComparer.Ordinal);
                var title = ReadString(group, "storeGroupTitle", 160) ?? "奖励组";
                var active = ReadBool(group, "active");
                var cacheError = ReadBool(group, "errorCachingMilestoneSet");
                var status = cacheError == true ? "配置读取异常" : active == true ? "活动已启用" :
                    active == false ? "活动未启用" : "活动状态未知";
                foreach (var rawRow in rows)
                {
                    var row = rawRow as Dictionary<string, object>;
                    var rowId = ReadString(row, "id", 128);
                    if (!LeagueLobbyRoomService.SafeSegment(rowId) || !ids.Add(rowId)) return null;
                    if (result.Count >= rowLimit) { limited = true; continue; }
                    var threshold = ReadCount(row, "threshold");
                    result.Add(new LeagueRewardDetail
                    {
                        Name = title, Category = "里程碑", Status = status + " · 领取状态未知",
                        MilestoneGroup = id, MilestoneId = rowId, MilestoneTarget = threshold,
                        MilestoneFingerprint = cacheError == true || active == false ? null :
                            new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }.Serialize(row),
                        Progress = threshold.HasValue ? "目标 " + threshold.Value.ToString(CultureInfo.InvariantCulture) : "目标未知",
                        Reward = MilestoneRewardDescription(row)
                    });
                }
            }
            return result.ToArray();
        }

        internal static LeagueRewardDetail[] ParseMilestoneDirectory(byte[] bytes)
        {
            var root = ReadJson(bytes, 4 * 1024 * 1024);
            var groups = root as object[];
            if (groups == null && root is Dictionary<string, object> map)
            {
                if (map.Any(x => x.Key != ReadString(x.Value as Dictionary<string, object>, "id", 128))) return null;
                groups = map.Values.ToArray();
            }
            if (groups == null || groups.Length > 1000) return null;
            var result = new List<LeagueRewardDetail>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var raw in groups)
            {
                var group = raw as Dictionary<string, object>;
                var id = ReadString(group, "id", 128);
                if (!LeagueLobbyRoomService.SafeSegment(id) || !ids.Add(id)) return null;
                result.Add(new LeagueRewardDetail { Name = ReadString(group, "storeGroupTitle", 160) ?? "奖励组 " + id,
                    Category = "里程碑奖励组", Status = "查看明细", MilestoneGroup = id });
            }
            return result.ToArray();
        }

        private static string[] ReadIdentityArray(object value)
        {
            var raw = value as object[];
            if (raw == null || raw.Length > 1000) return null;
            var ids = raw.Select(x => x as string).ToArray();
            return ids.All(LeagueLobbyRoomService.SafeSegment) && ids.Distinct(StringComparer.Ordinal).Count() == ids.Length ? ids : null;
        }

        internal static string[] ParseMilestoneItems(byte[] bytes) { return ReadIdentityArray(ReadJson(bytes)); }

        internal static string[] ParseRecipeMilestoneIds(byte[] bytes)
        {
            var rows = ParseArray(bytes);
            if (rows == null) return null;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                object raw;
                if (!row.TryGetValue("lootMilestoneIds", out raw) || raw == null) continue;
                var values = ReadIdentityArray(raw);
                if (values == null) return null;
                // The official tracker uses the first group of each recipe.
                if (values.Length > 0) ids.Add(values[0]);
            }
            return ids.ToArray();
        }

        internal static LeagueRewardDetail[] ParseMilestoneGroup(byte[] bytes, string id)
        {
            if (!LeagueLobbyRoomService.SafeSegment(id) || bytes == null || bytes.Length > 4 * 1024 * 1024) return null;
            try
            {
                var serializer = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
                var group = serializer.DeserializeObject(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>;
                if (ReadString(group, "id", 128) != id) return null;
                var rows = ParseMilestones(Encoding.UTF8.GetBytes(serializer.Serialize(new[] { group })), out var limited, 1000);
                return limited ? null : rows;
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        internal static bool ApplyMilestoneCounter(LeagueRewardDetail[] rows, byte[] bytes, bool allowClaim)
        {
            if (rows == null || rows.Length == 0) return false;
            foreach (var row in rows)
            {
                row.MilestoneReady = false; row.MilestoneClaimKey = null; row.MilestoneClaimCount = 0;
                row.Status = "领取状态未知";
                row.Progress = row.MilestoneTarget.HasValue ? "目标 " + row.MilestoneTarget.Value.ToString(CultureInfo.InvariantCulture) : "目标未知";
            }
            var counter = ReadJson(bytes) as Dictionary<string, object>;
            var value = ReadCount(counter, "counterValue");
            object raw;
            var ready = counter != null && counter.TryGetValue("readyToClaimMilestones", out raw) ? ReadIdentityArray(raw) : null;
            if (!value.HasValue || ready == null || ReadString(counter, "lootMilestonesId", 128) != rows[0].MilestoneGroup ||
                rows.Any(x => x.MilestoneGroup != rows[0].MilestoneGroup || !x.MilestoneTarget.HasValue) ||
                ready.Any(x => !rows.Any(y => y.MilestoneId == x && y.MilestoneTarget <= value))) return false;
            var readySet = new HashSet<string>(ready, StringComparer.Ordinal);
            foreach (var row in rows)
            {
                row.MilestoneReady = readySet.Contains(row.MilestoneId);
                row.Progress = value.Value.ToString(CultureInfo.InvariantCulture) + "/" + row.MilestoneTarget.Value.ToString(CultureInfo.InvariantCulture);
                row.Status = row.MilestoneReady ? "可领取" : value < row.MilestoneTarget ? "未达成" : "已领取";
            }
            var key = allowClaim ? MilestoneReadyKey(rows) : null;
            foreach (var row in rows.Where(x => x.MilestoneReady))
            {
                row.MilestoneClaimKey = key;
                row.MilestoneClaimCount = key == null ? 0 : readySet.Count;
            }
            return true;
        }

        internal static string MilestoneReadyKey(LeagueRewardDetail[] rows)
        {
            return MilestoneSelectionKey(rows, rows?.Where(x => x.MilestoneReady).Select(x => x.MilestoneId).ToArray());
        }

        internal static string MilestoneSelectionKey(LeagueRewardDetail[] rows, string[] ids)
        {
            if (rows == null || ids == null || ids.Length == 0) return null;
            var selected = new HashSet<string>(ids, StringComparer.Ordinal);
            var matches = rows.Where(x => selected.Contains(x.MilestoneId)).OrderBy(x => x.MilestoneId, StringComparer.Ordinal).ToArray();
            if (matches.Length != selected.Count || matches.Any(x => x.MilestoneFingerprint == null || x.Reward == "奖励明细未知")) return null;
            // Length framing avoids a second JSON-escaping expansion of the entire catalog.
            using (var hash = System.Security.Cryptography.SHA256.Create())
            {
                var framed = string.Concat(matches.Select(x => x.MilestoneFingerprint.Length.ToString(CultureInfo.InvariantCulture) + ":" + x.MilestoneFingerprint));
                return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(framed)));
            }
        }

        internal static bool ConfirmsMilestoneReceipt(byte[] bytes, string[] expected)
        {
            var response = ReadJson(bytes) as Dictionary<string, object>;
            object raw;
            var claimed = response != null && response.TryGetValue("claimedMilestones", out raw) ? ReadIdentityArray(raw) : null;
            return ReadString(response, "status", 64) == "COMPLETED" && expected != null && expected.Length > 0 &&
                claimed != null && claimed.Length == expected.Length && expected.All(x => claimed.Contains(x));
        }

        private static string MilestoneRewardDescription(Dictionary<string, object> row)
        {
            object raw;
            var rewards = row.TryGetValue("rewards", out raw) ? raw as object[] : null;
            if (rewards == null || rewards.Length == 0 || rewards.Length > 32) return "奖励明细未知";
            var labels = new List<string>();
            foreach (var entry in rewards)
            {
                var reward = entry as Dictionary<string, object>;
                var item = ReadObject(reward, "lootItem");
                var itemId = ReadCount(reward, "itemId");
                var name = ReadString(item, "localizedName", 160) ??
                    (itemId > 0 ? "物品 #" + itemId.Value.ToString(CultureInfo.InvariantCulture) : null);
                var quantity = ReadCount(reward, "quantity");
                if (name == null || quantity == null || quantity <= 0) return "奖励明细未知";
                labels.Add(name + " ×" + quantity.Value.ToString(CultureInfo.InvariantCulture));
            }
            return "奖励 " + string.Join(" · ", labels.Take(8)) +
                (labels.Count > 8 ? " · 另有 " + (labels.Count - 8) + " 项" : "");
        }

        private static string LootLabel(LeagueRewardsOverview inventory, string id)
        {
            string name;
            return inventory.LootNames != null && inventory.LootNames.TryGetValue(id, out name) ? name : id;
        }

        private static readonly string[] MassRarityOrder = { "rarity_epic", "rarity_legendary", "rarity_mythic", "rarity_ultimate",
            "rarity1", "rarity2", "rarity3", "rarity4", "rarity5", "rarity6", "rarity7", "rarity8", "rarity9" };
        private static readonly string[] MassTypeOrder = { "CHAMPION", "CHAMPION_RENTAL", "SKIN", "SKIN_RENTAL", "WARDSKIN",
            "WARDSKIN_RENTAL", "SUMMONERICON", "CHEST", "CHROMA", "CHROMA_RENTAL", "CURRENCY", "MATERIAL", "CHAMPION_TOKEN" };
        private static int MassRarity(LeagueRewardDetail row)
        {
            foreach (var tag in (row.Tags ?? "").Split(',').OrderBy(x => x, StringComparer.Ordinal))
            {
                var index = Array.IndexOf(MassRarityOrder, tag.ToLowerInvariant());
                if (index >= 0) return index;
            }
            return -1;
        }
        private static bool ProtectedDisenchant(LeagueRewardDetail row)
        { return (row.Tags ?? "").Split(',').Any(x => x.Equals("nodisenchant", StringComparison.OrdinalIgnoreCase) ||
            x.Equals("prestige", StringComparison.OrdinalIgnoreCase)); }

        internal static LeagueLootRecipe[] ParseMassPlans(byte[] configBytes, byte[] recipeBytes, byte[] categoryBytes, LeagueRewardsOverview inventory)
        {
            if (inventory?.LootCounts == null || inventory.LootRows == null || inventory.AmbiguousLootNames == null) return null;
            var config = ReadJson(configBytes) as Dictionary<string, object>;
            if (ReadBool(config, "enabled") != true) return null;
            var maximum = ReadCount(config, "maxLootItemsSizeMassCraft");
            var definitions = ParseArray(recipeBytes);
            var categories = ReadIdentityArray(ReadJson(categoryBytes));
            if (maximum == null || maximum <= 0 || definitions == null || categories == null) return null;
            var cap = (int)Math.Min(maximum.Value, MaxCraftRepeat);
            var outputs = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var definition in definitions)
            {
                var name = ReadString(definition, "recipeName", 128);
                var rows = ReadRows(definition, "outputs");
                if (!LeagueLobbyRoomService.SafeSegment(name) || outputs.ContainsKey(name)) return null;
                outputs.Add(name, rows?.Length == 1 ? ReadString(rows[0], "lootName", 128) : null);
            }
            var currencies = inventory.LootRows.Values.Where(x => x.LootType == "CURRENCY" &&
                LeagueLobbyRoomService.SafeSegment(x.LootName) && !inventory.AmbiguousLootNames.Contains(x.LootName))
                .ToDictionary(x => x.LootName, StringComparer.Ordinal);
            var plans = new List<LeagueLootRecipe>();
            foreach (var category in categories)
            {
                var options = new List<LeagueMassDisenchantEntry>();
                var remaining = cap;
                var candidates = inventory.LootRows.Values.Where(x => x.DisplayCategory == category &&
                    x.Count > 0 && x.IsRental == false && x.DisenchantValue > 0 &&
                    LeagueLobbyRoomService.SafeSegment(x.LootId) && !ProtectedDisenchant(x) &&
                    LeagueLobbyRoomService.SafeSegment(x.DisenchantRecipe) &&
                    outputs.ContainsKey(x.DisenchantRecipe) &&
                    (x.RedeemStatus == "ALREADY_OWNED" || x.RedeemStatus == "REDEEMABLE" ||
                     x.RedeemStatus == "NOT_REDEEMABLE" || x.RedeemStatus == "CHAMPION_NOT_OWNED" || x.RedeemStatus == "SKIN_NOT_OWNED"))
                    .OrderBy(MassRarity).ThenByDescending(x => Array.IndexOf(MassTypeOrder, x.LootType))
                    .ThenByDescending(x => x.Name, StringComparer.CurrentCulture).ThenBy(x => x.LootId, StringComparer.Ordinal);
                foreach (var row in candidates)
                {
                    var currencyName = outputs[row.DisenchantRecipe];
                    if (!LeagueLobbyRoomService.SafeSegment(currencyName) || inventory.AmbiguousLootNames.Contains(currencyName)) continue;
                    if (!currencies.TryGetValue(currencyName, out var currency) ||
                        currency.LootId == row.LootId || !inventory.LootCounts.ContainsKey(currency.LootId)) continue;
                    var maximumForItem = (int)Math.Min(row.Count.Value - (row.RedeemStatus == "ALREADY_OWNED" ? 0 : 1), cap);
                    if (maximumForItem <= 0) continue;
                    var count = Math.Min(maximumForItem, remaining);
                    options.Add(new LeagueMassDisenchantEntry { LootId = row.LootId, LootName = row.LootId, RecipeName = row.DisenchantRecipe,
                        Repeat = count, Maximum = maximumForItem, UnitValue = row.DisenchantValue.Value, CurrencyId = currency.LootId,
                        Name = row.Name, CurrencyName = currency.Name });
                    remaining -= count;
                }
                if (options.Count == 0) continue;
                var catalog = new LeagueLootRecipe { Id = category, Name = "批量分解 · " + category, Type = "MASS_DISENCHANT",
                    Requirement = "", MassOptions = options.ToArray(), MassCap = cap };
                var initial = options.Select((x, i) => new { x.Repeat, Index = i + 1 }).Where(x => x.Repeat > 0)
                    .ToDictionary(x => x.Index, x => x.Repeat);
                var plan = SelectMassPlan(catalog, inventory, initial);
                if (plan != null) plans.Add(plan);
            }
            return plans.Count <= 100 ? plans.ToArray() : null;
        }

        // The official FE proposes a capped category selection; GGman also lets the user edit it.
        // Indices refer only to the revision-scoped catalog, never a client-supplied loot or recipe ID.
        internal static LeagueLootRecipe SelectMassPlan(LeagueLootRecipe catalog, LeagueRewardsOverview inventory,
            IReadOnlyDictionary<int, int> selection)
        {
            if (catalog?.MassOptions == null || inventory?.LootCounts == null || selection == null ||
                catalog.MassCap <= 0 || catalog.MassCap > MaxCraftRepeat || selection.Count == 0 ||
                selection.Count > catalog.MassCap || selection.Any(x => x.Key <= 0 || x.Key > catalog.MassOptions.Length ||
                    x.Value <= 0 || x.Value > catalog.MassCap) || selection.Sum(x => (long)x.Value) > catalog.MassCap) return null;
            var entries = new List<LeagueMassDisenchantEntry>();
            foreach (var pair in selection.OrderBy(x => x.Key))
            {
                var option = catalog.MassOptions[pair.Key - 1];
                if (option == null || pair.Value > option.Maximum ||
                    !inventory.LootCounts.TryGetValue(option.LootId, out var available) || available < pair.Value ||
                    !inventory.LootCounts.ContainsKey(option.CurrencyId)) return null;
                entries.Add(new LeagueMassDisenchantEntry { LootId = option.LootId, LootName = option.LootName,
                    RecipeName = option.RecipeName, CurrencyId = option.CurrencyId, Repeat = pair.Value,
                    Maximum = option.Maximum, UnitValue = option.UnitValue, Name = option.Name, CurrencyName = option.CurrencyName });
            }
            if (entries.Select(x => x.LootId).Distinct(StringComparer.Ordinal).Count() != entries.Count ||
                entries.Any(x => entries.Any(y => y.LootId == x.CurrencyId))) return null;
            var inputs = entries.ToDictionary(x => x.LootId, x => (long)x.Repeat, StringComparer.Ordinal);
            var gains = entries.GroupBy(x => x.CurrencyId, StringComparer.Ordinal)
                .ToDictionary(x => x.Key, x => x.Sum(y => y.UnitValue * y.Repeat), StringComparer.Ordinal);
            if (gains.Any(x => x.Value > int.MaxValue - inventory.LootCounts[x.Key])) return null;
            var names = entries.ToDictionary(x => x.LootId, x => x.Name, StringComparer.Ordinal);
            return new LeagueLootRecipe { Id = catalog.Id, Name = catalog.Name, Type = catalog.Type, Requirement = catalog.Requirement,
                Inputs = inputs, Outputs = gains, MaterialNames = names, SlotIds = inputs.Keys.ToArray(),
                MassOptions = catalog.MassOptions, MassCap = catalog.MassCap, MassEntries = entries.ToArray(), MaxRepeat = 1,
                Description = "分解 " + string.Join(" · ", entries.Select(x => names[x.LootId] + " ×" + x.Repeat)) +
                    " → " + string.Join(" · ", gains.Select(x => LootLabel(inventory, x.Key) + " ×" + x.Value)) };
        }

        internal static bool ConfirmsMassCurrency(byte[] bytes, LeagueLootRecipe plan)
        {
            var rows = ReadRows(ReadJson(bytes) as Dictionary<string, object>, "added");
            if (rows == null || plan?.Outputs == null || rows.Length != plan.Outputs.Count) return false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                var id = ReadString(ReadObject(row, "playerLoot"), "lootId", 128);
                if (id == null || !seen.Add(id) || !plan.Outputs.TryGetValue(id, out var gain) || ReadCount(row, "deltaCount") != gain) return false;
            }
            return true;
        }

        private static readonly string[] SingleOpenRecipes = { "CHEST_222_OPEN", "CHEST_clash_", "CHEST_3330",
            "CHEST_336", "CHEST_361", "CHEST_367", "CHEST_368", "CHEST_369", "CHEST_370", "CHEST_371", "CHEST_372",
            "CHEST_373", "CHEST_379", "CHEST_396", "CHEST_460", "CHEST_496", "CHEST_518", "CHEST_535", "CHEST_541",
            "CHEST_542", "CHEST_545", "CHEST_546", "CHEST_563", "CHEST_584", "CHEST_585", "CHEST_601", "CHEST_603",
            "CHEST_604", "CHEST_611", "CHEST_616", "CHEST_634", "CHEST_637", "CHEST_638", "CHEST_639", "CHEST_640",
            "CHEST_641", "CHEST_642", "CHEST_643", "CHEST_644", "CHEST_648", "CHEST_649", "CHEST_650", "CHEST_659", "CHEST_661" };

        internal static bool UsesCraftReceipt(string type)
        { return type == "OPEN" || type == "REROLL" || type == "UPGRADE" || type == "TOKENSHARDUPGRADE" || type == "TOKENESSENCEUPGRADE"; }

        private static bool IsUpgrade(string type)
        { return type == "UPGRADE" || type == "TOKENSHARDUPGRADE" || type == "TOKENESSENCEUPGRADE"; }

        private static int RecipeRepeatLimit(Dictionary<string, object> row, string id, string type)
        {
            if (type == "OPEN")
                return ReadBool(row, "singleOpen") == true || SingleOpenRecipes.Any(x => id.Contains(x)) ? 1 : 10;
            if (UsesCraftReceipt(type)) return 1;
            return MaxCraftRepeat;
        }

        internal static LeagueLootRecipe[] ParseRecipes(byte[] bytes, LeagueRewardsOverview inventory, string source, out bool limited)
        { return ParseRecipePage(bytes, inventory, source, 1, out limited, out _, out _); }

        internal static LeagueLootRecipe[] ParseRecipePage(byte[] bytes, LeagueRewardsOverview inventory, string source,
            int requestedPage, out bool limited, out int page, out int pageCount)
        {
            limited = false; page = pageCount = 0;
            var rows = ParseArray(bytes);
            if (rows == null || inventory?.LootCounts == null || !LeagueLobbyRoomService.SafeSegment(source)) return null;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var unique = new List<Dictionary<string, object>>();
            bool duplicate = false;
            foreach (var row in rows)
            {
                var id = ReadString(row, "recipeName", 128);
                if (!LeagueLobbyRoomService.SafeSegment(id) || !seen.Add(id)) { duplicate = true; continue; }
                unique.Add(row);
            }
            const int pageSize = 100;
            pageCount = Math.Max(1, (unique.Count + pageSize - 1) / pageSize);
            page = Math.Max(1, Math.Min(requestedPage, pageCount));
            var recipes = new List<LeagueLootRecipe>();
            foreach (var row in unique.Skip((page - 1) * pageSize).Take(pageSize))
            {
                var id = ReadString(row, "recipeName", 128);
                var name = ReadString(row, "contextMenuText", 160) ?? ReadString(row, "description", 160) ?? id;
                var type = ReadString(row, "type", 64);
                object raw;
                var requirement = row.TryGetValue("requirementText", out raw) ? raw as string : null;
                if (requirement != null && (requirement.Length > 160 || requirement.Any(char.IsControl))) requirement = null;
                var slots = ReadRows(row, "slots"); var outputRows = ReadRows(row, "outputs");
                var outputs = new Dictionary<string, long>(StringComparer.Ordinal);
                var receiptOutputs = new Dictionary<string, long>(StringComparer.Ordinal);
                var inputLabels = new List<string>(); var outputLabels = new List<string>();
                var options = new List<string[]>(); var quantities = new List<long>();
                var slotNumbers = new HashSet<long>();
                var sourceInDefinition = false;
                var receipt = UsesCraftReceipt(type);
                var forceMaximum = id == "MATERIAL_key_fragment_forge";
                var fixedShape = true;
                var known = slots != null && slots.Length > 0 && slots.Length <= 8;
                var outputKnown = outputRows != null && outputRows.Length > 0 && outputRows.Length <= 8;
                var outputShapeValid = outputRows != null && outputRows.Length <= 8;
                if (known)
                foreach (var slot in slots)
                {
                    var quantity = ReadCount(slot, "quantity");
                    var number = ReadCount(slot, "slotNumber");
                    var ids = slot.TryGetValue("lootIds", out raw) ? ReadIdentityArray(raw) : null;
                    if (quantity == null || quantity <= 0 || ids == null || ids.Length == 0 ||
                        slot.ContainsKey("slotNumber") && (!number.HasValue || number >= slots.Length || !slotNumbers.Add(number.Value)))
                    { known = false; break; }
                    fixedShape &= ids.Length == 1;
                    sourceInDefinition |= ids.Contains(source, StringComparer.Ordinal);
                    inputLabels.Add(string.Join(" / ", ids.Take(3).Select(x => LootLabel(inventory, x))) +
                        (ids.Length > 3 ? " …" : "") + " ×" + quantity.Value);
                    // The FE checks membership in the explicit lootIds array and sends slots in wire-array order.
                    var available = ids.Where(x => inventory.LootCounts.TryGetValue(x, out var n) && n >= quantity.Value)
                        .OrderByDescending(x => x == source).ThenBy(x => x, StringComparer.Ordinal).ToArray();
                    options.Add(available); quantities.Add(quantity.Value);
                }
                if (outputRows != null && outputRows.Length <= 8)
                foreach (var output in outputRows)
                {
                    var outputName = ReadString(output, "lootName", 128); var quantity = ReadCount(output, "quantity");
                    if (!LeagueLobbyRoomService.SafeSegment(outputName) || quantity == null || quantity <= 0 ||
                        receiptOutputs.ContainsKey(outputName)) { outputKnown = outputShapeValid = false; continue; }
                    receiptOutputs.Add(outputName, quantity.Value);
                    if (inventory.AmbiguousLootNames != null && inventory.AmbiguousLootNames.Contains(outputName))
                    { outputKnown = outputShapeValid = false; continue; }
                    if (outputName.StartsWith("LOOTTABLE", StringComparison.OrdinalIgnoreCase))
                    { outputKnown = false; continue; }
                    var match = inventory.LootRows?.Values.SingleOrDefault(x => x.LootName == outputName);
                    var outputId = match?.LootId ?? outputName;
                    outputLabels.Add(LootLabel(inventory, outputId) + " ×" + quantity.Value);
                    if (outputId.StartsWith("LOOTTABLE", StringComparison.OrdinalIgnoreCase) || outputs.ContainsKey(outputId))
                    { outputKnown = outputShapeValid = false; continue; }
                    outputs.Add(outputId, quantity.Value);
                }
                // The flexible crafter reveals actual receipt items, including when named
                // and table outputs coexist. Never count a table ID as an inventory item.
                var randomForge = type == "FORGE" && !forceMaximum && outputShapeValid &&
                    (outputRows.Length == 0 || receiptOutputs.Keys.Any(x => x.StartsWith("LOOTTABLE", StringComparison.OrdinalIgnoreCase)));
                var namedForgeOutputs = randomForge ? receiptOutputs.Where(x => !x.Key.StartsWith("LOOTTABLE", StringComparison.OrdinalIgnoreCase))
                    .ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal) : null;
                var mixedForge = namedForgeOutputs != null && namedForgeOutputs.Count > 0;
                receipt |= randomForge;
                var fingerprint = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }.Serialize(row);
                var writable = known && requirement == "" &&
                    (receipt ? !IsUpgrade(type) || outputKnown : outputKnown && (type == "FORGE" || type == "DISENCHANT")) &&
                    (!forceMaximum || type == "FORGE" && fixedShape && slots.Length == 1 && !receipt && outputKnown);
                if (writable && sourceInDefinition && options.All(x => x.Length > 0))
                {
                    var max = forceMaximum ? int.MaxValue : randomForge ? 1 : RecipeRepeatLimit(row, id, type);
                    if (!receipt)
                    {
                        if (!forceMaximum)
                            foreach (var pair in outputs)
                            {
                                long count; inventory.LootCounts.TryGetValue(pair.Key, out count);
                                max = (int)Math.Min(max, (int.MaxValue - count) / pair.Value);
                            }
                        options = options.Select(x => x.Where(y => !outputs.ContainsKey(y)).ToArray()).ToList();
                    }
                    if (max > 0 && options.All(x => x.Length > 0))
                    {
                        var catalog = new LeagueLootRecipe { Id = id, Name = name, Type = type, Requirement = requirement,
                            DefinitionKey = fingerprint, ReceiptDriven = receipt, ReceiptOutputs = IsUpgrade(type) ? receiptOutputs : mixedForge ? namedForgeOutputs : null,
                            ReceiptAllowsAdditionalOutputs = mixedForge,
                            SlotChoices = options.Select(x => x.Select(choice => new LeagueLootSlotOption {
                                Id = choice, Name = LootLabel(inventory, choice), Count = inventory.LootCounts[choice] }).ToArray()).ToArray(),
                            SlotQuantities = quantities.ToArray(), Inputs = new Dictionary<string, long>(StringComparer.Ordinal),
                            MaterialNames = new Dictionary<string, string>(StringComparer.Ordinal),
                            Outputs = receipt ? new Dictionary<string, long>(StringComparer.Ordinal) : outputs,
                            MaxRepeat = max, SlotOutputLabel = mixedForge ? string.Join(" · ", outputLabels) + " · 随机奖励（以回执为准）" :
                                receipt && !IsUpgrade(type) ? "随机奖励（以领取回执为准）" : string.Join(" · ", outputLabels) };
                        if (catalog.SlotChoices.Any(x => x.Length > 1))
                        {
                            // A single recipe catalog replaces the combinatorial expansion.
                            recipes.Add(catalog);
                            continue;
                        }
                        var fixedSelection = Enumerable.Range(1, options.Count).ToDictionary(x => x, x => 1);
                        var fixedPlan = SelectSlotPlan(catalog, inventory, fixedSelection);
                        if (fixedPlan != null) { recipes.Add(fixedPlan); continue; }
                    }
                }
                recipes.Add(new LeagueLootRecipe { Id = id, Name = name, Type = type, Requirement = requirement,
                    DefinitionKey = fingerprint, Inputs = new Dictionary<string, long>(StringComparer.Ordinal),
                    Outputs = outputs, MaterialNames = new Dictionary<string, string>(StringComparer.Ordinal),
                    Description = "每次消耗 " + (inputLabels.Count == 0 ? "未知" : string.Join(" · ", inputLabels)) +
                        " → 产出 " + (outputLabels.Count == 0 ? "未知" : string.Join(" · ", outputLabels)) +
                        (!string.IsNullOrEmpty(requirement) ? " · " + requirement : "") });
            }
            if (duplicate) { limited = true; foreach (var recipe in recipes) recipe.MaxRepeat = 0; }
            return recipes.ToArray();
        }

        internal static LeagueLootRecipe SelectSlotPlan(LeagueLootRecipe catalog, LeagueRewardsOverview inventory,
            IReadOnlyDictionary<int, int> selection)
        {
            if (catalog == null || !catalog.HasSlotPicker || catalog.MaxRepeat <= 0 || inventory?.LootCounts == null ||
                selection == null || catalog.SlotQuantities == null || catalog.SlotChoices.Length != catalog.SlotQuantities.Length ||
                catalog.SlotChoices.Length < 1 || catalog.SlotChoices.Length > 8 || selection.Count != catalog.SlotChoices.Length) return null;
            var ids = new string[catalog.SlotChoices.Length];
            var inputs = new Dictionary<string, long>(StringComparer.Ordinal);
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var i = 0; i < ids.Length; i++)
            {
                if (!selection.TryGetValue(i + 1, out var index) || index < 1 || index > catalog.SlotChoices[i].Length) return null;
                var option = catalog.SlotChoices[i][index - 1];
                var quantity = catalog.SlotQuantities[i];
                if (option == null || quantity <= 0 || !LeagueLobbyRoomService.SafeSegment(option.Id) ||
                    !inventory.LootCounts.TryGetValue(option.Id, out var count) || count != option.Count) return null;
                inputs.TryGetValue(option.Id, out var previous);
                var total = previous + quantity;
                if (total > count) return null;
                inputs[option.Id] = total; ids[i] = option.Id; names[option.Id] = option.Name;
            }
            if (!catalog.ReceiptDriven && catalog.Outputs.Keys.Any(inputs.ContainsKey)) return null;
            long max = catalog.MaxRepeat;
            foreach (var pair in inputs) max = Math.Min(max, inventory.LootCounts[pair.Key] / pair.Value);
            if (max <= 0) return null;
            if (catalog.ForceMaximum)
            {
                if (ids.Length != 1 || catalog.ReceiptDriven || catalog.Outputs.Count == 0) return null;
                // Never truncate the official all-materials operation to fit an output bound.
                foreach (var pair in catalog.Outputs)
                {
                    inventory.LootCounts.TryGetValue(pair.Key, out var count);
                    if (max > (int.MaxValue - count) / pair.Value) return null;
                }
            }
            return new LeagueLootRecipe { Id = catalog.Id, Name = catalog.Name, Type = catalog.Type, Requirement = catalog.Requirement,
                DefinitionKey = catalog.DefinitionKey, ReceiptDriven = catalog.ReceiptDriven, ReceiptOutputs = catalog.ReceiptOutputs,
                ReceiptAllowsAdditionalOutputs = catalog.ReceiptAllowsAdditionalOutputs,
                SlotIds = ids, Inputs = inputs, MaterialNames = names, Outputs = catalog.Outputs, MaxRepeat = (int)max,
                Description = "每次消耗 " + string.Join(" · ", inputs.Select(x => names[x.Key] + " ×" + x.Value)) + " → " + catalog.SlotOutputLabel };
        }

        internal static bool TryReadCraftReceipt(byte[] bytes, LeagueLootRecipe recipe, int repeat,
            out Dictionary<string, long> gained, out string detail)
        {
            gained = new Dictionary<string, long>(StringComparer.Ordinal); detail = null;
            Dictionary<string, object> root;
            if (bytes == null || bytes.Length == 0 || bytes.Length > 4 * 1024 * 1024) return false;
            try { root = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }.DeserializeObject(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>; }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            if (root == null || recipe == null || !recipe.ReceiptDriven || repeat < 1 || repeat > recipe.MaxRepeat) return false;
            var receiptNames = new Dictionary<string, long>(StringComparer.Ordinal);
            var labels = new List<string>();
            var identities = new Dictionary<string, string>(StringComparer.Ordinal);
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var kind in new[] { "added", "redeemed" })
            {
                object raw;
                if (!root.TryGetValue(kind, out raw) || raw == null) continue;
                var rows = ReadRows(root, kind);
                if (rows == null || rows.Length > 200) return false;
                foreach (var row in rows)
                {
                    var item = ReadObject(row, "playerLoot");
                    var id = ReadString(item, "lootId", 128); var name = ReadString(item, "lootName", 128);
                    var quantity = ReadCount(row, "deltaCount");
                    if (!LeagueLobbyRoomService.SafeSegment(id) || !LeagueLobbyRoomService.SafeSegment(name) || quantity == null || quantity <= 0 ||
                        id.StartsWith("LOOTTABLE", StringComparison.OrdinalIgnoreCase) ||
                        name.StartsWith("LOOTTABLE", StringComparison.OrdinalIgnoreCase) ||
                        identities.TryGetValue(id, out var prior) && prior != name ||
                        names.TryGetValue(name, out var priorId) && priorId != id) return false;
                    identities[id] = name;
                    names[name] = id;
                    long total; receiptNames.TryGetValue(name, out total);
                    receiptNames[name] = total + quantity.Value;
                    if (kind == "added")
                    {
                        gained.TryGetValue(id, out total); gained[id] = total + quantity.Value;
                    }
                    labels.Add(LootDisplayName(item, name) + " ×" + quantity.Value + (kind == "redeemed" ? "（自动兑换回执）" : ""));
                }
            }
            if (labels.Count == 0 || gained.Any(x => x.Value > int.MaxValue) ||
                recipe.ReceiptOutputs != null && ((!recipe.ReceiptAllowsAdditionalOutputs && receiptNames.Count != recipe.ReceiptOutputs.Count) ||
                recipe.ReceiptOutputs.Any(x => !receiptNames.TryGetValue(x.Key, out var n) ||
                    (recipe.ReceiptAllowsAdditionalOutputs ? n < x.Value * repeat : n != x.Value * repeat)))) return false;
            detail = string.Join(" · ", labels.Take(12)) + (labels.Count > 12 ? " · 另 " + (labels.Count - 12) + " 项" : "");
            return true;
        }

        private static string LootDisplayName(Dictionary<string, object> row, string fallback)
        { return ReadString(row, "locName", 160) ?? ReadString(row, "localizedName", 160) ?? ReadString(row, "itemDesc", 160) ?? fallback; }

        private static Dictionary<string, object>[] ParseLootRows(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 4 * 1024 * 1024) return null;
            try
            {
                var root = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }.DeserializeObject(Encoding.UTF8.GetString(bytes));
                if (root is Dictionary<string, object> map)
                {
                    if (map.Count > 10000 || map.Any(x => !LeagueLobbyRoomService.SafeSegment(x.Key) ||
                        ReadString(x.Value as Dictionary<string, object>, "lootId", 128) != x.Key)) return null;
                    return map.Values.Cast<Dictionary<string, object>>().ToArray();
                }
                var rows = root as object[];
                if (rows == null || rows.Length > 10000 || rows.Any(x => !(x is Dictionary<string, object>))) return null;
                return rows.Cast<Dictionary<string, object>>().ToArray();
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        internal static LeagueRewardDetail ParseLootItem(byte[] bytes)
        {
            var row = ReadJson(bytes) as Dictionary<string, object>;
            return row == null ? null : LootItem(row);
        }

        private static LeagueRewardDetail LootItem(Dictionary<string, object> row)
        {
            var id = ReadString(row, "lootId", 128);
            var type = ReadString(row, "type", 64);
            var status = ReadString(row, "redeemableStatus", 64);
            var isNew = ReadBool(row, "isNew");
            var item = new LeagueRewardDetail { LootId = id, LootName = ReadString(row, "lootName", 128),
                Name = LootDisplayName(row, id), Category = LootCategory(type),
                Count = ReadCount(row, "count"), Status = LootStatus(status, isNew), IsNew = isNew,
                LootType = type?.ToUpperInvariant(), Ownership = ReadString(row, "itemStatus", 32),
                RedeemStatus = status, StoreItemId = ReadCount(row, "storeItemId"),
                UpgradeCost = ReadCount(row, "upgradeEssenceValue"), IsRental = ReadBool(row, "isRental"),
                DisenchantRecipe = ReadString(row, "disenchantRecipeName", 128),
                DisenchantValue = ReadCount(row, "disenchantValue"), DisplayCategory = ReadString(row, "displayCategories", 128),
                Tags = ReadString(row, "tags", 1024),
                RentalGames = ReadCount(row, "rentalGames"), RentalSeconds = ReadCount(row, "rentalSeconds") };
            if (item.RentalRedeemable)
                item.Reward = item.RentalGames > 0 ? item.RentalGames + " 局" :
                    item.RentalSeconds.Value % 86400 == 0 ? item.RentalSeconds.Value / 86400 + " 天" : item.RentalSeconds + " 秒";
            return item;
        }

        internal static bool HasRentalAction(byte[] bytes)
        {
            var rows = ParseArray(bytes);
            if (rows == null || rows.Length > 32) return false;
            var matches = rows.Where(x => ReadString(x, "actionType", 64) == "redeem_rental").ToArray();
            if (matches.Length != 1 || ReadBool(matches[0], "enabled") != true) return false;
            var row = matches[0];
            return ReadCount(row, "essenceQuantity") == 0 ||
                !row.ContainsKey("essenceQuantity") && (!row.TryGetValue("essenceType", out var currency) ||
                    currency == null || currency is string && (string)currency == "");
        }

        internal static bool ConfirmsRedeemDelta(byte[] bytes, LeagueRewardDetail selected)
        {
            var root = ReadJson(bytes) as Dictionary<string, object>;
            object raw;
            var rows = root != null && root.TryGetValue("redeemed", out raw) ? raw as object[] : null;
            if (selected == null || rows == null || rows.Length != 1) return false;
            var delta = rows[0] as Dictionary<string, object>;
            var item = ReadObject(delta, "playerLoot");
            if (item == null || !selected.SameRedeemItem(LootItem(item))) return false;
            // The legacy schema defines a signed delta, without specifying the sign for redemption.
            if (!delta.TryGetValue("deltaCount", out raw)) return false;
            return raw is int && Math.Abs((long)(int)raw) == 1 || raw is long && ((long)raw == 1 || (long)raw == -1);
        }

        private static string RewardDescription(Dictionary<string, object> reward)
        {
            object raw;
            var rows = reward != null && reward.TryGetValue("rewards", out raw) ? raw as object[] : null;
            if (rows == null || rows.Length == 0 || rows.Length > 32) return null;
            var labels = new List<string>();
            foreach (var rawRow in rows)
            {
                var row = rawRow as Dictionary<string, object>;
                var name = ReadString(row, "localizedName", 128) ?? ReadString(row, "currencyId", 64) ??
                    ReadString(row, "itemId", 64);
                var amount = ReadCount(row, "quantity") ?? ReadCount(row, "amount");
                if (name == null || !amount.HasValue || amount.Value <= 0) return null;
                labels.Add(name + " ×" + amount.Value.ToString(CultureInfo.InvariantCulture));
            }
            return "奖励 " + string.Join(" · ", labels.Take(8)) + (labels.Count > 8 ? " · 另有 " + (labels.Count - 8) + " 项" : "");
        }

        private static string Progress(Dictionary<string, object> entry)
        {
            object raw;
            var rows = entry.TryGetValue("objectives", out raw) ? raw as object[] : null;
            if (rows == null || rows.Length == 0 || rows.Length > 32) return "进度未知";
            var progress = new List<string>();
            foreach (var rawRow in rows)
            {
                var row = rawRow as Dictionary<string, object>;
                var current = ReadCount(row, "currentValue");
                var goal = ReadCount(row, "goal");
                if (!current.HasValue || !goal.HasValue || goal.Value <= 0) return "进度未知";
                progress.Add(current.Value.ToString(CultureInfo.InvariantCulture) + "/" + goal.Value.ToString(CultureInfo.InvariantCulture));
            }
            return string.Join(" · ", progress);
        }

        private static string LootCategory(string type)
        {
            switch (type?.ToUpperInvariant())
            {
                case "CHAMPION": case "CHAMPION_RENTAL": return "英雄战利品";
                case "CHAMPION_SKIN": case "SKIN": case "SKIN_RENTAL": return "皮肤战利品";
                case "MATERIAL": return "材料";
                case "CURRENCY": return "货币";
                case "CHEST": return "宝箱";
                case "SUMMONER_ICON": case "SUMMONERICON": return "头像";
                default: return "其他";
            }
        }
        private static string LootStatus(string status, bool? isNew)
        {
            string label;
            switch (status)
            {
                case "REDEEMABLE": label = "可兑换"; break;
                case "REDEEMABLE_RENTAL": label = "可租用"; break;
                case "ALREADY_OWNED": label = "已拥有对应物品"; break;
                case "ALREADY_RENTED": label = "已租用"; break;
                case "NOT_REDEEMABLE": case "NOT_REDEEMABLE_RENTAL": label = "不可直接兑换"; break;
                case "CHAMPION_NOT_OWNED": label = "未拥有英雄"; break;
                case "SKIN_NOT_OWNED": label = "未拥有皮肤"; break;
                default: label = "兑换状态未知"; break;
            }
            return isNew == true ? label + " · 新增" : label;
        }
        private static string RewardStatus(string status)
        {
            switch (status)
            {
                case "CLAIMED": return "已领取";
                case "UNCLAIMED": return "未领取";
                default: return "奖励状态未知";
            }
        }

        internal static string ReadPhase(byte[] bytes) { return ReadJson(bytes) as string; }
        internal static string ReadAccount(byte[] bytes)
        {
            return ReadString(ReadJson(bytes) as Dictionary<string, object>, "puuid", 128);
        }
        private static object ReadJson(byte[] bytes, int limit = 65536, bool strictUtf8 = false)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > limit) return null;
            try { return new JavaScriptSerializer { MaxJsonLength = limit }.DeserializeObject((strictUtf8 ? StrictAssetUtf8 : Encoding.UTF8).GetString(bytes)); }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }
        private static Dictionary<string, object>[] ParseArray(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 4 * 1024 * 1024) return null;
            try
            {
                var items = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }.DeserializeObject(Encoding.UTF8.GetString(bytes)) as object[];
                if (items == null || items.Length > 10000 || items.Any(x => !(x is Dictionary<string, object>))) return null;
                return items.Cast<Dictionary<string, object>>().ToArray();
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }
        private static Dictionary<string, object> ReadObject(Dictionary<string, object> row, string key)
        {
            object raw;
            return row != null && row.TryGetValue(key, out raw) ? raw as Dictionary<string, object> : null;
        }
        private static string ReadString(Dictionary<string, object> row, string key, int limit)
        {
            object raw;
            var text = row != null && row.TryGetValue(key, out raw) ? raw as string : null;
            return !string.IsNullOrWhiteSpace(text) && text.Length <= limit && !text.Any(char.IsControl) ? text : null;
        }
        private static long? ReadCount(Dictionary<string, object> row, string key)
        {
            object raw;
            if (row == null || !row.TryGetValue(key, out raw)) return null;
            long value = raw is int ? (int)raw : raw is long ? (long)raw : -1;
            return value >= 0 && value <= int.MaxValue ? (long?)value : null;
        }
        private static bool? ReadBool(Dictionary<string, object> row, string key)
        {
            object raw;
            return row != null && row.TryGetValue(key, out raw) && raw is bool ? (bool?)raw : null;
        }
    }
}
