using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using GIC.Data;
using GIC.Framework;

namespace GIC.Battle
{
    /// <summary>建筑购买页的共享货仓、升级和手势支持；卡面预制体仍由 BuildingShop 分件持有。</summary>
    public partial class BattleHud
    {
        private sealed class ShopUpgradeEntry
        {
            public string optionId;
            public Button button;
            public TextMeshProUGUI label;
        }

        private UnitConfig.UnitData _shopBuildingData;
        private string _shopBuildingUnitId;
        private RectTransform _shopUpgradeRow;
        private readonly List<ShopUpgradeEntry> _shopUpgrades = new List<ShopUpgradeEntry>();
        private readonly Dictionary<ShopCardDragHandler, TextMeshProUGUI> _shopStockLabels
            = new Dictionary<ShopCardDragHandler, TextMeshProUGUI>();

        private List<CardId> ShopCardIds(UnitConfig.UnitData data)
        {
            var result = new List<CardId>();
            var cards = data?.commercialConfig?.stockCards;
            if (cards == null) return result;
            foreach (var entry in cards)
                if (entry != null && entry.card.value > 0) result.Add(entry.card);
            return result;
        }

        private BuildingStockCardState FindShopStock(CardId cardId)
        {
            var snapshot = _session?.Player?.LatestSnapshot;
            if (snapshot?.resources == null || _shopBuildingData == null) return null;
            string building = _shopBuildingData.unitName.ToString();
            foreach (var res in snapshot.resources)
            {
                if (res.playerId != _myPlayerId) continue;
                foreach (var stock in res.buildingStocks)
                {
                    if (stock.buildingUnitName != building) continue;
                    foreach (var card in stock.cards)
                        if (card.cardType == (int)cardId.cardType && card.cardValue == cardId.value) return card;
                }
            }
            return null;
        }

        private int ShopStockCount(CardId cardId) => FindShopStock(cardId)?.count ?? 0;

        private int ShopStockCap(CardId cardId)
        {
            var entries = _shopBuildingData?.commercialConfig?.stockCards;
            if (entries == null) return 0;
            int baseCap = 0;
            foreach (var entry in entries)
                if (entry.card == cardId) { baseCap = entry.stockCap; break; }
            int completed = 0;
            var snapshot = _session?.Player?.LatestSnapshot;
            if (snapshot?.units != null)
                foreach (var unit in snapshot.units)
                    if (unit.playerId == _myPlayerId && unit.unitName == _shopBuildingData.unitName.ToString()
                        && unit.isCorpse == 0 && !unit.isUnderConstruction) completed++;
            return baseCap * completed;
        }

        private TextMeshProUGUI CreateShopText(Transform parent, string name, Vector2 position,
            Vector2 size, float fontSize)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            var text = go.AddComponent<TextMeshProUGUI>();
            text.font = BattleViewFactory.WorldTextFont;
            text.fontSize = fontSize;
            text.alignment = TextAlignmentOptions.Center;
            text.color = Color.white;
            text.raycastTarget = false;
            return text;
        }

        private void EnsureShopUpgradeRow()
        {
            if (_shopUpgradeRow != null || _shopRoot == null) return;
            var go = new GameObject("UpgradeRow");
            go.transform.SetParent(_shopRoot.transform, false);
            _shopUpgradeRow = go.AddComponent<RectTransform>();
            _shopUpgradeRow.anchorMin = _shopUpgradeRow.anchorMax = new Vector2(0.5f, 0f);
            _shopUpgradeRow.pivot = new Vector2(0.5f, 0f);
            _shopUpgradeRow.anchoredPosition = new Vector2(0f, 16f);
            _shopUpgradeRow.sizeDelta = new Vector2(620f, 64f);
        }

