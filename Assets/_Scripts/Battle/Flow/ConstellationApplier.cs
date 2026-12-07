using System.Collections.Generic;
using GIC.Data;
using GIC.Framework;
namespace GIC.Battle
{


    /// <summary>结算已选分支的常驻属性，以及新选分支的一次性物品授予。</summary>
    public static class ConstellationApplier
    {
        // 百分比面板属性的百分比参数表示百分点；普通属性则按相对比例提升。
        private static readonly HashSet<StatType> PercentPanelStats = new()
        {
            StatType.HealEfficiency,
            StatType.HarvestEfficiency,
            StatType.LifeSteal,
        };

        /// <summary>撤下旧修改器，只按已选分支重算；不重复发放物品。</summary>
        public static void ApplyPassives(Unit unit)
        {
            if (unit?.RawData == null) return;
            var stats = unit.GetUnitComponent<UnitStats>();
            if (stats == null) return;

            foreach (var mod in unit.ConstellationModifiers)
                stats.RemoveModifier(mod);
            unit.ConstellationModifiers.Clear();

            int maxEnergy = unit.RawData.GetEffectiveEnergy();
            foreach (var data in ConstellationRules.Selected(unit.RawData, unit.ConstellationLevel, unit.ConstellationChoices))
            {
                if (data.effects == null) continue;
                foreach (var atom in data.effects)
                {
                    if (atom == null || atom.trigger != SkillEffectTrigger.OnDeploy) continue;
                    if (atom.kind is SkillEffectKind.GrantItem or SkillEffectKind.ApplyBuff) continue;
                    if (atom.kind != SkillEffectKind.StatBoost)
                    {
                        GICLog.Warn($"[Constellation] {data.skillID} 不支持登场/升命原子 {atom.kind}");
                        continue;
                    }

                    int value = atom.paramKey != SkillParamKey.None ? data.GetInt(atom.paramKey) : atom.value;
                    if (value == 0) continue;
                    bool percent = FindParam(data, atom.paramKey)?.baseType == SkillBaseType.Percent;
                    if (atom.statType == StatType.Energy)
                    {
                        if (percent)
                            GICLog.Warn($"[Constellation] {data.skillID} 的元能上限只支持固定值");
                        else
                            maxEnergy += value;
                        continue;
                    }

                    var type = percent && !PercentPanelStats.Contains(atom.statType)
                        ? StatModifierType.BasePercent : StatModifierType.BaseFlat;
                    var mod = new StatModifier(atom.statType, value, type);
                    stats.AddModifier(mod);
                    unit.ConstellationModifiers.Add(mod);
                }
            }

            // 只设置一次终值，避免重算时临时回到基础上限而截掉已经储存的元能。
            stats.SetStatRange(StatType.Energy, max: maxEnergy);
        }

        /// <summary>由选中的 0 命卡授予登场状态；升级重算与复苏不会再次施加。</summary>
        internal static void ApplyStartingBuffs(BattleSimState sim, Unit unit, SkillConfig.SkillData selected)
        {
            if (selected?.effects == null) return;
            foreach (var atom in selected.effects)
            {
                if (atom == null || atom.trigger != SkillEffectTrigger.OnDeploy || atom.kind != SkillEffectKind.ApplyBuff) continue;
                var config = atom.buffAsset;
                var type = config != null ? config.buffType : atom.buffType;
                var buff = BuffFactory.Create(type, 1, unit, selected.GetInt(atom.paramKey, atom.value),
                    selected.GetInt(atom.paramKey2), selected.GetInt(atom.paramKey3), config != null ? config.name : null);
                if (buff == null) continue;
                buff.SourceSkillId = (int)selected.skillID;
                sim.ApplyBuff(unit, buff, unit);
            }
        }

        private static SkillParam FindParam(SkillConfig.SkillData data, SkillParamKey key)
        {
            if (data.customParams == null || key == SkillParamKey.None) return null;
            foreach (var p in data.customParams)
                if (p != null && p.key == key) return p;
            return null;
        }

