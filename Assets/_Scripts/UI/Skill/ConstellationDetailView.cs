using System;
using System.Collections;
using System.Collections.Generic;
using GIC.Battle;
using GIC.Data;
using GIC.Framework;
using GIC.Tool;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GIC.UI
{
    /// <summary>独立的居中命座层；浏览与战斗选分支共用卡面，关联内容仅在浏览时打开。</summary>
    public sealed class ConstellationDetailView : MonoBehaviour, IClosable
    {
        private static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
        private static readonly Color Gold = new Color32(244, 213, 141, 255);
        private static readonly Color Ink = new Color32(240, 243, 248, 255);
        private static readonly Color Muted = new Color32(192, 204, 217, 255);
        private static readonly Color CardBlue = new Color32(37, 56, 72, 224);
        private static readonly Color LockedBlue = new Color32(29, 43, 57, 224);
        private const float MaxWidth = 1740f;
        private const float ChoiceWidth = 1180f;
        private const float MinCardWidth = 352f;
        private const float BranchSpacing = 16f;
        private const float ArrowSize = 40f;
        private const float HeaderHeight = 70f;
        private const float Margin = 64f;
        private const float FadeInTime = 0.20f;
        private const float FadeOutTime = 0.16f;
        private const float CardInTime = 0.18f;
        private const float CardStagger = 0.028f;
        private const float SlideDistance = 22f;

        private Canvas _canvas;
        private RectTransform _screen;
        private RectTransform _panel;
        private RectTransform _header;
        private RectTransform _rows;
        private ScrollRect _scroll;
        private CanvasGroup _group;
        private readonly List<CanvasGroup> _cards = new();
        private readonly List<ConstellationBranchScroll> _branchRows = new();
        private Coroutine _transition;
        private float _slide;
        private int _widestTier;
        private Rect _safeRect;
        private bool _closing;
        private bool _destroying;
        private bool _picking;
        private RectTransform _relatedLayer;
        private RectTransform _relatedFrame;
        private RectTransform _related;
        private RectHome _relatedHome;
        private InputManager _inputManager;
        private Action _onClose;

        internal bool IsOpen => isActiveAndEnabled && !_closing;
        internal bool HasRelated => _related != null;

        internal static ConstellationDetailView Show(Canvas canvas, UnitConfig.UnitData unit,
            IReadOnlyList<int> choices, Action<string, SkillConfig.SkillData> openLink, Action onClose)
        {
            var view = Create(canvas, "ConstellationDetail", onClose);
            view.BuildFrame(unit);
            for (int i = 0; i < unit.constellationTiers.Count; i++)
            {
                var options = unit.GetConstellationOptions(i);
                if (options == null || options.Count == 0) continue;
                int selected = choices != null && i < choices.Count ? choices[i] : 0;
                bool locked = choices != null && selected == 0;
                var row = view.AddTier(i, options.Count, locked);
                for (int n = 0; n < options.Count; n++)
                {
                    var data = options[n].skill.data;
                    view.BuildCard(row, data, options.Count > 1 ? n : -1, locked, selected == (int)data.skillID, openLink);
                }
            }
            view.Present();
            return view;
        }

        internal static ConstellationDetailView ShowChoices(Canvas canvas, UnitConfig.UnitData unit, int level,
            IReadOnlyList<UnitConfig.ConstellationOption> options, Func<int, bool> select, Action confirm, Action cancel)
        {
            var view = Create(canvas, "ConstellationChoices", cancel);
            // 保留 HUD 的确认、取消与悬浮手牌的绘制和点击优先级；遮罩只接收其余空白处的点击。
            view._screen.SetAsFirstSibling();
            view._picking = true;
            view.BuildFrame(unit);
            var row = view.AddTier(level, options.Count, locked: false);
            var highlights = new Action<bool>[options.Count];
            int selectedBranch = -1;
            void Pick(int choice, int branch)
            {
                if (!view.IsOpen || !select(choice)) return;
                if (selectedBranch == branch)
                {
                    confirm();
                    return;
                }
                selectedBranch = branch;
                for (int i = 0; i < highlights.Length; i++) highlights[i](i == branch);
            }

            for (int i = 0; i < options.Count; i++)
            {
                var data = options[i].skill.data;
                int branch = i, choice = (int)data.skillID;
                highlights[i] = view.BuildCard(row, data, branch, false, false, null, () => Pick(choice, branch));
            }
            view.Present();
            return view;
        }

        private static ConstellationDetailView Create(Canvas canvas, string name, Action onClose)
        {
            var root = NewRect(canvas.transform, name);
            Stretch(root);
            var view = root.gameObject.AddComponent<ConstellationDetailView>();
            view._canvas = canvas;
            view._screen = root;
            view._group = root.gameObject.AddComponent<CanvasGroup>();
            view._onClose = onClose;
            EventSystem.current?.SetSelectedGameObject(null);
            return view;
        }

        private void OnEnable()
        {
            if (_closing) return;
            _inputManager = Wargame.Instance?.Context?.Get<InputManager>();
            _inputManager?.RegisterClosable(this);
        }

        private void OnDisable()
        {
            _inputManager?.UnregisterClosable(this);
            if (_closing) DestroyView();
        }

        /// <summary>关闭最上层；查看引用时不退出命座，也不改变滚动位置。</summary>
        public void Close()
        {
            if (!IsOpen) return;
            if (HasRelated) CloseRelated();
            else _onClose?.Invoke();
        }

        internal void Dismiss(bool immediate = false, bool restoreRelated = true)
        {
            if (_destroying || (_closing && !immediate)) return;
            _closing = true;
            if (restoreRelated) CloseRelated();
            _onClose = null;
            _inputManager?.UnregisterClosable(this);
            _group.interactable = _group.blocksRaycasts = false;
            StopScrolling();
            if (_scroll != null) _scroll.enabled = false;
            if (_transition != null) StopCoroutine(_transition);

            if (immediate || !isActiveAndEnabled || !Application.isPlaying || _group.alpha <= 0f)
                DestroyView();
            else
                _transition = StartCoroutine(Animate(entering: false));
        }

        private void DestroyView()
        {
            if (_destroying) return;
            _destroying = true;
            _group.alpha = 0f;
            if (Application.isPlaying) Destroy(gameObject);
            else DestroyImmediate(gameObject);
        }

        internal void MountRelated(RectTransform related)
        {
            if (related == null || HasRelated || !IsOpen) return;
            StopScrolling();
            _relatedHome = new RectHome(related);
            var size = related.rect.size;
            _relatedLayer = NewRect(_screen, "RelatedLayer");
            Stretch(_relatedLayer);
            MakeBackdrop(_relatedLayer, "Dim", 0.25f, CloseRelated);
            _relatedFrame = NewRect(_relatedLayer, "RelatedFrame");
            CenterRect(_relatedFrame, new Vector2(Mathf.Max(480f, size.x), Mathf.Max(480f, size.y)));
            _related = related;
            _related.SetParent(_relatedFrame, false);
            Stretch(_related);
            _related.localScale = Vector3.one;
            _related.localRotation = Quaternion.identity;
            // 只读卡牌自带背景，关联面板的 Image 在卡片模式不接收点击。
            BlockRaycasts(_relatedFrame);
            Fit();
        }

        private void CloseRelated()
        {
            if (_related != null)
            {
                _related.gameObject.SetActive(false);
                _relatedHome.Restore(_related);
                _related = null;
            }
            if (_relatedLayer != null)
            {
                _relatedLayer.gameObject.SetActive(false);
                Destroy(_relatedLayer.gameObject);
            }
            _relatedLayer = _relatedFrame = null;
        }

        private void BuildFrame(UnitConfig.UnitData unit)
        {
            MakeBackdrop(_screen, "Dim", 0.52f, Close);
            _panel = NewRect(_screen, "CenteredContent");
            CenterRect(_panel, Vector2.zero);
            BlockRaycasts(_panel);

            _header = NewRect(_panel, "Header");
            _header.anchorMin = new Vector2(0f, 1f);
            _header.anchorMax = Vector2.one;
            _header.pivot = new Vector2(0.5f, 1f);
            _header.anchoredPosition = Vector2.zero;
            var title = Label(_header, "Title", 42f, Ink, TextAlignmentOptions.MidlineLeft, true);
            title.overflowMode = TextOverflowModes.Ellipsis;
            Stretch(title.rectTransform);
            var titleBinding = title.gameObject.AddComponent<TextCombiner>();
            titleBinding.AddEntry(unit.GetNameEntry());
            titleBinding.AddStaticEntry(" · ");
            titleBinding.AddEntry(SkillTag.Constellation.GetEntry());

            var viewport = NewRect(_panel, "TierViewport");
            Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();
            BlockRaycasts(viewport); // 卡片间隙也能起拖，且不会点到棋盘。
            _scroll = viewport.gameObject.AddComponent<ScrollRect>();
            _rows = NewRect(viewport, "Tiers");
            _rows.anchorMin = new Vector2(0f, 1f);
            _rows.anchorMax = Vector2.one;
            _rows.pivot = new Vector2(0.5f, 1f);
            _rows.anchoredPosition = Vector2.zero;
            _rows.sizeDelta = Vector2.zero;
            Vertical(_rows, 18f);
            _rows.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _scroll.content = _rows;
            _scroll.viewport = viewport;
            _scroll.horizontal = false;
            _scroll.vertical = true;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 45f;
        }

        private RectTransform AddTier(int level, int optionCount, bool locked)
        {
            _widestTier = Mathf.Max(_widestTier, optionCount);
            var row = NewRect(_rows, $"Tier{level}");
            Vertical(row, 7f);
            var heading = NewRect(row, "TierHeading");
            heading.gameObject.AddComponent<LayoutElement>().minHeight = ArrowSize;
            Horizontal(heading, 10f).childForceExpandWidth = false;
            Label(heading, "Level", 25f, Muted, TextAlignmentOptions.MidlineLeft, true).text = $"C{level}";
            if (locked) AddLock(heading);

            var viewport = NewRect(row, "BranchViewport");
            viewport.gameObject.AddComponent<RectMask2D>();
            BlockRaycasts(viewport);
            var branches = NewRect(viewport, "Branches");
            Stretch(branches);
            branches.pivot = new Vector2(0f, 1f);
            Horizontal(branches, BranchSpacing);

            var scroll = viewport.gameObject.AddComponent<ConstellationBranchScroll>();
            scroll.content = branches;
            scroll.viewport = viewport;
            scroll.horizontal = true;
            scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = _scroll.scrollSensitivity;
            scroll.Bind(_scroll, AddPageArrow(heading, -1, () => scroll.Page(-1)),
                AddPageArrow(heading, 1, () => scroll.Page(1)));
            _branchRows.Add(scroll);
            return branches;
        }

        private static CanvasGroup AddPageArrow(RectTransform heading, int direction, Action page)
        {
            var arrow = NewRect(heading, direction < 0 ? "PreviousBranches" : "MoreBranches");
            arrow.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            arrow.anchorMin = arrow.anchorMax = arrow.pivot = Vector2.one;
            arrow.anchoredPosition = new Vector2(direction < 0 ? -ArrowSize - 6f : 0f, 0f);
            arrow.sizeDelta = Vector2.one * ArrowSize;
            AddButton(Paint(arrow, LockedBlue), page);
            for (int y = -1; y <= 1; y += 2)
            {
                var stroke = NewRect(arrow, y == 1 ? "Top" : "Bottom");
                CenterRect(stroke, new Vector2(12f, 2.5f));
                stroke.anchoredPosition = new Vector2(0f, y * 4f);
                stroke.localRotation = Quaternion.Euler(0f, 0f, -direction * y * 42f);
                Paint(stroke, Gold);
            }
            return arrow.gameObject.AddComponent<CanvasGroup>();
        }

        private void StopScrolling()
        {
            foreach (var row in _branchRows) row.StopScrolling();
            if (_scroll != null) _scroll.StopMovement();
        }

        private void Present()
        {
            Fit(rebuildContent: true);
            _scroll.verticalNormalizedPosition = 1f;
            if (!Application.isPlaying || !isActiveAndEnabled) return;

            ApplyEntrance(0f);
            PositionPanel();
            _transition = StartCoroutine(Animate(entering: true));
        }

        private IEnumerator Animate(bool entering)
        {
            float alpha = _group.alpha, slide = _slide;
            float duration = entering ? Mathf.Max(FadeInTime, CardInTime + (_cards.Count - 1) * CardStagger) : FadeOutTime;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                yield return null;
                elapsed += Time.unscaledDeltaTime;
                if (entering) ApplyEntrance(elapsed);
                else
                {
                    float t = Mathf.SmoothStep(0f, 1f, elapsed / duration);
                    _group.alpha = Mathf.Lerp(alpha, 0f, t);
                    _slide = Mathf.Lerp(slide, 1f, t);
                }
            }
            _transition = null;
            if (!entering) DestroyView();
        }

        private void ApplyEntrance(float elapsed)
        {
            _group.alpha = Mathf.SmoothStep(0f, 1f, elapsed / FadeInTime);
            _slide = 1f - _group.alpha;
            for (int i = 0; i < _cards.Count; i++)
            {
                var card = _cards[i];
                float t = Mathf.SmoothStep(0f, 1f, (elapsed - i * CardStagger) / CardInTime);
                card.alpha = t;
                // 只移动外壳；卡片缩放不覆盖 LayoutGroup 管理的行位置。
                card.transform.localScale = Vector3.one * Mathf.Lerp(0.965f, 1f, t);
            }
        }

        private Action<bool> BuildCard(RectTransform parent, SkillConfig.SkillData data, int branch,
            bool locked, bool active, Action<string, SkillConfig.SkillData> openLink, Action choose = null)
        {
            var card = NewRect(parent, data.skillID.ToString());
            var layout = card.gameObject.AddComponent<LayoutElement>();
            layout.minWidth = layout.preferredWidth = MinCardWidth;
            layout.flexibleWidth = 1f;
            _cards.Add(card.gameObject.AddComponent<CanvasGroup>());
            var face = Paint(card, locked ? LockedBlue : CardBlue);
            face.raycastTarget = true; // 无链接处仍可在卡片上拖动滚动区
            Outline outline = null;
            if (active || choose != null)
            {
                outline = face.gameObject.AddComponent<Outline>();
                outline.effectColor = Gold;
                outline.effectDistance = Vector2.one;
                outline.enabled = active;
            }
            Vertical(card, 9f).padding = new RectOffset(24, 24, 16, 20);

            var head = NewRect(card, "CardHeading");
            var headLayout = Horizontal(head, 15f);
            headLayout.childForceExpandWidth = false;
            var icon = Paint(NewRect(head, "Icon"), Color.white);
            icon.preserveAspect = true;
            MissingImageGuard.Assign(icon, data.icon);
            var iconLayout = icon.gameObject.AddComponent<LayoutElement>();
            iconLayout.preferredWidth = iconLayout.preferredHeight = 56f;

            var words = NewRect(head, "Titles");
            words.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            Vertical(words, 1f);
            Label(words, "Name", 34f, Ink, TextAlignmentOptions.MidlineLeft, true)
                .gameObject.AddComponent<TextCombiner>().SetSingleEntry(data.GetNameEntry());
            if (data.技能标签 != SkillTag.None)
                Label(words, "Tag", 22f, Muted, TextAlignmentOptions.MidlineLeft)
                    .gameObject.AddComponent<TextCombiner>().SetSingleEntry(data.GetTagEntry());
            TMP_Text badge = null;
            if (branch >= 0)
            {
                badge = Label(head, "Branch", 25f, active ? Gold : Muted, TextAlignmentOptions.TopRight, true);
                badge.text = ((char)('A' + branch)).ToString();
                badge.gameObject.AddComponent<LayoutElement>().preferredWidth = 32f;
            }

            var description = Label(card, "Description", 27f, Ink, TextAlignmentOptions.TopLeft);
            var binding = description.gameObject.AddComponent<TextCombiner>();
            binding.textProcessor = text =>
            {
                var formatted = SkillDescriptionBuilder.Build(text, data.customParams);
                return choose == null ? formatted : formatted?.Replace("<u>", "").Replace("</u>", "");
            };
            binding.SetSingleEntry(data.GetDescriptionEntry());
            if (openLink != null) SkillLinkClick.Bind(description, id => { if (IsOpen) openLink(id, data); });
            if (choose == null) return null;

            AddButton(face, choose);
            return selected =>
            {
                outline.enabled = selected;
                if (badge != null) badge.color = selected ? Gold : Muted;
            };
        }

        private void LateUpdate() => Fit();

        private void Fit(bool rebuildContent = false)
        {
            if (_scroll == null || _rows == null) return;
            _safeRect = ReadSafeRect();
            var size = _safeRect.size;
            float maxWidth = _picking && _widestTier == 2 ? ChoiceWidth : MaxWidth;
            float width = Mathf.Min(maxWidth, size.x * 0.9f);
            if (!Mathf.Approximately(_panel.sizeDelta.x, width))
            {
                _panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
                rebuildContent = true;
            }
            // 先确定折行宽度，再按内容高度适配视口；本地化晚到时由下一帧读取重排后的高度。
            if (rebuildContent) LayoutRebuilder.ForceRebuildLayoutImmediate(_rows);
            float maxHeight = Mathf.Max(0f, size.y - Mathf.Min(Margin, size.y * 0.18f));
            if (_picking) maxHeight = Mathf.Min(maxHeight, size.y * 0.82f); // 为战斗顶栏确认按钮让位。
            float headerHeight = Mathf.Min(HeaderHeight, maxHeight * 0.5f);
            var headerSize = new Vector2(0f, headerHeight);
            if (_header.sizeDelta != headerSize)
            {
                _header.sizeDelta = headerSize;
                _scroll.viewport.offsetMax = new Vector2(0f, -headerHeight);
            }
            float height = Mathf.Min(maxHeight, headerHeight + Mathf.Max(0f, _rows.rect.height));
            if (!Mathf.Approximately(_panel.sizeDelta.y, height))
                _panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            PositionPanel();
            if (_relatedFrame != null)
            {
                var native = _relatedFrame.sizeDelta;
                float scale = Mathf.Clamp(Mathf.Min((size.x - Margin) / native.x, (size.y - Margin) / native.y), 0.1f, 1f);
                _relatedFrame.localScale = Vector3.one * scale;
            }
        }

        private Rect ReadSafeRect()
        {
            var full = _screen.rect;
            var rootCanvas = _canvas.rootCanvas;
            if (rootCanvas.renderMode == RenderMode.WorldSpace || rootCanvas.targetDisplay != 0) return full;
            var camera = rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : rootCanvas.worldCamera;
            var safe = Screen.safeArea;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_screen, safe.min, camera, out var min)
                || !RectTransformUtility.ScreenPointToLocalPointInRectangle(_screen, safe.max, camera, out var max)) return full;

            var area = Rect.MinMaxRect(Mathf.Max(min.x, full.xMin), Mathf.Max(min.y, full.yMin),
                Mathf.Min(max.x, full.xMax), Mathf.Min(max.y, full.yMax));
            return area.width > 0f && area.height > 0f ? area : full;
        }

        private void PositionPanel()
        {
            float room = Mathf.Max(0f, (_safeRect.height - _panel.rect.height) * 0.5f);
            var position = _safeRect.center - _screen.rect.center + Vector2.down * (Mathf.Min(room, SlideDistance) * _slide);
            if (_panel.anchoredPosition != position) _panel.anchoredPosition = position;
        }

        private static void AddLock(RectTransform parent)
        {
            var icon = NewRect(parent, "Lock");
            var layout = icon.gameObject.AddComponent<LayoutElement>();
            layout.preferredWidth = layout.preferredHeight = 24f;

            void Bar(string name, Vector2 position, Vector2 size)
            {
                var rect = NewRect(icon, name);
                CenterRect(rect, size);
                rect.anchoredPosition = position;
                Paint(rect, Muted);
            }

            Bar("Top", new Vector2(0f, 7f), new Vector2(12f, 2f));
            Bar("Left", new Vector2(-5f, 3f), new Vector2(2f, 7f));
            Bar("Right", new Vector2(5f, 3f), new Vector2(2f, 7f));
            Bar("Body", new Vector2(0f, -5f), new Vector2(18f, 12f));
        }

        private static RectTransform MakeBackdrop(Transform parent, string name, float alpha, Action close)
        {
            var rect = NewRect(parent, name);
            Stretch(rect);
            var image = Paint(rect, new Color(0f, 0f, 0f, alpha));
            AddButton(image, close);
            return rect;
        }

        private static void AddButton(Image image, Action click)
        {
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.transition = Selectable.Transition.None;
            button.targetGraphic = image;
            button.onClick.AddListener(() => click());
        }

        private static VerticalLayoutGroup Vertical(RectTransform rect, float spacing)
        {
            var layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            return layout;
        }

        private static HorizontalLayoutGroup Horizontal(RectTransform rect, float spacing)
        {
            var layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = layout.childControlHeight = true;
            return layout;
        }

        private static TextMeshProUGUI Label(Transform parent, string name, float size, Color color,
            TextAlignmentOptions align, bool bold = false)
        {
            var text = NewRect(parent, name).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = BattleViewFactory.WorldTextFont;
            text.fontSize = size;
            text.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            text.alignment = align;
            text.color = color;
            text.enableWordWrapping = true;
            text.raycastTarget = false;
            return text;
        }

        private static Image Paint(RectTransform rect, Color color)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static void BlockRaycasts(RectTransform rect)
        {
            var image = Paint(rect, Color.clear);
            image.canvasRenderer.cullTransparentMesh = false;
            image.raycastTarget = true;
        }

        private static RectTransform NewRect(Transform parent, string name)
        {
            var obj = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            obj.transform.SetParent(parent, false);
            return (RectTransform)obj.transform;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static void CenterRect(RectTransform rect, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Center;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
        }

        // 临时借用同一份预设；关闭后原样还给技能侧栏。
        private readonly struct RectHome
        {
            private readonly Transform _parent;
            private readonly int _index;
            private readonly Vector2 _min, _max, _pivot, _size;
            private readonly Vector3 _position, _scale;
            private readonly Quaternion _rotation;

            public RectHome(RectTransform rect)
            {
                _parent = rect.parent;
                _index = rect.GetSiblingIndex();
                _min = rect.anchorMin;
                _max = rect.anchorMax;
                _pivot = rect.pivot;
                _size = rect.sizeDelta;
                _position = rect.anchoredPosition3D;
                _scale = rect.localScale;
                _rotation = rect.localRotation;
            }

            public void Restore(RectTransform rect)
            {
                if (_parent == null) return;
                rect.SetParent(_parent, false);
                rect.SetSiblingIndex(_index);
                rect.anchorMin = _min;
                rect.anchorMax = _max;
                rect.pivot = _pivot;
                rect.sizeDelta = _size;
                rect.anchoredPosition3D = _position;
                rect.localScale = _scale;
                rect.localRotation = _rotation;
            }
        }
    }
}
