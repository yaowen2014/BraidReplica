# TimeScale 残留导致场景冻结修复计划

关联 Issue：暂无

## 状态

- 原因分析：已完成
- 即时处理：已完成
- 代码改动：已完成
- 验证：已完成，结果见下方「执行结果」

## 问题描述

直接运行场景时出现以下现象：

- 玩家浮在空中，不响应移动按键
- 所有敌人都不移动
- 整个地图像卡住一样
- 但按 Shift 有反应
- 伴随报错提示

复现场景：`Assets/Scenes/Main/World3/Levels/Raw/World3-IReservable.unity`

## 已确认的原因

编辑器中实测 `Time.timeScale == 0`（此时并未处于 Play 模式）。

`timeScale = 0` 会同时造成以下后果，与现象逐条吻合：

| 现象 | 机制 |
| --- | --- |
| 玩家浮在空中、不落地 | 固定步长不再推进，`FixedUpdate` 与物理停止，重力不作用 |
| 所有敌人不动 | 敌人的移动逻辑写在 `FixedUpdate` |
| 地图像卡住 | `Time.deltaTime` 为 0，所有按缩放时间推进的逻辑冻结 |
| 按 Shift 仍有反应 | `Update()` 在 `timeScale = 0` 时照常执行，而 Shift 是回溯键（`TimeRewindManager.rewindKey = Key.LeftShift`，`alternateRewindKey = Key.RightShift`），输入正是在 `Update` 中读取 |

残留原因：

1. Unity **不会**在进入 Play 模式时重置 `Time.timeScale`。它是引擎级全局值，会跨越 Play 会话保留。上一次会话结束时是 0，下一次运行就会以 0 启动。
2. 工程内唯一写 `Time.timeScale` 的代码是 `Assets/Common/Scripts/SystemMenu/GamePauseService.cs`：`Acquire()` 把它置 0，`Dispose()` 才恢复。只要出现一次"暂停状态没有被正常释放"，0 就会被带进下一次运行。
3. 本次会话中，AI 助手为抓取帧级时序，曾用 REPL 直接执行 `Time.timeScale = 0f` 冻结时间，也是本次残留的来源之一，已确认复位。

## 关于报错

`./问题相关.log` 经核对是 **2026-09-17 19:16 的旧文件**，早于本次会话，内容是：

```
Assets\Common\Tests\Editor\Rewind\TimeRewindManagerGlobalTimelineTests.cs(198,58): error CS1503: Argument 1: cannot convert from 'long' to 'string'
Assets\Common\Tests\Editor\Rewind\TimeRewindManagerGlobalTimelineTests.cs(207,59): error CS1503: Argument 1: cannot convert from 'long' to 'string'
```

当前该文件第 198 / 207 行已不是这种写法；`scriptCompilationFailed` 为 False，Edit 模式测试 151 通过 / 3 个既有失败，`Editor.log` 最近 500 行也没有异常。

结论：该日志不反映本次故障，需要重新提供实际报错原文才能定位。

## 修复目标

- 任何来源残留的暂停与时间标度状态，都不能再让场景静默冻结
- 不改变暂停菜单的正常行为（暂停时世界冻结、恢复时正常）
- 让"时间标度残留"这类问题在下一次进入 Play 时自动被纠正，而不是靠人记得复位

## 执行计划

### 1. 新增编辑器守卫 `PlayModeTimeScaleGuard`

新增 `Assets/Common/Editor/PlayModeTimeScaleGuard.cs`：

- 使用 `[InitializeOnLoad]` 静态构造，订阅 `EditorApplication.playModeStateChanged`
- 在 `ExitingEditMode`（进入 Play 之前）与 `EnteredEditMode`（退出 Play 之后）执行：

```csharp
Time.timeScale = 1f;
AudioListener.pause = false;
GamePauseService.ResetForPlayMode();
```

### 2. 清理 `GamePauseService` 的静态残留

在 `Assets/Common/Scripts/SystemMenu/GamePauseService.cs` 中新增：

```csharp
public static void ResetForPlayMode()
{
    Tokens.Clear();
    previousTimeScale = 1f;
}
```

避免静态令牌集合与 `previousTimeScale` 跨会话残留，导致 `IsPaused` 与实际 `Time.timeScale` 不一致。

### 3. `Acquire` 增加防御（可选）

当前 `Acquire` 会把 `previousTimeScale` 记为当时的 `Time.timeScale`，若记录瞬间已是异常值，恢复时可能还原成错误状态。可加一条防御：`Tokens` 为空且当前 `Time.timeScale <= 0f` 时，把 `previousTimeScale` 记为 1 再置 0。

