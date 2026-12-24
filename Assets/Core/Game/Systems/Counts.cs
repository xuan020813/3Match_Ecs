using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 报数都从这里报，听的人见 <see cref="IOnCounted"/>。消除、扣血、挨打由死亡和攻击结算自己报；
    /// 到了出口、拿出藏着的东西、被吃掉，由做这件事的系统来报，要赶在它离场以前。
    /// </summary>
    static class Counts
    {
        /// <param name="cell">在哪一格；不给就是它所在的格。</param>
        /// <param name="replaced">是不是被放出来的顶替掉的。</param>
        public static void Report(GameState state, CountKind kind, Entity entity, int amount = 1, int cell = -1, bool replaced = false)
        {
            if (!state.Opened) return;
            state.Reports++;
            var unit = state.World.Get<Unit>(entity);
            state.Reactions.Counted(state, new Counted(kind, entity, unit.Piece, Traits.Of(state.World, entity).Color, amount, cell < 0 ? unit.Cell : cell, replaced));
        }

        /// <summary>报的是格子上的事，和哪一颗无关。</summary>
        public static void Report(GameState state, CountKind kind, int cell)
        {
            if (!state.Opened) return;
            state.Reports++;
            state.Reactions.Counted(state, new Counted(kind, Entity.None, Goal.NoPiece, Colors.None, 1, cell, false));
        }
    }
}
