using GIC.Data;
using UnityEngine;
using static GIC.Battle.AimIndicatorArt;

namespace GIC.Battle
{
    public partial class BattleHud
    {
        private const float AimLift = 0.035f;
        [SerializeField] private AimIndicatorStyle _aimStyleOverride;
        private AimIndicatorStyle.Settings _aimStyle;
        private AimIndicatorView _aimIndicator;
        private bool _aimIndicatorTried, _aimOverCancel;
        private SkillConfig.SkillData _aimPresentationSkill;
        private float _aimAuraRadius;
        private Color _aimTint = AimIndicatorStyle.Default.Neutral;
        private Vector3? _aimPresentationEnd;

        #region Aim Presentation

        private AimIndicatorStyle.Settings AimStyle => _aimStyle ??= AimIndicatorStyle.Resolve(_aimStyleOverride);

        private void PrepareAimPresentation(SkillConfig.SkillData skill)
        {
            var style = AimStyle;
            _aimPresentationSkill = _aimDef?.IsMove == false ? skill : null;
            _aimAuraRadius = 0f;
            _aimTint = _aimDef?.IsMove == true ? style.Move : style.Neutral;
            if (_aimPresentationSkill == null) return;

            var unit = _session?.Sim?.GetUnit(_selectedUnitId);
            var element = unit != null ? SkillHitResolver.SkillElementOf(unit, skill)
                : GetSelectedUnitData()?.selfElement ?? ElementType.Physical;
            var palette = ElementFactionConfig.Instance;
            if (palette != null && element != ElementType.Physical)
            {
                _aimTint = palette.GetElementColor(element);
                // Amber distinguishes a friendly Pyro preview from a hostile red warning.
                if (element == ElementType.Pyro) _aimTint = Color.Lerp(_aimTint, style.Hit, style.PyroGoldMix);
                _aimTint.a = 1f;
            }
            if (skill.IsSelfCast())
                _aimAuraRadius = SelfCastAuraRadiusOf(skill, VisibleSelectedState(_session?.Player?.LiveUnitSnapshot))
                    / (float)CellMetrics.CellSizeCm;
        }

        private void UpdateAimPresentation()
        {
            _aimPresentationEnd = null;
            var player = _session?.Player;
            if (_state != HudState.Aiming || _aimDef == null || _highlightRoot == null || _board?.Map == null
                || _aimOverCancel || player?.CurrentDimension != BattleDimension.MainWorld)
            {
                _aimIndicator?.Hide();
                return;
            }

            var caster = VisibleSelectedState(player.LiveUnitSnapshot);
            if (caster == null || FindVisibleCameraUnit(player, caster.unitId) == null)
            {
                _aimIndicator?.Hide();
                return;
            }

            bool move = _aimDef.IsMove;
            bool target = _aimPresentationSkill?.IsUnitTargeted() == true;
            if (_aimLinePreview == null && !move && !target && _aimAuraRadius <= 0f)
            {
                _aimIndicator?.Hide();
                return;
            }
            if (!_aimIndicatorTried)
            {
                _aimIndicatorTried = true;
                _aimIndicator = AimIndicatorView.Create(_highlightRoot, AimStyle);
            }

            float plane = _board.OverlayPlane + AimLift;
            var origin = AimWorldAtMm(AimOriginCm(caster) * 10, plane);
            if (_aimLinePreview != null) DrawLineAim(origin, plane);
            else
            {
                _aimIndicator?.ShowRange(origin, 0f, _aimTint);
                if (move) DrawMoveAim(origin, plane);
                else if (target) DrawTargetAim(caster, origin, plane);
                else DrawAuraAim(caster);
            }
            _aimIndicator?.UpdateEntrance(Time.unscaledTime);
        }

