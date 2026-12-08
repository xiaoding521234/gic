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
        private static void VerifyCharacterAuthoring()
        {
            var units = Wargame.Instance.Context.Get<UnitConfig>();
            var items = Wargame.Instance.Context.Get<ItemConfig>();
            var buffs = BuffConfig.RuleCatalog;
            List<string> Errors() => CharacterKitValidation.Check(units, items, buffs);
            void Valid()
            {
                var errors = Errors();
                Expect(errors.Count == 0, string.Join("\n", errors));
            }
            void Reject(string text) => Expect(Errors().Any(e => e.Contains(text)), $"Missing authoring error: {text}");
            Valid();

            var kit = units.GetUnitData(UnitName.Kaeya);
            var frost = kit.skills.Single(s => s.data.skillID == SkillName.Kaeya_Frostgnaw);
            var c1a = kit.GetConstellationOptions(1)[0].skill.data;
            var c1b = kit.GetConstellationOptions(1)[1].skill.data;
            var c2a = kit.GetConstellationOptions(2)[0].skill.data;
            var clip = frost.data.timeline.clips.Single(c => c.trackType == SkillTrackType.Judgment);
            var plunder = c1b.constellationRules.Single();
            var savedParams = c1a.customParams;
            var savedRules = c1a.constellationRules;
            var savedLater = c2a.constellationRules;
            float savedTime = clip.startTime;
            try
            {
                c1a.customParams = savedParams.Append(new SkillParam(SkillParamKey.MoraPlunder, 12, SkillBaseType.Fixed)).ToArray();
                c1a.constellationRules = new List<ConstellationRuleConfig> { plunder };
                Valid(); // Same tier, never selected together.
                c1a.constellationRules.Add(plunder);
                Reject("conflicting OverrideSkillParam");
                c1a.constellationRules = savedRules;
                c1a.customParams = savedParams;

                var laterParams = c2a.customParams;
                try
                {
                    c2a.customParams = c1b.customParams;
                    c2a.constellationRules = new List<ConstellationRuleConfig>(savedLater) { plunder };
                    Reject("conflicting OverrideSkillParam");
                }
                finally { c2a.customParams = laterParams; c2a.constellationRules = savedLater; }

                c1a.customParams = savedParams.Append(new SkillParam(SkillParamKey.Damage, 200, SkillBaseType.BasedOnAttack)).ToArray();
                c1a.constellationRules = new List<ConstellationRuleConfig> { new ConstellationRuleConfig
                {
                    kind = ConstellationRuleKind.OverrideSkillParam, skill = frost, valueKey = SkillParamKey.Damage,
                }};
                Reject("valueKey=Damage");
                c1a.constellationRules[0] = new ConstellationRuleConfig { kind = ConstellationRuleKind.AddAuraRadius,
                    buff = BuffConfig.OfType(BuffType.SongOfLife), valueKey = SkillParamKey.AuraRadiusBonus };
                c1a.customParams = savedParams.Append(new SkillParam(SkillParamKey.AuraRadiusBonus, 25, SkillBaseType.Fixed)).ToArray();
                Reject("buff=Buff_SongOfLife");
                c1a.customParams = savedParams.Append(savedParams[0]).ToArray();
                Reject("repeated key");
                clip.startTime = float.NaN;
                Reject("pulse schedule");
                clip.startTime = frost.data.timeline.totalTime + 1f;
                Reject("pulse schedule");
            }
            finally
            {
                c1a.customParams = savedParams;
                c1a.constellationRules = savedRules;
                clip.startTime = savedTime;
            }
            Valid();
        }

        private static void VerifyAllBenchmarkBuilds()
        {
            var units = Wargame.Instance.Context.Get<UnitConfig>();
            foreach (var name in new[] { UnitName.Amber, UnitName.Kaeya, UnitName.Barbara })
            for (int path = 0; path < 8; path++)
            {
                using var f = new AmberTickFixture();
                string player = name == UnitName.Amber ? AmberTickFixture.P2 : AmberTickFixture.P1;
                var data = units.GetUnitData(name);
                var choices = new List<int>();
                var point = player == AmberTickFixture.P1 ? new BattleCell(1, 0) : new BattleCell(14, 6);
                f.Sim.GainCard(player, new CardId(name), 1);
                f.Sim.GainCard(player, new CardId(ItemName.Mora), 250);
                const int deployCost = 50;
                string target = null;
                Unit unit = null;
                for (int tier = 0; tier <= 3; tier++)
                {
                    int before = f.Sim.GetMora(player);
                    int choice = tier == 0 ? 0 : (int)data.GetConstellationOptions(tier)[(path >> (tier - 1)) & 1].skill.data.skillID;
                    var action = new ActionData { playerId = player, actionType = ActionType.DeployUnit,
                        deployUnitName = (int)name, deployCell = point, constellationLevel = tier,
                        constellationChoice = choice, targetUnitId = target };
                    Expect(f.Flow.OnSubmitAction(action), $"{name}/{path}/C{tier}: deployment was not accepted");
                    unit = DeployUnitExecutor.FindOwnUnitByName(f.Sim, player, name);
                    Expect(unit != null && unit.ConstellationLevel == tier && f.Sim.GetMora(player) == before - deployCost,
                        $"{name}/{path}/C{tier}: unit or cost mismatch");
                    string id = AmberTickFixture.Id(unit);
                    Expect(target == null || target == id, $"{name}/{path}/C{tier}: upgrade replaced the deployed unit");
                    target = id;
                    choices.Add(tier == 0 && name == UnitName.Barbara ? (int)SkillName.Barbara_C0_SongOfLife : choice);
                    var state = f.Sim.BuildUnitState(id, unit);
                    Expect(state.constellationChoices.SequenceEqual(choices)
                        && state.buffs.Count(b => b.type == (int)BuffType.SongOfLife && b.level == 1)
                            == (name == UnitName.Barbara ? 1 : 0), $"{name}/{path}/C{tier}: choice or starting ring mismatch");
                    if (tier > 0) Expect(f.Commands(BattleCommandType.UpgradeConstellation).Last().Command.metadata == choice,
                        $"{name}/{path}/C{tier}: wrong stable ID in upgrade command");
                }
                Expect(f.Commands(BattleCommandType.EquipItem).Count(c => c.Command.targetUnitId == target)
                    == (name == UnitName.Amber && (path & 2) != 0 ? 1 : 0), $"{name}/{path}: repeated or missing item grant");
            }
        }

        private static void VerifyBunnyGrant()
        {
            int max = UnitEquipment.MaxDurabilityOf(ItemName.BaronBunny);
            foreach (int start in new[] { -2, -1, max - 1, max })
            {
                using var f = new AmberTickFixture();
                var gear = f.Caster.GetUnitComponent<UnitEquipment>();
                if (start == -2)
                {
                    // 现有目录只有两种配件；用临时槽位记号模拟以后能占满双槽的第三件配件。
                    Expect(gear.EquipAccessory(ItemName.Magatama, out _) && gear.EquipAccessory(ItemName.Apple, out _)
                        && !gear.HasFreeAccessorySlot, "Test needs two occupied accessory slots");
                }
                if (start >= 0) Expect(gear.EquipAccessory(ItemName.BaronBunny, out _, start), "Test needs an installed Bunny");
                ChooseKitBranches(f, f.Caster, SkillName.Amber_C1A_DoubleHarvest, SkillName.Amber_C2B_BaronBunny);
                bool toHand = start == -2 || start == max;
                int handCount = f.Sim.GetHand(AmberTickFixture.P1).Where(h => h.AsCardId() == new CardId(ItemName.BaronBunny)).Sum(h => h.count);
                Expect(handCount == (toHand ? 1 : 0)
                    && (start == -2 ? !gear.HasEquipped(ItemName.BaronBunny) : gear.GetAccessoryDurability(0) == max),
                    $"Unexpected Bunny grant with starting durability {start}");
                ChooseKitBranches(f, f.Caster, SkillName.Amber_C3B_TreasureHunt);
                Expect(f.Sim.GetHand(AmberTickFixture.P1).Where(h => h.AsCardId() == new CardId(ItemName.BaronBunny)).Sum(h => h.count)
                    == handCount, "C3 awarded a second Bunny");
            }
        }

        private static void VerifyEffectiveDescriptions()
        {
            using var f = new AmberTickFixture();
            var kaeya = f.Spawn(0, UnitName.Kaeya, 350, 550);
            var barbara = f.Spawn(0, UnitName.Barbara, 550, 550);
            ChooseKitBranches(f, f.Caster, SkillName.Amber_C1A_DoubleHarvest);
            ChooseKitBranches(f, kaeya, SkillName.Kaeya_C1B_FrostTithe, SkillName.Kaeya_C2B_FrostRefrain, SkillName.Kaeya_C3A_WinterFront);
            ChooseKitBranches(f, barbara, SkillName.Barbara_C1B_DancingDroplets, SkillName.Barbara_C2A_EncoreBeat, SkillName.Barbara_C3B_MiracleEncore);
            foreach (var (actor, id, key, baseline, active) in new[]
            {
                (f.Caster, SkillName.Amber_FlyingChampion, SkillParamKey.CollectCount, 1, 2),
                (kaeya, SkillName.Kaeya_Frostgnaw, SkillParamKey.MoraPlunder, 5, 10),
                (kaeya, SkillName.Kaeya_GlacialWaltz, SkillParamKey.ShardCount, 2, 3),
                (barbara, SkillName.Barbara_WaterSerenade, SkillParamKey.HealRadius, 100, 175),
                (barbara, SkillName.Barbara_ShiningMiracle, SkillParamKey.Heal, 40, 65),
            })
            {
                var s = KitSkill(actor, id);
                var state = f.Sim.BuildUnitState(AmberTickFixture.Id(actor), actor);
                Expect(SkillDescriptionBuilder.DisplayParameters(s, actor.RawData, state.constellation, state.constellationChoices)
                        .Single(p => p.key == key).value == active
                    && SkillDescriptionBuilder.DisplayParameters(s).Single(p => p.key == key).value == baseline
                    && s.GetInt(key) == baseline, $"{id}/{key}: baseline and battle values drifted");
            }
            var ice = BuffConfig.OfType(BuffType.Icicle);
            var kaeyaState = f.Sim.BuildUnitState(AmberTickFixture.Id(kaeya), kaeya);
            Expect(SkillDescriptionBuilder.BuildRelated("{AuraRadius}", KitSkill(kaeya, SkillName.Kaeya_GlacialWaltz), ice,
                kaeya.RawData, kaeyaState.constellation, kaeyaState.constellationChoices) == "<color=#FFD700>200</color>",
                "Related aura description did not show the selected range");
        }

        private static void VerifyBarbaraCoordination()
        {
            using var f = new AmberTickFixture();
            var barbara = f.Spawn(0, UnitName.Barbara, 350, 550);
            var kaeya = f.Spawn(0, UnitName.Kaeya, 550, 550);
            string outgoing = AmberTickFixture.Id(barbara), incoming = AmberTickFixture.Id(kaeya);
            f.Sim.ApplyDamage(kaeya, 1000);
            f.Sim.ApplyEnergy(barbara, 20);
            int slot = barbara.Skills.FindIndex(skill => skill.RawData.skillID == SkillName.Barbara_HeartfeltDevotion);
            Expect(!f.Flow.OnSubmitAction(new ActionData { playerId = AmberTickFixture.P1, unitId = outgoing,
                actionType = ActionType.Skill, skillIndex = slot, targetUnitId = incoming }), "Outro should not accept a manual skill cast");
            Switch(outgoing);
            Switch(incoming);
            var healer = barbara.GetUnitComponent<UnitStats>();
            var next = kaeya.GetUnitComponent<UnitStats>();
            Expect(healer.Energy == 0 && next.Energy == 10 && next.HP == 1320
                && f.Commands(BattleCommandType.Heal).Where(c => c.Command.targetUnitId == incoming)
                    .Select(c => (c.Command.actorUnitId, c.Command.value))
                    .SequenceEqual(new[] { (outgoing, 300), (incoming, 20) }),
                "Barbara's heal, shared energy and Kaeya's Henka should each resolve once");
            f.Sim.ApplyEnergy(kaeya, -10);
            Switch(outgoing); // Both can switch without energy, but cannot trigger an Outro.
            Switch(incoming);
            Expect(next.Energy == 0 && next.HP == 1320, "An unfunded switch triggered coordination");

            void Switch(string id) => Expect(f.Flow.OnSubmitAction(new ActionData { playerId = AmberTickFixture.P1,
                actionType = ActionType.SwitchCharacter, targetUnitId = id }), "Valid character switch refused");
        }

        private static void VerifyContentFingerprint()
        {
            var units = Wargame.Instance.Context.Get<UnitConfig>();
            var items = Wargame.Instance.Context.Get<ItemConfig>();
            var kit = units.GetUnitData(UnitName.Kaeya);
            var frost = kit.skills.Single(s => s.data.skillID == SkillName.Kaeya_Frostgnaw).data;
            var mora = frost.customParams.Single(p => p.key == SkillParamKey.MoraPlunder);
            var clip = frost.timeline.clips.First(c => c.trackType == SkillTrackType.Judgment);
            int value = mora.value;
            float presentation = clip.projectileHeight;
            var slots = kit.skills.ToArray();
            string baseline = BattleContentFingerprint.Current();
            Expect(baseline?.Length == 64 && BattleContentFingerprint.MatchesRules(BattleStartMessage.CurrentRulesVersion,
                baseline, BattleContentFingerprint.Compute(units, items, BuffConfig.RuleCatalog.Reverse(),
                    AITuningConfig.Instance, ElementFactionConfig.Instance)), "The canonical digest depends on catalog enumeration");
            try
            {
                clip.projectileHeight = presentation + 1;
                Expect(BattleContentFingerprint.Current() == baseline, "A cosmetic adjustment broke rule compatibility");
                mora.value = value + 1;
                Expect(!BattleContentFingerprint.MatchesRules(BattleStartMessage.CurrentRulesVersion, baseline, BattleContentFingerprint.Current()),
                    "Same-version Frostgnaw rule change was accepted");
                mora.value = value;
                (kit.skills[0], kit.skills[1]) = (kit.skills[1], kit.skills[0]);
                Expect(BattleContentFingerprint.Current() != baseline, "A networked skill slot reorder was not detected");
            }
            finally
            {
                mora.value = value;
                clip.projectileHeight = presentation;
                for (int i = 0; i < slots.Length; i++) kit.skills[i] = slots[i];
            }
            Expect(BattleContentFingerprint.Current() == baseline, "Restoring assets did not restore the rules digest");

            var map = RainTestMap();
            map.resourceNodes.Add(new ResourceNodeState { cell = new BattleCell(2, 3), kind = (int)ResourceNodeKind.MoraPile, remainingCharges = 3 });
            var copy = map.Clone();
            string opening = BattleContentFingerprint.OpeningMap(map);
            copy.faction++;
            Expect(BattleContentFingerprint.Matches(opening, BattleContentFingerprint.OpeningMap(copy)), "Map art faction changed the opening digest");
            copy.SetTile(2, 3, TileType.Water);
            Expect(!BattleContentFingerprint.Matches(opening, BattleContentFingerprint.OpeningMap(copy)), "Opening terrain was not hashed");
            copy = map.Clone();
            copy.resourceNodes[0].remainingCharges--;
            Expect(!BattleContentFingerprint.Matches(opening, BattleContentFingerprint.OpeningMap(copy)), "Opening resources were not hashed");
        }

        private static void VerifyBarbaraRingOwnership()
        {
            using var f = new AmberTickFixture();
            const string ally = "ringAlly";
            f.Sim.RegisterPlayer(ally, TeamType.A, AIDifficulty.Grandmaster, 100);
            f.Sim.GainCard(ally, new CardId(ItemName.Stamina), 60);
            var baseline = SpawnFixture(f.Sim, new ReplayPlayerLine { playerId = ally, team = (int)TeamType.A },
                UnitName.Barbara, new BattleCell(5, 5));
            baseline.TierOverrideStars = 5;
            var enhanced = f.Spawn(0, UnitName.Barbara, 350, 550);
            enhanced.GetUnitComponent<UnitStats>().SetCapacityValue(StatType.HP, 2400);
            var branches = new[] { SkillName.Barbara_C1A_ClearHarmony, SkillName.Barbara_C2B_HeartfeltChorus, SkillName.Barbara_C3A_Duet };
            ChooseKitBranches(f, enhanced, branches);
            CastRing(baseline, ally);
            var ring = f.Caster.Buffs.OfType<SongOfLifeBuff>().Single();
            int registration = ring.ApplicationIndex;
            string baselineId = AmberTickFixture.Id(baseline), enhancedId = AmberTickFixture.Id(enhanced);
            CheckApplied(1, baselineId);

            f.StepTo(19);
            f.Sim.ApplyDamage(f.Caster, 1000);
            f.Sim.ApplyEnergy(enhanced, 100);
            var tracker = new CompanionBrain.CandidateTracker();
            CompanionBrain.ScoreUnitCandidates(f.Sim, f.Sim.TakeSnapshot(0), enhanced, AmberTickFixture.P1,
                TeamType.A, 0, tracker, null, enhanced.RawData.行为档案);
            var burst = tracker.All.Single(c => c.action.actionType == ActionType.Skill
                && enhanced.Skills[c.action.skillIndex].RawData.skillID == SkillName.Barbara_ShiningMiracle).action;
            Expect(burst.targetUnitId == f.CasterId, "AI ignored the wounded ally with an improvable ring");
            CastRing(enhanced, AmberTickFixture.P1);
            CheckApplied(2, enhancedId);
            f.StepTo(2 * BattleMetrics.TicksPerSecond);
            Expect(f.Commands(BattleCommandType.Heal).Count(c => c.Tick == 40 && c.Command.targetUnitId == f.CasterId
                && c.Command.actorUnitId == enhancedId && c.Command.value == 192) == 2, "A merge reset the pulse or used the previous applier's stats");

            f.StepTo(BattleMetrics.BurstCooldownTicks);
            KillKitUnit(f, enhanced);
            Expect(ring.AppliedSource == enhanced && RingHeals(192), "A registered corpse lost its provenance or selected rules");
            CastRing(baseline, ally);
            CheckApplied(2, enhancedId);

            f.Sim.RemoveBuff(enhanced, enhanced.Buffs.OfType<SongOfLifeBuff>().Single());
            f.Sim.RemoveUnit(enhanced);
            var orphan = f.Sim.BuildUnitState(f.CasterId, f.Caster).buffs.Single(b => b.type == (int)BuffType.SongOfLife);
            Expect(orphan.level == 2 && string.IsNullOrEmpty(orphan.sourceUnitId) && RingHeals(100)
                && ring.OnEffectBeat().OfType<PendingAuraHit>().Any(e => e.Target == f.Caster && e.Request == null),
                "An orphaned ring did not retain layers and fall back to base attachment and holder stats");
            f.StepTo(2 * BattleMetrics.BurstCooldownTicks);
            CastRing(baseline, ally);
            CheckApplied(2, "");

            var successor = f.Spawn(0, UnitName.Barbara, 350, 550);
            ChooseKitBranches(f, successor, branches);
            CastRing(successor, AmberTickFixture.P1);
            CheckApplied(2, AmberTickFixture.Id(successor));

            void CastRing(Unit caster, string player)
            {
                f.Sim.ApplyEnergy(caster, 100);
                f.Cast(SkillName.Barbara_ShiningMiracle, caster: caster, playerId: player, targetUnitId: f.CasterId);
            }

            bool RingHeals(int value) => ring.OnEffectBeat().OfType<HealEffect>()
                .Count(e => e.TargetUnitId == f.CasterId && e.Amount == value) == 2;

            void CheckApplied(int level, string source)
            {
                var cmd = f.Commands(BattleCommandType.ApplyBuff).Last(c => c.Command.targetUnitId == f.CasterId
                    && c.Command.buffType == (int)BuffType.SongOfLife).Command;
                var snap = f.Sim.BuildUnitState(f.CasterId, f.Caster).buffs.Single(b => b.type == (int)BuffType.SongOfLife);
                Expect(snap.level == level && cmd.buffLevel == level && cmd.actorUnitId == source
                    && snap.sourceUnitId == source && cmd.metadata == snap.sourceSkillId
                    && snap.sourceSkillId == (int)SkillName.Barbara_ShiningMiracle && ring.ApplicationIndex == registration,
                    $"Wrong merged ring facts: expected {level}/{source}, snapshot {snap.level}/{snap.sourceUnitId}, command {cmd.buffLevel}/{cmd.actorUnitId}");
            }
        }

        private static void VerifyAuraGridBoundary()
        {
            foreach (bool diagonal in new[] { false, true })
            {
                using var f = new AmberTickFixture(targetX: diagonal ? 220 : 299, targetZ: diagonal ? 420 : 350);
                f.Sim.SetPosCm(f.Caster, 150, 550);
                var kaeya = f.Spawn(0, UnitName.Kaeya, diagonal ? 180 : 101, diagonal ? 380 : 350);
                f.Sim.ApplyEnergy(kaeya, 40);
                var tracker = new CompanionBrain.CandidateTracker();
                var profile = kaeya.RawData.行为档案;
                CompanionBrain.ScoreUnitCandidates(f.Sim, f.Sim.TakeSnapshot(0), kaeya, AmberTickFixture.P1,
                    TeamType.A, 0, tracker, null, profile);
                var (score, _) = tracker.All.Single(c => c.action.actionType == ActionType.Skill
                    && kaeya.Skills[c.action.skillIndex].RawData.skillID == SkillName.Kaeya_GlacialWaltz);
                int baseline = Mathf.RoundToInt(CompanionBrain.SelfCastBurstBuffScore * profile.爆发优先权重);
                f.Cast(SkillName.Kaeya_GlacialWaltz, caster: kaeya);
                f.StepTo(2 * BattleMetrics.TicksPerSecond);
                Expect(diagonal ? score == baseline && f.DamageTicks().Length == 0 : score > baseline && f.DamageTicks().Length == 2,
                    "Aura estimate and actual pulse disagreed on the chunk-center boundary");
            }
        }

        private static void VerifyRainWithoutVictims()
        {
            using var f = new AmberTickFixture(targetX: 550, targetZ: 500, fog: BattleFogMode.Skirmish);
            f.EnableScouting();
            var far = new BattleCell(7, 3);
            f.Sim.ApplyEnergy(f.Caster, 30);
            f.Cast(SkillName.Amber_ArrowRain);
            f.StepTo(21);
            Expect(!f.Sim.IsFogExplored(TeamType.A, far), "Arrow Rain revealed before the first pulse");
            f.StepTo(22);
            Expect(f.Sim.IsFogExplored(TeamType.A, far) && !f.Sim.IsFogExplored(TeamType.B, far)
                && !f.Exposed && f.DamageTicks().Length == 0, "Empty first impact must still reveal only for the casting team");
        }

        private static void VerifyBenchmarkReactionChain()
        {
            int Run()
            {
                using var f = new AmberTickFixture(targetX: 295, fog: BattleFogMode.Skirmish);
                var barbara = f.Spawn(0, UnitName.Barbara, 200, 350);
                var kaeya = f.Spawn(0, UnitName.Kaeya, 150, 350);
                string targetId = AmberTickFixture.Id(f.Target);
                int startHp = f.TargetStats.HP;
                f.EnableScouting();
                f.Cast(SkillName.Barbara_WaterSerenade, caster: barbara);
                Expect(f.Sim.BuildUnitState(targetId, f.Target).dyedElement == (int)ElementType.Hydro, "Water contact did not apply Hydro");
                f.Cast(SkillName.Kaeya_Frostgnaw, caster: kaeya);
                Expect(f.Target.Buffs.Any(b => b.Type == BuffType.Freeze), "Frostgnaw did not freeze the wet target");
                f.Sim.ApplyEnergy(f.Caster, 30);
                f.Cast(SkillName.Amber_ArrowRain);
                f.StepTo(22);
                var reactions = f.Commands(BattleCommandType.Reaction).Where(c => c.Command.targetUnitId == targetId)
                    .Select(c => c.Command.metadata).ToArray();
                Expect(reactions.SequenceEqual(new[] { BattleCommand.ReactionKindFreeze, BattleCommand.ReactionKindMelt }),
                    $"Wrong Hydro → Cryo → Pyro reactions: {string.Join(",", reactions)}");
                int damage = f.Commands(BattleCommandType.Damage).Where(c => c.Command.targetUnitId == targetId).Sum(c => c.Command.value);
                var far = new BattleCell(7, 3);
                Expect(damage > 0 && f.TargetStats.HP == startHp - damage
                    && barbara.GetUnitComponent<UnitStats>().Energy == 10 && kaeya.GetUnitComponent<UnitStats>().Energy == 10
                    && f.CasterStats.Energy == 0 && f.Exposed && f.Sim.IsFogExplored(TeamType.A, far)
                    && !f.Sim.IsFogExplored(TeamType.B, far), "Reaction chain drifted in health, energy or team fog");
                return RTSFlowController.ComputeStateHash(f.Sim);
            }
            Expect(Run() == Run(), "Two runs of the benchmark chain produced different state hashes");
        }
    }
}
