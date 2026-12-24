using System;

namespace Match3.Game
{
    /// <summary>
    /// 组件参数里选的一种棋子，也可以不选。存的是它在 <see cref="GameConfig.Pieces"/> 里排第几个；
    /// 内容文件里写的是编号，资产里存的是对它的引用。
    /// </summary>
    public readonly struct PieceRef
    {
        readonly int number;   // 从 1 数，没有选就是 0

        PieceRef(int number) { this.number = number; }

        /// <param name="index">在棋子列表里排第几个，从 0 数。−1 就是没有选。</param>
        public static PieceRef To(int index) => index >= -1 ? new PieceRef(index + 1) : throw new ArgumentOutOfRangeException(nameof(index));

        public bool IsNone => number == 0;
        /// <summary>没有选就是 −1。</summary>
        public int Index => number - 1;
    }
}
