using System;
using System.Collections.Generic;
using System.Linq;
using GIC.Battle;
using GIC.Data;
using GIC.Framework;
using UnityEngine;

namespace GIC.Editor
{
    public static partial class ReplayRunner
    {
        private static void RunCombatSystemsCases(Action<string, Action> run)
        {
            run("A one-layer hit does not weaken an existing three-layer attachment", VerifySameElementLayers);
            run("A same-beat hit can consume the freeze created by the previous hit", VerifySameBeatFreeze);
            run("Refreezing on the expiry beat preserves the refreshed status", VerifyFreezeRefreshAtExpiry);
            run("Immersion samples the terrain after same-beat freezing and melting", VerifyImmersionAfterTerrainChange);
            run("A later fire hit melts same-beat ice before immersion", VerifyAuraTerrainOrder);
            run("A zero-durability item has no stats and cannot be spent on a zero-point refill", VerifyBrokenEquipment);
            run("Equip stack modifiers scale per copy and rejected copies stay in hand", VerifyStackEquipment);
            run("Harvest recovery sends the actual durability to the view", VerifyHarvestEquipment);
            run("Deployment keeps air and ground separate and rejects negative points", VerifyDeploymentCollisionPlane);
            run("The instant summon uses the deployed building's actual cell", VerifyInstantSummonAnchor);
            run("The board origin is an explicit move destination", VerifyMoveToOrigin);
            run("A max-HP remainder cannot extend an unhealed soul beyond ten beats", VerifySoulDecayRemainder);
            run("A locked core survives a small distance reversal", VerifyFamiliarCoreHysteresis);
            run("A familiar in weapon range stops its old route instead of chasing a core", VerifyFamiliarHoldsRange);
            run("The state hash detects divergent attachments and control state", VerifyCombatStateFields);
            run("v9 and v10 preserve their own cooldown and elemental command rules", VerifyCombatSystemsVersionIsolation);
        }

        private static void VerifySameElementLayers()
        {
            using var f = new AmberTickFixture(targetX: 450, replay: true);
            f.Sim.AttachElement(f.Target, ElementType.Pyro, 3);
            f.Cast(SkillName.Amber_DoubleShot);
            f.StepTo(14);
            var element = f.Target.GetUnitComponent<UnitElement>();
            Expect(f.DamageTicks().Length == 1 && element.DyedElement == ElementType.Pyro
                && element.DyedLayers == 3, "A weaker attachment replaced the stronger one");
        }

        private static void VerifySameBeatFreeze()
        {
            using var f = new AmberTickFixture(replay: true);
            f.Sim.AttachElement(f.Target, ElementType.Hydro);
            AddTestBeat(f, AuraHit(f, ElementType.Cryo, 0f), AuraHit(f, ElementType.Pyro, 0.15f, 2));
            f.StepTo(BattleMetrics.EffectBeatTicks);
            var reactions = f.Commands(BattleCommandType.Reaction).Select(c => c.Command.metadata);
            Expect(reactions.SequenceEqual(new[] { BattleCommand.ReactionKindFreeze, BattleCommand.ReactionKindMelt })
                && !f.Target.GetUnitComponent<UnitStatus>().IsFrozen
                && f.Target.GetUnitComponent<UnitElement>().DyedLayers == 0,
                "The second hit did not see and consume the newly created freeze");
            var applied = f.Commands(BattleCommandType.ApplyBuff).Single(c => c.Command.buffType == (int)BuffType.Freeze).Command;
            var removed = f.Commands(BattleCommandType.RemoveBuff).Single(c => c.Command.buffType == (int)BuffType.Freeze).Command;
            Expect(applied.indexInSlice < removed.indexInSlice && applied.launchMs == 0 && removed.launchMs == 150,
                "Freeze and thaw were not emitted in impact order");
        }

        private static void VerifyFreezeRefreshAtExpiry()
        {
            using var f = new AmberTickFixture(replay: true);
            f.StepTo(BattleMetrics.EffectBeatTicks - 1);
            var freeze = BuffFactory.Create(BuffType.Freeze, 1, f.Caster);
            Expect(freeze != null, "Missing freeze asset");
            freeze.RemainingSeconds = 1;
            f.Sim.ApplyBuff(f.Target, freeze, f.Caster);
            f.Sim.AttachElement(f.Target, ElementType.Hydro);
            AddTestBeat(f, AuraHit(f, ElementType.Cryo, 0f));
            f.StepTo(BattleMetrics.EffectBeatTicks);
            Expect(f.Sim.GetFreezeBuff(AmberTickFixture.Id(f.Target))?.RemainingSeconds > 0
                && f.Target.GetUnitComponent<UnitStatus>().IsFrozen
                && !f.Commands(BattleCommandType.RemoveBuff).Any(c => c.Command.buffType == (int)BuffType.Freeze),
                "The expiry list removed a buff that was refreshed after it was collected");
        }

