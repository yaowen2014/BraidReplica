# KC044 Rewind Immunity Support Surface

## 场景路径

`Assets/KnowledgeChecks/Checks/KC044_RewindImmunitySupportSurface/Scenes/KC044_RewindImmunitySupportSurface.unity`

## 验证步骤

1. 开始时玩家站在左侧受保护的 `SolidObstacle` 顶部。按住 `Shift`，确认玩家位置不回退。
2. 离开该障碍物，站到中间未添加组件的平台上后按住 `Shift`，确认玩家正常回退。
3. 走到右侧受保护的 `SolidMovingPlatform` 顶部。持续按住 `Shift` 至少数个物理帧，确认玩家不会在首帧后重新回退；平台仍按其自身历史位置回退。
4. 与最右侧受保护的墙体侧面接触后按住 `Shift`，确认玩家仍会回退。
5. 从一个受保护的顶部表面移动到另一个受保护的顶部表面，确认玩家持续不受回溯影响；离开全部受保护表面后立即恢复回溯。

## 重建

在 Unity 菜单中执行：

`Tools/KC044/Build Or Rebuild Rewind Immunity Support Surface Scene`
