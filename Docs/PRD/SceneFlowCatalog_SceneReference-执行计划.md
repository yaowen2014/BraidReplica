# SceneFlowCatalog：场景引用 Inspector 选择化执行计划

## 目标

将 `SceneFlowCatalog` 中需要配置场景的字段从手填 `string scenePath`，调整为可在 Unity Inspector 中直接选择 `.unity` 场景资源。

配置人员通过对象选择框或拖拽场景完成配置；运行时仍使用标准场景路径字符串，不让运行时代码依赖 `UnityEditor` API。

## 目标数据结构

新增可序列化的场景引用封装：

```csharp
[Serializable]
public sealed class SceneReference
{
    [SerializeField] private string scenePath;

#if UNITY_EDITOR
    [SerializeField] private UnityEditor.SceneAsset sceneAsset;
#endif

    public string ScenePath => scenePath;
}
```

Inspector 中显示 `SceneAsset` 选择框；编辑器将所选资源的路径同步到 `scenePath`。构建后的运行时代码只读取 `ScenePath`。

## 适用字段

将以下配置类中的 `string scenePath` 替换为 `SceneReference`：

- `MainEntryDefinition`
- `WorldDefinition`
- `LevelDefinition`

运行时 `MapDefinition.ScenePath` 继续保持 `string`，由 Catalog 建立运行时索引时从 `SceneReference.ScenePath` 投影得到。这样 `LevelTransitionManager`、场景查询和转场请求不需要改为使用编辑器类型。

## 实施步骤

### 1. 新增 SceneReference

- 在 SceneFlow 运行时代码目录新增 `SceneReference` 类型。
- 保留运行时可编译的 `scenePath` 字段和 `ScenePath` 属性。
- 使用 `#if UNITY_EDITOR` 包裹 `UnityEditor.SceneAsset` 字段，确保 Player 构建不引用 UnityEditor 程序集。
- 对路径做统一 Trim 和空值归一化。

### 2. 增加编辑器同步逻辑

- 在 `SceneReference` 的编辑器校验逻辑中，将 `SceneAsset` 的 AssetDatabase 路径写入 `scenePath`。
- 选择场景资源后自动更新路径；清空选择时同步清空路径。
- 若 `sceneAsset` 与 `scenePath` 不一致，以 Inspector 当前选择的场景资源为准。
- 若路径指向的资源不是有效 `.unity` 场景，报告配置错误。

实现方式可选：

- 为 `SceneReference` 编写 `PropertyDrawer`，在 Inspector 中绘制场景选择框；或
- 编写 Catalog 自定义 Inspector，统一绘制 MainEntry、World 和 Level 中的场景字段。

优先使用 `PropertyDrawer`，因为它可以复用于三类地图定义，并保持层级化 Catalog 的 Inspector 结构。

### 3. 改造 Catalog 定义

- 将 MainEntry、World、Level 的序列化字段改成 `SceneReference`。
- `SceneFlowCatalog` 建立运行时索引时读取 `SceneReference.ScenePath`。
- 保持 `MapDefinition.ScenePath` 为字符串，避免扩大转场系统改动范围。
- 保持 `TryGetMapForScenePath` 的字符串查询接口不变。

### 4. 更新校验器

继续校验：

- 场景引用不为空；
- `ScenePath` 对应的场景资源真实存在；
- 场景路径在 Catalog 中全局唯一；
- 场景已启用并加入 Build Settings；
- 当前场景路径能正确反向解析到 MapId。

校验错误应明确指出地图类型、MapId 和字段位置，例如：

```text
Level map 'level_02_03' has no scene reference.
World map 'world_02' scene is not enabled in Build Settings.
```

### 5. 处理已有资产

- 读取现有 Catalog 资产中的 `scenePath` 字符串。
- 若路径有效，编辑器迁移时自动加载对应 `SceneAsset` 并填入 `sceneAsset`。
- 若路径为空或无效，保留空引用并由 Catalog 校验器报告错误。
- 迁移过程中不修改 `MapId`、`WorldId`、Level 标题、Icon 或解锁状态。
- 迁移后保存 Catalog，确保场景资源选择与路径字符串一致。

### 6. 更新编辑器使用体验

- MainEntry、World 和 Level 的场景字段均显示为可拖拽的场景资源选择框。
- 选择框限制为 `.unity` 场景资源，不允许拖入 Prefab、Sprite 或其他资源。
- 可选地在字段旁显示只读的解析路径，便于排查 Build Settings 问题。
- 层级列表仍保持 `World → Levels` 结构，不恢复扁平场景列表。

### 7. 更新测试与文档

- 增加 SceneReference 路径同步测试：选择资源后能得到正确 `ScenePath`。
- 增加空引用、失效路径和 Build Settings 未启用场景的校验测试。
- 保留现有按路径查询、转场和导航测试。
- 更新 [SceneFlowCatalog_MapClassification.md](SceneFlowCatalog_MapClassification.md)，说明场景字段在 Inspector 中选择、运行时以路径读取。
- 更新 SceneFlowCatalog 字段和编辑器配置说明，避免继续要求手填路径。

## 兼容性与边界

- 运行时程序集不直接引用 `UnityEditor.SceneAsset`。
- `SceneReference` 的路径字符串仍是运行时与构建校验的最终值。
- 场景必须加入 Build Settings；Inspector 可选不等于运行时一定可加载。
- 若未来切换 Addressables 或其他加载方式，可在 `SceneReference` 内扩展加载标识，而不改变 Catalog 调用方接口。

## 验证标准

- 在 Inspector 中可直接选择或拖拽 `.unity` 场景资源。
- 选择、替换、清空场景资源时，`scenePath` 自动同步。
- 无需手填路径即可完成有效 Catalog 配置。
- Unity 编辑器编译通过，Player 构建不出现 UnityEditor 引用错误。
- Catalog 校验、场景反向查询和现有 SceneFlow 测试全部通过。
