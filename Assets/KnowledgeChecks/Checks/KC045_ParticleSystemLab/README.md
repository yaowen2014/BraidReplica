# KC045 Particle System Lab

## 目标

这是一个完全自包含的 `ParticleSystem` 实验室。场景、脚本、运行时 UI 和粒子效果全部位于 `KC045_ParticleSystemLab` 目录内；它不引用项目的角色、预制体、贴图、材质或其他关卡资源。

## 场景路径

`Assets/KnowledgeChecks/Checks/KC045_ParticleSystemLab/Scenes/KC045_ParticleSystemLab.unity`

## 重建方式

Unity 菜单：`Tools/KC045/Build Or Rebuild Particle System Lab`

## 可调试预制体

四个实验台都已固化为独立 Prefab，可直接在 Inspector 中查看或拖入临时场景调试：

1. `Prefabs/KC045_EmissionStation.prefab`
2. `Prefabs/KC045_MotionStation.prefab`
3. `Prefabs/KC045_AppearanceStation.prefab`
4. `Prefabs/KC045_LifecycleStation.prefab`

Emission、Motion、Lifecycle 共用本关内的 `Materials/KC045_ParticleUnlit.mat`；Appearance 使用独立的 `Materials/KC045_AppearanceParticle.mat`。场景控制器在运行时实例化这些 Prefab；UI 的可调参数仍会在用户操作时覆盖对应实例。重建菜单会按教学默认值更新这四个 Prefab。

若要让 Appearance 发射自定义图片，在 `KC045_AppearanceParticle.mat` 的 Inspector 中把图片指定给 `Base Map`。该专用材质创建后不会被重建工具重置，手动指定的图片会被保留。

## 导出图集子 Sprite 为 PNG

在 Project 面板选中原始图片下的一个 Sprite 子资源，然后选择菜单 `Tools/KC045/Export Selected Sprite to PNG`。工具会按该 Sprite 的裁切 rect 导出独立 PNG 到源图片相同的文件夹，命名为 `<源图片名>_<子Sprite名>.png`；同名时自动避让，不覆盖已有文件。

源纹理不可读时，工具会临时开启 `Read/Write Enabled`，导出后恢复原设置。Sprite Atlas 打包后的 Sprite 不支持直接导出，请选中原始图片下对应的子 Sprite。

## 学习内容

运行场景后，顶部四个粒子发射器分别对应：

1. **发射**：`Duration`、`Looping`、`Start Delay`、`Rate over Time` 与 `Bursts`。
2. **形状与运动**：`Shape`、`Start Speed`、`Gravity Modifier`、`Velocity over Lifetime`、`Noise`。
3. **外观**：`Start Size`、`Color over Lifetime`、`Size over Lifetime`。
4. **生命周期**：`Start Lifetime`、`Max Particles`、`Simulation Space` 与 `Stop Action = Callback`。

底部面板可切换实验台、调节参数、暂停、清除粒子和恢复默认值。

## 验收要点

1. 场景能直接打开并运行，不缺失任何资源引用。
2. 每个实验台都持续显示独立的粒子行为。
3. 调整发射、运动和外观参数会即时改变对应演示。
4. 第四台的发射器会左右移动；切换 Local/World 后，已发射粒子是否跟随发射器的表现不同。
5. 点击“停止发射并触发 Callback”后，等待现有粒子结束，面板状态显示收到 Callback；点击“重新循环”可恢复。
