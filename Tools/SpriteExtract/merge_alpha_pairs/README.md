# merge_alpha_pairs

`merge_alpha_pairs.sh` 是一个批处理工具，用来把：

- 彩色原图，例如 `NAME_raw.jpg`
- 灰度 alpha 遮罩图，例如 `NAME_alpha.jpg`

合成为：

- 带透明通道的 `NAME.png`

脚本文件位于：

`Tools/SpriteExtract/merge_alpha_pairs.sh`

## 功能说明

对于每一组匹配到的 `raw + alpha` 文件，脚本会执行以下步骤：

1. 按照配置的后缀规则查找文件。
2. 校验原图和 alpha 图的尺寸是否一致。
3. 使用 `ffmpeg` 将原图的 RGB 信息与灰度遮罩合成为 alpha 通道。
4. 输出 RGBA 格式的 PNG 文件。

遮罩规则如下：

- 白色 = 不透明
- 黑色 = 透明
- 灰色 = 半透明

## 文件命名规则

默认情况下，脚本会查找：

- `NAME_raw.jpg`
- `NAME_alpha.jpg`

并输出：

- `NAME.png`

输入文件扩展名不一定必须是 JPG。脚本也支持以下格式：

- `.png`
- `.jpg`
- `.jpeg`
- `.webp`
- `.bmp`
- `.tif`
- `.tiff`

你也可以通过 `--raw-suffix` 和 `--alpha-suffix` 自定义后缀。

## 依赖要求

脚本依赖以下工具：

- `bash`
- `ffmpeg`
- `ffprobe`

通常 `ffprobe` 会随 `ffmpeg` 一起安装。

## 安装说明

### macOS

macOS 一般自带 `bash`，但通常不会默认安装 `ffmpeg`。

可以使用 Homebrew 安装：

```bash
brew install ffmpeg
```

安装完成后，执行以下命令确认：

```bash
bash --version
ffmpeg -version
ffprobe -version
```

### Linux

大多数 Linux 发行版默认自带 `bash`。

Ubuntu 或 Debian：

```bash
sudo apt update
sudo apt install -y ffmpeg
```

Fedora：

```bash
sudo dnf install -y ffmpeg
```

Arch Linux：

```bash
sudo pacman -S ffmpeg
```

安装完成后，执行以下命令确认：

```bash
bash --version
ffmpeg -version
ffprobe -version
```

### Windows

当前脚本是 Bash 脚本，不能直接在原生 `cmd.exe` 或 PowerShell 中运行。

Windows 下可用的运行方式包括：

- `Git Bash`
- `WSL`
- `MSYS2`

同时还需要保证 `ffmpeg` 和 `ffprobe` 已安装并且在 `PATH` 中可用。

推荐做法：

1. 安装 `Git for Windows`，然后在 `Git Bash` 里运行脚本。
2. 或安装 `WSL`，再在 WSL 环境里安装 `ffmpeg`。

如果你需要原生 Windows 版本，建议单独写一个 PowerShell `.ps1` 脚本，而不是直接使用当前 Bash 脚本。

## 基本用法

在项目根目录执行：

```bash
bash Tools/SpriteExtract/merge_alpha_pairs.sh --input-dir .
```

这条命令会扫描当前目录，并将输出 PNG 写到源文件旁边。

## 常见示例

处理单个目录，并将 PNG 输出到源文件所在目录：

```bash
bash Tools/SpriteExtract/merge_alpha_pairs.sh \
  --input-dir Assets/Images/Cannons
```

输出到单独目录：

```bash
bash Tools/SpriteExtract/merge_alpha_pairs.sh \
  --input-dir Assets/Images/Cannons \
  --output-dir Assets/Images/CannonsPng
```

递归扫描子目录，并在输出目录中保留相对目录结构：

```bash
bash Tools/SpriteExtract/merge_alpha_pairs.sh \
  --input-dir Assets/Images/Cannons \
  --output-dir Assets/Images/CannonsPng \
  --recursive
```

覆盖已存在的 PNG 文件：

```bash
bash Tools/SpriteExtract/merge_alpha_pairs.sh \
  --input-dir Assets/Images/Cannons \
  --overwrite
```

仅预览将要处理哪些文件，不实际生成输出：

```bash
bash Tools/SpriteExtract/merge_alpha_pairs.sh \
  --input-dir Assets/Images/Cannons \
  --dry-run
```

自定义后缀：

```bash
bash Tools/SpriteExtract/merge_alpha_pairs.sh \
  --input-dir Assets/Images/Cannons \
  --raw-suffix _color \
  --alpha-suffix _mask
```

## 命令行参数

```text
--input-dir DIR       包含 raw/alpha 配对文件的目录。默认值：.
--output-dir DIR      输出 PNG 的目录。默认值：与 input-dir 相同
--raw-suffix TEXT     原图文件名后缀，不含扩展名。默认值：_raw
--alpha-suffix TEXT   alpha 文件名后缀，不含扩展名。默认值：_alpha
--recursive           递归扫描子目录
--overwrite           覆盖已存在的输出文件
--dry-run             只打印计划处理内容，不真正执行
--help                显示帮助信息
```

## 示例

如果目录里有以下文件：

```text
cannons_raw.jpg
cannons_alpha.jpg
```

执行：

```bash
bash Tools/SpriteExtract/merge_alpha_pairs.sh --input-dir .
```

输出结果：

```text
cannons.png
```

## 故障排查

### `ffmpeg not found in PATH`

说明系统找不到 `ffmpeg`。请先安装 `ffmpeg`，并确保其可执行文件所在目录已加入 `PATH`。

### `ffprobe not found in PATH`

说明系统找不到 `ffprobe`。通常安装 `ffmpeg` 后会一并提供 `ffprobe`。

### `Input directory does not exist`

说明 `--input-dir` 指定的目录不存在。请检查路径是否正确，以及当前执行命令的位置是否符合预期。

### `Skip: missing alpha`

说明脚本找到了原图，但没有找到符合命名规则的 alpha 文件。

### `Skip: multiple alpha candidates`

说明同一个原图匹配到了多个 alpha 文件。需要删除重复文件，或者收紧命名规则。

### `Skip: size mismatch`

说明原图和 alpha 遮罩图的宽高不一致。两者必须完全同尺寸。

### 输出边缘不干净

如果 alpha 遮罩图使用的是 JPEG 格式，边缘可能出现压缩伪影，因为 JPEG 是有损格式。条件允许时，建议优先使用 PNG 作为遮罩源图。

## 补充说明

- 输出格式始终为带透明通道的 `PNG`。
- 如果输出文件已存在，默认会跳过，除非显式指定 `--overwrite`。
- 在 `--recursive` 模式下，输出目录会保留输入目录中的相对目录结构。
