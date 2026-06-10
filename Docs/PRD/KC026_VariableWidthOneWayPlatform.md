# 可变宽度单向平台 Prefab PRD

## 本次确认结论

1. 宽度最小值接受当前默认值 `2`
2. 本次采用“新建一个平行的 `VariableWidthOneWayPlatform.prefab`”方案，不直接改造旧 `OneWayPlatform.prefab`

## 需求名称

可变宽度单向平台 Prefab

## 背景

当前项目中的 `OneWayPlatform.prefab` 是一个固定结构的单向平台预制体：

1. 视觉部分是一个单独的 `SpriteRenderer`
2. 单向碰撞由 `EdgeCollider2D + PlatformEffector2D` 提供
3. 不同宽度主要通过整体 `Transform.localScale` 拉伸实现

这种做法适合快速搭建，但存在以下问题：

1. 平台视觉会被整体横向拉伸，不能利用 `Assets/Images/OneWayPlatform.png` 中已存在的 `left / middle / right` 分段结构
2. 视觉宽度和单向碰撞顶边长度容易维护不一致
3. 后续如果需要大量复用不同宽度的平台，继续依赖手工缩放会增加关卡搭建和维护成本
4. 现有 `OneWayPlatform.prefab` 已被项目中的多个场景和编辑器脚本使用，直接改造旧 prefab 会带来兼容风险

本次需求希望参考当前已经实现的 `VariableHeightLadder.prefab` 机制，新建一个平行的 `VariableWidthOneWayPlatform.prefab`，使单向平台宽度通过分段拼接生成，而不是通过整图横向拉伸生成。

## 目标

1. 新增一个可复用的 `VariableWidthOneWayPlatform.prefab`
2. 平台视觉基于 `Left / Middle / Right` 三段资源拼接生成，而不是横向拉伸整张图
3. 平台的 `EdgeCollider2D` 顶边长度与最终视觉宽度保持一致
4. 保持现有单向平台从下方可穿过、从上方可承接的规则不变
5. 让关卡搭建时可以在 Inspector 中直接配置宽度，并在编辑器内即时刷新
6. 不破坏现有 `OneWayPlatform.prefab` 的使用方式

## 核心规则

1. 平台宽度单位按“段数”定义，而不是按任意浮点横向缩放定义
2. 宽度参数为整数
3. 最小宽度固定为 `2`
4. 当宽度为 `2` 时，生成 `Left + Right`
5. 当宽度大于 `2` 时，生成 `Left + N个Middle + Right`
6. `Middle` 必须支持横向重复拼接
7. `Left` 和 `Right` 必须保持完整，不参与横向拉伸
8. 平台的单向碰撞行为保持现状，不因变宽而改变 `PlatformEffector2D` 的语义
9. `VariableWidthOneWayPlatform.prefab` 不应继续把 `transform.localScale.x` 作为主要宽度控制手段
10. 旧 `OneWayPlatform.prefab` 保持现状，作为兼容旧内容的原有 prefab 保留

## 功能说明

### 1. 输入资源

脚本应基于一套单向平台分段资源工作，参考来源为：

`Assets/Images/OneWayPlatform.png`

默认假设这张图片内包含以下三段可切分内容：

1. `Left`
2. `Middle`
3. `Right`

资源要求如下：

1. 三段应在视觉上保持统一顶边基线
2. `Middle` 适合横向重复拼接
3. `Left` 与 `Right` 分别保留左右端完整装饰结构
4. 拼接后不应出现明显断层、拉伸失真或顶边错位
5. 平台底部吊坠或装饰结构应与拼接节奏保持一致，不出现明显重叠或跳变

### 2. 宽度规则

1. 宽度参数为整数
2. 最小值为 `2`
3. 当输入宽度小于 `2` 时，应自动钳制到 `2`，或明确报错
4. 当宽度等于 `2` 时，生成 `Left + Right`
5. 当宽度大于 `2` 时，生成 `Left + N个Middle + Right`
6. 平台最终宽度应由分段数量决定，而不是通过整体横向拉伸决定

### 3. Prefab 结构

本次需求建议新建一个平行的可变宽度平台 prefab：

`Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab`

生成后的 prefab 至少包括：

1. 根节点
2. `Rigidbody2D`
3. `PlatformEffector2D`
4. `EdgeCollider2D`
5. 一个专门承载拼接视觉的子节点，例如 `VisualRoot`
6. 一个挂在根节点上的平台生成组件，例如 `VariableWidthOneWayPlatform`

`VisualRoot` 下由脚本动态生成：

1. `Left`
2. 若干 `Middle`
3. `Right`

