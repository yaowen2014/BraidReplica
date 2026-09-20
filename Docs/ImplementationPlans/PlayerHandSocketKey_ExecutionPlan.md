# Player HandSocket Key Execution Plan

## 目标

基于 GitHub issue `#47`，把当前玩家持钥视觉从固定偏移 `KeyMarker` 改为基于 `HandSocket` 的挂点方案，使钥匙在 `Idle`、`Run`、`Jump`、`Climb`、`Death` 状态下都表现为“拿在手上”。

本次改造的核心不是单纯把钥匙挪个位置，而是同时满足以下约束：

1. `Player.prefab` 下存在稳定的 `HandSocket`
2. 持钥时显示的对象挂在 `HandSocket` 下
3. 左右朝向切换后，钥匙仍位于正确手侧
4. 动画状态切换后，挂点位置与姿势保持正确
5. 不破坏现有拾钥、开门、消耗和回溯链路

## 当前现状

### 1. 当前持钥表现仍是运行时 `KeyMarker`

当前 [PlayerKeyState.cs](/mnt/f/unityprojects/unity2ddemo/Assets/Common/Scripts/Characters/PlayerKeyState.cs) 会在运行时：

1. 动态创建名为 `KeyMarker` 的子物体
2. 给它挂 `SpriteRenderer`
3. 用固定 `markerLocalPosition` 和 `markerLocalScale` 做显示

这导致钥匙只是“贴在角色身边”，而不是和角色手部动作建立明确关系。

### 2. 当前 `Player.prefab` 没有手部挂点结构

当前 [Player.prefab](/mnt/f/unityprojects/unity2ddemo/Assets/Common/Prefabs/Characters/Player.prefab) 只有玩家根节点及其常规组件，没有 `HandSocket` 子物体，也没有独立的手持钥匙视觉节点。

### 3. 当前动画 clip 只有 `SpriteRenderer.m_Sprite` 切换

当前动画资源：

1. [Idle.anim](/mnt/f/unityprojects/unity2ddemo/Assets/Generated/CharacterSprite/Clips/Idle.anim)
2. [Run.anim](/mnt/f/unityprojects/unity2ddemo/Assets/Generated/CharacterSprite/Clips/Run.anim)
3. [Jump.anim](/mnt/f/unityprojects/unity2ddemo/Assets/Generated/CharacterSprite/Clips/Jump.anim)
4. [Climb.anim](/mnt/f/unityprojects/unity2ddemo/Assets/Generated/CharacterSprite/Clips/Climb.anim)
5. [Death.anim](/mnt/f/unityprojects/unity2ddemo/Assets/Generated/CharacterSprite/Clips/Death.anim)

目前都只在做 sprite 帧切换，没有 `Transform` 位置曲线，因此不能只改 prefab 默认位置来满足所有状态。

### 4. 当前左右朝向依赖 `SpriteRenderer.flipX`

issue 明确指出了一个关键技术约束：玩家左右朝向依赖 `SpriteRenderer.flipX`。这意味着：

1. 根节点子物体不会因为 `flipX` 自动切换到另一侧
2. `HandSocket` 如果只写死一个右向偏移，左向时会落在错误手侧

所以左右朝向必须显式处理，不能指望 sprite 翻转自动带动挂点。

## 修复原则

### 1. 状态和视觉职责分离

建议保持：

1. `PlayerKeyState` 负责是否持钥、拾取、消耗、回溯状态
2. `HandSocket` 负责钥匙显示挂点
3. 手持钥匙视觉节点只负责显示，不参与拾取、碰撞或开门逻辑

### 2. 不复用 `KeyPickup` 作为手持对象

不建议直接把 [Key.prefab](/mnt/f/unityprojects/unity2ddemo/Assets/Common/Prefabs/Interactables/Key.prefab) 实例挂到玩家手上，因为它带有：

1. `KeyPickup`
2. `Collider2D`
3. 拾取逻辑

手持状态需要的是“纯视觉钥匙”，而不是“可拾取钥匙对象”。

### 3. 动画挂点和朝向修正分层处理

建议把手持钥匙的定位拆成两层：

1. 动画 clip 负责标注右向基准手位
2. 运行时根据朝向对 `HandSocket.localPosition.x` 做镜像修正

这样能避免给左右方向各维护一套动画挂点。

## 建议实现方案

### 1. 在 `Player.prefab` 下增加 `HandSocket`

在 [Player.prefab](/mnt/f/unityprojects/unity2ddemo/Assets/Common/Prefabs/Characters/Player.prefab) 根节点下新增：

1. `HandSocket`
2. `HeldKeyVisual`

其中：

1. `HandSocket` 只作为挂点 transform
2. `HeldKeyVisual` 挂在 `HandSocket` 下
3. `HeldKeyVisual` 只保留 `SpriteRenderer`
4. 默认隐藏，不带 `Collider2D`、`KeyPickup`、`IRewindable`

### 2. 替换 `PlayerKeyState` 的 `KeyMarker` 方案

改造 [PlayerKeyState.cs](/mnt/f/unityprojects/unity2ddemo/Assets/Common/Scripts/Characters/PlayerKeyState.cs)：

1. 移除 `KeyMarker` 动态创建逻辑
2. 不再使用 `markerLocalPosition` 驱动最终表现
3. 改为查找并缓存 `HandSocket/HeldKeyVisual`
4. 在 `ApplyVisuals()` 中只控制手持钥匙显隐
5. 保持 `TryAcquireKey()`、`ConsumeKey()`、回溯快照逻辑不变

### 3. 新增一个独立的手持钥匙视觉脚本

建议新增一个轻量组件，例如 `PlayerHeldKeyVisual`，职责包括：

