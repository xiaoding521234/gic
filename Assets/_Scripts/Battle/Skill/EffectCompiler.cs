using System;
using System.Collections.Generic;
using UnityEngine;
using GIC.Data;
using GIC.Framework;
namespace GIC.Battle
{


    /// <summary>
    /// 效果原子编译器（B-1，docs/29 + docs/18 决策九）：把 SkillData.effects 效果原子声明
    /// 编译成 BattleEffect——**只做声明展开，应用/合并/对账/命令发射全链零改动**（秒拍片内快照
    /// 结算不需要 EGamePlay 式运行时效果实体，编译期展开即确定性等价）。
    /// 分工三真源：时轮=时间与判定规格（WHERE/WHEN）；参数表=数值（HOW MUCH）；本类消费效果原子=WHAT。
    /// 判定编译：LineProjectile→逐发发射声明（ProjectileResolver 求交）、LineBurst→逐段整线即时命中、
    /// Enso/Contract→目标校验+OnCast（单位指向不经格子判定，docs/05 §5.3）。
    /// 瞄准预判按时轮判定类型复用结算的几何规格。
    /// </summary>
    public static class EffectCompiler
    {
        /// <summary>TriggerSkill 链最大深度（2026-09-25 三轮审查 S2 防环：延奏→变奏正常链深 1~2，
        /// 超限=循环触发配置失误，Warn 截断保 Host 不栈溢出）</summary>
        private const int MaxTriggerChainDepth = 3;

        /// <summary>链深度计数（战斗单线程；TriggerSkill 分支 ++/-- 包 try-finally，异常也归零）</summary>
        private static int _triggerDepth;

        // ==================== 技能级编译入口（ConfiguredSkill.ResolveEffects） ====================

        /// <summary>技能全编译：按技能类型分流判定轨/单位指向，产出全部 BattleEffect（不含 SkillCast/元能消耗——SkillExecutor 职责）</summary>
        public static List<BattleEffect> CompileSkill(BattleSimState sim, ActionData action,
            BattleSnapshot sliceSnapshot, SkillConfig.SkillData skillData)
        {
            var effects = new List<BattleEffect>();
            if (skillData == null || !skillData.HasEffects) return effects;

            var casterState = SkillHitResolver.FindUnitState(sliceSnapshot, action.unitId);
            if (casterState == null) return effects;

            // 单位指向不经格子判定；受理后按施放快照复查。复苏等活体/尸体分支由效果原子声明。
            if (skillData.IsUnitTargeted())
            {
                var target = SkillHitResolver.FindUnitState(sliceSnapshot, action.targetUnitId);
                if (!skillData.AllowsUnitTarget((TeamType)casterState.team, target)
                    || (sim.SwitchOutroEnabled && skillData.skillType == SkillType.Enso
                        && !CharacterSwitchSystem.CanSwitchTo(sim, action.playerId, action.targetUnitId)))
                {
                    GICLog.Info($"[EffectCompiler] {action.unitId} {skillData.skillID} 目标无效（{action.targetUnitId}），行动落空");
                    return effects;
                }
                CompileOnCast(sim, action, sliceSnapshot, casterState, target, skillData, effects);
                if (skillData.skillType == SkillType.Enso)
                {
                    // 协奏是蒙德共用规则；技能资产只声明该角色独有的延奏效果。
                    bool henka = BattleHeuristics.IsMondstadtUnitName(target.unitName)
                        || (!sim.SwitchOutroEnabled && target.unitId == action.unitId);
                    effects.Add(new EnergyEffect(target.unitId, henka ? 10 : 20, EnergyEffect.CategoryEnsoGain));
                    if (henka) CompileTriggeredSkill(sim, action, sliceSnapshot, sim.GetUnit(target.unitId),
                        target.unitId, SkillType.Henka, effects);
                }
                return effects;
            }

            // 无目标自施放爆发（时轮 aimMode=None 声明，SkillData.IsSelfCast——首个=凯亚凛冽轮舞
            // buff 型，2026-10-01 拍板「凯亚爆发实际并不是召唤，与歌声之环类似，都是buff」）：
            // 无判定轨（不扫线/无投射物——否则 Burst 无 LineBurst clip 会走「无时轮兜底」误产
            // 整线伤害），OnCast 效果直接全产出（targetFilter=Caster=自身施加 Buff）
            if (skillData.IsSelfCast())
            {
                CompileOnCast(sim, action, sliceSnapshot, casterState, null, skillData, effects);
                return effects;
            }

            // 直线/迸发型（战技/爆发）：判定轨编译（发射声明/逐段整线）+ OnCast 效果（filter=Caster 等）
            if (skillData.skillType == SkillType.Normal || skillData.skillType == SkillType.Burst)
                CompileJudgment(sim, action, sliceSnapshot, casterState, skillData, effects);

            CompileOnCast(sim, action, sliceSnapshot, casterState, null, skillData, effects);
            return effects;
        }

        private static void CompileTriggeredSkill(BattleSimState sim, ActionData cause, BattleSnapshot snapshot,
            Unit owner, string ownerId, SkillType skillType, List<BattleEffect> effects)
        {
            if (owner == null || owner.Skills == null) return;
            if (_triggerDepth >= MaxTriggerChainDepth)
            {
                GICLog.Warn($"[EffectCompiler] {cause.unitId} 触发 {skillType} 时超过技能链深度，已截断");
                return;
            }
            for (int i = 0; i < owner.Skills.Count; i++)
            {
                var skill = owner.Skills[i];
                if (skill?.RawData?.skillType != skillType) continue;
                var chained = new ActionData
                {
                    playerId = cause.playerId, unitId = ownerId, actionType = ActionType.Skill,
                    skillIndex = i, targetUnitId = "",
                };
                _triggerDepth++;
                try { effects.AddRange(skill.ResolveEffects(sim, chained, snapshot)); }
                finally { _triggerDepth--; }
                break;
            }
        }

        // ==================== 物品效果编译（2026-10-16 首个可打出物品批） ====================

        /// <summary>物品使用效果编译单出口（UseItemExecutor 手动打出 / UseHandItem 原子嵌套饮用共用）：
        /// 目标=饮用者经 ResolveCastTargets 解析（Target/Caster 同指饮用者；AllAllies=将来群体物品
        /// 自然生效）；物品原子约定 trigger=OnCast、数值单源=paramKey 引用 customParams（键名=枚举名
        /// 同构——描述占位符/参数表显示/效果值三方单源，2026-10-16 描述对齐返修；paramKey=None 时
        /// value 直读 Fixed 兜底；UseHandItem 原子 Warn 跳过防嵌套饮用递归）；施法者=饮用者（Heal
        /// 基准换算/治疗效率乘区按饮用者口径）。</summary>
        internal static void CompileItemUse(BattleSimState sim, string playerId, Unit drinker,
            BattleSnapshot snapshot, ItemConfig.ItemData itemData, List<BattleEffect> effects)
        {
            if (itemData == null || !itemData.HasEffects) return;
            if (drinker == null || !sim.TryGetUnitId(drinker, out var drinkerId)) return;
            var drinkerState = SkillHitResolver.FindUnitState(snapshot, drinkerId);
            if (drinkerState == null) return;
            // 合成使用行动（施法者=饮用者；playerId=物品归属玩家——UseHandItem 嵌套链随施放行动者）
            var useAction = new ActionData { playerId = playerId, unitId = drinkerId };
            foreach (var atom in itemData.effects)
            {
                if (atom == null || atom.trigger != SkillEffectTrigger.OnCast) continue;
                if (atom.kind == SkillEffectKind.UseHandItem)
                {
                    GICLog.Warn($"[EffectCompiler] 物品 {itemData.itemID} 效果配了 UseHandItem——" +
                                $"嵌套饮用无语义（防递归），跳过该原子");
                    continue;
                }
                // 数值单源预解析（2026-10-16 描述对齐返修）：paramKey≠None → 从 customParams 查值
                // 重写拷贝原子（paramKey→None+value→解析值——资产原子勿运行时改写故拷贝，CompileAtom
                // 通用 case 零改动；paramKey=None 原样返回=value 直读 Fixed 兜底）
                var compiled = ResolveItemAtom(itemData, atom);
                if (compiled == null) continue;
                foreach (var target in ResolveCastTargets(compiled, useAction, snapshot, drinkerState, drinkerState, null, drinker))
                    CompileAtom(sim, useAction, snapshot, null, compiled, target.unitId, drinkerState,
                        0, 0, BattleCell.zero, 0f, 0f, 0f, 0f, effects, EnergyEffect.CategoryEnsoGain);
            }
        }