### 4. 编辑器使用方式

脚本至少应支持以下使用方式中的一种，并优先支持编辑器内即时刷新：

1. 作为组件挂在 `VariableWidthOneWayPlatform.prefab` 根节点上，通过 Inspector 输入宽度自动生成
2. 作为编辑器工具，在编辑模式下一键重建平台视觉与碰撞
3. 提供手动入口，例如 `Rebuild Platform`

建议实现口径与 `VariableHeightLadder` 保持一致：

1. 编辑器下修改参数后自动重建
2. 动态清空并重建 `VisualRoot`
3. 自动同步碰撞体与视觉宽度

### 5. 碰撞与单向通行规则

平台变宽后，碰撞与通行应满足：

1. `EdgeCollider2D` 的左右端点应与最终视觉顶边宽度一致
2. `EdgeCollider2D` 顶边位置应与平台可站立的视觉上表面对齐
3. `PlatformEffector2D` 继续作为单向平台机制的核心组件
4. 玩家从下方跳起时仍可穿过平台
5. 玩家从上方落下时仍会被平台正常承接
6. 玩家在平台上行走时不应出现边缘承接错误或长度不足问题

### 6. 与现有 prefab 的关系

本次需求采用新建平行 prefab 的策略，因此应满足：

1. 现有 `Assets/Common/Prefabs/Environment/OneWayPlatform.prefab` 保持不变
2. 新增 `Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab`
3. 旧场景和旧编辑器构建脚本不要求自动迁移
4. 新功能优先服务后续新增关卡内容或明确选择新 prefab 的场景
5. 若未来需要替换旧 prefab，应作为后续单独需求处理，而不是本次需求的默认范围

## 成功判定标准

1. 项目中存在一个新的 `VariableWidthOneWayPlatform.prefab`
2. 输入宽度 `2` 时，可生成最小可用平台
3. 输入更大整数时，可正确重复 `Middle` 并生成更宽的平台
4. 平台视觉不再依赖整图横向拉伸
5. `EdgeCollider2D` 顶边长度与最终视觉宽度一致
6. 单向平台从下穿过、从上承接的既有规则保持正确
7. 多种宽度下都不会出现明显错位、断层、碰撞过短或过长的问题
8. 现有 `OneWayPlatform.prefab` 的使用方式保持不受影响

## 实现范围

本需求预期影响范围包括：

1. `OneWayPlatform.png` 的切分方式
2. 新 `VariableWidthOneWayPlatform.prefab` 的结构设计
3. 单向平台宽度生成脚本或编辑器工具
4. `EdgeCollider2D` 与 `PlatformEffector2D` 的宽度同步逻辑
5. 用于验证不同宽度平台的测试场景或测试对象

## 非目标

1. 不重做整个单向平台系统
2. 不改变 `PlatformEffector2D` 的基础机制语义
3. 不要求本次加入运行时动态生成平台的玩法能力
4. 不要求本次同时处理移动平台、云平台或实心平台的可变宽度生成
5. 不要求本次重做玩家与单向平台的交互规则
6. 不要求本次自动迁移所有旧场景中的 `OneWayPlatform.prefab`
7. 不要求本次删除或替换旧 `OneWayPlatform.prefab`

## 建议验证用例

1. 生成宽度为 `2` 的平台，确认显示和单向碰撞都正确
2. 生成宽度为 `3` 的平台，确认 `Left + Middle + Right` 拼接正确
3. 生成宽度为 `5` 的平台，确认 `Middle` 重复后仍无断层
4. 玩家从下方跳向不同宽度平台，确认都可穿过
5. 玩家从上方落到不同宽度平台，确认都可正常承接
6. 玩家在不同宽度平台上左右移动，确认碰撞边界与视觉边界一致
7. 检查旧 `OneWayPlatform.prefab` 在现有场景中的行为，确认未受本次新增 prefab 影响

## 目录建议

1. 需求文档：
   `Docs/PRD/`
2. 主要实现脚本：
   `Assets/Common/Scripts/Environment/`
3. 新平台 prefab：
   `Assets/Common/Prefabs/Environment/VariableWidthOneWayPlatform.prefab`
4. 参考图片资源：
   `Assets/Images/OneWayPlatform.png`

## 当前默认假设

1. 宽度参数使用整数段数定义
2. 最小宽度为 `2`
3. `OneWayPlatform.png` 中的 `Middle` 可以稳定横向重复
4. 本次需求优先新建平行 prefab，而不是改造旧 prefab
5. 编辑器下配置并即时刷新是首选使用方式
6. 旧 `OneWayPlatform.prefab` 保持兼容用途，不参与本次功能升级
