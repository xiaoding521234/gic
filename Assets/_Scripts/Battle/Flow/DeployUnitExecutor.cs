using System;
using System.Collections.Generic;
using GIC.Framework;
using GIC.Data;
using UnityEngine;
namespace GIC.Battle
{
    /// <summary>
    /// 出战角色执行器（B6c，docs/18 决策七 + docs/05 §5.1）：校验链=配置存在 → 精确手牌来源（Host 权威）→
    /// 角色共享 CD／建筑核心前置与同时施工上限 → 升命分支（仅 3★+角色）→ 落点合法 → 摩拉够 → 生成单位。
    /// 初始角色卡无限但仍付部署费；购买来源卡部署费为 0；非初始卡在成功新部署或升命后消耗 1 张。
    /// 建筑取消前置星级链与总数量上限，同时施工最多 3 座，部署后由 BuildingConstructionSystem 推进。
    /// 落点使用自己已完工建筑的锚并集与碰撞判定；各锚点半径读取 UnitData 独立配置。
    /// 直产命令（Summon+StatChange(Mora)），不走 BattleEffect 效应链（资源/召唤不是单位效应）。
    /// </summary>
    public static class DeployUnitExecutor
    {
        /// <summary>部署半径单源：读取锚点建筑的 UnitData 独立配置（厘米）。
        /// Host、AI 环扫与客户端预览共用；核心优先只影响搜索顺序，不再决定部署半径。</summary>
        public static int DeployRadiusOf(UnitConfig.UnitData anchorData, bool deployIsBuilding)
        {
            if (anchorData == null) return 0;
            return Math.Max(0, deployIsBuilding
                ? anchorData.deployAnchorBuildingRadiusCm : anchorData.deployAnchorCharacterRadiusCm);
        }

        /// <summary>部署锚点集合：自己（不共享队友）的存活已完工建筑全集。
        /// 核心优先，其余按 unitId 升序；每项直接携带该建筑的部署半径配置。</summary>
        public static List<(BattleCell cell, UnitConfig.UnitData data)> CollectDeployAnchors(BattleSimState sim, string playerId)
        {
            var result = new List<(BattleCell, UnitConfig.UnitData)>();
            List<(string unitId, BattleCell cell, UnitConfig.UnitData data)> others = null;
            foreach (var kv in sim.SortedUnits())
            {
                var unit = kv.Value;
                if (unit == null || BattleSimState.IsDead(unit)) continue;
                var identity = unit.GetUnitComponent<UnitIdentity>();
                if (identity == null || identity.OwnerPlayerID != playerId) continue;
                var data = unit.RawData;
                if (data == null || data.unitType != UnitType.Building || unit.IsUnderConstruction) continue;
                var cell = sim.GetPosition(kv.Key);
                if (BattleHeuristics.IsCore(unit))
                {
                    result.Add((cell, data)); // 核心只决定搜索顺序，不决定部署半径。
                    continue;
                }
                if (others == null) others = new List<(string, BattleCell, UnitConfig.UnitData)>();
                others.Add((kv.Key, cell, data));
            }
            if (others != null)
            {
                others.Sort((a, b) => string.CompareOrdinal(a.unitId, b.unitId));
                foreach (var o in others) result.Add((o.cell, o.data));
            }
            return result;
        }

        /// <summary>同时施工建筑上限（M2）：只限制施工中数量，完工建筑不占名额。</summary>
        public const int MaxBuildingsPerPlayer = 3;

        /// <summary>部署落点合法（角色/建筑统一，**格轨**——HUD 格落点路径）：**自己存活建筑锚
        /// 并集**欧氏半径内（锚/落点均按格心 cm 判定）+ 地形层（按部署单位常态
        /// 移动类型）+ 格碰撞判定链（体积+阻挡——自由落点走
        /// IsDeployPointValid 圆重叠判定）。客户端镜像预判=BattleHud.CanDeployEnterPreview</summary>
        public static bool IsDeployCellValid(BattleSimState sim, string playerId, BattleCell cell,
            UnitConfig.UnitData deployData)
        {
            if (sim.CombatSystemsEnabled)
                return IsDeployPointValid(sim, playerId, cell.CenterXCm, cell.CenterYCm, deployData);
            if (!sim.Map.HasTile(cell.x, cell.y)) return false;
            // 锚点层：落点须落在任一自己存活建筑锚的部署半径内——
            // 多锚并集（锚序/半径=CollectDeployAnchors/DeployRadiusOf 单源；
            // 欧氏 cm 域：格心距平方 ≤ 半径²）
            bool deployIsBuilding = deployData != null && deployData.unitType == UnitType.Building;
            bool withinAnchor = false;
            foreach (var anchor in CollectDeployAnchors(sim, playerId))
            {
                long radiusCm = DeployRadiusOf(anchor.data, deployIsBuilding);
                long dx = cell.CenterXCm - anchor.cell.CenterXCm;
                long dz = cell.CenterYCm - anchor.cell.CenterYCm;
                if (dx * dx + dz * dz <= radiusCm * radiusCm)
                {
                    withinAnchor = true;
                    break;
                }
            }
            if (!withinAnchor) return false;

            // 地形层：按部署单位常态移动类型（步行不可入水等，与移动进入判定同构）
            var forceType = deployData?.normalMoveType ?? ForceType.Walk;
            if (!sim.Map.IsPassable(cell.x, cell.y, forceType)) return false;

            // 碰撞层（P6 残留审计 B1 单源，docs/active/49）：旧「格体积上限 3 + 阻挡规则」链退役——
            // 与自由落点 IsDeployPointValid 统一走碰撞圆重叠判定（蓝图 §3.2「格容量上限退役」）。
            // AI 配额脑仍上交 deployCell，本方法=其唯一入口，规则必须与玩家自由落点一致。
            return !HasCollisionOverlap(sim, cell.CenterXCm, cell.CenterYCm, deployData);
        }

