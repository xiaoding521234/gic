---
name: gic-localization
description: GIC 项目本地化操作流程。触发条件：一切文本/文案/翻译/多语言相关操作——新增/修改技能、角色、物品、Buff、关联实体的描述文案；改任何界面显示文本；CSV 导出导入批量编辑本地化表；技能描述模板（含 {ParamKey} 占位符和 <link> 富文本）；新增 SkillParamKey 枚举值；查询本地化表结构；文案显示成 key/英文/乱码/不对的排查；翻译或多语言切换问题。触发词：本地化、localization、CSV 导出、CSV 导入、技能描述、SkillDescription、SkillParamName、RelatedName、关联面板、link、新增技能、新增角色、新增物品、文案、改文本、改描述、描述文案、改文案、翻译、多语言、语言切换、中文显示、显示成 key、显示英文、术语、名字显示、文本不对。凡"改游戏里显示的文字"即激活，不确定时也激活。
---

# GIC 本地化操作流程

## 本地化表结构

项目使用 Unity Localization（com.unity.localization 1.5.3），5 种语言：zh-Hans / zh-TW / en / ja / ru。

25 张表定义在 `TableName` 枚举中（`Assets/_Scripts/Data/TableName.cs`）。每张表有 Shared Data + 各语言 .asset 文件，位于 `Assets/Localization/`。

### 常用表

| 表名 | 用途 | Key 格式 |
|------|------|----------|
| SkillName | 技能名称 | 枚举名（如 `Amber_ArrowRain`） |
| SkillDescription | 技能描述模板 | 枚举名，含 `{ParamKey}` 占位符 |
| SkillParamName | 参数显示名 | 枚举名（如 `Damage`、`Count`） |
| SkillType | 技能类型名 | 枚举名（如 `Move`、`Burst`） |
| SkillBaseType | 参数基准类型名 | 枚举名（如 `BasedOnAttack`） |
| UnitName | 角色名称 | 枚举名（如 `Amber`） |
| UnitTitle | 角色称号 | 枚举名 |
| UnitDescription | 角色描述（**纯风味**——建筑效果句不进此表） | 枚举名 |
| ItemName / ItemDescription | 物品名称/描述（风味） | 枚举名 |
| ItemEffectDescription | 物品效果模板（{Key}→customParams，BuildItem 渲染） | 枚举名 |
| BuildingEffectDescription | 建筑效果模板（**2026-10-24 新表=24**：{Radius}/{Value}/{Period}/{Threshold}/{InitEnergy}(追记四·元能引擎)/{SummonUnit}→UnitData 建筑段字段，BuildBuilding 渲染；新建筑落地=UnitData 配 建筑效果≠None 时必须加此表条目，UnitDescription 只写风味） | 枚举名（如 `FavoniusBanner`） |
| RelatedName / RelatedDescription | 关联实体名称/描述 | `Type:Id`（如 `Unit:Amber`、`Concept:Tenacity`） |
| UIText | UI 通用文本 | 自定义 key |

## CSV 批量编辑流程

用 `Tools/Localization/CSV 导出导入` 菜单（脚本：`Assets/_Scripts/Editor/Tool/LocalizationCsvTool.cs`）。

**关键：编辑 CSV 前必须先使用现有工具导出，确保 CSV 是 Unity 表的最新版本。直接编辑旧 CSV 会导致导入时 Id 冲突或数据覆盖。**

### 导出

1. Unity 菜单 → Tools/Localization/CSV 导出导入
2. 勾选要导出的表（默认全选）
3. 确认路径（默认 `Export/Localization/`）
4. 点击「导出选中 → CSV」
5. 每张表生成 `{TableName}.csv`，格式：`Key,Id,zh-Hans,zh-TW,en,ja,ru`

### 编辑

用 Excel / Google Sheets / VSCode 编辑 CSV。注意：
- 含逗号、引号、换行的值会被双引号包裹（RFC 4180）
- 不要改 `Key` 和 `Id` 列（除非故意重编号）
- 新增行：`Key` 填新 key 名，`Id` 填 0（导入时自动分配）

### Id 约定

- 本地化表的 Entry Id 应与对应枚举值保持一致（如 `Amber_FlyingChampion` 的 Id = 3001001 = `SkillName.Amber_FlyingChampion` 枚举值）
- 新增技能时，Id 填枚举值（不要填 0），确保 Id 和枚举对齐
- **重编号枚举值时**：必须同步更新本地化表的 Id。流程：先导出 CSV → 改 Id → 删旧 Unity 条目 → 导入新 CSV。直接改枚举不更新本地化表会导致运行时按字符串 Key 查找仍然可用，但 Id 不一致会造成数据混乱

