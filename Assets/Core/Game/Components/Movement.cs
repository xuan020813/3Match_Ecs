using System;
using Match3.Ecs;

namespace Match3.Game
{
    [Serializable, Component("可交换", "该组件允许玩家拿棋子和相邻的棋子交换位置。")]
    public struct Swappable { }

    [Serializable, Component("可下落", "该组件允许棋子在下面空出来时往下掉。")]
    public struct Fallable { }
}
