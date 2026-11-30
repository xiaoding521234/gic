using GIC.Data;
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

        private void LateUpdate()
        {
            var flow = _tickSkillFlow;
            var sim = flow?.Simulation;
            if (sim == null || !sim.DirectControlsEnabled || _board?.Map == null) return;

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

        private void RegisterMoveVideo(UnitView view, SkillConfig.SkillData skill, float releaseRate)
        {
            var clip = skill?.当前动作片;
            if (clip == null) return;
            float calibratedSpeed = skill.动作片播放速度 > 0f ? skill.动作片播放速度 : 1f;
            view.SetMoveVideo(clip, _playbackSpeed * calibratedSpeed * releaseRate,
                skill.动作片缩放补偿, skill.动作片位置偏移, skill.当前动作片Alpha打包);
        }
    }
}
