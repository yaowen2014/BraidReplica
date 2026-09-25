# 时间减速环（Braid World6 风格）实现方案

> 状态：设计讨论结论，**尚未在项目中实现**，也还没有对应的 Issue 或 KC 编号。
> 记录时间：2026-09-22。
> 本文只沉淀方案与结论，落地时按 `Assets/KnowledgeChecks/` 的目录体系建立原型场景，并按 `validation-principles.md` 补 README。

## 一、背景与目标

要实现 Braid World6 那类"环内时间变慢"的玩法：场景中放置一个圆环，环内的时间流逝速度随位置变化，环边缘正常、环中心最慢。被减速的不只是位移，而是**整套时间**：动画播放、重力加速度、速度产生的位移、冷却与开火间隔等一切按时间推进的东西。

目标形态：

1. 环是一个可放置的场景元素，参数化的半径与减速强度
2. 环内对象的世界时间流速低于环外，且随位置连续变化
3. 环本身不写任何运动状态，只是被查询的场
4. 与现有回溯系统共存，不破坏逐帧时间轴
5. 先在 KnowledgeCheck 里做玩法原型，验证数学与手感后再决定是否推进到共享控制器

## 二、参数与语义

以半径 `R = 1` 单位、环边缘减速 0%、环中心减速 90% 为例，定义**时间系数** `f`：

```
f = 1 - 减速百分比
```

| 位置 | 减速 | 时间系数 f | 含义 |
| --- | --- | --- | --- |
| 环边缘 r = R | 0% | 1.0 | 正常 |
| 环中心 r = 0 | 90% | 0.1 | 十倍慢 |

线性曲线为：

```
f(r) = 0.1 + 0.9 · (r / R)
```

语义上一律用 `f` 表达，不要用"减速百分比"参与运算。所有公式都是乘性的，用百分比会出现 `1 - x` 的反复换算，容易在代码里写反方向。

## 三、核心模型：局部时钟场

### 3.1 不变量

减速不是"给物体乘一个 0.1"，而是**每个受影响实体拥有自己的时钟**。设物体所在位置的时间系数为 `f(x)`，则该物体沿路径累积的固有时间为：

```
dτ = f(x) · dt          // τ 是该实体自己的时间
dx = v · f(x) · dt      // v 是实体自己的速度（固有速度）
dv = (g + a_input) · f(x) · dt
```

三条式子必须同时成立。只缩放位移、不缩放加速度，会让重力弧线变形；只缩放物理、不缩放动画，会出现"动得慢但动画正常"的割裂感。

### 3.2 为什么"1 帧变 10 帧"只在系数恒定时成立

"减速 90% ⇒ 原先 1 帧达成的改变变成 10 帧"这个说法在 `f` 为常数时完全正确，等价于 `Δτ = f · Δt`。

但本方案的 `f` 随位置变化，所以正确的形式是**积分**：

```
τ(t) = ∫ f(x(t)) dt
```

实现上就是"每帧取当前位置的 f，累加到自己的时钟上"。任何把 `f` 当常量缓存起来的写法，在物体穿越环边界时都会出错。

## 四、减速曲线与体感

中心 90% 是**峰值**，不是玩家实际感受到的强度。按线性曲线 `f(r) = 0.1 + 0.9r`：

| 统计口径 | 平均值 | 等效减速 |
| --- | --- | --- |
| 沿半径走一趟（径向平均） | f ≈ 0.55 | 45% |
| 按环的面积加权 | f ≈ 0.70 | **30%** |

半径 1 个单位、角色速度 8~10 单位/秒时，整趟穿越只有零点几秒。也就是说按当前参数，体感更接近"路过时轻微一顿"，而不是"时间慢十倍"。

由此得到两条曲线设计结论：

1. **中心要留平台段。** 想让玩家明显感到慢，曲线应在中心保留一段低值区（例如 `r < 0.7R` 恒为 0.1），再用 smoothstep 升到 1，而不是从头线性升到边缘。
2. **边缘不要留折点。** 线性曲线在 `r = R` 处导数不连续，跨界时加速度会跳一下，读起来像"被拽了一把"。边缘段改用平滑过渡。

## 五、架构：环是只读的查询服务

`ENGINEERING_RULES.md` 的 `Movement Authority Rule` 要求每个物体的位置、旋转、速度、物理状态在任一时刻只有一个写入者。环**不能**去改 Transform 或 Rigidbody，它只回答"这个坐标处的时间系数是多少"。

