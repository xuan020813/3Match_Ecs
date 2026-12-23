using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>棋子上场、离场、死亡。死亡会引起反应，离场不会：被组合消耗、被原地替换都走离场。</summary>
    sealed class Lifecycle
    {
        readonly Reactions reactions;
        public Lifecycle(Reactions reactions) { this.reactions = reactions; }

        /// <param name="entrance">从顶上进来时排第几个（−1、−2……）；直接出现在格子里就是 0。</param>
        public Entity Spawn(GameState state, int piece, int cell, Colors color = Colors.None, int entrance = 0)
        {
            var def = state.Config.Pieces[piece];
            var entity = state.World.Create(def.Components);
            var unit = new Unit { Piece = piece, Cell = cell, Layer = def.Layer, Width = def.Width, Height = def.Height };
            state.World.Set(entity, unit);
            if (color != Colors.None) state.World.Get<PieceColor>(entity).Value = color;
            state.Board.Put(entity, unit);
            reactions.Spawned(state, entity);
            state.World.TryGet(entity, out PieceColor painted);
            state.Events.Add(GameEvent.Spawned(entity, entrance, cell, piece, painted.Value));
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
