using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>「方向-四向」和「编号」：自己没有效果，只要记得对，事件里带得出来。</summary>
    public class DirectionTests
    {
        static readonly ComponentSet C = GameComponents.All;
        static readonly PieceDef Log = new PieceDef("log", "滚木", new Blueprint(C.Value<PieceGroup>(), C.Value<PieceDirection>()));
        static readonly PieceDef Plain = new PieceDef("log", "滚木", new Blueprint());
        static readonly int LogAt = TestBoard.Pieces.Count;

        static GameState Open(PieceDef log, params Opening[] openings)
        {
            var config = TestBoard.Config(new[] { "?S." }, custom: log);
            config.Level.Placements = config.Level.Placements.Select(p => p.Piece == LogAt ? new Placement(p.Piece, p.Cell, openings) : p).ToArray();
            return new BoardRunner().NewGame(config, 1);
        }

        static Traits At(GameState state, int cell) => Traits.Of(state.World, state.Board.Top(cell));

        [Fact]
        public void It_faces_up_and_belongs_to_no_group_unless_the_level_says_so()
        {
            var state = Open(Log);
            Assert.Equal((Directions.Up, 0), (At(state, 0).Direction, state.World.Get<PieceGroup>(state.Board.Top(0)).Number));
            Assert.Equal(Directions.None, At(state, 1).Direction);   // 石头不分

            state = Open(Log, TestBoard.Opening<PieceDirection>((int)Directions.Right), TestBoard.Opening<PieceGroup>(12));
            Assert.Equal((Directions.Right, 12), (At(state, 0).Direction, state.World.Get<PieceGroup>(state.Board.Top(0)).Number));
        }

        /// <summary>朝上是写死的，不抽随机数。</summary>
        [Fact]
        public void It_never_draws_a_random_number() => Assert.Equal(Open(Plain).Rng.State, Open(Log).Rng.State);

        [Fact]
        public void The_event_tells_which_way_it_faces()
        {
            var sandbox = new Sandbox(TestBoard.Config(new[] { "S..." }, custom: Log));
            Directions Placed(int cell, Traits traits) => sandbox.Place(LogAt, cell, traits).Single(e => e.Kind == EventKind.Spawned).Traits.Direction;
            Assert.Equal((Directions.Up, Directions.Down), (Placed(1, default), Placed(2, Directions.Down)));

            sandbox.Change(1, Directions.Left);
            sandbox.Change(0, Directions.Left);   // 石头没有方向，不理
            Assert.Equal((Directions.Left, Directions.None), (At(sandbox.State, 1).Direction, At(sandbox.State, 0).Direction));
        }

        // ---- 占的格子 ----

        static readonly PieceDef Tall = new PieceDef("tall", "长的", new Blueprint(C.Value<PieceDirection>()), width: 1, height: 2);
        static readonly PieceDef Post = new PieceDef("post", "柱子", new Blueprint(), width: 1, height: 2);
        static (int Width, int Height) SizeAt(GameState state, int cell) { var unit = state.World.Get<Unit>(state.Board.Top(cell)); return (unit.Width, unit.Height); }

        [Fact]
        public void Its_cells_turn_with_it()
        {
            Assert.Equal(new[] { (1, 2), (1, 2), (1, 2), (2, 1), (2, 1) }, new[] { Directions.None, Directions.Up, Directions.Down, Directions.Left, Directions.Right }.Select(Tall.SizeFacing));

            var sandbox = new Sandbox(TestBoard.Config(new[] { "...", "...", "..S" }, custom: Tall));
            Assert.Equal((true, false), (sandbox.Fits(LogAt, 6, Directions.Left), sandbox.Fits(LogAt, 6)));   // 横着放得下，竖着出界
            Assert.Equal((false, true), (sandbox.Fits(LogAt, 2, Directions.Right), sandbox.Fits(LogAt, 2)));
            sandbox.Place(LogAt, 3, Directions.Right);
            Assert.Equal((2, 1), SizeAt(sandbox.State, 4));
            Assert.Equal(sandbox.State.Board.Top(3), sandbox.State.Board.Top(4));
            Assert.True(sandbox.State.Board.Top(6).IsNone);
        }

        /// <summary>左上角那一格不动。转过去的地方出界、有棋子，就不转，什么也不变。</summary>
        [Fact]
        public void It_only_turns_where_there_is_room()
        {
            var sandbox = new Sandbox(TestBoard.Config(new[] { "...", "..S", "..." }, custom: Tall));
            sandbox.Place(LogAt, 0, default);
            var it = sandbox.State.Board.Top(0);
            Assert.True(sandbox.Change(0, Directions.Right));
            Assert.Equal((it, true, (2, 1)), (sandbox.State.Board.Top(1), sandbox.State.Board.Top(3).IsNone, SizeAt(sandbox.State, 0)));
            Assert.True(sandbox.Change(1, Directions.Down));
            Assert.Equal((it, true, (1, 2)), (sandbox.State.Board.Top(3), sandbox.State.Board.Top(1).IsNone, SizeAt(sandbox.State, 0)));

            sandbox.Place(LogAt, 4, default);
            Assert.False(sandbox.Change(4, Directions.Left));   // 右边是石头
            Assert.Equal((Directions.Up, (1, 2)), (At(sandbox.State, 4).Direction, SizeAt(sandbox.State, 7)));
        }

        /// <summary>柱子没有朝向，一直竖着，所以不会横过来。</summary>
        [Fact]
        public void Without_a_facing_the_cells_never_turn()
        {
            var sandbox = new Sandbox(TestBoard.Config(new[] { "..", ".." }, custom: Post));
            sandbox.Place(LogAt, 0, default);
            Assert.False(sandbox.Change(0, Directions.Right));
            Assert.Equal((1, 2), SizeAt(sandbox.State, 2));
        }

        [Fact]
        public void Only_a_piece_with_directions_keeps_one()
        {
            Traits left = Directions.Left;
            Assert.Equal((true, false), (left.Suits(Log), left.Suits(Plain)));
            Assert.Equal((Directions.Left, Directions.None), (left.For(Log).Direction, left.For(Plain).Direction));
            Assert.True(new Traits().Suits(Plain));
            Assert.Equal("RedLeft", new Traits(Colors.Red, direction: Directions.Left).ToString());
        }
    }
}
