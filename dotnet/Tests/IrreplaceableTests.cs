using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>「颜色」勾了「不会被换掉」：不会被转换，也不会被顶替，别的都和普通棋子一样。</summary>
    public class IrreplaceableTests
    {
        readonly BoardRunner runner = new BoardRunner();

        /// <summary>只有红的，在盘面里写成 <c>?</c>，画出来是 R。</summary>
        static PieceDef Feather(DamageKinds takes = DamageKinds.Match | DamageKinds.Explosion, int health = 1)
        {
            var set = GameComponents.All;
            return new PieceDef("feather", "羽毛", new Blueprint(
                set.Value(new PieceColor { Options = Colors.Red, Matchable = YesNo.Yes, Irreplaceable = YesNo.Yes }), set.Value(new Health { Max = health, Takes = takes }),
                set.Value<Swappable>(), set.Value<Fallable>()));
        }

        GameState Open(string[] main, string[] cover = null, string[] ground = null, PieceDef feather = null)
            => runner.NewGame(TestBoard.Config(main, cover, rules: TestBoard.BallRules, custom: feather ?? Feather(), ground: ground), 1);

        /// <summary>同色的水果变了，它没有变，照样挨一下匹配伤害；旁边的箱子没有溅射。</summary>
        [Fact]
        public void The_ball_hits_it_instead_of_turning_it()
        {
            var state = Open(new[] { "@dSSS", "SSSRS", "S?xSS" });
            int feather = state.Board.Top(11).Id;
            runner.Step(state, PlayerInput.Swap(0, 1));
            var hit = state.Events.Single(e => e.Kind == EventKind.Damaged && e.Entity.Id == feather);
            Assert.Equal((0, DamageKinds.Match), (hit.Value, hit.Damage));
            Assert.Single(state.Events, e => e.Kind == EventKind.Died && e.Entity.Id == feather);
            Assert.DoesNotContain(state.Events, e => e.Kind == EventKind.Spawned && e.To == 11);
            Assert.Contains(state.Events, e => e.Kind == EventKind.Spawned && e.To == 8);
            // 箱子只挨飞过来的，没有挨溅射。
            Assert.DoesNotContain(state.Events, e => e.Kind == EventKind.Damaged && e.Damage == DamageKinds.Splash);
        }

        /// <summary>没有打掉的留在原地，还是它自己。</summary>
        [Fact]
        public void It_stays_itself_when_the_hit_does_not_clear_it()
        {
            var state = Open(new[] { "@dSS", "SSS?" }, feather: Feather(DamageKinds.Match, 9));
            var feather = state.Board.Top(7);
            runner.Step(state, PlayerInput.Swap(0, 1));
            Assert.Equal(feather, state.Board.Top(7));
            Assert.Equal(8, TestBoard.HealthAt(state, 3, 1));
        }

        /// <summary>照常挨打，地面也就照常跟着挨打；换掉了的那几格还是碰不到。换出来的都飞去打箱子。</summary>
        [Fact]
        public void The_ground_below_it_is_reached()
        {
            var state = Open(new[] { "@dSx", "?SSR" }, ground: new[] { "ssss", "ssss" }, feather: Feather(DamageKinds.Match));
            runner.Step(state, PlayerInput.Swap(0, 1));
            Assert.Equal(new[] { 2, 2, 2, 2, 1, 2, 2, 2 }, Enumerable.Range(0, 8).Select(cell => TestBoard.GroundAt(state, cell)));
        }

        /// <summary>盖着东西的，照旧由上面的挨这一下。</summary>
        [Fact]
        public void A_cover_takes_the_hit_for_it()
        {
            var state = Open(new[] { "@dSS", "?SSS" }, new[] { "....", "i..." }, new[] { "....", "s..." });
            runner.Step(state, PlayerInput.Swap(0, 1));
            Assert.Equal((2, "R"), (TestBoard.GroundAt(state, 4), TestBoard.Draw(state)[1].Substring(0, 1)));
        }

        /// <summary>不转换的彩球照样选它、清它；它也照样连成形状。</summary>
        [Fact]
        public void It_matches_and_is_cleared_like_any_other()
        {
            var state = Open(new[] { "@?SS", "SSSR" });
            runner.Step(state, PlayerInput.Swap(0, 1));
            Assert.Equal(new[] { "..SS", "SSS." }, TestBoard.Draw(state));

            state = Open(new[] { "?RYS", "SSRS" });
            runner.Step(state, PlayerInput.Swap(2, 6));
            Assert.Equal(new[] { "...S", "SSYS" }, TestBoard.Draw(state));
        }

        [Fact]
        public void It_cannot_be_replaced()
        {
            var state = Open(new[] { "?R" });
            Assert.Equal(new[] { false, true }, new[] { 0, 1 }.Select(cell => BoardActions.CanBeReplaced(state, cell)));
        }

        /// <summary>自己要变成别的，不受影响。</summary>
        [Fact]
        public void It_can_still_turn_into_something_else_by_itself()
        {
            var state = Open(new[] { "?S" });
            BoardActions.Turn(state, state.Board.Top(0), 0);
            Assert.Equal((0, "RS"), (state.World.Get<Unit>(state.Board.Top(0)).Piece, TestBoard.Draw(state)[0]));
        }

        /// <summary>没有勾就不写出来，旧的文件不变。</summary>
        [Fact]
        public void The_option_is_written_only_when_used()
        {
            Assert.Contains("\"颜色\": { \"哪几种\": [\"红\"], \"可匹配\": true, \"不会被换掉\": true }", PieceFile.Write(Feather()));
            Assert.DoesNotContain("不会被换掉", PieceFile.Write(TestBoard.Fruit));
            Assert.Empty(PieceFile.Check(PieceFile.Write(Feather()), "feather"));
        }
    }
}
