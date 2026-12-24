using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>怎么挑，见 <see cref="SpreadSystem"/>。</summary>
    [Serializable, Component("蔓延", "该组件允许棋子把上下左右挨着的一颗普通棋子换成自己。每回合第一次下落结束时，全盘的同类里只长一颗；这回合到那时为止打掉过一颗同类，就不长。")]
    public struct Spread
    {
        /// <summary>最近一次有同类被消除，是在第几步，从 1 数。</summary>
        [NonSerialized] public int LostAt;
    }
}
