# Issue #235：固定 16:9 画框（letterbox）修复非 16:9 屏幕横向裁切 执行计划

对应 Issue：https://github.com/yaowen2014/BraidReplica/issues/235

## 1. 目标

1. 任意宽高比下，可见世界范围恒为 **16.64 × 9.36**（16:9 整屏），不再横向裁切内容。
2. 16:9 屏幕上的表现与画质完全不变：不加黑边、`Camera.rect` 仍是全屏。
3. 不改关卡：相机 `orthographicSize`、相机的左右边界、关卡美术、背景尺寸、prefab 与场景序列化数据一律不动。
4. 只解决「构图/可见范围」问题，不引入像素完美渲染、不改 URP 渲染管线设置。

## 2. 根因回顾与方案原理

根因（详见 Issue #235）：`orthographicSize = 4.68` 固定的是**可见高度**（9.36 世界单位），可见宽度 = `9.36 × camera.aspect`；而 `World2-Entry` / `World3-Entry` 的入口画面正好是 16.64 × 9.36 的 16:9 整屏图，因此只有宽高比 ≥ 16:9 时才不裁切。MacBook 内屏 ≈ 1.54:1，必然横向裁掉约 13.5%。

方案 A 的做法是**把相机视口限制在一个恒定的 16:9 区域内**，这样 `camera.aspect` 在任何屏幕上都是 1.7778，可见世界范围恒定：

```
target = 16f / 9f;                                // 设计宽高比
window = (float)Screen.width / Screen.height;     // 实际窗口宽高比
if (window > target) { w = target / window; h = 1f; }   // 屏幕过宽 → 左右黑边
else                 { w = 1f; h = window / target; }   // 屏幕过窄 → 上下黑边
rect = new Rect((1f - w) * 0.5f, (1f - h) * 0.5f, w, h);
camera.rect = rect;
```

结果（所有比例都归一到同一可见范围）：

| 屏幕宽高比 | `Camera.rect` | 相机 aspect | 可见世界范围 | 黑边位置 |
| --- | --- | --- | --- | --- |
| 16:9 (1.7778) | (0, 0, 1, 1) | 1.777778 | 16.64 × 9.36 | 无 |
| MacBook ≈1.5385 | (0, 0.0673, 1, 0.8654) | 1.777778 | 16.64 × 9.36 | 上下各 ≈6.7% 屏高 |
| 16:10 (1.6) | (0, 0.05, 1, 0.9) | 1.777778 | 16.64 × 9.36 | 上下各 5% |
| 3:2 (1.5) | (0, 0.0781, 1, 0.8438) | 1.777778 | 16.64 × 9.36 | 上下各 7.8% |
| 4:3 (1.3333) | (0, 0.125, 1, 0.75) | 1.777778 | 16.64 × 9.36 | 上下各 12.5% |
| 21:9 (2.3333) | (0.1190, 0, 0.7619, 1) | 1.777778 | 16.64 × 9.36 | 左右各 11.9% |

关键性质：**所有横向构图相关逻辑都是从 `camera.aspect` 推导的**，因此改一处即全局一致，不需要逐关卡的数值调整：

- `CameraFollowPlayer2D.GetHalfViewWidth()` = `orthographicSize × aspect` → 恒为 8.32，`minCenterX > maxCenterX`，`World2-Entry` / `World3-Entry` 相机稳定在 x = 0，不再横移；
- `Main` 需要宽高比 ≥ 1.57（边界 −10 ~ 5.7、`size = 5`）→ 画框后满足；
- `ParallaxLayer`、`EnemyPatrol`、`PlayerDeathWorldFreezeController` 的视口判断同样自动跟随。

## 3. 改动范围

