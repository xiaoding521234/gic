---
name: gic-pet
description: GIC AI 派蒙桌宠（PaimonPet）开发与验证操作规范。触发条件：一切 AI 派蒙桌宠相关——修改 PetWindowController/PetMode/PaimonPet 场景/PetSpikeBuildTool 等桌宠代码、调整缩放/拖拽/命中/穿透/置顶/透明、桌宠窗口/点击交互/对话/AI 聊天功能、桌宠存档与密钥、改模型动画后需重新构建验证、构建/启动/打不开桌宠、构建失败排查、桌宠进程管理。触发词：桌宠、派蒙桌宠、PaimonPet、pet-mode、PetWindowController、PetSpike、构建桌宠、启动桌宠、桌宠打不开、桌宠exe、缩放、拖拽、命中、穿透、置顶、透明、小窗口、桌面助手、看板派蒙、桌宠对话、桌宠聊天、桌面宠物。凡话题涉及"桌宠"即激活，不确定时也激活。
---

# GIC 派蒙桌宠操作规范（2026-08-27 基线）

设计/架构细节见 `docs/19-AI派蒙.md`（本文只记**操作流程与铁律**，不重复设计）。资产/工具链位置见 docs/19 §2.1 资产位置汇总（模之屋 PMX 原包 D:\Tool\PaimonModel\、GI 动作导出 D:\Tool\AnimeStudio\——**提取路线已放弃仅备查**、Blender 转换链 D:\Tool\Blender\ 等）。

## 核心定位

- **对话/人设/聊天表现/tofu"口"字排查 → skill `gic-pet-chat`**（2026-09-08 拆分：人设三处同步流程/口癖调频/对话日志通道/字形排查全在那边，本文不重复）
- 同 exe 双形态：`gic.exe`（主游戏）+ `gic.exe --pet-mode`（桌宠）。`PetMode` 静态开关解析 `--pet-mode`，编辑器恒 false。
- **运行时代码** `Assets/_Scripts/Pet/`（命名空间 `GIC.Pet`）：`PetMode` / **`PetHostBase`（2026-08-28 共用基类：两形态宿主的拎起姿势应用/四肢摆动/命中网格一次性烘焙/缩放平滑/找骨/共享序列化字段——拖拽物理/骨盆四肢骨名/拎起横躺转身角/横躺融合速度/烘焙恢复宽限秒/缩放五参数；字段按名迁移场景/Prefab 引用实测存活，勿改名字段）** / `PetWindowController`（桌面宿主：Win32 窗口改造+输入+三连击切换形态（2026-09-01，原双击退出；游戏运行→IPC 通知主进程接管为游戏内形态，未运行→关闭）+边坐公共 API：TryGet接触点屏幕位置/设置接触点屏幕位置/标记位置待写入；收口 override=旋转+位置精确还原基准）/ `PetLookAtController`（视线）/ `PetBehaviorController`（行为层：出场 Appear→回待机 + 光标停留打招呼 + 随机小动作轮换（Nod01/ShakeHead01/Sneer01/Clap01/Show_1~4）+ 退场 Disappear（`请求退场(Action)` API，播完才 Quit，2026-08-24））/ `PetEdgeSitController`（边缘坐：松手磁吸坐窗顶/任务栏+窗口跟随+失效掉落+缩放重坐，2026-08-27 目检通过，设计细节 docs/19 §6.2）/ `PetAnimSwapper`（播放统一入口：Play 循环 / PlayOnce 单次+情绪手指挂钩 / 动作存在 判断）/ `PetWin32`（2026-08-27 抽取：窗口/边坐两控制器共享的 Win32 互操作集中声明——DllImport/结构体/常量一处维护，控制器经 `using static GIC.Pet.PetWin32` 接入，新增窗口级子系统一律从这里取勿再复制）/ `PetMeshQuery`（取Morph最多渲染器——眨眼/情绪层共用的脸网格定位）等。两控制器巨型 Update 已按职责拆为 ×帧 私有方法（2026-08-27，纯搬移零行为变化）。
- 场景 `Assets/Scenes/PaimonPet.unity`（已入 BuildSettings）。**2026-08-24 单场景方案**：原 PaimonRetargetTest 测试场景已并入删除——AnimUICanvas 动作测试面板（25 按钮绑定 PetAnimSwapper.Play，挂 PetEditorOnly 门：编辑器 Play 可见/构建版 Awake 自禁用）由 `Tools/桌宠/同步 PaimonPet 动作列表`（PetSceneSyncTool）幂等重建；重定向管线步骤 6 也自动跑它。
- **动作列表同步**：重跑重定向管线后自动完成（步骤 6 内置）；单独同步跑菜单 `Tools/桌宠/同步 PaimonPet 动作列表`（幂等）——把 Animations/MMD 全部 clip 注册进 PaimonPet 的 Animation + 重建测试按钮，默认 clip 按名保留/回退 Standby。
- 平台：Windows 完整桌宠；Android 仅游戏内悬浮（`--pet-mode`/Win32 不适用，`PetProcessLauncher.Launch` 有 `UNITY_STANDALONE_WIN` 守卫）。

## 修复 → 构建 → 启动 → 用户验证闭环（最重要）

改完桌宠代码后**必须**走完整闭环，不要停在编译通过：

