namespace Match3.Game
{
    /// <summary>补充：每一列从顶上往下，把空着的格子补满，遇到第一个棋子为止。</summary>
    sealed class RefillSystem
    {
        readonly Lifecycle lifecycle;
        public RefillSystem(Lifecycle lifecycle) { this.lifecycle = lifecycle; }

        public void Run(GameState state)
        {
            if (state.Config.Level.Spawns.Count == 0) return;
            var board = state.Board;
            for (int x = 0; x < board.Width; x++)
            {
                int bottom = -1;
                for (int y = 0; y < board.Height; y++)
                {
                    int cell = board.Cell(x, y);
                    if (!board.Exists(cell)) continue;
                    if (!board.Top(cell).IsNone) break;
                    bottom = y;
                }
                // 最先进来的落到最下面。
                int entrance = -1;
                for (int y = bottom; y >= 0; y--)
                {
                    int cell = board.Cell(x, y);
                    if (board.Exists(cell)) lifecycle.Spawn(state, PickPiece(state), cell, entrance: entrance--);
                }
            }
        }

        /// <summary>按份数抽一种棋子。</summary>
        public static int PickPiece(GameState state)
        {
            var spawns = state.Config.Level.Spawns;
            if (spawns.Count == 1) return spawns[0].Piece;
            int total = 0;
            for (int i = 0; i < spawns.Count; i++) total += spawns[i].Weight;
            int at = state.Rng.Range(total);
            for (int i = 0; ; i++)
            {
                at -= spawns[i].Weight;
                if (at < 0) return spawns[i].Piece;
            }
        }
    }
}
