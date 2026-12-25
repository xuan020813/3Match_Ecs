using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>寻路的「间接推进」：帮乌龟清掉要落过的格，帮小鸟打羽毛。还有打不坏的棋子，什么时候算能推进目标。</summary>
    public class RouteTests
    {
        static ComponentValue Set<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);

        readonly BoardRunner runner = new BoardRunner();
        /// <summary>
        /// <c>T</c> 乌龟，<c>F</c> 每回合自己往上走的跳跳蛙，<c>W</c> 小鸟，<c>r</c> 羽毛，<c>H</c> 桥洞。挡路的：<c>K</c> 箭靶架，<c>B</c> 蜂巢，盖在上面的 <c>c</c> 幕布、<c>w</c> 蜘蛛网、<c>l</c> 树叶，地面上的 <c>A</c> 奖杯架。
        /// </summary>
        readonly GroupBoard board = new GroupBoard();

        public RouteTests()
        {
            var thin = Set(new Health { Max = 1, Takes = DamageKinds.Match | DamageKinds.Explosion });
            board.Add('T', GroupBoard.Piece("turtle", "乌龟", Set<Swappable>(), Set<Fallable>(), Set<ExitCollect>()))
                .Add('F', GroupBoard.Piece("frog", "跳跳蛙", Set<Swappable>(), Set<Fallable>(), Set<ExitCollect>(), Set<Climb>()))
                .Add('r', GroupBoard.Piece("feather", "羽毛", thin, Set(new PieceColor { Options = Colors.Pink, Matchable = YesNo.Yes, Irreplaceable = YesNo.Yes }), Set<Swappable>(), Set<Fallable>()));
            board.Add('W', GroupBoard.Piece("bird", "小鸟", Set<Swappable>(), Set<Passage>(), Set<ExitCollect>(), Set(new Climb { When = ClimbTime.EachCleared, Cleared = board.Ref("feather") })))
                .Add('H', GroupBoard.Piece("arch", "桥洞", Set<Passage>()))
                .Add('K', GroupBoard.Piece("rack", "箭靶架", GroupBoard.Hard, GroupBoard.Numbered, Set(new ClearTogether { When = ClearWhen.OneGone })), 1)
                .Add('B', GroupBoard.Piece("hive", "蜂巢", GroupBoard.Hard))
                .Add('c', GroupBoard.Piece("curtain", "幕布", Layer.Cover)).Add('w', GroupBoard.Piece("web", "蜘蛛网", Layer.Cover, thin)).Add('l', GroupBoard.Piece("leaves", "树叶", Layer.Cover, thin, Set<LooseCover>()))
                .Add('A', GroupBoard.Piece("trophy-rack", "奖杯架", Layer.Ground, Set<PieceGroup>(), Set<PieceDirection>(), Set(new Belt { Only = board.Ref("web") })));
        }

        Goal Exits(string id, int count = 1) => new Goal(board.IndexOf(id), CountKind.Exited, count);

        /// <summary>六十个种子里飞去过的所有终点，从小到大。飞的是第 0 格那个。</summary>
        /// <param name="entrances">给了就有补充，从这几格来。</param>
        int[] Ends(string[] main, Goal[] goals, string[] cover = null, string[] ground = null, Area? area = null, int[] entrances = null, params SeekRule[] order)
        {
            board.Add('?', TestBoard.Seeker(area ?? new Area(AreaShape.Cell), order.Length == 0 ? new[] { SeekRule.Indirect } : order));
            var ends = new HashSet<int>();
            for (ulong seed = 0; seed < 60; seed++)
            {
                var config = board.Config(main, cover, ground, refill: entrances != null);
                config.Level.Goals = goals;
                config.Level.Entrances = entrances?.Select(cell => new Entrance(cell)).ToArray();
                var state = runner.NewGame(config, seed);
                runner.Step(state, PlayerInput.Click(0));
                ends.UnionWith(state.Events.Where(e => e.Kind == EventKind.Flew).Select(e => e.To));
            }
            return ends.OrderBy(cell => cell).ToArray();
        }

        // ---- 要落过的格 ----

        /// <summary>乌龟下面的才算。没有它的目标，或者不比这一项，就都一样。</summary>
        [Fact]
        public void A_flight_clears_the_way_for_a_piece_that_falls_to_its_exit()
        {
            string[] main = { "?T.", "SRG" };
            Assert.Equal(new[] { 4 }, Ends(main, new[] { Exits("turtle") }));
            Assert.Equal(new[] { 4 }, Ends(main, new[] { Exits("turtle", Goal.All) }));
            Assert.Equal(new[] { 4, 5 }, Ends(main, new Goal[0]));
            Assert.Equal(new[] { 4, 5 }, Ends(main, new[] { Exits("frog") }));
            Assert.Equal(new[] { 4, 5 }, Ends(main, new[] { Exits("turtle") }, order: SeekRule.LowestHealth));
        }

        /// <summary>一直看到底，中间穿过桥洞；旁边的不算。</summary>
        [Fact]
        public void The_way_goes_all_the_way_down()
            => Assert.Equal(new[] { 4, 10 }, Ends(new[] { "?TS", "SRY", "SHS", "SGB" }, new[] { Exits("turtle") }));

        /// <summary>没有格子的地方、补充口都落不进去，从旁边斜着下。</summary>
        [Fact]
        public void A_hole_or_an_entrance_turns_the_way_aside()
        {
            Assert.Equal(new[] { 4, 8, 11 }, Ends(new[] { "?TS", "SRY", "S G", "SPB" }, new[] { Exits("turtle") }));
            Assert.Equal(new[] { 4, 8 }, Ends(new[] { "?TS", "SRY", "SGB" }, new[] { Exits("turtle") }, entrances: new[] { 7 }));
        }

        /// <summary>打得开的不改道；永远挡着的，从它旁边斜着下去，先左后右。</summary>
        [Theory]
        [InlineData("SxGY", 5)]   // 箱子
        [InlineData("SBGY", 5)]   // 蜂巢：打它照样算数，还没有完成目标以前不当它永远挡着
        [InlineData("SSGY", 6)]
        [InlineData("SKGY", 6)]
        [InlineData("GSBY", 4)]
        public void What_can_be_broken_stays_on_the_way(string below, int end)
            => Assert.Equal(new[] { end }, Ends(new[] { "?TSS", below, "SSSS" }, new[] { Exits("turtle") }));

        [Theory]
        [InlineData("...." + ".w..", null, 5)]
        [InlineData("...." + ".l..", null, 5)]
        [InlineData("...." + ".c..", null, 6)]
        [InlineData("........", "...." + ".A..", 6)]
        public void What_presses_or_keeps_out_counts_too(string cover, string ground, int end)
        {
            string[] Rows(string cells) => cells == null ? null : new[] { cells.Substring(0, 4), cells.Substring(4) };
            Assert.Equal(new[] { end }, Ends(new[] { "?TSS", ground == null ? "SRGY" : "S.GY" }, new[] { Exits("turtle") }, Rows(cover), Rows(ground)));
        }

        /// <summary>盖着也能落的，打不掉也不挡路：那一格打不到，就打它下面的。</summary>
        [Fact]
        public void A_loose_cover_never_bars_the_way()
        {
            board.Add('L', GroupBoard.Piece("glass", "打不掉的树叶", Layer.Cover, Set<LooseCover>()));
            Assert.Equal(new[] { 9 }, Ends(new[] { "?TSS", "SRGY", "SBPS" }, new[] { Exits("turtle") }, new[] { "....", ".L..", "...." }));
        }

        /// <summary>跳跳蛙自己往上走，下面打空了反而离得更远。</summary>
        [Fact]
        public void A_piece_that_climbs_by_itself_wants_nothing_below_it()
            => Assert.Equal(new[] { 4, 5 }, Ends(new[] { "?F.", "SRG" }, new[] { Exits("frog") }));

        /// <summary>照排的先后比：直接推进目标的排在前面，就先打它。</summary>
        [Fact]
        public void A_direct_goal_may_come_first()
        {
            var goals = new[] { Exits("turtle"), new Goal(board.IndexOf("fruit"), CountKind.Cleared, 1, Colors.Green) };
            Assert.Equal(new[] { 5 }, Ends(new[] { "?T.", "SRG" }, goals, order: new[] { SeekRule.Goal, SeekRule.Indirect }));
            Assert.Equal(new[] { 4 }, Ends(new[] { "?T.", "SRG" }, goals, order: new[] { SeekRule.Indirect, SeekRule.Goal }));
        }

        [Fact]
        public void A_wide_blast_goes_where_most_of_the_way_is()
            => Assert.Equal(new[] { 6, 11 }, Ends(new[] { "?TSSG", "SRSSB", "SYSSG" }, new[] { Exits("turtle") }, area: new Area(AreaShape.Square, 3)));

        /// <summary>每一项都选上也放得下，写进文件一项不少，读回去不报错。</summary>
        [Fact]
        public void Every_rule_fits_into_one_order()
        {
            var all = Labels.Of(typeof(SeekRule)).Select(label => (SeekRule)label.Value).ToArray();
            Assert.Equal(SeekOrder.Length, all.Length);
            var seeker = TestBoard.Seeker(new Area(AreaShape.Cell), all);
            Assert.Equal(all, new SeekOrder(all).ToList());
            Assert.Contains(string.Join(", ", Labels.Of(typeof(SeekRule)).Select(label => "\"" + label.Name + "\"")), PieceFile.Write(seeker, TestBoard.Pieces));
            Assert.Empty(board.ErrorsOf(seeker));
        }

        // ---- 羽毛和小鸟 ----

        /// <summary>小鸟的目标还差，羽毛就算有用，场上现在有没有小鸟都一样。</summary>
        [Fact]
        public void A_flight_goes_for_what_makes_another_climb()
        {
            Assert.Equal(new[] { 2 }, Ends(new[] { "?SrRG" }, new[] { Exits("bird", 9) }));
            Assert.Equal(new[] { 2, 3, 4 }, Ends(new[] { "?SrRG" }, new Goal[0]));
            Assert.Equal(new[] { 2 }, Ends(new[] { "?SrRG" }, new[] { Exits("bird", 9) }, order: new[] { SeekRule.Obstacle, SeekRule.Indirect }));
            Assert.Equal(new[] { 5 }, Ends(new[] { "?SrRGx" }, new[] { Exits("bird", 9) }, order: new[] { SeekRule.Obstacle, SeekRule.Indirect }));
        }

        // ---- 打不坏的，什么时候算能推进目标 ----

        /// <summary>收割机后面还有要吃的麦子就算。麦子自己不算。宝石切割机的每一节都算。</summary>
        [Fact]
        public void A_chain_counts_while_a_hit_brings_the_goal_closer()
        {
            board.Add('h', GroupBoard.Piece("harvester", "收割机", GroupBoard.Hard, GroupBoard.Numbered, Set(new Chain { Kind = ChainKind.HeadWalks })), 5)
                .Add('m', GroupBoard.Piece("wheat", "麦子", GroupBoard.Numbered), 5)
                .Add('>', GroupBoard.Piece("cutter", "宝石切割机", GroupBoard.Hard, GroupBoard.Numbered, Set<PieceDirection>(), Set(new Chain { Kind = ChainKind.TailRetracts })), 6, TestBoard.Opening<PieceDirection>((int)Directions.Right));
            Assert.Equal(new[] { 2 }, Ends(new[] { "?ShmmxR" }, new[] { new Goal(board.IndexOf("wheat"), CountKind.Eaten, 2) }, order: SeekRule.Goal));
            Assert.Equal(new[] { 2, 5, 6 }, Ends(new[] { "?ShmmxR" }, new[] { new Goal(board.IndexOf("fruit"), CountKind.Eaten, 2) }, order: SeekRule.Goal));
            Assert.Equal(new[] { 2, 3, 4 }, Ends(new[] { "?S>>>xR" }, new[] { new Goal(board.IndexOf("cutter"), CountKind.Cleared, 2) }, order: SeekRule.Goal));
        }

        /// <summary>雪球机打它只会放出更多的雪，不算；打掉以后放出来的冰雕算。</summary>
        [Fact]
        public void What_fills_up_again_does_not_bring_its_own_goal_closer()
        {
            ComponentValue Snows(ProduceWhen when) => Set(new Producer { When = when, Pieces = PieceSet.Of(new[] { board.Ref("snow") }), Count = 1, Where = ProduceWhere.Anywhere });
            board.Add('Q', GroupBoard.Piece("machine", "雪球机", GroupBoard.Health(3), Snows(ProduceWhen.Emptied)), 0, TestBoard.Opening<Producer>(5))
                .Add('I', GroupBoard.Piece("statue", "冰雕", GroupBoard.Health(3), Snows(ProduceWhen.Cleared)));
            var snow = new[] { new Goal(board.IndexOf("snow"), CountKind.Cleared, Goal.All) };
            Assert.Equal(new[] { 3 }, Ends(new[] { "?SQIx" }, snow, order: SeekRule.Goal));
        }

        /// <summary>猫头鹰信箱的目标刚完成，马上要走，同一步后来的无人机不再选它。蜂巢要到回合结束才关，照旧可以选。</summary>
        [Theory]
        [InlineData(YesNo.No, 1, 5)]
        [InlineData(YesNo.No, 2, 3)]
        [InlineData(YesNo.Yes, 1, 3)]
        public void One_that_is_about_to_go_is_left_alone(YesNo waits, int count, int end)
        {
            board.Add('o', GroupBoard.Piece("mailbox", "猫头鹰信箱", GroupBoard.Hard, Set(new Becomes { GoalDone = Fate.Leaves, Waits = waits })));
            var bomber = GroupBoard.Piece("bomber", "先炸再飞", TestBoard.Pieces[TestBoard.IndexOf("drone")].Components.Values.ToArray());
            board.Add('D', bomber);
            var config = board.Config(new[] { "oDSoSR" });
            config.Level.Goals = new[] { new Goal(board.IndexOf("mailbox"), CountKind.Struck, count) };
            var state = runner.NewGame(config, 1);
            runner.Step(state, PlayerInput.Click(1));
            int to = Assert.Single(state.Events, e => e.Kind == EventKind.Flew).To;
            if (end == 3) Assert.Contains(to, new[] { 0, 3 });
            else Assert.Equal(end, to);
        }
    }
}
