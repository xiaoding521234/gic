using System;
using System.Collections.Generic;
using GIC.Data;
using GIC.Tool;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using UnityEngine.UI;

namespace GIC.Battle
{
    /// <summary>Catalog presentation and purchase gestures; the battle HUD owns stock and actions.</summary>
    public sealed class BuildingShopPanelView : MonoBehaviour
    {
        internal enum Availability { Available, Locked, SoldOut, NoMora, Bought, Exclusive, Constructing }

        internal sealed class Offer
        {
            internal CardId card;
            internal BuildingUpgradeConfig upgrade;
            internal TextEntry name, category, description;
            internal Sprite art, thumbnail;
            internal int stars, cost, capacityPerBuilding, stock, capacity;
            internal Availability state;
            internal bool IsGoods => upgrade == null;
        }

        private const string ArtPath = "UI/Battle/BuildingShop/";
        private const int PageSize = 4;
        private static readonly Color Ivory = new Color32(249, 240, 219, 255);
        private static readonly Color Ink = new Color32(54, 62, 73, 255);
        private static readonly Color Gold = new Color32(226, 201, 153, 255);
        private static readonly Color Pale = new Color32(205, 211, 216, 255);
        private static readonly Color MutedInk = new Color32(104, 94, 78, 255);
        private static readonly Color DisabledButton = new Color32(165, 172, 178, 255);
        private static readonly Color[] RarityColors =
        {
            new Color32(101, 114, 134, 255), new Color32(79, 135, 117, 255),
            new Color32(78, 123, 169, 255), new Color32(129, 103, 163, 255),
            new Color32(168, 116, 70, 255),
        };

        [SerializeField] private RectTransform _header, _tabs, _rows, _detail, _footer;
        [SerializeField] private CanvasGroup _fade;

        private readonly Row[] _slots = new Row[PageSize];
        private readonly Image[] _stars = new Image[5];
        private IReadOnlyList<Offer> _goods, _upgrades;
        private Offer _selected, _dragged;
        private int _page;
        private bool _showUpgrades, _built, _hasRestock;
        private int _restockSeconds = -1;
        private Vector2 _panelOffset;
        private RectTransform _canvas;
        private float _openTime, _closeTime, _selectionTime, _pageTime;
        private float _flight = 1f;
        private bool _closing, _animateChanges;
        private RectTransform _receipt;
        private Image _receiptArt, _receiptPlate;
        private CanvasGroup _receiptFade;
        private Vector3 _receiptFrom, _receiptTo;
        private Sprite _rowArt, _rowSelectedArt, _mora, _capsule, _heroArt, _crest;
        private Button _goodsTab, _upgradesTab, _buy, _inspect, _previous, _next;
        private Label _title, _heroName, _heroCategory, _refill, _buyLabel, _summary, _hint;
        private TextMeshProUGUI _balance, _stockAmount, _buyCost, _pageNumber;
        private Image _hero, _portrait, _buyCoin;
        private RectTransform _goodsSummary, _ghost;
        private Image _ghostPlate, _ghostArt;
        private TMP_FontAsset _font, _fontFallback;

        internal event Action CloseRequested;
        internal event Action<Offer> PurchaseRequested;
        internal event Action<Offer> DetailRequested;
        internal event Action<Offer, PointerEventData> DropRequested;
        internal Func<bool> CanUseOffers;

        internal static Sprite Crest() => Resources.Load<Sprite>(ArtPath + "crest");
        internal static Sprite Banner() => Resources.Load<Sprite>(ArtPath + "banner");
        internal bool IsDragging => _dragged != null;
        internal bool IsOpen => gameObject.activeInHierarchy && !_closing;
        internal Offer Dragged => _dragged;
        internal Vector2 DragScreenPoint { get; private set; }
        internal bool Contains(Vector2 point, Camera camera) =>
            RectTransformUtility.RectangleContainsScreenPoint((RectTransform)transform, point, camera);

