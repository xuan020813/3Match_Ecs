using System;
using System.Collections.Generic;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>一次攻击。匹配、爆炸、寻路、彩球都是它，只是伤害类型、颜色和盖住的格子不同。</summary>
    public readonly struct Attack
    {
        public Attack(Entity source, DamageKinds kind, int damage, int origin, Colors color = Colors.None, int splash = 0, PieceRef into = default, Axes axis = Axes.None,
            Directions direction = Directions.None, bool untilEmpty = false, Area area = default, int width = 1, int height = 1, Entity victim = default)
        {
            Source = source;
            Kind = kind;
            Damage = damage;
            Origin = origin;
            Color = color;
            Splash = splash;
            Into = into;
            Axis = axis;
            Direction = direction;
            UntilEmpty = untilEmpty;
            Area = area;
            Width = width;
            Height = height;
            Victim = victim;
        }

        /// <summary>谁发起的。匹配是棋盘发起的，没有来源。</summary>
        public readonly Entity Source;
        public readonly DamageKinds Kind;
        public readonly int Damage;
        /// <summary>从哪一格发起。</summary>
        public readonly int Origin;
        /// <summary>匹配的是哪种颜色，或者彩球选中的那几种。爆炸和寻路没有颜色，什么颜色都打。</summary>
        public readonly Colors Color;
        /// <summary>盖住的格子里，排在最后的这么多格受「溅射」；其余的受 <see cref="Kind"/>。</summary>
        public readonly int Splash;
        /// <summary>打中的单格棋子不受伤，原地换成这种，发起的那一格也放上一个，全部换完再一起触发。盖在上面的东西照样受伤。没有选就是普通的攻击。</summary>
        public readonly PieceRef Into;
        /// <summary>发起的棋子是横是竖。要转换时，发起的那一格放上的也是这样，别的都随机。</summary>
        public readonly Axes Axis;
        /// <summary>发起的棋子朝着哪一边，只给画面看。</summary>
        public readonly Directions Direction;
        /// <summary>照盖住的格子的先后，一格一格地打，每一格都打到再打也没有变化为止。</summary>
        public readonly bool UntilEmpty;
        /// <summary>
        /// 盖住的格子是照什么范围、以占几格的棋子为中心算的。轮到它时还要看一眼谁挡在前面，见 <see cref="BlastLines"/>；
        /// 排队时不看，因为排在前面的攻击可能会把挡着的先打掉。不是爆炸和寻路的不用给。
        /// </summary>
        public readonly Area Area;
        public readonly int Width, Height;
        /// <summary>这一颗不管吃不吃、还剩几点血，直接死亡，也不算挨打。盖住的格子里别的照常。</summary>
        public readonly Entity Victim;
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
