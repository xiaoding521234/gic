---
name: gic-eventbus
description: GIC 事件系统（EventBusHub + LocalEventBus + NetworkEventBus）使用规范。触发条件：一切事件/通知/广播/监听/消息类需求——新增事件类、订阅/退订事件、网络同步事件（联机）、跨系统通知/广播/监听、事件不触发/不处理/收不到排查、Immediate 语义、owner 登记退订。触发词：事件、EventBus、EventBusHub、BaseEvent、IEventHandler、Subscribe、Unsubscribe、Send、Publish、Immediate、OnlyHost、EventType、EventSource、网络事件、事件锁、通知、广播、监听、收到消息、回调不触发、消息同步、联机同步、发个通知。不确定时也激活。
---

# GIC 事件系统规范

代码：`Framework/EventBus/`（EventBusHub 门面 + LocalEventBus 队列 + NetworkEventBus Mirror 同步 + NetworkEventRegistry）。事件类在 `Data/Event/`，全部继承 `Data.BaseEvent`。

**定位**：EventBus 只用于 **UI 通知 / 网络同步** 层。战斗逻辑不走 EventBus（Host 权威串行、行动即时结算；联机战斗流走 BattleNetMessage 专线）。

## BaseEvent 公共字段

```csharp
public string SourcePlayerID = PlayerID.Unknown;
public bool Active = true;
public EventType Type = EventType.Local;   // Local / All / OnlyHost / None
public bool IgnoreAnimationLock = false;
public bool Immediate = false;
[NonSerialized] public EventSource Source = EventSource.Local;  // Local / Network
```

## API 速查（EventBusHub 单例门面）

| API | 用途 |
|-----|------|
| `EventBusHub.Instance.Send(evt)` | 发布——按 evt.Type 自动路由本地/网络 |
| `EventBusHub.Instance.SendImmediate(evt)` | 本地立即执行（Immediate=true 跳过队列） |
| `EventBusHub.Instance.SendToPlayer(id, evt)` / `SendToPlayers(ids, evt)` | 定向发送 |
| `EventBusHub.Instance.Subscribe<T>(handler, owner)` | **带 owner 登记订阅（推荐）** |
| `EventBusHub.Instance.UnsubscribeOwner(owner)` | 一行退订该 owner 全部订阅（返回移除数） |
| `EventBusHub.Instance.Subscribe<T>(handler)` | 无 owner 订阅（须手工 Unsubscribe 配对） |

## 订阅标准写法（Screen/MonoBehaviour）

```csharp
// 字段持有 handler（CanHandle 里判 activeInHierarchy 防已销毁回调）
private MyEventHandler _handler;
_handler = new MyEventHandler(this);
EventBusHub.Instance.Subscribe(_handler, this);   // owner = this

// handler 实现模式
private class MyEventHandler : IEventHandler<OnSomethingEvent>
{
    private readonly MyScreen _screen;
    public MyEventHandler(MyScreen s) => _screen = s;
    public bool CanHandle(OnSomethingEvent evt) => _screen != null && _screen.gameObject.activeInHierarchy;
    public void Handle(OnSomethingEvent evt) => _screen.DoSomething(evt);
}
```

- 继承 **ScreenBase** 的 Screen：OnDestroy 已自动 `UnsubscribeOwner(this)`，无需手写退订
- 纯 C# Manager：Cleanup 里调 `UnsubscribeOwner(this)`
- **网络 Handler 常驻订阅不退订**（CanHandle 用 `NetworkServer.active` / `Source == EventSource.Network` 守卫，断线天然空转）——曾因断线时误退订导致重连名册失联（P6 教训）

## 新增事件类 checklist

1. `Data/Event/` 建 XXEvent.cs 继承 BaseEvent，带业务字段
2. Type 按路由选：`Local`（纯本地 UI 通知）/ `All`（广播全员）/ `OnlyHost`（客户端→Host 请求）
3. **客户端→Host 的请求类事件必须 `Immediate = true`**（构造函数里设）——Host 模式下 SendToHost → ReceiveNetworkEvent 入队依赖 FixedUpdate.Tick 逐帧处理，实测 CoopScreen 场景队列不被消费会丢事件；Immediate 走 ExecuteImmediate 同步执行
4. 订阅方按上文标准写法 + owner

## 执行语义

- 默认（Immediate=false）：事件进 LocalEventBus 队列，FixedUpdate.Tick 逐帧派发
- Immediate=true：Send 时同步执行（跳过队列）
- 事件锁（SetLockState/ReleaseLock）：AnimationLock 期间非 IgnoreAnimationLock 事件排队等待——转场/动画期防串台的机制，一般不手动动

## 排查

| 症状 | 根因 |
|------|------|
| Host 收不到客户端请求 | 请求事件没设 Immediate=true |
| 场景切换后回调 NRE | CanHandle 没判 activeInHierarchy / 未退订 |
| 重连后事件全丢 | 断线时误调 UnsubscribeOwner（Handler 应常驻） |
| 事件发了没反应 | evt.Type 路由错（Local 事件不进网络）/ Active=false / 无订阅者 |