```
ITimeField.GetFactor(Vector2 worldPos) → float      // 1 = 正常，0.1 = 慢十倍
TimeDilationRegistry.GetFactor(pos)                 // 多环时取 min（最慢者胜）
LocalClock { Factor, FixedDelta, Refresh(pos) }     // 每个受影响实体一个
```

实现要求：

1. `LocalClock.Refresh` 必须在每个 `FixedUpdate` **开头**、任何游戏逻辑之前完成。用一个 `[DefaultExecutionOrder(-1000)]` 的统一刷新系统保证顺序，否则本帧用的是上一帧位置算出的系数，跨界会有一帧延迟。
2. 多环重叠取 `min(factor)`（最慢的说了算）。比相乘可预测，也不会叠出死区；相乘作为备选登记在待决策项里。
3. 场参数是纯函数（位置 + 静态配置），不引入时序依赖，这样回溯时可以直接重算。

## 六、Rigidbody2D 接入：每帧一除一乘

### 6.1 帧内时序

Unity 的时序是：所有 `FixedUpdate` 跑完 → 引擎做物理积分 → 接触回调。引擎积分只用刚体里的值，只认 `x += v · dt`。因此转换边界天然只有两处：

```
FixedUpdate 开始   ← 刚体里是上一帧引擎留下的坐标速度
  ① 取出：v_proper = body.linearVelocity / f_last
  ② 跑逻辑：输入、加速、跳跃、冷却…… 全部在固有时间里
  ③ 放回：body.linearVelocity = v_proper * f_now
引擎积分             ← 用这个坐标速度做 x += v · dt
```

核心不变量：

> **刚体里存的永远是坐标速度 `v_coord = v_proper · f`；游戏逻辑手里拿的永远是固有速度 `v_proper`。**

因为区间内刚体里放的就是固有速度，`PlayerController` 内部那些 `body.linearVelocity` 的读写**不需要改动**，它们自然落在固有单位上。这也是为什么转换点只有两个，而不是散落各处。

### 6.2 为什么必须成对

只做一次乘法：

```
v *= f     // 每帧
```

速度变成 `v₀ · fⁿ`。`f = 0.1` 时第 10 帧只剩 1e-10——物体进环后不是慢十倍，而是**当场定住**，重力同理连带停止加速。只除不乘则指数发散，物体从环里弹射出去。

一乘一除因为成对，在 `f` 不变时恰好抵消：`(v · f) / f = v`，不产生任何漂移。这就是"进出各一次"的全部理由。

### 6.3 为什么除的是 f_last、乘的是 f_now

物体在一步之内会移动，位置变了系数就变了。所以每帧有两个系数值：

- `f_last`：上一帧"放回"时用的值。**除法必须用它**，否则会凭空多出一个 `f_now / f_last` 的速度变化。
- `f_now`：物体当前坐标处的值。

用错的表现是：物体穿越边界时固有速度发生与梯度成正比的跳变，在环边缘表现为"被推了一把"或"被拽了一下"。用对了则固有速度严格守恒，坐标速度随 f 连续变化，即是"进糖浆"的手感。

代价是 `f_last` **必须存成状态**，它不是可以现算的中间量。

### 6.4 代码骨架

```csharp
sealed class DilatedBody
{
    Rigidbody2D body;
    float baseGravityScale;
    float factorOfLastWrite = 1f;   // 关键状态
    float pendingFactor = 1f;

    // 在移动逻辑之前调用
    public void BeginStep()
    {
        var fNow = TimeDilationRegistry.GetFactor(body.position);
        body.linearVelocity /= factorOfLastWrite;   // 取出：坐标 → 固有
        body.gravityScale = baseGravityScale * fNow;
        pendingFactor = fNow;
    }

    // 在移动逻辑结束、返回引擎之前调用
    public void EndStep()
    {
        body.linearVelocity *= pendingFactor;       // 放回：固有 → 坐标
        factorOfLastWrite = pendingFactor;
        ProperVelocity = body.linearVelocity / pendingFactor;  // 供区间外读者使用
    }
}
```

`gravityScale = base · f` 与速度是同一件事的两面：引擎在步内施加 `Δv_coord = g · base · f · dt`，下一帧除以同一个 f，得到 `Δv_proper = g · base · dt`。重力在固有时间里正常累积，物体走同一条抛物线，只是世界时间里更慢。