        private static void VerifyImmersionAfterTerrainChange()
        {
            foreach (bool melt in new[] { false, true })
            {
                using var f = new AmberTickFixture(replay: true);
                var cell = f.Sim.GetPosition(f.Target);
                var after = melt ? TileType.Water : TileType.ThinIce;
                f.Sim.Map.SetTile(cell.x, cell.y, melt ? TileType.ThinIce : TileType.Water);
                f.StepTo(BattleMetrics.EffectBeatTicks - 1);
                f.Sim.AttachElement(f.Target, ElementType.Physical);
                AddTestBeat(f, new TerrainChangeEffect(cell, (int)after));
                f.StepTo(BattleMetrics.EffectBeatTicks);
                Expect(f.Sim.Map.GetTile(cell.x, cell.y) == after
                    && f.Target.GetUnitComponent<UnitElement>().DyedElement == (melt ? ElementType.Hydro : ElementType.Physical),
                    $"Immersion sampled the wrong tile (melt={melt})");
            }
        }

        private static PendingAuraHit AuraHit(AmberTickFixture f, ElementType element, float time, int layers = 1)
            => new PendingAuraHit(f.CasterId, AmberTickFixture.Id(f.Target), f.Caster, f.Target,
                element, null, time, layers: layers);

        private static void VerifyAuraTerrainOrder()
        {
            using var f = new AmberTickFixture(replay: true);
            var cell = f.Sim.GetPosition(f.Target);
            f.Sim.Map.SetTile(cell.x, cell.y, TileType.Water);
            var fire = AuraHit(f, ElementType.Pyro, 0.15f);
            fire.Request = new DamageRequest { Attacker = f.Caster, Target = f.Target, Element = (int)ElementType.Pyro,
                AttackPercent = 5 };
            AddTestBeat(f, new TerrainChangeEffect(cell, (int)TileType.ThinIce), fire);
            f.StepTo(BattleMetrics.EffectBeatTicks);
            var terrain = f.Commands(BattleCommandType.TerrainChange).Select(c => c.Command).ToArray();
            var immersion = f.Commands(BattleCommandType.ElementAttach).LastOrDefault(c =>
                c.Tick == BattleMetrics.EffectBeatTicks && c.Command.metadata == (int)ElementType.Hydro).Command;
            Expect(terrain.Select(c => (TileType)c.value).SequenceEqual(new[] { TileType.ThinIce, TileType.Water })
                && terrain[1].launchMs == 150 && immersion?.launchMs == 150
                && f.Target.GetUnitComponent<UnitElement>().DyedElement == ElementType.Hydro,
                "The fire hit used stale terrain or immersion played before the melt");
        }

        private static void AddTestBeat(AmberTickFixture f, params BattleEffect[] effects)
            => f.Sim.ApplyBuff(f.Caster, new TestBeatBuff(effects), f.Caster);

        private sealed class TestBeatBuff : BaseBuff
        {
            private readonly BattleEffect[] _effects;
            internal TestBeatBuff(BattleEffect[] effects) { _effects = effects; RemainingSeconds = -1; }
            public override BuffType Type => BuffType.Burn;
            public override List<BattleEffect> OnEffectBeat() => new List<BattleEffect>(_effects);
        }

