using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>「回血」：没有挨打的那一回合结束时，恢复 1 点。</summary>
    public class RegenTests
    {
        const DamageKinds Beside = DamageKinds.Splash | DamageKinds.Explosion;

        static ComponentValue C<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);

        /// <summary>灯笼：两点血，剩一点就是点亮。能换，会掉。</summary>
        static readonly PieceDef Lantern = new PieceDef("lantern", "灯笼", new Blueprint(C(new Health { Max = 2, Takes = Beside }), C<Regen>(), C<Swappable>(), C<Fallable>()));
        /// <summary>仓鼠箱。</summary>
        static readonly PieceDef HamsterBox = new PieceDef("hamster-box", "仓鼠箱", new Blueprint(C(new Health { Max = 4, Takes = Beside }), C<Regen>()), width: 2, height: 2);

        /// <summary>回合结束时，再打一下这一格。</summary>
        sealed class Late : IOnTurnEnd
        {
            public int Cell = -1;
            void IOnTurnEnd.OnTurnEnd(GameState state)
            {
                if (Cell >= 0) state.Attacks.Enqueue(new Attack(Entity.None, DamageKinds.Explosion, 1, Cell), stackalloc int[] { Cell });
                Cell = -1;
            }
        }

        readonly Late late = new Late();
        readonly BoardRunner runner;
        public RegenTests() { runner = new BoardRunner(GameSystems.Reactions.Append(late).ToArray()); }

        GameState Open(PieceDef piece, params string[] main) => runner.NewGame(TestBoard.Config(main, custom: piece), 1);

        /// <summary>依次点这几格，每次点完它剩几点血；没了就是 0。</summary>
        int[] Click(GameState state, Entity entity, params int[] cells) => cells.Select(cell =>
        {
            Assert.Equal(Reject.None, runner.Step(state, PlayerInput.Click(cell)).Reject);
            return state.World.IsAlive(entity) ? state.World.Get<Health>(entity).Current : 0;
        }).ToArray();

        // 稳炸弹炸 3×3，互相炸不到。挨着的那几个打得到它，远的只是用来走一步。

        /// <summary>点亮的那一回合不熄，下一回合没有打它才熄。连着两回合打到，就收走了。</summary>
        [Fact]
        public void A_lit_lantern_goes_out_unless_it_is_hit_in_the_next_turn()
        {
            var state = Open(Lantern, "?SSSn", "nSSSn", "SSSSS");
            var lantern = state.Board.Top(0);
            Assert.Equal(new[] { 1 }, Click(state, lantern, 5));
            Assert.DoesNotContain(state.Events, e => e.Kind == EventKind.Healed);
            Assert.Equal(new[] { 2 }, Click(state, lantern, 4));
            Assert.Equal((EventKind.Healed, lantern, 2), (state.Events.Last().Kind, state.Events.Last().Entity, state.Events.Last().Value));   // 全停下来以后才回
            Assert.Equal(new[] { 2 }, Click(state, lantern, 9));   // 不超过最大值
            Assert.DoesNotContain(state.Events, e => e.Kind == EventKind.Healed);

            state = Open(Lantern, "?SSSn", "nnSSn", "SSSSS");
            Assert.Equal(new[] { 1, 0 }, Click(state, state.Board.Top(0), 5, 6));
        }

        /// <summary>同一回合里被两次攻击打到，点亮了接着就收走。</summary>
        [Fact]
        public void Two_attacks_in_one_turn_light_it_and_collect_it()
        {
            var state = Open(Lantern, "?S*", "SS*");
            Assert.Equal(new[] { 0 }, Click(state, state.Board.Top(0), 2));
        }

        [Fact]
        public void A_hamster_box_heals_in_each_turn_it_is_left_alone()
        {
            var state = Open(HamsterBox, "?.SnSS", "..SSSS", "nnSSSS", "SSSSnS", "nSnSSS");
            var box = state.Board.Top(0);
            Assert.Equal(new[] { 3, 2 }, Click(state, box, 12, 13));   // 每回合都打到就不回；盖住两格也只扣一点
            Assert.Equal(new[] { 3, 4, 4 }, Click(state, box, 22, 24, 26));
        }

        /// <summary>没有成立的操作不算一回合。</summary>
        [Fact]
        public void An_action_that_does_nothing_is_not_a_turn()
        {
            var state = runner.NewGame(TestBoard.Config(new[] { "?.SS", "..SS" }, custom: HamsterBox).Set(TestBoard.Opening<Health>(1)), 1);
            Assert.NotEqual(Reject.None, runner.Step(state, PlayerInput.Click(2)).Reject);
            Assert.Equal(1, TestBoard.HealthAt(state, 0, 0));
        }

        /// <summary>开局时挨的打不算第一回合的。</summary>
        [Fact]
        public void What_hits_it_during_the_opening_does_not_count()
        {
            var state = Open(HamsterBox, "?.RSSn", "..RSSS", "SSRSSS");
            Assert.Equal(3, TestBoard.HealthAt(state, 0, 0));
            Assert.Equal(new[] { 4 }, Click(state, state.Board.Top(0), 5));
        }

        /// <summary>回合结束时引起的攻击打到它，也算这一回合的，不会拖到下一回合。</summary>
        [Fact]
        public void A_hit_after_the_turn_end_belongs_to_that_turn()
        {
            var state = Open(HamsterBox, "?.SSn", "..SSS", "SSSSn");
            var box = state.Board.Top(0);
            late.Cell = 0;
            Assert.Equal(new[] { 3, 4 }, Click(state, box, 4, 14));
        }
    }
}
