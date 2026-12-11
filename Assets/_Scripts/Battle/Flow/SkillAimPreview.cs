using System.Collections.Generic;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    /// <summary>首段判定的静态预览。调用方只提供当前可见的敌方碰撞体。</summary>
    internal sealed class SkillAimPreview<T>
    {
        private readonly TickSkillGeometry.LineSpec _spec;
        private readonly bool _resolveOnTick;
        private readonly float _overrideDiameter;
        private readonly List<(string Id, Vector2Int CenterCm, float Diameter, T Value)> _bodies
            = new List<(string, Vector2Int, float, T)>();
        private readonly List<Vector2Int> _sectorRim = new List<Vector2Int>();

        internal int RangeCm => _spec.RangeCm;
        internal bool IsSector => _spec.IsSector;
        internal IReadOnlyList<Vector2Int> SectorRim => _sectorRim;
        internal bool IsLineBurst => !_spec.IsProjectile;
        internal int LineWidthMm => IsLineBurst ? _spec.DiameterMm : 0;
        internal int SplashMm { get; }
        internal int HitRadiusEstimateCm(float diameter)
            => Mathf.CeilToInt(ProjectileResolver.HitRadiusCm(_overrideDiameter, diameter));

        internal SkillAimPreview(SkillConfig.SkillData skill, bool tickSkillHitsEnabled)
        {
            _resolveOnTick = TickSkillGeometry.IsEnabled(tickSkillHitsEnabled, skill);
            if (skill.GetInt(SkillParamKey.DamageCount, 1) <= 0) return;
            var clips = TickSkillGeometry.JudgmentClips(skill.timeline, out bool isBurst);
            if (clips.Count > 0)
            {
                _spec = new TickSkillGeometry.LineSpec(clips[0], isBurst);
                _overrideDiameter = clips[0].hitDiameter;
            }
            else if (!_resolveOnTick)
                _spec = new TickSkillGeometry.LineSpec(null, skill.skillType == SkillType.Burst);
            SplashMm = TickSkillGeometry.SplashMmOf(skill);
        }

        internal void ClearBodies() => _bodies.Clear();

        internal void AddObservedBody(string id, Vector2Int centerCm, float diameter, T value)
            => _bodies.Add((id, centerCm, diameter, value));

        internal (Vector2Int Start, Vector2Int End, Vector2Int Impact, bool HasContact) Query(
            BattleMapData map, Vector2Int originCm, Vector2Int resolvedAim, List<T> hits, bool sampleSectorRim = false)
        {
            hits.Clear();
            var start = originCm * 10;
            if (map == null || RangeCm <= 0) return (start, start, start, false);
            if (IsSector)
            {
                var sector = new TickSkillGeometry.Sector(map, start, resolvedAim, RangeCm);
                foreach (var body in _bodies)
                    if (sector.HitsTarget(body.CenterCm * 10, TickSkillGeometry.RadiusMm(body.Diameter))) hits.Add(body.Value);
                if (sampleSectorRim) sector.SampleRim(_sectorRim);
                var end = sector.AxisEnd;
                return (start, end, end, hits.Count > 0);
            }
            if (!_resolveOnTick && !IsLineBurst)
                return QuerySnapshotProjectile(map, originCm, resolvedAim, hits);
            var line = new TickSkillGeometry.Line(map, start, resolvedAim, _spec);
            if (line.LengthMm == 0 || _bodies.Count == 0) return (start, line.End, line.End, false);
            if (IsLineBurst)
            {
                foreach (var body in _bodies)
                    if (line.HitsBurstTarget(body.CenterCm * 10, TickSkillGeometry.RadiusMm(body.Diameter))) hits.Add(body.Value);
                return (start, line.End, line.End, hits.Count > 0);
            }

            int first = -1, bestAge = line.LastFlightAge, bestFraction = int.MaxValue;
            for (int i = 0; i < _bodies.Count; i++)
            {
                var body = _bodies[i];
                if (!line.TryStationaryContact(body.CenterCm * 10, TickSkillGeometry.RadiusMm(body.Diameter), bestAge,
                    out int age, out int fraction))
                    continue;
                if (first >= 0 && age == bestAge
                    && !TickSkillGeometry.ContactPrecedes(fraction, body.Id, bestFraction, _bodies[first].Id))
                    continue;
                first = i;
                bestAge = age;
                bestFraction = fraction;
            }

            if (first < 0) return (start, line.End, line.End, false);
            var impact = line.StepAt(bestAge).PointAt(bestFraction);
            hits.Add(_bodies[first].Value);
            if (SplashMm > 0)
                for (int i = 0; i < _bodies.Count; i++)
                    if (i != first && TickSkillGeometry.InSplash(impact, _bodies[i].CenterCm * 10, SplashMm))
                        hits.Add(_bodies[i].Value);
            return (start, line.End, impact, true);
        }

        private (Vector2Int Start, Vector2Int End, Vector2Int Impact, bool HasContact) QuerySnapshotProjectile(
            BattleMapData map, Vector2Int originCm, Vector2Int aim, List<T> hits)
        {
            var line = new ProjectileResolver.FlightLine(map, originCm, aim, RangeCm, _spec.SpeedCm);
            int first = -1;
            float bestAge = float.MaxValue;
            for (int i = 0; i < _bodies.Count; i++)
            {
                var body = _bodies[i];
                float age = line.StationaryContact(new Vector2(body.CenterCm.x, body.CenterCm.y),
                    ProjectileResolver.HitRadiusCm(_overrideDiameter, body.Diameter));
                if (age < bestAge || (first >= 0 && age == bestAge && string.CompareOrdinal(body.Id, _bodies[first].Id) < 0))
                {
                    first = i;
                    bestAge = age;
                }
            }
            if (first < 0) return (line.StartMm, line.EndMm, line.EndMm, false);
            var impact = line.PointAt(bestAge);
            hits.Add(_bodies[first].Value);
            if (SplashMm > 0)
            {
                for (int i = 0; i < _bodies.Count; i++)
                {
                    var center = _bodies[i].CenterCm;
                    if (i != first && ProjectileResolver.InSplash(impact, new Vector2(center.x, center.y), SplashMm / 10))
                        hits.Add(_bodies[i].Value);
                }
            }
            return (line.StartMm, line.EndMm, ProjectileResolver.ToMm(impact), true);
        }
    }
}
