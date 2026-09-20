# Codex DeepSeek Profile 配置执行计划

## 目标

为本机 Codex 增加 DeepSeek 作为第二个模型提供方，同时保持默认 OpenAI/GPT 配置不变：

```bash
codex                     # 继续使用当前 GPT 配置
codex --profile deepseek  # 使用 DeepSeek 配置
```

配置属于用户本机，不属于 Unity 项目；不得将提供方、认证或密钥配置写进本仓库的 `.codex/config.toml`。Codex 会忽略项目配置中影响提供方和认证的字段。

## 安全前置条件

- 本需求最初包含明文 API 密钥。该密钥已暴露于文本和对话中，实施前必须在 DeepSeek 控制台撤销并重新生成。
- 新密钥不得写入 Git、项目文件、该文档、`~/.codex/config.toml`、profile 文件或 shell 历史。
- 优先使用系统凭据库或现有的安全密钥工具，并由一个只输出 token 的本地凭据辅助命令读取；Provider 的 `auth.command` 调用该命令。
- 若当前环境没有可用凭据库，先向使用者说明可接受的本机密钥存储方案并获取确认，再写入任何密钥材料。

## 实施步骤

### 1. 预检与备份

1. 检查 Codex 版本，确认其支持独立 profile 文件和自定义 `model_providers`。
2. 仅检查（不输出敏感字段）现有 `~/.codex/config.toml`，确认没有同名 `deepseek` Provider 或 profile。
3. 在修改前创建带时间戳的本机配置备份；不将备份加入仓库。

### 2. 配置安全凭据获取

1. 建立/复用本机凭据项，例如标识为 `codex/deepseek`。
2. 创建最小凭据辅助命令：无 stdin 输入、仅向 stdout 输出 token、遇到不存在或无法读取时返回非零状态。
3. 将辅助命令权限限制为当前用户可执行，不记录 token，也不打印诊断中的 token。

### 3. 注册 DeepSeek Provider

在 `~/.codex/config.toml` 中新增用户级 Provider（实际字段值应以安装的 Codex 版本及 DeepSeek API 兼容性测试为准）：

```toml
[model_providers.deepseek]
name = "DeepSeek"
base_url = "<DeepSeek OpenAI-compatible API base URL>"
wire_api = "<与该端点兼容的 Codex wire API>"

[model_providers.deepseek.auth]
command = "<本机安全凭据辅助命令的绝对路径>"
timeout_ms = 5000
refresh_interval_ms = 0
```

- 不覆盖内建的 `openai` Provider，也不改动其 `base_url`。
- 不在 Provider 或 profile 中保存 token。
- 认证辅助命令不可与 `env_key`、`experimental_bearer_token` 或 `requires_openai_auth` 混用。

### 4. 建立 `deepseek` Profile

新增 `~/.codex/deepseek.config.toml`，仅覆盖默认配置的差异项：

```toml
model_provider = "deepseek"
model = "deepseek-flash"
```

- 默认选择 `deepseek-flash`；如使用者确认需要推理模型，再改为对应 DeepSeek 模型 ID。
- 不修改 `~/.codex/config.toml` 中的默认 `model` 或 `model_provider`，使裸 `codex` 始终维持 GPT。
- 不使用旧式 `[profiles.deepseek]` 表；当前 Codex 的 `--profile` 会叠加 `~/.codex/deepseek.config.toml`。

### 5. 兼容性验证

1. 启动 `codex`，确认默认 Provider 与模型未变化。
2. 启动 `codex --profile deepseek`，验证凭据获取、连接、流式响应与基础对话。
3. 进行一次受控的只读工具调用，验证 DeepSeek 的工具调用协议是否与当前 Codex 兼容。
4. 检查日志，确认没有 token、Authorization header 或请求正文中的敏感字段被输出。

若 DeepSeek 端点不支持 Codex 所需的 wire API、流式响应或工具调用，应保留新增配置但标记该 profile 不可用，报告实际错误；不得影响默认 GPT 工作流。

## 验收标准

- `codex` 正常启动，仍使用原本的 OpenAI/GPT Provider。
- `codex --profile deepseek` 使用 `deepseek` Provider 与所选 DeepSeek 模型。
- API 密钥不出现在仓库、Git diff、Codex 配置、profile、shell 历史或验证输出中。
- 默认与 DeepSeek profile 均可完成基础请求；DeepSeek profile 的工具调用兼容性有明确验证结果。
- 删除 `~/.codex/deepseek.config.toml` 及 `model_providers.deepseek` 后即可回滚，且不影响 GPT 默认配置。

## 参考

- OpenAI Docs: [Advanced Configuration](https://developers.openai.com/codex/config-advanced/)（profiles、用户级配置、自定义 model provider、认证辅助命令）。
