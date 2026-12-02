using System;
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
        private const float HeaderHeight = 70f;
        private const float Margin = 64f;

        private RectTransform _screen;
        private RectTransform _panel;
        private RectTransform _rows;
        private RectTransform _relatedLayer;
        private RectTransform _relatedFrame;
        private RectTransform _related;
        private RectHome _relatedHome;
        private InputManager _inputManager;
        private Action _onClose;
        private float _maxWidth = MaxWidth;

        internal bool HasRelated => _related != null;

        internal static ConstellationDetailView Show(Canvas canvas, UnitConfig.UnitData unit,
            IReadOnlyList<int> choices, Action<string, SkillConfig.SkillData> openLink, Action onClose)
        {
            var view = Create(canvas, "ConstellationDetail", onClose);
            view.BuildFrame(unit);
            for (int i = 0; i < unit.constellationTiers.Count; i++)
            {
                var options = unit.constellationTiers[i]?.options;
                if (options == null || options.Length < 2) continue;
                int selected = choices != null && i < choices.Count ? choices[i] : 0;
                bool locked = choices != null && selected == 0;
                var pair = view.AddTier(i + 1, locked);
                for (int n = 0; n < 2; n++)
                {
                    var data = options[n]?.skill?.data;
                    if (data != null) BuildCard(pair, data, n, locked, selected == (int)data.skillID, openLink);
                }
            }
            view.LayoutContent();
            return view;
        }

        internal static ConstellationDetailView ShowChoices(Canvas canvas, UnitConfig.UnitData unit, int level,
            SkillConfig.SkillData optionA, SkillConfig.SkillData optionB, Func<int, bool> select, Action cancel)
        {
            var view = Create(canvas, "ConstellationChoices", cancel);
            // 保留 HUD 的确认、取消与悬浮手牌的绘制和点击优先级；遮罩只接收其余空白处的点击。
            view._screen.SetAsFirstSibling();
            view._maxWidth = ChoiceWidth;
            view.BuildFrame(unit);
            var pair = view.AddTier(level, locked: false);
            Action<bool> highlightA = null, highlightB = null;
            void Pick(SkillConfig.SkillData data, bool isA)
            {
                if (!select((int)data.skillID)) return;
                highlightA(isA);
                highlightB(!isA);
            }

            highlightA = BuildCard(pair, optionA, 0, false, false, null, () => Pick(optionA, true));
            highlightB = BuildCard(pair, optionB, 1, false, false, null, () => Pick(optionB, false));
            view.LayoutContent();
            return view;
        }

        private static ConstellationDetailView Create(Canvas canvas, string name, Action onClose)
        {
            var root = NewRect(canvas.transform, name);
            Stretch(root);
            var view = root.gameObject.AddComponent<ConstellationDetailView>();
            view._screen = root;
            view._onClose = onClose;
            EventSystem.current?.SetSelectedGameObject(null);
            return view;
        }

        private void OnEnable()
        {
            _inputManager = Wargame.Instance?.Context?.Get<InputManager>();
            _inputManager?.RegisterClosable(this);
        }

        private void OnDisable()
        {
            _inputManager?.UnregisterClosable(this);
        }

        /// <summary>关闭最上层；查看引用时不退出命座，也不改变滚动位置。</summary>
        public void Close()
        {
            if (HasRelated) CloseRelated();
            else _onClose?.Invoke();
        }

        internal void Dismiss(bool restoreRelated = true)
        {
            if (restoreRelated) CloseRelated();
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        internal void MountRelated(RectTransform related)
        {
            if (related == null || HasRelated) return;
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
            CenterRect(_panel, new Vector2(ContentWidth(_screen.rect.width), 840f));
            BlockRaycasts(_panel);

            var header = NewRect(_panel, "Header");
            Stretch(header);
            header.anchorMin = new Vector2(0f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.anchoredPosition = Vector2.zero;
            header.sizeDelta = new Vector2(0, HeaderHeight);
            var title = Label(header, "Title", 42f, Ink, TextAlignmentOptions.MidlineLeft, true);
            Stretch(title.rectTransform);
            var titleBinding = title.gameObject.AddComponent<TextCombiner>();
            titleBinding.AddEntry(unit.GetNameEntry());
            titleBinding.AddStaticEntry(" · ");
            titleBinding.AddEntry(SkillTag.Constellation.GetEntry());

            var viewport = NewRect(_panel, "TierViewport");
            Stretch(viewport);
            viewport.offsetMax = new Vector2(0f, -HeaderHeight);
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = _panel.gameObject.AddComponent<ScrollRect>();
            _rows = NewRect(viewport, "Tiers");
            _rows.anchorMin = new Vector2(0f, 1f);
            _rows.anchorMax = Vector2.one;
            _rows.pivot = new Vector2(0.5f, 1f);
            _rows.anchoredPosition = Vector2.zero;
            _rows.sizeDelta = Vector2.zero;
            Vertical(_rows, 18f);
            _rows.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = _rows;
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36f;
        }

        private RectTransform AddTier(int level, bool locked)
        {
            var row = NewRect(_rows, $"Tier{level}");
            Vertical(row, 7f);
            var heading = NewRect(row, "TierHeading");
            Horizontal(heading, 10f).childForceExpandWidth = false;
            Label(heading, "Level", 25f, Muted, TextAlignmentOptions.MidlineLeft, true).text = $"C{level}";
            if (locked) AddLock(heading);
            var pair = NewRect(row, "Branches");
            Horizontal(pair, 16f);
            return pair;
        }

        private void LayoutContent()
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(_rows);
            Fit();
        }

        private static Action<bool> BuildCard(RectTransform parent, SkillConfig.SkillData data, int branch,
            bool locked, bool active, Action<string, SkillConfig.SkillData> openLink, Action choose = null)
        {
            var card = NewRect(parent, data.skillID.ToString());
            var layout = card.gameObject.AddComponent<LayoutElement>();
            layout.minWidth = layout.preferredWidth = 0f;
            layout.flexibleWidth = 1f;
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
            var badge = Label(head, "Branch", 25f, active ? Gold : Muted, TextAlignmentOptions.TopRight, true);
            badge.text = branch == 0 ? "A" : "B";
            badge.gameObject.AddComponent<LayoutElement>().preferredWidth = 32f;

            var description = Label(card, "Description", 27f, Ink, TextAlignmentOptions.TopLeft);
            var binding = description.gameObject.AddComponent<TextCombiner>();
            binding.textProcessor = text =>
            {
                var formatted = SkillDescriptionBuilder.Build(text, data.customParams);
                return choose == null ? formatted : formatted?.Replace("<u>", "").Replace("</u>", "");
            };
            binding.SetSingleEntry(data.GetDescriptionEntry());
            if (openLink != null) SkillLinkClick.Bind(description, id => openLink(id, data));
            if (choose == null) return null;

            AddButton(face, choose);
            return selected =>
            {
                outline.enabled = selected;
                badge.color = selected ? Gold : Muted;
            };
        }

        private void LateUpdate() => Fit();

        private void Fit()
        {
            if (_panel == null || _rows == null) return;
            var size = _screen.rect.size;
            float height = Mathf.Min(Mathf.Max(120f, size.y - Margin), HeaderHeight + Mathf.Max(0f, _rows.rect.height));
            var target = new Vector2(ContentWidth(size.x), height);
            if (_panel.sizeDelta != target) _panel.sizeDelta = target;
            if (_relatedFrame != null)
            {
                var native = _relatedFrame.sizeDelta;
                float scale = Mathf.Clamp(Mathf.Min((size.x - Margin) / native.x, (size.y - Margin) / native.y), 0.1f, 1f);
                _relatedFrame.localScale = Vector3.one * scale;
            }
        }

        private float ContentWidth(float width) => Mathf.Min(_maxWidth, width * 0.9f);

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
