---
name: gic-new-screen
description: GIC 新建 Screen/界面完整工作流。触发条件：一切新增界面/页面/弹窗/窗口的需求——注册表登记、建面板 prefab、编写新 Screen MonoBehaviour（IClosable/入场退场动画/生命周期/音乐状态）、3D 内容界面的场景制特例、界面导航（Open/GoBack/返回上一页/页面跳转）、UIManager 统一栈。触发词：新增界面、新增Screen、新界面、加个界面、加个页面、加个弹窗、做个界面、做个页面、界面跳转、页面跳转、返回上一页、UIManager、Screens、ScreenId、面板、panel、弹层、界面栈。凡"新增一个界面/场景/页面"即激活，不确定时也激活。
---

# GIC 新建 Screen / 界面工作流（P2 面板制，2026-09-12 重写）

导航架构（docs/23）：**UIManager 统一栈**管理一切弹层；**默认载体=prefab 面板**（即时开/关、无场景加载开销、无 GC 尖峰）；3D 内容界面走场景制特例。根场景（Splash/MainHall/Battle）=context 不入栈。

```
GameScene [DontDestroyOnLoad]
├─ UIRoot
│  ├─ Layer_Fullscreen / Layer_Popup / Layer_Toast / Layer_Top   ← 纯 GameObject 容器（无 Canvas）
└─ UIManager（组件：层级根引用 + 弹层栈 + 生命周期调度）
面板实例 = 自带 Canvas（root canvas）挂进对应 Layer 容器，sortingOrder 由 UIManager 按层级带强制（Fullscreen=100+栈深）
```

## Checklist A：新增界面（默认=面板制，纯 UI 一律走这条）

### 1. Screens 注册表登记（Assets/_Scripts/UI/ScreenId.cs）

```csharp
// Screens 类加一行：
public static readonly ScreenId Xxx = ScreenId.Prefab("Xxx", "Prefabs/UIPanels/XxxScreen");
// 若 MainHall/宠物聊天要经 SceneType 地址打开它，需同时在 SceneType.cs 加地址 token + _bySceneName 加映射：
// SceneType.cs:  public static readonly SceneType XxxScreen = new("XxxScreen", LoadSceneMode.Additive);  // 仅作地址 token，无 .unity 文件
// ScreenId.cs:  { SceneType.XxxScreen.SceneName, Xxx },
```

### 2. 建面板 prefab

- **路径固定**：`Assets/Resources/Prefabs/UIPanels/XxxScreen.prefab`（Resources 同步加载，docs/23 D9）
- **结构**（参考模板=SettingsScreen.prefab）：
  ```
  XxxScreenPanel（纯 GameObject 根，零组件——保证子 Canvas 是 root canvas）
  ├─ Canvas（ScreenSpaceOverlay；sortingOrder 会被 UIManager 强制为层级带序，无需手调）
  │  └─ …UI 内容（UI 规范见 §5）
  └─ XxxScreen（ScreenBase 子类对象，序列化引用指向 Canvas 子节点）
  ```
- **静态布局一律在 prefab 里搭**（用户要求便于编辑器调整）；禁止代码 new GameObject 搭 UI
- **粒子特效**：Overlay 不渲染世界空间 ParticleSystem——需要粒子的面板，其 Canvas 用 Screen Space - Camera + 面板自带 UICamera（cullingMask=UI）
- 编辑器搭好后直接在 Project 窗口建 prefab（Create→Prefab），或复制 SettingsScreen.prefab 起步改

### 3. 编写 Screen MonoBehaviour（继承 ScreenBase）

骨架（**生命周期钩子由 UIManager 调度，docs/23 §3.3**）：

