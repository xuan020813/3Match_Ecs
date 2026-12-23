using System;
using Match3.Ecs;

namespace Match3.Game
{
    [Flags]
    public enum Colors
    {
        None = 0,
        [Label("红")] Red = 1,
        [Label("黄")] Yellow = 2,
        [Label("绿")] Green = 4,
        [Label("蓝")] Blue = 8,
        [Label("紫")] Purple = 16,
        [Label("粉")] Pink = 32,
    }

    /// <summary>
    /// 有颜色。上场时从「哪几种」里随机取一种（关卡没有开放的颜色除外）。
    /// 「可匹配」的，同色连成形状时自己扣一点血，并打到本格盖着的东西和邻格；有哪些形状由棋盘规则定，不由棋子定。
    /// </summary>
    [Serializable, Component("颜色"), Requires(typeof(Health))]
    public struct PieceColor
    {
        [Field("哪几种")] public Colors Options;
        [Field("可匹配")] public YesNo Matchable;
        /// <summary>现在的颜色，只会是其中一种。</summary>
        [NonSerialized] public Colors Value;
    }
}
