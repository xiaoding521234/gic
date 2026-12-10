using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GIC.Battle;
using GIC.Data;
using UnityEditor;
using UnityEngine;

namespace GIC.Editor
{
    public static partial class ReplayRunner
    {
        [MenuItem("Tools/TG/Combat Rules Regression")]
        public static void CombatRulesSelfTestMenu() => ReportResult(CombatRulesSelfTest(), "Combat Rules Regression");

        public static string CombatRulesSelfTest()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || BattleRecorder.IsRecording)
                return "FAIL: Exit Play Mode and finish recording before running the combat regressions";
            EnsureEditorConfigs();
            var report = new StringBuilder("Combat rules regression");
            int failures = 0, count = 0;
            void RunCase(string name, Action test)
            {
                count++;
                try { test(); failures += Check(report, name, true, ""); }
                catch (Exception e) { failures += Check(report, name, false, e.Message); }
            }

            RunCase("Projectile catches a corner crossing and does not hit a corner dodge", VerifyCornerContacts);
            RunCase("Projectile expires before a late corner crossing", VerifyPartialFlightTick);
            RunCase("Moving splash targets are sampled at contact, not at the end of the tick", VerifyMovingSplash);
            RunCase("Repeated move orders keep fractional progress", VerifyIdempotentMove);
            RunCase("A unit without a move skill can reposition at zero stamina", VerifyFreeReposition);
            RunCase("AI batch spends shared stamina once and ignores duplicate actors", VerifySharedSkillCosts);
            RunCase("Passive and movement slots cannot be cast as active skills", VerifyCastableSlots);
            RunCase("Compound energy and overlapping item costs are atomic", VerifyCompoundSkillCosts);
            RunCase("Skill readiness and fill agree without treating stamina as a fill source", VerifyPaymentPreview);
            RunCase("Two Variations cannot both drink the last bottle", VerifySharedDrink);
            RunCase("Lifesteal uses actual HP removed, not overkill or corpse hits", VerifyActualLifesteal);
            RunCase("An overkill hit cannot trigger a shield or steal the killing blow's loot", VerifyKillCredit);
            RunCase("A shield block does not hide a second damage command at the same time", VerifyMixedBlock);
            RunCase("Pending and sealed input do not change after submission or playback", VerifyFrozenInputs);
            RunCase("Terrain desync is visible to the state hash", VerifyTerrainHash);
            RunCase("Same-impact core trades end in a synchronized draw", VerifyCoreDraw);
            RunCase("2v2 eliminates only the seat that loses its last core", VerifySeatDefeat);
            RunCase("Headquarters shows settled energy when the knight is summoned", VerifyHeadquartersVitals);
            RunCase("Late damage and healing playback cannot rewrite confirmed HP", VerifyLateVitalFeedback);
            RunCase("Old commands cannot reapply statuses, gear or construction", VerifyConfirmedUnitPresentation);
            RunCase("HUD reads confirmed balances, hand and cooldowns", VerifyConfirmedEconomyAndCooldown);
            RunCase("Old harvest and terrain playback cannot touch newer world state", VerifyConfirmedTerrainAndResourceViews);
            RunCombatSystemsCases(RunCase);
            report.Append(failures == 0 ? $"\nPASS: {count}/{count}" : $"\nFAIL: {failures}/{count}");
            return report.ToString();
        }

        private static void VerifyCornerContacts()
        {
            foreach (int version in new[] { ReplayHeaderLine.SweptMovementFormat, ReplayHeaderLine.CombatRevisionFormat })
            foreach (bool cross in new[] { true, false })
            {
                int startZ = cross ? 376 : 374;
                using var f = new AmberTickFixture(targetX: 447, targetZ: startZ, format: version, replay: true);
                f.Cast(SkillName.Amber_DoubleShot);
                f.StepTo(13);
                f.TargetStats.SetBaseValue(StatType.MoveSpeed, 200);
                SetTestRoute(f, f.Target, new Vector2IntCm(450, cross ? 374 : 377), new Vector2IntCm(453, startZ));
                f.StepTo(14); // Arrow moves from x=430 to x=470.
                bool expected = version >= ReplayHeaderLine.CombatRevisionFormat ? cross : !cross;
                Expect(f.Sim.GetPosCm(f.Target) == new Vector2Int(453, startZ), "Fixture did not traverse both legs");
                Expect(f.DamageTicks().SequenceEqual(expected ? new[] { 14 } : Array.Empty<int>()),
                    $"v{version}, cross={cross}: expected hit={expected}");
            }
        }

        private static void SetTestRoute(AmberTickFixture f, Unit unit, params Vector2IntCm[] points)
            => f.Sim.ActiveMoversInternal.Add(new RTSMoveState
            {
                Unit = unit, UnitId = AmberTickFixture.Id(unit), WaypointsCm = points.ToList(),
            });

        private static void VerifyPartialFlightTick()
        {
            foreach (int version in new[] { ReplayHeaderLine.SweptMovementFormat, ReplayHeaderLine.CombatRevisionFormat })
            {
                using var f = new AmberTickFixture(targetX: 951, targetZ: 368, format: version, replay: true);
                var timeline = f.Caster.Skills[DoubleShotFor(f.Caster).skillIndex].RawData.timeline;
                var clip = SkillTimelineQuery.JudgmentClips(timeline, SkillJudgmentKind.LineProjectile).Single();
                int previousRange = clip.maxRange;
                try
                {
                    clip.maxRange = 780; // x=910 to 930 in the first half of tick 26.
                    f.Cast(SkillName.Amber_DoubleShot);
                }
                finally { clip.maxRange = previousRange; }
                f.StepTo(25);
                f.TargetStats.SetBaseValue(StatType.MoveSpeed, 600);
                SetTestRoute(f, f.Target, new Vector2IntCm(951, 374), new Vector2IntCm(951, 350));
                f.StepTo(26);
                var end = f.Commands(BattleCommandType.Effect)
                    .Single(c => c.Command.metadata == BattleCommand.EffectKindTickProjectileEnd);
                bool revised = version >= ReplayHeaderLine.CombatRevisionFormat;
                Expect(f.Sim.GetPosCm(f.Target).y == 350 && end.Tick == 26, "Fixture did not traverse the final leg");
                Expect(revised ? f.DamageTicks().Length == 0 && end.Command.hitX == 9300
                    : f.DamageTicks().SequenceEqual(new[] { 26 }), $"v{version}: wrong range cutoff");
            }
        }

        private static void VerifyMovingSplash()
        {
            foreach (bool enters in new[] { true, false })
            {
                using var f = new AmberTickFixture(targetX: 470, replay: true);
                int startZ = enters ? 402 : 399;
                var splash = f.Spawn(1, UnitName.Kaeya, 445, startZ);
                splash.GetUnitComponent<UnitStats>().SetBaseValue(StatType.MoveSpeed, 240);
                f.Cast(SkillName.Amber_DoubleShot);
                f.StepTo(13);
                // The primary contact is at x=445, 3/8 into tick 14. The other target turns at that time.
                SetTestRoute(f, splash, new Vector2IntCm(445, enters ? 398 : 403), new Vector2IntCm(445, startZ));
                f.StepTo(14);
                Expect(f.Sim.GetPosCm(splash).y == startZ && f.DamageTicks().SequenceEqual(new[] { 14 }),
                    "Primary contact or splash path was not staged correctly");
                Expect(f.DamageTicks(splash).SequenceEqual(enters ? new[] { 14 } : Array.Empty<int>()),
                    "Splash used the wrong in-tick position");
            }
        }

        private static void VerifyIdempotentMove()
        {
            using var f = new AmberTickFixture(replay: true);
            f.CasterStats.SetBaseValue(StatType.MoveSpeed, 1);
            for (int tick = 1; tick <= BattleMetrics.TicksPerSecond; tick++)
            {
                f.MoveTo(f.Caster, AmberTickFixture.P1, 250, 350);
                f.StepTo(tick);
            }
            Expect(f.Sim.GetPosCm(f.Caster).x == 151 && f.Commands(BattleCommandType.Move).Count() == 1,
                "The same order reset accumulated movement or emitted redundant commands");
        }

        private static ActionData DoubleShotFor(Unit unit, string owner = AmberTickFixture.P1, int aim = 1000)
        {
            int slot = unit.Skills.FindIndex(s => s.RawData?.skillID == SkillName.Amber_DoubleShot);
            Expect(slot >= 0, "Double Shot missing");
            return new ActionData { actionType = ActionType.Skill, playerId = owner,
                unitId = AmberTickFixture.Id(unit), skillIndex = slot, aimX = aim };
        }

        private static void VerifyFreeReposition()
        {
            using var f = new AmberTickFixture(replay: true);
            var ally = f.Spawn(0, UnitName.Kaeya, 150, 550);
            ally.TierOverrideStars = 3;
            ally.Skills.RemoveAll(s => s.RawData?.skillType == SkillType.Move);
            f.Sim.ApplyStaminaDelta(AmberTickFixture.P1, -f.Sim.GetStamina(AmberTickFixture.P1));
            var tracker = new CompanionBrain.CandidateTracker();
            CompanionBrain.ScoreUnitCandidates(f.Sim, f.Sim.TakeSnapshot(0), ally, AmberTickFixture.P1, TeamType.A,
                0, tracker, staminaPoolOverride: 0, profile: null);
            Expect(tracker.Best?.actionType == ActionType.Move, "AI refused to reposition with an empty stamina pool");
            f.ReplayAiActions[1] = new List<ActionData> { tracker.Best };
            f.StepTo(2);
            Expect(f.Sim.GetPosCm(ally) != new Vector2Int(150, 550) && f.Sim.GetStamina(AmberTickFixture.P1) == 0,
                "The free move did not advance or changed stamina");
        }

        private static void VerifySharedSkillCosts()
        {
            foreach (int version in new[] { ReplayHeaderLine.SweptMovementFormat, ReplayHeaderLine.CombatRevisionFormat })
            {
                using var f = new AmberTickFixture(format: version, replay: true);
                var second = f.Spawn(0, UnitName.Amber, 150, 550);
                second.TierOverrideStars = f.Caster.TierOverrideStars = 3;
                int price = UnitTierHelper.StaminaCostOf(UnitTier.Companion);
                f.Sim.ApplyStaminaDelta(AmberTickFixture.P1, price - f.Sim.GetStamina(AmberTickFixture.P1));
                // Reversed source order: the stable unit ID order arbitrates the shared pool.
                f.ReplayAiActions.Add(1, new List<ActionData> { DoubleShotFor(second), DoubleShotFor(f.Caster) });
                f.StepTo(1);
                var casts = f.Commands(BattleCommandType.SkillCast).Select(c => c.Command.actorUnitId);
                var expected = version >= ReplayHeaderLine.CombatRevisionFormat
                    ? new[] { f.CasterId } : new[] { f.CasterId, AmberTickFixture.Id(second) };
                Expect(casts.SequenceEqual(expected) && f.Sim.GetStamina(AmberTickFixture.P1) == 0,
                    $"v{version}: shared stamina was misallocated");
                if (version >= ReplayHeaderLine.CombatRevisionFormat)
                    Expect(f.Sim.SkillCdRemainTicks(AmberTickFixture.Id(second), SkillType.Normal) == 0,
                        "An unpaid cast still started a cooldown");
            }

            foreach (bool direct in new[] { false, true })
            {
                using var f = new AmberTickFixture(replay: true);
                f.Caster.TierOverrideStars = 3;
                f.Sim.ApplyStaminaDelta(AmberTickFixture.P1, 10 - f.Sim.GetStamina(AmberTickFixture.P1));
                var action = DoubleShotFor(f.Caster);
                action.isPlayerDirectControl = direct;
                f.ReplayAiActions.Add(1, new List<ActionData> { action });
                f.StepTo(1);
                Expect(f.Sim.GetStamina(AmberTickFixture.P1) == 0
                    && f.Commands(BattleCommandType.SkillCast).Count() == 1,
                    $"AI and direct control must pay the same 10 stamina (direct={direct})");
            }

            using var duplicate = new AmberTickFixture(replay: true);
            var move = new ActionData { actionType = ActionType.Move, playerId = AmberTickFixture.P1,
                unitId = duplicate.CasterId, targetX = 250, targetZ = 350 };
            duplicate.ReplayAiActions.Add(1, new List<ActionData> { move, DoubleShotFor(duplicate.Caster) });
            duplicate.StepTo(1);
            Expect(duplicate.Sim.ActiveMovers.Count == 1 && !duplicate.Commands(BattleCommandType.SkillCast)
                .Any(c => c.Command.value == (int)SkillName.Amber_DoubleShot), "One AI actor executed twice");
        }

        private static void VerifyCompoundSkillCosts()
        {
            using var f = new AmberTickFixture(replay: true);
            var data = f.Caster.Skills.First(s => s.RawData?.skillID == SkillName.Amber_DoubleShot).RawData;
            var original = data.costs;
            try
            {
                data.costs = new List<SkillCostEntry>
                {
                    new SkillCostEntry { kind = CostKind.AnyItem, subType = ItemSubType.Drink, amount = 1 },
                    new SkillCostEntry { kind = CostKind.Item, item = ItemName.DandelionWine, amount = 1 },
                    new SkillCostEntry { kind = CostKind.Energy, amount = 12 },
                    new SkillCostEntry { kind = CostKind.Energy, amount = 12 },
                };
                var wine = new CardId(ItemName.DandelionWine);
                f.Sim.GainCard(AmberTickFixture.P1, wine, 2);
                f.Sim.ApplyEnergy(f.Caster, 18);
                Expect(Preview(f, data.costs) == (false, 0.75f), "Fill double-counted the same 18 energy");
                f.Cast(SkillName.Amber_DoubleShot);
                Expect(f.CasterStats.Energy == 18 && !f.Wire.Segments.Any(), "Repeated energy entries were not summed");
                Expect(f.Sim.LoseCard(AmberTickFixture.P1, wine, 1), "The failed skill changed the hand");
                f.Sim.ApplyEnergy(f.Caster, 6);
                Expect(Preview(f, data.costs) == (false, 0.5f), "Fill counted the last wine twice");
                f.Cast(SkillName.Amber_DoubleShot);
                Expect(f.CasterStats.Energy == 24 && !f.Wire.Segments.Any(), "A single wine covered two costs");
                f.Sim.GainCard(AmberTickFixture.P1, wine, 1);
                Expect(Preview(f, data.costs) == (true, 1f), "A complete payment was not shown as ready");
                f.Cast(SkillName.Amber_DoubleShot);
                Expect(f.CasterStats.Energy == 0 && f.Commands(BattleCommandType.SkillCast).Count() == 1
                    && f.Commands(BattleCommandType.ItemConsume).Sum(c => c.Command.value) == 2
                    && f.Sim.GetHand(AmberTickFixture.P1).All(h => !h.AsCardId().Equals(wine)),
                    "Successful cast did not spend the complete payment");
                Expect(Preview(f, data.costs) == (false, 0f), "Preview did not observe the spend immediately");
            }
            finally { data.costs = original; }
        }

        private static (bool, float) Preview(AmberTickFixture f, List<SkillCostEntry> costs)
            => ResourceGate.PreviewSkillPayment(f.Sim, f.Caster, AmberTickFixture.P1, costs);

        private static void VerifyPaymentPreview()
        {
            using var f = new AmberTickFixture(replay: true);
            const string owner = AmberTickFixture.P1;
            var stamina = new SkillCostEntry { kind = CostKind.Stamina, amount = 10 };
            var costs = new List<SkillCostEntry> { stamina };
            f.Sim.ApplyStaminaDelta(owner, -f.Sim.GetStamina(owner));
            Expect(Preview(f, costs) == (false, 1f), "Insufficient stamina should dim but not drain the fill");
            f.Caster.TierOverrideStars = 3;
            f.Sim.ApplyStaminaDelta(owner, 9);
            Expect(Preview(f, costs) == (false, 1f), "A companion cast should cost 10 stamina");
            f.Sim.ApplyStaminaDelta(owner, 1);
            Expect(Preview(f, costs) == (true, 1f), "Ten stamina should pay for AI and direct control alike");

            costs.Add(new SkillCostEntry { kind = CostKind.Mora, amount = 10 });
            costs.Add(new SkillCostEntry { kind = CostKind.Item, item = ItemName.Mora, amount = 10 });
            f.Sim.ApplyMoraDelta(owner, 10 - f.Sim.GetMora(owner));
            Expect(Preview(f, costs) == (false, 0.5f) && f.Sim.GetMora(owner) == 10,
                "The preview did not group both currency costs, or mutated the balance");
            f.Caster.TierOverrideStars = 1;
            Expect(Preview(f, costs) == (true, 1f), "The familiar's exemption was not reflected in the preview");
        }

        private static void VerifyCastableSlots()
        {
            using var live = new AmberTickFixture();
            using var replay = new AmberTickFixture(replay: true);
            foreach (var f in new[] { live, replay })
            {
                var caster = f.Spawn(0, UnitName.Kaeya, 250, 350);
                var stats = caster.GetUnitComponent<UnitStats>();
                f.Sim.ApplyDamage(caster, 100);
                int hp = stats.HP;
                foreach (var type in new[] { SkillType.Henka, SkillType.Move })
                {
                    int slot = caster.Skills.FindIndex(s => s.RawData?.skillType == type);
                    Expect(slot >= 0, $"Fixture is missing a {type} slot");
                    var action = new ActionData { playerId = AmberTickFixture.P1, unitId = AmberTickFixture.Id(caster),
                        actionType = ActionType.Skill, skillIndex = slot };
                    if (f == live) Expect(!f.Flow.OnSubmitAction(action), $"Accepted a direct {type} cast");
                    else Expect(f.Flow.ApplyReplaySubmit(action), "Did not process the recorded input");
                }
                Expect(stats.HP == hp && !f.Commands(BattleCommandType.SkillCast).Any(),
                    "An invalid active slot produced a cast or gameplay effects");
            }
        }

        private static void VerifySharedDrink()
        {
            const string player = AmberTickFixture.P1;
            int[] Run(int version, bool hasWine)
            {
                using var f = new AmberTickFixture(format: version, replay: true);
                var other = f.Spawn(0, UnitName.Amber, 150, 450);
                var a = f.Spawn(0, UnitName.Kaeya, 250, 350);
                var b = f.Spawn(0, UnitName.Kaeya, 250, 450);
                foreach (var unit in new[] { a, b })
                {
                    unit.GetUnitComponent<UnitStats>().SetBaseValue(StatType.HealEfficiency, 100);
                    f.Sim.ApplyDamage(unit, 1000);
                }
                var wine = new CardId(ItemName.DandelionWine);
                if (hasWine) f.Sim.GainCard(player, wine, 1);

                ActionData Enso(Unit caster, Unit target)
                {
                    var skill = caster.Skills.FindIndex(s => s.RawData?.skillID == SkillName.Amber_Sharpshooter);
                    Expect(skill >= 0, "Sharpshooter missing");
                    f.Sim.ApplyEnergy(caster, 20);
                    return new ActionData { playerId = player, unitId = AmberTickFixture.Id(caster),
                        actionType = ActionType.Skill, skillIndex = skill, targetUnitId = AmberTickFixture.Id(target) };
                }

                f.ReplayAiActions[1] = new List<ActionData> { Enso(other, b), Enso(f.Caster, a) };
                f.StepTo(1);
                Expect(f.Commands(BattleCommandType.SkillCast).Count() == 2 && f.Sim.GetHand(player).All(h => h.AsCardId() != wine)
                    && f.Commands(BattleCommandType.ItemConsume).Sum(c => c.Command.value) == (hasWine ? 1 : 0),
                    "The two Enso casts did not resolve or used the wrong number of bottles");
                return new[] { a.GetUnitComponent<UnitStats>().HP, b.GetUnitComponent<UnitStats>().HP };
            }

            foreach (int version in new[] { ReplayHeaderLine.SweptMovementFormat, ReplayHeaderLine.CombatRevisionFormat })
            {
                var noWine = Run(version, false);
                var oneBottle = Run(version, true);
                bool revised = version >= ReplayHeaderLine.CombatRevisionFormat;
                Expect(oneBottle[0] > noWine[0] && (revised ? oneBottle[1] == noWine[1] : oneBottle[1] > noWine[1]),
                    $"v{version}: the wine effect did not match the reserved bottle");
            }
        }

        private static void VerifyActualLifesteal()
        {
            using var f = new AmberTickFixture(targetX: 450, replay: true);
            f.CasterStats.SetBaseValue(StatType.LifeSteal, 100);
            f.CasterStats.SetBaseValue(StatType.HealEfficiency, 100);
            f.Sim.ApplyDamage(f.Caster, 100);
            f.Sim.ApplyDamage(f.Target, f.TargetStats.HP - 1);
            int before = f.CasterStats.HP;
            f.Cast(SkillName.Amber_DoubleShot);
            f.StepTo(40);
            Expect(f.DamageTicks().Length == 2 && BattleSimState.IsDead(f.Target)
                && f.CasterStats.HP == before + 1 && f.Commands(BattleCommandType.Heal).Sum(c => c.Command.value) == 1,
                "Overkill or the subsequent corpse hit granted extra healing");
        }

        private static void VerifyKillCredit()
        {
            const string secondOwner = "P3";
            using var f = new AmberTickFixture(targetX: 450, replay: true);
            f.Sim.RegisterPlayer(secondOwner, TeamType.A, AIDifficulty.Grandmaster, 100);
            f.Sim.RegisterHand(secondOwner, new List<HandCard>());
            f.Sim.GainCard(secondOwner, new CardId(ItemName.Stamina), 60);
            var ally = SpawnFixture(f.Sim, new ReplayPlayerLine { playerId = secondOwner, team = (int)TeamType.A },
                UnitName.Amber, new BattleCell(1, 4));
            f.Sim.SetPosCm(ally, 153, 406);
            ally.TierOverrideStars = 5;
            ally.GetUnitComponent<UnitStats>().SetBaseValue(StatType.AttackSpeed, 0);
            ally.GetUnitComponent<UnitStats>().SetBaseValue(StatType.Attack, 200);
            f.CasterStats.SetBaseValue(StatType.Attack, 30);
            f.CasterStats.SetBaseValue(StatType.Luck, 0);
            f.Sim.ApplyDamage(f.Target, f.TargetStats.HP - 1);
            Expect(f.Target.GetUnitComponent<UnitEquipment>().EquipAccessory(ItemName.BaronBunny, out _, 2),
                "Could not equip the shield fixture");
            var late = DoubleShotFor(ally, secondOwner);
            late.aimZ = -189;
            f.ReplayAiActions[1] = new List<ActionData> { late, DoubleShotFor(f.Caster) };
            f.StepTo(14);
            var damage = f.Commands(BattleCommandType.Damage).Where(c => c.Command.targetUnitId == AmberTickFixture.Id(f.Target)).ToArray();
            Expect(damage.Length == 2 && damage.All(c => c.Tick == 14) && damage[0].Command.actorUnitId == f.CasterId
                && damage[0].Command.value > 0 && damage[0].Command.value < 50 && damage[1].Command.value >= 50,
                "Expected a lethal small hit followed by a shield-sized hit on the same tick");
            Expect(damage.All(c => c.Command.blocked == 0) && BattleSimState.IsDead(f.Target),
                "A target already at zero HP still spent its shield");
            var loot = f.Commands(BattleCommandType.ItemGain).Single(c => c.Command.metadata == (int)ItemName.BaronBunny).Command;
            Expect(loot.targetUnitId == AmberTickFixture.P1
                && f.Sim.GetHand(AmberTickFixture.P1).Any(c => c.value == (int)ItemName.BaronBunny && c.durability == 2)
                && f.Sim.GetHand(secondOwner).All(c => c.value != (int)ItemName.BaronBunny),
                "Loot went to a later hit or arrived with spent durability");
        }

        private static void VerifyMixedBlock()
        {
            using var f = new AmberTickFixture(targetX: 245, replay: true);
            var kaeya = f.Spawn(0, UnitName.Kaeya, 150, 350);
            var stats = kaeya.GetUnitComponent<UnitStats>();
            stats.SetBaseValue(StatType.Attack, 200);
            stats.SetBaseValue(StatType.Luck, 0);
            int hp = f.TargetStats.HP;
            Expect(f.Target.GetUnitComponent<UnitEquipment>().EquipAccessory(ItemName.BaronBunny, out _, 1),
                "Could not equip a one-charge shield");
            var data = kaeya.Skills.First(s => s.RawData?.skillID == SkillName.Kaeya_Frostgnaw).RawData;
            var previous = data.effects;
            try
            {
                var strike = previous.First(e => e.kind == SkillEffectKind.Damage);
                data.effects = new List<SkillEffectConfig> { strike, strike };
                f.Cast(SkillName.Kaeya_Frostgnaw, caster: kaeya);
            }
            finally { data.effects = previous; }
            var damage = f.Commands(BattleCommandType.Damage)
                .Where(c => c.Command.targetUnitId == AmberTickFixture.Id(f.Target)).Select(c => c.Command).ToArray();
            Expect(f.TargetStats.HP < hp, "Fixture dealt no damage after the first charge was spent");
            Expect(damage.Length == 2 && damage[0].blocked == 1 && damage[1].blocked == 0
                && damage[1].value == hp - f.TargetStats.HP, "Block and HP loss were collapsed into one block command");
        }

        private static void VerifyTerrainHash()
        {
            using var clean = new AmberTickFixture(replay: true);
            using var peer = new AmberTickFixture(replay: true);
            Expect(SameState(clean.Sim, peer.Sim), "Initial maps disagreed");
            peer.Sim.Map.SetTile(6, 3, TileType.ThinIce);
            Expect(!SameState(clean.Sim, peer.Sim), "Changing a valid tile did not change the hash");
            clean.Sim.Map.SetTile(6, 3, TileType.Water);
            clean.Sim.Map.SetTile(6, 3, TileType.ThinIce);
            Expect(SameState(clean.Sim, peer.Sim), "Equal terrain hashed differently because of edit history");
        }

        private static void VerifyFrozenInputs()
        {
            using var host = new AmberTickFixture(networked: true);
            using var client = new AmberTickFixture(networked: true, host: false);
            using var replay = new AmberTickFixture(networked: true, replay: true);
            var order = new ActionData { actionType = ActionType.Move, playerId = AmberTickFixture.P1,
                unitId = host.CasterId, direction = Direction2D.Right, moveMagnitude = 2, submitTick = -1, turnNumber = -1 };
            Expect(host.Flow.OnSubmitAction(order), "Move was not admitted");
            Expect(order.turnNumber == -1 && order.submitTick == -1 && !order.isPlayerDirectControl,
                "Admission stamped the caller's object");
            order.moveMagnitude = 7;
            for (int tick = 1; tick <= BattleMetrics.InputDelayTicks + 2; tick++)
            {
                var batch = host.Wire.FindBatch(tick);
                string before = JsonUtility.ToJson(batch);
                var received = JsonUtility.FromJson<InputBatchMessage>(before);
                client.Flow.ReceiveInputBatch(received);
                received.tick = -1;
                if (received.inputs.Count > 0) received.inputs[0].action.moveMagnitude = 9;
                received.inputs.Clear();
                Expect(Tick(host.Flow) && Tick(client.Flow) && host.Flow.CurrentTick == tick && client.Flow.CurrentTick == tick,
                    "Changing the caller's message changed the accepted batch");
                Expect(replay.Flow.StepReplay(batch) && JsonUtility.ToJson(batch) == before, "Resolution rewrote a sealed batch");
                Expect(SameState(host.Sim, client.Sim) && SameState(host.Sim, replay.Sim), "Peer state diverged");
            }
            var submitted = host.Wire.FindBatch(BattleMetrics.InputDelayTicks).inputs.Single().action;
            Expect(submitted.moveMagnitude == 2 && submitted.targetX == 0
                && host.Sim.ActiveMovers.Single().WaypointsCm.Last().x == 350,
                "Caller mutation changed the accepted destination");
            foreach (var f in new[] { client, replay })
                Expect(DiffSegments(host.Wire.Segments, f.Wire.Segments).StartsWith("PASS", StringComparison.Ordinal),
                    "Input replay generated different commands");
        }

        private static void VerifyCoreDraw()
        {
            using var host = new AmberTickFixture(targetZ: 150, networked: true);
            using var client = new AmberTickFixture(targetZ: 150, networked: true, host: false);
            using var replay = new AmberTickFixture(targetZ: 150, networked: true, replay: true);
            Unit enemy = null;
            var coreIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var f in new[] { host, client, replay })
            {
                var coreA = f.Sim.GetLivingCore(AmberTickFixture.P1);
                var coreB = f.Sim.GetLivingCore(AmberTickFixture.P2);
                coreIds.Add(AmberTickFixture.Id(coreA));
                coreIds.Add(AmberTickFixture.Id(coreB));
                f.Sim.SetPosCm(coreA, 150, 550);
                f.Sim.SetPosCm(coreB, 750, 350);
                foreach (var core in new[] { coreA, coreB }) f.Sim.ApplyDamage(core, core.GetUnitComponent<UnitStats>().HP - 1);
                var b = f.Spawn(1, UnitName.Amber, 750, 550);
                b.GetUnitComponent<UnitStats>().SetBaseValue(StatType.AttackSpeed, 0);
                if (f == host) enemy = b;
            }
            Expect(host.Flow.OnSubmitAction(DoubleShotFor(host.Caster))
                && host.Flow.OnSubmitAction(DoubleShotFor(enemy, AmberTickFixture.P2, -1000)), "Both shots must be admitted");
            for (int tick = 1; tick <= 40 && host.Flow.Phase == BattlePhase.Selecting; tick++)
            {
                var batch = host.Wire.FindBatch(tick);
                Expect(Tick(host.Flow), $"Host stopped before tick {tick}");
                var over = host.Wire.LastBattleOver;
                if (over != null)
                {
                    client.Flow.ReceiveHostBattleOver(BattleJsonSerializer.Instance.Deserialize<BattleOverMessage>(
                        BattleJsonSerializer.Instance.Serialize(over)));
                    Expect(client.Flow.Phase == BattlePhase.Selecting, "Client stopped before the terminal tick");
                }
                client.Flow.ReceiveInputBatch(batch);
                Expect(Tick(client.Flow) && replay.Flow.StepReplay(batch)
                    && SameState(host.Sim, client.Sim) && SameState(host.Sim, replay.Sim), $"Terminal state diverged at {tick}");
            }
            int finalTick = host.Flow.CurrentTick;
            foreach (var f in new[] { host, client, replay })
            {
                Expect(f.Wire.LastBattleOver?.IsDraw == true && f.Wire.LastBattleOver.finalTick == finalTick
                    && f.Flow.Phase == BattlePhase.Finished, "Core trade did not publish a draw");
                Expect(f.Commands(BattleCommandType.Death).Count(c => c.Tick == finalTick && coreIds.Contains(c.Command.actorUnitId)) == 2,
                    "Both cores must fall on the terminal tick");
                Expect(DiffSegments(host.Wire.Segments, f.Wire.Segments).StartsWith("PASS", StringComparison.Ordinal),
                    "Terminal commands diverged");
                Expect(f.Sim.OpponentProfiles.HasDestroyedCoreOf(AmberTickFixture.P1, TeamType.B)
                    && f.Sim.OpponentProfiles.HasDestroyedCoreOf(AmberTickFixture.P2, TeamType.A),
                    "Core removal erased the destruction's owner and team");
            }
            Expect(host.Wire.FindBatch(finalTick + 1) == null && !Tick(host.Flow), "Host advanced after the draw");
        }

        private static void VerifySeatDefeat()
        {
            const string defeated = AmberTickFixture.P2, ally = "B2", rivalAlly = "A2";
            using var host = new AmberTickFixture(targetZ: 650, networked: true);
            using var client = new AmberTickFixture(targetZ: 650, networked: true, host: false);
            using var replay = new AmberTickFixture(targetZ: 650, networked: true, replay: true);
            string allyId = null, firstCore = null, lastCore = null, archerId = null;
            var othersToRemove = new List<string>();
            Unit archer = null;
            foreach (var f in new[] { host, client, replay })
            {
                f.Sim.RegisterPlayer(ally, TeamType.B, AIDifficulty.Grandmaster, 100);
                f.Sim.RegisterPlayer(rivalAlly, TeamType.A, AIDifficulty.Grandmaster, 100);
                var allySetup = new ReplayPlayerLine { playerId = ally, team = (int)TeamType.B };
                SpawnFixture(f.Sim, allySetup, UnitName.ProtocolCore, new BattleCell(13, 6));
                var allyUnit = SpawnFixture(f.Sim, allySetup, UnitName.Kaeya, new BattleCell(10, 6));
                allyUnit.TierOverrideStars = 5;
                f.Sim.ApplyDamage(allyUnit, 100);
                SpawnFixture(f.Sim, new ReplayPlayerLine { playerId = rivalAlly, team = (int)TeamType.A },
                    UnitName.ProtocolCore, new BattleCell(4, 0));
                var near = f.Sim.GetLivingCore(defeated);
                f.Sim.SetPosCm(near, 350, 350);
                var far = f.Spawn(1, UnitName.ProtocolCore, 750, 350);
                foreach (var core in new[] { near, far }) f.Sim.ApplyDamage(core, core.GetUnitComponent<UnitStats>().HP - 1);

                var fallenArcher = f.Spawn(1, UnitName.Amber, 650, 550);
                fallenArcher.GetUnitComponent<UnitStats>().SetBaseValue(StatType.AttackSpeed, 0);
                f.Sim.ApplyEnergy(fallenArcher, 1000);
                f.Sim.ApplyBuff(f.Target, new MoveSpeedBuff(1, 5, 1, 5));
                var building = f.Spawn(1, UnitName.FavoniusBanner, 550, 650);
                var corpse = f.Spawn(1, UnitName.Kaeya, 1150, 550);
                f.Sim.ApplyDamage(corpse, corpse.GetUnitComponent<UnitStats>().HP);
                f.Sim.ResolveDeaths(new[] { corpse });
                var soul = UnitFactory.CreateUnitWithData(corpse.RawData);
                soul.transform.SetParent(f.Sim.LogicRoot, false);
                var soulId = f.Sim.RegisterSoul(soul, defeated, TeamType.B, f.Sim.GetPosition(corpse), AmberTickFixture.Id(corpse));
                f.Sim.GainCard(defeated, new CardId(ItemName.DandelionWine), 2);
                if (f != host) continue;
                allyId = AmberTickFixture.Id(allyUnit);
                archer = fallenArcher;
                archerId = AmberTickFixture.Id(archer);
                firstCore = AmberTickFixture.Id(near);
                lastCore = AmberTickFixture.Id(far);
                othersToRemove.AddRange(new[] { AmberTickFixture.Id(f.Target), archerId,
                    AmberTickFixture.Id(building), AmberTickFixture.Id(corpse), soulId });
            }

            host.Hold(host.Target, defeated, 1000, 0);
            host.Cast(SkillName.Amber_DoubleShot);
            AdvanceTo(15);
            Expect(host.Sim.GetUnit(firstCore) == null && host.Sim.GetUnit(lastCore) != null
                && host.Sim.GetUnit(archerId) != null && host.Sim.IsUnitMoving(AmberTickFixture.Id(host.Target)),
                "The first core wrongly eliminated a seat with a second core");
            AdvanceTo(27);
            host.Cast(SkillName.Amber_ArrowRain, caster: archer, playerId: defeated);
            AdvanceTo(34);
            ActionData Drink() => new ActionData { playerId = defeated, actionType = ActionType.UseItem,
                targetUnitId = allyId, useItemId = (int)ItemName.DandelionWine };
            Expect(host.Effects(BattleCommand.EffectKindTickLineWarning).Length == 1
                && host.Sim.GetUnit(lastCore) != null && host.Flow.OnSubmitAction(Drink()),
                "The last core fell before the in-flight cast and queued item were set up");
            int allyHp = host.Sim.GetUnit(allyId).GetUnitComponent<UnitStats>().HP;
            int defeatedMora = host.Sim.GetMora(defeated);
            int warningId = host.Commands(BattleCommandType.Effect)
                .Single(c => c.Command.metadata == BattleCommand.EffectKindTickLineWarning).Command.tickEffectId;
            AdvanceTo(50);
            foreach (var f in new[] { host, client, replay })
            {
                Expect(f.Flow.Phase == BattlePhase.Selecting && f.Wire.LastBattleOver == null
                    && f.Sim.GetUnit(lastCore) == null && f.Sim.GetLivingCore(ally) != null,
                    "Losing one seat ended the team match");
                Expect(othersToRemove.All(id => f.Sim.GetUnit(id) == null)
                    && othersToRemove.All(id => f.Commands(BattleCommandType.Death).Count(c => c.Command.actorUnitId == id
                        && c.Command.metadata == 1) == 1), "Live troops, buildings, corpses or souls from the defeated seat survived");
                Expect(f.Sim.ActiveBuffs.All(buff => !(buff is MoveSpeedBuff))
                    && f.Sim.DirectMovement.Drivers.All(d => !othersToRemove.Contains(d.UnitId)),
                    "An eliminated unit left a buff or driver registered");
                Expect(f.Commands(BattleCommandType.Effect).All(c => c.Command.actorUnitId != archerId
                        || c.Command.metadata != BattleCommand.EffectKindTickLineImpact)
                    && f.Commands(BattleCommandType.Effect).Count(c => c.Command.metadata == BattleCommand.EffectKindTickCastCancel
                        && c.Command.tickEffectId == warningId) == 1
                    && f.Sim.GetUnit(allyId).GetUnitComponent<UnitStats>().HP == allyHp
                    && f.Sim.GetHand(defeated).Single(h => h.AsCardId() == new CardId(ItemName.DandelionWine)).count == 2
                    && f.Sim.GetMora(defeated) == defeatedMora,
                    "Elimination did not stop the warning, queued item or income");
                Expect(DiffSegments(host.Wire.Segments, f.Wire.Segments).StartsWith("PASS", StringComparison.Ordinal),
                    "Elimination generated different commands");
            }
            Expect(!host.Flow.OnSubmitAction(Drink()) && !client.Flow.OnSubmitAction(Drink()),
                "An eliminated seat could submit a new item action");
            var allyUnitBefore = host.Sim.GetUnit(allyId);
            var allyPos = host.Sim.GetPosCm(allyUnitBefore);
            Expect(host.Flow.OnSubmitAction(new ActionData { actionType = ActionType.Move, playerId = ally,
                unitId = allyId, moveAtPoint = true, targetX = allyPos.x, targetZ = allyPos.y - 100 }),
                "The surviving teammate could not submit an order");
            AdvanceTo(54);
            Expect(host.Sim.GetPosCm(allyUnitBefore).y < allyPos.y, "The surviving teammate's unit did not move");

            void AdvanceTo(int until)
            {
                for (int tick = host.Flow.CurrentTick + 1; tick <= until; tick++)
                {
                    var batch = host.Wire.FindBatch(tick);
                    Expect(StepBothTo(host.Flow, host.Wire, client.Flow, tick) && replay.Flow.StepReplay(batch)
                        && SameState(host.Sim, client.Sim) && SameState(host.Sim, replay.Sim), $"Elimination diverged at tick {tick}");
                }
            }
        }
    }
}
