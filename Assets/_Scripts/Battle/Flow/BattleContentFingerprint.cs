using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using GIC.Data;
using GIC.Framework;

namespace GIC.Battle
{
    /// <summary>开局与回放共用的逻辑内容指纹。不读 Unity 对象序列化结果、翻译或美术资源。</summary>
    internal static class BattleContentFingerprint
    {
        internal static string Current()
        {
            var context = Wargame.Instance?.Context;
            return Compute(context?.Get<UnitConfig>(), context?.Get<ItemConfig>(), BuffConfig.RuleCatalog,
                AITuningConfig.Instance, ElementFactionConfig.Instance);
        }

        internal static string Compute(UnitConfig units, ItemConfig items, IEnumerable<BuffConfig> buffs,
            AITuningConfig ai, ElementFactionConfig elements)
        {
            if (units?.unitDataList == null || items?.itemDataList == null || ai == null || elements == null) return null;
            var catalog = buffs.ToArray();
            if (catalog.Length == 0) return null;
            return Digest("GIC/battle-content/7", w =>
            {
                w.Ints(BattleCardBelt.InitialAlchemyCharges, BattleCardBelt.MaxAlchemyCharges,
                    BattleSimState.AlchemyChargeIntervalTicks, 3, BattleCardBelt.GroupSize, 200, 20, 5, 6, 4, 1,
                    (int)SkillName.Amber_Scouting);
                // 目录按 ID 定序；技能槽、命座选项、原子和其他有语义的列表保留资产顺序。
                w.List(units.unitDataList.OrderBy(u => (int?)u?.unitName).ToArray(), w.Unit);
                w.List(items.itemDataList.OrderBy(i => (int?)i?.itemID).ToArray(), w.Item);
                w.List(catalog.OrderBy(b => b?.name, StringComparer.Ordinal).ToArray(), w.Buff);
                w.Ai(ai);
                w.Floats(elements.meltVulnerabilityBonus, elements.vaporizeDamageBonus);
            });
        }

        internal static string OpeningMap(BattleMapData map)
        {
            if (map?.HasValidTerrainLayout() != true) return null;
            return Digest("GIC/opening-map/1", w =>
            {
                w.Ints(map.width, map.height);
                w.List(map.tiles, w.Int);
                w.List(map.terrainTiles, w.Int);
                w.List(map.terrainOverlays, w.Int);
                w.List(map.spawnCenters, cell => w.Ints(cell.x, cell.y));
                w.List(map.resourceNodes, node =>
                {
                    if (w.Present(node != null)) w.Ints(node.cell.x, node.cell.y, node.kind,
                        node.remainingCharges, node.EffectiveHarvestSeconds);
                });
            });
        }

        internal static bool Matches(string expected, string received)
            => !string.IsNullOrEmpty(expected) && string.Equals(expected, received, StringComparison.Ordinal);

        internal static bool MatchesRules(int version, string expected, string received)
            => version == BattleStartMessage.CurrentRulesVersion && Matches(expected, received);

        private static string Digest(string domain, Action<Projection> project)
        {
            using var bytes = new MemoryStream();
            using var binary = new BinaryWriter(bytes, Encoding.UTF8, leaveOpen: true);
            binary.Write(domain);
            project(new Projection(binary));
            binary.Flush();
            bytes.Position = 0;
            using var sha = SHA256.Create();
            var hex = new StringBuilder(64);
            foreach (byte b in sha.ComputeHash(bytes)) hex.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return hex.ToString();
        }

        // 固定宽度小端数值 + 长度前缀文本和列表。新增逻辑字段须显式纳入，并更新指纹域版本。
        private sealed class Projection
        {
            private readonly BinaryWriter _out;

            internal Projection(BinaryWriter output) => _out = output;
            internal void Int(int value) => _out.Write(value);
            internal void Ints(params int[] values) { foreach (int v in values) _out.Write(v); }
            internal void Floats(params float[] values) { foreach (float v in values) _out.Write(v); }
            internal void Text(string value) => _out.Write(value ?? "");
            internal bool Present(bool value) { _out.Write(value); return value; }

            internal void List<T>(IReadOnlyList<T> list, Action<T> write)
            {
                Int(list?.Count ?? 0);
                if (list == null) return;
                foreach (T entry in list) write(entry);
            }

