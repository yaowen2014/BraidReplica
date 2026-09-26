# Ladder 贴地检查工具 实现说明

## 背景

Ladder（`VariableHeightLadder`）的下边界如果比下方 SolidTerrain 的顶面高几厘米，看上去仍然"贴地"，
但玩家站在那块地面上**无法起攀**，必须跳一下才能抓住。原因在
`ClimbableZone.CanEnterClimbFromVerticalBounds()`：

```csharp
var zoneBottomY = triggerCollider.bounds.min.y;
var result = playerBounds.min.y >= zoneBottomY - BottomEntryTolerance;   // 容差 0.01
```

也就是玩家碰撞盒下沿必须落在 Ladder 下边界之上 1cm 以内。因此 **gap（Ladder 下边界 − 地形顶面）
只要大于 0.01 就会失败**；而 gap 小于 0.2 时肉眼很难看出是"没贴地"，是最容易被漏掉的一类放置问题。

原先这个检查是一次性 REPL 脚本，本文记录把它固化成的编辑器工具。

## 工具位置与入口

| 文件 | 作用 |
| --- | --- |
| `Assets/Common/Editor/Environment/LadderGroundingScanner.cs` | 扫描与判定逻辑（纯数据，可被 REPL/测试直接调用） |
| `Assets/Common/Editor/Environment/LadderGroundingWindow.cs` | 结果窗口（分组列表、选中实例、复制报告） |
| `Assets/Common/Tests/Editor/Environment/LadderGroundingScannerTests.cs` | 几何与阈值判定的单测 |

菜单入口：

1. `Tools/Braid Replica/Environment/Validate Ladder Grounding` —— 打开窗口；
2. `Tools/Braid Replica/Environment/Validate Ladder Grounding (Log Report)` —— 直接扫描 Build Settings
   场景并把 Markdown 报告写到 Console（无窗口，适合脚本/CI/agent）。

窗口内：`扫描正式场景（Build Settings）`、`只扫描已打开场景`、`复制 Markdown 报告`；
每条结果右侧 `选中` 会按需打开对应场景、选中并 Ping 那个 Ladder 实例（`SceneView.FrameSelected()`）。

REPL/脚本入口：

```csharp
var result = LadderGroundingScanner.ScanBuildSettingsScenes(showProgress: false);
UnityEngine.Debug.Log(LadderGroundingScanner.ToMarkdown(result));
```

## 判定规则

1. 取样：以 Ladder 的攀爬区（`BoxCollider2D`）横向区间为中心，按 `SampleHalfWidth = 0.5`、
   `SampleStep = 0.1` 取 11 个 X 采样点；
2. 每个采样点求"该 X 处可能作为脚踏面的 SolidTerrain 顶面"：取**不高于 Ladder 下边界的最高顶面**
   （也就是"下方最近的地形"）；
3. 如果 Ladder 下边界那个点本身落在某个地形实体内部，该采样点记为**嵌入**，不参与 gap 统计
   （梯子埋进地形/平台里属于正常）；
4. `gap = 下边界 − 地形顶面`，取所有采样点里最大的那个作为该 Ladder 的判定值；
5. 分类（`LadderGroundingClassification`）：

| 分类 | 条件 | 含义 |
| --- | --- | --- |
| `Suspicious` | `起攀容差 < gap < SuspiciousMaxGap`（默认 `0.01 < gap < 0.2`） | 看着贴地，实际 Grounded 起攀不了 |
| `WideGap` | `gap >= SuspiciousMaxGap` | 间隙明显，通常是有意放置 |
| `FlushOrEmbedded` | `gap <= 起攀容差`，或全部采样点嵌入地形 | 正常 |
| `NoTerrainBelow` | 攀爬区下方测不到任何 SolidTerrain | 悬空，或脚踏面不是 SolidTerrain |

`SolidTerrain` 的判定依据是 `SolidObstacleMarker`（`SolidTerrain2D`、部分平台块都带这个标记）。
非地形的实体碰撞体（单向平台、Key、门等）不参与 gap，只作为参考信息随行输出。

## 只读保证

1. 场景：只对"本来没打开"的场景做**加性打开**，扫完立即关闭；用户已经打开的场景原地扫描、不关；
   全程不保存、不 `SetDirty`；若临时场景意外变成 dirty，会打警告并直接丢弃关闭。
2. 几何：全部用碰撞体几何（Polygon / Box / Edge，其余退化到包围盒）计算，**不使用 `Physics2D` 查询**，
   因此不会像射线方案那样误命中其它已加载场景里的同名碰撞体。
3. 复核：工具跑完整轮 Build Settings 扫描后，11 个关卡场景文件 md5 与本轮扫描前一致。

## 单测覆盖

`LadderGroundingScannerTests`（6 例）：

1. 盒子顶面在横向范围内取值、范围外返回 `NaN`；
2. 多边形顶面沿斜边取值；
3. EdgeCollider 顶面取该 X 处最高的边；
4. gap 分类的阈值边界（`≤0.01` 正常、`0.011` 可疑、`0.2` 起算明显间隙、负值=嵌入）；
5. `SolidObstacleMarker` 决定是否算 SolidTerrain；
6. `ContainsPoint` 正确识别"Ladder 下边界埋进地形"。

## 首次运行结果（2026-09-26，Build Settings 15 个场景 / 35 个 Ladder）

| 分类 | 数量 |
| --- | --- |
| `Suspicious` | 2 |
| `WideGap` | 5 |
| `FlushOrEmbedded` | 28 |
| `NoTerrainBelow` | 0 |

`Suspicious` 两个实例（共同成因：梯子脚下的地面是斜的/带台阶，攀爬区左端地面比下边界低）：

1. `World2-Hunt` → `VariableHeightLadder`（根对象，坐标 (−3.35, −2.12)）：下边界 −2.120，
   最坏 X = −3.85（攀爬区左沿），下方 `Ground/SolidTerrain2D` 顶面 −2.1525，gap **0.0325**；
   逐点 gap `0.032, 0.012, 嵌入 ×9`。
2. `World3-Tingling` → `Puzzle1/Ladder (3)`（坐标 (−2.31, 0.33)）：下边界 0.330，
   最坏 X = −2.81，下方 `FloatingPlatformChunk_01/SolidTerrain2D` 顶面 0.3081，gap **0.0219**；
   逐点 gap `0.022, 0.008, 嵌入 ×9`。

这两处不能简单整体下移（右侧已经嵌入），应把梯子左移或把左端脚踏面补齐到与下边界齐平。

> 上表是 2026-09-26 本轮扫描的输出，只作为工具可用性的对照：同一批场景里同时存在手工调
> 梯子的改动（未纳入本工具提交），所以复跑结果会随之变化——判定请以当时的扫描输出为准。

## 局限

1. 只检查 `SolidTerrain`；如果某个梯子的脚踏面是单向平台/移动平台等非标记实体，会落到
   `NoTerrainBelow` 或 `WideGap`，需要人工判断（报告里会带上该 X 处最近实体的名字）。
2. 采样只在攀爬区横向范围内（±0.5）。玩家必须与攀爬区有足够重叠才能起攀，因此范围外的地形不参与判定。
3. "嵌入"是按 Ladder 下边界那个点是否落在地形内部判断的；如果梯子下边界正好贴在斜面上，
   一部分采样点会判成嵌入、另一部分判成 gap，这正是斜坡上的真实情况。
4. 工具只定位实例、给出数据，不自动修改场景——调整仍由人工完成（与 LadderRebuildUtility 的显式重建入口区分开）。