1. **改代码** → `unity_editor start_compilation_pipeline` → 确认无 CS 错误
2. `unity_editor wait_for_idle`（确认无编译/导入/挂起任务）
3. **构建触发（2026-08-27 终案=update 调度，勿再用 BuildImmediate 当常规路径）**：`execute_csharp_script` 调 `GIC.Editor.PetSpikeBuildTool.ScheduleBuild()`——**毫秒级返回**（`EditorApplication.update` 首个 tick 执行，带 _已排队 守卫防叠场；编辑器后台空闲也自动触发——2026-08-27 根治"每次都要手动点开编辑器才有加载弹窗"，delayCall 挂 repaint 循环空闲永不 flush，update 挂 editor tick 空闲照常跑，实证：后台 45s 内 START 自动出现）。旧 BuildImmediate 同步阻塞桥数分钟 → 桥超时 → 无上限自动重试 → 串行叠 2-4 场幂等构建（三次实证），仅热缓存快速路径（预计 <60s）才可直调。**触发后立刻转第 4 步，构建期间禁止任何桥调用**（主线程忙 → TCP 断连×10 报错）。辅助设置：编辑器全局偏好已写 `InteractionMode=Custom 30fps`（Preferences > General 可改回）——后台编辑器保持 30 tick/s，update 触发即时
4. **判建成**：`run_shell_command`（run_in_background=true）轮询 Editor.log（`%USERPROFILE%\AppData\Local\Tuanjie\Editor\Editor.log`）的 `[PetSpikeBuild] RESULT`——**基线计数法**：先取当前 RESULT 行数 N，等第 N+1 条出现（`Select-String | .Count`），deadline 8 分钟、15s 间隔，完成经 bg_task_done 通知回来。**轮询命令一律写 .ps1 临时文件用 `-File` 下发**——内联 `powershell -Command "...\"...\"..."` 的 `\"` 转义经壳层会被吞成字面量反斜杠（`$log` 赋值直接解析失败恒 null → 空轮询 8 分钟假超时，2026-09-01 实证；构建本身已完成，只是判据瞎了）。**判据用"行数 OR 末条内容变化"双条件**（2026-09-01 二次实证：Editor.log 疑似 Play 进出时滚动截断旧行，RESULT 总数不涨但末条内容已更新——纯行数法假超时；轮询超时不代表构建失败，先直查末条 RESULT 内容+dll lastwrite+DLL UTF8 标记三证再下结论）。**唯一可信判据是 RESULT 行**——`gic.exe`/dll payload 时间戳不更新、`gic_BurstDebugInformation_DoNotShip` 照常更新，都不能当建成依据（详见铁律 1）
5. **启动**：先 `Get-Process gic` 清掉旧桌宠进程（若有），再 `Start-Process gic.exe -ArgumentList "--pet-mode"`（WorkingDirectory=Builds\PetSpike）→ `Get-Process gic` 确认起来
6. **交用户目检**：画面/效果对不对**一律列清单请用户屏幕上看**（缩放上不上抬、透明/置顶/命中/拖拽是否正常）。按全局反馈，AI **不自行截图+多模态分析**判定画面效果；AI 只做进程/日志/窗口样式位（GetWindowLong EXSTYLE）等客观验证

## 构建工具关键约定（PetSpikeBuildTool.cs）

- 菜单 `Tools/桌宠/构建 Windows 桌宠测试包` → `Build()` 经 `EditorApplication.update` 一次性回调调度 `BuildInternal`（同步阻塞主线程数分钟）。
- **ScheduleBuild()（2026-08-26 加，AI 常规入口；2026-08-27 delayCall→update）**：异步调度版入口——毫秒级返回 + `_已排队` 守卫（推迟期间重调直接吞，防叠场）。`BuildImmediate` 仅热缓存快速路径用。**调度一律用 update 勿回 delayCall**：delayCall 挂 inspector/repaint 循环，编辑器后台空闲不 repaint 永不 flush（实证排队 6 分钟不动，用户被迫手动点开编辑器）；update 挂 editor tick 空闲照常跑（后台 30s 内必触发）。
- **编译竞态守卫（2026-08-23 加）**：`BuildInternal` 起手 + `AssetDatabase.Refresh(ForceUpdate)` 后各有一道 `isCompiling||isUpdating` 守卫（编译中就持续 `update` 推迟，落地才 `BuildPlayer`）。**勿删**——否则排到时撞上编译会报 `Error building Player because scripts are compiling`（`RESULT FAIL errors=0 size=0` 假失败）。
- 构建前先 `AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate)` 防吃陈旧资产快照（曾致 GIC.Pet CS0234）。
- **玩家脚本缓存陈旧坑（2026-08-24 实证，比上一条更深）**：编辑器程序集已新（Library/ScriptAssemblies 含新代码）+ 上述守卫齐全，BuildPlayer **仍可能复用旧 PlayerDataCache 产出旧代码的 RESULT OK 假成功构建**（构建 DLL 无新代码、运行日志旧行为；22:45 复现：ImportAsset+Refresh+BuildImmediate 一把梭，Refresh 触发的异步编译使 BuildImmediate 走 delayCall 推迟，构建仍吃旧缓存）。补救序列=①对改动 .cs 逐个 `AssetDatabase.ImportAsset(路径, ForceUpdate)` ②**跑编译管线等编译真正完成** ③再 BuildImmediate。**判建成三重验证**：① RESULT OK ② **size 与上次不同**（逐字节相同=复用旧 payload）③ 构建 DLL 搜新代码标记——**UTF8 搜方法名/字段名**（元数据堆；如 blendShapeCount）、UTF16 只能搜字符串字面量、**注释文本不进 DLL 勿用**（`[IO.File]::ReadAllBytes` + `UTF8.GetString($bytes).Contains(...)`）。
- **BuildPlayer 可成功覆盖正在运行的桌宠 exe**（2026-09-02 实测）——构建前不必杀旧进程；**启动前必须杀**（闭环第 5 步的 Get-Process 清理即为此）。
- 输出：`Builds/PetSpike/gic.exe`（Development 构建，约 778MB）。
- 构建日志标记：`[PetSpikeBuild] START` / `[PetSpikeBuild] RESULT OK|FAIL errors=N size=N path=...`。

## 编辑器联调（不进 Play 也能拉起桌宠）

菜单 `Tools/桌宠/Play 时自动拉起派蒙`（默认开，EditorPrefs `GIC.Pet.EditorAutoLaunch`，`PetEditorAutoLauncher`）：编辑器进 Play 自动拉起上次构建的桌宠 exe（Mutex 防重）；**平台守卫（2026-10-15）**：仅 StandaloneWindows64 目标拉起，安卓等其它目标 Play 跳过（留一行 Info 日志）——安卓模式 Play 弹桌面 exe=旧 bug 勿回退守卫；退出 Play 去留跟随设置 `closePetOnExit`。**桌宠本体是上次构建产物——改模型/动画后需重新构建菜单才可见**。

## 铁律（血泪教训）

