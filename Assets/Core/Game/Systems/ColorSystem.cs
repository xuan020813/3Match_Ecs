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
            color.Value = Pick(state, Allowed(state, color));
        }

        /// <summary>从 <paramref name="from"/> 里照关卡写的份数抽一种，没有写份数就是一样的机会。一种都没有就是 None。</summary>
        public static Colors Pick(GameState state, Colors from)
        {
            var shares = state.Config.Level.ColorShares;
            int total = 0;
            for (int left = (int)from; left != 0; left &= left - 1) total += shares[(Colors)(left & -left)];
            if (total == 0) return (Colors)state.Rng.PickBit((int)from);
            int at = state.Rng.Range(total);
            for (int left = (int)from; ; left &= left - 1)
            {
                var color = (Colors)(left & -left);
                at -= shares[color];
                if (at < 0) return color;
            }
        }

        /// <summary>这个棋子在这一关可以是哪些颜色。</summary>
        public static Colors Allowed(GameState state, in PieceColor color) => color.Options & state.Config.Level.Colors;
    }
}
