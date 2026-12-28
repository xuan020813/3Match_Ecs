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
            if (GoesOffOnSwap(state, entity)) SetOff(state, entity, state.World.Get<Unit>(other).Cell);
        }

        public static bool GoesOffOnSwap(GameState state, Entity entity)
            => state.World.TryGet(entity, out Trigger trigger) && trigger.OnSwap == YesNo.Yes;

        /// <summary>这一格上露在外面的，是不是一颗特殊棋子：能触发，也能换位置。组合出来的、机关换不了位置，不算。</summary>
        public static bool IsLoaded(GameState state, int cell)
        {
            var top = state.Board.Top(cell);
            return ActionSystem.CanSwap(state, top) && state.World.Has<Trigger>(top) && state.World.Has<Health>(top);
        }

        /// <summary>让它触发。没有「触发」组件的也可以，例如组合出来的棋子；没有血量的不会有反应。</summary>
        /// <param name="other">玩家交换才触发的，给交换的另一格。组合出来的也一样，是拖过来的那一格。</param>
        public static void SetOff(GameState state, Entity entity, int other = -1)
        {
            if (!state.World.Has<Health>(entity)) return;
            if (other >= 0) state.SetOffBySwap.Add((entity, other));
            int cell = state.World.Get<Unit>(entity).Cell;
            state.Attacks.Enqueue(new Attack(entity, DamageKinds.None, 1, cell), stackalloc int[] { cell });
        }
    }
}
