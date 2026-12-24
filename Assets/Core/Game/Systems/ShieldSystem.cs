using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>护盾还在时只吃指定的伤害。打掉护盾的那一次攻击，打在它别的格上的都作废。</summary>
    sealed class ShieldSystem : IGuard, IOnHurt
    {
        /// <summary>护盾还在。没有「护盾」的就是不在。</summary>
        public static bool IsUp(World world, Entity entity)
            => world.TryGet(entity, out Shield shield) && Lost(world, entity) < shield.Count;

        /// <summary>剩下的血里，不是护盾的有几点。「扣血」的目标只算这些；没有「护盾」的，就是剩下的全部。</summary>
        public static int Behind(World world, Entity entity)
        {
            if (!world.TryGet(entity, out Health health)) return 0;
            world.TryGet(entity, out Shield shield);
            return Math.Min(health.Current, health.Max - shield.Count);
        }

        static int Lost(World world, Entity entity)
        {
            var health = world.Get<Health>(entity);
            return health.Max - health.Current;
        }

        public bool CanHurt(GameState state, Entity entity, DamageKinds kind, Colors color)
            => !IsUp(state.World, entity) || (state.World.Get<Shield>(entity).Takes & kind) != 0;

        public void OnHurt(GameState state, Entity entity, in Attack attack, DamageKinds kind, int cell)
        {
            if (!state.World.TryGet(entity, out Shield shield) || IsUp(state.World, entity)) return;
            if (Lost(state.World, entity) - attack.Damage < shield.Count) state.HitEnough.Add(entity);   // 就是这一下打掉的
        }
    }
}
