using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>
    /// 棋盘规则：什么形状会消、消了生成什么，开局带着什么 key 就换掉哪种棋子，哪两个棋子能组合，赢了以后胜利秀里放什么。在棋子窗口左边列表的最上面打开。
    /// <para>只在编辑器里用。保存时导出成内容文件 rules.json，游戏和后端读的是导出的那份，见 <see cref="RulesExport"/>。</para>
    /// </summary>
    public sealed class BoardRulesAsset : ScriptableObject
    {
        public const string Path = "Assets/Settings/BoardRules.asset";

        /// <summary>匹配表的一行。</summary>
        [Serializable]
        public sealed class MatchRow
        {
            /// <summary>涂在格子上的样子，<c>#</c> 是形状里的格子。</summary>
            public string[] shape = { "###" };
            public bool rotate = true;
            public bool mirror;
            /// <summary>空的就是只消除。</summary>
            public PieceAsset product;
            /// <summary>生成的是横是竖。None 是随机，不分横竖的棋子也是它。</summary>
            public Axes axis;
            public bool trigger;
        }

        /// <summary>替换表的一行。</summary>
        [Serializable]
        public sealed class ReplaceRow
        {
            public string key = "";
            public PieceAsset from, to;
        }

        /// <summary>组合表的一行。</summary>
        [Serializable]
        public sealed class CombineRow
        {
            public PieceAsset first, second, product;
        }

        /// <summary>胜利秀的一行。</summary>
        [Serializable]
        public sealed class ShowRow
        {
            public PieceAsset piece;
            /// <summary>放的是横是竖。None 是随机，不分横竖的棋子也是它。</summary>
            public Axes axis;
            public int share = 1;
        }

        [SerializeField] List<MatchRow> matches = new List<MatchRow>();
        [SerializeField] List<ReplaceRow> replaces = new List<ReplaceRow>();
        [SerializeField] List<CombineRow> combines = new List<CombineRow>();
        [SerializeField] List<ShowRow> show = new List<ShowRow>();

        public IReadOnlyList<MatchRow> Matches => matches;
        public IReadOnlyList<ReplaceRow> Replaces => replaces;
        public IReadOnlyList<CombineRow> Combines => combines;
        public IReadOnlyList<ShowRow> Show => show;

        /// <summary>
        /// 核心认识的规则。棋子编号是它在 <paramref name="pieces"/> 里排第几个。
        /// 没填好的行跳过，原因记在 <paramref name="problems"/> 里；这样填到一半时，预览照样能用别的行。
        /// </summary>
        public BoardRules ToRules(IReadOnlyList<PieceAsset> pieces, List<string> problems)
        {
            var made = new List<MatchRule>();
            for (int i = 0; i < matches.Count; i++)
            {
                var row = matches[i];
                string where = "匹配第 " + (i + 1) + " 行：";
                int product = MatchRule.Nothing;
                if (!PieceAsset.IsUnset(row.product)) product = Find(row.product, pieces, where + "生成的棋子", problems, toMake: true);
                try { made.Add(new MatchRule(new MatchShape(row.shape, row.rotate, row.mirror), product, product >= 0 && row.trigger,
                    product >= 0 ? row.axis & AxesOf(row.product) : Axes.None)); }
                catch (ArgumentException e) { problems.Add(where + e.Message); }
            }

            var replaced = new List<ReplaceRule>();
            for (int i = 0; i < replaces.Count; i++)
            {
                var row = replaces[i];
                string where = "替换第 " + (i + 1) + " 行：";
                if (PieceAsset.IsUnset(row.from) || PieceAsset.IsUnset(row.to)) { problems.Add(where + "两个棋子都要选"); continue; }
                int from = Find(row.from, pieces, where + "原来的棋子", problems, toMake: true), to = Find(row.to, pieces, where + "换成的棋子", problems, toMake: true);
                if (from >= 0 && to >= 0) replaced.Add(new ReplaceRule(row.key, from, to));
            }

            var combined = new List<CombineRule>();
            for (int i = 0; i < combines.Count; i++)
            {
                var row = combines[i];
                string where = "组合第 " + (i + 1) + " 行：";
                if (new[] { row.first, row.second, row.product }.Any(PieceAsset.IsUnset)) { problems.Add(where + "三个棋子都要选"); continue; }
                int a = Find(row.first, pieces, where + "左边的棋子", problems), b = Find(row.second, pieces, where + "右边的棋子", problems);
                int product = Find(row.product, pieces, where + "组合成的棋子", problems, toMake: true);
                if (a >= 0 && b >= 0 && product >= 0) combined.Add(new CombineRule(a, b, product));
            }

            var shown = new List<ShowRule>();
            for (int i = 0; i < show.Count; i++)
            {
                var row = show[i];
                string where = "胜利秀第 " + (i + 1) + " 行：";
                if (PieceAsset.IsUnset(row.piece)) { problems.Add(where + "要选一个棋子"); continue; }
                if (row.share < 1) { problems.Add(where + "份数至少是 1"); continue; }
                int piece = Find(row.piece, pieces, where + "放的棋子", problems, toMake: true);
                if (piece >= 0) shown.Add(new ShowRule(piece, row.share, row.axis & AxesOf(row.piece)));
            }
            return new BoardRules(made, combined, replaced, show: shown);
        }

        /// <summary>这个棋子可以是哪几个方向，不分横竖就是 None。</summary>
        public static Axes AxesOf(PieceAsset piece) => piece != null && piece.ToDef().Components.TryGet(out PieceAxis axis) ? axis.Options : Axes.None;

        static int Find(PieceAsset piece, IReadOnlyList<PieceAsset> pieces, string what, List<string> problems, bool toMake = false)
        {
            if (piece == null) { problems.Add(what + "已经被删掉了"); return -1; }
            for (int i = 0; i < pieces.Count; i++)
            {
                if (pieces[i] != piece) continue;
                if (!toMake || BoardRules.CanMake(piece.ToDef())) return i;
                problems.Add(what + "「" + piece.DisplayName + "」要在棋子层上占 1x1");
                return -1;
            }
            problems.Add(what + "「" + piece.DisplayName + "」自己还没配好");
            return -1;
        }
    }
}
