using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using GIC.Data;
using GIC.Framework;
using GIC.UI;

namespace GIC.Battle
{
    /// <summary>
    /// 手牌交互：上提抓牌、横移滚动；低位换序，高位进入瞄准或待确认。表现不参与战斗结算。
    /// </summary>
    public partial class BattleHud
    {
        // ==================== 参数（Inspector 中文段） ====================

        [Header("手牌拖拽（小丑牌式打出）")]
        [Tooltip("从按下位置起算的提牌阈值（画布单位，横移占优则交手牌滚动）")]
        [SerializeField] private float 手牌拖拽上提阈值 = 12f;
        [Tooltip("卡提起后的缩放（相对原尺寸）")]
        [SerializeField] private float 手牌拖拽缩放 = 1.045f;
        [Tooltip("拖入出牌区时卡的追加缩放（相对原尺寸）")]
        [SerializeField] private float 出牌区命中缩放 = 1.075f;
        [Tooltip("出牌区下界（屏幕高度比例；上侧为出牌区=上方 75%）")]
        [SerializeField] private float 出牌区下界比例 = 0.25f;
        [Tooltip("拖拽时出牌边界的亮度")]
        [SerializeField, Range(0f, 1f)] private float 出牌区不透明度 = 0.32f;
        [Tooltip("进入出牌区后边界的亮度")]
        [SerializeField, Range(0f, 1f)] private float 出牌区命中不透明度 = 0.76f;
        [Tooltip("出牌条件不满足时的边界色")]
        [SerializeField] private Color 出牌区拦截色 = new Color(0.97f, 0.44f, 0.36f, 1f);
        [Tooltip("不满足打出条件的手牌卡暗度（对齐技能键资源不足变暗系数 0.6 惯例）")]
        [SerializeField, Range(0.1f, 1f)] private float 出牌不可用卡暗度 = 0.6f;
        [Tooltip("移动倾斜：每（画布单位/秒）速度产生的度数")]
        [SerializeField] private float 拖拽倾斜系数 = 0.0045f;
        [Tooltip("移动倾斜上限（度）")]
        [SerializeField] private float 拖拽最大倾斜角 = 7f;
        [Tooltip("其他卡智能让位/回填的指数趋近速率")]
        [SerializeField] private float 手牌让位速度 = 22f;
        [Tooltip("松手后卡飞回手牌槽的时长")]
        [SerializeField] private float 手牌回槽时长 = 0.22f;
        [Tooltip("拖拽中指针接近手牌视口左右缘的自动滚动速度")]
        [SerializeField] private float 手牌拖拽滚动速度 = 900f;
        [Tooltip("自动滚动触发余量（屏幕像素）")]
        [SerializeField] private float 手牌拖拽滚动余量 = 60f;

        [Header("手牌悬停（灵动视效）")]
        [Tooltip("手牌卡悬停倾斜最大角（度）——卡内 raycast 全关收不到事件，悬停动效挂在 wrapper 命中层")]
        [SerializeField] private float 手牌悬停倾角 = 8f;
        [Tooltip("手牌卡覆膜反光强度（0=关光泽）")]
        [SerializeField, Range(0f, 1f)] private float 手牌悬停光泽 = 0.31f;

        [Header("手牌卡详情弹窗（直接实例化源 CardDetailPanel.prefab，宿主持摆位）")]
        [Tooltip("卡牌详情面板中心位（画布坐标，相对画布中心）")]
        [SerializeField] private Vector2 卡牌详情摆位 = new Vector2(0f, 70f);
        [Tooltip("卡牌详情面板尺寸（画布单位）")]
        [SerializeField] private Vector2 卡牌详情尺寸 = new Vector2(680.23145f, 900f);

        // ==================== 数据结构 ====================

        /// <summary>手牌卡槽条目（重建时随 RebuildHandCards 全量重建；列表序=显示序）</summary>
        private class HandCardSlot
        {
            public string key;        // 条目键（cardType:value[+装备 :耐久]，与手牌签名同形）
            public RectTransform rt;  // wrapper（点击/拖拽接收层）
            public GIC.UI.HoverTiltEffect hover; // 灵动悬停（wrapper 层——拖拽让位协议见 HoverTiltEffect.Suspend/Resume）
            public CanvasGroup group;
            public bool isUnit;
            public int unitValue;     // 卡枚举值：isUnit=UnitName；物品卡=ItemName（可打出物品——打出路由消费）
            public int instanceId;
            public int dealGroup;
            public RectTransform visual;
            public TextMeshProUGUI alchemyValue;
            public int durability;    // 装备实例耐久（决策八十一——装备条目按耐久分实例，打出路由/提交载荷消费；非装备 0）
            public int source;        // HandCardSource；与条目键、行动提交和 Host 扣卡使用同一身份
            public int actionSkillId;
            public int actionOwnerUnit;
            public int actionKind;
            public int actionTargetX;
            public int actionTargetZ;
            public string actionTargetUnitId;
            public Vector3 baseScale; // 手牌壳内原始 localScale（回槽还原用——壳 0.7×槽缩放）
            public Image cooldownMask;
            public TextMeshProUGUI cooldownText;
            public TextMeshProUGUI infiniteMark;
            public Image readyFlash;
            public bool cooling;
            public bool dealing;
            public Coroutine flashRoutine;
            public HandCardLongPressHandler longPress;
        }

        /// <summary>一次拖拽会话状态</summary>
        private class HandCardDragState
        {
            public HandCardSlot slot;
            public RectTransform rt;
            public bool regrab;              // 打出态再拖（部署瞄准中抓回=反悔/挪位）
            public bool lifted;              // 已提起（挂拖拽层）
            public bool forwardedToScroll;  // 横移仲裁=转交 ScrollRect 滑动
            public PointerEventData eventData;
            public int pointerId;
            public Camera camera;
            public Vector2 pointer;
            public Vector2 lastPointer;
            public Vector2 grabLocal;
            public Vector2 grabUv;
            public bool inPlayZone;          // 指针在出牌区（顶部）
            public HandPlayBlockReason block;
            public int fromIndex;             // 提起时的显示位
            public Vector3 baseScale;
            public float tilt;                // 当前平滑倾斜（度）
        }

        /// <summary>手牌拖拽事件转发件（wrapper 上承载——Button 为 Selectable 非 IDragHandler 宿主，
        /// 同 SkillDragForwarder 思路；转发到 BattleHud 分件方法，卡上下文经闭包捕获）</summary>
        private class HandCardDragForwarder : MonoBehaviour,
            IBeginDragHandler, IDragHandler, IEndDragHandler
        {
            public Action<PointerEventData> onBeginDrag;
            public Action<PointerEventData> onDrag;
            public Action<PointerEventData> onEndDrag;

            public void OnBeginDrag(PointerEventData e) => onBeginDrag?.Invoke(e);
            public void OnDrag(PointerEventData e) => onDrag?.Invoke(e);
            public void OnEndDrag(PointerEventData e) => onEndDrag?.Invoke(e);
        }

        // ==================== 状态字段 ====================

        /// <summary>手牌卡槽列表（显示序；RebuildHandCards 重建维护）</summary>
        private readonly List<HandCardSlot> _handCardSlots = new List<HandCardSlot>();

        /// <summary>手牌显示序缓存（条目键列表——拖拽重排纯显示层，不动协议 handCards；
        /// RebuildHandCards 按此序铺卡，签名重建后新条目按协议序追加到尾部）</summary>
        private readonly List<string> _handDisplayOrder = new List<string>();

