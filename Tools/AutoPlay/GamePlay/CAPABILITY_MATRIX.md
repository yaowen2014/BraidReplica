# GamePlay 自动化能力矩阵与缺口分析

更新时间: 2026-04-10

## 1. 目标与范围

本文档聚焦 `Tools/AutoPlay/GamePlay/` 现有自动化能力，回答 3 个问题：

1. 这套脚本当前能做什么。
2. 应该按什么顺序调用，才能最快进入可验证状态。
3. 为了支撑更可靠的玩法回归，还缺哪些关键能力。

这里分析的是 **GamePlay 直进调试链路**，不是 `Tools/AutoPlay/` 顶层那套从 `MainMenu` 开始的完整流程。

## 2. 运行前提

当前目录下脚本依赖以下前提：

- Unity Editor 已打开当前项目。
- `Temp/UnityReplIpc/Requests` 与 `Temp/UnityReplIpc/Responses` 存在。
- 已安装并启用：
  - `com.lambda-labs.unity-repl`
  - `com.lambda-labs.unity-agent-input`
  - `com.lambda-labs.unity-agent-vision`
- 输入模拟要求在 Play Mode 下运行。
- 当前链路默认通过 `LevelProgressManager.LoadStandaloneArtLevelSelection(sceneName, levelNumber)` 从 `GamePlay` 直接进入目标关卡。

## 3. 能力矩阵

| 能力分类 | 入口文件 | 当前能力 | 主要输入 | 主要输出/观察值 | 典型用途 | 主要局限 |
| --- | --- | --- | --- | --- | --- | --- |
| 场景准备 | `gameplay.sh` | 串起完整直进链路：打开 `GamePlay`、进 Play Mode、加载目标关卡、等待 ready、截图 | `sceneName`、`levelNumber` | 控制台文本、ready 轮询结果、截图文件 | 快速进入可测试关卡 | 失败判断主要依赖文本匹配；不覆盖 MainMenu/Lab 流程 |
| 场景打开 | `01_open_gameplay.cs` | 打开 `Assets/_Project/Scenes/GamePlay.unity` | 无 | 场景名或 “already open” | 单步调试起点 | 只处理场景，不处理运行态 |
| 进入运行 | `02_enter_playmode.cs` | 进入 Play Mode | 无 | `"Entering Play Mode"` | 为后续运行态检查做准备 | 不保证域重载完成 |
| PlayMode 探测 | `03_check_playmode.cs` | 返回当前是否处于 Play Mode 及活动场景 | 无 | `playing=<bool>, scene=<name>` | 脚本轮询、故障定位 | 只看 PlayMode，不看游戏是否 ready |
| 关卡加载 | `04_load_standalone.cs` | 调用 standalone 入口加载默认关卡 `ArtLevel_Kitchen` L4 | 固定默认值 | `"LoadStandaloneArtLevelSelection triggered"` | 手工验证 standalone 入口 | 默认值写死；实际更推荐由 `gameplay.sh` 动态生成脚本 |
| 游戏就绪探测 | `05_check_game.cs` | 检查已加载场景、`GameManager` 状态、P1/P2、当前 ArtLevel、是否正在加载 | 无 | `scenes/state/p1/p2/art/artLoading` 文本 | 判断是否已进入真正可玩的 Gameplay | 只做轻量状态探测，没有业务断言 |
| 截图 | `06_screenshot.cs` | 截取带 UI 的 Game View 图片 | 可选文件名前缀由调用方控制 | 截图路径 | 视觉留档、人工比对 | 没有图像断言，不会自动判断 UI 是否正确 |
| 键盘输入冒烟 | `07_test_input.sh` | 模拟 `W/A/S/D` 与 `Digit1-5`，并在前后取坐标和截图 | 无 | 按键执行结果、位置变化、截图 | 验证输入链路是否通、建造快捷键是否响应 | 只覆盖键盘；不判断具体 UI 状态或建造结果 |
| 协程输入冒烟 | `08_coroutine_input.cs` | 在 Unity 协程里跨帧执行 `W/A/S/D` 与 `Digit1-5` | 无 | `"coroutine input test done"` | 需要把多帧输入收敛到单次 REPL 调用时使用 | 只是演示型脚本，缺少位置/UI/状态断言 |
| 玩家位置探测 | `get_pos.cs` | 读取 `Player1` 世界坐标 | 无 | `P1=(x,y,z)` | 判断移动是否生效 | 假设 `GameManager.Player1` 一定存在，冷启动时不安全 |
| 建造专项回归 | `09_test_sandbag_right_build.cs` | 在 `ArtLevel_Kitchen` 的准备阶段，自动完成沙袋选择、第一次建造、第二次向右建造，并给出 `PASS/FAIL` | 固定目标关卡、固定玩家位置、固定建造物类型 | 详细日志、截图、PASS/FAIL | 验证 BuildingSystem、BuildPreview、材料扣减、摆放结果 | 强依赖 Kitchen、Preparation、P1、沙袋命名与商店结构；不是通用建造测试 |

