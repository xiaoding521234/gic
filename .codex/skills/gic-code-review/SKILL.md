---
name: gic-code-review
description: GIC 代码审查规范（米哈游级标准：架构+UI prefab 化+复用统一+本地化+质量+文件位置）。触发条件：一切"审查/检查代码质量"类需求——审查代码、review 一下、帮我看看这个改动、检查这段代码、这么写对不对、有没有问题、提交前检查、大厂标准、米哈游级质量、代码质量高不高、写得好不好、可维护性、可扩展性；架构类——架构审查、分层对不对、依赖方向对不对、职责单一、耦合度、这个类放哪里、文件位置；UI 类——UI 是不是该用 prefab、程序生成 UI 对不对、能不能复用、有没有重复造轮子、各写一套、不统一；本地化类——文本本地化了没有、漏翻译；阶段完成类——完成一个大功能/一批改动后自查（主动建议）、用户说"做完了"交付前把关；症状式——怀疑代码有坑、想确认没踩雷；性能类——有没有性能问题、卡不卡、每帧开销、GC 分配；臃肿类——代码臃肿、文件太大、要不要拆、增长太快；数据驱动类——数值写死在代码、配置化、资产化、常量该不该进配置。凡话题涉及"审查/检查代码或架构质量"即激活，不确定时也激活。
---

# GIC 代码审查规范（米哈游级标准）

目标：每次审查输出**可执行的缺陷清单**，而非泛泛好评。**规范本体在 docs/20（权威）、目录与依赖图在 docs/17 §2、UI 架构定案在 docs/23、历史雷区在 docs/14（§1~§70）——每次审查前必读相关小节，本文是执行流程与 checklist，不复制规则细节。**

## 米哈游级 = 五条可操作标准（审查的价值锚）

1. **结构真源唯一**：UI 结构=prefab、数据=配置资产、阈值=Metrics 常量收口——每个事实只有一处真源，代码只做接线，不做布局不做数据
2. **同族机制唯一出口**：配色=BattlePalette、世界视觉=BattleViewFactory、补间=BattleViewTween、阈值=GestureMetrics/BattleMetrics、资源=AssetCache——旁路手搓即违规
3. **加内容=加数据，不改机制**：加技能按钮=表驱动加一行；加界面=ScreenId 注册表一行+prefab；加角色=文档驱动同步；加技能类=SkillFactory 注册（占位对齐）——若加一个内容要动机制代码，设计不合格
4. **一切可追溯**：报告意见有出处（docs 小节号）、踩坑有登记（docs/14）、拍板有落档（docs/18）、规则有权威（docs/20）——无出处的意见只能标"通用经验"
5. **零惊喜交付**：编译 0 错、目检清单齐、提交完整性（.meta/prefab 成对）、docs 同步——见「交付完整性审查」节

## 流程（四步，顺序固定）

1. **定范围**：用户给 diff（`git diff HEAD` / 指定提交 `git log --oneline -5` 挑范围）/ 指定文件 / 全量某模块
2. **读规范**：docs/20 全文（短）+ docs/17 §2 目录表；改动涉及 UI 再读 docs/23；涉及系统再读对应 skill（改存档→gic-save-system、改战斗 HUD→gic-battle-hud、改文案→gic-localization）
3. **逐维过 checklist**：A→L 十二维；**A（架构）优先级最高**，架构错了其余白搭；J/K/L（数据驱动完备性/扩展性摩擦/臃肿度仪表盘，2026-10-20 新增）在**全量或大模块审查时必过**，小范围 diff 可跳过
4. **出报告**：按文末格式；**只报告不代改**（用户明确说"修"才动代码）

## 维度 A：架构与依赖（🔴 优先级最高）

