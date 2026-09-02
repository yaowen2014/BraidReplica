# KC027 · Multi Layer Parallax Background

## Issue #157 回归验证

此场景的 `DelayedFiniteAccent` 使用 `ActivationMode = ActivateNearViewport`。运行时左上角会显示其激活状态、当前 Local X 与激活时的相机位移基准。

1. 向右移动玩家，直到面板中的 `Activation` 从 `Waiting` 变为 `Activated`。
2. 继续向右移动一小段，确认图层已产生视差位移。
3. 按住左或右 `Shift` 回溯，直至玩家回到触发距离之外的历史位置。
4. 验证状态回到 `Waiting`，Local X 回到同一历史帧的位置，回溯期间数值不会被实时视口逻辑继续推进。
5. 松开 `Shift` 后继续向右移动，确认图层在再次接近时正常激活，且没有跳位、累积偏移或闪烁。

## 重建

在 Unity 菜单中选择 `Tools > KC027 > Build Or Rebuild Multi Layer Parallax Background Validation Scene`。
