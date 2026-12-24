using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    public class BombTests
    {
        // ---- 连着炸好几遍 ----

        /// <summary>第一遍打掉冰，第二遍打底下的水果；没有被冰盖住的不受影响。</summary>
        [Fact]
        public void Each_round_hits_whatever_is_on_top_by_then()
        {
            GameState After(int times)
            {
                var runner = new BoardRunner();
                var state = runner.NewGame(TestBoard.Config(new[] { "RYSS", "GB?S", "SSSS" }, new[] { "w...", "....", "...." }, custom: TestBoard.Blaster(times)), 1);
                runner.Step(state, PlayerInput.Click(6));
                return state;
            }
            Assert.Equal(new[] { "RYSS", "GB.S", "SSSS" }, TestBoard.Draw(After(1)));
            Assert.Equal(new[] { "R.SS", "G..S", "SSSS" }, TestBoard.Draw(After(2)));
        }

        /// <summary>两遍之间不下落：上面的等两遍都炸完才掉下来，不会被第二遍打到。</summary>
        [Fact]
        public void Nothing_falls_between_the_rounds()
        {
            var runner = new BoardRunner();
            var state = runner.NewGame(TestBoard.Config(new[] { "YSS", "RSS", "GSS", "B?S", "PSS" }, custom: TestBoard.Blaster(2)), 1);
            var events = runner.Step(state, PlayerInput.Click(10)).Events.ToList();
            Assert.Equal(new[] { "...YR", "SSS.S" }, new[] { 0, 1 }.Select(x => string.Concat(TestBoard.Draw(state).Select(row => row[x]))));
            Assert.True(events.FindLastIndex(e => e.Kind == EventKind.Attacked) < events.FindIndex(e => e.Kind == EventKind.Fell));
        }

        /// <summary>炸到的炸弹，等它炸完全部几遍才轮到。</summary>
        [Fact]
        public void Bombs_it_sets_off_wait_for_all_of_its_rounds()
        {
            var runner = new BoardRunner();
            var state = runner.NewGame(TestBoard.Config(new[] { "SSSSS", "S?*SS", "SSSSS" }, custom: TestBoard.Blaster(3)), 1);
            var first = state.Board.Top(6);
            var sources = runner.Step(state, PlayerInput.Click(6)).Events.Where(e => e.Kind == EventKind.Attacked && e.Damage == DamageKinds.Explosion).Select(e => e.Entity == first).ToArray();
            Assert.Equal(new[] { true, true, true, false }, sources);
        }

        readonly BoardRunner runner = new BoardRunner();

        static int Count(StepResult result, EventKind kind) => result.Events.Count(e => e.Kind == kind);

        // 7×7，中间一颗炸弹，任何一次爆炸之后都不会再连成线（没有补充）。
        static readonly string[] OneBomb =
        {
            "RYGBPKR",
            "GBPKRYG",
            "PKRYGBP",
            "RYG*PKR",
            "GBPKRYG",
            "PKRYGBP",
            "RYGBPKR",
        };

        [Fact]
        public void Clicking_a_bomb_clears_five_by_five()
        {
            var state = runner.NewGame(TestBoard.Config(OneBomb), 1);
            var result = runner.Step(state, PlayerInput.Click(state.Board.Cell(3, 3)));
            Assert.True(result.Legal);
            Assert.Equal(25, Count(result, EventKind.Died));
            Assert.Equal(49 - 25, state.World.Count);
            Assert.Equal(9, result.MovesLeft);
        }

        [Fact]
        public void Swapping_a_bomb_with_a_fruit_blows_up_where_it_lands()
        {
            var state = runner.NewGame(TestBoard.Config(OneBomb), 1);
            var result = runner.Step(state, PlayerInput.Swap(state.Board.Cell(3, 3), state.Board.Cell(4, 3)));
            Assert.True(result.Legal);
            var blast = result.Events.Last(e => e.Kind == EventKind.Attacked);
            Assert.Equal(state.Board.Cell(4, 3), blast.To);
            Assert.Equal(new[] { 'R', 'P' }, new[] { TestBoard.Draw(state)[6][0], TestBoard.Draw(state)[5][0] });   // 左边两列没碰到
            Assert.Equal(25, Count(result, EventKind.Died));
        }

        [Fact]
        public void The_blast_stops_at_the_edge()
        {
            var state = runner.NewGame(TestBoard.Config(new[] { "*RYG", "GBPK", "PKRY", "RYGB" }), 1);
            var result = runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(9, Count(result, EventKind.Died));
        }

        [Fact]
        public void A_chain_of_bombs_goes_off_once_each_in_order()
        {
            var state = runner.NewGame(TestBoard.Config(new[] { "*R*G*Y*" }), 1);
            var first = state.Board.Top(0);
            var result = runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(7, Count(result, EventKind.Died));
            Assert.Equal(7, result.Events.Where(e => e.Kind == EventKind.Died).Select(e => e.Entity).Distinct().Count());
            // 点击引爆一次，之后四颗各炸一次，从近到远。
            Assert.Equal(new[] { 0, 0, 2, 4, 6 }, result.Events.Where(e => e.Kind == EventKind.Attacked).Select(e => e.To));
            Assert.False(state.World.IsAlive(first));
        }

        [Fact]
        public void A_line_next_to_a_bomb_does_not_set_it_off()
        {
            var state = runner.NewGame(TestBoard.Config(new[] { "*YG", "RRG", "YGR" }), 1);
            var result = runner.Step(state, PlayerInput.Swap(state.Board.Cell(2, 1), state.Board.Cell(2, 2)));
            Assert.Equal(3, Count(result, EventKind.Died));
            Assert.Equal(new[] { "...", "*YG", "YGG" }, TestBoard.Draw(state));
        }

        [Fact]
        public void A_covered_bomb_cannot_be_clicked()
        {
            var state = runner.NewGame(TestBoard.Config(new[] { "*R" }, new[] { "i." }), 1);
            Assert.Equal(Reject.NotClickable, runner.Step(state, PlayerInput.Click(0)).Reject);
        }

        /// <summary>死亡和离场是两回事：被消耗、被替换的炸弹不会爆。</summary>
        [Fact]
        public void A_bomb_that_leaves_does_not_blow_up()
        {
            var state = runner.NewGame(TestBoard.Config(OneBomb), 1);
            new Lifecycle(new Reactions(GameSystems.Reactions)).Leave(state, state.Board.Top(state.Board.Cell(3, 3)));
            Assert.Equal(0, state.Attacks.Count);
            Assert.Equal(EventKind.Left, Assert.Single(state.Events).Kind);
            Assert.Equal('.', TestBoard.Draw(state)[3][3]);
        }

        /// <summary>两颗炸弹交换的 9×9 是组合，还没有做：现在是各炸各的 5×5。</summary>
        [Fact]
        public void Swapping_two_bombs_sets_both_off()
        {
            var state = runner.NewGame(TestBoard.Config(new[] { "RYGB**PKRY" }), 1);
            var result = runner.Step(state, PlayerInput.Swap(4, 5));
            Assert.Equal(6, Count(result, EventKind.Died));
            Assert.Equal(new[] { 5, 4, 5, 4 }, result.Events.Where(e => e.Kind == EventKind.Attacked).Select(e => e.To));
        }

        /// <summary>引爆是自己触发的，和吃不吃爆炸无关；不吃的只是不会被别的爆炸带着炸。</summary>
        [Fact]
        public void Setting_off_a_bomb_does_not_ask_what_it_takes()
        {
            var config = TestBoard.Config(new[] { "R*.n.Y" });
            var state = runner.NewGame(config, 1);
            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(new[] { "...n.Y" }, TestBoard.Draw(state));

            Assert.True(runner.Step(state, PlayerInput.Click(3)).Legal);
            Assert.Equal(new[] { ".....Y" }, TestBoard.Draw(state));
        }
    }
}
