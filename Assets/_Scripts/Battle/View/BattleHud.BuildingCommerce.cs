using GIC.Data;
using GIC.Framework;
using UnityEngine;
using ShopState = GIC.Battle.BuildingShopPanelView.Availability;

namespace GIC.Battle
{
    public partial class BattleHud
    {
        private UnitState FindShopBuilding(string id)
        {
            var units = _session?.Player?.LatestSnapshot?.units;
            if (units != null)
                foreach (var unit in units)
                    if (unit.unitId == id) return unit;
            return null;
        }

        private BuildingStockState FindShopWarehouse()
        {
            var resources = _session?.Player?.LatestSnapshot?.resources;
            if (resources == null || _shopBuildingData == null) return null;
            string buildingName = _shopBuildingData.unitName.ToString();
            foreach (var resource in resources)
                if (resource.playerId == _myPlayerId && resource.buildingStocks != null)
                    foreach (var stock in resource.buildingStocks)
                        if (stock.buildingUnitName == buildingName) return stock;
            return null;
        }

        private static int ShopStockCount(BuildingStockState stock, CardId id)
        {
            if (stock?.cards != null)
                foreach (var card in stock.cards)
                    if (card.cardType == (int)id.cardType && card.cardValue == id.value) return card.count;
            return 0;
        }

        private int CompletedShopBuildings()
        {
            var units = _session?.Player?.LatestSnapshot?.units;
            if (units == null) return 0;
            string name = _shopBuildingData.unitName.ToString();
            int count = 0;
            foreach (var unit in units)
                if (unit.playerId == _myPlayerId && unit.unitName == name && unit.isCorpse == 0 && !unit.isUnderConstruction)
                    count++;
            return count;
        }

        /// <summary>客户端使用自己的收藏预检；房主仍按该座位开局时登记的许可校验。</summary>
        private bool IsShopCardLocked(CardId cardId)
        {
            if (!cardId.RequiresPurchaseUnlock(_unitConfig)) return false;
            var save = _saveManager?.CurrentSave;
            if (save != null)
                foreach (int ownedId in save.EnumerateOwnedUnitIds())
                    if (ownedId == cardId.value) return false;
            return true;
        }

        private ShopState ShopUpgradeAvailability(UnitState building, BuildingUpgradeConfig option)
        {
            if (building == null || building.isCorpse != 0 || building.isUnderConstruction) return ShopState.Constructing;
            var purchased = building.buildingUpgradeIds;
            if (purchased.Contains(option.optionId)) return ShopState.Bought;
            if (!string.IsNullOrEmpty(option.mutexGroup))
                foreach (var other in _shopUpgrades)
                    if (other.upgrade.mutexGroup == option.mutexGroup && purchased.Contains(other.upgrade.optionId))
                        return ShopState.Exclusive;
            return _myMora < option.cost ? ShopState.NoMora : ShopState.Available;
        }

        private void SubmitShopUpgrade(BuildingUpgradeConfig option)
        {
            if (!CanUseBuildingShop || ShopUpgradeAvailability(FindShopBuilding(_shopBuildingUnitId), option) != ShopState.Available)
                return;
            _session.SubmitAction(new ActionData
            {
                playerId = _myPlayerId,
                actionType = ActionType.BuildingUpgrade,
                targetUnitId = _shopBuildingUnitId,
                buildingUpgradeId = option.optionId,
            });
        }

        private void OpenShopCardDetail(CardId cardId)
        {
            var view = EnsureHandCardDetail();
            if (view == null) return;
            var data = new SaveCardData();
            if (cardId.cardType == CardType.Unit) data.SaveUnit(cardId.AsUnitName(), 1);
            else data.SaveItem(cardId.AsItemName(), 1);
            _handCardDetailSource = null;
            _shopDetailOpen = true;
            view.transform.SetAsLastSibling();
            if (_handStatsPanel != null) _handStatsPanel.transform.SetAsLastSibling();
            view.gameObject.SetActive(true);
            view.Init(data);
        }

        /// <summary>单击或拖拽购买；quickPoint 非空时同拍购买并按该点打出，失败由 Host 原子回滚。</summary>
        private void SubmitShopPurchase(CardId cardId, Vector2Int? quickPoint)
        {
            if (!CanUseBuildingShop || _shopBuildingData == null) return;
            var itemConfig = CardConfigResolver.Instance?.ItemConfig;
            if (!cardId.TryGetPurchaseCost(_unitConfig, itemConfig, out int cost)) return;
            if (IsShopCardLocked(cardId)) { ShowBattleToast("Battle_PurchaseLocked"); return; }
            if (_myMora < cost) { ShowBattleToast("Battle_PurchaseNoMora"); return; }
            if (ShopStockCount(FindShopWarehouse(), cardId) <= 0) { ShowBattleToast("Battle_StockEmpty"); return; }
            var action = new ActionData
            {
                playerId = _myPlayerId,
                actionType = ActionType.BuyCard,
                buyCardType = (int)cardId.cardType,
                buyCardValue = cardId.value,
                buyBuildingUnitName = (int)_shopBuildingData.unitName,
            };
            if (quickPoint.HasValue)
            {
                action.deployAfterPurchase = true;
                action.deployAtPoint = true;
                action.deployX = quickPoint.Value.x;
                action.deployZ = quickPoint.Value.y;
                action.deployCell = BattleCell.FromCm(action.deployX, action.deployZ);
                var data = _unitConfig?.GetUnitData(cardId.AsUnitName());
                var target = FindUpgradeTarget(data);
                if (target != null)
                {
                    action.targetUnitId = target.GetUnitComponent<UnitIdentity>()?.UnitID;
                    action.constellationLevel = target.ConstellationLevel + 1;
                    var next = ConstellationRules.PreferredOption(ConstellationRules.NextOptions(target));
                    if (next != null) action.constellationChoice = (int)next.skill.data.skillID;
                }
                else if (data != null && data.IsCharacter && data.starLevel >= 3)
                {
                    var snapshot = _session.Player?.LatestSnapshot;
                    if (snapshot?.units != null)
                        foreach (var unit in snapshot.units)
                            if (unit.playerId == _myPlayerId && unit.unitName == data.unitName.ToString()
                                && unit.isSoul == 0)
                            {
                                action.targetUnitId = unit.unitId;
                                action.constellationLevel = unit.constellation + 1;
                                var next = ConstellationRules.PreferredOption(
                                    data.GetConstellationOptions(action.constellationLevel));
                                if (next != null) action.constellationChoice = (int)next.skill.data.skillID;
                                break;
                            }
                }
                if (string.IsNullOrEmpty(action.targetUnitId))
                {
                    var preferred = ConstellationRules.PreferredOption(data?.GetConstellationOptions(0));
                    if (preferred != null) action.constellationChoice = (int)preferred.skill.data.skillID;
                }
            }
            if (!_session.SubmitAction(action) && quickPoint.HasValue)
                ShowBattleToast("Battle_DeployUnavailable");
        }
    }
}
