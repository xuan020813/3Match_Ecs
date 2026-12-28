using System.Collections.Generic;
using System.Linq;

namespace Match3.Game
{
    /// <summary>匹配表的一行：同色摆成这个形状就消除，消了以后生成什么。</summary>
    public sealed class MatchRule
    {
        /// <summary>只消除，不生成棋子。</summary>
        public const int Nothing = -1;

        public MatchRule(MatchShape shape, int product = Nothing, bool trigger = false, Axes axis = Axes.None)
        {
            Shape = shape;
            Product = product;
            Trigger = trigger;
            Axis = axis;
        }

        public MatchShape Shape { get; }
        /// <summary>生成哪种棋子，或 <see cref="Nothing"/>。</summary>
        public int Product { get; }
        /// <summary>生成以后立刻触发。</summary>
        public bool Trigger { get; }
        /// <summary>生成的棋子是横是竖。没有指定就是 None，照平常随机。</summary>
        public Axes Axis { get; }
    }

    /// <summary>组合表的一行：玩家把 A 和 B 互换（谁拖谁都一样），变成 Product 并立刻触发。</summary>
    public readonly struct CombineRule
    {
        public CombineRule(int a, int b, int product) { A = a; B = b; Product = product; }
        public readonly int A;
        public readonly int B;
        public readonly int Product;

        public bool Matches(int a, int b) => A == a && B == b || A == b && B == a;
    }

    /// <summary>替换表的一行：开局带着这个 key，这一局的 From 就全部换成 To。</summary>
    public readonly struct ReplaceRule
    {
        public ReplaceRule(string key, int from, int to) { Key = key; From = from; To = to; }
        /// <summary>由关卡外面传进来，核心不管它是什么意思。</summary>
        public readonly string Key;
        public readonly int From;
        public readonly int To;
    }

    /// <summary>胜利秀的一行：剩下的一步有多大机会换成这种棋子。</summary>
    public readonly struct ShowRule
    {
        public ShowRule(int piece, int share, Axes axis = Axes.None) { Piece = piece; Share = share; Axis = axis; }
        public readonly int Piece;
        /// <summary>占几份，和别的行放在一起算。</summary>
        public readonly int Share;
        /// <summary>是横是竖。没有指定就是 None，照平常随机。</summary>
        public readonly Axes Axis;
    }

    /// <summary>棋盘规则：棋子之间的关系。棋子自己是什么样，写在它的组件里。</summary>
    public sealed class BoardRules
    {
        public BoardRules(IReadOnlyList<MatchRule> matches, IReadOnlyList<CombineRule> combines = null, IReadOnlyList<ReplaceRule> replaces = null, bool shuffles = false, IReadOnlyList<ShowRule> show = null)
        {
            Matches = matches;
            Combines = combines ?? new CombineRule[0];
            Replaces = replaces ?? new ReplaceRule[0];
            Shuffles = shuffles;
            Show = show ?? new ShowRule[0];
        }

        /// <summary>越靠前越优先：一组匹配里同时有好几个形状时，只按最前面的那一行生成。</summary>
        public IReadOnlyList<MatchRule> Matches { get; }
        public IReadOnlyList<CombineRule> Combines { get; }
        /// <summary>越靠前越优先：几行都符合时，用最前面的那一行。一种棋子只换一次，换出来的不会再换。</summary>
        public IReadOnlyList<ReplaceRule> Replaces { get; }
        /// <summary>
        /// 一步都走不了时，自动洗牌；洗不出能走的就输了，见 <see cref="Outcome.Stuck"/>。
        /// 正式的规则都是开着的。编辑器里试棋子、测试里手搭的小棋盘常常本来就没有能走的，不开。
        /// </summary>
        public bool Shuffles { get; }
        /// <summary>胜利秀：赢了以后，剩下的每一步照这些份数抽一种，放到棋盘上，最后一起引爆。一行都没有就是没有胜利秀。</summary>
        public IReadOnlyList<ShowRule> Show { get; }

        /// <summary>替换表里有没有用到这个 key。没有用到的，带上也不会有变化，多半是写错了。</summary>
        public bool Uses(string key) => Replaces.Any(rule => rule.Key == key);

        /// <summary>带着这些 key 时，每种棋子换成哪一种；一种都不换就是 null。</summary>
        internal int[] ReplacedBy(IEnumerable<string> keys, int pieces)
        {
            var on = Replaces.Where(rule => keys != null && keys.Contains(rule.Key)).Reverse().ToList();
            if (on.Count == 0) return null;
            var to = Enumerable.Range(0, pieces).ToArray();
            foreach (var rule in on) to[rule.From] = rule.To;   // 从后往前写，留下的是最前面的那一行
            return to;
        }

        /// <param name="to">见 <see cref="ReplacedBy"/>。</param>
        internal BoardRules Replaced(int[] to, IReadOnlyList<PieceDef> pieces) => new BoardRules(
            Matches.Select(rule => rule.Product == MatchRule.Nothing ? rule : new MatchRule(rule.Shape, to[rule.Product], rule.Trigger, AxisFor(rule.Axis, pieces[to[rule.Product]]))).ToArray(),
            Combines.Select(rule => new CombineRule(rule.A, rule.B, to[rule.Product])).ToArray(), Replaces, Shuffles,
            Show.Select(rule => new ShowRule(to[rule.Piece], rule.Share, AxisFor(rule.Axis, pieces[to[rule.Piece]]))).ToArray());

        /// <summary>换成了别的棋子，它不分横竖，就不再指定。</summary>
        static Axes AxisFor(Axes axis, PieceDef piece) => new Traits(axis: axis).For(piece).Axis;

        /// <summary>能不能由匹配或组合生成：要能正好放进棋子层的一格。</summary>
        public static bool CanMake(PieceDef piece) => piece.Layer == Layer.Main && piece.Width == 1 && piece.Height == 1;

        /// <summary>能不能放在胜利秀里、开局送、买步时送：要是一颗特殊棋子，也就是放得进一格，能触发，也能换位置。</summary>
        public static bool CanReward(PieceDef piece)
            => CanMake(piece) && piece.Components.TryGet(out Trigger _) && piece.Components.TryGet(out Swappable _) && piece.Components.TryGet(out Health _);

        /// <summary>这两种棋子互换会组合成什么，没有就是 −1。</summary>
        public int ProductOf(int a, int b)
        {
            for (int i = 0; i < Combines.Count; i++) if (Combines[i].Matches(a, b)) return Combines[i].Product;
            return -1;
        }
    }
}