        private static void VerifyBrokenEquipment()
        {
            using var f = new AmberTickFixture(replay: true);
            WithAttackItem(ItemName.BaronBunny, item =>
            {
                int attack = f.CasterStats.Attack;
                var equipment = f.Caster.GetUnitComponent<UnitEquipment>();
                f.Sim.GainCard(AmberTickFixture.P1, new CardId(item), 2, 0);
                EquipFromHand(f, item, 0);
                Expect(equipment.HasEquipped(item) && f.CasterStats.Attack == attack,
                    "A broken item granted active equipment stats");
                EquipFromHand(f, item, 0);
                Expect(ItemCount(f, item, 0) == 1 && f.Commands(BattleCommandType.ItemConsume).Count() == 1,
                    "A zero-point refill consumed another card");
                f.Sim.GainCard(AmberTickFixture.P1, new CardId(item), 1, 1);
                EquipFromHand(f, item, 1);
                Expect(f.CasterStats.Attack == attack + 7 && equipment.HeldAccessoryDurability(item) == 1,
                    "A real charge did not restore the stats exactly once");
                int threshold = Wargame.Instance.Context.Get<ItemConfig>().GetItemData(item)
                    .GetInt(nameof(SkillParamKey.BlockThreshold), 0);
                Expect(equipment.TryConsumeBlock(threshold, out _) && f.CasterStats.Attack == attack,
                    "Breaking the restored item did not remove its stats");
            });
        }

        private static void VerifyStackEquipment()
        {
            using var f = new AmberTickFixture(replay: true);
            WithAttackItem(ItemName.Magatama, item =>
            {
                int attack = f.CasterStats.Attack;
                int limit = UnitEquipment.StackLimitOf(item);
                Expect(limit > 1, "The stack fixture needs a cap above one");
                f.Sim.GainCard(AmberTickFixture.P1, new CardId(item), limit + 1, 0);
                for (int i = 0; i <= limit; i++) EquipFromHand(f, item, 0);
                var equipment = f.Caster.GetUnitComponent<UnitEquipment>();
                Expect(equipment.Accessories.Count(slot => slot == item) == 1
                    && equipment.HeldAccessoryDurability(item) == limit && ItemCount(f, item, 0) == 1
                    && f.CasterStats.Attack == attack + 7 * limit, "The slot counter, card spend and stats disagreed");
            });
        }

        private static void VerifyHarvestEquipment()
        {
            using var f = new AmberTickFixture(replay: true);
            var item = ItemName.BaronBunny;
            f.Sim.GainCard(AmberTickFixture.P1, new CardId(item), 1, 0);
            EquipFromHand(f, item, 0);
            Expect(f.Sim.TryAddResourceNode(new ResourceNodeState { cell = f.Sim.GetPosition(f.Caster),
                kind = (int)ResourceNodeKind.MoraPile, remainingCharges = 1, harvestSeconds = 1 }),
                "Could not place a node under the collector");
            f.StepTo(40);
            var harvest = f.Commands(BattleCommandType.ResourceHarvest).Single();
            var updates = f.Commands(BattleCommandType.EquipItem).Where(c => c.Tick == harvest.Tick).ToArray();
            Expect(updates.Length == 1 && updates[0].Command.value == (int)item && updates[0].Command.buffLevel == 1
                && f.Caster.GetUnitComponent<UnitEquipment>().HeldAccessoryDurability(item) == 1,
                "Collecting recovered the item without refreshing its durability command");
        }

        private static void WithAttackItem(ItemName item, Action<ItemName> test)
        {
            var data = Wargame.Instance.Context.Get<ItemConfig>().GetItemData(item);
            Expect(data != null, $"Missing {item} asset");
            var old = data.equipStats;
            try
            {
                data.equipStats = new List<ItemConfig.EquipStatEntry> { new ItemConfig.EquipStatEntry(StatType.Attack, 7) };
                test(item);
            }
            finally { data.equipStats = old; }
        }

        private static void EquipFromHand(AmberTickFixture f, ItemName item, int durability)
            => SubmitCombatSystemAction(f, new ActionData { actionType = ActionType.EquipItem,
                targetUnitId = f.CasterId, equipItemId = (int)item, equipDurability = durability });

        private static int ItemCount(AmberTickFixture f, ItemName item, int durability)
            => f.Sim.GetHand(AmberTickFixture.P1).Where(c => c.AsCardId() == new CardId(item) && c.durability == durability)
                .Sum(c => c.count);

        private static void SubmitCombatSystemAction(AmberTickFixture f, ActionData action)
        {
            action.playerId = AmberTickFixture.P1;
            action.submitTick = f.Flow.CurrentTick;
            action.turnNumber = f.Flow.CurrentSecond;
            Expect(f.Flow.ApplyReplaySubmit(action), $"Input not accepted: {action.actionType}");
        }

