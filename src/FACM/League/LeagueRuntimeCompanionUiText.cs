using System;
using System.Collections.Generic;
using FACM.Services;

namespace FACM.League
{
    internal static class LeagueRuntimeCompanionUiTextKeys
    {
        public const string StarterItems = "LeagueRuntimeCompanionStarterItems";
        public const string Boots = "LeagueRuntimeCompanionBoots";
        public const string CoreItems = "LeagueRuntimeCompanionCoreItems";
        public const string BuildWaiting = "LeagueRuntimeCompanionBuildWaiting";
        public const string BuildLoading = "LeagueRuntimeCompanionBuildLoading";
        public const string BuildUnavailable = "LeagueRuntimeCompanionBuildUnavailable";
        public const string ChampionWaiting = "LeagueRuntimeCompanionChampionWaiting";
        public const string SourceCache = "LeagueRuntimeCompanionSourceCache";
        public const string AramBaseBalance = "LeagueRuntimeCompanionAramBaseBalance";
        public const string MayhemAugments = "LeagueRuntimeCompanionMayhemAugments";
        public const string MayhemAugmentsLimited = "LeagueRuntimeCompanionMayhemAugmentsLimited";
        public const string Pin = "LeagueRuntimeCompanionPin";
        public const string Unpin = "LeagueRuntimeCompanionUnpin";
        public const string VoiceReminder = "LeagueRuntimeCompanionVoiceReminder";
        public const string VoiceReminderSecond = "LeagueRuntimeCompanionVoiceReminderSecond";
        public const string Collapse = "LeagueRuntimeCompanionCollapse";
        public const string Expand = "LeagueRuntimeCompanionExpand";
        public const string ShowMore = "LeagueRuntimeCompanionShowMore";
        public const string ShowLess = "LeagueRuntimeCompanionShowLess";
        public const string ScrollForMore = "LeagueRuntimeCompanionScrollForMore";
        public const string WinShort = "LeagueRuntimeCompanionWinShort";
        public const string PickShort = "LeagueRuntimeCompanionPickShort";
        public const string BanShort = "LeagueRuntimeCompanionBanShort";
        public const string RankShort = "LeagueRuntimeCompanionRankShort";
        public const string ImportItems = "LeagueRuntimeCompanionImportItems";
        public const string ApplyShort = "LeagueRuntimeCompanionApplyShort";
        public const string ImportShort = "LeagueRuntimeCompanionImportShort";
        public const string PreviousPage = "LeagueRuntimeCompanionPreviousPage";
        public const string NextPage = "LeagueRuntimeCompanionNextPage";
        public const string ChampionResolving = "LeagueRuntimeCompanionChampionResolving";
        public const string MasteryChoose = "LeagueRuntimeCompanionMasteryChoose";
        public const string MasteryChosen = "LeagueRuntimeCompanionMasteryChosen";
        public const string MasteryUnavailable = "LeagueRuntimeCompanionMasteryUnavailable";
        public const string SwapMenu = "LeagueRuntimeCompanionSwapMenu";
        public const string TeamBoostQuote = "LeagueRuntimeCompanionTeamBoostQuote";
        public const string TeamBoostCost = "LeagueRuntimeCompanionTeamBoostCost";
        public const string TeamBoostUnlocked = "LeagueRuntimeCompanionTeamBoostUnlocked";
        public const string TeamBoostUnavailable = "LeagueRuntimeCompanionTeamBoostUnavailable";
        public const string SwapChampion = "LeagueRuntimeCompanionSwapChampion";
        public const string SwapPosition = "LeagueRuntimeCompanionSwapPosition";
        public const string SwapPickOrder = "LeagueRuntimeCompanionSwapPickOrder";
        public const string SwapAccept = "LeagueRuntimeCompanionSwapAccept";
        public const string SwapDecline = "LeagueRuntimeCompanionSwapDecline";
        public const string SwapCancel = "LeagueRuntimeCompanionSwapCancel";
        public const string SwapClear = "LeagueRuntimeCompanionSwapClear";
        public const string SwapRequest = "LeagueRuntimeCompanionSwapRequest";
        public const string SwapTargetFormat = "LeagueRuntimeCompanionSwapTargetFormat";
        public const string SwapNone = "LeagueRuntimeCompanionSwapNone";
        public const string SwapConfirmed = "LeagueRuntimeCompanionSwapConfirmed";
        public const string SwapUnverified = "LeagueRuntimeCompanionSwapUnverified";
        public const string RerollShort = "LeagueRuntimeCompanionRerollShort";
        public const string RerollSuccess = "LeagueRuntimeCompanionRerollSuccess";
        public const string RerollUnverified = "LeagueRuntimeCompanionRerollUnverified";
        public const string MuteChampSelectShort = "LeagueRuntimeCompanionMuteChampSelectShort";
        public const string MuteChampSelectBusy = "LeagueRuntimeCompanionMuteChampSelectBusy";
        public const string MuteChampSelectFailed = "LeagueRuntimeCompanionMuteChampSelectFailed";
        public const string QuitChampSelectShort = "LeagueRuntimeCompanionQuitChampSelectShort";
        public const string QuitChampSelectTooltip = "LeagueRuntimeCompanionQuitChampSelectTooltip";
        public const string QuitChampSelectBusy = "LeagueRuntimeCompanionQuitChampSelectBusy";
        public const string QuitChampSelectSucceeded = "LeagueRuntimeCompanionQuitChampSelectSucceeded";
        public const string QuitChampSelectBlocked = "LeagueRuntimeCompanionQuitChampSelectBlocked";
        public const string QuitChampSelectFailed = "LeagueRuntimeCompanionQuitChampSelectFailed";
        public const string ItemSetPreparing = "LeagueRuntimeCompanionItemSetPreparing";
        public const string ItemSetUnavailable = "LeagueRuntimeCompanionItemSetUnavailable";
        public const string ItemSetSucceeded = "LeagueRuntimeCompanionItemSetSucceeded";
        public const string ItemSetBlocked = "LeagueRuntimeCompanionItemSetBlocked";
        public const string ItemSetFailed = "LeagueRuntimeCompanionItemSetFailed";
        public const string ItemSetConfirmTitle = "LeagueRuntimeCompanionItemSetConfirmTitle";
        public const string ItemSetConfirmFormat = "LeagueRuntimeCompanionItemSetConfirmFormat";
        public const string AllyTeam = "LeagueRuntimeCompanionAllyTeam";
        public const string EnemyTeam = "LeagueRuntimeCompanionEnemyTeam";
        public const string Composition = "LeagueRuntimeCompanionComposition";
        public const string DraftObservationInterrupted = "LeagueRuntimeCompanionDraftObservationInterrupted";
        public const string DraftPickedShort = "LeagueRuntimeCompanionDraftPickedShort";
        public const string DraftUnknownPosition = "LeagueRuntimeCompanionDraftUnknownPosition";
        public const string LocalPlayer = "LeagueRuntimeCompanionLocalPlayer";
        public const string RecentUse = "LeagueRuntimeCompanionRecentUse";
        public const string RecentUseLoading = "LeagueRuntimeCompanionRecentUseLoading";
        public const string RecentUseEmpty = "LeagueRuntimeCompanionRecentUseEmpty";
        public const string RecentUseUnavailable = "LeagueRuntimeCompanionRecentUseUnavailable";
        public const string RecentUseSampleFormat = "LeagueRuntimeCompanionRecentUseSampleFormat";
        public const string RecentUseResolvedFormat = "LeagueRuntimeCompanionRecentUseResolvedFormat";
        public const string RecentUseWinLossFormat = "LeagueRuntimeCompanionRecentUseWinLossFormat";
        public const string RecentUseKdaFormat = "LeagueRuntimeCompanionRecentUseKdaFormat";
        public const string WebSwapBusy = "LeagueRuntimeCompanionWebSwapBusy";
        public const string WebSwapSuccess = "LeagueRuntimeCompanionWebSwapSuccess";
        public const string WebSwapRejected = "LeagueRuntimeCompanionWebSwapRejected";
        public const string WebSwapFailed = "LeagueRuntimeCompanionWebSwapFailed";
        public const string WebApplyMissing = "LeagueRuntimeCompanionWebApplyMissing";
        public const string WebConfirmTitle = "LeagueRuntimeCompanionWebConfirmTitle";
        public const string WebConfirmFormat = "LeagueRuntimeCompanionWebConfirmFormat";
        public const string WebRunesLabel = "LeagueRuntimeCompanionWebRunesLabel";
        public const string WebSpellsLabel = "LeagueRuntimeCompanionWebSpellsLabel";
        public const string WebItemsLabel = "LeagueRuntimeCompanionWebItemsLabel";
        public const string WebPrepareFailed = "LeagueRuntimeCompanionWebPrepareFailed";
        public const string WebApplySuccess = "LeagueRuntimeCompanionWebApplySuccess";
        public const string WebApplyRejected = "LeagueRuntimeCompanionWebApplyRejected";
        public const string WebApplyFailed = "LeagueRuntimeCompanionWebApplyFailed";
    }

