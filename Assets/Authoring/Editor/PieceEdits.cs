using System.Collections.Generic;
using System.Diagnostics;

namespace Match3.Authoring.Editor
{
    /// <summary>
    /// 每个棋子一共改过几次，有没有存盘。要翻遍预制体和外观里的全部组件，棋子多了很慢，所以记下来：
    /// 正在编辑的那个每次排版都看，其余的趁窗口空闲轮着看，在别处改了它们，过一会儿才看得出来。
    /// </summary>
    sealed class PieceEdits
    {
        readonly Dictionary<PieceAsset, (int Version, bool Unsaved)> known = new Dictionary<PieceAsset, (int, bool)>();
        int next;   // 轮到第几个

        public int VersionOf(PieceAsset piece) => Of(piece).Version;

        public bool IsUnsaved(PieceAsset piece) => Of(piece).Unsaved;

        (int Version, bool Unsaved) Of(PieceAsset piece)
        {
            if (!known.TryGetValue(piece, out var one)) known[piece] = one = PieceLibrary.EditsOf(piece);
            return one;
        }

        /// <summary>存过盘，或者工程里有东西变了，全部重新看。</summary>
        public void Forget() => known.Clear();

        /// <summary>重新看这一个，返回和记着的是不是不一样。</summary>
        public bool Look(PieceAsset piece)
        {
            var now = PieceLibrary.EditsOf(piece);
            bool changed = !known.TryGetValue(piece, out var last) || last != now;
            known[piece] = now;
            return changed;
        }

        /// <summary>接着上次的往下看，看满一圈，或者花了这么多毫秒就停。返回有没有哪个变了。</summary>
        public bool LookOn(IReadOnlyList<PieceAsset> pieces, double milliseconds)
        {
            bool changed = false;
            var spent = Stopwatch.StartNew();
            for (int i = 0; i < pieces.Count && spent.Elapsed.TotalMilliseconds < milliseconds; i++)
            {
                next = (next + 1) % pieces.Count;
                if (pieces[next] != null) changed |= Look(pieces[next]);
            }
            return changed;
        }
    }
}