        /// <summary>物品原子数值预解析（CompileItemUse 用）：paramKey≠None 时从 customParams 按
        /// paramKey.ToString() 查值（键名=枚举名同构——描述占位符/参数表显示/效果值三方单源，技能
        /// 参数表同构模式）并重写**拷贝**原子（资产原子勿运行时改写；拷贝后 paramKey→None、value→
        /// 解析值）；**SanityCost 键=理智消耗绝对量（正数存储、SanityChange 原子 delta 取负——
        /// SkillCostEntry 消耗语义先例）**；customParams 无对应键=Warn 返回 null（配置错误暴露非静默）。</summary>
        private static SkillEffectConfig ResolveItemAtom(ItemConfig.ItemData itemData, SkillEffectConfig atom)
        {
            if (atom.paramKey == SkillParamKey.None) return atom;
            string keyName = atom.paramKey.ToString();
            int value = 0;
            bool found = false;
            if (itemData.customParams != null)
            {
                foreach (var p in itemData.customParams)
                {
                    if (p != null && p.key == keyName) { value = p.value; found = true; break; }
                }
            }
            if (!found)
            {
                GICLog.Warn($"[EffectCompiler] 物品 {itemData.itemID} 原子 paramKey={keyName} 在 customParams" +
                            $" 无对应条目，跳过该原子（物品数值单源=customParams，请补参数）");
                return null;
            }
            return new SkillEffectConfig
            {
                trigger = atom.trigger,
                kind = atom.kind,
                targetFilter = atom.targetFilter,
                condition = atom.condition,
                paramKey = SkillParamKey.None,
                paramKey2 = SkillParamKey.None,
                paramKey3 = SkillParamKey.None,
                radiusKey = SkillParamKey.None,
                value = atom.kind == SkillEffectKind.SanityChange && atom.paramKey == SkillParamKey.SanityCost
                    ? -value : value, // 理智消耗键=绝对量正数存储、原子 delta 取负（消耗语义约定）
                element = atom.element,
                elementLayers = atom.elementLayers,
                buffType = atom.buffType,
                buffAsset = atom.buffAsset,
                targetSkillType = atom.targetSkillType,
                statType = atom.statType,
                requiredTag = atom.requiredTag,
                subType = atom.subType,
            };
        }

        // ==================== 判定轨编译（发射声明/整线段） ====================

        /// <summary>判定轨→产出声明：LineProjectile=逐发 ProjectileEffect（ProjectileResolver 求交）；
        /// LineBurst=逐段整线即时命中（快照口径）；无时轮兜底=旧合并行为（docs/18 决策八"无时轮兜底"延续）</summary>
        private static void CompileJudgment(BattleSimState sim, ActionData action, BattleSnapshot snapshot,
            UnitState casterState, SkillConfig.SkillData skillData, List<BattleEffect> effects)
        {
            int damagePercent = skillData.GetInt(SkillParamKey.Damage, 100);
            int damageCount = skillData.GetInt(SkillParamKey.DamageCount, 1);
            if (damageCount <= 0) return;
            int aoeRadiusCm = skillData.GetInt(SkillParamKey.AoERadius, 0);
            // 自由角方向和施法者的连续位置均在施放时确定。
            var aim = SkillHitResolver.AimVectorOf(sim, action, snapshot);
            int rate = BattleMetrics.ReleaseSpeedPerMille(casterState.attackSpeed); // 释放速度千分（蓝图 §4.3）
            int fromXCm = casterState.PosXCm();
            int fromZCm = casterState.PosZCm();

            if (TickSkillGeometry.IsEnabled(sim.TickSkillHitsEnabled, skillData))
            {
                effects.Add(new TickSkillResolver.Request(action, skillData, fromXCm, fromZCm, aim, rate));
                return;
            }

            var clips = TickSkillGeometry.JudgmentClips(skillData.timeline, out bool isBurst);
            if (isBurst || (clips.Count == 0 && skillData.skillType == SkillType.Burst))
            {
                if (clips.Count > 0)
                {
                    foreach (var clip in clips)
                    {
                        var spec = new TickSkillGeometry.LineSpec(clip, true);
                        if (spec.IsSector)
                        {
                            var sector = new TickSkillGeometry.Sector(sim.Map, new Vector2Int(fromXCm, fromZCm) * 10,
                                aim, spec.RangeCm);
                            var swept = sector.SweptCells();
                            for (int i = 0; i < damageCount; i++)
                                CompileBurstSegment(sim, action, snapshot, skillData, sector.Start, swept, sector.HitsTarget,
                                    damagePercent, RateSeconds(clip.startTime + clip.hitInterval * i, rate), effects);
                            continue;
                        }
                        var spans = new List<TickSkillGeometry.CellSpan>();
                        var line = BuildSnapshotBurstLine(sim.Map, fromXCm, fromZCm, aim, clip, spans);
                        var cells = CellsOf(spans);
                        for (int i = 0; i < damageCount; i++)
                            CompileLineBurstSegment(sim, action, snapshot, skillData, line, cells,
                                damagePercent, RateSeconds(clip.startTime + clip.hitInterval * i, rate), effects);
                        if (clip == clips[0])
                            CompileBurstFogBreak(sim, action, skillData, cells, RateSeconds(clip.startTime, rate), effects);
                    }
                }
                else
                {
                    var spans = new List<TickSkillGeometry.CellSpan>();
                    var line = BuildSnapshotBurstLine(sim.Map, fromXCm, fromZCm, aim, null, spans);
                    var cells = CellsOf(spans);
                    CompileLineBurstSegment(sim, action, snapshot, skillData, line, cells,
                        damagePercent * damageCount, 0f, effects); // 无时轮兜底：合并单段
                    CompileBurstFogBreak(sim, action, skillData, cells, 0f, effects);
                }
                return;
            }

            // 直线投射物：逐发发射声明（逐发独立判定/附着/反应——决策八"推翻 B4 简化①"）；
            // projectileHeight=箭矢视觉高度（2026-10-05 对齐动画松弦位，纯视觉随命令透传）
            if (clips.Count > 0)
            {
                foreach (var clip in clips)
                    for (int i = 0; i < damageCount; i++)
                        effects.Add(new ProjectileEffect(action.unitId, action, damagePercent,
                            fromXCm, fromZCm, aim,
                            RateSeconds(clip.startTime + clip.hitInterval * i, rate),
                            new TickSkillGeometry.LineSpec(clip, false).SpeedCm, clip.hitDiameter, clip.maxRange,
                            aoeRadiusCm, clip.projectileHeight));
            }
            else
            {
                effects.Add(new ProjectileEffect(action.unitId, action, damagePercent * damageCount,
                    fromXCm, fromZCm, aim, 0f, 0, 0f, 0, aoeRadiusCm)); // 无时轮兜底：合并单发
            }
        }

        /// <summary>释放速度时刻换算（蓝图 §4.3「时轮 clip 发射/命中时刻同乘释放速度倍率」——
        /// 攻速快→时刻提前=秒值÷率；率=1000 恒原速，下限 500 防负速率反转）</summary>
        private static float RateSeconds(float seconds, int ratePerMille)
            => seconds * 1000f / Mathf.Max(ratePerMille, 500);

