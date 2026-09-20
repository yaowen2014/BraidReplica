# Issue #95：回溯免疫物体绿色光点视觉执行计划

## 关联事项

- GitHub Issue：[#95 增强回溯免疫物体视觉：在视觉节点内生成可配置密度的绿色光点](https://github.com/yaowen2014/BraidReplica/issues/95)
- 现有视觉组件：`Assets/Common/Scripts/Rewind/IgnoreTimeRewindVisual.cs`
- 新增教学场景：`KC043_IgnoreTimeRewindParticleVisual`

## 背景

当前带有 `IgnoreTimeRewind` 的对象，会由 `IgnoreTimeRewindVisual` 显示绿色脉冲发光，以标识其不受时间回溯影响。

本事项在保留既有闪烁/发光效果的前提下，为这些对象补充短暂存在、平滑淡出的绿色光点。光点的数量应由可配置的世界面积密度决定。同时新增一个独立 KnowledgeChecks 场景，直观展示密度、面积、生命周期以及回溯期间的效果。

## 实现范围

### 运行时视觉组件

扩展 `IgnoreTimeRewindVisual`，让该组件同时管理：

1. 既有的绿色脉冲发光材质与参数。
2. 新增的绿色光点粒子系统。
3. 视觉范围、排序、生命周期与清理。

不修改 `TimeRewindManager` 的回溯判定逻辑，也不修改现有场景中的 `IgnoreTimeRewind` 配置。

### KnowledgeChecks 教学场景

新增 `KC043_IgnoreTimeRewindParticleVisual`，作为不依赖玩家、碰撞或关卡流程的视觉实验台。场景通过并列样本解释：

1. 该效果只属于回溯免疫对象。
2. 密度为 `0` 时原有发光仍保留。
3. 密度如何影响光点数量。
4. 同一密度下，世界面积如何影响目标光点数。
5. 时间回溯期间光点仍持续生成与淡出。

## 实施方案

### 1. 添加 Inspector 配置

在 `IgnoreTimeRewindVisual` 中新增序列化参数：

| 参数 | 含义 | 建议默认值 |
| --- | --- | --- |
| 光点密度 | 每世界单位²同时存在的目标光点数 | `2.5` |
| 光点尺寸范围 | 单个绿色光点的随机尺寸范围 | 小尺寸随机范围 |
| 光点寿命 | 从生成至完全淡出的时间 | 短暂寿命 |
| 光点颜色 | 光点的绿色及初始透明度 | 与现有绿色发光协调 |
| 排序偏移 | 相对于视觉节点 SpriteRenderer 的排序偏移 | 正向小偏移 |

密度为 `0` 时，粒子系统不得生成光点，但原有闪烁和发光效果必须继续工作。

### 2. 使用内部 ParticleSystem 实现光点

在视觉组件所属对象下自动维护一个内部子节点粒子系统。

1. 采用 `ParticleSystem`，避免运行时反复 `Instantiate`/`Destroy` 光点。
2. 光点生成后保持静止，不施加速度与噪声。
3. 使用颜色随生命周期曲线：初始可见，末段 alpha 平滑衰减至 `0`。
4. 使用随机起始尺寸，使光点分布更自然。
5. 设置 `useUnscaledTime`，保证时间回溯或死亡冻结期间，光点仍能生成与淡出。
6. 使用共享粒子材质；优先复用项目中与 URP 兼容的无光照粒子材质。仅在现有资源无法满足时新增专用共享材质资源。

### 3. 基于世界面积计算数量与发射速率

视觉范围来自该组件已缓存的 `SpriteRenderer` 集合：

1. 取所有有效 `SpriteRenderer.bounds` 的世界空间合并包围盒。
2. `worldArea = bounds.size.x × bounds.size.y`。
3. `targetParticleCount = worldArea × particleDensity`。
4. 根据粒子寿命换算 `rateOverTime`，使稳定状态下的同时存在数量接近目标值。
5. `maxParticles` 以目标数量为基础预留合理余量，避免截断。
6. 无有效 renderer、面积为零或密度为零时，停止发射并清空粒子。

这使得对象的可见区域或缩放增大时，光点数量会按面积成比例增加。

### 4. 生成区域与渲染排序

1. 将粒子 Shape 配置为覆盖合并后的可视世界边界。
2. 在边界内随机产生光点，不参考碰撞体或其他逻辑节点。
3. 从受控 SpriteRenderer 中解析 Sorting Layer 与最高 Sorting Order，为粒子设置匹配层级和小幅正向排序偏移。
4. 在视觉范围、缩放或 renderer 集合变动时重新同步粒子系统的区域与排序。

### 5. 生命周期与清理

1. `Awake` / `OnEnable`：缓存 renderer、创建或获取粒子系统、同步配置并开始播放。
2. `Update`：继续执行既有脉冲逻辑，并同步必要的粒子系统状态。
3. `IgnoreTimeRewind` 被移除：恢复原视觉状态、停止发射并清空光点，然后禁用视觉组件。
4. `OnDisable` / `OnDestroy`：恢复原材质状态；停止并清空光点，确保没有视觉残留。

## KC043：回溯免疫粒子视觉教学场景

### 文件与重建入口

新增以下文件：

| 文件 | 用途 |
| --- | --- |
| `Assets/KnowledgeChecks/Checks/KC043_IgnoreTimeRewindParticleVisual/Scenes/KC043_IgnoreTimeRewindParticleVisual.unity` | 可直接运行和观察的教学场景。 |
| `Assets/KnowledgeChecks/Checks/KC043_IgnoreTimeRewindParticleVisual/Editor/KC043IgnoreTimeRewindParticleVisualBuilder.cs` | 幂等地重建场景，并写入 Build Settings。 |
| `Assets/KnowledgeChecks/Checks/KC043_IgnoreTimeRewindParticleVisual/README.md` | 场景目的、样本含义、操作方式与预期结果。 |

Builder 菜单入口：

`Tools/KC043/Build Or Rebuild IgnoreTimeRewind Particle Visual Scene`

### 场景布局

场景以同样式的可视化方块/面板和文字标签，横向并列以下样本：

| 样本 | 配置 | 教学目的 |
| --- | --- | --- |
| 普通对象 | 不添加 `IgnoreTimeRewind` | 对照组：不显示回溯免疫的绿色发光或光点。 |
| 免疫对象，密度 0 | 添加 `IgnoreTimeRewind`，密度为 `0` | 证明关闭光点不会影响既有绿色闪烁。 |
| 默认密度对象 | 添加 `IgnoreTimeRewind`，密度为默认值 | 展示推荐默认值下的正常效果。 |
| 高密度对象 | 添加 `IgnoreTimeRewind`，密度高于默认值 | 直观展示“个/世界单位²”增加后的差异。 |
| 双倍面积对象 | 添加 `IgnoreTimeRewind`，密度等于默认值，面积约为默认样本的两倍 | 验证面积翻倍后目标同时存在光点数也近似翻倍。 |

每个样本都应通过 `TextMesh` 或等价方式标注：

1. 宽度、高度与计算面积。
2. 当前密度。
3. 预期同时存在的光点数量。

标签内容应由 Builder 使用与运行时相同的面积和密度公式生成，避免教学文案与真实实现不一致。

### 回溯演示

1. 场景放置 `TimeRewindManager`，并在画面中显示“按住 Shift 进入时间回溯”的操作提示。
2. 不放置玩家、碰撞或关卡目标，确保观察焦点仅在视觉效果。
3. 按住 `Shift` 时，所有免疫样本的光点仍应持续生成、停留并淡出。
4. 普通对象和密度为 `0` 的样本用于帮助区分“免疫视觉”“光点开关”与“时间回溯状态”。

## 验证计划

### 运行时功能验证

1. 在已有 World3 回溯免疫对象上确认绿色闪烁/发光与绿色光点同时存在。
2. 确认光点只在 SpriteRenderer 合并后的可视世界范围内出现，并会在短暂停留后平滑淡出。
3. 将密度设为不同值，确认光点数量随参数变化。
4. 改变对象缩放或选择不同尺寸对象，确认目标同时存在数量近似按世界面积成比例变化。
5. 将密度设为 `0`，确认没有光点且原有脉冲发光不受影响。

### 生命周期验证

1. 禁用并重新启用对象，确认粒子不残留且效果恢复。
2. 在运行时移除 `IgnoreTimeRewind`，确认材质和粒子均被清理。
3. 销毁对象，确认无遗留的粒子 GameObject 或材质状态。

### KC043 教学验证

1. 从菜单重建 KC043 两次，确认第二次不会产生重复对象或重复 Build Settings 条目。
2. 运行场景，确认所有案例、标签和操作提示清晰可见。
3. 比较默认密度与高密度样本，确认高密度样本明显拥有更多光点。
4. 比较默认密度与双倍面积样本，确认双倍面积样本的目标光点数近似翻倍。
5. 按住 `Shift`，确认免疫样本的光点使用非暂停时间持续生成和淡出。

### 时间与性能验证

1. 在回溯与死亡冻结期间确认粒子仍正常生成、停留和淡出。
2. 对多个回溯免疫对象同时启用效果，检查 Console 无异常。
3. 在 Profiler 中检查粒子稳定运行期间没有由反复创建/销毁导致的明显 GC 峰值。

## 预期文件变更

| 文件 | 变更 |
| --- | --- |
| `Assets/Common/Scripts/Rewind/IgnoreTimeRewindVisual.cs` | 新增可配置光点粒子效果及其生命周期管理。 |
| `Assets/Common/Materials/Sprites/...`（仅在需要时） | 新增或复用适配 URP 的共享粒子材质。 |
| `Assets/KnowledgeChecks/Checks/KC043_IgnoreTimeRewindParticleVisual/Editor/KC043IgnoreTimeRewindParticleVisualBuilder.cs` | 新增教学场景的幂等构建工具。 |
| `Assets/KnowledgeChecks/Checks/KC043_IgnoreTimeRewindParticleVisual/Scenes/KC043_IgnoreTimeRewindParticleVisual.unity` | 新增粒子视觉教学场景。 |
| `Assets/KnowledgeChecks/Checks/KC043_IgnoreTimeRewindParticleVisual/README.md` | 新增教学场景说明。 |
| `ProjectSettings/EditorBuildSettings.asset` | Builder 执行后登记 KC043 场景。 |
