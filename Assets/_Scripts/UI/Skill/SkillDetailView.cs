using System.Collections;
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;
using GIC.Framework;
using GIC.Battle;
using GIC.Data;
using GIC.Tool;
namespace GIC.UI
{


    public class SkillDetailView : MonoBehaviour
    {
        public GameObject skillDetailPanel;
        public TextCombiner skillType;
        public SkillIconView skillIconView;
        public TextCombiner skillName;

        public GameObject content;
        public TextCombiner skillDescription;
        public GameObject paramPrefab;

        [Header("关联面板")]
        public GameObject relatedPanel;
        public GameObject cardModeContainer;
        [Tooltip("没有背包跳转入口时使用的只读卡牌详情")]
        public CardDetailView cardDetailView;
        public GameObject ruleModeContainer;
        public TextCombiner relatedName;
        public TextCombiner relatedDescription;
        [Tooltip("关联面板标题：Buff=效果、Concept/其它=诅咒")]
        public TextMeshProUGUI 关联标题;

        [Header("动画")]
        [SerializeField] private float slideDuration = 0.15f;
        [SerializeField] private AnimationCurve slideCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);
        [SerializeField] private float slideOffset = 80f;

        private SkillConfig.SkillData skillData;
        private SkillIconView sourceSkillIconView;
        private ConstellationDetailView _constellationDetail;
        private SkillConfig.SkillData _relatedSource;
        private UnitConfig.UnitData _battleUnit;
        private string _battleUnitId;
        private int _battleLevel;
        private int[] _battleChoices;
        private bool _showBaselineHint;
        internal bool IsConstellationOpen => _constellationDetail != null && _constellationDetail.IsOpen;
        internal bool IsOpen => IsConstellationOpen || (skillDetailPanel != null && skillDetailPanel.activeInHierarchy);

        private RectTransform panelRect;
        private Vector2 panelTargetPosition;
        private Coroutine slideCoroutine;

        private RectTransform relatedPanelRect;
        private Vector2 relatedPanelTargetPosition;
        private Coroutine relatedSlideCoroutine;
        private Image relatedBackdrop;
        private Camera uiCamera;

        [Tooltip("面板外按下自动关闭（默认开）。跨场景复用方（如战斗 HUD）应关闭：点外关闭与按钮点击同帧竞态——按下帧关面板会抢跑抬起帧才派发的 PointerClick，让「再点同键进瞄准」永远走重开分支（docs/14 §64b）；战斗的点外收面板由 BattleHud.OnBoardTap 承接")]
        public bool 点外关闭 = true;

        /// <summary>关联面板即将滑入的宿主回调（SetActive 之后、滑入协程之前调用——宿主在此
        /// RepositionRelatedPanel 重摆即可同步滑入目标；战斗 HUD 用它把关联面板贴技能面板旁
        /// 并夹画布，2026-10-10 关联面板半遮主面板修复；背包等固定摆位宿主不订阅恒走烘焙位）</summary>
        public Action onRelatedPanelOpening;

        /// <summary>普通技能侧栏打开的宿主回调：战斗 HUD 用它在
        /// 「卡牌详情内点技能图标」场景把面板抬到卡详情之上（卡详情=运行时实例挂画布最顶、烘焙的
        /// BattleSkillDetail 默认在其下，不抬升会被盖住，2026-10-10 追拍「和背包里一样可以点击」）；
        /// 背包等固定摆位宿主不订阅零回归</summary>
        public Action onPanelOpened;
        internal Action<CardId> NavigateToBackpackCard { get; set; }

        private void Awake()
        {
            if (skillDetailPanel != null)
            {
                panelRect = skillDetailPanel.GetComponent<RectTransform>();
                if (panelRect != null)
                    panelTargetPosition = panelRect.anchoredPosition;
            }

            CacheRelatedPanel();
            var canvas = GetComponentInParent<Canvas>();
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                uiCamera = canvas.worldCamera;
        }

