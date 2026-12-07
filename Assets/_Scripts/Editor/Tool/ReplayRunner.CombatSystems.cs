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
            run("Quick harvest uses the actual walking tick, including the last step", VerifyQuickHarvestMovement);
            run("Deployment keeps air and ground separate and rejects negative points", VerifyDeploymentCollisionPlane);
            run("Only switching between living controlled characters triggers the outgoing Outro", VerifySwitchOutro);
            run("Quick cast resolves range, wounded allies, and stable target ties", VerifyQuickSkillTarget);
            run("Repeat deployment binds C1, C2 and C3 from the settled state before the next snapshot", VerifyRepeatDeployConstellation);
            run("First deployment applies its C0; sole cards select automatically and multi-card C0 requires a choice", VerifyStartingConstellation);
            run("A C branch is selectable, settles once, and cannot be reused in the next tier", VerifyThreeBranchConstellation);
            run("Upgrades require a configured branch; corpses stay dead and normal deployment is unchanged", VerifyUpgradeRouting);
            run("The instant summon uses the deployed building's actual cell", VerifyInstantSummonAnchor);
            run("The board origin is an explicit move destination", VerifyMoveToOrigin);
            run("A max-HP remainder cannot extend an unhealed soul beyond ten beats", VerifySoulDecayRemainder);
            run("A locked core survives a small distance reversal", VerifyFamiliarCoreHysteresis);
            run("A familiar in weapon range stops its old route instead of chasing a core", VerifyFamiliarHoldsRange);
            run("The state hash detects divergent attachments and control state", VerifyCombatStateFields);
            run("v9 and v10 preserve their own cooldown and elemental command rules", VerifyCombatSystemsVersionIsolation);
            run("Same-tick fire and ice read the terrain left by the preceding contact", VerifyTickTerrainContacts);
            run("Silence blocks direct and buffered combat skills without taking movement away", VerifySilence);
            run("Buff effect periods use their own second-based configuration", VerifyIndependentBuffPeriod);
            run("AI recast windows are isolated by battle and expire on the configured tick", VerifyAiRecastIsolation);
            run("AI stances and opponent histories survive interleaved battles", VerifyAiBattleMemory);
            run("Only core HP affects core threat and endgame strategy", VerifyStrategistCoreHealth);
            run("Last rival team opens endgame in a three-team match, not a normal duel", VerifyStrategistLastRival);
            run("Forecasts do not claim a chase target and another battle cannot erase it", VerifyCompanionChaseMemory);
            run("Threat maps refresh within a second and ignore a caster still locked in recovery", VerifyThreatWindow);
            run("Periodic summons wait the full interval and retry a blocked spawn", VerifyPeriodicSummonTiming);
            run("Independent building intervals keep their own world-second cadence", VerifyIndependentBuildingPeriods);
            run("Leaving layout edit restores spectating or the actual team result", VerifySpectatorHudStatus);
        }

        private static void VerifyAiRecastIsolation()
        {
            using var a = new AmberTickFixture(replay: true);
            using var b = new AmberTickFixture(replay: true);
            int slot = DoubleShotFor(a.Caster).skillIndex;
            var tuning = AITuningConfig.Instance;
            int originalInterval = tuning.aiRecastIntervalSeconds;
            try
            {
                tuning.aiRecastIntervalSeconds = 3;
                a.Cast(SkillName.Amber_DoubleShot);
                bool Throttled(AmberTickFixture f, int index) => BattleHeuristics.AiCastThrottled(f.Sim, f.Caster, index);
                Expect(a.CasterId == b.CasterId && Throttled(a, slot) && !Throttled(a, slot + 1),
                    "Only the slot that actually cast should be throttled");
                b.StepTo(20);
                Expect(!Throttled(b, slot), "Another battle inherited a cast");
                b.Cast(SkillName.Amber_DoubleShot);
                a.StepTo(59);
                Expect(Throttled(a, slot), "The second battle erased the first battle's recast window");
                a.StepTo(60);
                Expect(!Throttled(a, slot) && Throttled(b, slot), "The first expiry incorrectly affected the second battle");
                b.StepTo(79);
                Expect(Throttled(b, slot), "The second window expired a tick early");
                b.StepTo(80);
                Expect(!Throttled(b, slot), "The second window did not expire at three seconds");
            }
            finally { tuning.aiRecastIntervalSeconds = originalInterval; }
        }

        private static void VerifyAiBattleMemory()
        {
            using var a = new AmberTickFixture(replay: true);
            using var b = new AmberTickFixture(replay: true);
            var enemyCore = a.Sim.GetLivingCore(AmberTickFixture.P2);
            a.Sim.ApplyDamage(enemyCore, enemyCore.GetUnitComponent<UnitStats>().HP - 1);
            var first = Strategy(a, 1);
            Expect(first.Stance == AIStrategist.AIStance.Endgame, "Fixture did not enter endgame");
            Expect(Strategy(b, 1).Stance != AIStrategist.AIStance.Endgame, "The second match inherited the first stance");
            a.Sim.ApplyHeal(enemyCore, enemyCore.GetUnitComponent<UnitStats>().GetStatStruct(StatType.HP).Max);
            Expect(Strategy(a, 2) == first && first.Stance == AIStrategist.AIStance.Endgame,
                "The first match lost its latched endgame stance while the second advanced");

            var attack = new List<ActionData> { DoubleShotFor(a.Caster) };
            var pass = new List<ActionData> { new ActionData { playerId = AmberTickFixture.P1, actionType = ActionType.Pass } };
            a.Sim.OpponentProfiles.ObserveSecondActions(attack, 1);
            b.Sim.OpponentProfiles.ObserveSecondActions(pass, 1);
            a.Sim.OpponentProfiles.ObserveSecondActions(attack, 2);
            var samples = a.Sim.OpponentProfiles.AllProfiles[AmberTickFixture.P1].Assertiveness;
            Expect(samples.Count == 2 && samples.WeightedValue(2) == 1f, "The first match lost a sample or mixed in the second match's pass");
            Expect(b.Sim.OpponentProfiles.AllProfiles[AmberTickFixture.P1].Assertiveness.Count == 1
                && b.Sim.OpponentProfiles.AllProfiles[AmberTickFixture.P1].Assertiveness.Latest == 0f,
                "The second match lost its non-attack sample");
        }

        private static AIStrategist.StrategistState Strategy(AmberTickFixture f, int second)
            => f.Sim.Strategist.UpdateForSecond(f.Sim.TakeSnapshot(second), AmberTickFixture.P1, TeamType.A, second);

        private static void VerifyStrategistCoreHealth()
        {
            using var f = new AmberTickFixture(replay: true);
            foreach (int player in new[] { 0, 1 })
            {
                var shop = f.Spawn(player, UnitName.FavoniusBanner, 650, player == 0 ? 150 : 550);
                shop.TierOverrideStars = 3;
                f.Sim.ApplyDamage(shop, shop.GetUnitComponent<UnitStats>().HP - 1);
            }
            var state = Strategy(f, 2);
            Expect(state.MyCoreHpRatio == 1f && state.EnemyCoreHpRatio == 1f
                && state.Stance != AIStrategist.AIStance.Endgame, "A damaged support building was treated as a core");
            Expect(state.StaminaFloor == 0, "Buildings consumed the AI's companion stamina reserve");
            var enemyCore = f.Sim.GetLivingCore(AmberTickFixture.P2);
            f.Sim.ApplyDamage(enemyCore, enemyCore.GetUnitComponent<UnitStats>().HP - 1);
            Expect(Strategy(f, 3).Stance == AIStrategist.AIStance.Endgame, "An actual core at 1 HP did not open endgame");
        }

        private static void VerifyStrategistLastRival()
        {
            using var f = new AmberTickFixture(replay: true);
            Expect(Strategy(f, 1).Stance != AIStrategist.AIStance.Endgame, "A normal duel opened in endgame");
            const string third = "C1";
            f.Sim.RegisterPlayer(third, TeamType.C, AIDifficulty.Grandmaster, 100);
            var core = SpawnFixture(f.Sim, new ReplayPlayerLine { playerId = third, team = (int)TeamType.C },
                UnitName.ProtocolCore, new BattleCell(9, 0));
            Expect(Strategy(f, 2).Stance != AIStrategist.AIStance.Endgame, "Endgame opened before a rival team was eliminated");
            f.Sim.ApplyDamage(core, core.GetUnitComponent<UnitStats>().HP);
            f.Sim.ResolveDeaths(new[] { core });
            f.Sim.RemoveUnit(core);
            Expect(Strategy(f, 3).Stance == AIStrategist.AIStance.Endgame,
                "The strategic endgame check forgot that the match started with three teams");
        }

        private static void VerifyCompanionChaseMemory()
        {
            using var f = new AmberTickFixture(targetX: 1450, replay: true);
            using var other = new AmberTickFixture(replay: true);
            var chaser = f.Spawn(0, UnitName.Kaeya, 550, 350);
            chaser.Skills.Clear();
            f.Spawn(1, UnitName.Kaeya, 250, 350);
            f.Spawn(1, UnitName.Kaeya, 900, 350);
            CompanionBrain.DecideAll(f.Sim, 3, null); // Same match, before the chaser is eligible for an actual decision.
            chaser.TierOverrideStars = 3;
            ActionData ForecastMove()
            {
                var tracker = new CompanionBrain.CandidateTracker();
                CompanionBrain.ScoreUnitCandidates(f.Sim, f.Sim.TakeSnapshot(3), chaser, AmberTickFixture.P1, TeamType.A,
                    3, tracker, null, null);
                return tracker.Best;
            }
            ActionData DecideMove() => CompanionBrain.DecideAll(f.Sim, 3, null)
                .SingleOrDefault(a => a.unitId == AmberTickFixture.Id(chaser));

            Expect(ForecastMove()?.targetX < 550, "The forecast did not predict a leftward chase");
            f.Sim.SetPosCm(chaser, 650, 350);
            Expect(DecideMove()?.targetX > 650, "A speculative score pinned the chase to the left target");
            CompanionBrain.DecideAll(other.Sim, 3, null);
            f.Sim.SetPosCm(chaser, 550, 350);
            Expect(DecideMove()?.targetX > 550, "Another battle erased the actual chase lock");
        }

        private static void VerifyThreatWindow()
        {
            using var f = new AmberTickFixture(targetX: 1450, replay: true);
            var archer = f.Spawn(1, UnitName.Amber, 450, 350);
            archer.GetUnitComponent<UnitStats>().SetBaseValue(StatType.Attack, 250);
            string archerId = AmberTickFixture.Id(archer);
            var before = f.Sim.TakeSnapshot(0);
            var first = OpponentThreatModel.BuildCached(f.Sim, before, TeamType.A, 0);
            Expect(first.ExpectedDamageOnAlly.ContainsKey(f.CasterId)
                && ReferenceEquals(first, OpponentThreatModel.BuildCached(f.Sim, before, TeamType.A, 0)),
                "A ready caster was missing from the threat map or the same decision rebuilt it");
            f.StepTo(BattleMetrics.AiBeatTicks);
            f.Sim.BeginCastLock(archer, archerId, BattleMetrics.AiBeatTicks);
            var second = OpponentThreatModel.BuildCached(f.Sim, f.Sim.TakeSnapshot(0), TeamType.A, 0);
            Expect(!ReferenceEquals(first, second) && !second.EnemyThreatScore.ContainsKey(archerId),
                "The next half-second decision still predicted a cast during recovery");
            // A new view of the same tick must not reuse a map from before an intervening input.
            f.Sim.SetPosCm(f.Caster, 150, 150);
            var after = OpponentThreatModel.BuildCached(f.Sim, f.Sim.TakeSnapshot(0), TeamType.A, 0);
            Expect(!ReferenceEquals(second, after), "Distinct snapshots shared one speculative map");
        }

        private static void VerifyPeriodicSummonTiming()
        {
            using var f = new AmberTickFixture(replay: true);
            var data = Wargame.Instance.Context.Get<UnitConfig>().GetUnitData(UnitName.FavoniusBanner);
            var original = (data.建筑效果, data.召唤单位, data.summonIntervalSeconds);
            try
            {
                data.建筑效果 = BuildingEffectKind.PeriodicSummon;
                data.召唤单位 = UnitName.KnightOfFavonius;
                data.summonIntervalSeconds = 3;
                f.StepTo(21); // A deployment one tick after a world-second boundary must not round backward.
                f.Sim.GainCard(AmberTickFixture.P1, new CardId(ItemName.Mora), 1000);
                f.Sim.GainCard(AmberTickFixture.P1, new CardId(UnitName.FavoniusBanner), 1);
                SubmitCombatSystemAction(f, new ActionData { actionType = ActionType.DeployUnit,
                    deployUnitName = (int)data.unitName, deployX = 345, deployZ = 50 });
                int[] Summons() => f.Commands(BattleCommandType.Summon)
                    .Where(c => c.Command.summonUnit.unitName == nameof(UnitName.KnightOfFavonius)).Select(c => c.Tick).ToArray();
                Expect(Summons().SequenceEqual(new[] { 21 }), "The building did not summon immediately");
                f.StepTo(99);
                Expect(Summons().SequenceEqual(new[] { 21 }), "The first periodic summon fired less than three seconds after deployment");
                var map = f.Sim.Map;
                for (int x = 0; x < map.width; x++)
                for (int z = 0; z < map.height; z++) map.SetTile(x, z, TileType.None);
                f.StepTo(100); // No legal cell at the due beat.
                Expect(Summons().SequenceEqual(new[] { 21 }), "An obstructed summon spawned without a legal cell");
                map.SetTile(4, 1, TileType.Plain);
                f.StepTo(119);
                Expect(Summons().Length == 1, "A retry happened between whole-second beats");
                f.StepTo(120);
                Expect(Summons().SequenceEqual(new[] { 21, 120 }), "A blocked spawn did not retry on the next beat");
                map.SetTile(5, 1, TileType.Plain);
                f.StepTo(180);
                Expect(Summons().SequenceEqual(new[] { 21, 120, 180 }), "The next interval did not start at the successful retry");
            }
            finally { (data.建筑效果, data.召唤单位, data.summonIntervalSeconds) = original; }
        }

        private static void VerifyIndependentBuildingPeriods()
        {
            using var f = new AmberTickFixture(replay: true);
            var banner = f.Spawn(0, UnitName.FavoniusBanner, 250, 350).RawData;
            var restaurant = f.Spawn(0, UnitName.GoodHunter, 350, 250).RawData;
            var original = (banner.effectIntervalSeconds, restaurant.effectIntervalSeconds);
            try
            {
                banner.effectIntervalSeconds = 2;
                restaurant.effectIntervalSeconds = 3;
                f.StepTo(6 * BattleMetrics.TicksPerSecond);
                var statChanges = f.Commands(BattleCommandType.StatChange).ToList();
                var energyTicks = statChanges.Where(c => c.Command.targetUnitId == f.CasterId
                    && c.Command.metadata == BattleCommand.StatKindEnergy && c.Command.value > 0).Select(c => c.Tick);
                var incomeTicks = statChanges.Where(c => c.Command.targetUnitId == AmberTickFixture.P1
                    && c.Command.metadata == BattleCommand.StatKindMora && c.Command.value == restaurant.效果数值).ToList();
                Expect(energyTicks.SequenceEqual(new[] { 40, 80, 120 })
                    && incomeTicks.Select(c => c.Tick).SequenceEqual(new[] { 60, 120 })
                    && incomeTicks.All(c => c.Tick == c.Command.tick), "The buildings shared a cadence or lost their command tick");
            }
            finally { (banner.effectIntervalSeconds, restaurant.effectIntervalSeconds) = original; }
        }

        private static void VerifySpectatorHudStatus()
        {
            const string select = "Battle_TipSelect";
            string Tip(bool editing, BattlePhase phase, bool eliminated, BattleOverMessage over = null)
                => BattleHudStatus.TipKey(select, editing, phase, eliminated, over, TeamType.A);
            Expect(Tip(false, BattlePhase.Selecting, false) == select
                && BattleHudStatus.CanParticipate(BattlePhase.Selecting, false, null), "An active seat lost its controls");
            Expect(Tip(true, BattlePhase.Selecting, true) == "Battle_LayoutHint"
                && Tip(false, BattlePhase.Selecting, true) == "Battle_EliminatedSpectating"
                && !BattleHudStatus.CanParticipate(BattlePhase.Selecting, true, null),
                "Layout exit restored combat controls or showed a team defeat instead of spectating");
            foreach (var (winner, expected) in new[] { ((int)TeamType.A, "Battle_Victory"),
                ((int)TeamType.B, "Battle_Defeat"), (BattleOverMessage.Draw, "Battle_Draw") })
            {
                var over = new BattleOverMessage { winnerTeam = winner };
                Expect(Tip(true, BattlePhase.Finished, true, over) == "Battle_LayoutHint"
                    && Tip(false, BattlePhase.Finished, true, over) == expected
                    && !BattleHudStatus.CanParticipate(BattlePhase.Finished, false, over),
                    "A final team result was lost when layout edit closed");
            }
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

        private static void VerifyTickTerrainContacts()
        {
            foreach (bool startsFrozen in new[] { false, true })
            foreach (bool repeat in new[] { false, true })
            {
                using var f = new AmberTickFixture(targetX: 350, replay: true);
                var cell = f.Sim.GetPosition(f.Target);
                var original = startsFrozen ? TileType.ThinIce : TileType.Water;
                var flipped = startsFrozen ? TileType.Water : TileType.ThinIce;
                f.Sim.Map.SetTile(cell.x, cell.y, original);
                var timeline = ScriptableObject.CreateInstance<SkillTimelineAsset>();
                try
                {
                    timeline.clips.Add(new SkillTimelineClip { kind = (int)SkillJudgmentKind.LineBurst,
                        startTime = BattleMetrics.TickSeconds, maxRange = 400 });
                    var first = startsFrozen ? ElementType.Pyro : ElementType.Cryo;
                    var second = repeat ? first : startsFrozen ? ElementType.Cryo : ElementType.Pyro;
                    var scheduled = new List<BattleEffect> { Impact(first), Impact(second) };
                    TickSkillResolver.Schedule(f.Sim, scheduled, new List<BattleCommand>());
                    f.StepTo(1);
                    var changes = f.Commands(BattleCommandType.TerrainChange).Select(c => (TileType)c.Command.value);
                    Expect(changes.SequenceEqual(repeat ? new[] { flipped } : new[] { flipped, original })
                        && f.Sim.Map.GetTile(cell.x, cell.y) == (repeat ? flipped : original),
                        $"同拍地形顺序错误：{original}, {first} → {second}，实际 [{string.Join(",", changes)}]");

                    BattleEffect Impact(ElementType element)
                        => new TickSkillResolver.Request(new ActionData { playerId = AmberTickFixture.P1, unitId = f.CasterId },
                            new SkillConfig.SkillData { timeline = timeline,
                                effects = new List<SkillEffectConfig> { new SkillEffectConfig { element = element } } },
                            150, 350, new Vector2Int(1000, 0), 1000);
                }
                finally { UnityEngine.Object.DestroyImmediate(timeline); }
            }
        }

        private static void VerifySilence()
        {
            foreach (var skill in new[] { SkillName.Amber_DoubleShot, SkillName.Amber_ArrowRain })
            {
                using var f = new AmberTickFixture(replay: true);
                var status = f.Caster.GetUnitComponent<UnitStatus>();
                status.SetStatus(StatusType.Silenced, true);
                var stamina = f.Sim.GetStamina(AmberTickFixture.P1);
                f.Sim.ApplyEnergy(f.Caster, f.CasterStats.GetStatStruct(StatType.Energy).Max);
                int energy = f.CasterStats.Energy;
                f.Cast(skill);
                Expect(!f.Commands(BattleCommandType.SkillCast).Any() && f.Sim.GetStamina(AmberTickFixture.P1) == stamina
                    && f.CasterStats.Energy == energy && !f.Sim.IsSkillOnCooldown(f.CasterId, SkillType.Normal)
                    && !f.Sim.IsSkillOnCooldown(f.CasterId, SkillType.Burst), $"沉默时仍施放 {skill} 或扣除了消耗");
                f.Hold(f.Caster, AmberTickFixture.P1, 1000, 0);
                f.StepTo(2);
                Expect(f.Sim.GetPosCm(f.Caster).x > 150, "沉默阻止了摇杆移动");
                status.SetStatus(StatusType.Silenced, false);
                f.Cast(skill);
                Expect(f.Commands(BattleCommandType.SkillCast).Count() == 1, "解除沉默后不能施法");
            }

            using (var f = new AmberTickFixture(replay: true))
            {
                f.Sim.BeginCastLock(f.Caster, f.CasterId, 4);
                f.Cast(SkillName.Amber_DoubleShot, buffered: true);
                Expect(f.Sim.HasBufferedSkills, "测试前置：僵直中技能应已缓冲");
                var status = f.Caster.GetUnitComponent<UnitStatus>();
                status.SetStatus(StatusType.Silenced, true);
                f.StepTo(1);
                Expect(!f.Sim.HasBufferedSkills, "沉默没有取消已缓冲的战技");
                status.SetStatus(StatusType.Silenced, false);
                f.StepTo(4);
                Expect(!f.Commands(BattleCommandType.SkillCast).Any(), "被沉默取消的技能在解控后偷放");
            }
        }

        private static void VerifySameBeatFreeze()
        {
            using var f = new AmberTickFixture(replay: true);
            f.Sim.AttachElement(f.Target, ElementType.Hydro);
            AddTestBeat(f, AuraHit(f, ElementType.Cryo, 0f), AuraHit(f, ElementType.Pyro, 0.15f, 2));
            f.StepTo((2 * BattleMetrics.TicksPerSecond));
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
            f.StepTo((2 * BattleMetrics.TicksPerSecond) - 1);
            var freeze = BuffFactory.Create(BuffType.Freeze, 1, f.Caster);
            Expect(freeze != null, "Missing freeze asset");
            freeze.RemainingSeconds = 1;
            f.Sim.ApplyBuff(f.Target, freeze, f.Caster);
            f.Sim.AttachElement(f.Target, ElementType.Hydro);
            AddTestBeat(f, AuraHit(f, ElementType.Cryo, 0f));
            f.StepTo((2 * BattleMetrics.TicksPerSecond));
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
                f.StepTo((2 * BattleMetrics.TicksPerSecond) - 1);
                f.Sim.AttachElement(f.Target, ElementType.Physical);
                AddTestBeat(f, new TerrainChangeEffect(cell, (int)after));
                f.StepTo((2 * BattleMetrics.TicksPerSecond));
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
            f.StepTo((2 * BattleMetrics.TicksPerSecond));
            var terrain = f.Commands(BattleCommandType.TerrainChange).Select(c => c.Command).ToArray();
            var immersion = f.Commands(BattleCommandType.ElementAttach).LastOrDefault(c =>
                c.Tick == (2 * BattleMetrics.TicksPerSecond) && c.Command.metadata == (int)ElementType.Hydro).Command;
            Expect(terrain.Select(c => (TileType)c.value).SequenceEqual(new[] { TileType.ThinIce, TileType.Water })
                && terrain[1].launchMs == 150 && immersion?.launchMs == 150
                && f.Target.GetUnitComponent<UnitElement>().DyedElement == ElementType.Hydro,
                "The fire hit used stale terrain or immersion played before the melt");
        }

        private static void VerifyIndependentBuffPeriod()
        {
            using var f = new AmberTickFixture(replay: true);
            var effects = new BattleEffect[]
            {
                new EnergyEffect(f.CasterId, 5, EnergyEffect.CategoryBuildingGain),
            };
            f.Sim.ApplyBuff(f.Caster, new TestBeatBuff(effects, 3), f.Caster);
            f.StepTo(59);
            Expect(f.CasterStats.Energy == 0, "A three-second buff fired on the old two-second beat");
            f.StepTo(60);
            Expect(f.CasterStats.Energy == 5, "The configured three-second buff did not fire at second 3");
            f.StepTo(120);
            Expect(f.CasterStats.Energy == 10, "The configured three-second buff did not repeat at second 6");
        }

        private static void AddTestBeat(AmberTickFixture f, params BattleEffect[] effects)
            => f.Sim.ApplyBuff(f.Caster, new TestBeatBuff(effects), f.Caster);

        private sealed class TestBeatBuff : BaseBuff
        {
            private readonly BattleEffect[] _effects;
            private readonly int _interval;
            internal TestBeatBuff(BattleEffect[] effects, int interval = 2)
            {
                _effects = effects;
                _interval = interval;
                RemainingSeconds = -1;
            }
            public override BuffType Type => BuffType.Burn;
            public override int EffectIntervalSeconds => _interval;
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

        private static void VerifyQuickHarvestMovement()
        {
            using (var f = new AmberTickFixture(replay: true))
            {
                f.Sim.SetPosCm(f.Caster, 199, 350); // 51 cm from the node; only the final centimeter enters range.
                AddNode(f, new BattleCell(2, 3));
                f.MoveTo(f.Caster, AmberTickFixture.P1, 200, 350);
                f.StepTo(1);
                Expect(!f.Sim.IsUnitMoving(f.CasterId) && f.Sim.GetPosCm(f.Caster).x == 200,
                    "测试前置：应在第 1 拍走完最后一厘米");
                Expect(f.Commands(BattleCommandType.ResourceHarvest).SingleOrDefault().Tick == 1
                    && !f.Commands(BattleCommandType.HarvestChannelStart).Any(), "走到终点的一拍未触发快捷采集");
            }

            foreach (bool pushed in new[] { false, true })
            {
                using var f = new AmberTickFixture(replay: true);
                AddNode(f, f.Sim.GetPosition(f.Caster));
                var at = f.Sim.GetPosCm(f.Caster);
                f.MoveTo(f.Caster, AmberTickFixture.P1, 250, 350);
                f.CasterStats.SetBaseValue(StatType.MoveSpeed, 0);
                if (pushed) f.Spawn(0, UnitName.Amber, 190, 350);
                f.StepTo(1);
                Expect(f.Sim.IsUnitMoving(f.CasterId) && (f.Sim.GetPosCm(f.Caster) != at) == pushed,
                    "测试前置：在途指令没有主动移动，只有可选推挤");
                Expect(!f.Commands(BattleCommandType.ResourceHarvest).Any()
                    && f.Commands(BattleCommandType.HarvestChannelStart).Any(c => c.Command.actorUnitId == f.CasterId),
                    "排队或被动受推被误算为快速采集");
            }

            static void AddNode(AmberTickFixture f, BattleCell cell)
                => Expect(f.Sim.TryAddResourceNode(new ResourceNodeState { cell = cell,
                    kind = (int)ResourceNodeKind.MoraPile, remainingCharges = 2, harvestSeconds = 1 }),
                    "测试资源点未生成");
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

        private static void VerifySwitchOutro()
        {
            const string player = AmberTickFixture.P1;
            foreach (bool networked in new[] { false, true })
            {
                using var host = new AmberTickFixture(networked: networked);
                using var peer = networked ? new AmberTickFixture(networked: true, host: false) : null;
                var f = peer ?? host;
                Unit partner = null, familiar = null;
                foreach (var side in new[] { host, peer })
                {
                    if (side == null) continue;
                    partner = side.Spawn(0, UnitName.Kaeya, 450, 350);
                    partner.TierOverrideStars = 3;
                    familiar = side.Spawn(0, UnitName.KnightOfFavonius, 250, 450);
                    familiar.TierOverrideStars = 1;
                    side.Sim.ApplyEnergy(side.Caster, 20);
                }
                string partnerId = AmberTickFixture.Id(partner);
                string enemyId = AmberTickFixture.Id(f.Target);
                ActionData Switch(string id) => new ActionData { playerId = player, actionType = ActionType.SwitchCharacter,
                    targetUnitId = id, unitId = enemyId, skillIndex = -1 }; // Only the destination is meaningful.
                void Apply(ActionData action)
                {
                    Expect(f.Flow.OnSubmitAction(action), "Switch input not accepted");
                    if (peer == null) return;
                    Expect(host.Flow.ReceiveInputCommand(peer.Wire.LastInputCommand, player), "Host declined peer switch");
                    int applyTick = host.Flow.CurrentTick + BattleMetrics.InputDelayTicks;
                    while (host.Flow.CurrentTick < applyTick)
                    {
                        peer.Flow.ReceiveInputBatch(host.Wire.FindBatch(host.Flow.CurrentTick + 1));
                        Expect(Tick(host.Flow) && Tick(peer.Flow), "Switch batch did not advance both peers");
                    }
                    Expect(SameState(host.Sim, peer.Sim), "Switch/Outro diverged across peers");
                }

                int enso = f.Caster.Skills.FindIndex(s => s.RawData?.skillType == SkillType.Enso);
                Expect(enso >= 0 && !SkillType.Enso.IsActive(), "Outro must be a passive skill");
                Expect(!f.Flow.OnSubmitAction(new ActionData { playerId = player, unitId = f.CasterId,
                    actionType = ActionType.Skill, skillIndex = enso, targetUnitId = partnerId }), "Manual Outro was accepted");
                Expect(!f.Flow.OnSubmitAction(Switch(enemyId))
                    && !f.Flow.OnSubmitAction(Switch(AmberTickFixture.Id(familiar))), "Enemy or familiar admitted as destination");
                Apply(Switch(f.CasterId));
                Expect(f.Sim.CharacterSwitch.ActiveFor(player) == f.CasterId && f.CasterStats.Energy == 20,
                    "Initial selection must not fire an Outro");
                Apply(Switch(partnerId));
                Apply(Switch(partnerId));
                Expect(f.Sim.CharacterSwitch.ActiveFor(player) == partnerId && f.CasterStats.Energy == 0
                    && f.Commands(BattleCommandType.SkillCast).Count(x => x.Command.value == (int)SkillName.Amber_Sharpshooter) == 1
                    && partner.GetUnitComponent<UnitStats>().Energy > 0,
                    "Switch must charge and deliver the previous character's Outro once to the new character");
            }
        }

        private static void VerifyQuickSkillTarget()
        {
            var caster = new UnitState { unitId = "caster", posX = 100, posZ = 100 };
            var near = new UnitState { unitId = "B", hp = 80, maxHp = 100, posX = 220, posZ = 100 };
            var tied = new UnitState { unitId = "A", hp = 80, maxHp = 100, posX = 100, posZ = 220 };
            var far = new UnitState { unitId = "C", hp = 10, maxHp = 200, posX = 360, posZ = 100 };
            var candidates = new[] { near, far, tied };
            Expect(SkillQuickTarget.Choose(caster, candidates, false, 120) == tied,
                "Attack must choose the nearest candidate within range and use a stable tie-break");
            Expect(SkillQuickTarget.Choose(caster, candidates, true) == far
                && SkillQuickTarget.Choose(caster, candidates, false, 119) == null,
                "Ally priority or out-of-range behavior is incorrect");
        }

        private static void VerifyRepeatDeployConstellation()
        {
            const string player = AmberTickFixture.P1;
            foreach (var unitName in new[] { UnitName.Amber, UnitName.Kaeya, UnitName.Barbara })
            foreach (bool networked in new[] { false, true })
            {
                using var host = new AmberTickFixture(networked: networked);
                using var peer = networked ? new AmberTickFixture(networked: true, host: false) : null;
                var f = peer ?? host;
                var data = Wargame.Instance.Context.Get<UnitConfig>().GetUnitData(unitName);
                foreach (var side in new[] { host, peer })
                {
                    if (side == null) continue;
                    side.Sim.RemoveUnit(side.Caster);
                    if (unitName != UnitName.Kaeya) side.Spawn(1, unitName, 1050, 350);
                    side.Sim.GainCard(player, new CardId(unitName), 1);
                    side.Sim.GainCard(player, new CardId(ItemName.Mora), 1000);
                }
                var priorSnapshot = f.Sim.TakeSnapshot(f.Sim.CurrentSecond);
                Unit FindTarget() => DeployUnitExecutor.FindConstellationUpgradeTarget(f.Sim, player, data);
                void Submit(ActionData action)
                {
                    Expect(f.Flow.OnSubmitAction(action), "Input not accepted");
                    if (peer == null) return;
                    Expect(host.Flow.ReceiveInputCommand(peer.Wire.LastInputCommand, player), "Host declined peer input");
                    int applyTick = host.Flow.CurrentTick + BattleMetrics.InputDelayTicks;
                    while (host.Flow.CurrentTick < applyTick)
                    {
                        peer.Flow.ReceiveInputBatch(host.Wire.FindBatch(host.Flow.CurrentTick + 1));
                        Expect(Tick(host.Flow) && Tick(peer.Flow), "LAN input batch did not advance both peers");
                    }
                    Expect(SameState(host.Sim, peer.Sim), "Constellation deployment diverged across peers");
                }

                Expect(FindTarget() == null, "The opponent's character was mistaken for an upgrade target");
                Submit(new ActionData { playerId = player, actionType = ActionType.DeployUnit,
                    deployUnitName = (int)data.unitName, deployAtPoint = true, deployX = 195, deployZ = 50 });
                var target = FindTarget();
                Expect(target != null && target.ConstellationLevel == 0
                    && priorSnapshot.units.All(u => u.playerId != player || u.unitName != unitName.ToString()),
                    "The first deployment must register a C0 target before any snapshot includes it");

                var expected = new List<int> { unitName == UnitName.Barbara ? (int)SkillName.Barbara_C0_SongOfLife : 0 };
                Expect(target.ConstellationChoices.SequenceEqual(expected), "Deployment did not record the C0 selection");
                for (int i = 0; i < UnitConfig.MaxConstellation; i++)
                {
                    int level = i + 1;
                    int mora = f.Sim.GetMora(player);
                    var selection = ConstellationSelection.Create(data, FindTarget());
                    Expect(selection != null && selection.Level == level && selection.Options.Count == 2
                        && selection.Options.SequenceEqual(data.constellationTiers[level].options),
                        $"{unitName} C{level}: missing or incorrect A/B pair");
                    int a = (int)selection.Options[0].skill.data.skillID;
                    int b = (int)selection.Options[1].skill.data.skillID;
                    int wrong = (int)data.constellationTiers[level % UnitConfig.MaxConstellation + 1].options[0].skill.data.skillID;
                    Expect(!selection.CanConfirm && !selection.TryBuildAction(target, player, out _)
                        && !selection.TrySelect(wrong),
                        $"C{level}: blank or wrong-tier choice was accepted");

                    Expect(selection.TrySelect(a), "A must be selectable");
                    // Canceling discards the selection. A new play of the same card must start unselected.
                    selection = ConstellationSelection.Create(data, target);
                    Expect(!selection.CanConfirm && f.Sim.GetMora(player) == mora
                        && target.ConstellationLevel == i, "Selecting without confirming spent or retained a choice");
                    Expect(selection.TrySelect(b) && selection.CanConfirm
                        && !selection.TryBuildAction(f.Target, player, out _), "B must select only the original target");
                    Expect(selection.TryBuildAction(target, player, out var action), "The explicit branch could not be confirmed");
                    Submit(action);
                    expected.Add(b);
                    var command = f.Commands(BattleCommandType.UpgradeConstellation).Last().Command;
                    Expect(command.value == level && command.metadata == b
                        && target.ConstellationChoices.SequenceEqual(expected) && !selection.CanConfirm,
                        $"C{level}: upgrade did not preserve its exact choice or invalidate the stale selection");
                }
                Expect(f.Flow.CurrentTick < BattleMetrics.TicksPerSecond && f.Commands(BattleCommandType.Summon).Count() == 1
                    && ConstellationSelection.Create(data, target) == null,
                    "All three upgrades must finish before the next snapshot, without spawning extras or offering C4");
                if (unitName == UnitName.Amber)
                    Expect(f.Commands(BattleCommandType.EquipItem).Count(x => x.Command.value == (int)ItemName.BaronBunny) == 1,
                        "Baron Bunny must be granted only when C2B is chosen, not again at C3");
            }
        }

        private static void VerifyStartingConstellation()
        {
            const string player = AmberTickFixture.P1;
            using var f = new AmberTickFixture(replay: true);
            var data = Wargame.Instance.Context.Get<UnitConfig>().GetUnitData(UnitName.Barbara);
            var start = data.constellationTiers[0];
            var first = data.constellationTiers[1];
            var second = data.constellationTiers[2];
            var originalStart = start.options;
            var originalFirst = first.options;
            var originalSecond = second.options;
            var alternative = ScriptableObject.CreateInstance<SkillConfig>();
            try
            {
                int songId = (int)SkillName.Barbara_C0_SongOfLife;
                var solo = ConstellationSelection.Create(data, null);
                Expect(solo != null && solo.Level == 0 && !solo.RequiresChoice && solo.CanConfirm
                    && solo.TryBuildAction(null, player, out var auto) && auto.constellationChoice == songId,
                    "A lone C0 card must be selected without opening the picker");

                alternative.data.skillType = SkillType.Talent;
                alternative.data.skillID = SkillName.Kaeya_C1A_Frostdrinker;
                alternative.data.effects = new List<SkillEffectConfig> { new SkillEffectConfig
                {
                    trigger = SkillEffectTrigger.OnDeploy, kind = SkillEffectKind.StatBoost,
                    statType = StatType.MoveSpeed, value = 17,
                } };
                int other = (int)alternative.data.skillID;
                var option = new UnitConfig.ConstellationOption { skill = alternative, aiScore = 11 };
                start.options = new[] { originalStart[0], option };
                var picker = ConstellationSelection.Create(data, null);
                Expect(picker != null && picker.RequiresChoice && !picker.CanConfirm
                    && !picker.TryBuildAction(null, player, out _)
                    && ConstellationRules.PreferredOption(picker.Options) == option,
                    "A multi-card C0 must wait for a choice; AI should pick its best option");

                f.Sim.GainCard(player, new CardId(data.unitName), 1);
                f.Sim.GainCard(player, new CardId(ItemName.Mora), 1000);
                int mora = f.Sim.GetMora(player);
                var deployment = new ActionData { playerId = player, actionType = ActionType.DeployUnit,
                    deployUnitName = (int)data.unitName, deployAtPoint = true, deployX = 195, deployZ = 50 };
                Expect(!DeployUnitExecutor.TryResolve(f.Sim, deployment, out _, out _, out _), "Blank C0 was accepted");
                deployment.constellationChoice = (int)SkillName.Barbara_C1A_ClearHarmony;
                Expect(!DeployUnitExecutor.TryResolve(f.Sim, deployment, out _, out _, out _)
                    && f.Sim.GetMora(player) == mora, "Wrong-level C0 must not charge resources");

                Expect(picker.TrySelect(other) && picker.TryBuildAction(null, player, out var request)
                    && request.constellationChoice == other && request.targetUnitId == null,
                    "C0 selection must be carried to placement, not submitted as an upgrade");
                deployment.constellationChoice = other;
                Expect(DeployUnitExecutor.TryResolve(f.Sim, deployment, out var summon, out _, out _)
                    && summon.summonUnit.constellation == 0 && summon.summonUnit.constellationChoices.SequenceEqual(new[] { other }),
                    "First deployment must carry the selected C0 in the summon snapshot");
                var barbara = DeployUnitExecutor.FindConstellationUpgradeTarget(f.Sim, player, data);
                Expect(barbara != null && barbara.GetUnitComponent<UnitStats>().MoveSpeed == data.GetEffectiveMoveSpeed() + 17
                    && barbara.Buffs.All(b => b.Type != BuffType.SongOfLife), "Only the selected C0 should apply");

                first.options = new[] { originalFirst[0] };
                second.options = new[] { originalSecond[0] };
                var singleUpgrade = ConstellationSelection.Create(data, barbara);
                int firstId = (int)first.options[0].skill.data.skillID;
                Expect(singleUpgrade != null && !singleUpgrade.RequiresChoice && singleUpgrade.CanConfirm
                    && singleUpgrade.TryBuildAction(barbara, player, out var action)
                    && action.constellationChoice == firstId && action.constellationLevel == 1,
                    "A lone upgrade card must already be selected");
                mora = f.Sim.GetMora(player);
                deployment.targetUnitId = AmberTickFixture.Id(barbara);
                deployment.constellationChoice = 0;
                deployment.constellationLevel = 1;
                Expect(DeployUnitExecutor.TryResolve(f.Sim, deployment, out var upgrade, out _, out _)
                    && upgrade.metadata == firstId && barbara.ConstellationChoices.SequenceEqual(new[] { other, firstId })
                    && f.Sim.GetMora(player) == mora - data.GetEffectiveDeployCost(),
                    "The host must resolve a lone upgrade and retain the C0 choice");
                Expect(!DeployUnitExecutor.TryResolve(f.Sim, deployment, out _, out _, out _)
                    && barbara.ConstellationLevel == 1 && f.Sim.GetMora(player) == mora - data.GetEffectiveDeployCost(),
                    "A delayed C1 request must not auto-select the lone C2 card or spend again");
            }
            finally
            {
                start.options = originalStart;
                first.options = originalFirst;
                second.options = originalSecond;
                UnityEngine.Object.DestroyImmediate(alternative);
            }
        }

        private static void VerifyThreeBranchConstellation()
        {
            using var f = new AmberTickFixture(replay: true);
            const string player = AmberTickFixture.P1;
            var data = f.Caster.RawData;
            var tier = data.constellationTiers[1];
            var original = tier.options;
            var third = ScriptableObject.CreateInstance<SkillConfig>();
            try
            {
                third.data.skillID = SkillName.Kaeya_C1A_Frostdrinker; // Unique in this fixture's Amber tiers.
                third.data.skillType = SkillType.Talent;
                third.data.effects = new List<SkillEffectConfig> { new SkillEffectConfig
                {
                    trigger = SkillEffectTrigger.OnDeploy, kind = SkillEffectKind.StatBoost,
                    statType = StatType.MoveSpeed, value = 17,
                } };
                var optionC = new UnitConfig.ConstellationOption { skill = third };
                tier.options = new[] { original[0], original[1], optionC };
                int c = (int)third.data.skillID;
                f.Sim.GainCard(player, new CardId(data.unitName), 1);
                f.Sim.GainCard(player, new CardId(ItemName.Mora), 1000);
                int mora = f.Sim.GetMora(player), moveSpeed = f.CasterStats.MoveSpeed;

                var selection = ConstellationSelection.Create(data, f.Caster);
                Expect(selection != null && selection.Options.SequenceEqual(tier.options) && !selection.CanConfirm,
                    "The picker must expose A, B and C in config order and require an explicit choice");
                Expect(selection.TrySelect((int)original[0].skill.data.skillID) && selection.TrySelect(c),
                    "C must replace a previous unconfirmed choice");
                Expect(selection.TryBuildAction(f.Caster, player, out var action) && action.constellationChoice == c,
                    "The third choice must travel by SkillName, not its display index");

                var blank = new ActionData { playerId = player, actionType = ActionType.DeployUnit,
                    deployUnitName = (int)data.unitName, targetUnitId = f.CasterId, constellationLevel = 1 };
                Expect(!DeployUnitExecutor.TryResolve(f.Sim, blank, out _, out _, out _), "The host accepted a blank choice");
                tier.options = new[] { original[0], original[0], optionC };
                Expect(ConstellationSelection.Create(data, f.Caster) == null
                    && !DeployUnitExecutor.TryResolve(f.Sim, action, out _, out _, out _)
                    && f.Sim.GetMora(player) == mora && f.Caster.ConstellationLevel == 0,
                    "A duplicate ID must reject the entire tier without applying effects or charging");

                tier.options = new[] { original[0], original[1], optionC };
                Expect(DeployUnitExecutor.TryResolve(f.Sim, action, out var upgrade, out _, out _)
                    && upgrade.type == BattleCommandType.UpgradeConstellation && upgrade.metadata == c
                    && f.Caster.ConstellationLevel == 1 && f.Caster.ConstellationChoices.SequenceEqual(new[] { 0, c })
                    && f.CasterStats.MoveSpeed == moveSpeed + 17 && f.Sim.GetMora(player) == mora - data.GetEffectiveDeployCost(),
                    "Only C should be applied, and the host must charge for one upgrade");

                var next = ConstellationSelection.Create(data, f.Caster);
                Expect(next != null && next.Options.Count == 2 && !next.TrySelect(c)
                    && !DeployUnitExecutor.TryResolve(f.Sim, action, out _, out _, out _)
                    && f.Caster.ConstellationLevel == 1 && f.Sim.GetMora(player) == mora - data.GetEffectiveDeployCost(),
                    "A C1 choice must not carry over to C2's A/B list");
            }
            finally
            {
                tier.options = original;
                UnityEngine.Object.DestroyImmediate(third);
            }
        }

        private static void VerifyUpgradeRouting()
        {
            using var f = new AmberTickFixture(replay: true);
            const string player = AmberTickFixture.P1;
            var familiar = f.Spawn(0, UnitName.KnightOfFavonius, 250, 350);
            var core = f.Sim.GetLivingCore(player);
            Expect(DeployUnitExecutor.FindConstellationUpgradeTarget(f.Sim, player, familiar.RawData) == null
                && DeployUnitExecutor.FindConstellationUpgradeTarget(f.Sim, player, core.RawData) == null,
                "A familiar or building was routed to upgrade instead of deployment");

            var kaeya = f.Target;
            var data = kaeya.RawData;
            KillKitUnit(f, kaeya);
            f.Sim.GainCard(AmberTickFixture.P2, new CardId(UnitName.Kaeya), 1);
            f.Sim.GainCard(AmberTickFixture.P2, new CardId(ItemName.Mora), 1000);
            int mora = f.Sim.GetMora(AmberTickFixture.P2);
            var target = DeployUnitExecutor.FindConstellationUpgradeTarget(f.Sim, AmberTickFixture.P2, kaeya.RawData);
            var picker = ConstellationSelection.Create(kaeya.RawData, target);
            var blank = new ActionData { playerId = AmberTickFixture.P2, actionType = ActionType.DeployUnit,
                deployUnitName = (int)UnitName.Kaeya, targetUnitId = AmberTickFixture.Id(kaeya), constellationLevel = 1 };
            Expect(target == kaeya && picker != null && !picker.CanConfirm
                && !DeployUnitExecutor.TryResolve(f.Sim, blank, out _, out _, out _), "A corpse still needs a branch choice");
            Expect(picker.TrySelect((int)SkillName.Kaeya_C1A_Frostdrinker)
                && picker.TryBuildAction(kaeya, AmberTickFixture.P2, out blank), "Could not choose C1 for a corpse");

            var tiers = kaeya.RawData.constellationTiers;
            try
            {
                kaeya.RawData.constellationTiers = null;
                Expect(ConstellationSelection.Create(kaeya.RawData, kaeya) == null
                    && !DeployUnitExecutor.TryResolve(f.Sim, blank, out _, out _, out _)
                    && f.Sim.GetMora(AmberTickFixture.P2) == mora && kaeya.ConstellationLevel == 0,
                    "Missing branch data must not allow an upgrade or another deployment");
            }
            finally { kaeya.RawData.constellationTiers = tiers; }

            Expect(DeployUnitExecutor.TryResolve(f.Sim, blank, out var upgrade, out _, out _)
                && upgrade.type == BattleCommandType.UpgradeConstellation && BattleSimState.IsDead(kaeya)
                && kaeya.GetUnitComponent<UnitStats>().HP == 0, "Upgrading a corpse must not revive it");
            f.Sim.RemoveUnit(kaeya);
            mora = f.Sim.GetMora(AmberTickFixture.P2);
            blank.deployAtPoint = true;
            blank.deployX = 1405;
            blank.deployZ = 650;
            Expect(DeployUnitExecutor.IsDeployPointValid(f.Sim, AmberTickFixture.P2, blank.deployX, blank.deployZ, data),
                "The stale-upgrade test requires a valid deployment point");
            Expect(!DeployUnitExecutor.TryResolve(f.Sim, blank, out _, out _, out _)
                && f.Sim.GetMora(AmberTickFixture.P2) == mora, "A stale branch must not deploy a new character");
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
