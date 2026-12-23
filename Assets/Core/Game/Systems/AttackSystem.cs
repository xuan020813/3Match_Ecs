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
        readonly List<(Entity Entity, int Cell)> targets = new List<(Entity, int)>();

        public AttackSystem(Lifecycle lifecycle) { this.lifecycle = lifecycle; }

        /// <summary>结算到队列清空为止，包括途中新排进来的。</summary>
        public void Run(GameState state)
        {
            while (state.Attacks.TryDequeue(out var attack, out var cells))
            {
                state.Events.Add(GameEvent.Attacked(attack));
                FindTargets(state, attack, cells);
                for (int i = 0; i < targets.Count; i++)
                    if (state.World.IsAlive(targets[i].Entity)) Hit(state, attack, targets[i].Entity, targets[i].Cell);
            }
        }

        /// <summary>它吃不吃这一下：要吃这类伤害；攻击和它都有颜色时，还要同色。</summary>
        public static bool Accepts(GameState state, Entity entity, DamageKinds kind, Colors color)
        {
            if (!state.World.TryGet(entity, out Health health) || (health.Takes & kind) == 0) return false;
            return color == Colors.None || !state.World.TryGet(entity, out PieceColor own) || own.Value == color;
        }

        void FindTargets(GameState state, in Attack attack, ReadOnlySpan<int> cells)
        {
            targets.Clear();
            for (int i = 0; i < cells.Length; i++)
            {
                int cell = cells[i];
                var entity = state.Board.Top(cell);
                if (entity.IsNone) continue;
                var kind = i < cells.Length - attack.Beside ? attack.Kind : DamageKinds.BesideMatch;
                // 自己触发的直接扣血，不问它吃哪类伤害：引爆，或者参与匹配又没有被盖住。
                bool own = kind == DamageKinds.None || (kind == DamageKinds.Match && entity == state.Board.At(Layer.Main, cell));
                if (!own && !Accepts(state, entity, kind, attack.Color)) continue;
                // 占多格的棋子会被找到好几次：默认只算一次，带「按格受伤」的才每格都算。
                if (!state.World.Get<Unit>(entity).IsSingleCell && AlreadyFound(entity) && !state.World.Has<HitPerCell>(entity)) continue;
                targets.Add((entity, cell));
            }
        }

        bool AlreadyFound(Entity entity)
        {
            for (int i = 0; i < targets.Count; i++) if (targets[i].Entity == entity) return true;
            return false;
        }

        void Hit(GameState state, in Attack attack, Entity entity, int cell)
        {
            ref var health = ref state.World.Get<Health>(entity);
            health.Current = Math.Max(0, health.Current - attack.Damage);
            state.Events.Add(GameEvent.Damaged(entity, cell, health.Current));
            if (health.Current == 0) lifecycle.Die(state, entity);
        }
    }
}