```csharp
public partial class XxxScreen : ScreenBase
{
    // 面板必须重写静态身份（场景名寻址对 prefab 实例失效——P2 定则）
    protected override ScreenId Id => Screens.Xxx;

    [Autowired] private SaveManager _saveManager;   // DI 注入照常

    private void Start()
    {
        RegisterClosableSelf();        // ESC/右键关闭（自动进 UIManager 栈序）
        PushMusicVolumeSafe();        // 或 PushMusicStateSafe(clip, MusicType.X, ...)
        // 缓存动画位置 → 设离屏偏移 → StartCoroutine(入场动画)
    }

    public override void Close() => CloseScreen(ExitAnimation);  // 标准关闭模板：防重入+Closing 锁+音乐 pop+退场动画+PopToPrevious

    private IEnumerator ExitAnimation() { /* 只做动画本身，勿再 Pop/GoBack */ }

    protected override void OnDestroy()
    {
        // 本类特有清理（按钮退订/对象池 Clear/C# 事件退订）
        base.OnDestroy();             // 四件套兜底：注销可关闭+PopAll 输入锁+UnsubscribeOwner+音乐 pop
    }

    // ── 池化生命周期（硬性，docs/14 §38）——面板不销毁，Start 只跑一次：
    //    OnInit = 一次性 wiring（监听器/集合/本地化文案/值初始化）
    //    OnShow = 每开一次的动作（音乐 push/入场动画/选中态/值刷新/起始态）+ 接收打开参数
    //    OnPause/OnResume 可选（被遮挡/复栈顶）；可关闭注册由基类每开一次自动处理
    protected override void OnInit() { /* 一次性 wiring（原 Start 的装配部分） */ }
    protected override void OnShow(object args) { /* 每开一次 */ }
}
```

