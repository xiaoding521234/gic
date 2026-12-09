using System;
using System.Collections.Generic;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    // 失去支撑与窄水跨步是两件事：撤离是校正，不是走过水面的一条运动轨迹。
    internal sealed class BattleTerrainRecovery
    {
        private readonly struct Retreat
        {
            internal readonly Vector2Int Bank, Forward;
            internal Retreat(Vector2Int bank, Vector2Int forward) { Bank = bank; Forward = forward; }
        }

        private readonly SortedDictionary<string, Vector2Int> _lastBank = new(StringComparer.Ordinal);
        private readonly SortedDictionary<string, Retreat> _waiting = new(StringComparer.Ordinal);
        private readonly HashSet<string> _relocated = new(StringComparer.Ordinal);
        private int _revision = -1;

        private static string Id(Unit unit) => unit.GetUnitComponent<UnitIdentity>()?.UnitID;
        private static bool CanRecover(Unit unit) => unit != null && unit.Dimension == BattleDimension.MainWorld
            && !MovementCollision.IsFixed(unit) && MovementCollision.MoveTypeOf(unit) == ForceType.Walk;

        internal void Forget(string id)
        {
            _lastBank.Remove(id);
            _waiting.Remove(id);
            _relocated.Remove(id);
        }

        internal bool UsedTick(string id) => _relocated.Contains(id);

        internal void NoteMovement(BattleMapData map, Unit unit, Vector2Int from, Vector2Int to)
        {
            if (from == to || !CanRecover(unit)) return;
            string id = Id(unit);
            if (id == null) return;
            int radius = RTSMovementSystem.RadiusCmOf(unit);
            var support = Support(map, to, radius);
            if (support == BattleTerrainRules.Placement.Allowed)
            {
                _lastBank.Remove(id);
                _waiting.Remove(id);
            }
            else if (!_lastBank.ContainsKey(id) && (support == BattleTerrainRules.Placement.Unstable
                || support == BattleTerrainRules.Placement.Unsupported) && Stable(map, from, radius))
                _lastBank[id] = from;
        }

        internal void Advance(BattleSimState sim)
        {
            _relocated.Clear();
            bool terrainChanged = _revision != sim.Map.TerrainRevision;
            _revision = sim.Map.TerrainRevision;
            if (!terrainChanged && (_waiting.Count == 0 || sim.CurrentTick % 4 != 0)) return;

            foreach (var pair in sim.SortedUnits())
            {
                var unit = pair.Value;
                if (!CanRecover(unit) || sim.WaterCrossings.IsCrossing(unit)) continue;
                var from = sim.GetPosCm(unit);
                int radius = RTSMovementSystem.RadiusCmOf(unit);
                var support = Support(sim.Map, from, radius);
                if (support is BattleTerrainRules.Placement.Allowed or BattleTerrainRules.Placement.Unstable)
                {
                    if (support == BattleTerrainRules.Placement.Allowed) _lastBank.Remove(pair.Key);
                    _waiting.Remove(pair.Key);
                    continue;
                }
                if (!_waiting.TryGetValue(pair.Key, out var retreat))
                    retreat = _lastBank.TryGetValue(pair.Key, out var last)
                        ? new Retreat(last, from - last) : new Retreat(from, Vector2Int.zero);
                Recover(sim, unit, from, retreat, radius);
            }
        }

        internal void ReturnToTakeoff(BattleSimState sim, Unit unit, BattleTerrainRules.Crossing route)
        {
            var from = sim.GetPosCm(unit);
            int radius = RTSMovementSystem.RadiusCmOf(unit);
            if (Available(sim, unit, route.Takeoff, radius, stable: false))
                Relocate(sim, unit, route.Takeoff);
            else
            {
                var forward = route.Landing - route.Takeoff;
                // 出发点也是临时冰时，优先回到进入冰层前记录的原岸。
                var bank = _lastBank.TryGetValue(Id(unit), out var last)
                    && Dot(last - route.Takeoff, forward) <= 0 ? last : route.Takeoff;
                Recover(sim, unit, from, new Retreat(bank, forward), radius);
            }
        }

        private void Recover(BattleSimState sim, Unit unit, Vector2Int from, Retreat retreat, int radius)
        {
            var bank = retreat.Bank;
            if (Available(sim, unit, bank, radius)) { Relocate(sim, unit, bank); return; }

            // 小范围找同侧退路；只在原岸附近搜，不从目前位置沿最短距离送往对岸。
            int spacing = sim.Map.TerrainSizeCm, range = radius + 2 * spacing;
            var cell = sim.Map.TerrainCellAtCm(bank.x, bank.y);
            int rings = (range + spacing - 1) / spacing;
            long best = (long)range * range + 1;
            var result = from;
            for (int z = cell.y - rings; z <= cell.y + rings; z++)
            for (int x = cell.x - rings; x <= cell.x + rings; x++)
            {
                Consider(new Vector2Int(sim.Map.TerrainCenterCm(x), sim.Map.TerrainCenterCm(z)));
                Consider(new Vector2Int(x * spacing, z * spacing));
            }
            if (result != from) Relocate(sim, unit, result);
            else _waiting[Id(unit)] = retreat;

            void Consider(Vector2Int point)
            {
                var delta = point - bank;
                long distance = Dot(delta, delta);
                if (distance >= best || point == from || Dot(delta, retreat.Forward) > 0
                    || !Available(sim, unit, point, radius)
                    || !sim.CanSweepFog(unit, bank, point, radius)
                    || !BattleTerrainRules.ClearSweep(sim.Map, ForceType.Walk, bank, point, radius, evacuating: true)) return;
                result = point;
                best = distance;
            }
        }

        private void Relocate(BattleSimState sim, Unit unit, Vector2Int to)
        {
            string id = Id(unit);
            _waiting.Remove(id);
            _relocated.Add(id);
            sim.SetPosCm(unit, to.x, to.y);
        }

        private static bool Available(BattleSimState sim, Unit unit, Vector2Int point, int radius, bool stable = true)
        {
            if (!sim.CanSweepFog(unit, point, point, radius)
                || BattleTerrainRules.CheckFootprint(sim.Map, point, radius, ForceType.Walk, stable)
                != BattleTerrainRules.Placement.Allowed
                || sim.WaterCrossings.Occupies(point, radius, ForceType.Walk, ignored: unit)) return false;
            foreach (var pair in sim.SortedUnits())
            {
                var other = pair.Value;
                if (other != null && other != unit && MovementCollision.IsOnPlane(other, ForceType.Walk)
                    && MovementCollision.Overlaps(point, sim.GetPosCm(other), radius + RTSMovementSystem.RadiusCmOf(other))) return false;
            }
            return true;
        }

        private static BattleTerrainRules.Placement Support(BattleMapData map, Vector2Int point, int radius)
            => BattleTerrainRules.CheckFootprint(map, point, radius, ForceType.Walk, requireStable: true);

        private static bool Stable(BattleMapData map, Vector2Int point, int radius)
            => Support(map, point, radius) == BattleTerrainRules.Placement.Allowed;

        private static long Dot(Vector2Int a, Vector2Int b) => (long)a.x * b.x + (long)a.y * b.y;

        internal int FoldHash(int hash)
        {
            hash = hash * 31 + _lastBank.Count;
            foreach (var pair in _lastBank) hash = PointHash(IdHash(hash, pair.Key), pair.Value);
            hash = hash * 31 + _waiting.Count;
            foreach (var pair in _waiting) hash = PointHash(PointHash(IdHash(hash, pair.Key), pair.Value.Bank), pair.Value.Forward);
            return hash;
        }

        private static int PointHash(int hash, Vector2Int point) => (hash * 31 + point.x) * 31 + point.y;

        private static int IdHash(int hash, string id)
        {
            foreach (char c in id) hash = hash * 31 + c;
            return hash;
        }
    }
}
