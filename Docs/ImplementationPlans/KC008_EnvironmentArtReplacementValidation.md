# KC008 Environment Art Replacement Validation Implementation Plan

## 目标

基于 `Docs/PRD/KC008_EnvironmentArtReplacementValidation.md` 创建一个新的美术替换验证场景，用于集中展示梯子、篱笆、单向平台、固定障碍等场景几何对象在替换为正式美术素材后的视觉效果，并确认现有交互和碰撞逻辑不被破坏。

## 执行步骤

### 1. 新建 `KC008` 专用验证目录和场景

创建新的检查点目录，并新增验证场景：

1. `Assets/KnowledgeChecks/Checks/KC008_EnvironmentArtReplacementValidation/Scenes/KC008_EnvironmentArtReplacementValidation.unity`

场景中至少放入：

1. `Main Camera`
2. `Player`
3. `Ladder`
4. `Fence`
5. `OneWayPlatform`
6. `SolidObstacle`

该场景的目标是集中观察美术替换效果，不引入额外复杂玩法。

### 2. 复用现有环境几何能力

本次优先复用现有 Common 下的场景几何 Prefab，而不是重做对象结构。

建议直接使用：

1. `Assets/Common/Prefabs/Environment/Ladder.prefab`
2. `Assets/Common/Prefabs/Environment/Fence.prefab`
3. `Assets/Common/Prefabs/Environment/OneWayPlatform.prefab`
4. `Assets/Common/Prefabs/Environment/SolidObstacle.prefab`

这样可以保证：

1. 美术替换验证直接建立在现有功能对象之上
2. 验证结果更接近真实项目使用方式

### 3. 为美术替换预留清晰的展示布局

场景布局应尽量清楚地展示四类对象的视觉效果和实际交互效果。

建议：

1. 梯子单独放在一段可上下移动的位置
2. 篱笆单独放在一块可横纵移动验证的位置
3. 单向平台放在玩家可从下方跳上去的位置
4. 固定障碍放在玩家可明确撞击和站立的位置

目标是让每类对象既能看清，也能立即验证交互。

### 4. 支持手动替换美术素材

本次美术资源由你手动准备和替换，因此实现上需要保证替换过程尽量简单。

要求：

1. 对象当前视觉节点应可直接替换 Sprite 或对应显示资源
2. 替换后不要求改动底层脚本
3. 如某类对象当前视觉结构不利于替换，应做最小化调整，让后续替换更直接

本次重点不是自动化替换流程，而是让场景具备稳定的“手工换图后即可观察效果”的条件。

### 5. 保持功能逻辑与碰撞逻辑不变

美术替换只能影响显示，不应破坏现有能力。

验证重点：

1. 梯子替换贴图后仍能正常攀爬
2. 篱笆替换贴图后仍能正常进入对应移动状态
3. 单向平台替换贴图后仍保持正确的上下穿透规则
4. 固定障碍替换贴图后仍保持标准实体阻挡

必要时允许视觉和碰撞不完全重合，但应保持基本一致且玩法正确。

### 6. 做 `KC008` 专用视觉与交互验证

完成场景后，按 PRD 做一轮专项验证，重点覆盖：

1. 四类对象替换素材后在游戏视角下显示是否自然
2. 是否存在明显错位、拉伸、缩放异常
3. 是否存在渲染层级错误或遮挡关系异常
4. 玩家与四类对象交互时，原有功能是否保持正确

## 边界说明

1. 本次需求重点是验证美术替换效果，不重做环境对象底层玩法逻辑
2. 本次不引入统一素材管理系统或批量替换工具
3. 本次不要求解决所有视觉与碰撞完全一致的问题
4. 本次不要求统一整个项目所有场景的最终美术风格
5. 若需要为某类对象补充更适合替换的视觉节点结构，优先做最小范围调整，不扩散到无关系统
