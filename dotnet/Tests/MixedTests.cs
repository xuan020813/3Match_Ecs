using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>几种玩法用在同一颗棋子上，或者碰到一起。各自的规矩在各自的测试里。</summary>
    public class MixedTests
    {
        static ComponentValue C<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);
        static PieceRef Ref(string id) => PieceRef.To(TestBoard.IndexOf(id));
        static Opening Holds(string id, params Opening[] inner) => new Opening(GameComponents.All.Get<Container>().Openings.Single(), Ref(id), inner);

        readonly BoardRunner runner = new BoardRunner();

        static readonly PieceDef Box = GroupBoard.Piece("box", "一起碎的箱子", GroupBoard.Health(1), GroupBoard.Numbered,
            C(new ClearTogether { When = ClearWhen.OneGone }), C(new Container { Allowed = PieceSet.Of(new[] { Ref("bomb") }) }));

        /// <summary>同组带走的壳，里面的露出来：同一次爆炸后面才扫到那一格，也不打它；下一次才打得到。</summary>
        [Fact]
        public void What_comes_out_of_a_shell_taken_along_is_safe_from_the_same_blast()
        {
            var board = new GroupBoard().Add('a', Box, 1).Add('b', Box, 1, Holds("bomb"));
            var state = runner.NewGame(board.Config(new[] { "-ab", "SSS" }), 1);
            var result = runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(new[] { "..*", "SSS" }, TestBoard.Draw(state));
            Assert.Equal(new[] { 0, 1 }, result.Events.Where(e => e.Kind == EventKind.Damaged).Select(e => e.To));
            Assert.Equal(Reject.None, runner.Step(state, PlayerInput.Click(2)).Reject);
        }

        /// <summary>护盾被打掉的那一下只算一下；连着的第二次攻击照常打。</summary>
        [Fact]
        public void What_was_enough_for_one_attack_is_forgotten_by_the_next()
        {
            var cupboard = new PieceDef("cupboard", "柜子", new Blueprint(C(new Health { Max = 5, Takes = DamageKinds.Explosion }), C<HitPerCell>(), C(new Shield { Count = 1, Takes = DamageKinds.Explosion })), width: 2, height: 2);
            var board = new GroupBoard().Add('Q', cupboard);
            var state = runner.NewGame(board.Config(new[] { "-Q.", "S..", "SS|" }), 1);
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(4, TestBoard.HealthAt(state, 1, 0));
            runner.Hit(state, 1, DamageKinds.Explosion, 1);
            Assert.Equal(3, TestBoard.HealthAt(state, 1, 0));
        }
    }
}