        /// <summary>碰撞圆重叠判定（P6 残留审计 B1/B2 单源）：落点与一切在场单位（存活+尸体）
        /// 的碰撞圆不重叠。半径=BattleMetrics.CylinderDiameterOf × 格宽 /2（与受击圆柱同源）。</summary>
        private static bool HasCollisionOverlap(BattleSimState sim, int xCm, int zCm,
            UnitConfig.UnitData selfData)
        {
            int selfRadiusCm = Mathf.RoundToInt(
                BattleMetrics.CylinderDiameterOf(selfData) * CellMetrics.CellSizeCm * 0.5f);
            foreach (var kv in sim.SortedUnits())
            {
                var other = kv.Value;
                if (other == null) continue;
                if (sim.CombatSystemsEnabled && !MovementCollision.IsOnPlane(other, CollisionPlaneOf(selfData))) continue;
                var otherPos = sim.GetPosCm(other);
                int otherRadiusCm = Mathf.RoundToInt(
                    BattleMetrics.CylinderDiameterOf(other) * CellMetrics.CellSizeCm * 0.5f);
                long touch = selfRadiusCm + otherRadiusCm;
                long dx = otherPos.x - xCm;
                long dz = otherPos.y - zCm;
                if (dx * dx + dz * dz < touch * touch) return true;
            }
            return false;
        }

        /// <summary>按厘米验证部署圆：完整占地能站立、圆心在现有建筑锚半径内、与同层身体不重叠。</summary>
        public static bool IsDeployPointValid(BattleSimState sim, string playerId, int xCm, int zCm,
            UnitConfig.UnitData deployData)
        {
            if (sim.CombatSystemsEnabled)
                return CheckDeployPoint(sim, playerId, new Vector2Int(xCm, zCm), deployData) == BattleTerrainRules.Placement.Allowed;

            var cell = BattleCell.FromCm(xCm, zCm);
            if (!sim.Map.HasTile(cell.x, cell.y)) return false;

            bool deployIsBuilding = deployData != null && deployData.unitType == UnitType.Building;
            bool withinAnchor = false;
            foreach (var anchor in CollectDeployAnchors(sim, playerId))
            {
                long radiusCm = DeployRadiusOf(anchor.data, deployIsBuilding);
                long dx = xCm - anchor.cell.CenterXCm;
                long dz = zCm - anchor.cell.CenterYCm;
                if (dx * dx + dz * dz <= radiusCm * radiusCm)
                {
                    withinAnchor = true;
                    break;
                }
            }
            if (!withinAnchor) return false;

            var forceType = deployData?.normalMoveType ?? ForceType.Walk;
            if (!sim.Map.IsPassable(cell.x, cell.y, forceType)) return false;

            // 碰撞圆重叠层：半格自由站位下「格内无单位」不再充分——圆重叠精确判定
            // （P6 残留审计 B1/B2：与格落点 IsDeployCellValid/召唤 CellCanHost 共用单源）
            return !HasCollisionOverlap(sim, xCm, zCm, deployData);
        }

        private static ForceType CollisionPlaneOf(UnitConfig.UnitData data)
            => data?.unitType != UnitType.Building && data?.normalMoveType == ForceType.Fly ? ForceType.Fly : ForceType.Walk;

        private static BattleTerrainRules.Placement CheckDeployTerrain(BattleMapData map, Vector2Int point,
            UnitConfig.UnitData data)
        {
            bool building = data?.unitType == UnitType.Building;
            var force = building ? ForceType.Walk : data?.normalMoveType ?? ForceType.Walk;
            if (map.HasFineTerrain) return BattleTerrainRules.CheckFootprint(map, point, RadiusOf(data), force, requireStable: building);
            return MovementCollision.CanStandOnTerrain(map, force, point)
                ? BattleTerrainRules.Placement.Allowed : BattleTerrainRules.Placement.Unsupported;
        }

