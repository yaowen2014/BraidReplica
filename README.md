# BraidReplica

一个使用 Unity 制作的 2D 平台解谜 Demo，复刻《Braid》的时间回溯玩法。跳跃、攀爬、操作机关，再让时间倒流，尝试另一种解法。

**[下载 Windows 试玩版](https://github.com/yaowen2014/BraidReplica/releases/download/0.1/BraidReplica-Demo-v0.1.0-Windows-x64.zip.zip)** · **[观看演示视频](https://www.bilibili.com/video/BV1Vg1YzyELu/)** · [版本说明](https://github.com/yaowen2014/BraidReplica/releases/tag/0.1) · [反馈问题](https://github.com/yaowen2014/BraidReplica/issues)

![BraidReplica 游戏画面：玩家、敌人、梯子与多层平台组成的解谜关卡](Docs/Images/BraidReplica_Gameplay.png)

目前完成 **World2 和 World3**，已在 **Windows** 上测试。拼图碎片可以收集，暂不支持拼图交互。

## 下载与开始游戏

试玩无需安装 Unity 编辑器。

1. 下载 [Windows x64 试玩包（约 143 MB）](https://github.com/yaowen2014/BraidReplica/releases/download/0.1/BraidReplica-Demo-v0.1.0-Windows-x64.zip.zip)。
2. 将压缩包完整解压到一个文件夹。
3. 双击 **`BraidReplica.exe`** 启动游戏。请保留同目录下的 `_Data` 文件夹和其他依赖文件。

也可以前往 [Releases 页面](https://github.com/yaowen2014/BraidReplica/releases) 获取版本信息。在 Assets 中选择单独上传的 Windows 试玩包；`Source code (zip)` 和 `Source code (tar.gz)` 是源码，不是可直接运行的游戏。

## 基本操作

使用键盘游玩，交互位置以游戏内提示为准。

| 操作 | 按键 |
| --- | --- |
| 左右移动 | `A` / `D` 或 `←` / `→` |
| 跳跃 | `Space` |
| 攀爬 | 在可攀爬区域按 `W` / `S` 或 `↑` / `↓` |
| 进门、操作拉杆 | 在交互位置按 `W` 或 `↑` |
| 时间回溯 | 按住左或右 `Shift`，松开恢复正常游戏 |
| 调整时间控制速度 | 按住 `Shift` 时，按 `W` / `↑` 或 `S` / `↓` |
| 打开 / 关闭系统菜单 | `Esc` |

第一次游玩可以先移动、跳跃，再按住 `Shift`，观察角色和周围物体如何回到之前的状态。

## 可以体验什么

- **时间回溯解谜**：让角色、敌人和机关回到过去，在同一段关卡中尝试不同的行动顺序。
- **回溯免疫机制**：观察免疫对象与普通对象在时间倒流时的差异，利用它们之间的关系解谜。
- **平台与机关交互**：通过跳跃、攀爬、钥匙与门、拉杆和移动平台，探索关卡路径并收集碎片。
- **随时间变化的声音**：留意时间控制期间音乐和音效的变速、倒放，以及恢复正常游戏后的变化。

## 当前范围

这是用于作品展示与技术交流的 Demo。

| 内容 | 当前状态 |
| --- | --- |
| 关卡 | 完成 World2、World3 |
| 拼图碎片 | 支持收集，尚未实现拼图交互 |
| 试玩平台 | 提供 Windows x64 包，已在 Windows 测试 |
| 原作完整内容 | 本 Demo 仅覆盖上述范围 |

## 反馈问题

欢迎通过 [GitHub Issues](https://github.com/yaowen2014/BraidReplica/issues) 反馈卡关、异常或体验建议。报告问题时，请尽量附上：

- 试玩版本和 Windows 版本。
- 问题所在关卡，以及出现问题前的操作步骤。
- 预期结果与实际表现；截图或录屏也很有帮助。

## 从源码运行

如果希望查看实现或在编辑器中运行，请使用 **Unity 6000.3.12f1**（见 [ProjectVersion.txt](ProjectSettings/ProjectVersion.txt)）。

1. 克隆仓库：

   ```bash
   git clone https://github.com/yaowen2014/BraidReplica.git
   ```

2. 在 Unity Hub 中添加仓库根目录，用上述版本打开工程。
3. 等待 Unity 完成资源导入和 Package Manager 依赖解析。工程依赖见 [Packages/manifest.json](Packages/manifest.json)，其中的本地包位于 `Packages/` 下。
4. 打开 [`Assets/Scenes/Main/Main.unity`](Assets/Scenes/Main/Main.unity)，进入 Play Mode。

源码导入需要联网获取 Unity 包。以上为当前工程配置对应的启动步骤，具体试玩内容以发布包为准。

## 技术与工程导航

项目围绕时间回溯实现世界状态恢复、动态实体生命周期与对象引用处理，并使用 PCM 音频调度与混音支持变速和倒放。关卡编辑工具和独立验证场景用于开发与检查这些行为。

| 入口 | 内容 |
| --- | --- |
| [正式游戏场景](Assets/Scenes/Main/) | 主入口、World2 与 World3 关卡 |
| [公共玩法代码](Assets/Common/Scripts/) | 玩家、敌人、机关与关卡流程 |
| [回溯系统](Assets/Common/Scripts/Rewind/) | 实体身份、关键帧历史与状态通道 |
| [音频系统](Assets/Common/Scripts/Audio/) | PCM 播放、调度与混音 |
| [KnowledgeChecks](Assets/KnowledgeChecks/Checks/) | 针对单个机制或技术概念的独立验证场景 |
| [回溯 Editor 测试](Assets/Common/Tests/Editor/Rewind/) | 状态恢复、生命周期及相关行为测试 |
| [工程文档](Docs/README.md) | 执行记录、技术知识与协作指南 |

## 开发背景与致谢

感谢《Braid》带来的玩法与美术启发。本项目是对其玩法与表现的复刻实践，并非逆向工程，也不是《Braid》官方作品。原作玩法设计及相关第三方素材不作为本人的原创成果。

仓库目前未提供项目级 LICENSE；所含第三方组件与素材的许可应分别查看其原有说明。
