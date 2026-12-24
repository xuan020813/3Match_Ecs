using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 同组消除。「有一颗被打掉」「某种棋子都没了」在那一颗死亡时当场清掉，同一次攻击后面的格就打得到底下的；
    /// 「全组都打空了」等一轮打完再清，那以前打空的还挡着下面。
    /// </summary>
    sealed class ClearTogetherSystem : IOnEmptied, IOnDied, IOnAttacksDone
    {
        /// <summary>不和谁一组的没有谁可等，照平常死亡。</summary>
        public bool OnEmptied(GameState state, Entity entity) => Waits(state, entity) && Groups.Of(state, entity) != 0;

        public void OnDied(GameState state, Entity entity)
        {
            int group = Groups.Of(state, entity);
            if (group == 0) return;
            var members = Groups.In(state, group);
            int piece = state.World.Get<Unit>(entity).Piece;
            bool last = !members.Any(member => state.World.Get<Unit>(member).Piece == piece);
            foreach (var member in members)
            {
                // 前面带走的，可能已经把后面的也带走了。
                if (!state.World.IsAlive(member) || !state.World.TryGet(member, out ClearTogether together)) continue;
                if (together.When == ClearWhen.OneGone || (together.When == ClearWhen.KindGone && last && together.Kind.Index == piece)) Lifecycle.Die(state, member);
            }
        }

        public void OnAttacksDone(GameState state)
        {
            for (int i = 0; i < state.World.Count; i++)
            {
                if (!IsEmpty(state, state.World.At(i))) continue;
                var waiting = Groups.In(state, Groups.Of(state, state.World.At(i))).Where(member => Waits(state, member)).ToList();
                if (!waiting.All(member => IsEmpty(state, member))) continue;
                foreach (var member in waiting) if (state.World.IsAlive(member)) Lifecycle.Die(state, member);
                i = -1;   // 死亡会带走别的，从头再看
            }
        }

        static bool Waits(GameState state, Entity entity) => state.World.TryGet(entity, out ClearTogether together) && together.When == ClearWhen.AllEmptied;
        static bool IsEmpty(GameState state, Entity entity) => Waits(state, entity) && state.World.Get<Health>(entity).Current == 0;
    }
}
