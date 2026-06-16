# KC032 IgnoreTimeRewind Lever Platform Linkage

## 目标

验证 `LeverSwitch2D` 与 `SolidMovingPlatform` 在以下两方面的行为：

1. `IgnoreTimeRewind` 组件的双向自动补齐
2. 时间回溯期间，lever / platform 是否按同一机关语义共同运行

## 场景路径

`Assets/KnowledgeChecks/Checks/KC032_IgnoreTimeRewindLeverPlatformLinkage/Scenes/KC032_IgnoreTimeRewindLeverPlatformLinkage.unity`

## 场景内容

场景从左到右包含四组对照：

1. `Pair_Normal`
2. `Pair_LeverOriginIgnore`
3. `Pair_PlatformOriginIgnore`
4. `Pair_BothIgnore`

每组都包含：

1. 一个 `LeverSwitch2D`
2. 一个绑定到该 lever 的 `SolidMovingPlatform`
3. 平台左右两侧的停止墙

## 预期结果

### 组件补齐

1. `Pair_Normal`：两者都不应自动获得 `IgnoreTimeRewind`
2. `Pair_LeverOriginIgnore`：lever 显式挂载后，platform 也应自动获得 `IgnoreTimeRewind`
3. `Pair_PlatformOriginIgnore`：platform 显式挂载后，lever 也应自动获得 `IgnoreTimeRewind`
4. `Pair_BothIgnore`：两者都保持 `IgnoreTimeRewind`

### 回溯行为

运行后按住 `Shift`：

1. `Pair_Normal` 的 lever / platform 应进入普通回溯链路
2. IgnoreTimeRewind 对照组的 platform 应继续运行
3. IgnoreTimeRewind 对照组的 lever 应与平台保持同一语义，不应出现一边继续运行、一边被回溯的分裂状态
4. 当玩家站在 IgnoreTimeRewind lever 范围内时，回溯期间触发交互应能验证 lever 与 platform 是否共同工作

## 重建方式

菜单：

`Tools/KC032/Build Or Rebuild IgnoreTimeRewind Lever Platform Linkage Scene`
