# 技术陷阱与 Bug 修复记录

> **定位**：症状 → 根因 → 规范的可检索事故库。分流：操作工作流 → skill、技术陷阱 → 本文、设计决策 → 各设计文档、通用规则 → docs/20。
>
> **编号规则**：`## 数字.` 节号 = 永久 ID——代码注释、docs/13/15/19/20、skill、项目记忆均按节号引用，**永不重排、永不复用**。正文按主题分组物理排列，分组标题字母序 ≠ 节号序；新增陷阱取当前最大节号 +1，插入所属分组末尾。
>
> **条目结构**：现象 / 根因 / 修复与规范；与 skill 分工=操作流程在 skill，本文记陷阱本体与规范。

## 分类索引

| 分组 | 节 |
|------|-----|
| A · UI 与 UGUI（粒子 / 九切片 / 程序化 UI / 设置页 / 面板化 / 拖拽 / 点击） | §2 §4 §14（14.2–14.4）§22 §26 §27 §37 §38 §39–§50 §54 §62–§65 §70 §75 §82 §84 §85 §87 §88 §96 §97 §103 §127–§130 §132 |
| B · 文本 · TMP · 本地化 · DI | §5 §6 §18 §48 §72 §83 |
| C · 音频 | §10 §11 §53 |
| D · 渲染 · Shader · 大地图图形 | §8 §13 §89 §92–§95 §98 §108 §109 §111 §112 §123 |
| E · 网络与异步回调 | §15 §19 |
| F · 构建与平台差异（编辑器 vs 真机 / PC vs 移动） | §1 §3 §20 §21 §12 §51 §52 §99 |
| G · 编辑器工具与资产管线 | §7 §9 §23 §24 §25 §49 §55–§61 §66–§68 §71 §73 §74 §90 §91 §100–§102 §104 §113 §118–§122 §124 §179 |
| H · 桌宠 · Win32 · 双进程 | §16a §16 §17 §36 |
| I · 战斗系统判定与 AI（2026-09-21 起新增，未归位） | §69 §76–§81 §86 §105–§107 §110 §114–§117 §125 §126 §131 |

## 症状速查

| 症状 | 节 |
|------|-----|
| 编辑器正常，导出/真机才异常 | §1 §3.1 §6.3 §20 §21 §51 §52 |
| UI 元素不可见（文字正常） | §14.2 §2.2 §127 §130 |
| 图片/画面被拉伸变形、压扁 | §21 §26 §14.2 §92 |
| 点了没反应 / 选项假死 | §22 §2.2 §27 §54 §64 §65 §82 §86 §87 §103 §128② |
| 音乐断头 / 永久静音 / 某区域偏小 | §10 §11 §53 |
| NRE 刷屏 | §14.3 §14.4 §16a §6.1 §49 §71 |
| 编辑器卡死 / 导入极慢 | §9 §8.2③ §90 |
| Shader 解析报错（引号/中文） | §13 §122 |
| 场景 git diff 出现锚点类序列化噪声 | §23 |
| 设置里有值但运行时读不到 | §16 §16a §74 §101 §104 |
| 多方共用回调互相顶掉 | §19 |
| 按钮全消失 / 面板幽灵 | §39 §50 |
| 拖拽松手误触点击 / 拖拽布局坍缩 | §103 §129 |
| Mask 下全部子级隐形 | §127 |
| 自定义 shader 材质渲染不上屏 | §130 |
| 编译炸（插值字符串/匿名委托） | §48 §51 |
| 构建被静默吃掉 / 包版本剔包 | §52 §99 |
| 肌肉动画零驱动 / 身体不动 | §58–§61 §68 |
| humanMotion / Avatar / 数据自检全绿，画面仍倒立、木桩或拉伸 | §179 |
| 投射物/命中判定异常 | §69 §76 §80 §86 §106 §107 |
| AI 移动偏航 / 驻位早退 | §110 §114 §116 |
| 冻结/霜化视觉异常 | §108 §109 §111 §112 |
| 双指缩放失效 | §117 |
| 编辑器预览与运行时错位 | §118 §120 §122 |
| 首用黑屏（视频解码器） | §121 |
| 透明排序幻觉（renderQueue） | §123 |
| 协程钉 Y 轴漂移 | §126 |

## A. UI 与 UGUI（粒子 / 九切片 / 程序化 UI / 设置页）

## 2. Unity UI 技术陷阱

### 2.1 自定义 Shader 特效应使用 Graphic 子类而非 Image

Image 组件要求 shader 必须有 `_MainTex` 属性（否则报 warning），且需要 Sprite 才能生成 mesh；在 Mask/Stencil 环境下还有额外的参数注入问题。

**正确做法**：创建 `class XxxGraphic : Graphic` + `OnPopulateMesh` 直接生成 quad，基类自动处理 stencil 注入，彻底绕过这些问题。

### 2.2 Toggle transition=Fade 会控制 CanvasGroup.alpha

Toggle 组件的 `transition=Fade` 会控制 `CanvasGroup.alpha`，即使手动设 `alpha=1` 也会被 Toggle 覆盖为 0（当 `toggle.isOn=false` 时）。

- `toggle.interactable=false` **不能**阻止此行为
- 必须 `toggle.enabled=false` 才能完全禁用 Toggle 对 CanvasGroup.alpha 的控制

**正确做法**：任何不需要 Toggle 交互的对象用 `toggle.enabled=false` 而非 `toggle.interactable=false`。

---

## 4. ParticleSystem 技术陷阱

### 4.1 Canvas 中渲染需要 Screen Space Camera 模式

ParticleSystem 在 UGUI Canvas 中渲染需要 **Screen Space Camera** 模式。Screen Space Overlay 不经过任何相机，ParticleSystem 无法渲染。

**配置步骤**：
1. 创建 UICamera（Orthographic, cullingMask=UI layer）
2. `Canvas.renderMode = ScreenSpaceCamera`
3. 用子 Canvas + `overrideSorting` 做分层排序

### 4.2 prewarm=true 不在手动 Play() 时生效

`prewarm=true` 只在 `playOnAwake=true` 自动播放时生效，手动 `Play()` 不触发 prewarm。

**正确做法**（代码控制启停 + 初始预填充）：
```csharp
ps.Clear(true);
ps.Simulate(ps.main.duration, true, true);
ps.Play(true);
```

### 4.3 小尺寸粒子纹理不要用 DXT5 压缩

小尺寸粒子纹理（如 64×64）用 DXT5 压缩时 alpha 通道精度太低，导致径向渐变退化为方块。

**正确设置**：`TextureImporterCompression.Uncompressed`（RGBA32）+ `alphaIsTransparency=true` + `mipmapEnabled=false` + `FilterMode.Bilinear` + `WrapMode.Clamp`。

### 4.4 main.startColor 只影响新粒子

`main.startColor` 只影响后续发射的新粒子，已存活粒子颜色不变。切换颜色时需用 `GetParticles`/`SetParticles` 遍历修改存活粒子的 `startColor`。

```csharp
ParticleSystem.Particle[] buffer = new ParticleSystem.Particle[128]; // 预分配复用避免 GC
int count = ps.GetParticles(buffer);
for (int i = 0; i < count; i++)
    buffer[i].startColor = newColor;
ps.SetParticles(buffer, count);
```

### 4.5 Velocity over Lifetime 三轴 curve mode 必须一致

X/Y/Z 三轴 curve mode 必须一致（同为 Constant 或同为 TwoConstants），否则报错 "Particle Velocity curves must all be in the same mode"。Z 轴不用也要设成相同 mode（如 `TwoConstants(0,0)`）。

### 4.6 最终渲染 alpha 是相乘关系

最终渲染 alpha = `main.startColor.a × colorOverLifetime.gradient.a`。两者相乘而非取其一。

例如设 `startColor.a=0.15` 且 gradient 中段 `a=0.15` 时，实际 alpha 仅 `0.0225`。

**规则**：透明度只在一处控制——
- 要么 startColor 控制固定透明度 + gradient 中段=1.0 做淡入淡出
- 要么 gradient 控制全程 + startColor.a=1.0
- 不要两处都设小值

### 4.7 Tuanjie 引擎 ParticleSystem API 差异

1. `startColor.mode` 用 `ParticleSystemGradientMode.Color`（不是 `ParticleSystemCurveMode.Color`）
2. `NoiseModule` 没有 `dampen` 属性（编译报 CS1061）
3. `noise.strength` 需通过 `.constant` 访问

---

## 14. 程序化 UI 锚点双陷阱（派蒙聊天气泡错位，2026-08-29）

### 现象
聊天输入条正确挂在派蒙模型脚底下方，回复气泡却出现在"派蒙右上方非常远"处。

### 根因（两个叠加）
1. **程序化新建 RectTransform 默认锚=画布中心**：`new GameObject("X", typeof(RectTransform))` 后不设 anchorMin/anchorMax，默认值是 (0.5,0.5) 中心锚——而代码按"左下原点画布绝对坐标"写 `anchoredPosition`（锚点提供器返回的世界投影就是这套坐标），中心锚下实际位置=画布中心+anchoredPosition，系统性偏移 **(+半屏宽, +半屏高)**，正好把气泡推到右上远处。同文件里输入条显式设了左下锚所以正常——一个设了一个没设，肉眼直接对比出差异。
2. **找本体骨 不过滤 MMD 兜底模型**：`PetHostBase.找本体骨` 只排除影子壳（_DropShadow/MMD_DropShadow），不过滤禁用留存的 MMD 兜底模型（Paimon_arm，日文骨名系）。查 `"頭"` 命中的是**不动的 MMD 头骨**而非 GI 本体（Bip001 系）——气泡锚点追踪错误目标。

### 规范
- 程序化建 UI 元素（气泡/输入条/图标等）必须在创建后**显式设 anchorMin=anchorMax**（本项目约定=左下锚 (0,0)，anchoredPosition 即画布绝对坐标），再设 pivot——绝不信默认锚。同批创建的元素锚约定必须一致，否则跟随逻辑混用两套坐标系。
- 按骨名找骨（找本体骨/transform.Find）先确认骨名属于**当前激活模型**的命名系：GI 官方模型=Bip001 系（骨盆 Bip001 Pelvis/头 Bip001 Head），MMD=日文系（全ての親/頭）；PetLookAtController 的头骨名走 Inspector 序列化值按模型切换配置，新代码找骨照此办理，勿硬编码另一个模型的骨名。

### 14.2 九切片素材结构审计（同日二测："能看见文字，但看不见 UI 本身"）
贴图层面第三因：**"九切片"素材实为整图+透明边距**。pet_chat_bubble_9slice.png 不透明 bbox 上下各留 66px/左右 48px 透明，按 border=56 切 3×3 后**四角+上下边条全是透明像素**（仅中心 82% 不透明）；而输入条高 56、气泡最小高 72 都 < 上下 border 和 112 → Sliced 中心行被压成零/负高 → 整个 UI 只画透明像素=不可见（TMP 文字是独立子物体不受影响）。修复=程序化生成规范九切片（128×128 纯白圆角矩形 border=24，白底供 Image.color 染色，角 78%/边条/中心 100% 不透明——78%=圆角裁切 π/4 理论值）；发送按钮矩形 < border×2 改 Simple 防退化。

### 规范（九切片素材审计）
- **导入九切片素材前按 border 切 3×3 分区测不透明率**：四角应≈100%-π/4（圆角裁切）、边条/中心≈100%；四角或边条≈0%=不是九切片结构（整图带透明边距），Sliced 会只画中心区——小矩形（高 < 上下 border 和）时整体不可见。TextureImporter 的 border 数值不会校验素材结构。
- 目标矩形任一边 < 对应 border×2 时 Sliced 退化（中心行零/负高）——小元素（按钮）用 Simple，或换更小 border 的素材。

### 14.3 TMP_InputField 拖拽选字 NRE（同日三测：控制台刷屏）
**TMP_InputField 拖拽选字在无 MainCamera 场景必炸（TMP 3.0.9）**：输入框内按住拖动 → 基类 OnDrag 启动 `MouseDragOutsideRect` 协程 → `ScreenPointToLocalPointInRectangle(textViewport, pos, eventData.pressEventCamera, ...)`——ScreenSpaceOverlay 画布下 pressEventCamera 恒 null → Unity 内部回退 `Camera.main.ScreenPointToRay` → GIC 纯 UI 场景（SettingsScreen 等）无 MainCamera tag 相机 = 每帧 NullReferenceException（源码 L1759 实证）。
**修复**：子类 `PetChatInputField` 覆写 OnDrag 为空（掐掉协程路径；代价=拖出矩形选字失效，单击定位/双击选词/Shift+方向键选区不受影响）。**勿给聊天画布配 MainCamera tag 相机**（DontDestroyOnLoad 常驻相机抢 Camera.main 是同族坑）；也勿把聊天画布改 ScreenSpaceCamera（会被游戏 Overlay UI 盖住，layering 语义反了）。
另：程序化 TMP 文本勿用"➤"等装饰符号——zh-cn SDF 无此字形（警告+显示方块），按钮文字用中文（"发送"）。

### 14.4 TMP_InputField 程序化构建赋值顺序（同批实证，2026-08-29）

**TMP_InputField 程序化构建赋值顺序**：TMP 3.0.9 的 fontAsset/pointSize setter（SetGlobalFontAsset/SetGlobalPointSize，源码 L4593/L4605）**无条件解引用 textComponent**（placeholder 有判空、textComponent 没有）——程序化建输入框赋值顺序必须 **textComponent → placeholder → fontAsset → pointSize**，反序必 NRE。

---

## 22. 设置页克隆下拉条目两坑（派蒙形态"点了没反应"，2026-08-27/28）

### 现象
设置页新增"派蒙形态"下拉：克隆现有条目后显示正常，但选择无任何反应；且首次打开显示的就是错项。语言/帧率/分辨率条目一切正常。

### 根因（两个独立坑）
1. **克隆到 inactive 面板的组件 Awake 从未执行**：SettingsScreen 各分栏面板初始未激活，Unity 规则=inactive 物体不跑 Awake——凡"Awake 缓存引用"模式（LocalizedDropdown.Awake 里 `dropdown = GetComponent`）全部静默失效：`if(x==null) return` 式守卫不报错，选项不重建/监听不挂/值不设=条目彻底假死。语言/帧率正常只因恰在初始激活的 Display 面板。
2. **DropdownSettingItem.Setup 的 defaultValue 框架语义=Initialize() 的显示值**（非"新玩家默认"）——必须传当前存档值；传错则下拉打开即显示错项，用户点同一项时 TMP_Dropdown 值不变、不触发 onValueChanged=点了没反应。

### 修复与规范
- 克隆到分栏面板的新条目必须**真实点击验证**（显示对了≠回调通了）。
- "Awake 缓存引用"改惰性属性：`Dd => dropdown != null ? dropdown : (dropdown = GetComponent<T>())`（已修 LocalizedDropdown，存量 bug 连原 Other 栏 petClose 一起治愈）。
- Setup 的 defaultValue 一律传当前存档值。
- 排查下拉问题时拿正常条目（如帧率设置）做对照组逐项 diff 很有效；Language/FrameRate/Resolution 全用 `TextEntry(null, 静态文本)` 是参考实现，PetForm 用 LocalizedString 是少数派。

---

## 26. Sliced 九切片 border 按原生像素渲染（AI 弹窗素材实证，2026-09-02）

### 现象
AI 生成的按钮素材（端头弧线深，border 上下合计 94px）接到 250×65 按钮上 Sliced 渲染破碎（边区重叠、中心消失）。

### 根因与解法
- **Sliced 的 border 按原生像素渲染，与显示矩形大小无关**：border 上下合计 > 显示高度时边区重叠、中心行压零。解法=Image.pixelsPerUnitMultiplier=2（2x 资产按 1x 比例渲染，border 渲染尺寸=border_px/multiplier，线条仍清晰）。
- **spriteBorder 必须 ≥ 角饰/圆角外沿**，否则角饰落入拉伸区变形。测法=各边每行/列首个不透明像素缩进的最大值+4px 余量（最大值天然覆盖圆角与角饰；中点行缩进=纯边线厚度）。
- 与 §14.2 联动：目标矩形任一边 < 对应 border×2 即 Sliced 退化。

### 规范
- 全流程（AI 生成→裁剪降采样→border 测量→导入器→prefab 接入→读回断言）见 gic-ui-9slice skill；素材中心必须纯色（中心区会被拉伸）

---

## 27. InputPopupDialog 必须实例化在非 UI 父级下（卡组改名/导入"点了没反应"，2026-09-06）

### 现象
卡组管理面板（DeckSwitchPanel）里点名称改名、点「导入密语」均无任何反应——无弹窗、无报错、无 toast；同一 InputPopupDialog 预制体在设置界面（玩家名/桌宠 key）一直正常。

### 根因
InputPopupDialog.prefab 的根节点是"**自带 Canvas（Overlay）+ scale=0 的占位节点**"：
- 实例化到 SettingsScreen 根 GO（纯 Transform、无 Canvas 父级）时，该 Canvas 成为**独立顶层画布**，其 RectTransform 被 Canvas 系统接管（scale 覆写为 1、铺满屏幕）→ 正常显示。
- 实例化到任何处于主 Canvas 层级内的父物体（本次的 DeckSwitchPanel）时它是**嵌套 Canvas**，RT 不被接管 → 保留序列化的 scale=0 → 整个弹窗缩成一个点，**不可见且无任何报错**——表现为"点了没反应"。

### 修复与规范
- 根含 Canvas 的弹窗预制体一律实例化到**无 Canvas 父级**（如各 Screen 的根 GO）：`Instantiate(inputPopupPrefab, screen.transform)`，禁止挂到面板/主 Canvas 层级内。DeckSwitchPanel.ShowInputDialog 已按此实现并在注释中说明。
- 该类"嵌套 Canvas + 特殊根序列化值"的预制体无报错失败极难排查：症状是 UI 完全静默时，先查实例化父级是否在 Canvas 层级内。

---

## 28. 本地化表双层错位历史事故：值挪了、Shared 层没挪（物品名错挂一月未察觉，2026-09-06 修复）

### 现象
2026-09-06 给 ItemName/ItemDescription 表加 AcquaintFate 键时发现目标 Id 1004 被 Magatama 占用，顺藤摸瓜查出 **2026-07-31 提交 06b8b5e 引入的历史事故**：该提交把**语言表（locale table）的值**按枚举值挪了位（勾玉→3001、蒲公英酒→5001、迪奥娜特调→5002），但 **Shared Data 层的 Id 没有同步 Remap**（仍是 1004/3001/3002 旧布局），旧值副本也没清——从此游戏内按 Shared Id 查表全部错挂：
- 蒲公英酒显示成"勾玉"、火晶体显示成"蒲公英酒"、水体显示成"迪奥娜特调"（zh/en/ja/zh-TW 四表同病）
- 火晶体/水晶体的值**彻底丢失**（它们的旧槽被上位物品的值覆盖）
- ItemDescription 的 **ru 表整表被日语文本覆盖**（另一条事故线）；ja 表也有 13 条英文残片
- **一个月无人察觉**——因为按 Key 查表的代码能跑、游戏不报错，错的只是显示内容

### 根因
Unity Localization 是**双层结构**：Shared Data（Key↔Id 映射）+ 各语言表（Id→值）。只挪语言表值不 Remap Shared Id = 两层各说各话。**运行时按 Key→SharedData→Id→语言表 取值**，显示跟着 Shared Id 走，语言表里"看起来对齐了枚举"的值全是错挂。

### 修复（2026-09-06，全量归位）
1. **Id 归位**：`WishFateItemsSetupTool.AlignLegacyItemIds`（依赖链从深到浅 RemapId：MysteryKey 6001→7001、AncientScroll 6002→7002、七晶体 500x→600x、蒲公英酒/迪奥娜特调 300x→500x、勾玉 1004→3001、AcquaintFate →1004）+ 每步三步法搬家（RemapId → 语言表旧 id 取值/RemoveEntry → AddEntry 新 id）
2. **值校对**：`WishFateCanonicalValues`（从 git 提交 **1129959，2026-07-29=事故前最后已知正确状态** 用脚本提取的标准值，`extract_canonical.ps1`）逐键比对，错值写回——修复 4 语言名 3 槽/表、描述表 zh-Hans 3、zh-TW 5、en 13、ja 13、ru 14（ru 全表日语→俄语复原）
3. 修复后 Id 与 ItemName 枚举值**全量对齐**，CSV 重导出

### 规范
- **改语言表 Id 一律动 Shared 层**（RemapId+三步法，见 gic-localization skill），任何"直接改语言表 m_Localized 挂点/值"的操作都跳过了 Key↔Id 中间层=埋雷
- **考古修复首选 git**：`git show <旧提交>:<表>.asset` 提取事故前正确值——比凭记忆重写可靠（本次火/水晶体值已从运行时任何表不可得，只有 git 里有）
- **大数 Id/半执行状态是历史事故的显影剂**：新加键时发现目标枚举 Id 被无关键占用（如 1004 被勾玉占）≠"该键本来就在这"——很可能是**错位链的头**，应全链排查（本次从 1 个占用提示挖出 11 键错位+3 值丢失+2 表被外语覆盖）
- 长期无人发现的显示类错值不报错：**改本地化后肉眼过一遍 CSV**（Key,Id,各语言值 横排对比）是最便宜的防线

---

## B. 文本 · TMP · 本地化 · DI

## 5. Unity Localization 陷阱

### 5.1 CSV 导入新增条目时 Id 自动分配问题

`AddKey(key)` 不带 Id 参数会自动分配一个大数字 Id（如 `286xxxxxxxx`），与枚举值不对齐。

**正确做法**：必须用 `AddKey(key, id)` 显式传入枚举值对应的 Id。

CSV 导入后检查 `SharedData.Entries` 中的 Id 是否与枚举值一致；不一致时先 `RemoveKey` 再 `AddKey(key, correctId)`，然后重新导入 CSV 设置各语言值。

---

## 6. DI / TMP 陷阱（P7 期间修复，2026-08-15）

### 6.1 .NET 反射 GetFields 不返回基类 private 字段（DI 注入失效）

`Type.GetFields(NonPublic | Instance)` 只返回**本类型声明**的 private 字段，**基类的 private 字段不在结果中**。`ApplicationContext.Inject` 原实现按 `GetType().GetFields` 扫描——P7 把 `[Autowired] InputManager` 放进 `ScreenBase` 基类（private）后，所有 Screen 的注入静默失败（`_inputManager` 为 null），症状是全部界面 ESC/右键失灵但按钮点击正常。

**修复**：`GetAutowiredFields(type)` 沿 `t.BaseType` 链逐层 `DeclaredOnly` 扫描；`Inject` 与 `Validate` 都要走它。

**规则**：基类声明的 [Autowired] 字段依赖容器逐层扫描修复；同类字段无此问题。

### 6.2 TextCombiner.ApplyFont 覆盖场景材质变体（描边丢失）

`ApplyFont` 原实现无条件执行 `textComponent.fontMaterial = currentFont.material`，把场景中为单个文本配置的**材质变体**（如 `zh-cn SDF.mat` 黑描边 0.15 / `zh-cn SDF 1.mat` 白描边 0.08，用于祈愿面板名称与称号）覆盖回字体基础 Atlas Material——描边表现为"消失"。P1 把 CharacterPanelController 改用 EnsureTextCombiner 后该路径被激活。

**修复**：仅在 `textComponent.font != currentFont`（字体真正变更，如语言切换）时才同时切 font + fontMaterial；字体已一致时不动材质，保留场景变体。

**规则**：需要描边/特殊配色的 TMP 文本 = 同字体 + 变体材质（放 `TextMesh Pro/Resources/Fonts & Materials/`，该目录 git 忽略，改材质不入库，重装环境需手动备份）。另注意 rg/搜索工具默认跳过 git 忽略目录，排查 TextMesh Pro/ 下资产时需加 `--no-ignore`；Codely 搜索工具（search_file_content/glob/list_directory）ignore 层=.codelyignore**加**.gitignore 双层（.codelyignore 另吞 Assets 的 png/prefab/asset/mat/wav 与 Mirror/kcp2k/Plugins 整目录）——被任一层命中即**静默零命中/无名**，下"查无引用/文件不存在/skill 不存在"类结论前一律先想 ignore 层，改走原生 `rg --no-ignore` 或 Get-ChildItem；analyze_multimedia 对被忽略路径同样拒读（Assets 图片先复制到 .codely-cli/tmp 再传）。另：**prefab 中文序列化字段名以大写 \uXXXX 转义存储**（如 GlassPanelAnimator 的模糊层字段=`\u6A21\u7CCA\u5C42`）——rg 直搜中文字面与小写 `\u6a21` 形式均零命中，文本反查 prefab 接线时把 .cs 字段名转成大写 \uXXXX 再 `rg -F --no-ignore` 搜；场景 YAML 中文同理（docs/20 §1.3）。

### 6.3 引用相等判断在打包后误判字体变更（真机描边二次丢失，2026-08-16）

6.2 的修复（`font != currentFont` 引用比较）在编辑器正常、**导出 APK 后描边仍丢失**。根因：`zh-cn SDF.asset` 被三路引用——场景/Prefab 直引、`Resources/` 目录、Addressables（`Localization-Assets-Shared` 组，UIAssets 表 MainFont 按其 GUID 加载）。打包后玩家包内容与 Addressables bundle 各持一份实例；编辑器 Play 时 Addressables 走 AssetDatabase，两处为**同一实例**。于是 `textComponent.font != currentFont`：编辑器判"没变"（保留变体材质），真机判"变了"（font+fontMaterial 被覆盖回 `_OutlineWidth=0` 的 Atlas Material）——典型的"编辑器正常真机异常"源于 Addressables 实例重复。

**修复（两阶段）**：
- **止血**：引用比较改按逻辑身份（`font.name`），实例不同但同一字体资产时不切换、不动材质。
- **根治（同日）**：删除 TextCombiner 整条运行时字体加载链（fontTable/fontEntryKey/LoadFont/ApplyFont），并删除 UIAssets 资产表 5 个语言表的 MainFont 条目 + SharedData key（该表本来只有中文配了字体、且唯一消费者就是 TextCombiner——纯死代码路径）。字体只剩两条固有打包路径：场景/Prefab 直引（sharedassets）+ TMP Settings 默认字体（resources.assets，TMP 机制要求 defaultFontAsset 必须在 `TextMesh Pro/Resources/Fonts & Materials/`）。运行时再无代码触碰 font/fontMaterial，描边永不丢失，并省掉 Addressables bundle 里的一份字体。

**操作记录**：删表条目用 LocalizationEditorSettings API（`UnityEditor.Localization` 命名空间）；Addressables read-only 组 `Localization-Assets-Shared.asset` 的残留条目不会因表变更自动同步，需手删 m_Entries 中该条目块 + `AssetDatabase.ImportAsset(ForceUpdate)` 重载，再用 FindGroup 验证 entries 归零。

**规则**：凡"按资产引用相等做幂等判断"的代码，在 Addressables 项目里打包后都可能因实例重复而失效——要么按 GUID/名称等逻辑身份比较，要么保证资产只进一条加载路径。多语言字体切换若将来要做，重新设计时勿恢复"运行时整体赋 font+fontMaterial"的写法（应只换 fontAsset 并保留目标材质变体的映射）。

---

## 18. 本地化脚本 RemapId 静默失败后的错位写值（"输入条显示输入供应商"，2026-08-29）

### 现象
聊天输入条占位文本显示"对话模型供应商"（用户读作"输入供应商"）；错误/忙碌提示语也变成了供应商名。

### 根因
加键脚本的流程：`AddKey(key)`（拿大数 id）→ `RemapId(大数, 目标分段 id)` → 按目标 id 写值。**RemapId 在目标 id 已被占用时返回 False（静默失败）**，脚本未检查返回值继续按目标 id 写值——写进了**占用该 id 的既有键**（PetChatPlaceholder/PetChatNoKey/PetChatBusy/PetChatNotWired 四键被供应商名覆盖）。目标 id"看似空闲"是凭记忆拍的（9039~9043 实际已被聊天域键占用）。

### 修复与规范
- **AddKey 前必须真查表**：`Entries.Any(e => e.Id == 目标)` 确认空闲（"查该域现有最大序号"不能凭记忆）；**RemapId 返回值必须检查**，False=目标占用或 currentId 不存在，立刻停手换 id。
- 事故恢复：git diff 语言表 .asset 取原值（含 YAML 折行=\n 的多行值）→ 脚本直改恢复 → 重导出 CSV。
- 已把完整绕行流程与三坑（AddKey(key,id) NRE / 同 key 重复条目 / 半执行状态）记入 gic-localization skill。

---

## C. 音频

## 10. 弹层音乐 Push/Pop 在间隔冷却期打断播放链（2026-08-21）

### 现象
大厅 BGM（`PositionManager` 的 `PlayMusicWithInterval`，loop=false + intervalAfter=10s + onComplete 链式下一首）播完进入 10 秒冷却时进入祈愿等弹层场景，再退回大厅——大厅音乐**永久静音**，下一首再也不来。冷却期外进出弹层则一切正常。

### 根因
旧 `PushMusicState` 快照只有 `wasPlaying`（= `musicSource.isPlaying`）。冷却期 isPlaying=false，被误判为"暂停"存入快照；同时 `StopCurrentMusic()` 杀掉了挂起在间隔等待中的 `MusicCompletionCoroutine`——`onComplete`（链式下一首）的唯一触发者随协程一起死亡。Pop 恢复走 wasPlaying=false 分支：只设 clip 不 Play 也不重启协程 → 播放链就地断头。本质是**音乐生命周期状态只存在于匿名协程的挂起点里，不可快照**。

### 修复（MusicPhase 生命周期快照）
- `AudioManager` 新增 `intervalEndTime` 时间戳（Time.time，与 `Wait.Seconds` 同为缩放时间）：三个生命周期协程（Delayed/MusicLoop/MusicCompletion）进入间隔等待时写入、等待结束或 `StopCurrentMusic` 时清除。**不变量：intervalEndTime > now ⟺ 有存活协程正挂在间隔等待中**。
- `MusicState` 快照以 `MusicPhase` 枚举（None/DelayBefore/Playing/Paused/IntervalAfter）替代 wasPlaying，IntervalAfter/DelayBefore 额外存 `pendingInterval`（剩余冷却/延迟秒数，由时间戳算出）。
- Pop 恢复按阶段分发：IntervalAfter → 重启对应生命周期协程并传入剩余秒数（跳过"等播完"，直接等剩余冷却后触发 onComplete/下一轮循环）；DelayBefore → 等剩余延迟后起播。冷却中反复进出弹层可递归正确快照。
- 恢复时有日志 `恢复音乐冷却：xxx 剩余 Ns`，真机排查看这条即可确认链路复活。

### 规范
- 带间隔冷却的音乐（位置 BGM 链）一律走 `PlayMusicWithInterval`/`MusicTrack`，不要在业务层自管冷却计时——AudioManager 的 Push/Pop 快照已覆盖冷却期，自管反而脱离快照体系
- 动 `AudioManager` 生命周期协程时保持不变量：任何新增的间隔等待必须同步维护 `intervalEndTime`，任何终止路径必须走 `StopCurrentMusic`（它会清时间戳）

---

## 11. 游戏内提取音频与平台 OST 的响度鸿沟（至冬堡 BGM 偏小，2026-08-21）

### 现象
至冬堡位置 BGM 明显比那夏镇/雷波岛小声。Unity 侧无任何差异（同 AudioImporter 设置、同播放链路、AudioMixer 无分轨）。

### 根因
**音源响度标准不同**：其它区域音乐来自官方平台直接下载的 OST（发行母带标准，-11~-14 LUFS）；至冬堡音乐从原神游戏内提取（游戏内混音刻意压低留余量——音乐要与语音/音效/环境音共存，差 2~6 LUFS 是行业常态）。属于源文件本身的问题，Unity 侧无解。

辅助结论：
- **峰值归一 ≠ 响度归一**。第一轮把峰值拉到 -0.5 dB 后听感仍偏小——峰值只对齐"最响一瞬间"，感知响度看 LUFS。位置 BGM 批量响度对齐必须用 loudnorm（两遍法），不能只拉峰值。
- Unity AudioImporter 的 `normalize: 1` 对 Streaming loadType 的音频不生效（Unity 已知行为），别指望导入归一兜底。
- loudnorm 传 `linear=true`（纯增益）在"增益后超 TP 上限"时会**静默回退动态模式**（有轻微动态压缩）。位置 BGM 场景可接受（处理后 LRA 5~10 LU，与其它区域同档）。

### 修复记录（至冬堡 8 个 ogg）
从 git 原始版单遍 loudnorm 重做：白天目标 -11.5 LUFS（对齐那夏镇白天 -11.0~-12.1），夜晚 -13.5 LUFS（对齐那夏镇夜晚），TP=-1.0 dBTP。白天/夜晚分开定目标——昼夜音乐本就有响度差，统一拉到同一响度反而破坏节奏。

**教训**：响度处理前先确认音源血统。同项目混用"游戏内提取 + 平台下载"两种来源时，提取版必须做 loudnorm 对齐；且重编码只做一遍（多遍处理=多代有损叠加，需从原始版重来）。

### 规范
- 批量响度对齐：ffmpeg 两遍 loudnorm（先测 input_i/tp/lra/thresh 再带 measured_* 编码），目标值=参照组的 LUFS 均值
- 响度测量用 `-filter_complex ebur128`（取**最后一条**汇总值，非首条瞬时值）；PS5.1 下 ffmpeg stderr 会触发 NativeCommandError，脚本里别用 $ErrorActionPreference='Stop'
- 官方 OST 后续发布了就下载替换（同源同质），替换后重新校验 LUFS

---

## 29. 拆除期 AudioManager 先亡：Screen OnDestroy 链路 Pop 音乐抛 MissingReferenceException（2026-09-06 WishScreen 实证）

### 现象
停止 Play Mode（或打包版退出应用）时恰停在祈愿界面，控制台报：
```
MissingReferenceException: The object of type 'AudioManager' has been destroyed ...
  at UnityEngine.MonoBehaviour.StopCoroutine
  at AudioManager.StopCurrentMusic() (AudioManager.Music.cs:118)
  at AudioManager.PopMusicState() (AudioManager.MusicState.cs:144)
  at ScreenBase.PopMusicSafe() (ScreenBase.cs:65)
  at ScreenBase.OnDestroy() → WishScreen.OnDestroy()
```
**游玩全程声音正常**——纯退场拆除噪音，无功能损失。

### 根因
Unity 撤销对象的 OnDestroy 顺序**不保证**。`AudioManager` 是 DontDestroyOnLoad 场景单例，退场时它的原生对象可能先被销毁，而 WishScreen 的 OnDestroy 后跑；`ScreenBase.PopMusicSafe` 里的 `AudioManager.Instance` 是纯 C# 静态属性（Awake 注册、销毁后不清）——持有的是"Unity 假 null"包装（C# 层非 null），`Instance.Xxx()` 照常进方法体，直到 `StopCoroutine` 这类原生调用才炸。`?.` 与 `is null` 都防不住（只查 C# null，不走 Object 重载 ==）。

### 修复（2026-09-06）
`ScreenBase.PopMusicSafe` 在 `_musicPushed` 复位后加一行守卫：
```csharp
if (AudioManager.Instance == null) return;  // Unity 假 null 用 == 判（Object 重载）；管理器已亡即无需恢复
```
守卫放 Safe 层（ScreenBase）而非 AudioManager 内部：Safe 层本就是弹层 Screen 的生命周期防护收口，一处守卫覆盖全部继承 Screen（按 gic-audio 铁律禁止 Screen 直接调 Push/Pop，无第二条拆除期调用路径）。

### 规范
- **拆除期（OnDestroy）访问全局单例一律先 `Xxx.Instance == null` 守卫**（Unity 假 null 走 Object 重载 == 才判得死）；`?.` / `is null` / C# `== null` 全部无效
- 单例被销毁后不再恢复场景（DontDestroyOnLoad 只死于应用退场），守卫处直接放弃恢复即可，无泄漏风险
- 判"是不是 bug"先看时机：游玩中正常、仅停止/退出时炸 = 拆除顺序类噪音，修守卫而非修业务

---

## D. 渲染 · Shader · 大地图图形

## 8. 3D 相机俯角陷阱（大地图 3D 化，2026-08-16）

### 8.1 Quaternion.Euler 的俯仰符号：正 X = 向下俯视

想写"相机俯角 55° 斜俯视地面"，直觉写 `Quaternion.Euler(-pitch, 0, 0)` 是**错的**——那是 55° **仰视天空**。Unity 旋转约定：绕 X 正角度使 forward 转向 -Y（`Euler(90,0,0)` = 垂直向下看）。因此俯视相机应为 **`Euler(+pitch, 0, 0)`**，相机位置在注视点北侧：`pos = (focusX, height, focusZ - height/tan(pitch))`。

症状：MapCamera 只渲染出 SolidColor 深色背景（近似黑屏），Overlay Canvas 的 UI 正常显示；诊断手法 = `camera.ViewportPointToRay(0.5,0.5)` 检查 `direction.y` 是否为负（朝下）。

同源错误：面向相机的 billboard 面片（SpriteRenderer 直立面）倾角也是 `Euler(+pitch)`（法线才正对相机，图标屏幕直立），不是 `Euler(180-pitch)`。

**后续定稿**（用户不要 3D 透视效果）：最终相机为**正交垂直俯视**（`Euler(90,0,0)`，ortho size 5–45），锚点图标平铺在地图平面上（与 MapPlane 同旋转 `Euler(90,0,0)`），俯视观感等同 2D 平面地图。正交缩放锚点公式：`newFocus = g - (g - oldFocus) × (newSize / oldSize)`（屏幕偏移与尺寸成线性关系）。

### 8.2 Tuanjie 块压缩两大拦路虎：mipmap 开启即失效 + 巨图编辑器内重导入 OOM（2026-08-16，两轮定位）

大地图贴图 `all_map.jpg` 曾长期以**未压缩 RGBA32** 运行（16384×10533 时 658MB，10752×6912 时 756MB），进 MapScreen 场景同步解码上传 → 明显卡顿。

**第一轮修复**（外部缩图至 8064×5184）后加载恢复，但**根因判断不全**——当时归因于"高度非 4 倍数致 BC7 失效"。第二轮为提升清晰度升到 10752×6912（宽高均 4 倍数）后压缩再次失效，系统排查（多组对照实验）得出真正结论：

**① mipmap 开启 → 大图块压缩静默失效**。Tuanjie 1.9.3 中大图（如 4096+ Sprite）`mipmapEnabled=true` 时直接回退未压缩格式（RGB24/RGBA32），**无任何警告**；关闭后同尺寸立即 DXT1（8120×5220：→20MB；10752×6912：→71MB）。all_map 实验复现（同文件仅切 mip：RGBA32↔DXT1）。⚠️ 范围修正（2026-08-16 全项目排查 212 张后）：此阻断**并非对所有贴图生效**——17 张开 mip 的贴图中 16 张小图压缩正常，仅大图中招；此前"项目里 mip 贴图全部未压缩"的推论过度泛化，nodkrai/mondstadt 等区域图实为 mip 关闭状态下未压缩（见②b）。
- 取舍依据：正交相机缩放范围 8–15 内画面恒为放大显示（最远 1.27×），mipmap 本就无用，关掉零损失。
- **② 显式格式覆盖不可靠**：`format=BC7(25)` / `AutomaticCompressed(0)` 均被无视仍回退；必须 `textureFormat=-1（Automatic）+ textureCompression=Compressed` 才生效。平台 override 意义存疑，统一走 Default 平台最稳。
- **②b NPOT 尺寸（非 4 倍数）→ 块压缩拒绝（排查实锤的主要浪费源）**：任一边非 4 倍数即回退未压缩，mip 开关无关。6 张旧区域图（4096×3829/8192×5799 等，合计 505MB RGBA32）全因此未压缩——属旧 UGUI 方案零引用遗留，直接删除而非修复；在用待修（外部补齐 4 倍数即可压缩，约省 55MB）：Wish 背景 back.png 3199×1799(16.5MB)、logo 1716×1073(12.3MB)、元素图标 Deep/Stroke 801×801×14(34MB)。
- **③ 巨图编辑器内重导入会 OOM 崩编辑器**：Worker 解码 21504×13824 源图需一次性分配 1.19GB 连续内存 → Fatal Error（2026-08-16 实崩一次）。**缩源图必须在 Unity 外部做**（PowerShell System.Drawing，q92-95）；10752 档（解码 ~297MB）编辑器内安全。编辑器死后进程僵死，需循环 taskkill。源图备份 `Export/all_map_source_21504.jpg`。
- **④ PPU 手动补偿**：外部换文件后无钳制就无自动补偿，必须手改 meta（当前 10752 档 PPU=50，世界尺寸 215.04×138.24 恒定，锚点/相机参数不联动）。

**最终定稿**：10752×6912（0.5×源图，50px/世界单位）+ DXT1 无 mip + Sprite PPU50，71MB，清晰度比 8064 档（37.5px/单位）提升 33%。若将来要更极致，方向是原神式**切片+流式加载**（AssetCache 预载），个人 Demo 无必要。

### 8.2.1 大地图瓦片化落地（2026-08-18，16384 新图版）

2026-08-18 换 16384×13896 新图后回到未压缩 RGBA32（868MB）+ 进图卡顿，按 §8.2 方向落地瓦片化（曾于 2026-08-17 实现后被撤回，本次按用户拍板重做）：

- **结构**：MapPlane 只挂 1/8 预览图（2048×1736，注意**预览宽高也须 4 倍数**——1737 会被拒压缩回退 RGB24，实测踩过）；全图按 2048 网格切 8×7=56 片，每片含 4px 重叠边（防双线性接缝，边缘瓦片钳制），全部 DXT1（2052/2056 边长均可压缩）
- **单趟切图**：ffmpeg `filter_complex` 一次解码源图、56 个 crop 输出（每瓦片单独跑 ffmpeg 会重复解码 16K JPEG 56 次）；工具 `Tools/地图/生成地图瓦片`（MapTileBakeTool，幂等）
- **全图出构建**：从 MapAssets 组移除 all_map 条目 + 场景零引用（GetDependencies 验证）→ 构建不再含 868MB；取点器/标定工具按 AssetDatabase 路径用全图（编辑器专属）
- **场景保存守卫**：编辑器临时把全图换上 MapPlane 供目测（MapEditorFullRes），sceneSaving 回调先还原预览图再落盘——否则全图引用会写进场景 YAML 悄悄回构建
- **工具超时重试坑**：unity_menu 执行长工具（>330s）超时后桥会重试，本次工具被执行了 4 次——经 unity_menu 跑的长编辑器工具必须幂等（本次靠"先清后建 + CreateOrMoveEntry + 断言闭环"扛住）

---

## 13. Tuanjie ShaderLab 属性解析器不支持属性值引号/中文（2026-08-22 实测）

### 现象
新写的角色 shader 导入后 `ShaderUtil.ShaderHasError=True`，`shader.name` 为空串、`isSupported=False`，控制台报 `Parse error: syntax error, unexpected $undefined, expecting TVAL_ID or TVAL_VARREF`，报错行指向 `[Header(...)]` 属性行。且该错误**不一定**实时出现在控制台（shader 解析错误可能只在 ShaderUtil API / 强制导入时冒出，`start_compilation_pipeline` 后的 console 读取可能读不到）——判定 shader 是否编译失败要用 `ShaderUtil.ShaderHasError(shader)`，不能只看 console。

### 根因（最小 shader 二分实测）
Tuanjie 1.9.3（类 2022.3）的 ShaderLab 属性块解析器对 MaterialPropertyDrawer 属性值的支持残缺：
- `[Header("Quoted Text")]` 引号字符串 → **Parse error**（标准 Unity 支持）
- `[Header(中文标题)]` 无引号中文 → **Parse error**
- `[Header(ASCII)]` 无引号 ASCII ✓
- 属性**显示名**（`_Prop ("中文显示名", Float)`）里的中文/引号 → ✓ 正常（中文注释也正常）

### 规范
- Tuanjie 下写 shader：属性值一律无引号 ASCII（`[Header(Albedo)]`），中文名放显示名里（`_Prop ("中文", Float)`）
- 外部写 .shader 文件后验证：`AssetDatabase.ImportAsset(ForceUpdate)` + `ShaderUtil.ShaderHasError` + `GetShaderMessages`（能拿到精确行号），比 console 可靠

---

## E. 网络与异步回调

## 15. Unity Mono 的 HttpClient SSE 假流式（派蒙聊天整局卡住后一次性出全文，2026-08-29）

### 现象
发送对话后无流式打字机效果，整个游戏卡住一会后一次性出现完整回复。

### 根因
`HttpClient.SendAsync(..., ResponseHeadersRead)` + `HttpContent.ReadAsStreamAsync` + `StreamReader.ReadLineAsync` 在 **Unity Mono/.NET Standard 2.1** 上是假流式：ReadAsStreamAsync 沿 .NET Framework 血统**整体缓冲响应**（MS 文档明示：Task 在表示内容的流全部读完后才完成），SSE 增量无法逐块送达——连接建立后所有 `data:` 行一次性到达。叠加 `StreamReader.EndOfStream` 的同步读可能落在主线程上，体感=卡顿后整段弹出。

### 修复与规范
- **Unity 内消费 SSE/流式响应一律用 `UnityWebRequest` + `DownloadHandlerScript` 子类**（官方文档：下载在 worker 线程，`ReceiveData(byte[] data, int dataLength)` 回调在主线程被逐块调用）——重写字节→字符→行三层：跨块 UTF-8 多字节序列用**持久 Decoder** 续解（直接 `Encoding.UTF8.GetString(data)` 在中文被块边界切开时产生替换字符）；行按 `\n` 切并容错剥 `\r`。
- **超时自制看门狗**：`UnityWebRequest.timeout` 语义含糊（"未收到响应则中止"——长流式会被腰斩），恒置 0；改为协程每帧查 `lastDataAt`（首字节超时=Inspector 超时秒，流开始后 90s 无数据才算卡死→Abort）。
- HTTP 错误响应体（非 SSE、无 `data:` 前缀）累积在 rawBody 供收尾提取 `error.message`——DownloadHandlerScript 不区分响应类型，行级解析器按前缀分流即可。
- 中途半截 JSON（断流截断）在行解析层 try-catch 静默跳过——容错优先于严格报错。
- **解码缓冲容量铁律（2026-08-30 "打开界面后报错 chars 溢出"实证）**：`DownloadHandlerScript` 预分配**字节**缓冲 16KB ≠ 可以只配 4K **字符**缓冲——单次 `ReceiveData` 回调最多 16KB 字节，而 UTF-8 解码输出字符数上限=输入字节数（纯 ASCII 1:1，多字节只缩不涨），流快时多个 TCP 段合并成一次大回调 → `Decoder.GetChars` 直接抛 `The output char buffer is too small` → Unity 回 0 给 curl → `Curl error 23`，整请求崩。修法：char 缓冲 ≥ 字节缓冲 + 挂起余量（16400），外加 `GetCharCount` 先数后解的防御性兜底（数含 Decoder 挂起字节，永不抛；不够临时扩，宁分配不崩溃）。**任何"字节缓冲→字符缓冲"转换都要按 1 byte : 1 char 上限配容量**。

---

## 19. 聊天流式回调三方互踩与 AbortActive 假静默（"反应文本从此全灭+对话气泡闪假错"，2026-08-31）

### 现象
①AI 抽卡反应只有动作没有 LLM 话语（fallback 模板兜底掩盖了症状）；②用户发消息瞬间偶尔气泡闪一条"哎呀…Request aborted"。两症状同根。

### 根因
PetChatClient 的流式回调是**公共 Action 字段**（onContentDelta/onError/onComplete），UI 层（对话 Send）与 PetReactionConsumer（反应生成）轮流接线：
- **互踩**：两方都用 `=` 整体赋值——后接的一方顶掉先接一方的处理器；
- **假静默**：`AbortActive()` 注释写"静默：不触发 onError"，实现却是设共享布尔 `_watchdogAbort=true`——新请求的 `RequestStream` 会立刻把它重置 false，被 Abort 的旧请求下一帧收尾读到 false 走 ConnectionError 分支照样触发 onError（此时回调已被新请求方重接=对话气泡闪假错）；而真正依赖"被中止请求不再回调"来复位反应侧 `_generating` 标志的路径彻底失效 → **_generating 永久卡 true，此后反应文本生成全灭**。

### 修复与规范
- **AbortActive 真静默**：按请求引用标记（`_silentlyAborted = _activeRequest`），finishRequest 里 `req == _silentlyAborted` 的收尾不触发任何回调——"要报错的看门狗路径"与"要静默的主动中止路径"彻底分流。
- **回调接线三铁律**：①任何一方只 `-= 自己持引用的处理器` 后 `+=` 新的，**禁止 `=` 整体赋值/置 null**（会顶掉同链上他方处理器）；②"靠回调复位状态"的组件必须有**兜底复位通道**（本例=UI Send 发起对话前广播 `chatStreamTakingOver` 事件，反应侧收到即复位 _generating+摘自己的处理器）；③新消费者挂载前要摘链上可能存在的上一方处理器（防增量双重消费=双重打字）。
- 次要修复同批：pet_react.jsonl 续号解析的 `break` 写在 try/catch 之外——注释宣称"坏行继续往前找"实际不执行，坏尾行时 `_seq` 归 0、重启后新事件被消费基线当旧事件跳过。**教训：声明式注释（"继续找"）必须与命令式代码（break 位置）对得上，改控制流时连注释一起核对。**

---

## F. 构建与平台差异（编辑器 vs 真机 / PC vs 移动）

## 1. 场景切换关闭时全屏闪烁（Build-only）

### 现象

从背包、设置、联机场景关闭返回大厅时，屏幕有瞬间全屏闪烁。
从地图、祈愿场景关闭正常，无闪烁。

**关键特征**：编辑器中不闪，仅 Build（导出后）闪。

### 根因

`MainHallScreen.UpdateBackgroundAsync` 在每次返回大厅时都执行 `Addressables.Release` 释放旧背景精灵，再异步重新加载同一张精灵。

返回大厅的流程：
1. 场景卸载 → `OnSceneActivated` → `ResetAndPlayEnterAnimation` → `UpdateBackground`
2. `UpdateBackgroundAsync` 先 `Addressables.Release(_bgHandle)` 释放旧精灵
3. 异步 `LoadAssetAsync` 加载新精灵（至少跨越 1 帧）
4. 加载完成前，`backgroundRenderer.sprite` 仍指向已释放的纹理

**释放后到加载完成前的空窗期**，SpriteRenderer 渲染空白 → 相机显示 Skybox/清屏色 → **全屏闪烁**。

### 为什么编辑器不闪

编辑器中 Addressables 缓存命中，释放后纹理仍有效（引用计数未归零或 GPU 资源未回收）。

### 为什么 Build 闪

Build 中 GPU 资源回收更积极，释放后纹理立即失效。

### 为什么只有背包/设置/联机闪

三个场景都有毛玻璃（`UIBlurCapture` + `UI/Blur` shader），地图和祈愿没有。排查过程中一度以为是毛玻璃材质切换导致，但实际根因是背景精灵的重载空窗期。毛玻璃是干扰项。

### 修复

在 `MainHallScreen.UpdateBackground` 中增加 `_lastBgAddress` 缓存：

```csharp
private string _lastBgAddress;

private void UpdateBackground(PositionName position)
{
    // ... 计算 address ...

    // 地址相同且精灵已加载 → 跳过重载，避免 Release 后到 Load 完成前的纹理空窗期
    if (address == _lastBgAddress && backgroundRenderer.sprite != null)
        return;

    _lastBgAddress = address;
    StartCoroutine(UpdateBackgroundAsync(address));
}
```

返回同一位置时地址不变（位置没变、时段没变），直接跳过 Release+Load 循环，精灵纹理持续有效，无空窗期。

### 排查过程中的弯路

1. **假设毛玻璃材质切换**：修改 `UIBlurCapture.OnDisable` 多次（SetAlpha/enabled/material 恢复），均无效。
2. **假设事件通知延迟**：在 `GoBackCoroutine` 卸载前发 `OnSceneWillUnloadEvent`，无效。
3. **假设异步卸载残留帧**：在 `GoBackCoroutine` 中直接 `SetActive(false)` 毛玻璃，无效。
4. **最终定位**：`UpdateBackgroundAsync` 的 Release+Load 空窗期是 Build-only 的帧时序问题，与毛玻璃无关。

---

## 3. 导出/构建相关陷阱

### 3.1 "编辑器正常但导出崩溃"排查模式

**第一步**：读 Player.log 和 Crash 报告：
- Player.log：`%USERPROFILE%\AppData\LocalLow\{Company}\{Product}\Player.log`
- Crash 报告：`%USERPROFILE%\AppData\Local\Temp\{Company}\{Product}\Crashes`

**最常见原因**：

1. **Shader 被 stripping 剥离**：`Shader.Find()` 引用的自定义 shader 未加入 `GraphicsSettings → Always Included Shaders`，导出时被剥离。堆栈含 `Canvas:GetDefaultCanvasMaterial` 或 `material null`。
2. **Resources.Load 路径下资源未打包**：检查 `Assets/Resources` 目录。
3. **`#if UNITY_EDITOR` 代码块在导出后消失**：导致逻辑缺失。

**预防措施**：
- 项目中所有 `Shader.Find()` 调用的 shader 必须在 Always Included Shaders 中
- 代码中 `Shader.Find` 返回值必须 null check
- 避免运行时访问 `Graphic.materialForRendering` / `defaultMaterial`

### 3.2 URP Particles/Unlit shader blend 模式被重置

URP/Tuanjie 引擎下 `Universal Render Pipeline/Particles/Unlit` shader 的 blend 模式属性（`_SrcBlend`/`_DstBlend`）会被 shader GUI 在 `AssetDatabase.Refresh` 时重置。关键字 `_BLENDMODE_ADDITIVE` 会落入 `m_InvalidKeywords` 而非 `m_ValidKeywords`，即使手动编辑 .mat 文件也会被重新导入覆盖。

**正确做法**：不要用 URP 内置 Particles/Unlit shader 的材质属性控制 blend 模式，创建自定义 shader 在 SubShader 中硬编码 `Blend SrcAlpha One`，彻底绕过 shader GUI 重置问题。

**注意**：`SetFloat` 不生效时用 `SetInt`（这些属性存储在 `m_Ints` map 中）。

### 3.3 unity_scene save 工具保存路径错误

`unity_scene save` 工具会保存到错误路径（`Assets/{name}.scene` 而非 `Assets/Scenes/{name}.unity`）。GIC 项目所有场景都用 `.unity` 扩展名，Build Settings 也引用 `.unity` 路径。

**正确做法**：保存场景时用 `execute_csharp_script` 调用 `EditorSceneManager.SaveScene(scene, "Assets/Scenes/{name}.unity")`，不要依赖 `unity_scene save` 工具。如果已生成了 `.scene` 文件，用 `AssetDatabase.MoveAsset` 改回 `.unity`。

---

## 20. 触摸→鼠标模拟把第二根手指当右键（"手机双指刚放上就关闭界面"，2026-09-02）

### 现象
真机双指捏合缩放地图，第二根手指落下的瞬间界面被关闭（表现为"刚放上就触发取消"）。

### 根因
Unity legacy Input 的**触摸→鼠标模拟**是官方行为：`Input.simulateMouseWithTouches` 文档原文 "a two-finger tap will be equal to a right-button mouse click"——第二根手指按下 = `GetKeyDown(KeyCode.Mouse1)` 为真。而 InputManager 把 `Mouse1` 绑定为 CloseUI 动作，派发循环立刻关掉顶层界面。

### 修复与规范
- InputManager.IsAnyKeyDown：`Input.touchCount > 0` 时忽略所有 `KeyCode.Mouse0~Mouse6` 绑定键——模拟出来的鼠标键不是真实按键输入，触摸交互一律走 EventSystem/各控制器 HandleTouch；PC 真鼠标 touchCount 恒 0 不受影响。
- **勿用 `Input.simulateMouseWithTouches = false` 全局关**：游戏内派蒙拖拽轮询 `Input.GetMouseButton(0)` 依赖该模拟（移动端单指拖派蒙的输入源），全局关会断它的输入。
- 移动端关闭界面正路=安卓返回键（ESC 映射），Mouse1 绑定保留给 PC 右键。

---

## 21. Android 运行时 Screen.SetResolution 宽高比失配拉伸（"真机画面严重压扁"，2026-09-02）

### 现象
APK 真机运行画面整体被压扁（横屏画面被纵向压平）。

### 根因
`SettingsApplier.ApplyDefaultFullscreen` 启动时无条件 `Screen.SetResolution(native.w, native.h, FullScreenWindow)`，其中 native 取 `Screen.resolutions` 末项、**空表回退 1920×1080**。这是桌面逻辑（防桌宠子进程写坏注册表窗口尺寸）：手机面板是**竖屏原生**而游戏横屏锁定，Android 上 `Screen.resolutions` 报告的分辨率与横屏画面宽高比失配（空表/末项非本机时更甚），失配分辨率被拉伸铺满整屏 = 压扁。运行时 SetResolution 与显示器宽高比不一致时部分平台直接拉伸（Unity 不会替你保持像素纵横比）。

### 修复与规范
- 移动端（`Application.isMobilePlatform`）**一律不调 Screen.SetResolution**：启动读档（含窗口化分支）、无存档兜底、设置界面分辨率下拉回调三处全守卫——分辨率/窗口化是桌面概念，移动端画面恒原生全屏。
- 桌面专属逻辑跨平台复用前先想"手机上这个 API 语义还成立吗"（同类前科：桌宠注册表窗口尺寸）。

---

## 12. Tuanjie 包名双存储与切平台重置（2026-08-21 根治）

### 现象
ProjectSettings.asset 的包名（expectedBundleIdentifier）在编辑器切平台后被重置为模板默认值 `com.DefaultCompany.2DProject`，长期靠提交前人肉核对（曾混入一次提交后手动还原）。git 历史佐证：07-25 正常 → 08-09（引入 QuickAPKBuilder、首次切 Android 构建）被重置 → 之后反复人肉改回。

### 根因
Tuanjie 包名存储两处：
- `expectedBundleIdentifier`（≈ `PlayerSettings.bundleIdentifier` 反射属性，public；Inspector 的 Package Name 写这里）。**也是 applicationIdentifier 映射表缺条目平台的有效包名回退源**——这解释了为什么 Android 条目缺失时 APK 包名依然正确。
- `applicationIdentifier` 按平台映射表（Unity 标准）。

本项目映射表自 2D 模板创建起只有 `Standalone: com.DefaultCompany.2DProject` 一条（Android 条目缺失）。切回 Standalone 平台时引擎用 `map[Standalone]`（模板默认值）同步 expectedBundleIdentifier → 正确包名被污染，回退源随之失效。

### 根治（三层防线）
1. **消灭污染源**：`PlayerSettings.SetApplicationIdentifier` 把映射表 Android + Standalone 两平台条目都写为 `com.HGAME.gic`。切任何已知平台，同步源都是正确值。
2. **启动自愈守卫**：`Editor/Tool/PackageNameGuard.cs`（[InitializeOnLoad] + delayCall）——校验 expectedBundleIdentifier 与映射表两平台条目，漂移即自动修复 + SaveAssets + 告警（SessionState 去重防刷屏）。覆盖未知的引擎写入路径。
3. **构建前断言**：QuickAPKBuilder 切平台后强制校验 Android 包名，异常即修——保证 APK 产物正确。

### 规范
- 以后改包名：改 `PackageNameGuard.CorrectPackageName` 常量 + 菜单 Tools/包名校验/立即校验并修复；不要再手动改 Inspector 后依赖记忆核对
- 该守卫只认常量一个包名；若未来多平台不同包名需求，守卫需按平台拆常量
- 旧的"提交前核对 ProjectSettings 包名"纪律可退役；若见 `[PackageNameGuard] 包名被重置为 xxx` 告警，说明存在新写入路径，看告警值即可定位来源

---

## G. 编辑器工具与资产管线

## 7. Tuanjie UITK 编辑器工具陷阱（P12b 期间，2026-08-16）

> 完整陷阱表与标准骨架见 skill `gic-editor-tool`；此处只记当次踩坑实录。

### 7.1 SerializedObject.GetIterator() 上直接 GetEndProperty() 触发 Assert

根级全字段遍历若写成 `var it = so.GetIterator(); var end = it.GetEndProperty(); while (it.NextVisible(true) && !EqualContents(it, end))`，Inspector 首帧即 Assert "Invalid iteration - (You need to call Next (true) on the first element)"。

**正解**：根级遍历不配 end——`bool enterChildren = true; while (it.NextVisible(enterChildren)) { enterChildren = false; ... }`。元素级子属性遍历（`element.Copy()` 后配 `element.GetEndProperty()`）则正常（ConfigEditorUITK.CreateList/编辑窗口均用此模式）。症状在"资产恰好被选中"时立即暴露，平时静默。

### 7.2 VisualElement.Bind() 扩展方法不可用（CS1061）

Tuanjie 中 `Bind()`/`PropertyField` 的 UITK 绑定扩展在 **UnityEditor.UIElements** 命名空间（标准 Unity 同款但 IDE 默认 using 不会带上）。新写 Inspector/窗口报 CS1061 时补 `using UnityEditor.UIElements;` 即可。

### 7.3 编辑器窗口换游戏字体

`root.style.unityFontDefinition = FontDefinition.FromFont(font)` 在根元素设一次即可全树继承（UITK 字体继承）。字体源文件用游戏 TMP 字体对应的 ttf（`TextMesh Pro/Resources/Fonts & Materials/zh-cn.ttf`，即 zh-cn SDF 的 m_SourceFontFile）；LoadAssetAtPath 失败时静默保持默认字体，勿因字体缺失抛错。封装：`ConfigEditorUITK.ApplyGameFont(root)`。

---

## 9. 桥接脚本僵尸循环：on-demand 导入占死主线程（2026-08-21）

### 现象
编辑器"导入卡死"假象：主线程忙碌 15+ 分钟无响应，但 Editor.log 仍在持续滚动——同一批 8 个至冬堡 ogg（同 GUID）被反复 on-demand 导入。看似"慢"，实为死循环。

### 根因
上个会话经 execute_csharp_script 跑的 [FillBGM] 位置 BGM 填充脚本：磁盘上 8 个新 ogg 尚未入库，脚本内"补导缺失音频 → 二次填充"循环未收敛，重跑 34 轮。每轮对每个 ogg 的加载都触发一次 on-demand 导入 + 全量 Asset Pipeline Refresh（~2.5s），单文件 ~12s——主线程被无限占据。与 §8.2.1 的"桥超时自动重试"同族不同源：这次是**脚本内循环**（Phase 1 日志仅出现 1 次、Phase 2 日志出现 34 次可证），更隐蔽——日志持续推进、CPU 缓涨，容易误判为"导入慢"而一直等。

### 诊断通道（主线程卡死时唯一可用）
- `unity_job list`：走后台线程，主线程僵尸也能响应（用于排除桥自身挂起）
- Editor.log 尾部分析：时间戳是否推进 + 内容是否重复（**同 GUID 反复导入 = 循环**）
- `Get-Process` 间隔几秒采样两次 CPU：区分"真死"（CPU 不动）与"慢/循环"（CPU 缓涨）
- **读 Editor.log 必须 `-Encoding UTF8`**：PowerShell 默认按 GBK 读出乱码，会误判日志内容

### 恢复流程（已验证，磁盘成果无损）
1. `Get-CimInstance Win32_Process` 按命令行锁定 `-projectPath` 指向本项目的**主编辑器** PID（勿杀 ImportWorker/Hub/Licensing，它们随主进程自动退出）
2. `Stop-Process -Force` 杀主编辑器
3. 重启编辑器：Library 中已完成的导入与已保存的 .asset 修改**全部保留**（本次 8 个 ogg 已入库、PositionConfig 填充已落盘，重启后直接可用）
4. 落盘验证用 `git diff`（本次 clip 引用 27→35，GUID 与导入日志逐一吻合）；**不要用文本 GUID 检索**——Tuanjie 加密 meta GUID 机制下 meta 里是密文，必然误判"零引用"

### 规范（防复发）
- execute_csharp_script 脚本**禁止在循环里触发 on-demand 导入**（加载未入库资产）。大量新资产先让编辑器自然 Refresh 一次性入库，填充脚本只读写已导入资产、单轮跑完
- 填充/修复类脚本必须可收敛：跑完即返回并断言结果，不写"未成功就重试"的循环——失败原因（如本次"匹配不到文件"）应打日志退出，由人决定下一步

---

## 23. SaveAsPrefabAsset 往返污染场景序列化（PaimonInGameRoot.prefab 化实证，2026-08-27）

### 现象
把场景物体收进临时公共根 → `SaveAsPrefabAsset` → 还原层级后，场景 git diff 出现 327 行 RectTransform 序列化噪声（m_AnchorMin 0.5→0、SizeDelta 100→0 之类）。

### 根因
"收进临时父物体→还原"的 Parent/Reparent 往返本身会改写 RectTransform 锚点/尺寸序列化值，即使代码逻辑未动。

### 修复与规范
- 任何"临时改层级→存 prefab→还原"操作后，git diff 场景必须逐类检查：非零 diff 且全为锚点/SizeDelta 类行=直接 `git checkout` 场景 + OpenScene 强制重载（磁盘还原≠编辑器内存态，同 gic-pet skill 铁律 6）+ 抽查字段值确认无损。
- 噪声混进提交会污染历史（值级 diff 也会淹没真正的改动）。

### 23a. 迁移防丢值三则（2026-08-29 命名迁移丢值事故，已修复）

1. "改默认值+重保存"路径会顶替一切场景值≠代码默认值的字段——迁移/批量改字段后必须 diff **值**而不只看键名；排查"早期正常现在坏"回归同法（工具 `.codely-cli/tmp/value_diff.ps1` 按块比值序列）。
2. 删除 FormerlySerializedAs 前必须按资产全量扫描旧键（Resources/ 下 prefab 不在场景重存范围，会成孤儿键丢引用）。
3. 编辑器工具引用运行时字段必须跟字段名走（字段改名后中文 FindProperty 静默断裂）。

---

## 24. Tuanjie SpriteAtlas API：Add/SetIncludeInBuild 是方法不是属性（2026-08-29）

`atlas.Add(objs)` / `atlas.SetIncludeInBuild(true)` 是 `UnityEditor.U2D.SpriteAtlasExtensions` 扩展方法，不是可赋值属性——编辑器脚本按属性直觉写法会编译失败。Atlas 清单与入图规则见 docs/20 §1.4。

---

## 25. .asset 外部编辑两陷阱（2026-09-02 安柏对齐实证）

### 25.1 内存滞留：外部改 .asset 后编辑器读回旧对象
编辑器运行中用外部文本替换改 .asset 后，LoadAssetAtPath 读回可能仍是**旧对象**：AssetDatabase.Refresh() / ImportAsset(ForceUpdate) / wait_for_idle 均未必触发重载。

**唯一可靠同步**：内存对象直接改（序列化属性/字段）+ EditorUtility.SetDirty + AssetDatabase.SaveAssets 写穿——磁盘对、内存旧时此法一并同步，幂等安全。

### 25.2 技能参数双编号：资产 key ≠ 本地化表 Id
UnitConfig.asset 的 customParams `key: N` 用 **SkillParamKey 枚举值**（15=C2MoveSpeed、36=C2EnergyLimit、37=StackLimit），与 SkillParamName 本地化表 entry Id 是**两套历史编号**（表里 C2MoveSpeed=13）——改资产 key 前必查 SkillParamKey.cs 枚举值，勿拿本地化表 id 当资产键（实证：StackLimit 误写 key:15，15 实为 C2MoveSpeed，读回 GetInt(StackLimit)=-1 抓出）。

### 规范
- 外部改 .asset 后一律编辑器读回断言（GetInt 默认值 -1 探测）；读回与磁盘不符时勿再信 Refresh，直接内存改+SaveAssets

---

## H. 桌宠 · Win32 · 双进程

## 16a. GetActiveWindow 后台启动返回 0——主游戏拉起桌宠的句柄竞态（"快速跳过启动动画后派蒙报错"，2026-08-30）

### 现象
主游戏启动期（用户按键快速跳过 Splash）拉起桌宠进程后，桌宠报 `未取到窗口句柄，窗口改造失败`，随后 `PetChatUIController.Update` 每帧 NullReferenceException 刷屏（单会话 9.6 万条）；桌宠显示为带边框普通窗口（无透明/置顶）。

### 根因（两个叠加）
1. **`GetActiveWindow()` 语义误用**：它返回*调用线程消息队列的激活窗口*——桌宠进程在后台被拉起、焦点一直在主游戏窗口（用户正按键跳动画）时，桌宠自己的窗口从未被激活 → 返回 IntPtr.Zero。这是颗从立项起就存在的隐形雷：手动启动桌宠（窗口天然获得焦点）永远不会踩到，"主游戏拉起+用户抢焦点"才触发。
2. **Start() 提前 return 吞掉后续接线**：旧代码句柄失败就 return——把与 Win32 窗口毫无依赖关系的 `接聊天()` 一起吞了（聊天只依赖 Unity Canvas）→ 聊天 UI 无 Canvas → Update 裸炸。**Start 里的 return 会跳过其后全部初始化——可选功能必须放 return 之前或独立 try-catch**（宿主 Awake 防泄漏同款教训）。

### 修复与规范
- 句柄获取三级化（`PetWindowController.acquireWindow`）：①`GetActiveWindow`（有焦点最快）②**`EnumWindows` 按进程 PID+可见+标题=产品名找本进程主窗口（焦点无关，根治手段——Unity 播放器主窗口标题=Application.productName）**③窗口创建晚于 Start 的竞态→协程每帧重试 5s。
- `接聊天()` 挪到窗口改造之后但**不受其失败影响**：窗口改造整体失败=普通带边框窗口+聊天照常（降级而非瘫痪）。
- `PetChatUIController.Update` 开头 `_canvas == null` 防御 return——宿主接线前恒静默。
- **任何"取自己窗口句柄"的需求勿用 GetActiveWindow**（焦点依赖）；EnumWindows 按 PID 匹配是标准做法（VPet 同款思路）。

---

## 16. pet.json 密文双进程持久化两雷（"重启后设置里有 key 对话报未设置"，2026-08-29）

### 现象
导出构建后设置界面显示已设 key（主存档 petApiKeyCipher 有密文），但对话报未设置；重新点开 key 弹窗确认一次后才正常。

### 根因（两个叠加）
1. **编辑器会话 `PetPrefs.Save()` 恒跳过**（`#if !UNITY_EDITOR` 门）：设置写入密文走 `PetPrefs.Load().chatCipher = x; Save()`——编辑器里调试时密文从未落盘；且与构建共享 persistentDataPath 的场景下（编辑器设 key→构建版测试）构建版读到的 pet.json 里根本没有密文。
2. **跨进程陈旧缓存整体覆写**：桌面桌宠进程与主进程共享 pet.json（双进程铁律的共享通道）。桌面进程先启动→缓存了无密文的档→用户在主进程设置 key→桌面进程一次滚轮缩放触发防抖 Save()=**进程内陈旧缓存整体覆写 pet.json，密文被抹**。

### 修复与规范
- **"设置类"字段（密文/供应商索引）与"易变状态"（缩放/位置）走不同通道**：设置类经 `WriteChatCipher/WriteChatProvider` 磁盘读改写（保留其它字段含另一进程刚落的缩放）且**编辑器也生效**（无 #if 门——key 是玩家设置不是易变桌宠状态）；易变状态路径 `Save()` 落盘前**设置类字段一律取磁盘现值**（陈旧缓存防抹除合并）。
- **读侧同样直读磁盘**（`ReadChatCipher/ReadChatProvider`）：跨进程新鲜（另一进程刚写入立即可见）+ 天然"改 key 即生效"；聊天是低频操作，每请求一次小文件读+AES 解密开销可忽略。
- 排查"设置里有 X 但运行时说没有"类问题：先分清**两个存档域**（主存档 vs pet.json）与**两个进程**——显示走主存档、桌面进程读 pet.json，中间靠设置界面同步；同步点断在哪一环（编辑器跳过/缓存覆写/读缓存）用"删 pet.json 后只设 key 不做其它操作再查文件"定位。

---

## 17. 聊天输入期冻结物理收尾=永久拎起姿势+视线失联（2026-08-29 两形态同坑）

### 现象
①派蒙头不再跟踪鼠标；②拖拽后放下反应还没播就单击开对话→永远卡在被拖拽后的姿势。两症状同根。

### 根因
宿主拖拽轮询的"聊天输入期"分支整体早退（防输入焦点误触拖拽），**把物理收尾轮询也一并跳过**：`dragPhysics.IsActive`（松手后的四肢弹簧收尾期）永真 → 行为层 Update 恒走 `dragPhysicsPhase`（Drag01 拎起动画循环 + `Set视线静默(true)`）→ 永久拎起姿势 + 视线层静默（头不跟鼠标）。输入条若常开（发送后保留），冻结无限期。

### 修复与规范
- **帧序铁律：物理推进（松手/收尾）在交互轮询里无条件先行，聊天输入门控只拦"新拖拽起手/单击判定"**——两形态（PetInGameHostController.dragPollFrame / PetWindowController.DragAndClickFrame）同构重排。
- 桌面版同坑在补聊天时一并规避（物理块上移到门控前）；今后任何"输入期冻结交互"的新分支都不得包裹物理收尾帧。

---

## 30. TMP 字体"看似子集实为全库"——勿把烘焙字形表当字体文件覆盖度；图集多页开关才是 tofu 真根因（2026-09-07 实证 + 当日纠错）

### 现象
派蒙聊天回复大量"口"形 tofu（哪/儿、嗯/哈 等口语字重灾区）。初诊误判"zh-cn.ttf 按游戏文案子集化、集外字无字形"——**误诊过程本身是第一坑**。

### 根因（文件级 cmap 纠错后）
- zh-cn.ttf（SDK_SC_Web，MD5 与原神安装 MiHoYoSDKRes\...\font\zh-cn.ttf 逐字节一致）是 **11MB 大字库**，文件级 cmap 口语字（哪儿嗯哈①…）**全有**
- 真根因：zh-cn SDF 资产 **isMultiAtlasTexturesEnabled=False** + pointSize=90 下 1569 字已把单张 4096² 图集烘焙到极限 → 运行时 Dynamic 补字必失败 → 渲染 tofu
- **诊断铁律：TMP_FontAsset.HasCharacter 测的是烘焙字形表，Font.HasCharacter 测的才是字体文件 cmap——两层不可混淆**（此前"缺 56 字"测了前者层，错判字体死刑）

### 修复与规范（2026-09-08）
- 开 isMultiAtlasTexturesEnabled + 预烘 77 个对话高频字（字形 1646、图集 2 页）——Dynamic 补字恢复工作，tofu 根治
- **建 Dynamic 字体资产必开多图集**（pointSize=90 的单张 4096² 约 900~1500 字即满，全量烘焙+动态补充是必炸组合）
- 人设去特殊符号（v2.1）保留为附带防御：模型会模仿 system prompt 的符号风格，①「」 类即使能兜底显示也破坏观感，禁令依然成立
- 项目字体全量统一 zh-cn SDF（2026-09-08 用户拍板）：InputPopupDialog/CoopScreen 原 SourceHanSans SDF 引用（m_fontAsset+m_sharedMaterial 双形态）已切至 zh-cn SDF；SourceHanSans SDF 资产留库无引用

---

## 31. 反射拿 Unity 字段判空必须 as 成具体类型——object 层 .NET null 比较认不出 fake null（2026-09-09 命座图标接线两次反转实证）

### 现象
编辑器脚本反射遍历 UnitConfig 技能条目给空 icon 赋值：目标条目明明是"未接线"（icon 序列化为 fileID:0），守卫 `iconF.GetValue(s) == null` 却恒为 false → 赋值分支永不执行（wired=0 静默失败）；同一批数据的另一个诊断脚本用 `GetValue(s) as Sprite; if (icon == null)` 却正确判空——两个脚本对同一字段得出相反结论。

### 根因
Unity 的 `UnityEngine.Object == null` 是**重载运算符**：missing/空引用反序列化产物（fake null，fileID:0/0 guid 引用）在 Unity 比较下等于 null。但反射 `FieldInfo.GetValue()` 返回 `object`，`object == null` 走 .NET 引用比较——fake null 是一个真实存在的伪装对象，引用非空 → 判"有值"。

### 规范
- 反射取 Unity Object 字段后**立即 `as Sprite`/`as GameObject` 等具体类型再判空**（具体类型的 == 编译绑定为 Unity 重载，fake null 正确识别）
- 遍历判断"字段是否为空引用"的诊断脚本同理；`GetValue` 结果直接 `??`/`== null`（object 语境）判 Unity 字段 = 误判
- 本项目 icon 空引用即 fileID:0 形态（fake null），任何"批量给空引用赋值"的桥脚本都先按本条自查守卫写法

---

## 32. Prefab 实例引用编辑不持久化 + flag 文件自愈协议（2026-09-05 背包页签迁移两次实证）

### 现象
对场景中 prefab 实例的组件做 C# 赋值（sprite/color/GO 改名）+ SaveScene，部分修改不持久化（新增对象与字段覆写可持久化，m_Sprite/m_Color/m_Name 赋值丢失）——疑与 Additive 加载后 prefab 资产先被 SaveAsPrefabAsset 重建的同步时序有关。

### 对策
1. 实例级修引用优先**内容替换法**——不动 override，直接换被引用文件内容（guid/meta 不变，零风险）。
2. 必须动实例 override 时走 YAML 手术：备份→删块→删 PrefabInstance 修改项→校验（scene-local 无 guid 的 fileID 引用必须可解析到块；跨文件 fileID: 21300000/11500000/100100000 等子资产引用合法，勿计为悬空）→留 flag 自愈让 Unity 序列化器最终验证。
3. 校验 dangling 时区分场景内引用与跨文件子资产引用，否则 700+ 误报。

### flag 文件+InitializeOnLoad 自愈协议（无 execute_custom_tool 时的批量场景编辑通道）
写 `.codely-cli/tmp/<ToolName>.run.flag` → 编辑器下次刷新自动执行并写 result.txt；用户全屏应用时 SetForegroundWindow 偷不到焦点、refresh 不触发，flag 留到下次刷新自愈；**Play 期不消费 flag**（AutoRunHook 守卫，退场后下次刷新自愈）；编辑器窗口标题 "gic - 场景名" ≠ Play 状态判据；**编译失败时旧程序集钩子仍会消费 flag 跑旧版**——重跑前确认编译通过。

---

## 33. 祈愿事件必须延一帧发（AutoRunner/PlayerObserver 漏第一发，2026-09-07 实证）

WishDrawController 祈愿期事件（如 `OnIntertwinedAimStart`）要给 AutoRunner/PlayerObserver 消费时，必须**延一帧经 InputCoroutine 发**——两者都在 StartWish 返回后才挂订阅，StartWish 内同步发会漏第一发。

**规则**：事件订阅方晚于触发方挂载时（同帧构造顺序），跨对象事件一律延一帧发。派蒙祈愿反应扩展规则表见 docs/19 §6.5；机制细节见 docs/12 §6.7。

---

## 34. AI 生成分段产物（is_segmentation）URL 404 NoSuchKey——白底图+本地泛洪抠图绕过（2026-09-12 实证）

generate_image 走 `is_segmentation=true`，任务 completed 但产物落在 `aigc/segmented/*.png`，直链 GET 永远 `NoSuchKey`（两次任务+间隔重试+files/ 路径探测全 404）——服务端分段上传链路坏，非本地网络问题。

**绕过**：改出**纯白底**图（is_segmentation=false，提示词强调"completely pure flat white background, no shadow"），本地像素级抠图（Unity 编辑器脚本 Texture2D.GetPixels32 + 从四条边 BFS 泛洪近白连通域置 alpha 0，只清与边框连通的白色保住物体内部高光，再按内容 bbox 裁剪）。实装于战斗草簇透明图：Assets/Art/Battle/Textures/battle_grass_tuft_raw.jpg → battle_grass_tuft.png。

**规则**：需要透明底的 AI 素材一律白底生成+本地泛洪抠图，不再走 is_segmentation 分段链路；抠图属像素级客观处理（非识图判定），可信。

---

## 35. 编辑器 Play 测试会被 Boot 启动链异步屠场——必须等链走到 MainHall 再加载被测场景（2026-09-12 实证）

编辑器活动场景=Boot 时进 Play，Boot→SplashScreen→MainHall 生产启动链自动异步推进，每步 Single 加载会**销毁一切已加载场景**。桥脚本里 LoadSceneAsync(被测场景, Additive) 后若被测逻辑耗时超过启动链（约 3-5s），被测场景会被链的 Single 加载屠掉——表现为"对象已销毁但仍访问"（StartCoroutine 抛 The object has been destroyed）。

**规则**：exec_runtime_script 驱动场景级测试时，先等 `MainHall` 出现在已加载场景清单（生产栈就位、链停止推进），再注入配置/加载被测场景；对已捕获引用先做 Unity 假 null 判活。战斗开局端到端测试即按此模式（BattleLaunchConfig.Prepare 注入 → Additive 加载 BattleScreen → Close 验证回 MainHall）。

---

## 36. 桌宠构建无 Addressables 运行数据——触 Localization 必报错链；桌宠进程换血必须验 StartTime（2026-09-12 实证）

**症状**：桌宠构建产物（Builds/PetSpike）启动即报错链：`Invalid path in TextDataProvider: .../StreamingAssets/aa/settings.json` → `No Location found for Key=Locale` → `SelectedLocale is null. Could not load table.`。功能无损（全部 fallback 兜底），纯日志噪音——自 2026-08-28 聊天 UI 落地起一直存在，2026-09-12 用户拉日志才发现。

**根因**：PetSpikeBuildTool 只 BuildPlayer 不做 Addressables 构建 → 产物无 aa/settings.json；PetChatUIController.GetLocalizedText（placeholder/busy/notWired 三键）在 WireChat 建 UI 时同步调 LocalizationSettings.GetStringDatabase() → 触发 Unity Localization 自动初始化 → Addressables 引导必败 → 报错链。

**修复**：GetLocalizedText 首行加 `if (PetMode.Enabled) return fallback;`——桌宠进程直接走 fallback 文案不碰取表；游戏内形态（编辑器/主进程，有 Addressables 数据）照常本地化。PetWishAutoRunner.Localize/CardName 无需守卫（仅主进程执行路径）。验证=新进程 Player.log 报错链归零（error lines: 0）。

**连坐陷阱——进程换血假阳性**：杀旧进程+Start-Process 后用 `(Get-Process gic) -ne $null` 判"成功"是**假验证**：Stop-Process 可能静默失败（旧进程存活），新实例被 PetSingleInstance 互斥（"桌上已有派蒙，本实例退出"）立即退出——True 来自旧进程。**规则**：换血三步=①杀后验证 `gic 进程数=0` ②启动后验证**新进程 Id/StartTime=当下** ③读日志证据时先核栈帧行号与当前代码一致（本次靠 PetChatUIController.cs:525≠新代码 529 识破日志来自旧构建）。

---

## 37. 面板化三连陷阱：Instantiate 尖峰帧吞入场动画 + 销毁必须打面板根 + 起始态必须 OnShow 同帧设（2026-09-12 实证，P2 回归用户目检发现 ×2）

**现象**：①面板打开无入场动画（瞬间完成），关闭退场动画正常；②退场动画播完后界面仍残留在屏幕上；③（同日第二次回归）点击打开时屏幕闪现一帧完整界面，随后才从偏移位滑入。

**根因①**：面板制下 `Resources.Load + Instantiate` 同步发生在打开帧（大尖峰帧）；Start 在下一帧执行，入场协程首轮 `elapsed += Time.deltaTime` 取到**尖峰帧时长**（常 >0.2s 动画时长）→ while 直接跳出=入场瞬完成。旧场景制为异步分帧加载，Start 跑在正常帧上无此问题。

**根因②**：面板 prefab 结构=`面板根{Canvas, ScreenBase 脚本子物体}`，弹出分支 `Destroy(entry.Instance.gameObject)` 只销毁了脚本子物体——Canvas（UI 内容）残留在层级容器下继续渲染。组件级断言（FindObjectsByType 计数=0）全绿但视觉残骸——**断言盲区实证**。

**根因③**：prefab 序列化态=完成态；Instantiate 帧 OnEnable/OnShow 同步跑、**Start 在下一帧帧首**，只把"设偏移+alpha=0"放 Start → 首帧渲染出完成态=闪现一帧。场景制 Start 先于首帧可见渲染，无此问题；WishScreen 的"Awake 设偏移"即本纪律既有先例。

**规范**：
- 面板入场动画协程**首帧 `yield return null`** 再开始计时（skill gic-new-screen 已入纪律；后续迁移屏同配方）
- 面板销毁以 `ScreenUnit.PanelRoot`（OpenPanel 实例化时记录）为准；回退路径沿层级**上溯到层级容器为止**，禁用 `transform.root`（会走到 GameScene DontDestroyOnLoad 场景根=灾难性误删）
- **入场起始态必须在 OnShow（实例化同帧）设置**（CacheAnimationPositions+SetEntryOffsets；PlayEnterAnimation 保留幂等兜底）
- 面板级冒烟断言必须含"层级容器 childCount"维度（开=1/关=0）与"动画真在播"时点断言（开面板 100ms 时 Entering 锁仍持有）——组件级断言不足以证明视觉正确

---

## 38. 同步 Instantiate 尖峰帧 → 全屏闪烁（间歇性）；面板池化三件套（2026-09-12 实证，冷热实测）

**现象**：面板打开瞬间整个画面闪烁一下，**间歇性**（有时正常）。

**实测取证**（逐帧 deltaTime 采样）：冷打开帧 **285.9ms**（基线 6-24ms）；热重开仅 38.1ms——**冷/热缓存交替=间歇性的谜底**。长帧期间背景视频/视差层跳帧=用户可见的全屏闪烁。

**修复演进（三件套，全部进 UIManager PanelHost）**：
1. **池化**：面板关闭不再 Destroy 而是 SetActive(false) 入池；打开复用池中实例（重开 11.6ms）。**池化连坐 bug：`isClosing` 防重入标志入池后未复位 → 重开面板永远关不掉**——RaiseShow 必须复位。
2. **渲染态预热**：只暖物体（inactive Instantiate）首开仍 157.4ms——TMP 网格/字形图集/贴图上传发生在**首次可见渲染**；预热须 alpha=0 激活两帧走完整渲染管线再入池 → 首开 74.4ms。
3. **摊开成本**：预热泵在 MainHall 就绪后逐屏实例化（每屏间隔 30 帧），尖峰摊进大厅空闲帧。

**规范**：
- 面板打开类"闪一下/卡一下"问题先做逐帧 deltaTime 取证（冷热对比），勿凭猜测修
- 面板池化后生命周期变化：**Start 只跑一次**——每开一次的动作（音乐 push/入场动画/选中态/值刷新）必须挪 OnShow，一次性 wiring 落 OnInit；`isClosing` 由 ScreenBase.RaiseShow 统一复位
- 可关闭注册随池化改为每开一次（ScreenBase.RaiseShow 自动 RegisterClosableSelf，幂等）+ OnDisable 注销（隐藏面板不再接走 ESC）
- **池化锁保险丝必须下移 OnDisable**（秒关锁泄漏实证）：入池 SetActive(false) 会打断动画协程，入场动画持有的 Entering 锁随协程死亡而悬空——原 OnDestroy 四件套的 PopAll 对永不销毁的池化面板不再触发；ScreenBase.OnDisable 统一 PopAll（场景销毁路径双触发，幂等），各屏入场协程同时补 isClosing 提前跳出（纪律③落地）
- 冒烟断言同步升级：关闭断言改"活跃子物体=0"（池实例以隐藏态留在容器下，childCount 含隐藏不再归零）；二次关闭断言必须含（isClosing 复位回归）；**秒开秒关×3 轮锁零泄漏**（快关打断入场动画的回归模式）

**2026-09-21 泵时序重排（方案 B）**：开泵条件自"MainHall 就绪+60 帧"改为"Splash 就绪+30 帧"——Instantiate 摊进启动动画期，进大厅即全暖（进厅 3 秒内开面板不再吃冷开尖峰）；泵未完遇根转场挂起（SceneTransition 锁检测，Single 加载/预载激活/Additive 根切换全路径覆盖、失败路径不漏 Pop），转场毕再顺延 60 帧避开大厅入场动画头；渲染态两帧窗补 blocksRaycasts=false（CanvasGroup alpha=0 **仍拦截射线**——UGUI 陷阱，隐形面板可能吃掉 Splash 的跳过点击）；桌宠形态直载 PaimonPet 等不到 Splash=泵挂起，与旧版等 MainHall 同款安全。

---

## 38b. UIBlur 毛玻璃双层的渲染顺序陷阱（2026-09-12 实证，"画面反而更亮了"）

**现象**：毛玻璃拆双层（变暗层+纯模糊层）后，界面比拆层前**更亮**——变暗层失效。

**根因**：UIBlur shader 片元输出 `col.a = 1.0`（Alpha 混合下=**完全替换**其下画面）。遮暗层 BackDim 若排在模糊层 BackPanel **之下**，模糊层渲染时会把遮暗成果整个替换成"纯模糊无变暗"——等效于把 tint 丢了。

**规范**：双层顺序=**BackPanel（模糊，先渲染）→ BackDim（变暗，后叠上）→ 内容面板**；"blur×50%+黑50%（shader 内 lerp）≡ blur 全亮+黑 50% 叠加"的恒等式**只有遮暗层在上时成立**。skill 毛玻璃双层配方已写死顺序不可反。

---

## 39. 池化生命周期陷阱：动画目标位缓存必须幂等（P3 祈愿实证，按钮全消失）

**现象**：祈愿面板化后打开，大立绘/势力图标/介绍可见，但**抽卡按钮、关闭按钮、左侧切换卡池按钮全部消失**。

**根因**：池化时序下 `CachePanelPositions()` 被二次执行——Awake（预热实例化）缓存正确目标位并把面板移到偏移位；首次打开的 OnShow 里又调了一次缓存，此时面板在偏移位 → **偏移位（±panelSlideDistance）被覆写成"目标位"** → 入场动画 lerp 到"目标位"=三滑动面板永远停在屏幕外。立绘等独立 Fade 物体不属滑动面板故不受影响——症状分界线即根因指纹。

**取证方法**：用户报障后直接用 exec_runtime_script 反射读取当前 anchoredPosition 与缓存目标位——三个"目标"恰好是序列化位 ±200（=滑入距离），一键实锤。

**规范**：
- 动画目标位缓存的**唯一合法执行点是 Awake（预热实例化）**，OnShow 只做 SetPanelsToStartOffset（消费缓存），**严禁再缓存**
- 所有 CacheXxxPositions 类方法必须带 `_xxxCached` 幂等守卫（Settings 的 animationsCached 是正例；Wish 缺守卫 + OnShow 重复调用 = 双错齐踩）
- **位置断言是面板冒烟的必备维度**（§37 断言盲区补充第二例）：只断言 alpha/锁/容器数量查不出"动画到不了位"——必须反射断言 `当前 anchoredPosition == 缓存目标位` + 跨开关目标位零漂移
- 池化迁移 checklist 新增：OnShow 内每个方法调用逐个问"这个是消费缓存还是生产缓存？生产缓存的必须挪 Awake 或加守卫"

**§39b 连坐第二例（同日实证，"重开叠加两个卡池"）**：FadeOut 类协程被入池 SetActive(false) 硬杀时，**尾部的收尾动作（SetAlpha(0)+SetActive(false)）永不执行**——面板残留"半透明+activeSelf=True"，重开后叠在新选中面板上（用户序列：切到 Furina→关闭→重开=双卡池叠加）。运行时取证 `[5]act=True a=0.04` 一发实锤。**规范**：所有 Fade/Switch 类"协程尾部收尾"的显示物，OnShow 必须提供强制复位（CharacterPanelController.ResetHidden=StopAllCoroutines+SetAlpha(0)+SetActive(false)，WishScreen.OnShow 遍历全量归零）——收尾语义不能只依赖协程跑完，必须可被 OnShow 幂等重建。

---

## 40. "全局扫描断链图片并替换"方案不可行——序列化 null 即 fake-null（2026-09-13 缺失图兜底实证）

**现象**：为做"缺失图片兜底"设计全局守卫：面板打开时扫描子树，检测"断链 sprite"（fake null：`!ReferenceEquals(s,null) && s==null`）并替换为兜底图。一跑冒烟，设置面板 **11 处合法纯色块 Image 被误伤**（Dropdown 模板 Item Background×4、Slider Handle×4、BackDim 遮暗层）——全部被换成人脸兜底图。

**根因**：**prefab 序列化保存的 sprite=null 字段，加载后就是 fake-null 对象**（§31 fake-null 判定法反面印证：空引用反序列化产物="真实存在的伪装对象"）——与真正的断链引用（fileID 指向丢失资产）在运行时**完全不可区分**。本项目大量 UI 形态就是"故意无图纯色块"（靠 color 显色），全局扫描无差别替换必炸。

**规范**：
- 缺失图兜底只能**调用点显式接入**（MissingImageGuard.Assign/Ensure）：在"应当有图"的赋值处（立绘/名片/图标加载回调）显式调用——为空即兜底+拉伸填满（preserveAspect=false）；"故意无图"的纯色块不经过守卫，天然免疫
- **禁止**再做任何形式的"扫描-替换断链图"全局方案（含编辑器批量工具）；审计类需求只能做"报告不改动"
- 兜底资产放 Resources（同步加载保障）：`Resources/UI/missing_image`（548x533，用户指定的醒目图）
- **2026-10-06 追拍「所有期望显示但实际缺少时都渲染此图代替」=全内容位点接入**——已接清单：技能图标（SkillIconView.InitWithData 中央单点，含战斗键/背包/详情）+移动键图标（BattleHud.ApplyMoveButton）+立牌纸片人（UnitView.Create——Ensure 经 bounds 换算拉伸到标准立牌高）+Buff 徽章（UnitView.RebuildBuffBadges——未知类型照常显示占位徽章）+附着图标（BattleOverheadBars）+头像牌（执行预览 CreateEntry/拖动瞄准头像盘 BuildDragAvatarGrid）+卡面（UnitCardViewStrategy 立绘既有/ItemCardViewStrategy 物品图/CardViewStrategyBase.ApplySkinTo 皮肤切换）+物品详情（ItemDetailPanel）+物品计数条（ItemCounterChip.InitItem——空图标不再隐藏图标位）+祈愿角色面板元素/势力图标（CharacterPanelController）。**不经守卫**：程序化 UI 镀层（拖动盘贴图/弧光贴图/光柱/聊天气泡=自带降级链）+既有专属降级（箭矢素材缺失=白光条 Warn，勿当 bug 修）。**新内容图显示点接入纪律**：赋值处走 Assign/Ensure（勿裸 `.sprite=`）——全局扫描方案仍是禁区

---

## 41. 手势识别器新特性必须带"未就绪输入"负路径断言——默认 struct 字段会产出垃圾基准（2026-09-13 P2 回归实证）

**现象**：P2 Map 迁移后用户目检报"拖拽被判定为缩放"——单鼠标拖地图全程变成缩放，pan 失效。

**根因**（两个叠加）：①PinchRecognizer 未限制指针类型，把鼠标(id=-1)追踪为第一指；②P2 新加的"晚起手"重试在 `State==Possible` 的 Moved 分支无条件调 `TryBegin()`——此时 `_id1` 从未追踪，**`_p1` 还是 struct 默认值 `(0,0)`**，`Distance(鼠标位,(0,0))`≈900px 轻松越过 1px 门槛 → 单指针"捏合"宣胜，仲裁杀掉 Drag，缩放比按"到屏幕原点的距离"疯变。36 组合成断言全绿没拦住：**"晚起手"只测了双指路径，没测单指在屏的负路径**。

**规范**：
- 识别器新增判定分支时，必须补"**输入未就绪**"负路径断言（追踪指针数不足/字段默认值参与计算）——struct 默认值（Vector2.zero 等）不会报错，只会产出**貌似合法的垃圾数值**
- 多指手势（Pinch 类）限定 `PointerKind.Touch` 才追踪（鼠标不参与捏合=原 Map/pet 语义；桌面档混指捏合从未是需求）
- 判定函数入口加"就绪铁闸"（`if (_id1 == int.MinValue) return;`）双保险——即使调用点写错也不自起手
- 测试断言的**求值时序**要在事件序列各阶段分开取值（本次 R6 把中途断言放在发完 Ended 后求值，又造成一次假失败）

**修复**（`PinchRecognizer.cs`）：`e.Kind != Touch` 一律不追踪 + 晚起手分支加 `_id1 != int.MinValue` 前置 + `TryBegin` 就绪铁闸；负路径断言 R1（单指移动不自起手）/R2（鼠标零追踪）入回归集。

---

## 42. RectTransform.rect 与 anchoredPosition 空间错位——贴屏边时桌宠输入条/气泡被钳进画布中带（2026-09-13 P4 目检实证，§39 活体诊断法）

**现象**：游戏内派蒙拖到画面边缘后单击，输入框出现在屏幕中部（x≈1297）而非模型脚底；派蒙在屏幕中部时输入条也偏左 ~290px（轻微未被察觉）。

**诊断**（exec_runtime_script 反射取证，游戏运行中）：锚点链全部正确（ChatFootAnchor=(2796,443) 跟随模型，输入条 y 精确=foot.y-20 ✓），但输入条 x=1297——**现场复算 Clamp(foot.x=2796, min, max)=1297 逐位复现 bug 本体**：min/max 来自 `(_canvas.transform as RectTransform).rect`——根画布 pivot 恒居中，rect 是**枢轴中心局部空间**（xMin=-1587, xMax=+1587, center=0）；而锚点/anchoredPosition 是**左下锚绝对空间**（0..3174）。中心空间钳左下空间锚点：屏中(1587)→钳到 1297 偏左 290px；贴右缘(2796)→钳到 1297=屏幕正中。气泡钳制同病。**为 2026-09-12 桌面边缘自适应引入的预存 bug**（非 P4 回归——in-game 路径当年"假设天然正确"未测贴边）。

**规范**：
- 避让/钳制 bounds 必须与被钳对象**同空间**：uGUI 里 anchoredPosition 是锚定空间，画布自身在锚空间恒为 `Rect(0,0,w,h)`；`RectTransform.rect` 只在"看局部尺寸"时安全（width/height 恒对），**取 xMin/xMax/center 参与跨对象运算前先想清楚空间**
- 探针复算是实锤利器：现场复现 Clamp 公式→与实际值逐位吻合→根因自证（§39 方法论第二次胜利）
- 修复在源头归一（PetChatUIController.Update 产 canvasRect 处），不在各钳制点打补丁；桌面 override 契约本就是左下空间（入参只取宽高），源头归一后两形态一致

---

## 43. 预热守卫横跨两帧窗口：用户 Open 的面板被连带跳过注册 + 冒烟工作流两条（2026-09-13 联机动画冒烟实证）

**现象**：MainHall 就绪后 ~1.5s 打开联机面板，Console 报 `[UIManager] Coop 打开后未自动入栈（OnEnable 注册链异常）`——面板开了但 `IsOpen=false`：ESC/GoBack 对它失效整个会话、Single 加载自动入池也漏掉它（僵尸面板悬浮在战场之上）。冒烟的连带 FAIL 全部源于此。

**根因**：`UIManager._prewarming` 是**全局布尔**，旧写法从 Instantiate 一直持到渲染态预热结束（含两个 `yield return null`）——泵实例的 OnEnable 只发生在 **Instantiate 同步瞬间**（prefab 根默认 active，之后的 `SetActive(true)` 是 no-op），而两帧 yield 窗口期间**用户代码照常运行**：用户 `Open` 走"池空回退同步实例化"→ 新面板的 OnEnable 撞上仍为 true 的全局标志 → 注册被连带跳过；且此刻泵还没把自建实例放进 `_panelPool` → 产生双实例（用户的一份未注册成僵尸，泵的一份闲置在池里）。

**规范**：
- **注册跳过守卫只覆盖 Instantiate 原子窗口**（set 后、首个 yield 前清）：同步调用期间用户代码不可能穿插，守卫精确命中泵实例唯一的 OnEnable；两帧渲染态预热窗口必须放开（泵实例此后无新 OnEnable，用户 Open 照常注册）。
- "预热期跳过注册链"类全局标志，写之前先问：**这个窗口里还会发生谁的 OnEnable/OnDisable？** 含 yield 的窗口 ≠ 原子窗口。
- 面板冒烟必含 `IsOpen(面板)` 断言——"实例激活"≠"已入栈"，未入栈的面板一切栈语义（ESC/GoBack/自动入池）都静默失效。

**冒烟工作流两条（同日实证）**：
- **exec_runtime_script 完成后编辑器留在 Play 模式**——连续两个 runtime 脚本会在**同一 Play 会话**里跑（面板栈/网络连接/场景全部残留：第二个脚本的"等 MainHall"瞬过、`Open` 报"已打开，重复忽略"）。需要干净会话时先 `unity_editor stop` 再跑下一个。
- 锁类断言若 FAIL，**先反射倾倒 InputManager._inputLocks（Owner+Reason）再推理**——本日 3 个假 FAIL 靠锁清单直接排除了"代码泄漏"假设，实际是断言时机（锁在动画完成帧稍后弹出，`fill>=1` 即断言太早）；AnimationCurve 尾段缓出时"断言间隔帧数跳变"是曲线特性不是卡顿。

---

## 44. 切换动画进行中的同态直刷竞态——离房无退场+列表闪现重扫（2026-09-13 用户目检实证）

**现象**：联机界面退出房间时房间页**瞬间消失无退场动画**；切到列表页时列表**整屏闪现后被拉回起始态重扫一遍**（用户报"抖动"）。

**根因**：离房路径对 `ReturnToDiscovery` **双触达**——`OnLeaveRoomClick` 里 `_network.LeaveRoom()`（StopHost 同步触发 `OnClientDisconnected` 回调→`ReturnToDiscovery` ①）之后紧接直调 `ReturnToDiscovery()` ②。①启动切换动画（旧面板扫出→刷新→新面板扫入），②以**同态**再次进入 `SetRoomState`——同态走"即时 RefreshUI"分支，在动画进行中 `SetActive` 切换 + `SnapAllPanelsToRest` 复位半途动画：房间页被瞬间隐藏（退场腰斩）、列表页先被复位成完成态整屏可见（闪现）、约 0.125s 后又被动画的 `SetEntryOffsets` 拉回起始态重新扫入。旧场景制时代无动画，同态双刷无害；引入切换动画后即刻可见。

**修复**（CoopScreen.RoomFlow.SetRoomState + Animation.SwitchPanelRoutine）：
- `SetRoomState` 首行吞掉"**同态且切换动画进行中**"的刷新（`oldState == newState && _switchRoutine != null → return`）——运行中动画的 applyState 会在正确时序收口本次状态（SetActive/内容/按钮文案一个不漏）；无动画进行时同态照常即时刷新
- `SwitchPanelRoutine` 的 `finally` 里 `_switchRoutine = null`——句柄即"进行中"标志，完成/被中断都归位

**规范**：
- 状态机带切换动画后，**同态重复刷新必须与动画互斥**：要么吞掉（由动画收口），要么让动画响应——绝不能让第二条路径直刷 SetActive/复位
- "双触达"型状态入口（网络回调+直调并行）是竞态重灾区——给状态机引入动画前先枚举全部触达路径
- 冒烟断言要判**病灶帧**（如"两面板同时激活且新面板满 fill"——修复前必现、修复后不可能），而非笼统的 fill 峰值（入场正常完成态/曲线尾段 ≥0.999 会造成假阳性，本日两轮假 FAIL 实证）；逐帧时序断言（激活时刻先后、首帧 fill 值）比瞬时值断言可靠

---

## 45. 全屏 UI prefab 根 RectTransform 零尺寸——子节点"屏幕中心原点"坐标全体错位（2026-09-13 联机加载页布局实证）

**现象**：原神式加载页（LoadingOverlay.prefab）词条文案与七元素图标全部挤在画面顶部/顶边之外，徽标却在中下——与设计（徽标中央、词条其下、元素行底部横贯线）完全不符。

**根因**：prefab 根节点的 RectTransform 为**零尺寸**（anchorMin=anchorMax=(0,0)、sizeDelta=(0,0)、pivot=(0,0)，锚在父画布左下角一点）——程序化摆子节点时按"屏幕中心为原点"给的 anchoredPosition（TipTitle y=468、元素行 y=634 等）全部相对这个 0×0 参照系定位，整体错位。`Instantiate(prefab, uiRoot.transform, false)` **不会自动纠正根 RectTransform 的锚点/尺寸**——prefab 里是什么就是什么。

**规范**：
- 新建全屏覆盖类 UI prefab（加载页/结算页/过场黑幕等），**根 RectTransform 必须显式设全屏 stretch**：anchorMin=(0,0)、anchorMax=(1,1)、sizeDelta=(0,0)、anchoredPosition=(0,0)——脚本创建同理（`GameObject.AddComponent<RectTransform>()` 的默认值就是零尺寸锚点）
- 诊断"子节点群体错位"先读根节点 RectTransform（anchor/size/pivot），不要先怀疑子节点坐标值本身
- 交付 UI 布局类改动时，读回断言应包含根节点锚点（本次靠 dump 全树 RectTransform 一次定位）

---

## 46. 程序化重组 UI 层级的三条 UGUI 陷阱（2026-09-13 加载页逐像素填充实证）

**①子节点 SetParent 进新容器时 anchor 参照系不迁移**：原相对画布的锚（如 y=0.06="从底 6%"）移进 56px 高的 BottomBar 层后变成"距层底 3.4px"——整行图标被挤出层底边缘。**迁移层级必须逐节点重设层内锚**（y=0.5 居中等）。

**②单边锚点节点的 pivot 必须与锚边一致**：动态宽度节点锚父左缘（anchorMin.x=anchorMax.x=0）时 pivot 默认 (0.5,0.5) 会让宽度增长以**中心**为轴对称外扩——RectMask2D 裁剪窗口（LitClip）一半跑到界外（实测 rect[-332,+332]）。**左缘锚定取 pivot=(0,0.5)**。

**③inactive 对象不能 StartCoroutine**：`d.StartCoroutine(...)` 在 `d.gameObject.SetActive(false)` 状态下直接报 Error（Coroutine couldn't be started）——预热协程（激活两帧再隐藏）必须先 SetActive(true) 再 StartCoroutine。

**规范**：程序化 prefab 重构脚本默认带"迁移后逐节点重锚+pivot 复核"读回断言；预热型协程先激活后启动。

---

## 47. 协程嵌套宿主被清栈禁用腰斩——根切换转场的锁泄漏（2026-09-13 Additive 卸载拆分实证）

**现象**：开局转场 `yield return StartCoroutine(GameScene.SwitchRootScene(...))` 写在 CoopScreen 协程里，而 SwitchRootScene 中途 `PoolAllForRootSwitch` 会 `SetActive(false)` 清栈面板——**宿主面板一被禁用，挂它上面的整个协程链（含 StartCoroutine 嵌套的 SwitchRootScene）当场腰斩**：旧根 UnloadAsync 永不执行（场景残留）+ SceneTransition 锁永不释放（后续退战被"场景正在切换中"拦截）。

**根因**：Unity 协程的生命周期=宿主 MonoBehaviour 的 active 状态；`StartCoroutine` 嵌套不改变宿主归属（谁 StartCoroutine 挂谁身上）。注释里写"嵌套协程宿主=GameScene 不受影响"是**意图**而非**事实**——实现必须显式 `GameScene.Instance.StartCoroutine(...)` 才真正挂到 GameScene。

**规范**：
- 转场/流程类协程**宿主选择是架构决策**：凡是会"干掉某些对象"的流程（清栈/入池/切场景），协程必须挂在流程中不会被禁用的宿主（GameScene/UIManager 等持久对象）上——`target.StartCoroutine` 显式指定
- 嵌套 `yield return StartCoroutine(other)` 只表达"等它跑完"，**不转移宿主**；宿主死则全链死
- 审查清单：协程内调用任何 SetActive(false)/入池/切场景的代码路径时，检查本协程宿主是否在受害名单里

---

## 48. C# 插值字符串孔内三元条件的冒号被当格式说明符——整程序集编译炸（2026-09-13 指令系统实证，并行会话协同修复）

**现象**：`GICLog.Info($"... {result.ok ? "✓" : "✗"} ...")` 直接编译失败，且报错形态是连续多条 CS1003 `',' expected` 指向后续行——极具误导性（看似换行/引号问题，实为前一行的孔内冒号）。当时堵死整个程序集，并行的另一 AI 会话做了最小语法修复（括号包裹）后才恢复。

**根因**：插值字符串的孔 `{表达式}` 内，**顶层的 `:` 分隔段被解析为格式说明符起点**（`{值:格式}` 语法）——三元条件表达式的冒号恰在孔顶层，编译器把 `✗` 当格式串吃掉后孔结构错乱。属语言解析规则而非风格问题；含内嵌字符串字面量的三元尤其易踩（孔内引号本身合法，掩盖了真凶位置）。

**规范**：
- 插值孔内写含冒号的表达式（三元 `?:`、字典索引、具名参数等）一律**括号包裹**：`{(result.ok ? "✓" : "✗")}`——括号使冒号退出孔顶层
- 疑似无关的连续 CS1003 串报错，先查同文件插值字符串的孔内是否有裸冒号
- 多会话并行时，他方对冲突文件做过的最小语法修复勿"顺手撤回"——修复本身就是对方在协调板上留的标记（语义零变化时保留）

---

## 49. 新增 MonoBehaviour 类经编辑器脚本写入 prefab——m_Script 被静默序列化为 {fileID: 0}，运行时 missing script 连刷（2026-09-13 指令补全实弹目检实证）

**现象**：编辑器脚本（`LoadPrefabContents` + `AddComponent<新类>` + `SaveAsPrefabAsset`）给 InputPopupDialog.prefab 写入建议行模板，创建与保存时**零告警**；运行时每次 `Instantiate` 报 "The referenced script on this Behaviour (Game Object 'SuggestRowTemplate') is missing!" 逐行连刷，`GetComponent<类型>()` 返回 null → 行构建/关闭两路 NRE。

**根因**：prefab 里该组件 `m_Script: {fileID: 0}`——**当轮新编译的类型**在 prefab contents 序列化时 FileID 解析不出（TypeCache/脚本注册未稳），保存器静默写 0。连锁三坑：①带 missing script 的 prefab 被 `SaveAsPrefabAsset` 拒存（报错不落盘，修复动作全白做）；②`SerializedProperty.DeleteArrayElementAtIndex` 删 m_Component 元素被拒（"It is not allowed to modify the data property"）；③Tuanjie 分支**没有**标准 Unity 2020+ 的 `GameObjectUtility.RemoveMonoBehavioursWithMissingScripts`（CS0117）。

**规范**：
- 判定：`rg --no-ignore -n "m_Script: \{fileID: 0\}" <prefab>` 一发实锤（prefab 被 .gitignore 吞，rg 须 --no-ignore；注意排除 m_CorrespondingSourceObject 等合法 0 值字段，专搜 m_Script）
- **要被 prefab/场景序列化引用的新建 MonoBehaviour 一律类名=文件名独立成文件**（主类 FileID=11500000 恒可解析；共享 .cs 的次要类走类名哈希 FileID，新类型+当轮写入易踩 0）——新建后不要当轮就跑写入脚本，先 refresh 让类型注册稳
- 修复 missing script：删不掉单个坏组件时**销毁整个 GameObject 重建**（missing script 随 GO 消失，绕过拒存），重建后重接 InputPopupDialog 等外部引用
- **保存后必须回读验证**：`SaveAsPrefabAsset` 返回 void 不报写入结果——`LoadPrefabContents` 重开 + `GetComponent<类型>` 非 null 才算落盘成功
- 纯静态断言测不到 Instantiate 路径：本例 44 条 Suggest/指令断言全绿，仍漏此雷——**带 prefab 实例化的真实弹窗测试是 UI 类功能的必要验收环**

---

## 50. 池化面板内的弹窗协程被入池腰斩——重激活带回"半透明幽灵"（2026-09-13 指令跳祈愿后回设置实证，§39b 第三例；活体诊断=暂停现场反射读 alpha）

**现象**：设置页指令弹窗输 `wish` 回车 → 派蒙自动抽卡导航**关闭设置面板（池化 SetActive(false)）**→ 弹窗 HideCoroutine（0.2s 淡出）被硬杀，alpha 冻结 0.292+_isClosing=true+active；抽完卡回设置（面板池化取出 SetActive(true)）→ 半透明弹窗残骸随面板复活。

**根因**：§39b 同族——Fade 类协程尾部收尾（alpha=0+SetActive(false)）被宿主池化硬杀永不执行；**弹窗作为池化面板的运行时子物体，协程宿主=面板的激活状态**（§46），面板入池=全体子物体协程腰斩。取证=§39 活体诊断法：用户暂停现场，resume 后反射读 canvasGroup.alpha/activeSelf/_isClosing 一发实锤（暂停态 exec_runtime_script 握手超时，须先 resume）。

**规范**：
- **池化宿主内的 Fade/开关类弹窗必须 OnEnable 自愈复位**（§39b "OnShow 强制复位"纪律的子物体版）：`if (_isClosing || _shown) ForceClosedState()`（alpha 归零+SetActive(false)+PopAll(owner)+UnregisterClosable，全幂等）——收尾语义不得依赖协程跑完。自愈覆盖三场景：淡出中途被池化（半透明残骸）、**全开态被池化**（派蒙导航强切、更糟：全透明+可交互挡输入）、淡入中途被池化（entering 锁泄漏，靠 PopAll 兜底释放）
- **自愈判据标记必须 Show 末尾置位**：`_shown=true` 若在 Show 开头置，`Show` 内的 `SetActive(true)` 会触发 OnEnable → 自愈把刚开的弹窗当场自毁（释放刚 Push 的 entering 锁、协程在 inactive 上启动报错——本例修复中实证）；**判据用运行时标记而非序列化属性**（新实例首次 OnEnable 恒 false 无动作）
- 协程完成即置空引用：ShowCoroutine 末尾 `_currentCoroutine=null`——防"完成后引用残留"被 Hide 误判为淡入中被中断而**重复 Pop entering 锁**（弹掉别人的锁）
- 弹窗宿主在池化面板内时（SettingsScreen.InputPopup/DeckSwitchPanel 同类风险），此类自愈比"宿主 OnShow 逐个复位子弹窗"更内聚：弹窗自己管自己的收尾幂等

---

## 51. `#if !UNITY_EDITOR` 块内"匿名委托捕获 out 参数"——编辑器编译恒绿、桌宠构建才炸 CS1628；伴随 Bee 玩家编译首轮陈旧文件清单的 CS0103 串扰（2026-09-13 快捷消息 GameWindowState 实证）

**现象**：编辑器 refresh 编译 0 错，ScheduleBuild 桌宠构建 `RESULT FAIL errors=2`。Editor.log 错误两组混排：`GameWindowState.cs(144,17): error CS1628: Cannot use ref, out, or in parameter 'hwnd' inside an anonymous method...`（真实错误），以及大量 `error CS0103: The name 'PetQuickMessages'/'PetLocalCommands'/'GameWindowState' does not exist`（引用三个**新建 .cs** 类型的文件全体报"类型不存在"）。

**根因**：
- **CS1628**：`TryGetOwnWindow(out IntPtr hwnd)` 内 `EnumWindows(delegate ... { hwnd = h; })`——匿名委托捕获 out 参数是 C# 硬错误；该段在 `#if UNITY_STANDALONE_WIN && !UNITY_EDITOR` 内，**编辑器永远不编译这段**（铁律 7 应验：#if 块编辑器零验证，构建期才暴露）。
- **CS0103 串扰**：BuildPlayer 的 Bee 玩家编译**首轮使用了陈旧的 PlayerDataCache 文件清单**（不含当轮新建的 .cs）→ 引用新类型的存量文件全体 CS0103；重导入后文件清单自愈，后续编译轮次才编译到新文件（真实错误 CS1628 在更晚的日志行）。日志按行号交错混排极易误判成"新文件丢了"。

**规范**：
- **`#if !UNITY_EDITOR` 块内禁止匿名委托/lambda 捕获方法签名里的 out/ref/in 参数**——经局部变量带出再赋值（`IntPtr found=Zero; lambda 内 found=h; 方法尾 hwnd=found`）；写 Win32 块时按"编辑器不编译"自检一遍闭包捕获。
- **构建失败先按"错误组"分层归因再动手**：CS0103 批量指向**本批新建类型的引用方**=PlayerDataCache 文件清单陈旧的串扰（自愈型，勿追"文件不存在"）；同日志里的 CS1628/CS0xxx 语法级错误才是真凶。修复真错误后对新建 .cs 逐个 `AssetDatabase.ImportAsset(ForceUpdate)` + 重跑 ScheduleBuild（其 isCompiling 守卫自然衔接）即可，无需重建整个导入链。
- 判据口径不变：建成与否只认 `[PetSpikeBuild] RESULT` 行（本例 `RESULT FAIL errors=2` 即真失败，与"RESULT FAIL errors=0"的编译竞态假失败区分开）。

---

## 52. ScheduleBuild 排队的构建被"编译引发的域重载"静默吃掉——无 START 无 RESULT 直接蒸发（2026-09-13 快捷消息重建实证）

**现象**：`ScheduleBuild()` 正常返回，但 Editor.log 永不出新的 `[PetSpikeBuild] START`/`RESULT`（START 计数不涨），8 分钟轮询空等。前情：调度前刚对改动 .cs 做过 `ImportAsset(ForceUpdate)`（修 §51 后的重建）。

**根因**：ImportAsset 触发**异步脚本编译** → ScheduleBuild 已把 `EnqueueBuild` 挂上 `EditorApplication.update` 且 `_已排队=true` → 编译完成的**域重载把静态状态与旧域 update 回调一并清掉**（`_已排队` 归零、委托蒸发）→ EnqueueBuild 永不执行。`BuildInternal` 的 isCompiling 守卫防的是"构建先跑、编译没落地"，防不了"回调本身被重载消灭"——调度发生在编译落点之前就必中招。

**规范**：
- **改过 .cs（或调过 ImportAsset）后再 ScheduleBuild：先确认编译/域重载已落地**（桥推 custom_tools_reloaded/stale 通知=刚重载过）再调度；**调度后 ~30s 内 Editor.log 必须出现 `[PetSpikeBuild] START`**——不出=已蒸发，直接重调（守卫位随域重载归零，无需手动清）。
- 判据链分层：RESULT 行=建成判据（铁律 1 不变）；**START 计数=调度是否真开跑的第一信号**，排队后先看 START 再去等 RESULT。

---

## 53. 残留的 FadeOutMusicCoroutine 在到期时"Stop+清 clip"误杀刚起播的新曲——开局淡出与 PreWarm 转场 <0.5s 竞态致战斗无声（2026-09-14 战斗音乐轮换链实证，§39 活体诊断）

**现象**：联机开局进战斗图无音乐；Console 零异常零警告（链路各守卫都不触发），`curType=Battle` 证明战斗曲确实起播过、`musicSource.clip=null`+音量已复位=1 证明被淡出协程到期收尾杀掉；轮换链的 `MusicCompletionCoroutine` 见 `clip != track.clip` 静默 yield break——**无声死亡无任何日志**。

**根因**：`StopMusic(0.5f)` 淡出协程只被 `StartFadeInMusic`（fadeIn>0 路径）终止，`StartMusicPlayback` 的**非淡入路径（fadeIn=0）不杀它**——淡出继续按自己时长跑，到期执行 `Stop()+clip=null+音量复位`，把期间起播的新曲当"自己人"收尾。旧版战斗曲带 fadeIn 0.5s 恰好顺手取消了残废淡出所以从未暴露；轮换链改 fadeIn=0（对齐大厅位置曲语义）后，PreWarm 把开局转场压到 <0.5s，残废淡出反杀战斗曲——竞态窗口从"不可能"变"必现"。`MusicCompletionCoroutine` 的 clip 一致性检查是守卫不是杀手：被外协程 Stop 后它只退场不续链，无声即"链死"。

**规范**：
- **`StartMusicPlayback` 已补齐"起播先杀残留淡出协程+音量归位"堵点**（2026-09-14）：任何新曲起播（PlayMusic 全家族）都会终止 musicFadeCoroutine——这是系统性修复，同族保护 PositionManager 回大厅复活链等一切"淡出后新曲可能提前起播"的路径。
- 淡入/淡出协程自然结束时 `musicFadeCoroutine = null`（防字段持已完成协程的假引用误导活体取证——本例诊断时该字段非空但协程早已结束）。
- **排障判据**：新配音乐链"零日志但无声"→ 反射读 `currentMusicType`（证明 PlayMusic 跑过）+ `musicSource.clip`（null=被外部 Stop）+ 音量（1=淡出收尾已执行）；三者组合即本陷阱指纹。
- 勿给链式轮换曲加 fadeIn 来"绕过"——fadeIn 只是碰巧取消残废协程的副作用，堵点修复才是根治。

---

## 54. 战斗场景缺 EventSystem——UI 按钮全瘫但 3D 交互正常（2026-09-14 退出弹窗按钮"点了没反应"实证，§39 活体取证第二例）

**现象**：打完对局点退出→确认弹窗正常弹出（全屏遮罩+面板都在、IsOpen=true），点「确定退出/继续战斗」无任何反应；isClosing=False 证明确认回调从未执行。局内棋盘/相机交互一直正常（掩盖了问题——用户全程没用过 UI 按钮）。

**根因**：EventSystem 活在大厅场景里；Additive 根切换（SwitchRootScene 卸载旧根）或 Single 加载清场后战斗场景**没有自己的 EventSystem**——uGUI 的 Button.onClick 靠 EventSystem 投递，缺它则**一切 UI 按钮点击蒸发**（GraphicRaycaster 挂了也没用）；棋盘交互走 BattleCameraController 的 3D 物理射线，不依赖 EventSystem，故对局玩得起来。ESC/右键走 InputManager 轮询+closable 栈也不受影响（弹窗能被 ESC 打开正因此）。

**规范**：
- **BattleScreen.AssembleRoutine 已幂等补挂**（`EventSystem.current == null` 时 new GameObject + EventSystem + StandaloneInputModule；项目 activeInputHandler=0 纯旧版 Input Manager）；**不 DontDestroyOnLoad**——回大厅随场景卸载消亡，大厅场景自己的 ES 接管，防双 ES。
- **排障指纹**：UI 按钮"点了没反应"+ 3D 点击正常 + 弹窗渲染完好 → 先查 `EventSystem.current == null`。
- **新根场景/独立场景清单须核 EventSystem**：凡从"带 ES 的场景"切到"无 ES 的场景"（根切换/Single 加载/直接打开调试），UI 即全瘫——独立场景要么场景内自备 ES，要么装配期兜底（本例模式）。
- **§54b 连锁案（同日实锤）**：补挂 ES 后**拖拽平移随之瘫痪**——BattleDebugPanel 的全屏透明 InputBlocker（防穿透挡板）在无 ES 时代是死代码，ES 一活它全屏吃射线，GestureHub 门2 把每次按下都判"按在 UI 上"（`BypassUIGate=false` 面整面收不到指针），拖拽识别器饿死；滚轮缩放走 Update 直读 Input 不进手势系统故幸存。**修复=删 InputBlocker**（独立根场景无底层界面共存，穿透防御已是 GestureHub 门2 职责；面板本体区域照常吃射线）。**教训：给场景补 ES 属"激活一切隐性 UI 死代码"的操作，须连带审计既有全屏 raycast 挡板**——探针法（EventSystem.RaycastAll 三点位）可实证。

## 55. GI 角色完整模型提取五坑：Animator→FBX 永远纯骨架、骨名哈希=CRC32(路径)、FBX 骨位置塌缩、bindpose 跨网格空间不一致、压缩哈希路径曲线不可读（2026-09-14 安柏全模型重建实证）

**现象**：想从本地原神 blocks 提取角色完整蒙皮模型（像 gpt astra 演示那样），Animator 导出的 12 个 FBX 全是纯骨架无网格；Mesh OBJ 导出丢权重；骨架挂骨盲配全错。

**根因与解法**（全部实测）：
1. **Animator→FBX 永远拿不到网格**：GI 角色 prefab 不含 SkinnedMeshRenderer（运行时装配），网格在独立 mesh bundle 里（Container 区分），`--containers` 参数会因无 container 资产 ArgumentNullException 崩——**唯一出路 `--export_type JSON` 导 Mesh**（m_Skin/m_BindPose/m_BoneNameHashes/m_SubMeshes 全在，OBJ 只给几何）。
2. **m_BoneNameHashes = CRC32(骨骼完整路径)**（从 Bip001 起的 `Bip001/Bip001 Pelvis/...`，与 .anim path 同构）——fnv/murmur/djb2 全不是；裸名也不对，必须路径。**同一哈希空间的另一证据：.anim 里的数字路径（path: 1117758078）就是同一 CRC32**。
3. **骨架 FBX 骨骼局部位置全部塌缩同一点**（HANDOFF-派蒙动画重定向早有记载）——真实绑定姿势**藏在 mesh 的 m_BindPose 里**（`bp⁻¹`=骨骼矩阵），骨架绑定姿势要靠 bindpose 逆推重建；Bip001 自身无绑定矩阵，直接子骨须按"父骨当前矩阵"逐层下推（Bip001 归零处理）。
4. **各网格 bindpose 空间不一致**：`bp = M⁻¹·S_m`（S_m=该网格 SMR 节点矩阵），同一骨骼在不同网格的 bindpose 差一个常量变换——**共享骨对比可解出 X=S_ref⁻¹·S_m，全部 `bp·X⁻¹` 归一到同一空间**（实测 spread=0 验证一致后冲突归零）。**必须按变体（本体/皮肤）分别归一**，跨变体混合必炸。
5. **FBX 缺物理骨链**（裙摆/头发等，hashMap 62/246 命中即可见）：动画曲线里它们是**压缩哈希路径**，Unity 导入后 GetCurveBindings 拿不到（派蒙重定向管线当年判"死路弃用"同类）——静态兜底骨（平铺挂 modelRoot、local=bindpose）保蒙皮精确（实测全部件 skinErr=0.00000），代价是这些链不参与动画。

**验收**：蒙皮正确性可纯数学终验——逐顶点 `Σw·(boneWorld·bp)·v ≈ v`，安柏 21 个部件全部 0.00000。视觉仍交用户目检。

**坑 6 · 导入 URP Lit 后模型整体纯黑三因（2026-09-14~15 安柏实证，2026-09-19 自项目记忆补录）**：①`_BaseColor` 未显式设白（URP Lit 默认非白）——必须显式 `(1,1,1,1)`；②SMR culling bounds 错——`updateWhenOffscreen=true`；③方向光从背面打——光转正面；兜底=ambient Flat 白、仍暗加 `_EMISSION` 35% 补光。另：GI 贴图 alpha≠真透明（Body_Diffuse alpha 99.7%=0 但 RGB 有数据）、UV 与网格不直接映射（GI shader 内变换）→ naive UV 评分法失效。gic-gi-extract skill「TMR 提取包导入路线」所指「§55 纯黑坑」即本条。

**资产**：自提版 `Assets/Art/AmberExtract/` 已于 2026-09-15 按用户拍板删除，现行=**`Assets/Art/AmberTMR/`**（TMR 直提包，154 Clips 在 `AmberTMR/Clips` GUID 不变）；提取脚本 `.codely-cli/tmp/ambor/`；操作流程已入 `gic-gi-extract` skill「完整角色模型+动画提取」节。

## 56. GI Avatar 动画=Humanoid 肌肉压缩格式：AnimeStudio .anim 导出丢主体动画 + 厘米/米制位置失配=「严重拉伸变形」（2026-09-15 安柏 TMR 实证）

**现象**：安柏 154 条官方动画在 AmberTMR 上播放严重拉伸变形；同链路派蒙 199 条 NPC 动画正常。用户怀疑「提取出的动作不是安柏的」。

**结论**：动作确属安柏本人（154 条全名 `Ani_Avatar_Girl_Bow_Ambor_*`，源 blk 04161624）；问题在**存储格式与单位**，不在归属。

**勘误**（推翻 §55 坑 5 与 skill 旧记载的「物理骨=压缩哈希不可读」——归因记反了）：
- 物理骨（+HairB/+EarS/+Breast/+LegBagS/+PelvisTwist/手指/Weapon 挂点）曲线=**可读 TRS**，是 clip 里的「通用附加绑定」，Attack_05 中 80 条真动画全在此；
- **主体骨骼（Biped 核心）才是压缩部分**：GI Avatar 动画=标准 Unity **Humanoid 肌肉 clip**（m_Compressed=true、m_MuscleClip、密集数据流式存 blk 同包 .resS；`--export_type JSON` dump 可见 m_DenseClip 空 + `archive:/...resS`）；**NPC 动画=普通 TRS**——这就是「派蒙正常 / 安柏残废」的分水岭。

**根因链（全实证）**：
1. AnimeStudio Convert 导出 .anim：肌肉绑定只写出**常量值**（Attack_05 265 曲线 185 条常量，含全部 ~40 肌肉 + RootT/Q + 手脚 IK 曲线），密集身体动画未解码导出 → 主体全程单一姿态（人偶）；肌肉 float 曲线属性名（Left Arm Down-Up 等）legacy Animation 也播不动。
2. 物理/手指 TRS 曲线在 TMR 骨架上照常播放（骨骼同源、旋转量级一致）——配上静止主体=配件乱甩。
3. **位置曲线单位失配（拉伸主因）**：clip 位置值=GI 厘米制（+HairB L B01 常量 -0.126），TMR 骨架=米制（同骨 rest -0.0013），×100 失配 → 播放时物理骨被甩到约百倍远处，蒙皮随骨拉出=严重拉伸变形。
4. 次要：WeaponL/R、AO_、HitObject 路径 TMR 无对应节点不绑定（无害）；`path_3559852561` 等 3 个字面量路径不在 132 骨路径表内（binding 表 43/47 命中，哈希空间=CRC32 无误）。

**验证工具**（`.codely-cli/tmp/ambor/`）：`curve_stats.cjs` 曲线方差统计（区分真动画/常量）、`reverse_hash.cjs` CRC32 反查；源头结构用 CLI `--export_type JSON` dump AnimationClip。

**修复方向（2026-09-15 待拍板）**：A=止血（位置曲线 ×0.01 或剥离，主体保持常量姿态）；B=网检社区 GI 动画解码器（AssetRipper streamed clip 支持 / GIMI-Blender 导入器）后离线烘 TRS；C=自研解码 resS 肌肉数据+复刻 Unity 肌肉求值；D=重建真 humanoid clip + Animator 重定向。**通则：AnimeStudio 导出的 Ani_Avatar_* clip 一律不得当完整动画使用；Ani_NPC_* 可直读。**（落地定案见 §57）

## 57. 方案B 首次 Play 验证「头发炸帆」：legacy 通道位置曲线从未做单位换算，被双通道机制每帧覆盖到正确值上（2026-09-16 实证，§56 位置失配的最终闭环）

**现象**：方案B（解码 ACL→可编辑肌肉 clip）双通道首验：Play 后**身体/腿/手臂/躯干完好未破坏**（骨架比例正常——单帧截图只能证明主体没炸，肌肉是否真正驱动身体运动需目检确认），但头发从颈部锚点炸成巨大帆状面片、棕色长条拉出画面外——只炸物理骨区域，主体完好。

**架构背景**（AmberTestPanel 双通道）：Animator+PlayableGraph 放新肌肉 clip（MuscleClips/，153 条），Animation 组件放 legacy clip（Clips/，154 条，物理骨 TRS 完整变化动画）。两通道**同时驱动同一批 42 根物理骨**。

**根因**：build_editable.cjs 建新肌肉 clip 时已正确把位置 ÷100（与 TMR 骨架本征单位吻合），**但 legacy clip 的位置曲线从未换算**（保留 AnimeStudio 导出的 GI 原始量级，×100）。Play 时 legacy Animation 求值在 Animator 之后，每帧用 ×100 位置**覆盖**掉 Animator 写入的正确值 → 物理骨甩百倍远。下半身正常=legacy POS 曲线只含头发/耳/胸/腿袋/裙摆骨，不含腿骨。

**定案证据（三源收敛）**：TMR prefab 骨架 rest（+HairB L B01 = -0.00126）≈ 新肌肉 clip POS（-0.00126）= legacy POS ÷100（-0.126→-0.00126）；且 Attack_05 legacy 全局 POS max=1.15 与新 clip max=0.0115 严格 ÷100 对应（两套独立来源交叉验证）。单位本质：TMR FBX 骨骼局部偏移 = GI 动画值的 ×0.01。

**修复**：`fix_legacy_pos.cjs`（`.codely-cli/tmp/ambor/`）批量把 154 个 legacy clip 的 m_PositionCurves 值与斜率 ×0.01（带 maxAbs<0.05 幂等跳过守卫防二次缩放；只动 Position 段，Rotation/Scale/Float 不碰）——150 文件修复，4 个 StandbyIK/WeaponStandbyIK clip 无位置曲线天然免修；git diff 逐行核验+编辑器 AnimationUtility 回读 firstKey 确认生效。

**遗留（已知未修）**：legacy clip 内仍混 ~150 条肌肉 FLT 曲线（classID 95 在 legacy Animation 通道不绑定、播放无害），内含解码垃圾值（RightFootQ.y=-5.15、LeftHand.Ring.1 Stretched=±1e+37）——新肌肉 clip 的肌肉段大概率同污（同一解码流），Unity 肌肉钳制兜底，目检时关注左手无名指即可。若后续把物理骨完整 TRS 烘进新肌肉 clip（当前只有首帧常量快照），legacy 通道可整体退役。

**通则**：双通道驱动同一批骨骼时，求值顺序=覆盖关系（legacy Animation 后于 Animator），两通道数据单位必须各自对齐目标骨架；GI 角色管线换算因子=位置 ÷100（斜率同缩），旋转/缩放不动。

## 58. Animator 组件 disabled 时自建 PlayableGraph 照常播放、人形肌肉求值静默不写骨骼——「图在播但身体零驱动」先查 enabled 位（2026-09-16 安柏肌肉通道取证定案）

**现象**：AmberTestPanel 双通道播放，头发/配饰（legacy Animation 通道）正常动，身体（Animator+肌肉 clip 通道）完全静止，连点 13 条动作全部如此、零报错。

**取证**（§39 活体诊断）：自建 PlayableGraph `IsValid=True IsPlaying=True outs=1`、clip `isHumanMotion=True`、`avatar=AmberAvatar` `ctrl=AmberTestController` 全在——一切看似正常，唯独 **`Animator.enabled=False`**；0.7s 采样：arm/spine 旋转增量 0.00°、hair 4.82°。prefab 序列化位 `m_Enabled: 0`。

**根因**：AnimationPlayableOutput 目标 Animator 处于 disabled 时，图照常评估但人形肌肉写回被静默跳过，无任何报错。2026-09-16 早前「编辑器 PlayableGraph Evaluate 肌肉写回不稳定（测试骨架可、安柏无效）」的真身即此——测试骨架的 Animator 开着、安柏 prefab 的关着，与编辑器域无关。

**修复**：prefab Animator `m_Enabled: 0→1` + 面板 Awake 自愈守卫（`!animator.enabled` 则置真）。

**通则**：Playable 驱动人形角色「图在播、骨骼零写回」时，先查 **Animator.enabled / cullingMode / avatar** 三件，再怀疑数据格式；`IsPlaying()==true` 不代表输出在生效。

## 59. 「身体零驱动」终极定案（三因叠加）：运行时肌肉求值只认 m_MuscleClip 密集流 + 导入器 autoGenerate 对非标准 T-pose 写出理想化废参照位姿——isValid/isHuman 全绿照样零输出（2026-09-16 安柏三连环收官实证）

**现象接 §58**：Animator.enabled 修好后身体依然零驱动。隔离实验（停面板+禁 legacy Animation+自建图单播）无效，armΔ 恒 0.00°。

**2×2 差分定案**（clip 形态 × rig，运行时采样）：手写 **m_MuscleClip（v11）版 Attack_05 → TestRig armΔ=48.99°（在动！）→ Amber armΔ=0.00°**；真 Unity 生成的 **ExtractedTestAction（m_FloatCurves 可编辑形态）→ TestRig armΔ=0.41°（近零）**——连亲儿子 rig 都不动，铁证：**运行时肌肉求值只读 m_MuscleClip 密集流，m_FloatCurves classID95 仅为编辑器可编辑视图**。09-16 早前「手写 m_MuscleClip 被无视」是被 disabled Animator 污染的误判——v11 形态才是运行时正解。

**Amber 接收侧根因（对照取证）**：AmberAvatar=FBX 导入器 autoGenerate 产物（meta `human:[]`+`skeleton:[]`+`autoGenerateAvatarMappingIfUnspecified:1`），ForceUpdate 重导入复现同结果——**GI 骨架的自然站立 rest 不被识别为标准 T-pose，自动装配把 desc.skeleton 写成理想化双足位姿（76/93 骨与 FBX 真实 rest 不符，UpperArm 实际 -23° 被写成恒等）**；TestRig（mixamo 标准 T-pose）捕获正确（21/21 全匹配）。**Avatar.isValid=true、isHuman=true、52 映射正确、limit 全 useDefaultValues——一切体检全绿，唯独参照位姿是废的，运行时静默零输出**。层级 ×100 缩放、双通道干扰、limit 退化三个假设全部被判别实验排除。

**一发实锤**：运行时用 FBX 真实 rest 重建 Avatar（AvatarBuilder.BuildHumanAvatar+52 映射原样拷贝+实时层级抓 SkeletonBone）挂上 Animator → **同一 v11 clip armΔ=63.30°**。

**落地修复**：①`AmberAvatarReal.asset`（BuildHumanAvatar 产物）接入 prefab Animator；②153 个 MuscleClips 同名覆盖为 v11 m_MuscleClip 形态（GUID 不动、控制器引用不断）；③双通道保留（legacy 提供物理骨完整动画）。

**通则**：①手搓人形肌肉 clip 必须写成 m_MuscleClip 密集流形态（v11），m_FloatCurves 形态编辑器看得见、运行时不动；②「导入器 autoGenerate 的 Avatar + 非标准 T-pose 骨架」= 废参照位姿陷阱——肌肉管线对不上时用「desc.skeleton vs FBX 资产 rest 逐骨比对」体检（healthy capture 应全匹配）；③判别套路=2×2 差分（换 clip 形态 × 换 rig）+运行时重建 Avatar 实验，比理论推演快十倍；④Unity 系体检（isValid/isHuman）查不出参照位姿废——API 的绿≠数据绿。

## 60. 肌肉 clip 运行时求值的真正门闩=m_ClipBindingConstant 私有哈希格式（Tuanjie 特有）——手写 YAML 与编辑器 API 双双无法构造，五路全灭（2026-09-16 安柏身体动画最终卡点定案）

**§59 勘误**：「运行时不读 m_FloatCurves」结论**半错**——NativeRef（Tuanjie 导入器生成的原生肌肉 clip 经 Instantiate 拷贝为独立 .anim=m_FloatCurves 形态）在 Amber 官方 Avatar 上 in-play armΔ=26.43°（复测稳定）→ **m_FloatCurves 形态运行时可以被求值**，前提是 clip 携带正确的绑定结构。当时 ExtractedTestAction 的 0.41° 实为该动画末段的小幅运动+姿势切换跳变（改进采样法「播放中连续变化」后区分出真驱动）。

**真门闩（SerializedObject 取证）**：①原生 clip 的 `m_ClipBindingConstant.genericBindings`=130 条、path 字段=**Integer 哈希**（非字符串路径）、attribute=负数哈希枚举（-993..-864）、customType=8——**Tuanjie 私有序列化格式**；②手写 v11 的 binding 段（标准 Unity 格式 path 字符串+attribute 1/2/4）**反序列化读出 n=0**——整段被静默丢弃 → 任何曲线（骨 TRS+肌肉）都无绑定 → 求值零输出。物理骨动画看似在播实为 legacy 通道的功劳。③`AnimationUtility.SetEditorCurve` API 重建（547 条曲线写入成功、引擎自建 253 条 binding）——**肌肉仍不求值**：SetEditorCurve 过程会清掉 m_MuscleClip 段（嫁接模板实验证实 muscleClipSize 消失）→ 丢失肌肉求值上下文。④AnimationMode.SampleAnimationClip 编辑器采样同样不求值手写肌肉曲线（编辑器/运行时同源）。⑤root 元数据（m_StartX/m_MotionStartX/m_StopX/m_AverageSpeed+dense 流 Motion/Root 列 410-423）走 m_MuscleClip 元数据通道**可以被读**（实测 head.y 随其值变化：-3.56 未修时下沉 3.3m）——单位=GI 引擎厘米，置零/÷100 修正后 head.y=1.208~1.93 正常。

**五路全灭清单**：手写 v11 m_MuscleClip（binding 读不进）→手写 m_FloatCurves（同因）→SetEditorCurve 重建（清 m_MuscleClip）→嫁接模板+API 覆写（同因）→AnimationMode 离线烘焙（编辑器也不求值手写曲线）。**唯一被求值的形态=ModelImporter 从 FBX 导入生成**（原生结构）——肌肉→TRS 的求值数学在引擎 native 侧，无法离线复刻，鸡生蛋死结。

**当前可用成果**：Amber 官方参照 Avatar（AmberAvatarReal，官方 T-pose 旋转+官方位置÷100）下，模型姿势正常（不再拧碎）、高度正常（不下沉不飞天）、legacy 通道头发/配饰动画完整——身体肌肉动画待后续路线。

**后续路线选项**：A=网检社区 GI 动画烘焙工具（Genshin Blender 插件系生态已逆向肌肉→TRS 数学，烘成 FBX 后走 ModelImporter 导入）；B=自研肌肉→TRS 数学（AnimationJob 每帧按 Avatar muscle limits 计算，52 骨×3 肌肉轴约定需逆向）；C=Bug Hunter 提交（Tuanjie 手写肌肉 clip 的私有 binding 格式无文档+SetEditorCurve 破坏 m_MuscleClip，能力失效级素材）。

**通则**：①Tuanjie 序列化格式≠标准 Unity YAML——手写资产先过「SerializedObject 读回验证」关（读出 n=0=格式被静默丢）；②「armDelta 类单点测量」必须用「播放中连续变化」采样法，姿势切换跳变会伪装成驱动；③引擎求值链=数据段×绑定段×求值上下文三件套，缺一静默零输出。

## 61. 路线A网检+「嫁接求值」终局：社区无轮子、嫁接目检失败——手搓肌肉管线正式放弃（2026-09-16 用户拍板）

**路线A网检结论**（详见 webrefs/genshin-anim-bake/ 登记）：①MonkeyAss-byte/AnimeStudio-ACL-Fix=哈希路径还原+完整 ACL 解码，肌肉值只输出 Floats 曲线、**无肌肉→TRS 求值**；②UniVRM/UniGLFT 对肌肉绑定 NotImplemented 跳过；③上游 issue #85「ZZZ FBX 导出完美」真相=ZZZ 数据本体是 TRS 轨（qvvf），GI 主体=肌肉标量不可类比；④AssetRipper 无 glTF 动画导出；⑤GI 官方 dump 的 m_Human.m_Handles 为空（无肌肉轴捷径）。**社区无现成轮子成立**。

**嫁接求值实验**（不装标准 Unity 的最后尝试）：Tuanjie 亲生成的原生 clip（TestRig|TestAction）Instantiate 拷贝=可独立播放的肌肉 clip（在 Amber 官方 Avatar 上驱动 26~62°）→ **用它当结构容器，逐条 SetEditorCurve 替换肌肉曲线值为我们解码的数据** → 运行时实证 armΔ=22°/spineΔ=7°（求值链通）——但用户目检**姿势非常糟糕**（官方参照位姿与 GI 官方肌肉空间的差异、52 映射肌肉范围用 Unity 默认值而非 GI 原生范围、以及 TestAction 容器的 root 语义残留），**放弃**。

**终局状态（可交付）**：①安柏=正常姿势站立（AmberAvatarReal 官方参照 Avatar）+头发/配饰 legacy 动画完整；②153 条解码肌肉数据（JSON）+全套陷阱知识（§56-60）留档，未来任何方案（官方工具/更强逆向）的输入；③探针实验资产已清理（MuscleClipProbe 仅留 TestRig.fbx 对照）。

**通则**：①「能驱动」≠「驱动正确」——肌肉空间的参照位姿/范围/轴向三者必须与数据原生语义对齐，错位输出的是乱舞而非报错；②视觉验收失败时，姿势级偏差与数据级错误要先分离（本例=官方 T-pose 参照 vs GI 肌肉空间的系统性错位，非数据错误）；③重度逆向任务（引擎私有格式+官方肌肉空间数学）的投入应在早期用「最小目检样张」验证可行性，而非在数据链上层层推进后再交视觉验收——本例的教训是样张出得太晚（嫁接样张早出可省 3 轮格式战争）。

## 62. 战斗世界层程序化视觉三件套：Resources.Load 路径相对最内层 Resources 根 + Quad/TMP 法线全 -Z + TMP 默认字体链（2026-09-18 HUD 补全实证）

**①Resources.Load 路径陷阱**：`Assets/TextMesh Pro/Resources/Fonts & Materials/zh-cn SDF.asset` 的 Resources 路径 = `Fonts & Materials/zh-cn SDF`——相对**最内层 Resources 文件夹**，不带外层目录前缀；写全 `TextMesh Pro/Fonts & Materials/...` 静默 null（Resources.Load 失败不报错）。判定：Resources.Load 返回 null 先查路径层级。

**②世界层朝向速查（billboard 场景）**：Unity **Quad 基元法线 = (0,0,-1)**（非 +Z）；TMP 3D 网格法线亦 -Z；billboard root 用 `LookRotation(camera.forward)` 时其 +Z 指向**远离相机**——故「root 子物体 identity 摆放即正对相机」（Quad/MeshRenderer/TMP 全适用，UnitView 血条/单位名实证）；平铺地面 = `Euler(90,0,0)`（法线 +Y，底座/高亮/选中标记既有模式）。编辑模式探法线：`mesh.normals` 取均值即可，勿凭记忆赌朝向。

**③程序化 TMP 中文字体链**：TMP Settings 的 defaultFontAsset = zh-cn SDF（TMPChineseFont skill 已配）——程序化 `TextMeshProUGUI`/世界空间 `TextMeshPro` 默认即中文安全；显式 `Resources.Load<TMP_FontAsset>("Fonts & Materials/zh-cn SDF")` 更稳（世界空间 TMP 无 UGUI 字体链兜底的场合）。程序化 UGUI TMP 与 TextCombiner 同物体 = 规范路径（docs/20 §2）。

## 63. 战斗世界层材质生命周期 + Toggle.interactable 拦不住 IPointerClickHandler（2026-09-18 代码审查实证，BattleHud）

**①运行时 new Material 泄漏（sharedMaterial 模式）**：`Destroy(GameObject)` **不销毁**运行时 `new Material(...)` 的材质（材质是独立资产，随 renderer 销毁只解除引用不释放）——曾 `ShowAimHighlights` 每格 new 一个材质、`ClearHighlights` 只销 quad，反复进出瞄准态每局累积 ~24 材质/次。修法：**同类同色件用单实例懒建缓存共享**（`GetAimHighlightMaterial()`），组件 `OnDestroy` 里 `Destroy(_xxMaterial)` 释放（BattleHud 瞄准高亮+选中盘已修）。同族提醒：UnitView 每单位 3 材质（底座/血条bg/fill）有界暂容忍——B5 表现批次建世界层 quad 工厂时一并收口（一次建、一次释放）。

**②IPointerClickHandler 不受 Toggle.interactable 拦截**：UGUI 事件执行对同物体**全部兼容 handler** 生效，`interactable=false` 只拦 Selectable 自身的内部响应——为绕"Toggle/Button 单 Selectable 限制"挂的 `SkillClickForwarder`（IPointerClickHandler）**照常收点击**，置灰防线被穿透（与 §2.2"interactable≠禁用"同族）。修法：**防线收口在处理端**——`OnSkillButtonClicked` 入口显式查 `Toggle.interactable` 不通过即 return，勿依赖 UGUI 拦截。

**③审查核验免修项（勿再误报）**：`Shader.Find("Universal Render Pipeline/Unlit")`（GUID `650dd9526735d5b46b79224bc6e94025`）**已在** GraphicsSettings→Always Included Shaders 清单内，构建剥离风险不成立（§3/§53 类问题的反例——报前先核清单）。

**④设计拍板（勿当 bug 修）**：`GetSelectedSkillData` 尾部 `?? skills.FirstOrDefault()` fallback 语义**保留**——3004 号角色设计即无战技、主要靠移动（2026-09-18 用户拍板），无对应类型技能时技能盘按钮显示首个技能是**预期行为**，勿"修复"成隐藏/置灰。

**⑤统一化批次落地（2026-09-18 同日晚，审查债务 #3-#8 一次收口）**：战斗表现层统一件三件套——**BattlePalette**（`Data/Battle/BattlePalette.cs`+`Resources/Configs/BattlePalette.asset`，ConfigManager [Bean]+PostConstruct 注入，ElementFactionConfig.Instance 同款；配色字面量 BattleHud/BattlePlayer/UnitView 三文件收口，队伍色=底座/队列框/accent 同源）；**BattleViewFactory**（`Battle/View/`，世界 quad+Unlit 材质+世界 TMP 字体的唯一出口——材质生命周期归调用方持有+OnDestroy 释放；Shader.Find 收口一处）；**BattleViewTween**（elapsed-while 手写循环收口，末帧保证 t=1）。按钮建法 4→3（取消钮并入 MakeActionButton，labelCentered 参数；统一按压反馈补到设置/取消钮；Skill.prefab+SkillClickForwarder 保留=Toggle/Button 单 Selectable 限制的必要绕行）。**TextMesh 全数退役**（伤害数字/Buff 回合角标→世界 TMP；换算 `世界高≈fontSize×scale×0.1`，scale=原 characterSize 保等高）。可见变化三处：队列框/accent/取消钮敌红 (0.78,0.36,0.31)→(1,0.35,0.3) 对齐底座队伍色；数字字形 Arial→zh-cn SDF；设置/取消钮有 hover/press 反馈。**追加（同日用户拍板"技能按钮应当统一，包括移动——移动是特殊的技能"）**：移动按钮并入 Skill.prefab 建法（四键全同构，事件通道统一走 SkillClickForwarder）；数据链 skills[Move]（UnitConfig 各角色 Move 条目 skillID=Common_Walk/icon=walk.png 均已配，无技能角色跳过染色不隐藏）；图标+名称随 normalMoveType 数据驱动（walk/fly/amphibious→Common_Walk/Fly/Amphibious 的 SkillName 表现成键，图标=InitWithData 后覆盖为对应现成图）；移动瞄准选中环接入 SetAimSelectRing（EnterAiming(Move,"move")）。可见变化：移动钮从暗底盘变角色元素色底+主动橙环（与技能盘同款），名称从恒「移动」变随单位「步行/飞行/两栖」。

**⑥Mesh 生命周期补遗（2026-09-28 批6 复审收口，①的同族盲区）**：`Destroy(GameObject)` 同样**不销毁**运行时 `new Mesh()`（①只写了材质，mesh 是同型独立资产——Destroy 物体只解除引用不释放）。批6 实证三处：BattleViewFactory.CreateDisc 原每单位 new 一个同构 mesh（8~34 份/局）+BattleBoard 水面焊接面/BattleGrassDecor 草簇层每建盘 new mesh，全无持有者释放、全靠场景卸载自动回收兜底（泄漏窗口=对局期间）。修法两型：**同构 mesh=工厂静态共享单实例**（disc 收口——共享根治免释放，同 ProjectileSprite/AimCellTexture 缓存模式）；**每盘独有 mesh=创建方登记显式释放**（水面 mesh 登记 BattleBoard._runtimeMeshes、Build 重建/OnDestroy 销毁；草簇 mesh 挂组件 OnDestroy 销毁）。**规则：运行时 new 出的原生资产（Material/Mesh/Texture/RenderTexture）必须有持有者——共享缓存或显式 Destroy 二选一，勿依赖场景卸载自动回收。**

## 64. 战技/爆发/延奏点击「无反应」=详情面板开而不渲染——跨场景复用拉伸锚 prefab 的点锚化陷阱三连（2026-09-18 活体实证）

**症状**：战技/爆发/延奏点击无反应（移动正常——移动不走详情面板）；反射直调 OnSkillButtonClicked 全通、真点击链（RaycastAll+ExecuteHierarchy）也全通、面板 activeSelf=True——**一切逻辑正常但视觉零反馈**。

**根因三层（BattleHud.BuildSkillPopup 自 HUD v1 起潜伏）**：
①**skillDetailPanel 字段引用的就是 prefab 根本身**（非子物体），其原锚=全拉伸 (0,0)-(1,1)+负 sizeDelta 边距 (-1807.67,0)（背包左侧全高栏设计）——只点锚化 (1,0.5) 不落尺寸 → **负宽零高**（活体实测 rect=(-1807.67,0)），面板 SetActive(true)/滑入动画照跑但 CanvasRenderer 不出 mesh=「开而不渲染」。
②**RelatedPanel 是面板本体的子物体**（锚参照=面板 rect 非画布——由活体落点反推实锤），同病：y 拉伸负边距点锚化后高 -337、位超画布右缘。
③**设计宽实时捕获竞态**：BuildUi 时 CanvasScaler 尚未应用，canvasRect.rect.width=裸屏宽（实测 3174）→ designWidth=1366 超设计值；修法=以 `scaler.referenceResolution.x`（2560）为捕获基准（拉伸语义宽=参考宽+sizeDelta.x≈752）。

**修法**（BuildSkillPopup 重写）：点锚化前按拉伸语义捕获设计宽→显式落 `sizeDelta=(designWidth, 详情面板高度[新 SerializeField=900])`；关联面板挂**面板左缘锚** (0,0.5)+pivot(1,0.5) 向左展开（勿按画布参照系摆位）；滑入目标经新 API `SkillDetailView.RepositionRelatedPanel` 重定（否则滑向 prefab 原场景接线值）。

**取证三教训**：
a) **ScreenSpaceOverlay 画布的世界坐标=屏幕像素**，画布局部=(世界−画布中心)/scaleFactor——直接除 scale 会把正确的 (608,0) 误算成「落点超画布」；
b) **活体取证防选择阶段 25s 超时污染**——超时自动 Pass→DeselectUnit 隐藏技能盘→射线「零命中」/activeInHierarchy=False 全是污染样本（§39 排障时序：SelectUnit 后**立刻**取证，勿跨多轮工具往返）；
c) 静默 return 链全通+真点击链全通时，转向**视觉层**查「开而不渲染」：dump RectTransform（负宽/零高=锚点体系错配的指纹）。

## 64b. 「面板开着再点同键」永远进不了瞄准——SkillDetailView 点外关闭与 UGUI 点击派发的同帧竞态（2026-09-18 活体实锤）

**症状**：面板开着再点同一技能按钮，面板闪一下又开着（永远走"重开"分支，进不了瞄准）；点面板外的棋盘空白也会先被抢关（OnBoardTap 读到 PopupOpen=false，误走"取消选中"分支）。

**根因**：SkillDetailView.Update 的点外关闭用 `Input.GetMouseButtonDown(0)` 在**按下帧**判定"指针在面板外"立即 `ClosePanel()`——而 UGUI 的 PointerClick 在**抬起帧**才派发给点击目标（按钮转发件）。时序：按下帧关面板 → 抬起帧 OnSkillButtonClicked 读到 PopupOpen=false → 永远走 ShowSkillPopup 重开。背包场景同款竞态一直存在（点源图标=面板闪一下重开），从未被注意。

**曾试方案（勿再走）**：pendingOutsideClose 延迟一帧关闭——抬起帧若 SkillDetailView.Update 先于 EventSystem 执行，仍会在按钮点击派发前关面板，**竞态只是换了个位置**，依赖脚本执行顺序（未设 Script Execution Order）不可靠。

**终案（零竞态）**：SkillDetailView 加 `public bool 点外关闭 = true`（默认开保背包原行为），战斗 HUD 实例化时设 **false**——按钮点击与面板自动关闭彻底解耦；战斗的"点外收面板"由 BattleHud.OnBoardTap 已有分支承接（点棋盘=收面板保持选中）。**判定原则：同一交互目标（按钮）同时被两个系统响应（自动关闭+按钮点击）时，必须一方显式让位，勿依赖帧内执行顺序。**

**顺带统一（2026-09-18 用户拍板"移动按钮也不应当直接瞄准"）**：OnMoveButtonClicked 删除，四键（移动/战技/爆发/延奏）全走 OnSkillButtonClicked 点击式三情况（①开面板②再点同键进瞄准③换点切内容），移动唯一差异=AimMode（瞄准按移动语义结算）；GetSelectedSkillData 补 move 分拣（否则移动面板会显示战技数据）；瞄准态点任何按钮=无操作（退出走取消钮/点非可选格）。

**结构收敛 A+B（2026-09-18 深夜，质量评估后拍板）**：①**表驱动四键（A）**——`SkillButtonDef{key,type,rect,view,nameText}`+`RegisterSkillButton` 注册（`BuildSkillButtons` 里加键=加一行），全类 buttonKey 字符串 switch 清零、转发闭包直捕 def 零查找、**AimMode 枚举删除**（瞄准语义由 `def.type==Move` 承载）、置灰语义泛化全键（原延奏特例）；加键成本从"改 8 处"降为"加 1 行"。②**partial 拆分（B）**——BattleHud.cs 主（状态机/技能按钮交互/数据链/高亮）+ BattleHud.TopBar.cs（顶栏/队列/信息块）+ BattleHud.Build.cs（程序化构建/按钮注册/面板接线），修改热区按职责归位。受控复现基线逐项一致（战技 22 格/移动 24 格/面板开合/瞄准链/取消钮全同）。

## 65. 手势面要点击必须显式传 `emitShortTap: true`——DragRecognizer 短点击发射是构造参、默认 false（2026-09-18 战斗 HUD 点立牌无反应实证，2026-09-19 补录）

**现象**：Battle 面接入手势层后点立牌无反应（HUD OnBoardTap 点击链全不触发）；同构的 Map 面正常。

**根因**：`public DragRecognizer(DragBeginMode mode, bool emitShortTap = false)`——「抬起时总位移 < slop 伴发点击」（libGDX/Android tap+pan 同体模式）是**可选构造参，默认关闭**；Immediate 拖拽面不显式传 `emitShortTap: true` 就永远不发短点击，无报错无日志。

**规范**：任何手势面需要"点一下"语义（格点点击/单位选择/点击继续），构造识别器时必须显式传 `emitShortTap: true`（`BattleCameraController`/`MapCameraController` 均已带且留有注释指针，新增面照传）。短点击两通道分工：Immediate 面走 `OnShortTap`、升级式早退走 `OnTapCandidate`（docs/24 §7.11 勘定）。与 §63② 同族教训：能力位默认静默关闭，症状=整条点击链零触发。

## 66. 编辑器脚本 Roslyn 批量语义分析四坑 + 模板 using 全量清理成果（2026-09-19 战斗审查修复批次实证）

**场景**：用 exec_editor_script 挂 Roslyn 做全项目"未用 using"清理（_Scripts 361 文件三轮共删 291 文件 867 条，逐轮 refresh 编译 0 错）。桥脚本宿主的 Roslyn 有四坑：

1. **命名空间是桥内部化前缀**：脚本里 `using Microsoft.CodeAnalysis.*` 必全 CS0246——桥包把 Roslyn/Newtonsoft 内部化为 `Codely.Microsoft.CodeAnalysis.*`（栈帧里 ScriptOptions 类型名即证）。写 `Codely.Microsoft.CodeAnalysis.CSharp` 等前缀版本即可用全套 API。
2. **API 表面差异**：内部化 `CSharpCompilationOptions` 无 `allowUnsafeEnabled` 命名参（构造只收 OutputKind）；`Compilation.GetDiagnostics(tree)` 不可用（重载只收 CancellationToken）——逐树诊断用 `compilation.GetSemanticModel(tree).GetDiagnostics()`。
3. **手解码假门**：`new UTF8Encoding(false).GetString(bytes)` 自解全部文件时，逐树诊断报出 241 文件假编译错（同源码改用 `File.ReadAllText` 全量解析=0 错、五文件抽检全 0 错）；根因未完全实锤但差异仅在解码路径。规范：编辑器脚本批量语义分析**一律 File.ReadAllText**（自动编码检测）+ `\0`/`\uFFFD` 双门跳过异常文件。
4. **写回保真**：删除行前 BOM 字节嗅探（EF BB BF）决定 `UTF8Encoding(bom)` 与否；按文件实测保 LF/CRLF（混合换行整只跳过）；git autocrlf 对 LF 工作副本告警"LF will be replaced by CRLF"属常态无害。

**清理安全网**（可复用套路）：①语义分析只删"行文本 Trim 后完全等于 using 指令"的行；②诊断门=逐树 0 错才动文件（CS0433/CS0104 Newtonsoft 歧义族豁免，歧义符号走 CandidateSymbols 双命名空间保守标记）；③含玩家侧 `#if`（!UNITY_EDITOR/UNITY_STANDALONE_WIN/DEVELOPMENT_BUILD）与混合换行文件整只豁免；④每轮后 refresh 编译验证（Unity 真编译器是最终裁判）。

**成果**：`using GIC.X` 逐文件 grep **恢复可用作依赖方向审计**——Battle 层 using GIC.UI 58→7（全真实：Card 显示策略族 5 + BattleHud 复用 SkillDetailView 族 2）；Data 层 using GIC.Battle 41→5；Framework 33→3；Tool 9→0。**17 个豁免文件仍带模板头**（玩家侧 #if×16 + CardGlowOverlay.cs 混合换行），审计到它们仍须核类型实际使用。**顺带实锤 Data→Battle 真反向边**（比人工审查更准）：`Direction2D`（ActionData）/`ForceType`（BattleMapData/UnitConfig）/`TeamType`（PlayerInfo/PlayerNetworkEvents）三个值类型放错层（住 Battle/Unit/Component 但属协议词汇）——B3 归位材料（挪 Data/Battle+改命名空间，Battle 引用方为合法方向）。

## 67. GI 动画目检场景黑屏三因 + 编辑器 SMR bounds 塌缩误判误删 + TMR 嫁接单位失配柱子（2026-09-19 安柏动画验证批次实证）

**场景**：AnimLookTest 目检场景验收 harness 导出的 GI 动画 FBX（安柏 1.0 老角色 vs Odette 6.x 新角色，白模+Animation 自动循环播放）。

1. **黑屏三因**（一次排障逐个撞上）：
   - `EditorSceneManager.NewScene(DefaultGameObjects)` 创建的场景 **lights=0**（URP 下无灯+无环境光=纯黑）——新场景一律显式补 Directional Light；
   - SMR 未开 `updateWhenOffscreen` → 蒙皮网格被视锥剔除误杀（§55 纯黑坑同族）；
   - 外部 FBX 实例的材质若是 Built-in shader → URP 下渲染异常——一律换 URP Lit 白模材质。

2. **编辑器非 Play 状态 `smr.bounds`/骨骼 transform 塌缩 ≠ 模型坏**（误判误删实证）：SMR 蒙皮网格由 bindpose 烘焙渲染，编辑器下读 `smr.localBounds`/`bones[i].position` 得到接近零的塌缩值（worldBounds size 0.02 级），但**渲染人形完全正确**（用户选中轮廓确认）——按编辑器读数判"骨架塌缩"并删实例是**误判**，Play 后一切正常。规范：模型好坏以渲染/用户目检为准，编辑器 bounds 读数只作参考。

3. **TMR 模型 + harness clip 嫁接 = 柱子**：harness 导出的 clip 位置曲线是 GI 骨架**厘米制**、TMR 骨架**米制**（§56 已知坑），跨源嫁接播放时物理骨被甩约百倍远、蒙皮拉成柱状。规范：**harness/AnimeStudio 产出的动画只能在同源 FBX 白模上目检**（FBX 内网格+骨架+动画单位自洽）。

**成果定案**：安柏（1.0 代）=物理骨（头发/裙摆/腿带）摆动正常 + 主体（躯干/手臂/重心）完全静止——老角色 muscle binding 丢弃的目检级实锤；Odette（6.x 代）=衣服等摆动正常、人形正确——新角色全链路可用实锤。代差与管线细节=.codely-cli/webrefs/gi-animation-extraction/README.md。**（2026-09-19 深夜修正：本行"muscle binding 丢弃"系误诊——身体动画根本不在该 clip（在共享基础 clip），且当时看到的"只有物理骨"部分受 §68 的 DBACL streamer 缺陷影响；真相与全链路见 §68。）**

## 68. GI 老角色身体动画「三重误诊」终局：身体动画在共享基础 clip（不在角色 clip）+ AnimeStudio DBACL `streamer=NULL` 丢 database 精修（真根因）+ m_IndexArray 通道映射其实全对——muscle 烘焙全链路打通（2026-09-19 深夜实证）

**背景**：§56-61 五路全灭后重启信源（§67），交接蓝图 Job16 自研 muscle 烘焙。本轮三个关键事实逐一实证，全部推翻此前假设：

1. **身体动画不在角色专属 clip**——`Ani_Avatar_Girl_Bow_Ambor_Standby` 的 ACL=28 物理骨×(Q4+T3+S3)+7 个空 Motion 槽（m_IndexArray 前 7 指 280..286，其余 193 全 -1），**压根没有 muscle 数据**。身体动画在**共享基础 clip** `Ani_Avatar_Girl_Standby`（全员女孩共用）：200 通道布局（Motion7+Root7+Limbs28+Muscles55+Fingers40+TDoF63），ia[0..136]→ACL 170..306 全有真数据，TDOF 仅 LeftHand.z/RightHand.z（307/308）。游戏按「共享身体层 + 角色物理层」分 clip 合成。**给老角色找身体动画先找 `Ani_Avatar_<BodyType>_*` 共享 clip，别在角色 clip 里挖。**

2. **AnimeStudio DBACL 的 database 分流从未生效（真根因）**——C# 包装 `DBACL.DecompressTracks(data, db, out, out)` 内部 `streamer = IntPtr.Zero`（源码注释自认 *"m_databaseData doesn't seem to be used. For now"*）。C++ 端 `debug_database_streamer::is_initialized() = (size==0 || ptr!=nullptr)`——低档 bulk 7106 字节 + NULL 指针 → database_context 初始化失败 → 静默退化为 tier-0 粗解压：**Root/Motion 曲线读成全零**（精修样本全在 DB bulk）、**muscle 值呈 2-3bit 量化混沌抖动**（帧间 ±0.3 跳变，曾被误读为"布局错乱"）。修复=harness 直接 P/Invoke，`streamer = dbAligned + bulkOffset`；bulk 偏移=DB 头布局推算：`raw(8)+dbheader(56)+chunkdesc(8×(nChunks0+nChunks1))+clipmeta(8×numClips)`。修复后 RootT.y 动画 0.571→0.945 与 CrouchToStandby 的 vad 起止值**逐位精确互证**。GI 的 DB=tag `0xAC11DB01`、bulk inline、`bulk_data_offset=-1`（mihoyo 不用它，须按布局推算）。

3. **m_IndexArray 通道映射从头到尾是对的**——`ia[ch]=ACL 标量轨道索引`、`-1=无数据`；binding 表 Animator 条目的 `attribute` 即通道号。此前"数值跨通道复现/混沌"全是缺陷 2 的伪影。`m_ValueArrayDelta[0..13]=[片头值,片尾值]`（Motion+Root 通道），是天然的逐 clip 对账锚点。

**muscle 求值数学**（axes 在 `Human.m_Skeleton` 的 AxesArray——**GI 的 AvatarSkeleton.m_AxesArray 是空的（axesCount=0），必须去 Human 骨架取**，48 节点 46 组 preQ/postQ/sgn/min/max，min/max 为弧度）：
- `angle_d = sgn_d × m_d × (m_d≥0 ? max_d : -min_d)`，`q = preQ ⊗ SwingTwist ⊗ conj(postQ)`；
- `SwingTwist(ax,ay,az) = normalize(tx, ty+tx·tz, tz-tx·ty, 1)`，`t?=tan(angle?/2)`（Unity 半角正切合成）；
- 通道→(骨,axis) 表=Ruri.RipperHook MuscleDofTable 同构（FrontBack→axis2 等，勿按通道序硬排）；手指经 `Human.m_LeftHand/m_RightHand.m_HandBoneIndex`（15/手，近/中/远三连）。
- FK 验证链：参照根位+肌肉求值 → 头 1.36m、手垂身侧（y≈0.87）、双脚落地、逐帧微摆 ✓。

**一手信源**（网检铁律产物）：`ZM-Kimu/Blue-Archive-Asset-Downloader` 的 `HumanoidAnimationBaker.cs`（求值数学+twist 分配）、`FractalTools/Ruri.RipperHook` 的 `AvatarMuscleReferential.cs/MuscleBone.cs`（同数学+Root 质心补偿）、AnimeStudio 自带 `MuscleHelper.cs`（200 通道布局权威表）、DBACL 源码 `AnimeStudio.ACL/AnimeStudio.ACL.DB/dllmain.cpp`。

**烘焙产物与验证**：AnimHarness `bake` 模式 → 单 FBX 双 clip（body：17 TRS 轨+45 muscle 轨=59 骨骼路径 278 绑定；phys：28 物理骨 TRS）→ Tuanjie 导入 **body-bone 路径 0→58**（此前旧 FBX=0）→ AnimLookTest 场景 x=0 新实例（Animation 自动循环 body，phys 挂 layer1）。同骨冲突时 TRS 区优先于 muscle 求值（手指/扭转骨走 TRS）。

**遗留**：①twist 重分配未做（armTwist=1/foreArmTwist=0.35——BA 与 Ruri 对"=1"的语义相反，idle 的 twist 值小，待目检判定是否需要）；②Root/Motion→hips 质心补偿（Ruri BodyTransform）未做——idle 用参照根位足够，locomotion clip 需补；③上游 issue #124 的前提（"binding 丢弃"）已被本轮证伪，追评/关闭待拍板。

## 69. 复用十字归一映射当 8 向用——SkillHitResolver.DirectionToDelta 斜向被归一到主轴（2026-09-21 撞墙弹回方向变十字实证）

**症状**：斜向移动被挡的撞墙弹回，探出/弹回方向却是十字正交方向（凯亚斜走水面，用户目检报障）。

**根因**：`SkillHitResolver.DirectionToDelta` 注释明写「十字方向→格增量（斜向输入归一到主轴；投射物=十字方向其一）」——Right/UpRight/DownRight 共用返回 (1,0)、Left/UpLeft/DownLeft 共用 (-1,0)，是直线投射物技能的专用归一映射。撞墙弹回首版误复用它换算 Direction2D（8 向），斜向全被吞成主轴。

**修法**：`MovementResolver.StepVector`（8 向步进权威映射，Host 移动结算同一份）转 public，View 播放同源复用——「Host 判定与播放同源」与 BattleMetrics 同哲学；弹回幅度=未归一步向量×比例（斜向朝下一格格心等比例 45%，与移动插值一步一整格口径一致）。

**How to apply**：Direction2D→格增量换算按场景选映射——8 向移动/步进语义一律 `MovementResolver.StepVector`；只有直线投射物（HUD 提交前已 SnapToCardinal 十字归一）才用 `DirectionToDelta`；新增换算点先读目标函数注释语义，勿按方法名就近取用。

## 70. 程序化 UGUI 三连坑：单点锚+默认中心 pivot 的 anchoredPosition 语义、纯 Button 无 Graphic 点击不可达、复用现成卡 prefab 勿 stretch 变形（2026-09-22 B6c 手牌四轮目检实证）

**症状**（手牌区程序化构建，同批连续四报）：①卡排只露一点、大半沉到屏幕下方；②卡被纵向压扁；③无法左右滑动（含"1 张卡也要能滑"的产品要求）；④卡排不居中贴视口左侧。另有隐藏 bug：wrapper 纯 Button 无 Graphic，点击实际不可达（用户目检停在外观阶段未暴露）。

**根因**：①单点锚 (0.5,0) 配**默认中心 pivot** 时，`anchoredPosition.y` 语义=rect **中心**到锚点距离，而非直觉的"底边到锚点"——212 高的卡中心被压在锚点上，大半沉出屏（活体取证 GetWorldCorners 实锤卡 minY=-188）；②卡被 stretch 到 158×212 而 Card.prefab 原生 160×240（2:3），比例变形；③ScrollRect 用 Clamped 且 content 宽在"不溢出"分支被夹成=视口宽→**零滚程、拖不动**；且产品语义要"任何卡数可拖"=必须 Elastic 弹性回弹+content 恒=行宽+边距（窄于视口也有拖程）；④content anchor=(0,1) 左上→窄于视口时整体贴左。隐藏 bug：UGUI 点击需 raycast 目标——"卡内 raycast 全关防拦截"后 wrapper 自身无任何 Graphic=按不到。

**修法**：①wrapper/container 一律显式设 pivot（底/顶边中点），y 偏移语义对齐；②复用现成卡 prefab 保持原生 rect（居中锚+原生 sizeDelta），布局容器包原生尺寸；③ScrollRect.movementType=Elastic + content 宽恒=行宽+左右边距（勿夹视口宽）+ content anchor/pivot=中上（窄于视口初始居中、Elastic 回弹归位居中；宽于视口滚动/clamp 基于 bounds 与锚点无关照常滚）；④wrapper 加 alpha=0 的 Image（raycastTarget=true）+ Button.targetGraphic 指向它。

**取证教训**：UI 排位类报障先跑 exec_runtime_script 拿 RectTransform 链的 GetWorldCorners 世界坐标算占屏比（本批两次立功：沉屏与后续验证），勿对着代码空推锚点数学；"点击全死"类问题查 raycast 靶链（无任何 Graphic 的容器=黑洞）。

**How to apply**：程序化建 UGUI 容器必带三件套自查——pivot 与语义对齐、复用 prefab 不变形、ScrollRect 要可拖（Elastic+content 恒不等视口宽）；命中层=透明 Image 显式挂。

## 71. 私有嵌套类 MonoBehaviour 烘焙进 prefab = 域重载后 missing script（静默潜伏且阻断后续 prefab 保存，2026-09-23 实证）

**症状**：`PrefabUtility.SaveAsPrefabAsset`（LoadPrefabContents 路线）保存 BattleHud.prefab 被拒——"You are trying to save a Prefab with a missing script…GameObject 'burst_SkillIcon'（×4 技能图标节点）"。但运行时 HUD 完全正常（图标/按钮全在），且资产此前可正常保存过。

**根因**：`SkillClickForwarder` 定义为 BattleHud 的**私有嵌套类** MonoBehaviour（`private class SkillClickForwarder : MonoBehaviour`），2026-09-22 迁移工具从运行时实例烘焙 prefab 时把它一并烤了进去（工具只剥了 LayoutDragHandler，漏剥这件）。嵌套类 MonoBehaviour 的 m_Script fileID 非 11500000 而是 hash 计算值——**同会话内可能解析、跨域重载后断链成 missing script**。运行时零症状是因为 `ResolveSkillButtons` 每实例 `GetComponent==null → AddComponent` 重挂（设计本意=运行时件，委托不序列化），断链件变成死槽；但 Unity 在下次 SaveAsPrefabAsset 时校验拒绝。

**修法**：`GameObjectUtility.RemoveMonoBehavioursWithMissingScript(go)` 官方 API 剥除缺失槽（配 `GetMonoBehavioursWithMissingScriptCount` 复查=0 再存）；剥后保存校验全过（2026-09-23：剥 4 槽+烘手牌壳一次通过）。

**教训**：①**私有嵌套类 MonoBehaviour 一律不得烘焙进 prefab**——要么顶层类，要么迁移工具确保剥除全部运行时 AddComponent 件（校验清单别只列已知场景引用件，按"运行时 AddComponent 的全部类型"核对）；②诊断 missing script 勿信运行时正常就跳过——`GetMonoBehavioursWithMissingScriptCount` 在资产层与 LoadPrefabContents 层各扫一遍，prefab 保存被拒时先查这个；③需要转发件/桥接件时优先顶层类文件（Unity fileID 稳定），嵌套写法只在纯运行时场景安全。

## 72. Localization 表集合主资产 {表名}.asset 误判"空壳表"险遭删除——容器无条目、条目在 Shared Data（2026-09-23 两轮审查连环误判实证）

**症状**：全量审查与复审两轮把 `Assets/Localization/UIText.asset`（943 字节）定性为"0 条目空壳表，建议删除"（复审时用户追问"是什么/能否安全删除"才逼出完整核验，撤回前差一步执行删除）。

**根因**：Unity Localization 的 StringTableCollection 主资产（`m_Group: String Table`）**天然是小容器**——本体只持 `m_SharedTableData` + `m_Tables`（各语言表）两组引用，条目不存在它身上，943 字节是正常体积。条目真落点=`{表名} Shared Data.asset`（键注册表，UIText 实存 247 键：通用 1000 段+战斗 12000 段）与 `{表名}_{locale}.asset` 语言表（战斗键 12028 在 UIText_zh-Hans L1000 实存）。只看主资产体积/内容判"空壳"→ 若照做=全项目 UI 文本五语言全灭（TextCombiner 全部取键失败）。且 gic-localization skill 陷阱节第 3 条早记载"{表名}.asset=表清单序列化落点"，审查结论与 skill 既有知识矛盾却未交叉验证。

**验证法**：判一张 Localization 表是否为空，必须：①数 Shared Data 条目——`rg -c --no-ignore -F 'm_Id:' 'Assets/Localization/{表名} Shared Data.asset'`（零才是空）；②抽一个已知键验语言表实存（如 `rg -n -F '12028' 'UIText_zh-Hans.asset'`）；③删除类建议加 GUID 反查双验（collection 主资产按表名经 LocalizationSettings/Addressables 寻址，GUID 零外部引用≠无用，勿以引用计数判活）。

**教训**：①collection 主资产、场景、prefab 的"体积小/内容少"都不是判废依据——先搞清该资产类型在引擎里的结构性职责再下结论；②删除资产类建议在提出前必须完成条目计数+消费方核验，缺证即不得写"建议删除"；③审查/分析结论与项目 skill 记载冲突时先读 skill 再落笔（skill 是踩坑沉淀，比单次审查快扫可靠）。

## 73. Legacy Animation 的 state 级设置（wrapMode/layer/weight）是纯运行时属性、不随场景序列化——循环必须落在导入器 loopTime 或组件序列化层（2026-09-23 AnimLookTest「全员静止」报障实证）

**症状**：AnimLookTest 四个 Animation 实例（含 09-19 已目检过的两个旧实例）进 Play 后用户报「所有角色都静止」；活体取证：timeScale=1、帧正常推进、四组件 enabled=true，但 **isPlaying 全部 False、stateTime 全部 0**。

**根因**：编辑态对 `AnimationState` 赋的 `wrapMode=Loop`（以及 layer=1/weight）是**纯运行时属性，场景保存时不序列化**——保存重载后全部蒸发，state 回落 clip 导入默认（Once）→ Play 后首轮 0.7~2s 播完即停、之后永远静止；09-19 的目检恰好发生在首轮内，掩盖了缺口。叠加既有事实：Legacy Animation 的 playAutomatically 只自动播**默认 clip**（其余 state 无脚本永不自动播）。

**修法（持久层）**：①循环落 FBX 导入器——`ModelImporter.clipAnimations`（为空则从子资产 clip 手工建表：name/takeName/firstFrame=0/lastFrame=clip.length×frameRate）逐条设 `loopTime=true + wrapMode=Loop` 后 `SaveAndReimport`；②双保险落组件序列化字段：`Animation.wrapMode=Loop + playAutomatically=true + cullingType=AlwaysAnimate`（这三样会存盘）；③reimport 后复查 state/默认 clip 接线（clip 引用 fileID 稳定，不丢）。

**How to apply**：给场景接 Legacy Animation 目检载体，循环一律走导入器/组件序列化层，**勿在编辑态对 AnimationState 赋值当持久配置（白做）**；「播一遍就停」「layer1 不动」先查序列化层；多 clip 同播（body+phys 双层合成）必须脚本驱动，Animation 组件无脚本做不到。

## 74. 新增序列化字段的脚本默认值改动，对运行中编辑器里已加载资产实例**无效**——资产文件未变则跨域重载保留内存实例（2026-09-23/24 瞄准分色三轮调色实证）

**症状**：BattlePalette 新增瞄准分色两字段后连续三次改脚本默认值（白 0.45 → 白 0.8 → 金 (1,0.8,0.35,0.8)），每次 refresh 编译 0 错，用户目检始终看到首版白 0.45；用户怀疑"被序列化了"，但 rg 资产文件零命中（文件里确实没有这两个字段）——活体取证 `BattlePalette.Instance` 读出 (1,1,1,0.45)，而 `ScriptableObject.CreateInstance` 的脚本默认值已是金色，**两者分叉**。

**根因**：Unity 对**文件未变更**的已加载资产，域重载时保留内存实例（serialized-data 缓存往返），**不重跑字段初始化器**。新字段首次域重载时被物化成当时的默认值（白 0.45），此后脚本默认值再怎么改，内存实例都冻结在首版值——「资产重存前走脚本默认值」（§Y9 战斗审查条目）只对**重启编辑器/强制重导入**成立，对长跑编辑器会话不成立。且危险潜伏：任何 `AssetDatabase.SaveAssets`（编辑器保存、某工具顺手保存）都会把冻结值烘进文件，把脏值变成"真源"。

**修法**：把拍板值显式写入资产并保存（`EditorUtility.SetDirty` + `SaveAssets` + `ImportAsset` 回读验证）——资产文件成为真源，编辑器内调色从此走文件。**勿只改脚本默认值指望已加载资产跟上**。

**How to apply**：给运行中项目的既有资 serialized 资产加新字段后需要调值时，一律「脚本默认值+资产值」两处同步（或直接写资产）；症状指纹=改默认值编译通过但运行值不变、资产文件缺字段而 Instance 值≠脚本默认；排查用活体对比三读：磁盘资产值 / `Instance` 值 / `CreateInstance` 临时实例值（=脚本默认值），三者分叉即中此坑。

## 75. UGUI Image 空 sprite + Type=Filled 时 fillAmount 被忽略、条恒满——Filled 必须赋 sprite（2026-09-25 头顶条目检实锤）

**症状**：程序化头顶血条/元能条 `Image.type = Filled` + `fillAmount = 血量比` 每帧写入，运行表现=血条受伤不减、元能条初始恒满；代码逻辑、数据源（UnitView.Hp）全对，fillAmount 也写进去了。

**根因**：UGUI `Image` 不带 sprite 时走「简单矩形 Graphic」渲染路径，`Filled` 裁切只作用于 sprite UV——空 sprite 时 `fillAmount` 被静默忽略，永远渲染整条。

**修法**：赋一个运行时程序化生成的纯白 sprite（本案=BattleViewFactory 的 BarBgSprite/BarFillSprite，圆角+黑边框烘进贴图），fillAmount 立刻生效。连锁收益：圆角+黑边也顺手解决（撤四角偏移重投的 Outline 组件——细边在条形上糊，烘边框才 crisply）。

**How to apply**：程序化 UGUI 进度条/血条一律「白 sprite + Filled」，勿裸 Image；症状指纹=fillAmount 正确写入但条恒满。同批还有一条链式引用坑：显隐容器用 `transform.parent.parent.gameObject` 错链到条目根（差点把整条头顶条都关掉）——容器引用用字段显式存。

## 76. 战斗命令合并键粒度必须 ≥ 效应语义来源粒度——"去重"型合并吞掉跨来源命令（2026-09-25 二轮审查 R1）

**症状**：安柏延奏**自己**时客户端元能不减反增（应净 −10，命令只发了 +10）；被协奏者同片自身移动 +10 与协奏 +10/+20 只见一条。Host 状态全量应用正确、下回合快照自愈——**BattleEffectCommandAudit 查不出**（存在性检查对"合并语义"天然盲区：合并丢条 ≠ 漏发整类命令）。

**根因**：MergeDamageEffects/MergeHealEffects 合并语义=**数值相加**（丢条无损）；而 MergeEnergyEffects 语义=**去重取首**（B6a"战技多命中只获一次"）。消耗/协奏获能/移动获能与命中获能共用"目标"这一个键——不同语义来源挤进同一去重键，取首条即静默丢结算事实。

**修法**：EnergyEffect 加来源类别（MoveGain/SkillHitGain/EnsoGain/Cost），合并键=目标+类别——同类别取首（保 B6a 单行动多命中去重）、跨类别各发一条。

**How to apply**：新 BattleEffect 接入命令发射时先问"这个合并键会把谁吞掉"——合并语义是求和可粗键；是去重必须把去重范围（语义来源）编进键。症状归因：客户端某数值"错了但下回合快照自动对"=命令合并丢条类，先查对应 Merge 方法。

## 77. 带上限钳位的资源，"获取"先于"消耗"应用会被钳位吞掉——同段正负增量必须先扣后加（2026-09-25 自协奏实证）

**症状**：安柏元能 30（=上限）延奏自己（消耗 20+协奏获取 10，期望终值 20），实际终值 **10**；元能 20 时同样只剩 0 而非 10。

**根因**：SkillExecutor 的效应序=技能效应在前（+10 协奏）、消耗尾补在后（−20）——ApplyEffects 按列表序应用：+10 先到被 baseEnergy 上限钳位吞掉（30+10→40 钳回 30，**增量静默丢失**），再 −20 → 10。钳位资源（RangedInt）的增量不可交换：`clamp(x+g)−c ≠ clamp(x−c)+g`（当 x+g>max 时左式丢失 g）。

**修法**：元能两段应用——ApplyEffects 把 EnergyEffect 按正负分桶、**先全部消耗后全部获取**（跨行动同段同目标也覆盖：A 爆发 −30 与 B 协奏 A +10 同片时不再依赖行动枚举序）；命令发射序（MergeEnergyEffects 输出）同步先扣后加，客户端增量顺序与 Host 状态一致。拍板=docs/18 决策七"结算序"条（用户原话「应当先扣除，再加」）。

**How to apply**：任何带钳位的资源增量（元能/HP/体力）同段正负并存时，先问应用顺序——消耗先行是安全序（获取后置可吃到钳位余量）；症状指纹=期望 `x−c+g` 实得 `x−c`（获取整个被吞）。同族未决：HP 的伤害/治疗同段顺序未拍板（当前按效应列表序），治疗技能落地时一并定。

## 78. [Autowired] 依赖字段的初始化必须放在 Context.Inject 之后——"寻址阶段"拿到的注入字段是 null（2026-09-25 左上角只有数字无图标实证）

**症状**：战斗 HUD 左上角摩拉/体力计数条只显示数字、图标不渲染（数字走另条刷新链不受影响——症状=组件一半工作一半不工作）。

**根因**：`BattleHud.Bind` 顺序=`ResolveHudReferences()`（寻址+初始化）在前、`Wargame.Instance.Context.Inject(this)` 在后——寻址阶段顺手调 `InitItem(_itemConfig, ...)`，此时 `[Autowired] ItemConfig _itemConfig` **尚未注入=null**；`ItemCounterChip.InitItem` 对 null 配置走 `SetIcon(null)`，而 `SetIcon` 内 `icon.gameObject.SetActive(sprite != null)` **把图标节点主动隐藏**（后续注入完成也不会再亮——SetActive(false) 是持久状态非缺图）。

**修法**：依赖注入字段的初始化挪到 Inject 之后（`InitMyResourceChipIcons()` 在 `Context.Inject(this)` 后调用）；加注入失败防御 Warn（null 时显式报"ItemConfig 未注入"而非静默半渲染）。

**How to apply**：任何 `[Autowired]` 字段的消费点（初始化/寻址回调）逐个核对调用时序——**"寻址（Resolve）与注入（Inject）分离"的 UI 装配模式**下，寻址阶段只存引用、不做依赖消费；初始化动作集中放注入后。症状指纹=组件部分功能缺失且无报错（null 防御路径静默吞掉）；SetIcon 类方法对 null 入参 SetActive(false) 属"防御性隐藏"——消费方应在调用前判空并 Log，勿让初始化时序错误伪装成资产缺失。

## 79. 效果原子的 targetFilter 是"谁受益"的声明位——OnHit 分支漏实现 Caster + 迁移脚本误配 Target，战技获能 +10 发给了被命中的敌人（2026-09-25 用户报障实证）

**症状**：安柏战技命中敌方凯亚，安柏元能不涨（B6a 拍板「战技命中 +10 元能」完全不生效）；实际 +10 被加在敌方凯亚头上（打谁谁充能）。

**根因**（两层叠加+一个隐藏坑）：
① `SkillEffectConfig.targetFilter` 是效果原子"谁受益"的声明位，但 `EffectCompiler.CompileOnHit` 只实现了「命中目标（默认）」与「CasterRadiusAllies 群体」两分支——**targetFilter=Caster 在 OnHit 路径从未被消费**，恒走命中目标；
② B-1 迁移脚本把三战技获能原子（安柏双矢/凯亚霜袭）targetFilter 配成 0=Target——语义=受益者是被命中的敌人；芭芭拉水之浅唱则**整个获能原子漏配**（effects 只有伤害/附着/治疗）；
③ 同链路隐藏坑：`TurnResolver.ApplyEffects` 对元能效应**逐条累加**（两发箭矢=两条 +10 → 状态 +20），而命令层 `MergeEnergyEffects` 按 (目标,类别) 去重只发 +10——**状态与命令口径不同步**，修好①②后此坑立即显形（客户端显示 +10、Host 状态 +20，下回合快照才自愈）。

**修法**：`EffectCompiler.CompileOnHit` 补 targetFilter=Caster 分支（受益者=施法者/行动者）；三战技资产获能原子 targetFilter 0→1 + 水之浅唱补配 OnHit[EnergyGain Caster value 10]；`SkillHitResolver` 旧技能兜底的隐式获能原子同步 Caster；`ApplyEffects` 元能两段应用按 **(目标,类别) 去重**——与 MergeEnergyEffects 命令合并口径恒等（B6a「多次命中只获一次」由此在状态层真正成立）。

**How to apply**：①新效果原子落地时先核 targetFilter 全部分支是否被编译器消费——枚举里存在≠管线里生效（本次 Caster 枚举值在 OnCast 有分支、OnHit 没有，静默回落默认分支）；②迁移脚本批量生成原子时逐原子核对"谁受益"语义（B6a 口径文档写的是**行动者**，脚本按默认值 Target 落盘=受益者漂移）；③凡命令层有"去重/合并"口径，状态应用层必须同口径——否则状态与显示背离、快照自愈掩盖累积误差（症状指纹=命令显示量 ≠ 下回合快照量）。

## 80. 命中类效果的命令必须携带命中时刻——只有 Damage 带 launchMs，其余命中产物（元能/治疗）片头即跳（2026-09-25 用户报障「使用了战技立刻获得元能」）

**症状**：安柏战技命中敌方凯亚——箭矢延迟起飞、飞行、落地弹伤害数字全按时序走，但施法者元能在**片播放起点**就 +10（前摇都还没播完）。

**根因**：B-S1 时轮只给 Damage/消散命令带了 launchMs（发射时刻），命中链产出的其余效应命令（StatChange 元能/Heal）**没有任何时序元数据**——客户端在命令枚举处理时同步应用（`ApplyEnergyDelta` 立即执行）；而 Host 侧其实已算出精确命中时刻（ProjectileResolver 接触判定 hitT），只是没往下传。

**修法**：命中时刻全链透传——ProjectileResolver 把接触时刻 hitT 作 hitSeconds 传入 Hit()/CompileOnHit()/CompileAtom；EnergyEffect/HealEffect 加 HitSeconds；EmitSliceCommands 发元能/治疗命令时命令 launchMs 字段填命中毫秒（union 载荷复用为"应用时刻"，0=立即）；客户端 StatChange(元能)/Heal 分支 launchMs>0 → 协程到点再应用（与箭矢落地同步）。

**How to apply**：①命中类效果（获能/治疗/未来 OnVanish 等）新增命令映射时**必须**携带命中时刻——Host 已算出的时序数据（hitT）勿半路丢弃，只给 Damage 独享时序=B-S1 的半截工程；②union 命令字段跨类型复用时同步改 Header 注释明确各类型语义（launchMs=发射延迟 vs 应用时刻）；③客户端同步应用的命令处理器（非协程）加新字段时先问"这条命令有没有时序语义"——症状指纹=某数值在片头瞬跳而对应视觉事件（箭矢/移动）还没发生。

## 81. 敌我判定 playerId 口径在 1v1 下恒等价 team，9 处混用带病存活到 2v2 必炸（2026-09-25 三轮审查 C2）

**症状**：无（潜伏）——1v1 对局 playerId≠恒等价 TeamType≠，任何敌方筛选/我方目标域/投射物命中集合都"看起来对"；一旦 2v2（P1+P3 vs P2+P4），队友会被当敌人打进命中集合、协奏 Buff 发不到队友、延奏目标域漏队友单位。

**根因**：两种语义混用同一比较——**操控权/资源归属**（谁的单位、谁的手牌）与**阵营判定**（敌方/我军）在 1v1 下恰好同构，写的时候无感知。9 处混用：ProjectileResolver 敌方筛选、EffectCompiler（Contract 校验+AllAllies+CasterRadiusAllies+WouldHitProjectile）、SkillHitResolver.FindEnemiesAt、BattleHeuristics.FindNearestEnemy、AIDebugBrain 两处、BattleHud（瞄准/预览/队列色）。多处注释已自我承认"1v1 暂代，B7 换 team 字段"——正确原语 UnitIdentity.IsSameTeam 一直存在但消费方没用。

**修法**：口径原则单源化——**阵营判定=TeamType、操控权/资源归属=playerId，勿混用**；预判链签名统一 casterPlayerId→casterTeam（FindEnemiesAt/BaseSkill.WouldHitEnemyInDirection/EffectCompiler.WouldHit*/BattleHeuristics.PreviewLineTargets 等）；HUD 单位查找拆 UnitSide.Mine（操控权）/MyTeam/Enemy（阵营）三向。BattleHud.CreateView 队伍色绝对映射（A=我方色）保留=B7 分端 viewer 重定议题（已有登记）。

**How to apply**：新增敌方筛选/我军目标域代码一律 TeamType 比较（快照 UnitState.team 字段已带，sim.GetTeamOf(playerId) 查队伍）；自查指纹=`playerId !=`/`OwnerPlayerID !=` 出现在"敌人/我方"语义处（合法保留处=操控权与资源归属：上交归属校验/CollectMajurs/chip 刷新/手牌归属）。

## 82. 「轻提示」通道选错——提示条 SetTip 文字切换太隐晦，用户实测看不见（2026-09-26 报障返修）

**症状**：用户选敌方单位→移动瞄准→点可选格提交，预期弹「这不是你的角色」轻提示——实际"未看见弹窗"。Console 无错误、逻辑拦截本身生效（Host 校验链正常）。

**根因**：通道选错——首版用 HUD 提示条 SetTip（Battle_Tip* 键，与「选择移动方向」同一根文字条）：纯文字原地切换无入场动画无弹窗感，玩家注意力在棋盘上根本不会注意到条上文字变了。项目轻弹窗正主=**PopupManager.ShowToast（顶部滑入、可堆叠去重、Wish_NoPrimogem/Deck_Full 同款）**，且 toast 文案表=**PopupText**（非 UIText 战斗段）——首版连表也写错了。

**修法**：提交拦截改 ShowBattleToast→PopupManager.Instance.ShowToast(new LocalizedString(TableName.PopupText, key))；键迁移 Battle_NotYourUnit/Battle_MinorUnit 落 PopupText 表（UIText 旧键 12033/12034 删净）；PopupManager 常驻根断链降级 Warn。

**How to apply**：**需要玩家"看见并理解"的即时反馈（拦截/失败/不可用）一律 PopupManager.ShowToast**；提示条（Battle_Tip*）只承载"当前该做什么"的持续引导文案；toast 文案键落 PopupText 表、提示条文案键落 UIText 战斗段——通道与表一一对应勿混。

## 83. 本地化桥脚本：StringTableCollection 类型不可达+StringTable 无 SetValue——本地化写入必须走 SharedTableData+语言表资产直连（2026-09-26 实证）

**症状**：exec_editor_script 写本地化表——`using UnityEngine.Localization.Tables` 后用 `StringTableCollection` 类型报 CS0246（类型不存在）；改 `StringTable.SetValue(id, value)` 报 CS1061（成员不存在）。

**根因**：桥脚本 Roslyn 环境引用集不含 StringTableCollection 所在定义（编译不可达）；Tuanjie 的 Localization 版本 StringTable 无 SetValue 方法——表内条目写值 API=AddEntry(id, value)（新条目）或 TableEntry.Value 直赋（已有条目）；另 LocaleIdentifier 是非可空值类型（`!= null` 直接 CS0037）。

**修法**（本地化写入标准姿势）：①FindAssets("t:SharedTableData") 按资产名（"UIText Shared Data.asset"/"PopupText Shared Data.asset"）加载共享数据；②FindAssets("t:StringTable") 按表名前缀（UIText_/PopupText_）加载各语言表；③加键=shared.GetEntry(key) 查重→shared.AddKey(key, id)（指定 id 重载）；④写值=table.GetEntry(id)==null ? table.AddEntry(id, value) : entry.Value = value；⑤SetDirty(shared+各表)+SaveAssets+回读核验。

**How to apply**：见 gic-localization skill 陷阱节（同日补录）；各表 id 体系独立——UIText 用手编 12000 分段，PopupText 走 Unity 自动全局大 id（取表内最大+1 续排，勿照搬 12000 段）。

## 84. TMP 大字描边：UGUI Outline 固定像素式在缩放视口下不可见——大字一律用 SDF 着色器原生描边（2026-09-26 报障返修）

**症状**：倒计时数字（61.2pt）加 UGUI Outline（effectDistance 3,-3）用户目检"未看出有描边"。

**根因**：UGUI Outline=复制网格 4 副本对角偏移染色——粗细是**固定画布像素**且只有 4 个对角方向（大字笔画间有断缝）；画布 2560 宽在用户视口按 scaleFactor 缩放（如 1280 窗口=0.5），3px 描边只剩 ~1.5 屏幕像素——视觉归零。小字号（伤害数字 ~40pt 配 2.2px）同样受缩放压缩，只是未被告障。

**修法**：TMP 文字描边用 SDF 着色器原生 `_OutlineWidth`/`_OutlineColor`（宽度相对字形、随缩放恒定、连续无断缝）——**运行时独立材质实例**（`new Material(fontSharedMaterial)` + SetColor/SetFloat + 赋 `tmp.fontMaterial`），勿直接改共享字体材质（全项目文字共用会全员描边）；实例调用方 OnDestroy 释放（TMP 不自销，§63 生命周期纪律）。zh-cn SDF=TextMeshPro/Distance Field 全属性在；图集 4096 已到上限不会重建（材质实例 _MainTex 引用不失效）；若字体材质无 _OutlineWidth 属性（变体 shader）应 Warn 降级。

**How to apply**：新 UI 需要文字描边（尤其大字/要跨分辨率恒定可见）直接 SDF 原生描边；UGUI Outline 只适合"同屏固定像素量的轻投影/小字"场景。倒计时实现=BattleHud.TopBar.cs（_countdownOutlineMat），宽度=BattleHud Inspector「倒计时描边宽度」0.08 可调（迭代链 0.3→0.22→0.15→0.08，2026-09-26 用户三拍「调细」——0.08 已按 §74 流程重烘 prefab）；**伤害数字已同法迁移（2026-09-26 拍板「让伤害数字也用」）**=BattleDamageNumbers（池条目独立材质实例 Entry.OutlineMat+OnDestroy 统一释放，宽度=Inspector「描边宽度」0.08 同口径可调，迭代链 0.22→0.15→0.08）——全项目 UGUI Outline 文字描边已清零，勿再加回。**§74 冻结陷阱复发注记（同日）**：BattleHud 组件挂 prefab——「倒计时描边宽度」0.22/0.15 两改脚本默认值均未生效（prefab 烘焙/缓存值恒 0.3，用户目检"两次调细没变化"即此），修复=LoadPrefabContents+反射 SetValue+SaveAsPrefabAsset 烘 0.15 进 prefab；**改"挂 prefab 组件"的 [SerializeField] 默认值后必须同步烘 prefab**（运行时 AddComponent 的组件如 BattleDamageNumbers 才吃脚本默认值）。另证（探针）：祈愿界面卡池文字描边本就是 SDF 原生——zh-cn SDF 共享材质本体 _OutlineWidth=0.15 黑（角色名 128.7pt）、zh-cn SDF 1 预设 0.08 白（称号 150pt），与倒计时/伤害数字同族无需迁移（2026-09-26 起倒计时/伤害数字终值 0.08 与称号预设同宽）。

## 85. 贴图可见边距陷阱：同 sizeDelta 拼装的多张贴图可见缘天然错位——「X 比 Y 小」类报障先实测贴图可见半径，勿当设计拍板执行（2026-09-26 拖动圆盘实证）

**症状**：拖动瞄准大圆盘的半透明阴影可见缘比金色描环明显小一圈（约 17%），用户报障「半透明阴影比圆环小一点，这是不对的」。首轮误读为「再缩小阴影」的设计拍板（×0.92 收缩比）反向放大了错误，用户澄清后回滚修正。

**根因**：`disc.png`（TabGlyphs 实心盘）的可见圆缘只占纹理半宽 **0.830**（四周大片透明边距），`circle.png`（Skills 细环）的描环线贴纹理外缘 **0.998**——两张贴图同 sizeDelta 摆放时，可见缘天然错位 ~17%（340 名义半径下阴影只显示到 ~282）。同尺寸≠同可见尺寸。

**取证**：Unity 侧 editor 脚本 RenderTexture.ReadPixels 扫中心行 alpha 带（外缘比例=0.830/0.998 实测）。注意 **System.Drawing 读该 PNG 的 alpha 恒 0**（格式/预乘误读不可信）——PNG 像素取证一律走 Unity 导入后的纹理实测（与「识图 AI 不可作内容判定依据」同族：视觉差异数字必须实测）。

**修法**：实心盘纹理（大圆盘阴影+小圆盘）×`实心盘贴图补偿` 1.202（=0.998/0.830）放大，可见缘贴齐描环线/名义半径；多出的透明边距被描环盖住不可见。常量在 BattleHud.cs（实心盘贴图补偿），换贴图资产按实测重算。

**How to apply**：①用户报「X 比 Y 小/不对/错位」类视觉差异，先像素级量各贴图**可见缘比例**再动手——透明边距是素材常态，勿直接当"缩小/放大"设计拍板执行；②多张贴图拼装对齐按可见缘而非 sizeDelta；③补偿系数=目标可见缘比例÷本贴图可见缘比例，写注释留实测数字。

## 86. 板面点击视差：拾取交平面用地块底面 y=0，而玩家视觉点击面是地块顶面——俯角下交点向远端漂 0.2~0.6 格，点推荐格上半部被解析进邻格「判空白」（2026-09-26 报障「点到推荐格无反应」，用户直觉「和角度有关」正确）

**症状**：点击式与拖拽式瞄准，明明鼠标点在推荐高亮格上却无反应、被当成点空白（瞄准态被取消回选中态）；时好时坏且**位置相关**——越靠屏幕上方的格越容易坏、点格下半部基本正常；拉近视角后更糟。单位选中同族（点某格上缘选中了屏幕上方那格的单位）。

**根因**：拾取链 `BattleHud.OnBoardTap → BattleCameraController.TryGetBoardPoint` 把指针射线交在 `Plane(Vector3.up, Vector3.zero)`＝**地块底面 y=0**（注释自书「地块底面」）；而玩家看到并点击的是**地块顶面**（草顶 `_tileTopHeight`=0.5、水顶 0.36，瞄准高亮 quad＝表面+0.03，`BattleBoard.GetSurfaceHeight`）。射线穿过 0.5 高的视觉面后再坠 0.5 才达 y=0，交点沿视线**向远端（屏幕上方）漂 h/tan(射线俯角)**：屏幕中心射线（俯角 55°）≈0.37 格；**透视相机越靠屏幕上方射线越平（俯角越小）漂移越大**——默认视轴距离 35 下棋盘远端格 ≈0.55 格、近端格仅 ≈0.19 格（故「有时候」坏）。解析进邻格后：邻格不在 `_aimCells` → 走「点空白」分支 `ExitAiming()`。点击式点格与拖拽式松手后「点格改待定」共用 OnBoardTap 一条链，故两式同坏；拖动圆盘的盘位→方向/距离解析是画布空间，不经板面拾取，无此问题。俯角 90°（正俯视）漂移=0——纯角度问题，与用户直觉一致。

**修法**：取格拾取改**两遍收敛**（`BattleHud.TryPickBoardCell`）：①射线先交「地块顶面高度平面」（`BattleBoard.TileTopHeight` 新公开 getter）初判格；②初判格为水面（表面更低）时按其真实表面高度再交一次收敛（表面高度仅两档，二次即稳；水/草交界 ≈0.1 格窄带内取水面格，视觉本就含糊）。新增 `BattleCameraController.TryGetPlanePoint(screenPos, planeHeight, out point)`；`TryGetBoardPoint`（y=0）保留给相机平移抓取——grab/current 同在 y=0 面、差值恒定，平移手感不受视差影响，勿顺手改。

**How to apply**：①棋盘/地面类点击拾取的交平面必须取**玩家视觉点击面的实际高度**（地块顶面/水面），勿用抽象 y=0 底面；漂移公式=h/tan(射线俯角)，透视相机下屏幕各处俯角不同、视线越平漂越大；②高度多档地形用「先交最高面初判→按格查真实表面高→再交一次」两遍收敛，勿硬编码单一平面；③报「点到了却没反应/判空白」且位置相关（越远越坏、格下半部正常）＝本陷阱指纹。

## 87. 「拖回键区取消」用键槽矩形命中 vs 瞄准轮盘距离带几何相吃——短拖（1 格）松手必被判空放（2026-09-26 拖动瞄准报障「只拖最近的1格松开判定我空放」）

**症状**：拖动式瞄准只拖最近 1 格（如移动）松手被判空放/取消——拖动中金色待定明明已实时显示，松手即消失。

**根因**：松手取消判定 `ReleaseOverDiscOrCancel` 用**原始指针**对「技能盘任一键槽矩形」做命中（拍板本意=王者荣耀「拖回键区取消」+防微拖误触）；而距离转盘把全臂程映射进大圆盘半径 340px——臂 5 格时「第 1 格」盘距带=0~102px，**整带都在键槽 220×220（半宽 110px）矩形内**：短拖松手指针必然还压在起手键槽上→判「拖回键区」→ExitAiming；右侧键簇（skill 槽心 (1971,302)↔burst (2253,302)，矩形仅隔 39.6px）连「第 2 格」带（102~170px）也被邻键矩形盖住。几何实测=editor 脚本 PrefabUtility.LoadPrefabContents dump 槽位（画布 2560×1440；move (179,504)/cancel (2406,1123)）。

**修法**：取消区与瞄准带解耦——**键槽矩形不再作松手取消判定**（ReleaseOverDiscOrCancel 只留取消钮）；「防微拖/拖回取消」由**键心死区**承接：盘位距轮心<死区半径（=小圆盘半径 56——小盘压着键心=手指未真离键，可视判据）时瞄准解析返回 null，松手走 !pending 取消；金色实时反馈即取消预告（盘拖回键心金色即隐）。k 映射同步改**死区缘=第 1 格、盘缘=最远格**（盘距越过死区后的比例×臂长），保证死区不吞格带。

**How to apply**：①「拖回 X 取消」类防误触判定先量取消区与合法操作区的**几何重叠**——整块 UI 矩形当取消区时，映射进该区域的合法选择全被吃掉；②轮盘/摇杆类内环距离带必然贴着起手键，取消区取「键心小死区」而非「键矩形」；③报「短拖/轻拖被判取消」先 dump 控件几何（槽位/尺寸/映射带）算重叠，勿先怀疑输入层。

## 88. 轮盘瞄准的判定基准之争——三轮收敛终版=「盘=标尺」（判定相对盘心+小盘不出盘+盘入屏）；位移基准/盘缘分母/盘位镜像三版均被用户否决（2026-09-26 拖动瞄准自适应位三轮迭代）

**症状（设计三轮迭代）**：用户五拍「大圆盘应当自适应位置，保证玩家能拖动到大圆盘上任何位置」→ 首版盘位镜像（小盘=圆心+位移×预算归一半径，不贴鼠标）被二拍打回「小圆盘应当始终在鼠标位置」→ 二版（小盘贴鼠标+输入=「按下点→指针」位移+步数分母=按下点到盘缘行程）被三拍定稿「1.拖动的格子判定应当是相对于大圆盘中心 2.小圆盘不可超出大圆盘（需确保技能按钮不会超出屏幕）」。

**根因**：圆心自适应挪位后，「小盘贴鼠标」「盘缘=最远格」「起手无预选」三者不再天然成立——不同基准选择各救一头、丢另一头：位移基准（按下点→指针）起手干净、方向直觉，但盘上位置≠瞄准真值（盘缘谎报，靠盘缘分母修补仍被否）；绝对基准（相对盘心）盘=标尺全真，但键位≠盘心时起手即有初始待定（按键在盘上的偏移直接成初始瞄准值）。**用户两轮否决的取舍方向=盘上位置必须真、贴鼠标必须真；起手预选为接受的代价。**

**终版（三拍定稿）**：①大圆盘圆心=键心沿两轴 clamp 夹进画布〔盘半径+小盘半径+边距〕（盘不超屏）；②小盘=指针贴身且**夹在盘内**（盘心距≤盘半径，拖出盘范围时贴盘缘=该方向拖满）；③**格子判定基准=盘心**（盘心→小盘位移定十字方向+盘距比例定步数，盘心死区缘=第 1 格、盘缘=最远格）；④键位≠盘心时起手即有初始待定（移动鼠标=连续改选）＝预期行为勿当 bug 修；⑤拖回盘心死区=取消预告（金色即隐）；⑥技能按钮整件不出屏（布局拖拽夹边从中心 2%~98% 收紧为整件+16px——三拍括注核验发现原钳制只夹中心、半宽件可挂出屏外 ~59px）。

**How to apply**：①轮盘类交互收到「判定相对盘心」类需求时按字面实现绝对基准，勿自作聪明改成位移基准——标尺真值优先于起手干净；起手预选的代价要在交付说明里明示；②「跟随件贴输入设备」（小盘贴鼠标）是用户底线，任何归一化/镜像/预算补偿做在解析层，勿动跟随件位置（两版镜像均一轮被否）；③「确保 X 不超屏」类括注先核现有钳制的实际口径（中心夹≠整件夹），再收紧。

## 89. 地形格间缝隙两连：地块 mesh 0.96 见方（几何缝）+ 每格自带半透明水面（渲染缝）——半透明面片分格必显缝，合并焊接单 Mesh 才是终解（2026-09-26 战斗地形无缝批）

**症状**：用户报「战斗地图的地形之间不要有缝隙」。第一轮修完（地块 mesh 边缘顶点 XZ ±0.48→±0.5）草地正确，但水面「不完整，能看到缝隙」。

**根因两层**：
①**几何缝**：TileGrass/TileWater/TileStone 三 mesh 主体盒 XZ 只有 0.96×0.96，而 BattleBoard 按 1 格间距摆放——每块四周各留 0.02，相邻块间 0.04 宽可见缝（meta GUID 密文陷阱：文本反查 GUID 假阴性，须 AssetDatabase.GUIDToAssetPath）。修法=边缘顶点扩到 ±0.5 严丝合缝；草叶装饰顶点（内位）不动、Y 全不动（站位高度口径 0.5/0.36 不变）。
②**渲染缝（半透明固有）**：不透明地形（草/石）几何扩满后无缝；但水面材质 BattleWaterFlow 是 **Transparent 队列 + Blend SrcAlpha OneMinusSrcAlpha + ZWrite Off** 的半透明面片，每格自带顶面时格界必有缝、**不可在分格方案内修复**：(a) 相邻面片在格界 MSAA/像素覆盖双重混合，混合色≠单层色→格界显浅色网格线；(b) 每格 UV 0..1 采样整张贴图，battle_water 上下缘不无缝（上缘均值 0.170 vs 下缘 0.243、角点 0.067~0.086 远暗于中心 0.231）→格界图案跳变显暗缝线；(c) 顶点波浪虽在共享边同位移不裂（wave=f(worldPos)，重合角点同值），救不了 。

**修法（水面=整片焊接单 Mesh）**：BattleBoard.BuildWaterSurface——所有水/沼格合并为单 Mesh，**相邻格共享角点焊接成同顶点**（波浪位移天然连续、覆盖无格界），UV=格角世界坐标（贴图 Repeat 每格重复一次=与旧同密度，流动图案跨格连续，顺带消灭 (b)）；水面材质取水地块 prefab 材质槽 1 携带（其顶面 submesh 1 已退役为空三角、槽位保留专作材质载体，避免场景接线）；WaterSurface 挂 Tiles 根下随建盘幂等重建，阴影关。星落湖 80 水格实证：320 未焊顶点→108 焊接角点、160 三角全上向法线、编辑模式建盘断言全绿。

**第三轮（波浪动态露缝）**：合并水面后用户再报「随水面动态变化仍见缝隙出现」。根因=**水格方块自身的墙**：每格水 tile 原为闭口盒（四壁 0..0.36），退役顶面时墙未动——顶点波浪把水面压到 0.36 之下（±0.03 波谷）时**墙顶边穿出水面**（全湖每格界两堵共面墙=泥土色网格线随波谷动态浮现）；且透过半透明水面恒能看到内壁网格（约 14% 透射）。修法=TileWater.mesh submesh 0（四壁+底面）一并退役为空（0/0/2=只剩 0.30 湖床 quad）——岸线挡视线由相邻草/石地块的墙负责（水墙本就与之共面冗余）；水下只剩连续湖床，穿墙源与透射网格同灭。附带=水面顶点细分（BattleBoard「水面细分」默认 4=顶点间距 0.25 格，1392 焊接角点/2560 三角）：每格 4 顶点时顶点波浪呈格状折痕（波长≈2.7 格仅 11 采样），细分让波面平滑可调。

**第四轮（贴片到水面下）**：水面上单位用移动瞄准，推荐高亮「到水面下了」。根因=**表面贴片抬升量低于波峰带**：瞄准高亮 quad=表面+0.03、选中金色圆盘=表面+0.024，而波浪水面高至 表面+波峰带（波场 sin+0.5·sin 峰值 1.5×_WaveAmplitude=0.03）——波峰 ≥ 贴片刻贴片被半透明水面叠画盖过（同透明队列按距离排序，贴片更远先画→水面叠上=「水面下」观感）。修法=BattleBoard.GetDecalHeight(cell, lift) **表面贴片高度单出口**：表面+抬升量，水/沼格再加 GetWaterWaveMaxHeight()（实读水面材质 _WaveAmplitude，将来调波浪幅度自动跟随；改 shader 波场公式须同步 1.5 峰值系数）——两调用点（瞄准高亮 0.03/选中标记 0.024）全走单出口。断言：水格贴片 0.42>波峰 0.39、草/石格 0.53 不受波峰带串扰。

**第五轮（底座圆盘被浪穿模，拍板「底座圆盘也改」）**：第四轮修贴片后用户拍板把同族的**水上单位底座圆盘**一并处理——单位站位=名义水面（0.36），波浪（±0.03）穿盘而过。修法=BattleBoard 新增 **GetVisualSurfaceHeight(cell) 视觉表面高度单出口**：水/沼格=名义表面+波峰带+0.01 贴面余量（0.40），**CellToWorld/ContinuousCellToWorld/GetDecalHeight 全部改走它**——单位立牌/底座圆盘（局部 +0.02→0.42）/投射物路径/贴片在水面上一致抬过波峰带；**GetSurfaceHeight（拾取 §86 两遍收敛水面格第二交、Host 口径）保持名义 0.36 不动**——波峰带纯视觉、拾取平面落波带中值最优。断言：水格 CellToWorld=0.40>波峰 0.39、连续版同高、草格 0.5/0.53 全不变。水上单位=飞行/两栖（步行不可入水），悬停 0.04 于名义水线上方观感成立。

**第六轮（远端贴片仍到水面下=透明排序，高度修复后残余）**：第五轮后用户再报「安柏向北方瞄准，第一格正常，后四格在水面下」并授权暂停现场取证。活体取证实锤：**贴片高度全对**（水格 0.43/草格 0.53 恒高于波峰），真根因=**单 Mesh 水面的透明排序按整物体包围盒中心**：Unity 同队列（3000）透明件按「renderer 包围盒中心→相机距离」远者先画，整片水面一个 renderer（湖心距相机 13.86）——比湖心远的贴片（北臂 12_10~12_13 距 14.15~16.21）先画、被半透明水面叠画盖过=「水面下」；比湖心近的第一格 12_9（13.54）后画正常。**角度/位置相关**=此前验证恰在近侧未暴露。修法=水面 shader Queue 降 `Transparent-1`（2999，BattleWaterFlow.shader Tags 一行）：一切 3000 标准透明件（瞄准贴片/立牌 sprite/选中金盘/箭矢）恒后画于水面之上；水下无其它透明物（湖床 2000 不透明写深度），零副作用。**与⑧互补**：不动贴片队列（保贴片 vs 立牌距离排序），降大面积透明表面队列。现场取证方法论再证：暂停态先 resume 单帧解握手（§坑③），反射脆弱时按名寻址（AimHighlight_{x}_{y} 自带格坐标）+全公开 API（BattleBoard）零反射取证；Camera.main 在战斗场景为 null（相机未挂 MainCamera tag，立牌 billboard 同款坑），取场景 Camera 实例。

**How to apply**：①新增地形/水面类地块先量 mesh 实际尺寸 vs 格间距（编辑器读 bounds/顶点范围），勿信"应该是一格"；②**半透明表面分格渲染必显格界**（双重混合+UV 跳变双源，均不可在分格内修补）——整片表面需求一律合并焊接单 Mesh+世界坐标 UV，勿试图靠扩边/微重叠（重叠=更宽的双重混合带）；③**水下勿留格子墙**：闭口盒墙顶会随波浪下探穿出水面显动态缝——水下只有连续湖床、岸壁挡视线交给相邻地形块；④贴图 Repeat+世界 UV 的图案密度=每 1 世界单位重复一次，改密度调 _MainTex_ST 而非改 UV 写法；⑤顶点位移类波浪按波长 1/8~1/4 细分采样密度（每格 4 顶点不够），共享角点必须焊接成同顶点防撕裂；⑥退役 submesh 用 SetTriangles(空数组, i) 保留材质槽位比删 submesh+改 renderer 数组更稳（材质槽可作跨对象材质载体）；⑦**动态表面上的贴片（高亮/标记/选中圈）高度一律走 GetDecalHeight 单出口**，勿手写 GetSurfaceHeight+常数——抬升量必须清过波峰带，否则波峰经过即被水面盖过；⑧透明队列内「远处先画」规则=同队列贴片与半透明表面的遮挡关系由几何高度决定——**贴片队列勿硬抬**（破坏与立牌 sprite 的距离排序），遮挡问题靠⑩降表面队列解；⑨**动态表面上的站位视觉件（单位/投射物/贴片）高度一律走 GetVisualSurfaceHeight（贴片经 GetDecalHeight 间接走它）**，与拾取/Host 名义表面（GetSurfaceHeight）分离——视觉波峰带与判定几何解耦，勿把波峰带写进 GetSurfaceHeight（拾取第二交平面会漂）；⑩**单一大面积半透明表面（水面/雾面/大面积玻璃）渲染队列降到 Transparent-1（2999）**：合并单 Mesh 后透明排序按整物体中心算，远端小透明件必被后画盖过且角度相关难复现——凡「表面下大片透明板+板上方大量小透明件」结构，一律把板的队列压到标准透明件之下，小件队列保持 3000 不动；⑪**同队列两个透明件遮挡 bug 先算「各自包围盒中心→相机距离」再下结论**——与几何高度无关的「时隐时现/角度相关」遮挡=排序指纹。

---

## 90. 桥脚本环境与运行时取证坑（exec_editor_script / exec_runtime_script；2026-09-13/23 实证合集，2026-09-26 自 CODELY.md 记忆并入）

**exec_editor_script（Edit Mode 内联脚本）**：

- 内联脚本用 Newtonsoft `JObject` 必报 CS0433（与 Unity.Localization.ThirdParty.Editor 撞名，脚本环境无法 extern alias）——计数/取字段改用 `Regex.Match`，或返回原始 JSON 字符串在 AI 侧解析；本地化表桥脚本写入姿势/条目类型/字符串转义/zh-TW code 四坑=gic-localization skill「桥脚本」两节 + §83。
- 桥脚本环境引用集不含 UnityEngine.VideoModule——`VideoClip` 类型直接 CS0246；mp4 接线以 `AssetDatabase.LoadAssetAtPath<Object>` 加载 + 反射读写目标字段（实例运行时仍是 VideoClip，仅静态类型不可达），width/height/length 元数据经 GetProperty 反射读（2026-09-27 B-S3 视频接线实证）。

**exec_runtime_script（Play Mode 活体取证）**：

- **动真实存档的断言必须先快照+finally 恢复**——编辑器 Play 用的就是玩家真实档（LocalLow/HGAME/gic/gic_save.json，删档测试模式是否启用勿假设）：GetItemCount/ownedUnits 快照→恢复（未拥有条目=Remove、count=0 复活态=还原 0）+RebuildOwnedCards；TimeUtility 偏移测试尾 reset。
- 脚本正常完成后 Play 不自动退出——紧接要 refresh/编译先手动 stop（桥随后推 state=stale+custom_tools_reloaded 属常态，unity_refresh 重连即可）。
- 用户暂停现场（isPaused）时握手直接 Operation timed out 不报原因——先 unity_editor resume 再取证。
- 池化面板/常驻管理器在 DontDestroyOnLoad 的 GameScene/UIRoot 下 get_hierarchy 看不见，须 `FindObjectsByType(FindObjectsInactive.Include)` 反射读。
- 懒建/构建后才存在的私有字段每断言点现取（顶部缓存=null→NRE 或假失败）；无参私有方法反射调用=Invoke(ctrl, null)，传 new object[]{null} 报 parameter count mismatch。
- 断言失败先 try/catch 打印完整内部堆栈定位归属（脚本 vs 产品代码）；活体取证时序纪律（超时污染/暂停态/按名寻址/Camera.main=null）见 §64b/§39/§89。

## 91. 视频资产内容替换：Play 态 VideoPlayer 握文件句柄锁死覆盖 + 管道过滤掩盖 ffmpeg 失败（2026-09-27 实证）

**症状**：对已入库且被 VideoClip 引用的 mp4 做内容替换（`ffmpeg -y` 覆盖）「流程看似成功但覆盖没生效」——探测发现游戏内文件仍是旧内容。
**根因**：①编辑器停在 Play（含暂停态）时，VideoPlayer/WMF 解码器握着 mp4 文件句柄，ffmpeg 打开输出报 Permission denied；②`ffmpeg ... 2>&1 | Select-String "frame="` 过滤掉了错误行，且 PS 命令链 `;` 串联时整体 exit code=最后一个命令的——ffmpeg 失败被后续 Copy-Item 成功掩盖。
**修法/纪律**：①改写被 VideoPlayer 消费的 mp4 前先 `unity_editor stop` 退出 Play（既有授权 2026-09-16「之后你可以自行退出play」）；②覆盖后必做**探测回读**（ffprobe duration/帧数 vs 预期值）确认新内容落盘，勿信命令链 exit code；③要看 ffmpeg 报错时用 `Select-Object -Last N` 看尾部全文，勿 Select-String 过滤。
**连带**：落盘后还需 `unity_editor refresh` 重导入（VideoClip 缓存的 length/width/height 不会自动刷新）+编辑器回读断言（桥环境 VideoClip 类型不可达→Object+反射，§90）。
**连带二（2026-09-28 待机循环首裁翻车）**：循环段裁剪勿用 `select='between(n,a,b)'` 过滤器+`-r`——select 保留原 PTS（输出首帧时间戳仍在 1.4s 处），`-r` 会用重复帧填补 seek 空洞（dup=34 → 产物前段冻结假循环，编码器看似正常）；正解=`-ss a/fps` 输入端 seek（时间戳归零）+`-frames:v k`。**穿帮指纹=验证脚本把重复帧当完美周期：检出「最优循环」bbox 恒定/零漂移/接缝 0——三项全绿即中此坑勿信**；全案=gic-paperdoll skill 生成配方第 4 步。

## 92. 立牌「陷地」归因两连反转 + 归一化机制凭 meta 推断翻车：机制结论必须活体实测，素材/渲染/几何三层归因以用户目检+像素数据双定（2026-09-27 立牌缩放/离地批实证）

**症状**：①凯亚全身立牌「脚有一点陷入地下」；②立牌高度对比分析中「sprite 路线按 tight bounds 归一、视频路线按整帧归一=基准分叉」的机制结论写出后需推翻。
**根因**：①两次归因反转——首版归因=素材底部 alpha 16~102 渐隐行压地面线混色（像素实证存在但**非主因**），用户目检纠偏「原因不是画图，而是底部圆盘」：实体不透明盘面 y=0.52 高过补偿前脚底 0.507（盘面在世界高度上确实「高于」脚底 0.013），脚站盘心=「栽进坑」观感——**素材侧像素证据齐全也可能不是主因，渲染/几何层归因用户一眼就能定**；②`spriteMeshType: 1`(Tight) 被想当然推出「bounds=alpha 裁切」，活体实测 sprite.bounds=**整画布**（608×1088→Extents 3.04/5.44 精确等于半宽半高）——Tuanjie 该构建 bounds 恒为整 rect，两条立牌路线归一基准其实相同。
**修法/纪律**：①归因结论落档前必须过活体实测（exec_runtime_script 读 renderer.bounds/sprite.bounds/transform 链）——尤其「X 路线 vs Y 路线基准不同」类机制断言，一行回读就能定案；②报障排查顺序=先问渲染/几何层（盘/排序/深度）再查素材像素——素材证据易得易误导（渐隐行真实存在且诱导归因）；③补偿值先现场运行态调参目检（AvatarTilt.localPosition 即改即看、退 Play 回滚零风险），确认值再烘资产；④YAML 里序列化字段名带双引号（`"\u79BB..."`），rg 模式须含引号+用无反斜杠的十六进制尾段（`5EA6": 0.5`）定位值，全字段名正则在 PS 双引号转义链下不稳定（Select-String 直印行更稳）。
**连带**：盘半透明后所有写盘颜色的路径须过单出口保 alpha（WithDiscAlpha——SetFrozenVisual 直接 sharedMaterial.color=满色会复辟实体观感）；盘透明化排序=sortingOrder -1（恒在贴片 0/立牌 10/箭矢 12 之下、水面 2999 之上，与 §89 第六轮水面队列互不冲突）。

## 93. Tuanjie 1.9.3 贴图 maxTextureSize 三通道写不生效：实际尺寸由**活动平台块**（Standalone overridden=1）拍板——TJGenerators 生成贴图瘦身必写平台块（2026-09-27 OrbitBeamArc 落盘实证）

**症状**：TJGenerators 生成的 2K 贴图瘦身到 512——`ti.maxTextureSize=512`、`TextureImporterSettings.maxTextureSize=512`（经 `ReadTextureSettings/SetTextureSettings` 通道）、`GetDefaultPlatformTextureSettings()` 写 DefaultTexturePlatform 块（overridden=1）三条路全写了，`SaveAndReimport` 后 `tex.width` 仍 2048。
**根因**：生成器写入的 meta 里 **Standalone 平台块 overridden=1 且 maxTextureSize=2048**——导入管线取「活动 build target（Standalone）的平台块」，overridden=1 时平台块压过一切顶层/Default 块设置（meta 顶层 `maxTextureSizeSet: 0` 也印证顶层 maxTextureSize 只是摆设）。DefaultTexturePlatform 块只在活动平台**未** override 时兜底。
**修法/纪律**：改生成贴图尺寸一律 `ti.GetPlatformTextureSettings("Standalone").maxTextureSize=N; ti.SetPlatformTextureSettings(...)`（或先查 `EditorUserBuildSettings.activeBuildTarget` 对应平台名），写完 SaveAndReimport 回读 `tex.width` 断言；顶层属性/Settings 结构/Default 块三通道全不生效属 Tuanjie 1.9.3 分叉行为（与 §91 TextureImporter 帧动画分叉同族）。**2026-09-28 补**：`TextureImporter.spriteAlignment` 在 Tuanjie 1.9.3 亦不存在（CS1061；标准 2022 为 int 属性）——`spriteImportMode=Single` 默认即居中无须设置；TextureImporter API 面分叉族又一实证，桥脚本遇「标准 2022 应有」的导入器属性先按分叉怀疑勿硬写。
**连带**：①平台块写入后 `sprite.pixelsPerUnit` 读回漂移（meta `spritePixelsToUnits=100` 正确、Sprite 对象缓存 25）——PPU 仅 SpriteRenderer/SetNativeSize 消费，UGUI Image（显式 sizeDelta）与直用纹理的 quad 材质均不受影响，勿为它反复重导；②生成贴图落 Resources 记得 `AssetDatabase.MoveAsset`（保 GUID）+ 烘 Sprite/Clamp/关 mipmap——History 目录为未跟踪草稿区，废稿 `DeleteAsset` 清掉防误提交；③AI 生成光弧类「同心几何」素材必须**像素实测**环半径占比/弧跨/对称度再烘进代码常量（本轮两弧 41°×2/对径 178°/占比 0.661，识图不可信=既有拍板）。

## 94. AI 生成发光贴图自带边缘暗杂线：亮核心杂点检测漏检低 alpha 杂质——落库必做「盘外清零」防线（2026-09-27 OrbitBeamArc v2 彗尾返修实证）

**症状**：AI 生成黑底发光贴图（亮度提取 alpha 落库）用户目检见底部一条多余横线；此前质检脚本却报 stray=0「无杂点」。
**根因**：①生成图最底边 y2042~2045 整条暗线（alpha≈10~30%、全宽）——质检只扫 alpha≥128 亮核心像素且径向界外判定，**暗线（低 alpha）全数漏检**；②生成器产物常带四边边缘杂线/噪点（本轮顶边另有 12px/行小噪点），与黑底噪声（提取 FLOOR≈18 已压）不同属结构脏物。
**修法/纪律**：①发光贴图落库前一律**盘外清零**：保留 r≤K×半画布（K=内容最远径占比×安全系数，本轮 0.83，环内容最远 0.78）、盘外 alpha=0——一条规则清掉四边所有边缘杂线；②杂点检测勿只盯亮核心：暗线/暗条才是生成器常见产物，最低限度补「行/列像素数剖面」扫描（单行像素数异常=横线指纹）；③净化后复测弧带几何（环占比/带宽/弧跨）应零漂移——盘外内容本就在测量分位之外，有漂移=清错内容。
**连带**：黑底生成→亮度提取 alpha→RGB 纯白化是发光贴图落库通用路线（segmentation 硬抠会砍光晕软边勿用）；AI 生成图另可能带「设计外的淡环」类生成器语义表达（本轮 alpha≈20% 满环淡圆环，保留属设计拍板非脏点）——报障先区分「结构脏物 vs 生成器语义内容」。

## 95. Unity 左手系正 yaw 与 2D 正 z 旋向相反：同贴图同取正角速，UGUI 版头前尾后、世界平铺 quad 版头尾倒置（2026-09-27 OrbitBeamsWorld 彗尾方向返修实证）

**症状**：同一段彗尾贴图（头亮尾渐隐、头在角度高端）——UGUI Image 版 +z 旋转目检头前尾后正确；平铺地面 quad（Euler(90,yaw,0)）+yaw 同号旋转后目检「旋转方向反了」（尾在前）。
**根因**：**Unity 左手系绕 +Y 的正角旋转在角量意义上是 atan2(Z,X) 递减（俯视顺时针）**，与 2D/UGUI 绕 +Z 正角旋转（数学逆时针、角度递增）方向相反；贴图 UV 映射不镜像（quad 本地 +X→世界 X、+Y→世界 Z，atan2(Z,X)=贴图数学角），「头在角度高端」在两种驱动下必然一头一尾。
**修法/纪律**：①世界平铺 quad 旋转贴图类效果（光弧/箭头/指针）角速度默认取**负值**对齐 2D 语义（OrbitBeamsWorld.环绕角速度：方向修正取负；大小=按钮版同速拍板，迭代 −150→**−240**），或驱动处 Euler(90,-angle,0)；②同贴图双消费方（UI+世界）方向语义冲突时改单值符号、勿镜像贴图（共享贴图镜像会弄坏另一消费方）；③quad 经 Rx(90) 后法线 -Z→+Y 朝上可见（Unity Quad 法线=-Z，勿按 +Z 推）。
**连带**：头尾方向可像素判定=弧段两端分半算平均 alpha，亮端=头（角度高端）——驱动方向定符号前先跑该检测，勿靠目测试错。

## 96. 同基类组件置换迁移三坑：单 Selectable 强制 / Tuanjie 无 CopyFromSerializedProperty / prefab 组件不在根 GO（2026-09-27 Toggle→SelectButton 七 prefab 迁移实证）

**症状**：编辑器脚本把全项目 Toggle 置换为自研 SelectButton（同基类 Selectable 派生）时连续三坑：①`AddComponent<SelectButton>` 静默失败（日志「Can't add 'SelectButton' to X because a 'Toggle' is already added! A GameObject can only contain one 'Selectable' component」），返回值 null 继续赋值→NRE，且 7 资产全部同错；②`SerializedProperty.CopyFromSerializedProperty` 编译报 CS1061（标准 2022.3 有、Tuanjie 1.9.3 分叉无此 API）；③迁移脚本 `root.GetComponent<T>()` 取屏组件落空——BackpackScreen 组件不在 prefab 根 GO 上（挂在子 GO「BackpackScreen」上，编辑期摆位坐标），字段重接全被跳过。
**根因**：①Unity 对 Selectable 派生类强制单 Selectable（连瞬时共存都不许——菜单层的限制就是引擎层硬约束）；②Tuanjie 序列化 API 面与标准版分叉（与 §91 TextureImporter、§93 maxTextureSize 同族的版本分叉行为）；③prefab 根 GO≠逻辑组件宿主是该屏的历史结构（多根/子 GO 摆位），迁移脚本按"根组件"惯性写就漏。
**修法/纪律**：①同基类组件置换一律走「**快照（公共属性直读）→DestroyImmediate 旧件→新建/沿用继承件→回填**」四步，绝不依赖新旧共存；Selectable 基类配置用公共属性直拷（targetGraphic/colors/spriteState/animationTriggers/transition/navigation/interactable，两派生类同基类布局一致），自有私有字段用 SerializedObject.FindProperty 按字段名写；②跨对象拷序列化配置优先公共属性/手写字段映射，勿押 CopyFromSerializedProperty；③迁移/重接脚本枚举组件一律 `GetComponentsInChildren<T>(true)` 而非 `root.GetComponent`；嵌套实例先转资产本体再转父 prefab（父内 dangling 覆盖块回落继承态），字段按同 GO/向上寻组结构重接并输出逐条报告。
**连带**：①嵌套实例的组件块在资产迁移后变 dangling/added 形态仍会被 GetComponentsInChildren 枚举到——正是置换回填的输入，销毁后父 prefab 记录正确回落；②零登记 SelectionGroup+对象池组合：**凡池化成员先归还后重建，重建前 ClearSelection**（按钮侧 Group 清了组侧 Current 仍持旧实例，同实例复用命中 Select 的 Current==item no-op——进背包初始选中返修实证，docs/18 决策十三返修条）；③诊断只读脚本对 inactive 资产对象 `GetComponentInParent<T>()` 无参版本因 active 链全 false 恒空——须手写 transform.parent 链逐级 GetComponent 或带 includeInactive:true 的数组版。

## 97. 缓存复用特效件的显/隐配对：收起走 SetActive(false) 后，复用路径必须显式 SetActive(true)——「首建即 active」掩盖漏激活（2026-09-27 底座弧光「第二次选中起隐形」报障实证）

**症状**：选中角色立牌底座的两束队伍色弧光「不见了」——**首次选中正常显示**，取消选中后再选任何单位永远隐形；编译零错、Console 零警（纯逻辑断链，目检才可见）。
**根因**：OrbitBeamsWorld 为战斗期缓存复用件（`_discOrbit` 只在 null 时 Create）；new GameObject 首建默认 active，HideSelectMarker 把它 `SetActive(false)` 收起，而 ShowSelectMarker 复用路径只调 `Setup(位置, 色)`——**Setup 内无激活**。首建即 active 的天然状态掩盖了「再显须重激活」的缺口：会话 Y 首次验证（只选中一次）通过后潜伏，多轮选中/取消后才暴露。
**修法/纪律**：①特效件显/隐必须在同一驱动点**成对**（范式=SetAimSelectRing(true/false) 两分支各写一次 SetActive）；②「懒建+缓存复用」件再显一律显式激活，勿依赖首建默认态；③显隐类复用件审查口诀=沿「创建/收起/复用」三条路径各核一遍激活写法。
**连带**：同库扫一遍同模式无同族（OrbitBeamsUi=SetAimSelectRing 成对 ✓、SkillIconView=onSelectedChanged 成对 ✓、拖动圆盘/详情面板/RelatedPanel 三件均显↔隐成对 ✓）。

## 98. 地形 mesh 顶面 UV 反向（image-top 落南缘）与批量改顶点的双翻垃圾态；草簇格内偏移基准点错认（2026-09-27 地形贴图返修实证）

**症状**：AI 生成的地块顶面贴图（草地/石砖）在游戏里「上方内容朝南」；返修翻转 UV 时又产出半翻垃圾态（部分顶点翻、部分不翻）；草簇装饰整体 +0.5 对角漂移、55 簇漂进水面。
**根因三连**：①TileGrass/TileStone 顶面 UV 与世界方位不对应——image 坐标系 top 行落在世界南缘；②mesh 顶点被**三角形索引重复引用**，逐顶点循环翻转时同一顶点被处理两次（正翻+反翻=不翻），且去重不彻底时双翻与漏翻并存；③草簇 root 公式把「格内随机偏移 ox」错当「格心偏移」使用（+0.5 对角位移）。
**修法**：①顶面 UV **按位置重建**而非翻转：`u=x+0.5（东）、v=z+0.5（北）`——image-top 恒=北，未来换贴图免预处理；侧/底 submesh 未动。②mesh 批量改顶点属性**必先按位置索引去重或直接用位置重建法**（位置→属性的纯函数重写天然幂等自愈，无「翻过再翻」态）。③格内偏移公式统一 `root = x + ox − halfWidth` 基准（ox 为格内偏移、半宽居中），改后归属断言 off=0 全绿。
**连带（绕向）**：草簇立牌式 billboard 的正面判定=Unity 左手裁剪空间下 **cross(b−a, c−a) 朝观察者=顶点顺时针=front**（与 OpenGL 右手惯例相反）；写绕向断言必须**读存储的三角形序**算 cross，勿按固定边序假定。
**How to apply**：顶面类贴图方位一律以 u=x+0.5 / v=z+0.5 为准；任何 mesh 顶点批改走「位置重建」优先于「逐顶点翻转/平移」；格内装饰偏移先核基准点是格心还是格角（±0.5 漂移指纹即此坑）。

## 99. manifest 包版本≠编辑器 builtin 版本：在线重解析撞网络瞬断即剔包清缓存——钉回 builtin 同版后离线免疫（2026-09-28「编辑器报错」ugui 缓存丢失实证）

**症状**：编辑器打开即全项目几百条编译错误——CS0246（`EventSystem`/`PointerEventData`/`Text`/`UnityEngine.UI` 找不到）遍布 visualscripting/render-pipelines.core/Mirror/codely.bridge/Assets，伴 CS2001「PackageCache\com.unity.ugui@1.0.0 源文件找不到」。
**根因**：manifest 把 `com.unity.ugui` 写成 **2.0.0**，而编辑器 builtin 实为 **1.0.0**（`Editor\Data\Resources\PackageManager\BuiltInPackages\com.unity.ugui\package.json`）——71 包中唯一 manifest 版本≠builtin 版本者，也唯一需要走网络验证；当日在线重解析（155s）撞 packages.tuanjie.cn **ECONNRESET** 瞬断 →「Project has invalid dependencies」→ ugui 被从注册表剔除（72→71）+ PackageCache\com.unity.ugui@1.0.0 目录被清 → UGUI 程序集编译不出 → 全下游级联。昨日离线解析（6.82s）不触发此链。
**修法**：manifest+packages-lock 把 ugui 钉回 **1.0.0**（=builtin 同版、所有依赖方要求版本、同编辑器 umc 项目正常写法、昨日实际工作状态）→ 重启编辑器 → 解析 4.62s 纯离线 72 包全注册、ugui builtin 本地物化（695 文件）零网络依赖；UnityEngine.UI.dll/Assembly-CSharp.dll 编译成、后段零 error CS。
**How to apply**：①包缓存类报错先查两件事：`Library\PackageCache\` 该包目录是否还在、manifest 版本是否=编辑器 builtin 版本（builtin 查 `BuiltInPackages\包名\package.json`）——版本不匹配=每次解析挂网络=网络抖动即剔包清缓存；②钉版与 builtin 一致后该包纯离线解析，免疫网络瞬断；③**重启后首轮编译几百条 CS 过渡噪声（包物化完成前的首 pass）属预期**，判据=后段 CompileScripts 干净+ScriptAssemblies 产物时间戳新（本例 310 条错误全在日志 757~3809 行，5362 行 CompileScripts 干净收尾）；④GUIStateObj 刷屏=启动 import 期噪声自停；licensing ProductNameResponse 反序列化错/Curl 35 证书错=Clash 代理 MITM 干扰编辑器 HTTPS，无害。

## 100. 嵌套 prefab 链接断言：嵌套实例根的 GetCorrespondingObjectFromSource 返回「外层资产内嵌副本」而非源资产——须两级源链解析；资产上的嵌套子不是场景实例（2026-09-29 PreviewEntry 烘焙实证）

**症状**：编辑器脚本断言「PreviewEntry 内 Slot=QueueSlot 嵌套 prefab 实例」连续两轮失败——`GetNearestPrefabInstanceRoot(嵌套子)` 正常返回嵌套实例根，但 `GetCorrespondingObjectFromSource(嵌套实例根)` 返回 name=Slot、path=**PreviewEntry.prefab**（外层资产）而非 QueueSlot.prefab，`AssetDatabase.GetAssetPath(场景实例)` 更是恒空串，两法都判失败——实际嵌套链接完好。
**根因**：Unity 嵌套 prefab 语义=外层资产内部保存一份内嵌副本，嵌套实例的 corresponding source 指向**内嵌副本**（属外层资产），不是 QueueSlot 顶层资产；场景实例非资产，GetAssetPath 恒空。要拿到 QueueSlot.prefab 须对内嵌副本**再解一层**：`GetCorrespondingObjectFromSource(GetCorrespondingObjectFromSource(实例根))` → QueueSlot@QueueSlot.prefab（本例两级链实测命中）。另：在 prefab 资产本体上直接调 GetNearestPrefabInstanceRoot 也不可靠（资产上的嵌套子不是实例），断言须先 `InstantiatePrefab` 到场景再验。
**How to apply**：①断言嵌套 prefab 链接=场景实例上取 nearest root → **两级** GetCorrespondingObjectFromSource → 比对源资产 path；②勿用 `AssetDatabase.GetAssetPath(场景实例)` 判资产归属（恒空）；③烘焙脚本里嵌套子改名要在 SaveAsPrefabAsset **前**（改名后保存才携带）；④嵌套链接的真实红利=改源资产（如 QueueSlot.prefab 删 Speed 节点）自动传导全部嵌套方（PreviewEntry 实证），后续改嵌套件内结构优先改源资产。

## 101. Unity 序列化自动实例化：`[Serializable]` 类字段「null=未配置」判据会被资产重序列化击穿——编辑器脚本加字段后首次 SaveAssets 给全员补默认实例（2026-09-29 D 批次行为档案实证）

**症状**：D-4 伙伴行为档案（UnitConfig.UnitData 新增 `[Serializable] class CompanionProfile 行为档案` 字段，设计「null=中性档案兜底」）——首个配置脚本跑「档案 null 才写值」守卫时全员报 `EXISTS (skip)`、profiles written=0，但回读显示**全部 35 个单位**（含本不该配档案的 Paimon/Traveler/魔神）档案都已非 null 且值=中性默认——脚本根本没写过它们。
**根因**：Unity 对 `[Serializable]` **普通类字段**（非 `[SerializeReference]`）在资产反序列化/重序列化时**自动 new 默认实例**——往 UnitConfig.cs 加字段 → unity_editor.refresh 触发 UnitConfig.asset 重导入 → 资产序列化器给每个 UnitData 补 `行为档案: {默认值}` 实例 → 期间任何一次 `AssetDatabase.SaveAssets()`（哪怕来自无关的本地化脚本）就把默认实例**落盘**。此后 null 判据恒 false：「null=未配置」语义被序列化器偷偷改成「默认实例=未配置」。
**How to apply**：①给 `UnitData` 这类 `[Serializable]` 嵌套类新增字段时，**勿以 null 做「未配置」语义判据**——「中性默认」要么与字段类型默认值一致（全 1 权重/枚举首值=实现语义上就是中性，null 判断仅作防御性兜底），要么用哨兵值字段（如 `bool 档案启用=false`）；②首次配置脚本=**无条件覆写**目标条目值（幂等），勿用「非 null 即 skip」守卫；③编辑器脚本改了含新增序列化字段的 .cs 后，任何一次 SaveAssets 都会把自动实例化产物写进资产——**预期如此，勿回滚资产当 bug**；④抽查非目标单位确认默认值语义（本例 Traveler 距离1/激进度1/输出型=中性 ✓ 即健康态，非污染）。

## 102. 桥编辑器脚本四坑：旧程序集引用新字段=CS1061、本地化写入 API 实名、YAML 枚举=数字反查、dataCache 回读伪象（2026-09-29 协议核心批实证）

**症状**：①给 .cs 新增 `UnitData.受击圆柱直径` 字段后立即跑 exec_editor_script 引用该字段→CS1061「does not contain a definition」，而源码明明已写、编译器没说谎；②本地化写入脚本按旧记「SharedTableData+StringTable 直连 AddEntry」硬编码→SharedTableData 无 AddEntry，再吃一发 CS1061；③改完 UnitConfig.asset 用文本搜「ProtocolCore」验证落盘→零命中，误判「没写进去」；④脚本内 `unitDataList.Add` 新条目后 `GetUnitData` 回读→False，误判写入失败。
**根因**：①桥的 exec_editor_script 编译在**当前已编译程序集**上——.cs 改动未经 unity_editor.refresh 编译进 Assembly-CSharp 前，桥脚本引用不到新成员（源文件≠运行域）；②SharedTableData 建 key 的 API=`GetId(key, addNewKey:true)`/`AddKey`，AddEntry 只存在于 StringTable（`AddEntry(long keyId, string value)`）；③Unity YAML 把枚举序列化为**数字**（`unitName: 11001`），中文序列化字段名=\uXXXX 转义（.asset 同 prefab）——按字符串名反查恒假阴性；④UnitConfig.GetUnitData 走 BuildCache 的 dataCache——脚本内新增条目后缓存不刷新，回读断言查的是旧缓存。
**How to apply**：①桥脚本要消费「本会话刚加的字段」→ **先 unity_editor.refresh 再跑脚本**（refresh 顺带完成编译验证，一举两得）；②本地化写入实名 API：`long id = shared.GetId(key, true)`（不存在即建）→ `table.GetEntry(id)` 判重 → `table.AddEntry(id, value)` 或 `entry.Value=`；**UnitName/UnitTitle/UnitDescription 的 SharedData 已按枚举预播种全部 key（id=枚举值）且多为空值——写入=覆写而非新建**，勿被「已存在」报告吓退；③YAML 落盘核验按**序列化形态**查：枚举查数字（`unitName: 11001`）、中文字段查 \uXXXX 转义形态，勿查 C# 侧写法；④脚本内新增条目后的回读断言先 `config.BuildCache()`（或直接查 unitDataList）——「条目=False」先怀疑缓存伪象再怀疑写入失败。

## 103. UGUI 拖拽松手补发点击：拖动中挪动被按压控件（键挪盘心）→抬起补发 onClick，「松手=留待定」被「同键再点」误开详情面板（2026-09-30 拖动瞄准报障实证）

**症状**：拖动式瞄准在很近处松手（金格=第 1 格显示正常，已越过盘心死区）→不落格，反而打开该技能的详情面板；远拖（指针出键矩形）松手一切正常。
**根因**（StandaloneInputModule.cs 1.0.0 源码级）：①**拖动不取消点击资格**——`eligibleForClick` 仅在 `pointerPress != pointerDrag`（拖拽处理器在父级 GO）时被 ProcessDrag 清零；SkillDragForwarder 与 SelectButton 同挂 def.content 同一 GO → `pointerDrag == pointerPress` → 整个拖动过程点击资格恒在；②**抬起判定=按压/抬起命中同一 IPointerClickHandler**（`pointerClick == GetEventHandler<IPointerClickHandler>(currentOverGo) && eligibleForClick`）——B4「拖动键挪盘心」把控件临时挪到盘心，近距松手时抬手指针仍压在键矩形内（键半宽 110 > 盘心死区 56，第 1 格盘距带整条被键盖住）→抬起命中同一键→onClick 补发；③**点击先于 endDrag 执行**（ReleaseMouse/ProcessMousePress 抬起分支：先 click 后 endDrag）→尾巴点击在 `_dragAiming` 清零**之前**到达 OnSkillButtonClicked，命中「Aiming 同键=瞄准↔详情」循环分支误开面板（随后 endDrag 的落格链照跑，观感=落格没成、面板弹开）。
**How to apply**：①「拖动松手不应触发点击」类需求=**吞尾巴点击**：点击入口先 `if (_dragAiming || Time.frameCount == _dragAimEndFrame) return;`——会话旗（click 先到时仍在位）+同帧戳（endDrag 先到的引擎序差异兜底）双保险；两判据都不会误吞真点击（拖动会话中指针全程被按住不可能有新按压，真按压不可能与松手同帧）；②勿依赖「拖出阈值自动取消点击」——UGUI 拖拽从不清 eligibleForClick（仅 press≠drag 父子分裂才清）；③**拖动中把控件挪到指针下方（摇杆底座类 UI）=自造「抬起飞点击」——凡挪被按压件必配吞点击防线**；④松手判定与补发点击是两条独立链，排障勿假设「松手链正确=无点击」（本例 ReleaseOverCancelButton/死区链本就正确，症结全在补发点击链）。

## 104. 磁盘直改资产后编辑器内存实例陈旧：不 refresh 就回读断言=读旧数据误判「修法无效」（2026-10-01 棋盘缩图批实证）

**症状**：write_file 直改 BattleMap_FirstMap.asset 字符行（修一行湖形错位）后，立即 exec_editor_script 加载资产跑逐格断言——仍报同样 4 格不对称，修法看似无效；rg 核对磁盘文件内容却已是修好的。隔一轮 unity_editor.refresh 后同脚本复跑，断言全绿。
**根因**：AssetDatabase 不感知外部工具对磁盘文件的改写——已加载进内存的资产实例保持旧值；未经 refresh/导入就直接 `AssetDatabase.LoadAssetAtPath` 拿到的是**陈旧实例**（首次写入后有 refresh、二修没有，恰好首断言读旧值暴露）。
**How to apply**：①磁盘直改 .asset/.prefab/.unity 后，回读断言前必先 unity_editor.refresh（或桥脚本内先 `AssetDatabase.ImportAsset(path)` 再 Load）；②「改了没生效」类回读异常，先核改后是否 refresh 过，再怀疑修法本身；③断言输出与磁盘文本（rg/Get-Content）不符=陈旧实例指纹，直接定位本坑。

## 105. Percent 基准对 0 基值属性恒 0：「提升 X」语义歧义——**已按属性族统一 Percent 双语义**（百分比面板属性=+X 个百分点/点数属性=相对提升；2026-10-01 凯亚 1命吸血报障实证+同日拍板「应当全部统一」）

**症状**：1命凯亚攻击敌人后无吸血回血（用户暂停态现场取证授权）。取证实锤：命座修改器表两条全挂上（`LifeSteal type=BasePercent value=50`），但终值 `LifeSteal=0`、`HealEfficiency=150`——同配置一生效一无效。
**根因**：**Percent 基准=BasePercent 修改器（基值×(1+value/100)），对基值 0 的属性数学上恒 0**（0×1.5=0）。「吸血提升50」的本意是 0→50 个百分点（绝对加值），配 Percent 相对提升后无效；治疗效率基值 100 所以 100→150 侥幸生效。本质=「提升X%」在百分比数值属性上天然双解（+X 百分点 vs ×(1+X%)），非代码 bug。
**终版修法（2026-10-01 同日用户拍板「为什么不用 Percent？应当全部统一」——推翻首版「0 基值配 Fixed」局部方案）**：**Percent 双语义按属性族统一分流**（ConstellationApplier.PercentPanelStats 收口）——百分比面板属性（治疗效率/吸血等基值 0~100 效率刻度）的 Percent=**+X 个百分点**（BaseFlat，GI 命座口径：治疗加成/吸血「提升X%」=绝对百分点加值）；点数属性（移速/攻速）的 Percent=相对提升（BasePercent ×(1+X%)）。资产 C1LifeSteal 配 Percent 与 C1HealEfficiency 口径统一；未来暴击/暴伤/充能效率类百分比面板属性落地时入 PercentPanelStats 表。
**How to apply**：①命座 StatBoost 配参数：一切「提升」类一律配 Percent（统一口径），属性族分流由 ConstellationApplier 自动裁决；②新增百分比面板属性（0~100 效率刻度类）→ 加进 PercentPanelStats，否则 0 基值踩恒 0；③「修改器已挂但终值不变」的取证指纹=先查 0 基值×PercentPanelStats 表；④旧结论「0 基值属性禁配 Percent」作废——统一后 Percent 全场景可配。

## 106. 片前快照附着只读=同片多命中重复消耗同一附着：一层水吃两发火箭双蒸发（2026-10-01 实战报障实证）

**症状**：敌人只有一层水附着，安柏战技一箭双丘丘的两发箭矢**都**触发蒸发反应（伤害数字双「蒸发 N」+反应色）。
**根因**：**反应预判只读片前快照的 dyedElement，而附着消耗/覆盖在效应统一应用才落状态**——同片（ResolveSlice）内两发箭的命中编译全部对着同一份快照，第二发仍见水；「消耗被反应附着」对编译序不可见。决策八推翻 B4 简化①后逐发独立反应成立，但序贯消耗从未接上（HP/Buff 读快照=同片并发基石是对的，附着是**消耗性资源**不该只读快照——1 层水被两个消费者各消耗一次，docs/06 §6.3 1比1语义被打破）。
**修法（片内附着编译视图）**：BattleSimState 增编译期工作副本（BeginCompileDyeView/EndCompileDyeView 由 TurnResolver 片段+即时段紧贴 TakeSnapshot/ProjectileResolver.Resolve 包裹；GetCompileDye 视图优先回落快照=未开启旧行为）——Damage 原子反应预判改读视图，反应发生即 SetCompileDye(Physical)（消耗）；AttachElement 原子 SetCompileDye(来袭元素)（覆盖）。真实状态仍由 AttachElementEffect 统一应用写入，视图只服务反应预判、不落持久状态。效果：第一发蒸发消耗水→第二发见火=同元素不反应只附着（终态与统一应用一致）；跨行动链（同片安柏火+凯亚冰接力）也随枚举序正确接力（后手见火=融化）。
**How to apply**：①新增「读片前快照」类状态前先分类：**消耗性资源**（附着/可数次数类）编译期须随消耗推进视图，**并发基石类**（HP/Buff 存在性）维持只读快照；②新技能多段命中（箭雨 4 段/时轮逐发）自动获得序贯消耗，勿再各处特判；③视图生命周期铁律=只在编译窗口开启，效应应用/命令发射期必须已关闭（EndCompileDyeView 在 ProjectileResolver.Resolve 后）——否则视图会当第二真源漂移；④三层附着（多层消耗强化反应级别）落地时视图须升级为「元素+层数」而非单值。

## 107. 派生效应不继承母效应命中时刻：吸血 +N 绿字片头瞬弹、早于箭矢落地（2026-10-01 WYSIWYG 审计发现）

**症状**：吸血（2026-10-01 实装）的表现时序——箭矢还在飞，攻击者 +N 绿字已在片播放起点弹出，"先见回血、后见掉血"，违反「造成伤害后立刻加血」的所见即所得。
**根因**：**DamageEffect 不携带命中时刻**（只有 LaunchMs=发射时刻；客户端伤害弹出时刻自推导=launch+飞行时长），而 HealEffect 有 HitSeconds 通道（0=立即）——吸血 HealEffect 构造时未填 → launchMs=0 → 客户端按命令 stagger 片头瞬弹。伤害与治疗两套时刻通道不对称，派生效应（吸血）无从继承母效应（伤害）的命中时刻。
**修法**：①DamageEffect 增 `HitSeconds` 字段（投射物=接触 hitT；瞬发/整线迸发=段时刻与 LaunchMs 同值；tick=0 节拍随 LaunchMs 错峰；命令层不携带=仅供同片效应派生）；②CompileAtom 构造带入 hitSeconds；③MergeDamageEffects 合并副本保留（同命中点/反应取首条口径）；④吸血 HealEffect `HitSeconds = damage.HitSeconds>0 ? damage.HitSeconds : damage.LaunchMs/1000f`——投射物与箭落地同拍弹、tick 与错峰节拍同拍、瞬发双 0=立即原口径。逻辑层不变：Host 仍伤害应用同趟立即回血（ApplyEffects 内联）。
**How to apply**：①新增「由既有效应派生」的效果（吸血/未来反伤/受击触发类）时，**应用时刻必须从母效应继承**——投射物场景母效应只有 LaunchMs 不够用（客户端弹出时刻=自推导的落地时刻），需要 HitSeconds 通道；②两套时刻通道语义=Damage 命令带 LaunchMs（客户端自推导弹出时刻）、Heal/StatChange 命令带「应用时刻」launchMs（到点应用）——派生效应对齐的是**后者**；③tick 类错峰用 LaunchMs 不用 HitSeconds 的存量约定保持——兜底分支已覆盖，勿改 IcicleBuff/SongOfLifeBuff 构造。

**追记（同日实战复测报障「伤害数字 40 先出，+30 慢了一拍才出」——凯亚战技=霜袭是 LineBurst 整线迸发非投射物）**：HitSeconds 修复只覆盖**显式时刻**路径；launchMs=0 的直击（霜袭等 startTime=0 技能与无时轮兜底）按**命令 stagger 旧节拍**弹（每命令 +0.12s 槽）——治疗命令在发射序里晚于伤害 3~4 槽，+N 吃自己的槽=慢 ~0.4s；该时刻只存在于客户端、Host 无从随命令携带。修法=**客户端段内绑定**：`_segmentLastDirectDamageDelay`（actor→delay）段首清空，直击 launchMs=0 时记录本方弹出延迟；Heal 分支 launchMs=0 且 actor==target（吸血自疗签名）→ 绑定本方最后一击节拍**同帧弹**；多目标多伤绑最后一击（0.12s 槽内观感同步）。投射物自疗（hitT>0）仍走 Host 显式 launchMs 路径；零前摇+贴脸投射物 corner（hitT=0）走 stagger 兜底——当前角色池无此组合，撞上再议。**How to apply 补**：新增依赖「客户端 stagger 槽时刻」的表现时，同段绑定表模式可复用（记录方+绑定方两处，段首清空铁律）；判别「该时刻 Host 能否表达」=问"它是 Host 计算的显式毫秒还是客户端命令序节拍"，后者才需要绑定。

## 108. GraphicsSettings 手改 YAML 登记 shader 两坑：Always Included 计数器不同步=清单截断、meta guid 密文≠资产 guid（2026-10-02 冻结霜化批实证）

**症状**：FrozenSprite.shader 手改 `ProjectSettings/GraphicsSettings.asset` 追加 Always Included Shaders 条目后不生效/清单被截断。
**根因**：①该资产有 `m_LengthOfAlwaysIncludedShadersInInspector` 计数器字段，追加条目必须同步 +1，漏改=Inspector 按旧计数截断清单，新条目静默不显示；②shader 的 `.meta` 里 guid 行是**密文**（非真实资产 guid），`GraphicsSettings.asset` 里必须写**明文 guid**——从 meta 文本里抄=错 guid。
**修法/How to apply**：手改 GraphicsSettings.asset 时计数器与条目数同步核对；shader 明文 guid 一律 `AssetDatabase.AssetPathToGUID` 经编辑器脚本取（顺带可核 meta 密文陷阱勿文本反查，§9 同理）。

## 109. shader 迭代两坑：改 .cginc 后直接 compile 报 SourceAssetDB 时间戳告警、改默认值不追改已存材质（2026-10-02 冻结霜化多轮迭代实证）

**症状**：①改 FrozenFrost.cginc 后 `unity_shader.compile` 报 SourceAssetDB modification time 告警/结果不更新；②shader Properties 改了默认值，场景里仍显示旧效果（FrozenSpriteTest.mat 实测）。
**根因**：①增量库时间戳未刷新——编辑器还没 import 新版 cginc，compile 用的是旧缓存；②**材质资产序列化值覆盖 shader 新默认**——已存 .mat 里每个属性都有序列化副本，改 shader 默认值不影响存量材质；且**新属性在 shader 未导入前 SetFloat 静默失败无日志**。
**How to apply**：①改 .cginc/.shader 后先 `refresh`（或编辑器脚本 ForceSynchronousImport）再 compile，告警即净（两轮实证）；②改默认值后同步刷新所有已存材质（SetColor/SetFloat+SetDirty+SaveAssets，**写完回读断言**——静默失败防线）；新属性必须先 import 再写材质。

## 110. AI 移动骨架「驻位早退」隐含假设未验证：对角错位目标=伙伴永久挂机（2026-10-02 报障「伙伴安柏击杀敌方安柏后不攻城」）

**症状**：伙伴击杀最后一个敌方单位后与协议核心成**对角相邻**（切比雪夫 1）——攻击候选零（十字攻击线打不到对角格）+ 移动候选零（`steps=distance−偏好交战距离=1−1=0` 触发驻位早退）→ 每回合缺席站桩、永久挂机不攻城。
**根因**：`CompanionBrain.ScoreMoveCandidate` 的 `if (steps <= 0) return`（驻位即最优位）建立在「近了就能打」的隐含假设上，**未验证本单位是否真有攻击线/行动候选**——假设在对角错位、costs 门槛、射程豁口等场景全部失效；眷属脑无此坑（BFS 目标=敌格邻格，对角自然一步对齐——v4 换目标巡逻语义兜底）。
**修法**：攻击档回报 per-unit 候选存在性（ScoreAttackCandidates→bool，Offer 调用即算——**勿用 tracker.Best 判定：配额脑共享 tracker 跨单位取全场最优，Best 非空≠本单位有行动**）；steps≤0 且有候选=驻位（原语义不变），无候选=降级**对齐走位**（TryOfferAlignmentStep：BFS 首步→十字枚举序逐向试 1 格，落点地形可行+无占据+`WouldHaveFiringLineFrom` 开火线三查全过才动——纯挪动无增益不白耗体力）。
**二轮返修（同日「连续 3 回合挂机」报障，暂停态活体取证回合 19 实锤）**：首版修复对齐失败后直接 `return` 保持缺席——漏了**「首锚驻位无效应换下一锚」**。现场指纹：安柏 (9,7) 零攻击候选，首锚=核心 (12,12) 恰在偏好交战距离 5 边界 `steps=5−5=0`，四向 1 格对齐探针全换不来开火线（核心斜向远、其余敌在左上远处）→ return=永久挂机；而第二锚 Venti 距离 6 `steps=1` 本可 BFS 逼近。终版=对齐失败 `continue` 换下一锚（成功仍立即收）。
**How to apply**：改共享评分骨架时，「驻位/不动」类早退必须绑定「本单位有可用行动」的显式验证，隐含假设（近=能打/满=能放）逐个审；**降级/兜底路径失败后先问「换目标/换锚是否还有解」再 return**——首候选的无解≠全场无解；配额脑与伙伴脑共用骨架，tracker 共享性差异（全场最优 vs 单位最优）是骨架内判定最容易漂移的点。

## 111. 霜化 rim/冰雾对零 alpha 背景整幅抬升：视频路径绿幕被冻成实心霜块（2026-10-03 报障「循环动画把绿幕也算进去冰冻」）

**症状**：静态立牌（sprite 路径）冻结表现正确；循环动画立牌（ChromaKeyVideo 视频路径）冻结时整幅视频四边形（绿幕区）一起结霜，抠色背景不再透明。
**根因**：`FrostApply` 共享数学把 `FrostRim(baseAlpha)` 读作边缘带，但 `FrostRim(0)=1`——baseAlpha=0 的纯背景（绿幕/透明 padding）被误判成「边缘」，`col.a=max(col.a, rim*0.95*mask)` 抬到 0.95 不透明、冰雾 `max(col.a, mist*…)` 再叠——背景整幅变实心霜块。sprite 路径 Tight mesh 裁掉透明区从未暴露；视频路径是覆盖整帧的裸四边形，绿幕片元全中招。
**修法**：`FrostApply` 增「形状域门」`shapePresent=step(0.003, baseAlpha)`——rim 与冰雾两条 max alpha 抬升只在形状内生效；形状外仅保留 fringe 项自带的 ±4 texel 轮廓外冰缘（有意设计的冰壳外延，域天然有限）。霜色重映射/白霜斑/晶点只改 rgb，对 alpha=0 像素经 SrcAlpha 混合天然不可见，无需门。
**How to apply**：后续往 `FrostApply` 加新视觉层时，凡动 alpha 通道的项一律过形状域门（或自带有限域如 fringe）——「边缘带」类数学（菲涅尔/边缘光）对 alpha=0 的返回值恒在最大档，不能裸用于背景在场的路径；跨路径共享 shader 数学时，两条路径「背景片元是否存在」的差异（Tight mesh 裁剪 vs 整幅四边形）是默认测试盲区，霜化类验收须两条路径各过一遍。

## 112. 冻结蔓延遮罩梯度方向写反：`g` 随高度递增+「g 大先冻」=恒从头往脚扫，与「从脚往头」设计相反（2026-10-03 报障「霜化并不总是从脚蔓延到头，有时反向，疑似和朝向有关」）

**症状**：实战冻结时白霜从头顶先起、自上而下蔓延——与设计（docs/18 决策二十六「冻结遮罩从脚往头噪声扰动蔓延」）相反；蔓延仅 0.45s 且噪声扰动，观感时序不稳，用户归因到朝向（实际朝向=纯 X 镜像 `localScale.x=-1`，对世界系 Y 梯度零影响，误报）。
**根因**：`FrostMask` 的 `g=saturate((worldY−FootY+0.15r)/1.3r)` 随高度**递增**（头 g≈0.885、脚 g≈0.115），冻结条件 `g+amount≥1` 让 **g 最大者先过阈值=头先冻**——梯度定义与冻结条件组合后方向恒反。四轮截图自检全是 amount=1 定格态、FrozenTest 静态材质也是定格，方向类 bug 在定格验证下零暴露，动态蔓延首次实战目检才现形；且 cginc 内冰雾注释「脚部先冻→冰雾先起，与蔓延同向」与实现自相矛盾——注释与代码冲突时信注释查代码。
**修法**：`g` 倒序=按「离头顶距离」归一（`g=1−saturate(...)`，头顶 g=0.115、脚 g=0.885，0 缓冲带随倒序移到头顶上方——amount=1 时头顶也满）；冻结条件不变，脚部先过阈值=从脚往头。解冻随之自上而下退冰（头先解冻、脚下残冰最后化）。
**How to apply**：①「按 X 梯度显现」类遮罩，写完先代入两端点值手推「amount 微增时谁先过阈值」再定格验证；②定格态/静态截图**验证不了过程方向**——含时序语义（蔓延/生长/退避）的效果，验收清单必须含一次动态观察项；③注释与实现冲突=bug 信号，勿当注释写错糊弄过去。

## 113. 桥脚本内 PackAtlases 后对象句柄失效：同提交回读必炸 destroyed（2026-10-03 丘丘人图标批实证）

**症状**：exec_editor_script 单提交完成「改资产 → SaveAssets → SpriteAtlasUtility.PackAtlases(全部图集, activeBuildTarget) → 回读验证」，在回读段炸 `The object of type 'SkillConfig' has been destroyed but you are still trying to access it`——改动实际已 SaveAssets 落盘，崩的只是验证段，易误判为改动失败。
**根因**：PackAtlases 触发资产库整理，**此前 LoadAssetAtPath/CreateInstance 拿到的内存对象引用被销毁**（SkillConfig/Sprite 等均中招），脚本内继续持有旧句柄访问 .name 即崩；同款风险存在于任何「重操作（Pack/Import/Refresh）后触碰先前句柄」的脚本。
**修法**：①改动提交与回读验证**拆成两个 exec_editor_script 提交**——第二提交全新 LoadAssetAtPath 从磁盘加载（本例实证：第二提交全链回读全绿）；②或 Pack 后全部重载再读。附：图集页 Texture2D（ASTC 压缩页 sactx-*）不可 GetPixels（ArgumentException not readable）——skill 记载的 sp.uv 逐像素读回在压缩页上不可行时，退化验证=sp.textureRect（图集页真实区域，tight 打包区域≠256 方形属正常）+两 sprite 区域互异即可。
**How to apply**：写「重操作+回读」型编辑器脚本时默认双提交结构；单提交必须 Pack 后重载；回读报 destroyed 先怀疑句柄失效，勿怀疑改动未落盘（SaveAssets 先于 Pack 已持久化）。

## 114. 多格移动拿「BFS 首步方向」直线飞的越点偏航：对角目标左右振荡永不收敛（2026-10-03 报障「丘丘人有时候会来回左右移动，持续很多个回合」）

**症状**：眷属（丘丘人，移速 20→2 格/回合）实战中与目标成对角关系后，每回合左右往返移动、持续多回合不收敛、也不进攻击档。
**根因**：v6 多格移动拿 `FindApproachFirstStep`（只返回最短路的**首步方向**）×步数直线飞——两个越点：①**越过路径拐点**：最短路 L 形（右1+上1）时直线飞 2 格被甩离路径；②**越过目标集攻击位**：BFS goal=敌格十字邻格（就是攻击位置），直线步进飞过不停留。落点与目标重新成对角→下回合 BFS 首步指向回程→左右乒乓；挥棒射程=前方 1 格直线、对角永打不中→攻击档永不触发，振荡无自然终点。旧 magnitude=1 时代每步=BFS 精确首步（沿最短路走 1 格），无此问题——**多格化把「沿路径走」近似成「首向直线飞」即引入振荡**。
**修法**：新原语 `BattleHeuristics.FindApproachStraightSteps`（多源 BFS 自攻击位集反向扩散求「到攻击位步数场 dist」；首向=十字序首个 dist 严格递减邻格；**直线前缀**=沿首向逐格、只踏 dist 严格递减的最短路格、踏上 dist=0 攻击位即停不越过）——每回合 dist 单调递减，数学上不可能振荡；顺带抽提 `BuildApproachField` 共用逼近场构建（与 FindApproachFirstStep 同口径防双份漂移）。
**How to apply**：①「方向×步数」类多格移动**不得**拿首步方向近似「沿路径走」——拐点与终点都会被越过；要么直线前缀逐格校验（本修法），要么按路径分段；②多格移动 AI 的验收清单必须含**对角目标/拐弯路径**场景（直线追逐场景测不出振荡）；③「每回合重算」不是收敛保证——只有「每回合距离/势能单调递减」才是。

## 115. AI 单位行为观察 harness：反射眷属真实决策+评分制纯函数旁听+全 Pass 放权对局（2026-10-03 E+F 批复测实证，28 回合自动打到核心分出胜负）

**场景**：AI 决策类改动（三脑增强/支援型重构）需要验证「眷属/伙伴行为是否正常」——纯编译验证只证不炸，行为正确性要么交用户目检（慢、难归因单回合决策），要么自动对局观察。
**技法**（exec_runtime_script 全链，Play 自动进入）：
1. **开局**=`BattleLaunchConfig.BuildFromRoster(null, [P1 真人(BattleDebugPlayerIds.P1/TeamType.A/Blue/Zone1), P2 AI(BattleDebugPlayerIds.P2/TeamType.B/Red/Zone2/IsAI=true)])` + `Launch(config)`（**2026-10-23 追记九实证——旧 `LaunchSinglePlayer(null)` 已随决策六十五退役勿再用**；BuildFromRoster 天然 FogMode=Skirmish=用户实战同模式；本地玩家身份自动回落 BattleDebugPlayerIds.P1；组合根经 `BattleScreen.Session` 公开属性拿——**BattleSession 是纯 C# 非 UnityEngine.Object，FindObjectOfType 不可用（CS0311）**；从 MainHall/Splash 场景冷启动即可，装配 ~10s 内出现）；
2. **放权观察**=真人位每回合 `SubmitAction(Pass)`——自主军团（眷属+伙伴）照常运转=最干净的观察模式；
3. **眷属真实决策**=反射 `TurnFlowController._familiarUnitActions`（private 字段，BeginSelectPhase 头已定——Selecting 期间可读，与旁听同输入可互证确定性）；
4. **伙伴决策旁听**=直接调 `CompanionBrain.DecideAll(sim, turn, [P1Pass])`——评分制是纯函数（同快照恒同输出），旁听安全；**旁听口径注记**：真实伙伴脑跑在收齐全部玩家选择后（含 P2 行动），旁听时 P2 未交（0.8s 延迟）=少 P2 输入的近似，体力预留维度可能有偏差，行为方向观察够用；
5. **回合推进等待**=轮询 `flow.Phase`（Selecting→交 Pass→Resolving 片循环+ack→下一回合 Selecting）——Play 下客户端自动 ack，单回合 ~10s；**等待条件必须含 `TurnNumber > turn`**（Phase 回 Selecting 且回合号推进才算本回合完）；
6. **僵局检测**=全场总 HP 连续 N 回合不变即终止（防双方自奶打不死的死局）。
**坑（本会话实证）**：
- ①`Unit.Skills[i]` 是 BaseSkill 非 SkillConfig——`.name` 不存在，技能名经 `Skills[i].RawData.skillID`；编辑器侧同理 SkillConfig 数据体在 `.data` 字段（SkillConfig.name ✓/skillType 在 data 上）——直接猜成员名必炸，Repl 反射查真实签名；
- ②**双方同名单位撞 key**：对称测试军双方各一 Amber/Kaeya——按 unitName 聚合（死亡登记/统计）会双方混淆，按 unitId 分、展示层才映射 name；死亡登记记得报后从存活集移除（否则每回合重复报）；
- ③exec_runtime_script 的 Task<string> 轮询等待用 Task.Delay（不占主线程）——别用 Thread.Sleep；
- ④超时预算：单回合 ~10s 结算+1.6s 选择，28 回合实测 200s；timeoutSeconds 按「回合数×12s」给。
- **⑤seed 对战局无效（2026-10-03 G 批实证）**：全员幸运 0 时 `RollChance` 判定 ≤0 恒否**从不消费 RNG**——战局 100% 由确定性评分+AI 决定，**换 seed 战局逐位一致≠代码没生效**（三局同构假象的根源）；要验证行为变化，改的是评分/决策代码本身，别怀疑 seed。
- **⑥反射探针法（行为归因的标准工具，G 批三轮归因全靠它）**：exec_runtime_script 直接反射调 private 评分方法（`typeof(CompanionBrain).GetMethod("ScoreSupportCell"/"ScoreMoveCandidate", NonPublic|Static)`+Activator 建 CandidateTracker）dump 逐格评分明细/档案实值/锚延续槽（_lastMoveAnchors static 字段）/地形图（HasTile×IsPassable 逐格渲染 15×15）——比快照对比纸上推演高效一个量级（环湖 BFS 走歪/伤员自身奶程锁两案均一发定位）。**探针调用陷阱**：调 ScoreMoveCandidate 要先跑 ScoreAttackCandidates 拿真实 hasActionCandidate（传 false 会改变驻位分支行为）。
**How to apply**：AI 决策类批次的**结构化行为验证**默认走本 harness（非视觉：决策序列+快照 diff 足够判断行为正确性——画面观感仍交用户）；全量逐回合日志落盘（`File.WriteAllText`+UTF8 无 BOM）防返回截断——注意 Unity 的 `Temp/` 目录**编辑器退出时清空**，长存拷出。本节 harness 完整可抄范本=2026-10-03 会话 exec_runtime_script（战斗 AI 观察两局：8 回合抽样局+28 回合完整局）。
- **⑦Play 中再 Launch=拿不到新局（2026-10-04 H 批实证）**：上一局 Play 未 stop 时再 `Launch`（新配置），场景 Single 重载不生效（120s 找不到新装配 session），而 `FindObjectOfType<BattleScreen>()` 秒回**旧局**（Phase=Finished）——旧 session 通过一切等待条件、for 循环 335ms 假返回。**harness/探针连跑前必须先 `unity_editor stop`**；判新局的可靠指纹=`Phase==Idle && TurnNumber==0`（装配中）而非"找到了 session"。
- **⑧伙伴 `ApproachStraightPrefix` 切比判据 vs 眷属 `FindApproachStraightSteps` BFS dist 判据（H 批伴随返修实锤）**：两者都是「BFS 首步直线前缀防歪」但判据不同——前者按**到目标切比雪夫距离**严格递减截断，**平行绕行段（沿湖岸平移、切比距离不减）恒 0 前缀=该锚直接废**；后者按**多源 BFS dist 场步数**递减（平行段 BFS 步数照减=可走，眷属 v6.1 绕湖实测通过）。**「绕行到目标旁」的场景一律用 FindApproachStraightSteps（goals=目标十字邻格集），切比判据只适合直线可直达的防歪截断**。H 批 T4 探针现场：朝先锋方向全湖、直线射线只剩平行格（评分同分不动）+BFS 首步 Left 方向正确但切比前缀 0 步=双重卡死；换 FindApproachStraightSteps 后 T4-T5 两回合绕行到伴随位。**2026-10-04 I 批回填补遗（教训=同族修复须全消费方扫描）**：H 批返修时只改了支援伴随路径，**锚循环（输出型主路径）的同一消费点漏改**——集团拥挤场景 BFS 首步=侧移绕行、切比不递减=前缀恒 1 格=「凯亚开局只走 1 格、移速 30 没发挥」报障（距 H 批仅隔一天）。锚循环本批已换 FindApproachStraightSteps，`ApproachStraightPrefix` 全生产消费方清零=退役保留+标注勿新增消费方。**判据：修一个判据型原语的缺陷时，rg 它的全部调用点逐一评估同病灶**——只改报障路径=给下一个消费方埋雷。
- **⑨探针取评分现场的完整姿势**（一轮定位）：反射 private static 评分原语（`ScoreSupportCell`/`FindApproachFirstStep`/`IsCellOccupiedForStep`/`ThreatPenaltyAt`，威胁图用 `OpponentThreatModel.Build` 现场重建）对关键候选格逐格 dump 总分+火线扣分，配射线逐格「通/占/距」表——此前推演半小时猜错方向，探针一发实锤根因（平行线+同分+严格大于=不动）。
- **⑩旁听 DecideAll 污染 B 侧决策（2026-10-04 J 批实证）**：Selecting 期反射调 `CompanionBrain.DecideAll(sim, turn, [P1Pass])` 旁听——A 侧（真人全 Pass 输入完整）决策与真实一致；**B 侧因旁听少了 P2 玩家行动=配额池计算漂移→B 侧行为改变**（j3 旁听局 B 芭位置 vs 净观察局漂移 1 格）。旁听局适合归因 A 侧；对照净观察局（只提交 Pass 不旁听）拿 B 侧真实行为。旁听的槽写入（_lastMoveAnchors 等）与真实执行同回合覆写=无害。
- **⑪观察脚本三坑（2026-10-04 J 批实证）**：①调试军单位 UnitID=U1~U12 **不含角色名**——按 UnitID 硬编码识别（U4=凯亚 U5=芭芭拉），IndexOf("aeya") 恒 false（汇总行静默丢失）；②脚本宿主 `System.IO.File.WriteAllText` **被裁剪**（CS0117）——写文件用 `StreamWriter(path,false,new UTF8Encoding(false))`；③旁听后留下的活局若停在 Selecting，探针接管窗口有限——Selecting 有超时自动 Pass，接管脚本要即到即探。
- **⑫快速 Pass 纪律+探针同步块（2026-10-04 用户拍板「快速pass，这样就不用等选择阶段的时间」）**：观察局每回合一进 Selecting **立刻先交 P1 Pass**——P1 先交后阶段只等 P2 的提交延迟（阶段收齐即开演，TryBeginResolve 不等计时器）；探针反射调用全部放 Pass **之后**且整块**同步零 await**（主线程原子性=Resolve 协程/计时协程无法中途插入，探针天然安全），DecideAll 旁听放块尾（槽写在所有读取之后）。反面实证（同日 probe 局）：探针块塞在选择窗内+await 分段=块跨越 Selecting→Resolving 边界，同帧双读出现位置自相矛盾（alive 列表与 Snap 不一致）——探针数据整段作废。另：自动 Pass 本体正常（T15→T19 连续自动推进实测）——编辑器失焦时 Play 更新挂起、倒计时冻结=观感「不动」非 bug；选择时限公式=FirstTurn 25s/T2-6 16s/后每回合 −0.5s 钳 8s（TurnFlowController.GetSelectLimitSeconds）。
- **⑬Launch 场景切换锁竞态（2026-10-23 决策八十八观察局实锤）**：harness 等到 MainHall **场景名**就发 `BattleLaunchConfig.Launch`——场景激活≠预热完（面板预热泵/背景视频预载仍持 `InputLocks.SceneTransition` 锁），`GameScene.LoadSceneWithConfig` 只在真正切换期间拦截并 **Warn 后静默 return**（「场景正在切换中，请稍后再试」）→ BattleScreen 永不加载=装配等待 60s 超时翻车；**同脚本首局侥幸过、次局必现**（预热时长随会话状态漂移）。正解=等待条件加锁判 `SceneManager.GetActiveScene().name=="MainHall" && !InputLocks.HasLock(InputLockReason.SceneTransition)`，另配 20s 无装配兜底重发 Launch 一次（锁已释放才重发）。判据：观察局「session 未装配」+日志有「场景正在切换中」行=中此坑。
- **⑭僵局检测必须按回合采样 HP（2026-10-25 决策九十观察局实证）**：观察脚本把「HP 连续不变」判据放在 400ms 轮询循环里×10 次=4 秒即触发——雾局机动期（部队推进/绕行无战斗）HP 天然 4 秒不变，健康对局 T21 被误截断；正解=HP 采样与回合号绑定（每回合 Selecting 各采一次、连续 12 回合不变才触发）。判据：观察局报「僵局检测触发」但指标采集器（.codely-cli/ai-metrics/extract-metrics.js）死水回合=0。
- **⑮AI 用 JS 复算 C# 哈希/位运算=两静默坑（2026-10-25 决策九十开局原型批实证）**：①JS 字符串字符直接位运算（`'A' & 0xFF`）=数字字面量化恒 0——须 `charCodeAt(i)` 取码位；②`hash * 16777619` 超 2^53 后 float64 丢精度、`>>>0` 回卷救不回——须 `Math.imul(hash ^ b, M) >>> 0`。症状：C# 与 node 复算对不上但代码自查无错——**反射直调 C# 逐中间值 dump 对拍**一发定位（本批 murmur 终结器校偏全靠此链）。附：裸 FNV-1a 短输入（~12 字节）`mod 3` 有轻偏（1200 样本 348/397/455）——哈希取模做等权抽选前先跑分布抽样，必要时加 murmur3 fmix32 终结器（校正至 405/395/400）。
- **⑯tick 时代观察局 harness 六坑（2026-11-04~05 即时制 P5 批实锤，docs/18 决策九十五 P5 批节；旧⑫「进 Selecting 立即 Pass」纪律随选择阶段退役）**：①**「零战斗」是测量假象**——只采核心 HP/尸体数会漏掉「伤害流动但被奶回」与「非核心伤害」两个域（观察局 1 实锤：U177 承伤 160/30s、全场 0 死亡被误判零战斗）；行为断言必须含**单位级 HP 流动**（30 秒窗口 diff）。②**AI 零推进病灶=A* 首路点回走格心**——AI 每 0.5s 重决策替换 mover 时新路径首点=起点格心（可能比当前位「后退」最多 50cm），单位围绕格心震荡、净推进≈0（8 秒净位移 1~48cm 实锤）；修=FindPath 首点改精确起点（对称于末点=精确目标）。③**纯函数复刻定位法**—— CompileSkill+ProjectileResolver.Resolve 在活体局旁听局纯调用（不进 ResolveSlice）可隔离「脑层 vs 结算层」责任（本案复刻产出 DamageEffect 正常→病灶在移动层）；旁听探针先复刻再改代码，省二轮观察局。④**探针分拣顺序笔误**——IsBuilding 判在 IsCore 前=核心恒被 continue 跳过（采样 cores 恒空假象）；分拣先特殊类（Core）再泛类（Building）。⑤**录制缺口**——BattleRecorder.Enabled 默认 false（`replay on` 指令开关），观察 harness 必须显式置 true 才有回放审计面（两局 45MB/20MB JSONL）。⑥**终局后采样**——Phase=Finished 后 mover 清空/单位冻结，「10 秒净位移」断言全 0=终局假象非缺陷；推进断言放战斗进行期（早期部署期基地内被己方建筑环挤位同样偏小——以「破核终局」为准）。

## 116. 评分距离度量与移动几何错配：切比雪夫平坦区+严格大于平局=系统性少走（2026-10-04 芭芭拉追随三局实锤，docs/18 决策三十八）

**场景**：评分维度用**切比雪夫距离**（奶程梯度到锚/治疗半径）而移动是**十字直线**——锚在单位非行进轴上横向偏移 ≥2 时，沿射线方向的切比距离先降后平（y差缩到=x差处冻结，行进不再缩短切比），该维分数进入**平坦区逐格同分**；叠加选格循环「严格大于才换格」（平局判给先找到的更短格）→ **每回合系统性少走 1 格**（移速预算静默丢弃）。芭芭拉随军追随：先锋凯亚 3 格/回合 vs 她有效 2 格/回合=距离永不收敛（用户报障「离凯亚较远仍只走 2 格、30 移速没发挥」）。同族变体：入半径平局（run_k 与 run_k+1 都在治疗半径内=同 20 分→取短）、全平坦（三格同 20 分→取 run1）。
**探针定位法（手推两轮失败后一发实锤）**：反射 `ScoreSupportCell` 对射线候选格逐格打分 + `TryOfferSupportPosition`（CandidateTracker 公有可 new）按假设锚（声明落点/外推/当前）分别复刻 offer——T3 现场 Up run2=26 / run3=26 **精确平局**且复刻 offer=Move Up mag=2 与真实行为逐位吻合。教训：评分用与移动几何不一致的距离度量时，先逐格打分验证「分数沿移动路径单调」假设——平坦区=平局=行为由平局规则决定。
**修法**：选格循环 `score > bestScore` 扩为「**同分且同向且 run 更长**也换格」（同向限制=跨向平局语义不变、auraBest/coverBest 跟踪器不触碰=最小面）。
**同族第二病灶（寻路）**：`FindApproachStraightSteps` 旧版首方向=十字序**首个** dist 递减邻格、不比较四向直线段长度——选中向 1 步即拐点/撞地形时富余预算整段丢弃（凯亚 T3 实证：Right 递减段 1 步撞水、Up 向更长，枚举序却取 Right=整回合只走 1 格）；修=四向各算严格递减直线段取**最长**（同长保持十字序；每格仍严格递减=单调收敛防振荡性质保持）。
**边界（非病勿修）**：绕行拐点处的剩余步丢弃（Left 2 后第 3 步无处直走）=单方向移动（推力直线）语义固有，L 形移动=游戏模型级变更。
**判据**：①修「格间无差别」类缺陷时，同步审计全部选格/选向循环的平局语义（严格大于 vs 最深 vs 最长）；②距离度量与移动几何必须同构（切比雪夫配八向、或给十字移动用轴向度量/单调递减分），否则平坦区平局交给 tie-break 拍板——而 tie-break 必须显式设计（本轮「严格大于」即隐性拍板给了最短格）。
**补记（同日二犯·穿占虚 Offer 族，T36 安柏撞尸实锤，docs/18 决策三十九）**：**地形-only run 计数循环**（只查 HasTile/IsPassable、不查占据）= offer 落点/路径含不可停格=虚假目标——执行器撞占停格零位移、下回合同决策=**永久撞尸循环**（安柏 E-3 锁温迪、Up 对齐 offer Up5 首格即敌芭尸体）。全收口清单：`TryOfferAxisAlignStep`（轴对齐）+真无解兜底走满（本批修）；支援射线（J 批四刀④已修）；`FindApproachStraightSteps`/`TryOfferAlignmentStep` 本就占位感知；`ApproachStraightPrefix`=退役零消费方豁免。**判据升级（§115 坑⑧同族二犯）：修「检查缺陷」类原语病灶时，rg 全部同型循环**——本次=`for s<=cap/maxSteps` 地形-only 走行族——只修报障路径=同型循环给下一个场景埋雷。另：飞行单位（Amber_FlyingChampion，NormalMoveType=Fly）越水可走——按 Walk 渲染地形图对飞行单位失真，取证时按移动者本人 forceType 逐格判。

## 117. hub 双指晋升路径：第二指 Began 全量投递让刚取消的 Immediate 拖拽同帧复活、挤掉等第二指的捏合（2026-10-04 手机端报障「无法在大地图，战斗地图上两指缩放」）

**场景**：真机双指捏合永远起不了手，第二指落下反而触发一次全新的单指拖拽（相机乱飘）。桌面鼠标单指针永远不走该路径；P1 合成事件流断言**直喂识别器**绕过了 hub Dispatch——双指晋升+仲裁从未被端到端验证，两层测试盲区叠加把 bug 藏到上手机才暴露。
**根因**：GestureHub.Dispatch 对第二指 Began 先 `CancelSinglePointerGestures`（双指取代单指），但同一事件随后仍全量 Deliver——刚被 ForceCancel 复位回 Idle 的 `DragRecognizer(Immediate)` 把第二指当**全新序列**重新 SetBegan 宣胜，仲裁把正等第二指的 PinchRecognizer（_id0 已登记 f1）ForceFail 清簿记 → 捏合死在 Possible、f2 变单指拖图。次要耦合：`OnRecognizerWon` 单指宣胜 fail 全部识别器（含多指），Map 靠 [Drag,Pinch] 列表顺序侥幸存活（drag 宣胜瞬间 pinch 尚 Idle=ForceFail 空操作）——识别器集合顺序隐性决定捏合存亡。
**修法**：①第二指 Began 改走 `DeliverToMultiPointer`（只喂 MaxPointers≥2 的识别器）——单指识别器被取消后不得被同帧复活；第二指后续 Moved/Ended 仍全量投递（Idle 识别器对陌生指针自然忽略）；②`OnRecognizerWon` 单指宣胜豁免多指识别器（多指晋升由 hub「双指取代单指」规则专管，与列表顺序无关）。修后离线反射 Dispatch 打合成流断言 12 项全过（主链 8 项/反序面 2 项/鼠标零回归 2 项——hub 层也可合成断言，不止识别器）。
**判据**：①「取消型投递」与「同帧新事件」共存的调度点必须自查：被取消的接收方会不会把新事件当全新序列复活？②纯 C# 组件的合成断言尽量从 hub/组合根层注入事件流——直喂子组件会跳过调度逻辑制造盲区（P1 直喂识别器=本陷阱潜伏三周的代价）；③「某平台某功能不可用」类报障先确认功能**是否接线**再查回归——战场捏合此前从未接线（docs/24 §5 原表 Battle 只有 Drag），手机无滚轮=战场缩放整个不存在，属缺件非回归。
**附**：BattleCameraController 同批补 PinchRecognizer（捏合=中心缩放、注视点不动——与滚轮 2026-09-12 拍板「不锚定指针」同口径，不像大地图锚定捏合中点；直写实际距离并同步目标，不污染滚轮平滑链）。
## 118. Edit Mode VideoPlayer 编辑器预览五坑：失焦深度冻结/构建上下文 Play 丢/播完态怪/Blend Blit 叠影/GUILayout 逐次叠排（2026-10-05 时轮校准预览批实证）
**场景**：时轮编辑器内嵌动作片校准预览（双 VideoPlayer→RT→ChromaKey Blit→IMGUI 画布）。第一轮「播放放出但每帧叠加多个安柏」；第二轮「第二次播放无反应」；CLI 自动验证多次假阴——全部指向编辑器模式 VideoPlayer 的环境依赖行为。
**根因五连**：①**编辑器失焦=WMF 泵深度冻结**——不止不推进：frame/time 的 getter 恒 -1/0、setter 静默失效（prepared=True 也瘫），InteractionMode=1+QueuePlayerLoopUpdate 都救不动；恢复前台即续播、API 复活。**含 frame/time 判据的逻辑只能前台目检**，CLI 反射断言在失焦下必假阴；②**窗口构建上下文（CreateGUI/RefreshAll 链）中调 Play() 请求可能被引擎丢弃**（frame 恒 -1 不起播）——正解=EditorApplication.update 里自愈重试：isPlaying=false 且 frame<0（从未起播判据）时再 Play()；③**isLooping=false 播完 isPlaying 不恒翻 False**（Tuanjie WMF 怪态：卡末帧 isPlaying 可恒 True）——播完判据用 frame>=frameCount-1 双通道；**自然停处理必须显式 Pause()**（怪态下不 Pause 则下次 Play() 是 no-op=「第二次播放无反应」根因之一）；**播放按钮从末帧重播必须先 frame=0**（播完态 Play 从当前位续播——1.5s 片只续 0.04s 观感无反应=根因之二）；④**带 Blend 语句的透明队列 shader 拿去 Graphics.Blit 到不清零 RT=逐帧叠影**——ChromaKeyVideo 的 Blend SrcAlpha OneMinusSrcAlpha 让源帧按 alpha 混合叠加到目标已有内容（绿幕透明区盖不掉旧帧主体→「同位置完全不透明叠加像没删上一帧」）；战斗无此问题：该材质只挂 quad 混到每帧清屏的屏幕、VideoPlayer→RT 是覆盖式渲染——**Blit 前必须 GL.Clear 目标 RT**；⑤**IMGUIContainer 内 GUILayoutUtility.GetRect 在视频播放高频重绘下 rect 逐次下移**（每帧多画一份内容竖直叠排）——预览画布一律固定 rect，勿走 GUILayout。
**修法**：update 自愈重试（②）+frame>=frameCount-1 播完分流+显式 Pause+末帧回零（③）+BlitPreview 前 GL.Clear(false,true,Color.clear)（④）+固定坐标画布（⑤）。
**判据**：①编辑器侧视频预览的验证计划先确认前台依赖——用户目检为主，CLI 断言只做非 frame 判据项；②共享材质第一次被用于新渲染路径（quad→Blit）时检查 Blend 语句对新路径的语义；③IMGUIContainer 里反复重绘的自绘区域用固定 rect。
**附**：EditorWindow 私有字段（无 [SerializeField]）域重载即丢——外部（AI 脚本）改资产后必须显式调窗口刷新方法（LoadAsset 模式），否则 UI 显示构建时快照与真实数据脱节（用户在旧快照上拖拽把 clip 拖歪实证）；Tuanjie UITK IMGUIContainer 无 Repaint()——用 EditorWindow.Repaint() 窗口级重绘连带画布。

## 119. 场景切换类启动双条件+跨端覆盖字段必须进快照（2026-10-05 试招沙盒批实证）
**场景**：时轮编辑器「开一把试招」按钮：Edit 态点→EnterPlaymode→自动进战斗。三连报障：①直接 EnteredPlaymode+delayCall Launch→停在大厅；②等 MainHall sceneLoaded+delayCall Launch→仍停大厅；③进战斗后战技点不动+提示「伙伴技能自主」。
**根因**：①进 Play 初期 Boot 期框架初始化/Splash 流程在跑，过早 Launch 失败/与开机流程竞速；②MainHall sceneLoaded 时**Boot→大厅的转场揭幕动画还在播（SceneTransition 输入锁未释放）**——GameScene.LoadSceneWithConfig 开头 `if (InputLocks.HasLock(SceneTransition)) { Warn("场景正在切换中"); return; }` 把 Launch 静默丢弃（console 栈实锤）；③Unit 实例上新增的操控层级覆盖位（TierOverrideStars）只活 Host 侧——客户端 HUD 只见快照，层级门控 5 处按原始星级判定=3★ 伙伴档拦截战技。
**修法**：①+②=场景切换类启动必须**双条件齐备**：目标场景 sceneLoaded 完成+**轮询 InputLocks 无 SceneTransition 锁**（转场揭幕结束）再 Launch（30s 超时兜底+退 Play 清理排队标记防幽灵启动）；③=层级随快照走：UnitState 新增 tier 字段（Host BuildUnitState 从 TierOf 填充），HUD 全部层级门控消费点改读快照 tier（0=未填回落原星级换算）。
**判据**：①切场景 API 有前置锁/状态检查时，调用方必须等到锁释放态而非只等场景加载事件；②**跨端（Host→客户端）需要感知的覆盖/修改类字段必须经快照传递**——Unit 实例字段客户端不可见，UI 门控按原始数据拦截的报障先查快照缺字段。

## 120. 编辑器预览与运行时摆放数学必须同构：底边锚定 vs 中心锚定+比例尺 2 倍错=校准工具系统性说谎（2026-10-05 箭高报障「预览线贴弓、实机箭过头顶」+「箭和立牌不在一个平面」）
**场景**：时轮编辑器箭高线校准到 0.87 贴弓（预览里完全对齐），实机箭矢却从弓上方 0.26 格飞（帽顶 vs 动画箭脸部）；同日另一报障「箭矢和自己立牌不在一个平面上」。
**根因**：双错位叠加——①时轮预览帧摆放按**底边锚定**（帧底=位置偏移），运行时 UnitView.PlayActionVideo quad 是**中心锚定**（中心=基准位 0.55+偏移、缩放绕中心，帧底面内=0.55+offset−0.55×comp），实机帧比预览低 0.16；②预览比例尺 pxPerWorld=idleH/0.55（把立牌全高当 0.55，实际=0.55×avatarScale 2=1.1）=偏移量被 2 倍缩放。同一 0.87：预览贴弓、实机过顶。③「不共面」根因=八轮「格心 xz 起飞+屏幕解算 y」把箭放在格心深度，立牌面在该高度前移 sin55°×面内高≈0.5 格——箭全程在立牌前方半格飞。
**修法**：①预览与运行时严格同构——帧改中心锚定（帧底面内=0.55+offset.y−0.55×comp）、pxPerWorld=idleH/1.1；②箭高线改**绝对面内高**（地面线起 arrowY×pxPerWorld，不随帧动），与运行时 ProjectileOriginWorld 消费语义 1:1；③箭矢改**全程贴立牌面飞**：起点=ProjectileOriginWorld 面内弓位点本体，终点 z 同加面前伸量——两端同面同深（六报斜线根因=当年「面内起点+格心终点」两端深度差；两端同深后东西向屏幕水平），SolveEqualScreenHeight 屏幕解算退役删除；④Amber_DoubleShot 箭高 0.87→0.61（ffmpeg 抽两发射击帧+行计数像素测量动画箭帧内 58.94%→面内 0.606；两发共用一条 LineProjectile clip 的 hitInterval，单值天然管两发）。
**判据**：①**校准/对齐类编辑器预览的摆放数学必须与运行时逐式同构**——锚定方式/比例尺/基准位任一不一致，预览就在系统性说谎，用户在错误标尺上读出的值实机必错；②2D 面片上的贴面特效：面内起点+同深终点=共面且不斜，「面内起点+格心终点」混合必斜；③对齐类参数的验收值用像素测量定（抽帧+掩码行计数），勿靠肉眼估读。

## 121. 首用黑屏≠资产未加载：VideoClip 常驻但解码器首开 ~100-300ms+新 RT 恒黑（2026-10-05 决策四十五，用户报障「首次移动/飞行安柏黑屏」）

**场景**：安柏首次移动（fly 循环片）/首次战技施放（double_shot）时立牌黑屏一瞬，同局第二次起正常；用户直觉判定「资源没提前加载，该走统一预载（AssetCache）」。
**根因**：两层拆解后真因与直觉不同——①视频**资产**（VideoClip 对象）是 Config 直引用，随 UnitConfig/SkillConfig 加载即常驻，不存在「首次加载」；②黑的是**解码器首开**：VideoPlayer 对新 clip 首次 Play 要开文件+建解复用+解码首帧（WMF ~100-300ms），期间素材 quad 显示的是刚分配的动作片 RT（**新 RenderTexture 恒黑**）——待机片共主 RT 换片无此象（RT 留上一帧），动作片双 RT 路线每片独立 RT 才显形。
**修法**：建场预热——CreateView 收集本单位全部技能动作视频（含 Move 移动片）→ UnitView.PrewarmActionClips：per-clip RT 池+临时 VideoPlayer `Prepare()` 预解码**首帧渲入池**（5s 超时兜底回落旧行为）；PlayActionVideo 按片取 RT=预热命中带首帧零黑屏。RT 单槽→Dictionary 池化顺带消除异尺寸片交替播的重建浪费。
**判据**：①**「AssetCache/Addressables 预载」治不了解码器**——它管资产驻留（大贴图/立绘域），VideoPlayer 首开延迟只能靠 Prepare 预热或预渲首帧；诊断「首次卡/黑」先分层：资产驻留（Config 直引用=已驻留）vs 解码首开 vs RT 初始内容；②**新分配 RenderTexture 恒黑**是常被忽略的第三因素——凡「换 RT 渲染」的切换，切换瞬间显示的都是 RT 旧内容/黑，预渲一帧入池即可无缝；③预热协程必带超时兜底（Prepare 可能挂死，预热失败应回落旧行为而非卡建场）。

## 122. 悬空面片点击视差（平面取格对 2D 立牌失准）+ ShaderLab `[Header]` 属性连字符解析崩（2026-10-05 决策四十六批实证）

**场景**：①用户点角色立牌（尤其上半身）经常选不中/选到身后格——立牌是 55° 后仰的 2D 面片，屏幕上悬空覆盖身后格；②给 shader Properties 加 `[Header(Selected Outline 2026-10-05)]` 装饰行后 `unity_shader.compile` 报 `Parse error: syntax error, unexpected $undefined, expecting TVAL_ID or TVAL_VARREF`。
**根因**：①OnBoardTap 用「射线交 y=顶面平面→取格」拾取，对**悬空面片**天然失准——点击落在面片上半部时视线早已越过自身格（俯角下漂移 h/tan(俯角) 与 §86 地块顶面视差同族，但面片悬空高度更高、漂移更大格数）；②ShaderLab 属性抽屉 `[Header(text)]` 的 text 含连字符/特殊符号会炸解析器（property drawer 属性语法远比 C# Attribute 窄）。
**修法**：①**屏幕空间面片命中**——立牌面片四角（视频 quad 实时 transform/静态 localBounds）→ 各角 `WorldToScreenPoint` → 凸四边形点内测试（全 cross 同侧 ±1px 容差，任一 winding）→ 多面片重叠取离相机最近者；命中则点击目标=该单位+其所在格，未命中回落平面取格。**凡「点击 2D 面片状物体（立牌/布告板/卡片）」的拾取勿走地面平面取格**——面片视觉格与判定格天然错位，屏幕四边形测试零物理成本且透视正确；②shader Properties 分区用普通注释，`[Header]` 只用不带特殊字符的单词。
**判据**：①「点击立牌无反应/选错人」先查拾取是平面取格还是面片命中（平面取格对面片=系统性错位，越靠面片顶部错得越远）；②shader 解析错误行号落在 Properties 块且报 `$undefined/TVAL_ID`——先查装饰性属性（[Header]/[Space]/[Enum] 等）里是否混了连字符、括号、冒号；③**unity_shader.compile 对刚改的 .shader 报错可能是 SourceAssetDB 陈旧态**（磁盘改动未经 refresh 导入）——先 `unity_editor.refresh` 再 compile 才是干净判据（本批实证：同错误 refresh 后消失，与 §109 .cginc 同族）。

## 123. 透明排序实证：sortingOrder 支配 renderQueue——「queue 2999<3000 所以先画」是幻觉（2026-10-06 底座盘「沉水」报障根因）

**现象**：飞行单位站水格上，底座圆盘看起来沉到水面之下（被水波盖住冲刷）——但几何推演全对：盘=视觉表面（水面 0.36+波峰 1.5×振幅 0.02+余量 0.01）+0.02=0.42，恒高出波峰（0.39）0.03。
**根因**：**Unity 透明渲染序=SortingLayer → SortingOrder → renderQueue → 距离**（order 支配 queue；像素回读实验实锤：A=queue3000/order-1/红 vs B=queue2999/order0/绿 共面叠放→渲染结果纯绿）。焊接水面 MeshRenderer sortingOrder=0（默认）> 盘 sortingOrder=-1 → **水面后画、整片盖在盘上**（含波峰高光），盘被水冲刷=「沉水」观感。旧认知「盘 queue3000>水 2999 故盘画于水面之上」（UnitView/§92 注释遗留）从排序规则上就不成立——此前无人察觉只因极少有单位真正站上水格（飞行跨水=决策三十九后才常见）。
**修法**：焊接水面 `meshRenderer.sortingOrder = -2`（BattleBoard.BuildWaterSurface）——水面恒为最低透明层（画于盘 -1 之下、瞄准贴片 0/立牌 10/箭矢 12 之上），显式实现 2999 队列的本意；勿"修"回 0。
**判据**：①**凡跨 renderer 排透明序一律显式用 sortingOrder 排，勿依赖 renderQueue 相对大小**（queue 只在 order 相同时才参与比较——本实验把 3000 vs 2999 的"先后"直觉直接推翻）；②「贴片沉到水面下」类报障先分层：几何高度（视觉表面含波峰带 §89）vs 画家序（order 对比）——两者都可独立致"沉水"观感；③共面双 quad+像素回读=排序规则的最小定裁实验（勿凭文档/记忆断言排序规则）。

## 124. exec_editor_script 同帧「OpenScene 真重开+AddComponent+SaveScene」静默丢组件——挂载与保存必须拆两次脚本调用（2026-10-06 CameraContextAnchor 三场景挂载实证）

**现象**：编辑器脚本循环处理三场景（OpenScene(Single)→主相机 AddComponent→MarkSceneDirty→SaveScene），三个场景全部报保存成功（SaveScene 返回 True、保存后内存里组件在），但重开 MainHall/MapScreen 组件消失；唯 BattleScreen 存住——它当时是编辑器活动场景，OpenScene(同路径) 实为 no-op（场景未真重载）。
**根因**：团结引擎 1.9.3 下 **OpenScene 真重开后、同一脚本调用内 AddComponent 的组件未进场景序列化集**：AddComponent 后 `scene.isDirty=False`（组件添加不自动标脏），MarkSceneDirty+SaveScene 虽返回 True 但写盘内容不含该组件（单场景最小复现：挂→存→重读 count=0 实锤）。活动场景（no-op 重开）路径正常——场景处于稳定加载态时 AddComponent 可正常序列化。
**修法**：**挂载与保存拆成两次 exec_editor_script 调用（跨帧）**——第一次：OpenScene+AddComponent（组件留在内存场景，不保存）；第二次：EditorUtility.SetDirty(组件)+MarkSceneDirty+SaveScene+重开断言。三场景（MainHall/BattleScreen/MapScreen 挂 CameraContextAnchor）两轮全部 PASS。
**判据**：①编辑器脚本给「真重开的场景」AddComponent 后必须**重开断言**落盘（SaveScene 返回 True ≠ 组件已写盘）；②AddComponent 后 `scene.isDirty` 读到 False 即中此坑（正常应自动标脏）；③对活动场景（OpenScene no-op）同帧挂存不受影响——同批三场景一成一败两丢的指纹即此差异；④prefab 实例身份不是本案因素（三相机均非 prefab 实例仍复现）——勿先往 prefab override 方向排查。

## 125. 「每帧恒喂点」系统的取消竞态：取消必须清目标位而非只停动画——进行中的补间不再看喂点，只看激活位（2026-10-06 拖动瞄准取消后相机「瞬移回原位又被拉过去」报障根因）

**现象**：拖动瞄准中取消技能，相机可见地瞬移回瞄准开始位，随后又被平滑拉回取消前的目标位（用户初判「协程没清理干净」——实际是 Update 状态机+补间残留，病灶同族）。
**根因**：喂点方（HUD.Update）**每帧恒调 `SetDragFollowTarget`**（拖动中喂金格、退出后喂 null——「退出后喂 null」看似天然收口）；取消方（onEndDrag/onClick 回调）调 `CancelDragFollow` 瞬移+停补间 `_followTweenActive=false`，**但没清喂点目标 `_dragFollowWorld`**。当取消回调与同帧 HUD 喂点竞争（喂点先于取消）：取消后相机 Update 的跟随块读到的目标仍是本帧喂的旧格 → 重新发起补间（`BeginFollowTween`；同目标续跑守卫挡不住——active 已被取消清掉）；下一帧 HUD 喂 null 时，**进行中的补间只看 `_followTweenActive` 不看目标位**，完整跑完 0.5s 把相机拉回旧格。
**修法**：`CancelDragFollow`/`EndDragFollowSession` 均加 `_dragFollowWorld = null`——取消/终结=**目标位+补间双清**（End 同族隐患一并收口：提交帧同款竞态会把留位相机拉走）。
**判据**：①「取消重置」类功能在「每帧恒喂点」系统里，取消动作必须**清喂点目标**（消除同帧竞争窗口），不能只停动画位、指望下一帧喂 null 兜底；②进行中补间/动画**只看激活位**——喂点方喂 null 停不了已激活的补间，收口责任必须在取消侧一次做全；③症状指纹「重置生效了（瞬移可见）→又被持续力拉回去」=重置动作与残留驱动并存——先查哪个状态位还在驱动（目标位/激活位逐个对账），勿只查协程。

## 126. 多帧协程钉世界坐标 Y vs 并行动画的父级：子件本地 Y 永久漂移——「只动 X」也必须写完世界位后把本地 Y 锚回（2026-10-06 背包选中线「跑到标签上面」报障根因）

**现象**：背包顶部标签的共享选中线渲染在标签上缘（用户暂停报障「线条跑到标签上面去了」）。取证：线本地 anchoredPos.y=-30.37，prefab 序列化值=-130.34（贴 TopPanel 底缘、标签下方——**全部 git 历史恒为该值，非资产问题**）；世界 Y=1402.03=静止位+偏移 100×1.25−0.04。
**根因**：`SlideLineCoroutine`/`SnapSelectLineTo` 滑线时 `position = (x, 自身世界Y)` **钉死世界 Y**；而 GlassPanelAnimator 的入场/退场动画把父级 TopPanel 当内容元素移动（从上偏移 100，0.2s）。开面板后入场动画期间点了标签 → 滑线每帧把线钉在父级位移态的世界高度 → 父级滑回静止位时线没跟上 → **线的本地 Y 永久漂移 +100**（-130.34→-30.34，正好压到标签上缘）。池化面板实例不重建、无任何代码再写本地 Y → 漂移全程驻留（与 §39 目标位缓存污染同族：表现层错位的真因都在「世界位与本地位在父级运动中脱钩」）。
**修法**：滑线收口为唯一写入口 `SetLineWorldX(worldX)`——世界位写 X 后**立即把 anchoredPosition.y 锚回写前的本地值**（X 走世界坐标对齐标签，Y 恒为本地不变量）；snap 与协程逐帧/末帧全部走它。
**判据**：①多帧动画写子件世界坐标时，先问「父级此刻会动吗」——毛玻璃入场/退场（GlassPanelAnimator 内容元素）就是会动的父级；「固定 Y」写法在父级静止时恒对、与父级动画重叠时必漂；②症状指纹「子件相对父级永久错位、且错位量恰=父级动画偏移量」=世界位钉死与父级动画脱钩，**按偏移量对账可一发定位**（本次 +100=TopPanel 从上偏移）；③池化面板里这类漂移不会自愈——「只在开面板头 0.2s 出现过一次」的错位会驻留整个会话，报障时刻的现场值≠触发时刻；④取证时本地值与 prefab 序列化值对不上、git 全历史又是恒定值 → 必是运行时写坏，直接找全部写该 transform 的代码路径。

## §127 Viewport Mask 遮罩图形 alpha=0 → Mask 下全部子级隐形（2026-10-07 背包全部数据面板实证）

**症状**：ScrollRect 的 Viewport（Image+Mask）之下全部内容（15 行/3 分区标题/文字）一像素不出——Mask 之外的兄弟节点（全屏暗遮罩底图、× 按钮）正常出画，用户只见半透明背景；对象层检查全绿（activeInHierarchy=True/组件 enabled/crAlpha=1/GraphicRegistry 在表/世界四角正确/材质 Default UI/同 Canvas/无 CanvasGroup 遮蔽），registered 却不渲染。

**根因**：Mask 的模板（stencil）写入依赖**遮罩图形实际出画**——`Image.color.alpha=0` 的遮罩图形在这版 ugui（com.unity.ugui 1.0.0）不写 stencil → 其全部子级模板测试恒失败 → 整块内容隐形。桥脚本程序化建 Viewport 时随手 `color=(1,1,1,0)` 埋雷；**全项目 20+ 正常 Viewport 全为 alpha=1，此为唯一孤例**。

**修法**：Viewport Image alpha 置 1（Mask showMaskGraphic=false 保证遮罩底图自身不可见、观感不变）。

**取证教训五条**：
①「父级图形渲染、整棵子树隐形」类报障，先查子树内有无 Mask/RectMask2D，再查 Mask 遮罩图形的 alpha——对象层一切正常时这就是第一嫌疑；
②**二分探针法**定位层级诅咒：运行时在被怀疑父级的直下（Mask 外）与深层（Mask 内）各造一个纯色 Image 探针+录屏像素判定——Mask 外 42298 红像素渲染/Mask 内零渲染=Mask 诅咒实锤（本坑最终定位手段）；
③**像素测量必须 Y 翻转**：世界坐标 Y 向上、截图 Y 向下，canvasY→captureY=(H−Y)×scale——漏翻转=全程量镜像区域，本坑排查曾因此连环误诊一小时（把 Mask 子级隐形误判为「渲染序反转/父遮罩吞子树」并做了多轮无效现场修复）；
④识图 VLM 对录屏的结构描述不可靠（同一录像既报「有全屏暗遮罩」又漏报 15 行列表）——内容判定以受控像素测量+用户目检为准；
⑤exec_runtime_script 会**自动恢复暂停中的 Play**（与 exec_editor_script 退出 Play 相对）——暂停态取证后游戏处于运行态，后续录屏对的是移动靶；取证前先向用户声明后果。

## §128 背包数据面板美化批三陷阱：入场动画快照时机 / UGUI 点击冒泡 / 程序化渐变方向（2026-10-07 会话 AW 实证）

**①入场动画快照 VLG 子级布局位前必须强制排布局**
症状：全部数据面板首次打开 15 行全部叠死在同一位置（用户报「排版非常不正常」）。
根因：`SetActive(true)` 同帧内入场协程快照 `anchoredPosition`——VerticalLayoutGroup 本帧还没跑，快照抓到的是 prefab 序列化位（全 (0,0)）；动画收尾 `FinishEntrance` 把行「复位」到快照目标=全叠死。
修法：快照前 `LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)scrollRect.content)`。
参照物：DeckSwitchPanel 无此坑全靠其刷新链尾部 `SyncScrollbarSize` 内置的强制布局——**移植别处的动画模式必须连它的布局前置一起搬**，只搬协程必踩。

**②UGUI 点击沿 transform 向上冒泡——「点数据块之外关闭」的根 Button 会接住块内点击**
症状：面板根 Button 与遮罩 Image 同体做「点外关闭」，点击数据行也触发关闭。
根因：想当然认为「行 Image 拦住射线=父级按钮不触发」——实际 ExecuteEvents.ExecuteHierarchy 自命中对象**向上冒泡到首个 IPointerClickHandler**，根 Button 正是那个处理器。
修法：新通用组件 `UI/Common/PointerClickEater`（空 IPointerClickHandler）挂 ScrollView——块内点击（行/行间/标题）在 ScrollView 层被消费，根 Button 只接块外遮罩点击。**凡「点外关闭+根 Button」结构必配挡板**；或像 DeckSwitchPanel 用独立 backdrop 子物体（非内容区祖先）。

**③程序化生成贴图方向必须像素回读验证，勿按构造想当然**
症状：panel_fade 垂直渐变「上暗下浅」交付后实际上面更浅。
根因：生成循环按 y=0 当「顶行」写最暗——**Unity Texture2D 原点在左下角，y=0 是底部**。
修法：翻转重生成（底→顶），并加 ImageConversion.LoadImage 读首行/末行 alpha 断言方向。**教训与 §127③同族：一切含空间/方向语义的程序化产物，验证必须落像素回读，「我按 X 顺序写的」不是证据。**

## §129 DeckSwitchPanel 拖拽实时让位两陷阱：禁布局组件须连 CSF 一并冻结 / 运行时 anchor 勿按 prefab 资产假设（2026-10-07 切卡组面板拖拽重排实证）

**①禁用 LayoutGroup 期间同对象上的 ContentSizeFitter 必须一并禁用——否则 content 高度坍缩**
症状：拖拽重排（让位动画接管行布局，临时 `VLG.enabled=false`）后，把列表滚到中下部再拖最底行，列表「瞬间滚动到最顶上」；未滚动状态下拖任意行无异常。
根因：`Rows` 上是 VLG+ContentSizeFitter（verticalFit=PreferredSize）组合——**CSF 的高度来源正是 VLG（ILayoutGroup 的子项 preferred 总高）**。VLG 被禁用后 CSF 在下一次布局周期拿不到尺寸来源，把 content 高度坍缩为 0；ScrollRect 检测 content 尺寸骤变，把 `verticalNormalizedPosition` 钳回顶（列表在未滚动态时 normalized 本=顶，塌缩无视觉变化——所以只在「滚下去再拖」时显形，极易漏测）。
修法：接管布局时**双禁**（VLG+CSF 同禁=content 高度冻结、rect 不重算，行 anchoredPosition 由动画驱动不受 rect 影响），恢复时双恢复；恢复后布局重排结果与让位终点一致零跳变。活体断言：拖底行 content 高度 Δ=0、滚动位 Δ=0。
通则：**凡运行时禁用布局组件做手动接管，同对象上的尺寸适配器（CSF）必须一并冻结**——两组件是「排布+量高」一体链，禁一留一必产连锁。

**②运行时 RectTransform 的 anchor 可能与 prefab 资产值不一致——换算基准必须按实例实读**
症状：拖拽让位首版三症状同源：拖到两卡组之间无让位、松手行飞向屏幕右下角、随后瞬移回原位。
根因：`anchorRef`（行 anchor 参考点在父局部空间的位置，anchoredPosition↔局部坐标换算的基准）按 `rowPrefab` 资产的 anchor=(0.5,0.5) 计算，而**运行时行实例 anchor 实测=(0,1)**（左上参考）——Instantiate 后立即读仍是资产值 (0.5,0.5)、漂移发生在其后某环节（真凶未定位，两轮活体取证确认漂移事实），参考点整体错位 (半宽,-半高)：目标插入位判定恒 0（无让位）+落位飞行终点指向右下（飞右下角）+FinishDropIn 按恒 0 的 target 落回原槽（瞬移回原位）。
修法：**换算基准按拖动行实例的实时 anchor 快照**（`CalcAnchorRefLocal(dragRow.transform)`），勿按 prefab 资产假设。活体验证指纹：`anchorRef+basePos[i]` 应逐位还原每行 pivot 的局部坐标（`InverseTransformPoint`），全行 match=基准正确。
连带（同批）：拖动行挂 dragLayer 后其余兄弟 siblingIndex 前移，用 `DisplayIndex`（=GetSiblingIndex）做判定/让位索引会与基准位快照错位——改用列表序（`_rows.IndexOf`，拖拽中恒定）。

## §130 UGUI 自定义 shader 材质渲染不上屏：_MainTex 无绑定采样恒黑压平全部输出（2026-10-07 切卡组高亮 shader 实证）

**症状**：给 UGUI 元素（Image/Graphic）换上自定义 shader 材质后，元素渲染**恒透明/完全不上屏**（shader 编译 0 错、材质参数正确、数据层正常驱动），而同元素用内置 UI/Default 材质+tint 时渲染正常。
根因：**UGUI 自定义材质不自动绑定 _MainTex**（无 sprite 的 Image 不绑；CanvasRenderer 对自定义材质也无内置白纹理兜底）——shader 里 `tex2D(_MainTex, uv)` 采样恒黑、`tex.a=0`，若 fragment 把 alpha 乘上 tex 采样值（如 `alpha *= tex.a` 或 `baseAlpha = mask * tex.a`），**一切输出被压成全透明**。数据层（材质 SetFloat 轨迹）完全正常，纯渲染静默失败，极难从日志发现。
修法：**自定义 UI shader 的 fragment 勿采样 _MainTex/勿让 alpha 依赖纹理采样**（纯色/程序化特效矩形无 sprite 形状诉求）——先例 CardLightBand（UI/CardLightBand）的 frag 正是如此不采 mainTex 所以工作。若确需 sprite 形状：给 Image 赋一个确定存在的 sprite（如 `Sprite.Create(Texture2D.whiteTexture,…)`）保证 _MainTex 有绑定。
**更强替代**：直接**用自绘 Graphic 替代 Image**（`class X : Graphic` 手动 OnPopulateMesh 四顶点 UV 0,0→1,1，先例=CardLightBandEffect 的 LightBandGraphic，作者注释「不依赖 Sprite」）——本实证中「Image 换 shader 材质」不出金而「同材质挂自绘 Graphic」出金（A/B 像素对照）。配套组件=Assets/_Scripts/UI/Screen/Backpack/DeckRowHighlightGraphic.cs。
**验证方法论沉淀（URP+ScreenSpaceOverlay 下 UI 动画的客观取证）**：
- `Texture2D.ReadPixels(backbuffer)` 在 URP+Overlay 下**不可靠**（读空/读错帧）——像素取证勿用；
- **可靠路径=Game View MP4 录制（bridge record_game_view，引擎渲染真值）→ ffmpeg 抽帧 → python/PIL 逐帧像素统计**（金色判据 r>120 && r-b>40，按 y 行带聚合找目标区域）；
- **注意 Overlay canvas 的世界坐标≠屏幕像素坐标**（本实证中行世界 y=-372~-160 负值、屏幕 y=世界+720）——`WorldToScreenPoint(null,…)` 与 `ScreenPointToLocalPointInRectangle` 恒等往返自洽（相对判定/拖拽不受影响），但**绝对像素 rect 换算会差半屏偏移**——像素分析先用「已知可见元素的对照带」自校验坐标映射（docs/14 §127③ 同族教训）；
- 分层排查顺序实证有效：①unity_shader.preview（Edit Mode 直接渲染材质，is_error_pink+逐帧 props override——本次靠它实锤「满格输出全透明」）②AB 对照（同材质不同挂载方式同帧同录）③MP4 像素分析。

## §131 Buff 配置化批三陷阱：ScriptableObject 子类必须同名文件 / 桥脚本元组循环赋值不落盘 / Resources 清单延迟+注册表静态缓存（2026-10-07 BuffConfig 批实证）

**① ScriptableObject 子类必须各自同名文件（硬规则）**：多个 `BuffConfig` 派生类写在同一 `.cs` 文件里时，只有「文件名==类名」的基类拿到脚本资产关联——其余子类 `AssetDatabase.CreateAsset` 时报 `No script asset for XXXConfig. Check that the definition is in a file of the same name`，落盘的 `.asset` 里 **m_Script 断链**（fileID 0），域重载后 `LoadAssetAtPath<子类>` 返回 null=资产死文件。本批 BuffConfig 基类+四个子类（Burn/Freeze/SongOfLife/IcicleBuffConfig）首版共文件全部炸，拆五个同名文件后全绿。**How to apply：新建 ScriptableObject 派生配置类一律一文件一类**；桥脚本见到该 Warn 即拆文件重建资产（断链资产删了重造，SaveAssets 救不回）。

**② exec_editor_script 的 foreach 元组数组循环内赋值不落盘（机制未定位，规避即可）**：同一段桥脚本里，显式块写的四张资产字段全部正确落盘，而 `foreach (var pair in new[] { ("名", 枚举值), … }) { cfg.字段 = pair.Item2; EditorUtility.SetDirty(cfg); }` 循环写的三张资产**字段落盘恒为默认值 0**（内存读回正常、SaveAssets 后磁盘 YAML 仍是 0）。机制未深挖（疑与脚本宿主对 ValueTuple 元素求值/闭包有关），实证两次。**How to apply：桥脚本批量建资产用逐资产显式块**，勿用元组数组 foreach 做字段写入；写完落盘后 `Get-Content` 磁盘 YAML 对账字段值（勿只信内存读回——同域内存对象读回会掩盖落盘失败）。

**③ Resources.LoadAll 清单延迟 + 注册表静态缓存跨脚本调用残留（编辑器侧验证陷阱）**：`Resources.LoadAll<T>` 在编辑器里走 Resources 清单，**AssetDatabase.SaveAssets 写盘 ≠ 清单即时更新**（表现为同域内前一脚本 LoadAll 缺刚保存的资产、隔一脚本又能查到=debounced refresh 时序）；而自定义静态注册表（`_loaded` 单次守卫）会把第一次（可能残缺）的结果**缓存在整个域会话里**——后续所有脚本调用都复用脏表，域重载才重建。症状指纹：`OfType(X)` 恒 MISSING 但直接 `LoadAssetAtPath` 正常、`LoadAll` 直查又能见。**How to apply：编辑器侧验证「注册表类静态缓存」时，每次断言前先 refresh（域重载清静态）再跑断言脚本；运行时（真机/构建）无此问题——启动即新域新清单。**

## §132 关联面板 RuleMode 天生布局塌陷：VLG childControlHeight 接管无 ILayoutElement 子级=恒 0 高 / 暂停态无布局 pass / 同 UI 三拷贝两种形态（2026-10-07 决策五十六 buff link 首开实锤）

**症状**：技能描述点 Buff link → 关联面板只有「相关效果」标题+名字，描述区不可见、整体塌陷（用户报障「没有详情介绍，布局也是乱的」）。文案/本地化全绿（TMP 已拿到正确文本）——纯布局问题。
**根因①（天生缺陷）**：RuleModeContainer 挂 VerticalLayoutGroup `childControlHeight=1`+ContentSizeFitter(Preferred)，而描述区 Scroll View 只有 ScrollRect **没有任何 ILayoutElement** → `LayoutUtility.GetPreferredHeight`=0 → VLG 分 0 高（**prefab 序列化的 769 高被 VLG 接管压 0**）；容器 CSF 又按子级 preferred 收缩 → 整链塌到 ~94px。修法=容器 CSF→**Unconstrained**（锚点已拉伸=拉满面板）+ 描述区补 **LayoutElement(minH=240, flexibleHeight=1)** 弹性吃满剩余 + 分隔线 LE prefH=4。
**根因②（暴露盲区）**：该容器 `m_IsActive=0` 常驻关闭——**从未被真实点开过**，链接系统上线多日无人撞上；决策五十六 buff link 首个真实用例才暴露。**How to apply：「常驻 inactive 的 UI 分支」=结构性审查盲区，link/弹窗类 UI 交付必附「每个分支真点一遍」目检项。**
**取证坑三件**：①**暂停态游戏没有逐帧布局 pass**——单次 `ForceRebuildLayoutImmediate` 会留中间态（Name/Content 高度归 0），须 TMP `SetLayoutDirty`+多轮重建才收敛；运行态一帧自愈，暂停态取证勿把中间态当新 bug。②**停用 CSF 不清它写过的补偿 sizeDelta**（Preferred 时代写入的负偏移留在 RectTransform）——停用后须手动复位 `sizeDelta=0` 才真拉满。③**同 UI 三处拷贝两种形态**：BackpackScreen 内嵌 SkillDetailPanel=**链接实例**（源 prefab 手术自动继承，0 变更属正常）；BattleHud 内嵌=**烘焙副本**（须逐份手术）——批量手术脚本按「值不符才写」幂等跑三处即可兼容两种。
**附**：RelatedDescription 模板化后数值金色高亮走 `SkillDescriptionBuilder.BuildRelated` 双通道（延奏类=技能参数/行为族=BuffConfig.关联名反查资产——docs/18 决策五十六）；「数值藏在文案里 baked」与「配置单源」冲突的场合照此模板化。

## §133 Unity Localization AddEntry 新键单标脏=内存假写入：域重载后条目+key 注册全丢（2026-10-08 决策五十七「凯亚的减防显示未本地化」报障实锤）

**症状**：本地化桥脚本 15 项 `table.AddEntry(key, value)`（RelatedName/RelatedDescription 冰棱减防五语言）逐条报 SET 成功、同域回读/冒烟/CSV 导出全读到值——但用户实战点 link 显示**原始键名**（「未本地化」）；refresh 域重载后 `GetEntry` 五语言全 MISSING，rg 表资产+SharedData 双零命中。
**根因**：`AddEntry` 新键会同时改两处——表资产 `m_TableData`（m_Id+m_Localized 值条目）与 **`SharedTableData.m_Keys`**（m_Id+m_Key 注册）。只 `SetDirty(table)` 不标 SharedData 时，本次实证 **SaveAssets 连表资产也没写出**（两处磁盘全无变化）——写入纯存内存，域重载即丢；同域的一切验证（冒烟/回读/CSV 导出）都被内存值骗过。对照：**UPDATE 既有条目**（`GetEntry(key).Value=`）单 `SetDirty(table)` 落盘正常（同批 SkillDescription 五语言 UPDATE 全活）。
**修法与判据**：①新键=**双标脏** `EditorUtility.SetDirty(table)`+`EditorUtility.SetDirty(table.SharedData)` 后 SaveAssets；②**真落盘判据=refresh 域重载后再 `GetEntry` 复验**（同域读回不算数）；③磁盘文本层可提前验：正确落盘形态=SharedData 有「m_Id+m_Key」+表资产有「m_Id+m_Localized」**双处**（rg 按 KeyId 或转义码搜）。
**How to apply**：一切本地化加键桥脚本按「AddEntry→双标脏→SaveAssets→rg 磁盘双处→refresh→GetEntry 复验」五步走；gic-localization skill 既有「AddKey(key,id)+AddEntry(id,value) 两步式」路径若配了双标脏则不受此坑（本坑实证的是 key 版 `table.AddEntry(key,value)` 单标脏路径）。同日三件套： Localization 三表各存 1 条**空 key 坏条目**（历史 key 丢失、值=安柏简介等——遍历 `table.Values` 对空 key 调 GetEntry 炸 `FindEntry: key 为 null`，导出/遍历须跳过）；CSV 多行值转义=整值双引号包裹+内部 `"`→`""`+换行原样（勿 `Replace("\n","\"\n\"")`）。

## §134 prefab 化迁移丢事件接线：结构烘焙不含 onClick，运行时无补接=控件死链（2026-10-08「退出战斗点击无反应」报障实锤）

**症状**：战斗中点设置→退出，确认弹窗打开后「确认退出/继续战斗」两按钮点击无反应，且弹窗后一切点击（含再次点设置/棋盘）全无响应；控制台零输出、零异常、零 Warn。用户暂停对局报障。
**取证链（活体探针一发定位）**：①反射读 `BattleScreen._exitDialog`=存在且 `IsOpen=True`（**弹窗其实开着**）+`isClosing=False`（确认回调从未执行过）；②`EventSystem.RaycastAll` 全屏各点首命中=弹窗 Canvas（sortingOrder=100）的 `Dim`/`Panel`——全屏 Dim raycastTarget=True 把后续一切点击吞掉；③纯读磁盘 prefab 实锤根因：`BattleExitConfirmDialog.prefab` 两按钮 `m_OnClick.m_PersistentCalls.m_Calls: []`（**全文件 m_MethodName 零命中**=持久调用为空），`Init()` 运行时注册层也没补——按钮零监听=死链。**2026-09-22 prefab 化迁移工具只烘焙结构（节点/组件/文案/配色），事件接线不随资产走**；此前版本运行时建 UI 时代码接线在 Show 内，迁移后接线代码没跟到 Init=断链两周无察觉（中途退出战斗走此弹窗的场景罕用，平时多由 BattleOver 收尾）。Dim<Panel 兄弟序正确（按钮区域 Panel 在上可点），唯一病灶就是接线缺失。
**修法**：①永久=运行时注册层补接（`Init()` 内 `Btn_Confirm.onClick.AddListener(ConfirmAndExit)`/`Btn_Continue→Close`——与注入/可关闭栈/活色同层，先例=BattleHud 全部按钮运行时 AddListener）；②现场救活=对已打开实例同款 AddListener（用户当场点确认退出回大厅，对局不丢）。
**How to apply**：**prefab 化/迁移件审计清单加一条「事件接线归属」**——把运行时构建的 UI 烘焙成 prefab 时，onClick/拖拽回调等事件一律不进资产，必须在运行时注册层（Show/Init/Bind）重接；同类迁移件（一次性工具烘焙的 prefab）排查法=rg 资产文件 `m_MethodName` 零命中+运行时注册层无 AddListener=死链。「点击无反应」且弹窗类症状先查：目标实例是否已打开（IsOpen/activeInHierarchy）+onClick 实际监听数+RaycastAll 首命中归属——三者一发定位，勿先怀疑 InputLock/EventSystem（本案锁/ES 全正常）。另：**暂停中点击必然无响应**（编辑器 Pause 停摆 PlayerLoop，EventSystem 不再派发）——用户报「暂停时点也没反应」属预期，勿并入病灶。

## §135 Tuanjie 编辑态脚本五连崩族：prefab 手术 API 全图鉴（2026-10-10 源自含化迁移批五轮 SIGSEGV 实证；dump×5 长存=.codely-cli/tmp/crash-1010-unloadcontents/）

**症状**：2026-10-10 架构收口批（CardDetailPanel 源 prefab 自含化）连续五轮编辑器 SIGSEGV 静默退出（桥报 "Unity TCP socket ended"），每轮崩点不同、全部发生于编辑态脚本 prefab 手术。
**五崩法（同一夜实证，各配 dump）**：
- **崩法一（UnloadPrefabContents）**：`LoadPrefabContents` 隔离场景内做 SaveAsPrefabAsset+InstantiatePrefab+ApplyPrefabInstance 复合手术后 `UnloadPrefabContents→ClosePreviewScene` 拆除必 SIGSEGV（纯 load→save→unload 只读管线安全——快照工具数百次实证）；
- **崩法二（ApplyPrefabInstance）**：场景工作台（InstantiatePrefab→`UnpackPrefabInstance(OutermostRoot)`）对嵌套实例 `ApplyPrefabInstance` 必 SIGSEGV；
- **崩法三（场景收场）**：场景工作台结构手术后（含异常收场路径）`OpenScene` 恢复必 SIGSEGV（无异常的纯读场景收场安全）；
- **崩法四（DestroyImmediate）**：编辑态脚本 `DestroyImmediate` 删除 Canvas 层级必 SIGSEGV——崩前恒现 `Transform has 'gCanvasRendererTransformGlobalTRSChangeSystem|gCanvasRendererSiblingHierarchyChangeSystem' change interests present when destroying the hierarchy` 警告（CanvasRenderer 变更兴趣系统未注销即销毁层级=原生崩）；
- **崩法五（SetActive(false)）**：同族——编辑态脚本对 Canvas 层级 `SetActive(false)` 同必 SIGSEGV（随后 `Found a CanvasRenderer component that is not assigned to a GameObject. dangling Component deleted` + `SerializedObject target has been destroyed` 异常链）。
**附实证**：SaveAsPrefabAsset 落盘后立即 LoadAssetAtPath 可空引用（用返回值勿再 Load）；嵌套实例在外层实例内时 `HasPrefabInstanceAnyOverrides(…, includeDefaultOverrides:false)` 恒 false（真覆写被归入 default 类）；插值字符串孔内三元 `?:` 的冒号被解析为格式分隔符（CS1003，包括号或字符串拼接）。
**How to apply**：**编辑态 prefab 手术纪律**——①「实例覆写烘焙进源」用 `SaveAsPrefabAsset(实例根→源路径)` 展平烘焙（快照管线同型=全项目唯一实证安全路径），勿用 ApplyPrefabInstance；②隔离场景内只做只读管线（load→save→unload），零 Instantiate/零 Apply/零 Destroy/零 SetActive；③删 Canvas 层级=脚本禁手（Destroy/SetActive 全崩）——需要删=留在场内由 YAML 文本级摘除，或接受「不删」重设计；④结构手术排任何存盘之前（崩=磁盘零改动可重跑）、外层存盘排 Unload 之前（崩=磁盘已完整重启即成）；⑤重启编辑器后回读校验 fileID 存活（SaveAsPrefabAsset 展平会漂移源内 fileID——实例既有覆写脱落：值与新源冗余=无害，仅存覆写位〔宿主引用〕须重打）。

## §136 决策六十一复测三连修：RectTransform 尺寸回调早于 Awake / 实例新增行残留双行 / 模板与清空容器同体（2026-10-10 用户游玩报障三案；含 prefab YAML 手术配方与涉局期文件操作分级）

**①预热空引用刷屏**：`OnRectTransformDimensionsChange` 可在 **Awake 之前**触发（Instantiate 期间引擎重建 RectTransform），组件在 Awake 缓存的字段（如 `_rt`）走该钩子路径时是 null——OnEnable 的空守卫护不到它（OnEnable 恒在 Awake 后，本钩子不受此保护）。症状=UIManager.PrewarmLoop 实例化池化面板时连刷 NRE（BackdropMinHeight.Apply 实证 5 连）。修=该钩子链路的消费入口做惰性兜底（字段为 null 时现场重取）；后续新组件凡带此钩子一律同款守卫。

**②背包卡牌详情双行元能上限**：时间线=10-07 在背包烘焙节点上加 Energy 行 → 10-08 四副本转源活实例时源只有 6 行、该行匹配不上→残留「实例新增 GameObject 覆写」+行列表覆写（Array.size=7 / data[3]=新增行 / data[4][5][6] 平移）→ 10-10 自含化烘焙把新增行吸收进源（源自此有自己的 Energy 行）→ 实例同时显示自己的新增行（真值）+ 源行（0）。修=BackpackScreen.prefab YAML 摘除：23 个本地对象文档 + 5 条行列表覆写（数组整体回落源默认）+ 1 条加对象条目；保留 tagContainer 加对象条目/宿主加组件/悬空 removed 残留（见④）。
**YAML 手术配方（复用流程）**：编辑器脚本层级 dump 取证全部 lid（GO/RT/组件）→ `rg --no-ignore` 词边界全引用闭包扫描 → Node 脚本删行（备份先行+每步断言+删后零残留检查，断言不过不落盘）→ refresh 重导入查 0 错 → 编辑器侧结构复验。
**嵌套实例 YAML 形态（本引擎实测）**：prefab 资产内嵌套实例文档头=`--- !u!1001 &<lid>`（Prefab 类，**不是场景里的 1003**——rg "^--- !u!1003" 零命中勿误判无实例）；`m_AddedGameObjects` 条目按新增对象的 **RectTransform lid** 登记（addedObject，非 GO lid——按 GO lid 扫登记会漏）；加组件覆写序列化为**完整本地组件文档**（字段引用实例对象走本地 remap lid）由 m_AddedComponents 登记；`AssetDatabase.TryGetGUIDAndLocalFileIdentifier` 对实例对象返回**外层文件 guid+本地 remap lid**（不是源侧 lid——源侧 lid 一律读源文件 doc 锚点验证）。

**③手牌/卡牌详情二次打开 MissingReferenceException**：自含化烘焙把 skillViewPrefab 模板（嵌套 Skill 实例）烘进 **skillsPanel 子级**，而 RefreshSkillsPanel 先清空 skillsPanel 全部子级再 Instantiate 模板——Destroy 延迟到帧末使第一次 Init 成功、**缓存复用的实例第二次 Init 必炸**（战斗手牌详情必现、背包连点第二张卡潜伏同雷）。修=skillViewPrefab 改直引 **Skill.prefab 资产本体**（同组件 tagChipPrefab 引用先例；源 CardDetailPanel+BackpackScreen 宿主加组件两文件各一行）——资产永不被运行时销毁，清空循环永远碰不到它；源内遗留的几个 Skill 实例变成无害死重（首次刷新即被清）。**通则：凡「清空容器再 Instantiate 模板」模式，模板引用一律指 prefab 资产本体，不得指容器内实例对象。**

**④涉局期文件操作分级（用户 Play 中报障时）**：prefab/资产 YAML 的磁盘修改**安全**（重导入不杀 Play、池化实例=内存克隆不受影响；修复重启 Play 后才对新实例生效）；**.cs 改动危险**（编辑器焦点触发重编译会杀/冻结运行时会话，代码类修复等退出 Play）；exec_editor_script（自动退 Play）/exec_runtime_script（自动恢复暂停）均不可用——涉局取证与修复唯一安全路径=纯文件操作（rg/read_file/replace/Node 脚本），refresh 终验推迟到用户退出 Play。

**⑤遗留认知（勿当 bug 修）**：背包主详情实例仍挂决策六十一前的「加组件覆写」本地 UnitDetailPanel（与源内烘焙的重复、静默死重：无 Init 恒 _lastRaw 空，仅多挂一次同参点击监听）+实例 `m_RemovedGameObjects` 悬空条目（目标 fileID 在源内已不存在，加载即忽略）——均无害保留。

## §137 exec_editor_script 桥三坑：中文面值必炸 / GetField-by-name 连续 NRE / 并行会话内存接线未落盘（2026-10-10 箭雨接入批实证）

**①脚本源码含中文字符串字面量必炸**：GetField("动作片播放速度") 类调用经桥传输后恒 null → 链式 `.GetValue` 直接 NRE。规避=字段定位走「GetFields 枚举+类型签名过滤」（VideoClip/float/Vector2 消歧，double_shot 的 1.29/1.002/(0.054,-0.01) 值型可互证）或码位 dump 后以 `\uXXXX` 拼装（码位取自运行时观测勿凭记忆——2026-10-01 规则）；中文出现在**输出侧**（打印 f.Name）安全无碍。

**②GetField-by-name 连 ASCII 字面量也炸（根因未定案勿再押）**："totalTime"/"clips" 两脚本 NRE、判空守卫齐全仍炸（同会话 GetField(so,"data") 又正常——成功/失败分界不在字面量种类）；SerializedObject.FindProperty/FindPropertyRelative 与 GetFields 枚举两路径同批全过。**时轮/资产写值正解二选一**：A=YAML 手术（时轮资产字段全 ASCII：totalTime/clips/trackType(int 枚举)/startTime/endTime/cueName——replace 定点六处+refresh 重导入+域重载 FindProperty 终验，2026-10-10 一次成）；B=SerializedProperty。反射 GetField-by-name 路径在 SkillTimelineAsset 上勿再用。

**③并行会话内存接线未落盘**：运行时反射读到 SkillData.动作视频已接线、但磁盘 YAML 与 git status 均无——并行会话编辑器脚本 SetDirty 后未 SaveAssets（域重载扛得过、**编辑器重启即丢**）。发现态三不一致判据=「运行时有值 / 磁盘无引用 / 资产不在 git modified」；修法=load→SetDirty→SaveAssets 纯 flush 脚本（零字段访问=零桥雷）+磁盘 grep 验证；真值口径=运行时解析路径（meta 侧 guid 密文勿用文本比对，资产侧 guid 明文可 grep）。

## §138 动作片稳定化批五坑：钉位 by construction 判据 / 质心锚相位偏置 / NCC 反馈门 / 填幕采样 / 画布异高缩放补偿公式（2026-10-11 凯亚霜袭动作片接入批实证）

**①「稳定化是否达标」的判据=钉位 by construction，外观后验只作旁证**：探针口径恒定即钉位恒定——被钉物理点在探针坐标里逐帧恒等是构造性事实（v3 全片 124 帧零丢失）；NCC/外观模板对 f0 的位移残差只在姿态≈f0 时可测（plateau 姿态分 0.14-0.2=不可测≠钉错），低分帧残差是模板偏差非位置误差。v2 被否三病灶=只平 x（y 从未抵消）+整数量化+smoothstep 形状先验替实测（收腿段人为滑脚）——「钉死」语义下三者全违规，实测 stab2 脚位 x spread 270px / y spread 66px。

**②追踪锚=团整数左下角，勿用质心/条带精化**：质心随团内容变化产生相位偏置——待机双脚并拢段 vs 弓步单脚段质心语义漂 8-12px（f98-99 NCC 高分 0.85 仍残 11-12px 实锤）；v3.5 条带/中位数精化版把斜靴条带读偏 6-13px、y 相位直接烧掉。团宽≥20px 过滤排剑尖/披风碎片（12-16px 瞬态物）。

**③NCC 残差反馈必须高分门**：0.35/0.5 门把运动模糊帧的任意峰回灌=注入真误差（两轮 pass2 均值 5.25→6.2/7.6 均劣于 pass1 的 1.6-2.4 实证）；0.6 高分门单遍只收高置信帧（f98-99 落地段 12px 真错位实修）。落地/踮跟帧探针暗色底沿≠真踩地点=物理模糊区，高分 NCC 是该区唯一可信修正源。

**④画布四向填幕=采样真背景绿中位数**：行均值延伸会因顶缘发色行把顶 pad 填出暗条（content bbox 顶到画布缘 T=0 假告警+keyed alpha 恒实体）——采样纯绿区（左缘列中位数）一次修复。

**⑤缩放补偿公式画布异高必须归一**：SkillConfig tooltip 的裸像素比（idle 主体高/动作片主体高，安柏 554/430=1.29）只在两片**画布同高**（安柏 768/768）时成立；竖幅 idle 循环片（768×1086，R3b 配方后新角色全为此形态）+宽幅动作片（1520×816）必须用 (idle主体/idle画布高)÷(动作片主体/动作片画布高)——凯亚 =(1058/1086)/(426/816)=1.866（裸比 2.47 会大 33%）。位置偏移对齐基准=「钉死脚跟角」对 idle 片右脚角（bbox 中心被剑/披风偏置 3-8px）；播放速度=片长铺满 totalTime（1.5417/1.54≈1.001）。全案工具链与配方=gic-paperdoll skill 稳定化节。

## §139 动作片朝左镜像换侧：位置偏移 x 未乘朝向 sign / 回待机随机相位跳变（2026-10-11 凯亚霜袭向左刺报障+回切拍板 A；用户实机验证通过）

**①位置偏移 x 分量必须随朝向 sign**：宽幅动作片画布内主体常不居中（凯亚稳定化画布主体偏画布中心左侧 301px），PlayActionVideo 的 localScale.x 翻负镜像沿**画布中心轴**翻转→主体偏置换侧，位置偏移（本质=把画布内偏置主体拉回单位锚点的补偿）方向必须同步翻转——旧版 x 无符号恒加正向，朝左刺时主体偏右 2×0.301/1.52×3.82≈**1.4 格**（用户报障「向右多移了 1 格」，暂停态纯文件推演定位：镜像换侧×偏移未翻转）。安柏画布主体近居中（偏 57px≈0.2 格）从未暴露——**画布居中的素材是校准机件的假阴性温床**（同族：竖幅 idle 片主体严格居中故待机朝左无恙）。修=UnitView.PlayActionVideo `位置偏移.x` 乘 `sign`（y 竖直无镜像不动）；通则=**位置偏移是画布几何补偿，凡链路上有镜像类变换（scale 翻负）时须核对补偿向量哪些分量要跟随翻转**。

**②回待机固定 t=0 起播（用户拍板 A）**：SwitchToIdleLoop 旧版随机相位起播（B-S3 多枚错开语义）在「动作片收势→待机」瞬间可见姿态跳变（收势站立态 vs 待机随机帧）；拍板 A=回切固定 t=0（姿态衔接可预测、多枚同款回切后相位由循环时间自然分岔不叠加），建场相位仍随机（Create 处错开保留）。两路共用（动作片播完 OnActionVideoFinished+移动循环态结束 SetMoveAnimation(false)）统一生效。

## §140 惯性化双切换竞速甩鞭：回待机后随机小动作零帧抢切（2026-10-11 游戏内派蒙「长拖反应播完抽搐」帧级探针实锤；EditorApplication.update 只读探针取证法）

**症状**：长时间拖拽派蒙松手→触发生气/害羞反应→动作播完后「抽搐一下」（一直存在的 bug）。

**根因链（帧级探针实锤）**：拖拽期间随机小动作计时器早已过期→反应播完切回待机的**下一帧**随机小动作立即抢切（Show_4）→连续双切换竞速。第一次惯性化捕获刚起表，第二次捕获在 1 帧后重新捕获——**输出流的 prev/curr 差恰好含第一次切换的瞬态姿态差（围巾骨 13.7°/8.3ms≈1649°/s，≈v0 钳制上限 30rad/s）**，v0 爆表进五次多项式→围巾/披风骨群甩出再弹回（随后帧 Δ=12.5°/7.3°/5.5°）=可见抽搐。排除项：帧耗时全帧干净（无掉帧）、补烘在 2s 宽限外（rebakeΔ=28s 前）、表情 morph 渐变复位、clip 尾速度甩鞭否证（克隆采样模拟：Anger 尾速 120°/s 但对 idle 首帧偏移≈0°，甩出仅 +2.9°）。**「一直只在长拖后出现」的特异性**：只有长拖+反应把计时器拖过期，普通待机期计时器到期时上一窗口早已结束、输出流静止（v0 只吃 clip 自身速度 50-200°/s 无害）。

**修法（2026-10-11 拍板「A，但不刷新，而是加一个 3 秒保护」）**：PetBehaviorController 新增 `回待机保护秒`（idleProtectSec=3，Inspector 可调）——单次动作/拖拽反应播完切回待机时起表（oneShotFrame 与 physicsEndFrame 两处回待机点），保护期内随机小动作不触发；原计时器不重置（保护过后到期即照常播）。坐定/掉落期本就压制随机动作无需处理。

**取证方法论（可复用）**：①曲线 API 取空时（Tuanjie 上 AnimationUtility.GetCurveBindings 对 legacy clip 返回零绑定）改走**同帧克隆采样法**——未激活 holder 下 Instantiate 模型节点（Awake 不跑、渲染不可见）→`clip.SampleAnimation(clone, t)` 逐帧采样→读完同帧 Destroy，全程同步零泄漏不碰活体；②帧级探针=exec_runtime_script 内注册 `EditorApplication.update` 只读委托（Task 轮询等窗口）逐帧记录：swapper._lastPlayedName 切换/惯性化捕获参数（_rotX0/_rotV0 反射）/全骨骼 localRotation 帧间最大跳变（抽搐直接显形为单帧 Δ 尖峰）/deltaTime/PetDiag.LastSkinRebake——把「抽搐时刻」精确对齐到捕获参数炸了还是帧卡了还是烘了；**探针期间用户当场复现一次即可**（探针自动在「反应→待机」序列后 5s 收尾）。

**【勘正 2026-10-11 同日深夜】本节竞速只是次级放大器**：3s 保护落地后用户复测抽搐仍在（害羞路径）——主根因=惯性化**陈旧系数幽灵旋转**（§141），竞速只是把幽灵跳变喂进下一次捕获的 v0 放大成甩鞭。两修各自成立、互为补全。

## §141 惯性化捕获陈旧系数：双通道独立激活、输出层全求值——未激活通道残留上一次捕获的系数=幽灵旋转跳变（2026-10-11 害羞路径「播完抽搐」探针 v3 实锤；§140 抽搐案的真根因）

**机制**：`PetInertializer.captureWinCoef` 每骨两个独立激活通道——位置偏移>1e-6 写 `_posX0/_posV0/_offsetDirs`、旋转偏移>1e-4 写 `_rotX0/_rotV0/_rotTf/_rotAxes`，任一激活即 `_active[i]=true`；而输出层对 active 骨**两通道都求值**（`offP=QuinticDecay(_posX0…)`、`offR=QuinticDecay(_rotX0…)`→`AngleAxis(offR,_rotAxes)·target`）。**某通道本次未激活时其系数数组不被写=保留上一次捕获的旧值**——输出层拿旧系数求值：`AngleAxis(旧x0,旧轴)·新target` = 绕旧轴的幽灵旋转，跳变幅度=旧 x0，再按新窗口衰减回来。

**触发组合（比想象中常见得多）**：新旧姿势在该骨上**旋转几乎一致（<0.006°）但位置有差（>1μm——位置阈值形同虚设）**→ 位置激活+旋转陈旧。实锤：Shy01AS 播完→Standby 捕获时躯干链 Bip001/Spine/Spine1/Neck 全挂上一捕获（Drag01→Shy）遗留的 10.9/23.4/33.8/22.3°（探针系数数组新旧对比通道直证）——分段剪辑 Shy 的结尾姿势与 Standby 首帧**躯干旋转几乎一致**（都回中性基姿）而位置有差 → **每次播完必抽、与拖拽等级无关**。§140 探针的 Anger→Standby 围巾骨 14.5° 单帧跳变+下游 1649°/s 同源（当时未解的谜团就此闭合）。

**修法（已落地，编译 0 错）**：捕获时通道未激活则显式清零该通道——位置 else 清 `_posX0/_posV0`、旋转 else 清 `_rotX0/_rotV0`，`QuinticDecay(0,0,tf,t)≡0` 幽灵消失；已激活通道照常。**v0 必须一起清**：x0=0 而 v0≠0 时多项式 x'(0)=v0 仍产生虚假偏移行程（auto-narrow 对 x0=0 不触发）。

**通则**：**多通道系数数组复用型代码，「本次未激活」必须显式清零/失效该通道——数组残留旧值 + 输出层无条件求值 = 跨捕获状态泄漏**。帧级探针的「系数数组逐捕获快照对比」通道是这类 bug 的直证手段（值跨捕获不变+active=陈旧铁证）。

## §142 UGUI pointer up 先派发 click 后派发 endDrag：拖拽尾巴点击吞不全——时间戳设在 OnEndDrag 永远护不到当帧，会话旗才是可靠防线（2026-10-11 手牌「打出区再拖被误判单点弹详情」报障实锤）

**症状**：升命卡拖入出牌区（EnterUpgradePending 待确认态）→ 点完成选择前再拖悬浮卡、仍在出牌区松手（regrab 挪位）→ 被误判单点弹出卡片详情。同根因姊妹漏洞：regrab 拖回手牌区反悔（ExitAiming 无收详情调用）、手牌区内拖卡换位（DropHandCardIntoHand 同样不收）——凡 lifted 拖拽松手，尾巴点击全会漏进 OnHandCardClicked 开详情。

**根因（源码级）**：`StandaloneInputModule.ProcessPointerUp`（本机 PackageCache com.unity.ugui@1.0.0）——pointerClick（L415）先于 endDragHandler（L429）派发，ReleaseMouse 通道同序（L192→L205）。即松手瞬间 `OnHandCardClicked` 先跑、`OnHandCardEndDrag` 后跑——吞尾巴点击的 `_handSuppressClickUntil` 时间戳在 OnEndDrag 里才设置，**永远护不到本帧这次点击**（只能吞 0.3s 内的下一次点击）。首打不显症状纯属侥幸：click 弹出详情后同帧 EnterUpgradePending/EnterDeployAim 内部 `CloseHandCardDetail()` 又把它关掉=开而不可见；regrab 挪位路径无任何收详情调用 → 详情留在屏上。§103 技能键当年靠 `_dragAiming` 会话旗修好，手牌这里只抄了时间戳没抄旗，故而翻车。

**修法（已落地，编译 0 错）**：`OnHandCardClicked` 前置 `_handDrag != null` 会话旗吞点击——click 派发时会话尚未被 OnEndDrag 清空，旗=唯一可靠防线（时间戳保留作历史兜底=双保险）；regrab 抓起悬浮卡补收详情+技能详情弹窗（对齐 LiftHandCard「拖起即收」）。

**通则**：**「拖拽手势的松手尾巴点击」防线必须用「进行中会话」旗，勿只靠时间戳——UGUI 的 pointerClick 派发在 endDrag 之前，OnEndDrag 里写的任何防御都晚于当帧点击执行**。卡跟手拖拽（指针恒在卡上、pointerClick 按下时捕获）松手必产尾巴点击；凡「拖拽 X 松手又弹 Y 面板」类症状先查此顺序勿先怀疑手势仲裁。取证路径：直接读 `Library/PackageCache/com.unity.ugui@*/Runtime/EventSystem/InputModules/StandaloneInputModule.cs` 核派发序，勿凭直觉猜事件顺序（本条两次翻车均源于此直觉）。

## §143 手机端进大厅背景视频先黑后播：Preload 只读资产不碰解码器——Splash 期解码预热（2026-10-11 方案 A；决策四十五同根因在大厅侧的复刻）

**症状**：手机端进大厅背景视频黑屏 0.3~1s 后才正常播放；桌面无感。

**根因**：AssetCache.Preload 只把 VideoClip 资产读进内存，**预热不了解码器**（决策四十五已实锤的机制）；MainHallScreen.UpdateVideoBackground 立即隐藏静态图渲染器+激活视频物体，回调里 EnsureVideoRT 新建黑 RT→Play()（场景 VideoPlayer 配 WaitForFirstFrame=1），首帧解码落 RT 前恒黑——Windows WMF ~100-300ms 不可见，Android MediaCodec 0.3~1s+ 可见。战斗立牌首开黑屏同根因，但 PrewarmActionClips 修复此前只覆盖战斗单位。

**修法（方案 A，照抄 PrewarmClipRoutine 模式）**：①SplashScreen.PrewarmHallBackgroundVideo 协程——等 IsCached→LoadAsync 取 clip（缓存命中=同步回调，Release 配对归还）→临时 VideoPlayer Prepare→Play 判 **frame≥1**（比固定等两帧稳 Android）→首帧渲入 RT→HallBackgroundPrewarm.Deposit 静态槽跨场景交接；②MainHallScreen.EnsureVideoRT(+address 参数) TakeIfMatch 认领——首帧已在 RT 里，开播前 quad 即有画面；地址/尺寸不符当场销毁陈旧零泄漏；③全程超时兜底回落「现建 RT」旧行为=预热失败零回归。手机端存档初始帧率 60 同批拍板（SaveSettings.frameRate 初始化器 isMobilePlatform?60:165，桌面 165 不变）。

**陷阱**：①协程被 StopAllCoroutines（跳过 Splash）/场景卸载杀时 **finally 不可靠**——未移交 RT+LoadAsync 引用计数必须 MonoBehaviour.OnDestroy 兜底清理（ScreenBase.OnDestroy 是 protected virtual，override 须 base.OnDestroy()）；②已知边界：战斗→返回大厅的再进路径仍是旧行为（现建 RT+解码，被转场淡入部分盖住）——手机上若可感再加「大厅 OnDestroy 时 RT 归还静态槽」约 6 行复用末帧。

## §144 手机端大厅背景糊：VideoClipImporter Android 平台转码降尺寸（2026-10-11 现场取证实锤）

**症状**：手机端大厅背景明显糊；编辑器切 Android 目标同样糊；PC 一直清晰。

**取证（运行态探针一发定位）**：`clip dims=800x500`、`RT=800x500`——磁盘文件明明 3200×2000。**判据：「运行时 clip.width ≠ 磁盘文件分辨率」=导入器转码在搞鬼**——排障先读活体 VideoPlayer.clip.width/targetTexture 尺寸，勿先怀疑解码器/URP/RT/预热链。

**根因**：mp4 .meta 的 VideoClipImporter `targetSettings` 平台键 **7（Android）enableTranscoding=1+resizeFormat=2**——3200×2000 被导入转码成 800×500（1/4 边长）；PC 平台无条目=导入原始。手机包与 Android 目标编辑器都吃到 800×500，再双线性拉伸 4×4 铺屏=糊。

**修法**：两 meta enableTranscoding 1→0（Android/PC 统一原始 3200×2000）；其余 mp4 全库扫描无 targetSettings=干净（战斗片校准链零影响）。**资产纪律：大分辨率视频素材勿开 Unity 导入转码**——源已是 H.264 时转码只会重压缩+隐式降质；确需移动端减载走显式方案（同分辨率重编码 30fps 落 L5.1/HEVC，或 SkillConfig.手机端动作视频 式显式变体+校准三值共存），勿用导入器隐式降尺寸。

**工具坑**：①rg 扫 .asset 转义字段名（`"\u624B\u673A…"`）**必须 -F 固定字符串**——`\uXXXX` 进正则会被解析回汉字导致漏扫；②Tuanjie .meta 的 guid 行是密文（文本反查零命中≠引用不存在，判定走 AssetDatabase.GUIDToAssetPath）；③targetSettings 文本直编安全。

**遗留观察（勿当 bug 修）**：转码关闭后手机直接解 L5.2 原流（3200×2000@60 AVC）——设备若解不动（无画面/卡顿），正解=同分辨率重编码 60→30fps（等级落 L5.1，中端机硬解全覆盖）或转 HEVC，**勿回开导入转码**。

## §145 PC 导出 8 条 CS0103/CS0246：#if 守护段裸符号缺 using——编辑器域 refresh 恒 0 错，仅 Player 构建暴露（2026-10-11；2026-10-09 gic-rts 同族坑本仓坐实）

**症状**：PC 导出失败——PetLocalCommands.cs/PetProcessLauncher.cs 共 8 条 CS0103/CS0246（Process/ProcessStartInfo/Path 不存在）→ "Failed to compile player scripts" → Addressables content build failure → Build Failed。

**根因**：两文件的裸 `Process`/`ProcessStartInfo`/`Path` 全在 `#if UNITY_STANDALONE_WIN && !UNITY_EDITOR` 守护段内——**编辑器域永不编译该段故 refresh 恒 0 错**；Android 构建同样不编译（STANDALONE_WIN=false）故 APK 一直正常——只有 Windows Player 构建编译这段，故长期潜伏。using 疑似 2026-09-19 文件头模板清理批按编辑器域口径误删（#if 豁免审查漏了这两文件）。**gic-rts 仓为克隆产物同缺陷仍在——恢复 RTS 开发时须同步补两 using**。

**修法**：两文件补 `using System.Diagnostics;`（PetLocalCommands 另需 `System.IO`——Path 裸引用；PetProcessLauncher 的 Path 是全限定无需）。

**验证法（同链忠实复现）**：GUI 编辑器**静态**调 `AddressableAssetSettings.BuildPlayerContent(out result)`（静态方法勿实例调用；GUI 下 DefaultObject.Settings 正常，批处理模式才需反射填坑）——修复后 11.5s 全绿 1314 locations，与用户导出失败同一条链（AddressablesPlayerBuildProcessor.PrepareForBuild 前置钩子即触发 Player 脚本编译）。

**防护扫描法**：rg 扫带 `#if (UNITY_STANDALONE_WIN|!UNITY_EDITOR|UNITY_ANDROID)` 守护段的运行时文件 × 裸 IO/Diagnostics 符号（`(?<![\w.])X[.(]`）× 全文件无对应 using；命中须人工核（kernel32 P/Invoke 别名/全限定调用/注释=三类误报先例）。**编译报错清单一次编译遍即全集**，可作权威判据。

**通则**：**编辑器域编译 0 错 ≠ Player 变体可编译；using 清理/审计凡涉 #if 守护段文件必须按 Player 变体口径复核**；「导出失败但编辑器全绿」先查守护段裸符号。

## §146 URP Linear 管线 UI 半透明感知浓度≈设计值×0.46：alpha 线性域混合再 sRGB 编码——复刻网页观感须 gamma 补偿（2026-10-11 BoxShadow 渲染探针实锤）

**症状**：BoxShadow 多份顶点复制设计合成浓度 0.153，渲染后像素实测仅 0.075——一切「设计 alpha vs 屏幕观感」对不上的 UI 半透明调参都可能中此坑。

**根因**：URP Linear 色彩空间下 UGUI 的 alpha 混合发生**在线性域**、结果再经 sRGB 编码输出——黑影致暗 a 在屏幕上的感知值 ≈ `1-(1-a)^0.4545`（近似减半）。网页 CSS 在 gamma 域混合无此衰减，故「按网页参数抄浓度」必偏淡一半。

**修法**：目标感知浓度 m 换算回线性域 `a = 1-(1-m)^2.2` 再设置（BoxShadow 的 Gamma=2.7 常数即此补偿；浓度语义=阴影颜色.a=屏幕感知峰值，Inspector 所见即所得）。

**取证与纪律**：编辑模式 RT 渲染探针+PIL 曲线（2048×1024 白底/灰底双验）——0.153 设计→0.075 实测与公式预测逐位吻合；**UI 透明浓度调参一律像素实测校准，勿按设计值目估**；渲染探针法（临时场景+WorldSpace Canvas+正交相机 Camera.Render→RT→ReadPixels→PIL）可复用于任何 UI 表现量化验收。

## §147 AssetDatabase.CreateAsset 全灭「Unable to import」＝悬空 StartAssetEditing 计数器卡死会话——批量块内 API 抛异常无 finally 收尾即全局楔死（2026-10-11 SkillTag 建表批实证）

**症状链**：①`LocalizationEditorSettings.CreateStringTableCollection` 首建在 `StartAssetEditing` 块内 `CreateAsset`（SharedTableData）抛异常（「Creating asset failed」+「Unable to import newly created asset」，项目类/包类全中——非 Localization 特有，任何 CreateAsset 同炸）；②坏状态上再调 `StopAssetEditing` 刷延后导入队列→内部**陈旧 temp→target 搬移**（目标已被外部删除）逐个弹「Moving file failed」模态框堵主线程（unity_dialog 只能逐框点，无尽头）。

**根因**：包源码 `CreateCollection` 的 `StartAssetEditing()`（L377）与 `StopAssetEditing()`（L423）之间无 try/finally——**异常路径跳过 Stop→悬空批量状态**：此后本会话一切 AssetDatabase 导入走延后队列、CreateAsset 即时导入全部失败；且延后队列里的 temp 搬移在下次 Stop/flush 时才集中爆雷。

**修法与恢复**：①唯一可靠恢复=**杀编辑器进程重启**（WMI 验 CommandLine 含 `Editor\Tuanjie.exe -projectpath` 择 PID；重启后队列清空、CreateAsset 复活——探针实证）；②建表续命配方=**try/finally 兜底**（CreateCollection 调用 finally 里显式 `StopAssetEditing` 规范化计数器；成功路径它自闭环、finally 多余的 Stop 只报无害错「invoked without a call to StartAssetEditing」）；③重建半成品=先删磁盘残留（SharedData.asset+meta）**并 refresh 同步编辑器认知**再重试（外部删除不 refresh=编辑器仍认为资产存在，CreateAsset 二连炸）。

**纪律**：凡 `StartAssetEditing` 包内 API 可能抛异常的调用（CreateCollection/CreateAsset 批量等），必须 try/finally 显式收尾；会话内 CreateAsset 突然全灭先查悬空计数器（此前是否有批量块异常未收尾），勿在坏状态上叠操作；**勿外部删目标目录再触发队列 flush**（连环炸框即此）。新建本地化表集合全流程（API 重载/枚举对齐/CSV）=gic-localization skill「新建表集合」节。

## §148 背包标签对位线首开停行尾：激活期「初始选中」自选在 OnShow 前遗留滑线协程，对位 snap 不杀在途协程被逐帧回写覆盖（2026-10-11 报障「首次进背包，选择线在最后一个，实际初始选中第一个」全链实证）

**症状**：打开背包，内容与选中视觉=角色页（第一个）正确，标签对位线却停在行尾（货币/任务位）；点任一标签后恢复。首开/每次开都复现。

**根因链（双缺陷合谋）**：①**prefab 数据**——BackpackScreen.prefab 两个标签钮（货币 tab6、任务 tab7，恰为最后两个）SelectButton「初始选中」误存 1：预热泵在 Splash 期**实例化后激活两帧**（§38 渲栏态预热窗口），未选中者 OnEnable 自我选中→OnBackpackCategoryChangedEvent→`SetCategory(tab, isInit:false)`→**SlideSelectLineTo 启动 0.2s 滑线协程**；预热瀑布里任务后选把货币顶掉，标签行布局也在该窗口内跑完。首开 OnEnable 瀑布里货币（已被顶掉）再自选，其滑线协程捕获的正是**布局后的行尾真位**——协程在 OnShow 之后仍在跑。②**代码**——OnShow 的 `SnapSelectLineTo` 对位后**不取消 `_lineCoroutine`**：滑线协程每帧 `SetLineWorldX` 回写，把刚对好的位逐帧拖回行尾。附注：标签行=HorizontalLayoutGroup+ContentSizeFitter 排布、按钮 authored 全 (0,0) 堆在容器锚点——冷打开（预热未跑）路径下 OnShow 早于首帧布局，对位会读到位行中点，须强制布局。

**修法**：①两个「初始选中」归 0（YAML 直改，值级零重序列化；源 InventoryCategoryButton.prefab 本就 0 未动）——初始选中权归 OnShow `SetCategory(isInit:true)`+SyncEvent 单源，管理态按钮不得留激活自选位；②`SnapSelectLineTo` 前置取消 `_lineCoroutine`+`LayoutRebuilder.ForceRebuildLayoutImmediate(tabContainer)`（§128 同款），对位成为权威写。

**纪律**：**snap 型对位/复位写入必须先取消同目标的在途动画协程**——协程逐帧回写会在 snap 之后覆盖它，且其捕获的终点在 snap 时已成陈旧意图；「选中态由 Screen 单源管理」的按钮组，prefab 严禁残留「初始选中=1」——它在每次激活的 OnEnable 瀑布里自选并触发全链事件（预热窗口与首开瀑布都吃到，池化 `_selected` 跨开关存活使每次开屏的「最后自选者」不同、症状位漂移）。


## §149 3D 顶点波 shader 复用到 UI 的相位坑 + UI 深度测试范式 + 组件动画协程非播放态守卫（2026-10-13 房间地图预览升级批实证）

**症状**：战斗水面 shader（GIC/Battle/WaterFlow，顶点 sin 波+波峰高光项）复用到房间预览 UI 的 RawImage 后，水面每格四角出现固定亮度斑块。

**根因**：①shader 波相位取自**顶点世界坐标**（`worldPos.x/z` 参与 sin）——UI 顶点坐标=像素级大数（数百~数千），`sin(像素级大数)` 逐顶点=随机相位且空间相位主导、随时间近似冻结 → 每格四角亮度梯度恒定=斑块。0.02 幅度的顶点位移在 UI 上≈0.03px 不可见（无害）。②shader 缺省 `ZTest LEqual` 在 UI 画布上有深度不确定性——本项目自定义 UI shader 范式=**`ZTest [unity_GUIZTestMode]`**（DeckRowHighlight 先例）：非渲染上下文该宏=LEqual（与缺省一致=3D 侧零变化）、overlay=Always。

**修法**：①3D 波/高光 shader 上 UI：关波峰高光项（`_Highlight=0`），保留纯 UV 流动（UV 滚动相位与空间坐标无关，UI 安全）；②自定义 shader 上 UI 一律补 `ZTest [unity_GUIZTestMode]`（BattleWaterFlow.shader 已补，变体编译验证过、战斗水面零变化）；③`MonoBehaviour.StartCoroutine` 非播放态炸——动画入口加 `Application.isPlaying` 守卫（编辑器冒烟/工具调用回落满尺寸终态，本批 StartWave 同款）。

**同批附带通则**：①「运行时改写锚点的组件」须在 Awake 一次性捕获序列化原锚点（FitSquareAspect 会把标记层锚点改写为居中方形，事后不可再取）；②方形适配类组件按「预留区可用高宽」取边，勿取整面板短边——旧实现取整面板短边导致方形顶部 53px 顶进「地图名」标题条（隐性重叠 bug，随本批修复）；③`LoadPrefabContents→改值→SaveAsPrefabAsset` 的纯值写入 diff 干净（本批 12 行），不触发整份重序列化（对比 SerializedObject+SaveAssets 路径的 §Prefab 重序列化教训）。

## §150 Android 局域网取址陷阱：Dns.GetHostEntry 不可靠——NetworkInterface 枚举法 + 蜂窝/热点双网络排除（2026-10-13 LAN 双真机复测实锤）

**症状**（MyNetworkDiscovery 单播扫描架构下）：手机开热点+流量、笔记本连热点——**手机建房笔记本能搜到，笔记本建房手机搜不到**（方向不对称）。主链联机正常（手机建房笔记本加入可正常对战=STA↔AP 单播双向通）。

**根因**：房间发现=客户端对本机网段逐 IP 单播发请求（1~254）——本机 IP 列表来自 `Dns.GetHostEntry(Dns.GetHostName())`，**该 API 在 Android 上不可靠**：常只回 127.0.0.1、或只回蜂窝内网 IP（10.x）、或直接抛 SocketException。手机（热点+蜂窝双网络）上取址失败 → 兜底 127.0.0.1 → 扫描协程早退零请求发出（或扫蜂窝网段）→ 笔记本收不到任何发现请求 → 手机列表恒空。Windows 侧 Dns 法正常（单网卡）→ 反向无恙。**同源受害面**：`GetLocalIPAddress()`（建房后 UI 显示给玩家抄 IP）在手机上也会显示蜂窝 IP=别人照抄连不上。

**修法**（MyNetworkDiscovery.GetAllLocalIPs 重写，2026-10-13）：`System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()` 枚举——`OperationalStatus.Up`+IPv4+非回环；**排除蜂窝/VPN/虚拟网卡**（接口名与描述小写匹配：`rmnet/ccmni/clat/tun/ppp/dummy/vmware/wsl/vethernet/hyper/virtualbox/bluetooth`——Windows 系统无此类名零影响；Android 热点接口 ap0/swlan0/wlan1 与 STA wlan0 天然保留）；三级回落=局域网候选→全量非回环→Dns 法→127.0.0.1（保旧契约非空列表）。`GetLocalIPAddress()` 改为复用同源（单 IP 显示不再独立取址）。

**通则**：①Android 上一切「取本机 IP/枚举网段」需求禁用 `Dns.GetHostEntry`，一律 NetworkInterface 枚举法（跨平台同源，Windows 也更净——顺带滤掉 VMware/WSL 虚拟网段）；②多网络设备（蜂窝+热点/Wi-Fi）扫描类逻辑必须排除蜂窝网段——逐 IP 扫蜂窝段既无效又打计费流量；③「方向不对称」的 LAN 症状先查两端的取址/出口差异（AP 侧收单播恒通、STA 侧发请求的源与目标网段才是变量）——本例手机是 AP（自家网络收发恒通）+笔记本是 STA（单网卡正常），坏的是**手机作为客户端时的请求目标网段**；④Mirror NetworkDiscovery 的 MulticastLock 只修「服务器收广播请求」（ServerListenAsync 内 acquire），与单播扫描/回应接收无关——诊断广播接收问题时先分清单播/广播链路再对号。

**第二层根因补遗（2026-10-13 同日二轮复测实证）**：取址修复重打 APK 后反向**仍不通**——叠加根因=**Windows 防火墙 Public profile**：①手机热点在笔记本被 Windows 判 **Public**（新网络默认类别，`Get-NetConnectionProfile` 实证）；②Tuanjie 编辑器入站规则=Domain/Private Allow + **Public Block**（当年防火墙弹窗只放行了专用网络）→ 手机的主动入站发现请求（UDP 47777）整包被丢。**正向无恙的解释**：笔记本作为查找方只做出站请求+收「有状态回应」（防火墙自动放行回复流），从不接收主动入站——症状完全不对称。修法（UAC 提权，PowerShell `Set-NetFirewallRule`/`Set-NetConnectionProfile`）：**a.编辑器 Public Block→Allow（持久层=主修复，规则落注册表）**；b.热点类别→Private（**非持久层**——Windows 按网络档案记类别，同 SSID 重连一般记住；安卓热点 MAC 随机化可能被当新网络回落 Public——a 规则在 Public 下照样放行，a 兜底 b）。**通则补遗**：⑤「LAN 方向不对称」排查清单两端各一项：客户端侧=取址/出口（§150 主体），**服务器侧=接收防火墙（Public profile 重灾区——新连网络默认 Public，程序规则常只有 Private Allow）**；⑥防火墙修的是开发机——**发布版玩家侧同症状靠安装器**：exe 首跑弹防火窗、点取消=建房不可被发现（玩家侧复现且无法远程修），成熟做法=安装器静默 `netsh advfirewall` 加规则或 README 显著提示（挂 docs/11 发布批）。

## §151 LAN 第三批：host 自毁发现服务 + kcp 握手单向丢失 + 加入零反馈（2026-10-13 三轮复测，取证实锤链）

症状（手机开流量+热点、笔记本连热点）：①笔记本扫不到手机房间；②手机点加入「秒退」。**日志定位先决条件**：运行中编辑器带自定义 `-logFile Logs\gic-relaunch-*.log`（`%LOCALAPPDATA%\Tuanjie\Editor\Editor.log` 停在编辑器启动前一分钟≠没在跑——先 `Get-CimInstance Win32_Process` 拿 CommandLine 找真实日志路径，再谈取证）。

**根因 ①（结构性，双端同代码但手机暴露）**：`MyNetworkManager.OnStartClient` 里 `discovery.StartDiscovering()`——StartHost 时 OnStartClient 在 OnStartServer **之后**触发（本地客户端），而 StartDiscovering 内的 `StartDiscovery()→StopDiscovery()→Shutdown()` 会把 OnStartServer 刚绑定的 47777 发现服务端套接字**关掉**。此前全靠 CoopScreen.WaitForHostStart 0.5s 后二次 StartBroadcast「复活」——笔记本侧侥幸复活成功（响应发现请求日志在），手机侧复活链路脆弱时=**房间建起来但发现服务死亡，外部全搜不到且零日志**。日志侧证：host 自扫描「发送 20 个请求」后扫描套接字被二次广播的 StopDiscovery 杀掉（253 只发了 20）。修法=OnStartClient **不再 StartDiscovering**（host 本地客户端不扫描；加入中客户端也不该扫描——房间列表自己管理发现生命周期），发现服务端从绑定起常驻，消灭「杀死-复活」竞态。同批加固：StartBroadcast 绑定失败自愈（清残留重试一次+日志——此前 47777 绑定异常会炸断 StartHost 整链且 `ServerListenAsync` 的 `catch (Exception) {}` 静默吞掉一切）；ProcessRequest 补 catch-all+GICLog.Error（响应链任何异常从此有日志）。

**根因 ②（kcp 握手单向丢失）**：服务端日志实锤——手机 hello 到达→服务端回 handshake→**注册玩家成功（人数 1/6→2/6）**，但手机 kcp 客户端**从未认证**（host 全程未收到手机的 SetPlayerNameRequestEvent）→ 手机在未认证态等满 10s（kcp HandleTimeout）→ 优雅 5× disconnect→UI 无声弹回=「秒退」。服务端发的握手回复在笔记本→手机方向丢失/未被处理（同路径的发现响应分钟前刚送达过——间歇性）。叠加机制（昨日 pktmon 实证）：kcp2k `DEADLINK=20` 重传预算在编辑器卡帧（16~300ms/帧）竞速下可能瞬间烧穿→握手自杀。修法两件：**KcpPeer.TickIncoming_Connected 握手期跳过 HandleDeadLink**（未认证态不再因重传烧穿自杀；HandleTimeout 10s 全静默上限仍在兜底——kcp 的 state=-1 只是标志位、内部收发不受阻，跳过 peer 侧检查即安全）；**CoopScreen 加入流反馈+自动重试**（中央「正在加入房间…」+禁建房+返回钮=取消加入；失败自动重试×2 兜间歇性握手丢失〔重启两端后一次成功的先例〕；仍败回列表+Coop_JoinFailed toast——此前加入点击**零反馈**，失败完全不可见）。

**通则**：①Mirror NetworkDiscovery 的生命周期是「StartDiscovery 会杀 serverUdpClient」——**host 的本地客户端启动链严禁再触发任何 discovery 客户端 API**（逐回调排查 OnStartClient/StartClient）；②UDP/LAN「点加入没反应」类症状先看服务端「注册成功但客户端无回程消息」形态（连接注册≠客户端认证成功——kcp 单向可达即可注册）；③**取证先确认日志文件归属**：编辑器长期运行实例可能带自定义 -logFile，标准路径的 Editor.log 是上一场遗物；④加入/建房类网络动作必须有可见反馈态+失败出口，静默失败=用户只能报「秒退/没反应」这类无法归因的模糊症状。

**第三层根因+终版修复（2026-10-13 深夜，四轮 netstat 计数取证+业界调研后拍板 A 案）**：netstat -s 全局计数每秒采样（零提权 pktmon 替代；注意输出语言随进程代码页漂移，按序取「= 数字」语言无关解析）实锤——手机 hello 重传 ~26 包全部到达笔记本 UDP 层且 noports 不增（**勘正前文「零 Warning=没重传」：kcp 协议层对同 sn 重传静默去重，不产生任何日志**）；服务端回包+重传 31 个全部提交内核出站，但手机全程收不到——「服务端回包被栈内/防火墙吞」与「手机没重传」两论皆死。**「状态型中间盒」实锤**（用户魔法序列：手机先建房被笔记本真实加入一次后笔记本方向永久解锁、跨笔记本 Play 重开持久、最小条件=完整反向会话）。改端口 7777→30921 无效（端口号非变量）、DualMode IPv4 单栈无效（连接 hash 正→负证明生效仍败）、防火墙 7777/30921 规则（含区间）、UDP 端口保留区间、IP 漂移全部排除。**业界调研**：Minecraft Java LAN=TCP（三次握手对状态型中间盒天然免疫=「开箱即用」核心，多源确认）；Mirror 内建维护 Telepathy TCP 传输（本仓实存）；kcp2k#51 社区验证「服务端主动向客户端打洞」可行但需补丁且机制不保证通用。**终版修复（A 案）=LAN 联机换 Telepathy TCP**：Boot.unity NetworkManager 挂 TelepathyTransport（port=30921 与 basePort 一致、NoDelay、server/clientMaxMessageSize 16KB→64KB 放宽快照余量）、双序列化引用（NetworkManager.transport/MyNetworkDiscovery.transport）重指、KcpTransport 组件场景解绑（**代码保留**——未来公网/联机平台批次可经 Multiplexer 或运行时切换再启用）；MyNetworkManager 去传输类型耦合（`_kcpTransport:KcpTransport` → `_portTransport:PortTransport` 接口，Telepathy/Kcp 均实现，SetPort/GetCurrentPort 语义零变）；发现层 47777 UDP 不动（实测双向全通）；kcp2k 内嵌补丁（KcpPeer dead_link 豁免/KcpServer ConnReset）随代码保留。**坑**：场景 YAML 无「KcpTransport」字面（组件靠脚本 guid 引用），手术前需从 .cs.meta 取 guid 验证零残留；Telepathy 消息上限默认 16KB，Mirror 批量消息/战斗快照可能超，放宽到 64KB。




## §152 LAN 三天全案（第八~十四批）：「手机→host 全死」七个独立断点——占位玩家终案 + 修复互相踩踏实证（2026-10-12~15 全案=docs/46）

**症状恒定不变三日**：手机加入房间显示「玩家1」、点准备/切队/换色无反应；host→手机方向（名册/房间状态广播）完全正常。根因=手机端唯一场景网络物体 NetworkEventBus（NEB）永不激活→`SendToHost→NetworkBehaviour.isServer→netIdentity null→NRE`。链上七个独立断点、互相掩盖，逐批剥离：

1. **Telepathy 事件重放死循环**（第八批，修）：Tick 三段式 Peek→Invoke→TryDequeue，OnConnected 链异常→TryDequeue 跳过→同一事件每帧重放——六事件转发包 try/catch（Mirror 内嵌补丁 SafeClientHookInvoke）+ LanDebugFileLog 全局异常钩子（vivo 锁 logcat，文件日志=手机端唯一取证通道）+15s 超时保险。
2. **「构建毒」理论大弯路**（第九/十批，勘正）：APK 内 NEB GO m_IsActive=0 一度被当「构建管线污染」（AssetDB/bee/il2cpp 三层排查+全冷重建）——实为 **Mirror NetworkScenePostProcess 的设计行为**（场景网络物体构建期强制失活，等 spawn 激活）。教训：字节级取证必须对上框架设计语义。
3. **stale ready 残留**（第十一批，修）：Mirror `public static bool NetworkClient.ready` 跨会话残留（同进程当过 host 再 join/断线重连均不清零）→base.OnClientConnect 内 `if(!ready) Ready()` 跳过→就绪消息从未发出；且冷启动也复现曾误导归因（`adb /proc/PID/stat` 判进程真实年龄定案）。修=OnClientConnect base 前强制清零。同批勘正：就绪上报本由 base 自调（无 onlineScene→clientLoadedScene=false），第九批手写显式 Ready() 是重复调用已移除。
4. **无玩家对象的 identity 门**（第十一批发现/第十三批终修）：`SetClientReady` 只在 `conn.identity!=null` 时 replay 场景物体——本作 autoCreatePlayer=0 无玩家连接永不 replay（上游 issue #4083=设计行为）。**终案（用户拍板「补上玩家」）=占位玩家对象**：NetworkPlayer.prefab（空 GO+NetworkIdentity）+playerPrefab/autoCreatePlayer=1+OnServerAddPlayer DDOL——走 Mirror 原生全流程（AddPlayerForConnection→SetClientReady 门开→SpawnObserversForConnection 原生 replay）。**占位玩家烤在场景里须两端同包。**
5. **编辑器↔构建端 sceneId 哈希失配**（第十二批，修）：sceneId 高 32 位=场景路径哈希，仅构建期 PostProcessScene 烤入；**本机 Tuanjie 编辑器进 Play 不执行**（探针实锤编辑器 live 高位=0 vs APK 烤入 0xB97EAECEC3AF1A49）→编辑器 host 发无哈希键、构建客户端字典带哈希键→`Spawn scene object not found`（上游 issue #2519 同型）。修=编辑器 Awake base 前 #if UNITY_EDITOR 补打 SetSceneIdSceneHashPartInternal（public 幂等，构建内烤好值勿动）——Console「编辑器场景哈希补打」行=生效铁证。
6. **安全网抢跑=两个修复互相踩踏**（第十四批终案，删）：第十一批的 OnServerReady 手动 RebuildObservers 补发**抢在原生 replay 前直发**（RebuildObservers→AddObserver→ShowForConnection 不带 ObjectSpawnStarted 前置包）→客户端字典未建立即查找失败；且 AddObserver 已把连接抢注进 observers→原生 replay 循环到该物体时幂等 return 不再重发→spawn 消息一生只发一次、死在字典建立前。[SceneCensus] 普查（Mirror 内嵌：SpawnSceneObject 失败时 dump 客户端全部 NI 实况+字典键值）一锤定音：Count=0 而 NEB 全过滤条件通过。**终案=删除 OnServerReady override，原生时序独占。验证通过+完整对战一局。**教训：旁路补丁与正道修复解决同一缺口时，先查补丁的抢跑/抢注/状态污染三类副作用。
7. **构建侧：「Detecting Android SDK」CDN 间歇停摆**（构建插曲×2）：sdkmanager java 直连 dl.google.com 中国 CDN 坏边缘（Established+CPU 冻结指纹）——处置=杀 java→构建判 FAIL→点掉弹窗→重触发（全热缓存 ~90s 出包）；勿永久加 SOCKS（会硬依赖 Clash 常开）。

**通用判读陷阱（全实证）**：编辑器 -logFile 惰性 flush（mtime 滞后≠静默，验活性=主动写一行再查）；编辑器与 PC 构建同 persistentDataPath 混写 lan_debug.log；PC 构建 Player.log 被 [Conditional] 剥光+惰性 flush（退出时刻认 ##utp 泄漏报告 time 字段）；编辑器↔构建资产值比对=UnityPy 字节级（typetree 失败按低 4 字节小端搜+读后 4 位兜底）；进程身份=Time.time+WMI CreationDate+Get-NetTCPConnection OwningProcess；vivo 划后台≠杀进程；api.github.com 代理限流时直连通。

**修复后形态（勿当 bug 修）**：每连接一个不可见占位玩家（DDOL、断线自动销毁）；NEB 激活链=Ready+AddPlayer（base 自动）→原生 replay→ObjectSpawnStarted 建字典→spawn 必中→激活→名字上报；进 Play Console 必现「编辑器场景哈希补打: NetworkEventBus sceneId=0xB97EAECEC3AF1A49」行（消失=修复失效先查本节）。**Mirror 内嵌补丁清单 +1：NetworkClient.SpawnSceneObject 的 [SceneCensus] 普查（gitignored 换机即丢，全清单=docs/46 §3）。**

## §153 房间地图预览只显出生点：激活帧布局未跑 → RebuildTiles 静默零格且同图刷新永不自愈（2026-10-15 活体取证实锤）

**症状**（2026-10-15 用户 Play 中报障）：房间右上地图预览只有出生点编号圆点，地形格全无。

**根因链**：进房间态时 `SetRoomState → SwitchPanelRoutine(from, to, RefreshUI)` 的 `applyState()` 在 `roomPanel.SetActive(true)` **同帧**执行（CoopScreen.Animation.cs），布局尚未跑 → `BattleMapPreviewUI.FitSquareAspect` 读不到有效 parent rect **静默早退** → `_side=0` → `RebuildTiles` 走 `_map==null || _side<1f` 早退=**零格**（地形格创建即 `localScale=0` 全靠波纹接管，此早退无任何兜底/日志）；而 `RebuildMarkers` 用 240×240 兜底+归一化锚点照常建出并随波纹弹出 → 只见出生点。之后名册事件的同图 Refresh 会把 `_side` 修好（实测 520），但 **`mapChanged=false` 时 RebuildTiles 永不重跑** → 一旦漏建永久缺失，重启 Play 才复现。与 §128 冷打开时序族同源（变体：非布局驱动锚定 rect 也中招——ForceRebuildLayoutImmediate 不保证同步刷新这类 rect，等待式构建链更稳）。

**取证签名（活体探针一发锁定）**：`_map=ok + _tileItems.Count=0 + 标记 scale=1 + _side 当前=520` —— RebuildTiles 以「_map 非空却零格」退出的**唯一**路径就是 `_side<1f`，配合 `_side` 事后有效即钉死「激活帧失败、后续不重建」。

**修法**（BattleMapPreviewUI.Refresh）：①mapChanged 不再直接 RebuildTiles，改走**构建链** `BuildTilesWhenReadyRoutine`——逐帧 `FitSquareAspect` 等布局就绪（至多 4 帧）再 `RebuildTiles`+波纹；**布局已就绪时协程首段无 yield=同帧同步建成，常规路径行为不变**（切换地图/正常进房零差异）。②`TilesMissing()`（地图有格但格子层空）作为自愈判据：构建失败/协程被关面板腰斩后，同图刷新也会重进构建链。③`StartWave` 补 `!isActiveAndEnabled` 守卫（Snap 满尺寸返回）——顺带收口 LAN 第七批已知遗留「面板未激活仍 StartWave → Coroutine couldn't be started」（预览面板不可见时无波纹，下次可见+Refresh 自会重播）。

**通用教训**：①**「动画接管初始态」的运行时建件（创建即 scale 0/alpha 0 类）+无兜底早退=静默缺失**——失败零痕迹（无日志无灰块），报障只能靠活体取证反推唯一退出路径；②**构建型缓存（_tileItems）必须带「缺失自愈」判据**，不能只认 mapChanged——一次性失败会被缓存判据永久固化；③涉局报障先跑只读探针再推理：`_map ok + 零格 + _side 事后有效` 的签名比读十遍代码快。

## §154 战斗瞄准预览批三坑：部署瞄准立牌截胡分流 + IsLineSkill 未排 Move 潜伏缺陷 + ViewportPointToRay/ScreenPointToRay 单位混淆（2026-10-15 瞄准预览批实证）

**① 部署瞄准立牌截胡（用户报障「部署点协议核心上面格子，悬停高亮上面格、点击却变成核心格」）**：OnBoardTap 的 PickPaperdollUnit 屏幕面片命中**优先于板面取格**（决策四十六「点立牌也能选中」）把点击目标重定向到**立牌单位所在格**——协议核心等高立牌画面伸入上方格，点上方格被截胡成核心格；而部署瞄准的**悬停高亮走板面取格**（UpdateAimHover 只用 TryPickBoardCell）→ 悬停/点击两口径不一致。修=部署态（`_deployAimUnit≠0`）点击一律板面取格（悬停同口径）；技能瞄准保留立牌优先（方向/移动=点敌立牌选该向同向无害、单位指向=点立牌直选、复苏=点尸体立牌直选）。**通则：立牌命中重定向是「选中/指定单位」语义的捷径，瞄准形态的语义是「选格」时（部署/未来落点类技能）重定向必须按形态关闭——同一点击入口跨形态复用时先问「这个形态下格与单位谁是语义主体」。**

**② IsLineSkill 未排除 Move 的潜伏缺陷（箭头显示批自查踩中）**：`IsLineSkill(def)` 按**数据形态**判（`skillType≠Interact ∧ !IsUnitTargeted ∧ !IsSelfCast`）——`SkillType.Move=1` 三个条件全过！旧消费点全有 IsMove 前置（SetTip 三元的 def.IsMove 分支在前、SubmitAim 的外层 isMove if、拖动解析的 `IsMove||`）从未暴露；瞄准箭头显示批新消费点（ShowAimHighlights/RefreshAimArrowStates/UpdateAimHitPreview 直接吃 IsLineSkill）接入即把**移动瞄准也误判成直线技能**→移动会显示箭头而非逐格（拍板「移动保留不变」被破）。修=IsLineSkill 头部 `def==null || def.IsMove` 恒 false。**通则：按数据形态分类的谓词接新消费点前，必须核对该形态枚举全表（Move/Interact 这类「非战斗技能」型是否落在谓词域内）——旧消费点的隐式前置不是谓词本身的一部分。**

**③ ViewportPointToRay vs ScreenPointToRay 单位混淆（相机视域钳制批自查抓）**：相机视域求取把 0~1 **视口**角坐标传进了 `TryGetPlanePoint`（内部 `ScreenPointToRay`=**像素**语义）→ 四个"角"全落在屏幕左下 1 像素区，钳制公式全盘失真。修=直接 `_camera.ViewportPointToRay(uv)`+平面求交。**通则（机器级）：Unity 两套 ray API 输入域不同（视口 0~1 vs 像素），复用既有 helper 前先核输入单位——helper 的参数名（screenPos）不等于输入语义（可能要视口坐标）。**

附：本批相机视域钳制的可见范围公式——55° 俯视透视下视域对注视点**非对称**（近缘=屏幕下缘方向纵深小、远缘=上缘纵深大），四角射线交地面取 min/max 比三角函数推导稳（画幅/fov 变化零维护）；全界放不下（拉远）时回落把棋盘居中而非钳死（`minF>maxF` 倒挂=视域宽于棋盘+余量，任何注视点都越界，居中=屏幕利用率最优）。

**④ 同序透明件的「包围盒中心距相机」排序=贴地长件的方向依赖翻车（2026-10-15 四轮拍板「渲染顺序问题统一解」）**：用户报障「安柏爆发下方向三角箭头渲染低于红色带」——带与头同为 sortingOrder 0 时，同序透明件按**渲染器包围盒中心到相机的距离**远→近排序：下方向带（长条，中心整体在 −Z）比第一格的头**更靠近相机**（相机在 −Z 侧）→ 带画在头之上；上/左/右方向带中心更远故不翻车=纯方向依赖。0.001 世界单位微抬敌不过整段长带的中心偏移（差 3 个数量级）。**统一解=项目既有「跨 renderer 透明序显式 sortingOrder」纪律（§123）的补全：贴地叠加件（叠在同平面长件上的小件）必须互异分层入 BattleMetrics 层表（AimOverlaySortingOrder=0 瞄准带与格/AimOverlayTopSortingOrder=2 箭头头），微抬/微缩类几何补丁一律不可靠**——「同序+几何微差」是隐性依赖相机方位的排序赌博。判定口诀：**「同平面上 A 该盖 B 却时有时无/分方向翻车」=同序距离排序病，先查 A/B 的 sortingOrder 是否相同**。

**④补记：§154④ 的边界条件——「同中心+恒定 Y 高差」是同序共存的合法形态（2026-10-15 决策七十三范围提示整块实证）**：范围提示整块（AimRadiusBlock）与单位底座盘同为 sortingOrder −1 且几何重叠——**为何不翻车**：①两者中心**完全重合**（块心=单位格心）→ 距相机距离键无方位依赖（§154④ 翻车源=长带与头**中心不同**致距离键随相机方位变号）；②块面（贴片平面 高 0.03）恒高于盘面（0.02）→ 同序距离排序恒「盘先画、块后画」（俯角恒为正、相机永不越地平线）=顺序确定。**How to apply**：需要两件重叠又无空闲层号可分时（层表 −2..12 全占），先判「中心是否重合」：重合+俯角不变相机 → 可同序靠 Y 高差共存（写注释声明判据，BattleMetrics.AimRadiusBlockSortingOrder 注释即此声明）；不重合 → 必须新层号，勿赌几何微差。判据三要素=同中心、Y 差确定向、相机俯角恒正——缺一即回 §154④ 病。

## §155 进程级静态注册表的「回合 1 重入」自清判据：秒弃局 T1==T1 失效角落（2026-10-15 审查批；AI-5 批同族判据二连坑）

**风险面**：static 进程级注册表（AIStrategist/OpponentProfiler 类——跨局常驻、按局重建语义）的「新战斗自清」用回合数判据（`turnNumber<=1 && _lastObservedTurn!=1`，AI-5 批部署早退坑后曾加回合回退双判据）——**上局若只观测到回合 1**（秒弃调试局/沙盒秒退），下局 T1 时 `1==1` 两判据全不触发 → 旧战略态/对手画像整表带入新局（陈旧 Endgame 态会让新局 AI 开局全转火）。两个判据都建立在「上局观测值>本局初值」假设上，而「上局终止于初值」形态让该假设破产。

**修法**：跨局身份判据改用**局身份**——`BattleSimState.InstanceId`（静态计数器自增 readonly，每局新 sim 恒新值、同局恒同；域重载随全部 static 归零无歧义）：`if (sim.InstanceId != _lastSimInstance) { Clear(); _lastSimInstance = ...; }`，两形态（常规新局/秒弃局）全覆盖。**回合数在「局内量」用途上仍合法**——OpponentProfiler 的 per-turn 衰减游标保留回合数（同回合多次观察只衰减一次），只有跨局 reset 判据换用。

**通则（机器级）**：**跨局判据用局身份（实例号/代次计数），勿用局内量（回合数/时钟/快照序）**——任何局内量在「上局提前终止于该量初值」形态下都与本局观测不可区分；设计 static 状态 reset 判据时先枚举「上局会在哪些形态终止」，逐形态核对本判据是否仍可区分两局（AI-5 批部署早退形态〔T1-3 无观测〕与本次秒弃形态〔止于 T1〕是同一判据的两个失效面，第一轮修复只堵了一个）。


## §156 战斗立牌视频画布管线陷阱族：裁剪/打包/常驻三批十坑（2026-10-16 裁剪+打包+回滚+常驻批实证；配方=gic-paperdoll skill「画布裁剪规格」「离线抠绿+Alpha 打包」节）

1. **裁剪框=全帧并集+画布钳制核算**：抽样并集会漏边（霜袭 12 帧抽样比 36 帧全帧窄 10px=「裁掉有效像素」事故形态）；手推框忘画布钳制→numpy 越界切片**静默截断**（double_shot 底越 8px→每帧少 8 行→编码 35 帧事故）——以普查脚本输出的钳制框为准，勿手抄重算。
2. **x0/Y0 必须偶数（色度对齐）**：奇数=半像素色度错位→10 万级硬违例大面积污染（安柏 x0=19 实证）。
3. **PS5.1 `>` 重定向二进制=UTF-16 损坏**：`git show HEAD:mp4 > file` 恢复的 mp4 体积翻倍不可解码（§9 族再证）——归档恢复必须 `cmd /c` 字节级重定向。
4. **硬解判据三件套**：每边宏块≤256+总宏块≤级别上限（Level 5.1=36864 宏块=9.44M 像素）+宏块速率——**勿用「任一边超 4096×2304」简化口径**（3062×2430 宏块 29184 实为 5.1 内不爆，「霜袭原生打包爆上限」系口径误判；1:1 布局 6124 宽/38976 宏块才真爆）。
5. **idle 片双约束**：保高（H'=H——idle 无 comp 字段，quad 恒把画布高映射显示高，竖裁=主体屏上变大 13%）+位置保持烘焙进裁剪框（idle 无 offset 字段，quad 中心=画布中心，横裁会平移角色——x0=内容中心−新W/2−原位移）。
6. **RT 反向锚**：绿幕链正立 ⟹ quad v=1（立牌顶）↔ 视频顶行、RT 顶=视频顶、tex2D v 与视频行**反向**——分区/子矩形 UV 映射公式必须按反向关系推导（打包色彩 v'=1/3+2v/3、alpha v'=v/3；首版同向写=两区对调=「稀碎暗色噪点」——灰度当色+色彩 g 当 alpha）。
7. **像素域 PASS ≠ 渲染链对**：打包/UV 类改动必须 Unity 侧端到端验证（静态纹理 blit 路：PNG→Texture2D→材质 blit→ReadPixels→**全幅公式**预期比对——勿按裁剪区高构建预期，blit 输出=公式对 quad v 全幅外推）；alpha body 区差 median=0 才算过。
8. **SetActive(false) 停摆同物体 VideoPlayer**：池外兜底藏 quad 改用 MeshRenderer.enabled——对象失活=播放器停摆 frame 永不推进、等首帧协程必超时。
9. **编码三件套**：PNG/帧序列编码必须 format=yuv420p（EINVAL 0 字节坑）；**bframes=0**（B 帧 mp4 edit list=「First video frame not zero」首帧偏移——Unity import Warning 实证）；全标签补全（colorprim/transfer/colormatrix VUI+容器双写——primaries 缺标=WMF「Color primaries 0」色偏 Error）。
10. **打包格式收益塌缩复盘**：三卖点（边缘上限/转码免疫/绿色系保险）执行中逐个失效=净收益为负即回滚——「格式迁移类」决策先算执行后的实际兑现路径，勿按理论卖点推进；绿色系自抠风险新防线=该角色生成时换蓝幕/品红幕（运行时 g-dominance 判据天然不抠，届时 shader 加幕色判据小改）。


## §157 物品打出双 bug 修复三坑：指定模式漏减 remaining=恒回滚 + SubmitAction 同步清零日志陷阱 + 复测 dump 先行定位法（2026-10-16 物品打出批复测实证；决策七十八）

1. **ItemConsumeEffect 指定物品模式漏减 remaining=「扣了又还+零命令」地雷（C-1 批既有缺陷，首个指定模式消费者 UseItemExecutor 暴露）**：ApplyEffects 消耗分支双模式——AnyItem（同类任意）循环扣减正确 `remaining -= take`，**指定物品模式 else 分支 LoseCard 成功后没减 remaining** → `remaining>0` 恒真 → 原子回滚把刚扣的 GainCard 还回+Consumed.Clear+AppliedAmount=0 → ItemConsume 零命令+Host 侧也还原=双侧都不扣（治疗等其它效果照常=「效果生效+数量不扣」半生效态）。**修法一行**：else 分支成功后 `remaining = 0`；ResourceGate 技能 Item cost 同走此分支自动受益。**排查教训链**：首日日志只见「未足额回滚（差 1）」+手牌校验通过，纯读码穷尽 LoseCard/FindHandEntry/CardId/HandCard 全链无误——离线复现（真实存档→sim 手牌→LoseCard 原语）成功反而误导（见第 3 条）；**复测轮在回滚 Warn 加手牌形态 dump（[cardType:value:count]）后**，dump 显示 `[0:5001x5]` 完全正常=形态异常假设全灭，把排查面逼到「应用层回滚逻辑」才逐字复核出漏减。
2. **上交日志必须先于 SubmitAction 打印（单机局同步链清零陷阱）**：单机局 `_session.SubmitAction` 会**同步**触发阶段流转→OnPhaseChanged→ExitAiming 清空会话字段——日志写在 SubmitAction **之后**把变量读成 None/0（部署分支「出战 0」/物品分支「使用 None」全中招，Host 侧 action 本身正确但 HUD 日志误导排查方向——本批首日「使用 None」曾引发重复提交假设浪费一轮）。**修复**：部署+物品两分支日志已移到 SubmitAction 之前。**通则**：GIC 一切 `SubmitAction/SubmitInstantAction` 调用点的日志（含后续新打出/新行动类型）一律先打后交。
3. **「原语复现成功 ≠ 运行链无 bug」——复现必须覆盖应用层编排而非只验证原语**：离线复现 GainCard/LoseCard 原语正确不等于应用层（ApplyEffects 的 remaining 编排）正确——本次复现成功一度推出「运行时形态异常」的死胡同。**先加诊断 dump 再交用户复测**=高杠杆姿势：一次复测的日志直接给出内存真值（形态/数量/条目），比纯静态推演快数倍；暂停态/涉局期不能跑编辑器工具，纯日志（%LOCALAPPDATA%\Tuanjie\Editor\Editor.log，编辑器未带 -logFile 时标准位置）rg 关键标记行即为唯一安全取证通道。

## §158 物品配置编辑器缓存与桥脚本三坑：ItemConfig.dataCache 跨桥脚本存活 + GUIDToAssetPath 包装 NRE + DevTestItemEntry 撞名（2026-10-17 创世结晶批实证）

1. **ItemConfig.dataCache 编辑器会话内跨桥脚本存活——「条目已加、GetItemData 恒 MISS」假象**：桥脚本 typed C# 向 `cfg.itemDataList.Add(...)` 后，同一编辑器会话内后续任何脚本 `cfg.GetItemData(新物品)` 恒 null——但 `itemDataList.Count` 明明 +1、磁盘 YAML 有完整条目、同一对象改的其它字段（如 starLevel）回读正常。根因=ItemConfig.dataCache（private 非序列化 Dictionary）由 HasItem/GetItemData 首次调用触发 BuildCache 后**只在域重载时清**——无代码改动的 unity_editor.refresh 不重新编译=不触发域重载=缓存跨脚本存活，Add 不更新缓存。**修法=编辑器侧断言前反射清 dataCache 再 BuildCache**（恰=运行时 Boot 启动建缓存口径）；**运行时无此问题**（启动建缓存后资产不变）。同族=§131③ Resources.LoadAll 注册表残留（编辑器侧先 refresh 再断言）——族谱=「编辑器侧惰性缓存跨桥脚本残留，验证须强制重建或真域重载」。
2. **AssetDatabase.GUIDToAssetPath 别包在 .Select().First() 外层（路径当 GUID→空串→NRE）**：`AssetDatabase.GUIDToAssetPath(FindAssets(...).Select(g=>GUIDToAssetPath(g)).First(谓词))`——内层已产出**路径字符串**，外层再把路径当 guid 传入恒返回空串 → `LoadAssetAtPath("")`=null。写入段若有 null 守卫会**静默 continue**（零写入零报错=「零污染假象」），验证段无守卫才 NRE 炸出——症状与真因相隔两层。**正解**=FindAssets→Select(GUIDToAssetPath)→First 一层即止；崩溃后先探明状态（本次探针证实零污染）再重跑幂等脚本，勿盲目重试。
3. **InitialSaveConfig 两个同形嵌套类**：initialItems=`ItemEntry`、devTestItems=`DevTestItemEntry`（字段同为 item+count）——桥脚本互用即 CS0029 编译错（好在编译期拦截零副作用）。完整物品实装工作流（图标→枚举→配置→本地化→devTestItems→图集→验证）已沉淀 skill `gic-new-item`。

## §159 图集归属反查两死路一正解：.spriteatlas 文本 rg 假阴性 + FindProperty(m_Packables) 恒 0 + GetDependencies 反查（2026-10-18 元素发光图标批实证）

**症状**：Assets 下 PNG 内容替换（同名覆盖+ImportAsset(ForceUpdate)）后，读 `cfg.sprite.texture` 得 2048×2048（源图只有 512）——被某图集重定向；要定位是哪个图集才能 PackAtlases 收口。

1. **死路一：`.spriteatlas` 文本 rg 搜路径恒零命中**——packables 条目是 **guid 引用不含路径文本**（folder/单文件均如此），rg "Element" 六图集全零命中≠「无图集打包」。与 meta guid 密文同理：**资产间引用搜路径文本不可行，反查走 AssetDatabase**。
2. **死路二：`SerializedObject(atlas).FindProperty("m_Packables")` 读出恒 arraySize=0**——packables 不以该字段名序列化（六个图集全 0，实况 UICommon 打包了全部目标 sprite）——SerializedObject 找不到数组≠空，读法不可靠勿再用。
3. **正解：`AssetDatabase.GetDependencies(图集路径, false)` 反查**——直接依赖清单里搜目标 png 路径，一发实锤归属（recursive=false 够用：folder 打包也走直接依赖）。本批实锤：UICommon.spriteatlas 直接依赖 Element/Deep 全部 7 张。
4. **收口判据（skill 陷阱 10 补遗）**：ImportAsset 后回读 `sprite.textureRect` 若仍是**旧尺寸/旧区域**（本例 801×801 区域）=Library 图集旧页仍在供旧图，必须 `SpriteAtlasUtility.PackAtlases` 重打包；打包后 textureRect 翻新为目标尺寸且各 sprite 区域互异才算闭环。附带：`sprite.packed=true` 时 `.texture`=图集页（尺寸是页尺寸），勿当源图尺寸误判。
5. **图集重打包副作用**：PackAtlases 全图集后逐 sprite 打包压缩格式 Warning 刷屏（logo/按钮/势力图全库 sprite 皆报）=**常规既有状态非本批引入**，勿当错误追查。

## §160 协议对象快照拷贝丢字段陷阱：`new` 构造器不拷新字段=「打出装备没反应」半生效态（2026-10-18/19 决策八十一装备批复测实证）

**症状**：打出手牌兔兔伯爵→选安柏→提交后无任何反馈（卡飞回、无图标、无 toast）——客户端全程零异常；Host 日志实锤 `[EquipItem] 0 手牌无 BaronBunny（耐久 0）实例，装备拒绝（手牌形态：…[0:3002x1 耐3]…）`。

**根因**：`BattleSimState.TakeSnapshot` 的手牌条目拷贝用 `new HandCard(entry.AsCardId(), entry.count)` 构造器重建——`HandCard(CardId, int)` 构造器**不拷本批新加的 `durability` 字段**→客户端拿到的快照条目恒 0→拖出卡 `equipDurability=0`→Host 按实例三元组 `(Item, value, durability)` 匹配失败→装备落空（客户端已 ExitAiming 飞回=「没反应」）。**Host 真源正确、客户端镜像全 0、零报错**——典型半生效态（对账也查不出：命令未发=存在性检查天然通过）。

**修法**：copy 后逐字段补 `copy.durability = entry.durability`（或 copy 换 MemberwiseClone）。

**取证教训**：
1. **协议对象 copy 模式新增字段时，必须逐字段核对构造器**——`new Xxx(...)` 重建不报错不告警，漏一个字段=该字段在快照/镜像层静默归零；快照层新字段的验证必须在**客户端侧读回**（Host 侧读回恒对——真源就在那）。
2. **日志定位半生效态**：用户报「没反应」类无报错故障，先拉 `[BattleHud] 上交：…` 行看提交载荷实际值（本例「装备 BaronBunny（耐久 0）」直接暴露客户端侧 0），再对 Host 侧 Warn 行的 dump（「手牌形态：…耐3」）——两侧值对不上=中间层（快照拷贝/序列化）丢字段。
3. **编辑器取证日志轮转命名**：Tuanjie 重启后上一会话日志轮转为 `Editor-prev.log`（**不是** Unity 惯例的 `Editor.log-prev`）；当前 Editor.log 惰性 flush 且控制台会随重启清空——报障取证先查 `Editor-prev.log`（本例 12.7MB 全量实测记录在内）。
4. **意外正向收获**：日志顺带实证死亡掠夺链实战已通过（敌 AI 安柏升3命自动上身→被玩家击杀→`[掠夺] …耐久 3→手牌`）——报障日志常含未测链路的免费实证，排查时顺手扫。

## §161 编辑器域 sim 层工具两坑：Instantiate 不执行 Awake + 基类虚方法覆盖缺口（2026-10-20 决策八十四 Replay harness 批实证）

**坑① 编辑器域（非 Play）Instantiate prefab 不执行 Awake**：ReplayRunner 编辑器域回放真局录制，首跑 FAIL（118 段 vs 80 段）——回放局全部攻速片 speed=0、技能行动零命令、`FindOwnUnitByName` 连续失败（部署变重复出战）。根因=**Unit.Awake 的 `GetComponents<IUnitComponent>()` 组件收集在编辑器域不执行**（Awake 是运行态生命周期回调，编辑器域只有 [ExecuteInEditMode]/[ExecuteAlways] 组件跑）→`_components` 空→UnitStats/UnitIdentity 全缺→攻速读 null 回落 0、按名字查找失败、技能执行链瘫痪。**修法**=`Unit.EnsureComponentsCollected()`（幂等：`_components.Count>0` 跳过），Awake 与 `InitWithData` 开头双调——Play 域零变化、编辑器域兜底。

**坑② 基类虚方法仅被子类之一覆写=其余子类静默走默认**：`BaseBuff.IsAtStackCap()` 虚方法（默认 false）只有 IcicleBuff 有 override——**StatBuff 族（加攻/加速/减防）恒 false**→配额脑延奏评分与伙伴脑增益候选（两处）对 StatBuff 的满层判定全部失效→双 AI 观察局 T11 起 25 回合「自我延奏死水」（满层续 buff 分恒 32 压过放权）。**修法**=StatBuff 补 override（`StackLimit>0 && Level>=StackLimit`，StackLimit=BuffFactory 从 StatBuffConfig 资产注入）。

**取证教训**：
1. **编辑器域工具的冒烟必须含单位级交互**：Replay harness 的合成自测（双 Pass 局，回合末只有资源发放）全 PASS 但测不出坑①——真局回放（有技能/移动/属性读取）一发暴露。新编辑器域 sim 工具的自测用例要覆盖「单位组件属性读取」路径。
2. **「虚方法默认值”语义审计**：写基类虚方法（如 IsAtStackCap）时同步 rg 全部子类的 override 覆盖率——决策八十三审查维度 J（数据驱动完备性）的对账反例：行为入口在基类、真源在子类配置时，漏 override=该族行为静默回默认。
3. **多脑共享判定下沉单点**：满层判定修复只改 StatBuff 一处，配额脑/伙伴脑两消费方自动修复——判定原语下沉基类的收益兑现；反之若三处各写判定=三处同修。
4. 回放回归的 FAIL 不是故障是**工作信号**：安全网抓到漂移→先定位漂移根因（本例=工具缺陷非演算缺陷）再修——修完旧录制重跑 PASS 即闭环。

## §162 RequireComponent 销毁顺序雷：反序 Destroy 被引擎拒绝移除且组件残留禁用态 + 改类默认值不影响已序列化实例（2026-10-22 决策八十五返修四实锤）

**坑① 同帧销毁队列按调用序处理——先 Destroy 被依赖方必被拒**：`Destroy(Canvas)` 先于 `Destroy(GraphicRaycaster)` 入队时，引擎处理到画布移除时射线器还活着——GraphicRaycaster 的 `[RequireComponent(typeof(Canvas))]` 让移除被拒（console 只报一行 "Can't remove Canvas because GraphicRaycaster (Script) depends on it"，**极易当噪声忽略**），**且画布残留为禁用态**（销毁流程已走过禁用阶段才被取消）。禁用嵌套画布=整棵子树停止渲染——症状=「悬停移开后按钮消失」且组件追踪字段已清空永不自愈；下次悬停走借用分支=「无任何效果」+点击死（独立射线域无射线器）。**修法**：反序销毁（先依赖方 GraphicRaycaster 再被依赖方 Canvas，跨帧双净验证过）+借用自愈（禁用孤儿=启用+缺射线器=补建，owned 双标记还原时复原/移除——HoverTiltEffect 返修四已内置）。**病指纹**：组件在+enabled=False+控制台有 "Can't remove" 报行。

**坑② 改 [SerializeField] 字段类默认值不影响已序列化实例**：返修三把「悬停置顶」类默认改 false，10-21 已序列化的 MainHall 八键+Card.prefab 实例仍是 1 全漏改（改默认值只影响未来新挂载的宿主）。**纪律**：改默认值后立刻全库 rg 旧值清存量（场景/prefab 里中文字段名是 `\uXXXX` 大写转义——`rg -F '"\u60AC\u505C\u7F6E\u9876": 1'`）。

**取证手法三条**：①悬停类 UI 报障用**合成指针事件全生命周期复现**（ExecuteEvents.Execute 派 pointerEnter→帧内观察→pointerExit→等待衰减+帧末销毁→读残留）——一回合拿全「创建时什么状态/销毁时什么状态/残留什么」三段证据，本案用它把病灶从「事件/参数/遮挡」的错误方向拉回销毁链；②**活体孤儿清理**=运行时探针扫「组件在但私有追踪字段 null」→DestroyImmediate 清除（播放中会话唯一安全修复路径，2026-10-22 清 7 个治愈用户会话）；③诊断期编辑器 Play 会话若跨过代码编译（Recompile And Continue Playing），**私有非序列化字段被域重载清空而原生组件存续**——「追踪字段丢但组件在」类孤儿先想到这个。

## §163 正交画布的倾斜方向盲区：纯旋转=对称缩短零方向信息 + 对角投影反对角撞值 + Euler 受压角映射 + GetWorldCorners 角序（2026-10-22 决策八十五返修五/六实锤）

**坑① 正交（ScreenSpaceOverlay）下 UI 旋转无方向感**：Euler(tx,ty) 的投影=各轴 cos 缩短——|tx|=|ty| 时**四角投影形状完全相同**，「哪角压下」零视觉信息；用户感知的"朝向"全部来自附加载体（光泽带/阴影/厚度边）。做卡牌倾斜类效果必须配方向载体——**厚度边条**（深色边出现在翘起侧、随倾角线性长出）是正交画布下的标准解（Marvel Snap 同原理）。

**坑② 对角投影 (x+y)/2 反对角撞值**：用 1D 进度 `(x+y)/2` 编码 2D 指针位置——左上 (0,1) 与右下 (1,0) 恒撞同一值 0.5（反对角两位置视觉不可分）——「右下角显示左上朝向」根因之一。2D 位置编码必须双参数或换载体，勿用主对角投影判反对角。

**坑③ Euler 受压角映射（Ry·Rx 手算+微验证双实证）**：Euler(+tx,+ty) 把 (−sign(ty),+sign(tx)) 角压向屏内（观看者在 −Z、UGUI 正面朝 −Z；两种乘序同号）。写倾斜公式先推此映射再定符号——「朝向鼠标=光标侧压下」的公式=`tx=(my−0.5)·2·max`、`ty=(0.5−mx)·2·max`（翻向前后正交投影恒同=翻转零视觉回归，只影响载体方向）。

**坑④ RectTransform.GetWorldCorners 角序**=[0]BL [1]TL [2]TR [3]BR（自左下顺时针）——探针脚本标错角序会产生「组件方向 bug」假阳性（本批微验证首跑教训：两行假 ✗，按真实角序复看=全对）。

**坑⑤ 指针位置跟随勿依赖 UGUI move 事件**：Tuanjie 魔改 BaseInputModule 的 move 派发=「同悬停目标+IsPointerMoving」双门槛，存在不派发窗口（用户实测倾斜冻结在 enter 位置）——连续跟随类效果一律 Update 逐帧轮询 `Input.mousePosition`（vanilla-tilt.js 同哲学；`mousePresent` 门控=移动端零扰动走事件）。

**坑⑥ 想在宿主图形「下面」加渲染层——子级首位做不到（2026-10-22 返修七实锤「悬停黑色块」）**：UGUI **父物体自身 Graphic 先于一切子级渲染**——挂在宿主子级首位的全幅 quad（哪怕视觉意图只是「伸出边界的厚度边」）会直接盖住宿主根图：按钮根 Image 整块变黑、卡片子级未覆盖区露黑。正解：**带形/出界 mesh**（物体本体与宿主 rect 零偏移对齐，OnPopulateMesh 只画伸出 rect 外的窄带=零覆盖——HoverEdgeGraphic 模板）或独立兄弟节点/嵌套画布；「子级首位≈宿主之下」是想当然。

**坑⑦ 纯旋转的 180° 对称是「方向有时对有时反」的数学根因——透视才是方向载体（2026-10-24 返修九实锤+探针 A4/A3 双证）**：坑①只说了「四角投影同形」的定性；返修九补上对称性精确定量——`Euler(+a,+b)` 与 `Euler(−a,−b)` 的正交投影**逐顶点全同**（两轴投影各自只含 cos 项、xy 交叉项 sin(a)sin(b) 双负抵消，探针实测 minDelta=0）——即**光标角与对角两种悬停渲染像素级一致**，方向感只剩光泽带（反对角还撞值）+脑补，50/50 翻转是必然非偶发。**修法=透视位移（Keystone Warp）**：每顶点按「虚拟透视相机（pivot 平面 −Z 侧、距离 d）对当前已倾斜平面的投影」做平面内位移 `Δ=rel·(d/(d+z)−1)`（近缘放大/远缘缩小）——与真透视渲染逐点一致、对角悬停渲染互异（探针实测 5.35px 差）。这是 CSS `perspective()` 的 UGUI 等效（vanilla-tilt.js 1000px/Atropos 1200px 全用它）；d=倍率×卡面长边（默认 3 倍）。**做正交画布 3D 倾斜类效果，透视位移是必备件而非可选项**——纯旋转+光泽带=方向随机翻转（用户实测五轮才定位）。

**坑⑧ TMP 3.0.9 不走 IMeshModifier——BaseMeshEffect 对 TextMeshProUGUI 永不生效；TMP 顶点改形走 OnPreRenderText+快照重施（2026-10-24 返修九实证）**：ugui Graphic 走 `GetComponents(IMeshModifier)→ModifyMesh` 管线（Graphic.cs L702 实证），但 TMP 3.0.9 全包源码 `IMeshModifier` **零命中**——Shadow/Outline/BaseMeshEffect 挂 TMP 文本全部静默无效。TMP 顶点级改形唯一文档化钩子=**`OnPreRenderText` 事件**（TMPro_UGUI_Private L4439，网格生成后上传前触发，事件里改 `textInfo.meshInfo[i].vertices` 即进渲染）；倾斜/姿态持续变化而文本不重生成时=**原始顶点快照+重施**架构：事件里抓 pristine，姿态变化时从 pristine 重算写入+`UpdateVertexData()` 直传——快照架构天然幂等（同姿态重复施零累积，探针 B2b 实证）。附：Graphic 侧 `GetComponents(IMeshModifier)` **不筛 disabled**——自定义 BaseMeshEffect 必须 ModifyMesh 内自守 `IsActive()`。

**坑⑨（探针方法论）SetParent(newParent, false) 不重置 localRotation/localPosition + TMP textInfo 勿跨重生成持引用（2026-10-24 返修九探针两轮假失败实证）**：`worldPositionStays=false` 只表示「不重算世界位」——local 位姿**保持原值**挂到新父下（探针 A 段残留倾角被带入 B 段，快照抓到「合法 Warp 后」状态，两断言连环假失败且数字恒定；显式归零后 14/14 全绿）；需要归位时必须显式赋值。TMP `textInfo`/`meshInfo[i].vertices` 数组可能随重生成换代——探针/消费方一律**现取现读**，勿跨步骤持引用（HoverTiltWarp 生产代码每次现取 `_tmp.textInfo` 无此问题）。

**坑⑩ 顶点位移形变在正交光栅化下贴图是仿射插值——大四边形梯形化后贴图对角弯折（果冻感）；修=按跨度自适应细分（2026-10-24 返修十实证+探针 S4 量化）**：BaseMeshEffect 位移顶点只改变**轮廓**，GPU 采样贴图仍是**仿射插值**（透视校正需要真 3D 管线的 w 除法，Overlay 正交画布没有）——梯形（Keystone）形变后大 sprite 的内容沿三角形对角线弯折+映射导数不连续=经典 PS1 弯曲，卡面立绘「画在橡胶上」（探针量化：满幅三角仿射贴图误差 err0=2.77px）。**修=细分配方**：位移前 `GetUIVertexStream` 重读三角形流→逐三角按投影跨度定级（大跨 2 级/中跨 1 级/小跨 0）→`Mid` 全通道中点插值细分重发射→逐顶点位移——仿射误差随三角形边长**平方**衰减（两级=1/16≈亚像素，err2=0.17px 实测），细分后与真透视渲染逐像素一致。要点：先细分后位移（细分中点=精确透视像点）；共享边顶点重复但位置恒等无裂纹；重建恒从 OnPopulateMesh 原始顶点出发=无累积；平置快速路径不细分（非形变态零开销）；TMP glyph 跨度小不细分（误差恒亚像素+meshInfo 归 TMP 管理加不了顶点）。**同理泛化：一切「位移顶点做非线性形变」（Keystone/桶形/翻页/liquid 效果）在 UGUI 里都必须配网格细分，否则贴图必然弯折。**附：「真 GPU 透视」在 Overlay UI 里做不动——**Overlay 画布永远渲染在一切相机画布之上**，卡搬去透视相机画布必被原 UI 盖住；真透视=全项目 UI 画布栈转 ScreenSpaceCamera 大手术（docs/18 返修十首条）。

**坑⑪ 位移场/形变场的「锚点」挂在 pivot 上——pivot 非居中的宿主整个场随之偏置（2026-10-26 决策九十二①手牌报障实锤「中心点判定疑似上移，鼠标在卡顶转幅小、卡底转幅大」）**：Warp 位移场原点原取 `root.position`（=pivot 世界位）——**战斗手牌 wrapper pivot=顶边中点**（行定位用，anchoredPosition 沿顶锚挂行），透视场锚在卡顶边：悬停卡上半（pivot 附近）网格零形变、下半最大=「转幅上小下大」，观感即「零点/中心被上移」。与壳缩放无关（归一化与位移场都是局部空间数学，等比缩放不变）；pivot 居中宿主（Card.prefab/按钮）中心=pivot 故无症状=病灶只在非居中 pivot 宿主显形。**修法=场原点改锚 rect 中心**：`HoverTiltEffect.透视原点世界`（`rt.rect` 中心经 `TransformPoint` 当前姿态变换——倾斜中随卡面旋转，保持与「绕中心旋转」的深度场对称）；基点选取通则=**一切以 transform 几何为基准的视觉场（位移/缩放/光泽），锚点取 rect 中心而非 pivot——pivot 是布局定位语义位，宿主为定位方便可以把它放任何地方**。

## §164 段播错峰槽逐命令不区分类型——隐形命令把可见弹字推深（2026-10-23 决策八十七 B1 修复实锤「出战芭芭拉后每回合多等一段」）

**坑① 每条命令各吃一个 0.12s 槽，不管它有没有演出**：`PlaySegmentCoroutine` 命令循环原实现 `stagger += CommandStaggerSeconds` 无条件逐命令累加——即时应用类命令（元能/理智/附着/RemoveBuff/发放/SkillCast 等）不产生任何 playback 却照样推进槽位，把后面的弹字命令起跳时刻越推越深。回合结束段是重灾区：发射序治疗排末段（伤害→附着→元能→理智→…→治疗），两侧光环每我方单位四条命令只有治疗可见——实测 121 条命令的回合末，末段治疗起跳在 ~10 秒处，段门（`foreach playback → yield` + ack）等最后一条弹字才放行。**修法=循环头快照 `playbacks.Count`，只有产生 playback 的命令才推进 stagger**（弹字间节奏不变，纯隐形槽位剔除）。教训泛化：**任何「按命令数排程」的节拍层，槽位消耗必须与该命令的可见演出对账**——看不见的命令不花时间，否则命令流规模增长（新系统/新 Buff/新建筑）会静默拖长全部段。

**坑② 拍时刻 0 值与「未设置」歧义（已知未修，B2 搁置——2026-10-23 拍板）**：光环逐层拍=「第 i 层时刻 i×0.15s」设计上层内多目标应同拍——层 1+ 正常（launchMs>0 客户端到点齐跳），**层 0 的拍=0 被 `launchMs>0 ? LaunchDelayOf : stagger` 三元当「无命中时刻」回落错峰槽排队**，层内同拍在层 0 失效（层 0=多数光环常态层）。将来嫌层 0 弹字仍散再修：区分「0=立即」与「未设置」或给层 0 显式拍；**两层绝不合并弹**（拍板④逐层各弹一次）。

**坑③（诊断方法论）「结算同时」≠「回放同时」**：Host 回合末一瞬全算完（同时结算拍板），客户端却按命令流逐条排程——用户感知「光环奶同时进行怎么会等很久」的真答案是回放层传送带。战斗节奏类报障先拆「Host 结算时长/客户端段播槽位数学/段门等待」三层再归因；段结构取证=%LOCALAPPDATA%\Tuanjie\Editor\Editor.log 的 `[TurnResolver] [Segment turn=N slice=M speed=S cmds=C]` 行（无时间戳无命令明细，构成按规则推演）。

## §165 战术感知被探索账本独占+锚锁定战略目标——AI 无视近敌直奔核心（2026-10-23 实战报障实锤「敌方凯亚看见了我方凯亚且更近，却直奔协议核心」）

**坑① 感知唯一入口的半径低于历史拍板的语义半径=语义被静默架空**：迷雾批（追拍三）把 AI 感知唯一入口收在探索账本（探索视野仅 1~2 格），而决策三十一眷属 v7「攻击视野内才追」与 J-4「自身攻击视野内无普通敌才推核心」都建立在攻击视野（5）上——雾局下这两个条件在账本口径里**永远读不到 2~5 格的未探索近敌**，拍板语义不是被限制而是被杀死：J-4 每回合判「无视野敌」核心插队直奔、v7 追击域失效（观察局实锤：d=3 我方凯亚不在锚集）。**教训：给「感知」收唯一入口前，先枚举全部历史拍板的感知半径语义（追击感知/探索揭雾/开火目标各自几格）——入口半径小于语义半径时，语义等于删除而非降级**。修法=BattleHeuristics.PerceivesEnemy（雾账本可见或**自身**攻击视野内，视距源=决策单位本体——勿做团队共享视距：安柏攻击视野 24，共享=她的视距团溢出杀死迷雾）；战略层（威胁图/战力比/对手档案/开火目标）维持账本口径=雾的牙齿。

**坑② 锁定「战略目标」=僵尸承诺**：E-3 移动锚锁（防多锚贪心振荡）不排除敌方核心——任何推过核心的伙伴把核心锁进 `_lastMoveAnchors` 后，**新进入视野的更近敌永远排在锁定核心之后**（J-4 只在「无视野敌」时才把核心插到锁前；有视野敌时锁优先——与 J-4 注释「视野内有普通敌=原最近敌锚序零变化」直接矛盾）。**教训：防抖锁定的收益域=「同类目标间的小幅摆动」；锁每回合都被独立机制重估的战略目标（核心=J-4 重插）=把战略决策固化成永久承诺。判断一个锚能不能锁：它是否已有每回合续位机制——有就永不入锁**。修法=RememberMoveAnchor 排除 IsCore（E-3 防振荡语义保留给非核心敌锚，与眷属 v7 无锁对齐）。

**坑③（方法论）行为读数方向歧义时，证据下沉到决策输入层**：近敌与核心同向（都朝西）时「朝谁移动」的行为分类天然混向——观察局探针把取证下沉到**决策输入层**（FindEnemiesByDistance 锚集 + IsUnitVisibleTo 返回值 + 反射 `_lastMoveAnchors` 锁值），「d=3 的单位不在锚集」一发实锤，比行为推演可靠一个量级；再配合逐步解除变量（手动揭账本/清锁）三步隔离，单局内同时锁定两个病灶并验证修复（A 相位 d=3 接战 / B 相位 d=6 恢复推核心=边界保留 / C 相位回 d=3 重接战）。全案=docs/18 决策七十九追记九；设计侧=docs/active/44 §10。

## §166 浮点乘积平局位×容差顶界×比较未取整——尾段守卫漏判 path[path.Count] 越界炸死回合协程，执行阶段永久卡死（2026-10-23 实战报障实锤「回合 17 执行阶段卡住」）

**坑① 三因叠加的浮点边界陷阱（B5 原发、潜伏一个月、零配置门槛）**：ProjectileResolver.FirstContactTime 的尾段守卫 `t0 >= totalSteps * stepT` 与消费方 `seg = FloorToInt(t0 / stepT + 1e-4f)` 不同源。MoveStepSeconds=0.18f 下 k=7/14…（float32 平局位）的 `k*stepT` **存入 float 变量取整为低侧值**（1.25999999），而**比较表达式经 JIT 按未取整的高侧积求值**（1.26000005）——探针实锤 `stored >= k*stepT` 同值自比较恒 **False**。于是敌方 mover 路径恰 8 格（totalSteps=7）时：第 7 窗 `segEnd=(6+1)*stepT` 落盘 1.25999999 → 第 8 窗守卫 `t0 >= 7*stepT` 按高侧积判 False **漏判**走进 else → `t0/stepT=6.99999952` 被 **+1e-4f 容差顶成 seg=7=totalSteps** → `path[seg+1]=path[8]` 越界。实测必崩组合=路径 Count∈{8,12,15,16,20,23}（33 组），**现役全部投射物（双箭 0.26/0.91、水球 0）全中招**——任何「同片投射物+敌方 7+ 格长距离移动」即触发；此前一个月未炸只因长路径移动罕见，建筑批塞满棋盘+长绕行后才首次踩中。**异常炸死 ResolveTurnCoroutine → 段不再产出、回合永不结束——执行阶段无提示永久卡死**（画面静止，仅控制台一条 ArgumentOutOfRangeException；客户端侧零报错）。

**坑② +1e-4f 容差是承重结构勿删，修法=守卫与消费方同源**：容差防的是平局位 `segEnd==t0` 的零进展死循环（删掉它 k=7 处会从「越界崩」变成「无限循环冻结」）。正解=把尾段判定改判消费方表达式自身：`int seg = FloorToInt(t0/stepT+1e-4f); if (seg >= totalSteps) → 尾段`（PositionAt 既有安全模式——它从来就用 seg≥Count-1 判界零事故）；边界 1.8e-5s 内的 t0 归尾段=位置误差 1e-4 格不可见。**通则：凡「守卫比较浮点边界、消费方 floor/ceil+容差重算同一边界」的结构，mulss 存储取整与比较未取整在平局位必然失配——守卫必须复用消费方的取整后值**。**复现/验证技法（可复用）**：反射 Invoke 私有静态方法 + 枚举 (launch×pathCount×maxT) 全组合——不复现整局即拿到必崩输入集与修复后 1092 组零崩溃；卡死现场活体取证=exec_runtime_script 读 TurnNumber/_pendingActions/运行时 SkillData 时轮值（当场分辨磁盘值≠运行值）。

## §167 Export/Localization CSV 是滞后快照——取文案真值以资产/git HEAD 为准（2026-10-24 建筑描述参数化批实锤）

**症状**：建筑描述参数化批用 `Export/Localization/UnitDescription.csv` 提取风味句作更新基准——写回后把 10-23 改名批的五语言风味「总部/總部/headquarters/本部/Штаб」回退成「营地/camp/キャンプ/Лагерь」。根因链=**10-22 批导出的 CSV 停在旧文案，10-23 改名批改了资产却未重导 CSV**——CSV 只是「上次导出时刻的快照」，任何在它之后改过资产的批都会让它变成误导源（本批审查结论「骑士团风味=营地」正是被它带偏）。

**How to apply**：①审查/取样文案的**唯一真值=本地化 .asset 资产或 `git show HEAD:` 提取**（桥脚本 GetEntry 或 node 解码资产均可），CSV 只当参考；②**任何批次改了本地化条目后必须重导对应 CSV**（反射调 LocalizationCsvTool.ExportTable 同款配方）——漏导不只留脏 CSV，还会给下个批埋回退地雷；③用 CSV 做对比基线前，先抽 1~2 条与资产现值比对确认未滞后再消费；④顺带勘正：gic-localization skill 旧口径「先导出再编辑 CSV」防的是**导入覆盖**方向的风险，**导出侧同样有陈旧风险**，两方向都要防。

**提取资产现值的配方（node 解码 \uXXXX）**：`git -c core.quotepath=false show HEAD:Assets/Localization/{表}_{lang}.asset` → 按 `- m_Id: <枚举值>` 行取下一行 `m_Localized:` 值解码——注意条目行形态带列表破折号（`- m_Id:`，正则须含 `-\s*`），与 SharedData 的键行不同。

## §168 表现协程持 UnitView 跨 yield 的拆件窗口（守卫族）+AI 升命候选域漏排建筑（2026-10-24 观察局三局实锤：终局在途伤害数字协程×2 MissingReferenceException；升命候选日志混入 `KnightsOfFavonius/FavoniusCathedral C0→C1` 靠平票侥幸未中）

**症状①（客户端崩溃）**：探针 2 终局段（核心被摧毁消散）`BattlePlayer+<PlayDamageCoroutine>d__153.MoveNext () (BattlePlayer.cs:1585)` 连抛 2 次 `MissingReferenceException: The object of type 'UnitView' has been destroyed`。根因=**表现协程把 UnitView 引用跨 yield 持有**：`PlayDamageCoroutine(view, delay, …)` 先 `WaitForSeconds(delay)`（投射物命中延迟可达 ~1s），期间同一单位被 Death/消散命令拆件（0.45s 淡出→Destroy），yield 归来继续访问 `view.IsFogHidden/ApplyHpDelta/transform.position` 即炸。**同族全部命中**：PlayEnergyDeltaCoroutine（LaunchDelayOf 延迟窗口同构）、PlayMoveCoroutine/PlayBlockedBumpCoroutine（补间 lambda 逐帧触 view，单位移动中死亡即炸）、PlayProjectileThenDamageCoroutine（`casterView.ProjectileOriginWorld` 与 `target.transform.position` 兜底分支）。**修法=守卫族**：delay yield 后 `if (view == null) yield break;`（Unity 假 null 覆盖已销毁对象）；补间 lambda 内 `{ if (view != null) view.ApplyPosition(…); }`；finally 段 `if (view != null)` 再触；投射物 `to` 兜底加 `target != null ? … : _board.CellToWorld(command.cell)`。**A/B 验证**：被动 P1 同命令流终局——修复前 T12 终局段 2 次异常，修复后同局零异常+3s 后置等待清白。

**症状②（AI 候选域）**：`PlayerQuotaBrain.EvaluateUpgrades` 只过滤 `starLevel<3`——**「3★+」写的是星级意图、漏了 unitType**：3★ 建筑（骑士团总部/大教堂）混入升命候选并与角色同分（观察局 T24 实证 `升命候选 KnightsOfFavonius C0→C1 分=66`、`FavoniusCathedral C0→C1 分=66`，靠 tracker 先到先得的平票才没选中）。选中后果=以 `deployCell=核心格`（升命候选的占位落点）走**部署链**烧摩拉——甚至把新建筑叠到核心格上。Host 侧升命分支本有 `data.unitType != UnitType.Building` 防线（决策八十六⑦），AI 候选域必须同口径：`if (data.unitType == UnitType.Building) continue;`。

**附（同局观察结论，勿再当 bug 修/排查）**：①`[EffectCompiler] xxx 目标无效（Uxx），行动落空` 出现在 AI 延奏目标于**本回合更早的片**被打死时——片前快照按片新拍（TurnResolver L147 片前快照），尸体=合法拒绝，WYSIWYG 语义非 bug（AI 选了残血目标属观感问题）；②延奏选西风骑士（蒙德阵营 Character 型眷属）**合法**——docs/07-势力机制/蒙德.md「全图任意一个我方角色」；③眷属「锁」（冻结）回合被 FamiliarBrain.DecideAll 的 CanAct 过滤正确缺席；④召唤骑士落点=总部自身格（互不阻挡语义，`TrySummonAtNearestCell` origin 优先）——骑士叠在建筑上起步=预期。

**观察局方法论坑（复用）**：连续 `exec_runtime_script` 观察局之间**必须 `unity_editor stop`**——上一局的 BattleScreen 若还在 Play 态，新脚本的 `FindObjectOfType<BattleScreen>` 会拿到**旧 session**（探针 5 首跑误读旧终局 3.5s 假完成，还顺带开了一场无人值守新局）。开局前等 SceneTransition 锁的老坑之外，加这条「先清场再开新局」。

## §169 环墙核心判「真不可达」→敌方骑士全员 DecideOne=null 原地挂机（2026-10-24 用户 2v2 暂停局活体取证实锤「队友和敌人的西风骑士都在挂机」——1v1 探针测不出的几何病灶）

**症状**：2v2（用户+AI_2 同队 A vs AI_1+AI_3 队 B），AI_2 的四名骑士（U62/U68/U82/U86）**全部一动不动站在召唤格 10+ 回合、DecideOne=null、不进眷属决策名单**。根因链=**建筑 AI 把自家核心四邻铺满**（AI_1 核心 (12,2) 四邻=旗帜 (13,2)/教堂 (11,2)/猎鹿人 (12,1)/(12,3)；AI_3 核心同构全堵）→ `BuildApproachField` 的 goals 集（=目标十字邻格中「可通行+无占」的格）**为空** → 多源 BFS 无源 → `dist[from]<0` 判「真不可达」返回 0 → 眷属脑对两个核心全拿 0 步、可感知的非核心远敌（雾账本可见但在攻击视野 5 格外）又被 CR 式视野门设计性跳过 → **全目标缺席 → null → 挂机**。1v1 探针不复现是因为基地环墙要凑满四块才触发，双方 AI 疯狂建设的 2v2 才自然凑齐（用户首次报障时 1v1 观察局三局全绿是对的——不是用户看错，是几何没凑齐）。雾「贴身 1 格账本揭开自愈」链也被环墙打断：骑士永远贴不了身，账本永远揭不开。

**修法（攻城墙环扩展）**：goals 一圈全堵时**逐环外扩**——被堵邻格（占/不可行）自身的十字邻格（可通行+无占）也入目标集，直到找到可用格（受地图边界天然约束，expanded 防重+guard 兜底）。语义=**贴墙格就是墙单位自身的攻击位**：骑士站定 → 下个选择阶段探索账本揭示墙单位（雾自愈链恢复）→ 此后挥棒拆墙（环墙单位 HP 实测下降）→ 破墙后核心恢复可近。**有任一开放邻格时本块零行为变化**（只在 goals 全空时触发）——1v1 稀疏基地/普通单位围杀场景全零扰动；对「单位被四个敌人围死」同理受益（贴围杀者=其攻击位）。消费面=FindApproachFirstStep/FindApproachStraightSteps 全通（眷属攻击/核心锚定+伙伴 fallback 两脑）。

**验证（2v2 复刻局，T1-T24）**：敌双核心 T13 起环墙 4/4 触发完全同构几何，**全程 A 队骑士 null 数=0**；U24 从 (4,11) 推进到 (10,12) 顶墙挥棒，U38/U48/U53/U56 贴墙后挥棒/全力挥棒连发，**环墙单位 HP 逐回合实测下降**（U19 150→96→80、U31 200→166，被教堂奶回再被打——攻防拉锯成立）；敌我骑士双向交战无站桩；24 回合 4 人局零异常。

**顺带观察（勿当 bug 修/后续拍板项）**：①2v2 双核心等距时眷属核心锚定在等距线上小步游移（实局 U54 类 (11,10) 漂移）——与伙伴脑「锚翻转振荡 hysteresis」挂账同族（docs/11），眷属侧是否加迟滞窗口待拍板；②敌骑士「在自己基地驻扎防御」在观感上也像挂机（用户报障的敌侧成分）——实际是在打入侵者，修复后攻方破墙会打破这种静态。

## §170 编辑器域 Destroy 非法=ReplayRunner 拆单位静默泄漏+完整局观察批与新回放基线（2026-10-24 完整对局批实锤：49 回合 2v2 打穿终局零异常后，回放回归跑出 34× "Destroy may not be called from edit mode!"）

**症状**：完整局回放回归（ReplayRunner 编辑器域 headless 重放）后控制台 34 条 `Destroy may not be called from edit mode! Use DestroyImmediate instead.`——`BattleSimState.RemoveUnit` 的 `Object.Destroy` 在编辑模式=**警告+静默不销毁**（场景对象泄漏：每回放一次漏一批 LogicUnits 下的单位物体）。修法=**双域销毁**：`if (Application.isPlaying) Destroy(go) else DestroyImmediate(go)`——Play 域维持 Destroy 勿改（DestroyImmediate 播放态会打断协程/在途引用）；BattleSimState 无 `using UnityEngine` 须全限定 `UnityEngine.Application`。验证：重跑回放回归 **PASS 138 段/6607 命令逐条一致+终局一致，零警告**。

**完整局观察批结论（49 回合 2v2，212s=4.3s/回合，B 队破核正常终局）**：①骑士 null 全程≈0——仅 T25/26 己方崩盘瞬间 A 队 1 名骑士缺席一回合、T27 自愈（v8「全部敌不可达=缺席」设计语义内，勿当 bug 修）；②**攻城链端到端首次实证**：B 方逐回合系统性拆除 AI_2 环墙（建筑 12→11→…→5 座）→ 破墙后 T49 核心掉血至亡 → 终局——§169 修复的「贴墙→揭雾→拆墙→攻核」全链在真实完整局成立；③P1 核心无墙被 B 骑直取（T26 亡）——玩家裸奔核心的代价具象，实机有建筑防御时可对照；④教堂把核心从 169 奶回 600（治疗对建筑生效拍板语义复验）；⑤AI 建筑恒 ≤12 座（3/种×4 类上限内）；⑥零执行超时（ProjectileResolver 卡死修复保持有效）。

**新回放基线**：`Replays/battle_20261024_075805_336668631.jsonl`（4.98MB，49 回合含 over 行，录制时已含本日三修）——ReplayRunner 回放 PASS，**docs/11 挂账⑦「回放基线重录」就此销案**；后续改命令流/脑层/经济参数的批次沿用「改后重录」纪律。

## §171 2v2 单玩家核心倒下→回合永久截断在首个攻速片：恒真状态查询被用作流程截断判据（2026-10-24 用户暂停局报障「号令安柏往右走无反应+不号令也挂机」——日志+代码+活体探针三验定案；修复=docs/18 决策八十九）

**症状**：用户 2v2（0+AI_2 队 A vs AI_1+AI_3 队 B）T40 AI_1 核心被击毁后：安柏（弓=速度 30 档）自主挂机、玩家号令移动零反应；同时全场速度 30/10 档单位行动绝迹、经济发放/骑士召唤/配额脑日志绝迹、场上冻结 buff turns=1 永不递减——但回合照常推进、40 档骑士/凯亚照常行动、战斗永不终局。

**根因链**：`TurnResolver.ResolveTurnCoroutine` 四处 `if (_sim.AnyCoreDestroyed()) yield break;`（部署段后/物品段后/每攻速片后/即时段后）——AnyCoreDestroyed=「任一玩家战败」是**持久状态**（核心倒下后余生每回合恒真）；回合后胜负广播 `CheckBattleOver` 却是**队伍口径**（一队核心全灭才终局，2026-10-12 联机批多人化）。两判据分家未同步：1v1 逐点等价、2v2 裂成「核心一倒→此后每回合只结算首个攻速片（40 档最高速在降序片首）」——30/10 桶永不结算（玩家号令走普通 SubmitAction 按行动者攻速分桶=随桶静默丢弃）、即时队列永不排空、TURN-END 段（经济/Buff 计时/建筑效果/解冻）全部停摆，而 CheckBattleOver 因队友核心仍在永不下发终局=无限跛行。**同日上午完整局观察（P1 核心 T26 亡后 T27~T49）实为同款跛行**——观察焦点全在 40 档骑士未暴露。教训：**「观察对象行为正常」≠「回合流程完整」，段结构（多片+TURN-END 是否持续出现）才是流程健康的直接证据**。

**修法**：`BattleSimState.IsBattleDecided()`=CheckBattleOver 广播口径严格同构（有登记核心且恰好一队存活；互灭=零队不截断防再落同坑）；TurnResolver 四处改用；AnyCoreDestroyed 保留为单玩家口径查询+文档勘正。1v1 零变化。

**取证技法（可复用）**：①段结构判读——`[Segment turn=N slice=M ... TURN-END]` 五段俱全 vs 塌缩（单片化/部署段独走/TURN-END 绝迹）直接定位「哪一回合开始流程残废」；②活体探针读胜负族三件套（AnyCoreDestroyed/IsPlayerDefeated×player/HasLivingCore×player）定位「谁的核心倒了+战斗为何不终局」；③上交日志（`[BattleHud] 上交：...`）与施放日志（`[BattlePlayer] 技能施放：...`）对照——上交在而施放绝迹=行动进了不被结算的桶。

**通则（状态 vs 事件语义）**：**「X 已发生」类持久状态查询不得直接用作多回合流程的截断/终止判据**——它为真后每轮都触发截断，流程永久残废；截断判据必须回答「当下是否该停」（=下游终局判定的口径同构）。同族：AI 静态注册表用 T1 重入判据在秒弃调试局失效（§155）。

**乱码/工具坑再实证**：Editor.log 中文行 rg/PS 管道 GBK 乱码→node fs.readFileSync utf8 清洗提取为正解；search_file_content 对 .codely-cli/ 路径受 ignore 层静默零命中（tmp 取证文件必须 read_file/原生 rg --no-ignore 消费）。

**验证技法补（回放差分=截断类缺陷的判别利器，2026-10-24 决策八十九批实证）**：修复后用 ReplayRunner 跑「旧代码录制的基线」——期望 FAIL 且首差异点恰=旧流截断处（本案第 115 段：录制跳 T26 单片 vs 回放继续 T25 slice=2 speed=30），段数差=被截断的段总数（138 vs 211）——一张 diff 同时证明「旧流确实被截断」与「新流完整恢复」，比复刻观察局快且确定（回放同步泵 <2s）。另：AnyCoreDestroyed 实现遍历 _units 主人集合——**全单位覆灭的战败玩家不出现→被漏检**（裸核心玩家=旧代码下唯一不触发截断的形态；修复后队伍口径与有无存活单位无关）。观察局僵局注记：2v2 中 P1 部署三伙伴抱团放权=零接触 60 回合僵局（无敌环境死水挂账的又一样本，勿当本修复回归）。

## §172 冻结/尸体停摆停在「从未渲出首帧的黑 RT」=整幅动作片画布冻成长方体冰块（2026-10-25 用户报障「敌方凯亚被冻结了，怎么表现是长方体冰块，概率很小，大部分时候正常」；修复=UnitView 停摆守卫）

**症状**：被冻结单位偶尔显示一块**横长乳白半透明矩形霜块**罩住角色+地面（截图矩形比例≈1.9:1=霜袭画布 3062×1620 的宽幅比例，角色只占画布中下部一小块、底座红白圆盘透出）——而非正常「霜化只贴身体轮廓」；持续整个冻结期；绝大部分冻结表现正常。

**根因链**：霜化形状门（FrozenFrost.cginc `shapePresent=step(0.003, baseAlpha)`，§111 绿幕整幅霜块修复件）按「当前帧抠色 alpha」判身体——**纯黑帧过不了 ChromaShape 暗部门（g>60）→ 全幅 shapeAlpha=1=整块画布被当身体**。黑帧唯一长期滞留机制=**冻结/尸体停摆 Pause 停在首帧落地前**：①并发同片施放（敌我双凯亚镜像对轰同一段）后到方从 ActionRtPool 懒建**私有 RT=新分配恒黑**（共享 RT 被先到方租走）；②霜袭瞬发段命中时刻≈段首=冻结状态恰落在后到方常驻播放器 Play 后、首帧渲入 RT 前（warm 解码器 1~2 帧窗口）；③UnitView.Update 停摆块 `isPlaying→Pause` 无首帧判据→黑 RT 被冻住=暂停的播放器永不再渲帧，整个冻结期不愈；④解冻恢复判据 `rp.frame>0` 对停在 frame=0 的播放器恒 false=解冻后仍黑矩形（次生症状）。PlayActionVideo（常驻/非驻留两分支）与 SwitchToIdleLoop 三处就地 Pause 同病（冻结状态先于该单位自己的施放命令视觉落态时可达）。移动循环片同构可触发（同片并发移动）。

**修法**：停摆守卫 `CanHaltNow(vp)=isPlaying && frame≥1`（frame≥1=首帧已落 RT，与 WaitForFirstFrameThenShow/大厅视频预热批同判据）——Update 停摆块（主播放器+常驻播放器）与 SwitchToIdleLoop 就地停改走守卫；PlayActionVideo 常驻/非驻留两分支冻结态不再就地 Pause（恒 Play，交 Update 守卫在首帧后停）——≤几帧延迟在霜化 0.9s 蔓延窗口内不可感。顺带治愈：解冻恢复 frame>0 从此恒可满足（「中途冻结→解冻续播到回切」设计语义恢复）。

**通则**：**「暂停媒体播放器」类停摆必须保证被显示的 RT 已渲出至少一帧**——新分配 RenderTexture 内容未定义（通常全黑），黑帧经任何「按像素判形状/身份」的 shader 门（抠色/阈值/亮度门）都会整幅误判；`VideoPlayer.frame≥1` 是本引擎「首帧已呈现」的可靠判据（三处既有消费方同源）。黑帧霜化整幅与 §111「绿幕整幅霜块」同族但根因不同：§111=形状门缺失（有效帧背景被冻），本条=帧本身全黑（形状门正确但输入坏了）——shader 门修复对坏输入无能为力，须在数据源侧保证。

**复测清单**：①敌我同角色镜像对轰中冻结后到方（原报障场景）——霜化只贴身体、无矩形冰块；②常规冻结（非并发场景）表现不变；③冻结中单位动作片定格当帧、解冻续播到回切正常；④动作片中变尸体=定格该帧灰显非黑矩形。

## §173 「保存基值→改→还原」型状态切换的脏基值锁定：一次性快照在对象生命周期不匹配时永久锁死脏值（2026-10-26 维度切换「切回主世界只剩血条」报障实锤）

**症状**：切地脉视角再切回主世界，全部单位主体不渲染、只剩头顶血条（暂停局活体探针定案：8 单位渲染器全 enabled 但 `isVisible=false`；相机 cullingMask=-1537 与捕获基值 `_origCameraMask` 同值、双缺 bit9(BattleMain)/bit10(BattleLeyLine)）。

**根因链**：相机 mask 隔离原实现=「首次切换一次性捕获基值 `_origCameraMask`→此后每次 `mask=基值&~非当前维度层`」——**捕获那一刻相机已被改脏**：场景序列化 mask=Everything（开局干净，脏值只能来自运行期）→上一场对局切过维度后退出，旧 `OnDestroy` 只退订事件**不还原 mask**→相机对象跨对局存活（场景复用/沙盒重开等路径）→本场首次维度切换把脏值当「原始基值」捕获→bit9 从此永久丢失（切回主世界 `mask=脏基值&~bit10` 救不回）。头顶条/伤害数字=Overlay 画布不经相机 cullingMask→照常显示=「只剩血条」指纹。

**判读技法**：全部渲染器 enabled 且覆盖旗（迷雾/维度隐藏）全 false 而画面仍缺→先查相机 cullingMask；「相机当前值==捕获基值==缺维度位」=脏捕获铁证（正常态捕获基值应含全部维度位）。

**修法**：改**幂等重算**——每次切换=从**当前** mask 剥掉全部维度层再点亮当前维度层（无捕获、无还原依赖，相机携带任何历史脏值都一并自愈）+ `OnDestroy` 补退出还原（mask 归位主世界视角同式+底色还原——相机跨对局存活也不带脏值入场）。

**通则**：凡「保存基值→改→还原」型状态切换，基值捕获必须与被改对象**生命周期严格同源**（谁改谁还、同场必还原）；被改对象可能带着历史状态入场时，一律改幂等重算（每次从当前值剥掉自己管理的全部位再点亮目标值）。与滚动视差「缓存 authored 基准再叠加」铁律（缓存侧）互补——缓存基准的前提同样是「基准在对象生命周期内不会被外来的同型修改污染」。

## §174 覆盖旗「建场初始化」缺口：晚入场对象漏设意图旗=Overlay 消费方恒显（2026-10-26 地脉视角「凭空出现两个血条」报障实锤）

**症状**：地脉视角点完成选择看执行播放，出现两个无实体的悬浮血条（暂停局探针定案：68 条头顶条中 U111/U113 两条 soul=False/dv=MainWorld/IsDimensionHidden=False 且条激活——其余存量单位全 dh=True 条隐藏；同场两个灵魂 U79/U112 幽灵立牌可见属正常非报障对象）。

**根因链**：`UnitView.IsDimensionHidden` 是渲染件+头顶条+伤害数字共用的维度意图旗（ApplyRenderables 单出口 && 语义）——`SetDimensionView` 切换时对**存量** views 全量重放写旗，但 `CreateView` 建场只给灵魂分支写了初值，**地脉视角期间入场的主世界单位（AI 部署/骑士召唤等执行期生成）漏设**=IsDimensionHidden 恒 false：3D 渲染树挂 BattleMain 层被相机 cullingMask 隐藏（主体不可见），Overlay 头顶条不经相机→BattleOverheadBars.Update 每帧 `!IsFogHidden && !IsDimensionHidden` 重估恒真→条恒显=「凭空血条」；伤害数字/元能数字弹出点门同判据（一并自愈）。

**修法**：CreateView 尾统一 `view.SetDimensionVisible(view.DimensionView == _currentDimension)`（灵魂 DimensionView=SetSoulVisual 落 LeyLine、其余=MainWorld 默认；SetDimensionVisible 幂等早退=主世界视角建场零开销）。

**通则**：意图覆盖旗（迷雾隐藏/维度隐藏/冻结态…）的写入方必须**两口齐全**——「切换/变更时全量重放」+「建场时按当下态初始化」；只做全量重放、漏建场初始化=晚入场对象（执行期部署/召唤/命令驱动生成物）带默认旗入场，**Overlay/屏幕空间消费方（不经相机 culling 的件）恒显**（3D 件反而因 cullingMask 相安无事——视觉分层越全越要查旗初始化）。新增覆盖旗时两处成对出现。

## §175 隐形射线接板（全透明 Image 常开 raycast）=棋盘/手势层点击死区（2026-10-26 决策九十二返修一实锤「手牌区满宽后底部棋盘格无法点击」）

**症状**：手牌区扩满宽（HandCards 1400→3657.143）后底部整排棋盘格点不选；同病根因还拦掉快捷面板区域的棋盘点击（用户点名「不可见背景板不应拦截点击」）。

**根因**：滚动壳的「透明图承射线=拖拽滚动」接板——HandScroll/QuickScroll 节点各挂一枚 **alpha=0 且 raycast=True** 的全透明 Image（接板随壳全拉伸）；它对 UGUI 射线**照样命中**（Graphic.Raycast 按 rect 判、与颜色/可见性无关），手势层（GestureHub）判 `IsPointerOverGameObject` 命中 UI 即吞指针→棋盘点击/选择全灭。接板原宽 980 时只挡中间一窄条（病灶潜伏），满宽后全排格沦陷才显形。

**修法**：两接板 `raycastTarget=False`（Mask/滚动功能不受影响——ScrollRect 拖拽/滚轮靠**事件冒泡**工作：命中卡/行任一 Graphic→事件沿父级到 ScrollRect，不需要壳自身承射线；全库「激活态+alpha<0.01+raycast=True」扫描零残留——DragPlate 非编辑态失活、HandText/SelectFrame 本 False，现状达标）。

**通则**：①**不可见 UI（全透明 Image/空文本 TMP）=射线命中与可见内容无关，凡「背景板/接板」不该拦点击的一律 raycastTarget=False**；②给 ScrollRect 配拖拽接板前先问「内容自身能否承射线」——行/卡自带命中层时接板是多余的死区源；③改动会放大既有隐形接板的覆盖面（宽度/高度/位置变化）时，顺手扫一遍该区域 raycast 现状（`GetComponentsInChildren<Graphic>` 列 raycastTarget+alpha 一眼定责）。

## §176 透明件「件间微序」击穿层边界+高度不参与透明排序=「坐标高于水面却像在水下」（2026-10-28 决策九十三返修二实锤「摩拉堆顶件像在水下」）

**症状**：水边摩拉堆顶部三枚（世界 y 明明高于水面）隔着半透明水面显示=「像在水下」；平移视角更明显。

**根因（两层）**：①**透明排序与世界坐标高度完全无关**——透明材质不写 Z-buffer（防半透明像素挡住后方），透明件之间只按 sortingOrder 数值排（Unity 官方 Renderer.sortingOrder：数值大=近相机；Camera.transparencySortMode：默认按距离排也不按高度）。「堆件位置高于水面」这一几何事实在透明管线里**没有任何表达渠道**。②**件间递减序击穿层边界**：返修一为防共面闪烁给件设 `sortingOrder=−3−index`（顶件 −12），低于水面（−2）→ 水面后画、半透明叠在顶件上；顶件 55° 面内向上恰朝远侧水面伸出，屏幕与水面格重叠。

**修法（HD-2D 路线，调研档案=.codely-cli/webrefs/mora-sorting-2026-10/）**：硬边小件与透明面（水面/雾面）混排时改 **cutout（alpha clip）+ZWrite=1+AlphaTest 队列**（`BattleViewFactory.CreateCutoutUnlitTexturedMaterial`）：件先画写深度，后画的透明面 depth test 自动只在无更近深度处混合——「高于水面=盖住水面」由深度管线机制性保证（Square Enix Octopath/三角战略 billboard 融 3D 场景同构）。**共面重叠件须配法向微偏移防 z-fight**（同平面重叠区深度全等）：件局部 z 分量按 index 单调偏移 0.0025/件（每件独立平行平面，深度差≫深度精度 LSB≈0.00024@z=35；底排最近相机=正确遮挡序）。

**验证方法（可复用）**：隔离渲染对照实验（独立相机+RT+程序纹理）——cutout 金件（近）+透明蓝面（远）重叠区像素=纯金零蓝染（深度剔除生效）；对照组（金件改透明材质+透明面后画）=明显混合色——两态可分辨证明实验装置有效；勿只断言材质参数不断言渲染结果。

**通则**：①**「物体高于透明面应盖住它」类需求一律走 cutout/不透明+深度缓冲，勿用 sortingOrder 手排**——order 是层标不是几何；②给透明件排**件间微序**（−index/+index 类）必须核对结果与全库所有透明层（水面−2/雾−2/盘−1/瞄准0/立牌10/箭矢12）的相对关系——微序击穿层边界=同病；③cutout 化的共面件家族必配法向微偏移（纯共面+ZWrite=z-fighting）；④cutoff 边缘锯齿在硬边图标小件（≤30px）上不可辨，不满意调低 _Cutoff。

**统一现状（2026-10-28 收尾盘点，回答「是否全部 HD-2D」）**：战场表现件两翼架构定案——**贴地硬边 props 家族全量深度管线**（草簇 BattleGrassSway=AlphaTest+clip+ZWrite〔2026-09-27 起先例〕+摩拉堆件 cutout〔本批〕）；**半透明介质与特效/标记层维持 alpha blend+层梯**（水面 BattleWaterFlow〔Transparent-1/Blend/ZWrite Off〕、薄冰、雾面/混沌盖、底座圆盘、瞄准贴片/箭头带、立牌 ChromaKeyVideo/FrozenSprite〔视频抠像连续 alpha 软边——blend 保画质〕、箭矢、OrbitBeams）——Octopath 同构（精灵 cutout、水透明），两翼互补非替代。**cutout 化顺带修复潜在遮挡错误**：旧层梯下「立牌/箭矢在摩拉堆后方却被画在堆前」（order 10/12 > 堆层无法表达几何前后）——现由深度管线正确裁决，立牌/箭矢零改动。

## §177 「需站上目标格」的移动档复用攻击接近场（邻格目标集）+首步方向走满 run=振荡病灶复发（2026-10-28 决策九十三返修三实锤「安柏在摩拉堆右下角左右来回飞、不肯上移一格」）

**症状**：安柏生成于堆 (11,9) 右下角 (12,10) 后，9 回合沿行 10 在 (12,10)↔(7,10)↔(2,10) 左右乒乓，永不站上堆、零采集。

**根因（两病灶叠加）**：①**目标集语义错位**——`BuildApproachField` 目标集=「目标格的十字邻格」（攻击接近语义：站旁边打、敌格本身剔除），采集档把堆格传进去后采集者被引去邻格、**永远站不上堆**（斜邻位 BFS 首步横竖同距皆可）；②**首步方向×走满 run**=眷属 v6 振荡同款（2026-10-03 返修原语注释原话「L 形路径越拐点偏航+越过攻击位不停，下回合 BFS 指回程=左右乒乓，打不进射程就永不收敛」）——走满 run 冲过拐点不减速、越过目标格不停，落点可比出发更远，下回合 BFS 指回程=乒乓。站上目标后无本档候选→其它移动档（逼近锚/推核心）再把单位拽离、下回合拉回=**第二振荡源**。

**修法（三件套，全复用既有原语零新机件）**：①`BuildApproachField`/`FindApproachStraightSteps` 加 `targetCellAsGoal` 参数（默认 false 攻击语义零变化）——true=目标格本身入目标集（可停即唯一 goal；被堵→目标格作环扩展种子=邻格悬停待位）；②移动=**严格递减直线段**（每格 BFS 距离严格 −1、踏上目标格即停不越过=每回合单调收敛，数学上不可能振荡）；③**到达目标后该档移动候选整体让位**（返回 bool 上层消费）——防其它移动档把单位拽离再被本档拽回。

**通则**：①**复用「攻击接近场」前先问目标语义——要「贴着打」还是「站上去」**：目标格可停且玩法要求占据（采集点/地产站/驻留点）必须 targetCellAsGoal，目标格是敌人/不可停才用邻格集；②**BFS 首步只给方向不给步数**——有目标落点的移动一律走 FindApproachStraightSteps 严格递减段（首步×走满 run 在拐点/越点场景必振荡，v6 已判死一次勿再犯）；③**「到达即驻留」类目标必须给该档让位权**（到达后无候选≠驻留——其它档会把单位移走）。
**追拍补充（2026-10-28 同日用户拍板「站住采集的收益远不如用移动来回走」）**：③的让位权**只适用于「驻留=收益上限」的目标**（纯 tag 型采集者：站桩即其 1 采/回合上限）；单位收益结构是「移动路过＞驻留」时（途经配额型安柏：移动来回 3.5~7 采/回合 vs 站桩 1 采/回合）让位反而是错——**按收益结构定档：到达不是终态而是进入收获循环**（途经采集型改「收获档」=枚举移动采集价值最高的一步持续移动，估值与 Host 途经采集同口径：起点离场/终点到达都计、per-堆配额、落点存活堆+1 站立）。**通用教训：给 AI 定「到达目标后做什么」前先算驻留 vs 移动的收益差——勿把「站着」默认当最优驻点行为。**

## §178 静态建筑提取件「顶部大量异样小贴图」=多子网格材质槽错配；3D 建筑接入必须沿用 UnitView 状态链（2026-10-28 骑士团总部屋顶实锤+接入批）

**症状**：GI 提取的骑士团总部模型在编辑器预览中，屋顶与多个面显示大量密集重复的小贴图；用户目检直接报「顶部贴图是大量异样小贴图」。

**根因（不是 UV、不是贴图本身）**：主 mesh `Area_MdBuild_KnightHQ02_Lod0` 含 8 个 g 组/子网格，原提取件只建了 Assembly/Column/Window 三材质并按猜测分派——多个子网格被配上 `Area_MdBuild_Column01`（细节平铺贴图）后按屋顶 UV 重复平铺=密集小图。**OBJ 导出不保存 MeshRenderer 材质槽映射**（只含 mesh/UV），子网格→材质的权威顺序在原始 GameObject JSON 的 `m_MeshRenderer.m_Materials` 里。

**修法（可复用配方）**：①CLI 导出原始 GameObject JSON（`--types GameObject --export_type JSON --names "KnightHQ02"`）；②读 `m_MeshRenderer.m_Materials` 的 PathID 列表（与 submesh 序严格一一对应）；③逐 PathID 在 AssetMap 反查材质名；④再导出各材质 JSON 拿 `_MainTex/_BumpMap` PathID→AssetMap 反查贴图名→CLI 按名提取 diffuse/normal；⑤按八槽顺序重接 prefab（骑士团终表：sub0=Area_Mdcity_Wall09〔贴图=Area_Mdbuild_Wall06〕/sub1=Area_MdBuild_Wall09/sub2=Area_MdBuild_Wall08/sub3=KnightHQ02_Assembly01/sub4=Area_MdBuild_House_Roof_05〔屋顶〕/sub5=Area_Mdcity_Ground15/sub6=Window_Time/sub7=Area_Mdbuild_Stage）。**静态建筑多 g/submesh 不得凭名字猜材质或全铺同一图集**。

**3D 建筑接入陷阱（同批实锤）**：①**建筑模型不得自建独立状态链**——血条/冻结/消散/维度隐藏/点击拾取全在 UnitView 既有单源里，新 `BuildingModelView` 只持模型渲染器/材质实例，状态由 UnitView 驱动（模型挂 root 不挂 55° 倾斜组，保留隐藏 sprite 承载状态链）；②**3D 模型冻结无 2D 霜化 shader**——模型 tint 须独立取冻结冰色（sprite 因 shader 存在保持白 tint，共用同一 tint 分支=模型冻结不变色）；③**消散前材质须一次性切透明混合**（URP opaque 材质 alpha 无效，写 `_Surface/_Blend/_SrcBlend/_DstBlend/_ZWrite`+keyword+queue）；④**模型拾取走包围盒朝相机面片**（`TryGetPaperdollWorldCorners` 建筑分支），勿让既有立牌面片逻辑拿到隐藏 sprite 的 bounds）；⑤**宽度等比缩放按原始包围盒 X**——深度可大于 1 格（1.246），不是错误缩放。

## §179 动画数据自检全绿不等于画面可用：安柏完整模型动作重做最终放弃（2026-11-02 多路线实机视频证伪）

**症状**：完整 TMR 安柏模型的 5 个 SMR、86 根骨骼、47 个面部 morph 与官方材质均正常，但多条动画路线在实际 Game View 中反复出现倒立、躺卧、木桩化、严重拉伸、错位与交替踏步等异常。原生 Humanoid muscle、Ruri muscle→TRS、自研 generic 嫁接及 Hunyuan 生成动作重定向均未得到自然可用画面。最后的 Hunyuan 待机 clip `SMPLH_Animation` 时长 4.9667 秒、130 条绑定、`humanMotion=true`、`isLooping=true`，源/目标 Avatar 也都是 `isValid=true`、`isHuman=true`，实机 MP4 仍是全程倒立拉伸且无有效待机动作，视频验收 FAIL。

**根因与边界**：①模型完整不代表任意动画链兼容——失败集中在 Avatar 参照姿态、骨架语义、坐标/单位与重定向链，不能继续靠修模型材质解决；②`humanMotion`、Avatar 有效、绑定数量、曲线帧表、逐帧 VAD、编译通过和 `AMBER_ANIMATION_ALL_PASS` 只证明数据可解析/可求值，**不证明骨骼在画面中形成了正确姿态**；③曾发现非法 `RootQ` 并删除 Motion/Root、修复帧表恒等与额外 Hips 补偿，仍不能根治，说明局部数据修正不能替代端到端视觉验收；④旧自包含 generic FBX 曾在自身骨架上通过视频，不代表同一 clip 可直接套到 TMR 骨架。

**最终处置**：用户于 2026-11-02 拍板「放弃，收尾」，停止本轮全部动作重建路线；保留完整官方模型，失败动画只作归档，不接入战斗、不作为成品交付。`AmberTMR/README.md` 已标明未验收资产范围，后续不得因文件存在或导入器全绿而误判为可用。

**规范（后续任何 3D 动作路线必须遵守）**：①先做一条待机的最小垂直切片，用实际 Game View 录满「完整动作+一次循环衔接」并检查视频，通过后才扩展跑步/攻击；②目标模型重定向失败时，先让动作在源 FBX 自身骨架上隔离播放，分清「源动作已坏」与「重定向坏」，但源骨架通过仍不等于目标骨架通过；③验收项必须包含直立/脚落地、自然小动作、无拉伸扭曲、循环平顺，禁止用编译或数据断言替代画面；④设置 `EditorSceneManager.playModeStartScene` 后，未保存的场景探针不会随 Play 带入，录制前必须保存目标场景；退出 Play 后活动场景可能是 Boot，恢复/保存前先重新打开 `AmberTest` 并核对场景路径，避免把清理写进错误场景。

## §180 移动循环片（跑步片）归一化与「时轮编辑器看不到移动片」两坑（2026-11-03 凯亚跑步循环批实锤）

**坑一：缩放补偿算错方向（两版都偏大）**。症状=跑步立牌在战场上明显大于待机立牌。根因链：①首版 comp=1.3023 用「裁剪前」768×1024 画布算，落地片裁到 904 高后整体放大 ~13%（裁后必须按 `comp_new = comp_old × 新H/旧H` 重算）；②第二版 1.1497 仍偏大——改用「主体包围盒高」而跑步循环逐帧身高在 730~848px 间波动（腾空/收腿/前倾），中位数天然偏小使 comp 偏大，取最大高也只对上「最伸展那一帧」。**正解=头（深蓝发）宽度锚定**：头围与姿态无关，且是玩家判断角色大小的主锚点，`comp = (idle头宽/idle画布H) ÷ (移动片头宽/移动片画布H)`；凯亚实测 idle 217/1086、跑步 209/904 → comp=0.864275，头围显示比 1.000000。位置偏移按同一 comp 用「脚部中心 x + 全片最低脚 y」对齐待机片。工具=`.codely-cli/tools/paperdoll_move_normalize.py <idle.mp4> <move.mp4> [--anchor=head|height]`（自动抽帧/抠绿/测头宽身高脚位，直接打印 comp 与 offset）。验收=同画布同地面线渲染 idle 与移动片多相位对照图看头围/躯干体量，**只看包围盒高度会漏掉「头大」**。

**坑二：时轮编辑器里没有移动技能的动作片**。症状=新做的 `{角色}_Move` 技能在时轮编辑器里查不到、也没有「动作片校准」栏。根因=`SkillTimelineEditor.FindPreviewSkill` 是**按技能持有的 timeline 反查**（`skill.data.timeline == 当前打开的时轮资产`，兜底按 skillID 名匹配），从 `Common_Walk` 复制来的技能 `timeline=null` → 永远反查不到。**修法=每个要校准的 Move 技能必须挂一个 SkillTimelineAsset**（`Resources/Configs/SkillTimelines/{角色}_Move.asset`：totalTime=片长、aimMode=十字方向、一条 Action 轨 0→片长、cueName 任意）。运行时只消费时轮里的**判定轨/特效轨**（`SkillTimelineQuery.JudgmentClips`/Vfx cue），纯占位时轮对移动距离与结算零影响。打开方式=选中该时轮资产 → `Tools/TG/时轮编辑器`；回读确认=`_asset`/`_previewSkillConfig`/`_previewActionClip` 三者非空且校准区 visible。

**架构口径**：每角色一个 `{角色}_Move` 专属 Move 技能承载跑步片；`Common_Walk` 仍是多单位共享移动技能，**勿把角色专属片挂到共享资产**（一处改全处变）。全配方=gic-paperdoll skill「跑步循环片」节。

## §181 即时制「角色闪烁/瞬移」三写入源打架：补间独占位置 + 连续起步 + 精确落点（2026-11-05 实锤；观察局量化 8→0.19 格）

**症状**：对战中立牌每帧在相距 8~11 格的两点之间来回跳（肉眼「闪烁+瞬移」），移动单位人均 100+ 次 >15cm 单帧跳变。

**取证法（可复用）**：双 AI 观察局内逐帧采样「每视图世界位 + 上一帧位 + 主机 cm 位」，先量出跳变幅度与频次；若幅度是「整格/半格」整数倍 → 有格子锚定的写者；再用**临时写入者标记**（`ApplyPosition(Vector3, string source)` 里存 `LastWriteSource`，各调用点传 "tween"/"formation"/"heal"/"bump"）对每次跳变打印来源——本案一次定案：formation 与 bump 交替。

**三病灶（同时存在，逐层收敛）**：
1. **片尾队形重排拽回格心（幅度最大）**：`RefreshAllFormations` 在每段播放结束重排全场，移动中 `view.Cell` 是「出发时登记的路径终点格心」→已推进的立牌被拽到终点（8 格级），下一帧补间又写回；实时制下多段并发=每帧来回。**修=移动补间独占位置**：`_activeMovePlayback` 内的单位跳过队形重排。**通则：同一 transform 的多套布局/动画系统必须显式让位（活动表），不能靠「后写者赢」**。
2. **补间起点恒为 path[0] 格心**：AI 每 0.5s 重决策、摇杆变向都会重发 Move 命令，每条命令从起点格心重跑 → 已推进的立牌回退（≤半格）。**修=连续起步**：起点取**当前视觉位**，并跳过已走过的路径点。
3. **补间终点=格心 vs Host 精确停点**：连续空间 Host 停在任意 cm 点，客户端却收在格心 → 静止后每秒快照自愈再拉一次=定点瞬移。**修=命令携带精确落点**（Move.hitX/hitY = cm 末 waypoint；客户端补间点列末点替换）。

**配套两修（动画/反馈面）**：
- **循环片同片幂等**：`SetMoveAnimation(true)` 在连续移动中被重复调用 → `PlayActionVideo` 每次 `frame=0` 重播 = 每 0.5 秒跳回首帧（闪烁）。修=记录在播片（`_moveLoopClip`）同片早退。
- **被挡弹回节流（三件）**：持续顶墙时每 0.5 秒收一条校正命令 → 每次重播探出/弹回=原地抖。修=①落位前与停点距离 ≤15cm（已在停点）不播；②逐单位冷却 0.9s；③**弹回协程接入移动世代**（新 Move 命令一到即让位）——第③条是最后 0.45 格级抖动的真凶：弹回协程原先不认世代，与新生代补间交替写同一 transform。**通则：任何「一次性位移表现」协程都必须与被它打断的常驻补间共用同一世代/活动表**。

**队形锚点模型**：`UnitView.FormationAnchor`（权威位）+ `ApplyFormationOffset(offset)`——偏移叠加在真实站位上，不再以格心为基准；**任何「运行时叠偏移」的组件都必须缓存权威基准再叠加，不得直写绝对值**（同 §135 既有铁律）。

**验证口径**：修前/修后同配置观察局对照（最大单帧跳 8~11 格 → 0.65 格且仅出现在撞墙弹回帧；>15cm 跳变从移动单位人均 100+ 降到全场合计 5 次/25s）+ 新回放基线回归 PASS（679 段/25299 命令）。**多写者编排顺序**：先修「独占位置」（formation 让位），再修「连续起步」与「精确落点」，最后给弹回加「世代让位+逐单位冷却」——每层单独观测，数量级逐层收敛（8~11 → 1 → 0.65）。

## §182 Tuanjie `.meta` 的 guid 畸形＝脚本被整份静默忽略（症状是「文件明明存在却 CS0246」）（2026-11-06 帧同步分支接手实证）

**症状**：合并外部（无 Unity 环境）写的新代码后编译报 `CS0246: 找不到类型/命名空间 X`，而 X 的 `.cs` 文件就在磁盘上、内容与命名空间都正确；重新 refresh / 重新导入都救不回。

**根因**：`.cs.meta` 里 `guid:` 值不是本项目合法形态（合法只有 **32 字符明文** 与 **56 字符加密** 两种；坏例=44 字符，来自在 Unity 外部手写/复制的 meta）。Unity 在导入时报：

```
The GUID inside '<path>.meta' cannot be extracted by the YAML Parser.
The .meta file ... does not have a valid GUID and its corresponding Asset file will be ignored.
```

**该脚本根本不进编译域**——所以不是「类型没写对」，而是「文件不存在于编译」。

**判定**：`AssetDatabase.AssetPathToGUID(path)` 返回空串 = 未被导入（同名 `.meta` 存在也不算数）。批量排查=扫描 `Assets/` 下所有 `.meta` 的 `^guid: ` 值长度，`∉{32,56}` 即畸形。

**修法**：确认该 guid 在场景/prefab/资产中零引用（纯代码/枚举文件天然零引用）后**删除 `.meta`**，让编辑器重建。有序列化引用（组件、ScriptableObject 类）的类型不能删——那种情况才需要 `FormerlySerializedAs`/重新挂载。

**教训**：外部写码交付（Mac 等无 Unity 环境）时，`.meta` 必须由 Unity 生成或明确不入库；**接手第一件事是扫 meta 长度**，比重读业务代码更快定位「神秘 CS0246」。

## §183 帧同步输入批「等到应用该 tick 才广播」＝客户端必迟到；定序必须在广播前（2026-11-06 F1 时序实证）

**症状**（若不修）：LAN 双端从第一个含输入的 tick 起就漂——客户端只打印「输入批迟到丢弃」，因为收到 `InputBatch(tick=T)` 时它已进入或越过 T。

**根因**：Host 在 `ApplyDueInputs()`（**应用该 tick 的时刻**）才 `HostSend` 整批。同一墙钟时刻客户端也在跑 tick T，网络再快也只能在 T 之后到达；设计稿写的是「输入批必须在 targetTick 之前到达，Host 至少提前 1 tick 广播」。

**修法**：入队标脏（`_dirtyBatchTicks`）+ 每 tick 末尾 `FlushInputBroadcasts()` 提前广播（只发改动过的 tick、丢弃 `tick <= CurrentTick`）。AI 行动在 tick T 内生成 `targetTick=T+1`，当拍末尾即发出，客户端仍有完整一个 tick（50ms）窗口。

**定序配套**：客户端「保序不重排」，所以 **Host 必须在广播前排序**（比较器抽单源 `CompareInputs`，结算前再排一次幂等）——否则广播发出的是入队序、结算用的是排序序，两端序不同=必漂。

**验证**（可复用）：编辑器域无头自检 `Tools/TG/帧同步管线自检（输入批时序）`（6/6：入队不广播 / 提前一 tick / 单批一次 / 定序 / 迟到丢弃 / 双端开局同构 hash 一致）——不需要 Play Mode，真实 `RTSFlowController` + 合成 Sim 即可。

## §184 「贴地/站位」类 cm→world 换算写死 Y=0 ＝ 全场立牌陷进地下（2026-11-06 实战报障「立牌全部陷进地下」+ 用户实机验证通过）

**症状**：对局进行到某个时刻后，**全场所有立牌**一起沉到地块下方（半格），头顶血条/伤害数字仍浮在正常高度（Overlay 屏幕空间件不跟随 3D 位置）。

**根因**：`BattlePlayer.BoardCmToWorld`（cm 连续位→世界坐标，`BattleCell.zero` 格心为原点）把 Y 写死 `0f`——那是**地块预制体底面**，而地块是有厚度的 3D 块（`TileTopHeight = 0.5`），单位该站的是**顶面**。该函数被四处写入源消费：P4-E 被挡停点校正 / 同格移动终点 / 被挡弹回 home / **每秒快照位置自愈**——最后一项最致命：快照自愈每秒比较「权威位」与视图位，0.5 的固定落差恒判为漂移，于是每秒把全场立牌拉回 `y=0`，观感就是「所有立牌一起陷进地下」。

**现场判决式**（下次同类问题直接套）：`UnitView.FormationAnchor.y == 0` 而 `BattleBoard.GetVisualSurfaceHeight(该格) == 0.5` ⇒ 唯一作者就是这段写死 Y 的换算（正常运行时队形锚点 y 必等于表面高）。

**修法**：Y 改走表面高度单源 —— `_board.GetVisualSurfaceHeight(BattleCell.FromCm(xCm, zCm))`（与 `BattleBoard.CellToWorld` 同口径，水面/薄冰含波峰带）。

**教训**：①「贴地/站位」类世界坐标 helper 一律从**表面高度**起算，不得写死任何常量 Y（同族=§176 摩拉堆埋进地形块）；②同一空间量的多个消费者（视图建场 / 停点校正 / 快照自愈）必须共用**同一个**换算函数——本例正是共用才让一处错值污染全场；③`BattleHud.CmToWorld` 里同样的 `y=0` 是**正确的**（它只服务地面平面上的相机跟随/方向线），不要"顺手统一"成表面高度。

## §185 后期卡顿：AI 热点原语的「每次 new List/排序/拼字符串」＝分配风暴；摊平必须有界窗口且错开节拍 tick（2026-11-06 后期卡顿批，两轮实测对照）

**症状**：对局后期（单位数 100+）周期性掉到 6fps，帧 p95 400~570ms、max 780ms。**秒拍结算本身只有 7ms、快照 0.4ms、hash 0.3ms**——卡顿全在 AI 决策侧。

**归因（先量再改）**：临时 `BattlePerfProbe`（`Stopwatch.GetTimestamp` 包住每个节拍入口、每 5 秒打 avg/max）一轮定位：`FamiliarBrain.DecideAll` **740~866ms/拍**、`CompanionBrain.DecideAll` 210~247ms、`ResolveAiActions` 55~71ms。**profiler.\* 自定义工具本次未注册、`ProfilerDriver.GetHierarchyFrameDataView` 反射调用抛异常——工具链不可用时直接上 Stopwatch 探针，别纠缠。**

**四个算法级病灶（都是「原语每次调用都重建」）**：
1. `FindAttackAim` 对**每个可见敌**跑一次 `PredictAimTargets`，后者内部再扫全场 + 每次 2~3 次 `JudgmentClips`（每次 `new List` + 排序）= O(可见敌 × 全场)。
2. `RTSPathfinder.FindPath` **每次寻路**都重建尸体阻塞集：复制全单位 id + 排序 + 逐单位拼 `"x,y"` 字符串——后期每拍上千次寻路。
3. `BattleSimState.SortedUnits()` 每次调用 `new List` + 排序——AI 单拍上百次。
4. `CompanionBrain` 威胁图门控 O(队 × 单位²) 双循环，且每次内层都 `SortedUnits()`。

**修法（先剪枝/去重，后摊平——顺序不能反）**：判定轨**单次查询**同时得射程与投影轨（取代 `DirectionRangeCmOf` 的 2~3 次）；**射程剪枝**（圆心距 > 射程 + 目标半径 + 裕量 ⇒ 首接触恒不成立，直接跳过）→ 眷属单拍 866ms → ~25ms；`FindAttackAim` 加可选 `enemiesIn` 复用可见敌集，眷属单次决策三档（爆发/战技/移动）共用一份；`SortedUnits` 加缓存 + 注册/移除置脏（返回**共享只读快照**，调用方禁改写）；`CorpseCellsOfTick()` 按 `CurrentTick` 缓存；威胁图门控改**单遍聚合 feedTeams** 再单遍建图。

**摊平的正确形状**：`FamiliarBrain.DecideAll(sim, turn, phase, span)` 按「候选序号 % span == phase」切片，流程侧 `RunFamiliarBrainWave()` 在节拍后 4 个 tick 内摊完 1/4；**每单位仍每 0.5 秒决策一次，只是决策时刻错开**；且**必须错开节拍 tick 本身**（伙伴脑/揭雾/配额脑都在该 tick，叠加=单帧峰值）。

**实测对照**：眷属 12~28ms/片、伙伴 42~65ms、帧 p95 90~230ms、最坏 150~430ms、p50 7~23ms。

**教训**：①**先剪枝再摊平**——只摊平不剪枝则总工作量与分配不变，GC 照样拖死；②**摊平必须有界窗口**：改成「每 tick 决策 1/N 候选」（全程逐 tick）实测触发 tick 追帧螺旋，p50 反而劣化到 275~376ms——挂到每个 tick 的工作会被追帧乘性放大；③凡「AI 每拍调上千次」的原语（`FindEnemiesByDistance` / `PredictAimTargets` / `FindPath` / `SortedUnits`），内部**任何** `new List` / `Sort` / 字符串拼接都是分配风暴源，优先消除；④**剩余主因是分配率驱动的全量 GC**（300 帧内 gen0/1/2 同升 18 次、堆 ~1.1GB、帧中位 121ms）——要根治得做去分配改造，光调算法不够；⑤单位数会因「无限召唤 + 尸体常驻」单调增长（60 秒即 112 单位），属设计层上限问题，需产品拍板。

## §186 热点函数里的「逐候选重算循环不变量」＝单函数吃掉 1/4 帧预算（2026-11-07 伙伴脑实测：85.8ms → 31.7ms/拍，fps 25 → 45）

**症状**：后期 100+ 单位时观感是「秒级卡顿」，实际量到的是**帧耗时**——帧均 25.5ms、fps 15、周期性掉到 5~6fps；而秒拍结算只 7ms、快照 0.4ms、hash 0.3ms。

**归因路径（每一层都用 Stopwatch 探针量，勿跳层猜）**：`CompanionBrain.DecideAll` **85.8ms/拍** → 90% 在 `ScoreUnitCandidates` → `ScoreMoveCandidate` **3.5~4.2ms/次**（每秒被调 70 次）→ 其中 **95% 在 `TryOfferSupportPosition` 12.2ms/次**（每秒 19 次）。

**根因（同一个模式重复三次）**：站位评分器「圆盘枚举候选格」的循环体里，每格都在重算**与格无关**的东西——

1. `CollectVisibleEnemies`：每格 `new List` + 全量枚举 + 逐敌迷雾判定；
2. `BattleHeuristics.AttackRangeCmOf`：每格一次判定轨查询（内部 `new List` + 排序）；
3. `SupportStanceOf` / `NearestEnemyDistance` / `EnemiesInAuraAt` / `SelfPreservePenalty`：每格重扫全场敌集（后者还额外 `SortedUnits` + `PerceivesEnemy`）。

半径 40 格的圆盘≈5000 格 × 每次几十到上百单位 → 单次评分 12ms；而其中几乎全是**重复劳动**。

**修法**：把循环不变量提到循环外，打包成 `SupportScoreCtx`（`Visible` 可见敌集 / `Stance` / `StanceNoThreat` / `AttackRangeCm`）一次构造，`ScoreSupportCell` 改为消费 ctx；被复用的原语统一加 `XxxFrom(sim, visible, …)` 重载（旧签名保留并委托，其它调用方零改动）。

**实测**：`TryOfferSupportPosition` 12.23 → **1.9~2.2ms**；`ScoreMoveCandidate` 3.66 → **0.7~0.8ms**；`CompanionBrain.DecideAll` 85.8 → **31.7ms**；帧均 12~15ms → **5.4~5.6ms**；fps 25~33 → **42~45**；110 单位稳态 **46fps**（同日首测同规模 5~15fps）。

**教训**：①**先量到「哪个函数 / 单次多少 ms / 每秒几次」，再动代码**——本次四层细分（DecideAll → ScoreUnitCandidates → ScoreMoveCandidate → TryOfferSupportPosition）才落到真凶，任何一层凭直觉都会改错地方；②「枚举候选 × 逐候选评分」的写法必须过一遍**循环不变量清点**：敌集/射程/形态/威胁图引用只要与候选无关就外提，这是最便宜的 5~10 倍收益；③同一原语被多个调用方（伙伴脑申报遍/执行遍、`PlayerQuotaBrain` 候选、`OpponentThreatModel`「对手如我」预测）重复调用时，**先在语义层做缓存**（如 `PathReachable` 的「同 tick 同 (单位, 起点, 终点) 恒定」缓存——位置与占位只在该 tick 开头推进，决策期只读），再谈算法级替换；④这类「零行为变化」改造不改变 AI 决策序列——本次回放基线不受影响，可放心先做。

## §187 「只问能不能到」却每次跑完整 A* ＝ 决策期吃掉全部寻路预算（2026-11-07 眷属脑批：PathReachable 448→147ms/5s，DecideAll 470→137）

**症状**：110 单位稳态帧 p50 11.1ms，但 5 秒窗口里 AI 段累计约 800ms（合 160ms/s）。临时探针（`BattleFamProbe`，Stopwatch 分段、每 5 秒打一行）一次性给出构成：

| 段 | 111 单位（5 秒累计） | 说明 |
|---|---|---|
| `DecideAll` | **470ms** | 8 次 `DecideAll`（2 节拍 × 4 片） |
| ├ `Snapshot` | 17ms | 每片一次 `sim.TakeSnapshot` |
| ├ `DecideOne` | 413ms | 40 次决策 |
| │ ├ `Cast`（爆发+战技档） | 45ms | 含 `FindAttackAim` |
| │ ├ `Enemies` | 59ms | `FindEnemiesByDistance` |
| │ └ `Reach` | **448ms** | `PathReachable` 里未命中缓存的**完整 A\*** |
| `Resolve`（执行期） | 328ms | 其中 `ResolveMove`＝移动启动 A\* 240ms |

**关键判据**：`Reach` 与 `DecideOne` 几乎同量级 ⇒ 决策期时间**基本全花在「这个驻位点能不能走到」上**；而这个判定只需要一个 bool。

**三轮改造（前两轮几乎无收益，正是教训主体）**：

1. **A\* 去字符串键**（`HashSet<string> closed` + `Dictionary<string,Node>` + 每节点每邻居 `` $"{x},{y}" `` 插值 → 格索引 `y*width+x` + 池化结构体节点 + 坐标/h 预存）：只 **-15%**。说明分配不是这条路径的主因（该实现早被 §185 剪枝过）。
2. **open 改二叉堆**（比较键 `(F, g, 插入序)`，理论等价于旧「线性扫描取第一个最小」）：**零收益，且行为漂移**——同 seed 观察局的段结构（`[Segment turn=N slice=M cmds=C]`）与基线分叉。已回退，并在代码注释里钉死原因（「同格多次入 open」场景下堆序与插入序不可交换）。
3. **连通域（本批正解）**：地形与尸体在**同一 tick 内静态**，故按 `(tick, ForceType)` 惰性构建一次连通域标号（BFS，8 向 + 斜向需至少一个直邻可走 + 尸体硬阻塞，与 `FindPath` 同规则），可达性退化为 `comp[起]==comp[止]` 的 O(1) 查表。`Reach` **448 → 147ms/5s**，`DecideAll` **470 → 137ms**（-71%）。构建成本约 0.2ms/次 × 20 tick/s。

**等价性怎么验（最容易翻车的地方）**：写「全图逐格对照」断言——对每个存活单位 × 地图每格，比较 `IsReachable(...)` 与旧口径（`FindPath` 结果非原地）。两条经验：

- ① **对照组必须逐字复刻旧逻辑**。第一版断言忘抄旧 `PathReachable` 开头的「cm 已到即 true」早退，抓出 246 条假阳性（全是 `from==to`）。
- ② **真差异族只有一个**：单位**站在尸体格/不可走地形上**时，A\* 对起点有**豁免**——它不检查起点自身通行性，直接从起点展开合法邻居；而连通域把该格标 0 就判不可达。补上「起点 comp==0 时，改为看目标与起点任一合法邻居是否同连通域」后，**5952~6080 次检查 0 mismatch**。

**教训**：①**凡「只要 bool / 只要排序键 / 只要最值」的判定，先问它是否被实现成了完整求解**——本例每秒数百次「求路径」只为回答「能不能到」，换成「静态图连通分量查表」就是 O(1)，比抠 A\* 内部快两个数量级；②**同一 tick 内静态的量一律可作为缓存维度**（地形/尸体/占位——与 §185 的 `CorpseCellsOfTick`、§186 的 `PathReachable` 同 tick 缓存同族）；③**等价性用全图穷举断言，不要用「看起来一样」**；写断言时先把旧实现原样复制成对照组，别凭记忆重写；④**堆替换线性扫描在「同一元素可多次入队」的语义下不等价**——A\* 允许同格多条 open 项（旧实现 `best[key]` 只更新不删旧的），此时「取第一个最小」与「堆序」不等价，改之前必须想清楚；⑤热路径优化的顺序：**换算法 > 去分配 > 抠常数**（本轮前两轮抠常数合计 <15%，第三轮换算法 -70%）。

## §188 UGUI 的 `GetSiblingIndex()` 是「父级子列表线性查找」——逐帧拿它判断顺序＝O(子数²)（2026-11-07 头顶条批）

**症状**：`BattleOverheadBars.Update` 后期 56~79ms/s（100+ 单位时为本项目视图层最大单项）。该组件早已做过静态门控（相机/锚点/缩放四静止跳过）与元素缓存，但仍每帧有一次 `SortItemsByDepth`。

**根因**：排序后判断「顺序是否真的变了」用的是

```csharp
for (int i = 0; i < _sortBuffer.Count; i++)
    if (_sortBuffer[i].Go.transform.GetSiblingIndex() != i) { changed = true; break; }
```

`Transform.GetSiblingIndex()` 在 UGUI/Transform 层不是 O(1) 缓存值——它要在父级子列表里定位自己。100+ 条时合计约 10⁴ 次索引查找/帧，且每帧都跑（单位在移动 ⇒ 锚点每帧变 ⇒ 必然进排序分支）。

**修法**：维护「上一轮排序结果」的 `List<Item>` 快照，逐项 `ReferenceEquals` 比较（O(n)，纯托管引用比较）。命中则跳过写；未命中才 `SetSiblingIndex(i)` 并刷新快照。**目标状态完全相同 ⇒ 零行为/观感变化**。集合增删（`Register`/`Unregister`/`ClearAll`）时同步清空快照，避免「同长度不同集合」漏判。

**教训**：①**UGUI/Transform 上"读一下当前值"的 API 未必便宜**（`GetSiblingIndex`、`GetChild`、`GetComponentsInChildren` 都是 O(n) 级），逐帧调用前先想清楚代价；判断「顺序/集合是否变化」一律**缓存上一轮结果做比较**，而不是回读引擎状态；②这类「读引擎状态 → 与自己期望比对」的循环，是「renderer 意图态」家族（§176 的 ApplyRenderables）之外另一种容易漏的写法——判据应是**我们自己上一轮写出去的值**，而不是再问引擎一遍；③验证口径：本改动零行为变化属代码级可证（写入序列相同），**不必等观察局帧数对比**——而观察局的 units/turn 本身会随机器负载波动（`MaxFrameDeltaSeconds` 钳制丢时间），不能当严格的等价性证据用。

## §189 「对重复尝试的表现反馈」在决策频率高于反馈时长时必然退化成抖动——正解是删掉反馈而不是调参（2026-11-07 被挡弹回定案）

**症状**：单位持续朝墙/敌推进时，立牌原地高频抖动（0.45 格级），多轮调参（推进距离判据 >15cm、逐单位 0.9s 冷却、弹回协程接移动世代守卫）只能把抖动压到「约 1 秒弹一次」，永远无法消除。

**根因**：即时制下 AI 每 0.5 秒重决策，只要目标不可达就会**对同一点重复下发同一条校正命令**；而「被挡反馈」的实现是「探出→弹回」两段补间（合计 ≈1.3 × 步进时长）。反馈时长 > 决策周期，于是每一次新命令都在上一段反馈中途改写 transform——两个写者交替 ⇒ 抖动是结构性的，不是参数没调对。

**修法**：**整体删除该表现**（协程、Inspector 幅度字段、冷却字典、两个时长常量、调用点全删），被挡即停在下发的精确停点，不做任何位移反馈。对齐 CR/MOBA 的撞墙静默。

**教训**：①设计任何「尝试失败」的表现反馈前先问「这个尝试会被多频繁重发」——**反馈时长必须显著短于重发周期，否则反馈本身成为抖动源**；频率由 AI/输入决定时，安全答案通常是「不给反馈」（状态变化已由位置/血条等既有通道表达）；②「加冷却」是把抖动从每帧降成每秒级别的止血手段，不是解药——冷却只降低频率，不消除「两个写者交替写同一 transform」的结构；③同类候选自查：任何 `OnXxx` 里启动的补间若与周期性重决策同源，都要先算这两者的时间尺度关系；④删除后的空观感要显式登记进「勿当 bug 修」，否则下一个人会当作手感缺失重新加回来（见 docs/18 决策九十五 P6 批追记二）。

## §190 弹性碰撞三坑：绝对禁区锁死单位 / 每侧独立上限抹平质量差 / 移动单位不推=互相穿过（2026-11-08 决策九十六，自开 4AI 2v2 观测局+受控实验取证）

**坑①「绝对不许碰」型守卫会把既成侵入态的单位永久锁死**
- 症状：首测「双静止重叠 74/74 样本、最大穿透 50cm、零收敛」；手动连调 5 次 `UnitSeparationSystem.ResolveTick` 位移恒 0、`sim.SeparationDisplacedCm.Count` 恒 0。
- 根因：落点守卫写成「新位置不得压任何硬挡圆」；而自由落点/召唤常把单位放在建筑 65cm 接触距之内（既成事实）→ 任何方向都非法 → 该单位永远分不开。
- 修法：改「不许比现在更深」——`RTSMovementSystem.HardPenetrationCm` 求最大穿透深度，判据 `newPen <= nowPen + 2cm`（2cm 容差允许贴边弦向滑动）。
- 教训：**守卫类判据凡是「允许态可能已经非法」的场景，一律用「不恶化」而不是「必须合法」**；取证捷径=活体直接调静态方法看记账字段（`SeparationDisplacedCm`），比看画面快且能区分「没跑」与「跑了但被拒」。

**坑②「每侧各自上限 + 多次迭代」会把质量差抹平**
- 症状：受控实验里权重 4:2 应产生位移 2:4，实测 4:6。
- 根因：每侧都按 MaxDisplace=4cm 封顶 → 深度重叠时两侧同时顶上限；加上 2 次迭代各吃一次预算 → 轻者被单单位累计上限截断、重者照常吃到两轮份额。
- 修法：限流挂在**每对总量**（`MaxSeparatePerTickCm=6`，再按反质量切给两侧）+ `Iterations=1`（同对每 tick 只结算一次）。复验 4:2 → 2cm:4cm。
- 教训：**给分离/分流类系统限流，先想清楚限的是「每侧」还是「每对」**；松弛迭代是收敛手段，不是重复施加预算的手段（同对多轮会把权重语义吃掉）。

**坑③「移动中不推」= 两个都在走时互相穿过**
- 症状：含移动方重叠最大 43cm（≈完全重合），跨队单位对走直接穿过去。
- 根因：为避开客户端在途补间双写，曾把移动中单位当 tick 视为不可推 → 双方都在走时直接跳过分离。
- 修法：移动中单位照常按质量被推；客户端把推挤当「续跑」——`BattlePlayer.PlayMoveResumeCoroutine`：世代替换旧补间 → 先 ≤0.15s 滑到权威位 → 沿直线续跑到原移动目标（不重复计 `_meaningfulActionInFlight`，旧补间仍持令牌）。改后双移动对最大穿透 43→3cm。
- 教训：**推挤/校正类命令必须让客户端「续跑原目标」而不是「另起一个补间」**——两个补间同帧写同一 transform 就是 §189 的抖动同源病；续跑走直线即可（推挤只有厘米级，终点一致）。

**坑④空/地分层与「建筑很硬」的边界**
- 单位有 `ForceType` 却曾不参与碰撞分层：飞行单位会与地面单位互推、还被建筑挡住。落地=`IsAirborne`/`SharesCollisionPlane`，分离与推进阻挡共用；建筑只挡**同层**（追拍「建筑不应当阻挡到飞行」，实测飞行×建筑重叠 6 对=越过生效）。
- 教训：**「某配置不生效」多半是消费方没读它**——加碰撞维度（层/体积/重量）时把「谁读它」列成清单，别只改一处。




## §191 纸片人素材批（芭芭拉）——首尾锚去重 / 审核拦截 / 绿幕漂色 / 时长压缩四坑（2026-11-08）

**坑①`first_last_frame` 同图双锚被去重 = 尾锚静默失效**
- 症状：把同一张绿幕首帧 URL 传两次做首尾双锚，生成片开头与锚一致、随后**单向缓慢变形推进**（实测包围盒高 1048→1072 单调、`d(首,末)=2.0` 远大于相邻帧差 0.13），整片不存在可循环段（全段回绕比 ≥2.7×）。
- 根因：服务端对重复 URL 去重 → 实际退化为 `first_frame`；模型从锚出发后自由漂移，末帧不受锚约束。
- 修法：**循环片改 `first_frame` + 强循环语义**（写明「周期≈2.5s、末帧姿态与首帧一致、可无缝循环」），实测回绕差分 0.14 vs 相邻 0.18 = **0.76×** 合格（凯亚 0.53× 同档）。动作片本就单锚，直接 `first_frame`。
- 教训：**「双锚不等于双锚」——锚点 URL 相同的请求按单锚处理，验证要看首尾差分，别信参数名。**

**坑②两张「仅字节不同」的近似图 = 内容审核拦截**
- 症状：为绕开坑①，复制首帧改文件名当尾锚 → `content blocked by moderation`（code 1026），3/3 必拦；甚至同 prompt 的纯 `first_frame` 请求也偶发被拦。
- 修法：不要造「肉眼相同」的双图；审核拦截**失败不扣积分**，改措辞重试即可（本轮战技共 2 次误拦，第三次过）。
- 教训：**审核是逐请求的，不是逐会话封禁；被拦先改写描述重试，别以为是账号/素材问题。**

**坑③绿幕背景漂色（绿→黄）**
- 症状：整片后半段背景由 #00FF00 变黄/变亮，运行时 `ChromaShape` 把背景判成主体 → 整幅脸/片状。
- 触发：带「祝福/演唱/气泡/光辉」这类语义的动作描述更容易出现。
- 修法：prompt 增「背景铁律：从第一帧到最后一帧始终同一个纯绿 #00FF00，颜色绝不改变」+把动作改成**纯机械肢体描述**（抬手→推送→收回），实测不再漂；验收加**四角像素采样**（`corner=(1,246,0)` 全片恒定）作为硬门。

**坑④动作片镜头推近 / 脚出画**
- 症状：动作片（战技/爆发）模型常自行推近（实测 H 1048→1216，`bbox.bottom` 贴到画布底=脚被裁）。
- 修法：prompt 写明「人物大小从头到尾完全一样、绝不推近、绝不裁掉头顶或脚部」；验收用**逐帧主体高序列**（漂移 >5% 或 bottom 贴边即判废），不要只看抽样帧。

**坑⑤缩短施放时长：一律改「播放速度」，禁止裁片尾**
- 症状：把 5.17s 动作片裁成 3.0s 入库，实际播放只演到动作中段，收势/回待机缺失（用户 2026-11-08 纠正原话「你不应该裁剪来使时间变短，这直接导致了动画没有播完，你应该采用加速的做法」）。
- 修法：素材**整段保留**，`动作片播放速度 = 片长 ÷ 目标施放时长`，`timeline.totalTime = 目标时长`。本批：战技 5.167s→2.00s（2.583×）、爆发 5.167s→3.00s（1.722×）。
- 边界：循环片例外——待机/跑步按**回绕口径选「完整一个周期」**当循环点（那是选循环点，不是压时长）。

**坑⑥归一化锚点不能只认一种发色**
- `paperdoll_move_normalize.py` 的头宽判据是「深蓝发」（凯亚批），金发角色（芭芭拉）恒 0 → comp 退化成噪值（首测 0.671 = 明显偏小）。
- 修法：改用「顶部带/白色帽饰宽度」或「动作片片头帧主体高」做锚（`.codely-cli/tools/barbara_normalize.py`、`calib_action.py`）；判据颜色条件必须按角色重写，勿复用。

**坑⑦Assets 下 mp4 被外部句柄占用时无法覆盖，但可以改名**
- 症状：`ffmpeg -y` 与 `File.Copy`（含编辑器内）均报 `Permission denied` / `being used by another process`，持续数十秒不释放（非 Unity 持有：编辑器内拷贝同样失败）。
- 修法：`Rename-Item` 旧文件（rename 需要 delete 共享位，通常允许）→ 写新文件到原名 → 删除旧文件+旧 meta。验证：`Get-Item` 长度与导入后 `VideoClip.length` 双确认。

## §192 批量改写 Unity Localization 文案两坑：折叠标量解析吞字段 / 子串替换误伤单词（2026-11-08 即时制文案清扫批）

- 症状：①自写脚本逐行解析 `*_en.asset` / `*_ru.asset` 读出的值尾部多出 `m_Metadata: m_Items: []`（把后续 YAML 片段当成本地化文本，进而误判「值里有 metadata」）；②英文 `turns → seconds` 替换后出现 `reseconds to Lisa`（`returns` 被拆）；中文先替换「每回合→每 2 秒」再兜底「回合→秒」会产出「每个秒」。
- 根因：①Unity Localization 的 en/ru 值是 **YAML 折叠普通标量**（无引号、续行缩进 ≥4 空格），只取首行/无终止条件即把后面的 `m_Metadata:` 一起折进值；②子串替换无词边界，且长短片段顺序错误。
- 修法：①解析折叠标量时遇到下一行以 `m_` 开头或 `- m_Id:` 必须终止；更稳的读法是走 `StringTable` API 而非解析文本；②英文先替换带占位符/短语的长片段，最后兜底用词边界 `\bturns?\b`（或不用通用兜底），改完立刻全表复扫 `回合`/`ターン`/`\bturns?\b`/`\bход`。
- 取证教训：改完必须 refresh 域重载后再按 keyId 重新导出复验（同域读回不算数）；替换脚本对每条命中打印 before/after，并对「未命中」逐条确认是否真的无需改（本批英文 3015 因大小写漏网一条，靠终扫发现）。

## §193 立牌朝向双病灶 / 立牌尺寸主体占比 / 回放 harness 批 tick 口径（2026-11-09 报障三连修）

**① 朝向「往左走仍朝右」= 两处叠加，且都源于 direction 载荷退化**
- `Move` 命令的 `direction` 由 `RTSMovementSystem.BuildCmMover` 用「起点→首路点」算；2026-11-05 P5-D 把 A* 首路点改成**精确起点**（修 AI 零推进）后，`DirectionOfSegment(start,start)` 走 `dx==dz==0` 兜底 → **恒返回 Right**。
- 移动技能（`Kaeya_Move`/`Barbara_Move`/`Common_Walk`）也走 `BattleCommandType.SkillCast` 分支，其 `direction` 同样恒 Right，且命令序在 Move **之后**（日志实锤 `[Facing] U6 … LEFT` 紧接 `技能施放：U6 → Kaeya_Move 方向 Right`）——刚翻好的朝向又被改回右。
- 修：`PlayMoveCoroutine` 改按**实际位移**判左右（落点 `hitX/hitY` − `FormationAnchor`；无落点退 path 首末格），判据=`|dx|≥5cm 且 |dx|≥0.35|dz|`（横向占优才翻，纯上下恒不翻）；`SkillCast` 分支**跳过 SkillType.Move**。移动小步每拍只剩十几厘米，阈值取大（曾用 25cm）会永远不翻——这是第一版修完仍 4.4% 的原因。
- 量化：观察局 2v2 四 AI，移动帧朝向正确率 **4.4% → 87.2%**（向右 89.5%）；残差=施法朝 aim 合法覆盖。

**② 立牌尺寸不能拿 bbox 主体高当尺度锚**
- 立牌动画的「主体像素高÷片高」随**姿势**变（跑动屈腿、抬手都会缩短/拉高 bbox），拿它推 comp 会得出「凯亚跑动片小 20%」的错误结论——等高等比对照图目检可见其头身反而更大（该片 comp 0.864 已按头宽压过）。
- 头宽也不稳（双马尾/帽檐/披风会被并入顶部带）。判尺度一律用**等高等比对照图**（裁剪主体→同高缩放→并排）目检，不要用单帧 bbox 数字下结论。
- 本次只做跨角色身高归一：`UnitData.额外缩放`=设定身高÷185（安柏 0.854/凯亚 1.0/芭芭拉 0.865），新增 `UnitData.立牌主体占比`=待机片主体占片高（安柏 0.809/凯亚 0.973/芭芭拉 0.973），视频 quad 高=0.55×额外缩放÷主体占比（底边仍贴地），头顶条锚点继续用 0.55×额外缩放。实测 quad：凯亚 1.131 / 芭芭拉 0.978 / 安柏 1.161，各自 × 主体占比 ≈ disp（=真实身高）✓。

**③ 回放 harness「AI 批不在节拍窗」= 校验口径过期（非录像坏）**
- `ReplayRunner` 原要求每批 `submitTick % AiBeatTicks == 0`，但 2026-11-06 起的**眷属摊平波**（`RunFamiliarBrainWave`，节拍后 1~4 tick 各一片）本来就落在 81/82/91…；多 AI 玩家时伙伴脑批也会 +1/+2。
- 修：索引校验只保留「同一 tick 不得多批」，主循环改为**按录制 tick 精确应用**批（`RevealFog` 仍只在节拍 tick），原先只在 `%10` 窗口消费会让这些批永不应用。
- 复验：1v1 双 AI 完整局（seed=20261109，65s/1303 tick）回放 **PASS 1363 段 / 7520 命令 / hash 65 拍 / 终局一致**，双跑一致。

**④ 附带实证**：芭芭拉战技时轮 `startTime` 0→0.8 后，录制里她的投射物 `Damage.launchMs=800`（4 个单位共多条），凯亚仍 260/910——时轮→`RateSeconds`→`ProjectileEffect.LaunchSeconds`→`Damage.launchMs` 链路口径无误。

## §194 视频 quad 比例三处写入口打架：朝向翻转把移动片压扁到 63.8%（2026-11-09 用户报障「选中敌方芭芭拉，动画明显被左右压扁」）

- **症状**：移动中的芭芭拉立牌左右压扁。运行时实测 `AvatarVideo.localScale=(-0.407915, 0.977903)`，宽高比 **0.41713 = 待机片 448×1074 的比例**；而当时实际在播移动片 `barbara_run_loop`（624×954，宽高比 0.65409）——横向被压到 **63.8%**，与上一节刚修的朝向批同属「移动片显示」链路。
- **根因**：`UnitView` 有三处各自写 `_avatarVideoFlip.localScale` / `localPosition`：
  ① `PlayActionVideo`（正确）：宽 = `baseScale.y × 当前片纵横比 × comp`；
  ② `RestoreIdleVideoSurface`（正确）：回待机用 `baseScale`；
  ③ `ApplyFacing`（错）：翻朝向时**直接写 `baseScale`=待机片比例**，还把动作片的位置偏移一起清零。
  `PlayMoveCoroutine` 调用序是 `SetFacing()` → `SetMoveAnimation(true)`，但后者在移动循环态对同片**幂等早退**（2026-11-05「角色闪烁」修复，防每 0.5s 重播跳首帧），于是「朝向翻转那一次」被 `ApplyFacing` 写坏的待机比例，此后没有任何路径再纠正 → **整个移动段压扁**。纯上下移动不触发翻朝向，故症状表现为「左右走才压扁」。
- **修法**：抽单出口 `ApplyVideoQuadSurface()` + 「当前在显片」状态（`_surfaceClip / _surfaceScaleComp / _surfaceOffset / _surfacePacked`，`_surfaceClip=null` 表示待机片）。换片（`PlayActionVideo` 登记）、朝向（`ApplyFacing`）、回待机（`RestoreIdleVideoSurface` 清状态）三条路径统一走此方法，朝向翻转只改符号；位置偏移同源镜像。待机分支仍用 `baseScale.x` 原始比例，零回归。
- **验证**：编辑模式单元断言（构造 `UnitView`+quad，注入实测 base 值 0.407915×0.977903、移动片 comp=0.961、offset=(-0.021,-0.042)）——A 待机 → 0.41713 ✓；B 移动片朝右 → **(0.61469, 0.93976) = 0.65409** ✓；C 移动中翻朝向左 → `(-0.61469, 0.93976)` 比例仍 0.65409、偏移同步镜像 ✓；D 回待机 → 0.41713 ✓。`unity_editor.refresh` 0 错（仅 `PetTtsClient` 既有 CS0414 警告）。
- **通则**：**「基准态比例」与「当前播出内容比例」必须分开存**。只要同时存在「换内容」与「改镜像/姿态」两条独立写入口，任何一条用基准值覆写，都会在另一条的重设被幂等早退跳过时把坏状态固化成整段视觉错误。给 Transform 写 scale/position 的路径一律收口到「按当前在显内容重算」的单出口，幂等守卫只允许放在单出口内部。

## §195 字典元组 out var 在短路条件里「未明确赋值」= CS0170；投射物自转只许写旋转不许写位置（2026-11-09 芭芭拉水弹批）

- **症状**：`bool has = key != null && dict.TryGetValue(key, out var v);` 之后用 `v.spin` 编译报 **CS0170 Use of possibly unassigned field**。原因=短路求值：`key == null` 时 `TryGetValue` 根本不调用，`out var v` 未赋值；元组是结构体，编译器要求「所有字段明确赋值」才能读。
- **修法**：先 `var v = default((Sprite sprite, float scale, float spin));` 再 `bool has = key != null && dict.TryGetValue(key, out v);`。
- **投射物自转实现要点**（`Battle/View/ProjectileSpinner.cs`）：飞行位置由 `BattleViewTween` 逐帧独占写入，自转组件**只写 `transform.rotation`**，两者互不干扰；基座（相机朝布告板四元数）由创建方传入，组件只叠 `Euler(0,0,角度)`；角度 `Mathf.Repeat` 有界（长局不涨成浮点大数）；`OnEnable` 归零 → 箭池复用不复用上一条的相位。
- **池件开关纪律**：同一对象池件服务「有自转」与「无自转」两类弹射物——自转组件常驻、按本次配置 `enabled` 开关 + `Configure()` 重配；**不要 AddComponent/Destroy 反复增删**，也不要让禁用态组件继续每帧写 rotation（会让落地插土等姿态动画失效）。
- **自转弹射物不做飞行方向对齐**：圆形/无朝向素材按相机朝向布告板即可；沿用「按飞行方向旋转到四向」会让水球每段飞行都瞬间摆到某个角度，观感像抽搐。

## §196 换姿势立牌：SpriteRenderer 换 sprite 不改缩放（画布必须同高同锚）/ 静态立牌路径的主体占比折算与头顶锚点分离（2026-11-09 西风骑士素材包·决策一百零一）

- **前提**：`SpriteRenderer.sprite = other` **不会重算 transform.localScale**——换图后画面尺寸 =「新 sprite 的像素 × 同一世界/像素比」。由此三条硬约束：
  ①**两张图必须同画布高**（本例 1088）才是同 px→world 比例，否则换图瞬间人物会跳大小；
  ②**脚底线必须同位**（本例内容底 y=1074）——否则「突进」会额外叠一层上下位移；
  ③**画布中心锚必须一致**：SpriteRenderer 恒用 `pivot=(0.5,0.5)`（画布中心）绘制，`SetFacing` 的 `scale.x` 负值也是**绕画布中心**镜像。若攻击图的人物中心不在画布中心（宽幅突刺必然如此），必须在生成后处理时把「人物头心相对画布中心的偏移」做成与待机图**同值**（本例待机 +12px → 攻击图也 +12px），否则左右镜像会让人物横向跳位。
- **宽幅姿势的画布扩宽公式**（脚本 `.codely-cli/tmp/knight-paperdoll/normalize_attack.py`）：按**头宽锚定**缩放（k=待机头宽/攻击图头宽，本例 153/92=1.663）→ 脚底对齐 → 宽度取「两侧各留 8px」的最小偶数解（本例 1224×1088）。**别用 bbox 高度当锚**：突刺时人体高度天然压缩（本例内容高只有站姿的 71%），按高度对齐会把人物放大成巨汉。
- **静态立牌路径也开始吃 `立牌主体占比`**：`sprite 画布高 = 0.55 × 额外缩放 ÷ 主体占比`（以前只有视频路径折算，静态立牌留白直接白矮一截）。**但 `_avatarDisplayHeight` 必须恒=主体真实高**（`0.55 × 额外缩放`）——它是头顶血条锚点、纸片半高、投射物出箭原点的基准；把折算后的画布高塞进去，安柏这类留白多的立牌血条会凭空飘高 20%（视频路径早就靠「锚点不折算」避坑，静态路径照抄同一分离）。
- **程序化立牌动作的三条实现纪律**：
  ①**位姿单出口**：跳动（移动）与突进/前倾（攻击）都只经 `ApplyPaperdollPose()` 合成后一次写入 `localPosition/localRotation`——两条独立写 transform 的路径必然互相覆盖（同族坑 §194）；
  ②**绕脚底而非绕中心**：旋转 sprite 后补 `(−h/2·sinθ, −h/2·(1−cosθ))`（h=画布高，θ 已含朝向符号），否则立牌像绕腰折断。推导：绕点 P=C+(0,−h/2) 旋转的等价位姿 `C' = P + R·(C−P)`；
  ③**朝向符号随镜像翻转**：Unity TRS=T·R·S（先 `scale.x=-1` 镜像再旋转），同一世界旋转角在镜像态视觉反向——「朝行动方向前倾」的角必须乘上手朝向符号，否则往左打时立牌反着倒。
- **性能**：位姿写入口先比值再写（`localPosition` 差 < 1e-10 且四元数点积 ≈1 则 return）——上百个静态立牌单位逐帧无谓写 transform 会触发整棵子树的矩阵重算。
- **触发点语义**：移动跳动挂在既有 `SetMoveAnimation(bool)`（BattlePlayer.PlayMoveCoroutine 片起止，零命令流变化）；攻击突进挂在 `SkillCast` 分支的「无动作片」else（时长取 `skillData.timeline.totalTime`，回落 0.42s），**Move 型技能不触发**。视频单位 `_paperdollAction=false` 调用即早退。

## §197 懒建对象把「尚未注入的 [Autowired] 依赖」固化进闭包 = 整局静默 / 项目语音与 BGM 同响度听不见（2026-11-10 战斗语音首测）

**症状**：战斗语音系统编译通过、配置齐备，实机却一句都不出。

**病灶 A（逻辑）**：`BattlePlayer` 在 `Update` 首帧调 `EnsureVoiceDirector()` 建件，构造时把 `_unitConfig`（`[Autowired]`，要到 `Bind()` 里的 `Context.Inject(this)` 才有值）作为参数传进 `BattleVoiceDirector`——创建那一刻是 null，之后**永久 null**，`Request` 首行 `if (_config == null) return;` 全部早退。活体探针：`directorNull=False`（确实建了）但 `cooldownEntries` 始终 0。修=建件前判依赖是否就绪（`if (_unitConfig == null) return;`，Update 每帧重试）+ `Bind()` 末尾显式补建一次。

**通则**：凡「懒建 + 构造时捕获注入依赖」的组合（管理器/调度器/缓存器），构造前必须确认依赖非空，否则会把 null 固化；注入点（`Bind`/`Initialize`）要主动补建一次，不能只依赖 `Update` 首次调用。

**病灶 B（响度）**：语音播了也听不出来。实测 `ffmpeg ebur128`：语音 -12.4~-14.2 LUFS、战斗 BGM -13.1 LUFS——两者同级，人声频段被 BGM/音效淹没。而 Voice 混音通道本身正常（-1.9dB、`playingVoiceSources=1`），容易误判成"没播"。

**处置**：曾实现 dialogue ducking（播语音压音乐 -7dB，实测 MusicVolume -8.0→-14.9dB），**用户拍板「语音不要影响音乐」后整体撤除**。语音素材峰值余量只有 -0.9~-3.4 dB（`volumedetect`），**最多 +2~3dB 就削波**——响度问题不能靠 `AudioSource.volume` 加大解决，只能靠素材侧归一或用户调「语音」音量。

**取证法（复用）**：①`exec_runtime_script` 起双 AI 局 → 反射读 `_voiceDirector`/`_unitNames`/`_cooldown`（有冷却条目=确实播过）+ Voice 池 `isPlaying`；②`ffmpeg -i x.wav -filter_complex ebur128 -f null -` 测 LUFS，`-af volumedetect` 测峰值——两者一起才能判断"是该加音量还是该压背景"。

## §198 建筑立牌三坑：`建筑模型` 与 `立牌图` 并存反而污染头顶锚点 / 尺寸只看「目标高格数 ÷ 0.55」/ 多栋建筑色调必须把上一栋的实测值写进 prompt（2026-11-10 建筑立牌批）

**坑 A：`建筑模型` 与 `立牌图` 不能并存。**`UnitView.Create` 里 3D 模型分支先写 `_avatarDisplayHeight = _buildingModel.DisplayHeight`，**随后 sprite 分支无条件覆盖成 `AvatarHeight × avatarScale`**——两者同时配置时模型照常显示，但头顶血条/Buff 行锚点会按立牌公式算（配合建筑立牌的大 scale 会飘得很高）。要让某建筑改走立牌，必须**同时**把 `建筑模型` 置空再填 `立牌图`。2026-11-10 全项目停用 3D 建筑路径（用户拍板「舍弃 3D 模型方案，统一用立牌」），`BuildingModelView`/`KnightHQ.prefab`/GIBuilding shader 保留为预留。

**坑 B：建筑立牌尺寸=一个数。**静态立牌路径 `displayHeight = 0.55 × 额外缩放 ÷ 立牌主体占比`、显示宽 = 显示高 × 画布宽高比。因此「建筑显示多高」只由 `额外缩放` 决定：`额外缩放 = 目标高格数 ÷ 0.55`（1 格=1.8182，0.7 格=1.2727；两栋建筑同值即同高，与画幅宽高比无关）。前提是图片已按 `alpha>2` 裁到内容框（`立牌主体占比=1`）——**画布底边就是地面接触线，底部留透明留白会让楼浮空**。2.5D 俯视感补偿另用 `立牌前移`（朝相机方向，与协议核心同值 0.25 格）；圆盘与受击判定恒留格心。

**坑 C：多栋建筑「统一色调」光写色值区间不够。**同一段色彩脚本喂两次，第二栋仍会比第一栋偏亮偏黄（实测明度差 9%、石墙 #D2D0C9 vs #BFBFB8）。有效做法=**把第一栋装成后的实测值写死进第二栋 prompt**（石材中位色 + 色相 + 饱和度 + 明度四个数），第二栋一次即对齐（#D5C8B1 34°/0.18/0.84 vs #DBCAB1 35°/0.18/0.86）。验收用像素统计（S<0.12、alpha>0.5 的像素中位色/明度分位），不用肉眼比对。另：建筑立牌要的是**暖调白天**脚本，照抄角色立牌那套中性命冷光会得到「阴天」观感（用户 2026-11-10 报障「太冷色了，没有白天的感觉」）。完整配方=gic-paperdoll skill「建筑立牌」节。

## §199 AI 玩家翻新（2026-12-20）：SwitchOutro 下旧 Enso 号令整段失效 / 离线观察必须对齐 1 决策/秒 / 炼金不可无条件烧永久卡

**坑 A：`SwitchOutroEnabled` 下旧 Enso 号令整段失效。**`PlayerQuotaBrain.EvaluateEnsoSkills` 开头有 `if (sim.SwitchOutroEnabled || !SkillExecutor.CanUseSkills(caster)) return;`——12 月角色切换系统把 Enso 改为「切换角色时退场者对切入者施放」（`ActionType.SwitchCharacter` → `CharacterSwitchSystem.TrySwitchTo` 生成 outro），且 `SkillExecutor.IsActiveSlot` 在 `SwitchOutroEnabled` 下不再把 Enso 视为可施放槽（直接交 `ActionType.Skill` 会被 `ValidateSubmittedAction` 拒绝）。AI 必须改走 `SwitchCharacter` 候选（`EvaluateCharacterSwitches`）；新路径还需要玩家级/同角色节流（防两角色互切每 2 秒无限刷延奏）、最低分门槛（25）、已持有 buff 续层折减（50%）以及 `PrepareAutoSwitch`（操控伙伴前自动切入的延奏触发）同源节流。

**坑 B：离线观察必须对齐真实协程的 1 决策/秒。**真实 `SubmitActionRoutine` 有 `now == _lastSubmittedSecond` 去重（`OnPhaseChanged` 每 0.5 秒触发、0.4s 延迟后同一逻辑秒只决策一次）。离线 harness 若每 0.5 秒调一次 `Decide` 等于 2 倍速（观察到的行动频率、经济节奏全部与真实不符）。正确姿势：每 tick 20 的窗口内只调用一次（如 `tick % 20 == 10` + `lastDecidedSecond` 去重）。

**坑 C：炼金的「无候选兜底」不能一缺摩拉就烧非废卡。**旧兜底只选星级最低/奖励最低的卡且对初始无限角色仅加 100 权重（仍可能烧掉永久角色）。新规则：货币卡/无功能物品即时烧；`InitialInfinite` 角色卡只有「同名存活且已满命（永不再用）」才可烧（尸体挡路保留给复苏）；建筑/普通角色仅在「无其他候选 + 手牌组停滞 ≥8 秒」时才兜底；不再用 `IsCharacterCardCoolingDown` 阻塞炼金（角色共享 CD 期间正是可以用炼金过牌/清废卡的窗口）。

**坑 D：开局摩拉必须给角色留底。**没有预留时 AI 开局 200 摩拉会被「买旗帜 + 铺 3 建筑」花光（10 秒后剩 ~10），角色卡（50 摩拉）要等十几秒才能上场（观察局 P1 被压制的直接原因）。`DeployableRoleReserve`（手牌有可出战角色时，建筑部署与商店购买不得使余额低于其最低部署费）解决。

**工具**：`Assets/_Scripts/Editor/Tool/AiObservationRunner.cs`（编辑器域无 Play 1v1 双 AI 观察：真实 `BattleSimState+RTSFlowController+PlayerQuotaBrain(BindOffline)`，1 决策/秒对齐、`PrepareAutoSwitch` 同源、输出行动统计/被拒诊断/空过秒数/最长空窗/每 10 秒时间线/轨迹；需先 `EnsureEditorConfigs` 注入容器）；`AiDeckActionSelfTest.cs`（7 项牌库经济断言，含商店购买、角色预留、食物使用、炼金烧货币卡、无限卡不烧、SwitchOutro 不产 Enso Skill）。**既有遗留**：`ReplayRunner.SelfTest`（录制自测未实际到账）与 `FrameSyncPipelineSelfTest`（10 项）在 12 月牌库改造后失败——与本批无关，待后续修测试夹具。

**实机补遗（2026-12-20 晚，Play Mode 全 AI 对战；首局 1v1 seed 20261220 175s P1 胜暴露）**：

- **坑 E：`CombatRevisionEnabled` 下 Henka 不是主动施放槽。**`SkillExecutor.IsActiveCast` 只对 `IsActive()`（Move/Normal/Burst/Interact/Contract）或 `!switchOutroEnabled && Enso` 返回 true；Henka 只在延奏 `TriggerSkill` 里自动触发。`CompanionBrain.ScoreAttackCandidates` 的 skillType 过滤仍含 Henka，AI beat 5 次打出 `Barbara_VitalityBurst 不可施放，行动落空`。修：`if (data.skillType == SkillType.Henka && sim.CombatRevisionEnabled) continue;`。
- **坑 F：自动切换必须先校验退场者延奏就绪。**`PlayerQuotaBrain.PrepareAutoSwitch` 原只查 `CharacterSwitchSystem.CanSwitchTo(target)`；Host 在 `ResolveSubmittedAction` 把 `SwitchCharacter` 换成退场者的 Enso 动作，退场者元能不足时整条落空（T114 `Amber_Sharpshooter 消耗不足（Energy×20）`），还会提前写下 `_lastSwitchOutroTick` 白占玩家级切换节流。修：`activeId = sim.CharacterSwitch.ActiveFor(_playerId)` 必须非空且 `!= action.unitId`，再用 `TryGetReadyEnso(sim, active, out _)` 校验通过才记录节流并返回切换。
- **修复后复验**：`editor refresh` 0 error；`AiDeckActionSelfTest` 7/7 PASS；`ReplayRunner.CheckDeckRotation` OK；离线 Skirmish seed 20261220 210s A 胜；实机 1v1 seed 20261220（163s P1 胜）、2v2 seed 20261220（206s Team A 胜）、1v1 seed 1（302s P2 胜）三局扫描 `不可施放/消耗不足/行动落空/拒绝/失败/Exception/Error` 均 0，console error 0；唯一警告是表现层 `UnitView.Video` 帧停重试（`resume fallback ... Video stopped producing frames`，与 AI 无关）。
- **实机核实属预期（不改）**：Skirmish 开局 T2–T6 空过=迷雾 `Unexplored` 挡建筑 + T0 角色卡共享 CD + 无可烧废卡；2–4 秒延奏连切在玩家级 2s / 同角色 6s 节流内；落后方长时间空过=资源/伤员/能量/牌全无可用候选（如 seed 1 P1 T140–T173，T139 升命花光 50 后零伤员零能量）；实机时长（163–175s）短于离线（210s）源于协程 `SubmitDelaySeconds=0.4s` 实时节拍，非缺陷。`TryBuildDeploy` 早退路径不打 `[配额脑] 配额=DeployUnit` 日志，部署以 `[DeployUnit]` 行与 replay submit 为准。
