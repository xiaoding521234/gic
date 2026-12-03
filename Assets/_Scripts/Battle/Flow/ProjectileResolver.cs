using System;
using System.Collections.Generic;
using UnityEngine;
using GIC.Data;
namespace GIC.Battle
{


    /// <summary>
    /// 投射物连续命中判定（B5 连续判定体系，docs/22 §11 + docs/18 决策二；**决策九十五 P3 全面 cm 化**
    /// ——蓝图 §4.4 弹道连续化）：
    /// 命中 = 投射物轨迹接触首个敌方立牌**圆柱**之时，读**命中时刻的连续插值位置**（移动中可被中途命中，
    /// 所见即所得）；命中点/命中格由 Host 判定后随命令下发（hitX/hitY=毫米千分定点=cm×10——与旧
    /// 「千分格」数值自洽：1 格=100cm=1000mm，客户端 ÷1000 换算零改动），勿由双端各自推算。
    ///
    /// P3 空间模型（蓝图 §3/§4）：发射点=施法者连续位置（厘米，ProjectileEffect.FromXCm/ZCm）；
    /// 方向=自由角千分向量（AimX/AimZ）；速度/射程=厘米单位（默认 800cm/s、2400cm）；敌方轨迹=
    /// ①即时制 tick 移动者（sim.ActiveMovers——A* 剩余 waypoints 外推，含近似：飞行途中路径变更不重算/
    /// 被挡后实际停更早=P6 观察项）②旧格轨移动者（legacyMovers——P5 旧轨退役前兜底）③静止（快照
    /// 连续位置 posX/posZ）。命中域=AoERadius 真圆（命中点为中心半径内敌方；0=单体仅接触命中者——
    /// 取代旧「同格成员聚合」方形域，蓝图 §4.2）。
    ///
    /// 时间轴：施放时刻 t=0 起算；投射物自发射时刻（时轮前摇÷释放速度）起存在，发射前不参与判定。
    /// 只有"位置"读命中时刻；HP/Buff 等状态仍读片前快照（同片并发基石，docs/11 销案）；
    /// 附着读片内编译视图（反应消耗/新附着随编译序对同片后续命中可见——2026-10-01 双蒸发修复）。
    /// 进入首个虚空格或到达射程时截断；无接触时产出消散
    /// Effect 命令（客户端播飞至尽头）。
    /// 编译序=命中时刻序（2026-10-01 WYSIWYG 拍板，docs/18 决策二十一）：同段全部投射物先求交收集、
    /// 按 (hitT, 施法者 unitId) 排序后逐发编译——双单位多箭按**到达顺序**消耗附着（安柏近+甘雨远
    /// =A1→G1→A2→G2）；同刻平局按 unitId 升序先到先得（枚举序铁律保留给真同时）。
    /// </summary>
    public static class ProjectileResolver
    {
        private const float ContactTimeTolerance = 1e-5f;

        /// <summary>快照弹道的有效线段。动态结算和静态提示共用边界、碰撞半径及溅射规则。</summary>
        internal readonly struct FlightLine
        {
            internal readonly Vector2 From, Velocity;
            internal readonly Vector2Int StartMm, EndMm;
            internal readonly float Duration;

            internal FlightLine(BattleMapData map, Vector2Int originCm, Vector2Int aim, int rangeCm, int speedCm)
            {
                From = new Vector2(originCm.x, originCm.y);
                StartMm = originCm * 10;
                var direction = new Vector2(aim.x, aim.y).normalized;
                Velocity = direction * speedCm;
                var nominalEnd = StartMm + ToMm(direction * rangeCm);
                EndMm = TickSkillGeometry.Trace(map, StartMm, nominalEnd);
                var delta = EndMm - StartMm;
                float distance = EndMm == nominalEnd ? rangeCm
                    : Vector2.Dot(new Vector2(delta.x, delta.y) / 10f, direction);
                Duration = Mathf.Clamp(distance, 0f, rangeCm) / speedCm;
            }

            internal Vector2 PointAt(float age) => age >= Duration
                ? new Vector2(EndMm.x / 10f, EndMm.y / 10f) : From + Velocity * age;

            internal float StationaryContact(Vector2 center, float radius)
                => Duration > 0f ? ContactInWindow(From - center, Velocity, radius, Duration) : float.MaxValue;
        }

        internal static Vector2Int ToMm(Vector2 cm) => new Vector2Int(Mathf.RoundToInt(cm.x * 10f), Mathf.RoundToInt(cm.y * 10f));

        internal static float HitRadiusCm(float overrideDiameter, float bodyDiameter)
            => (overrideDiameter > 0f ? overrideDiameter : bodyDiameter) * CellMetrics.CellSizeCm * 0.5f;

