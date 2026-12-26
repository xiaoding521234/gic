---
name: git-commit-helper
description: Analyzes Git changes and generates structured conventional commit messages in Chinese. Triggers on phrases like "提交代码", "帮我commit", "写提交信息", "整理变更", "git提交", "提交一下", "提个commit", "打个commit", "commit changes", "帮我提交", "准备提交", "保存一下这次改动", "把这次改动存起来". Also triggers when user describes what they just finished working on and implies wanting to save/commit the work. Any mention of committing in this repo activates this skill; when in doubt, activate.
---

# Git 提交助手

分析 Git 变更，生成规范的 Conventional Commits 格式中文提交信息。

## 工作流程

### 1. 收集信息

执行单条命令获取全部上下文（PowerShell 使用 `;` 连接）：

```powershell
git status; git diff HEAD --stat; git log -n 5 --format="%s"
```

- `git status`：查看暂存区和工作区状态
- `git diff HEAD --stat`：变更文件概览（如需详情再用 `git diff HEAD`）
- `git log`：匹配现有提交风格

**代理设置**：若 git push/fetch 报错连接超时，用户有 Clash 代理，在命令前加：
```powershell
$env:HTTP_PROXY="http://127.0.0.1:7890"; $env:HTTPS_PROXY="http://127.0.0.1:7890"
```

### 2. 分析变更

根据 diff 内容将变更分类：

| 类型 | 触发条件 |
|------|---------|
| `feat` | 新功能、新文件、新增组件/接口 |
| `fix` | Bug 修复、错误处理改进 |
| `refactor` | 重构（不改变外部行为） |
| `docs` | 仅文档变更（README, CLAUDE.md, CODELY.md） |
| `style` | 格式调整（空格、分号），无逻辑变更 |
| `chore` | 构建、配置、依赖、忽略文件 |
| `test` | 测试相关 |
| `perf` | 性能优化 |

如需详细类型定义和示例，参阅 [references/commit-types.md](references/commit-types.md)。

### 3. 生成提交信息

格式：

```
<type>: <简短中文描述，不超过50字>

- 变更点1（具体文件/组件 + 做了什么）
- 变更点2
- ...
```

**规则**：
- 标题用中文，动词开头（新增/删除/修复/重构/更新）
- 多个变更用 ` + ` 连接主要项，如 `feat: 角色标签方形背景 + 回调泄漏修复`
- 正文每行一个变更点，以 `-` 开头
- 正文聚焦「为什么」和「影响」，而非逐行翻译 diff
- 若变更涉及架构决策，简要说明动机

### 4. 暂存与提交

- 仅暂存与本次变更相关的文件，避免 `git add -A` 混入无关文件
- 若用户未指定，根据 diff 自动判断需要暂存的文件
- 向用户展示草稿，**等待确认后再提交**：

```powershell
git add <file1> <file2>; git commit -m "<type>: <描述>" -m "<正文>"
```

**多行正文**用法：每个 `-` 条目用 `` `n `` 分隔，或使用多个 `-m` 参数。

**正文落盘铁律（2026-09-05 实证）**：标题与正文之间**必须空一行**——git 的 `%s`（subject）语义=首个空行前的全部内容，缺空行会把整条信息（含 bullets）吞成一行超长标题（`git log --oneline` 直接糊墙，repo 惯例=标题+空行+条目，查证法=`git cat-file commit <sha>`）。可靠做法=写 .txt 用 `git commit -F`：`[IO.File]::WriteAllText` + `UTF8Encoding($false)`（无 BOM，BOM 会污染标题）+ `[char]10` 拼行（标题 + 空行 + `- ` 条目 + 行尾 LF）。`` `n `` 在双引号串里可产 LF 但**不要依赖它表达空行结构**——消息文件里显式给空行最稳。

### 5. 验证

提交后执行 `git status` 确认成功。若提交失败，不要自动重试或绕过，报告错误并询问用户。

## 注意事项

- **永远不要自动 push**，除非用户明确要求
- **永远不要修改已提交的历史**（rebase/amend），除非用户明确要求
- 若检测到 `.codely-cli/` 或 `Temp/` 等临时文件被改动，提醒用户排除
- 若变更跨多个不相关主题，建议用户拆分为多次提交