1. **建成判据只信 Editor.log 的 `[PetSpikeBuild] RESULT OK`**。exe/dll payload 时间戳不更新、Burst 调试目录时间戳照常更新——拿文件时间戳判断"建没建成"必误判（2026-08-23 实测 FAIL 时 Burst 时间戳照样变）。
2. **构建期间禁止走 Codely 桥**（unity_menu/execute_csharp_script 会超时且无上限自动重试，曾致主线程模态僵尸 85 分钟）。判落地只读 Editor.log。
3. **画面效果交用户目检**，AI 不截图自判（全局铁律，桌宠同样适用）。
4. **同 exe 双进程共享 Screenmanager 注册表**：桌宠窗口模式会写坏主进程"上次窗口尺寸"——主进程必须 `SettingsApplier.ApplyDefaultFullscreen` 显式 SetResolution；**桌宠永不读写主存档**（缩放+停留位置走独立文件 `{persistentDataPath}/pet.json`，2026-08-24 已实现，主进程永不碰该文件）。
5. **编辑器安全红线**（曾卡死主线程 330s）：`execute_csharp_script` 禁止 `LoadAssetAtPath` 整 prefab 后递归遍历层级、禁止 Play 模式下跑重反射诊断、禁止 `GetWindow` 泛型参数传 null。
6. **git checkout 回滚已打开场景后必须 OpenScene 强制重载** + 断言现场（磁盘还原 ≠ 编辑器内存态）。
7. `#if !UNITY_EDITOR` 块（Win32 P/Invoke）编辑器不编译——构建前目检；桌宠代码多为 Win32，改动无法靠编辑器编译验证，必须构建后由用户运行验证。
8. **资产引用判定**：禁文本 GUID 检索（Tuanjie 加密资产 meta 是密文），用 unity_asset get_info / AssetDatabase 查真实 GUID。
9. **桌宠帧节奏=DWM帧对齐（2026-08-27 v4 终案）**：演化=vsync0+限帧30（165Hz 5.5 不整除→顿挫，弃）→vSyncCount=2（82.5fps 均匀）→vSyncCount=1（"满刷"）→自适应分频（≥120Hz→2 否则→1）→**v4 DwmFlush 帧对齐**（PetWindowController.DWM帧对齐=true 默认：LateUpdate 顶部每帧 DwmFlush 阻塞到下一次桌面合成——分层窗口 blt present 不阻塞、vSyncCount 实际无效（canvas 矩阵 min=6.05 实证 ~130fps 自由跑），DwmFlush 是唯一有效节拍器，165Hz 实测 99% 帧严格 6.06ms/163fps；开时强制 vsync=0+不限帧）。**勿改回任何 vsync-only 方案**。
10. **动作过渡丝滑——2026-09-05 用户重开**（对标原神无感知切换；此前 2026-08-27 曾两度拍板暂停）：切换层三轮修复已提交 8f909b3（烘焙一次性化/幅度自适应惯性化/视线淡出无跳变）。**2026-09-05 进展**：网络调研入库 webrefs/animation-transitions/（索引=其 README；原神结论=丝滑主要靠内容侧 authored 衔接+打断规则，先读其 notes/ 调研笔记）；实测数据已采（printDiag 场景值常开，Player.log 14 捕获：回待机近零成本、贵在"待机→动作"进入、Show_3 腿 70°/手指 37-120°）；**实施 HANDOFF=.codely-cli/HANDOFF-动作过渡丝滑.md**（已实现清单勿重复/数据表/P0 A/B 场景值实验→P1 骨分组→P2 内容侧衔接/验证协议）——动手一律按 HANDOFF 跑，勿再"先开诊断"（已开且常开）。动作期间内不顺畅≠切换问题（PetFrameStats 的 gcΔ/烘焙Δ/眨眼Δ 标记入手）。历史封案注记（2026-08-24 摆手卡顿放弃）已被 2026-08-27 的停顿根治部分推翻——烘焙尖峰当年就是主凶之一。
11. **先网检再设计（2026-08-26 用户拍板确立的好习惯）**：做窗口体制这类"业界已有成熟方案"的系统前，**先网络调研拿一手信源再写代码**——VPet/eSheep 直接翻 GitHub 源码（raw.githubusercontent.com 单文件直读）、闭源软件用失效场景泄漏证据（Desktop Mate 在 Wine 下透明失效露出真实窗口结构=最硬的逆向证据）、综述看 GDC 演讲解析。两次实证：①凭记忆设计的"相机+窗口双跟随"体制三处结构性 bug（漂移/角度变化/拖拽半速），严格照 VPet/eSheep 源码重写后一轮收敛；②描边原以为"描边就是黑色/深色"，网检原神逆向才知是逐像素基色暗化。**自研文档/记忆不可全信——文档记录的是当时的理解，不是事实本身**；用户明确说过"我们记录的文档不可信，去网络搜索"。信源分级：源码 > 失效泄漏证据 > GDC/官方演讲 > 社区逆向文章 > 综述帖。
12. **改 Inspector 字段代码默认值必须同步写场景序列化值（2026-08-27 两轮构建实证）**：字段一旦序列化进场景，场景值恒优先——只改代码默认值=构建后行为不变（拖拽阈值 6→3 白改两轮，写入场景后立即生效）。写法=`SerializedObject(组件).FindProperty(中文名).floatValue=x`+`ApplyModifiedPropertiesWithoutUndo()`+MarkSceneDirty+SaveScene；验证=场景 YAML 搜 `\uXXXX` 转义键名（中文键文本检索必零命中）。排查"参数没生效"先查场景值再怀疑代码。
13. **双形态功能对齐是持续要求（2026-09-01 三次实证："两版需要一致同步"+"游戏内派蒙也需要"）**：新交互/新功能默认桌面版与游戏内版同款实现，仅形态本质差异（Win32 窗口/IPC）允许单侧；**交互逻辑必须下沉 PetHostBase 共用层，不许两份各自实现**（手势/状态机一律共用层；改一侧交互前先查另一侧是否有同构逻辑，有则一并下沉；确属单侧的触发动作 IPC/直调留宿主）；同轮实现两形态并同轮重建验证。

## 已验证通过的子系统状态（勿当"待验证"重复劳动）