        /// <summary>部署预览与提交共用连续占地校验；界面可过滤未揭雾单位。</summary>
        internal static BattleTerrainRules.Placement CheckDeployPoint(BattleSimState sim, string playerId,
            Vector2Int point, UnitConfig.UnitData data, Func<Unit, bool> visible = null)
        {
            int radius = RadiusOf(data);
            var fog = sim.FogFor(sim.GetTeamOf(playerId));
            if (fog != null)
            {
                if (!BattleTerrainRules.FitsBounds(sim.Map, point, radius)) return BattleTerrainRules.Placement.OutsideMap;
                if (!BattleTerrainRules.ClearFogSweep(sim.Map, fog, point, point, radius)) return BattleTerrainRules.Placement.Unexplored;
            }
            var terrain = CheckDeployTerrain(sim.Map, point, data);
            if (terrain != BattleTerrainRules.Placement.Allowed) return terrain;
            var plane = CollisionPlaneOf(data);
            bool anchor = false, occupied = false;
            foreach (var kv in sim.SortedUnits())
            {
                var unit = kv.Value;
                if (unit == null || (visible != null && !visible(unit))) continue;
                var center = sim.GetPosCm(unit);
                if (!anchor && MovementCollision.IsBuilding(unit) && !BattleSimState.IsDead(unit)
                    && !unit.IsUnderConstruction
                    && unit.GetUnitComponent<UnitIdentity>()?.OwnerPlayerID == playerId)
                    anchor = WithinDeployRadius(point.x, point.y, center.x, center.y, unit.RawData, data);
                if (!occupied && MovementCollision.IsOnPlane(unit, plane))
                    occupied = MovementCollision.Overlaps(point, center, radius + RTSMovementSystem.RadiusCmOf(unit));
            }
            if (!anchor) return BattleTerrainRules.Placement.OutsideDeployment;
            if (occupied || sim.WaterCrossings.Occupies(point, radius, plane, visible)) return BattleTerrainRules.Placement.Occupied;
            return BattleTerrainRules.Placement.Allowed;
        }

        internal static bool WithinDeployRadius(int x, int z, int anchorX, int anchorZ,
            UnitConfig.UnitData anchorData, UnitConfig.UnitData data)
        {
            long dx = (long)x - anchorX, dz = (long)z - anchorZ;
            long radius = DeployRadiusOf(anchorData, data?.unitType == UnitType.Building);
            return Math.Abs(dx) <= radius && Math.Abs(dz) <= radius && dx * dx + dz * dz <= radius * radius;
        }

        /// <summary>HUD 用过滤后的快照预判，不让隐藏的敌人影响颜色；正式上交仍以完整战场为准。</summary>
        internal static bool IsDeployPointValid(BattleMapData map, BattleSnapshot snapshot, UnitConfig config,
            string playerId, int x, int z, UnitConfig.UnitData data)
        {
            var point = new Vector2Int(x, z);
            if (data == null || config == null || snapshot == null
                || CheckDeployTerrain(map, point, data) != BattleTerrainRules.Placement.Allowed) return false;
            var plane = CollisionPlaneOf(data);
            int radius = RadiusOf(data);
            bool hasAnchor = false;
            foreach (var unit in snapshot.MainWorldUnits())
            {
                if (!Enum.TryParse(unit.unitName, out UnitName name)) continue;
                var other = config.GetUnitData(name);
                var center = new Vector2Int(unit.PosXCm(), unit.PosZCm());
                if (!hasAnchor && unit.playerId == playerId && unit.isCorpse == 0
                    && !unit.isUnderConstruction && other?.unitType == UnitType.Building)
                {
                    hasAnchor = WithinDeployRadius(x, z, center.x, center.y, other, data);
                }
                if (CollisionPlaneOf(other) == plane && MovementCollision.Overlaps(point, center, radius + RadiusOf(other)))
                    return false;
            }
            return hasAnchor;
        }

        internal static int RadiusOf(UnitConfig.UnitData data)
            => Mathf.RoundToInt(BattleMetrics.CylinderDiameterOf(data) * CellMetrics.CellSizeCm * 0.5f);

        /// <summary>
        /// 执行部署：校验+扣费+生成单位。成功=true 且返回命令（Summon+StatChange 摩拉变化；
        /// 升命跨层授予物品时追加 ItemGain 命令列表——安柏3命兔兔伯爵，装备批）。
        /// 校验链=配置存在 → 手牌成员（Host 权威）→ 落点合法 → 摩拉够。
        /// </summary>
        public static bool TryResolve(BattleSimState sim, ActionData action, out BattleCommand summonCommand,
            out BattleCommand moraCommand, out List<BattleCommand> itemGainCommands)
            => TryResolve(sim, action, out summonCommand, out moraCommand, out itemGainCommands, out _);

