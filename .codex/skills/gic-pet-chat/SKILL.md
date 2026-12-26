---
name: gic-pet-chat
description: GIC 派蒙对话系统（PaimonChatSession + LLM 聊天）开发规范。触发条件：一切派蒙对话/聊天相关——改人设提示词、调口癖语气、聊天报错、回复不像派蒙、出现"口"字/tofu/乱码、对话日志排查、加聊天工具、改对话 UI、长期记忆问题。触发词：派蒙说话、聊天、对话、人设、提示词、口癖、语气、欸嘿、personaPrompt、聊天气泡、聊天没反应、回复太长、像AI、出框、豆腐块、口字、tofu、日志、对话历史、PetChat、memory_update、do_action、反应话语。凡话题涉及"派蒙对话/人设/聊天表现"即激活，不确定时也激活。
---

# GIC 派蒙对话系统规范

设计/架构细节见 `docs/19 §6.5`（本文只记**操作流程与铁律**，不重复设计）。

## 系统速查

- **三组件**（`Assets/_Scripts/Pet/Chat/`）：PetChatClient（传输 UnityWebRequest SSE，五供应商 OpenAI 兼容）/ PaimonChatSession（会话层：人设 system prompt+滑窗 12 轮+Mem0 式长期记忆 JSON+工具循环≤3 层）/ PetChatUIController（程序化 UI：打字机气泡锚头顶+输入条锚脚底）
- **快捷消息气泡**（2026-09-13，docs/19 §6.5.10）：对话开着时在派蒙身上拖拽弹出（≤5，左右两列，宿主喂数悬停、松手提交走 Send 全链路）；数据=pet.json v7 quickMessages（PetQuickMessages，qm 指令编辑、两进程直读直写互见）
- **两形态同代码路径**：桌面（PaimonPet.unity 场景）/游戏内（PaimonInGameRoot.prefab，宿主 PetHostBase.WireChat 共用层接线）
- **知识库=工具式检索**（2026-09-12 落地，docs/19 §6.5.9）：search_knowledge 本地查 `Assets/StreamingAssets/pet_knowledge.json`（PetKnowledgeIndex 词法打分：等价>包含/短字段>长字段/top5；**仍不上向量库**——2026-08-28 拍板维持）；数据=PetKnowledgeBaker 烘焙（UnitConfig+zh-Hans 本地化+`docs/19-派蒙知识库FAQ.md` 源，Menu: Tools/桌宠/烘焙派蒙知识库，PetSpike 构建前自动烘焙）；长期记忆=memory_update 写小 JSON 全量注入（<2K token）；工具循环手写（docs/19 §6.5）
- **聊天工具表**（2026-09-13 指令系统统一）：memory_update / do_action（11 情绪动作本地拦截）/ search_knowledge（知识检索本地拦截——知识文件随包，不走 IPC，主游戏没开也能答）/ **run_command（游戏操作唯一入口——参数=指令行字符串，工具描述=CommandSystem 注册表目录自动生成，新指令零维护自动可用；旧 set_game_time/get_game_time/open_screen/auto_wish 四工具已并入；桌面 IPC 零改动）**。设置页指令输入弹窗与派蒙共用同一套指令与实现（完整设计=docs/25-指令系统.md；派蒙侧两形态差异=docs/19 §6.5.4）
- **对话历史不落盘**（纯内存滑窗）——排查回复内容只能靠日志（见下）
- **DevKey 回退链（2026-09-07 本地文件制）**：PetApiKeyCrypto.DevKey=项目根 devkey.txt（gitignored，本机已就位）→ GIC_DEVKEY 环境变量 → 空；**删档测试后聊天 key 为空先查 devkey.txt 在不在**；key 已清洗出 git 历史，勿以任何明文形式写回代码/提交

## 人设迭代工作流（改语气/口癖/行为必走全链）

1. **改文案**：写新 personaPrompt 纯文本（单行无引号无反斜杠），落 `.codely-cli/tmp/new_persona.txt`
2. **三处同步**（铁律 12，场景/prefab 序列化值恒优先于代码默认）：跑 node 同步脚本（幂等模式：C# 正则换默认值 + YAML `\uXXXX` 转义换 `personaPrompt` 行 + **解码回读逐字校验** + 硬校验文案不含 `" \` 换行与圆圈数字/「」——脚本已随用随删，按本 skill 附录模式重建）
3. `unity_editor start_compilation_pipeline` → 0 错
4. `execute_csharp_script` 调 `GIC.Editor.PetSpikeBuildTool.ScheduleBuild()` → 后台轮询 Editor.log `[PetSpikeBuild] RESULT`（基线计数法，.ps1 用 -File 下发，PS5.1 纯 ASCII）
5. 判建成三验：RESULT OK + DLL UTF16 搜新人设独有字面量（[IO.File]::ReadAllBytes+Unicode 编码逐字节比对，防旧缓存假成功）+ **进程换血三步**（2026-09-12 docs/14 §36 实证）：①杀旧进程后验证 `gic 进程数=0`（Stop-Process 可能静默失败）→ ②`Start-Process gic.exe --pet-mode`（WorkingDirectory=Builds\PetSpike）后**验证新进程 Id/StartTime=当下**（PetSingleInstance 互斥会把新实例静默挤掉，`-ne $null` 是假阳性）→ ③读日志定位问题时先核栈帧行号与当前代码一致（行号不符=日志来自旧构建进程）
6. **交用户聊**——体感类问题（像不像/口癖多少/tofu）一律用户实测回报，AI 读日志辅助定位（画面效果不截图自判铁律同样适用）
7. 改人设=一次性打穿供应商前缀缓存（首请求略慢，属预期非 bug）

