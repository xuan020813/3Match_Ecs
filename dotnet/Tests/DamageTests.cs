using System.Linq;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>匹配时自己扣血，以及三种伤害各打到谁：匹配、邻格匹配、爆炸。</summary>
    public class DamageTests
    {
        readonly BoardRunner runner = new BoardRunner();

        GameState Open(string[] main, string[] cover = null) => runner.NewGame(TestBoard.Config(main, cover), 1);

        [Fact]
        public void A_match_hits_the_boxes_beside_it_once()
        {
            // 中间的箱子挨着两格，左下的只在斜角上。
            var state = Open(new[] { ".RRR", "x.x.", "...." });
            Assert.Equal(new[] { "....", "x.x.", "...." }, TestBoard.Draw(state));
            Assert.Equal((9, 8), (TestBoard.HealthAt(state, 0, 1), TestBoard.HealthAt(state, 2, 1)));

            var corner = Open(new[] { "RRR", "Rx.", "R.." });
            Assert.Equal(8, TestBoard.HealthAt(corner, 1, 1));   // 挨着同一组的两格，只算一次
        }

        [Fact]
        public void Two_matches_beside_one_box_hit_it_twice()
        {
            var state = Open(new[] { "RRR", ".x.", "GGG" });
            Assert.Equal(7, TestBoard.HealthAt(state, 1, 1));
        }

        /// <summary>水果只吃爆炸，匹配时照样扣自己的血；被冰盖着时，挨打的是冰，水果不扣。</summary>
        [Fact]
        public void A_matched_piece_hurts_itself_unless_something_covers_it()
        {
            Assert.True(TestBoard.Fruit.Components.TryGet(out Health health));
            Assert.Equal(DamageKinds.Explosion, health.Takes);
            Assert.Equal(new[] { "..." }, TestBoard.Draw(Open(new[] { "RRR" })));

            var iced = Open(new[] { "RRR" }, new[] { ".i." });
            Assert.Equal(new[] { ".R." }, TestBoard.Draw(iced));
            Assert.Equal(1, TestBoard.HealthAt(iced, 1, 0));   // 冰从 2 点扣到 1 点
        }

        /// <summary>参与匹配才会受伤，光是挨着的水果和冰没事，同色也一样。</summary>
        [Fact]
        public void Pieces_beside_a_match_are_safe_unless_they_take_it()
        {
            var state = Open(new[] { "RRR", "RGB" }, new[] { "...", ".i." });
            Assert.Equal(new[] { "...", "RGB" }, TestBoard.Draw(state));
            Assert.Equal(2, TestBoard.HealthAt(state, 1, 1));
        }

        [Fact]
        public void A_coloured_box_only_opens_to_its_own_colour()
        {
            Assert.Equal(9, TestBoard.HealthAt(Open(new[] { "RRR", ".q." }), 1, 1));
            Assert.Equal(8, TestBoard.HealthAt(Open(new[] { "GGG", ".q." }), 1, 1));
        }

        [Fact]
        public void An_explosion_ignores_colour_and_has_no_neighbours()
        {
            var state = Open(new[] { "*..q.x" });
            Assert.True(runner.Step(state, PlayerInput.Click(0)).Legal);
            Assert.Equal((9, 9), (TestBoard.HealthAt(state, 3, 0), TestBoard.HealthAt(state, 5, 0)));   // 5×5 只到第 2 格

            state = Open(new[] { "*.qx" });
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal((8, 9), (TestBoard.HealthAt(state, 2, 0), TestBoard.HealthAt(state, 3, 0)));
        }

        /// <summary>盖在上面的不吃「匹配」，下面的水果就不参与匹配；罩子被旁边的匹配打开后才参与。</summary>
        [Fact]
        public void Fruit_under_a_lid_joins_in_only_after_the_lid_is_gone()
        {
            var closed = Open(new[] { "RRR" }, new[] { ".b." });
            Assert.Equal(new[] { "RRR" }, TestBoard.Draw(closed));
            Assert.Equal(new[] { "RRR" }, TestBoard.Draw(Open(new[] { "RRR" }, new[] { "bbb" })));

            var opened = Open(new[] { "GGG", "RRR", "SSS" }, new[] { "...", "bbb", "..." });
            Assert.Equal(new[] { "...", "...", "SSS" }, TestBoard.Draw(opened));
        }
    }
}
