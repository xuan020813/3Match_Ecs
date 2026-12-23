using System.Linq;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    public class SandboxTests
    {
        const int Fruit = 0;
        static readonly int Stone = IndexOf("stone"), Bomb = IndexOf("bomb"), Block = IndexOf("block");

        static int IndexOf(string id) => TestBoard.Pieces.Select((piece, i) => (piece, i)).First(p => p.piece.Id == id).i;
        static Sandbox Board(params string[] rows) => new Sandbox(TestBoard.Config(rows));

        [Fact]
        public void A_placed_piece_falls_until_something_holds_it()
        {
            var sandbox = Board("...", "...", ".R.");
            var events = sandbox.Place(Fruit, 1, Colors.Blue);
            Assert.Equal(new[] { EventKind.Spawned, EventKind.Fell }, events.Select(e => e.Kind));
            Assert.Equal(new[] { "...", ".B.", ".R." }, TestBoard.Draw(sandbox.State));
        }

        [Fact]
        public void Placing_the_third_in_a_line_clears_it()
        {
            var sandbox = Board("...", "RR.");
            var events = sandbox.Place(Fruit, 2, Colors.Red);
            Assert.Equal(3, events.Count(e => e.Kind == EventKind.Died));
            Assert.Equal(0, sandbox.State.World.Count);
        }

        [Fact]
        public void A_piece_only_fits_on_empty_cells_inside_the_board()
        {
            var sandbox = Board("...", "R..");
            Assert.True(sandbox.Fits(Fruit, 0));
            Assert.False(sandbox.Fits(Fruit, 3));
            Assert.False(sandbox.Fits(Fruit, -1));
            Assert.True(sandbox.Fits(Block, 1));
            Assert.False(sandbox.Fits(Block, 0));   // 左下角有水果
            Assert.False(sandbox.Fits(Block, 2));   // 右边出界
        }

        [Fact]
        public void Destroying_kills_through_any_health_and_lets_the_piece_above_fall()
        {
            var sandbox = Board("B..", "o..", "...");
            var result = sandbox.Destroy(3);
            Assert.True(result.Legal);
            Assert.Equal(1, result.Events.Count(e => e.Kind == EventKind.Died));
            Assert.Equal(new[] { "...", "...", "B.." }, TestBoard.Draw(sandbox.State));
        }

        [Fact]
        public void Destroying_a_bomb_sets_off_the_bomb_itself()
        {
            var sandbox = Board("RYG", "B*P", "RYG");
            Assert.Equal(Bomb, sandbox.State.World.Get<Unit>(sandbox.State.Board.Top(4)).Piece);
            sandbox.Destroy(4);
            Assert.Equal(0, sandbox.State.World.Count);
        }

        [Fact]
        public void A_piece_without_health_or_an_empty_cell_cannot_be_destroyed()
        {
            var sandbox = Board("S.");
            Assert.Equal(Stone, sandbox.State.World.Get<Unit>(sandbox.State.Board.Top(0)).Piece);
            Assert.Equal(Reject.NotClickable, sandbox.Destroy(0).Reject);
            Assert.Equal(Reject.NotClickable, sandbox.Destroy(1).Reject);
            Assert.Equal(1, sandbox.State.World.Count);
        }

        [Fact]
        public void Painting_waits_for_the_next_move_to_match()
        {
            var sandbox = Board("...G", "RRBY");
            sandbox.Paint(6, Colors.Red);
            Assert.Equal(new[] { "...G", "RRRY" }, TestBoard.Draw(sandbox.State));
            sandbox.Destroy(7);
            Assert.Equal(new[] { "....", "...G" }, TestBoard.Draw(sandbox.State));
        }
    }
}
