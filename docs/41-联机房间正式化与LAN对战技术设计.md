# 41 - 联机房间与 LAN 对战技术设计

> 范围：房间数据层、开局门、名册装配、房间 UI 与 LAN 对战装配。战斗内实时/帧同步流程见 [帧同步联机架构设计与实施计划](active/50-帧同步联机架构设计.md) 与 docs/17 §7；联机规则细则见 docs/20 §1.2；网络传输实现要点与排查见 docs/46。

## 1. 房间数据层

- **AI 玩家**：`PlayerInfo.IsAI` 为网络同步字段。登记 = host 经「增加AI玩家」按钮 → `AddAIPlayerRequestEvent`(OnlyHost) → `RoomManager.AddAIPlayer()`：ID=`AI_N`（与 connectionId 数字串天然不撞）、队伍 = 自动平衡（人数较少队，同数取 A）、颜色 = 首个未占用色、**恒就绪**（不占就绪门）、无连接（`connectionToClient=null`）。移除 = 点 AI 行名字（Kick 链对空连接既有守卫，同一路径复用）。
- **颜色自动分配**：扫描首个未占用色，全满回落取模。
- **进房自动平衡队伍**：`GetBalancedTeam()` = 人数较少队伍（同数取 A）——host 在 A 时第二人自动落 B，开局门「异队 ≥2」无需手动改队即满足。
- **地图选择权威化**：`RoomManager.RoomMapConfigName` 服务器单源；host 下拉选图 → `SetMapRequestEvent`(OnlyHost) → 广播 `UpdateRoomInfoEvent`(All) → 各端同步下拉+预览（`CoopScreen.OnRoomMapChangedHandler`）。新客户端进房时服务器定向补推当前图（`HandleServerConnect`）。下拉仅 host 可交互；`GetSelectedMapConfig()` 一律按权威名解析（下拉本地索引仅显示用）。
- **出生位置**：`SpawnZone.zoneIndex`（出生区序号 1 起，列表序即序号）；`SpawnPositionType` = `Random=0 + Zone1..Zone8`（数值=区号）。FirstMap 出生区 4 个（四角 (2,2)/(12,2)/(2,12)/(12,12)，另两角补 3×3 石路同款视觉）；玩家行出生下拉选项数 = 当前地图出生区数。

## 2. 开局门（`ValidateStartConditions`）

校验顺序：容量（人数 ≤ 出生区数）→ 出生点冲突（Random 不参与）→ 颜色冲突 → **队伍门**（≥2 玩家且 ≥2 个不同队伍，弹 `Coop_NeedTwoTeams`；>2 队防御性拦弹 `Coop_TeamLimit`——队伍下拉仅 A/B，正常不可达）→ 全员就绪（AI 恒就绪）。

单人开局必须先在房间添加 AI 玩家，没有自动补位。

## 3. 名册真实进局内（BattleLaunchConfig 带 Roster）

- `BattlePlayerSetup` 携带 `Team/Color/SpawnPosition`；唯一正式工厂 `BuildFromRoster(mapName, players)`（房间 PlayerManager 全量投影，含 AI）。
- BattleScreen 消费：`Sim.SetPlayerTeam(pid, setup.Team)`（房间小队 = 局内阵营，引擎按异队=敌对原生语义）；N 玩家全员注册（不截断）；**开局只立协议核心**（每玩家一枚立出生区中心），正式出战走手牌部署；沙盒路径保留。
- **出生区分配**（`ResolveSpawnCells`）：指定出生点按区落位；Random 自动分配「离已占区最远」空区（切比雪夫 min-dist 最大化——两人=对角开局 RTS 惯例；同距取小序号）。
- **颜色进局内**：`BattleSession.Roster` 双端同构；`BattlePlayerColors.Resolve(session,…)` Roster 优先（LAN 客户端无 Sim 也成立）、无条目回落 BattlePalette 两表；HUD `MyTeam` 走 session 门面。

## 4. 房间 UI

- **地图预览面板**（房间右上，`MapPreviewPanel`）：程序化地形小图（`BattleMapConfig.rows` 字符 → Texture2D 平涂、Point 过滤 RA2 像素风、按图缓存）+ 标题条（复用 RoomBoardText=地图名，暖金 #D3BC8E）+ 出生点标记层（编号圆点；被选走染玩家色，使「房间选的出生位置/颜色」可视化）。组件 = `UI/Screen/Coop/BattleMapPreviewUI.cs`（prefab 直挂、[SerializeField 中文参数]；方形适配=组件自算居中方形，地形图与标记层逐像素对齐）。
- **增加AI玩家按钮**：房间底部（StartButton 右侧，克隆其结构=项目按钮素材 + BoxShadow），仅 host 可见可点；点击登记一名 AI；点 AI 行名字移除。
- **视觉**：表头条深底 #080E14C8 + 金字；地图下拉用项目 Background 切片 + 暖白；PlayerRow.prefab 下拉/按钮体用项目切片、字色统一深墨 #323232。

## 5. LAN 对战

