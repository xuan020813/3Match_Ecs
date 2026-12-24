using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>开局摆棋子：先放关卡指定的，再把随机的格子逐个填上，颜色避开会连成线的。</summary>
    sealed class OpeningSystem
    {
        readonly Lifecycle lifecycle;
        public OpeningSystem(Lifecycle lifecycle) { this.lifecycle = lifecycle; }

        public void Run(GameState state)
        {
            var level = state.Config.Level;
            foreach (var placement in level.Placements) lifecycle.Spawn(state, placement.Piece, placement.Cell, placement.Traits);
            foreach (int cell in level.RandomCells)
                AvoidMatch(state, lifecycle.Spawn(state, RefillSystem.PickPiece(state), cell), cell);
        }

        static void AvoidMatch(GameState state, Entity entity, int cell)
        {
            if (!MatchSystem.MatchesAt(state, cell)) return;
            ref var color = ref state.World.Get<PieceColor>(entity);
            var first = color.Value;
            var left = ColorSystem.Allowed(state, color) & ~first;
            while (left != Colors.None)
            {
                color.Value = (Colors)state.Rng.PickBit((int)left);
                if (!MatchSystem.MatchesAt(state, cell)) return;
                left &= ~color.Value;
            }
            color.Value = first;   // 颜色太少，避不开：开局后会自己消掉
        }
    }
}
