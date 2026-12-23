using Match3.Ecs;

namespace Match3.Game
{
    public enum EventKind
    {
        /// <summary>Entity 和 Other 交换了位置，Entity 从 From 到 To。</summary>
        Swapped,
        /// <summary>玩家点了 To 格的 Entity。</summary>
        Clicked,
        /// <summary>开始结算一次攻击：Entity 是来源（连线没有来源），To 是发起的格子，Damage 是伤害类型。</summary>
        Attacked,
        /// <summary>To 格的 Entity 挨了一下，Value 是剩下的血量。</summary>
        Damaged,
        /// <summary>To 格的 Entity 死亡，随即从棋盘上拿走。</summary>
        Died,
        /// <summary>To 格的 Entity 离场，但不是死亡。</summary>
        Left,
        /// <summary>Entity 从 From 掉到 To。</summary>
        Fell,
        /// <summary>新棋子 Entity 出现在 To 格。From 是它在顶上排第几个：−1 是第一个，−2 是第二个。Piece、Color 是它的样子。</summary>
        Spawned,
    }

    /// <summary>核心里发生的一件事。画面只照着这些播放，不参与计算。</summary>
    public readonly struct GameEvent
    {
        public readonly EventKind Kind;
        public readonly Entity Entity;
        public readonly Entity Other;
        public readonly int From;
        public readonly int To;
        public readonly int Value;
        public readonly DamageKinds Damage;
        public readonly int Piece;
        public readonly Colors Color;

        GameEvent(EventKind kind, Entity entity, int to, int from = 0, Entity other = default, int value = 0,
            DamageKinds damage = DamageKinds.None, int piece = 0, Colors color = Colors.None)
        {
            Kind = kind;
            Entity = entity;
            Other = other;
            From = from;
            To = to;
            Value = value;
            Damage = damage;
            Piece = piece;
            Color = color;
        }

        internal static GameEvent Swapped(Entity a, Entity b, int from, int to) => new GameEvent(EventKind.Swapped, a, to, from, b);
        internal static GameEvent Clicked(Entity entity, int cell) => new GameEvent(EventKind.Clicked, entity, cell);
        internal static GameEvent Attacked(in Attack attack) => new GameEvent(EventKind.Attacked, attack.Source, attack.Origin, value: attack.Damage, damage: attack.Kind);
        internal static GameEvent Damaged(Entity entity, int cell, int left) => new GameEvent(EventKind.Damaged, entity, cell, value: left);
        internal static GameEvent Died(Entity entity, int cell) => new GameEvent(EventKind.Died, entity, cell);
        internal static GameEvent Left(Entity entity, int cell) => new GameEvent(EventKind.Left, entity, cell);
        internal static GameEvent Fell(Entity entity, int from, int to) => new GameEvent(EventKind.Fell, entity, to, from);
        internal static GameEvent Spawned(Entity entity, int from, int to, int piece, Colors color)
            => new GameEvent(EventKind.Spawned, entity, to, from, piece: piece, color: color);

        public override string ToString()
        {
            switch (Kind)
            {
                case EventKind.Swapped: return "交换 " + Entity + "↔" + Other + " " + From + "→" + To;
                case EventKind.Attacked: return "攻击 " + Damage + " 来自 " + Entity + " @" + To;
                case EventKind.Damaged: return "挨打 " + Entity + " @" + To + " 剩 " + Value;
                case EventKind.Fell: return "下落 " + Entity + " " + From + "→" + To;
                case EventKind.Spawned: return "补充 " + Entity + " →" + To + " 棋子 " + Piece + " " + Color;
                default: return Kind + " " + Entity + " @" + To;
            }
        }
    }
}
