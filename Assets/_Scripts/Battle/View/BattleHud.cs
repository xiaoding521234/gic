using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using GIC.Framework;
using GIC.Data;
using GIC.Tool;
using GIC.UI;

namespace GIC.Battle
{
    /// <summary>
    /// 正式战斗 HUD（B6 提前启动；docs/18 决策六 + docs/22 §13 + docs/designs/battle-hud-v1.html）。
    ///：结构装配=Resources/Prefabs/Battle/BattleHud.prefab（编辑器维护，
    /// 一次性迁移工具 BattleHudPrefabMigration 从旧程序化构建烘焙）；运行时按契约名寻址+接线+Palette 活色。
    /// partial 分件：本文件=字段/数据回调/状态机/瞄准/技能按钮交互/数据链/高亮；
    /// BattleHud.TopBar.cs=顶栏寻址+刷新；BattleHud.Build.cs=寻址接线总装；BattleHud.Layout.cs=布局系统。
    /// 技能键由 SkillButtonDef 表驱动，布局默认位由 prefab 决定；延奏归入被动技能盘。
    /// 自定义布局系统：HUD 控件全量可拖可缩（LayoutSlot 归一锚点），方案存主存档 settings 分区。
    /// 单位选择交互：点立牌选中 → 技能盘现+手牌藏（选中态/手牌态互斥），
    /// 点空白取消选中；技能瞄准 = 可选格推荐分色高亮（推荐/不推荐=BattlePalette 瞄准推荐色/瞄准
    /// 不推荐色，色相勿写死在此处——分色、白改金；推荐=该方向能命中敌人/
    /// 该格实际能走到；不可选=无提示）+ 右上取消按钮 + 选中单位脚下与描边同色的环绕光束。
    /// 选中/瞄准提示特效：技能按钮瞄准态=两束元素色光环绕飞行（旧打钩图
    /// skillSelect 退役不点亮）；立牌选中=底座圆盘两束同色光环绕（OrbitBeams.cs 两驱动）。
    /// 技能点选目标或松手时确认。前后摇不拦瞄准；已确认的下一招在恢复首拍施放，不取消当前招式。
    /// 主动技能点按自动释放、长按一秒查看详情；拖动使用真圆摇杆手动瞄准，松手释放。
    /// PC 战技/爆发快捷键接统一输入系统：点按自动释放，按住瞄准光标，松手释放（不进摇杆或详情）。
    /// 交互状态机：Idle（手牌态）→ UnitSelected（行动态）→ Aiming（瞄准态）+ LayoutEditing（编辑态门控）。
    /// 输入 = BattleCameraController.OnBoardTap（Drag 短点击复合发射，docs/24 §7.10 tap+pan 同体）。
    /// 文案 = TextCombiner 本地化（docs/20 §2；UIText 12000 战斗段）；素材全部复用项目内资产。
    /// 拖动式瞄准（B4）：技能键按下拖出→**拖向=瞄准方向**
    /// （轮心→小圆盘位移定方向与距离，与指针落点无关）→实时预览→松手确认。
    /// 拖回盘心或取消钮松手取消；小圆盘在大盘内径向移动，摇杆行程满时对应最远距离。
    /// ——见 OnSkillButtonDragBegin/ShowDragWheel）；拖动时被拖技能键**临时挪到盘心**作摇杆底座、
    /// 松手/会话收口还原回槽；协议核心=场上单位（「核心不需要
    /// 额外显示」——顶栏不加核心血条、myinfo 徽标移除，核心血量读场上头顶条 BattleOverheadBars）。
    /// </summary>
    public partial class BattleHud : MonoBehaviour
    {
        // ==================== 可调参数（编辑器直改；位置/尺寸类随 prefab 化退役进 prefab） ====================

        // 配色统一走 BattlePalette 配置资产（接线时活色覆盖烘焙兜底色）
        private static BattlePalette Palette => BattlePalette.Instance;

        [Header("手牌下沉（默认沉半张避让视野，鼠标接近热区才上移；「不需要自动降下了，暂时移除这个功能」=总开关默认关）")]
        [Tooltip("手牌下沉热区总开关——false=手牌恒升起态完全可见（「暂时移除」）；true=恢复自动下沉/接近上移（下列热区/升降参数随之生效，链路全保留）")]
        [SerializeField] private bool 手牌自动下沉 = false;
        [Tooltip("默认下沉藏量=半张卡（卡高 240 之半，按手牌槽缩放×手牌壳缩放自动换算画布量）")]
        [SerializeField] private float 手牌下沉半卡 = 120f;
        [Tooltip("接近热区：手牌矩形左右外扩余量（画布单位）——「再收：都使用30」（原 60）")]
        [SerializeField] private float 手牌热区侧探 = 30f;
        [Tooltip("接近热区：手牌矩形向上外扩余量（画布单位）——接近主方向探测带；「再收：都使用30」（原 100）")]
        [SerializeField] private float 手牌热区上探 = 30f;
        [Tooltip("升/降指数趋近系数（1/s，12≈0.25s 到位）")]
        [SerializeField] private float 手牌升降速度 = 12f;

        [Header("拖动式瞄准")]
        [Tooltip("非直线、非单位锁定技能的拖向候选锥角（度）")]
        [SerializeField] private float 拖动瞄准指向锥角 = 60f;

        [Header("拖动瞄准圆盘")]
        [Tooltip("大圆盘半径（画布单位）；摇杆拖至边缘对应最远距离")]
        [UnityEngine.Serialization.FormerlySerializedAs("拖动瞄准大圆盘半径")]
        [SerializeField] private float 拖动瞄准大盘半边 = 238f; // 「矩形盘缩小30%」：340→238
        [Tooltip("小圆盘半径（画布单位），也是放手取消的盘心死区半径")]
        [SerializeField] private float 拖动瞄准小圆盘半径 = 56f;
        [Tooltip("小圆盘屏幕边距（画布单位）——盘缘距屏幕边缘的最小留白（轮盘靠屏角时屏幕边界优先于轮盘界）")]
        [SerializeField] private float 拖动瞄准圆盘屏幕边距 = 16f;

        [Header("拖动瞄准头像盘（指定单位型拖动瞄准，盘内出现可选角色头像——复用 QueueSlot 头像牌；从左往右、从上往下每行每列 4 个（4×4），超 16 缩头像变 5×5 以此类推；头像上松手=指定该角色，悬停保持该角色所在格高亮）")]
        [Tooltip("头像阵列区自盘缘的内缩边距（画布单位）——头像不压盘描环")]
        [SerializeField] private float 拖动瞄准头像盘边距 = 24f;
        [Tooltip("悬停头像放大倍率（悬停反馈——格金高亮与目标描边之外的轻量确认）")]
        [SerializeField] private float 拖动瞄准头像悬停放大 = 1.12f;

        [Header("技能详情面板（主动长按，被动点按）")]
        [Tooltip("面板与技能键的间隙（画布单位）")]
        [SerializeField] private float 详情面板与按钮间距 = 24f;
        [Tooltip("面板距屏幕边缘的最小留白（画布单位）")]
        [SerializeField] private float 详情面板屏幕边距 = 16f;

        [Header("技能键置灰（AI 自主键不透明度 45%；使用条件不足整键变暗——不止图标，含底面/圆环；两源同键可叠加）")]
        [Tooltip("使用条件不足（资源不够等）时整键置暗系数——图标/底板/色环基准色统一乘该值（RGB 乘、alpha 不动=变暗非变透明）；与 AI 自主键 45% 半透明为正交机制，同键命中时视觉叠加")]
        [SerializeField, Range(0f, 1f)] private float 资源不足变暗系数 = 0.6f; // 首版 0.45 「太暗」调亮

        [Header("瞄准预览：额外命中竖线")]
        [Tooltip("预计命中竖线显示总开关——四轮「暂时移除竖线（不删除）」：false=不建竖线（链路/材质/重建逻辑全保留，勾选即复原）")]
        [SerializeField] private bool 显示命中竖线 = false;
        [Tooltip("预计命中竖线宽度（世界单位）——每个预判命中单位各一条的软渐变竖线（实心亮芯+光肩，非生硬直线）")]
        [SerializeField] private float 命中竖线宽度 = 0.2f;
        [Tooltip("预计命中竖线高度（世界单位）——高出立牌顶让标记从单位头上读得出")]
        [SerializeField] private float 命中竖线高度 = 1.8f;
        [Tooltip("命中竖线亮度呼吸频率（次/秒）")]
        [SerializeField] private float 命中竖线脉动频率 = 1.2f;

        /// <summary>补偿小圆盘贴图的透明边距，使可见缘贴齐名义半径。</summary>
        private const float 实心盘贴图补偿 = 1.202f;

        /// <summary>圆环内侧留出一圈透底间隙。</summary>
        private const float 大盘填充内缩比例 = 11f / 340f;

        // ==================== 运行引用 ====================

        private BattleSession _session;
        private BattleBoard _board;
        private BattleCameraController _camera;
        private Action _onCloseBattle;
        private string _myPlayerId;

        /// <summary>本端玩家队伍（三轮审查 C2：敌我判定统一 TeamType 口径——
        /// 操控权/资源归属=playerId，阵营判定=TeamType，两个语义勿再混用）。
        /// 联机批：改走 BattleSession 门面（Roster 优先——LAN 客户端无 Sim 也成立；
        /// 调试直开无 Roster 回落 Sim）</summary>
        private TeamType MyTeam => _session != null
            ? _session.GetTeamOf(_myPlayerId)
            : TeamType.A;

        private Canvas _canvas;

        // 提示条
        private TMP_Text _tipText;
        private TextCombiner _tipCombiner;

        // 技能详情（现有体系复用：Resources/Prefabs/UI/Skill/SkillDetailPanel.prefab）
        private SkillDetailView _skillDetailView;

        /// <summary>技能详情面板烘焙停泊位（右侧，ResolveSkillPopup 读回）：非摆位开面板
        /// （卡牌详情内点技能图标——SkillIconView 直连 OpenPanel 无摆位链）的确定性落点，
        /// ClosePopup 收口复位——技能键/被动盘路径每次开面板都显式重摆不受影响
        /// （「和背包里一样可以点击」）</summary>
        private Vector2 _skillPopupDockedPos;

        // 行动区（技能盘三键/移动/手牌/取消均为布局件——显隐走 ApplyStateVisibility，_skillZone 容器 退役）
        private RectTransform _handZone;
        private RectTransform _cancelButton;
        private TextCombiner _handTextCombiner;
        // 完成选择按钮（顶部阶段级按钮，样式=祈愿 Marketplace 同款 prefab 烘焙；
        // 瞄准待定确认/无待定 Pass 双语义，显隐随选择阶段——Update 轮询同进度线/confirm）
        private Button _confirmButton;

        // 技能盘按钮（表驱动四键；现成 Skill.prefab/SkillIconView 视觉填充走 InitWithData 现有链。
        // 移动=特殊技能同款建法+同款交互（"技能按钮统一，移动是特殊的技能"）：
        // 专位左下，点击式三情况与其余三键全同）
        private readonly List<SkillButtonDef> _skillButtons = new List<SkillButtonDef>();
        private SkillButtonDef _moveDef; // 移动键（SelectUnit/DeselectUnit 的专位显示控制）

        /// <summary>技能盘按钮定义（表驱动，统一化 A 案）：key=日志标识，type=数据分拣
        /// （UnitConfig.skills 按 SkillType）+ 瞄准语义（IsMove=移动瞄准，其余按 SkillData 分档）</summary>
        private class SkillButtonDef
        {
            public string key;
            public SkillType type;
            public RectTransform rect;
            public SkillIconView view;
            public SkillConfig.SkillData displayedSkill;
            public SelectButton button;
            public SkillDragForwarder gesture;
            public Image bufferedMark;
            public TextCombiner nameText;
            public OrbitBeamsUi orbitFx; // 瞄准态环绕光束（选中提示特效，懒建随键存留）
            public CanvasGroup tierGateGroup; // 层级门控置灰组（D-5：眷属/伙伴 AI 域键半透明——懒建）
            public bool IsMove => type == SkillType.Move;
            /// <summary>势力技能键（号令入口，D-5 层级门控豁免——伙伴选中可点=号令；docs/32 §8）</summary>
            public bool IsFaction => type == SkillType.Enso || type == SkillType.Contract;
        }

        // 高亮（世界层）+ 选中标记
        private Transform _highlightRoot;
        private OrbitBeamsWorld _discOrbit; // 底座圆盘环绕光束（选中提示特效；金盘同日退役，选中仅此弧光）
        private readonly List<GameObject> _highlightQuads = new List<GameObject>();
        // 世界层运行时材质（单实例缓存，OnDestroy 释放——Destroy 物体不销材质，逐次 new 会累积泄漏）
        private Material _aimRecommendedMaterial;    // 可选且推荐（色=BattlePalette.瞄准推荐色）
        private Material _aimNotRecommendedMaterial; // 可选但不推荐（色=BattlePalette.瞄准不推荐色）
        private Material _aimPendingMaterial;       // 待定金格（色=BattlePalette.瞄准已选色）
        // 高亮 quad 按格索引（待定金格材质换装用——sharedMaterial 换装不产副本，还原回共享单实例）
        private readonly Dictionary<BattleCell, MeshRenderer> _aimQuadByCell = new Dictionary<BattleCell, MeshRenderer>();

        // 状态机（AimMode 枚举已并表——瞄准语义由 _aimDef.type 承载，A 案）
        private enum HudState { Idle, UnitSelected, Aiming }
        private HudState _state = HudState.Idle;

        // ==================== 手牌（B6c：初始=玩家当前卡组投影；点卡→部署瞄准→点格出战） ====================

        /// <summary>部署瞄准中的角色（UnitName 枚举值；0=非部署瞄准态）</summary>
        private int _deployAimUnit;

        /// <summary>使用物品瞄准会话载体（ItemName 枚举值；0=非会话）——首个可打出物品批，
        /// 部署会话同构（打出态悬浮+待定金格+完成选择确认；ExitAiming 统一收口飞回打出卡）</summary>
        private int _itemUseAimItem;

        /// <summary>装备物品瞄准会话载体（ItemName 枚举值；0=非会话）——装备批：武器/配件
        /// 打出=使用物品同构精确选人（目标=有空槽∨已装备该物品且耐久未满的我方存活非建筑单位
        /// 〔决策八十一补充耐久语义〕；ExitAiming 统一收口飞回）</summary>
        private int _equipAimItem;

        /// <summary>装备瞄准会话的实例耐久（决策八十一：装备条目按耐久分实例——拖出哪张卡就消耗
        /// 哪个实例，提交载荷 equipDurability 由此携带）</summary>
        private int _equipAimDurability;

        /// <summary>使用/装备瞄准会话的手牌来源；拖出哪条来源，ActionData 就精确提交哪条。</summary>
        private int _itemUseAimSource;
        private int _equipAimSource;

        /// <summary>手牌滚动（B6c-2：卡多时横向滑动，同背包滚动视图结构——ScrollRect+Viewport 裁剪+Content）</summary>
        private UnityEngine.UI.ScrollRect _handScroll;
        private RectTransform _handContent;

        /// <summary>手牌卡 prefab（项目唯一卡牌形态 Card.prefab=Resources/Prefabs/Backpack/；懒加载）</summary>
        private GameObject _handCardPrefab;

        private readonly List<HandCard> _shownHand = new List<HandCard>();
        private readonly Dictionary<(ItemName item, int durability, int source, int instanceId), Card> _handItemCards
            = new Dictionary<(ItemName, int, int, int), Card>();
        private int _shownHandCount = -1;

        // 手牌下沉（默认沉半张避让视野，鼠标接近热区才上移）：
        // 只动 HandCards.anchoredPosition（槽内件）——hand 槽锚点/布局方案数据零接触
        private RectTransform _handCardsRect;
        /// <summary>当前下沉量（画布单位；-1=未初始化，首帧直接落沉态不播动画）</summary>
        private float _handSinkCanvas = -1f;
        private readonly Vector3[] _handCornersBuffer = new Vector3[4];

        private string _selectedUnitId;
        private SkillButtonDef _aimDef;    // 瞄准中的键（同键点击循环/异键换技能的判定源）
        private UnitView _skillVideoWarmView;
        private readonly HashSet<BattleCell> _aimCells = new HashSet<BattleCell>();

        /// <summary>可选且推荐的格（_aimCells 差集=可选但不推荐；瞄准分色数据源：
        /// 推荐与否见 BattlePalette 瞄准推荐色/瞄准不推荐色，不可选=无提示。推荐口径=直线技能该方向
        /// 能命中敌人 / 移动该格实际能走到 / 单位指向全推荐 / 部署=碰撞判定链镜像</summary>
        private readonly HashSet<BattleCell> _aimRecommendedCells = new HashSet<BattleCell>();

        // 自由角判定来源与预计命中结果；美术消费见 BattleHud.AimPresentation。
        private SkillAimPreview<string> _aimLinePreview;
        private (Vector2Int Start, Vector2Int End, Vector2Int Impact, bool HasContact) _aimLineTrace;
        private int _lineAimRevision = -1;

        /// <summary>-C 待定落点连续位置（cm）——拖拽=盘解析落点、点击=射程钳边落点；
        /// FillAimVector/指示器优先消费（格=其含格近似）</summary>
        private Vector2Int? _pendingAimCm;

        /// <summary>-C 点击式方向型悬停落点（cm）——方向线/落点圈跟随鼠标（钳边后）</summary>
        private Vector2Int? _hoverAimCm;

        /// <summary>预计命中竖线（二轮「每个预计命中单位各一条竖线」取代首版单条落点
        /// 光柱）：每命中单位一条软渐变竖光，色=该单位归属玩家色（与描边成对同色）；
        /// 集合变化时重建（RebuildAimHitLines）、ClearHighlights 销毁</summary>
        private readonly List<GameObject> _aimHitLines = new List<GameObject>();
        private readonly Dictionary<string, Material> _aimHitLineMats = new Dictionary<string, Material>(); // 按单位归属 playerId 缓存（OnDestroy 释放）

        /// <summary>预计命中单位集（直线技能活动方向预判——描边刷新数据源；空集=无预览）</summary>
        private readonly HashSet<string> _aimHitUnitIds = new HashSet<string>();
        private readonly List<string> _aimHitIdsScratch = new List<string>();

        /// <summary>瞄准待定格（点可选格不立即提交——格子变金待定、
        /// 可点其它可选格变更、点空白=取消技能回选中态；确认提交=顶部「完成选择」按钮）。
        /// null=无待定</summary>
        private BattleCell? _pendingAimCell;

        /// <summary>瞄准待定目标单位（「指定单位型瞄准同格多候选重复点击轮换」+
        /// 拖动瞄准头像盘）：指定单位型技能（延奏/契约/单位指向型爆发）点格/拖动时记录具体目标，
        /// 重复点击同格轮换、头像盘悬停/松手指定；提交时优先消费（目标消失/换格残留回落
        /// FindUnitAt 旧行为）。非指定单位型恒 null（方向语义）</summary>
        private string _pendingTargetUnitId;

        // ==================== 格线可读性 ====================

        /// <summary>格线强调过渡时长（秒）：瞄准/拖动/悬停/出牌进入与退出操作态时的平滑时间。
        /// prefab 未序列化=脚本默认生效（Inspector 可调）</summary>
        [Tooltip("格线强调过渡时长（秒；0.18≈一眨眼，太长会显得拖沓）")]
        [SerializeField] private float 格线强调过渡秒 = 0.18f;

        /// <summary>当前格线强调度 0..1（逐帧趋近目标后写入 BattleBoard；0=常态、1=操作态）</summary>
        private float _gridEmphasis01;



        /// <summary>拖拽自由角瞄准向量 X（千分定点——盘心→小盘位移归一；决策九十五 蓝图 §4.1
        /// 「任意角度」：取代旧十字轴量化；0=非拖拽会话/点击式——上交时 FillAimVector 回落
        /// 施法者→落点推导）</summary>
        private int _dragAimVecX;

        /// <summary>拖拽自由角瞄准向量 Z（千分定点，同上）</summary>
        private int _dragAimVecZ;

        // 技能罗盘与移动摇杆各自显示；输入仍只读盘心、夹取后的小盘位置与真实头像矩形。
        private GameObject _dragWheelRoot;
        private AimCompassGraphic _dragCompass;
        private Vector2 _dragWheelCenterLocal;    // 大盘中心（自适应位：键心沿两轴夹进画布内，画布局部）——格子判定基准/转盘原点
        private Vector2 _dragDiscLocal;           // 小圆盘画布局部（指针贴身、夹在盘内）——瞄准解析唯一输入（对盘心取差=盘上位置）

        // 拖动时临时挪到盘心的技能键（「拖动式使用技能时，临时把技能按钮移动到新出现的
        // 大圆盘中间位置」）：键心≠盘心（盘心自适应夹取后偏移可达百像素）——拖动会话中把控件临时挪到
        // 盘心作摇杆底座，松手/会话收口经 HideDragWheel 单点还原回槽（还原守卫幂等，只动控件不动槽——
        // 布局方案数据/槽锚点零接触）
        private RectTransform _dragMovedRect;
        private Vector2 _dragMovedOriginalPos;

        // ==================== 拖动瞄准头像盘（指定单位型拖动瞄准，盘内可选角色头像阵列） ====================
        // 候选目标头像=复用 QueueSlot 头像牌 prefab（Plate/AvatarMask/Ring 结构、raycastTarget 全关——
        // 命中测试走手动 rect 包含：拖拽中指针被 UGUI 捕获，不派发 Enter/Exit 事件）。从左往右、
        // 从上往下排列，每行每列 4 个（4×4=16）；候选超 16 缩头像变 5×5（cols=4 起、cols*cols&lt;n 递增）。
        // 悬停头像=该角色所在格金格高亮+待定目标描边+头像轻放大；头像上松手=指定该角色
        // （UpdateDragAimPreview 头像命中优先，未命中回落锥角锁定旧行为）
        private GameObject _dragAvatarGrid;
        private readonly List<RectTransform> _dragAvatarRects = new List<RectTransform>();
        private readonly List<UnitState> _dragAvatarUnits = new List<UnitState>();
        private int _dragAvatarHover = -1;
        private float _dragAvatarBaseScale = 1f; // 阵列基准缩放（悬停放大除数/复位基准）
        private GameObject _avatarTilePrefab;    // QueueSlot（Resources/Prefabs/Battle/，懒加载）

        // 立牌点击拾取缓冲（「点击立牌也能选中」——屏幕空间面片命中）
        private readonly Vector3[] _paperdollCorners = new Vector3[4];
        private readonly Vector2[] _paperdollScreen = new Vector2[4];

        /// <summary>HUD 画布 RectTransform（盘位换算用；Overlay 画布世界坐标=屏幕像素）</summary>
        private RectTransform CanvasRect => _canvas != null ? (RectTransform)_canvas.transform : null;

        /// <summary> 残留审计（docs/active/49 A1）：即时制下 RTSFlowController 每 0.5 秒广播
        /// OnPhaseChanged(Selecting, second) 作 AI 节拍兼容事件——HUD 只在相位**真变化**时执行
        /// 提示与手牌显隐更新。</summary>
        private BattlePhase _lastHudPhase = BattlePhase.Idle;
        private bool _eliminationShown;
        private BattleOverMessage _battleResult;
        private bool SeatEliminated => _session?.IsLocalPlayerEliminated == true;
        private BattlePhase CurrentHudPhase => _session?.Phase ?? BattlePhase.Idle;
        private bool PlayerCanParticipate => BattleHudStatus.CanParticipate(CurrentHudPhase, SeatEliminated, _battleResult);
        private bool ConstellationConfirmationOpen => _state == HudState.Aiming && _constellationSelection != null
            && (_constellationSelection.Level > 0 || _constellationPicker != null);
        private bool CanConfirmConstellation => PlayerCanParticipate && !_layoutEditing && ConstellationConfirmationOpen
            && _handDrag == null && _constellationSelection.CanConfirm;

        /// <summary>技能侧栏或独立命座层打开期间，延续浏览态输入门控。</summary>
        private bool PopupOpen => _skillDetailView != null && _skillDetailView.IsOpen;
        private bool ConstellationOpen => _skillDetailView != null && _skillDetailView.IsConstellationOpen;

        // ==================== N0 单人局浏览 UI 自动暂停（决策六十七，docs/active/43 §10）====================

        // 宿主（BattleScreen）登记的外部浏览源——战斗内「设置/退出」确认弹窗由宿主持有实例，开态经回调供本件聚合
        private Func<bool> _externalBrowseOpen;

        /// <summary>登记宿主侧浏览源开态（BattleScreen.BindHud 接线：退出确认弹窗）</summary>
        internal void RegisterExternalBrowseSource(Func<bool> isOpen) => _externalBrowseOpen = isOpen;

