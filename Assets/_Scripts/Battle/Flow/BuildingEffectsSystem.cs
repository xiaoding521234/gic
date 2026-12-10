using System;
using System.Collections.Generic;
using GIC.Data;
namespace GIC.Battle
{
    /// <summary>
    /// 建筑效果系统（2026-10-26 fix-batch2 ③收口：BattleResolver 内联建筑段迁出——加第 N 种建筑
    /// 效果 = BuildingEffectKind 枚举 + UnitData 字段 + 本类一处 switch + BuildingEffectDescription
    /// 表键；AI 态势分档按 kind 默认兜底、UnitDetailPanel 走描述表，均不用动）。实例随 BattleResolver
    /// 每局创建——无静态跨局状态。
    /// 发射序铁律：本类只搬家不改序（效果拍效果=泡湿后/ApplyEffects 前收集；元能引擎过阈=加能落地拍
    /// 收集、EmitSliceCommands 尾〔对账前〕发射；命令序与原内联版逐位一致——回放基线 PASS 锚）。
    /// </summary>
    public class BuildingEffectsSystem
    {
        private readonly BattleSimState _sim;

        /// <summary>骑士团总部元能引擎过阈待召队列（2026-10-24 决策八十六追记四）：(建筑 unitId, 过阈
        /// 获能命中时刻)——ApplyEffects 加能落地同拍入队（状态层已扣消耗额），DrainPendingSummons
        /// 统一发射消费命令+召唤命令（RegisterUnit 只在发射拍执行，防应用循环内枚举突变——
        /// CollectSecondBeatEffects「先快照再处理」同族纪律）</summary>
        private readonly List<(string buildingId, float hitSeconds)> _pendingSummons
            = new List<(string buildingId, float hitSeconds)>();

        public BuildingEffectsSystem(BattleSimState sim) { _sim = sim; }

