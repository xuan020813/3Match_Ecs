using Match3.Game;

namespace Match3.Authoring.Editor
{
    /// <summary>对预览棋盘做的一件事。按先后重演一遍，就能回到任何一步。</summary>
    readonly struct PreviewMove
    {
        public enum Kinds { Place, Swap, Destroy, Paint }

        PreviewMove(Kinds kind, int cell, int to = -1, PieceAsset piece = null, Colors color = Colors.None)
        {
            Kind = kind;
            Cell = cell;
            To = to;
            Piece = piece;
            Color = color;
        }

        public readonly Kinds Kind;
        public readonly int Cell, To;
        public readonly PieceAsset Piece;
        public readonly Colors Color;

        public static PreviewMove Place(PieceAsset piece, int cell, Colors color) => new PreviewMove(Kinds.Place, cell, piece: piece, color: color);
        public static PreviewMove Swap(int from, int to) => new PreviewMove(Kinds.Swap, from, to);
        public static PreviewMove Destroy(int cell) => new PreviewMove(Kinds.Destroy, cell);
        public static PreviewMove Paint(int cell, Colors color) => new PreviewMove(Kinds.Paint, cell, color: color);
    }
}
