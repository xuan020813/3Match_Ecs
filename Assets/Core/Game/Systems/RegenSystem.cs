using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 记下带「回血」的上次是哪一步挨的打，回合结束时，这一步没有挨过的回 1 点。
    /// 记的是第几步，不是「这回合挨过没有」：回合结束以后同一步里还可能挨打，那也只算这一步的。
    /// </summary>
    sealed class RegenSystem : IOnHurt, IOnTurnEnd
    {
        static int Now(GameState state) => state.StepCount + 1;   // 这一步走完才加一

        public void OnHurt(GameState state, Entity entity, in Attack attack, DamageKinds kind, int cell)
        {
            if (state.Opened && state.World.Has<Regen>(entity)) state.World.Get<Regen>(entity).HitAt = Now(state);
        }

        public void OnTurnEnd(GameState state)
        {
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                if (state.World.Get<Unit>(entity).OnBoard && state.World.TryGet(entity, out Regen regen) && regen.HitAt != Now(state)) BoardActions.Heal(state, entity, 1);
            }
        }
    }
}