        /// <summary>浏览型 UI 聚合开态（自动暂停源）：布局编辑/退出确认（退出）/设置界面（
        /// 战斗内设置钮批——UIManager 池化面板开态）/手牌卡详情（含全部
        /// 数据面板）/技能详情弹窗——Update 每帧重估写入 session.SelectTimerPaused，打开期间持续保持
        /// （跨阶段边界自洽：设置开着进选择阶段=倒计时冻结不偷跑）；单人局门控在 BattleSession 侧</summary>
        private bool BrowseUiOpen => _layoutEditing || PopupOpen || BattleBrowseOverlayOpen;

        // 技能详情、建筑商店随换人关闭；其余浏览层不应被速览切人打断。
        private bool BattleBrowseOverlayOpen => DeckBackpackOpen || HandCardDetailOpen || ConstellationOpen
            || (_handStatsPanel != null && _handStatsPanel.gameObject.activeInHierarchy)
            || (UIManager.Instance != null && UIManager.Instance.IsOpen(Screens.Settings))
            || (_externalBrowseOpen != null && _externalBrowseOpen());

        // ==================== 绑定 ====================

        public void Bind(BattleSession session, BattleBoard board, BattleCameraController camera, Action onCloseBattle)
        {
            if (_session != null) return; // 幂等守卫（批7③）：二次 Bind 会双订阅/双 AddListener/双预览实例
            _session = session;
            _board = board;
            _camera = camera;
            _onCloseBattle = onCloseBattle;
            // 本端玩家身份（联机批）：联机=房间分配的 PlayerID（connectionId）；
            // 本地双开/调试直开（无房间名册）回落 
            _myPlayerId = session.LocalPlayerId;

            ResolveHudReferences(); // prefab 寻址接线（结构=BattleHud.prefab，prefab 化）

            // 布局系统：运行时 AddComponent 不走场景注入扫描——手动注入取 SaveManager；
            // 建盘完成后按存档激活方案应用布局（-1/空槽=默认）
            Wargame.Instance.Context.Inject(this);
            InitMyResourceChipIcons(); // B6d：chip 图标走 [Autowired] ItemConfig——必须在注入后初始化（寻址阶段为 null）
            ApplySavedLayoutOnStart();

            _session.Flow.OnDeckActionResolved += OnDeckActionResolved;
            _session.Flow.OnActionCardResolved += OnActionCardResolved;
            _session.Player.BattleOver += OnBattleOverHandler;         // S10 全灭软停：胜负 Tip
            // 底座和「玩家色」模式走房间选色；无 roster 的调试场回落 BattlePalette 玩家色表。
            _session.Player.SetPlayerColorOf(pid => BattlePlayerColors.Resolve(_session, _myPlayerId, pid));
            // 建场前注入：血条、立牌外纸边和脚下选中弧光共用底色；底座本身不变。
            _session.Player.SetHpBarColorOf(HpBarColorOf);
            // 相位/计时经 BattleSession 门面（联机批）：host/本地=RTSFlowController、
            // LAN client=消息派生——HUD 不直接触 Flow（客户端 Flow=null）。
            // 即时制：选择倒计时（RTSFlowController 无倒计时语义）——
            // OnSelectTimerExpired 订阅随超时自动确认链一并退役
            _session.OnPhaseChanged += OnPhaseChanged;
            if (_session.Flow != null) _session.Flow.OnPointDeploymentResolved += OnPointDeploymentResolved;

            // 头顶 Buff 图标批接线：来源玩家色解析器（本端视角单源）+ 相机缩放源
            // （放大=半速率跟随、缩小=下限不缩）——层侧每帧/重建时消费；Bind 先于建场亦安全（懒取值）
            var bars = _session.Player.OverheadBars;
            if (bars != null)
            {
                bars.PlayerColorOf = OverheadBuffSourceColor;
                bars.CameraController = camera;
            }
            if (_camera != null)
                _camera.OnBoardTap += OnBoardTap;
            if (_inputManager != null)
            {
                _inputManager.OnActionTriggered += OnInputAction;
                _inputManager.OnActionEnded += OnInputActionEnded;
            }

        }

        /// <summary>输入系统快捷键派发（[Autowired] 注入；Bind 注入后订阅，docs/14 §78 寻址/注入分离）</summary>
        [Autowired] private InputManager _inputManager;

        /// <summary>血条与立牌外纸边的底色：玩家色=归属玩家色；
        /// 三色（默认，参照王者荣耀）=自己的单位绿/队友全蓝/敌人全红——玩家不用记忆哪些颜色是队友。
        /// 模式真源=SaveSettings.hpBarColorMode（设置界面战斗栏）；设置界面不可在战斗中打开
        /// （战斗内设置入口=退出确认弹窗），改动下一场生效；存档缺读=回落默认三色档</summary>
        private Color HpBarColorOf(UnitView view)
        {
            int mode = _saveManager != null && _saveManager.CurrentSave != null
                ? _saveManager.CurrentSave.settings.hpBarColorMode
                : (int)HpBarColorMode.ThreeColor;
            if (mode == (int)HpBarColorMode.PlayerColor) return view.OwnerColor;
            if (view.OwnerPlayerId == _myPlayerId) return Palette.血条三色_自己;
            return view.OwnerTeam == MyTeam ? Palette.血条三色_队友 : Palette.血条三色_敌方;
        }

        /// <summary>头顶 Buff 图标描环=来源单位所属玩家色（「框的颜色采用来源单位所属
        /// 玩家色」）：unitId→快照 playerId→BattlePlayerColors 本端视角解析——与快捷面板/执行预览
        /// 头像描环同口径单源；来源单位不在快照（理论不可达）回落敌方主色（Resolve 空参语义）</summary>
        private Color OverheadBuffSourceColor(string unitId)
        {
            var owner = _session?.Sim?.GetUnit(unitId)?.GetUnitComponent<UnitIdentity>()?.OwnerPlayerID;
            if (owner == null && unitId != null && _session?.Player is BattlePlayer player
                && player.Views.TryGetValue(unitId, out var view) && view != null)
                owner = view.OwnerPlayerId;
            return BattlePlayerColors.Resolve(_session, _myPlayerId, owner);
        }

        private void OnInputAction(KeyAction action)
        {
            if (action == KeyAction.Confirm) OnConfirmButtonClicked();
            else if (action == KeyAction.BattleSkill || action == KeyAction.BattleBurst) BeginKeyboardSkillPress(action);
        }

        private void OnDestroy()
        {
            ClearDeployGhost();
            EndSkillVideoWarmup(false);
            if (_session != null)
            {
                if (_session.Player != null)
                {
                    _session.Player.BattleOver -= OnBattleOverHandler;
                }
                _session.OnPhaseChanged -= OnPhaseChanged;
                if (_session.Flow != null)
                {
                    _session.Flow.OnPointDeploymentResolved -= OnPointDeploymentResolved;
                    _session.Flow.OnDeckActionResolved -= OnDeckActionResolved;
                    _session.Flow.OnActionCardResolved -= OnActionCardResolved;
                }
            }
            if (_camera != null)
                _camera.OnBoardTap -= OnBoardTap;
            if (_inputManager != null)
            {
                _inputManager.OnActionTriggered -= OnInputAction;
                _inputManager.OnActionEnded -= OnInputActionEnded;
            }

            // 世界层运行时材质释放（Destroy 物体不销材质，不释放则跨战斗累积）
            if (_aimRecommendedMaterial != null) Destroy(_aimRecommendedMaterial);
            if (_aimNotRecommendedMaterial != null) Destroy(_aimNotRecommendedMaterial);
            if (_aimPendingMaterial != null) Destroy(_aimPendingMaterial);
            if (_aimHoverMaterial != null) Destroy(_aimHoverMaterial); // 悬停提亮材质
            foreach (var kv in _aimHitLineMats)                        // 命中竖线材质（二轮；单光柱方案已废随字段删除）
                if (kv.Value != null) Destroy(kv.Value);
            _aimHitLineMats.Clear();
            _aimIndicator?.Dispose();
        }

        // ==================== 数据回调 ====================

        private bool _skillPaymentDirty;

        /// <summary>战斗结束（S10 轻量全灭软停）：胜负 Tip 常驻，退出走既有设置钮确认流程；
        /// 正式胜负演出/结算画面=B8（协议 BattleOverMessage.winnerTeam 已按队伍下发，B7 多人分端复用）</summary>
        private void OnBattleOverHandler(BattleOverMessage message)
        {
            _battleResult = message; // 编辑布局期间不显示，但退出编辑仍须恢复真实队伍战果。
            CancelKeyboardSkillPress();
            SetTip("Battle_Finished");
        }

        private void OnPhaseChanged(BattlePhase phase, int turn)
        {
            // 残留审计（docs/active/49 A1）：即时制复用相位事件承载 AI 节拍（每 0.5 秒一次），
            // 同一相位会被重复广播——副作用只在相位真变化时执行一次。
            if (phase == _lastHudPhase) return;
            _lastHudPhase = phase;

            if (phase != BattlePhase.Selecting)
            {
                // 终局收口（原执行阶段分支——即时制 Selecting=Running 兼容常驻，本分支仅 Finished 走到一次）：
                // 清瞄准/清选中回手牌态（技能盘收起=决策六执行阶段变化首版）
                ExitAiming();
                DeselectUnit();
                CloseDeckBackpack();
                SetAlchemyMode(false);
                CancelHandCardDrag(); // 手牌拖拽中断收口（决策五十四：卡瞬回原槽防悬空在拖拽层）
                CloseHandCardDetail(); // 手牌卡详情随阶段收口（原执行阶段棋盘视线让位给预览；统计面板随卡详情联动收）
                SetTip("Battle_Finished");
            }
            else
            {
                SetTip("Battle_TipSelect");
            }
            RefreshHandPhaseVisibility();
        }

        /// <summary>参战时才可操作手牌；布局编辑只预览，不开放交互。</summary>
        private void RefreshHandPhaseVisibility()
        {
            if (_handZone == null) return;
            var group = _handZone.GetComponent<CanvasGroup>();
            if (group == null) group = _handZone.gameObject.AddComponent<CanvasGroup>();
            bool canUseHand = PlayerCanParticipate && !_layoutEditing;
            group.interactable = canUseHand;
            group.blocksRaycasts = canUseHand;
            if (_handFadeRoutine != null) StopCoroutine(_handFadeRoutine);
            var from = group.alpha;
            var target = canUseHand || _layoutEditing ? 1f : 0f;
            _handFadeRoutine = StartCoroutine(BattleViewTween.Over(0.2f, t =>
            {
                if (group != null) group.alpha = Mathf.Lerp(from, target, t);
            }));
        }

        private Coroutine _handFadeRoutine;

        /// <summary>执行预览组件（下移贴底+自定义布局批起=Slots/preview 槽内烘焙实例；
        /// 布局编辑模式占位行=BattleExecutionPreview.Show/HideLayoutPlaceholder）</summary>
        private void Update()
        {
            // 防快捷键双触发：UGUI 选中件把 Space/Enter 当 Submit 重发 onClick（KeyBindingSettingItem 同款坑）——
            // 战斗 HUD 无键盘导航、选中态无用途，每帧清空（空格快捷键接线）
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null && !TextEntryFocused())
                EventSystem.current.SetSelectedGameObject(null);

            if (!_eliminationShown && CurrentHudPhase == BattlePhase.Selecting && SeatEliminated)
            {
                _eliminationShown = true;
                CloseDeckBackpack();
                SetAlchemyMode(false);
                CancelHandCardDrag();
                CloseHandCardDetail();
                DeselectUnit();
                RefreshHandPhaseVisibility();
            }
            UpdateQuickSelectionInput();
            UpdateCombatInput();
            // N0 单人局浏览 UI 自动暂停（决策六十七）：每帧重估写入（浏览源开着即保持；单人局门控在
            // BattleSession.SelectTimerPaused——host 权威计时仅单人局真停，多人局打开不冻全场；
            // 客户端本地显示冻结语义不变）
            if (_session != null)
                _session.SelectTimerPaused = BrowseUiOpen;

            UpdateHandHover(); // 手牌下沉/接近上移（独立于阶段轮询，自带空守卫）
            if (_keyboardSkillDef == null)
            {
                UpdateAimHover(); // 键盘会话在 LateUpdate 独占技能瞄准预览。
                if (!_dragAiming && _aimLinePreview != null && _session?.Flow != null
                    && _lineAimRevision != _session.Flow.ConfirmedRevision)
                    UpdateAimPreviewFx();
            }
            UpdateGridEmphasis(); //：格线常态极弱、操作期提亮
            UpdateAimHitLineAnimation();
            UpdateSelectMarkerFog(); //：选中的敌方单位走进迷雾——选中弧光随隐

            // 命座选择期间才显示完成按钮；进入部署选点后仍由棋盘确定落点。
            if (_session == null) return;
            RefreshPendingUpgrade();
            SetLayoutWidgetActive("confirm", ConstellationConfirmationOpen);
            if (_confirmButton != null)
                _confirmButton.interactable = CanConfirmConstellation;
        }

        private void LateUpdate()
        {
            UpdateHandCardDrag(); // 在 EventSystem 采样后更新拖拽姿态与光泽
            UpdateShopCardDrag(); // 商店卡拖拽（影子跟随/出牌区与手牌区判定）
            UpdateKeyboardSkillInput();
            RefreshConfirmedHud();
            UpdateHandCardPresentation();
            UpdateDeckHud();
            UpdateSkillCooldowns();
            UpdateAimPresentation();
            UpdateDeployGhost();
            if (_skillPaymentDirty) RefreshSkillPayments();
            RefreshBufferedSkillFeedback();
            if (_camera == null) return;

            var player = _session?.Player;
            var unit = FindVisibleCameraUnit(player, _selectedUnitId);
            Vector3? previewEnd = null;
            // 只跟轮盘的世界预览。鼠标点板瞄准使用相机反投影，不把它反过来用作相机输入。
            if (unit != null && _dragAiming && _pendingAimCell.HasValue && _aimDef?.IsMove == false)
            {
                if (_pendingTargetUnitId != null)
                    previewEnd = FindVisibleCameraUnit(player, _pendingTargetUnitId)?.transform.position;
                else if (IsFreeAngleAim())
                    previewEnd = _aimPresentationEnd;
                else if (_board?.Map != null)
                    previewEnd = _board.CellToWorld(_pendingAimCell.Value);
            }
            _camera.SetFramingTarget(unit, previewEnd);
        }

        private static UnitView FindVisibleCameraUnit(BattlePlayer player, string unitId)
        {
            return unitId != null && player != null && player.Views.TryGetValue(unitId, out var view)
                && view != null && view.isActiveAndEnabled && !view.IsFogHidden && !view.IsDimensionHidden ? view : null;
        }

        // ==================== -D 技能 CD 转圈（决策九十五蓝图 §7「CD 转圈+剩余秒数」） ====================

        private void UpdateSkillCooldowns()
        {
            var sim = _session?.Sim;
            if (sim == null) return;
            foreach (var row in _quickRows)
                SetSkillCooldown(sim, row.unitId, SkillType.Burst, row.burstSkill, row.burstView);
            if (_selectedUnitId == null) return;
            foreach (var def in _skillButtons)
                if (def != null && (def.type == SkillType.Normal || def.type == SkillType.Burst))
                    SetSkillCooldown(sim, _selectedUnitId, def.type, def.displayedSkill, def.view);
        }

        private static void SetSkillCooldown(BattleSimState sim, string id, SkillType type,
            SkillConfig.SkillData skill, SkillIconView view)
        {
            if (view == null || !view.gameObject.activeSelf) return;
            int remaining = sim.SkillCdRemainTicks(id, type);
            if (remaining <= 0 && !view.HasCooldownVisual) return;
            view.SetCooldown(remaining / (float)BattleMetrics.TicksPerSecond,
                BattleMetrics.SkillCooldownTicks(type, skill) / (float)BattleMetrics.TicksPerSecond);
        }

        private int _hudRevision = -1;
        private int _hudRosterRevision = -1;
        private int _hudClockMinutes = -1;
        private bool _handWasCooling;

        private BattleMapData AimMap => _session?.Sim?.Map ?? _board?.Map;

        private void RefreshConfirmedHud()
        {
            var player = _session?.Player;
            var sim = _session?.Sim;
            if (sim == null || player?.Board?.Map == null) return;
            int revision = _session.Flow.ConfirmedRevision;
            if (revision != _hudRevision)
            {
                _hudRevision = revision;
                var units = player.LiveUnitSnapshot;
                int minutes = _session.BattleTimeMinutes;
                if (_hudClockMinutes != minutes)
                {
                    _hudClockMinutes = minutes;
                    _clockCombiner?.SetSingleEntry($"{minutes / 60:D2}:{minutes % 60:D2}");
                }
                var resource = sim.GetResourceState(_myPlayerId);
                bool moraChanged = _shownMora != (resource?.mora ?? 0);
                RefreshMyResourceChips(resource);
                bool rotated = RefreshHand(sim.GetHand(_myPlayerId));
                RefreshProducedHand(rotated);
                RefreshHandPreview(rotated);
                RefreshShopPreview(rotated);
                TryConsumePendingShopPlay(); // 拖到出牌区：购买回执重建出手牌后自动抬起并打出

                bool rosterChanged = _hudRosterRevision != player.UnitRosterRevision;
                bool cooling = sim.IsCharacterCardCoolingDown(_myPlayerId);
                if (moraChanged || rosterChanged || cooling != _handWasCooling)
                    RefreshHandCardPlayStates();
                _handWasCooling = cooling;

                if (rosterChanged)
                {
                    _hudRosterRevision = player.UnitRosterRevision;
                    RefreshQuickPanel(units);
                    if (_selectedUnitId != null)
                    {
                        if (player.FindLiveUnit(_selectedUnitId) == null) DeselectUnit();
                        else RefreshSkillButtons(); // 尸体仍可选中查看，离场才清选中。
                    }
                }
                if (PopupOpen) _skillDetailView?.RefreshBattleContext(VisibleSelectedState(units));
                RefreshLiveAimCells(units);
                _skillPaymentDirty = true;
            }
        }

        private bool RefreshHand(IReadOnlyList<HandCard> hand)
        {
            int count = hand?.Count ?? 0;
            if (_shownHandCount != count)
            {
                _shownHandCount = count;
                _handTextCombiner?.ClearAllEntries();
                _handTextCombiner?.AddEntry(new LocalizedString("UIText", "Battle_DealZone"));
                _handTextCombiner?.AddStaticEntry(" ×" + count);
            }
            var pendingPurchase = _pendingPurchaseFlight;
            _pendingPurchaseFlight = null;
            if (_handContent == null) return false;
            int deal = _session?.Sim?.DeckFor(_myPlayerId)?.Group ?? 0;
            bool rotated = _shownDeal != deal;
            bool rebuild = rotated || _shownHand.Count != count;
            for (int i = 0; !rebuild && i < count; i++)
            {
                var old = _shownHand[i];
                var entry = hand[i];
                rebuild = old.cardType != entry.cardType || old.value != entry.value
                    || old.source != entry.source || old.durability != entry.durability
                    || old.instanceId != entry.instanceId || old.actionSkillId != entry.actionSkillId
                    || old.actionOwnerUnit != entry.actionOwnerUnit || old.actionKind != entry.actionKind
                    || old.actionTargetX != entry.actionTargetX || old.actionTargetZ != entry.actionTargetZ
                    || old.actionTargetUnitId != entry.actionTargetUnitId;
            }
            if (rebuild)
            {
                _shownDeal = deal;
                if (rotated) _handDisplayOrder.Clear();
                _shownHand.Clear();
                if (hand != null) foreach (var entry in hand) _shownHand.Add(entry.Clone());
                RebuildHandCards(hand ?? Array.Empty<HandCard>(), rotated, pendingPurchase);
            }
            for (int i = 0; i < count; i++)
            {
                var entry = hand[i];
                if (entry.IsUnit || _shownHand[i].count == entry.count) continue;
                _shownHand[i].count = entry.count;
                if (_handItemCards.TryGetValue((entry.AsItemName(), entry.durability, entry.source, entry.instanceId), out var card))
                    RefreshHandItemCount(card, entry);
            }
            return rotated && rebuild;
        }

        // PhaseKey （决策九十五：回合中枢/阶段徽章随回合数显示退役）

        // ==================== 手牌与部署瞄准（B6c） ====================

