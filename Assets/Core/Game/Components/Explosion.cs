using System;
using Match3.Ecs;

namespace Match3.Game
{
    [Serializable, Component("爆炸", "该组件允许棋子被消除后炸开，对范围内每一格造成爆炸伤害。"), Requires(typeof(Health))]
    public struct Explosion
    {
        [Field("范围")] public Area Area;
        [Field("伤害", Min = 1)] public int Damage;
    }
}
