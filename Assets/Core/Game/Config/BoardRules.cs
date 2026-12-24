using System.Collections.Generic;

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

    /// <summary>棋盘规则：棋子之间的关系。棋子自己是什么样，写在它的组件里。</summary>
    public sealed class BoardRules
    {
        public BoardRules(IReadOnlyList<MatchRule> matches, IReadOnlyList<CombineRule> combines = null)
        {
            Matches = matches;
            Combines = combines ?? new CombineRule[0];
        }

        /// <summary>越靠前越优先：一组匹配里同时有好几个形状时，只按最前面的那一行生成。</summary>
        public IReadOnlyList<MatchRule> Matches { get; }
        public IReadOnlyList<CombineRule> Combines { get; }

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
