using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>三种伤害各打到谁：匹配、溅射、爆炸。棋子只会因为挨了自己吃的伤害而消除。</summary>
    public class DamageTests
    {
        readonly BoardRunner runner = new BoardRunner();

        GameState Open(string[] main, string[] cover = null) => runner.NewGame(TestBoard.Config(main, cover), 1);

        [Fact]
        public void A_match_hits_the_boxes_beside_it_once()
        {
            // 中间的箱子挨着两格，左下的只在斜角上。
            var state = Open(new[] { "SRRR", "xSxS", "...." });
            Assert.Equal(new[] { "S...", "xSxS", "...." }, TestBoard.Draw(state));
            Assert.Equal((9, 8), (TestBoard.HealthAt(state, 0, 1), TestBoard.HealthAt(state, 2, 1)));

            var corner = Open(new[] { "RRR", "RxS", "RSS" });
            Assert.Equal(8, TestBoard.HealthAt(corner, 1, 1));   // 挨着同一组的两格，只算一次
        }

        [Fact]
        public void Two_matches_beside_one_box_hit_it_twice()
        {
            var state = Open(new[] { "RRR", "SxS", "GGG" });
            Assert.Equal(7, TestBoard.HealthAt(state, 1, 1));
        }

        /// <summary>参与匹配的格子受「匹配」：没有盖着东西时水果挨打，被冰盖着时冰挨打。</summary>
        [Fact]
        public void A_match_hits_the_top_piece_of_each_of_its_cells()
        {
            Assert.Equal(new[] { "..." }, TestBoard.Draw(Open(new[] { "RRR" })));

            var iced = Open(new[] { "RRR" }, new[] { ".i." });
            Assert.Equal(new[] { ".R." }, TestBoard.Draw(iced));
            Assert.Equal(1, TestBoard.HealthAt(iced, 1, 0));   // 冰从 2 点扣到 1 点
        }

        /// <summary>整件事只有一次攻击：先打参与的三格，再打溅射，挨了打、血到 0 才消除。</summary>
        [Fact]
        public void A_match_is_one_attack_and_pieces_go_because_they_were_hit()
        {
            var state = Open(new[] { "RRGR", "SSSS" });
            var events = runner.Step(state, PlayerInput.Swap(2, 3)).Events.Where(e => e.Kind != EventKind.Swapped).ToArray();
            Assert.Equal(new[]
            {
                (EventKind.Attacked, 0),
                (EventKind.Damaged, 0), (EventKind.Died, 0), (EventKind.Damaged, 1), (EventKind.Died, 1), (EventKind.Damaged, 2), (EventKind.Died, 2),
            }, events.Select(e => (e.Kind, e.To)));

            state = Open(new[] { "RRGR", "SxSS" });
            events = runner.Step(state, PlayerInput.Swap(2, 3)).Events.ToArray();
            Assert.Single(events, e => e.Kind == EventKind.Attacked);
            Assert.Equal((5, 8), (events.Last().To, events.Last().Value));
        }

        /// <summary>可匹配却不吃「匹配」：打不动，所以不参与，也不会没完没了。内容文件里这样写会报错。</summary>
        [Fact]
        public void A_matchable_piece_that_cannot_be_hurt_by_a_match_stays_out_of_it()
        {
            var stubborn = new PieceDef("stubborn", "打不动", new Blueprint(
                GameComponents.All.Value(new Health { Max = 1, Takes = DamageKinds.Explosion }),
                GameComponents.All.Value(new PieceColor { Options = Colors.Red, Matchable = YesNo.Yes })));
            var state = runner.NewGame(new GameConfig(new[] { stubborn }, TestBoard.Rules, new LevelDef
            {
                Id = "test", Width = 3, Height = 1, Moves = 1, Colors = Colors.Red, Exists = new[] { true, true, true },
                Placements = new[] { new Placement(0, 0), new Placement(0, 1), new Placement(0, 2) },
            }), 1);
            Assert.Equal(3, state.World.Count);
        }

        /// <summary>参与匹配才受「匹配」，光是挨着的水果和冰不吃溅射，就没事，同色也一样。</summary>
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
            Assert.Equal(9, TestBoard.HealthAt(Open(new[] { "RRR", "SqS" }), 1, 1));
            Assert.Equal(8, TestBoard.HealthAt(Open(new[] { "GGG", "SqS" }), 1, 1));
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

        /// <summary>盖在上面的不吃「匹配」，下面的水果就不参与匹配；罩子被旁边的溅射打开后才参与。</summary>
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
