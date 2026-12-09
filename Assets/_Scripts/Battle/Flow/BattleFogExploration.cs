using System;
using GIC.Data;

namespace GIC.Battle
{
    /// <summary>按队伍共享的整拍探索账本。半途失去视野时保留进度，但不继续推进。</summary>
    internal sealed class BattleFogExploration
    {
        internal const int RequiredWork = 3 * BattleMetrics.TicksPerSecond * 100;
        private readonly TeamGrid[] _teams = new TeamGrid[(int)TeamType.Independent + 1];
        private readonly int _width, _height;

        internal BattleFogExploration(int width, int height) { _width = width; _height = height; }

        internal TeamGrid For(TeamType team) => _teams[(int)team] ??= new TeamGrid(_width, _height);

        internal void BeginTick()
        {
            foreach (var grid in _teams) grid?.BeginTick();
        }

        internal void Advance()
        {
            foreach (var grid in _teams) grid?.Advance();
        }

        internal int FoldHash(int hash)
        {
            for (int i = 0; i < _teams.Length; i++)
                if (_teams[i] is { } grid) hash = grid.FoldHash(hash, i);
            return hash;
        }

        internal sealed class TeamGrid
        {
            private readonly int _width, _height;
            private readonly int[] _work, _rate;
            private int _workedCells;
            internal int OpenRevision { get; private set; }
            internal int WorkAt(int index) => _work[index];
            internal int RateAt(int index) => _rate[index];
            internal bool IsOpen(int x, int z) => _work[z * _width + x] == RequiredWork;

            internal TeamGrid(int width, int height)
            {
                _width = width;
                _height = height;
                _work = new int[width * height];
                _rate = new int[_work.Length];
            }

            internal void BeginTick() => Array.Clear(_rate, 0, _rate.Length);

            internal void Offer(BattleCell center, int radius, int rate)
            {
                rate = Math.Min(RequiredWork, rate);
                for (int z = Math.Max(0, center.y - radius); z <= Math.Min(_height - 1, center.y + radius); z++)
                for (int x = Math.Max(0, center.x - radius); x <= Math.Min(_width - 1, center.x + radius); x++)
                {
                    int i = z * _width + x;
                    if (_work[i] < RequiredWork && rate > _rate[i]) _rate[i] = rate;
                }
            }

            internal void Advance()
            {
                for (int i = 0; i < _work.Length; i++)
                {
                    if (_rate[i] == 0 || _work[i] == RequiredWork) continue;
                    if (_work[i] == 0) _workedCells++;
                    _work[i] = Math.Min(RequiredWork, _work[i] + _rate[i]);
                    if (_work[i] == RequiredWork) OpenRevision++;
                }
            }

            internal bool Reveal(int x, int z)
            {
                if ((uint)x >= (uint)_width || (uint)z >= (uint)_height || IsOpen(x, z)) return false;
                int i = z * _width + x;
                if (_work[i] == 0) _workedCells++;
                _work[i] = RequiredWork;
                OpenRevision++;
                return true;
            }

            internal int FoldHash(int hash, int team)
            {
                // 只查询视图不会让某队的空账本改变状态校验。
                if (_workedCells == 0) return hash;
                hash = (hash * 31 + team) * 31 + _workedCells;
                for (int i = 0; i < _work.Length; i++)
                    if (_work[i] != 0) hash = (hash * 31 + i) * 31 + _work[i];
                return hash;
            }
        }
    }
}
