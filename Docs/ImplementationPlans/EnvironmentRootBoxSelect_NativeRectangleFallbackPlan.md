# Root Box Select 原生矩形拾取回退执行计划

## 背景

`Root Box Select` 最初为 Ladder、Fence、One-way Platform、Moving Platform、Lever 和 SolidObstacle 提供根节点框选。当前实现会自行枚举受支持组件的根节点，并把命中结果直接写入 `Selection.objects`。

这使白名单同时承担了两种职责：

1. 定义哪些复合对象的子节点应归并为可编辑根节点；
2. 定义哪些对象可以参与矩形框选。

第二种职责范围过大。DeadlySurface、Cannon、Enemy 及后续新增的普通场景对象不在清单中时，会被自定义框选排除，即使 Unity 原生框选本应能选中它们。

## 目标

保留复合环境对象的根节点框选体验，同时让所有普通 Scene View 可拾取对象继续遵循 Unity 原生矩形选择行为。

白名单仅表示“根节点归并规则”，不再表示“可参与框选的对象全集”。

## 设计原则

- Ladder、可变宽 Fence、One-way Platform、Moving Platform、Lever、SolidObstacle 等复合对象：命中任意可见/可拾取子节点时，选择其可编辑根节点；
- DeadlySurface、Cannon、Enemy 和其他未登记对象：保留 Unity 原生矩形拾取返回的对象；
- 原有白名单对象即使仅有一部分动态 Sprite 或 Collider 与选框相交，也应仍能选择到根节点；
- 遵守 Unity 的隐藏、禁止拾取、当前 Scene/Prefab Stage 和选择过滤语义；
- 不修改运行时逻辑、Prefab 或场景序列化数据。

## 实施步骤

### 1. 保留根节点解析白名单

保留并继续维护 `EnvironmentRootBoxSelection.ResolveRoot` 中的受支持组件集合。该集合仅用于将命中的视觉子节点或 Collider 子节点映射为外层可编辑根对象。

未匹配该集合的对象，`ResolveRoot` 返回 `null`，调用方必须保留原始对象，而不是丢弃它。

### 2. 以 Unity 原生矩形拾取作为基础选择集

在 `FindRootsInRectangle`（必要时更名为更符合职责的名称）中，先调用 Unity 的矩形拾取 API，例如 `HandleUtility.PickRectObjects(selectionRectangle)`，取得原生命中的 `GameObject` 集合。

对每个结果执行以下映射：

```csharp
var target = ResolveRoot(pickedObject) ?? pickedObject;
```

将映射后的目标放入 `HashSet<GameObject>`。这让未登记类型仍可被框选，同时对白名单复合对象执行根节点归并与去重。

### 3. 补充复合环境对象的合并边界命中

保留现有 `FindEnvironmentRoots`、`TryGetSelectionBounds` 和边界投影逻辑，但用途改为“补充根对象”，而非唯一选择来源。

对每个受支持根对象：

1. 依旧检查场景、Prefab Stage、可见性和拾取禁用状态；
2. 将其后代 SpriteRenderer 与 Collider2D 边界合并；
3. 若合并边界与框选矩形相交，则将根对象加入同一个 `HashSet<GameObject>`。

这保证动态生成子视觉、细薄 EdgeCollider2D 或 Unity 原生拾取未完整覆盖的复合对象，仍按现有规则获得根级框选。

### 4. 统一选择集与修饰键语义

让框选方法返回去重后的目标集合，再交由现有 `ApplySelection` 处理：

- 无修饰键：替换当前选择；
- Shift：加选；
- Ctrl/Cmd：切换选择。

不改变点击选择的 `FinishSelection` 分支及 `Root Box Select` 与 Transform 手柄之间已建立的控制权优先级规则。

### 5. 更新代码注释与计划文档

更新 `EnvironmentRootBoxSelection` 的注释，明确该工具“扩展并归并原生框选结果”，而不是“只框选环境白名单”。

更新现有 `EnvironmentRootBoxSelect_TransformHandleInterceptionFixPlan.md` 的相关说明，避免它暗示只有列出的环境对象可参与框选。

## 验证计划

### 根节点归并

1. 框选 Ladder、Fence、WideFence、One-way Platform、水平/垂直 Moving Platform、Lever、SolidObstacle；
2. 确认命中结果均为可编辑根对象，而非动态生成的视觉子节点；
3. 对 Ladder 与 One-way Platform 只框选局部区域，确认仍命中根对象；
4. 同时框选带 `SolidObstacleMarker` 的 Moving Platform，确认根对象不会重复出现。

### 原生回退

1. 框选 DeadlySurface、各种 Cannon、Enemy 以及普通 Sprite/Collider 对象；
2. 确认这些未登记类型均会出现在选择集中；
3. 将上述对象与白名单复合对象混合框选，确认两类结果同时保留；
4. 验证隐藏或禁止拾取的对象仍不会因补充逻辑而被选中。

### 交互回归

1. 验证 Shift 加选、Ctrl/Cmd 切换选择；
2. 验证单击白名单对象的子视觉仍选择根节点；
3. 启用 `Root Box Select` 后，Move、Rotate、Scale 手柄仍可用；
4. 关闭工具后，Unity 原生点击和框选行为不变；
5. 在当前 World3 场景及 KC049 场景抽样验证。

## 完成标准

- 新增对象类型无需加入白名单即可参与框选；
- 白名单仅决定根节点归并，不再限制可框选对象类别；
- 既有环境复合对象保留局部框选命中根节点的能力；
- Transform 工具与其他 Scene View 控件不受回归影响；
- 无运行时、Prefab 或场景数据改动。