- DWM 逐像素 alpha 透明（前提：关 Player Settings `useFlipModelSwapchain`，色键降为 Inspector 兜底）
- DPI 感知（PerMonitorV2，逻辑 480×720@96dpi × GetDpiForWindow/96 × 当前缩放）
- 缩放对齐主流桌宠（2026-08-24 三期：**固定窗口**=基准×DPI×有效缩放上限恒定不改尺寸——平滑过渡只改模型 localScale，杜绝逐帧 SetWindowPos resize 的 swapchain/DWM 高频闪烁；相机/窗口恒定→脚底客户区位置天然锚定绕脚底原地长高；滚轮**平滑过渡**+**pet.json 持久化**缩放+停留位置——persistentDataPath/pet.json，防抖 1s 落盘+退出兜底，启动恢复优先于停靠，编辑器恒跳过；注意：固定窗口版同 s 值渲染比旧"窗口随缩放"版偏大，存量 pet.json 偏大属预期）。**快速迭代期注意（2026-10-04 拍板）**：`PetPrefs.快速迭代期每次启动重建=true` 期间，每次进程启动（含桌宠 exe）pet.json 易变状态（缩放/位置）重建清零回默认——**「桌宠位置/大小记不住」=预期勿当 bug 修**；key/快捷消息/语音设置保留；迭代期结束用户宣布后开关改回 false（docs/20 §1.6）
- 像素级命中（MeshCollider 动态烘焙蒙皮网格；**2026-08-27 烘焙策略=一次性补烘**：周期性 0.3s 重烘全删——待机姿势近恒定碰撞体恒有效，重 cook 15-22ms 尖峰是切换停顿主凶（219 HITCH 中 214 条同帧实证）；只在交互（动作/拖拽）结束 2s 后补烘一次（`烘焙恢复宽限秒`，连续交互顺延）+ `cookingOptions=UseFastMidphase` 快烹饪。旧"光标近旁才烘"门控已删——它把尖峰安排在抓取前一刻）
- 输入穿透/置顶/拖拽/双击退出、视线跟随（PetLookAtController）
- **边缘坐（2026-08-27 目检通过；2026-08-28 补窗口底边待复测。PetEdgeSitController 挂 PetWindow 物体，docs/19 §6.2）**：松手磁吸坐窗口顶边/**底边**（坐下沿=身体在窗前腿垂窗下，骨盆锚 r.Bottom，全体横框最近者胜）/任务栏顶（磁吸窗 上120/下60/水平160px 场景序列化值——调手感改场景值勿只改代码默认值）；判定/贴合基准=**骨盆**（非脚线）；窗口顶/底边用 DWM 可见帧；坐定纯坐（打招呼/小动作压制）；锚定窗口最小化/关闭→eSheep 式重力掉落（2800px/s²）途中最矮窗口顶可接住+任务栏顶兜底（**掉落只落顶边**——下落只能落在上方表面，跨过某窗底边前必先跨过同窗顶边）；坐姿下滚轮缩放=切站立待机→稳定 0.3s 重新落座（防屁股浮离窗沿）。坐姿动画=合成 SitUpright（Standby 上身+SitLoop 腿/手势，SitLoop 原版是"生病坐姿"弃用）——**重生成链**：改 `.codely-cli/tmp/make_sit_upright.cjs` → node 跑 → 哈希修复菜单 → gi_tangent_batch → gi_pos_center → ImportAsset(ForceUpdate)+SyncInternal → 构建。**合成动画两铁律：①换某骨父链保世界取向的 Δ 补偿链必须逐骨完整（漏锁骨差 7°）；②拼多源 clip 必须统一时间轴（v1 拼两源时长不一=尾段定格+循环接缝错位）**
- **拖拽+拎起（2026-08-26 深夜终案+2026-08-27 挣扎/放下反应，docs/19 §6.1）**：身体=刚体 1:1 直跟光标（eSheep 直移语义，**无钟摆/重力/倾角**——用户拍板"拖拽中不需要任何摆动，摆动的应当只有四肢"❌2026-08-27 挣扎推翻此条）；四肢=4 条欠阻尼角弹簧（PetDragPhysicsController：光标速度低通 τ=50ms→水平滞后+竖直外展，外展上限 10°/收拢×0.35），PetWindowController.LateUpdate 以世界 Z 轴旋转叠加到 L/R UpperArm+L/R Thigh（**Transform.rotation 即世界旋转，直接前置乘即正确——勿做父系共轭换算**，曾致左右手反向摆；方向符号按目检标定：世界 Z 负角=四肢向右甩，滞后=+vx）。松手即停（骨盆冻结+弹簧归零 0.5s；飞行/弹跳/落地反应旧链路已删）。拎起播专用 `Drag01` 瘫软 clip（躯干 4 骨 C 型塌陷 Spine25/Spine1 50/Neck45/Head55°+四肢 12 骨垂落）+Confuse 表情+转身角 45°。**改拎起姿势**：改 `.codely-cli/tmp/PetDragPoseMeasure.cs` 的 Tilt 常量 → execute_csharp_script 跑出 drag_pose.json → `node .codely-cli/tmp/generate_drag_clip.cjs`（幂等，从 Standby 重派生，REPLACE_COUNT=16）→ ImportAsset(ForceUpdate)+SyncInternal → 重建。**Q 版骨架调参实证：短脊柱+大头，Spine/Spine1 前倾 15/30 只降头 1.7cm 出不来塌陷，25/50 起步；Neck/Head 别超 55°——85°/95° 是"头转朝地面"（下巴顶朝观众）**。手感参数全在 PetDragPhysicsController Inspector（摆动增益/外展增益/摆动频率/摆动阻尼比/外展上限）。**挣扎（2026-08-27 用户要求）**：拖拽期全身轻微摆动——侧摆±2.5°（绕骨盆钟摆）+扭动±4°（第三频率×1.37）+四肢反相扑腾±6°（叠加进取四肢摆动输出），两频叠加（次级占比 0.53）防机械摆锤感；包络渐入 0.4s/收尾随剩余时间线性衰减/相位全程连续（再抓无跳变）；应用层=应用物理帧把挣扎摆/扭叠加进根旋转（绕骨盆枢轴补偿已有）。参数 Inspector 中文可调（挣扎摆幅/挣扎扭幅/挣扎频率/挣扎次级频率占比/挣扎渐入秒/四肢挣扎摆幅，单项 0=关闭）。**放下反应（2026-08-27 目检通过，8e2a74e）**：物理收尾结束按拖拽时长三档——<3s 无反应回待机/≥3s 害羞 Shy01AS/≥7.5s 生气 Anger（含情绪映射表情，播完自然回待机）；PetDragPhysicsController.本次拖拽时长（松手冻结）+PetWindowController.拖拽秒 透传；阈值/动作名在 PetBehaviorController Inspector「拖拽放下反应」区。**DestroyImmediate 移除组件后组件列表会留 null 槽位**（2026-08-26 实证，构建警告 "script is missing"）——清理用 `GameObjectUtility.RemoveMonoBehavioursWithMissingScript`（SerializedObject m_Component.DeleteArrayElementAtIndex 报 "not allowed to modify data property" 无效）。

## 动作切换层（2026-08-27，PetInertializer 惯性化 + 诊断；2026-10-11 抽搐双根因修复+窗口统一 0.3s）

- **惯性化切换（GoW4，用于随机打断路径；预知切点=尾段混合，见「动作过渡」行）**：PetAnimSwapper Play/PlayOnce=硬切+`惯性化器.Trigger(动作过渡秒)`；PetInertializer（LateUpdate -200，Animation 求值后/叠加层前）捕获每骨偏移 x0/速度 v0（帧间实际增量 dq 投影防 ±2π 抽搐），五次多项式 C2 衰减归零。**过渡窗口全档统一 0.3s（2026-10-11 拍板「统一成拖拽那种 0.3s」——动作过渡秒 0.6→0.3，双资产+代码默认同步；拉引幅度自适应保留——偏移<10° 全额拉引 2.5、≥60° ×0.3，窗口收缩档因基准已 0.3s 恒等）**。调切换手感=Inspector：起步拉引系数/拉引全额偏移度/拉引衰减参考度/拉引最低倍率/大偏移窗口秒。
- **「播完抽搐」双根因（2026-10-11 修复，全案 docs/14 §140/§141）**：①竞速放大器=随机小动作计时器长拖过期→反应播完下一帧立即抢切→双捕获竞速 v0 瞬态污染——修=`回待机保护秒`（PetBehaviorController，默认 3s，oneShotFrame/physicsEndFrame 两处回待机点起表、不重置原计时器）；**勿当 bug 修：反应/单次动作播完 3 秒内只待机+视线跟随=本修复预期行为**；②真根因=惯性化捕获**双通道独立激活（位置>1e-6/旋转>1e-4）而输出层对 active 骨两通道都求值**——某通道本次未激活时系数数组残留上一次捕获旧值=幽灵旋转跳变（Shy 播完躯干链挂旧系数 10.9~33.8° 实锤）——修=未激活通道显式清零（_posX0/_posV0/_rotX0/_rotV0）；**通则：多通道系数数组复用代码，「本次未激活」必须显式清零——数组残留旧值+输出层无条件求值=跨捕获状态泄漏**。
- **抽搐/顿挫类取证法（可复用）**：帧级探针=exec_runtime_script 注册 EditorApplication.update 只读委托逐帧记录（动作切换/捕获参数反射/全骨帧间最大跳变/deltaTime/补烘时刻）+**系数数组逐捕获快照对比**（值跨捕获不变+active=陈旧铁证）；曲线 API 在 Tuanjie 上对 legacy clip 返回零绑定时改走同帧克隆采样法（未激活 holder 下 Instantiate+SampleAnimation+同帧 Destroy）——docs/14 §140/§141。
- **视线静默淡出（PetLookAtController，2026-08-27 v2）**：抓起/仪式动作进入静默=输出 `Slerp(动画姿态, 平滑值, w)` 权重混合（w 从 1 指数衰减）——停写时输出恒等于动画姿态，结构性无跳变。v1 绝对覆写的追赶滞后在停写瞬间一次性释放="转身完成瞬间头角度突变"根因（勿回退）。眼球同路径（终点=动画曲线姿态非中性基线，GI 模型 +EyeBone 有 clip 曲线）。
- **切换诊断留库（2026-08-28 起仅桌宠进程打）**：`PetInertializer.打印诊断`（每次捕获一行：骨数/最大偏移骨名/平均/反向 v0 骨数/捕获速度均值/衰减剩余@0.1-0.3s）+ PetAnimSwapper `[PetAnim] 切换 A → B` 行——手感问题先看数据再动手。**门控=PetMode.Enabled**：同一组件随 PaimonInGameRoot.prefab 跑进主游戏进程（游戏内派蒙形态）后，无条件打印会刷主游戏控制台（Debug.Log 在 Editor 带堆栈提取，量大拖慢编辑器）——改诊断逻辑勿拆此门控。
- **PetFingerPoseController 在 GI 模型上是死代码**（查日文骨名親指０.L，GI 是 Bip001 名全 null）——手指姿态走 clip 曲线；勿把它的 SetPose 调用当成手指会动的原因。

- **legacy Animation.Play() 播完的 Once clip 重播 time 正确归零从头播**（实测）——排查切换类动画 bug 勿再疑"重播冻结在结尾姿势"。

## 游戏画面内版派蒙（2026-08-28 落地，docs/19 §6.4，PetInGameHostController）

- **架构速查**：设置"派蒙"栏 petForm（0=桌面进程/1=游戏内）热切换+启动分发（`GameScene.InitializeStartupScene` 内 `Wargame.Start()` **之后**——存档加载在 [PostConstruct]，Awake 期读 CurrentSave 恒默认值，勿挪回 Awake）；游戏内实例=`Resources/PaimonPet/PaimonInGameRoot` 实例化+DontDestroyOnLoad+挪 (0,10000,0)；全屏 RT（屏幕×rt倍率）+RawImage 铺满+**正交相机**（透视下模型移出中心即斜视畸变，桌面版模型恒居中故无此问题——勿改回透视）；模型根在视野内移动=派蒙移动；缩放上限动态钳 0.95×屏高。
- **交互=全轮询 legacy Input**（Input.mousePosition/GetMouseButton/mouseScrollDelta，勿走 EventSystem/新 InputSystem）；事件挡板=全屏透明 Image 按命中开 raycastTarget（命中派蒙吃点击/未命中穿透，桌面 WS_EX_TRANSPARENT 同构）。
- **拎起姿势应用层已合一进 PetHostBase（2026-08-28 共用化重构）**：拎起姿势角帧（角平滑+根旋转+挣扎+绕骨盆枢轴补偿）/四肢摆动应用帧/命中烘焙/缩放平滑两形态共用——桌面版移窗钉骨盆（收口 override=旋转+位置精确还原基准）↔游戏内版移根（基类默认收口=骨盆枢轴补偿归位保留拖拽位置），视觉等价。改拎起手感=改任一侧宿主 Inspector 的 拎起横躺角/拎起转身角/横躺融合速度（同名字段在基类）。
- **2026-08-28 三修复**：①游戏内松手保持被拖拽姿势=PetBehaviorController.物理结束帧 空分支漏回待机（已合一为"未被边坐/屏幕坐接管→回待机"）；②游戏内热切换退场播完仍停留数秒=等待条件 behavior.enabled 永真（已改退场完成回调当帧销毁+行为层 _退场完成 冻结末帧+宿主按 退场中 冻结拖拽/滚轮）；③桌面边坐补窗口底边（§6.2）。**游戏内屏幕坐二轮对齐（同日，用户目检磁吸太大+坐太低）**：坐线=屏底上方 4.5%（≈任务栏顶——任务栏高度随 DPI 等比≈4.4% 屏高）+磁吸上120/下60px 像素语义（桌面版同参）+贴正 1.2s 逐帧钉骨盆（桌面版"坐进去"观感）+删 0.3s 拖拽门槛（桌面版无）；坐定中缩放重坐未移植（已知差异）。参数在 prefab 的 PetInGameHostController Inspector（上/下吸附范围像素、坐定底部偏移、坐定贴正秒）。
- **改 PetInGameHostController 的 Inspector 字段注意**：它预挂 prefab（不是场景）——序列化值在 `Assets/Resources/PaimonPet/PaimonInGameRoot.prefab`，改默认值须 LoadPrefabContents+SerializedObject 写入（同铁律 12 的 prefab 版）。
- **坑（实证）**：①ScreenBlurRendererFeature 必须按 `targetTexture==null` 过滤相机——RT 相机输出覆盖全局 `_ScreenBlurTex`=毛玻璃面板全黑；②prefab 内"序列化字段指向桌面版组件"（PetBehaviorController.窗口控制器 等）合法为 null，守卫必须按 IPetHost 宿主判空；③游戏失焦时 Input 冻结=拖拽/视线停住（已知边界，桌面版无此限）；④**宿主 Awake 末尾接聊天() 任何异常=Unity 禁用整个宿主组件（官方文档：Awake 抛异常→禁用）→ Update 全停=点不了拖不动而模型照常渲染**（2026-08-29 实证：SendBtn 已有 Image 再挂 TMP 违反"一 GameObject 一 Graphic"→AddComponent 返回 null→NRE 穿透→宿主陪葬）——已加 try-catch 防护（聊天失败只禁用聊天组件），**宿主 Awake 内一切可选功能调用都必须是这个防泄漏结构**；⑤**程序化 UI 文字永远挂子物体**（Image/Button 父+Label 子挂 TMP+TextCombiner，TextCombiner 与 TMP 同物体即可被 GetComponent 找到——2026-08-29 同日第二发现：聊天输入条因 BuildUI 中途炸而跳过末尾 SetActive(false)=常驻屏底）；⑥**模型跟随类 UI 锚点用包围盒不用固定 px 偏移**（2026-08-29 实证：气泡锚头骨+60px，Q 版头高出骨锚 112px@缩放1.365→气泡底压头发上 52px；改锚 hitMeshCollider.bounds.max.y 恒净空——缩放无关，抬手动作包围盒升高气泡还自动让位）。
- **验证清单**（编辑器 Play：`PetInGameHost.启动形态(1)` 直调）：全屏 RT 建立/骨盆归一化摆位/拖拽转身 44.9°+骨盆漂移<2% 屏高/滚轮缩放/挡板穿透；真机复测看 Player.log `[PetInGame]` 行（Info 级在 Release 包被 GICLog 压制，Warning 级可见）。**但 2026-08-29 实证：exec_runtime_script 进 Play（Boot 场景全游戏启动）会把编辑器主线程卡死**（CPU 满烧+日志零增长+桥任务无限重试堆到 28 个，330s 超时后 CloseMainWindow 无效只能强杀重启）——聊天 UI 类纯构建验证改用**编辑模式 exec_editor_script 直调 WireHost**（克隆 prefab+建 Canvas+try-catch 断言结构后 DestroyImmediate，3 秒完事且零 Play 风险）；宿主交互类动态验证交用户目检，勿再走全游戏 Play。

## GI 模型接线要点（2026-08-25 定案）

- **GI 直读动画零切线已根治（2026-08-25）**：AssetStudio 导出的 GI .anim 全部 inSlope/outSlope=0（165fps 播 60Hz key=每 key 速度归零的 S 曲线脉冲，丝滑度主因）+ 四元数 hemisphere run 符号跳变。**GI 动画重新导出/新增 clip 后须跑三步**：①菜单 `Tools/桌宠/GI原始动画: 哈希路径修复` ②Node 切线批处理 `node .codely-cli/tmp/gi_tangent_batch.cjs`（FD C1 切线+顺序传播符号连续化，幂等，14s/199 文件）③Node 位置归位 `node .codely-cli/tmp/gi_pos_center.cjs`（Bip001 编排位移均值归位，幂等）→ 编辑器逐文件 ImportAsset(ForceUpdate) 重导。批处理脚本缺失时按 docs/19 §2026-08-25 对应段重建（切线数学=管线 SmoothKey v22）
- **位置归位三条判定规则**（gi_pos_center.cjs）：位移系（Root/Motion 骨位置曲线范围>0.5 漂移）跳过、Disappear 跳过（退场飞离是编排本意）、**Bip001 曲线近恒定（范围<0.05）跳过=姿势本身**（SitLoop 坐/Sleep01 躺的骨盆高度，归位会悬空坐）。**幂等铁律：ref 必须外置固定常量**——动态取 Standby t0（批处理自身会改的文件）= 每跑一次全体再漂一次（曾两轮跑飞全体 X 漂 -8cm）
- **窗口体制终案 v3 固定画布（2026-08-26 夜三次重构，用户目检通过）：动画期间窗口/根/相机完全静止，绝无"播动画的副作用"**——窗口恒=750×825 逻辑×DPI×缩放上限固定尺寸（宽 550→750 因高度被工作区95%钳制顶格、横向是唯一可扩轴）；窗口唯一移动源=①启动停靠/pet.json 恢复 ②拖拽物理绝对定位（骨盆客户区投影钉物理目标）③防丢拉回+防隐形守卫（完全出虚拟屏才干预）。**源码实证：VPet 全动画进固定 500px 画布仅走路图移窗（其余 MoveTimer.Stop），eSheep 唯一权威状态 PositionX/Y 只由 XML 显式步进累加（待机=0）——主流位置精确是结构性的**。**勿恢复任何"动画期移窗/移根"**：绝对补偿版（v2）随机游走漂移根因=归零依赖"混合回待机恰好回到锚点捕获相位"（待机带微动相位永不对齐）+拖拽打断时基准根=中途补偿值+落地反应混合中途重锚，每次偏差烤进下一锚点成永久残差（用户实证"动作越多越漂直至不可见"+待机窗口跟微摆）；v1 双环反馈=拖拽恒半速。**全屏覆盖勿复用**：帧率腰斩结论已被重测推翻（vsync=1 时代产物；vsync=2 下全屏稳态 avg 7.8ms），真实废弃理由=CPU 单核 98% 满载+遮蔽交互。画布性能矩阵（--pet-canvas-px 钩子留库，空格传参 `--pet-canvas-px 3200x2000`）：2.40MP avg7.53/CPU80% → 3.38MP 7.61/84% → 4.81MP 7.85/81% → 全屏 7.8/98%——**画布≤3.4MP 性能免费，要更大画布调 窗口逻辑宽 即可**。PetKeepInBounds 已删。pet.json v1 schema（缩放+窗口原点）。CPU≈80% 单核是 vsync=2 满刷既有成本非回归（降耗=Inspector 垂直同步=2）
- **验证切线生效禁用 GetCurveBindings/GetEditorCurve**（legacy clip 编辑器视图不可信，会被 m_EditorCurves 劫持或 bindings=0）——唯一可靠验证=`clip.SampleAnimation(模型, t)` 165fps 密集采样算骨角速度序列，运动段锯齿比<10%=C1 生效（实测 1.8%），零切线≈30%+。SampleAnimation=运行时绑定链路=构建同款
- **Standby.anim 的 m_EditorCurves 巨段副本（976k 行）已置空**：GetCurveBindings 视图劫持+AnimationWindow 重保存反向覆盖双坑；勿恢复；运行时主曲线不受影响
- **情绪层 v2（2026-08-25）**：PetEmotionController 情绪表=多 Morph组合（嘴+眉+眼联动，10 情绪 25 morph）；PetAnimSwapper 情绪映射 13 条（Greet→Happy、Show_→得意、Sleep/SitLoop→Sleepy 等）。改情绪=改场景序列化值（Inspector/SerializedObject），代码默认值仅兜底；新增情绪先 GetBlendShapeIndex 烟测防拼写错
- **动作过渡（2026-10-17 现状：预知切点=尾段混合、随机打断=惯性化；拍板「预知下一个动作是什么时，就采用尾段混合」）**：①单次动作→待机（唯一预知下一动作的切点）——oneShotFrame 在剩余≈过渡秒×0.9 时提前切 `PetAnimSwapper.PlayBlended`（CrossFade 混合窗口与动作尾部重叠、收尾帧在混合中淡出；动作过渡秒 0.3=全档统一〔2026-10-11 拍板，0.6 旧值勿改回〕）；②随机打断（拖拽/反应/UI 按钮 Play/PlayOnce）——硬切+PetInertializer C2 衰减（任意切点无缝；**尾段混合进行中被打断=Trigger 从混合姿态重捕获，仍无缝**）；③出场仪式不混合（落定拍点不被待机稀释，完整播完走 finished 分支硬切+惯性化）；退场走独立分支。**勿当 bug 修：单次动作结尾 ≈0.27s 处开始与待机混合（不再播完整收尾帧）=2026-10-17 拍板预期行为**
- **GI 原始动画哈希路径修复（2026-08-25 根治 Show 王冠/头发/披风/手指僵直）**：AssetStudio 导出的 GI .anim 里辅助骨（+EarB 王冠/+HairS 头发/+AmiceB 披风链/部分手指骨）曲线路径是哈希字面量 `path_<CRC32>`，Animation 逐字绑定必死。**GI 动画重新导出/新增 clip 后必须跑菜单 `Tools/桌宠/GI原始动画: 哈希路径修复`**（PetGIAnimHashFixTool，幂等，有干跑；11 个未解析哈希=骨不在 FBX 骨架，不可修属预期）。跑完需重新构建桌宠包才可见。
- **Body 网格 2 材质槽 = [身体 | 头发]**：头发+虹膜（291 顶点，采样头发贴图右下星空区，同 MMD 眼睛网格机制）+发饰全在槽 1——接线必须 `sharedMaterials` 按槽赋值，**禁止 `sharedMaterial=` 单值赋值**（曾致"头发渲染身体贴图+星空跑到头发上"+"虹膜变白布/眼睛只剩眼白"两大目检 bug）。接线菜单 `Tools/桌宠/GI官方模型: 材质与场景接线`（PetGIModelSetupTool，幂等）
- **摆位基准 = Standby 同源动画烘焙包围盒对齐 MMD**：GI_Root scale≈0.0089、模型在 Z≈0 近相机小尺寸体制（屏幕占比 42.9%/底 viewportY 0.315，与 MMD 版一致；docs 旧"基准高 18.38"是幻影勿信）。跨模型视觉对齐一律 AnimationMode.SampleAnimationClip + BakeMesh + localToWorldMatrix 实测，两端（本体/替换模型）各烘一次逐维对齐（高/底Y/中心XYZ 五项零误差判据）
- **EyeStar 金星条带默认隐藏（2026-08-25 目检 bug 定案）**：官方立绘/Q版头像实证默认眼神=干净浅蓝虹膜+黑瞳+白高光，无星形图案（星星在发饰上）；"星星眼"是特写表情梗。且该星形几何比虹膜盘大 3 倍多（烘焙实测 Y 0.022 vs 0.006），金色不透明渲染=巨大金星糊满双眼。MMD 基准版也无此层。工具已改为接线后 SetActive(false)；想恢复=场景里重新激活 EyeStar 节点
- **披风星空 = 合成贴图（2026-08-25）**：Cloak_Diffuse 只是白→蓝渐变底色，官方银河披风的星点在 Cloak_Lightmap——但**官方 Lightmap 走光照 UV 通道，本项目网格无 UV1，星点位置与 Diffuse UV 空间不重合**（原位叠加实测全落星稀疏区=渲染无星）。工具做法=提取 Lightmap 亮像素星点（22 颗）后伪随机散布到 Diffuse 蓝色内衬区（V<0.45）生成 `NPC_Kanban_Paimon_Tex_Cloak_Composed.png`，白区不撒星。重新生成=删合成贴图+重跑接线菜单（种子固定幂等）

## 渲染风格定案（2026-08-26 v8：纯官方贴图×原神式基色暗化描边——勿重走弯路）

- **终态=纯官方贴图×细描边**：`_ShadowStrength=0`/`_RimStrength=0`/SDF 关。描边宽 **0.2/0.18/0.15**（身体/头发/披风，脸恒 0）。材质版本门控 `_StyleVer=7`（`PetGIModelSetupTool.UpgradeToonV7`，幂等重跑不覆盖 Inspector 调参）
- **描边色=原神式基色暗化（2026-08-26 升级，v7 固定暖棕已废）**：`_OutlineColorMode=1`（shader OUTLINE pass 采样主贴图）×`_OutlineTint (0.5,0.45,0.4)` 逐通道——白衣→冷灰、肤色→暖棕、深发→深发色，随固有色变化（原神逆向实证"outline is everywhere a different color depending on the base color"；纯黑/固定色都不是原神做法）。mode=0 回退固定色 `_OutlineColor`。原神另一档（未做）：ilm/Lightmap **A 通道逐区域描边宽度**（主轮廓粗关节细，有主次）——本项目无 UV1 官方 lightmap 不接，每材质统一宽度。CreateMat 已幂等对齐 mode/tint
- **演化史（v4 纯贴图→v5 开卡渲→v6 修发绿→v7 全关+固定暖棕描边→v8 基色暗化描边）**：v5 按官方截图重开 ramp 调子+边缘光+SDF → 目检"发绿"：Hair ramp 0.40 行**过渡带 u∈[0.82,0.92] 是绿占优段**（G 反超 R），softness 0.15 宽过渡大面积采样=头发绿；v6 收窄过渡 0.03 → 仍报"全身发绿"（白衣薰衣草紫影+皮肤紫灰影小窗无环境光下整体读脏）+ 用户拍板"不需要阴影" → v7 全关。**结论：桌宠小窗无环境光，官方贴图自带烘焙渐变+细描边即"原神味"；游戏里的原神味大半来自场景光+后期，ramp/SDF/rim 在无环境光下是负资产——勿再主动重开，重开须用户明确要求**
- **ramp 行选档实测**（256×20 行带制，重开时直接用）：身体 0.25 薰衣草带/脸 0.75 皮肤带/头发 Hair 0.40（避开 body 0.4 行黄绿亮端 0.92,0.93,0.82）/披风 0.925。**ramp 行内过渡带不可凭两端点色推断，选行前须 u 步长 0.02 细扫全程**。ramp/SDF/虚拟光全部留接线在材质上，Inspector 调 `_ShadowStrength`/`_RimStrength`/`_FACESHADOW` 即回
- **Tuanjie shader_feature 局部关键字只增不删**：`DisableKeyword`/FindAll 数组移除法均无效（2026-08-25 GI_脸实证）。唯一可靠移除=**清空整个 shaderKeywords 数组**（`m.shaderKeywords = new string[0]`）+ SaveAssets + ForceUpdate 重导入；PaimonToon 材质唯一局部关键字是 _FACESHADOW，清空安全
- **描边宽度是"幂等对齐项"**（CreateMat 每次重跑都对齐，含 _OutlineColorMode），风格参数（ramp 行/强度/边缘光）是"版本门控项"（_StyleVer 提升才写一次）——改描边直接改 CreateMat 调用参数重跑接线菜单即生效，不需要提版本
- **描边随缩放等比跟随**：视图空间偏移 × `relScale=clamp(objScale/0.0064, 0.25, 4)`（0.0064=Paimon0.72×GI_Root0.0089 基准）。滚轮缩放（模型 localScale 0.4~最大）时描边与模型等比，相对粗细恒定——缩到最小"看起来不变"属预期（等比+发丝级被像素量化），非 bug

## 未决/待做（动手前先问用户）

- GI 官方模型已落地（2026-08-24 深夜，docs/19 §2.2 落地记录）：PaimonPet 场景已切官方 FBX（76 骨+48/48 权重+49 语义 morph），199 条 GI 原始 .anim 零重定向直读（Animation 挂 NPC_Kanban_Paimon_Model 骨节点）。**2026-08-25 材质槽/体型/渲染风格三定案**（见上两节）。遗留：PetLookAt 眼球骨与 GI 曲线叠加待目检
- 拖拽已实现终案（2026-08-26 深夜，见"已验证子系统"节+docs/19 §6.1）；拎起姿势 Drag01 已随拖拽目检通过
- 边缘坐已实现目检通过（2026-08-27，见"已验证子系统"节+docs/19 §6.2）；**边缘探头已砍（2026-08-27 用户拍板不需要，勿再做）**；出场/退场动画与待机小动作轮换已实现（2026-08-24，行为层）
- **游戏画面内版派蒙（2026-08-27 立项进行中，docs/19 §6.4）**：主游戏进程内悬浮形态（安卓/省内存 Windows 玩家），交互复用桌面版全组件（边坐等 Win32 交互除外）；设置新增"派蒙"栏目（形态切换+连带关闭收纳）。设计细节以 docs/19 §6.4 为准
- MMD 版兜底（Paimon_arm/Paimon_mesh/_DropShadow 场景内禁用留存，恢复=激活+Animation 挪回 Paimon 根+引用改回）
- DPI 换算已完成、多显示器跨屏拖拽待定（边缘坐磁吸/掉落已用虚拟桌面坐标天然多屏，跨屏体验未专门验证）
- 已废弃勿复用：全屏覆盖窗口体制（帧率腰斩）、PetDanglePoseController 程序化垂落层（代码留库但场景无挂载）、Sleep01+横躺 90° 仓鼠式拎起（拎起横躺角 Inspector 可调回 90 复刻）
