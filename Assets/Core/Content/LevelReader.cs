using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Newtonsoft.Json.Linq;

namespace Match3.Content
{
    /// <summary>
    /// 读一个关卡文件。棋盘用文字画：<c>?</c> 随机放「补充」里的棋子，<c>.</c> 是空格，空格字符是没有格子，其他字符查「图例」。
    /// 占多格的棋子写在左上角，其余几格写 <c>.</c>。「覆盖」是盖在上面的另一张，「地面」是铺在下面的另一张，都可以不写。
    /// </summary>
    static class LevelReader
    {
        internal const char Random = '?', Empty = '.', NoCell = ' ';

        public static LevelDef Read(Reader file, string id, IReadOnlyList<PieceDef> pieces)
        {
            var level = new LevelDef { Id = id, Name = file.Text("名字"), Moves = file.Int("步数", 1) };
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
            var ground = file.Lines("地面", required: false);
            file.Done();
            if (main == null) return level;

            level.Height = main.Length;
            level.Width = main[0].Length;
            foreach (var grid in new[] { main, cover, ground })
                if (grid != null && (grid.Length != level.Height || grid.Any(row => row.Length != level.Width)))
                {
                    file.Error("棋盘每一行要一样长，「覆盖」「地面」要和「棋盘」一样大");
                    return level;
                }

            level.Exists = string.Concat(main).Select(c => c != NoCell).ToArray();
            var placements = new List<Placement>();
            var random = new List<int>();
            var taken = Place(file, level, legend, pieces, main, Layer.Main, placements, random);
            if (cover != null) Place(file, level, legend, pieces, cover, Layer.Cover, placements, random);
            if (ground != null) Place(file, level, legend, pieces, ground, Layer.Ground, placements, random);
            foreach (int cell in random) if (taken[cell]) file.Error(At(level, cell) + "被占多格的棋子盖住了，要写成 .");
            if (random.Count > 0 && level.Spawns.Count == 0) file.Error("棋盘里有 ?，「补充」就不能是空的");
            foreach (int piece in placements.Where(p => p.Openings.All(opening => opening.Field.Component.Type != typeof(PieceColor))).Select(p => p.Piece).Concat(level.Spawns.Select(s => s.Piece)).Distinct())
                if (pieces[piece].Components.TryGet(out PieceColor color) && (color.Options & level.Colors) == 0)
                    file.Error("这一关开放的颜色里，没有一种是" + pieces[piece].Name + "能用的");
            level.Placements = placements;
            level.RandomCells = random;
            return level;
        }

        /// <returns>这一层里哪些格子有棋子，包括占多格的盖住的。</returns>
        static bool[] Place(Reader file, LevelDef level, Dictionary<char, Placement> legend, IReadOnlyList<PieceDef> pieces,
            string[] grid, Layer layer, List<Placement> placements, List<int> random)
        {
            var taken = new bool[level.Exists.Length];
            for (int cell = 0; cell < level.Exists.Length; cell++)
            {
                char letter = grid[cell / level.Width][cell % level.Width];
                if (letter == Empty || letter == NoCell) continue;
                if (letter == Random && layer == Layer.Main) { random.Add(cell); continue; }
                if (!legend.TryGetValue(letter, out var item)) { file.Error(At(level, cell) + "的 " + letter + " 在「图例」里没有"); continue; }
                var piece = pieces[item.Piece];
                if (piece.Layer != layer) { file.Error(At(level, cell) + "的" + piece.Name + "不在这一层"); continue; }
                if (!Take(level, piece, cell, taken)) { file.Error(At(level, cell) + "放不下" + piece.Name + "：出了棋盘，或和别的棋子重叠"); continue; }
                placements.Add(new Placement(item.Piece, cell, item.Openings.ToArray()));
            }
            return taken;
        }

        static bool Take(LevelDef level, PieceDef piece, int cell, bool[] taken)
        {
            int left = cell % level.Width, top = cell / level.Width;
            if (left + piece.Width > level.Width || top + piece.Height > level.Height) return false;
            for (int y = top; y < top + piece.Height; y++)
                for (int x = left; x < left + piece.Width; x++)
                {
                    int at = y * level.Width + x;
                    if (!level.Exists[at] || taken[at]) return false;
                    taken[at] = true;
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

        /// <summary>
        /// 图例：<c>"B": "bomb"</c>，或者单独设几项 <c>"r": { "棋子": "fruit", "开局颜色": "红" }</c>。
        /// 能设哪些，看它的组件上标了哪些 <see cref="OpeningAttribute"/>。读出来的还没有放到哪一格。
        /// </summary>
        static Dictionary<char, Placement> ReadLegend(Reader list, IReadOnlyList<PieceDef> pieces)
        {
            var legend = new Dictionary<char, Placement>();
            if (list == null) return legend;
            foreach (var key in list.Keys)
            {
                if (key.Length != 1 || key[0] == Random || key[0] == Empty || key[0] == NoCell)
                {
                    list.Take(key);
                    list.Error("「" + key + "」要是一个字符，而且不能用 ? . 和空格");
                    continue;
                }
                var openings = new List<Opening>();
                string id;
                if (list.Take(key) is JObject)
                {
                    var entry = list.Child(key);
                    id = entry.Text("棋子");
                    foreach (var field in GameComponents.All.Types.SelectMany(type => type.Openings))
                    {
                        var token = entry.Take(field.Name, required: false);
                        if (token == null) continue;
                        if (FieldCodec.TryRead(token, field.Type, out object value, out string problem, min: 1, one: true)) openings.Add(new Opening(field, (int)value));
                        else entry.Error("「" + field.Name + "」" + problem);
                    }
                    entry.Done();
                }
                else id = list.Text(key);
                if (id == null) continue;
                int piece = Find(list, pieces, id);
                if (piece < 0) continue;
                foreach (var opening in openings)
                    if (!pieces[piece].Components.Allows(opening)) list.Error(WhyNot(pieces[piece], opening.Field));
                legend[key[0]] = new Placement(piece, 0, openings.ToArray());
            }
            return legend;
        }

        static string WhyNot(PieceDef piece, OpeningField field)
        {
            var component = piece.Components.Values.FirstOrDefault(value => value.Type == field.Component);
            if (component == null) return piece.Name + "没有「" + field.Component.Name + "」，不能写「" + field.Name + "」";
            int most = field.LimitOf(component.Boxed);
            return piece.Name + "的「" + field.Name + "」" + (field.Type == typeof(int) ? "要在 1 到 " + most + " 之间"
                : "能选的有：" + string.Join("、", Labels.Of(field.Type).Where(label => (label.Value & most) != 0).Select(label => label.Name)));
        }

        static int Find(Reader where, IReadOnlyList<PieceDef> pieces, string id)
        {
            for (int i = 0; i < pieces.Count; i++) if (pieces[i].Id == id) return i;
            where.Error("没有「" + id + "」这个棋子，有的是：" + string.Join("、", pieces.Select(p => p.Id)));
            return -1;
        }
    }
}