            internal void Unit(UnitConfig.UnitData u)
            {
                if (!Present(u != null)) return;
                Ints((int)u.unitName, (int)u.unitType, u.starLevel, u.deployCost,
                    u.deployAnchorBuildingRadiusCm, u.deployAnchorCharacterRadiusCm, (int)u.weaponType, (int)u.selfElement);
                List(u.factions, f => Int((int)f));
                List(u.tags, t => Int((int)t));
                Ints(u.baseHP, u.baseAttack, u.baseDefense, u.baseAttackSpeed, u.baseMoveSpeed,
                    u.baseLuck, u.baseTenacity, u.baseMastery, u.baseSanity, u.baseLifeSteal, u.baseHealEfficiency,
                    u.baseHarvestEfficiency, u.baseEnergy, u.初始元能, u.攻击视野, u.探索视野, u.破雾效率);
                Ints((int)u.normalMoveType, u.重量);
                Present(u.blockAllies);
                Present(u.blockEnemies);
                Present(u.blockedByEnemies);
                Present(u.与友方互不阻挡);
                Floats(u.受击圆柱直径);
                Ints((int)u.建筑效果, u.效果半径, u.效果数值, u.effectIntervalSeconds, u.summonIntervalSeconds,
                    u.效果阈值, (int)u.召唤单位);
                List(u.可购买卡片, card => Ints((int)card.cardType, card.value));
                List(u.skills, Skill);
                List(u.constellationTiers, tier => List(tier?.options, option =>
                {
                    if (!Present(option != null)) return;
                    Int(option.aiScore);
                    Skill(option.skill);
                }));
                var commercial = u.commercialConfig;
                if (Present(commercial != null))
                {
                    Ints(commercial.productionGroupInterval, commercial.initialProductionGroupInterval,
                        commercial.productionDeckCap, (int)commercial.restockMode);
                    List(commercial.stockCards, card => Ints((int)card.card.cardType, card.card.value));
                    List(commercial.completionGiftCards, card => Ints((int)card.cardType, card.value));
                }
                var p = u.行为档案;
                if (!Present(p != null)) return;
                Ints(p.偏好交战距离, p.集火权重, p.支援贴近距离, (int)p.目标偏好, (int)p.候选类别);
                Ints(1, 0, 1, 2, 3);
                Floats(p.战技优先权重, p.爆发优先权重, p.移动优先权重, p.激进度, p.自保权重, p.光环贴敌权重, p.先锋伴随权重);
            }

            private void Skill(SkillConfig config)
            {
                var s = config == null ? null : config.data;
                if (!Present(s != null)) return;
                Ints((int)s.skillID, (int)s.skillType, s.cooldownSeconds);
                List(s.customParams, p => { if (Present(p != null)) Ints((int)p.key, (int)p.baseType, p.value); });
                List(s.costs, c => { if (Present(c != null)) Ints((int)c.kind, (int)c.item, (int)c.subType, c.amount); });
                List(s.effects, Effect);
                List(s.constellationRules, r =>
                {
                    if (!Present(r != null)) return;
                    Ints((int)r.kind, r.skill == null ? 0 : (int)(r.skill.data?.skillID ?? SkillName.None),
                        (int)r.valueKey, (int)r.radiusKey, (int)r.intervalKey, (int)r.resourceKind);
                    Text(r.buff == null ? null : r.buff.name);
                    Text(r.appliedBuffKey);
                });

                var t = s.timeline;
                if (!Present(t != null)) return;
                Int((int)t.aimMode);
                Present(t.resolveJudgmentOnTick);
                // 总时长控制施法锁；判定轨的弹道高度、提示资源和其他表现轨不参与逻辑。
                Floats(t.totalTime);
                List(t.clips?.Where(c => c != null && c.trackType == SkillTrackType.Judgment).ToArray(), c =>
                {
                    Ints(c.kind, c.maxRange);
                    Floats(c.startTime, c.hitInterval, c.projectileSpeed, c.hitDiameter);
                });
            }

