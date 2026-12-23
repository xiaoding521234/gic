using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using GIC.Data;
using GIC.Framework;
using GIC.Battle;

namespace GIC.Editor
{


    /// <summary>用当前逐拍规则重演同版录制，并比对命令、状态及终局。</summary>
    public static partial class ReplayRunner
    {
        private static string ReplayDir => Path.Combine(Application.persistentDataPath, "Replays");

        // ==================== 菜单入口 ====================

        [MenuItem("Tools/TG/回放回归（最新录制）")]
        public static void RunLatest()
        {
            if (!Directory.Exists(ReplayDir))
            {
                ReportFail("无录制目录", $"先开录制（游戏内 replay on）打一局：{ReplayDir}");
                return;
            }
            var files = Directory.GetFiles(ReplayDir, "*.jsonl");
            if (files.Length == 0)
            {
                ReportFail("无录制文件", $"先开录制（游戏内 replay on）打一局：{ReplayDir}");
                return;
            }
            Array.Sort(files); // 文件名含时间戳=按局序
            var path = files[files.Length - 1];
            var summary = Run(path);
            ReportResult(summary, Path.GetFileName(path));
        }

        [MenuItem("Tools/TG/回放回归（选择文件…）")]
        public static void RunPick()
        {
            var path = EditorUtility.OpenFilePanel("选择回放录制", ReplayDir, "jsonl");
            if (string.IsNullOrEmpty(path)) return;
            var summary = Run(path);
            ReportResult(summary, Path.GetFileName(path));
        }

        /// <summary>F0-5 双跑确定性：同 seed 同命令连续跑两遍，摘要逐字比对——
        /// 捕捉字典遍历序/静态状态泄漏等「录制基线之外」的非确定性（Run 摘要只含计数与断言文本，无耗时字段）。</summary>
        [MenuItem("Tools/TG/回放回归（双跑确定性）")]
        public static void RunDoubleLatest()
        {
            if (!Directory.Exists(ReplayDir))
            {
                ReportFail("无录制目录", $"先开录制（游戏内 replay on）打一局：{ReplayDir}");
                return;
            }
            var files = Directory.GetFiles(ReplayDir, "*.jsonl");
            if (files.Length == 0)
            {
                ReportFail("无录制文件", $"先开录制（游戏内 replay on）打一局：{ReplayDir}");
                return;
            }
            Array.Sort(files); // 文件名含时间戳=按局序
            var path = files[files.Length - 1];

            var first = Run(path);
            var second = Run(path);
            bool bothPass = !first.Contains("FAIL") && !second.Contains("FAIL");
            bool identical = string.Equals(first, second, StringComparison.Ordinal);

            var sb = new StringBuilder();
            if (bothPass && identical)
            {
                sb.Append("PASS：双跑确定性（摘要逐字一致）");
                sb.Append($"\n{first}");
            }
            else
            {
                sb.Append("FAIL：双跑不一致或存在断言失败");
                sb.Append($"\n第一跑：{(first.Contains("FAIL") ? "FAIL" : "PASS")}");
                sb.Append($"\n第二跑：{(second.Contains("FAIL") ? "FAIL" : "PASS")}");
                sb.Append($"\n--- 第一跑 ---\n{first}");
                sb.Append($"\n--- 第二跑 ---\n{second}");
            }
            ReportResult(sb.ToString(), Path.GetFileName(path));
        }

        [MenuItem("Tools/TG/回放回归（自测·合成局闭环）")]
        public static void SelfTestMenu()
        {
            var summary = SelfTest();
            ReportResult(summary, "SelfTest（合成局）");
        }

        // ==================== 主流程 ====================

        /// <summary>执行回放回归（编辑器域同步 headless；异常包住防半途 GameObject 泄漏）</summary>
        public static string Run(string jsonlPath)
        {
            GameObject logicRoot = null;
            try
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || BattleRecorder.CurrentPath != null)
                    return "FAIL：请退出 Play Mode 并结束当前录制后重演";
                var recording = ParseFile(jsonlPath);
                var header = recording.Header;
                if (header.formatVersion != ReplayHeaderLine.CurrentFormat)
                    return $"FAIL：录制版本 v{header.formatVersion} 与当前 v{ReplayHeaderLine.CurrentFormat} 不匹配；请用当前版本重录，或在对应版本查看原录制";
                if (recording.End == null)
                    return $"FAIL：v{header.formatVersion} 缺少结束拍（录制仍在写入或未正常收笔）";
                int expectedFinalHash = 0;
                if (recording.Over != null && !int.TryParse(recording.Over.finalStateHash, NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out expectedFinalHash))
                    return "FAIL：缺少或无法读取终局状态 hash";
                if (header.players == null || header.players.Count < 2
                    || header.players.Any(p => p == null || p.moraIncomePercent <= 0
                        || p.resources?.deck == null || p.resources.playerId != p.playerId))
                    return "FAIL：回放开局名册或玩家规则不完整";
                if (header.isNetworked && (recording.AiBatches.Count != 0 || recording.Submits.Count != 0)
                    || !header.isNetworked && recording.Inputs.Count != 0)
                    return "FAIL：录制包含与对局模式不一致的输入";

                var decisions = new Dictionary<int, List<ActionData>>();
                foreach (var batch in recording.AiBatches)
                {
                    int tick = batch.actions[0].submitTick;
                    if (tick <= 0 || batch.actions.Any(a => a.submitTick != tick) || decisions.ContainsKey(tick))
                        return $"FAIL：无效或重复的 AI 批 tick={tick}";
                    decisions.Add(tick, batch.actions);
                }
                int latestEvidenceTick = Math.Max(recording.LastInputTick,
                    Math.Max(recording.LastHashTick, recording.LastSubmitTick));
                if (decisions.Count != 0) latestEvidenceTick = Math.Max(latestEvidenceTick, decisions.Keys.Max());
                int endTick = recording.End.tick;
                if (endTick < latestEvidenceTick || endTick < 0
                    || (recording.Over != null && recording.Over.finalTick != endTick))
                    return "FAIL：结束拍与录制输入/终局拍不一致";
                if (endTick == 0 && recording.Submits.Count == 0)
                    return "FAIL：录制未执行任何行动或拍";

                EnsureEditorConfigs();
                if (!BattleContentFingerprint.Matches(BattleContentFingerprint.Current(), header.rulesFingerprint))
                    return "FAIL：录制战斗配置指纹缺失或不一致；请使用录制时的规则资产，或用当前版本重录";
                var map = LoadReplayMap(header.mapName);
                if (!BattleContentFingerprint.Matches(BattleContentFingerprint.OpeningMap(map), header.mapFingerprint))
                    return $"FAIL：录制地图指纹缺失或不一致（{header.mapName}）；请使用录制时的开局地图，或重录";
                logicRoot = new GameObject("ReplayLogicRoot") { hideFlags = HideFlags.HideAndDontSave };
                var sim = BuildSimFromHeader(header, logicRoot, map);
                var transport = new CollectingTransport();
                var flow = logicRoot.AddComponent<RTSFlowController>();
                var differences = new StringBuilder();
                int hashesMatched = 0;
                int hashesChecked = 0;
                flow.BindReplay(sim, transport, header.isNetworked, decisions, (tick, actual) =>
                {
                    if (recording.HashByTick.TryGetValue(tick, out var expected))
                    {
                        hashesChecked++;
                        if (actual == expected) hashesMatched++;
                        else if (differences.Length == 0)
                            differences.Append($"\nFAIL：状态 hash 漂移首现 tick {tick}（录制 {expected} vs 回放 {actual}）");
                    }
                    else if (differences.Length == 0)
                        differences.Append($"\nFAIL：录制缺少 tick {tick} 的状态 hash");
                });
                flow.StartBattle();

                var submits = new Queue<ReplaySubmitLine>(recording.Submits);
                while (true)
                {
                    // 单机含第 0 拍；秒拍中的 hash 在同拍的外部上交之前。
                    while (submits.Count != 0 && submits.Peek().action.submitTick == flow.CurrentTick)
                    {
                        if (!flow.ApplyReplaySubmit(submits.Peek().action)) break;
                        submits.Dequeue();
                    }
                    if (flow.CurrentTick >= endTick || flow.Phase != BattlePhase.Selecting) break;
                    int nextTick = flow.CurrentTick + 1;
                    InputBatchMessage input = null;
                    if (header.isNetworked && !recording.Inputs.TryGetValue(nextTick, out input))
                        input = new InputBatchMessage { tick = nextTick };
                    if (!flow.StepReplay(input)) return $"FAIL：无法推进 tick {nextTick}";
                }