> ⚠️ **双层结构铁律（2026-09-06 实证，详见 docs/14 §28）**：Unity Localization 是 Shared Data（Key↔Id）+ 各语言表（Id→值）**双层结构**——改 Id 必须动 Shared 层（RemapId+三步法搬家），**只挪语言表的值/挂点=两层错位**（2026-07-31 06b8b5e 事故：语言表值挪到枚举位但 Shared 未 Remap，物品名错挂一个月无人察觉，火/水晶体值彻底丢失、ru 描述表整表被日语覆盖；2026-09-06 已全量修复——ItemName/ItemDescription 两表 Id 与枚举全量对齐，修复工具=`WishFateItemsSetupTool`（AlignLegacyItemIds+RestoreCanonicalValues）+ 标准值 `WishFateCanonicalValues`（git 1129959 提取）+ 提取脚本 `.codely-cli/tmp/extract_canonical.ps1`）。**修复历史错值首选 git 考古**（`git show <旧提交>:<表>.asset`），勿凭记忆重写。

### UIText 表的 Id 体系（自定义 key 表，无枚举对齐；2026-08-28 用户拍板：**统一分段编号**）

UIText 现存**两套 Id 体系**（历史形成）：

| 体系 | 范围 | 示例 | 说明 |
|------|------|------|------|
| 人工分段编号 | 1001~9038 | `Settings`=1001、`CreateRoom`=9035、`PetApiKey`=9036 | 功能域×1000+序号：1000=通用、2000=联机、3000=稀有度、4000=区域、5000=颜色、6000=地图、7000=元素、8000=移动、9000=设置、10000=祈愿。**现行规范（2026-08-28 拍板）：新增 UIText 键一律续编此体系**——查该域现有最大序号+1（如设置域续 9039、9040…），新功能域取未用的千位段 |
| KeyGenerator 自动分配 | 24190…~36695…（大数） | `Input`=31424716493893632、`PetForm`=36317855755087872 | 历史遗留（无参 `AddKey(key)` 生成）——**不再新增**；存量大数键不动（改它们=大范围 Remap 风险大于收益） |

**新增分段编号键的正确操作**（**⚠️ 2026-10-12 再实证勘正：`AddKey(key, id)` 带参版在当前桥环境 NRE**——联机批五键首跑即炸 `Object reference not set to an instance`（同脚本三步绕行路径全过，非脚本问题）；2026-09-22「带参版可用」与 2026-08-29「带参版 NRE」两次结论**在不同会话环境下互相矛盾——该重载环境敏感，一律勿赌，直接走下方三步绕行**：`AddKey(key)` 无参拿自动 id → `RemapId(自动, 目标分段id)`（先查目标 Id 未占用）→ `AddEntry(新id, value)` 五语言；幂等守卫=AddKey 前先 `Entries.Any(e => e.Key == key)` 查重、AddEntry 前判存在）。三步绕行（**主路径**；改既有键 id/Remap 场景同走此）：

```csharp
// ①AddKey 无参版拿大数 id（KeyGenerator 分配）
var entry = sharedData.Entries.FirstOrDefault(e => e.Key == myKey) ?? sharedData.AddKey(myKey);
// ②RemapId(大数, 目标分段 id)——目标 id 被占用会返回 False：先查 Entries.Any(e => e.Id == 目标Id)！
//   实证 9039~9043 早被 PetChatPlaceholder/NoKey/Busy/NotWired 占用——"查该域现有最大序号+1"必须真查表，不能凭记忆
// ③Remap 后各语言表 RemoveEntry(旧id)，再按新 id 写值（AddEntry(新id, 值) / GetEntry(新id).Value=）
long oldId = entry.Id;
if (oldId != targetId) {
    sharedData.RemapId(oldId, targetId);   // 返回 bool；False=目标 id 占用或 currentId 不存在
    foreach (var t in localeTables) { var old = t.GetEntry(oldId); if (old != null) t.RemoveEntry(oldId); }
}
// 后续写值/保存与通用路径相同
```

坑追加（2026-08-29 实证）：①`AddKey(key)` 对**已存在 key 重复调用会新建第二个同 key 条目**（不查重）——重试脚本前先 `Entries.Where(e => e.Key == key)` 查数量，>1 时保留分段 id 那个、其余连语言表条目一起删；②`StringTable.Values` 的 Key 是 **string**（不是 long），比 Id 需 `long.TryParse`；③AddKey 后脚本中途抛异常=**半执行状态**（SharedData 已加键、语言表没写值）——重跑幂等脚本能自愈，但务必按①查重。

坑追加④（2026-10-08 决策五十七批实锤=「显示未本地化」报障根因，全案 docs/14 §133）：**`table.AddEntry(key, value)`（key 版）新键必须双标脏**——`EditorUtility.SetDirty(table)`+`EditorUtility.SetDirty(table.SharedData)` 缺一不可；单 SetDirty(table) 时 SaveAssets **连表资产也不落盘**（写入纯存内存），refresh 域重载后条目+key 注册全丢，同域回读/冒烟/CSV 导出全被内存值骗过。**验证纪律：新键写入后必须 refresh 域重载再 GetEntry 复验**（同域读回不算数）；磁盘提前验=SharedData「m_Id+m_Key」+表资产「m_Id+m_Localized」双处 rg 命中。对照：UPDATE 既有条目（`GetEntry.Value=`）单 SetDirty(table) 落盘正常。**桥脚本改既有条目值勿走 `new SerializedObject(entry)`——StringTableEntry 非 UnityEngine.Object 报 CS1503（2026-10-15 审查批实锤）；值写入唯一正解=`table.GetEntry(key).Value = 新值`（public setter）+ SetDirty(表资产)**。附同日两坑：三表各存 1 条空 key 坏条目（历史 key 丢失——`table.Values` 遍历对空 key 调 GetEntry 炸 `FindEntry: key 为 null`，导出/遍历跳过 `IsNullOrEmpty(entry.Key)`，勿"修"表）；CSV 多行值转义=整值双引号包裹+内部 `"`→`""`+换行原样保留（勿 `Replace("\n","\"\n\"")` 把引号插值中间）。

