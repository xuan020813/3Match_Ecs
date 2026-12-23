using Match3.Game;

namespace Match3.Authoring.Editor
{
    /// <summary>对预览棋盘做的一件事。按先后重演一遍，就能回到任何一步。</summary>
    readonly struct PreviewMove
    {
        public enum Kinds { Place, Swap, Destroy, Hit, Paint }

        PreviewMove(Kinds kind, int cell, int to = -1, PieceAsset piece = null, Colors color = Colors.None, DamageKinds damage = DamageKinds.None)
        {
            Kind = kind;
            Cell = cell;
            To = to;
            Piece = piece;
            Color = color;
            Damage = damage;
        }

        public readonly Kinds Kind;
        public readonly int Cell, To;
        public readonly PieceAsset Piece;
        public readonly Colors Color;
        public readonly DamageKinds Damage;

        public static PreviewMove Place(PieceAsset piece, int cell, Colors color) => new PreviewMove(Kinds.Place, cell, piece: piece, color: color);
        public static PreviewMove Swap(int from, int to) => new PreviewMove(Kinds.Swap, from, to);
        public static PreviewMove Destroy(int cell) => new PreviewMove(Kinds.Destroy, cell);
        /// <summary>对这一格造成 1 点这种伤害。</summary>
        public static PreviewMove Hit(int cell, DamageKinds damage) => new PreviewMove(Kinds.Hit, cell, damage: damage);
        public static PreviewMove Paint(int cell, Colors color) => new PreviewMove(Kinds.Paint, cell, color: color);
    }
}