        void Update()
        {
            if (IsConstellationOpen || !skillDetailPanel.activeSelf) return;

            if (Input.GetMouseButtonDown(0))
            {
                if (NavigateToBackpackCard == null)
                {
                    // 战斗侧栏保留原本的按下判定，不卡住技能键和棋盘的点击链。
                    string link = GetPressedLink(skillDescription);
                    if (link != null)
                    {
                        OnLinkClicked(link);
                        return;
                    }

                    if (relatedPanel.activeSelf && ruleModeContainer.activeSelf)
                    {
                        link = GetPressedLink(relatedDescription);
                        if (link != null)
                        {
                            OpenLink(link, _relatedSource);
                            return;
                        }
                    }
                }

                bool isClickOnSourceIcon = IsPointerOverRect(sourceSkillIconView != null ? sourceSkillIconView.gameObject : null);

                if (isClickOnSourceIcon)
                {
                    ClosePanel();
                    sourceSkillIconView.OnReselect();
                    return;
                }

                if (点外关闭 && !IsPointerOverRect(skillDetailPanel) && !IsPointerOverRect(relatedPanel))
                {
                    ClosePanel();
                    // 源图标可空（战斗 HUD 从 MOBA 技能按钮打开，非 SkillIconView；2026-09-18 NRE 修复）
                    sourceSkillIconView?.SetSelected(false);
                }
            }
        }

        private string GetPressedLink(TextCombiner description)
        {
            if (description == null) return null;
            return SkillLinkClick.FindLink(description.GetComponent<TextMeshProUGUI>(), Input.mousePosition, uiCamera);
        }

        private void OnLinkClicked(string linkId) => OpenLink(linkId, skillData);

        private void OpenLink(string linkId, SkillConfig.SkillData source)
        {
            var (type, id) = LinkParser.Parse(linkId);
            if (string.IsNullOrWhiteSpace(id)) return;

            switch (type)
            {
                case "Unit":
                    if (Enum.TryParse<UnitName>(id, out var unitName) && Enum.IsDefined(typeof(UnitName), unitName))
                        OpenCardLink(new CardId(unitName));
                    break;
                case "Item":
                    if (Enum.TryParse<ItemName>(id, out var itemName) && Enum.IsDefined(typeof(ItemName), itemName))
                        OpenCardLink(new CardId(itemName));
                    break;
                case "Concept":
                default:
                    ShowRuleMode(id, type, source);
                    break;
            }
        }

        private void OpenCardLink(CardId cardId)
        {
            if (CardConfigResolver.Instance?.Resolve(cardId)?.GetNameEntry() == null) return;
            if (NavigateToBackpackCard != null)
            {
                NavigateToBackpackCard(cardId);
                return;
            }

            ShowCardMode(cardId);
        }

        private void ShowCardMode(CardId cardId)
        {
            if (cardModeContainer == null || cardDetailView == null) return;
            PrepareConstellationRelated();
            ruleModeContainer.SetActive(false);
            cardModeContainer.SetActive(true);
            SetRelatedBackdrop(false);
            cardDetailView.gameObject.SetActive(true);
            cardDetailView.Init(new SaveCardData { id = cardId, count = 1 });
            ShowRelatedPanel();
        }

        #region Related descriptions

        void ShowRuleMode(string id, string linkType, SkillConfig.SkillData source)
        {
            PrepareConstellationRelated();
            if (cardModeContainer != null) cardModeContainer.SetActive(false);
            ruleModeContainer.SetActive(true);
            if ((IsConstellationOpen || NavigateToBackpackCard != null) &&
                relatedDescription.GetComponent<TextMeshProUGUI>() is { } text)
                SkillLinkClick.Bind(text, OnRelatedLinkClicked);

            // 顶部标题按 link 类型显示（2026-10-19 拍板「应当根据link类型显示」：Buff=效果、Concept/其它=诅咒
            // ——同日追拍「规则替换为诅咒」：提瓦特的一切规则都是天理的诅咒，原神最新剧情口径）
            bool isBuff = linkType == "Buff";
            SetRelatedTitle(isBuff ? "RelatedPanel_Effect" : "RelatedPanel_Rule",
                isBuff ? "效果" : "诅咒");
            SetRelatedBackdrop(true);

            relatedName.ClearAllEntries();
            relatedName.AddEntry(new LocalizedString(TableName.RelatedName.ToString(), id));

            // 关联描述模板替换（2026-10-07 决策五十六）：数值=来源技能参数（延奏类 buff）或
            // BuffConfig 资产（行为族——按关联名反查）统一金色高亮，与技能描述同链同观感
            var buffConfig = GIC.Data.BuffConfig.ByRelatedName(id);
            _relatedSource = source;
            relatedDescription.textProcessor = (text) =>
                SkillDescriptionBuilder.BuildRelated(text, source, buffConfig, _battleUnit, _battleLevel, _battleChoices);
            relatedDescription.ClearAllEntries();
            relatedDescription.AddEntry(new LocalizedString(TableName.RelatedDescription.ToString(), id));

            ShowRelatedPanel();
        }

