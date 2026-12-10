using System;
using System.Collections.Generic;
using GIC.Data;
using GIC.Framework;
using GIC.Tool;
using GIC.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using UnityEngine.UI;
using ShopOffer = GIC.Battle.BuildingShopPanelView.Offer;
using ShopState = GIC.Battle.BuildingShopPanelView.Availability;

namespace GIC.Battle
{
    /// <summary>我方建筑的商店入口及当前状态绑定；实际购买、补货及升级仍由战斗权威端结算。</summary>
    public partial class BattleHud
    {
        private BuildingShopPanelView _shopView;
        private UnitConfig.UnitData _shopBuildingData;
        private string _shopBuildingUnitId;
        private bool _shopDetailOpen;
        private readonly List<ShopOffer> _shopGoods = new List<ShopOffer>();
        private readonly List<ShopOffer> _shopUpgrades = new List<ShopOffer>();
        private readonly List<CardId> _purchaseReceipts = new List<CardId>();
        private int _shownShopMora = -1, _shownRestockSeconds = -1;

        private bool BuildingShopOpen => _shopView != null && _shopView.IsOpen;
        private bool CanUseBuildingShop => BuildingShopOpen && !CombatInputBlocked && !HandCardDetailOpen && !PopupOpen;

        private void TryOpenBuildingShop(string unitId)
        {
            if (_session?.Phase != BattlePhase.Selecting) return;
            var state = FindShopBuilding(unitId);
            if (state == null || state.isCorpse != 0 || state.playerId != _myPlayerId
                || !Enum.TryParse(state.unitName, out UnitName unitName)) return;
            var data = _unitConfig?.GetUnitData(unitName);
            if (data == null || data.unitType != UnitType.Building || data.commercialConfig == null) return;

            BuildShopOffers(data);
            if (_shopGoods.Count == 0 && _shopUpgrades.Count == 0) return;
            if (_shopView == null) BuildBuildingShop();
            if (_shopView == null) return;
            _shopBuildingData = data;
            _shopBuildingUnitId = unitId;
            _shownShopMora = _shownRestockSeconds = -1;
            _shopView.Show(data.GetNameEntry(), _shopGoods, _shopUpgrades);
            RefreshShopAffordability();
            ApplyStateVisibility(); // 面板激活后，手牌要保持可见以便接收拖入购买。
        }

        private void BuildBuildingShop()
        {
            var prefab = Resources.Load<GameObject>("Prefabs/Battle/BuildingShopPanel");
            if (CanvasRect == null) return;
            if (prefab == null || !prefab.TryGetComponent<BuildingShopPanelView>(out var view))
            {
                GICLog.Warn("[BuildingShop] 缺少 BuildingShopPanel 预制体或视图组件");
                return;
            }
            _shopView = Instantiate(view, CanvasRect, false);
            _shopView.CloseRequested += DismissBuildingShop;
            _shopView.PurchaseRequested += PurchaseShopOffer;
            _shopView.DetailRequested += offer => OpenShopCardDetail(offer.card);
            _shopView.DropRequested += DropShopOffer;
            _shopView.CanUseOffers = () => CanUseBuildingShop;
        }

        private void BuildShopOffers(UnitConfig.UnitData building)
        {
            _shopGoods.Clear();
            _shopUpgrades.Clear();
            var config = building.commercialConfig;
            var itemConfig = CardConfigResolver.Instance?.ItemConfig;
            var fallback = BuildingShopPanelView.Crest();
            if (config.stockCards != null)
                foreach (var entry in config.stockCards)
                {
                    if (entry == null || !entry.card.TryGetPurchaseCost(_unitConfig, itemConfig, out int cost)) continue;
                    var offer = new ShopOffer { card = entry.card, cost = cost, capacityPerBuilding = entry.stockCap };
                    if (entry.card.cardType == CardType.Unit)
                    {
                        var unit = _unitConfig.GetUnitData(entry.card.AsUnitName());
                        offer.name = unit.GetNameEntry();
                        offer.category = unit.unitType.GetEntry();
                        offer.stars = unit.starLevel;
                        offer.art = unit.GetCard(0) ?? unit.立牌图 ?? unit.avatar;
                        if (offer.art == null && unit.unitName == UnitName.FavoniusBanner) offer.art = BuildingShopPanelView.Banner();
                        offer.art ??= fallback;
                        offer.thumbnail = unit.avatar != null ? unit.avatar : offer.art;
                    }
                    else
                    {
                        var item = itemConfig.GetItemData(entry.card.AsItemName());
                        offer.name = item.itemID.GetEntry();
                        offer.category = item.subType.GetEntry();
                        offer.stars = item.starLevel;
                        offer.thumbnail = offer.art = item.GetIcon(0) ?? fallback;
                    }
                    _shopGoods.Add(offer);
                }
            if (config.upgrades == null) return;
            foreach (var option in config.upgrades)
            {
                if (option == null || string.IsNullOrEmpty(option.optionId)) continue;
                string key = option.effect != BuildingUpgradeEffectKind.None && Enum.IsDefined(typeof(BuildingUpgradeEffectKind), option.effect)
                    ? "Shop_Upgrade_" + option.effect : "Shop_Upgrade_Generic";
                _shopUpgrades.Add(new ShopOffer
                {
                    upgrade = option,
                    name = ShopText(key),
                    category = ShopText("Shop_Upgrades"),
                    description = ShopText(key + "_Desc"),
                    art = fallback,
                    thumbnail = fallback,
                    cost = option.cost,
                });
            }
        }

