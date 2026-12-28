using System.Collections.Generic;
using System.Linq;
using Match3.Game;

namespace Match3.Content
{
    /// <summary>把棋盘规则写成内容文件。和棋子一样都由它生成，不手写。</summary>
    public static class RulesFile
    {
        /// <param name="pieces">规则里的棋子编号，指的是它在这里排第几个。</param>
        public static string Write(BoardRules rules, IReadOnlyList<PieceDef> pieces)
            => "{\n  \"匹配\": " + List(rules.Matches.Select(rule => Match(rule, pieces)))
               + ",\n  \"替换\": " + List(rules.Replaces.Select(rule => Replace(rule, pieces)))
               + ",\n  \"组合\": " + List(rules.Combines.Select(rule => Combine(rule, pieces)))
               + ",\n  \"胜利秀\": " + List(rules.Show.Select(rule => Show(rule, pieces))) + "\n}\n";

        /// <summary>这份文件有什么问题；没有问题就是空的。</summary>
        public static IReadOnlyList<string> Check(string text, IReadOnlyList<PieceDef> pieces)
        {
            var errors = new List<string>();
            var reader = Reader.Open(text, ContentPack.Rules, errors);
            if (reader != null) RulesReader.Read(reader, pieces);
            return errors;
        }

        static string Match(MatchRule rule, IReadOnlyList<PieceDef> pieces)
        {
            var shape = rule.Shape.Variants[0];
            var lines = Enumerable.Range(0, shape.Height).Select(y =>
                FieldCodec.Quote(string.Concat(Enumerable.Range(0, shape.Width).Select(x => shape.Cells.Contains((x, y)) ? '#' : '.'))));
            string text = "\"形状\": [" + string.Join(", ", lines) + "], \"可旋转\": " + Flag(rule.Shape.Rotate) + ", \"可镜像\": " + Flag(rule.Shape.Mirror);
            if (rule.Product == MatchRule.Nothing) return text;
            text += ", \"生成\": " + Id(rule.Product, pieces);
            if (rule.Axis != Axes.None) text += ", \"方向\": " + FieldCodec.Write(rule.Axis, typeof(Axes), one: true);
            return text + ", \"立即触发\": " + Flag(rule.Trigger);
        }

        static string Replace(in ReplaceRule rule, IReadOnlyList<PieceDef> pieces)
            => "\"key\": " + FieldCodec.Quote(rule.Key) + ", \"棋子\": " + Id(rule.From, pieces) + ", \"换成\": " + Id(rule.To, pieces);

        static string Combine(in CombineRule rule, IReadOnlyList<PieceDef> pieces)
            => "\"棋子\": [" + Id(rule.A, pieces) + ", " + Id(rule.B, pieces) + "], \"生成\": " + Id(rule.Product, pieces);

        static string Show(in ShowRule rule, IReadOnlyList<PieceDef> pieces)
            => "\"棋子\": " + Id(rule.Piece, pieces) + (rule.Axis == Axes.None ? "" : ", \"方向\": " + FieldCodec.Write(rule.Axis, typeof(Axes), one: true)) + ", \"份数\": " + rule.Share;

        static string List(IEnumerable<string> rows)
        {
            var lines = rows.Select(row => "\n    { " + row + " }").ToArray();
            return lines.Length == 0 ? "[]" : "[" + string.Join(",", lines) + "\n  ]";
        }

        static string Id(int piece, IReadOnlyList<PieceDef> pieces) => FieldCodec.Quote(pieces[piece].Id);
        static string Flag(bool on) => on ? "true" : "false";
    }
}
