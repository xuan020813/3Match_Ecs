using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>分横竖的棋子上场时，没有指定方向就随机一个。</summary>
    sealed class AxisSystem : IOnSpawned
    {
        public void OnSpawned(GameState state, Entity entity)
        {
            if (!state.World.Has<PieceAxis>(entity)) return;
            ref var axis = ref state.World.Get<PieceAxis>(entity);
            if (axis.Value == Axes.None) axis.Value = (Axes)state.Rng.PickBit((int)axis.Options);
        }
    }
}
