using Match3.Ecs;

namespace Match3.Game
{
    public enum EventKind
    {
        /// <summary>Entity 和 Other 交换了位置，Entity 从 From 到 To。组合成新棋子的不换位置，只有 <see cref="Merged"/>。</summary>
        Swapped,
        /// <summary>玩家点了 To 格的 Entity。</summary>
        Clicked,
        /// <summary>
        /// 开始结算一次攻击：Entity 是来源（匹配没有来源），To 是发起的格子，Damage 是伤害类型，Traits 是匹配或彩球选中的颜色（彩球可以选好几种），和来源的方向。
        /// 同一个来源可以连着爆炸好几次。
        /// 有来源又有颜色的，就是彩球。后面紧跟着它的全部结果：挨打、死亡，还有被转换的先离场再出现新的。
        /// </summary>
        Attacked,
        /// <summary>To 格的 Entity 挨了一下，Value 是剩下的血量，Damage 是它受的哪类伤害。</summary>
        Damaged,
        /// <summary>To 格的 Entity 死亡，随即从棋盘上拿走。</summary>
        Died,
        /// <summary>To 格的 Entity 离场，但不是死亡。</summary>
        Left,
        /// <summary>From 格的 Entity 合成到了 To 格，它自己已经死亡或马上离场。同一批都记完以后，To 格出现新棋子。</summary>
        Merged,
        /// <summary>寻路：已经死亡的 Entity 从 From 飞到 To，紧接着在那里结算一次攻击。Piece 是它的种类，Traits 是它的颜色和方向。</summary>
        Flew,
        /// <summary>Entity 从 From 掉到 To。</summary>
        Fell,
        /// <summary>新棋子 Entity 出现在 To 格。From 是它在顶上排第几个：−1 是第一个，−2 是第二个；直接出现在格子里的是 0。Piece 是它的种类，Traits 是它的颜色和方向。</summary>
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
        public readonly Traits Traits;

        GameEvent(EventKind kind, Entity entity, int to, int from = 0, Entity other = default, int value = 0,
            DamageKinds damage = DamageKinds.None, int piece = 0, Traits traits = default)
        {
            Kind = kind;
            Entity = entity;
            Other = other;
            From = from;
            To = to;
            Value = value;
            Damage = damage;
            Piece = piece;
            Traits = traits;
        }

        internal static GameEvent Swapped(Entity a, Entity b, int from, int to) => new GameEvent(EventKind.Swapped, a, to, from, b);
        internal static GameEvent Clicked(Entity entity, int cell) => new GameEvent(EventKind.Clicked, entity, cell);
        internal static GameEvent Attacked(in Attack attack) => new GameEvent(EventKind.Attacked, attack.Source, attack.Origin, value: attack.Damage, damage: attack.Kind, traits: new Traits(attack.Color, attack.Axis));
        internal static GameEvent Damaged(Entity entity, int cell, int left, DamageKinds kind) => new GameEvent(EventKind.Damaged, entity, cell, value: left, damage: kind);
        internal static GameEvent Died(Entity entity, int cell) => new GameEvent(EventKind.Died, entity, cell);
        internal static GameEvent Left(Entity entity, int cell) => new GameEvent(EventKind.Left, entity, cell);
        internal static GameEvent Merged(Entity entity, int from, int to) => new GameEvent(EventKind.Merged, entity, to, from);
        internal static GameEvent Flew(Entity entity, int piece, Traits traits, int from, int to) => new GameEvent(EventKind.Flew, entity, to, from, piece: piece, traits: traits);
        internal static GameEvent Fell(Entity entity, int from, int to) => new GameEvent(EventKind.Fell, entity, to, from);
        internal static GameEvent Spawned(Entity entity, int from, int to, int piece, Traits traits)
            => new GameEvent(EventKind.Spawned, entity, to, from, piece: piece, traits: traits);

        public override string ToString()
        {
            switch (Kind)
            {
                case EventKind.Swapped: return "交换 " + Entity + "↔" + Other + " " + From + "→" + To;
                case EventKind.Attacked: return "攻击 " + Damage + " 来自 " + Entity + " @" + To;
                case EventKind.Damaged: return "挨打 " + Entity + " @" + To + " 剩 " + Value;
                case EventKind.Merged: return "合成 " + Entity + " " + From + "→" + To;
                case EventKind.Flew: return "寻路 " + Entity + " " + From + "→" + To;
                case EventKind.Fell: return "下落 " + Entity + " " + From + "→" + To;
                case EventKind.Spawned: return "补充 " + Entity + " →" + To + " 棋子 " + Piece + " " + Traits;
                default: return Kind + " " + Entity + " @" + To;
            }
        }
    }
}
