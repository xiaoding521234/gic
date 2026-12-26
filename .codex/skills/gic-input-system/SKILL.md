---
name: gic-input-system
description: GIC 输入系统（InputLock 输入锁 + IClosable 可关闭 UI 栈 + 按键绑定重绑定）开发规范。触发条件：一切输入/按键/交互失灵类需求——新增/修改 Screen 或弹窗（ESC 关闭、入场/退场动画、输入锁）、"按了没反应/点不动/输入被吞/输入冻结"类排查、ESC 关不掉、新增可绑定按键动作（KeyAction）、使用 InputLocks.Push/Pop、锁泄漏、按键重绑定 UI、快捷键设置、按键名本地化。触发词：输入锁、InputLock、InputLocks、锁泄漏、输入冻结、按ESC没反应、CloseUI、IClosable、可关闭、RegisterClosable、KeyAction、按键绑定、重绑定、快捷键设置、新增界面、新增Screen、入场动画、退场动画、点了没反应、按了没反应、点不动、按键没反应、没反应、返回键、点外面关闭、输入被吞。不确定时也激活。
---

# GIC 输入系统开发规范

完整设计文档：`docs/15-输入系统.md`（总览 / 锁模型 / 扩展指南 / 历史 bug 存档）。本 skill 是操作速查，细节以文档为准。

## 核心架构（三件套，都在 Assets/_Scripts/Framework/）

- **InputManager**（[Component] 纯 C#，DI 获取）：Update 轮询绑定表 → `OnActionTriggered` 事件 + 内置动作注册表
- **InputLocks**（静态门面）+ **InputLockReason**（原因常量）：输入锁
- **IClosable**：可关闭 UI 栈（CloseTopUI 无 GoBack fallback、无 CanClose）

## 输入锁铁律（违反 = 输入永久冻结或误删别人的锁）

锁是 `List<(owner, reason)>`，**不是栈**。调用方式：

```csharp
InputLocks.Push(this, InputLockReason.Entering);   // 同 (owner,reason) 自动去重，重入安全
InputLocks.Pop(this, InputLockReason.Entering);    // 幂等，按 (owner,reason) 移除，可重复调用
InputLocks.PopAll(this);                           // OnDestroy 兜底（清到泄漏锁会 LogWarning）
```

1. **禁止裸字符串 reason** — 一律用 `InputLockReason.*` 常量；新场景需新原因时在 InputLocks.cs 加常量
2. **Push 放在守卫检查之后** — 方法开头有早退 return（扣费失败等）时，push 必须在早退路径之后，否则早退泄漏锁（WishDrawController 原石不足 bug 的教训）
3. **协程末尾 Pop，中断处也要 Pop** — StopCoroutine/场景卸载不会执行协程后半段；Pop 幂等所以宁多勿漏
4. **每个持锁 MonoBehaviour 的 OnDestroy 必须有 `InputLocks.PopAll(this)`** — 最后一道保险
5. **锁只应拦截"动作派发"，不要拿它当状态查询** — 查"是否在场景切换"用 `HasInputLock(InputLockReason.SceneTransition)`，不是 `IsInputLocked`（后者会被任何锁误触发）
6. 控制台出现 `[InputLock] 释放泄漏锁: Reason(OwnerType)` 警告 = 配对 bug，按 Owner 定位修复

## 新增可关闭 Screen / 弹窗 checklist

1. 实现 `IClosable`，`Close()` 入口 `if (isClosing) return; isClosing = true;` 防重入
2. `Start()` → `RegisterClosable(this)`；`OnDestroy()` → `UnregisterClosable(this)` + `InputLocks.PopAll(this)`
3. 入场动画协程：开头 `Push(this, InputLockReason.Entering)`，末尾 Pop
4. Close 流程：push `Closing` → 退场动画协程末尾 Pop → `GameScene.Instance.GoBack()`
5. 无退场动画的关闭路径**不要 push Closing**（转场已由 GameScene 的 SceneTransition 锁覆盖，push 了没人 pop 就是泄漏）
6. **prefab 化件的按钮 onClick 必须在运行时注册层（Show/Init/Bind）AddListener 重接**——结构烘焙不携带事件（2026-10-08 退出确认弹窗死链实锤：prefab m_OnClick 持久调用空+运行时无补接=点按钮无反应，全案 docs/14 §134；排查口诀=目标实例 IsOpen/active + onClick 监听数 + RaycastAll 首命中归属，一发定位，勿先怀疑 InputLock）

