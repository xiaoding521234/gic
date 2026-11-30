using System.Collections.Generic;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    /// <summary>Stationary forecast of the first judgment clip. The caller supplies only observable enemy bodies.</summary>
    internal sealed class TickSkillPreview<T>
    {
        private readonly TickSkillGeometry.LineSpec _spec;
        private readonly List<(string Id, Vector2Int CenterMm, int RadiusMm, T Value)> _bodies
            = new List<(string, Vector2Int, int, T)>();

        internal int RangeCm => _spec.RangeCm;
        internal bool IsLineBurst => !_spec.IsProjectile;
        internal int SplashMm { get; }

        internal TickSkillPreview(SkillConfig.SkillData skill)
        {
            if (skill.GetInt(SkillParamKey.DamageCount, 1) <= 0) return;
            var clips = TickSkillGeometry.JudgmentClips(skill.timeline, out bool isBurst);
            if (clips.Count > 0) _spec = new TickSkillGeometry.LineSpec(clips[0], isBurst);
            SplashMm = TickSkillGeometry.SplashMmOf(skill);
        }

        internal void ClearBodies() => _bodies.Clear();

        internal void AddObservedBody(string id, Vector2Int centerCm, float diameter, T value)
            => _bodies.Add((id, centerCm * 10, TickSkillGeometry.RadiusMm(diameter), value));

        internal (Vector2Int Start, Vector2Int End, Vector2Int Impact, bool HasContact) Query(
            BattleMapData map, Vector2Int originCm, Vector2Int resolvedAim, List<T> hits)
        {
            hits.Clear();
            var start = originCm * 10;
            if (map == null || RangeCm <= 0) return (start, start, start, false);
            var line = new TickSkillGeometry.Line(map, start, resolvedAim, _spec);
            if (line.LengthMm == 0 || _bodies.Count == 0) return (start, line.End, line.End, false);
            if (IsLineBurst)
            {
                foreach (var body in _bodies)
                    if (line.TouchesCircle(body.CenterMm, body.RadiusMm)) hits.Add(body.Value);
                return (start, line.End, line.End, hits.Count > 0);
            }

            int first = -1, bestAge = line.LastFlightAge, bestFraction = int.MaxValue;
            for (int i = 0; i < _bodies.Count; i++)
            {
                var body = _bodies[i];
                if (!line.TryStationaryContact(body.CenterMm, body.RadiusMm, bestAge, out int age, out int fraction))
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
                    if (i != first && TickSkillGeometry.InSplash(impact, _bodies[i].CenterMm, SplashMm))
                        hits.Add(_bodies[i].Value);
            return (start, line.End, impact, true);
        }
    }
}
