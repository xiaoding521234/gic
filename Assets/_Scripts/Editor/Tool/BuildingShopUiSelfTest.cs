using System;
using System.Linq;
using GIC.Battle;
using GIC.Data;
using GIC.Tool;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Offer = GIC.Battle.BuildingShopPanelView.Offer;
using State = GIC.Battle.BuildingShopPanelView.Availability;

namespace GIC.Editor
{
    internal static class BuildingShopUiSelfTest
    {
        [MenuItem("Tools/TG/\u6218\u6597/\u5efa\u7b51\u5546\u5e97\u754c\u9762\u56de\u5f52")]
        public static void Run()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Exit Play Mode before checking shop assets.");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Prefabs/Battle/BuildingShopPanel.prefab")
                ?.GetComponent<BuildingShopPanelView>();
            Require(prefab != null && !prefab.gameObject.activeSelf && prefab.GetComponent<Image>()?.sprite != null,
                "Shop prefab or shell sprite was not wired.");
            foreach (string art in new[] { "banner", "capsule", "close", "crest", "hero", "paper", "row", "row_selected" })
                Require(Resources.Load<Sprite>("UI/Battle/BuildingShop/" + art) != null, "Missing shop art: " + art);

            var canvas = new GameObject("Shop UI test", typeof(RectTransform), typeof(Canvas));
            try
            {
                var view = UnityEngine.Object.Instantiate(prefab, canvas.transform, false);
                VerifyLayout((RectTransform)view.transform);
                VerifyOffers(view);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(canvas);
            }
            Debug.Log("[GIC.BuildingShop] PASS: assets, landscape fit, pagination, availability, and gesture isolation.");
        }

        private static void VerifyLayout(RectTransform root)
        {
            foreach (var screen in new[] { new Vector2(2560, 1440), new Vector2(1066, 800), new Vector2(1730, 744) })
            {
                float scale = BuildingShopPanelView.FitScale(screen, root.rect.size);
                float width = root.rect.width * scale;
                float height = root.rect.height * scale;
                Require(scale > 0 && width <= screen.x * .92f + 1f && height <= screen.y * .62f + 1f,
                    "Shop obscures the hand or board at " + screen);
            }
        }

        private static void VerifyOffers(BuildingShopPanelView view)
        {
            var goods = Enumerable.Range(0, 5).Select(i => MakeOffer("Goods " + i)).ToArray();
            var upgrade = MakeOffer("Upgrade");
            upgrade.upgrade = new BuildingUpgradeConfig { optionId = "A", cost = 10 };
            upgrade.state = State.Constructing;
            var title = new TextEntry(null, "Shop test");
            int purchases = 0, details = 0, drops = 0;
            Offer lastPurchase = null;
            view.CanUseOffers = () => true;
            view.PurchaseRequested += offer => { purchases++; lastPurchase = offer; };
            view.DetailRequested += _ => details++;
            view.DropRequested += (_, __) => drops++;
            view.Show(title, goods, new[] { upgrade });

            Button Buy() => view.transform.Find("Detail/Purchase").GetComponent<Button>();
            var row = view.transform.Find("OfferRows/Offer_1").GetComponent<BuildingShopOfferButton>();
            var price = row.transform.Find("BuyAtPrice").GetComponent<Button>();
            row.onClick.Invoke();
            Require(purchases == 0, "Selecting the row purchased it.");
            price.onClick.Invoke();
            Require(purchases == 1 && lastPurchase == goods[0], "Price shortcut did not purchase the matching item.");

            var pointer = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                eligibleForClick = true,
                position = new Vector2(-10000, -10000),
            };
            row.OnBeginDrag(pointer);
            Require(view.IsDragging && !pointer.eligibleForClick, "A drag also qualified as a click.");
            row.OnEndDrag(pointer);
            Require(!view.IsDragging && drops == 1 && purchases == 1, "Drag did not resolve exactly one drop.");

            pointer.eligibleForClick = true;
            row.OnBeginDrag(pointer);
            row.Cancel();
            row.OnEndDrag(pointer);
            Require(!view.IsDragging && drops == 1, "Canceling a drag still resolved a drop.");

            goods[0].state = State.SoldOut;
            view.Refresh(100, true, 5);
            Require(!price.interactable && !Buy().interactable, "Sold-out offer remained purchasable.");
            view.Inspect(goods[0]);
            pointer.eligibleForClick = true;
            row.OnBeginDrag(pointer);
            Require(details == 1 && !view.IsDragging && purchases == 1, "Sold-out offers must allow details, but not purchases.");

            view.transform.Find("Tabs/Next").GetComponent<Button>().onClick.Invoke();
            Require(row.offer == goods[4] && !view.transform.Find("OfferRows/Offer_2").gameObject.activeSelf,
                "Pagination clipped or retained an old row.");
            Buy().onClick.Invoke();
            Require(purchases == 2 && lastPurchase == goods[4], "Main purchase button used a stale offer.");

            view.Show(title, Array.Empty<Offer>(), new[] { upgrade });
            Require(!view.transform.Find("Tabs/Goods").gameObject.activeSelf && row.offer == upgrade && !Buy().interactable,
                "Upgrade-only shop or construction gate is broken.");
            upgrade.state = State.Available;
            view.Refresh(100, false, 0);
            Buy().onClick.Invoke();
            Require(purchases == 3 && lastPurchase == upgrade, "Upgrade was not routed to the purchase callback.");
        }

        private static Offer MakeOffer(string name) => new Offer
        {
            card = new CardId(UnitName.FavoniusBanner),
            name = new TextEntry(null, name),
            category = new TextEntry(null, "Category"),
            description = new TextEntry(null, "Description"),
            art = BuildingShopPanelView.Banner(),
            thumbnail = BuildingShopPanelView.Banner(),
            stock = 1, capacity = 3, cost = 10, stars = 2,
        };

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
