# Issue #177：CloudBackdropAnimator 按 Cloud Skin 配置执行计划

> 状态：已实施并验证。  
> Issue：[feat: 以 Cloud Skin 按行配置 CloudBackdropAnimator 的云朵素材](https://github.com/yaowen2014/BraidReplica/issues/177)

## 目标

将 `CloudBackdropAnimator.CloudBand` 现有的逐张 `Sprite[] sprites` 配置方式升级为按 **Cloud Skin** 配置。

选择一个 Skin，即选择 `Assets/Images/Maps/LevelEntry/LevelEntrySprite.png` 中同一 `Cloud_RowXX_*` 行的全部云图。运行期的每一个云团 Piece 仍从当前 Band 的完整 Skin 集合中随机选图；事件数量、透明度、缩放、生成区域、漂移与排序逻辑保持不变。

## 当前实现与约束

### 运行时

`Assets/Common/Scripts/Background/CloudBackdropAnimator.cs` 中，`CloudBand` 直接保存：

```csharp
public Sprite[] sprites = Array.Empty<Sprite>();
```

`BuildEventPool()` 以该数组是否为空决定是否创建事件池；`ResetEvent()` 则从数组随机选择每个 Piece 的 Sprite。

本次改动明确**不保留**该旧字段，也不提供旧数据的读取、回退或自动迁移；场景保存后原有逐张 Sprite 引用可被移除。

### 编辑器

已有自定义 Inspector：

`Assets/Common/Scripts/Background/Editor/CloudBackdropAnimatorEditor.cs`

它目前调用 `DrawDefaultInspector()` 绘制所有序列化字段，并额外支持在 Scene 视图编辑 Band 的生成范围。实施时必须保留这套范围编辑能力。

### 图集资源

图集内可作为 Cloud Skin 的 Sprite 命名及数量如下：

| Skin | 匹配命名 | Sprite 数 |
| --- | --- | ---: |
| `Skin02` | `Cloud_Row02_*` | 11 |
| `Skin03` | `Cloud_Row03_*` | 8 |
| `Skin04` | `Cloud_Row04_*` | 4 |
| `Skin05` | `Cloud_Row05_*` | 9 |
| `Skin06` | `Cloud_Row06_*` | 12 |
| `Skin07` | `Cloud_Row07_*` | 12 |
| `Skin08` | `Cloud_Row08_*` | 11 |
| `Skin10` | `Cloud_Row10_*` | 13 |

仅接受名称完整匹配 `^Cloud_Row(\\d{2})_` 的 Sprite。Row09 的子图实际为 `Bookshelf_Row09_*`、`RedBook_Row09_*`、`GreenBook_Row09_*`，因此不会成为 Skin 候选。

### 已有场景内容

当前只有 `Assets/Scenes/Main/World3/World3-Entry.unity` 序列化了该组件。它共有 7 个 Band：

- 可直接迁移为单一 Skin：`CenterMist`（Skin02）、`EdgeBankLeft` / `EdgeBankRight`（Skin10）、`CenterTopLeft`（Skin06）。
- 当前刻意混用多行，不能无损压缩为单一 Skin：`BottomBank`（Skin06 + Skin08）、`CenterTopRight`（Skin06 + Skin02）、`CenterMiddle`（Skin06 + Skin08）。

按本次决策，不以保留这些历史混合组合为目标：所有旧 Band 必须转换为一个明确的 Skin；凡是不能直接映射到单行 Skin 的 Band，统一指定为 `Skin02`。

## 实施方案

### 1. 用运行时可用的 CloudSkin 资源取代逐张 Sprite 数组

新增 `CloudSkin` ScriptableObject 资源，作为一个完整云皮肤的运行时数据源。每个资源包含：

1. 不可编辑的显示名称，例如 `Skin02`；
2. 对应的行号与命名前缀，例如 `02` / `Cloud_Row02_*`；
3. 自动生成并序列化保存的完整 `Sprite[]` 引用列表。

为图集内的 8 个有效行创建 Skin 资源。`CloudBand` 将仅保存一个 `CloudSkin skin` 引用，删除 `Sprite[] sprites` 字段。迁移既有 Band 时全部明确写入 Skin；Inspector 新增 Band 时将 `Skin02` 作为初始选择，符合本次“默认 Skin02”的规则。

### 2. 由编辑器自动生成 Skin 内容，运行时只消费已序列化引用

在 Editor 侧新增 Skin 资源构建/刷新入口：

1. 从 `LevelEntrySprite.png` 用 `AssetDatabase.LoadAllAssetsAtPath(...)` 获取 Sprite；
2. 用严格命名规则筛选相同行号，按名称的尾部序号稳定排序；
3. 只生成 `Cloud_RowXX_*` 对应的 Skin 资源；书架和书籍子图不写入任何 Skin；
4. 将完整 Sprite 引用序列化到各 Skin 资源中，确保构建后的 Player 不依赖 `AssetDatabase`。

运行时的 `BuildEventPool()` 和 `ResetEvent()` 均只读取 `band.skin.Sprites`。若 Skin 或其数组无效，跳过该 Band 并输出包含 Band 名称的警告；不再回退到旧 `sprites`。`Update()` 中不会扫描资源或分配集合，随机种子与其他动画参数保持不变。

### 3. 改造 Inspector 的 Skin 配置体验

将当前全量 `DrawDefaultInspector()` 改为可控的 SerializedProperty 绘制，保留原有参数和 Scene 视图生成范围编辑。

每个 Band 的素材区提供：

1. 一个 `CloudSkin` 下拉选择框，选项显示为 `Skin02` 等名称；
2. 所选 Skin 的 Sprite 总数，例如 `11 sprites`；
3. 小尺寸缩略预览（首张或有限数量网格），并显示对应 `Cloud_RowXX_*` 命名前缀；
4. 没有有效 Skin 时显示错误提示，并明确告知该 Band 在运行时会跳过。

不提供 Legacy 数组、兼容提示或迁移操作；Inspector 不再暴露逐张 Sprite 配置。

### 4. 统一迁移 World3 Entry 的所有 Band

更新 `World3-Entry.unity`：

| Band | 迁移结果 |
| --- | --- |
| `CenterMist` | `LevelEntrySprite.png` + `Skin02` |
| `EdgeBankLeft` | `LevelEntrySprite.png` + `Skin10` |
| `EdgeBankRight` | `LevelEntrySprite.png` + `Skin10` |
| `CenterTopLeft` | `LevelEntrySprite.png` + `Skin06` |
| `BottomBank` | `Skin02`（原为混合 Skin06 + Skin08） |
| `CenterTopRight` | `Skin02`（原为混合 Skin06 + Skin02） |
| `CenterMiddle` | `Skin02`（原为混合 Skin06 + Skin08） |

迁移后从场景序列化数据移除旧 `sprites` 条目。混合 Band 的视觉素材会按决策统一改为 Skin02；后续如有美术指定，可直接在 Inspector 中改选另一 Skin。

### 5. 验证

在 Unity Editor 中执行以下检查：

1. 新建或复制一个 Band，选择 `Skin02`；确认 Inspector 显示 11 个 Sprite，运行时每个 Piece 仅引用 `Cloud_Row02_*`。
2. 改选其他可用 Skin，确认 Piece 仅从对应行取图，且非云 Sprite 从不出现在选项或运行结果中。
3. 检查 7 个既有 Band 在场景重载与 Play Mode 后均保留明确的 Skin 引用；其中 `BottomBank`、`CenterTopRight`、`CenterMiddle` 为 `Skin02`。
4. 确认场景 YAML 与 `CloudBand` 均不再包含旧 `sprites` 配置，且没有遗留的回退分支。
5. 回归检查生成范围手柄、事件数、Piece 数、透明度、缩放、漂移及 Sorting Order；确认除选图来源外，动画行为没有变化。
6. 检查 Console：无序列化错误、空数组异常或非云素材被解析为候选的警告。

## 预计改动范围

1. `Assets/Common/Scripts/Background/CloudBackdropAnimator.cs`
2. `Assets/Common/Scripts/Background/Editor/CloudBackdropAnimatorEditor.cs`
3. `Assets/Common/Scripts/Background/CloudSkin.cs` 及对应的 8 个 `CloudSkin` 资源
4. `Assets/Scenes/Main/World3/World3-Entry.unity`
5. 本文档

不修改图集切片、Sprite GUID/fileID 或静态背景素材；避免因重新导入切图破坏既有场景引用。

## 完成标准

1. Inspector 正常配置 Band 时只需选择 Cloud Skin，不再逐张拖入云 Sprite。
2. `Skin02` 与其他 Skin 均严格使用对应 `Cloud_RowXX_*` 的完整集合。
3. 非云图（书架、红皮书、绿皮书）永远不是候选。
4. `CloudBand`、Inspector 和场景均不再使用或保留旧 `sprites` 配置；不能直接映射的旧 Band 均为 `Skin02`。
5. 除素材来源外，CloudBackdropAnimator 的现有运行效果与 Scene 视图范围编辑能力保持不变。

## 实施记录

已完成以下内容：

1. 新增 `CloudSkin` ScriptableObject；`CloudBand` 已移除旧 `Sprite[] sprites`，只保留一个 `CloudSkin` 引用。
2. 新增 `Tools/Braid Replica/Background/Rebuild Cloud Skins`，从 `LevelEntrySprite.png` 自动生成并刷新 8 个 Skin 资源：`Skin02`、`Skin03`、`Skin04`、`Skin05`、`Skin06`、`Skin07`、`Skin08`、`Skin10`。
3. `CloudBackdropAnimatorEditor` 已提供 Skin 下拉选择、Sprite 数量及首张 Sprite 预览；新建或缺失选择的 Band 初始指向 `Skin02`。
4. `World3-Entry` 的 7 个 Band 已写入确认后的 Skin 映射；`BottomBank`、`CenterTopRight`、`CenterMiddle` 均为 `Skin02`。
5. Play Mode 验证确认所有动态 Piece 均只使用自身 Skin 对应的 `Cloud_RowXX_*` Sprite，未出现非云素材或旧 `sprites` 回退。
