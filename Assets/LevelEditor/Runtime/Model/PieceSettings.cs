using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;

namespace Match3.LevelEditor
{
    /// <summary>一颗棋子单独设的那几项：有哪些可以设，读，改，按 R 换方向。</summary>
    static class PieceSettings
    {
        static readonly Directions[] Clockwise = { Directions.Up, Directions.Right, Directions.Down, Directions.Left };

        /// <summary>这种棋子能单独设的，先后和组件一样。</summary>
        public static IEnumerable<(ComponentValue Component, OpeningField Field)> ChoicesOf(PieceDef piece)
            => piece.Components.Values.SelectMany(component => component.Type.Openings, (component, field) => (component, field)).Where(one => HasChoice(one.component, one.field));

        /// <summary>血量最多 1、只有一种颜色的，没有什么可选。总数只给「打空时」放的，藏几颗只给「重新藏」的，别的写了也读不进去。</summary>
        public static bool HasChoice(ComponentValue component, OpeningField field)
        {
            if (component.Boxed is Producer producer) return producer.When == ProduceWhen.Emptied;
            if (component.Boxed is Hides hides && field.Type == typeof(int)) return hides.Next == HideNext.Again;
            object limit = field.LimitOf(component.Boxed);
            if (limit == null) return true;
            if (limit is PieceSet set) return !set.IsEmpty;
            int most = (int)limit;
            return field.Type == typeof(int) ? most > 1 : (most & (most - 1)) != 0;
        }

        /// <summary>没有单独设就是 null。</summary>
        public static object Of(IEnumerable<Opening> settings, OpeningField field) => settings.Where(one => one.Field == field).Select(one => one.Value).FirstOrDefault();

        /// <param name="value">null 是不单独设。</param>
        /// <param name="inner">值是一种棋子时，那一颗自己单独设的。</param>
        public static void Set(List<Opening> settings, OpeningField field, object value, params Opening[] inner)
        {
            settings.RemoveAll(one => one.Field == field);
            if (value != null) settings.Add(new Opening(field, value, inner));
        }

        /// <summary>开局有几点血，没有「血量」就是 0。</summary>
        public static int HealthOf(PieceDef piece, IEnumerable<Opening> settings)
            => !piece.Components.TryGet(out Health health) ? 0 : settings.Where(one => one.Field.Component.Type == typeof(Health)).Select(one => (int)one.Value).DefaultIfEmpty(health.Max).First();

        /// <summary>现在朝哪边，没有「方向-四向」就是 None。没有单独设就是朝上。</summary>
        public static Directions FacingOf(PieceDef piece, IEnumerable<Opening> settings)
            => !piece.Components.TryGet(out PieceDirection _) ? Directions.None : settings.Select(one => one.Value).OfType<Directions>().DefaultIfEmpty(Directions.Up).First();

        /// <summary>按 R 换的是不是这一项。</summary>
        public static bool Turns(OpeningField field) => field.Type == typeof(Directions) || field.Type == typeof(Axes);

        /// <summary>换成下一个方向。四向顺时针转；横竖照卡片上按钮的先后，随机也算一个。没有方向可换就返回 false。</summary>
        public static bool Turn(PieceDef piece, List<Opening> settings)
        {
            var (component, field) = ChoicesOf(piece).FirstOrDefault(one => Turns(one.Field));
            if (field == null) return false;
            if (field.Type == typeof(Directions))
            {
                var next = Clockwise[(Array.IndexOf(Clockwise, FacingOf(piece, settings)) + 1) % Clockwise.Length];
                Set(settings, field, Facing(next));
                return true;
            }
            const int Random = 0;
            var options = Labels.Of(field.Type).Select(label => label.Value).Where(value => field.Allows(component.Boxed, value)).Prepend(Random).ToList();
            int now = Of(settings, field) is object axis ? (int)axis : Random, then = options[(options.IndexOf(now) + 1) % options.Count];
            Set(settings, field, then == Random ? null : (object)then);
            return true;
        }

        /// <summary>朝上就是不单独设。</summary>
        public static object Facing(Directions direction) => direction == Directions.Up ? null : (object)direction;

        /// <summary>刚选「自己写」时填什么：开放的颜色轮着来，加起来正好是开局的血量。</summary>
        public static ColorCounts SpreadCounts(Colors open, int health)
        {
            var colors = LevelDraft.AllColors.Select(color => (Colors)color.Value).Where(color => (open & color) != 0).ToList();
            var counts = new ColorCounts();
            for (int i = 0; i < Math.Max(1, health); i++) counts[colors[i % colors.Count]]++;
            return counts;
        }
    }
}