- **池化事实（UIManager 自动）**：面板由预热泵在 MainHall 就绪后逐屏实例化（含渲染态预热），打开=SetActive 复用（首开 ~75ms/重开 ~12ms，无 Instantiate 尖峰帧）；关闭=入池隐藏非销毁。因此 **禁止在 Start 放任何每开一次的逻辑**（池化 Start 只跑一次）——全部按"一次性→OnInit、每开一次→OnShow"分拣；`isClosing` 由基类 RaiseShow 自动复位。
- **动画目标位缓存纪律（docs/14 §39，祈愿按钮全消失实证）**：目标位缓存的**唯一合法执行点=Awake（预热实例化）**；OnShow 只做"消费缓存"（SetPanelsToStartOffset 设偏移）——**严禁在 OnShow 再调 CacheXxxPositions**（此时面板在偏移位，二次缓存会把偏移位污染成目标位=滑动面板永远回不了屏）；所有 CacheXxxPositions 必须带 `_xxxCached` 幂等守卫。迁移 checklist：OnShow 里每个调用逐个问"消费缓存还是生产缓存？"
- **入场动画协程三条纪律**（docs/14 §37 三连陷阱实证）：①**入场起始态必须在 OnShow 重写里设置**（设偏移/alpha=0——Instantiate 帧 OnShow 同步跑、Start 下一帧才跑，prefab 序列化态=完成态，只靠 Start 设偏移=首帧渲染闪现完整界面；注意①的目标位缓存在 Awake 或带守卫，与§39 配合）；②**协程首帧 `yield return null` 再开始计时**——打开帧的 `Time.deltaTime` 会吃到尖峰帧时长（常 >动画时长）→ while 直接跳出=入场瞬完成；③**循环内检查 `isClosing` 提前跳出**——秒开秒关时入场协程被中断，Entering 锁触发泄漏警告（保险丝能兜住但日志噪音应避免）
- **入参**：调用方 `UIManager.Instance.Open(Screens.Xxx, args)`，面板重写 `OnShow(object args)` 接收
- **prefab 结构坑（P3 迁移必遇）**：脚本对象与 Canvas 是面板根下的**兄弟**——`GetComponentInChildren` 从脚本对象起搜**搜不到 Canvas 子树里的组件**（Settings 毛玻璃 fill 全程=0 实证），须从 `transform.parent`（面板根）起搜；**开门节奏=先等 MainHall 退场动画播完再 Open**（场景制同款，勿瞬间开门）
- **毛玻璃双层配方（2026-09-12 用户拍板：变暗瞬时、模糊才有扫入扫出）**：①BackDim=全屏纯色遮罩 Image（承接原 tint 的变暗量，如黑 0.5）——**必须紧贴 BackPanel 之上**（UIBlur shader 输出 alpha=1=Alpha 混合下完全替换其下画面，遮暗层若在模糊层之下会被整个抹掉=画面反而更亮，用户实证）；Canvas 顺序=BackPanel→BackDim→内容面板；随面板直接出现/消失（顺带兜底 fill=0 期间的点击阻断）；②BackPanel=UIBlurCapture 所在层，**tint 归零**（(0,0,0,0)，纯模糊），Image 切 Filled/Vertical/Top/fill=0，入场/退场协程驱动 fillAmount 顶→底扫入、底→顶扫出（时长=淡入动画；UIBlur shader 用屏幕空间 UV，fillAmount 只裁 mesh 不影响采样）。视觉恒等：blur×50%+黑50%（旧 shader 内 lerp）≡ blur 全亮+黑 50% 叠加（新双层，**顺序不可反**）
- **双层配方变体——面板自身即模糊层（Coop 实证 2026-09-13：单层变体被用户打回，要求与 Settings/Backpack 统一）**：多视图面板（联机列表页/房间页）各自的 Image 就是模糊层时，BackDim 落位为**该面板首子节点**（父 Image 先于子渲染，渲染序恒为 模糊→变暗→内容）；每面板 tint 归零 + fill 扫独立驱动；动画代码收集内容元素时**必须按名排除 BackDim/Background**（BackDim 变暗层被当内容滑入滑出=穿帮；Background 背景板静态起落不参与滑入滑出——2026-09-13 用户拍板"背景板不需要入场退场动画"）；全程无 CanvasGroup alpha 淡入淡出——半透明模糊=湿玻璃感，与既有界面观感不符
- **驱动实现已公共化=GlassPanelAnimator 组件（2026-09-13 用户拍板提取并四屏全量换装，勿再手写驱动）**：`UI/GlassPanelAnimator.cs` 唯一承载"模糊 fill 扫入扫出+内容元素分向滑入滑出+可选淡入组+§37②/§39 纪律（Awake 幂等缓存/首帧跳过/退场起始值现场捕获）"。接线：通用模式挂面板根（纯 GameObject 根，Transform 非 RectTransform——组件已做 null 安全回退，勿强转）+显式内容元素条目（rect/方向枚举/偏移）+淡入组；多视图模式挂各视图面板+自动收集（按名排除 BackDim/Background 结构层）+额外元素条目（面板外共享控件）。调用：OnShow `animator.SetEntryOffsets(); StartCoroutine(PlayGlassEnter(animator));`（ScreenBase 包装=Entering 锁+isClosing 守卫）；关闭 `CloseScreen(() => animator.ExitRoutine())`；状态切换编排（旧退→刷新→新进）留在宿主 Screen（参考 CoopScreen.Animation.cs 编排层）；**状态机带切换动画后同态重复刷新必须与动画互斥**——SetRoomState 首行吞掉"同态且切换例程进行中"的刷新（例程句柄在 finally 归 null 作进行中标志），由动画 applyState 在正确时序收口；否则"网络回调+直调"双触达（docs/14 §44）会直刷 SetActive+复位半途动画=退场腰斩+新页闪现重扫。**Wish 模式**=模糊层留空的纯滑动+整组淡入（淡入组入场淡入=True、退场传系数 1 保持 0.2s 等时长，角色面板 FadeOut 等特有表现留在编排层）。**动画体裁分界**：MainHall 按钮交错飞入（stagger 编排：逐按钮延迟+绝对屏外起点+逆序退场+开门编排联动）与 Map（相机缩放回落+UI 淡出+3D 遮罩淡入双路）为**不同体裁不并入**本组件——同体裁出现第二例时再提取 Stagger/Fade 系组件
- EventBus 订阅直接 `EventBusHub.Instance.Subscribe(handler, this)`（owner 登记，OnDestroy 兜底退订——池化面板不销毁，订阅随 OnInit 一次即可）
- **面板大图背景视差=BackgroundParallaxUI（UI/BackgroundParallaxUI.cs，2026-09-13 Coop 实证：用户要求列表页背景与大厅同款视差）**：大厅 BackgroundParallax3D 的 Canvas 版同义（强度1/平滑0.15/边界钳制，鼠标反向缓动，公式逐项对齐），挂在大图 Image 上，图须大于根画布（行程=半差值）。**双层写入者分离铁律**：视差组件每帧写 anchoredPosition，若该图同时在 GlassPanelAnimator 滑动组里必然互写打架——须用外层 wrapper（动画器滑动目标）包内层图（视差驱动）分离写入者。**Coop 列表页 Background/BackgroundImage 现状（2026-09-13 拍板）**：背景板已按名排除滑动组=静态起落，wrapper 仅作分层容器保留——新面板背景板默认同样排除（背景板不滑动，内容滑入滑出在静态背景上进行）

