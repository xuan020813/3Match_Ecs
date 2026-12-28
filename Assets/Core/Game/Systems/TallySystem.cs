using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 替外面数数，数什么见 <see cref="Tally"/>，数到几个在 <see cref="GameState.Tallies"/> 里。
    /// <para>只数数，不动棋盘，也不算进校验码：数不数，同样的操作结果都一样。胜利秀里消掉的、合成的照样算。</para>
    /// </summary>
    sealed class TallySystem : IOnCounted, IOnMerged
    {
        public void OnCounted(GameState state, in Counted counted)
        {
            if (counted.Kind != CountKind.Cleared || counted.Replaced) return;
            var tallies = state.Config.Tallies;
            for (int i = 0; i < tallies.Count; i++)
                Add(state, tallies[i], tallies[i].OfCleared(state.Config.Pieces[counted.Piece], counted.Color), counted.Entity, counted.Cell);
        }

        public void OnMerged(GameState state, Entity made)
        {
            if (!state.Opened) return;   // 开局里发生的不算，和报数一样
            var unit = state.World.Get<Unit>(made);
            var tallies = state.Config.Tallies;
            for (int i = 0; i < tallies.Count; i++)
                Add(state, tallies[i], tallies[i].OfMerged(state.Config.Pieces[unit.Piece]), made, unit.Cell);
        }

        static void Add(GameState state, Tally tally, int count, Entity entity, int cell)
        {
            if (count == 0) return;
            int total = state.Tallied[tally.Id] += count;
            state.Events.Add(GameEvent.Tallied(tally.Id, total, entity, cell));
        }
    }
}