        private void RebuildShopUpgrades()
        {
            EnsureShopUpgradeRow();
            if (_shopUpgradeRow == null) return;
            foreach (var entry in _shopUpgrades)
                if (entry.button != null) Destroy(entry.button.gameObject);
            _shopUpgrades.Clear();
            var options = _shopBuildingData?.commercialConfig?.upgrades;
            if (options == null) return;
            const float width = 190f;
            const float gap = 16f;
            for (int i = 0; i < options.Count; i++)
            {
                var option = options[i];
                if (option == null || string.IsNullOrEmpty(option.optionId)) continue;
                var go = new GameObject($"Upgrade_{option.optionId}");
                go.transform.SetParent(_shopUpgradeRow, false);
                var rt = go.AddComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(width, 52f);
                rt.anchoredPosition = new Vector2((i - (options.Count - 1) * 0.5f) * (width + gap), 0f);
                var image = go.AddComponent<Image>();
                image.color = new Color(0.16f, 0.20f, 0.27f, 0.96f);
                var button = go.AddComponent<Button>();
                button.targetGraphic = image;
                string optionId = option.optionId;
                button.onClick.AddListener(() => SubmitShopUpgrade(optionId));
                var label = CreateShopText(go.transform, "Label", Vector2.zero, new Vector2(width - 8f, 46f), 21f);
                label.text = $"{option.optionId}  {option.cost} 摩拉";
                _shopUpgrades.Add(new ShopUpgradeEntry { optionId = optionId, button = button, label = label });
            }
            RefreshShopUpgrades();
        }

        private void RefreshShopUpgrades()
        {
            UnitState state = null;
            var snapshot = _session?.Player?.LatestSnapshot;
            if (snapshot?.units != null)
                foreach (var unit in snapshot.units)
                    if (unit.unitId == _shopBuildingUnitId) { state = unit; break; }
            foreach (var entry in _shopUpgrades)
            {
                var option = _shopBuildingData?.commercialConfig?.upgrades
                    ?.Find(o => o.optionId == entry.optionId);
                bool bought = state != null && state.buildingUpgradeIds.Contains(entry.optionId);
                bool mutexLocked = false;
                if (!bought && state != null && option != null && !string.IsNullOrEmpty(option.mutexGroup))
                    foreach (var other in _shopBuildingData.commercialConfig.upgrades)
                        if (other.mutexGroup == option.mutexGroup && state.buildingUpgradeIds.Contains(other.optionId))
                            mutexLocked = true;
                bool available = state != null && !state.isUnderConstruction && !bought && !mutexLocked
                    && _myMora >= (option?.cost ?? 0);
                entry.button.interactable = available;
                entry.label.text = bought ? $"{entry.optionId}  已购买"
                    : mutexLocked ? $"{entry.optionId}  已锁定"
                    : $"{entry.optionId}  {option?.cost ?? 0} 摩拉";
            }
        }

        private void SubmitShopUpgrade(string optionId)
        {
            if (_session == null || string.IsNullOrEmpty(_shopBuildingUnitId)) return;
            _session.SubmitAction(new ActionData
            {
                playerId = _myPlayerId,
                actionType = ActionType.BuildingUpgrade,
                targetUnitId = _shopBuildingUnitId,
                buildingUpgradeId = optionId,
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
            view.gameObject.SetActive(true);
            view.Init(data);
        }

        /// <summary>单击或拖拽购买；quickPoint 非空时同拍购买并按该点打出，失败由 Host 原子回滚。</summary>
        private void SubmitShopPurchase(CardId cardId, Vector2Int? quickPoint)
        {
            if (_session == null || _shopBuildingData == null) return;
            var itemConfig = CardConfigResolver.Instance?.ItemConfig;
            if (!cardId.TryGetPurchaseCost(_unitConfig, itemConfig, out int cost)) return;
            if (IsShopCardLocked(cardId)) { ShowBattleToast("Battle_PurchaseLocked"); return; }
            if (_myMora < cost) { ShowBattleToast("Battle_PurchaseNoMora"); return; }
            if (ShopStockCount(cardId) <= 0) { ShowBattleToast("Battle_StockEmpty"); return; }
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
            _session.SubmitAction(action);
        }
    }
}
