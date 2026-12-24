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

    /// <summary>棋盘规则：棋子之间的关系。棋子自己是什么样，写在它的组件里。</summary>
    public sealed class BoardRules
    {
        public BoardRules(IReadOnlyList<MatchRule> matches, IReadOnlyList<CombineRule> combines = null, IReadOnlyList<ReplaceRule> replaces = null)
        {
            Matches = matches;
            Combines = combines ?? new CombineRule[0];
            Replaces = replaces ?? new ReplaceRule[0];
        }

        /// <summary>越靠前越优先：一组匹配里同时有好几个形状时，只按最前面的那一行生成。</summary>
        public IReadOnlyList<MatchRule> Matches { get; }
        public IReadOnlyList<CombineRule> Combines { get; }
        /// <summary>越靠前越优先：几行都符合时，用最前面的那一行。一种棋子只换一次，换出来的不会再换。</summary>
        public IReadOnlyList<ReplaceRule> Replaces { get; }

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
            Matches.Select(rule => rule.Product == MatchRule.Nothing ? rule
                : new MatchRule(rule.Shape, to[rule.Product], rule.Trigger, new Traits(axis: rule.Axis).For(pieces[to[rule.Product]]).Axis)).ToArray(),
            Combines.Select(rule => new CombineRule(rule.A, rule.B, to[rule.Product])).ToArray(), Replaces);

        /// <summary>能不能由匹配或组合生成：要能正好放进棋子层的一格。</summary>
        public static bool CanMake(PieceDef piece) => piece.Layer == Layer.Main && piece.Width == 1 && piece.Height == 1;

        /// <summary>这两种棋子互换会组合成什么，没有就是 −1。</summary>
        public int ProductOf(int a, int b)
        {
            for (int i = 0; i < Combines.Count; i++) if (Combines[i].Matches(a, b)) return Combines[i].Product;
            return -1;
        }
    }
}
