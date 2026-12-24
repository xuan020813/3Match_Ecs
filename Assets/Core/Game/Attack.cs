using System;
using System.Collections.Generic;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 一次攻击从哪里出发、怎么往外打。只用来看它带不带水，见 <see cref="WaterSystem"/>，打谁不看这里。不给就是只看发起的那一格。
    /// </summary>
    public readonly struct AttackStart
    {
        public AttackStart(Area area = default, Axes axis = Axes.None, int width = 0, int height = 0, int other = -1, bool wet = false)
        {
            Area = area;
            Axis = axis;
            Width = width;
            Height = height;
            swapped = other + 1;
            Wet = wet;
        }

        readonly int swapped;

        public readonly Area Area;
        /// <summary>「整排」往哪边。</summary>
        public readonly Axes Axis;
        /// <summary>发起的棋子就在 <see cref="Attack.Origin"/> 上，占这么大。不在那里的是 0：匹配没有发起的棋子，寻路打的是落点。</summary>
        public readonly int Width, Height;
        /// <summary>因为玩家交换才有的这次攻击，交换的另一格；不是就是 −1。</summary>
        public int Other => swapped - 1;
        /// <summary>出发时已经看过，带着水。寻路用：它出发的地方不在 <see cref="Attack.Origin"/>。</summary>
        public readonly bool Wet;
    }

    /// <summary>一次攻击。匹配、爆炸、寻路、彩球都是它，只是伤害类型、颜色和盖住的格子不同。</summary>
    public readonly struct Attack
    {
        public Attack(Entity source, DamageKinds kind, int damage, int origin, Colors color = Colors.None, int splash = 0, PieceRef into = default, Axes axis = Axes.None, AttackStart start = default)
        {
            Source = source;
            Kind = kind;
            Damage = damage;
            Origin = origin;
            Color = color;
            Splash = splash;
            Into = into;
            Axis = axis;
            Start = start;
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
        /// <summary>从哪里出发，带不带水要看它。</summary>
        public readonly AttackStart Start;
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
