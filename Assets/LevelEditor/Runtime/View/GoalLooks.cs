using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine.UIElements;

namespace Match3.LevelEditor
{
    /// <summary>一条目标写出来的样子：图、名字带着颜色、怎么计。目标面板、收集要求和试玩里的进度都照这一份。</summary>
    sealed class GoalLooks
    {
        static readonly OpeningField ColorField = GameComponents.All.Find(typeof(PieceColor)).Openings.Single();

        readonly LevelFiles files;
        readonly PieceIcons icons;

        public GoalLooks(LevelFiles files, PieceIcons icons)
        {
            this.files = files;
            this.icons = icons;
        }

        public VisualElement Icon(Goal goal, float size) => goal.OfCells ? MarkLooks.Icon(CellMark.Water, size) : Icon(goal.Piece, goal.Colors, size);

        /// <summary>只算一种颜色的，就画那种颜色。</summary>
        public VisualElement Icon(int piece, Colors colors, float size)
        {
            bool one = colors != Colors.None && (colors & (colors - 1)) == 0;
            return icons.Of(files.Pieces[piece], one ? new[] { new Opening(ColorField, colors) } : Array.Empty<Opening>(), size);
        }

        public string NameOf(Goal goal) => goal.OfCells ? KindOf(goal.Kind) : NameOf(goal.Piece, goal.Colors);
        public string NameOf(int piece, Colors colors) => files.Pieces[piece].Name + (colors == Colors.None ? "" : " " + string.Join("、", NamesOf(colors)));

        static IEnumerable<string> NamesOf(Colors colors) => LevelDraft.AllColors.Where(color => (colors & (Colors)color.Value) != 0).Select(color => color.Name);
        public static string KindOf(CountKind kind) => Labels.Of(typeof(CountKind)).Find(label => label.Value == (int)kind).Name;
    }
}
