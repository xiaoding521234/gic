---
name: gic-save-system
description: GIC 存档系统（SaveManager + PlayerSaveData）开发规范。触发条件：一切存档/进度/玩家数据持久化相关——新增/修改存档字段（PlayerSaveData）、存档版本策略（CURRENT_SAVE_VERSION/重置式零迁移）、读写玩家数据、存档损坏/默认值不对/进度丢失问题、重置进度、存档文件在哪、JsonUtility 序列化限制排查。触发词：存档、保存、读档、进度、保存进度、进度丢失、重置进度、PlayerSaveData、SaveManager、SaveGame、存档版本、版本迁移、saveVersion、新增存档字段、JsonUtility、存档重置、InitDefault、数据持久化、存档在哪、玩家数据。不确定时也激活。
---

# GIC 存档系统规范

代码：`Assets/_Scripts/Framework/Save/`（SaveManager.cs + PlayerSaveData.cs）。JSON 持久化（JsonUtility），路径 persistentDataPath。

## 架构

- **SaveManager**：`[Component]`（DI 获取，构造注入 UnitConfig/ItemConfig/InitialSaveConfig），`CurrentSave` 属性即 PlayerSaveData 单例
- **PlayerSaveData**：**分区结构（v11）**——顶层只放 `saveVersion`/`playerName`，数据全在三个嵌套 [Serializable] 分区：`progress`（卡牌/卡组/位置/祈愿统计）、`settings`（音量/显示/按键绑定）、`pet`（形态/供应商/Key 密文/退出行为）。PlayerSaveData 保留全部便捷方法（GetItemCount/TryConsumeItem/ownedCards 缓存/AddOwnedUnit 等）作为稳定 API 门面——**新增对外方法挂门面，新字段进对应分区**。`InitDefault()` 只重置分区（初始卡牌不在此硬编码）；`EnsureValid()` 读档后防御修复（分区判空+委托分区自修复，防手改档 NRE 启动死循环）
- **初始存货数据源**：InitialSaveConfig（SO，`Data/InitialSaveConfig.cs`，资产 `Resources/Configs/InitialSaveConfig.asset`，ConfigManager [Bean] 注册，SaveManager.CreateNewSave→ApplyInitialData 消费）——每条目直接声明 unit/item+count+所属卡组，无列表序号依赖（旧魔法索引根除）；改初始卡组/货币/**初始卡组名/默认选中卡组**调资产勿改代码（**2026-10-04**：初始卡组名=`initialDeckNames`〔deckId+name 条目式，越界/空名跳过、超长截断同 SetDeckName〕、初始选中=`defaultDeck`；SaveManager.ApplyInitialData 建档时写入、SaveSystemSetupTool 重建路径同步）。重建/迁移工具：Tools/TG/存档系统初始化配置（SaveSystemSetupTool，幂等）。**开发测试物资（2026-09-07）**：同资产 `devTestItems` 分区（`#if UNITY_EDITOR || DEVELOPMENT_BUILD` 编译）建档时按 `AddItemCount` **合并语义**发放、正式版整块编译剔除——测试物资（如纠缠之缘×1）写这里，勿写进正式 initialItems 破拍板（合并语义是硬要求：正式列表命运之缘有 0 值占位条目，走 AddOwnedItem 会追加双条目而 GetItemCount 只读首条=发放被白吞）；该分区不属 SaveSystemSetupTool 重建范围
- 初始化：`LoadSaveData()` **三级回退链**（2026-09-05）：主档 → 滚动备份 `.backup` → 新档——单次尝试在 `TryLoadFile(path, fromBackup)` 内完成（解析→版本检查→EnsureValid→补缺→排序→固化写盘），失败不产生副作用。版本过旧**不回退备份**（备份只会同版或更旧，回退无意义）
- **CreateNewSave 建档即补全+排序（2026-09-05 回归修复后铁律）**：新档终态必须与"读档+Sync"一致——未拥有角色以 count=0 全量在档（背包锁定态显示、重获判定靠它）；任何建档/重置路径不得跳过 SyncMissingCards
- 写盘时 `File.Replace` 第三参把旧主档滚进 `.backup`（上一版完好存档）；备份恢复路径固化时传 `preserveBackup:true` 防坏档顶掉好备份
- **写盘失败提示**：DoSave catch 发 `OnSaveFailedEvent`（连续失败防抖只发一次，成功复位）→ PopupManager 订阅弹轻提示（PopupText 表 `Save_WriteFailed` 键）

## 新增存档字段 checklist

1. 在**所属分区类**（SaveProgress/SaveSettings/SavePetSettings，均在 PlayerSaveData.cs）加 `public` 字段，**引用类型必须带字段初始化器**：
   ```csharp
   public List<KeyBindingEntry> keyBindings = new List<KeyBindingEntry>();
   ```
   原因：旧档 JSON 没有新字段时，JsonUtility 反序列化保留初始化器值 — List/类字段无初始化器则直接 NullReferenceException
2. 自定义可序列化类加 `[Serializable]`（参考 KeyBindingEntry）
3. 若字段带不变式，把修复逻辑补进所在分区的 `EnsureValid()`（分区自修复，PlayerSaveData.EnsureValid 负责分区判空+委托）
4. 纯新增字段**不需要**版本迁移（缺字段走初始化器/default），只有**语义变化**（字段含义变/数据需换算/分区结构变）才升版本——升版由用户拍板，AI 勿自行改 `CURRENT_SAVE_VERSION`（见「版本策略」节）
5. 新字段写入方一律走 `Modify`/`ModifyNow`（见下节），读方走 `CurrentSave.分区.字段`

## 统一变更入口（2026-09-05 起）

- **`Modify(s => ...)`** = 闭包内变更 + 自动标脏（延迟合并落盘）；**`ModifyNow(s => ...)`** = 变更 + 立即写盘（"丢了会疼"的数据）。取代旧"改字段 + 手动 SaveGame()"两步分离——漏调标脏在中途崩溃/进程被杀时丢数据（退出兜底救不了崩溃）
- 闭包内做完全部变更，含对捕获对象的操作：`Modify(s => s.settings.frameRate = 165)`、`Modify(_ => card.AddToDeck(1))`
- **不适用**：变更结果要参与业务判断的（TryConsumeItem/ConsumeEncounter/循环内早退）——保留直接访问，流程末统一存盘（WishManager.SaveGame→SaveGameNow 模式）
- 生命周期兜底不变：GameScene.OnApplicationQuit/OnApplicationPause(true) 直调 SaveGameNow 刷脏

## 版本策略（2026-08-16 起：重置式，无迁移链）

`CURRENT_SAVE_VERSION = 12`（v12=2026-09-13 零迁移政策落定后的开发期重置，无 schema 变化；v11=分区重组）。语义变化时递增版本号即触发旧档重置——读档解析后发现 `saveVersion < CURRENT_SAVE_VERSION` 即放弃该副本（TryLoadFile 返回 VersionOutdated → LoadSaveData 直接 `CreateNewSave()`，不回退备份）。ApplySaveCompatibility 只保留"存档版本高于游戏版本"的前向警告。

**版本号改动权在用户（2026-09-13 拍板）**：AI 不自行修改 `CURRENT_SAVE_VERSION`（含 pet.json 版本门）——升版本=删所有旧档重置，属破坏性决策。遇到 schema 语义变化：代码照改、版本号不动，交付时列变更清单提请用户拍板升版（纯新增字段不升版，见 checklist 第 4 条）。

**快速迭代期=每次启动直接重建（2026-10-04 用户拍板「无论怎么样，每次启动游戏都直接重建，除非我要求快速迭代期结束，才改」）**：主存档=`SaveManager.快速迭代期每次启动重建`（LoadSaveData 跳过三级读档直接 CreateNewSave，旧档不读、被首存覆盖）；pet.json=`PetPrefs.快速迭代期每次启动重建`（进程首读时重建——易变状态缩放/位置清零，**设置类字段照搬旧档保留**：chatCiphers/chatProvider/quickMessages/quickSeeded/voice* 全档，密钥属用户环境配置非测试状态）。**迭代期结束=用户宣布后两个常量改回 false**（版本门/读档链代码原样保留）。

**适用前提**：开发期无真实玩家，旧档可直接丢弃。**适用范围（2026-09-13 用户拍板）扩至桌宠 pet.json**——0.5.a 正式落地（用户届时主动告知）前，任何存档 schema 语义变化=只升版本号+旧档删掉重建，**不写任何迁移**；pet.json 侧 2026-09-13 已落地 v9 版本门（PetPrefs：version<9=按无存档重建默认档）——存量 v6→v8 迁移链与主存档两处旗标迁移（MigrateFateItems/key 分槽）自此不可达，保留为死代码（剥离待拍板），今后不再新增任何迁移。0.5.a 后若需保玩家数据，再在 TryLoadFile 的版本分支处补迁移链（case 逐级 Upgrade），入口位置不变。

```csharp
// TryLoadFile 中（FromJson 之后、EnsureValid 之前）：
if (data == null || data.saveVersion < CURRENT_SAVE_VERSION)
    return LoadOutcome.VersionOutdated;   // 调用方 LoadSaveData 据此建档或回退备份
```

## 存档格式外部契约（v12+ 改格式必查两处）

存档 JSON 除游戏内消费外还有外部消费者，改 PlayerSaveData 结构/分区/键名前必核对：

1. **PetEditorAutoLauncher.ReadClosePetOnExit 磁盘探针**：编辑器外部直读主存档判断"退出 Play 是否关桌宠"——已复用真实 PlayerSaveData 类反序列化（**勿再建影子 DTO**，防探针漂移）。
2. **pet.json 双通道写**：SettingsScreen.Pet 的 WriteChatCipher/WriteChatProvider 同步写（桌宠进程读同文件）——改 pet 分区相关键两处同步，漏一处即主进程与桌宠设置不一致（同主题 docs/14 §16）。

另：InitialSaveConfig.asset 若报"未加载"，先查资产在不在——重建走 Tools/TG/存档系统初始化配置（幂等），勿当 bug 修。

## JsonUtility 硬限制（改结构前必读）

- **不支持 Dictionary** — 需要 map 时用 `List<KVPair>`（[Serializable] 键值类）+ 运行时重建（参考 CurrentSave.RebuildOwnedCards 的 ownedUnits 模式）
- **不支持多态/接口字段** — 枚举存 int（参考 currentPosition = (int)PositionName）
- **null 值**：JsonUtility 跳过 null 的类字段序列化（不写 key），反序列化保留初始化器
- **float 精度**：JsonUtility 写全精度，不用担心

## 保存时机（2026-09-05 优化：脏标记延迟合并，替代旧"1s CD 静默丢弃"）

- **`SaveGame()` = 标脏延迟合并**：变更最迟 ~1s（SAVE_CD）后由 SaveManager.Update 落盘，连发调用自动合并（设置滑条/卡组连点/位置切换安全）。旧语义"1 秒 CD 内的保存被静默丢弃"（连发修改丢数据）已废除——**永不丢，只推迟**。
- **`SaveGameNow()` = 立即写**：关键路径专用——祈愿流程结束（货币，WishManager.SaveGame 内部）、读档后固化补充/排序、CreateNewSave、GameScene.OnApplicationQuit / OnApplicationPause(true)（Android 后台化，进程随时可能被系统回收）。
- 新增保存入口默认 `SaveGame()`；只有"丢了会疼"的数据（货币/进度）才 `SaveGameNow()`。
- 写盘=**原子写+滚动备份**（2026-09-05：先写 `.tmp` → 同卷 `File.Replace` 原子替换并顺带把旧主档滚进 `.backup`，正式文件不存在时走 `File.Move` 首存）：写盘中途崩溃/断电不留半截损坏档；即便主档仍损坏（磁盘坏区/外部破坏），下次读档走 主档→`.backup`→新档 三级回退，**不再一坏即全进度清零**（最多回退一个存档窗口）。残留 `.tmp` 无害，下次保存自然覆盖；删档测试模式与 ClearAllSaveData 会连带清 `.backup`/`.tmp`。
- 写盘失败保持脏标记=下个间隔自动重试；构建版 JsonUtility pretty=false（编辑器保留 pretty 便于人工排查）；数据格式零变化，**不涉及存档版本号**。

## 排查

| 症状 | 根因 |
|------|------|
| 新字段老档进游戏 NRE | 字段没初始化器（List/class 为 null） |
| 新字段老档值不对 | 语义变化但没做版本迁移 |
| 数据没存上 | JsonUtility 不序列化 private/属性/Dictionary |
| 存档损坏 | 自动回退 `.backup`（日志"主档损坏，尝试从备份回退"）；仅备份也坏才重置。手动恢复：把 `.backup` 改名回主档即可 |
| 编辑器测试异常 | 存档在 persistentDataPath，编辑器与真机不同路径；必要时删档重测（InitDefault 兜底） |
