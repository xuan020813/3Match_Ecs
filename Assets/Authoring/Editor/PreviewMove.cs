using Match3.Game;

namespace Match3.Authoring.Editor
{
    /// <summary>对预览棋盘做的一件事。按先后重演一遍，就能回到任何一步。</summary>
    readonly struct PreviewMove
    {
        public enum Kinds { Place, Swap, Destroy, Hit, Change, Use }

        PreviewMove(Kinds kind, int cell, int to = -1, PieceAsset piece = null, Traits traits = default, DamageKinds damage = DamageKinds.None)
        {
            Kind = kind;
            Cell = cell;
            To = to;
            Piece = piece;
            Traits = traits;
            Damage = damage;
        }

        public readonly Kinds Kind;
        public readonly int Cell, To;
        public readonly PieceAsset Piece;
        public readonly Traits Traits;
        public readonly DamageKinds Damage;

        public static PreviewMove Place(PieceAsset piece, int cell, Traits traits) => new PreviewMove(Kinds.Place, cell, piece: piece, traits: traits);
        public static PreviewMove Swap(int from, int to) => new PreviewMove(Kinds.Swap, from, to);
        public static PreviewMove Destroy(int cell) => new PreviewMove(Kinds.Destroy, cell);
        /// <summary>对这一格造成 1 点这种伤害。</summary>
        public static PreviewMove Hit(int cell, DamageKinds damage) => new PreviewMove(Kinds.Hit, cell, damage: damage);
        /// <summary>换一种颜色或方向。</summary>
        public static PreviewMove Change(int cell, Traits traits) => new PreviewMove(Kinds.Change, cell, traits: traits);
        /// <summary>用正在试的那个道具，选了这一格；「换两格」的再给 <paramref name="to"/>；「不用选」的都不给。</summary>
        public static PreviewMove Use(int cell = -1, int to = -1) => new PreviewMove(Kinds.Use, cell, to);
    }
}
