using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>棋子在哪一层。同一格里数字大的在上面，先挨打。</summary>
    public enum Layer
    {
        [Label("棋子层")] Main = 0,
        [Label("覆盖层")] Cover = 1,
    }

    /// <summary>
    /// 每个棋子都有的基础信息：是哪种棋子、在哪一格、哪一层、占几格。由棋盘填写，不出现在棋子的组件清单里。
    /// 占多格时，<see cref="Cell"/> 是左上角那一格。
    /// </summary>
    [Component("基础信息")]
    public struct Unit
    {
        public int Piece;
        public int Cell;
        public Layer Layer;
        public int Width;
        public int Height;

        public bool IsSingleCell => Width == 1 && Height == 1;
    }
}
