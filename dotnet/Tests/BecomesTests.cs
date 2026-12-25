using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>「变成」：每回合结束时、目标完成后、不用再放时，变成另一种或者离场。</summary>
    public class BecomesTests
    {
        static ComponentValue C<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);
        static readonly int First = TestBoard.Pieces.Count;   // 自己加的从这里排起，互相变的先说好对方排第几
        static PieceRef Added(int at) => PieceRef.To(First + at);

        static readonly PieceDef Open = GroupBoard.Piece("acorn-box", "金橡子盒", GroupBoard.Health(1), C<Swappable>(), C<Fallable>(), C(new Becomes { EachTurn = Fate.Turns(Added(1)) }));
        static readonly PieceDef Shut = GroupBoard.Piece("acorn-box-shut", "合上的金橡子盒", C<Swappable>(), C<Fallable>(), C(new Becomes { EachTurn = Fate.Turns(Added(0)) }));
        /// <summary><c>O</c> 是打开的，<c>C</c> 是合上的。</summary>
        static GroupBoard Boxes() => new GroupBoard().Add('O', Open).Add('C', Shut);

        static readonly PieceDef Hive = GroupBoard.Piece("hive", "蜂巢", GroupBoard.Hard, C(new Becomes { GoalDone = Fate.Turns(Added(1)), Waits = YesNo.Yes }));
        static readonly PieceDef ShutHive = GroupBoard.Piece("hive-shut", "关闭的蜂巢");
        static readonly PieceDef Mailbox = GroupBoard.Piece("mailbox", "猫头鹰信箱", GroupBoard.Hard, C(new Becomes { GoalDone = Fate.Leaves }));

        /// <summary>怎么也完不成的一条，免得别的完成了就结束。</summary>
        static readonly Goal Endless = new Goal(TestBoard.IndexOf("ball"), CountKind.Cleared, 99);

        readonly BoardRunner runner = new BoardRunner();
        GameState Start(GameConfig config, params Goal[] goals) { config.Level.Goals = goals; return runner.NewGame(config, 1); }
        static int PieceAt(GameState state, int cell) => state.World.Get<Unit>(state.Board.At(Layer.Main, cell)).Piece;

        // ---- 每回合结束时 ----

        /// <summary>金橡子盒：打开和合上来回变，一回合只变一次。变的不算被消除。</summary>
        [Fact]
        public void An_acorn_box_opens_and_shuts_every_turn()
        {
            var board = Boxes();
            var state = Start(board.Config(new[] { "*SSSOCSSS*" }));
            var result = runner.Step(state, PlayerInput.Click(0));
            Assert.Equal("....CO....", board.Draw(state)[0]);
            Assert.Equal(new[] { (EventKind.Left, 4), (EventKind.Spawned, 4), (EventKind.Left, 5), (EventKind.Spawned, 5) }, result.Events.TakeLast(4).Select(e => (e.Kind, e.To)));
            runner.Step(state, PlayerInput.Click(9));
            Assert.Equal("....OC....", board.Draw(state)[0]);
        }

        /// <summary>合上时打不动，也照样挡住下面；照样会掉。</summary>
        [Fact]
        public void A_shut_box_cannot_be_hit_and_blocks_what_is_below()
        {
            var board = Boxes();
            var state = Start(board.Config(new[] { "CSRS", "*S*S" }, ground: new[] { "s...", "...." }));
            runner.Step(state, PlayerInput.Click(4));
            Assert.Equal(2, TestBoard.GroundAt(state, 0));
            Assert.Equal(new[] { "....", "O..." }, board.Draw(state));
        }

        /// <summary>「清除全部」把合上的也算进去，不会一合上就赢。</summary>
        [Fact]
        public void A_shut_box_still_counts_for_clearing_all()
        {
            var board = Boxes();
            var state = Start(board.Config(new[] { "OSSS*SSSO*" }), new Goal(First, CountKind.Cleared, Goal.All));
            var result = runner.Step(state, PlayerInput.Click(4));
            Assert.Equal((2, Outcome.Playing, "C.......C."), (state.Goals[0].Left, result.Outcome, board.Draw(state)[0]));
        }

        // ---- 目标完成后 ----

        /// <summary>蜂巢：等到回合结束才关，全场的一起关。</summary>
        [Fact]
        public void Hives_shut_at_the_end_of_the_turn()
        {
            var board = new GroupBoard().Add('h', Hive).Add('H', ShutHive);
            var state = Start(board.Config(new[] { "RSSSS", "SSSSS", "SSSSS", "*hSSh" }), new Goal(First, CountKind.Struck, 1));
            var events = runner.Step(state, PlayerInput.Click(15)).Events.ToList();
            Assert.Equal(".H..H", board.Draw(state)[3]);
            Assert.Equal(0, state.Goals[0].Left);
            Assert.Equal(new[] { EventKind.Left, EventKind.Spawned, EventKind.Left, EventKind.Spawned }, events.TakeLast(4).Select(e => e.Kind));
        }

        /// <summary>猫头鹰信箱：这一轮打完、下落以前就离场，上面的当场掉下来。盖着它的留下；没有写它的目标的不动。</summary>
        [Fact]
        public void Mailboxes_leave_before_anything_falls()
        {
            var board = new GroupBoard().Add('m', Mailbox).Add('h', GroupBoard.Piece("niche", "蝙蝠石龛", GroupBoard.Hard, C(new Becomes { GoalDone = Fate.Leaves })));
            var state = Start(board.Config(new[] { "RSSSSm", "mSSSSS", "SSSSSS", "SS*SSh" }, new[] { ".....b", "......", "......", "......" }), new Goal(First, CountKind.Struck, 1));
            var kinds = runner.Step(state, PlayerInput.Click(20)).Events.Select(e => e.Kind).ToList();
            Assert.Equal(new[] { "......", "......", "......", ".....h" }, board.Draw(state));
            Assert.Equal(".RS", TestBoard.Draw(state)[0].Substring(0, 1) + TestBoard.Draw(state)[1].Substring(0, 2));
            Assert.False(state.Board.At(Layer.Cover, 5).IsNone);
            Assert.Equal(2, kinds.Count(kind => kind == EventKind.Left));
            Assert.True(kinds.LastIndexOf(EventKind.Left) < kinds.IndexOf(EventKind.Fell));
        }

        /// <summary>炸弹送完最后一封信，连锁的无人机不再选还没走的信箱；目标没完成就照样选它。</summary>
        [Theory]
        [InlineData(1, ".*")]
        [InlineData(3, "m*")]
        public void A_drone_passes_over_what_is_about_to_leave(int goal, string expected)
        {
            var board = new GroupBoard().Add('m', Mailbox);
            var state = Start(board.Config(new[] { "m*dSSSSSm", "SSSSSSSSR" }), new Goal(First, CountKind.Struck, goal), Endless);
            var flew = Assert.Single(runner.Step(state, PlayerInput.Click(1)).Events, e => e.Kind == EventKind.Flew);
            Assert.Equal(goal == 1, flew.To == 17);
            Assert.Equal(expected[0], board.Draw(state)[0][8]);
        }

        /// <summary>完成以后才露出来的，那一轮打完也走。</summary>
        [Fact]
        public void One_that_shows_up_later_leaves_too()
        {
            var board = new GroupBoard().Add('m', Mailbox);
            var crate = GroupBoard.Piece("crate", "木箱", GroupBoard.Health(1), C(new Container { Allowed = PieceSet.Of(new[] { Added(0) }) }));
            board.Add('X', crate, 0, new Opening(GameComponents.All.Get<Container>().Openings.Single(), Added(0)));
            var state = Start(board.Config(new[] { "m*SSSSX*" }), new Goal(First, CountKind.Struck, 1), Endless);
            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal("......X.", board.Draw(state)[0]);
            var events = runner.Step(state, PlayerInput.Click(7)).Events.ToList();
            Assert.Contains(events, e => e.Kind == EventKind.Released);
            Assert.Equal("........", board.Draw(state)[0]);
        }

        /// <summary>羽毛：看的是小鸟的目标。完成了就变回水果，颜色不变；没完成以前照样补羽毛，完成以后直接补水果。</summary>
        [Fact]
        public void Feathers_turn_back_once_the_birds_are_done()
        {
            var bird = GroupBoard.Piece("bird", "小鸟", GroupBoard.Health(1));
            var feather = GroupBoard.Piece("feather", "羽毛", C(new Health { Max = 1, Takes = DamageKinds.Match | DamageKinds.Explosion }), C<Swappable>(), C<Fallable>(),
                C(new PieceColor { Options = TestBoard.AllColors, Matchable = YesNo.Yes, Irreplaceable = YesNo.Yes }), C(new Becomes { GoalDone = Fate.Turns(PieceRef.To(0)), Whose = Added(0) }));
            var board = new GroupBoard().Add('b', bird).Add('F', feather, 0, TestBoard.Opening<PieceColor>((int)Colors.Blue));
            Assert.Empty(board.ErrorsOf(feather));
            var config = board.Config(new[] { "FSSS*bSSSb*" }, refill: true);
            config.Level.Spawns = new[] { new SpawnWeight(First + 1, 1) };
            var state = Start(config, new Goal(First, CountKind.Cleared, 2), Endless);
            runner.Step(state, PlayerInput.Click(4));
            Assert.Equal(new[] { First + 1, First + 1, First + 1 }, new[] { 0, 4, 5 }.Select(cell => PieceAt(state, cell)));
            var second = state.World.Get<PieceColor>(state.Board.Top(4)).Value;

            runner.Step(state, PlayerInput.Click(10));
            Assert.Equal(new[] { 0, 0, 0, 0, 0 }, new[] { 0, 4, 5, 9, 10 }.Select(cell => PieceAt(state, cell)));
            Assert.Equal((Colors.Blue, second), (state.World.Get<PieceColor>(state.Board.Top(0)).Value, state.World.Get<PieceColor>(state.Board.Top(4)).Value));
        }

        /// <summary>小鸟收走一只、场上的又够了，补充里就不再补羽毛；已经在场上的留着，目标完成才变。数量本来就够、还没有收走过的，照样补。</summary>
        [Theory]
        [InlineData(2, true)]
        [InlineData(3, false)]
        public void Feathers_stop_coming_once_no_more_birds_are_owed(int goal, bool stopped)
        {
            var bird = GroupBoard.Piece("bird", "小鸟", C<Swappable>(), C<Passage>(), C(new ExitCollect { Refills = YesNo.Yes }));
            var feather = GroupBoard.Piece("feather", "羽毛", C(new Health { Max = 1, Takes = DamageKinds.Match | DamageKinds.Explosion }), C<Swappable>(), C<Fallable>(),
                C(new PieceColor { Options = TestBoard.AllColors, Matchable = YesNo.Yes, Irreplaceable = YesNo.Yes }), C(new Becomes { GoalDone = Fate.Turns(PieceRef.To(0)), Whose = Added(0) }));
            var board = new GroupBoard().Add('b', bird).Add('F', feather, 0, TestBoard.Opening<PieceColor>((int)Colors.Blue));
            var config = board.Config(new[] { "F*SSRbRRSbS" }, refill: true);
            config.Level.Spawns = new[] { new SpawnWeight(First + 1, 1) };
            config.Level.ExitCells = new[] { 4 };
            config.Level.BirthCells = new[] { 10 };   // 石头占着，还差也补不出来
            var state = Start(config, new Goal(First, CountKind.Exited, goal), Endless);

            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal((First + 1, First + 1), (PieceAt(state, 0), PieceAt(state, 1)));   // 还没有收走过
            Assert.True(runner.Step(state, PlayerInput.Swap(4, 5)).Legal);   // 三颗红的连上，小鸟到了出口
            Assert.Equal(goal - 1, state.Goals[0].Left);
            foreach (int cell in new[] { 4, 5, 6, 7 }) Assert.Equal(stopped ? 0 : First + 1, PieceAt(state, cell));
            Assert.Equal(First + 1, PieceAt(state, 0));
        }

        // ---- 不用再放时 ----

        static ComponentValue Releases(PieceRef piece) => C(new Producer { When = ProduceWhen.Emptied, Where = ProduceWhere.Anywhere, Count = 3, Pieces = PieceSet.Of(new[] { piece }) });

        /// <summary>雪球机：合用的总数放完了，那一组的全部关上。</summary>
        [Fact]
        public void Every_machine_shuts_when_the_total_is_used_up()
        {
            var machine = GroupBoard.Piece("snowball-machine", "雪球机", GroupBoard.Health(3), GroupBoard.Numbered, Releases(PieceRef.To(TestBoard.IndexOf("snow"))), C(new Becomes { Spent = Fate.Turns(Added(1)) }));
            var one = TestBoard.Opening<Health>(1);
            var board = new GroupBoard().Add('M', machine, 1, TestBoard.Opening<Producer>(4), one).Add('m', GroupBoard.Piece("machine-shut", "关闭的雪球机")).Add('N', machine, 2, TestBoard.Opening<Producer>(9), one);
            Assert.Empty(board.ErrorsOf(machine));
            var sandbox = new Sandbox(board.Config(new[] { "MSMSNSRSYSGSB" }));
            sandbox.Hit(0, DamageKinds.Explosion);
            Assert.Equal("M.M.N........", board.Draw(sandbox.State)[0]);
            sandbox.Hit(2, DamageKinds.Explosion);
            Assert.Equal("m.m.N........", board.Draw(sandbox.State)[0]);
        }

        /// <summary>炼金坩埚：有一颗放完时，场上的爪子够完成目标了，全场的一起关，同时打空、排在后面的那颗也不再放。没有写目标就一直开着。</summary>
        [Fact]
        public void A_cauldron_shuts_when_there_are_enough_claws()
        {
            var cauldron = GroupBoard.Piece("cauldron", "炼金坩埚", GroupBoard.Health(3), Releases(Added(1)), C(new Becomes { Spent = Fate.Turns(Added(2)) }));
            Sandbox Lay(params Goal[] goals)
            {
                var board = new GroupBoard().Add('U', cauldron, 0, TestBoard.Opening<Health>(1)).Add('c', GroupBoard.Piece("claw", "爪子", GroupBoard.Health(1))).Add('u', GroupBoard.Piece("cauldron-shut", "关闭的炼金坩埚"));
                var config = board.Config(new[] { "USUSUSSRSYSGSBSPSK" });
                config.Level.Goals = goals;
                return new Sandbox(config);
            }
            int[] Kinds(Sandbox sandbox) => new[] { 0, 2, 4 }.Select(cell => PieceAt(sandbox.State, cell) - First).ToArray();
            int[] Claws(Sandbox sandbox) => Enumerable.Range(0, 18).Where(cell => !sandbox.State.Board.Top(cell).IsNone && PieceAt(sandbox.State, cell) == First + 1).ToArray();

            var sandbox = Lay(new Goal(First + 1, CountKind.Cleared, 4));
            sandbox.Hit(0, DamageKinds.Explosion);
            Assert.Equal((3, 0, 0, 0), (Claws(sandbox).Length, Kinds(sandbox)[0], Kinds(sandbox)[1], Kinds(sandbox)[2]));
            sandbox.State.Attacks.Enqueue(new Attack(Entity.None, DamageKinds.Explosion, 1, 4), new[] { 4 });
            sandbox.Hit(2, DamageKinds.Explosion);   // 两颗同一轮打空
            Assert.Equal((6, 2, 2, 2), (Claws(sandbox).Length, Kinds(sandbox)[0], Kinds(sandbox)[1], Kinds(sandbox)[2]));

            sandbox = Lay();
            sandbox.Hit(0, DamageKinds.Explosion);
            Assert.Equal((3, 0), (Claws(sandbox).Length, Kinds(sandbox)[0]));
        }

        // ---- 配置 ----

        /// <summary>没有选的不写出来；写的是棋子的编号，或者「离场」。</summary>
        [Fact]
        public void It_is_written_as_the_piece_or_leaves()
        {
            var board = Boxes();
            var pieces = board.Config(new[] { "O" }).Pieces;
            Assert.Contains("\"变成\": { \"每回合结束时\": \"acorn-box-shut\" }", PieceFile.Write(Open, pieces));
            Assert.Contains("\"变成\": { \"目标完成后\": \"离场\" }", PieceFile.Write(Mailbox, pieces));
            foreach (var piece in new[] { Open, Shut, Mailbox }) Assert.Empty(board.ErrorsOf(piece));
            Assert.Contains("要写「不变」「离场」，或者变成哪种棋子", PieceFile.Check(PieceFile.Write(Mailbox, pieces).Replace("离场", "没有"), "mailbox", pieces)[0]);
            Assert.Contains("至少要选一个", Assert.Single(PieceFile.Check(PieceFile.Write(Mailbox, pieces).Replace("离场", "不变"), "mailbox", pieces)));
        }

        [Fact]
        public void Mistakes_are_told()
        {
            var board = Boxes();
            string One(params ComponentValue[] components) => Assert.Single(board.ErrorsOf(GroupBoard.Piece("odd", "怪", components)));
            Assert.Contains("不能选它自己", Assert.Single(board.ErrorsOf(GroupBoard.Piece("acorn-box", "金橡子盒", C(new Becomes { EachTurn = Fate.Turns(Added(0)) })))));
            foreach (string id in new[] { "snow", "block" }) Assert.Contains("要和它在同一层、占一样大", One(C(new Becomes { GoalDone = Fate.Turns(PieceRef.To(TestBoard.IndexOf(id))) })));
            Assert.Contains("就需要「产出」", One(C(new Becomes { Spent = Fate.Leaves })));

            // 长条的，朝左、朝右会横过来：一种转一种不转，变了以后就占得不一样了。
            PieceDef Long(string id, params ComponentValue[] components) => new PieceDef(id, id, new Blueprint(components), width: 1, height: 2);
            board.Add('|', Long("post")).Add('^', Long("arrow", C(new PieceDirection())));
            Assert.Contains("两种就要都有或都没有「方向-四向」", Assert.Single(board.ErrorsOf(Long("odd", C(new Becomes { EachTurn = Fate.Turns(board.Ref("arrow")) })))));
            Assert.Empty(board.ErrorsOf(Long("odd", C(new Becomes { EachTurn = Fate.Turns(board.Ref("post")) }))));
            Assert.Empty(board.ErrorsOf(Long("odd", C(new PieceDirection()), C(new Becomes { EachTurn = Fate.Turns(board.Ref("arrow")) }))));
        }
    }
}
