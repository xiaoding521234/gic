# 46 - LAN 联机实现要点与排查

> 本文描述 LAN 联机当前依赖的关键实现、约束与排查线索。房间/大厅规则见 docs/41，战斗联机架构见 docs/active/50 与 docs/17 §7。

## 0. 关键结论

客户端加入房间后「名字上报/准备/切队/换色」等动作失效的根因链路：客户端上唯一的场景网络物体 **NetworkEventBus（NEB）未激活** → `SendToHost → NetworkBehaviour.isServer → netIdentity == null → NRE`。

NEB 的激活依赖 Mirror 场景物体的完整生命周期，以下约束必须同时成立：

| 约束 | 实现要求 |
|---|---|
| Telepathy 事件不重放 | 事件转发包 try/catch（`SafeClientHookInvoke`，Mirror 内嵌补丁） |
| 场景网络物体初始失活 | 属 Mirror 设计（`NetworkScenePostProcess` 对场景 NetworkIdentity 物体 SetActive(false)，spawn 后激活）——这是预期行为，不是构建问题 |
| 占位玩家对象 | Boot 场景 `playerPrefab` 指向 `Resources/Prefabs/Network/NetworkPlayer.prefab`（空 GameObject + NetworkIdentity），`autoCreatePlayer=1`；`OnServerAddPlayer` override 中 base + `DontDestroyOnLoad`。无玩家对象的连接不会触发服务端 replay |
| 客户端 ready 清零 | `MyNetworkManager.OnClientConnect` 在 base 之前 `if (!NetworkServer.active && NetworkClient.ready) NetworkClient.ready = false;`（Mirror static `ready` 会跨会话残留） |
| 编辑器场景哈希 | `#if UNITY_EDITOR` 在 `MyNetworkManager.Awake` 的 `base.Awake()` 之前对全部场景 NetworkIdentity 调 `SetSceneIdSceneHashPartInternal()`，使编辑器与构建端的 sceneId 高 32 位一致 |
| 不额外建观察者 | 删除/不要恢复 `OnServerReady` 中 `RebuildObservers` 的补发路径：它会抢在原生 replay 前发送无 `ObjectSpawnStarted` 前置包的 spawn，并因 AddObserver 幂等阻断原生重发 |

**核心原则**：Mirror 结构性缺口（无玩家对象）走框架正道（占位玩家），不要在旁路上堆补丁；补丁与正道叠加时，旁路的抢跑+抢注会把正道也堵死。

## 1. 网络架构

- **传输**：Telepathy TCP（Mirror 内建）端口 30921；发现层 UDP 47777。**不要用 kcp**（手机做 TCP 服务端、UDP 回包被 vivo OriginOS 状态型中间盒拦截）。
- **事件总线**：房间/大厅事件走 `EventBusHub → NetworkEventBus（NEB）→ Mirror NetworkEventMessage`；战斗消息走独立 Mirror 消息通道（`MirrorBattleTransport` 等，不走 EventBusHub——铁律）。
- **NEB 位于 Boot 场景 NetworkManager 子物体**，挂 NetworkIdentity——全项目唯一的场景网络物体（战斗单位走快照+命令流，不是 NetworkIdentity）。
- **双向不对称**：host→客户端广播走 `conn.Send`（不经 NEB）；客户端→host 必须走 `NEB.SendToHost`（isServer 判断需 netIdentity）——NEB 未激活则客户端所有上报失效。

## 2. Mirror 场景物体生命周期

```
构建期（BuildPipeline / 编辑器进 Play）:
  NetworkScenePostProcess [PostProcessScene]
    → SetSceneIdSceneHashPartInternal()   # sceneId 高 32 位 = 场景路径哈希
    → gameObject.SetActive(false)         # 场景网络物体强制失活（设计行为）

运行时（host）:
  StartHost → SpawnObjects → 失活场景物体复活 + Spawn 进 spawned 字典

运行时（纯客户端）:
  Ready() → ReadyMessage → 服务端 replay
    → ObjectSpawnStarted → 客户端 PrepareToSpawnSceneObjects（建 spawnableObjects 字典）
    → 逐物体 SpawnMessage → SpawnSceneObject(sceneId) → 字典查到 → SetActive(true) 激活
    → ObjectSpawnFinished
  物体激活 → NetworkBehaviour.OnStartClient → 名称上报（NEB.OnStartClient → OnNetworkSceneObjectsReady）
```

