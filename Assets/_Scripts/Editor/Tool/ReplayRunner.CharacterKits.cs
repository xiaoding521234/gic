using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GIC.Battle;
using GIC.Data;
using UnityEditor;

namespace GIC.Editor
{
    public static partial class ReplayRunner
    {
        [MenuItem("Tools/TG/标杆角色配置自检")]
        public static void CharacterKitsSelfTestMenu() => ReportResult(CharacterKitsSelfTest(), "标杆角色配置自检");

        public static string CharacterKitsSelfTest()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || BattleRecorder.IsRecording)
                return "FAIL：只能在非播放、非录制状态运行标杆角色自检";
            EnsureEditorConfigs();

            var report = new StringBuilder("标杆角色自检");
            int failures = 0, cases = 0;
            void RunCase(string name, Action test)
            {
                cases++;
                try { test(); failures += Check(report, name, true, ""); }
                catch (Exception e) { failures += Check(report, name, false, e.Message); }
            }

            RunCase("自由移动与面板数值单源", VerifyBenchmarkMoveAndDescriptions);
            RunCase("三位角色仅使用独立分支配置", VerifyBranchCatalog);
            RunCase("配置校验拒绝无消费者、错误绑定和跨级冲突", VerifyCharacterAuthoring);
            RunCase("24 条分支经真实部署和升命生效", VerifyAllBenchmarkBuilds);
            RunCase("兔兔伯爵只授予一次，空槽、补耐久及入手牌分流", VerifyBunnyGrant);
            RunCase("战斗详情用快照读生效数值，不污染基础资产", VerifyEffectiveDescriptions);
            RunCase("规则/地图指纹区分内容漂移与纯表现改动", VerifyContentFingerprint);
            RunCase("芭芭拉切出：治疗、协奏元能和切入者变奏只结算一次", VerifyBarbaraCoordination);
            RunCase("安柏命座规则", VerifyAmberRules);
            RunCase("协奏触发全面侦查，只暴露范围内存活敌人", VerifyAmberExposure);
            RunCase("迷雾侦查只暴露受击敌人，揭雾只分享给施放队伍", VerifyAmberLineExposure);
            RunCase("霜袭保留施放快照，伤害与冻结地形均止于射程或虚空", VerifyFrostgnawLine);
            RunCase("凯亚一命续航与掠夺互斥", VerifyKaeyaFrostTithe);
            RunCase("凯亚冰棱施放、命座与碎裂", VerifyKaeyaAuraRules);
            RunCase("凯亚两种碎裂共用治疗规则", VerifyKaeyaShatterBranch);
            RunCase("水球射程和虚空边界、范围伤害与单次接触治疗", VerifyBarbaraWaterball);
            RunCase("跃动水花只扩大接触治疗半径", VerifyBarbaraHealingRadius);
            RunCase("水球预判不读取迷雾内拦截者", VerifyBarbaraWaterballFog);
            RunCase("支援 AI 不为打空的水球计治疗，能判断尸体接触", VerifyBarbaraHealAim);
            RunCase("芭芭拉歌声之环、存活目标与尸体复苏", VerifyBarbaraAuraAndRevive);
            RunCase("跨施加者叠环、换源和消散：结算、AI、命令与快照一致", VerifyBarbaraRingOwnership);
            RunCase("光环格心边界与 AI 当前覆盖一致", VerifyAuraGridBoundary);
            RunCase("安柏首波空场仍揭雾", VerifyRainWithoutVictims);
            RunCase("三人连携：水、冰、火的反应与状态顺序确定", VerifyBenchmarkReactionChain);
            RunCase("不可选目标不受理；有效目标在生效前消失仍按落空扣费", VerifyTargetedCastAdmission);
            RunCase("弱点侦查的全队增伤也作用于友军光环", VerifyAuraTeamDamageBonus);
            report.Append(failures == 0 ? $"\nPASS：{cases}/{cases}" : $"\nFAIL：{failures}/{cases} 项不通过");
            return report.ToString();
        }

        private static SkillConfig.SkillData KitSkill(Unit unit, SkillName skill)
            => unit.Skills.Single(s => s.RawData.skillID == skill).RawData;

        private static void VerifyBranchCatalog()
        {
            var config = GIC.Framework.Wargame.Instance.Context.Get<UnitConfig>();
            var options = new HashSet<SkillName>();
            foreach (var data in config.unitDataList)
            {
                Expect(data.skills == null || data.skills.All(s => s?.data?.skillType != SkillType.Talent),
                    $"{data.unitName}：命座不应占用普通技能槽");
                if (!data.HasConstellation) continue;
                for (int tier = 0; tier <= UnitConfig.MaxConstellation; tier++)
                {
                    var branches = data.GetConstellationOptions(tier);
                    Expect(branches != null, $"{data.unitName} C{tier}：分支引用不完整或 ID 重复");
                    foreach (var option in branches)
                        Expect(options.Add(option.skill.data.skillID), $"分支 ID 重复：{option.skill.data.skillID}");
                }
            }
            foreach (var name in new[] { UnitName.Amber, UnitName.Kaeya, UnitName.Barbara })
                Expect(config.GetUnitData(name).HasConstellation, $"{name} 必须配置三个命座等级");
        }

        private static void ChooseKitBranches(AmberTickFixture f, Unit unit, params SkillName[] branches)
        {
            string player = unit.GetUnitComponent<UnitIdentity>().OwnerPlayerID;
            var name = unit.RawData.unitName;
            f.Sim.GainCard(player, new CardId(name), 1);
            f.Sim.GainCard(player, new CardId(ItemName.Mora), 1000);
            foreach (var choice in branches)
            {
                var action = new ActionData { playerId = player, actionType = ActionType.DeployUnit,
                    deployUnitName = (int)name, targetUnitId = AmberTickFixture.Id(unit),
                    constellationChoice = (int)choice, constellationLevel = unit.ConstellationLevel + 1 };
                Expect(DeployUnitExecutor.TryResolve(f.Sim, action, out var command, out _, out _)
                    && command.type == BattleCommandType.UpgradeConstellation && command.metadata == (int)choice,
                    $"{name} 无法通过部署结算选择 {choice}");
            }
        }

        private static void VerifyBenchmarkMoveAndDescriptions()
        {
            using var f = new AmberTickFixture();
            var barbara = f.Spawn(0, UnitName.Barbara, 350, 550);
            foreach (var unit in new[] { f.Caster, f.Target, barbara })
            {
                var move = unit.Skills.Single(s => s.RawData.skillType == SkillType.Move).RawData;
                Expect(move.timeline?.aimMode == SkillAimMode.MovePointOrDirection && !move.HasCosts,
                    "移动技能必须声明自由移动且不扣资源");
                Expect(SkillDescriptionBuilder.DisplayParameters(move).All(p => p.key != SkillParamKey.MoveDistance),
                    "玩家详情不应将 AI 搜索半径误写成步数上限");
            }

            foreach (var (skill, key, expected) in new[]
            {
                (KitSkill(f.Target, SkillName.Kaeya_Frostgnaw), SkillParamKey.DamageDistance, 150),
                (KitSkill(barbara, SkillName.Barbara_WaterSerenade), SkillParamKey.ProjectileDistance, 400),
                (KitSkill(f.Caster, SkillName.Amber_ArrowRain), SkillParamKey.EnergyCost, 30),
                (KitSkill(f.Target, SkillName.Kaeya_GlacialWaltz), SkillParamKey.EnergyCost, 40),
                (KitSkill(barbara, SkillName.Barbara_ShiningMiracle), SkillParamKey.EnergyCost, 100),
            })
            {
                Expect(skill.customParams == null || skill.customParams.All(p => p.key != key),
                    $"{skill.skillID} 不应另存一份 {key}");
                Expect(SkillDescriptionBuilder.DisplayParameters(skill).Single(p => p.key == key).value == expected,
                    $"{skill.skillID} {key} 必须从结算资产产生");
            }
        }

        private static void VerifyAmberRules()
        {
            using var f = new AmberTickFixture(targetX: 250, fog: BattleFogMode.Skirmish);
            var unit = f.Caster;
            var move = KitSkill(unit, SkillName.Amber_FlyingChampion);
            Expect(MoveExecutor.CollectParamsOf(unit).count == 1, "零命快速采集次数");
            unit.ConstellationLevel = 1;
            unit.ConstellationChoices.Add((int)SkillName.Amber_C1A_DoubleHarvest);
            Expect(MoveExecutor.CollectParamsOf(unit).count == 2, "1A 没有修正快速采集次数");
            var opt = unit.RawData.GetConstellationOption(1, unit.ConstellationChoices[1]).skill.data;
            var rule = opt.constellationRules.Single();
            var configuredSkill = rule.skill;
            try
            {
                rule.skill = null;
                Expect(MoveExecutor.CollectParamsOf(unit).count == 1,
                    "缺少技能绑定时，不能因选项的名称仍然生效");
            }
            finally { rule.skill = configuredSkill; }
            Expect(move.GetInt(SkillParamKey.CollectCount) == 1, "命座规则不能改写基础技能资产");

            unit.ConstellationLevel = 3;
            unit.ConstellationChoices[1] = (int)SkillName.Amber_C1B_KeenSenses;
            unit.ConstellationChoices.Add((int)SkillName.Amber_C2A_FogScouting);
            unit.ConstellationChoices.Add((int)SkillName.Amber_C3A_WeaknessScouting);
            Expect(EffectCompiler.ShouldRevealSkillLine(f.Sim, f.CasterId, KitSkill(unit, SkillName.Amber_ArrowRain))
                && !EffectCompiler.ShouldRevealSkillLine(f.Sim, f.CasterId, KitSkill(unit, SkillName.Amber_DoubleShot)),
                "破雾规则只能跟随绑定的箭雨");
            var friend = f.Spawn(0, UnitName.Kaeya, 150, 450);
            f.StepTo(1);
            Expect(f.Exposed && !BattleSimState.IsExposed(unit) && !BattleSimState.IsExposed(friend),
                "1B 半径边界内只应暴露敌人");
            var target = f.Sim.BuildUnitState(AmberTickFixture.Id(f.Target), f.Target);
            Expect(EffectCompiler.ResolveTeamDamageBonus(f.Sim, f.CasterId, target) == 50, "3A 增伤未消费暴露状态");

            unit.ConstellationChoices[3] = (int)SkillName.Amber_C3B_TreasureHunt;
            f.StepTo(2);
            int discoveryTick = 2 + 9 * BattleMetrics.TicksPerSecond;
            Expect(f.Sim.ResourceDiscoveryNextTick(f.CasterId) == discoveryTick, "3B 首次周期必须从激活时起计");
            f.StepTo(discoveryTick - 1);
            Expect(!f.Commands(BattleCommandType.ResourceNodeDiscovered).Any(), "3B 不应提前发放资源");
            f.StepTo(discoveryTick);
            var discovered = f.Commands(BattleCommandType.ResourceNodeDiscovered).Single().Command;
            var node = f.Sim.GetResourceNodeAt(discovered.cell);
            Expect(node != null && node.kind == (int)ResourceNodeKind.MoraPile && node.remainingCharges == 3,
                "3B 必须按资产配置生成可采集的地图资源点");
        }

        private static void VerifyAmberExposure()
        {
            using var f = new AmberTickFixture(targetX: 450, fog: BattleFogMode.Skirmish);
            var friend = f.Spawn(0, UnitName.Kaeya, 250, 350);
            var teammate = SpawnFixture(f.Sim, new ReplayPlayerLine { playerId = "benchmarkTeammate", team = (int)TeamType.A },
                UnitName.Kaeya, new BattleCell(1, 5));
            teammate.TierOverrideStars = 5;
            var near = f.Spawn(1, UnitName.Kaeya, 300, 400);
            var outside = f.Spawn(1, UnitName.Kaeya, 451, 350);
            var diagonal = f.Spawn(1, UnitName.Kaeya, 400, 600);
            var corpse = f.Spawn(1, UnitName.Kaeya, 200, 450);
            KillKitUnit(f, corpse);
            string soulId = SpawnKitSoul(f, corpse, AmberTickFixture.P2, TeamType.B);

            SwitchIntoAmber(f, friend);
            var exposure = f.Commands(BattleCommandType.ApplyBuff).Select(x => x.Command)
                .Where(c => c.buffType == (int)BuffType.VisionExposed).ToArray();
            Expect(exposure.Select(c => c.targetUnitId).OrderBy(x => x, StringComparer.Ordinal)
                    .SequenceEqual(new[] { AmberTickFixture.Id(f.Target), AmberTickFixture.Id(near) }
                        .OrderBy(x => x, StringComparer.Ordinal)),
                $"仅真圆内存活敌人可暴露，实际：{string.Join(",", exposure.Select(c => c.targetUnitId))}");
            Expect(f.Caster.Buffs.Any(b => b.Type == BuffType.MoveSpeedUp) && exposure.All(c => c.actorUnitId == f.CasterId
                    && c.metadata == (int)SkillName.Amber_Scouting && c.buffTurns == 3),
                "凯亚延奏仍正常加速，暴露来源与 3 秒时长应来自被协安柏及变奏资产");
            Expect(f.Exposed && BattleSimState.IsExposed(near)
                && new[] { f.Caster, friend, teammate, outside, diagonal, corpse, f.Sim.GetUnit(soulId) }
                    .All(u => !BattleSimState.IsExposed(u)), "不应给自己、同队其他玩家、范围外单位、尸体或灵魂上暴露");
        }

        private static void SwitchIntoAmber(AmberTickFixture f, Unit outgoingKaeya)
        {
            f.Sim.ApplyEnergy(outgoingKaeya, 10);
            foreach (var target in new[] { AmberTickFixture.Id(outgoingKaeya), f.CasterId })
                Expect(f.Flow.OnSubmitAction(new ActionData { playerId = AmberTickFixture.P1,
                    actionType = ActionType.SwitchCharacter, targetUnitId = target }), "切换未受理");
        }

        private static void VerifyAmberLineExposure()
        {
            foreach (bool onTick in new[] { false, true })
            {
                using var f = new AmberTickFixture(targetX: 550, fog: BattleFogMode.Skirmish);
                f.Sim.TickSkillHitsEnabled = onTick;
                f.Caster.ConstellationLevel = 2;
                f.Caster.ConstellationChoices.AddRange(new[] { (int)SkillName.Amber_C1A_DoubleHarvest,
                    (int)SkillName.Amber_C2A_FogScouting });
                var friend = f.Spawn(0, UnitName.Kaeya, 250, 350);
                var corpse = f.Spawn(1, UnitName.Kaeya, 450, 350);
                KillKitUnit(f, corpse);
                var fogCell = new BattleCell(7, 3);
                f.Sim.ApplyEnergy(f.Caster, 30);
                f.Cast(SkillName.Amber_ArrowRain);
                if (onTick)
                {
                    Expect(!f.Exposed && !f.Sim.IsFogExplored(TeamType.A, fogCell), "首波落地前不能暴露或揭雾");
                    f.StepTo(22);
                }
                Expect(f.Exposed && !BattleSimState.IsExposed(f.Caster) && !BattleSimState.IsExposed(friend)
                    && !BattleSimState.IsExposed(corpse), "2A 只暴露箭雨命中的存活敌军");
                Expect(f.Sim.IsFogExplored(TeamType.A, fogCell) && !f.Sim.IsFogExplored(TeamType.B, fogCell),
                    "箭雨线的揭雾不共享给对方阵营");
            }
        }

        private static void VerifyFrostgnawLine()
        {
            foreach (bool acrossVoid in new[] { true, false })
            {
                using var f = new AmberTickFixture(targetX: 325);
                var kaeya = f.Spawn(0, UnitName.Kaeya, 150, 350);
                f.Sim.SetPosCm(f.Caster, 150, 550);
                f.Sim.Map.SetTile(2, 3, acrossVoid ? TileType.None : TileType.Water);
                f.Sim.Map.SetTile(3, 3, TileType.Water); // 线止于 x=300，未进入该格内部。
                var beyond = f.Spawn(1, UnitName.Kaeya, 326, 350);
                var predicted = f.Forecast(SkillName.Kaeya_Frostgnaw, caster: kaeya);
                Expect(predicted.SequenceEqual(acrossVoid ? Array.Empty<string>() : new[] { AmberTickFixture.Id(f.Target) }),
                    "霜袭预判必须区分虚空、射程端相切及超出 1cm");
                f.Cast(SkillName.Kaeya_Frostgnaw, caster: kaeya);
                Expect(f.DamageTicks().SequenceEqual(acrossVoid ? Array.Empty<int>() : new[] { 0 })
                    && f.DamageTicks(beyond).Length == 0, "霜袭应当在施放拍按同一条线判定，不能隔虚空命中");
                Expect(f.Sim.Map.GetTile(2, 3) == (acrossVoid ? TileType.None : TileType.ThinIce)
                    && f.Sim.Map.GetTile(3, 3) == TileType.Water, "霜袭不得冻结未穿过或虚空后的格子");
            }
        }

        private static void KillKitUnit(AmberTickFixture f, Unit unit)
        {
            f.Sim.ApplyDamage(unit, unit.GetUnitComponent<UnitStats>().HP);
            Expect(f.Sim.ResolveDeaths(new[] { unit }).Count == 1, "夹具未建立尸体");
        }

        private static string SpawnKitSoul(AmberTickFixture f, Unit corpse, string playerId, TeamType team)
        {
            var soul = UnitFactory.CreateUnitWithData(corpse.RawData);
            soul.transform.SetParent(f.Sim.LogicRoot, false);
            return f.Sim.RegisterSoul(soul, playerId, team, f.Sim.GetPosition(corpse), AmberTickFixture.Id(corpse));
        }

        private static void VerifyBarbaraWaterball()
        {
            foreach (string shot in new[] { "edge", "miss", "corpse", "corpse-splash", "void", "diagonal-void" })
            {
                bool corpse = shot.StartsWith("corpse", StringComparison.Ordinal);
                bool diagonal = shot == "diagonal-void";
                using var f = new AmberTickFixture(targetX: corpse || diagonal ? 450 : shot == "miss" ? 576 : 575,
                    targetZ: diagonal ? 345 : 350);
                var barbara = f.Spawn(0, UnitName.Barbara, 150, 350);
                string id = AmberTickFixture.Id(barbara);
                f.Sim.SetPosCm(f.Caster, 150, 450);
                var friendOutside = f.Spawn(0, UnitName.Kaeya, 150, 451);
                var friendCorpse = f.Spawn(0, UnitName.Kaeya, 225, 350);
                KillKitUnit(f, friendCorpse);
                f.Sim.ApplyDamage(barbara, 400);
                f.Sim.ApplyDamage(f.Caster, 400);
                f.Sim.ApplyDamage(friendOutside, 400);
                f.Sim.ApplyEnergy(barbara, -1000);
                var nearbyEnemy = shot == "corpse-splash" ? f.Spawn(1, UnitName.Kaeya, 425, 395) : null;
                if (corpse) KillKitUnit(f, f.Target);
                if (shot == "void") f.Sim.Map.SetTile(4, 3, TileType.None);

                if (diagonal)
                {
                    // 斜线只穿过虚空格一个小角，半格采样会直接越过它。
                    f.Sim.SetPosCm(barbara, 190, 189);
                    f.Sim.Map.SetTile(2, 1, TileType.None);
                }
                bool contact = shot == "edge" || corpse;
                int aimZ = diagonal ? 600 : 0;
                var prediction = f.Forecast(SkillName.Barbara_WaterSerenade, aimZ: aimZ, caster: barbara);
                var expected = shot == "edge" ? new[] { AmberTickFixture.Id(f.Target) }
                    : nearbyEnemy != null ? new[] { AmberTickFixture.Id(nearbyEnemy) } : Array.Empty<string>();
                Expect(prediction.SequenceEqual(expected), $"{shot}：预判必须保留实际首碰、资产的溅射和虚空边界");
                f.Cast(SkillName.Barbara_WaterSerenade, aimZ: aimZ, caster: barbara);
                var heals = f.Commands(BattleCommandType.Heal).Select(x => x.Command).ToArray();
                Expect(heals.Length == (contact ? 2 : 0) && heals.All(h => h.actorUnitId == id
                    && (h.targetUnitId == id || h.targetUnitId == f.CasterId) && h.value == 300 && h.launchMs > 800)
                    && f.CasterStats.HP == (contact ? 1900 : 1600)
                    && friendOutside.GetUnitComponent<UnitStats>().HP == 1600 && friendCorpse.GetUnitComponent<UnitStats>().HP == 0
                    && barbara.GetUnitComponent<UnitStats>().Energy == (contact ? 10 : 0),
                    $"{shot}：水球只有接触时才获能，且每位范围内存活友军只治疗一次");
                Expect(shot != "edge" || f.DamageTicks().Length == 1, "射程端恰好接触不能消散");
                Expect(nearbyEnemy == null || f.DamageTicks(nearbyEnemy).Length == 1, "尸体截停也应触发配置的范围水伤");
                if (!contact)
                {
                    var vanish = f.Commands(BattleCommandType.Effect).Single(c =>
                        c.Command.metadata == BattleCommand.EffectKindProjectileVanish).Command;
                    Expect(vanish.hitX == (diagonal ? 2000 : shot == "void" ? 4000 : 5500) && f.DamageTicks().Length == 0,
                        $"{shot}：水球必须在射程端或首个虚空边界消散");
                }
            }
        }

        private static void VerifyBarbaraWaterballFog()
        {
            using var f = new AmberTickFixture(targetX: 500, fog: BattleFogMode.Skirmish);
            var barbara = f.Spawn(0, UnitName.Barbara, 150, 350);
            var hidden = f.Spawn(1, UnitName.Kaeya, 400, 350);
            f.Sim.RevealFogCells(TeamType.A, new List<BattleCell> { f.Sim.GetPosition(f.Target) });
            Expect(!f.Sim.IsUnitVisibleTo(TeamType.A, hidden) && f.Forecast(SkillName.Barbara_WaterSerenade, caster: barbara)
                .SequenceEqual(new[] { AmberTickFixture.Id(f.Target) }), "迷雾内单位不能截停静态预判");
            f.Cast(SkillName.Barbara_WaterSerenade, caster: barbara);
            Expect(f.DamageTicks(hidden).Length == 1 && f.DamageTicks().Length == 0, "实际弹道仍应被隐藏的敌人截停");
        }

        private static void VerifyBarbaraHealAim()
        {
            foreach (bool intercepts in new[] { false, true })
            {
                using var f = new AmberTickFixture();
                var barbara = f.Spawn(0, UnitName.Barbara, 150, 350);
                f.Sim.SetPosCm(f.Caster, 150, 430);
                f.Sim.ApplyDamage(f.Caster, 600);
                f.Sim.ApplyEnergy(barbara, -1000);
                if (intercepts)
                {
                    var corpse = f.Spawn(1, UnitName.Kaeya, 150, 600);
                    KillKitUnit(f, corpse); // 仅朝上才接触尸体，不能借朝右的远处活敌凑出治疗分。
                }
                var tracker = new CompanionBrain.CandidateTracker();
                CompanionBrain.ScoreUnitCandidates(f.Sim, f.Sim.TakeSnapshot(0), barbara, AmberTickFixture.P1,
                    TeamType.A, 0, tracker, null, barbara.RawData.行为档案);
                var waterball = tracker.All.Select(c => c.action).Where(a => a.actionType == ActionType.Skill
                    && barbara.Skills[a.skillIndex].RawData.skillID == SkillName.Barbara_WaterSerenade).ToArray();
                Expect(intercepts ? waterball.Length == 1 && waterball[0].aimX == 0 && waterball[0].aimZ > 0
                    : waterball.Length == 0, $"只有可以触发治疗的方向才能成为治疗候选；尸体={intercepts}，候选={waterball.Length}");
            }
        }

        private static void VerifyKaeyaFrostTithe()
        {
            foreach (bool plunder in new[] { false, true })
            {
                using var f = new AmberTickFixture(targetX: 275);
                f.Sim.SetPosCm(f.Caster, 150, 550);
                var kaeya = f.Spawn(0, UnitName.Kaeya, 150, 350);
                ChooseKitBranches(f, kaeya, plunder ? SkillName.Kaeya_C1B_FrostTithe : SkillName.Kaeya_C1A_Frostdrinker);
                var stats = kaeya.GetUnitComponent<UnitStats>();
                int bonus = plunder ? 0 : 25;
                Expect(stats.HealEfficiency == kaeya.RawData.GetEffectiveHealEfficiency() + bonus
                    && stats.LifeSteal == kaeya.RawData.GetEffectiveLifeSteal() + bonus, "只能获得选中分支的常驻属性");
                f.Sim.GainCard(AmberTickFixture.P2, new CardId(ItemName.Mora), 20);
                int mora = f.Sim.GetMora(AmberTickFixture.P2);
                f.Cast(SkillName.Kaeya_Frostgnaw, caster: kaeya);
                Expect(f.DamageTicks().Length == 1 && f.Sim.GetMora(AmberTickFixture.P2) == mora - (plunder ? 10 : 5)
                    && KitSkill(kaeya, SkillName.Kaeya_Frostgnaw).GetInt(SkillParamKey.MoraPlunder) == 5,
                    "只有霜锋夺势加倍掠夺，不得修改原技能资产");
            }
        }

        private static void VerifyKaeyaAuraRules()
        {
            foreach (bool dies in new[] { false, true })
            {
                using var f = new AmberTickFixture(targetX: 400);
                var kaeya = f.Spawn(0, UnitName.Kaeya, 250, 350);
                var stats = kaeya.GetUnitComponent<UnitStats>();
                var cfg = BuffConfig.OfType(BuffType.Icicle);
                ChooseKitBranches(f, kaeya, SkillName.Kaeya_C1A_Frostdrinker, SkillName.Kaeya_C2A_Rimebreaker,
                    SkillName.Kaeya_C3A_WinterFront);
                f.Sim.ApplyEnergy(kaeya, 40);
                f.Cast(SkillName.Kaeya_GlacialWaltz, caster: kaeya);
                Expect(kaeya.Buffs.Any(b => b.Config == cfg && b.Level == 2) && stats.Energy == 0,
                    "未选寒棱连舞时只生成两层；未选碎霜回锋时元能上限不变");
                f.Sim.ApplyEnergy(kaeya, 20); // 恰好等于 50%，等待外部获能再碎裂。
                if (dies)
                {
                    f.Sim.ApplyDamage(kaeya, stats.HP - 1);
                    f.Cast(SkillName.Kaeya_Frostgnaw, -1000, caster: f.Target, playerId: AmberTickFixture.P2);
                    Expect(BattleSimState.IsDead(kaeya) && kaeya.Buffs.Any(b => b.Config == cfg), "凯亚倒下必须保留冰棱");
                }
                else f.Sim.ApplyDamage(kaeya, 500);
                f.Spawn(0, UnitName.Barbara, 250, 450); // 只给凯亚加能，敌人不在歌声之环内。
                f.StepTo(2 * BattleMetrics.TicksPerSecond);
                string id = AmberTickFixture.Id(kaeya);
                Expect(f.DamageTicks().Length == 2 && f.Target.Buffs.Any(b => b.Config?.name == BuffKeys.DefenseDown),
                    "凛冬封线扩大半径；只有削甲寒棱给每层命中附加减防");
                Expect(kaeya.Buffs.All(b => b.Config != cfg) && f.Commands(BattleCommandType.RemoveBuff)
                        .Any(c => c.Command.targetUnitId == id && c.Command.buffKey == cfg.name)
                    && stats.Energy == 25 && (dies ? stats.HP == 0 : stats.HP > 1500),
                    "歌声之环使冰棱过阈碎裂，凯亚倒下时只碎不回复");
            }
        }

        private static void VerifyKaeyaShatterBranch()
        {
            using var f = new AmberTickFixture();
            var kaeya = f.Spawn(0, UnitName.Kaeya, 250, 350);
            var cfg = BuffConfig.OfType(BuffType.Icicle);
            var stats = kaeya.GetUnitComponent<UnitStats>();
            stats.SetBaseValue(StatType.Attack, 100);
            f.Sim.ApplyDamage(kaeya, 500);
            ChooseKitBranches(f, kaeya, SkillName.Kaeya_C1B_FrostTithe, SkillName.Kaeya_C2B_FrostRefrain,
                SkillName.Kaeya_C3B_ThawingEdge);
            f.Sim.ApplyEnergy(kaeya, 80);
            ConstellationApplier.ApplyPassives(kaeya);
            Expect(stats.Energy == 80 && stats.GetStatStruct(StatType.Energy).Max == 80,
                "幂等重算不应暂时降低上限或截掉已获得的元能");
            f.Cast(SkillName.Kaeya_GlacialWaltz, caster: kaeya);
            Expect(stats.Energy == 40 && kaeya.Buffs.Single(b => b.Config == cfg).Level == 3
                && BattleHeuristics.AuraRadiusOf(kaeya) == 100
                && !ConstellationRules.TryBuffRule(kaeya, cfg, ConstellationRuleKind.BuffOnAuraHit, out _),
                "寒棱连舞只增加施放层数，不读取同级减防或另一个三命的半径");
            f.StepTo(BattleMetrics.BurstCooldownTicks);
            f.Cast(SkillName.Kaeya_GlacialWaltz, caster: kaeya);
            Expect(kaeya.Buffs.Single(b => b.Config == cfg).Level == 4 && stats.HP == 1650
                && f.Commands(BattleCommandType.Heal).Count(e => e.Command.value == 75) == 2,
                "溢出的两枚冰棱应各回 75 点；保留上限内四层");
            f.Sim.ApplyEnergy(kaeya, 41);
            Expect(IcicleBuff.TryShatter(f.Sim, kaeya, out int perShard, out _, out _) && perShard == 75
                && stats.HP == 1950 && kaeya.Buffs.All(b => b.Config != cfg),
                "过阈碎裂应使用相同的治疗比例并移除冰棱");
        }

        private static void VerifyBarbaraHealingRadius()
        {
            using var f = new AmberTickFixture(targetX: 400);
            var barbara = f.Spawn(0, UnitName.Barbara, 150, 350);
            var outside = f.Spawn(0, UnitName.Kaeya, 150, 526);
            f.Sim.SetPosCm(f.Caster, 150, 525);
            f.Sim.ApplyDamage(f.Caster, 400);
            f.Sim.ApplyDamage(outside, 400);
            ChooseKitBranches(f, barbara, SkillName.Barbara_C1B_DancingDroplets);
            f.Cast(SkillName.Barbara_WaterSerenade, caster: barbara);
            Expect(f.CasterStats.HP == 1900 && outside.GetUnitComponent<UnitStats>().HP == 1600
                && f.Commands(BattleCommandType.Heal).Count(e => e.Command.targetUnitId == f.CasterId) == 1,
                "水球接触仍只触发一次治疗，175cm 内外边界不能扩大伤害或给范围外回血");
            Expect(BattleHeuristics.SupportRadiusOf(barbara) == 175 && BattleHeuristics.AuraRadiusOf(barbara) == 100,
                "只有水球治疗提半径，AI 与结算同口径，歌声之环不继承另一选项");
        }

        private static void VerifyBarbaraAuraAndRevive()
        {
            foreach (bool strongerRevive in new[] { false, true })
            {
                using var f = new AmberTickFixture();
                var barbara = f.Spawn(0, UnitName.Barbara, 250, 450);
                var cfg = BuffConfig.OfType(BuffType.SongOfLife);
                var ring = barbara.Buffs.Single(b => b.Config == cfg);
                Expect(ring.Level == 1 && ring.RemoveOnHolderDeath
                    && ring.SourceSkillId == (int)SkillName.Barbara_C0_SongOfLife,
                    "唯一的 0 命应当在登场时生效，且记录能力来源");
                f.Sim.ApplyEnergy(barbara, 100);
                f.Cast(SkillName.Barbara_ShiningMiracle, caster: barbara, targetUnitId: f.CasterId);
                var teammateRing = f.Caster.Buffs.Single(b => b.Config == cfg);
                Expect(teammateRing.OnEffectBeat().OfType<PendingAuraHit>().Any(e => e.Target == f.Caster && e.Request == null),
                    "未选清沐和声时对存活友军附水");
                Expect(barbara.Buffs.Contains(ring) && !f.Commands(BattleCommandType.Revive).Any()
                    && barbara.GetUnitComponent<UnitStats>().Energy == 0, "对活体应额外施环，不移动原环或复苏");
                ChooseKitBranches(f, barbara, SkillName.Barbara_C1A_ClearHarmony,
                    strongerRevive ? SkillName.Barbara_C2B_HeartfeltChorus : SkillName.Barbara_C2A_EncoreBeat,
                    strongerRevive ? SkillName.Barbara_C3B_MiracleEncore : SkillName.Barbara_C3A_Duet);
                Expect(ring.Level == 1 && teammateRing.Level == 1, "升命不重新授予或叠加歌声之环");
                f.Sim.ApplyBuff(f.Caster, BuffFactory.Create(BuffType.SongOfLife, 1, barbara, buffKey: cfg.name), barbara);
                var effects = teammateRing.OnEffectBeat();
                int layers = strongerRevive ? 1 : 2;
                var energy = effects.OfType<EnergyEffect>().Where(e => e.TargetUnitId == AmberTickFixture.Id(barbara)).ToArray();
                var heals = effects.OfType<HealEffect>().Where(e => e.TargetUnitId == AmberTickFixture.Id(barbara)).ToArray();
                Expect(teammateRing.Level == layers && energy.Length == layers && heals.Length == layers
                    && energy.All(e => e.Delta == (strongerRevive ? 5 : 8))
                    && heals.All(e => e.Amount == (strongerRevive ? 160 : 100))
                    && effects.OfType<PendingAuraHit>().All(e => e.Request != null),
                    "队友身上的环取施加者分支；治疗和充能互斥，叠层必须重复施加");

                f.StepTo(BattleMetrics.BurstCooldownTicks);
                f.Sim.SetPosCm(f.Target, 100, 350);
                f.Sim.ApplyDamage(f.Caster, f.CasterStats.HP - 1);
                f.Cast(SkillName.Kaeya_Frostgnaw, caster: f.Target, playerId: AmberTickFixture.P2);
                Expect(BattleSimState.IsDead(f.Caster) && f.Caster.Buffs.All(b => b.Config != cfg)
                    && f.Commands(BattleCommandType.RemoveBuff).Any(c => c.Command.targetUnitId == f.CasterId
                        && c.Command.buffKey == cfg.name), "持环者倒下必须卸环");
                var soul = f.Sim.GetLinkedSoul(f.CasterId);
                Expect(soul != null, "倒下后应有可归体的灵魂");
                string soulId = AmberTickFixture.Id(soul);
                f.Sim.ApplyEnergy(barbara, 100);
                f.Cast(SkillName.Barbara_ShiningMiracle, caster: barbara, targetUnitId: f.CasterId);
                Expect(f.Commands(BattleCommandType.Revive).Single().Command.targetUnitId == f.CasterId
                    && !BattleSimState.IsDead(f.Caster) && f.CasterStats.HP == (strongerRevive ? 1300 : 800)
                    && f.Sim.GetUnit(soulId) == null && f.Caster.Buffs.All(b => b.Config != cfg),
                    "只在选中奇迹返场时提高复苏生命，且不附送歌声之环");
            }
        }

        private static void VerifyTargetedCastAdmission()
        {
            using var f = new AmberTickFixture(networked: true);
            var barbara = f.Spawn(0, UnitName.Barbara, 550, 550);
            var corpse = f.Spawn(0, UnitName.Kaeya, 350, 550);
            KillKitUnit(f, corpse);
            string soulId = SpawnKitSoul(f, corpse, AmberTickFixture.P1, TeamType.A);
            var stats = barbara.GetUnitComponent<UnitStats>();
            f.Sim.ApplyEnergy(barbara, 100);
            int slot = barbara.Skills.FindIndex(s => s.RawData.skillID == SkillName.Barbara_ShiningMiracle);
            int stamina = f.Sim.GetStamina(AmberTickFixture.P1);
            foreach (var target in new[] { "", soulId, AmberTickFixture.Id(f.Target) })
                Expect(!f.Flow.OnSubmitAction(new ActionData { playerId = AmberTickFixture.P1, unitId = AmberTickFixture.Id(barbara),
                    actionType = ActionType.Skill, skillIndex = slot, targetUnitId = target }), "空目标、灵魂或敌人不应受理");
            Expect(stats.Energy == 100 && f.Sim.GetStamina(AmberTickFixture.P1) == stamina,
                "未受理不得扣费");
            f.Cast(SkillName.Barbara_ShiningMiracle, caster: barbara, targetUnitId: AmberTickFixture.Id(corpse));
            f.Sim.RemoveLinkedSoul(AmberTickFixture.Id(corpse));
            f.Sim.RemoveUnit(corpse);
            f.StepTo(BattleMetrics.InputDelayTicks);
            Expect(stats.Energy == 0 && f.Sim.GetStamina(AmberTickFixture.P1) < stamina
                && f.Commands(BattleCommandType.SkillCast).Any() && !f.Commands(BattleCommandType.Revive).Any(),
                "提交时合法、生效前消失的目标仍保留落空消耗");
        }

        private static void VerifyAuraTeamDamageBonus()
        {
            foreach (var aura in new[] { BuffType.Icicle, BuffType.SongOfLife })
            {
                int Damage(bool exposed)
                {
                    using var f = new AmberTickFixture(targetX: 350);
                    var caster = f.Spawn(0, aura == BuffType.Icicle ? UnitName.Kaeya : UnitName.Barbara, 250, 350);
                    var stats = caster.GetUnitComponent<UnitStats>();
                    stats.SetBaseValue(StatType.Attack, 100);
                    stats.SetBaseValue(StatType.Luck, 0);
                    f.TargetStats.SetBaseValue(StatType.Defense, 0);
                    f.Caster.ConstellationLevel = 3;
                    f.Caster.ConstellationChoices.AddRange(new[] { (int)SkillName.Amber_C1A_DoubleHarvest,
                        (int)SkillName.Amber_C2B_BaronBunny, (int)SkillName.Amber_C3A_WeaknessScouting });
                    if (exposed)
                    {
                        SwitchIntoAmber(f, f.Spawn(0, UnitName.Kaeya, 150, 550));
                        Expect(f.Exposed, "增伤夹具必须先通过变奏给敌人施加暴露");
                    }
                    if (aura == BuffType.Icicle)
                    {
                        f.Sim.ApplyEnergy(caster, 40);
                        f.Cast(SkillName.Kaeya_GlacialWaltz, caster: caster);
                    }
                    f.StepTo(2 * BattleMetrics.TicksPerSecond);
                    var commands = f.Commands(BattleCommandType.Damage).Where(c => c.Command.targetUnitId == AmberTickFixture.Id(f.Target)).ToArray();
                    Expect(commands.Length > 0 && 2000 - f.TargetStats.HP == commands.Sum(c => c.Command.value),
                        "光环应产生实际扣血，并与伤害命令一致");
                    return commands[0].Command.value;
                }

                int normal = Damage(false), boosted = Damage(true);
                Expect(boosted == normal * 3 / 2, $"{aura} 对暴露敌人应吃到配置的 50% 增伤：{normal} → {boosted}");
            }
        }
    }
}
