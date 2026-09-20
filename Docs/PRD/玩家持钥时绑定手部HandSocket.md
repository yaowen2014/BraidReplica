# PRD：玩家持钥时绑定手部 HandSocket

## 1. 文档信息

- 功能名称：玩家持钥时绑定手部 `HandSocket`
- 适用项目：Unity 2D 平台跳跃项目
- 文档类型：产品需求文档（PRD）
- 当前状态：已确认需求整理版

## 2. 背景与目标

### 2.1 背景
当前项目中的玩家持钥表现由 `PlayerKeyState` 在运行时创建一个 `KeyMarker` 子物体实现。

目前表现方式为：
- `Player.prefab` 下没有明确的手部挂点
- 持钥表现不是一个真实的 `Key` GameObject 挂在手上
- 持钥位置通过固定偏移参数控制
- 不会针对不同动画状态单独调整手持位置

这种实现可以表达“玩家当前有钥匙”，但视觉上更像“钥匙贴在玩家身边”，而不是“钥匙拿在玩家手上”。

### 2.2 目标
支持玩家在持有钥匙状态下，将钥匙绑定在玩家手部挂点上，并满足以下要求：

1. 在 `Player.prefab` 下增加一个 `HandSocket` GameObject。
2. 在玩家所有动画中标注 `HandSocket` 的偏移。
3. 玩家持钥时，在 `HandSocket` 下显示 `Key` GameObject。
4. 玩家未持钥时，不显示该对象。

### 2.3 设计目标
- 提升玩家持钥时的视觉可信度。
- 建立统一的手持挂点机制，便于后续扩展其他手持物。
- 让不同动画状态下的钥匙位置可独立调节。
- 保持现有拾钥、持钥、开门业务逻辑不被破坏。

## 3. 功能概述

`Player.prefab` 需要新增一个 `HandSocket` 作为玩家手持物的标准挂点。

当玩家处于持钥状态时：
- 在 `HandSocket` 下显示一个 `Key` GameObject
- 该对象跟随 `HandSocket` 在不同动画中的位置变化

当玩家不持钥时：
- 不显示该 `Key` 对象

本需求要求通过动画对 `HandSocket` 的位置进行标注，使钥匙在 `Idle`、`Run`、`Jump`、`Climb`、`Death` 等状态下都表现为“拿在手上”。

## 4. 使用场景

### 4.1 玩家持钥移动
玩家拾取钥匙后，在站立、跑动、跳跃过程中，钥匙都应稳定地显示在手部附近，而不是漂浮在角色身边。

### 4.2 玩家攀爬
玩家在梯子或可攀爬区域中持钥时，钥匙应随着攀爬动画对应的手部位置调整。

### 4.3 玩家死亡
玩家在持钥且进入死亡动画时，钥匙位置应仍与 `HandSocket` 对齐，不出现明显脱离角色的情况。

## 5. 需求范围

### 5.1 本期范围
- 为 `Player.prefab` 增加 `HandSocket`。
- 在现有玩家动画中为 `HandSocket` 标注位置偏移。
- 玩家持钥时在 `HandSocket` 下显示 `Key` 对象。
- 玩家未持钥时隐藏该对象。
- 替代当前基于固定 `KeyMarker` 偏移的持钥显示方式。

### 5.2 非本期范围
- 不修改钥匙拾取规则。
- 不修改钥匙开门规则。
- 不修改钥匙消耗规则。
- 不新增新的钥匙交互类型。
- 不重做玩家动画系统本身。

## 6. 核心对象定义

### 6.1 HandSocket
`Player.prefab` 下新增的手持挂点对象。

职责：
- 作为玩家手持物的唯一标准挂点
- 在不同动画状态下提供正确的本地位置
- 为手持钥匙显示提供层级挂载位置

### 6.2 手持 Key 对象
玩家持钥状态下显示在 `HandSocket` 下的 `Key` GameObject。

职责：
- 作为玩家当前持钥状态的世界内视觉表现
- 跟随 `HandSocket` 的位置和朝向变化
- 在不持钥时隐藏

### 6.3 PlayerKeyState
当前负责玩家持钥状态的脚本。

职责：
- 维护玩家是否持钥
- 驱动手持钥匙对象的显示和隐藏

本需求不要求改变其业务状态逻辑，但要求其持钥视觉表现从固定偏移升级为挂点方案。

## 7. 详细功能需求

### 7.1 prefab 结构要求
- `Player.prefab` 下必须新增一个名为 `HandSocket` 的 GameObject。
- `HandSocket` 作为手持钥匙的标准挂点。
- 不应继续依赖运行时临时创建且无明确语义的固定位置小标记作为最终方案。