1. 查找 `HandSocket`
2. 查找或创建 `HeldKeyVisual` 的 `SpriteRenderer`
3. 从普通钥匙资源同步 sprite、color、sorting order
4. 根据当前朝向修正 `HandSocket` 或视觉节点的本地位置 / 翻转

这样能把“视觉挂载”从 `PlayerKeyState` 中拆出去，降低状态类复杂度。

### 4. 给五个动画 clip 增加 `HandSocket` 位置曲线

需要在以下 clip 中为 `HandSocket` 添加 `Transform.localPosition` 曲线：

1. `Idle`
2. `Run`
3. `Jump`
4. `Climb`
5. `Death`

原则：

1. 每个状态至少给出一套合理的右向手部位置
2. `Run` / `Climb` 这类多帧动画，需要按动作节奏调整挂点
3. `Jump` / `Death` 至少要避免钥匙穿模或脱手漂浮

### 5. 明确处理左右朝向

当前项目朝向依赖 `SpriteRenderer.flipX`，建议不要试图让 `HandSocket` 自己跟着 sprite 自动翻转。

推荐方案：

1. 保持动画曲线只描述右向基准位置
2. 运行时读取玩家当前 `SpriteRenderer.flipX`
3. 如果朝左，则对 `HandSocket.localPosition.x` 做镜像
4. 如有必要，再同步修正 `HeldKeyVisual.flipX` 或 `localScale.x`

这样既能保证左右手侧正确，又不会把每个 clip 扩成左右两套版本。

### 6. 保持现有拾钥和开门链路不变

本次不修改：

1. `KeyPickup`
2. `KeyDoor`
3. `UsedKeyDrop`
4. `PlayerKeyState` 的状态语义

改造范围只聚焦在“持钥时怎么显示”。

## 具体执行步骤

### 1. 更新 `Player.prefab` 结构

1. 新增 `HandSocket`
2. 在其下新增 `HeldKeyVisual`
3. 配置默认 `SpriteRenderer`
4. 设置合适的默认 sorting order 和 scale

### 2. 改造 `PlayerKeyState`

1. 删除 `KeyMarker` 相关常量、字段和创建逻辑
2. 保留现有状态缓冲和回溯逻辑
3. 改为控制 `HeldKeyVisual` 的显示开关
4. 如仍需从场景钥匙同步外观，保留 sprite 外观同步逻辑，但目标改为 `HeldKeyVisual`

### 3. 新增手持视觉驱动组件

1. 负责挂点查找
2. 负责左右镜像修正
3. 负责必要的外观初始化
4. 供 `PlayerKeyState` 调用显示 / 隐藏

### 4. 更新五个动画 clip

1. 给 `HandSocket` 增加位置曲线
2. 分别校正 `Idle`、`Run`、`Jump`、`Climb`、`Death`
3. 确保切换状态时钥匙不会跳到错误位置

### 5. 验证左右朝向

需要确认：

1. 面朝右时，钥匙在右手侧
2. 面朝左时，钥匙在左手侧
3. `Run` 与 `Climb` 状态下不会出现“挂点在身体另一侧”的问题

### 6. 回归现有钥匙链路

至少验证：

1. 拾取钥匙后手持显示出现
2. 开门消耗后手持显示消失
3. 回溯前后玩家持钥状态与显示一致
4. 不影响 issue `#46` 中的 `UsedKeyDrop` 掉落表现

## 涉及文件

### 主要改动文件

1. [Assets/Common/Prefabs/Characters/Player.prefab](/mnt/f/unityprojects/unity2ddemo/Assets/Common/Prefabs/Characters/Player.prefab)
2. [Assets/Common/Scripts/Characters/PlayerKeyState.cs](/mnt/f/unityprojects/unity2ddemo/Assets/Common/Scripts/Characters/PlayerKeyState.cs)
3. 新增一个手持视觉脚本，例如 `Assets/Common/Scripts/Characters/PlayerHeldKeyVisual.cs`
4. [Assets/Generated/CharacterSprite/Clips/Idle.anim](/mnt/f/unityprojects/unity2ddemo/Assets/Generated/CharacterSprite/Clips/Idle.anim)
5. [Assets/Generated/CharacterSprite/Clips/Run.anim](/mnt/f/unityprojects/unity2ddemo/Assets/Generated/CharacterSprite/Clips/Run.anim)
6. [Assets/Generated/CharacterSprite/Clips/Jump.anim](/mnt/f/unityprojects/unity2ddemo/Assets/Generated/CharacterSprite/Clips/Jump.anim)
7. [Assets/Generated/CharacterSprite/Clips/Climb.anim](/mnt/f/unityprojects/unity2ddemo/Assets/Generated/CharacterSprite/Clips/Climb.anim)
8. [Assets/Generated/CharacterSprite/Clips/Death.anim](/mnt/f/unityprojects/unity2ddemo/Assets/Generated/CharacterSprite/Clips/Death.anim)

### 参考资源

1. [Assets/Common/Prefabs/Interactables/Key.prefab](/mnt/f/unityprojects/unity2ddemo/Assets/Common/Prefabs/Interactables/Key.prefab)
2. [Assets/Common/Scripts/Characters/PlayerController.cs](/mnt/f/unityprojects/unity2ddemo/Assets/Common/Scripts/Characters/PlayerController.cs)

## 验收口径

完成后需要满足：

1. `Player.prefab` 下存在 `HandSocket`
2. 玩家持钥时，钥匙显示在 `HandSocket` 下
3. 玩家未持钥时，不显示手持钥匙
4. `Idle`、`Run`、`Jump`、`Climb`、`Death` 五个状态下位置都正确
5. 玩家朝左、朝右时，钥匙都位于正确手部侧
6. 拾钥、开门、消耗、回溯链路不回归
7. 不再把原有固定 `KeyMarker` 方案作为最终持钥表现
