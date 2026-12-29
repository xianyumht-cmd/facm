# 快捷喊话面板（宏输入版）实现规范

状态：待实现（交 Codex 落地）
范围：FACM / GGman 客户端，英雄联盟快捷消息扩展
基线：`main` @ `91412893`（工作区干净）

## 1. 一句话行为

默认关闭；启用后，在真实对局（Gameflow = `InProgress`）且英雄联盟游戏窗口位于前台时，按住配置的呼出键显示一个不抢焦点的外置喊话面板；按数字 `1`–`9` 或 `0`（对应第 1–10 条）或在面板上点击某一条，就把该条预设文案交给现有 `LeagueInGameMessageSender.SendAsync` 模拟键盘输入到游戏聊天并回车发送；松开呼出键、离开 `InProgress`、游戏失焦或配置关闭时面板隐藏。选人/大厅阶段不显示面板，继续走现有 LCU 路径与现有 4 槽快捷键。

### 验收（用户侧）

- 无边框/窗口化、对局中、游戏前台：按住 `Ctrl` → 面板出现；松手消失；按 `1` → 聊天里出现对应文案并发出。
- `Alt+Tab` 切走 → 面板立刻隐藏，不发送。
- `Lobby`/`ChampSelect`/结算 → 不显示面板。
- 设置里把呼出键设为“关闭” → 面板永不出现。
- 中文、符号正常；空槽点不了、发不出；每槽单行 ≤120 字。

## 2. 硬约束（必须遵守）

只允许：WinForms 外置窗口、`GetAsyncKeyState` 轮询、`GetForegroundWindow`/`GetWindowThreadProcessId`（复用 `LeagueRespawnOverlayVisibility.IsGameForeground`）、`SendInput`（复用现有 sender）、LCU HTTP（复用现有）。

禁止出现：`OpenProcess`、`ReadProcessMemory`、`WriteProcessMemory`、`VirtualAllocEx`、`CreateRemoteThread`、`SetWindowsHookEx`、DLL 注入、驱动、游戏内 overlay 注入、读写游戏内存、加载/调用 WeGame（`wegame.exe`/`pallas.exe`/`TenPallas.dll`）及其 IPC/管道/票据、进程名/签名/启动链伪装、ACE/TP 探测或绕过、反调试/反虚拟机/检测规避。

其他规则：

- 所有不满足条件的路径静默失败：隐藏面板、不发送、不重试、不补偿。
- 不新增永久线程；轮询用 WinForms `Timer`（UI 线程，推荐）或现有轮询线程。
- 不修改现有 `LeagueQuickMessagePresets`（4 槽）的数据结构、文本与云字段；新增独立字段。
- 不改变现有 4 槽快捷键和 LCU 发送行为；本功能与它们并存。
- 不引入新依赖库；C# 7 风格（仓库现有代码基线），WinForms / .NET Framework 4.8。

## 3. 可复用组件

| 组件 | 位置 | 用途 |
|---|---|---|
| `LeagueInGameMessageSender` | [LeagueInGameMessageSender.cs](../src/FACM/League/LeagueInGameMessageSender.cs) | 局内 Enter→Unicode 文本→Enter；已含前台/修饰键/阶段/取消检查 |
| `LeagueRespawnOverlayVisibility.IsGameForeground()` | [LeagueRespawnOverlayHost.cs](../src/FACM/League/LeagueRespawnOverlayHost.cs) | 判断前台进程是否 `League of Legends` |
| `LeagueRespawnOverlayHost` | 同上 | 外置浮窗宿主模式：`Application.Idle` 挂 MainForm、UI 线程 Timer、`BeginInvoke` |
| `LeagueRespawnOverlayForm` | [LeagueRespawnOverlayForm.cs](../src/FACM/League/LeagueRespawnOverlayForm.cs) | 无边框、TopMost、`ShowWithoutActivation` 的窗口样式参考（**注意它带 `WS_EX_TRANSPARENT`，本功能不能带**） |
| `LeagueQuickMessagePresets` | [LeagueQuickMessagePresets.cs](../src/FACM/League/LeagueQuickMessagePresets.cs) | 现有 4 槽模型与文本归一化风格；`NormalizeMessage` 的 4 行/300 字限制不要改 |
| `LeagueNativeHotkeyService` | [LeagueNativeHotkeyService.cs](../src/FACM/League/LeagueNativeHotkeyService.cs) | 现有 `GetAsyncKeyState` 轮询写法参考（本功能不复用其 `LeagueHotkeyBinding`） |
| `LeagueQuickMessageForm` | [LeagueQuickMessageForm.cs](../src/FACM/League/LeagueQuickMessageForm.cs) | 设置对话框，新增第三个 Tab |
| `LeagueEfficiencyModule` | [LeagueEfficiencyModule.cs](../src/FACM/Application/Modules/LeagueEfficiencyModule.cs) | 模块接线、设置保存、Gameflow 观察、Dispose |
| `LeagueEfficiencyUiTextKeys` / `LeagueEfficiencyText` | [LeagueEfficiencyUiText.cs](../src/FACM/League/LeagueEfficiencyUiText.cs) | 新增 UI 文本键与默认值 |