        /// <summary>完整部署结算。额外返回 CardPlay 命令，使客户端手牌镜像能按精确来源消耗并立即
        /// 读取共享 readyTick；旧五参数入口保留给既有编辑器回归钩子。</summary>
        public static bool TryResolve(BattleSimState sim, ActionData action, out BattleCommand summonCommand,
            out BattleCommand moraCommand, out List<BattleCommand> itemGainCommands,
            out BattleCommand cardPlayCommand)
        {
            summonCommand = null;
            moraCommand = null;
            itemGainCommands = null;
            cardPlayCommand = null;

            var config = Wargame.Instance?.Context?.Get<UnitConfig>();
            var unitName = (UnitName)action.deployUnitName;
            var data = config?.GetUnitData(unitName);
            if (data == null)
            {
                GICLog.Warn($"[DeployUnit] UnitConfig 无 {unitName}，部署落空");
                return false;
            }

            // 同 ID 不同来源是不同手牌条目。旧输入不指定来源时由 Sim 按固定优先级选择。
            var cardId = new CardId(unitName);
            var source = (HandCardSource)action.deployCardSource;
            var selectedCard = sim.DeckRotationEnabled ? sim.MatchDealtCard(action, cardId, 0, source)
                : sim.FindDeployCard(action.playerId, cardId, source);
            if (selectedCard == null)
            {
                GICLog.Warn($"[DeployUnit] {action.playerId} 手牌无 {unitName}（来源 {(HandCardSource)action.deployCardSource}），部署拒绝");
                return false;
            }

            bool isCharacter = data.IsCharacter;
            if (isCharacter && sim.IsCharacterCardCoolingDown(action.playerId))
            {
                GICLog.Info($"[DeployUnit] {action.playerId} 角色共享 CD 至 {sim.GetCharacterCardReadyTick(action.playerId)}，当前 {sim.CurrentTick}，打出 {unitName} 拒绝");
                return false;
            }

            // 建筑取消星级链和同种数量上限，只保留核心在场与最多三座同时施工。
            if (data.unitType == UnitType.Building)
            {
                if (!PassesBuildingStarGate(sim, action.playerId, data))
                {
                    GICLog.Info($"[DeployUnit] {action.playerId} 部署 {unitName} 被核心前置拦截");
                    return false;
                }
                if (!PassesBuildingLimit(sim, action.playerId, data))
                {
                    GICLog.Info($"[DeployUnit] {action.playerId} 同时施工建筑已达 {MaxBuildingsPerPlayer} 座，部署 {unitName} 拒绝");
                    return false;
                }
            }

            int cost = selectedCard.HasFreeDeploy ? 0 : data.GetEffectiveDeployCost();

            // 3★+角色同名在场只可升命；非初始角色卡在升命成功后同样消耗一张。
            var existingUnit = FindConstellationUpgradeTarget(sim, action.playerId, data);
            if (existingUnit != null)
            {
                if (!sim.TryGetUnitId(existingUnit, out var upgradedId) || upgradedId != action.targetUnitId) return false;
                int nextLevel = existingUnit.ConstellationLevel + 1;
                if (action.constellationLevel != nextLevel) return false;
                var options = ConstellationRules.NextOptions(existingUnit);
                var selected = ConstellationRules.PreferredOption(options);
                if (selected?.skill?.data == null) return false;
                if (!sim.TrySpendMora(action.playerId, cost))
                {
                    GICLog.Info($"[DeployUnit] {action.playerId} 摩拉不足（{sim.GetMora(action.playerId)}/{cost}），升命落空");
                    return false;
                }
                var preUpgradeChoices = existingUnit.ConstellationChoices.ToArray();
                if (!TryPrepareCharacterCardPlay(sim, action.playerId, data, selectedCard,
                        out cardPlayCommand, out int upgradeReadyTick))
                {
                    sim.ApplyMoraDelta(action.playerId, cost);
                    return false;
                }

                existingUnit.ConstellationLevel = nextLevel;
                existingUnit.ConstellationChoices.Clear();
                existingUnit.ConstellationChoices.AddRange(preUpgradeChoices);
                existingUnit.ConstellationChoices.Add(0);
                if (isCharacter) sim.SetCharacterCardReadyTick(action.playerId, upgradeReadyTick);
                summonCommand = BattleCommand.UpgradeConstellation(action.playerId, upgradedId, 0, 0, nextLevel, 0);
                if (sim.DeckRotationEnabled)
                {
                    var constellationCards = new List<HandCard>();
                    foreach (var option in options)
                    {
                        if (option?.skill?.data == null
                            || sim.DeckFor(action.playerId).HasPendingConstellation(unitName, (int)option.skill.data.skillID)) continue;
                        var card = sim.AddSpecialDeckCard(action.playerId, HandCardSource.Constellation,
                            unitName, option.skill.data.skillID);
                        if (card != null) constellationCards.Add(card);
                    }
                    sim.InsertNextGroup(action.playerId, constellationCards);
                    itemGainCommands ??= new List<BattleCommand>();
                    foreach (var card in constellationCards)
                        itemGainCommands.Add(BattleCommand.ActionCardState(action.playerId, HandCardSource.Constellation,
                            card.actionSkillId, unitName, 0, 0, 0, null, false, cardInstanceId: card.instanceId));
                }
                else
                {
                    int choice = (int)selected.skill.data.skillID;
                    existingUnit.ConstellationChoices[existingUnit.ConstellationChoices.Count - 1] = choice;
                    ConstellationApplier.ApplyPassives(existingUnit);
                    itemGainCommands = GrantConstellationItems(sim, existingUnit, upgradedId, action.playerId, selected.skill.data);
                }
                if (cost > 0)
                    moraCommand = BattleCommand.StatChange(action.playerId, 0, 0,
                        BattleCommand.StatKindMora, -cost);
                GICLog.Info($"[DeployUnit] {action.playerId} 升命 {unitName} → C{existingUnit.ConstellationLevel}（待选命座卡，摩拉 {cost}，来源 {selectedCard.Source}）");
                return true;
            }

            // 部署和升命不能因结算前战况改变而互相转换。
            if (!string.IsNullOrEmpty(action.targetUnitId) || action.constellationLevel != 0
                || !ConstellationRules.TryResolveChoice(data.GetConstellationOptions(0), action.constellationChoice, out var starting))
                return false;

            int deployXCm = action.deployX, deployZCm = action.deployZ;
            bool hasPoint = sim.CombatSystemsEnabled
                ? action.deployAtPoint || deployXCm != 0 || deployZCm != 0 : deployXCm > 0 || deployZCm > 0;
            BattleCell deployCell = action.deployCell;
            if (hasPoint)
            {
                if (!IsDeployPointValid(sim, action.playerId, deployXCm, deployZCm, data))
                {
                    GICLog.Info($"[DeployUnit] {unitName} 自由落点 ({deployXCm},{deployZCm}) 不合法（欧氏锚半径+圆重叠），部署落空");
                    return false;
                }
                deployCell = BattleCell.FromCm(deployXCm, deployZCm);
            }
            else if (!IsDeployCellValid(sim, action.playerId, deployCell, data))
            {
                GICLog.Info($"[DeployUnit] {unitName} 落点 {deployCell} 不合法（自己建筑锚半径内+碰撞判定），部署落空");
                return false;
            }

            if (sim.GetMora(action.playerId) < cost)
            {
                GICLog.Info($"[DeployUnit] {action.playerId} 摩拉不足（{sim.GetMora(action.playerId)}/{cost}），部署落空");
                return false;
            }

            // 先创建未注册实例，再支付与扣卡；任一步失败都可销毁实例并完整退款，不产生半条部署事实。
            var unit = UnitFactory.CreateUnitWithData(data);
            if (unit == null) return false;
            if (data.unitType == UnitType.Building && unit.GetUnitComponent<UnitStats>() == null)
            {
                UnityEngine.Object.Destroy(unit.gameObject);
                return false;
            }
            if (!sim.TrySpendMora(action.playerId, cost))
            {
                UnityEngine.Object.Destroy(unit.gameObject);
                return false;
            }
            if (!TryPrepareCharacterCardPlay(sim, action.playerId, data, selectedCard,
                    out cardPlayCommand, out int readyTick))
            {
                sim.ApplyMoraDelta(action.playerId, cost);
                UnityEngine.Object.Destroy(unit.gameObject);
                return false;
            }

            if (sim.LogicRoot != null)
                unit.transform.SetParent(sim.LogicRoot, false);
            SkillConfig.SkillData startingConstellation = sim.DeckRotationEnabled ? null : starting?.skill.data;
            var unitId = sim.RegisterUnit(unit, action.playerId, sim.GetTeamOf(action.playerId), deployCell, startingConstellation);
            if (hasPoint)
                sim.SetPosCm(unit, deployXCm, deployZCm);
            if (data.unitType == UnitType.Building)
                BuildingConstructionSystem.Begin(unit, sim.CurrentTick);
            if (isCharacter) sim.SetCharacterCardReadyTick(action.playerId, readyTick);
            itemGainCommands = sim.DeckRotationEnabled ? null
                : GrantConstellationItems(sim, unit, unitId, action.playerId, starting?.skill.data);
            if (isCharacter && sim.DeckRotationEnabled && sim.MarkFirstCharacterDeployment(action.playerId, unitName))
            {
                var actionCards = new List<HandCard>();
                foreach (var skillConfig in data.skills)
                {
                    var skill = skillConfig?.data;
                    if (skill == null || skill.skillType is SkillType.Move or SkillType.Talent or SkillType.Interact
                        or SkillType.Renkei or SkillType.Wisdom) continue;
                    var actionCard = sim.AddSpecialDeckCard(action.playerId, HandCardSource.Action, unitName, skill.skillID);
                    if (actionCard != null)
                    {
                        actionCard.actionKind = ActionKindOf(skill);
                        actionCards.Add(actionCard);
                    }
                }
                sim.InsertNextGroup(action.playerId, actionCards);
                if (actionCards.Count > 0)
                {
                    itemGainCommands ??= new List<BattleCommand>();
                    foreach (var actionCard in actionCards)
                        itemGainCommands.Add(BattleCommand.ActionCardState(action.playerId, HandCardSource.Action,
                            actionCard.actionSkillId, unitName, actionCard.actionKind, 0, 0, null, false,
                            cardInstanceId: actionCard.instanceId));
                }
            }

            var state = sim.BuildUnitState(unitId, unit);
            summonCommand = BattleCommand.Summon(action.playerId, 0, 0, state);
            if (cost > 0)
                moraCommand = BattleCommand.StatChange(action.playerId, 0, 0,
                    BattleCommand.StatKindMora, -cost);
            GICLog.Info($"[DeployUnit] {action.playerId} 出战 {unitName} @ {deployCell}（摩拉 {cost}，来源 {selectedCard.Source}）");
            return true;
        }

