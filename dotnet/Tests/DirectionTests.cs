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
