using System;
using System.Collections.Generic;
using System.Linq;
using GIC.Battle;
using GIC.Data;
using GIC.Framework;
using UnityEditor;
using UnityEngine;

namespace GIC.Editor
{
    public static partial class ReplayRunner
    {
        [MenuItem("Tools/TG/循环牌库自检")]
        private static void RunDeckRotationMenu()
        {
            CheckDeckRotation();
            Debug.Log("[GIC.DeckRotation] PASS");
        }

        internal static void CheckDeckRotation()
        {
            EnsureEditorConfigs();
            CheckBeltOrder();
            CheckSavedCardOrder();
            CheckDeckActionBatch();
            CheckEquipAction();
            CheckCoreProduction();
            CheckPaidProduction();
        }

        private static void CheckBeltOrder()
        {
            var belt = new BattleCardBelt();
            var amber = new CardId(UnitName.Amber);
            belt.Append(amber, 1, 0, HandCardSource.InitialInfinite);
            belt.Append(UnitName.Kaeya, 1, 0, HandCardSource.InitialInfinite);
            belt.Append(ItemName.Apple, 1, 0, HandCardSource.Regular);
            Expect(belt.Dealt.Count == 0, "未发的牌不应直接入手");
            belt.DealIfEmpty();
            var first = belt.Dealt[0];
            int group = belt.Group;
            Expect(belt.Dealt.Count == 2 && belt.Play(first, consume: false)
                && belt.Dealt[0].AsCardId() == (CardId)ItemName.Apple
                && belt.Dealt[1] == first && belt.FindDealt(first.instanceId, group) == null,
                "奇数张必须从牌头补齐；实例仍在也不能重用旧组输入");
            var dealt = belt.Dealt.ToArray();
            var next = belt.Cards[1];
            Expect(belt.Reorder(next.instanceId, first.instanceId) && belt.Dealt.SequenceEqual(dealt),
                "重排不得替换当前两张");
            belt.Append(ItemName.Apple, 1, 0, HandCardSource.Regular);
            Expect(belt.Cards.Last().instanceId != dealt[0].instanceId && belt.Dealt.SequenceEqual(dealt),
                "同名新牌必须是独立实例并追加到尾");
            Expect(!belt.RemoveMaterial(ItemName.Apple, 1, 0, HandCardSource.Regular, dealt[0].instanceId)
                && belt.Materials.Count == 1, "技能材料不能改动本组两张");
            Expect(belt.Alchemize(first, 15, BattleSimState.AlchemyCooldownTicks)
                && !belt.Cards.Contains(first) && belt.AlchemyReadyTick == 115, "炼金必须销毁精确卡实例并开始五秒冷却");
            Expect(!belt.Alchemize(belt.Dealt[0], 114, BattleSimState.AlchemyCooldownTicks), "冷却最后一拍不能炼金");
            var export = JsonUtility.FromJson<BattleDeckState>(JsonUtility.ToJson(belt.Capture()));
            Expect(BattleCardBelt.TryRestore(export, out var restore) && restore.AddToHash(13) == belt.AddToHash(13),
                "快照往返必须保留牌序、下一发位置、实例与冷却");
            Expect(restore.Alchemize(restore.Dealt[0], 115, BattleSimState.AlchemyCooldownTicks), "冷却结束当拍应可炼金");
            Expect(Enumerable.Range(1, 5).Select(BattleSimState.AlchemyMoraForStars)
                .SequenceEqual(new[] { 1, 2, 10, 20, 30 }), "炼金回收金额与星级表不符");

            var single = new BattleCardBelt();
            single.Append(amber, 1, 0, HandCardSource.InitialInfinite);
            single.DealIfEmpty();
            Expect(single.Dealt.Count == 1 && single.Play(single.Dealt[0], consume: true) && single.Dealt.Count == 0,
                "单张不显示两份实例；耗尽后发牌区为空");
            single.Append(UnitName.Kaeya, 1, 0, HandCardSource.InitialInfinite);
            single.DealIfEmpty();
            single.Append(UnitName.Amber, 1, 0, HandCardSource.InitialInfinite);
            Expect(single.Play(single.Dealt[0], false) && single.Dealt[0].AsCardId() == amber,
                "等在牌尾的指针先读续接的新卡，再绕到牌头");

            // 用户口径示例：ABCDE → 当前组 AB，操作后轮换到下一组 CD（按组成组轮换，不逐张滚动）。
            var groups = new BattleCardBelt();
            groups.Append(UnitName.Amber, 1, 0, HandCardSource.InitialInfinite);
            groups.Append(UnitName.Kaeya, 1, 0, HandCardSource.InitialInfinite);
            groups.Append(ItemName.Apple, 1, 0, HandCardSource.Regular);
            groups.Append(ItemName.Egg, 1, 0, HandCardSource.Regular);
            groups.Append(ItemName.Wheat, 1, 0, HandCardSource.Regular);
            groups.DealIfEmpty();
            var firstGroup = groups.Dealt.ToArray();
            Expect(firstGroup.Select(c => c.AsCardId()).SequenceEqual(new CardId[] { amber, UnitName.Kaeya }),
                "首发必须是完整的一组 AB");
            Expect(groups.Play(firstGroup[0], consume: true)
                && groups.Dealt.Select(c => c.AsCardId()).SequenceEqual(new CardId[] { ItemName.Apple, ItemName.Egg }),
                "操作后必须整组轮换到 CD，而不是逐张推进");

            BattleCardBelt NewPriorityBelt()
            {
                var result = new BattleCardBelt();
                foreach (var id in new CardId[] { amber, UnitName.Kaeya, ItemName.Apple,
                    ItemName.Egg, ItemName.Wheat, ItemName.BaronBunny })
                    result.Append(id, 1, 0, HandCardSource.InitialInfinite);
                result.DealIfEmpty();
                return result;
            }
            var priority = NewPriorityBelt();
            Expect(priority.Play(priority.Dealt[0], consume: false), "双卡插队前应轮换到 CD");
            var g = priority.Append(UnitName.GoodHunter, 1, 0, HandCardSource.Produced);
            var h = priority.Append(UnitName.AlchemyWorkshop, 1, 0, HandCardSource.Produced);
            priority.InsertPriority(new[] { g, h });
            Expect(priority.Cards.Select(card => card.AsCardId()).SequenceEqual(new CardId[] { amber,
                    UnitName.Kaeya, UnitName.GoodHunter, UnitName.AlchemyWorkshop, ItemName.Apple,
                    ItemName.Egg, ItemName.Wheat, ItemName.BaronBunny })
                && priority.Dealt.Select(card => card.AsCardId()).SequenceEqual(
                    new CardId[] { UnitName.GoodHunter, UnitName.AlchemyWorkshop }),
                "双卡插队必须为 ABGHCDEF，且当前手牌是 GH");
            var singlePriority = NewPriorityBelt();
            Expect(singlePriority.Play(singlePriority.Dealt[0], consume: false), "单卡插队前应轮换到 CD");
            var only = singlePriority.Append(UnitName.GoodHunter, 1, 0, HandCardSource.Produced);
            singlePriority.InsertPriority(new[] { only });
            Expect(singlePriority.Cards.Select(card => card.AsCardId()).SequenceEqual(new CardId[] { amber,
                    UnitName.Kaeya, UnitName.GoodHunter, ItemName.Apple, ItemName.Egg,
                    ItemName.Wheat, ItemName.BaronBunny })
                && singlePriority.Dealt.Select(card => card.AsCardId()).SequenceEqual(
                    new CardId[] { UnitName.GoodHunter, ItemName.Apple }),
                "单卡插队必须为 ABGCDEF，且当前手牌是 GC");

            // 摩拉/体力等无功能物品卡也进入牌库，按「叠卡」显示真实数量，可被炼金逐张过牌。
            var currency = new BattleCardBelt();
            currency.Append(ItemName.Mora, 100, 0, HandCardSource.Regular);
            currency.Append(ItemName.Stamina, 60, 0, HandCardSource.Regular);
            Expect(currency.Cards.Count == 2 && currency.Cards[0].count == 100
                && currency.Cards[1].count == 60,
                "货币卡必须以叠卡入牌库（摩拉 100/体力 60），不能复制成上百个卡位");
            currency.DealIfEmpty();
            var currencyExport = JsonUtility.FromJson<BattleDeckState>(JsonUtility.ToJson(currency.Capture()));
            Expect(BattleCardBelt.TryRestore(currencyExport, out var currencyRestore)
                && currencyRestore.Dealt.Count == 2 && currencyRestore.Cards[0].count == 100,
                "货币叠卡的数量必须能进入并恢复牌库快照");
            Expect(currencyRestore.Alchemize(currencyRestore.Dealt[0], 0, BattleSimState.AlchemyCooldownTicks)
                && currencyRestore.Cards[0].count == 99 && currencyRestore.Group == 2,
                "炼金一次只烧 1 张（100→99）并轮换本组，不能整叠蒸发");
        }

