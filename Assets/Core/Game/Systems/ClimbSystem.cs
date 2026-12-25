using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>往上走。挡住了就算走过了，不留着，也不让给下一只。</summary>
    sealed class ClimbSystem : IOnCounted, IOnAttacksDone, IOnFirstFall
    {
        public void OnCounted(GameState state, in Counted counted)
        {
            if (counted.Kind == CountKind.Cleared) state.Cleared[counted.Piece]++;
        }

        public void OnAttacksDone(GameState state)
        {
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                if (!state.World.Has<Climb>(entity)) continue;
                int cell = state.World.Get<Unit>(entity).Cell, from = state.Input.From, to = state.Input.To;
                state.World.Get<Climb>(entity).Before = (cell == from ? to : cell == to ? from : cell) + 1;   // 玩家刚换过来的，算换以前的格
            }
            for (int piece = 0; piece < state.Cleared.Length; piece++)
            {
                if (!state.Config.Pieces[piece].Components.TryGet(out Climb climb) || climb.When != ClimbTime.EachCleared) continue;
                int steps = state.Cleared[climb.Cleared.Index];
                var highest = steps > 0 ? HighestOf(state, piece) : Entity.None;
                while (!highest.IsNone && steps-- > 0) Step(state, highest);
            }
            Array.Clear(state.Cleared, 0, state.Cleared.Length);
        }

        /// <summary>从上往下轮：上面的先走开，紧挨在下面的才好接着走。走过的到了前面，不会再轮到。</summary>
        public void OnFirstFall(GameState state)
        {
            for (int cell = 0; cell < state.Board.CellCount; cell++)
            {
                var entity = state.Board.Top(cell);
                if (!entity.IsNone && state.World.TryGet(entity, out Climb climb) && climb.When == ClimbTime.EachTurn && climb.Before > 0
                    && state.Board.Y(cell) <= state.Board.Y(climb.Before - 1)) Step(state, entity);
            }
        }

        /// <summary>同类里最上面、最左边那一只。被盖着的不算。</summary>
        static Entity HighestOf(GameState state, int piece)
        {
            for (int cell = 0; cell < state.Board.CellCount; cell++)
            {
                var entity = state.Board.Top(cell);
                if (!entity.IsNone && state.World.Get<Unit>(entity).Piece == piece) return entity;
            }
            return Entity.None;
        }

        /// <summary>走一格。上面没有格子就停在这里；盖着东西的、只容得下指定棋子的，空着也不进去。</summary>
        static void Step(GameState state, Entity entity)
        {
            int to = state.World.Get<Unit>(entity).Cell - state.Board.Width;
            while (to >= 0 && GoesPast(state, to)) to -= state.Board.Width;
            if (to < 0 || !state.Board.Exists(to)) return;
            var above = state.Board.Top(to);
            if (above.IsNone)
            {
                if (!BeltSystem.KeepsOut(state, to)) BoardActions.Move(state, stackalloc[] { (entity, to) });
            }
            else if (ActionSystem.CanSwap(state, above)) BoardActions.Exchange(state, entity, above);
        }

        /// <summary>往上走时一次越过去的：直落时也穿得过去的下落通道。</summary>
        static bool GoesPast(GameState state, int cell)
        {
            Entity cover = state.Board.At(Layer.Cover, cell), piece = state.Board.At(Layer.Main, cell);
            return !piece.IsNone && state.World.Has<Passage>(piece) && (cover.IsNone || state.World.Has<LooseCover>(cover));
        }
    }
}
