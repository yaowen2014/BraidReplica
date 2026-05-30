# KC010 可变高度梯子生成脚本执行计划

## 目标

基于 `KC010_VariableHeightLadderGenerator` PRD，实现一个可复用的可变高度梯子生成能力，使项目可以基于统一梯子资源生成不同高度的梯子对象，并保证视觉、碰撞体和攀爬区域同步正确。

## 实施范围

本次执行计划覆盖以下内容：

1. 梯子资源方案确定
2. 可变高度梯子 prefab 结构设计
3. 梯子生成脚本实现
4. 碰撞体与 `ClimbableZone` 同步逻辑
5. 测试场景或测试对象验证

## 实施阶段

### 阶段 1：资源准备与导入规范确定

目标：明确梯子图像资源的组织方式，避免后续脚本依赖不稳定。

执行内容：

1. 确定梯子使用分段拼接，而不是整图拉伸
2. 资源最少拆分为以下三段：
   1. `Bottom`
   2. `Middle`
   3. `Top`
3. 资源使用透明 PNG
4. 三段资源保持统一宽度与对齐基线
5. 若为像素风素材，统一导入配置：
   1. `Filter Mode = Point`
   2. 关闭压缩
   3. 关闭 Mipmap

阶段产出：

- 一套可用于拼接的梯子分段图片资源

### 阶段 2：Prefab 结构设计

目标：建立一个比现有固定高度 `Ladder.prefab` 更适合可变高度生成的新结构。

执行内容：

1. 新建一个新的梯子 prefab，建议命名为 `VariableHeightLadder.prefab`
2. 不直接覆盖旧 `Ladder.prefab`
3. prefab 根节点保留：
   1. `BoxCollider2D`
   2. `ClimbableZone`
4. 新增一个专门用于拼接视觉的子节点，例如 `VisualRoot`
5. `VisualRoot` 下由脚本动态生成：
   1. `Bottom`
   2. 若干 `Middle`
   3. `Top`

阶段产出：

- 一个新的可变高度梯子 prefab 基础结构

### 阶段 3：梯子生成脚本实现

目标：让梯子高度通过整数参数控制，并在编辑器内即时生成。

执行内容：

1. 在 `Assets/Common/Scripts/Environment/` 新增梯子生成脚本
2. 建议采用组件式方案，直接挂在 `VariableHeightLadder.prefab` 根节点
3. 在 Inspector 中暴露核心参数：
   1. `height`
   2. `bottomSprite`
   3. `middleSprite`
   4. `topSprite`
4. 规则如下：
   1. `height < 2` 时钳制到 `2`
   2. `height == 2` 时生成 `Bottom + Top`
   3. `height > 2` 时生成 `Bottom + N个Middle + Top`
5. 在编辑器修改高度后自动重建视觉结构
6. 若有需要，可增加手动按钮 `Rebuild Ladder`

阶段产出：

- 可复用的梯子生成脚本

### 阶段 4：碰撞与攀爬区域同步

目标：确保任意高度梯子都能正常被玩家攀爬。

执行内容：

1. 根据最终视觉高度自动计算总高度
2. 更新根节点 `BoxCollider2D` 的：
   1. `size`
   2. `offset`
3. 继续复用现有 `ClimbableZone`
4. 确保 `ClimbableZone` 对应的触发区高度与梯子一致
5. 验证玩家在不同高度梯子上的：
   1. 进入攀爬
   2. 持续攀爬
   3. 顶部离开

阶段产出：

- 高度与视觉一致的碰撞区和攀爬区

### 阶段 5：测试验证

目标：确认视觉拼接、碰撞和攀爬逻辑在多个高度下都可用。

执行内容：

1. 至少验证以下高度：
   1. `2`
   2. `3`
   3. `5`
   4. 更高样例
2. 检查视觉问题：
   1. 顶部和底部是否完整
   2. 中段是否正确重复
   3. 是否存在错位、断层、拉伸
3. 检查功能问题：
   1. 玩家是否能进入梯子
   2. 是否能稳定上下攀爬
   3. 是否能从顶部正常离开
4. 检查大高度时是否出现碰撞区与视觉不一致的问题

阶段产出：

- 通过验证的可变高度梯子方案

## 需要准备的资源

### 必需资源

建议优先准备以下三张透明 PNG：

1. `ladder_bottom.png`
2. `ladder_middle.png`
3. `ladder_top.png`

建议目录：

- `Assets/Images/Environment/Ladders/ladder_bottom.png`
- `Assets/Images/Environment/Ladders/ladder_middle.png`
- `Assets/Images/Environment/Ladders/ladder_top.png`

### 资源要求

1. 背景必须透明
2. 三段宽度一致
3. 左右立柱严格对齐
4. 中段适合纵向重复拼接
5. 顶段和底段各自完整，不依赖额外拉伸

### 可选资源

1. 一张标注过切分区域的参考图
2. 一份单独的测试梯子样式图
3. 若要支持不同主题，可额外准备多套梯子皮肤资源

## 建议实现策略

本次建议采用以下口径：

1. 新增 `VariableHeightLadder.prefab`
2. 新增组件式生成脚本
3. 不覆盖旧 `Ladder.prefab`
4. 使用 `top / middle / bottom` 三段透明 PNG
5. 优先支持编辑器下配置与生成，不强制要求运行时动态生成

## 风险点

1. 如果资源没有严格对齐，中段重复后容易出现接缝
2. 如果继续沿用单一 `SpriteRenderer` 拉伸方案，会导致视觉失真
3. 若碰撞区更新依赖手工维护，容易出现高度变化后功能失效
4. 若后续需要多套主题梯子，脚本应避免和单一素材路径强绑定

## 完成判定

完成本计划后，应满足：

1. 项目中存在一个可复用的可变高度梯子生成脚本
2. 项目中存在一个新的可变高度梯子 prefab
3. 高度 `2`、`3`、`5` 及更高样例均可生成
4. 玩家在不同高度梯子上能正常攀爬
5. 梯子视觉、碰撞体和 `ClimbableZone` 同步一致
