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
        [MenuItem("Tools/TG/安柏走位判定自检")]
        public static void AmberTickSelfTestMenu() => ReportResult(AmberTickSelfTest(), "安柏走位判定自检");

        public static string AmberTickSelfTest()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || BattleRecorder.IsRecording)
                return "FAIL：只能在非播放、非录制状态运行安柏自检";
            EnsureEditorConfigs();

            var report = new StringBuilder("安柏走位判定自检（20 Hz，正式移动和结算入口）");
            int failures = 0, cases = 0;
            void RunCase(string name, Action test)
            {
                cases++;
                try { test(); failures += Check(report, name, true, ""); }
                catch (Exception e) { failures += Check(report, name, false, e.Message); }
            }

            RunCase("技能资产驱动冷却：安柏 4 秒，类型默认值不变", () =>
            {
                using var f = new AmberTickFixture();
                var data = f.Caster.Skills.Single(s => s.RawData != null
                    && s.RawData.skillID == SkillName.Amber_DoubleShot).RawData;
                var negative = new SkillConfig.SkillData { skillType = SkillType.Normal, cooldownSeconds = -1 };
                Expect(data.cooldownSeconds == 4
                    && BattleMetrics.SkillCooldownTicks(SkillType.Normal, data) == 80
                    && BattleMetrics.SkillCooldownTicks(SkillType.Normal) == 60
                    && BattleMetrics.SkillCooldownTicks(SkillType.Normal, negative) == 60
                    && BattleMetrics.SkillCooldownTicks(SkillType.Burst) == 120
                    && BattleMetrics.SkillCooldownTicks(SkillType.Move, data) == 0,
                    "技能资产冷却或默认回落错误");
                f.Cast(SkillName.Amber_DoubleShot);
                int readyTick = f.Sim.CurrentTick + 80;
                Expect(f.Sim.SkillCdRemainTicks(f.CasterId, SkillType.Normal) == 80,
                    "安柏施放拍未启动 80 tick CD");
                f.StepTo(readyTick - 1);
                Expect(f.Sim.SkillCdRemainTicks(f.CasterId, SkillType.Normal) == 1,
                    "安柏 CD 不应提前结束");
                f.StepTo(readyTick);
                Expect(f.Sim.SkillCdRemainTicks(f.CasterId, SkillType.Normal) == 0,
                    "安柏 CD 应在 80 tick 后结束");
            });

            RunCase("战技起飞后才侧移，两箭可全躲", () =>
            {
                using var f = new AmberTickFixture();
                int hp = f.TargetStats.HP;
                int stamina = f.Sim.GetStamina(AmberTickFixture.P1);
                f.Cast(SkillName.Amber_DoubleShot);
                Expect(f.Sim.GetStamina(AmberTickFixture.P1) == stamina - UnitTierHelper.StaminaCostOf(UnitTier.Archon)
                    && f.Sim.SkillCdRemainTicks(f.CasterId, SkillType.Normal) == 4 * BattleMetrics.TicksPerSecond,
                    "施放拍立即扣体力并开始资产配置的 4 秒 CD");
                f.StepTo(6);
                Expect(f.Effects(BattleCommand.EffectKindTickProjectileLaunch).SequenceEqual(new[] { 6 })
                    && f.TargetStats.HP == hp && f.CasterStats.Energy == 0, "首箭刚起飞时不得扣血/获能");
                f.MoveTarget(390);
                f.StepTo(40);
                Expect(f.Sim.GetPosCm(f.Target).y == 390 && f.DamageTicks().Length == 0
                    && f.TargetStats.HP == hp && f.CasterStats.Energy == 0, "确认走出弹道，两箭均不命中");
                Expect(f.Effects(BattleCommand.EffectKindTickProjectileLaunch).SequenceEqual(new[] { 6, 19 })
                    && f.Effects(BattleCommand.EffectKindTickProjectileEnd).SequenceEqual(new[] { 21, 34 }),
                    "未命中时两箭分别走完射程");
            });

            RunCase("首箭命中后仍能躲第二箭；站桩吃两箭只获能一次", () =>
            {
                foreach (bool dodgeSecond in new[] { true, false })
                {
                    using var f = new AmberTickFixture();
                    int initialHp = f.TargetStats.HP;
                    f.Cast(SkillName.Amber_DoubleShot);
                    f.StepTo(20);
                    Expect(f.TargetStats.HP == initialHp && f.CasterStats.Energy == 0, "接触前没有伤害和元能");
                    f.StepTo(21);
                    Expect(f.TargetStats.HP < initialHp && f.CasterStats.Energy == 10, "第一箭命中实扣 HP 且获能");
                    if (dodgeSecond) f.MoveTarget(390);
                    f.StepTo(40);
                    Expect(f.DamageTicks().SequenceEqual(dodgeSecond ? new[] { 21 } : new[] { 21, 34 })
                        && f.CasterStats.Energy == 10
                        && f.Commands(BattleCommandType.StatChange).Count(c => c.Command.metadata == BattleCommand.StatKindEnergy
                            && c.Command.targetUnitId == f.CasterId && c.Command.value > 0) == 1, "逐箭独立命中；施放内获能去重");
                }
            });

            RunCase("50cm/s 联机走位：相同反应时间，近距仅吃首箭、远距全躲", () =>
            {
                foreach (int distance in new[] { 300, 600 })
                {
                    using var f = new AmberTickFixture(targetX: 150 + distance, networked: true);
                    f.TargetStats.SetBaseValue(StatType.MoveSpeed, BattleMetrics.DefaultMoveSpeedCm);
                    f.Cast(SkillName.Amber_DoubleShot); // tick 2 施放，tick 8 首发。
                    f.StepTo(7); // 施放后 250ms 作出反应，保留原有联机输入延迟。
                    f.MoveTarget(390);
                    f.StepTo(42);
                    int expected = distance == 300 ? 1 : 0;
                    Expect(f.Sim.GetPosCm(f.Target).y == 390 && f.DamageTicks().Length == expected,
                        $"{distance}cm：预期受击 {expected} 次，实际 {f.DamageTicks().Length} 次");
                }
            });

            RunCase("同拍首尾都未碰到，实际相对运动穿过时命中", () =>
            {
                using var f = new AmberTickFixture(targetX: 450, targetZ: 371);
                f.Cast(SkillName.Amber_DoubleShot);
                f.StepTo(13); // 箭从 x=430 到 x=470；目标 z=371→376，仅拍内有交点。
                f.MoveTarget(376);
                f.StepTo(14);
                Expect(f.Sim.GetPosCm(f.Target).y == 376 && f.DamageTicks().SequenceEqual(new[] { 14 }),
                    "不能只测箭与人的拍末位置");
            });

            RunCase("友军不挡、首个敌方截停、50cm 溅射保留", () =>
            {
                using var f = new AmberTickFixture(targetX: 450);
                var ally = f.Spawn(0, UnitName.Kaeya, 250, 350);
                var splash = f.Spawn(1, UnitName.Kaeya, 427, 395);
                var rear = f.Spawn(1, UnitName.Kaeya, 650, 350);
                f.Cast(SkillName.Amber_DoubleShot);
                f.StepTo(40);
                Expect(f.DamageTicks().Length == 2 && f.DamageTicks(splash).Length == 2
                    && f.DamageTicks(ally).Length == 0 && f.DamageTicks(rear).Length == 0, "截停和溅射目标错误");
            });

            RunCase("双箭射程 600cm：625cm 恰在射程端接触，626cm 不命中", () =>
            {
                foreach (int distance in new[] { 625, 626 })
                {
                    using var f = new AmberTickFixture(targetX: 150 + distance);
                    int expected = distance == 625 ? 1 : 0; // 凯亚半径 25cm。
                    var predicted = f.Forecast(SkillName.Amber_DoubleShot);
                    Expect(predicted.Length == expected && (expected == 0 || predicted[0] == AmberTickFixture.Id(f.Target)),
                        $"{distance}cm：预判目标不符合射程边界");
                    f.Cast(SkillName.Amber_DoubleShot);
                    f.StepTo(40);
                    var ends = f.Commands(BattleCommandType.Effect)
                        .Where(c => c.Command.metadata == BattleCommand.EffectKindTickProjectileEnd).ToArray();
                    Expect(f.DamageTicks().Length == expected * 2 && ends.Length == 2
                        && ends.All(c => c.Command.hitX == 7500 && c.Command.hitY == 3500),
                        $"{distance}cm：箭必须在距起点 600cm 处结束，只有端点相切才命中");
                }
            });

            RunCase("相切同拍同刻，按 unitId 选首碰而不是快照顺序", () =>
            {
                using var f = new AmberTickFixture(targetX: 450, targetZ: 375);
                var other = f.Spawn(1, UnitName.Kaeya, 450, 325);
                var expected = new[] { AmberTickFixture.Id(f.Target), AmberTickFixture.Id(other) };
                Array.Sort(expected, StringComparer.Ordinal);
                var snapshot = f.Sim.TakeSnapshot(0);
                snapshot.units.Reverse();
                Expect(f.Forecast(SkillName.Amber_DoubleShot, snapshot).SequenceEqual(expected),
                    "预判必须先列稳定首碰，再列溅射目标");
                f.Cast(SkillName.Amber_DoubleShot);
                f.StepTo(14);
                Expect(f.Commands(BattleCommandType.Damage).Select(c => c.Command.targetUnitId).SequenceEqual(expected),
                    "正式判定在同一碰撞刻度上必须选择相同首碰");
            });

            RunCase("斜射溅射边界以逐拍接触点为准，不把全程当成一拍", () =>
            {
                using var f = new AmberTickFixture(targetX: 268, targetZ: 441);
                var splash = f.Spawn(1, UnitName.Kaeya, 201, 442);
                // 全程线段只取一次千分刻度会将接触点偏移 1mm，恰好漏算这次溅射。
                Expect(f.Forecast(SkillName.Amber_DoubleShot, aimX: 793, aimZ: 611)
                    .SequenceEqual(new[] { AmberTickFixture.Id(f.Target), AmberTickFixture.Id(splash) }), "斜射首碰与溅射预计命中");
                f.Cast(SkillName.Amber_DoubleShot, 793, 611);
                f.StepTo(10);
                var end = f.Commands(BattleCommandType.Effect)
                    .Single(c => c.Command.metadata == BattleCommand.EffectKindTickProjectileEnd);
                Expect(end.Command.hitX == 2482 && end.Command.hitY == 4257 && f.DamageTicks(splash).SequenceEqual(new[] { 10 }),
                    "预测必须与正式逐拍接触点及边界溅射相同");
            });

            RunCase("可见尸体挡箭，AI 不给尸体算收益但保留活体溅射", () =>
            {
                using var f = new AmberTickFixture(targetX: 450);
                f.Sim.ApplyDamage(f.Target, f.TargetStats.HP);
                Expect(f.Sim.ResolveDeaths(new[] { f.Target }).Count == 1, "夹具未建立尸体");
                var splash = f.Spawn(1, UnitName.Kaeya, 427, 395);
                var rear = f.Spawn(1, UnitName.Kaeya, 650, 350);
                Expect(f.Forecast(SkillName.Amber_DoubleShot).SequenceEqual(new[] { AmberTickFixture.Id(splash) }),
                    "尸体只能改变接触点，不能算进该次施放的收益");
                f.Cast(SkillName.Amber_DoubleShot);
                f.StepTo(40);
                Expect(f.DamageTicks(splash).Length == 2 && f.DamageTicks(rear).Length == 0,
                    "尸体应保留拦截及周边溅射");
            });

            RunCase("雾内拦截者不改变 AI 预判，但实战依然挡箭", () =>
            {
                using var f = new AmberTickFixture(fog: BattleFogMode.Skirmish);
                f.Sim.RevealFogCells(TeamType.A, new List<BattleCell> { f.Sim.GetPosition(f.Target) });
                var knownHits = f.Forecast(SkillName.Amber_DoubleShot);
                var hidden = f.Spawn(1, UnitName.Kaeya, 450, 350);
                Expect(!f.Sim.IsUnitVisibleTo(TeamType.A, hidden) && knownHits.SequenceEqual(new[] { AmberTickFixture.Id(f.Target) })
                    && f.Forecast(SkillName.Amber_DoubleShot).SequenceEqual(knownHits), "隐藏者不得改变已知目标或截停点");
                f.Cast(SkillName.Amber_DoubleShot);
                f.StepTo(40);
                Expect(f.DamageTicks(hidden).Length == 2 && f.DamageTicks().Length == 0, "迷雾不得过滤权威碰撞体");
            });

            RunCase("施法者移动不改线；虚空统一截断两箭、预警和四波", () =>
            {
                // Isolate detached geometry from v6's cast lock.
                using var f = new AmberTickFixture(format: ReplayHeaderLine.TickSkillHitsFormat);
                f.Sim.Map.SetTile(4, 3, TileType.None);
                Expect(f.Forecast(SkillName.Amber_DoubleShot).Length == 0
                    && f.Forecast(SkillName.Amber_ArrowRain).Length == 0, "两种预判都不得跨虚空命中");
                f.Sim.ApplyEnergy(f.Caster, 30);
                f.Cast(SkillName.Amber_DoubleShot);
                f.Cast(SkillName.Amber_ArrowRain);
                f.Move(f.Caster, AmberTickFixture.P1, 390);
                f.StepTo(40);
                var endpoints = f.Commands(BattleCommandType.Effect).Where(c =>
                    c.Command.metadata == BattleCommand.EffectKindTickProjectileEnd
                    || c.Command.metadata == BattleCommand.EffectKindTickLineWarning
                    || c.Command.metadata == BattleCommand.EffectKindTickLineImpact).ToArray();
                Expect(f.Sim.GetPosCm(f.Caster).y == 390 && endpoints.Length == 7
                    && endpoints.All(c => c.Command.originX == 150 && c.Command.originZ == 350
                        && c.Command.hitX == 4000 && c.Command.hitY == 3500)
                    && f.DamageTicks().Length == 0, "所有终点停在虚空边界且空洞另一端不受击");
            });

            RunCase("箭雨宽 100cm、长 600cm：直角边界命中、越过任何一边不命中", () =>
            {
                foreach (var (x, z, ax, az, hits) in new[]
                {
                    (500, 299, 1000, 0, false), (500, 300, 1000, 0, true),
                    (500, 400, 1000, 0, true), (500, 401, 1000, 0, false),
                    (100, 350, 1000, 0, false), (150, 400, 1000, 0, true), // 越过起点与起点角。
                    (750, 400, 1000, 0, true), (751, 350, 1000, 0, false), // 终点角与旧半圆内。
                    (740, 470, 960, 280, true), (750, 525, 960, 280, false), // 斜向终点角与旧半圆内。
                })
                foreach (bool onTick in new[] { false, true })
                {
                    using var f = new AmberTickFixture(targetX: x, targetZ: z);
                    f.Sim.TickSkillHitsEnabled = onTick;
                    var skill = f.Caster.Skills.Single(s => s.RawData?.skillID == SkillName.Amber_ArrowRain).RawData;
                    var aim = new SkillAimPreview<UnitState>(skill, tickSkillHitsEnabled: onTick);
                    Expect(aim.LineWidthMm == 1000 && aim.RangeCm == 600, "瞄准带应读取 100cm 宽和 600cm 射程");
                    var forecast = f.Forecast(SkillName.Amber_ArrowRain, aimX: ax, aimZ: az);
                    Expect(forecast.SequenceEqual(hits ? new[] { AmberTickFixture.Id(f.Target) } : Array.Empty<string>()),
                        $"目标 ({x},{z})、方向 ({ax},{az})：预判未按矩形边界判定");
                    f.Sim.ApplyEnergy(f.Caster, 30);
                    f.Cast(SkillName.Amber_ArrowRain, ax, az);
                    if (onTick)
                    {
                        var warning = f.Commands(BattleCommandType.Effect).Single(c =>
                            c.Command.metadata == BattleCommand.EffectKindTickLineWarning).Command;
                        Expect(warning.value == aim.LineWidthMm && warning.hitX == 1500 + ax * 6 && warning.hitY == 3500 + az * 6,
                            "预警宽度和终点应与瞄准和实际判定同源");
                    }
                    f.StepTo(31);
                    var hitTicks = onTick ? new[] { 22, 25, 28, 31 } : new[] { 0, 0, 0, 0 };
                    Expect(f.DamageTicks().SequenceEqual(hits ? hitTicks : Array.Empty<int>()),
                        $"目标 ({x},{z})、方向 ({ax},{az})、逐拍={onTick}：实战命中范围与预判不一致");
                }
            });

            RunCase("固定宽度不随体型扩张；未声明宽度的近战仍检测受击圆", () =>
            {
                var map = RainTestMap();
                var line = new TickSkillGeometry.Line(map, new Vector2Int(1500, 3500), new Vector2Int(1000, 0),
                    new TickSkillGeometry.LineSpec(new SkillTimelineClip { maxRange = 600, hitDiameter = 1 }, true));
                foreach (int radius in new[] { 175, 250, 400 })
                    Expect(line.HitsBurstTarget(new Vector2Int(7500, 4000), radius)
                        && !line.HitsBurstTarget(new Vector2Int(7510, 3500), radius)
                        && !line.HitsBurstTarget(new Vector2Int(5000, 4010), radius),
                        $"受击半径 {radius}mm 不应扩张固定矩形");
                var melee = new TickSkillGeometry.Line(map, new Vector2Int(1500, 3500), new Vector2Int(1000, 0),
                    new TickSkillGeometry.LineSpec(new SkillTimelineClip { maxRange = 150 }, true));
                Expect(melee.HitsBurstTarget(new Vector2Int(3250, 3500), 250)
                    && !melee.HitsBurstTarget(new Vector2Int(3260, 3500), 250),
                    "未声明固定宽度的技能仍应保留端点与受击圆相切判定");
            });

            RunCase("箭雨表现读正确的施放拍与释放速度，尾箭不越过下一波", () =>
            {
                foreach (int speed in new[] { -50, 0, 100 })
                {
                    using var f = new AmberTickFixture();
                    f.StepTo(7);
                    f.CasterStats.SetBaseValue(StatType.AttackSpeed, speed);
                    f.Sim.ApplyEnergy(f.Caster, 30);
                    f.Cast(SkillName.Amber_ArrowRain);
                    var cast = f.Commands(BattleCommandType.SkillCast).Single(c => c.Command.value == (int)SkillName.Amber_ArrowRain);
                    var warning = f.Commands(BattleCommandType.Effect).Single(c => c.Command.metadata == BattleCommand.EffectKindTickLineWarning);
                    var skill = f.Caster.Skills.Single(s => s.RawData?.skillID == SkillName.Amber_ArrowRain).RawData;
                    var judgment = SkillTimelineQuery.JudgmentClips(skill.timeline, SkillJudgmentKind.LineBurst).Single();
                    var release = skill.timeline.clips.Single(c => c.trackType == SkillTrackType.Sfx && c.cueName == ArrowRainVfxPlan.ReleaseCue);
                    var plan = new ArrowRainVfxPlan.Cadence(judgment, skill.GetInt(SkillParamKey.DamageCount, 1), cast.Tick,
                        cast.Command.castRate, release.startTime, ArrowRainVfxPlan.DefaultLeadSeconds, ArrowRainVfxPlan.DefaultTailSeconds);
                    f.StepTo(warning.Command.lastImpactTick);
                    Expect(cast.Tick == 7 && cast.Command.castRate == BattleMetrics.ReleaseSpeedPerMille(speed)
                        && plan.ImpactTicks.SequenceEqual(f.Effects(BattleCommand.EffectKindTickLineImpact)),
                        $"释放速度 {speed}：表现波次必须追随实际命中拍");
                    float releaseTick = cast.Tick + release.startTime * BattleMetrics.TicksPerSecond * 1000f / cast.Command.castRate;
                    for (int i = 0; i < plan.ImpactTicks.Length; i++)
                    {
                        float launch = plan.ImpactTicks[i] - plan.LeadOf(i);
                        Expect(launch >= releaseTick - 0.001f && launch < plan.ImpactTicks[i], "下落必须位于松弦之后、确认之前");
                        if (i + 1 == plan.ImpactTicks.Length) continue;
                        int gap = plan.ImpactTicks[i + 1] - plan.ImpactTicks[i];
                        Expect(gap > 0 ? plan.TailOf(i) < gap : plan.TailOf(i) == 0f, "尾箭侵入下一波");
                    }
                }
                var rapid = new SkillTimelineClip { startTime = 1.1f, hitInterval = 0.01f };
                var sameTick = new ArrowRainVfxPlan.Cadence(rapid, 4, 0, 2000, 0.9f, 0.3f, 0.05f);
                Expect(sameTick.ImpactTicks[1] == sameTick.ImpactTicks[2] && sameTick.TailOf(1) == 0f,
                    "命中并拍时中间波不得再加错峰尾箭");
            });

            RunCase("预警填充跟随实际首波；未确认不落地，首波后不重置", () =>
            {
                foreach (int rate in new[] { 500, 1000, 2000 })
                {
                    const int cast = 7;
                    var clip = new SkillTimelineClip { startTime = 1.1f, hitInterval = 0.15f };
                    var cadence = new ArrowRainVfxPlan.Cadence(clip, 4, cast, rate, 0.9f, 0.3f, 0.05f);
                    int first = cadence.ImpactTicks[0];
                    var start = LineWarningVfxPlan.Sample(cadence, cast, 0, int.MinValue);
                    var half = LineWarningVfxPlan.Sample(cadence, (cast + first) * 0.5f, 0, int.MinValue);
                    var stalled = LineWarningVfxPlan.Sample(cadence, first + 100, 0, int.MinValue);
                    Expect(start.Charge == 0f && Mathf.Abs(half.Charge - 0.5f) < 0.00001f
                        && start.NextImpactTick == first && stalled.Charge == LineWarningVfxPlan.UnconfirmedChargeLimit
                        && stalled.Confirmed == 0 && stalled.Pulse == 0f,
                        $"释放速度 {rate}：填充应线性，卡顿不能冒充命中");
                    for (int i = 0; i < 4; i++)
                    {
                        int tick = cadence.ImpactTicks[i];
                        var hit = LineWarningVfxPlan.Sample(cadence, tick, i + 1, tick);
                        var quiet = LineWarningVfxPlan.Sample(cadence, tick + 2, i + 1, tick);
                        Expect(hit.Charge == 1f && hit.Pulse == 1f && hit.Confirmed == i + 1
                            && quiet.Charge == 1f && quiet.Pulse == 0f
                            && hit.NextImpactTick == (i < 3 ? cadence.ImpactTicks[i + 1] : int.MaxValue),
                            "只有确认波次会提亮，后续波次前不能清空红底");
                    }
                    var paused = LineWarningVfxPlan.Sample(cadence, (cast + first) * 0.5f, 0, int.MinValue);
                    Expect(paused.Charge == half.Charge && paused.Urgency == half.Urgency,
                        "表现时钟不变时预警不得自行推进");
                }
                var fallback = LineWarningVfxPlan.Sample(null, 0, 0, int.MinValue);
                Expect(fallback.Charge == 1f && fallback.NextImpactTick == int.MaxValue && fallback.Pulse == 0f,
                    "无波次资料时保留静态范围，不编造倒计时或闪光");
                Expect(Resources.Load<Shader>("Materials/SkillLineWarning") != null, "落箭预警着色器应随 Resources 入包");
            });

            RunCase("重叠预警共享透明度预算，最近威胁突出但其余边界仍在", () =>
            {
                for (int count = 1; count <= 64; count++)
                {
                    var primary = LineWarningVfxPlan.OverlapWeights(count, true);
                    var other = LineWarningVfxPlan.OverlapWeights(count, false);
                    Expect(Mathf.Abs(primary.x + other.x * (count - 1) - 1f) < 0.00001f
                        && primary.y + other.y * (count - 1) <= 1.40001f
                        && primary.y >= other.y && other.y > 0f,
                        $"{count} 个预警叠放时不应糊成实色块或抹掉次要边界");
                }
            });

            RunCase("箭雨落点覆盖两侧，不排成等距线、不越出虚空截断，四波可重现", () =>
            {
                var map = RainTestMap();
                var start = new Vector2Int(11500, 11500);
                foreach (var delta in new[] { new Vector2Int(6000, 0), new Vector2Int(0, -6000),
                    new Vector2Int(4800, 3600), new Vector2Int(-3600, 4800), new Vector2Int(-6000, 0) })
                {
                    var axis = ((Vector2)delta).normalized;
                    var side = new Vector2(-axis.y, axis.x);
                    var origin = (Vector2)start / TickSkillGeometry.CellMm;
                    Vector2[] previous = null;
                    for (int wave = 0; wave < 4; wave++)
                    {
                        var arrows = ArrowRainVfxPlan.Scatter(map, start, start + delta, 1000, 19, wave, ArrowRainVfxPlan.DefaultDensity);
                        var points = arrows.Select(a => a.Position).ToArray();
                        var across = points.Select(p => Vector2.Dot(p - origin, side)).ToArray();
                        var along = points.Select(p => Vector2.Dot(p - origin, axis)).ToArray();
                        var gaps = along.Skip(1).Zip(along, (next, prior) => next - prior).ToArray();
                        Expect(points.Length == 18 && across.All(a => Math.Abs(a) <= 0.5f)
                            && across.Min() < -0.3f && across.Max() > 0.3f && along.All(a => a > 0f && a < 6f)
                            && gaps.Max() > gaps.Min() * 1.5f, "六格满程每波应散落两侧，不能恢复到中心线或等间隔");
                        Expect(arrows.Any(a => a.Tail > 0f) && arrows.Any(a => a.Tail == 0f)
                            && arrows.Min(a => a.Lead) < arrows.Max(a => a.Lead), "应该有主落点和错峰尾箭，且不是齐刷刷入场");
                        var again = ArrowRainVfxPlan.Scatter(map, start, start + delta, 1000, 19, wave, ArrowRainVfxPlan.DefaultDensity);
                        Expect(again.Select(a => a.Position).SequenceEqual(points) && (previous == null || !previous.SequenceEqual(points)),
                            "同波可重现，相邻波次不能复用同一组坐标");
                        previous = points;
                    }
                }

                var nearBank = new Vector2Int(11500, 11150);
                for (int x = 11; x < 16; x++) map.SetTile(x, 10, TileType.None);
                map.SetTile(15, 11, TileType.None);
                var clipped = TickSkillGeometry.Trace(map, nearBank, nearBank + new Vector2Int(6000, 0));
                var shore = ArrowRainVfxPlan.Scatter(map, nearBank, clipped, 1000, 19, 0, 100f);
                Expect(clipped.x == 15000 && shore.Count > 0 && shore.Count <= ArrowRainVfxPlan.MaxArrowsPerWave
                    && shore.All(a => a.Position.x < 15f && map.HasTile(a.Cell.x, a.Cell.y))
                    && ArrowRainVfxPlan.Scatter(map, nearBank, nearBank, 1000, 19, 0, 3f).Count == 0,
                    "落点必须留在截断前的有效格，且密度有上限");
            });

            RunCase("等待命中确认时箭尖保持在表面上方，斜落向下加速", () =>
            {
                float late = ArrowRainVfxPlan.AirProgress(26f, 18f, 22f);
                float early = ArrowRainVfxPlan.AirProgress(19f, 18f, 22f);
                Expect(late < 1f && ArrowRainVfxPlan.FallAt(late) < 1f && early > 0f && early < late
                    && ArrowRainVfxPlan.FallSpeedAt(late) > ArrowRainVfxPlan.FallSpeedAt(early),
                    "本地计时到点不等于触地；已播的下落距离应逐步增加");
            });

            RunCase("四波各读实际位置；首波才融冰、破雾和暴露", () =>
            {
                using var f = new AmberTickFixture(targetZ: 405, fog: BattleFogMode.Skirmish);
                var ice = new BattleCell(5, 3);
                var nonB = new BattleCell(2, 3);
                f.Sim.Map.SetTile(ice.x, ice.y, TileType.ThinIce);
                f.EnableScouting();
                f.Sim.ApplyEnergy(f.Caster, 30);
                int hp = f.TargetStats.HP;
                f.Cast(SkillName.Amber_ArrowRain);
                Expect(f.CasterStats.Energy == 0 && f.Sim.SkillCdRemainTicks(f.CasterId, SkillType.Burst)
                    == BattleMetrics.BurstCooldownTicks && f.Effects(BattleCommand.EffectKindTickLineWarning).SequenceEqual(new[] { 0 }),
                    "施放时出预警、扣费并开 CD");
                f.StepTo(21);
                Expect(f.TargetStats.HP == hp && !f.Exposed && !f.Sim.IsFogExplored(TeamType.A, ice)
                    && f.Sim.Map.GetTile(ice.x, ice.y) == TileType.ThinIce, "预警期不应有命中副作用");
                f.MoveTarget(400);
                f.StepTo(22); // 从带外走到 50cm 边界。
                Expect(f.TargetStats.HP < hp && f.Exposed && f.Sim.IsFogExplored(TeamType.A, ice)
                    && !f.Sim.IsFogExplored(TeamType.B, nonB) && f.Sim.Map.GetTile(ice.x, ice.y) == TileType.Water,
                    $"首波应命中并融冰/破雾：位置={f.Sim.GetPosCm(f.Target)}，HP={f.TargetStats.HP}/{hp}，"
                    + $"暴露={f.Exposed}，探索={f.Sim.IsFogExplored(TeamType.A, ice)}/{f.Sim.IsFogExplored(TeamType.B, nonB)}，"
                    + $"地形={f.Sim.Map.GetTile(ice.x, ice.y)}");
                f.MoveTarget(405);
                f.StepTo(25);
                f.MoveTarget(400);
                f.StepTo(28);
                f.MoveTarget(405);
                f.StepTo(31);
                Expect(f.Effects(BattleCommand.EffectKindTickLineImpact).SequenceEqual(new[] { 22, 25, 28, 31 })
                    && f.DamageTicks().SequenceEqual(new[] { 22, 28 })
                    && f.Commands(BattleCommandType.TerrainChange).Any(c => c.Tick == 22 && c.Command.cell.Equals(ice)),
                    "四波时间、单波命中、融冰命令不一致");
            });

            RunCase("房主、客机与输入重演夹具：逐拍状态和命令一致", VerifyAmberTickSync);
            RunCase("关闭逐拍开关的内部夹具仍在施放时判定", () =>
            {
                for (int version = 2; version < ReplayHeaderLine.TickSkillHitsFormat; version++)
                {
                    using var f = new AmberTickFixture(format: version, replay: true);
                    int hp = f.TargetStats.HP;
                    f.Cast(SkillName.Amber_DoubleShot);
                    Expect(f.TargetStats.HP < hp && f.DamageTicks().SequenceEqual(new[] { 0, 0 })
                        && f.Wire.Segments.All(s => !s.tickImpact), $"夹具 {version} 必须保留旧即时伤害命令");
                    f.StepTo(40);
                    Expect(!f.Commands(BattleCommandType.Effect).Any(c =>
                        c.Command.metadata == BattleCommand.EffectKindTickProjectileLaunch), $"夹具 {version} 不应排新弹道");
                }
            });
            report.Append(failures == 0 ? $"\nPASS：{cases}/{cases}" : $"\nFAIL：{failures}/{cases} 项不通过");
            return report.ToString();
        }

        private static BattleMapData RainTestMap()
        {
            const int size = 24;
            return new BattleMapData { width = size, height = size, tiles = Enumerable.Repeat((int)TileType.Plain, size * size).ToList() };
        }

        private static void VerifyAmberTickSync()
        {
            const int format = ReplayHeaderLine.TickSkillHitsFormat;
            using var host = new AmberTickFixture(format: format, networked: true);
            using var client = new AmberTickFixture(format: format, networked: true, host: false);
            using var replay = new AmberTickFixture(format: format, networked: true, replay: true);
            foreach (var f in new[] { host, client, replay }) f.Sim.ApplyEnergy(f.Caster, 30);
            host.Cast(SkillName.Amber_DoubleShot); // 施放拍是 2，而不是提交拍 0。
            host.Cast(SkillName.Amber_ArrowRain);
            for (int tick = 1; tick <= 42; tick++)
            {
                if (tick == 9)
                {
                    Expect(client.Flow.CurrentTick == 8, "防守指令必须晚于首箭起飞");
                    client.MoveTarget(405);
                    Expect(host.Flow.ReceiveInputCommand(client.Wire.LastInputCommand, AmberTickFixture.P2), "房主未接纳走位");
                }
                if (tick == 25) host.MoveTarget(350);
                Expect(StepBothTo(host.Flow, host.Wire, client.Flow, tick), $"同步推进失败 tick={tick}");
                var batch = JsonUtility.FromJson<InputBatchMessage>(JsonUtility.ToJson(host.Wire.FindBatch(tick)));
                Expect(replay.Flow.StepReplay(batch) && SameState(host.Sim, client.Sim)
                    && SameState(host.Sim, replay.Sim), $"状态或在途队列 hash 漂移 tick={tick}");
            }
            Expect(client.Wire.LastHashReport?.tick == 40, "客机应上报含逐拍技能的秒拍 hash");
            host.Flow.ReceiveHashReport(client.Wire.LastHashReport);
            Expect(host.Flow.LastDesyncTick < 0, "房主 hash 比对未通过");
            Expect(host.DamageTicks().SequenceEqual(new[] { 27, 30, 33, 36 }), "走位输入未改变预期命中集合");
            foreach (var f in new[] { client, replay })
            {
                string diff = DiffSegments(host.Wire.Segments, f.Wire.Segments);
                Expect(diff.StartsWith("PASS", StringComparison.Ordinal), diff);
            }
        }

        private static void Expect(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class AmberTickFixture : IDisposable
        {
            internal const string P1 = BattleDebugPlayerIds.P1, P2 = BattleDebugPlayerIds.P2;
            private readonly GameObject _root;
            private readonly List<ReplayPlayerLine> _players;
            private readonly bool _replay;
            internal readonly RTSFlowController Flow;
            internal readonly BatchRecordingTransport Wire = new BatchRecordingTransport();
            internal readonly Dictionary<int, List<ActionData>> ReplayAiActions = new Dictionary<int, List<ActionData>>();
            internal readonly BattleSimState Sim;
            internal readonly Unit Caster, Target;
            internal string CasterId => Id(Caster);
            internal UnitStats CasterStats => Caster.GetUnitComponent<UnitStats>();
            internal UnitStats TargetStats => Target.GetUnitComponent<UnitStats>();
            internal bool Exposed => Target.Buffs.Any(b => b.Type == BuffType.VisionExposed);

            internal AmberTickFixture(int targetX = 750, int targetZ = 350, BattleFogMode fog = BattleFogMode.None,
                int format = ReplayHeaderLine.DeckRotationFormat - 1, bool networked = false, bool host = true, bool replay = false,
                bool fineTerrain = false)
            {
                _root = new GameObject("AmberTickFixture") { hideFlags = HideFlags.HideAndDontSave };
                try
                {
                    _replay = replay;
                    var map = new BattleMapData { width = 16, height = 7 };
                    for (int i = 0; i < map.width * map.height; i++) map.tiles.Add((int)TileType.Plain);
                    if (fineTerrain)
                        map.terrainTiles = Enumerable.Repeat((int)TileType.Plain,
                            map.tiles.Count * CellMetrics.TerrainCellsPerChunk * CellMetrics.TerrainCellsPerChunk).ToList();
                    ReplayPlayerLine Player(string id, TeamType team, int spawnX, int spawnY) => new ReplayPlayerLine
                    {
                        playerId = id, team = (int)team, spawnX = spawnX, spawnY = spawnY, moraIncomePercent = 100,
                        hand = new List<HandCard> { new HandCard(new CardId(ItemName.Stamina), 60) },
                    };
                    _players = new List<ReplayPlayerLine> { Player(P1, TeamType.A, 0, 0), Player(P2, TeamType.B, 15, 6) };
                    Sim = BuildSimFromHeader(new ReplayHeaderLine { seed = 131, players = _players,
                        formatVersion = format, fogMode = (int)fog, isNetworked = networked }, _root, map);
                    Caster = Spawn(0, UnitName.Amber, 150, 350);
                    Target = Spawn(1, UnitName.Kaeya, targetX, targetZ);
                    CasterStats.SetBaseValue(StatType.AttackSpeed, 0);
                    CasterStats.SetBaseValue(StatType.VisionRange, 100);
                    Sim.ApplyEnergy(Caster, -CasterStats.Energy);
                    Flow = _root.AddComponent<RTSFlowController>();
                    if (replay) Flow.BindReplay(Sim, Wire, networked, ReplayAiActions, null);
                    else Flow.Bind(Sim, Wire, isHost: host, isNetworked: networked);
                    Flow.StartBattle();
                }
                catch
                {
                    UnityEngine.Object.DestroyImmediate(_root);
                    throw;
                }
            }

            internal Unit Spawn(int player, UnitName name, int x, int z)
            {
                var unit = SpawnFixture(Sim, _players[player], name, BattleCell.FromCm(x, z));
                unit.TierOverrideStars = 5; // No autonomous movement/casts in these player-input fixtures.
                var stats = unit.GetUnitComponent<UnitStats>();
                stats.SetCapacityValue(StatType.HP, 2000);
                stats.SetBaseValue(StatType.MoveSpeed, 100);
                stats.SetBaseValue(StatType.VisionRange, 100);
                Sim.SetPosCm(unit, x, z);
                return unit;
            }

            internal void EnableScouting()
            {
                Caster.ConstellationLevel = 2;
                Caster.ConstellationChoices.Add((int)SkillName.Amber_C1B_KeenSenses);
                Caster.ConstellationChoices.Add((int)SkillName.Amber_C2A_FogScouting);
            }

            internal void Cast(SkillName skill, int aimX = 1000, int aimZ = 0, bool buffered = false,
                Unit caster = null, string playerId = P1, string targetUnitId = null)
            {
                caster ??= Caster;
                int slot = caster.Skills.FindIndex(s => s.RawData?.skillID == skill);
                Expect(slot >= 0, $"缺少技能 {skill}");
                Submit(new ActionData { playerId = playerId, unitId = Id(caster), actionType = ActionType.Skill,
                    skillIndex = slot, aimX = aimX, aimZ = aimZ, bufferSkill = buffered, targetUnitId = targetUnitId });
            }

            internal void CancelBufferedSkill() => Submit(new ActionData { playerId = P1, actionType = ActionType.CancelSkillBuffer });

            internal string[] Forecast(SkillName skill, BattleSnapshot snapshot = null, int aimX = 1000, int aimZ = 0,
                Unit caster = null)
            {
                caster ??= Caster;
                var data = caster.Skills.Find(s => s.RawData?.skillID == skill)?.RawData;
                Expect(data != null, $"缺少技能 {skill}");
                return BattleHeuristics.PredictAimTargets(Sim, snapshot ?? Sim.TakeSnapshot(Sim.CurrentSecond),
                        caster.GetUnitComponent<UnitIdentity>().Team, caster, data, aimX, aimZ)
                    .Select(target => target.unitId).ToArray();
            }

            internal void MoveTarget(int z) => Move(Target, P2, z);

            internal void Move(Unit unit, string playerId, int z) => MoveTo(unit, playerId, Sim.GetPosCm(unit).x, z);

            internal void MoveTo(Unit unit, string playerId, int x, int z) => Submit(new ActionData { playerId = playerId,
                unitId = Id(unit), actionType = ActionType.Move, targetX = x, targetZ = z });

            internal void Hold(Unit unit, string playerId, int x, int z, bool release = false) => Submit(new ActionData
            {
                playerId = playerId, unitId = Id(unit), actionType = ActionType.Move,
                moveContinuous = true, releaseMoveControl = release, aimX = x, aimZ = z,
            });

            private void Submit(ActionData action)
            {
                action.submitTick = Flow.CurrentTick;
                action.turnNumber = Flow.CurrentSecond;
                Expect(_replay ? Flow.ApplyReplaySubmit(action) : Flow.OnSubmitAction(action), $"输入未受理：{action.actionType}");
            }

            internal void StepTo(int tick)
            {
                while (Flow.CurrentTick < tick)
                    Expect(_replay ? Flow.StepReplay(null) : Tick(Flow), $"无法推进到 tick={tick}");
            }

            internal IEnumerable<(int Tick, BattleCommand Command)> Commands(BattleCommandType type)
                => Wire.Segments.SelectMany(s => s.commands.Where(c => c.type == type).Select(c => (s.startTick, c)));

            internal int[] DamageTicks(Unit target = null) => Commands(BattleCommandType.Damage)
                .Where(c => c.Command.targetUnitId == Id(target ?? Target)).Select(c => c.Tick).ToArray();

            internal int[] Effects(int kind) => Commands(BattleCommandType.Effect)
                .Where(c => c.Command.metadata == kind).Select(c => c.Tick).ToArray();

            internal static string Id(Unit unit) => unit.GetUnitComponent<UnitIdentity>().UnitID;

            public void Dispose() => UnityEngine.Object.DestroyImmediate(_root);
        }
    }
}
