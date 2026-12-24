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
    /// 上场时从「哪几种」里随机取一种（关卡没有开放的颜色除外）。
    /// 「可匹配」只说明它能参与匹配；伤害由棋盘发出，有哪些形状也由棋盘规则定，不由棋子定。
    /// </summary>
    [Serializable, Component("颜色", "该组件允许棋子拥有颜色；勾上「可匹配」后，同色摆成形状时，本格受一次匹配伤害，邻格受一次溅射伤害。"), Requires(typeof(Health))]
    public struct PieceColor
    {
        [Field("哪几种")] public Colors Options;
        [Field("可匹配")] public YesNo Matchable;
        /// <summary>不能被攻击换成别的棋子，也不能被放出来的顶替。照常匹配、挨打；自己要变成别的不受影响。</summary>
        [Field("不会被换掉", Optional = true)] public YesNo Irreplaceable;
        /// <summary>现在的颜色，只会是其中一种。</summary>
        [NonSerialized, Opening("开局颜色", nameof(Options), "随机")] public Colors Value;
    }
}
