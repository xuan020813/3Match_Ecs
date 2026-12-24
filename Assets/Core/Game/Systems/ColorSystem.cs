using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>有颜色的棋子上场时，抽一种颜色。</summary>
    sealed class ColorSystem : IOnSpawned
    {
        public void OnSpawned(GameState state, Entity entity)
        {
            if (state.World.TryGet(entity, out PieceColor color) && color.Value == Colors.None) Draw(state, entity);
        }

        /// <summary>重新抽一种。</summary>
        public static void Draw(GameState state, Entity entity)
        {
            ref var color = ref state.World.Get<PieceColor>(entity);
            color.Value = (Colors)state.Rng.PickBit((int)Allowed(state, color));
        }

        /// <summary>这个棋子在这一关可以是哪些颜色。</summary>
        public static Colors Allowed(GameState state, in PieceColor color) => color.Options & state.Config.Level.Colors;
    }
}