## 4. 推荐调用顺序

## 路径 A：最快进入“可观察 Gameplay”状态

适用场景：

- 快速验证当前关卡能不能进。
- 先拿到截图、玩家实例和基本状态。

推荐顺序：

1. `./Tools/AutoPlay/GamePlay/gameplay.sh [sceneName] [levelNumber]`
2. 如需二次确认，运行 `03_check_playmode.cs`
3. 如需确认 ready 条件，运行 `05_check_game.cs`
4. 如需保留证据，运行 `06_screenshot.cs`

说明：

- 这是默认主链路。
- 如果只是“我要先进去看看”，不要手工拆步骤，直接跑 `gameplay.sh`。

## 路径 B：输入链路验证

适用场景：

- 验证 `unity-agent-input` 当前会话是否可用。
- 确认 Player1 至少能响应移动和建造快捷键。

推荐顺序：

1. 先执行 `gameplay.sh`
2. 执行 `./Tools/AutoPlay/GamePlay/07_test_input.sh`
3. 如需在单次 REPL 里执行多帧输入，再改用 `08_coroutine_input.cs`
4. 如需精确核对位移，再手动补一次 `get_pos.cs`

说明：

- `07_test_input.sh` 是最适合排查输入工具链是否断掉的脚本。
- `08_coroutine_input.cs` 更适合后续被嵌入专项用例，而不是单独作为主入口。

## 路径 C：建造专项回归

适用场景：

- 验证准备阶段建造系统是否还能正常选中、预览、摆放和生成对象。
- 回归沙袋相邻摆放逻辑。

推荐顺序：

1. 先执行 `./Tools/AutoPlay/GamePlay/gameplay.sh ArtLevel_Kitchen 4`
2. 确认 `05_check_game.cs` 已进入 `state=Playing`
3. 运行 `09_test_sandbag_right_build.cs`
4. 根据脚本返回的 `PASS/FAIL`、截图路径和日志定位问题

说明：

- 该脚本已经具备“业务断言 + 截图留档”的雏形。
- 这是当前目录中最接近自动化回归测试的能力，不只是 smoke test。

## 路径 D：分步调试

适用场景：

- `gameplay.sh` 超时，但不知道卡在哪一步。
- 需要单独验证 `GamePlay` 直进状态机。

推荐顺序：

1. `01_open_gameplay.cs`
2. `02_enter_playmode.cs`
3. 轮询 `03_check_playmode.cs`
4. 运行 standalone 加载调用
5. 轮询 `05_check_game.cs`
6. 运行 `06_screenshot.cs`

说明：

- 分步调试只在排障时使用。
- 正常日常联调用 `gameplay.sh` 更高效。

## 5. 现有能力覆盖结论

当前 `Tools/AutoPlay/GamePlay/` 已经覆盖了以下 4 类基础能力：