| 文件 | 动作 | 说明 |
| --- | --- | --- |
| `Assets/Common/Scripts/Camera/CameraLetterboxService.cs` | 新增 | 唯一的运行时适配逻辑（全局单例） |
| `Assets/Common/Scripts/Camera/CameraLetterboxSettings.cs` | 新增 | Resources 设置资产类型（开关 / 设计比例 / 黑边颜色） |
| `Assets/Common/Resources/Display/CameraLetterboxSettings.asset` | 新增 | 设置资产本体，不打开代码即可调整或关掉画框 |
| `Assets/Common/Scripts/Camera/CameraLetterboxService.cs.meta` | 新增 | Unity 生成 |
| `Docs/ImplementationPlans/Issue235_DesignAspectLetterbox_ExecutionPlan.md` | 新增 | 本文档 |
| `Docs/README.md` | 不改 | 未新建目录，无需登记 |

不改动：所有 `.unity` 场景、所有 `.prefab`、`ProjectSettings/`、URP 资产、关卡边界与相机参数。

## 4. 实施步骤

### 阶段 A：新增 `CameraLetterboxService`

沿用仓库既有的全局服务写法（与 `InteractHintService`、`SystemMenuController` 一致）：

```
[DefaultExecutionOrder(-900)]
[DisallowMultipleComponent]
public sealed class CameraLetterboxService : MonoBehaviour
{
    [SerializeField] private float designAspect = 16f / 9f;
    [SerializeField] private bool letterboxEnabled = true;
    [SerializeField] private Color barColor = Color.black;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void CreateGlobalInstance() { ... DontDestroyOnLoad ... }
}
```

A1. **生命周期**

   1. `BeforeSceneLoad` 创建单例并 `DontDestroyOnLoad`，与 `InteractHintService` 同款；
   2. `LateUpdate` 应用画框；执行顺序 −900，早于 `CameraFollowPlayer2D`（默认 0）读取 `camera.aspect`，避免出现一帧旧 aspect；
   3. 场景切换时重新扫描相机，不依赖任何场景内引用。

A1b. **可配置项**

   1. 参数放在 `Resources/Display/CameraLetterboxSettings.asset`（沿用 `LevelTransitionSettings` 的 `LoadDefault()` 写法），字段为 `letterboxEnabled` / `designAspect` / `barColor`；
   2. 服务是运行时创建的，序列化字段不会被 Inspector 覆盖，所以把设置放在 Resources 资产里，改开关与颜色不需要动代码、也不需要重新编译；
   3. 资产缺失时回退到内置默认值（开 16:9、纯黑）。

A2. **计算逻辑**

   1. 按第 2 节公式计算 rect；
   2. `Screen.width/height` 为 0 或 `designAspect ≤ 0` 时跳过，避免除零；
   3. 容差：`|window − target| < 0.001` 时直接使用全屏 rect，避免 16:9 屏幕因取整出现 1px 黑边；
   4. 缓存 `Screen.width/height`，只有变化时才重算并写回（分辨率不变时不产生任何每帧开销）。

A3. **相机管理**

   1. 每帧比对 `Camera.allCameras`，把新出现的启用相机（`targetTexture == null`）纳入管理，并记录其**原始 rect**；
   2. 场景卸载后相机被销毁，自动从管理列表移除；离开游戏场景时把原 rect 还原；
   3. 若某个相机初始 rect 不是 `(0,0,1,1)`，记一条 warning 后仍按画框处理（当前工程不存在这种相机，作为未来保护）。

A4. **适配范围**

   1. 只在 `SceneFlowCatalog` 已注册的场景生效（`Main`、`World2-Entry`、`World3-Entry` 与 11 个关卡，共 14 个）；
   2. `Assets/KnowledgeChecks/` 下的验证场景与其它场景保持现状（不画框），避免影响知识点截图与调试面板布局；
   3. 判定方式：`SceneFlowCatalog.LoadDefault().TryGetMapForScenePath(activeScene.path, out _)`，场景加载时判定一次。