**改既有键的 id**（重编号/remap，如把自动分配键归入分段体系）：`sharedData.RemapId(旧id, 新id)` 只改 SharedData，**各语言表条目不会跟随**——需三步：①RemapId ②各表按旧 id 取值 → `RemoveEntry(key)` 删旧 → `AddEntry(新id, 值)` 重加 ③清各表孤儿（KeyId 在 SharedData 无对应的条目，按 id `RemoveEntry`）。全程验证 `Entries.GroupBy(e=>e.Id)` 无重复。2026-08-28 实证：PetApiKey 三键由自动 id 归入 9036~9038 走通此流程。

### 铁律：禁止手编本地化 .asset YAML（2026-08-28 事故实证）

**禁止用外部脚本（Node/Python/文本编辑器）直接改 Shared Data / 语言表的 .asset 文件**——m_Id 由 KeyGenerator 管理，手编极易撞出重复 Id；Shared Data 里两个同 Id 条目 → Unity Localization 反序列化器**整表解析失败** → 五语言表全部回退空壳 → 运行时全游戏"未在UIText找到翻译"。

- 唯一正确路径 = 本节「AI 脚本直改表」（`AddKey`/`AddEntry`/`existing.Value=`，Id 唯一性由生成器保证）
- **事故修复流程**（表已坏时）：①`git checkout` 还原对应 .asset 文件到 HEAD ②逐文件 `AssetDatabase.ImportAsset(ForceUpdate)`（清掉编辑器内存中的坏缓存——**只还原磁盘不清内存=坏态复活**）③验证 `sharedData.Entries.GroupBy(e=>e.Id)` 无重复、各表 `Values.Count` 正常 ④重走 API 路径加键
- 判断"表坏了"：Editor.log 出现 `Error Deserializing Table Data "UIText(...)"`；运行时大量"未在UIText找到翻译"

### 导入

1. 回到 CSV 工具窗口
2. 勾选要导入的表
3. 点击「CSV → 导入选中」
4. 智能匹配：先按 Id → 再按 Key → 最后新建（新建时用 `AddKey(key, id)` 传入 CSV 中的 Id，确保 Id 对齐）

## AI 脚本直改表（Agent 批量操作推荐路径）

**Agent 不要走 GUI 窗口按钮** — 工具的导出/导入完成时会弹 `EditorUtility.DisplayDialog` 模态框，阻塞 Unity 主线程导致 bridge 任务 detached。Agent 批量编辑本地化表用 `execute_csharp_script` 直改 + 同步重导出 CSV：

### 1. 直改本地化表（execute_csharp_script，editor 模式）

```csharp
// 取表集合（不是 GetTable，是 GetStringTableCollections）
var collection = LocalizationEditorSettings.GetStringTableCollections()
    .FirstOrDefault(c => c.name == "UIText");   // UnityEngine.Localization.Tables + UnityEditor.Localization
var sharedData = collection.SharedData;

// 收集 locale 表（列顺序以 collection.Tables 实际顺序为准，不要假设 zh-Hans,zh-TW,en,ja,ru 固定顺序！）
var localeTables = new List<StringTable>();
foreach (var tr in collection.Tables)
    if (tr.asset is StringTable st) localeTables.Add(st);

// 新增/查找 key（AddKey 返回 SharedTableEntry，不是 AddEntry）
var entry = sharedData.Entries.FirstOrDefault(e => e.Key == myKey) ?? sharedData.AddKey(myKey);

// 写值（AddEntry 新建 / GetEntry(id).Value 更新）
foreach (var table in localeTables)
{
    var existing = table.GetEntry(entry.Id);
    if (existing != null) existing.Value = myValueByLocale[table.LocaleIdentifier.Code];
    else table.AddEntry(entry.Id, myValueByLocale[table.LocaleIdentifier.Code]);
}

// 保存（缺一不可）
EditorUtility.SetDirty(sharedData);
foreach (var t in localeTables) EditorUtility.SetDirty(t);
AssetDatabase.SaveAssets();
```

> ⚠️ **枚举对齐表（SkillName/SkillParamName/SkillBaseType/SkillDescription 等，Entry Id 必须等于枚举值）新增键的正确姿势**：`AddKey(key)` 立即返回带**自动大数 Id** 的条目（KeyGenerator 分配，**永不为 0**）——新增键必须紧接三步：①查目标枚举 Id 未被占用（`Entries.Any(e => e.Id == 枚举值)`）→ ②`sharedData.RemapId(自动大数Id, 枚举值)` → ③按新 Id 写五语言值。**切勿用 `entry.Id == 0` 判"新键"做守卫**（恒为 False → 走"已存在 Id 不符"分支提前 return，只建键不写值=半执行态，且自动 Id 孤儿键已随 SaveAssets 落盘；2026-09-08 行秋转正 22 键踩中，靠 RemapId+补写值脚本自愈）。守卫正确写法：先 `Entries.Where(e => e.Key == key)` 查重（>1 条=异常需人工），再判断 `entry.Id != 目标Id` 时走 Remap。UIText 等自定义 Id 表无需 Remap，直接在自动 Id 上写值即可。