- [ ] **依赖方向**：UI→Framework/Data、Battle→Framework/Data、Pet→Framework/Data/UI（单向）、Editor→全部。**任何反向依赖=🔴 Critical**（GameScene 组合根装配豁免，docs/17 §2）
- [ ] **战斗逻辑不走 EventBus**：Host 权威串行、行动即时结算，EventBusHub/LocalEventBus 仅 UI/网络层。违反=🔴
- [ ] **战斗 Host 纯度（2026-10-20）**：Flow/ 模拟域零视觉 API（rg "VideoPlayer|Animator|ParticleSystem|RenderTexture|SpriteRenderer|MeshRenderer|Material" Flow/ 应零命中）——Host 只产命令+时刻元数据（launchMs/LayerBeatSeconds），动画/渲染/插值全在 View 客户端；出现视觉 API=🔴 分层违规
- [ ] **表现/业务分层**：祈愿为标杆——业务预计算（PlanShot 返回结果对象）与纯表现（PlayStepsCoroutine 零业务调用）分离。表现层直接调数据 Manager（读改状态）=🟡 架构债
- [ ] **DI 使用**：Manager 直达（`new` 单例/静态直达）禁止，走 [Component]/[Autowired]；跨场景访问先查 gic-di-injection skill
- [ ] **职责单一**：一个类一件事。Manager 混表现逻辑、Controller 写数据规则=🟡；新职责建新类而非往大类加 if；大文件用 partial 分职责（docs/23 D13：不做 Presenter 级拆分）
- [ ] **生命周期归位**（两大历史雷）：①Awake 缓存引用在 inactive 物体不执行→克隆必假死，引用改惰性属性；②Start/Awake 提前 return 吞掉其后全部初始化——可选功能 try-catch 或排在 return 前
- [ ] **事件订阅纪律**：owner 登记退订；网络 Handler 常驻订阅不退订；OnEnable 订阅必须 OnDisable 配对
- [ ] **场景跳转仅三条路径**（LoadSceneWithConfig / PreloadScene+Activate / GoBack），界面走 UIManager.Open、弹窗走 PopupManager——第 4 条路径=🔴
- [ ] **池化生命周期推论**（docs/23 §3.5）：面板不销毁→Start 只跑一次——每开一次的动作（音乐 push/入场动画/值刷新）落 OnShow，一次性 wiring 落 OnInit
- [ ] **静态可变状态自清判据=InstanceId**（docs/18 2026-10-15 四定案②泛化）：新增 static 状态/缓存表（尤其 AI 注册表）禁用「回合回数 turn<=1」自清——中途入局/回放/秒弃调试局必脏（2026-10-25 复审实锤 FamiliarBrain._coreLocks、CompanionBrain._lastMoveAnchors/_vanguardTrack/_bidPhase 族）；审查时 rg static 于 Flow/ 逐类核自清判据与自清点存在性

## 维度 B：UI 结构真源——prefab 化（🔴 2026-09-22 拍板全项目统一）

- [ ] **新 UI 一律 prefab 为结构真源**：界面/弹窗/HUD 控件建 prefab（参照 Resources/Prefabs/UIPanels/、Resources/Prefabs/Battle/BattleHud.prefab），代码只做**寻址接线+数据绑定**（BattleHud 契约=画布下 Slots/{key} 槽内首子级=控件）——结构变化改 prefab 零改代码，这才是可维护
- [ ] **新写程序生成 UGUI=🔴**。程序化构建仅两类合法：①存量迁移工具（反射调旧 Build 烘焙→校验→Build 退役为接线，参照 BattleHudPrefabMigration）②战斗世界层视觉（quad+世界 TMP，走 BattleViewFactory——非 UGUI 界面范畴）
- [ ] **UI 视觉属性（字体/颜色/布局）在编辑器改 prefab**，不运行时代码设置。运行时设置仅限三类：Palette 活色统一着色/受击反馈、布局编辑系统（功能本身）、烘焙兜底
- [ ] **迁移/烘焙容器节点必须显式设拉伸锚点**：anchor(0,0)-(1,1)+sizeDelta(0,0)——默认 RectTransform 100×100 会把全件子级挤到屏中心（Slots 容器事故）；子件锚点原点约定与坐标对称性一致（中心对称 ±x 坐标必配中心锚）
- [ ] **全屏排版=比例锚点**：子节点 y 比例锚点（anchorMin.y=anchorMax.y=从底百分比+anchoredPosition=0），不用固定 px——Canvas 宽恒 2560、高随视口，固定 px 漂 2~3%
- [ ] **复用现成 prefab 勿 stretch 变形**（Card.prefab 原生 160×240）；跨场景复用拉伸锚 prefab 须显式落尺寸（点锚化=零宽零高开而不渲染）
- [ ] **编辑器脚本往 prefab 新增 MonoBehaviour 组件后必核 m_Script 非 {fileID:0}**（missing script 静默连刷，docs/14 §49）
- [ ] 程序化遗留（迁移期内）：TMP 与 Combiner 同物体、TMP_InputField 赋值顺序 textComponent→placeholder→fontAsset→pointSize、一 GameObject 一 Graphic
- [ ] UI 底图素材走 9 切片流水线（gic-ui-9slice），素材审计 border/圆角后接入