A5. **画框外清屏**

   1. `Camera.rect` 之外的区域不会被该相机清屏，会残留上一帧内容，因此需要一个全屏清屏相机：`cullingMask = 0`、`clearFlags = SolidColor`、`backgroundColor = barColor`、depth 取最低（−100）、rect 取 `(0,0,1,1)`，随服务一起 `DontDestroyOnLoad`；
   2. 实施时先按 URP 实际清屏行为验证一次；若 URP 的 base camera 会清整张 render target，则改用回退方案（改游戏相机自身背景色，或把清屏相机设置为 `renderType = Overlay`），以截图为准。

A6. **诊断读数**

   1. 验证期间服务临时暴露过 4 个只读属性：`TargetAspect`、`CurrentRect`、`IsLetterboxed`、`ManagedCameraCount`，阶段 B 的读数全部来自它们；
   2. 按确认项 4「这些读数验证后删除」，阶段 B 结束后已全部移除，生产代码只保留适配逻辑与 `SetLetterboxEnabled` 回退入口。

### 阶段 B：编辑器验证（数值 + 截图）

B1. 进入 `World2-Entry` Play，分别在 Game 视图 16:9 / 16:10 / 3:2 / 4:3 四种比例下读：

   - `Camera.main.aspect` 恒为 1.777778；
   - `Camera.main.rect` 与第 2 节表格一致；
   - 主相机 `transform.position.x` 在入口场景恒为 0；
   - 可见宽度 = `2 × 4.68 × aspect` 恒为 16.64。

B2. 四种比例各截一张图，与 16:9 基线对照：入口画面内容完全一致，画框外为纯黑、无上一帧残留。

B3. 关掉 `letterboxEnabled` 复测一次 4:3，确认能真实退回修复前表现（证明画框是生效原因，而不是别的改动）。

### 阶段 B 实测数据（2026-09-24，`World2-Entry` Play，Editor Game 视图切换比例）

| Game 视图比例 | 实际像素 | `Camera.rect` | 相机 aspect | 可见半宽 | 相机 X |
| --- | --- | --- | --- | --- | --- |
| 16:9（基线） | 1812×1019 | (0, 0, 1, 1) | 1.778214 | 8.322 | 0.000 |
| 16:10 | 1810×1132 | (0, 0.0503, 1, 0.8994) | 1.778563 | 8.324 | 0.000 |
| 4:3 | 1509×1132 | (0, 0.1251, 1, 0.7498) | 1.778563 | 8.324 | 0.000 |
| 21:9 | 1812×777 | (0.1188, 0, 0.7623, 1) | 1.777778 | 8.320 | 0.000 |
| 4:3，画框关闭（对照） | 1509×1132 | (0, 0, 1, 1) | 1.333628 | **6.241** | **−1.759** |

1. 四种比例下相机 aspect 都收敛到 16:9（偏差 ≤0.05%，来自像素取整），可见半宽 8.32 > 关卡半宽 8，相机 X 恒为 0 → 入口整屏可见；16:9 那一行 aspect 是 1.778214 而非 1.777778，命中容差分支后保持全屏，没有出现 1px 黑边。
2. 画框关闭后 aspect 掉到 1.3336、可见半宽 6.241（左右各丢 1.76 世界单位）、相机开始横移 −1.759 —— 与 Mac 上「水平方向放不下」的现象一致，说明画框确实是成因。
3. 截图比对（按各自画框区域裁切后统一缩放到 640×360 算 PSNR）：16:9 ↔ 16:10 = 30.2 dB，16:9 ↔ 4:3 = 30.9 dB，16:9 ↔ 21:9 = 34.8 dB；**对照**把 16:9 画面直接按 4:3 裁切 = 16.6 dB，说明该指标能分辨「构图不同」；同一会话内 4:3 画框开/关 = 7.8 dB，画框开 vs 关帧后恢复 = 34.0 dB。
4. 黑边取样：4:3 截图顶部 100 行 `YMIN = YAVG = YMAX = 16`（限幅黑），无上一帧残留。
5. 截图留在 `.codex_tmp/letterbox_*.png`（临时产物，任务收尾删除）。

