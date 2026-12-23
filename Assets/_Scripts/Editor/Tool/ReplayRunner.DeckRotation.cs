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
            CheckItemStacking();
            CheckAlchemyCharges();
            CheckInitialBuildingDeck();
            CheckSavedCardOrder();
            CheckDeckActionBatch();
            CheckActionCardStaminaThreshold();
            CheckProducedStackPurchaseSync();
            CheckEquipAction();
            CheckCoreProduction();
            CheckPaidProduction();
            CheckSharedProductionLines();
            CheckRandomTwoUnitProduction();
            CheckRandomTwoSync();
            CheckBannerCompletionGifts();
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
            var stackedApple = belt.Append(ItemName.Apple, 1, 0, HandCardSource.Regular, out bool createdApple);
            Expect(!createdApple && stackedApple == dealt[0] && dealt[0].count == 2 && belt.Dealt.SequenceEqual(dealt),
                "同名物品必须并入既有槽位，不能再追加独立实例");
            Expect(!belt.RemoveMaterial(ItemName.Apple, 1, 0, HandCardSource.Regular, dealt[0].instanceId)
                && belt.Materials.Count == 0, "技能材料不能改动本组手牌");
            Expect(belt.Alchemize(first, 15) && !belt.Cards.Contains(first) && belt.AlchemyCharges == 4,
                "炼金必须销毁精确卡实例并扣除一次次数");
            belt.AdvanceAlchemy(199);
            Expect(belt.AlchemyCharges == 4, "十秒充能未到最后一拍前不得提前恢复");
            belt.AdvanceAlchemy(200);
            Expect(belt.AlchemyCharges == 5, "第 200 拍必须恢复一次炼金");
            var export = JsonUtility.FromJson<BattleDeckState>(JsonUtility.ToJson(belt.Capture()));
            Expect(BattleCardBelt.TryRestore(export, out var restore) && restore.AddToHash(13) == belt.AddToHash(13),
                "快照往返必须保留牌序、下一发位置、实例、堆叠数量与炼金充能");
            Expect(restore.Alchemize(restore.Dealt[0], 201) && restore.AlchemyCharges == 4,
                "仍有次数时不存在旧五秒冷却，可以连续炼金并轮换");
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
            Expect(currencyRestore.Alchemize(currencyRestore.Dealt[0], 0)
                && currencyRestore.Cards[0].count == 99 && currencyRestore.Group == 2,
                "炼金一次只烧 1 张（100→99）并轮换本组，不能整叠蒸发");
        }

        private static void CheckItemStacking()
        {
            var belt = new BattleCardBelt();
            var apple = new CardId(ItemName.Apple);
            var pending = belt.Append(apple, 5, 0, HandCardSource.Produced);
            var owned = belt.Append(apple, 3, 0, HandCardSource.Regular);
            var purchased = belt.Append(apple, 2, 0, HandCardSource.PurchasedFreeDeploy);
            Expect(purchased == owned && owned.count == 5 && pending.count == 5 && owned != pending,
                "普通与已购物品应合并，待购堆必须独立");
            belt.Append(UnitName.Amber, 2, 0, HandCardSource.InitialInfinite);
            Expect(belt.Cards.Count(card => card.IsUnit) == 2 && belt.Cards.All(card => !card.IsUnit || card.count == 1),
                "角色和建筑不得堆叠");
            belt.DealIfEmpty();
            int group = belt.Group;
            Expect(belt.MarkPurchased(pending) && pending.count == 4 && belt.Group == group
                && belt.Dealt.Count == 3 && belt.Dealt[0] == pending && belt.Dealt[1].HasFreeDeploy,
                "首次拆堆购买应把已购一个插到原槽后一位并加入当前手牌");
            Expect(belt.MarkPurchased(pending) && pending.count == 3 && belt.Group == group
                && belt.Dealt.Count == 4 && belt.Dealt[0] == pending,
                "连续购买不得轮换，并允许当前手牌临时超过两张");

            var export = JsonUtility.FromJson<BattleDeckState>(JsonUtility.ToJson(belt.Capture()));
            Expect(BattleCardBelt.TryRestore(export, out var restore) && restore.Dealt.Count == 4
                && restore.AddToHash(17) == belt.AddToHash(17), "扩展手牌与拆堆数量必须完整通过快照往返");
            var bought = restore.Dealt[1];
            Expect(restore.Play(bought, consume: false) && restore.Dealt.Count == 2
                && restore.Dealt.All(card => card.IsUnit), "下一次轮换必须恢复两张手牌");
            var remainingPending = restore.Cards.Single(card => card.AsCardId() == apple && card.IsProduced);
            var merged = restore.Cards.Single(card => card.AsCardId() == apple && !card.IsProduced);
            Expect(remainingPending.count == 3 && merged.count == 7 && restore.CountProduced(apple) == 3,
                "轮换后已购物品应向牌头合并，待购数量仍单独统计");
            Expect(restore.RemoveMaterial(apple, 7, 0, bought.Source, bought.instanceId)
                && restore.Count(apple) == 3 && remainingPending.count == 3 && !restore.Cards.Contains(merged),
                "材料扣除必须按堆中数量结算，且不得误伤待购堆");
        }

        private static void CheckAlchemyCharges()
        {
            var belt = new BattleCardBelt();
            belt.Append(ItemName.Mora, 100, 0, HandCardSource.Regular);
            belt.Append(ItemName.Stamina, 100, 0, HandCardSource.Regular);
            belt.DealIfEmpty();
            Expect(belt.AlchemyCharges == 5 && belt.NextAlchemyChargeTick == 200,
                "炼金初始必须为五次，首次充能为第 200 拍");
            belt.AdvanceAlchemy(199);
            Expect(belt.AlchemyCharges == 5, "第 199 拍不得恢复炼金次数");
            belt.AdvanceAlchemy(200);
            Expect(belt.AlchemyCharges == 6, "第 200 拍必须恢复炼金次数");
            belt.AdvanceAlchemy(1000);
            Expect(belt.AlchemyCharges == 10 && belt.NextAlchemyChargeTick == 0,
                "炼金次数必须封顶十次，满池不保留待充能拍");
            for (int i = 0; i < 10; i++)
                Expect(belt.Alchemize(belt.Dealt[0], 600 + i * 10), $"第 {i + 1} 次连续炼金应成功");
            Expect(belt.AlchemyCharges == 0 && belt.NextAlchemyChargeTick == 800,
                "满池首次消耗开始十秒计时，后续不同拍消耗不得重置充能");
            Expect(!belt.Alchemize(belt.Dealt[0], 799), "零次时不得继续炼金");
            belt.AdvanceAlchemy(799);
            Expect(belt.AlchemyCharges == 0, "耗尽后的充能不得提前到达");
            belt.AdvanceAlchemy(800);
            Expect(belt.AlchemyCharges == 1, "耗尽后第 200 拍应恢复一次");
            var export = JsonUtility.FromJson<BattleDeckState>(JsonUtility.ToJson(belt.Capture()));
            Expect(BattleCardBelt.TryRestore(export, out var restore)
                && restore.AlchemyCharges == 1 && restore.NextAlchemyChargeTick == 1000
                && restore.AddToHash(23) == belt.AddToHash(23), "零次以上的合法充能态必须可快照恢复且哈希一致");
        }

        private static void CheckInitialBuildingDeck()
        {
            var entries = new List<HandCard>
            {
                new HandCard(new CardId(UnitName.Amber), 99, HandCardSource.InitialInfinite),
                new HandCard(new CardId(UnitName.GoodHunter), 3),
                new HandCard(new CardId(UnitName.FavoniusBanner), 0),
                new HandCard(new CardId(UnitName.ProtocolCore), 1),
            };
            var deck = BattleDeckBuilder.SanitizeUploadedDeck(entries, fallback: false);
            var amber = deck.Single(card => card.AsUnitName() == UnitName.Amber);
            var restaurant = deck.Single(card => card.AsUnitName() == UnitName.GoodHunter);
            Expect(deck.Count == 2 && amber.count == 1 && amber.IsInitialInfinite
                && restaurant.count == 3 && restaurant.Source == HandCardSource.Regular,
                "初始角色固定一张无限，非核心建筑按拥有数量有限携带，零数量和核心必须过滤");
            var belt = new BattleCardBelt();
            foreach (var entry in deck) belt.Append(entry.AsCardId(), entry.count, 0, entry.Source);
            Expect(belt.Cards.Count == 4 && belt.Cards.All(card => card.IsUnit && card.count == 1),
                "三张初始建筑必须展开为三个独立槽位，不能像物品一样堆叠");
            var capped = BattleDeckBuilder.SanitizeUploadedDeck(new[]
            {
                new HandCard(new CardId(UnitName.GoodHunter), int.MaxValue),
            }, fallback: false);
            Expect(capped.Single().count == BattleDeckBuilder.MaxInitialBuildingCopies,
                "异常上传的建筑数量必须钳制到防御上限，不能无限展开单位卡");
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
            Expect(belt.Group == startGroup + 1 && belt.Cards.Count == 2 && belt.AlchemyCharges == 5
                && host.Sim.CountProducedHand(player, flag) == 1
                && belt.Cards.All(c => !c.IsProduced) && belt.Cards.All(c => c.instanceId != wine),
                "首次轮换须产一面旗帜进入手牌区商店区（不进牌库）；同组晚到的炼金必须失效");
            var producedFlag = host.Sim.ProducedHandFor(player).First();
            int purchaseGroup = belt.Group;
            int purchaseCost = BattleSimState.ProducedDueCost(new HandCard(flag, 1, HandCardSource.Produced));
            int moraBeforePurchase = host.Sim.GetMora(player);
            var purchase = new ActionData { actionType = ActionType.PurchaseProducedCard, playerId = player,
                buyCardType = producedFlag.cardType, buyCardValue = producedFlag.cardValue };
            Expect(host.Flow.OnSubmitAction(purchase), "待购卡购买未排入");
            Advance(host.Flow.CurrentTick + BattleMetrics.InputDelayTicks + 1);
            Expect(host.Sim.CountProducedHand(player, flag) == 0 && belt.Group == purchaseGroup
                && belt.Dealt.Count == 3 && belt.Dealt[2].AsCardId() == flag && belt.Dealt[2].HasFreeDeploy
                && host.Sim.GetMora(player) == moraBeforePurchase - purchaseCost,
                "联机购买须扣款并把已购卡插到标准手牌末尾，且不得换组");
            int rewardMora = host.Sim.GetMora(player);
            int liveApple = belt.Dealt.Single(c => c.AsItemName() == ItemName.Apple).instanceId;
            burn.cardGroup = belt.Group;
            burn.cardInstanceId = liveApple;
            Expect(host.Flow.OnSubmitAction(burn), "纯炼金未排入");
            Advance(host.Flow.CurrentTick + BattleMetrics.InputDelayTicks + 1);
            Expect(belt.Group == startGroup + 2 && host.Sim.GetMora(player) == rewardMora + 1
                && host.Sim.CountProducedHand(player, flag) == 0 && belt.AlchemyCharges == 4
                && belt.NextAlchemyChargeTick > host.Flow.CurrentTick,
                "已购旗帜不占待购上限；堆叠物品炼金只减一个、换组、入账并扣一次次数");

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

        [MenuItem("Tools/TG/循环特殊卡自检")]
        private static void RunSpecialActionCardMenu()
        {
            EnsureEditorConfigs();
            CheckSpecialActionCardLifecycle();
            CheckActionCardStaminaThreshold();
            Debug.Log("[GIC.SpecialCards] PASS");
        }

        private static void CheckSpecialActionCardLifecycle()
        {
            var belt = new BattleCardBelt();
            belt.Append(UnitName.Amber, 1, 0, HandCardSource.InitialInfinite);
            belt.Append(UnitName.Kaeya, 1, 0, HandCardSource.InitialInfinite);
            var route = belt.AppendSpecial(HandCardSource.Action, UnitName.Amber, SkillName.Amber_DoubleShot);
            var follow = belt.AppendSpecial(HandCardSource.Action, UnitName.Amber, SkillName.Amber_ArrowRain);
            belt.InsertNextGroup(new[] { route, follow });
            belt.DealIfEmpty();
            int group = belt.Group;
            int selectedId = belt.Dealt[0].instanceId;
            Expect(belt.TryPlayActionCard(selectedId, group, route.actionSkillId, out var played)
                && played.Source == HandCardSource.Action && !belt.Cards.Any(c => c.instanceId == selectedId)
                && belt.FindDealt(selectedId, group) == null,
                "行动卡打出后应一次性移除，旧组号不得再次提交");

            var constellationBelt = new BattleCardBelt();
            constellationBelt.Append(UnitName.Amber, 1, 0, HandCardSource.InitialInfinite);
            constellationBelt.Append(UnitName.Kaeya, 1, 0, HandCardSource.InitialInfinite);
            var c1 = constellationBelt.AppendSpecial(HandCardSource.Constellation, UnitName.Amber, SkillName.Amber_DoubleShot);
            var c2 = constellationBelt.AppendSpecial(HandCardSource.Constellation, UnitName.Amber, SkillName.Amber_ArrowRain);
            constellationBelt.InsertNextGroup(new[] { c1, c2 });
            constellationBelt.DealIfEmpty();
            int cGroup = constellationBelt.Group;
            int cId = constellationBelt.Dealt[0].instanceId;
            Expect(constellationBelt.TryPlayActionCard(cId, cGroup, c1.actionSkillId, out _)
                && constellationBelt.Cards.All(c => c.Source != HandCardSource.Constellation
                    || c.actionOwnerUnit != (int)UnitName.Amber)
                && constellationBelt.FindDealt(cId, cGroup) == null,
                "选择一张命座卡后应清除同角色其余选项，并使组号失效");
            var roundTrip = JsonUtility.FromJson<BattleDeckState>(JsonUtility.ToJson(constellationBelt.Capture()));
            Expect(BattleCardBelt.TryRestore(roundTrip, out var restored)
                && restored.AddToHash(17) == constellationBelt.AddToHash(17),
                "命座卡消耗后的牌带快照/hash 必须往返一致");
        }

        private static void CheckActionCardStaminaThreshold()
        {
            const string player = AmberTickFixture.P1;
            using var host = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat, networked: true);
            using var client = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat, networked: true, host: false);
            using var replay = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat, networked: true, host: false, replay: true);
            foreach (var side in new[] { host, client, replay })
            {
                side.Sim.GainDeckCard(player, UnitName.Amber, 1, source: HandCardSource.InitialInfinite);
                side.Sim.GainDeckCard(player, UnitName.Kaeya, 1, source: HandCardSource.InitialInfinite);
                side.Sim.AddSpecialDeckCard(player, HandCardSource.Action, UnitName.Amber, SkillName.Amber_DoubleShot);
                side.Sim.ApplyStaminaDelta(player, 250);
                side.Sim.ApplyStaminaDelta(player, -250);
                side.Sim.DealEmptyHands();
            }
            var belt = host.Sim.DeckFor(player);
            Expect(host.Sim.ConsumePendingActionCardState(player), "200体力阈值应标记需要同步新插入行动卡");
            var selected = belt.Cards.First(c => c.Source == HandCardSource.Action);
            Expect(belt.Cards.Count(c => c.Source == HandCardSource.Action) == 2
                && belt.StaminaSpentTowardActionCard == 50,
                "超过阈值后应随机复制一张行动卡并保留剩余50体力进度");
            var cardState = BattleCommand.ActionCardState(player, HandCardSource.Action, selected.actionSkillId,
                (UnitName)selected.actionOwnerUnit, selected.actionKind, 0, 0, null, false,
                cardInstanceId: selected.instanceId);
            var copy = JsonUtility.FromJson<BattleCommand>(JsonUtility.ToJson(cardState));
            client.Sim.AddSpecialDeckCard(player, HandCardSource.Action, UnitName.Amber, SkillName.Amber_DoubleShot);
            client.Sim.DeckCard(player, selected.instanceId);
            Expect(copy.cardInstanceId == selected.instanceId && SameState(host.Sim, replay.Sim),
                "行动卡阈值命令必须携带唯一实例且重放牌带与Host一致");
        }

        private static void CheckProducedStackPurchaseSync()
        {
            const string player = AmberTickFixture.P1;
            using var host = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat, networked: true);
            using var client = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat, networked: true, host: false);
            using var replay = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat, networked: true, host: false, replay: true);
            foreach (var side in new[] { host, client, replay })
            {
                side.Sim.AddProducedHandCard(player, ItemName.Apple, 3);
                side.Sim.GainDeckCard(player, UnitName.Amber, 1, source: HandCardSource.InitialInfinite);
                side.Sim.GainDeckCard(player, UnitName.Kaeya, 1, source: HandCardSource.InitialInfinite);
                side.Sim.DealEmptyHands();
                side.Sim.ApplyMoraDelta(player, 100);
            }
            var belt = host.Sim.DeckFor(player);
            int group = belt.Group;
            int mora = host.Sim.GetMora(player);
            int cost = BattleSimState.ProducedDueCost(new HandCard(new CardId(ItemName.Apple), 1, HandCardSource.Produced));
            var purchase = new ActionData { playerId = player, actionType = ActionType.PurchaseProducedCard,
                buyCardType = (int)CardType.Item, buyCardValue = (int)ItemName.Apple };
            Expect(host.Flow.OnSubmitAction(purchase), "商店区拆堆购买输入未排入联机批");
            int until = host.Flow.CurrentTick + BattleMetrics.InputDelayTicks + 1;
            while (host.Flow.CurrentTick < until)
            {
                int tick = host.Flow.CurrentTick + 1;
                Expect(StepBothTo(host.Flow, host.Wire, client.Flow, tick), "拆堆购买联机输入拍未推进");
                var copy = JsonUtility.FromJson<InputBatchMessage>(JsonUtility.ToJson(host.Wire.FindBatch(tick)));
                Expect(replay.Flow.StepReplay(copy) && SameState(host.Sim, client.Sim) && SameState(host.Sim, replay.Sim),
                    $"拆堆购买在第 {tick} 拍出现 Host/客户端/回放分叉");
            }
            var produced = host.Sim.ProducedHandFor(player);
            Expect(produced.Count == 1 && produced[0].count == 2 && belt.Group == group
                && belt.Dealt.Count == 3 && belt.Dealt[2].HasFreeDeploy
                && belt.Dealt[2].AsCardId() == (CardId)ItemName.Apple && belt.Dealt[2].count == 1
                && host.Sim.CountProducedHand(player, ItemName.Apple) == 2
                && host.Sim.GetMora(player) == mora - cost
                && client.Sim.DeckFor(player).Dealt.Count == 3 && replay.Sim.DeckFor(player).Dealt.Count == 3,
                "商店区拆堆购买须保留两个待购、把已购一个插到标准手牌末尾，且不轮换并保持三端一致");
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
            Expect(first.AsItemName() == ItemName.BaronBunny && first.count == 2 && belt.Cards.Count == 2,
                "同物同耐久装备必须先合并为一个数量堆");
            int otherDurability = first.durability > 0 ? first.durability - 1 : 1;
            var second = belt.Append(ItemName.BaronBunny, 1, otherDurability, HandCardSource.Regular);
            var equip = new ActionData { actionType = ActionType.EquipItem, playerId = player, cardGroup = group,
                cardInstanceId = second.instanceId, equipItemId = second.value, equipDurability = second.durability,
                targetUnitId = f.CasterId };
            Expect(f.Flow.OnSubmitAction(equip) && belt.Group == group && belt.Cards.Count == 3,
                "不同耐久且未发的装备不能直接打出");
            equip.cardInstanceId = first.instanceId;
            equip.equipDurability = first.durability;
            Expect(f.Flow.OnSubmitAction(equip) && belt.Group == group + 1 && first.count == 1
                && belt.Cards.Contains(first) && belt.Cards.Contains(second),
                "装备成功后只消费堆中一个并发下一组，不同耐久实例不受影响");
        }

        private static void CheckCoreProduction()
        {
            const string player = AmberTickFixture.P1;
            using var f = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat);
            var flag = new CardId(UnitName.FavoniusBanner);
            f.Sim.GainDeckCard(player, UnitName.Kaeya, 1, source: HandCardSource.InitialInfinite);
            f.Sim.GainDeckCard(player, UnitName.Amber, 1, source: HandCardSource.InitialInfinite);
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
            var shown = f.Sim.ProducedHandFor(player);
            Expect(shown.Count == 1 && shown[0].cardValue == flag.value && shown[0].count == 1
                && belt.Cards.All(card => !card.IsProduced) && core.ProductionGroupsRemaining == 20,
                "首次有效轮换须产旗进入手牌区商店区（不进牌库），并重置二十次周期");
            Rotate();
            Expect(f.Sim.CountProducedHand(player, flag) == 0 && core.ProductionGroupsRemaining == 19,
                "展示过的产卡下次有效轮换必须消失，未到周期不得再产");
            for (int i = 0; i < 18; i++) Rotate();
            Expect(core.ProductionGroupsRemaining == 1 && f.Sim.CountProducedHand(player, flag) == 0,
                "核心第二十次有效轮换前不得提前产卡");
            Rotate();
            Expect(f.Sim.CountProducedHand(player, flag) == 1 && core.ProductionGroupsRemaining == 20,
                "核心第二十次有效轮换须再次产旗并重置周期");

            int group = belt.Group;
            int mora = f.Sim.GetMora(player);
            f.Sim.ApplyMoraDelta(player, 1000);
            int expectedCost = BattleSimState.ProducedDueCost(new HandCard(flag, 1, HandCardSource.Produced));
            var purchase = new ActionData { playerId = player, actionType = ActionType.PurchaseProducedCard,
                buyCardType = (int)CardType.Unit, buyCardValue = flag.value };
            Expect(f.Sim.TryPurchaseProduced(purchase, out int cost) && cost == expectedCost
                && f.Sim.GetMora(player) == mora + 1000 - expectedCost
                && f.Sim.CountProducedHand(player, flag) == 0 && belt.Group == group
                && belt.Dealt.Count == 3 && belt.Dealt[2].AsCardId() == flag && belt.Dealt[2].HasFreeDeploy
                && core.ProductionGroupsRemaining == 20,
                "购买只扣款并把已购卡插到标准手牌末尾，不得换组、消费卡牌或消耗产线周期");
            for (int i = 0; i < 19; i++) Rotate();
            Expect(f.Sim.CountProducedHand(player, flag) == 0 && core.ProductionGroupsRemaining == 1,
                "已购卡不占产卡上限，核心第二十次有效轮换前不得提前产卡");
            Rotate();
            Expect(f.Sim.CountProducedHand(player, flag) == 1 && core.ProductionGroupsRemaining == 20,
                "核心第二十次有效轮换须产卡并重置周期");
        }

        private static void DisableCoreProduction(BattleSimState sim, string player)
        {
            var line = sim.EnsureBuildingProductionLine(player, UnitName.ProtocolCore);
            if (line != null) line.productionGroupsRemaining = -1;
            foreach (var pair in sim.SortedUnits())
                if (pair.Value.RawData?.unitName == UnitName.ProtocolCore
                    && pair.Value.GetUnitComponent<UnitIdentity>()?.OwnerPlayerID == player)
                    pair.Value.ProductionGroupsRemaining = -1;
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
            DisableCoreProduction(f.Sim, player);
            Expect(restaurant.ProductionGroupsRemaining == 5 && f.Sim.ProducedHandFor(player).Count == 0
                && belt.Cards.All(card => !card.IsProduced),
                "餐馆周期应为五次轮换，完工不得立即产卡");
            f.Sim.CurrentTick += 10000;
            production.AdvanceConstructionTick();
            Expect(f.Sim.ProducedHandFor(player).Count == 0, "现实时间流逝不得触发周期产卡");

            void Rotate()
            {
                Expect(belt.Play(belt.Dealt[0], consume: false), "餐馆产卡自检的轮换失败");
                production.AdvanceGroup(player);
            }
            for (int i = 0; i < 4; i++) Rotate();
            Expect(restaurant.ProductionGroupsRemaining == 1 && f.Sim.ProducedHandFor(player).Count == 0,
                "餐馆不得提前于第五次有效轮换产卡");
            Rotate();
            var producedCards = f.Sim.ProducedHandFor(player).ToArray();
            Expect(producedCards.Length == 2 && producedCards.Select(entry => entry.cardValue).Distinct().Count() == 2
                && producedCards.All(entry => entry.count == 1) && restaurant.ProductionGroupsRemaining == 5
                && belt.Cards.All(card => !card.IsProduced) && f.Sim.GetMora(player) == 0,
                "第五次轮换须随机两种各产一个进入手牌区商店区，不进牌库、不扣摩拉");
            Rotate();
            Expect(f.Sim.ProducedHandFor(player).Count == 0 && restaurant.ProductionGroupsRemaining == 4,
                "展示过的产卡下次轮换必须消失");
            Expect(BattleSimState.ProducedDueCost(new HandCard(new CardId(ItemName.Apple), 1, HandCardSource.Produced))
                == CardIdPurchaseExtensions.MoraValueOfStar(1)
                && BattleSimState.ProducedDueCost(new HandCard(new CardId(ItemName.Apple), 1)) == 0,
                "待购卡价格=星级摩拉价值；普通物品卡仍免费打出");
        }

        private static void CheckSharedProductionLines()
        {
            const string player = AmberTickFixture.P1;
            using (var f = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat))
            {
                f.Sim.GainDeckCard(player, UnitName.Kaeya, 1, source: HandCardSource.InitialInfinite);
                f.Sim.GainDeckCard(player, UnitName.Amber, 1, source: HandCardSource.InitialInfinite);
                f.Sim.DealEmptyHands();
                var belt = f.Sim.DeckFor(player);
                var first = f.Spawn(0, UnitName.GoodHunter, 350, 150);
                var production = new BuildingProductionSystem(f.Sim);
                production.AdvanceConstructionTick();
                DisableCoreProduction(f.Sim, player);
                void Rotate()
                {
                    Expect(belt.Play(belt.Dealt[0], consume: false), "重复餐馆轮换失败");
                    production.AdvanceGroup(player);
                }
                for (int i = 0; i < 2; i++) Rotate();
                var second = f.Spawn(0, UnitName.GoodHunter, 450, 150);
                production.AdvanceConstructionTick();
                var line = f.Sim.EnsureBuildingProductionLine(player, UnitName.GoodHunter);
                Expect(line.productionGroupsRemaining == 3 && first.ProductionGroupsRemaining == 3
                    && second.ProductionGroupsRemaining == 3, "第二座餐馆不得重置共享倒计时");
                for (int i = 0; i < 3; i++) Rotate();
                var food = first.RawData.commercialConfig.stockCards.Select(output => output.card).ToArray();
                var produced = f.Sim.ProducedHandFor(player).ToArray();
                int producedTotal = produced.Sum(entry => entry.count);
                Expect(producedTotal == 3 && line.productionGroupsRemaining == 5
                    && produced.All(entry => entry.count <= 2),
                    "两座餐馆到点：第 1 座随机两种各 1、第 2 座只随机一种 ×1，合计三张且不超双倍上限");
                int shownTotal = produced.Take(BattleSimState.ProducedHandShowLimit).Sum(entry => entry.count);
                Rotate();
                Expect(f.Sim.ProducedHandFor(player).Sum(entry => entry.count) == producedTotal - shownTotal
                    && line.productionGroupsRemaining == 4,
                    "下次轮换展示过的产卡消失，只保留顺延队列");
            }

            using (var f = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat))
            {
                f.Sim.GainDeckCard(player, UnitName.Kaeya, 1, source: HandCardSource.InitialInfinite);
                f.Sim.GainDeckCard(player, UnitName.Amber, 1, source: HandCardSource.InitialInfinite);
                f.Sim.DealEmptyHands();
                var belt = f.Sim.DeckFor(player);
                var workshop = f.Spawn(0, UnitName.AlchemyWorkshop, 350, 150);
                var production = new BuildingProductionSystem(f.Sim);
                production.AdvanceConstructionTick();
                DisableCoreProduction(f.Sim, player);
                var line = f.Sim.EnsureBuildingProductionLine(player, UnitName.AlchemyWorkshop);
                void Rotate()
                {
                    Expect(belt.Play(belt.Dealt[0], consume: false), "炼金共享产线轮换失败");
                    production.AdvanceGroup(player);
                }
                for (int i = 0; i < 2; i++) Rotate();
                Expect(line.productionGroupsRemaining == 3, "炼金首次周期必须为五次");
                f.Sim.RemoveUnit(workshop);
                Rotate();
                Expect(line.productionGroupsRemaining == 3, "无完工建筑时共享倒计时必须暂停并保留");
                workshop = f.Spawn(0, UnitName.AlchemyWorkshop, 450, 150);
                production.AdvanceConstructionTick();
                Expect(line.productionGroupsRemaining == 3 && line.initialIntervalClaimed,
                    "拆后重建不得重置倒计时或重领首次五次福利");
                for (int i = 0; i < 3; i++) Rotate();
                int before = f.Sim.CountProducedHand(player, UnitName.FavoniusCathedral)
                    + f.Sim.CountProducedHand(player, UnitName.KnightsOfFavonius);
                Expect(before == 1 && line.productionGroupsRemaining == 20,
                    "首次五次到点须产一张进入商店区，之后重置为二十次");
                f.Spawn(0, UnitName.AlchemyWorkshop, 550, 150);
                production.AdvanceConstructionTick();
                for (int i = 0; i < 19; i++) Rotate();
                Expect(line.productionGroupsRemaining == 1
                    && f.Sim.CountProducedHand(player, UnitName.FavoniusCathedral)
                    + f.Sim.CountProducedHand(player, UnitName.KnightsOfFavonius) == 0,
                    "重复炼金不得刷新二十次常规周期，展示过的产卡轮换即消失，且不得提前产出");
                Rotate();
                Expect(f.Sim.CountProducedHand(player, UnitName.FavoniusCathedral)
                    + f.Sim.CountProducedHand(player, UnitName.KnightsOfFavonius) == 2
                    && line.productionGroupsRemaining == 20,
                    "两座炼金须各自随机一种，合计两张并共享周期");
                var resource = f.Sim.TakeSnapshot(0).resources.First(r => r.playerId == player);
                var copy = JsonUtility.FromJson<PlayerResourceState>(JsonUtility.ToJson(resource));
                Expect(copy.producedHand.Count > 0 && f.Sim.RestoreDeckResources(copy), "商店区与共享产线快照必须可恢复");
                var restored = f.Sim.BuildingProductionLinesFor(player)
                    .Single(lineState => lineState.buildingUnitName == nameof(UnitName.AlchemyWorkshop));
                Expect(restored.productionGroupsRemaining == 20 && restored.initialIntervalClaimed
                    && resource.buildingProductionStateVersion == 1 && resource.producedHandStateVersion == 1
                    && f.Sim.ProducedHandFor(player).Count == copy.producedHand.Count,
                    "快照必须保留共享倒计时、首次周期标记与手牌区产卡队列");
            }
        }

        private static void CheckRandomTwoUnitProduction()
        {
            const string player = AmberTickFixture.P1;
            using (var f = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat))
            {
                f.Sim.GainDeckCard(player, UnitName.Kaeya, 1, source: HandCardSource.InitialInfinite);
                f.Sim.GainDeckCard(player, UnitName.Amber, 1, source: HandCardSource.InitialInfinite);
                f.Sim.DealEmptyHands();
                var belt = f.Sim.DeckFor(player);
                var headquarters = f.Spawn(0, UnitName.KnightsOfFavonius, 350, 150);
                var production = new BuildingProductionSystem(f.Sim);
                production.AdvanceConstructionTick();
                DisableCoreProduction(f.Sim, player);
                void Rotate()
                {
                    Expect(belt.Play(belt.Dealt[0], consume: false), "总部轮换失败");
                    production.AdvanceGroup(player);
                }
                for (int i = 0; i < 9; i++) Rotate();
                Expect(headquarters.ProductionGroupsRemaining == 1 && belt.Cards.All(card => !card.IsProduced),
                    "总部不得提前于第十次轮换产卡");
                Rotate();
                var produced = f.Sim.ProducedHandFor(player).Select(entry => (UnitName)entry.cardValue).ToArray();
                Expect(produced.Length == 2 && produced.Distinct().Count() == 2
                    && produced.All(name => name == UnitName.Amber || name == UnitName.Kaeya || name == UnitName.Jean)
                    && headquarters.ProductionGroupsRemaining == 10,
                    "总部每十次必须无放回随机两名角色各一张进入手牌区商店区");
            }

            using (var f = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat))
            {
                f.Sim.GainDeckCard(player, UnitName.Kaeya, 1, source: HandCardSource.InitialInfinite);
                f.Sim.GainDeckCard(player, UnitName.Amber, 1, source: HandCardSource.InitialInfinite);
                f.Sim.DealEmptyHands();
                var belt = f.Sim.DeckFor(player);
                var cathedral = f.Spawn(0, UnitName.FavoniusCathedral, 350, 150);
                var production = new BuildingProductionSystem(f.Sim);
                production.AdvanceConstructionTick();
                DisableCoreProduction(f.Sim, player);
                Expect(cathedral.ProductionGroupsRemaining == 10 && belt.Cards.All(card => !card.IsProduced),
                    "教堂不得再在完工时立即产芭芭拉");
                uint rng = f.Sim.RngState;
                void Rotate()
                {
                    Expect(belt.Play(belt.Dealt[0], consume: false), "教堂轮换失败");
                    production.AdvanceGroup(player);
                }
                for (int i = 0; i < 10; i++) Rotate();
                Expect(f.Sim.CountProducedHand(player, UnitName.Barbara) == 1
                    && cathedral.ProductionGroupsRemaining == 10 && f.Sim.RngState == rng,
                    "教堂候选仅芭芭拉时必须第十次产一张进入商店区，且不消耗随机数");
            }
        }

        private static void CheckRandomTwoSync()
        {
            const string player = AmberTickFixture.P1;
            using var host = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat, networked: true);
            using var client = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat, networked: true, host: false);
            using var replay = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat, networked: true, host: false, replay: true);
            var sides = new[] { host, client, replay };
            foreach (var side in sides)
            {
                side.Sim.GainDeckCard(player, ItemName.DandelionWine, 20);
                side.Sim.GainDeckCard(player, UnitName.Amber, 1, source: HandCardSource.InitialInfinite);
                side.Sim.DealEmptyHands();
                side.Spawn(0, UnitName.KnightsOfFavonius, 350, 150);
                new BuildingProductionSystem(side.Sim).AdvanceConstructionTick();
                DisableCoreProduction(side.Sim, player);
                side.Sim.AdvanceAlchemy(1200); // 充满十次（10 秒/次），供十次真实炼金输入形成十次有效轮换。
            }
            var opening = host.Sim.TakeSnapshot(0);
            foreach (var side in new[] { client, replay })
            {
                var resource = opening.resources.First(r => r.playerId == player);
                var copy = JsonUtility.FromJson<PlayerResourceState>(JsonUtility.ToJson(resource));
                Expect(side.Sim.RestoreDeckResources(copy), "随机两种开局共享产线快照恢复失败");
                var restored = side.Sim.BuildingProductionLinesFor(player)
                    .Single(line => line.buildingUnitName == nameof(UnitName.KnightsOfFavonius));
                Expect(restored.productionGroupsRemaining == 10, "共享产线恢复后倒计时错误");
            }

            for (int turn = 1; turn <= 10; turn++)
            {
                if (turn == 6)
                    foreach (var side in sides)
                    {
                        side.Spawn(0, UnitName.KnightsOfFavonius, 450, 150);
                        new BuildingProductionSystem(side.Sim).AdvanceConstructionTick();
                    }
                var belt = host.Sim.DeckFor(player);
                var card = belt.Dealt[0];
                var burn = new ActionData { playerId = player, actionType = ActionType.AlchemizeCard,
                    cardInstanceId = card.instanceId, cardGroup = belt.Group };
                Expect(host.Flow.OnSubmitAction(burn), $"随机两种第 {turn} 次真实炼金输入未排入");
                int until = host.Flow.CurrentTick + BattleMetrics.InputDelayTicks + 1;
                while (host.Flow.CurrentTick < until)
                {
                    int tick = host.Flow.CurrentTick + 1;
                    Expect(StepBothTo(host.Flow, host.Wire, client.Flow, tick), "随机两种联机输入拍未推进");
                    var copy = JsonUtility.FromJson<InputBatchMessage>(JsonUtility.ToJson(host.Wire.FindBatch(tick)));
                    Expect(replay.Flow.StepReplay(copy) && SameState(host.Sim, client.Sim)
                        && SameState(host.Sim, replay.Sim), $"随机两种在第 {turn} 次轮换的第 {tick} 拍分叉");
                }
            }
            var produced = host.Sim.ProducedHandFor(player).Where(entry =>
                entry.cardValue == (int)UnitName.Amber || entry.cardValue == (int)UnitName.Kaeya
                || entry.cardValue == (int)UnitName.Jean).ToArray();
            Expect(produced.Sum(entry => entry.count) == 3
                && produced.All(entry => entry.count <= 2),
                "两座总部经真实输入批：第 1 座随机两种各 1、第 2 座只随机一种 ×1，合计三张且不得超过双倍上限");
        }

        private static void CheckBannerCompletionGifts()
        {
            using var f = new AmberTickFixture(format: ReplayHeaderLine.CurrentFormat);
            f.Spawn(0, UnitName.FavoniusBanner, 350, 150);
            f.Spawn(0, UnitName.FavoniusBanner, 450, 150);
            var production = new BuildingProductionSystem(f.Sim);
            production.AdvanceConstructionTick();
            var belt = f.Sim.DeckFor(AmberTickFixture.P1);
            Expect(belt.Count(UnitName.GoodHunter) == 2 && belt.Count(UnitName.AlchemyWorkshop) == 2
                && belt.Cards.Where(card => card.AsUnitName() == UnitName.GoodHunter
                    || card.AsUnitName() == UnitName.AlchemyWorkshop).All(card => card.HasFreeDeploy),
                "每面旗帜完工都必须分别赠送餐馆和炼金工坊，不受首次福利限制");
            production.AdvanceConstructionTick();
            Expect(belt.Count(UnitName.GoodHunter) == 2 && belt.Count(UnitName.AlchemyWorkshop) == 2,
                "同一建筑实例不得重复执行完工赠卡");
        }
    }
}
