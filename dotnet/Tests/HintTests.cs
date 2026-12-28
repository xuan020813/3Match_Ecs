using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>提示：从能走的里面挑一步最值得走的，只看不动。</summary>
    public class HintTests
    {
        readonly BoardRunner runner = new BoardRunner();

        string Of(params string[] main)
        {
            var state = runner.NewGame(TestBoard.Config(main, rules: TestBoard.BallRules), 1);
            Assert.Equal(main, TestBoard.Draw(state));   // 摆好的没有自己先消掉
            return runner.FindHint(state)?.ToString();
        }

        // ---- 先后 ----

        static readonly string[] Three = { "RRBRtt", "tttttt" }, Square = { "YYtttt", "YGYttt", "tttttt" }, Four = { "PPBPtt", "ttPttt", "tttttt" }, Five = { "KKGKKt", "ttKttt" };

        /// <summary>能合成的里面，照匹配表：五连、四连、田字，不管在哪一行。最后才是普通的三个。</summary>
        [Fact]
        public void What_makes_the_better_piece_comes_first()
        {
            Assert.Equal("Match 3→2 [0 1 3]", Of(Three));
            Assert.Equal("Make 20→19 [12 13 18 20]", Of(Three.Concat(Square).ToArray()));
            Assert.Equal("Make 38→32 [30 31 33 38]", Of(Three.Concat(Square).Concat(Four).ToArray()));
            Assert.Equal("Make 56→50 [48 49 51 52 56]", Of(Three.Concat(Square).Concat(Four).Concat(Five).ToArray()));
        }

        /// <summary>特殊棋子的交换排在普通消除前面，在能合成的后面；点一下排在最后。</summary>
        [Fact]
        public void Special_pieces_come_between()
        {
            string[] bomb = { "t*Yttt", "tttttt" };
            Assert.Equal("SetOff 13→14 [13]", Of(Three.Concat(bomb).ToArray()));
            Assert.Equal("Make 32→31 [24 25 30 32]", Of(Three.Concat(bomb).Concat(Square).ToArray()));
            // 旁边没有能换的，只能点。
            string[] alone = { "t*tttt", "tttttt" };
            Assert.Equal("Match 15→14 [12 13 15]", Of(alone.Concat(Three).ToArray()));
            Assert.Equal("Click 1→1 [1]", Of(alone));
        }

        /// <summary>组合和单独触发是一档，先看到哪个就是哪个。换了能消的一步都没有时，才是先组合。</summary>
        [Fact]
        public void Without_a_match_combining_comes_first()
        {
            string[] specials = { "*Yttt", "ttttt", "t-*tt", "ttttt" };
            Assert.Equal("SetOff 0→1 [0]", Of(specials.Append("RRBRt").ToArray()));
            Assert.Equal("Combine 11→12 [11 12]", Of(specials));
        }

        /// <summary>场上有五颗特殊棋子，就先提示用掉它们，比能合成的还先。只能点的不算。</summary>
        [Theory]
        [InlineData("*Yt*t*", "*t*ttt", "SetOff 18→19 [18]")]
        [InlineData("*Yt*t*", "*ttttt", "Make 8→7 [0 1 6 8]")]
        [InlineData("*tt*t*", "*t*ttt", "Make 8→7 [0 1 6 8]")]
        public void Many_special_pieces_are_used_first(string some, string more, string expected)
            => Assert.Equal(expected, Of(Square.Concat(new[] { some, "tttttt", more }).ToArray()));

        /// <summary>一样先的，先看上面的，再看左边的；同一格先看右边，再看下边。</summary>
        [Fact]
        public void The_first_one_from_the_top_left_wins()
        {
            Assert.Equal("Match 3→2 [0 1 3]", Of("RRBRt", "ttttt", "YYGYt"));
            Assert.Equal("Match 1→2 [1 3 4]", Of("tRBRR", "ttttt", "YYGYt"));
            Assert.Equal("Match 0→1 [0 6 11]", Of("RYttt", "GRRtt", "tRttt"));
        }

        // ---- 动哪一颗、亮哪几颗 ----

        /// <summary>要动的是凑成的那一颗；炸弹和旁边的换，动的是炸弹。</summary>
        [Fact]
        public void The_piece_that_completes_the_match_is_the_one_to_move()
        {
            Assert.Equal("SetOff 1→0 [1]", Of("Y*t"));
            Assert.Equal("Match 2→5 [2 3 4]", Of("tYR", "RRB"));
        }

        /// <summary>换一下两头都连上的，动更值得的那一头，亮的也是那一头的。</summary>
        [Theory]
        [InlineData("RRGRt", "GGRtt", "Make 7→2 [0 1 3 7]")]
        [InlineData("GGRtt", "RRGRt", "Make 2→7 [2 5 6 8]")]
        [InlineData("RRGtt", "GGRtt", "Match 2→7 [2 5 6]")]
        public void The_better_end_of_a_swap_counts(string top, string bottom, string expected) => Assert.Equal(expected, Of(top, bottom));

        // ---- 只看 ----

        [Fact]
        public void There_is_no_hint_when_nothing_can_be_done()
        {
            Assert.Null(Of("RYG", "YGR"));
            var lost = runner.NewGame(TestBoard.Config(new[] { "RRBR", "YYGY" }, moves: 1), 1);
            Assert.NotNull(runner.FindHint(lost));
            Assert.Equal(Outcome.OutOfMoves, runner.Step(lost, PlayerInput.Swap(2, 3)).Outcome);
            Assert.Null(runner.FindHint(lost));
        }

        /// <summary>随便玩很多局：有能走的才有提示，照着走一定成立，说的和真的发生的一样，看的时候局面不变。</summary>
        [Fact]
        public void Every_hint_can_be_followed()
        {
            var kinds = new int[5];
            var picker = new Rng(3);
            for (ulong seed = 1; seed <= 60; seed++)
            {
                var state = runner.NewGame(TestBoard.Random(7, 7, moves: 40, colors: (Colors)31, bombs: 2, rules: TestBoard.BallRules, also: seed % 2 == 0 ? new[] { "stone", "drone", "ball" } : new[] { "stone" }), seed);
                while (state.Outcome == Outcome.Playing)
                {
                    ulong before = state.Checksum();
                    var hint = runner.FindHint(state);
                    Assert.Equal(before, state.Checksum());
                    Assert.Equal(runner.AnyMove(state), hint != null);
                    if (hint == null) break;
                    kinds[(int)hint.Kind]++;
                    Assert.Equal(hint.Cells.Distinct().OrderBy(cell => cell), hint.Cells);
                    Assert.Contains(hint.From, hint.Cells);
                    var involved = hint.Cells.Select(cell => state.Board.Top(cell)).ToArray();
                    var colors = involved.Select(one => Traits.Of(state.World, one).Color).Distinct().ToArray();

                    // 大多照提示走，偶尔随便走一步，盘面才不会总是一个样。
                    if (picker.Range(4) == 0) { RandomPlayer.TryStep(runner, state, ref picker, out _, out _); continue; }
                    var result = runner.Step(state, hint.Input);
                    Assert.True(result.Legal, hint.ToString());
                    var merged = result.Events.TakeWhile(e => e.Kind != EventKind.Fell).Where(e => e.Kind == EventKind.Merged).ToArray();
                    switch (hint.Kind)
                    {
                        case HintKind.Make:
                        case HintKind.Match:
                            Assert.Single(colors);
                            Assert.True(involved.Length >= 3);
                            Assert.All(involved, one => Assert.False(state.World.IsAlive(one)));
                            Assert.Equal(hint.Kind == HintKind.Make, merged.Any(e => involved.Contains(e.Entity)));
                            break;
                        case HintKind.Combine:
                            Assert.Equal(involved.OrderBy(one => one.Id), merged.Take(2).Select(e => e.Entity).OrderBy(one => one.Id));
                            break;
                        default:
                            Assert.False(state.World.IsAlive(Assert.Single(involved)));
                            break;
                    }
                }
            }
            Assert.All(kinds.Take(4), count => Assert.True(count > 10, string.Join(" ", kinds)));
        }
    }
}
