namespace Match3.Game
{
    public enum InputKind { Swap, Click }

    /// <summary>玩家的一步操作。</summary>
    public readonly struct PlayerInput
    {
        PlayerInput(InputKind kind, int from, int to) { Kind = kind; From = from; To = to; }

        public readonly InputKind Kind;
        public readonly int From;
        /// <summary>点击时和 <see cref="From"/> 相同。</summary>
        public readonly int To;

        public static PlayerInput Swap(int from, int to) => new PlayerInput(InputKind.Swap, from, to);
        public static PlayerInput Click(int cell) => new PlayerInput(InputKind.Click, cell, cell);

        public override string ToString() => Kind == InputKind.Swap ? "交换 " + From + "→" + To : "点击 " + From;
    }
}
