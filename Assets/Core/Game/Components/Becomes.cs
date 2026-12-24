using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 开着、关着这类状态，都做成两种棋子互相变。变成的是全新的一颗，血是满的，只沿用颜色和方向；离场和变成都不算被消除。
    /// 几个时候同时到了，只照排在前面的办：目标完成、不用再放、回合结束。
    /// </summary>
    [Serializable, Component("变成", "该组件允许棋子到了时候变成另一种棋子，或者离场。都不算被消除。")]
    public struct Becomes
    {
        [Field("每回合结束时", Optional = true)] public Fate EachTurn;
        /// <summary>关卡里关于它的目标全都完成了。后来才出现的也一样办；没有写这样的目标，就一直不变。</summary>
        [Field("目标完成后", Optional = true)] public Fate GoalDone;
        /// <summary>没有选就是看它自己的。选了收走后会补一只的：收走一只而不用再补，补充里就不再补这一种，直接补变成的那种。</summary>
        [Field("看哪种棋子的目标", Optional = true)] public PieceRef Whose;
        /// <summary>不勾就是这一轮打完、下落以前；勾上就等到回合结束。</summary>
        [Field("等到回合结束再变", Optional = true)] public YesNo Waits;
        /// <summary>要有「产出」。总数放完了；没有总数的，是场上的已经够完成目标了，全场同一种的一起变。</summary>
        [Field("不用再放时", Optional = true)] public Fate Spent;
    }
}