## 4. 数据模型与持久化

### 4.1 新增 `AppSettings` 字段

```csharp
public string LeagueQuickMessagePanelKey { get; set; } = string.Empty;      // "" = 关闭；"Ctrl" | "Alt" | "Shift" | "~"
public string LeagueQuickMessagePanelPresets { get; set; } = string.Empty;  // JSON string[10]
```

默认空 = 关闭，旧数据天然兼容。注意 `AppSettings` 的属性名与新类名同名，按现有风格写全限定名。

- `BuildLines()` 追加（值必须归一化）：
  - `"LeagueQuickMessagePanelKey=" + (FACM.League.LeagueQuickMessagePanelKey.TryParse(LeagueQuickMessagePanelKey, out b, out _) ? b.ToString() : string.Empty)`
  - `"LeagueQuickMessagePanelPresets=" + FACM.League.LeagueQuickMessagePanelPresets.NormalizeJson(LeagueQuickMessagePanelPresets)`
- `ParseLines()` 追加两个大小写不敏感的 key 分支，并做归一化。

四处持久化必须同步（缺一不可）：

1. `AppSettings`（INI，行 ↔ 属性）
2. `AppSettingsRecovery` 的字段白名单
3. `CloudSettingsSnapshot`（`Capture` 与 `ApplyTo`，null 安全）
4. `GgmanPortableSettingsStore`（与现有 `LeagueQuickMessage*` 同处的归一化拷贝）

不需要改 cloudbase SQL（设置快照是 JSON）。

### 4.2 新文件 `src/FACM/League/LeagueQuickMessagePanelKey.cs`

```csharp
internal sealed class LeagueQuickMessagePanelKey
{
    // Vk: 0 表示关闭；IsModifier 仅用于文档/测试语义
    // 允许（Trim + 忽略大小写）："" = 关闭；"Ctrl" = VK_CONTROL 0x11；"Alt" = VK_MENU 0x12；
    //   "Shift" = VK_SHIFT 0x10；"~" / "Oemtilde" = VK_OEM_3 0xC0
    // 其他一律拒绝，返回中文错误（如 "不支持的呼出键。"）
    internal static bool TryParse(string text, out LeagueQuickMessagePanelKey binding, out string error);
    internal uint Vk { get; }
    internal bool Enabled { get { return Vk != 0; } }
    public override string ToString(); // 规范名："Ctrl" / "Alt" / "Shift" / "~" / ""
}
```

不要复用 `LeagueHotkeyBinding.TryParse`：它明确拒绝修饰键作主键，而面板需要 `Ctrl`（对齐 WeGame 截图，且按住 Ctrl 时数字键在游戏里是 Ctrl+数字，副作用比裸数字小）。

### 4.3 新文件 `src/FACM/League/LeagueQuickMessagePanelPresets.cs`

与现有 `LeagueQuickMessagePresets` 同风格，但独立常量与独立 10 槽：