### 4. MainHall 入口接线

```csharp
// MainHallScreen 按钮回调（SceneType 地址自动解析面板分支，无需改 ExitToSceneAsync）：
private void OnXxxButtonClick() => ExitToSceneAsync(SceneType.XxxScreen);
// 面板分支行为：UIManager.Open 即时实例化 + 按钮退场交错动画并行；面板关闭经 OnGoBackEvent 自动复位按钮
```

### 5. UI 规范（硬性，沿用）

- **文本**：全部 TextCombiner，禁止 `tmp.text =` 直赋（语言切换不刷新）；TMP_InputField placeholder 例外
- **Inspector 字段**：中文 [SerializeField] 名称 / [InspectorName] 标签 + [Header] 分组
- **入场动画**：偏移设置放 Awake/Start（布局完成后），协程里 `WaitForEndOfFrame` 或等两帧再取目标位置（Canvas.ForceUpdateCanvases 配合）
- **全屏排版=比例锚点**：子节点 y 比例锚点（anchorMin.y=anchorMax.y=从底百分比+anchoredPosition=0），不用固定 px（Canvas 宽恒 2560、高随视口，固定 px 漂 2~3%）；对齐参考图=像素扫描块区间（非白像素按行分段）反推位置，识图百分比仅作参考
- **滚动区边缘渐隐**：滚动列表底色为单一面板色时，prefab 滚动区（ScrollRect 同物体）挂 `UIScrollFade` 组件（渐隐色=面板底色，参数 Inspector 单源）；底色为照片/模糊背景/半透明 tint 的滚动区不挂（规则真源=docs/20 §2、机制=docs/17 §5.5）
- **按钮软阴影**：屏内按钮一律挂 `BoxShadow` 组件（2026-10-11 决策六十二，仿网页 CSS box-shadow 的 mesh 级软影：零素材零新增 draw call、自动跟随任意 sprite 形状；浓度语义=阴影颜色.a=屏幕感知峰值，默认黑 0.22/偏移 (0,−2.5)/模糊 4/层数 8）；**嵌套实例一律挂源 prefab 勿挂实例**（防覆写残留+双重阴影）；禁用 Graphic（射线板）不渲染阴影、Mask 内层会被裁剪——挂常显外层（规则真源=docs/20 §2、机制=docs/17 §5.5/决策六十二）
- **标签页/单选按钮组（SelectButton+SelectionGroup）**：初始选中归 OnShow `SetCategory(isInit:true)`+SyncEvent 单源，prefab 里**严禁任何按钮勾「初始选中」**——激活期（预热两帧窗口/每次 SetActive(true) 的 OnEnable 瀑布）自选会触发全链事件、遗留逐帧回写的滑线/动画协程覆盖 OnShow 的对位；OnShow 对位/复位 snap 前必须杀同目标在途协程+`LayoutRebuilder.ForceRebuildLayoutImmediate`（预热未跑的冷打开布局未就绪）。全案=docs/14 §148（背包标签线首开停行尾实证）
- **运行时程序化建件依赖布局 rect**（按格/按行生成子物体的预览、网格类）：激活帧（面板 SetActive 同帧的 Refresh/回调链）读 parent rect 不可信——布局未跑时按「等布局就绪再建」的构建链协程（就绪当帧同步建=无 yield 首段），并配**缺失自愈判据**（该建件为空即重进构建链，勿只认 mapChanged/首次标志，否则一次冷帧失败被永久固化）；「动画接管初始态」（创建即 scale 0/alpha 0）的建件严禁无兜底早退=静默缺失零痕迹。全案=docs/14 §153（房间地图预览只显出生点实证）

