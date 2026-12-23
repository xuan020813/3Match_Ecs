using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 下落：每一列里，能掉的棋子落到下面的空格，中间没有格子的地方直接穿过去。
    /// 不能掉的棋子、被盖住的棋子会挡住上面的。只往正下方掉，不往斜边滑。
    /// </summary>
    sealed class FallSystem
    {
        public void Run(GameState state)
        {
            var board = state.Board;
            for (int x = 0; x < board.Width; x++)
            {
                int landing = NextUp(board, x, board.Height);   // 下一个能落脚的格子在第几行
                for (int y = landing; y >= 0; y = NextUp(board, x, y))
                {
                    int cell = board.Cell(x, y);
                    var top = board.Top(cell);
                    if (top.IsNone) continue;
                    if (!CanFall(state, top)) { landing = NextUp(board, x, y); continue; }
                    if (landing != y) Move(state, top, cell, board.Cell(x, landing));
                    landing = NextUp(board, x, landing);
                }
            }
        }

        static bool CanFall(GameState state, Entity entity)
        {
            var unit = state.World.Get<Unit>(entity);
            return unit.Layer == Layer.Main && unit.IsSingleCell && state.World.Has<Fallable>(entity);
        }

        static void Move(GameState state, Entity entity, int from, int to)
        {
            ref var unit = ref state.World.Get<Unit>(entity);
            state.Board.Take(unit);
            unit.Cell = to;
            state.Board.Put(entity, unit);
            state.Events.Add(GameEvent.Fell(entity, from, to));
        }

        /// <summary>这一列里，第 <paramref name="y"/> 行上面最近的一个存在的格子在第几行；没有就是 −1。</summary>
        static int NextUp(Board board, int x, int y)
        {
            do y--; while (y >= 0 && !board.Exists(board.Cell(x, y)));
            return y;
        }
    }
}
