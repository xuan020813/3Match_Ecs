using System.Collections.Generic;
using System.Linq;
using System.Text;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Content
{
    /// <summary>把关卡写成内容文件，和 <see cref="LevelReader"/> 反过来。图例里的字符自动分配，谁先出现谁先拿。</summary>
    public static class LevelFile
    {
        const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
        /// <summary>上面的用完了，就从这个汉字往后拿，有两万多个。</summary>
        const char MoreLetters = '\u4E00';

        /// <param name="pieces">全部棋子，关卡里说的第几个就是在这里排第几个。</param>
        public static string Write(LevelDef level, IReadOnlyList<PieceDef> pieces)
        {
            var legend = new List<string>();
            var main = level.Exists.Select(exists => exists ? LevelReader.Empty : LevelReader.NoCell).ToArray();
            var cover = Enumerable.Repeat(LevelReader.Empty, main.Length).ToArray();
            var ground = (char[])cover.Clone();
            foreach (int cell in level.RandomCells) main[cell] = LevelReader.Random;
            foreach (var placement in level.Placements.OrderBy(p => pieces[p.Piece].Layer).ThenBy(p => p.Cell))
            {
                string entry = EntryOf(placement.Piece, placement.Openings, pieces);
                int at = legend.IndexOf(entry);
                if (at < 0) { at = legend.Count; legend.Add(entry); }
                var layer = pieces[placement.Piece].Layer;
                (layer == Layer.Main ? main : layer == Layer.Cover ? cover : ground)[placement.Cell] = LetterOf(at);
            }

            var text = new StringBuilder("{\n");
            text.Append("  \"名字\": ").Append(FieldCodec.Quote(level.Name)).Append(",\n");
            text.Append("  \"步数\": ").Append(FieldCodec.Write(level.Moves, typeof(int))).Append(",\n");
            text.Append("  \"颜色\": ").Append(RefillFile.ColorsOf(level)).Append(",\n");
            var spawns = level.Spawns.Select(spawn => FieldCodec.Quote(pieces[spawn.Piece].Id) + ": " + FieldCodec.Write(spawn.Weight, typeof(int))).ToArray();
            text.Append("  \"补充\": ").Append(spawns.Length == 0 ? "{}" : "{ " + string.Join(", ", spawns) + " }").Append(",\n");
            RefillFile.AppendTables(text, level, pieces);
            if (legend.Count > 0)
                text.Append("  \"图例\": {\n").Append(string.Join(",\n", legend.Select((entry, at) => "    " + FieldCodec.Quote(LetterOf(at).ToString()) + ": " + entry))).Append("\n  },\n");
            if (level.Goals.Count > 0)
                text.Append("  \"目标\": [\n").Append(string.Join(",\n", level.Goals.Select(goal => "    " + GoalOf(goal, pieces)))).Append("\n  ],\n");
            if (level.Groups.Count > 0)
                text.Append("  \"组\": [\n").Append(string.Join(",\n", level.Groups.Select(group => "    " + GroupOf(group, pieces)))).Append("\n  ],\n");
            AppendGrid(text, "棋盘", main, level.Width);
            foreach (var (name, letters) in new[] { ("覆盖", cover), ("地面", ground) })
                if (letters.Any(letter => letter != LevelReader.Empty)) AppendGrid(text.Append(",\n"), name, letters, level.Width);
            foreach (var (name, cells) in new[] { (LevelReader.Exits, level.ExitCells), (LevelReader.Births, level.BirthCells), (LevelReader.Waters, level.WaterCells) })
            {
                if (cells.Count == 0) continue;
                var marks = Enumerable.Repeat(LevelReader.Empty, main.Length).ToArray();
                foreach (int cell in cells) marks[cell] = LevelReader.Mark;
                AppendGrid(text.Append(",\n"), name, marks, level.Width);
            }
            if (RefillFile.GridOf(level) is char[] entrances) AppendGrid(text.Append(",\n"), RefillFile.Entrances, entrances, level.Width);
            return text.Append("\n}\n").ToString();
        }

        /// <summary>
        /// 读一个关卡，哪里不对都写进 <paramref name="errors"/>。有错的关卡不能玩，返回的只是读得出来的那些，给关卡编辑器修它用；
        /// 连棋盘都读不出来就返回 null。
        /// </summary>
        public static LevelDef Read(string text, string id, IReadOnlyList<PieceDef> pieces, List<string> errors)
        {
            var reader = Reader.Open(text, id, errors);
            var level = reader == null ? null : LevelReader.Read(reader, id, pieces);
            return level?.Exists == null ? null : level;
        }

        static char LetterOf(int at) => at < Letters.Length ? Letters[at] : (char)(MoreLetters + at - Letters.Length);

        /// <summary>什么都没有单独设的只写编号。里面装着另一颗的，那一颗也这样写。</summary>
        internal static string EntryOf(int piece, IReadOnlyList<Opening> openings, IReadOnlyList<PieceDef> pieces)
        {
            string id = FieldCodec.Quote(pieces[piece].Id);
            if (openings.Count == 0) return id;
            var set = openings.OrderBy(opening => LevelReader.Fields.IndexOf(opening.Field)).Select(opening => ", " + FieldCodec.Quote(opening.Field.Name) + ": "
                + (opening.Value is PieceRef inside ? EntryOf(inside.Index, opening.Inner, pieces) : FieldCodec.Write(opening.Value, opening.Field.Type, one: true)));
            return "{ \"棋子\": " + id + string.Concat(set) + " }";
        }

        static string GoalOf(Goal goal, IReadOnlyList<PieceDef> pieces)
            => (goal.OfCells ? "{ " : "{ \"棋子\": " + FieldCodec.Quote(pieces[goal.Piece].Id) + ", ") + (goal.Colors == Colors.None ? "" : "\"颜色\": " + FieldCodec.Write(goal.Colors, typeof(Colors)) + ", ")
                + "\"计\": " + FieldCodec.Write(goal.Kind, typeof(CountKind)) + ", \"数量\": " + (goal.IsAll ? FieldCodec.Quote(LevelReader.All) : FieldCodec.Write(goal.Count, typeof(int))) + " }";

        static string GroupOf(GroupGoal group, IReadOnlyList<PieceDef> pieces)
        {
            var collects = group.Collects.Select(collect => "{ \"棋子\": " + FieldCodec.Quote(pieces[collect.Piece].Id)
                + (collect.Color == Colors.None ? "" : ", \"颜色\": " + FieldCodec.Write(collect.Color, typeof(Colors), one: true)) + ", \"数量\": " + FieldCodec.Write(collect.Count, typeof(int)) + " }");
            return "{ \"组号\": " + FieldCodec.Write(group.Group, typeof(int)) + ", \"收集\": [ " + string.Join(", ", collects) + " ] }";
        }

        static void AppendGrid(StringBuilder text, string name, char[] letters, int width)
        {
            var rows = Enumerable.Range(0, letters.Length / width).Select(y => "    " + FieldCodec.Quote(new string(letters, y * width, width)));
            text.Append("  \"").Append(name).Append("\": [\n").Append(string.Join(",\n", rows)).Append("\n  ]");
        }
    }
}
