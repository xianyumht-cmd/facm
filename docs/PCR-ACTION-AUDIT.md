# PCR #382 · 动作处置与离线验收草案

## 当前验收状态

|工作项|结论|下一道门|
|---|---|---|
|审计和治理|本草稿已记录 Native 与 Glass 动作、共享消费者、处置候选和离线证据。在项目指南加入版本对照、保留差异化和发布边界。|官方同版本等价证据仍缺，不签发任何基础入口的移除资格。|
|高级战绩|离线通过同编号跨区迟到结果、旧导出资格、Native 窗体返回、两端搜索子集、路由取消和模拟可见性。|保留普通战绩、共享数据层和选人助手；不以这些结果推断官方完全等价或真实窗口无后台开销。|
|好友批量结果|[独立草稿 #385](https://github.com/xianyumht-cmd/facm/pull/385) 的 `5fb208f` 五项检查全过；保留上限 8、逐项请求与回读、失败即停，只增加内存内结果。|待独立评审和发布授权；既不是线上能力，也不解除批量保护。|
|离线锁与后续|保留已确认的状态锁定路径；真实国服验收仍后置。|优先补本仓内可授权、可离线复查的证据；#383 仍后置，不顺手扩大范围。|

生产依据为 [main 0520c569](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/docs/PROJECT_STATE.md)，正式更新提交为 3.5.98。候选依据为 [#374 的台账](https://github.com/xianyumht-cmd/facm/blob/ecbae60851a7bef2a0d873606d178eaaaf3ee47e/docs/lcu/CAPABILITY-LEDGER.md)，head 为 ecbae60851a7bef2a0d873606d178eaaaf3ee47e。#374 开放且未合并，变更触及好友、Glass、台账、存储和诊断。PCR 单独成文。#383 在 PCR 之后。本文是产品决策输入。

**证据和决策口径。** 下列生产项表示该提交具有入口或实现。每行官方同版本国服 UI 的入口、步骤和结果均待证；好友逐项删除、鼠标移动恢复在线是 #382 记录的用户观察，缺少可绑定版本的材料。历史 JS 定位和离线 fixture 只能证明契约或投影。未找到同版本材料时暂缓撤除；数据、后台消费者和回归须逐一签出。保留表示保护其用户任务；合并及撤除候选均须产品验收。

> 更新：下文「首个实施切片」已形成独立草稿 #385；最新的合并反证、双端离线 fixture 与下一项准入决定见本页「补审」。

## 优先链路

|动作 ID / 入口|实现、依赖与现状|建议处置与离线判据|
|---|---|---|
|PCR-H1 首页/侧栏「我的战绩」→最近一局|Glass player 支持排序、过滤和更多；Native LeaguePlayerForm.LoadRecentMatchesAsync 经 LeaguePlayerDataService。过滤后的首行未必是最近一局。|基础列表独立入口为合并候选。固定两场、倒序和战绩相同但区域不同的 fixture，验证明确选中同区域同局。空列表不得打开旧局。|
|PCR-H2 选择对局→高级复盘|Glass player-advanced，UnifiedWorkspaceHistoryAdapter.SyncAdvancedList 与 HistoryDetailAdapter；Native ShowSelectedDetailAsync 检查选中记录及 Ready。|保留选择器和共享页。已有页面跳转与传递确切比赛键分开验收。换号、刷新、翻页、取消或无详情时不展示上一场。|
|PCR-H3 切换玩家、指标或跨区→详情、时间线、导出|RegionalHistoryAdapter 持有区域查询结果。高级页有服务器、Riot ID、分析、时间线、JSON 和图片操作；Native 自身和远程页复用玩家数据。|保留增量。按需取详情，测试无数据、延迟旧响应、区域同号；选人助手及 #374 D4 保留其源契约，不能为简化列表而删缓存。|
|PCR-H4 查看目录 / 下载或观看回放|高级页由所选场次驱动。普通回放入口可能重叠；选择上下文亦用于高级分析。|普通启动动作待证；用目录缺失、未下载、未选局验证禁用与反馈。|
|PCR-S1 好友管理→筛选、选择、加入名单|Native LeagueSocialPanel；Glass efficiency/social，socialBatchAdd；二者用当前 roster。MaximumBatchRemoval=8。|保留。空、重复、第八与第九个、申请行、换号分别验证；筛选变化不改变已选目标身份。|
|PCR-S2 预览→移出某项→取消|Native _batch 和 Glass socialBatchList 独立于当前搜索。Glass browser fixture 有加入、移出、revision 变化清空断言。|保留预览和撤销。取消前写次数为零；刷新后不得沿用旧索引。|
|PCR-S3 明确提交名单|Native _batchDelete→ExecuteAsync；Glass socialBatchDelete 发送版本和索引，QuickToolsAdapter 将请求交给相同业务层。当前按钮就是最后提交点，所查处理器未见第二次确认弹窗。|保留显式确认；若设计引入独立确认页，以冻结的名单和数量显示，返回不写、双击只提交一次、过期后重新选择。|
|PCR-S4 收到逐项结果|LeagueSocialManagementService.RemoveFriendsAsync 串行，按 ID 与 PUUID 重定位，检查 owner、指纹并回读；25 秒总预算，单项未确认即停。两端接收 result.Status() 和快照，目前是汇总。|保留。fixture A 已确认/B 未核实/C 未执行，分别断言回读、停止点、无重发、双方展示一致。逐项展示有缺口；禁止把后两项都显示成删除失败。|
|PCR-O1 高级自动化→保持对好友不可见→查看开关|Glass advancedOffline 映射 offlineLocked。LeagueOfflineStatusLockController.Configure/ObserveInitial 与事件观察使用 LeaguePresenceService。启用时可纠正初始在线；开关意图与服务端状态分开。|保留。默认关；初始离线零写，初始在线确认后呈现；未核实不显示成功。|
|PCR-O2 状态漂移→纠正|ObserveEventAsync 核实来源会话、观察值，再按当前状态有条件写入；30 秒最多三次，拒绝或无法确认停止。|保留。旧事件、写前状态改变、重复离线和断线不得写；稳定状态不增加轮询。|
|PCR-O3 解除→主动选在线 / 换号 / 断开|Configure 与连接代际取消旧请求；解除是停止纠正，恢复在线是独立的 presence 动作。|保留随时解除。对正在读取时关闭、旧响应晚到、A→B、重新连接分别断言旧会话零写。读取已保存偏好与客户端当前状态分开。|

源码见 [Native 好友](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeagueSocialPanel.cs)、[共享删除](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeagueSocialManagementService.cs)、[离线控制器](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeagueOfflineStatusLockController.cs)、[Native 战绩](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeaguePlayerForm.cs)、[Glass 工作区](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/Presentation/Glass/GGman-Unified-Workspace.html)。

### Native 入口和现有复用点

ShellMenuGroups.CreateRootGroup 将 League 根入口交给 LeagueHubUiBridge；旧 AddLeagueAction 不注册 Shell 子菜单。LeagueHubForm.VisibleRoutes 的九项为 Dashboard、Player、Live、Recommendation、Mayhem、Efficiency、Presence、Repair、Profile。其用户动作分别为查看工作台、查玩家、看实时信息、查推荐、查海斗、配置效率工具、切换在线状态、修复客户端、查看个人资料。Native 战绩复盘从选中行进入 LeagueEncounterMatchScoreboardDialog；ShowSelectedDetailAsync 在异步返回后再次核对会话与所选对象。锁定开关在 LeagueEfficiencyForm 的 _offlineLock，写入 UpdateLockOfflineStatus；LeaguePresenceForm 的 Offline 是单次操作。自动回复与离线锁共享事件流，关闭其一时须保留另一项的订阅。

LeagueResearchIntegrationSmokeTest.ValidateFriendBatchRemoval 已含重复选择零写、删除第一项后索引位移、第二项拒绝、换号、未确认不重发、外部消失不计成功及取消。扩充验收应优先检查两端如何呈现这些现有结果。

## 导航与数据责任

提议将最近一局和历史列表作为高级战绩的两个入口状态；好友管理直接进入可筛选名单；隐身锁的启停和当前结果在同一视图。普通在线状态留作手动选择。首页、侧栏、搜索、菜单、快捷键和旧路由应解析到相同任务，并保留返回路径。独立预览、确认和结果属于高级任务内部步骤。

|候选范围|需要保留的消费者与成本|实施前检查|
|---|---|---|
|基础战绩、普通赛后统计、普通回放|历史页缓存、详情、区域服务、导出、选人和候选 D4；分页与跨区请求|记录按用户动作的查询次数、切页取消和数据去重。|
|好友、聊天、房间、普通资料|名单、会话、好友提醒、批量删除、归档、邀请自动化、锁定事件共用会话及身份|保留数据与订阅生命期；切换 owner 后旧界面和选择全部失效。|
|商城、资产、任务、战利品|普通浏览可能重合；批量动作仍依赖分页、数量、资格、显式确认、拒绝及回读|普通入口仅列撤除候选；部分成功、未知结果、过期价格不可自动再提交；#383 单列。|
|官方推荐、赛后社交与设置|普通展示/手动行为暂缓，GGman 已有分析、规则、同步与自动化分别保留|对默认关、切换阶段、缺字段和共享配置做回归；缺数据保持未知。|
|维护、优化、海斗、云同步、标签与遇见历史|GGman 自有数据、用户设置及生命周期；共享 DLM 负责保护数据|只能凭独占消费者清单决定停任务。记录任务/请求差值，未测量不报性能收益。|

## 正式版入口盘点

下表由固定提交的 sidebarList 按显示顺序取出。23 个 Shard 路由、37 个侧栏入口，其中 14 个带 section。子入口复用父 Shard。首页、搜索和页面内部可重复导航；下面的控件表另列这些触发点。

|入口|路由与子定位|初步处置|
|---|---|---|
|N1 实时对局|`live`|保留入口或所承载任务|
|N2 我的战绩|`player`|合并候选；保留原导航兼容与共享数据|
|N3 高级战绩|`player-advanced`|保留入口或所承载任务|
|N4 海斗攻略|`mayhem`|保留入口或所承载任务|
|N5 出装推荐|`recommendation`|按下方具体操作评估普通入口；高级消费者保留|
|N6 替补席|`live-advanced`|保留入口或所承载任务|
|N7 选人助手|`live / companion`|保留入口或所承载任务|
|N8 高光捕获|`live / highlight`|保留入口或所承载任务|
|N9 快捷工具|`efficiency`|保留入口或所承载任务|
|N10 自动选禁|`auto-selection`|保留入口或所承载任务|
|N11 排队设置|`matchmaking-settings`|保留入口或所承载任务|
|N12 赛后处理|`postgame-settings`|保留入口或所承载任务|
|N13 快捷消息|`quick-messages`|保留入口或所承载任务|
|N14 高级自动化|`efficiency-advanced`|保留入口或所承载任务|
|N15 房间管理|`efficiency / room`|按下方具体操作评估普通入口；高级消费者保留|
|N16 好友管理|`efficiency / social`|保留入口或所承载任务|
|N17 会话管理|`efficiency / chat`|按下方具体操作评估普通入口；高级消费者保留|
|N18 在线状态|`presence`|按下方具体操作评估普通入口；高级消费者保留|
|N19 个性资料|`presence-advanced`|按下方具体操作评估普通入口；高级消费者保留|
|N20 资产总览|`efficiency / assets`|按下方具体操作评估普通入口；高级消费者保留|
|N21 战利品|`efficiency / loot`|按下方具体操作评估普通入口；高级消费者保留|
|N22 任务奖励|`efficiency / missions`|按下方具体操作评估普通入口；高级消费者保留|
|N23 商城|`efficiency / store`|按下方具体操作评估普通入口；高级消费者保留|
|N24 活动奖励|`efficiency / events`|按下方具体操作评估普通入口；高级消费者保留|
|N25 客户端状态|`client-status`|保留入口或所承载任务|
|N26 LOL 工作台|`dashboard`|合并候选；保留原导航兼容与共享数据|
|N27 完整工作台|`dashboard-advanced`|合并候选；保留原导航兼容与共享数据|
|N28 游戏修复|`repair`|保留入口或所承载任务|
|N29 窗口管理|`repair / window`|保留入口或所承载任务|
|N30 性能设置|`repair / performance`|保留入口或所承载任务|
|N31 客户端设置|`repair / settings`|按下方具体操作评估普通入口；高级消费者保留|
|N32 故障记录|`repair / incidents`|保留入口或所承载任务|
|N33 清理修复|`cleanup`|保留入口或所承载任务|
|N34 我的 GGman|`profile`|保留入口或所承载任务|
|N35 皮肤与桌宠|`appearance`|保留入口或所承载任务|
|N36 云同步|`cloud-sync`|保留入口或所承载任务|
|N37 更新中心|`updates`|保留入口或所承载任务|

### 按界面操作核对

以下枚举静态按钮、选择框与输入框。按钮可触发写入，选择框通常只构造上下文；动态列表、系统菜单、Native 专属操作不计入此静态控件数。表内“待证”均要求补官方版本、入口与完整步骤。动作可复用上面的领域消费者与验收门槛。

|位置|可定位的动作 / 控件|处置|
|---|---|---|
|C1 shell| `sidebarToggle / sidebar-toggle`|保留，等待具体重叠证据|
|C2 shell| `homeTopStatus / client-status`|保留，等待具体重叠证据|
|C3 shell|⌂ `homeTop / home`|保留，等待具体重叠证据|
|C4 shell|‹ `back`|保留，等待具体重叠证据|
|C5 shell|⌂ `home`|保留，等待具体重叠证据|
|C6 shell|× `close`|保留，等待具体重叠证据|
|C7 other|⌂ `home`|保留，等待具体重叠证据|
|C8 other| `toolSearch`|保留所需输入/选择上下文|
|C9 other|‹ `sidebar-toggle`|保留，等待具体重叠证据|
|C10 other| `live`|保留，等待具体重叠证据|
|C11 other| `player`|保留，等待具体重叠证据|
|C12 other| `player-advanced`|保留，等待具体重叠证据|
|C13 other| `mayhem`|保留，等待具体重叠证据|
|C14 other| `recommendation`|保留，等待具体重叠证据|
|C15 other| `live-advanced`|保留，等待具体重叠证据|
|C16 other| `live / companion`|保留，等待具体重叠证据|
|C17 other| `live / highlight`|保留，等待具体重叠证据|
|C18 other| `efficiency`|保留，等待具体重叠证据|
|C19 other| `auto-selection`|保留，等待具体重叠证据|
|C20 other| `matchmaking-settings`|保留，等待具体重叠证据|
|C21 other| `postgame-settings`|保留，等待具体重叠证据|
|C22 other| `quick-messages`|保留，等待具体重叠证据|
|C23 other| `efficiency-advanced`|保留，等待具体重叠证据|
|C24 other| `efficiency / room`|普通单步待证；检查共享消费者|
|C25 other| `efficiency / social`|普通单步待证；检查共享消费者|
|C26 other| `efficiency / chat`|保留，等待具体重叠证据|
|C27 other| `presence`|普通单步待证；检查共享消费者|
|C28 other| `presence-advanced`|普通单步待证；检查共享消费者|
|C29 other| `efficiency / assets`|保留，等待具体重叠证据|
|C30 other| `efficiency / loot`|普通单步待证；检查共享消费者|
|C31 other| `efficiency / missions`|普通单步待证；检查共享消费者|
|C32 other| `efficiency / store`|普通单步待证；检查共享消费者|
|C33 other| `efficiency / events`|保留，等待具体重叠证据|
|C34 other| `client-status`|保留，等待具体重叠证据|
|C35 other| `dashboard`|保留，等待具体重叠证据|
|C36 other| `dashboard-advanced`|保留，等待具体重叠证据|
|C37 other| `repair`|保留，等待具体重叠证据|
|C38 other| `repair / window`|保留，等待具体重叠证据|
|C39 other| `repair / performance`|保留，等待具体重叠证据|
|C40 other| `repair / settings`|保留，等待具体重叠证据|
|C41 other| `repair / incidents`|保留，等待具体重叠证据|
|C42 other| `cleanup`|保留，等待具体重叠证据|
|C43 other| `profile`|保留，等待具体重叠证据|
|C44 other| `appearance`|保留，等待具体重叠证据|
|C45 other| `cloud-sync`|保留，等待具体重叠证据|
|C46 other| `updates`|保留，等待具体重叠证据|
|C47 home|客户端状态 `sceneShortcut / client-status`|保留，等待具体重叠证据|
|C48 home|详细设置 › `efficiency`|保留，等待具体重叠证据|
|C49 home| `autoAccept`|保留，等待具体重叠证据|
|C50 home| `autoPick`|保留，等待具体重叠证据|
|C51 home| `autoHonor`|保留，等待具体重叠证据|
|C52 home| `autoReturn`|保留，等待具体重叠证据|
|C53 home|恢复窗口 `window`|保留，等待具体重叠证据|
|C54 home|恢复大厅界面 `restart`|保留，等待具体重叠证据|
|C55 home|关闭大厅 `close-lobby`|保留，等待具体重叠证据|
|C56 home| `live`|保留，等待具体重叠证据|
|C57 home| `player`|保留，等待具体重叠证据|
|C58 home| `mayhem`|保留，等待具体重叠证据|
|C59 home| `cleanup`|保留，等待具体重叠证据|
|C60 clientStatus|检查启动就绪状态 `startupDiagnosticCheck / startup-diagnostics`|保留，等待具体重叠证据|
|C61 clientStatus|打开完整 LOL 工作台 `dashboard`|保留，等待具体重叠证据|
|C62 clientStatus|在线状态工具 `presence`|普通单步待证；检查共享消费者|
|C63 quicktools|快捷操作 `insight-close`|保留，等待具体重叠证据|
|C64 quicktools|数据概览 `insight-open`|保留，等待具体重叠证据|
|C65 quicktools| `close-lobby`|保留，等待具体重叠证据|
|C66 quicktools| `exit`|保留，等待具体重叠证据|
|C67 quicktools| `restart`|保留，等待具体重叠证据|
|C68 quicktools| `window`|保留，等待具体重叠证据|
|C69 quicktools| `autoSearch`|保留，等待具体重叠证据|
|C70 quicktools| `autoAccept`|保留，等待具体重叠证据|
|C71 quicktools| `autoReconnect`|保留，等待具体重叠证据|
|C72 quicktools| `autoHonor`|保留，等待具体重叠证据|
|C73 quicktools| `autoReturn`|保留，等待具体重叠证据|
|C74 quicktools| `closeLobbyHotkey`|保留所需输入/选择上下文|
|C75 quicktools| `exitGameHotkey`|保留所需输入/选择上下文|
|C76 quicktools|保存快捷键 `hotkeys-save`|保留，等待具体重叠证据|
|C77 quicktools|排队设置 `matchmaking-settings`|保留，等待具体重叠证据|
|C78 quicktools|自动选禁 `auto-selection`|保留增量或安全环节|
|C79 quicktools|赛后处理 `postgame-settings`|保留，等待具体重叠证据|
|C80 quicktools|高级工具 `efficiency-advanced`|保留增量或安全环节|
|C81 quicktools|刷新 `insight-refresh`|保留，等待具体重叠证据|
|C82 quicktools|房间管理 `read`|保留，等待具体重叠证据|
|C83 quicktools|社交管理 `read`|保留，等待具体重叠证据|
|C84 quicktools|会话管理 `read`|保留，等待具体重叠证据|
|C85 quicktools|刷新房间 `read`|保留，等待具体重叠证据|
|C86 quicktools| `roomQueue`|保留所需输入/选择上下文|
|C87 quicktools|创建/切换队列 `Queue`|保留，等待具体重叠证据|
|C88 quicktools|退出房间 `Leave`|保留，等待具体重叠证据|
|C89 quicktools| `roomCustomQueue`|保留所需输入/选择上下文|
|C90 quicktools| `roomCustomSize`|保留所需输入/选择上下文|
|C91 quicktools| `roomCustomPolicy`|保留所需输入/选择上下文|
|C92 quicktools| `roomCustomName`|保留所需输入/选择上下文|
|C93 quicktools| `roomCustomPassword`|保留所需输入/选择上下文|
|C94 quicktools|创建自定义 `CustomQueue`|保留，等待具体重叠证据|
|C95 quicktools|传统峡谷5v5 `CustomCreate`|保留，等待具体重叠证据|
|C96 quicktools|开始选人 `CustomStart`|保留，等待具体重叠证据|
|C97 quicktools| `roomMember`|保留所需输入/选择上下文|
|C98 quicktools|踢出队员 `Kick`|保留，等待具体重叠证据|
|C99 quicktools|转让队长 `Promote`|保留，等待具体重叠证据|
|C100 quicktools| `roomFriend`|保留所需输入/选择上下文|
|C101 quicktools|加入队伍 `JoinFriend`|保留，等待具体重叠证据|
|C102 quicktools|邀请好友 `InviteFriend`|保留，等待具体重叠证据|
|C103 quicktools| `roomBotChoice`|保留所需输入/选择上下文|
|C104 quicktools| `roomBotTeam`|保留所需输入/选择上下文|
|C105 quicktools|添加人机 `BotAdd`|保留，等待具体重叠证据|
|C106 quicktools| `roomBot`|保留所需输入/选择上下文|
|C107 quicktools|修改人机 `BotEdit`|保留，等待具体重叠证据|
|C108 quicktools|移除人机 `BotRemove`|保留，等待具体重叠证据|
|C109 quicktools|授予邀请权限 `GrantInvite`|保留，等待具体重叠证据|
|C110 quicktools|撤销邀请权限 `RevokeInvite`|保留，等待具体重叠证据|
|C111 quicktools| `roomFirstRole`|保留所需输入/选择上下文|
|C112 quicktools| `roomSecondRole`|保留所需输入/选择上下文|
|C113 quicktools|设置位置 `Positions`|保留，等待具体重叠证据|
|C114 quicktools|进入观战位 `Spectator`|保留，等待具体重叠证据|
|C115 quicktools|刷新社交 `read`|保留，等待具体重叠证据|
|C116 quicktools| `socialSearch`|保留所需输入/选择上下文|
|C117 quicktools| `socialSort`|保留所需输入/选择上下文|
|C118 quicktools| `socialFilter`|保留所需输入/选择上下文|
|C119 quicktools| `socialTarget`|保留所需输入/选择上下文|
|C120 quicktools| `socialGroup`|保留所需输入/选择上下文|
|C121 quicktools| `socialText`|保留所需输入/选择上下文|
|C122 quicktools|添加好友 `Request`|保留，等待具体重叠证据|
|C123 quicktools|接受请求 `Accept`|保留，等待具体重叠证据|
|C124 quicktools|拒绝请求 `Reject`|保留，等待具体重叠证据|
|C125 quicktools|取消请求 `Cancel`|保留，等待具体重叠证据|
|C126 quicktools|新建分组 `CreateGroup`|保留，等待具体重叠证据|
|C127 quicktools|重命名分组 `RenameGroup`|保留，等待具体重叠证据|
|C128 quicktools|删除空分组 `RemoveGroup`|保留，等待具体重叠证据|
|C129 quicktools|展开/折叠 `ToggleGroup`|保留，等待具体重叠证据|
|C130 quicktools|移动好友 `MoveFriend`|保留，等待具体重叠证据|
|C131 quicktools|保存备注 `SetNote`|保留，等待具体重叠证据|
|C132 quicktools|删除好友 `RemoveFriend`|保留，等待具体重叠证据|
|C133 quicktools|加入待删除 `socialBatchAdd`|保留增量或安全环节|
|C134 quicktools| `socialBatchList`|保留增量或安全环节|
|C135 quicktools|从名单移出 `socialBatchUnmark`|保留增量或安全环节|
|C136 quicktools|删除名单中的好友 `socialBatchDelete`|保留增量或安全环节|
|C137 quicktools|开启上下线提醒 `FriendPresenceOn`|普通单步待证；检查共享消费者|
|C138 quicktools|关闭上下线提醒 `FriendPresenceOff`|普通单步待证；检查共享消费者|
|C139 quicktools|打开所选好友私聊 `OpenFriendChat`|保留，等待具体重叠证据|
|C140 quicktools|屏蔽玩家 `Block`|保留，等待具体重叠证据|
|C141 quicktools|解除屏蔽 `Unblock`|保留，等待具体重叠证据|
|C142 quicktools|刷新会话 `read`|保留，等待具体重叠证据|
|C143 quicktools| `conversationTarget`|保留所需输入/选择上下文|
|C144 quicktools|查看记录 `View`|保留，等待具体重叠证据|
|C145 quicktools|切换会话 `Activate`|保留，等待具体重叠证据|
|C146 quicktools|取消当前会话 `Deactivate`|保留，等待具体重叠证据|
|C147 quicktools| `conversationDisplayKeywords`|保留所需输入/选择上下文|
|C148 quicktools| `conversationPreset`|保留所需输入/选择上下文|
|C149 quicktools|填入 `preset`|保留，等待具体重叠证据|
|C150 quicktools|发送 `Send`|保留，等待具体重叠证据|
|C151 quicktools|保存会话到本地 `ArchiveSave`|保留，等待具体重叠证据|
|C152 quicktools| `conversationArchiveQuery`|保留所需输入/选择上下文|
|C153 quicktools|搜索 `ArchiveSearch`|保留，等待具体重叠证据|
|C154 quicktools|导出搜索结果 `ArchiveExport`|保留增量或安全环节|
|C155 quicktools| `conversationArchiveConfirm`|保留所需输入/选择上下文|
|C156 quicktools|删除本地历史 `ArchiveClear`|保留，等待具体重叠证据|
|C157 quicktools|赛后玩家操作 `read`|保留，等待具体重叠证据|
|C158 quicktools| `postgameSocialPlayer`|保留所需输入/选择上下文|
|C159 quicktools|添加好友 `Request`|保留，等待具体重叠证据|
|C160 quicktools|屏蔽玩家 `Block`|保留，等待具体重叠证据|
|C161 quicktools|解除屏蔽 `Unblock`|保留，等待具体重叠证据|
|C162 quicktools|提交举报 `Report`|保留，等待具体重叠证据|
|C163 quicktools|查看本局回顾 `postgameReviewButton / postgame-review`|保留，等待具体重叠证据|
|C164 quicktools|上一页 `postgameReviewPrevious / -1`|保留，等待具体重叠证据|
|C165 quicktools|下一页 `postgameReviewNext / 1`|保留，等待具体重叠证据|
|C166 quicktools| `rewardKind`|保留所需输入/选择上下文|
|C167 quicktools| `rewardFilter`|保留所需输入/选择上下文|
|C168 quicktools|刷新库存 `lootRefresh`|普通单步待证；检查共享消费者|
|C169 quicktools|批量清除新增标记 `lootAckBatch`|保留增量或安全环节|
|C170 quicktools|资产总览 `assetRead`|保留，等待具体重叠证据|
|C171 quicktools|查看里程碑 `lootMilestones`|普通单步待证；检查共享消费者|
|C172 quicktools|批量分解 `massPreview`|保留，等待具体重叠证据|
|C173 quicktools|查看任务 `objectivesRead`|保留，等待具体重叠证据|
|C174 quicktools|系列任务目录 `seriesRead`|保留，等待具体重叠证据|
|C175 quicktools|批量领取单选任务 `missionClaimBatch`|保留增量或安全环节|
|C176 quicktools|全部标记已查看 `missionViewedAll`|普通单步待证；检查共享消费者|
|C177 quicktools|查看进度奖励 `progressRead`|保留，等待具体重叠证据|
|C178 quicktools|查看活动奖励 `eventRead`|保留，等待具体重叠证据|
|C179 quicktools|查看商城 `storeRead`|普通单步待证；检查共享消费者|
|C180 advancedDashboardPage|读取当前复活状态 `dashboard-respawn-refresh / advancedRespawnRefresh`|保留，等待具体重叠证据|
|C181 advancedDashboardPage|刷新全部工作台信息 `refresh-dashboard`|保留，等待具体重叠证据|
|C182 advancedDashboardPage|实时对局 `live`|保留，等待具体重叠证据|
|C183 advancedDashboardPage|我的战绩 `player`|保留，等待具体重叠证据|
|C184 dashboardPage|读取最新状态 `refresh-dashboard / refreshDashboard`|保留，等待具体重叠证据|
|C185 dashboardPage|我的战绩 `player`|保留，等待具体重叠证据|
|C186 dashboardPage|实时对局 `live`|保留，等待具体重叠证据|
|C187 dashboardPage|完整工作台 `dashboard-advanced`|保留，等待具体重叠证据|
|C188 profileCustomizationPage| `profileChampion`|保留所需输入/选择上下文|
|C189 profileCustomizationPage| `profileSkin`|保留所需输入/选择上下文|
|C190 profileCustomizationPage|读取英雄目录 `profile-customization-refresh`|保留，等待具体重叠证据|
|C191 profileCustomizationPage|应用选中背景 `profileSkinApply / skin`|保留，等待具体重叠证据|
|C192 profileCustomizationPage|移除段位徽章 `crest`|保留，等待具体重叠证据|
|C193 profileCustomizationPage|清除挑战代币 `tokens`|保留，等待具体重叠证据|
|C194 profileCustomizationPage|清除表情配置 `emotes`|保留，等待具体重叠证据|
|C195 profileCustomizationPage|恢复上赛季旗帜 `banner`|保留，等待具体重叠证据|
|C196 profileCustomizationPage|完整工作台 `dashboard-advanced`|保留，等待具体重叠证据|
|C197 presencePage|在线 `Online`|普通单步待证；检查共享消费者|
|C198 presencePage|离开 `Away`|普通单步待证；检查共享消费者|
|C199 presencePage|勿扰 `DoNotDisturb`|普通单步待证；检查共享消费者|
|C200 presencePage|手机在线 `Mobile`|普通单步待证；检查共享消费者|
|C201 presencePage|离线 `Offline`|保留增量或安全环节|
|C202 presencePage|游戏中 `DisplayInGame`|普通单步待证；检查共享消费者|
|C203 presencePage| `presenceSignature`|保留所需输入/选择上下文|
|C204 presencePage|保存签名 `presenceSaveSignature / presence-signature`|普通单步待证；检查共享消费者|
|C205 presencePage| `presenceQueue`|保留所需输入/选择上下文|
|C206 presencePage| `presenceTier`|保留所需输入/选择上下文|
|C207 presencePage| `presenceDivision`|保留所需输入/选择上下文|
|C208 presencePage|保存展示段位 `presenceSaveRank / presence-rank`|普通单步待证；检查共享消费者|
|C209 presencePage|重新读取 `presence-refresh`|普通单步待证；检查共享消费者|
|C210 presencePage|其他个性展示 `presence-advanced`|普通单步待证；检查共享消费者|
|C211 advancedHistoryPage| `advancedHistorySearch`|保留所需输入/选择上下文|
|C212 advancedHistoryPage| `advancedHistoryOutcome`|保留所需输入/选择上下文|
|C213 advancedHistoryPage| `advancedHistoryQueue`|保留所需输入/选择上下文|
|C214 advancedHistoryPage| `advancedHistorySort`|保留所需输入/选择上下文|
|C215 advancedHistoryPage| `advancedRegionalRiotId`|保留所需输入/选择上下文|
|C216 advancedHistoryPage| `advancedRegionalServer`|保留所需输入/选择上下文|
|C217 advancedHistoryPage|查询玩家 `history-region-search`|普通单步待证；检查共享消费者|
|C218 advancedHistoryPage|更新服务器列表 `history-region-catalog`|普通单步待证；检查共享消费者|
|C219 advancedHistoryPage| `advancedHistoryRadarPlayer`|保留所需输入/选择上下文|
|C220 advancedHistoryPage| `advancedTimelineMetric`|保留所需输入/选择上下文|
|C221 advancedHistoryPage|读取时间线 `history-timeline`|保留增量或安全环节|
|C222 advancedHistoryPage|导出对局数据 `historyMatchExport / history-match-export`|保留增量或安全环节|
|C223 advancedHistoryPage|保存战绩分享图 `historyMatchShare / history-match-share`|普通单步待证；检查共享消费者|
|C224 advancedHistoryPage|查看本机回放目录 `history-replay-folder`|普通单步待证；检查共享消费者|
|C225 advancedHistoryPage|下载或观看本场回放 `history-replay`|普通单步待证；检查共享消费者|
|C226 advancedHistoryPage|刷新战绩 `history-advanced-refresh / advancedHistoryRefresh`|普通单步待证；检查共享消费者|
|C227 advancedHistoryPage|读取更多 `history-advanced-more / advancedHistoryMore`|普通单步待证；检查共享消费者|
|C228 historyPage| `historyAnalysisQueue`|保留所需输入/选择上下文|
|C229 historyPage|全部 `all`|普通单步待证；检查共享消费者|
|C230 historyPage|胜利 `win`|普通单步待证；检查共享消费者|
|C231 historyPage|失败 `loss`|普通单步待证；检查共享消费者|
|C232 historyPage| `historySearch`|保留所需输入/选择上下文|
|C233 historyPage| `historySort`|保留所需输入/选择上下文|
|C234 historyPage|刷新近期战绩 `history-refresh / historyRefresh`|普通单步待证；检查共享消费者|
|C235 historyPage|读取更多 `history-more / historyMore`|普通单步待证；检查共享消费者|
|C236 historyPage|筛选与战绩详情 `player-advanced`|普通单步待证；检查共享消费者|
|C237 historyPage|实时对局 `live`|普通单步待证；检查共享消费者|
|C238 benchPage|刷新替补席 `benchRefresh / bench-refresh`|保留，等待具体重叠证据|
|C239 livePage|全部 `all`|保留，等待具体重叠证据|
|C240 livePage|我方 `my-team`|保留，等待具体重叠证据|
|C241 livePage|对方 `their-team`|保留，等待具体重叠证据|
|C242 livePage| `liveSearch`|保留所需输入/选择上下文|
|C243 livePage| `liveSort`|保留所需输入/选择上下文|
|C244 livePage|读取当前阵容 `liveRefresh / live-refresh`|保留，等待具体重叠证据|
|C245 livePage|打开本局选人助手 `companionReopen / companion-reopen`|保留，等待具体重叠证据|
|C246 livePage|补全区域阵容 `liveSgpRefresh / live-sgp`|保留，等待具体重叠证据|
|C247 livePage|替补席 `live-advanced`|保留，等待具体重叠证据|
|C248 livePage|查看历史战绩 `player`|保留，等待具体重叠证据|
|C249 livePage| `1`|保留所需输入/选择上下文|
|C250 livePage| `2`|保留所需输入/选择上下文|
|C251 livePage| `4`|保留所需输入/选择上下文|
|C252 livePage| `8`|保留所需输入/选择上下文|
|C253 livePage| `16`|保留所需输入/选择上下文|
|C254 livePage|本局开启 `highlightArm / highlight-arm`|保留，等待具体重叠证据|
|C255 livePage|停止捕获 `highlightStop / highlight-stop`|保留，等待具体重叠证据|
|C256 livePage|打开保存目录 `highlight-folder`|保留，等待具体重叠证据|
|C257 profilePage|保存为主要配置 `local-esc-save / localEscSave`|保留，等待具体重叠证据|
|C258 profilePage|一键应用主要配置 `local-esc-apply / localEscApply`|保留，等待具体重叠证据|
|C259 profilePage| `localEscAuto`|保留所需输入/选择上下文|
|C260 profilePage|刷新本地资料 `profile-refresh`|保留，等待具体重叠证据|
|C261 profilePage|皮肤 `appearance`|保留，等待具体重叠证据|
|C262 profilePage|清理修复 `cleanup`|保留，等待具体重叠证据|
|C263 profilePage|更新中心 `updates`|保留，等待具体重叠证据|
|C264 cloudSyncPage| `cloudAutoSync`|保留所需输入/选择上下文|
|C265 cloudSyncPage| `cloudGameRestore`|保留所需输入/选择上下文|
|C266 cloudSyncPage|上传游戏配置 `cloudPublish / cloud-publish`|保留，等待具体重叠证据|
|C267 cloudSyncPage|以本地配置覆盖云端 `cloudKeepLocal / cloud-keep-local`|保留，等待具体重叠证据|
|C268 cloudSyncPage|刷新当前状态 `cloud-refresh`|保留，等待具体重叠证据|
|C269 cloudSyncPage|更新中心 `updates`|保留，等待具体重叠证据|
|C270 updatesPage| `updateAuto`|保留所需输入/选择上下文|
|C271 updatesPage|打开公告链接 `updates-link / announcementLink`|保留，等待具体重叠证据|
|C272 updatesPage|取消当前下载 `updateCancelDownload / updates-stop`|保留，等待具体重叠证据|
|C273 updatesPage|检查更新 `updates-refresh / updateRefresh`|保留，等待具体重叠证据|
|C274 updatesPage|安装已验证更新 `updates-install / updateInstall`|保留，等待具体重叠证据|
|C275 updatesPage|退出 GGman `updateExit / updates-exit`|保留，等待具体重叠证据|
|C276 updatesPage|云同步 `cloud-sync`|保留增量或安全环节|
|C277 updatesPage|返回控制中心 `home`|保留，等待具体重叠证据|
|C278 mayhemPage| `mayhemChampion`|保留所需输入/选择上下文|
|C279 mayhemPage|查询英雄 `mayhem-query / mayhemQuery`|保留，等待具体重叠证据|
|C280 mayhemPage|取消 `mayhem-cancel / mayhemCancel`|保留，等待具体重叠证据|
|C281 mayhemPage|当前英雄 `mayhemCurrent / mayhem-current`|保留，等待具体重叠证据|
|C282 mayhemPage| `mayhemAugmentSearch`|保留所需输入/选择上下文|
|C283 mayhemPage| `mayhemAugmentRarity`|保留所需输入/选择上下文|
|C284 mayhemPage|更多 `mayhemAugmentMore`|保留，等待具体重叠证据|
|C285 recommendationPage| `applyRunes`|保留所需输入/选择上下文|
|C286 recommendationPage| `applySpells`|保留所需输入/选择上下文|
|C287 recommendationPage| `applyItems`|保留所需输入/选择上下文|
|C288 recommendationPage|刷新推荐 `recommendation-refresh / recommendationRefresh`|保留，等待具体重叠证据|
|C289 recommendationPage|应用推荐 `recommendation-apply / recommendationApply`|保留，等待具体重叠证据|
|C290 recommendationPage| `recommendationDelay`|保留所需输入/选择上下文|
|C291 recommendationPage| `recommendation-timing / recommendationDelaySave`|保留，等待具体重叠证据|
|C292 cleanupPage|扫描软件存储 `storageCensusRefresh / storage-census`|保留，等待具体重叠证据|
|C293 cleanupPage|预览可回收数据 `storage-cleanup-preview / storageCleanupPreview`|保留，等待具体重叠证据|
|C294 cleanupPage|自动识别 `cleanupDetect / cleanup-detect`|保留增量或安全环节|
|C295 cleanupPage|选择目录 `cleanupSelect / cleanup-select`|保留，等待具体重叠证据|
|C296 cleanupPage|刷新状态 `cleanupRefresh / cleanup-refresh`|保留，等待具体重叠证据|
|C297 cleanupPage|启动驱动修复 `cleanupDriver / cleanup-driver`|保留，等待具体重叠证据|
|C298 cleanupPage|扫描清理范围 `cleanupPreviewButton / cleanup-preview`|保留，等待具体重叠证据|
|C299 cleanupPage|管理员模式重启 `cleanup-elevate`|保留，等待具体重叠证据|
|C300 cleanupReview|确认清理 `cleanup-confirm / cleanupConfirm`|保留，等待具体重叠证据|
|C301 cleanupReview|取消 `cleanup-cancel / cleanupCancel`|保留，等待具体重叠证据|
|C302 repairPage|恢复窗口 `window`|保留，等待具体重叠证据|
|C303 repairPage|启用自动修复 `repairAuto / auto`|保留增量或安全环节|
|C304 repairPage|加载诊断与重连 `launch-recovery`|保留增量或安全环节|
|C305 repairPage|大厅置顶 `window-pin`|保留，等待具体重叠证据|
|C306 repairPage|取消大厅置顶 `window-unpin`|保留，等待具体重叠证据|
|C307 repairPage|大厅居中 `window-center`|保留，等待具体重叠证据|
|C308 repairPage|移动到下一显示器 `window-next-monitor`|保留，等待具体重叠证据|
|C309 repairPage|缩小大厅 `window-smaller`|保留，等待具体重叠证据|
|C310 repairPage|放大大厅 `window-larger`|保留，等待具体重叠证据|
|C311 repairPage|记住大厅位置 `window-save-placement`|保留，等待具体重叠证据|
|C312 repairPage|恢复记忆位置 `window-load-placement`|保留，等待具体重叠证据|
|C313 repairPage|大厅无边框 `window-borderless`|保留，等待具体重叠证据|
|C314 repairPage|大厅不透明度 85% `window-opacity-85`|保留，等待具体重叠证据|
|C315 repairPage|大厅不透明度 70% `window-opacity-70`|保留，等待具体重叠证据|
|C316 repairPage|还原大厅外观 `window-appearance-reset`|保留，等待具体重叠证据|
|C317 repairPage|还原大厅窗口设置 `window-reset`|保留，等待具体重叠证据|
|C318 repairPage|排队自动最小化 `queueMinimize / queue-minimize`|保留增量或安全环节|
|C319 repairPage|排队收纳到托盘 `queueTray / queue-tray`|保留，等待具体重叠证据|
|C320 repairPage|恢复排队大厅 `queue-restore`|普通单步待证；检查共享消费者|
|C321 repairPage|查询客户端性能设置 `ux-status`|保留，等待具体重叠证据|
|C322 repairPage|开启客户端低配模式 `ux-low-on`|保留，等待具体重叠证据|
|C323 repairPage|关闭客户端低配模式 `ux-low-off`|保留，等待具体重叠证据|
|C324 repairPage|减少客户端动画 `ux-motion-on`|保留，等待具体重叠证据|
|C325 repairPage|恢复客户端动画 `ux-motion-off`|保留，等待具体重叠证据|
|C326 repairPage|游戏中关闭大厅 `ux-unload-on`|保留，等待具体重叠证据|
|C327 repairPage|游戏中保留大厅 `ux-unload-off`|保留，等待具体重叠证据|
|C328 repairPage|开启英雄技能预览 `ux-preview-on`|保留，等待具体重叠证据|
|C329 repairPage|关闭英雄技能预览 `ux-preview-off`|保留，等待具体重叠证据|
|C330 repairPage|查询客户端音乐设置 `ux-audio-status`|保留，等待具体重叠证据|
|C331 repairPage|开启大厅背景音乐 `ux-lobby-music-on`|保留，等待具体重叠证据|
|C332 repairPage|关闭大厅背景音乐 `ux-lobby-music-off`|保留，等待具体重叠证据|
|C333 repairPage|开启登录音乐 `ux-login-music-on`|保留，等待具体重叠证据|
|C334 repairPage|关闭登录音乐 `ux-login-music-off`|保留，等待具体重叠证据|
|C335 repairPage|开启选人音乐 `ux-selection-music-on`|保留，等待具体重叠证据|
|C336 repairPage|关闭选人音乐 `ux-selection-music-off`|保留，等待具体重叠证据|
|C337 repairPage|查询客户端通知设置 `ux-notifications-status`|保留，等待具体重叠证据|
|C338 repairPage|关闭赛事通知 `ux-esports-off`|保留，等待具体重叠证据|
|C339 repairPage|开启赛事通知 `ux-esports-on`|保留，等待具体重叠证据|
|C340 repairPage|关闭收藏通知 `ux-collections-off`|保留，等待具体重叠证据|
|C341 repairPage|开启收藏通知 `ux-collections-on`|保留，等待具体重叠证据|
|C342 repairPage|屏蔽陌生人组队邀请 `ux-invites-block`|保留，等待具体重叠证据|
|C343 repairPage|允许陌生人组队邀请 `ux-invites-allow`|保留，等待具体重叠证据|
|C344 repairPage|查询游戏聊天与表情设置 `ux-communication-status`|保留，等待具体重叠证据|
|C345 repairPage|聊天仅限开黑队伍 `ux-chat-premade`|保留，等待具体重叠证据|
|C346 repairPage|聊天显示己方 `ux-chat-team`|保留，等待具体重叠证据|
|C347 repairPage|聊天显示所有人 `ux-chat-all`|保留，等待具体重叠证据|
|C348 repairPage|显示游戏表情 `ux-emotes-on`|保留，等待具体重叠证据|
|C349 repairPage|游戏表情静音 `ux-emotes-silent`|保留，等待具体重叠证据|
|C350 repairPage|关闭游戏表情显示 `ux-emotes-off`|保留，等待具体重叠证据|
|C351 repairPage|隐藏敌方表情 `ux-enemy-emotes-hide`|保留，等待具体重叠证据|
|C352 repairPage|显示敌方表情 `ux-enemy-emotes-show`|保留，等待具体重叠证据|
|C353 repairPage|跳过结算 `settlement`|保留，等待具体重叠证据|
|C354 repairPage|恢复客户端界面 `restart`|保留，等待具体重叠证据|
|C355 repairPage|查看崩溃与未响应记录 `client-incidents`|保留，等待具体重叠证据|
|C356 repairPage|退出当前游戏 `exit`|保留，等待具体重叠证据|
|C357 postgameSettings| `postgameHonor`|保留所需输入/选择上下文|
|C358 postgameSettings| `postgameReturn`|保留所需输入/选择上下文|
|C359 postgameSettings| `postgameStrategy`|保留所需输入/选择上下文|
|C360 postgameSettings| `postgameVoteLimit`|保留所需输入/选择上下文|
|C361 postgameSettings|保存赛后设置 `postgame / savePostgame`|保留，等待具体重叠证据|
|C362 autoSelection| `selectionPickEnabled`|保留所需输入/选择上下文|
|C363 autoSelection| `selectionBanEnabled`|保留所需输入/选择上下文|
|C364 autoSelection| `selectionPaused`|保留所需输入/选择上下文|
|C365 autoSelection| `selectionPickChampion`|保留所需输入/选择上下文|
|C366 autoSelection| `selectionBanChampion`|保留所需输入/选择上下文|
|C367 autoSelection|保存自动选禁 `auto-selection / saveAutoSelection`|保留增量或安全环节|
|C368 autoSelection|编辑高级优先级 `selection-profiles-open / openSelectionProfiles`|保留增量或安全环节|
|C369 autoSelection| `selectionProfileMode`|保留所需输入/选择上下文|
|C370 autoSelection| `selectionProfileRole`|保留所需输入/选择上下文|
|C371 autoSelection| `selectionProfileAction`|保留所需输入/选择上下文|
|C372 autoSelection| `selectionProfileStrategy`|保留所需输入/选择上下文|
|C373 autoSelection| `selectionProfileDelay`|保留所需输入/选择上下文|
|C374 autoSelection| `selectionProfileEnabled`|保留所需输入/选择上下文|
|C375 autoSelection| `selectionProfileChampion`|保留所需输入/选择上下文|
|C376 autoSelection| `selectionProfilePriority`|保留所需输入/选择上下文|
|C377 autoSelection|添加 `add`|保留，等待具体重叠证据|
|C378 autoSelection|移除 `remove`|保留，等待具体重叠证据|
|C379 autoSelection|上移 `up`|保留，等待具体重叠证据|
|C380 autoSelection|下移 `down`|保留，等待具体重叠证据|
|C381 autoSelection| `selectionProfileShowIntent`|保留所需输入/选择上下文|
|C382 autoSelection| `selectionProfileIgnoreIntent`|保留所需输入/选择上下文|
|C383 autoSelection| `selectionProfileSwap`|保留所需输入/选择上下文|
|C384 autoSelection| `selectionProfileUpgrade`|保留所需输入/选择上下文|
|C385 autoSelection| `selectionProfileTrade`|保留所需输入/选择上下文|
|C386 autoSelection| `selectionProfileBenchDelay`|保留所需输入/选择上下文|
|C387 autoSelection| `selectionProfileMastery`|保留所需输入/选择上下文|
|C388 autoSelection| `selectionProfileMinMastery`|保留所需输入/选择上下文|
|C389 autoSelection|导入 Akari 配置 `import`|保留，等待具体重叠证据|
|C390 autoSelection|导出 Akari 配置 `export`|保留增量或安全环节|
|C391 autoSelection|保存高级配置 `save`|保留增量或安全环节|
|C392 autoSelection|取消 `cancel`|保留，等待具体重叠证据|
|C393 quickMessagePage| `quickCancelHotkey`|保留所需输入/选择上下文|
|C394 quickMessagePage| `quickInterval`|保留所需输入/选择上下文|
|C395 quickMessagePage|保存四组预设和热键 `quickSave / quick-message-save`|保留，等待具体重叠证据|
|C396 quickMessagePage|重新读取 `quick-message-refresh`|保留，等待具体重叠证据|
|C397 quickMessagePage|高级自动化设置 `efficiency-advanced`|保留增量或安全环节|
|C398 quickMessagePage|快捷工具 `efficiency`|保留，等待具体重叠证据|
|C399 advancedToolsPage| `advancedReplyEnabled`|保留所需输入/选择上下文|
|C400 advancedToolsPage| `advancedReplyAway`|保留所需输入/选择上下文|
|C401 advancedToolsPage| `advancedReplyText`|保留所需输入/选择上下文|
|C402 advancedToolsPage|保存自动回复 `advanced-save / reply`|保留增量或安全环节|
|C403 advancedToolsPage| `advancedInviteEnabled`|保留所需输入/选择上下文|
|C404 advancedToolsPage| `advancedInviteAway`|保留所需输入/选择上下文|
|C405 advancedToolsPage| `advancedInviteLeader`|保留所需输入/选择上下文|
|C406 advancedToolsPage|保存邀请规则 `advanced-save / invitations`|保留，等待具体重叠证据|
|C407 advancedToolsPage| `advancedAramEnabled`|保留所需输入/选择上下文|
|C408 advancedToolsPage| `advancedAramVisible`|保留所需输入/选择上下文|
|C409 advancedToolsPage|保存 ARAM 设置 `advanced-save / aram`|保留，等待具体重叠证据|
|C410 advancedToolsPage| `advancedSignatureEnabled`|保留所需输入/选择上下文|
|C411 advancedToolsPage| `advancedSignatureText`|保留所需输入/选择上下文|
|C412 advancedToolsPage|保存签名恢复 `advanced-save / signature`|保留，等待具体重叠证据|
|C413 advancedToolsPage| `advancedRankEnabled`|保留所需输入/选择上下文|
|C414 advancedToolsPage| `advancedRankQueue`|保留所需输入/选择上下文|
|C415 advancedToolsPage| `advancedRankTier`|保留所需输入/选择上下文|
|C416 advancedToolsPage| `advancedRankDivision`|保留所需输入/选择上下文|
|C417 advancedToolsPage|保存段位恢复 `advanced-save / rank`|保留，等待具体重叠证据|
|C418 advancedToolsPage| `advancedOffline`|保留增量或安全环节|
|C419 advancedToolsPage|保存离线锁定 `advanced-save / offline`|保留增量或安全环节|
|C420 advancedToolsPage| `advancedRespawn`|保留所需输入/选择上下文|
|C421 advancedToolsPage|保存复活提示 `advanced-save / respawn`|保留，等待具体重叠证据|
|C422 advancedToolsPage|快捷消息与热键 `quick-messages`|保留，等待具体重叠证据|
|C423 advancedToolsPage|自动选禁设置 `auto-selection`|保留增量或安全环节|
|C424 advancedToolsPage|排队策略 `matchmaking-settings`|保留，等待具体重叠证据|
|C425 advancedToolsPage|赛后处理 `postgame-settings`|保留，等待具体重叠证据|
|C426 advancedToolsPage|在线状态 `presence`|普通单步待证；检查共享消费者|
|C427 matchmakingSettings| `queueEnabled`|保留所需输入/选择上下文|
|C428 matchmakingSettings| `acceptEnabled`|保留所需输入/选择上下文|
|C429 matchmakingSettings| `readyReminder`|保留所需输入/选择上下文|
|C430 matchmakingSettings| `waitInvitees`|保留所需输入/选择上下文|
|C431 matchmakingSettings| `roomNotices`|保留所需输入/选择上下文|
|C432 matchmakingSettings| `minParty`|保留所需输入/选择上下文|
|C433 matchmakingSettings| `queueDelay`|保留所需输入/选择上下文|
|C434 matchmakingSettings| `acceptDelay`|保留所需输入/选择上下文|
|C435 matchmakingSettings| `stopPolicy`|保留所需输入/选择上下文|
|C436 matchmakingSettings| `stopAfter`|保留所需输入/选择上下文|
|C437 matchmakingSettings|保存设置 `matchmaking / saveMatchmaking`|保留，等待具体重叠证据|
|C438 appearance|关闭桌宠，恢复悬浮球 `pet-disable`|保留，等待具体重叠证据|
|C439 appearance|重置桌面位置 `pet-reset`|保留，等待具体重叠证据|
|C440 appearance|刷新桌宠状态 `pet-refresh`|保留，等待具体重叠证据|

## HLMD 原目标和生产关系

以下按 #374 固定版本的 ledger 核对原始目标与其 owner；状态是该草稿的研究/交付口径。生产中已存在的重叠 owner 以 main 为准，草稿的额外状态不回填为线上事实。未证者不恢复基础独立入口。原始证据、playbook 动作及六项 L1 继续引用 [固定版本 ledger](https://github.com/xianyumht-cmd/facm/blob/ecbae60851a7bef2a0d873606d178eaaaf3ee47e/docs/lcu/CAPABILITY-LEDGER.md) 和 [原始资料索引](https://github.com/xianyumht-cmd/facm/blob/ecbae60851a7bef2a0d873606d178eaaaf3ee47e/docs/lcu/source-index/README.md)。

|ID|原目标|既有 owner 或证据位置|治理|
|---|---|---|---|
|A1|One-click account switching / stored login sessions|Owner excluded|维持排除|
|A2|Login failure diagnosis|LeagueClientModule; LeagueStartupDiagnostic; Native dashboard; Glass client status; diagnostics ZIP|保留原目标映射；交付与实机边界见固定台账|
|A3|Suppress unwanted lobby startup popups|No confirmed lobby owner|保留原目标映射；交付与实机边界见固定台账|
|A4|Custom lobby startup page, background and music|HLMD landing-page proposal; existing AppearanceShard is GGman-only|保留原目标映射；交付与实机边界见固定台账|
|A5|Multiple League Client instances|Owner excluded|维持排除|
|A6|Reduce optional client loading animations|LeaguePostGameAutomation (postgame only)|保留原目标映射；交付与实机边界见固定台账|
|B1|Suppress all nonessential lobby advertising categories|Activity center, event hub, store iframe, historical landing configuration; [accepted evidence](contracts/lobby-core-review.md#b1--nonessential-lobby-promotion-suppression--wp3-p0)|保留原目标映射；交付与实机边界见固定台账|
|B2|Integrated custom lobby workbench|23 registered Shards; Runtime Companion|保留原目标映射；交付与实机边界见固定台账|
|B3|Lobby shortcuts and command palette|QuickMessagesShard; LeagueEfficiencyHotkeys|保留原目标映射；交付与实机边界见固定台账|
|B4|Hide/rearrange lobby modules|Internal navigation item service, distinct patcher/play owner; [accepted evidence](contracts/lobby-core-review.md#b4--real-lobby-layout--wp3-p1)|保留原目标映射；交付与实机边界见固定台账|
|B5|Enhanced lobby friend list|LeagueSocialManagementService; LeagueFriendRosterView; Native and Glass social management|保留原目标映射；交付与实机边界见固定台账|
|B6|Detailed friend activity|LeagueFriendRosterActivity; Native and Glass social management|保留原目标映射；交付与实机边界见固定台账|
|B7|Lobby server and queue status|LeagueQueueStatusService; LeagueLeaverBusterService; LeagueInsightService; LeagueServiceStatusService|保留原目标映射；交付与实机边界见固定台账|
|B8|Lobby asset overview|LeagueRewardsOverviewService; LeagueInsightService|保留原目标映射；交付与实机边界见固定台账|
|B9|League Client performance controls|HLMD performance measurements; existing PerformanceModule|保留原目标映射；交付与实机边界见固定台账|
|B10|Client crash recovery|LeagueClientUxRecovery; LeagueClientUxRepairWriteRuntime; LeagueClientDiagnosticEvidence; Native/Glass Repair; LeagueGameflowReconnectController|保留原目标映射；交付与实机边界见固定台账|
|B11|One-click complete client exit|LeagueEfficiencyActions; LeagueClientWriteApiClient; Native/Glass Efficiency and configured shortcut|保留原目标映射；交付与实机边界见固定台账|
|B12|League Client window enhancement|LeagueGameRepairService; LeagueLobbyWindowPlacement; LeagueWindowAttributeChange; Native/Glass repair pages|保留原目标映射；交付与实机边界见固定台账|
|C1|Artificial matchmaking activity / AFK avoidance|Owner excluded|维持排除|
|C2|Precise queue information|LeagueQueueStatusService; LeagueLeaverBusterService; LeagueInsightService|保留原目标映射；交付与实机边界见固定台账|
|C3|Multi-channel ready-check reminders|LeagueMatchmakingAutomation|保留原目标映射；交付与实机边界见固定台账|
|C4|Matchmaking minimize and restore|LeagueGameRepairService; LeagueQueueWindowPolicy|保留原目标映射；交付与实机边界见固定台账|
|C5|Short/long queue prediction|LeagueQueueStatusService; LeagueQueueHistoryObserver; LeagueInsightService|保留原目标映射；交付与实机边界见固定台账|
|D1|Return-to-lobby button in champion selection|LeagueChampSelectQuitRuntime; Runtime Companion|保留原目标映射；交付与实机边界见固定台账|
|D2|Inline player intelligence|LeaguePlayerDataService; LeagueRuntimeCompanionController|保留原目标映射；交付与实机边界见固定台账|
|D3|Inline matchup/counter information|LeagueBuildAdvisorDataService; MayhemGuideShard|保留原目标映射；交付与实机边界见固定台账|
|D4|Inline match win probability|Existing draft projection and My Matches results; [accepted evidence and evaluator](contracts/lobby-core-review.md#d4--calibrated-draft-match-estimate--wp4-p1)|保留原目标映射；交付与实机边界见固定台账|
|D5|Precise timer and voice reminder|LeagueRuntimeCompanionController; timer snapshot|保留原目标映射；交付与实机边界见固定台账|
|D6|Mute all and emote controls|LeagueChampSelectMuteRuntime; Runtime Companion|保留原目标映射；交付与实机边界见固定台账|
|D7|Timed champion/loadout adjustments|LeagueAutoPickBanController; LeagueAutoApplyController; LeagueBenchQuickPickService|保留原目标映射；交付与实机边界见固定台账|
|D8|Avoid banning teammate intent|LeagueAutoPickBanController|保留原目标映射；交付与实机边界见固定台账|
|D9|Inline build/rune panel|LeagueBuildApplyService; LeagueRuntimeCompanionController|保留原目标映射；交付与实机边界见固定台账|
|D10|Chat and emote suppression|LeagueChampSelectMuteRuntime; LeagueClientUxRepairWriteRuntime; LeagueGameRepairService|保留原目标映射；交付与实机边界见固定台账|
|D11|Disconnect/AFK warning|LeagueLiveDataService; Gameflow monitor; Runtime Companion|保留原目标映射；交付与实机边界见固定台账|
|D12|Composition gap analysis|LeagueDraftComposition; Runtime Companion; RiotDataDragonService|保留原目标映射；交付与实机边界见固定台账|
|E1|Game-renderer loading-screen overlay|Owner excluded|维持排除|
|E2|Loading stall diagnosis and one-click reconnect|LeagueGameflowMonitor; LeagueGameflowReconnectController; Native/Glass Repair|保留原目标映射；交付与实机边界见固定台账|
|E3|Preload matchup guides|LeagueBuildAdvisorModule; LeagueBuildAdvisorDataService; Native/Glass Recommendation|保留原目标映射；交付与实机边界见固定台账|
|F1|Live data in League Client lobby|Owner excluded on 2026-12-03|维持排除|
|F2|Key-event screenshots and recordings|LeagueHighlightCapture; LeagueHighlightEvents; LeagueHighlightWindow; LeagueHighlightWorker; LiveMatchShard|保留原目标映射；交付与实机边界见固定台账|
|F3|In-game voice/text operation in game process|Owner excluded|维持排除|
|G1|Enhanced actual postgame page|LeagueEndOfGameStatsService; LeagueInsightService; LeaguePostgameReview; history services|保留原目标映射；交付与实机边界见固定台账|
|G2|MMR change estimate|LeagueRankedStatusService; LeagueEndOfGameStatsService; LeagueRankedProgress; shared Native/Glass insight|保留原目标映射；交付与实机边界见固定台账|
|G3|Automatic return to lobby|LeaguePostGameAutomation; LeaguePostGameWriteRuntime|保留原目标映射；交付与实机边界见固定台账|
|G4|Inline postgame social actions|LeaguePostgameSocialService; Native and Glass postgame summary|保留原目标映射；交付与实机边界见固定台账|
|G5|Custom honor recipient and vote count|LeaguePostGameAutomation; Native Efficiency; PostgameSettingsShard|保留原目标映射；交付与实机边界见固定台账|
|H1|Local chat history/search/export|LeagueConversationService; LeagueConversationArchive; Native/Glass conversation panel|保留原目标映射；交付与实机边界见固定台账|
|H2|Message history and recall behavior|LeagueConversationArchive; LeagueChatEventStream|保留原目标映射；交付与实机边界见固定台账|
|H3|Custom presence/status presentation|LeaguePresenceService; LeagueOfflineStatusLockController; PresenceShard|保留原目标映射；交付与实机边界见固定台账|
|H4|Friend presence notifications|LeagueFriendPresenceReminder; LeagueChatEventStream; Native/Glass social management|保留原目标映射；交付与实机边界见固定台账|
|H5|Friend group communication|LeagueFriendConversation; LeagueConversationService; Native/Glass social management|保留原目标映射；交付与实机边界见固定台账|
|H6|Keyword filters/auto reply|LeagueAutoReplyController; LeagueChatEventStream; Native/Glass conversation panel|保留原目标映射；交付与实机边界见固定台账|
|I1|Remove single-instance restriction|Owner excluded|维持排除|
|I2|League Client developer diagnostics|Plugin runner debug presentation, historical 16.23 field report; [accepted evidence](contracts/lobby-core-review.md#i2--league-client-developer-diagnostics--wp3-p0)|保留原目标映射；交付与实机边界见固定台账|
|I3|Lobby UI extension framework|Internal plugin graph and lifecycle, GGman Shards; [accepted evidence](contracts/lobby-core-review.md#i3--league-client-page-extension--wp3-p0)|保留原目标映射；交付与实机边界见固定台账|
|I4|Local response/presentation transformation|LeagueLiveDataService and existing typed projections|保留原目标映射；交付与实机边界见固定台账|
|I5|LCU request diagnostics and replay|Existing scoped LCU transports; HLMD mock fixtures|保留原目标映射；交付与实机边界见固定台账|
|I6|Prevent mandatory League Client updates|Owner excluded|维持排除|
|I7|League Client resource customization|Native UX settings, navigation, audio, font and background owners; [accepted evidence](contracts/lobby-core-review.md#i7--league-client-resources--wp7-p2)|保留原目标映射；交付与实机边界见固定台账|
|I8|Unowned cosmetic client-side preview|Official Collections to champion-detail carousel and unowned filter; [accepted evidence](contracts/lobby-core-review.md#i8--unowned-cosmetic-visual-preview--p1)|保留原目标映射；交付与实机边界见固定台账|
|I9|League Client crash dump analysis|DiagnosticsExportService; LeagueClientDiagnosticEvidence; HLMD crash incident reports|保留原目标映射；交付与实机边界见固定台账|

L1 六组分别为资产与领取、完整好友管理、比赛数据导出、服务器与队列、战绩分享图、账号登录诊断。按实际操作对应资产预览/资格、S1–S4、H3 导出、查看服务器、H3 分享、读取诊断。沿用 playbook 的来源和阶段限制。

## 离线验收与回滚顺序

1. 首个实施切片建议为好友批量删除的**只读结果呈现**。复用现有名单顺序、确认数和停止状态，在内存投影已确认前缀、当前停止项和其余未执行项。无法确定停止项时显示“未核实”；不要推断具体失败原因。Native/Glass 接收相同投影。零新写请求、零持久化。回滚此投影及两端渲染即可恢复汇总反馈。
2. 用替身覆盖零项、取消、重复、8/9、第二项拒绝、超时、换号、中途取消、重复点击。计数包括调用与回读，终端状态逐项断言。分别核对 Native 和 Glass。随后再决定是否合并任何独立入口。
3. 已查 [Glass 浏览器 fixture](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/scripts/Test-UnifiedWorkspaceBrowser.ps1) 有 revision=9 时提交 [2,1]、revision=10 清空预览；[锁定 smoke](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeagueOfflineStatusLockSmokeTest.cs) 有初始在线、断线、稳定不轮询、旧流不写；[玩家 smoke](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeaguePlayerSmokeTest.cs) 和 HistoryAdapter.ValidateForSmokeTest 是战绩回归入口。本轮仅查源码，未执行这些测试。待 Windows Build、Glass Candidate、UI Text、Mayhem、HLMD、DLM/storage 的对应离线门禁，以及旧路由返回、冻结名单、两端逐项结果和选定同局交接验收。
4. 后续每个撤除提案附官方同版本证据、Native/Glass 导航差异、最后消费者（可见页/事件/定时/存储）、断网及换号回归、恢复入口方式。未证的后台独占性和未核实的 Native 专属入口保留。真实国服等价性、本地 Windows 交互、内存与 CPU 收益均待证。

## 补审 · 从最近记录进入所选比赛复盘

本节覆盖 main `0520c5699c233632fdb8740e2cad7dd6b90bd555`。#374 的草稿为 `ecbae60851a7bef2a0d873606d178eaaaf3ee47e`。#385 的逐项回执是独立候选，其五项 CI 对应 `5fb208f9cb5ac037f66f869541c8521ca0211d51`。此前 C1–C440 是控件索引；N1–N37 是导航索引。下面按用户的起点、结果和失败条件判定任务是否相同。

### 两个前端实际如何到达复盘

|步骤|Native|Glass|
|---|---|---|
|打开自己的近期记录|Shell 的 League 根先尝试 TryNavigateUnifiedRoute；回退到 Native 时经 Hub 的 Player 工厂取得 LeaguePlayerForm。Shown 发起刷新，LoadRecentMatchesAsync 绑定当前账号，虚拟列表显示 _rows。|首页或侧栏的 player 打开基础页。PlayerHistoryShard.Ready 请求 10 条，HistoryAdapter 的快照供两条路由使用。recent 保持已读取顺序；击杀/KDA 排序、搜索和结果过滤会改变首行。|
|指定某场|详情按钮与比赛行双击均进入 ShowSelectedDetailAsync。SelectedReplayMatch 只接受一个有效索引，取当前 _rows 的对象。无选择、无会话、正在加载或正在执行回放时中止。|点击某张比赛卡才产生 history-open-detail:<字符串 ID>。页面验证当前行集合，宿主 OpenRecentMatchDetail 检查当前路由、更新/清理互斥、19 位以内十进制 ID 和 ContainsMatch。普通「筛选与战绩详情」只导航，不携带选中比赛。|
|将身份交给详情|委托参数是发起时会话、本机 owner、查询主体和选中对象。返回后再次核对窗体生命期、会话及同一选择对象；只有 Ready 打开 ScoreboardDialog。普通「浏览历史」则打开以当前玩家为主体的独立历史表单。|宿主保留共享 history 快照，打开 player-advanced，先发 history-select-local，再用同一字符串调用 LoadAdvancedHistoryDetail。StartLocal 检查已加载页和会话，按 GameId 查找并创建可取消的 12 秒请求。JS 仅接受处于高级页且存在于本地 ID 集合的选择。|
|看结果及后续动作|计分板中的导出、分享、回放依赖详情与资格；对局分析按钮的输入是整个已筛选样本，结果不是一场计分板。|详情 Ready 后才渲染可用复盘。时间线、雷达、区域详情和导出各有命令；保存状态同时校验比赛 ID 和 revision。区域搜索持有独立结果，不能把本地 ID 当远端身份。|
|离开、换号或异步晚到|离开表单取消 lifetime 与采集；详情返回时重新检查对象和会话。远端主体另传，需防止将查询对象当作登录账号。|加载更多先取消详情及区域读取；离开允许的两条路由时取消历史读取。详情使用代际和会话检查。新高级列表清空上次选择；丢失成员资格不能仅凭旧 ID 重新选中。|

证据：[LeagueHubForm.cs L62](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeagueHubForm.cs#L62), [LeaguePlayerModule.cs L60](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/Application/Modules/LeaguePlayerModule.cs#L60), [LeaguePlayerForm.cs L1078](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeaguePlayerForm.cs#L1078), [UnifiedWorkspaceHistoryShards.cs L6](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/Presentation/Glass/UnifiedWorkspaceHistoryShards.cs#L6), [UnifiedWorkspaceHistoryPage.cs L37](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/Presentation/Glass/UnifiedWorkspaceHistoryPage.cs#L37), [UnifiedWorkspaceHistoryDetailAdapter.cs L34](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/Presentation/Glass/UnifiedWorkspaceHistoryDetailAdapter.cs#L34), [GGman-Unified-Workspace.html L4225](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/Presentation/Glass/GGman-Unified-Workspace.html#L4225)。

**合并决定：暂缓。** 在按击杀排序后，首行可变为较早一局；搜索还可令最新一局根本不在可见结果内。把现有入口统一跳到高级页会丢失行选择，把首行直接传入又会选错比赛。Native 按选中对象打开计分板，而两端的整页浏览会话、筛选和分页均有独立用途。即使保留数据层，丢失调用上下文也会造成回归。审批合并前还须证明旧首页、侧栏、搜索、返回及手动浏览的每条路径都能到达原任务，且本地/远端同号、空页、晚到结果和账号切换不会串场。

### 离线输入、执行边界和验收

|场景|输入与预期|现有证据及边界|
|---|---|---|
|基本交接及 ID 精度|A 为 9007199254740993、击杀 1；B 为 9007199254740992、击杀 9。近期顺序 A/B，按击杀为 B/A，筛 A 后只能向宿主提交 A 的完整字符串。|新增 Glass fixture 运行实际 HTML、点击真实控件，以本地 WebView 消息替身记录命令；向高级页交付 B 的晚到结果不能呈现，随后 A 的 Ready 应呈现，替换为空页后旧选择失效。|
|Native 的第二行与会话失效|将虚拟列表设为 B/A，双击第二行应只把 A、fixture-self 主体与 owner 交给现有详情委托。无选择不能取得比赛。移除当前会话后再次双击不能读取。|新增 Windows STA fixture 构造实际 Player 窗体与现有假 API，传回 Unavailable 以阻止打开窗口，再运行既有超时/会话缓存、稀疏详情、远端历史测试。Ready 弹窗、点击返回后的焦点/滚动位置另验。|
|切区同号、晚到、空页|区域甲和乙的合成记录具有相同 GameId；选择甲、发起详情、切乙，再交付甲的结果，期望乙的页面保持原状，且不能导出甲。|现有 Browser 脚本已覆盖单个大 ID、区域操作、选定结果和导出 revision。上述跨区域同号的完整宿主重放仍缺，不能据此审批路由替换。|
|现有消费者的读量|初次进入、选择同页记录、详情返回、翻页、刷新各记一次缓存命中/读取；按查询主体与区域区分。|HistoryAdapter 有分页重叠去重 smoke，Player smoke 有切号及远端页隔离断言。未量化生产命中率、网络差值或内存收益。|

Windows 复现：在仓库根目录对已构建的同版本程序集执行 `powershell -STA -File scripts/Test-PcrHistoryNative.ps1 -AssemblyPath src/FACM/bin/Release/net48/GGman.exe`。Glass 执行 `python scripts/Test-PcrHistoryGlass.py <本机 Edge 或 Chromium 可执行文件>`。后者生成临时 HTML 与临时浏览器配置，页面沿用原 connect-src 限制。Windows PR 构建运行这两项。直接读取源码并执行 JS 行渲染与点击处理片段，已验证 A/B 排序、筛选、旧卡与读取中点击被拦截；这一小范围检查不覆盖真实 WebView2 宿主。CI 结果须按提交查询。

既有 fixture：[Test-UnifiedWorkspaceBrowser.ps1 L1168](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/scripts/Test-UnifiedWorkspaceBrowser.ps1#L1168), [LeaguePlayerSmokeTest.cs L2066](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeaguePlayerSmokeTest.cs#L2066), [UnifiedWorkspaceHistoryAdapter.cs L260](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/Presentation/Glass/UnifiedWorkspaceHistoryAdapter.cs#L260)。

### Native 动态动作与后台消费者

“Native 专属”在下表中指已定位的 WinForms 交互形态。对未逐项证明的 Glass 对应动作，记录差异待核，不推断整项能力独占。每项的国服同版本入口、操作序列及结果均待证。

|用户任务|真实触发点与数据消费者|合并风险、处置和验收|
|---|---|---|
|按多名玩家/英雄筛选已加载战绩|Player 勾选列表和搜索更新 _selectedPlayers/_selectedChampions，ApplySimpleFilter 更新虚拟行；远端页另有按位置及参与者编辑。|保留选择上下文；单一搜索框无法表达同一谓词。核验清空、跨账号重置及视图切换。|
|组合筛选多个条件|Player 的高级筛选按钮打开 LeagueAdvancedMatchHistoryForm，确定后核对打开时的账号再应用；远端页有自己的 EditAdvancedFilter。|保留树状谓词、取消及已有筛选。Glass 单值队列/胜负下拉未证明覆盖该操作。|
|在筛选条件下继续查找并中止|StartCollectionAsync 要求有效筛选，读取本次采集设置，CollectMatchesAsync 以 linked token、进度、账号和会话运行；停止或关窗取消，切号清除旧页。|保留按任务发起的分页；这与首页“读取更多”有不同的停止条件。验证目标数、取消、中途切号零旧结果。|
|对一组已选样本作分析或补充详情|分析按钮把筛选后的 _rows 传给 LeaguePlayerHistoryAnalysis.ShowAsync。用户可单独启动 hydrate、时间线分析或停止；窗体关闭取消，补充读取经 service 再验 owner。|保留样本、分母、未知值和取消；不能以某一场的高级计分板取代整组分析。|
|查询另一个玩家再查看历史/分页|Riot 查询后 OpenRemotePlayerHistory，LeagueRemotePlayerHistoryForm 有前后页、详情、回放和资料入口；本机 owner 与目标身份分别传递。|保留远端独立对象和来源；同 ID、队列相同仍需核对主体和地区。|
|查看资料分栏、排序专精|从自身/远端页打开 LeaguePlayerProfileDialog，按所选页 LoadSelectedAsync，专精表 ColumnClick 排序，关闭取消 lifetime。|按需资料消费者保留；普通资料页撤除候选不得影响此入口或发起额外读取。|
|看赛后摘要并翻页|Efficiency 的 ReadPostgameReviewAsync 使用赛后快照和独立请求。成功后 TurnPostgameReviewPage 在已有结果中翻页。|当时的赛后快照与历史比赛键来源不同；保留门控，不将两种“复盘”视作同一入口。|
|打开状态和刷新倒计时|Dashboard 拥有活动相关的 2/3/5/8 秒刷新、隐藏或最小化时 10 秒；单独的 1 秒重生计时器按条件启动，FormClosed 释放二者。|此后台成本属于 Dashboard 生命周期。删 Player 导航不能据此申报停两个定时器；测试打开、隐藏、返回、关闭。|
|从动态候补按钮操作 / 打开高光管理|Live 对每个候补按钮绑定 capturedId，窗口关闭释放缓存图像；capture 按钮打开独立高光表单。|保留由实际快照产生的动态入口；撤除固定导航不能留下旧对象可执行。|
|查看推荐后显式应用|Recommendation 的刷新与 ApplySelectedAsync 分离；离开取消 lifetime。|普通展示待证；应用动作需保留所选项及回执。不同前端间仍缺同一预览数据回归。|
|单次改在线状态、签名或外观|Presence 按钮捕获具体 mode，签名和排位状态分别保存。资料定制表单分别应用已选皮肤、移除徽章、清除令牌或表情。|分别核实状态读写与展示；这些表单不能代替已保护的离线锁控制器。|
|读取故障记录或执行选定修复|GameRepairForm 动态 action row 指向独立操作；读取近期故障、重启确认和启动恢复各自持有取消边界。|保留诊断入口及动作确认；只读查看不能合并成会执行修复的点击。|
|查询海斗英雄、取消或保存/复制当前图|MayhemLookupForm 的 SearchAsync、CancelCurrentQuery、SaveImage、CopyImage 复用当前查询及渲染结果；250 毫秒 elapsed timer 更新耗时显示，关闭释放图像和计时器。|保留查询产物；隐藏导航不能据此推断停止网络。按取消、关闭、迟到图像及导出当前图回归。|
|打开 GGman 账号、隐私或查看排行|LeaguePersonalStatsForm 的账号和隐私分别打开不同对话框；排行刷新及嵌入的 ESC 设置由各自 owner 处理。|GGman 自身设置与官方 League 资料不同。保护用户设置，不能把两个“资料”入口当作等价动作。|
|阶段切换后打开或关闭选人助手|LeagueHubModule 的 650 毫秒 popup timer 接收现有阶段，向助手注入 _player.RuntimeCompanionReadService；Dispose 断开并释放。窗体另有 poll/countdown 计时和折叠、置顶等窗体动作。|实证的非列表消费者。先区分 Hub 阶段观察、助手可见期和一次性详情；基础列表关闭后也不能销毁共享玩家服务。|

额外来源：[LeagueHubUiBridge](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeagueHubUiBridge.cs)、[LeagueHubModule](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/Application/Modules/LeagueHubModule.cs)、[MayhemLookupForm](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/Mayhem/MayhemLookupForm.cs)、[LeaguePersonalStatsForm](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeaguePersonalStatsForm.cs)。

Native 来源：[LeaguePlayerForm.cs L910](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeaguePlayerForm.cs#L910), [LeagueRemotePlayerHistoryForm.cs L684](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeagueRemotePlayerHistoryForm.cs#L684), [LeaguePlayerHistoryAnalysis.cs L1757](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeaguePlayerHistoryAnalysis.cs#L1757), [LeaguePlayerProfileDialog.cs L207](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeaguePlayerProfileDialog.cs#L207), [LeagueEfficiencyForm.cs L1314](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeagueEfficiencyForm.cs#L1314), [LeagueDashboardForm.cs L602](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeagueDashboardForm.cs#L602), [LeagueLiveForm.cs L430](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeagueLiveForm.cs#L430), [LeagueRecommendationForm.cs L237](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeagueRecommendationForm.cs#L237), [LeaguePresenceForm.cs L191](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeaguePresenceForm.cs#L191), [LeagueProfileCustomizationForm.cs L141](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeagueProfileCustomizationForm.cs#L141), [LeagueGameRepairForm.cs L277](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeagueGameRepairForm.cs#L277)。

### 共享所有权、候选与准入决定

- **生产数据层。** LeaguePlayerModule.Initialize 建立玩家数据、比赛详情、回放 owner；同一 _service 经 RuntimeCompanionReadService 暴露。近期页缓存由会话和目标约束，详情/样本补充按需读取。页面索引不能证明最后消费者已消失。[LeaguePlayerModule.cs L40](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/Application/Modules/LeaguePlayerModule.cs#L40)；[LeaguePlayerDataService.cs L446](https://github.com/xianyumht-cmd/facm/blob/0520c5699c233632fdb8740e2cad7dd6b90bd555/src/FACM/League/LeaguePlayerDataService.cs#L446)。
- **候选 D4。** #374 的 LeagueDraftEvidenceCollector.ReadHistoryOutcomeAsync 使用精确 GameId 的本地详情，禁用 SGP 回退与目录补载，还核对队列、模式及可用英雄字段；它不读取首页的第一张卡。因此保留该服务契约，且不把草稿采样记为线上后台。[LeagueDraftEvidenceCollector.cs L330](https://github.com/xianyumht-cmd/facm/blob/ecbae60851a7bef2a0d873606d178eaaaf3ee47e/src/FACM/League/LeagueDraftEvidenceCollector.cs#L330)。
- **离线准入结果。** Glass 宿主已经覆盖同一合成玩家在两个区域选择同一 gameId 时的迟到回调，以及旧导出修订冻结。不同主体、真实保存与完整返回路径另验；没有基础入口达到撤除准入。
- **仍待补**：两端完整宿主快捷键与回退状态（下方已列通过的子集）、其他动态窗口菜单的逐项闭包、隐藏后的后台请求测量，以及国服同版本的官方入口、操作步骤与结果。当前没有材料能证明普通战绩、回放、赛后社交等与全部 GGman 步骤等价。继续保持 F1 和原排除，#383 仍独立后置。

### 同编号切换后的导出防线

Windows 测试脚本直接调用已编译的 Glass 宿主导出入口：用同一个十进制比赛 ID 和两个不同结果对象模拟切换，清除所选项和重新选中后，旧修订都不能进入导出门；新修订能进入身份验证，但无客户端所有者时明确拒绝，不打开文件选择器。此例只验证宿主导出修订门，未覆盖跨区查询服务的迟到回调或真实保存。

### 跨区迟到详情回归

[候选 0e8c480](https://github.com/xianyumht-cmd/facm/commit/0e8c480803ea02ca6894e523d18990b43d082d43) 用同一合成玩家和两个区域、相同且超出 JS 安全整数范围的比赛编号，运行编译后的 Glass 宿主、模块与详情服务。A 区由假上游挂起，切换至 B 后验证 A 被取消，再放行仍然返回的 A；只允许 B 发布详情并获得新的导出修订。Windows 上[精确 Glass CI](https://github.com/xianyumht-cmd/facm/actions/runs/47537807123) 同时通过此用例与旧导出门用例；该提交的五项检查通过。测试只使用合成会话与假上游，未启动国服客户端、未执行保存、未验证不同账号或整页返回，也不能证明两端官方入口等价。

### Native 计分板返回

候选 `1b97dda` 以合成对局直接运行编译后的 Native 窗体：双击经过排序的列表，显示真实计分板并用其关闭按钮返回，再断言忙状态清除、选中仍是同一个精确 ID。该提交的 [Windows 检查](https://github.com/xianyumht-cmd/facm/actions/runs/47539082995) 打印了通过标记，五项检查均通过。此测试未启动国服客户端，不证明真实回放或官方入口等价；下一项先看两种前端的搜索和返回是否保留任务上下文。

### 战绩搜索与返回证据

候选 `3b26602` 的 [Windows 检查](https://github.com/xianyumht-cmd/facm/actions/runs/47541635195) 同时确认：Native 英雄选项在无目录时可按数字查，有缓存时可按名称查；切换选项搜索不会切换已应用的对局过滤，取消勾选恢复两行。Glass 在真实 Edge 中收到模拟宿主返回时保留搜索词、排序和精确对局编号；输入法组合中的 Escape 不返回，搜索框第一次 Escape 本地清空，第二次才请求返回。此为按钮、筛选和 Web→宿主命令的离线覆盖，不等于真实宿主路由或国服流程与官方入口已经等价。该提交五项检查通过。下一步先测普通战绩页隐藏后是否还发起该页独占查询，不关闭共享选人助手与复盘服务。

### 普通战绩查询的路由归属与后台边界

候选 `dd36fa5` 的 [Glass Windows 检查](https://github.com/xianyumht-cmd/facm/actions/runs/47542988096) 用实际分片、宿主适配器、玩家模块与假客户端验证一次普通战绩请求：切到高级战绩不取消可共享请求；切出两个战绩路由则取消，在假上游迟到后不重试、不发布旧结果。实测列表请求数为 1，退出后新增 0、发布 0。该提交五项检查通过。此用例没有创建 WebView 或对真实窗口做隐藏操作。

[窗口可见性处理](https://github.com/xianyumht-cmd/facm/blob/dd36fa5fded7a0af4d8b372db1f8e27fc444d00c/src/FACM/Presentation/Glass/UnifiedWorkspaceForm.cs#L147) 的源码显示：隐藏会隔离浏览器命令和路由发布，但没有显式取消普通战绩已有读取；切出路由、关闭窗口和仅隐藏不是同一动作。因此不能据此报出隐藏状态的流量或 CPU 节省，也不能停用共享玩家模块（选人助手及复盘仍消费它）。下一步如做隐藏专项，分别记录冷/热缓存、已有在途请求、复显后的加载，且不接真实客户端。

### 隐藏发布门与暖缓存复显

候选 `5f78f94` 在 [Windows Glass 检查](https://github.com/xianyumht-cmd/facm/actions/runs/47544256667) 用真实战绩适配器、玩家模块和合成可见性信号验证：冷缓存先发起一次列表读取，隐藏后已在途的读取可完成，但不会发布；同会话复显、非强刷时能发布缓存结果，新增列表读取为 0。这里的 0 只统计列表读取，不包含复核资料请求，也不代表整个客户端、WebView 或 CPU 空闲。真实隐藏/复显和平行共享消费者仍需独立验收；不据此撤入口或改运行策略。该提交五项检查均通过。