        /// <summary>每秒扫描存活建筑，按各自配置产生周期效果（docs/45 §1.1/§6）。
        /// （消散即移除天然；多座同种独立结算——两座餐馆=+10）。旗帜=半径内我方非建筑单位（含倒下
        /// 角色，拍板 #8）各+元能（EnergyEffect 建筑类别，合并键含来源建筑——两座旗帜对同一目标各
        /// +1 不互吞）；餐馆=己方玩家+摩拉（StatChange 直产）；周期召唤=距上次成功召唤达到
        /// summonIntervalSeconds 再召 1 名（部署段已即召）；教堂=我方存活
        /// HP&lt;效果阈值% 单位（含建筑，拍板 #9）治疗 效果数值%×本建筑攻击（末点截断通则）；
        /// 总部=效果拍自充 效果数值 元能（过阈即召由加能落地拍判定）。
        /// **先快照再处理**：周期召唤会 RegisterUnit 突变 _units，快照后枚举安全</summary>
        public void CollectSecondBeatEffects(int second, List<BattleEffect> effects, List<BattleCommand> extraCommands)
        {
            var buildings = new List<(string id, Unit unit, UnitConfig.UnitData data, UnitIdentity identity)>();
            foreach (var kv in _sim.SortedUnits())
            {
                var unit = kv.Value;
                if (unit == null || BattleSimState.IsDead(unit) || unit.IsUnderConstruction) continue;
                var data = unit.RawData;
                if (data == null || data.unitType != UnitType.Building || data.建筑效果 == BuildingEffectKind.None) continue;
                var identity = unit.GetUnitComponent<UnitIdentity>();
                if (identity == null) continue;
                buildings.Add((kv.Key, unit, data, identity));
            }

            foreach (var building in buildings)
            {
                var data = building.data;
                // 普通建筑效果按各自配置的间隔秒结算；周期召唤使用独立的 summonIntervalSeconds。
                if (data.建筑效果 != BuildingEffectKind.PeriodicSummon
                    && (data.effectIntervalSeconds <= 0 || second % data.effectIntervalSeconds != 0)) continue;
                switch (data.建筑效果)
                {
                    case BuildingEffectKind.EnergyAura:
                    {
                        if (data.效果半径 <= 0 || data.效果数值 <= 0) break;
                        int auraRadiusCm = data.效果半径;
                        if (BuildingCommerceSystem.HasUpgrade(building.unit, BuildingUpgradeEffectKind.BannerRange))
                            auraRadiusCm += BuildingCommerceSystem.FindEffectOption(building.unit,
                                BuildingUpgradeEffectKind.BannerRange)?.radiusCm ?? 200;
                        int energyGain = data.效果数值;
                        if (BuildingCommerceSystem.HasUpgrade(building.unit, BuildingUpgradeEffectKind.BannerEnergy))
                            energyGain += BuildingCommerceSystem.FindEffectOption(building.unit,
                                BuildingUpgradeEffectKind.BannerEnergy)?.value ?? 2;
                        var center = _sim.GetPosition(building.unit);
                        foreach (var tkv in _sim.SortedUnits())
                        {
                            var target = tkv.Value;
                            if (target == null) continue;
                            var targetIdentity = target.GetUnitComponent<UnitIdentity>();
                            if (targetIdentity == null || targetIdentity.Team != building.identity.Team) continue;
                            var targetData = target.RawData;
                            if (targetData != null && targetData.unitType == UnitType.Building) continue;
                            long auraR = auraRadiusCm;
                            if (_sim.GetPosition(target).SquaredEuclideanCmTo(center) > auraR * auraR) continue;
                            effects.Add(new EnergyEffect(tkv.Key, energyGain, EnergyEffect.CategoryBuildingGain)
                            {
                                SourceUnitId = building.id,
                            });
                        }
                        break;
                    }
                    case BuildingEffectKind.MoraIncome:
                    {
                        if (data.效果数值 <= 0) break;
                        int baseGain = data.效果数值;
                        if (BuildingCommerceSystem.HasUpgrade(building.unit, BuildingUpgradeEffectKind.AlchemyMora))
                            baseGain += BuildingCommerceSystem.FindEffectOption(building.unit,
                                BuildingUpgradeEffectKind.AlchemyMora)?.value ?? 2;
                        int moraGain = _sim.ScaleMoraIncome(building.identity.OwnerPlayerID, baseGain);
                        _sim.ApplyMoraDelta(building.identity.OwnerPlayerID, moraGain);
                        var command = BattleCommand.StatChange(building.identity.OwnerPlayerID, 0, 0,
                            BattleCommand.StatKindMora, moraGain);
                        command.buildingSourceId = building.id;
                        extraCommands.Add(command);
                        break;
                    }
                    case BuildingEffectKind.StaminaIncome:
                    {
                        if (data.效果数值 <= 0) break;
                        int staminaGain = data.效果数值;
                        if (BuildingCommerceSystem.HasUpgrade(building.unit, BuildingUpgradeEffectKind.RestaurantStamina))
                            staminaGain += BuildingCommerceSystem.FindEffectOption(building.unit,
                                BuildingUpgradeEffectKind.RestaurantStamina)?.value ?? 2;
                        _sim.ApplyStaminaDelta(building.identity.OwnerPlayerID, staminaGain);
                        var command = BattleCommand.StatChange(building.identity.OwnerPlayerID, 0, 0,
                            BattleCommand.StatKindStamina, staminaGain);
                        command.buildingSourceId = building.id;
                        extraCommands.Add(command);
                        break;
                    }
                    case BuildingEffectKind.PeriodicSummon:
                    {
                        if (data.summonIntervalSeconds <= 0 || data.召唤单位 == UnitName.Amber) break;
                        // 只在整秒轮询，但部署可能在两次轮询之间；不能把起点向下取整。
                        long elapsed = (long)_sim.CurrentTick - building.unit.PeriodicSummonAnchorTick;
                        if (elapsed < (long)data.summonIntervalSeconds * BattleMetrics.TicksPerSecond) break;
                        if (DeployUnitExecutor.TrySummonAtNearestCell(_sim, building.identity.OwnerPlayerID,
                                data.召唤单位, _sim.GetPosition(building.unit), out var summonCommand))
                        {
                            building.unit.PeriodicSummonAnchorTick = _sim.CurrentTick;
                            extraCommands.Add(summonCommand);
                        }
                        break;
                    }
                    case BuildingEffectKind.EnergySummon:
                    {
                        // 元能引擎自充（2026-10-24 追记四，骑士团总部）：效果拍自获 效果数值 元能——
                        // EnergyEffect 自身为目标（建筑类别获能，合并键含来源=多座总部各自各跳）；
                        // 过阈即召由 ApplyEffects 落地拍统一判定（外部充能〔歌声之环 tick〕同拍同权）
                        if (data.效果数值 <= 0) break;
                        effects.Add(new EnergyEffect(building.id, data.效果数值, EnergyEffect.CategoryBuildingGain)
                        {
                            SourceUnitId = building.id,
                        });
                        break;
                    }
                    case BuildingEffectKind.HealWounded:
                    {
                        if (data.效果数值 <= 0) break;
                        int healPercent = data.效果数值;
                        if (BuildingCommerceSystem.HasUpgrade(building.unit, BuildingUpgradeEffectKind.CathedralHealing))
                            healPercent = BuildingCommerceSystem.FindEffectOption(building.unit,
                                BuildingUpgradeEffectKind.CathedralHealing)?.value ?? 30;
                        int healAmount = healPercent * data.GetEffectiveAttack() / 100;
                        if (healAmount <= 0) break;
                        bool overflowToSanity = BuildingCommerceSystem.HasUpgrade(building.unit,
                            BuildingUpgradeEffectKind.CathedralOverflowSanity);
                        foreach (var tkv in _sim.SortedUnits())
                        {
                            var target = tkv.Value;
                            if (target == null || BattleSimState.IsDead(target) || target.RawData?.IsCharacter != true)
                                continue;
                            var targetIdentity = target.GetUnitComponent<UnitIdentity>();
                            if (targetIdentity == null || targetIdentity.Team != building.identity.Team) continue;
                            var stats = target.GetUnitComponent<UnitStats>();
                            if (stats == null) continue;
                            var hp = stats.GetStatStruct(StatType.HP);
                            int missing = hp.Max - hp.Value;
                            if (hp.Max <= 0 || missing <= 0) continue;
                            int actualHeal = Math.Min(missing, healAmount);
                            effects.Add(new HealEffect(building.id, tkv.Key, actualHeal));
                            int overflow = healAmount - actualHeal;
                            if (!overflowToSanity || overflow <= 0) continue;
                            int sanityPercent = BuildingCommerceSystem.FindEffectOption(building.unit,
                                BuildingUpgradeEffectKind.CathedralOverflowSanity)?.value ?? 20;
                            int sanityGain = overflow * sanityPercent / 100;
                            if (sanityGain > 0) effects.Add(new SanityEffect(tkv.Key, sanityGain));
                        }
                        break;
                    }
                }
            }
        }