        private static TextEntry ShopText(string key) => new TextEntry(new LocalizedString("UIText", key));

        private void RefreshShopAffordability()
        {
            if (!BuildingShopOpen) return;
            var building = FindShopBuilding(_shopBuildingUnitId);
            if (building == null || building.isCorpse != 0 || building.playerId != _myPlayerId)
            {
                DismissBuildingShop();
                return;
            }
            var stock = FindShopWarehouse();
            int completed = CompletedShopBuildings();
            int mora = MyMora;
            bool changed = _shownShopMora != mora;
            foreach (var offer in _shopGoods)
            {
                int count = ShopStockCount(stock, offer.card), capacity = offer.capacityPerBuilding * completed;
                var state = IsShopCardLocked(offer.card) ? ShopState.Locked
                    : count <= 0 ? ShopState.SoldOut
                    : mora < offer.cost ? ShopState.NoMora : ShopState.Available;
                changed |= offer.stock != count || offer.capacity != capacity || offer.state != state;
                offer.stock = count;
                offer.capacity = capacity;
                offer.state = state;
            }
            foreach (var offer in _shopUpgrades)
            {
                var state = ShopUpgradeAvailability(building, offer.upgrade);
                changed |= state != offer.state;
                offer.state = state;
            }
            bool restocks = _shopBuildingData.commercialConfig.restockIntervalSeconds > 0;
            int currentTick = _session.Sim.CurrentTick;
            int remainingTicks = stock != null ? Mathf.Max(0, stock.nextRestockTick - currentTick) : 0;
            int seconds = Mathf.CeilToInt((float)remainingTicks / BattleMetrics.TicksPerSecond);
            if (!changed && _shownRestockSeconds == seconds) return;
            _shownShopMora = mora;
            _shownRestockSeconds = seconds;
            _shopView.Refresh(mora, restocks, seconds);
        }

        private void PurchaseShopOffer(ShopOffer offer)
        {
            if (offer.IsGoods) SubmitShopPurchase(offer.card, null);
            else SubmitShopUpgrade(offer.upgrade);
        }

        private void DropShopOffer(ShopOffer offer, PointerEventData data)
        {
            if (!CanUseBuildingShop || PointerLost(data.pointerId)) return;
            if (_handCardsRect != null && _handCardsRect.gameObject.activeInHierarchy && CanvasRect != null
                && IsPointerNearHand(CanvasRect, data.position))
            {
                SubmitShopPurchase(offer.card, null);
                return;
            }
            // 不能把遮挡界面的屏幕位置投射到下方棋盘并误买。
            if (data.pointerCurrentRaycast.module is GraphicRaycaster || offer.card.cardType != CardType.Unit) return;
            if (_camera != null && _board?.Map != null && TryPickBoardCm(data.position, out var point, out bool onBoard) && onBoard)
                SubmitShopPurchase(offer.card, point);
        }

        private void DismissBuildingShop()
        {
            CloseBuildingShop(animate: true);
            ApplyStateVisibility();
        }

        private void CloseBuildingShop(bool animate = false)
        {
            if (_shopView != null) _shopView.Hide(immediately: !animate);
            if (_shopDetailOpen && _handCardDetailSource == null && HandCardDetailOpen)
            {
                if (PopupOpen) ClosePopup();
                CloseHandCardDetail();
            }
            _shopDetailOpen = false;
            _purchaseReceipts.Clear();
            _shopBuildingUnitId = null;
            _shopBuildingData = null;
        }

        private void OnBuildingPurchaseConfirmed(string owner, UnitName seller, CardId card)
        {
            if (owner == _myPlayerId && BuildingShopOpen && _shopBuildingData?.unitName == seller)
                _purchaseReceipts.Add(card);
        }

        private void PlayPendingPurchaseReceipts()
        {
            if (_purchaseReceipts.Count == 0) return;
            if (BuildingShopOpen && _handCardsRect != null)
            {
                foreach (var card in _purchaseReceipts)
                {
                    Vector3 destination = _handCardsRect.TransformPoint(_handCardsRect.rect.center);
                    foreach (var slot in _handCardSlots)
                        if (slot.isUnit == (card.cardType == CardType.Unit) && slot.unitValue == card.value
                            && slot.source == (int)HandCardSource.PurchasedFreeDeploy && slot.rt != null)
                        {
                            destination = slot.rt.TransformPoint(slot.rt.rect.center);
                            break;
                        }
                    _shopView.ShowReceipt(card, destination);
                    UiSfx.Play(UiSfxKind.CardFlip, .42f);
                }
            }
            _purchaseReceipts.Clear();
        }
    }
}
