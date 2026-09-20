# Cannon Left-Facing Fuse Fix Execution Plan

## 目标

基于 GitHub issue `#43` 和当前现场确认结果，修复 Cannon 在朝左时的引线表现问题。

本次修复不是单纯让引线“不朝上”，而是同时满足以下两个强约束：

1. 引线靠上的端点必须始终贴在炮管末端
2. 引线在左右朝向切换后，本体必须发生水平镜像，同时继续保持下垂

## 已确认问题

### 1. 当前错误一：引线上端与炮管末端分离

上一版尝试通过把 `FuseAnchor` 从 `Barrel` 子树中拆出来，绕过炮管的 180 度翻转。

这个做法带来的直接问题是：

1. `FuseAnchor` 不再天然跟随炮管末端
2. 左右翻转后，引线靠上的端点不能稳定贴住炮管末端
3. 最终表现变成“引线和炮管脱开”

这违反了引线挂点的核心语义。

### 2. 当前错误二：引线本体没有完成水平镜像

上一版修法更多是在修挂点位置和角度，但没有真正处理引线本体的镜像语义。

结果是：

1. 左右切换后，引线位置可能变到另一侧
2. 但引线本体本身没有按预期做水平翻转
3. 最终视觉不符合“右向引线的水平镜像版本”

这说明“挂点位置修正”和“引线特效本体镜像”必须分开处理。

## 修复原则

### 1. `FuseAnchor` 只负责挂点位置

`FuseAnchor` 的职责应回到最原始且最稳定的定义：

1. 它表示引线靠上的端点
2. 它必须始终附着在炮管末端
3. 它的位置应继续由 `Barrel` / 炮管结构决定

因此，不应再把 `FuseAnchor` 从炮管语义中硬拆出去。

### 2. 引线最终显示姿态由 `CannonFuseController` 单独修正

`FuseAnchor` 提供的是“挂点位置”，不是“最终显示姿态”。

最终引线特效需要额外满足：

1. 左右切换时，本体做水平镜像
2. 左右切换时，下垂语义保持一致
3. 不能因为炮管整体翻转而把引线直接带成朝上

因此，“位置跟随挂点”和“特效显示姿态”要明确分层。

### 3. 不修改 `muzzleTransform` 既有发射语义

本次修复必须确保：

1. `Barrel` 继续控制炮口方向
2. `Muzzle` 的左右发射方向不变
3. `CannonFacingController` 现有炮体朝向逻辑不被破坏

也就是说，本次只修引线，不重做 Cannon 的发射朝向链路。

## 建议实现方案

### 1. 回退错误的结构调整

先撤销上一版中不正确的结构改动：

1. 恢复 `FuseAnchor` 与炮管末端的结构关联
2. 让 `FuseAnchor` 再次承担“引线上端挂点”的职责
3. 不再通过脱离 `Barrel` 子树来规避翻转

目标：

1. 先保证引线上端重新稳定贴回炮管末端
2. 再在控制器层修正最终显示姿态

### 2. 保留 `CannonFacingController` 对炮体/炮口的控制，不直接负责引线最终表现

`CannonFacingController` 仍然负责：

1. 炮台底座左右镜像
2. 炮管左右朝向
3. `Muzzle` 所在链路的正确左右发射

但它不再承担“把引线修成正确视觉结果”的主逻辑。

最多只保留：

1. 对 `FuseAnchor` 的基础查找兼容
2. 不破坏 `FuseAnchor` 原有相对位置的最小约束

### 3. 在 `CannonFuseController` 中拆分“挂点位置”和“特效姿态”

这是本次修复的核心。

建议把 `CannonFuseController` 的逻辑分为两层：

#### A. 位置层

继续使用 `fuseAnchor.position` 作为引线特效的起始挂点位置。

要求：

1. 引线靠上的端点始终对齐 `FuseAnchor`
2. 编辑器预览和运行时都使用同一挂点来源

#### B. 姿态层

在 `SyncEffectTransform` 或等价逻辑里，额外计算引线特效的最终旋转与镜像：

1. `Right` 时保持当前正确结果
2. `Left` 时：
   - 本体做水平镜像
   - 同时校正下垂方向，避免因为炮管 180 度翻转而变成朝上

这个姿态修正应独立于 `FuseAnchor` 本身的继承旋转结果。

### 4. 优先在特效实例层处理水平镜像

建议优先在 `CannonFuseController` 挂出来的特效实例 transform 上处理镜像，而不是直接修改 `FuseBurnEffect` 内部控制点。

理由：

1. 影响范围更小
2. 不需要侵入 `FuseBurnEffect` 的路径采样和燃烧进度逻辑
3. 编辑器预览和运行时能走同一条接线

