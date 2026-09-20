# KC040 Physics2D Collision Lab PRD

## 1. 需求背景

需要新增一个独立的 KnowledgeCheck 场景，用于专门观察和验证 Unity 2D 物理引擎中球体碰撞的实际表现。

本次实验的重点不是验证严格理论公式，而是观察 Unity 2D 在实际项目环境下，对以下因素的处理结果：

1. 正面碰撞与斜向碰撞时的反弹方向
2. 质量 `Mass` 对速度分配的影响
3. 反弹系数 `Bounciness` 对碰撞结果的影响
4. 摩擦 `Friction` 和旋转对碰撞行为的影响
5. 高速运动时的穿透、漏碰撞和反弹异常
6. `Collision Detection Mode` 和 `Fixed Timestep` 对稳定性的影响

## 2. 目标

新增一个独立的 2D 物理碰撞实验 KnowledgeCheck，提供最小实验场景、局部资源、自定义日志脚本和实验驱动能力，用于重复执行球撞墙、球撞球、斜碰、高速碰撞和参数对比实验。

## 3. 命名与目录要求

建议新建目录：

`Assets/KnowledgeChecks/Checks/KC040_Physics2D_CollisionLab/`

本次实验相关资源都必须放在该文件夹内，不散落到公共目录。至少包含：

1. `Scenes/`
2. `Scripts/`
3. `Prefabs/`
4. `Materials/`
5. `Editor/`
6. 可选的 `README.md` 或实验说明文档

本次实验不依赖玩家、关卡、敌人或其他已有玩法资源，尽量保持自包含。

## 4. 场景需求

新增一个专门的实验场景，名称建议为：

`KC040_Physics2D_CollisionLab.unity`

场景内仅保留最小实验对象：

1. `Ball_A`
2. `Ball_B`
3. `Wall`
4. `Main Camera`
5. `TestRunner`

说明：

1. `Wall` 需要支持竖直墙和斜面墙两种实验用途
2. `TestRunner` 用于重置参数、启动实验和记录数据
3. 场景中不引入与本次碰撞实验无关的系统

## 5. 实验对象要求

### 5.1 Ball_A / Ball_B

两个球都应具备：

1. `Rigidbody2D`
2. `CircleCollider2D`
3. `PhysicsMaterial2D`
4. `CollisionProbe2D`

推荐默认参数：

1. `Gravity Scale = 0`
2. `Linear Damping = 0`
3. `Angular Damping = 0`
4. `Collision Detection = Continuous`
5. `Interpolation = None`
6. 第一阶段默认 `Freeze Rotation Z = true`
7. `Friction = 0`
8. `Bounciness = 1`

### 5.2 Wall

墙体用于球撞墙实验，至少支持：

1. `BoxCollider2D`
2. 竖直墙
3. 45 度斜面墙

可用静态碰撞体实现，不要求复杂视觉资源。

## 6. 脚本与功能需求

### 6.1 CollisionProbe2D

需要新增局部脚本 `CollisionProbe2D`，挂在两个球上。

作用：

1. 记录碰撞发生时的接触信息
2. 记录碰撞前后速度
3. 记录角速度
4. 记录接触点、法线、相对速度、接触数量

至少应输出以下数据：

1. `Ball_A / Ball_B` 的碰撞前速度
2. `Ball_A / Ball_B` 的碰撞后速度
3. `Ball_A / Ball_B` 的角速度
4. `Contact Point`
5. `Contact Normal`
6. `Relative Velocity`
7. `Contact Count`

### 6.2 TestRunner2D

需要新增局部脚本 `TestRunner2D`，挂在 `TestRunner` 对象上。

首版建议支持以下能力：

1. 重置 `Ball_A` 和 `Ball_B` 的位置
2. 设置 `Ball_A` 和 `Ball_B` 的初速度
3. 设置 `Ball_A` 和 `Ball_B` 的质量
4. 设置 `PhysicsMaterial2D` 的 `Bounciness`
5. 设置 `PhysicsMaterial2D` 的 `Friction`
6. 设置是否 `Freeze Rotation`
7. 设置 `Collision Detection Mode`
8. 自动开始一次实验
9. 实验结束后可重置场景状态
10. 自动记录当前实验编号和关键参数

说明：

1. `Fixed Timestep` 是项目级设置，不属于场景局部资源
2. 本次 KnowledgeCheck 不要求把 `Fixed Timestep` 做成场景内独立配置
3. 但 `TestRunner2D` 或日志中应能记录当前运行时的 `Time.fixedDeltaTime`

## 7. 实验范围

本次场景至少要支持以下实验类型。

### 7.1 实验一：球撞墙

1. 水平撞竖直墙
2. 斜向撞竖直墙
3. 撞 45 度斜面

目标：

1. 理解碰撞法线
2. 理解法线方向反弹
3. 区分法线速度和切线速度

### 7.2 实验二：两个球一维正碰

1. 等质量，A 撞静止 B
2. 等质量，对向相撞
3. 等质量，追尾碰撞

