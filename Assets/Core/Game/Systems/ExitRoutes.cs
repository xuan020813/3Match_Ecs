using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 寻路的「间接推进」看哪些格：打掉那里的，能让还没有完成的「到出口」目标近一步。掉着走的，是它以后会落过的每一格；
    /// 消除指定棋子才往上走的，是那种棋子所在的格。每回合自己往上走的不看：下面打空了，它反而离得更远。
    /// </summary>
    static class ExitRoutes
    {
        /// <param name="kind">飞过去的是哪类伤害。这一类打不开的格，就当作永远挡着。</param>
        public static void Mark(GameState state, DamageKinds kind, Span<bool> cells)
        {
            cells.Clear();
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                if (!state.World.Has<ExitCollect>(entity) || !state.World.Has<Fallable>(entity) || state.World.Has<Climb>(entity)) continue;
                var unit = state.World.Get<Unit>(entity);
                if (!unit.OnBoard || !IsWanted(state, entity, unit.Piece)) continue;
                for (int cell = Next(state, kind, unit.Cell); cell >= 0; cell = Next(state, kind, cell)) cells[cell] = true;
            }
            foreach (var progress in state.GoalList)
            {
                if (progress.Goal.Kind != CountKind.Exited || progress.Done) continue;
                if (!state.Config.Pieces[progress.Goal.Piece].Components.TryGet(out Climb climb) || climb.When != ClimbTime.EachCleared) continue;
                for (int cell = 0; cell < cells.Length; cell++)
                {
                    var top = state.Board.Top(cell);
                    if (!top.IsNone && state.World.Get<Unit>(top).Piece == climb.Cleared.Index) cells[cell] = true;
                }
            }
        }

        /// <summary>还有目标等着它到出口。「清除全部」的，它还在就是没有完成。</summary>
        static bool IsWanted(GameState state, Entity entity, int piece)
        {
            foreach (var progress in state.GoalList)
                if (progress.Goal.Kind == CountKind.Exited && (progress.Goal.IsAll || !progress.Done) && progress.Goal.Covers(piece, Traits.Of(state.World, entity).Color)) return true;
            return false;
        }

        /// <summary>从这一格往下，下一步落到哪一格，走不动了就是 −1。和 <see cref="FallSystem"/> 一样先直后斜；现在占着的，只要会让开或者打得开，就算过得去。</summary>
        static int Next(GameState state, DamageKinds kind, int cell)
        {
            var board = state.Board;
            int below = cell + board.Width;
            while (IsWay(board, below) && IsPassage(state, below)) below += board.Width;
            if (IsWay(board, below) && !Bars(state, kind, below)) return below;
            for (int side = -1; side <= 1; side += 2)
            {
                int x = board.X(cell) + side, y = board.Y(cell) + 1;
                if (board.Inside(x, y) && IsWay(board, board.Cell(x, y)) && !IsPassage(state, board.Cell(x, y)) && !Bars(state, kind, board.Cell(x, y))) return board.Cell(x, y);
            }
            return -1;
        }

        /// <summary>从上面进得来：有格子，也不是补充口，那里一空出来就补上了。</summary>
        static bool IsWay(Board board, int cell) => board.Exists(cell) && !board.IsEntrance(cell);

        /// <summary>直落时穿过去，不停在这里。</summary>
        static bool IsPassage(GameState state, int cell)
        {
            var main = state.Board.At(Layer.Main, cell);
            return !main.IsNone && state.World.Has<Passage>(main);
        }

        /// <summary>永远落不进去：占着这一格的，或者压在上面的，自己不会让开，也打不开。</summary>
        static bool Bars(GameState state, DamageKinds kind, int cell)
        {
            Entity main = state.Board.At(Layer.Main, cell), cover = state.Board.At(Layer.Cover, cell);
            return BeltSystem.KeepsOut(state, cell)
                || (!main.IsNone && !state.World.Has<Fallable>(main) && !SeekSystem.IsWorthHitting(state, main, kind))
                || (!cover.IsNone && !state.World.Has<LooseCover>(cover) && !SeekSystem.IsWorthHitting(state, cover, kind));
        }
    }
}
