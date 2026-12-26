---
name: gic-new-unit
description: 根据 docs/units/ 下的角色文档创建或修改 GIC 角色。触发条件：一切角色/卡牌/技能/命座的新增与修改——用户编辑了 docs/units/{势力}/{角色名}.md 并要求应用变更、新增角色、修改角色属性/技能/命座/数值平衡、同步角色配置到 UnitConfig.asset 和本地化表。触发词：新增角色、修改角色、加个角色、新角色、新卡牌、加卡、新棋子、应用角色文档、同步角色配置、新增技能、添加角色、改技能、改数值、数值平衡、角色文档、docs/units、凯亚、芭芭拉、丽莎、迪卢克。不确定时也激活。
---

# 从角色文档创建/修改角色

## 数据源

`docs/units/{势力}/{角色名}.md` 是角色配置的唯一数据源（按势力分目录，如 `docs/units/蒙德/凯亚.md`、`docs/units/璃月/行秋.md`；势力目录名与 docs/07-势力机制/ 命名一致），每角色一个独立文件。字段说明与模板见 `docs/units/_模板与字段说明.md`。用户在角色文档中编辑数据，AI 根据文件内容同步更新以下目标：

## 同步目标

| 目标文件 | 修改内容 |
|---------|---------|
| `Assets/_Scripts/Data/Battle/Unit/UnitName.cs` | 新增 UnitName 枚举值（如有新角色） |
| `Assets/_Scripts/Data/Battle/Skill/SkillName.cs` | 新增/修改 SkillName 枚举值 |
| `Assets/_Scripts/Data/Battle/Skill/SkillParamKey.cs` | 新增 SkillParamKey 枚举值（如有新参数类型） |
| `Assets/Resources/Configs/Skills/{SkillName}.asset` | **技能本体（2026-09-23 独立化）：每技能一个 SkillConfig SO（data=SkillData：skillID/icon/skillType/customParams/timeline）** |
| `Assets/Resources/Configs/UnitConfig.asset` | 角色属性+技能引用列表（`skills: List<SkillConfig>`——顺序=skillIndex 语义勿重排；**不再内嵌技能数据**） |
| Unity Localization 表 | SkillName / SkillDescription / SkillParamName（5 语言） |

## 流程

### 1. 读取角色文档，识别变更

读取 `docs/units/{势力}/{角色名}.md`，对比文件内容与当前代码/配置，识别：
- 新增角色（UnitName 枚举里不存在的）
- 新增技能（SkillName 枚举里不存在的）
- 新增参数类型（SkillParamKey 枚举里不存在的）
- 属性值变更

用 `read_file` 读取角色文档，用 `search_file_content` 在枚举文件中查找现有值确认是否已存在。

### 2. 更新枚举（如有新增）

#### UnitName.cs

用 `replace` 工具在对应势力的 `#region` 内添加，编号规则：势力段 + 序号（蒙德=3001-3999，璃月=4001-4999，稻妻=5001-5999 等）。

```csharp
[InspectorName("凯亚")]
Kaeya = 3002,
```

#### SkillName.cs

用 `replace` 工具在对应角色的 `#region` 内添加，编号规则：**角色段 + 3 位序号（共 7 位）**（如凯亚=3002，技能=3002001、3002002…；行秋=4001，技能=4001001…）。**禁用"角色编号×10000"写法**——2026-09-09 曾按该错误规则落地琴/诺艾尔产生 8 位值（30110001），后全链 RemapId 止损为 7 位；新值必须与存量 7 位式一致。**枚举顺序必须与角色文档中的技能顺序一致。**

```csharp
[InspectorName("霜袭")]
Kaeya_Frostgnaw = 3002001,
```

#### SkillParamKey.cs

如有新参数类型，用 `replace` 工具在对应分类下添加，编号接续现有最大值。

```csharp
[InspectorName("冰冻秒数")]
FreezeDuration = 18,
```