        internal void Show(TextEntry title, IReadOnlyList<Offer> goods, IReadOnlyList<Offer> upgrades)
        {
            gameObject.SetActive(true);
            if (!_built) Build();
            transform.SetAsLastSibling();
            _closing = false;
            _fade.blocksRaycasts = true;
            _fade.interactable = true;
            _openTime = 0f;
            _closeTime = 0f;
            _animateChanges = false;
            CancelDrag();
            _goods = goods;
            _upgrades = upgrades;
            _selected = null;
            _title.Set(title);
            _goodsTab.gameObject.SetActive(goods.Count > 0);
            _upgradesTab.gameObject.SetActive(upgrades.Count > 0);
            ((RectTransform)_upgradesTab.transform).anchoredPosition = new Vector2(goods.Count > 0 ? 224f : 0f, 0f);
            SetSection(goods.Count == 0);
            _fade.alpha = 0f;
            FitPanel();
        }

        internal void Hide(bool immediately)
        {
            CancelDrag();
            if (!gameObject.activeSelf || !_built) return;
            _closing = true;
            _closeTime = 0f;
            _fade.blocksRaycasts = _fade.interactable = false;
            if (immediately) gameObject.SetActive(false);
        }

        internal void ShowReceipt(CardId id, Vector3 handDestination)
        {
            if (!IsOpen || _receipt == null || _goods == null) return;
            Offer offer = null;
            foreach (var candidate in _goods)
                if (candidate.card == id) { offer = candidate; break; }
            if (offer == null) return;
            _receiptFrom = _portrait.rectTransform.position;
            foreach (var row in _slots)
                if (row.offer == offer && row.input.gameObject.activeInHierarchy) { _receiptFrom = row.icon.transform.position; break; }
            _receiptTo = handDestination;
            _receiptArt.sprite = offer.art;
            _receiptPlate.color = Rarity(offer);
            _receipt.position = _receiptFrom;
            _receipt.localScale = Vector3.one * .67f;
            _receiptFade.alpha = 1f;
            _receipt.gameObject.SetActive(true);
            _receipt.SetAsLastSibling();
            _flight = 0f;
        }

        internal void Refresh(int mora, bool restocks, int restockSeconds)
        {
            if (!_built) return;
            _hasRestock = restocks;
            _restockSeconds = restockSeconds;
            SetNumber(_balance, mora.ToString("N0"));
            foreach (var row in _slots) RefreshRow(row);
            RefreshSelection();
            _animateChanges = true;
        }

        private void LateUpdate()
        {
            if (!_built) return;
            float dt = Time.unscaledDeltaTime;
            _openTime += dt;
            _selectionTime += dt;
            _pageTime += dt;
            if (_closing)
            {
                _closeTime += dt;
                if (_closeTime >= .18f) { gameObject.SetActive(false); return; }
            }
            FitPanel();
            float unveil = BuildingMotion.Smooth(_openTime / .23f);
            _fade.alpha = unveil * (1f - BuildingMotion.Smooth(_closeTime / .18f));
            float portraitSettle = BuildingMotion.Smooth(_selectionTime / .23f);
            _portrait.rectTransform.localScale = Vector3.one * Mathf.Lerp(.94f, 1f, portraitSettle);
            _portrait.color = new Color(1f, 1f, 1f, Mathf.Lerp(.52f, 1f, portraitSettle));
            for (int i = 0; i < _slots.Length; i++)
            {
                var row = _slots[i];
                float arrive = BuildingMotion.Smooth((Mathf.Min(_openTime, _pageTime) - i * .018f) / .16f);
                row.motion.alpha = arrive;
                row.stampTime += dt;
                if (row.offer != null && row.stampTime < .54f)
                {
                    float t = row.stampTime / .54f;
                    Color color = Color.Lerp(Color.white, Gold, (1f - t) * .76f);
                    row.plate.color = color;
                    row.plate.rectTransform.localScale = Vector3.one * (1f + Mathf.Sin(t * Mathf.PI) * .12f);
                }
                else if (row.offer != null)
                {
                    row.plate.color = Rarity(row.offer);
                    row.plate.rectTransform.localScale = Vector3.one;
                }
            }
            if (_flight < 1f)
            {
                _flight = Mathf.Clamp01(_flight + dt / .45f);
                float f = BuildingMotion.Smooth(_flight);
                _receipt.position = Vector3.Lerp(_receiptFrom, _receiptTo, f) + Vector3.up * (Mathf.Sin(f * Mathf.PI) * 23f);
                _receipt.localScale = Vector3.one * Mathf.Lerp(.67f, .38f, f);
                _receipt.localRotation = Quaternion.Euler(0, 0, -9f * Mathf.Sin(f * Mathf.PI));
                _receiptFade.alpha = 1f - BuildingMotion.Smooth((_flight - .80f) / .2f);
                if (_flight >= 1f) _receipt.gameObject.SetActive(false);
            }
        }