            private void Effect(SkillEffectConfig e)
            {
                if (!Present(e != null)) return;
                Ints((int)e.trigger, (int)e.kind, (int)e.targetFilter, (int)e.condition,
                    (int)e.paramKey, (int)e.paramKey2, (int)e.paramKey3, (int)e.radiusKey, e.value,
                    (int)e.element, e.elementLayers, (int)e.buffType, (int)e.targetSkillType,
                    (int)e.statType, (int)e.requiredTag, (int)e.subType);
                Text(e.buffAsset == null ? null : e.buffAsset.name);
            }

            internal void Item(ItemConfig.ItemData i)
            {
                if (!Present(i != null)) return;
                Ints((int)i.itemID, (int)i.subType, i.starLevel, i.maxStack, i.maxPrepareCount, i.countPerServing,
                    i.recycleLossCount);
                Present(i.recycleAfterBattle);
                List(i.elements, e => { if (Present(e != null)) Ints((int)e.elementType, e.stacks); });
                List(i.customParams, p => { if (Present(p != null)) { Text(p.key); Int(p.value); } });
                List(i.effects, Effect);
                List(i.equipStats, e => { if (Present(e != null)) Ints((int)e.statType, e.value); });
            }

            internal void Buff(BuffConfig b)
            {
                if (!Present(b != null)) return;
                Text(b.name);
                Ints((int)b.buffType, b.effectIntervalSeconds);
                switch (b)
                {
                    case BurnBuffConfig burn: Ints(1, burn.每拍伤害, burn.每级持续秒数); break;
                    case FreezeBuffConfig freeze: Ints(2, freeze.每级持续秒数); break;
                    case StatBuffConfig stat: Ints(3, stat.每层加成, stat.叠层上限, stat.持续秒数); break;
                    case VisionExposureBuffConfig vision: Ints(4, vision.持续秒数); break;
                    case IcicleBuffConfig ice:
                        Ints(5, ice.每拍伤害百分比, ice.碎裂治疗百分比, ice.碎裂元能阈值百分比,
                            ice.作用半径, ice.基础叠层上限);
                        Present(ice.removeOnHolderDeath);
                        break;
                    case SongOfLifeBuffConfig song:
                        Ints(6, song.每拍伤害百分比, song.每拍治疗百分比, song.基础元能获取, song.每拍理智恢复,
                            song.作用半径, song.baseStackLimit);
                        Present(song.attachAllies);
                        Present(song.removeOnHolderDeath);
                        break;
                    default: Int(0); break;
                }
            }

            internal void Ai(AITuningConfig a)
            {
                Ints(a.击杀斩杀加成分, a.战技命中获能分, a.治疗门槛百分比, a.移动兜底分, a.移动每格逼近分,
                    a.接敌加分上限, a.射线对齐分, a.复苏候选分, a.单位指向增益分, a.自施放增益分,
                    a.自施放每敌分, a.冻结控制分, a.追赶托底分, a.反威胁分上限, a.火线格惩罚,
                    a.集火每名次分, a.支援危险半径, a.光环贴敌每敌分, a.保险血线百分比, a.保险近敌半径,
                    a.保险预警承伤百分比, a.保险自保倍率, a.光环前瞻基准距离, a.光环前瞻每步分, a.光环前瞻上限,
                    a.保险后撤每格分, a.保险后撤分上限, a.先锋交战距离, a.就位接管托底分, a.伴随光环每敌倍率,
                    a.自保基准扣分, a.奶程内站位分, a.奶程外每格衰减, a.救命分, a.延奏增益行动分,
                    a.延奏变奏链分, a.延奏传输分, a.延奏满层续航分, a.延奏续航临近到期秒数, a.升命投资分,
                    a.态势最小驻留秒数, a.发育期秒数, a.摩拉红线, a.体力红线, a.无敌环境推进分,
                    a.锚点滞回门槛, a.开局策略窗口秒数, a.天理摩拉收入百分比, a.采集意图基准分,
                    a.采集每格衰减分, a.aiRecastIntervalSeconds);
                Floats(a.支援火线扣分系数, a.压制进入战力比, a.压制保持战力比, a.守势进入战力比,
                    a.守势保持战力比, a.终局核心血量比, a.回防激进度乘数, a.习惯衰减每秒,
                    a.习惯剪枝阈值, a.劲敌次优分差比);
            }
        }
    }
}
