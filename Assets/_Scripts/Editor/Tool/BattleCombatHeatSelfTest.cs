using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using GIC.Battle;

namespace GIC.Editor
{
    /// <summary>
    /// 激斗值追踪与战斗音乐阈值状态机自检（编辑器域，纯逻辑无 Play）。
    /// 覆盖：己方/交战方范围（第三方交战不计）、星级贡献、协议核心 +10、
    /// 5 秒战斗状态刷新、3 星及以上角色倒下 +10/5 秒、10 秒脱战宽限、宽限内续战不退出、超时退出、死亡不贡献。
    /// </summary>
    public static class BattleCombatHeatSelfTest
    {
        [MenuItem("Tools/TG/激斗值自检")]
        public static void MenuRun()
        {
            var summary = Run();
            Debug.Log(summary);
            EditorUtility.DisplayDialog("激斗值自检", summary, "确定");
        }

        public static string Run()
        {
            var sb = new StringBuilder();
            int failed = 0;
            void Check(string name, bool ok, string detail = null)
            {
                sb.Append('\n').Append(ok ? "  ✓ " : "  ✗ ").Append(name);
                if (!string.IsNullOrEmpty(detail)) sb.Append('（').Append(detail).Append('）');
                if (!ok) failed++;
            }

            var units = new Dictionary<string, (int heat, int team, bool alive)>();
            bool Probe(string id, out int heat, out int team, out bool alive)
            {
                heat = 0;
                team = 0;
                alive = false;
                if (string.IsNullOrEmpty(id) || !units.TryGetValue(id, out var u)) return false;
                heat = u.heat;
                team = u.team;
                alive = u.alive;
                return true;
            }
            void Add(string id, int heat, int team) => units[id] = (heat, team, true);

            Add("A3", 3, 0);
            Add("A4", 3, 0);
            Add("A1", 1, 0);
            Add("ACore", BattleCombatHeat.CoreCombatHeat, 0);
            Add("B3", 3, 1);
            Add("B4", 3, 1);
            Add("B1", 1, 1);
            Add("BCore", BattleCombatHeat.CoreCombatHeat, 1);
            Add("C3", 3, 2);
            Add("D3", 3, 3);

            var heat = new BattleCombatHeat(0, Probe);
            float t = 0f;

            Check("初始无激斗值", heat.Heat == 0 && !heat.InBattleMusic);

            heat.NotifyDamage("A1", "A3", t); // 同队无效
            heat.Update(t);
            Check("同队伤害不计入", heat.Heat == 0, $"heat={heat.Heat}");

            heat.NotifyDamage("C3", "D3", t); // 与己方无关的第三方交战
            heat.Update(t);
            Check("未参与己方的第三方交战不计入", heat.Heat == 0, $"heat={heat.Heat}");

            heat.NotifyDamage("A1", "B1", t); // 1★ + 1★
            heat.Update(t);
            Check("1~2★单位各贡献1（己方+交战方）", heat.Heat == 2 && !heat.InBattleMusic, $"heat={heat.Heat}");

            heat.Reset();
            t = 0f;
            heat.NotifyDamage("A3", "B3", t); // 3★ + 3★
            heat.Update(t);
            Check("3~5★单位各贡献3", heat.Heat == 6, $"heat={heat.Heat}");
            heat.Update(t + 4f);
            Check("战斗状态4秒内仍有效", heat.Heat == 6, $"heat={heat.Heat}");
            heat.NotifyDamage("A3", "B3", t + 4f); // 重置到 t+9
            heat.Update(t + 5.5f);
            Check("再次伤害刷新5秒战斗状态", heat.Heat == 6, $"heat={heat.Heat}");
            heat.Update(t + 9.1f);
            Check("5秒后状态到期", heat.Heat == 0, $"heat={heat.Heat}");

            // 范围隔离：己方(A)与B交战时，B与C的战斗不进入己方激斗值（C 不计）
            heat.Reset();
            t = 0f;
            heat.NotifyDamage("A3", "B3", t);
            heat.NotifyDamage("B3", "C3", t);
            heat.Update(t);
            Check("他方之间的交战不混入己方激斗值", heat.Heat == 6, $"heat={heat.Heat}");

            // 同一份战况：A 与 B 各自计算都受影响，未参与的 C 不受影响
            var heatB = new BattleCombatHeat(1, Probe);
            var heatC = new BattleCombatHeat(2, Probe);
            heatB.NotifyDamage("A3", "B3", t);
            heatB.Update(t);
            heatC.NotifyDamage("A3", "B3", t);
            heatC.Update(t);
            Check("交战双方各自计算（他=6）", heatB.Heat == 6, $"heatB={heatB.Heat}");
            Check("未参与的第三方音乐不受影响（C=0）", heatC.Heat == 0 && !heatC.InBattleMusic, $"heatC={heatC.Heat}");

            // 协议核心：战斗状态固定 +10（而非 3）
            heat.Reset();
            t = 0f;
            heat.NotifyDamage("B3", "ACore", t);
            heat.Update(t);
            Check("协议核心战斗状态贡献10", heat.Heat == 13 && heat.InBattleMusic, $"heat={heat.Heat}");
            heat.Update(t + 5.1f);
            Check("协议核心战斗状态5秒后失效", heat.Heat == 0, $"heat={heat.Heat}");

            // 3 星及以上角色倒下：激斗值 +10 持续 5 秒
            heat.Reset();
            t = 0f;
            heat.NotifyDamage("A3", "B3", t);
            heat.Update(t);
            heat.NotifyCharacterFell("B3", 1, true, t + 1f);
            heat.Update(t + 1f);
            Check("3星以上角色倒下激斗值+10", heat.Heat == 16 && heat.InBattleMusic, $"heat={heat.Heat}");
            heat.Update(t + 5.5f);
            Check("战斗状态到期后倒下加成仍+10（持续5秒）", heat.Heat == 10 && heat.InBattleMusic, $"heat={heat.Heat}");
            heat.Update(t + 6.1f);
            Check("倒下加成5秒后结束", heat.Heat == 0, $"heat={heat.Heat}");

            // 对手端：A-B 交战时 A 的 3★ 角色倒下，B 端同样 +10；未参与的 C 端不受影响
            heatB.Reset();
            heatB.NotifyDamage("A3", "B3", 0f);
            heatB.NotifyCharacterFell("A3", 0, true, 0f);
            heatB.Update(0f);
            Check("交战对手同样获得倒下加成", heatB.Heat == 16, $"heatB={heatB.Heat}");
            heatC.Reset();
            heatC.NotifyCharacterFell("A3", 0, true, 0f);
            heatC.Update(0f);
            Check("他方角色倒下不影响未参与的第三方", heatC.Heat == 0, $"heatC={heatC.Heat}");

            heat.Reset();
            t = 0f;
            heat.NotifyCharacterFell("D3", 3, true, t);
            heat.Update(t);
            Check("无关第三方角色倒下不计入", heat.Heat == 0, $"heat={heat.Heat}");
            heat.NotifyCharacterFell("A3", 0, true, t);
            heat.Update(t);
            Check("己方3星以上角色倒下直接+10", heat.Heat == 10 && heat.InBattleMusic, $"heat={heat.Heat}");
            heat.NotifyCharacterFell("A1", 0, false, t);
            heat.Update(t);
            Check("1~2星角色倒下不触发加成", heat.Heat == 10, $"heat={heat.Heat}");
            heat.Reset();
            heat.NotifyCharacterFell("A3", 0, true, t);
            heat.NotifyCharacterFell("A3", 0, true, t);
            heat.Update(t);
            Check("多次倒下加成叠加", heat.Heat == 20, $"heat={heat.Heat}");
            heat.Update(t + 5.1f);
            Check("叠加加成同时到期", heat.Heat == 0, $"heat={heat.Heat}");

            // 阈值+宽限：12 达标→脱战→宽限内续战不退出→再脱战→10 秒超时退出
            heat.Reset();
            t = 0f;
            heat.NotifyDamage("A3", "B3", t);
            heat.NotifyDamage("A4", "B4", t);
            heat.Update(t);
            Check("激斗值达到10进入战斗音乐", heat.Heat == 12 && heat.InBattleMusic, $"heat={heat.Heat}");
            heat.Update(t + 5.5f);
            Check("脱战低于10保持战斗音乐（宽限中）", heat.Heat == 0 && heat.InBattleMusic, $"heat={heat.Heat}");
            heat.NotifyDamage("A3", "B3", t + 8f);
            heat.NotifyDamage("A4", "B4", t + 8f);
            heat.Update(t + 8f);
            Check("宽限期内回到10保持战斗音乐且取消宽限",
                heat.Heat == 12 && heat.InBattleMusic && heat.LeaveDeadline < 0f,
                $"heat={heat.Heat} deadline={heat.LeaveDeadline}");
            heat.Update(t + 13.5f); // 8+5=13 到期
            Check("再次脱战重新进入宽限", heat.Heat == 0 && heat.InBattleMusic, $"heat={heat.Heat}");
            heat.Update(t + 23.4f); // 宽限至 23.5
            Check("脱战未满10秒仍在战斗音乐", heat.InBattleMusic);
            heat.Update(t + 23.6f);
            Check("脱战超过10秒退出战斗音乐", !heat.InBattleMusic);
            heat.Update(t + 24f);
            Check("退出后不自动恢复战斗音乐", !heat.InBattleMusic);

            // 死亡单位立即不再贡献激斗值
            heat.Reset();
            t = 0f;
            heat.NotifyDamage("A3", "B3", t);
            heat.NotifyDamage("A4", "B4", t);
            heat.Update(t);
            Check("死亡前激斗值12", heat.Heat == 12, $"heat={heat.Heat}");
            units["A3"] = (3, 0, false);
            heat.Update(t);
            Check("死亡单位不再贡献激斗值", heat.Heat == 9, $"heat={heat.Heat}");
            heat.Update(t + 5.1f);
            Check("死亡后低于阈值仍保留战斗音乐宽限", heat.Heat == 0 && heat.InBattleMusic);
            units["A3"] = (3, 0, true);

            sb.Insert(0, failed == 0 ? "[激斗值自检] PASS" : $"[激斗值自检] FAIL {failed} 项");
            return sb.ToString();
        }
    }
}
