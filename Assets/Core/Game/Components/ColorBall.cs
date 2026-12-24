using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 选哪几种颜色：和别的棋子交换而触发的，第一种是对方的颜色；别的情况，或者对方没有颜色，选盘面上最多的，一样多就随机。其余几种，都是剩下的里面最多的。
    /// </summary>
    [Serializable, Component("彩球", "该组件允许棋子被消除后，选一种或几种颜色，对全盘这些颜色的棋子各造成一次匹配伤害，邻格受一次溅射伤害；也可以把它们转换为另一种棋子，再一起触发。"), Requires(typeof(Health))]
    public struct ColorBall
    {
        /// <summary>选几种颜色。盘面上没有这么多种，就有几种选几种。</summary>
        [Field("颜色数", Min = 1, Max = 6)] public int Count;
        /// <summary>没有选就直接消除。选了的话，它自己那一格也会变出一个。</summary>
        [Field("转换为")] public PieceRef Into;
        /// <summary>交换时定下的颜色，None 就是等消除时再选。</summary>
        [NonSerialized] public Colors Target;
    }
}
