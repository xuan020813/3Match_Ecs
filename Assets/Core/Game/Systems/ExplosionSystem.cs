using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>带「爆炸」的棋子死亡时，对以它为中心的一片造成爆炸伤害。</summary>
    sealed class ExplosionSystem : IOnDied
    {
        public void OnDied(GameState state, Entity entity)
        {
            if (!state.World.TryGet(entity, out Explosion explosion)) return;
            var unit = state.World.Get<Unit>(entity);
            Span<int> cells = stackalloc int[state.Board.CellCount];
            var axis = Traits.Of(state.World, entity).Axis;
            int count = explosion.Area.Cells(state.Board, unit.Cell, unit.Width, unit.Height, axis, cells);
            var start = new AttackStart(explosion.Area, axis, unit.Width, unit.Height, state.OtherCellOf(entity));
            // 几遍连着排，被它引爆的都排在后面。
            for (int i = 0; i < explosion.Count; i++) state.Attacks.Enqueue(new Attack(entity, DamageKinds.Explosion, explosion.Damage, unit.Cell, axis: axis, start: start), cells.Slice(0, count));
        }
    }
}