        /// <summary>骑士团总部元能引擎过阈收集（2026-10-24 决策八十六追记四）：加能落地同拍判定——过阈即耗
        ///（状态层立刻扣 效果阈值，不留「过阈未耗」窗口）+入队待召；消费命令与召唤命令由
        /// EmitSliceCommands 尾统一发射（命令序=全部获能命令之后：客户端能量条先涨后扣再出骑士，
        /// 因果读得懂）。外部充能（歌声之环 tick/自充）与未来中途给能同拍触发——建筑效果不必
        /// 等效果拍（用户拍板「注意建筑的效果不一定是在回合结束才生效了」——拍板原文照录）</summary>
        public void CollectEnergySummon(Unit unit, float hitSeconds)
        {
            if (unit == null || unit.IsUnderConstruction) return;
            var data = unit.RawData;
            if (data == null || data.unitType != UnitType.Building
                || data.建筑效果 != BuildingEffectKind.EnergySummon) return;
            if (data.效果阈值 <= 0 || data.召唤单位 == UnitName.Amber) return; // 召唤缺省防误配（部署即召同款守卫）
            var stats = unit.GetUnitComponent<UnitStats>();
            if (stats == null) return;
            var energy = stats.GetStatStruct(StatType.Energy);
            if (energy.Value < data.效果阈值) return;
            energy.Add(-data.效果阈值); // 过阈即耗（触发线=消耗额单字段）
            stats.SetStatStruct(StatType.Energy, energy);
            string buildingId = unit.GetUnitComponent<UnitIdentity>()?.UnitID;
            if (!string.IsNullOrEmpty(buildingId))
                _pendingSummons.Add((buildingId, hitSeconds));
        }

