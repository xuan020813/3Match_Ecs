using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>棋子上场、离场、死亡。死亡会引起反应，离场不会：被组合消耗、被原地替换都走离场。</summary>
    sealed class Lifecycle
    {
        readonly Reactions reactions;
        public Lifecycle(Reactions reactions) { this.reactions = reactions; }

        /// <param name="traits">指定它的颜色、方向；没有指定的随机。</param>
        /// <param name="components">照这张清单来，关卡里单独设过的用它；不给就是这种棋子平常的样子。</param>
        /// <param name="entrance">从顶上进来时排第几个（−1、−2……）；直接出现在格子里就是 0。</param>
        public Entity Spawn(GameState state, int piece, int cell, Traits traits = default, int entrance = 0, Blueprint components = null)
        {
            var def = state.Config.Pieces[piece];
            var entity = state.World.Create(components ?? def.Components);
            var unit = new Unit { Piece = piece, Cell = cell, Layer = def.Layer, Width = def.Width, Height = def.Height };
            state.World.Set(entity, unit);
            traits.Write(state.World, entity);
            state.Board.Put(entity, unit);
            reactions.Spawned(state, entity);
            state.Events.Add(GameEvent.Spawned(entity, entrance, cell, piece, Traits.Of(state.World, entity)));
            return entity;
        }

        public void Die(GameState state, Entity entity)
        {
            state.Events.Add(GameEvent.Died(entity, state.World.Get<Unit>(entity).Cell));
            reactions.Died(state, entity);
            TakeAway(state, entity);
        }

        public void Leave(GameState state, Entity entity)
        {
            state.Events.Add(GameEvent.Left(entity, state.World.Get<Unit>(entity).Cell));
            TakeAway(state, entity);
        }

        static void TakeAway(GameState state, Entity entity)
        {
            state.Board.Take(state.World.Get<Unit>(entity));
            state.World.Destroy(entity);
        }
    }
}
