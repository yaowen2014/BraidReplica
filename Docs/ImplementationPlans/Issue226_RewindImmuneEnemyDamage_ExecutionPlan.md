# Issue #226 修复执行计划：回溯期免疫巡逻敌人被炮弹命中不死亡

- 日期：2026-09-24
- 状态：**已执行完成**（2026-09-24）——见文末「十一、执行结果」
- 关联：GitHub Issue [#226](https://github.com/yaowen2014/BraidReplica/issues/226)
- 目标场景：`Assets/Scenes/Main/World3/Levels/World3-TightChannel.unity`

## 一、现象

时间回溯进行中，正在被回溯的炮弹与**免疫时间回溯的巡逻敌人**重叠时，敌人不死亡；同一批敌人在**普通游戏（非回溯）**被炮弹打中会正常死亡（用户肉眼验证，本次已复现）。按 Issue 的语义，`IgnoreTimeRewind` 只表示"状态不参与回溯"，不表示"免疫伤害"。

场景内的复现对象：

| 对象 | 组件与配置 | 位置与朝向 |
| --- | --- | --- |
| `IgnoreTimeRewindEnemySpawnerCannon` | `CannonSpawner` + `IgnoreTimeRewind`，`spawnInterval=2`，`initialSpeed=5`，`maxSpawnedEnemyCount=1` | 根 `(21.42, 3.18)`，muzzle `(22.66, 3.43)`，向右发射 |
| `ProjectileCannon_1` | `ProjectileCannonSpawner`，`spawnInterval=2.5`，`projectileSpeed=3`，`loopFire=true` | muzzle `(40.11, 2.70)`，`right=(-1, 0)`，向左发射 |

敌人向右、炮弹向左，在中段相遇——这就是"炮弹和敌人重叠"的成因。

> 排查环境提示：早前一轮 Play 会话里玩家已经死亡、`IsDeathFreezeActive=true`，整个世界被冻结（`playerDead=True`），那一轮采样不可信。本计划所有读数都来自重启后的干净 Play 会话。

## 二、根因（已实测确认）

**`TimeRewindManager.IsValidRewindToImmuneCollision` 只用 Layer Collision Matrix 模拟"这两个碰撞体在普通游戏里会不会接触"，而真实接触判定还包含逐碰撞体的 `includeLayers` 覆盖。**

1. `Assets/Common/Prefabs/Projectiles/CannonProjectile.prefab` 的 `CircleCollider2D` 显式声明：

   ```
   m_IncludeLayers: m_Bits: 64        # 1<<6 = Enemy 层
   m_ExcludeLayers: m_Bits: 0
   m_LayerOverridePriority: 0
   ```

   即炮弹被刻意配置成"能打到 Enemy 层的对象"。
2. `ProjectSettings/Physics2DSettings.asset` 中 **Enemy(6) 与 Enemy(6) 是关闭的**（`Physics2D.GetIgnoreLayerCollision(6, 6) == true`），所以普通游戏里敌人之间互不碰撞；炮弹能打到敌人**完全依赖上面那条 `includeLayers` 覆盖**。
3. 普通游戏走引擎接触过滤（矩阵，并上各碰撞体与 Rigidbody2D 的 `includeLayers`，再减去 `excludeLayers`）→ 接触成立 → `CannonProjectile.OnTriggerEnter2D`（`Assets/Common/Scripts/Projectiles/CannonProjectile.cs:113`）→ `TryApplyImpactToTarget` → `enemy.Die()`。
4. 回溯期的派发入口 `TimeRewindManager.ProcessRewindToImmuneCollisions()`（`Assets/Common/Scripts/Rewind/TimeRewindManager.cs:1108`）在准入门槛里**只问了矩阵**：

   ```csharp
   if (targetCollider.GetComponentInParent<IgnoreTimeRewind>() == null ||
       Physics2D.GetIgnoreLayerCollision(sourceCollider.gameObject.layer, targetCollider.gameObject.layer) ||   // ← :1190
       Physics2D.GetIgnoreCollision(sourceCollider, targetCollider))
   {
       return false;
   }
   ```

   `GetIgnoreLayerCollision(6, 6)` 返回 `true`，这一对碰撞体被判为"不该接触"，于是 `continue`，`ApplyRewindToImmuneCollision` 永不执行。

结论：同一次重叠在两条路径上得到相反结论——普通游戏打死敌人，回溯期免疫敌人毫发无伤。门槛本身缺少对 `includeLayers` 的建模，是本次回归的根因。

## 三、实测证据

### 3.1 真实碰撞体字段与矩阵（Play 模式实测）

```
PROJ layer=6 colInclude=64 colExclude=0 colPriority=0 rbInclude=0 rbExclude=0 bodyType=Kinematic
OVERLAP n=3（layer 7 / layer 0 / layer 6 全部被返回）    ← 重叠查询本身不吃层级
MATRIX 6x0=False 6x6=True 6x7=False
```

`colInclude=64` 即 Enemy 层；重叠查询不带层级过滤，所以决定权完全落在后面那道门槛上。

### 3.2 普通游戏（无回溯）飞入对照

用真实 `PatrolEnemy.prefab` 与 `CannonProjectile.prefab`，炮弹从 4 单位外水平飞入敌人；敌人 `gravityScale=0`、组件停用以固定几何。

| 敌人层 | 炮弹层 | `GetIgnoreLayerCollision` | 结果 |
| --- | --- | --- | --- |
| 6 (Enemy) | 6 (Enemy) | True（矩阵忽略） | **敌人死亡**，死亡瞬间两者 gap=0.068（两次复现） |
| 0 | 8 | True | 不死亡 |
| 6 | 8（矩阵中 layer 8 不与任何层碰撞） | True | **敌人死亡** |
| 0 | 6 | False | 敌人死亡 |
| 7 | 6 | False | 敌人死亡 |

三条对照说明：

1. 没有 `includeLayers` 覆盖时，矩阵**确实生效**（敌人 0 与炮弹 8 → 不死亡）；
2. 炮弹的 `includeLayers=Enemy` 能**越过**矩阵（敌人 6 与炮弹 8 → 死亡）；
3. `includeLayers` 是**在矩阵之上追加**，不是"限定白名单"（敌人 0、7 与炮弹 6 都死亡，说明炮弹仍能打到矩阵原本放行的层）。

### 3.3 回溯期复现（真实预制体，逐帧倒放）

用公开诊断 API `TimeRewindManager.TryRestoreGlobalFrame(frameId)` 逐帧倒放；它内部走 `RestoreTimelineFrame` → `ProcessRewindToImmuneCollisions()`（`:599`），与真实回溯的恢复路径一致。

构造方式：炮弹先飞过空位并留下历史，再在该位置放一只带 `IgnoreTimeRewind` 的真实 `PatrolEnemy`，然后从最新帧往前逐帧恢复。

| 帧 | 炮弹位置 | 与敌人距离 | `overlapEnemy` | `layerIgnored` | `enemyDead` |
| --- | --- | --- | --- | --- | --- |
| 29038 | 19.62 | 0.39 | True | True | False |
| 29035 | 19.89 | 0.12 | True | True | False |
| **29033** | **20.00** | **0.01** | **True** | **True** | **False** |
| 29032 到 28775（继续倒放 260 余帧，炮弹从 20.0 回到 24.0） | 20.0 到 24.0 | 0.01 到 4.00 | False | — | **始终 False** |

重叠（帧 29038 到 29033）真实发生，唯一拦下派发的就是 `layerIgnored=True` 那道矩阵判断；整段倒放结束后敌人仍然存活。

## 四、Issue 里原有候选根因的排查结论

| 原候选根因 | 结论 |
| --- | --- |
| 免疫标记位置口径不一致（`:1190` 用 `GetComponentInParent`、`:1560` 用 `GetComponent`） | 不成立。生成链 `IgnoreTimeRewindInheritanceUtility.ApplyFromSpawner` 把标记加在**敌人根节点**，两处判定结果一致（实测均为 true） |
| 炮弹被"生成链免疫继承"污染，导致源实体被整体跳过 | 不成立。`ProjectileCannon_1` 无 `IgnoreTimeRewind`，`IsRewindingFor(projectile)=True`，源实体通过准入 |
| 回溯期炮弹碰撞体未启用或 `IsActiveInTimeline=false` | 不成立。复现中 `projActive=True`、`colliderOn=True`，`CollectRewindToImmuneCollisionColliders` 能收集到碰撞体 |
| 目标解析或状态门槛未通过 | 不成立。`CommonEnemyResolver.TryResolve` 成功、`ShouldAdvanceWorldSimulation(enemy)=True`、`enemy.IsDead=False` |

类型层与状态层门槛全部通过，唯一失败的是**层级过滤模型**。

## 五、现有测试为何没有覆盖

`Assets/Common/Tests/Editor/Rewind/RewindToImmuneCollisionTests.cs` 的源与目标都是新建的默认层（0 与 0）对象，矩阵本来就放行，`includeLayers` 覆盖这条分支从未被走到；而真实预制体（炮弹、巡逻敌人）全在 Enemy(6) 层，矩阵对 6 与 6 是关闭的，只有覆盖能让它们接触。这就是用例全绿但场景内稳定复现的原因。

## 六、修复方案

### 6.1 主方案 A：让回溯准入复刻引擎的接触过滤

把 `IsValidRewindToImmuneCollision` 里的"只查矩阵"换成"矩阵，并上逐碰撞体覆盖，再减去逐碰撞体排除"：

```csharp
// 伪代码，落地时写成私有静态辅助方法
var include = IncludesLayer(sourceCollider, targetLayer) || IncludesLayer(targetCollider, sourceLayer);
var exclude = ExcludesLayer(sourceCollider, targetLayer) || ExcludesLayer(targetCollider, sourceLayer);

if (include && !exclude) return true;   // 覆盖放行：可越过矩阵（本项目炮弹打敌人正是这条）
if (exclude) return false;              // 同优先级下 exclude 优先
return !Physics2D.GetIgnoreLayerCollision(sourceLayer, targetLayer);
```

`IncludesLayer` 与 `ExcludesLayer` 需要同时考虑 `Collider2D.includeLayers` / `excludeLayers` 及其 `Rigidbody2D` 上的同名覆盖（实测本项目 Rigidbody2D 侧为空，但语义上属于同一过滤器）。

保持不变：`IgnoreTimeRewind` 目标判定、`Physics2D.GetIgnoreCollision`（逐对显式忽略）、源只读契约、`ProcessRewindToImmuneCollisions` 的其余结构。

### 6.2 备选方案 B：直接去掉层级门槛

重叠查询（`Collider2D.Overlap` + `NoFilter`）本来就不吃层级，而效果只施加给免疫目标，因此删掉这道判断也能修好本 Issue。

取舍：B 更简单，但会把"普通游戏里源根本接触不到的目标"也算命中（例如死亡区域在某些层上的越界伤害），属于放宽语义；A 与引擎行为一致，改动集中在一个私有方法内。**建议采用 A。**

## 七、改动范围

| 文件与模块 | 改动 |
| --- | --- |
| `Assets/Common/Scripts/Rewind/TimeRewindManager.cs` | `IsValidRewindToImmuneCollision` 的层级判定改为接触过滤模型（新增私有静态辅助方法） |
| `Assets/Common/Tests/Editor/Rewind/RewindToImmuneCollisionTests.cs` | 补真实口径用例：`includeLayers=Enemy` 且双方都在 Enemy(6) 层时必须派发；反向用例：同样层号但无 include 覆盖时仍必须拒绝 |

不修改：`CannonProjectile.prefab`、`PatrolEnemy.prefab` 的层与碰撞体设置，`Physics2DSettings` 的矩阵，死亡区域实现，全局历史格式。

## 八、验证与验收

1. 复跑探针 `.codex_tmp/i226_sweep.cs`（逐帧倒放）：免疫敌人必须在上表中的重叠帧被击杀；
2. EditMode：`RewindToImmuneCollisionTests`、`RewindImmunityChannelRestoreTests`、`TimeRewindManagerGlobalTimelineTests` 全部保持通过，并新增 6.1 中两条用例；
3. 死亡区域口径单独出读数复核：实测本场景 `VariableWidthDeadlySurface` 与 `PipePlantEnemy` 的 KillZone 均为 layer 0、`includeLayers=0`、`excludeLayers=0`，矩阵 0 与 6 本就放行，因此这道门槛不会拦下死亡区域派发，预计该链路本来就正常，需要实测确认（若仍不打死，属于另一个根因，另开分析）；
4. 人工在 `World3-TightChannel` 连做 5 次回溯，确认"炮弹扫过免疫敌人则敌人死亡"稳定复现，且非免疫敌人行为不变；
5. 收尾：删除 `.codex_tmp/` 探针，结论与数据回帖到 Issue #226，计划文档与代码同一次提交（提交信息引用 `#226`）。

## 九、风险与回退

1. 风险：`includeLayers` 与 `excludeLayers` 的优先级细节（`layerOverridePriority`，以及 collider 与 rigidbody 的叠加）若与引擎实现有偏差，可能让个别层组合的判定偏松或偏紧。
   - 缓解：本项目所有覆盖对象的 `layerOverridePriority` 均为 0、`excludeLayers` 均为 0，实际生效的只有"include 放行"这一条；新增用例同时覆盖放行与拒绝两个方向。
2. 回退：改动集中在一个私有静态方法与其调用点，回退即恢复 `Physics2D.GetIgnoreLayerCollision` 单条件判断。

## 十、待确认项

1. ~~是否按**主方案 A** 实施~~ → 已确认：2026-09-24 用户指定"执行主方案 A"，已落地。
2. ~~`include` 与 `exclude` 同时命中时按"同优先级 exclude 优先"处理~~ → 按此口径实现，`layerOverridePriority` 的比较留作后续扩展点（本项目实际值全为 0）。
3. ~~死亡区域读数是否需要写入验收数据~~ → 已实测并记录在第十一节。

## 十一、执行结果（2026-09-24）

### 11.1 落地内容

| 文件 | 改动 |
| --- | --- |
| `Assets/Common/Scripts/Rewind/TimeRewindManager.cs` | `IsValidRewindToImmuneCollision` 的层级判定改为 `!AllowsLayerContact(sourceCollider, targetCollider)`；新增私有静态方法 `AllowsLayerContact` / `IncludesLayer` / `ExcludesLayer`（同时读取 Collider2D 与其 Rigidbody2D 的 include/exclude 覆盖） |
| `Assets/Common/Tests/Editor/Rewind/RewindToImmuneCollisionTests.cs` | 新增 3 条用例：`RestoredSourceDispatchesWhenItsColliderIncludesTheTargetLayer`、`RestoredSourceSkipsLayerPairThatTheMatrixDisables`、`RealCannonProjectileAndPatrolEnemyPairPassesTheLayerGate` |

未改动：`CannonProjectile.prefab`、`PatrolEnemy.prefab`、`Physics2DSettings` 矩阵、死亡区域实现、`GetIgnoreCollision` 逐对忽略检查、`IgnoreTimeRewind` 目标判定、`ProcessRewindToImmuneCollisions` 的参与者范围。

第 3 条用例在 EditMode 下断言"准入门槛通过"而不是"敌人死亡"：`EnemyPatrol.Die()` 开头有 `if (!Application.isPlaying) { Debug.LogWarning(...); return; }`，EditMode 里不会真的置位 `isDead`，死亡结果由 Play 模式探针与人工回溯覆盖。

### 11.2 EditMode 回归（30/30 通过）

`RewindToImmuneCollisionTests`（7 条，含新增 3 条）、`RewindImmunityChannelRestoreTests`（2 条）、`TimeRewindManagerGlobalTimelineTests`（21 条）全部通过，`passed=30 failed=0`。

执行方式说明：本次会话没有启动 Unity Test Runner 窗口，而是在编辑器进程内直接调用这三个 fixture 的 `[Test]` 方法（这三个 fixture 均无 `SetUp`/`TearDown`/`UnityTest`，等价于 EditMode 执行）。原因是 Test Runner API（`TestRunnerApi.Execute`）会触发测试场景切换，在带未保存改动的场景上弹出 "Scene(s) Have Been Modified"，把编辑器主线程卡在模态框里。

### 11.3 Play 模式复现读数（真实预制体，逐帧倒放）

同一临时探针在修复前后的对照。探针为一次性 REPL 脚本（收尾时已删除）：先让炮弹飞过空位留下历史，再在该位置放一只带 `IgnoreTimeRewind` 的真实 `PatrolEnemy`，然后用 `TimeRewindManager.TryRestoreGlobalFrame(frameId)` 从最新帧往前逐帧倒放。重叠条件相同（炮弹 layer 6 带 `includeLayers=Enemy`，敌人 layer 6 带 `IgnoreTimeRewind`，矩阵判定为忽略）：

| | 修复前 | 修复后 |
| --- | --- | --- |
| 重叠帧读数 | 帧 29038 到 29033：`overlapEnemy=True`、`layerIgnored=True`、`enemyDead=False` | 帧 2414：派发命中，`enemyDead=True`（`enemyDead=True` 的同一帧 `EnemyPatrol.Die()` 关闭了敌人碰撞体，因此探针的 overlap 采样转为 False） |
| 倒放结束 | 整段倒放走完，敌人始终存活 | 首次重叠即击杀（k=137） |

### 11.4 死亡区域口径读数

| 源 | KillZone 层 | include/exclude | 矩阵（KillZone 与 Enemy） | `AllowsLayerContact` |
| --- | --- | --- | --- | --- |
| `DeadlySurface.prefab` | 0 | 0 / 0 | 允许（`matrixIgnored=False`） | True |
| `VariableWidthDeadlySurface.prefab` | 0 | 0 / 0 | 允许 | True |

死亡区域的 KillZone 本来就不经过 `includeLayers` 绕过矩阵，因此这道门槛从未拦下死亡区域派发；该链路记为回归确认项（与本次根因无关）。

### 11.5 收尾

1. 人工复验：2026-09-24 在 `World3-TightChannel` 连做 5 次回溯，炮弹扫过免疫敌人即死亡，非免疫敌人行为不变（用户确认）；
2. `.codex_tmp/` 下的一次性探针已删除；
3. 上述数据已回帖 Issue #226（[issuecomment-5815985916](https://github.com/yaowen2014/BraidReplica/issues/226#issuecomment-5815985916)）；
4. 代码与本文档同一次提交，提交信息引用 `#226`。