        internal static bool InSplash(Vector2 contactCm, Vector2 centerCm, int radiusCm)
        {
            long dx = Mathf.RoundToInt(centerCm.x) - Mathf.RoundToInt(contactCm.x);
            long dz = Mathf.RoundToInt(centerCm.y) - Mathf.RoundToInt(contactCm.y);
            return dx * dx + dz * dz <= (long)radiusCm * radiusCm;
        }

        /// <summary>单位轨迹段（cm 域、float 求交——段内位置恒速线性；与旧 B5 求交数学同族，
        /// 单机同平台确定性）</summary>
        private struct TrajSeg
        {
            public float tStart, tEnd; // 窗口（秒，施放时刻起算）
            public float px, pz;       // 段起点位置（cm）
            public float vx, vz;       // 段内速度（cm/s）
        }

        /// <summary>
        /// 把 effects 中的全部 ProjectileEffect（发射声明）替换为命中产物（Damage/Buff/附着全套）；
        /// 无接触（虚空截断或射程上限）时向 vanishes 追加消散 Effect 命令
        /// （sliceIndex/indexInSlice 留空，由调用方回填）。必须在移动展开之后调用
        /// ——投射物判定读移动者完整轨迹（即时制 tick mover + 静止单位）。
        /// </summary>
        public static void Resolve(BattleSimState sim, BattleSnapshot sliceSnapshot,
            List<BattleEffect> effects, List<BattleCommand> vanishes)
        {
            var projectiles = new List<ProjectileEffect>();
            for (int i = effects.Count - 1; i >= 0; i--)
            {
                if (effects[i] is ProjectileEffect projectile)
                {
                    projectiles.Add(projectile);
                    effects.RemoveAt(i);
                }
            }
            if (projectiles.Count == 0) return;
            projectiles.Reverse(); // 还原产出序（=行动枚举序）

            // 轨迹索引（unitId → 轨迹段表）：即时制 tick 移动者/静止，两者归一
            var trajectories = new Dictionary<string, List<TrajSeg>>();
            foreach (var mover in sim.ActiveMovers)
            {
                if (mover.Unit == null || string.IsNullOrEmpty(mover.UnitId)) continue;
                trajectories[mover.UnitId] = BuildCmMoverTrajectory(sim, mover);
            }
            // （旧格轨 legacyMovers 轨迹源已删除——2026-11-09 残留清理批：P5 已移植、恒空集防御期关闭）

            // 两遍法·命中时刻序（2026-10-01 WYSIWYG 拍板，docs/18 决策二十一）：先求交收集全部接触
            // 时刻，排序后逐发编译——双单位多箭按到达顺序消耗附着（A1→G1→A2→G2）。
            // 求交彼此独立（投射物互不遮挡、尸体也算判定、目标位置只读移动轨迹）——先求交不改
            // 任何单发的命中结果，只改编译序；seq=产出序尾键（List.Sort 不稳定，同刻同施法者兜底）
            var contacts = new List<(float hitT, string attackerUnitId, int seq, ProjectileEffect projectile,
                float launch, Vector2 hitPointCm, UnitState first, List<UnitState> members)>();
            int sequence = 0;
            foreach (var projectile in projectiles)
            {
                int speedCm = projectile.SpeedCm > 0 ? projectile.SpeedCm : BattleMetrics.ProjectileSpeedCmPerSecond;
                int maxRangeCm = projectile.RangeCm > 0 ? projectile.RangeCm : ProjectileRule.MaxRange;
                float launch = projectile.LaunchSeconds;
                var line = new FlightLine(sim.Map, new Vector2Int(projectile.FromXCm, projectile.FromZCm),
                    new Vector2Int(projectile.AimX, projectile.AimZ), maxRangeCm, speedCm);

                // 敌方按 unitId 升序（含尸体——尸体完全算判定，docs/05 §5.4；先到先得取最早接触）。
                // 敌我=TeamType 口径（2026-09-25 三轮审查 C2：2v2 下不再把队友单位算进命中筛选）
                var casterTeam = sim.GetTeamOf(projectile.PlayerId);
                var enemies = new List<UnitState>();
                foreach (var state in sliceSnapshot.MainWorldUnits()) // 主世界域单源（灵魂维度隔离判据收口）
                    if ((TeamType)state.team != casterTeam)
                        enemies.Add(state);
                enemies.Sort((a, b) => string.CompareOrdinal(a.unitId, b.unitId));

                float hitAge = float.MaxValue;
                UnitState first = null;
                foreach (var enemy in enemies)
                {
                    // per-enemy 受击半径（协议核心批 2026-09-29）：技能声明 hitDiameter 覆写优先
                    //（per-skill 判定圆柱，替代语义保持既有行为）；否则按该单位自身受击圆柱
                    //（默认 0.5 格；协议核心 0.8——大目标接触距离更远=易命中，攻城手感）
                    float radiusCm = HitRadiusCm(projectile.Diameter, BattleMetrics.CylinderDiameterOf(enemy));
                    float age = trajectories.TryGetValue(enemy.unitId, out var traj)
                        ? FirstContactAge(traj, line, launch, radiusCm)
                        : line.StationaryContact(new Vector2(enemy.PosXCm(), enemy.PosZCm()), radiusCm);
                    if (age < hitAge)
                    {
                        hitAge = age;
                        first = enemy;
                    }
                }

                if (first == null)
                {
                    // 消散：飞至虚空边界或射程上限。消散点定点下发（hitX/hitY=毫米=cm×10——与旧
                    // 千分格数值自洽，客户端 ÷1000 零改动），value=最大飞行厘米数作兜底
                    //（客户端 hitX/hitY 为 0 时按方向飞——语义随 P3 改 cm，正常路径恒有定点不触发）；
                    // launchMs=发射时刻（客户端延迟起飞）
                    var vanishCmd = BattleCommand.Effect(projectile.AttackerUnitId, 0, 0,
                        BattleCommand.EffectKindProjectileVanish,
                        (int)projectile.Action.direction, projectile.FromCell, maxRangeCm);
                    vanishCmd.hitX = line.EndMm.x;
                    vanishCmd.hitY = line.EndMm.y;
                    vanishCmd.launchMs = Mathf.RoundToInt(launch * 1000f);
                    // 投射物元素（箭矢染色单源 2026-09-28）：与命中 Damage.metadata 同口径——
                    // 丘丘人借凯亚霜袭时消散箭也是冰色，非施法者物理灰
                    vanishCmd.reactionKind = (int)SkillHitResolver.ResolveProjectileElement(sim, projectile.Action);
                    // 箭矢视觉高度（2026-10-05 对齐动画松弦位）：发射声明透传千分下发，客户端消散箭同高
                    vanishCmd.arrowHeightY = Mathf.RoundToInt(projectile.Height * 1000f);
                    vanishes.Add(vanishCmd);
                    continue;
                }

                // 命中点 = 接触时刻投射物中心位置（停在圆柱边缘，视觉即判定）
                var hitPoint = line.PointAt(hitAge);
                float hitT = launch + hitAge;

                // 真圆 AoE 域（蓝图 §4.2）：命中点为中心、AoERadiusCm 半径内的敌方（读各自命中时刻
                // 位置——移动中的敌人按命中瞬间位置判定）；0=单体（仅接触命中者）。取代旧「同格成员
                // 聚合」方形域
                var members = new List<UnitState>();
                if (projectile.AoeRadiusCm > 0)
                {
                    foreach (var enemy in enemies)
                        if (enemy == first || InSplash(hitPoint, PositionOfAt(trajectories, enemy, hitT), projectile.AoeRadiusCm))
                            members.Add(enemy);
                }
                else members.Add(first);
                contacts.Add((hitT, projectile.AttackerUnitId, sequence++, projectile, launch, hitPoint, first, members));
            }

            // 到达序编译：命中时刻升序，平局按施法者 unitId 升序（真同时=枚举序铁律），再按产出序
            contacts.Sort((a, b) =>
            {
                int byTime = a.hitT.CompareTo(b.hitT);
                if (byTime != 0) return byTime;
                int byUnit = string.CompareOrdinal(a.attackerUnitId, b.attackerUnitId);
                return byUnit != 0 ? byUnit : a.seq.CompareTo(b.seq);
            });

            foreach (var contact in contacts)
            {
                foreach (var enemy in contact.members)
                {
                    // hitT=接触时刻随效应下发（「命中时才给」2026-09-25：战技获能/命中治疗到点应用）
                    var hitEffects = SkillHitResolver.Hit(sim, contact.projectile.Action, sliceSnapshot, enemy.unitId,
                        contact.projectile.AttackPercent, ProjectileRule.LineDelivery, contact.projectile.FromCell,
                        contact.hitPointCm.x, contact.hitPointCm.y, contact.launch, contact.hitT, firstContact: enemy == contact.first);
                    // 箭矢视觉高度透传（2026-10-05 对齐动画松弦位）：发射声明 → 命中产物，
                    // 随 Damage 命令千分下发（纯视觉参数，判定圆柱与世界高度无关零影响）
                    foreach (var e in hitEffects)
                        if (e is DamageEffect dmg) dmg.ProjectileHeightY = contact.projectile.Height;
                    effects.AddRange(hitEffects);
                }
            }
        }