        internal sealed class LegacyLineReveal : BattleEffect
        {
            internal TeamType Team;
            internal List<BattleCell> Cells;
            internal int DelayMs;
        }

        /// <summary>快照结算路径只揭一次；同时把确认的线域和表现时间交给施放命令。</summary>
        private static void CompileBurstFogBreak(BattleSimState sim, ActionData action,
            SkillConfig.SkillData skillData, List<BattleCell> cells, float firstHitSeconds, List<BattleEffect> effects)
        {
            if (!ShouldRevealSkillLine(sim, action.unitId, skillData)) return;
            cells = sim.Map.ChunksAlongTerrain(cells);
            var team = sim.GetTeamOf(action.playerId);
            sim.RevealFogCells(team, cells);
            if (cells.Count > 0)
                effects.Add(new LegacyLineReveal { Team = team, Cells = cells, DelayMs = Mathf.RoundToInt(firstHitSeconds * 1000f) });
        }

        internal static bool ShouldRevealSkillLine(BattleSimState sim, string sourceId, SkillConfig.SkillData skill)
            => sim.FogMode != BattleFogMode.None && ConstellationRules.TrySkillRule(sim.GetUnit(sourceId), skill,
                ConstellationRuleKind.RevealLine, out _);

        private static void CompileLineBurstSegment(BattleSimState sim, ActionData action, BattleSnapshot snapshot,
            SkillConfig.SkillData skillData, TickSkillGeometry.Line line, List<BattleCell> cells, int attackPercent,
            float launchSeconds, List<BattleEffect> effects)
            => CompileBurstSegment(sim, action, snapshot, skillData, line.Start, cells, line.HitsBurstTarget,
                attackPercent, launchSeconds, effects);

        private static void CompileBurstSegment(BattleSimState sim, ActionData action, BattleSnapshot snapshot,
            SkillConfig.SkillData skillData, Vector2Int start, List<BattleCell> cells, Func<Vector2Int, int, bool> hits,
            int attackPercent, float launchSeconds, List<BattleEffect> effects)
        {
            var skillElement = SkillHitResolver.SkillElementOf(sim.GetUnit(action.unitId), skillData);
            var casterTeam = sim.GetTeamOf(action.playerId);
            var fromCell = TickSkillGeometry.CellAt(start);
            AppendLineTerrain(sim, skillElement, cells, launchSeconds, effects);

            bool firstContact = true;
            foreach (var enemy in snapshot.MainWorldUnits())
            {
                if ((TeamType)enemy.team == casterTeam) continue;
                var center = new Vector2Int(enemy.PosXCm(), enemy.PosZCm()) * 10;
                if (!hits(center, TickSkillGeometry.RadiusMm(BattleMetrics.CylinderDiameterOf(enemy)))) continue;
                effects.AddRange(CompileOnHit(sim, action, snapshot, skillData, enemy.unitId,
                    attackPercent, 0, fromCell, 0f, 0f, launchSeconds, launchSeconds, firstContact: firstContact));
                firstContact = false;
            }
        }

        internal static void AppendLineTerrain(BattleSimState sim, ElementType element, IEnumerable<BattleCell> cells,
            float hitSeconds, List<BattleEffect> effects, Dictionary<BattleCell, TileType> terrainAtContact = null)
        {
            if (element != ElementType.Cryo && element != ElementType.Pyro) return;
            foreach (var cell in cells)
            {
                var tile = ImpactTile(sim, cell, terrainAtContact);
                if (element == ElementType.Cryo && (tile == TileType.Water || tile == TileType.Swamp))
                    AppendTerrainChange(cell, TileType.ThinIce, hitSeconds, effects, terrainAtContact);
                else if (element == ElementType.Pyro && tile == TileType.ThinIce)
                    AppendTerrainChange(cell, sim.Map.MeltedTerrain(cell.x, cell.y), hitSeconds, effects, terrainAtContact);
            }
        }

        private static TileType ImpactTile(BattleSimState sim, BattleCell cell, Dictionary<BattleCell, TileType> terrainAtContact)
            => terrainAtContact != null && terrainAtContact.TryGetValue(cell, out var tile) ? tile : sim.Map.GetTerrain(cell.x, cell.y);

        private static void AppendTerrainChange(BattleCell cell, TileType tile, float hitSeconds,
            List<BattleEffect> effects, Dictionary<BattleCell, TileType> terrainAtContact)
        {
            // 记录本拍已声明的变化，后续接触无需提前修改地图也能读到新地形。
            effects.Add(new TerrainChangeEffect(cell, (int)tile) { HitSeconds = hitSeconds });
            if (terrainAtContact != null) terrainAtContact[cell] = tile;
        }

        private static TickSkillGeometry.Line BuildSnapshotBurstLine(BattleMapData map, int fromXCm, int fromZCm,
            Vector2Int resolvedAim, SkillTimelineClip clip, List<TickSkillGeometry.CellSpan> spans)
            => new TickSkillGeometry.Line(map, new Vector2Int(fromXCm, fromZCm) * 10, resolvedAim,
                new TickSkillGeometry.LineSpec(clip, true), spans);

        internal static List<BattleCell> BurstLineCells(BattleMapData map, int fromXCm, int fromZCm,
            Vector2Int resolvedAim, SkillTimelineClip clip)
        {
            var spans = new List<TickSkillGeometry.CellSpan>();
            BuildSnapshotBurstLine(map, fromXCm, fromZCm, resolvedAim, clip, spans);
            return map.ChunksAlongTerrain(CellsOf(spans));
        }

        private static List<BattleCell> CellsOf(List<TickSkillGeometry.CellSpan> spans)
        {
            var cells = new List<BattleCell>(spans.Count);
            foreach (var span in spans) cells.Add(span.Cell);
            return cells;
        }

        // ==================== OnCast 编译（施放时效果） ====================

        private static void CompileOnCast(BattleSimState sim, ActionData action, BattleSnapshot snapshot,
            UnitState casterState, UnitState directTarget, SkillConfig.SkillData skillData, List<BattleEffect> effects)
        {
            var caster = sim.GetUnit(action.unitId);
            foreach (var atom in skillData.effects)
            {
                if (atom == null || atom.trigger != SkillEffectTrigger.OnCast) continue;
                foreach (var target in ResolveCastTargets(atom, action, snapshot, casterState, directTarget, skillData, caster))
                    CompileAtom(sim, action, snapshot, skillData, atom, target.unitId, casterState,
                        0, 0, BattleCell.zero, 0f, 0f, 0f, 0f, effects, EnergyEffect.CategoryEnsoGain);
            }
        }

        /// <summary>OnCast 目标解析（群体筛选=多目标；filter 不满足返回空=跳过该原子；势力筛选=蒙德协奏规则 docs/07）。
        /// skillData=null（物品路径）时半径不可解析，范围目标为空。</summary>
        private static IEnumerable<UnitState> ResolveCastTargets(SkillEffectConfig atom, ActionData action,
            BattleSnapshot snapshot, UnitState casterState, UnitState directTarget,
            SkillConfig.SkillData skillData, Unit caster)
        {
            switch (atom.targetFilter)
            {
                case SkillEffectTargetFilter.Caster:
                    yield return casterState;
                    break;
                case SkillEffectTargetFilter.CasterRadiusAllies:
                case SkillEffectTargetFilter.CasterRadiusEnemies:
                    foreach (var target in RadiusTargets(snapshot, casterState, skillData, atom, caster)) yield return target;
                    break;
                case SkillEffectTargetFilter.AllAllies:
                    // 我方全体存活（元气迸发——群体治疗各按目标自身 maxHp 换算）；
                    // 我军=TeamType 口径（2026-09-25 三轮审查 C2：2v2 含队友单位）；
                    // 灵魂排除（决策九十一：地脉维度与主世界互不可及）——已随 MainWorldUnits 收口（②④）
                    foreach (var u in snapshot.MainWorldUnits())
                        if (u.team == casterState.team && u.isCorpse == 0)
                            yield return u;
                    break;
                case SkillEffectTargetFilter.MondstadtOrSelf:
                    if (directTarget != null && (directTarget.unitId == action.unitId || BattleHeuristics.IsMondstadtUnitName(directTarget.unitName)))
                        yield return directTarget;
                    break;
                case SkillEffectTargetFilter.NotMondstadt:
                    if (directTarget != null && !BattleHeuristics.IsMondstadtUnitName(directTarget.unitName))
                        yield return directTarget;
                    break;
                default:
                    if (directTarget != null) yield return directTarget; // Target=指向目标（方向技能 OnCast Target=无目标跳过）
                    break;
            }
        }

