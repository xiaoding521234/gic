using GIC.Data;
using System.Collections.Generic;
using UnityEngine;

namespace GIC.Battle
{
    public partial class BattlePlayer
    {
        private bool UsesDirectMovement(string unitId)
        {
            var sim = _tickSkillFlow?.Simulation;
            return sim != null && sim.DirectMovement.For(sim.GetUnit(unitId)) != null;
        }

        private bool UsesSweptMotion => _tickSkillFlow?.Simulation?.SweptMovementEnabled == true;

        private void UpdateMovementVisuals()
        {
            var flow = _tickSkillFlow;
            var sim = flow?.Simulation;
            if (sim == null || _board?.Map == null) return;
            if (sim.SweptMovementEnabled)
            {
                RenderSweptMotion(flow, sim);
                return;
            }
            if (!sim.DirectControlsEnabled) return;

            // Draw between confirmed states. Never extrapolate through a stop or a cast lock.
            float alpha = flow.Phase == BattlePhase.Selecting
                ? Mathf.Clamp01(flow.PresentationTick - flow.CurrentTick + 1) : 1f;
            foreach (var driver in sim.DirectMovement.Drivers)
            {
                if (!_views.TryGetValue(driver.UnitId, out var view) || view == null) continue;
                var pos = sim.GetPosCm(sim.GetUnit(driver.UnitId));
                float x = Mathf.Lerp(driver.PreviousCm.x, pos.x, alpha) / CellMetrics.CellSizeCm;
                float z = Mathf.Lerp(driver.PreviousCm.y, pos.y, alpha) / CellMetrics.CellSizeCm;
                if (flow.Phase != BattlePhase.Selecting || sim.IsCastLocked(driver.UnitId))
                {
                    x = pos.x / (float)CellMetrics.CellSizeCm;
                    z = pos.y / (float)CellMetrics.CellSizeCm;
                }
                view.ApplyPosition(_board.ContinuousCellToWorld(x, z));
                view.Cell = BattleCell.FromCm(pos.x, pos.y);
                bool moving = flow.Phase == BattlePhase.Selecting && driver.Moved && !sim.IsCastLocked(driver.UnitId);
                view.SetMoveAnimation(moving);
                if (moving && pos.x != driver.PreviousCm.x) view.SetFacing(pos.x < driver.PreviousCm.x);
            }
        }

        private void RenderSweptMotion(RTSFlowController flow, BattleSimState sim)
        {
            bool playing = flow.Phase == BattlePhase.Selecting && !flow.SelectTimerPaused;
            float alpha = playing ? Mathf.Clamp01(flow.PresentationTick - flow.CurrentTick + 1f) : 1f;
            foreach (var pair in _views)
            {
                var view = pair.Value;
                if (view == null || !sim.Units.TryGetValue(pair.Key, out var unit)) continue;
                var pos = sim.GetPosCm(unit);
                var trace = sim.MovementTraceOf(pair.Key);
                // An instantaneous relocation is not a walk: never interpolate an unverified chord to it.
                Vector2 draw = trace != null && trace.Points[trace.Points.Count - 1] == pos
                    ? (sim.CombatRevisionEnabled ? SampleTimedTrace(trace, alpha) : SampleMovementTrace(trace.Points, alpha))
                    : (Vector2)pos;
                var world = _board.ContinuousCellToWorld(draw.x / CellMetrics.CellSizeCm, draw.y / CellMetrics.CellSizeCm);
                bool stepping = sim.WaterCrossings.TryGetPresentation(pair.Key, out var crossing);
                if (stepping)
                {
                    float start = crossing.Horizontal ? crossing.Takeoff.x : crossing.Takeoff.y;
                    float end = crossing.Horizontal ? crossing.Landing.x : crossing.Landing.y;
                    float t = Mathf.InverseLerp(start, end, crossing.Horizontal ? draw.x : draw.y);
                    float takeoff = _board.GetVisualSurfaceHeightAtCm(crossing.Takeoff.x, crossing.Takeoff.y);
                    float landing = _board.GetVisualSurfaceHeightAtCm(crossing.Landing.x, crossing.Landing.y);
                    world.y = Mathf.Max(world.y, Mathf.Lerp(takeoff, landing, t) + 0.46f * t * (1f - t));
                }
                if (view.FormationAnchor != world) view.ApplyPosition(world);
                view.Cell = BattleCell.FromCm(pos.x, pos.y);
                bool walking = trace != null && trace.Walked && BattleSimState.CanAct(unit) && !sim.IsCastLocked(pair.Key);
                bool moving = playing && (stepping || walking);
                view.SetMoveAnimation(moving);
                if (moving && trace != null && trace.WalkX != 0) view.SetFacing(trace.WalkX < 0);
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
