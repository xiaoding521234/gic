---
name: gic-audio
description: GIC 音频系统（AudioManager）使用规范。触发条件：一切声音相关的新增、修改与排查——播 BGM/切音乐/弹层界面配乐、播音效/角色语音/配音、音乐状态 Push/Pop、BGM 音量被压低不恢复、没声音/不出声、音乐重复播或叠音、MusicType 优先级、AudioClipRandom、位置/区域 BGM 配置填充。触发词：音乐、BGM、PlayMusic、StopMusic、PushMusicState、PopMusicState、PushMusicVolume、音效、SFX、PlaySFX、语音、PlayVoice、AudioManager、配乐、音量、位置BGM、区域BGM、audioTheme、dayAudios、nightAudios、音频填充、放音乐、放首歌、声音、响度、静音、循环播放、声音叠了、声音大小、没声音、配音、ost。凡话题涉及"声音/音乐/音效"即激活，不确定时也激活。
---

# GIC 音频系统规范

代码：`Framework/Audio/AudioManager*.cs`（partial：主/Music/MusicState/MusicTrack/MusicType/SFX/Voice/Volume）。MonoBehaviour 场景单例，静态入口 `AudioManager.Instance`（Awake 注册）。DI 懒注入模式（与 GameScene.Awake 顺序无保证）。

## UI 交互音效 UiSfx（2026-10-25，素材=本地原神解包官方音效）

`UI/Common/UiSfx.cs`：`UiSfx.Play(UiSfxKind kind, float volumeScale = 1f)` 单源入口——Resources 懒加载缓存（`Audios/UI/`）→ `AudioManager.PlaySFXOneShot`（SFX 混音通道）。**文件名=枚举名 snake_case**（Click→ui_click.wav；18 枚举↔18 文件一一对应，勿改名）。库存：Click（原神菜单同款沉闷咚，大厅按钮在用——2026-10-25 用户拍板「沉闷的」换掉首版脆 tak；换音=同文件名内容替换+ImportAsset(ForceUpdate)，guid 不变）/ClickDing/ClickSoft/ClickHeavy（沉实敲梆）/Confirm/ConfirmBright/HeavyConfirm/Toggle/PanelOpen/PanelClose/CardFlip/PageSwitch/Popup/Notify/ItemGet/Pickup/Sparkle/Achievement；另有 wish_shoot/wish_hit（WishDrawController 序列化引用）+wish_star_fly/wish_sparkle（祈愿表现扩展备用）。既定接线位：大厅八按钮=MainHallScreen.InitializeButtons 多播监听 Click、卡牌点击=Card.OnClicked CardFlip、面板开=UIManager.Open PanelOpen、面板关=ScreenBase.CloseScreen PanelClose。**新增 UI 音效交互三步**：①确认/新增 Resources/Audios/UI/ 素材（GI 提取管线=gic-gi-extract skill「音效提取」节）②枚举加一项 ③调用点 `UiSfx.Play(...)`；勿绕过 UiSfx 散写 Resources.Load。缺素材静默+Warn 一次。**换音/导入配方**：同文件名内容替换+`ImportAsset(ForceUpdate)`（guid 不变零接线改动）；新文件导入器=DecompressOnLoad+PCM——**坑：2022.3 的 preloadAudioData 在 AudioImporterSampleSettings 上、loadInBackground 在 AudioImporter 本体，字段放错位置报 CS0619 过时**。

## 音乐 API 速查

| API | 用途 |
|-----|------|
| `PlayMusic(clip, musicType, loop, fadeInTime, onComplete)` | 切 BGM（同优先级同曲跳过；低优先级被丢弃） |
| `SwitchMusicWithFade(track, fadeOutTime, ignorePriority = false)` | 淡切（昼夜跨界/战斗音乐切换）：旧曲淡出 fadeOutTime → 新曲按 track.fadeInTime 淡入（单源顺序淡变无交叉重叠；无在播=等价 PlayMusic 直接起播）。淡变时长=AudioManager Inspector「时段切换淡变」两字段。**世代校验**：`playbackEpoch`（StopCurrentMusic 递增）——淡出途中被 StopMusic(0)/Push/PlayMusic 接管则放弃起播，防残留曲冒出/双播。**`ignorePriority:true`**=忽略 MusicType 优先级守卫（战斗曲→探索曲降级回落用） |
| `GetMusicRemainingSeconds()` / `IsMusicFading` | 在播曲剩余秒数（无在播/暂停返 -1；供曲终前淡切计时）/ 是否处于淡变中（淡入/淡出协程活跃，含淡出→起播衔接期） |
| `PlayMusicWithInterval(clip, ..., intervalBefore, intervalAfter, ...)` | 带前后间隔循环 |
| `StopMusic(fadeOutTime)` | 停止 |
| `PushMusicState(clip, musicType, ...)` / `PopMusicState(fadeOut, fadeIn)` | 压栈保存当前 BGM，弹栈恢复播放进度 |
| `PushMusicVolume()` / `PopMusicVolume()` | 只压音量不动曲子（轻提示场景） |
| `PlaySFX(clip, volumeScale)` | 音效 |
| `PlayVoice(unitName, clip, volumeScale)` | 角色语音（复用 Voice 通道） |