        private static void CheckSavedCardOrder()
        {
            var amber = new SaveCardData(); amber.SaveUnit(UnitName.Amber, 1);
            var kaeya = new SaveCardData(); kaeya.SaveUnit(UnitName.Kaeya, 1);
            var apple = new SaveCardData(); apple.SaveItem(ItemName.Apple, 1);
            var progress = new SaveProgress();
            progress.EnsureDecksValid();
            progress.deckCardOrders[0].cards.AddRange(new[] { kaeya.id, CardId.None, amber.id, kaeya.id });
            var restored = JsonUtility.FromJson<SaveProgress>(JsonUtility.ToJson(progress));
            var cards = new List<SaveCardData> { amber, kaeya, apple };
            CardDeck.ApplyOrder(cards, restored.deckCardOrders[0].cards);
            Expect(cards.SequenceEqual(new[] { kaeya, amber, apple }), "存档卡序须往返保序，并容忍重复与无效条目");
            Expect(DeckCodeCodec.TryDecode(DeckCodeCodec.Encode("序", cards.Select(c => c.id).ToArray()),
                    out _, out var decoded) && decoded.SequenceEqual(cards.Select(c => c.id)), "分享卡组保留发牌顺序");
        }

        private static void CheckDeckActionBatch()
        {
            const string player = AmberTickFixture.P1;
            using var host = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat, networked: true);
            using var client = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat, networked: true, host: false);
            using var replay = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat, networked: true, host: false, replay: true);
            foreach (var side in new[] { host, client, replay })
            {
                side.Sim.GainCard(player, ItemName.DandelionWine, 1);
                side.Sim.GainCard(player, ItemName.Apple, 2);
                side.Sim.GainCard(player, UnitName.Amber, 1, source: HandCardSource.InitialInfinite);
                side.Sim.DealEmptyHands();
                side.Sim.ApplyMoraDelta(player, 100);
            }
            var belt = host.Sim.DeckFor(player);
            int startGroup = belt.Group;
            int wine = belt.Dealt[0].instanceId, apple = belt.Dealt[1].instanceId;
            var use = new ActionData { actionType = ActionType.UseItem, playerId = player, cardInstanceId = wine,
                cardGroup = startGroup, useItemId = (int)ItemName.DandelionWine, targetUnitId = AmberTickFixture.Id(host.Target) };
            var burn = new ActionData { actionType = ActionType.AlchemizeCard, playerId = player,
                cardInstanceId = apple, cardGroup = startGroup };
            var reorder = new ActionData { actionType = ActionType.ReorderDeck, playerId = player,
                cardInstanceId = belt.Cards.Last().instanceId, reorderTargetCardId = belt.Cards[2].instanceId };
            Expect(host.Flow.OnSubmitAction(use) && host.Flow.OnSubmitAction(reorder), "无效用牌和重排的输入应进入确认批");
            Advance(BattleMetrics.InputDelayTicks + 1);
            Expect(belt.Group == startGroup && belt.Dealt[0].instanceId == wine && belt.Dealt[1].instanceId == apple
                && belt.Cards[2].instanceId == reorder.cardInstanceId, "失败的用牌与重排不能换组");
            use.targetUnitId = host.CasterId;
            Expect(!host.Flow.OnSubmitAction(new ActionData { actionType = ActionType.BuildingUpgrade, playerId = player })
                && !host.Flow.OnSubmitAction(BuyUnitInput(player, UnitName.FavoniusBanner)), "新局不能接纳旧建筑经营操作");
            Expect(host.Flow.OnSubmitAction(use) && host.Flow.OnSubmitAction(burn), "同批测试输入未排入");
            Advance(host.Flow.CurrentTick + BattleMetrics.InputDelayTicks + 1);
            var flag = new CardId(UnitName.FavoniusBanner);
            Expect(belt.Group == startGroup + 1 && belt.Cards.Count == 4 && belt.AlchemyReadyTick == 0
                && belt.CountProduced(flag) == 1 && belt.Cards.All(c => c.instanceId != wine),
                "首次轮换须产一面旗帜；同组晚到的炼金必须失效");
            var producedFlag = belt.Cards.First(card => card.IsProduced && card.AsCardId() == flag);
            int purchaseGroup = belt.Group, purchaseNextIndex = belt.NextIndex;
            int purchaseCost = BattleSimState.ProducedDueCost(producedFlag);
            int moraBeforePurchase = host.Sim.GetMora(player);
            var purchase = new ActionData { actionType = ActionType.PurchaseProducedCard, playerId = player,
                cardInstanceId = producedFlag.instanceId, cardGroup = purchaseGroup };
            Expect(host.Flow.OnSubmitAction(purchase), "待购卡购买未排入");
            Advance(host.Flow.CurrentTick + BattleMetrics.InputDelayTicks + 1);
            Expect(producedFlag.HasFreeDeploy && belt.CountProduced(flag) == 0
                && belt.Group == purchaseGroup && belt.NextIndex == purchaseNextIndex
                && belt.Dealt.Contains(producedFlag) && host.Sim.GetMora(player) == moraBeforePurchase - purchaseCost,
                "联机购买须扣款并转为已购卡，且不得换组或移动牌库游标");
            int rewardMora = host.Sim.GetMora(player);
            int liveApple = belt.Dealt.Single(c => c.AsItemName() == ItemName.Apple).instanceId;
            burn.cardGroup = belt.Group;
            burn.cardInstanceId = liveApple;
            Expect(host.Flow.OnSubmitAction(burn), "纯炼金未排入");
            Advance(host.Flow.CurrentTick + BattleMetrics.InputDelayTicks + 1);
            Expect(belt.Cards.Count == 3 && belt.Group == startGroup + 2 && host.Sim.GetMora(player) == rewardMora + 1
                && belt.CountProduced(flag) == 0 && belt.AlchemyReadyTick > host.Flow.CurrentTick,
                "已购旗帜不占待购上限；炼金仍换组、入账并加冷却");

            void Advance(int until)
            {
                while (host.Flow.CurrentTick < until)
                {
                    int tick = host.Flow.CurrentTick + 1;
                    Expect(StepBothTo(host.Flow, host.Wire, client.Flow, tick), "牌库联机输入拍未推进");
                    var copy = JsonUtility.FromJson<InputBatchMessage>(JsonUtility.ToJson(host.Wire.FindBatch(tick)));
                    Expect(replay.Flow.StepReplay(copy) && SameState(host.Sim, client.Sim) && SameState(host.Sim, replay.Sim),
                        $"牌库状态在联机/回放第 {tick} 拍分叉");
                }
            }
        }

        private static void CheckEquipAction()
        {
            const string player = AmberTickFixture.P1;
            using var f = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat);
            f.Sim.GainCard(player, ItemName.BaronBunny, 1);
            f.Sim.GainCard(player, UnitName.Amber, 1, source: HandCardSource.InitialInfinite);
            f.Sim.GainCard(player, ItemName.BaronBunny, 1);
            f.Sim.DealEmptyHands();
            var belt = f.Sim.DeckFor(player);
            int group = belt.Group;
            var first = belt.Dealt[0];
            var second = belt.Cards.Last();
            var equip = new ActionData { actionType = ActionType.EquipItem, playerId = player, cardGroup = group,
                cardInstanceId = second.instanceId, equipItemId = second.value, equipDurability = second.durability,
                targetUnitId = f.CasterId };
            Expect(f.Flow.OnSubmitAction(equip) && belt.Group == group && belt.Cards.Count == 3,
                "同名但未发的装备不能直接打出");
            equip.cardInstanceId = first.instanceId;
            Expect(f.Flow.OnSubmitAction(equip) && belt.Group == group + 1 && !belt.Cards.Contains(first)
                && belt.Cards.Contains(second), "装备成功后只消费选中的实例并发下一组");
        }

        private static void CheckCoreProduction()
        {
            const string player = AmberTickFixture.P1;
            using var f = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat);
            var flag = new CardId(UnitName.FavoniusBanner);
            f.Sim.GainDeckCard(player, UnitName.Kaeya, 1, source: HandCardSource.InitialInfinite);
            f.Sim.GainDeckCard(player, UnitName.Amber, 1, source: HandCardSource.InitialInfinite);
            f.Sim.GainDeckCard(player, flag, 1, source: HandCardSource.Regular);
            f.Sim.DealEmptyHands();
            var belt = f.Sim.DeckFor(player);
            var core = f.Sim.SortedUnits().Select(pair => pair.Value).First(unit =>
                unit.RawData?.unitName == UnitName.ProtocolCore
                && unit.GetUnitComponent<UnitIdentity>()?.OwnerPlayerID == player);
            var production = new BuildingProductionSystem(f.Sim);
            production.AdvanceConstructionTick();
            Expect(core.ProductionGroupsRemaining == 1, "协议核心首次产卡只需一次有效轮换");

            void Rotate()
            {
                Expect(belt.Play(belt.Dealt[0], consume: false), "核心产卡自检的轮换失败");
                production.AdvanceGroup(player);
            }

            Rotate();
            var produced = belt.Cards.First(card => card.IsProduced && card.AsCardId() == flag);
            Expect(belt.Count(flag) == 2 && belt.CountProduced(flag) == 1
                && core.ProductionGroupsRemaining == 20 && belt.Dealt.Contains(produced),
                "普通来源不占待购上限，首次轮换须产旗并插队到当前组");
            Rotate();
            Expect(belt.CountProduced(flag) == 1 && core.ProductionGroupsRemaining == 20,
                "待购旗帜仍在牌库时，后续轮换不得消耗二十次计数");
            while (!belt.Dealt.Contains(produced)) Rotate();

            int group = belt.Group, nextIndex = belt.NextIndex;
            f.Sim.ApplyMoraDelta(player, 1000);
            int mora = f.Sim.GetMora(player);
            int expectedCost = BattleSimState.ProducedDueCost(produced);
            var purchase = new ActionData { playerId = player, actionType = ActionType.PurchaseProducedCard,
                cardInstanceId = produced.instanceId, cardGroup = belt.Group };
            Expect(f.Sim.TryPurchaseProduced(purchase, out int cost) && cost == expectedCost
                && f.Sim.GetMora(player) == mora - expectedCost && produced.HasFreeDeploy
                && BattleSimState.ProducedDueCost(produced) == 0 && belt.CountProduced(flag) == 0
                && belt.Group == group && belt.NextIndex == nextIndex && belt.Dealt.Contains(produced)
                && core.ProductionGroupsRemaining == 20,
                "购买只扣款并转为已购卡，不得换组、移动游标或消耗卡牌");
            for (int i = 0; i < 19; i++) Rotate();
            Expect(belt.CountProduced(flag) == 0 && core.ProductionGroupsRemaining == 1,
                "已购卡不占产卡上限，核心第二十次有效轮换前不得提前产卡");
            Rotate();
            Expect(belt.CountProduced(flag) == 1 && core.ProductionGroupsRemaining == 20,
                "核心第二十次有效轮换须产卡并重置周期");
        }

        private static void CheckPaidProduction()
        {
            const string player = AmberTickFixture.P1;
            using var f = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat);
            f.Sim.GainDeckCard(player, UnitName.Kaeya, 1, source: HandCardSource.InitialInfinite);
            f.Sim.GainDeckCard(player, UnitName.Amber, 1, source: HandCardSource.InitialInfinite);
            f.Sim.DealEmptyHands();
            var belt = f.Sim.DeckFor(player);
            var restaurant = f.Spawn(0, UnitName.GoodHunter, 350, 150);
            var production = new BuildingProductionSystem(f.Sim);
            production.AdvanceConstructionTick();
            var core = f.Sim.SortedUnits().Select(pair => pair.Value).First(unit =>
                unit.RawData?.unitName == UnitName.ProtocolCore
                && unit.GetUnitComponent<UnitIdentity>()?.OwnerPlayerID == player);
            core.ProductionGroupsRemaining = -1; // 本用例只验证餐馆，隔离核心首次产旗。
            Expect(restaurant.ProductionGroupsRemaining == 10 && belt.Cards.All(card => !card.IsProduced),
                "餐馆周期应改为十次轮换，完工不得立即产卡");
            f.Sim.CurrentTick += 10000;
            production.AdvanceConstructionTick();
            Expect(belt.Cards.All(card => !card.IsProduced), "现实时间流逝不得触发周期产卡");

            void Rotate()
            {
                Expect(belt.Play(belt.Dealt[0], consume: false), "餐馆产卡自检的轮换失败");
                production.AdvanceGroup(player);
            }
            for (int i = 0; i < 9; i++) Rotate();
            Expect(restaurant.ProductionGroupsRemaining == 1 && belt.Cards.All(card => !card.IsProduced),
                "餐馆不得提前于第十次有效轮换产卡");
            Rotate();
            var producedCards = belt.Cards.Where(card => card.IsProduced).ToArray();
            Expect(producedCards.Length > 0 && restaurant.ProductionGroupsRemaining == 10
                && belt.Dealt.All(card => card.IsProduced) && f.Sim.GetMora(player) == 0,
                "第十次轮换须产卡插队，入库不扣摩拉且来源为 Produced");
            for (int i = 0; i < 10; i++) Rotate();
            Expect(belt.Cards.Count(card => card.IsProduced) == producedCards.Length
                && restaurant.ProductionGroupsRemaining == 10, "全部品种满上限时，餐馆不得产出或消耗轮换计数");
            var apple = producedCards.First(card => card.AsItemName() == ItemName.Apple);
            Expect(BattleSimState.ProducedDueCost(apple) == CardIdPurchaseExtensions.MoraValueOfStar(1)
                && BattleSimState.ProducedDueCost(new HandCard(new CardId(ItemName.Apple), 1)) == 0,
                "待购卡价格=星级摩拉价值；普通物品卡仍免费打出");
        }
    }
}
