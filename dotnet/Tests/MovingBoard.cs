using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Tests
{
    /// <summary>
    /// 会自己动的棋子用的盘面，写法和 <see cref="TestBoard"/> 一样，多几个字符：<c>T</c> 是乌龟，<c>F</c> 是跳跳蛙，<c>W</c> 是小鸟，<c>r</c> 是羽毛（红的），
    /// <c>M</c> 是竹子，<c>H</c> 是桥洞，<c>Z</c> 是按钮：点一下只花一步，别的什么也不发生。覆盖层上 <c>l</c> 是树叶，<c>j</c> 是跟着走的冰，<c>J</c> 是奖杯。
    /// 地面层上 <c>^</c> <c>v</c> <c>&lt;</c> <c>&gt;</c> 是朝着四边的传送带，<c>A</c> <c>V</c> <c>(</c> <c>)</c> 是朝着四边的奖杯架，只容得下奖杯。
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
            ('J', new PieceDef("trophy", "奖杯", new Blueprint(C.Value(new Health { Max = 2, Takes = DamageKinds.Splash | DamageKinds.Explosion })), Layer.Cover)),
            ('^', new PieceDef("belt", "传送带", new Blueprint(C.Value<PieceGroup>(), C.Value<PieceDirection>(), C.Value<Belt>()), Layer.Ground)),
            ('A', new PieceDef("rack", "奖杯架", new Blueprint(C.Value<PieceGroup>(), C.Value<PieceDirection>(),
                C.Value(new Belt { Only = PieceRef.To(TestBoard.Pieces.Count + 8) })), Layer.Ground)),   // 前面第二个，奖杯
            ('M', new PieceDef("bamboo", "竹子", new Blueprint(
                C.Value(new Health { Max = 1, Takes = DamageKinds.Splash | DamageKinds.Explosion }), C.Value<Passage>(), C.Value<Spread>()))),
        };

        /// <summary>同一种棋子，朝向不同就写成不同的字符。</summary>
        static readonly (char Letter, char Piece, Directions Direction)[] Directed =
        {
            ('^', '^', Directions.Up), ('v', '^', Directions.Down), ('<', '^', Directions.Left), ('>', '^', Directions.Right),
            ('A', 'A', Directions.Up), ('V', 'A', Directions.Down), ('(', 'A', Directions.Left), (')', 'A', Directions.Right),
        };

        public static readonly IReadOnlyList<PieceDef> Pieces = TestBoard.Pieces.Concat(Extra.Select(e => e.Piece)).ToArray();

        public static int IndexOf(string id) => Enumerable.Range(0, Pieces.Count).First(i => Pieces[i].Id == id);

        public static GameConfig Config(string[] main, string[] cover = null, string[] ground = null, bool refill = false, int moves = 10, BoardRules rules = null,
            int[] exits = null, int[] births = null, Goal[] goals = null, string[] groups = null)
        {
            var level = TestBoard.Config(Plain(main), Plain(cover), refill, moves, rules, ground: Plain(ground)).Level;
            level.Placements = level.Placements.Concat(new[] { main, cover, ground }.Where(grid => grid != null).SelectMany(grid => Places(grid, groups))).ToArray();
            level.ExitCells = exits ?? new int[0];
            level.BirthCells = births ?? new int[0];
            level.Goals = goals ?? new Goal[0];
            return new GameConfig(Pieces, rules ?? TestBoard.Rules, level);
        }

        static string[] Plain(string[] grid) => grid?.Select(row => string.Concat(row.Select(letter => IsExtra(letter) ? '.' : letter))).ToArray();

        static bool IsExtra(char letter) => IndexOf(letter) >= 0;
        static int IndexOf(char letter) => Array.FindIndex(Extra, e => e.Letter == letter || Directed.Any(d => d.Letter == letter && d.Piece == e.Letter));

        /// <param name="groups">有编号的棋子各是几组，<c>.</c> 是不写。</param>
        static IEnumerable<Placement> Places(string[] grid, string[] groups)
        {
            string all = string.Concat(grid), numbers = groups == null ? null : string.Concat(groups);
            for (int cell = 0; cell < all.Length; cell++)
            {
                if (!IsExtra(all[cell])) continue;
                var openings = new List<Opening>();
                var direction = Directed.FirstOrDefault(d => d.Letter == all[cell]).Direction;
                if (direction != Directions.None) openings.Add(TestBoard.Opening<PieceDirection>((int)direction));
                if (direction != Directions.None && numbers != null && numbers[cell] != '.') openings.Add(TestBoard.Opening<PieceGroup>(numbers[cell] - '0'));
                yield return new Placement(TestBoard.Pieces.Count + IndexOf(all[cell]), cell, openings.ToArray());
            }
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
