using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>随便走的玩家，用来自动试玩和测试。不成立的操作不会改变局面，所以直接逐个试就行。</summary>
    public static class RandomPlayer
    {
        /// <summary>从随机的位置开始找，走第一个成立的操作。一个都没有时返回 false。</summary>
        public static bool TryStep(BoardRunner runner, GameState state, ref Rng rng, out PlayerInput input, out StepResult result)
        {
            int choices = state.Board.CellCount * 3, start = rng.Range(choices);
            for (int i = 0; i < choices; i++)
            {
                int choice = (start + i) % choices, cell = choice / 3;
                input = choice % 3 == 0 ? PlayerInput.Swap(cell, cell + 1)
                    : choice % 3 == 1 ? PlayerInput.Swap(cell, cell + state.Board.Width)
                    : PlayerInput.Click(cell);
                result = runner.Step(state, input);
                if (result.Legal) return true;
            }
            input = default;
            result = default;
            return false;
        }
    }
}
