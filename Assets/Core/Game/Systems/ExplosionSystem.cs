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
            int count = explosion.Area.Cells(state.Board, unit.Cell, unit.Width, unit.Height, Traits.Of(state.World, entity).Axis, cells);
            state.Attacks.Enqueue(new Attack(entity, DamageKinds.Explosion, explosion.Damage, unit.Cell), cells.Slice(0, count));
        }
    }
}