## 维度 C：复用与全项目统一（🔴 反"各自写一套"）

- [ ] **动手前先查已有收口**（逐项核）：配色=BattlePalette.asset（色值字面量=🔴）、世界 quad+Unlit+世界 TMP=BattleViewFactory（材质调用方持有+OnDestroy 释放）、补间=BattleViewTween（末帧保证 t=1，手搓 while=🟡）、阈值=GestureMetrics/BattleMetrics（散写=🟡）、资源加载=AssetCache（gic-assetcache）、滚动视图=背包/手牌四层模板（外框防沉屏→ScrollRect→RectMask2D→Content）
- [ ] **视效/动画配方跨屏统一**：新界面先对照既有屏配方逐参核对（双层毛玻璃=tint 变暗瞬时+纯模糊实心扫入），复用优先；结构不同才做变体且须观感恒等——**已目检验收的观感=事实标准**，自创"等价"变体即割裂（gic-new-screen skill 双层配方段）
- [ ] **扩展走既有扩展点，勿造第二套**：技能按钮=SkillButtonDef+RegisterSkillButton 加一行；界面=ScreenId 注册表一行；新交互面=IGestureSurface 挂识别器；输入类 UI=InputPopupDialog suggester 模式（IDE 式补全）；技能类=SkillFactory 注册且未实现用 UnimplementedSkill 占位保 skillIndex 对齐（null 跳过=后续索引整体前移）
- [ ] **两处以上重复的领域逻辑=下沉共享原语**（BattleHeuristics 模式：IsMinor/IsMajor 分拣、最近敌、八向扫描统一收口）；字面量重复 ≥2 处=提常量/配置
- [ ] **横切过滤单出口**：快照消费域的跨域/跨维度过滤（isSoul/dimension 族）优先在数据出口分桶单源（主世界视图一次算好），散点过滤必须登记「新增消费方补过滤」审计义务（2026-10-25 复审实锤：~30 过滤点散布 20 方法+通用发射/注销路径无维度守卫——新维度〔霜月〕落地前收口）
- [ ] **"各自写一套"的指纹**（发现即 🟡 起报）：复制粘贴相似块、平行 if/else 可表驱动、同名词出现第二套实现、新屏自创动画配方、手搓第 N 个 quad/TextMesh/while 补间、绕开 TextCombiner 的第二套文本刷新
- [ ] **素材先查项目内已有**：任何图标/徽标/背景需求先扫 ElementFactionConfig 引用与 Resources/UI 目录（Faction/=八势力徽标、Element/Deep|Stroke/=七元素、Other/logo.png=主视觉），再考虑外部；图标一律官方提取（gic-gi-extract），AI 生成仅限自创内容且需用户点头
- [ ] **数据驱动优先于代码分支**：移动按钮随 skills[Move] 数据走（normalMoveType 决定图标/名称）、颜色存 ElementFactionConfig.asset 而非 .cs 常量——同类新需求照此模式

## 维度 D：本地化全覆盖（漏一语言=玩家裸键）

