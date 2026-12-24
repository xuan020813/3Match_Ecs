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
        /// 照 <see cref="Area.Arms"/> 一条一条往外走，走到挡住的那一格为止，那一格算到了；起点上就有挡住的，两头都不再走。
        /// </summary>
        /// <param name="cell">从哪一格出发，占多格的是左上角。</param>
        public static int Trim(GameState state, int cell, in AttackStart start, Span<int> cells)
        {
            var stopped = Stopped(start.Area.Shape);
            Span<bool> reached = stackalloc bool[state.Board.CellCount];
            reached.Clear();
            foreach (var (first, step, length) in start.Area.Arms(state.Board, cell, Math.Max(1, start.Width), Math.Max(1, start.Height), start.Axis))
                for (int i = 0; i < length; i++)
                {
                    reached[first + i * step] = true;
                    if (Stops(state, stopped, first + i * step)) break;
                }
            int count = 0;
            foreach (int at in cells) if (reached[at]) cells[count++] = at;
            return count;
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