## MusicType 优先级（数字大可顶掉小的）

`Relaxed(0)` 休闲 < `Battle(1)` 战斗 < `Exclusive(2)` 神明专属压迫感（巴巴托斯/摩拉克斯等）。新 BGM 优先级低于当前→丢弃；同曲同级→跳过。

## 弹层 Screen 音乐铁律

**继承 ScreenBase 的 Screen 禁止直接调 AudioManager.Push/Pop**——绕过标志位失去幂等，必用基类 Safe 系列：

```csharp
PushMusicVolumeSafe();                          // 进界面只压音量
PushMusicStateSafe(clip, MusicType.Exclusive);  // 进界面换专属曲（恢复时回到原曲原进度）
PopMusicSafe();                                  // 恢复（未 push 时空操作；重复调用幂等）
```

- CloseScreen 标准模板会自动 PopMusicSafe；OnDestroy 四件套再兜底 pop 一次（幂等）
- **退场动画协程里不要再手动 Pop**——模板统一收尾（P7 曾修双重 pop bug）
- 根场景 MainHallScreen 不继承 ScreenBase，自己管理

历史 bug 教训：地图锚点传送路径漏 pop → 回大厅后 BGM 音量永久压低；强卸载路径不 pop → 音乐泄漏。都因绕过 Safe 系列。

## 冷却期快照（2026-08-21 修复，docs/14 §10）

位置 BGM 这类「播完一首 → 冷却 10s → onComplete 链下一首」的音乐，在**冷却期内**被 Push/Pop 打断曾导致播放链永久断头（协程挂起点被杀、快照误判为暂停）。已根治：快照记录 `MusicPhase`（None/DelayBefore/Playing/Paused/IntervalAfter）+ `pendingInterval` 剩余秒数（时间戳 `intervalEndTime` 由生命周期协程维护），Pop 时从剩余冷却继续复活整条链。

- 带间隔冷却的音乐一律走 `PlayMusicWithInterval`/`MusicTrack`（intervalAfter+onComplete 链），**不要在业务层自管冷却计时**——自管脱离快照体系会复发断链
- 动 AudioManager 生命周期协程（Delayed/MusicLoop/MusicCompletion）时保持不变量：新增间隔等待必须写 `intervalEndTime`，终止必须走 `StopCurrentMusic`（它会清时间戳）
- 排查冷却恢复是否生效：Pop 时日志 `恢复音乐冷却：xxx 剩余 Ns`

## 响度规范（2026-08-21，docs/14 §11）

**音源血统决定响度**：平台下载的官方 OST（发行母带，-11~-14 LUFS）与游戏内提取的音频（游戏内混音压低留余量）天然差 2~6 LUFS。混用两种来源时，提取版必须 loudnorm 对齐，否则该区域 BGM 明显偏小（至冬堡实证）。

- 位置 BGM 响度基线：白天 ≈ -11.5 LUFS、夜晚 ≈ -13.5 LUFS（对齐那夏镇实测值）；**峰值归一不够**（只对齐最响瞬间），必须两遍 loudnorm
- loudnorm 带 measured_* 参数 + TP=-1.0；`linear=true` 超峰限会静默回退动态模式（轻微压动态，BGM 场景可接受）
- 测量用 `ffmpeg -filter_complex ebur128` 取最后一条汇总；重编码只做一遍（多代叠加需从 git 原始版重来）
- Unity AudioImporter `normalize:1` 对 Streaming 音频不生效，别指望导入侧兜底
- **响度归一适用范围收紧（2026-09-14 用户拍板）**：**平台下载曲目一律保留原生响度直转，不入库归一**——位置曲库除至冬（解包源）外全为平台血统，用户接受平台母带间响度差（实测《旅人的暂歇》-19.1 LUFS vs 库内其余 -11~-12，同批平台源）；loudnorm 仅用于**游戏解包源**入库时对齐平台血统（至冬先例），且解包源入库前先测 LUFS 偏离平台库分布（现库实测 -11~-12）再归一

