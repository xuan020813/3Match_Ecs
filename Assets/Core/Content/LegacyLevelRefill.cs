using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Game;

namespace Match3.Content
{
    /// <summary>从哪几格补充，各用哪一张表。</summary>
    static class LegacyRefill
    {
        const string Letters = "123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
        /// <summary>上面的用完了，就从这个汉字往后拿。</summary>
        const char MoreLetters = '\u4E00';

        public static void Fill(LevelDef level, LegacyFile file, LegacyPieces made, LegacyLost lost)
        {
            var uses = new SortedDictionary<int, LegacyTable>();
            // 一格里两种都有的，带表的那种算数。同一个号的表写了两遍，用前面那张。
            foreach (var old in file.Pieces.Where(old => old.Code == LegacyCode.Entrance || old.Code == LegacyCode.TableEntrance).OrderBy(old => old.Code))
                uses[old.Y * file.Width + old.X] = old[LegacyPiece.Group] == 0 ? file.Ratios : file.Tables.Find(table => table.Id == old[LegacyPiece.Group]);

            var order = new List<LegacyTable>();
            var tables = new List<RefillTable>();
            foreach (var old in uses.Values.Where(table => table != null).Distinct().OrderBy(table => table == file.Ratios).ThenBy(table => table.Id))
            {
                var items = old.Pick == RefillPick.InOrder && old.Rounds < 1 ? new List<RefillItem>() : old.Items.Select(item => ItemFrom(item, old.Pick, made, lost)).Where(item => item != null).ToList();
                if (items.Count == 0) continue;   // 什么都放不出来，和没有表一样
                char letter = tables.Count < Letters.Length ? Letters[tables.Count] : (char)(MoreLetters + tables.Count);
                order.Add(old);
                tables.Add(new RefillTable(letter, old.Pick, items, old.Pick == RefillPick.InOrder ? old.Rounds : 1));
            }
            level.Tables = tables;

            var tops = Enumerable.Range(0, level.Exists.Length).Where(cell => level.Exists[cell] && !Enumerable.Range(0, cell / level.Width).Any(row => level.Exists[row * level.Width + cell % level.Width]));
            if (tables.Count == 0 && uses.Keys.SequenceEqual(tops)) return;   // 和不写一样
            level.Entrances = uses.Select(use => new Entrance(use.Key, order.IndexOf(use.Value))).ToList();   // 没有这张表是 −1，就是 NoTable
        }

        /// <returns>放不出来的、补不了的是 null。</returns>
        static RefillItem ItemFrom(LegacyTableItem old, RefillPick pick, LegacyPieces made, LegacyLost lost)
        {
            int count = old.Count, share = old.Share, fewest = old.Fewest, most = Math.Max(old.Fewest, old.Most);
            switch (pick)
            {
                case RefillPick.InOrder:
                    if (count < 1) return null;
                    (share, fewest, most) = (0, 0, int.MaxValue);
                    break;
                case RefillPick.ByShare:
                    if (count == 0 || share < 1 || most < 1) return null;
                    count = Math.Max(0, count);   // 不限
                    break;
                default:
                    if ((share < 1 && fewest == 0) || most < 1) return null;
                    if (share < 1) (share, most) = (100, fewest);   // 只在不到「盘面最少」时补，等于一定中，到了那么多就不中
                    (count, share) = (0, Math.Min(100, share));
                    break;
            }
            var piece = old.Piece == null ? null : made.Convert(old.Piece);
            if (piece == null) return null;
            if (piece.Def.Layer == Layer.Main && piece.Def.Width == 1 && piece.Def.Height == 1) return new RefillItem(piece.Index, piece.Openings, count, share, fewest, most);
            lost.Add("补充表里的棋子", LevelReader.CannotRefill(piece.Def) + "，去掉了", old.Piece);
            return null;
        }
    }
}
