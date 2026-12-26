---
name: gic-new-item
description: >
  GIC 新增/实装完整物品的工作流（图标→枚举→配置→本地化→测试发放→验证七步）。
  触发条件：新增物品、实装物品、加个物品、加个货币、新货币、新食物、物品图标缺失、
  物品没有图标、物品显示兜底图、背包加新物品、物品本地化缺失、物品名显示成 key、
  物品星级/元素/每份数量配置、创世结晶类新资源——凡「往游戏里加一个完整物品」或
  物品管线排查即激活，不确定时也激活。
---

# GIC 新物品实装工作流（gic-new-item）

从零把一个物品接进游戏的全链路。参照实装=创世结晶 GenesisCrystal（2026-10-17，全链一把过）；
可打出物品先例=蒲公英酒+五食物（effects 原子批）。单位/技能另见 gic-new-unit。

## 第 0 步：图标来源判断

- **GI 有对应物 → 先走本地提取**（gic-gi-extract skill「物品图标」节）：
  1. AssetMap 定位 blk：`rg -i -A 6 "Name.*UI_ItemIcon_<编号>\x22" gi70.json`
  2. CLI 导出：`AnimeStudio.CLI.exe <blk> <out> --game GI --names "^UI_ItemIcon_<编号>$"`（取 Texture2D 版）
  3. 定名：素材库 `ArtSources/GenshinIcons/item_icons/`（随 git；manifest 以 icon 文件名为键；`_mapping/`=物品表+TextMapCHS 可复用）
  4. **图标编号 ≠ 物品 ID**（原粹树脂 id=106/icon=210）——以表 icon 字段为准勿凭记忆猜
- GI 无对应 → 自创素材（AI 生成需用户点头；落盘 256 一档）
- 落盘：`Assets/Resources/UI/Items/<snake_case>.png`（全目录 256 一档标准）

## 第 1 步：ItemName.cs 枚举值

- ID 分区惯例：货币 1001~ / 武器 2001~ / 配件 3001~ / 食物 4001~ / 饮品 5001~ / 素材晶体 6001~ / 任务物品 7001~
- `[InspectorName("中文名")]` + 枚举值，放对 #region
- **改完必须 refresh 编译**（后续桥脚本引用新枚举的前置；编译 0 错再继续）

## 第 2 步：ItemConfig.asset 条目（桥脚本 typed C# 直改）

字段语义速查（货币/物品惯例）：

| 字段 | 语义 | 注意 |
|---|---|---|
| itemID | 枚举 | |
| icon | List\<Sprite\> | 首图标=主图 |
| starLevel | 1-5 纯展示 | GetItemsByStarLevel 全库零调用方；星级不影响任何消费逻辑 |
| elements | Element[] | 详情面板元素行；货币配色惯例：摩拉=岩(7)/双缘=冰(5)/体力=草(6)/原石·星辉=光(8)/创世结晶=雷(4) |
| subType | ItemSubType | 决定背包页签（ToBackpackTab） |
| maxStack | 堆叠 | 货币 99999 |
| maxPrepareCount | 卡组备战上限 | **=0 → 卡组编辑遮罩锁定不可入卡组**（双缘/星辉=0 拍板；摩拉/原石/创世结晶=100 可入） |
| countPerServing | 每份数量 1-10 | 原石 10 / 创世结晶 1（用户拍板「每份1」） |
| recycleAfterBattle / recycleLossCount | 战后回收语义 | |
| customParams | ItemParam[] | 键=SkillParamKey（SanityCost=79/HealAmount=80 先例） |
| effects | List\<SkillEffectConfig\> | **非空=可打出**（判定单源 HasEffects）；原子约定 trigger 恒 OnCast、paramKey 引用 SkillParamKey、数值走 value 直读 Fixed |

typed 直改比 SerializedObject 插数组省事：`cfg.itemDataList.Add(new ItemConfig.ItemData {...})` + SetDirty + SaveAssets。