### 2. 同步重导出 CSV（保持 CSV 与表一致，格式必须与 LocalizationCsvTool.ExportTable 完全相同）

- Header：`Key,Id,{locale1},{locale2},...`，locale 顺序 = collection.Tables 顺序
- **列序铁律（2026-10-07 实证；2026-10-13 勘正读取路径）：桥脚本重导勿按字母序排语言列**——列序可靠源=**既有 CSV 首行表头直读**（`Export/Localization/{表名}.csv`，上次工具导出序=m_Tables 原生序，双路实证一致）；~~逐表读集合资产 `m_Tables` 引用序~~ 该 SerializedObject 路径已失效：**2026-10-13 实证 m_Tables 元素形态=`PPtr<LazyLoadReference`1>`，`FindPropertyRelative("m_Table")` 恒 null**（2026-10-08「m_Table string」口径随引擎版本过时）。各表原生序可不同（SkillDescription/SkillParamName=zh-Hans,zh-TW,en,ja,ru，UIText=zh-Hans,en,ja,zh-TW,ru）；字母序列（en,ja,ru,zh-Hans,zh-TW）与工具导出 diff 全表假变更、下次 GUI 导出整文件换序。CSV 尚不存在（新建表）时按建集合时传入的 locale 序（§3b）
- 转义：值含 `,` `"` `\n` `\r` 时用双引号包裹，内部 `"` 翻倍（RFC 4180）
- `File.WriteAllText(path, sb.ToString(), Encoding.UTF8)` 写到 `Export/Localization/{TableName}.csv`
- 写完 `AssetDatabase.Refresh()`

### 何时用哪条路径

| 场景 | 路径 |
|------|------|
| Agent 批量新增/修改条目 | 脚本直改 + 脚本重导出 CSV |
| 人工在 Excel 大批量翻译校对 | GUI 导出 CSV → 人工编辑 → GUI 导入 |
| 修改单条文本 | 脚本直改（或 Localization Window 手改） |

## 新增技能的本地化流程

以新增角色「凯亚」的技能「霜袭」为例：

### 1. 添加 SkillName 枚举值

在 `Assets/_Scripts/Data/Battle/Skill/SkillName.cs` 中添加：

```csharp
[InspectorName("霜袭")]
Kaeya_Frostgnaw = 3002001,
```

### 2. 添加 SkillParamKey 枚举值（如有新参数类型）

在 `Assets/_Scripts/Data/Battle/Skill/SkillParamKey.cs` 中添加：

```csharp
[InspectorName("冰冻秒数")]
FreezeDuration = 18,
```

### 3. 填写本地化表

#### CSV 方式（推荐批量）

导出 CSV 后，在 `SkillName.csv` 添加：
```
Kaeya_Frostgnaw,3002001,霜袭,霜襲,Frostgnaw,霜襲,Морозный укус
```

在 `SkillDescription.csv` 添加（含占位符）：
```
Kaeya_Frostgnaw,3002001,"·对前方敌人造成{Damage}冰伤
·有概率冻结{FreezeDuration}秒",...
```

在 `SkillParamName.csv` 添加新参数：
```
FreezeDuration,18,冰冻秒数,冰凍秒數,Freeze Duration (sec),凍結秒数,Длительность заморозки (сек)
```

导入 CSV 回 Unity。

#### 直接编辑方式（单条）

用 Unity Localization Window（Window/Asset Management/Localization Tables）逐条添加。

### 4. 配置 UnitConfig

在 `Assets/Resources/Configs/UnitConfig.asset`（通过 UnitConfigEditor Inspector）中配置技能的 customParams，key 选择 SkillParamKey 枚举值。

## 修改技能的本地化流程

当角色文档（`docs/units/{势力}/{角色名}.md`，按势力分目录）中的技能参数变更时，必须按以下顺序逐项执行，不可跳步：

### Checklist

1. **SkillParamKey.cs** — 新增/修改参数枚举值（如有新参数）
2. **SkillParamName 表** — 新增/修改参数显示名（5 语言）。导出 CSV → 编辑 → 导入
3. **SkillDescription 表** — 更新技能描述模板（5 语言）。导出 CSV → 编辑 → 导入
4. **UnitConfig.asset** — 更新对应技能的 customParams（通过脚本或 Inspector）
5. **编译验证** — 用 `lsp` 工具检查代码无编译错误（documentSymbol / hover 确认枚举定义正确）
6. **导出 CSV** — 重新导出修改过的表到 `Export/Localization/`，保证 CSV 文件与 Unity 表一致

> **注意**：即使只是修改已有参数的值或描述文本，也要走完 1-6 全部步骤。跳过步骤 1 会导致枚举缺失，跳过步骤 4 会导致 UnitConfig.asset 与文档不同步，跳过步骤 6 会导致 CSV 与 Unity 表不一致。

## 技能描述模板格式

### {ParamKey} 占位符

描述模板中使用 `{枚举名}` 引用参数值，运行时由 `SkillDescriptionBuilder` 替换为带颜色的 TMP 富文本：

```
模板: ·造成{DamageCount}次{Damage}火伤
参数: [{Damage, 40, BasedOnAttack}, {DamageCount, 4, Fixed}]
结果: ·造成<color=#FFD700>4</color>次<color=#FFD700>40%攻击力</color>火伤
```

规则：
- 固定值（`SkillBaseType.Fixed`）：输出数字本身
- 非固定值（如 `BasedOnAttack`）：输出 `数值%基准名`（如 `40%攻击力`）
- 所有值统一金色 `#FFD700`
- 参数值永远为 `int`，不使用小数

