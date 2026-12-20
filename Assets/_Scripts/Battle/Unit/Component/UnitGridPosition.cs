using UnityEngine;
using GIC.Data;
namespace GIC.Battle
{


    /// <summary>
    /// 单位棋盘位置组件
    /// </summary>
    public class UnitGridPosition : MonoBehaviour, IUnitComponent
    {
        private Unit _owner;

        [Header("位置信息")]
        [SerializeField] private BoardType _boardType = BoardType.MainWorld;

        /// <summary>格坐标缓存（**仅为场景序列化兼容保留**——运行时真源=PositionCm，格坐标由
        /// 连续坐标派生；决策九十五双轨，勿直接读写本字段）</summary>
        [SerializeField] private Vector2Int _gridPosition;

        /// <summary>连续位置真源（厘米，决策九十五：格→连续双轨——SetPosition 写格心 cm；
        /// SetPositionCm=tick 移动每步连续写）</summary>
        [SerializeField] private Vector2Int _positionCm;

        // ==================== 属性 ====================
        public BoardType BoardType => _boardType;

        /// <summary>格坐标=连续坐标派生（cm/CellSizeCm）——sim.GetPosition 全链零改动兼容</summary>
        public Vector2Int Position => new Vector2Int(
            _positionCm.x / CellMetrics.CellSizeCm, _positionCm.y / CellMetrics.CellSizeCm);

        /// <summary>连续位置（厘米，真源）</summary>
        public Vector2Int PositionCm => _positionCm;

        // ==================== 初始化 ====================
        public void Init(Unit owner)
        {
            _owner = owner;
        }

        // ==================== 设置方法 ====================
        public void SetBoardType(BoardType boardType) => _boardType = boardType;

        /// <summary>格写入（双写：格缓存+连续真源格心 cm）</summary>
        public void SetPosition(Vector2Int position)
        {
            _gridPosition = position;
            _positionCm = new Vector2Int(
                position.x * CellMetrics.CellSizeCm + CellMetrics.CellHalfCm,
                position.y * CellMetrics.CellSizeCm + CellMetrics.CellHalfCm);
        }

        /// <summary>连续坐标写入（tick 移动每步调用；格缓存自动派生）</summary>
        public void SetPositionCm(int xCm, int zCm)
        {
            _positionCm = new Vector2Int(xCm, zCm);
            _gridPosition = new Vector2Int(xCm / CellMetrics.CellSizeCm, zCm / CellMetrics.CellSizeCm);
        }

        public void SetPosition(BoardType boardType, Vector2Int position)
        {
            _boardType = boardType;
            SetPosition(position);
        }
        
        // ==================== 便利方法 ====================
        public bool IsInBoard(BoardType boardType) => _boardType == boardType;

        // 距离计算一律走切比雪夫（docs/03 §3.3，参照 BattleHeuristics）；勿在此补曼哈顿距离等其它度量助手
    }
}


