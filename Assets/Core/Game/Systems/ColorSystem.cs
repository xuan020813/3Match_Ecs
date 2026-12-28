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

        /// <summary>它在 <paramref name="cell"/> 连上了，换一种不会连的；怎么换都连，就随便换一种。这一关里要不止一种可选。</summary>
        public static void Avoid(GameState state, Entity entity, int cell)
        {
            ref var color = ref state.World.Get<PieceColor>(entity);
            var others = Allowed(state, color) & ~color.Value;
            for (var left = others; left != Colors.None; left &= ~color.Value)
            {
                color.Value = Pick(state, left);
                if (!MatchSystem.MatchesAt(state, cell)) return;
            }
            color.Value = Pick(state, others);
        }

        /// <summary>第 <paramref name="first"/> 个事件以后补下来的，都落稳了。正好连上的普通棋子换一种颜色，当它补下来时就是这种。</summary>
        public static void KeepApart(GameState state, int first)
        {
            for (int i = first; i < state.Events.Count; i++)
            {
                var e = state.Events[i];
                if (e.Kind != EventKind.Spawned || !state.World.TryGet(e.Entity, out PieceColor color) || color.Matchable == YesNo.No) continue;
                if (state.World.Has<ColorHit>(e.Entity) || (Allowed(state, color) & ~color.Value) == Colors.None) continue;
                int cell = state.World.Get<Unit>(e.Entity).Cell;
                if (!MatchSystem.MatchesAt(state, cell)) continue;
                Avoid(state, e.Entity, cell);
                state.Events.Replace(i, e.With(Traits.Of(state.World, e.Entity)));
            }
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
