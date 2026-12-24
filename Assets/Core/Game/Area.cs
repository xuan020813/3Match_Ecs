using System;
using Match3.Ecs;

namespace Match3.Game
{
    public enum AreaShape
    {
        [Label("单格")] Cell,
        [Label("方形")] Square,
        [Label("十字")] Cross,
        /// <summary>到两头的边为止的一整排，横着还是竖着看棋子的 <see cref="PieceAxis"/>。</summary>
        [Label("整排")] Line,
        /// <summary>一整行加一整列，和方向无关。</summary>
        [Label("行列十字")] LineCross,
        [Label("全盘")] Board,
        /// <summary>从棋子前面一格起，直到棋盘边，和棋子一样宽，不包括它自己。前面是哪边看棋子的 <see cref="PieceDirection"/>。</summary>
        [Label("向前一排")] Ahead,
    }

    /// <summary>以一个棋子或一格为中心的一片，例如方形 5。</summary>
    [Serializable]
    public struct Area
    {
        public Area(AreaShape shape, int size = 1) { Shape = shape; Size = size; }

        public AreaShape Shape;
        /// <summary>方形和十字的宽和高，或行列十字的一条有几格宽。别的用不到。</summary>
        public int Size;

        public bool HasSize => Shape == AreaShape.Square || Shape == AreaShape.Cross || Shape == AreaShape.LineCross;
        /// <summary>要有「方向-横竖」才知道打哪里。</summary>
        public bool NeedsAxis => Shape == AreaShape.Line;
        /// <summary>要有「方向-四向」才知道打哪里。</summary>
        public bool NeedsDirection => Shape == AreaShape.Ahead;

        /// <summary>能不能让占 <paramref name="width"/>x<paramref name="height"/> 的棋子正好在正中间。</summary>
        public bool CanCenterOn(int width, int height) => !HasSize || (Size - width) % 2 == 0 && (Size - height) % 2 == 0;

        /// <summary>盖住的格子，从上到下、从左到右，不包括棋盘外的。「向前一排」是从近到远。返回一共几格。</summary>
        /// <param name="cell">中心；占多格时是左上角那一格。</param>
        /// <param name="axis">「整排」往哪边。</param>
        /// <param name="direction">「向前一排」往哪边。</param>
        public int Cells(Board board, int cell, int width, int height, Axes axis, Span<int> cells, Directions direction = Directions.None)
        {
            int x = board.X(cell), y = board.Y(cell);
            if (Shape == AreaShape.Ahead) return CellsAhead(board, x, y, width, height, direction, cells);
            int left = x, right = x + width, top = y, bottom = y + height;
            if (HasSize)
            {
                left -= (Size - width) / 2;
                top -= (Size - height) / 2;
                right = left + Size;
                bottom = top + Size;
            }
            // 十字的两条和棋子一样宽，行列十字的两条是「大小」那么宽。
            var (armLeft, armRight, armTop, armBottom) = Shape == AreaShape.LineCross ? (left, right, top, bottom) : (x, x + width, y, y + height);
            bool cross = Shape == AreaShape.Cross || Shape == AreaShape.LineCross;
            bool all = Shape == AreaShape.Board || Shape == AreaShape.LineCross;
            if (all || Shape == AreaShape.Line && axis == Axes.Horizontal) { left = 0; right = board.Width; }
            if (all || Shape == AreaShape.Line && axis == Axes.Vertical) { top = 0; bottom = board.Height; }

            int count = 0;
            for (int row = Math.Max(0, top); row < Math.Min(board.Height, bottom); row++)
                for (int column = Math.Max(0, left); column < Math.Min(board.Width, right); column++)
                {
                    if (cross && (row < armTop || row >= armBottom) && (column < armLeft || column >= armRight)) continue;
                    if (board.Exists(board.Cell(column, row))) cells[count++] = board.Cell(column, row);
                }
            return count;
        }

        /// <summary>一步一步往前走，每一步都是棋子那么宽的一条，走到整条都出了棋盘。</summary>
        static int CellsAhead(Board board, int x, int y, int width, int height, Directions direction, Span<int> cells)
        {
            var (dx, dy) = direction.Step();
            if (dx == 0 && dy == 0) return 0;
            int count = 0;
            // 走的那一边的边线：往右、往下是最末一列、一行，往左、往上是第一列、一行。
            for (int left = dx > 0 ? x + width : x + dx, top = dy > 0 ? y + height : y + dy; board.Inside(left, top); left += dx, top += dy)
                for (int side = 0; side < (dx != 0 ? height : width); side++)
                {
                    int column = left + (dx != 0 ? 0 : side), row = top + (dx != 0 ? side : 0);
                    if (board.Inside(column, row) && board.Exists(board.Cell(column, row))) cells[count++] = board.Cell(column, row);
                }
            return count;
        }

        public override string ToString()
        {
            foreach (var (name, value) in Labels.Of(typeof(AreaShape)))
                if (value == (int)Shape) return HasSize ? name + " " + Size : name;
            return "";
        }
    }
}
