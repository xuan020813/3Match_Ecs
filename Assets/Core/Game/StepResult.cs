using System.Collections.Generic;

namespace Match3.Game
{
    /// <summary>操作为什么不成立。</summary>
    public enum Reject
    {
        None,
        /// <summary>这一局已经结束。</summary>
        GameOver,
        /// <summary>格子不在棋盘里。</summary>
        NoCell,
        /// <summary>两格不相邻。</summary>
        NotAdjacent,
        /// <summary>有一格没有棋子，或最上层的棋子不能交换。</summary>
        NotSwappable,
        /// <summary>换了以后什么也不会发生，棋子回到原处。</summary>
        NoEffect,
        /// <summary>这个棋子点了没有反应。</summary>
        NotClickable,
        /// <summary>没有这个道具。</summary>
        NoBooster,
        /// <summary>道具用在这里什么也不会发生，或者它不能选这样的；洗牌就是洗不出能走的。</summary>
        NotUsable,
        /// <summary>买不了步：只有步数用完了才能买，一次最多买 <see cref="BoardRunner.MostMovesBought"/> 步。</summary>
        CannotBuy,
        /// <summary>要送的棋子没有，或者这一局里不会有它。</summary>
        NoGift,
    }

    public enum Outcome
    {
        /// <summary>还在玩。</summary>
        Playing,
        /// <summary>步数用完了。写了目标的，就是没有完成，输了；没有写目标的，只会这样结束。只有它可以买步接着玩，见 <see cref="PlayerInput.Buy"/>。</summary>
        OutOfMoves,
        /// <summary>目标全部完成，赢了。最后一步才完成的也算。</summary>
        Won,
        /// <summary>还有步数，但是一步都走不了，洗牌也洗不出能走的，输了。开局就这样的，一开始就是它。</summary>
        Stuck,
    }

    /// <summary>一步的结果。<see cref="Events"/> 在下一次 Step 之前有效，要留着就自己复制。</summary>
    public readonly struct StepResult
    {
        internal StepResult(Reject reject, IReadOnlyList<GameEvent> events, Outcome outcome, int movesLeft, ulong checksum)
        {
            Reject = reject;
            Events = events;
            Outcome = outcome;
            MovesLeft = movesLeft;
            Checksum = checksum;
        }

        public bool Legal => Reject == Reject.None;
        public Reject Reject { get; }
        public IReadOnlyList<GameEvent> Events { get; }
        public Outcome Outcome { get; }
        public int MovesLeft { get; }
        /// <summary>这一步之后的盘面校验码。操作不成立时盘面不变，校验码也不变。</summary>
        public ulong Checksum { get; }
    }
}
