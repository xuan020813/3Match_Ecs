using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using Newtonsoft.Json.Linq;

namespace Match3.Content
{
    /// <summary>
    /// 读一个关卡文件。棋盘用文字画：<c>?</c> 随机放「补充」里的棋子，<c>.</c> 是空格，空格字符是没有格子，其他字符查「图例」。
    /// 占多格的棋子写在左上角，其余几格写 <c>.</c>。「覆盖」是盖在上面的另一张，可以不写。
    /// </summary>
    static class LevelReader
    {
        const char Random = '?', Empty = '.', NoCell = ' ';

        public static LevelDef Read(Reader file, string id, IReadOnlyList<PieceDef> pieces)
        {
            file.Text("名字");
            var level = new LevelDef { Id = id, Moves = file.Int("步数", 1) };
            var colors = file.Take("颜色");
            if (colors != null)
            {
                if (FieldCodec.TryRead(colors, typeof(Colors), out object value, out string problem)) level.Colors = (Colors)value;
                else file.Error("「颜色」" + problem);
            }
            level.Spawns = ReadSpawns(file.Child("补充"), pieces);
            var legend = ReadLegend(file.Child("图例", required: false), pieces);
            var main = file.Lines("棋盘");
            var cover = file.Lines("覆盖", required: false);
            file.Done();
            if (main == null) return level;

            level.Height = main.Length;
            level.Width = main[0].Length;
            foreach (var grid in new[] { main, cover })
                if (grid != null && (grid.Length != level.Height || grid.Any(row => row.Length != level.Width)))
                {
                    file.Error("棋盘每一行要一样长，「覆盖」要和「棋盘」一样大");
                    return level;
                }

            level.Exists = string.Concat(main).Select(c => c != NoCell).ToArray();
            var placements = new List<Placement>();
            var random = new List<int>();
            var taken = new bool[Board.LayerCount, level.Width * level.Height];
            Place(file, level, legend, pieces, main, Layer.Main, placements, random, taken);
            if (cover != null) Place(file, level, legend, pieces, cover, Layer.Cover, placements, random, taken);
            foreach (int cell in random) if (taken[(int)Layer.Main, cell]) file.Error(At(level, cell) + "被占多格的棋子盖住了，要写成 .");
            if (random.Count > 0 && level.Spawns.Count == 0) file.Error("棋盘里有 ?，「补充」就不能是空的");
            foreach (int piece in placements.Where(p => p.Traits.Color == Colors.None).Select(p => p.Piece).Concat(level.Spawns.Select(s => s.Piece)).Distinct())
                if (pieces[piece].Components.TryGet(out PieceColor color) && (color.Options & level.Colors) == 0)
                    file.Error("这一关开放的颜色里，没有一种是" + pieces[piece].Name + "能用的");
            level.Placements = placements;
            level.RandomCells = random;
            return level;
        }

        static void Place(Reader file, LevelDef level, Dictionary<char, (int Piece, Traits Traits)> legend, IReadOnlyList<PieceDef> pieces,
            string[] grid, Layer layer, List<Placement> placements, List<int> random, bool[,] taken)
        {
            for (int cell = 0; cell < level.Exists.Length; cell++)
            {
                char letter = grid[cell / level.Width][cell % level.Width];
                if (letter == Empty || letter == NoCell) continue;
                if (letter == Random && layer == Layer.Main) { random.Add(cell); continue; }
                if (!legend.TryGetValue(letter, out var item)) { file.Error(At(level, cell) + "的 " + letter + " 在「图例」里没有"); continue; }
                var piece = pieces[item.Piece];
                if (piece.Layer != layer) { file.Error(At(level, cell) + "的" + piece.Name + "不在这一层"); continue; }
                if (!Take(level, piece, cell, taken)) { file.Error(At(level, cell) + "放不下" + piece.Name + "：出了棋盘，或和别的棋子重叠"); continue; }
                placements.Add(new Placement(item.Piece, cell, item.Traits));
            }
        }