        internal static float FitScale(Vector2 canvas, Vector2 panel) =>
            Mathf.Min(1f, Mathf.Min(canvas.x * .92f / panel.x, canvas.y * .62f / panel.y));

        private void FitPanel()
        {
            var rt = (RectTransform)transform;
            if (_canvas == null || _canvas.rect.width <= 0f || _canvas.rect.height <= 0f) return;
            float scale = FitScale(_canvas.rect.size, rt.rect.size);
            rt.localScale = new Vector3(scale, scale, 1f);
            float leave = BuildingMotion.Smooth(_closeTime / .18f);
            rt.anchoredPosition = (_panelOffset + Vector2.down * (16f * (1f - BuildingMotion.Smooth(_openTime / .23f)) + 14f * leave)) * scale;
        }

        #region Catalog and preview

        private IReadOnlyList<Offer> CurrentOffers => _showUpgrades ? _upgrades : _goods;

        private void SetSection(bool upgrades)
        {
            _showUpgrades = upgrades;
            SetTab(_goodsTab, !upgrades);
            SetTab(_upgradesTab, upgrades);
            _hint.Key(upgrades ? "Shop_UpgradeHint" : "Shop_GoodsHint");
            SetPage(0);
        }

        private void SetTab(Button tab, bool selected)
        {
            var img = (Image)tab.targetGraphic;
            img.color = selected ? Color.white : new Color32(103, 113, 129, 255);
            tab.GetComponentInChildren<TextMeshProUGUI>(true).color = selected ? Ink : Ivory;
        }

        private void SetPage(int page)
        {
            CancelDrag();
            _pageTime = 0f;
            var offers = CurrentOffers;
            int pageCount = Mathf.Max(1, (offers.Count + PageSize - 1) / PageSize);
            _page = page = Mathf.Clamp(page, 0, pageCount - 1);
            _previous.gameObject.SetActive(pageCount > 1);
            _next.gameObject.SetActive(pageCount > 1);
            _pageNumber.gameObject.SetActive(pageCount > 1);
            _previous.interactable = page > 0;
            _next.interactable = page + 1 < pageCount;
            SetNumber(_pageNumber, $"{page + 1} / {pageCount}");
            for (int i = 0; i < _slots.Length; i++)
            {
                int index = page * PageSize + i;
                var row = _slots[i];
                row.input.Cancel();
                row.offer = index < offers.Count ? offers[index] : null;
                row.observed = row.offer;
                row.observedStock = row.offer?.stock ?? 0;
                row.observedState = row.offer?.state ?? Availability.Locked;
                row.stampTime = 1f;
                row.input.offer = row.offer;
                row.input.gameObject.SetActive(row.offer != null);
                if (row.offer == null) continue;
                row.name.Set(row.offer.name);
                row.icon.sprite = row.offer.thumbnail;
                row.plate.color = Rarity(row.offer);
                SetNumber(row.cost, row.offer.cost.ToString("N0"));
            }
            Select(_slots[0].offer);
        }

        private void Select(Offer offer)
        {
            if (offer == null || _selected == offer) return;
            _selected = offer;
            _selectionTime = 0f;
            _heroName.Set(offer.name);
            _heroCategory.Set(offer.category);
            _hero.color = Rarity(offer);
            _portrait.sprite = offer.art;
            for (int i = 0; i < _stars.Length; i++) _stars[i].gameObject.SetActive(i < offer.stars);
            SetNumber(_buyCost, offer.cost.ToString("N0"));
            _goodsSummary.gameObject.SetActive(offer.IsGoods);
            _summary.Text.gameObject.SetActive(!offer.IsGoods);
            _inspect.gameObject.SetActive(offer.IsGoods);
            if (!offer.IsGoods) _summary.Set(offer.description);
            foreach (var row in _slots) RefreshRow(row);
            RefreshSelection();
        }

