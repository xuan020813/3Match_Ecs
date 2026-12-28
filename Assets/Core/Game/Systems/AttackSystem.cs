using System;
using System.Collections.Generic;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 攻击结算：从队列里逐个取出攻击。先看清楚每一格最上层是谁、打不打得到地面，再一起打；
    /// 所以盖在上面的被打掉后，露出来的棋子不会在同一次攻击里接着挨打。上面的都打完，才打地面。
    /// 只有一种要再看一眼：那一格还没有轮到，上面的就因为前面挨打的一颗离开了，例如被同组的带走，这一下就打它底下的。
    /// </summary>
    sealed class AttackSystem
    {
        /// <summary>这次攻击打到的一格上是谁。</summary>
        struct Target
        {
            public Entity Entity;
            public int Cell;
            public DamageKinds Kind;
            /// <summary>打得动。打不动的也记下，因为它可能轮不到就离开了。</summary>
            public bool Takes;
            /// <summary>已经挨过这一下。</summary>
            public bool Struck;
            /// <summary>整组只算一下的，它是哪一组的；各算各的就是 0。链条和「整片收起」的整组只算一下，「两端都是头」的两头各算各的。</summary>
            public int Shared;
        }

        readonly List<Target> targets = new List<Target>();
        readonly List<Entity> made = new List<Entity>();   // 这次攻击里换上来的
        int[] reached = new int[0];   // 有挡住的时候，还打得到哪几格
        readonly WaterSystem water = new WaterSystem();

        /// <summary>结算到队列清空为止，包括途中新排进来的。给了 <paramref name="count"/> 就只结算这么多次。</summary>
        public void Run(GameState state, int count = int.MaxValue)
        {
            while (count-- > 0 && state.Attacks.TryDequeue(out var attack, out var cells))
            {
                state.Events.Add(GameEvent.Attacked(attack));
                if (BlastLines.AnyStop(state, attack.Start.Area.Shape)) cells = Reached(state, attack, cells);
                if (attack.UntilEmpty)
                {
                    targets.Clear();
                    foreach (int cell in cells) HitUntilEmpty(state, attack, cell);
                    water.Spread(state, attack);
                    continue;
                }
                state.HitEnough.Clear();
                FindTargets(state, attack, cells);
                water.Look(state, attack, cells);
                int newest = Newest(state);
                for (int i = 0; i < targets.Count; i++)   // 打的时候后面还会添上
                {
                    var target = targets[i];
                    var entity = target.Entity;
                    if (!state.World.IsAlive(entity))
                    {
                        if (!StruckBefore(i, entity)) LookAgain(state, attack, target, newest);
                        continue;
                    }
                    if (!target.Takes || (target.Shared != 0 && StruckBefore(i, shared: target.Shared))) continue;
                    target.Struck = true;
                    targets[i] = target;
                    if (entity == attack.Victim) Lifecycle.Die(state, entity);
                    // 颜色和方向不沿用，每一颗都重新随机。
                    else if (!attack.Into.IsNone && target.Kind == attack.Kind && CanConvert(state, entity)) made.Add(BoardActions.Turn(state, entity, attack.Into.Index, default));
                    else Hit(state, attack, entity, target.Cell, target.Kind);
                }
                if (!attack.Into.IsNone) SetOffMade(state, attack);
                water.Spread(state, attack);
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
        /// 打到这一格，铺在地上的跟不跟着挨打：上面空着，或者是可匹配的、能触发的、要走到出口的、铺给链条吃的，就打得到；别的都挡住，可匹配的上面盖着东西也算挡住。
        /// 只看上面是什么，不看它这一下有没有受伤。
        /// </summary>
        public static bool ReachesGround(GameState state, int cell)
        {
            var top = state.Board.Top(cell);
            return top.IsNone || state.World.Has<Trigger>(top) || state.World.Has<ExitCollect>(top) || (state.World.TryGet(top, out PieceColor color) && color.Matchable == YesNo.Yes) || ChainSystem.IsPath(state, top);
        }

        /// <summary>这种伤害打这一格，有没有谁会挨到。不带颜色，也不看有没有挡住。</summary>
        public static bool Hurts(GameState state, int cell, DamageKinds kind)
        {
            Entity top = state.Board.Top(cell), ground = state.Board.At(Layer.Ground, cell);
            return (!top.IsNone && Accepts(state, top, kind, Colors.None)) || (!ground.IsNone && ReachesGround(state, cell) && Accepts(state, ground, kind, Colors.None));
        }

        /// <summary>最新的实体编号。编号比它大的，就是以后才出现的。</summary>
        static int Newest(GameState state) => state.World.Count == 0 ? 0 : state.World.At(state.World.Count - 1).Id;

        /// <summary>
        /// 停在这一格，打一下看一下：有什么变了就接着打，没有就算打完了。先打上面的，再打它们不挡着的地面。
        /// 到了以后才出现在这一格的不打；装在壳里的本来就在，露出来接着打。
        /// </summary>
        void HitUntilEmpty(GameState state, in Attack attack, int cell)
        {
            int newest = Newest(state);
            while (Changes(state, attack, state.Board.Top(cell), cell, newest)) { }
            if (!ReachesGround(state, cell)) return;
            while (Changes(state, attack, state.Board.At(Layer.Ground, cell), cell, newest)) { }
            water.Look(state, attack, cell, attack.Kind);   // 打完才看：碎了的雪面不再占着地面
        }

        /// <summary>
        /// 打它一下，返回有没有让什么变了。只看结果，不认是哪个组件：它的血少了，它不在这里了，或者有谁因此没了，例如链条短了一节。
        /// 只是挨了一下不算，打空以后又回满的也不算。每一下都是新的一次，所以整条只算一下的链条，每一下也都短一节。
        /// </summary>
        bool Changes(GameState state, in Attack attack, Entity entity, int cell, int newest)
        {
            if (entity.IsNone || entity.Id > newest || StruckElsewhere(state, entity, cell) || !Accepts(state, entity, attack.Kind, attack.Color)) return false;
            targets.Add(new Target { Entity = entity, Cell = cell, Struck = true });
            state.HitEnough.Clear();
            int health = state.World.Get<Health>(entity).Current, stood = state.World.Get<Unit>(entity).Cell, events = state.Events.Count;
            Hit(state, attack, entity, cell, attack.Kind);
            if (!state.World.IsAlive(entity) || state.World.Get<Health>(entity).Current < health || state.World.Get<Unit>(entity).Cell != stood) return true;
            for (int i = events; i < state.Events.Count; i++)
            {
                var happened = state.Events[i];
                if ((happened.Kind == EventKind.Died && happened.Value == 0) || happened.Kind == EventKind.Left) return true;   // 被放出来的顶替掉的不算
            }
            return false;
        }

        /// <summary>在前面的格挨过了，又碰到它：走过来的，或者占多格、不按格受伤的。</summary>
        bool StruckElsewhere(GameState state, Entity entity, int cell)
        {
            if (!state.World.Get<Unit>(entity).IsSingleCell && state.World.Has<HitPerCell>(entity)) return false;
            foreach (var target in targets) if (target.Entity == entity && target.Cell != cell) return true;
            return false;
        }

        ReadOnlySpan<int> Reached(GameState state, in Attack attack, ReadOnlySpan<int> cells)
        {
            if (reached.Length < cells.Length) reached = new int[state.Board.CellCount];
            cells.CopyTo(reached);
            return new ReadOnlySpan<int>(reached, 0, BlastLines.Trim(state, attack.Origin, attack.Start, reached.AsSpan(0, cells.Length)));
        }

        void FindTargets(GameState state, in Attack attack, ReadOnlySpan<int> cells)
        {
            targets.Clear();
            if (attack.Kind == DamageKinds.None && !attack.Source.IsNone)   // 自己触发的那一下只打它自己；还没有轮到就没了的，不算到这一格别的东西头上
            {
                if (state.World.IsAlive(attack.Source)) Find(state, attack, attack.Source, attack.Origin, attack.Kind);
                return;
            }
            if (!attack.Victim.IsNone) targets.Add(new Target { Entity = attack.Victim, Cell = attack.Origin, Kind = attack.Kind, Takes = true });
            for (int i = 0; i < cells.Length; i++) Find(state, attack, state.Board.Top(cells[i]), cells[i], KindAt(attack, cells.Length, i));
            for (int i = 0; i < cells.Length; i++)
            {
                if (OnlyConverts(state, attack, state.Board.Top(cells[i]))) continue;
                var ground = state.Board.At(Layer.Ground, cells[i]);
                if (ground.IsNone) continue;
                var kind = KindAt(attack, cells.Length, i);
                // 沙盒里直接打掉的，只打最上面那个。
                if (kind == DamageKinds.None ? state.Board.Top(cells[i]).IsNone : ReachesGround(state, cells[i])) Find(state, attack, ground, cells[i], kind);
            }
        }

        /// <summary>这一格上只是换成别的棋子，不算挨打，碰不到地面；换不了的照常挨打，也就照常碰到。</summary>
        static bool OnlyConverts(GameState state, in Attack attack, Entity top) => !attack.Into.IsNone && (top.IsNone || CanConvert(state, top));

        /// <summary>能不能换成别的棋子：棋子层上占一格的，没有勾「不会被换掉」，里面没有装着东西。</summary>
        static bool CanConvert(GameState state, Entity entity)
            => BoardRules.CanMake(state.Config.Pieces[state.World.Get<Unit>(entity).Piece]) && !state.World.Has<Container>(entity)
                && (!state.World.TryGet(entity, out PieceColor color) || color.Irreplaceable == YesNo.No);

        static DamageKinds KindAt(in Attack attack, int cells, int i) => i < cells - attack.Splash ? attack.Kind : DamageKinds.Splash;

        void Find(GameState state, in Attack attack, Entity entity, int cell, DamageKinds kind)
        {
            if (entity.IsNone || entity == attack.Victim) return;
            bool takes = kind == DamageKinds.None || Accepts(state, entity, kind, attack.Color);   // None 是自己触发的，不问吃哪类
            // 占多格的棋子会被找到好几次：默认只算一次，带「按格受伤」的才每格都算。
            if (!state.World.Get<Unit>(entity).IsSingleCell && Found(entity) && !state.World.Has<HitPerCell>(entity)) takes = false;
            bool shared = state.World.Has<RollUp>(entity) || (state.World.TryGet(entity, out Chain chain) && chain.Kind != ChainKind.BothEnds);
            targets.Add(new Target { Entity = entity, Cell = cell, Kind = kind, Takes = takes, Shared = shared ? Groups.Of(state, entity) : 0 });
        }

        /// <param name="cell">只看这一格；不给就是哪一格都算。</param>
        bool Found(Entity entity, int cell = -1)
        {
            foreach (var target in targets) if (target.Entity == entity && (cell >= 0 ? target.Cell == cell : target.Takes)) return true;
            return false;
        }

        /// <summary>第 <paramref name="count"/> 个以前，它挨过没有，或者整组只算一下的，这一组有谁挨过没有。</summary>
        bool StruckBefore(int count, Entity entity = default, int shared = 0)
        {
            for (int i = 0; i < count; i++) if (targets[i].Struck && (shared != 0 ? targets[i].Shared == shared : targets[i].Entity == entity)) return true;
            return false;
        }

        /// <summary>这一格原来的已经不在了，再找一遍，添在最后。刚放出来的、刚从壳里露出来的不算；地面原来就打得到的，早就在里面了。</summary>
        /// <param name="newest">这次攻击开始时最新的实体编号。</param>
        void LookAgain(GameState state, in Attack attack, in Target gone, int newest)
        {
            Entity top = state.Board.Top(gone.Cell), ground = state.Board.At(Layer.Ground, gone.Cell);
            if (top.Id > newest || state.HitEnough.Contains(top) || (StruckBefore(targets.Count, top) && state.World.Get<Unit>(top).IsSingleCell)) return;   // 挨过了才走进来的，也不再算
            Find(state, attack, top, gone.Cell, gone.Kind);
            if (!OnlyConverts(state, attack, top) && ReachesGround(state, gone.Cell) && !Found(ground, gone.Cell)) Find(state, attack, ground, gone.Cell, gone.Kind);
            water.Look(state, attack, gone.Cell, gone.Kind);
        }

        /// <summary>发起的那一格也放上一个，然后全部一起触发：先都扣血，它们引起的攻击排在后面。发起的那一格是玩家换来的，另一格只跟着这一个。</summary>
        void SetOffMade(GameState state, in Attack attack)
        {
            if (state.Board.At(Layer.Main, attack.Origin).IsNone) made.Add(Lifecycle.Spawn(state, attack.Into.Index, attack.Origin, attack.Axis));
            foreach (var entity in made) TriggerSystem.SetOff(state, entity, state.World.Get<Unit>(entity).Cell == attack.Origin ? attack.Start.Other : -1);
            made.Clear();
        }

        void Hit(GameState state, in Attack attack, Entity entity, int cell, DamageKinds kind)
        {
            ref var health = ref state.World.Get<Health>(entity);
            int before = ShieldSystem.Behind(state.World, entity);
            if (health.Current == 0 || state.HitEnough.Contains(entity)) return;   // 打空了还留着的；这次攻击里挨够了的
            if (health.KeepsHealth == YesNo.No) health.Current = Math.Max(0, health.Current - attack.Damage);
            state.Events.Add(GameEvent.Damaged(entity, cell, health.Current, kind));
            int lost = before - ShieldSystem.Behind(state.World, entity);
            Counts.Report(state, CountKind.Struck, entity, cell: cell);
            if (lost > 0) Counts.Report(state, CountKind.HealthLost, entity, lost, cell);
            state.Reactions.Hurt(state, entity, attack, kind, cell);
            // 上面这一句可能已经给它回了血，或者让它离开了。下面问「要不要留下」时也一样。
            if (!state.World.IsAlive(entity) || state.World.Get<Health>(entity).Current > 0) return;
            if (!state.Reactions.Emptied(state, entity) && state.World.IsAlive(entity)) Lifecycle.Die(state, entity);
        }
    }
}
