using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>打不动的那一下不算挨打。不会超过最大值。</summary>
    [Serializable, Component("回血", "该组件允许棋子在没有挨打的那一回合结束时，恢复 1 点血量。"), Requires(typeof(Health))]
    public struct Regen
    {
        /// <summary>最近一次挨打是在第几步，从 1 数；开局以后还没有挨过就是 0。</summary>
        [NonSerialized] public int HitAt;
    }
}
