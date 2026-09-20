# DoorId 命名规则调整：执行计划

## 背景

当前三类门 Prefab 都基于 `LevelEntryDoor` 嵌套派生，但其 `DoorId` 的业务语义不同。现有通用规则 `{CurrentMapId}_{DoorPurpose}` 不能正确覆盖所有类型，因此需要按最外层 Prefab 来源选择生成策略。

本次调整继续保留字符串形式的 `DoorId`、`TargetMapId`、`TargetDoorId`，以兼容已有场景、Prefab 覆盖、运行时跳转、存档和校验体系。

## 命名规则

| Prefab 类型 | DoorId 生成规则 | DoorPurpose 来源 |
| --- | --- | --- |
| `LevelEntryDoor.prefab` | `{TargetMapId}_entry` | 固定为 `Entry` |
| `World2-Level-Door.prefab`、`World3-Level-Door.prefab` | `{CurrentMapId}_{DoorPurpose}` | Inspector 选择 `Entry / Exit / Custom` |
| `WorldDoor.prefab` | `{TargetWorldId}_{DoorPurpose}` | Inspector 选择 `Entry / Exit / Custom` |
| 其他或特殊门 | 保留手工字符串 | `Custom` |

`DoorPurpose` 复用现有 `DoorEndpointRole`：`Entry`、`Exit`、`Custom`。

## 实施步骤

1. 新增 DoorId 生成策略解析器。
   - 根据 `LevelDoor` 在场景中的最外层 Prefab 来源识别门类型。
   - 将生成逻辑集中在单一 API，供 Inspector、迁移工具和校验器共用。
   - 无法识别的 Prefab 或显式 `Custom` 门不生成、不覆盖字符串。

2. 调整 `LevelDoorEditor`。
   - `LevelEntryDoor`：将本门角色固定为 `Entry`，只读显示由 `TargetMapId` 推导的 DoorId。
   - `World2-Level-Door` / `World3-Level-Door`：继续由当前场景在 `SceneFlowCatalog` 中的 `MapId` 与 DoorPurpose 推导 DoorId。
   - `WorldDoor`：由 `TargetMapId` 在 `SceneFlowCatalog` 中解析目标 World，并基于其 `WorldId` 与 DoorPurpose 推导 DoorId。
   - 对 `WorldDoor` 的空目标、未知目标、目标不是 World 地图等情况给出即时错误提示。

3. 调整生成同步和构建前校验。
   - Inspector 修改配置后只同步可无歧义生成的 DoorId。
   - `SceneFlowCatalogValidator` 使用同一策略校验 DoorId，避免继续将所有门按当前 MapId 处理。
   - 保留已有的目标地图、目标门存在性与跳转合法性校验。

4. 扩展迁移工具。
   - 增加预览命令，列出各策略将更新的门及保留为 `Custom` 的门。
   - 批量迁移时只更新可无歧义推导的 DoorId/角色元数据；不改写 `TargetMapId` 和 `TargetDoorId`。
   - 保存受影响场景前输出统计，便于版本控制审查与回退。

5. 添加测试与验证。
   - 单元测试覆盖三类 Prefab 的生成规则、`Custom` 保留、无效 TargetWorldId 和目标不是 World 的错误。
   - 在 World2 / World3 的代表场景中执行迁移，再运行 `SceneFlowCatalogValidator`。
   - 验证运行时门跳转与出生位置保持不变。

## 待确认：TargetWorldId 的字符串格式

`SceneFlowCatalog` 中 World 的 `WorldId` 是数字（当前为 `2`、`3`），对应世界地图 ID 为 `world2_entry`、`world3_entry`。

推荐生成格式：

```text
world{WorldId}_{DoorPurpose}
```

示例：`world2_entry`、`world3_exit`。

若需要直接使用数字格式（例如 `2_entry`、`3_exit`），实施前应明确指定；该选择会影响 `WorldDoor.prefab` 的迁移结果和校验规则。

## 验收标准

- 三类 Prefab 在 Inspector 中显示并使用各自正确的 DoorId 规则。
- 常规门不再手填 DoorId；特殊门仍可通过 `Custom` 使用稳定的手工 ID。
- `WorldDoor` 仅允许根据有效目标 World 生成 DoorId。
- 迁移不会改变已有门的目标地图或目标门。
- 校验器可发现与所属 Prefab 规则不一致的 DoorId。
- 现有 `LevelTransitionManager` 和 `SceneFlowTransitionRequest` 的字符串接口无需修改。