任一环断掉，客户端 NEB 永远失活 → `netIdentity == null` → `SendToHost` NRE。

## 3. 当前实现形态与预期行为

- **占位玩家对象**：每个真人连接一个不可见空 NetworkIdentity；DDOL 随局存在；断线自动销毁。名字与名册仍走 PlayerManager 的 connectionId 字典，与玩家对象体系正交。
- **NEB 激活链**：Ready + AddPlayer（base 自动）→ 服务端原生 replay → ObjectSpawnStarted（建字典）→ NEB spawn（键=带哈希 sceneId，必中）→ 激活 → OnStartClient → 名称上报。
- **编辑器哈希补打日志**（预期行为）：进 Play 时 Console 出现「编辑器场景哈希补打: NetworkEventBus sceneId=0xB97EAECEC3AF1A49」。该行缺失说明补打未执行，先检查本节；构建内已烤好正确值，不要在构建端改动。
- **`[SceneCensus]` 普查补丁**（Mirror 内嵌 `NetworkClient.SpawnSceneObject`）：spawn 查找失败瞬间 dump 客户端全部 NetworkIdentity 实况（sceneId/netId/act/hide/scene）与 spawnableObjects 字典键值到 lan_debug；排查任何 spawn 类问题先读此行。
- **Ready 由 base 完成**：`OnClientConnect` 不为无 onlineScene 的连接手写 `NetworkClient.Ready()`（base 的 `if (!ready) Ready()` 已是就绪上报出口）。
- **Mirror 内嵌补丁清单**（位于 `Assets/Mirror/`，该目录未入库，换机/重装会丢失，须随依赖一并同步）：
  1. `TelepathyTransport.SafeClientHookInvoke`：六个事件转发包 try/catch，防 OnConnected 链异常导致事件每帧重放；
  2. `KcpPeer` 握手期 dead_link 豁免；
  3. `KcpServer` IPv4 ConnReset；
  4. `Transport.TryBuildValidUri` IDN 兜底；
  5. `NetworkClient.SpawnSceneObject` 的 SceneCensus 普查。
- **日志埋点**：`[OnClientConnect] ... ready=X`、`[OnNetworkSceneObjectsReady]`（写入 lan_debug）；`LanDebugFileLog.InstallGlobalHook` 基于 `Application.logMessageReceived` 捕获全部 Error/Exception 落盘。

## 4. 事件路由：本地事件独立于联机

构建版的场景 `NetworkEventBus` 在联机前按设计保持失活，但序列化引用仍有效、`NetworkIdentity` 尚未绑定。`EventBusHub` 如果在判断事件类型前读取 `NetworkBehaviour.isServer` 填发送者，空引用会使 `OnSceneActivatedEvent`、`OnBackpackCategorySyncEvent`、`OnGoBackEvent` 等本地事件无法送达（表现：冷启动后打开背包无分类/卡牌/入场动画，关闭面板回大厅时左右按钮未复位；开房打一局后症状消失）。

现行路由规则：

| 路由 | 行为 |
| --- | --- |
| 本地事件 | 只从显式 ID 或本地玩家名册填发送者，不读 Mirror；`SendImmediate` 同步分派，普通 `Send` 入本地队列。未开房、连接中与断线后均可投递 |
| 房间网络事件 | 房主需服务端总线已启动；纯客户端需总线生成且连接就绪。未就绪不封包、不发送、不转本地；停止时即收回发送资格。定向发送限房主，接收端仍按房主／连接 ID 校验 |
| 握手 | 使用 Ready、占位玩家、场景哈希和生成链；`MyNetworkManager.OnClientConnect` 提前注册接收；总线 `OnStartClient` 后才发昵称和资料。不改场景激活状态、不补发旧事件 |

