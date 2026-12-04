using System;
using System.Collections.Generic;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    // 跨步锁定两岸，不能在水面上停步或转身。
    internal sealed class BattleWaterCrossings
    {
        private sealed class Stride
        {
            internal Unit Unit;
            internal BattleTerrainRules.Crossing Route;
            internal int Radius, Speed, Remainder;
            internal Vector2Int Position;
        }

        private readonly SortedDictionary<string, Stride> _active = new(StringComparer.Ordinal);
        private readonly List<string> _completed = new();
        private readonly Dictionary<string, BattleTerrainRules.Crossing> _presented = new(StringComparer.Ordinal);

        private static string Id(Unit unit) => unit.GetUnitComponent<UnitIdentity>().UnitID;

        internal bool IsCrossing(Unit unit) => unit != null && _active.Count != 0 && IsCrossing(Id(unit));

        internal bool IsCrossing(string id) => id != null && _active.ContainsKey(id);

        internal void Forget(string id) { _active.Remove(id); _presented.Remove(id); }

        internal bool UsesMovementBudget(string id) => id != null && (_active.ContainsKey(id) || _presented.ContainsKey(id));

        internal bool TryBegin(BattleSimState sim, Unit unit, Vector2Int pos, Vector2Int heading, int radius,
            bool pathing, int budget, out Vector2Int next)
        {
            next = pos;
            if (!BattleTerrainRules.TryCrossing(sim.Map, pos, heading.x, heading.y, radius, radius, out var route)
                || route.Takeoff != pos) return false;
            if (pathing)
            {
                var delta = route.Landing - pos;
                if (Math.Abs(heading.x) + Math.Abs(heading.y) < Math.Abs(delta.x) + Math.Abs(delta.y)) return false;
            }
            int speed = unit.GetUnitComponent<UnitStats>()?.MoveSpeed ?? BattleMetrics.DefaultMoveSpeedCm;
            if (speed <= 0 || MovementCollision.FindContact(sim, unit, ForceType.Walk, radius, pos, route.Landing,
                out _, crossing: route) != MovementCollision.Obstacle.None) return false;
            var stride = new Stride { Unit = unit, Route = route, Radius = radius, Speed = speed, Position = pos };
            string id = Id(unit);
            next = PositionAfter(route, pos, budget);
            ApplyStep(sim, id, stride, next);
            if (next != route.Landing) _active.Add(id, stride);
            return true;
        }

        internal bool Blocks(Unit unit, ForceType force, Vector2Int from, Vector2Int to, int radius)
        {
            if (force == ForceType.Fly) return false;
            foreach (var pair in _active)
            {
                var stride = pair.Value;
                if (stride.Unit == unit) continue;
                int touch = radius + stride.Radius;
                if (!MovementCollision.CircleAllows(from, to, stride.Route.Landing, touch)
                    || !MovementCollision.CircleAllows(from, to, stride.Route.Takeoff, touch)) return true;
            }
            return false;
        }

        internal bool Occupies(Vector2Int point, int radius, ForceType plane, Func<Unit, bool> visible = null, Unit ignored = null)
        {
            if (plane == ForceType.Fly) return false;
            foreach (var pair in _active)
            {
                var stride = pair.Value;
                if (stride.Unit == ignored || (visible != null && !visible(stride.Unit))) continue;
                int touch = radius + stride.Radius;
                if (MovementCollision.Overlaps(stride.Route.Takeoff, point, touch)
                    || !MovementCollision.CircleAllows(stride.Route.Takeoff, stride.Route.Landing, point, touch)) return true;
            }
            return false;
        }

        internal void Advance(BattleSimState sim)
        {
            _presented.Clear();
            _completed.Clear();
            foreach (var pair in _active)
            {
                var id = pair.Key;
                var stride = pair.Value;
                var unit = stride.Unit;
                var from = sim.GetPosCm(unit);
                var route = stride.Route;
                if (sim.GetUnit(id) != unit || BattleSimState.IsDead(unit) || from != stride.Position)
                {
                    _completed.Add(id);
                    continue;
                }

                // 松手、切人或收到新指令时仍要走完已确认的跨步。
                stride.Remainder += stride.Speed;
                int budget = stride.Remainder / BattleMetrics.TicksPerSecond;
                stride.Remainder %= BattleMetrics.TicksPerSecond;
                var to = PositionAfter(route, from, budget);
                if (BattleTerrainRules.CheckFootprint(sim.Map, route.Landing, stride.Radius, ForceType.Walk)
                        != BattleTerrainRules.Placement.Allowed
                    || BattleTerrainRules.CheckFootprint(sim.Map, route.Takeoff, stride.Radius, ForceType.Walk)
                        != BattleTerrainRules.Placement.Allowed
                    || MovementCollision.FindContact(sim, unit, ForceType.Walk, stride.Radius, from, to,
                        out _, crossing: route) != MovementCollision.Obstacle.None)
                {
                    sim.TerrainRecovery.ReturnToTakeoff(sim, unit, route);
                    _completed.Add(id);
                    continue;
                }
                ApplyStep(sim, id, stride, to);
                if (to == route.Landing) _completed.Add(id);
            }
            foreach (string id in _completed) _active.Remove(id);
        }

        private static Vector2Int PositionAfter(BattleTerrainRules.Crossing route, Vector2Int from, int budget)
        {
            var delta = route.Landing - from;
            int step = Math.Min(budget, Math.Abs(delta.x) + Math.Abs(delta.y));
            return from + new Vector2Int(Math.Sign(delta.x) * step, Math.Sign(delta.y) * step);
        }

        private void ApplyStep(BattleSimState sim, string id, Stride stride, Vector2Int to)
        {
            _presented[id] = stride.Route;
            sim.CommitMovement(stride.Unit, stride.Position, to, walking: true);
            stride.Position = to;
        }

        internal bool TryGetPresentation(string id, out BattleTerrainRules.Crossing route) => _presented.TryGetValue(id, out route);

        internal int FoldHash(int hash)
        {
            hash = hash * 31 + _active.Count;
            foreach (var pair in _active)
            {
                foreach (char c in pair.Key) hash = hash * 31 + c;
                var stride = pair.Value;
                hash = hash * 31 + stride.Route.Takeoff.x;
                hash = hash * 31 + stride.Route.Takeoff.y;
                hash = hash * 31 + stride.Route.Landing.x;
                hash = hash * 31 + stride.Route.Landing.y;
                hash = hash * 31 + stride.Route.FirstWater;
                hash = hash * 31 + stride.Route.LastWater;
                hash = hash * 31 + stride.Radius;
                hash = hash * 31 + stride.Speed;
                hash = hash * 31 + stride.Remainder;
            }
            return hash;
        }
    }
}