### 6.5 四点注意事项

1. **转换点只放在移动权威组件里。** 每个物体的往返由它自己的移动权威执行，例如 `PlayerController.FixedUpdate` 首尾各一次。区间外的读者（`Update` 里的动画驱动、HUD、调试显示）看到的是坐标单位，需要给它们暴露缓存的 `ProperVelocity`，不要让它们直接读刚体。
2. **不要在 `Update` 里做这个往返。** 它必须夹住物理步，也就是必须活在 `FixedUpdate` 里。
3. **回溯恢复之后重同步 `factorOfLastWrite`。** 倒带是直接写回位置的，`f_last` 还停在被覆盖前的值，下一帧除法会用错系数，表现为恢复瞬间一次速度突跳。恢复路径里补 `factorOfLastWrite = GetFactor(restoredPosition)`。
4. **给 f 设下限。** 除法分母是 f，若将来把中心减速提到 100%，就是除以零。夹在 `Mathf.Max(f, 0.01f)` 之类。

### 6.6 数值走查

`dt = 0.02`，固有速度恒为 8，无重力，从边缘走到中心：

| 帧 | 位置处 f | 取出（÷ f_last） | 放回（× f_now） | 刚体坐标速度 | 本帧位移 |
| --- | --- | --- | --- | --- | --- |
| 1 | 0.95 | 8 / 1 = 8 | 8 × 0.95 | 7.60 | 0.152 |
| 2 | 0.90 | 7.60 / 0.95 = 8 | 8 × 0.90 | 7.20 | 0.144 |
| 3 | 0.60 | 7.20 / 0.90 = 8 | 8 × 0.60 | 4.80 | 0.096 |
| 4 | 0.10 | 4.80 / 0.60 = 8 | 8 × 0.10 | 0.80 | 0.016 |

固有速度每帧精确回到 8，说明往返自洽；刚体速度从 7.6 平滑滑到 0.8，最后一段位移正好是最初的十分之一。

## 七、为什么不废弃 Rigidbody2D 模拟

### 7.1 simulated = false 的实际代价

把 body 的 `simulated` 设为 false，它不是"变成 kinematic"，而是**从物理世界里彻底消失**：

1. 不受重力、不被积分
2. 不参与碰撞检测与响应
3. 不产生 contacts，`OnCollisionEnter2D` / `OnTriggerEnter2D` / `GetContacts` 全部失效
4. `Physics2D.Raycast` / `OverlapBox` 之类的查询也看不到它
5. 不参与 effector、joint

要找回碰撞只能自己在每个物理步做 cast/overlap 并自己解穿透，等于把角色控制器重写成 cast-based 那一套。

本仓库的直接证据：`PlayerController` 的地面与坡面判定依赖 contacts，`GetContacts` 出现在四个地方，另有一个 `Physics2D.OverlapBox` 在 1350 行。`simulated` 一旦常关，落地判定、坡面判定、单向平台穿行判定会全部返回"没有接触"。

另外，`simulated` 在当前项目里不是随手可切的开关：`RewindStateChannels` 把它当**回溯通道状态**记录，它承担的是"回溯期间物理让位给时间控制"的所有权交接语义（`manager.IsTimeControlActive`）。改成永久 false 等于同时改掉回溯的所有权模型，并且 `Movement Authority Rule` 明确要求"不要在逐帧回溯/重放应用代码里把 `body.simulated` 打开"。

结论：**时间减速不需要接管积分，只有需要"不同步长"时才需要。**

### 7.2 三条路线对比

| 方案 | 碰撞 | 现有控制器 | 适用判断 |
| --- | --- | --- | --- |
| Dynamic + 速度/重力按 f 换算 | 完全保留 | 改动集中在读写速度的入口 | **推荐**，满足 Movement Authority |
| `bodyType = Kinematic` | 保留接触（可开 `useFullKinematicContacts` 让 kinematic-vs-kinematic/static 也上报），能挡住动态物体，但**不会自动解算响应**，穿透要自己处理 | 需要改造位移驱动方式 | 想完全控制位移但仍要碰撞 |
| `simulated = false` | 全部丢失，需自己 cast | 控制器重写 | 只有需要真正独立步长/子步时才值得 |

