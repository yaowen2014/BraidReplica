# Issue #238：画面框生效时回溯滤镜抛 Render Graph 异常——执行计划

## 目标

让回溯全屏滤镜在「活动颜色目标是系统 backbuffer」的相机上也能正常录制与执行：

- `LetterboxBarCamera`（#235 画面框的兜底清屏相机）每帧不再抛 `ArgumentException` 与 `Render Graph Execution error`，其整帧恢复渲染；
- 世界相机（camera color 路径）的滤镜表现与修复前逐帧一致；
- 不改变相机目标选择、不改 #235 的相机结构、不改滤镜材质与 Shader。

## 背景与根因（Issue #238 已确认）

1. `CameraLetterboxService.CreateBarCamera()`（`Assets/Common/Scripts/Camera/CameraLetterboxService.cs:284`）创建的 `LetterboxBarCamera`：`allowHDR = false`、`cullingMask = 0`、`SolidColor` 清屏、`depth = -100`、无 `targetTexture`，直接渲染到系统 backbuffer。
2. URP 2D Renderer 只在满足 `requiresColorTexture` 条件时才创建 camera color（`Renderer2DRendergraph.cs:181`），否则 `activeColorID = ActiveID.BackBuffer`（同文件 `439-459`）。
3. backbuffer 用带 `RenderTargetInfo` 的重载导入，`validDesc = false`（`RenderGraphResourceRegistry.cs:507-545`、`629-650`）。
4. 滤镜用 `renderGraph.GetTextureDesc(resources.activeColorTexture)` 取描述（`Assets/Common/Scripts/Rendering/RewindFullscreenRendererFeature.cs:315`）→ 命中 `validDesc = false` → 抛异常（`RenderGraphResourceRegistry.cs:835`）。
5. 异常发生在录制阶段，被 `UniversalRenderPipeline.RecordAndExecuteRenderGraph` 吞掉（`UniversalRenderPipelineRenderGraph.cs:23`）→ 该相机整帧 render graph 被丢弃、不渲染，Console 每帧一条错误。

运行时读数（Play Mode / World3-TightChannel / Game 视口 3456×2243）：

| 相机 | allowHDR | isActiveTargetBackBuffer | 活动目标 | `GetTextureDesc` |
| --- | --- | --- | --- | --- |
| `LetterboxBarCamera` | False | True | backbuffer 3456×2243 `R8G8B8A8_SRGB` | 抛 `ArgumentException`（每帧） |
| `Main Camera` | True | False | camera color 3456×1944 `B10G11R11_UFloatPack32` | OK |

## 执行中修订：方案 A 经实测不可行，最终采用方案 C

按 Issue 方案 A 先落地了「临时纹理描述符改用 `GetRenderTargetInfo`」，实测仍每帧抛同一条异常，堆栈给出了原因：

```
RenderGraphResourceRegistry.GetTextureResourceDesc (... RenderGraphResourceRegistry.cs:841)
RenderGraph.GetTextureDesc (... RenderGraph.cs:1021)
RenderGraphUtils.AddBlitPass (... RenderGraphUtilsBlit.cs:393)
RewindFullscreenRendererFeature+RewindFullscreenPass.RecordRenderGraph (... RewindFullscreenRendererFeature.cs:334)
```

`RenderGraphUtils.AddBlitPass` 内部第一步就是 `graph.GetTextureDesc(source)`（`RenderGraphUtilsBlit.cs:393`）——**源**没有完整描述符时，blit 工具本身就会抛异常。因此只要复制步骤的源是 backbuffer，任何「换一种方式构造目标描述符」的改法都无法生效；backbuffer 源根本不能走 blit 工具。

最终采用的方案 C：让该 pass 声明自己读取相机颜色，使活动颜色目标不再是 backbuffer。

### 具体改动（`Assets/Common/Scripts/Rendering/RewindFullscreenRendererFeature.cs`）

1. `Create()` 中声明输入需求：

```csharp
pass.ConfigureInput(ScriptableRenderPassInput.Color);
```

URP 2D Renderer 的 `GetRenderPassInputs` 会据此把 `requiresColorTexture` 置为 true（`Renderer2DRendergraph.cs:181`），于是该相机（含 #235 的 `LetterboxBarCamera`）拥有中间颜色纹理，`activeColorID = Camera`，`GetTextureDesc` / `AddBlitPass` 都拿到有效描述符。滤镜可见期外不 enqueue pass，因此这份额外分配只发生在效果可见期间。

