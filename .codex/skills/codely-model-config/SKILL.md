---
name: codely-model-config
description: Codely/Cowork 模型 provider key 的存放位置、更换与验证流程（WeClaw GPT 模型 / DeepSeek / 福利分组等）。触发条件：用户说「换 key」「替换 GPT 模型 key」「WeClaw key 不对」「怎么还在用旧 key」「provider apiKey」「自定义模型 key」等。
---

# Codely/Cowork 模型 key 配置

## 关键事实（2026-12-22 实证）

- **真正生效的模型 key**：`C:\Users\<user>\.codely\settings.json`（注意是 `.codely`，不是 `.codely-cli`）→ `customModelProviders` 数组里各 provider 的 `apiKey`。
  - `id="weclaw"`（`https://weclawapi.com/v1`）→ 模型 `gpt-6.3-astra` / `gpt-6.2-astra` / `gpt-6.2-sol`（customModels 中 providerId=weclaw）。
  - `id="weclaw-welfare"` → 同名 GPT 模型的「福利」版，独立 key，勿混改。
  - `id="custom-provider"` → `api.deepseek.com`（deepseek-v4-flash / pro）。
  - `id="antmaas"` → `maas-api.antdigital.com/v1`（deepseek-v4.1-flash-1214）。
- **`C:\Users\<user>\.codely-cli\.env` 的 `OPENAI_API_KEY`** 是 CLI 环境变量层，不是界面 provider key；只改它，Cowork 界面里的模型仍走 `settings.json` 的旧 key。
- 项目级 `settings.json` 的 `contentGenerator.overrides.model.authType=openai` 只是选择 auth 类型，不含 key。

## 更换流程

1. 备份：`Copy-Item ~/.codely/settings.json ~/.codely/settings.json.bak-<时间戳>`。
2. 修改目标 provider 的 `apiKey`；JSON 不支持注释，旧 key 用 `_previousApiKeys` 数组保留（按新→旧排列，每次换 key 把上一版插到数组首位）：
   ```json
   "apiKey": "<新 key>",
   "_previousApiKeys": ["<上一版旧 key>", "<更早旧 key>"],
   "_apiKeyNote": "历史 WeClaw key（按新→旧排列；切回时把 apiKey 改为对应值）"
   ```
   同时同步 `~/.codely-cli/.env` 的 `OPENAI_API_KEY`（旧 key 以 `#` 注释保留）。
3. 校验 JSON：`Get-Content -Raw -Encoding UTF8 | ConvertFrom-Json`，确认 `customModelProviders` 中目标 id 的 apiKey 已更新。
4. 验证 key 可用：`Invoke-WebRequest https://weclawapi.com/v1/models -Headers @{Authorization="Bearer <key>"}` 返回 200（勿打印 key 全文）。
5. 重启 Cowork/Codely 生效。

## 获取 WeClaw 新 key

- 用户 Chrome 已登录时走 web-access CDP：`/console/token` 令牌管理页。
- 密钥掩码显示，点该行 `button[aria-label="toggle token visibility"]` → 触发 `GET /api/token/{id}/key` 返回完整 key（`sk-` + `data.key`）。
- 后台 tab 的 `copy token key` 可能写不进剪贴板，别依赖。
- 详细站点经验：`~/.codely-cli/skills/web-access/references/site-patterns/weclawapi.com.md`。

## 陷阱

- 搜 key 时 `.codely-cli` 下全盘递归很慢，直接查已知文件：`~/.codely/settings.json`、`~/.codely-cli/.env`、`~/.codely-cli/model-config.json`。
- `webview-storage\dev.codelycowork.desktop.json` 里出现 key 可能只是聊天记录文本，不是配置。
- `.codely-cli`（用户级/项目级）不受 git 管理，改动无需提交。

## WeClaw 图片/视频生成（WeClawMedia MCP，2026-12-23 实证）

- 本地 stdio MCP server：`C:\Users\86139\.codely-cli\weclaw-media\server.mjs`（零依赖 Node），注册在项目 `.codely-cli/settings.json` 的 `mcpServers.WeClawMedia`（`node <server.mjs>`）。
- 工具：
  - `weclaw_generate_image`：调用 `POST https://weclawapi.com/v1/images/generations`，默认最强模型 `gpt-image-2.6-flare`，可选 `gpt-image-2.6-sunburst` / `2.5-flare` / `2.5-sunburst` / `gpt-image-2`；保存到 `<cwd>/generated-media`（可用 `output_dir` 指定），返回本地路径与 URL。实测一次 `1024x1024` 生成成功。
  - `weclaw_generate_video`：按 WeClaw 文档的 Grok 异步视频适配实现（`POST /v1/videos` → 轮询 `GET /v1/videos/{id}` → `GET /v1/videos/{id}/content`），默认模型 `grok-imagine-video`。**当前 WeClaw 未开放视频模型**：模型列表/模型广场都没有 Grok 视频模型，调用返回 `503 model_not_found: No available channel for model grok-imagine-video under group default`。等 WeClaw 开放渠道后可直接用，无需改代码。
- key 来源：server 运行时从 `~/.codely/settings.json` 的 `weclaw` provider `apiKey` 读取（回退 `~/.codely-cli/.env` 的 `OPENAI_API_KEY`），换 key 后无需改 server。
- 对话模型（gpt-6.2-sol 等）在重启 Codely 后自动看到这两个 MCP 工具，用户说"画图/生成图片/生成视频"即可自行调用。
- 相关文档：`https://weclawapi.com/docs/images`、`https://weclawapi.com/docs/videos`。