        /// <summary>重建手牌卡（B6c：复用项目唯一卡牌形态 Card.prefab——策略链渲染卡面/名/星；
        /// 外层 wrapper 承点击（卡内 raycast 全关防拦截），费用角标为手牌语义叠加层。
        /// 每选择阶段头随快照重建（Card 淡入被 OnlyDisplay 跳过，无闪烁）。
        /// 审查 R1：滚动壳（HandCards→HandScroll→HandViewport→HandContent 四层）上移
        /// BattleHud.prefab 的 hand 槽内——本方法只建卡条目；壳寻址=ResolveMiscWidgets，缺失已 Warn</summary>
        private void RebuildHandCards(IReadOnlyList<HandCard> hand, bool rotated, PendingPurchaseFlight pendingPurchase)
        {
            if (_handContent == null) return; // 壳未寻到（prefab 缺 HandCards），手牌不显示

            int oldCount = _handCardSlots.Count;
            var oldPositions = new Dictionary<string, Vector3>();
            for (int i = 0; i < _handCardSlots.Count; i++)
            {
                var s = _handCardSlots[i];
                if (s.rt != null && s.rt.parent == _handContent) oldPositions[s.key] = s.rt.position;
            }
            Dictionary<string, PreviewFlight> previewFlights = rotated
                ? CapturePreviewFlights(_handPreviewCards, _handContent) : null;

            SettleHandCardsOnRebuild(); // 拖拽/飞行/打出态收口（决策五十四：重建将销毁全部 wrapper）

            RetireHandCards(rotated);
            _handCardSlots.Clear(); // 手牌拖拽分件：槽列表随重建重铺（显示序=列表序）
            _handItemCards.Clear();
            if (_handScroll != null) _handScroll.StopMovement();

            // 显示序（决策五十四拖拽重排缓存）：纯本地显示层——协议 handCards 顺序不动；
            // 缓存命中的键按缓存序在前，新获得条目按协议序殿后
            var orderedEntries = OrderHandEntriesForDisplay(hand);
            // 无配置条目前置滤除（原循环内跳过改前置——决策五十四拖拽槽位公式要求 count=实铺数，
            // 循环内跳过会让重建摆位与拖拽让位两套 count 错位；循环内同名校验保留作防御）
            for (int i = orderedEntries.Count - 1; i >= 0; i--)
            {
                var h = orderedEntries[i];
                var id = h.AsCardId();
                if (h.IsUnit)
                {
                    if (_unitConfig?.GetUnitData(id.AsUnitName()) == null)
                    {
                        GICLog.Warn($"[BattleHud] 手牌卡 {id} 无 UnitConfig 配置，跳过");
                        orderedEntries.RemoveAt(i);
                    }
                }
                else if (CardConfigResolver.Instance?.ItemConfig?.GetItemData(id.AsItemName()) == null)
                {
                    GICLog.Warn($"[BattleHud] 手牌卡 {id} 无 ItemConfig 配置，跳过");
                    orderedEntries.RemoveAt(i);
                }
            }
            int count = orderedEntries.Count;
            // 手牌不滚动：槽宽=行宽，由 HandCluster 的布局组向左展开（禁止重新启用 ScrollRect，否则它会重置 HandContent 位置）。
            if (_handScroll != null) _handScroll.enabled = false;

            if (_handCardPrefab == null)
                _handCardPrefab = Resources.Load<GameObject>("Prefabs/Backpack/Card");
            if (_handCardPrefab == null)
            {
                GICLog.Warn("[BattleHud] Card.prefab 未找到（Resources/Prefabs/Backpack/Card），手牌不显示");
                return;
            }

            // 单位配置=[Autowired] 注入（Y10），不 Resources.Load
            // 手牌规格=Card.prefab 原生 160×240（保持收藏卡原比例，与背包同款）
            float cardWidth = 手牌卡宽, gap = 手牌卡间距; // 规格常量归手牌拖拽分件单源（决策五十四）
            float rowWidth = Mathf.Max(0, count * cardWidth + (count - 1) * gap);
            // content 宽恒=行宽+左右边距 60（**勿夹到视口宽**——窄于视口才有 Elastic 拖程，
            // "1 张卡也能滑动"；宽于视口=正常滚动），卡排相对 content 中心对称排；
            // 高=手牌窗口高+底裕（窗口顶加高防裁角标，行顶距=手牌行顶距单源）
            _handContent.sizeDelta = new Vector2(rowWidth + 120f, 手牌窗口高 + 手牌内容底裕量);
            _handContent.anchoredPosition = Vector2.zero; // 手牌行在槽内居中（槽宽=行宽，右缘由布局组锚定在炼金台左侧）
            if (_handCardsRect != null) _handCardsRect.sizeDelta = new Vector2(rowWidth, 手牌窗口高);
            RebuildBottomLayout(); // 先让布局组把新槽位摆好，后续飞入动画再按最终内容中心换算起点
            int builtIndex = 0; // 实铺序（无配置条目跳过不留洞——拖拽槽位公式同源，决策五十四）
            for (int i = 0; i < count; i++)
            {
                // 手牌条目（「获得卡片」统一）：卡+持有数量一等属性——
                // 普通/角色卡 count=局内真源（开局=备战数）；货币物品牌 count=资源池镜像
                // （发放/消耗经资源命令链即刷角标，RefreshHandCurrencyCards）
                var handEntry = orderedEntries[i];
                var cardId = handEntry.AsCardId();
                bool isUnit = handEntry.IsUnit;
                bool isCurrency = handEntry.IsCurrency;

                // 配置校验：角色查 UnitConfig、物品查 ItemConfig——条目无配置跳过并告警
                int prepareCount = 0;
                if (isUnit)
                {
                    if (_unitConfig?.GetUnitData(cardId.AsUnitName()) == null)
                    {
                        GICLog.Warn($"[BattleHud] 手牌卡 {cardId} 无 UnitConfig 配置，跳过");
                        continue;
                    }
                    prepareCount = handEntry.count;
                }
                else
                {
                    var itemData = CardConfigResolver.Instance?.ItemConfig?.GetItemData(cardId.AsItemName());
                    if (itemData == null)
                    {
                        GICLog.Warn($"[BattleHud] 手牌卡 {cardId} 无 ItemConfig 配置，跳过");
                        continue;
                    }
                    prepareCount = handEntry.count;
                }

                // 外层 wrapper=点击接收层（Button）；pivot=顶边中点，卡排相对 content 中心对称
                var wrapperGo = new GameObject($"Hand_{cardId}");
                wrapperGo.transform.SetParent(_handContent, false);
                var wrapperRt = wrapperGo.AddComponent<RectTransform>();
                wrapperRt.pivot = new Vector2(0.5f, 1f);
                wrapperRt.anchorMin = wrapperRt.anchorMax = new Vector2(0.5f, 1f);
                wrapperRt.anchoredPosition = new Vector2(HandSlotX(builtIndex, count), -手牌行顶距);
                wrapperRt.sizeDelta = new Vector2(cardWidth, 240f);
                // 命中层（透明 Image）：wrapper 需 raycast 目标才可点击/拖动（卡内 raycast 已全关防拦截）
                var hit = wrapperGo.AddComponent<UnityEngine.UI.Image>();
                hit.color = Color.clear;
                hit.raycastTarget = true;

                // 卡牌本体（唯一形态复用；保持 prefab 原生 160×240 居中——勿 stretch 压扁）
                var cardGo = Instantiate(_handCardPrefab, wrapperGo.transform, false);
                var cardRt = cardGo.GetComponent<RectTransform>();
                cardRt.anchorMin = cardRt.anchorMax = new Vector2(0.5f, 0.5f);
                cardRt.anchoredPosition = Vector2.zero;
                cardRt.sizeDelta = new Vector2(160f, 240f);

                // 卡内全部 Graphic 关 raycast——防拦截 wrapper 点击；OnlyDisplay 关 toggle 与淡入
                foreach (var graphic in cardGo.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                    graphic.raycastTarget = false;
                var card = cardGo.GetComponent<Card>();
                bool isEquipmentCard = false;
                if (!isUnit && !isCurrency)
                {
                    var equipCheck = _itemConfig?.GetItemData(cardId.AsItemName());
                    isEquipmentCard = equipCheck != null
                        && (equipCheck.subType == ItemSubType.Weapon || equipCheck.subType == ItemSubType.Accessory);
                }
                if (card != null)
                {
                    var saveData = new GIC.Framework.SaveCardData();
                    if (isUnit) saveData.SaveUnit(cardId.AsUnitName(), 1);
                    else saveData.SaveItem(cardId.AsItemName(), prepareCount);
                    card.SetViewType(ViewType.OnlyDisplay);
                    card.Init(saveData, null);
                    ApplyHandCostBadge(card, handEntry);

                    if (!isUnit)
                        _handItemCards[(cardId.AsItemName(), handEntry.durability, handEntry.source, handEntry.instanceId)] = card;
                }

                // 装备实例耐久角标（决策八十一——手牌语义叠加层，左下；装备卡显示实例耐久
                //（新鲜卡=配置满值/掠夺卡=保留值；无耐久概念〔纯词条武器〕0 不显）；与数量角标分立：
                // 数量=同实例张数、耐久=实例可补充量）
                if (isEquipmentCard && handEntry.durability > 0)
                {
                    var durGo = new GameObject("EquipDurability");
                    durGo.transform.SetParent(wrapperGo.transform, false);
                    var durRt = durGo.AddComponent<RectTransform>();
                    durRt.anchorMin = durRt.anchorMax = new Vector2(0f, 0f);
                    durRt.anchoredPosition = new Vector2(30f, 16f);
                    durRt.sizeDelta = new Vector2(44f, 24f);
                    var durText = durGo.AddComponent<TextMeshProUGUI>();
                    durText.font = BattleViewFactory.WorldTextFont;
                    durText.fontSize = 20;
                    durText.alignment = TextAlignmentOptions.Center;
                    durText.color = Palette.高亮金;
                    durText.raycastTarget = false;
                    durText.text = handEntry.durability.ToString();
                }

                // 部署费角标已并入 Card.prefab 卡面（左上角摩拉币外探+白字，
                // UnitCardViewStrategy 统一填值——手牌不叠加运行时右下金数字，三端观感一致）

                var btn = wrapperGo.AddComponent<UnityEngine.UI.Button>();
                btn.targetGraphic = hit;
                // 打出=拖拽专属（决策五十四，「当前只是点一下就算打出，非常low」）：点击=开卡牌详情
                // 面板（「点击手牌时，应当弹出卡牌详情面板」，分件 OnHandCardClicked）
                var capturedKey = HandEntryKey(handEntry); // 装备条目键含实例耐久（决策八十一）
                btn.onClick.AddListener(() => OnHandCardClicked(capturedKey));
                AttachHandCardInteraction(wrapperGo, card, capturedKey, isUnit, handEntry.value,
                    handEntry.durability, handEntry.source, handEntry.instanceId,
                    handEntry.actionSkillId, handEntry.actionOwnerUnit, handEntry.actionKind,
                    handEntry.actionTargetX, handEntry.actionTargetZ, handEntry.actionTargetUnitId);
                builtIndex++;
            }
            if (rotated)
            {
                AnimateIncomingDeal(previewFlights);
            }
            else
            {
                AnimateHandRekey(oldPositions, pendingPurchase, count);
            }
            if (oldCount == 0) ApplyBottomLayoutNow();
            else RebuildBottomLayout();
            WriteBackHandDisplayOrder(); // 显示序缓存=本次实铺序（剪除已不存在的键；拖拽重排经此跨重建保持）
            RefreshHandCardPlayStates(); // 打出条件变暗初刷（后续随资源链/快照刷新）
        }

        /// <summary>通过手牌预检后，升命等待确认，其他角色和建筑进入部署瞄准。</summary>
        private void TryDeployOrUpgrade(int unitNameValue, HandCardSlot slot)
        {
            var data = _unitConfig?.GetUnitData((UnitName)unitNameValue);
            var target = FindUpgradeTarget(data);
            EnterCardDeployment(data, target, slot);
        }

        private void RefreshHandItemCount(Card card, HandCard entry)
        {
            if (card == null || entry == null) return;
            var saveData = new GIC.Framework.SaveCardData();
            saveData.SaveItem(entry.AsItemName(), entry.count);
            card.SetViewType(ViewType.OnlyDisplay);
            card.Init(saveData, null);
            ApplyHandCostBadge(card, entry);
        }

        /// <summary>手牌/牌库费用角标：待购卡显示购买价，已购赠送卡和普通物品隐藏。</summary>
        private void ApplyHandCostBadge(Card card, HandCard entry)
        {
            if (card == null || entry == null || card.部署费角标 == null) return;
            if (entry.IsProduced)
            {
                int cost = BattleSimState.ProducedDueCost(entry, _unitConfig, _itemConfig);
                card.部署费角标.SetActive(cost > 0);
                if (cost > 0 && card.部署费数字 != null)
                {
                    card.部署费数字.text = cost.ToString();
                    float shrink = cost >= 1000 ? 0.6f : cost >= 100 ? 0.75f : 1f;
                    card.部署费数字.transform.localScale = new Vector3(shrink, shrink, 1f);
                }
                return;
            }
            if (entry.HasFreeDeploy || !entry.IsUnit) card.部署费角标.SetActive(false);
        }

        // ==================== 手牌下沉（默认沉半张避让视野，鼠标接近热区才上移） ====================

        /// <summary>手牌下沉热区轮询+升降动画（每帧 Update 顶部调用）——**「不需要
        /// 自动降下了，暂时移除这个功能」：手牌自动下沉开关默认关=手牌恒升起态**（开关在「手牌下沉」
        /// 段首位，恢复勾选即复原，本方法其余链路原样保留）：
        /// 指针入热区（HandCards 矩形四向外扩）=全升，出区=沉「半张卡到画布底缘下」；
        /// 下沉量按升起态底缘动态测量——视口比例变化/布局槽拖动缩放全自适应；
        /// 升起态底缘用「现底缘+当前下沉量」恒等重建（防随动画回环漂移）；手牌隐藏期间照常趋沉
        /// （不可见），复显即默认沉态。布局系统安全：只写 HandCards.anchoredPosition，槽锚点不动</summary>
        private void UpdateHandHover()
        {
            if (_handCardsRect == null || _canvas == null) return;
            if (!手牌自动下沉)
            {
                // 功能暂停（「暂时移除」）：手牌恒升起态。
                // 注意：HandCards 位置现由 HandCluster 布局组驱动，此处不得写 anchoredPosition（会与布局组打架）。
                _handSinkCanvas = 0f;
                return;
            }
            var canvasRt = (RectTransform)_canvas.transform;

            // 手牌槽缩放（画布量→HandCards 局部量换算；布局缩放 0.6~1.6，防 0 除）
            float slotScale = 1f;
            if (_layoutByKey.TryGetValue("hand", out var handDef) && handDef.slot != null)
                slotScale = Mathf.Max(0.01f, Mathf.Abs(handDef.slot.localScale.y));

            // 手牌壳缩放（「手牌的大小，缩小30%」：HandCards 烘焙 0.7——卡牌/间距/
            // 字体/点击区整壳等比缩小，pivot 底边=卡底线不动；下沉换算须乘壳缩放，半卡=局部量）
            float handScale = Mathf.Max(0.01f, Mathf.Abs(_handCardsRect.localScale.y));

            // 升起态底缘（距画布底缘，画布单位）：现底缘＋已应用的下沉量（首帧 anchoredPosition 尚为 0
            // 即升起位，恒等式自然成立）；半卡视觉量=120×槽缩放×壳缩放（HandCards 壳 0.7，手牌缩小批）
            float currentBottom = HandCardsBottomFromCanvasBottom(canvasRt);
            float risenBottom = currentBottom + Mathf.Max(0f, _handSinkCanvas);

            // 热区检测：指针（鼠标/末次触点）在手牌矩形+余量内=接近
            bool risen = _handCardsRect.gameObject.activeInHierarchy && IsPointerNearHand(canvasRt, Input.mousePosition);
            float targetSink = risen ? 0f : risenBottom + 手牌下沉半卡 * slotScale * handScale;

            if (_handSinkCanvas < 0f)
                _handSinkCanvas = targetSink; // 首帧直接落沉态（无升起闪现）
            else
                _handSinkCanvas = Mathf.Lerp(_handSinkCanvas, targetSink,
                    1f - Mathf.Exp(-手牌升降速度 * Time.deltaTime));

            // 应用：局部偏移=画布下沉量/（槽缩放×壳缩放）（双层缩放下局部单位视觉量随缩放）
            _handCardsRect.anchoredPosition = new Vector2(0f, -_handSinkCanvas / (slotScale * handScale));
        }

        /// <summary>HandCards 底缘距画布底缘的距离（画布单位；Overlay 画布世界角=屏幕像素，
        /// 经画布逆变换取局部 y 再平移半高）</summary>
        private float HandCardsBottomFromCanvasBottom(RectTransform canvasRt)
        {
            _handCardsRect.GetWorldCorners(_handCornersBuffer);
            float bottomY = canvasRt.InverseTransformPoint(_handCornersBuffer[0]).y;
            return bottomY + canvasRt.rect.height * 0.5f;
        }

        /// <summary>指针接近判定：画布局部指针点 ∈ HandCards 当前矩形外扩（上探+侧探，下方不外扩——
        /// 屏幕底缘无从自下接近）；商店拖拽传入实际松手坐标，避免多指时混用模拟鼠标。</summary>
        private bool IsPointerNearHand(RectTransform canvasRt, Vector2 screenPosition)
        {
            _handCardsRect.GetWorldCorners(_handCornersBuffer);
            Vector2 min = canvasRt.InverseTransformPoint(_handCornersBuffer[0]);
            Vector2 max = canvasRt.InverseTransformPoint(_handCornersBuffer[2]);
            min.x -= 手牌热区侧探;
            max.x += 手牌热区侧探;
            max.y += 手牌热区上探;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    canvasRt, screenPosition, null, out var local)) return false;
            return local.x >= min.x && local.x <= max.x && local.y >= min.y && local.y <= max.y;
        }

        /// <summary>进入使用物品瞄准（拖出可打出物品牌，首个可打出物品批）：可选格=我方
        /// 存活**非建筑**单位所在格（TeamType 口径同延奏域与 Host UseItemExecutor 校验——2v2 含队友
        /// 单位、尸体不可饮用、建筑不可饮用——报障修复「不可为建筑单位」；同格建筑+角色
        /// 共存时该格仍可选，域按单位收非按格收）。交互复用延奏精确选人（IsCurrentAimUnitTargeted
        /// 物品分支）：点格=同格多候选轮换+precise 立牌直选、待定目标描边、「完成选择」=确认提交
        /// （SubmitAim 物品分支单出口）、拖回手牌区/点非可选格/取消钮/阶段切换=反悔弹回（ExitAiming
        /// 统一收口）。</summary>
        private void EnterItemUseAim(int itemNameValue, int source)
        {
            if (_state != HudState.Idle) return; // 仅手牌态可起（同部署）
            ReturnToMainWorldForAim(); // 地脉视角=纯观察（决策九十一）：起物品瞄准自动切回主世界
            _itemUseAimItem = itemNameValue;
            _itemUseAimSource = source;
            _state = HudState.Aiming;
            _aimDef = null; // 玩家级会话（无技能按钮定义——同部署/升命）
            _pendingAimCell = null; // 新会话待定清零（防陈旧提交）
            ClosePopup();
            CloseHandCardDetail(); // 瞄准视线让位（点非可选格/拖回=反悔弹回）

            ComputeAimCells();
            ShowAimHighlights();
            ApplyStateVisibility(); // Aiming 态：取消钮现、手牌藏
            SetTip("Battle_TipAimItemUse"); // 饮用瞄准专属提示
        }

        /// <summary>进入装备物品瞄准（装备批 「和打出食物一样，需要精确指定」）：武器/
        /// 配件拖出出牌区进本会话。可选格=**可装备**的我方存活非建筑单位所在格（**决策八十一补充耐久
        /// 语义**：有空槽〔武器=weaponItem==0、配件=槽位表含零位〕∨ 已装备该物品且耐久未满〔补充
        /// 耐久目标——满耐久持有者不入选〕；快照槽位表单源；TeamType 口径同饮用域〔2v2 含队友单位；
        /// 尸体/建筑不可装备〕）。交互全复用饮用精确选人（IsCurrentAimUnitTargeted 装备分支：点格=
        /// 同格多候选轮换+precise 立牌直选+待定目标描边、「完成选择」=确认提交 SubmitAim 装备分支
        /// 单出口、拖回/点非可选格/取消钮/阶段切换=反悔弹回）。durability=拖出卡的实例耐久（提交
        /// 载荷 equipDurability——决策八十一：装备条目按耐久分实例）</summary>
        private void EnterEquipAim(int itemNameValue, int durability, int source)
        {
            if (_state != HudState.Idle) return; // 仅手牌态可起（同部署/饮用）
            ReturnToMainWorldForAim(); // 地脉视角=纯观察（决策九十一）：起装备瞄准自动切回主世界
            _equipAimItem = itemNameValue;
            _equipAimDurability = durability;
            _equipAimSource = source;
            _state = HudState.Aiming;
            _aimDef = null; // 玩家级会话（无技能按钮定义——同部署/饮用/升命）
            _pendingAimCell = null; // 新会话待定清零（防陈旧提交）
            ClosePopup();
            CloseHandCardDetail(); // 瞄准视线让位（点非可选格/拖回=反悔弹回）

            ComputeAimCells();
            ShowAimHighlights();
            ApplyStateVisibility(); // Aiming 态：取消钮现、手牌藏
            SetTip("Battle_TipAimEquip"); // 装备瞄准专属提示
        }

        /// <summary>我方核心位置（部署半径圆心）。协议核心 Unit 化：真源=快照里的
        /// 我方核心单位位置（与 Host GetCorePosition 同源语义）；防御回落=出生区中心代理→我方任一单位位</summary>
        private BattleCell FindMyCorePosition(BattleSnapshot snapshot)
        {
            // 我方协议核心（快照真源；核心免疫位移恒=出生区中心，换的是数据源正确性）
            var core = snapshot?.units.FirstOrDefault(u =>
                u.unitName == UnitName.ProtocolCore.ToString() && u.playerId == _myPlayerId);
            if (core != null) return core.position;

            var centers = AimMap.spawnCenters;
            if (centers != null && centers.Count > 0)
            {
                // 我方=（本地 1v1 惯例，BattleScreen 装配 i==0→TeamType.A 同序）
                return centers[0];
            }
            return snapshot?.units.FirstOrDefault(u => u.playerId == _myPlayerId)?.position ?? BattleCell.zero;
        }

        // ==================== 棋盘点击（拾取/瞄准） ====================

        private void OnBoardTap(Vector2 screenPos)
        {
            if (CombatInputBlocked || DeckBackpackOpen || _dragAiming || _keyboardSkillDef != null) return;
            if (ConstellationConfirmationOpen) { ExitAiming(); return; }
            if (_state == HudState.Aiming && _playedHandCard != null
                && _playedHandCard.source == (int)HandCardSource.Action
                && _playedHandCard.actionKind == 1)
            {
                if (TryPickBoardCm(screenPos, out var actionPoint, out bool validPoint) && validPoint)
                {
                    var action = new ActionData
                    {
                        playerId = _myPlayerId,
                        actionType = ActionType.PlayActionCard,
                        actionSkillId = _playedHandCard.actionSkillId,
                        actionOwnerUnit = _playedHandCard.actionOwnerUnit,
                        actionKind = _playedHandCard.actionKind,
                        actionTargetX = actionPoint.x,
                        actionTargetZ = actionPoint.y,
                        actionTargetSet = true,
                    };
                    SubmitDealtCardAction(action, _playedHandCard);
                }
                ExitAiming();
                return;
            }
            if (_state == HudState.Aiming && _playedHandCard != null
                && _playedHandCard.source == (int)HandCardSource.Action && _playedHandCard.actionKind == 3)
            {
                var candidate = PickPaperdollUnit(screenPos, _session.Player.LiveUnitSnapshot);
                if (candidate != null && candidate.playerId == _myPlayerId)
                {
                    var action = new ActionData
                    {
                        playerId = _myPlayerId,
                        actionType = ActionType.PlayActionCard,
                        actionSkillId = _playedHandCard.actionSkillId,
                        actionOwnerUnit = _playedHandCard.actionOwnerUnit,
                        actionKind = _playedHandCard.actionKind,
                        targetUnitId = candidate.unitId,
                        actionTargetSet = true,
                    };
                    SubmitDealtCardAction(action, _playedHandCard);
                }
                ExitAiming();
                return;
            }
            if (_state == HudState.Aiming && _playedHandCard != null
                && _playedHandCard.source == (int)HandCardSource.Action
                && (_playedHandCard.actionKind == 2 || _playedHandCard.actionKind == 4))
            {
                if (TryPickBoardCell(screenPos, out var policyCell, out bool inBounds) && inBounds)
                {
                    int policy = RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvas.transform as RectTransform,
                        screenPos, _canvas.worldCamera, out var policyLocal) && policyLocal.x < 0f ? 0 : 1;
                    int actionKind = _playedHandCard.actionKind;
                    var action = new ActionData { playerId = _myPlayerId, actionType = ActionType.PlayActionCard,
                        actionSkillId = _playedHandCard.actionSkillId, actionOwnerUnit = _playedHandCard.actionOwnerUnit,
                        actionKind = actionKind, actionTargetX = policy,
                        actionPrefersBurst = actionKind == 2 ? (policy == 0 ? 1 : 0) : 0,
                        actionPrefersDefense = actionKind == 4 ? (policy == 0 ? 1 : 0) : 0,
                        actionTargetSet = true };
                    SubmitDealtCardAction(action, _playedHandCard);
                }
                ExitAiming();
                return;
            }
            if (_camera == null || _board == null || _board.Map == null) return;
            if (HandCardDetailOpen)
            {
                // 点棋盘=按层收顶（同技能详情面板点外收口口径）：先收卡详情内点技能图标开的
                // 技能详情（叠在上层），再点才收卡牌详情——逐层退栈
                if (PopupOpen) { ClosePopup(); return; }
                CloseHandCardDetail();
                return;
            }

            var snapshot = _session.Player.LiveUnitSnapshot;
            if (snapshot == null) return;

            if (_state == HudState.Aiming && _deployAimUnit != 0)
            {
                if (TryPickBoardCm(screenPos, out var point, out _))
                    SubmitDeploymentAt(point);
                return;
            }

            // 点击拾取升级（「点立牌也能选中，点击立牌/所在地面/底座圆盘同规」）：
            // 立牌=55° 后仰的悬空面片，平面取格会把立牌上的点击解析到身后格（视差 §86 同族）——
            // 先做屏幕空间面片命中（多立牌重叠取离相机最近者），命中则点击目标=该单位及其所在格；
            // 未命中回落地面取格（底座圆盘/地面=原路径，选中开放任意单位语义不变——：
            // 含敌人/低级单位，行动拦截在提交时轻提示；同格多单位己方优先）。
            // 尸体立牌同样参与命中（悬空面片必须命中其格——复苏瞄准点尸体立牌的精确指定）。
            // 「尸体也能点选查看」：选中态尸体 precise 不落空——尸体可选中
            // （技能盘/详情/描边全开=查看语义，提交防线 toast+Host 权威校验照旧兜底，同敌方查看态）；
            // 瞄准态 precise 由 HandleAimTap 候选域校验收编（复苏型爆发含尸体、延奏/契约域外 precise
            // 视同未点）
            var paperdollUnit = PickPaperdollUnit(screenPos, snapshot);
            var precise = paperdollUnit;
            var targetCell = paperdollUnit?.position ?? default;
            bool targetInBounds = paperdollUnit != null;
            if (!targetInBounds && !TryPickBoardCell(screenPos, out targetCell, out targetInBounds)) return;

            switch (_state)
            {
                case HudState.Aiming:
                    // -C 自由角域放开（决策九十五蓝图 §4.1）：方向型/移动=点板内任意格即放
                    //（技能射程外钳到射程圆边、移动不限距走点）；其余域=原可选格判定
                    //（单位指向/自施放/部署/物品/装备）
                    bool freeDomain = IsFreeAngleAim();
                    RefreshLiveAimCells(snapshot);
                    if (targetInBounds && (freeDomain || _aimCells.Contains(targetCell)))
                    {
                        // -C 自由角：方向型/移动的点击落点=板面精确 cm（射程钳边；移动不限距）——
                        // 立牌命中（precise）保持格语义（点敌立牌=朝该向）；钳边落点含格无 tile=回落原格
                        if (_aimLinePreview != null)
                        {
                            // 方向技能点板与悬停使用同一连续点，不被立牌或上一段摇杆输入改向。
                            _dragAimVecX = _dragAimVecZ = 0;
                            _hoverAimCm = null;
                            _pendingAimCm = new Vector2Int(targetCell.CenterXCm, targetCell.CenterYCm);
                            if (TryPickBoardCm(screenPos, out var tickCm, out bool tickOk) && tickOk)
                            {
                                targetCell = BattleCell.FromCm(tickCm.x, tickCm.y);
                                _pendingAimCm = tickCm;
                            }
                        }
                        else if (freeDomain && precise == null
                            && TryPickBoardCm(screenPos, out var tapCm, out bool cmOk) && cmOk)
                        {
                            var landing = ClampAimLanding(tapCm);
                            var landingCell = BattleCell.FromCm(landing.x, landing.y);
                            if (AimMap.GetTerrainAtCm(landing.x, landing.y) != TileType.None)
                            {
                                targetCell = landingCell;
                                _pendingAimCm = landing;
                            }
                            else _pendingAimCm = null;
                        }
                        HandleAimTap(targetCell, precise, snapshot);
                        // 落格轻提示：不可操作技能（敌方/眷属）、已定死或资源
                        // 不足时立即提示「不会执行」，防玩家选了却不知为何没被执行；金格照常显示
                        NotifySelectionBlocked();
                        return;
                    }
                    // 瞄准态点非可选格 = 退回选中态，镜头回到角色当前位置。
                    ExitAiming();
                    return;

                case HudState.UnitSelected:
                    if (PopupOpen) { ClosePopup(); return; }          // 情况②：面板开着点外部=收面板（选中保持）
                    //：同格多单位重复点击轮换下一个；精确点到非当前选中的立牌直接选它；
                    // 点空白=取消选中
                    HandleSelectionTap(targetCell, precise, snapshot, deselectOnEmpty: true);
                    return;

                case HudState.Idle:
                    HandleSelectionTap(targetCell, precise, snapshot, deselectOnEmpty: false);
                    return;
            }
        }

        /// <summary>屏幕空间立牌命中（「点击立牌也能选中」）：遍历全部立牌视图，
        /// 当前激活面片四角投影成屏幕四边形、指针在内=命中；多立牌重叠取离相机最近者
        /// （前排先被点中）。**尸体立牌同参与命中**（悬空面片必须命中其格——复苏瞄准点尸体立牌
        /// 的精确指定；尸体可不可选由消费方按状态分流，见 OnBoardTap）</summary>
        private UnitState PickPaperdollUnit(Vector2 screenPos, BattleSnapshot snapshot)
        {
            var views = _session.Player.Views;
            if (views == null || views.Count == 0) return null;
            UnitState best = null;
            float bestDist = float.MaxValue;
            var camPos = _camera.transform.position;
            foreach (var kv in views)
            {
                var view = kv.Value;
                if (view == null) continue;
                if (view.IsSoulView) continue; // 灵魂不可点选（决策九十一：v1 灵魂无详情无瞄准交互——地脉视角纯观察）
                UnitState unit = null;
                foreach (var u in snapshot.units)
                {
                    if (u.unitId == kv.Key) { unit = u; break; }
                }
                if (unit == null) continue; // 尸体不排除——立牌仍在场（灰显），点击须命中其格
                if (!view.TryGetPaperdollWorldCorners(_paperdollCorners)) continue;

                // 四角投影 + 凸四边形点内测试（任一 winding；±1px 容差含线上）
                var q = _paperdollScreen;
                bool projected = true;
                for (int i = 0; i < 4; i++)
                {
                    if (!_camera.TryProjectToScreen(_paperdollCorners[i], out var p)) { projected = false; break; }
                    q[i] = p;
                }
                if (!projected) continue; // 任一角投影失败（相机背后）=该立牌不可点
                if (!PointInQuad(screenPos, q)) continue;

                float dist = Vector3.Distance(camPos, (_paperdollCorners[0] + _paperdollCorners[2]) * 0.5f);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = unit;
                }
            }
            return best;
        }

        /// <summary>点在凸四边形内（全 cross 同侧即命中；±1px 容差——线上/贴边算命中）</summary>
        private static bool PointInQuad(Vector2 p, Vector2[] q)
        {
            float minC = float.MaxValue, maxC = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                var a = q[i];
                var b = q[(i + 1) & 3];
                float cross = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
                if (cross < minC) minC = cross;
                if (cross > maxC) maxC = cross;
            }
            return minC >= -1f || maxC <= 1f;
        }

        /// <summary>选中态点击（立牌/地面/底座圆盘同规+同格轮换；
        /// 「尸体也能点选查看」）。precise=立牌精确指到的单位（可空，含尸体）。序=己方活体 → 队友
        /// 活体 → 敌方活体 → 尸体垫底（己方优先与旧 FindUnitAt(Mine) 兼容，队友插入使 2v2 队友
        /// 单位可选中——「任意单位可选中」补全）：
        /// ① 精确点到其它立牌 → 直接选它；重复点当前可操控角色的立牌 → 尝试自延奏；
        /// ② 其余重复点格 → 轮换到该格下一个单位（活体轮尽轮到尸体）；
        /// ③ 其余 → 按序选首个。格上无单位：deselectOnEmpty 决定点空白=取消选中（UnitSelected）或无操作（Idle）</summary>
        private void HandleSelectionTap(BattleCell cell, UnitState precise, BattleSnapshot snapshot, bool deselectOnEmpty)
        {
            if (precise != null)
            {
                if (precise.unitId != _selectedUnitId)
                {
                    SelectUnit(precise.unitId);
                    return;
                }
                if (CharacterSwitchSystem.CanSwitchTo(_session.Sim, _myPlayerId, precise.unitId))
                {
                    SubmitCharacterSwitch(precise.unitId, repeatSelection: true);
                    return;
                }
            }
            var units = UnitsAtCellOrdered(snapshot, cell);
            if (units.Count == 0)
            {
                if (deselectOnEmpty) DeselectUnit();
                return;
            }
            int selIdx = units.FindIndex(u => u.unitId == _selectedUnitId);
            if (selIdx >= 0)
            {
                SelectUnit(units[(selIdx + 1) % units.Count].unitId); // 重复点击该格 → 轮换
                return;
            }
            SelectUnit(units[0].unitId);
        }

        /// <summary>该格的可选中单位，序=己方活体 → 队友活体 → 敌方活体 → 尸体垫底（各段快照序内
        /// 保序）。「尸体也能点选查看」：尸体入轮换序（点尸体格不=取消选中）；
        /// 垫底=活体优先（默认选中目标仍是活体），精确点尸体立牌则直接选尸体（HandleSelectionTap
        /// precise 优先）。瞄准候选域（CollectAimTargets）与本序独立——延奏/契约仍只活体</summary>
        private List<UnitState> UnitsAtCellOrdered(BattleSnapshot snapshot, BattleCell cell)
        {
            var result = new List<UnitState>();
            foreach (var side in new[] { UnitSide.Mine, UnitSide.MyTeam, UnitSide.Enemy })
            {
                foreach (var u in snapshot.MainWorldUnits()) // 主世界域单源（迁移）
                {
                    if (u.isCorpse != 0) continue; // 灵魂不可选不可查看（决策九十一：已随 MainWorldUnits 收口）
                    if (u.position.x != cell.x || u.position.y != cell.y) continue;
                    bool pick = side == UnitSide.Mine ? u.playerId == _myPlayerId
                        : side == UnitSide.MyTeam ? ((TeamType)u.team == MyTeam && u.playerId != _myPlayerId)
                        : (TeamType)u.team != MyTeam;
                    if (!pick) continue;
                    //：同格查看列表滤迷雾内敌方（立牌已隐，点格不应还能翻到）
                    if (!FogVisible(u)) continue;
                    result.Add(u);
                }
            }
            foreach (var u in snapshot.MainWorldUnits()) // 尸体垫底段（不分敌我——查看语义无优先级需求；迁移）
            {
                if (u.isCorpse == 0) continue; // 灵魂永不入查看域=维度隔离收口（决策九十一）
                if (u.position.x != cell.x || u.position.y != cell.y) continue;
                if (!FogVisible(u)) continue;
                result.Add(u);
            }
            return result;
        }

        // ==================== 指定单位型瞄准目标（同格多候选重复点击轮换+拖动瞄准头像盘） ====================

        /// <summary>当前瞄准是否指定单位型（延奏/契约/单位指向型爆发——IsUnitTargeted 单源；
        /// 使用物品会话=同构精确选人——报障修复「打出物品需要和延奏一样精确的选择某个
        /// 角色」：同格多候选点击轮换+立牌 precise 直选+待定目标描边全链复用，域=CollectAimTargets
        /// 物品分支）；部署瞄准（_aimDef=null 且 _itemUseAimItem=0）与方向型/自施放恒 false</summary>
        private bool IsCurrentAimUnitTargeted()
        {
            if (_itemUseAimItem != 0) return true; // 使用物品=指定单位型（延奏同构精确选人）
            if (_equipAimItem != 0) return true;   // 装备物品=指定单位型（装备批：饮用同构精确选人）
            if (_aimDef == null) return false;
            var data = GetSelectedSkillData(_aimDef);
            return data != null && data.IsUnitTargeted();
        }

        /// <summary>瞄准目标域枚举（与 ComputeAimCells 同域同序单源——caster 队伍口径；查看敌方单位时
        /// 目标域随施法者视角）：延奏=施法者队伍存活；契约=敌队存活；
        /// 单位指向型爆发=施法者队伍**含尸体**（复苏目标，docs/05 §5.4 例外条款）。
        /// cell=null 全域（头像盘/高亮格生成）；非空=该格候选（点格轮换）。序=快照序（轮换确定性）</summary>
        private void CollectAimTargets(BattleSnapshot snapshot, BattleCell? cell, List<UnitState> into)
        {
            // 使用物品分支（报障修复）：目标域=我方存活**非建筑**单位（「不可为
            // 建筑单位」——给建筑喂物品无意义；TeamType 口径同延奏域——2v2 含队友单位；尸体不可饮用）。
            // 独立于下方技能 caster 域（物品无施法者）。precise 域校验随域自动排除建筑——点建筑立牌
            // 视同未点，同延奏点尸体立牌先例。
            if (_itemUseAimItem != 0)
            {
                foreach (var u in snapshot.MainWorldUnits()) // 主世界域单源（迁移）
                {
                    if (u.isCorpse != 0) continue; // 灵魂不可饮用（决策九十一：已随 MainWorldUnits 收口）
                    if ((TeamType)u.team != MyTeam) continue;
                    if (IsBuildingUnitState(u)) continue;
                    if (cell.HasValue && (u.position.x != cell.Value.x || u.position.y != cell.Value.y)) continue;
                    if (!AimMap.HasTile(u.position.x, u.position.y)) continue;
                    into.Add(u);
                }
                return;
            }
            // 装备物品分支（装备批；决策八十一补充耐久域）：目标域=**可装备**的我方存活
            // 非建筑单位——有空槽 ∨ 已装备该物品且耐久未满（补充耐久目标；同物永不双槽=持有恒走
            // 补充路径，满耐久/持有他物槽满不入选=不可点的空反馈，免提交后被 Host 拒）。物品种类经
            // _itemConfig 单源判定（EquipTargetQualifies 单出口）
            if (_equipAimItem != 0)
            {
                foreach (var u in snapshot.MainWorldUnits()) // 主世界域单源（迁移）
                {
                    if (u.isCorpse != 0) continue; // 灵魂不可装备（决策九十一：已随 MainWorldUnits 收口+无装备）
                    if ((TeamType)u.team != MyTeam) continue;
                    if (IsBuildingUnitState(u)) continue;
                    if (!EquipTargetQualifies(u, _equipAimItem)) continue;
                    if (cell.HasValue && (u.position.x != cell.Value.x || u.position.y != cell.Value.y)) continue;
                    if (!AimMap.HasTile(u.position.x, u.position.y)) continue;
                    into.Add(u);
                }
                return;
            }
            var skillData = GetSelectedSkillData(_aimDef);
            if (skillData?.IsUnitTargeted() != true) return;
            var sel = snapshot.units.FirstOrDefault(u => u.unitId == _selectedUnitId);
            if (sel == null) return;
            foreach (var u in snapshot.MainWorldUnits()) // 主世界域单源（迁移：灵魂排除=维度隔离，延奏/契约全拒）
            {
                if (cell.HasValue && (u.position.x != cell.Value.x || u.position.y != cell.Value.y)) continue;
                if (IsSkillAimTarget(skillData, sel, u)) into.Add(u);
            }
        }

        /// <summary>瞄准态点击可选格——** 点击即放**（决策九十五，蓝图 §4.1「点击式=英雄联盟：点
        /// 目标点/目标单位即放」——取代 待定制；**同格多候选轮换交互退役**，精确指定=
        /// 点立牌 precise 直选〔复苏爆发点尸体立牌=直选尸体〕；防线/资源拦截=SubmitAim false 保持
        /// 瞄准态可再点）。装备瞄准点空域反馈（决策八十一）保留在拦截路径</summary>
        private void HandleAimTap(BattleCell cell, UnitState precise, BattleSnapshot snapshot)
        {
            if (IsCurrentAimUnitTargeted())
            {
                var candidates = new List<UnitState>();
                CollectAimTargets(snapshot, cell, candidates);
                if (candidates.Count > 0)
                {
                    var target = precise == null ? candidates[0] : candidates.Find(c => c.unitId == precise.unitId);
                    if (target == null && _equipAimItem == 0 && _itemUseAimItem == 0)
                    {
                        // 立牌的明确点选不能改投同格的另一个单位。
                        ClearPendingAimCell();
                        return;
                    }
                    target ??= candidates[0];
                    _pendingTargetUnitId = target.unitId;
                    SetPendingAimCell(cell);
                    RefreshOutlines(); // 目标描边反馈（提交成功随 ExitAiming 收口）
                    TrySubmitPendingAim();
                    return;
                }
                // 点格无候选（域外）——该格有我方存活非建筑单位且持有该物品但已满（耐久满/层满）
                // → toast 提示（耐件/堆件分流键）；其余空格静默（原行为）
                if (_equipAimItem != 0)
                {
                    var tapped = FindUnitAt(snapshot, cell, UnitSide.MyTeam) ?? precise;
                    if (tapped != null && !IsBuildingUnitState(tapped)
                        && UnitHoldsItem(tapped, _equipAimItem) && !EquipTargetQualifies(tapped, _equipAimItem))
                        ShowBattleToast(EquipFullToastKey(_equipAimItem));
                }
            }
            SetPendingAimCell(cell); // 方向型/部署：金格反馈（拦截=保持待定可视化）
            if (_pendingTargetUnitId != null)
            {
                _pendingTargetUnitId = null;
                RefreshOutlines();
            }
            TrySubmitPendingAim();
        }

        /// <summary>待定格+目标单位（拖动瞄准路径消费）：头像命中=直接指定该单位；无精确目标=该格首个
        /// 候选（锥角锁定回落同口径）。同格幂等快路径——锥角锁定连续命中同格不重算候选（免逐帧分配）</summary>
        private void SetPendingAimCellWithTarget(BattleCell cell, UnitState unit)
        {
            bool sameCell = _pendingAimCell.HasValue && _pendingAimCell.Value.Equals(cell);
            if (unit != null && unit.position.Equals(cell))
            {
                if (sameCell && _pendingTargetUnitId == unit.unitId) return; // 同格同目标幂等
                SetPendingAimCell(cell);
                _pendingTargetUnitId = unit.unitId;
                RefreshOutlines();
                return;
            }
            // 无精确目标：同格且目标已定（或方向型无目标语义）→幂等直通（金格本就同格无操作）
            if (sameCell && (!IsCurrentAimUnitTargeted() || !string.IsNullOrEmpty(_pendingTargetUnitId)))
                return;
            string targetId = null;
            if (IsCurrentAimUnitTargeted())
            {
                var candidates = new List<UnitState>();
                CollectAimTargets(_session.Player.LiveUnitSnapshot, cell, candidates);
                if (candidates.Count > 0) targetId = candidates[0].unitId;
            }
            SetPendingAimCell(cell);
            _pendingTargetUnitId = targetId;
            RefreshOutlines();
        }

        /// <summary>提交时刻待定目标解析：_pendingTargetUnitId 仍在待定格上才有效
        /// （目标当拍死亡/换格残留由快照对账拦下），有效则优先于格上按域找（FindUnitAt 旧行为回落）</summary>
        private UnitState ResolvePendingTarget(BattleSnapshot snapshot, BattleCell cell)
        {
            if (string.IsNullOrEmpty(_pendingTargetUnitId) || !IsCurrentAimUnitTargeted()) return null;
            UnitState u = null;
            foreach (var x in snapshot.units)
            {
                if (x.unitId == _pendingTargetUnitId) { u = x; break; }
            }
            if (u == null || u.position.x != cell.x || u.position.y != cell.y) return null;
            return u;
        }

        // ==================== 选中/待定目标描边（「选中时立牌加描边，颜色=所属玩家色」） ====================

        /// <summary>描边统一收口（全量遍历按幂等开关写，≤70 单位低频调用）：三个槽各至多一组——
        /// ① 选中单位（瞄准态选中仍在=描边保持）；② 指定单位型瞄准的待定目标（点击轮换/头像盘悬停
        /// 的目标反馈）；③ 直线技能活动方向的预计命中单位（「对预计有效单位高亮
        /// 描边，复用现有描边」——数据源=_aimHitUnitIds，UpdateAimHitPreview 单点维护）。
        /// 只提亮现有外纸边；不换色相、不改线宽。</summary>
        private void RefreshOutlines()
        {
            var views = _session?.Player?.Views;
            if (views == null) return;
            string selected = _selectedUnitId;
            string target = _state == HudState.Aiming && !_aimOverCancel && !string.IsNullOrEmpty(_pendingTargetUnitId)
                ? _pendingTargetUnitId
                : null;
            bool hitPreview = _state == HudState.Aiming && !_aimOverCancel && _aimHitUnitIds.Count > 0;
            foreach (var kv in views)
            {
                var view = kv.Value;
                if (view == null) continue;
                view.SetSelectedOutline(kv.Key == selected || kv.Key == target
                    || (hitPreview && _aimHitUnitIds.Contains(kv.Key)));
            }
        }

        /// <summary>先按显示面校正视差，再将 XZ 投回棋盘；视觉坡度不参与逻辑查询。</summary>
        private bool TryPickBoardCell(Vector2 screenPos, out BattleCell cell, out bool inBounds)
        {
            cell = default;
            inBounds = false;
            if (AimMap.HasFineTerrain)
            {
                if (!TryPickBoardCm(screenPos, out var point, out inBounds)) return false;
                cell = new BattleCell(BattleMapData.FloorDiv(point.x, CellMetrics.ChunkSizeCm),
                    BattleMapData.FloorDiv(point.y, CellMetrics.ChunkSizeCm));
                return true;
            }
            if (!TryProjectOntoBoard(screenPos, out var world)) return false;
            cell = _board.WorldToCell(world);
            inBounds = AimMap.HasTile(cell.x, cell.y);
            return true;
        }

        /// <summary>单位侧向（三轮审查 C2）：Mine=操控权归属（playerId）、
        /// MyTeam/Enemy=阵营判定（TeamType）——三个语义勿再用 playerId 比较敌我</summary>
        private enum UnitSide { Mine, MyTeam, Enemy }

        private UnitState FindUnitAt(BattleSnapshot snapshot, BattleCell cell, UnitSide side,
            bool includeCorpses = false)
        {
            foreach (var u in snapshot.MainWorldUnits()) // 主世界域单源（迁移）
            {
                if (u.isCorpse != 0 && !includeCorpses) continue; // 尸体默认不可选（单位指向型爆发例外——复苏目标）；灵魂排除=维度隔离收口
                if (u.position.x != cell.x || u.position.y != cell.y) continue;
                bool pick;
                if (side == UnitSide.Mine) pick = u.playerId == _myPlayerId;          // 操控权（B7 分端=本机玩家）
                else if (side == UnitSide.MyTeam) pick = (TeamType)u.team == MyTeam;  // 我军（2v2 含队友单位）
                else pick = (TeamType)u.team != MyTeam;                               // 敌军
                if (!pick) continue;
                // （D4 单位类零泄露）：点格选敌——迷雾内敌方不可中
                //（渲染器已禁=立牌 precise 直选天然失效，此处补点格路径）
                if (!FogVisible(u)) continue;
                return u;
            }
            return null;
        }

        // ==================== 状态机 ====================

        private void SelectUnit(string unitId)
        {
            if (_selectedUnitId != unitId)
            {
                CancelSkillButtonPresses();
                CancelBufferedSkill();
                SuspendMovement(releaseControl: true);
                if (_state != HudState.Aiming && PopupOpen) ClosePopup();
            }
            ExitAiming();
            _selectedUnitId = unitId;
            _state = HudState.UnitSelected;
            ApplyStateVisibility(); // 先态显隐、后数据刷新——无数据技能键的隐藏由 RefreshSkillButtons 终态定
            RefreshSkillButtons();
            ShowSelectMarker(unitId);
            RefreshOutlines(); // 提亮选中描边（ExitAiming 已随收口刷过一次）
            UpdateQuickSelectionHighlight(); // 快捷面板行高亮随选中即时刷新
            SetTip("Battle_TipUnitSelected");
            SubmitCharacterSwitch(unitId);
        }

        private void DeselectUnit()
        {
            CancelSkillButtonPresses();
            CancelBufferedSkill();
            SuspendMovement(releaseControl: true);
            ExitAiming();
            _selectedUnitId = null;
            _state = HudState.Idle;
            ClosePopup();
            HideSelectMarker();
            ApplyStateVisibility();
            RefreshOutlines(); // 选中/目标描边随选中一并清
            UpdateQuickSelectionHighlight(); // 快捷面板行高亮随取消选中即时清
            SetTip("Battle_TipSelect");
        }

        private void EnterAiming(SkillButtonDef def, bool keyboard = false)
        {
            if (def == null) return;
            ReturnToMainWorldForAim(); // 地脉视角=纯观察（决策九十一）：起瞄准自动切回主世界（主世界单位在地脉视角隐藏——不切回=瞄准空板）
            _aimDef = def;
            _state = HudState.Aiming;
            _pendingAimCell = null; // 新瞄准会话待定清零
            _pendingTargetUnitId = null; // 待定目标随会话清零（指定单位型轮换）
            _pendingAimCm = null; // -C 连续落点随会话清（新会话无落点）
            SetAimSelectRing(def, true);
            ClosePopup();
            CloseHandCardDetail(); // 手牌卡详情让位瞄准视线
            if (!keyboard) ComputeAimCells(); // 键盘按光标实时拾取目标，不预建头像盘的候选格。
            ShowAimHighlights();
            ApplyStateVisibility(); // Aiming 态：技能盘+移动+取消可见、手牌藏
            RefreshOutlines();      // 瞄准态选中描边保持（目标未定=null 槽）
            SetTip(keyboard ? "Battle_TipKeyboardSkillAim" : def.IsMove
                ? "Battle_TipAimMove"
                : IsLineSkill(def) ? "Battle_TipAimDirection" : "Battle_TipAimSkill");
            BeginSkillVideoWarmup(def);
        }

        private void BeginSkillVideoWarmup(SkillButtonDef def)
        {
            if (!Application.isMobilePlatform || def.IsMove || string.IsNullOrEmpty(_selectedUnitId)
                || string.IsNullOrEmpty(_myPlayerId)) return;
            var player = _session?.Player;
            if (player == null || !player.Views.TryGetValue(_selectedUnitId, out var view) || view == null
                || view.OwnerPlayerId != _myPlayerId || view.IsFamiliar) return;
            var skill = GetSelectedSkillData(def);
            if (skill != null && skill.skillType == def.type && view.BeginAimedVideoWarmup(skill.当前动作片))
                _skillVideoWarmView = view;
        }

        private void EndSkillVideoWarmup(bool submitted)
        {
            var view = _skillVideoWarmView;
            _skillVideoWarmView = null;
            if (view != null) view.EndAimedVideoWarmup(submitted);
        }

        /// <summary>直线技能用自由角指示器；移动、单位指向与自施放不属于直线技能。</summary>
        private bool IsLineSkill(SkillButtonDef def)
        {
            if (def == null || def.IsMove) return false;
            var data = GetSelectedSkillData(def);
            return data != null
                && data.skillType != SkillType.Interact
                && !data.IsUnitTargeted()
                && !data.IsSelfCast();
        }

        /// <summary>地脉视角=纯观察（决策九十一）：一切瞄准/打出交互入口先自动切回
        /// 主世界视角（主世界单位在地脉视角隐藏——不切回=瞄空板）。与维度切换钮的「先收瞄准再切」
        /// 互不冲突：本守卫先行时无在途瞄准</summary>
        private void ReturnToMainWorldForAim()
        {
            var player = _session?.Player;
            if (player != null && player.CurrentDimension != BattleDimension.MainWorld)
                player.SetDimensionView(BattleDimension.MainWorld);
        }

        /// <summary>维度切换钮（决策九十一）：主世界↔地脉观察视角循环（纯视觉——战斗逻辑/协议/
        /// Host 零感知，LAN 各端独立）。瞄准/打出会话先收（地脉=纯观察）；地脉视角下按技能/打出键
        /// 经 ReturnToMainWorldForAim 自动切回。音效=开关切换咔哒（UiSfx 备用库存位）</summary>
        private void OnDimensionButtonClicked()
        {
            if (_layoutEditing) return;
            CancelBufferedSkill();
            SuspendMovement(releaseControl: true);
            ExitAiming(); // 地脉纯观察：先收瞄准会话，包括尚未达到长按阈值的技能键。
            _session?.Player?.ToggleDimensionView();
            UiSfx.Play(UiSfxKind.Toggle);
        }

        private void ExitAiming()
        {
            ClearKeyboardSkillPress();
            if (_state != HudState.Aiming) return;
            EndSkillVideoWarmup(false);
            HideConstellationOptions();
            _aimPointer.Clear(); // 仅结束右手瞄准；移动意图不经这里收口。
            _dragAimVecX = 0; // 自由角向量随会话清（防陈旧向量污染下一次上交）
            _dragAimVecZ = 0;
            _pendingAimCm = null; // -C 连续落点随会话清（防陈旧落点污染下一次上交/指示器）
            _hoverAimCm = null;
            HideDragWheel();      // 圆盘随会话收口（EndDrag 已隐藏，此处=外部退出安全网，幂等）
            ClosePopup();         // 详情面板随会话收口（点击循环：详情模式=瞄准+面板并开，
                                  // 任何瞄准退出路径——点非可选格/取消钮/确认提交/阶段切换——面板一并收）
            // 待定金格随高亮 quad 一并消失（ClearHighlights 销 quad），字段清零防陈旧提交
            _pendingAimCell = null;
            _pendingTargetUnitId = null; // 待定目标随会话收口
            _hoverAimCell = null; // 悬停态随高亮层同清（quad 已销，残留引用无意义）
            // 部署/使用物品瞄准：回手牌态（无选中单位；_aimDef=null 时 SetAimSelectRing 安全跳过）——
            // 物品会话同构收口（首个可打出物品批：提交成功/反悔弹回后，数量扣减由
            // ItemConsume 命令镜像驱动——卡本体恒飞回不销毁）
            bool wasDeployAim = _deployAimUnit != 0;
            if (wasDeployAim)
            {
                _deployFromDrag = false;
                _pendingDeployRequest = 0;
                _rejectedDeployPoint = null;
                ClearDeployGhost();
            }
            bool wasItemUseAim = _itemUseAimItem != 0;
            bool wasEquipAim = _equipAimItem != 0; // 装备会话同构收口（装备批）
            bool wasActionCardAim = _playedHandCard?.source == (int)HandCardSource.Action;
            _deployAimUnit = 0;
            _itemUseAimItem = 0;
            _itemUseAimSource = 0;
            _equipAimItem = 0;
            _equipAimDurability = 0; // 装备实例耐久随会话清（决策八十一）
            _equipAimSource = 0;
            if (wasActionCardAim && _playedHandCard != null) _playedHandCard = null;
            if (wasDeployAim || wasItemUseAim || wasEquipAim || wasActionCardAim)
            {
                _state = _selectedUnitId == null ? HudState.Idle : HudState.UnitSelected;
                _aimDef = null;
                _aimCells.Clear();
                _aimRecommendedCells.Clear();
                ClearHighlights();
                ApplyStateVisibility();
                RefreshOutlines(); // 目标描边随会话收口（部署路径无选中=全灭）
                // 打出卡飞回手牌槽（「不应该把我的卡销毁」：卡不消耗可重复出战——
                // 提交成功/拖回反悔/取消钮/超时/阶段切换全部同一收口飞回，无消耗销毁路径）
                if (_playedHandCard != null) FlyHandCardToSlot(_playedHandCard);
                SetTip(_selectedUnitId == null ? "Battle_TipSelect" : "Battle_TipUnitSelected");
                return;
            }
            _state = HudState.UnitSelected;
            SetAimSelectRing(_aimDef, false);
            _aimDef = null;
            _aimCells.Clear();
            _aimRecommendedCells.Clear();
            ClearHighlights();
            ApplyStateVisibility();
            RefreshOutlines(); // 目标描边随会话收口、选中描边保持
            SetTip("Battle_TipUnitSelected");
        }

        /// <summary>瞄准态视觉反馈：亮/灭对应技能按钮的两束环绕光束（「让两束光，
        /// 环绕飞行选中的技能按钮」——色=选中单位元素色；旧打钩图 skillSelect 不点亮，
        /// prefab 节点保留仅供非战斗屏复用）</summary>
        private void SetAimSelectRing(SkillButtonDef def, bool on)
        {
            if (def == null) return;
            if (!on)
            {
                if (def.orbitFx != null) def.orbitFx.gameObject.SetActive(false);
                return;
            }
            if (def.orbitFx == null) def.orbitFx = OrbitBeamsUi.Create(def.rect);
            def.orbitFx.SetColor(SelectedElementColor());
            def.orbitFx.gameObject.SetActive(true);
        }

        /// <summary>选中单位的元素色（技能按钮环绕光束用；与 SkillIconView.InitWithData 底图
        /// 染色同源=ElementFactionConfig.GetElementColor(selfElement)，无配置回退物理灰）</summary>
        private Color SelectedElementColor()
        {
            var unitData = GetSelectedUnitData();
            return ElementFactionConfig.Instance != null
                ? ElementFactionConfig.Instance.GetElementColor(
                    unitData != null ? unitData.selfElement : ElementType.Physical)
                : Palette.高亮金;
        }

        private readonly List<UnitState> _confirmedAimTargets = new List<UnitState>();
        private readonly HashSet<BattleCell> _confirmedAimCells = new HashSet<BattleCell>();

        private void ComputeAimCells()
        {
            FillLiveAimCells(_session.Player.LiveUnitSnapshot);
            ApplyLiveAimCells();
        }

        private void FillLiveAimCells(BattleSnapshot units)
        {
            _confirmedAimCells.Clear();
            _confirmedAimTargets.Clear();
            if (units == null) return;
            if (IsCurrentAimUnitTargeted())
            {
                CollectAimTargets(units, null, _confirmedAimTargets);
                foreach (var target in _confirmedAimTargets) _confirmedAimCells.Add(target.position);
            }
            else if (GetSelectedSkillData(_aimDef)?.IsSelfCast() == true)
            {
                var caster = _session.Player.FindLiveUnit(_selectedUnitId);
                if (caster != null && AimMap.HasTile(caster.position.x, caster.position.y))
                    _confirmedAimCells.Add(caster.position);
            }
        }

        private void ApplyLiveAimCells()
        {
            _aimCells.Clear();
            _aimCells.UnionWith(_confirmedAimCells);
            _aimRecommendedCells.Clear();
            _aimRecommendedCells.UnionWith(_confirmedAimCells);
        }

        private void RefreshLiveAimCells(BattleSnapshot units)
        {
            if (_state != HudState.Aiming || _deployAimUnit != 0 || _keyboardSkillDef != null
                || ConstellationConfirmationOpen || IsFreeAngleAim()) return;
            FillLiveAimCells(units);
            if (_pendingAimCell.HasValue && !_confirmedAimCells.Contains(_pendingAimCell.Value)) ClearPendingAimCell();
            if (_aimCells.SetEquals(_confirmedAimCells)) return;
            ApplyLiveAimCells();
            ShowAimHighlights();
            if (_pendingAimCell.HasValue) RefreshCellVisual(_pendingAimCell.Value);
            if (_hoverAimCell.HasValue) RefreshCellVisual(_hoverAimCell.Value);
        }

        /// <summary>单位名 → UnitData（快照 unitName 为枚举名字符串；查不到返回 null——
        /// 单位名缺配置时预判按"无碰撞规则"处理，Host 结算仍是权威）</summary>
        private UnitConfig.UnitData TryGetUnitData(string unitName)
        {
            return Enum.TryParse(unitName, out UnitName name) && _unitConfig != null
                ? _unitConfig.GetUnitData(name)
                : null;
        }

        /// <summary>快照单位是否建筑（物品饮用域排除用——UnitConfig.unitType 单源；建筑含协议核心）</summary>
        private bool IsBuildingUnitState(UnitState u)
        {
            var data = u == null ? null : TryGetUnitData(u.unitName);
            return data != null && data.unitType == UnitType.Building;
        }

        /// <summary>快照单位是否有空配件槽（装备批）：accessoryItems 槽位表（0=空槽）含零位
        /// 即有空——与 Host UnitEquipment.HasFreeAccessorySlot 同构（快照真源，长度=层级槽位数）</summary>
        private static bool HasFreeAccessorySlot(UnitState u)
        {
            if (u?.accessoryItems == null) return false;
            foreach (var slot in u.accessoryItems)
                if (slot == 0) return true;
            return false;
        }

        /// <summary>装备目标合格判定（决策八十一补充耐久域单出口——瞄准域/提交防线两处同源）：
        /// 未持有+有空槽 ∨ 持有该物品且槽位计数器<上限（**同物永不双槽**——持有恒走补充路径，
        /// 满=不入选——「已经满耐久/已叠满，选择单位时要提示」由 HandleAimTap 点选域外满持有者
        /// 给 toast；无耐久概念装备〔Durability 与 EquipStackLimit 均 0〕持有即恒满不入选）。
        /// 上限=SlotCap 统一原语：耐久件=配置 Durability、堆叠件=配置 EquipStackLimit（互斥取大）。
        /// 武器=weaponItem 单槽；配件=槽位表扫描（空位或该物命中即判）</summary>
        private bool EquipTargetQualifies(UnitState u, int itemNameValue)
        {
            var equipData = _itemConfig?.GetItemData((ItemName)itemNameValue);
            if (equipData == null) return false;
            bool isWeapon = equipData.subType == ItemSubType.Weapon;
            var item = (ItemName)itemNameValue;
            if (isWeapon)
            {
                if (u.weaponItem == 0) return true; // 未持有+武器槽恒 1（空=有空槽）
                return u.weaponItem == itemNameValue
                    && UnitEquipment.CanRefillFromCard(item, u.weaponDurability, _equipAimDurability);
            }
            if (u?.accessoryItems == null) return false;
            bool hasEmptySlot = false;
            for (int i = 0; i < u.accessoryItems.Count; i++)
            {
                int slot = u.accessoryItems[i];
                if (slot == 0) hasEmptySlot = true;
                if (slot == itemNameValue)
                {
                    int counter = u.accessoryDurability != null && i < u.accessoryDurability.Count
                        ? u.accessoryDurability[i] : 0;
                    return UnitEquipment.CanRefillFromCard(item, counter, _equipAimDurability);
                }
            }
            return hasEmptySlot;
        }

        /// <summary>装备「已满」提示键分流（决策八十一——点选满持有者/提交防线共用）：
        /// 堆叠配件=Battle_EquipStackFull（已叠满）、耐久配件=Battle_EquipDurabilityFull（耐久已满）</summary>
        private string EquipFullToastKey(int itemNameValue)
        {
            var equipData = _itemConfig?.GetItemData((ItemName)itemNameValue);
            return equipData != null && equipData.GetInt(nameof(SkillParamKey.EquipStackLimit), 0) > 0
                ? "Battle_EquipStackFull"
                : "Battle_EquipDurabilityFull";
        }

        /// <summary>快照单位是否持有指定物品（任意槽——武器+配件槽位表扫描；满/未满不判）</summary>
        private static bool UnitHoldsItem(UnitState u, int itemNameValue)
        {
            if (u == null) return false;
            if (u.weaponItem == itemNameValue) return true;
            if (u.accessoryItems == null) return false;
            foreach (var slot in u.accessoryItems)
                if (slot == itemNameValue) return true;
            return false;
        }

        /// <summary>移动推荐预判的落点合法性（残留审计 B4，docs/active/49）：与 Host 连续空间
        /// 同口径——地形可走 + 碰撞圆不重叠（旧「格体积上限 3 + blockAllies 格内判定」已随
        /// 即时制退役）。属提示非校验——Host 结算兜底不变；运行时 Buff 修改不可见。</summary>
        private bool CanMoveEnterPreview(BattleCell cell, UnitState self, UnitConfig.UnitData selfData,
            BattleSnapshot snapshot)
        {
            var forceType = selfData != null ? selfData.normalMoveType : ForceType.Walk;

            int selfRadiusCm = Mathf.RoundToInt(
                BattleMetrics.CylinderDiameterOf(selfData) * CellMetrics.CellSizeCm * 0.5f);
            int xCm = cell.CenterXCm, zCm = cell.CenterYCm;
            if (AimMap.HasFineTerrain
                ? BattleTerrainRules.CheckFootprint(AimMap, new Vector2Int(xCm, zCm), selfRadiusCm, forceType)
                    != BattleTerrainRules.Placement.Allowed
                : !AimMap.IsPassable(cell.x, cell.y, forceType)) return false;
            foreach (var u in snapshot.units)
            {
                if (u.unitId == self.unitId) continue; // 含尸体——尸体保留碰撞
                var occupantData = TryGetUnitData(u.unitName);
                int otherRadiusCm = Mathf.RoundToInt(
                    BattleMetrics.CylinderDiameterOf(occupantData) * CellMetrics.CellSizeCm * 0.5f);
                long touch = selfRadiusCm + otherRadiusCm;
                long dx = u.PosXCm() - xCm;
                long dz = u.PosZCm() - zCm;
                if (dx * dx + dz * dz < touch * touch) return false;
            }
            return true;
        }

        /// <summary>提交物品、装备、移动或技能瞄准；部署使用独立的厘米坐标入口。</summary>
        private bool SubmitAim(BattleCell cell)
        {
            // 使用物品分支（首个可打出物品批；报障修复精确选人）：点我方单位格=使用上交
            //（玩家级行动占配额、不耗体力——docs/05 §5.0）；目标=延奏同构精确选择——ResolvePendingTarget
            //（点格轮换/precise 立牌直选的待定目标）优先，FindUnitAt 按域找仅作残留回落；建筑不可饮用
            //（兜底防线——域已排除，回落残留态再拦一次）；Host UseItemExecutor 手牌持有/目标/建筑校验兜底
            if (_itemUseAimItem != 0)
            {
                var itemSnapshot = _session.Player.LiveUnitSnapshot;
                var drinker = ResolvePendingTarget(itemSnapshot, cell)
                    ?? FindUnitAt(itemSnapshot, cell, UnitSide.MyTeam); // 存活我方（TeamType 口径；尸体默认排除）
                if (drinker != null && IsBuildingUnitState(drinker))
                    drinker = null; // 建筑防线（域已排除，防回落残留态）
                if (drinker == null)
                {
                    // 待定格在确认时已失效（同拍先手被杀/残留目标已离开）——不提交保持瞄准态，换格/取消
                    GICLog.Info($"[BattleHud] 使用物品目标格 {cell} 无我方存活可饮用单位，未提交");
                    return false;
                }
                var useAction = new ActionData
                {
                    playerId = _myPlayerId,
                    actionType = ActionType.UseItem,
                    useItemId = _itemUseAimItem,
                    itemCardSource = _itemUseAimSource,
                    targetUnitId = drinker.unitId,
                };
                // 日志先于 SubmitAction（同部署分支勘正——ExitAiming 同步清零会把物品读成 None）
                GICLog.Info($"[BattleHud] {_myPlayerId} 上交：使用 {(ItemName)_itemUseAimItem} → {drinker.unitId}");
                if (!SubmitDealtCardAction(useAction, _playedHandCard)) return false;
                ExitAiming(); // 打出卡经 ExitAiming 统一飞回手牌槽（数量扣减由 ItemConsume 命令镜像）
                return true;
            }

            // 装备物品分支（装备批；决策八十一补充耐久）：点可装备的我方单位格=装备/补充
            // 耐久上交（玩家级行动占配额、不耗体力——装备即消耗 docs/01）；目标=饮用同构精确选择
            //（ResolvePendingTarget 优先，FindUnitAt 回落残留态再核合格性——满耐久/槽满/建筑=拦截
            // 不提交保持瞄准态）；**equipDurability=拖出卡的实例耐久**（装备条目按耐久分实例）；
            // Host EquipItemExecutor 手牌实例/目标/槽位/满耐久四重校验兜底
            if (_equipAimItem != 0)
            {
                var equipSnapshot = _session.Player.LiveUnitSnapshot;
                var equipTarget = ResolvePendingTarget(equipSnapshot, cell)
                    ?? FindUnitAt(equipSnapshot, cell, UnitSide.MyTeam); // 存活我方（TeamType 口径；尸体默认排除）
                if (equipTarget != null && IsBuildingUnitState(equipTarget))
                    equipTarget = null; // 建筑防线（域已排除，防回落残留态）
                if (equipTarget != null && !EquipTargetQualifies(equipTarget, _equipAimItem))
                {
                    // 合格性防线（域已排除，防回落残留态——同拍竞态：先手装备把槽占满/补满耐久）。
                    // 提示分流：持有该物品必然满耐久（未满会在合格判定入选）→「耐久已满」；否则=无空槽
                    var rejected = equipTarget;
                    equipTarget = null;
                    // 提示分流：持有该物（必然满——未满会入选）→ 已满键（耐久/堆叠件分流）；否则=无空槽
                    ShowBattleToast(UnitHoldsItem(rejected, _equipAimItem)
                        ? EquipFullToastKey(_equipAimItem) : "Battle_EquipSlotFull");
                }
                if (equipTarget == null)
                {
                    GICLog.Info($"[BattleHud] 装备目标格 {cell} 无可装备的我方存活单位，未提交");
                    return false;
                }
                var equipAction = new ActionData
                {
                    playerId = _myPlayerId,
                    actionType = ActionType.EquipItem,
                    equipItemId = _equipAimItem,
                    equipDurability = _equipAimDurability, // 实例耐久（决策八十一——Host 按此实例消耗）
                    itemCardSource = _equipAimSource,
                    targetUnitId = equipTarget.unitId,
                };
                // 日志先于 SubmitAction（同饮用分支勘正——ExitAiming 同步清零）
                GICLog.Info($"[BattleHud] {_myPlayerId} 上交：装备 {(ItemName)_equipAimItem}" +
                            $"（耐久 {_equipAimDurability}）→ {equipTarget.unitId}");
                if (!SubmitDealtCardAction(equipAction, _playedHandCard)) return false;
                ExitAiming(); // 打出卡经 ExitAiming 统一飞回（装备段 ItemConsume 镜像扣数量+EquipItem 命令挂图标/刷角标）
                return true;
            }

            var snapshot = _session.Player.LiveUnitSnapshot;
            var sel = snapshot?.units.FirstOrDefault(u => u.unitId == _selectedUnitId);
            if (sel == null || _aimDef == null) return false;
            var point = _pendingAimCm ?? new Vector2Int(cell.CenterXCm, cell.CenterYCm);
            var data = GetSelectedSkillData(_aimDef);
            if (!_aimDef.IsMove)
            {
                UnitState target = null;
                if (data?.IsUnitTargeted() == true)
                {
                    target = snapshot.units.FirstOrDefault(u => u.unitId == _pendingTargetUnitId);
                    if (!IsSkillAimTarget(data, sel, target) || !target.position.Equals(cell))
                    {
                        ClearPendingAimCell();
                        return false;
                    }
                }
                return TrySubmitSkillAim(_aimDef, sel, cell, point, target?.unitId, useDrag: true);
            }

            if (!CanSubmitSelection(sel)) return false;
            var sim = _session.Sim;
            if (sim != null && (sim.IsCastLocked(sel.unitId) || !BattleSimState.CanAct(sim.GetUnit(sel.unitId)))) return false;
            int dx = cell.x - sel.position.x, dy = cell.y - sel.position.y;
            var aim = AimInputVector(AimOriginCm(sel), point, useDrag: false);
            var move = new ActionData
            {
                playerId = _myPlayerId, unitId = sel.unitId, actionType = ActionType.Move,
                targetCell = cell, direction = DeltaToDirection(dx, dy), moveMagnitude = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)),
                moveAtPoint = true, targetX = point.x, targetZ = point.y, aimX = aim.x, aimZ = aim.y,
            };
            SuspendMovement(releaseControl: true);
            if (!_session.SubmitAction(move)) return false;
            DeselectUnit();
            SetTip("Battle_TipSubmitted");
            return true;
        }

        /// <summary>待定瞄准统一提交出口（即放，决策九十五蓝图 §4.1）：拖拽松手/点击可选格两路共用——
        /// 提交成功由 SubmitAim 内 ExitAiming 收口。防线/资源拦截=false 保持瞄准态可再拖/再点
        ///（轻提示已由 NotifySelectionBlocked 先行）。无待定=无操作</summary>
        private bool TrySubmitPendingAim()
        {
            if (!_pendingAimCell.HasValue) return false;
            var snapshot = _session.Player.LiveUnitSnapshot;
            if (snapshot == null) return false;
            return SubmitAim(_pendingAimCell.Value);
        }

        private Vector2Int AimInputVector(Vector2Int origin, Vector2Int landing, bool useDrag)
            => useDrag && (_dragAimVecX != 0 || _dragAimVecZ != 0)
                ? new Vector2Int(_dragAimVecX, _dragAimVecZ)
                : SkillHitResolver.NormalizePerMille(landing.x - origin.x, landing.y - origin.y);

        /// <summary>操控防线判定单出口（点格/拖拽落格/提交三触点同判定同文案；
        /// 伙伴技能解锁——伙伴不拦截）：
        /// 返回 null=玩家可操作上交（己方魔神全键/己方伙伴全键/己方伙伴势力技能键=号令入口）；否则返回拦截
        /// toast 键——敌方（含队友）Battle_NotYourUnit / 眷属 Battle_MinorUnit（键均在 PopupText 表）</summary>
        private string GetSelectionBlockToastKey(UnitState sel)
        {
            if (sel.playerId != _myPlayerId) return "Battle_NotYourUnit";
            // 层级=快照 tier 优先（TierOverrideStars 覆盖同源——沙盒层级覆盖经此生效）；
            // 0=未填回落原星级换算
            var selTier = sel.tier != 0 ? (UnitTier)sel.tier
                : UnitTierHelper.FromStars(TryGetUnitData(sel.unitName)?.starLevel ?? 1);
            if (selTier == UnitTier.Familiar) return "Battle_MinorUnit";
            return null;
        }

        /// <summary>点格时提示行动归属。技能就绪条件由正式提交出口检查。</summary>
        private void NotifySelectionBlocked()
        {
            if (_deployAimUnit != 0) return;
            var snapshot = _session.Player.LiveUnitSnapshot;
            var sel = snapshot?.units.FirstOrDefault(u => u.unitId == _selectedUnitId);
            if (sel == null) return;
            var blockKey = GetSelectionBlockToastKey(sel);
            if (blockKey != null) ShowBattleToast(blockKey);
        }

        /// <summary>格差归一到十字方向（|dx|≥|dy| 取横轴，否则取纵轴；0,0 防御回 Right）</summary>
        private static Direction2D SnapToCardinal(int dx, int dy)
        {
            if (Mathf.Abs(dx) >= Mathf.Abs(dy))
                return dx >= 0 ? Direction2D.Right : Direction2D.Left;
            return dy >= 0 ? Direction2D.Up : Direction2D.Down;
        }

        private static Direction2D DeltaToDirection(int dx, int dy)
        {
            if (dx > 0 && dy == 0) return Direction2D.Right;
            if (dx < 0 && dy == 0) return Direction2D.Left;
            if (dx == 0 && dy > 0) return Direction2D.Up;
            if (dx == 0 && dy < 0) return Direction2D.Down;
            if (dx > 0 && dy > 0) return Direction2D.UpRight;
            if (dx < 0 && dy > 0) return Direction2D.UpLeft;
            if (dx > 0 && dy < 0) return Direction2D.DownRight;
            return Direction2D.DownLeft;
        }

        // ==================== 技能按钮（点击循环 + 拖动式瞄准） ====================

        /// <summary>主动技能点按自动施放，拖动手动瞄准；详情只由长按打开。移动点按保留选点。</summary>
        private void OnSkillButtonClicked(SkillButtonDef def)
        {
            if (def == null || CombatInputBlocked || _dragAiming || _keyboardSkillDef != null
                || (def.IsMove && _movePointer.PointerId.HasValue)) return;
            if ((BrowseUiOpen && !PopupOpen) || _deployAimUnit != 0 || _itemUseAimItem != 0 || _equipAimItem != 0) return;
            if (_state == HudState.Aiming) ExitAiming();
            if (_state != HudState.UnitSelected) return;
            if (def.IsMove) EnterAiming(def);
            else if (GetSelectedSkillData(def)?.skillType.IsActive() == true) TryQuickCastSkill(def);
            else ShowSkillPopup(def);
        }

        // ==================== 拖动式瞄准（B4，落地；王者荣耀式手势+待定制：docs/18 决策六两方式之拖动） ====================

        /// <summary>各自捕获一根手指：移动不占用技能会话，其他触点不能改向或放招。</summary>
        private void OnSkillButtonDragBegin(SkillButtonDef def, PointerEventData eventData)
        {
            if (def == null || eventData.button != PointerEventData.InputButton.Left) return;
            // 禁止 UGUI 在同一事件尾部补发 click，即使这根手指没有获得拖拽控制权。
            eventData.eligibleForClick = false;
            if (def.IsMove)
            {
                BeginMoveDrag(eventData);
                return;
            }
            if (CombatInputBlocked || _keyboardSkillDef != null || (BrowseUiOpen && !PopupOpen) || _deployAimUnit != 0) return;
            if (_dragAiming || _movePointer.Owns(eventData.pointerId) || CanvasRect == null) return;
            if (GetSelectedSkillData(def)?.skillType.IsActive() != true) return;
            if (_state == HudState.Aiming) ExitAiming();
            if (_state != HudState.UnitSelected || !_aimPointer.TryCapture(eventData.pointerId, _movePointer)) return;

            EnterAiming(def);
            ShowDragWheel(def, eventData.pressPosition);
            UpdateDragAimPreview(eventData.position);
        }

        private void OnSkillButtonDrag(SkillButtonDef def, PointerEventData eventData)
        {
            if (def.IsMove)
            {
                if (!_movePointer.Owns(eventData.pointerId)) return;
                UpdateMoveDrag(eventData.position);
                UpdateDirectMovement();
            }
            else if (_aimPointer.Owns(eventData.pointerId) && def == _aimDef)
            {
                UpdateDragAimPreview(eventData.position);
            }
        }

        /// <summary>左手松开只停移动；右手松开只确认当前技能。系统取消触摸不能施放。</summary>
        private void OnSkillButtonDragEnd(SkillButtonDef def, PointerEventData eventData)
        {
            if (def.IsMove)
            {
                if (!_movePointer.Owns(eventData.pointerId)) return;
                EndMoveDrag();
                UpdateDirectMovement();
                return;
            }
            if (!_aimPointer.Owns(eventData.pointerId) || def != _aimDef) return;
            if (CombatInputBlocked || BrowseUiOpen || PointerLost(eventData.pointerId)
                || ReleaseOverCancelButton(eventData.position))
            {
                ExitAiming();
                return;
            }
            UpdateDragAimPreview(eventData.position);
            if (!TrySubmitPendingAim()) ExitAiming();
        }

        /// <summary>从轮盘解析瞄准：直线取自由角，单位指向命中头像，自施放只检查盘心死区。</summary>
        private void UpdateDragAimPreview(Vector2 screen)
        {
            _aimPointerScreen = screen;
            _dragPreviewRevision = _session.Flow?.ConfirmedRevision ?? -1;
            _aimOverCancel = ReleaseOverCancelButton(screen);
            UpdateDragWheel(screen);
            var offset = _dragDiscLocal - _dragWheelCenterLocal;
            if (_aimOverCancel)
            {
                SetDragAvatarHover(-1);
                ClearPendingAimCell();
                _dragCompass?.SetAim(offset, false, false, true);
                return;
            }
            bool directionSkill = IsLineSkill(_aimDef);
            BattleCell? cell;
            UnitState targetUnit = null;
            if (!directionSkill && IsCurrentAimUnitTargeted())
            {
                // 指定单位型：头像阵列命中=唯一选择途径（「松手没在头像上=视为取消」
                // ——锥角锁定回落已按移除，头像盘=精确选择器非模糊吸附；盘外拖动金格即隐、松手取消）
                int hit = AvatarIndexAtScreenPos(screen);
                SetDragAvatarHover(hit);
                if (hit >= 0)
                {
                    targetUnit = _dragAvatarUnits[hit];
                    cell = targetUnit.position;
                }
                else
                {
                    cell = null;
                }
            }
            else
            {
                // 自施放（「对于凯亚爆发这样的无需任何瞄准，应当不管拖到矩形盘哪都算，
                // 除了中心那块（已经有）视为取消」）：盘心死区外任意位置=锁定自身格；死区内=null
                // （松手取消走既有链）。取代旧指向锥角锁定——单格候选+锥角语义对自施放别扭
                var selfCastData = _aimDef != null ? GetSelectedSkillData(_aimDef) : null;
                if (selfCastData != null && selfCastData.IsSelfCast())
                {
                    Vector2 d = _dragDiscLocal - _dragWheelCenterLocal;
                    // 自施放瞄准域恒=自身单格（ComputeAimCells 自施放分支），First() 确定性
                    cell = d.sqrMagnitude >= 拖动瞄准小圆盘半径 * 拖动瞄准小圆盘半径 && _aimCells.Count > 0
                        ? (BattleCell?)_aimCells.First()
                        : null;
                }
                else
                {
                    cell = directionSkill
                        ? ComputeDragAimCellFromWheel(_dragDiscLocal)
                        : FindNearestAimCellByWheelDirection(_dragDiscLocal); // 方向型走盘距解析（锥角=非方向非指向形态兜底）
                }
            }
            if (cell.HasValue) SetPendingAimCellWithTarget(cell.Value, targetUnit);
            else ClearPendingAimCell();
            // 同格异角仍要重采首段命中，但不必等待下一次棋格变化。
            if (IsFreeAngleAim()) UpdateAimPreviewFx();
            _dragCompass?.SetAim(offset, cell.HasValue, _aimHitUnitIds.Count > 0, false);
        }

        /// <summary>盘心到小盘的方向即施放角；盘距用于连续落点预览，拖回死区取消。</summary>
        private BattleCell? ComputeDragAimCellFromWheel(Vector2 discLocal)
        {
            _pendingAimCm = null;
            _dragAimVecX = _dragAimVecZ = 0;
            // 自由角（决策九十五，蓝图 §4.1「拖拽=王者荣耀：方向+距离→松手即放、超圆钳边、拖回取消」
            // ——取代旧十字轴量化）：盘心→小盘位移=瞄准真值——方向=位移归一（任意角）、
            // 距离=盘距比例×臂长（死区缘=最近、盘缘=臂满；比例钳 0..1=超圆钳边）
            Vector2 d = discLocal - _dragWheelCenterLocal;
            if (d.sqrMagnitude < 拖动瞄准小圆盘半径 * 拖动瞄准小圆盘半径) return null; // 盘心死区（拖回取消）
            var snapshot = _session.Player.LiveUnitSnapshot;
            var sel = snapshot?.units.FirstOrDefault(u => u.unitId == _selectedUnitId);
            if (sel == null) return null;

            // 方向=盘位移归一（自由角真值）；向量千分记录随会话（上交消费）
            var dir = d.normalized;
            _dragAimVecX = Mathf.RoundToInt(dir.x * 1000f);
            _dragAimVecZ = Mathf.RoundToInt(dir.y * 1000f);

            int rangeCm = _aimLinePreview?.RangeCm ?? EffectCompiler.DirectionRangeCmOf(GetSelectedSkillData(_aimDef)?.timeline);
            if (rangeCm <= 0) return null;

            // 距离=盘距比例×臂长；死区外即拖=最小距离兜底（防零距=原地无效）
            float dead = 拖动瞄准小圆盘半径;
            float span = Mathf.Max(1f, AimWheelTravelRadius - dead);
            float t = Mathf.Clamp01((d.magnitude - dead) / span);
            if (t <= 0f) t = Mathf.Min(0.08f, 1f);

            // 落点以当前确认拍的施法者位置为原点，静止的右手也能边走边瞄。
            var origin = AimOriginCm(sel);
            int xCm = Mathf.RoundToInt(origin.x + dir.x * (t * rangeCm));
            int zCm = Mathf.RoundToInt(origin.y + dir.y * (t * rangeCm));
            var cell = BattleCell.FromCm(xCm, zCm);
            _pendingAimCm = new Vector2Int(xCm, zCm);
            // 直线技能朝边界也能出手；判定轨道自己裁切，不因走到边缘吞掉合法方向输入。
            return AimMap.GetTerrainAtCm(xCm, zCm) != TileType.None
                ? cell : BattleCell.FromCm(origin.x, origin.y);
        }

        /// <summary>指向锥角锁定（兜底保留）：候选目标格的屏幕方向（相对**盘心**——与拖向同基准）与
        /// 「盘心→小盘」拖向夹角最小者锁定，夹角须≤「拖动瞄准指向锥角」（默认 60°）；
        /// 无匹配=无锁定（松手取消）。**自施放已改直锁**（「不管拖到矩形盘哪都算
        /// 除中心死区」——UpdateDragAimPreview 自施放分支不进此）；现役消费=非方向非指向形态兜底
        /// （Interact 类/未来瞄准形态），预留勿删</summary>
        private BattleCell? FindNearestAimCellByWheelDirection(Vector2 discLocal)
        {
            var canvasRt = CanvasRect;
            if (canvasRt == null || _camera == null) return null;
            Vector2 dir = discLocal - _dragWheelCenterLocal;
            if (dir.sqrMagnitude < 拖动瞄准小圆盘半径 * 拖动瞄准小圆盘半径) return null; // 盘心死区（同方向型）
            dir.Normalize();

            float minCos = Mathf.Cos(拖动瞄准指向锥角 * Mathf.Deg2Rad);
            BattleCell? best = null;
            float bestCos = minCos;
            foreach (var c in _aimCells)
            {
                if (!_camera.TryProjectToScreen(_board.CellToWorld(c), out var screen)) continue;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, screen, null, out var candLocal))
                    continue;
                Vector2 candDir = candLocal - _dragWheelCenterLocal;
                float candLen = candDir.magnitude;
                if (candLen < 1f) continue;
                float cos = Vector2.Dot(dir, candDir / candLen);
                if (cos > bestCos) { bestCos = cos; best = c; }
            }
            return best;
        }

        /// <summary>松手是否落在取消钮上（报障：原「技能盘任一键矩形」取消区——
        /// 键槽 220×220 矩形（半宽 110）几何上盖住「第 1 格」整条盘距带（1 格带 0~102px），右侧键簇
        /// （skill↔burst 仅隔 39.6px）连 2 格带也被盖，短拖松手必判「拖回键区」空放。「拖回取消」
        /// 语义收窄为：键心死区（小圆盘半径内=解析返回 null 走 !pending 取消）+ 取消钮。
        /// 批7 复审改名 ReleaseOverDiscOrCancel→ReleaseOverCancelButton（名实对齐——盘不参与判定）</summary>
        private bool ReleaseOverCancelButton(Vector2 screenPos)
        {
            return _cancelButton != null
                && RectTransformUtility.RectangleContainsScreenPoint(_cancelButton, screenPos, null);
        }

        // ==================== 拖动瞄准圆盘（王者荣耀式大圆盘+小圆盘） ====================

        private float AimWheelTravelRadius => Mathf.Max(0f, 拖动瞄准大盘半边 - 拖动瞄准小圆盘半径);

        /// <summary>真圆轮盘在屏内就近对齐技能键，方向拖动以按下点为输入原点。</summary>
        private void ShowDragWheel(SkillButtonDef def, Vector2 pointerScreen)
        {
            EnsureDragWheel();
            if (_dragWheelRoot == null) return;
            _dragWheelCenterLocal = Vector2.zero;
            if (def?.rect != null)
            {
                def.rect.GetWorldCorners(_handCornersBuffer);
                var centerWorld = (_handCornersBuffer[0] + _handCornersBuffer[2]) * 0.5f;
                var keyCenter = (Vector2)CanvasRect.InverseTransformPoint(centerWorld);
                var rect = CanvasRect.rect;
                float fit = 拖动瞄准大盘半边 + 拖动瞄准圆盘屏幕边距;
                float loX = rect.xMin + fit, hiX = rect.xMax - fit;
                float loY = rect.yMin + fit, hiY = rect.yMax - fit;
                // 画布过小（fit 装不下）时回退画布中心，勿让 Clamp 反转
                _dragWheelCenterLocal = new Vector2(
                    hiX > loX ? Mathf.Clamp(keyCenter.x, loX, hiX) : (rect.xMin + rect.xMax) * 0.5f,
                    hiY > loY ? Mathf.Clamp(keyCenter.y, loY, hiY) : (rect.yMin + rect.yMax) * 0.5f);
                MoveDragButtonToWheelCenter(def); // 技能键临时挪到盘心作摇杆底座
            }
            _dragDiscLocal = _dragWheelCenterLocal;
            var face = _dragCompass.rectTransform;
            face.sizeDelta = Vector2.one * (2f * 拖动瞄准大盘半边);
            face.anchoredPosition = _dragWheelCenterLocal;
            _dragCompass.SetStyle(AimStyle, _aimTint, 拖动瞄准小圆盘半径, IsCurrentAimUnitTargeted());
            _dragCompass.SetAim(Vector2.zero, false, false, false);
            _dragWheelRoot.SetActive(true);
            BuildDragAvatarGrid(def);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(CanvasRect, pointerScreen, null, out _dragPressLocal);
        }

        /// <summary>被拖技能键临时挪到大盘中心（「临时把技能按钮移动到新出现的大圆盘
        /// 中间位置」）：盘心先按键心算好并夹进画布（ShowDragWheel 主体），再把键控件中心对齐盘心——
        /// 键与盘同心=王者式摇杆底座（环绕光束挂键上随动、小盘贴指针绕键转）。只写控件 anchoredPosition
        /// （父级=布局槽，位移经坐标系两跳换算，槽缩放无关）；还原守卫=HideDragWheel 单点收口</summary>
        private void MoveDragButtonToWheelCenter(SkillButtonDef def)
        {
            RestoreDragMovedButton(); // 幂等：上一会话残位先还原（正常路径已随 HideDragWheel 还原）
            if (def?.rect == null) return;
            var canvasRt = CanvasRect;
            if (canvasRt == null) return;
            def.rect.GetWorldCorners(_handCornersBuffer);
            var centerWorld = (_handCornersBuffer[0] + _handCornersBuffer[2]) * 0.5f;
            var targetWorld = canvasRt.TransformPoint((Vector3)_dragWheelCenterLocal);
            var deltaLocal = def.rect.parent.InverseTransformVector(targetWorld - centerWorld);
            _dragMovedRect = def.rect;
            _dragMovedOriginalPos = def.rect.anchoredPosition;
            def.rect.anchoredPosition = _dragMovedOriginalPos + (Vector2)deltaLocal;
        }

        /// <summary>还原临时挪位的技能键（幂等；盘隐藏随会话收口同点调用）</summary>
        private void RestoreDragMovedButton()
        {
            if (_dragMovedRect == null) return;
            _dragMovedRect.anchoredPosition = _dragMovedOriginalPos;
            _dragMovedRect = null;
        }

        /// <summary>小圆盘随拖向移动，沿圆形边界径向夹取。</summary>
        private void UpdateDragWheel(Vector2 pointerScreen)
        {
            var canvasRt = CanvasRect;
            if (_dragWheelRoot == null || !_dragWheelRoot.activeSelf || canvasRt == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, pointerScreen, null, out var local))
                return;

            // 径向夹取保留任意拖向，横拖和斜拖的最大距离一致。
            Vector2 d = local - (IsCurrentAimUnitTargeted() ? _dragWheelCenterLocal : _dragPressLocal);
            _dragDiscLocal = _dragWheelCenterLocal + Vector2.ClampMagnitude(d, AimWheelTravelRadius);
        }

        /// <summary>圆盘隐藏（松手/会话收口；幂等）——临时挪到盘心的技能键随盘一并还原回槽；
        /// 头像阵列随盘销</summary>
        private void HideDragWheel()
        {
            if (_dragWheelRoot != null) _dragWheelRoot.SetActive(false);
            _aimOverCancel = false;
            ClearDragAvatarGrid();
            RestoreDragMovedButton();
        }

        // ==================== 拖动瞄准头像阵列盘（「拖动瞄准矩形盘里出现可选角色的头像，
        // 从左往右从上往下每行每列 4 个；超 16 缩头像变 5×5 以此类推；头像上松手=指定该角色」） ====================
        // 头像牌=复用 QueueSlot.prefab（Plate/AvatarMask/Avatar/Ring 结构，raycastTarget 全关——
        // 命中测试走手动 rect 包含：拖拽中指针被 UGUI 拖拽捕获，不派发 hover 事件）。描环=归属玩家色
        // （BattlePlayerColors 同执行预览口径）；尸体候选（复苏目标）头像灰染。候选=CollectAimTargets 全域。

        /// <summary>构建头像阵列（ShowDragWheel 时调；指定单位型才建，幂等先清）：
        /// cols=4 起、cols*cols&lt;候选数递增（4×4=16 → 5×5=25 以此类推），rows=ceil(count/cols)
        /// 居中排布；头像尺寸=min(横/纵 pitch)×0.86 随 cols 收缩（「缩小每个头像以容纳」）</summary>
        private void BuildDragAvatarGrid(SkillButtonDef def)
        {
            ClearDragAvatarGrid();
            if (_dragWheelRoot == null || def == null) return;
            var skillData = GetSelectedSkillData(def);
            if (skillData == null || !skillData.IsUnitTargeted()) return; // 移动/直线/自施放/部署无头像盘
            var snapshot = _session.Player.LiveUnitSnapshot;
            if (snapshot == null) return;
            var candidates = new List<UnitState>();
            CollectAimTargets(snapshot, null, candidates); // ShowDragWheel 恒在 EnterAiming(def) 之后调（_aimDef==def）
            int count = candidates.Count;
            if (count == 0) return;

            if (_avatarTilePrefab == null)
                _avatarTilePrefab = Resources.Load<GameObject>("Prefabs/Battle/QueueSlot");
            if (_avatarTilePrefab == null)
            {
                GICLog.Warn("[BattleHud] QueueSlot.prefab 未找到（Resources/Prefabs/Battle/QueueSlot）——拖动瞄准头像盘不显示");
                return;
            }

            _dragAvatarGrid = new GameObject("DragAimAvatars", typeof(RectTransform));
            var gridRt = (RectTransform)_dragAvatarGrid.transform;
            gridRt.SetParent(_dragWheelRoot.transform, false);
            gridRt.SetAsLastSibling(); // 指向型用头像反馈替代刻度盘上的小盘。

            int cols = 4;
            while (cols * cols < count) cols++; // 4×4=16 容纳不下 → 5×5（以此类推）
            int rows = Mathf.CeilToInt(count / (float)cols);
            float span = Mathf.Max(1f, Mathf.Sqrt(2f) * (拖动瞄准大盘半边 - 拖动瞄准头像盘边距));
            float pitchX = span / cols;
            float pitchY = span / Mathf.Max(1, rows);
            const float tileNative = 64f; // QueueSlot 原生 64×64——缩放走 localScale（描环/圆角同比）
            float size = Mathf.Min(pitchX, pitchY) * 0.86f;
            _dragAvatarBaseScale = size / tileNative;

            for (int i = 0; i < count; i++)
            {
                var u = candidates[i];
                int col = i % cols, row = i / cols;
                var tile = Instantiate(_avatarTilePrefab, gridRt, false);
                tile.name = $"Aim_{u.unitId}";
                var rt = (RectTransform)tile.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = _dragWheelCenterLocal + new Vector2(
                    (col - (cols - 1) * 0.5f) * pitchX,
                    -(row - (rows - 1) * 0.5f) * pitchY); // 从左往右、从上往下（画布 y 向上 → 行号取负）
                rt.localScale = Vector3.one * _dragAvatarBaseScale;

                var avatar = rt.Find("AvatarMask/Avatar")?.GetComponent<UnityEngine.UI.Image>();
                var ring = rt.Find("Ring")?.GetComponent<UnityEngine.UI.Image>();
                var data = TryGetUnitData(u.unitName);
                if (avatar != null)
                {
                    MissingImageGuard.Assign(avatar, data != null ? data.avatar : null); // 头像缺失兜底（全位点接入）
                    avatar.color = u.isCorpse != 0 ? Palette.立牌尸体灰 : Color.white; // 尸体候选（复苏）灰染
                }
                if (ring != null) // 描环=归属玩家色（执行预览同款：直观看出这个单位是谁的）
                {
                    var pc = BattlePlayerColors.Resolve(_session, _myPlayerId, u.playerId);
                    ring.color = new Color(pc.r, pc.g, pc.b, 0.8f);
                }
                _dragAvatarRects.Add(rt);
                _dragAvatarUnits.Add(u);
            }
        }

        /// <summary>头像阵列销毁（HideDragWheel 单点收口；幂等）</summary>
        private void ClearDragAvatarGrid()
        {
            if (_dragAvatarGrid != null) Destroy(_dragAvatarGrid);
            _dragAvatarGrid = null;
            _dragAvatarRects.Clear();
            _dragAvatarUnits.Clear();
            _dragAvatarHover = -1;
        }

        /// <summary>拖拽中头像命中（手动 rect 包含——指针被拖拽捕获无 UGUI hover 事件；Overlay 画布 camera=null）</summary>
        private int AvatarIndexAtScreenPos(Vector2 screenPos)
        {
            for (int i = 0; i < _dragAvatarRects.Count; i++)
            {
                var rt = _dragAvatarRects[i];
                if (rt == null) continue;
                if (RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos, null)) return i;
            }
            return -1;
        }

        /// <summary>悬停头像放大反馈（金格高亮+目标描边之外的轻量确认；切悬停复位旧格）</summary>
        private void SetDragAvatarHover(int index)
        {
            if (_dragAvatarHover == index) return;
            if (_dragAvatarHover >= 0 && _dragAvatarHover < _dragAvatarRects.Count
                && _dragAvatarRects[_dragAvatarHover] != null)
                _dragAvatarRects[_dragAvatarHover].localScale = Vector3.one * _dragAvatarBaseScale;
            _dragAvatarHover = index;
            if (index >= 0 && index < _dragAvatarRects.Count && _dragAvatarRects[index] != null)
                _dragAvatarRects[index].localScale = Vector3.one * (_dragAvatarBaseScale * 拖动瞄准头像悬停放大);
        }

        /// <summary>技能罗盘懒建；左手移动仍使用原有摇杆 prefab。</summary>
        private void EnsureDragWheel()
        {
            if (_dragWheelRoot != null || CanvasRect == null) return;
            _dragWheelRoot = new GameObject("SkillAimCompass", typeof(RectTransform));
            _dragWheelRoot.SetActive(false);
            var root = (RectTransform)_dragWheelRoot.transform;
            root.SetParent(CanvasRect, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.sizeDelta = root.anchoredPosition = Vector2.zero;

            var face = new GameObject("CompassFace", typeof(RectTransform), typeof(AimCompassGraphic));
            _dragCompass = face.GetComponent<AimCompassGraphic>();
            _dragCompass.rectTransform.SetParent(root, false);
            _dragCompass.rectTransform.anchorMin = _dragCompass.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _dragCompass.raycastTarget = false;
        }

        /// <summary>prefab 盘件绑定（节点/中心锚/sprite=prefab 契约；尺寸=半径×2 与色运行时绑定——
        /// 序列化字段与 Palette 活色单源）</summary>
        private static RectTransform BindWheelDisc(RectTransform root, string name, float radius, Color color)
        {
            var rt = root.Find(name) as RectTransform;
            if (rt == null) return null;
            rt.sizeDelta = new Vector2(radius * 2f, radius * 2f);
            var img = rt.GetComponent<Graphic>();
            if (img != null) img.color = color;
            return rt;
        }

        /// <summary>开详情面板（详情模式，点击循环二击）：InitWithData 先行（RefreshLayout
        /// 后面板尺寸=内容终态）→ 自适应摆到技能键旁 → OpenPanel 滑入（滑入目标已随摆位重定）</summary>
        private void ShowSkillPopup(SkillButtonDef def)
        {
            if (_skillDetailView == null) return;

            // 走现有技能详情体系：UnitData.skills 的 SkillData → SkillDetailView（图标/类型/名称/描述/参数全本地化）
            var skillData = GetSelectedSkillData(def);
            var unitData = GetSelectedUnitData();
            var state = VisibleSelectedState(_session?.Player?.LiveUnitSnapshot);
            if (skillData == null || unitData == null || state == null) return;

            _skillDetailView.ShowDetails(skillData, unitData, null, () => PositionSkillPopupBesideButton(def),
                battleState: state);
        }

        private UnitState VisibleSelectedState(BattleSnapshot snapshot)
        {
            if (string.IsNullOrEmpty(_selectedUnitId) || snapshot?.units == null) return null;
            foreach (var unit in snapshot.units)
                if (unit?.unitId == _selectedUnitId) return FogVisible(unit) ? unit : null;
            return null;
        }

        /// <summary>详情面板自适应摆位（技能键入口——键矩形版核心 PositionSkillPopupBesideKey 共用，
        /// 被动图标详情同链）</summary>
        private void PositionSkillPopupBesideButton(SkillButtonDef def)
        {
            if (def == null || def.rect == null) return;
            PositionSkillPopupBesideKey(def.rect);
        }

        /// <summary>详情面板自适应摆位核心（「弹出的详情面板应当出现在该技能的旁边——
        /// 不得遮挡该技能按钮、不得超出屏幕、需要灵活的自适应位置」；抽出键矩形版：
        /// 主动技能键/被动图标两入口共用）：候选=键四侧（上下左右按键位定偏好序：键在下半=上侧优先、
        /// 在右半=左侧优先）×三种横轴对齐（键心/键近缘/键远缘），逐候选夹进画布 → 源键交叠=硬否决
        /// （键必须保持可点——点击循环依赖它）、其余可见件（技能键/被动图标/取消/完成选择）计软交叠；
        /// 取零交叠的偏好序最早候选，全候选取软交叠最少者，再无则键位夹画布兜底。落位=面板中心位移
        /// （对锚点体系无关，RepositionPanel 同步滑入目标，RelatedPanel 为面板子件随动无需另摆）</summary>
        private void PositionSkillPopupBesideKey(RectTransform keyRect)
        {
            var canvasRt = CanvasRect;
            var panelRect = _skillDetailView != null && _skillDetailView.skillDetailPanel != null
                ? _skillDetailView.skillDetailPanel.GetComponent<RectTransform>()
                : null;
            if (canvasRt == null || panelRect == null || keyRect == null) return;
            if (!RectToCanvasAabb(keyRect, out var keyMin, out var keyMax)) return;
            if (!RectToCanvasAabb(panelRect, out var panelMin, out var panelMax)) return;

            var rect = canvasRt.rect;
            Vector2 keyCenter = (keyMin + keyMax) * 0.5f;
            Vector2 half = (panelMax - panelMin) * 0.5f;
            Vector2 panelCenter = (panelMin + panelMax) * 0.5f;

            // 软避让件：其余可见技能键+被动图标+取消钮+完成选择（能躲则躲，躲不开允许盖；源键=硬避让）
            var softRects = new List<(Vector2 min, Vector2 max)>();
            foreach (var b in _skillButtons)
            {
                if (b.rect == keyRect || b.rect == null || !b.rect.gameObject.activeInHierarchy) continue;
                if (RectToCanvasAabb(b.rect, out var bMin, out var bMax)) softRects.Add((bMin, bMax));
            }
            foreach (var p in _passiveIcons)
            {
                if (p.rt == keyRect || p.rt == null || !p.rt.gameObject.activeInHierarchy) continue;
                if (RectToCanvasAabb(p.rt, out var pMin, out var pMax)) softRects.Add((pMin, pMax));
            }
            if (_cancelButton != null && _cancelButton.gameObject.activeInHierarchy
                && RectToCanvasAabb(_cancelButton, out var cMin, out var cMax))
                softRects.Add((cMin, cMax));
            if (_confirmButton != null && _confirmButton.gameObject.activeInHierarchy
                && RectToCanvasAabb((RectTransform)_confirmButton.transform, out var fMin, out var fMax))
                softRects.Add((fMin, fMax));

            bool upFirst = keyCenter.y < rect.center.y;
            bool leftFirst = keyCenter.x >= rect.center.x;
            var sides = new[]
            {
                upFirst ? Vector2.up : Vector2.down,
                leftFirst ? Vector2.left : Vector2.right,
                leftFirst ? Vector2.right : Vector2.left,
                upFirst ? Vector2.down : Vector2.up,
            };

            Vector2? chosen = null;      // 零交叠候选（偏好序最早）
            Vector2? softChoice = null;  // 源键安全但盖了软件的候选（软交叠最少）
            int softBest = int.MaxValue;
            foreach (var side in sides)
            {
                bool vertical = side.y != 0f;
                for (int align = 0; align < 3 && chosen == null; align++)
                {
                    // 侧向：近缘+间距+面板半尺寸；横轴：键心/键近缘/键远缘三对齐
                    Vector2 center = keyCenter;
                    if (vertical)
                    {
                        center.y = side.y > 0f ? keyMax.y + 详情面板与按钮间距 + half.y
                                                : keyMin.y - 详情面板与按钮间距 - half.y;
                        center.x = align == 0 ? keyCenter.x
                                 : align == 1 ? keyMin.x + half.x
                                 : keyMax.x - half.x;
                    }
                    else
                    {
                        center.x = side.x > 0f ? keyMax.x + 详情面板与按钮间距 + half.x
                                               : keyMin.x - 详情面板与按钮间距 - half.x;
                        center.y = align == 0 ? keyCenter.y
                                 : align == 1 ? keyMin.y + half.y
                                 : keyMax.y - half.y;
                    }
                    center = ClampPanelCenter(center, half, rect);

                    if (OverlapsRect(center, half, keyMin, keyMax)) continue; // 硬：不遮挡该技能按钮
                    int softCount = 0;
                    foreach (var s in softRects)
                        if (OverlapsRect(center, half, s.min, s.max)) softCount++;
                    if (softCount == 0) { chosen = center; break; }
                    if (softCount < softBest) { softBest = softCount; softChoice = center; }
                }
                if (chosen != null) break;
            }

            var target = chosen ?? softChoice ?? ClampPanelCenter(keyCenter, half, rect); // 兜底=键位夹画布

            // 中心位移 → anchoredPosition 位移（TransformVector 两跳换父级坐标系，锚点/缩放无关）
            var worldDelta = canvasRt.TransformVector((Vector3)(target - panelCenter));
            var parentDelta = (Vector2)panelRect.parent.InverseTransformVector(worldDelta);
            _skillDetailView.RepositionPanel(panelRect.anchoredPosition + parentDelta);
        }

        /// <summary>关联面板摆位（关联面板半遮主面板修复——SkillDetailView.onRelatedPanelOpening
        /// 宿主回调，link 命中即将滑入时调）：候选=技能面板左侧（同高轴对齐、留按钮间距）；左侧出画布→
        /// 右侧；画布两侧都放不下→夹画布兜底（窄屏允许与面板交叠但保完整可见）。烘焙位（-55 偏移）仅
        /// 兜底，战斗内每次开关联面板都按当前面板实际位重摆——面板本身是自适应摆键旁的，关联面板必须
        /// 跟着面板走。中心位移换算与 PositionSkillPopupBesideKey 收尾同法（父子级两跳 TransformVector）</summary>
        private void PositionRelatedPanelBesideSkillPanel()
        {
            if (_skillDetailView == null) return;
            var canvasRt = CanvasRect;
            var panelRect = _skillDetailView.skillDetailPanel != null
                ? _skillDetailView.skillDetailPanel.GetComponent<RectTransform>() : null;
            var relatedRect = _skillDetailView.relatedPanel != null
                ? _skillDetailView.relatedPanel.GetComponent<RectTransform>() : null;
            if (canvasRt == null || panelRect == null || relatedRect == null) return;
            if (!RectToCanvasAabb(panelRect, out var pMin, out var pMax)) return;
            if (!RectToCanvasAabb(relatedRect, out var rMin, out var rMax)) return;

            var rect = canvasRt.rect;
            Vector2 rHalf = (rMax - rMin) * 0.5f;
            Vector2 rCenter = (rMin + rMax) * 0.5f;
            Vector2 pCenter = (pMin + pMax) * 0.5f;

            // 左侧候选：右缘贴面板左缘-间距；左缘出画布边距 → 换右侧；再夹画布（两侧都窄=允许交叠保可见）
            Vector2 target = new Vector2(pMin.x - 详情面板与按钮间距 - rHalf.x, pCenter.y);
            if (target.x - rHalf.x < rect.xMin + 详情面板屏幕边距)
                target = new Vector2(pMax.x + 详情面板与按钮间距 + rHalf.x, pCenter.y);
            target = ClampPanelCenter(target, rHalf, rect);

            var worldDelta = canvasRt.TransformVector((Vector3)(target - rCenter));
            var parentDelta = (Vector2)relatedRect.parent.InverseTransformVector(worldDelta);
            _skillDetailView.RepositionRelatedPanel(relatedRect.anchoredPosition + parentDelta);
        }

        /// <summary>面板中心夹进画布（留屏幕边距；画布装不下整面板的轴回退画布中心）</summary>
        private Vector2 ClampPanelCenter(Vector2 center, Vector2 half, Rect canvas)
        {
            float loX = canvas.xMin + 详情面板屏幕边距 + half.x, hiX = canvas.xMax - 详情面板屏幕边距 - half.x;
            float loY = canvas.yMin + 详情面板屏幕边距 + half.y, hiY = canvas.yMax - 详情面板屏幕边距 - half.y;
            return new Vector2(
                hiX > loX ? Mathf.Clamp(center.x, loX, hiX) : canvas.center.x,
                hiY > loY ? Mathf.Clamp(center.y, loY, hiY) : canvas.center.y);
        }

        private static bool OverlapsRect(Vector2 center, Vector2 half, Vector2 min, Vector2 max)
        {
            return center.x + half.x > min.x && center.x - half.x < max.x
                && center.y + half.y > min.y && center.y - half.y < max.y;
        }

        /// <summary>rt 当前世界矩形 → 画布局部 AABB（Overlay 画布世界坐标=屏幕像素、局部原点=画布中心
        /// ——与拖动圆盘同一坐标系；角序 [0]=左下 [2]=右上，UI 无旋转恒成立）</summary>
        private bool RectToCanvasAabb(RectTransform rt, out Vector2 min, out Vector2 max)
        {
            min = max = Vector2.zero;
            var canvasRt = CanvasRect;
            if (rt == null || canvasRt == null) return false;
            rt.GetWorldCorners(_handCornersBuffer);
            min = (Vector2)canvasRt.InverseTransformPoint(_handCornersBuffer[0]);
            max = (Vector2)canvasRt.InverseTransformPoint(_handCornersBuffer[2]);
            return true;
        }

        private void ClosePopup()
        {
            if (_skillDetailView == null) return;
            _skillDetailView.ClosePanel();
            // 收口复位停泊位：非摆位开面板（卡详情点技能图标）下次仍落确定性停泊位；
            // 技能键/被动盘路径开面板前必显式重摆，复位对其零影响（面板收态不可见，写位无副作用）
            _skillDetailView.RepositionPanel(_skillPopupDockedPos);
        }

        /// <summary>技能详情面板打开回调（onPanelOpened 订阅，Build 分件接线）：卡牌详情内点
        /// 技能图标开的详情面板须抬到卡详情之上——BattleCardDetail 为运行时实例挂画布最顶、
        /// 烘焙的 BattleSkillDetail 默认 sibling 在其下，不抬升面板会被卡详情盖住半边
        /// （「应当和背包里一样可以点击」）；技能键/被动盘路径卡详情必已收，
        /// 抬升为无害空操作</summary>
        private void OnSkillPopupOpened()
        {
            if (!HandCardDetailOpen) return;
            if (_skillDetailView != null && _skillDetailView.skillDetailPanel != null)
                _skillDetailView.skillDetailPanel.transform.SetAsLastSibling();
        }

        private void OnCancelButtonClicked()
        {
            if (_layoutEditing) return;
            CancelBufferedSkill();
            ExitAiming();
        }

        /// <summary>0 命确认后进入选点；升命确认后直接提交。</summary>
        private void OnConfirmButtonClicked()
        {
            if (!CanConfirmConstellation || CombatInputBlocked) return;
            if (_constellationSelection.Level == 0) FinishStartingConstellationSelection();
            else SubmitPlayedUpgrade();
        }

        // ==================== 可选格高亮 + 选中标记（世界层） ====================

        private void ShowAimHighlights()
        {
            ClearHighlights(endSession: false);
            var skill = GetSelectedSkillData(_aimDef);
            PrepareAimPresentation(skill);

            if (IsFreeAngleAim())
            {
                if (!_aimDef.IsMove && skill != null)
                    _aimLinePreview = new SkillAimPreview<string>(skill, _session.Sim?.TickSkillHitsEnabled ?? true);
                return;
            }

            if (_highlightRoot == null) return;
            foreach (var cell in _aimCells)
            {
                // 分色：推荐/不推荐（推荐集差集；色值=BattlePalette 两字段）
                var material = _aimRecommendedCells.Contains(cell)
                    ? GetAimRecommendedMaterial()
                    : GetAimNotRecommendedMaterial();
                var quad = BattleViewFactory.CreateQuad(_highlightRoot,
                    $"AimHighlight_{cell.x}_{cell.y}", material);
                quad.transform.position = new Vector3(
                    _board.CellToWorld(cell).x,
                    _board.GetDecalHeight(cell, 0.03f), // 水格含波峰带防高亮被波峰盖过（docs/14 §89 第四轮）
                    _board.CellToWorld(cell).z);
                quad.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                quad.transform.localScale = new Vector3(0.92f, 0.92f, 1f);
                // 瞄准层显式化（四轮：层号入 BattleMetrics 单源，消费方勿写字面量）
                quad.GetComponent<MeshRenderer>().sortingOrder = BattleMetrics.AimOverlaySortingOrder;
                _highlightQuads.Add(quad);
                _aimQuadByCell[cell] = quad.GetComponent<MeshRenderer>(); // 待定金格材质换装索引
            }
        }

        /// <summary>从自施放技能引用的 Buff 与命座快照读提示半径（厘米）。</summary>
        private int SelfCastAuraRadiusOf(SkillConfig.SkillData skillData, UnitState sel)
        {
            if (skillData == null || !skillData.HasEffects || sel == null) return 0;
            var unitData = TryGetUnitData(sel.unitName);
            foreach (var eff in skillData.effects)
            {
                if (eff?.trigger != SkillEffectTrigger.OnCast || eff.kind != SkillEffectKind.ApplyBuff
                    || eff.targetFilter != SkillEffectTargetFilter.Caster) continue;
                var cfg = eff.buffAsset != null ? eff.buffAsset : BuffConfig.OfType(eff.buffType);
                if (cfg == null || cfg.AuraRadius <= 0) continue;
                return ConstellationRules.AuraRadius(unitData, sel.constellation, sel.constellationChoices, cfg);
            }
            return 0;
        }

        // ==================== 自由角瞄准坐标和命中预览 ====================

        /// <summary>方向型/移动瞄准会话是否走自由角指示器（IsLineSkill=战技/爆发非指向非自施放；
        /// 移动=不限距走点）——点击式与拖拽式共用；单位指向/自施放/部署/物品/装备维持逐格贴片域</summary>
        private bool IsFreeAngleAim()
            => _aimDef != null && (_aimDef.IsMove || IsLineSkill(_aimDef));

        /// <summary>cm 连续位置→世界坐标（与 BattleBoard.CellToWorld 同基准：BattleCell.zero 格心
        /// 为原点——-C 指示器/相机跟随的连续落点消费）</summary>
        private Vector3 CmToWorld(int xCm, int zCm)
        {
            var o = _board.CellToWorld(BattleCell.zero);
            float s = 1f / CellMetrics.CellSizeCm;
            return new Vector3(o.x + (xCm - BattleCell.zero.CenterXCm) * s, 0f,
                o.z + (zCm - BattleCell.zero.CenterYCm) * s);
        }

        /// <summary>世界坐标→cm 连续位置（TryPickBoardCm 消费——CellToWorld 逆运算）</summary>
        private Vector2Int WorldToCm(Vector3 world)
        {
            var o = _board.CellToWorld(BattleCell.zero);
            float s = CellMetrics.CellSizeCm;
            return new Vector2Int(Mathf.RoundToInt((world.x - o.x) * s + BattleCell.zero.CenterXCm),
                Mathf.RoundToInt((world.z - o.z) * s + BattleCell.zero.CenterYCm));
        }

        /// <summary>部署与自由瞄准共用的连续厘米落点。</summary>
        private bool TryPickBoardCm(Vector2 screenPos, out Vector2Int cm, out bool inBounds)
        {
            cm = default;
            inBounds = false;
            if (!TryProjectOntoBoard(screenPos, out var world)) return false;
            cm = WorldToCm(world);
            inBounds = AimMap.GetTerrainAtCm(cm.x, cm.y) != TileType.None;
            return true;
        }

        private bool TryProjectOntoBoard(Vector2 screenPos, out Vector3 world)
        {
            if (_board.UsesPaintedSurface && _camera.TryGetScreenRay(screenPos, out var ray)
                && _board.TryPickPaintedTerrain(ray, out world)) return true;
            // 保留场外落点用于钳边，以及旧地块在水面上的视差修正。
            if (!_camera.TryGetPlanePoint(screenPos, _board.TileTopHeight, out world)) return false;
            if (_board.UsesPaintedSurface) return true;
            var cm = WorldToCm(world);
            var surface = _board.GetSurfaceHeightAtCm(cm.x, cm.y);
            if (surface < _board.TileTopHeight && _camera.TryGetPlanePoint(screenPos, surface, out var refined))
            {
                var point = WorldToCm(refined);
                if (_board.GetSurfaceHeightAtCm(point.x, point.y) == surface) world = refined;
            }
            return true;
        }

        /// <summary>自由角落点钳边（蓝图 §4.1「射程外钳到圆边」）：技能=以施法者连续位置为圆心、
        /// 射程为半径的圆钳；移动/无射程=不限距直通。落点含格可走性由调用方判（Host 权威兜底）</summary>
        private Vector2Int ClampAimLanding(Vector2Int cm)
        {
            int rangeCm = _aimLinePreview?.RangeCm ?? 0;
            if (rangeCm <= 0) return cm; // 移动/无射程=不限距
            var snapshot = _session?.Player?.LiveUnitSnapshot;
            var sel = snapshot != null ? snapshot.units.FirstOrDefault(u => u.unitId == _selectedUnitId) : null;
            if (sel == null) return cm;
            var origin = AimOriginCm(sel);
            int dx = cm.x - origin.x, dz = cm.y - origin.y;
            float distSq = (float)dx * dx + (float)dz * dz;
            float rangeSq = (float)rangeCm * rangeCm;
            if (distSq <= rangeSq) return cm;
            float t = rangeCm / Mathf.Sqrt(distSq);
            return new Vector2Int(Mathf.RoundToInt(origin.x + dx * t), Mathf.RoundToInt(origin.y + dz * t));
        }

        /// <summary>活动落点 cm（拖拽=待定落点；点击式=悬停落点〔钳边后〕优先、无悬停回落待定）</summary>
        private Vector2Int? ActiveLandingCm()
        {
            if (!IsFreeAngleAim()) return null;
            if (_dragAiming) return _pendingAimCm;
            return _hoverAimCm ?? _pendingAimCm;
        }

        private Vector2Int AimOriginCm(UnitState caster)
        {
            // 本人瞄准用本端已结算位置，不用可能落后一秒的快照；查看他人仍走快照/迷雾口径。
            var sim = _session?.Sim;
            if (caster.playerId == _myPlayerId && sim != null)
            {
                var live = sim.GetUnit(caster.unitId);
                if (live != null) return sim.GetPosCm(live);
            }
            return new Vector2Int(caster.PosXCm(), caster.PosZCm());
        }

        /// <summary>使用现有瞄准输入刷新预计命中；世界绘制在 LateUpdate 统一读取结果。</summary>
        private void UpdateAimPreviewFx()
        {
            if (_session == null || _aimLinePreview == null) return;
            _lineAimRevision = _session.Flow?.ConfirmedRevision ?? -1;
            UpdateAimHitPreview();
        }

        /// <summary>预计命中竖线材质（按单位归属 playerId 缓存——同玩家多单位共享一实例；
        /// OnDestroy 释放）</summary>
        private Material GetAimHitLineMaterial(string playerId)
        {
            if (!_aimHitLineMats.TryGetValue(playerId, out var m) || m == null)
            {
                var color = BattlePlayerColors.Resolve(_session, _myPlayerId, playerId); // 与描边同源归属玩家色
                color.a = 1f;
                m = BattleViewFactory.CreateTransparentUnlitMaterial(color);
                m.mainTexture = BattleViewFactory.AimMarkerTexture;
                _aimHitLineMats[playerId] = m;
            }
            return m;
        }

        /// <summary>重建预计命中竖线（每命中单位一条，集合变化时调）。**三轮「光柱
        /// 应当和立牌面平行，而不是垂直地面」**：竖线姿态/底边锚/面内向上全部取单位立牌倾斜组
        /// （UnitView.TiltGroup=立牌面真源——billboard yaw+55° 后倾+悬浮离地+立牌前移全继承，
        /// 竖线躺进立牌平面像贴着单位的光带）；倾斜组缺失（理论不可达）回落垂直地面+格心</summary>
        private void RebuildAimHitLines()
        {
            foreach (var line in _aimHitLines)
                if (line != null) Destroy(line);
            _aimHitLines.Clear();
            if (!显示命中竖线) return; // 四轮「暂时移除竖线（不删除）」——链路全保留，勾选即复原
            if (_highlightRoot == null || _aimHitUnitIds.Count == 0) return;
            var snapshot = _session?.Player?.LiveUnitSnapshot;
            if (snapshot == null || _board == null || _board.Map == null) return;
            var views = _session.Player.Views;
            foreach (var unitId in _aimHitUnitIds)
            {
                UnitState u = null;
                foreach (var s in snapshot.units)
                    if (s.unitId == unitId) { u = s; break; }
                if (u == null) continue;
                var line = BattleViewFactory.CreateQuad(_highlightRoot, $"AimHitLine_{unitId}",
                    GetAimHitLineMaterial(u.playerId));
                var view = views != null && views.TryGetValue(unitId, out var v) && v != null ? v : null;
                var tilt = view != null ? view.TiltGroup : null;
                if (tilt != null)
                {
                    // 立牌面平行：竖线=倾斜组同姿态，底边=立牌底边（含悬浮/前移），向上=面内向上
                    line.transform.rotation = tilt.rotation;
                    line.transform.position = tilt.position + tilt.up * (命中竖线高度 * 0.5f);
                }
                else
                {
                    // 回落：垂直地面+格心（视图缺失理论不可达）
                    var w = _board.CellToWorld(u.position);
                    line.transform.position = new Vector3(w.x,
                        _board.GetDecalHeight(u.position, 0.04f) + 命中竖线高度 * 0.5f, w.z);
                    line.transform.rotation = AimFxBillboardRotation();
                }
                line.transform.localScale = new Vector3(命中竖线宽度, 命中竖线高度, 1f);
                // 立牌(10)之上、投射物(12)之下——竖线恒可见不被立牌吞（首版看不见的主因之一）
                line.GetComponent<MeshRenderer>().sortingOrder = BattleMetrics.BuffBadgeSortingOrder;
                _aimHitLines.Add(line);
            }
        }

        /// <summary>增强件布告板朝向（与立牌同口径：相机前向压平）——竖线竖直面朝相机（yaw 恒 0，按相机实算防漂移）</summary>
        private Quaternion AimFxBillboardRotation()
        {
            var cam = _camera != null ? _camera.GetComponent<Camera>() : null;
            if (cam == null) return Quaternion.identity;
            var forward = cam.transform.forward;
            forward.y = 0f;
            return forward.sqrMagnitude > 0.001f ? Quaternion.LookRotation(forward, Vector3.up) : Quaternion.identity;
        }

        /// <summary>只描边可见、预计命中的单位；实际碰撞以结算为准。</summary>
        private void UpdateAimHitPreview()
        {
            _aimHitIdsScratch.Clear();
            _aimLineTrace = default;
            if (_aimLinePreview != null && _board?.Map != null)
            {
                var snapshot = _session?.Player?.LiveUnitSnapshot;
                var sel = snapshot?.units.FirstOrDefault(u => u.unitId == _selectedUnitId);
                var landing = ActiveLandingCm();
                if (sel != null && landing.HasValue) PreviewLineAim(sel, landing.Value);
            }
            bool changed = _aimHitIdsScratch.Count != _aimHitUnitIds.Count;
            if (!changed)
                foreach (var id in _aimHitIdsScratch)
                    if (!_aimHitUnitIds.Contains(id)) { changed = true; break; }
            if (changed)
            {
                _aimHitUnitIds.Clear();
                foreach (var id in _aimHitIdsScratch) _aimHitUnitIds.Add(id);
                RebuildAimHitLines(); // 每命中单位一条竖线随集合重建（二轮）
                RefreshOutlines();
            }
        }

        // 命中描边仅是静态提示；出手后的真实判定重新采样。
        private void PreviewLineAim(UnitState caster, Vector2Int landing)
        {
            var origin = AimOriginCm(caster);
            var submitted = AimInputVector(origin, landing, useDrag: _dragAiming || !_hoverAimCm.HasValue);
            var aim = SkillHitResolver.NormalizePerMille(submitted.x, submitted.y); // 与执行侧 AimVectorOf 同量化次数。
            var sim = _session.Sim;
            var player = _session.Player;
            _aimLinePreview.ClearBodies();
            // 用确认拍坐标，避免目标移动后描边仍滞留在秒拍快照的位置；新位置也必须通过本端雾限。
            if (sim != null && player != null && _aimLinePreview.RangeCm > 0)
                foreach (var pair in sim.SortedUnits())
                {
                    if (!player.Views.TryGetValue(pair.Key, out var view) || view == null || view.IsFogHidden
                        || view.IsDimensionHidden || (int)view.OwnerTeam == caster.team) continue;
                    var pos = sim.GetPosCm(pair.Value);
                    if (player.Fog?.IsUnitVisibleAt(view.OwnerTeam, pair.Key, BattleCell.FromCm(pos.x, pos.y)) == false)
                        continue;
                    _aimLinePreview.AddObservedBody(pair.Key, pos, BattleMetrics.CylinderDiameterOf(pair.Value), pair.Key);
                }
            _aimLineTrace = _aimLinePreview.Query(AimMap, origin, aim, _aimHitIdsScratch, sampleSectorRim: true);
        }

        private void UpdateAimHitLineAnimation()
        {
            if (_state == HudState.Aiming && _aimHitLines.Count > 0)
            {
                float pulse = 0.8f + 0.2f * (0.5f - 0.5f * Mathf.Cos(Mathf.PI * 2f * 命中竖线脉动频率 * Time.time));
                foreach (var kv in _aimHitLineMats)
                {
                    if (kv.Value == null) continue;
                    var c = kv.Value.color; // rgb=归属玩家色不动，呼吸只改 a
                    c.a = pulse;
                    kv.Value.color = c;
                }
            }
        }

        private Material GetAimRecommendedMaterial()
        {
            var color = Palette.瞄准推荐色;
            if (_aimPresentationSkill != null) color = new Color(_aimTint.r, _aimTint.g, _aimTint.b, 0.78f);
            return BindAimCellMaterial(ref _aimRecommendedMaterial, color);
        }

        private Material GetAimNotRecommendedMaterial()
            => BindAimCellMaterial(ref _aimNotRecommendedMaterial, Palette.瞄准不推荐色);

        private Material BindAimCellMaterial(ref Material slot, Color color)
        {
            if (slot == null) slot = BattleViewFactory.CreateTransparentUnlitMaterial(color);
            else if (slot.color != color) slot.color = color;
            var texture = _aimPresentationSkill != null ? BattleViewFactory.SkillAimCellTexture : BattleViewFactory.AimCellTexture;
            if (slot.mainTexture != texture) slot.mainTexture = texture;
            return slot;
        }

        // ==================== 瞄准待定金格（点格待定+完成选择确认） ====================

        /// <summary>点可选格=金色待定（不立即提交）：旧待定格还原推荐/不推荐色、新格换金色；
        /// 重复点同格=保持不变。换装走 sharedMaterial（换 renderer.material 会产副本泄漏，docs/14 §63）</summary>
        private void SetPendingAimCell(BattleCell cell)
        {
            if (_pendingAimCell.HasValue && _pendingAimCell.Value.Equals(cell)) return;
            var old = _pendingAimCell;
            _pendingAimCell = cell;
            if (old.HasValue) RefreshCellVisual(old.Value); // 旧待定格还原（悬停中则转悬停态）
            RefreshCellVisual(cell);
            UpdateAimPreviewFx(); // 待定变化驱动光柱/预计命中描边/箭头态（同格幂等早退不进此）
        }

        /// <summary>清待定格并还原材质（拖动瞄准用：拖向移出有效区/无有效瞄准时调用——松手即"无待定=取消"）；
        /// 待定目标随格一并清</summary>
        private void ClearPendingAimCell()
        {
            if (!_pendingAimCell.HasValue) return;
            var old = _pendingAimCell;
            _pendingAimCell = null;
            _pendingAimCm = null; // -C 连续落点随待定清（方向型指示器随隐）
            RefreshCellVisual(old.Value);
            if (_pendingTargetUnitId != null)
            {
                _pendingTargetUnitId = null;
                RefreshOutlines();
            }
            UpdateAimPreviewFx(); // 待定清零回落悬停驱动（瞄准预览批；拖动无悬停=光柱随清）
        }

        // ==================== 瞄准格材质三态单点（「点击式瞄准悬停格高亮」） ====================
        // 优先级：待定金格 > 悬停提亮 > 推荐/不推荐——任何格的材质变化（待定变更/悬停进出/还原）
        // 一律走 RefreshCellVisual 单点重算，勿再散写 sharedMaterial 直赋

        private BattleCell? _hoverAimCell;
        private Material _aimHoverMaterial; // 悬停提亮（色=BattlePalette.瞄准悬停色）

        /// <summary>点击式瞄准悬停轮询（Update 调）：Aiming 态且非拖动会话时鼠标所在可选格=悬停提亮；
        /// 拖动会话中恒无悬停（拖动有金格/头像反馈，指针语义不同）。-C 自由角（方向型/移动）：
        /// 悬停=板面精确 cm 落点（射程钳边；移动不限距）——指示器三件跟随鼠标，无格高亮</summary>
        private void UpdateAimHover()
        {
            BattleCell? hover = null;
            Vector2Int? hoverCm = null;
            if (_state == HudState.Aiming && !_dragAiming && _camera != null && _board != null && _board.Map != null)
            {
                if (IsFreeAngleAim())
                {
                    // -C 自由角点击式悬停：cm 落点跟随鼠标（钳边）——方向线/落点金圈/预计命中随动
                    if (TryPickBoardCm(Input.mousePosition, out var freeCm, out bool cmInBounds) && cmInBounds)
                        hoverCm = _aimLinePreview != null ? freeCm : ClampAimLanding(freeCm);
                }
                else if (TryPickBoardCell(Input.mousePosition, out var cell, out bool inBounds)
                    && inBounds && _aimCells.Contains(cell))
                    hover = cell;
            }
            // 悬停未变零操作（格与 cm 双轨比对）
            if (_hoverAimCell.HasValue == hover.HasValue
                && (!hover.HasValue || _hoverAimCell.Value.Equals(hover.Value))
                && _hoverAimCm.HasValue == hoverCm.HasValue
                && (!hoverCm.HasValue || _hoverAimCm.Value.Equals(hoverCm.Value)))
                return;
            var old = _hoverAimCell;
            _hoverAimCell = hover;
            _hoverAimCm = hoverCm;
            if (old.HasValue) RefreshCellVisual(old.Value);
            if (hover.HasValue) RefreshCellVisual(hover.Value);
            UpdateAimPreviewFx(); // 悬停变化驱动预计命中描边/自由角指示器（瞄准预览批+-C）
        }

        /// <summary>
        /// 格线可读性驱动：瞄准/拖动瞄准/手牌拖拽/悬停可选格=操作态，
        /// 其余=常态——逐帧平滑趋近后写进棋盘（BattleBoard.SetGridEmphasis01）。纯表现层：
        /// 不进命令流、不进回放；场上有无格线层均直通（棋盘侧幂等守卫）。
        /// </summary>
        private void UpdateGridEmphasis()
        {
            if (_board == null) return;
            bool interacting = (_state == HudState.Aiming && _deployAimUnit == 0)
                || _dragAiming
                || _handDrag != null
                || _hoverAimCell.HasValue;
            float target = interacting ? 1f : 0f;
            float step = Time.unscaledDeltaTime / Mathf.Max(0.02f, 格线强调过渡秒);
            _gridEmphasis01 = Mathf.MoveTowards(_gridEmphasis01, target, step);
            _board.SetGridEmphasis01(_gridEmphasis01);
        }

        /// <summary>该格材质按三态重算（待定金 > 悬停提亮 > 推荐/不推荐；quad 缺失安全跳过）</summary>
        private void RefreshCellVisual(BattleCell cell)
        {
            if (!_aimQuadByCell.TryGetValue(cell, out var renderer) || renderer == null) return;
            Material material;
            if (_pendingAimCell.HasValue && _pendingAimCell.Value.Equals(cell))
                material = GetAimPendingMaterial();
            else if (_hoverAimCell.HasValue && _hoverAimCell.Value.Equals(cell))
                material = GetAimHoverMaterial();
            else
                material = _aimRecommendedCells.Contains(cell)
                    ? GetAimRecommendedMaterial()
                    : GetAimNotRecommendedMaterial();
            renderer.sharedMaterial = material;
        }

        private Material GetAimPendingMaterial()
            => BindAimCellMaterial(ref _aimPendingMaterial, Palette.瞄准已选色);

        private Material GetAimHoverMaterial()
            => BindAimCellMaterial(ref _aimHoverMaterial, Palette.瞄准悬停色);

        private void ClearHighlights(bool endSession = true)
        {
            foreach (var quad in _highlightQuads)
                if (quad != null) Destroy(quad);
            _highlightQuads.Clear();
            _aimQuadByCell.Clear();
            if (endSession) _aimIndicator?.Hide();
            _aimPresentationEnd = null;
            _aimPresentationSkill = null;
            _aimLinePreview = null;
            _aimLineTrace = default;
            _lineAimRevision = -1;
            _hoverAimCm = null;
            foreach (var line in _aimHitLines)
                if (line != null) Destroy(line);
            _aimHitLines.Clear();
            if (_aimHitUnitIds.Count > 0)
            {
                _aimHitUnitIds.Clear();
                RefreshOutlines(); // 预计命中描边随收口即时熄灭（ExitAiming 后续自调幂等）
            }
        }

        /// <summary>选中、瞄准时保留原环绕弧光，但颜色跟随提亮后的描边，不另用玩家色。</summary>
        private void ShowSelectMarker(string unitId)
        {
            var snapshot = _session.Player.LiveUnitSnapshot;
            var unit = snapshot?.units.FirstOrDefault(u => u.unitId == unitId);
            if (unit == null || !_session.Player.Views.TryGetValue(unitId, out var view) || view == null)
            {
                HideSelectMarker();
                return;
            }

            var cellWorld = _board.CellToWorld(unit.position);
            // 环绕光束贴片略高于瞄准格（波峰带之上同链）。
            if (_discOrbit == null && _highlightRoot != null)
                _discOrbit = OrbitBeamsWorld.Create(_highlightRoot);
            if (_discOrbit != null)
            {
                _discOrbit.Setup(
                    new Vector3(cellWorld.x, _board.GetDecalHeight(unit.position, 0.045f), cellWorld.z),
                    view.HighlightedOutlineColor,
                    unit.cylinderDiameter); // per-unit 盘径贴紧（协议核心批：0.8 大盘弧光同步外扩）
                _discOrbit.gameObject.SetActive(true); // 复用件重显（报障：件缓存战斗期复用，
                                                       // HideSelectMarker 收起后再次选中须重激活——原版漏此行，
                                                       // 首次选中（Create 即 active）可见、第二次起永远隐形）
            }
        }

        private void HideSelectMarker()
        {
            if (_discOrbit != null) _discOrbit.gameObject.SetActive(false);
        }

        /// <summary>迷雾选中弧光巡检（Update 每帧）：选中单位为迷雾内敌方
        /// （我方/队友恒可见勿扰）→ 弧光随隐。重新可见不强推重显——重新选中自然恢复</summary>
        private void UpdateSelectMarkerFog()
        {
            if (_discOrbit == null || !_discOrbit.gameObject.activeSelf) return;
            if (string.IsNullOrEmpty(_selectedUnitId)) return;
            var fog = _session?.Player?.Fog;
            if (fog == null || !fog.Active) return;
            var snapshot = _session.Player.LiveUnitSnapshot;
            var unit = snapshot?.units.FirstOrDefault(u => u.unitId == _selectedUnitId);
            if (unit != null && !fog.IsUnitVisible(unit)) HideSelectMarker();
        }

        /// <summary>迷雾单位可见性（D4「单位类零泄露」单出口）：敌方单位
        /// 所在格未探索=不可见——不可瞄准/不进预判/不进同格查看列表。地形类信息（移动路径绕行/
        /// 部署落点合法性）允许泄露不在本口径。迷雾未激活恒 true（零回归）</summary>
        private bool FogVisible(UnitState u) => _session?.Player?.Fog?.IsUnitVisible(u) ?? true;

        // ==================== 技能数据链（现有体系：UnitConfig.skills → SkillData；复用） ====================

        /// <summary>单位配置（DI 容器 [Bean] 缓存——ConfigManager 产出；Bind 时 Inject 注入。
        /// 审查 Y10 收口：全 HUD 分件共用此字段，勿再 Resources.Load 旁路）</summary>
        [Autowired] private UnitConfig _unitConfig;

        /// <summary>物品配置（B6d：左上角摩拉/体力物品牌计数 chip 的图标数据链——体力/摩拉=物品牌，
        /// 图标走 ItemConfig 单源勿手塞 prefab）</summary>
        [Autowired] private ItemConfig _itemConfig;

        /// <summary>选中角色的配置数据（头像/技能表/元素全在；BattlePlayer 同款注入）</summary>
        private UnitConfig.UnitData GetSelectedUnitData()
        {
            return _session?.Sim?.GetUnit(_selectedUnitId)?.RawData;
        }

        /// <summary>该技能类型在 UnitData.skills 数组的索引（ActionData.skillIndex 的 Host 侧语义；
        /// 技能独立化后 skills=SkillConfig 引用列表，分拣读 .data）</summary>
        private int GetSelectedSkillIndex(SkillType want)
        {
            var unitData = GetSelectedUnitData();
            if (unitData?.skills == null) return -1;
            for (int i = 0; i < unitData.skills.Count; i++)
                if (unitData.skills[i]?.data?.skillType == want) return i;
            return -1; // 展示位可回退首图标，不代表可以把另一招当成本招提交。
        }

        /// <summary>按钮 def → 该角色的 SkillData（UnitData.skills 按 def.type 分拣）；
        /// fallback 到首技能是预期语义——3004 号角色设计即无战技、主要靠移动，勿当 bug 修（docs/14 §63④）</summary>
        private SkillConfig.SkillData GetSelectedSkillData(SkillButtonDef def)
        {
            if (def == null) return null;
            var unitData = GetSelectedUnitData();
            if (unitData?.skills == null) return null;
            return FindSkillByType(unitData, def.type) ?? unitData.skills.FirstOrDefault(s => s?.data != null)?.data;
        }

        /// <summary>选中单位时刷新技能盘：表驱动全键统一（移动走 ApplyMoveButton，其余走 ApplySkillButton）；
        /// 图标/元素色环/主动被动色全走 SkillIconView.InitWithData 现有链。
        /// 建筑例外（协议核心批 「选中=纯查看」）：建筑无任何行动——全部键隐藏
        /// （含移动键——ApplyMoveButton 对无 Move 条目单位恒显示，建筑勿走该兜底）</summary>
        private void RefreshSkillButtons()
        {
            var unitData = GetSelectedUnitData();
            if (unitData == null) return;

            if (unitData.unitType == UnitType.Building)
            {
                foreach (var def in _skillButtons)
                {
                    def.displayedSkill = null;
                    if (def.view != null) def.view.gameObject.SetActive(false);
                }
                RefreshPassivePanel(unitData); // 建筑=纯查看：被动图标同样清空（空盘不可见）
                return;
            }

            foreach (var def in _skillButtons)
            {
                if (def.IsMove) ApplyMoveButton(def, unitData);
                else ApplySkillButton(def, unitData);
            }
            RefreshPassivePanel(unitData); // 被动技能盘：签名比对防抖，选中单位变化才重建
            _skillPaymentDirty = true;
        }

        /// <summary>绑定图标与层级门控；支付变暗和填色可独立刷新，不影响查看与瞄准。</summary>
        private void ApplySkillButton(SkillButtonDef def, UnitConfig.UnitData unitData)
        {
            if (def?.view == null) return;
            var data = def.displayedSkill = GetSelectedSkillData(def);
            def.view.gameObject.SetActive(data != null);
            bool tierGated = data != null && IsTierGatedButton(def);
            ApplyTierGateVisual(def, tierGated);
            if (data == null) return;

            def.view.InitWithData(data, unitData, ViewType.OnlyDisplay, _skillDetailView);

            if (def.nameText != null)
            {
                def.nameText.ClearAllEntries();
                // 决策六十四：按钮文本显示技能 tag（无 tag 回落技能名——未配置/占位技能保持旧行为）
                def.nameText.AddEntry(data.技能标签 != SkillTag.None ? data.GetTagEntry() : data.skillID.GetEntry());
            }
        }

        /// <summary>该技能键是否受层级门控（D-5，docs/32 §8；伙伴技能解锁）：
        /// 眷属的 移动/战技/爆发 键=AI 域（置灰）；**伙伴不置灰**（玩家可直接操控，AI 与手操同价）；
        /// 势力技能键（延奏/契约）豁免=号令入口对伙伴开放；魔神选中恒不门控（全亮）</summary>
        private bool IsTierGatedButton(SkillButtonDef def)
        {
            if (def == null || def.IsFaction) return false;
            var tier = SelectedUnitTier();
            return tier == UnitTier.Familiar;
        }

        /// <summary>层级门控视觉：半透明置灰（懒建 CanvasGroup；不透明度 45%——
        /// 「AI自主的技能，不透明度为45」（迭代链 0.55→0.5→0.45）；「AI 自主」文字角标已按
        /// 移除——置灰本身+提交时轻弹窗已足够传达，prefab AutoBadge 节点同步删除）</summary>
        private void ApplyTierGateVisual(SkillButtonDef def, bool gated)
        {
            if (def?.view == null) return;
            if (def.tierGateGroup == null)
                def.tierGateGroup = def.view.GetComponent<CanvasGroup>();
            if (def.tierGateGroup == null)
                def.tierGateGroup = def.view.gameObject.AddComponent<CanvasGroup>();
            def.tierGateGroup.alpha = gated ? 0.45f : 1f;
        }

        /// <summary>选中单位层级（D 操控分层，docs/32 §2；无配置数据按眷属档=保守全门控）。
        /// 快照 tier 优先（试招沙盒：Unit.TierOverrideStars 覆盖经 BuildUnitState 进快照——
        /// 读原星会让沙盒的层级覆盖在客户端门控失效=战技被误拦「伙伴技能自主」）；0=未填回落原星级换算</summary>
        private UnitTier SelectedUnitTier()
        {
            var unit = _session?.Sim?.GetUnit(_selectedUnitId);
            return unit != null ? BattleHeuristics.TierOf(unit) : UnitTier.Familiar;
        }

        /// <summary>单位层级单源（快照 tier 优先——TierOverrideStars 覆盖经快照同源；0=未填回落
        /// UnitConfig 星级换算；null/无配置=眷属档保守值）——技能盘选中口径与快捷面板行共用</summary>
        private UnitTier TierOfUnit(UnitState unitState)
        {
            if (unitState != null && unitState.tier != 0) return (UnitTier)unitState.tier;
            var data = unitState != null ? TryGetUnitData(unitState.unitName) : null;
            return data != null ? UnitTierHelper.FromStars(data.starLevel) : UnitTier.Familiar;
        }

        private void RefreshSkillPayments()
        {
            _skillPaymentDirty = false;
            var sim = _session.Sim;
            if (sim == null) return;
            var selected = sim.GetUnit(_selectedUnitId);
            if (selected != null)
            {
                foreach (var def in _skillButtons)
                    ApplySkillPayment(sim, selected, def.displayedSkill, def.view);
                foreach (var icon in _passiveIcons)
                    if (icon.data.skillType == SkillType.Enso)
                        ApplySkillPayment(sim, selected, icon.data, icon.view);
            }
            foreach (var row in _quickRows)
            {
                var actor = sim.GetUnit(row.unitId);
                ApplySkillPayment(sim, actor, row.burstSkill, row.burstView);
                ApplySkillPayment(sim, actor, row.factionSkill, row.factionView);
            }
        }

        /// <summary>两套按钮读同一份本端已结算余额；不重建图标，不把资源门槛变成查看门槛。</summary>
        private void ApplySkillPayment(BattleSimState sim, Unit actor, SkillConfig.SkillData skill, SkillIconView view)
        {
            if (skill == null || view == null) return;
            var identity = actor?.GetUnitComponent<UnitIdentity>();
            bool own = identity != null && identity.OwnerPlayerID == _myPlayerId;
            var (canPay, fill) = own
                ? ResourceGate.PreviewSkillPayment(sim, actor, _myPlayerId, skill.costs)
                : (true, 1f);
            view.SetConditionDimmed(!canPay, 资源不足变暗系数);
            view.SetResourceProgress(fill);
            // Full energy is independent of stamina and cooldown; those keep their existing overlays.
            int energyCost = 0;
            if (own && (skill.skillType is SkillType.Enso or SkillType.Burst) && skill.costs != null)
                foreach (var cost in skill.costs)
                    if (cost != null && cost.kind == CostKind.Energy && cost.amount > 0) energyCost += cost.amount;
            bool charged = energyCost > 0 && !BattleSimState.IsDead(actor) && BattleSimState.HasEnoughEnergy(actor, energyCost)
                && (skill.skillType != SkillType.Enso || CharacterSwitchSystem.CanSwitchTo(sim, _myPlayerId, identity.UnitID));
            view.SetEnergyCue(skill.skillType, charged);
        }

        /// <summary>移动按钮刷新（特殊技能）：数据链走 skills[Move]（InitWithData 染角色元素色底+主动环；
        /// 无 Move 条目单位不隐藏——移动人人可用，仅跳过染色）。图标+按钮标签随单位常态切换
        /// （walk/fly/amphibious → 步行/飞行/两栖 tag，docs/18 决策六"随单位切换与否"待项的数据驱动落地；
        /// 决策六十四起标签文本=tag，同口径由 normalMoveType 驱动）</summary>
        private void ApplyMoveButton(SkillButtonDef def, UnitConfig.UnitData unitData)
        {
            if (def?.view == null || unitData == null) return;

            var move = FindSkillByType(unitData, SkillType.Move);
            if (move != null)
                def.view.InitWithData(move, unitData, ViewType.OnlyDisplay, null);

            // 图标随常态切换（InitWithData 已填配置的 walk.png，飞行/两栖覆盖为对应图；
            // 名称已随 决策六十四改显 tag，走下方 normalMoveType 派生分支）
            string iconPath = "UI/Skills/walk";
            if (unitData.normalMoveType == ForceType.Fly)
            {
                iconPath = "UI/Skills/fly";
            }
            else if (unitData.normalMoveType == ForceType.Amphibious)
            {
                iconPath = "UI/Skills/amphibious";
            }
            if (def.view.skillIcon != null)
                MissingImageGuard.Assign(def.view.skillIcon, Resources.Load<Sprite>(iconPath)); // 图标缺失兜底（全位点接入）
            if (def.nameText != null)
            {
                def.nameText.ClearAllEntries();
                // 决策六十四：移动键标签显示 tag；同日「优先以特色当tag」——
                // 移动技能资产标签优先（安柏移动=采集这类特色语义），无标签（占位/通用 Common_Walk）
                // 才回落 normalMoveType 派生（步行/飞行/两栖，与图标同口径兜底）
                SkillTag moveTag = SkillTag.None;
                if (move != null && move.技能标签 != SkillTag.None) moveTag = move.技能标签;
                if (moveTag == SkillTag.None)
                    moveTag = unitData.normalMoveType == ForceType.Fly ? SkillTag.Flight
                        : unitData.normalMoveType == ForceType.Amphibious ? SkillTag.Amphibious
                        : SkillTag.Walk;
                def.nameText.AddEntry(moveTag.GetEntry());
            }

            // 和摇杆及结算层一致：移动免费；层级仍决定操控权。
            ApplyTierGateVisual(def, IsTierGatedButton(def));
            if (def.view.selectButton != null) def.view.selectButton.interactable = true;
            def.view.SetConditionDimmed(false, 资源不足变暗系数);
            def.view.SetResourceProgress(1f);
        }

        /// <summary>提示条文案切换（UIText 战斗段键；null/空 = 清空）</summary>
        private void SetTip(string key)
        {
            if (_tipCombiner == null) return;
            key = BattleHudStatus.TipKey(key, _layoutEditing, CurrentHudPhase, SeatEliminated, _battleResult, MyTeam);
            if (string.IsNullOrEmpty(key))
            {
                _tipCombiner.SetSingleEntry(string.Empty);
                return;
            }
            _tipCombiner.SetSingleEntry(new LocalizedString("UIText", key));
        }

        /// <summary>战斗轻弹窗（报障修正：提交拦截等反馈走 PopupManager toast——
        /// 顶部滑入、可堆叠去重，与 Wish_NoPrimogem/Deck_Full 同款；PopupManager=Boot 建立常驻设施，
        /// 战斗根场景可用。键在 PopupText 表非 UIText，勿写错表）</summary>
        private static void ShowBattleToast(string popupKey)
        {
            if (PopupManager.Instance == null)
            {
                GICLog.Warn("[BattleHud] PopupManager 不在（常驻根未建立？）——轻提示降级不显示");
                return;
            }
            PopupManager.Instance.ShowToast(new LocalizedString(TableName.PopupText.ToString(), popupKey));
        }

        private static void ShowDeploymentToast(string key)
            => PopupManager.Instance?.ShowToast(new LocalizedString("UIText", key));
    }
}