1. **直进准备能力**：无需经过 MainMenu/Lab，即可快速把项目拉到指定 Gameplay 关卡。
2. **基础运行态探测能力**：知道当前场景、GameState、P1/P2 是否存在、ArtLevel 是否完成加载。
3. **基础输入注入能力**：能发键盘输入，并初步确认输入对角色或快捷栏产生影响。
4. **单项业务回归能力**：已经存在一个真正带业务断言的建造脚本，可视为“更正式自动化”的模板。

但这套工具链还明显停留在 **Preparation 阶段 + 键盘驱动 + 人工观察为主** 的阶段。

## 6. 缺失能力分析

以下缺口按优先级排序。

### P0：战斗阶段自动化缺失

当前问题：

- 现有脚本只保证进入 `Playing`，没有继续推进到可靠的 Combat 验证。
- 没有脚本检查敌人是否正常生成、波次是否推进、战斗失败/胜利是否正常结算。

影响：

- 对最核心的战斗玩法几乎没有自动化防线。
- 涉及 `Wave`、敌人生成、伤害、死亡、掉落、结算的改动，仍主要依赖人工回归。

建议补齐：

- `10_wait_combat_phase.cs`：等待从 `Preparation` 进入 `Combat`。
- `11_check_wave_runtime.cs`：输出当前波次、存活敌人数、剩余敌人数、Phase。
- `12_force_start_wave.cs` 或等效触发：缩短准备阶段，快速进入战斗。
- `13_check_victory_or_failure.cs`：验证一局是否到达明确结束态。

优先级原因：

- 战斗是主玩法核心，回归价值最高。
- 这类能力会直接支撑后续波次配置、敌人 AI、掉落、建造收益的验证。

### P0：UI 断言能力缺失

当前问题：

- 已有截图能力，但没有任何自动断言。
- 无法程序化判断“准备阶段 UI 出没出现”“快捷栏有没有切换”“失败弹窗有没有弹出”。

影响：

- 现在截图主要用于人看，不适合快速批量回归。
- UI 或状态文案错误很容易漏掉。

建议补齐：

- `check_hud_state.cs`：直接读取 HUD 关键控件是否激活、文本内容、选中槽位。
- `check_build_selection.cs`：读取当前建造栏选中项，而不是只按数字键。
- `check_result_ui.cs`：读取胜利/失败/波次结算 UI 是否出现。

优先级原因：

- 很多玩法问题最终体现在 UI 状态，而不只是底层对象。
- 与截图结合后，可以形成“状态断言 + 视觉留档”的闭环。

### P1：鼠标建造与指针交互缺失

当前问题：

- 现有脚本只使用键盘输入。
- 虽然扩展层支持鼠标按键和坐标移动，但当前目录没有实际脚本覆盖这类流程。

影响：

- 不能验证更真实的建造链路。
- 无法覆盖依赖光标位置、射线检测、拖拽、点击确认的交互。

建议补齐：

- `mouse_place_buildable.cs`：移动鼠标到屏幕目标区域并执行点击放置。
- `check_pointer_hit.cs`：读取当前指针命中的地面/建造格/阻挡物。
- `test_rotate_and_place.cs`：覆盖旋转、确认、取消、非法区域摆放。

优先级原因：

- 很多建造类 bug 不会在快捷键 smoke test 里暴露。
- 这会比“直接改 BuildPreview 位置然后 TryBuild”更接近真实用户行为。

### P1：双人本地联动验证不足

当前问题：

- `05_check_game.cs` 会打印 `p1/p2`，但后续操作基本只围绕 `Player1`。
- 现有输入测试没有覆盖双人同时移动、双人快捷栏、双人建造、资源竞争。

影响：

- 本地双人是项目核心卖点之一，但当前 `GamePlay` 直进链路只覆盖了半条路。

建议补齐：

- `test_dual_player_input.cs`：同时验证 P1/P2 运动与输入隔离。
- `test_dual_build_selection.cs`：验证 P1 与 P2 选择不同建造槽位不会串台。
- `check_dual_spawn_state.cs`：验证两名玩家出生点、朝向、控制器状态。

优先级原因：

- 双人联动经常引入输入串扰、相机/控制归属错误、建造归属错误。

