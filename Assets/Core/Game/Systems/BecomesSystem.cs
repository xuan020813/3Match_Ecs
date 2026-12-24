using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>「变成」：每次打完、目标完成、回合结束，都看一遍谁到了时候。所以后来才出现的、刚从壳里露出来的，下一次就轮到。</summary>
    sealed class BecomesSystem : IOnAttacksDone, IOnGoalDone, IOnTurnEnd, IYields
    {
        public void OnAttacksDone(GameState state) => Run(state, false);
        public void OnGoalDone(GameState state, in Goal goal) => Run(state, false);
        public void OnTurnEnd(GameState state) => Run(state, true);

        /// <summary>先全部看好再变，刚变出来的不会又变回去。</summary>
        static void Run(GameState state, bool turnEnd)
        {
            var due = new List<(Entity Entity, Fate Fate)>();
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                if (!state.World.TryGet(entity, out Becomes becomes) || !state.World.Get<Unit>(entity).OnBoard) continue;
                var fate = FateOf(state, entity, becomes, turnEnd);
                if (!fate.IsStay) due.Add((entity, fate));
            }
            foreach (var (entity, fate) in due)
            {
                if (fate.IsLeave) Lifecycle.Leave(state, entity);
                else BoardActions.Turn(state, entity, state.Config.Replaced(fate.Into.Index));
            }
        }

        static Fate FateOf(GameState state, Entity entity, in Becomes becomes, bool turnEnd)
        {
            if (!becomes.GoalDone.IsStay && (turnEnd || becomes.Waits == YesNo.No) && IsGoalDone(state, becomes, state.World.Get<Unit>(entity).Piece)) return becomes.GoalDone;
            if (!becomes.Spent.IsStay && state.World.TryGet(entity, out Producer producer) && producer.Spent == YesNo.Yes) return becomes.Spent;
            return turnEnd ? becomes.EachTurn : Fate.Stays;
        }

        /// <summary>它看的那种棋子，写了目标，而且每条都完成了。照上一次清点的算，打到一半时「清除全部」的还说不准。</summary>
        /// <param name="counting">写了数量的，还没有清点、只是数够了的也算。</param>
        static bool IsGoalDone(GameState state, in Becomes becomes, int own, bool counting = false)
        {
            int piece = Watched(state, becomes, own);
            bool any = false;
            foreach (var progress in state.GoalList)
            {
                if (progress.Goal.Piece != piece) continue;
                if (!progress.Told && !(counting && progress.Done && !progress.Goal.IsAll)) return false;
                any = true;
            }
            return any;
        }

        /// <summary>它的目标刚刚够了，这一轮打完就离场，再打也没有用。</summary>
        public static bool IsLeaving(GameState state, Entity entity)
            => state.World.TryGet(entity, out Becomes becomes) && becomes.GoalDone.IsLeave && becomes.Waits == YesNo.No && IsGoalDone(state, becomes, state.World.Get<Unit>(entity).Piece, counting: true);

        /// <summary>现在打不掉的，以后会不会离场，或者变成打得掉的。等目标完成的，关卡里要写了那条目标。</summary>
        public static bool MayGo(GameState state, Entity entity)
        {
            if (!state.World.TryGet(entity, out Becomes becomes)) return false;
            int watched = Watched(state, becomes, state.World.Get<Unit>(entity).Piece);
            bool Goes(Fate fate) => fate.IsLeave || (!fate.Into.IsNone && WaterSystem.Breaks(state.Config.Pieces[state.Config.Replaced(fate.Into.Index)]));
            return Goes(becomes.EachTurn) || Goes(becomes.Spent) || (Goes(becomes.GoalDone) && state.Config.Level.Goals.Any(goal => goal.Piece == watched));
        }

        static int Watched(GameState state, in Becomes becomes, int own) => becomes.Whose.IsNone ? own : state.Config.Replaced(becomes.Whose.Index);

        /// <summary>
        /// 要补一颗 <paramref name="piece"/>，实际补哪一种。目标完成后要变的，直接补变成的那种，不用掉下来再变；
        /// 它看的那种收走以后不用再补了，也不再补它，已经在场上的还留着，等目标完成才变。
        /// </summary>
        public static int Refilled(GameState state, int piece)
        {
            if (!state.Config.Pieces[piece].Components.TryGet(out Becomes becomes) || becomes.GoalDone.Into.IsNone) return piece;
            return IsGoalDone(state, becomes, piece) || state.Enough.Contains(Watched(state, becomes, piece)) ? state.Config.Replaced(becomes.GoalDone.Into.Index) : piece;
        }

        /// <summary>回合结束时会变成的，也要算进「清除全部」，不然刚好都变走的那一刻就算清完了。</summary>
        public int YieldOf(GameState state, Entity entity, int piece, Colors colors)
            => state.World.TryGet(entity, out Becomes becomes) && !becomes.EachTurn.Into.IsNone && state.Config.Replaced(becomes.EachTurn.Into.Index) == piece
                && (colors == Colors.None || (Traits.Of(state.World, entity).Color & colors) != 0) ? 1 : 0;
    }
}