        private static int ActionKindOf(SkillConfig.SkillData skill)
        {
            if (skill?.effects == null || skill.effects.Count == 0) return 4;
            if (skill.skillID == SkillName.Amber_Scouting) return 1;
            if (skill.skillType == SkillType.Enso || skill.skillType == SkillType.Burst) return 2;
            if (skill.effects.Exists(e => e != null && e.kind == SkillEffectKind.Revive)) return 3;
            if (skill.skillType == SkillType.Henka) return 3;
            foreach (var effect in skill.effects)
            {
                if (effect == null) continue;
                if (effect.kind == SkillEffectKind.ApplyBuff
                    && (effect.targetFilter is SkillEffectTargetFilter.CasterRadiusAllies or SkillEffectTargetFilter.AllAllies)) return 3;
                if (effect.kind is SkillEffectKind.Revive or SkillEffectKind.Heal or SkillEffectKind.StatBoost
                    or SkillEffectKind.GrantItem) return 3;
            }
            return skill.skillType is SkillType.Burst or SkillType.Enso or SkillType.Contract ? 2 : 4;
        }

        /// <summary>在角色事实落地前准备精确来源的消耗与 CD 命令。初始无限卡只付部署费、不扣数量；
        /// 其它角色来源新部署和升命均扣 1。此函数不写 readyTick，调用方只有在单位/命座落地后才提交 CD。</summary>
        private static bool TryPrepareCharacterCardPlay(BattleSimState sim, string playerId,
            UnitConfig.UnitData data, HandCard selectedCard, out BattleCommand command, out int readyTick)
        {
            command = null;
            readyTick = sim.GetCharacterCardReadyTick(playerId);
            var source = selectedCard.Source == HandCardSource.Unspecified
                ? HandCardSource.Regular : selectedCard.Source;
            if (sim.DeckRotationEnabled)
            {
                if (!sim.DeckFor(playerId).Play(selectedCard, !selectedCard.IsInitialInfinite)) return false;
                if (data.IsCharacter)
                    readyTick = sim.CurrentTick + Math.Max(0, data.GetEffectiveDeployCooldownSeconds())
                        * BattleMetrics.TicksPerSecond;
                command = BattleCommand.CardPlay(playerId, selectedCard.value,
                    selectedCard.IsInitialInfinite ? 0 : 1, source, readyTick);
                return true;
            }
            if (!data.IsCharacter)
            {
                if (selectedCard.IsInitialInfinite) return true;
                if (!sim.LoseCard(playerId, selectedCard.AsCardId(), 1, selectedCard.durability, source))
                    return false;
                command = BattleCommand.CardPlay(playerId, selectedCard.value, 1, source, readyTick);
                return true;
            }
            int consumed = 0;
            if (!selectedCard.IsInitialInfinite)
            {
                if (!sim.LoseCard(playerId, selectedCard.AsCardId(), 1, selectedCard.durability, source))
                    return false;
                consumed = 1;
            }
            readyTick = sim.CurrentTick + Math.Max(0, data.GetEffectiveDeployCooldownSeconds())
                * BattleMetrics.TicksPerSecond;
            command = BattleCommand.CardPlay(playerId, selectedCard.value, consumed, source, readyTick);
            return true;
        }