        private static void VerifyDeploymentCollisionPlane()
        {
            using var f = new AmberTickFixture(replay: true);
            var data = new UnitConfig.UnitData { unitType = UnitType.Character, normalMoveType = ForceType.Fly };
            Expect(DeployUnitExecutor.IsDeployPointValid(f.Sim, AmberTickFixture.P1, 50, 50, data),
                "A ground-layer core blocked a flying deployment");
            Expect(!DeployUnitExecutor.IsDeployPointValid(f.Sim, AmberTickFixture.P1, -1, 120, data),
                "Negative centimetres aliased to tile zero");
            data.normalMoveType = ForceType.Walk;
            Expect(!DeployUnitExecutor.IsDeployPointValid(f.Sim, AmberTickFixture.P1, 50, 50, data),
                "A ground deployment overlapped its core");
        }

        private static void VerifyInstantSummonAnchor()
        {
            using var f = new AmberTickFixture(replay: true);
            var data = Wargame.Instance.Context.Get<UnitConfig>().GetUnitData(UnitName.FavoniusBanner);
            var effect = data.建筑效果;
            var summon = data.召唤单位;
            try
            {
                data.建筑效果 = BuildingEffectKind.PeriodicSummon;
                data.召唤单位 = UnitName.KnightOfFavonius;
                f.Sim.GainCard(AmberTickFixture.P1, new CardId(ItemName.Mora), 1000);
                f.Sim.GainCard(AmberTickFixture.P1, new CardId(UnitName.FavoniusBanner), 1);
                SubmitCombatSystemAction(f, new ActionData { actionType = ActionType.DeployUnit,
                    deployUnitName = (int)data.unitName, deployX = 345, deployZ = 50 });
                var spawned = f.Commands(BattleCommandType.Summon).Select(c => c.Command.summonUnit).ToArray();
                Expect(spawned.Length == 2 && spawned[0].PosXCm() == 345 && spawned[0].PosZCm() == 50
                    && spawned[1].position.SquaredEuclideanCmTo(spawned[0].position) == 10000,
                    "The periodic building summoned beside the default cell instead of beside itself");
            }
            finally { data.建筑效果 = effect; data.召唤单位 = summon; }
        }

        private static void VerifyMoveToOrigin()
        {
            using var f = new AmberTickFixture(replay: true);
            var core = f.Sim.SortedUnits().First(k => BattleHeuristics.IsCore(k.Value)
                && k.Value.GetUnitComponent<UnitIdentity>().Team == TeamType.A).Value;
            f.Sim.SetPosCm(core, 350, 50);
            SubmitCombatSystemAction(f, new ActionData { actionType = ActionType.Move, unitId = f.CasterId,
                moveAtPoint = true, targetX = 0, targetZ = 0 });
            var move = f.Commands(BattleCommandType.Move).Single().Command;
            Expect(move.path.Count > 0 && move.hitX == 0 && move.hitY == 0, "The origin did not produce a real route");
            f.StepTo(100);
            Expect(f.Sim.GetPosCm(f.Caster) == Vector2Int.zero, "The explicit origin route did not arrive");
        }

        private static void VerifySoulDecayRemainder()
        {
            using var f = new AmberTickFixture(targetX: 450, replay: true);
            f.Sim.ApplyDamage(f.Target, f.TargetStats.HP - 1);
            f.Cast(SkillName.Amber_DoubleShot);
            f.StepTo(14);
            string corpse = AmberTickFixture.Id(f.Target);
            var soul = f.Sim.GetLinkedSoul(corpse);
            Expect(soul != null, "Missing linked soul");
            soul.GetUnitComponent<UnitStats>().SetStatStruct(StatType.HP, new RangedInt(0, 101, 101));
            int lastBeat = (soul.DeployedSecond + 10) * BattleMetrics.TicksPerSecond;
            f.StepTo(lastBeat - 1);
            Expect(f.Sim.GetLinkedSoul(corpse) != null, "Soul decayed before the ten-beat window");
            f.StepTo(lastBeat);
            Expect(f.Sim.GetLinkedSoul(corpse) == null && f.Sim.GetUnit(corpse) == null,
                "The percentage rounding left an extra HP after ten beats");
        }