## AudioClipRandom

随机池（同一条语音/音效多个变体轮播）。`AddClip(clip)` 逐个添加；UnitConfig 语音填充工具会自动构建。

## 位置 BGM 配置（PositionConfig）

位置 BGM 不在 AudioManager 里配置，而在 `Resources/Configs/PositionConfig.asset` 每条 PositionData：`audioTheme`（主题枚举）+ `dayAudios`/`nightAudios`（两个 AudioClipRandom 池，按昼夜切换）。运行时直接用序列化引用，无路径加载。

- **昼夜切换时机（2026-09-22 定稿）**：自然跨界（真实时钟跨过 8:00/20:00，此前无事件可依、要等当前曲播完才换池）由 PositionManager.Update 每 2s 轮询检测（`GetCurrentTimePeriodQuiet` 无日志版防刷屏），跨界即广播 OnGameTimeChangedEvent——与 set_game_time 同语义同路径：GameTimeChangedHandler 走 `PlayCurrentPositionMusic(fadeSwitch:true)` 立即淡切（SwitchMusicWithFade），大厅背景（MainHallScreen 同事件订阅方）一并刷新昼夜表现。战斗中广播无害（位置曲 Relaxed 被 Battle 优先级丢弃，战斗链跨界由 BattleScreen 自行处理）。传送/初始化/复活入口仍为硬切不变。

- 文件命名规范：`Assets/Resources/Audios/Daytime|Night/{theme}_{daytime|night}_{N}.ogg`（theme 为 snake_case 前缀，如 `snezhnaya_castle_daytime_0.ogg`），用于填充时按主题匹配文件
- AudioTheme 枚举在 `Data/PositionConfig.cs`（None=0 / LempoIsle=1 / NashaTown=2 / SnezhnayaCastle=3 / MondstadtWilds=4 蒙德野外，2026-09-14 新增——星落湖用该主题，音频素材待用户放入：`mondstadt_wilds_daytime_*.ogg` / `mondstadt_wilds_night_*.ogg`）。新增主题三步：①加枚举值 ②音频按命名放入目录 ③填 PositionConfig 中该主题各位置的 audioTheme + 两个音频池（Inspector「根据前缀自动填充所有位置的音乐」按钮按前缀匹配批量填）
- **批量填充陷阱（2026-08-21 僵尸事故）**：新 ogg 未入库时，脚本里逐个加载会触发 on-demand 导入 + 全量 Refresh（~12s/文件）；脚本内"补导→重填"循环不收敛会占死主线程（曾循环 34 轮假死 15 分钟）。规范：新音频先让编辑器自然 Refresh 入库，填充脚本**单轮短跑**只写已导入资产的配置；失败打日志退出，不自动重试。详见 docs/14 §9

## 战斗地图音乐（激斗值驱动：环境曲 ↔ 战斗曲）

战斗地图经 **BattleMapConfig.position 绑定大地图位置**（星落湖=BattleMap_FirstMap→StarfellLake）：**环境曲**取该位置 PositionConfig 昼夜曲池（`MusicType.Relaxed`）；**战斗曲**取该地图资产 `BattleMapConfig.battleAudios`（`AudioClipRandom`；星落湖=蒙德野外战斗曲三首 `Assets/Resources/Audios/Battle/mondstadt_wilds_battle_{0..2}.ogg`）。环境曲**选池用战斗独立时钟时段，非全局游戏时间**（RTSFlowController 战斗独立时间系统：初始 6:00 整、**每秒 +1 分钟**〔现实 12 分钟一循环〕，时段边界沿用 TimeUtility.DayStartHour/DayEndHour 8:00-20:00）。

