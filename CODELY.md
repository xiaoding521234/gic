# gic agent instructions

For shader validation, follow the Shader toolchain section of `CLAUDE.md`.
Use `tools/validate-shaders.py` only; do not invoke the pinned binaries directly, including for previews.
On macOS, use `--check-toolchain` unless the user explicitly confirms Starpoint has approved the operation.
Only then pass `--run-approved`. Stop after a block; do not retry, rebuild, or re-sign to work around it.
Never build, store, or launch shader-tool executables in `/tmp` or `/private/tmp`.
Do not rebuild or re-sign the tools during validation. Use explicit repair only for missing tools, and honor Starpoint approval.

## Visual sources and runtime evidence

- Start from this checkout's assets, scenes, and code, and references the user provided for this task. Do not search previous Codex previews, earlier task output, or `Temp/` for game assets or a visual baseline. Use this task's own scratch only for its intended validation or cleanup; inspect a specific older artifact only when the user asks.
- Code inspection, exported meshes, browser previews, concept art, and a checked-in image of unknown origin do not establish how GIC renders. For a runtime claim, use an engine/build capture with provenance (revision or build, platform, scene and relevant state), or say that it has not been verified in game.
- Keep synthetic previews outside `Assets/`. Label them visibly as non-runtime previews in the user's language, even if they reuse GIC sprites or geometry. Do not import them as game assets or use them as screenshot baselines.

# GIC 项目 MCP 工具说明（默认只启用 AICanvas）

本机 Codely 默认只加载 **AICanvas**（画布）MCP；其它 MCP 已禁用，以减少每个会话的上下文占用。
需要某个工具时，**先启用再使用**（或按下节直接 shell 调用）。

## 按需取用（AI 自助，不需要启用 MCP）

HTTP 型 MCP（TJGenerators、AICanvas / codely-aicanvas、AssetStore）可以用 shell 直接调用，**不占用会话上下文**，AI 在需要时自行执行即可：

```powershell
node .codely-cli/tools/mcp-call.js TJGenerators list                     # 列出工具（64 个）
node .codely-cli/tools/mcp-call.js TJGenerators schema generate_image    # 查看参数 schema
node .codely-cli/tools/mcp-call.js TJGenerators call get_tool_guide '{"tool_name":"generate_image"}'
node .codely-cli/tools/mcp-call.js TJGenerators call generate_image '{"prompt":"...","image_size":"1024x1024"}'
```

- 脚本自动读取 `~/.codely-cli/mcp-oauth-tokens.json` 里的 OAuth token，走 MCP Streamable HTTP（initialize → Mcp-Session-Id → tools/list / tools/call），结果以 JSON 输出。
- 可用 server 名：`TJGenerators`、`codely-aicanvas`（与 AICanvas 同 URL，用于画布）、`AssetStore`。
- TJGenerators 生成类工具是异步的：返回 `task_id`，按返回的 `poll_interval_seconds` 用 `call check_task '{"task_id":"..."}'` 取结果。
- 调用前先 `schema <tool>` 看参数，或 `call get_tool_guide '{"tool_name":"<tool>"}'` 读该工具的完整指南。
- 该脚本在 `.codely-cli/tools/mcp-call.js`（`.codely-cli` 不入库，换机需随 skill 拷贝）。

## 已禁用 MCP 清单

| 名字 | 用途 | 常用工具 |
|---|---|---|
| TJGenerators | 团结 AI 资产：图 / 视频 / 3D / 音频 / 材质 / 天空盒 | generate_image、generate_image_layers、generate_video、generate_3d_model、generate_3d_reference_views、generate_material、generate_skybox、generate_sprite_animation、generate_music、generate_sound_effect、generate_tts、generate_effect_video、upscale_image、convert_3d_model、rodin_*、tripo_*、hy3d_*、unirig_rig、unimate_motion_generate、check_task、get_tool_guide、search_model_lib / search_audio_lib / search_effect_lib / download_*、file_upload、search_my_assets、publish_inspiration_game 等 |
| AICanvasApp | AI Canvas 画布面板：读取 / 编辑当前画布节点、执行生成、保存 | canvas_read、canvas_create_node、canvas_update_node、canvas_connect_nodes、canvas_execute_node、canvas_focus_node、canvas_save、open_canvas |
| AssetStore | 团结资产商店：搜索 / 详情 / 推荐 / 购买 | as_search_assets、as_search_my_assets、as_get_asset_detail、as_present_recommendations、as_purchase_* |
| blender | Blender 连接（需本机 Blender + 插件） | execute_blender_code、get_scene_info、look、search_assets、import_asset、generate_3d |
| codely-sites | 发布静态网站 | prepare_site、create_site、update_site、get_site、list_sites、delete_site |

## 已禁用扩展

扩展禁用后，本会话看不到它的 CODELY.md / skills / MCP。需要时先 `codely extensions enable <名字>`（AI 可用 shell 执行），**新开会话**生效。

| 扩展 | 用途 | 原本提供 |
|---|---|---|
| ShaderGraph-AI | ShaderGraph 工作流（旧版 v1.0.1，与 ShaderGraphAI 重复） | 5 skills |
| TJGenerators | 团结 AI 资产生成工作流 | 20 skills（MCP 已禁用；生成改走 shell mcp-call.js） |
| design | 设计工作流（design-critique、design-system、ux-copy 等） | 7 skills |
| engineering | 软件工程工作流（code-review、debug、architecture、documentation 等） | 10 skills |
| superpowers | TDD、brainstorming、systematic-debugging、writing-plans 等 | 14 skills |
| profiler-assistant | Unity Profiler / FrameDebugger 分析 | 3 skills |
| Figma2Unity | Figma 设计稿导入 | 1 skill |
| codely-mcp-app-dev | MCP App 开发 | 1 skill |
| UnityGameDevWorkflow | Unity 游戏开发工作流（planner / developer） | 3 skills |
| UnityGameEvolutionWorkflow | 日志分析 / session profiling | 2 skills |
| cowork-blender-bridge | Blender 连接（blender MCP） | CODELY.md + MCP |
| codely-sites | 发布静态网站（codely-sites MCP + sites skill） | 1 skill + MCP |

保留启用的扩展：ai-canvas（AICanvas）、codely-unity-lsp-server、TMPChineseFont、TJUIBuilder、ShaderGraphAI、perf-assistant、vtsls。

## 使用约定

- 需要 TJGenerators / AICanvas / AssetStore 工具时：直接用上面的 shell 脚本调用，**不要**去启用 MCP。
- stdio 型 MCP（blender、AICanvasApp）无法 shell 直调：需要时 `codely mcp enable <名字> --scope project` 后新开会话（或用户手动 `/mcp enable <名字>`）。
- `codely-aicanvas` 与 `AICanvas` 同源重复，已禁用；画布工具用 shell 脚本调 `codely-aicanvas`，或直接用已加载的 AICanvas。