        private static IEnumerable<UnitState> RadiusTargets(BattleSnapshot snapshot, UnitState caster,
            SkillConfig.SkillData skill, SkillEffectConfig atom, Unit source)
        {
            long radius = ConstellationRules.SkillValue(source, skill, atom.radiusKey);
            if (radius <= 0) yield break;
            bool allies = atom.targetFilter == SkillEffectTargetFilter.CasterRadiusAllies;
            long x = caster.PosXCm(), z = caster.PosZCm();
            foreach (var unit in snapshot.MainWorldUnits())
            {
                if ((unit.team == caster.team) != allies || unit.isCorpse != 0) continue;
                long dx = unit.PosXCm() - x, dz = unit.PosZCm() - z;
                if (dx * dx + dz * dz <= radius * radius) yield return unit;
            }
        }

        // ==================== OnHit 编译（命中时效果——原 Hit 内置产出的数据驱动化） ====================

        /// <summary>命中效果编译：OnHit 按目标执行，OnContact 只在首个接触目标上执行。Damage 原子内建元素反应预览链
        /// （易伤/增伤并入乘区+反应命令+冻结 Buff——docs/06）；附着/获能等为其余独立原子。
        /// hitSeconds=命中时刻（2026-09-25 拍板「命中时才给」：获能/治疗效应携带，客户端到点应用；0=立即）</summary>
        public static List<BattleEffect> CompileOnHit(BattleSimState sim, ActionData action, BattleSnapshot sliceSnapshot,
            SkillConfig.SkillData skillData, string targetUnitId, int attackPercent, int delivery, BattleCell fromCell,
            float hitPointX, float hitPointY, float launchSeconds, float hitSeconds = 0f, BattleCell? targetCellAtHit = null,
            Dictionary<BattleCell, TileType> terrainAtContact = null, bool firstContact = true)
        {
            var effects = new List<BattleEffect>();
            var casterState = SkillHitResolver.FindUnitState(sliceSnapshot, action.unitId);
            if (casterState == null) return effects;

            // 元素×地形（决策七十六泛化拍板：「一切火元素伤害命中薄冰上的单位→其格融化为水面」——
            // 投射物直线箭矢命中/箭雨命中单位/将来火技能全经此口；tick 类火伤经 ResolveAuraHits 同判定。
            // HitSeconds=命中时刻——箭到才融〔WYSIWYG〕）
            if (SkillHitResolver.SkillElementOf(sim.GetUnit(action.unitId), skillData) == ElementType.Pyro)
            {
                var targetState = SkillHitResolver.FindUnitState(sliceSnapshot, targetUnitId);
                var hitCell = targetCellAtHit ?? (targetState == null ? (BattleCell?)null
                    : sim.Map.TerrainCellAtCm(targetState.PosXCm(), targetState.PosZCm()));
                if (hitCell.HasValue && ImpactTile(sim, hitCell.Value, terrainAtContact) == TileType.ThinIce)
                    AppendTerrainChange(hitCell.Value, sim.Map.MeltedTerrain(hitCell.Value.x, hitCell.Value.y),
                        hitSeconds, effects, terrainAtContact);
            }

            // 反应命中登记（决策二十五：反应双方 1:1 全消耗、等层零残留——**反应命中的来袭元素
            // 不附着**；本技能 AttachElement 原子对已反应目标跳过，无反应命中才附着〔覆盖〕）
            var reactedHits = new HashSet<string>();

            foreach (var atom in skillData.effects)
            {
                if (atom == null || (atom.trigger != SkillEffectTrigger.OnHit
                    && !(firstContact && atom.trigger == SkillEffectTrigger.OnContact))) continue;

                // 群体语义（水之浅唱治疗）：以施法者为中心 radiusKey 半径内我方存活各编译一次（含施法者）
                //（P3 欧氏 cm 域：radiusKey 资产迁厘米值〔HealRadius 1 格→100〕直比，全整数零开方）
                if (atom.targetFilter == SkillEffectTargetFilter.CasterRadiusAllies
                    || atom.targetFilter == SkillEffectTargetFilter.CasterRadiusEnemies)
                {
                    foreach (var ally in RadiusTargets(sliceSnapshot, casterState, skillData, atom, sim.GetUnit(action.unitId)))
                    {
                        if (atom.kind == SkillEffectKind.AttachElement && reactedHits.Contains(ally.unitId)) continue;
                        if (CompileAtom(sim, action, sliceSnapshot, skillData, atom, ally.unitId, casterState,
                                attackPercent, delivery, fromCell, hitPointX, hitPointY, launchSeconds, hitSeconds,
                                effects, EnergyEffect.CategorySkillHitGain))
                            reactedHits.Add(ally.unitId);
                    }
                    continue;
                }

                // 行动者语义（战技获能 B6a，docs/18 决策七）：targetFilter=Caster → 受益者=施法者
                // （行动者）——命中敌不充能、多次命中只获一次（同片应用层按 目标+类别 去重，BattleResolver）。
                // 2026-09-25 修复：此前三战技获能原子 targetFilter 误配 Target，+10 元能发给了被命中的敌人
                if (atom.targetFilter == SkillEffectTargetFilter.Caster)
                {
                    // 反应命中的来袭元素不附着（决策二十五）——Caster 指向的附着原子同样跳过
                    if (atom.kind == SkillEffectKind.AttachElement && reactedHits.Contains(action.unitId)) continue;
                    if (CompileAtom(sim, action, sliceSnapshot, skillData, atom, action.unitId, casterState,
                            attackPercent, delivery, fromCell, hitPointX, hitPointY, launchSeconds, hitSeconds,
                            effects, EnergyEffect.CategorySkillHitGain))
                        reactedHits.Add(action.unitId);
                    continue;
                }

                // 反应命中的来袭元素不附着（决策二十五）——命中目标的附着原子跳过
                if (atom.kind == SkillEffectKind.AttachElement && reactedHits.Contains(targetUnitId)) continue;
                if (CompileAtom(sim, action, sliceSnapshot, skillData, atom, targetUnitId, casterState,
                        attackPercent, delivery, fromCell, hitPointX, hitPointY, launchSeconds, hitSeconds,
                        effects, EnergyEffect.CategorySkillHitGain))
                    reactedHits.Add(targetUnitId);
            }

            if (ConstellationRules.TrySkillRule(sim.GetUnit(action.unitId), skillData,
                    ConstellationRuleKind.BuffOnSkillHit, out var rule)
                && rule.AppliedBuff is { } buff)
            {
                var targetState = SkillHitResolver.FindUnitState(sliceSnapshot, targetUnitId);
                if (targetState != null && targetState.isCorpse == 0)
                {
                    effects.Add(new ApplyBuffEffect(action.unitId, targetUnitId, (int)buff.buffType, 1,
                        durationSeconds: rule.Value(), sourceSkillId: (int)rule.Source.skillID,
                        buffKey: buff.name) { HitSeconds = hitSeconds });
                }
            }
            return effects;
        }

