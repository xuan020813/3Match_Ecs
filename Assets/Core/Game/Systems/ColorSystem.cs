using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>有颜色的棋子上场时，抽一种颜色。</summary>
    sealed class ColorSystem : IOnSpawned
    {
        public void OnSpawned(GameState state, Entity entity)
        {
            if (!state.World.Has<PieceColor>(entity)) return;
            ref var color = ref state.World.Get<PieceColor>(entity);
            if (color.Value == Colors.None) color.Value = Pick(ref state.Rng, Allowed(state, color));
        }

        /// <summary>这个棋子在这一关可以是哪些颜色。</summary>
        public static Colors Allowed(GameState state, in PieceColor color) => color.Options & state.Config.Level.Colors;

        /// <summary>从几种颜色里等可能地取一种；一种都没有时返回 None。</summary>
        public static Colors Pick(ref Rng rng, Colors from)
        {
            int rest = (int)from, count = 0;
            for (int bits = rest; bits != 0; bits &= bits - 1) count++;
            if (count == 0) return Colors.None;
            for (int skip = rng.Range(count); skip > 0; skip--) rest &= rest - 1;
            return (Colors)(rest & -rest);
        }
    }
}