**激斗值与战斗状态（`Battle/View/BattleCombatHeat.cs`，纯客户端表现层，不进模拟/命令流/回放；按本端队伍隔离）**：
- **只计算己方 + 与己方交战的一方，也只影响双方**：`BattleCombatHeat` 按本端队伍（`BattleSession.GetTeamOf(LocalPlayerId)`）隔离——伤害双方有一方属于己方队伍时双方单位才进入战斗状态；与本端无关的第三方交战不计入。每个客户端各自计算、各自切自己的音乐（对手客户端按各自队伍独立计算；未参与队伍不放战斗音乐）。伤害/倒下事件来自 `BattlePlayer.DamageResolved` / `BattlePlayer.UnitFell`（`PlaySegmentCoroutine` 的 `Damage` / 真实阵亡 `Death(metadata==0)` 命令），`BattlePlayer.TryGetUnitCombatHeatProfile` / `TryGetUnitFallHeatInfo` 提供队伍与状态（尸体仍可查队伍）。
- 贡献：单位（角色与建筑）处于战斗状态时 **1~2★=1 / 3~5★=3**（存活且主世界维度才计入；尸体/离场/灵魂/地脉维度不计）；**协议核心**（`UnitTag.Core`）战斗状态固定 **+10**。
- 战斗状态：**对敌人造成伤害或受到敌人伤害**（不同队伍，同队伤害不计）→ 双方进入 **5 秒**战斗状态，再次触发刷新。**3 星及以上角色倒下**（真实阵亡，非消散/淘汰移除）→ 激斗值 **+10 持续 5 秒**（仅己方或处于己方交战集合的角色触发；多次可叠加）。
- 激斗值=己方交战集合中处于战斗状态的单位贡献之和 + 倒下加成；**达到 10** → 进入战斗音乐态。
- 低于 10 后进入 **10 秒宽限**：宽限期内回到 10 → 取消宽限、**继续播当前战斗曲（不重新播、不重置进度）**；超过 10 秒 → 退出战斗音乐态、淡切回环境曲。

**BattleScreen 链路**：
1. **开局淡出**：CoopScreen.StartGameTransition 首行 `AudioManager.StopMusic(0.5f)`——加载页只留进度旋律。
2. **进图环境曲**：BattleScreen.AssembleRoutine 装配完毕揭幕处 `StartBattleMusic(mapConfig)`——`PlayNextExploreTrack` 播环境曲（链式 `PlayMusicWithInterval(clip, Relaxed, intervalAfter 10s, loop false, onComplete 链)`：播完 → 间隔 10s → 按当前战斗时段重选池 → 随机下一首）。**昼夜跨界立即淡切**：`_onPhaseChangedForMusic`（Selecting）比对 `_currentExploreTrackPeriod` 与 `BattleTimePeriod`，在播曲属旧时段 → `PlayNextExploreTrack(periodSwitch:true)` 走 SwitchMusicWithFade；间隔冷却中（未在播）不插手、下次选曲自然换池。
3. **进入战斗音乐态**：`BattleScreen.Update → UpdateCombatMusic` 每帧读 `BattleCombatHeat.InBattleMusic`；首次达标 `TryPlayBattleTrack(fadeOut)` 从 `battleAudios` 随机取曲，`SwitchMusicWithFade(clip, Battle, fadeInTime)` 淡出环境曲+淡入战斗曲。**战斗曲互切平滑过渡**（`FadeToNextBattleTrackNearEnd`）：每帧查 `GetMusicRemainingSeconds()`，当前曲剩余 ≤ `PeriodSwitchFadeOutSeconds` 且未在淡变中（`IsMusicFading`）时提前 `TryPlayBattleTrack(fadeOut)` → `SwitchMusicWithFade` 淡出当前曲并淡入池中下一首（`AudioClipRandom` 保证不连续重复；曲池 ≤1 首不触发）；曲终 `onComplete` 兜底带淡入续播（正常已被提前淡切取代）。不随时段切换；链静默时 `_onPhaseChangedForMusic` 自愈。
4. **退出战斗音乐态**（脱战宽限超时）：`ResumeExploreMusic` 用 `SwitchMusicWithFade(环境曲, Relaxed, …, ignorePriority: true)`——Battle(1)→Relaxed(0) 是降级切换，**必须 ignorePriority:true**（默认优先级守卫会丢弃低优先级曲）；仍走同一淡出→起播流程；无环境曲时仅 `StopMusic(fadeOut)`。
5. **退出停链**：DoClose/OnDestroy 走 `StopBattleMusic`（`StopMusic()` **硬切不淡出**——战斗退出无加载页遮盖，且 FadeOutMusicCoroutine 不可重入：淡出中途起播会被残留淡出协程结束时 Stop+清 clip 误杀）；`_battleMusicActive` 防 onComplete 闭包退出后续播。回大厅后 PositionManager 订阅 OnSceneActivatedEvent——MainHall 激活且**真静默**（`!IsMusicPlaying() && GetCurrentMusicClip()==null`）才复活位置曲链，间隔冷却中 clip 仍挂 source 不算静默不重启。