```csharp
internal static class LeagueQuickMessagePanelPresets
{
    internal const int SlotCount = 10;            // 1..9 对应槽 0..8，0 对应槽 9
    internal const int MaximumMessageLength = 120; // 单行
    internal const int MaximumJsonLength = 4000;

    internal static string NormalizeMessage(string value); // null/空白→""；Trim；含 char.IsControl 或超长→""
    internal static string[] Parse(string json);           // 空/超长/长度≠10/异常→new string[10]；逐项 Normalize
    internal static string NormalizeJson(string json);     // Serialize(Parse(json))
    internal static string Save(string[] slots);           // 要求 length==10；序列化归一化结果
}
```

约定：空槽合法（显示为不可选）；无效输入按现有风格返回空数组而不是抛异常（`Save` 对错误长度抛 `ArgumentException`）。

## 5. 新运行时组件

### 5.1 `LeagueQuickMessagePanelState`（纯逻辑，新文件，可测）

把状态机与 Win32 读取分开，便于 smoke：

```csharp
internal sealed class LeagueQuickMessagePanelState
{
    internal struct Result { internal bool Show; internal bool Hide; internal int SelectedSlot; } // SelectedSlot = -1 无

    // digitsDown[slot]：slot 0..8 ← VK_1..VK_9；slot 9 ← VK_0
    internal Result Tick(bool holdDown, bool eligible, bool[] digitsDown);
    internal bool Visible { get; }
    internal void Reset();
}
```

规则（按顺序）：

1. `!holdDown`：若之前可见或之前按住，返回 `Hide=true`；清 `hold`、`visible`、全部数字边沿；返回。
2. `holdDown && !之前按住`：记按住；仅当 `eligible` 时 `Show=true`、`visible=true`。之后即使 `eligible` 变 true 也不补显示（必须重新按键）。
3. `visible && !eligible`：`Hide=true`，`visible=false`。
4. `!visible`：清数字边沿，返回。
5. `visible`：对每个 slot 做**按下沿**检测；每个键每次按下只触发一次（按住连发忽略，松开后可再按）；一次 tick 只报第一个新按下沿（`SelectedSlot`）。

### 5.2 新文件 `src/FACM/League/LeagueQuickMessagePanelForm.cs`

WinForms 外置面板：

- `FormBorderStyle.None`、`StartPosition.Manual`、`ShowInTaskbar=false`、`TopMost=true`、`AutoScaleMode.Dpi`、`Opacity≈0.94`；重写 `ShowWithoutActivation => true`。
- `CreateParams.ExStyle`：必须加 `0x08000000`（`WS_EX_NOACTIVATE`）、`0x00000080`（`WS_EX_TOOLWINDOW`）、`0x00000008`（`WS_EX_TOPMOST`）；**不得加** `0x00000020`（`WS_EX_TRANSPARENT`，否则鼠标点不到）。
- 布局：宽度约 400；最多 10 行，每行“序号 + 文案”；序号显示 `1`–`9`，第 10 条显示 `0`；空槽灰显且不可点。行点击（`MouseUp`/`Click`）抛 `Action<int>`（slot 下标）。点击不得调用 `Activate()`/`Focus()`；不得用 `ShowDialog`。
- 位置：主屏工作区底部居中（`x = area.Left + (area.Width - Width) / 2`，`y = area.Bottom - Height - 160`），并夹到工作区内。不用多显示器复杂逻辑。
- API：`SetItems(string[] presets)`（UI 线程调用）、`ShowPanel()`（只 `Show()`，不激活）、`HidePanel()`、`SlotClicked` 事件。
- 测试钩子：内部静态方法返回追加的 ExStyle 常量/或 `CreateParams` 计算函数，供 smoke 断言；必须能测出“含 NOACTIVATE/TOOLWINDOW/TOPMOST，不含 TRANSPARENT”。
- 颜色/字体沿用 `FacmDesignSystem`/`FacmThemeRuntime`，不要新建 designer 文件。

### 5.3 新文件 `src/FACM/League/LeagueQuickMessagePanelHost.cs`

职责：按键轮询、显示/隐藏面板、把点击/数字转给模块回调。

