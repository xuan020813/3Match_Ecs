using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>彩球：选哪种颜色，打哪些格，变成别的棋子再触发，还有四种组合。</summary>
    public class ColorBallTests
    {
        readonly BoardRunner runner = new BoardRunner();

        GameState Open(string[] main, string[] cover = null, ulong seed = 1) => runner.NewGame(TestBoard.Config(main, cover, rules: TestBoard.BallRules), seed);

        static int[] Died(StepResult result) => Cells(result, EventKind.Died);
        static int[] Cells(StepResult result, EventKind kind) => result.Events.Where(e => e.Kind == kind).Select(e => e.To).OrderBy(cell => cell).ToArray();
        static int[] Made(StepResult result, string id) => result.Events.Where(e => e.Kind == EventKind.Spawned && e.Piece == TestBoard.IndexOf(id)).Select(e => e.To).ToArray();

        // ---- 选哪种颜色 ----

        /// <summary>点击时选最多的：红 4 个，黄 3 个。</summary>
        [Fact]
        public void Clicking_it_clears_the_most_common_color()
        {
            var state = Open(new[] { "RYGR", "Y@BY", "RGBR" });
            Assert.Equal(new[] { 0, 3, 5, 8, 11 }, Died(runner.Step(state, PlayerInput.Click(5))));
        }

        [Theory]
        [InlineData(5, 6, 'B')]
        [InlineData(6, 5, 'B')]   // 谁拖谁都一样
        [InlineData(5, 4, 'Y')]
        public void Swapping_it_clears_the_color_of_the_other_piece(int from, int to, char color)
        {
            var main = new[] { "RYGR", "Y@BY", "RGBR" };
            var state = Open(main);
            var result = runner.Step(state, PlayerInput.Swap(from, to));
            Assert.Equal(Reject.None, result.Reject);
            Assert.DoesNotContain(TestBoard.Draw(state), row => row.Contains(color));
            Assert.Equal(12 - 1 - string.Concat(main).Count(letter => letter == color), state.World.Count);
        }

        /// <summary>对方没有颜色，就选最多的。</summary>
        [Fact]
        public void Swapping_it_with_a_piece_without_color_takes_the_most_common()
        {
            var state = Open(new[] { "RYGR", "Y@fY", "RGBR" });
            Assert.Subset(new HashSet<int>(Died(runner.Step(state, PlayerInput.Swap(5, 6)))), new HashSet<int> { 0, 3, 8, 11 });
        }

        [Fact]
        public void Being_blown_up_also_sets_it_off()
        {
            var state = Open(new[] { "*@YGYBR", "SSSSSSS", "GBGBGBR" });
            var died = Died(runner.Step(state, PlayerInput.Click(0)));
            Assert.Equal(new[] { 0, 1, 2, 14, 15, 16 }, died.Where(cell => cell < 3 || cell is >= 14 and < 17));
            Assert.True(new[] { 3, 16, 18 }.All(died.Contains) || new[] { 5, 15, 17, 19 }.All(died.Contains));
        }

        [Fact]
        public void When_two_colors_are_equally_common_it_is_random()
        {
            var seen = new HashSet<string>();
            for (ulong seed = 0; seed < 20; seed++)
            {
                var state = Open(new[] { "R@Y", "YGR", "SSS" }, seed: seed);
                runner.Step(state, PlayerInput.Click(1));
                seen.Add(string.Concat(TestBoard.Draw(state)));
            }
            Assert.Equal(new[] { "...RGRSSS", "...YGYSSS" }, seen.OrderBy(board => board));
        }

        /// <summary>盘面上没有能匹配的，它自己消失，周围照样受溅射。</summary>
        [Fact]
        public void With_no_color_left_only_its_neighbours_feel_it()
        {
            var state = Open(new[] { "SxS", "g@S", "SSS" });
            var result = runner.Step(state, PlayerInput.Click(4));
            Assert.Equal(new[] { 4 }, Died(result));
            Assert.Equal(8, TestBoard.HealthAt(state, 1, 0));
        }

        /// <summary>没有「交换时」的彩球，换了连不成线要原样退回，也不能记住对方的颜色。</summary>
        [Fact]
        public void A_swap_that_is_taken_back_leaves_no_trace()
        {
            var quiet = new PieceDef("quiet", "静彩球", new Blueprint(GameComponents.All.Value(new Health { Max = 1, Takes = DamageKinds.Explosion }),
                GameComponents.All.Value<Swappable>(), GameComponents.All.Value(new Trigger { OnClick = YesNo.Yes }), GameComponents.All.Value(new ColorBall { Count = 1 })));
            var state = runner.NewGame(TestBoard.Config(new[] { "?RG", "YYB" }, custom: quiet), 1);
            ulong before = state.Checksum();
            Assert.Equal(Reject.NoEffect, runner.Step(state, PlayerInput.Swap(0, 1)).Reject);
            Assert.Equal(before, state.Checksum());
            Assert.Equal(new[] { 0, 3, 4 }, Died(runner.Step(state, PlayerInput.Click(0))));   // 还是选最多的黄
        }

        // ---- 打哪些格 ----

        /// <summary>同色的受匹配，周围受溅射，每格只算一次。它自己的周围也算。</summary>
        [Fact]
        public void Everything_beside_a_hit_piece_is_splashed_once()
        {
            var state = Open(new[] { "RxRS", "SSxS", "x@SS", "SxSx" });
            runner.Step(state, PlayerInput.Click(9));
            Assert.Equal(new[] { 8, 8, 8, 8, 9 }, new[] { (1, 0), (2, 1), (0, 2), (1, 3), (3, 3) }.Select(at => TestBoard.HealthAt(state, at.Item1, at.Item2)));
        }

        /// <summary>冰吃匹配：底下的红算数，挨打的是冰。罩子只吃溅射：底下的红不算，也不会被匹配打到。</summary>
        [Fact]
        public void A_cover_takes_the_hit_when_the_piece_below_still_counts()
        {
            var state = Open(new[] { "RSRSR", "SSSSS", "@SSSS" }, new[] { "i.b..", ".....", "....." });
            var result = runner.Step(state, PlayerInput.Click(10));
            Assert.Equal(new[] { 4, 10 }, Died(result));
            Assert.Equal(1, TestBoard.HealthAt(state, 0, 0));
            Assert.Equal(new[] { "RSRS.", "SSSSS", ".SSSS" }, TestBoard.Draw(state));
        }

        /// <summary>换过去正好连成线：线照样消、照样合成，彩球再打剩下的。合成出来的不会被打掉。</summary>
        [Fact]
        public void A_line_made_by_the_same_swap_still_makes_its_piece()
        {
            var state = Open(new[] { "SRSSSR", "R@RRSG", "SSSSSS" });
            var result = runner.Step(state, PlayerInput.Swap(1, 7));
            Assert.Equal(new[] { 1, 5, 6, 7, 8, 9 }, Died(result));
            Assert.Equal(new[] { 7 }, Made(result, "rocket"));
            Assert.Equal(18 - 6 + 1, state.World.Count);
        }

        // ---- 五个一条、两个彩球 ----

        [Fact]
        public void Five_in_a_line_makes_one()
        {
            var state = Open(new[] { "RRYRR", "GBRBG", "SSSSS" });
            var result = runner.Step(state, PlayerInput.Swap(7, 2));
            Assert.Equal(new[] { 2 }, Made(result, "ball"));
            Assert.Equal(new[] { "..@..", "GBYBG", "SSSSS" }, TestBoard.Draw(state));
        }

        /// <summary>两个彩球：整个棋盘每格炸一下，石头没有血量，留着。</summary>
        [Fact]
        public void Two_of_them_blow_up_the_whole_board()
        {
            var state = Open(new[] { "RYGt", "@@SB", "GxYR" }, new[] { "i...", "....", "...." });
            runner.Step(state, PlayerInput.Swap(4, 5));
            Assert.Equal(new[] { "R..t", "..S.", ".x.." }, TestBoard.Draw(state));
            Assert.Equal(new[] { 1, 8, 8 }, new[] { (0, 0), (3, 0), (1, 2) }.Select(at => TestBoard.HealthAt(state, at.Item1, at.Item2)));
        }

        // ---- 转换 ----

        /// <summary>同色的都原地换成炸弹，它自己那格也有一个；全部换完才一起触发，换掉的不算死亡。</summary>
        [Fact]
        public void With_a_bomb_every_piece_of_the_color_becomes_a_bomb()
        {
            var state = Open(new[] { "RSSSSSR", "SSSSSSS", "SSS@*SS", "SSSSSSS", "RSSSSSt" });
            var result = runner.Step(state, PlayerInput.Swap(17, 18));
            Assert.Equal(new[] { 0, 6, 28, 18 }, Made(result, "bomb"));
            Assert.Equal(new[] { 0, 6, 17, 18, 28 }, Cells(result, EventKind.Left).Distinct());
            Assert.Equal(new[] { 0, 6, 18, 18, 28 }, Died(result));   // 组合出来的那一颗，和它那格的炸弹
            var kinds = result.Events.Select(e => e.Kind).ToList();
            int last = result.Events.ToList().FindLastIndex(e => e.Kind == EventKind.Spawned);
            Assert.Equal(1, kinds.Take(last).Count(kind => kind == EventKind.Died));
            Assert.Equal(8, TestBoard.HealthAt(state, 6, 4));   // 只在中间那个的范围里
        }

        /// <summary>转换的时候不带溅射，被换掉的旁边不挨打。</summary>
        [Fact]
        public void Turning_pieces_does_not_splash()
        {
            var state = Open(new[] { "RxSSS", "SSSSS", "SS@*S" });
            var result = runner.Step(state, PlayerInput.Swap(12, 13));
            Assert.Equal(new[] { 0, 13 }, Made(result, "bomb"));
            Assert.DoesNotContain(result.Events, e => e.Kind == EventKind.Damaged && e.Damage == DamageKinds.Splash);
        }

        /// <summary>被冰盖着的不换，冰挨这一下。</summary>
        [Fact]
        public void A_covered_piece_is_not_turned()
        {
            var state = Open(new[] { "RSSSSSR", "SSSSSSS", "SSSSSSS", "SSS@*SS" }, new[] { "i......", ".......", ".......", "......." });
            var result = runner.Step(state, PlayerInput.Swap(24, 25));
            Assert.Equal(new[] { 6, 25 }, Made(result, "bomb"));
            Assert.Equal((1, 'R'), (TestBoard.HealthAt(state, 0, 0), TestBoard.Draw(state)[0][0]));
        }

        /// <summary>火箭：落点那个沿用原来的方向，别的各自随机。</summary>
        [Theory]
        [InlineData('-', Axes.Horizontal)]
        [InlineData('|', Axes.Vertical)]
        public void With_a_rocket_only_the_one_in_its_own_cell_keeps_the_direction(char rocket, Axes axis)
        {
            var others = new HashSet<Axes>();
            for (ulong seed = 0; seed < 20; seed++)
            {
                var state = Open(new[] { "RSSSR", "SSSSS", "S@" + rocket + "SS" }, seed: seed);
                var rockets = runner.Step(state, PlayerInput.Swap(11, 12)).Events.Where(e => e.Kind == EventKind.Spawned && e.Piece == TestBoard.IndexOf("rocket")).ToList();
                Assert.Equal(new[] { 0, 4, 12 }, rockets.Select(e => e.To));
                Assert.Equal(axis, rockets[2].Traits.Axis);
                others.Add(rockets[0].Traits.Axis);
                others.Add(rockets[1].Traits.Axis);
            }
            Assert.Equal(2, others.Count);
        }

        /// <summary>无人机：每一个都飞去打一格，不炸自己周围。</summary>
        [Fact]
        public void With_a_drone_every_one_flies_off()
        {
            var state = Open(new[] { "RSSSR", "SSSSS", "S@dSt" });
            var result = runner.Step(state, PlayerInput.Swap(11, 12));
            Assert.Equal(new[] { 0, 4, 12 }, result.Events.Where(e => e.Kind == EventKind.Flew).Select(e => e.From));
            Assert.Equal(6, TestBoard.HealthAt(state, 4, 2));
        }

        /// <summary>盘面上没有能匹配的，它自己那格还是会变出一个。</summary>
        [Fact]
        public void With_nothing_to_turn_there_is_still_one()
        {
            var sandbox = new Sandbox(TestBoard.Config(new[] { "SSSS", "S1St", "SSSS" }, rules: TestBoard.BallRules));
            sandbox.Destroy(5);
            Assert.Equal(8, TestBoard.HealthAt(sandbox.State, 3, 1));
        }

        // ---- 选两种颜色 ----

        GameState OpenSuper(string[] main, string[] cover = null, ulong seed = 1) => runner.NewGame(TestBoard.Config(main, cover, rules: TestBoard.SuperRules), seed);

        /// <summary>点击时选最多的两种：红 4 个，黄 3 个。还是一次攻击，两种颜色都在里面。</summary>
        [Fact]
        public void Clicking_a_super_ball_clears_the_two_most_common_colors()
        {
            var state = OpenSuper(new[] { "RYGR", "Y%BY", "RGBR" });
            var result = runner.Step(state, PlayerInput.Click(5));
            Assert.Equal(new[] { 0, 1, 3, 4, 5, 7, 8, 11 }, Died(result));
            Assert.Equal(Colors.Red | Colors.Yellow, result.Events.Single(e => e.Kind == EventKind.Attacked && e.Traits.Color != Colors.None).Traits.Color);
        }

        /// <summary>交换时，一种是对方的颜色，另一种是其余里最多的。</summary>
        [Fact]
        public void Swapping_a_super_ball_adds_the_most_common_of_the_rest()
        {
            var state = OpenSuper(new[] { "RYGR", "Y%BY", "RGBR" });
            runner.Step(state, PlayerInput.Swap(5, 6));
            Assert.Equal(new HashSet<char>("YG."), new HashSet<char>(string.Concat(TestBoard.Draw(state))));
        }

        [Fact]
        public void A_super_ball_makes_do_with_one_color_when_there_is_no_other()
        {
            var state = OpenSuper(new[] { "RSR", "S%S", "SSS" });
            Assert.Equal(new[] { 0, 2, 4 }, Died(runner.Step(state, PlayerInput.Click(4))));
        }

        /// <summary>第二种有好几种一样多，随机选一种。</summary>
        [Fact]
        public void The_second_color_is_random_when_several_are_equally_common()
        {
            var seen = new HashSet<string>();
            for (ulong seed = 0; seed < 20; seed++)
            {
                var state = OpenSuper(new[] { "R%Y", "RGS", "SSS" }, seed: seed);
                runner.Step(state, PlayerInput.Click(1));
                seen.Add(string.Concat(TestBoard.Draw(state)));
            }
            Assert.Equal(new[] { "....GSSSS", "..Y..SSSS" }, seen.OrderBy(board => board));
        }

        /// <summary>转换时，两种颜色的都换掉，换完才一起触发。</summary>
        [Fact]
        public void With_a_bomb_a_super_ball_turns_both_colors()
        {
            var state = OpenSuper(new[] { "RSSSSSY", "SSSSSSS", "SSS%*SS", "SSSSSSS", "RSSSSSt" });
            var result = runner.Step(state, PlayerInput.Swap(17, 18));
            Assert.Equal(new[] { 0, 6, 28, 18 }, Made(result, "bomb"));
        }

        /// <summary>两个超级彩球，或者超级彩球和彩球：整个棋盘每格炸两下。冰只有两点血，正好打穿，底下的留着，最后掉下去。</summary>
        [Theory]
        [InlineData("%%")]
        [InlineData("%@")]
        [InlineData("@%")]
        public void Two_of_them_blow_up_the_whole_board_twice(string pair)
        {
            var state = OpenSuper(new[] { "RYGt", pair + "SB", "GxYR" }, new[] { "i...", "....", "...." });
            runner.Step(state, PlayerInput.Swap(4, 5));
            Assert.Equal(new[] { "...t", "..S.", "Rx.." }, TestBoard.Draw(state));
            Assert.Equal(new[] { 1, 7, 7 }, new[] { (0, 2), (3, 0), (1, 2) }.Select(at => TestBoard.HealthAt(state, at.Item1, at.Item2)));
        }

        // ---- 给画面的事件 ----

        /// <summary>画面要靠来源和颜色认出彩球，靠伤害类型分清哪些是被射中的。</summary>
        [Fact]
        public void The_events_tell_which_pieces_were_hit_by_the_ball()
        {
            var state = Open(new[] { "RxG", "SSS", "@SR" });
            var events = runner.Step(state, PlayerInput.Click(6)).Events;
            var attack = events.Single(e => e.Kind == EventKind.Attacked && e.Traits.Color != Colors.None);
            Assert.Equal((Colors.Red, DamageKinds.Match, 6, false), (attack.Traits.Color, attack.Damage, attack.To, attack.Entity.IsNone));
            var hits = events.SkipWhile(e => e.Kind != EventKind.Attacked || e.Traits.Color == Colors.None).Where(e => e.Kind == EventKind.Damaged).ToList();
            Assert.Equal(new[] { (0, DamageKinds.Match), (8, DamageKinds.Match), (1, DamageKinds.Splash) }, hits.Select(e => (e.To, e.Damage)));
        }

        // ---- 随机走很多步 ----

        [Fact]
        public void Random_games_with_balls_stay_full_and_repeat()
        {
            var config = TestBoard.Random(8, 8, bombs: 4, rules: TestBoard.BallRules, also: new[] { "ball", "ball", "rocket", "drone" });
            var made = new HashSet<string>();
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
                    made.UnionWith(result.Events.Where(e => e.Kind == EventKind.Spawned).Select(e => TestBoard.Pieces[e.Piece].Id));
                }
            }
            Assert.Empty(new[] { "ball", "ball-ball", "ball-bomb", "ball-rocket", "ball-drone" }.Except(made));
        }
    }
}
