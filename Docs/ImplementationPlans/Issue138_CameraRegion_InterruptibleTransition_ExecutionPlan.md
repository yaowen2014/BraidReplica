# Issue #138：CameraRegion 连续跨区镜头过渡不中断瞬移 — 执行计划

## 对应 Issue

- [#138 CameraRegionController：连续跨区域时镜头过渡发生瞬移](https://github.com/yaowen2014/BraidReplica/issues/138)

## 背景与目标

玩家从区域 A 进入区域 B 后，`CameraRegionController` 会启动 `PanToTarget`。
若镜头尚在 A → B 的途中，玩家又进入区域 C，新的 B → C 过渡不能让镜头跳到一个新的位置。

本次目标是使区域镜头过渡可中断且连续：每次触发新区域时，都以镜头的**当前实际位置**为起点，按既有 `panTransitionSpeed` 重新向新区域对应的目标位置移动。

## 已确认的根因

区域变化由 `HandleRegionChange()` 处理。该方法会将原 `currentRegion` 记为
`previousRegion`，并调用 `BeginPanToResolvedTarget()` 重启 `PanToTarget`。

`BeginPanToResolvedTarget()` 调用 `ComputePanTransitionClampRange()`。当前方法只合并：

1. `previousRegion`（连续跨区时为 B）的相机中心可移动范围；
2. `currentRegion`（连续跨区时为 C）的相机中心可移动范围。

随后 `UpdatePanToTarget()` 先以 `Vector2.MoveTowards` 计算下一帧位置，再把结果夹入该范围。
当镜头仍位于 A → B 的半途时，它可能在 B/C 合并范围之外；第一次执行 B → C 的更新便会被强制夹入 B/C 范围，从而造成瞬移。

## 实施范围

### 修改文件

- `Assets/Common/Scripts/Camera/CameraRegionController.cs`

### 不修改的内容

- `CameraRegion2D` 的区域边界、激活偏移和 `TransitionDuration` 语义；
- `panTransitionSpeed`、`recenterCompleteThreshold` 的数值与调参方式；
- 正常完成的单次区域过渡和普通跟随逻辑；
- 已有关卡中的 CameraRegion 配置（除非验证场景需要新增专用测试区域）。

## 实现方案

### 1. 将镜头当前位置并入新过渡的裁剪范围

调整 `ComputePanTransitionClampRange()`：在已有 `previousRegion` 与 `currentRegion`
相机中心范围的基础上，读取当前 `transform.position` 的 XY，并将其同时合并到
`transitionClampMin` 与 `transitionClampMax`。

等价规则如下：

```text
regionMin = Min(previousRegionCameraMin, currentRegionCameraMin)
regionMax = Max(previousRegionCameraMax, currentRegionCameraMax)
cameraNow = 当前镜头 XY

transitionClampMin = Min(regionMin, cameraNow)
transitionClampMax = Max(regionMax, cameraNow)
```

该范围仍保留原有的跨相邻区域边界保护，但保证中断瞬间的镜头坐标本身是合法值。下一帧
`MoveTowards` 从这个坐标向 C 的最新目标前进，因此不会被裁剪为跳位。

### 2. 保持既有中断和重新定向行为

不新增动画队列，也不等待 A → B 完成。继续使用现有流程：

1. 发现区域已从 B 变为 C；
2. `HandleRegionChange()` 清空 `smoothDampVelocity`；
3. `BeginPanToResolvedTarget()` 重新计算目标位置和过渡裁剪范围；
4. `UpdatePanToTarget()` 从当前镜头位置，依 `panTransitionSpeed * Time.deltaTime`
   向 C 的目标移动。

这满足“终止上一段剩余过程、立即转向新目标”的期望，同时不改变当前目标每帧随玩家位置更新的规则。

### 3. 代码可读性与边界处理

- 将“当前镜头位置需要被包含在过渡范围内”的原因以简短注释写在范围计算处；
- 未同时存在前后区域时，继续保持当前 `hasTransitionClamp = false` 的行为；
- 不通过修改 `transform.position` 修正中断状态，避免引入新的瞬移路径。

## 验证计划

### 回归场景

使用 `Assets/KnowledgeChecks/Checks/KC030_CameraRegionController/Scenes/KC030_CameraRegionController.unity`
或等价的临时三连区测试布局，准备水平连续的 A、B、C 三个 CameraRegion2D。将
`panTransitionSpeed` 调低到便于观察的值，确保可以在 A → B 未结束时进入 C。

### 验收项

- [ ] 触发 A → B 后，在过渡完成前触发 B → C；B → C 触发帧的镜头位置与上一帧连续，不出现跳变。
- [ ] B → C 会立即放弃 A → B 的旧目标，并以 `panTransitionSpeed` 朝 C 的最新目标移动。
- [ ] 玩家在过渡期间继续移动时，镜头仍使用现有的逐帧目标更新逻辑。
- [ ] A → B 已完成后再进入 C，行为与修复前的正常区域切换一致。
- [ ] 从区域进入无区域、以及从无区域进入区域时，不因本次修改出现新的跳位或边界越界。
- [ ] 镜头接近目标后的 `SmoothDamp` 收敛和正常的 `BoundedFollow` / `CenterFollow` 状态切换不回归。
- [ ] Unity Console 无新增编译错误或运行时异常。

## 完成标准

在连续 A → B → C 的复现路径中，镜头轨迹全程连续；新的区域过渡从中断时的当前镜头坐标开始，且现有单次转场、边界限制与跟随行为保持不变。

## 风险与回退

本改动只扩展过渡期间的临时裁剪范围，不改变最终目标位置或区域边界。若验证发现该范围扩展会穿过不允许显示的区域，可回退此单点修改，并改为为过渡记录显式的起点范围；两种方案的验收标准相同。
