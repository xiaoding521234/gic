using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Localization;
using GIC.Framework;
using GIC.Data;
using GIC.Tool;
using GIC.UI;

namespace GIC.Battle
{
    /// <summary>
    /// BattleHud prefab 接线分件（2026-09-22 全项目统一批次：程序化构建退役为 prefab 装配）。
    /// 结构真源 = Resources/Prefabs/Battle/BattleHud.prefab（一次性迁移工具 BattleHudPrefabMigration
    /// 从旧 Build* 烘焙，零视觉漂移；改结构/摆位/字体/尺寸在编辑器里做——本分件与 TopBar/Layout
    /// 分件只做运行时寻址+接线+Palette 活色）。节点契约：画布下 Slots/{key}（槽内首子级=控件本体）、
    /// 控件名沿用旧构建命名（TurnPhaseText/HandZone/CancelButton…）。
    /// 动态件仍为运行时建：选中标记（世界层材质不可入库）、队列槽重建、伤害数字等。
    /// </summary>
    public partial class BattleHud
    {
        private void ResolveHudReferences()
        {
            _canvas = GetComponentInChildren<Canvas>();
            if (_canvas == null)
            {
                GICLog.Error("[BattleHud] prefab 缺 Canvas，HUD 不可用");
                return;
            }
            var scaler = _canvas.GetComponent<CanvasScaler>();
            _refSize = scaler != null ? scaler.referenceResolution : new Vector2(2560f, 1440f);

            _highlightRoot = transform.Find("AimHighlightRoot");
            if (_highlightRoot == null) GICLog.Warn("[BattleHud] prefab 缺 AimHighlightRoot（世界层高亮根）");

            ResolveLayoutSlots();  // Layout 分件：15 槽寻址+编辑态附件+默认 UV 捕获（先建槽表，后续寻址全依赖它）
            ResolveTopBar();       // TopBar 分件：时钟/队列/双方信息块/设置钮（回合中枢/倒计时已随回合机退役）
            ResolveSkillButtons(); // 技能盘四键（SkillIconView/点击转发/名称条）
            ResolveMoveStickHitArea();
            ResolveMiscWidgets();   // 手牌/提示/取消/布局入口/编辑工具栏
            ResolveQuickPanel();   // 快捷面板（QuickPanel 分件：滚动壳寻址+底板活色，2026-10-06）
            ResolvePassivePanel(); // 被动技能盘（PassivePanel 分件：槽寻址，图标运行时建，2026-10-07）
            ResolveSkillPopup();   // 技能详情面板（prefab 嵌套实例接线）

            // 初始 = 手牌态（件显隐统一走 ApplyStateVisibility；方案应用在 Bind 尾按存档激活槽执行）
            ApplyStateVisibility();
            SetTip("Battle_TipSelect");
        }

        /// <summary>主动技能键接线：prefab 槽内 Skill 嵌套实例寻址。
        /// 加技能键=BattleHud.prefab 加槽节点（内放 Skill.prefab 实例+Name 标签）+ 此表加一行。</summary>
        private void ResolveSkillButtons()
        {
            var retiredEnso = _slotsRoot?.Find("enso");
            if (retiredEnso != null) retiredEnso.gameObject.SetActive(false);
            var table = new (string key, SkillType type)[]
            {
                ("burst", SkillType.Burst),
                ("skill", SkillType.Normal),
                ("move", SkillType.Move),
            };
            foreach (var row in table)
            {
                if (!_layoutByKey.TryGetValue(row.key, out var def))
                {
                    GICLog.Warn($"[BattleHud] 布局槽缺失：{row.key}");
                    continue;
                }
                var view = def.content.GetComponent<SkillIconView>();
                if (view == null)
                {
                    GICLog.Warn($"[BattleHud] 槽 {row.key} 控件缺 SkillIconView");
                    continue;
                }

                var buttonDef = new SkillButtonDef { key = row.key, type = row.type, rect = def.content, view = view };
                // 点击直连（Toggle→SelectButton 改版 2026-09-27）：onClick 含 Button.Press 置灰门，
                // 旧 SkillClickForwarder（Toggle 无 onClick、IPointerClickHandler 绕行件）退役删除
                var captured = buttonDef; // 闭包捕获（点击+拖拽共用）
                var selectButton = view.selectButton != null ? view.selectButton : def.content.GetComponent<SelectButton>();
                buttonDef.button = selectButton;
                if (selectButton != null)
                {
                    selectButton.onClick.AddListener(() =>
                    {
                        if (captured.gesture?.SuppressClick != true) OnSkillButtonClicked(captured);
                    });
                    // 资源不足整键变暗（2026-10-04 拍板「不止图标，包括底面，圆环」）由 SkillIconView.SetConditionDimmed
                    // 三图统一接管——UGUI disabled tint 只染 targetGraphic（Icon）单图，置恒等白防 Icon 被双重压暗；
                    // hover/pressed 染色不受影响（仅 disabled 态失效，战斗键置灰语义已由置暗链承担）
                    var colors = selectButton.colors;
                    colors.disabledColor = Color.white;
                    selectButton.colors = colors;
                }
                else
                {
                    GICLog.Warn($"[BattleHud] 槽 {row.key} 控件缺 SelectButton，技能键不可点击");
                }
                // 同一触点的点按、长按和拖动互斥。
                var dragForwarder = def.content.GetComponent<SkillDragForwarder>();
                if (dragForwarder == null)
                    dragForwarder = def.content.gameObject.AddComponent<SkillDragForwarder>();
                dragForwarder.onBeginDrag = e => OnSkillButtonDragBegin(captured, e);
                dragForwarder.onDrag = e => OnSkillButtonDrag(captured, e);
                dragForwarder.onEndDrag = e => OnSkillButtonDragEnd(captured, e);
                dragForwarder.onLongPress = () => OnSkillButtonLongPressed(captured);
                dragForwarder.canBeginPress = () => _keyboardSkillDef == null;
                buttonDef.gesture = dragForwarder;
                buttonDef.nameText = def.content.Find("Name")?.GetComponent<TextCombiner>();
                _skillButtons.Add(buttonDef);
                if (buttonDef.IsMove) _moveDef = buttonDef;
            }
        }

