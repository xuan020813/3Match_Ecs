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
        public void It_blows_a_cross_and_then_flies_to_the_best_end()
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

        /// <summary>六十个种子里去过的所有终点，从小到大。</summary>
        int[] Ends(string[] main, string[] cover = null, PieceDef custom = null, int from = 0)
        {
            var ends = new HashSet<int>();
            for (ulong seed = 0; seed < 60; seed++)
            {
                var result = runner.Step(runner.NewGame(TestBoard.Config(main, cover, custom: custom), seed), PlayerInput.Click(from));
                Assert.True(result.Legal);
                foreach (var flight in Flights(result)) ends.Add(flight.To);
            }
            return ends.OrderBy(cell => cell).ToArray();
        }

        [Fact]
        public void Equal_ends_are_chosen_at_random() => Assert.Equal(new[] { 2, 4, 6 }, Ends(new[] { "d.xRx.x" }));   // 障碍先于水果

        /// <summary>前一项分不出才比下一项：覆盖物、障碍、只吃爆炸、血量最少。</summary>
        [Theory]
        [InlineData("d.xtgR", ".....i", 5)]   // 覆盖物最先，哪怕下面是水果
        [InlineData("d.xRtg", null, 4)]       // 都是障碍，铁块只吃爆炸
        [InlineData("d.xRg.", null, 4)]       // 箱子血量 9，绿障碍 1
        [InlineData("d.RY*d", null, 2, 3)]    // 特殊棋子不选，剩下水果
        public void The_usual_order_is_compared_one_by_one(string main, string cover, params int[] ends)
            => Assert.Equal(ends, Ends(new[] { main }, cover == null ? null : new[] { cover }));

        [Fact]
        public void The_order_belongs_to_the_piece_that_flies()
        {
            int[] EndsOf(params SeekRule[] order) => Ends(new[] { "?.xRt" }, custom: TestBoard.Seeker(new Area(AreaShape.Cell), order));
            Assert.Equal(new[] { 2, 4 }, EndsOf(SeekRule.Obstacle));
            Assert.Equal(new[] { 4 }, EndsOf(SeekRule.ExplosionOnly));
            Assert.Equal(new[] { 3 }, EndsOf(SeekRule.LowestHealth, SeekRule.Obstacle));
            Assert.Equal(new[] { 2, 3, 4 }, EndsOf());   // 一项都没有就完全随机
        }

        /// <summary>打一片的，数这一片里有几格符合；打不动的石头不算。血量只看落点那一格。</summary>
        [Fact]
        public void Wide_damage_counts_every_cell_it_covers()
        {
            var wide = new Area(AreaShape.Square, 3);
            string[] main = { "?SSSYP..RG", "..SxSB..xt", "..SSSP..BY" };
            Assert.Equal(new[] { 8, 9, 18, 19, 28, 29 }, Ends(main, custom: TestBoard.Seeker(wide, SeekRule.Obstacle)));
            Assert.Equal(new[] { 8, 9, 28, 29 }, Ends(main, custom: TestBoard.Seeker(wide, SeekRule.Obstacle, SeekRule.LowestHealth)));
            Assert.Equal(new[] { 13, 15, 18, 19 }, Ends(main, custom: TestBoard.Seeker(new Area(AreaShape.Line), Axes.Horizontal, SeekRule.Obstacle)));   // 打横着的一整排，落在这一行哪里都一样
            Assert.Equal(new[] { 8, 9, 13, 18, 19, 28, 29 }, Ends(main, custom: TestBoard.Seeker(new Area(AreaShape.Line), Axes.Vertical, SeekRule.Obstacle)));
        }

        /// <summary>只看最上层，而且要吃这类伤害：罩子只吃溅射，盖着的箱子就选不到。</summary>
        [Fact]
        public void What_it_cannot_hurt_is_never_chosen()
        {
            Assert.Equal(new[] { 4 }, Ends(new[] { "d.xSR" }, new[] { "..b.." }));
            Assert.Empty(Ends(new[] { "d.xS." }, new[] { "..b.." }));
        }

        /// <summary>加了比较项，就要多留一个位置，每一项也要有给策划看的说明。</summary>
        [Fact]
        public void Every_rule_has_a_place_and_an_explanation()
        {
            var rules = Labels.Of(typeof(SeekRule));
            Assert.Equal(SeekOrder.Length, rules.Count);
            Assert.All(rules, rule => Assert.NotEmpty(Labels.AboutOf(typeof(SeekRule), rule.Value)));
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
