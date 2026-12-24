using System;
using Match3.Ecs;

namespace Match3.Game
{
    [Flags]
    public enum DamageKinds
    {
        /// <summary>哪一类都不是。用在攻击上，就是自己触发的那一下：直接扣血，不问吃哪类。</summary>
        None = 0,
        /// <summary>这一格参与了匹配。</summary>
        [Label("匹配")] Match = 1,
        /// <summary>上下左右挨着的格子参与了匹配，自己没有。</summary>
        [Label("溅射")] Splash = 2,
        /// <summary>在爆炸的范围里。</summary>
        [Label("爆炸")] Explosion = 4,
    }

    /// <summary>棋子只会因为挨了自己吃的伤害而消除，参与匹配的也一样。只有自己触发的那一下不问吃哪类。</summary>
    [Serializable, Component("血量", "该组件允许棋子受到伤害，血量扣到 0 就被消除。")]
    public struct Health
    {
        [Field("最大值", Min = 1)] public int Max;
        [Field("吃哪类伤害")] public DamageKinds Takes;
        /// <summary>挨打照样算数：有事件，会通知，也挡住下面，只是血量不变，所以不会打空。自己触发的那一下也一样。只有别的组件能让它离场。</summary>
        [Field("不扣血", Optional = true)] public YesNo KeepsHealth;
        [NonSerialized, Opening("开局血量", nameof(Max), "满的")] public int Current;
    }

    /// <summary>没有这个组件时，同一次攻击只算一下。</summary>
    [Serializable, Component("按格受伤", "该组件允许占多格的棋子，被同一次攻击盖住几格就挨几下。"), Requires(typeof(Health))]
    public struct HitPerCell { }
}
