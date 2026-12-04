using System;
using System.Collections.Generic;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    /// <summary>每个玩家最多手操一个单位。手操方向是持续意图，不是寻路终点。</summary>
    internal sealed class DirectMovementSystem
    {
        internal sealed class Driver
        {
            internal string UnitId;
            internal Vector2Int Direction, PreviousCm;
            internal int RemainderX, RemainderZ;
            internal bool Moved;

            internal void SetDirection(Vector2Int direction)
            {
                if (Direction == direction) return;
                Direction = direction;
                RemainderX = RemainderZ = 0;
            }
        }

        // 固定玩家顺序，不让同拍碰撞取决于字典插入顺序。
        private readonly SortedDictionary<string, Driver> _drivers = new(StringComparer.Ordinal);
        internal IEnumerable<Driver> Drivers => _drivers.Values;
        private const int DirectionScale = 1000;
        private const int StepDivisor = BattleMetrics.TicksPerSecond * DirectionScale;

        internal static bool CanControl(Unit unit, string playerId)
            => unit != null && !unit.IsSoul && !BattleSimState.IsDead(unit)
                && unit.RawData?.unitType != UnitType.Building
                && unit.GetUnitComponent<UnitIdentity>()?.OwnerPlayerID == playerId
                && BattleHeuristics.TierOf(unit) != UnitTier.Familiar;

        internal Driver For(Unit unit)
        {
            var identity = unit?.GetUnitComponent<UnitIdentity>();
            return identity?.OwnerPlayerID != null
                && _drivers.TryGetValue(identity.OwnerPlayerID, out var driver)
                && driver.UnitId == identity.UnitID ? driver : null;
        }

        internal void Release(Unit unit)
        {
            if (For(unit) != null) _drivers.Remove(unit.GetUnitComponent<UnitIdentity>().OwnerPlayerID);
        }

        internal void ApplyInput(BattleSimState sim, ActionData action, List<BattleCommand> stops)
        {
            if (string.IsNullOrEmpty(action.playerId)) return;
            _drivers.TryGetValue(action.playerId, out var active);
            if (action.releaseMoveControl)
            {
                // 普通交权只影响原角色；房主断线收尾没有 unitId，针对该座位。
                if (active != null && (string.IsNullOrEmpty(action.unitId) || active.UnitId == action.unitId))
                    EndControl(sim, action.playerId, active, stops);
                return;
            }

            var unit = sim.GetUnit(action.unitId);
            if (!CanControl(unit, action.playerId)) return;
            int x = Mathf.Clamp(action.aimX, -DirectionScale, DirectionScale);
            int z = Mathf.Clamp(action.aimZ, -DirectionScale, DirectionScale);
            var direction = x == 0 && z == 0 ? Vector2Int.zero
                : SkillHitResolver.NormalizePerMille(x * DirectionScale, z * DirectionScale);
            if (active?.UnitId != action.unitId)
            {
                // 回中只停止已有手操，不抢占其他单位。
                if (direction == Vector2Int.zero) return;
                if (active != null) EndControl(sim, action.playerId, active, stops);
                // 即使寻路已结束，也要接管还没播完的路径补间。
                stops.Add(RTSMovementSystem.StopPath(sim, unit, action.unitId)
                    ?? RTSMovementSystem.StopAt(sim, unit, action.unitId));
                active = new Driver { UnitId = action.unitId, PreviousCm = sim.GetPosCm(unit) };
                _drivers[action.playerId] = active;
            }
            active.SetDirection(direction);
        }

        private void EndControl(BattleSimState sim, string playerId, Driver driver, List<BattleCommand> stops)
        {
            _drivers.Remove(playerId);
            var unit = sim.GetUnit(driver.UnitId);
            if (unit != null && !BattleSimState.IsDead(unit))
                stops.Add(RTSMovementSystem.StopAt(sim, unit, driver.UnitId));
        }

        internal void AdvanceTick(BattleSimState sim)
        {
            foreach (var driver in _drivers.Values)
            {
                var unit = sim.GetUnit(driver.UnitId);
                driver.PreviousCm = sim.GetPosCm(unit);
                driver.Moved = false;
                if (sim.Map.HasFineTerrain && (sim.WaterCrossings.UsesMovementBudget(driver.UnitId)
                    || sim.TerrainRecovery.UsedTick(driver.UnitId))) continue;
                if (driver.Direction == Vector2Int.zero || !BattleSimState.CanAct(unit)
                    || sim.IsCastLocked(driver.UnitId)) continue;

                int speed = Math.Max(0, unit.GetUnitComponent<UnitStats>()?.MoveSpeed ?? BattleMetrics.DefaultMoveSpeedCm);
                int x = driver.RemainderX + driver.Direction.x * speed;
                int z = driver.RemainderZ + driver.Direction.y * speed;
                driver.RemainderX = x % StepDivisor;
                driver.RemainderZ = z % StepDivisor;
                var delta = new Vector2Int(x / StepDivisor, z / StepDivisor);
                if (delta == Vector2Int.zero) continue;

                var pos = sim.SweptMovementEnabled
                    ? MovementCollision.Advance(sim, unit, driver.PreviousCm, driver.PreviousCm + delta, driver.Direction, null, out _)
                    : StepLegacy(sim, unit, driver.UnitId, MovementCollision.MoveTypeOf(unit), driver.PreviousCm, delta);
                if (pos == driver.PreviousCm) continue;
                if (!sim.SweptMovementEnabled) sim.SetPosCm(unit, pos.x, pos.y);
                driver.Moved = true;
            }
        }

        private static Vector2Int StepLegacy(BattleSimState sim, Unit unit, string unitId, ForceType force,
            Vector2Int from, Vector2Int delta)
        {
            var pos = from;
            int extent = Math.Max(Math.Abs(delta.x), Math.Abs(delta.y));
            int steps = (extent + 4) / 5;
            int radius = RTSMovementSystem.RadiusCmOf(unit);
            var consumed = Vector2Int.zero;
            for (int i = 1; i <= steps; i++)
            {
                var next = new Vector2Int(delta.x * i / steps, delta.y * i / steps);
                var stride = next - consumed;
                consumed = next;
                if (CanStep(sim, unit, unitId, force, radius, pos, pos + stride)) pos += stride;
                // 顶墙时保留可走轴；不寻路绕墙，也不透过斜角。
                else if (stride.x != 0 && stride.y != 0)
                {
                    var slide = pos + new Vector2Int(stride.x, 0);
                    if (CanStep(sim, unit, unitId, force, radius, pos, slide)) pos = slide;
                    else
                    {
                        slide = pos + new Vector2Int(0, stride.y);
                        if (CanStep(sim, unit, unitId, force, radius, pos, slide)) pos = slide;
                    }
                }
            }
            return pos;
        }

        private static bool CanStep(BattleSimState sim, Unit unit, string unitId, ForceType force,
            int radius, Vector2Int from, Vector2Int to)
        {
            if (to.x < 0 || to.y < 0) return false; // FromCm 对负数向零取整。
            var a = BattleCell.FromCm(from.x, from.y);
            var b = BattleCell.FromCm(to.x, to.y);
            if (!sim.Map.IsPassable(b.x, b.y, force)) return false;
            if (a.x != b.x && a.y != b.y && !sim.Map.IsPassable(a.x, b.y, force)
                && !sim.Map.IsPassable(b.x, a.y, force)) return false;
            foreach (var pair in sim.SortedUnits())
            {
                if (pair.Key == unitId || !RTSMovementSystem.IsHardBlockerForMover(unit, pair.Value)) continue;
                var center = sim.GetPosCm(pair.Value);
                long contact = radius + RTSMovementSystem.RadiusCmOf(pair.Value);
                long end = DistanceSquared(to, center);
                // 若起步已经被挤入碰撞圆，允许沿远离圆心的方向脱离。
                if (end < contact * contact && end <= DistanceSquared(from, center)) return false;
            }
            return true;
        }

        private static long DistanceSquared(Vector2Int a, Vector2Int b)
        {
            long x = (long)a.x - b.x, z = (long)a.y - b.y;
            return x * x + z * z;
        }

        internal int FoldHash(int hash)
        {
            foreach (var driver in _drivers.Values)
            {
                foreach (char c in driver.UnitId) hash = hash * 31 + c;
                hash = hash * 31 + driver.Direction.x;
                hash = hash * 31 + driver.Direction.y;
                hash = hash * 31 + driver.RemainderX;
                hash = hash * 31 + driver.RemainderZ;
            }
            return hash;
        }
    }
}
