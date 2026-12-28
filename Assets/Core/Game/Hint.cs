using System.Collections.Generic;

namespace Match3.Game
{
    /// <summary>提示的是哪一种走法。</summary>
    public enum HintKind
    {
        /// <summary>换一下，能合成出特殊棋子。</summary>
        Make,
        /// <summary>两颗换到一起，组合。</summary>
        Combine,
        /// <summary>特殊棋子和旁边的换一下，自己触发。</summary>
        SetOff,
        /// <summary>换一下，普通地消掉。</summary>
        Match,
        /// <summary>点一下特殊棋子。</summary>
        Click,
    }

    /// <summary>提示玩家走这一步。只是看出来的，没有改局面；棋盘动过以后就不能再用。怎么挑见 <see cref="BoardRunner.FindHint"/>。</summary>
    public sealed class Hint
    {
        internal Hint(HintKind kind, int from, int to, IReadOnlyList<int> cells) { Kind = kind; From = from; To = to; Cells = cells; }

        public HintKind Kind { get; }
        /// <summary>要动的是这一格的棋子。</summary>
        public int From { get; }
        /// <summary>往这一格换；点一下的和 <see cref="From"/> 相同。</summary>
        public int To { get; }
        /// <summary>和这一步有关的棋子现在各在哪一格，从上到下、从左到右：会消掉的那几颗，要组合的两颗，或者就是要触发的那一颗。</summary>
        public IReadOnlyList<int> Cells { get; }

        /// <summary>照着提示走这一步。</summary>
        public PlayerInput Input => Kind == HintKind.Click ? PlayerInput.Click(From) : PlayerInput.Swap(From, To);

        public override string ToString() => Kind + " " + From + "→" + To + " [" + string.Join(" ", Cells) + "]";
    }
}
