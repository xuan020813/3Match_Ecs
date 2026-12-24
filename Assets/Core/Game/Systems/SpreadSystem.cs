using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>蔓延。每一种各长各的，一种一回合只长一颗。之后连消里打掉的不影响：那时已经长过了。</summary>
    sealed class SpreadSystem : IOnCounted, IOnFirstFall
    {
        /// <summary>每一颗都记下来，剩下哪一颗都知道这回合少过同类。</summary>
        public void OnCounted(GameState state, in Counted counted)
        {
            if (counted.Kind != CountKind.Cleared || !state.World.Has<Spread>(counted.Entity)) return;
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                if (state.World.Get<Unit>(entity).Piece == counted.Piece) state.World.Get<Spread>(entity).LostAt = state.StepCount + 1;
            }
        }

        public void OnFirstFall(GameState state)
        {
            for (int piece = 0; piece < state.Config.Pieces.Count; piece++)
                if (state.Config.Pieces[piece].Components.TryGet(out Spread _) && !LostOne(state, piece) && !Grow(state, piece, upDown: true)) Grow(state, piece, upDown: false);
        }

        static bool LostOne(GameState state, int piece)
        {
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                if (state.World.Get<Unit>(entity).Piece == piece && state.World.Get<Spread>(entity).LostAt == state.StepCount + 1) return true;
            }
            return false;
        }

        /// <summary>挨着同类的里面随机换一颗。一颗也没有就返回 false，也不抽随机数。</summary>
        /// <param name="upDown">看上下挨着的，还是左右挨着的。</param>
        static bool Grow(GameState state, int piece, bool upDown)
        {
            int count = 0;
            for (int cell = 0; cell < state.Board.CellCount; cell++) if (SourceOf(state, piece, cell, upDown) >= 0) count++;
            if (count == 0) return false;
            int skip = state.Rng.Range(count);
            for (int cell = 0; ; cell++)
            {
                int from = SourceOf(state, piece, cell, upDown);
                if (from < 0 || skip-- > 0) continue;
                BoardActions.Release(state, state.Board.At(Layer.Main, from), from, piece, cell);
                return true;
            }
        }

        /// <summary>这一格能从哪一格长过来，不能就是 −1。同类自己被盖着也照样长。</summary>
        static int SourceOf(GameState state, int piece, int cell, bool upDown)
        {
            if (!BoardActions.CanBeReplaced(state, cell)) return -1;
            int x = state.Board.X(cell), y = state.Board.Y(cell);
            for (int side = -1; side <= 1; side += 2)
            {
                int nearX = upDown ? x : x + side, nearY = upDown ? y + side : y;
                if (!state.Board.Inside(nearX, nearY)) continue;
                int near = state.Board.Cell(nearX, nearY);
                var entity = state.Board.At(Layer.Main, near);
                if (!entity.IsNone && state.World.Get<Unit>(entity).Piece == piece) return near;
            }
            return -1;
        }
    }
}