- 构造：`LeagueQuickMessagePanelHost(Func<LeagueDashboardPhaseState> phase, Action<int> selected)`。
- 线程模型：照抄 `LeagueRespawnOverlayHost` 的 `Application.Idle` 挂 `MainForm`、在 UI 线程建 `System.Windows.Forms.Timer`（`Interval = 30`）与面板 Form；跨线程状态更新用 `owner.BeginInvoke`，捕获 `InvalidOperationException`；析构时停 Timer、`Dispose` Form、解绑 `Application.Idle`/`ApplicationExit`。
- 公开 API：
  - `void Configure(string keyText, string presetsJson)`：解析/归一化；非法或为空 → 禁用并隐藏；合法 → 更新 key/预设并启用；刷新 Form 文案。
  - `void Observe(LeagueDashboardPhaseState state)`：记录最新状态（互斥保护）；调用后若不再 `eligible`，下一次 tick 隐藏（也可以在 UI 线程立即隐藏）。
  - `void Dispose()`。
- 每 30ms tick（UI 线程）：
  - 读取 `hold = (GetAsyncKeyState(vk) & 0x8000) != 0`；按槽位映射读 10 个数字键（`GetAsyncKeyState`，非 hook）。
  - `eligible = 最新 state != null && state.Connected && state.Phase == "InProgress" && LeagueRespawnOverlayVisibility.IsGameForeground()`。
  - 调 `state.Tick(hold, eligible, digits)`；`Show` → `form.SetItems(presets)` 后 `form.ShowPanel()`；`Hide` → `form.HidePanel()`；`SelectedSlot >= 0` → `selected(slot)`（回调方负责异步发送，不能阻塞 tick）。
- 注意：不要写 `SetWindowsHookEx`；不要为了吞键做任何钩子。状态机本身由 `LeagueQuickMessagePanelState` 单测，host 不要求单独做 Win32 注入测试。

## 6. 模块接线（`LeagueEfficiencyModule`）

- 新字段 `private LeagueQuickMessagePanelHost _quickMessagePanel;`。
- `Initialize()`：在 `_inGameMessages`、`_hotkeys` 创建之后：

  ```csharp
  _quickMessagePanel = new LeagueQuickMessagePanelHost(
      () => _dashboard.CurrentGameflowState,
      SendPanelQuickMessage);
  ConfigureQuickMessagePanel();
  ```

- 新属性：
  - `QuickMessagePanelKey`：返回 `LeagueQuickMessagePanelKey.TryParse` 规范化后的 `ToString()`（非法→`""`）。
  - `QuickMessagePanelPresetsJson`：返回 `LeagueQuickMessagePanelPresets.NormalizeJson(settings.LeagueQuickMessagePanelPresets)`。
- 新方法 `public bool TrySaveQuickMessagePanelSettings(string keyText, string presetsJson, out string error)`：
  1. 归一化 presets（`LeagueQuickMessagePanelPresets.NormalizeJson`）；
  2. `LeagueQuickMessagePanelKey.TryParse(keyText, out binding, out error)`，失败返回 false；
  3. 写 `settings.LeagueQuickMessagePanelKey = binding.ToString()`、`settings.LeagueQuickMessagePanelPresets = normalizedPresets`；
  4. `settings.Save()` 后 `ConfigureQuickMessagePanel();` 返回 true。
- `private void ConfigureQuickMessagePanel()`：读当前设置 → 解析 key/presets → 非法则禁用并 `AppLog.Warning` → `_quickMessagePanel?.Configure(canonicalKey, normalizedPresets)`。
- `private async Task SendPanelQuickMessageAsync(int index)`：

  ```csharp
  var presets = LeagueQuickMessagePanelPresets.Parse(QuickMessagePanelPresetsJson);
  if (index < 0 || index >= presets.Length) return;
  var text = presets[index];
  if (string.IsNullOrEmpty(text)) return;
  var phase = _dashboard.CurrentGameflowState;
  if (phase == null || !phase.Connected || phase.Phase != "InProgress") return;
  await _inGameMessages.SendAsync(text, QuickMessageIntervalMs).ConfigureAwait(false);
  ```

  回调入口 `private void SendPanelQuickMessage(int index) => SendPanelQuickMessageAsync(index).Forget("League quick-message panel");`（`.Forget` 是仓库现有扩展，参考 `SendSavedQuickMessageAsync` 的用法）。
