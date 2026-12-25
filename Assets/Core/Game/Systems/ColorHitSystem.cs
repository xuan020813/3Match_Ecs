using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>「颜色受击」：上场时发好次数，颜色没有剩的打不动，打动一次用掉一次，要变换的在回合结束时换下一种。</summary>
    sealed class ColorHitSystem : IOnSpawned, IGuard, IOnHurt, IOnTurnEnd
    {
        /// <summary>固定颜色的没有写次数，就照血量随机发，一点血一次，正好够打完。照颜色的份数抽，少见的颜色就不会要得太多。</summary>
        public void OnSpawned(GameState state, Entity entity)
        {
            if (!state.World.Has<ColorHit>(entity)) return;
            ref var hit = ref state.World.Get<ColorHit>(entity);
            var open = state.Config.Level.Colors;
            if (hit.Kind == ColorHitKind.Fixed && hit.Counts.Left == Colors.None && open != Colors.None)
                for (int left = state.World.Get<Health>(entity).Current; left > 0; left--) hit.Counts[ColorSystem.Pick(state, open)]++;
            hit.Limited = hit.Counts.Left != Colors.None ? YesNo.Yes : YesNo.No;
            if (hit.Kind == ColorHitKind.Fixed || hit.Limited == YesNo.No) return;
            ref var color = ref state.World.Get<PieceColor>(entity);
            if ((color.Value & hit.Counts.Left) == Colors.None) color.Value = Next(state, entity);   // 随机到的可能一次都没有，就从下一种有的开始
        }

        public bool CanHurt(GameState state, Entity entity, DamageKinds kind, Colors color)
            => color == Colors.None || !IsLimited(state.World, entity) || Usable(state.World, entity, color) != Colors.None;

        static bool IsLimited(World world, Entity entity) => world.TryGet(entity, out ColorHit hit) && hit.Limited == YesNo.Yes;

        /// <summary>带着这些颜色打它，能用掉的是哪几种。不带颜色的，还有剩的都能用。</summary>
        static Colors Usable(World world, Entity entity, Colors color)
        {
            var left = world.Get<ColorHit>(entity).Counts.Left;
            if (color == Colors.None) return left;
            return left & color & (world.TryGet(entity, out PieceColor own) ? own.Value : color);
        }

        public void OnHurt(GameState state, Entity entity, in Attack attack, DamageKinds kind, int cell)
        {
            if (!IsLimited(state.World, entity)) return;
            var usable = Usable(state.World, entity, attack.Color);
            if (usable == Colors.None) return;   // 都用完了，还能被爆炸打到
            var color = (Colors)state.Rng.PickBit((int)usable);   // 彩球可能同时带着好几种，只用掉其中一种
            ref var counts = ref state.World.Get<ColorHit>(entity).Counts;
            counts[color]--;
            state.Events.Add(GameEvent.ColorSpent(entity, state.World.Get<Unit>(entity).Cell, color, counts[color]));
            if (attack.Color != Colors.None && Usable(state.World, entity, attack.Color) == Colors.None) state.HitEnough.Add(entity);
        }

        /// <summary>打空了还留着的不再变，还没有露出来的也不变。</summary>
        public void OnTurnEnd(GameState state)
        {
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                if (!state.World.Get<Unit>(entity).OnBoard || !state.World.TryGet(entity, out ColorHit hit) || hit.Kind != ColorHitKind.Changing || state.World.Get<Health>(entity).Current == 0) continue;
                BoardActions.Recolor(state, entity, Next(state, entity));
            }
        }

        /// <summary>
        /// 这一关开放的颜色里，排在它现在的后面的下一种，到头了从第一种接着数；有次数限制的，跳过用完的。
        /// 没有别的可换就还是它。
        /// </summary>
        static Colors Next(GameState state, Entity entity)
        {
            var color = state.World.Get<PieceColor>(entity);
            var choices = ColorSystem.Allowed(state, color);
            if (IsLimited(state.World, entity)) choices &= state.World.Get<ColorHit>(entity).Counts.Left;
            if (choices == Colors.None) return color.Value;
            var after = choices & ~(color.Value | (Colors)((int)color.Value - 1));   // 比它大的那几位，就是排在它后面的
            int bits = (int)(after != Colors.None ? after : choices);
            return (Colors)(bits & -bits);   // 最低的一位，就是最靠前的一种
        }
    }
}
