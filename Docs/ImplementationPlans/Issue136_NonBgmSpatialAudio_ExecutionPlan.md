# Issue #136：所有非 BGM 音效按距离衰减 — 执行计划

## 对应 Issue

- [#136 所有非 BGM 音效按距离衰减](https://github.com/yaowen2014/BraidReplica/issues/136)

## 目标

将项目中除 BGM 外的所有游戏内音效调整为基于距离衰减的 3D 音效。音效应随玩家与声源的距离增加而平滑减弱，靠近时平滑恢复；BGM 的播放方式、时间回溯逻辑和音量行为保持不变。

本计划先建立独立的 KnowledgeChecks 场景验证 Spatial Blend 非零时的听感，再将配置推广到所有非 BGM 音效来源。

## 范围

### 纳入本次修改

当前项目自有的非 BGM `AudioSource`，包括但不限于：

1. 玩家移动、落地、死亡和交互音效；
2. 敌人死亡、落地和其他角色行为音效；
3. 敌人炮台、抛射炮台、云平台炮台的发射音效；
4. `DeadlySurface` 命中音效；
5. `PipePlantEnemy` 音效；
6. 收集物、钥匙、钥匙门、关卡门、开关等交互音效；
7. 运行时自动创建的上述 AudioSource。

### 明确排除

1. `Assets/Common/Prefabs/Audio/BackgroundMusic.prefab`；
2. `BackgroundMusicRewindPlayer` 的 AudioSource 配置与时间回溯行为；
3. `Assets/FlexUnit` 下的第三方示例资源；
4. 未经明确需求说明的 UI/全局固定音量音效。若后续存在这类例外，必须显式记录其保持 2D 的原因。

## 统一默认配置

非 BGM 音效采用以下初始值：

| 设置 | 值 | 说明 |
| --- | --- | --- |
| Spatial Blend | `1`（3D） | 使音量受声源与 AudioListener 距离影响。 |
| Rolloff Mode | `Logarithmic` | 获得平滑、自然的距离衰减。 |
| Min Distance | `10` | 与当前相机和游戏物体约 10 个世界单位的 Z 向间距匹配，避免玩家身边音效被过早衰减。 |
| Max Distance | `50` | 远端提示音（尤其炮台）仍可听见，但明显低于近处声源。 |
| Volume | 保持各来源当前值 | 不通过本次改动整体放大或缩小原始素材。 |

`Min Distance` 与 `Max Distance` 是首轮校准值。若 KnowledgeChecks 场景或实际关卡验证显示远端提示完全不可闻、近端过响或衰减不明显，可仅调整这两个参数并重新验证，不改变 3D/Logarithmic 原则。

## 实施步骤

### 1. 新增独立 Spatial Audio KnowledgeCheck

新增目录与内容：

```text
Assets/KnowledgeChecks/Checks/KC048_SpatialAudioDistanceAttenuation/
├── Editor/KC048SpatialAudioDistanceAttenuationBuilder.cs
├── Scenes/KC048_SpatialAudioDistanceAttenuation.unity
└── Scripts/SpatialAudioDistanceDebugUI.cs
```

`KC047` 已被 SortingGroup KnowledgeCheck 占用，因此使用下一个可用编号 `KC048`。

场景组成：

```text
KC048_SpatialAudioDistanceAttenuation
├── Main Camera + CameraRegionController
├── Player（从近端起点开始，可左右移动）
├── Ground
├── DistantCannonFireEmitter
│   └── AudioSource（循环播放已有炮台/炮弹发射音效）
└── Canvas
    └── SpatialAudioDistanceDebugUI
```

`DistantCannonFireEmitter` 初始置于玩家的远端，并使用：

- `Spatial Blend = 1`；
- `Rolloff Mode = Logarithmic`；
- `Min Distance = 10`；
- `Max Distance = 50`；
- `loop = true`；
- 复用项目中已有的炮台或炮弹发射音效，不新增音频素材。

调试 UI 显示：

1. 玩家与声源的当前世界距离；
2. AudioSource 的 Spatial Blend、Rolloff Mode、Min Distance、Max Distance；
3. 面向验证者的提示：向声源靠近应变大，远离应变小。

该场景不添加 BGM，且可通过 Builder 重复生成，不依赖主关卡。

### 2. 修正运行时覆写为 2D 的脚本

以下脚本当前会在运行时显式写入 `audioSource.spatialBlend = 0f`，必须改为应用统一 3D 配置：

1. `Assets/Common/Scripts/Characters/PlayerController.cs`；
2. `Assets/Common/Scripts/Characters/EnemyPatrol.cs`；
3. `Assets/Common/Scripts/Collectibles/Collectible.cs`；
4. `Assets/Common/Scripts/Interactables/KeyPickup.cs`；
5. `Assets/Common/Scripts/Interactables/KeyDoor.cs`；
6. `Assets/Common/Scripts/Devices/LeverSwitch2D.cs`。

为避免相同设置在多个脚本中分散复制，新增一个轻量的公共 SFX 配置工具，负责设置 Spatial Blend、Logarithmic Rolloff、Min Distance 和 Max Distance。上述脚本在获取已有 AudioSource 或运行时 `AddComponent<AudioSource>()` 后都调用该工具。

工具不得修改 BGM；`BackgroundMusicRewindPlayer` 继续显式保持 `spatialBlend = 0f`。

### 3. 配置依赖 prefab 的非 BGM AudioSource

在下列生产 prefab 中应用同一默认空间音效配置：

1. `Assets/Common/Prefabs/Characters/Player.prefab`；
2. `Assets/Common/Prefabs/Characters/PatrolEnemy.prefab`；
3. `Assets/Common/Prefabs/Collectibles/Collectible.prefab`；
4. `Assets/Common/Prefabs/Devices/EnemySpawnerCannon.prefab`；
5. `Assets/Common/Prefabs/Devices/ProjectileCannon.prefab`；
6. `Assets/Common/Prefabs/Devices/CloudPlatformCannon.prefab`；
7. `Assets/Common/Prefabs/Devices/LeverSwitch.prefab`；
8. `Assets/Common/Prefabs/Environment/DeadlySurface.prefab`；
9. `Assets/Common/Prefabs/Environment/PipePlantEnemy.prefab`；
10. `Assets/Common/Prefabs/Interactables/Door.prefab`；
11. `Assets/Common/Prefabs/Interactables/Key.prefab`；
12. `Assets/Common/Prefabs/LevelFlow/LevelDoor.prefab`。

处理原则：

1. 先修改来源 prefab；
2. `CloudPlatformCannon` 与 `VariableWidthDeadlySurface` 等变体优先继承来源配置；
3. 仅在变体存在局部 AudioSource Override 时增加必要 Override；
4. 不修改 `BackgroundMusic.prefab`。

### 4. 补齐没有主动配置 AudioSource 的发声组件

检查并在合适的引用解析/初始化位置调用公共 SFX 配置工具，确保如下组件即使以运行时创建或替换 AudioSource 的方式工作，也不会退回到 2D：

1. `CannonSpawner`；
2. `ProjectileCannonSpawner`；
3. `CloudPlatformCannonSpawner`；
4. `DeadlySurface`；
5. `PipePlantEnemy`；
6. `LevelDoor`。

保持所有 `PlayOneShot` 调用、音频素材数组、随机选择、冷却时间和游戏逻辑不变；距离衰减由 AudioSource 的空间设置生效。

### 5. 新增静态审计

新增仅 Editor 使用的音效空间化审计入口，扫描项目自有生产 prefab：

1. 跳过带有 `BackgroundMusicRewindPlayer` 的 BGM 来源；
2. 跳过第三方示例资源；
3. 列出每一个剩余 AudioSource 的 asset 路径、对象路径与配置；
4. 对 `spatialBlend < 1`、非 Logarithmic Rolloff、或无效距离范围输出警告；
5. 当所有非 BGM 来源均符合规范时输出通过结果。

此审计用于防止本次遗漏，并作为后续新增音效时的回归检查工具；不在运行时执行。

## 验证计划

### A. KC048 独立验证

- [ ] 场景中没有 BGM；
- [ ] 远端循环发射音效在玩家初始点可听见，但明显低于靠近声源时的音量；
- [ ] 玩家持续接近声源时，音量平滑增大；持续远离时平滑减小；
- [ ] Debug UI 显示的 Spatial Blend 为 1、Rolloff 为 Logarithmic，距离及 Min/Max Distance 正确；
- [ ] 调整玩家位置不会导致声音突变、消失或变为固定音量。

### B. 静态资源审计

- [ ] 审计覆盖所有生产 prefab 的非 BGM AudioSource；
- [ ] 审计不将 `BackgroundMusic.prefab` 或第三方示例计为失败；
- [ ] 不存在未说明的 2D 非 BGM AudioSource；
- [ ] 不存在非 Logarithmic 或 Min Distance 大于/等于 Max Distance 的非 BGM AudioSource。

### C. 主关卡回归

在 `Assets/Scenes/Main/World2/Levels/World2-LeapOfFaith.unity` 中验证：

- [ ] 远近炮台发射声明显有距离差，远端提示仍可听见；
- [ ] 敌人死亡、DeadlySurface 命中、开关、钥匙/收集物、门等音效均随距离平滑衰减；
- [ ] 玩家自身音效在相机跟随时保持正常可听性；
- [ ] BGM 仍为 2D，播放与时间回溯行为无变化；
- [ ] Unity Console 无新增编译错误或运行时异常。

## 非目标

1. 不新增或替换音频素材；
2. 不改变任何音效的触发时机、随机选择、循环逻辑或游戏玩法；
3. 不调整 BGM 的音量、混音、播放列表或时间回溯实现；
4. 不修改第三方示例资源。
