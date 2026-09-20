# Issue #196：地图进入时相机静默定位执行计划

## 目标

解决玩家进入地图时 `MainCamera` 从编辑器初始位置平滑移动到当前区域目标位置的问题。

首次成功解析玩家目标后，`CameraRegionController` 必须在同一帧将相机直接定位到正确的受限跟随位置；这次定位不得被视为正常镜头移动，因此不能造成视差层偏移、延迟激活层激活，或触发项目中依赖相机位移的后续逻辑。首次定位完成后，玩家正常跨 `CameraRegion2D` 的平滑转场必须保持现状。

对应 GitHub Issue：[Issue #196](https://github.com/yaowen2014/BraidReplica/issues/196)。

## 当前行为与根因

`CameraRegionController.LateUpdate()` 在取得玩家与区域后，会在 `resolvedRegion != currentRegion` 时调用：

1. `HandleRegionChange(...)`；
2. `BeginPanToResolvedTarget()`；
3. `UpdatePanToTarget()`，使用 `Vector2.MoveTowards(...)` 逐帧移动相机。

首次区域解析也走上述路径，因此编辑器中预置的相机位置和实际跟随目标之间的差，被错误地当作一次游戏内镜头过渡。

`ParallaxBackgroundSystem` 在自己的首个 `LateUpdate()` 记录 `cameraStartX`，之后以相机当前位置和该基准的差作为 `cameraDeltaX` 驱动每个 `ParallaxLayer`。它已使用 `[DefaultExecutionOrder(1000)]`；但仍需保证 `CameraRegionController` 的首次定位发生在其记录基准之前。

## 影响范围

修改：

1. `Assets/Common/Scripts/Camera/CameraRegionController.cs`
2. `Assets/Common/Tests/Editor/Camera/CameraRegionControllerInitialPositioningTests.cs`（新增）

验证但不计划修改：

1. `Assets/Common/Scripts/Background/ParallaxBackgroundSystem.cs`
2. `Assets/Common/Scripts/Background/ParallaxLayer.cs`
3. `Assets/KnowledgeChecks/Checks/KC030_CameraRegionController/Scenes/KC030_CameraRegionController.unity`

除非测试证明已有执行顺序不足以保障首帧基准捕获，否则不更改视差层序列化数据、场景美术或普通跨区转场参数。

## 实现方案

### 1. 建立一次性的初始化定位状态

在 `CameraRegionController` 增加非序列化运行时布尔状态，例如 `hasCompletedInitialPositioning`。

该状态的语义是：控制器已在第一次成功取得运行时目标后，建立相机的有效初始位置。它不能写入 prefab/场景，且在组件重新启用或重新进入场景时应重新初始化。

### 2. 在首个有效更新中静默落位

在 `LateUpdate()` 完成 `TryResolveRuntimeReferences()` 与 `ResolveCurrentRegion(target.position)` 后、进入现有区域变更处理前，处理尚未初始化的分支：

1. 将 `currentRegion` 设为本帧解析出的区域，清空 `previousRegion`、平滑速度和过渡夹取状态；
2. 调用现有 `ComputeDesiredCameraPosition(target.position)` 得到与普通跟随一致的目标位置；
3. 直接写入 `transform.position = new Vector3(target.x, target.y, fixedZ)`，不调用 `BeginPanToResolvedTarget()`、`MoveTowards()` 或 `SmoothDamp()`；
4. 有有效区域时，使用 `DeriveFollowState(...)` 得到 `CenterFollow` 或 `BoundedFollow`；无有效区域时维持 `CenterFollow` 的既有降级语义；
5. 标记初始化完成，并结束本帧的控制器更新，避免同一帧再次把该位置当作常规转场处理。

这会复用现有边界、窄区域居中和非正交相机降级计算，避免复制相机目标公式。

### 3. 保持后续区域切换完全不变

当初始化状态已完成时，仍使用当前逻辑：

`resolvedRegion != currentRegion` → `HandleRegionChange(...)` → `BeginPanToResolvedTarget()` → `PanToTarget`。

因此玩家运行中首次跨入下一片区域、过渡中反向返回、以及连续跨区时，仍使用已有的平滑位移、动态目标重算和过渡夹取范围。

### 4. 固化与视差系统的时序约束

为 `CameraRegionController` 显式声明比 `ParallaxBackgroundSystem` 更早的默认执行顺序（后者当前为 `1000`）。首帧顺序应为：

```text
CameraRegionController.LateUpdate
  -> 静默定位 MainCamera
ParallaxBackgroundSystem.LateUpdate
  -> 记录已定位后的 cameraStartX
  -> 捕获各 ParallaxLayer 初始状态
```

这样 `cameraStartX` 的初值就是最终相机位置，首帧 `cameraDeltaX` 为零。当前仓库未发现通用的“相机移动事件”分发器；本次应保证已存在的视差消费方不观察到初始化位移。后续新增的相机位移消费方应遵循相同的初始化完成时序。

## 测试计划

新增编辑器测试 `CameraRegionControllerInitialPositioningTests`，用临时 `GameObject`、`Camera`、玩家目标和 `CameraRegion2D` 组成最小场景，并通过序列化字段配置私有运行时依赖。

### 自动化测试

1. **首帧直接定位**
   - 相机初始位置与玩家所在区域的目标位置明显不同。
   - 驱动首个控制器更新后，相机坐标应等于 `ComputeDesiredCameraPosition` 所代表的受限位置。
   - `CurrentState` 必须为 `CenterFollow` 或 `BoundedFollow`，不得为 `PanToTarget`。

2. **后续跨区继续平滑过渡**
   - 完成首帧初始化后，把玩家移动到相邻有效区域。
   - 驱动下一次控制器更新，断言状态变为 `PanToTarget`，并确认相机未在该帧直接跳到最终目标。

3. **窄区域与边界状态**
   - 使用宽度/高度小于视口的区域，验证首次定位到区域中心且状态正确。

4. **无区域降级**
   - 玩家不在任何有效区域时，首次更新不抛异常；控制器保留现有的无区域跟随语义。

5. **视差首帧基准**
   - 在同一最小场景中加入 `ParallaxBackgroundSystem` 与即时、延迟激活两种 `ParallaxLayer`。
   - 按实际执行顺序驱动首帧更新后，断言每层 `localPosition` 仍为初始值，延迟层不应因初始化定位被激活。

### 手工验证

1. 打开 KC030 验证场景，将玩家放在与相机编辑器初始位置不同的区域，进入 Play Mode；首帧画面必须直接正确构图，不能看到镜头横移或纵移。
2. 在包含 `ParallaxBackgroundSystem` 的正式关卡复测：首帧所有背景层保持编辑器构图，延迟激活层不提前出现或发生循环平铺重排。
3. 正常穿越至少两个 `CameraRegion2D`，确认平滑 `PanToTarget`、边界钳制与反向跨区行为未退化。

## 验收标准

1. 玩家进入含有效相机区域的地图时，首个有效更新内相机已处于正确的目标位置，且没有可见平滑移动。
2. 初始定位完成后，控制器状态直接为 `CenterFollow` 或 `BoundedFollow`，不会短暂暴露为 `PanToTarget`。
3. 视差系统以定位后的相机位置建立基准；首帧不改变任一 `ParallaxLayer` 的位置、循环拼贴或激活状态。
4. 玩家后续跨区域仍保留现有平滑镜头过渡。
5. 无目标、无有效区域、区域小于视口、非正交相机等已有降级路径不发生异常。
6. 新增自动化测试、相关既有编辑器测试和 Unity 编译检查均通过。

## 实施后的交付

1. 变更后的 `CameraRegionController` 与新增测试文件。
2. 测试/编译结果与手工验证结论。
3. 本文档随代码保留，作为 Issue #196 的实现与回归依据。