        static bool Take(LevelDef level, PieceDef piece, int cell, bool[,] taken)
        {
            int left = cell % level.Width, top = cell / level.Width;
            if (left + piece.Width > level.Width || top + piece.Height > level.Height) return false;
            for (int y = top; y < top + piece.Height; y++)
                for (int x = left; x < left + piece.Width; x++)
                {
                    int at = y * level.Width + x;
                    if (!level.Exists[at] || taken[(int)piece.Layer, at]) return false;
                    taken[(int)piece.Layer, at] = true;
                }
            return true;
        }

        static string At(LevelDef level, int cell) => "第 " + (cell / level.Width + 1) + " 行第 " + (cell % level.Width + 1) + " 格";

        static List<SpawnWeight> ReadSpawns(Reader list, IReadOnlyList<PieceDef> pieces)
        {
            var spawns = new List<SpawnWeight>();
            if (list == null) return spawns;
            long total = 0;
            foreach (var id in list.Keys)
            {
                int weight = list.Int(id, 1), piece = Find(list, pieces, id);
                if (piece < 0) continue;
                if (pieces[piece].Layer != Layer.Main || pieces[piece].Width != 1 || pieces[piece].Height != 1)
                    list.Error("只能补充棋子层上占 1x1 的棋子，" + pieces[piece].Name + "不行");
                else spawns.Add(new SpawnWeight(piece, weight));
                total += weight;
            }
            if (total > int.MaxValue) list.Error("份数加起来太大了");
            // 按棋子排，这样文件里换个先后不会改变抽到的结果。
            spawns.Sort((a, b) => a.Piece.CompareTo(b.Piece));
            return spawns;
        }

        /// <summary>图例：<c>"B": "bomb"</c>，或指定颜色 <c>"r": { "棋子": "fruit", "颜色": "红" }</c>，「方向」也这样写。</summary>
        static Dictionary<char, (int Piece, Traits Traits)> ReadLegend(Reader list, IReadOnlyList<PieceDef> pieces)
        {
            var legend = new Dictionary<char, (int, Traits)>();
            if (list == null) return legend;
            foreach (var key in list.Keys)
            {
                if (key.Length != 1 || key[0] == Random || key[0] == Empty || key[0] == NoCell)
                {
                    list.Take(key);
                    list.Error("「" + key + "」要是一个字符，而且不能用 ? . 和空格");
                    continue;
                }
                var color = Colors.None;
                var axis = Axes.None;
                string id;
                if (list.Take(key) is JObject)
                {
                    var entry = list.Child(key);
                    id = entry.Text("棋子");
                    var tint = entry.Take("颜色", required: false);
                    var way = entry.Take("方向", required: false);
                    entry.Done();
                    if (tint != null && !FieldCodec.TryReadOne(tint, out color, out string problem)) entry.Error("「颜色」" + problem);
                    if (way != null && !FieldCodec.TryReadOne(way, out axis, out problem)) entry.Error("「方向」" + problem);
                }
                else id = list.Text(key);
                if (id == null) continue;
                int piece = Find(list, pieces, id);
                if (piece < 0) continue;
                if (!new Traits(color).Suits(pieces[piece])) list.Error(pieces[piece].Name + "没有这种颜色");
                else if (!new Traits(axis: axis).Suits(pieces[piece])) list.Error(pieces[piece].Name + "没有这种方向");
                else legend[key[0]] = (piece, new Traits(color, axis));
            }
            return legend;
        }

        static int Find(Reader where, IReadOnlyList<PieceDef> pieces, string id)
        {
            for (int i = 0; i < pieces.Count; i++) if (pieces[i].Id == id) return i;
            where.Error("没有「" + id + "」这个棋子，有的是：" + string.Join("、", pieces.Select(p => p.Id)));
            return -1;
        }
    }
}