                var summary = new StringBuilder(DiffSegments(recording.Segments, transport.Segments));
                summary.Append(differences);
                if (hashesChecked != recording.HashByTick.Count)
                    summary.Append("\nFAIL：有状态 hash 尚未比对");
                else if (differences.Length == 0)
                    summary.Append($"\nhash 自证 PASS：{hashesMatched} 拍逐拍一致");

                var over = transport.BattleOver;
                if (recording.Over != null)
                {
                    if (over == null || over.winnerTeam != recording.Over.winnerTeam || over.finalTick != recording.Over.finalTick)
                        summary.Append($"\nFAIL：终局不一致（录制胜方 {recording.Over.winnerTeam}，回放胜方 {over?.winnerTeam} / tick {over?.finalTick}）");
                    else
                    {
                        string result = over.IsDraw ? "平局" : $"胜方队伍 {over.winnerTeam}";
                        summary.Append($"\n终局一致：{result}（回放 tick {over.finalTick}）");
                        int actual = RTSFlowController.ComputeStateHash(sim);
                        summary.Append(actual == expectedFinalHash
                            ? "\n终局状态 hash PASS"
                            : $"\nFAIL：终局状态 hash 不一致（录制 {expectedFinalHash} vs 回放 {actual}）");
                    }
                }
                else if (over != null)
                    summary.Append($"\nFAIL：回放提前终局 tick {over.finalTick}，录制未终局");
                else
                    summary.Append($"\n未终局录制：执行到 tick {flow.CurrentTick}");

