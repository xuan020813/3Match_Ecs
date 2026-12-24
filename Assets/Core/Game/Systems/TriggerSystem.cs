using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 触发就是直接扣自己 1 点血，不问它吃哪类伤害。死不死由攻击结算决定，死后做什么由别的组件决定。
    /// </summary>
    sealed class TriggerSystem : IOnClicked, IOnSwapped
    {
        public void OnClicked(GameState state, Entity entity)
        {
            if (state.World.TryGet(entity, out Trigger trigger) && trigger.OnClick == YesNo.Yes) SetOff(state, entity);
        }

        public void OnSwapped(GameState state, Entity entity, Entity other)
        {
            if (GoesOffOnSwap(state, entity)) SetOff(state, entity);
        }

        public static bool GoesOffOnSwap(GameState state, Entity entity)
            => state.World.TryGet(entity, out Trigger trigger) && trigger.OnSwap == YesNo.Yes;

        /// <summary>让它触发。没有「触发」组件的也可以，例如组合出来的棋子；没有血量的不会有反应。</summary>
        public static void SetOff(GameState state, Entity entity)
        {
            if (!state.World.Has<Health>(entity)) return;
            int cell = state.World.Get<Unit>(entity).Cell;
            state.Attacks.Enqueue(new Attack(entity, DamageKinds.None, 1, cell), stackalloc int[] { cell });
        }
    }
}