第三档还有一个变体：`Physics2D.simulationMode = Script` + 手动 `Physics2D.Simulate(dt)`。它能控制**什么时候**步进、**用多大**的 dt，但 Unity 2D 只有一个物理世界，一次 `Simulate` 推进所有物体，因此**做不到"环内 0.1、环外 1.0"**。它只适合另一种设计："玩家所在区域正常、整个世界变慢"。而且这条路与 `GamePauseService` 的 `Time.timeScale` 是两套时间源，边界必须划清，否则暂停和减速会互相打架。

### 7.3 走换算路线仍需处理的清单

不是碰撞，而是这几处 Unity 内部按世界 dt 工作、不经过速度/重力的东西：

1. **速度的隐式单位变化**——最大的坑。用换算方案后 `body.linearVelocity` 存的是坐标速度，而游戏逻辑想的是固有速度，两者差一个 f。每次读写都必须走同一个入口，漏掉任何一处，环内表现就会错得莫名其妙：跳跃初速度按固有速度写入、却按坐标速度读回，跳跃高度会变成 1/10。这个错误只在环内出现，环外（f = 1）完全掩盖。
2. **休眠**——`Rigidbody2D` 的休眠判定看速度，环内坐标速度低 10 倍，原本该继续运动的物体会被判为静止而睡死。场内 body 需要 `sleepMode = NeverSleep`，或把阈值按 `1/f` 折算。
3. **阻尼**——`linearDamping` / `angularDamping` 按世界 dt 作用在坐标速度上，要在固有时间里表现一致得写成 `damping · f`。
4. **Effector**——`AreaEffector2D` 这类每步按世界 dt 施加力的组件，作用在环内 body 上会差 `1/f`，关卡里用了就要单独折算。
5. **非物理通道**——`Animator.speed = f`、`ParticleSystem.main.simulationSpeed = f`，可选 `AudioSource.pitch = f`（Braid 味最重的细节）。相机建议保持世界时间，否则视野会跟着一起黏住，反而不易读。

## 八、改造范围

### 8.1 三层清单（2026-09-22 实测扫描）

**第一层：需要往返转换** —— 有 `Rigidbody2D` 且是自身的运动权威：

| 文件 | 速度相关行数 | 时间场内的额外计时 |
| --- | --- | --- |
| `Assets/Common/Scripts/Characters/PlayerController.cs` | 17 | 爬升冷却 |
| `Assets/Common/Scripts/Characters/AmbushRabbitEnemy.cs` | 16 | 攻击冷却、决策锁 |
| `Assets/Common/Scripts/Characters/EnemyPatrol.cs` | 12 | 1 处 |
| `Assets/Common/Scripts/Projectiles/CannonProjectile.cs` | 8 | 1 处 |
| `Assets/Common/Scripts/Environment/CloudPlatform.cs` | 5 | 生成/淡出计时 |
| `Assets/Common/Scripts/Environment/SolidMovingPlatform.cs` | 2 | 位移 |
| `Assets/Common/Scripts/Interactables/KeyPickup.cs` | 1 | — |
| `Assets/Common/Scripts/Interactables/UsedKeyDrop.cs` | 2 | — |

**第二层：只需要换 dt，不需要转换器** —— 纯计时器，不碰速度：

`Devices/CannonSpawner.cs`、`Devices/CloudPlatformCannonSpawner.cs`、`Devices/ProjectileCannonSpawner.cs`，三个各自只有一行 `AdvanceShotCycle(Time.fixedDeltaTime)`，即"开火间隙"，改成 `clock.FixedDelta` 即可。

**第三层：绝对不能改，必须留在世界时间：**

1. `Rewind/TimeRewindManager.cs` —— 它的 `FixedUpdate` 是帧捕获节拍，节拍一旦被环影响，时间轴就不是均匀帧，回溯索引全部错位
2. `Audio/Pcm/PcmAudioOutput.cs` —— 用 `Time.fixedDeltaTime` 反推"每帧多少采样"，是音频与回溯对齐的基准，动了会破坏音画同步
3. `Camera/CameraRegionController.cs` 等相机代码 —— 视野按世界时间推进
4. **KnowledgeCheck 的诊断组件**（KC050 / KC055 / KC056 / KC057 / KC058 / KC064 那一批）—— 它们是量尺，量尺跟着被测对象一起缩，读数就没有意义

