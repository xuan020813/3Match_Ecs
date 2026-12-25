using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>
    /// 「补充表」：三种挑法，单独设的几项，盘面上有几颗怎么数。补充口在哪、从哪一行进来，见 <see cref="FallTests"/>。
    /// 这里的「补充」都只有彩球，所以盘面上的 <c>@</c> 就是表里一样都没有挑中的。
    /// </summary>
    public class RefillTests
    {
        static readonly int Bomb = TestBoard.IndexOf("bomb"), Drone = TestBoard.IndexOf("drone"), Ball = TestBoard.IndexOf("ball");
        const int Fruit = 0;

        static ComponentValue C<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);
        static Opening Dyed(Colors color) => TestBoard.Opening<PieceColor>((int)color);
        static Opening Holds(int piece, params Opening[] inner) => new Opening(GameComponents.All.Get<Container>().Openings.Single(), PieceRef.To(piece), inner);

        static RefillItem InOrder(int piece, int count) => new RefillItem(piece, count: count);
        static RefillItem ByShare(int piece, int share, int count = 0, int fewest = 0, int most = int.MaxValue) => new RefillItem(piece, count: count, share: share, fewest: fewest, most: most);
        static RefillItem ByChance(int piece, int percent, int fewest = 0, int most = int.MaxValue) => new RefillItem(piece, share: percent, fewest: fewest, most: most);
        static RefillTable Table(RefillPick pick, params RefillItem[] items) => new RefillTable('A', pick, items);

        /// <summary>「补充」换成彩球，补充口都用这张表。</summary>
        /// <param name="entrances">不给就是第 0 行的每一格。</param>
        static GameConfig Use(GameConfig config, RefillTable table, params int[] entrances)
        {
            config.Level.Spawns = new[] { new SpawnWeight(Ball, 1) };
            config.Level.Tables = new[] { table };
            config.Level.Entrances = (entrances.Length > 0 ? entrances : Enumerable.Range(0, config.Level.Width).ToArray()).Select(cell => new Entrance(cell, 0)).ToArray();
            return config;
        }

        static GameState Fall(GameConfig config, ulong draws = 0)
        {
            var state = new BoardRunner().Lay(config);
            for (ulong i = 0; i < draws; i++) state.Rng.Range(2);
            new FallSystem().Run(state);
            return state;
        }

        /// <summary>一块全空的，补满。</summary>
        static GameState Fill(int width, int height, RefillTable table, ulong draws = 0)
            => Fall(Use(TestBoard.Config(Enumerable.Repeat(new string('.', width), height).ToArray()), table), draws);

        /// <summary>这一列从下往上，就是补进来的先后。</summary>
        static string Column(GameState state, int x = 0) => string.Concat(TestBoard.Draw(state).Reverse().Select(row => row[x]));
        static int Count(GameState state, char letter) => string.Concat(TestBoard.Draw(state)).Count(c => c == letter);

        // ---- 顺序 ----

        /// <summary>一样一样放，每个补充口各数各的；放完「循环」那么多轮，就照「补充」来。</summary>
        [Fact]
        public void In_order_each_entrance_goes_through_the_list_on_its_own()
        {
            var state = Fill(2, 8, new RefillTable('A', RefillPick.InOrder, new[] { InOrder(Bomb, 2), InOrder(Drone, 1) }, rounds: 2));
            Assert.Equal(new[] { "**d**d@@", "**d**d@@" }, new[] { Column(state, 0), Column(state, 1) });
        }

        /// <summary>放到第几颗要跨回合记着。</summary>
        [Fact]
        public void In_order_goes_on_where_it_stopped()
        {
            var runner = new BoardRunner();
            var config = Use(TestBoard.Config(new[] { "*RG", "SSS" }), new RefillTable('A', RefillPick.InOrder, new[] { InOrder(Drone, 1), InOrder(Bomb, 1) }), 0, 1);
            var state = runner.NewGame(config, 1);
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal("dd.", TestBoard.Draw(state)[0]);
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal("**.", TestBoard.Draw(state)[0]);
        }

        /// <summary>补充口上是下落通道，从它下面补的也照它的表；没有写表的那一个照「补充」。</summary>
        [Fact]
        public void The_table_belongs_to_the_entrance_even_under_a_passage()
        {
            var config = Use(MovingBoard.Config(new[] { "HM.", "...", "..." }), Table(RefillPick.InOrder, InOrder(Bomb, 1), InOrder(Drone, 1)));
            config.Level.Entrances = new[] { new Entrance(0, 0), new Entrance(1, 0), new Entrance(2) };
            var state = Fall(config);
            Assert.Equal(new[] { Drone, Drone, Ball, Bomb, Bomb, Ball }, Enumerable.Range(3, 6).Select(cell => state.World.Get<Unit>(state.Board.At(Layer.Main, cell)).Piece));
        }

        // ---- 份数 ----

        [Fact]
        public void By_share_follows_the_shares()
        {
            int bombs = 0, all = 0;
            for (ulong seed = 0; seed < 100; seed++)
            {
                var state = Fill(10, 10, Table(RefillPick.ByShare, ByShare(Bomb, 3), ByShare(Drone, 1)), seed);
                Assert.Equal(100, Count(state, '*') + Count(state, 'd'));
                bombs += Count(state, '*');
                all += 100;
            }
            Assert.InRange(bombs / (double)all, 0.73, 0.77);
        }

        /// <summary>写了「个数」的，几个补充口合起来最多放那么多；全放完了就照「补充」来。</summary>
        [Fact]
        public void By_share_the_count_is_for_all_entrances_together()
        {
            var state = Fill(4, 5, Table(RefillPick.ByShare, ByShare(Bomb, 5, count: 3), ByShare(Drone, 1, count: 4)));
            Assert.Equal((3, 4, 13), (Count(state, '*'), Count(state, 'd'), Count(state, '@')));
        }

        /// <summary>不到「盘面最少」的先补，份数再小也是；够了才轮到别的，到了「盘面最多」就不补。</summary>
        [Fact]
        public void By_share_looks_at_how_many_are_on_the_board()
        {
            for (ulong seed = 0; seed < 20; seed++)
            {
                var state = Fill(1, 12, Table(RefillPick.ByShare, ByShare(Bomb, 1, fewest: 2, most: 3), ByShare(Drone, 1000, most: 4)), seed);
                Assert.StartsWith("**", Column(state));
                Assert.Equal((3, 4), (Count(state, '*'), Count(state, 'd')));
                Assert.EndsWith("@@@@@", Column(state));
            }
        }

        // ---- 概率 ----

        /// <summary>从前往后试，各照各的概率；都没中就照「补充」。</summary>
        [Fact]
        public void By_chance_tries_one_after_another()
        {
            int bombs = 0, drones = 0, all = 0;
            for (ulong seed = 0; seed < 100; seed++)
            {
                var state = Fill(10, 10, Table(RefillPick.ByChance, ByChance(Bomb, 30), ByChance(Drone, 50)), seed);
                bombs += Count(state, '*');
                drones += Count(state, 'd');
                all += 100;
            }
            Assert.InRange(bombs / (double)all, 0.28, 0.32);
            Assert.InRange(drones / (double)all, 0.33, 0.37);   // 前面没中的七成里再有一半
        }

        /// <summary>不到「盘面最少」一定中，概率是 0 也中；到了「盘面最多」一定不中，概率是 100 也不中。</summary>
        [Fact]
        public void By_chance_the_board_decides_before_the_chance_does()
        {
            var state = Fill(1, 9, Table(RefillPick.ByChance, ByChance(Bomb, 0, fewest: 2), ByChance(Drone, 100, most: 3)));
            Assert.Equal("**ddd@@@@", Column(state));
        }

        // ---- 盘面上有几颗 ----

        /// <summary>同一种、颜色也一样的才算；盖着的要看得见：冰底下的算，不吃「匹配」的罩子底下的不算。</summary>
        [Theory]
        [InlineData("R", ".", 1)]
        [InlineData("R", "i", 1)]
        [InlineData("R", "b", 0)]
        [InlineData("G", ".", 0)]
        public void Only_the_same_ones_that_can_be_seen_are_counted(string fruit, string cover, int counted)
        {
            var item = new RefillItem(Fruit, new[] { Dyed(Colors.Red) }, fewest: 2);
            var state = Fall(Use(TestBoard.Config(new[] { ".S" + fruit, ".SS", ".SS" }, new[] { ".." + cover, "...", "..." }), Table(RefillPick.ByChance, item), 0));
            Assert.Equal("RR@".Substring(counted) + new string('@', counted), Column(state));
        }

        /// <summary>没有写颜色的，什么颜色都算；血量不看。</summary>
        [Fact]
        public void What_is_not_set_does_not_matter()
        {
            var box = new PieceDef("tough", "厚箱子", new Blueprint(C(new Health { Max = 3, Takes = DamageKinds.Splash }), C<Fallable>()));
            var config = Use(TestBoard.Config(new[] { ".SRG", ".S?S", ".SSS" }, custom: box),
                Table(RefillPick.ByChance, new RefillItem(Fruit, fewest: 2), new RefillItem(TestBoard.Pieces.Count, new[] { TestBoard.Opening<Health>(1) }, fewest: 2)), 0);
            var state = Fall(config);
            Assert.Equal("?@@", Column(state));
            Assert.Equal((1, 3), (TestBoard.HealthAt(state, 0, 2), TestBoard.HealthAt(state, 2, 1)));
        }

        /// <summary>壳里的：参与匹配的看得见，算；不参与的不算。指定了里面装什么的壳，里面也要一样。</summary>
        [Theory]
        [InlineData(YesNo.Yes, 1)]
        [InlineData(YesNo.No, 0)]
        public void What_is_inside_counts_only_when_it_can_match(YesNo matches, int counted)
        {
            var shell = new PieceDef("shell", "壳", new Blueprint(C(new Container { Allowed = PieceSet.Of(new[] { PieceRef.To(Fruit), PieceRef.To(Bomb) }), Matches = matches }), C<Fallable>()));
            GameConfig Board(RefillItem item) => Use(TestBoard.Config(new[] { ".S?", ".SS", ".SS" }, custom: shell).Set(Holds(Fruit, Dyed(Colors.Red))), Table(RefillPick.ByChance, item), 0);

            Assert.Equal("RR@".Substring(counted) + new string('@', counted), Column(Fall(Board(new RefillItem(Fruit, new[] { Dyed(Colors.Red) }, fewest: 2)))));
            Assert.Equal("?@@", Column(Fall(Board(new RefillItem(TestBoard.Pieces.Count, new[] { Holds(Fruit, Dyed(Colors.Red)) }, fewest: 2)))));
            Assert.Equal("??@", Column(Fall(Board(new RefillItem(TestBoard.Pieces.Count, new[] { Holds(Fruit, Dyed(Colors.Blue)) }, fewest: 2)))));
            Assert.Equal("??@", Column(Fall(Board(new RefillItem(TestBoard.Pieces.Count, new[] { Holds(Bomb) }, fewest: 2)))));
        }

        // ---- 单独设的几项 ----

        /// <summary>颜色、血量、里面装着的和里面的颜色，都照表里写的上场。</summary>
        [Fact]
        public void New_pieces_come_as_they_are_written()
        {
            var shell = new PieceDef("shell", "壳", new Blueprint(C(new Health { Max = 3, Takes = DamageKinds.Splash }), C(new Container { Allowed = PieceSet.Of(new[] { PieceRef.To(Fruit) }) }), C<Fallable>()));
            var item = new RefillItem(TestBoard.Pieces.Count, new[] { TestBoard.Opening<Health>(2), Holds(Fruit, Dyed(Colors.Purple)) }, count: 1);
            var state = Fall(Use(TestBoard.Config(new[] { "." }, custom: shell), Table(RefillPick.InOrder, item)));
            var held = state.World.Get<Container>(state.Board.Top(0)).Held;
            Assert.Equal((2, Colors.Purple), (TestBoard.HealthAt(state, 0, 0), state.World.Get<PieceColor>(held).Value));
        }

        /// <summary>开局时补下来的，表里指定了颜色就不能为了不连成形状换掉：三颗红的照样消掉，再补的照「补充」。</summary>
        [Fact]
        public void The_opening_does_not_change_a_color_that_was_written()
        {
            for (ulong seed = 0; seed < 20; seed++)
            {
                var config = Use(TestBoard.Config(new[] { "..." }), Table(RefillPick.InOrder, new RefillItem(Fruit, new[] { Dyed(Colors.Red) }, count: 1)));
                Assert.Equal("@@@", TestBoard.Draw(new BoardRunner().NewGame(config, seed))[0]);
            }
        }

        /// <summary>目标完成了要变成别的，就直接补变成的那种，设不了的去掉；数的也是变成的那种，不会一直算不到「盘面最少」。</summary>
        [Fact]
        public void What_becomes_something_else_is_refilled_and_counted_as_that()
        {
            int first = TestBoard.Pieces.Count;
            var plain = GroupBoard.Piece("plain", "普通的", C<Fallable>(), C(new PieceColor { Options = Colors.Red | Colors.Blue }));
            var feather = GroupBoard.Piece("feather", "羽毛", C<Fallable>(), C(new Health { Max = 3, Takes = DamageKinds.Splash }), C(new PieceColor { Options = TestBoard.AllColors }),
                C(new Becomes { GoalDone = Fate.Turns(PieceRef.To(first)), Whose = PieceRef.To(Bomb) }));
            string Fills(Colors color, int goal)
            {
                var board = new GroupBoard().Add('p', plain).Add('f', feather);
                var config = Use(board.Config(new[] { "R*S", "GSS", "RSS", "SSS" }), Table(RefillPick.ByChance, new RefillItem(first + 1, new[] { Dyed(color), TestBoard.Opening<Health>(2) }, fewest: 2)), 0);
                config.Level.Goals = new[] { new Goal(Bomb, CountKind.Cleared, goal), new Goal(Ball, CountKind.Cleared, 99) };
                var runner = new BoardRunner();
                var state = runner.NewGame(config, 1);
                Assert.True(runner.Step(state, PlayerInput.Click(1)).Legal);
                return string.Concat(new[] { 6, 3, 0 }.Select(cell => state.Board.At(Layer.Main, cell)).Select(entity => state.World.Get<Unit>(entity).Piece == Ball ? "@"
                    : (state.World.Get<Unit>(entity).Piece == first ? "p" : "f") + (state.World.Get<PieceColor>(entity).Value == color ? "" : "?")));
            }
            Assert.Equal("ff@", Fills(Colors.Blue, goal: 2));
            Assert.Equal("pp@", Fills(Colors.Blue, goal: 1));
            Assert.Equal("p?p?@", Fills(Colors.Green, goal: 1));   // 普通的没有绿色，颜色那一项去掉，自己抽一种
        }

        // ---- 整局 ----

        static GameConfig Mixed()
        {
            var config = TestBoard.Random(7, 7, bombs: 5);
            config.Level.Exists[23] = config.Level.Exists[24] = false;
            config.Level.RandomCells = config.Level.RandomCells.Where(cell => config.Level.Exists[cell]).ToArray();
            config.Level.ColorShares = new ColorCounts { Red = 5, Yellow = 4, Green = 3, Blue = 3, Purple = 1, Pink = 1 };
            config.Level.Tables = new[]
            {
                new RefillTable('A', RefillPick.InOrder, new[] { new RefillItem(Fruit, new[] { Dyed(Colors.Red) }, count: 2), InOrder(Drone, 1) }, rounds: 3),
                Table(RefillPick.ByShare, ByShare(Fruit, 9), ByShare(Bomb, 2, count: 5, fewest: 1, most: 3)),
                Table(RefillPick.ByChance, ByChance(Drone, 10, fewest: 1, most: 4)),
            };
            config.Level.Entrances = new[] { new Entrance(0, 0), new Entrance(1, 0), new Entrance(3, 1), new Entrance(4, 1), new Entrance(6), new Entrance(30, 2) };
            return config;
        }

        /// <summary>同样的种子、同样的操作，结果一样；放了几颗也算在校验码里。</summary>
        [Fact]
        public void The_same_seed_gives_the_same_game()
        {
            var seen = new HashSet<ulong>();
            for (ulong seed = 0; seed < 10; seed++)
            {
                List<ulong> Play()
                {
                    var runner = new BoardRunner();
                    var state = runner.NewGame(Mixed(), seed);
                    var picker = new Rng(seed);
                    var checksums = new List<ulong> { state.Checksum() };
                    for (int i = 0; i < 30 && RandomPlayer.TryStep(runner, state, ref picker, out _, out var result); i++) checksums.Add(result.Checksum);
                    return checksums;
                }
                var played = Play();
                Assert.True(played.Count > 5);
                Assert.Equal(played, Play());
                seen.Add(played.Last());
            }
            Assert.Equal(10, seen.Count);

            var some = Fall(Mixed());
            ulong before = some.Checksum();
            some.Placed[0]++;
            Assert.NotEqual(before, some.Checksum());
            some.Placed[0]--;
            Assert.Equal(before, some.Checksum());
            some.Used[1][1]++;
            Assert.NotEqual(before, some.Checksum());
        }

        /// <summary>什么新的都没有写的关卡，和加进这些以前（规则版本 10）玩出来的一样。</summary>
        [Theory]
        [InlineData(1, "bfb61364ee89bfac")]
        [InlineData(2, "132c8b5fed3c9cd5")]
        [InlineData(3, "640759a3c86737f1")]
        public void A_level_with_none_of_this_plays_as_it_did_before(ulong seed, string checksum)
        {
            var runner = new BoardRunner();
            var state = runner.NewGame(TestBoard.Random(8, 8, bombs: 8, rules: TestBoard.BallRules), seed);
            var picker = new Rng(seed);
            for (int i = 0; i < 60; i++) Assert.True(RandomPlayer.TryStep(runner, state, ref picker, out _, out _));
            Assert.Equal(checksum, Checksum.Format(state.Checksum()));
        }

        /// <summary>画面只载入算出来的棋子，补充表里的、里面装着的都要在。</summary>
        [Fact]
        public void Pieces_in_the_tables_are_known_to_be_in_play()
        {
            var shell = new PieceDef("shell", "壳", new Blueprint(C(new Container { Allowed = PieceSet.Of(new[] { PieceRef.To(Bomb), PieceRef.To(Drone) }) }), C<Fallable>()));
            var config = Use(TestBoard.Config(new[] { ".." }, custom: shell), Table(RefillPick.InOrder, new RefillItem(TestBoard.Pieces.Count, new[] { Holds(Drone) }, count: 1)));
            Assert.Subset(new HashSet<int>(PiecesInPlay.Of(config)), new HashSet<int> { TestBoard.Pieces.Count, Drone, Ball });
        }
    }
}
