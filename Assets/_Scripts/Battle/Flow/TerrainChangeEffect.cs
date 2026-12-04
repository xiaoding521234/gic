using System;
using System.Collections.Generic;
using UnityEngine;
using GIC.Data;
namespace GIC.Battle
{
    /// <summary>
    /// 模拟写入一格地形，表现按 TerrainChange 命令的命中时刻刷新。
    /// 冻结覆盖水面或沼泽，融化恢复其底材；其它新类型替换底材。
    /// </summary>
    public class TerrainChangeEffect : BattleEffect
    {
        /// <summary>地图的地形坐标，细地形为 25cm 格，不是出生、资源或迷雾的 100cm 区块。</summary>
        public BattleCell Cell;

        /// <summary>新地形（TileType int；薄冰融化时用原底材的值）</summary>
        public int NewTile;

        /// <summary>命中时刻（秒，相对片播放起点；0=立即）——WYSIWYG（决策七十六复测返修
        /// 「箭矢还未飞到薄冰就融化」：Host 状态即时结算维持架构常态，客户端经命令 launchMs 到点
        /// 应用；效果拍光环冻结/泡湿类无命中时刻语义=0 立即）</summary>
        public float HitSeconds;

        public TerrainChangeEffect(BattleCell cell, int newTile)
        {
            Cell = cell;
            NewTile = newTile;
        }
    }
}