### P1：联机 Host / Client 验证能力缺失

当前问题：

- 当前 `GamePlay` 目录只面向 standalone 单实例直进。
- 没有覆盖 Host 等待 Client、Client 跟随 Host 进关、断线恢复等多人流程。

影响：

- 无法验证近期与 `GamePlay` standalone 入口相关的联机状态机调整。
- 对 FishNet 连接态、选关同步、客户端等待态几乎没有脚本保护。

建议补齐：

- Host 侧：
  - `check_network_mode_ui.cs`
  - `check_waiting_remote_client.cs`
  - `check_host_unlock_level_select.cs`
- Client 侧：
  - `check_waiting_host.cs`
  - `check_client_follow_load.cs`
- 编排层：
  - 单独的双实例启动脚本，负责 Host/Client 顺序启动与日志聚合。

优先级原因：

- 该方向直接对应当前 GamePlay standalone 入口的多人联调需求。

### P2：更丰富的业务断言模板缺失

当前问题：

- 只有一个沙袋脚本具备较完整的断言。
- 其他能力大多还是“能跑”“能看到截图”，不是“能明确判断正确性”。

建议补齐：

- 资源类：
  - 材料扣减前后对比
  - 建造失败时材料不应扣减
- 波次类：
  - 敌人数量/路径/波次推进
- 角色类：
  - 生命值变化
  - 被击倒或死亡状态
- 炮台类：
  - 建成后是否激活、是否索敌、是否开火

优先级原因：

- 这是把 smoke test 升级成回归测试的关键一步。

### P2：失败恢复与调试信息标准化不足

当前问题：

- `gameplay.sh` 对 REPL 调用大量采用 `|| true`，局部失败后更依赖超时暴露问题。
- 各脚本输出格式不统一，后续很难自动聚合。

建议补齐：

- 统一输出格式：`PASS/FAIL + key=value`。
- 在超时脚本里自动补截图和关键状态抓取。
- 增加 `cleanup_input.cs` 或统一调用 `InputUtility.ClearAllInput()`，避免残留输入影响后续用例。

## 7. 建议的建设顺序

如果要把这套工具链从“调试辅助”升级到“玩法回归入口”，建议按下面顺序补能力：

1. **战斗阶段探测与推进**
2. **UI 状态断言**
3. **双人本地输入/建造验证**
4. **鼠标建造链路**
5. **Host/Client 双实例联机验证**
6. **更多业务断言模板与统一输出规范**

原因：

- 第 1、2 步能最快提升自动化判定质量。
- 第 3、4、5 步分别覆盖本项目最关键的交互维度：本地双人、建造玩法、联机流程。
- 第 6 步用于把零散脚本沉淀成稳定测试资产。

## 8. 对后续脚本设计的约束建议

为了避免 `GamePlay` 目录继续堆积“只能人工看输出”的临时脚本，建议后续新增脚本遵循以下约束：

1. 默认输出 `PASS` 或 `FAIL`，不要只输出描述性文本。
2. 所有脚本都明确说明前置条件：关卡、Phase、玩家槽位、网络模式。
3. 失败时自动输出最小诊断包：
   - 当前场景列表
   - `GameState`
   - `LevelPhase`
   - 关键单例是否存在
   - 截图路径
4. 优先把“可复用探测”抽成小脚本，把“业务流程断言”写成单独测试脚本。
5. 避免把关卡名、坐标、建造物类型写死在太多脚本里；若必须写死，要在文件头说明。

## 9. 总结

`Tools/AutoPlay/GamePlay/` 当前已经具备：

- 一条高效的 standalone 直进 Gameplay 主链路。
- 一套可工作的 REPL、截图、键盘输入能力。
- 一个具备真实业务断言价值的建造专项脚本。

它的主要短板也很明确：

- 没有战斗阶段回归。
- 没有 UI 自动断言。
- 没有鼠标建造。
- 没有双人/联机自动化闭环。

因此，当前最合理的定位是：

**它已经是一个合格的 Gameplay 调试底座，但还不是完整的玩法自动化测试框架。**