        private void DrawLineAim(Vector3 origin, float plane)
        {
            var aim = _aimLinePreview;
            var style = AimStyle;
            var trace = _aimLineTrace;
            if (aim.IsSector && ActiveLandingCm().HasValue && aim.SectorRim.Count > 0)
            {
                _aimIndicator?.ShowRange(origin, 0f, _aimTint);
                _aimIndicator?.ShowSector(AimWorldAtMm(trace.Start, plane), trace.Start, aim.SectorRim, _aimTint);
                _aimIndicator?.HideSeal();
                if (trace.End != trace.Start) _aimPresentationEnd = AimWorldAtMm(trace.End, plane);
                return;
            }
            _aimIndicator?.ShowRange(origin, aim.RangeCm / (float)CellMetrics.CellSizeCm, _aimTint);
            if (!ActiveLandingCm().HasValue || trace.End == trace.Start)
            {
                _aimIndicator?.HidePath();
                _aimIndicator?.HideSeal();
                return;
            }

            var start = AimWorldAtMm(trace.Start, plane);
            var end = AimWorldAtMm(trace.End, plane);
            var delta = end - start;
            float reach = delta.magnitude;
            bool contact = !aim.IsLineBurst && trace.HasContact;
            var impact = contact ? AimWorldAtMm(trace.Impact, plane) : end;
            float active = contact ? Vector3.Dot(impact - start, delta.normalized) : reach;
            int halfWidth = aim.LineWidthMm / 2;
            var kind = !aim.IsLineBurst ? PathKind.Projectile : halfWidth > 0 ? PathKind.BurstArea : PathKind.BurstAxis;
            _aimIndicator?.ShowPath(start, end, active,
                halfWidth > 0 ? halfWidth * (2f / TickSkillGeometry.CellMm) : style.DirectionGlyphWidth, _aimTint, kind);
            _aimPresentationEnd = end; // Frame the map-clipped endpoint, not the nominal range.
            if (contact)
            {
                float radius = aim.SplashMm > 0 ? aim.SplashMm / (float)TickSkillGeometry.CellMm : style.ContactMarkerRadius;
                DrawAimSeal(impact, radius, style.Hit, aim.SplashMm > 0 ? SealKind.Splash : SealKind.Contact);
            }
            else _aimIndicator?.HideSeal();
        }

        private void DrawMoveAim(Vector3 origin, float plane)
        {
            var landing = ActiveLandingCm();
            if (!landing.HasValue)
            {
                _aimIndicator?.HidePath();
                _aimIndicator?.HideSeal();
                return;
            }
            var end = AimWorldAtMm(landing.Value * 10, plane);
            float distance = (end - origin).magnitude;
            if (distance < 0.05f)
            {
                _aimIndicator?.HidePath();
                _aimIndicator?.HideSeal();
                return;
            }
            var style = AimStyle;
            _aimIndicator?.ShowPath(origin, end, distance, 0f, style.Move, PathKind.Move);
            DrawAimSeal(end, style.MoveMarkerRadius, style.Move, SealKind.Destination);
        }

        private void DrawAuraAim(UnitState caster)
        {
            _aimIndicator?.HidePath();
            var sim = _session.Sim;
            var live = caster.playerId == _myPlayerId ? sim?.GetUnit(caster.unitId) : null;
            // Aura checks use chunk centers, not the moving unit's sub-cell pose.
            var cell = live != null ? sim.GetPosition(live) : caster.position;
            DrawAimSeal(_board.CellToWorld(cell), _aimAuraRadius, _aimTint, SealKind.Aura);
        }

        private void DrawTargetAim(UnitState caster, Vector3 origin, float plane)
        {
            var player = _session.Player;
            var view = FindVisibleCameraUnit(player, _pendingTargetUnitId);
            var sim = _session.Sim;
            var unit = view != null ? sim?.GetUnit(view.UnitId) : null;
            if (unit != null && _aimPresentationSkill.AllowsUnitTarget((TeamType)caster.team, view.OwnerTeam,
                    unit.GetUnitComponent<UnitStatus>()?.IsDead == true, !unit.IsSoul && unit.Dimension == BattleDimension.MainWorld))
            {
                var point = sim.GetPosCm(unit);
                if (AimMap.GetTerrainAtCm(point.x, point.y) != TileType.None
                    && player.Fog?.IsUnitVisibleAt(view.OwnerTeam, view.UnitId, sim.GetPosition(unit)) != false)
                {
                    var end = AimWorldAtMm(point * 10, plane);
                    var style = AimStyle;
                    _aimIndicator?.ShowPath(origin, end, (end - origin).magnitude, 0f, _aimTint, PathKind.Tether);
                    DrawAimSeal(end, BattleMetrics.CylinderDiameterOf(unit) * 0.5f + style.LockMarkerPadding,
                        style.Hit, SealKind.Lock);
                    return;
                }
            }
            _aimIndicator?.HidePath();
            _aimIndicator?.HideSeal();
        }

        private Vector3 AimWorldAtMm(Vector2Int point, float plane)
        {
            var world = _board.FlatCellToWorld(point.x / (float)TickSkillGeometry.CellMm, point.y / (float)TickSkillGeometry.CellMm);
            world.y = plane;
            return world;
        }

        private void DrawAimSeal(Vector3 center, float radius, Color tint, SealKind kind)
        {
            if (_aimIndicator == null) return;
            center.y = _board.GetFootprintHeight(center.x, center.z, radius) + AimLift;
            _aimIndicator.ShowSeal(center, radius, tint, kind);
        }

        #endregion
    }
}
