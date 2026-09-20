# PRD：CannonBase 朝向配置支持

## 1. 文档信息

- 功能名称：`CannonBase` 朝向配置支持
- 适用项目：Unity 2D 平台跳跃项目
- 文档类型：产品需求文档（PRD）
- 当前状态：已确认需求整理版

## 2. 背景与目标

### 2.1 背景
当前项目中的炮体朝向没有统一配置入口。

现有左向炮主要通过以下方式实现：
- 场景实例直接设置 `localScale.x = -1`
- Builder 脚本中手动翻转 `Barrel`
- 依赖 `Barrel/Muzzle` 当前朝向间接决定发射方向

这种做法虽然可以工作，但朝向配置分散在 prefab、场景实例和 Builder 逻辑里，存在以下问题：
- 同一能力缺少统一配置入口
- 容易出现图片翻了但炮口位置或方向没同步的问题
- 容易出现双重翻转，导致行为和视觉不一致
- 后续复用和维护成本高

### 2.2 目标
为 `CannonBase` 增加一个独立的朝向配置脚本，使内容制作者可以直接配置炮体朝左或朝右，并自动完成以下同步处理：
- 炮体图片水平翻转
- 炮口位置水平翻转
- 炮口方向同步翻转
- 所有基于炮口方向的发射与特效逻辑保持正确

### 2.3 设计目标
- 建立统一的 Cannon 朝向配置入口
- 让 `CannonBase` prefab 默认表现为朝右
- 用内部配置替代场景中分散的手工翻转方式
- 保持现有发射器脚本尽量继续依赖 `muzzleTransform.right`

## 3. 功能概述

`CannonBase` 需要新增一个朝向配置脚本，至少支持两种状态：
- `Right`
- `Left`

默认状态为 `Right`。

当配置为 `Left` 时，系统应自动将炮体的视觉表现和炮口空间关系同步镜像，而不是只做单一图片翻转。

该能力应作为 `CannonBase` 及其衍生炮 prefab 的通用基础能力使用，包括但不限于：
- `EnemySpawnerCannon`
- `ProjectileCannon`
- `CloudPlatformCannon`

## 4. 使用场景

### 4.1 关卡摆放
关卡制作者在场景中摆放一门炮后，可直接通过配置项切换朝左或朝右，而无需额外修改根节点缩放或子节点旋转。

### 4.2 Builder 自动构建
关卡 Builder 在自动生成左向炮和右向炮时，应通过统一配置脚本设置朝向，而不是继续手写翻转逻辑。

### 4.3 Cannon 复用
不同类型的大炮 prefab 可复用同一套朝向配置方式，减少每种 Cannon 单独处理朝向的重复代码。

## 5. 需求范围

### 5.1 本期范围
- 为 `CannonBase` 新增朝向配置脚本。
- 支持 `Left` / `Right` 两种朝向配置。
- `CannonBase` 默认 prefab 状态统一为朝右。
- 配置切换时自动同步更新炮体图片与炮口位置。
- 配置切换时自动同步更新炮口方向。
- 保证依赖 `muzzleTransform` 的发射与特效逻辑正确工作。
- 对现有 Cannon prefab 和相关 Builder 做必要适配。

### 5.2 非本期范围
- 不新增新的炮弹、平台或敌人生成逻辑。
- 不修改开火节奏、伤害、速度等数值设计。
- 不重做现有 Cannon 美术资源。
- 不引入自动瞄准、动态旋转炮管或斜向射击能力。

## 6. 核心对象定义

### 6.1 CannonBase 朝向配置脚本
负责统一管理 `CannonBase` 的朝向表现。

职责：
- 暴露朝向配置项
- 根据配置切换左右朝向
- 维护炮体视觉表现与炮口空间关系的一致性
- 为上层发射器脚本提供稳定一致的 `Muzzle` 朝向结果

### 6.2 Muzzle
`Barrel/Muzzle` 是现有 Cannon 发射逻辑的核心定位点。

职责：
- 提供炮弹、敌人、云平台等对象的生成位置
- 通过 `muzzleTransform.right` 提供发射方向
- 作为炮口烟雾等效果的生成锚点

本需求要求 `Muzzle` 的位置和方向必须跟随 Cannon 朝向同步变化。

## 7. 详细功能需求

### 7.1 配置能力
- `CannonBase` 必须提供一个明确可见的朝向配置项。
- 配置项至少支持 `Right` 和 `Left` 两个取值。
- 配置项默认值为 `Right`。
- 该配置能力应可用于 prefab 资源和场景实例。

### 7.2 右向表现要求
当朝向配置为 `Right` 时：
- 炮体图片表现为朝右
- `Muzzle` 位于炮体右侧
- `muzzleTransform.right` 指向世界或局部语义上的右侧
- 基于炮口生成的对象从右侧正确发射

### 7.3 左向表现要求
当朝向配置为 `Left` 时：
- 炮体图片表现为朝左
- `Muzzle` 位于炮体左侧
- `muzzleTransform.right` 指向世界或局部语义上的左侧
- 基于炮口生成的对象从左侧正确发射

