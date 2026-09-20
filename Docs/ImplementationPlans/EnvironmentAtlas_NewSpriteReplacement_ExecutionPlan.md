# Environment Atlas New Sprite Replacement Execution Plan

## 对应需求

将 `Assets/Images/Environment` 下以下三组环境图集替换为对应的 `*_New.png` 新图：

1. `Fence/FenceSprite.png`
2. `Ladders/LaddersSprite.png`
3. `OneWayPlatforms/OnewayPlatformSprite.png`

替换完成后要求：

1. 最终项目中只保留旧路径和旧文件名
2. 删除 `*_New.png` 及其独立资产条目
3. 子图名称恢复为旧图命名
4. 现有 prefab 和脚本中的图集引用继续有效
5. `VariableWidthOneWayPlatform.prefab`
6. `VariableHeightLadder.prefab`
7. `Fence.prefab`

## 本次执行目标

1. 用新图内容替换旧图内容
2. 保持旧图的资源路径不变
3. 保持旧图子 sprite 的命名规则不变
4. `_New` 图的切图需要参考旧图的逻辑结构重建，而不是直接照搬旧 `rect`
5. 在必要时恢复旧 `guid + local fileID`，避免 prefab 和脚本失联
6. 验证三个环境 prefab 和对应脚本仍能正确解析图集资源

## 当前实现现状

### 1. 三个脚本都写死依赖旧图集路径

以下脚本直接依赖旧 atlas 文件路径：

1. [`Assets/Common/Scripts/Environment/VariableWidthOneWayPlatform.cs`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Environment/VariableWidthOneWayPlatform.cs:72)
2. [`Assets/Common/Scripts/Environment/VariableHeightLadder.cs`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Environment/VariableHeightLadder.cs:36)
3. [`Assets/Common/Scripts/Environment/VariableWidthFence.cs`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Environment/VariableWidthFence.cs:13)

这意味着最终不能把运行中的资源路径切换到 `*_New.png`，而必须让新图落回旧文件名和旧路径。

### 2. prefab 当前依赖旧图集中的既定 sprite 名称

当前 prefab 和脚本实际依赖的名称不是匿名序号，而是固定名字：

1. `VariableWidthOneWayPlatform.prefab` 当前使用 `one_way_platform_skin_04_*`
2. `VariableHeightLadder.prefab` 当前使用 `ladder_skin_01_*`
3. `Fence.prefab` 当前直接使用 `Fence_Long_RightEdge`
4. `VariableWidthFence.cs` 运行时还会按名字查找 `Fence_Full` 和 `Fence_Long_RightEdge`

相关文件：