### 5.1 传输与事件总线
- 传输：Mirror + Telepathy TCP（端口 30921；发现层 UDP 47777）。
- 房间/大厅事件走 `EventBusHub → NetworkEventBus（NEB）→ Mirror NetworkEventMessage`；战斗消息走独立 Mirror 消息类型，不走 EventBusHub（铁律）。事件路由与冷启动约束见 docs/46 §4。
- 战斗实时流程（输入批、帧同步、Host 权威结算）以 docs/active/50 与 docs/17 §7 为准。

### 5.2 开战广播与两端装配
- Host 点开局（校验通过后）：广播 `StartBattleEvent{map,seed,players}`（All + Immediate）——不拆网络（连接贯穿战斗）。
- 各端（含 host 本机回环）统一 `CoopScreen.OnStartBattleReceived`：客户端先回 `ClientDeckEvent`（本机存档当前卡组，`BattleDeckBuilder.BuildCurrentDeck` 与 BattleScreen 手牌构建同源）→ 全端同一转场（Cover → SwitchRootScene(BattleScreen)）。
- **BattleScreen 三形态装配**：①本地（调试直开/沙盒/host + 纯 AI）= `CreateLocal`；②LAN host = `CreateHosted`（Sim/Flow/AI 脑 + Mirror 传输）；③LAN 客户端 = `CreateClient`（仅 BattlePlayer 表现层，Sim/Flow=null，场景序列化的 Flow 引用置空，防止相位门面误读死物）。判据 = `launchConfig.IsNetworked && !NetworkServer.active`。
- **就绪握手**：客户端 HUD 绑定完成 → `ClientBattleReadyEvent`(OnlyHost) → host `WaitForRemoteBattleReady` 收齐（15s 超时快进）才 `StartBattle()` 广播 BattleStart（Host 进度不跑到客户端前面）。

### 5.3 卡组来源与 AI 出牌
- 本机真人 = 本机存档；LAN 远端真人 = 上报卡组（5s 等待超时回落 host 卡组）。
- **AI 玩家 = 固定默认卡组**（`BattleDeckBuilder.BuildAIDefaultDeck`：安柏/凯亚/芭芭拉 + 体力/摩拉）。
- **AI 出牌** = 配额脑部署分支（`PlayerQuotaBrain.TryBuildDeploy`，部署优先于号令/操魔神）：合法落点单源 `IsDeployCellValid` + 摩拉够 `GetEffectiveDeployCost` + **同名不在场（含尸体——升命语义守卫，docs/05 §5.4）** → 出战；三伙伴全上场后归位号令/Pass。

### 5.4 客户端无 Sim/Flow 的表现适配
- 客户端（`_flow==null` 的端，host 端不受影响）由 `BattlePlayer` 依据快照与消息派生相位与选择倒计时；本地倒数归零自动完成选择（Host 权威超时兜底，重复提交被 host 忽略）。两态立牌模型由派生相位驱动。
- `BattleSession` 相位门面是 HUD 唯一订阅口：`OnPhaseChanged / OnSelectTimerExpired / Phase / SelectRemainingSeconds / BattleTimeMinutes / SelectTimerPaused`；View 层不直接持有 Flow 引用。
- `_myPlayerId` = `PlayerManager.SelfPlayerID`（房间分配 connectionId；本地双开/调试直开 = Offline 回落 P1）。

### 5.5 掉线处置
- 客户端掉线：host 名册移除；其单位照常吃超时自动 Pass（既有兜底）。
- Host 掉线/先退房：客户端 `MyNetworkManager.OnClientDisconnect` 钩子——战斗场景中直接回大厅 + `Coop_HostDisconnected` toast（勿用加载页遮盖——MainHall 无 Reveal 收尾会黑屏 15s）。
- 战后回大厅 `CoopScreen.OnShow` 统一拆线（战后房间解散）；保持房间连打属可选增强。

## 6. 已知边界

- 快照含双方手牌数据（HUD 只显示自己的——网络层信息隐藏待硬化）。
- 断线重连（快照全量机制天然支持）未做；观战端未做。
- 2v2 结构就位（N 玩家注册 / 出生区 4 点 / 胜负判定多人口径）但以 1v1 实测为主。

## 7. 本地化

- 房间：UIText 2006 `Coop_AddAIPlayer`（增加AI玩家）/ 2007 `Coop_RemoveAI`（移除）；PopupText `Coop_NeedTwoTeams` / `Coop_TeamLimit` / `Coop_HostDisconnected`。五语言同步（UIText=zh-Hans,en,ja,zh-TW,ru；PopupText=zh-Hans,zh-TW,en,ja,ru）。
- **AI 难度/人格词**：UIText 2008~2011 `AI_Difficulty_Apprentice/Rival/Grandmaster/Providence`（学徒/劲敌/棋圣/天理）＋ 2012~2019 `AI_Persona_狂战士/守城者/经济家/指挥官/赌徒/交涉家/背叛者/侦察家`（**人格键=资产名=数据身份零漂移**——新人格=加资产+同键名加表项零代码）＋ 2020/2021 `AI_Difficulty_Label` / `AI_Persona_Label`（难度/人格下拉前缀）。显示接线 = `PlayerRowView.LocalizeDifficulty/LocalizePersona`（表缺键回落中文兜底；人格数组=数据身份不是显示文案；「AI 玩家N」玩家名仍为运行时内容串，不本地化）。