        // ==================== 元素伤害统一出口（2026-10-01 拍板「与正常伤害一致，全部统一」=docs/18 决策二十三） ====================

        /// <summary>元素伤害统一编译出口：反应预判（附着读片内编译视图，融化=易伤/蒸发=增伤/冻结=控制/
        /// 超导=减防 Buff，docs/06）→ DamagePipeline 全乘区（防御/易伤/增伤；Request=null 纯附着事件跳过伤害）
        /// → 反应事实+冻结 Buff+1:1 消耗（视图即时推进）。**返回=来袭元素已被本出口处置完毕**——调用方
        /// 据此跳过自带附着：①发生反应（双方 1:1 全消耗、等层零残留，决策二十五）②0 层（纯伤害不反应
        /// 不附着——燃烧 DoT 终点语义，决策七十四修订决策二十三）③剩余层已在本出口内附着（docs/06 §6.3
        /// 「多余的元素仍然附着」）。无反应命中才由调用方附着〔覆盖〕。正常命中（CompileAtom Damage 原子）、
        /// 光环 tick（歌声之环/寒冰之棱）、反应 DoT（燃烧）、纯附着（环附着我方）共用。
        /// **冻结层兜底（决策七十四「冻结 Buff 可作为冰元素参与反应」）**：附着为空且目标冻结时，
        /// 冻结 Buff=第二冰源参与融化（火）/超导（雷）——每秒=1 层、消耗=min(层数, 冻结秒)秒、
        /// 归零立即解冻；水不与冻结层反应（平衡拍板「唯独冰水不反应，正常附着」）。
        /// 级别公式= min(双方层数)（docs/06 §6.3 多层消耗强化反应级别——2层火+2层冰=2级融化）</summary>
        public static bool CompileElementalDamage(BattleSimState sim, string attackerId, string targetUnitId,
            UnitState targetState, ElementType element, DamageRequest request,
            float launchSeconds, float hitSeconds, List<BattleEffect> effects,
            int delivery = 0, BattleCell fromCell = default, float hitPointX = 0f, float hitPointY = 0f,
            int incomingLayers = 1)
        {
            // 0 层=纯伤害不反应不附着（决策七十四修订决策二十三：燃烧 DoT 回归 0 层终点语义——
            // 仍视为火伤吃防御/易伤/增伤/暴击与「造成火伤」类触发器，但不参与反应预判、不附着）
            bool zeroLayer = incomingLayers <= 0;

            // 附着读片内编译视图（2026-10-01 双蒸发修复）：快照只是初值，同段前序命中的反应消耗/
            // 新附着随编译序对后续命中可见（安柏双箭打一层水=第一发蒸发消耗、第二发见空平直）
            var dyed = sim.GetCompileDye(targetUnitId, targetState);
            var dyedLayers = sim.GetCompileDyeLayers(targetUnitId, targetState);
            ReactionOutcome outcome = zeroLayer
                ? new ReactionOutcome()
                : ElementReactionResolver.Preview(dyed, dyedLayers, element, incomingLayers);

            // 冻结层兜底（决策七十四）：附着为空（含被前序命中反应消耗后）且目标处于冻结时，
            // 冻结 Buff 作为第二冰源参与反应——同片多命中逐发消耗（编译视图推进，双蒸发同机制）
            bool viaFreeze = false;
            if (!zeroLayer && !outcome.HasReaction && dyed == ElementType.Physical)
            {
                int freezeSeconds = sim.GetCompileFreezeSeconds(targetUnitId);
                if (freezeSeconds > 0)
                {
                    var freezeOutcome = ElementReactionResolver.PreviewFreezeLayer(element, incomingLayers, freezeSeconds);
                    if (freezeOutcome.HasReaction)
                    {
                        outcome = freezeOutcome;
                        viaFreeze = true;
                    }
                }
            }

            if (request != null)
            {
                // 暴击判定（2026-10-02 幸运暴击批，docs/18 决策二十七）：幸运=暴击率（20 点=20%、
                // 负值恒不暴、默认 0=无暴击）——roll 走 sim 种子 RNG 单出口（BattleSimState.RollChance，
                // 回放/联机确定性）；理智=暴击效果（默认 50=×1.5）经 CritBonus 注入独立乘区。
                // 本方法=全伤害唯一编译出口（正常命中/光环 tick/DoT 全经此），判定收拢于此=所有伤害
                // 都可暴击（docs/05 §5.6）；0 层伤害（燃烧）同经此=照常可暴
                var attackerStats = request.Attacker?.GetUnitComponent<UnitStats>();
                bool isCrit = attackerStats != null && sim.RollChance(attackerStats.Luck);
                if (isCrit) request.CritBonus = attackerStats.Sanity / 100f;

                request.VulnerabilityBonus = outcome.VulnerabilityBonus;
                request.DamageBonusDelta = outcome.DamageBonusDelta
                    + ResolveTeamDamageBonus(sim, attackerId, targetState, request.Target) / 100f;
                var result = DamagePipeline.Calculate(request);
                if (!result.Cancelled && result.FinalDamage > 0)
                    effects.Add(new DamageEffect(attackerId, targetUnitId, result.FinalDamage, (int)element,
                        delivery, fromCell, hitPointX, hitPointY, outcome.ReactionType,
                        Mathf.RoundToInt(launchSeconds * 1000f))
                    { HitSeconds = hitSeconds, IsCrit = isCrit }); // 吸血治疗继承命中时刻（WYSIWYG）+暴击事实传命令层
            }
            if (outcome.HasReaction)
            {
                if (viaFreeze)
                {
                    // 冻结层消耗（决策七十四）：消耗=级别秒；归零立即解冻（应用层 ConsumeFreezeEffect）
                    effects.Add(new ConsumeFreezeEffect(attackerId, targetUnitId, outcome.FreezeConsumed)
                    { HitSeconds = hitSeconds });
                    sim.ConsumeCompileFreeze(targetUnitId, outcome.FreezeConsumed); // 后续命中见已扣减的冻结秒
                }
                else
                {
                    // 反应 1:1 消耗被反应附着（docs/06 §6.3）——段内后续命中/tick 不再见旧附着；
                    // 多层剩余层仍附着（「多余的元素仍然附着」）；等层零残留=Physical（决策二十五）
                    int dyedLeft = dyedLayers - outcome.DyedConsumed;
                    if (dyedLeft > 0) sim.SetCompileDye(targetUnitId, dyed, dyedLeft);
                    else sim.SetCompileDye(targetUnitId, ElementType.Physical);
                }
                // 反应事实载体（两路统一产出——冻结层路径附着本就为空，客户端清附着=无害 no-op；
                // 融化伤害已并入 DamageEffect；ConsumedLayers=应用层按层减附着，viaFreeze=0 无消耗）
                effects.Add(new ReactionEffect(attackerId, targetUnitId, outcome.ReactionType, outcome.Level)
                {
                    HitSeconds = hitSeconds, // 客户端到点清附着图标（反应消耗可见）
                    ConsumedLayers = viaFreeze ? 0 : outcome.DyedConsumed,
                });
                if (outcome.BuffType >= 0)
                {
                    // 反应类 Buff 具名身份（决策五十七+七十六）：超导减防走具名资产（outcome.BuffKey=
                    // Buff_Superconduct，与冰棱减防异资产同族共存）；冻结维持族首资产回落
                    // HitSeconds=命中时刻——冻结/超导徽章随箭到才挂（WYSIWYG，决策七十六复测返修）
                    var reactCfg = BuffConfig.OfType((BuffType)outcome.BuffType);
                    effects.Add(new ApplyBuffEffect(attackerId, targetUnitId, outcome.BuffType, outcome.Level,
                        buffKey: outcome.BuffKey ?? reactCfg?.name)
                    {
                        HitSeconds = hitSeconds,
                    });
                    if (reactCfg is FreezeBuffConfig freezeCfg)
                        sim.RefreshCompileFreeze(targetUnitId, FreezeBuff.DurationOf(freezeCfg, outcome.Level));
                }
                // 多余的来袭层仍附着（docs/06 §6.3 双向：等层=不附着〔决策二十五〕；2层火 vs 1层冰=
                // 1级融化+剩1层火附着；2层火 vs 2秒冻结=2级融化清零全耗）
                int incomingLeft = incomingLayers - outcome.Level;
                if (incomingLeft > 0)
                {
                    AppendAttachment(sim, attackerId, targetUnitId, targetState, element, incomingLeft, hitSeconds, effects);
                }
            }
            return zeroLayer || outcome.HasReaction; // 0层/反应=来袭已被处置，调用方跳过自带附着
        }

