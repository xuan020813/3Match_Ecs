using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>带「爆炸」的棋子死亡时，对以它为中心的一片造成爆炸伤害。「向前一排」的，前面紧挨着同组的不打，由最前面那一颗来打。</summary>
    sealed class ExplosionSystem : IOnDied
    {
        public void OnDied(GameState state, Entity entity)
        {
            if (!state.World.TryGet(entity, out Explosion explosion)) return;
            var unit = state.World.Get<Unit>(entity);
            Span<int> cells = stackalloc int[state.Board.CellCount];
            var traits = Traits.Of(state.World, entity);
            if (explosion.Area.NeedsDirection && GroupIsAhead(state, entity, unit, traits.Direction)) return;
            int count = explosion.Area.Cells(state.Board, unit.Cell, unit.Width, unit.Height, traits.Axis, cells, traits.Direction);
            var start = new AttackStart(explosion.Area, traits.Axis, unit.Width, unit.Height, state.OtherCellOf(entity), direction: traits.Direction);
            var attack = new Attack(entity, DamageKinds.Explosion, explosion.Damage, unit.Cell, axis: traits.Axis, start: start, untilEmpty: explosion.UntilEmpty == YesNo.Yes);
            // 几遍连着排，被它引爆的都排在后面。
            for (int i = 0; i < explosion.Count; i++) state.Attacks.Enqueue(attack, cells.Slice(0, count));
        }

        /// <summary>往前一格就碰到同一层、同组的。正和它一起死亡的也算，它们还没有销毁，见 <see cref="Lifecycle.DieTogether"/>。</summary>
        static bool GroupIsAhead(GameState state, Entity entity, in Unit unit, Directions direction)
        {
            int group = Groups.Of(state, entity);
            var (dx, dy) = direction.Step();
            int left = state.Board.X(unit.Cell) + dx, top = state.Board.Y(unit.Cell) + dy;
            for (int i = 0; group != 0 && i < state.World.Count; i++)
            {
                var other = state.World.At(i);
                if (other == entity || Groups.Of(state, other) != group) continue;
                var it = state.World.Get<Unit>(other);
                int x = state.Board.X(it.Cell), y = state.Board.Y(it.Cell);
                if (it.OnBoard && it.Layer == unit.Layer && x < left + unit.Width && left < x + it.Width && y < top + unit.Height && top < y + it.Height) return true;
            }
            return false;
        }
    }
}
