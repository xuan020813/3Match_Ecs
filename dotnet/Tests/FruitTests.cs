using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    public class FruitTests
    {
        readonly BoardRunner runner = new BoardRunner();

        (GameState State, StepResult Result) Swap(GameConfig config, int x1, int y1, int x2, int y2)
        {
            var state = runner.NewGame(config, 1);
            var result = runner.Step(state, PlayerInput.Swap(state.Board.Cell(x1, y1), state.Board.Cell(x2, y2)));
            return (state, result);
        }

        static int Count(StepResult result, EventKind kind) => result.Events.Count(e => e.Kind == kind);

        /// <summary>有颜色不等于可匹配：没有勾「可匹配」的，同色摆成一行也不消，也不帮别人凑成一行。</summary>
        [Fact]
        public void A_coloured_piece_that_cannot_match_stays()
        {
            Assert.Equal(new[] { "GGG" }, TestBoard.Draw(runner.NewGame(TestBoard.Config(new[] { "GGg" }), 1)));
            Assert.Equal(new[] { "..." }, TestBoard.Draw(runner.NewGame(TestBoard.Config(new[] { "GGG" }), 1)));
        }

        [Fact]
        public void A_row_of_three_is_removed()
        {
            var (state, result) = Swap(TestBoard.Config(new[] { "RRG", "YGR" }), 2, 0, 2, 1);
            Assert.True(result.Legal);
            Assert.Equal(new[] { "...", "YGG" }, TestBoard.Draw(state));
            Assert.Equal(3, Count(result, EventKind.Died));
            Assert.Equal(1, Count(result, EventKind.Attacked));
        }

        [Fact]
        public void A_column_of_three_is_removed()
        {
            var (state, _) = Swap(TestBoard.Config(new[] { "RG", "RY", "GR" }), 0, 2, 1, 2);
            Assert.Equal(new[] { ".G", ".Y", ".G" }, TestBoard.Draw(state));
        }

        [Fact]
        public void A_square_is_removed()
        {
            var (state, _) = Swap(TestBoard.Config(new[] { "RRG", "RGR" }), 1, 1, 2, 1);
            Assert.Equal(new[] { "..G", "..G" }, TestBoard.Draw(state));
        }

        /// <summary>只消形状里的格子，不是把相连的同色全部消掉。</summary>
        [Fact]
        public void Same_coloured_neighbours_outside_the_shape_stay()
        {
            // 第 0 行换成 RRR，左下角的 R 挨着它，但不在任何形状里。
            var (state, _) = Swap(TestBoard.Config(new[] { "RRGR", "RYBG" }), 2, 0, 3, 0);
            Assert.Equal(new[] { "...G", "RYBG" }, TestBoard.Draw(state));
        }

        [Fact]
        public void Three_in_a_corner_is_not_a_shape()
        {
            var config = TestBoard.Config(new[] { "RRG", "GRY" });
            var state = runner.NewGame(config, 1);
            Assert.Equal(new[] { "RRG", "GRY" }, TestBoard.Draw(state));
        }

        /// <summary>L 形拐角上的冰只扣一次。</summary>
        [Fact]
        public void Connected_lines_are_one_attack()
        {
            var state = runner.NewGame(TestBoard.Config(
                new[] { "RRRB", "RYPG", "RPYB" },
                new[] { "i...", "....", "...." }), 1);
            Assert.Equal(1, TestBoard.HealthAt(state, 0, 0));   // 冰有 2 点血，横竖两条线都经过它
            Assert.Equal(new[] { "R..B", ".YPG", ".PYB" }, TestBoard.Draw(state));
        }

        [Fact]
        public void The_top_layer_takes_the_hit_and_shields_what_is_below()
        {
            // 同一次攻击打掉了 2×2 的冰，下面的水果不会接着挨打。
            var state = runner.NewGame(TestBoard.Config(
                new[] { "RRRB", "GYPG" },
                new[] { "w...", "...." }), 1);
            Assert.Equal(new[] { "RR.B", "GYPG" }, TestBoard.Draw(state));
            Assert.True(state.Board.At(Layer.Cover, 0).IsNone);
        }

        [Fact]
        public void A_covered_fruit_cannot_be_swapped_and_does_not_fall()
        {
            var config = TestBoard.Config(new[] { "RY", ".G" }, new[] { "i.", ".." });
            var (state, result) = Swap(config, 0, 0, 1, 0);
            Assert.Equal(Reject.NotSwappable, result.Reject);
            Assert.Equal(new[] { "RY", ".G" }, TestBoard.Draw(state));
        }

        /// <summary>占 2×2 的障碍：默认同一次攻击只扣一点；带「按格受伤」的，盖住几格扣几点。</summary>
        [Theory]
        [InlineData('o', 8)]
        [InlineData('c', 5)]
        public void One_attack_on_a_wide_piece_counts_once_unless_it_says_per_cell(char letter, int left)
        {
            var state = runner.NewGame(TestBoard.Config(new[] { letter + ".", ".." }), 1);
            state.Attacks.Enqueue(new Attack(default, DamageKinds.Explosion, 1, 0), new[] { 0, 1, 2, 3 });
            new AttackSystem(new Lifecycle(new Reactions(GameSystems.Reactions))).Run(state);
            Assert.Equal(left, TestBoard.HealthAt(state, 1, 1));
        }

        [Fact]
        public void A_swap_that_matches_nothing_changes_nothing()
        {
            var state = runner.NewGame(TestBoard.Config(new[] { "RGY", "GYR" }), 1);
            ulong before = state.Checksum();
            var result = runner.Step(state, PlayerInput.Swap(0, 1));
            Assert.Equal(Reject.NoEffect, result.Reject);
            Assert.Empty(result.Events);
            Assert.Equal(before, state.Checksum());
            Assert.Equal(before, result.Checksum);
            Assert.Equal(10, result.MovesLeft);
        }

        [Theory]
        [InlineData(0, 2, Reject.NotAdjacent)]
        [InlineData(2, 3, Reject.NotAdjacent)]   // 编号挨着，但一个在行尾、一个在下一行行首
        [InlineData(0, 4, Reject.NotAdjacent)]
        [InlineData(0, 0, Reject.NotAdjacent)]
        [InlineData(0, -1, Reject.NoCell)]
        [InlineData(5, 8, Reject.NoCell)]
        [InlineData(1, 2, Reject.NotSwappable)]  // 石头不能换
        [InlineData(4, 3, Reject.NotSwappable)]  // 空格
        public void Impossible_swaps_are_refused(int from, int to, Reject reason)
        {
            var state = runner.NewGame(TestBoard.Config(new[] { "SGS", ".YR" }), 1);
            Assert.Equal(reason, runner.Step(state, PlayerInput.Swap(from, to)).Reject);
        }

        [Fact]
        public void Clicking_a_fruit_does_nothing()
        {
            var state = runner.NewGame(TestBoard.Config(new[] { "RGY" }), 1);
            Assert.Equal(Reject.NotClickable, runner.Step(state, PlayerInput.Click(0)).Reject);
            Assert.Equal(Reject.NoCell, runner.Step(state, PlayerInput.Click(99)).Reject);
        }

        [Fact]
        public void Fruit_falls_past_holes_but_not_past_fixed_pieces()
        {
            var state = runner.NewGame(TestBoard.Config(new[] { "RG", "YS", " .", ".." }), 1);
            Assert.Equal(new[] { ".G", "RS", " .", "Y." }, TestBoard.Draw(state));
        }

        [Fact]
        public void New_fruit_comes_from_the_top_until_something_is_in_the_way()
        {
            var state = runner.NewGame(TestBoard.Config(new[] { "..", "S.", ".." }, refill: true), 1);
            var rows = TestBoard.Draw(state);
            Assert.NotEqual('.', rows[0][0]);
            Assert.Equal('S', rows[1][0]);
            Assert.Equal('.', rows[2][0]);
            Assert.DoesNotContain('.', rows.Select(r => r[1]));
        }

        [Fact]
        public void The_first_to_enter_lands_at_the_bottom()
        {
            var config = TestBoard.Config(new[] { "GRG", "RYR", "BPB" }, refill: true);
            var (state, result) = Swap(config, 1, 0, 1, 1);   // 第 1 行成 RRR
            Assert.True(result.Legal);
            var spawned = result.Events.First(e => e.Kind == EventKind.Spawned);
            Assert.Equal(-1, spawned.From);
            Assert.DoesNotContain('.', string.Concat(TestBoard.Draw(state)));
        }

        [Fact]
        public void Moves_run_out()
        {
            var state = runner.NewGame(TestBoard.Config(new[] { "RRG", "YGR" }, moves: 1), 1);
            var result = runner.Step(state, PlayerInput.Swap(2, 5));
            Assert.Equal((0, Outcome.OutOfMoves), (result.MovesLeft, result.Outcome));
            Assert.Equal(Reject.GameOver, runner.Step(state, PlayerInput.Swap(0, 1)).Reject);
        }

        [Fact]
        public void A_random_opening_has_nothing_to_match()
        {
            for (ulong seed = 0; seed < 200; seed++)
            {
                var state = runner.NewGame(TestBoard.Random(9, 9, colors: Colors.Red | Colors.Yellow | Colors.Green | Colors.Blue), seed);
                Assert.Equal(81, state.World.Count);
                Assert.Equal(81, state.World.At(80).Id);   // 没有消过再补，编号就不会超过 81
            }
        }

        [Fact]
        public void Shapes_include_rotations_and_mirroring_is_separate()
        {
            Assert.Equal(2, new MatchShape("一行", new[] { "###" }).Variants.Count);
            Assert.Single(new MatchShape("田字", new[] { "##", "##" }).Variants);
            Assert.Single(new MatchShape("一行", new[] { "###" }, rotate: false).Variants);
            Assert.Equal(4, new MatchShape("钩", new[] { "#.", "#.", "##" }).Variants.Count);
            Assert.Equal(8, new MatchShape("钩", new[] { "#.", "#.", "##" }, mirror: true).Variants.Count);
        }

        /// <summary>第一天就要有的测试：同样的种子和操作跑两遍，每一步都一样。</summary>
        [Fact]
        public void The_same_seed_and_inputs_give_the_same_game()
        {
            var config = TestBoard.Random(9, 9, bombs: 3);
            for (ulong seed = 0; seed < 5; seed++)
            {
                var picker = new Rng(seed);
                var state = runner.NewGame(config, seed);
                var inputs = new List<PlayerInput>();
                var sums = new List<ulong> { state.Checksum() };
                var logs = new List<string>();
                for (int i = 0; i < 100; i++)
                {
                    if (!RandomPlayer.TryStep(runner, state, ref picker, out var input, out var played)) break;
                    inputs.Add(input);
                    sums.Add(played.Checksum);
                    logs.Add(string.Join("\n", played.Events));
                }
                Assert.True(inputs.Count > 20, "只走了 " + inputs.Count + " 步");

                var other = new BoardRunner();
                var again = other.NewGame(config, seed);
                Assert.Equal(sums[0], again.Checksum());
                for (int i = 0; i < inputs.Count; i++)
                {
                    var result = other.Step(again, inputs[i]);
                    Assert.Equal(sums[i + 1], result.Checksum);
                    Assert.Equal(logs[i], string.Join("\n", result.Events));
                }
            }
        }

        [Fact]
        public void The_board_is_always_full_stable_and_consistent_after_a_step()
        {
            var state = runner.NewGame(TestBoard.Random(7, 8), 42);
            var picker = new Rng(42);
            for (int i = 0; i < 300; i++)
            {
                if (!RandomPlayer.TryStep(runner, state, ref picker, out _, out _)) break;
                Assert.Equal(56, state.World.Count);
                Assert.Equal(0, state.Attacks.Count);
                for (int cell = 0; cell < 56; cell++)
                {
                    Assert.Equal(cell, state.World.Get<Unit>(state.Board.At(Layer.Main, cell)).Cell);
                    Assert.False(MatchSystem.MatchesAt(state, cell));
                }
            }
        }
    }
}