### 3. 编译

修改枚举后必须等待 Unity 编译完成，再操作 UnitConfig.asset。否则序列化数据会因枚举值变更而错位。

通过 `lsp` 工具（documentSymbol / hover）确认枚举值已生效，或用 `search_file_content` 确认源码写入正确。

### 4. 更新技能资产与 UnitConfig（2026-09-23 技能独立化后流程）

**技能本体=独立 SkillConfig 资产**：`Assets/Resources/Configs/Skills/{SkillName 枚举名}.asset`（SO 含 data: SkillData）。推荐用编辑器脚本（exec_editor_script）创建/修改资产（`ScriptableObject.CreateInstance<SkillConfig>()` + `asset.data = new SkillConfig.SkillData{...}` + `AssetDatabase.CreateAsset`）：

- 新技能：建 `Skills/{SkillName}.asset`（data.skillID/icon/skillType/customParams/timeline 按角色文档参数表填；customParams 键值=SkillParamKey 枚举值+baseType；**data.技能标签=按角色文档「技能标签」行选 SkillTag 枚举值**——技能盘按钮与被动盘/卡片详情显示的功能标签，docs/18 决策六十四；**选取原则=优先以特色当 tag**〔2026-10-11 追拍——如安柏移动「飞行冠军」取特色=采集而非泛化的飞行〕；None=按钮回落显示技能名；新标签枚举值须同步 SkillTag 本地化表五语言+CSV）
- 通用技能（Common_Walk 等）**共享资产勿新建**——引用同一份，改一处全角色生效
- 时轮时间轴：`data.timeline` 引用 `SkillTimelines/{SkillName}.asset`（可空=无时轮兜底；时轮编辑器「接线到 UnitConfig」按钮可代接）