        // 技能、光环和反应剩余层共享同一编译视图。环境泡湿是强制覆盖，不走这里。
        internal static void AppendAttachment(BattleSimState sim, string sourceId, string targetId,
            UnitState targetState, ElementType element, int layers, float hitSeconds, List<BattleEffect> effects)
        {
            if (sim.CombatSystemsEnabled && sim.GetCompileDye(targetId, targetState) == element)
                layers = Math.Max(layers, sim.GetCompileDyeLayers(targetId, targetState));
            effects.Add(new AttachElementEffect(sourceId, targetId, (int)element, layers) { HitSeconds = hitSeconds });
            sim.SetCompileDye(targetId, element, layers);
        }

        // ==================== 单原子编译（OnCast/OnHit 共用） ====================

        /// <summary>状态条件全队增伤：实际伤害与 AI 共用；只取稳定单位顺序中首个匹配规则，不叠加。</summary>
        internal static int ResolveTeamDamageBonus(BattleSimState sim, string attackerId, UnitState targetState,
            Unit liveTarget = null)
        {
            // 直击读快照，秒拍光环和即时反击没有片前快照，读伤害请求上的目标。
            if (targetState != null ? (targetState.buffs?.Count ?? 0) == 0 : (liveTarget?.Buffs?.Count ?? 0) == 0)
                return 0;

            var attackerIdentity = sim.GetUnit(attackerId)?.GetUnitComponent<UnitIdentity>();
            var targetTeam = targetState != null ? (TeamType)targetState.team : liveTarget.GetUnitComponent<UnitIdentity>()?.Team;
            if (attackerIdentity == null || !targetTeam.HasValue || targetTeam == attackerIdentity.Team) return 0;
            foreach (var kv in sim.SortedUnits())
            {
                var unit = kv.Value;
                if (unit == null || !unit.HasSelectedConstellations || BattleSimState.IsDead(unit)) continue;
                var identity = unit.GetUnitComponent<UnitIdentity>();
                if (identity == null || identity.Team != attackerIdentity.Team) continue;
                foreach (var rule in ConstellationRules.Of(unit, ConstellationRuleKind.TeamDamageAgainstStatus))
                {
                    if (rule.Config.buff is not BuffConfig status) continue;
                    if (targetState != null)
                    {
                        foreach (var buff in targetState.buffs)
                            if (buff != null && buff.type == (int)status.buffType) return rule.Value();
                    }
                    else
                    {
                        foreach (var buff in liveTarget.Buffs)
                            if (buff != null && buff.Type == status.buffType) return rule.Value();
                    }
                }
            }
            return 0;
        }