- `HandleGameflowState(state)`：在 `_respawnOverlay?.Observe(state);` 旁边加 `_quickMessagePanel?.Observe(state);`。已有的 `if (state == null || ... Phase != "InProgress") _inGameMessages?.Cancel();` 不动。
- `HandleAppSettingsSaved(settings)`：加 `ConfigureQuickMessagePanel();`（云恢复会走这里）。
- `Dispose()`：在 disposals 中加 `_quickMessagePanel?.Dispose(); _quickMessagePanel = null;`。

## 7. 设置界面（`LeagueQuickMessageForm`）

- 保持现有“固定消息”“动态”两个 Tab 与全部文本、按键不变。
- 新增第三个 Tab（文本键 `LeagueEfficiencyQuickMessagePanelTab`，默认“喊话面板”）：
  - 一行说明文字（`LeagueQuickMessagePanelHint`）。
  - 呼出键 `ComboBox`（DropDownList）：`关闭` / `Ctrl` / `Alt` / `Shift` / `~`，保存值分别为 `""` / `"Ctrl"` / `"Alt"` / `"Shift"` / `"~"`。
  - 10 个单行 `TextBox`，`MaxLength = LeagueQuickMessagePanelPresets.MaximumMessageLength`，行首标签 `1`…`9`、`0`；打开时由 `module.QuickMessagePanelKey` 与 `module.QuickMessagePanelPresetsJson` 填充。
  - “保存面板设置”按钮：读下拉框与 10 个框 → `LeagueQuickMessagePanelPresets.Save(values)` → `_module.TrySaveQuickMessagePanelSettings(key, json, out error)` → 状态标签显示 `QuickMessagePanelSaved` 或错误文本。
  - 所有新增文本走 `LeagueEfficiencyUiTextKeys` + `LeagueEfficiencyText` 默认字典（`ValidateUiContract` 要求每个默认非空）；不要修改已有键的默认值。
- 新增 UI 文本键（名字可按现有命名风格微调，但必须成对加 key 常量与默认值）：

  | 键 | 默认文本 |
  |---|---|
  | `LeagueEfficiencyQuickMessagePanelTab` | 喊话面板 |
  | `LeagueQuickMessagePanelHint` | 对局内按住呼出键显示面板，按 1–9/0 或点击发送；仅游戏前台且在对局中生效。默认关闭。 |
  | `LeagueQuickMessagePanelKey` | 呼出键 |
  | `LeagueQuickMessagePanelOff` | 关闭 |
  | `LeagueQuickMessagePanelSave` | 保存面板设置 |
  | `LeagueQuickMessagePanelSaved` | 面板设置已保存。 |
  | `LeagueQuickMessagePanelInvalid` | 呼出键不受支持，未保存。 |

## 8. 测试与验证

新增 `src/FACM/League/LeagueQuickMessagePanelSmokeTest.cs`，提供 `Validate()`，并在 `LeagueQuickMessageSmokeTest.Validate()` 里调用（现有链路：`--league-history-test` → `LeagueLobbyInvitationSmokeTest.Validate()` → `LeagueQuickMessageSmokeTest.Validate()` → `LeagueInGameMessageSmokeTest.Validate()`）。

必须覆盖：

1. `LeagueQuickMessagePanelPresets`：10 槽 round-trip；去首尾空白；含控制字符（`\r`/`\n`/`\t`）拒绝；超 120 字拒绝；JSON 长度≠10 全空；`NormalizeJson` 幂等。
2. `LeagueQuickMessagePanelKey`：`""`/`Ctrl`/`Alt`/`Shift`/`~`/`Oemtilde` 通过且规范化；`a`、`1`、`Ctrl+A`、`F8`、垃圾文本拒绝。
3. `LeagueQuickMessagePanelState`（纯逻辑，不需要窗口）：
   - 按住+eligible → Show；按住+不 eligible → 不 Show；eligible 变 false → Hide；
   - 数字按下沿只触发一次，按住连发忽略；未显示时数字忽略；松手 Hide 并清边沿；
   - 槽位映射：`digitsDown[0..8]` 对应 `1..9`，`[9]` 对应 `0`。