自检：编辑器菜单 `Tools/TG/事件路由自检`（工程回归包含该项）。安卓发布包验收须从**杀进程后的冷启动**开始且不先开房：打开背包检查卡牌、分页与入场动画，连续开关两次确认左右按钮复位；再做一轮安卓客机入房（昵称、资料、准备、开局到达），退出/断线回大厅后重复背包检查；确认 `lan_debug.log` 不再出现由事件发送触发的 `isServer` 空引用。自动自检不能替代真机验收。

## 5. 排查手册

### 5.1 手机端取证通道（vivo Android 16）

- logcat 对应用日志完全锁死（--pid 也空）；唯一通道 = `adb pull /sdcard/Android/data/com.HGAME.gic/files/lan_debug.log`（游戏内 LanDebugFileLog 主动落盘）。
- **只有 `Debug.LogError` 才被全局钩子捕获**（Warning 不捕获）——埋点用 LogError。
- adb 工具链：`.codely-cli/tmp/platform-tools/extract/platform-tools/adb.exe`；`/proc/PID/stat` 第 22 字段 + `/proc/uptime` 可算进程真实年龄（判定是否真的冷启动过）。

### 5.2 判读陷阱

1. **编辑器 -logFile 惰性 flush**：mtime 滞后 ≠ 静默——验证日志流活性应主动 Debug.Log 一行再查，不要据 mtime 断言「编辑器没收到连接」。
2. **persistentDataPath 混流**：编辑器与 PC 构建同写 `LocalLow\HGAME\gic\lan_debug.log`——多实例混写，先分清哪行是谁写的。
3. **PC 构建 Player.log**：GICLog.Info 被 [Conditional] 剥光 + 惰性 flush——mtime 不可当退出时刻（`##utp MemoryLeaks` 报告的 time 字段才是）。
4. **编辑器↔构建比对法**：sceneId/资产值要字节级比对（UnityPy 解 APK level0；typetree 读 MonoBehaviour 失败时按「搜低 4 字节小端序 + 读后 4 位」兜底）；活体值 `ToString("X")` 的位数即判据（8 位=高位 0，16 位=带哈希）。
5. **进程身份三件套**：Time.time（Play 会话年龄）+ WMI CreationDate + Get-NetTCPConnection OwningProcess——先钉死 host 身份再推理。
6. **vivo 划掉后台 ≠ 杀进程**。
7. **api.github.com 代理共享出口撞限流时直连反而通**。

### 5.3 构建侧

- **「Detecting Android SDK」停摆**：sdkmanager（java）直连（dl.google.com 中国 CDN 180.163.x.x）间歇坏边缘，表现为 CPU 冻结 + 连接 Established 停摆。处置：杀 java → 构建判 FAIL → 重新触发构建（脚本/IL2CPP/player data 全热缓存，约 90 秒出包）。不要给 sdkmanager.bat 永久加 SOCKS 代理（会让构建硬依赖 Clash 常开）。
- **判构建真伪**：APK mtime > 调度时刻 + console 的 `[QuickBuild] RESULT OK` 标记（console 是内存态可靠；构建期间 unity_console 会因主线程忙超时，改用文件侧监控）。
- **无玩家缺口类问题**：对照框架的标准生命周期——本作「无玩家棋子」形态撞上框架默认假设时，首选回归框架正道（玩家对象），而非旁路补丁。

### 5.4 多修复叠加自检

同一缺口存在旁路补发与正道修复两套方案时，验证旁路的副作用清单：抢跑（时序）、抢注（幂等阻断）、状态污染（static 残留）。

## 6. 关联文档

- docs/14 §151（传输选型与根因）、§152（LAN 问题浓缩节）
- docs/18 决策六十五（LAN 联机决策与验收条目）
- docs/41（房间与 LAN 对战设计）、docs/17 §7（当前联机架构速查）
