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
        public int Width { get; }
        public int Height { get; }
    }
}
