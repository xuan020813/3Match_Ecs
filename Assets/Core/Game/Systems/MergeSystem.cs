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

        readonly Lifecycle lifecycle;
        readonly List<Plan> plans = new List<Plan>();
        readonly List<(Entity Entity, int Cell)> members = new List<(Entity, int)>();

        public MergeSystem(Lifecycle lifecycle) { this.lifecycle = lifecycle; }

        /// <summary>记下这一组匹配要合成什么，等伤害打完再放。</summary>
        public void Prepare(GameState state, MatchRule rule, List<int> group, int landing, int other)
        {
            foreach (int cell in group) members.Add((state.Board.At(Layer.Main, cell), cell));
            plans.Add(new Plan { Rule = rule, Landing = landing, Other = other, End = members.Count });
        }

        /// <summary>把记下的都放出来。一组里的棋子都没有消掉（全被盖着），这一组就不生成。</summary>
        public void Run(GameState state)
        {
            int start = 0;
            foreach (var plan in plans)
            {
                int cell = PickCell(state, plan, start);
                if (cell >= 0)
                {
                    for (int i = start; i < plan.End; i++)
                        if (!state.World.IsAlive(members[i].Entity)) state.Events.Add(GameEvent.Merged(members[i].Entity, members[i].Cell, cell));
                    var made = lifecycle.Spawn(state, plan.Rule.Product, cell, plan.Rule.Axis);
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
                if (state.World.IsAlive(members[i].Entity)) continue;
                count++;
                landing |= members[i].Cell == plan.Landing;
                other |= members[i].Cell == plan.Other;
            }
            if (count == 0) return -1;
            if (landing) return plan.Landing;
            if (other) return plan.Other;
            int skip = state.Rng.Range(count);
            for (int i = start; ; i++)
                if (!state.World.IsAlive(members[i].Entity) && skip-- == 0) return members[i].Cell;
        }

        /// <summary>
        /// 玩家互换的两个棋子有没有组合。有的话两个都离场，在 <paramref name="to"/> 生成新的并立刻触发。
        /// 离场不是死亡，它们自己的效果不会发生。
        /// </summary>
        public bool TryCombine(GameState state, Entity a, Entity b, int from, int to)
        {
            int product = state.Config.Rules.ProductOf(state.World.Get<Unit>(a).Piece, state.World.Get<Unit>(b).Piece);
            if (product < 0) return false;
            var axis = InheritedAxis(state, state.Config.Pieces[product], a, b);
            state.Events.Add(GameEvent.Merged(a, to, to));
            state.Events.Add(GameEvent.Merged(b, from, to));
            lifecycle.Leave(state, a);
            lifecycle.Leave(state, b);
            TriggerSystem.SetOff(state, lifecycle.Spawn(state, product, to, axis));
            return true;
        }

        /// <summary>分横竖的，沿用原料的方向：先看玩家拖的那个，再看另一个。都没有，或者它不能朝这个方向，就照平常随机。</summary>
        static Axes InheritedAxis(GameState state, PieceDef product, Entity a, Entity b)
        {
            if (!product.Components.TryGet(out PieceAxis axis)) return Axes.None;
            var first = Traits.Of(state.World, a).Axis;
            return (first != Axes.None ? first : Traits.Of(state.World, b).Axis) & axis.Options;
        }
    }
}
