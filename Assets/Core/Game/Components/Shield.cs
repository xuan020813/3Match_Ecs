using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>扣掉的血还不到「前几点血」时，只吃「前几点血吃哪类伤害」；扣够了就照「血量」的。回血回到那以上，护盾也跟着回来。</summary>
    [Serializable, Component("护盾", "该组件允许棋子在扣掉前几点血以前，只被指定的伤害打动。打掉护盾的那一次攻击，对它只算一下。"), Requires(typeof(Health))]
    public struct Shield
    {
        [Field("前几点血", Min = 1)] public int Count;
        [Field("前几点血吃哪类伤害")] public DamageKinds Takes;
    }
}
