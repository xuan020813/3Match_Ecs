using System;
using System.Collections.Generic;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>一次攻击。匹配、爆炸、寻路都是它，只是伤害类型、颜色和盖住的格子不同。</summary>
    public readonly struct Attack
    {
        public Attack(Entity source, DamageKinds kind, int damage, int origin, Colors color = Colors.None, int splash = 0)
        {
            Source = source;
            Kind = kind;
            Damage = damage;
            Origin = origin;
            Color = color;
            Splash = splash;
        }

        /// <summary>谁发起的。匹配是棋盘发起的，没有来源。</summary>
        public readonly Entity Source;
        public readonly DamageKinds Kind;
        public readonly int Damage;
        /// <summary>从哪一格发起。</summary>
        public readonly int Origin;
        /// <summary>匹配的是哪种颜色。爆炸和寻路没有颜色，什么颜色都打。</summary>
        public readonly Colors Color;
        /// <summary>盖住的格子里，排在最后的这么多格受「溅射」；其余的受 <see cref="Kind"/>。</summary>
        public readonly int Splash;
    }

    /// <summary>等着结算的攻击，先来先结算。</summary>
    public sealed class AttackQueue
    {
        readonly EventQueue<Attack> queue = new EventQueue<Attack>();

        public int Count => queue.Count;
        public void Enqueue(in Attack attack, ReadOnlySpan<int> cells) => queue.Enqueue(attack, cells);
        internal bool TryDequeue(out Attack attack, out ReadOnlySpan<int> cells) => queue.TryDequeue(out attack, out cells);
        internal void Clear() => queue.Clear();
    }
}