        private void RefreshRow(Row row)
        {
            var offer = row.offer;
            if (offer == null) return;
            if (_animateChanges && row.observed == offer && (offer.IsGoods
                    ? offer.stock > row.observedStock : offer.state == Availability.Bought && row.observedState != Availability.Bought))
            {
                row.stampTime = 0f;
            }
            row.observed = offer;
            row.observedStock = offer.stock;
            row.observedState = offer.state;
            bool selected = offer == _selected;
            bool available = offer.state == Availability.Available;
            row.background.sprite = selected ? _rowSelectedArt : _rowArt;
            row.name.Text.color = selected ? Ink : Ivory;
            row.caption.Text.color = selected ? MutedInk : Pale;
            row.icon.color = available ? Color.white : new Color(1f, 1f, 1f, .54f);
            row.price.interactable = available;
            row.price.targetGraphic.color = new Color(1f, 1f, 1f, selected ? .9f : .83f);
            if (offer.state == Availability.SoldOut)
            {
                row.caption.Text.color = selected ? new Color32(154, 68, 55, 255) : new Color32(236, 167, 147, 255);
                row.caption.Key("Shop_SoldOut");
            }
            else if (offer.state == Availability.Bought) row.caption.Key("Shop_Bought");
            else if (offer.state == Availability.Exclusive) row.caption.Key("Shop_Exclusive");
            else if (offer.IsGoods) row.caption.Key("Shop_StockAmount", $"{offer.stock} / {offer.capacity}");
            else row.caption.Key("Shop_Option", offer.upgrade.optionId);
        }

        private void RefreshSelection()
        {
            if (_selected == null) return;
            var offer = _selected;
            bool available = offer.state == Availability.Available;
            _buy.interactable = available;
            _buyCoin.gameObject.SetActive(available);
            _buyCost.gameObject.SetActive(available);
            var labelSize = new Vector2(available ? 184f : 330f, 75f);
            if (_buyLabel.Text.rectTransform.sizeDelta != labelSize) _buyLabel.Text.rectTransform.sizeDelta = labelSize;
            _buyLabel.Text.alignment = available ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Midline;
            switch (offer.state)
            {
                case Availability.Locked: _buyLabel.Key("Battle_PurchaseLocked", table: "PopupText"); break;
                case Availability.NoMora: _buyLabel.Key("Battle_PurchaseNoMora", table: "PopupText"); break;
                case Availability.SoldOut: _buyLabel.Key("Shop_SoldOut"); break;
                case Availability.Bought: _buyLabel.Key("Shop_Bought"); break;
                case Availability.Exclusive: _buyLabel.Key("Shop_Exclusive"); break;
                case Availability.Constructing: _buyLabel.Key("Shop_Constructing"); break;
                default: _buyLabel.Key(offer.IsGoods ? "Shop_Buy" : "Shop_Apply"); break;
            }
            if (!offer.IsGoods) return;
            SetNumber(_stockAmount, $"{offer.stock} / {offer.capacity}");
            if (!_hasRestock) _refill.Key("Shop_NoRestock");
            else if (offer.capacity > 0 && offer.stock >= offer.capacity) _refill.Key("Shop_StockFull");
            else if (_restockSeconds > 0) _refill.Key("Shop_Restock", _restockSeconds.ToString());
            else _refill.Key("Shop_RestockPending");
        }

        private static Color Rarity(Offer offer) => offer.IsGoods
            ? RarityColors[Mathf.Clamp(offer.stars - 1, 0, RarityColors.Length - 1)]
            : new Color32(87, 125, 129, 255);

        private bool CanUse() => IsOpen && (CanUseOffers?.Invoke() ?? false);

        private void Buy(Offer offer)
        {
            if (offer == null || !CanUse() || offer.state != Availability.Available) return;
            Select(offer);
            PurchaseRequested?.Invoke(offer);
        }

        internal void Inspect(Offer offer)
        {
            if (offer?.IsGoods != true || !CanUse()) return;
            Select(offer);
            DetailRequested?.Invoke(offer);
        }

        internal bool BeginDrag(Offer offer, PointerEventData data)
        {
            if (_dragged != null || offer?.IsGoods != true || offer.state != Availability.Available || !CanUse()) return false;
            Select(offer);
            _dragged = offer;
            _ghostPlate.color = Rarity(offer);
            _ghostArt.sprite = offer.art;
            _ghost.gameObject.SetActive(true);
            MoveDrag(offer, data);
            return true;
        }

