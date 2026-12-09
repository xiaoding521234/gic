using System.Collections.Generic;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    public partial class BattlePlayer
    {
        private RTSFlowController _tickSkillFlow;
        internal BattleSimState FogSimulation => _tickSkillFlow?.Simulation;
        internal float FogVisualTick => Mathf.Max(0f, _tickSkillFlow?.PresentationTick ?? 0f);
        private const float MmPerCell = CellMetrics.CellSizeCm * 10f;

        private sealed class LiveArrow
        {
            public GameObject Visual;
            public Vector3 From, To, Offset;
            public float Speed, Age;
            public int LaunchTick;
        }

        private readonly Dictionary<int, LiveArrow> _liveArrows = new Dictionary<int, LiveArrow>();
        private readonly Dictionary<int, LineWarning> _lineWarnings = new Dictionary<int, LineWarning>();
        private readonly List<(GameObject Visual, int Frame)> _endingArrows = new List<(GameObject, int)>();

        private void PlayTickSkillEffect(BattleCommand command, int tick,
            Dictionary<string, Queue<ArrowRainVfxPlan.Cadence>> rainCues)
        {
            if (_board == null || _board.Map == null || _viewRoot == null) return;
            switch (command.metadata)
            {
                case BattleCommand.EffectKindTickProjectileLaunch:
                {
                    var from = BoardCmToWorld(command.originX, command.originZ);
                    var to = TickPointToWorld(new Vector2Int(command.hitX, command.hitY));
                    to.y = from.y;
                    float height = command.arrowHeightY > 0 ? command.arrowHeightY / 1000f : BattleMetrics.ArrowFlightHeight;
                    var offset = _views.TryGetValue(command.actorUnitId, out var caster) && caster != null
                        ? caster.ProjectileOriginWorld(height) - caster.transform.position : Vector3.up * height;
                    var visual = CreateProjectileVisual(from + offset, to + offset, ResolveArrowTint(command.reactionKind),
                        command.actorUnitId, (TeamType)command.visibilityScope, offset, anchorAtTip: true);
                    _liveArrows.Add(command.tickEffectId, new LiveArrow { Visual = visual, From = from, To = to,
                        Offset = visual.transform.position - from, Speed = command.speedCm / (float)CellMetrics.CellSizeCm,
                        LaunchTick = tick });
                    break;
                }
                case BattleCommand.EffectKindTickProjectileEnd:
                    if (_liveArrows.TryGetValue(command.tickEffectId, out var arrow))
                    {
                        _liveArrows.Remove(command.tickEffectId);
                        if (arrow.Visual == null) break;
                        var stop = TickPointToWorld(new Vector2Int(command.hitX, command.hitY));
                        stop.y = arrow.From.y;
                        arrow.Visual.transform.position = stop + arrow.Offset;
                        _endingArrows.Add((arrow.Visual, Time.frameCount)); // 实际停点保留一帧。
                    }
                    break;
                case BattleCommand.EffectKindTickLineWarning:
                    BeginLineWarning(command, tick, TakeRainCue(command, rainCues));
                    break;
                case BattleCommand.EffectKindTickCastCancel:
                    if (_liveArrows.Remove(command.tickEffectId, out var canceledArrow))
                        ReleaseProjectileVisual(canceledArrow.Visual);
                    if (_lineWarnings.Remove(command.tickEffectId, out var canceledWarning))
                    {
                        canceledWarning.Dispose();
                        CancelRainFlights(command.tickEffectId);
                        if (_lineWarnings.Count == 0) _warningCoverage.Clear();
                    }
                    break;
                case BattleCommand.EffectKindTickLineImpact:
                    if (!_lineWarnings.TryGetValue(command.tickEffectId, out var warning)) break;
                    bool finished = ConfirmRainImpact(warning.Rain, tick);
                    if (tick >= command.lastImpactTick && finished)
                    {
                        warning.Dispose();
                        _lineWarnings.Remove(command.tickEffectId);
                        if (_lineWarnings.Count == 0) _warningCoverage.Clear();
                    }
                    else
                    {
                        warning.LastImpactTick = tick;
                        warning.MeshDirty = true; // 落箭可能融冰，下一帧重取表面高度。
                    }
                    break;
            }
        }

        private Vector3 TickPointToWorld(Vector2Int mm) => _board.ContinuousCellToWorld(mm.x / MmPerCell, mm.y / MmPerCell);

        private bool IsAlliedTickEffect(TeamType team)
        {
            if (_fog != null && _fog.Active) return _fog.IsAlliedTeam(team);
            string me = _localPlayerIdResolver?.Invoke();
            return !string.IsNullOrEmpty(me) && _teamOfResolver?.Invoke(me) == team;
        }

        private bool ShowTickEffectInCell(BattleCell cell, bool allied)
            => allied || _fog == null || _fog.IsExplored(cell);

        private void UpdateTickSkillVisuals()
        {
            for (int i = _endingArrows.Count - 1; i >= 0; i--)
            {
                var ended = _endingArrows[i];
                if (Time.frameCount == ended.Frame) continue;
                ReleaseProjectileVisual(ended.Visual);
                _endingArrows.RemoveAt(i);
            }
            foreach (var arrow in _liveArrows.Values)
            {
                if (arrow.Visual == null) continue;
                arrow.Age = _tickSkillFlow != null
                    ? Mathf.Max(0f, _tickSkillFlow.PresentationTick - arrow.LaunchTick) * BattleMetrics.TickSeconds
                    : arrow.Age + Time.deltaTime * _playbackSpeed;
                arrow.Visual.transform.position = Vector3.MoveTowards(arrow.From, arrow.To, arrow.Speed * arrow.Age) + arrow.Offset;
            }
        }

        private void ClearTickSkillVisuals()
        {
            foreach (var arrow in _liveArrows.Values) ReleaseProjectileVisual(arrow.Visual);
            _liveArrows.Clear();
            foreach (var arrow in _endingArrows) ReleaseProjectileVisual(arrow.Visual);
            _endingArrows.Clear();
            foreach (var warning in _lineWarnings.Values) warning.Dispose();
            _lineWarnings.Clear();
            _warningCoverage.Clear();
            ClearArrowRain();
        }
    }
}