        private HandCardDragState _handDrag;          // 进行中的拖拽（一次至多一张）
        private HandCardSlot _playedHandCard;         // 已打出悬浮中的手牌（部署瞄准/升命待确认期；上交成功/取消统一飞回手牌槽）
        private RectTransform _handDragLayer;         // 拖拽浮层（画布最顶，运行时懒建）
        private HandPlayBoundary _handPlayBoundary;
        private Image _handInsertMarker;
        private Color _handBoundaryTint;
        private float _handPlayZoneAlpha;
        private bool _handSlotsNeedSettle;
        private GIC.UI.CardDetailView _handCardDetailView; // 手牌卡详情面板（懒加载实例，点击手牌开详情）
        private HandCardSlot _handCardDetailSource;   // 详情面板当前展示的手牌槽（同卡再点=收起）
        private GIC.UI.UnitStatsPanel _handStatsPanel;  // 手牌卡详情的统计面板快照实例（懒加载，点小数据面板可开）
        private Coroutine _handFlyRoutine;            // 回槽飞行（同刻至多一段）
        private HandCardSlot _handFlySlot;            // 飞行中的卡（rebuild/打断收口用）

        /// <summary>手牌卡规格（与 RebuildHandCards 同源；卡宽/间距改动两处一起动）</summary>
        private const float 手牌卡宽 = 160f;
        private const float 手牌卡间距 = 18f;

        /// <summary>手牌行顶距（wrapper 顶距 HandContent 顶的 y 偏移，行 y 基准单源——部署费角标跨卡角外探 31px，
        /// 行顶为 −10 时角标顶会被 HandViewport 裁断；窗口顶加高（卡行屏幕位不变）后行同步下移至 −60；
        /// 五处行 y 字面量全归本常量）</summary>
        private const float 手牌行顶距 = 60f;

        /// <summary>手牌窗口顶余量（「手牌区加大显示窗口顶部」）：HandCards sizeDelta.y=300
        /// （pivot(0.5,0) 顶向加高，卡底线不动）；内容高=窗口+底裕 10</summary>
        private const float 手牌窗口高 = 300f;
        private const float 手牌内容底裕量 = 10f;

        /// <summary>手牌槽位公式（槽内居中排列：槽宽=行宽，槽右缘由 HandCluster 布局组锚定在炼金台左侧，
        /// 新卡插最右时槽宽+1 步、整槽向左扩展，已有手牌左移一步、新卡落在最右）</summary>
        private static float HandSlotX(int i, int count) => (i - (count - 1) * 0.5f) * (手牌卡宽 + 手牌卡间距);

        /// <summary>条目键（与手牌签名同形：cardType:value——**装备类物品追加 :耐久**（决策八十一：
        /// 装备条目按耐久分实例，同物异耐久=不同卡不同键；非装备零追加，不含耐久段）</summary>
        private string HandEntryKey(HandCard h)
        {
            if (h.instanceId != 0) return h.instanceId.ToString();
            int source = h.source == (int)HandCardSource.Unspecified ? (int)HandCardSource.Regular : h.source;
            if ((CardType)h.cardType == CardType.Item)
            {
                var data = _itemConfig?.GetItemData((ItemName)h.value);
                if (data != null && (data.subType == ItemSubType.Weapon || data.subType == ItemSubType.Accessory))
                    return h.cardType + ":" + h.value + ":" + h.durability + ":" + source;
            }
            return h.cardType + ":" + h.value + ":" + source;
        }

        // ==================== 重建接线（RebuildHandCards 消费） ====================

        /// <summary>按显示序缓存整理条目（RebuildHandCards 铺卡前调用）：缓存命中的键按缓存序在前、
        /// 新条目按协议序追加；显示序=纯本地（协议 handCards 顺序不动）</summary>
        private List<HandCard> OrderHandEntriesForDisplay(IReadOnlyList<HandCard> entries)
        {
            var result = new List<HandCard>(entries.Count);
            if (_handDisplayOrder.Count > 0)
            {
                var cached = new HashSet<string>(_handDisplayOrder);
                foreach (var entry in entries)
                    if (!cached.Contains(HandEntryKey(entry)))
                        // 新实例必须服从权威位置：拆堆购买紧跟原槽，产卡插队也不能被显示缓存推到末尾。
                        return new List<HandCard>(entries);
                var byKey = new Dictionary<string, HandCard>();
                foreach (var e in entries)
                {
                    var k = HandEntryKey(e);
                    if (!byKey.ContainsKey(k)) byKey[k] = e;
                }
                foreach (var key in _handDisplayOrder)
                    if (byKey.TryGetValue(key, out var e))
                    {
                        result.Add(e);
                        byKey.Remove(key);
                    }
                foreach (var e in byKey.Values) result.Add(e);
                return result;
            }
            result.AddRange(entries);
            return result;
        }

        /// <summary>重建后写回显示序缓存（=本次实际铺出的键序；顺带剪除已不存在的键）</summary>
        private void WriteBackHandDisplayOrder()
        {
            _handDisplayOrder.Clear();
            foreach (var s in _handCardSlots) _handDisplayOrder.Add(s.key);
        }

        /// <summary>卡条目接线（RebuildHandCards 每张建好的 wrapper 调）：登记槽位+挂拖拽转发件+CanvasGroup。
        /// durability=装备实例耐久（决策八十一——打出路由/提交载荷消费；非装备 0）</summary>
        private void AttachHandCardInteraction(GameObject wrapperGo, Card card, string key, bool isUnit, int unitValue,
            int durability = 0, int source = (int)HandCardSource.Regular, int instanceId = 0,
            int actionSkillId = 0, int actionOwnerUnit = 0, int actionKind = 0,
            int actionTargetX = 0, int actionTargetZ = 0, string actionTargetUnitId = null)
        {
            var slot = new HandCardSlot
            {
                key = key,
                rt = (RectTransform)wrapperGo.transform,
                group = wrapperGo.AddComponent<CanvasGroup>(),
                isUnit = isUnit,
                unitValue = unitValue,
                instanceId = instanceId,
                dealGroup = _shownDeal,
                visual = card != null ? (RectTransform)card.transform : null,
                durability = durability,
                source = source == (int)HandCardSource.Unspecified ? (int)HandCardSource.Regular : source,
                actionSkillId = actionSkillId,
                actionOwnerUnit = actionOwnerUnit,
                actionKind = actionKind,
                actionTargetX = actionTargetX,
                actionTargetZ = actionTargetZ,
                actionTargetUnitId = actionTargetUnitId,
                baseScale = wrapperGo.transform.localScale,
            };
            _handCardSlots.Add(slot);
            BuildHandCardPresentation(slot);
            slot.longPress = wrapperGo.AddComponent<HandCardLongPressHandler>();
            slot.longPress.Setup(this, slot);
            // 卡内 raycast 全关；wrapper 管悬停，立绘遮罩内仍使用统一反光材质。
            var hover = wrapperGo.AddComponent<GIC.UI.HoverTiltEffect>();
            hover.TiltMax = 手牌悬停倾角;
            hover.ScaleEnabled = false;
            hover.SheenEnabled = 手牌悬停光泽 > 0f;
            hover.SheenIntensity = 手牌悬停光泽;
            hover.RaiseOnHover = false; // sibling 序归槽位显示序（飞回 SetSiblingIndex 收口），勿上浮
            card?.BindSurfaceSheen(hover);
            slot.hover = hover;
            var fwd = wrapperGo.AddComponent<HandCardDragForwarder>();
            fwd.onBeginDrag = e => OnHandCardBeginDrag(slot, e);
            fwd.onDrag = e => OnHandCardDrag(slot, e);
            fwd.onEndDrag = e => OnHandCardEndDrag(slot, e);
        }