**UnitConfig.asset**（Unity YAML，`Assets/Resources/Configs/UnitConfig.asset`）：
- 新角色：`unitDataList` 新增 UnitData 条目（属性字段）
- 新技能：在该角色 `skills` **引用列表**追加 `- {fileID: 11400000, guid: <Skills/{SkillName}.asset 的 guid>, type: 2}`（guid 从该 asset.meta 取；顺序=skillIndex 语义勿重排）
- 修改属性：直接改字段值；修改技能参数=改 SkillConfig 资产的 data（不再动 UnitConfig）
- **伙伴（3-4★）必配 `行为档案`（2026-09-29 D 批次 docs/active/32 §6.1；E/F/G 批 2026-10-03 扩至九字段；H 批 2026-10-04 扩至十字段）**：十维字段（偏好交战距离〔格，逼近到该距离止步；0=自动=攻击射程单源〕/战技·爆发·移动优先权重〔1=中性〕/激进度〔追击斩杀乘数〕/目标偏好〔最近敌人|最缺血我方〕/候选类别〔输出型|支援型〕/**集火权重**〔E-2：0=游走不跟随集火；1~10=对已被我方声明攻击的未死目标每档 +3 分〕/**支援贴近距离**〔F-1：0=自动=技能集最大治疗原子半径——支援型伤员锚贴身；>0 覆写〕/**自保权重**〔F-1：0=不自保；1=标准——落点距最近敌 <2 格扣 15 分〕/**光环贴敌权重**〔G-1：0=不贴敌；1=标准——持有半径型 tick 光环（SongOfLife/Icicle 族）时站位评分器光环贴敌模式接管+光环内每敌 +6 分+14 格内趋近梯度；docs/active/35〕/**先锋伴随权重**〔H：0=不跟随；1=标准——前线形态时锚=本方近战武器最近者（FindMeleeVanguard，凯亚/丘丘人这类单手剑近战），站先锋邻位随集团推进「开局就进攻」，优先于光环贴敌；**配此权重=随军模式不锚伤员**（2026-10-04 拍板「伤员不用管了，只关心先锋即可」——伤员锚仅保留给未配此权重的支援型）；绕行 fallback=BFS dist 场 FindApproachStraightSteps；docs/active/36〕）——评分骨架按档案权重打分，加新伙伴=配档案零代码；眷属（1-2★）不配（启发式维持=层级特色）、魔神（5★）不消费（玩家全手操，为超时兜底备选预配可留默认）。**Unity 序列化陷阱（docs/14 §101）**：字段自动实例化=全员非空中性默认，null≠「未配置」——配档案=直接覆写值勿判 null。首批参考：安柏(远5/战技1.2/输出/集火5)、凯亚(近1/激进度1.3/输出/集火5)、芭芭拉(支援/最缺血0.6/自保0.3/光环贴敌1/先锋伴随1)、丽莎(3/输出)、诺艾尔(1/1.1/输出)、琴(支援/0.7)、温迪(3/中性/输出=魔神预配)——支援型（候选类别=Support+目标偏好=最缺血我方）自动激活支援链路：站位评分器四态接管（先锋伴随权重>0=三态：先锋伴随/光环贴敌/保险后撤——不锚伤员〔2026-10-04 拍板〕；未配=伤员锚起头四态，docs/active/36）、无伤害治疗技能自动进估值（Henka 档）、血线<60% 或威胁预警自动后撤

图标通过 `Resources.Load<Sprite>("UI/Skills/icon_name")` 加载，在资产 YAML 中为图标 GUID 引用。

#### customParams 的 baseType 语义（结算层必须消费，勿只看展示拼接；2026-09-23 用户纠偏实证）

- `BasedOn*`（BasedOnMoveSpeed/BasedOnAttack/BasedOnMaxHealth…）=数值按对应属性**换算**（如 MoveDistance=10+BasedOnMoveSpeed=10%×移速：安柏 50→5 格、凯亚等 30→3 格）；`Fixed`=直读；`Percent`=语境百分比。**前缀对号纪律（2026-09-30 拍板，docs/20 §5.1）**：baseType **未加前缀=施法者属性、`BasedOnTarget*` 前缀=目标属性**（芭芭拉治疗基于最大生命值=吃芭芭拉自身 maxHp，非被治疗者——结算读属性按前缀对号勿按直觉；Heal 配 BasedOnMaxHealth=全队等额回复 15%×芭芭拉 maxHp）。
- 展示层（SkillDescriptionBuilder 拼「10%移速」）与结算层（换算）必须同语义——只复刻展示而忽略基准即错；结算换算单源出口=SkillData.ResolveMoveDistance（移动步数）/ResolveHealAmount（治疗）/Damage 原子基准分流（伤害）。
- 实现技能数值前必核 docs/units 角色文档参数表的基准列；实现瞄准/方向/范围类逻辑前先读技能描述原文（技能全员「选择十字方向其一」，勿按引擎能力默认）。

#### 命座技能（#6 槽 Talent 被动；2026-09-30 B8 批，docs/09+docs/18 决策十八）

- 命座=Talent 型技能（`{角色}_Constellation.asset`，skillType=4），**新角色命座=只配资产零代码**（升命链/快照/toast 已通用；首个新语义原子才扩 ConstellationApplier）。三类形态：
  - **OnDeploy 原子型**：effects=[OnDeploy+StatBoost/EnergyOverflowTransfer+minConstellation=生效命座层]——StatBoost 属性提升（容量型 Energy=直扩上限〔Percent 不支持容量型，配 Fixed〕；标量按 baseType 双语义分流：**百分比面板属性〔治疗效率/吸血等 0~100 刻度，PercentPanelStats 收口〕的 Percent=+X 个百分点〔BaseFlat〕、点数属性〔移速/攻速〕的 Percent=相对提升 ×(1+X%)——2026-10-01 拍板「应当全部统一」：一切「提升」类参数一律配 Percent，属性族分流自动裁决勿按基值挑 baseType**，0 基值×相对提升恒 0 的坑=docs/14 §105；Value 引参数键防双源）
  - **登场授予型**：OnDeploy[ApplyBuff buffType=X minC=0]——RegisterUnit 尾自动施加自身（芭芭拉 0命「获得歌声之环」先例）
  - **参数载体型**：effects 空仅 customParams（芭芭拉 C1EnergyGain/C2Radius/C3StackLimit）——参数由消费者（如 SongOfLifeBuff 读施加者命座层）取用，SkillFactory/编辑器认合法不告警
- 命座上限=3（MaxConstellation）；依赖未实装系统的效果（迷雾/配件/召唤等）不配原子、文档登记休眠。

### 5. 更新本地化表

使用 CSV 导出导入工具批量编辑本地化表（详见 gic-localization skill）。

对每个新增/修改的技能，更新以下表：

| 表 | Key 格式 | Id | 内容 |
|----|---------|:--:|------|
| SkillName | 枚举名（如 `Kaeya_Frostgnaw`） | 枚举值 | 技能名称（5 语言） |
| SkillDescription | 枚举名 | 枚举值 | 描述模板，含 `{ParamKey}` 占位符 |
| SkillParamName | 枚举名 | 枚举值 | 参数显示名（仅新增参数时） |
| SkillTag | 枚举名（如 `Damage`） | 枚举值 | 技能标签文本（**仅新增 SkillTag 枚举值时**；现有 18 值勿重复建——技能资产只引用既有值零本地化操作，2026-10-11 决策六十四） |
| BuildingEffectDescription | 枚举名（**建筑单位必配**，2026-10-24 参数化批） | 枚举值 | 建筑效果模板：占位符 {Radius}/{Value}/{Period}/{Threshold}/{InitEnergy}(2026-10-24 追记四·元能引擎)/{SummonUnit}→UnitData 建筑段字段（BuildBuilding 金色渲染，改数值文案自动跟随）；**UnitDescription 只写纯风味勿混效果句**；无效果建筑（建筑效果=None）不需要此表条目 |

**Entry Id 必须与枚举值一致。** 流程：导出 CSV → 编辑 CSV（新增行，Key 填枚举名，Id 填枚举值）→ 导入 CSV。

### 6. 验证

- 用 `lsp` 工具确认代码无编译错误（documentSymbol 检查枚举定义）
- 用 `read_file` 读取 UnitConfig.asset 确认角色技能数据已写入
- 用 `search_file_content` 在 CSV 导出文件中确认本地化条目已存在

### 7. 技能图标：一律官方素材（2026-09-09 用户拍板，禁 AI 生成）

技能/命座/天赋图标一律取官方素材（现有图标全部官方来源；AI 生成被用户否决，仅官方无对应的项目自创技能可议且需用户点头）。**Fandom 抓取链已弃用（2026-09-10 拍板）——官方素材一律走本地游戏提取**，完整落地流水线（icon 三态判定/通用图标共享接线/图集打包/sp.uv 读回验证）见 gic-gi-extract skill「角色技能图标落地流水线」节。

- 通用图标共享接线勿复制文件：武器六张（claymore/sword/polearm/gauntlet/catalyst_skill/bow）+ 移动类 walk/teleport/fly/amphibious + 命座 constellation + 详情 detail（定名与体系规则见 docs/20 §2）
- 素材库=webrefs/genshin-unpack/extracted/（all_skills_256/all_talents_256，132 内名速查表在 all_skills_256/README；alpha 修正/超分/透明底核验见 gic-gi-extract skill）
- UnitConfig icon 接线走编辑器脚本（**fake-null 铁律：反射取 icon 必须 `as Sprite` 后判 null**，见 docs/14 §31）
- 官方名对照注意：普攻图标=元素武器图（如水系法书=Catalyst_Hydro）；部分项目技能名对应官方**命之座节点名**（如琴"西风吹拂之时"=C4 When the West Wind Arises）；官方英文名与直觉可能不同（冷血之剑=Cold-Blooded Strike）；项目自创技能（官方无对应）暂不接图待用户拍板（琴引领之风≈官方 A4"和风"、顺风而行官方无对应，见 docs/11）
- 未转正角色现有约 25 张占位数字技能图标，转正时按本节换官方图

## 注意事项

- 枚举值重编号时，UnitConfig.asset 里存的旧 int 值会错位。必须按名称重新匹配技能并重排数组，同时修正 skillType
- 本地化表的 Entry Id 与枚举值保持一致，不是自动分配的 long
- 图标资源放在 `Assets/Resources/UI/Skills/` 下，文件名为 snake_case
- 角色文档里的描述模板只写 zh-Hans，其他语言（zh-TW/en/ja/ru）由 AI 翻译
- **开发版（实现规格）不进同步链（2026-09-23 起）**：角色文档技能的「开发版」小节（时间轴/投射物速度/前后摇/判定口径/音效事件）是技能时间轴系统（B 批次）的设计真源——同步 UnitConfig/SkillParamKey/本地化时**只认参数表与玩家版描述模板**，勿把开发版数值当 SkillParamKey 参数同步；格式与书写规则见 `docs/units/_模板与字段说明.md`「技能描述双版本」节（先例=安柏.md 2026-09-23 更新）
- **unit 文档结构三段式（2026-10-04 拍板）**：技能/Buff 节 → `## AI 行为`（**现状**：层级/脑/行为档案/移动与评分要点/玩家操控边界）→ `## 历史演进`（技能演进+AI 行为演进按时间线收文档最末尾）。**开发版只写现状**——不写历史改进/拍板过程/日期注记（旧口径已废类叙述一律入历史演进）；先例=安柏/凯亚/芭芭拉/丘丘人四文档 2026-10-04 改版。写新角色文档或大改 AI 行为后必须同步 AI 行为节+历史演进追加条目
- **具名 Buff 一律独立 `### xxx (Buff)` 栏目（2026-10-08 拍板，决策五十七）**：角色涉及的每个具名 buff（含命座/延奏衍生）在技能节末尾、AI 行为节之前建独立栏目——数值现状+BuffConfig 资产名（`Buff_*` 资产=身份：同资产叠层/异资产同族共存，新增同类 buff=新建资产零代码）+施加来源+关联面板 link；技能节内引用一律 `<link="Buff:名称">` 勿写裸数值；具名 buff 关联名/RelatedName/RelatedDescription 五语言键链必配（本地化加键走 gic-localization skill「AI 脚本直改表」——**AddEntry 新键双标脏+refresh 域重载复验**，docs/14 §133）。先例=凯亚「寒冰之棱/冰棱减防/隐藏的实力」、安柏「百发百中」
- `auto` 值不需要写入 UnitConfig，使用 `UnitConfig.Unspecified`(-64) 哨兵值让派生逻辑自动计算
- **技能描述只写特有内容**（2026-09-08 拍板）：描述里不重复系统级通用规则（契约流程/档位选择/谈判投票这类已在 docs/07 势力文档定义的），只写该技能特有的效果与数值；随档位变化的数值写紧凑格式"10/15/20"（按平衡/小利/大利顺序）；规范本体见 docs/07-势力机制/璃月.md"描述规范"条目
- **转正遗留清单（2026-09-11 审计，转正/动 tags 时顺手修正，勿把下列现状当正确基线）**：迪奥娜3005/班尼特3010 难度标签排在末位（模板要求第一位）；北斗4002/胡桃4005 缺难度标签；胡桃 tags=Revive+Healing 与北斗完全相同（疑似复制残留，与爆发输出定位不符）。~~Hilichurl 10002 唯一标签=DifficultyBeginner 疑似误配~~（**2026-10-03 丘丘人转正批已清账**：tags=DifficultyBeginner+StableDamage+FrontlinePush）。难度标签五档口径见 docs/units/_模板与字段说明.md