可选实现方向：

1. 通过局部旋转校正下垂方向
2. 通过局部 `localScale.x = -1` 或等价方式做水平镜像
3. 必要时组合使用“旋转校正 + 水平镜像”

判定标准不是实现方式，而是最终视觉必须同时满足：

1. 上端贴住炮管末端
2. 本体左右镜像
3. 仍然向下垂落

### 5. 对 `FuseBurnEffect` 本体保持审慎

默认不先改 `FuseBurnEffect` 的控制点数据结构。

只有在以下情况同时出现时，才考虑改 `FuseBurnEffect`：

1. 通过实例 transform 无法实现正确镜像
2. 仅靠外层姿态修正无法保证燃烧路径方向和视觉一致

否则优先保持：

1. `FuseBurnEffect` 继续做纯视觉效果组件
2. `CannonFuseController` 作为 Cannon 接入层负责最终挂接结果

## 具体执行步骤

### 1. 回退上一版错误改动

先修回结构和职责边界：

1. 恢复 `CannonBase.prefab` 中 `FuseAnchor` 与炮管末端的正确关系
2. 回退上一版对 `CannonFacingController` 中引线位置硬镜像的错误逻辑
3. 保留必要的兼容查找逻辑，但不让它继续主导引线最终表现

### 2. 在 `CannonFuseController` 中补最终姿态修正

重点改造：

1. 特效实例的挂点位置
2. 特效实例的最终旋转
3. 特效实例的水平镜像

建议在一个集中方法中统一完成：

1. 对齐 `fuseAnchor` 世界位置
2. 根据当前左右朝向推导“显示修正”
3. 把修正同时应用到编辑器预览和运行时实例

### 3. 为左右朝向建立明确判定来源

不要通过猜 transform 当前结果来反推朝向。

建议直接使用稳定来源：

1. `CannonFacingController.Facing`
2. 或 `muzzleTransform.right.x` 的符号

推荐优先使用显式状态字段，其次才使用 transform 方向推断。

### 4. 校验预览与运行时一致性

本次必须确保：

1. 编辑器预览看到的引线位置和姿态正确
2. 运行时 `SetFuseProgress()` 驱动出来的结果一致
3. 不出现“预览对了，运行时又翻回去”的情况

### 5. 最小范围回归 Cannon 变体 prefab

需要确认以下 prefab 在继承 `CannonBase` 后都表现正确：

1. `Assets/Common/Prefabs/Devices/EnemySpawnerCannon.prefab`
2. `Assets/Common/Prefabs/Devices/CloudPlatformCannon.prefab`
3. `Assets/Common/Prefabs/Devices/ProjectileCannon.prefab`

## 验证口径

### 1. 结构验证

检查以下事实是否成立：

1. `FuseAnchor` 的语义仍然是“引线上端挂点”
2. 左右切换后，引线靠上的端点不会离开炮管末端
3. `muzzleTransform` 的方向语义未变

### 2. 视觉验证

必须同时满足：

1. `Right` 时，引线保持当前合理结果
2. `Left` 时，引线位于镜像后的另一侧
3. `Left` 时，引线本体发生水平镜像
4. `Left` 时，引线仍向下垂落
5. 左右切换后，引线上端始终贴住炮管末端

### 3. 运行时验证

至少确认：

1. 引线预览位置正确
2. `SetFuseProgress(0f ~ 1f)` 期间燃烧路径仍然正确
3. `HideFuseImmediate()` 不会残留错误姿态
4. 发射方向仍然与 `muzzleTransform.right` 一致

### 4. 回归验证

建议至少过一遍以下使用点：

1. `KC020_CannonFuseBurnEffect`
2. `KC016_CloudPlatformCannon`
3. `KC029_CannonProjectileHazard`
4. `KC034_ProjectileCannonMuzzleSmoke`

如果 builder 旧路径问题阻塞重建，则至少做 prefab contents 和运行态 smoke test。

## 本次明确不该再走的方向

以下方案已经证明不对，后续不应重复：

1. 通过把 `FuseAnchor` 从炮管语义中拆出去来“修朝上问题”
2. 只修挂点位置，不修引线本体镜像
3. 只修旋转角度，不修引线本体水平翻转
4. 让 `CannonFacingController` 直接承担引线最终视觉纠正的全部职责

## 相关文件

1. `Assets/Common/Prefabs/Devices/CannonBase.prefab`
2. `Assets/Common/Scripts/Devices/CannonFacingController.cs`
3. `Assets/Common/Scripts/Devices/CannonFuseController.cs`
4. `Assets/Common/Scripts/Effects/FuseBurnEffect.cs`
5. `Docs/PRD/Cannon左向时引线保持下垂.md`
