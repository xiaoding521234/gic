---
name: gic-lan
description: "GIC LAN 联机调试技能。触发条件：一切 LAN 联机相关问题——手机/PC 客户端加入失败、加入后单向死（客户端→host 无反应）、房间发现不到、场景物体不 spawn、Mirror 报错（Spawn scene object not found / already ready / 事件重放）、以及 LAN 相关的 APK 构建问题。触发词：联机、LAN、加入房间、手机连不上、玩家1、准备没反应、Mirror、Telepathy、发现服务。凡话题涉及 LAN 联机连接/传输/手机端网络即激活，不确定时也激活。"
---

# GIC LAN 联机调试技能

> 2026-10-12~15 三天全案（docs/31）沉淀的操作层工作流：真机取证、日志判读、构建配方、Mirror 内嵌补丁管理。
> 决策与根因细节在 docs/31/docs/14 §152/CODELY.md——本 skill 只记「怎么做」。

## 触发条件

一切 LAN 联机相关问题——手机/PC 客户端加入失败、加入后单向死（客户端→host 无反应）、房间发现不到、场景物体不 spawn、Mirror 报错（Spawn scene object not found / already ready / 事件重放）、以及 LAN 相关的 APK 构建问题。触发词：联机、LAN、加入房间、手机连不上、玩家1、准备没反应、Mirror、Telepathy、发现服务。**凡话题涉及 LAN 联机连接/传输/手机端网络即激活，不确定时也激活。**

## 1. 手机端取证通道（vivo Android 16 实证）

1. **唯一通道=lan_debug.log 文件**（logcat 对应用日志完全锁死，`--pid` 也空）：
   ```
   adb pull /sdcard/Android/data/com.HGAME.gic/files/lan_debug.log <本地目录>
   ```
2. adb 工具链=`.codely-cli/tmp/platform-tools/extract/platform-tools/adb.exe`（USB 调试须在手机上开+授权）。
3. **日志写入机制**：游戏内 `LanDebugFileLog`（persistentDataPath，1MB 滚动）+ `InstallGlobalHook`（Application.logMessageReceived 抓 **Error/Exception/Assert** 落盘；**Warning 不捕获**——给 Mirror 埋点须用 Debug.LogError）。
4. 进程真实年龄（判「是否真的冷启动过」）：`adb shell pidof com.HGAME.gic` + `/proc/PID/stat` 第 22 字段 ÷ 100 vs `/proc/uptime`。**vivo 划掉后台≠杀进程。**
5. 埋点惯例：关键回调写 `LanDebugFileLog.WriteLine`（带时间戳行，rg `^\d{2}:` 提取会话时间线）。

## 2. 日志判读陷阱（全实证）

| 陷阱 | 判法 |
|---|---|
| 编辑器 -logFile 惰性 flush | mtime 滞后≠静默；验日志流活性=主动 Debug.Log 一行落盘再查文件 |
| persistentDataPath 混流 | 编辑器与 PC 构建同写 `LocalLow\HGAME\gic\lan_debug.log`——先分清哪行是谁写的 |
| PC 构建 Player.log | GICLog.Info 被 [Conditional] 剥光+惰性 flush；退出时刻认 ##utp MemoryLeaks 报告 time 字段 |
| 编辑器↔构建资产值比对 | UnityPy 解 APK level0 字节级（typetree 读 MonoBehaviour 失败→搜低 4 字节小端序+读后 4 位兜底） |
| 进程/会话身份 | Time.time（Play 会话年龄）+WMI CreationDate+Get-NetTCPConnection OwningProcess+adb /proc 年龄 |
| api.github.com 限流 | 代理共享出口撞限时**直连反而通** |

## 3. 快速判症索引（症状→先查什么）

