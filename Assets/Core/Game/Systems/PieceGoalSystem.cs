using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 棋子目标：听「消除」的报数，一颗只算给一组，先看关卡里写在前面的组，那一组已经够了或者不在了才轮到后面的。
    /// 被顶替的不算。够了的组等一轮打完再清，那时还没有下落。
    /// </summary>
    sealed class PieceGoalSystem : IOnSpawned, IOnCounted, IOnAttacksDone
    {
        public void OnSpawned(GameState state, Entity entity)
        {
            if (!state.World.Has<PieceGoal>(entity)) return;
            int number = Groups.Of(state, entity);
            var others = Members(state, number).Where(member => member != entity).ToList();
            ref var goal = ref state.World.Get<PieceGoal>(entity);
            if (others.Count > 0) { goal.Left = state.World.Get<PieceGoal>(others[0]).Left; return; }   // 中途上场的，跟着已经收集到的算
            var collects = state.Config.Level.Groups.FirstOrDefault(group => group.Group == number)?.Collects;
            for (int line = 0; collects != null && line < collects.Count && line < CollectsLeft.Most; line++) goal.Left[line] = collects[line].Count;
        }

        public void OnCounted(GameState state, in Counted counted)
        {
            if (counted.Kind != CountKind.Cleared || counted.Replaced) return;
            foreach (var group in state.Config.Level.Groups)
            {
                var members = Members(state, group.Group);
                if (members.Count == 0) continue;
                int line = LineFor(group.Collects, state.World.Get<PieceGoal>(members[0]).Left, counted);
                if (line < 0) continue;
                foreach (var member in members) state.World.Get<PieceGoal>(member).Left[line]--;
                state.Events.Add(GameEvent.Collected(members[0], state.World.Get<Unit>(members[0]).Cell, counted.Entity, counted.Cell,
                    state.World.Get<PieceGoal>(members[0]).Left[line], group.Collects[line]));
                return;
            }
        }

        public void OnAttacksDone(GameState state)
        {
            foreach (var group in state.Config.Level.Groups)
            {
                var members = Members(state, group.Group);
                if (members.Count == 0 || !state.World.Get<PieceGoal>(members[0]).Left.IsDone) continue;
                foreach (var member in members) if (state.World.IsAlive(member)) Lifecycle.Die(state, member);
            }
        }

        /// <summary>这一颗能算进哪一条，都不能就是 −1。</summary>
        static int LineFor(IReadOnlyList<Collect> collects, CollectsLeft left, in Counted counted)
        {
            for (int line = 0; line < collects.Count; line++)
            {
                var collect = collects[line];
                if (left[line] > 0 && collect.Piece == counted.Piece && (collect.Color == Colors.None || collect.Color == counted.Color)) return line;
            }
            return -1;
        }

        /// <summary>这一组里带「棋子目标」的。</summary>
        static List<Entity> Members(GameState state, int number) => Groups.In(state, number).Where(member => state.World.Has<PieceGoal>(member)).ToList();
    }
}
