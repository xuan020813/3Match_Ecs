namespace Match3.Game
{
    /// <summary>关卡的一条目标：哪种棋子，计它的什么，要几个。几条各算各的，不互相瓜分。铺满草地的不看棋子，写成 <see cref="AllWatered"/>。</summary>
    public readonly struct Goal
    {
        /// <summary>数量写这个，就是清除全部。</summary>
        public const int All = 0;
        /// <summary>算的是格子，和棋子无关。</summary>
        public const int NoPiece = -1;

        /// <summary>把草地铺满全盘。</summary>
        public static readonly Goal AllWatered = new Goal(NoPiece, CountKind.Watered, All);

        public Goal(int piece, CountKind kind, int count, Colors colors = Colors.None) { Piece = piece; Kind = kind; Count = count; Colors = colors; }

        public readonly int Piece;
        public readonly CountKind Kind;
        /// <summary>要几个，或 <see cref="All"/>。</summary>
        public readonly int Count;
        /// <summary>只算这几种颜色的。None 是什么颜色都算，没有颜色的也算。</summary>
        public readonly Colors Colors;

        public bool IsAll => Count == All;
        public bool OfCells => Piece == NoPiece;

        /// <summary>这样的一颗算不算在里面。</summary>
        public bool Covers(int piece, Colors color) => piece == Piece && (Colors == Colors.None || (color & Colors) != 0);
    }
}