### <link> 富文本（关联实体）

描述中可嵌入可点击的关联实体引用：

```
<link="Unit:Amber">安柏</link>       → 点击弹出安柏的卡片详情
<link="Item:BaronBunny">兔兔伯爵</link> → 点击弹出物品详情
<link="Concept:Tenacity">韧性</link>   → 点击弹出纯文本说明
```

格式：`Type:Id`
- `Unit` / `Item`：CardMode，实例化 CardDetailView 副本显示卡片
- `Concept`：RuleMode，从 RelatedName / RelatedDescription 表取纯文本
- `Buff`：RuleMode 同 Concept（2026-09-30 实证——SkillDetailView.OnLinkClicked 无 "Buff" case，落入 default→ShowRuleMode）

**表键形态（2026-09-30 实证，勿按 `Type:Id` 建键）**：RelatedName / RelatedDescription 两表的 Key=**裸 Id，不带 Type 前缀**（`Concept:Tenacity`→键=`Tenacity`、`Buff:歌声之环`→键=`歌声之环`、`Concept:BaronBunny`→键=`BaronBunny`）；`Type:` 前缀只存在于 link 语法中（LinkParser.Parse 按 `:` 切分后取 Id 裸串查表）。`Unit`/`Item` 走 CardMode 不查表；概念类英文 Id 用裸枚举名（BaronBunny/Tenacity），Buff 类用中文名（歌声之环/寒冰之棱）——新增关联实体照此形态建键，勿把 `Type:` 写进 Key。

## 新增关联实体的本地化流程

以新增概念「韧性」为例：

### 1. 在 RelatedName 表添加

```
Key: Concept:Tenacity
zh-Hans: 韧性
en: Tenacity
...
```

### 2. 在 RelatedDescription 表添加

```
Key: Concept:Tenacity
zh-Hans: 决定单位受控时的实际持续时间。韧性大于0时受控时间减少1秒...
en: Determines actual duration of crowd control...
...
```

### 3. 在技能描述中引用

```
·受到硬控时，<link="Concept:Tenacity">韧性</link>决定实际持续时间
```

## 关联描述的数值模板（2026-10-07 决策五十六返修二~四）

RelatedDescription（Buff 类）用占位符写数值，渲染走 `SkillDescriptionBuilder.BuildRelated`（金色高亮、`·` 分行同技能描述观感）：

- **延奏类（StatBuff 族）**：`{BonusPerStack}` / `{StackLimit}` / `{DurationTurns}`——值=Buff_* 资产 StatBuffConfig 字段；DurationTurns<0 渲染本地化「永久」（金色）
- **行为族**：`{AuraDamagePercent}` / `{AuraHealPercent}` / `{AuraEnergyGain}` / `{AuraSanityGain}` / `{AuraRadius}` / `{BaseStackLimit}` / `{ShatterHealPercent}` / `{ShatterEnergyThreshold}`——值=各家族 BuffConfig 字段（键常量集=BuffConfig.RelatedPlaceholderKeys 单源）
- **数值基准=占位符自带**（% 与基底名随数值**整体金色**，与技能参数 GetColoredValue 同构）：BuffConfig.RelatedPlaceholderBaseType 家族覆写——BasedOnAttack→「10%攻击力」全金、BasedOnMaxHealth→「5%最大生命值」全金、Percent→「50%」无基底名、null→纯数字
- **模板里勿再手写 % 与基底名后缀**（占位符已含）；「施加者」等归属措辞写在占位符前的模板文本里
- 数值来源=BuffConfig 资产单源（延奏技能资产不携带 buff 参数——改资产 Inspector 描述自动跟随）；模板改动后仍需脚本重导 CSV

## 术语简写规范

统一使用简写形式：

| 全称 | 简写 |
|------|------|
| 元素战技 | 战技 |
| 元素爆发 | 爆发 |
| 元素能量 | 元能 |
| 移动速度 | 移速 |
| 火元素伤害 | 火伤 |
| 原粹树脂 | 体力 |

## 本引擎（Tuanjie 1.9.3 + com.unity.localization 1.5.3）实测陷阱（2026-09-09 实证）

### 1. 表 Entry Id 禁 0（EmptyId）——"Id=枚举值"惯例的 0 值例外

