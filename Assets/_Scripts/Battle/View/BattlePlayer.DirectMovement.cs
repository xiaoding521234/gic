using GIC.Data;
using System.Collections.Generic;
using UnityEngine;

namespace GIC.Battle
{
    public partial class BattlePlayer
    {
        private void UpdateMovementVisuals()
        {
            var flow = _tickSkillFlow;
            var sim = flow?.Simulation;
            if (sim == null || _board?.Map == null) return;

            bool playing = flow.Phase == BattlePhase.Selecting;
            // 暂停时累加器停在原处；切换暂停不能先跳到终点、恢复时再退回插值的中段。
            float alpha = playing ? Mathf.Clamp01(flow.PresentationTick - flow.CurrentTick + 1f) : 1f;
            foreach (var pair in _views)
            {
                var view = pair.Value;
                var unit = sim.GetUnit(pair.Key);
                if (view == null || unit == null) continue;
                var pos = sim.GetPosCm(unit);
                var trace = sim.SweptMovementEnabled ? sim.MovementTraceOf(pair.Key) : null;
                var driver = !sim.SweptMovementEnabled && sim.DirectControlsEnabled ? sim.DirectMovement.For(unit) : null;
                bool traceMatches = trace != null && trace.Points[trace.Points.Count - 1] == pos;
                bool canWalk = playing && BattleSimState.CanAct(unit) && !sim.IsCastLocked(pair.Key);
                Vector2 draw = pos;
                int walkX = 0;
                bool walking = false;
                if (traceMatches)
                {
                    draw = sim.CombatRevisionEnabled ? SampleTimedTrace(trace, alpha) : SampleMovementTrace(trace.Points, alpha);
                    walkX = trace.WalkX;
                    walking = trace.Walked;
                }
                else if (driver != null && driver.Moved && canWalk)
                {
                    draw = Vector2.Lerp(driver.PreviousCm, pos, alpha);
                    walkX = pos.x - driver.PreviousCm.x;
                    walking = true;
                }

                view.ApplyPosition(UnitCmToWorld(draw.x, draw.y), onlyIfChanged: true);
                view.Cell = BattleCell.FromCm(pos.x, pos.y);
                bool moving = playing && (sim.WaterCrossings.TryGetPresentation(pair.Key, out _) || (walking && canWalk));
                view.SetMoveAnimation(moving);
                if (moving && walkX != 0) view.SetFacing(walkX < 0);
            }
        }

        private static Vector2 SampleTimedTrace(BattleSimState.MovementTrace trace, float alpha)
        {
            float at = alpha * TickSkillGeometry.Fraction;
            int start = 0;
            for (int i = 1; i < trace.Points.Count; i++)
            {
                int end = trace.FractionAt(i);
                if (at <= end && end > start) return Vector2.Lerp(trace.Points[i - 1], trace.Points[i], (at - start) / (end - start));
                start = end;
            }
            return trace.Points[trace.Points.Count - 1];
        }

        // Sample by distance, but retain the real corners between walk, slide, and push segments.
        internal static Vector2 SampleMovementTrace(IReadOnlyList<Vector2Int> points, float alpha)
        {
            if (alpha <= 0f) return points[0];
            if (alpha >= 1f) return points[points.Count - 1];
            float distance = 0f;
            for (int i = 1; i < points.Count; i++) distance += Vector2.Distance(points[i - 1], points[i]);
            distance *= alpha;
            for (int i = 1; i < points.Count; i++)
            {
                float length = Vector2.Distance(points[i - 1], points[i]);
                if (length > 0f && distance <= length) return Vector2.Lerp(points[i - 1], points[i], distance / length);
                distance -= length;
            }
            return points[points.Count - 1];
        }

        private void RegisterMoveVideo(UnitView view, SkillConfig.SkillData skill, float releaseRate)
        {
            if (skill == null) { view.SetMoveVideo(null, 1f, 1f, Vector2.zero); return; }
            float calibratedSpeed = skill.动作片播放速度 > 0f ? skill.动作片播放速度 : 1f;
            view.SetMoveVideo(skill.当前动作片, _playbackSpeed * calibratedSpeed * releaseRate,
                skill.动作片缩放补偿, skill.动作片位置偏移, skill.当前动作片Alpha打包);
        }
    }
}
