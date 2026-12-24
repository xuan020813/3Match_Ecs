using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 「整排」「行列十字」是从来源出发的几条直线，碰到带「阻挡爆炸」的就停。攻击结算和寻路选终点都来问这里。
    /// 只看最上层，所以它自己被盖住时不挡。
    /// </summary>
    static class BlastLines
    {
        /// <summary>场上有没有挡得住这种范围的。都没有就不用一条一条地走。</summary>
        public static bool AnyStop(GameState state, AreaShape shape)
        {
            var stopped = Stopped(shape);
            for (int cell = 0; stopped != 0 && cell < state.Board.CellCount; cell++) if (Stops(state, stopped, cell)) return true;
            return false;
        }

        /// <summary>
        /// 从 <paramref name="cells"/> 里去掉哪一条线都到不了的，先后不变，返回还剩几格。
        /// 每一条从来源那一行、那一列出发，往两头走，走到挡住的那一格为止，那一格算到了；起点上就有挡住的，两头都不再走。
        /// </summary>
        /// <param name="cell">中心，和 <see cref="Area.Cells"/> 一样，占多格时是左上角那一格。</param>
        public static int Trim(GameState state, in Area area, int cell, int width, int height, Axes axis, Span<int> cells)
        {
            var board = state.Board;
            int x = board.X(cell), y = board.Y(cell);
            bool cross = area.Shape == AreaShape.LineCross;
            // 并排几条：整排和棋子一样宽，行列十字是「大小」那么宽，中间那条对着来源。
            int left = cross ? x - (area.Size - width) / 2 : x, right = cross ? left + area.Size : x + width;
            int top = cross ? y - (area.Size - height) / 2 : y, bottom = cross ? top + area.Size : y + height;
            Span<bool> reached = stackalloc bool[board.CellCount];
            reached.Clear();
            for (int row = Math.Max(0, top); row < Math.Min(board.Height, bottom) && (cross || axis == Axes.Horizontal); row++)
            {
                Walk(state, area.Shape, x, row, 1, 0, reached);
                Walk(state, area.Shape, x + width - 1, row, -1, 0, reached);
            }
            for (int column = Math.Max(0, left); column < Math.Min(board.Width, right) && (cross || axis == Axes.Vertical); column++)
            {
                Walk(state, area.Shape, column, y, 0, 1, reached);
                Walk(state, area.Shape, column, y + height - 1, 0, -1, reached);
            }
            int count = 0;
            foreach (int at in cells) if (reached[at]) cells[count++] = at;
            return count;
        }

        static void Walk(GameState state, AreaShape shape, int x, int y, int dx, int dy, Span<bool> reached)
        {
            for (; state.Board.Inside(x, y); x += dx, y += dy)
            {
                int cell = state.Board.Cell(x, y);
                reached[cell] = true;
                if (Stops(state, Stopped(shape), cell)) return;
            }
        }

        static bool Stops(GameState state, BlastShapes shape, int cell)
        {
            var top = state.Board.Top(cell);
            return !top.IsNone && state.World.TryGet(top, out BlastStop stop) && (stop.Shapes & shape) != 0;
        }

        /// <summary>这种范围在「阻挡爆炸」里对应哪一项，挡不了的就是 0。</summary>
        static BlastShapes Stopped(AreaShape shape) => shape == AreaShape.Line ? BlastShapes.Line : shape == AreaShape.LineCross ? BlastShapes.LineCross : 0;
    }
}
