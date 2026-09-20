# 编辑器环境对象根级框选执行计划

关联 Issue：[#145：支持 Ladder、Fence、平台和 Lever 的框选](https://github.com/yaowen2014/BraidReplica/issues/145)

## 目标

在 Unity Scene View 中，为下列环境对象提供一致的根节点框选体验：无论对象的可见部分由多少子节点生成，框选命中后均选择组件所在的根对象，而非局部视觉子节点。

- Ladder：`VariableHeightLadder` / `Ladder.prefab`
- Fence：`VariableWidthFence`、`VariableWidthWideFence` / `Fence.prefab`、`WideFence.prefab`
- Moving Platform：`SolidMovingPlatform` 的水平与垂直预制体
- One-way Platform：`VariableWidthOneWayPlatform` / `OneWayPlatform.prefab`
- Lever：`LeverSwitch2D` / `LeverSwitch.prefab`、`LeverSwitch_OneShot.prefab`

本计划不改变运行时的物理、互动、平台移动、回溯或预制体序列化结构。

## 现状与问题原因

第一阶段已为六个目标根组件添加 `[SelectionBase]`，并新增 `KC049_SelectionBaseScenePicking`。实测结果如下：

- 点击 Ladder 或 One-way Platform 的子视觉时，Unity 会正确选中根节点；
- 用原生矩形框选 Ladder 或 One-way Platform 时，仍会选中局部子视觉；即使整个对象都位于框选范围内亦然；
- Fence 的框选当前会选中根节点，但该表现不能推广为通用保证。

`SelectionBase` 的官方定义聚焦于 Scene View 的点击拾取：它指定对象被点击时应使用的选择基准，而没有承诺会把原生矩形框选的所有子对象结果提升为根节点。[Unity SelectionBaseAttribute 文档](https://docs.unity3d.com/ja/2020.2/ScriptReference/SelectionBaseAttribute.html)

KC049 的对象结构进一步说明了该差异：

| 对象 | 根节点 Collider | 可见子 Sprite 数 | 框选表现 |
| --- | --- | ---: | --- |
| Ladder | `BoxCollider2D` | 8 | 局部子节点 |
| One-way Platform | `EdgeCollider2D` | 6 | 局部子节点 |
| Fence | `BoxCollider2D` | 2 | 根节点 |

Ladder 与 One-way Platform 的视觉内容位于 `VisualRoot` 下的多个动态生成 `SpriteRenderer`。原生框选沿视觉/可拾取对象路径返回这些子对象，且该路径不稳定地应用 `SelectionBase`。Fence 的根级结果很可能受面积型 `BoxCollider2D` 与更简单视觉层级影响；它是当前实现的偶然一致，不应作为其它对象的实现依据。

## 方案结论

保留 `[SelectionBase]` 负责点击回选根节点，并增加一个范围明确、仅编辑器可用的“环境对象根级框选”功能。该功能自行根据完整环境对象的视觉和碰撞边界判定矩形命中，并直接写入根节点选择结果。

不采用全局监听 `Selection.selectionChanged` 后再替换结果的做法。该做法无法可靠地区分矩形框选、Hierarchy 手工选中和脚本选择，容易改变不相关的编辑器工作流。

## 实施步骤

### 1. 保留并验证 `SelectionBase`

保留以下组件上的 `[SelectionBase]`：

- `VariableHeightLadder`
- `VariableWidthFence`
- `VariableWidthWideFence`
- `SolidMovingPlatform`
- `VariableWidthOneWayPlatform`
- `LeverSwitch2D`

它继续处理普通点击子视觉或 Collider 时回选根节点，不承担矩形框选归一化职责。

### 2. 增加根节点解析工具

在 Editor-only 代码中新增统一的环境对象根节点解析工具。

- 输入任意候选 `GameObject`；
- 向父级查找上述六类组件；
- 找到时返回该组件所在 `GameObject` 作为根级选择目标；
- 找不到时不干预 Unity 的普通选择对象。

解析只覆盖本 Issue 明确列出的环境组件，不以对象名称、Tag 或层级命名作为判断条件。

### 3. 实现 Scene View 的根级矩形框选

新增一个 `Root Box Select` Scene View Overlay 开关。启用时，普通左键拖拽矩形由根级框选功能处理；关闭时保留 Unity 原生矩形框选，以便与其它编辑工作流兼容。

框选处理流程：

1. 在 `SceneView.duringSceneGui` 记录拖拽起点、当前矩形与鼠标释放事件；
2. 收集当前已加载场景中六类目标组件所在的根节点；
3. 为每个根节点合并其后代 `SpriteRenderer` 与 `Collider2D` 的世界边界；不将教学文字或无关 `Renderer` 纳入范围；
4. 将合并边界投影到 Scene View GUI 坐标，判断其是否与拖拽矩形相交；
5. 命中时将根节点加入选择集合，并按 Ctrl/Cmd、Shift 的加选/切换规则合并现有选择；
6. 将最终根节点集合赋给 `Selection.objects`，消费本次拖拽事件，避免 Unity 原生逻辑额外选择视觉子节点。

边界以“与矩形相交即可命中”为默认语义，与 Unity 常规框选的使用预期保持一致；整个对象完全包含在矩形内时必然命中。

### 4. 完善可见性、Prefab 与撤销边界

- 忽略隐藏、不可选或不在当前 Scene View 可见范围内的候选对象；
- 仅改变编辑器选择集，不修改场景对象，因此不产生场景 Undo 记录；
- 在 Prefab Stage 中仅枚举当前 Stage 的对象，避免选择外层场景实例；
- 不依赖 Unity 内部/反射式拾取 API，降低 Unity 版本升级风险。

### 5. 更新 KC049

更新 `KC049_SelectionBaseScenePicking`：

- 增加 `Root Box Select` 的用途、开关位置和操作步骤；
- 保留 Control、ControlRoot 与 Targets 三个分区及清晰文字布局；
- 对 Ladder、Fence、One-way Platform 添加明确的点击、完整框选与部分框选验证说明；
- 在 README 中区分两条规则：`SelectionBase` 处理点击，根级框选工具处理矩形拖拽。

### 6. 增加编辑器验证

为根节点解析和边界合并增加可重复的编辑器测试或验证菜单，至少验证：

- 六种目标组件及 Fence 变体均能解析到自身根节点；
- Ladder 与 One-way Platform 的多个生成 Sprite 会合并为单一根级边界；
- `EdgeCollider2D` 的 One-way Platform 不会因自身边界过薄而漏选；
- 关闭 Overlay 时不会拦截 Unity 原生框选。

## 验证计划

### 自动与编辑器验证

1. 编译后确认六个目标组件仍有 `SelectionBaseAttribute`；
2. 运行 KC049 验证菜单，确认教学场景、目标根节点和无特性对照对象完整；
3. 验证根节点解析、合并边界和 Overlay 启停逻辑；
4. 确认新增代码位于 Editor-only 程序集或 `Editor` 目录，不进入运行时构建。

### 手工 Scene View 验证

在 `KC049_SelectionBaseScenePicking` 中执行：

1. 关闭 `Root Box Select`，确认原生行为不变；
2. 开启开关，点击每个目标的子视觉，确认仍由 `SelectionBase` 选中根节点；
3. 分别完整框选 Ladder、Fence、WideFence、One-way Platform、水平/垂直 Moving Platform、两种 Lever，确认选择集只含各自根节点；
4. 对 Ladder 与 One-way Platform 框选任意一小段，确认仍选中完整组件根节点；
5. 调整 Ladder 高度、Fence 与平台宽度并触发视觉重建，重复框选；
6. 在 World 2 / World 3 相关场景与 `KC018_SolidMovingPlatformLever` 中抽样回归；
7. 进入 Play Mode，确认平台、Collider、Lever 交互与 rewind 行为没有回归。

## 完成标准

- 五类对象及列出的变体在开启 `Root Box Select` 后均按根节点框选；
- Ladder 和 One-way Platform 不再出现“整体落入框选范围但仅选中局部子节点”的现象；
- Fence 的正确行为来自同一根级框选逻辑，而非依赖现有的偶然拾取结果；
- 普通点击继续使用 `SelectionBase`，Overlay 关闭时 Unity 原生框选保持不变；
- KC049 清晰说明并可重复验证两种选择机制；
- 无运行时逻辑、物理行为或预制体序列化改动。
