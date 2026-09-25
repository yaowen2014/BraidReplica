# Issue #239：系统菜单按 W/S 一次移动 2 个菜单项——执行计划

## 目标

`ESC` 唤出系统菜单后，按一次 `W`/`S`（以及方向键、手柄摇杆/十字键）时，菜单高亮只移动 **1** 个菜单项，并保持菜单现有的全部交互行为不变：打开时焦点落在「继续游戏」、碎片页可返回、确认框焦点落在取消、禁用项不被选中、鼠标点击不受影响。

## 背景与现象

见 Issue [#239](https://github.com/yaowen2014/BraidReplica/issues/239)：同一按键被「菜单自绘导航」和「UI Toolkit 内置导航」各消费一次，净效果是一次移动 2 项。

## 根因（已确认）

| 消费者 | 位置 | 行为 |
| --- | --- | --- |
| 菜单自绘导航 | `Assets/Common/Scripts/SystemMenu/SystemMenuController.cs:131`（`Update()`）→ `FocusNextAction`（同文件 `:315`） | 一次 `W`/`S`/`↑`/`↓` 移动 1 项，代码内确认单次调用只改 1 |
| UI Toolkit 内置导航 | Unity 6 的 `UnityEngine.UIElements.InputSystem.InputSystemEventSystem`（场景中无 `EventSystem` 时启用），输入源为 project-wide actions `Assets/InputSystem_Actions.inputactions` 的 `UI/Navigate`（绑定含 `W`/`S`/方向键/手柄摇杆/十字键） | 一次导航事件移动 1 项 |

两者叠加 → 一次按键移动 2 项。高亮即 `:focus` 样式（`Assets/Common/Resources/SystemMenu/SystemMenu.uss:140`），因此焦点移动次数直接表现为跳格数。

顺带记录：主菜单页按 `Enter`/`Space` 现在同样被消费两次（UI Toolkit 提交点击 + 自绘 `SubmitFocusedAction()`），存在危险项被连续执行两次的隐患；本次一并消除。

## 方案选择

### 方案 A（推荐）：把 UI 导航/提交交给 UI Toolkit，删除自绘输入

Unity 6 的 UI Toolkit 已经内置了导航与提交处理，自绘逻辑是重复实现。删掉自绘部分即可让「同一输入只有一个消费者」，同时免费获得手柄导航能力（当前自绘逻辑只认键盘 `W/S/↑/↓/Enter/Space`）。

### 方案 B（不推荐）：保留自绘，阻断 UI Toolkit 默认导航

需要让 UI Toolkit 的默认事件系统不再产生导航/提交事件（调整 project-wide actions 的 `UI` 映射，或引入 `EventSystem` + `InputSystemUIInputModule` 并改写路由），影响面更大，且会丢掉手柄/鼠标与 UI Toolkit 的原生一致性。

### 方案 A 的前置证据（本轮已在 Play Mode 实测）

| 检查项 | 结果 |
| --- | --- |
| 一次 `NavigationMoveEvent(Down)` | 焦点恰好前移 1 项（Continue → ViewFragments → ReturnWorld） |
| 一次 `NavigationMoveEvent(Up)` | 焦点恰好后退 1 项 |
| 首项再 `Up` | 回绕到末项（Continue → Quit），环形导航成立 |
| 一次 `NavigationSubmitEvent` | 焦点按钮被点击（ViewFragmentsButton → 进入碎片页；BackToMenuButton → 返回主菜单） |
| 一次 `NavigationCancelEvent` | 无默认行为（菜单状态与焦点不变），因此 `ESC` 仍由自绘逻辑独占 |

## 实施步骤

改动集中在单个脚本：`Assets/Common/Scripts/SystemMenu/SystemMenuController.cs`。

1. `Update()`（`:101`）删除以下分支：
   - 碎片页 `Enter`/`Space` 返回主菜单（改由 UI Toolkit 提交点击焦点按钮「返回系统菜单」承担，行为等价）；
   - `W`/`↑` → `FocusNextAction(-1)`，`S`/`↓` → `FocusNextAction(1)`；
   - `Enter`/`Space` → `SubmitFocusedAction()`。
   保留：`EnsureMenuSize()`、`MenuState.Busy` 早退、`ESC` 处理、`state/modalKind` 早退；`using UnityEngine.InputSystem;` 仍需保留（ESC 读 `Keyboard.current.escapeKey`）。
2. 删除 `FocusNextAction(int direction)`（`:315`）与 `SubmitFocusedAction()`（`:329`）。
3. 删除 `actionHandlers` 字段及其在 `RegisterActionButton`（`:274`）中的写入；保留 `button.clicked += action` 与 `FocusEvent` 回调。
4. 保留 `focusedActionIndex` 与 `FocusEvent` 索引同步：它现在只服务两处——`CancelModal()` 取消弹窗后把焦点还给原按钮、页面切换时的初始索引，不再参与移动。
5. 保留 `TryOpenMenu()` / `ShowMainPage()` / `ShowFragmentsPage()` / `ShowConfirmation()` / `ShowError()` 中显式 `Focus()` 的调用，保证导航始终有起点。
6. 在 `Update()` 旁补一行注释，说明「UI 导航与提交由 UI Toolkit 的 InputSystemEventSystem 消费（project-wide actions 的 `UI` 映射），此脚本不再自绘导航」，避免后来人再次加回重复逻辑。
7. 若真实按键验收发现焦点会丢失（例如点击遮罩后 `focusedElement == null` 导致导航无响应），再补兜底：菜单为 `Open` 且 `focusedElement == null` 时 `actionButtons[0].Focus()`。仅在确有需要时添加，避免与 UI Toolkit 抢焦点。

不改动：`Assets/InputSystem_Actions.inputactions`、`Assets/Common/Resources/SystemMenu/SystemMenu.uxml`、`SystemMenu.uss`、暂停/存档/关卡跳转逻辑。

## 受影响文件

| 文件 | 变更 |
| --- | --- |
| `Assets/Common/Scripts/SystemMenu/SystemMenuController.cs` | 删除自绘导航与提交，改由 UI Toolkit 消费 UI 输入 |
| `Docs/ImplementationPlans/Issue239_SystemMenu_NavigationDuplicate_FixPlan.md` | 本执行计划（与修复同一次提交） |

## 验证步骤

### A. 编辑器内结构化验证（不需要真实按键）

1. 沿用本次探针手法向焦点元素投递 `NavigationMoveEvent` / `NavigationSubmitEvent`，确认一次事件只移动 1 项、提交只点击一次焦点按钮。
2. 在「退出到当前世界」被禁用的场景（入口类场景）验证禁用项被导航跳过。
3. 打开菜单、切换页面、弹出/取消弹窗后分别确认 `focusedElement` 非空。

### B. 真实按键验收（需窗口聚焦；由用户或聚焦会话执行）

1. 关卡场景按 `ESC` 打开菜单，连按 `W`：焦点逐项经过「继续游戏 → 查看收集碎片 → 退出到当前世界 → 开始新游戏 → 退出游戏」，越过首尾时回绕；`S` 反向一致。
2. `↑`/`↓` 与 `W`/`S` 行为一致。
3. 手柄：摇杆/十字键逐项移动，无反方向；主键提交只触发一次。
4. `Enter`/`Space`：在「查看收集碎片」只切一次页；在「退出游戏」只弹一次确认框（对照修复前的重复触发）。
5. 层级返回：碎片页 `ESC` → 主菜单；主菜单 `ESC` → 关闭菜单；弹窗内 `ESC` → 仅取消弹窗；每次按键只走一层。
6. 鼠标点击、hover/focus 样式、禁用项表现不变。
7. 游戏内输入（移动、跳跃、回溯）在菜单关闭时不受影响；菜单打开时仍保持暂停。

### C. 提交前检查

1. 编辑器编译无错误（删除方法后无残留引用）。
2. 真实按键验收记录（键位、次数、观察结果）回填到 Issue #239 评论，不复制进提交正文。

## 风险与回退

| 风险 | 说明 | 处置 |
| --- | --- | --- |
| UI 输入依赖 project-wide actions | 菜单键盘导航现在依赖 `InputSystem.actions` 指向 `Assets/InputSystem_Actions.inputactions` 且 `UI` 映射保留 Navigate/Submit | 在代码注释与 Issue #239 记录该依赖；验收时确认 `InputSystem.actions` 非空 |
| 导航顺序绑定 visual tree 顺序 | 焦点环顺序由 `.uxml` 中按钮顺序决定 | 验收覆盖全部 5 个主菜单项；若将来调整 `uxml` 顺序需一并回归 |
| 焦点丢失导致导航无响应 | 极端情况下 `focusedElement` 为空 | 见实施步骤 7 的兜底（按需添加） |
| 回退成本 | 改动集中在单个脚本 | 单次 revert 即可回到自绘方案；必要时改走方案 B |

## 非目标

1. 不新增手柄 Cancel 关闭菜单的行为（现状键盘 `ESC` 与手柄 Cancel 的差异保持原样；如需统一另开 Issue）。
2. 不改菜单视觉、文案、暂停/存档/关卡跳转逻辑。
3. 不改动其他 UI 面板或 gameplay 输入路径。

## 提交与文档约定

1. 修复代码与本计划文档同一次提交，提交信息：`fix(ui): 系统菜单按 W/S 一次只移动一个菜单项 (#239)`。
2. 提交正文三段：根因（同一按键被自绘导航与 UI Toolkit 内置导航各消费一次）、取舍（UI 导航/提交统一交给 UI Toolkit，顺带消除提交重复触发）、验证（逐项移动、禁用项跳过、弹窗与 ESC 层级正常）。
3. 逐项实测数据只写在 Issue #239 评论中，提交正文写一行结论。