        /// <summary>点击卡（「点击手牌时，应当弹出卡牌详情面板」）：同卡再点=收起、异卡=换内容；
        /// 打出仍=拖拽专属（决策五十五）</summary>
        private void OnHandCardClicked(string key)
        {
            HandCardSlot slot = null;
            foreach (var s in _handCardSlots)
                if (s.key == key) { slot = s; break; }
            if (slot == null || slot.rt == null) return;
            if (slot.longPress != null && slot.longPress.ConsumeLongPress()) return;
            if (_alchemyMode) SubmitAlchemy(slot);
            else if (slot.source == (int)HandCardSource.Action || slot.source == (int)HandCardSource.Constellation)
                OpenHandCardDetail(slot);
            else QuickPlayHandCard(slot);
        }

        /// <summary>卡牌详情面板是否开着（OnBoardTap 点外收口用）</summary>
        private bool HandCardDetailOpen => _handCardDetailView != null && _handCardDetailView.gameObject.activeSelf;

        /// <summary>手牌详情面板懒加载（直接实例化**源** CardDetailPanel.prefab
        /// ——源自含化后（Tools/TG/BackpackPanelSourceMigration 迁移，UDP/IDP/TagContainer 已烘焙
        /// 进源）源改动自动传播；宿主持有摆位与宿主引用，Inspector 可调）</summary>
        private GIC.UI.CardDetailView EnsureHandCardDetail()
        {
            if (_handCardDetailView != null) return _handCardDetailView;
            var prefab = Resources.Load<GameObject>("Prefabs/Backpack/CardDetailPanel");
            if (prefab == null)
            {
                GICLog.Warn("[BattleHud] CardDetailPanel.prefab 未找到（Resources/Prefabs/Backpack/）——点手牌无详情");
                return null;
            }
            var canvasRt = (RectTransform)_canvas.transform;
            var inst = Instantiate(prefab, canvasRt, false);
            inst.name = "BattleCardDetail";
            var rt = (RectTransform)inst.transform;
            // 宿主摆位（源 root=背包右侧停靠锚，战斗改居中弹出——Inspector「手牌卡详情弹窗」段可调）
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = 卡牌详情摆位;
            rt.sizeDelta = 卡牌详情尺寸;
            // 拖拽层恒在详情面板之上（先有拖拽层则插其下；否则画布最顶）
            if (_handDragLayer != null) rt.SetSiblingIndex(_handDragLayer.GetSiblingIndex());
            else rt.SetAsLastSibling();
            inst.SetActive(false);
            _handCardDetailView = inst.GetComponent<GIC.UI.CardDetailView>();

            // 宿主接线（「应当和背包里一样可以点击」）：角色子面板接战斗技能详情
            // 面板（点技能图标开详情同背包——UnitDetailPanel 只读分支按本接线自动回 Display 可点态）
            // +全部数据面板接共享统计面板实例（点小数据面板开全屏统计）；两宿主字段在源内为空、
            // 由宿主在实例化后回填
            var udp = inst.GetComponentInChildren<GIC.UI.UnitDetailPanel>(true);
            if (udp != null)
            {
                udp.skillDetailView = _skillDetailView;
                udp.全部数据面板 = EnsureHandStatsPanel();
            }
            else GICLog.Warn("[BattleHud] CardDetailPanel 源缺 UnitDetailPanel（源自含化未生效？）——技能图标/数据面板不可点");
            return _handCardDetailView;
        }

        /// <summary>统计面板懒加载（Resources/Prefabs/UI/UnitStatsPanel——背包/战斗双端共享的独立
        /// prefab，从 BackpackScreen 抽出：全屏遮罩件，组件宿主无关，只依赖
        /// Wargame 注入的 InputManager〔IClosable 栈〕与 InputLocks——战斗语境即插即用，
        /// 点外/右键/ESC 三路关闭自带；激活态由 Open/Close 自管理，实例化后保持烘焙隐藏态）</summary>
        private GIC.UI.UnitStatsPanel EnsureHandStatsPanel()
        {
            if (_handStatsPanel != null) return _handStatsPanel;
            var prefab = Resources.Load<GameObject>("Prefabs/UI/UnitStatsPanel");
            if (prefab == null)
            {
                GICLog.Warn("[BattleHud] UnitStatsPanel.prefab 未找到（Resources/Prefabs/UI/）——点小数据面板无反应");
                return null;
            }
            var canvasRt = (RectTransform)_canvas.transform;
            var inst = Instantiate(prefab, canvasRt, false);
            inst.name = "BattleStatsPanel";
            ((RectTransform)inst.transform).SetAsLastSibling(); // 全屏遮罩件恒在卡详情之上（其后开的技能详情经 onPanelOpened 自行抬升）
            _handStatsPanel = inst.GetComponent<GIC.UI.UnitStatsPanel>();
            return _handStatsPanel;
        }

        /// <summary>开手牌卡详情（只读模式——手牌协议条目无 Card 组件，同关联面板卡模式口径；
        /// 角色卡 count=1 惯例、物品卡走配置数据，详情面内容=配置真源不受影响）</summary>
        private void OpenHandCardDetail(HandCardSlot slot)
        {
            var view = EnsureHandCardDetail();
            if (view == null) return;
            var saveData = new GIC.Framework.SaveCardData();
            if (slot.isUnit) saveData.SaveUnit((UnitName)slot.unitValue, 1);
            else saveData.SaveItem((ItemName)slot.unitValue, 1);
            _handCardDetailSource = slot;
            view.gameObject.SetActive(true);
            view.Init(saveData);
        }

        /// <summary>收手牌卡详情（点棋盘/拖起卡/进瞄准/阶段流转/进布局编辑/rebuild 统一收口；幂等）：
        /// 统计面板（点小数据面板开的）随卡详情一并收——它是从卡详情内打开的下层弹窗，宿主关闭须联动</summary>
        private void CloseHandCardDetail()
        {
            if (HandCardDetailOpen && ConstellationOpen) ClosePopup();
            _handCardDetailSource = null;
            if (_handCardDetailView != null && _handCardDetailView.gameObject.activeSelf)
                _handCardDetailView.gameObject.SetActive(false);
            _handStatsPanel?.Close(); // 幂等（未开时 Close 早退；淡出协程由面板自理收尾）
        }

        // ==================== 浮层与出牌区（运行时懒建，画布子级随画布销毁） ====================

        private RectTransform EnsureHandDragLayer()
        {
            if (_handDragLayer != null) return _handDragLayer;
            var canvasRt = (RectTransform)_canvas.transform;
            var go = new GameObject("HandDragLayer", typeof(RectTransform));
            go.transform.SetParent(canvasRt, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            rt.SetAsLastSibling(); // 拖出的卡浮于一切 HUD 之上
            _handDragLayer = rt;
            return rt;
        }

        /// <summary>出牌区用薄光提示原有边界，不覆盖棋盘。渐隐顶点共用一张网格。</summary>
        [RequireComponent(typeof(CanvasRenderer))]
        private class HandPlayBoundary : Graphic
        {
            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                var bounds = rectTransform.rect;
                for (int x = 0; x < 4; x++)
                {
                    float px = Mathf.Lerp(bounds.xMin, bounds.xMax, x == 0 ? 0f : x == 1 ? 0.22f : x == 2 ? 0.78f : 1f);
                    float strength = x == 1 || x == 2 ? color.a : 0f;
                    Vertex(px, 0f, strength);
                    Vertex(px, 1.6f, strength * 0.88f);
                    Vertex(px, 4f, strength * 0.2f);
                    Vertex(px, bounds.yMax, 0f);
                    if (x == 0) continue;
                    int current = x * 4;
                    for (int y = 0; y < 3; y++)
                    {
                        int a = current - 4 + y, b = current + y;
                        vh.AddTriangle(a, a + 1, b + 1);
                        vh.AddTriangle(a, b + 1, b);
                    }
                }

                void Vertex(float x, float y, float alpha)
                {
                    var tint = color;
                    tint.a = alpha;
                    vh.AddVert(new Vector3(x, y), tint, Vector2.zero);
                }
            }
        }