        private static List<BattleCommand> GrantConstellationItems(BattleSimState sim, Unit unit,
            string unitId, string playerId, SkillConfig.SkillData selected)
        {
            if (selected?.effects == null || selected.effects.Count == 0) return null;
            var granted = ConstellationApplier.GrantItems(sim, unit, selected);
            if (granted.Count == 0) return null;
            var commands = new List<BattleCommand>();
            foreach (var grant in granted)
                commands.Add(grant.equipped
                    ? BattleCommand.EquipItem(playerId, unitId, 0, 0, grant.item, grant.slotKind, grant.slotIndex, grant.durabilityLeft)
                    : BattleCommand.ItemGain(playerId, 0, 0, grant.item, 1, UnitEquipment.MaxDurabilityOf((ItemName)grant.item)));
            return commands;
        }

        /// <summary>升命结算与手牌预判同口径。局域网各端也有已结算的本地 Sim，不用等表现快照。</summary>
        internal static Unit FindConstellationUpgradeTarget(BattleSimState sim, string playerId, UnitConfig.UnitData data)
            => sim != null && data != null && data.starLevel >= 3 && data.IsCharacter
                ? FindOwnUnitByName(sim, playerId, data.unitName) : null;

        /// <summary>玩家场上同名单位（含尸体——升命对尸体同样生效〔docs/05 §5.4 仅升命不复苏〕；
        /// 3★+ 同名在场即升命，1~2★ 不适用〔眷属重复出战=加单位〕）。
        /// AI 配额脑部署/升命候选同读此单源（AI-1 批公开——防两处手写同构漂移）</summary>
        public static Unit FindOwnUnitByName(BattleSimState sim, string playerId, UnitName unitName)
        {
            foreach (var kv in sim.SortedUnits())
            {
                var identity = kv.Value.GetUnitComponent<UnitIdentity>();
                if (identity == null || identity.OwnerPlayerID != playerId) continue;
                if (identity.UnitName == unitName) return kv.Value;
            }
            return null;
        }

