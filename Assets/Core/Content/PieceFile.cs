using System.Collections.Generic;
using System.Linq;
using System.Text;
using Match3.Game;

namespace Match3.Content
{
    /// <summary>把棋子写成内容文件。内容文件都由它生成，不手写；读由 <see cref="ContentPack"/> 负责。</summary>
    public static class PieceFile
    {
        public static string Write(PieceDef piece)
        {
            var text = new StringBuilder("{\n");
            text.Append("  \"名字\": ").Append(FieldCodec.Quote(piece.Name)).Append(",\n");
            text.Append("  \"占格\": \"").Append(piece.Width).Append('x').Append(piece.Height).Append("\",\n");
            text.Append("  \"层\": ").Append(FieldCodec.Write(piece.Layer, typeof(Layer))).Append(",\n");
            text.Append("  \"组件\": {");
            var lines = piece.Components.Values.Select(component =>
            {
                var fields = component.Type.Fields.Select(f => FieldCodec.Quote(f.Name) + ": " + FieldCodec.Write(f.Get(component.Boxed), f.Type, f.One)).ToArray();
                return "\n    " + FieldCodec.Quote(component.Type.Name) + ": " + (fields.Length == 0 ? "{}" : "{ " + string.Join(", ", fields) + " }");
            }).ToArray();
            text.Append(string.Join(",", lines)).Append(lines.Length == 0 ? "}\n" : "\n  }\n");
            return text.Append("}\n").ToString();
        }

        /// <summary>这份文件有什么问题；没有问题就是空的。</summary>
        public static IReadOnlyList<string> Check(string text, string id)
        {
            var errors = new List<string>();
            var reader = Reader.Open(text, id, errors);
            if (reader != null) PieceReader.Read(reader, id);
            return errors;
        }
    }
}