        // ==================== 轨迹构造 ====================

        /// <summary>即时制 tick 移动者轨迹：起点=当前连续位置，沿剩余 waypoints 折线推进
        ///（速度=SpeedCmPerSecond 恒速）；走完=终点静止尾段。近似口径：A* 路径变更不重算、
        /// 被挡停更早不预知（P6 观察项）——单机 AI 局精度足</summary>
        private static List<TrajSeg> BuildCmMoverTrajectory(BattleSimState sim, RTSMoveState mover)
        {
            var segs = new List<TrajSeg>();
            var posCm = sim.GetPosCm(mover.Unit);
            float x = posCm.x, z = posCm.y;
            float t = 0f;
            int idx = mover.WaypointIndex;
            float speed = Mathf.Max(mover.SpeedCmPerSecond, 1);
            while (idx < mover.WaypointsCm.Count)
            {
                var wp = mover.WaypointsCm[idx];
                float dx = wp.x - x, dz = wp.z - z;
                float dist = Mathf.Sqrt(dx * dx + dz * dz); // DETERMINISM-ALLOW: IEEE-754 同平台确定（跨平台定点化=F4）；整数开方结果精确
                if (dist < 0.01f) { x = wp.x; z = wp.z; idx++; continue; }
                float dur = dist / speed;
                segs.Add(new TrajSeg
                {
                    tStart = t, tEnd = t + dur,
                    px = x, pz = z,
                    vx = dx / dur, vz = dz / dur,
                });
                t += dur;
                x = wp.x; z = wp.z;
                idx++;
            }
            // 终点静止尾段（时长∞→取大值 600 秒封顶）
            segs.Add(new TrajSeg { tStart = t, tEnd = 600f, px = x, pz = z, vx = 0f, vz = 0f });
            return segs;
        }

