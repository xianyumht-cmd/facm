using System;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using FACM.League;
using FACM.AppHost.Modules;
using FACM.Services;

namespace FACM.Presentation.Glass
{
    internal sealed class UnifiedWorkspaceQuickToolsAdapter
    {
        private readonly Func<bool> _canPublish;
        private readonly Action<string> _publish;
        private readonly Func<LeagueEfficiencyModule> _owner;
        private bool _actionBusy;
        private bool _insightsOpen;
        private string _insightPhase;
        private CancellationTokenSource _insightCancellation;
        private CancellationTokenSource _postgameReviewCancellation;
        private LeaguePostgameReview _postgameReviewResult;
        private int _postgameReviewRevision;
        private bool _postgameReviewPersonalOnly;
        private LeagueInsightSnapshot _insightSnapshot;
        private int _rewardRevision;
        private CancellationTokenSource _roomCancellation;
        private LeagueLobbyRoomSnapshot _roomSnapshot;
        private int _roomRevision;
        private LeagueSocialSnapshot _socialSnapshot;
        private CancellationTokenSource _socialCancellation;
        private int _socialRevision;
        private readonly UnifiedWorkspaceConversationAdapter _conversation;
        private readonly UnifiedWorkspacePostgameSocialAdapter _postgameSocial;

        internal UnifiedWorkspaceQuickToolsAdapter(Func<bool> canPublish,
            Action<string> publish, Func<LeagueEfficiencyModule> owner)
        {
            _canPublish = canPublish ?? throw new ArgumentNullException(nameof(canPublish));
            _publish = publish ?? throw new ArgumentNullException(nameof(publish));
            _owner = owner ?? throw new ArgumentNullException(nameof(owner));
            _conversation = new UnifiedWorkspaceConversationAdapter(() => _insightsOpen && _canPublish(), _publish, _owner);
            _postgameSocial = new UnifiedWorkspacePostgameSocialAdapter(() => _insightsOpen && _canPublish(), _publish, _owner);
        }

        internal bool Apply(string request)
        {
            if (!_canPublish()) return false;
            string key;
            bool enabled;
            if (!TryParseSetting(request, out key, out enabled)) return false;
            var module = _owner();
            if (module == null)
            {
                PublishSettingError(key);
                return false;
            }
            try
            {
                if (key == "autoSearch" || key == "autoAccept")
                    module.UpdateMatchmakingSettings(
                        key == "autoSearch" ? enabled : module.AutoMatchmakingEnabled,
                        key == "autoAccept" ? enabled : module.AutoAcceptEnabled,
                        module.AutoMatchmakingMinPartySize, module.AutoMatchmakingStartDelayMs,
                        module.AutoAcceptDelayMs, module.AutoMatchmakingStopPolicy,
                        module.AutoMatchmakingStopAfterMs, module.AutoMatchmakingWaitForInvitees,
                        module.AutoMatchmakingRoomNotices);
                else if (key == "autoPick") module.UpdateAutoSelectSettings(enabled, module.AutoPickChampionId, module.AutoBanEnabled, module.AutoBanChampionId);
                else if (key == "autoReconnect") module.UpdateReconnectSetting(enabled);
                else if (key == "autoHonor" || key == "autoReturn")
                {
                    var saved = module.UpdatePostGameSettings(key == "autoHonor" ? enabled : module.AutoHonorEnabled,
                        key == "autoReturn" ? enabled : module.AutoReturnLobbyEnabled,
                        module.AutoHonorStrategy);
                    if (!saved)
                    {
                        // Publish the restored switches before the failure; quick-tools clears prior notices.
                        Sync();
                        if (_canPublish()) PublishSettingError(key);
                        return false;
                    }
                }
                Sync();
                return true;
            }
            catch (ArgumentException) when (key == "autoPick")
            {
                if (_canPublish())
                {
                    Sync();
                    PublishSettingError(key, UiTextRuntime.Text(UiTextKeys.UnifiedSelectionMissingChampion));
                }
            }
            catch (Exception exception)
            {
                AppLog.Error("Unified workspace quick setting update failed", exception);
                if (_canPublish()) PublishSettingError(key);
            }
            return false;
        }

        private void PublishSettingError(string key, string message = null)
        {
            _publish(new JavaScriptSerializer().Serialize(new { type = "tool-error", setting = key, message }));
        }

        internal async void CloseLobby()
        {
            if (!_canPublish() || _actionBusy) return;
            var module = _owner();
            if (module == null)
            {
                _publish("{\"type\":\"quick-action-result\",\"status\":\"unavailable\"}");
                return;
            }
            _actionBusy = true;
            try
            {
                var result = await module.RunCloseLobbyAsync();
                if (_canPublish())
                    _publish(new JavaScriptSerializer().Serialize(new {
                        type = "quick-action-result", status = result == null ? "failed" : result.Status,
                        message = result?.LobbyMessage
                    }));
            }
            catch (Exception exception)
            {
                AppLog.Info("Unified quick close-lobby failed: " + exception.GetType().Name);
                if (_canPublish()) _publish("{\"type\":\"quick-action-result\",\"status\":\"failed\"}");
            }
            finally { _actionBusy = false; }
        }

        internal void SaveHotkeys(string request)
        {
            if (!_canPublish()) return;
            var module = _owner();
            if (module == null || string.IsNullOrEmpty(request) || request.Length > 256)
            {
                PostHotkeysResult(false, "当前快捷键不可用");
                return;
            }
            try
            {
                var values = new JavaScriptSerializer { MaxJsonLength = 512 }
                    .Deserialize<Dictionary<string, object>>(request);
                if (values == null || values.Count != 2 ||
                    !values.ContainsKey("exit") || !values.ContainsKey("lobby") ||
                    !(values["exit"] is string) || !(values["lobby"] is string))
                {
                    PostHotkeysResult(false, "快捷键格式无效");
                    return;
                }
                string error;
                var saved = module.TryUpdateBindings((string)values["exit"], (string)values["lobby"], out error);
                if (saved) Sync();
                PostHotkeysResult(saved, saved ? "快捷键已保存" : (error ?? "快捷键冲突或格式无效"));
            }
            catch (Exception exception)
            {
                AppLog.Info("Unified quick hotkey update failed: " + exception.GetType().Name);
                PostHotkeysResult(false, "快捷键保存失败");
            }
        }

        private void PostHotkeysResult(bool ok, string message)
        {
            if (_canPublish()) _publish(new JavaScriptSerializer().Serialize(new {
                type = "quick-hotkeys-result", ok, message
            }));
        }

        internal void Sync()
        {
            if (!_canPublish()) return;
            var module = _owner();
            if (module == null) return;
            _publish(new JavaScriptSerializer().Serialize(new
            {
                type = "quick-tools",
                values = new
                {
                    autoSearch = module.AutoMatchmakingEnabled,
                    autoAccept = module.AutoAcceptEnabled,
                    autoPick = module.AutoPickEnabled,
                    autoReconnect = module.AutoReconnectEnabled,
                    autoHonor = module.AutoHonorEnabled,
                    autoReturn = module.AutoReturnLobbyEnabled
                },
                exitHotkey = module.ExitGameHotkey,
                lobbyHotkey = module.CloseLobbyHotkey
            }));
        }

        internal void OpenInsights()
        {
            if (!_canPublish()) return;
            _insightsOpen = true;
            _postgameSocial.ObservePhase(_owner()?.InsightPhase);
            RefreshInsights();
        }

        internal void InsightPhaseChanged(LeagueDashboardPhaseState state)
        {
            if (!_insightsOpen || !_canPublish()) return;
            var phase = state != null && state.Connected ? state.Phase : null;
            if (_roomCancellation == null && _roomSnapshot != null && _roomSnapshot.Phase != phase)
                PublishRoom(null, "房间状态已变化，请刷新");
            if (!string.Equals(_insightPhase, phase, StringComparison.Ordinal))
            {
                var social = _socialCancellation;
                _socialCancellation = null; _socialSnapshot = null; _socialRevision++;
                if (social != null) social.Cancel();
                _publish("{\"type\":\"social-reset\"}");
                _conversation.Cancel(true);
                _postgameSocial.ObservePhase(phase);
                RefreshInsights();
            }
        }

        internal void CancelInsights()
        {
            _insightsOpen = false;
            var room = _roomCancellation;
            _roomCancellation = null;
            _roomSnapshot = null;
            _roomRevision++;
            if (room != null) room.Cancel();
            var social = _socialCancellation;
            _socialCancellation = null; _socialSnapshot = null; _socialRevision++;
            if (social != null) social.Cancel();
            _conversation.Cancel(false);
            _postgameSocial.Cancel();
            CancelInsightRequest();
            _insightPhase = null;
        }

        private void CancelPostgameReview()
        {
            var review = _postgameReviewCancellation;
            _postgameReviewCancellation = null;
            _postgameReviewResult = null;
            review?.Cancel();
        }

        private void CancelInsightRequest()
        {
            CancelPostgameReview();
            var previous = _insightCancellation;
            _insightCancellation = null;
            _insightSnapshot = null; _rewardRevision++;
            if (previous != null) previous.Cancel();
        }

        internal async void RefreshInsights()
        {
            if (!_insightsOpen || !_canPublish()) return;
            CancelInsightRequest();
            var module = _owner();
            _insightPhase = module == null ? null : module.InsightPhase;
            var phase = _insightPhase;
            if (string.IsNullOrEmpty(phase))
            {
                PublishInsights(null, phase);
                return;
            }

            var source = new CancellationTokenSource();
            _insightCancellation = source;
            _publish("{\"type\":\"quick-insights-loading\"}");
            try
            {
                var result = await module.ReadInsightsAsync(phase, source.Token);
                if (InsightCurrent(module, source, phase)) PublishInsights(result, phase);
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                AppLog.Info("League insight view unavailable: " + e.GetType().Name);
                if (InsightCurrent(module, source, phase)) PublishInsights(null, phase);
            }
            finally
            {
                if (ReferenceEquals(_insightCancellation, source)) _insightCancellation = null;
                source.Dispose();
            }
        }

        private bool InsightCurrent(LeagueEfficiencyModule module, CancellationTokenSource source, string phase)
        {
            return _insightsOpen && _canPublish() && ReferenceEquals(_insightCancellation, source) &&
                !source.IsCancellationRequested && ReferenceEquals(module, _owner()) &&
                string.Equals(phase, module.InsightPhase, StringComparison.Ordinal);
        }