        /// <summary>建筑元能引擎过阈召唤发射（决策八十六追记四）：ApplyEffects 落地拍收集的过阈事实——
        /// 逐建筑发射 消费命令（-效果阈值；带过阈获能同拍时刻，客户端能量条先涨后扣）+ 召唤命令
        ///（TrySummonAtNearestCell 锚=建筑自身格，最近可部署格顺延）；同段死亡的建筑=召唤取消；
        /// 落点无合法格（棋盘占满）=召唤落空、能量已耗（边缘自担，与「立刻」语义一致）。
        /// RegisterUnit 只在此发射拍执行——应用循环内不突变 _units（枚举安全，
        /// CollectSecondBeatEffects「先快照再处理」同族纪律）。返回过阈事实供对账（2026-10-25 复审批：
        /// 原排 audit 后=审计失明，现先于对账执行+事实凭据回传）</summary>
        public List<BattleEffect> DrainPendingSummons(Segment segment, int sliceIndex)
        {
            var facts = new List<BattleEffect>();
            if (_pendingSummons.Count == 0) return facts;
            foreach (var (buildingId, hitSeconds) in _pendingSummons)
            {
                var building = _sim.GetUnit(buildingId);
                if (building == null || BattleSimState.IsDead(building) || building.IsUnderConstruction)
                    continue; // 同段死亡或仍在施工=取消，不发消费/召唤事实
                var data = building.RawData;
                if (data == null || data.召唤单位 == UnitName.Amber) continue; // 召唤缺省防误配
                var identity = building.GetUnitComponent<UnitIdentity>();
                if (identity == null) continue;
                var consume = BattleCommand.StatChange(buildingId, sliceIndex, segment.commands.Count,
                    BattleCommand.StatKindEnergy, -data.效果阈值);
                BattleResolver.ApplyHitMs(consume, hitSeconds);
                segment.commands.Add(consume);
                facts.Add(new BuildingSummonFactEffect(buildingId)); // 过阈事实（对账凭据——消费命令必产）
                bool summoned = data.unitName == UnitName.KnightsOfFavonius
                    ? DeployUnitExecutor.TrySummonNearEnemy(_sim, identity.OwnerPlayerID, data.召唤单位,
                        _sim.GetPosition(building), out var summonCommand)
                    : DeployUnitExecutor.TrySummonAtNearestCell(_sim, identity.OwnerPlayerID, data.召唤单位,
                        _sim.GetPosition(building), out summonCommand);
                if (summoned)
                {
                    summonCommand.sliceIndex = sliceIndex;
                    summonCommand.indexInSlice = segment.commands.Count;
                    summonCommand.buildingSourceId = buildingId;
                    segment.commands.Add(summonCommand);
                }
            }
            _pendingSummons.Clear();
            return facts;
        }
    }
}
