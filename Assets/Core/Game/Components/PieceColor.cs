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

    /// <summary>有颜色。上场时从「哪几种」里随机取一种（关卡没有开放的颜色除外）。</summary>
    [Serializable, Component("颜色")]
    public struct PieceColor
    {
        [Field("哪几种")] public Colors Options;
        /// <summary>现在的颜色，只会是其中一种。</summary>
        [NonSerialized] public Colors Value;
    }
}