        private static void VerifyFamiliarCoreHysteresis()
        {
            using var f = new AmberTickFixture(targetX: 1450, targetZ: 550, replay: true);
            var right = f.Sim.SortedUnits().First(k => BattleHeuristics.IsCore(k.Value)
                && k.Value.GetUnitComponent<UnitIdentity>().Team == TeamType.B).Value;
            var left = f.Spawn(1, UnitName.ProtocolCore, 350, 350);
            f.Sim.SetPosCm(right, 850, 350);
            f.Caster.TierOverrideStars = 1;
            f.Caster.Skills.Clear();
            f.Sim.SetPosCm(f.Caster, 590, 350);
            ActionData Choose() => FamiliarBrain.DecideAll(f.Sim, 3).SingleOrDefault(a => a.unitId == f.CasterId);
            Expect(Choose()?.targetX < 590 && f.Sim.GetPosCm(left).x == 350, "The nearer left core was not selected");
            f.Sim.SetPosCm(f.Caster, 610, 350);
            Expect(Choose()?.targetX < 610 && f.Caster.FamiliarCoreTargetId == AmberTickFixture.Id(left),
                "The other core beat the locked core without clearing the hysteresis threshold");
            f.Sim.SetPosCm(f.Caster, 790, 350);
            var prediction = FamiliarBrain.DecideOne(f.Sim, f.Sim.TakeSnapshot(3), f.CasterId, f.Caster, 3);
            Expect(prediction?.targetX > 790 && f.Caster.FamiliarCoreTargetId == AmberTickFixture.Id(left),
                "A prediction mutated the authoritative lock");
            Expect(Choose()?.targetX > 790 && f.Caster.FamiliarCoreTargetId == AmberTickFixture.Id(right),
                "The other core was not selected after clearing the hysteresis threshold");
        }

        private static void VerifyFamiliarHoldsRange()
        {
            using var f = new AmberTickFixture(targetX: 450, replay: true);
            var cooldown = f.Caster.Skills.Single(s => s.RawData?.skillID == SkillName.Amber_DoubleShot).RawData;
            f.Caster.TierOverrideStars = 1;
            f.Sim.ConsumeSkillCooldown(f.CasterId, SkillType.Normal, cooldown);
            SetTestRoute(f, f.Caster, new Vector2IntCm(1200, 350));
            var actions = FamiliarBrain.DecideAll(f.Sim, 3);
            var stop = actions.SingleOrDefault(a => a.unitId == f.CasterId);
            Expect(stop?.targetX == 150 && stop.targetZ == 350, "The familiar tried to leave its firing position");
            new BattleResolver(f.Sim, f.Wire, f.Flow).ResolveAiActions(actions);
            Expect(!f.Sim.IsUnitMoving(f.CasterId), "The old route survived the stop command");
        }

        private static void VerifyCombatStateFields()
        {
            using var host = new AmberTickFixture(replay: true);
            using var peer = new AmberTickFixture(replay: true);
            Expect(SameState(host.Sim, peer.Sim), "Initial states differed");
            peer.Sim.AttachElement(peer.Target, ElementType.Hydro, 2);
            Expect(!SameState(host.Sim, peer.Sim), "Attachment desync was invisible");
            host.Sim.AttachElement(host.Target, ElementType.Hydro, 2);
            Expect(SameState(host.Sim, peer.Sim), "Equal attachments hashed differently");
            peer.Target.GetUnitComponent<UnitStatus>().SetStatus(StatusType.Silenced, true);
            Expect(!SameState(host.Sim, peer.Sim), "Control-state desync was invisible");
        }

        private static void VerifyCombatSystemsVersionIsolation()
        {
            foreach (int format in new[] { ReplayHeaderLine.CombatRevisionFormat, ReplayHeaderLine.CombatSystemsFormat })
            {
                bool revised = format == ReplayHeaderLine.CombatSystemsFormat;
                using var f = new AmberTickFixture(targetX: 450, format: format, replay: true);
                f.Sim.AttachElement(f.Target, ElementType.Pyro, 3);
                f.Cast(SkillName.Amber_DoubleShot);
                Expect(f.Sim.SkillCdRemainTicks(f.CasterId, SkillType.Normal) == (revised ? 80 : 60), $"v{format}: cooldown");
                f.StepTo(14);
                var attach = f.Commands(BattleCommandType.ElementAttach).Single().Command;
                int layers = f.Target.GetUnitComponent<UnitElement>().DyedLayers;
                Expect(layers == (revised ? 3 : 1) && attach.value == (revised ? 3 : 0), $"v{format}: attachment");
            }
        }
    }
}