        /// <summary>返回该命中是否已处理元素附着；调用方据此避免重复施加附着原子。</summary>
        private static bool CompileAtom(BattleSimState sim, ActionData action, BattleSnapshot snapshot,
            SkillConfig.SkillData skillData, SkillEffectConfig atom, string targetUnitId, UnitState casterState,
            int attackPercent, int delivery, BattleCell fromCell, float hitPointX, float hitPointY,
            float launchSeconds, float hitSeconds, List<BattleEffect> effects, int energyCategory)
        {
            var attacker = sim.GetUnit(action.unitId);
            var target = sim.GetUnit(targetUnitId);
            if (attacker == null || target == null) return false;
            var targetState = SkillHitResolver.FindUnitState(snapshot, targetUnitId);
            if (targetState == null) return false; // 快照中不存在（瞬发读片初状态）

            // 作用条件（B-3 ② 单点收口——OnCast 指向/OnHit 命中/施法者分支全过此闸）：
            // 按目标存活态过滤（复苏/增益分支分叉声明）/ tag 条件（TargetHasTag/TargetNotHasTag——
            // 目标 UnitTag 载荷过滤，首个消费方=蒲公英酒「酒鬼角色不减少理智」）；
            // None=无条件（存量原子零行为变化）
            if (!PassesCondition(atom, targetState, target)) return false;

            switch (atom.kind)
            {
                case SkillEffectKind.Damage:
                {
                    var attackerElement = attacker.GetUnitComponent<UnitElement>()?.SelfElement ?? ElementType.Physical;
                    var element = atom.element != ElementType.Physical ? atom.element : attackerElement;

                    // stats 取活态 UnitStats（当前片内无属性突变点=与片前快照恒等；未来若引入片中属性
                    // 变化——光环/移动触发效果等——须统一改读快照，防快照纪律分叉，2026-09-27 复审注记）
                    var request = new DamageRequest
                    {
                        Attacker = attacker,
                        Target = target,
                        Element = (int)element,
                    };
                    // 伤害基准分流（docs/20 §5.1）：BasedOnAttack=百分比×攻击（现行为——百分比由判定编译注入）；
                    // BasedOnMaxHealth=百分比×施法者最大生命（水之浅唱——治疗角色伤害吃生命）→ FlatDamage 加法区承载
                    var damageParam = FindParam(skillData, atom.paramKey);
                    if (damageParam != null && damageParam.baseType == SkillBaseType.BasedOnMaxHealth)
                    {
                        var casterStats = attacker.GetUnitComponent<UnitStats>();
                        request.AttackPercent = 0;
                        // float 除法至管线末点单次截断（2026-09-27 复审修复+拍板「舍弃小数」：
                        // 原 int 截断=双取整点；现中途全 float、DamagePipeline 末点 FloorToInt）
                        request.FlatDamage = casterStats != null
                            ? casterStats.GetStatStruct(StatType.HP).Max * attackPercent / 100f : 0;
                    }
                    else
                    {
                        request.AttackPercent = attackPercent;
                    }
                    // 统一元素伤害出口（2026-10-01 拍板「全部统一」=docs/18 决策二十三）：正常命中/光环
                    // tick/反应 DoT 共用反应预判+全乘区链；返回=来袭已被处置（反应消耗/0层/剩余层附着）
                    // ——CompileOnHit 据此跳过本技能 AttachElement 原子（无反应才附着）
                    return CompileElementalDamage(sim, action.unitId, targetUnitId, targetState, element, request,
                        launchSeconds, hitSeconds, effects, delivery, fromCell, hitPointX, hitPointY,
                        atom.elementLayers); // 层数（决策七十四铺路：0=纯伤害/1=默认/N=多层强化级别）
                }

                case SkillEffectKind.Heal:
                {
                    // 治疗换算出口（docs/11 裸 int 坑）：编译时按 baseType 换算后传值——Fixed=直读、
                    // BasedOnMaxHealth=百分比×施法者最大生命（2026-09-30 拍板翻转，GI 语义）、
                    // BasedOnTargetMaxHealth=百分比×目标最大生命、BasedOnAttack=百分比×施法者攻击。
                    // HitSeconds=命中时刻（OnHit 治疗如水之浅唱随投射物落地弹数字；OnCast 治疗恒 0=立即）
                    int amount = ResolveHealAmount(skillData, atom.paramKey, atom.value, attacker, target);
                    if (amount > 0)
                        effects.Add(new HealEffect(action.unitId, targetUnitId, amount) { HitSeconds = hitSeconds });
                    break;
                }

                case SkillEffectKind.ApplyBuff:
                {
                    int buffValue = atom.paramKey != SkillParamKey.None ? skillData.GetInt(atom.paramKey) : atom.value;
                    int stackLimit = atom.paramKey2 != SkillParamKey.None ? skillData.GetInt(atom.paramKey2) : 0;
                    int duration = atom.paramKey3 != SkillParamKey.None ? skillData.GetInt(atom.paramKey3) : 0;
                    // SourceSkillId=本技能（2026-10-06 头顶 Buff 图标批：延奏 AttackUp/凯亚加速/凛冽轮舞
                    // 寒冰之棱/闪耀奇迹歌声之环全经此原子——客户端按来源技能图标渲染）；
                    // TriggerSkill 链（延奏→变奏）按实际施加技能的 skillData 编译=来源随链归属正确。
                    // 决策五十七「资产即身份」：buffAsset 引用优先（具名 buff=资产名作 key，同资产叠层/
                    // 异资产同族共存）；null 回落 buffType（存量配置兼容——工厂按族找首资产）
                    // HitSeconds=命中时刻（OnCast 施放=0 立即；OnHit 命中类=箭到才挂徽章〔WYSIWYG，
                    // 决策七十六复测返修〕）
                    var resolvedBuffType = atom.buffAsset != null ? atom.buffAsset.buffType : atom.buffType;
                    string buffKey = atom.buffAsset != null ? atom.buffAsset.name : null;
                    int sourceSkillId = skillData != null ? (int)skillData.skillID : 0; // 物品原子（skillData=null）来源=0 无技能
                    effects.Add(new ApplyBuffEffect(action.unitId, targetUnitId, (int)resolvedBuffType, 1,
                        buffValue, stackLimit, duration, sourceSkillId, buffKey)
                    {
                        HitSeconds = hitSeconds,
                    });
                    if (sim.CombatSystemsEnabled && resolvedBuffType == BuffType.Freeze
                        && (atom.buffAsset ?? BuffConfig.OfType(resolvedBuffType)) is FreezeBuffConfig freezeCfg)
                        sim.RefreshCompileFreeze(targetUnitId, FreezeBuff.DurationOf(freezeCfg, 1));
                    break;
                }

                case SkillEffectKind.AttachElement:
                {
                    var attackerElement = attacker.GetUnitComponent<UnitElement>()?.SelfElement ?? ElementType.Physical;
                    var element = atom.element != ElementType.Physical ? atom.element : attackerElement;
                    if (element != ElementType.Physical) // 物理不附着（docs/06）
                    {
                        int layers = Mathf.Max(1, atom.elementLayers); // 附着原子层=0 视为 1（0层语义属 Damage 原子）
                        AppendAttachment(sim, action.unitId, targetUnitId, targetState, element, layers, hitSeconds, effects);
                    }
                    break;
                }

                case SkillEffectKind.EnergyGain:
                {
                    int delta = atom.paramKey != SkillParamKey.None ? skillData.GetInt(atom.paramKey) : atom.value;
                    // HitSeconds=命中时刻（战技获能「命中时才给」——客户端元能到点跳变，2026-09-25 拍板；
                    // OnCast 协奏元能恒 0=立即）
                    effects.Add(new EnergyEffect(targetUnitId, delta, energyCategory) { HitSeconds = hitSeconds });
                    break;
                }

                case SkillEffectKind.MoraPlunder:
                {
                    // 摩拉掠夺（B-3 首个资源类原子，霜袭「每命中一个敌人掠夺其 5 摩拉」）：被掠夺方=
                    // 命中敌人的所属玩家、掠夺方=施法者玩家（璃月先例=玩家池转移）；数值引参数表
                    // （paramKey=MoraPlunder）防双源；实际量按被掠夺方池钳出（ApplyEffects）
                    int amount = ConstellationRules.SkillValue(attacker, skillData, atom.paramKey, atom.value);
                    if (amount > 0)
                    {
                        var targetIdentity = target.GetUnitComponent<UnitIdentity>();
                        if (targetIdentity != null)
                            effects.Add(new MoraPlunderEffect(targetIdentity.OwnerPlayerID, action.playerId, amount)
                            {
                                HitSeconds = hitSeconds,
                            });
                    }
                    break;
                }

                case SkillEffectKind.Revive:
                {
                    // 复苏（B-3 ②，芭芭拉闪耀奇迹）：paramKey=Heal 键按 baseType 换算（BasedOnMaxHealth=
                    // 施法者最大生命——2026-09-30 拍板翻转，含受疗者治疗效率单源）；
                    // condition=TargetIsCorpse 保证目标为尸体，活体目标在条件闸已跳过；
                    // 应用=清尸体态+治疗（ReviveEffect 单效应原子化），命令=Revive
                    int amount = ResolveHealAmount(skillData, atom.paramKey, atom.value, attacker, target);
                    if (amount > 0)
                        effects.Add(new ReviveEffect(action.unitId, targetUnitId, amount));
                    break;
                }

                case SkillEffectKind.TriggerSkill:
                    CompileTriggeredSkill(sim, action, snapshot, target, targetUnitId, atom.targetSkillType, effects);
                    break;

                case SkillEffectKind.SanityChange:
                {
                    // 理智原子（2026-10-16 首个可打出物品批）：paramKey=None 时 value 直读（负=减少）；
                    // 产出 SanityEffect 单效应（应用层 ApplySanity 钳 -300~300 + StatChange(StatKindSanity)
                    // 命令链=歌声之环批既有链零新协议）；物品/技能/Buff 通用
                    int delta = atom.paramKey != SkillParamKey.None && skillData != null
                        ? skillData.GetInt(atom.paramKey) : atom.value;
                    effects.Add(new SanityEffect(targetUnitId, delta) { HitSeconds = hitSeconds });
                    break;
                }

                case SkillEffectKind.UseHandItem:
                {
                    // 使用手牌物品（2026-10-16 首个可打出物品批）：施放者玩家手牌持有 subType 子类型物品
                    // 则消耗 1 个并结算其效果（目标=本原子目标=饮用者）；无持有=空产出不阻断其他原子
                    //（「如果持有」条件语义——首个消费方=凯亚变奏冷血之剑「持有饮品会饮用1瓶」）。
                    // 从本片剩余库存锁定实际饮用的实例，再按那张物品编译；同一瓶不能被两个变奏共享。
                    ItemName itemName;
                    var payments = sim.ReserveCompilePayments();
                    if (payments != null)
                    {
                        if (!payments.TryReserveUse(sim, action.playerId, atom.subType, out itemName)) break;
                    }
                    else
                    {
                        var entries = ResourceGate.CollectAnyItems(sim, action.playerId, atom.subType);
                        if (entries.Count == 0) break;
                        itemName = entries[0].item;
                        effects.Add(new ItemConsumeEffect(action.playerId, atom.subType, 1));
                    }
                    var itemConfig = Wargame.Instance?.Context?.Get<ItemConfig>();
                    var itemData = itemConfig?.GetItemData(itemName);
                    if (itemData != null && itemData.HasEffects)
                        CompileItemUse(sim, action.playerId, target, snapshot, itemData, effects);
                    break;
                }

                default:
                    // 2026-09-27 复审修复（对齐 BattleEffectCommandAudit 哲学）：未接编译的原子 kind
                    // 此前静默 no-op——新 kind 忘接编译器/配置误填=效果无声丢失，Warn 暴露
                    GICLog.Warn($"[EffectCompiler] 未接编译的效果原子 kind={atom.kind}（{skillData?.skillID} → target={targetUnitId}）——" +
                                $"该原子不产出任何效应；新 kind 请在 CompileAtom 接入，误配请修 SkillConfig");
                    break;
            }
            return false;
        }