**素材配置**：地图战斗曲放 `Assets/Resources/Audios/Battle/{theme}_battle_{N}.ogg`（theme=AudioTheme snake_case；星落湖=`mondstadt_wilds_battle_{0..2}.ogg`：光辉的涨落 / 解决之道 / 战斗的秘仪），经 `BattleMapConfig.battleAudios` 资产引用（无路径加载）；未配或池空=该地图无战斗音乐、保持环境曲。加新地图/主题=放文件 + 填对应 BattleMapConfig 的战斗曲池。

## 加载页进度旋律（LoadingOverlayDriver，不在 AudioManager 配置）

开局转场加载页（联机开局 SceneFadeOverlay.Cover 链路）：进度旋律随填充扫描触发播放。**填充三段制**（2026-09-13 拍板"丝滑优先"）：正常段 0→卡点承载旋律（`填充时长`=正常段时长≈音乐段时长，选段 ≤3s）→加载未完**卡点停住**（`卡点进度`=85%，等 `SceneFadeOverlay.Reveal`=真实加载完成）→`扫尾时长`扫至 100%→揭幕（Reveal 门=三段走完）。配置在 **LoadingOverlay.prefab 的 LoadingOverlayDriver**：`进度旋律表`（按 FactionType；每条目=clip+触发进度+音量倍率）+`旋律音量`+上述三参数。**两条实现路线**：①**原曲直截（首选，蒙德现用）**——官方音源截段（保真天花板：配器/音色/混音全原味）：音源库=本地 GI 解包转换版 `.codely-cli/webrefs/genshin-unpack/gichess/audio/bgmwav`（bgmogg 同名 ogg；16 曲为旧 gichess mod 精选，非全量——璃月/稻妻等不在内时需另找官方音频），处理=截 0~N s+头 12ms 淡入（若截头）+尾 0.5s 淡出（"加工尾部"），单条目（触发进度 0）整段播放，`填充时长`≈截段时长与音乐同收；**保真规则（2026-09-13 用户实证）：音频类"像不像原曲"优先直截原曲，重建方案（采样分层 21 条目）被否决"许多地方不像原曲"**。②音符采样重建（机制保留于驱动，试验素材已清删可由脚本链重制）——字母谱解乐句含伴奏（pianoletternotes.blogspot.com，解码脚本 `.codely-cli/tmp/decode_notes.js`，RH 顶声部=主旋律、LH=伴奏）→按原曲配器选各声部乐器采样（Philharmonia CC-BY，镜像 github.com/skratchdot/philharmonia-samples；文件名随乐器变体：长笛/单簧管 `{inst}_{音高}_05_{力度}_normal.mp3`（长笛有 mezzo-forte、单簧管只有 forte）、吉他 `{inst}_{音高}_very-long_{力度}_normal.mp3`（mandolin 无 F3 以下低音）；处理链=去头部静音+峰值归一 -6dBFS（余音重叠留余量）+尾淡出）→表加条目（同格点分层+倍率，驱动同帧全奏）；**乐器编制跟随原曲配器**（用户拍板"不一定只用单个乐器"），多乐器分层=同格点多条目。纯合成音色过不了"像不像该势力"关（钢片琴合成实证被否）。

## 排查

