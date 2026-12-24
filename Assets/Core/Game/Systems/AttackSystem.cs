using System;
using System.Collections.Generic;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 攻击结算：从队列里逐个取出攻击。先看清楚每一格最上层是谁，再一起打；
    /// 所以盖在上面的被打掉后，露出来的棋子不会在同一次攻击里接着挨打。
    /// </summary>
    sealed class AttackSystem
    {
        readonly Lifecycle lifecycle;
        readonly List<(Entity Entity, int Cell, DamageKinds Kind)> targets = new List<(Entity, int, DamageKinds)>();
        readonly List<Entity> made = new List<Entity>();   // 这次攻击里换上来的

        public AttackSystem(Lifecycle lifecycle) { this.lifecycle = lifecycle; }

        /// <summary>结算到队列清空为止，包括途中新排进来的。给了 <paramref name="count"/> 就只结算这么多次。</summary>
        public void Run(GameState state, int count = int.MaxValue)
        {
            while (count-- > 0 && state.Attacks.TryDequeue(out var attack, out var cells))
            {
                state.Events.Add(GameEvent.Attacked(attack));
                FindTargets(state, attack, cells);
                foreach (var (entity, cell, kind) in targets)
                {
                    if (!state.World.IsAlive(entity)) continue;
                    if (!attack.Into.IsNone && kind == attack.Kind && BoardRules.CanMake(state.Config.Pieces[state.World.Get<Unit>(entity).Piece])) Replace(state, attack, entity, cell);
                    else Hit(state, attack, entity, cell, kind);
                }
                if (!attack.Into.IsNone) SetOffMade(state, attack);
            }
        }

        /// <summary>它吃不吃这一下：不是这一轮刚合成的；要吃这类伤害；攻击和它都有颜色时，它的颜色还要在里面。</summary>
        public static bool Accepts(GameState state, Entity entity, DamageKinds kind, Colors color)
        {
            if (!state.World.TryGet(entity, out Health health) || (health.Takes & kind) == 0 || state.JustMade.Contains(entity)) return false;
            return color == Colors.None || !state.World.TryGet(entity, out PieceColor own) || (own.Value & color) != 0;
        }

        void FindTargets(GameState state, in Attack attack, ReadOnlySpan<int> cells)
        {
            targets.Clear();
            for (int i = 0; i < cells.Length; i++)
            {
                int cell = cells[i];
                var entity = state.Board.Top(cell);
                if (entity.IsNone) continue;
                var kind = i < cells.Length - attack.Splash ? attack.Kind : DamageKinds.Splash;
                if (kind != DamageKinds.None && !Accepts(state, entity, kind, attack.Color)) continue;   // None 是自己触发的，不问吃哪类
                // 占多格的棋子会被找到好几次：默认只算一次，带「按格受伤」的才每格都算。
                if (!state.World.Get<Unit>(entity).IsSingleCell && AlreadyFound(entity) && !state.World.Has<HitPerCell>(entity)) continue;
                targets.Add((entity, cell, kind));
            }
        }

        bool AlreadyFound(Entity entity)
        {
            for (int i = 0; i < targets.Count; i++) if (targets[i].Entity == entity) return true;
            return false;
        }

        /// <summary>原地换成别的棋子。不是死亡，它自己的效果不会发生。</summary>
        void Replace(GameState state, in Attack attack, Entity entity, int cell)
        {
            lifecycle.Leave(state, entity);
            made.Add(lifecycle.Spawn(state, attack.Into.Index, cell));
        }

        /// <summary>发起的那一格也放上一个，然后全部一起触发：先都扣血，它们引起的攻击排在后面。</summary>
        void SetOffMade(GameState state, in Attack attack)
        {
            if (state.Board.At(Layer.Main, attack.Origin).IsNone) made.Add(lifecycle.Spawn(state, attack.Into.Index, attack.Origin, attack.Axis));
            foreach (var entity in made) TriggerSystem.SetOff(state, entity);
            made.Clear();
        }

        void Hit(GameState state, in Attack attack, Entity entity, int cell, DamageKinds kind)
        {
            ref var health = ref state.World.Get<Health>(entity);
            health.Current = Math.Max(0, health.Current - attack.Damage);
            state.Events.Add(GameEvent.Damaged(entity, cell, health.Current, kind));
            if (health.Current == 0) lifecycle.Die(state, entity);
        }
    }
}
