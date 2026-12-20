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
    /// 离线 AI 对局观察（编辑器域、无 Play）：真实 BattleSimState/RTSFlowController + PlayerQuotaBrain
    /// 离线驱动（BindOffline，每 0.5 秒 AI 节拍调 Decide 并提交），用于 AI 玩家行为迭代的快速验证。
    /// 不改变运行时行为；只读公共模拟状态与流程结果。
    /// </summary>
    public static class AiObservationRunner
    {
        public sealed class Options
        {
            public int Seed = 20261220;
            public BattleFogMode Fog = BattleFogMode.Skirmish;
            public AIDifficulty Difficulty = AIDifficulty.Grandmaster;
            public string Persona = "经济家";
            public int MaxSeconds = 180;
            public bool Trace = false;
        }

        private sealed class TranscriptTransport : IBattleTransport
        {
            public BattleOverMessage BattleOver { get; private set; }
            public int SegmentCount { get; private set; }
            public int CommandCount { get; private set; }

            public void HostSend(BattleMessageType type, object message)
            {
                if (type == BattleMessageType.Segment && message is SegmentMessage sm && sm.segment != null)
                {
                    SegmentCount++;
                    CommandCount += sm.segment.commands?.Count ?? 0;
                }
                else if (type == BattleMessageType.BattleOver && message is BattleOverMessage result)
                {
                    BattleOver = result;
                }
            }

            public void ClientSend(BattleMessageType type, object message) { }
            public void RegisterHostHandler(Action<BattleMessageType, string, string> handler) { }
            public void RegisterClientHandler(Action<BattleMessageType, string> handler) { }
        }

        [MenuItem("Tools/TG/AI 对局观察（离线·1v1 双 AI）")]
        public static void MenuRun()
        {
            var summary = Run(new Options());
            Debug.Log(summary);
            EditorUtility.DisplayDialog("AI 对局观察", summary.Length > 1500
                ? summary.Substring(0, 1500) + "…" : summary, "确定");
        }

        public static string Run(Options options = null)
        {
            options ??= new Options();
            EnsureEditorConfigs();
            GameObject root = null;
            try
            {
                var mapConfig = Resources.Load<BattleMapConfig>("Configs/" + BattleLaunchConfig.DefaultMapName);
                if (mapConfig == null || mapConfig.spawnZones == null || mapConfig.spawnZones.Count < 2)
                    return "FAIL：默认地图配置或出生区不足";

                root = new GameObject("AiObservationRoot") { hideFlags = HideFlags.HideAndDontSave };
                var logicRoot = new GameObject("LogicRoot");
                logicRoot.transform.SetParent(root.transform, false);

                var setups = new List<BattlePlayerSetup>
                {
                    new BattlePlayerSetup
                    {
                        PlayerId = BattleDebugPlayerIds.P1, DisplayName = "观察AI_1", IsAI = true,
                        AIDifficulty = options.Difficulty, AIPersona = options.Persona,
                        Team = TeamType.A, SpawnPosition = SpawnPositionType.Zone1,
                    },
                    new BattlePlayerSetup
                    {
                        PlayerId = BattleDebugPlayerIds.P2, DisplayName = "观察AI_2", IsAI = true,
                        AIDifficulty = options.Difficulty, AIPersona = options.Persona,
                        Team = TeamType.B, SpawnPosition = SpawnPositionType.Zone2,
                    },
                };
                foreach (var setup in setups) setup.ResolveRules();

                var map = mapConfig.BuildData();
                var sim = new BattleSimState(map.Clone(), options.Seed)
                {
                    LogicRoot = logicRoot.transform,
                    FogMode = options.Fog,
                    DeckRotationEnabled = true,
                };

                var spawnCells = new Dictionary<string, BattleCell>();
                void AssignSpawn(BattlePlayerSetup setup)
                {
                    int index = Math.Max(0, (int)setup.SpawnPosition - 1);
                    var zone = mapConfig.spawnZones.Find(z => z.zoneIndex == index + 1);
                    spawnCells[setup.PlayerId] = zone != null ? zone.center : mapConfig.spawnZones[index % mapConfig.spawnZones.Count].center;
                }
                foreach (var setup in setups) AssignSpawn(setup);

                foreach (var setup in setups) setup.RegisterIn(sim);

                var unitConfig = Wargame.Instance.Context.Get<UnitConfig>();
                var coreData = unitConfig.GetUnitData(UnitName.ProtocolCore);
                if (coreData == null) return "FAIL：协议核心配置缺失";
                foreach (var setup in setups)
                {
                    var core = UnitFactory.CreateUnitWithData(coreData);
                    if (core == null) return "FAIL：协议核心创建失败";
                    core.transform.SetParent(logicRoot.transform, false);
                    sim.RegisterUnit(core, setup.PlayerId, setup.Team, spawnCells[setup.PlayerId]);
                }

                foreach (var setup in setups)
                {
                    foreach (var entry in BattleDeckBuilder.BuildAIDefaultDeck())
                        sim.GainDeckCard(setup.PlayerId, entry.AsCardId(), entry.count, source: entry.Source);
                    sim.ApplyMoraDelta(setup.PlayerId, BattleMetrics.InitialMora);
                    sim.ApplyStaminaDelta(setup.PlayerId, BattleMetrics.InitialStamina);
                }
                sim.DealEmptyHands();

                var flow = root.AddComponent<RTSFlowController>();
                var transport = new TranscriptTransport();
                flow.Bind(sim, transport, isHost: true, isNetworked: false);
                flow.StartBattle();

                var personas = new Dictionary<string, PersonaPack>();
                if (!string.IsNullOrEmpty(options.Persona))
                    personas[options.Persona] = Resources.Load<PersonaPack>($"Configs/AI/Persona_{options.Persona}");
                var brains = new Dictionary<string, PlayerQuotaBrain>();
                foreach (var setup in setups)
                {
                    var brainGo = new GameObject($"AiBrainOffline_{setup.PlayerId}");
                    brainGo.transform.SetParent(root.transform, false);
                    var brain = brainGo.AddComponent<PlayerQuotaBrain>();
                    if (personas.TryGetValue(setup.AIPersona, out var persona)) brain.人格原型 = persona;
                    brain.BindOffline(sim, setup.PlayerId);
                    brains[setup.PlayerId] = brain;
                }

                var stats = new Dictionary<string, Dictionary<ActionType, int>>();
                var rejections = new Dictionary<string, List<string>>();
                foreach (var setup in setups)
                {
                    stats[setup.PlayerId] = new Dictionary<ActionType, int>();
                    rejections[setup.PlayerId] = new List<string>();
                }
                var trace = new StringBuilder();
                var timeline = new StringBuilder();
                var lastDecidedSecond = new Dictionary<string, int>();
                var idleSeconds = new Dictionary<string, int>();
                var maxIdleSeconds = new Dictionary<string, int>();
                var idleRun = new Dictionary<string, int>();
                foreach (var setup in setups)
                {
                    lastDecidedSecond[setup.PlayerId] = -1;
                    idleSeconds[setup.PlayerId] = 0;
                    maxIdleSeconds[setup.PlayerId] = 0;
                    idleRun[setup.PlayerId] = 0;
                }
                var lastSampleSecond = -10;
                int maxTicks = options.MaxSeconds * BattleMetrics.TicksPerSecond;
                var tickMethod = typeof(RTSFlowController)
                    .GetMethod("TickAdvance", BindingFlags.Instance | BindingFlags.NonPublic);
                if (tickMethod == null) return "FAIL：找不到 TickAdvance";
                int submitted = 0;

                while (flow.Phase == BattlePhase.Selecting && flow.CurrentTick < maxTicks)
                {
                    if (tickMethod.Invoke(flow, null) is not true) break;
                    if (flow.Phase != BattlePhase.Selecting) break;
                    int tick = flow.CurrentTick;
                    // 对齐真实 PlayerQuotaBrain.SubmitActionRoutine：每逻辑秒至多一次决策（_lastSubmittedSecond 去重）。
                    if (tick % BattleMetrics.TicksPerSecond == BattleMetrics.AiBeatTicks)
                    {
                        int second = flow.CurrentSecond;
                        foreach (var setup in setups)
                        {
                            if (sim.IsPlayerEliminated(setup.PlayerId)) continue;
                            if (lastDecidedSecond[setup.PlayerId] == second) continue;
                            lastDecidedSecond[setup.PlayerId] = second;
                            var action = brains[setup.PlayerId].Decide(second);
                            if (action == null || (action.actionType == ActionType.Pass && string.IsNullOrEmpty(action.unitId)))
                            {
                                idleSeconds[setup.PlayerId]++;
                                idleRun[setup.PlayerId]++;
                                if (idleRun[setup.PlayerId] > maxIdleSeconds[setup.PlayerId])
                                    maxIdleSeconds[setup.PlayerId] = idleRun[setup.PlayerId];
                                continue;
                            }
                            idleRun[setup.PlayerId] = 0;
                            // 真实运行时 SubmitActionRoutine 的自动切换同源复刻（离线不经过协程）。
                            var autoSwitch = brains[setup.PlayerId].PrepareAutoSwitch(sim, action);
                            if (autoSwitch != null)
                            {
                                bool swOk = flow.OnSubmitAction(autoSwitch);
                                if (swOk)
                                {
                                    var table = stats[setup.PlayerId];
                                    table.TryGetValue(ActionType.SwitchCharacter, out int swCount);
                                    table[ActionType.SwitchCharacter] = swCount + 1;
                                }
                                else
                                {
                                    rejections[setup.PlayerId].Add($"{second}s AutoSwitch→{autoSwitch.targetUnitId}");
                                }
                            }
                            bool accepted = flow.OnSubmitAction(action);
                            submitted++;
                            if (accepted)
                            {
                                var table = stats[setup.PlayerId];
                                table.TryGetValue(action.actionType, out int count);
                                table[action.actionType] = count + 1;
                                if (options.Trace)
                                {
                                    trace.Append('\n').Append($"  [{second}s] {setup.PlayerId} {action.actionType}")
                                        .Append(action.actionType == ActionType.DeployUnit
                                            ? $" {(UnitName)action.deployUnitName} 目标={action.targetUnitId} C{action.constellationLevel}"
                                            : action.actionType == ActionType.Skill
                                                ? $" {action.unitId} 技能{action.skillIndex} 目标={action.targetUnitId}"
                                                : action.actionType == ActionType.PurchaseProducedCard
                                                    ? $" {(CardType)action.buyCardType}:{action.buyCardValue}"
                                                    : action.actionType == ActionType.UseItem
                                                        ? $" {(ItemName)action.useItemId}→{action.targetUnitId}"
                                                        : action.actionType == ActionType.EquipItem
                                                            ? $" {(ItemName)action.equipItemId}→{action.targetUnitId}"
                                                            : action.actionType == ActionType.AlchemizeCard
                                                                ? $" 组{action.cardGroup}#{action.cardInstanceId}"
                                                                : action.actionType == ActionType.SwitchCharacter
                                                                    ? $" 切入={action.targetUnitId}"
                                                                    : "");
                                }
                            }
                            else
                            {
                                string detail = "";
                                if (action.actionType == ActionType.Skill)
                                {
                                    var unit = sim.GetUnit(action.unitId);
                                    bool activeSlot = unit != null
                                        && SkillExecutor.IsActiveSlot(unit, action.skillIndex, sim.SwitchOutroEnabled);
                                    bool hasTarget = unit != null && SkillExecutor.HasSelectableTarget(sim, action, unit,
                                        sim.GetTeamOf(setup.PlayerId));
                                    detail = $" 单位={action.unitId} 技能{action.skillIndex} 目标={action.targetUnitId}" +
                                        $" IsActiveSlot={activeSlot} HasTarget={hasTarget}";
                                }
                                rejections[setup.PlayerId].Add($"{second}s {action.actionType}" +
                                    (action.actionType == ActionType.DeployUnit ? $" {(UnitName)action.deployUnitName}" : "")
                                    + detail);
                            }
                        }
                    }
                    int secondNow = flow.CurrentSecond;
                    if (secondNow >= lastSampleSecond + 10)
                    {
                        lastSampleSecond = secondNow;
                        for (int i = 0; i < setups.Count; i++)
                        {
                            string pid = setups[i].PlayerId;
                            var belt = sim.DeckFor(pid);
                            string hand = belt == null ? "-" : string.Join(",", belt.Dealt.Select(c =>
                                c.IsUnit ? ((UnitName)c.value).ToString() : ((ItemName)c.value).ToString()
                                + (c.count > 1 ? $"x{c.count}" : "")));
                            string deck = belt == null ? "-" : string.Join("+", belt.Cards.Select(c =>
                                (c.IsUnit ? ((UnitName)c.value).ToString() : ((ItemName)c.value).ToString())
                                + (c.count > 1 ? $"x{c.count}" : "")));
                            timeline.Append($"\n  [{secondNow,3}s] {pid} 摩拉={sim.GetMora(pid)} 体力={sim.GetStamina(pid)}" +
                                $" 核心HP={CoreHp(sim, pid)} 组={belt?.Group ?? -1} 手牌[{hand}] 牌库({belt?.Cards.Count ?? 0})[{deck}]" +
                                $" 商店={ShopText(sim, pid)} 单位={UnitCount(sim, pid)}" +
                                $" 建筑={BuildingText(sim, pid)}");
                        }
                    }
                }

                var sb = new StringBuilder();
                sb.Append($"AI 对局观察 seed={options.Seed} fog={options.Fog} 难度={options.Difficulty} 人格={options.Persona}");
                sb.Append($"\n结果：{(transport.BattleOver == null ? $"超时（{flow.CurrentTick / BattleMetrics.TicksPerSecond}s）" : $"终局 {flow.CurrentTick / BattleMetrics.TicksPerSecond}s 胜方队伍 {(TeamType)transport.BattleOver.winnerTeam}")}");
                sb.Append($"  段数={transport.SegmentCount} 命令数={transport.CommandCount} 提交={submitted}");
                foreach (var setup in setups)
                {
                    var table = stats[setup.PlayerId];
                    sb.Append($"\n{setup.PlayerId} 行动：");
                    sb.Append(table.Count == 0 ? "（无）" : string.Join(" ",
                        table.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}={kv.Value}")));
                    if (rejections[setup.PlayerId].Count > 0)
                    {
                        sb.Append($"\n{setup.PlayerId} 被拒 {rejections[setup.PlayerId].Count} 次：");
                        sb.Append(string.Join("；", rejections[setup.PlayerId].Take(12)));
                    }
                    sb.Append($"\n{setup.PlayerId} 空过={idleSeconds[setup.PlayerId]}秒 最长空窗={maxIdleSeconds[setup.PlayerId]}秒");
                    sb.Append($"\n{setup.PlayerId} 终态：单位={UnitCount(sim, setup.PlayerId)} 核心HP={CoreHp(sim, setup.PlayerId)}" +
                        $" 摩拉={sim.GetMora(setup.PlayerId)} 体力={sim.GetStamina(setup.PlayerId)}");
                }
                sb.Append("\n时间线（每 10 秒）：").Append(timeline);
                if (options.Trace) sb.Append("\n动作轨迹：").Append(trace);
                return sb.ToString();
            }
            catch (Exception e)
            {
                return $"FAIL：观察异常 {e.GetType().Name}: {e.Message}\n{e.StackTrace}";
            }
            finally
            {
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static int CoreHp(BattleSimState sim, string playerId)
        {
            foreach (var kv in sim.SortedUnits())
            {
                var unit = kv.Value;
                var identity = unit?.GetUnitComponent<UnitIdentity>();
                if (identity == null || identity.OwnerPlayerID != playerId) continue;
                if (!BattleHeuristics.IsCore(unit)) continue;
                var stats = unit.GetUnitComponent<UnitStats>();
                return stats != null ? stats.HP : 0;
            }
            return 0;
        }

        private static int UnitCount(BattleSimState sim, string playerId)
        {
            int count = 0;
            foreach (var kv in sim.SortedUnits())
            {
                var identity = kv.Value?.GetUnitComponent<UnitIdentity>();
                if (identity != null && identity.OwnerPlayerID == playerId) count++;
            }
            return count;
        }

        private static string BuildingText(BattleSimState sim, string playerId)
        {
            var names = new List<string>();
            foreach (var kv in sim.SortedUnits())
            {
                var unit = kv.Value;
                var identity = unit?.GetUnitComponent<UnitIdentity>();
                if (identity == null || identity.OwnerPlayerID != playerId) continue;
                if (unit.RawData?.unitType != UnitType.Building) continue;
                names.Add(unit.RawData.unitName + (unit.IsUnderConstruction ? "(施工)" : ""));
            }
            return names.Count == 0 ? "-" : string.Join(",", names);
        }

        private static string ShopText(BattleSimState sim, string playerId)
        {
            var hand = sim.ProducedHandFor(playerId);
            if (hand == null || hand.Count == 0) return "-";
            var items = hand.Take(BattleSimState.ProducedHandShowLimit).Select(e =>
                (e.cardType == (int)CardType.Unit ? ((UnitName)e.cardValue).ToString() : ((ItemName)e.cardValue).ToString())
                + (e.count > 1 ? $"x{e.count}" : ""));
            return string.Join(",", items);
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