1. [`Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab:1)
2. [`Assets/Common/Prefabs/Environment/VariableHeightLadder.prefab`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Environment/VariableHeightLadder.prefab:1)
3. [`Assets/Common/Prefabs/Environment/Fence.prefab`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Prefabs/Environment/Fence.prefab:1)

### 3. 当前 `*_New` 图的现有切图结果不能直接作为最终切图依据

当前导入状态下，新旧图集的子图数量不一致：

1. `FenceSprite.png`: 旧图 `39` 个子图，新图 `32` 个子图
2. `LaddersSprite.png`: 旧图 `24` 个子图，新图 `28` 个子图
3. `OnewayPlatformSprite.png`: 旧图 `70` 个子图，新图 `69` 个子图

这说明当前 `*_New.png.meta` 里的切图结果还不能直接用于替换。执行时应以旧图的逻辑切图结构为参考，对 `_New` 图重新整理切图：

1. 不是直接复制旧图 `rect`
2. 但要尽量恢复到与旧图相近的逻辑数量、分组和命名体系
3. 如果旧图存在明确的功能分组，`_New` 图也要按同样的功能分组重新切

因此本次不能直接做“文件覆盖 + 重命名”，而必须先完成 `_New` 图的参考式重切图，再做旧名称映射验证。

### 4. `Fence.prefab` 存在运行时裁切 sprite 的特殊逻辑

`Fence.prefab` 不只是一个普通的静态 sprite 引用：

1. `RightEdge` 直接绑定 `Fence_Long_RightEdge`
2. `FullFence` 在运行时会基于 `Fence_Full` 生成裁切后的 sprite
3. 如果 `Fence_Full` 无法按旧名字恢复，`VariableWidthFence` 会失效

相关逻辑：

1. [`Assets/Common/Scripts/Environment/VariableWidthFence.cs`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Environment/VariableWidthFence.cs:18)
2. [`Assets/Common/Scripts/Environment/VariableWidthFence.cs`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Environment/VariableWidthFence.cs:460)

## 实现范围

### 本次包含

1. 参考旧图逻辑结构重建三组 `_New` 图的切图方案
2. 校验三组旧图和重切后的新图之间的子图映射关系
3. 修正 `*_New.png.meta` 的子图命名、必要导入参数和资源身份
4. 将新图内容替换到旧路径
5. 删除 `*_New` 资产条目
6. 验证三个环境 prefab 与脚本仍然正确工作

### 本次不包含

1. 不修改脚本中的 atlas 路径常量
2. 不重做 `VariableWidthOneWayPlatform`、`VariableHeightLadder`、`VariableWidthFence` 的生成逻辑
3. 不为缺失的新切片自动设计全新美术命名体系
4. 不在映射不完整的情况下强行覆盖旧资源

## 详细执行步骤

### 1. 参考旧图逻辑结构重建 `_New` 图切图

目标：先让 `_New` 图的切图结果具备与旧图相近的逻辑结构，再进入映射阶段。

执行内容：

1. 读取旧图的全部子 sprite 列表和分组结构
2. 分析旧图的逻辑切图规则，而不是机械复制旧图 `rect`
3. 以旧图的功能分组为参考，为 `_New` 图重新规划切片数量、顺序和语义归属
4. 允许因新图分辨率、留白、排版变化而重新计算 `rect`
5. 目标是让 `_New` 图切图结果在逻辑上尽量接近旧图，而不是像素级复制旧切图框

重点校验名称：

1. Fence: `Fence_Full`、`Fence_Long_RightEdge`
2. Ladder: `ladder_skin_01~06_bottom`、`ladder_skin_01~06_middle_01~03`
3. OnewayPlatform: `one_way_platform_skin_01~09_left/middle/right_*`

产出：

1. 三组 `_New` 图的重切图结果
2. 一份“旧逻辑结构 -> 新切片结构”对照表

### 2. 建立旧图到重切后新图的子图映射表

目标：证明每个旧逻辑子图是否都能在重切后的新图中找到对应切片。

执行内容：

1. 读取旧图和重切后的 `_New` 图全部子 sprite 列表
2. 对比数量、切片顺序、sprite 语义和实际用途
3. 建立“旧子图名 -> 新切片”映射表
4. 单独标记 prefab 和脚本依赖的关键 sprite 是否都能映射

产出：

1. 一份完整映射表
2. 一份缺口清单

### 3. 以映射表为准修正 `*_New.png.meta`

目标：让重切后的新图子资源口径恢复为旧图口径。

执行内容：

1. 将 `*_New.png.meta` 中的子图名称改为旧图子图命名
2. 对需要保留 prefab 绑定的子图，恢复旧 `guid + local fileID`
3. 保留重切后、适配新图布局的切片 `rect`
4. 保持或修正必要导入参数，避免 pivot 或导入口径影响现有 prefab
5. 确保 `nameFileIdTable` 与 `internalIDToNameTable` 一致

产出：

1. 新图在资源身份上兼容旧图

### 4. 将新图内容落回旧路径

目标：让脚本继续读取旧 atlas 路径，但实际内容已经是新图。

执行内容：

1. 用 `FenceSprite_New.png` 的图像内容替换 `FenceSprite.png`
2. 用 `LaddersSprite_New.png` 的图像内容替换 `LaddersSprite.png`
3. 用 `OnewayPlatformSprite_New.png` 的图像内容替换 `OnewayPlatformSprite.png`
4. 保留旧 `.meta` 路径，使用兼容后的元数据
5. 删除 `*_New.png` 和 `*_New.png.meta`

产出：

1. 项目中只保留旧路径资源
2. 旧路径资源实际承载新图内容

### 5. 强制 reimport 并验证子资源解析结果

目标：确认 Unity 实际识别出来的子 sprite 身份与预期一致。

执行内容：

1. 强制导入三张旧路径 atlas
2. 读取 Unity 内部实际解析出的子 sprite
3. 校验以下信息：
   1. `sprite.name`
   2. `guid`
   3. `local fileID`
4. 确认关键名称能被 `AssetDatabase` 正确解析

产出：

1. Unity 内部的 atlas 子资源状态确认通过

### 6. 验证 prefab 直接引用不失效

目标：保证 prefab 中已有的 sprite 绑定继续指向正确资源。

执行内容：

1. 检查 `VariableWidthOneWayPlatform.prefab` 当前左右端和中段 sprite 是否仍可解析
2. 检查 `VariableHeightLadder.prefab` 的 `Bottom` 和各 `Middle` 是否仍可解析
3. 检查 `Fence.prefab` 的 `RightEdge` 是否仍绑定到 `Fence_Long_RightEdge`
4. 检查 `Fence.prefab` 的 `FullFence` 运行时生成逻辑所依赖的 `Fence_Full` 是否仍存在

产出：

1. prefab 层的资源绑定保持有效

### 7. 验证脚本自动收集逻辑不回归

目标：保证脚本按旧命名约定收集默认皮肤时不失效。

执行内容：

1. 验证 `VariableWidthOneWayPlatform` 仍能按 `one_way_platform_skin_*` 收集所有皮肤段图
2. 验证 `VariableHeightLadder` 仍能按 `ladder_skin_*` 收集 6 套 ladder 资源
3. 验证 `VariableWidthFence` 仍能通过 `Fence_Full` 和 `Fence_Long_RightEdge` 找到默认 sprite
4. 如有必要，触发对应 prefab 或脚本重建流程做一次回归检查

相关逻辑：

1. [`Assets/Common/Scripts/Environment/VariableWidthOneWayPlatform.cs`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Environment/VariableWidthOneWayPlatform.cs:604)
2. [`Assets/Common/Scripts/Environment/VariableHeightLadder.cs`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Environment/VariableHeightLadder.cs:294)
3. [`Assets/Common/Scripts/Environment/VariableWidthFence.cs`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Common/Scripts/Environment/VariableWidthFence.cs:447)

产出：

1. 三类环境对象的默认资源发现逻辑保持正常

## 预计改动文件

1. [`Assets/Images/Environment/Fence/FenceSprite.png`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Images/Environment/Fence/FenceSprite.png)
2. [`Assets/Images/Environment/Fence/FenceSprite.png.meta`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Images/Environment/Fence/FenceSprite.png.meta)
3. [`Assets/Images/Environment/Ladders/LaddersSprite.png`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Images/Environment/Ladders/LaddersSprite.png)
4. [`Assets/Images/Environment/Ladders/LaddersSprite.png.meta`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Images/Environment/Ladders/LaddersSprite.png.meta)
5. [`Assets/Images/Environment/OneWayPlatforms/OnewayPlatformSprite.png`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Images/Environment/OneWayPlatforms/OnewayPlatformSprite.png)
6. [`Assets/Images/Environment/OneWayPlatforms/OnewayPlatformSprite.png.meta`](/mnt/f/UnityProjects/Unity2DDemo/Assets/Images/Environment/OneWayPlatforms/OnewayPlatformSprite.png.meta)
7. 删除三组 `*_New.png` 与对应 `.meta`

## 验证标准

1. `FenceSprite.png`、`LaddersSprite.png`、`OnewayPlatformSprite.png` 仍位于原路径
2. 项目中不再保留三组 `*_New.png`
3. `_New` 图的最终切图结果在逻辑数量和分组上与旧图保持相近结构
4. 旧图集子图名称可继续被旧脚本逻辑按名字解析
5. `VariableWidthOneWayPlatform.prefab` 中已有 sprite 引用仍有效
6. `VariableHeightLadder.prefab` 中已有 sprite 引用仍有效
7. `Fence.prefab` 中已有 sprite 引用仍有效
8. `VariableWidthFence` 仍能生成运行时裁切出的 `Fence_Full_Runtime_*`

## 停止条件

出现以下任一情况时，本次替换必须停止并单独汇报，不应继续硬替换：

1. 参考旧图逻辑结构重切后，`FenceSprite_New` 仍无法覆盖旧 `Fence` 的关键逻辑子图
2. 参考旧图逻辑结构重切后，`OnewayPlatformSprite_New` 仍无法覆盖旧 `OnewayPlatform` 的关键逻辑子图
3. 参考旧图逻辑结构重切后，`LaddersSprite_New` 仍无法稳定映射到旧的 6 套 ladder 命名
4. 任一脚本依赖名称在重切后的新图中缺失
5. 恢复后的 `guid/fileID` 无法让 prefab 正常重新解析

## 风险与注意事项

1. 这次不是单纯换图，而是“参考旧逻辑切图结构的新图重切 + 资源身份兼容替换”
2. 旧图切片 `rect` 不能直接照搬到新图，否则切图位置很容易错误
3. 但如果不参考旧图的逻辑结构，脚本和 prefab 所需的命名体系又会丢失
4. `Fence.prefab` 的 `FullFence` 是运行时裁切结果，不能只盯住静态 `SpriteRenderer`
5. 只要脚本命名约定被破坏，prefab 即使当前表面上还能显示，后续重建也会失效
6. 因此执行顺序必须是：
   1. 先参考旧图逻辑结构重切 `_New` 图
   2. 再做映射校验
   3. 再修正 `.meta`
   4. 再覆盖旧文件
   5. 最后做 Unity 内部验证
