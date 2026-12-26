---
name: gic-editor-longtask
description: GIC Unity 编辑器长任务（>1分钟）异步执行协议。触发条件：任何需要编辑器执行的耗时操作——构建/打包/出包（BuildPlayer、导出 APK/EXE/桌宠构建）、烘焙（NavMesh/Lightmap/瓦片）、批量资产导入/重导、Addressables 打包、任何预计超过 1 分钟的编辑器操作、execute_csharp_script 或 unity_menu 调编辑器工具、桥报"Unity TCP client disconnected"重复错误、编辑器转圈/busy/未响应/卡死超过 5 分钟、编辑器没开/桥死/心跳 stale 需拉起编辑器或重连。触发词：长任务、烘焙、构建、打包、出包、导出 APK、导出 EXE、批量导入、卡死、转圈、busy、未响应、超时、重试、TCP disconnected、ScheduleBuild、异步调度、编译很久、编辑器没开、桥死、心跳、重连、unity_refresh。凡要在编辑器里跑耗时操作即激活，不确定时也激活。
---

# GIC 编辑器长任务异步协议（2026-08-26 定案）

## 背景：为什么必须异步

Codely 桥（unity_menu / execute_csharp_script）对超时命令**自动重试且无上限**（单轮 >330s 必超时必重试）。同步直调长任务=三重灾难链：

1. 桥工具调用被构建阻塞数分钟 → 超时报错 → **自动重试** → 串行叠 2-4 场幂等构建（每场数分钟）
2. 主线程忙期间任何桥调用报 `Unity TCP client disconnected` ×10
3. 用户看到编辑器 busy 窗口 10+ 分钟，只能手动中断 AI（2026-08-26 桌宠构建三次实证）

历史事故：瓦片工具 4 次重试、110 片烘焙无限叠轮致主线程模态僵尸 85 分钟（两次）、桌宠 BuildImmediate 串行 4 场构建多耗 20 分钟。

## 协议（三步）

### 1. 编辑器侧：异步调度入口（毫秒级返回）

长任务工具必须有 Schedule 版入口，工具调用只做 update 一次性调度（**2026-08-27 定案：勿用 delayCall**——delayCall 挂 inspector/repaint 循环，编辑器后台空闲不 repaint 永不 flush，构建要等用户手动点开编辑器才弹窗、动辄数分钟延迟；`EditorApplication.update` 挂 editor tick 空闲照常跑，后台 30s 内必触发）：

```csharp
// 模板（实现在 PetSpikeBuildTool.ScheduleBuild，可直接抄）
public static void ScheduleBuild()
{
    if (_已排队) return;          // 排队守卫：重调直接吞，防叠场
    _已排队 = true;
    经update调度(队列构建);
}
// update 一次性调度（替代 delayCall 的标准姿势）
private static void 经update调度(System.Action 动作)
{
    EditorApplication.CallbackFunction cb = null;
    cb = () => { EditorApplication.update -= cb; 动作(); };
    EditorApplication.update += cb;
}
private static void 队列构建()
{
    _已排队 = false;
    BuildInternal();              // 真正的重活，编辑器下个 tick 执行
    // 编译竞态守卫推迟时必须 _已排队 = true 再经update调度（保持排队态）
}
```

- 工具入口内部先写 `Debug.Log("[标记] START")`，结束写 `[标记] RESULT OK|FAIL ...`——判建成只认日志标记
- 辅助：编辑器全局偏好已写 `InteractionMode=Custom 30fps`（Preferences > General），后台编辑器保持 30 tick/s——update 触发即时；改回 Default 也不影响可用性只影响触发速度

### 2. 等待侧：后台轮询（基线计数法）

Schedule 调用返回后**立刻**转 PowerShell 后台轮询，**构建期间零桥调用**：

```powershell
# run_shell_command + run_in_background=true
$log = "$env:USERPROFILE\AppData\Local\Tuanjie\Editor\Editor.log"
$base = (Select-String -Path $log -Pattern "\[标记\] RESULT").Count   # 基线计数
$deadline = (Get-Date).AddMinutes(8)
while ((Get-Date) -lt $deadline) {
    Start-Sleep -Seconds 15
    if ((Select-String -Path $log -Pattern "\[标记\] RESULT").Count -gt $base) { break }
}
Select-String -Path $log -Pattern "\[标记\] RESULT" | Select-Object -Last 1
```

完成经 bg_task_done 通知回来，不占对话流。

### 3. 判定纪律

- **建成判据只信日志 RESULT 行**。exe/dll payload 时间戳不更新、Burst 调试目录照常更新，都不能当依据
- 新代码进包验证：源码 mtime → Library/ScriptAssemblies mtime → 构建产物 mtime 时序链；DLL 搜新字段名用 **UTF8**（元数据堆），字符串字面量才用 UTF16
- 每次交付收尾确认产物进程在跑（如桌宠 Get-Process gic）

## 疑似卡死排查（勿急杀进程）

