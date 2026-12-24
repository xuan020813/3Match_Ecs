using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>分四向的棋子上场时，没有指定朝向就是朝上。</summary>
    sealed class DirectionSystem : IOnSpawned
    {
        public void OnSpawned(GameState state, Entity entity)
        {
            if (!state.World.Has<PieceDirection>(entity)) return;
            ref var direction = ref state.World.Get<PieceDirection>(entity);
            if (direction.Value == Directions.None) direction.Value = Directions.Up;
        }
    }
}
