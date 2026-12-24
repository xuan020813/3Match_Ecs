using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>哪几格连成一条，见 <see cref="BeltLines"/>；怎么送，见 <see cref="BeltSystem"/>。</summary>
    [Serializable, Component("传送", "该组件允许铺在地上的棋子每回合把上面的往前送一格。朝向一个接一个的连成一条，整条一起动，最后一格的回到第一格。"), Requires(typeof(PieceDirection))]
    public struct Belt
    {
        /// <summary>不选就是能动的都送。选了，棋子层的都不能停在这一格，也不在这里补充。</summary>
        [Field("只送哪种棋子", Optional = true)] public PieceRef Only;
    }
}
