using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>寻路时怎么选终点。</summary>
    public enum SeekRule
    {
        /// <summary>「寻路优先级」最高的一格，一样高的随机选。</summary>
        [Label("优先级最高")] HighestPriority,
    }

    /// <summary>
    /// 等这一步的爆炸和连锁都打完、棋子下落之前才选终点；有好几次时，前一次打完，后一次再选。
    /// </summary>
    [Serializable, Component("寻路", "该组件允许棋子被消除后飞向终点造成伤害，可以飞好几次。"), Requires(typeof(Health))]
    public struct Seek
    {
        [Field("终点规则")] public SeekRule Rule;
        [Field("次数", Min = 1, Max = 20)] public int Count;
        /// <summary>只能选一类。「溅射」是匹配带出来的，不能单独发出。</summary>
        [Field("伤害类型", One = true, Except = (int)DamageKinds.Splash)] public DamageKinds Kind;
        /// <summary>以终点那一格为中心。</summary>
        [Field("伤害范围")] public Area Area;
        [Field("伤害", Min = 1)] public int Damage;
    }

    /// <summary>没有这个组件就不会被选中。</summary>
    [Serializable, Component("寻路优先级", "该组件允许棋子被「寻路」选为终点，数值越大越先被选中。"), Requires(typeof(Health))]
    public struct SeekPriority
    {
        [Field("数值", Min = 0)] public int Value;
    }
}