        // ==================== 建筑星级链/上限（决策八十六）====================

        /// <summary>建筑部署星级前置：所有星级统一要求自己有存活的 Core tag 建筑在场
        /// （核心开局在场、被打掉即判负，恒满足仍显式校验）。**不共享队友**（2v2 各算各——
        /// 一律按 OwnerPlayerID 过滤不走 TeamType）。
        /// 客户端镜像=BattleHud.PassesBuildingStarPreview（快照同口径）</summary>
        public static bool PassesBuildingStarGate(BattleSimState sim, string playerId, UnitConfig.UnitData data)
        {
            if (data == null || data.unitType != UnitType.Building) return true;
            // 所有星级统一只要求己方存活核心在场。
            foreach (var kv in sim.SortedUnits())
            {
                var unit = kv.Value;
                var identity = unit?.GetUnitComponent<UnitIdentity>();
                if (identity == null || identity.OwnerPlayerID != playerId) continue;
                if (BattleHeuristics.IsCore(unit) && !BattleSimState.IsDead(unit)) return true;
            }
            return false;
        }

        /// <summary>施工并发上限：自己所有仍在施工且存活的建筑合计必须小于 3，完工或被毁立即释放名额。
        /// 保留旧常量名以兼容既有调用和预览，但不再限制同名建筑或已完工建筑总数。
        /// 客户端镜像=BattleHud.PassesBuildingLimitPreview（快照同口径）</summary>
        public static bool PassesBuildingLimit(BattleSimState sim, string playerId, UnitConfig.UnitData data)
        {
            if (data == null || data.unitType != UnitType.Building) return true;
            int constructing = 0;
            foreach (var kv in sim.SortedUnits())
            {
                var unit = kv.Value;
                var identity = unit?.GetUnitComponent<UnitIdentity>();
                if (identity == null || identity.OwnerPlayerID != playerId) continue;
                if (!unit.IsUnderConstruction || BattleSimState.IsDead(unit)) continue;
                constructing++;
            }
            return constructing < MaxBuildingsPerPlayer;
        }

        // ==================== 召唤原语（决策八十六，docs/45 §1.1 骑士团）====================

        /// <summary>最近可部署格召唤（自己格占满→最近可部署格顺延）：BFS 距离场从锚点
        /// 扩散（固定方向序=CrossDirections 枚举序、距离升序=确定性），取首个合法格（地形按召唤单位
        /// 常态移动类型+体积+碰撞原语——与 IsDeployCellValid 的格内判定同源，**不带核心半径**：
        /// 召唤锚=建筑格非核心）；找不到合法格=召唤落空零动作。消费方=骑士团部署即召+周期召唤。
        /// 新单位从在场后的模拟 tick 起贡献探索效率。</summary>
        public static bool TrySummonAtNearestCell(BattleSimState sim, string playerId, UnitName unitName,
            BattleCell origin, out BattleCommand summonCommand)
        {
            summonCommand = null;
            var config = Wargame.Instance?.Context?.Get<UnitConfig>();
            var data = config?.GetUnitData(unitName);
            if (data == null) return false;
            if (!TryFindNearestValidCell(sim, playerId, origin, data, out var cell)) return false;

            var unit = UnitFactory.CreateUnitWithData(data);
            if (unit == null) return false;
            if (sim.LogicRoot != null)
                unit.transform.SetParent(sim.LogicRoot, false);
            var unitId = sim.RegisterUnit(unit, playerId, sim.GetTeamOf(playerId), cell);
            var state = sim.BuildUnitState(unitId, unit); // 全量 UnitState 单一出口（同部署链）
            summonCommand = BattleCommand.Summon(playerId, 0, 0, state); // sliceIndex/indexInSlice 由调用方回填
            GICLog.Info($"[DeployUnit] {playerId} 召唤 {unitName} @ {cell}（最近格顺延）");
            return true;
        }

