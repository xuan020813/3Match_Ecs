using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>火箭：横竖从哪里来，照着它打哪一整排，还有三种组合。</summary>
    public class RocketTests
    {
        readonly BoardRunner runner = new BoardRunner();

        GameState Open(string[] main, ulong seed = 1) => runner.NewGame(TestBoard.Config(main, rules: TestBoard.RocketRules), seed);

        static GameEvent Of(StepResult result, EventKind kind) => result.Events.Single(e => e.Kind == kind);
        static int[] Died(StepResult result) => result.Events.Where(e => e.Kind == EventKind.Died).Select(e => e.To).OrderBy(cell => cell).ToArray();

        /// <summary>没有指定就随机，两种都会有；指定了就是指定的。</summary>
        [Fact]
        public void Without_a_given_direction_it_is_random()
        {
            var seen = new HashSet<string>();
            for (ulong seed = 0; seed < 20; seed++) seen.Add(TestBoard.Draw(Open(new[] { "/-|" }, seed))[0]);
            Assert.Equal(new[] { "--|", "|-|" }, seen.OrderBy(row => row));
        }

        [Theory]
        [InlineData("-", new[] { 5, 6, 7, 8, 9 })]
        [InlineData("|", new[] { 2, 7, 12, 17 })]
        public void It_clears_the_whole_line_it_points_along(string rocket, int[] cells)
        {
            var state = Open(new[] { "RYGBP", "GB" + rocket + "KR", "PKRYG", "YRBGK" });
            Assert.Equal(cells, Died(runner.Step(state, PlayerInput.Click(7))));
        }

        /// <summary>被别的火箭带着炸的，还是照自己的方向打。</summary>
        [Fact]
        public void One_set_off_by_another_keeps_its_own_direction()
        {
            var state = Open(new[] { "RYGBP", "-B|KR", "PKRYG" });
            Assert.Equal(new[] { 2, 5, 6, 7, 8, 9, 12 }, Died(runner.Step(state, PlayerInput.Click(5))));
        }

        /// <summary>横着四个生成竖的，竖着四个生成横的。</summary>
        [Fact]
        public void Four_in_a_line_makes_one_that_points_the_other_way()
        {
            var state = Open(new[] { "RRYR", "GBRG", "SSSS" });
            var made = Of(runner.Step(state, PlayerInput.Swap(6, 2)), EventKind.Spawned);
            Assert.Equal((TestBoard.IndexOf("rocket"), 2, Axes.Vertical), (made.Piece, made.To, made.Traits.Axis));
            Assert.Equal(new[] { "..|.", "GBYG", "SSSS" }, TestBoard.Draw(state));

            state = Open(new[] { "RGS", "RBS", "YRS", "RGS", "SSS" });
            runner.Step(state, PlayerInput.Swap(7, 6));
            Assert.Equal(new[] { ".GS", ".BS", ".YS", "-GS", "SSS" }, TestBoard.Draw(state));
        }

        [Fact]
        public void A_rule_that_names_no_direction_leaves_it_random()
        {
            var rules = new BoardRules(new[] { new MatchRule(new MatchShape(new[] { "###" }), TestBoard.IndexOf("rocket")) });
            var seen = new HashSet<Axes>();
            for (ulong seed = 0; seed < 20; seed++)
            {
                var state = runner.NewGame(TestBoard.Config(new[] { "RRYR", "GBRG", "SSSS" }, rules: rules), seed);
                seen.Add(Of(runner.Step(state, PlayerInput.Swap(6, 2)), EventKind.Spawned).Traits.Axis);
            }
            Assert.Equal(2, seen.Count);
            Assert.DoesNotContain(Axes.None, seen);
        }

        /// <summary>两个火箭不管横竖，都是一行加一列；和炸弹是三行加三列。</summary>
        [Theory]
        [InlineData('-', '-', 1)]
        [InlineData('|', '|', 1)]
        [InlineData('|', '*', 3)]
        [InlineData('*', '-', 3)]
        public void Two_rockets_or_a_bomb_clear_rows_and_columns(char from, char to, int width)
        {
            var main = new[] { "RYGBPKR", "GBPKRYG", "PKRYGBP", "YR" + from + to + "KRY", "GBPKRYG", "RYGBPKR", "KPBGYRK" };
            var state = Open(main);
            var result = runner.Step(state, PlayerInput.Swap(23, 24));
            Assert.Equal((24, width == 1 ? "rocket-rocket" : "rocket-bomb"), (Of(result, EventKind.Spawned).To, TestBoard.Pieces[Of(result, EventKind.Spawned).Piece].Id));
            // 组合出来的那一颗也算死亡，换走的那一格已经空了。
            var expected = Enumerable.Range(0, 49).Where(cell => (System.Math.Abs(cell / 7 - 3) <= width / 2 || System.Math.Abs(cell % 7 - 3) <= width / 2) && cell != 23);
            Assert.Equal(expected, Died(result));
        }

        /// <summary>无人机带着火箭飞过去，在终点照火箭原来的方向打一整排，谁拖谁都一样。</summary>
        [Theory]
        [InlineData("-d", Axes.Horizontal, new[] { 24, 25, 26, 27, 28, 29 })]
        [InlineData("d-", Axes.Horizontal, new[] { 24, 25, 26, 27, 28, 29 })]
        [InlineData("|d", Axes.Vertical, new[] { 5, 11, 17, 23, 29 })]
        [InlineData("d|", Axes.Vertical, new[] { 5, 11, 17, 23, 29 })]
        public void A_drone_carries_the_direction_of_the_rocket(string pair, Axes axis, int[] line)
        {
            for (ulong seed = 0; seed < 5; seed++)
            {
                var state = Open(new[] { pair + "GBPK", "GBPKRY", "PKRYGB", "YRBGKP", "GKPRYt" }, seed);
                var result = runner.Step(state, PlayerInput.Swap(0, 1));
                Assert.Equal(axis, Of(result, EventKind.Spawned).Traits.Axis);
                var flight = Of(result, EventKind.Flew);
                Assert.Equal((1, axis), (flight.From, flight.Traits.Axis));
                Assert.Contains(flight.To, line);   // 铁块在这一排上就行，落在哪一格都一样
                Assert.Equal(8, state.World.Get<Health>(state.Board.Top(29)).Current);
                Assert.Equal(line.Where(cell => cell != 29).Concat(new[] { 1, 2, 7 }).OrderBy(cell => cell), Died(result));
            }
        }

        /// <summary>火箭、炸弹、无人机都打开，随机走很多步：盘面总是满的，两遍结果一样。</summary>
        [Fact]
        public void Random_games_with_rockets_stay_full_and_repeat()
        {
            var config = TestBoard.Random(8, 8, colors: Colors.Red | Colors.Yellow | Colors.Green | Colors.Blue, rules: TestBoard.RocketRules);
            var made = new HashSet<Axes>();
            int combined = 0;
            for (ulong seed = 0; seed < 4; seed++)
            {
                var state = runner.NewGame(config, seed);
                var other = new BoardRunner();
                var again = other.NewGame(config, seed);
                var picker = new Rng(seed);
                for (int i = 0; i < 150; i++)
                {
                    if (!RandomPlayer.TryStep(runner, state, ref picker, out var input, out var result)) break;
                    Assert.Equal(result.Checksum, other.Step(again, input).Checksum);
                    Assert.Equal(64, state.World.Count);
                    Assert.Equal((0, 0), (state.Attacks.Count, state.Seeks.Count));
                    foreach (var e in result.Events)
                    {
                        if (e.Kind == EventKind.Spawned && e.Piece == TestBoard.IndexOf("rocket")) made.Add(e.Traits.Axis);
                        if (e.Kind == EventKind.Left) combined++;
                    }
                }
            }
            Assert.Equal(new[] { Axes.Horizontal, Axes.Vertical }, made.OrderBy(axis => axis));
            Assert.True(combined > 0);
        }
    }
}
