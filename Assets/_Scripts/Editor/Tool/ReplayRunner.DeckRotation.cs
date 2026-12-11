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
            Expect(belt.Group == startGroup + 1 && belt.Cards.Count == 3 && belt.AlchemyReadyTick == 0
                && belt.Cards.All(c => c.instanceId != wine), "同组成功用一张后，晚到的炼金必须失效");
            int rewardMora = host.Sim.GetMora(player);
            int liveApple = belt.Dealt.Single(c => c.AsItemName() == ItemName.Apple).instanceId;
            burn.cardGroup = belt.Group;
            burn.cardInstanceId = liveApple;
            Expect(host.Flow.OnSubmitAction(burn), "纯炼金未排入");
            Advance(host.Flow.CurrentTick + BattleMetrics.InputDelayTicks + 1);
            Expect(belt.Cards.Count == 2 && belt.Group == startGroup + 2 && host.Sim.GetMora(player) == rewardMora + 1
                && belt.AlchemyReadyTick > host.Flow.CurrentTick, "成功炼金必须同时改牌库、换组、入账和加冷却");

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

        private static void CheckPaidProduction()
        {
            const string player = AmberTickFixture.P1;
            using var f = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat);
            f.Sim.GainCard(player, UnitName.Kaeya, 1, source: HandCardSource.InitialInfinite);
            f.Sim.GainCard(player, UnitName.Amber, 1, source: HandCardSource.InitialInfinite);
            f.Sim.DealEmptyHands();
            var belt = f.Sim.DeckFor(player);
            var dealt = belt.Dealt.ToArray();
            var restaurant = f.Spawn(0, UnitName.GoodHunter, 350, 150);
            var production = new BuildingProductionSystem(f.Sim);
            f.Sim.CurrentTick = 1;
            production.AdvanceTick();
            int due = restaurant.NextProductionTick;
            Expect(due > 1 && belt.Cards.Count == 2, "有周期的建筑不能在初始化时送卡");
            f.Sim.CurrentTick = due;
            production.AdvanceTick();
            Expect(belt.Cards.Count == 2 && f.Sim.GetMora(player) == 0 && restaurant.NextProductionTick > due,
                "摩拉不足跳过本批，不得产出、欠费或积库存");
            f.Sim.ApplyMoraDelta(player, 200);
            f.Sim.CurrentTick = restaurant.NextProductionTick;
            var commands = production.AdvanceTick();
            var gains = commands.Where(c => c.type == BattleCommandType.ItemGain && c.targetUnitId == player).ToArray();
            int charged = commands.Where(c => c.type == BattleCommandType.StatChange && c.targetUnitId == player).Sum(c => c.value);
            Expect(gains.Length > 0 && charged < 0 && belt.Cards.Count == 2 + gains.Length
                && f.Sim.GetMora(player) == 200 + charged && belt.Dealt.SequenceEqual(dealt)
                && f.Sim.GetResourceState(player).buildingStocks.Count == 0,
                "建筑须实际扣费并追加到库尾，不可改发牌或创建库存");
        }
    }
}
