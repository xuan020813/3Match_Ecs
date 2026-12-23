using System;
using Match3.Ecs;

namespace Match3.Game
{
    [Flags]
    public enum DamageKinds
    {
        None = 0,
        [Label("连线")] Match = 1,
        /// <summary>旁边发生了消除。现在还没有系统发起这种伤害，做障碍时再加。</summary>
        [Label("波及")] Splash = 2,
        [Label("技能")] Skill = 4,
    }

    /// <summary>有血量，会挨打。扣到 0 就死亡。</summary>
    [Serializable, Component("血量")]
    public struct Health
    {
        [Field("初始值", Min = 1)] public int Max;
        [Field("吃哪类伤害")] public DamageKinds Takes;
        [NonSerialized] public int Current;
    }

    /// <summary>
    /// 占多格的棋子被同一次攻击盖住几格就挨几下。没有这个组件时，同一次攻击只算一下。
    /// </summary>
    [Serializable, Component("按格受伤"), Requires(typeof(Health))]
    public struct HitPerCell { }
}