        private void PrepareConstellationRelated()
        {
            if (!IsConstellationOpen) return;
            _constellationDetail.MountRelated(relatedPanelRect);
            relatedPanel.SetActive(true);
        }

        private void OnRelatedLinkClicked(string linkId)
        {
            if (IsConstellationOpen || NavigateToBackpackCard != null)
                OpenLink(linkId, _relatedSource);
        }

        private void SetRelatedBackdrop(bool visible)
        {
            if (relatedBackdrop != null) relatedBackdrop.enabled = visible;
        }

        /// <summary>关联面板标题写值（UIText 表按当前语言取；表未加载/缺条目回落中文兜底——
        /// GetLocalizedBaseName 同款直取模式，面板每次打开都会重新取值）</summary>
        void SetRelatedTitle(string key, string fallback)
        {
            if (关联标题 == null) return;
            var table = UnityEngine.Localization.Settings.LocalizationSettings.StringDatabase
                .GetTable(TableName.UIText.ToString());
            关联标题.text = table?.GetEntry(key)?.Value ?? fallback;
        }

        #endregion

        /// <summary>本帧指针是否落在指定 RectTransform 上（2026-09-13 P3 改名：原 IsPointerOverUI 撞名 GestureHub 的
        /// "任意 UI"命中门——本方法实为"指定矩形内"判定，语义纠偏，docs/24 §5）</summary>
        bool IsPointerOverRect(GameObject target)
        {
            if (target == null || !target.activeInHierarchy) return false;
            RectTransform rectTransform = target.GetComponent<RectTransform>();
            if (rectTransform == null) return false;
            return RectTransformUtility.RectangleContainsScreenPoint(rectTransform, Input.mousePosition, null);
        }

        public void ClosePanel() => ClosePanel(immediate: false);

        private void ClosePanel(bool immediate)
        {
            if (_constellationDetail != null)
            {
                _constellationDetail.Dismiss(immediate: immediate);
                if (immediate) _constellationDetail = null;
                sourceSkillIconView?.SetSelected(false);
                sourceSkillIconView = null;
            }
            if (slideCoroutine != null)
            {
                StopCoroutine(slideCoroutine);
                slideCoroutine = null;
            }

            CloseRelatedPanel();
            skillDetailPanel.SetActive(false);
            BindBattleContext(null, null);
        }

        private void OnDestroy()
        {
            if (_constellationDetail != null) _constellationDetail.Dismiss(immediate: true, restoreRelated: false);
        }

        private void CloseRelatedPanel()
        {
            if (relatedSlideCoroutine != null)
            {
                StopCoroutine(relatedSlideCoroutine);
                relatedSlideCoroutine = null;
            }

            relatedPanel.SetActive(false);
        }

        private void OpenPanel()
        {
            skillDetailPanel.SetActive(true);
            relatedPanel.SetActive(false);

            onPanelOpened?.Invoke(); // 宿主回调（战斗 HUD：卡详情内开的详情面板须抬升到卡详情之上）

            if (slideCoroutine != null)
                StopCoroutine(slideCoroutine);
            // 入场动画完成与 link 自动打开包进同一协程链（2026-10-15 拍板「入场动画播放完后自动
            // 打开首个 buff/介绍 link」）：ClosePanel/再次 OpenPanel 停掉 slideCoroutine 时链随之中断，
            // 不会对已收起/已换技能的面板补发关联面板
            slideCoroutine = StartCoroutine(SlideInThenAutoOpenLink());
        }

        /// <summary>滑入 → 自动打开首个 buff/介绍类 link 的链式协程（2026-10-15）</summary>
        private IEnumerator SlideInThenAutoOpenLink()
        {
            yield return SlideInAnimation(panelRect, panelTargetPosition);
            AutoOpenFirstInfoLink();
        }

