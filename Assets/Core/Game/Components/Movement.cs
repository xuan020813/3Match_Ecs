using System;
using Match3.Ecs;

namespace Match3.Game
{
    [Serializable, Component("可交换", "该组件允许玩家拿棋子和相邻的棋子交换位置。")]
    public struct Swappable { }

    [Serializable, Component("可下落", "该组件允许棋子在下面空出来时往下掉。")]
    public struct Fallable { }

    public enum CoverMove
    {
        [Label("留在原格", "下面的掉走，新的还能落进来")] Stays = 0,
        [Label("跟着走", "一直盖着下面那一颗，一起往下掉")] Follows = 1,
    }

    /// <summary>没有这个组件的覆盖物，压住下面的不让掉，别的也落不进来。</summary>
    [Serializable, Component("盖着也能落", "该组件允许盖在上面的棋子不拦着下面的下落。")]
    public struct LooseCover
    {
        [Field("自己怎么办")] public CoverMove Itself;
    }

    [Serializable, Component("下落通道", "该组件允许别的棋子穿过它所在的格往下落。别的棋子不能停在这一格。")]
    public struct Passage { }
}
