# Issue #218 后续：交互提示改为「长显示 + 短暂淡出/淡入」执行计划

日期：2026-09-21
状态：**待确认**——用户确认后执行
关联：GitHub Issue [#218](https://github.com/yaowen2014/BraidReplica/issues/218)（实现提交 `d8514ed`）

## 一、背景

之前的实现用的是"开/关闪烁"（一个周期内 70% 时间渲染器启用、30% 完全关闭），在门内移动时容易被误读成"提示消失"，实际是闪烁进入了不可见阶段。

本次按你的要求把闪烁换成**淡出淡入**：一个 `Duration` 周期内绝大部分时间完全显示，只在末尾快速淡出到最低透明度、再淡回完全显示。

## 二、期望效果（一个 Duration 周期）

```
alpha
1.0 ┤────────────────────────────────┐            ┌────────
    │        完全显示 (80%)           │   淡入     │
0.1 ┤                                └────────────┘
    └─────────────────────────────────────────────▶ time
      0                          80%   90%        100%
                                      ↑ 淡出 (10%)
```

1. **前 80%**：`alpha = 1.0`（完全显示）；
2. **接下来 10%**：从 `1.0` 淡出到**最低透明度**（默认 0.1）；
3. **再接下来 10%**：从最低透明度淡回 `1.0`；
4. 如此循环。

## 三、可配置项（在 `InteractHint` 基类 prefab 上配置，派生 prefab 可各自覆盖）

| 字段 | 含义 | 默认 | 归属 |
| --- | --- | --- | --- |
| `cycleDurationSeconds` | 一个淡出淡入周期的 Duration | 1.0 | 用户要求可配 |
| `minimumAlpha` | 淡出阶段的最低透明度 | 0.1 | 用户要求可配 |
| `fadeOutFraction` | 周期内用于淡出的比例 | 0.1 | 附带可配（若你希望固定 10%，可设为只读常量） |
| `fadeInFraction` | 周期内用于淡入的比例 | 0.1 | 同上 |
| `useUnscaledTime` | 用 unscaled 时间驱动（冻结时也保持节奏） | true | 沿用现有 |

`timeRewindInteractHint`（`TimeRewindInteractHint.prefab`）与 `DoorInteractHint.prefab` 都是基类的变体，因此可以各自设置不同的 `Duration` / 最低透明度——这正是你要的"不同派生可以不一样"。

## 四、实现要点

1. `Assets/Common/Scripts/UI/InteractHint.cs`：
   1. 移除旧的开/关闪烁字段 `blinkVisibleFraction`，把 `blinkCycleSeconds` 改造为 `cycleDurationSeconds`（默认 1.0），新增 `minimumAlpha`（默认 0.1）、`fadeOutFraction` / `fadeInFraction`（默认 0.1）；
   2. alpha 曲线：`phase = Repeat(now, cycleDurationSeconds) / cycleDurationSeconds`；
      - `phase < 1 - fadeOut - fadeIn` → `alpha = 1`；
      - 淡出段 → `alpha = Lerp(1, minimumAlpha, t)`；
      - 淡入段 → `alpha = Lerp(minimumAlpha, 1, t)`；
   3. **乘算**到各渲染器的原始 alpha：进入时缓存 `SpriteRenderer.color.a` 与 `TMP_Text.alpha`，每帧写回 `原始 alpha × 曲线值`，避免覆盖美术在 prefab 里设定的透明度；
   4. 不再 `enabled` 开关渲染器（消除"整块消失"的观感）；
   5. `Show()` 时把相位重置到周期起点（出现瞬间一定是完全显示），`Hide()` 仍关闭对象。
2. 重新执行 `Tools/UI/Build Interact Hint Prefabs`，让新字段序列化进三个 prefab，便于在 Inspector 里配置与变体覆盖（工具本身已是非破坏式）。
3. 基类 API（`Show` / `Hide` / `SetVisible`）与头顶跟随逻辑保持不变。

## 五、执行步骤（确认后）

1. 改 `InteractHint.cs`（字段与 alpha 曲线）。
2. 重新运行 builder，确认三个 prefab 与 catalog 校验通过、新字段出现在 prefab 上。
3. Play 模式复测（见第六节），记录 alpha 曲线采样数据。
4. EditMode 全量对基线（**175 通过 / 3 既有失败**）。
5. 提交：`feat(ui): 交互提示改为长显示 + 短暂淡出淡入，并支持配置 Duration 与最低透明度 (#218)`，正文写取舍与验证结论，长文引用本计划。

## 六、验收标准与验证数据

1. **曲线正确**：逐帧采样提示的 alpha，输出一个周期内的"完整显示时长 / 淡出时长 / 最低 alpha / 淡入时长"。默认配置应为：完整显示 ≈0.80s、淡出 ≈0.10s、最低 alpha ≈0.10、淡入 ≈0.10s。
2. **可配置**：把 `cycleDurationSeconds` 改成 0.3、`minimumAlpha` 改成 0.3 后复测，读数应变为 0.24 / 0.03 / 0.30 / 0.03（±一帧）。
3. **prefab 可配**：三个 prefab 上都能在 Inspector 看到并修改这两个字段，且分别设置不同值时互不影响（变体覆盖生效）。
4. **不再整块消失**：整个周期内渲染器始终启用，只有 alpha 变化；门内移动时不会再出现"提示消失"的观感。
5. **不回归**：进门提示与时间回溯提示的显示条件、头顶跟随、互斥关系与之前验证一致；EditMode 结果与基线一致；收尾自查 `timeScale == 1`、音频未暂停、不在 Play 模式。

## 七、风险与回滚

1. 字段重命名会丢掉旧 prefab 里的序列化值（`blinkCycleSeconds` / `blinkVisibleFraction`），但新默认值（1.0 / 最低 0.1）与当前观感等价，重新运行 builder 后即写入新字段。
2. 在 prefab 上手动设过非 1 的透明度时，采用"乘算原始 alpha"保证不被覆盖；若美术希望淡出到绝对透明度而非比例值，需要另外约定（当前按比例实现）。
3. 回滚：改动集中在 `InteractHint.cs` 与三个 prefab，`git revert` 单个提交即可。

## 八、待确认

1. `fadeOutFraction` / `fadeInFraction` 是否也开放为字段（默认各 10%）？还是固定 10%、只开放 `Duration` 与最低透明度？
2. 最低透明度是按**比例**乘算（保留美术设定的基础透明度），还是按**绝对值**设置（直接写成 0.1）？建议按比例。