### 7.2 持钥显示要求
当玩家持钥时：
- `HandSocket` 下显示一个 `Key` GameObject
- 该对象跟随 `HandSocket` 一起运动
- 玩家看到的效果应为“钥匙拿在手上”

当玩家不持钥时：
- 不显示该 `Key` 对象

### 7.3 动画标注要求
`HandSocket` 的偏移需要在玩家所有动画状态中正确标注。

至少覆盖以下动画：
- `Idle`
- `Run`
- `Jump`
- `Climb`
- `Death`

不同动画中的 `HandSocket` 位置允许不同，目标是保证钥匙在各状态下都贴合手部表现。

### 7.4 朝向要求
当前玩家朝向依赖 `SpriteRenderer.flipX` 控制，因此 `HandSocket` 必须正确适配左右朝向。

需要满足：
- 玩家朝右时，钥匙位于正确的手部侧
- 玩家朝左时，钥匙位于正确的手部侧
- 不允许出现玩家翻面后钥匙仍停留在错误一侧

### 7.5 视觉一致性要求
在以下状态中，钥匙都应保持合理位置：
- 站立
- 跑动
- 跳跃
- 攀爬
- 死亡

不允许出现以下错误状态：
- 钥匙明显漂浮在角色身体外侧而不是手上
- 不同动画切换时钥匙突然跳位
- 左右翻面时钥匙跑到错误一侧
- 攀爬时钥匙与手部严重脱离

### 7.6 与现有持钥逻辑的兼容要求
- 玩家拾取钥匙后仍进入当前持钥状态
- 玩家开门后仍按当前规则消耗钥匙
- 本需求只升级“持钥时如何显示”，不改变“持钥状态何时获得、何时失去”

## 8. 配置与实现要求

### 8.1 配置要求
- `HandSocket` 必须在 prefab 中显式存在
- 不同动画 clip 需要能对 `HandSocket` 进行位置标注
- 手持钥匙对象应可复用现有 `Key` 的视觉资源

### 8.2 实现要求
- 推荐将“持钥业务状态”和“持钥视觉挂载”职责分离
- 推荐由 `PlayerKeyState` 负责：
  - 是否持钥
  - 手持钥匙对象显示/隐藏
- 推荐由 `HandSocket` 负责：
  - 具体挂载位置
  - 动画中的位置变化

说明：
- PRD 约束的是挂点方案和最终表现，不限制具体脚本拆分方式。

## 9. 成功判定标准

1. `Player.prefab` 下存在 `HandSocket`。
2. 玩家持钥时，钥匙显示在 `HandSocket` 下。
3. 玩家未持钥时，不显示手持钥匙。
4. `Idle`、`Run`、`Jump`、`Climb`、`Death` 状态下，钥匙位置都正确。
5. 玩家朝左、朝右时，钥匙都位于正确手部侧。
6. 当前拾钥和开门流程不被破坏。
7. 不再使用原有固定 `KeyMarker` 方案作为最终持钥表现。

## 10. 验收要求

### 10.1 功能验收
- 玩家拾取钥匙后，手上会出现钥匙。
- 玩家失去钥匙后，手上的钥匙会消失。
- 玩家在各动画状态下，钥匙都稳定跟随 `HandSocket`。

### 10.2 视觉验收
- 钥匙视觉上表现为拿在手上，而不是贴在身体旁边。
- 动画切换时，钥匙位置不会明显跳变。
- 左右翻面时，钥匙位置正确。

### 10.3 回归验收
- `PlayerKeyState` 的持钥状态逻辑继续正常。
- `KeyPickup` 拾取流程继续正常。
- `KeyDoor` 开门与钥匙消耗流程继续正常。

## 11. 风险与注意事项

- 当前玩家朝向依赖 `spriteRenderer.flipX`，子物体不会天然获得正确的手持侧，需要明确处理。
- 如果只给 prefab 设置一个默认 `HandSocket` 位置，而不在动画中逐个标注，跑步和攀爬状态会很容易错位。
- 如果仅保留旧 `KeyMarker` 并做局部修补，仍然无法满足“挂在手上”的目标。

## 12. 相关实现对象

- `Assets/Common/Prefabs/Characters/Player.prefab`
- `Assets/Common/Scripts/Characters/PlayerKeyState.cs`
- `Assets/Common/Scripts/Characters/PlayerController.cs`
- `Assets/Common/Prefabs/Interactables/Key.prefab`
- `Assets/Generated/CharacterSprite/Clips/Idle.anim`
- `Assets/Generated/CharacterSprite/Clips/Run.anim`
- `Assets/Generated/CharacterSprite/Clips/Jump.anim`
- `Assets/Generated/CharacterSprite/Clips/Climb.anim`
- `Assets/Generated/CharacterSprite/Clips/Death.anim`