### 4. 约束诊断手法

后续诊断不再使用全局 `Time.timeScale` 冻结帧；如确有必要，必须用 `try/finally` 保证恢复，并在脚本里显式复位 `AudioListener.pause`。

### 5. 不改动 `SystemMenuController`

其 `OnDestroy() → CloseMenu() → Dispose()` 链路是完整的，暂停令牌能正常释放，无需修改。

## 验证计划

1. **守卫有效性**：在编辑器中手动把 `Time.timeScale` 设为 0，然后进入 Play；预期守卫把它复位为 1，玩家正常下落、敌人正常移动。
2. **暂停功能回归**：Esc 打开系统菜单 → 世界冻结；关闭菜单 → 世界恢复；期间 `Time.timeScale` 在 0 与 1 之间正确切换。
3. **跨会话**：连续多次"进入 Play → 暂停 → 直接退出 Play → 再进入 Play"，确认不再出现冻结。
4. **进入 Play 后的初始状态**：`Time.timeScale == 1f`、`AudioListener.pause == false`。
5. **测试套件**：`Assets/Common/Tests` 的 Edit 模式测试与基线比对（当前基线 151 通过 / 3 个既有失败）。

## 风险与注意

- 守卫会在进入 Play 时强制复位时间标度。若将来存在"故意以 `timeScale = 0` 启动"的设计，需要另行为其开例外。
- 一并复位 `AudioListener.pause`，避免暂停残留导致进入 Play 后没有声音。
- 这次事故的直接教训是：诊断脚本只要动过全局状态，就必须保证恢复。建议把该约束写进工程规则。

## 相关文件

- `Assets/Common/Scripts/SystemMenu/GamePauseService.cs`（唯一写 `Time.timeScale` 的代码）
- `Assets/Common/Scripts/SystemMenu/SystemMenuController.cs`（暂停令牌的获取与释放）
- `Assets/Common/Scripts/Rewind/TimeRewindManager.cs`（Shift 为回溯键）

## 执行结果

### 代码改动

- 新增 `Assets/Common/Editor/PlayModeTimeScaleGuard.cs`
  - `[InitializeOnLoad]` 静态构造：订阅 `EditorApplication.playModeStateChanged`，并先复位一次（脚本重载后也生效）
  - 在 `ExitingEditMode`（进入 Play 之前）与 `EnteredEditMode`（退出 Play 之后）执行 `Time.timeScale = 1f; AudioListener.pause = false; GamePauseService.ResetForPlayMode();`
- `Assets/Common/Scripts/SystemMenu/GamePauseService.cs`
  - 新增 `ResetForPlayMode()`：清空 `Tokens`、把 `previousTimeScale` 复位为 1

执行计划第 3 步（`Acquire` 增加防御）经复核后**未实施**：`Dispose()` 中已有 `previousTimeScale <= 0f ? 1f : previousTimeScale` 的兜底，即使 `Acquire` 记录到 0，释放时也会恢复为 1，再加一层判断属于冗余代码。

### 验证结果

| 验证项 | 结果 |
| --- | --- |
| 进入 Play 前清除残留 | 先把 `Time.timeScale` 置 0、`AudioListener.pause` 置 true，进入 Play 后读到 `timeScale=1`、`audioPaused=False`、`IsPaused=False` |
| 场景确实在运行 | 玩家从空中下落（y 1.95 → 1.50），敌人位置逐帧变化 |
| 暂停服务本身正常 | `Acquire` 后 `timeScale=0`；`Dispose` 后 `timeScale=1`、`IsPaused=False` |
| 暂停中退出 Play 再进入 | 暂停状态下退出 Play 后立即读到 `timeScale=1`、`IsPaused=False`；再次进入 Play 后玩家从 1.95 落到 0.45、敌人正常移动 |
| Edit 模式测试 | 151 通过 / 3 失败，与既有基线一致（`GroundConnectivity2DContactTests`、`RewindEntityLifecycleIntegrationTests`、`TyndallLightShaftBatchTests`） |

### 待办

- [x] 新增编辑器守卫 `PlayModeTimeScaleGuard`
- [x] `GamePauseService` 增加 `ResetForPlayMode()`
- [x] 验证残留清除、暂停功能回归、跨会话、测试套件
- [x] 把"诊断脚本不得残留全局状态"写进工程规则：`ENGINEERING_RULES.md` 新增 `Global Editor State Rule`
- [x] 提交本次改动（守卫、`GamePauseService` 与本文档）
