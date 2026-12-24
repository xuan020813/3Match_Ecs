using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>棋子目标：同组的收集够了就一起消除。</summary>
    public class PieceGoalTests
    {
        static ComponentValue Set<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);

        static readonly PieceDef Nail = GroupBoard.Piece("nail", "钉子", GroupBoard.Health(2));

        readonly BoardRunner runner = new BoardRunner();
        readonly GroupBoard board = new GroupBoard();
        GameState state;

        /// <summary>
        /// <c>1</c>、<c>2</c> 是盖在上面的两组幕布，只收集水果；<c>L</c>、<c>M</c> 是两组锚头发射器，走的时候炸十字 3；<c>N</c> 是要打两下的钉子。
        /// </summary>
        public PieceGoalTests()
        {
            board.Add('N', Nail);
            var curtain = GroupBoard.Piece("curtain", "幕布", Layer.Cover, GroupBoard.Numbered, Goal("fruit"));
            var launcher = GroupBoard.Piece("launcher", "锚头发射器", GroupBoard.Hard, GroupBoard.Numbered, Goal("fruit", "nail"), Set(new Explosion { Area = new Area(AreaShape.Cross, 3), Damage = 1, Count = 1 }));
            board.Add('1', curtain, 1).Add('2', curtain, 2).Add('L', launcher, 1).Add('M', launcher, 2);
        }

        ComponentValue Goal(params string[] allowed) => Set(new PieceGoal { Allowed = PieceSet.Of(allowed.Select(board.Ref)) });
        GroupGoal Wants(int group, params (string Id, int Count, Colors Color)[] collects) => new GroupGoal(group, collects.Select(c => new Collect(board.IndexOf(c.Id), c.Count, c.Color)).ToArray());
        GroupGoal Reds(int group, int count) => Wants(group, ("fruit", count, Colors.Red));

        void Open(string[] main, string[] cover, params GroupGoal[] goals) => state = runner.NewGame(board.Config(main, cover, goals: goals), 1);

        /// <summary>凭空炸这一格一下，返回收集到的：给哪一格的那组，还差几个。</summary>
        (int Cell, int Left)[] Hit(int cell)
        {
            runner.Hit(state, cell, DamageKinds.Explosion, 1);
            return Collected;
        }

        (int Cell, int Left)[] Collected => state.Events.Where(e => e.Kind == EventKind.Collected).Select(e => (e.To, e.Value)).ToArray();
        string Covers => string.Concat(board.Draw(state, Layer.Cover));
        string Mains => string.Concat(board.Draw(state));
        int LeftOf(Layer layer, int cell, int line = 0) => state.World.Get<PieceGoal>(state.Board.At(layer, cell)).Left[line];

        /// <summary>颜色不对的不算；收够以前一张都不拉开；够了整组拉开，另一组还在。</summary>
        [Fact]
        public void Only_the_group_that_has_enough_opens_and_all_of_it()
        {
            Open(new[] { "YRSRS", "GGSBG" }, new[] { ".....", "11.2." }, Reds(1, 2), Wants(2, ("fruit", 1, Colors.Blue)));
            Assert.Empty(Hit(0));
            Assert.Equal(new[] { (5, 1) }, Hit(1));
            Assert.Equal((".....11.2.", 1, 1), (Covers, LeftOf(Layer.Cover, 5), LeftOf(Layer.Cover, 6)));
            Assert.Equal(new[] { (5, 0) }, Hit(3));
            Assert.Equal("........2.", Covers);
        }

        [Fact]
        public void The_event_says_what_was_collected_from_where_for_whom()
        {
            Open(new[] { "RS", "GG" }, new[] { "..", "11" }, Reds(1, 2));
            var fruit = state.Board.Top(0);
            Hit(0);
            var e = Assert.Single(state.Events, one => one.Kind == EventKind.Collected);
            Assert.Equal((state.Board.Top(2), 2, fruit, 0), (e.Entity, e.To, e.Other, e.From));
            Assert.Equal((board.IndexOf("fruit"), Colors.Red, 1), (e.Piece, e.Traits.Color, e.Value));
        }

        /// <summary>寻路选了「间接推进」，先去打还差的那种颜色；够了就不再挑。盖着的打不到，不算。</summary>
        [Theory]
        [InlineData(1, "5")]
        [InlineData(0, "2 3 4 5")]
        public void A_flight_goes_for_the_color_that_is_still_missing(int blues, string expected)
        {
            board.Add('?', TestBoard.Seeker(new Area(AreaShape.Cell), new[] { SeekRule.Indirect }));
            var ends = new SortedSet<int>();
            for (ulong seed = 0; seed < 40; seed++)
            {
                var goals = blues > 0 ? new[] { Reds(1, 1), Wants(2, ("fruit", 1, Colors.Blue)) } : new[] { Reds(1, 1), Wants(2, ("fruit", 1, Colors.Pink)) };
                state = runner.NewGame(board.Config(new[] { "?RGYGB", "RSSSSS" }, new[] { ".1....", "1....2" }, goals: goals), seed);
                runner.Step(state, PlayerInput.Click(0));
                ends.UnionWith(state.Events.Where(e => e.Kind == EventKind.Flew).Select(e => e.To));
            }
            Assert.Equal(expected, string.Join(" ", ends));
        }

        /// <summary>一颗只算给一组，先给关卡里写在前面的那一组，和组号大小无关。</summary>
        [Fact]
        public void The_group_written_first_is_served_first()
        {
            Open(new[] { "RSRSR", "GSGSG" }, new[] { ".....", "1.2.." }, Reds(2, 2), Reds(1, 1));
            Assert.Equal(new[] { (7, 1) }, Hit(0));
            Assert.Equal(new[] { (7, 0) }, Hit(2));
            Assert.Equal(".....1....", Covers);
            Assert.Equal(new[] { (5, 0) }, Hit(4));
            Assert.Equal("..........", Covers);
        }

        /// <summary>同一次攻击里多出来的，接着算给后面的组。</summary>
        [Fact]
        public void What_is_left_over_goes_to_the_next_group()
        {
            Open(new[] { "GSG", "RYR", "SRS" }, new[] { "1.2", "...", "..." }, Reds(1, 1), Reds(2, 3));
            runner.Step(state, PlayerInput.Swap(4, 7));
            Assert.Equal(new[] { (0, 0), (2, 2), (2, 1) }, Collected);
        }

        /// <summary>没有写颜色，就什么颜色都算。写了好几条，每一条都够才行。</summary>
        [Fact]
        public void Every_line_has_to_be_filled()
        {
            Open(new[] { "RSYS", "GSBN" }, new[] { "....", "1..." }, Wants(1, ("fruit", 1, Colors.Blue), ("fruit", 2, Colors.None)));
            Hit(0);
            Hit(2);
            Assert.Equal((1, 0), (LeftOf(Layer.Cover, 4, 0), LeftOf(Layer.Cover, 4, 1)));
            Assert.Empty(Hit(7));
            Hit(6);
            Assert.Equal("........", Covers);
        }

        /// <summary>打伤了还没打掉的不算，打掉的那一下才算。被旁边的匹配打掉也算。</summary>
        [Fact]
        public void Only_what_is_destroyed_counts()
        {
            Open(new[] { "RRYR", "SNRS", "LSSS" }, null, Wants(1, ("nail", 1, Colors.None)));
            Assert.Empty(Hit(5));
            Assert.Equal("L", Mains.Substring(8, 1));
            runner.Step(state, PlayerInput.Swap(2, 6));
            Assert.Equal(new[] { (8, 0) }, Collected);
            Assert.Equal("............", Mains);
        }

        /// <summary>被放出来的顶替掉的、变成了别的棋子的，都不算。</summary>
        [Fact]
        public void Replaced_and_turned_pieces_do_not_count()
        {
            Open(new[] { "RSR", "GSS" }, new[] { "...", "1.." }, Reds(1, 1));
            BoardActions.Release(state, Entity.None, 1, TestBoard.IndexOf("stone"), 0);
            BoardActions.Turn(state, state.Board.Top(2), TestBoard.IndexOf("bomb"));
            Assert.Equal((0, 1), (Collected.Length, LeftOf(Layer.Cover, 3)));
        }

        /// <summary>开局自己消掉的不算。</summary>
        [Fact]
        public void The_opening_does_not_count()
        {
            Open(new[] { "RRR", "GSS" }, new[] { "...", "1.." }, Reds(1, 3));
            Assert.Equal(3, LeftOf(Layer.Cover, 3));
        }

        /// <summary>收集够以前怎么打都不会少，也挡住下面。够了是死亡：同组的每一颗都发动自己的爆炸。</summary>
        [Fact]
        public void It_cannot_be_broken_and_goes_off_when_it_has_enough()
        {
            state = runner.NewGame(board.Config(new[] { "RSxL", "SSSS", "xLSR" }, ground: new[] { "...s", "....", "...." }, goals: Reds(1, 2)), 1);
            Hit(3);
            Hit(9);
            Assert.Equal(("...L.....L..", 2), (Mains, TestBoard.GroundAt(state, 3)));
            Hit(0);
            Assert.Equal((9, 9), (TestBoard.HealthAt(state, 2, 0), TestBoard.HealthAt(state, 0, 2)));
            Hit(11);
            Assert.Equal("............", Mains);
            Assert.Equal((8, 8, 1), (TestBoard.HealthAt(state, 2, 0), TestBoard.HealthAt(state, 0, 2), TestBoard.GroundAt(state, 3)));
            Assert.Equal(new[] { 3, 9 }, state.Events.Where(e => e.Kind == EventKind.Died && e.To != 11).Select(e => e.To));
        }

        /// <summary>一组走的时候炸掉的，接着算给别的组。</summary>
        [Fact]
        public void One_group_going_off_can_finish_another()
        {
            Open(new[] { "RSS", "SLR", "SSM" }, null, Reds(1, 1), Reds(2, 1));
            Hit(0);
            Assert.Equal(".........", Mains);
        }

        /// <summary>盖着的水果不能匹配，也不下落。拉开以后，同一步里就接着落、接着匹配。</summary>
        [Fact]
        public void What_was_covered_takes_part_once_it_is_open()
        {
            Open(new[] { "SSB", "SS.", "RSS" }, new[] { "..1", "...", "..." }, Reds(1, 1));
            Assert.Equal(new[] { "SSB", "SS." }, TestBoard.Draw(state).Take(2));
            Hit(6);
            Assert.Equal(new[] { "SS.", "SSB" }, TestBoard.Draw(state).Take(2));

            Open(new[] { "BBB", "SSS", "RSS" }, new[] { "1.1", "...", "..." }, Reds(1, 1));
            Assert.Equal("BBB", TestBoard.Draw(state)[0]);
            Hit(6);
            Assert.Equal("...", TestBoard.Draw(state)[0]);
        }

        /// <summary>打不坏、要等别的才离场的，打它没有用：幕布、锚头发射器、箭靶架，无人机都不选。挨打有用的蜂巢照样选。</summary>
        [Theory]
        [InlineData("fGLTR", 4)]
        [InlineData("fGLTH", 4)]
        [InlineData("fGLTS", -1)]
        public void Drones_look_elsewhere(string main, int end)
        {
            var rack = Set(new ClearTogether { When = ClearWhen.KindGone, Kind = board.Ref("nail") });
            board.Add('T', GroupBoard.Piece("rack", "箭靶架", GroupBoard.Hard, GroupBoard.Numbered, rack), 3).Add('H', GroupBoard.Piece("hive", "蜂巢", GroupBoard.Hard));
            Open(new[] { main }, new[] { ".1..." }, Wants(1, ("fruit", 5, Colors.None)));
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(end, state.Events.Where(e => e.Kind == EventKind.Flew).Select(e => e.To).DefaultIfEmpty(-1).Single());
        }

        /// <summary>带着炸弹飞时，它们也不算障碍；真的盖住了，照样挨这一下，也照样挡住下面。</summary>
        [Fact]
        public void They_do_not_draw_a_wide_blast_either()
        {
            var bomber = TestBoard.Seeker(new Area(AreaShape.Square, 3), SeekRule.Obstacle);
            board.Add('F', GroupBoard.Piece("bomber", "带炸弹的", bomber.Components.Values.ToArray()));
            Open(new[] { "FSLLRSxSR" }, null);
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(6, Assert.Single(state.Events, e => e.Kind == EventKind.Flew).To);
            Assert.Equal("..LL.....", Mains);
        }

        /// <summary>中途才上场的，跟着同组已经收集到的算。</summary>
        [Fact]
        public void One_that_arrives_later_joins_in()
        {
            Open(new[] { "RSR", "GGS" }, new[] { "...", "1.." }, Reds(1, 2));
            Hit(0);
            int curtain = board.IndexOf("curtain");
            Lifecycle.Spawn(state, curtain, 4, components: state.Config.Pieces[curtain].Components.With(new[] { TestBoard.Opening<PieceGroup>(1) }));
            Assert.Equal(1, LeftOf(Layer.Cover, 4));
            Hit(2);
            Assert.Equal("......", Covers);
        }

        // ---- 配错了 ----

        [Fact]
        public void Wrong_levels_are_reported()
        {
            string One(string main, params GroupGoal[] goals) => Assert.Single(board.ErrorsOf(new[] { main }, goals: goals));
            Assert.Empty(board.ErrorsOf(new[] { "LM" }, goals: new[] { Reds(1, 1), Wants(2, ("nail", 1, Colors.None)) }));
            Assert.Contains("组号 2 的锚头发射器有「棋子目标」，「组」里却没有写这一组要收集什么", One("LM", Reds(1, 1)));
            Assert.Contains("组号 1 的锚头发射器不能收集石头，能收集的有：水果、钉子", One("L", Wants(1, ("stone", 1, Colors.None))));

            board.Add('0', board.Config(new[] { "S" }).Pieces[board.IndexOf("launcher")]).Add('n', GroupBoard.Piece("post", "柱子", GroupBoard.Numbered), 5);
            Assert.Contains("锚头发射器有「棋子目标」，每一颗都要设「组号」", One("0"));
            Assert.Contains("组号 5 写了「收集」，这一组里却没有带「棋子目标」的棋子", One("n", Reds(5, 1)));

            var many = Enumerable.Range(0, 6).Select(i => ("fruit", 1, (Colors)(1 << i))).Append(("fruit", 1, Colors.None)).Append(("nail", 1, Colors.None)).ToArray();
            Assert.Empty(board.ErrorsOf(new[] { "L" }, goals: Wants(1, many)));
            Assert.Contains("test：组号 1 的「收集」写了 9 条，最多 8 条", board.ErrorsOf(new[] { "L" }, goals: Wants(1, many.Append(("stone", 1, Colors.None)).ToArray())));
        }

        [Fact]
        public void A_piece_with_a_goal_needs_a_number()
        {
            Assert.Contains("「棋子目标」需要「编号」", Assert.Single(board.ErrorsOf(GroupBoard.Piece("odd", "怪", Goal("fruit")))));
            Assert.Empty(board.ErrorsOf(GroupBoard.Piece("fine", "好", GroupBoard.Numbered, Goal("fruit"))));
        }
    }
}