- [ ] **界面文本一律 TextCombiner**；`tmp.text = GetLocalizedString()` 直赋=🔴（语言切换不刷新）。例外仅：InputField placeholder、LLM 动态回复、纯数值组合文本（伤害数字）
- [ ] **新增 UIText 键必须五语言全配**（zh/zh-TW/en/ja/ru）——只配中文=🟢 未完成即不得交付；zh-TW 表 LocaleIdentifier.Code="zh-TW"（非 zh-Hant，第一遍漏写教训）
- [ ] 新键 Id=域内最大序号+1，分段编号见 docs/20 §2（1000 通用/…/10000 祈愿/12000 战斗 Battle_ 段）
- [ ] **本地化 .asset 禁手编 YAML**（Id 撞号整表炸五语言全空壳）——走 gic-localization skill API 路径；桥脚本声明条目用全名 SharedTableData.SharedTableEntry、字符串内勿用反斜杠转义引号
- [ ] 出现新文本类型（反应名前缀/新回执/新提示）=同步加键五语言，勿把中文硬编码进代码；技能描述走模板 {ParamKey}+\<link\>（gic-localization）
- [ ] 指令/调试面板文案=开发者风格短句事实化（「原石 +100（持有 16100）」），不写玩家向教学腔与拟人语气
- [ ] CSV 同步物（webrefs/…/csv/）是过时快照，12000 段欠账——完整性核验以 .asset 为准勿以 CSV

## 维度 E：Unity 序列化铁律

- [ ] 改 Inspector 暴露字段代码默认值，必须同步场景/prefab 序列化值（SerializedObject.FindProperty 写入），否则构建后行为不变——**场景值恒优先于代码默认值**
- [ ] 字段改名挂 `[FormerlySerializedAs]` + 五步验证链（编译→FindProperty 断言→保存→重开二次断言→YAML 确认旧键消失，按 \uXXXX 大写转义搜）
- [ ] 场景值≠代码默认值的字段，迁移/重存场景时必被顶替——批量改字段后 diff 值不只看键名
- [ ] prefab 中文序列化字段名/键=大写 \uXXXX 转义存储，文本反查用大写形式 rg -F --no-ignore

## 维度 F：数据与存档

- [ ] 库存走 AddOwnedUnit/AddOwnedItem、货币走 GetItemCount/TryConsumeItem——绕过入口直改集合=🔴（缓存失同步）
- [ ] 新增存档字段：public+引用类型带初始化器+InitDefault 补重置（gic-save-system skill）
- [ ] **存档 schema 语义变化=只升版本号+旧档删重建（零迁移政策）**；**版本号改动权在用户**——AI 勿代改 CURRENT_SAVE_VERSION，列变更清单提请拍板
- [ ] 桌宠进程不读写主存档（pet.json 独立，双进程铁律）
- [ ] LLM 密钥 AES 加密，明文不落盘、不进日志/异常栈（发现裸奔=🔴）

## 维度 G：通用代码质量

- **性能**：热路径（Update/协程每帧）零字符串拼接/LINQ/闭包/Boxing；FindObjectsOfType 禁入 Update（缓存或惰性单例）；重建前先签名比对缓存（手牌列表签名缓存模式——内容未变跳过重建免 GC）；O(n²) 标注数据规模
- **正确性**：null 守卫覆盖外部依赖（反射取 Unity 对象判空必须 as 具体类型——fake null 陷阱 docs/14 §31）；边界（空集合/0/满额/首个/末个）；异常不吞——catch 至少 GICLog.Warn 带上下文
- **时序竞态**：同一交互目标被两个系统响应必须一方显式让位（勿依赖帧内执行顺序，docs/14 §64b）；跨系统事件发布考虑延一帧（§33）；协程宿主纪律——嵌套 StartCoroutine 不转移宿主，清栈 SetActive(false) 腰斩全链（§47），长命协程挂不死宿主
- **命名**：标识符英文+[InspectorName("中文")]+[Header]（新字段中文直名违规=🟡）；`_` 前缀私有字段；注释只写 why；魔法数字提常量
- **编辑器脚本幂等**：桥脚本可能被重放——加键前查重、追加前 Contains 判跳，输出逐条报 exists/rewritten
- **可扩展性前瞻**：新类型接入收口机制时带安全网（BattleEffectCommandAudit 模式——效应→命令对账、未知类型默认报警），扩展者漏接有告警兜底而非静默错；**安全网自身随内容族扩展=新效果原子落地必改清单**（2026-10-25 复审实锤：Summon/ItemGain/CardGain/StatBoost 键漏登记+建筑元能召唤排在 audit 之后执行=对账失明——落地新效应/新命令族时，对账表与执行序位〔audit 前后〕必须一并核）

