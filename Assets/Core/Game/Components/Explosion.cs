using System;
using Match3.Ecs;

namespace Match3.Game
{
    [Serializable, Component("爆炸", "该组件允许棋子被消除后炸开，对范围内每一格造成爆炸伤害，可以连着炸好几遍。"), Requires(typeof(Health))]
    public struct Explosion
    {
        [Field("范围")] public Area Area;
        [Field("伤害", Min = 1)] public int Damage;
        /// <summary>连着炸几遍，中间不下落。每一遍都重新看最上层是谁，所以盖在上面的炸掉以后，下一遍打得到露出来的。</summary>
        [Field("次数", Min = 1, Max = 9)] public int Count;
        /// <summary>
        /// 不管次数，一格一格地打：这一格打到再打也没有变化了，才去下一格。打不坏的只挨一下。
        /// 有没有变化见 <c>AttackSystem.Changes</c>。
        /// </summary>
        [Field("打到空", Optional = true)] public YesNo UntilEmpty;
    }
}
