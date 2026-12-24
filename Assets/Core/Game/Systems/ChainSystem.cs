using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 链条挨打就变短一节。被收掉的一节是死亡；被吃掉的一节报「被吃掉」，然后离场。所以只要短了，就一定报过一笔「消除」或者「被吃掉」，
    /// 别的系统靠报数就看得出这一下有没有变化。
    /// 同一次攻击整条只算一下，「两端都是头」的每头一下，由 <see cref="AttackSystem"/> 保证。
    /// </summary>
    sealed class ChainSystem : IOnHurt
    {
        public void OnHurt(GameState state, Entity entity, in Attack attack, DamageKinds kind, int cell)
        {
            if (!state.World.TryGet(entity, out Chain chain)) return;
            var order = Order(state, chain.Kind, Groups.Of(state, entity));
            if (order == null) return;   // 读关卡时查过，只有中途少了一节才会这样，那以后就打不动了
            if (chain.Kind == ChainKind.TailRetracts) { End(state, order.Last(), entity); return; }

            if (order[0] != entity) order.Reverse();   // 打到的是另一头
            var eaten = order[1];
            int to = state.World.Get<Unit>(eaten).Cell;
            Counts.Report(state, CountKind.Eaten, eaten);
            Lifecycle.Leave(state, eaten);
            BoardActions.Move(state, stackalloc[] { (entity, to) });
            bool both = chain.Kind == ChainKind.BothEnds;
            if (order.Count > (both ? 3 : 2)) return;
            if (both) End(state, order.Last(), entity);
            End(state, entity, entity);
        }

        /// <summary>它是会往前走的头，后面还有这个目标要的。</summary>
        public static bool Eats(GameState state, Entity entity, in Goal goal)
        {
            if (!state.World.TryGet(entity, out Chain chain) || chain.Kind == ChainKind.TailRetracts) return false;
            foreach (var member in Groups.In(state, Groups.Of(state, entity)))
                if (!state.World.Has<Chain>(member) && goal.Covers(state.World.Get<Unit>(member).Piece, Traits.Of(state.World, member).Color)) return true;
            return false;
        }

        /// <summary>「头往尾巴走」的链条要吃的一节。它只是铺好的路，挡不住下面。</summary>
        public static bool IsPath(GameState state, Entity entity)
        {
            int group = Groups.Of(state, entity);
            if (group == 0 || state.World.Has<Chain>(entity)) return false;
            foreach (var member in Groups.In(state, group)) if (state.World.TryGet(member, out Chain chain)) return chain.Kind == ChainKind.HeadWalks;
            return false;
        }

        /// <summary>正在挨打的 <paramref name="hit"/> 不能当场拿走，别的系统还要接着通知到它；扣光它的血，通知完就死亡。</summary>
        static void End(GameState state, Entity entity, Entity hit)
        {
            if (entity == hit) state.World.Get<Health>(entity).Current = 0;
            else Lifecycle.Die(state, entity);
        }

        /// <summary>从头到尾，连不成一条就是 null。</summary>
        static List<Entity> Order(GameState state, ChainKind kind, int group)
        {
            var members = Groups.In(state, group);
            var nodes = members.Select(member =>
            {
                state.World.TryGet(member, out PieceDirection direction);
                return new ChainOrder.Node(state.World.Get<Unit>(member).Cell, state.World.Has<Chain>(member), direction.Value);
            }).ToList();
            return ChainOrder.Of(kind, nodes, state.Board.Width, out _, out _)?.Select(i => members[i]).ToList();
        }
    }
}