        /// <summary>手牌/提示/取消 + 布局编辑入口与工具栏（Layout 分件）寻址接线</summary>
        private void ResolveMiscWidgets()
        {
            if (_layoutByKey.TryGetValue("hand", out var hand))
            {
                _handZone = hand.content;
                _handTextCombiner = _handZone.Find("HandText")?.GetComponent<TextCombiner>();
                RecolorText(_handTextCombiner, Palette.文字米白);

                // 手牌滚动壳寻址（2026-09-23 审查 R1：HandCards→HandScroll→HandViewport→HandContent 四层
                // 结构真源=BattleHud.prefab 的 hand 槽内——pivot/锚点/Elastic/敏感度 30 全在编辑器调，
                // 代码只寻址+建卡条目，勿再程序化建壳）
                var shell = _handZone.Find("HandCards");
                if (shell == null)
                {
                    GICLog.Warn("[BattleHud] prefab 缺手牌滚动壳（Slots/hand 内 HandCards），手牌不显示");
                }
                else
                {
                    _handScroll = shell.Find("HandScroll")?.GetComponent<UnityEngine.UI.ScrollRect>();
                    _handContent = shell.Find("HandScroll/HandViewport/HandContent") as RectTransform;
                    _handCardsRect = shell as RectTransform; // 手牌下沉热区的被移动体（2026-09-26）
                    if (_handScroll == null || _handContent == null)
                        GICLog.Warn("[BattleHud] 手牌滚动壳不完整（需 HandScroll(ScrollRect)/HandViewport(RectMask2D)/HandContent）");
                }
            }
            else GICLog.Warn("[BattleHud] 布局槽缺失：hand");

            if (_layoutByKey.TryGetValue("tip", out var tip))
            {
                _tipText = tip.content.Find("TipText")?.GetComponent<TMP_Text>();
                _tipCombiner = _tipText != null ? _tipText.GetComponent<TextCombiner>() : null;
                if (_tipText != null) _tipText.color = Palette.暖金;
            }
            else GICLog.Warn("[BattleHud] 布局槽缺失：tip");

            if (_layoutByKey.TryGetValue("cancel", out var cancel))
            {
                _cancelButton = cancel.content;
                var image = _cancelButton.GetComponent<Image>();
                if (image != null)
                    image.color = new Color(Palette.敌方主色.r, Palette.敌方主色.g, Palette.敌方主色.b, 0.35f);
                var button = _cancelButton.GetComponent<Button>();
                if (button != null) button.onClick.AddListener(OnCancelButtonClicked);
            }
            else GICLog.Warn("[BattleHud] 布局槽缺失：cancel");

            // 完成选择按钮（2026-09-26：顶部阶段级按钮，prefab 烘焙=祈愿 Marketplace 同款样式；
            // 标签本地化=运行时 AddEntry（同技能 Name 标签模式），prefab 烘焙文本仅兜底预览）
            if (_layoutByKey.TryGetValue("confirm", out var confirm))
            {
                _confirmButton = confirm.content.GetComponent<Button>();
                if (_confirmButton != null)
                    _confirmButton.onClick.AddListener(OnConfirmButtonClicked);
                else GICLog.Warn("[BattleHud] confirm 槽控件缺 Button，完成选择不可用");
                var label = confirm.content.Find("Text (TMP)")?.GetComponent<TextCombiner>();
                if (label != null)
                {
                    label.ClearAllEntries();
                    label.AddEntry(new LocalizedString("UIText", "Battle_ConfirmSelect"));
                }
                else GICLog.Warn("[BattleHud] confirm 槽缺 Text (TMP) 标签（TextCombiner）");
            }
            else GICLog.Warn("[BattleHud] 布局槽缺失：confirm");

            BuildDeckHud();
            ResolveLayoutEntryButton(); // Layout 分件
            ResolveLayoutToolbar();     // Layout 分件
        }