        /// <summary>扫描技能描述，自动打开首个 buff/介绍类 link（2026-10-15 拍板）：只认 Buff:/Concept:
        /// （均走 RuleMode 关联面板=buff 描述/概念介绍）；Unit:/Item: 卡牌跳转类与无 link 描述不自动
        /// 打开。链接序=文本出现序，取首个命中；打开走 OnLinkClicked 既有链（宿主 onRelatedPanelOpening
        /// 重摆/滑入动画/RuleMode 数值解析全复用）。</summary>
        private void AutoOpenFirstInfoLink()
        {
            if (skillDescription == null) return;
            var tmpText = skillDescription.GetComponent<TextMeshProUGUI>();
            if (tmpText == null) return;

            // 面板刚激活的首个生成周期可能尚未跑完，确保 linkInfo 属于本次描述而非上一技能残留
            tmpText.ForceMeshUpdate();
            var textInfo = tmpText.textInfo;
            for (int i = 0; i < textInfo.linkCount; i++)
            {
                string linkId = textInfo.linkInfo[i].GetLinkID();
                var (type, _) = LinkParser.Parse(linkId);
                if (type == "Buff" || type == "Concept")
                {
                    OnLinkClicked(linkId);
                    return;
                }
            }
        }

        /// <summary>
        /// 重摆面板位置（跨场景复用时用：Awake 记录的 panelTargetPosition 是原场景接线值，
        /// 实例化到别的 Canvas 后须以新位置重定——如战斗 HUD，2026-09-18）
        /// </summary>
        public void RepositionPanel(Vector2 anchoredPosition)
        {
            if (panelRect != null)
            {
                panelRect.anchoredPosition = anchoredPosition;
                panelTargetPosition = anchoredPosition;
            }
        }

        /// <summary>重摆关联面板位置（跨场景复用，如战斗 HUD；与 RepositionPanel 同款——
        /// 不重定则滑入动画仍滑向 prefab 原场景接线值）</summary>
        public void RepositionRelatedPanel(Vector2 anchoredPosition)
        {
            if (relatedPanelRect != null)
            {
                relatedPanelRect.anchoredPosition = anchoredPosition;
                relatedPanelTargetPosition = anchoredPosition;
            }
        }

        private void ShowRelatedPanel()
        {
            relatedPanel.SetActive(true);
            if (IsConstellationOpen)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(relatedPanelRect);
                if (ruleModeContainer.activeSelf && ruleModeContainer.GetComponentInChildren<ScrollRect>() is { } scroll)
                    scroll.verticalNormalizedPosition = 1f;
                return;
            }

            // 宿主重摆回调须在滑入协程启动前：滑入目标=target 字段调用时刻值，先重摆再启动
            // 才能把新位带进滑入动画（2026-10-10 战斗 HUD 关联面板贴面板旁修复）
            onRelatedPanelOpening?.Invoke();

            if (relatedSlideCoroutine != null)
                StopCoroutine(relatedSlideCoroutine);
            relatedSlideCoroutine = StartCoroutine(SlideInAnimation(relatedPanelRect, relatedPanelTargetPosition));

