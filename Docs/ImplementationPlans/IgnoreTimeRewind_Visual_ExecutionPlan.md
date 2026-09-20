# IgnoreTimeRewind Visual Execution Plan

## 背景

当前工程中，带有 `IgnoreTimeRewind` 组件的对象会被 `TimeRewindManager` 排除在时间回溯之外，但视觉上没有明显标识。

这会导致两个直接问题：

1. 玩家无法快速判断哪些对象不会受到时间回溯影响
2. `IgnoreTimeRewind` 作为玩法规则存在，但缺少配套的视觉反馈

Issue 31 的目标是为所有带有 `IgnoreTimeRewind` 的对象增加统一的淡绿色闪烁发光效果，并且该效果基于 `SpriteRenderer` 实现。

## 当前实现情况

### 1. IgnoreTimeRewind 目前只是纯标记组件

当前 `IgnoreTimeRewind` 的实现是空组件：

- `Assets/Common/Scripts/Rewind/IgnoreTimeRewind.cs`

它只表达“该对象逻辑上忽略回溯”，没有任何视觉职责。

### 2. TimeRewindManager 只负责逻辑忽略，不负责视觉表现

`TimeRewindManager` 当前通过以下规则决定对象是否忽略回溯：

1. `rewindable is Component component`
2. `component.GetComponent<IgnoreTimeRewind>() != null`

也就是说：

1. 回溯系统已经有“忽略对象”的判定机制
2. 但没有为这种特殊对象提供任何统一的视觉表现

### 3. 当前项目最稳定的接入点是 SpriteRenderer.color

从现有脚本可以看出，项目中已经普遍通过 `SpriteRenderer.color` 做轻量视觉控制，例如：

1. 角色状态颜色
2. 交互物颜色
3. 简单可视反馈

这说明本次需求优先使用 `SpriteRenderer.color` 做脉冲 tint，是最稳妥的接入方式。

## 实现目标

本次实现需要满足：

1. 所有带 `IgnoreTimeRewind` 的对象都能自动获得统一视觉标识
2. 效果基于 `SpriteRenderer` 生效，支持根节点、子节点和多个 renderer
3. 效果表现为淡绿色、循环闪烁、类似持续发出绿光
4. 不破坏原始 sprite 的可读性
5. 不改变现有时间回溯逻辑，只补充视觉反馈

## 实现方案

### 1. 将视觉逻辑拆分为独立组件

不建议把视觉脉冲逻辑直接写进 `TimeRewindManager`，也不建议让 `IgnoreTimeRewind` 自己承担过多运行时视觉控制。

建议新增独立组件，例如：

- `Assets/Common/Scripts/Rewind/IgnoreTimeRewindVisual.cs`

职责拆分如下：

1. `IgnoreTimeRewind`：逻辑标记
2. `IgnoreTimeRewindVisual`：视觉表现
3. `TimeRewindManager`：回溯系统，不承担对象发光动画职责

这样能保持结构清晰，也便于后续单独调整视觉参数。

### 2. 由 IgnoreTimeRewind 自动确保视觉组件存在

为了满足“所有带 `IgnoreTimeRewind` 的对象都会自动显示效果”，建议让 `IgnoreTimeRewind` 在以下入口自动补齐视觉组件：

1. `Reset()`
2. `OnValidate()`
3. `Awake()` 或 `OnEnable()`

处理方式：

1. 如果当前对象没有 `IgnoreTimeRewindVisual`
2. 自动在同一 GameObject 上添加一个

这样能覆盖：

1. 编辑器中手动挂组件
2. prefab 修改
3. 运行时动态添加 `IgnoreTimeRewind`

### 3. IgnoreTimeRewindVisual 缓存目标层级中的所有 SpriteRenderer

视觉组件启动时需要解析并缓存所有目标 `SpriteRenderer`，包括：

1. 根节点上的 `SpriteRenderer`
2. 子节点上的 `SpriteRenderer`
3. 多个 `SpriteRenderer`

建议使用：

```csharp
GetComponentsInChildren<SpriteRenderer>(true)
```

并为每个 renderer 缓存：

1. `SpriteRenderer` 引用
2. 原始颜色 `originalColor`

这样后续在禁用或销毁时可以恢复原始颜色，避免残留 tint。

### 4. 使用颜色插值实现淡绿色脉冲

本次效果建议优先基于 `SpriteRenderer.color` 完成，而不是直接修改材质：

1. 材质改动风险更高
2. 不同资源可能共享材质
3. 颜色插值更适合当前项目的轻量级视觉反馈

建议效果模型：