        /// <summary>只在升命成功时为本级选项发放一次物品；优先装备、补充耐久，最后才入手牌。</summary>
        internal static List<ItemGrantResult> GrantItems(BattleSimState sim, Unit unit, SkillConfig.SkillData selected)
        {
            var granted = new List<ItemGrantResult>();
            if (sim == null || unit == null || selected?.effects == null) return granted;
            string playerId = unit.GetUnitComponent<UnitIdentity>()?.OwnerPlayerID;
            if (string.IsNullOrEmpty(playerId)) return granted;

            var itemConfig = Wargame.Instance?.Context?.Get<ItemConfig>();
            var equipment = unit.GetUnitComponent<UnitEquipment>();
            foreach (var atom in selected.effects)
            {
                if (atom == null || atom.trigger != SkillEffectTrigger.OnDeploy || atom.kind != SkillEffectKind.GrantItem
                    || atom.value <= 0) continue;

                var itemName = (ItemName)atom.value;
                    var result = new ItemGrantResult { item = atom.value };
                    // 直接装备优先（追拍）：武器/配件且有空槽 → 挂单位身上。
                    // **决策八十一补充耐久语义对齐**：已装备同物品 → 授予物补充既有槽位耐久
                    //（新鲜满值相加封顶；已满 → 手牌）；未装备 → 空槽安装
                    var itemData = itemConfig?.GetItemData(itemName);
                    if (equipment != null && itemData != null
                        && (itemData.subType == ItemSubType.Weapon || itemData.subType == ItemSubType.Accessory))
                    {
                        // 单次安装量（决策八十一追记）：耐久件=配置满耐久、堆叠件=恒 1 层（「每次装备仅装备1个」）
                        int fresh = UnitEquipment.SingleInstallCount(itemName);
                        bool isWeapon = itemData.subType == ItemSubType.Weapon;
                        if (equipment.HasEquipped(itemName))
                        {
                            // 已装备 → 补充耐久（同物永不双槽）；满耐久 → 手牌
                            bool replenished;
                            int rSlot = -1, rLeft = 0, weaponLeft = 0;
                            if (isWeapon)
                                replenished = equipment.ReplenishWeapon(itemName, fresh, out weaponLeft);
                            else
                                replenished = equipment.ReplenishAccessory(itemName, fresh, out rSlot,
                                    out rLeft, out _);
                            if (replenished)
                            {
                                result.equipped = true;
                                result.replenished = true;
                                result.slotKind = isWeapon ? BattleCommand.EquipKindWeapon : BattleCommand.EquipKindAccessory;
                                result.slotIndex = isWeapon ? 0 : rSlot;
                                result.durabilityLeft = isWeapon ? weaponLeft : rLeft;
                            }
                        }
                        else if (isWeapon && equipment.HasFreeWeaponSlot && equipment.EquipWeapon(itemName, fresh))
                        {
                            result.equipped = true;
                            result.slotKind = BattleCommand.EquipKindWeapon;
                            result.durabilityLeft = equipment.WeaponDurability;
                        }
                        else if (!isWeapon && equipment.HasFreeAccessorySlot
                                 && equipment.EquipAccessory(itemName, out int slot, fresh))
                        {
                            result.equipped = true;
                            result.slotKind = BattleCommand.EquipKindAccessory;
                            result.slotIndex = slot;
                            result.durabilityLeft = equipment.GetAccessoryDurability(slot);
                        }
                    }
                    if (!result.equipped)
                        sim.GainCard(playerId, new CardId(itemName), 1); // 槽满/已满耐久/非装备物 → 手牌（新鲜满值条目）
                    granted.Add(result);
                    GICLog.Info("[Constellation] " + unit.name + " C" + unit.ConstellationLevel + " 授予 " + itemName + " → " +
                                (result.equipped
                                    ? (result.replenished ? "补充耐久（槽 " : "直接装备（槽 ") + result.slotKind + ":" + result.slotIndex + "，耐久 " + result.durabilityLeft + "）"
                                    : "手牌（槽满/已满耐久/非装备物）"));
            }
            return granted;
        }

        /// <summary>命座物品授予结果（GrantItems 返回载体）：Equipped=true 时三项槽位载荷
        /// 供调用方产 EquipItem 命令；false=已 GainCard 入手牌（产 ItemGain 命令）</summary>
        public struct ItemGrantResult
        {
            public int item;            // ItemName 枚举值
            public bool equipped;       // true=已直接装备/补充耐久到单位
            public bool replenished;    // true=补充既有装备耐久（非新槽安装——决策八十一同物合并）
            public int slotKind;        // BattleCommand.EquipKindWeapon/Accessory
            public int slotIndex;       // 配件槽号（武器=0）
            public int durabilityLeft;  // 装备后剩余耐久
        }
    }
}
