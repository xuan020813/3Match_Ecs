using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Tests
{
    /// <summary>
    /// 会自己动的棋子用的盘面，写法和 <see cref="TestBoard"/> 一样，多几个字符：<c>T</c> 是乌龟，<c>F</c> 是跳跳蛙，<c>W</c> 是小鸟，<c>r</c> 是羽毛（红的），
    /// <c>H</c> 是桥洞，<c>Z</c> 是按钮：点一下只花一步，别的什么也不发生。覆盖层上 <c>l</c> 是树叶，<c>j</c> 是跟着走的冰。
    /// </summary>
    static class MovingBoard
    {
        static readonly ComponentSet C = GameComponents.All;

        static readonly ComponentValue Thin = C.Value(new Health { Max = 1, Takes = DamageKinds.Match | DamageKinds.Explosion });

        static readonly (char Letter, PieceDef Piece)[] Extra =
        {
            ('T', new PieceDef("turtle", "乌龟", new Blueprint(C.Value<Swappable>(), C.Value<Fallable>(), C.Value<ExitCollect>()))),
            ('F', new PieceDef("frog", "跳跳蛙", new Blueprint(C.Value<Swappable>(), C.Value<Fallable>(), C.Value<ExitCollect>(), C.Value<Climb>()))),
            ('W', new PieceDef("bird", "小鸟", new Blueprint(C.Value<Swappable>(), C.Value<Passage>(), C.Value(new ExitCollect { Refills = YesNo.Yes }),
                C.Value(new Climb { When = ClimbTime.EachCleared, Cleared = PieceRef.To(TestBoard.Pieces.Count + 3) })))),   // 紧接在后面的羽毛
            ('r', new PieceDef("feather", "羽毛", new Blueprint(
                C.Value(new PieceColor { Options = Colors.Red, Matchable = YesNo.Yes, Irreplaceable = YesNo.Yes }), Thin, C.Value<Swappable>(), C.Value<Fallable>()))),
            ('H', new PieceDef("arch", "桥洞", new Blueprint(C.Value<Passage>()))),
            ('Z', new PieceDef("button", "按钮", new Blueprint(
                C.Value(new Health { Max = 1, Takes = DamageKinds.Explosion, KeepsHealth = YesNo.Yes }), C.Value(new Trigger { OnClick = YesNo.Yes })))),
            ('l', new PieceDef("leaves", "树叶", new Blueprint(Thin, C.Value<LooseCover>()), Layer.Cover)),
            ('j', new PieceDef("loose-ice", "跟着走的冰", new Blueprint(Thin, C.Value(new LooseCover { Itself = CoverMove.Follows })), Layer.Cover)),
        };

        public static readonly IReadOnlyList<PieceDef> Pieces = TestBoard.Pieces.Concat(Extra.Select(e => e.Piece)).ToArray();

        public static int IndexOf(string id) => Enumerable.Range(0, Pieces.Count).First(i => Pieces[i].Id == id);

        public static GameConfig Config(string[] main, string[] cover = null, string[] ground = null, bool refill = false, int moves = 10, BoardRules rules = null,
            int[] exits = null, int[] births = null, Goal[] goals = null)
        {
            var level = TestBoard.Config(Plain(main), Plain(cover), refill, moves, rules, ground: Plain(ground)).Level;
            level.Placements = level.Placements.Concat(new[] { main, cover, ground }.Where(grid => grid != null).SelectMany(Places)).ToArray();
            level.ExitCells = exits ?? new int[0];
            level.BirthCells = births ?? new int[0];
            level.Goals = goals ?? new Goal[0];
            return new GameConfig(Pieces, rules ?? TestBoard.Rules, level);
        }

        static string[] Plain(string[] grid) => grid?.Select(row => string.Concat(row.Select(letter => IsExtra(letter) ? '.' : letter))).ToArray();

        static bool IsExtra(char letter) => Extra.Any(e => e.Letter == letter);

        static IEnumerable<Placement> Places(string[] grid)
        {
            string all = string.Concat(grid);
            for (int cell = 0; cell < all.Length; cell++)
                if (IsExtra(all[cell])) yield return new Placement(TestBoard.Pieces.Count + Array.FindIndex(Extra, e => e.Letter == all[cell]), cell);
        }

        /// <summary>把棋子层画回文字。</summary>
        public static string[] Draw(GameState state) => TestBoard.Draw(state).Select((row, y) => string.Concat(row.Select((letter, x) => LetterAt(state, state.Board.Cell(x, y)) ?? letter))).ToArray();

        static char? LetterAt(GameState state, int cell)
        {
            var entity = state.Board.At(Layer.Main, cell);
            int extra = entity.IsNone ? -1 : state.World.Get<Unit>(entity).Piece - TestBoard.Pieces.Count;
            return extra < 0 ? (char?)null : Extra[extra].Letter;
        }

        /// <summary>按钮在哪一格。</summary>
        public static PlayerInput Press(GameState state) => PlayerInput.Click(Enumerable.Range(0, state.Board.CellCount).First(cell => LetterAt(state, cell) == 'Z'));
    }
}