## Checklist B：3D 内容界面特例（场景制，Map 同款）

仅当界面含相机级内容（3D 相机/瓦片地图/SpriteRenderer 世界体）时用场景制：

1. `SceneType.cs` 加 `SceneType XxxScreen = new("XxxScreen", LoadSceneMode.Additive)` + Screens 注册 `ScreenId.Overlay("Xxx", SceneType.XxxScreen)` + `_bySceneName` 映射
2. 建 .unity 场景（**勿用 unity_scene save 工具**——会存错路径/扩展名；用 execute_csharp_script 走 `EditorSceneManager.NewScene`+`SaveScene`，路径 `Assets/Scenes/`）
3. **加入 Build Settings**（被 LoadSceneAsync 加载的场景必须在 build list，否则真机黑屏）
4. Screen 继承 ScreenBase、**不重写 Id**（场景名自动解析）；注册/出栈全自动（OnEnable/OnDisable）
5. 关闭照走 `CloseScreen(exitAnimation)` 模板（收尾=UIManager.PopToPrevious：卸载场景+恢复激活+资源清理+OnGoBackEvent）

## 导航 API 速查（docs/23 §3.4-3.5）

| API | 语义 |
|-----|------|
| `UIManager.Instance.Open(Screens.X, args)` | 打开弹层（面板=即时实例化；场景制=场景加载） |
| `UIManager.Instance.GoBack()` | 返回意图：关栈顶弹层（走各 Screen.Close 语义；Coop 房内=离房不弹层） |
| `UIManager.Instance.PopToPrevious(unit)` | 弹出原语（模板/离房/宠物桥内部用，勿业务直调） |
| `UIManager.Instance.IsOpen(Screens.X)` | 已开查询 |
| `UIManager.Instance.StackCount / TopSceneName` | 栈状态（断言/宠物桥用） |

**已删 API（勿再调用）**：`GameScene.Instance.GoBack()`、`HasPreviousScene()`、`ClearHistory()`；`SceneType.Load()` 仅根场景转换（Splash/MainHall/Battle）可用，弹层一律走 UIManager。

## 音频 API 速查（AudioManager，Instance 单例）

| API | 用途 |
|-----|------|
| `PushMusicVolume()` / `PopMusicVolume()` | 弹层压低/恢复大厅 BGM（经 ScreenBase Safe 系列） |
| `PushMusicState(clip, MusicType.X, loop, fadeIn)` / `PopMusicState()` | 整曲切换（祈愿等专属 BGM） |
| `PlaySFX(clip)` / `PlaySFXOneShot(clip)` / `PlayVoice(UnitName, clip)` | 音效/语音 |

音乐 push/pop 由 ScreenBase Safe 系列统一管理（Close/OnDestroy 双路径幂等兜底），勿直调 AudioManager Push/Pop 绕过标志位。

## 起步参考

新面板复制改：**SettingsScreen.prefab**（首个面板化界面）；3D 场景制参考 MapScreen。Wish/Backpack/Coop 迁移前的场景制实现仍可读（P3 逐屏翻转）。
