using System.Collections.Generic;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 按棋盘规则生成棋子：一组匹配合成一个，或玩家互换的两个组合成一个。
    /// <para>合成要等匹配的伤害打完：落点上的棋子真的消掉了，才放得下新的。</para>
    /// </summary>
    sealed class MergeSystem
    {
        struct Plan
        {
            public MatchRule Rule;
            public int Landing, Other;   // 玩家交换的终点和起点，不是这一步交换出来的就是 −1
            public int End;              // 它的成员在 members 里到哪里为止
        }

        readonly List<Plan> plans = new List<Plan>();
        readonly List<(Entity Entity, int Cell)> members = new List<(Entity, int)>();

        /// <summary>记下这一组匹配要合成什么，等伤害打完再放。</summary>
        public void Prepare(GameState state, MatchRule rule, List<int> group, int landing, int other)
        {
            foreach (int cell in group) members.Add((state.Board.At(Layer.Main, cell), cell));
            plans.Add(new Plan { Rule = rule, Landing = landing, Other = other, End = members.Count });
        }

        /// <summary>把记下的都放出来。一组里没有一格空出来（都被盖着，或者又被壳里露出来的占了），这一组就不生成。</summary>
        public void Run(GameState state)
        {
            int start = 0;
            foreach (var plan in plans)
            {
                int cell = PickCell(state, plan, start);
                if (cell >= 0)
                {
                    for (int i = start; i < plan.End; i++)
                        if (IsGone(state, i)) state.Events.Add(GameEvent.Merged(members[i].Entity, members[i].Cell, cell));
                    var made = Lifecycle.Spawn(state, plan.Rule.Product, cell, plan.Rule.Axis);
                    state.JustMade.Add(made);
                    state.Reactions.Merged(state, made);
                    if (plan.Rule.Trigger) TriggerSystem.SetOff(state, made);
                }
                start = plan.End;
            }
            plans.Clear();
            members.Clear();
        }

        /// <summary>交换的终点，其次是起点；都不在这一组里，或那里的棋子没消掉，就从消掉的里面随机选一格。</summary>
        int PickCell(GameState state, in Plan plan, int start)
        {
            int count = 0;
            bool landing = false, other = false;
            for (int i = start; i < plan.End; i++)
            {
                if (!IsGone(state, i)) continue;
                count++;
                landing |= members[i].Cell == plan.Landing;
                other |= members[i].Cell == plan.Other;
            }
            if (count == 0) return -1;
            if (landing) return plan.Landing;
            if (other) return plan.Other;
            int skip = state.Rng.Range(count);
            for (int i = start; ; i++)
                if (IsGone(state, i) && skip-- == 0) return members[i].Cell;
        }

        /// <summary>消掉了，而且那一格空着。壳消掉以后会露出里面的，那里就放不下新的。</summary>
        bool IsGone(GameState state, int i) => !state.World.IsAlive(members[i].Entity) && state.Board.At(Layer.Main, members[i].Cell).IsNone;

        /// <summary>
        /// 玩家把 <paramref name="a"/> 拖向 <paramref name="b"/>，有没有组合。有的话 a 过去和 b 合在一起，两个都离场，在 <paramref name="to"/> 生成新的并立刻触发。
        /// 离场不是死亡，它们自己的效果不会发生。
        /// </summary>
        public bool TryCombine(GameState state, Entity a, Entity b, int from, int to)
        {
            int product = ProductOf(state, a, b);
            if (product < 0) return false;
            // 分横竖的，沿用原料的方向：先看玩家拖的那个，再看另一个。
            var traits = Traits.Of(state.World, a);
            var axis = (traits.Axis != Axes.None ? traits : Traits.Of(state.World, b)).For(state.Config.Pieces[product]).Axis;
            state.Events.Add(GameEvent.Merged(a, from, to));
            state.Events.Add(GameEvent.Merged(b, to, to));
            Lifecycle.Leave(state, a);
            Lifecycle.Leave(state, b);
            TriggerSystem.SetOff(state, Lifecycle.Spawn(state, product, to, axis), from);
            return true;
        }

        /// <summary>这两个互换会组合成哪种棋子，不组合就是负数。</summary>
        public static int ProductOf(GameState state, Entity a, Entity b)
            => state.Config.Rules.ProductOf(state.World.Get<Unit>(a).Piece, state.World.Get<Unit>(b).Piece);
    }
}