    internal static class LeagueRuntimeCompanionText
    {
        internal static string FormatTeamBoost(LeagueTeamBoostQuote quote, Func<string, string> copy)
        {
            if (quote == null) return copy(LeagueRuntimeCompanionUiTextKeys.TeamBoostUnavailable);
            if (quote.Unlocked) return copy(LeagueRuntimeCompanionUiTextKeys.TeamBoostUnlocked);
            var template = copy(LeagueRuntimeCompanionUiTextKeys.TeamBoostCost);
            return template.Replace("{0}", quote.Price.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Replace("{1}", quote.Balance.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        private static readonly Dictionary<string, string> Defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { LeagueRuntimeCompanionUiTextKeys.StarterItems, "出门装" },
            { LeagueRuntimeCompanionUiTextKeys.Boots, "鞋子" },
            { LeagueRuntimeCompanionUiTextKeys.CoreItems, "核心装备" },
            { LeagueRuntimeCompanionUiTextKeys.BuildWaiting, "等待当前英雄" },
            { LeagueRuntimeCompanionUiTextKeys.BuildLoading, "正在读取推荐" },
            { LeagueRuntimeCompanionUiTextKeys.BuildUnavailable, "当前推荐暂不可用" },
            { LeagueRuntimeCompanionUiTextKeys.ChampionWaiting, "等待你选定英雄" },
            { LeagueRuntimeCompanionUiTextKeys.SourceCache, "缓存" },
            { LeagueRuntimeCompanionUiTextKeys.AramBaseBalance, "大乱斗基础平衡" },
            { LeagueRuntimeCompanionUiTextKeys.MayhemAugments, "海克斯强化" },
            { LeagueRuntimeCompanionUiTextKeys.MayhemAugmentsLimited, "海克斯强化 · 数据不足" },
            { LeagueRuntimeCompanionUiTextKeys.Pin, "保持置顶" },
            { LeagueRuntimeCompanionUiTextKeys.Unpin, "取消置顶" },
            { LeagueRuntimeCompanionUiTextKeys.VoiceReminder, "倒计时语音提醒" },
            { LeagueRuntimeCompanionUiTextKeys.VoiceReminderSecond, "{0} 秒" },
            { LeagueRuntimeCompanionUiTextKeys.Collapse, "收起" },
            { LeagueRuntimeCompanionUiTextKeys.Expand, "展开" },
            { LeagueRuntimeCompanionUiTextKeys.ShowMore, "更多" },
            { LeagueRuntimeCompanionUiTextKeys.ShowLess, "收起" },
            { LeagueRuntimeCompanionUiTextKeys.ScrollForMore, "滚动查看更多对局建议" },
            { LeagueRuntimeCompanionUiTextKeys.WinShort, "胜" },
            { LeagueRuntimeCompanionUiTextKeys.PickShort, "登" },
            { LeagueRuntimeCompanionUiTextKeys.BanShort, "禁" },
            { LeagueRuntimeCompanionUiTextKeys.RankShort, "排名" },
            { LeagueRuntimeCompanionUiTextKeys.ImportItems, "导入装备" },
            { LeagueRuntimeCompanionUiTextKeys.ApplyShort, "应用" },
            { LeagueRuntimeCompanionUiTextKeys.ImportShort, "导入" },
            { LeagueRuntimeCompanionUiTextKeys.PreviousPage, "上一页" },
            { LeagueRuntimeCompanionUiTextKeys.NextPage, "下一页" },
            { LeagueRuntimeCompanionUiTextKeys.ChampionResolving, "正在读取英雄" },
            { LeagueRuntimeCompanionUiTextKeys.MasteryChoose, "熟练度最高" },
            { LeagueRuntimeCompanionUiTextKeys.MasteryChosen, "已换上已知熟练度最高的可用英雄" },
            { LeagueRuntimeCompanionUiTextKeys.MasteryUnavailable, "熟练度或换人结果未确认" },
            { LeagueRuntimeCompanionUiTextKeys.SwapMenu, "交换" },
            { LeagueRuntimeCompanionUiTextKeys.TeamBoostQuote, "查询团队增益" },
            { LeagueRuntimeCompanionUiTextKeys.TeamBoostCost, "团队增益：{0} RP，余额 {1} RP。仅查询，未扣费。" },
            { LeagueRuntimeCompanionUiTextKeys.TeamBoostUnlocked, "本局团队增益已解锁。" },
            { LeagueRuntimeCompanionUiTextKeys.TeamBoostUnavailable, "当前无法核实团队增益或余额。" },
            { LeagueRuntimeCompanionUiTextKeys.SwapChampion, "英雄交换" },
            { LeagueRuntimeCompanionUiTextKeys.SwapPosition, "位置交换" },
            { LeagueRuntimeCompanionUiTextKeys.SwapPickOrder, "选人顺序交换" },
            { LeagueRuntimeCompanionUiTextKeys.SwapAccept, "接受" },
            { LeagueRuntimeCompanionUiTextKeys.SwapDecline, "拒绝" },
            { LeagueRuntimeCompanionUiTextKeys.SwapCancel, "取消" },
            { LeagueRuntimeCompanionUiTextKeys.SwapClear, "清除记录" },
            { LeagueRuntimeCompanionUiTextKeys.SwapRequest, "发起交换" },
            { LeagueRuntimeCompanionUiTextKeys.SwapTargetFormat, " · {0}号位" },
            { LeagueRuntimeCompanionUiTextKeys.SwapNone, "暂无可处理的交换请求" },
            { LeagueRuntimeCompanionUiTextKeys.SwapConfirmed, "交换操作已确认" },
            { LeagueRuntimeCompanionUiTextKeys.SwapUnverified, "交换未确认，请查看客户端" },
            { LeagueRuntimeCompanionUiTextKeys.RerollShort, "重掷" },
            { LeagueRuntimeCompanionUiTextKeys.RerollSuccess, "已重掷英雄" },
            { LeagueRuntimeCompanionUiTextKeys.RerollUnverified, "重掷未确认，请查看客户端" },
            { LeagueRuntimeCompanionUiTextKeys.MuteChampSelectShort, "静音" },
            { LeagueRuntimeCompanionUiTextKeys.MuteChampSelectBusy, "正在静音…" },
            { LeagueRuntimeCompanionUiTextKeys.MuteChampSelectFailed, "静音失败" },
            { LeagueRuntimeCompanionUiTextKeys.QuitChampSelectShort, "退" },
            { LeagueRuntimeCompanionUiTextKeys.QuitChampSelectTooltip, "退出当前选人，保留大厅/队伍；游戏自身的秒退处罚仍可能生效" },
            { LeagueRuntimeCompanionUiTextKeys.QuitChampSelectBusy, "正在退出当前选人" },
            { LeagueRuntimeCompanionUiTextKeys.QuitChampSelectSucceeded, "已退出选人并保留大厅" },
            { LeagueRuntimeCompanionUiTextKeys.QuitChampSelectBlocked, "当前不在可退出的选人阶段" },
            { LeagueRuntimeCompanionUiTextKeys.QuitChampSelectFailed, "退出选人未确认成功" },
            { LeagueRuntimeCompanionUiTextKeys.ItemSetPreparing, "正在准备装备方案" },
            { LeagueRuntimeCompanionUiTextKeys.ItemSetUnavailable, "当前没有可导入的装备方案" },
            { LeagueRuntimeCompanionUiTextKeys.ItemSetSucceeded, "装备方案已导入" },
            { LeagueRuntimeCompanionUiTextKeys.ItemSetBlocked, "选人状态已变化" },
            { LeagueRuntimeCompanionUiTextKeys.ItemSetFailed, "装备方案导入失败" },
            { LeagueRuntimeCompanionUiTextKeys.ItemSetConfirmTitle, "导入装备方案" },
            { LeagueRuntimeCompanionUiTextKeys.ItemSetConfirmFormat, "{0}\n\n将导入 {1} 件推荐装备到英雄联盟推荐装备目录。\n仅写入 GGman 自有方案，是否继续？" },
            { LeagueRuntimeCompanionUiTextKeys.AllyTeam, "我方阵容" },
            { LeagueRuntimeCompanionUiTextKeys.EnemyTeam, "对方阵容" },
            { LeagueRuntimeCompanionUiTextKeys.Composition, "阵容分析" },
            { LeagueRuntimeCompanionUiTextKeys.DraftObservationInterrupted, "选人数据中断，连接状态未确认" },
            { LeagueRuntimeCompanionUiTextKeys.DraftPickedShort, "已选" },
            { LeagueRuntimeCompanionUiTextKeys.DraftUnknownPosition, "?" },
            { LeagueRuntimeCompanionUiTextKeys.LocalPlayer, "你" },
            { LeagueRuntimeCompanionUiTextKeys.RecentUse, "近期使用" },
            { LeagueRuntimeCompanionUiTextKeys.RecentUseLoading, "正在读取近期记录" },
            { LeagueRuntimeCompanionUiTextKeys.RecentUseEmpty, "近期暂无使用记录" },
            { LeagueRuntimeCompanionUiTextKeys.RecentUseUnavailable, "近期记录暂不可用" },
            { LeagueRuntimeCompanionUiTextKeys.RecentUseSampleFormat, "近 {0} 场中使用 {1} 场" },
            { LeagueRuntimeCompanionUiTextKeys.RecentUseResolvedFormat, "已解析 {0}/{1} 场" },
            { LeagueRuntimeCompanionUiTextKeys.RecentUseWinLossFormat, "{0}胜 {1}负" },
            { LeagueRuntimeCompanionUiTextKeys.RecentUseKdaFormat, "KDA {0} / {1} / {2}" },
            { LeagueRuntimeCompanionUiTextKeys.WebSwapBusy, "正在请求换英雄…" },
            { LeagueRuntimeCompanionUiTextKeys.WebSwapSuccess, "已提交换英雄请求" },
            { LeagueRuntimeCompanionUiTextKeys.WebSwapRejected, "换英雄未成功，请确认游戏内是否仍可交换" },
            { LeagueRuntimeCompanionUiTextKeys.WebSwapFailed, "换英雄请求失败" },
            { LeagueRuntimeCompanionUiTextKeys.WebApplyMissing, "没有可应用的数据或选人状态已改变" },
            { LeagueRuntimeCompanionUiTextKeys.WebConfirmTitle, "确认应用推荐" },
            { LeagueRuntimeCompanionUiTextKeys.WebConfirmFormat, "将向当前 LOL 客户端应用{0}。请确认当前选中的英雄及推荐来源。" },
            { LeagueRuntimeCompanionUiTextKeys.WebRunesLabel, "符文" },
            { LeagueRuntimeCompanionUiTextKeys.WebSpellsLabel, "召唤师技能" },
            { LeagueRuntimeCompanionUiTextKeys.WebItemsLabel, "出装方案" },
            { LeagueRuntimeCompanionUiTextKeys.WebPrepareFailed, "无法准备应用推荐" },
            { LeagueRuntimeCompanionUiTextKeys.WebApplySuccess, "推荐已应用" },
            { LeagueRuntimeCompanionUiTextKeys.WebApplyRejected, "未成功应用：请确认符文页或英雄状态" },
            { LeagueRuntimeCompanionUiTextKeys.WebApplyFailed, "应用失败或选人状态已变化" }
        };

        internal static string SwapKindKey(LeagueDraftSwapKind kind)
        {
            return kind == LeagueDraftSwapKind.Champion ? LeagueRuntimeCompanionUiTextKeys.SwapChampion :
                kind == LeagueDraftSwapKind.Position ? LeagueRuntimeCompanionUiTextKeys.SwapPosition :
                LeagueRuntimeCompanionUiTextKeys.SwapPickOrder;
        }

        internal static string SwapActionKey(LeagueDraftSwapAction action)
        {
            return action == LeagueDraftSwapAction.Accept ? LeagueRuntimeCompanionUiTextKeys.SwapAccept :
                action == LeagueDraftSwapAction.Decline ? LeagueRuntimeCompanionUiTextKeys.SwapDecline :
                action == LeagueDraftSwapAction.Clear ? LeagueRuntimeCompanionUiTextKeys.SwapClear :
                action == LeagueDraftSwapAction.Request ? LeagueRuntimeCompanionUiTextKeys.SwapRequest :
                LeagueRuntimeCompanionUiTextKeys.SwapCancel;
        }

        public static string Get(UiTextCatalog ui, string key)
        {
            string fallback;
            if (!Defaults.TryGetValue(key ?? string.Empty, out fallback)) fallback = string.Empty;
            return ui == null ? fallback : ui.Get(key, fallback);
        }

        internal static IReadOnlyDictionary<string, string> DefaultsForSmokeTest()
        {
            return Defaults;
        }
    }
}
