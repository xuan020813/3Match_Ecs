using System;
using System.Collections.Generic;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 攻击结算：从队列里逐个取出攻击。先看清楚每一格最上层是谁、打不打得到地面，再一起打；
    /// 所以盖在上面的被打掉后，露出来的棋子不会在同一次攻击里接着挨打。上面的都打完，才打地面。
    /// 只有一种要再看一眼：找到的那颗还没轮到挨打，就被前面死亡的一颗带走了，这一下就打它底下的。
    /// </summary>
    sealed class AttackSystem
    {
        readonly List<(Entity Entity, int Cell, DamageKinds Kind)> targets = new List<(Entity, int, DamageKinds)>();
        readonly List<Entity> made = new List<Entity>();   // 这次攻击里换上来的

        /// <summary>结算到队列清空为止，包括途中新排进来的。给了 <paramref name="count"/> 就只结算这么多次。</summary>
        public void Run(GameState state, int count = int.MaxValue)
        {
            while (count-- > 0 && state.Attacks.TryDequeue(out var attack, out var cells))
            {
                state.Events.Add(GameEvent.Attacked(attack));
                FindTargets(state, attack, cells);
                int newest = state.World.Count == 0 ? 0 : state.World.At(state.World.Count - 1).Id;
                for (int i = 0; i < targets.Count; i++)   // 打的时候后面还会添上
                {
                    var (entity, cell, kind) = targets[i];
                    if (!state.World.IsAlive(entity))
                    {
                        if (!FoundBefore(entity, i)) LookAgain(state, attack, cell, kind, newest);
                        continue;
                    }
                    // 颜色和方向不沿用，每一颗都重新随机。
                    if (!attack.Into.IsNone && kind == attack.Kind && BoardRules.CanMake(state.Config.Pieces[state.World.Get<Unit>(entity).Piece])) made.Add(BoardActions.Turn(state, entity, attack.Into.Index, default));
                    else Hit(state, attack, entity, cell, kind);
                }
                if (!attack.Into.IsNone) SetOffMade(state, attack);
            }
        }

        /// <summary>
        /// 它吃不吃这一下。「打不打得动」全写在这里，匹配、攻击、寻路都来问：还没有打空；不是这一轮刚合成的；要吃这类伤害；
        /// 攻击和它都有颜色时，它的颜色还要在里面；最后没有系统拦着，见 <see cref="IGuard"/>。
        /// </summary>
        public static bool Accepts(GameState state, Entity entity, DamageKinds kind, Colors color)
        {
            if (!state.World.TryGet(entity, out Health health) || health.Current == 0 || (health.Takes & kind) == 0 || state.JustMade.Contains(entity)) return false;
            if (color != Colors.None && state.World.TryGet(entity, out PieceColor own) && (own.Value & color) == 0) return false;
            return state.Reactions.CanHurt(state, entity, kind, color);
        }

        /// <summary>
        /// 打到这一格，铺在地上的跟不跟着挨打：上面空着，或者是可匹配的、能触发的，就打得到；别的都挡住，可匹配的上面盖着东西也算挡住。
        /// 只看上面是什么，不看它这一下有没有受伤。
        /// </summary>
        public static bool ReachesGround(GameState state, int cell)
        {
            var top = state.Board.Top(cell);
            return top.IsNone || state.World.Has<Trigger>(top) || (state.World.TryGet(top, out PieceColor color) && color.Matchable == YesNo.Yes);
        }

        void FindTargets(GameState state, in Attack attack, ReadOnlySpan<int> cells)
        {
            targets.Clear();
            for (int i = 0; i < cells.Length; i++) Find(state, attack, state.Board.Top(cells[i]), cells[i], KindAt(attack, cells.Length, i));
            if (!attack.Into.IsNone) return;   // 换成别的棋子不算挨打，碰不到地面
            for (int i = 0; i < cells.Length; i++)
            {
                var ground = state.Board.At(Layer.Ground, cells[i]);
                if (ground.IsNone) continue;
                var kind = KindAt(attack, cells.Length, i);
                // 自己触发的那一下只打它自己。
                if (kind == DamageKinds.None ? state.Board.Top(cells[i]).IsNone : ReachesGround(state, cells[i])) Find(state, attack, ground, cells[i], kind);
            }
        }

        static DamageKinds KindAt(in Attack attack, int cells, int i) => i < cells - attack.Splash ? attack.Kind : DamageKinds.Splash;

        void Find(GameState state, in Attack attack, Entity entity, int cell, DamageKinds kind)
        {
            if (entity.IsNone) return;
            if (kind != DamageKinds.None && !Accepts(state, entity, kind, attack.Color)) return;   // None 是自己触发的，不问吃哪类
            // 占多格的棋子会被找到好几次：默认只算一次，带「按格受伤」的才每格都算。
            if (!state.World.Get<Unit>(entity).IsSingleCell && FoundBefore(entity, targets.Count) && !state.World.Has<HitPerCell>(entity)) return;
            targets.Add((entity, cell, kind));
        }

        /// <summary>前 <paramref name="count"/> 个里有没有它。</summary>
        bool FoundBefore(Entity entity, int count)
        {
            for (int i = 0; i < count; i++) if (targets[i].Entity == entity) return true;
            return false;
        }

        /// <summary>这一格原来找到的已经被带走了，再找一遍，添在最后。刚放出来的不算；地面原来就打得到的，早就在里面了。</summary>
        /// <param name="newest">这次攻击开始时最新的实体编号。</param>
        void LookAgain(GameState state, in Attack attack, int cell, DamageKinds kind, int newest)
        {
            Entity top = state.Board.Top(cell), ground = state.Board.At(Layer.Ground, cell);
            if (top.Id > newest) return;
            Find(state, attack, top, cell, kind);
            if (ground.IsNone || !attack.Into.IsNone || !ReachesGround(state, cell)) return;
            for (int i = 0; i < targets.Count; i++) if (targets[i].Entity == ground && targets[i].Cell == cell) return;
            Find(state, attack, ground, cell, kind);
        }

        /// <summary>发起的那一格也放上一个，然后全部一起触发：先都扣血，它们引起的攻击排在后面。</summary>
        void SetOffMade(GameState state, in Attack attack)
        {
            if (state.Board.At(Layer.Main, attack.Origin).IsNone) made.Add(Lifecycle.Spawn(state, attack.Into.Index, attack.Origin, attack.Axis));
            foreach (var entity in made) TriggerSystem.SetOff(state, entity);
            made.Clear();
        }

        void Hit(GameState state, in Attack attack, Entity entity, int cell, DamageKinds kind)
        {
            ref var health = ref state.World.Get<Health>(entity);
            int before = health.Current;
            if (health.Current == 0) return;   // 打空了还留着的
            if (health.KeepsHealth == YesNo.No) health.Current = Math.Max(0, health.Current - attack.Damage);
            state.Events.Add(GameEvent.Damaged(entity, cell, health.Current, kind));
            int lost = before - health.Current;
            Counts.Report(state, CountKind.Struck, entity, cell: cell);
            if (lost > 0) Counts.Report(state, CountKind.HealthLost, entity, lost, cell);
            state.Reactions.Hurt(state, entity, attack, kind, cell);
            // 上面这一句可能已经给它回了血，或者让它离开了。下面问「要不要留下」时也一样。
            if (!state.World.IsAlive(entity) || state.World.Get<Health>(entity).Current > 0) return;
            if (!state.Reactions.Emptied(state, entity) && state.World.IsAlive(entity)) Lifecycle.Die(state, entity);
        }
    }
}
