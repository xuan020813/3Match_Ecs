using System.Collections.Generic;

namespace Match3.Game
{
    public enum InputKind { Swap, Click, Booster, Buy }

    /// <summary>玩家的一步操作。用道具、买步也写成一步，录像里才有。</summary>
    public readonly struct PlayerInput
    {
        PlayerInput(InputKind kind, int from, int to, string booster = null, int moves = 0, IReadOnlyList<string> gifts = null)
        {
            Kind = kind;
            From = from;
            To = to;
            Booster = booster;
            Moves = moves;
            this.gifts = gifts;
        }

        readonly IReadOnlyList<string> gifts;

        public readonly InputKind Kind;
        public readonly int From;
        /// <summary>点击时和 <see cref="From"/> 相同。</summary>
        public readonly int To;
        /// <summary>用的是哪个道具，写它的编号；不是用道具就是 null。</summary>
        public readonly string Booster;

        /// <summary>买了几步；不是买步就是 0。</summary>
        public readonly int Moves;
        /// <summary>买步送哪几颗棋子，写它们的编号，同一种可以有好几颗。</summary>
        public IReadOnlyList<string> Gifts => gifts ?? System.Array.Empty<string>();

        public static PlayerInput Swap(int from, int to) => new PlayerInput(InputKind.Swap, from, to);
        public static PlayerInput Click(int cell) => new PlayerInput(InputKind.Click, cell, cell);

        /// <summary>用一个道具，选了这一格；「换两格」的再给 <paramref name="to"/>；「不用选」的都不给。</summary>
        public static PlayerInput Use(string booster, int cell = -1, int to = -1) => new PlayerInput(InputKind.Booster, cell, to < 0 ? cell : to, booster);

        /// <summary>步数用完了，买几步接着玩。多少钱、买几步、送什么，由外面定；见 <see cref="RewardSystem"/>。</summary>
        public static PlayerInput Buy(int moves, params string[] gifts) => new PlayerInput(InputKind.Buy, -1, -1, moves: moves, gifts: gifts);

        public override string ToString() => Kind == InputKind.Swap ? "交换 " + From + "→" + To
            : Kind == InputKind.Click ? "点击 " + From
            : Kind == InputKind.Buy ? "买 " + Moves + " 步" + (Gifts.Count == 0 ? "" : "，送 " + string.Join("、", Gifts))
            : "用道具 " + Booster + (From < 0 ? "" : From == To ? " " + From : " " + From + "→" + To);
    }
}
