using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>有血量的棋子上场时，没有指定血量就是满的。</summary>
    sealed class HealthSystem : IOnSpawned
    {
        public void OnSpawned(GameState state, Entity entity)
        {
            if (!state.World.Has<Health>(entity)) return;
            ref var health = ref state.World.Get<Health>(entity);
            if (health.Current == 0) health.Current = health.Max;
        }
    }
}