4. 窗体样式测试钩子：ExStyle 含 `NOACTIVATE|TOOLWINDOW|TOPMOST`，不含 `TRANSPARENT`。
5. 设置四处 round-trip：`AppSettings.ParseLines`（两条新 INI 行）、`CloudSettingsSnapshot.Capture/ApplyTo`、`GgmanPortableSettingsStore.Validate`、`AppSettingsRecovery` 白名单含两个新字段名；旧快照缺字段时默认 `""`。
6. 现有测试不退化：`LeagueQuickMessageSmokeTest`、`LeagueInGameMessageSmokeTest`、`LeagueEfficiencySmokeTest`。

验证命令（Windows，Release）：

```
msbuild FACM.sln /restore /m /p:Configuration=Release /p:Platform="Any CPU" /v:minimal
src\FACM\bin\Release\net48\FACM.exe --league-history-test
src\FACM\bin\Release\net48\FACM.exe --facm-host-test
src\FACM\bin\Release\net48\FACM.exe --performance-contract-test
```

（输出路径以本机实际为准；CI 走 `.github/workflows/build.yml` 的 MSBuild + 同一批 smoke。）

## 9. 已知边界（写进代码注释/文档即可，不要试图解决）

- 外置 TopMost 窗在**独占全屏**下不可见；只在无边框/窗口化保证可用。不做游戏内 overlay 注入。
- 轮询读键不吞键：按住 Ctrl 时按数字，游戏也会收到 Ctrl+数字（可能触发游戏的组合键）；若把呼出键改成 `~`，裸数字可能触发物品快捷键。建议默认/推荐 `Ctrl`。
- 游戏以管理员权限运行时，普通权限进程的 `SendInput` 可能被 UIPI 阻挡 → 静默失败。
- 玩家正在聊天框输入时按呼出键可能弹出面板（不注入就不知道聊天焦点）→ 用户可关闭。
- 反作弊判定是黑盒；本功能不包含任何规避手段，也不保证被判定结果。
- 不拉取 WeGame 的 `GetShoutMessage` 方案，不调用 WeGame 进程/管道/DLL；文案由用户自行编辑。
- 不做方案分组、不做动态英雄名替换（后续可在本地用现有 dynamic 数据合成出文案再填入面板预设）。

## 10. 建议实现顺序

1. 数据层：`LeagueQuickMessagePanelKey`、`LeagueQuickMessagePanelPresets`、`AppSettings` 两字段 + Recovery/Cloud/Portable 三处 + 对应 smoke。先跑通现有 smoke 链。
2. 纯逻辑：`LeagueQuickMessagePanelState` + smoke。
3. 窗口与宿主：`LeagueQuickMessagePanelForm`、`LeagueQuickMessagePanelHost`（照 Respawn host 的 attach/UI 线程模式），加样式测试钩子。
4. 模块接线 + 设置 UI Tab + UI 文本键，补 smoke 调用；跑全部验证命令。
5. 实机验收（按第 1 节清单），结果记录到 `docs/PROJECT_STATE.md`，更新 `docs/ARCHITECTURE.md` 的快捷消息段落，并遵循 `AGENTS.md` 的仓库知识维护要求。

## 11. 实现陷阱提醒

- `LeagueHotkeyBinding` 不能当面板键模型（拒绝修饰键）。
- 面板窗口不要带 `WS_EX_TRANSPARENT`（参考的复活倒计时窗口是 click-through 的，不能照抄那一位）。
- 窗口必须 `ShowWithoutActivation` + `WS_EX_NOACTIVATE`，不要调用 `Activate()`/`Focus()`/`ShowDialog()`。
- 轮询 Timer 建在 UI 线程；跨线程用 `owner.BeginInvoke`，处理 `InvalidOperationException`/`ObjectDisposedException`。
- `LeagueRespawnOverlayVisibility.IsGameForeground()` 判断的是进程名 `League of Legends`，直接复用，不要用窗口标题。
- 新字段必须 null 安全、默认关闭；不要改动现有 4 槽预设的归一化行为与 UI 文本默认值。
- 新增文本必须成对加 key 常量与默认值，否则 `ValidateUiContract` 或 UI 文本契约 workflow 会失败。
- 不给功能加新线程、新钩子、新库。
