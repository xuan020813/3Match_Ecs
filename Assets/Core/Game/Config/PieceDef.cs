using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>一种棋子：每个棋子都有的基础信息，加一张组件清单。</summary>
    public sealed class PieceDef
    {
        public PieceDef(string id, string name, Blueprint components, Layer layer = Layer.Main, int width = 1, int height = 1)
        {
            Id = id;
            Name = name;
            Components = components;
            Layer = layer;
            Width = width;
            Height = height;
        }

        public string Id { get; }
        public string Name { get; }
        public Blueprint Components { get; }
        public Layer Layer { get; }
        /// <summary>朝上时占几格宽。这一颗实际占多大看 <see cref="SizeFacing"/>。</summary>
        public int Width { get; }
        public int Height { get; }

        /// <summary>朝这一边时占几格。朝下和朝上一样，朝左、朝右就横过来，宽和高对调。没有朝向的棋子给 None。</summary>
        public (int Width, int Height) SizeFacing(Directions facing)
            => facing == Directions.Left || facing == Directions.Right ? (Height, Width) : (Width, Height);
    }
}
