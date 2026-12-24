using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>报数时计的是什么。名字写在关卡目标的「计」里。</summary>
    public enum CountKind
    {
        /// <summary>死亡，被顶替的也算。离场不算：被组合消耗、变成另一种都不报。</summary>
        [Label("消除")] Cleared,
        /// <summary>扣血，个数是实际扣掉的点数：剩 1 点血挨了 3 点伤害，只算 1。</summary>
        [Label("扣血")] HealthLost,
        /// <summary>挨了一下，没有扣血的也算。和 <see cref="IOnHurt"/> 一样：同一次攻击只算一下，带「按格受伤」的每格一下。</summary>
        [Label("挨打")] Struck,
        /// <summary>到了出口，被收走。</summary>
        [Label("到出口")] Exited,
        /// <summary>拿出了藏在它里面的东西。</summary>
        [Label("拿出")] Found,
        /// <summary>被别的棋子吃掉。</summary>
        [Label("被吃掉")] Eaten,
        /// <summary>一格铺上了水。只有它算的是格子，不是棋子：没有 Entity，Piece 是 <see cref="Goal.NoPiece"/>。</summary>
        [Label("铺满草地")] Watered,
    }

    /// <summary>报的一笔数，见 <see cref="IOnCounted"/>。</summary>
    public readonly struct Counted
    {
        internal Counted(CountKind kind, Entity entity, int piece, Colors color, int amount, int cell, bool replaced)
        {
            Kind = kind;
            Entity = entity;
            Piece = piece;
            Color = color;
            Amount = amount;
            Cell = cell;
            Replaced = replaced;
        }

        public readonly CountKind Kind;
        /// <summary>哪一颗。报的时候它的组件都还在。</summary>
        public readonly Entity Entity;
        /// <summary>它是哪种棋子。</summary>
        public readonly int Piece;
        /// <summary>它现在的颜色，没有颜色就是 None。</summary>
        public readonly Colors Color;
        public readonly int Amount;
        /// <summary>在哪一格。挨打、扣血是打中的那一格，别的是它所在的格。</summary>
        public readonly int Cell;
        /// <summary>只有 <see cref="CountKind.Cleared"/> 会有：是被放出来的顶替掉的，不计入「收集几个」。</summary>
        public readonly bool Replaced;
    }
}