### 7.4 同步翻转要求
朝向切换时，以下内容必须同步正确：
- `Base` 图片朝向
- `Barrel` 图片朝向
- `Muzzle` 位置
- `Muzzle` 朝向
- 炮口特效的生成位置和方向

不允许出现以下错误状态：
- 图片朝左，但发射仍朝右
- 炮口已经在左侧，但烟雾仍从右侧生成
- 左向炮经过额外场景翻转后再次被镜像，导致结果错误

### 7.5 编辑器可视化要求
- 朝向配置在编辑器下应可立即生效。
- 内容制作者不应依赖进入 Play 模式才能确认朝向结果。
- prefab 和场景实例切换配置后，Scene 视图中可直接看到图片和炮口位置变化。

### 7.6 与现有发射逻辑的兼容要求
- 现有发射器脚本应尽量继续依赖 `muzzleTransform.right` 作为发射方向来源。
- 本次需求不应要求每种 Cannon 发射器单独增加一套左右判断分支。
- 只要 `Muzzle` 的位置和方向正确，发射器逻辑应自然获得正确结果。

### 7.7 与特效逻辑的兼容要求
- 依赖 `muzzleTransform` 的炮口烟雾、火花或类似效果，应随朝向自然适配。
- 本次需求不应要求为左向特效额外制作一套单独资源。
- `ProjectileCannon` 当前基于 `muzzleTransform` 生成的炮口冒烟效果，在左右朝向下都必须表现正确。

### 7.8 迁移要求
- 现有通过 `transform.localScale = (-1, 1, 1)` 控制炮朝向的场景或 Builder，需迁移为使用新的朝向配置脚本。
- 现有通过手动旋转 `Barrel` 控制朝向的逻辑，需迁移为使用新的朝向配置脚本，或至少由新脚本统一接管最终结果。
- 迁移后应避免在同一个 Cannon 实例上同时叠加“配置脚本翻转”和“外部缩放翻转”。

## 8. 配置项要求

建议至少暴露以下配置能力：

### 8.1 CannonBase 配置
- `facingDirection`
  - `Right`
  - `Left`

### 8.2 可选内部引用
若脚本实现需要显式引用，建议支持以下对象：
- `baseTransform`
- `barrelTransform`
- `muzzleTransform`
- 与视觉表现相关的 `SpriteRenderer`

说明：
- 具体字段名可以按项目代码风格调整。
- PRD 强调的是“统一配置入口”和“最终行为结果”，不是限制实现细节。

## 9. 成功判定标准

1. 新建或拖入一个 `CannonBase` 实例时，默认表现为朝右。
2. 将朝向配置改为 `Left` 后，炮体图片 visibly 朝左。
3. 将朝向配置改为 `Left` 后，炮口位置移动到左侧。
4. 将朝向配置改为 `Left` 后，`muzzleTransform.right` 对应左向发射语义。
5. `EnemySpawnerCannon` 左右朝向下都能正确发射敌人。
6. `ProjectileCannon` 左右朝向下都能正确发射炮弹。
7. `CloudPlatformCannon` 左右朝向下都能正确发射云平台。
8. 炮口烟雾等依赖 `muzzleTransform` 的特效，在左右朝向下位置和方向都正确。
9. Builder 或场景迁移后，不再依赖分散的手工翻转逻辑才能得到正确结果。
10. 编辑器中切换配置时，可立即看到结果，无需进入 Play。

## 10. 验收要求

### 10.1 功能验收
- 朝向配置能稳定切换左右两种状态。
- 切换后图片、炮口位置、炮口方向保持一致。
- 左右朝向都不会影响已有发射节奏和生成逻辑。

### 10.2 回归验收
- 现有基于 Cannon 的 KnowledgeChecks 场景在迁移后不发生行为回退。
- 不出现双重翻转导致的朝向错误。
- 不出现图片和实际发射方向不一致的问题。

### 10.3 系统一致性验收
- 统一采用新的 Cannon 朝向配置方式后，场景搭建成本降低。
- 不同 Cannon 类型的左右朝向配置方式一致。
- 相关代码职责更清晰，减少 Builder 内部的朝向特判。

## 11. 风险与注意事项

- 当前项目中已有多处左向 Cannon 依赖根节点负缩放实现，迁移时容易与新脚本形成双重翻转。
- 当前项目中也存在通过 `Barrel` 旋转修正朝向的逻辑，迁移时需要明确唯一生效来源。
- 若仅翻转图片而未同步 `Muzzle.right`，将直接导致发射方向错误。
- 若仅移动 `Muzzle` 位置而未同步特效方向，炮口视觉反馈会异常。

## 12. 相关实现对象

- `Assets/Common/Prefabs/Devices/CannonBase.prefab`
- `Assets/Common/Prefabs/Devices/EnemySpawnerCannon.prefab`
- `Assets/Common/Prefabs/Devices/ProjectileCannon.prefab`
- `Assets/Common/Prefabs/Devices/CloudPlatformCannon.prefab`
- `Assets/Common/Scripts/Devices/CannonSpawner.cs`
- `Assets/Common/Scripts/Devices/ProjectileCannonSpawner.cs`
- `Assets/Common/Scripts/Devices/CloudPlatformCannonSpawner.cs`
- 相关 `KnowledgeChecks` Builder 脚本