## 维度 H：文件位置与归属

- [ ] 按 docs/20 §1.7 决策表核：先判编辑器/运行时，再判归属层（Data 纯数据 / Framework 服务 / UI / Battle / Tool 通用组件 / Pet）
- [ ] MonoBehaviour/ScriptableObject 文件名=类名；一文件一类（partial 拆分除外）；namespace 固定模块根不逐级嵌套
- [ ] 新增顶层目录/模块未经拍板=🟡 结构违规

## 维度 I：docs/14 雷区对照（改动触碰即按号索引）

| 触碰区域 | docs/14 对照 |
|---|---|
| 场景切换/闪屏/面板池化/生命周期 | §1 §33 §37 §38 §38b §39 §43 §44 §45 §47 §50 §53 |
| 程序化 UI/锚点/九切片/排版 | §14 §22 §26 §27 §42 §46 §70 |
| UGUI 点击失效/交互竞态 | §54 §64 §64b §65 §70 |
| TMP/字体/图集/DI | §6 §30 §31 |
| 本地化表/CSV/Id/Remap | §5 §18 §28 |
| 音频 Push/Pop/响度/轮换 | §10 §11 §29 §53 |
| 序列化/存档/资产外编/prefab 迁移 | §23 §23a §25 §32 §40 §49 |
| 网络流式/异步回调 | §15 §19 |
| 构建/真机差异/平台 | §3 §12 §20 §21 §36 §51 §52 |
| 桥脚本/编辑器工具/UITK | §7 §9 §35 §48 |
| 战斗世界视觉/方向换算 | §62 §63 §69 |
| 手势识别 | §41 §65 |
| 桌宠/Win32/双进程 | §16 §16a §17 |

## 维度 J：数据驱动完备性（🔴 2026-10-20 新增——buff 常量漏检教训泛化）

> 背景：Buff 行为族 14 个常量在代码里躺过多轮结构审查，2026-10-07 用户亲自指出才资产化（决策五十四「遵循大厂的做法」，业界对照=EGamePlay 每 Buff 一 SO）。元教训：**结构/正确性维度过关 ≠ 数据驱动过关**——此后审查必须主动扫，不等用户点名。规范真源=docs/20 §5.1（Buff 数值单源）+§1.6（判定规则配置字段单源）。

- [ ] **行为代码数值常量全扫**：`rg "const (int|float|double)|static readonly"` 于行为类（BaseBuff 子类/三脑/Resolver/Compiler/执行器/表现控制器），逐个过三问：①策划要不要调它（平衡/手感/观感）？②有对应资产归宿吗（BuffConfig/SkillData 参数/UnitConfig+行为档案/PersonaPack/时轮/ElementFactionConfig）？③要调且无归宿→🟡 数据驱动缺口+建议归宿。**豁免区**：BattleMetrics=判定常量拍板单源（引擎几何/节拍）；序列化字段默认值（Inspector 已可调）；货币身份三处硬编码（永久拍板）
- [ ] **资产族逐族对账**：Buff=BuffConfig；技能数值=SkillData 参数+效果原子 value/baseType；单位=UnitConfig+行为档案；AI 人格=PersonaPack；配色=BattlePalette/ElementFactionConfig；时序规格=时轮资产——每族问「还有漏网的兄弟吗」。**已知欠账（2026-10-20 全量审查实锤）**：AI 评分模型 ~52 个 const（CompanionBrain 35+PlayerQuotaBrain 5+AIStrategist 10+OpponentProfiler 2——血线门 60/升命 50/托底 60/威胁惩罚/态势阈值族）、反应系数（ElementReactionResolver 融化/蒸发 0.5f）仍全在代码
- [ ] **按具名内容分叉的硬编码**：switch/if 按 buffKey/技能名/角色名字面量分叉行为（DedicatedBuffIcon 前科、IcicleBuff "Buff_DefenseDown" 字面量、BattleHud unitName==ToString() 三处）=🟡 应走资产字段/类型判据；按家族/类型分叉合法
- [ ] **基类虚方法的 override 覆盖率**（2026-10-20 死水修复反例）：行为判定若为「基类虚方法+子类覆写」形态，rg 全部子类核 override 覆盖率——**仅一族覆写、其余族静默走基类默认**（本例 BaseBuff.IsAtStackCap 默认 false、仅 IcicleBuff 覆写→StatBuff 加攻/加速/减防满层判定全失效→AI 自我延奏死水 25 回合，docs/14 §161②）。审到「多子类共享行为语义」时必查
- [ ] **验收线（大厂锚）**：策划改数=改资产+零编译；代码里改数字才能调平衡=没做完

