using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.LevelEditor
{
    /// <summary>补充表里每一样要填的一个数。</summary>
    sealed class TableColumn
    {
        public string Name, Tip;
        public int Least = 1, Most = TableTools.MostNumber;
        /// <summary>等于这个数就是「不限」，null 是没有「不限」。</summary>
        public int? Unlimited;
        public Func<RefillItem, int> Of;
        public Func<RefillItem, int, RefillItem> With;
    }

    /// <summary>改补充表。表和里面的每一样都不能改，改就是换一份；换出来的总是读得进的。</summary>
    static class TableTools
    {
        /// <summary>界面上最多填到这么大。</summary>
        public const int MostNumber = 9999;

        static readonly TableColumn
            Count = new TableColumn { Name = "个数", Tip = "一轮里连着放几颗", Of = item => item.Count, With = (item, count) => Copy(item, count: count) },
            AtMost = new TableColumn { Name = "个数", Tip = "一共最多放几颗，用这张表的补充口一起算。清空就是不限", Unlimited = 0, Of = item => item.Count, With = (item, count) => Copy(item, count: count) },
            Share = new TableColumn { Name = "份数", Tip = "占几份，份数越多越常见", Of = item => item.Share, With = (item, share) => Copy(item, share: share) },
            Chance = new TableColumn { Name = "%", Tip = "轮到它时，百分之几补它", Most = 100, Of = item => item.Share, With = (item, share) => Copy(item, share: share) },
            Fewest = new TableColumn { Name = "最少", Tip = "盘面上不到这么多颗，就先补它", Least = 0, Of = item => item.Fewest, With = (item, fewest) => Copy(item, fewest: fewest, most: Mathf.Max(item.Most, fewest)) },
            Most = new TableColumn { Name = "最多", Tip = "盘面上有这么多颗，就不补它。清空就是不限", Unlimited = int.MaxValue, Of = item => item.Most, With = (item, most) => Copy(item, most: most, fewest: Mathf.Min(item.Fewest, most)) };

        /// <summary>这种挑法要填哪几个数。别的数关卡文件里不能写。</summary>
        public static IReadOnlyList<TableColumn> ColumnsOf(RefillPick pick)
            => pick == RefillPick.InOrder ? new[] { Count } : pick == RefillPick.ByShare ? new[] { Share, AtMost, Fewest, Most } : new[] { Chance, Fewest, Most };

        /// <summary>能不能补充：棋子层上占一格的才行，读关卡时也会查。</summary>
        public static bool CanRefill(PieceDef piece) => piece.Layer == Layer.Main && piece.Width == 1 && piece.Height == 1;

        /// <summary>再加一样时先填的数。</summary>
        public static RefillItem NewItem(int piece, RefillPick pick) => Fit(new RefillItem(piece), pick, 1);

        public static RefillTable With(RefillTable table, IEnumerable<RefillItem> items) => new RefillTable(table.Letter, table.Pick, items.ToArray(), table.Rounds);
        public static RefillTable Repeated(RefillTable table, int rounds) => new RefillTable(table.Letter, table.Pick, table.Items, rounds);

        /// <summary>换一种挑法。份数换成概率时照占的比例算，概率换成份数时数不变。</summary>
        public static RefillTable Picking(RefillTable table, RefillPick pick)
        {
            if (pick == table.Pick) return table;
            long total = table.Items.Sum(item => (long)item.Share);
            int ShareOf(RefillItem item) => item.Share == 0 ? 1 : pick == RefillPick.ByChance ? (int)Math.Round(100.0 * item.Share / total) : item.Share;
            return new RefillTable(table.Letter, pick, table.Items.Select(item => Fit(item, pick, Mathf.Max(1, ShareOf(item)))).ToArray());
        }

        /// <summary>这种挑法用不到的数去掉，非写不可的补上。</summary>
        static RefillItem Fit(RefillItem item, RefillPick pick, int share)
            => pick == RefillPick.InOrder ? new RefillItem(item.Piece, item.Openings, count: Mathf.Max(1, item.Count))
                : new RefillItem(item.Piece, item.Openings, pick == RefillPick.ByShare ? item.Count : 0, share, item.Fewest, item.Most);

        public static RefillItem Copy(RefillItem item, IReadOnlyList<Opening> openings = null, int? count = null, int? share = null, int? fewest = null, int? most = null)
            => new RefillItem(item.Piece, openings ?? item.Openings, count ?? item.Count, share ?? item.Share, fewest ?? item.Fewest, most ?? item.Most);
    }
}