        /// <summary>总部召唤：只在紧邻建筑的八格中优先选择最接近敌人的合法位置；紧邻格全满时复用最近格顺延。</summary>
        public static bool TrySummonNearEnemy(BattleSimState sim, string playerId, UnitName unitName,
            BattleCell origin, out BattleCommand summonCommand)
        {
            summonCommand = null;
            var data = Wargame.Instance?.Context?.Get<UnitConfig>()?.GetUnitData(unitName);
            if (data == null) return false;
            var team = sim.GetTeamOf(playerId);
            Unit nearestEnemy = null;
            int nearestDistance = int.MaxValue;
            var originCm = origin.CenterXCm;
            var originYcm = origin.CenterYCm;
            foreach (var kv in sim.SortedUnits())
            {
                var candidate = kv.Value;
                if (candidate == null || BattleSimState.IsDead(candidate)) continue;
                var identity = candidate.GetUnitComponent<UnitIdentity>();
                if (identity == null || identity.Team == team) continue;
                var position = sim.GetPosCm(candidate);
                int dx = position.x - originCm, dy = position.y - originYcm;
                int distance = dx * dx + dy * dy;
                if (distance < nearestDistance) { nearestDistance = distance; nearestEnemy = candidate; }
            }

            var candidates = new List<BattleCell>();
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    var cell = new BattleCell(origin.x + dx, origin.y + dy);
                    if (CellCanHost(sim, playerId, cell, data)) candidates.Add(cell);
                }
            if (candidates.Count == 0)
                return TrySummonAtNearestCell(sim, playerId, unitName, origin, out summonCommand);
            if (nearestEnemy != null)
            {
                var enemyPosition = sim.GetPosCm(nearestEnemy);
                candidates.Sort((a, b) =>
                {
                    var ac = new Vector2Int(a.CenterXCm, a.CenterYCm);
                    var bc = new Vector2Int(b.CenterXCm, b.CenterYCm);
                    int ad = (ac.x - enemyPosition.x) * (ac.x - enemyPosition.x)
                        + (ac.y - enemyPosition.y) * (ac.y - enemyPosition.y);
                    int bd = (bc.x - enemyPosition.x) * (bc.x - enemyPosition.x)
                        + (bc.y - enemyPosition.y) * (bc.y - enemyPosition.y);
                    int byDistance = ad.CompareTo(bd);
                    if (byDistance != 0) return byDistance;
                    int byX = a.x.CompareTo(b.x);
                    return byX != 0 ? byX : a.y.CompareTo(b.y);
                });
            }
            var selected = candidates[0];
            var unit = UnitFactory.CreateUnitWithData(data);
            if (unit == null) return false;
            if (sim.LogicRoot != null) unit.transform.SetParent(sim.LogicRoot, false);
            var unitId = sim.RegisterUnit(unit, playerId, team, selected);
            summonCommand = BattleCommand.Summon(playerId, 0, 0, sim.BuildUnitState(unitId, unit));
            GICLog.Info($"[DeployUnit] {playerId} 总部召唤 {unitName} @ {selected}（朝最近敌人）");
            return true;
        }

        /// <summary>BFS 距离场最近合法格（origin 自身优先；固定方向序+距离升序=确定性——
        /// 同距平局按扩散序先到先得；格内合法性原语自持，无核心半径约束）</summary>
        private static bool TryFindNearestValidCell(BattleSimState sim, string playerId, BattleCell origin,
            UnitConfig.UnitData data, out BattleCell cell)
        {
            cell = default;
            if (CellCanHost(sim, playerId, origin, data)) { cell = origin; return true; }
            var visited = new HashSet<BattleCell> { origin };
            var frontier = new List<BattleCell> { origin };
            int mapWidth = sim.Map.width;   // 越界快筛（HasTile 终判）
            int mapHeight = sim.Map.height;
            while (frontier.Count > 0)
            {
                var next = new List<BattleCell>();
                foreach (var c in frontier)
                {
                    foreach (var dir in BattleHeuristics.CrossDirections)
                    {
                        int nx = c.x + SkillHitResolver.DirectionToDelta(dir).x;
                        int ny = c.y + SkillHitResolver.DirectionToDelta(dir).y;
                        if (nx < 0 || ny < 0 || nx >= mapWidth || ny >= mapHeight) continue;
                        var n = new BattleCell(nx, ny);
                        if (!visited.Add(n)) continue;
                        if (!CellCanHost(sim, playerId, n, data)) { next.Add(n); continue; } // 不可停仍扩散穿过
                        cell = n;
                        return true;
                    }
                }
                frontier = next;
            }
            return false;
        }

        /// <summary>召唤单位可否落格（地形+体积+碰撞——与 IsDeployCellValid 格内判定同源；
        /// 含尸体占用；无核心半径〔召唤锚=建筑格〕）</summary>
        private static bool CellCanHost(BattleSimState sim, string playerId, BattleCell cell, UnitConfig.UnitData data)
        {
            var point = new Vector2Int(cell.CenterXCm, cell.CenterYCm);
            if (CheckDeployTerrain(sim.Map, point, data) != BattleTerrainRules.Placement.Allowed
                || !BattleTerrainRules.ClearFogSweep(sim.Map, sim.FogFor(sim.GetTeamOf(playerId)), point, point, RadiusOf(data))
                || sim.WaterCrossings.Occupies(point, RadiusOf(data), CollisionPlaneOf(data))) return false;
            // P6 残留审计 B2（docs/active/49）：召唤落格同步退役「格体积上限 3」，与部署/自由落点
            // 统一走碰撞圆重叠判定（蓝图 §3.2 格容量退役）。
            return !HasCollisionOverlap(sim, cell.CenterXCm, cell.CenterYCm, data);
        }
    }
}
