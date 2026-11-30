namespace FACM.League
{
    internal static class LeagueGameRepairUiText
    {
        public const string Title = "游戏修复";
        public const string Hint = "游戏运行期间遇到客户端窗口、大厅或结算异常时使用。";
        public const string WindowGroup = "客户端窗口";
        public const string LobbyGroup = "大厅 / 客户端";
        public const string UxSettingsHint = "读取或修改英雄联盟客户端自身设置，修改仅在空闲大厅执行。";
        public const string UxStatus = "查询客户端性能设置";
        public const string UxLowOn = "开启客户端低配模式";
        public const string UxLowOff = "关闭客户端低配模式";
        public const string UxMotionOn = "减少客户端动画";
        public const string UxMotionOff = "恢复客户端动画";
        public const string UxUnloadOn = "游戏中关闭大厅";
        public const string UxUnloadOff = "游戏中保留大厅";
        public const string QueueMinimize = "排队自动最小化";
        public const string QueueMinimizeDisable = "关闭排队自动最小化";
        public const string QueueMinimizeHint = "排队时最小化大厅，离开排队时恢复由本功能最小化的窗口，不抢占焦点。";
        public const string WindowPin = "大厅置顶";
        public const string WindowPinHint = "将实际大厅窗口置顶，不抢占焦点。";
        public const string WindowUnpin = "取消大厅置顶";
        public const string WindowUnpinHint = "取消实际大厅窗口的置顶状态。";
        public const string WindowCenter = "大厅居中";
        public const string WindowCenterHint = "在当前显示器工作区内居中，不改变窗口大小。";
        public const string WindowNextMonitor = "移动到下一显示器";
        public const string WindowNextMonitorHint = "保持窗口大小，移动到下一显示器工作区。";
        public const string WindowSmaller = "缩小大厅";
        public const string WindowSmallerHint = "在当前显示器内按比例缩小实际大厅窗口。";
        public const string WindowLarger = "放大大厅";
        public const string WindowLargerHint = "在当前显示器内按比例放大实际大厅窗口。";
        public const string WindowSavePlacement = "记住大厅位置";
        public const string WindowSavePlacementHint = "保存当前显示器、窗口位置和尺寸，仅存于本机。";
        public const string WindowLoadPlacement = "恢复记忆位置";
        public const string WindowLoadPlacementHint = "按当前显示器工作区恢复保存的窗口位置和尺寸。";
        public const string WindowBorderless = "大厅无边框";
        public const string WindowBorderlessHint = "移除大厅系统窗口边框，保留其他窗口样式。";
        public const string WindowOpacity85 = "大厅不透明度 85%";
        public const string WindowOpacity85Hint = "仅调整大厅窗口的整体不透明度。";
        public const string WindowOpacity70 = "大厅不透明度 70%";
        public const string WindowOpacity70Hint = "降低大厅窗口的整体不透明度。";
        public const string WindowAppearanceReset = "还原大厅外观";
        public const string WindowAppearanceResetHint = "恢复本次会话修改的边框及不透明度。";
        public const string WindowReset = "还原大厅窗口设置";
        public const string WindowResetHint = "还原本次会话的置顶及位置调整，保留手动变更。";
        public const string FixNow = "立即修复窗口";
        public const string FixNowHint = "按当前显示器、窗口状态与合理尺寸原生修复客户端窗口。";
        public const string FixAuto = "自动修复窗口";
        public const string FixAutoDisable = "关闭自动修复";
        public const string FixAutoHint = "监听客户端窗口变化；仅在检测到异常后处理，不常驻轮询。";
        public const string SkipSettlement = "跳过卡结算";
        public const string SkipSettlementHint = "通过 GGman 当前客户端连接跳过卡住、持续转圈的结算页面。";
        public const string RestartUx = "重启客户端界面";
        public const string RestartUxHint = "重新加载 LeagueClient UX；不结束正在进行的游戏进程。";
        public const string ExitGame = "一键结束游戏";
        public const string ExitGameHint = "结束当前英雄联盟游戏进程；与“跳过卡结算”是两个不同功能。";
        public const string Ready = "准备就绪 · 游戏修复已由 GGman 原生接管";
        public const string ExitSuccess = "已结束当前游戏进程";
        public const string ExitNoTarget = "当前没有检测到正在运行的游戏进程";
        public const string ExitFailed = "结束游戏进程失败，请查看日志";
        public const string ActionFailed = "执行失败，请查看日志";
        public const string Facm = "GGman";
    }
}
