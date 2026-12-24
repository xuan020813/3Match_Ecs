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
                    if (FieldCodec.TryRead(token, field.Type, out object value, out string problem, field.Min, field.Max, field.One, field.Except)) field.Set(component, value);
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

            if (piece.Components.TryGet(out PieceColor color) && color.Matchable == YesNo.Yes
                && piece.Components.TryGet(out Health health) && (health.Takes & DamageKinds.Match) == 0)
                file.Error("「颜色」勾了「可匹配」，「血量」的「吃哪类伤害」就要选「匹配」，不然它不会参与匹配");

            if (piece.Components.TryGet(out Trigger trigger))
            {
                if (trigger.OnClick == YesNo.No && trigger.OnSwap == YesNo.No) file.Error("「触发」的「点击时」和「交换时」至少要勾一个");
                if (trigger.OnSwap == YesNo.Yes && !piece.Components.Has(GameComponents.All.Get<Swappable>())) file.Error("「触发」勾了「交换时」，就需要「可交换」");
            }
            if (piece.Components.TryGet(out Explosion explosion) && !explosion.Area.CanCenterOn(piece.Width, piece.Height))
                file.Error("「爆炸」的范围 " + explosion.Area + " 没法以占 " + piece.Width + "x" + piece.Height + " 的棋子为中心，两边差一格");
            if (piece.Components.TryGet(out Seek seek) && !seek.Area.CanCenterOn(1, 1))
                file.Error("「寻路」的伤害范围 " + seek.Area + " 没法以一格为中心，大小要是单数");
            foreach (var (component, area) in new[] { ("爆炸", explosion.Area), ("寻路", seek.Area) })
                if (area.NeedsAxis && !piece.Components.Has(GameComponents.All.Get<PieceAxis>())) file.Error("「" + component + "」的范围选了「" + area + "」，就需要「方向-横竖」");
        }
    }
}