        /// <summary>技能详情面板接线（prefab 内嵌套实例；点锚化落位已烘焙，读回显式重定一次滑入目标防漂移）</summary>
        private void ResolveSkillPopup()
        {
            var popup = _canvas.transform.Find("BattleSkillDetail");
            _skillDetailView = popup != null ? popup.GetComponent<SkillDetailView>() : null;
            if (_skillDetailView == null)
            {
                GICLog.Warn("[BattleHud] prefab 缺技能详情面板（BattleSkillDetail），技能详情不可用");
                return;
            }

            // 点外自动关闭让位：与按钮点击同帧竞态（docs/14 §64b）——战斗的点外收面板由 OnBoardTap 承接
            _skillDetailView.点外关闭 = false;

            // 关联面板开面板回调（2026-10-10 关联面板半遮主面板修复）：link 命中即把关联面板
            // 贴到技能面板左/右不重叠、出画布夹回——烘焙位只是兜底，战斗内实际位由该回调每次重摆
            _skillDetailView.onRelatedPanelOpening = PositionRelatedPanelBesideSkillPanel;

            // 面板打开回调（2026-10-10 追拍「和背包里一样可以点击」）：卡牌详情内点技能图标开的
            // 详情面板须抬升到卡详情之上（卡详情=运行时实例挂画布最顶、烘焙面板默认在其下）
            _skillDetailView.onPanelOpened = OnSkillPopupOpened;

            var rect = _skillDetailView.skillDetailPanel.GetComponent<RectTransform>();
            _skillPopupDockedPos = rect.anchoredPosition; // 烘焙停泊位（右侧）：非摆位开面板的确定性落点
            _skillDetailView.RepositionPanel(rect.anchoredPosition);
            if (_skillDetailView.relatedPanel != null)
            {
                var relatedRect = _skillDetailView.relatedPanel.GetComponent<RectTransform>();
                _skillDetailView.RepositionRelatedPanel(relatedRect.anchoredPosition);
            }
        }

        // ==================== 运行时 UI 基础件（Palette 活色染色；2026-09-29 攻速队列退役批：
        // 程序化建件/挂件助手 MakeText/SetRect/AttachCombiner 全部随队列删除——新 UI 一律 prefab 化） ====================

        /// <summary>Palette 活色：TextCombiner 的 TMP 同步染色（烘焙色仅兜底，改资产随下局生效）</summary>
        private static void RecolorText(TextCombiner combiner, Color color)
        {
            if (combiner?.textComponent != null) combiner.textComponent.color = color;
        }

        /// <summary>在技能键上识别长按及拖动，短按继续走原生 Button。</summary>
        private class SkillDragForwarder : MonoBehaviour,
            IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
        {
            public Action<PointerEventData> onBeginDrag;
            public Action<PointerEventData> onDrag;
            public Action<PointerEventData> onEndDrag;
            public Action onLongPress;
            public Func<bool> canBeginPress;
            private const float HoldSeconds = 1f;
            private PointerEventData _press;
            private float _pressedAt;
            private bool _consumed;
            private int _suppressedFrame = -1;
            public bool SuppressClick => (_consumed && _press != null) || _suppressedFrame == Time.frameCount;

            public void OnPointerDown(PointerEventData eventData)
            {
                if (eventData.button != PointerEventData.InputButton.Left) return;
                if (_press != null || canBeginPress?.Invoke() == false)
                {
                    eventData.eligibleForClick = false;
                    return;
                }
                _press = eventData;
                _pressedAt = Time.unscaledTime;
                _consumed = false;
            }

            public void OnPointerUp(PointerEventData eventData)
            {
                if (_press?.pointerId != eventData.pointerId) return;
                // Release and the one-second boundary can arrive in the same frame, before Update.
                TryLongPress();
                if (_consumed) Suppress(eventData);
                _press = null;
            }

            public void OnPointerExit(PointerEventData eventData)
            {
                if (_press?.pointerId == eventData.pointerId) _press.eligibleForClick = false;
            }

            private void Update()
            {
                if (_press == null) return;
                if (!Application.isFocused || PointerLost(_press.pointerId)) CancelPress();
                else TryLongPress();
            }

            private void TryLongPress()
            {
                if (_press == null || _consumed || !_press.eligibleForClick || _press.dragging
                    || Time.unscaledTime - _pressedAt < HoldSeconds) return;
                _consumed = true;
                Suppress(_press);
                onLongPress?.Invoke();
            }

            private void Suppress(PointerEventData eventData)
            {
                eventData.eligibleForClick = false;
                _suppressedFrame = Time.frameCount;
            }

            public void CancelPress()
            {
                if (_press != null) Suppress(_press);
                _press = null;
            }

            private void OnDisable() => CancelPress();

            public void OnBeginDrag(PointerEventData eventData)
            {
                eventData.eligibleForClick = false;
                if (_press?.pointerId != eventData.pointerId || _consumed) return;
                _press = null;
                onBeginDrag?.Invoke(eventData);
            }

            public void OnDrag(PointerEventData eventData) => onDrag?.Invoke(eventData);
            public void OnEndDrag(PointerEventData eventData) => onEndDrag?.Invoke(eventData);
        }
    }
}