- **加入后名字=玩家1、点准备/切队无反应、host→手机方向正常** → NEB 未激活：手机日志 rg `[OnNetworkSceneObjectsReady]`（有=激活过）+ `[SceneCensus]`（有=spawn 查找失败，dump 行直接给答案）+ `[OnClientConnect] ... ready=`。
- **`Spawn scene object not found for XXXXX`** → 先看键位数：8 位十六进制=无哈希（编辑器 host 没打哈希补丁）→查 MyNetworkManager.Awake 的 #if UNITY_EDITOR 哈希补打是否在；16 位=带哈希 → 看 [SceneCensus] 行的字典内容与 NEB 实况。
- **`NetworkClient is already ready`** → stale ready 残留（同进程当过 host/断线重连）——新包已有 base 前清零；编辑器 Console 进 Play 应有「编辑器场景哈希补打」行。
- **加入卡「正在加入」** → 看 OnClientConnect 是否每帧重放（Telepathy 防重放补丁失效？）；15s 超时保险会兜。
- **编辑器能通、手机不能 / 两个构建端互通但编辑器 host 不行** → 编辑器↔构建差（sceneId 哈希/失活状态）——见 docs/31 §2.7。

## 4. APK 构建配方（QuickAPKBuilder）

- 入口：`GIC.Editor.QuickAPKBuilder.ScheduleReleaseBuild()`（异步、判建只认 console `[QuickBuild] RESULT` 标记；构建期间 unity_console 会超时=主线程忙，属正常）。
- 输出路径=EditorPrefs `QuickAPKBuilder_OutputPath`（当前 D:/Tuanjie_test/gic01a.apk）。
- **「Detecting Android SDK」停摆**（指纹：sdkmanager java 进程 CPU 冻结+连接 180.163.x.x:443 Established）→ 处置=杀 java → 构建判 FAIL（Build failure 弹窗用 unity_dialog 点 Ok）→ 重触发（全热缓存 ~90s 出包）。CDN 间歇故障非配置问题，勿改 sdkmanager.bat/hosts；勿永久加 SOCKS（会硬依赖 Clash 常开）。
- 判构建真伪：APK mtime>调度时刻 + `[QuickBuild] RESULT OK`；假成功（mtime 不更新）=bee 增量缓存全命中，QuickAPKBuilder 会告警。
- 纯代码改动增量 ~90-240s；场景改动+代码 ~4 分钟；全冷（清缓存后）~11 分钟。

## 5. Mirror 内嵌补丁清单（gitignored——换机/重装 Mirror 全丢，重打全清单）

1. `Transports/Telepathy/TelepathyTransport.cs`：六事件转发包 SafeClientHookInvoke try/catch（防事件重放死循环，2026-10-14）。
2. `Transports/KCP/kcp2k/highlevel/KcpPeer.cs`：握手期跳过 HandleDeadLink（2026-10-13）。
3. `Transports/KCP/kcp2k/highlevel/KcpServer.cs`：IPv4 分支补 SIO_UDP_CONNRESET。
4. `Core/Transport.cs`：TryBuildValidUri 三层兜底含 IDN punycode。
5. `Core/NetworkClient.cs`：SpawnSceneObject 失败时 [SceneCensus] 普查 dump（客户端全部 NI 实况+字典键值，2026-10-15）。

## 6. 勿当 bug 修

- 每连接一个不可见占位玩家对象（NetworkPlayer）=结构前提（autoCreatePlayer=1），不是死代码。
- 编辑器进 Play Console 必现「编辑器场景哈希补打: NetworkEventBus sceneId=0x...」——**这行消失=修复失效，先查 docs/31**。
- 手机包内 NEB GO 失活（m_IsActive=0）=Mirror NetworkScenePostProcess 设计行为，不是构建污染。
- NEB 客户端激活前 `SendToHost→isServer` NRE=NEB 失活的症状，不是 SendToHost 自身 bug。
- kcp2k 补丁保留无害（当前不用 KCP，未来公网批次可复用）。

## 7. 复测基线（修复后预期日志锚点）

手机 join 后 lan_debug.log 应依次出现：`[JoinFlow] → [OnStartClient] → [OnClientConnect] 触发！服务器=False ready=True → [OnNetworkSceneObjectsReady] 场景网络物体已激活，上报玩家名`，**无** `[SceneCensus]`、无 `already ready`、无 `Spawn scene object not found`。