## 新增可绑定按键动作 checklist

1. `KeyAction.cs` 加枚举值（注释写用途）
2. `InputManager.DefaultBindings` 加默认键（主键/副键各一）
3. 需要内置处理时：`RegisterBuiltinHandler(KeyAction.X, handler)` 注册（不要在 Update 派发循环加 if）
4. 外部订阅用 `OnActionTriggered` 事件，OnDestroy 注销
5. UIText 表加动作显示名 key（5 语言，见 gic-localization skill 的脚本直改路径）
6. SettingsScreen 场景加 `KeyBindingSettingItem` 行（场景里静态预设，不代码生成；标签 TextCombiner 组合「动作名 - 主键/副键」）
7. 特殊按键名显示：`KeyBindingSettingItem.GetKeyNameTableKey` 加映射 + UIText 加 `KeyName_*` 条目；普通键自动回退枚举名

## KeyBindingSettingItem 已踩坑（改它之前必读）

- 点击按钮后必须 `EventSystem.current.SetSelectedGameObject(null)`，否则 Space/Enter 被 EventSystem 当 Submit 重复触发
- `_skipFrame` 跳过启动点击帧；`InputManager.EndRebind()` 自带跳一帧防误触
- 监听循环必须 `Input.anyKeyDown` 前置门 + static `KeyCode[]` 缓存（每帧 Enum.GetValues 分配 350 元素数组）
- 所有按键（含鼠标）统一可绑定，取消方式 = 再次点击同一按钮；抢占监听走 `OnRebindCancelled` 事件
- 绑定持久化在 `PlayerSaveData.keyBindings`，RebindKey 内部自动 SaveGame

## 排查输入冻结

1. 控制台搜 `[InputLock]` — 泄漏锁被 PopAll 清理时会留下 Owner 线索
2. 用 `InputManager.GetActiveLocksDescription()`（临时日志）列出全部活跃锁：`"Entering(SettingsScreen), SceneTransition(GameScene)"`
3. 常见根因：早退路径漏 pop / 协程被中断 / 无动画关闭路径 push 后无人 pop

## UGUI 事件机制陷阱（「点了没反应」族，2026-09-18 战斗 HUD 三案实证）

1. **Toggle 与 Button 不能同物体共存**（UGUI 单 Selectable 限制，AddComponent 必炸 NRE）——需非 Selectable 点击转发件（`IPointerClickHandler`，先例=BattleHud.SkillClickForwarder）；
2. **IPointerClickHandler 不受 `Toggle.interactable` 拦截**（UGUI 对同物体全部兼容 handler 执行）——置灰防线必须收口在处理端自查（docs/14 §63②）；
3. **`Input.GetMouseButtonDown`=按下帧判定 vs UGUI `PointerClick`=抬起帧派发**——自带"点外关闭"类逻辑与按钮点击同帧竞态会抢跑（「再点进不了瞄准/点了又弹回」指纹）；判定原则=同一交互目标被两个系统响应必须一方显式让位，勿依赖帧内执行顺序（docs/14 §64b；战斗侧完整 checklist=gic-battle-hud skill）；
4. **KeyAction 快捷键与 UGUI 共存防 Submit 双触发**（2026-09-26 战斗空格快捷键实证）：EventSystem 选中件把 Space/Enter 当 Submit 重发 onClick——快捷键消费场景若无键盘导航需求，Update 每帧 `EventSystem.current.SetSelectedGameObject(null)`（有选中才清，先例=BattleHud.Update）；场景化快捷键优先复用 KeyAction.Confirm 等既有动作订阅 OnActionTriggered（绑定/设置页/本地化零新增，先例=战斗完成选择快捷键），勿新开裸 Input.GetKeyDown 轮询。
