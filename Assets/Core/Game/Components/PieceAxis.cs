using System;
using Match3.Ecs;

namespace Match3.Game
{
    [Flags]
    public enum Axes
    {
        None = 0,
        [Label("横")] Horizontal = 1,
        [Label("竖")] Vertical = 2,
    }

    /// <summary>
    /// 上场时定下这一颗是横是竖：匹配表或关卡指定了就用指定的，组合出来的沿用原料的，都没有就从「哪几种」里随机。
    /// 它自己没有效果，只给别的组件读，例如范围选了「整排」的「爆炸」。
    /// </summary>
    [Serializable, Component("方向-横竖", "该组件允许棋子分横竖，没有指定时随机。「爆炸」和「寻路」的范围选「整排」时，就照它的方向打。")]
    public struct PieceAxis
    {
        [Field("哪几种")] public Axes Options;
        /// <summary>这一颗的方向，只会是其中一种。</summary>
        [NonSerialized, Opening("开局方向", nameof(Options), "随机")] public Axes Value;
    }
}
