using System;

namespace Match3.Game
{
    /// <summary>
    /// 组件参数：到了时候怎么办。不变、离场，或者变成哪一种棋子，选一个。
    /// 内容文件里写 "不变"、"离场"，或者棋子的编号；资产里存的是对那种棋子的引用。
    /// </summary>
    public readonly struct Fate
    {
        public const string StaysName = "不变", LeavesName = "离场";

        readonly int number;   // 0 是不变，1 是离场，再往后是哪种棋子，从 2 数

        Fate(int number) { this.number = number; }

        public static Fate Stays => default;
        public static Fate Leaves => new Fate(1);
        /// <summary>没有选棋子就是不变。</summary>
        public static Fate Turns(PieceRef into) => into.IsNone ? default : new Fate(into.Index + 2);

        public bool IsStay => number == 0;
        public bool IsLeave => number == 1;
        /// <summary>变成哪一种，不是要变的就是没有选。</summary>
        public PieceRef Into => PieceRef.To(Math.Max(number - 2, -1));
    }
}