        private void PublishInsights(LeagueInsightSnapshot data, string phase, string lootStatus = null)
        {
            if (!_canPublish() || !_insightsOpen) return;
            CancelPostgameReview();
            _insightSnapshot = data; _rewardRevision++;
            var values = LeagueInsightPresentation.Project(data, phase).ToDictionary(x => x.Key, x => (object)x.Value, StringComparer.Ordinal);
            values.Add("lootStatus", lootStatus);
            values.Add("type", "quick-insights");
            values.Add("canReviewPostgame", data?.PostgameReview != null);
            var rewards = phase == "None" || phase == "Lobby" ? data?.Rewards : null;
            values.Add("rewardDetails", rewards == null || !rewards.Available && !rewards.CanRefresh ? null : new
            {
                summary = rewards.DetailSummary, revision = _rewardRevision, canRefresh = rewards.CanRefresh,
                assetViewRequested = rewards.AssetViewRequested, assets = rewards.AssetRows,
                loot = rewards.Loot?.Select(x => x.ToString()).ToArray(),
                lootPage = rewards.LootPage, lootPages = rewards.LootPageCount,
                lootPrevious = rewards.CanPageLoot(-1), lootNext = rewards.CanPageLoot(1),
                lootMarkBatchCount = rewards.LootMarkBatch.Length,
                newIndices = rewards.Loot == null ? new int[0] : rewards.Loot.Select((row, index) => new { row, index })
                    .Where(x => rewards.CanAcknowledge(x.row)).Select(x => x.index + 1).ToArray(),
                redeemIndices = rewards.Loot == null ? new int[0] : rewards.Loot.Select((row, index) => new { row, index })
                    .Where(x => rewards.CanRedeem(x.row)).Select(x => x.index + 1).ToArray(),
                rentalIndices = rewards.Loot == null ? new int[0] : rewards.Loot.Select((row, index) => new { row, index })
                    .Where(x => x.row.RentalRedeemable && rewards.CanRedeem(x.row)).Select(x => x.index + 1).ToArray(),
                recipeIndices = rewards.Loot == null ? new int[0] : rewards.Loot.Select((row, index) => new { row, index })
                    .Where(x => rewards.CanInspectRecipe(x.row)).Select(x => x.index + 1).ToArray(),
                recipePage = rewards.RecipePage, recipePages = rewards.RecipePageCount,
                recipePrevious = rewards.CanPageRecipes(-1), recipeNext = rewards.CanPageRecipes(1),
                recipes = rewards.Recipes?.Select(x => new { label = x.ToString(), mass = x.IsMass, recipeType = x.Type, forceMaximum = x.ForceMaximum, maxRepeat = rewards.SpendingBlocked ? 0 : x.MaxRepeat,
                    costs = x.Inputs.Select(pair => new { name = x.MaterialNames[pair.Key], quantity = pair.Value }).ToArray(),
                    slots = x.SlotChoices?.Select((choices, i) => new { quantity = x.SlotQuantities[i],
                        options = choices.Select(y => new { key = y.Id, name = y.Name, count = y.Count }).ToArray() }).ToArray(),
                    massCap = x.MassCap,
                    massOptions = x.MassOptions?.Select(item => new { name = item.Name, quantity = item.Repeat,
                        maximum = item.Maximum, unitValue = item.UnitValue, currency = item.CurrencyName, currencyKey = item.CurrencyId }).ToArray() }).ToArray(),
                missions = rewards.Missions?.Select(x => x.ToString()).ToArray(),
                objectivesLoaded = rewards.ObjectivesLoaded, missionViewBatchCount = rewards.MissionViewBatch.Length,
                missionViewBatchTotal = rewards.MissionViewBatchTotal,
                missionPage = rewards.MissionPage, missionPages = rewards.MissionPageCount,
                missionPrevious = rewards.CanPageMissions(-1), missionNext = rewards.CanPageMissions(1),
                seriesPage = rewards.SeriesPage, seriesPages = rewards.SeriesPageCount,
                seriesPrevious = rewards.CanPageSeries(-1), seriesNext = rewards.CanPageSeries(1),
                missionClaimBatchCount = rewards.MissionClaimBatch.Length,
                missionClaimIndices = rewards.Missions == null ? new int[0] : rewards.Missions.Select((row, index) => new { row, index })
                    .Where(x => rewards.CanClaimMission(x.row)).Select(x => x.index + 1).ToArray(),
                seriesDetailIndices = rewards.Missions == null ? new int[0] : rewards.Missions.Select((row, index) => new { row, index })
                    .Where(x => rewards.CanInspectSeries(x.row)).Select(x => x.index + 1).ToArray(),
                seriesOptIndices = rewards.Missions == null ? new int[0] : rewards.Missions.Select((row, index) => new { row, index })
                    .Where(x => rewards.CanOptSeries(x.row)).Select(x => x.index + 1).ToArray(),
                missionViewedIndices = rewards.Missions == null ? new int[0] : rewards.Missions.Select((row, index) => new { row, index })
                    .Where(x => rewards.CanMarkMission(x.row)).Select(x => x.index + 1).ToArray(),
                milestones = rewards.Milestones?.Select(x => x.ToString()).ToArray(),
                milestoneClaimCounts = rewards.Milestones?.Select(x => rewards.CanClaimMilestone(x) ? x.MilestoneClaimCount : 0).ToArray(),
                milestoneDetailIndices = rewards.Milestones?.Select((row, index) => new { row, index }).Where(x => rewards.CanInspectMilestone(x.row)).Select(x => x.index + 1).ToArray(),
                milestonePage = rewards.MilestonePage, milestonePages = rewards.MilestonePageCount,
                milestonePrevious = rewards.CanPageMilestones(-1), milestoneNext = rewards.CanPageMilestones(1), milestoneScoped = rewards.MilestoneRootPage > 0,
                milestonesLoaded = rewards.MilestonesLoaded,
                storeCatalogLoaded = rewards.StoreCatalogLoaded,
                storeCatalog = rewards.StoreCatalog?.Select(x => x.ToString()).ToArray(),
                storePreviewIndices = rewards.StoreCatalog?.Select((row, index) => new { row, index }).Where(x => rewards.CanPreviewStore(x.row) && x.row.StorePlan == null).Select(x => x.index + 1).ToArray(),
                storePurchaseLabels = rewards.StoreCatalog?.Select(x => rewards.CanBuyStore(x) ? x.StorePlan.Label : null).ToArray(),
                progressRewardsLoaded = rewards.ProgressRewardsLoaded,
                grantPage = rewards.GrantPage, grantPages = rewards.GrantPageCount,
                grantPrevious = rewards.CanPageGrants(-1), grantNext = rewards.CanPageGrants(1),
                eventPage = rewards.EventPage, eventPages = rewards.EventPageCount,
                eventDetailOpen = rewards.EventDetailReturnPage > 0,
                eventDetailIndices = rewards.ProgressRewards?.Select((row, index) => new { row, index }).Where(x => rewards.CanInspectEvent(x.row)).Select(x => x.index + 1).ToArray(),
                eventPrevious = rewards.CanPageEvents(-1), eventNext = rewards.CanPageEvents(1),
                grantDetailOpen = rewards.GrantDetailReturnPage > 0,
                grantDetailIndices = rewards.ProgressRewards == null ? new int[0] : rewards.ProgressRewards.Select((row, index) => new { row, index })
                    .Where(x => rewards.CanInspectGeneric(x.row)).Select(x => x.index + 1).ToArray(),
                progressRewards = rewards.ProgressRewards?.Select(x => x.ToString()).ToArray(),
                progressClaimCounts = rewards.ProgressRewards?.Select(x => rewards.CanClaimProgress(x) ? x.ProgressSelections.Length : 0).ToArray(),
                eventClaimCounts = rewards.ProgressRewards?.Select(x => rewards.CanClaimEvent(x) ? x.EventRewardCount.Value : 0L).ToArray(),
                genericChoices = rewards.ProgressRewards?.Select(x => rewards.CanChooseGeneric(x) ? new
                    { minimum = x.GenericChoice.Minimum, maximum = x.GenericChoice.Maximum, labels = x.GenericChoice.Labels, all = x.GenericChoice.AllRewards } : null).ToArray()
            });
            // Full mass catalogs are sent only after an explicit preview; ordinary payload stays bounded.
            _publish(new JavaScriptSerializer { MaxJsonLength = rewards?.Recipes != null || rewards?.StoreCatalog != null || rewards?.ProgressRewards != null ?
                16 * 1024 * 1024 : 2 * 1024 * 1024 }.Serialize(values));
        }

