using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>寻路：什么时候飞、飞去哪里、打到谁。</summary>
    public class SeekTests
    {
        readonly BoardRunner runner = new BoardRunner();

        GameState Open(string[] main, string[] cover = null, ulong seed = 1) => runner.NewGame(TestBoard.Config(main, cover), seed);
        static GameEvent[] Flights(StepResult result) => result.Events.Where(e => e.Kind == EventKind.Flew).ToArray();

        [Fact]
        public void It_blows_a_cross_and_then_flies_to_the_most_important_piece()
        {
            var state = Open(new[] { "RYGBPK", "GBdKRY", "PKRYGx" });
            var result = runner.Step(state, PlayerInput.Click(8));
            Assert.True(result.Legal);
            var flight = Assert.Single(Flights(result));
            Assert.Equal((8, 17), (flight.From, flight.To));
            Assert.Equal(TestBoard.IndexOf("drone"), flight.Piece);
            Assert.Equal(8, TestBoard.HealthAt(state, 5, 2));
            Assert.Equal(1 + 4, result.Events.Count(e => e.Kind == EventKind.Died));   // 自己和上下左右
        }

        /// <summary>顺序：炸、连锁都打完才飞，飞完才下落。</summary>
        [Fact]
        public void It_waits_for_every_blast_and_leaves_before_anything_falls()
        {
            var state = Open(new[] { "RYGBPK", "YRxKGB", "GBRYKP", "Rd*GBY", "PKYRGR" });
            var kinds = runner.Step(state, PlayerInput.Click(19)).Events.Select(e => e.Kind).ToList();
            int flight = kinds.IndexOf(EventKind.Flew);
            Assert.True(flight > 0 && kinds.Take(flight).Count(k => k == EventKind.Attacked) == 3);   // 触发、十字、被带着炸的炸弹
            Assert.True(kinds.IndexOf(EventKind.Fell) > flight);
            Assert.DoesNotContain(EventKind.Flew, kinds.Skip(flight + 1));
        }

        [Fact]
        public void Equal_priorities_are_chosen_at_random()
        {
            var ends = new HashSet<int>();
            for (ulong seed = 0; seed < 60; seed++)
            {
                var state = Open(new[] { "d.xRx.x" }, seed: seed);
                ends.Add(Flights(runner.Step(state, PlayerInput.Click(0))).Single().To);
            }
            Assert.Equal(new[] { 2, 4, 6 }, ends.OrderBy(cell => cell));   // 水果优先级低，一次也没有选中
        }

        /// <summary>只看最上层：箱子被罩子盖住时，罩子没有寻路优先级，这一格就选不到。</summary>
        [Fact]
        public void Pieces_without_a_priority_are_never_chosen()
        {
            var state = Open(new[] { "d.xSR" }, new[] { "..b.." });
            Assert.Equal(4, Flights(runner.Step(state, PlayerInput.Click(0))).Single().To);

            state = Open(new[] { "d.xSg" }, new[] { "..b.." });
            var result = runner.Step(state, PlayerInput.Click(0));
            Assert.True(result.Legal);
            Assert.Empty(Flights(result));
        }

        /// <summary>三次一次一次来：前一次打掉了，后一次就换别的。</summary>
        [Fact]
        public void Each_flight_is_chosen_after_the_last_one_has_landed()
        {
            var config = TestBoard.Config(new[] { "dd.R.Y.G" }, rules: TestBoard.DroneRules());
            var state = runner.NewGame(config, 1);
            var result = runner.Step(state, PlayerInput.Swap(0, 1));
            Assert.Equal(new[] { 3, 5, 7 }, Flights(result).Select(e => e.To).OrderBy(cell => cell));
            Assert.Equal(0, state.World.Count);
            Assert.All(Flights(result), e => Assert.Equal(1, e.From));
        }

        [Fact]
        public void A_drone_hit_by_a_blast_flies_too()
        {
            var state = Open(new[] { "*.d...xR" });
            var result = runner.Step(state, PlayerInput.Click(0));
            Assert.Equal((2, 6), (Flights(result).Single().From, Flights(result).Single().To));
        }

        /// <summary>寻路造成的「匹配」和真的匹配一样，吃这一类的最上层挨打；只是不带溅射，旁边的箱子没事。</summary>
        [Fact]
        public void A_match_hit_from_a_flight_hurts_what_takes_it_and_never_splashes()
        {
            var fruit = Open(new[] { "m.Rq" });
            Assert.Equal(2, Flights(runner.Step(fruit, PlayerInput.Click(0))).Single().To);
            Assert.Equal(new[] { "...G" }, TestBoard.Draw(fruit));
            Assert.Equal(9, TestBoard.HealthAt(fruit, 3, 0));

            var ice = Open(new[] { "m.RY" }, new[] { "..i." });
            runner.Step(ice, PlayerInput.Click(0));
            Assert.Equal(1, TestBoard.HealthAt(ice, 2, 0));
        }
    }
}
