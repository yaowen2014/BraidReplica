# Codex 双账号配置快速切换脚本

## 需求名称

Codex 双账号配置快速切换脚本

## 背景

当前本机存在两套 Codex 账号配置：

1. `gptplus`
2. `aicodemirror`

这两套账号的差异主要体现在以下两个配置文件：

1. `~/.codex/config.toml`
2. `~/.codex/auth.json`

为了避免每次手动复制、重命名和覆盖配置文件，希望提供一个本地脚本，用于在两套账号之间快速切换。

## 目标

提供一个可直接在本机执行的切换脚本，使用户能够在 `gptplus` 和 `aicodemirror` 两个账号配置之间快速切换。

切换后，`~/.codex/` 下的当前生效配置应更新为所选账号对应的备份文件内容。

## 备份文件约定

用户会提前准备两套备份文件：

### `gptplus`

1. `~/.codex/config.toml.gptplus`
2. `~/.codex/auth.json.gptplus`

### `aicodemirror`

1. `~/.codex/config.toml.aicodemirror`
2. `~/.codex/auth.json.aicodemirror`

## 核心规则

1. 脚本当前只支持两个选项：
   - `gptplus`
   - `aicodemirror`
2. 当用户选择某个账号时，脚本应将该账号对应的备份文件覆盖到当前生效文件：
   - `~/.codex/config.toml`
   - `~/.codex/auth.json`
3. 切换逻辑必须同时处理 `config.toml` 和 `auth.json`，不能只切一个。
4. 如果所选账号对应的备份文件不存在，脚本应报错并终止，不执行部分切换。
5. 脚本执行完成后，应明确提示当前已切换到哪个账号。

## 交互方式

脚本运行后，应让用户选择当前要使用的账号。

当前仅需要提供两个固定选项：

1. `gptplus`
2. `aicodemirror`

可接受的交互形式包括：

1. 运行脚本后显示菜单并让用户输入选择
2. 通过命令行参数传入账号名

本次需求优先目标是“能稳定切换”，不要求复杂交互。

## 功能说明

### 1. 账号选择

用户执行脚本后，脚本应允许选择目标账号：

- 选择 `gptplus`
- 选择 `aicodemirror`

### 2. 配置覆盖

当选择目标账号后，脚本执行以下覆盖操作：

#### 选择 `gptplus` 时

1. `~/.codex/config.toml.gptplus` -> `~/.codex/config.toml`
2. `~/.codex/auth.json.gptplus` -> `~/.codex/auth.json`

#### 选择 `aicodemirror` 时

1. `~/.codex/config.toml.aicodemirror` -> `~/.codex/config.toml`
2. `~/.codex/auth.json.aicodemirror` -> `~/.codex/auth.json`

### 3. 校验

脚本在执行覆盖前，至少应校验：

1. `~/.codex/` 目录存在
2. 所选账号对应的两个备份文件都存在

若校验失败，应直接报错并退出。

### 4. 执行结果提示

脚本执行完成后，应输出明确结果，例如：

- 已切换到 `gptplus`
- 已切换到 `aicodemirror`

## 非目标

1. 当前不支持两个以上账号
2. 当前不需要图形界面
3. 当前不需要自动检测当前正在使用哪个账号
4. 当前不需要云同步或远程配置管理
5. 当前不需要合并配置，只需要整文件覆盖

## 成功判定标准

1. 用户可以通过脚本在 `gptplus` 和 `aicodemirror` 之间切换
2. 切换后，`~/.codex/config.toml` 与 `~/.codex/auth.json` 均变为目标账号对应版本
3. 如果备份文件缺失，脚本不会执行不完整切换
4. 脚本输出结果明确，用户能知道当前已切换到哪个账号

## 建议产出

建议产出一个本地可执行脚本，例如：

1. Shell 脚本
2. Python 脚本
