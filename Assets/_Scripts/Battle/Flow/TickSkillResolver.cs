using System;
using System.Collections.Generic;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    /// <summary>可走位规避的技能：施放只登记时轮；逐拍扫描实际位移，接触后才编译 OnHit。</summary>
    internal static class TickSkillResolver
    {
        internal sealed class Request : BattleEffect
        {
            internal readonly ActionData Action;
            internal readonly SkillConfig.SkillData Skill;
            internal readonly Vector2Int OriginCm, Aim;
            internal readonly int Rate;

            internal Request(ActionData action, SkillConfig.SkillData skill, int x, int z, Vector2Int aim, int rate)
            {
                Action = new ActionData { playerId = action.playerId, unitId = action.unitId,
                    skillIndex = action.skillIndex, direction = action.direction, aimX = action.aimX, aimZ = action.aimZ };
                Skill = skill;
                OriginCm = new Vector2Int(x, z);
                Aim = aim;
                Rate = rate;
            }
        }

        internal sealed class Cast
        {
            internal Request Request;
            internal TeamType Team;
            internal ElementType Element;
            internal int AttackPercent, AoeMm;
            internal bool GrantedHitEnergy;
            internal readonly List<Pulse> Pulses = new List<Pulse>();
        }

        internal sealed class Pulse
        {
            internal int Id, DueTick, HeightMm;
            internal int WarningId, LastImpactTick;
            internal bool Done;
            internal TickSkillGeometry.Line Line;
            internal List<BattleCell> LineCells;
            internal bool IsProjectile => Line.Spec.IsProjectile;
        }

        private readonly struct Target
        {
            internal readonly string Id;
            internal readonly TeamType Team;
            internal readonly Vector2Int Before, After;
            internal readonly int RadiusMm;
            internal readonly BattleSimState.MovementTrace Trace;

            internal Target(string id, TeamType team, Vector2Int before, Vector2Int after, int radiusMm,
                BattleSimState.MovementTrace trace)
            {
                Id = id;
                Team = team;
                Before = before;
                After = after;
                RadiusMm = radiusMm;
                Trace = trace;
            }

            internal Vector2Int At(int fraction) => Trace != null && Trace.Points.Count > 2
                ? Trace.PositionMmAt(fraction) : TickSkillGeometry.At(Before, After, fraction);
        }

        internal static void Schedule(BattleSimState sim, List<BattleEffect> effects, List<BattleCommand> commands)
        {
            for (int index = 0; index < effects.Count; index++)
            {
                if (!(effects[index] is Request request)) continue;
                effects.RemoveAt(index--);
                var cast = new Cast
                {
                    Request = request, Team = sim.GetTeamOf(request.Action.playerId),
                    Element = SkillHitResolver.SkillElementOf(sim.GetUnit(request.Action.unitId), request.Skill),
                    AttackPercent = request.Skill.GetInt(SkillParamKey.Damage, 100),
                    AoeMm = TickSkillGeometry.SplashMmOf(request.Skill),
                };
                int count = request.Skill.GetInt(SkillParamKey.DamageCount, 1);
                if (count <= 0) continue;
                var clips = TickSkillGeometry.JudgmentClips(request.Skill.timeline, out bool isBurst);
                var start = request.OriginCm * 10;
                foreach (var clip in clips)
                {
                    var spans = isBurst ? new List<TickSkillGeometry.CellSpan>() : null;
                    var spec = new TickSkillGeometry.LineSpec(clip, isBurst);
                    var line = new TickSkillGeometry.Line(sim.Map, start, request.Aim, spec, spans);
                    var cells = spans?.ConvertAll(s => s.Cell);
                    int lastTick = sim.CurrentTick + BattleMetrics.ReleaseTimelineTicks(clip.startTime + clip.hitInterval * (count - 1), request.Rate);
                    int warningId = isBurst ? sim.NextTickSkillId + 1 : 0;
                    for (int i = 0; i < count; i++)
                    {
                        var pulse = new Pulse
                        {
                            Id = ++sim.NextTickSkillId,
                            DueTick = sim.CurrentTick + BattleMetrics.ReleaseTimelineTicks(clip.startTime + clip.hitInterval * i, request.Rate),
                            HeightMm = Mathf.RoundToInt(clip.projectileHeight * 1000f),
                            Line = line, LineCells = cells,
                            WarningId = warningId, LastImpactTick = lastTick,
                        };
                        cast.Pulses.Add(pulse);
                        if (isBurst && i == 0)
                        {
                            var warning = Visual(cast, pulse, BattleCommand.EffectKindTickLineWarning, line.End);
                            warning.value = spec.DiameterMm;
                            commands.Add(warning);
                        }
                    }
                }
                if (cast.Pulses.Count > 0) sim.TickSkillCasts.Add(cast);
            }
        }

        internal static bool HasDuePulse(BattleSimState sim)
        {
            foreach (var cast in sim.TickSkillCasts)
                foreach (var pulse in cast.Pulses)
                    if (!pulse.Done && pulse.DueTick <= sim.CurrentTick) return true;
            return false;
        }

        internal static void CancelDefeatedCasts(BattleSimState sim, List<BattleCommand> commands)
        {
            var casts = sim.TickSkillCasts;
            for (int i = casts.Count - 1; i >= 0; i--)
            {
                var cast = casts[i];
                if (!sim.IsPlayerEliminated(cast.Request.Action.playerId)) continue;
                int canceledWarning = 0;
                foreach (var pulse in cast.Pulses)
                {
                    if (pulse.Done) continue;
                    if (pulse.IsProjectile ? pulse.DueTick > sim.CurrentTick : pulse.WarningId == canceledWarning) continue;
                    if (!pulse.IsProjectile) canceledWarning = pulse.WarningId;
                    commands.Add(Visual(cast, pulse, BattleCommand.EffectKindTickCastCancel, Vector2Int.zero));
                }
                casts.RemoveAt(i);
            }
        }

        internal static Dictionary<string, Vector2Int> CaptureBeforeMove(BattleSimState sim)
        {
            if (sim.CombatRevisionEnabled && sim.SweptMovementEnabled) return null;
            foreach (var cast in sim.TickSkillCasts)
                foreach (var pulse in cast.Pulses)
                    if (pulse.IsProjectile && !pulse.Done && pulse.DueTick < sim.CurrentTick)
                    {
                        var positions = new Dictionary<string, Vector2Int>(sim.Units.Count);
                        foreach (var pair in sim.SortedUnits())
                            if (pair.Value != null) positions.Add(pair.Key, sim.GetPosCm(pair.Value) * 10);
                        return positions;
                    }
            return null;
        }

        internal static void Advance(BattleSimState sim, Dictionary<string, Vector2Int> beforeMove,
            List<BattleEffect> effects, List<BattleCommand> commands)
        {
            var targets = new List<Target>(sim.Units.Count);
            foreach (var pair in sim.SortedUnits())
            {
                var unit = pair.Value;
                var identity = unit?.GetUnitComponent<UnitIdentity>();
                if (identity == null) continue;
                var after = sim.GetPosCm(unit) * 10;
                var trace = sim.CombatRevisionEnabled && sim.SweptMovementEnabled ? sim.MovementTraceOf(pair.Key) : null;
                if (trace != null && trace.Points[trace.Points.Count - 1] * 10 != after) trace = null;
                var before = trace != null ? trace.Points[0] * 10
                    : beforeMove != null && beforeMove.TryGetValue(pair.Key, out var p) ? p : after;
                targets.Add(new Target(pair.Key, identity.Team, before, after,
                    TickSkillGeometry.RadiusMm(BattleMetrics.CylinderDiameterOf(unit)), trace));
            }

            var contacts = new List<(int Fraction, Cast Cast, Pulse Pulse, Vector2Int Point, List<Target> Hits)>();
            foreach (var cast in sim.TickSkillCasts)
                foreach (var pulse in cast.Pulses)
                {
                    if (pulse.Done || pulse.DueTick > sim.CurrentTick) continue;
                    if (pulse.IsProjectile)
                    {
                        var hits = AdvanceProjectile(sim.CurrentTick, cast, pulse, targets,
                            commands, out var point, out int fraction);
                        if (hits != null) contacts.Add((fraction, cast, pulse, point, hits));
                    }
                    else
                    {
                        pulse.Done = true;
                        var hits = new List<Target>();
                        if (pulse.Line.LengthMm > 0)
                            foreach (var unit in targets)
                                if (unit.Team != cast.Team && pulse.Line.HitsBurstTarget(unit.After, unit.RadiusMm))
                                    hits.Add(unit);
                        contacts.Add((TickSkillGeometry.Fraction, cast, pulse, pulse.Line.End, hits));
                    }
                }

            // 一拍内的接触按接触时刻顺序消耗附着，时间相同用排程号稳定定序。
            contacts.Sort((a, b) => a.Fraction != b.Fraction ? a.Fraction.CompareTo(b.Fraction) : a.Pulse.Id.CompareTo(b.Pulse.Id));
            BattleSnapshot snapshot = null; // 空飞/空落不拷贝手牌、资源点等全场快照。
            Dictionary<BattleCell, TileType> terrainAtContact = null;
            foreach (var contact in contacts)
            {
                var cast = contact.Cast;
                var pulse = contact.Pulse;
                var request = cast.Request;
                if (cast.Element == ElementType.Cryo || cast.Element == ElementType.Pyro)
                    terrainAtContact ??= new Dictionary<BattleCell, TileType>();
                if (!pulse.IsProjectile)
                {
                    EffectCompiler.AppendLineTerrain(sim, cast.Element, pulse.LineCells, 0f, effects, terrainAtContact);
                    var impact = Visual(cast, pulse, BattleCommand.EffectKindTickLineImpact, pulse.Line.End);
                    if (pulse.Id == pulse.WarningId
                        && EffectCompiler.ShouldRevealSkillLine(sim, request.Action.unitId, request.Skill))
                    {
                        var chunks = sim.Map.ChunksAlongTerrain(pulse.LineCells);
                        sim.RevealFogCells(cast.Team, chunks);
                        impact.value = 1; // 仅施法队伍在真实落点拍破雾。
                        impact.path = chunks;
                    }
                    commands.Add(impact);
                }

                if (contact.Hits.Count == 0) continue;
                snapshot ??= sim.TakeSnapshot(sim.CurrentSecond);
                var fromCell = BattleCell.FromCm(request.OriginCm.x, request.OriginCm.y);
                for (int i = 0; i < contact.Hits.Count; i++)
                {
                    var unit = contact.Hits[i];
                    var unitAtHit = unit.At(contact.Fraction);
                    foreach (var effect in EffectCompiler.CompileOnHit(sim, request.Action, snapshot, request.Skill,
                        unit.Id, cast.AttackPercent, 0, fromCell, contact.Point.x / 10f, contact.Point.y / 10f, 0f,
                        targetCellAtHit: TickSkillGeometry.TerrainCellAt(sim.Map, unitAtHit),
                        terrainAtContact: terrainAtContact, firstContact: i == 0))
                    {
                        if (effect is EnergyEffect energy && energy.Category == EnergyEffect.CategorySkillHitGain)
                        {
                            if (cast.GrantedHitEnergy) continue;
                            cast.GrantedHitEnergy = true; // 两箭、溅射及跨帧仍只给一次。
                        }
                        effects.Add(effect);
                    }
                }
            }
            sim.TickSkillCasts.RemoveAll(cast => cast.Pulses.TrueForAll(pulse => pulse.Done));
        }

        private static List<Target> AdvanceProjectile(int tick, Cast cast, Pulse pulse, List<Target> targets,
            List<BattleCommand> commands, out Vector2Int point, out int hitFraction)
        {
            int age = tick - pulse.DueTick;
            var step = pulse.Line.StepAt(age);
            if (age == 0)
                commands.Add(Visual(cast, pulse, BattleCommand.EffectKindTickProjectileLaunch, pulse.Line.End));

            Target first = default;
            int firstFraction = int.MaxValue;
            if (pulse.Line.LengthMm > 0)
                foreach (var unit in targets)
                {
                    if (unit.Team == cast.Team) continue;
                    var before = age == 0 ? unit.After : unit.Before; // 发射在移动后，不扫过起飞前的位置。
                    int radius = pulse.Line.Spec.HitRadiusMm(unit.RadiusMm);
                    bool touches = age != 0 && step.ActiveFraction > 0 && unit.Trace != null && unit.Trace.Points.Count > 2
                        ? step.TouchesTrace(unit.Trace, radius, out int f)
                        : step.TouchesCircle(before, unit.After, radius, out f);
                    if (touches && TickSkillGeometry.ContactPrecedes(f, unit.Id, firstFraction, first.Id))
                    {
                        first = unit;
                        firstFraction = f;
                    }
                }

            bool hit = first.Id != null;
            hitFraction = !hit || age == 0 ? TickSkillGeometry.Fraction
                : firstFraction * step.ActiveFraction / TickSkillGeometry.Fraction;
            point = hit ? step.PointAt(firstFraction) : step.End;
            if (hit || step.ReachedEnd)
            {
                pulse.Done = true;
                commands.Add(Visual(cast, pulse, BattleCommand.EffectKindTickProjectileEnd, point));
            }
            if (!hit) return null;
            var hits = new List<Target> { first };
            if (cast.AoeMm > 0)
                foreach (var unit in targets)
                {
                    if (unit.Team == cast.Team || unit.Id == first.Id) continue;
                    if (TickSkillGeometry.InSplash(point, unit.At(hitFraction), cast.AoeMm)) hits.Add(unit);
                }
            return hits;
        }

        private static BattleCommand Visual(Cast cast, Pulse pulse, int kind, Vector2Int point) => new BattleCommand
        {
            type = BattleCommandType.Effect, metadata = kind, actorUnitId = cast.Request.Action.unitId,
            originX = cast.Request.OriginCm.x, originZ = cast.Request.OriginCm.y,
            hitX = point.x, hitY = point.y, tickEffectId = pulse.IsProjectile ? pulse.Id : pulse.WarningId,
            visibilityScope = (int)cast.Team, reactionKind = (int)cast.Element,
            speedCm = pulse.Line.Spec.SpeedCm, arrowHeightY = pulse.HeightMm, lastImpactTick = pulse.LastImpactTick,
        };

        internal static int FoldHash(BattleSimState sim, int hash)
        {
            // 无逐拍技能时保持旧录制 hash 不变；ID 也纳入，避免回滚后表现关联号分叉。
            if (sim.NextTickSkillId == 0) return hash;
            hash = hash * 31 + sim.NextTickSkillId;
            foreach (var cast in sim.TickSkillCasts)
            {
                foreach (char c in cast.Request.Action.unitId) hash = hash * 31 + c;
                hash = hash * 31 + (int)cast.Request.Skill.skillID;
                hash = hash * 31 + cast.Request.OriginCm.x;
                hash = hash * 31 + cast.Request.OriginCm.y;
                hash = hash * 31 + cast.AttackPercent;
                hash = hash * 31 + cast.AoeMm;
                hash = hash * 31 + (int)cast.Team;
                hash = hash * 31 + (int)cast.Element;
                hash = hash * 31 + (cast.GrantedHitEnergy ? 1 : 0);
                hash = hash * 31 + cast.Pulses.Count;
                foreach (var pulse in cast.Pulses)
                {
                    hash = hash * 31 + pulse.Id;
                    hash = hash * 31 + pulse.DueTick;
                    hash = hash * 31 + pulse.Line.Spec.SpeedCm;
                    hash = hash * 31 + pulse.Line.Spec.DiameterMm;
                    hash = hash * 31 + pulse.Line.End.x;
                    hash = hash * 31 + pulse.Line.End.y;
                    hash = hash * 31 + pulse.WarningId;
                    hash = hash * 31 + (pulse.Done ? 1 : 0);
                    hash = hash * 31 + (pulse.LineCells?.Count ?? 0);
                    if (pulse.LineCells != null)
                        foreach (var cell in pulse.LineCells)
                        {
                            hash = hash * 31 + cell.x;
                            hash = hash * 31 + cell.y;
                        }
                }
            }
            return hash;
        }
    }
}