## 维度 K：扩展性摩擦测试（Adding-X，2026-10-20 新增）

> 米哈游级标准 #3（加内容=加数据）的操作化：不只看「现有代码好不好」，还量「加下一个内容要付多少代码代价」。

- [ ] **Adding-X 摩擦表**（按审查范围选跑）：新效果原子/新 Buff 行为族/新具名 stat buff/新技能/新角色/新命令/新界面——各自数 touch points（文件+改动点）；**代码改动 >3 处=🟡 摩擦偏高**+给收敛建议（注册表/表驱动/资产化/对账兜底）。基线参考（2026-10-20 实测）：新具名 stat buff=1 资产 0 代码（达标范式）；新效果原子=8 文件 10+ 处（枚举+EffectCompiler/ConstellationApplier 双编译器+审计×2+客户端 switch+AI 两脑）；新 Buff 行为族=5-6 文件（工厂 case+光环白名单两处）；新技能/新角色=1 行枚举+资产（身份仍是编译期枚举 SkillName 60/UnitName 41）
- [ ] **switch 级联登记**：枚举 dispatch（SkillEffectKind/BuffType/ActionType/CommandType）全库数 switch 站点（实测：CommandType 3 消费方 19/14/2 case、SkillEffectKind 双编译器、BuffType=工厂+图标回退+光环白名单三处）——新 case 需同步 ≥3 处的，「新内容接线清单」必须存在且对账表（BattleEffectCommandAudit 模式）兜底未知类型防静默漏接
- [ ] **协议新字段兼容义务**：BattleCommand/Snapshot/UnitState 加字段=旧回放缺省回落（crit/buffKey/dyedLayers 先例）——漏兼容=🔴
- [ ] **达标范式点名**（加内容抄作业对象）：新具名 stat buff=1 资产（决策五十七）；新技能=effects+时轮配置（新判定形制才扩编译分支）；新 AI 人格=PersonaPack 资产；新界面=ScreenId+prefab

## 维度 L：臃肿度与增长仪表盘（2026-10-20 新增——全量/大模块审查必跑）

- [ ] **体积三表**：①目录行数排行（Get-ChildItem 逐文件行数 Sort Desc，>1500 行点名）；②60+ 行大方法扫描（正则近似即可 Top20——多类同文件会虚高，人工复核）；③增长速率 `git diff --shortstat <上次审查锚点>..HEAD -- <域路径>`（锚点=上轮全量审查日期最后一笔提交）——**三周一倍=🟡 黄旗**，最快增长文件=下轮重构候选排序依据
- [ ] **多类同文件=🟡**：一文件多顶级类（实测 BattleEffect.cs 18 类/ActionExecutors.cs 6 类/BuffFactory 埋在 BurnBuff.cs——前科：replace 锚点吃掉 ProjectileEffect 类体）；新行为类一律一文件一类（SO 子类=Unity 硬规则）；大文件正解=partial 按职责分件（BattleHud 七分件范式）
- [ ] **大方法既定边界**：ApplyEffects/EmitSliceCommands/PlaySegmentCoroutine 三大分发方法=docs/23 D13 拍板维持——报体积时标「既定」勿再提拆分；新晋 >150 行方法才起报
- [ ] **重复实现下沉**：同族逻辑 ≥2 处=下沉共享原语（BattleHeuristics 模式）——维度 C 的量化执行；「靠注释维持的同源口径」（击杀归属双实现类）优先起报

## 审查纪律与边界