2. `RecordRenderGraph` 增加防御性跳过（其余保持修复前原样）：

```csharp
if (resources.isActiveTargetBackBuffer)
{
    return;
}
```

正常路径不会命中（中间纹理保证活动目标是 camera color）；若将来别的 Renderer Feature 提前 `SwitchActiveTexturesToBackbuffer()`，这里跳过而不是抛异常导致整帧 render graph 被丢弃。

copy pass + material blit 的两段结构、Shader、材质、Renderer Feature 参数都不动；`GetTextureDesc` 的原有写法保留。

### 各方案取舍（Issue 中已记录）

- 方案 A（构造临时纹理描述符）：实测不可行，见上（blit 工具会取源描述符）。
- 方案 B（backbuffer 目标直接跳过 pass）：能消错，但目标为 backbuffer 的相机永远不参与滤镜；本工程当前只有黑边相机命中，代价可接受，但不如 C 通用。
- 方案 C（本计划采用）：`ConfigureInput(Color)` + 防御跳过。代价是效果可见期间原本没有中间纹理的相机多一次中间纹理分配与 final blit（本工程即黑边相机），换来两种目标类型都不会再复现同类错误。

## 实施步骤

0. **REPL 复位（前置）**：当前共享的 Unity REPL 求值器卡在陈旧编译错误上（任何请求都返回 `COMPILE ERROR: (1,22): Kc240AudioProbe`）。第 1 步改 `.cs` 本身就会触发脚本编译 + domain reload，从而复位求值器会话；若实施后 REPL 仍不可用，再 touch 一次脚本触发重载。
1. 按上面的片段在 `Create()` 加 `ConfigureInput(ScriptableRenderPassInput.Color)`，并在 `RecordRenderGraph` 加 backbuffer 防御性跳过。
2. `AssetDatabase.Refresh()` 后确认 `EditorUtility.scriptCompilationFailed == False`、`EditorApplication.isCompiling == False`。
3. 在 Play Mode 内按下面「验证」执行 A/B/C 三组，记录读数与截图。
4. 提交：本文件与代码同一次提交；提交信息 `fix(rendering): 回溯滤镜在 backbuffer 目标上不再抛 Render Graph 异常 (#238)`，正文三段（根因 / 取舍 / 验证结论），长数据只留在 Issue #238 评论。

## 受影响文件

| 文件 | 变更 |
| --- | --- |
| `Assets/Common/Scripts/Rendering/RewindFullscreenRendererFeature.cs` | pass 声明 `ScriptableRenderPassInput.Color`（逼出中间颜色纹理）+ backbuffer 防御性跳过 |
| `Docs/ImplementationPlans/Issue238_RewindBackbufferTarget_ExecutionPlan.md` | 本执行计划（与修复同一次提交） |

## 验证

### A. 错误消失（核心验收）

1. 复现环境：Game 视口非 16:9（画面框生效，`LetterboxBarCamera` 存在）；进入 Play Mode；每帧调用 `RewindFullscreenVisualState.Set(1f, 1f, 1f, Time.unscaledTime)` 强制滤镜可见。
2. 修复前基线：`LetterboxBarCamera` 每帧 `desc=THROW ArgumentException`，Console 刷 `Render Graph Execution error`。
3. 修复后：连续 ≥5 秒同一探针读数变为 `desc=OK`（`isBackbuffer=True`），Console 中该错误与 `ArgumentException` 计数为 0；`Main Camera` 仍为 `camera color` + `desc=OK`。

### B. 视觉与朝向

1. 世界画面回归：同一场景位置 + 同一 speed 档位（如 speed 8）截图对照修复前后，去饱和/冷色/波纹表现一致。
2. 画框外区域每帧刷新：运行时把 `LetterboxBarCamera.backgroundColor` 改成非黑（只改运行时，不动资产），确认画框外颜色每帧正常重绘、无残留像素。
3. backbuffer 路径的朝向验证（关键，因为黑边相机输出是纯色，看不出翻转）：运行时把世界相机 `Camera.main.allowHDR = false`，使其也走 backbuffer 目标，截图确认画面朝向与滤镜效果正常，随后退出 Play Mode 复原（不写场景文件）。