        internal static bool TryParseLootCommand(string message, out int revision, out LeagueLootAction action, out int index)
        {
            int repeat;
            return TryParseLootCommand(message, out revision, out action, out index, out repeat);
        }
        internal static bool TryParseLootCommand(string message, out int revision, out LeagueLootAction action, out int index, out int repeat)
        {
            revision = index = repeat = 0; action = LeagueLootAction.Refresh;
            if (string.IsNullOrEmpty(message) || message.Length > 64) return false;
            var parts = message.Split(':');
            if ((parts.Length != 5 && parts.Length != 6) || parts[0] != "room" || parts[1] != "loot" ||
                !int.TryParse(parts[3], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out revision) ||
                revision <= 0 || !int.TryParse(parts[4], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out index)) return false;
            if (parts[2] == "craft" || parts[2] == "craft-max")
            {
                action = LeagueLootAction.Craft;
                return parts.Length == 6 && index > 0 && index <= 100 &&
                    int.TryParse(parts[5], System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out repeat) &&
                    repeat > 0 && (parts[2] == "craft-max" || repeat <= LeagueRewardsOverviewService.MaxCraftRepeat);
            }
            if (parts.Length != 5) return false;
            if (parts[2] == "refresh") return index == 0;
            if (parts[2] == "ack-batch") { action = LeagueLootAction.AcknowledgeBatch; return index == 0; }
            if (parts[2] == "asset-overview") { action = LeagueLootAction.AssetOverview; return index == 0; }
            if (parts[2] == "series-catalog") { action = LeagueLootAction.SeriesCatalog; return index == 0; }
            if (parts[2] == "series-previous" || parts[2] == "series-next")
            { action = parts[2] == "series-previous" ? LeagueLootAction.SeriesPagePrevious : LeagueLootAction.SeriesPageNext; return index == 0; }
            if (parts[2] == "series-details") { action = LeagueLootAction.SeriesDetails; return index > 0 && index <= 500; }
            if (parts[2] == "mass-preview") { action = LeagueLootAction.MassPreview; return index == 0; }
            if (parts[2] == "milestones") { action = LeagueLootAction.Milestones; return index == 0; }
            if (parts[2] == "milestone-details") { action = LeagueLootAction.MilestoneInspect; return index > 0 && index <= 500; }
            if (parts[2] == "milestone-previous" || parts[2] == "milestone-next")
            { action = parts[2] == "milestone-previous" ? LeagueLootAction.MilestonePagePrevious : LeagueLootAction.MilestonePageNext; return index == 0; }
            if (parts[2] == "milestone-claim") { action = LeagueLootAction.MilestoneClaim; return index > 0 && index <= 500; }
            if (parts[2] == "objectives") { action = LeagueLootAction.Objectives; return index == 0; }
            if (parts[2] == "recipe-previous" || parts[2] == "recipe-next")
            { action = parts[2] == "recipe-previous" ? LeagueLootAction.RecipePagePrevious : LeagueLootAction.RecipePageNext; return index == 0; }
            if (parts[2] == "loot-previous" || parts[2] == "loot-next")
            { action = parts[2] == "loot-previous" ? LeagueLootAction.LootPagePrevious : LeagueLootAction.LootPageNext; return index == 0; }
            if (parts[2] == "mission-previous" || parts[2] == "mission-next")
            { action = parts[2] == "mission-previous" ? LeagueLootAction.MissionPagePrevious : LeagueLootAction.MissionPageNext; return index == 0; }
            if (parts[2] == "mission-viewed-all") { action = LeagueLootAction.MissionViewedAll; return index == 0; }
            if (parts[2] == "mission-claim-batch") { action = LeagueLootAction.MissionClaimBatch; return index == 0; }
            if (parts[2] == "store-preview" || parts[2] == "store-purchase")
            {
                action = parts[2] == "store-preview" ? LeagueLootAction.StorePreview : LeagueLootAction.StorePurchase;
                return index > 0 && index <= LeagueStoreCatalogSource.MaxEntries + LeagueStoreCatalogSource.Stores.Length;
            }
            if (parts[2] == "store-catalog") { action = LeagueLootAction.StoreCatalog; return index == 0; }
            if (parts[2] == "progress-rewards") { action = LeagueLootAction.ProgressRewards; return index == 0; }
            if (parts[2] == "grant-details") { action = LeagueLootAction.GenericGrantDetails; return index > 0 && index <= 500; }
            if (parts[2] == "grant-previous" || parts[2] == "grant-next")
            { action = parts[2] == "grant-previous" ? LeagueLootAction.GrantPagePrevious : LeagueLootAction.GrantPageNext; return index == 0; }
            if (parts[2] == "event-rewards") { action = LeagueLootAction.EventRewards; return index == 0; }
            if (parts[2] == "event-previous" || parts[2] == "event-next")
            { action = parts[2] == "event-previous" ? LeagueLootAction.EventPagePrevious : LeagueLootAction.EventPageNext; return index == 0; }
            if (parts[2] == "event-details") { action = LeagueLootAction.EventDetails; return index > 0 && index <= LeagueProgressRewardSource.EventPageSize; }
            if (parts[2] == "event-claim") { action = LeagueLootAction.EventClaim; return index > 0 && index <= LeagueProgressRewardSource.EventPageSize; }
            if (parts[2] == "progress-claim") { action = LeagueLootAction.ProgressClaim; return index > 0 && index <= LeagueProgressRewardSource.MaxTracks; }
            if (parts[2] == "series-opt") { action = LeagueLootAction.SeriesOpt; return index > 0 && index <= 500; }
            if (parts[2] == "mission-claim" || parts[2] == "mission-viewed")
            {
                action = parts[2] == "mission-claim" ? LeagueLootAction.MissionClaim : LeagueLootAction.MissionViewed;
                return index > 0 && index <= 500;
            }
            action = parts[2] == "recipes" ? LeagueLootAction.Recipes : parts[2] == "redeem" ?
                LeagueLootAction.Redeem : LeagueLootAction.Acknowledge;
            return (parts[2] == "ack" || parts[2] == "recipes" || parts[2] == "redeem") && index > 0 && index <= 500;
        }

