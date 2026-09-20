# KC062 TimeRewind 最近帧导出执行计划

## 背景与目标

KC062 已能通过运行时面板和 `TimeRewindDebuggerWindow` 查看单一目标帧，但定位跨帧问题时，仍缺少可一次性查看一段历史窗口的只读证据。

本计划为 KC062 增加按需导出能力：开发者按快捷键后，将全局时间线中最近保留的帧导出为同时具备人类可读摘要和原始 payload 的 JSON 文件。导出必须是只读操作，不能捕获新帧、恢复帧、截断分支或修改任何业务状态。

## 范围

包含：

- KC062 Play Mode 的最近帧 JSON 导出；
- `TimeRewindDebuggerWindow` 的相同只读导出入口；
- 最近 120 帧与完整当前历史窗口两种导出范围；
- 全局帧、实体生命周期、重建配方、通道摘要与原始 payload 导出；
- 常用框架通道的可读摘要（至少 Transform、Rigidbody2D）。

不包含：

- 每帧自动落盘；
- 改写或修复任意历史数据；
- CSV 作为权威导出格式；
- 面向正式玩家的输入设置或存档功能；
- 性能、GC 和长期磁盘空间预算优化。

## 交互设计

| 入口 | 行为 | 导出范围 |
| --- | --- | --- |
| `F12` | 导出最近保留的 120 个实际帧 | 当前帧及其之前最多 119 帧 |
| `Shift + F12` | 导出当前完整保留历史窗口 | 从最早保留帧到当前帧 |
| Time Rewind Debugger 按钮 | 输入/选择 N 后导出最近 N 帧 | N 由窗口指定 |

`F6`–`F10` 已用于 KC062 诊断，因此使用 `F12` 避免与已有流程重叠。导出执行期间应显示“已导出路径”或明确失败原因；不得占用或重置 F6/F8/F9 的记录状态。

默认 120 帧在 `fixedDeltaTime = 0.02` 时约为 2.4 秒，仅作为快速定位窗口；完整窗口导出用于检查长跨度回退、分支与生命周期问题。

## 数据来源与只读边界

1. 在 `TimeRewindManager` 增加只读 API，将当前保留的实际 FrameId 复制到调用方提供的列表，或返回不可变副本。
   - 不得以数值区间猜测 FrameId，因为分支截断后 FrameId 可能存在空洞。
   - 不得暴露可修改管理器内部 `timelineFrameIds` 的集合。
2. 导出器只调用：
   - 帧 ID 只读 API；
   - `TryInspectGlobalFrame(frameId, out inspection)`；
   - 已分离的 `RewindFrameInspection` 内容。
3. 严禁导出流程调用：
   - `TryRestoreGlobalFrame`；
   - `SetRewinding`；
   - 捕获、裁剪、分支截断、实体注册或工厂重建 API。

## 文件与路径

输出目录固定为：

`Library/TimeRewindDiagnostics/`

原因：

- `Library` 不会被 Unity 当作资产导入；
- 不进入版本控制，不污染项目资源目录；
- 可由本机开发工具直接读取。

文件名格式：

`KC062_yyyyMMdd_HHmmss_frames_<firstFrameId>_<lastFrameId>.json`

导出成功后，KC062 `Summary` 和 Unity Console 均输出绝对路径。目录不存在时创建目录；文件写入失败时保留原始异常信息并报告失败，不影响运行中的时间线。

## JSON 格式

顶层建议格式：

```json
{
  "schemaVersion": 1,
  "scene": "KC062_TimeRewindAuthoritativeWorldState",
  "exportedAtUtc": "2026-09-17T00:00:00.000Z",
  "requestedFrameCount": 120,
  "exportedFrameCount": 120,
  "firstFrameId": 820,
  "lastFrameId": 939,
  "frames": []
}
```

每个 `frame` 包含：

- `frameId`、`keyframeFrameId`、`segmentOffset`；
- `entities` 数组。

每个实体包含：

