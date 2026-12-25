using System.Collections.Generic;
using System.Linq;
using System.Text;
using Match3.Ecs;
using Match3.Game;
using Newtonsoft.Json.Linq;

namespace Match3.Content
{
    /// <summary>
    /// 关卡文件里管补充的几项，怎么读怎么写。
    /// <para>「颜色」平常是一串名字，各种一样多；写成 <c>{ "红": 20, "绿": 10 }</c> 就是各占多少份。</para>
    /// <para>「补充口」和「棋盘」一样大：<c>#</c> 是照「补充」来的补充口，<c>.</c> 不是，别的字符是用「补充表」里那一张的。不写就是每一列最上面那一格。</para>
    /// <para>「补充表」：<c>{ "1": { "挑法": "份数", "棋子": [ { "放": "vase", "份数": 2, "个数": 24, "盘面最少": 1, "盘面最多": 3 } ] } }</c>。
    /// 「放」和图例里一样写。「顺序」每样写「个数」，还可以写「循环」；「概率」每样写「概率」。「盘面最少」「盘面最多」「顺序」里不能写，别的可以不写。</para>
    /// </summary>
    static class RefillFile
    {
        internal const string Entrances = "补充口", Tables = "补充表";
        const string Pick = "挑法", Rounds = "循环", Items = "棋子", Put = "放", Count = "个数", Share = "份数", Chance = "概率", Fewest = "盘面最少", Most = "盘面最多";

        // ---- 颜色 ----

        public static void ReadColors(Reader file, LevelDef level)
        {
            var token = file.Take("颜色");
            if (token == null) return;
            bool shares = token is JObject;
            if (!FieldCodec.TryRead(token, shares ? typeof(ColorCounts) : typeof(Colors), out object value, out string problem)) { file.Error("「颜色」" + problem); return; }
            if (!shares) { level.Colors = (Colors)value; return; }
            var counts = (ColorCounts)value;
            level.Colors = counts.Left;
            if (counts.Total > int.MaxValue) file.Error("「颜色」的份数加起来太大了");
            else if (!Even(counts)) level.ColorShares = counts;
        }

        /// <summary>写了的几种都一样多，等于没有写份数。</summary>
        static bool Even(ColorCounts counts) => Labels.Of(typeof(Colors)).Select(label => counts[(Colors)label.Value]).Where(count => count > 0).Distinct().Count() < 2;

        public static string ColorsOf(LevelDef level)
            => level.ColorShares.Left == Colors.None ? FieldCodec.Write(level.Colors, typeof(Colors)) : FieldCodec.Write(level.ColorShares, typeof(ColorCounts));

        // ---- 读 ----

        public static List<RefillTable> ReadTables(Reader list, IReadOnlyList<PieceDef> pieces)
        {
            var tables = new List<RefillTable>();
            if (list == null) return tables;
            foreach (var key in list.Keys)
            {
                var table = list.Child(key);
                if (table == null) continue;
                if (key.Length != 1 || key[0] == LevelReader.Mark || key[0] == LevelReader.Empty || key[0] == LevelReader.NoCell) list.Error("「" + key + "」要是一个字符，而且不能用 # . 和空格");
                var kind = table.Take(Pick);
                if (kind == null) continue;
                if (!FieldCodec.TryReadOne(kind, out RefillPick pick, out string problem)) { table.Error("「" + Pick + "」" + problem); continue; }
                int rounds = pick == RefillPick.InOrder && table.Peek(Rounds) != null ? table.Int(Rounds, 1) : 1;
                var rows = table.Children(Items);
                table.Done();
                if (rows.Count == 0) table.Error("「" + Items + "」至少要写一样");
                var items = rows.Select(row => ReadItem(row, pick, pieces)).Where(item => item != null).ToList();
                if (items.Sum(item => (long)item.Count) * rounds > int.MaxValue || items.Sum(item => (long)item.Share) > int.MaxValue) table.Error("加起来太大了");
                else if (key.Length == 1) tables.Add(new RefillTable(key[0], pick, items, rounds));
            }
            // 照字符排，这样文件里换个先后，写出来的还一样。
            tables.Sort((a, b) => a.Letter.CompareTo(b.Letter));
            return tables;
        }