### 阶段 C：Mac 打包验证

C1. 用现有 macOS 构建流程重新打包（`Builds/` 已在 `.gitignore`）；

C2. 在 MacBook 上运行，确认 `World2-Entry` / `World3-Entry` 完整可见，仅上下黑边；

C3. 附构建包截图与 Editor 截图对照到 Issue #235。

### 阶段 D：收尾

D1. 把验证数据补成 Issue #235 的评论；

D2. 修复代码 + 本文档 + 新增 `.meta` 放在**同一次提交**里（提交信息 `fix(display): 固定 16:9 画框，修复非 16:9 屏幕横向裁切 (#235)`），不 push；

D3. 若阶段 B/C 的探针读数确认不保留，则删除读数接口，保持生产代码只有适配逻辑。

## 5. 待确认项（确认后才执行）

1. **适配范围**：只对 `SceneFlowCatalog` 注册的 14 个游戏场景生效、KC 验证场景维持现状（建议），还是全局所有场景无条件生效？
2. **黑边颜色**：固定纯黑（建议），还是跟随场景背景色？
3. **UI 归属**：系统菜单（UI Toolkit 全屏面板）与 IMGUI 调试面板保持全屏、不进画框（建议）；交互提示是世界空间对象，会自动落在画框内。
4. **诊断读数的去留**：阶段 A6 那 4 个只读属性是验证后删除（建议，符合「探针不长期留在生产代码」），还是保留作为后续回归读数？
5. **设计比例**：固定 16:9，不额外支持「更宽屏幕不裁切」等例外（建议）。

确认项：
1. 对 `SceneFlowCatalog` 注册的 14 个游戏场景生效（包括 Main 和两个 WorldEntry）、KC 验证场景维持现状（建议）
2. 固定纯黑
3. 系统菜单（UI Toolkit 全屏面板）与 IMGUI 调试面板保持全屏、不进画框
4. 阶段 A6 那 4 个只读属性是验证后删除
5. 固定 16:9

## 6. 风险与回退

| 风险 | 影响 | 处置 |
| --- | --- | --- |
| URP 清屏行为与预期不同，黑边出现上一帧残留 | 观感问题 | 阶段 A5 的两条回退方案，以截图判定 |
| 非 16:9 屏幕上画面整体变小（4:3 时上下各 12.5%） | 观感取舍，letterbox 的固有代价 | 用户已知悉；若不可接受则改走方案 B |
| 未来新增场景未注册进 `SceneFlowCatalog` | 该场景不做画框 | 该场景本来也无法被 SceneFlow 进入，注册是既有前置条件 |
| 一帧内相机先后顺序导致 aspect 抖动 | 相机横移 1px | 执行顺序 −900，先于相机跟随 |

一键回退：把 `Assets/Common/Resources/Display/CameraLetterboxSettings.asset` 的 `letterboxEnabled` 取消勾选（或运行时调用 `CameraLetterboxService.SetLetterboxEnabled(false)`），所有受管相机立即恢复原 rect，行为回到修复前；彻底移除则删掉服务脚本。

## 7. 验收清单

1. 16:9 / MacBook≈1.54 / 16:10 / 3:2 / 4:3 / 21:9 六种比例下，可见世界范围恒为 16.64 × 9.36；
2. `World2-Entry`、`World3-Entry` 在所有比例下完整可见，无横向裁切；
3. `Main` 场景在 ≈1.54 比例下不再出现横向跟随位移；
4. 画框外为纯黑，无残留画面；
5. 16:9 屏幕上 rect 为全屏，与修复前逐像素一致（无黑边、无缩放）；
6. 回归：进门、时间回溯、交互提示（含死亡冻结提示）、系统菜单、BGM/音效在修复后行为不变；
7. KC 验证场景不受影响（不画框）；
8. Unity Editor 无编译错误，收尾时退出 Play、恢复原场景、清理 `.codex_tmp/`。
