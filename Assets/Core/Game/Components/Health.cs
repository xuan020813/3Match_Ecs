using System;
using Match3.Ecs;

namespace Match3.Game
{
    [Flags]
    public enum DamageKinds
    {
        /// <summary>哪一类都不是。用在攻击上，就是自己触发的：直接扣血，不问吃哪类。</summary>
        None = 0,
        /// <summary>下面的棋子参与了匹配，自己盖在它上面。参与匹配的棋子自己直接扣血，不用吃这一类。</summary>
        [Label("匹配")] Match = 1,
        /// <summary>上下左右挨着的格子参与了匹配，自己没有。</summary>
        [Label("邻格匹配")] BesideMatch = 2,
        /// <summary>在爆炸的范围里。</summary>
        [Label("爆炸")] Explosion = 4,
    }

    /// <summary>有血量，会挨打。扣到 0 就死亡。「吃哪类伤害」只管别人打过来的。</summary>
    [Serializable, Component("血量")]
    public struct Health
    {
        [Field("最大值", Min = 1)] public int Max;
        [Field("吃哪类伤害")] public DamageKinds Takes;
        [NonSerialized] public int Current;
    }

    /// <summary>
    /// 占多格的棋子被同一次攻击盖住几格就挨几下。没有这个组件时，同一次攻击只算一下。
    /// </summary>
    [Serializable, Component("按格受伤"), Requires(typeof(Health))]
    public struct HitPerCell { }
}
