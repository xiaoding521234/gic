using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using GIC.Battle;
using GIC.Data;
using GIC.Framework;

namespace GIC.Editor
{
    /// <summary>
    /// AI 翻新自检（编辑器域，无 Play）：验证配额脑在循环牌库/商店区/物品/炼金/
    /// 角色切换延奏下的决策输出是否合法且符合预期优先级。
    /// </summary>
    public static class AiDeckActionSelfTest
    {
        private sealed class Fixture
        {
            public GameObject Root;
            public BattleSimState Sim;
            public PlayerQuotaBrain Brain;
            public string PlayerId = BattleDebugPlayerIds.P1;
            public TeamType Team = TeamType.A;
        }

        [MenuItem("Tools/TG/AI 牌库经济自检")]
        public static void MenuRun()
        {
            var summary = Run();
            Debug.Log(summary);
            EditorUtility.DisplayDialog("AI 牌库经济自检", summary, "确定");
        }

        public static string Run()
        {
            EnsureEditorConfigs();
            var sb = new StringBuilder();
            int failed = 0;
            void Check(string name, bool ok, string detail)
            {
                sb.Append('\n').Append(ok ? "  ✓ " : "  ✗ ").Append(name);
                if (!string.IsNullOrEmpty(detail)) sb.Append("（").Append(detail).Append('）');
                if (!ok) failed++;
            }

            Fixture CreateFixture(Action<BattleSimState> buildDeck, int mora = BattleMetrics.InitialMora,
                string personaName = null)
            {
                var fixture = new Fixture
                {
                    Root = new GameObject("AiDeckSelfTestRoot") { hideFlags = HideFlags.HideAndDontSave },
                };
                var logicRoot = new GameObject("LogicRoot");
                logicRoot.transform.SetParent(fixture.Root.transform, false);
                var mapConfig = Resources.Load<BattleMapConfig>("Configs/" + BattleLaunchConfig.DefaultMapName);
                var map = mapConfig.BuildData();
                var sim = new BattleSimState(map.Clone(), 20261220)
                {
                    LogicRoot = logicRoot.transform,
                    FogMode = BattleFogMode.None,
                    DeckRotationEnabled = true,
                };
                sim.RegisterPlayer(fixture.PlayerId, fixture.Team, AIDifficulty.Grandmaster, 100);
                sim.RegisterPlayer(BattleDebugPlayerIds.P2, TeamType.B, AIDifficulty.Grandmaster, 100);
                var unitConfig = Wargame.Instance.Context.Get<UnitConfig>();
                var coreData = unitConfig.GetUnitData(UnitName.ProtocolCore);
                foreach (var pair in new[] { (BattleDebugPlayerIds.P1, TeamType.A), (BattleDebugPlayerIds.P2, TeamType.B) })
                {
                    var core = UnitFactory.CreateUnitWithData(coreData);
                    core.transform.SetParent(logicRoot.transform, false);
                    var cell = pair.Item1 == BattleDebugPlayerIds.P1 ? mapConfig.spawnZones[0].center : mapConfig.spawnZones[1].center;
                    sim.RegisterUnit(core, pair.Item1, pair.Item2, cell);
                }
                buildDeck?.Invoke(sim);
                sim.ApplyMoraDelta(fixture.PlayerId, mora);
                sim.ApplyStaminaDelta(fixture.PlayerId, BattleMetrics.InitialStamina);
                sim.DealEmptyHands();
                var brainGo = new GameObject("AiBrainSelfTest");
                brainGo.transform.SetParent(fixture.Root.transform, false);
                var brain = brainGo.AddComponent<PlayerQuotaBrain>();
                if (!string.IsNullOrEmpty(personaName))
                    brain.人格原型 = Resources.Load<PersonaPack>($"Configs/AI/Persona_{personaName}");
                brain.BindOffline(sim, fixture.PlayerId);
                fixture.Sim = sim;
                fixture.Brain = brain;
                return fixture;
            }

            void Destroy(Fixture fixture)
            {
                if (fixture?.Root != null) UnityEngine.Object.DestroyImmediate(fixture.Root);
            }

            var personaNames = new[] { "狂战士", "守城者", "经济家", "指挥官", "赌徒", "交涉家", "背叛者", "侦察家" };
            var personaPacks = personaNames.Select(name => Resources.Load<PersonaPack>($"Configs/AI/Persona_{name}")).ToArray();
            Check("八个人格资源可从 Resources 按数据身份加载", personaPacks.All(p => p != null),
                string.Join(",", personaNames.Where((_, index) => personaPacks[index] == null)));
            if (personaPacks.All(p => p != null))
            {
                var berserker = personaPacks[Array.IndexOf(personaNames, "狂战士")];
                var economist = personaPacks[Array.IndexOf(personaNames, "经济家")];
                Check("狂战士与经济家配置保有已定义的战术乘数差异",
                    Mathf.Approximately(berserker.军备桶权重, 1.3f)
                    && Mathf.Approximately(berserker.激进度, 1.5f)
                    && Mathf.Approximately(economist.升命桶权重, 1.2f)
                    && Mathf.Approximately(economist.激进度, 1f),
                    $"狂战士军备/激进={berserker.军备桶权重:F1}/{berserker.激进度:F1}，" +
                    $"经济家升命/激进={economist.升命桶权重:F1}/{economist.激进度:F1}");
            }

            // ① Persona 候选竞争：同一张升命卡、同一在场单位、同一敌方状态，仅切换人格。
            // 先记录实际结果；只有结果稳定呈现人格差异后，才把选择差异升级为严格断言。
            {
                Fixture BuildPersonaFixture(string personaName)
                {
                    return CreateFixture(sim =>
                    {
                        sim.GainDeckCard(BattleDebugPlayerIds.P1, UnitName.Amber, 1, source: HandCardSource.Regular);
                        var unitConfig = Wargame.Instance.Context.Get<UnitConfig>();
                        var ally = UnitFactory.CreateUnitWithData(unitConfig.GetUnitData(UnitName.Amber));
                        ally.transform.SetParent(sim.LogicRoot, false);
                        sim.RegisterUnit(ally, BattleDebugPlayerIds.P1, TeamType.A, new BattleCell(5, 3));
                        var enemy = UnitFactory.CreateUnitWithData(unitConfig.GetUnitData(UnitName.Kaeya));
                        enemy.transform.SetParent(sim.LogicRoot, false);
                        sim.RegisterUnit(enemy, BattleDebugPlayerIds.P2, TeamType.B, new BattleCell(10, 3));
                    }, mora: 200, personaName: personaName);
                }

                var economistFixture = BuildPersonaFixture("经济家");
                var berserkerFixture = BuildPersonaFixture("狂战士");
                var economistAction = economistFixture.Brain.Decide(30);
                var berserkerAction = berserkerFixture.Brain.Decide(30);
                string Describe(ActionData action)
                    => action == null ? "null" : $"{action.actionType}/{(UnitName)action.deployUnitName}/skill={action.skillIndex}";
                Check("人格候选竞争夹具可运行（经济家 vs 狂战士）", economistAction != null && berserkerAction != null,
                    $"经济家={Describe(economistAction)}，狂战士={Describe(berserkerAction)}");
                Destroy(economistFixture);
                Destroy(berserkerFixture);
            }

            // ② 商店区购买：展示的旗帜买得起（余钱仍够角色预留）→ 优先购买。
            {
                var f = CreateFixture(sim =>
                {
                    foreach (var card in BattleDeckBuilder.BuildAIDefaultDeck())
                        sim.GainDeckCard(BattleDebugPlayerIds.P1, card.AsCardId(), card.count, source: card.Source);
                    sim.AddProducedHandCard(BattleDebugPlayerIds.P1, UnitName.FavoniusBanner, 1);
                });
                var action = f.Brain.Decide(0);
                Check("商店购买优先（旗帜）", action != null && action.actionType == ActionType.PurchaseProducedCard
                    && action.buyCardType == (int)CardType.Unit && action.buyCardValue == (int)UnitName.FavoniusBanner,
                    action == null ? "null" : action.actionType.ToString());
                if (action != null && action.actionType == ActionType.PurchaseProducedCard)
                {
                    bool ok = f.Sim.TryPurchaseProduced(action, out int cost);
                    var bought = f.Sim.DeckFor(f.PlayerId).Dealt.FirstOrDefault(c =>
                        c.value == (int)UnitName.FavoniusBanner && c.Source == HandCardSource.PurchasedFreeDeploy);
                    Check("商店购买执行（扣 50 且入手牌末尾）", ok && cost == 50 && bought != null,
                        $"ok={ok} cost={cost} 入组={bought != null}");
                }
                Destroy(f);
            }

            // ② 角色预留摩拉：手里有可出的角色卡（50 摩拉）只剩 60 时，不买 50 摩拉的商店建筑，先出角色。
            {
                var f = CreateFixture(sim =>
                {
                    sim.GainDeckCard(BattleDebugPlayerIds.P1, UnitName.Amber, 1, source: HandCardSource.InitialInfinite);
                    sim.AddProducedHandCard(BattleDebugPlayerIds.P1, UnitName.FavoniusBanner, 1);
                }, mora: 60);
                var action = f.Brain.Decide(0);
                Check("角色预留阻止抢钱购买", action != null && action.actionType == ActionType.DeployUnit
                    && action.deployUnitName == (int)UnitName.Amber,
                    action == null ? "null" : $"{action.actionType} {(UnitName)action.deployUnitName}");
                Destroy(f);
            }

            // ③ 使用物品：我方角色受伤时，手牌苹果应被使用到该角色。
            {
                Fixture f = null;
                string amberId = null;
                f = CreateFixture(sim =>
                {
                    sim.GainDeckCard(BattleDebugPlayerIds.P1, ItemName.Apple, 1);
                    sim.GainDeckCard(BattleDebugPlayerIds.P1, ItemName.Mora, 1);
                });
                var unitConfig = Wargame.Instance.Context.Get<UnitConfig>();
                var amber = UnitFactory.CreateUnitWithData(unitConfig.GetUnitData(UnitName.Amber));
                amber.transform.SetParent(f.Root.transform.Find("LogicRoot"), false);
                amberId = f.Sim.RegisterUnit(amber, f.PlayerId, f.Team, new BattleCell(2, 2));
                amber.GetUnitComponent<UnitStats>().SetBaseValue(StatType.HP, 50);
                var action = f.Brain.Decide(0);
                Check("食物用于受伤角色", action != null && action.actionType == ActionType.UseItem
                    && action.useItemId == (int)ItemName.Apple && action.targetUnitId == amberId,
                    action == null ? "null" : $"{action.actionType} {(ItemName)action.useItemId}→{action.targetUnitId}");
                Destroy(f);
            }

            // ④ 主动炼金：货币卡是废卡 → 无其他候选时立即焚烧过牌（不等待角色 CD）。
            {
                var f = CreateFixture(sim =>
                {
                    sim.GainDeckCard(BattleDebugPlayerIds.P1, ItemName.Mora, 100);
                    sim.GainDeckCard(BattleDebugPlayerIds.P1, ItemName.Apple, 1);
                }, mora: 0);
                var action = f.Brain.Decide(0);
                bool ok = action != null && action.actionType == ActionType.AlchemizeCard;
                if (ok)
                {
                    bool alchemized = f.Sim.TryAlchemize(action, out int reward);
                    ok = alchemized && reward == 2;
                    Check("主动炼金焚烧货币卡（2 星=2 摩拉）", ok, $"ok={alchemized} reward={reward}");
                }
                else Check("主动炼金焚烧货币卡（2 星=2 摩拉）", false,
                    action == null ? "null" : action.actionType.ToString());
                Destroy(f);
            }

            // ⑤ 初始无限角色卡不可烧：只剩两张无限角色卡且摩拉不足时，不得炼金销毁它们。
            {
                var f = CreateFixture(sim =>
                {
                    sim.GainDeckCard(BattleDebugPlayerIds.P1, UnitName.Amber, 1, source: HandCardSource.InitialInfinite);
                    sim.GainDeckCard(BattleDebugPlayerIds.P1, UnitName.Kaeya, 1, source: HandCardSource.InitialInfinite);
                }, mora: 0);
                var action = f.Brain.Decide(0);
                Check("初始无限角色卡不被炼金", action == null || action.actionType != ActionType.AlchemizeCard,
                    action == null ? "null" : action.actionType.ToString());
                Destroy(f);
            }

            // ⑥ 角色切换延奏：两个可切换角色在场且已有活跃角色时，不产生被 Host 拒绝的 Enso 技能行动。
            {
                var f = CreateFixture(sim =>
                {
                    sim.GainDeckCard(BattleDebugPlayerIds.P1, ItemName.Mora, 100);
                });
                var unitConfig = Wargame.Instance.Context.Get<UnitConfig>();
                var amber = UnitFactory.CreateUnitWithData(unitConfig.GetUnitData(UnitName.Amber));
                amber.transform.SetParent(f.Root.transform.Find("LogicRoot"), false);
                var amberId = f.Sim.RegisterUnit(amber, f.PlayerId, f.Team, new BattleCell(2, 2));
                var kaeya = UnitFactory.CreateUnitWithData(unitConfig.GetUnitData(UnitName.Kaeya));
                kaeya.transform.SetParent(f.Root.transform.Find("LogicRoot"), false);
                f.Sim.RegisterUnit(kaeya, f.PlayerId, f.Team, new BattleCell(3, 2));
                f.Sim.CharacterSwitch.TrySwitchTo(f.Sim, new ActionData
                {
                    playerId = f.PlayerId,
                    actionType = ActionType.SwitchCharacter,
                    targetUnitId = amberId,
                    turnNumber = 0,
                }, out _, out _);
                var action = f.Brain.Decide(1);
                bool ensoSkill = action != null && action.actionType == ActionType.Skill
                    && f.Sim.GetUnit(action.unitId)?.Skills != null
                    && action.skillIndex >= 0 && action.skillIndex < f.Sim.GetUnit(action.unitId).Skills.Count
                    && f.Sim.GetUnit(action.unitId).Skills[action.skillIndex]?.RawData?.skillType == SkillType.Enso;
                Check("SwitchOutro 下不生成 Enso Skill 行动", !ensoSkill,
                    action == null ? "null" : action.actionType.ToString());
                Destroy(f);
            }

            return $"AI 牌库经济自检：{(failed == 0 ? "PASS" : $"FAIL（{failed} 项）")}{sb}";
        }

        private static void EnsureEditorConfigs()
        {
            var wg = Wargame.Instance;
            if (wg.Context != null) return;
            var ctx = new ApplicationContext();
            ctx.Register<ConfigManager>();
            ctx.ProcessConfigurations();
            ctx.InjectAll();
            ctx.Get<ConfigManager>().Init();
            typeof(Wargame).GetProperty("Context", BindingFlags.Public | BindingFlags.Instance)
                .SetValue(wg, ctx, null);
        }
    }
}