        internal static bool TryParseMassCraftCommand(string message, out int revision, out int index, out Dictionary<int, int> selection)
        {
            revision = index = 0; selection = null;
            if (string.IsNullOrEmpty(message) || message.Length > 256) return false;
            var parts = message.Split(':');
            if (parts.Length != 6 || parts[0] != "room" || parts[1] != "loot" || parts[2] != "mass-craft" ||
                !int.TryParse(parts[3], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out revision) ||
                revision <= 0 || !int.TryParse(parts[4], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out index) || index < 1 || index > 100) return false;
            var pairs = parts[5].Split(',');
            if (pairs.Length == 0 || pairs.Length > LeagueRewardsOverviewService.MaxCraftRepeat) return false;
            var result = new Dictionary<int, int>();
            foreach (var pair in pairs)
            {
                var fields = pair.Split('=');
                if (fields.Length != 2 || !int.TryParse(fields[0], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var item) || item < 1 || item > 10000 ||
                    !int.TryParse(fields[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture,
                        out var amount) || amount < 1 || amount > LeagueRewardsOverviewService.MaxCraftRepeat ||
                    result.ContainsKey(item)) return false;
                result.Add(item, amount);
            }
            if (result.Values.Sum() > LeagueRewardsOverviewService.MaxCraftRepeat) return false;
            selection = result;
            return true;
        }

        internal static bool TryParseSlotCraftCommand(string message, out int revision, out int index, out int repeat,
            out Dictionary<int, int> selection)
        {
            revision = index = repeat = 0; selection = null;
            if (string.IsNullOrEmpty(message) || message.Length > 128) return false;
            var parts = message.Split(':');
            if (parts.Length != 7 || parts[0] != "room" || parts[1] != "loot" || parts[2] != "slot-craft" ||
                !TryParseLootCommand("room:loot:craft:" + parts[3] + ":" + parts[4] + ":" + parts[5],
                    out revision, out _, out index, out repeat)) return false;
            var choices = parts[6].Split(',');
            if (choices.Length < 1 || choices.Length > 8) return false;
            var result = new Dictionary<int, int>();
            for (var i = 0; i < choices.Length; i++)
            {
                if (!int.TryParse(choices[i], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture,
                    out var choice) || choice < 1 || choice > 1000) return false;
                result.Add(i + 1, choice);
            }
            selection = result;
            return true;
        }

        internal static bool TryParseGrantClaimCommand(string message, out int revision, out int index, out Dictionary<int, int> selection)
        {
            revision = index = 0; selection = null;
            if (string.IsNullOrEmpty(message) || message.Length > 1024) return false;
            var parts = message.Split(':');
            if (parts.Length != 6 || parts[0] != "room" || parts[1] != "loot" || parts[2] != "grant-claim" ||
                !TryParseLootCommand("room:loot:mission-claim:" + parts[3] + ":" + parts[4], out revision, out _, out index)) return false;
            var choices = parts[5].Split(',');
            if (choices.Length < 1 || choices.Length > 128) return false;
            var result = new Dictionary<int, int>();
            foreach (var choice in choices)
            {
                if (!int.TryParse(choice, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var ordinal) ||
                    ordinal < 1 || ordinal > 128 || result.ContainsKey(ordinal)) return false;
                result.Add(ordinal, 1);
            }
            selection = result; return true;
        }

        internal static bool RecognizesLootCommand(string message)
        {
            int revision, index; LeagueLootAction action;
            return TryParseLootCommand(message, out revision, out action, out index) ||
                TryParseMassCraftCommand(message, out revision, out index, out _) ||
                TryParseSlotCraftCommand(message, out revision, out index, out _, out _) ||
                TryParseGrantClaimCommand(message, out revision, out index, out _);
        }

        private async void HandleLoot(string message)
        {
            int revision, index, repeat; LeagueLootAction action;
            if (!_insightsOpen || !_canPublish() || _insightCancellation != null) return;
            Dictionary<int, int> materialSelection = null;
            var massCommand = TryParseMassCraftCommand(message, out revision, out index, out materialSelection);
            var slotCommand = false;
            if (massCommand) { action = LeagueLootAction.Craft; repeat = 1; }
            else if (TryParseSlotCraftCommand(message, out revision, out index, out repeat, out materialSelection))
            { action = LeagueLootAction.Craft; slotCommand = true; }
            else if (TryParseGrantClaimCommand(message, out revision, out index, out materialSelection))
            { action = LeagueLootAction.GenericGrantClaim; repeat = 0; }
            else if (!TryParseLootCommand(message, out revision, out action, out index, out repeat)) return;
            var module = _owner(); var snapshot = _insightSnapshot; var expected = snapshot?.Rewards;
            if (revision != _rewardRevision || module == null || expected == null ||
                !expected.CanRefresh || expected.Phase != module.InsightPhase)
            {
                PublishInsights(null, module?.InsightPhase, new LeagueLootActionResult { State = "stale" }.Message);
                return;
            }
            var selected = (action == LeagueLootAction.Acknowledge || action == LeagueLootAction.Recipes || action == LeagueLootAction.Redeem) &&
                index > 0 && expected.Loot != null && index <= expected.Loot.Length ? expected.Loot[index - 1] : null;
            if (action == LeagueLootAction.MilestoneClaim || action == LeagueLootAction.MilestoneInspect)
                selected = index > 0 && expected.Milestones != null && index <= expected.Milestones.Length ? expected.Milestones[index - 1] : null;
            if (action == LeagueLootAction.StorePreview || action == LeagueLootAction.StorePurchase)
                selected = index > 0 && expected.StoreCatalog != null && index <= expected.StoreCatalog.Length ? expected.StoreCatalog[index - 1] : null;
            if (action == LeagueLootAction.ProgressClaim || action == LeagueLootAction.GenericGrantClaim || action == LeagueLootAction.GenericGrantDetails || action == LeagueLootAction.EventClaim || action == LeagueLootAction.EventDetails)
                selected = index > 0 && expected.ProgressRewards != null && index <= expected.ProgressRewards.Length ? expected.ProgressRewards[index - 1] : null;
            if (action == LeagueLootAction.MissionClaim || action == LeagueLootAction.MissionViewed || action == LeagueLootAction.SeriesOpt || action == LeagueLootAction.SeriesDetails)
                selected = index > 0 && expected.Missions != null && index <= expected.Missions.Length ? expected.Missions[index - 1] : null;
            if (action == LeagueLootAction.StorePreview && !expected.CanPreviewStore(selected) ||
                action == LeagueLootAction.StorePurchase && !expected.CanBuyStore(selected) ||
                action == LeagueLootAction.ProgressClaim && !expected.CanClaimProgress(selected) ||
                action == LeagueLootAction.EventClaim && !expected.CanClaimEvent(selected) ||
                action == LeagueLootAction.EventDetails && !expected.CanInspectEvent(selected) ||
                action == LeagueLootAction.EventPagePrevious && !expected.CanPageEvents(-1) ||
                action == LeagueLootAction.EventPageNext && !expected.CanPageEvents(1) ||
                action == LeagueLootAction.GenericGrantClaim && !expected.CanClaimGeneric(selected, materialSelection) ||
                action == LeagueLootAction.GenericGrantDetails && !expected.CanInspectGeneric(selected) ||
                action == LeagueLootAction.GrantPagePrevious && !expected.CanPageGrants(-1) ||
                action == LeagueLootAction.GrantPageNext && !expected.CanPageGrants(1) ||
                action == LeagueLootAction.MilestoneClaim && !expected.CanClaimMilestone(selected) ||
                action == LeagueLootAction.MilestoneInspect && !expected.CanInspectMilestone(selected) ||
                action == LeagueLootAction.MilestonePagePrevious && !expected.CanPageMilestones(-1) ||
                action == LeagueLootAction.MilestonePageNext && !expected.CanPageMilestones(1) ||
                action == LeagueLootAction.MissionClaim && !expected.CanClaimMission(selected) ||
                action == LeagueLootAction.MissionViewed && !expected.CanMarkMission(selected) ||
                action == LeagueLootAction.SeriesOpt && !expected.CanOptSeries(selected) ||
                action == LeagueLootAction.SeriesDetails && !expected.CanInspectSeries(selected) ||
                action == LeagueLootAction.MissionPagePrevious && !expected.CanPageMissions(-1) ||
                action == LeagueLootAction.MissionPageNext && !expected.CanPageMissions(1) ||
                action == LeagueLootAction.SeriesPagePrevious && !expected.CanPageSeries(-1) ||
                action == LeagueLootAction.SeriesPageNext && !expected.CanPageSeries(1) ||
                action == LeagueLootAction.MissionViewedAll && expected.MissionViewBatch.Length == 0 ||
                action == LeagueLootAction.MissionClaimBatch && expected.MissionClaimBatch.Length == 0 ||
                action == LeagueLootAction.RecipePagePrevious && !expected.CanPageRecipes(-1) ||
                action == LeagueLootAction.RecipePageNext && !expected.CanPageRecipes(1) ||
                action == LeagueLootAction.LootPagePrevious && !expected.CanPageLoot(-1) ||
                action == LeagueLootAction.LootPageNext && !expected.CanPageLoot(1) ||
                action == LeagueLootAction.Acknowledge && !expected.CanAcknowledge(selected) ||
                action == LeagueLootAction.AcknowledgeBatch && expected.LootMarkBatch.Length == 0 ||
                action == LeagueLootAction.Recipes && !expected.CanInspectRecipe(selected) ||
                action == LeagueLootAction.Redeem && !expected.CanRedeem(selected) ||
                action == LeagueLootAction.Craft && (!expected.CanCraft(index, repeat) ||
                    message.StartsWith("room:loot:craft-max:", StringComparison.Ordinal) && !expected.Recipes[index - 1].ForceMaximum ||
                    massCommand && (expected.RecipeSource != LeagueRewardsOverviewService.MassSource ||
                        LeagueRewardsOverviewService.SelectMassPlan(expected.Recipes[index - 1], expected, materialSelection) == null) ||
                    expected.Recipes[index - 1].HasSlotPicker != slotCommand ||
                    slotCommand && (LeagueRewardsOverviewService.SelectSlotPlan(expected.Recipes[index - 1], expected, materialSelection)?.MaxRepeat ?? 0) < repeat))
            {
                PublishInsights(null, module.InsightPhase, new LeagueLootActionResult { State = "stale" }.Message);
                return;
            }
            var source = new CancellationTokenSource();
            _insightCancellation = source;
            _insightSnapshot = null; _rewardRevision++;
            _publish("{\"type\":\"loot-loading\"}");
            try
            {
                var result = await module.ApplyLootActionAsync(expected, action, selected, source.Token,
                    action == LeagueLootAction.Craft ? index : 0, repeat, materialSelection);
                if (InsightCurrent(module, source, expected.Phase))
                {
                    snapshot.Rewards = result.Rewards;
                    PublishInsights(result.Rewards == null ? null : snapshot, expected.Phase, result.Message);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                AppLog.Info("Loot action unavailable: " + error.GetType().Name);
                if (InsightCurrent(module, source, expected.Phase))
                {
                    snapshot.Rewards = null;
                    PublishInsights(null, expected.Phase, new LeagueLootActionResult { State = "unverified" }.Message);
                }
            }
            finally
            {
                if (ReferenceEquals(_insightCancellation, source)) _insightCancellation = null;
                source.Dispose();
            }
        }

        internal static bool TryParseRoomCommand(string message, out int revision, out LeagueLobbyRoomAction action, out long value)
        {
            revision = 0;
            action = LeagueLobbyRoomAction.Queue;
            value = 0;
            if (string.IsNullOrEmpty(message) || message.Length > 96) return false;
            var parts = message.Split(':');
            if (parts.Length != 5 || parts[0] != "room" || parts[1] != "apply" ||
                !int.TryParse(parts[2], out revision) || revision <= 0 ||
                !Enum.TryParse(parts[3], false, out action) || !Enum.IsDefined(typeof(LeagueLobbyRoomAction), action) ||
                action.ToString() != parts[3] || !long.TryParse(parts[4], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out value)) return false;
            string method, path, body;
            return LeagueLobbyRoomService.IsChoiceAction(action)
                ? LeagueLobbyRoomService.IsChoiceValue(action, value)
                : LeagueMatchmakingWriteApiClient.TryBuildRoomRequest(action, value, out method, out path, out body);
        }

        private sealed class CustomRoomCommand
        {
            public CustomRoomCommand() { }
            public int Revision { get; set; }
            public string Action { get; set; }
            public long Value { get; set; }
            public string Name { get; set; }
            public string Password { get; set; }
        }

        internal static bool TryParseCustomRoomCommand(string request, out int revision, out LeagueLobbyRoomAction action,
            out long value, out LeagueLobbyCustomOptions options)
        {
            revision = 0; action = LeagueLobbyRoomAction.Queue; value = 0; options = null;
            const string prefix = "room:custom:";
            if (string.IsNullOrEmpty(request) || request.Length > 1024 || !request.StartsWith(prefix, StringComparison.Ordinal)) return false;
            CustomRoomCommand command;
            try { command = new JavaScriptSerializer { MaxJsonLength = 1024 }.Deserialize<CustomRoomCommand>(request.Substring(prefix.Length)); }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            if (command == null || command.Revision <= 0 || !Enum.TryParse(command.Action, false, out action) ||
                action.ToString() != command.Action || !LeagueLobbyRoomService.IsCustomCreation(action)) return false;
            var candidate = new LeagueLobbyCustomOptions { Name = command.Name, Password = command.Password };
            if (!candidate.Valid || (action == LeagueLobbyRoomAction.CustomCreate ? command.Value != 5 :
                !LeagueLobbyRoomService.ValidCustomQueueValue(command.Value))) return false;
            revision = command.Revision; value = command.Value; options = candidate; return true;
        }

        internal static bool RecognizesCustomRoomCommand(string request)
        {
            int revision; LeagueLobbyRoomAction action; long value; LeagueLobbyCustomOptions options;
            return TryParseCustomRoomCommand(request, out revision, out action, out value, out options);
        }

        internal static bool TryParsePostgameReviewPage(string request, out int revision, out int page)
        {
            revision = 0;
            page = 0;
            const string prefix = "room:review:page:";
            if (string.IsNullOrEmpty(request) || request.Length > prefix.Length + 21 || !request.StartsWith(prefix, StringComparison.Ordinal)) return false;
            var parts = request.Substring(prefix.Length).Split(':');
            return parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out revision) &&
                revision > 0 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out page) && page > 0;
        }

        internal static bool TryParsePostgameReviewFilter(string request, out int revision, out bool personalOnly)
        {
            revision = 0;
            personalOnly = false;
            const string prefix = "room:review:filter:";
            if (string.IsNullOrEmpty(request) || request.Length > prefix.Length + 19 || !request.StartsWith(prefix, StringComparison.Ordinal)) return false;
            var parts = request.Substring(prefix.Length).Split(':');
            if (parts.Length != 2 || (parts[1] != "all" && parts[1] != "personal") ||
                !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out revision) || revision <= 0) return false;
            personalOnly = parts[1] == "personal";
            return true;
        }

        private async void ReadPostgameReview()
        {
            var expected = _insightSnapshot?.PostgameReview;
            var module = _owner();
            if (!_insightsOpen || !_canPublish() || expected == null || module == null || _postgameReviewCancellation != null) return;
            var source = new CancellationTokenSource();
            _postgameReviewCancellation = source;
            _postgameReviewResult = null;
            _postgameReviewPersonalOnly = false;
            _postgameReviewRevision++;
            try
            {
                var review = await module.ReadPostgameReviewAsync(expected, source.Token);
                if (PostgameReviewCurrent(module, source, expected))
                {
                    _postgameReviewResult = review;
                    PublishPostgameReviewPage(1);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                AppLog.Info("Postgame review unavailable: " + error.GetType().Name);
                if (PostgameReviewCurrent(module, source, expected)) PublishPostgameReviewPage(1);
            }
            finally
            {
                if (ReferenceEquals(_postgameReviewCancellation, source)) _postgameReviewCancellation = null;
                source.Dispose();
            }
        }

        private bool PostgameReviewCurrent(LeagueEfficiencyModule module, CancellationTokenSource source, LeaguePostgameReviewContext expected) =>
            _insightsOpen && _canPublish() && ReferenceEquals(module, _owner()) && ReferenceEquals(_postgameReviewCancellation, source) &&
            ReferenceEquals(_insightSnapshot?.PostgameReview, expected) && !source.IsCancellationRequested;

        private void PublishPostgameReviewPage(int page)
        {
            var review = _postgameReviewResult;
            _publish(new JavaScriptSerializer().Serialize(new { type = "postgame-review", revision = _postgameReviewRevision,
                page, pages = review?.PageCountFor(_postgameReviewPersonalOnly) ?? 1,
                events = review?.EventsAtPage(page, _postgameReviewPersonalOnly), rating = review?.Rating, economy = review?.Economy,
                canFilterPersonal = review?.CanFilterPersonal == true, personalOnly = _postgameReviewPersonalOnly,
                status = review?.PageStatus(page, _postgameReviewPersonalOnly) ?? UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewUnavailable) }));
        }