## 第 3 步：本地化（ItemName + ItemDescription [+ ItemEffectDescription 若可打出]）

- 键=枚举名；**Id=枚举值对齐三步法**：`AddKey(键)` 无参拿自动大数 Id → 查目标 Id 未占用 → `RemapId(自动, 枚举值)` → 五语言 AddEntry → **双标脏**（SetDirty 表+SharedData，缺一=内存假写入）
- **CSV 列序各表不同**（ItemName=zh-Hans,en,ja,zh-TW,ru；ItemDescription=zh-Hans,zh-TW,en,ja,ru）——按既有表头直读，新增行直接追加（勿全量重排）
- 描述含数值 → `{ParamKey}` 占位符（SkillDescriptionBuilder.BuildItem 金色渲染），勿写死字面量（2026-10-16 双源偏差先例）
- CJK 码位勿凭记忆（創=U+5275 实证），写完码位级回读核验
- 描述渲染顺序：ItemDetailPanel 效果段在前、风味段在后（2026-10-17 拍板）
- 流程细节/坑全录=gic-localization skill

## 第 4 步：devTestItems（开发测试发放）

- InitialSaveConfig.asset 的 devTestItems：`new InitialSaveConfig.DevTestItemEntry { item = 枚举, count = 10 }`
- **类型是 DevTestItemEntry 不是 ItemEntry**（initialItems 才用 ItemEntry——CS0029 编译期实证）
- 仅 UNITY_EDITOR/DEVELOPMENT_BUILD 建档发放；快速迭代期每次启动重建存档即生效
- 注意 SaveSystemSetupTool 重建 InitialSaveConfig 会清空 devTestItems（拍板语义），重建后需重新填充

## 第 5 步：图标导入 + 图集

- 新文件首导后**显式配 importer**（新 meta 或默认值可能不对齐全库）：textureType=Sprite / ppu=100 / maxSize=2048 / alphaIsTransparency=true / 无 mipmap → SaveAndReimport
- `SpriteAtlasUtility.PackAtlases(全部图集, activeBuildTarget)`（Icons.spriteatlas 打包 Skills+Items 两目录）
- 回读：sprite 在图集页 + textureRect 区域互异（压缩页 GetPixels 不可行，退化验证口径，见 gic-gi-extract 陷阱 10）

## 第 6 步：验证（编辑器侧自查 + 运行时交用户）

**dataCache 陈旧缓存陷阱（必读）**：ItemConfig.dataCache（private 非序列化 Dictionary）由
HasItem/GetItemData 首次调用触发 BuildCache，**编辑器会话内跨桥脚本存活**——脚本 Add 条目后
GetItemData(新物品) 恒 MISS（itemDataList.Count 明明 +1、磁盘有条目、同对象其它字段回读正常）；
无代码改动的 refresh 不触发域重载、缓存不清。**修法=反射清 dataCache 再 BuildCache**
（恰=运行时启动建缓存口径）再断言；运行时无此问题（Boot 建缓存后资产不变）。

自查清单：
1. 编译 0 错（refresh 返回 errors=0）
2. 反射清缓存 → GetItemData 命中 + 字段逐一回读
3. 本地化域重载复验（键存在 × 五语言非空 + Id 对齐 + 码位）
4. sprite 在图集页 + textureRect 区域互异
5. ItemConfig icon guid 引用解析正常

复测清单（交用户，编号+预期）：背包对应页签显示（图标/星级/数量）/详情面板（名称五语言/元素行/描述）/星级变化处观感。

## 预存缺口提醒（2026-10-17 发现）

DionaSpecial(5002)/七晶体(6001-6007)/双任务物品(7001-7002) 有枚举+本地化+devTestItems
但 **ItemConfig.asset 无条目**（HEAD 亦无=历史遗留非截断）——背包拥有时 GetItemData=null 走兜底图；
处置待拍板（docs/11）。新物品照本工作流实装时勿默认它们有配置可参照。