1. 以每个 renderer 的原始颜色为基础
2. 计算一个淡绿色高亮目标色
3. 使用周期函数在“原始颜色”和“高亮颜色”之间插值

例如：

1. `pulse = 0.5f + 0.5f * Mathf.Sin(...)`
2. `Color.Lerp(originalColor, highlightedColor, pulseStrength)`

### 5. 效果保持淡绿色且不过曝

视觉目标不是把对象完全染绿，而是做“轻微绿色发光”。

建议参数方向：

1. 发光色偏淡绿，例如高亮值接近 `Color(0.65, 1.0, 0.7, 1.0)`
2. 插值强度不要打满，保留原始 sprite 信息
3. 脉冲频率保持中低速，避免太刺眼

效果标准：

1. 玩家能明显看出对象“是特殊的”
2. 仍然能看清原图的轮廓与细节
3. 不会变成纯绿色实体块

### 6. 使用 Time.unscaledTime 驱动脉冲

动画时间建议使用：

```csharp
Time.unscaledTime
```

原因：

1. 不受 `Time.timeScale` 影响
2. 不受死亡冻结影响
3. 不受回溯速度影响
4. 能持续稳定表达“该对象不受时间回溯控制”

这和需求语义完全一致。

### 7. 正确处理生命周期与颜色恢复

视觉组件至少需要处理以下生命周期行为：

1. `OnEnable()`
   - 重新解析 renderer
   - 开始应用脉冲效果

2. `Update()`
   - 持续更新颜色脉冲

3. `OnDisable()`
   - 恢复所有 renderer 的原始颜色

4. `OnDestroy()`
   - 兜底恢复颜色，防止编辑器或运行时状态残留

这样可以保证：

1. 对象禁用后不残留绿色 tint
2. 对象重新启用后效果重新生效

### 8. 尽量不改 TimeRewindManager 的现有忽略规则

当前：

```csharp
component.GetComponent<IgnoreTimeRewind>() != null
```

这条规则已经满足逻辑需求。

本次实现原则上不修改 `TimeRewindManager` 的忽略判定逻辑，除非后续为了运行时自动补挂视觉组件而发现必须增加一个辅助入口。

当前更合理的范围是：

1. 新增 `IgnoreTimeRewindVisual`
2. 小改 `IgnoreTimeRewind`
3. 尽量不动 `TimeRewindManager`

## 验证计划

### 1. 根节点 SpriteRenderer 验证

验证步骤：

1. 创建或选择一个根节点直接挂 `SpriteRenderer` 的对象
2. 添加 `IgnoreTimeRewind`

预期结果：

1. 对象显示淡绿色循环闪烁效果
2. 原始图像仍可辨认

### 2. 子节点 SpriteRenderer 验证

验证步骤：

1. 创建或选择一个 `SpriteRenderer` 位于子节点的对象
2. 在根节点添加 `IgnoreTimeRewind`

预期结果：

1. 子节点上的 sprite 也能正确应用效果

### 3. 多 SpriteRenderer 验证

验证步骤：

1. 创建或选择一个包含多个 `SpriteRenderer` 的对象
2. 添加 `IgnoreTimeRewind`

预期结果：

1. 所有相关 sprite 都显示一致的淡绿色脉冲
2. 没有明显不同步或漏掉的 renderer

### 4. 启用 / 禁用验证

验证步骤：

1. 让对象显示效果
2. 禁用对象
3. 重新启用对象

预期结果：

1. 禁用时颜色恢复原样
2. 重新启用时效果重新生效

### 5. KC002_TimeRewind 场景验证

验证步骤：

1. 打开 `Assets/KnowledgeChecks/Checks/KC002_TimeRewind/Scenes/KC002_TimeRewind.unity`
2. 找到 `Enemy_IgnoreTimeRewind`
3. 观察运行时视觉效果

预期结果：

1. 该对象显示清晰的淡绿色闪烁发光效果
2. 能作为 IgnoreTimeRewind 的标准示例

### 6. 回溯兼容验证

验证步骤：

1. 运行带 `IgnoreTimeRewind` 对象的场景
2. 触发时间回溯

预期结果：

1. 忽略回溯对象仍保持原本逻辑行为
2. 视觉脉冲不受回溯破坏
3. 不影响其他正常参与回溯对象

## 预计改动范围

大概率改动：

1. `Assets/Common/Scripts/Rewind/IgnoreTimeRewind.cs`
2. `Assets/Common/Scripts/Rewind/IgnoreTimeRewindVisual.cs`（新增）

原则上不需要改动：

1. `Assets/Common/Scripts/Rewind/TimeRewindManager.cs`

除非实现过程中发现必须在回溯系统层面补充自动化挂载或统一入口，否则不扩大改动范围。