**零改动：** `Environment/PlatformRider2D.cs` 既无刚体也无 `fixedDeltaTime`。更重要的是——**永远不进环的实体一行都不用改**，因为 `f = 1` 时往返是恒等变换。所以真正的问题不是"要改多少文件"，而是"哪些对象应该响应这个环"；KC 原型阶段的答案是**一个**。

### 8.2 缩小改动面的两条路

**A. 显式合作**：在各移动权威组件的 `FixedUpdate` 首尾插 `BeginStep()` / `EndStep()`。语义最清楚，`gravityScale` 处理干净（owner 写绝对值，转换器把该值再乘 f）。代价是那 8 处编辑，以及以后每加一个会进环的新敌人得记住这件事。

**B. 全局钩子**：写一个 `TimeDilationSystem`，用 `[DefaultExecutionOrder(-10000)]` 跑 `BeginStep`，再用 `[DefaultExecutionOrder(10000)]` 跑 `EndStep`，注册表批量遍历。owner 完全不用改，只要挂一个 `DilatedBody2D` 组件。

B 更省事，但有一个必须验证的坑：`gravityScale`。owner 会在自己的 `FixedUpdate` 里写这个值（`PlayerController` 有 6 个写点，写的是 `0` 或 `defaultGravityScale` 这类绝对值），如果它某帧没写而 `EndStep` 无条件执行 `gravityScale *= f`，就会逐帧复合（f = 0.5 时两帧后变成 0.25 倍重力）。走 B 路线必须先确认每个 gravity 写点都是绝对赋值，或改成由转换器持有 `baseGravityScale`、owner 通过属性写入。

判断：**B 适合作为最终形态，A 适合作为验证手段。** 先用 A 在一两个对象上把数学与手感定死，确认后再考虑用 B 收编其余。

## 九、与回溯系统的交互

`TimeRewindManager` 逐 `FixedUpdate` 记一帧，带关键帧与通道快照。两个决定必须显式拍板：

1. **f 要不要进快照？** 建议不进。只要环是静态的、f 是位置的纯函数，回溯恢复位置后重算必然得到同一个值，确定性天然成立。一旦环会移动或呼吸，f 就必须作为通道被记录。
2. **回溯期间环还生效吗？** 建议不生效，回溯/重放一律按均匀帧步进。否则物体在环内的那段时间倒带会被拉长 10 倍，时间轴索引也会跟着乱。正向游戏时按 f 记下的那几帧本来就是正确的，倒带只是回放它们。

另一个隐蔽点：速度通道里存的是**坐标速度**还是**固有速度**，必须二选一并写进通道定义。建议存坐标速度——它就是要恢复的原始物理状态，恢复后下一帧用同一位置的同一 f 换算，结果逐位一致；对应的动作是在恢复路径里重同步 `factorOfLastWrite`（见 6.5 第 3 条）。

## 十、数值精度陷阱

半径 1 个单位配 90% 减速，意味着梯度很陡：`df/dr = 0.9 / 单位`。物体以 10 单位/秒穿过边界时，f 每秒变化 9，每帧（`dt = 0.02`）变化约 0.18，用帧初的 f 代替帧内平均值的相对误差可达约 9%，折算到单帧位移是 0.01~0.02 个单位量级——不稳定，且偏移是系统性的，会让轨迹在边界处不对称。

对策按代价从低到高：

1. 曲线在边缘用 smoothstep，避免 `df/dr` 的突变
2. 用中点采样（按上一帧速度预测半步位置后取 f），把误差降到二阶
3. 当 `|Δx| · df/dr` 超过阈值时对该实体做子步积分

这条对半径 1 单位的环格外重要；若后续把半径放大到 3~5 单位，梯度自然变缓，前两条通常就够了。

## 十一、KnowledgeCheck 原型设计

按 `validation-principles.md` 的"单知识点、可重置、可观察"，拆成三步，不要做成一个关卡。

### KC-1：只验算术

环 + 一个 Kinematic `Rigidbody2D` 探针，自写积分器（`v += g · f · dt; x += v · f · dt`），HUD 实时显示 `r`、`f`、`τ`、`t`。成功判据是**数值对得上解析积分**，不是"看起来慢了"。场参数写死，唯一变量是探针起点，从而把"场算得对不对"与"控制器接得对不对"彻底分开。

用 kinematic 探针还能绕开 Movement Authority 的归属问题：位移仍由刚体承担，只是不由物理解算。

### KC-2：验非物理通道