1. `Get-Process tuanjie` 看窗口标题 busy 时长 + CPU 是否仍在涨
2. **Editor.log 最后写入时间 vs 当前时间**——日志仍在推进=活着（编译/ILPP/Burst 冷缓存可 busy 10+ 分钟属正常），等它
3. 日志停止推进 >5 分钟 + CPU 不动 = 真僵尸 → 杀进程重启，磁盘资产无损

桥断连报错（TCP disconnected ×10）≠ 卡死——域重载/构建期间桥拒连是预期噪音，日志推进即可忽略。

## 编辑器/桥异常恢复（编辑器没开/桥死/心跳 stale；2026-09-18 按桥 1.0.85 定稿，2026-09-26 自 CODELY.md 记忆并入）

1. **编辑器没开/桥死**：拉起编辑器（`D:\Tool\2022.3.62t11\Editor\Tuanjie.exe -projectpath 'D:\Tuanjie_editor\gic'`）→ 等心跳出现（**1.0.85 心跳={项目根}\Temp\.com-unity-codely.json**，冷启动约 1~2 分钟）→ `unity_refresh` 重连；心跳仍 stale 用最小化+还原焦点循环（SW_MINIMIZE=6→2s→SW_RESTORE=9+SetForegroundWindow）。
2. **排查顺序**：WMI 验编辑器进程身份（tuanjie.exe 可能是 Tuanjie Hub 启动器，须查 CommandLine 含 `Editor\Tuanjie.exe -projectpath`）→ 查 Temp 心跳新鲜度（netstat 端口 LISTENING 指向死 pid=幽灵端口，以心跳为准）→ unity_refresh；旧 Copy-Item 副本桥接方案已废勿再用。
3. **编辑器启动首次编译的 error CS0006**（@1.0.81 旧包路径）=PackageCache 残留过渡噪声——后段 CompileScripts 干净即无害。
4. **编辑器 License 过期弹窗**：点 Exit 重启自动续期（重启前确认场景 dirty=false）。
5. **exec_runtime_script 结束 Play/域重载后桥推 state=stale + custom_tools_reloaded 属常态**：unity_refresh 重连即可，勿当故障。
6. **编译验证=AI 硬边界**（2026-09-16 拍板）：编辑器没开/桥死不是跳过编译的理由，按本节自行恢复环境完成；编辑器停在 Play Mode 自行 stop 退出再 refresh；全程无需询问用户（运行时/Play 测试仍归用户）。

## 何时可同步直调

预计 <60s 的热缓存快速路径（如刚构建过再构建）可 `BuildImmediate` 同步直调，返回快无风险。**拿不准就一律走 Schedule**。

## 现有 Schedule 入口

- `GIC.Editor.PetSpikeBuildTool.ScheduleBuild()`——桌宠 Windows 构建包
- `GIC.Editor.QuickAPKBuilder.ScheduleReleaseBuild()`——APK 正式发布构建（IL2CPP/ARM64，日志标记 `[QuickBuild] START/RESULT OK|FAIL`）

## SDK 停摆自愈（2026-10-17 落地，勿再手动杀 java 重试）

「Detecting Android SDK」停摆（dl.google.com CDN 间歇坏连接，2026-10-15/17 三例）已由工具自愈，AI 无需再走手动处置链：

- **看门狗**=`QuickBuildWatchdog.cs`（后台线程）：构建期间盯基线外新 java（=sdkmanager，SDK 检测先于 Gradle），冻结判据=存活≥90s 且近 60s CPU 增长<0.5s → 击杀 + P/Invoke 自动点掉引擎「Build failure」模态框（Win32 WM_CLOSE 路线已 e2e 实测可用；**该弹窗标题是英文**，勿按中文匹配）。sdkmanager 正常退出即停监控（防误杀 Gradle 下载期合法低 CPU）。
- **自动重试**=`QuickAPKBuilder.BuildWithAutoRetry`：看门狗击杀导致的失败自动重试（最多 2 次），中间尝试静默、只弹最终结果；菜单同步路径与 Schedule 异步路径共用。调参旋钮=看门狗文件顶部 const（轮询 1.5s/冻结年龄 90s/CPU 窗 60s/上限 0.5s/弹窗等待 120s）。
- 日志新标记：`[QuickBuild] 看门狗: 开始监控/停摆判定→击杀/已自动关闭弹窗/正常结束`、`[QuickBuild] Detecting Android SDK 停摆已被看门狗击杀——自动重试 N/2`。RESULT 判据不变（只认 RESULT OK|FAIL 行）。
- 兜底：若看门狗没接住（如弹窗标题变体未被匹配），手动配方仍有效——杀 java → 点两层弹窗（原生「Build failure」Ok + 工具「构建失败」确定）→ 重触发 ScheduleReleaseBuild。
- 自测配方（复刻冻结指纹）：`java -agentlib:jdwp=transport=dt_socket,server=y,suspend=y,address=127.0.0.1:<冷门端口> DummyMain` = 起动即挂起近零 CPU 的真 java（**端口先 shell 验证可用**——bind 失败 java 秒退，曾误诊为 jdwp 缺库）；e2e 断言=Begin 后 spawn → KilledThisAttempt 于 ~90s 翻真。