- 语言表 `AddEntry(0, v)` 抛 `ArgumentException: Key Id value EmptyId(0)`；`RemapId(大数→0)` 在 SharedData 层会成功，但 `RemapId(0→X)` 返回 False（源 Id 0 被拒）——**单向陷阱**：一旦 RemapId 到 0 无法用 API 回迁
- 逃生通道（均实证有效）：①`SharedTableData.RemoveKey(key)` → `AddKey(key)` → `RemapId(新autoId, 原大数Id)`（语言表值不受影响自动重连）；②磁盘 YAML 直接改 `m_Id:` + `AssetDatabase.ImportAsset(ForceUpdate)`
- **推论：枚举值=0 的成员（SkillName.None / SkillParamKey.None / SkillBaseType.Fixed）结构性无法对齐 Id——永久保留自动大数 Id，审计时排除，勿尝试 RemapId 到 0**

### 2. StringTable 无 `Entries` 属性

遍历条目用 `t.Values`（`Entries` 编译报 CS1061——即使本 skill 早有记录仍会顺手写错，写脚本时先想这条）。

### 3. 表清单序列化在 {表名}.asset（表集合资产）；AddTable/AddNewTable 是公开 API（2026-09-09 晚全量实证，推翻本节旧版）

- **表清单的真实落点**：每张表集合除 "{表名} Shared Data.asset"（Key↔Id）外还有一个 `Assets/Localization/{表名}.asset`（StringTableCollection 资产），表引用清单序列化在它的引用列表里（每语言一条 fileID+guid 行）。`col.Tables` 读的就是它——**不是动态发现，也不在 Shared Data 里**（旧版"不序列化表清单"的说法错误）
- **补建某语言表的正确姿势=官方一条龙**：`var t = (StringTable)col.AddNewTable(new LocaleIdentifier("ru"), "Assets/Localization/{表名}_ru.asset")`——自动完成：建资产+meta、登记进表集合资产（落盘）、注册 Addressables（分组=`Localization-String-Tables-<语言> (<code>)`、地址=`{表名}_{localeCode}`、label=`Locale-<code>`、自动持久化）。之后填值（`GetEntry(e.Id)`/`AddEntry(e.Id, v)`）+`EditorUtility.SetDirty(t)+AssetDatabase.SaveAssets()`
- **手动路径（CreateInstance+CreateAsset+CreateOrMoveEntry）已实证有致命遗漏**：不写 `{表名}.asset` 引用清单 → 表资产/SharedData/Addressables 全对但 `col.Tables` 永久缺该语言 → **CSV 导出永远缺列且编辑器重启不自愈**（清单持久化在磁盘资产，没人改它就永远旧）；表现为"刷新/重启周期后 CSV 仍 4 列"。修复：`col.AddTable(ruTable, false, true)`，再反射调 `SaveChangesToDisk`（该法非 public）
- **Preload 对齐**：多数表不带 Preload label（仅 SkillParamName/UnitName 带）；AddNewTable 自动注册不含 Preload，需要时手动 `entry.labels.Add("Preload")`
- **组名精确匹配铁律**：`Contains("Russian")` 会先命中 `Localization-Asset-Tables-Russian (ru)`——必须用完整名 `"Localization-String-Tables-Russian (ru)"`
- **AddressablesData 不入库**：`Assets/.gitignore` 第 1 行忽略整个 `AddressableAssetsData/`——git status 永远看不到组资产变化（验证落盘用 Select-String 读组资产 YAML，勿信 git）；新建表资产的 meta guid 是密文（XH4f 形态），真 guid 用 `AssetDatabase.AssetPathToGUID` 取
- 手动 `CreateOrMoveEntry` 条目持久化：后调 `group.SetDirty(AddressableAssetSettings.ModificationEvent.EntryAdded, entry, false, false)` 再 `SaveAssets`；注意 `ModificationEvent` 是**嵌套类型**（`AddressableAssetSettings.ModificationEvent`），桥脚本不支持 using 别名，须写全名

### 3b. 新建整个表集合（2026-10-11 SkillTag 表实证，官方 API 一条龙）

**先决**：`TableName` 枚举加值（如 SkillTag=22）+消费方 GetEntry 扩展镜像 UnitTag 模式；表集合名=枚举名 ToString。

