# KC063 子检查：单发音效的最短延迟

场景：`Scenes/KC063_OneShotLatency.unity`（独立场景，`Tools/KC063/Build Or Rebuild One-Shot Latency Scene` 生成）
脚本：`Scripts/KC063OneShotLatencyProbe.cs`

## 这个场景在验证什么

把"我们往 `OnPcmRead` 的 buffer 里写完一个音效"到"耳朵听到"这条链压到最短：素材在 `Awake` 里已经完整解到内存，回调里只有 `Array.Clear` + `Array.Copy` + 一次时间戳，没有混音、事件表、缓存查询、重采样和增益。屏幕上给出的数字是**进程内能算出的下限**，用来判断游戏里感受到的几百毫秒到底出在我们这条 PCM 路径，还是出在设备/驱动段。

它**不是**生产路径的替代品：不做增益、声像、重采样，也不参与回溯，结论只回答"最短能到多少"。

## 如何操作

| 输入 | 行为 |
| --- | --- |
| `空格` | 走 PCM 回调路径播放 `cannon_fire_monstar1`（预载在内存里的 PCM） |
| `F` | 原生对照：同一个常驻 clip 走 `AudioSource.PlayOneShot` |
| `R` | 清空统计 |

进 Play 后屏幕左上角一直显示：DSP buffer 配置、真实回调块大小、回调耗时、预载信息、`按键 → 写入回调` 的最近样本与 min/median/max。按键瞬间顶部会亮一条黄条，用于眼睛与耳朵对齐。

## 成功判定

1. 预载行显示 `state=Loaded` 且给出帧数/`GetData` 耗时 ⇒ 测量窗口内没有文件或解码工作；
2. 空格后 `按键 → 写入回调` 稳定在**一个回调块以内**（Best latency 下应该是几毫秒）；
3. `按键 → 写入回调 + DSP buffer 估算` 就是进程内下限；你主观听到的延迟减去它，就是设备/驱动/系统混音段；
4. `F` 对照如果和空格主观上差不多，说明瓶颈不在我们的 PCM 路径。

## 关键变量与对照

- 主变量：DSP Buffer Size 档位（Project Settings → Audio，改后需重启编辑器才生效）；
- 对照项：`F` 键的原生 `PlayOneShot`（同一素材、同一设备）；
- 干扰项：编辑器是否在前台（后台会把回调节流到约 3 次/秒）、是否蓝牙/无线耳机、Windows 音频模式（共享/独占）。

## 已知坑（都已在 HUD 上显式提示）

1. **场景必须有 AudioListener**。脚本新建的验证场景不会自动带听者：本场景第一次生成时 `Main Camera` 只有 Transform + Camera，结果两条路径（PCM 与原生）都完全听不到，而源侧一切正常（回调在跑、`state=Loaded`、素材峰值 0.991）。修复方式是让 builder 用
   `new GameObject("Main Camera", typeof(Camera), typeof(AudioListener))`，与其它 KC builder 保持一致；HUD 现在会显示 `听者： OK / ⚠ 场景里没有 AudioListener`。
2. **回调是"分批取货"而不是均匀来的**。实测每约 **400 ms** 才来一波（每波约 9 次、每次 1256 帧，平均 22.5 次/秒，交付帧率 ≈ clip 采样率的 100%）。采样写进去要等到下一波才被取走，所以"按键 → 听到"天然落在 0–400 ms。注意：这**与窗口是否聚焦无关**——用户始终点击 Game 视图内，读数不变，所以早期"后台才节流"的说法不成立，已作废。判据也相应改成"每波间隔 / 最长空档 / 交付率"，不再用"每秒回调次数"（同一个 burst 信号在 0.5 s 窗口下会读成 18/s 或 36/s，自相矛盾）。
3. `FindObjectsByType<AudioListener>()` 在本工程的编辑器与 Play 里都返回 0（World2 这种明明有听者的场景也一样），**不能**用它判断听者是否存在；自检走 `Camera.main.GetComponent<AudioListener>()` + `Resources.FindObjectsOfTypeAll<AudioListener>()`。

## 当前结论

已确认（2026-09-22）：

- DSP Buffer 已是 `256 × 4 = 21.3 ms @ 48000 Hz`（Best latency 生效）；
- 预载：`cannon_fire_monstar1` 8067 帧 / 1ch / 44100 Hz → 立体声 63 KiB，峰值 0.991，`GetData 0.7–2.8 ms`，`state=Loaded`；
- 听者：`Main Camera` 上的 AudioListener 已启用，`volume 1.00`，`pause False`；
- 触发后写入用 4 个回调完成（`writeCallbacks=4`），回调内耗时显示 `0 µs`。

待测（需要你在**前台**跑）：`按键 → 写入回调` 的 min/median/max，以及主观"按键到听到"的区间，用来判断差额是否落在设备/驱动段。
