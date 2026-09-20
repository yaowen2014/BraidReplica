# CloudPlatform 完整云图裁切生成 PRD

## 背景

当前 [`Assets/Common/Prefabs/Environment/CloudPlatform.prefab`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Environment/CloudPlatform.prefab) 的图片节点 `Visual` 使用了非 1:1 缩放，当前为 `localScale = 2.8 x 1.44 x 1`。

同时 [`Assets/Common/Scripts/Environment/CloudPlatform.cs`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Environment/CloudPlatform.cs) 在运行时将 `SpriteRenderer` 设置为 `Tiled`，并通过修改 `size` 控制平台生成时的可见长度。

在纯色块阶段这个问题不明显，但替换为完整的 [`Assets/Images/Environment/Cloud.png`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Images/Environment/Cloud.png) 后，云平台在完整生成后出现了明显拉伸，和原图显示效果不一致。

## 问题定义

当前实现存在两个核心问题：

1. 云平台完整生成后，显示结果不是原始云图，而是被缩放或拉伸后的结果。
2. 云平台从 0 到完整出现的过程，使用的是拉伸展开，而不是裁切展开。

这与当前美术资源的使用预期不一致。

## 目标

1. `Cloud.png` 在完整显示时，必须是原图显示效果。
2. 图片节点必须保持 `localScale = 1 x 1 x 1`。
3. 图片必须按资源导入设置 `PPU = 100` 原样显示，不允许整体拉伸。
4. 云平台从 0 到完整生成的过程，只允许通过裁切增加可见区域，不允许通过拉伸图片模拟生成。
5. 云平台完整生成后，最终视觉结果必须等于完整云图，无裁切、无缩放、无拉伸。
6. 平台碰撞范围仍需与当前可见区域一致，并随生成进度同步增长。

## 非目标

1. 不修改 `Cloud.png` 资源本身。
2. 不修改云平台的移动、时间回溯、遇到实体障碍后销毁等行为。
3. 不引入多段云图拼接，本次只处理单张完整云图的显示和生成方式。
4. 不为了迁就现有拉伸逻辑而改变完整云图的最终视觉比例。

## 现状分析

当前实现的主要问题来源于两点：

1. prefab 中 `Visual` 节点存在非 1 的缩放，导致完整云图显示时不是原始比例。
2. 运行时使用 `SpriteDrawMode.Tiled + size` 控制可见长度，这种方式本质上是基于尺寸变化的显示逻辑，不满足“完整态必须等于原图”的要求。

## 需求方案

`CloudPlatform` 的显示方案需要调整为“原图基准显示 + 动态裁切可见区域”。

### 方案要求

1. `Visual` 节点恢复为 `localScale = 1 x 1 x 1`。
2. `SpriteRenderer` 使用普通 `Simple` 模式，不再使用 `Tiled`。
3. 完整显示时直接使用完整云图 sprite，不做尺寸拉伸。
4. 生成过程中通过裁切可见宽度控制显示进度，而不是通过修改 `size` 拉伸图片。
5. 裁切方向必须与当前生成方向一致：
   1. 向右生成时，从左到右逐步显示。
   2. 向左生成时，从右到左逐步显示。
6. `EdgeCollider2D` 需要始终对齐当前可见区域顶边，长度随裁切进度同步变化。
7. 当生成进度达到 100% 时：
   1. 显示完整 `Cloud.png`
   2. `Visual` 位置与完整云图基准位置一致
   3. 碰撞长度与完整云图实际宽度一致

## 实现建议

推荐优先采用“运行时生成裁切 sprite”的方式实现：

1. 完整态最容易保证与原始云图完全一致。
2. 生成态可直接表现为裁切，而不是拉伸。
3. 不依赖额外的 mask 层级或特殊材质逻辑。

如果后续选择 `SpriteMask` 或其他遮罩方案，也必须满足相同验收口径：

1. 完整态必须与原图一致。
2. 生成态必须是裁切而不是缩放。
3. `Visual` 节点不能依赖非 1 的 scale 去匹配尺寸。

## 验收标准

1. [`CloudPlatform.prefab`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Environment/CloudPlatform.prefab) 的 `Visual.localScale = 1 x 1 x 1`。
2. [`Cloud.png.meta`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Images/Environment/Cloud.png.meta) 维持 `PPU = 100`，完整显示时世界尺寸与原图一致。
3. 云平台从 0 到完整出现的过程中，图片内容没有横向或纵向拉伸。
4. 云平台完整显示后，画面与原始 `Cloud.png` 完全一致。
5. 向左和向右两种生成方向下，裁切方向都正确。
6. `EdgeCollider2D` 与当前可见云平台长度一致，不超前、不滞后。
7. 时间回溯后，云平台生成进度、裁切显示和碰撞长度都能正确恢复。

## 涉及文件

1. [`Assets/Common/Scripts/Environment/CloudPlatform.cs`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Environment/CloudPlatform.cs)
2. [`Assets/Common/Prefabs/Environment/CloudPlatform.prefab`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Environment/CloudPlatform.prefab)
3. [`Assets/Images/Environment/Cloud.png.meta`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Images/Environment/Cloud.png.meta)