                if (submits.Count > 0) summary.Append($"\nFAIL：{submits.Count} 条上交行动未消费");
                if (flow.CurrentTick != endTick)
                    summary.Append("\nFAIL：未消费到录制结束拍");
                return summary.ToString();
            }
            catch (Exception e)
            {
                return $"FAIL：回放异常 {e.GetType().Name}: {e.Message}\n{e.StackTrace}";
            }
            finally
            {
                if (logicRoot != null) UnityEngine.Object.DestroyImmediate(logicRoot); // 单位全挂其下连带回收
            }
        }

        // ==================== 自测（合成局闭环） ====================

        /// <summary>单机、联机各录一次中途停录及正常终局，使用正式流程重演并检查损坏的收尾。</summary>
        public static string SelfTest()
        {
            string directory = Path.Combine(Path.GetTempPath(), "gic-replay-check-" + Guid.NewGuid().ToString("N"));
            try
            {
                var summaries = new List<string>();
                foreach (bool isNetworked in new[] { false, true })
                {
                    summaries.Add(SelfTest(isNetworked, false, directory));
                    summaries.Add(SelfTest(isNetworked, true, directory));
                }
                return string.Join("\n", summaries);
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        private static string SelfTest(bool isNetworked, bool finishBattle, string directory)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || BattleRecorder.CurrentPath != null)
                return "FAIL：只能在非播放、非录制状态运行自测";
            EnsureEditorConfigs();

            if (AIPlayerConfig.ResolveMoraIncomePercent(AIDifficulty.Apprentice) != AIPlayerConfig.DefaultMoraIncomePercent
                || AIPlayerConfig.ResolveMoraIncomePercent(AIDifficulty.Rival) != AIPlayerConfig.DefaultMoraIncomePercent
                || AIPlayerConfig.ResolveMoraIncomePercent(AIDifficulty.Grandmaster) != AIPlayerConfig.DefaultMoraIncomePercent)
                return "FAIL：非天理难度收入倍率必须为默认值";
            int configuredProvidenceIncome = AITuningConfig.Instance.天理摩拉收入百分比;
            int expectedProvidenceIncome = configuredProvidenceIncome > 0
                ? configuredProvidenceIncome : AIPlayerConfig.DefaultMoraIncomePercent;
            if (AIPlayerConfig.ResolveMoraIncomePercent(AIDifficulty.Providence) != expectedProvidenceIncome
                || AIPlayerConfig.ResolveProvidenceMoraIncomePercent(0) != AIPlayerConfig.DefaultMoraIncomePercent
                || AIPlayerConfig.ResolveProvidenceMoraIncomePercent(-1) != AIPlayerConfig.DefaultMoraIncomePercent
                || AIPlayerConfig.ResolveProvidenceMoraIncomePercent(130) != 130)
                return "FAIL：天理收入倍率未按正配置值或默认值解析";

            var mapConfig = Resources.Load<BattleMapConfig>("Configs/" + BattleLaunchConfig.DefaultMapName);
            if (mapConfig == null || mapConfig.spawnZones == null || mapConfig.spawnZones.Count < 2)
                return "FAIL：默认地图出生区不足 2（自测前置不满足）";

            const int seed = 20261105;
            var setups = new List<BattlePlayerSetup>
            {
                new BattlePlayerSetup { PlayerId = BattleDebugPlayerIds.P1, DisplayName = "自测P1", Team = TeamType.A },
                new BattlePlayerSetup { PlayerId = BattleDebugPlayerIds.P2, DisplayName = "自测P2", Team = TeamType.B },
            };
            // 终局用同一出生区的三格直线：两端是核心，中间可合法部署凯亚并用霜袭命中右侧核心。
            var center = mapConfig.spawnZones[0].center;
            var delta = new BattleCell(1, 0);
            var spawnCells = new Dictionary<string, BattleCell>
            {
                { BattleDebugPlayerIds.P1, finishBattle ? center - delta : center },
                { BattleDebugPlayerIds.P2, finishBattle ? center + delta : mapConfig.spawnZones[1].center },
            };
            HandCard MoraCard() => new HandCard(new CardId(ItemName.Mora), 200);
            HandCard StaminaCard() => new HandCard(new CardId(ItemName.Stamina), finishBattle ? 200 : 60);
            var hands = new Dictionary<string, List<HandCard>>
            {
                { BattleDebugPlayerIds.P1, new List<HandCard> { MoraCard(), StaminaCard() } },
                { BattleDebugPlayerIds.P2, new List<HandCard> { MoraCard(), StaminaCard() } },
            };
            if (finishBattle) hands[BattleDebugPlayerIds.P1].Add(new HandCard(new CardId(UnitName.Kaeya), 1));
            hands[BattleDebugPlayerIds.P1].Add(new HandCard(new CardId(UnitName.FavoniusBanner), 1));

            foreach (var setup in setups) setup.ResolveRules();
            var header = new ReplayHeaderLine
            {
                formatVersion = ReplayHeaderLine.CurrentFormat,
                seed = seed,
                mapName = BattleLaunchConfig.DefaultMapName,
                fogMode = (int)BattleFogMode.None,
                players = setups.Select(s => new ReplayPlayerLine
                {
                    playerId = s.PlayerId,
                    team = (int)s.Team,
                    spawnX = spawnCells[s.PlayerId].x,
                    spawnY = spawnCells[s.PlayerId].y,
                    hand = hands[s.PlayerId],
                    moraIncomePercent = s.MoraIncomePercent,
                }).ToList(),
            };
            bool previouslyEnabled = BattleRecorder.Enabled;
            string path;
            GameObject logicRoot = null;
            try
            {
                BattleRecorder.Enabled = true;
                logicRoot = new GameObject("SelfTestRecordRoot") { hideFlags = HideFlags.HideAndDontSave };
                var sim = BuildSimFromHeader(header, logicRoot);
                BattleRecorder.CaptureSetup(seed, BattleLaunchConfig.DefaultMapName, mapConfig.BuildData(), (int)BattleFogMode.None,
                    setups, spawnCells, sim.TakeSnapshot(0).resources, isNetworked, directory);
                path = BattleRecorder.CurrentPath;
                if (path == null) return "FAIL：合成录制未产出文件";
                var live = logicRoot.AddComponent<RTSFlowController>();
                var transport = new CollectingTransport();
                live.Bind(sim, transport, isNetworked: isNetworked);
                live.StartBattle();
                var belt = sim.DeckFor(BattleDebugPlayerIds.P1);
                if (!live.OnSubmitAction(new ActionData { playerId = BattleDebugPlayerIds.P1,
                        actionType = ActionType.AlchemizeCard, cardGroup = belt.Group,
                        cardInstanceId = belt.Dealt.Last().instanceId }))
                    return "FAIL：录制自测炼金未受理";
                if (finishBattle)
                {
                    if (isNetworked)
                        while (live.CurrentTick < BattleMetrics.InputDelayTicks)
                            if (!Tick(live)) return "FAIL：炼金输入未结算";
                    string failure = PlayTerminalFixture(live, sim, center);
                    if (failure != null) return failure;
                    if (transport.BattleOver?.winnerTeam != (int)TeamType.A
                        || transport.BattleOver.finalTick != live.CurrentTick || BattleRecorder.IsRecording)
                        return "FAIL：核心终局未发布预期胜方和拍号，或没有自动收笔";
                }
                else
                {
                    const int totalTicks = 2 * BattleMetrics.TicksPerSecond + 3;
                    while (live.CurrentTick < totalTicks)
                        if (!Tick(live)) return $"FAIL：自测录制停在第 {live.CurrentTick} 拍";
                }
                if (CountHandUnit(sim, BattleDebugPlayerIds.P1, UnitName.FavoniusBanner) != 0)
                    return "FAIL：录制自测炼金后旗帜仍留在手牌";
            }
            finally
            {
                if (logicRoot != null) UnityEngine.Object.DestroyImmediate(logicRoot);
                BattleRecorder.EndSession();
                BattleRecorder.Enabled = previouslyEnabled;
            }

            var lines = File.ReadAllLines(path);
            string summary = Run(path);
            if (summary.Contains("FAIL")) return summary;
            string variant = Path.Combine(directory, "verification-variant.jsonl");
            File.WriteAllLines(variant, lines.Take(lines.Length - 1));
            if (!Run(variant).StartsWith($"FAIL：v{ReplayHeaderLine.CurrentFormat} 缺少结束拍", StringComparison.Ordinal))
                return "FAIL：缺少收尾行仍被接受";
            if (!isNetworked && !finishBattle)
            {
                var changedHeader = JsonUtility.FromJson<ReplayHeaderLine>(lines[0]);
                foreach (int version in new[] { ReplayHeaderLine.CurrentFormat - 1, ReplayHeaderLine.CurrentFormat + 1 })
                {
                    changedHeader.formatVersion = version;
                    // 不同版本的正文无需符合当前格式，也不应被解析或模拟。
                    File.WriteAllLines(variant, new[] { JsonUtility.ToJson(changedHeader), "not a current-format row" });
                    if (!Run(variant).StartsWith($"FAIL：录制版本 v{version} 与当前", StringComparison.Ordinal))
                        return $"FAIL：未在读取正文前拒绝不同版本 v{version}";
                }
                File.WriteAllText(variant, "{\"kind\":\"header\"}");
                if (!Run(variant).StartsWith("FAIL：录制版本 v0 与当前", StringComparison.Ordinal))
                    return "FAIL：录制缺少版本仍被接受";

                changedHeader = JsonUtility.FromJson<ReplayHeaderLine>(lines[0]);
                string rules = changedHeader.rulesFingerprint;
                foreach (string bad in new[] { null, new string('0', 64) })
                {
                    changedHeader.rulesFingerprint = bad;
                    lines[0] = JsonUtility.ToJson(changedHeader);
                    File.WriteAllLines(variant, lines);
                    if (!Run(variant).StartsWith("FAIL：录制战斗配置指纹", StringComparison.Ordinal))
                        return "FAIL：录制缺少规则指纹或规则指纹不符仍被接受";
                }
                changedHeader.rulesFingerprint = rules;
                changedHeader.mapFingerprint = new string('0', 64);
                lines[0] = JsonUtility.ToJson(changedHeader);
                File.WriteAllLines(variant, lines);
                if (!Run(variant).StartsWith("FAIL：录制地图指纹", StringComparison.Ordinal))
                    return "FAIL：地图指纹不符仍被接受";
            }

            if (finishBattle)
            {
                if (!summary.Contains("终局状态 hash PASS")) return "FAIL：终局状态未比对";
                string failure = VerifyTerminalReplayVariants(lines, variant);
                if (failure != null) return failure;
            }
            string title = finishBattle ? "炼金、核心摧毁、终局校验" : "炼金、hash、非整秒停录";
            return (isNetworked ? "联机" : "单机") + $"回放自测（{title}）→ " + summary;
        }

        private static string PlayTerminalFixture(RTSFlowController live, BattleSimState sim, BattleCell deployCell)
        {
            const string player = BattleDebugPlayerIds.P1;
            var belt = sim.DeckFor(player);
            int deployTick = live.CurrentTick + BattleMetrics.InputDelayTicks;
            if (!live.OnSubmitAction(new ActionData { playerId = player, actionType = ActionType.DeployUnit,
                    cardInstanceId = belt.Dealt.Single(c => c.value == (int)UnitName.Kaeya).instanceId, cardGroup = belt.Group,
                    deployUnitName = (int)UnitName.Kaeya, deployCell = deployCell }))
                return "FAIL：终局自测部署未受理";
            while (live.CurrentTick <= deployTick)
                if (!Tick(live)) return "FAIL：终局自测部署拍未推进";

            var caster = sim.SortedUnits().FirstOrDefault(p => p.Value.RawData?.unitName == UnitName.Kaeya);
            int slot = caster.Value?.Skills.FindIndex(s => s.RawData?.skillID == SkillName.Kaeya_Frostgnaw) ?? -1;
            if (slot < 0) return "FAIL：终局自测未部署凯亚或缺少霜袭";

            int nextCast = live.CurrentTick;
            const int maxTick = 90 * BattleMetrics.TicksPerSecond;
            while (live.Phase == BattlePhase.Selecting && live.CurrentTick < maxTick)
            {
                if (live.CurrentTick == nextCast)
                {
                    if (!live.OnSubmitAction(new ActionData { playerId = player, unitId = caster.Key,
                            actionType = ActionType.Skill, skillIndex = slot, aimX = 1000 }))
                        return "FAIL：终局自测霜袭未受理";
                    nextCast += BattleMetrics.SkillCooldownTicks(SkillType.Normal, caster.Value.Skills[slot].RawData);
                }
                else if (live.CurrentTick % BattleMetrics.AiBeatTicks == BattleMetrics.AiBeatTicks - 1)
                {
                    // 以玩家指令占住伙伴脑的决策窗，避免自主移动离开固定测试位置。
                    if (!live.OnSubmitAction(new ActionData { playerId = player, unitId = caster.Key, actionType = ActionType.Pass }))
                        return "FAIL：终局自测占位指令未受理";
                }
                if (live.Phase == BattlePhase.Selecting && !Tick(live)) return "FAIL：终局自测未推进";
            }
            return live.Phase == BattlePhase.Finished ? null : "FAIL：终局自测未在时限内摧毁核心";
        }

        private static string VerifyTerminalReplayVariants(string[] lines, string variant)
        {
            var over = JsonUtility.FromJson<ReplayOverLine>(lines[lines.Length - 2]);
            over.finalTick++;
            lines[lines.Length - 2] = JsonUtility.ToJson(over);
            File.WriteAllLines(variant, lines);
            if (!Run(variant).StartsWith("FAIL：结束拍与录制输入/终局拍不一致", StringComparison.Ordinal))
                return "FAIL：错误的终局拍未被检出";
            over.finalTick--;

            int winner = over.winnerTeam;
            over.winnerTeam = (int)TeamType.B;
            lines[lines.Length - 2] = JsonUtility.ToJson(over);
            File.WriteAllLines(variant, lines);
            if (!Run(variant).Contains("FAIL：终局不一致")) return "FAIL：错误的胜方未被检出";
            over.winnerTeam = winner;

            int hash = int.Parse(over.finalStateHash, CultureInfo.InvariantCulture);
            over.finalStateHash = (hash ^ 1).ToString(CultureInfo.InvariantCulture);
            lines[lines.Length - 2] = JsonUtility.ToJson(over);
            File.WriteAllLines(variant, lines);
            if (!Run(variant).Contains("FAIL：终局状态 hash 不一致")) return "FAIL：错误的终局状态 hash 未被检出";

            over.finalStateHash = null;
            lines[lines.Length - 2] = JsonUtility.ToJson(over);
            File.WriteAllLines(variant, lines);
            if (!Run(variant).StartsWith("FAIL：缺少或无法读取终局状态 hash", StringComparison.Ordinal))
                return "FAIL：新版录制缺少终局状态 hash 仍被接受";

            return null;
        }

        // ==================== sim 重建（Run 与 SelfTest 共用） ====================

        /// <summary>按录制 header 重建 BattleSimState（与 BattleScreen 开局装配逐参同构：
        /// 名册注册 → 协议核心 spawn〔名册序=unitId 分配序与录制局一致〕→ 手牌注入〔三参
        /// GainCard=录制局 BattleScreen 同款调用〕）。logicRoot 由调用方持有负责销毁。</summary>
        private static BattleSimState BuildSimFromHeader(ReplayHeaderLine header, GameObject logicRoot)
            => BuildSimFromHeader(header, logicRoot, LoadReplayMap(header.mapName));

        private static BattleMapData LoadReplayMap(string mapName)
        {
            var mapConfig = Resources.Load<BattleMapConfig>("Configs/" + mapName);
            if (mapConfig == null) throw new InvalidOperationException($"地图配置不存在 {mapName}");
            var map = mapConfig.BuildData();
            if (map?.HasValidTerrainLayout() != true) throw new InvalidOperationException("地图数据非法");
            return map;
        }

        private static BattleSimState BuildSimFromHeader(ReplayHeaderLine header, GameObject logicRoot, BattleMapData map)
        {
            var sim = new BattleSimState(map, header.seed);
            sim.LogicRoot = logicRoot.transform;
            sim.FogMode = (BattleFogMode)header.fogMode;
            sim.TickSkillHitsEnabled = header.formatVersion >= ReplayHeaderLine.TickSkillHitsFormat;
            sim.DirectControlsEnabled = header.formatVersion >= ReplayHeaderLine.DirectControlsFormat;
            sim.SkillBufferEnabled = header.formatVersion >= ReplayHeaderLine.SkillBufferFormat;
            sim.SweptMovementEnabled = header.formatVersion >= ReplayHeaderLine.SweptMovementFormat;
            sim.CombatRevisionEnabled = header.formatVersion >= ReplayHeaderLine.CombatRevisionFormat;
            sim.CombatSystemsEnabled = header.formatVersion >= ReplayHeaderLine.CombatSystemsFormat;
            sim.SwitchOutroEnabled = header.formatVersion >= ReplayHeaderLine.SwitchOutroFormat;
            sim.DeckRotationEnabled = header.formatVersion >= ReplayHeaderLine.DeckRotationFormat;

            var unitConfig = Wargame.Instance.Context.Get<UnitConfig>();
            foreach (var pl in header.players)
            {
                var difficulty = pl.isAI == 0 ? AIDifficulty.Grandmaster : (AIDifficulty)pl.aiDifficulty;
                int incomePercent = pl.moraIncomePercent > 0 ? pl.moraIncomePercent
                    : AIPlayerConfig.ResolveMoraIncomePercent(difficulty); // 合成夹具可省略；文件入口要求显式值。
                sim.RegisterPlayer(pl.playerId, (TeamType)pl.team, difficulty, incomePercent);
            }
            foreach (var pl in header.players)
            {
                var coreData = unitConfig.GetUnitData(UnitName.ProtocolCore);
                var core = UnitFactory.CreateUnitWithData(coreData);
                if (core == null) throw new InvalidOperationException("协议核心创建失败（UnitConfig 链）");
                core.transform.SetParent(logicRoot.transform, false);
                sim.RegisterUnit(core, pl.playerId, (TeamType)pl.team,
                    new BattleCell(pl.spawnX, pl.spawnY));
            }
            foreach (var pl in header.players)
            {
                if (sim.DeckRotationEnabled && pl.resources != null)
                {
                    if (!sim.RestoreDeckResources(pl.resources)) throw new FormatException("回放开局牌库无效");
                    continue;
                }
                if (!sim.DeckRotationEnabled) sim.RegisterHand(pl.playerId, new List<HandCard>());
                if (pl.hand == null) continue;
                foreach (var h in pl.hand)
                    sim.GainCard(pl.playerId, h.AsCardId(), h.count,
                        header.formatVersion >= ReplayHeaderLine.ExactEndTickFormat ? h.durability : -1,
                        h.Source);
            }
            sim.DealEmptyHands();
            return sim;
        }

        // ==================== 录制解析 ====================

        private class Recording
        {
            public ReplayHeaderLine Header;
            public readonly List<ReplayActionsLine> AiBatches = new List<ReplayActionsLine>();
            public readonly List<ReplaySubmitLine> Submits = new List<ReplaySubmitLine>();
            public readonly List<Segment> Segments = new List<Segment>();
            public readonly Dictionary<int, int> HashByTick = new Dictionary<int, int>();
            public readonly Dictionary<int, InputBatchMessage> Inputs = new Dictionary<int, InputBatchMessage>();
            public ReplayOverLine Over;
            public ReplayEndLine End;
            public int LastHashTick;
            public int LastInputTick;
            public int LastSubmitTick;
        }

        [Serializable]
        private class LineKind { public string kind = null; }

        private static Recording ParseFile(string path)
        {
            var rec = new Recording();
            int lineNumber = 0;
            foreach (var line in File.ReadLines(path))
            {
                lineNumber++;
                if (string.IsNullOrWhiteSpace(line)) continue;
                string kind = JsonUtility.FromJson<LineKind>(line)?.kind;
                if (rec.End != null || (rec.Header == null && kind != "header"))
                    throw new FormatException($"第 {lineNumber} 行位于 header/end 边界之外");
                switch (kind)
                {
                    case "header" when rec.Header == null:
                        rec.Header = JsonUtility.FromJson<ReplayHeaderLine>(line)
                            ?? throw new FormatException("无效的 header 行");
                        if (rec.Header.formatVersion != ReplayHeaderLine.CurrentFormat) return rec;
                        break;
                    case "actions":
                        var actions = JsonUtility.FromJson<ReplayActionsLine>(line);
                        if (actions?.actions == null || actions.actions.Count == 0 || actions.actions.Any(a => a == null))
                            throw new FormatException($"第 {lineNumber} 行 AI 批无效");
                        rec.AiBatches.Add(actions);
                        break;
                    case "submit":
                        var submit = JsonUtility.FromJson<ReplaySubmitLine>(line);
                        if (submit?.action == null || submit.action.submitTick < rec.LastSubmitTick)
                            throw new FormatException($"第 {lineNumber} 行上交拍无效");
                        rec.LastSubmitTick = submit.action.submitTick;
                        rec.Submits.Add(submit);
                        break;
                    case "inputBatch":
                        var batch = JsonUtility.FromJson<ReplayInputBatchLine>(line)?.batch;
                        if (batch?.inputs == null || batch.inputs.Count == 0 || batch.tick <= rec.LastInputTick
                            || batch.inputs.Any(i => i?.action == null))
                            throw new FormatException($"第 {lineNumber} 行联机输入批为空、乱序或重复");
                        rec.LastInputTick = batch.tick;
                        rec.Inputs.Add(batch.tick, batch);
                        break;
                    case "segment":
                        var segment = JsonUtility.FromJson<ReplaySegmentLine>(line)?.segment;
                        rec.Segments.Add(segment ?? throw new FormatException($"第 {lineNumber} 行缺少命令段"));
                        break;
                    case "tick":
                        var hash = JsonUtility.FromJson<ReplayTickLine>(line);
                        if (hash == null || hash.tick <= rec.LastHashTick)
                            throw new FormatException($"第 {lineNumber} 行 hash 拍无效");
                        rec.LastHashTick = hash.tick;
                        rec.HashByTick.Add(hash.tick, hash.hash);
                        break;
                    case "over" when rec.Over == null:
                        rec.Over = JsonUtility.FromJson<ReplayOverLine>(line);
                        break;
                    case "end":
                        rec.End = JsonUtility.FromJson<ReplayEndLine>(line);
                        break;
                    default:
                        throw new FormatException($"第 {lineNumber} 行的类型无效或重复：{kind}");
                }
            }
            if (rec.Header == null) throw new FormatException("录制缺少 header 行");
            return rec;
        }

        // ==================== diff ====================

        private static string DiffSegments(List<Segment> recorded, List<Segment> replayed)
        {
            int totalCmds = 0;
            foreach (var s in recorded) totalCmds += s.commands?.Count ?? 0;

            var sb = new StringBuilder();
            if (recorded.Count != replayed.Count)
                sb.Append($"\n段数不一致：录制 {recorded.Count} vs 回放 {replayed.Count}");

            int n = Math.Min(recorded.Count, replayed.Count);
            for (int i = 0; i < n; i++)
            {
                var a = JsonUtility.ToJson(recorded[i]);
                var b = JsonUtility.ToJson(replayed[i]);
                if (a == b) continue;
                sb.Append($"\n首个差异：第 {i + 1} 段（录制 turn={recorded[i].turnNumber} slice={recorded[i].sliceIndex}"
                          + $" {recorded[i].commands?.Count ?? 0} 命令 vs 回放 turn={replayed[i].turnNumber}"
                          + $" slice={replayed[i].sliceIndex} {replayed[i].commands?.Count ?? 0} 命令）");
                sb.Append("\n录制: " + Snippet(a));
                sb.Append("\n回放: " + Snippet(b));
                break; // 只报首个差异（避免刷屏）
            }

            return sb.Length == 0
                ? $"PASS：{recorded.Count} 段 / {totalCmds} 命令逐条一致"
                : "FAIL：命令流漂移" + sb;
        }

        /// <summary>差异定位：截首个不同字符的上下文窗口</summary>
        private static string Snippet(string json)
        {
            return json.Length <= 160 ? json : json.Substring(0, 160) + "…";
        }

        // ==================== 编辑器域配置容器 ====================

        /// <summary>编辑器域最小容器：Register&lt;ConfigManager&gt; + [Bean] 链 + 静态访问层 Initialize，
        /// 反射注入 Wargame.Instance.Context（纯 C# 单例裸件）。已注入时跳过（幂等）。</summary>
        private static void EnsureEditorConfigs()
        {
            var wg = Wargame.Instance; // Singleton<T> 纯 C#：首次访问自动 new 裸件（Context=null）
            if (wg.Context != null) return;

            var ctx = new ApplicationContext();
            ctx.Register<ConfigManager>();
            ctx.ProcessConfigurations(); // [Bean]：UnitConfig/ItemConfig/... 从 Resources 加载并注册
            ctx.InjectAll();             // ConfigManager 自身 [Autowired]（_unitConfig/_itemConfig/_cardResolver）
            ctx.Get<ConfigManager>().Init(); // [PostConstruct]：静态访问层 Initialize（ElementFaction/BattlePalette/AITuning/CardConfigResolver/StarVisual）

            typeof(Wargame).GetProperty("Context", BindingFlags.Public | BindingFlags.Instance)
                .SetValue(wg, ctx, null);
            GICLog.Info("[ReplayRunner] 编辑器域配置容器已注入（ConfigManager Bean 链）");
        }

        // ==================== 帧同步输入管线自检（F1，docs/active/50 §3.3/§4.2） ====================

        /// <summary>
        /// 无头自检：验证提前封存、定序、迟到输入顺延、缺拍等待以及终局和 hash 时序。
        /// 使用合成双核心局，不用 Play Mode。
        /// </summary>
        [MenuItem("Tools/TG/帧同步管线自检（输入批时序）")]
        public static void FrameSyncPipelineSelfTestMenu()
        {
            ReportResult(FrameSyncPipelineSelfTest(), "帧同步管线自检");
        }

        public static string FrameSyncPipelineSelfTest()
        {
            EnsureEditorConfigs();
            var mapConfig = Resources.Load<BattleMapConfig>("Configs/" + BattleLaunchConfig.DefaultMapName);
            if (mapConfig == null || mapConfig.spawnZones == null || mapConfig.spawnZones.Count < 2)
                return "FAIL：默认地图出生区不足 2（自测前置不满足）";

            var header = new ReplayHeaderLine
            {
                formatVersion = ReplayHeaderLine.DeckRotationFormat - 1,
                seed = 20261106,
                mapName = BattleLaunchConfig.DefaultMapName,
                fogMode = (int)BattleFogMode.None,
                players = new List<ReplayPlayerLine>
                {
                    new ReplayPlayerLine
                    {
                        playerId = BattleDebugPlayerIds.P1, team = (int)TeamType.A,
                        spawnX = mapConfig.spawnZones[0].center.x, spawnY = mapConfig.spawnZones[0].center.y,
                        hand = new List<HandCard>
                        {
                            new HandCard(new CardId(ItemName.Mora), BattleMetrics.InitialMora),
                            new HandCard(new CardId(ItemName.Stamina), BattleMetrics.InitialStamina),
                        },
                    },
                    new ReplayPlayerLine
                    {
                        playerId = BattleDebugPlayerIds.P2, team = (int)TeamType.B,
                        spawnX = mapConfig.spawnZones[1].center.x, spawnY = mapConfig.spawnZones[1].center.y,
                        hand = new List<HandCard>
                        {
                            new HandCard(new CardId(ItemName.Mora), BattleMetrics.InitialMora),
                            new HandCard(new CardId(ItemName.Stamina), BattleMetrics.InitialStamina),
                        },
                    },
                },
            };

            var sb = new StringBuilder();
            int failures = 0;
            GameObject root = null, hostGo = null, clientGo = null;
            try
            {
                root = new GameObject("FSSelfTestRoot") { hideFlags = HideFlags.HideAndDontSave };
                const string p1 = BattleDebugPlayerIds.P1, p2 = BattleDebugPlayerIds.P2;
                const UnitName orderCard = UnitName.FavoniusBanner; // Both cores sell this building.
                var hostSim = BuildSimFromHeader(header, root);
                var hostTransport = new BatchRecordingTransport();
                hostGo = new GameObject("FSSelfTestHost") { hideFlags = HideFlags.HideAndDontSave };
                var host = hostGo.AddComponent<RTSFlowController>();
                host.Bind(hostSim, hostTransport, isHost: true, isNetworked: true);
                host.StartBattle();
                var opening = hostTransport.FindBatch(1);
                failures += Check(sb, "①开局发送第 1 拍空批", opening?.inputs?.Count == 0, "");

                // 目标拍设为 2；即使以后修改输入延迟，本自检仍覆盖相同的封存边界。
                int submitTick = 2 - BattleMetrics.InputDelayTicks;
                bool acceptedP2 = host.ReceiveInputCommand(PurchaseInput(p2, orderCard, 0, submitTick), p2);
                bool acceptedP1Second = host.ReceiveInputCommand(PurchaseInput(p1, orderCard, 1, submitTick), p1);
                bool acceptedP1First = host.ReceiveInputCommand(PurchaseInput(p1, orderCard, 0, submitTick), p1);
                bool noEarlyPublish = hostTransport.FindBatch(2) == null
                    && CountHandUnit(hostSim, p1, orderCard) == 0 && CountHandUnit(hostSim, p2, orderCard) == 0;
                bool stepped = Tick(host);
                var ordered = hostTransport.FindBatch(2);
                bool orderOk = ordered?.inputs?.Count == 3
                    && ordered.inputs[0].playerId == BattleDebugPlayerIds.P1
                    && ordered.inputs[0].seq == 0
                    && ordered.inputs[1].playerId == BattleDebugPlayerIds.P1
                    && ordered.inputs[1].seq == 1
                    && ordered.inputs[2].playerId == BattleDebugPlayerIds.P2;
                failures += Check(sb, "②第 1 拍末封存第 2 拍并按玩家、序号定序",
                    acceptedP2 && acceptedP1Second && acceptedP1First && noEarlyPublish && stepped && host.CurrentTick == 1 && orderOk, "");

                string orderedBefore = ordered == null ? null : JsonUtility.ToJson(ordered);
                var late = PurchaseInput(p2, orderCard, 1, submitTick);
                bool lateAccepted = host.ReceiveInputCommand(late, p2); // 第 2 拍已封存，顺延到第 3 拍。
                stepped = Tick(host);
                var rebased = hostTransport.FindBatch(3);
                bool movedForward = rebased?.inputs?.Count == 1 && rebased.inputs[0].seq == late.seq
                    && CountHandUnit(hostSim, p2, orderCard) == 1;
                failures += Check(sb, "③晚到输入不改已发批，而是顺延到未封存拍",
                    lateAccepted && stepped && hostTransport.CountBatches(2) == 1 && movedForward && late.action.turnNumber == -1, "");
                string rebasedBefore = rebased == null ? null : JsonUtility.ToJson(rebased);
                stepped = Tick(host);
                failures += Check(sb, "④第 3 拍购买到账、不反写已封存输入，第 4 拍仍发送空批",
                    stepped && host.CurrentTick == 3 && hostSim.CurrentTick == 3 && CountHandUnit(hostSim, p2, orderCard) == 2
                    && movedForward && late.action.turnNumber == -1 && rebased.inputs[0].action.turnNumber == -1
                    && JsonUtility.ToJson(rebased) == rebasedBefore && hostTransport.FindBatch(4)?.inputs?.Count == 0, "");

                var clientSim = BuildSimFromHeader(header, root);
                var clientTransport = new BatchRecordingTransport();
                clientGo = new GameObject("FSSelfTestClient") { hideFlags = HideFlags.HideAndDontSave };
                var client = clientGo.AddComponent<RTSFlowController>();
                client.Bind(clientSim, clientTransport, isHost: false, isNetworked: true);
                client.StartBattle();
                client.ReceiveInputBatch(ordered);
                bool waitingForStart = !Tick(client) && client.CurrentTick == 0 && clientSim.CurrentTick == 0;
                failures += Check(sb, "⑤后续批不能跳过缺失拍", waitingForStart, "");

                client.ReceiveInputBatch(new InputBatchMessage { tick = 2 }); // 重复批不能替换首份。
                client.ReceiveInputBatch(opening); // 用经 JsonUtility 往返后的空批解锁。
                bool tookOpening = Tick(client) && client.CurrentTick == 1;
                bool tookOrdered = Tick(client) && client.CurrentTick == 2 && clientSim.CurrentTick == 2
                    && CountHandUnit(clientSim, p1, orderCard) == 2 && CountHandUnit(clientSim, p2, orderCard) == 1
                    && orderOk && ordered.inputs.All(i => i.action.turnNumber == -1) && JsonUtility.ToJson(ordered) == orderedBefore;
                client.ReceiveInputBatch(opening); // 已消费的批也不能重复推进。
                failures += Check(sb, "⑥空批解锁，原输入批应用，重复批不重放",
                    tookOpening && tookOrdered && !Tick(client) && client.CurrentTick == 2, "");

                client.ReceiveHostBattleOver(new BattleOverMessage { finalTick = 3, winnerTeam = (int)TeamType.A });
                bool deferred = client.Phase == BattlePhase.Selecting && clientTransport.LastBattleOver == null;
                client.ReceiveInputBatch(rebased);
                bool finished = Tick(client) && client.CurrentTick == 3 && client.Phase == BattlePhase.Finished
                    && clientTransport.LastBattleOver?.winnerTeam == (int)TeamType.A && SameState(hostSim, clientSim)
                    && rebasedBefore != null && JsonUtility.ToJson(rebased) == rebasedBefore;
                failures += Check(sb, "⑦Host 终局在终局拍消费后才生效", deferred && finished && !Tick(client), "");

                // 单机不要求输入批，开局和普通推进都不产生联机确认包。
                var localTransport = new BatchRecordingTransport();
                client.Bind(BuildSimFromHeader(header, root), localTransport);
                client.StartBattle();
                bool localOk = Tick(client) && client.CurrentTick == 1 && localTransport.Batches.Count == 0;
                failures += Check(sb, "⑧单机无需等待输入批", localOk, "");

                // Host 预发秒拍批，客户端确实可能先到该拍。hash 只能等 Host 封存后一拍再发。
                var hashTransport = new BatchRecordingTransport();
                client.Bind(BuildSimFromHeader(header, root), hashTransport, isHost: false, isNetworked: true);
                client.StartBattle();
                int hashTick = BattleMetrics.TicksPerSecond;
                for (int tick = host.CurrentTick + 1; tick < hashTick; tick++)
                    if (!Tick(host)) break;
                for (int tick = 1; tick <= hashTick; tick++)
                {
                    client.ReceiveInputBatch(hostTransport.FindBatch(tick));
                    if (!Tick(client)) break;
                }
                bool hashDeferred = host.CurrentTick == hashTick - 1 && client.CurrentTick == hashTick
                    && hashTransport.LastHashReport == null;
                stepped = Tick(host);
                client.ReceiveInputBatch(hostTransport.FindBatch(hashTick + 1));
                bool hashSent = Tick(client) && hashTransport.LastHashReport?.tick == hashTick;
                failures += Check(sb, "⑨秒拍 hash 不早于 Host 的对应记录", hashDeferred && stepped && hashSent, "");

                // ⑩ 双端同构：客户端按 BattleStart（seed/map/roster/初始快照）重建的 Sim 必须与
                //    Host 完全同 hash——覆盖 unitId 分配序、初始手牌、雾模式（交接清单首秒漂移风险）
                header.players[1].isAI = 1;
                header.players[1].aiDifficulty = (int)AIDifficulty.Providence;
                const int providenceIncomePercent = 175; // Deliberately differs from the installed tuning asset.
                header.players[1].moraIncomePercent = providenceIncomePercent;
                header.formatVersion = ReplayHeaderLine.CurrentFormat;
                var hostSim2 = BuildSimFromHeader(header, root);
                header.formatVersion = ReplayHeaderLine.DeckRotationFormat - 1;
                var startMsg = new BattleStartMessage
                {
                    rulesVersion = BattleStartMessage.CurrentRulesVersion,
                    rulesFingerprint = BattleContentFingerprint.Current(),
                    map = hostSim2.Map,
                    seed = header.seed,
                    fogMode = header.fogMode,
                    initialSnapshot = hostSim2.TakeSnapshot(0),
                    roster = new List<BattlePlayerSetup>
                    {
                        new BattlePlayerSetup
                        {
                            PlayerId = BattleDebugPlayerIds.P1, DisplayName = "自测P1", Team = TeamType.A, MoraIncomePercent = 100,
                        },
                        new BattlePlayerSetup
                        {
                            PlayerId = BattleDebugPlayerIds.P2, DisplayName = "自测P2", Team = TeamType.B,
                            IsAI = true, AIDifficulty = AIDifficulty.Providence, MoraIncomePercent = providenceIncomePercent,
                        },
                    },
                };
                startMsg = JsonUtility.FromJson<BattleStartMessage>(JsonUtility.ToJson(startMsg));
                bool compatible = BattleContentFingerprint.MatchesRules(startMsg.rulesVersion,
                    BattleContentFingerprint.Current(), startMsg.rulesFingerprint);
                BattleSimState clientSim2 = null;
                bool clientBuilt = compatible && BattleSession.TryBuildClientSim(startMsg, root.transform, out clientSim2);
                int hostHash = RTSFlowController.ComputeStateHash(hostSim2);
                int clientHash = clientBuilt ? RTSFlowController.ComputeStateHash(clientSim2) : 0;
                failures += Check(sb, "⑩双端 Sim 开局同构（hash 一致）", clientBuilt && hostHash == clientHash,
                    $"host={hostHash} client={clientHash} units={hostSim2.Units.Count}/{clientSim2?.Units.Count}");

                // 制造客户端先判另一队胜出的漂移，仍以 Host 的拍号和胜方为准。
                var divergentTransport = new BatchRecordingTransport();
                var divergentSim = BuildSimFromHeader(header, root);
                client.Bind(divergentSim, divergentTransport, isHost: false, isNetworked: true);
                client.StartBattle();
                divergentSim.RemoveUnit(divergentSim.Units.Values.Single(core =>
                    core.GetUnitComponent<UnitIdentity>()?.OwnerPlayerID == BattleDebugPlayerIds.P1));
                client.ReceiveInputBatch(new InputBatchMessage { tick = 1 });
                bool stillRunning = Tick(client) && RTSFlowController.CheckBattleOver(divergentSim) == TeamType.B
                    && client.Phase == BattlePhase.Selecting && divergentTransport.LastBattleOver == null;
                client.ReceiveHostBattleOver(new BattleOverMessage { finalTick = 2, winnerTeam = (int)TeamType.A });
                client.ReceiveInputBatch(new InputBatchMessage { tick = 2 });
                bool hostWinner = Tick(client) && client.CurrentTick == 2 && client.Phase == BattlePhase.Finished
                    && divergentTransport.LastBattleOver?.winnerTeam == (int)TeamType.A;
                failures += Check(sb, "⑪本地提前判出不同胜方也不抢先结束对局", stillRunning && hostWinner, "");

                failures += CheckPurchases(sb, header, root, host, client);
                failures += CheckSeparation(sb, header, root, host, client);
                failures += Check(sb, "⑱猎鹿人餐馆在两端按名册倍率到账，普通座位和独立局不受污染",
                    clientBuilt && CheckBuildingIncome(hostSim2, clientSim2, header.players)
                    && clientSim2.GetAiDifficulty(BattleDebugPlayerIds.P2) == AIDifficulty.Providence
                    && clientSim.ScaleMoraIncome(BattleDebugPlayerIds.P2, 5) == 5, "");
                failures += Check(sb, "⑲联机表现的延迟地形命令不会反写模拟", clientBuilt && CheckClientTerrainIsolation(startMsg, clientSim2), "");
            }
            finally
            {
                if (hostGo != null) UnityEngine.Object.DestroyImmediate(hostGo);
                if (clientGo != null) UnityEngine.Object.DestroyImmediate(clientGo);
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
            }

            sb.Append(failures == 0 ? "\nPASS：19/19" : $"\nFAIL：{failures} 项不通过");
            sb.Append("\n注：重复批、终局分歧和归属不符会打印预期警告");
            return sb.ToString();
        }

        private static bool CheckClientTerrainIsolation(BattleStartMessage message, BattleSimState client)
        {
            var initial = message.map.GetTile(0, 0);
            var newer = initial == TileType.Water ? TileType.ThinIce : TileType.Water;
            client.Map.SetTile(0, 0, newer);
            bool viewDidNotAdvanceEarly = message.map.GetTile(0, 0) == initial;
            int hashBeforePlayback = RTSFlowController.ComputeStateHash(client);
            // The view replays an older change after the simulation has advanced.
            message.map.SetTile(0, 0, initial);
            return viewDidNotAdvanceEarly && client.Map.GetTile(0, 0) == newer
                && RTSFlowController.ComputeStateHash(client) == hashBeforePlayback;
        }

        private static bool CheckBuildingIncome(BattleSimState host, BattleSimState client,
            IReadOnlyList<ReplayPlayerLine> players)
        {
            foreach (var sim in new[] { host, client })
            {
                var before = new Dictionary<string, int>();
                var expected = new Dictionary<string, int>();
                foreach (var p in players)
                {
                    var restaurant = SpawnFixture(sim, p, UnitName.GoodHunter, new BattleCell(p.spawnX + 1, p.spawnY));
                    before.Add(p.playerId, sim.GetMora(p.playerId));
                    int percent = p.moraIncomePercent > 0 ? p.moraIncomePercent : 100;
                    expected.Add(p.playerId, restaurant.RawData.效果数值 * percent / 100);
                }

                var commands = new List<BattleCommand>();
                new BuildingEffectsSystem(sim).CollectSecondBeatEffects(2, new List<BattleEffect>(), commands);
                foreach (var p in players)
                {
                    int gain = expected[p.playerId];
                    if (gain <= 0 || sim.GetMora(p.playerId) != before[p.playerId] + gain
                        || !commands.Exists(c => c.type == BattleCommandType.StatChange && c.metadata == BattleCommand.StatKindMora
                            && c.actorUnitId == p.playerId && c.value == gain)) return false;
                }
            }
            return SameState(host, client);
        }

        private static int CheckPurchases(StringBuilder sb, ReplayHeaderLine header, GameObject root,
            RTSFlowController host, RTSFlowController client)
        {
            var p1 = header.players[0];
            var p2 = header.players[1];
            var hostSim = BuildSimFromHeader(header, root);
            var clientSim = BuildSimFromHeader(header, root);
            var hostShop = SpawnFixture(hostSim, p2, UnitName.KnightsOfFavonius, new BattleCell(p2.spawnX, p2.spawnY));
            var clientShop = SpawnFixture(clientSim, p2, UnitName.KnightsOfFavonius, new BattleCell(p2.spawnX, p2.spawnY));
            var hostWire = new BatchRecordingTransport();
            var clientWire = new BatchRecordingTransport();
            var collection = new PlayerSaveData();
            collection.progress.ownedUnits = new List<SaveCardData>
            {
                new SaveCardData { id = new CardId(UnitName.Amber), count = 1 },
                new SaveCardData { id = new CardId(UnitName.Kaeya), count = 0 },
            };
            var owned = new HashSet<int>(collection.EnumerateOwnedUnitIds());
            int failures = Check(sb, "⑫零数量收藏不授予购买许可", owned.SetEquals(new[] { (int)UnitName.Amber }), "");
            host.Bind(hostSim, hostWire, isNetworked: true, ownsPurchaseUnit: (pid, unitId) =>
                pid == p2.playerId && owned.Contains(unitId));
            client.Bind(clientSim, clientWire, isHost: false, isNetworked: true);
            host.StartBattle();
            client.StartBattle();

            bool SubmitRemote(UnitName unitName, string owner, string sender)
                => client.OnSubmitAction(BuyUnitInput(owner, unitName))
                   && host.ReceiveInputCommand(clientWire.LastInputCommand, sender);

            bool wrongOwner = SubmitRemote(UnitName.FavoniusBanner, p1.playerId, p2.playerId);
            bool locked = SubmitRemote(UnitName.Kaeya, p2.playerId, p2.playerId);
            bool noSource = SubmitRemote(UnitName.Amber, p1.playerId, p1.playerId);
            bool ownAmber = SubmitRemote(UnitName.Amber, p2.playerId, p2.playerId);
            bool freeOfUnlock = host.OnSubmitAction(BuyUnitInput(p1.playerId, UnitName.FavoniusBanner));
            failures += Check(sb, "⑬房主验证连接、售卖来源和角色收藏，建筑不受收藏限制",
                !wrongOwner && !locked && !noSource && ownAmber && freeOfUnlock, "");

            int buyTick = Math.Max(2, BattleMetrics.InputDelayTicks);
            int initialMora = hostSim.GetMora(p1.playerId);
            bool before = StepBothTo(host, hostWire, client, buyTick - 1)
                && hostSim.GetMora(p1.playerId) == initialMora && clientSim.GetMora(p2.playerId) == initialMora
                && CountHandUnit(hostSim, p1.playerId, UnitName.FavoniusBanner) == 0
                && CountHandUnit(clientSim, p2.playerId, UnitName.Amber) == 0
                && hostWire.Segments.Count == 0 && clientWire.Segments.Count == 0;
            var unitConfig = Wargame.Instance.Context.Get<UnitConfig>();
            int flagCost = new CardId(UnitName.FavoniusBanner).PurchaseCostOf(unitConfig, null);
            int amberCost = new CardId(UnitName.Amber).PurchaseCostOf(unitConfig, null);
            bool after = StepBothTo(host, hostWire, client, buyTick)
                && hostWire.FindBatch(buyTick)?.inputs?.Count == 2
                && flagCost > 0 && amberCost > 0
                && hostSim.GetMora(p1.playerId) == initialMora - flagCost
                && hostSim.GetMora(p2.playerId) == initialMora - amberCost
                && CountHandUnit(hostSim, p1.playerId, UnitName.FavoniusBanner) == 1
                && CountHandUnit(clientSim, p2.playerId, UnitName.Amber) == 1
                && SameState(hostSim, clientSim)
                && hostWire.Segments.Count == 2 && DiffSegments(hostWire.Segments, clientWire.Segments).StartsWith("PASS");
            failures += Check(sb, "⑭购买不提前扣费；目标拍两端手牌、摩拉、hash 与命令一致", before && after, "");

            bool accepted = host.OnSubmitAction(BuyUnitInput(p1.playerId, UnitName.FavoniusBanner))
                && SubmitRemote(UnitName.Amber, p2.playerId, p2.playerId);
            hostSim.RemoveUnit(hostShop);
            clientSim.RemoveUnit(clientShop);
            foreach (var sim in new[] { hostSim, clientSim })
                sim.ApplyMoraDelta(p1.playerId, flagCost - 1 - sim.GetMora(p1.playerId));
            int previousSegments = hostWire.Segments.Count;
            bool executionRejected = StepBothTo(host, hostWire, client, buyTick * 2)
                && hostSim.GetMora(p1.playerId) == flagCost - 1
                && hostSim.GetMora(p2.playerId) == initialMora - amberCost
                && CountHandUnit(hostSim, p1.playerId, UnitName.FavoniusBanner) == 1
                && CountHandUnit(hostSim, p2.playerId, UnitName.Amber) == 1
                && hostWire.Segments.Count == previousSegments && clientWire.Segments.Count == previousSegments
                && SameState(hostSim, clientSim);
            failures += Check(sb, "⑮已受理购买若结算拍缺摩拉或失去建筑，不改状态也不产命令",
                accepted && executionRejected, "");

            var local = BuildSimFromHeader(header, root);
            var localWire = new BatchRecordingTransport();
            host.Bind(local, localWire);
            host.StartBattle();
            bool instant = host.OnSubmitAction(BuyUnitInput(p1.playerId, UnitName.FavoniusBanner))
                && host.CurrentTick == 0 && localWire.Batches.Count == 0 && localWire.Segments.Count == 1
                && local.GetMora(p1.playerId) == initialMora - flagCost
                && CountHandUnit(local, p1.playerId, UnitName.FavoniusBanner) == 1;
            return failures + Check(sb, "⑯单机购买同步扣费并入手牌", instant, "");
        }

        private static int CheckSeparation(StringBuilder sb, ReplayHeaderLine header, GameObject root,
            RTSFlowController host, RTSFlowController client)
        {
            var player = header.players[0];
            var overlap = new BattleCell(player.spawnX + 1, player.spawnY);
            var hostSim = BuildSimFromHeader(header, root);
            var clientSim = BuildSimFromHeader(header, root);
            var hostWire = new BatchRecordingTransport();
            var clientWire = new BatchRecordingTransport();
            var hostA = SpawnFixture(hostSim, player, UnitName.Kaeya, overlap);
            var hostB = SpawnFixture(hostSim, player, UnitName.Kaeya, overlap);
            var hostAir = SpawnFixture(hostSim, player, UnitName.Amber, overlap);
            var clientA = SpawnFixture(clientSim, player, UnitName.Kaeya, overlap);
            var clientB = SpawnFixture(clientSim, player, UnitName.Kaeya, overlap);
            var clientAir = SpawnFixture(clientSim, player, UnitName.Amber, overlap);
            var airStart = hostSim.GetPosCm(hostAir);
            host.Bind(hostSim, hostWire, isNetworked: true);
            client.Bind(clientSim, clientWire, isHost: false, isNetworked: true);
            host.StartBattle();
            client.StartBattle();

            int emitTick = UnitSeparationSystem.PushEmitIntervalTicks;
            bool early = StepBothTo(host, hostWire, client, emitTick - 1)
                && hostWire.Segments.Count == 0 && clientWire.Segments.Count == 0;
            bool reached = StepBothTo(host, hostWire, client, emitTick);
            var posA = hostSim.GetPosCm(hostA);
            var posB = hostSim.GetPosCm(hostB);
            bool pushed = hostWire.Segments.Count == 1 && hostWire.Segments[0].startTick == emitTick
                && hostWire.Segments[0].commands.Count == 2
                && hostWire.Segments[0].commands.All(c => c.type == BattleCommandType.Move && c.metadata == BattleCommand.MovePushed);
            return Check(sb, "⑰同层重叠双端分离，异层不推挤，hash 与 5Hz MovePushed 一致",
                early && reached && posA != posB && posA == clientSim.GetPosCm(clientA) && posB == clientSim.GetPosCm(clientB)
                && hostSim.GetPosCm(hostAir) == airStart && clientSim.GetPosCm(clientAir) == airStart
                && SameState(hostSim, clientSim) && pushed && DiffSegments(hostWire.Segments, clientWire.Segments).StartsWith("PASS"), "");
        }

        private static Unit SpawnFixture(BattleSimState sim, ReplayPlayerLine player, UnitName name, BattleCell cell)
        {
            var unit = UnitFactory.CreateUnitWithData(Wargame.Instance.Context.Get<UnitConfig>().GetUnitData(name));
            if (unit == null) throw new InvalidOperationException($"帧同步自检单位创建失败：{name}");
            unit.transform.SetParent(sim.LogicRoot, false);
            sim.RegisterUnit(unit, player.playerId, (TeamType)player.team, cell);
            return unit;
        }

        private static bool StepBothTo(RTSFlowController host, BatchRecordingTransport hostWire,
            RTSFlowController client, int tick)
        {
            while (host.CurrentTick < tick)
            {
                client.ReceiveInputBatch(hostWire.FindBatch(host.CurrentTick + 1));
                if (!Tick(host) || !Tick(client) || client.CurrentTick != host.CurrentTick) return false;
            }
            return host.CurrentTick == tick && client.CurrentTick == tick;
        }

        private static int CountHandUnit(BattleSimState sim, string playerId, UnitName name)
            => sim.GetHand(playerId).Where(c => c.IsUnit && c.value == (int)name).Sum(c => c.count);

        private static bool SameState(BattleSimState a, BattleSimState b)
            => RTSFlowController.ComputeStateHash(a) == RTSFlowController.ComputeStateHash(b);

        private static ActionData BuyUnitInput(string playerId, UnitName unitName)
            => new ActionData
            {
                playerId = playerId,
                actionType = ActionType.BuyCard,
                buyCardType = (int)CardType.Unit,
                buyCardValue = (int)unitName,
            };

        private static InputCommandMessage PurchaseInput(string playerId, UnitName card, int seq, int submitTick)
        {
            var action = BuyUnitInput(playerId, card);
            action.submitTick = submitTick;
            action.turnNumber = -1;
            return new InputCommandMessage
            {
                playerId = playerId,
                seq = seq,
                submitTick = submitTick,
                action = action,
            };
        }

        private static bool Tick(RTSFlowController flow)
            => typeof(RTSFlowController)
                .GetMethod("TickAdvance", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.Invoke(flow, null) is true;

        private static int Check(StringBuilder sb, string name, bool ok, string detail)
        {
            sb.Append('\n').Append(ok ? "  ✓ " : "  ✗ ").Append(name);
            if (!string.IsNullOrEmpty(detail)) sb.Append("（").Append(detail).Append('）');
            return ok ? 0 : 1;
        }

        /// <summary>自检用传输：输入批与请求经协议序列化，收集终局、hash 和本地表现命令。</summary>
        private class BatchRecordingTransport : IBattleTransport
        {
            public readonly List<InputBatchMessage> Batches = new List<InputBatchMessage>();
            public readonly List<Segment> Segments = new List<Segment>();
            public BattleOverMessage LastBattleOver { get; private set; }
            public HashReportMessage LastHashReport { get; private set; }
            public InputCommandMessage LastInputCommand { get; private set; }

            public void HostSend(BattleMessageType type, object message)
            {
                if (type == BattleMessageType.InputBatch && message is InputBatchMessage batch)
                {
                    var serializer = BattleJsonSerializer.Instance;
                    Batches.Add(serializer.Deserialize<InputBatchMessage>(serializer.Serialize(batch)));
                }
                else if (type == BattleMessageType.BattleOver && message is BattleOverMessage over)
                {
                    LastBattleOver = over;
                }
                else if (type == BattleMessageType.Segment && message is SegmentMessage segment)
                {
                    Segments.Add(segment.segment);
                }
            }

            public void ClientSend(BattleMessageType type, object message)
            {
                if (type == BattleMessageType.HashReport && message is HashReportMessage report)
                    LastHashReport = report;
                else if (type == BattleMessageType.InputCommand && message is InputCommandMessage input)
                {
                    var serializer = BattleJsonSerializer.Instance;
                    LastInputCommand = serializer.Deserialize<InputCommandMessage>(serializer.Serialize(input));
                }
            }
            public void RegisterHostHandler(Action<BattleMessageType, string, string> handler) { }
            public void RegisterClientHandler(Action<BattleMessageType, string> handler) { }

            public InputBatchMessage FindBatch(int tick)
            {
                foreach (var batch in Batches)
                    if (batch.tick == tick) return batch;
                return null;
            }

            public int CountBatches(int tick)
            {
                int count = 0;
                foreach (var batch in Batches)
                    if (batch.tick == tick) count++;
                return count;
            }
        }

        // ==================== 内部件 ====================

        /// <summary>回放收集传输：只收 Segment 消息（断言面），其余 Host 下行丢弃</summary>
        private class CollectingTransport : IBattleTransport
        {
            public readonly List<Segment> Segments = new List<Segment>();
            public BattleOverMessage BattleOver { get; private set; }

            public void HostSend(BattleMessageType type, object message)
            {
                if (type == BattleMessageType.Segment && message is SegmentMessage sm && sm.segment != null)
                    Segments.Add(sm.segment);
                else if (type == BattleMessageType.BattleOver && message is BattleOverMessage result)
                    BattleOver = result;
            }

            public void ClientSend(BattleMessageType type, object message) { }
            public void RegisterHostHandler(Action<BattleMessageType, string, string> handler) { }
            public void RegisterClientHandler(Action<BattleMessageType, string> handler) { }
        }

        private static void ReportResult(string summary, string fileName)
        {
            var pass = !summary.Contains("FAIL"); // v2 多断言面汇总：任一 FAIL 即整体 FAIL（PASS 字样不遮蔽）
            Debug.Log($"[ReplayRunner] {fileName} → {summary}");
            EditorUtility.DisplayDialog(pass ? "回放回归 PASS" : "回放回归 FAIL",
                $"{fileName}\n\n{summary}", "确定");
        }

        private static void ReportFail(string title, string message)
        {
            Debug.LogWarning($"[ReplayRunner] {title}：{message}");
            EditorUtility.DisplayDialog(title, message, "确定");
        }
    }
}