1. **建集合**：`LocalizationEditorSettings.CreateStringTableCollection(表名, "Assets/Localization", orderedLocales)`——重载第三参=**IList<Locale>**（非 LocaleIdentifier[]；`LocalizationEditorSettings.GetLocales()` 按 [zh-Hans,zh-TW,en,ja,ru] 码序过滤成 List 传入=列序基准）。一次建成：SharedData+集合资产+五语言表+Addressables 自动注册（组=`Localization-String-Tables-<语言> (<code>)`+Locale label）。**桥脚本坑**：裸名 `Locale` 被别的命名空间抢——全限定 `UnityEngine.Localization.Locale`。
2. **⚠️ 必 try/finally 兜底**：CreateCollection 内部 StartAssetEditing 无异常收尾——首建抛异常即**悬空计数器卡死整会话**（后续一切 CreateAsset 全灭+陈旧 temp 搬移连环弹框；全案=docs/14 §147）——finally 里显式 `AssetDatabase.StopAssetEditing()` 规范化（成功路径多余 Stop 只报无害错）。
3. **失败半成品清理**：删磁盘残留（SharedData.asset+meta）后**必须 refresh 同步**再重试（外部删除不 refresh=编辑器仍认为存在→二连炸）；卡死态唯一恢复=杀编辑器重启。
4. **填条目（枚举对齐表流程）**：`shared.AddKey(键名)`→查目标枚举 Id 未占用→`RemapId(自动大数Id, 枚举值)`→五语言 `AddEntry(id, v)`（None=0 无 EmptyId 例外跳过）；**双标脏**（SetDirty(shared)+各表）+SaveAssets；**域重载后独立回读复验**（键存在×每语言非空+Id 对齐；zh-TW 高危字码位级核验）。
5. **CSV 导出**：列序=col.Tables 原生序（建集合时的传入序）、`UTF8Encoding(false)` 写 `Export/Localization/{表名}.csv`（Export/ 不入库）。
6. **Addressables 终验**：`AddressableAssetSettingsDefaultObject.Settings` 遍历 groups/entries 查 `{表名}_` ×5+Shared Data 共 6 条+Locale label 齐。

### 4. 百分比参数基准类型 Percent（2026-09-09 新增）

- `SkillBaseType.Percent = 11`（InspectorName"上下文百分比"）：值为语境百分比，基数由技能逻辑提供（如"失去的护盾""元能差额"），渲染自带 `%`（`50%`）
- **描述模板铁律**：Percent 型参数在模板里只写 `{Key}` 占位符，不手写 `%`（渲染值自带，手写会双 `%`）；语句结构（"基于失去护盾的…"）写在模板里
- `SkillDescriptionBuilder` 基底名通过 `StringDatabase.GetTable("SkillBaseType")` 按当前语言读取（**勿硬编码中文**——描述模板是五语言的，硬编码会让非中文玩家看到中文混入）；表未加载时回退中文简写
- 现行 Percent 型参数：MoveSpeedReduction / PlunderRate / C1ShieldToEnergyRate / C1HealEfficiency / C1LifeSteal / C3DamageBonus

### 5. 本地化表中文值 \uXXXX 转义（rg 直搜必零命中）

Localization 字符串表 *.asset 的 m_Localized 中文值与场景 YAML 中文字段名一样是 \uXXXX 转义（2026-09-02 实证：直搜"体力/元能"零命中）——rg/Select-String 按中文直搜必零命中：要么搜转义形式、要么 PowerShell 解码（\uXXXX 与 \xNN 混合）后过滤；判引用完整用 SerializedObject.FindProperty(中文名).objectReferenceValue（场景侧同坑见 docs/20 §1.3）。

### 6. 桥脚本（exec_editor_script）写表标准姿势（2026-09-26 实证，docs/14 §83）

- **StringTableCollection 类型在桥脚本环境编译不可达**（CS0246，即使 using UnityEngine.Localization.Tables）——勿用 collection.StringTables 遍历；**走 SharedTableData + 各语言 StringTable 资产直连**：FindAssets("t:SharedTableData") 按资产名（"UIText Shared Data.asset"/"PopupText Shared Data.asset"）+ FindAssets("t:StringTable") 按表名前缀（UIText_/PopupText_）。
- **StringTable 无 SetValue**（CS1061）：写值=table.GetEntry(id)==null ? table.AddEntry(id, value) : entry.Value = value；**LocaleIdentifier 是非可空值类型**（`!= null` 报 CS0037）——直接用 table.LocaleIdentifier.Code。
- **各表 Id 体系独立**：UIText=手编 12000 分段（新键=段内最大+1）；PopupText=Unity 自动全局大 id（新键仍取表内最大+1 续排，勿照搬分段）；键删除顺序=先各语言表 Remove(id) 再 SharedData.RemoveKey(key)。
- 加键前 GetEntry 查重（幂等）、写完 SetDirty(shared+各表)+SaveAssets+回读核验（键存在×每语言非空）——完整脚本范例见 docs/14 §83 修法五步。

### 6. 桥脚本（exec_editor_script）直改表四坑（2026-09-21/22 实证）

- **遍历属性两表相反**：SharedTableData 遍历条目=`shared.Entries`（**无 `Keys` 属性**，写 `.Keys` 编译报 CS1061）；StringTable 遍历=`t.Values`（无 `Entries`，见第 2 条）——两者别混。
- **条目类型全名**：声明条目变量用 `SharedTableData.SharedTableEntry`（嵌套类）——裸名 `SharedTableEntry`（CS0246）与 `SharedTableData.TableEntry`（CS0426）均不可用（包源 Library/PackageCache/com.unity.localization@1.5.3/Runtime/Tables/SharedTableData.cs L19）。
- **字符串内勿反斜杠转义引号**：桥内联脚本字符串里的 `\"` 经 JSON 传输层变成字面反斜杠炸 CS1056——拼接一律用 "+" 运算符。
- **繁中表 code="zh-TW"**（非 "zh-Hant"）：按 `table.LocaleIdentifier.Code` 匹配五语言值字典时，"zh-Hant" 拼写会**静默漏表**（其余表 code=zh-Hans/en/ja/ru）；写脚本时先打一遍 `collection.StringTables` 全部 code 核对，或遍历内匹配失败显式报告（勿静默 skip）。

