using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>替换表：开局带着某个 key，一种棋子就整局换成另一种，不管它从哪里来。</summary>
    public class ReplaceTests
    {
        static readonly string[] Super = { "super" };
        readonly BoardRunner runner = new BoardRunner();

        static BoardRules With(BoardRules rules, params ReplaceRule[] replaces) => new BoardRules(rules.Matches, rules.Combines, replaces);
        static string[] Made(StepResult result) => result.Events.Where(e => e.Kind == EventKind.Spawned).Select(e => TestBoard.Pieces[e.Piece].Id).ToArray();

        [Fact]
        public void A_match_makes_the_other_piece()
        {
            string[] After(string[] keys)
            {
                var state = runner.NewGame(TestBoard.Config(new[] { "RRYRR", "GBRBG", "SSSSS" }, rules: TestBoard.SuperRules), 1, keys);
                return Made(runner.Step(state, PlayerInput.Swap(7, 2)));
            }
            Assert.Equal(new[] { "ball" }, After(null));
            Assert.Equal(new[] { "super-ball" }, After(Super));
        }

        [Fact]
        public void Pieces_placed_in_the_level_are_replaced()
        {
            var config = TestBoard.Config(new[] { "R@Y", "*%S" }, rules: TestBoard.SuperRules);
            Assert.Equal(new[] { "R@Y", "*%S" }, TestBoard.Draw(runner.NewGame(config, 1)));
            Assert.Equal(new[] { "R%Y", "*%S" }, TestBoard.Draw(runner.NewGame(config, 1, Super)));
            Assert.Equal(new[] { "R@Y", "*%S" }, TestBoard.Draw(runner.NewGame(config, 1)));   // 配置是共用的，上一局不能改到它
        }

        /// <summary>补充下来的也换，整局都不会再有原来的。</summary>
        [Fact]
        public void Pieces_that_drop_in_are_replaced()
        {
            var state = runner.NewGame(TestBoard.Random(6, 6, rules: TestBoard.SuperRules, also: new[] { "ball" }), 1, Super);
            var picker = new Rng(1);
            var seen = new HashSet<string>();
            for (int i = 0; i < 60 && RandomPlayer.TryStep(runner, state, ref picker, out _, out var result); i++) seen.UnionWith(Made(result));
            Assert.Contains("super-ball", seen);
            Assert.DoesNotContain("ball", seen);
        }

        [Fact]
        public void What_a_combination_makes_is_replaced_too()
        {
            var rules = With(TestBoard.DroneRules(), TestBoard.Replace("k", "drones", "rocket-rocket"));
            var state = runner.NewGame(TestBoard.Config(new[] { "Rdd", "SSS" }, rules: rules), 1, new[] { "k" });
            Assert.Equal(new[] { "rocket-rocket" }, Made(runner.Step(state, PlayerInput.Swap(1, 2))));
        }

        /// <summary>几行都符合，用靠上的；换出来的不会再换。</summary>
        [Fact]
        public void The_first_row_wins_and_nothing_is_replaced_twice()
        {
            var rules = With(TestBoard.BallRules, TestBoard.Replace("a", "ball", "bomb"), TestBoard.Replace("b", "ball", "super-ball"), TestBoard.Replace("a", "bomb", "drone"));
            string Open(params string[] keys) => TestBoard.Draw(runner.NewGame(TestBoard.Config(new[] { "@*" }, rules: rules), 1, keys))[0];
            Assert.Equal("*d", Open("b", "a"));
            Assert.Equal("%*", Open("b"));
            Assert.Equal("@*", Open());
        }

        /// <summary>「转换为」和组合的原料都照原样写的算。</summary>
        [Fact]
        public void Ingredients_and_conversions_stay_as_written()
        {
            var rules = With(TestBoard.BallRules, TestBoard.Replace("k", "bomb", "drone"));
            var sandbox = new Sandbox(TestBoard.Config(new[] { "RSSSR", "SSSSS", "S@.SS" }, rules: rules), new[] { "k" });
            sandbox.Place(TestBoard.IndexOf("bomb"), 12, default);   // 手动放的不换
            Assert.Equal(new[] { "ball-bomb", "bomb", "bomb", "bomb" }, Made(sandbox.Swap(11, 12)));
        }

        /// <summary>规则里写了方向，换成的没有方向，就不带方向。</summary>
        [Fact]
        public void The_direction_is_dropped_when_the_new_piece_has_none()
        {
            var rules = With(TestBoard.RocketRules, TestBoard.Replace("k", "rocket", "bomb"));
            var state = runner.NewGame(TestBoard.Config(new[] { "-RRYRS", "SSSRSS" }, rules: rules), 1, new[] { "k" });
            Assert.Equal('*', TestBoard.Draw(state)[0][0]);
            Assert.Equal(new[] { "bomb" }, Made(runner.Step(state, PlayerInput.Swap(9, 3))));
        }

        /// <summary>规则没有用到的 key，带上也和没带一样。</summary>
        [Fact]
        public void A_key_that_no_row_uses_changes_nothing()
        {
            var config = TestBoard.Random(6, 6, rules: TestBoard.SuperRules, also: new[] { "ball" });
            Assert.False(config.Rules.Uses("other"));
            Assert.Equal(runner.NewGame(config, 5).Checksum(), runner.NewGame(config, 5, new[] { "other" }).Checksum());
            Assert.NotEqual(runner.NewGame(config, 5).Checksum(), runner.NewGame(config, 5, Super).Checksum());
        }
    }
}
