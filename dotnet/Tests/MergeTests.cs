using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>棋盘规则：匹配合成棋子，两个棋子组合成一个。</summary>
    public class MergeTests
    {
        readonly BoardRunner runner = new BoardRunner();
        static readonly int Drone = TestBoard.IndexOf("drone");

        (GameState State, StepResult Result) Swap(string[] main, int from, int to, BoardRules rules = null, string[] cover = null, ulong seed = 1)
        {
            var state = runner.NewGame(TestBoard.Config(main, cover, rules: rules ?? TestBoard.DroneRules()), seed);
            return (state, runner.Step(state, PlayerInput.Swap(from, to)));
        }

        static GameEvent[] Of(StepResult result, EventKind kind) => result.Events.Where(e => e.Kind == kind).ToArray();

        [Fact]
        public void A_square_becomes_a_drone_where_the_swap_ended()
        {
            var (state, result) = Swap(new[] { "RRG", "RYR", "SSS" }, 5, 4);
            Assert.Equal(new[] { "..G", ".dY", "SSS" }, TestBoard.Draw(state));
            Assert.Equal(new[] { (0, 4), (1, 4), (3, 4), (4, 4) }, Of(result, EventKind.Merged).Select(e => (e.From, e.To)));
            var made = Of(result, EventKind.Spawned).Single();
            Assert.Equal((Drone, 4, 0), (made.Piece, made.To, made.From));
            Assert.Empty(Of(result, EventKind.Flew));   // 合成出来的不会自己触发
        }

        /// <summary>同色的从别处换进来，落点上是换走的那个：谁拖谁都一样，合成在这一组里的那一端。</summary>
        [Fact]
        public void Either_end_of_the_swap_will_do()
        {
            var (state, _) = Swap(new[] { "RRG", "RYR", "SSS" }, 4, 5);
            Assert.Equal(new[] { "..G", ".dY", "SSS" }, TestBoard.Draw(state));
        }

        /// <summary>换下来一个红的，同时连成田字和四个一行。</summary>
        static readonly string[] SquareAndLine = { "GRBG", "RYRR", "RRGB", "SSSS" };

        /// <summary>包含就算：多连着一条的，也只合成一个，整组都合进去。</summary>
        [Fact]
        public void A_bigger_group_still_makes_exactly_one()
        {
            var (_, result) = Swap(SquareAndLine, 1, 5);
            Assert.Single(Of(result, EventKind.Spawned));
            Assert.Equal(new[] { 4, 5, 6, 7, 8, 9 }, Of(result, EventKind.Merged).Select(e => e.From));
            Assert.All(Of(result, EventKind.Merged), e => Assert.Equal(5, e.To));
        }

        /// <summary>从上往下，第一条符合的算数：把一行排在最前面，田字加一行就不再生成。</summary>
        [Fact]
        public void The_first_row_of_the_table_that_fits_decides()
        {
            var square = new MatchRule(new MatchShape(new[] { "##", "##" }), Drone);
            var line = new MatchRule(new MatchShape(new[] { "###" }));
            Assert.Single(Of(Swap(SquareAndLine, 1, 5, new BoardRules(new[] { square, line })).Result, EventKind.Spawned));
            Assert.Empty(Of(Swap(SquareAndLine, 1, 5, new BoardRules(new[] { line, square })).Result, EventKind.Spawned));
        }

        /// <summary>下落以后自己连成的也能合成，位置在这一组里随机。</summary>
        [Fact]
        public void A_cascade_makes_one_at_a_random_cell_of_the_group()
        {
            var cells = new HashSet<int>();
            for (ulong seed = 0; seed < 60; seed++)
            {
                // 消掉中间一行绿的，上面两个红的落到下面两个红的上面。
                var (_, result) = Swap(new[] { "RRY", "GGB", "RRG", "SSS" }, 5, 8, seed: seed);
                var made = Of(result, EventKind.Spawned).Single();
                Assert.Equal(4, Of(result, EventKind.Merged).Length);
                cells.Add(made.To);
            }
            Assert.Equal(new[] { 3, 4, 6, 7 }, cells.OrderBy(cell => cell));
        }

        /// <summary>被冰盖着的没有消掉：不放在那里，也不算合进去的。</summary>
        [Fact]
        public void Only_cells_that_were_really_cleared_can_hold_it()
        {
            for (ulong seed = 0; seed < 30; seed++)
            {
                var opened = runner.NewGame(TestBoard.Config(new[] { "RR", "RR" }, new[] { "i.", "ii" }, rules: TestBoard.DroneRules()), seed);
                Assert.Equal(new[] { "Rd", "RR" }, TestBoard.Draw(opened));
            }
            var (state, result) = Swap(new[] { "RRG", "RYR" }, 5, 4, cover: new[] { "ii.", "i.." });
            Assert.Equal(new[] { "RRG", "RdY" }, TestBoard.Draw(state));
            Assert.Equal((4, 4), (Of(result, EventKind.Merged).Single().From, Of(result, EventKind.Merged).Single().To));
        }

        /// <summary>第一次匹配只打掉冰，一个也没有消掉，不生成；冰没了再匹配一次才生成。</summary>
        [Fact]
        public void Nothing_is_made_while_the_whole_group_is_covered()
        {
            var state = runner.NewGame(TestBoard.Config(new[] { "RR", "RR" }, new[] { "w.", ".." }, rules: TestBoard.DroneRules()), 1);
            Assert.Equal(1, state.World.Count);
            Assert.Contains('d', string.Concat(TestBoard.Draw(state)));
        }

        /// <summary>炸弹、火箭、无人机换开，红的凑成田字：无人机生成在旁边，这一次的爆炸不会引爆它。</summary>
        [Theory]
        [InlineData('*')]
        [InlineData('-')]
        [InlineData('d')]
        public void The_blast_that_made_room_for_it_leaves_a_new_piece_alone(char special)
        {
            var (state, result) = Swap(new[] { "RRG...x", "R" + special + "R...S", "SSSSSSS" }, 9, 8, TestBoard.RocketRules);
            var made = Of(result, EventKind.Spawned).Single();
            Assert.Equal((Drone, 8), (made.Piece, made.To));
            Assert.Contains(Of(result, EventKind.Attacked), e => e.Damage == DamageKinds.Explosion);
            Assert.DoesNotContain(result.Events, e => e.Entity == made.Entity && e.Kind != EventKind.Spawned);
            Assert.Equal('d', TestBoard.Draw(state)[1][1]);
        }

        /// <summary>连锁引爆的那颗旧炸弹，也不能引爆它。</summary>
        [Fact]
        public void Nor_does_a_bomb_set_off_by_that_blast()
        {
            var (state, result) = Swap(new[] { "RRG*...", "R*R...S", "SSSSSSS" }, 9, 8);
            Assert.Equal(2, Of(result, EventKind.Attacked).Count(e => e.Damage == DamageKinds.Explosion));
            Assert.Equal('d', TestBoard.Draw(state)[1][1]);
        }

        /// <summary>只护这一轮：下一步别的爆炸照样引爆它。</summary>
        [Fact]
        public void The_next_blast_sets_it_off_as_usual()
        {
            var (state, _) = Swap(new[] { "RRG....", "R*R...-", "SSSSSSS" }, 9, 8, TestBoard.RocketRules);
            var made = state.Board.Top(8);
            var result = runner.Step(state, PlayerInput.Click(13));
            Assert.Contains(result.Events, e => e.Entity == made && e.Kind == EventKind.Damaged && e.Damage == DamageKinds.Explosion);
            Assert.False(state.World.IsAlive(made));
        }

        [Fact]
        public void An_immediate_product_goes_off_at_once()
        {
            var (state, result) = Swap(new[] { "RRG", "RYR", "SSS" }, 5, 4, TestBoard.DroneRules(trigger: true));
            Assert.Single(Of(result, EventKind.Spawned));
            Assert.Equal(4, Of(result, EventKind.Flew).Single().From);
            Assert.DoesNotContain('d', string.Concat(TestBoard.Draw(state)));
        }

        /// <summary>两个无人机互换：拖的那个过去，另一个不动，不算交换；都离场，不各自触发；终点出现双无人机，炸一个十字，飞三次。</summary>
        [Fact]
        public void Two_drones_combine_where_the_swap_ended()
        {
            var (state, result) = Swap(new[] { "RYGBP", "GddKR", "xPKYx" }, 6, 7);
            Assert.Equal(2, Of(result, EventKind.Left).Length);
            Assert.Empty(Of(result, EventKind.Swapped));
            Assert.Equal(new[] { (6, 7), (7, 7) }, Of(result, EventKind.Merged).Select(e => (e.From, e.To)));
            Assert.Equal(new[] { 6, 7 }, Of(result, EventKind.Left).Select(e => e.To));
            var made = Of(result, EventKind.Spawned).Single();
            Assert.Equal((TestBoard.IndexOf("drones"), 7), (made.Piece, made.To));
            Assert.Equal(1 + 3, Of(result, EventKind.Died).Length);   // 双无人机，和它上、右、下的；左边是空出来的格子
            Assert.Equal(3, Of(result, EventKind.Flew).Length);
            Assert.Equal(18 - 3, TestBoard.HealthAt(state, 0, 2) + TestBoard.HealthAt(state, 4, 2));
            Assert.Equal(9, result.MovesLeft);
        }

        [Fact]
        public void Without_a_row_for_the_pair_both_go_off()
        {
            var (_, result) = Swap(new[] { "RYGBP", "GddKR", "xPKYx" }, 6, 7, TestBoard.Rules);
            Assert.Empty(Of(result, EventKind.Left));
            Assert.Equal(2, Of(result, EventKind.Flew).Length);
        }

        /// <summary>合成、组合都打开，随机走很多步：盘面总是满的，两遍结果一样。</summary>
        [Fact]
        public void Random_games_with_merging_stay_full_and_repeat()
        {
            var config = TestBoard.Random(8, 8, colors: Colors.Red | Colors.Yellow | Colors.Green | Colors.Blue, rules: TestBoard.DroneRules());
            int merged = 0, flown = 0, combined = 0;
            for (ulong seed = 0; seed < 4; seed++)
            {
                var state = runner.NewGame(config, seed);
                var again = new BoardRunner().NewGame(config, seed);
                var other = new BoardRunner();
                var picker = new Rng(seed);
                for (int i = 0; i < 150; i++)
                {
                    if (!RandomPlayer.TryStep(runner, state, ref picker, out var input, out var result)) break;
                    Assert.Equal(result.Checksum, other.Step(again, input).Checksum);
                    Assert.Equal(64, state.World.Count);
                    Assert.Equal((0, 0), (state.Attacks.Count, state.Seeks.Count));
                    for (int cell = 0; cell < 64; cell++) Assert.False(MatchSystem.MatchesAt(state, cell));
                    merged += Of(result, EventKind.Spawned).Count(e => e.Piece == Drone);
                    flown += Of(result, EventKind.Flew).Length;
                    combined += Of(result, EventKind.Left).Length;
                }
            }
            Assert.True(merged > 50 && flown > 50 && combined > 0, merged + " 次合成，" + flown + " 次寻路，" + combined + " 个组合掉");
        }
    }
}