        static RefillItem ReadItem(Reader row, RefillPick pick, IReadOnlyList<PieceDef> pieces)
        {
            if (row.Take(Put) == null) return null;
            bool known = LevelReader.TryReadPiece(row, Put, pieces, out int piece, out var openings), ordered = pick == RefillPick.InOrder;
            int count = ordered || (pick == RefillPick.ByShare && row.Peek(Count) != null) ? row.Int(Count, 1) : 0;
            int share = ordered ? 0 : row.Int(pick == RefillPick.ByShare ? Share : Chance, 1);
            if (pick == RefillPick.ByChance && share > 100) row.Error("「" + Chance + "」是百分之几，不能超过 100");
            int fewest = !ordered && row.Peek(Fewest) != null ? row.Int(Fewest, 1) : 0, most = !ordered && row.Peek(Most) != null ? row.Int(Most, 1) : int.MaxValue;
            if (fewest > most) row.Error("「" + Fewest + "」不能比「" + Most + "」大");
            row.Done();
            if (!known) return null;
            if (pieces[piece].Layer != Layer.Main || pieces[piece].Width != 1 || pieces[piece].Height != 1) { row.Error(LevelReader.CannotRefill(pieces[piece])); return null; }
            return new RefillItem(piece, openings, count, share, fewest, most);
        }

        public static void ReadEntrances(Reader file, LevelDef level, string[] grid)
        {
            if (grid == null)
            {
                if (level.Tables.Count > 0) file.Error("写了「" + Tables + "」，就要在「" + Entrances + "」里写哪几格用它");
                return;
            }
            var entrances = new List<Entrance>();
            for (int cell = 0; cell < level.Exists.Length; cell++)
            {
                char letter = grid[cell / level.Width][cell % level.Width];
                if (letter == LevelReader.Empty) continue;
                int table = letter == LevelReader.Mark ? Entrance.NoTable : level.Tables.ToList().FindIndex(one => one.Letter == letter);
                if (table < 0 && letter != LevelReader.Mark) file.Error("「" + Entrances + "」" + LevelReader.At(level, cell) + "的 " + letter + " 在「" + Tables + "」里没有");
                else if (!level.Exists[cell]) file.Error("「" + Entrances + "」标在了" + LevelReader.At(level, cell) + "，那里没有格子");
                else entrances.Add(new Entrance(cell, table));
            }
            if (level.Spawns.Count == 0) file.Error("写了「" + Entrances + "」，「补充」就不能是空的：没有用表的、表里放完了的，都照它补");
            level.Entrances = entrances;
        }

        // ---- 写 ----

        public static void AppendTables(StringBuilder text, LevelDef level, IReadOnlyList<PieceDef> pieces)
        {
            if (level.Tables.Count == 0) return;
            text.Append("  \"" + Tables + "\": {\n").Append(string.Join(",\n", level.Tables.Select(table => "    " + FieldCodec.Quote(table.Letter.ToString()) + ": { \"" + Pick + "\": " + FieldCodec.Write(table.Pick, typeof(RefillPick))
                + (table.Pick == RefillPick.InOrder && table.Rounds > 1 ? Number(Rounds, table.Rounds) : "") + ", \"" + Items + "\": [\n" + string.Join(",\n", table.Items.Select(item => "      " + ItemOf(item, table.Pick, pieces))) + "\n    ] }"))).Append("\n  },\n");
        }

        static string ItemOf(RefillItem item, RefillPick pick, IReadOnlyList<PieceDef> pieces)
            => "{ \"" + Put + "\": " + LevelFile.EntryOf(item.Piece, item.Openings, pieces) + (item.Share > 0 ? Number(pick == RefillPick.ByShare ? Share : Chance, item.Share) : "") + (item.Count > 0 ? Number(Count, item.Count) : "")
                + (item.Fewest > 0 ? Number(Fewest, item.Fewest) : "") + (item.Most < int.MaxValue ? Number(Most, item.Most) : "") + " }";

        static string Number(string name, int value) => ", \"" + name + "\": " + FieldCodec.Write(value, typeof(int));

        /// <summary>「补充口」那张图，没有写就是 null。</summary>
        public static char[] GridOf(LevelDef level)
        {
            if (level.Entrances == null) return null;
            var grid = Enumerable.Repeat(LevelReader.Empty, level.Exists.Length).ToArray();
            foreach (var one in level.Entrances) grid[one.Cell] = one.Table == Entrance.NoTable ? LevelReader.Mark : level.Tables[one.Table].Letter;
            return grid;
        }
    }
}