- `entityId`、`isExist`；
- `rebuildRecipe`：FactoryKey、Asset/SceneBindingKey、GeneratorEntityId、ParentEntityId、SpawnSequence、InitializationKey；
- `existenceIntervals` 与当前关键帧段内 `lifecycleChanges`；
- `baselineChannels`、`targetDifferenceChannels`、`resolvedChannels`。

每个通道包含：

- `channelId`、`version`、`payloadByteCount`；
- `payloadBase64`，作为精确、可机读的原始证据；
- `summary`，作为可读摘要。

首批 `summary` 解码规则：

| 通道 | 摘要字段 |
| --- | --- |
| `unity.transform/v1` | localPosition、localRotation、localScale |
| `unity.rigidbody2d/v1` | position、rotation、linearVelocity、angularVelocity、gravityScale、constraints |
| 其他业务通道 | 默认仅输出通道元数据与 Base64；后续可按定位价值增加解码器 |

若 payload 无法按当前版本解码，仍必须输出原始 Base64，并把摘要标记为 `decodeError`；不能中止整份文件导出。

## 实现步骤

1. 在 `TimeRewindManager` 提供受控的保留 FrameId 只读复制 API，并补充单元测试：返回顺序、分支截断后的空洞、返回集合与内部集合隔离。
2. 新增公共但不参与游戏状态的 `TimeRewindFrameExport` 工具：
   - 接收 manager、帧 ID 集合、导出参数；
   - 构建 DTO，不直接序列化 Unity 对象引用；
   - 通过 `JsonUtility` 或明确的序列化 DTO 写入 JSON；
   - 提供通道摘要解码器与 decode-error 兜底。
3. 在 `KC062GlobalFrameDiagnostics` 中处理 `F12` 与 `Shift+F12`：
   - F12 选择最近 120 个实际保留帧；
   - Shift+F12 选择完整实际保留帧列表；
   - 导出完成后仅更新 `Summary` 文本。
4. 在 `TimeRewindDebuggerWindow` 增加“Export recent N frames”按钮与数量输入框，复用同一导出工具，不复制 JSON 组装逻辑。
5. 在 KC062 运行时面板增加当前导出提示：最近导出路径、导出范围及失败信息；不将文件内容渲染到 Game View。
6. 更新 KC062 README 或测试矩阵，记录快捷键、默认帧数、文件路径和只读约束。

## 自动化验证

1. 编辑器测试：
   - 捕获具有关键帧、差分、生命周期变化的帧；
   - 导出最近 N 帧；
   - 解析 JSON 并断言 FrameId 顺序、帧数、关键帧信息、实体存在状态、Base64 payload 与 `TryInspectGlobalFrame` 一致。
2. 分支测试：
   - 从早期帧恢复并产生分支；
   - 导出后断言被截断未来帧不在 JSON 中。
3. 隔离性测试：
   - 导出前后比较 CurrentTimelineFrameId、历史统计、实体状态与通道 payload；
   - 断言导出不调用恢复或捕获路径。
4. KC062 Play Mode：
   - 运行 F10 生成完整历史；
   - 按 F12；
   - 验证 `Library/TimeRewindDiagnostics` 出现文件，Summary 报告路径，F10 既有回归仍可通过。
5. 手工可读性检查：
   - 打开 JSON；
   - 确认 Transform/Rigidbody 摘要无需 Base64 解码即可判断跨帧变化；
   - 确认已销毁/未出生实体、重建配方与通道差分均可定位。

## 验收标准

- F12 可在 KC062 Play Mode 中导出最近 120 个真实保留帧；不足 120 帧时导出全部可用帧。
- Shift+F12 可导出完整当前历史窗口，且不包含被分支截断的未来帧。
- 每一导出帧均与 `TryInspectGlobalFrame` 的只读结果一致。
- JSON 同时具备稳定的原始 Base64 payload 和 Transform/Rigidbody 可读摘要。
- 导出不会改变当前帧、时间速度、回溯开关、历史统计、实体物化状态或业务状态。
- Time Rewind Debugger 与 KC062 F10 既有功能保持可用。
