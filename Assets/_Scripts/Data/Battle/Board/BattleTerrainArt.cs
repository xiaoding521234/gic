using System;
using System.Collections.Generic;
using UnityEngine;

namespace GIC.Data
{
    internal enum BattleTerrainFinish : byte
    {
        // 已写入地图资产，新增材质时只在末尾追加。
        Inherit, Meadow, Earth, Sand, Flagstone, Cobble, Granite, Shingle, Moss, DryMeadow
    }

    [Serializable]
    internal struct BattleTerrainStamp : IEquatable<BattleTerrainStamp>
    {
        public BattleTerrainFinish finish;
        public byte coverage;
        public Color32 tint;

        internal bool HasFinish => finish > BattleTerrainFinish.Inherit && finish <= BattleTerrainFinish.DryMeadow && coverage != 0;
        internal bool IsEmpty => !HasFinish && tint.a == 0;

        internal BattleTerrainStamp Canonical()
        {
            var stamp = this;
            if (!HasFinish) { stamp.finish = BattleTerrainFinish.Inherit; stamp.coverage = 0; }
            if (tint.a == 0) stamp.tint = default;
            return stamp;
        }

        public bool Equals(BattleTerrainStamp other) => finish == other.finish && coverage == other.coverage
            && tint.r == other.tint.r && tint.g == other.tint.g && tint.b == other.tint.b && tint.a == other.tint.a;

        public override bool Equals(object obj) => obj is BattleTerrainStamp other && Equals(other);
        public override int GetHashCode() => (finish, coverage, tint).GetHashCode(); // DETERMINISM-ALLOW: 仅材质画笔，不入模拟或协议。
    }

    /// <summary>本地地图的材质、覆盖度和 sRGB 调色；不进入战斗数据或网络包。</summary>
    public sealed class BattleTerrainArt : ScriptableObject
    {
        [Serializable]
        private struct Span
        {
            public int first, count;
            public BattleTerrainStamp stamp;
        }

        [SerializeField, HideInInspector] private int _columns, _rows;
        [SerializeField, HideInInspector] private List<Span> _spans = new List<Span>();

        internal bool TryExpand(int columns, int rows, out BattleTerrainStamp[] cells)
        {
            cells = null;
            long length = (long)columns * rows;
            if (columns != _columns || rows != _rows || columns <= 0 || rows <= 0 || length > int.MaxValue || _spans == null)
                return false;
            int end = 0;
            foreach (var span in _spans)
            {
                if (span.first < end || span.count <= 0 || span.count > length - span.first
                    || span.stamp.finish > BattleTerrainFinish.DryMeadow) return false;
                end = span.first + span.count;
            }
            cells = new BattleTerrainStamp[(int)length];
            foreach (var span in _spans)
            {
                var stamp = span.stamp.Canonical();
                for (int i = span.first; i < span.first + span.count; i++) cells[i] = stamp;
            }
            return true;
        }

        internal void SetCells(int columns, int rows, IReadOnlyList<BattleTerrainStamp> cells)
        {
            if (columns <= 0 || rows <= 0 || cells == null || cells.Count != (long)columns * rows)
                throw new ArgumentException("Terrain art grid size mismatch.");
            var spans = new List<Span>();
            for (int i = 0; i < cells.Count;)
            {
                var stamp = cells[i].Canonical();
                if (stamp.IsEmpty) { i++; continue; }
                int first = i++;
                while (i < cells.Count && cells[i].Canonical().Equals(stamp)) i++;
                spans.Add(new Span { first = first, count = i - first, stamp = stamp });
            }
            _columns = columns;
            _rows = rows;
            _spans = spans;
        }
    }
}