### C. 回归

1. 画面框不生效的配置（16:9 视口或知识验证场景）行为与修复前一致：滤镜正常、无新增错误。
2. 编辑器编译无错误；`Assets/Settings/Renderer2D.asset`、Shader、材质均无改动。
3. 收尾检查：退出 Play Mode、`Time.timeScale == 1`、`AudioListener.pause == false`、当前场景仍为用户打开的场景。

## 风险与回退

| 风险 | 说明 | 处置 |
| --- | --- | --- |
| backbuffer 的 UV 原点 | backbuffer 导入带 `textureUVOrigin`；两段 blit 的翻转是对称的（与现有 camera color 路径同结构） | 验证 B3 专门确认朝向；异常则改为按 URP `RenderingUtils.IsHandleYFlipped` 显式处理 |
| MSAA > 1 | 本次按 `RenderTargetInfo` 带上 msaaSamples/bindMS；工程当前 MSAA = 1，未覆盖实测 | 若将来开启 MSAA，单独验证；必要时按源描述符分支处理 |
| 动态分辨率 | `RenderTargetInfo` 不提供 `useDynamicScale` | 本工程未启用动态分辨率；如将来启用，另开 Issue 处理 |
| 黑边相机额外开销 | 滤镜可见期间黑边相机多两次全屏 blit；黑边颜色会随滤镜去饱和/冷色（纯黑不可见） | 可接受；若 review 要求，可改用「`cullingMask == 0` 的相机跳过 pass」作为可选优化（启发式，本计划不包含） |
| 回退 | 改动仅限 `RecordRenderGraph` 中 3 行替换为 11 行 | 单次 revert 即可 |

## 非目标

1. 不改 #235 的相机结构、不改 URP 2D Renderer 的目标选择（不引入中间纹理）。
2. 不改滤镜参数、材质、Shader、Speed 档位与 #100 的效果表现。
3. 不处理 #239（系统菜单导航，已单独修复）。

## 提交与文档约定

1. 提交信息：`fix(rendering): 回溯滤镜在 backbuffer 目标上不再抛 Render Graph 异常 (#238)`，正文含根因、取舍、验证三段，附本计划文档路径。
2. 验收标准全部在编辑器内可验证（A/B/C），因此提交信息带 `Fixes #238`；若你希望先自行目视确认，可去掉 `Fixes` 并等确认后再关闭。
3. 逐项读数、截图对照与朝向验证记录写入 Issue #238 评论，提交正文只写结论。

## 执行记录（2026-09-25）

环境：Play Mode，`World2-LeapOfFaith`，画面框生效（Game 视口 3456×2243），每帧调用 `RewindFullscreenVisualState.Set(1f, 1f, 8f, Time.unscaledTime)` 强制滤镜可见；用 `Application.logMessageReceived` 统计含 `Render Graph Execution error` / `valid descriptor` / `GetTextureResourceDesc` / `RewindFullscreenRendererFeature` 的日志条数。

| 检查 | 结果 |
| --- | --- |
| 方案 A 落地后 | 每帧仍抛 `ArgumentException`，堆栈指向 `RenderGraphUtilsBlit.cs:393` 的 `GetTextureDesc(source)` |
| 方案 C 落地后：强制效果 7 秒 | `matchedErrors = 0` |
| 黑边相机是否恢复出图 | 运行时把 `LetterboxBarCamera.backgroundColor` 改成洋红后截图，画框外颜色随之变化（修复前该帧被丢弃，颜色不可能更新），并经滤镜去饱和成灰紫 |
| 世界画面滤镜 | speed 8 档截图：波纹 + 去饱和 + 冷色正常 |
| 世界相机 `allowHDR = false` | `matchedErrors = 0`，画面正向、滤镜正常（此时中间纹理由 `ConfigureInput` 保证） |
| 关闭画面框（`SetLetterboxEnabled(false)`） | `matchedErrors = 0` |
| 滤镜关闭（`Force(false)`） | 画面与修复前一致，黑边为黑，无滤镜痕迹 |

收尾：探针脚本与临时截图已删除；退出 Play Mode 后 `Time.timeScale == 1`、`AudioListener.pause == false`。
