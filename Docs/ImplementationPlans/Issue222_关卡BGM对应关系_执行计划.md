# Issue #222 执行计划：关卡 ↔ BGM 对应关系（PCM 流式，单一文件源）

日期：2026-09-23
状态：**已执行**（Editor 内验证通过；改动与素材同一次提交）
关联：

- GitHub Issue [#222](https://github.com/yaowen2014/BraidReplica/issues/222)
- `Assets/Common/Resources/SceneFlow/SceneFlowCatalog.asset`（14 个场景的权威列表）
- `Assets/Audios/Maps/BGMs/`（7 首 ogg；6 首由 m4a 转码）
- `Assets/Common/Resources/Audio/BgmCatalog.asset`、`Assets/Common/Editor/Audio/BgmCatalogAssetUtility.cs`

## 一、决策（用户 2026-09-23 确认）

1. **BGM 只保留一套路径**：源文件放 `Assets/Audios/Maps/BGMs/*.ogg`，运行所需的 StreamingAssets 副本由工具**生成**（不入库）—— 方案 A；
2. **保留 PCM 流式 BGM**（`BgmPcmVoicePlayer` + `PcmAudioOutput`）：常驻内存 ≈ 2 × 30 s 解码块，与曲目长度无关，且支持真实倒放（transport 反向读同一批缓存块）；
3. **旧原生路径在游戏里退役**（`BackgroundMusicRewindPlayer` 从 14 个关卡场景实例中移除；prefab 保留该组件，供 KC013/KC028/KC062 知识点检查使用）；
4. **淡入淡出 0.5 s 本次实现**；播放参数统一 `loop` / `volume 0.75` / 淡入淡出 0.5 s；**断曲重放**（每关从头）。

## 二、对应关系（14/14 已实现，key 为 SceneFlowCatalog 的 mapId）

| mapId | 场景 | 曲目 |
| --- | --- | --- |
| `main_entry` | `Main` | `maenam.ogg` |
| `world2_entry` | `World2-Entry` | `maenam.ogg` |
| `world3_entry` | `World3-Entry` | `maenam.ogg` |
| `world2_three_easy_pieces` | `World2-ThreeEasyPieces` | `downstream.ogg` |
| `world2_the_cloud_bridge` | `World2-TheCloudBridge` | `downstream.ogg` |
| `world2_hunt` | `World2-Hunt` | `lullaby_set.ogg` |
| `world2_leap_of_faith` | `World2-LeapOfFaith` | `lullaby_set.ogg` |
| `world3_the_pit` | `World3-ThePit` | `windchime_chiming.ogg` |
| `world3_there_and_back_again` | `World3-ThereAndBackAgain` | `tell_it_by_heart.ogg` |
| `world3_phase` | `World3-Phase` | `romanesca.ogg` |
| `world3_tight_channel` | `World3-TightChannel` | `tell_it_by_heart.ogg` |
| `world3_ireservable` | `World3-IReservable` | `tell_it_by_heart.ogg` |
| `world3_tingling` | `World3-Tingling` | `the_darkening_ground.ogg` |
| `world3_the_ground_beneath_her_feet` | `World3-TheGroundBeneathHerFeet` | `tell_it_by_heart.ogg` |

## 三、改动清单

| 文件 | 改动 |
| --- | --- |
| `Assets/Common/Editor/Audio/BgmCatalogAssetUtility.cs` | 重写为 14 关工具集：`Sync BGM To StreamingAssets`（复制 + 清理失效副本，附 `AssetPostprocessor` 自动同步与 `IPreprocessBuildWithReport` 构建前置）、`Ensure Bgm Catalog`（补齐 14 条 entry）、`Ensure Level BackgroundMusic Instances`（给 14 个场景加实例、打开 `usePcmBgm`、移除退役的旧播放器组件）、`Validate Level Bgm Wiring`（逐关校验） |
| `Assets/Common/Resources/Audio/BgmCatalog.asset` | 14 条 `mapId → Audio/BGM/<track>.ogg`（`sourceKind = StreamingOgg`，volume 0.75、fade 0.5、loop） |
| `Assets/Common/Scripts/Audio/Pcm/BgmPcmVoicePlayer.cs` | 实现 0.5 s 淡入/淡出：注册时 `gain = volume × fadeGain`（淡入从 0 起），`ApplyFade()` 用 `TryUpdateVoiceGain` 每帧按 unscaled 时间线性斜坡；切换开关关闭时淡出而不是硬切 |
| `Assets/Scenes/**`（14 个关卡场景） | 各加一个 `BackgroundMusic` 实例（或复用已有），`usePcmBgm = 1`，移除实例上的 `BackgroundMusicRewindPlayer` |
| `.gitignore` | 忽略生成的 `/Assets/StreamingAssets/Audio/BGM/*.ogg` 与 `*.ogg.meta` |
| `Assets/StreamingAssets/Audio/BGM/downstream.ogg(.meta)` | 从 git 索引移除（文件改为生成物，仍在磁盘上） |
| `Assets/Audios/Maps/BGMs/*.ogg` | 6 首 m4a 转码产物入库（单一源文件） |

## 四、验证（Editor，2026-09-23）

1. **同步**：`Sync BGM To StreamingAssets` 把 7 首 ogg 复制到 `Assets/StreamingAssets/Audio/BGM/`；校验器确认 14 关的源文件与 StreamingAssets 副本都存在。
2. **目录**：`BgmCatalog.asset` 14 条，逐关与上表一致。
3. **接线**：`Ensure Level BackgroundMusic Instances` 报告 **14/14 场景已改**（13 个新增实例 + 已有实例补开关/移除旧组件）。
4. **校验器**：`Validate Level Bgm Wiring` → `level BGM validate OK (14 levels, 0 warnings)`，即每关都有实例、`usePcmBgm` 已开、且实例上不再有退役的旧播放器。
5. **运行时（Main）**：
   - 目录解析得到 `Audio/BGM/maenam.ogg`（固定 BGM 正确）；
   - `legacyPlayerOnInstance = False`、`registered = True`、voice = 2；
   - **淡出**采样：0.731 → … → 0.000（约 0.5 s 线性）；**淡入**采样：0.000 → 0.747（目标 0.75，约 0.5 s 线性）；
   - 淡入淡出期间播放头持续推进（`3563937 → 3630495`，≈48 kHz），说明淡变只改增益、不影响播放。

## 五、验收标准

1. 14 个场景全部有 BGM；`Main` / `World2-Entry` / `World3-Entry` 一律 `maenam`；
2. 校验器输出 14/14 且无错误；任一关缺目录条目、缺生成副本、缺实例、开关未开都会报错；
3. 切关不叠播、断曲重放（每关从 0 开始）；
4. 播放参数统一（loop / 0.75 / 0.5 s 淡入淡出），淡入淡出只影响增益、不影响回溯；
5. 游戏场景不再包含退役的旧原生播放器；`bgm.wav` 不再被游戏引用；
6. 仓库里每首曲目只有一份源文件（StreamingAssets 副本为生成物）。

## 六、风险与取舍

1. **生成物依赖工具**：StreamingAssets 副本不入库，首次拉取仓库后必须跑一次 `Sync BGM To StreamingAssets`（或直接进 Play 触发 `AssetPostprocessor`；构建前由 `IPreprocessBuildWithReport` 自动补齐）。校验器会明确指出缺失，不会静默无声。
2. **prefab 仍保留旧播放器**：KC013（BGM Rewind）/KC028/KC062 三个知识点检查依赖它才能验证"旧原生 BGM 回溯"行为；因此 `bgm.wav` 与组件本身暂不删除。若后续要让 KC013 自带素材，可再单独清理这两个资产。
3. **14 个场景的 diff 较大**：这是"每关显式实例"的代价；若以后想减少场景改动，可改为运行时引导创建（本次未采用，保持"场景里可见可调"）。
4. **淡出只在显式停止时可见**：关卡切换是场景卸载，声音随对象销毁而结束，0.5 s 淡出只在开关切换/工具停止时能听到（已验证）。

## 七、待办

1. 全量 EditMode 回归（本次只跑了 PCM 定向用例）；
2. 走一次 `World3-Phase → World3-TightChannel`（同曲）实机确认断曲重放；
3. 若确认不再需要"旧原生 BGM 回溯"这条知识点，可把 KC013 迁移到自带素材，然后删除 `bgm.wav` 与 prefab 上的旧组件。

## 八、执行结果

见 §四；提交包含：6 首 ogg 及其 meta、目录资产、工具、`BgmPcmVoicePlayer` 淡入淡出、14 个场景、`.gitignore`、StreamingAssets 副本的索引移除，以及本文档。
