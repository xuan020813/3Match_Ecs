using System;
using Match3.Ecs;

namespace Match3.Game
{
    public enum AreaShape
    {
        [Label("单格")] Cell,
        [Label("方形")] Square,
        [Label("十字")] Cross,
        [Label("整行")] Row,
        [Label("整列")] Column,
    }

    /// <summary>以一个棋子或一格为中心的一片，例如方形 5。</summary>
    [Serializable]
    public struct Area
    {
        public Area(AreaShape shape, int size = 1) { Shape = shape; Size = size; }

        public AreaShape Shape;
        /// <summary>宽和高是几格，只有方形和十字用得到。</summary>
        public int Size;

        public bool HasSize => Shape == AreaShape.Square || Shape == AreaShape.Cross;

        /// <summary>能不能让占 <paramref name="width"/>x<paramref name="height"/> 的棋子正好在正中间。</summary>
        public bool CanCenterOn(int width, int height) => !HasSize || (Size - width) % 2 == 0 && (Size - height) % 2 == 0;

        /// <summary>盖住的格子，从上到下、从左到右，不包括棋盘外的。返回一共几格。</summary>
        /// <param name="cell">中心；占多格时是左上角那一格。</param>
        public int Cells(Board board, int cell, int width, int height, Span<int> cells)
        {
            int x = board.X(cell), y = board.Y(cell);
            int left = x, right = x + width, top = y, bottom = y + height;
            if (HasSize)
            {
                left -= (Size - width) / 2;
                top -= (Size - height) / 2;
                right = left + Size;
                bottom = top + Size;
            }
            if (Shape == AreaShape.Row) { left = 0; right = board.Width; }
            if (Shape == AreaShape.Column) { top = 0; bottom = board.Height; }

            int count = 0;
            for (int row = Math.Max(0, top); row < Math.Min(board.Height, bottom); row++)
                for (int column = Math.Max(0, left); column < Math.Min(board.Width, right); column++)
                {
                    bool arm = row >= y && row < y + height || column >= x && column < x + width;
                    if (Shape == AreaShape.Cross && !arm) continue;
                    if (board.Exists(board.Cell(column, row))) cells[count++] = board.Cell(column, row);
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