目标：

1. 观察速度交换
2. 观察相对速度的影响
3. 观察追尾时的速度传递

### 7.3 实验三：不同质量正碰

1. 轻球撞重球
2. 重球撞轻球

目标：

1. 观察 `Mass` 对碰撞结果的影响
2. 理解轻重球在 Unity 中的实际速度分配表现

### 7.4 实验四：斜向碰撞

1. 无摩擦斜碰
2. 更明显的擦边碰撞

目标：

1. 观察 `Contact Normal`
2. 观察速度沿法线方向重新分配
3. 验证不是简单的 X/Y 轴反向

### 7.5 实验五：Bounciness 对比

固定其他条件，至少测试：

1. `0`
2. `0.3`
3. `0.5`
4. `0.9`
5. `1`

目标：

1. 观察速度损失
2. 观察反弹程度变化

### 7.6 实验六：Friction 和旋转

固定斜碰条件，至少测试：

1. `0`
2. `0.3`
3. `0.7`
4. `1`

要求：

1. 关闭 `Freeze Rotation`
2. 重点观察角速度和旋转表现

### 7.7 实验七：高速碰撞与穿透

至少测试速度：

1. `(10, 0)`
2. `(30, 0)`
3. `(80, 0)`
4. `(150, 0)`

并对比：

1. `Collision Detection = Discrete`
2. `Collision Detection = Continuous`

目标：

1. 观察穿透
2. 观察漏碰撞
3. 观察高速反弹异常

### 7.8 实验八：Fixed Timestep 对稳定性的影响

至少记录和对比：

1. `0.02`
2. `0.01`
3. `0.005`
4. `0.033`

说明：

1. 该项以实验说明和日志记录为主
2. `Fixed Timestep` 的实际修改仍通过 Unity 项目设置完成
3. 场景和测试脚本需支持记录当前值并用于结果分析

## 8. 推荐实验矩阵

场景和 `TestRunner2D` 至少应支持覆盖以下 13 个推荐实验矩阵用例：

1. 球撞墙
2. 斜撞墙
3. 等质量正碰
4. 等质量对撞
5. 等质量追尾
6. 轻撞重
7. 重撞轻
8. 斜向碰撞
9. 非弹性碰撞
10. 中等反弹
11. 斜碰加摩擦
12. 高速碰撞
13. 极高速碰撞

## 9. 数据记录要求

每次实验建议至少记录：

1. 测试编号
2. 测试名称
3. 当前 `Fixed Timestep`
4. 当前 `Collision Detection Mode`
5. `Ball_A` 质量
6. `Ball_B` 质量
7. `Ball_A` 碰撞前速度
8. `Ball_B` 碰撞前速度
9. `Ball_A` 碰撞后速度
10. `Ball_B` 碰撞后速度
11. `Ball_A` 角速度
12. `Ball_B` 角速度
13. `Bounciness`
14. `Friction`
15. `Contact Point`
16. `Contact Normal`
17. `Relative Velocity`
18. `Contact Count`

首版至少要求输出到 Console。
CSV 导出可以作为增强能力，但不是本次首要必做项。

## 10. 结果记录模板

建议在该 KnowledgeCheck 文件夹内附带一个实验记录模板，便于每次实验按统一格式记录：

1. 测试编号
2. 测试名称
3. 参数
4. 观察结果
5. 是否符合预期
6. 结论

## 11. 非目标

本次不处理以下内容：

1. 不做完整游戏玩法
2. 不接入玩家控制器
3. 不接入时间回溯
4. 不引入复杂关卡资源
5. 不把碰撞结果做成正式战斗手感
6. 不保证 Unity 结果完全符合理论弹性碰撞公式
7. 不把 `Fixed Timestep` 改造成场景局部资源

## 12. 交付物

本次应交付：

1. 1 个新的 KnowledgeCheck 场景
2. 2 个实验球 prefab 或场景对象
3. 1 个墙体实验对象
4. 1 个 `CollisionProbe2D` 局部脚本
5. 1 个 `TestRunner2D` 局部脚本
6. 相关 `PhysicsMaterial2D` 资源
7. 全部资源均放在 `KC040_Physics2D_CollisionLab` 文件夹内
8. 可选的实验说明或记录模板文件

## 13. 验收标准

1. 可以打开独立的 `KC040` 实验场景。
2. 场景内只包含本次实验需要的最小对象。
3. `Ball_A` 和 `Ball_B` 能按给定参数进行碰撞实验。
4. 能完成球撞墙、球撞球、斜碰、高速碰撞等基础实验。
5. 能切换质量、速度、摩擦、反弹系数、旋转锁定和碰撞检测模式。
6. 碰撞时能输出接触法线、碰撞前后速度和角速度等关键数据。
7. 本次实验资源不散落到公共目录，全部收敛在该 KnowledgeCheck 文件夹内。
8. `Fixed Timestep` 虽然是全局设置，但实验流程和日志能够记录当前值。
9. 该场景可用于后续继续扩展自动化实验矩阵。