        /// <summary>单位在 t 时刻位置（轨迹缺失=静止回落；段表外=尾段静止位置）</summary>
        private static Vector2 PositionOfAt(Dictionary<string, List<TrajSeg>> trajectories, UnitState state, float t)
        {
            if (trajectories.TryGetValue(state.unitId, out var segs) && segs.Count > 0)
            {
                foreach (var seg in segs)
                {
                    if (t < seg.tStart || t > seg.tEnd) continue;
                    return new Vector2(seg.px + seg.vx * (t - seg.tStart), seg.pz + seg.vz * (t - seg.tStart));
                }
                var last = segs[segs.Count - 1];
                return new Vector2(last.px, last.pz);
            }
            return new Vector2(state.PosXCm(), state.PosZCm());
        }

        /// <summary>
        /// 自发射起到接触的时间（无接触=float.MaxValue）。旧 B5 二次方程求交数学
        /// 直译到 cm 域：逐轨迹段开窗（段内两者速度恒定 → 相对位移线性 → |A+V·τ|²=r² 二次方程求
        /// 小根=最早进入时刻）；t∈[0, launch) 投射物不存在（前摇期），该窗口段直接跳过。
        /// 窗口起点取段与 launch 的较晚者（单位起点位置按窗口起点精确插值）。
        /// </summary>
        private static float FirstContactAge(List<TrajSeg> traj, FlightLine line, float launch, float radiusCm)
        {
            if (line.Duration <= 0f) return float.MaxValue;
            foreach (var seg in traj)
            {
                float age = Mathf.Max(0f, seg.tStart - launch);
                if (age > line.Duration) break;
                float end = Mathf.Min(seg.tEnd - launch, line.Duration);
                if (age > end) continue;

                float t = launch + age - seg.tStart;
                var center = new Vector2(seg.px + seg.vx * t, seg.pz + seg.vz * t);
                var rel = line.From + line.Velocity * age - center;
                var relVel = line.Velocity - new Vector2(seg.vx, seg.vz);
                float delay = ContactInWindow(rel, relVel, radiusCm, end - age);
                if (delay != float.MaxValue) return age + delay;
            }
            return float.MaxValue;
        }

        private static float ContactInWindow(Vector2 relative, Vector2 velocity, float radius, float duration)
        {
            double x = relative.x, z = relative.y, vx = velocity.x, vz = velocity.y;
            double c = x * x + z * z - (double)radius * radius;
            if (c <= 0) return 0f;
            double b = x * vx + z * vz;
            if (b >= 0) return float.MaxValue;
            double a = vx * vx + vz * vz;
            double disc = b * b - a * c;
            if (disc < 0) return float.MaxValue;
            // 双精度避免相切目标因单精度抵消而被误判为先接触。
            double delay = c / (-b + Math.Sqrt(disc)); // DETERMINISM-ALLOW: 同平台 IEEE-754，沿用快照弹道浮点求交。
            return delay <= duration + ContactTimeTolerance ? Mathf.Min((float)delay, duration) : float.MaxValue;
        }
    }
}
