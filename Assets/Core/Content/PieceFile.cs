using System.Collections.Generic;
using System.Linq;
using System.Text;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Content
{
    /// <summary>把棋子写成内容文件。内容文件都由它生成，不手写；读由 <see cref="ContentPack"/> 负责。</summary>
    public static class PieceFile
    {
        /// <param name="pieces">参数里选的棋子，指的是它在这里排第几个。没有选别的棋子就不用给。</param>
        public static string Write(PieceDef piece, IReadOnlyList<PieceDef> pieces = null)
        {
            var text = new StringBuilder("{\n");
            text.Append("  \"名字\": ").Append(FieldCodec.Quote(piece.Name)).Append(",\n");
            text.Append("  \"占格\": \"").Append(piece.Width).Append('x').Append(piece.Height).Append("\",\n");
            text.Append("  \"层\": ").Append(FieldCodec.Write(piece.Layer, typeof(Layer))).Append(",\n");
            return text.Append("  \"组件\": ").Append(WriteComponents(piece.Components, IdsOf(pieces))).Append("}\n").ToString();
        }

        /// <summary>一张组件清单，一行一个，包括最后的换行。</summary>
        internal static string WriteComponents(Blueprint components, IReadOnlyList<string> ids)
        {
            var lines = components.Values.Select(component =>
            {
                var fields = component.Type.Fields.Where(f => !f.IsOmitted(component.Boxed)).Select(f => FieldCodec.Quote(f.Name) + ": " + FieldCodec.Write(f.Get(component.Boxed), f.Type, f.One, ids)).ToArray();
                return "\n    " + FieldCodec.Quote(component.Type.Name) + ": " + (fields.Length == 0 ? "{}" : "{ " + string.Join(", ", fields) + " }");
            }).ToArray();
            return "{" + string.Join(",", lines) + (lines.Length == 0 ? "}\n" : "\n  }\n");
        }

        /// <summary>这份文件有什么问题；没有问题就是空的。</summary>
        /// <param name="pieces">它用到的别的棋子至少要在里面。</param>
        public static IReadOnlyList<string> Check(string text, string id, IReadOnlyList<PieceDef> pieces = null)
        {
            var errors = new List<string>();
            var reader = Reader.Open(text, id, errors);
            if (reader == null) return errors;
            var piece = PieceReader.Read(reader, id, IdsOf(pieces));
            PieceReader.CheckReferences(piece, pieces, reader.Error);
            return errors;
        }

        internal static string[] IdsOf(IReadOnlyList<PieceDef> pieces) => pieces == null ? new string[0] : pieces.Select(piece => piece.Id).ToArray();
    }
}
