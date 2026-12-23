using System.Collections.Generic;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Content
{
    /// <summary>读一个棋子文件。</summary>
    static class PieceReader
    {
        public static PieceDef Read(Reader file, string id)
        {
            string name = file.Text("名字");
            if (!FieldCodec.TryReadSize(file.Text("占格"), out int width, out int height)) file.Error("「占格」要写成 1x1 这样");
            var layer = Layer.Main;
            var layerText = file.Take("层");
            if (layerText != null)
            {
                if (FieldCodec.TryRead(layerText, typeof(Layer), out object value, out string problem)) layer = (Layer)value;
                else file.Error("「层」" + problem);
            }
            var components = ReadComponents(file.Child("组件"));
            file.Done();

            var piece = new PieceDef(id, name, components, layer, width, height);
            Check(file, piece);
            return piece;
        }

        static Blueprint ReadComponents(Reader list)
        {
            var values = new List<ComponentValue>();
            if (list == null) return new Blueprint(values);
            foreach (var name in list.Keys)
            {
                var type = GameComponents.All.Find(name);
                if (type == null || type.Type == typeof(Unit)) { list.Error("没有「" + name + "」这个组件"); continue; }
                var card = list.Child(name);
                if (card == null) continue;
                object component = type.NewBoxed();
                foreach (var field in type.Fields)
                {
                    var token = card.Take(field.Name);
                    if (token == null) continue;
                    if (FieldCodec.TryRead(token, field.Type, out object value, out string problem, field.Min, field.Max)) field.Set(component, value);
                    else card.Error("「" + field.Name + "」" + problem);
                }
                card.Done();
                values.Add(type.ToValue(component));
            }
            return new Blueprint(values);
        }

        static void Check(Reader file, PieceDef piece)
        {
            foreach (var (component, missing) in piece.Components.MissingRequirements())
                file.Error("「" + component.Name + "」需要「" + missing.Name + "」");

            bool simple = piece.Layer == Layer.Main && piece.Width == 1 && piece.Height == 1;
            foreach (var type in new[] { GameComponents.All.Get<Swappable>(), GameComponents.All.Get<Fallable>() })
                if (!simple && piece.Components.Has(type)) file.Error("「" + type.Name + "」现在只支持棋子层上占 1x1 的棋子");

            if (piece.Components.TryGet(out AttackOnDeath attack)
                && ((attack.Area.Width - piece.Width) % 2 != 0 || (attack.Area.Height - piece.Height) % 2 != 0))
                file.Error("「死亡时攻击」的范围 " + attack.Area + " 没法以占 " + piece.Width + "x" + piece.Height + " 的棋子为中心，宽和高各差一格");
        }
    }
}