        /// <summary>效果原子作用条件（B-3 ②，docs/11「IfCorpse 条件原子」）：按目标存活态过滤——
        /// TargetIsCorpse/TargetIsAlive（复苏与增益分支同技能分叉声明）；tag 条件（2026-10-16 首个可
        /// 打出物品批）TargetHasTag/TargetNotHasTag=目标 UnitTag 载荷过滤（UnitTag 的首个效果条件
        /// 消费——此前 tags 运行时唯一逻辑消费=Core 核心判定）；None=无条件。</summary>
        private static bool PassesCondition(SkillEffectConfig atom, UnitState targetState, Unit target)
        {
            switch (atom.condition)
            {
                case SkillEffectCondition.TargetIsCorpse: return targetState.isCorpse != 0;
                case SkillEffectCondition.TargetIsAlive: return targetState.isCorpse == 0;
                case SkillEffectCondition.TargetHasTag: return HasTag(target, atom.requiredTag);
                case SkillEffectCondition.TargetNotHasTag: return !HasTag(target, atom.requiredTag);
                default: return true;
            }
        }

        /// <summary>目标单位 tag 判定（tag 条件原子用）：requiredTag=None=恒过（载荷缺配置防御）；
        /// 无 RawData/无 tags=不含（协议核心等代码生成单位天然不过 HasTag 档）</summary>
        private static bool HasTag(Unit unit, UnitTag tag)
        {
            if (tag == UnitTag.None) return true;
            var tags = unit?.RawData?.tags;
            if (tags == null) return false;
            return System.Array.IndexOf(tags, tag) >= 0;
        }

        /// <summary>治疗量换算（docs/20 §5.1 基准纪律）：Fixed=value、BasedOnMaxHealth=百分比×**施法者**
        /// 最大生命（2026-09-30 用户拍板翻转旧「被治疗者各自」口径——GI 语义：治疗量随施法者成长、
        /// 与伤害基准 BasedOnMaxHealth=施法者对称）、BasedOnAttack=百分比×施法者攻击；
        /// paramKey=None 时用 value（Fixed 语义）。
        /// 末段乘**受疗者治疗效率**（协议核心批 2026-09-29 拍板「治疗效率-50%」——目标侧结算：
        /// 全单位默认 100=零行为变化；协议核心 50=守家续航减半防不死流；UnitStats.HealEfficiency 经
        /// Buff 修饰符同生效=GetFinalStat 口径）。internal=三脑治疗估值镜像（CompanionBrain/
        /// PlayerQuotaBrain）同走此单出口，勿再手抄公式（旧镜像已收口）</summary>
        internal static int ResolveHealAmount(SkillConfig.SkillData skillData, SkillParamKey paramKey, int fallbackValue,
            Unit attacker, Unit target)
        {
            var param = FindParam(skillData, paramKey != SkillParamKey.None ? paramKey : SkillParamKey.None);
            int rawValue;
            SkillBaseType baseType;
            if (param != null)
            {
                rawValue = ConstellationRules.SkillValue(attacker, skillData, paramKey, param.value);
                baseType = param.baseType;
            }
            else
            {
                rawValue = fallbackValue;
                baseType = SkillBaseType.Fixed;
            }
            if (paramKey == SkillParamKey.None) baseType = SkillBaseType.Fixed;

            var attackerStats = attacker.GetUnitComponent<UnitStats>();
            var targetStats = target.GetUnitComponent<UnitStats>();
            int amount;
            switch (baseType)
            {
                case SkillBaseType.BasedOnMaxHealth:
                    // float 计算后末点截断（2026-09-27 拍板「最终治疗舍弃小数点」——FloorToInt；
                    // 消除中途 int 截断的双取整点，最终值与旧 int 截断口径一致：205 血×8%=16.4→16）
                    // 基准=施法者最大生命（2026-09-30 拍板翻转：原读被治疗者各自）
                    amount = attackerStats != null ? Mathf.FloorToInt(attackerStats.GetStatStruct(StatType.HP).Max * rawValue / 100f) : 0;
                    break;
                case SkillBaseType.BasedOnTargetMaxHealth:
                    // 目标档（枚举词汇表显式前缀对——「按目标自身体型奶」类语义；现役无配置=休眠，
                    // 展示层 SkillDescriptionBuilder 已渲染「目标最大生命值」，结算侧补全对齐 docs/20 §5.1）
                    amount = targetStats != null ? Mathf.FloorToInt(targetStats.GetStatStruct(StatType.HP).Max * rawValue / 100f) : 0;
                    break;
                case SkillBaseType.BasedOnAttack:
                    amount = attackerStats != null ? Mathf.FloorToInt(attackerStats.Attack * rawValue / 100f) : 0;
                    break;
                default: // Fixed/Percent=直读（Percent 语境百分比由技能语义指定，治疗无语境默认直读）
                    amount = rawValue;
                    break;
            }
            // 治疗效率双乘区（施法者+受疗者，self 单次——单出口见 ApplyHealEfficiency）
            return ApplyHealEfficiency(attacker, target, amount);
        }

        /// <summary>治疗效率乘区**单出口**（2026-10-01 拍板「治疗效率应当对所有的回血生效，无论是
        /// 吸血还是被治疗」+追加拍板「发起治疗者也应当乘上治疗效率，例如+50%治疗效率的芭芭拉治疗
        /// 其它角色；但自己治疗自己时，治疗效率不会乘两次」）：**双侧乘区**——施法者效率×受疗者效率
        /// /100（各自独立百分比，默认 100 恒等原值）；**施法者==受疗者只乘一次**（按该单位效率——
        /// 防 self 双乘：150% 效率奶自己=×150%，非 ×225%）；负效率钳 0、整数地板=末点截断口径。
        /// **一切回血统一消费**——被治疗（ResolveHealAmount 末段）、吸血（受疗者=攻击者自身=单次）、
        /// 光环 tick 治疗（歌声之环：施法者=施加者芭芭拉）、碎裂回血（寒冰之棱）勿在各回血点手抄
        /// 乘区；治疗估值链（AI 双脑走 ResolveHealAmount）自动同源</summary>
        internal static int ApplyHealEfficiency(Unit caster, Unit target, int amount)
        {
            if (amount <= 0) return 0;
            int casterEfficiency = EfficiencyOf(caster);
            int targetEfficiency = EfficiencyOf(target);
            // 同一单位=单次（self 双乘防线）；跨单位=双侧相乘归一（150%×150%→225）
            int efficiency = caster == target
                ? casterEfficiency
                : casterEfficiency * targetEfficiency / 100;
            if (efficiency == 100) return amount;
            return amount * Mathf.Max(0, efficiency) / 100;
        }

        /// <summary>单位治疗效率（无属性/无组件回落 100=恒等）</summary>
        private static int EfficiencyOf(Unit unit)
        {
            var stats = unit?.GetUnitComponent<UnitStats>();
            return stats != null ? stats.HealEfficiency : 100;
        }

        private static SkillParam FindParam(SkillConfig.SkillData skillData, SkillParamKey key)
        {
            if (skillData == null || skillData.customParams == null || key == SkillParamKey.None) return null;
            foreach (var p in skillData.customParams)
                if (p.key == key) return p;
            return null;
        }

        /// <summary>读取第一段判定轨射程（厘米），无声明时走通用射程。</summary>
        public static int DirectionRangeCmOf(SkillTimelineAsset timeline)
        {
            var clips = TickSkillGeometry.JudgmentClips(timeline, out bool isBurst);
            return new TickSkillGeometry.LineSpec(clips.Count > 0 ? clips[0] : null, isBurst).RangeCm;
        }
    }
}