            RefreshLayout();
        }

        private IEnumerator SlideInAnimation(RectTransform rectTransform, Vector2 targetPosition)
        {
            if (rectTransform == null) yield break;

            float elapsed = 0f;
            Vector2 startPos = targetPosition + Vector2.left * slideOffset;

            while (elapsed < slideDuration)
            {
                elapsed += Time.deltaTime;
                float t = slideCurve.Evaluate(elapsed / slideDuration);
                rectTransform.anchoredPosition = Vector2.Lerp(startPos, targetPosition, t);
                yield return null;
            }

            rectTransform.anchoredPosition = targetPosition;
        }

        /// <summary>普通详情仍用技能侧栏；命座挂在画布上，只有文本链接才打开关联内容。</summary>
        public void ShowDetails(SkillConfig.SkillData skill, UnitConfig.UnitData unit, SkillIconView source,
            Action positionSkillPanel = null, IReadOnlyList<int> choices = null, UnitState battleState = null)
        {
            if (skill == null) return;
            if (skill.skillType == SkillType.Talent)
            {
                var canvas = GetComponentInParent<Canvas>(true);
                if (canvas != null && unit?.HasConstellation == true)
                {
                    // Awake 可能尚未执行：命座入口不需激活技能面板。
                    ClosePanel(immediate: true);
                    if (relatedPanelRect == null) CacheRelatedPanel();
                    sourceSkillIconView = source;
                    _constellationDetail = ConstellationDetailView.Show(canvas, unit, choices, OpenLink, ClosePanel);
                }
                return;
            }

            if (_constellationDetail != null) ClosePanel(immediate: true);
            BindBattleContext(unit, battleState);
            skillDetailPanel.SetActive(true);
            InitWithData(skill, unit, source);
            if (NavigateToBackpackCard != null && skillDescription.GetComponent<TextMeshProUGUI>() is { } text)
                SkillLinkClick.Bind(text, OnLinkClicked);
            positionSkillPanel?.Invoke();
            OpenPanel();
        }

        private void BindBattleContext(UnitConfig.UnitData unit, UnitState state)
        {
            _battleUnit = state != null ? unit : null;
            _showBaselineHint = state == null && unit?.HasConstellation == true;
            _battleUnitId = state?.unitId;
            _battleLevel = state?.constellation ?? 0;
            _battleChoices = state?.constellationChoices?.ToArray();
        }

        /// <summary>只更新当前战斗技能面板；可见性丢失时不再显示该单位的生效值。</summary>
        internal void RefreshBattleContext(UnitState visibleState)
        {
            if (_battleUnitId == null || !IsOpen || IsConstellationOpen) return;
            if (visibleState == null || visibleState.unitId != _battleUnitId)
            {
                ClosePanel(immediate: true);
                return;
            }
            if (_battleLevel == visibleState.constellation
                && (_battleChoices as IEnumerable<int> ?? Array.Empty<int>())
                    .SequenceEqual(visibleState.constellationChoices as IEnumerable<int> ?? Array.Empty<int>())) return;

            BindBattleContext(_battleUnit, visibleState);
            RefreshParameters();
            if (relatedPanel.activeSelf && ruleModeContainer.activeSelf) relatedDescription.RefreshAll();
            RefreshLayout();
        }

        private void CacheRelatedPanel()
        {
            if (relatedPanel == null) return;
            relatedPanelRect = relatedPanel.GetComponent<RectTransform>();
            if (relatedPanelRect != null) relatedPanelTargetPosition = relatedPanelRect.anchoredPosition;
            relatedBackdrop = relatedPanel.GetComponent<Image>();
        }

        private void InitWithData(SkillConfig.SkillData skillData, UnitConfig.UnitData unitData, SkillIconView sourceSkillIconView)
        {
            this.skillData = skillData;
            CloseRelatedPanel();

            // 技能类型
            skillType.ClearAllEntries();
            skillType.AddEntry(skillData.skillType.GetEntry());

            skillIconView.InitWithData(skillData, unitData, ViewType.OnlyDisplay, this);

            // 技能名称
            skillName.ClearAllEntries();
            skillName.AddEntry(skillData.skillID.GetEntry());

            RefreshParameters();
            this.sourceSkillIconView = sourceSkillIconView;
            RefreshLayout();
        }

        private void RefreshParameters()
        {
            var parameters = SkillDescriptionBuilder.DisplayParameters(skillData, _battleUnit, _battleLevel, _battleChoices);
            BindDescription(skillDescription, skillData, parameters, _showBaselineHint);
            SetParamDisplay(parameters);
        }

        internal static void BindDescription(TextCombiner description, SkillConfig.SkillData skill, SkillParam[] displayParams,
            bool showBaselineHint = false)
        {
            // 语言回调可能在 AddEntry 内同步执行，先接好参数替换再绑定文本。
            description.textProcessor = text => SkillDescriptionBuilder.Build(text, displayParams);
            description.ClearAllEntries();
            bool isOutro = skill.skillType == SkillType.Enso;
            if (isOutro)
                description.AddEntry(new LocalizedString(TableName.UIText.ToString(), "Battle_EnsoSwitchHint"));
            description.AddEntry(skill.GetDescriptionEntry(isOutro ? "\n\n" : ""));
            if (showBaselineHint)
                description.AddEntry(new LocalizedString(TableName.UIText.ToString(), "Skill_BaseValuesHint"), "\n\n");
        }

        private void SetParamDisplay(SkillParam[] displayParams)
        {
            for (int i = 0; i < content.transform.childCount; i++)
            {
                var child = content.transform.GetChild(i);
                if (child.GetComponent<ParamView>() != null)
                {
                    child.gameObject.SetActive(false);
                    Destroy(child.gameObject);
                }
            }

            foreach (var param in displayParams)
            {
                GameObject paramView = Instantiate(paramPrefab, content.transform);
                paramView.GetComponent<ParamView>().InitWithParam(param.GetNameEntry(), param.GetValueEntry());
            }
        }

        private void RefreshLayout()
        {
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(content.GetComponent<RectTransform>());
            if (relatedPanel != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(relatedPanel.GetComponent<RectTransform>());
            }
        }
    }

}