| 症状 | 根因 |
|------|------|
| 退出 Play/应用时弹 MissingReferenceException（AudioManager 已销毁，游玩中声音正常） | 拆除顺序不可依赖：DontDestroyOnLoad 的 AudioManager 先亡、Screen OnDestroy 后跑，`AudioManager.Instance` 持"假 null"包装进方法体、原生调用才炸——PopMusicSafe 已内置 `Instance == null` 守卫（2026-09-06，docs/14 §29）；新代码在 OnDestroy 里访问全局单例一律先 `== null` 判（`?.` 防不住假 null） |
| 回到上一界面 BGM 音量低 | 绕过 ScreenBase 直接 PushMusicVolume，Pop 路径丢失 |
| BGM 变成别人的曲子不恢复 | Push/Pop 不配对（多 push 少 pop） |
| 想放的曲子没播 | MusicType 优先级低于当前曲（日志有"音乐被丢弃"） |
| 新配音乐链零日志但无声（战斗图进图无声实证） | **残留 FadeOutMusicCoroutine 到期收尾误杀新曲**（2026-09-14，docs/14 §53）：淡出只被 fadeIn>0 路径取消，fadeIn=0 的起播曾被反杀（开局淡出与 PreWarm 转场 <0.5s 竞态）；已修——StartMusicPlayback 起播先杀残留淡出+音量归位。排障指纹（活体反射读）=curType 已是新曲类型 + clip=null + 音量 1 |
| 冷却期进出弹层后 BGM 永久静音 | 已修复（MusicPhase 快照）；若复现查 Pop 时有无"恢复音乐冷却"日志 |
| 某区域 BGM 整体偏小 | 音源血统：游戏内提取 vs 平台 OST 差 2~6 LUFS，loudnorm 对齐（docs/14 §11） |
| 语音没声 | PlayVoice 需带 unitName；检查 Volume 通道设置 |

## 战斗语音（2026-11-10 决策一百零二）

**素材与配置已就位**：`Assets/Resources/Audios/Voices/<UnitName>/`（223+ 个 48kHz wav，命名 `go_war_* / choose_* / hit_light_* / hit_heavy_* / die_* / <skill_snake>_*`，**0 起始**编号）；配置写入 `UnitConfig.UnitVoiceData`，工具=UnitConfigEditor 的「自动加载所有角色语音 / 仅加载缺失的语音」。**新角色加语音=放目录 + 跑「仅加载缺失」**（已完整的单位会被跳过，不会覆盖人工接线）。

**播放单源=`BattleVoiceDirector`**（`Battle/View/BattleVoiceDirector.cs`，纯客户端，不进命令流/回放）：

- 接线点：`Summon`→Deploy、`SkillCast`（按 `skillType`：Normal→Skill / Burst→Burst）、`Damage`→HitLight/HitHeavy（`重伤伤害阈值` 默认 25）、`Death`→Death；移动/延奏/变奏**故意不接**。
- 三层限流：双通道（主=爆发/战技/倒下/部署，子=受击）→ 通道最小间隔（主 1.1s / 子 0.55s）→ 0.12s 同窗合并（只留分数最高）。另有优先级（爆发 100→轻击 28）、抢占（旧语音播过 40% 才允许更高优先级打断）、每单位同类冷却（战技 2s/爆发 3s/受击 4s/部署 3s）、主体权重（本机 1.0/队友 0.5/敌方 0.15，**敌方默认只播爆发与倒下**）、距离衰减（6 格满→20 格 0.15）、音高微扰 ±4%。
- 出场走 `AudioManager.PlayVoiceOneShot(clip, volume, pitch)`（Voice 混音通道、不登记 unitVoiceMap）；`PlayVoice` 按 UnitName 去重的旧语义保留给非战斗场景。**语音不触碰音乐**（2026-11-10 用户拍板「语音不要影响音乐」，ducking 方案已整体撤除，勿再引入压 BGM 的实现）。
- 参数全在 `BattlePlayer` Inspector「战斗语音」段；调「太吵」先动 `主语音最小间隔` 与 `敌方只播关键语音`。

**语义配对铁律**：本项目技能与原神并非一一对应，**语音内容按技能语义人工配对**，不要按 `battle_skill1/3` 编号机械映射（反例：诺艾尔「大扫除」在本项目是战技、却取官方爆发台词）。原神 `battle_skill1`=元素战技、`battle_skill3`=元素爆发（用元数据台词文本交叉验证过）。

**坑**：Jean 目录文件名无角色前缀（`gale_blade_*` 等），自动填充按 `SkillName.ToSnakeCase()` 匹配不到，需手工接线；新增语音目录前先 `git ls-files Assets/Resources/Audios/Voices` 确认既有资产（**2026-11-10 曾误删既有资产**）。

**勿当 bug 修**：敌方受击几乎不出声（降噪策略）；同屏两个爆发只听到一个（主通道互斥）；移动技能不播；部署语音多数角色为空（官方无「出战」台词，池空静默）。
