using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>玩家可以拿它和相邻的棋子交换。</summary>
    [Serializable, Component("可交换")]
    public struct Swappable { }

    /// <summary>下面空了会掉下去。</summary>
    [Serializable, Component("可下落")]
    public struct Fallable { }
}
