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
                FindTargets(state, cells);
                for (int i = 0; i < targets.Count; i++)
                    if (state.World.IsAlive(targets[i].Entity)) Hit(state, attack, targets[i].Entity, targets[i].Cell);
            }
        }

        void FindTargets(GameState state, ReadOnlySpan<int> cells)
        {
            targets.Clear();
            foreach (int cell in cells)
            {
                var entity = state.Board.Top(cell);
                if (entity.IsNone) continue;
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
            if (!state.World.Has<Health>(entity)) return;
            ref var health = ref state.World.Get<Health>(entity);
            if ((health.Takes & attack.Kind) == 0) return;
            health.Current = Math.Max(0, health.Current - attack.Damage);
            state.Events.Add(GameEvent.Damaged(entity, cell, health.Current));
            if (health.Current == 0) lifecycle.Die(state, entity);
        }
    }
}