### 7. 表集合主资产 {表名}.asset 是容器——判表空否数 Shared Data，勿看主资产体积（2026-09-23 两轮误判实证）

- **误判实录**：全量审查+复审两轮把 `Assets/Localization/UIText.asset`（943 字节）判为"0 条目空壳表，建议删除"——实际它是全项目 UI 文本主表的 collection 容器（见第 3 条），条目在 `UIText Shared Data.asset`（实存 247 键）与五语言表（战斗键 12028 在 zh-Hans 表 L1000 实存）；照做删除=UI 文本五语言全灭。
- **判空正解**：`rg -c --no-ignore -F 'm_Id:' 'Assets/Localization/{表名} Shared Data.asset'`（零才是空）+抽已知键验语言表实存；**任何"删表"建议必须先过这两验**。
- **GUID 反查陷阱**：collection 主资产按表名经 LocalizationSettings/Addressables 寻址，GUID 零外部引用≠无用，勿以引用计数判活。

### 8. CJK 码位勿凭记忆写 \u 转义——近形字写入陷阱（2026-10-01 实证，Battle_ReactionFreeze）

- **症状**：桥脚本里写繁体「凍結」凭记忆用 `\u51DD\u7D50`——实际落成「凝結」（U+51DD=凝 16 画）；控制台渲染暴露（日志显示 凝結 才发现）。第一直觉修正 `\u51BB` 也是错（那是简体「冻」7 画）。**凍=U+51CD**（Unihan 三验：10 画/冫部 8 画/def=freeze；zh-Wiki 凍結地球·凍結線词条同码位）。
- **正解**：CJK 字符码位不确定时（尤其繁简近形对 冻/凍/凝），**勿凭记忆写转义**——①查 Unihan：`https://www.unicode.org/cgi-bin/GetUnihanData.pl?codepoint=51CD`（kTotalStrokes/kRSUnicode/kDefinition，笔画数+部首+释义三验）；②查中文维基词条 JSON 的 `\u` 码位（zh.wikipedia.org/w/api.php 返回标题即转义形式，搜简体词拿繁体目标词条码位）；③**写完码位级回读核验**（`GetEntry(id).Value.Select(c => (int)c.ToString("X4"))` 与预期逐位比对，肉眼复查多少遍都会自动纠错）。
- 与 §5 读侧陷阱（rg 直搜零命中）同源互补：读侧防 \u 转义直搜、写侧防码位凭记忆；新增含繁体/日文键值时两条都要过。

**遗留待查（2026-09-09）**：UIAssets 是资产表而非字符串集合表（MainFont 条目已删）——涉及它的补语言/排查先核对表形态，勿套字符串表 AddNewTable 路径。

### 9. 即时制文案口径（2026-11-08 全表清扫批，决策九十五）

战斗文案里**不再出现「回合」**（历史文档/术语解释除外）。换算规则（docs/04 §4.1 时间模型为真源）：

| 旧说法 | 新说法 | 依据 |
|---|---|---|
| 持续/晕眩/蓄力 N 回合 | **N 秒**（秒制直读，数值不变） | Buff 计时 RemainingSeconds |
| 每回合结束（Buff tick / 建筑效果） | **每 2 秒**（效果拍 EffectBeatTicks=40） | TurnResolver.ResolveSecondBeat(effectBeat) |
| 每回合发放 / 泡湿 / 资源点站立采集 | **每秒**（秒拍 %20） | 同上 |
| 每回合至多触发 N 次 | **每 2 秒至多触发 N 次** | Buff tick 频率 |
| SkillParamName Duration/ChargeTurns | 「持续秒数 / Duration (sec) / 持続秒数 / Длительность (сек)」 | 参数表单位 |

**改法（沿用既有 UPDATE 通道）**：`StringTable.GetEntry(keyId).Value` 片段替换 → `SetDirty(table)`+`SetDirty(table.SharedData)`+`SaveAssets()` → **refresh 域重载后重新导出复验**（同域读回不算数）。

**机械替换两坑（本批实锤）**：
- 英文通用 `turns → seconds` 会误伤 **`returns` → `reseconds`**（含 turns 的单词）——必须用词边界 `\bturns?\b` 或先跑专条替换；
- 中文 `每回合` 若被拆成「每」+「回合」两步替换会产出 **「每个秒」**（如「每个回合至多」）——长片段优先（先「每个回合」「每回合结束」再兜底「回合」）。

**批量复验清单**（改完必跑）：`回合`（zh）/`ターン`（ja）/`\bturns?\b`（en）/`\bход`（ru，注意 `Ходьба`=走路、`скорость хода`=移速是合法词，勿误删）。**已知死键**（零消费、**保留不删**——用户 2026-11-08 拍板）：`UIText` 12001 Battle_SelectingPhase / 12002 Battle_ResolvingPhase / 12004 Battle_Turn。

