using System;
using Match3.Ecs;

namespace Match3.Game
{
    public enum ClimbTime
    {
        [Label("每回合一次", "玩家走完一步，第一次下落结束时走。这回合掉到、换到更下面的不走")] EachTurn = 0,
        [Label("消除指定棋子时", "这一轮每消除一颗，同类里最上面那一只走一格，在下落之前走")] EachCleared = 1,
    }

    /// <summary>逆着下落走，所以直落能穿过去的地方，它也一次越过去。</summary>
    [Serializable, Component("往上走", "该组件允许棋子往上走一格，和上面的换位置，下落通道一次越过去。上面的换不动，或者自己被盖着，就不走。"), Requires(typeof(Swappable))]
    public struct Climb
    {
        [Field("什么时候走")] public ClimbTime When;
        /// <summary>只有选了「消除指定棋子时」才填。被顶替的也算消除。</summary>
        [Field("指定棋子", Optional = true)] public PieceRef Cleared;
        /// <summary>这回合开始时在哪一格，从 1 数。还是 0 的，是下落时才进来的。</summary>
        [NonSerialized] public int Before;
    }
}