        internal async void HandleRoom(string request)
        {
            if (request == "room:review:read") { ReadPostgameReview(); return; }
            if (TryParsePostgameReviewFilter(request, out var filterRevision, out var personalOnly))
            {
                if (_insightsOpen && _canPublish() && _postgameReviewCancellation == null &&
                    filterRevision == _postgameReviewRevision && _postgameReviewResult?.CanFilterPersonal == true &&
                    personalOnly != _postgameReviewPersonalOnly && _owner()?.CanShowPostgameReview(_insightSnapshot?.PostgameReview) == true)
                {
                    _postgameReviewPersonalOnly = personalOnly;
                    _postgameReviewRevision++;
                    PublishPostgameReviewPage(1);
                }
                return;
            }
            if (TryParsePostgameReviewPage(request, out var reviewRevision, out var reviewPage))
            {
                if (_insightsOpen && _canPublish() && _postgameReviewCancellation == null &&
                    reviewRevision == _postgameReviewRevision && _postgameReviewResult != null &&
                    reviewPage <= _postgameReviewResult.PageCountFor(_postgameReviewPersonalOnly) && _owner()?.CanShowPostgameReview(_insightSnapshot?.PostgameReview) == true)
                    PublishPostgameReviewPage(reviewPage);
                return;
            }
            if (RecognizesLootCommand(request)) { HandleLoot(request); return; }
            if (UnifiedWorkspacePostgameSocialAdapter.Recognizes(request))
            { _postgameSocial.Handle(request); return; }
            if (UnifiedWorkspaceConversationAdapter.Recognizes(request))
            { _conversation.Handle(request); return; }
            if (request != null && request.StartsWith("room:social:", StringComparison.Ordinal))
            { HandleSocial(request.Substring("room:social:".Length)); return; }
            if (!_insightsOpen || !_canPublish() || _roomCancellation != null) return;
            var module = _owner();
            if (module == null) { PublishRoom(null, "房间状态不可用"); return; }
            var read = request == "room:read";
            int revision = 0;
            var action = LeagueLobbyRoomAction.Queue;
            long value = 0;
            LeagueLobbyCustomOptions options = null;
            if (!read && (!(TryParseCustomRoomCommand(request, out revision, out action, out value, out options) ||
                TryParseRoomCommand(request, out revision, out action, out value)) ||
                revision != _roomRevision || _roomSnapshot == null || !_roomSnapshot.Allows(action, value)))
            {
                PublishRoom(null, "房间状态已变化，请刷新");
                return;
            }
            var expected = _roomSnapshot;
            var source = new CancellationTokenSource();
            _roomCancellation = source;
            _publish("{\"type\":\"room-loading\"}");
            try
            {
                if (read)
                {
                    var snapshot = await module.ReadLobbyRoomAsync(source.Token);
                    if (RoomCurrent(module, source))
                        PublishRoom(snapshot, null);
                }
                else
                {
                    if (action == LeagueLobbyRoomAction.JoinLockedListedRoom)
                    {
                        await System.Threading.Tasks.Task.Yield();
                        if (!RoomCurrent(module, source)) return;
                        var password = LeagueLobbyRoomPanel.PromptJoinPassword(System.Windows.Forms.Form.ActiveForm);
                        if (!RoomCurrent(module, source)) return;
                        if (password == null) { PublishRoom(expected, null); return; }
                        options = new LeagueLobbyCustomOptions { Password = password };
                    }
                    var result = await module.ApplyLobbyRoomAsync(expected, action, value, source.Token, options);
                    if (RoomCurrent(module, source))
                        PublishRoom(result.Snapshot, LeagueLobbyRoomText.Status(result.State));
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                AppLog.Info("League room action unavailable: " + error.GetType().Name);
                if (RoomCurrent(module, source)) PublishRoom(null, "房间状态不可用");
            }
            finally
            {
                if (ReferenceEquals(_roomCancellation, source)) _roomCancellation = null;
                source.Dispose();
            }
        }

        private sealed class SocialCommand
        {
            public SocialCommand() { }
            public int Revision { get; set; }
            public string Action { get; set; }
            public int Index { get; set; }
            public int Group { get; set; }
            public string Text { get; set; }
        }

        internal static bool RecognizesSocialCommand(string message)
        {
            const string prefix = "room:social:";
            if (message == null || !message.StartsWith(prefix, StringComparison.Ordinal)) return false;
            var request = message.Substring(prefix.Length);
            SocialCommand command;
            LeagueSocialAction action;
            return request == "read" || TryParseSocialSelectionRefresh(request, out _, out _) ||
                TryParseSocialCommand(request, out command, out action) ||
                TryParseFriendRemoval(request, out _, out _);
        }

        private static bool TryParseSocialSelectionRefresh(string request, out int revision, out int index)
        {
            revision = index = 0;
            if (string.IsNullOrEmpty(request) || request.Length > 24 || !request.StartsWith("read:", StringComparison.Ordinal))
                return false;
            var parts = request.Split(':');
            return parts.Length == 3 &&
                int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out revision) && revision > 0 &&
                int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out index) && index > 0 && index <= 12000;
        }

        private static bool TryParseFriendRemoval(string request, out int revision, out int[] indices)
        {
            revision = 0;
            indices = null;
            const string prefix = "remove:";
            if (request == null || request.Length > 512 || !request.StartsWith(prefix, StringComparison.Ordinal)) return false;
            try
            {
                var body = new JavaScriptSerializer { MaxJsonLength = 512 }
                    .DeserializeObject(request.Substring(prefix.Length)) as Dictionary<string, object>;
                if (body == null || body.Count != 2 || !body.TryGetValue("Revision", out var version) ||
                    !(version is int current) || current <= 0 || !body.TryGetValue("Indices", out var raw) ||
                    !(raw is object[] items) || items.Length == 0 || items.Length > LeagueSocialManagementService.MaximumBatchRemoval ||
                    !items.All(item => item is int index && index > 0 && index <= 3000))
                    return false;
                revision = current;
                indices = items.Cast<int>().ToArray();
                return indices.Distinct().Count() == indices.Length;
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        private static bool TryParseSocialCommand(string request, out SocialCommand command, out LeagueSocialAction action)
        {
            command = null;
            action = LeagueSocialAction.Request;
            if (string.IsNullOrEmpty(request) || request.Length > 1024 ||
                !request.StartsWith("apply:", StringComparison.Ordinal)) return false;
            try { command = new JavaScriptSerializer { MaxJsonLength = 1024 }.Deserialize<SocialCommand>(request.Substring(6)); }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            return command != null && command.Revision > 0 && command.Index >= 0 && command.Index <= 12000 &&
                command.Group >= -1 && command.Text != null && command.Text.Length <= 128 &&
                Enum.TryParse(command.Action, false, out action) && action.ToString() == command.Action &&
                Enum.IsDefined(typeof(LeagueSocialAction), action);
        }

        private async void HandleSocial(string request)
        {
            if (!_insightsOpen || !_canPublish() || _socialCancellation != null) return;
            var module = _owner();
            if (module == null) { PublishSocial(null, "社交状态不可用"); return; }
            var selectionRefresh = TryParseSocialSelectionRefresh(request, out var selectedRevision, out var selectedIndex);
            var read = request == "read" || selectionRefresh;
            var batch = TryParseFriendRemoval(request, out var batchRevision, out var batchIndices);
            SocialCommand command = null;
            LeagueSocialAction action = LeagueSocialAction.Request;
            if (batch && batchRevision != _socialRevision)
            {
                PublishSocial(null, LeagueSocialManagementService.Status("stale"));
                return;
            }
            if (!read && !batch)
            {
                if (!TryParseSocialCommand(request, out command, out action)) return;
                string method, path, body;
                if (command.Revision != _socialRevision ||
                    !(action == LeagueSocialAction.OpenFriendChat
                        ? command.Text.Length == 0 && LeagueFriendConversation.From(_socialSnapshot, command.Index, command.Group) != null
                        : LeagueSocialManagementService.IsPresenceAction(action)
                        ? command.Group == -1 && command.Text.Length == 0 &&
                            LeagueSocialManagementService.CanSetPresence(_socialSnapshot?.At(command.Index), action)
                        : LeagueSocialManagementService.TryBuild(_socialSnapshot, action, command.Index, command.Group,
                            command.Text, out method, out path, out body)))
                { PublishSocial(null, "社交状态已变化，请刷新"); return; }
                if (action == LeagueSocialAction.OpenFriendChat && !_conversation.CanPresentFriend)
                {
                    PublishSocial(_socialSnapshot, UiTextRuntime.Text(UiTextKeys.LeagueFriendChatBusy), command.Index, command.Group);
                    return;
                }
            }
            var expected = _socialSnapshot;
            var source = new CancellationTokenSource(); _socialCancellation = source;
            _publish("{\"type\":\"social-loading\"}");
            try
            {
                if (read)
                {
                    var selectedFriend = selectionRefresh && selectedRevision == _socialRevision ? expected?.At(selectedIndex) : null;
                    var snapshot = await module.ReadSocialAsync(source.Token);
                    if (SocialCurrent(module, source)) PublishSocial(snapshot, null, selectionRefresh
                        ? LeagueFriendRosterView.ResolveSelection(expected, snapshot, selectedFriend) : (int?)null);
                }
                else if (batch)
                {
                    var result = await module.RemoveFriendsAsync(expected, batchIndices, source.Token);
                    if (SocialCurrent(module, source)) PublishSocial(result.Snapshot, result.Status());
                }
                else
                {
                    var result = await module.ApplySocialAsync(expected, action, command.Index, command.Group, command.Text, source.Token);
                    if (SocialCurrent(module, source))
                    {
                        var openingChat = action == LeagueSocialAction.OpenFriendChat;
                        var row = openingChat || LeagueSocialManagementService.IsPresenceAction(action) ? expected?.At(command.Index) : null;
                        int? selected = openingChat || LeagueSocialManagementService.IsPresenceAction(action)
                            ? LeagueFriendRosterView.ResolveSelection(expected, result.Snapshot, row) : (int?)null;
                        var status = result.Conversation != null && !_conversation.PresentFriend(module, result.Conversation)
                            ? UiTextRuntime.Text(UiTextKeys.LeagueFriendChatBusy) : LeagueSocialManagementService.Status(result.State);
                        PublishSocial(result.Snapshot, status, selected, openingChat ? (int?)command.Group : null);
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception) { if (SocialCurrent(module, source)) PublishSocial(null, "社交状态不可用"); }
            finally
            {
                if (ReferenceEquals(_socialCancellation, source)) _socialCancellation = null;
                source.Dispose();
            }
        }

        private bool SocialCurrent(LeagueEfficiencyModule module, CancellationTokenSource source)
        {
            return _insightsOpen && _canPublish() && ReferenceEquals(module, _owner()) &&
                ReferenceEquals(_socialCancellation, source) && !source.IsCancellationRequested;
        }

        private void PublishSocial(LeagueSocialSnapshot snapshot, string status, int? selected = null, int? filter = null)
        {
            if (!_insightsOpen || !_canPublish()) return;
            var sameOwner = _socialSnapshot?.SameOwner(snapshot) == true && snapshot.Friends != null;
            if (!sameOwner) filter = -1;
            _socialSnapshot = snapshot;
            _socialRevision++;
            var friendKeys = new HashSet<string>(snapshot?.Friends?.GroupBy(x => x.Puuid, StringComparer.Ordinal)
                .Where(x => x.Count() == 1).Select(x => x.Key) ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            var blockedChatKeys = new HashSet<string>(snapshot?.Blocked?.SelectMany(x => new[] { x.Id, x.Puuid }) ??
                Enumerable.Empty<string>(), StringComparer.Ordinal);
            var roster = new LeagueFriendRosterView(snapshot);
            var friendCount = snapshot?.Friends?.Count ?? 0;
            _publish(new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 }.Serialize(new
            {
                type = "social-state", revision = _socialRevision, available = snapshot != null, selected, filter,
                sameOwner, hasFriends = snapshot?.Friends != null,
                maxRemoval = LeagueSocialManagementService.MaximumBatchRemoval,
                friendOrders = new[] { roster.Order(LeagueFriendRosterSort.Name).Take(friendCount).ToArray(),
                    roster.Order(LeagueFriendRosterSort.Presence).Take(friendCount).ToArray(),
                    roster.Order(LeagueFriendRosterSort.Rank).Take(friendCount).ToArray(),
                    roster.Order(LeagueFriendRosterSort.ObservationSpan).Take(friendCount).ToArray() },
                observedSort = UiTextRuntime.Text(UiTextKeys.LeagueSocialSortObservedOnline),
                status = status ?? (snapshot == null ? "社交状态不可用" : ""),
                canRequest = snapshot != null && snapshot.Friends != null && snapshot.Requests != null,
                canCreate = snapshot != null && snapshot.Groups != null,
                rows = snapshot == null ? new object[0] : snapshot.Rows.Select((x, i) => new {
                    index = i + 1, label = x.Label, rosterLabel =
                        x.Activity == null && !x.ObservedOnlineSpanSeconds.HasValue ? null : x.RosterLabel,
                    friendIdentity = x.Kind == "friend" ? x.DisplayIdentity : null,
                    online = x.Kind == "friend" && LeagueFriendPresenceReminder.IsOnline(x.Availability) == true,
                    kind = x.Kind, direction = x.Direction,
                    group = x.Group, note = x.Note, presenceReminder = x.PresenceReminder,
                    activity = x.Activity?.Describe(x.Availability),
                    canQueueRemoval = LeagueSocialManagementService.HasRemovalIdentity(snapshot, x) &&
                        friendKeys.Contains(x.Puuid),
                    canOpenChat = x.Kind == "friend" && x.Id != snapshot.Self && x.Puuid != snapshot.Self &&
                        LeagueChatEventStream.SafeId(x.Id) && LeagueSocialManagementService.SafeId(x.Puuid) &&
                        friendKeys.Contains(x.Puuid) && !string.IsNullOrWhiteSpace(x.Name) && snapshot.Blocked != null &&
                        !blockedChatKeys.Contains(x.Id) && !blockedChatKeys.Contains(x.Puuid),
                    canPrioritizeGroup = LeagueSocialManagementService.PriorityForTop(snapshot, x).HasValue,
                    canToggle = x.Kind == "group" && x.Group >= 0 && x.Meta == false && x.Collapsed.HasValue && x.Priority.HasValue,
                    canRequestAction = x.Kind == "request" && snapshot.Friends != null &&
                        !snapshot.Friends.Any(f => f.Id == x.Puuid || f.Puuid == x.Puuid),
                    canGroupEdit = x.Kind == "group" && x.Group > 0 && x.Meta == false && x.Localized == false &&
                        x.Collapsed.HasValue && x.Priority.HasValue,
                    canMove = x.Kind == "friend" && x.Group.HasValue && x.Note != null && snapshot.Groups != null,
                    canNote = snapshot.CanEditNote(x),
                    canGroupRemove = x.Kind == "group" && x.Group > 0 && x.Meta == false && x.Localized == false &&
                        snapshot.Friends != null && !snapshot.Friends.Any(f => !f.Group.HasValue || f.Group == x.Group),
                    canBlock = (x.Kind == "friend" || x.Kind == "request") && LeagueSocialManagementService.SafeId(x.Puuid) &&
                        snapshot.Blocked != null && !snapshot.Blocked.Any(b => b.Id == x.Puuid || b.Puuid == x.Puuid)
                }).ToArray(),
                groups = snapshot == null ? new object[0] : snapshot.SelectableGroups()
                    .Select(x => new { id = x.Group, label = x.Name }).ToArray()
            }));
        }

        private bool RoomCurrent(LeagueEfficiencyModule module, CancellationTokenSource source)
        {
            return _insightsOpen && _canPublish() && ReferenceEquals(_roomCancellation, source) &&
                !source.IsCancellationRequested && ReferenceEquals(module, _owner());
        }

        private void PublishRoom(LeagueLobbyRoomSnapshot snapshot, string status)
        {
            if (!_insightsOpen || !_canPublish()) return;
            _roomSnapshot = snapshot;
            _roomRevision++;
            var members = snapshot == null ? new LeagueLobbyRoomMember[0] :
                snapshot.Members.Where(x => x.Id != snapshot.SelfId).ToArray();
            _publish(new JavaScriptSerializer().Serialize(new
            {
                type = "room-state", revision = _roomRevision,
                available = snapshot != null,
                canQueue = snapshot != null && snapshot.CanQueue,
                canLeave = snapshot != null && snapshot.CanLeave,
                canCreateCustom = snapshot != null && snapshot.CanCreateCustom,
                canCreateCustomQueue = snapshot != null && snapshot.CanCreateCustomQueue,
                customQueues = snapshot == null || snapshot.CustomQueues == null ? new object[0] : snapshot.CustomQueues
                    .OrderBy(x => x.Key).Select(x => new { id = x.Key, label = x.Value.Name, maxSize = x.Value.TeamSize }).ToArray(),
                listedRoomStatus = LeagueLobbyRoomText.ListedRoomsStatus(snapshot),
                listedRooms = snapshot?.ListedRooms?.Select((x, i) => new { id = i + 1, label = x.Label, canJoin = snapshot.CanJoinListedRoom(i + 1), canJoinLocked = snapshot.CanJoinListedRoom(i + 1, true) }).ToArray(),
                canStartCustom = snapshot != null && snapshot.CanStartCustom,
                canManage = snapshot != null && snapshot.CanManageMembers && members.Length > 0,
                canSetPositions = snapshot != null && snapshot.CanSetPositions,
                canSpectate = snapshot != null && snapshot.CanSpectate,
                canSwitchBlue = snapshot?.CanSwitchCustomTeam(100) == true,
                canSwitchRed = snapshot?.CanSwitchCustomTeam(200) == true,
                canBots = snapshot != null && snapshot.CanManageBots,
                blueCount = snapshot == null ? 0 : snapshot.BlueCount,
                redCount = snapshot == null ? 0 : snapshot.RedCount,
                maxTeamSize = snapshot == null ? 0 : snapshot.MaxTeamSize,
                friends = snapshot == null || snapshot.Friends == null ? new object[0] : snapshot.Friends
                    .Where(x => snapshot.CanJoinFriend(x.Id) || snapshot.CanInviteFriend(x.Id))
                    .Select(x => new { id = x.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), label = x.Name,
                        canJoin = snapshot.CanJoinFriend(x.Id), canInvite = snapshot.CanInviteFriend(x.Id) }).ToArray(),
                recentInvitees = snapshot?.RecentInvitees?.Where(x => snapshot.CanInviteRecent(x.Id))
                    .Select(x => new { id = x.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), label = x.Name }).ToArray(),
                botChoices = snapshot == null || snapshot.BotChoices == null ? new object[0] : snapshot.BotChoices
                    .Select(x => new { id = x.Value, label = x.Name + " · " + LeagueLobbyRoomService.DifficultyLabel(x.Difficulty) }).ToArray(),
                bots = snapshot == null || snapshot.Bots == null ? new object[0] : snapshot.Bots
                    .Select((x, i) => new { id = i + 1, team = x.Team / 100, role = LeagueLobbyRoomService.BotRoleId(x.Position),
                        canChangeRole = Enumerable.Range(1, 5).Any(role => snapshot.AllowsBot(LeagueLobbyRoomAction.BotPosition, (i + 1) * 10L + role)),
                        label = (x.Team == 100 ? "蓝队" : "红队") +
                        " · " + (string.IsNullOrWhiteSpace(x.Name) ? "#" + x.Champion : x.Name) }).ToArray(),
                firstRole = snapshot == null ? 0 : snapshot.FirstRole,
                secondRole = snapshot == null ? 0 : snapshot.SecondRole,
                roles = Enumerable.Range(0, 7).Select(id => new { id, label = LeagueLobbyRoomText.RoleLabel(id) }).ToArray(),
                queueId = snapshot == null ? 0 : snapshot.QueueId,
                description = snapshot == null ? "房间状态不可用" : snapshot.Phase == "None" ? "未加入房间" :
                    snapshot.QueueName + " · " + snapshot.Members.Count + " 人" +
                    (snapshot.IsLeader ? " · 队长" : "") + (snapshot.IsSpectator == true ? " · 观战" : ""),
                status = string.IsNullOrEmpty(status) ? LeagueLobbyRoomText.CatalogStatus(snapshot) : status,
                queues = (snapshot?.QueueChoices ?? new System.Collections.Generic.Dictionary<int, string>())
                    .OrderBy(x => x.Key).Select(x => new { id = x.Key, label = x.Value }).ToArray(),
                members = members.Select(x => new
                {
                    id = x.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), label = x.Name,
                    canGrant = snapshot.Allows(LeagueLobbyRoomAction.GrantInvite, x.Id),
                    canRevoke = snapshot.Allows(LeagueLobbyRoomAction.RevokeInvite, x.Id)
                }).ToArray()
            }));
        }

        internal static bool IsHomeSetting(string request)
        {
            return TryParseSetting(request, out var key, out _) &&
                (key == "autoAccept" || key == "autoPick" || key == "autoHonor" || key == "autoReturn");
        }

        private static bool TryParseSetting(string request, out string key, out bool enabled)
        {
            key = null;
            enabled = false;
            if (string.IsNullOrEmpty(request) || request.Length > 64) return false;
            var divider = request.LastIndexOf(':');
            if (divider < 1) return false;
            key = request.Substring(0, divider);
            var value = request.Substring(divider + 1);
            if (value != "true" && value != "false") return false;
            if (key != "autoSearch" && key != "autoAccept" && key != "autoReconnect" &&
                key != "autoHonor" && key != "autoReturn" && key != "autoPick") return false;
            enabled = value == "true";
            return true;
        }

        internal static void ValidateForSmokeTest()
        {
            if (!IsHomeSetting("autoPick:true") || !IsHomeSetting("autoAccept:false") || IsHomeSetting("autoSearch:true") || IsHomeSetting("unknown:true"))
                throw new InvalidOperationException("Home settings allowlist regression.");
            UnifiedWorkspaceConversationAdapter.ValidateForSmokeTest();
            UnifiedWorkspacePostgameSocialAdapter.ValidateForSmokeTest();
            if (!TryParsePostgameReviewFilter("room:review:filter:7:personal", out var filterRevision, out var personalOnly) ||
                filterRevision != 7 || !personalOnly ||
                !TryParsePostgameReviewFilter("room:review:filter:8:all", out _, out personalOnly) || personalOnly ||
                TryParsePostgameReviewFilter("room:review:filter:0:personal", out _, out _) ||
                TryParsePostgameReviewFilter("room:review:filter:7:arbitrary", out _, out _))
                throw new InvalidOperationException("Postgame review filter command contract changed.");
            if (!TryParsePostgameReviewPage("room:review:page:7:2", out var reviewRevision, out var reviewPage) ||
                reviewRevision != 7 || reviewPage != 2 || TryParsePostgameReviewPage("room:review:page:0:2", out _, out _) ||
                TryParsePostgameReviewPage("room:review:page:7:0", out _, out _) ||
                TryParsePostgameReviewPage("room:review:page:7:+2", out _, out _) ||
                TryParsePostgameReviewPage("room:review:page:7:2:1", out _, out _))
                throw new InvalidOperationException("Postgame review page commands escaped their revision and page contract.");
            int revision;
            LeagueLobbyRoomAction action;
            long value;
            if (!TryParseRoomCommand("room:apply:3:Kick:3000000002", out revision, out action, out value) ||
                revision != 3 || action != LeagueLobbyRoomAction.Kick || value != 3000000002L ||
                !TryParseRoomCommand("room:apply:3:CustomCreate:5", out revision, out action, out value) ||
                action != LeagueLobbyRoomAction.CustomCreate || value != 5 ||
                !TryParseRoomCommand("room:apply:3:CustomStart:0", out revision, out action, out value) ||
                action != LeagueLobbyRoomAction.CustomStart ||
                TryParseRoomCommand("room:apply:3:CustomCreate:6", out revision, out action, out value) ||
                TryParseRoomCommand("room:apply:3:CustomStart:1", out revision, out action, out value) ||
                !TryParseRoomCommand("room:apply:3:CustomQueue:123453", out revision, out action, out value) ||
                action != LeagueLobbyRoomAction.CustomQueue || value != 123453 ||
                TryParseRoomCommand("room:apply:3:CustomQueue:123456", out revision, out action, out value) ||
                TryParseRoomCommand("room:apply:3:CustomQueue:123463", out revision, out action, out value) ||
                TryParseRoomCommand("room:apply:3:Queue:999999", out revision, out action, out value) ||
                TryParseRoomCommand("room:apply:3:99:1", out revision, out action, out value) ||
                TryParseRoomCommand("room:apply:0:Leave:0", out revision, out action, out value))
                throw new InvalidOperationException("Room commands escaped their revision, action or value contract.");
            int lootIndex; LeagueLootAction lootAction;
            if (!TryParseLootCommand("room:loot:ack:3:500", out revision, out lootAction, out lootIndex) ||
                revision != 3 || lootAction != LeagueLootAction.Acknowledge || lootIndex != 500 ||
                !RecognizesLootCommand("room:loot:refresh:3:0") ||
                !TryParseLootCommand("room:loot:ack-batch:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.AcknowledgeBatch || lootIndex != 0 ||
                RecognizesLootCommand("room:loot:ack-batch:3:1") || RecognizesLootCommand("room:loot:ack-batch:3:0:1") ||
                !TryParseLootCommand("room:loot:asset-overview:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.AssetOverview || lootIndex != 0 || RecognizesLootCommand("room:loot:asset-overview:3:1") ||
                !TryParseLootCommand("room:loot:series-catalog:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.SeriesCatalog || lootIndex != 0 ||
                RecognizesLootCommand("room:loot:series-catalog:3:1") || RecognizesLootCommand("room:loot:series-catalog:3:0:1") ||
                !TryParseLootCommand("room:loot:series-previous:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.SeriesPagePrevious || lootIndex != 0 ||
                !TryParseLootCommand("room:loot:series-next:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.SeriesPageNext || lootIndex != 0 ||
                RecognizesLootCommand("room:loot:series-next:3:1") || RecognizesLootCommand("room:loot:series-previous:3:0:1") ||
                !TryParseLootCommand("room:loot:series-details:3:500", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.SeriesDetails || lootIndex != 500 || RecognizesLootCommand("room:loot:series-details:3:0") ||
                RecognizesLootCommand("room:loot:series-details:3:501") ||
                !TryParseLootCommand("room:loot:mass-preview:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.MassPreview || lootIndex != 0 ||
                RecognizesLootCommand("room:loot:mass-preview:3:1") || RecognizesLootCommand("room:loot:mass-preview:3:0:1") ||
                !TryParseLootCommand("room:loot:objectives:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.Objectives || lootIndex != 0 ||
                !TryParseLootCommand("room:loot:milestone-details:3:500", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.MilestoneInspect || lootIndex != 500 ||
                RecognizesLootCommand("room:loot:milestone-details:3:0") || RecognizesLootCommand("room:loot:milestone-details:3:501") ||
                !TryParseLootCommand("room:loot:milestone-next:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.MilestonePageNext || lootIndex != 0 ||
                RecognizesLootCommand("room:loot:milestone-next:3:1") ||
                !TryParseLootCommand("room:loot:recipe-previous:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.RecipePagePrevious || lootIndex != 0 ||
                !TryParseLootCommand("room:loot:recipe-next:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.RecipePageNext || lootIndex != 0 ||
                RecognizesLootCommand("room:loot:recipe-next:3:1") || RecognizesLootCommand("room:loot:recipe-previous:3:0:1") ||
                !TryParseLootCommand("room:loot:loot-previous:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.LootPagePrevious || lootIndex != 0 ||
                !TryParseLootCommand("room:loot:loot-next:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.LootPageNext || lootIndex != 0 ||
                RecognizesLootCommand("room:loot:loot-next:3:1") || RecognizesLootCommand("room:loot:loot-previous:3:0:1") ||
                !TryParseLootCommand("room:loot:mission-previous:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.MissionPagePrevious || lootIndex != 0 ||
                !TryParseLootCommand("room:loot:mission-next:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.MissionPageNext || lootIndex != 0 ||
                RecognizesLootCommand("room:loot:mission-next:3:1") || RecognizesLootCommand("room:loot:mission-previous:3:0:1") ||
                !TryParseLootCommand("room:loot:mission-claim:3:500", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.MissionClaim || lootIndex != 500 ||
                !RecognizesLootCommand("room:loot:mission-viewed:3:1") ||
                !TryParseLootCommand("room:loot:series-opt:3:500", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.SeriesOpt || lootIndex != 500 ||
                RecognizesLootCommand("room:loot:series-opt:3:0") || RecognizesLootCommand("room:loot:series-opt:3:501") ||
                !TryParseLootCommand("room:loot:mission-viewed-all:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.MissionViewedAll || lootIndex != 0 ||
                RecognizesLootCommand("room:loot:mission-viewed-all:3:1") ||
                RecognizesLootCommand("room:loot:mission-viewed-all:3:0:1") ||
                !TryParseLootCommand("room:loot:mission-claim-batch:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.MissionClaimBatch || lootIndex != 0 ||
                RecognizesLootCommand("room:loot:mission-claim-batch:3:1") ||
                RecognizesLootCommand("room:loot:mission-claim-batch:3:0:1") ||
                !TryParseLootCommand("room:loot:store-preview:3:1", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.StorePreview || lootIndex != 1 ||
                !TryParseLootCommand("room:loot:store-purchase:3:1", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.StorePurchase || lootIndex != 1 ||
                RecognizesLootCommand("room:loot:store-purchase:3:0") ||
                RecognizesLootCommand("room:loot:store-purchase:3:5004") ||
                !TryParseLootCommand("room:loot:store-catalog:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.StoreCatalog || lootIndex != 0 ||
                RecognizesLootCommand("room:loot:store-catalog:3:1") ||
                !TryParseLootCommand("room:loot:progress-rewards:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.ProgressRewards || lootIndex != 0 ||
                !TryParseLootCommand("room:loot:grant-details:3:500", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.GenericGrantDetails || lootIndex != 500 ||
                RecognizesLootCommand("room:loot:grant-details:3:0") || RecognizesLootCommand("room:loot:grant-details:3:501") ||
                !TryParseLootCommand("room:loot:grant-previous:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.GrantPagePrevious || lootIndex != 0 ||
                !TryParseLootCommand("room:loot:grant-next:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.GrantPageNext || lootIndex != 0 ||
                RecognizesLootCommand("room:loot:grant-next:3:1") || RecognizesLootCommand("room:loot:grant-previous:3:0:1") ||
                !TryParseGrantClaimCommand("room:loot:grant-claim:3:500:1,128", out revision, out lootIndex, out var grantSelection) ||
                revision != 3 || lootIndex != 500 || grantSelection.Count != 2 || grantSelection[128] != 1 ||
                RecognizesLootCommand("room:loot:grant-claim:3:1:1,1") || RecognizesLootCommand("room:loot:grant-claim:3:1:0") ||
                RecognizesLootCommand("room:loot:grant-claim:3:501:1") || RecognizesLootCommand("room:loot:grant-claim:3:1:129") ||
                RecognizesLootCommand("room:loot:grant-claim:3:1") ||
                !TryParseLootCommand("room:loot:progress-claim:3:16", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.ProgressClaim || lootIndex != 16 ||
                RecognizesLootCommand("room:loot:progress-claim:3:0") || RecognizesLootCommand("room:loot:progress-claim:3:17") ||
                !TryParseLootCommand("room:loot:event-rewards:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.EventRewards || lootIndex != 0 ||
                !TryParseLootCommand("room:loot:event-previous:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.EventPagePrevious || lootIndex != 0 ||
                !TryParseLootCommand("room:loot:event-next:3:0", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.EventPageNext || lootIndex != 0 ||
                RecognizesLootCommand("room:loot:event-next:3:1") || RecognizesLootCommand("room:loot:event-previous:3:0:1") ||
                !TryParseLootCommand("room:loot:event-details:3:16", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.EventDetails || lootIndex != 16 ||
                RecognizesLootCommand("room:loot:event-details:3:17") || RecognizesLootCommand("room:loot:event-details:3:0") ||
                !TryParseLootCommand("room:loot:event-claim:3:16", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.EventClaim || lootIndex != 16 ||
                RecognizesLootCommand("room:loot:event-rewards:3:1") || RecognizesLootCommand("room:loot:event-claim:3:0") ||
                RecognizesLootCommand("room:loot:event-claim:3:17") || RecognizesLootCommand("room:loot:event-claim:3:1:2") ||
                RecognizesLootCommand("room:loot:progress-rewards:3:1") || RecognizesLootCommand("room:loot:progress-rewards:3:0:1") ||
                RecognizesLootCommand("room:loot:mission-viewed:3:0") || RecognizesLootCommand("room:loot:objectives:3:1") ||
                RecognizesLootCommand("room:loot:mission-claim:3:501") ||
                !TryParseLootCommand("room:loot:milestone-claim:3:500", out revision, out lootAction, out lootIndex) ||
                lootAction != LeagueLootAction.MilestoneClaim || lootIndex != 500 ||
                RecognizesLootCommand("room:loot:milestone-claim:3:0") || RecognizesLootCommand("room:loot:milestone-claim:3:501") ||
                !TryParseLootCommand("room:loot:milestones:3:0", out revision, out lootAction, out lootIndex) ||
                revision != 3 || lootAction != LeagueLootAction.Milestones || lootIndex != 0 ||
                RecognizesLootCommand("room:loot:milestones:3:1") || RecognizesLootCommand("room:loot:milestones:3:0:1") ||
                RecognizesLootCommand("room:loot:ack:0:1") || RecognizesLootCommand("room:loot:ack:3:501") ||
                RecognizesLootCommand("room:loot:refresh:3:1") || !RecognizesLootCommand("room:loot:redeem:3:1") ||
                RecognizesLootCommand("room:loot:redeem:3:0") || RecognizesLootCommand("room:loot:redeem:3:501") ||
                RecognizesLootCommand("room:loot:redeem:3:1:2"))
                throw new InvalidOperationException("Loot commands escaped their typed revision and index contract.");
            if (!TryParseMassCraftCommand("room:loot:mass-craft:3:2:1=2,10000=3", out revision, out lootIndex, out var quantities) ||
                revision != 3 || lootIndex != 2 || quantities.Count != 2 || quantities[1] != 2 || quantities[10000] != 3 ||
                !RecognizesLootCommand("room:loot:mass-craft:3:2:1=1") ||
                RecognizesLootCommand("room:loot:mass-craft:3:2:1=1,1=2") || RecognizesLootCommand("room:loot:mass-craft:3:2:1=0") ||
                RecognizesLootCommand("room:loot:mass-craft:3:2:1=20,2=1") || RecognizesLootCommand("room:loot:mass-craft:3:2:10001=1") ||
                RecognizesLootCommand("room:loot:mass-craft:3:2:1=-1") || RecognizesLootCommand("room:loot:mass-craft:3:2:") ||
                RecognizesLootCommand("room:loot:mass-craft:0:2:1=1"))
                throw new InvalidOperationException("Mass selection escaped its bounded revision/index/quantity contract.");
            int lootRepeat;
            if (!TryParseSlotCraftCommand("room:loot:slot-craft:3:2:1:150,2,1", out revision, out lootIndex, out lootRepeat, out var slots) ||
                revision != 3 || lootIndex != 2 || lootRepeat != 1 || slots.Count != 3 || slots[1] != 150 || slots[2] != 2 ||
                !RecognizesLootCommand("room:loot:slot-craft:3:2:1:1,1") ||
                RecognizesLootCommand("room:loot:slot-craft:3:2:1:0,1") ||
                RecognizesLootCommand("room:loot:slot-craft:3:2:1:1001") ||
                RecognizesLootCommand("room:loot:slot-craft:3:2:21:1") ||
                RecognizesLootCommand("room:loot:slot-craft:3:2:1:1,1,1,1,1,1,1,1,1") ||
                RecognizesLootCommand("room:loot:slot-craft:3:2:1:ALT_1"))
                throw new InvalidOperationException("Slot selection escaped its bounded revision and ordinal contract.");
            if (!TryParseLootCommand("room:loot:craft:3:100:20", out revision, out lootAction, out lootIndex, out lootRepeat) ||
                revision != 3 || lootAction != LeagueLootAction.Craft || lootIndex != 100 || lootRepeat != 20 ||
                !RecognizesLootCommand("room:loot:recipes:3:500") || RecognizesLootCommand("room:loot:recipes:3:501") ||
                RecognizesLootCommand("room:loot:craft:3:101:1") || RecognizesLootCommand("room:loot:craft:3:1:21") ||
                !RecognizesLootCommand("room:loot:craft-max:3:1:37") ||
                RecognizesLootCommand("room:loot:craft-max:3:1:2147483648") ||
                RecognizesLootCommand("room:loot:craft-max:3:1:0") ||
                RecognizesLootCommand("room:loot:craft:3:1:0") || RecognizesLootCommand("room:loot:craft:3:1") ||
                RecognizesLootCommand("room:loot:ack:3:1:2"))
                throw new InvalidOperationException("Craft command must retain its bounded revision, index and repeat.");
            const string custom = "room:custom:{\"Revision\":3,\"Action\":\"CustomQueue\",\"Value\":123453,\"Name\":\"room: name\",\"Password\":\"fixture:pw\"}";
            LeagueLobbyCustomOptions options;
            if (!RecognizesCustomRoomCommand(custom) ||
                !TryParseCustomRoomCommand(custom, out revision, out action, out value, out options) ||
                revision != 3 || value != 123453 || action != LeagueLobbyRoomAction.CustomQueue ||
                options.Name != "room: name" || options.Password != "fixture:pw" ||
                RecognizesCustomRoomCommand(custom.Replace("\"CustomQueue\"", "\"Queue\"")) ||
                RecognizesCustomRoomCommand(custom.Replace("\"Revision\":3", "\"Revision\":0")) ||
                RecognizesCustomRoomCommand(custom.Replace("\"room: name\"", "\" \"")) ||
                RecognizesCustomRoomCommand(custom.Replace("\"fixture:pw\"", "null")) ||
                RecognizesCustomRoomCommand("room:custom:{broken"))
                throw new InvalidOperationException("Custom room command validation failed.");
            const string social = "room:social:apply:{\"Revision\":3,\"Action\":\"SetNote\",\"Index\":1,\"Group\":0,\"Text\":\"note\"}";
            if (!RecognizesSocialCommand("room:social:read") || !RecognizesSocialCommand("room:social:read:3:4") ||
                !TryParseSocialSelectionRefresh("read:3:4", out revision, out var refreshIndex) || revision != 3 || refreshIndex != 4 ||
                RecognizesSocialCommand("room:social:read:0:4") || RecognizesSocialCommand("room:social:read:3:0") ||
                RecognizesSocialCommand("room:social:read:3:12001") || RecognizesSocialCommand("room:social:read:3:4:5") ||
                !RecognizesSocialCommand(social) ||
                RecognizesSocialCommand(social.Replace("\"SetNote\"", "\"99\"")) ||
                RecognizesSocialCommand(social.Replace("\"Revision\":3", "\"Revision\":0")) ||
                RecognizesSocialCommand(social.Replace("\"Index\":1", "\"Index\":-1")) ||
                RecognizesSocialCommand("room:social:apply:{broken") ||
                !RecognizesSocialCommand("room:social:remove:{\"Revision\":3,\"Indices\":[2,1]}") ||
                RecognizesSocialCommand("room:social:remove:{\"Revision\":3,\"Indices\":[1,1]}") ||
                RecognizesSocialCommand("room:social:remove:{\"Revision\":3,\"Indices\":[\"1\"]}") ||
                RecognizesSocialCommand("room:social:remove:{\"Revision\":3,\"Indices\":[1,2,3,4,5,6,7,8,9]}"))
                throw new InvalidOperationException("Social commands escaped their revision or action contract.");
            string key;
            bool enabled;
            foreach (var name in new[] { "autoSearch", "autoAccept", "autoReconnect", "autoHonor", "autoReturn", "autoPick" })
            {
                if (!TryParseSetting(name + ":true", out key, out enabled) || key != name || !enabled ||
                    !TryParseSetting(name + ":false", out key, out enabled) || enabled)
                    throw new InvalidOperationException("Quick tools setting allowlist changed.");
            }
            foreach (var invalid in new[] { "unknown:true", "autoSearch:1", "autoSearch:TRUE",
                "autoSearch:true:extra", "autoHonor:", ":true", null })
                if (TryParseSetting(invalid, out key, out enabled))
                    throw new InvalidOperationException("Quick tools accepted an invalid command.");
            var called = 0;
            var hidden = new UnifiedWorkspaceQuickToolsAdapter(() => false,
                delegate { throw new InvalidOperationException("Hidden quick tools published."); },
                delegate { called++; return null; });
            hidden.Sync();
            hidden.Apply("autoSearch:true");
            var visible = new UnifiedWorkspaceQuickToolsAdapter(() => true,
                delegate { throw new InvalidOperationException("Missing module published quick settings."); },
                delegate { called++; return null; });
            visible.Apply("notASetting:true");
            visible.Sync();
            if (called != 1) throw new InvalidOperationException("Quick tools owner or route gating changed.");
        }
    }
}
