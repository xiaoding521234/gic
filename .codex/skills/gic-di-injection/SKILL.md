---
name: gic-di-injection
description: GIC DI 容器（Wargame/ApplicationContext）注入模式选择规范。触发条件：任何新增类/Manager/MonoBehaviour/Service 需要获取依赖（UnitConfig/SaveManager/AudioManager/AssetCache 等）、任何"拿不到 Manager/字段为 null/实例找不到"类问题、写 [Component]/[Autowired]/[PostConstruct]、跨场景或全局访问某管理器、Manager 初始化不执行、场景未激活物体注入失效。触发词：DI、注入、Autowired、Component、PostConstruct、Wargame、Context、Inject、Bean、Configuration、依赖、单例、获取 Manager、拿不到、为 null、引用为空、找不到实例、全局访问、跨场景访问、在哪里初始化、怎么获取、怎么拿到。不确定时也激活。
---

# GIC DI 注入模式规范

代码：`Framework/DI/`（Attributes.cs + ApplicationContext.cs）。Spring Boot 风格 IoC：`[Component]`≈@Component，`[Autowired]`≈@Autowired，`[Configuration]+[Bean]`≈@Configuration+@Bean，`[PostConstruct]`≈@PostConstruct。容器 = `Wargame.Instance.Context`（GameScene 是组合根，Wargame.Init 按依赖顺序 Register）。

**红线**：`Wargame.Instance.XxxManager` 直达式访问禁止（P3 已全仓清零）；新代码一律注入。

## 新类注入模式速查（按场景选）

| 场景 | 模式 | 示例 |
|------|------|------|
| 纯 C# 类（Manager/Service/Controller） | ①构造注入：`[Component]` + 构造函数参数，Wargame.Init 里 Register（按依赖顺序） | `new SaveManager(unitConfig, itemConfig)` |
| 场景常驻 MonoBehaviour（AudioManager/EventBusHub 同款） | ②懒注入：`[Autowired]` 字段 + 属性 getter 里 `if(null) Wargame.Instance?.Context?.Inject(this)` | 与 GameScene.Awake 顺序无保证时必须用 |
| 运行时实例化 prefab（Card/PopupDialog） | ③Awake 注入 + 使用点幂等补注入 | Awake 里 `Wargame.Instance?.Context?.Inject(this)` |
| 弹层 Screen | 继承 ScreenBase（Awake 已注入），子类重写须 `protected override + base.Awake()` | 见 gic-new-screen skill |
| **场景保存为未激活**的 MonoBehaviour | 懒注入（同②）——**Awake 不运行，激活前字段全是 null** | 祈愿面板 CharacterPanelController 教训 |
| 配置数据对象 | 静态入口：`CardConfigResolver.Instance` | ConfigManager.Init 注册 |
| 静态门面 | 后端注册制（InputLocks→InputManager 注册） | 门面不持容器引用 |

- `[Configuration]` 类的 `[Bean]` 方法产出复杂 Bean（如 ConfigManager 加载的配置）
- partial class：注入字段放 partial 文件，注入调用放主文件 Awake
- 基类 private `[Autowired]` 字段已支持（Inject 沿 BaseType 链 DeclaredOnly 扫描，P7 修复）

## Manager 生命周期陷阱（必读）

- **`IWargameManager.Start()` 从未被调用**——Wargame.Start() 只调 `Context.PostConstruct()`。Manager 初始化逻辑必须放 `[PostConstruct] public void Init()`，Start() 留空
- `[PostConstruct]` 方法须无参无返回值；执行时机=全部 Bean 注册并注入完成后
- 注册顺序=构造依赖顺序（PlayerManager→RoomManager 这类单向依赖，被依赖者先注册）

## 排查

| 症状 | 根因 |
|------|------|
| 注入字段 null（未激活物体） | Awake 未运行 → 改懒注入属性 |
| Manager.Init 没执行 | 用了 Start() → 改 [PostConstruct] |
| 基类注入字段 null | 旧版容器不扫基类（已修复，确认 ApplicationContext.GetAutowiredFields 走 BaseType 链） |
| 新 Manager 拿不到依赖 | Wargame.Init 里没 Register 或顺序错 |