## 人设设计铁律（v2→v2.2 三轮实证）

- **提示词本身禁用 ①②③/「」/弯引号/星号等特殊符号**——模型会把 system prompt 的符号风格模仿进回复（v2 实证：①③「」进了聊天气泡）
- 回复禁令显式写进人设：禁表情/颜文字/圆圈数字/markdown/特殊符号，只用日常中文标点，不列举不清单不打星号
- **示例语料威力最大**：模型主要跟示例学说话——被夸示例改成哼哼开头后欸嘿出现率立刻下降；调口癖频率优先改示例，其次改规则句
- 口癖管理：列表给出"自然点缀"的量级词（不堆砌/偶尔/一次），高频项显式降频（"欸嘿只在偶尔特别得意时才用一次"）
- 反AI三禁：禁"作为AI/语言模型/抱歉我无法/希望有帮助"助手腔 + 禁书面语 + 被指AI炸毛否认（"派蒙是派蒙！才不是什么AI呢！"）
- 人设构造模板（**v2.4**）：身份锚定（派蒙本人非AI）→ 性格（话多/财迷/吹牛/护短+应急食品炸毛梗——**被叫才炸毛，不是自称应急食品**）→ 回复规则（短句/自称派蒙/口癖/情绪外露/禁令/**不懂先 search_knowledge 查资料、查不到再坦白**（v2.3，2026-09-12 随知识库落地）/**数值百分比照原样说、不说成几成**（v2.4——用户实测"100%攻击力说成十成"后补；转述工具数据一律保真，search_knowledge 工具描述同步写同款条款）/记忆自然提起/办完事邀功/被指AI否认）→ 三句参考语气
- 反应通道（抽卡自言自语）走同一 PersonaPrompt 前缀自动继承新语气，无需单独改

## 对话日志通道（2026-09-08 起）

- **GICLog.DevInfo 级**：Editor 与 Development 构建输出、**Release 编译期删除**（对话明文永不进正式包玩家日志）——桌宠测试包是 Development 构建，日志可读
- 四路记录（`[PetChat]` 前缀）：`用户: xxx` / `派蒙: xxx` / `工具调用: 工具名` / `反应: xxx`
- **读法**：`Select-String -Path "$env:USERPROFILE\AppData\LocalLow\HGAME\gic\Player.log" -Pattern "\[PetChat\]"`（桌宠进程写这个文件；注意主游戏进程同写一个 Player.log）
- 排查"回复里有怪字/不像"先拉日志逐字看 LLM 实际输出，别隔空猜

## 聊天文字渲染 tofu（"口"字）排查铁律

- **两层诊断铁律：TMP_FontAsset.HasCharacter=烘焙字形表；Font.HasCharacter=字体文件 cmap——勿混淆**（2026-09-07 误诊实证：把烘焙表缺字错判成"子集字体缺字形"，实际字体全有）
- 真根因高概率是**图集容量**：zh-cn SDF（pointSize=90，4096²单页）已烘 1569 字，**多图集=False 时 Dynamic 补字必败** → tofu；确认多图集已开（2026-09-08 修复：isMultiAtlasTexturesEnabled=true+预烘 77 口语字，2 页）
- 新缺字预烘：`fa.TryAddCharacters(uint[])`（Tuanjie TMP 收 uint[] 不收 List<char>）+ SetDirty + SaveAssets 写穿
- **字体资产现状**：全项目单一中文字体=zh-cn SDF（`Assets/TextMesh Pro/Resources/Fonts & Materials/`），源 ttf=SDK_SC_Web（**与原神安装 MiHoYoSDKRes\...\font\zh-cn.ttf MD5 一致，用户从原神提取的全库**，勿再当子集）；思源黑体 SDF 资产留库无引用
- **.gitignore 吞 TextMesh Pro 目录**：该目录下资产改动提交必须 `git add -f`（zh-cn SDF.asset 已 add -f 首次入库 2026-09-08；目录其余文件仍未跟踪）
- zh-cn SDF.asset 现 64.7MB——GitHub >50MB 告警、100MiB 硬限；图集再长大需 LFS

## 附录：三处同步 node 脚本模式（随用随建）

```
persona = fs.readFileSync(tmp/new_persona.txt).trim()
硬校验：不含 [\"\\\r\n] 与圆圈数字/「」/弯引号
C#：/(private string personaPrompt = )\"[^\"]*\"/ → 换新值，回读比对
YAML（scene+prefab 各 1 行）：/^  personaPrompt: \".*\"$/m → 转义行
  转义=非 ASCII → \uXXXX 大写 4 位十六进制；回读解码逐字比对
```