同一个环里放一段已知时长的 Animator 循环和一个开火冷却，对照组放在环外，判据是"世界时间下的完成时间 = 基准 / f"。这一步专门抓"改了物理但忘了动画/冷却"这类漏接。

### KC-3：接真实控制器 + 回溯共存

用 `PlayerController` 验证三件事：

1. 跨越边界时固有速度连续（记录跨界前后一帧的值，不带跳变）
2. 倒带后状态与记录帧一致
3. 环内跳跃的固有初速度与环外一致（这条能直接抓出隐式单位错误）

顺序不能颠倒：KC-1 用 kinematic 探针把数学验证完，不必先动共享控制器。

三个 KC 的 README 都要覆盖 `validation-principles.md` 的五项最低要求（验证什么、成功判定、如何操作观察、关键变量与对照项、当前结论或待确认问题）。

## 十二、待决策问题

1. **谁被减速**：场内所有物体（含玩家），还是只减速敌人/道具？前者是 Braid 的做法，后者更像玩家的解谜工具，手感差别很大。
2. **环是否可动**：固定在场景里，还是会移动/缩放？这决定 f 要不要进回溯通道。
3. **曲线的峰值与平台**：中心 90% 是峰值，还是要大面积维持 90%（即曲线是否留平台段）？
4. **多环重叠**：取最慢（建议），还是相乘？
5. **速度通道单位**：坐标速度还是固有速度（建议坐标速度）。
6. **改造路径**：先走 A（显式合作），还是直接上 B（全局钩子）？

## 十三、明确不采用的做法

1. **用 `Time.timeScale` 做全局缩放** —— 与 `Global Editor State Rule` 冲突：它是全局状态，不会被 Play Mode 重置，且生产暂停必须走 `GamePauseService`。用两套时间源会让暂停与减速互相覆盖。
2. **直接写 `Transform.position`** —— 违反 `Movement Authority Rule`，也会让碰撞与接触判定失效。
3. **只乘不除（或不设 `f_last`）** —— 见 6.2、6.3，会指数衰减或跨界跳变。
4. **永久 `simulated = false`** —— 见 7.1，丢失全部碰撞，并改掉回溯的所有权语义。
5. **把 f 缓存成常量使用** —— 见 3.2，`f` 随位置变化，必须逐帧按当前位置取值。

## 附录 A：相关代码位置

| 位置 | 说明 |
| --- | --- |
| `Assets/Common/Scripts/Characters/PlayerController.cs:237` | 玩家 `FixedUpdate`，往返转换的落点 |
| `Assets/Common/Scripts/Characters/PlayerController.cs:1401 / 1448 / 1541 / 1579` | `body.GetContacts`，地面与坡面判定，依赖物理模拟 |
| `Assets/Common/Scripts/Characters/PlayerController.cs:1350` | `Physics2D.OverlapBox` 查询 |
| `Assets/Common/Scripts/Characters/PlayerController.cs:313 / 423 / 581 / 599 / 1296 / 1308` | `gravityScale` 的 6 个写点，走 B 路线时必须确认都是绝对赋值 |
| `Assets/Common/Scripts/Rewind/TimeRewindManager.cs:341` | 帧捕获 `FixedUpdate`，节拍不可被环影响 |
| `Assets/Common/Scripts/Rewind/RewindStateChannels.cs:208` | `normalTimeSimulated` 通道，`simulated` 是回溯状态的一部分 |
| `Assets/Common/Scripts/Audio/Pcm/PcmAudioOutput.cs:223` | 用 `Time.fixedDeltaTime` 反推每帧采样数 |
| `Assets/Common/Scripts/SystemMenu/GamePauseService.cs` | 唯一允许写 `Time.timeScale` 的入口 |

## 附录 B：本次讨论的仓库扫描数据

扫描命令与结果（2026-09-22）：

- `rg -l "void FixedUpdate" Assets --glob '*.cs' --glob '!*Tests*'`：24 个文件，其中 `Assets/Common/Scripts/` 下 14 个，其余为 KC 与示例资源
- `rg -l "Time.fixedDeltaTime" Assets --glob '*.cs' --glob '!*Tests*'`：16 个文件
- 逐文件统计 `Rigidbody2D` / `linearVelocity|linearDamping` / `simulated` / `Time.fixedDeltaTime` 的出现行数，得出第 8.1 节的三层清单
