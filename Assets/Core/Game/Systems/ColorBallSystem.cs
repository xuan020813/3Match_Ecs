using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 带「彩球」的棋子死亡时，选一种或几种颜色，对全盘这些颜色的棋子一起发起一次攻击。哪些算，和匹配的标准一样，见 <see cref="MatchSystem.ColorAt"/>。
    /// </summary>
    sealed class ColorBallSystem : IOnSwapped, IOnDied
    {
        /// <summary>记下对方的颜色。只有会因为这次交换触发的才记：这样的交换一定成立，不会要退回。</summary>
        public void OnSwapped(GameState state, Entity entity, Entity other)
        {
            if (!state.World.Has<ColorBall>(entity) || !state.World.TryGet(entity, out Trigger trigger) || trigger.OnSwap == YesNo.No) return;
            state.World.Get<ColorBall>(entity).Target = MatchSystem.ColorAt(state, state.World.Get<Unit>(other).Cell);
        }

        public void OnDied(GameState state, Entity entity)
        {
            if (!state.World.TryGet(entity, out ColorBall ball)) return;
            var unit = state.World.Get<Unit>(entity);
            var color = Pick(state, ball);
            var start = new AttackStart(width: unit.Width, height: unit.Height, other: state.OtherCellOf(entity));
            Span<int> cells = stackalloc int[state.Board.CellCount];
            int hits = 0;
            for (int cell = 0; cell < state.Board.CellCount; cell++)
                if ((MatchSystem.ColorAt(state, cell) & color) != 0) cells[hits++] = cell;
            if (!ball.Into.IsNone)
            {
                var axis = Traits.Of(state.World, entity).For(state.Config.Pieces[ball.Into.Index]).Axis;
                state.Attacks.Enqueue(new Attack(entity, DamageKinds.Match, 1, unit.Cell, color, into: ball.Into, axis: axis, start: start), cells.Slice(0, hits));
                return;
            }
            // 它自己占的格子也算进去，这样周围照样受溅射。
            for (int y = 0; y < unit.Height; y++)
                for (int x = 0; x < unit.Width; x++)
                    if (cells.Slice(0, hits).IndexOf(unit.Cell + state.Board.Cell(x, y)) < 0) cells[hits++] = unit.Cell + state.Board.Cell(x, y);
            int count = state.Board.AddNeighbours(cells, hits);
            state.Attacks.Enqueue(new Attack(entity, DamageKinds.Match, 1, unit.Cell, color, splash: count - hits, start: start), cells.Slice(0, count));
        }

        /// <summary>这一次选中的颜色，全部合在一起。道具的也来问，第一种是玩家点的。</summary>
        public static Colors Pick(GameState state, in ColorBall ball)
        {
            var picked = ball.Target;
            for (int left = ball.Count - (picked == Colors.None ? 0 : 1); left > 0; left--) picked |= MostCommon(state, picked);
            return picked;
        }

        /// <summary>除了 <paramref name="except"/>，能匹配的棋子里最多的那种颜色，一样多就随机选一种；一个都没有就是 None。</summary>
        static Colors MostCommon(GameState state, Colors except)
        {
            const int Kinds = 32;
            Span<int> counts = stackalloc int[Kinds];
            counts.Clear();
            for (int cell = 0; cell < state.Board.CellCount; cell++)
                for (int bits = (int)(MatchSystem.ColorAt(state, cell) & ~except), at = 0; bits != 0; bits >>= 1, at++)
                    if ((bits & 1) != 0) counts[at]++;
            int most = 1, best = 0;
            for (int at = 0; at < Kinds; at++)
            {
                if (counts[at] < most) continue;
                if (counts[at] > most) best = 0;
                most = counts[at];
                best |= 1 << at;
            }
            return (Colors)state.Rng.PickBit(best);
        }
    }
}
