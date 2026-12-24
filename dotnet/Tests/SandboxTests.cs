using System.Linq;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    public class SandboxTests
    {
        const int Fruit = 0;
        static readonly int Stone = TestBoard.IndexOf("stone"), Bomb = TestBoard.IndexOf("bomb"), Block = TestBoard.IndexOf("block");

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

        /// <summary>一次 1 点，只打这一格最上层；不吃的打不动。对它来说是别人打过来的，死了照样爆炸。</summary>
        [Fact]
        public void One_hit_takes_one_health_from_a_piece_that_takes_it()
        {
            var sandbox = Board("RxS", "SSS");
            Assert.False(sandbox.Hit(1, DamageKinds.Match));
            Assert.False(sandbox.Hit(2, DamageKinds.Explosion));   // 石头没有血量
            Assert.Equal(9, TestBoard.HealthAt(sandbox.State, 1, 0));
            Assert.True(sandbox.Hit(1, DamageKinds.Splash));
            Assert.True(sandbox.Hit(1, DamageKinds.Explosion));
            Assert.Equal(7, TestBoard.HealthAt(sandbox.State, 1, 0));

            Assert.False(sandbox.Hit(0, DamageKinds.Splash));
            Assert.True(sandbox.Hit(0, DamageKinds.Match));
            Assert.Equal(new[] { ".xS", "SSS" }, TestBoard.Draw(sandbox.State));
            Assert.Equal(7, TestBoard.HealthAt(sandbox.State, 1, 0));   // 旁边的箱子没有挨溅射
            Assert.False(sandbox.Hit(0, DamageKinds.Match));   // 空格

            sandbox = Board("RYG", "B*P", "RYG");
            Assert.True(sandbox.Hit(4, DamageKinds.Explosion));
            Assert.Equal(0, sandbox.State.World.Count);
        }

        [Fact]
        public void Painting_waits_for_the_next_move_to_match()
        {
            var sandbox = Board("...G", "RRBY");
            sandbox.Change(6, Colors.Red);
            Assert.Equal(new[] { "...G", "RRRY" }, TestBoard.Draw(sandbox.State));
            sandbox.Destroy(7);
            Assert.Equal(new[] { "....", "...G" }, TestBoard.Draw(sandbox.State));
        }

        [Fact]
        public void Only_what_a_piece_can_be_is_changed()
        {
            var sandbox = Board("R-*");
            sandbox.Change(1, Axes.Vertical);
            sandbox.Change(1, Colors.Red);
            sandbox.Change(0, Axes.Vertical);
            sandbox.Change(2, new Traits(Colors.Red, Axes.Vertical));
            Assert.Equal(new[] { "R|*" }, TestBoard.Draw(sandbox.State));
        }
    }
}
