using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 站在出口上的收走，该补的在出生格补一只。每一轮打完、每次落稳都看一遍，所以换到出口的，下面还能落也先收。
    /// 开局不收：那时还不报数，收走了目标就少一个。
    /// </summary>
    sealed class ExitSystem : IOnAttacksDone, IOnFallen, IOnFirstFall
    {
        const int Never = int.MaxValue;

        public void OnAttacksDone(GameState state)
        {
            if (!state.Opened) return;
            Collect(state);
            Refill(state);
        }

        public bool OnFallen(GameState state) => Collect(state);

        /// <summary>这时自己走上出口的，下面可能空着，要赶在再落一次以前收。</summary>
        public void OnFirstFall(GameState state) => Collect(state);

        /// <summary>有收走的就返回 true。</summary>
        static bool Collect(GameState state)
        {
            bool any = false;
            var exits = state.Config.Level.ExitCells;
            for (int i = 0; i < exits.Count; i++)
            {
                var entity = state.Board.Top(exits[i]);
                if (!ActionSystem.CanSwap(state, entity) || !state.World.TryGet(entity, out ExitCollect collect)) continue;
                if (collect.Refills == YesNo.Yes) state.Owed.Add(state.World.Get<Unit>(entity).Piece);
                state.Events.Add(GameEvent.Exited(entity, exits[i]));
                Counts.Report(state, CountKind.Exited, entity);
                Lifecycle.Leave(state, entity);
                any = true;
            }
            return any;
        }

        /// <summary>欠着的逐个补。够了就不欠了，记到 <see cref="GameState.Enough"/> 里；还差，只是没有地方，就留着，下一轮打完再试。</summary>
        static void Refill(GameState state)
        {
            for (int i = 0; i < state.Owed.Count;)
            {
                int piece = state.Owed[i];
                bool wanted = IsShort(state, piece);
                int cell = wanted ? PickCell(state) : -1;
                if (wanted && cell < 0) { i++; continue; }
                state.Owed.RemoveAt(i);
                if (wanted) BoardActions.Release(state, Entity.None, cell, piece, cell);
                else if (!state.Enough.Contains(piece)) state.Enough.Add(piece);
            }
        }

        /// <summary>目标还差的比场上有的多。没有这样的目标就不用补。</summary>
        static bool IsShort(GameState state, int piece)
        {
            int here = 0;
            for (int i = 0; i < state.World.Count; i++) if (state.World.Get<Unit>(state.World.At(i)).Piece == piece) here++;
            foreach (var progress in state.GoalList)
                if (progress.Goal.Kind == CountKind.Exited && progress.Goal.Piece == piece && progress.Left > here) return true;
            return false;
        }

        /// <summary>在最先挑的那一档里随机一格；一格也没有就是 −1，也不抽随机数。</summary>
        static int PickCell(GameState state)
        {
            var births = state.Config.Level.BirthCells;
            int best = Never, count = 0;
            for (int i = 0; i < births.Count; i++)
            {
                int rank = RankOf(state, births[i]);
                if (rank < best) (best, count) = (rank, 0);
                if (rank == best) count++;
            }
            if (best == Never) return -1;
            int skip = state.Rng.Range(count);
            for (int i = 0; ; i++)
                if (RankOf(state, births[i]) == best && skip-- == 0) return births[i];
        }

        /// <summary>
        /// 先挑空着的和普通棋子，空着的上面盖着东西也算；再挑勾了「不会被换掉」的，补的时候照样顶替它；最后才挑能触发的。
        /// 盖着东西的、别的棋子都不能顶替。
        /// </summary>
        static int RankOf(GameState state, int cell)
        {
            if (state.Board.At(Layer.Main, cell).IsNone) return BeltSystem.KeepsOut(state, cell) ? Never : 0;
            if (BoardActions.CanBeReplaced(state, cell)) return 0;
            var top = state.Board.Top(cell);
            if (!ActionSystem.CanSwap(state, top)) return Never;
            if (state.World.TryGet(top, out PieceColor color) && color.Matchable == YesNo.Yes) return 1;
            return state.World.Has<Trigger>(top) ? 2 : Never;
        }
    }
}
