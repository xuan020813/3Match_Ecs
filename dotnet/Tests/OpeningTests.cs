using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>开局：没有连成形状的，有得走，关卡指定的不动。</summary>
    public class OpeningTests
    {
        const int Fruit = 0;
        readonly BoardRunner runner = new BoardRunner();

        /// <summary>每一格摆什么由 <paramref name="colorAt"/> 定：一种颜色，None 是颜色随机的水果，null 是空着、开局再补。</summary>
        static GameConfig Fruits(int width, int height, int colors, System.Func<int, Colors?> colorAt, bool refill = true)
        {
            var cells = Enumerable.Range(0, width * height).ToArray();
            return new GameConfig(TestBoard.Pieces, TestBoard.BallRules, new LevelDef
            {
                Id = "opening",
                Width = width,
                Height = height,
                Moves = 10,
                Colors = (Colors)((1 << colors) - 1),
                Exists = cells.Select(_ => true).ToArray(),
                Placements = cells.Where(cell => colorAt(cell) != null)
                    .Select(cell => new Placement(Fruit, cell, colorAt(cell) == Colors.None ? new Opening[0] : new[] { TestBoard.Opening<PieceColor>((int)colorAt(cell)) })).ToArray(),
                Spawns = refill ? new[] { new SpawnWeight(Fruit, 1) } : new SpawnWeight[0],
            });
        }

        /// <summary>没有消过再补，编号就不会超过格子数。</summary>
        static void NothingWasMatched(GameState state)
        {
            Assert.Equal(state.Board.CellCount, state.World.Count);
            Assert.All(Enumerable.Range(0, state.World.Count), i => Assert.InRange(state.World.At(i).Id, 1, state.Board.CellCount));
        }

        /// <summary>关卡写的随机格、颜色没有指定的水果、开局时补下来的，都不会连成形状。</summary>
        [Theory]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(6)]
        public void Nothing_is_matched_before_the_player_moves(int colors)
        {
            var open = Colors.None;
            for (int i = 0; i < colors; i++) open |= (Colors)(1 << i);
            for (ulong seed = 0; seed < 100; seed++)
            {
                NothingWasMatched(runner.NewGame(TestBoard.Random(9, 9, colors: open), seed));
                NothingWasMatched(runner.NewGame(Fruits(9, 9, colors, _ => Colors.None), seed));
                NothingWasMatched(runner.NewGame(Fruits(9, 9, colors, cell => cell % 7 < 2 ? (Colors?)null : Colors.None), seed));
            }
        }

        /// <summary>换色只换没有指定的：指定的红色还是红色，还在原位。</summary>
        [Fact]
        public void Chosen_colors_are_kept()
        {
            var reds = new[] { 0, 1, 3, 4, 9, 27, 40, 41, 49, 60, 62, 78, 79 };   // 差一个就连上的摆法
            for (ulong seed = 0; seed < 100; seed++)
            {
                var state = runner.NewGame(Fruits(9, 9, 4, cell => reds.Contains(cell) ? Colors.Red : Colors.None), seed);
                NothingWasMatched(state);
                Assert.All(reds, cell => Assert.Equal(Colors.Red, state.World.Get<PieceColor>(state.Board.Top(cell)).Value));
            }
        }

        /// <summary>指定的几个自己就连成了形状：照关卡的意思，开局消掉。</summary>
        [Fact]
        public void A_line_of_chosen_colors_is_still_matched()
        {
            var state = runner.NewGame(Fruits(3, 1, 6, _ => Colors.Red, refill: false), 1);
            Assert.Equal(0, state.World.Count);
        }

        /// <summary>地方小、颜色多，随便抽常常一步也走不了，要重抽。</summary>
        [Theory]
        [InlineData(4)]
        [InlineData(5)]
        public void There_is_always_something_to_do(int size)
        {
            for (ulong seed = 0; seed < 300; seed++)
            {
                var state = runner.NewGame(Fruits(size, size, 6, _ => Colors.None), seed);
                NothingWasMatched(state);
                Assert.True(runner.AnyMove(state));
            }
        }

        /// <summary>颜色太少，怎么换都避不开，也没有得走：不会卡住，照样开局。</summary>
        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public void Too_few_colors_do_not_hang_it(int colors)
        {
            for (ulong seed = 0; seed < 20; seed++) runner.NewGame(Fruits(9, 9, colors, _ => Colors.None, refill: false), seed);
        }

        /// <summary>说有得走的，真的去试就能走；说没有的，每一种操作都试过也不行。看的时候不改局面。</summary>
        [Fact]
        public void Looking_for_a_move_agrees_with_trying_them_all()
        {
            var answers = new HashSet<(bool, bool)>();
            var picker = new Rng(5);
            for (ulong seed = 1; seed <= 400; seed++)
            {
                var colors = Enumerable.Range(0, 16).Select(_ => (Colors)picker.PickBit(63)).ToArray();
                bool special = seed % 4 == 0;
                var plain = Fruits(4, 4, 6, cell => special && cell == 5 ? (Colors?)null : colors[cell], refill: false);
                if (special) plain.Level.Placements = plain.Level.Placements.Append(new Placement(TestBoard.IndexOf(seed % 8 == 0 ? "ball" : "stone"), 5)).ToArray();
                var state = runner.NewGame(plain, seed);
                ulong before = state.Checksum();
                bool any = runner.AnyMove(state);
                Assert.Equal(before, state.Checksum());
                Assert.Equal(RandomPlayer.TryStep(runner, state, ref picker, out _, out _), any);
                answers.Add((any, special));
            }
            Assert.Equal(4, answers.Count);
        }

        /// <summary>只有一排五颗能换色的，抽中能走的不容易，也要一直抽到有。</summary>
        [Fact]
        public void A_handful_of_pieces_still_gets_a_move()
        {
            for (ulong seed = 0; seed < 300; seed++) Assert.True(runner.AnyMove(runner.NewGame(Fruits(5, 1, 6, _ => Colors.None, refill: false), seed)), "种子 " + seed);
        }
    }
}
