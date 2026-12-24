using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 关卡目标。听报数，每报一笔就从剩下的里减掉，还差几个在 <see cref="GameState.Goals"/> 里。
    /// <para>「清除全部」剩下几个，始终以场上为准：开局时数一次，以后每次打完、停下来都重新数。没有报数就离场的、中途多出来的、本来要放却没有放成的，这样就都对得上。</para>
    /// </summary>
    sealed class GoalSystem : IOnCounted
    {
        /// <summary>开局算完了，算出每条要几个。</summary>
        public static void Open(GameState state)
        {
            var goals = state.Config.Level.Goals;
            state.GoalList = new GoalProgress[goals.Count];
            for (int i = 0; i < goals.Count; i++) state.GoalList[i] = new GoalProgress(goals[i], goals[i].IsAll ? CountAll(state, goals[i]) : goals[i].Count);
        }

        public void OnCounted(GameState state, in Counted counted)
        {
            for (int i = 0; i < state.GoalList.Length; i++)
            {
                var progress = state.GoalList[i];
                if (counted.Kind != progress.Goal.Kind || !progress.Goal.Covers(counted.Piece, counted.Color)) continue;
                if (counted.Replaced && !progress.Goal.IsAll) continue;   // 被顶替的不算收集到
                Set(state, i, Math.Max(0, progress.Left - counted.Amount), counted.Entity, counted.Cell);
            }
        }

        /// <summary>
        /// 没有东西在打了：「清除全部」的重新数一遍，刚完成的通知 <see cref="IOnGoalDone"/>。
        /// 有系统接到了通知就返回 true，局面可能变了。
        /// </summary>
        public static bool Settle(GameState state)
        {
            bool heard = false;
            for (int i = 0; i < state.GoalList.Length; i++)
                if (state.GoalList[i].Goal.IsAll) Set(state, i, CountAll(state, state.GoalList[i].Goal), Entity.None, -1);
            for (int i = 0; i < state.GoalList.Length; i++)
            {
                ref var progress = ref state.GoalList[i];
                bool now = progress.Done && !progress.Told;
                progress.Told = progress.Done;   // 又多出来的，下次清完再通知
                if (now) heard |= state.Reactions.GoalDone(state, progress.Goal);
            }
            return heard;
        }

        /// <summary>写了目标，而且全部完成了。</summary>
        public static bool AllDone(GameState state)
        {
            foreach (var progress in state.GoalList) if (!progress.Done) return false;
            return state.GoalList.Length > 0;
        }

        /// <summary>
        /// 打它能不能推进还没有完成的目标。以后才放得出目标的也算，打空了又回满的除外：打它只会越放越多。
        /// 要走到出口的、要被吃掉的，打它没有用，不算；打了会去吃的那一头算。
        /// </summary>
        public static bool Advances(GameState state, Entity entity)
        {
            foreach (var progress in state.GoalList)
            {
                var goal = progress.Goal;
                if (goal.OfCells) continue;
                if (progress.Done && !goal.IsAll) continue;   // 清除全部的，它还在就是没有完成
                if (goal.Kind != CountKind.Exited && goal.Kind != CountKind.Eaten && Worth(state, entity, goal) > 0) return true;
                if (goal.Kind == CountKind.Eaten && ChainSystem.Eats(state, entity, goal)) return true;
                if (!(state.World.TryGet(entity, out Producer producer) && producer.When == ProduceWhen.Emptied) && Later(state, entity, goal) > 0) return true;
            }
            return false;
        }

        /// <summary>草地还没有铺满，关卡又要铺满。</summary>
        public static bool WantsWater(GameState state)
        {
            foreach (var progress in state.GoalList) if (progress.Goal.Kind == CountKind.Watered && !progress.Done) return true;
            return false;
        }

        static void Set(GameState state, int index, int left, Entity entity, int cell)
        {
            ref var progress = ref state.GoalList[index];
            if (progress.Left == left) return;
            progress.Left = left;
            state.Events.Add(GameEvent.GoalChanged(index, left, entity, cell));
        }

        /// <summary>还剩几个：活着的都算，装在别的里面、还没有露出来的也算，再加上以后会放出来的。只在没有东西在打的时候数。</summary>
        static int CountAll(GameState state, in Goal goal)
        {
            if (goal.OfCells) return WaterSystem.CountDry(state);
            int count = 0;
            for (int i = 0; i < state.World.Count; i++) count += Worth(state, state.World.At(i), goal) + Later(state, state.World.At(i), goal);
            return count;
        }

        /// <summary>这一颗以后放出来的值几个。里面藏着东西的，放出来的都是空的。</summary>
        static int Later(GameState state, Entity entity, in Goal goal)
        {
            if (goal.Kind == CountKind.Found) return 0;
            var components = state.Config.Pieces[goal.Piece].Components;
            components.TryGet(out Health health);
            components.TryGet(out Shield shield);
            return (goal.Kind == CountKind.HealthLost ? health.Max - shield.Count : 1) * state.Reactions.YieldOf(state, entity, goal.Piece, goal.Colors);
        }

        /// <summary>这一颗自己现在值几个。</summary>
        static int Worth(GameState state, Entity entity, in Goal goal)
        {
            if (!goal.Covers(state.World.Get<Unit>(entity).Piece, Traits.Of(state.World, entity).Color)) return 0;
            if (goal.Kind == CountKind.Found) return state.World.TryGet(entity, out Hides hides) && hides.Has == YesNo.Yes ? 1 : 0;
            return goal.Kind == CountKind.HealthLost ? ShieldSystem.Behind(state.World, entity) : 1;
        }
    }
}
