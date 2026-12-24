using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Match3.Game
{
    /// <summary>
    /// 组件参数里选的几种棋子。存的是它们在 <see cref="GameConfig.Pieces"/> 里排第几个，内容文件里写成一串编号。
    /// 也用来限制能单独设成哪几种，见 <see cref="PieceRef"/>。
    /// </summary>
    public struct PieceSet
    {
        /// <summary>最多认得多少种棋子。不够了就在下面多加几个 int。</summary>
        public const int Most = 256;

#pragma warning disable CS0169   // 只当成一排 int 来读写
        int a, b, c, d, e, f, g, h;   // 每一位是一种棋子
#pragma warning restore CS0169

        /// <summary>没有选的跳过。</summary>
        public static PieceSet Of(IEnumerable<PieceRef> pieces)
        {
            var set = new PieceSet();
            foreach (var piece in pieces)
            {
                if (piece.IsNone) continue;
                if (piece.Index >= Most) throw new ArgumentOutOfRangeException(nameof(pieces), "棋子最多 " + Most + " 种。");
                set.Words[piece.Index / 32] |= 1 << piece.Index % 32;
            }
            return set;
        }

        /// <param name="piece">在棋子列表里排第几个。</param>
        public bool Has(int piece) => piece >= 0 && piece < Most && (Words[piece / 32] & 1 << piece % 32) != 0;

        /// <summary>一种也没有选。</summary>
        public bool IsEmpty
        {
            get
            {
                foreach (int word in Words) if (word != 0) return false;
                return true;
            }
        }

        /// <summary>有哪几种，从小到大。</summary>
        public List<int> ToList()
        {
            var pieces = new List<int>();
            for (int i = 0; i < Most; i++) if (Has(i)) pieces.Add(i);
            return pieces;
        }

        Span<int> Words => MemoryMarshal.Cast<PieceSet, int>(MemoryMarshal.CreateSpan(ref this, 1));
    }
}