        private void ShowHandPlayZone()
        {
            if (_handPlayBoundary != null) return;
            var go = new GameObject("HandPlayBoundary", typeof(RectTransform), typeof(HandPlayBoundary));
            var rt = (RectTransform)go.transform;
            rt.SetParent(CanvasRect, false);
            rt.anchorMin = new Vector2(0.02f, 出牌区下界比例);
            rt.anchorMax = new Vector2(0.98f, 出牌区下界比例);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, 36f);
            rt.SetSiblingIndex(0);
            _handPlayBoundary = go.GetComponent<HandPlayBoundary>();
            _handPlayBoundary.raycastTarget = false;
            _handPlayBoundary.color = Color.clear;
        }

        /// <summary>指针是否在出牌区（顶部；Overlay 画布局部 y 越过下界线）</summary>
        private bool PointerInPlayZone(Vector2 screenPos)
        {
            var canvasRt = CanvasRect;
            if (canvasRt == null || canvasRt.rect.height <= 0f) return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, screenPos, null, out var local))
                return false;
            return local.y > Mathf.Lerp(canvasRt.rect.yMin, canvasRt.rect.yMax, 出牌区下界比例);
        }

        private void UpdateHandPlayZoneAlpha()
        {
            if (_handPlayBoundary == null) return;
            var st = _handDrag;
            var shop = _shopDrag;
            bool handDragging = st != null && st.lifted && !_alchemyMode && !OverAlchemy(st.pointer, st.camera);
            bool shopDragging = shop != null && shop.lifted && !_alchemyMode && !OverAlchemy(shop.pointer, shop.camera);
            bool dragging = handDragging || shopDragging;
            bool inPlayZone = handDragging ? st.inPlayZone : shopDragging && shop.inPlayZone;
            var block = handDragging ? st.block : shopDragging ? shop.block : HandPlayBlockReason.None;
            float target = dragging ? (inPlayZone ? 出牌区命中不透明度 : 出牌区不透明度) : 0f;
            float blend = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 28f);
            if (dragging)
            {
                Color tint = block != HandPlayBlockReason.None && inPlayZone ? 出牌区拦截色
                    : inPlayZone ? Palette.暖金 : Palette.文字米白;
                _handBoundaryTint = _handPlayZoneAlpha < 0.005f ? tint : Color.Lerp(_handBoundaryTint, tint, blend);
            }
            _handPlayZoneAlpha = Mathf.Lerp(_handPlayZoneAlpha, target, blend);
            bool visible = dragging || _handPlayZoneAlpha >= 0.005f;
            if (_handPlayBoundary.enabled != visible) _handPlayBoundary.enabled = visible;
            if (!visible) { _handPlayZoneAlpha = 0f; return; }
            var lit = _handBoundaryTint;
            lit.a = _handPlayZoneAlpha;
            _handPlayBoundary.color = lit;
        }

        // ==================== 拖拽生命周期 ====================

        /// <summary>起拖：只登记会话不立即接管——上提/滑动仲裁在 OnDrag 里判（阈值外的小位移不动卡）。
        /// 手牌仅 Idle 态可见可拖；打出态再拖（regrab）=瞄准中抓回反悔/挪位，仅打出的那张可抓</summary>
        private void OnHandCardBeginDrag(HandCardSlot slot, PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || CombatInputBlocked || DeckBackpackOpen
                || _pendingCardRequest != 0 || _canvas == null) return;
            if (_handDrag != null || _shopDrag != null)
            {
                e.eligibleForClick = false;
                return; // 一次只能拖一张。
            }
            bool regrab = _state == HudState.Aiming && _playedHandCard == slot;
            if (!regrab && !InDealZoneState) return; // 手牌仅手牌态可拖

            var st = new HandCardDragState
            {
                slot = slot,
                rt = slot.rt,
                regrab = regrab,
                fromIndex = _handCardSlots.IndexOf(slot),
                pointerId = e.pointerId,
                camera = e.pressEventCamera,
                eventData = e,
            };
            if (st.fromIndex < 0) return;
            _handDrag = st;
            if (regrab) LiftHandCard(st, e);
        }

        /// <summary>拖拽中：未提起=方向仲裁（上移=提起/横移=转交滚动）；已提起=喂跟随目标+区判定+让位序</summary>
        private void OnHandCardDrag(HandCardSlot slot, PointerEventData e)
        {
            var st = _handDrag;
            if (st == null || st.slot != slot || st.pointerId != e.pointerId) return;
            if (CombatInputBlocked) { CancelHandCardDrag(); return; }

            if (st.forwardedToScroll)
            {
                if (_handScroll != null) _handScroll.OnDrag(e);
                return;
            }
            if (!st.lifted)
            {
                Vector2 d = e.position - e.pressPosition;
                float threshold = Mathf.Clamp(手牌拖拽上提阈值 * _canvas.scaleFactor, st.pointerId < 0 ? 6f : 10f, 24f);
                if (slot.instanceId != 0 && d.sqrMagnitude >= threshold * threshold)
                {
                    LiftHandCard(st, e);
                    return;
                }
                // 横移占优且越阈值=手牌滑动意图——整段手势转交 ScrollRect（手牌不滚动时禁用此路径）
                if (_handScroll != null && _handScroll.enabled && Mathf.Abs(d.x) >= threshold && Mathf.Abs(d.x) > Mathf.Abs(d.y))
                {
                    st.forwardedToScroll = true;
                    e.eligibleForClick = false;
                    if (_handScroll != null)
                    {
                        _handScroll.OnInitializePotentialDrag(e);
                        var current = e.position;
                        e.position = e.pressPosition;
                        try { _handScroll.OnBeginDrag(e); }
                        finally { e.position = current; }
                        _handScroll.OnDrag(e);
                    }
                    return;
                }
                // 竖直上移越阈值且竖向占优=提起（向上=朝出牌区，与打出手势同向）
                if (d.y >= threshold && d.y >= Mathf.Abs(d.x)) LiftHandCard(st, e);
                return;
            }

            st.pointer = e.position;
            PlaceHandCardAtPointer(st);
        }

        /// <summary>提牌后保留按下时抓到的卡面位置，而非以跨过阈值的那一帧重新抓取。</summary>
        private void LiftHandCard(HandCardDragState st, PointerEventData e)
        {
            var rt = st.rt;
            if (rt == null) { _handDrag = null; return; }
            var rect = rt.rect;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.pressPosition, st.camera, out var grab))
                grab = rect.center;
            st.grabLocal = new Vector2(Mathf.Clamp(grab.x, rect.xMin, rect.xMax), Mathf.Clamp(grab.y, rect.yMin, rect.yMax));
            st.grabUv = Rect.PointToNormalized(rect, st.grabLocal);
            st.slot.hover?.Suspend(keepSheen: true);
            e.eligibleForClick = false;
            st.lifted = true;
            var layer = EnsureHandDragLayer();
            layer.SetAsLastSibling();
            if (rt.parent != layer) rt.SetParent(layer, true);
            rt.SetAsLastSibling();
            st.baseScale = HandScaleInParent(st.slot, layer);
            st.pointer = st.lastPointer = e.position;
            st.inPlayZone = !_alchemyMode && !OverAlchemy(st.pointer, st.camera) && PointerInPlayZone(st.pointer);
            st.block = st.regrab ? HandPlayBlockReason.None : GetHandPlayBlockReason(st.slot);
            PlaceHandCardAtPointer(st);
            CloseHandCardDetail(); // 拖起即收详情（详情悬浮在棋盘上方，让位打出流程视线）
            if (PopupOpen) ClosePopup(); // 卡详情内点技能图标开的技能详情一并收口（悬浮面板让位拖拽视线）
            ShowHandPlayZone();
            UiSfx.Play(UiSfxKind.Pickup, 0.46f);
            if (_handScroll != null) _handScroll.StopMovement(); // 提起即断惯性（滚动壳不处理本手势）
        }

        private void PlaceHandCardAtPointer(HandCardDragState st)
        {
            if (_handDragLayer == null || st.rt == null) return;
            if (RectTransformUtility.ScreenPointToWorldPointInRectangle(_handDragLayer, st.pointer, st.camera, out var world))
                st.rt.position = world - st.rt.TransformVector(st.grabLocal);
        }

        /// <summary>松手：滚动转交=收滚动；未提起=无操作（点击开详情走 onClick）；提起=按区分派
        /// （出牌区=打出/手牌区=插位落牌；regrab 手牌区=反悔取消、出牌区=卡挪到新松手位）</summary>
        private void OnHandCardEndDrag(HandCardSlot slot, PointerEventData e)
        {
            var st = _handDrag;
            if (st == null || st.slot != slot || st.pointerId != e.pointerId) return;
            if (CombatInputBlocked || PointerLost(st.pointerId)) { CancelHandCardDrag(); return; }
            _handDrag = null;
            if (st.forwardedToScroll)
            {
                if (_handScroll != null) _handScroll.OnEndDrag(e);
                return;
            }
            if (!st.lifted) return;
            UpdateHandInsertMarker(-1);
            st.pointer = e.position;
            st.inPlayZone = !_alchemyMode && !OverAlchemy(st.pointer, st.camera) && PointerInPlayZone(st.pointer);
            if (st.inPlayZone) st.rt.localRotation = Quaternion.identity;
            PlaceHandCardAtPointer(st);

            if (st.regrab)
            {
                if (!st.inPlayZone)
                {
                    // 已打出卡拖回手牌区=统一反悔；ExitAiming 会清理轮盘/高亮并把卡飞回原槽。
                    ExitAiming();
                }
                else if (_deployAimUnit != 0
                    && slot.isUnit
                    && _unitConfig?.GetUnitData((UnitName)slot.unitValue) is { } data
                    && TryPickBoardCm(e.position, out var redeployPoint, out _))
                {
                    // 所有单位卡共用部署瞄准：重新抓卡拖到棋盘即可改落点并提交。
                    var placement = GetDeployPlacement(redeployPoint, data);
                    if (placement == BattleTerrainRules.Placement.Allowed)
                    {
                        _deployFromDrag = true;
                        SubmitDeploymentAt(redeployPoint);
                    }
                    else
                    {
                        ExitAiming();
                        ShowDeploymentToast(DeployPlacementKey(placement));
                    }
                }
                else
                {
                    slot.hover?.Resume();
                }
                return;
            }

            if (OverAlchemy(e.position, st.camera))
            {
                if (!SubmitAlchemy(slot)) FlyHandCardToSlot(slot);
            }
            else if (_alchemyMode) FlyHandCardToSlot(slot);
            else if (st.inPlayZone)
            {
                HandleHandCardPlayed(slot);
                // 建筑拖拽的施工图已经给出落点，无需再点击一次；其它牌沿用原瞄准手势。
                if (_state == HudState.Aiming && _deployAimUnit == slot.unitValue && slot.isUnit
                    && _unitConfig?.GetUnitData((UnitName)slot.unitValue) is { } data)
                {
                    bool projected = TryPickBoardCm(e.position, out var point, out _);
                    var placement = projected ? GetDeployPlacement(point, data) : BattleTerrainRules.Placement.OutsideMap;
                    if (placement == BattleTerrainRules.Placement.Allowed)
                    {
                        _deployFromDrag = true;
                        SubmitDeploymentAt(point);
                    }
                    else
                    {
                        ExitAiming();
                        ShowDeploymentToast(DeployPlacementKey(placement));
                    }
                }
            }
            else DropHandCardIntoHand(st, e.position);
        }

        /// <summary>手牌区内当前插入位：指针（HandContent 局部 x）越过其他卡**基准槽中心**的个数
        /// ——刻意用基准位而非实时位（让位中实时位随动画振荡，DeckSwitchPanel 同纪律）</summary>
        private int ComputeHandInsertIndex(Vector2 screenPos, int fromIndex)
        {
            if (_handContent == null) return fromIndex;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_handContent, screenPos, null, out var local))
                return fromIndex;
            int count = _handCardSlots.Count;
            int k = 0;
            for (int j = 0; j < count; j++)
            {
                if (j == fromIndex) continue;
                if (HandSlotX(j, count) < local.x) k++;
            }
            return k;
        }

        /// <summary>拖拽中指针接近手牌视口左右缘自动滚动（把远处槽位拖进来；DeckSwitchPanel 同款）</summary>
        private void AutoScrollHandWhileDrag(Vector2 screenPos, float dt)
        {
            if (_handScroll == null || !_handScroll.enabled || _handScroll.viewport == null || _handContent == null) return;
            var vp = _handScroll.viewport;
            float range = _handContent.rect.width - vp.rect.width;
            if (range < 0.01f || !RectTransformUtility.ScreenPointToLocalPointInRectangle(vp, screenPos, null, out var local))
                return;
            float margin = Mathf.Min(vp.rect.width * 0.25f,
                手牌拖拽滚动余量 / Mathf.Max(0.01f, Mathf.Abs(vp.lossyScale.x)));
            if (margin <= 0f) return;
            float left = Mathf.Clamp01(1f - (local.x - vp.rect.xMin) / margin);
            float right = Mathf.Clamp01(1f - (vp.rect.xMax - local.x) / margin);
            float scroll = right * right - left * left;
            if (scroll != 0f)
                _handScroll.horizontalNormalizedPosition = Mathf.Clamp01(_handScroll.horizontalNormalizedPosition
                    + scroll * 手牌拖拽滚动速度 * dt / range);
        }

        private void UpdateHandInsertMarker(int index)
        {
            if (index < 0)
            {
                if (_handInsertMarker != null) _handInsertMarker.enabled = false;
                return;
            }
            if (_handInsertMarker == null)
            {
                var go = new GameObject("HandInsertMarker", typeof(RectTransform), typeof(Image));
                _handInsertMarker = go.GetComponent<Image>();
                _handInsertMarker.raycastTarget = false;
                _handInsertMarker.color = Palette.暖金;
                var rt = _handInsertMarker.rectTransform;
                rt.SetParent(_handContent, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
                rt.sizeDelta = new Vector2(9f, 9f);
                rt.localRotation = Quaternion.Euler(0f, 0f, 45f);
            }
            _handInsertMarker.rectTransform.anchoredPosition = new Vector2(HandSlotX(index, _handCardSlots.Count), -手牌行顶距 + 17f);
            _handInsertMarker.enabled = true;
        }

        // ==================== 每帧驱动（LateUpdate 调） ====================

        /// <summary>抓点直接跟随；只给倾角、缩放和反光做缓动。</summary>
        private void UpdateHandCardDrag()
        {
            var st = _handDrag;
            bool wrongMode = st != null && (st.regrab ? _playedHandCard != st.slot || _state != HudState.Aiming : !InDealZoneState);
            if (st != null && (wrongMode || CombatInputBlocked || PointerLost(st.pointerId) || st.rt == null))
            {
                CancelHandCardDrag();
                st = null;
            }
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;
            int insertIndex = -1;
            if (st != null && st.lifted)
            {
                st.inPlayZone = !_alchemyMode && !OverAlchemy(st.pointer, st.camera) && PointerInPlayZone(st.pointer);
                st.block = st.regrab ? HandPlayBlockReason.None : GetHandPlayBlockReason(st.slot);
                if (!st.regrab && !st.inPlayZone && !OverAlchemy(st.pointer, st.camera) && st.slot.instanceId == 0)
                {
                    AutoScrollHandWhileDrag(st.pointer, dt);
                    insertIndex = ComputeHandInsertIndex(st.pointer, st.fromIndex);
                }

                Vector2 velocity = (st.pointer - st.lastPointer) / (dt * Mathf.Max(0.01f, _canvas.scaleFactor));
                st.lastPointer = st.pointer;
                float tiltTarget = Mathf.Clamp(-velocity.x * 拖拽倾斜系数, -拖拽最大倾斜角, 拖拽最大倾斜角);
                st.tilt = Mathf.Lerp(st.tilt, tiltTarget, 1f - Mathf.Exp(-dt * 20f));
                st.rt.localRotation = Quaternion.Euler(0f, 0f, st.tilt);
                bool ready = (st.inPlayZone && st.block == HandPlayBlockReason.None)
                    || (OverAlchemy(st.pointer, st.camera) && CanAlchemize);
                float scale = ready ? 出牌区命中缩放 : 手牌拖拽缩放;
                st.rt.localScale = Vector3.Lerp(st.rt.localScale, st.baseScale * scale, 1f - Mathf.Exp(-dt * 26f));
                PlaceHandCardAtPointer(st);

                var reflection = Vector2.Lerp(new Vector2(0.50f, 0.64f), st.grabUv, 0.55f);
                reflection.x += st.tilt * 0.023f;
                reflection.y += Mathf.Clamp(-velocity.y * 0.0001f, -0.14f, 0.14f);
                st.slot.hover?.SetCarriedSheen(reflection, ready ? 0.94f : 0.57f, dt);
                _handSlotsNeedSettle = true;
            }
            if (_handSlotsNeedSettle) ApplyHandYield(st, insertIndex);
            if (_shopDrag == null) UpdateHandPlayZoneAlpha();
            UpdateHandInsertMarker(insertIndex);
        }

        /// <summary>其他卡让位/回填：insertIndex<0=各回基准槽；否则=按「拖动行插到该位后」重排的槽位趋近。
        /// 位置=槽位公式直算（手牌卡非布局组件驱动，公式即基准——与 RebuildHandCards 同源）</summary>
        private void ApplyHandYield(HandCardDragState st, int insertIndex)
        {
            int count = _handCardSlots.Count;
            float rate = 1f - Mathf.Exp(-Time.unscaledDeltaTime * Mathf.Max(1f, 手牌让位速度));
            _handSlotsNeedSettle = false;
            for (int j = 0; j < count; j++)
            {
                var s = _handCardSlots[j];
                if (s.rt == null || s.rt.parent != _handContent || s.dealing) continue;
                int slotIdx = j;
                if (insertIndex >= 0)
                {
                    int after = j - (j > st.fromIndex ? 1 : 0);     // 先移除拖动行后的序
                    slotIdx = after + (after >= insertIndex ? 1 : 0); // 再在插入位插回后的序
                }
                var target = new Vector2(HandSlotX(slotIdx, count), -手牌行顶距);
                if ((s.rt.anchoredPosition - target).sqrMagnitude > 0.04f)
                {
                    s.rt.anchoredPosition = Vector2.Lerp(s.rt.anchoredPosition, target, rate);
                    _handSlotsNeedSettle = true;
                }
                else if (s.rt.anchoredPosition != target) s.rt.anchoredPosition = target;
            }
        }

        // ==================== 打出条件预检（变暗/红出牌区/松手报原因弹回） ====================

        /// <summary>手牌卡打出条件判定结果</summary>
        private enum HandPlayBlockReason
        {
            None = 0,
            StarChain,        // 建筑前置核心不在场（沿用既有提示键）
            BuildingLimit,     // 同时施工建筑已达 3
            CharacterCooldown, // 该玩家全体角色手牌共享打出 CD
            ConstellationMax,  // 3★+ 同名在场且已满命
            ConstellationUnavailable,
            Mora,              // 摩拉不足（部署价/升命价）
            UnsupportedItem,   // 货币、素材等无效果且非装备的物品；单击时快速炼金
        }

        /// <summary>拖动提示、手牌暗态与松手预检共用；最终合法性仍由战斗结算校验。</summary>
        private HandPlayBlockReason GetHandPlayBlockReason(HandCardSlot slot)
        {
            if (!slot.isUnit)
            {
                var item = _itemConfig?.GetItemData((ItemName)slot.unitValue);
                if (!IsHandEquipment(item) && item?.HasEffects != true) return HandPlayBlockReason.UnsupportedItem;
                // 建筑产卡（Produced）是待购卡：单击先购买，物品/装备按星级摩拉价值预检。
                if (slot.source == (int)HandCardSource.Produced)
                {
                    int due = new CardId(CardType.Item, slot.unitValue).PurchaseCostOf(_unitConfig, _itemConfig);
                    if (MyMora < due) return HandPlayBlockReason.Mora;
                }
                return HandPlayBlockReason.None;
            }
            var data = _unitConfig != null ? _unitConfig.GetUnitData((UnitName)slot.unitValue) : null;
            if (data == null) return HandPlayBlockReason.None;
            var sim = _session?.Sim;
            if (sim == null) return HandPlayBlockReason.None;
            if (data.unitType == UnitType.Building)
            {
                if (!DeployUnitExecutor.PassesBuildingStarGate(sim, _myPlayerId, data)) return HandPlayBlockReason.StarChain;
                if (!DeployUnitExecutor.PassesBuildingLimit(sim, _myPlayerId, data)) return HandPlayBlockReason.BuildingLimit;
            }
            else if (data.IsCharacter && sim.IsCharacterCardCoolingDown(_myPlayerId))
                return HandPlayBlockReason.CharacterCooldown;
            if (FindUpgradeTarget(data) is { } target)
            {
                if (target.ConstellationLevel >= UnitConfig.MaxConstellation)
                    return HandPlayBlockReason.ConstellationMax;
                if (ConstellationRules.NextOptions(target) == null)
                    return HandPlayBlockReason.ConstellationUnavailable;
            }
            else if (data.GetConstellationOptions(0) == null) return HandPlayBlockReason.ConstellationUnavailable;
            int cost = slot.source == (int)HandCardSource.PurchasedFreeDeploy ? 0 : data.GetEffectiveDeployCost();
            if (MyMora < cost)
                return HandPlayBlockReason.Mora;
            return HandPlayBlockReason.None;
        }

        private static bool IsHandEquipment(ItemConfig.ItemData item) => item != null
            && (item.subType == ItemSubType.Weapon || item.subType == ItemSubType.Accessory);

        /// <summary>打出拦截原因→toast 键（Battle_PurchaseNoMora「摩拉不足」=通用文案复用购买键，
        /// 键名内部 Rule 先例；其余三键既有）</summary>
        private static string HandPlayBlockToastKey(HandPlayBlockReason reason)
        {
            switch (reason)
            {
                case HandPlayBlockReason.StarChain: return "Battle_TechRequired";
                case HandPlayBlockReason.BuildingLimit: return "Battle_BuildingLimit";
                case HandPlayBlockReason.CharacterCooldown: return "Battle_SkillOnCooldown";
                case HandPlayBlockReason.ConstellationMax: return "Battle_ConstellationMax";
                case HandPlayBlockReason.ConstellationUnavailable: return "Battle_ConstellationUnavailable";
                default: return "Battle_PurchaseNoMora";
            }
        }

        /// <summary>手牌打出条件变暗刷新（RebuildHandCards 尾+资源刷新链两路触发；只写 CanvasGroup.alpha
        /// 零布局扰动）：判定单源 GetHandPlayBlockReason——与拖动红出牌区/松手报原因同口径；
        /// 打出悬浮卡/拖拽中的卡同表评估（打出态本就通过预检恒亮）</summary>
        private void RefreshHandCardPlayStates()
        {
            foreach (var s in _handCardSlots)
            {
                if (s == null || s.rt == null || s.dealing) continue;
                var reason = GetHandPlayBlockReason(s);
                // 角色 CD 由竖向遮罩表达，不叠加整卡透明度，避免双层变暗。
                s.group.alpha = s.isUnit && reason != HandPlayBlockReason.None
                    && reason != HandPlayBlockReason.CharacterCooldown ? 出牌不可用卡暗度 : 1f;
            }
        }

        // ==================== 落位 / 打出 / 反悔 ====================

        /// <summary>手牌区内松手=插到当前位置（智能让位的终点）：更新显示序（槽列表+缓存）+飞回槽位收口</summary>
        private void DropHandCardIntoHand(HandCardDragState st, Vector2 screenPos)
        {
            int k = st.slot.instanceId == 0 ? ComputeHandInsertIndex(screenPos, st.fromIndex) : st.fromIndex;
            if (k != st.fromIndex)
            {
                _handCardSlots.RemoveAt(st.fromIndex);
                _handCardSlots.Insert(k, st.slot);
                WriteBackHandDisplayOrder();
                UiSfx.Play(UiSfxKind.ClickSoft, 0.32f);
            }
            _handSlotsNeedSettle = true;
            FlyHandCardToSlot(st.slot);
        }

        /// <summary>放手先重验可用性，再进入原有部署、升命、物品或装备流程。</summary>
        private void HandleHandCardPlayed(HandCardSlot slot)
        {
            if (slot == null || slot.rt == null) return;
            if (CombatInputBlocked || !InDealZoneState || _pendingCardRequest != 0)
            {
                FlyHandCardToSlot(slot);
                return;
            }
            // 行动卡（协奏/路线/跟随/攻防）有独立瞄准与提交语义，不能进入普通单位/物品预检。
            if (slot.source == (int)HandCardSource.Action)
            {
                EnterActionCardTargetAim(slot);
                return;
            }
            if (slot.source == (int)HandCardSource.Constellation)
            {
                if (!SubmitSpecialHandCard(slot, ActionType.PlayActionCard))
                {
                    ShowBattleToast("Battle_DeckActionRejected");
                    FlyHandCardToSlot(slot);
                }
                return;
            }
            var block = GetHandPlayBlockReason(slot);
            if (block != HandPlayBlockReason.None)
            {
                if (block == HandPlayBlockReason.UnsupportedItem) SetTip("Battle_TipItemCardPending");
                else ShowBattleToast(HandPlayBlockToastKey(block));
                UiSfx.Play(UiSfxKind.ClickHeavy, 0.34f);
                FlyHandCardToSlot(slot);
                return;
            }
            if (slot.isUnit)
            {
                TryDeployOrUpgrade(slot.unitValue, slot);
                return;
            }
            SetPlayedHandCard(slot);
            if (IsHandEquipment(_itemConfig?.GetItemData((ItemName)slot.unitValue)))
                EnterEquipAim(slot.unitValue, slot.durability, slot.source);
            else EnterItemUseAim(slot.unitValue, slot.source);
        }

        /// <summary>返回正在移动的槽位；在途卡不拦截棋盘或下一张牌的点击。</summary>
        private void FlyHandCardToSlot(HandCardSlot slot)
        {
            if (slot == null || slot.rt == null || _handContent == null) return;
            if (_handDrag?.slot == slot) CancelHandCardDrag();
            if (_playedHandCard == slot) _playedHandCard = null;
            StopHandReturn();
            if (!isActiveAndEnabled) { SnapHandCardToSlot(slot); return; }
            slot.hover?.Suspend(keepSheen: true);
            slot.group.blocksRaycasts = false;
            _handFlySlot = slot;
            _handFlyRoutine = StartCoroutine(FlyHandCardRoutine(slot));
        }

        private IEnumerator FlyHandCardRoutine(HandCardSlot slot)
        {
            var rt = slot.rt;
            Vector3 fromPos = rt.position;
            Vector3 fromScale = rt.localScale;
            Quaternion fromRot = rt.localRotation;
            var startDestination = HandSlotWorld(rt, _handCardSlots.IndexOf(slot));
            float canvasScale = Mathf.Max(0.01f, _canvas.scaleFactor);
            float travel = Vector3.Distance(fromPos, startDestination) / canvasScale;
            float duration = Mathf.Max(0.05f, 手牌回槽时长 * Mathf.Lerp(0.64f, 1.22f, Mathf.Clamp01(travel / 520f)));
            float arc = Mathf.Min(travel * 0.08f, 28f) * canvasScale;
            for (float t = 0f; t < duration && rt != null && _handContent != null;)
            {
                float x = Mathf.Clamp01(t / duration);
                float ease = 1f - (1f - x) * (1f - x) * (1f - x);
                rt.position = Vector3.Lerp(fromPos, HandSlotWorld(rt, _handCardSlots.IndexOf(slot)), ease)
                    + Vector3.up * (arc * Mathf.Sin(ease * Mathf.PI));
                rt.localScale = Vector3.Lerp(fromScale, HandScaleInParent(slot, rt.parent), ease);
                rt.localRotation = Quaternion.Slerp(fromRot, Quaternion.identity, ease);
                slot.hover?.SetCarriedSheen(new Vector2(0.5f, 0.62f), (1f - ease) * 0.40f, Time.unscaledDeltaTime);
                yield return null;
                t += Time.unscaledDeltaTime;
            }

            _handFlyRoutine = null;
            _handFlySlot = null;
            SnapHandCardToSlot(slot);
        }

        private Vector3 HandSlotWorld(RectTransform rt, int index)
            => _handContent.TransformPoint(CalcHandCardAnchorRefLocal(rt) + new Vector2(HandSlotX(index, _handCardSlots.Count), -手牌行顶距));

        private Vector3 HandScaleInParent(HandCardSlot slot, Transform parent)
        {
            var scale = Vector3.Scale(_handContent.lossyScale, slot.baseScale);
            var parentScale = parent.lossyScale;
            return new Vector3(scale.x / parentScale.x, scale.y / parentScale.y, scale.z / parentScale.z);
        }

        private void SnapHandCardToSlot(HandCardSlot slot)
        {
            if (slot == null || slot.rt == null || _handContent == null) return;
            int idx = _handCardSlots.IndexOf(slot);
            if (idx < 0) return;
            slot.rt.SetParent(_handContent, false);
            slot.rt.anchoredPosition3D = new Vector3(HandSlotX(idx, _handCardSlots.Count), -手牌行顶距, 0f);
            slot.rt.localScale = slot.baseScale;
            slot.rt.localRotation = Quaternion.identity;
            slot.rt.SetSiblingIndex(idx);
            slot.group.blocksRaycasts = true;
            slot.group.alpha = slot.isUnit && GetHandPlayBlockReason(slot) != HandPlayBlockReason.None ? 出牌不可用卡暗度 : 1f;
            slot.hover?.Resume();
        }

        private void StopHandReturn()
        {
            if (_handFlyRoutine == null) return;
            StopCoroutine(_handFlyRoutine);
            var interrupted = _handFlySlot;
            _handFlyRoutine = null;
            _handFlySlot = null;
            SnapHandCardToSlot(interrupted);
        }

        /// <summary>wrapper anchor 参考点在 HandContent 局部空间的位置（局部空间以 pivot 为原点，
        /// 与 anchoredPosition 同基准——DeckSwitchPanel CalcAnchorRefLocal 同法）</summary>
        private Vector2 CalcHandCardAnchorRefLocal(RectTransform wrapperRt)
        {
            Rect parent = _handContent.rect;
            Vector2 aMin = new Vector2(
                Mathf.Lerp(parent.xMin, parent.xMax, wrapperRt.anchorMin.x),
                Mathf.Lerp(parent.yMin, parent.yMax, wrapperRt.anchorMin.y));
            Vector2 aMax = new Vector2(
                Mathf.Lerp(parent.xMin, parent.xMax, wrapperRt.anchorMax.x),
                Mathf.Lerp(parent.yMin, parent.yMax, wrapperRt.anchorMax.y));
            return (aMin + aMax) * 0.5f;
        }

        // ==================== 打出态登记 / 收口 ====================

        /// <summary>打出态登记（TryDeployOrUpgrade 部署分支调）：卡悬浮在松手位，部署瞄准期随取随拖</summary>
        private void SetPlayedHandCard(HandCardSlot slot)
        {
            _playedHandCard = slot;
            slot.hover?.Resume(); // 灵动悬停恢复驱动——悬浮卡在瞄准期仍可悬停倾斜+光泽（指针多半仍在卡上）
            UiSfx.Play(UiSfxKind.ClickDing, 0.42f);
        }

        /// <summary>多张命座先选卡；单张自动选中。首次出战还须选落点。</summary>
        private void EnterCardDeployment(UnitConfig.UnitData data, Unit target, HandCardSlot slot)
        {
            if (data == null) { FlyHandCardToSlot(slot); return; }
            ReturnToMainWorldForAim(); // 地脉视角=纯观察（决策九十一）：打出升命待确认自动切回主世界
            if (_playedHandCard != slot) SetPlayedHandCard(slot);
            _deployAimUnit = (int)data.unitName;
            _state = HudState.Aiming;
            _aimDef = null;
            _pendingAimCell = null;
            _pendingAimCm = null;
            ClosePopup();
            CloseHandCardDetail();
            _aimCells.Clear();
            _aimRecommendedCells.Clear();
            ClearHighlights();
            if (_session?.Sim?.DeckRotationEnabled == true)
            {
                _constellationSelection = null;
                HideConstellationOptions(immediate: true);
                if (target != null)
                {
                    _deployAimUnit = 0;
                    var action = new ActionData
                    {
                        playerId = _myPlayerId,
                        actionType = ActionType.DeployUnit,
                        deployUnitName = (int)data.unitName,
                        targetUnitId = target.GetUnitComponent<UnitIdentity>()?.UnitID,
                        constellationLevel = target.ConstellationLevel + 1,
                        deployCardSource = slot.source,
                        constellationChoice = 0,
                    };
                    SubmitDealtCardAction(action, slot);
                    ExitAiming();
                    return;
                }
                _deployAimUnit = (int)data.unitName;
                ApplyStateVisibility();
                return;
            }
            if (!TrySetConstellationSelection(data, target))
            {
                ExitAiming();
                return;
            }
            ApplyStateVisibility();
        }

        /// <summary>升命待确认=确认上交（OnConfirmButtonClicked 调）：消费当前确认并 ExitAiming
        /// 统一收口态机——打出卡随收口飞回手牌槽（**卡不消耗**，「不应该把我的卡销毁」）</summary>
        private void SubmitPlayedUpgrade()
        {
            var data = _unitConfig?.GetUnitData((UnitName)_deployAimUnit);
            var target = FindUpgradeTarget(data);
            var source = (HandCardSource)(_playedHandCard?.source ?? (int)HandCardSource.Unspecified);
            if (!_constellationSelection.TryBuildAction(target, _myPlayerId, out var action, source))
            {
                ExitAiming();
                return;
            }
            int cost = source == HandCardSource.PurchasedFreeDeploy ? 0 : data.GetEffectiveDeployCost();
            if (_session.Sim.GetMora(_myPlayerId) < cost)
            {
                ShowBattleToast("Battle_PurchaseNoMora");
                return;
            }
            if (!SubmitDealtCardAction(action, _playedHandCard)) return;
            GICLog.Info($"[BattleHud] {_myPlayerId} 上交：升命 {(UnitName)action.deployUnitName}");
            ExitAiming(); // 打出卡飞回手牌槽（卡不消耗）
            SetTip("Battle_TipSubmitted");
        }

        /// <summary>中断不会打出卡；重新抓取被中断时保留原来的瞄准会话。</summary>
        private void CancelHandCardDrag()
        {
            var st = _handDrag;
            if (st == null) return;
            _handDrag = null;
            st.eventData.eligibleForClick = false;
            if (st.forwardedToScroll && _handScroll != null)
            {
                _handScroll.OnEndDrag(st.eventData);
                _handScroll.StopMovement();
            }
            if (!st.lifted || st.rt == null) return;
            UpdateHandInsertMarker(-1);
            _handSlotsNeedSettle = true;
            if (!st.regrab) SnapHandCardToSlot(st.slot);
            else
            {
                st.rt.localRotation = Quaternion.identity;
                PlaceHandCardAtPointer(st);
                st.slot.hover?.Resume();
            }
        }

        /// <summary>rebuild 前收口（RebuildHandCards 顶部调——重建即将销毁全部 wrapper）：
        /// 拖拽中断；回槽飞行中止（wrapper 仍在按钮列表，重建循环随销——引用清空防悬空）；打出态引用清空；
        /// 详情面板收起（wrapper 随重建销毁，源槽引用即悬空——展示内容随收口防陈旧）</summary>
        private void SettleHandCardsOnRebuild()
        {
            CancelHandCardDrag();
            if (_constellationSelection != null || _itemUseAimItem != 0 || _equipAimItem != 0 || _playedHandCard?.source == (int)HandCardSource.Action) ExitAiming();
            StopHandReturn();
            UpdateHandInsertMarker(-1);
            _handSlotsNeedSettle = false;
            CloseHandCardDetail();
            _playedHandCard = null; // 打出悬浮卡随重建销毁（仅相位流转语境会出现，销毁即视觉收场）
        }
    }
}