        internal void MoveDrag(Offer offer, PointerEventData data)
        {
            if (_dragged != offer) return;
            DragScreenPoint = data.position;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform,
                data.position, data.pressEventCamera, out var local))
                _ghost.anchoredPosition = local + new Vector2(0f, 60f);
        }

        internal void EndDrag(Offer offer, PointerEventData data)
        {
            if (_dragged != offer) return;
            CancelDrag();
            if (CanUse() && offer.state == Availability.Available && !Contains(data.position, data.pressEventCamera))
                DropRequested?.Invoke(offer, data);
        }

        internal void CancelDrag(Offer offer = null)
        {
            if (offer != null && _dragged != offer) return;
            _dragged = null;
            if (_ghost != null) _ghost.gameObject.SetActive(false);
        }

        #endregion

        #region View construction

        private void Build()
        {
            _canvas = transform.parent as RectTransform;
            _panelOffset = ((RectTransform)transform).anchoredPosition;
            PrepareFont();
            _rowArt = Load("row");
            _rowSelectedArt = Load("row_selected");
            _capsule = Load("capsule");
            _heroArt = Load("hero");
            _crest = Crest();
            _mora = Resources.Load<Sprite>("UI/Items/mora");

            Art(_header, "Crest", 0, 0, 74, 74, _crest);
            Loc(_header, "Section", 89, -1, 800, 28, 23, Gold).Key("Shop_Title");
            _title = Loc(_header, "Building", 87, 24, 950, 56, 42, Ivory);
            var wallet = Art(_header, "Wallet", 1133, 9, 196, 56, _capsule);
            wallet.type = Image.Type.Sliced;
            wallet.color = new Color32(62, 69, 84, 255);
            Art(wallet.rectTransform, "Mora", 10, 8, 42, 40, _mora, true);
            _balance = Text(wallet.rectTransform, "Balance", 54, 0, 124, 56, 31, Ivory, TextAlignmentOptions.MidlineRight);
            MakeButton<Button>(Art(_header, "Close", 1336, -3, 76, 80, Load("close"), true), () => CloseRequested?.Invoke());

            _goodsTab = Tab("Goods", "Shop_Goods", 0, () => { if (!_showUpgrades) return; SetSection(false); });
            _upgradesTab = Tab("Upgrades", "Shop_Upgrades", 224, () => { if (_showUpgrades) return; SetSection(true); });
            _previous = PageButton("Previous", 661, true, () => SetPage(_page - 1));
            _pageNumber = Text(_tabs, "Page", 718, 0, 83, 55, 23, Pale, TextAlignmentOptions.Midline);
            _next = PageButton("Next", 803, false, () => SetPage(_page + 1));
            for (int i = 0; i < _slots.Length; i++) _slots[i] = BuildRow(i);

            Art(_detail, "Paper", 0, 0, 500, 392, Load("paper"));
            _hero = Art(_detail, "Rarity", 3, 3, 494, 222, _heroArt);
            _portrait = Art(_detail, "Portrait", 254, 16, 226, 199, null, true);
            _heroCategory = Loc(_detail, "Category", 27, 24, 228, 36, 24, Ivory);
            _heroName = Loc(_detail, "Name", 26, 60, 238, 100, 37, Color.white, wrap: true);
            var star = Resources.Load<Sprite>("UI/Backpack/star");
            for (int i = 0; i < _stars.Length; i++) _stars[i] = Art(_detail, "Star", 25 + i * 31, 172, 27, 29, star, true);

            _goodsSummary = RectAt(_detail, "SharedStock", 26, 239, 448, 106);
            Loc(_goodsSummary, "Label", 0, 0, 298, 47, 30, Ink).Key("Shop_SharedStock");
            _stockAmount = Text(_goodsSummary, "Amount", 292, 0, 156, 47, 33, Ink, TextAlignmentOptions.MidlineRight);
            _refill = Loc(_goodsSummary, "Restock", 0, 53, 268, 43, 24, MutedInk);
            _inspect = Capsule(_goodsSummary, "Inspect", 277, 52, 171, 46, () => Inspect(_selected));
            Loc((RectTransform)_inspect.transform, "Label", 0, 0, 171, 44, 24, Ink, TextAlignmentOptions.Midline).Key("Shop_Details");
            _summary = Loc(_detail, "UpgradeEffect", 26, 240, 448, 100, 29, Ink, wrap: true);

            _buy = Capsule(_detail, "Purchase", 61, 421, 378, 75, () => Buy(_selected));
            var buyRt = (RectTransform)_buy.transform;
            _buyLabel = Loc(buyRt, "Label", 24, 0, 184, 75, 34, Ink);
            _buyCoin = Art(buyRt, "Mora", 224, 19, 37, 36, _mora, true);
            _buyCost = Text(buyRt, "Cost", 267, 0, 87, 75, 31, Ink, TextAlignmentOptions.MidlineRight);
            Art(_footer, "Flourish", 0, 0, 38, 38, _crest, true);
            _hint = Loc(_footer, "GestureHint", 47, 0, 813, 38, 22, Pale);

            _ghost = RectAt((RectTransform)transform, "DragPreview", 0, 0, 118, 128);
            _ghost.anchorMin = _ghost.anchorMax = _ghost.pivot = new Vector2(.5f, .5f);
            _ghostPlate = Art(_ghost, "Frame", 0, 0, 118, 128, _heroArt);
            _ghostArt = Art(_ghost, "Art", 9, 8, 100, 112, null, true);
            _ghost.gameObject.SetActive(false);
            _receipt = RectAt(_canvas, "Confirmed building purchase", 0, 0, 118, 128);
            _receipt.pivot = new Vector2(.5f, .5f);
            _receiptPlate = Art(_receipt, "Frame", 0, 0, 118, 128, _heroArt);
            _receiptArt = Art(_receipt, "Card", 8, 8, 102, 112, null, true);
            _receiptFade = _receipt.gameObject.AddComponent<CanvasGroup>();
            _receiptFade.blocksRaycasts = _receiptFade.interactable = false;
            _receipt.gameObject.SetActive(false);
            _built = true;
        }

        private Row BuildRow(int i)
        {
            var row = new Row();
            row.background = Art(_rows, $"Offer_{i + 1}", 0, i * 104, 860, 94, _rowArt);
            row.input = MakeButton<BuildingShopOfferButton>(row.background, () => Select(row.offer));
            row.input.panel = this;
            row.motion = row.background.gameObject.AddComponent<CanvasGroup>();
            var rt = row.background.rectTransform;
            row.plate = Art(rt, "IconRarity", 14, 10, 75, 74, _heroArt);
            row.icon = Art(rt, "Icon", 17, 12, 69, 71, null, true);
            row.name = Loc(rt, "Name", 109, 10, 548, 45, 34, Ivory);
            row.caption = Loc(rt, "Caption", 110, 51, 548, 33, 23, Pale);
            row.price = Capsule(rt, "BuyAtPrice", 680, 19, 154, 58, () => Buy(row.offer));
            var price = (RectTransform)row.price.transform;
            Art(price, "Mora", 14, 11, 31, 31, _mora, true);
            row.cost = Text(price, "Price", 51, 0, 84, 54, 28, Ink, TextAlignmentOptions.MidlineRight);
            return row;
        }

        private Button Tab(string name, string key, float x, Action click)
        {
            var tab = Capsule(_tabs, name, x, 0, 210, 55, click);
            Loc((RectTransform)tab.transform, "Label", 12, 0, 186, 51, 29, Ink, TextAlignmentOptions.Midline).Key(key);
            return tab;
        }

        private Button PageButton(string name, float x, bool previous, Action click)
        {
            var button = Capsule(_tabs, name, x, 0, 57, 55, click);
            var icon = Art((RectTransform)button.transform, "Arrow", 16, 12, 24, 27,
                Resources.Load<Sprite>("UI/Lobby/icon_chevron"), true);
            icon.rectTransform.localRotation = Quaternion.Euler(0, 0, previous ? -90f : 90f);
            icon.color = Ink;
            return button;
        }

        private Button Capsule(RectTransform parent, string name, float x, float y, float w, float h, Action click)
        {
            var image = Art(parent, name, x, y, w, h, _capsule);
            if (w >= 76f)
            {
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 68f / h;
            }
            return MakeButton<Button>(image, click);
        }

        private static T MakeButton<T>(Image image, Action click) where T : Button
        {
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<T>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = new Color32(242, 242, 242, 255);
            colors.highlightedColor = colors.selectedColor = Color.white;
            colors.pressedColor = new Color32(212, 199, 170, 255);
            colors.disabledColor = DisabledButton;
            colors.colorMultiplier = 1.05f;
            colors.fadeDuration = .10f;
            button.colors = colors;
            button.onClick.AddListener(() => click());
            return button;
        }

        private static Sprite Load(string name) => Resources.Load<Sprite>(ArtPath + name);

        private static RectTransform RectAt(RectTransform parent, string name, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        private static Image Art(RectTransform parent, string name, float x, float y, float w, float h,
            Sprite sprite, bool fit = false)
        {
            var image = RectAt(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = fit;
            image.raycastTarget = false;
            return image;
        }

        private void PrepareFont()
        {
            var shared = BattleViewFactory.WorldTextFont;
            var subset = Resources.Load<Font>(ArtPath + "ShopGlyphs");
            if (subset != null) _fontFallback = TMP_FontAsset.CreateFontAsset(subset);
            if (shared == null || _fontFallback == null) return;
            // Keep the project lettering. The shop fallback fills gaps in the shipped atlas without changing other HUDs.
            _font = Instantiate(shared);
            _font.atlasPopulationMode = AtlasPopulationMode.Static;
            _font.fallbackFontAssetTable = new List<TMP_FontAsset> { _fontFallback };
        }

        private void OnDestroy()
        {
            if (_receipt != null) Release(_receipt.gameObject);
            Release(_font);
            if (_fontFallback == null) return;
            foreach (var texture in _fontFallback.atlasTextures) Release(texture);
            Release(_fontFallback.material);
            Release(_fontFallback);
        }

        private void OnDisable()
        {
            CancelDrag();
            _flight = 1f;
            if (_receipt != null) _receipt.gameObject.SetActive(false);
        }

        private static void Release(UnityEngine.Object resource)
        {
            if (resource == null) return;
            if (Application.isPlaying) Destroy(resource);
            else DestroyImmediate(resource);
        }

        private TextMeshProUGUI Text(RectTransform parent, string name, float x, float y, float w, float h,
            float size, Color color, TextAlignmentOptions align, bool wrap = false)
        {
            var text = RectAt(parent, name, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = _font != null ? _font : BattleViewFactory.WorldTextFont ?? _fontFallback;
            text.fontSize = text.fontSizeMax = size;
            text.fontSizeMin = size * .73f;
            text.enableAutoSizing = true;
            text.enableWordWrapping = wrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.alignment = align;
            text.color = color;
            text.raycastTarget = false;
            return text;
        }

        private Label Loc(RectTransform parent, string name, float x, float y, float w, float h,
            float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, bool wrap = false) =>
            new Label(Text(parent, name, x, y, w, h, size, color, align, wrap));

        private static void SetNumber(TextMeshProUGUI text, string value)
        {
            if (text.text != value) text.text = value;
        }

        private sealed class Row
        {
            internal Offer offer;
            internal Offer observed;
            internal int observedStock;
            internal Availability observedState;
            internal CanvasGroup motion;
            internal float stampTime = 1f;
            internal BuildingShopOfferButton input;
            internal Image background, plate, icon;
            internal Label name, caption;
            internal Button price;
            internal TextMeshProUGUI cost;
        }

        private sealed class Label
        {
            internal readonly TextMeshProUGUI Text;
            private readonly TextCombiner _combiner;
            private string _key, _argument, _table;

            internal Label(TextMeshProUGUI text)
            {
                Text = text;
                _combiner = text.gameObject.AddComponent<TextCombiner>();
                _combiner.textComponent = text;
            }

            internal void Set(TextEntry entry)
            {
                _key = null;
                _combiner.SetSingleEntry(entry);
            }

            internal void Key(string key, string argument = null, string table = "UIText")
            {
                if (_key == key && _argument == argument && _table == table) return;
                _key = key;
                _argument = argument;
                _table = table;
                var localized = new LocalizedString(table, key);
                if (argument != null) localized.Arguments = new object[] { argument };
                _combiner.SetSingleEntry(localized);
            }
        }

        #endregion
    }
}
