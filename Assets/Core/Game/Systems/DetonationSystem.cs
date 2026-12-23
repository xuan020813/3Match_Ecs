using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 引爆就是对自己发起一次伤害为 1 的技能攻击。死不死由攻击结算决定，死后做什么由别的组件决定。
    /// </summary>
    sealed class DetonationSystem : IOnClicked, IOnSwapped
    {
        public void OnClicked(GameState state, Entity entity)
        {
            if (state.World.Has<DetonateOnClick>(entity)) Detonate(state, entity);
        }

        public void OnSwapped(GameState state, Entity entity, Entity other)
        {
            if (state.World.Has<DetonateOnSwap>(entity)) Detonate(state, entity);
        }

        static void Detonate(GameState state, Entity entity)
        {
            int cell = state.World.Get<Unit>(entity).Cell;
            state.Attacks.Enqueue(new Attack(entity, DamageKinds.Skill, 1, cell), stackalloc int[] { cell });
        }
    }
}
