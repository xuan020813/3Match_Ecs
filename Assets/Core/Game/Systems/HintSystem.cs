using System.Collections.Generic;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 提示：从能走的里面挑一步最值得走的。只看，不改局面，也不抽随机数，所以不进录像，后端也不用管。
    /// <para>先后：能合成特殊棋子的（照匹配表，越靠上越先）→ 特殊棋子的交换 → 普通消除 → 点一下特殊棋子。
    /// 场上特殊棋子多的时候，它们的交换排到最前。换了能消的一步都没有，就是组合 → 单独触发 → 点一下。
    /// 一样先的，从最上一行起、从左到右，先看到的先提示；同一格先看右边，再看下边。</para>
    /// </summary>
    sealed class HintSystem
    {
        /// <summary>场上有这么多颗特殊棋子，就先提示用掉它们。</summary>
        public const int ManyLoaded = 5;

        readonly MatchSystem match;
        readonly List<int> cells = new List<int>(), others = new List<int>();

        public HintSystem(MatchSystem match) { this.match = match; }

        public Hint Find(GameState state)
        {
            var board = state.Board;
            Hint make = null, matching = null, combine = null, setOff = null, click = null;
            Hint special = null;                   // 组合和单独触发是一档，先看到哪个就是哪个
            int best = int.MaxValue, loaded = 0;   // 能合成的里面，最靠上的是第几行；有几颗特殊棋子
            for (int cell = 0; cell < board.CellCount; cell++)
            {
                if (!board.Exists(cell) || board.Top(cell).IsNone) continue;
                if (TriggerSystem.IsLoaded(state, cell)) loaded++;
                if (click == null && state.World.TryGet(board.Top(cell), out Trigger trigger) && trigger.OnClick == YesNo.Yes) click = new Hint(HintKind.Click, cell, cell, new[] { cell });
                if (board.X(cell) + 1 < board.Width) TrySwap(cell, cell + 1);
                if (board.Y(cell) + 1 < board.Height) TrySwap(cell, cell + board.Width);
            }
            if (make == null && matching == null) return combine ?? setOff ?? click;
            return (loaded >= ManyLoaded ? special : null) ?? make ?? special ?? matching;

            void TrySwap(int a, int b)
            {
                if (!board.Exists(b)) return;
                Entity one = board.Top(a), other = board.Top(b);
                if (!ActionSystem.CanSwap(state, one) || !ActionSystem.CanSwap(state, other)) return;
                if (MergeSystem.ProductOf(state, one, other) >= 0)
                {
                    combine ??= new Hint(HintKind.Combine, a, b, new[] { a, b });
                    special ??= combine;
                    return;
                }

                ActionSystem.Exchange(state, one, other);
                // 换过去的两颗都可能连上，看哪一头更值得。
                int atB = MatchSystem.MatchesAt(state, b) ? match.Look(state, b, cells) : -1, atA = MatchSystem.MatchesAt(state, a) ? match.Look(state, a, others) : -1;
                ActionSystem.Exchange(state, one, other);
                if (atA >= 0 || atB >= 0)
                {
                    bool toB = atA < 0 || (atB >= 0 && atB <= atA);
                    int row = toB ? atB : atA;
                    bool makes = state.Config.Rules.Matches[row].Product != MatchRule.Nothing;
                    if (makes ? row >= best : matching != null) return;
                    var hint = toB ? Matching(makes, a, b, cells) : Matching(makes, b, a, others);
                    if (makes) (make, best) = (hint, row);
                    else matching = hint;
                    return;
                }
                if (TriggerSystem.GoesOffOnSwap(state, one)) setOff ??= new Hint(HintKind.SetOff, a, b, new[] { a });
                else if (TriggerSystem.GoesOffOnSwap(state, other)) setOff ??= new Hint(HintKind.SetOff, b, a, new[] { b });
                special ??= setOff;
            }
        }

        /// <param name="group">换好以后，会消的是哪几格。</param>
        static Hint Matching(bool makes, int from, int to, List<int> group)
        {
            group[group.IndexOf(to)] = from;   // 换过去的那一颗，现在还在原来的格子里
            group.Sort();
            return new Hint(makes ? HintKind.Make : HintKind.Match, from, to, group.ToArray());
        }
    }
}