- **先排故意设计**：疑似问题先核是否为已拍板方案——勿当 bug 修清单（gic-battle-hud skill）、Assets 清理定案（Material/Materials 等勿再清）、兹白测试皮肤勿当 bug；**已否决方案不得再当"改进建议"提**：PopupManager 折叠、Presenter 级拆分、asmdef、MVVM/数据绑定（docs/23 §6/§7）
- **预留物一律不提删（2026-10-02 用户拍板「预留的东西都不应该清除」）**：审查发现的"零消费 API/组件/字段/枚举态"先判性质再处置——①有规则文档引用（如力系统=docs/05 §5.3 推力模型）→"未落地的预留"勿称死遗留；②无引用但属设计留位（Identity 修改器死族/Element setter/BoardType/UnitStatus 预留态等）→"预留"保留+挂账登记触发条件（对应玩法立项再裁）；③仅确认废弃残留才可提删且须用户拍板。**审查报告勿把预留物列进"建议删除"清单**——本条为通则，勿因单个件重新拍板。
- 依据列必须给 docs/20/§14/§23 具体小节——无出处的意见标注"通用经验"，与项目铁律区分
- 报告分级：🔴 Critical（必须改）/🟡 Suggestion（建议）/🟢 未完成（如本地化只配了部分语言）
- 用户只要结论时输出概览+结论+🔴 清单三段
- **报告三分类纪律（2026-10-20）**：每条发现标注类别——「新发现」/「docs/11 已挂账」（引条目+只补新证据不重述）/「已拍板维持」（引决策号）——防跨轮审查重报旧问题浪费拍板带宽
- **审查产出沉淀义务（2026-10-20）**：全量审查收官后把新规律回写本 skill 对应维度——审查流程自身也要进化（buff 教训的元教训：下次不能再等用户点名）

## 交付完整性审查（阶段收官/提交前自查时启用）

- [ ] 编译 0 错（refresh 后 console 无 error CS）=硬门槛，AI 自行完成（编辑器没开按恢复流程拉起）
- [ ] 运行时测试交用户——UI 结构改动附**目检清单**（开有动画无闪烁/关彻底消失/反复开关正常/层级遮挡正确/关键控件在位）；方向/移动/瞄准类必含**四个斜向用例**
- [ ] 提交完整性：新 Assets 目录三件套（目录内文件+各自 .meta+父级\<目录\>.meta）；prefab 与配套 .cs/.meta 成对 add；`git status --porcelain` 扫残留未跟踪 .meta
- [ ] docs 同步四问：结构/现状变化→docs/17 对应小节？新陷阱→docs/14？新拍板→docs/18？新通用规则→docs/20？
- [ ] 存档 schema 变更→升版本号提案交用户拍板（勿代改）

## 输出格式

```markdown
## 代码审查：[范围/文件]

### 概览
[1-2 句：改动性质 + 总体质量判断]

### 体积与增长仪表盘（全量审查时输出，维度 L 产物）
[行数 Top10 / 增长速率（git --shortstat 对上次审查锚点）/ 60+ 行方法数]

### 🔴 Critical（必须改）
| # | 文件:行 | 问题 | 维度 | 依据(docs/20 §x) | 建议改法 |
|---|---|---|---|---|---|

### 🟡 Suggestion（建议）
[同上表]

### 🟢 未完成
[缺语言/缺 meta/缺 docs 同步等收尾项]

### 架构意见
[分层/职责/依赖方向/复用度的整体评价；好设计点名表扬（哪处可作范式）]

### 做得好的
[2-3 条具体表扬，不空话]

### 结论
[✅ 通过 / ⚠️ 改完 Critical 后通过 / ❌ 需返工 + 一句理由]
```

## 红线速查（发现即 🔴，不用犹豫）

反向依赖 / 战斗逻辑走 EventBus / **新写程序生成 UGUI 界面（不走 prefab 真源）** / **同族机制旁路收口（Palette 外色值字面量、手搓 while 补间、TextMesh）** / tmp.text 直赋本地化 / **新增本地化键语言不全** / 手编本地化 YAML / 绕过数据入口改集合 / 库存直改 ownedUnits / 桌宠进程碰主存档 / 密钥明文 / AI 代改存档版本号 / UI 属性运行时代码设置（三类例外之外）/ 战斗 Flow 域引用视觉 API
