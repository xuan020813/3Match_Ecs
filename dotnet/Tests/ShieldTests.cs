using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>「护盾」：扣掉前几点血以前，只吃指定的伤害；打掉护盾的那一次攻击，对它只算一下。</summary>
    public class ShieldTests
    {
        const DamageKinds Beside = DamageKinds.Splash | DamageKinds.Explosion, Under = DamageKinds.Match | DamageKinds.Explosion;

        readonly BoardRunner runner = new BoardRunner();

        static ComponentValue C<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);
        static PieceDef Make(int health, DamageKinds takes, DamageKinds first, int size = 1, int count = 1, Layer layer = Layer.Main, params ComponentValue[] more)
            => new PieceDef("shielded", "带护盾的", new Blueprint(more.Append(C(new Health { Max = health, Takes = takes })).Append(C(new Shield { Count = count, Takes = first }))), layer, size, size);

        /// <summary>国际象棋：两类都吃，按格受伤，第一下只开柜门。</summary>
        static readonly PieceDef Chess = Make(11, Beside, Beside, 2, more: C<HitPerCell>());
        /// <summary>香水瓶箱：封口时只有爆炸打得开。</summary>
        static readonly PieceDef PerfumeBox = Make(7, Beside, DamageKinds.Explosion, 2);
        /// <summary>大理石：铺在地面层，满血时匹配伤不到。</summary>
        static readonly PieceDef Marble = Make(2, Under, DamageKinds.Explosion, layer: Layer.Ground);

        GameState Open(PieceDef piece, params string[] main) => runner.NewGame(TestBoard.Config(main, custom: piece), 1);
        GameState Open(PieceDef piece, int health, params string[] main) => runner.NewGame(TestBoard.Config(main, custom: piece).Set(TestBoard.Opening<Health>(health)), 1);

        /// <summary>点一下，它每挨一下以后剩几点血。</summary>
        int[] Click(GameState state, int cell, int target)
        {
            var entity = state.Board.Top(target);
            return runner.Step(state, PlayerInput.Click(cell)).Events.Where(e => e.Kind == EventKind.Damaged && e.Entity == entity).Select(e => e.Value).ToArray();
        }

        // ---- 打掉护盾的那一次，只算一下 ----

        [Fact]
        public void The_attack_that_breaks_it_counts_once_and_the_next_one_counts_every_cell()
        {
            Assert.Equal(new[] { 10 }, Click(Open(Chess, "?.*", "..S"), 2, 0));   // 盖住四格，只开了门
            Assert.Equal(new[] { 10, 9, 8, 7, 6 }, Click(Open(Chess, "?.*", "..*"), 2, 0));   // 第二个炸弹是另一次攻击
        }

        /// <summary>同一步里的两组匹配是两次攻击。</summary>
        [Fact]
        public void Each_group_of_a_match_is_an_attack_of_its_own()
        {
            Assert.Equal(10, TestBoard.HealthAt(Open(Chess, "?.R", "..R", "SSR"), 0, 0));
            Assert.Equal(8, TestBoard.HealthAt(Open(Chess, "R?.G", "R..G", "RSSG"), 1, 0));
        }

        /// <summary>开局就扣过血的，护盾早没了。</summary>
        [Fact]
        public void One_that_starts_hurt_has_no_shield_left() => Assert.Equal(new[] { 9, 8, 7, 6 }, Click(Open(Chess, 10, "?.*", "..S"), 2, 0));

        /// <summary>护盾有两点：第一格扣一点还在，第二格打掉，剩下两格作废。</summary>
        [Fact]
        public void A_thicker_shield_takes_cells_until_it_breaks()
            => Assert.Equal(new[] { 8, 7 }, Click(Open(Make(9, Beside, Beside, 2, count: 2, more: C<HitPerCell>()), "?.*", "..S"), 2, 0));

        // ---- 满血时，指定以外的打不动 ----

        /// <summary>武器架、板栗、香水瓶箱、炸药桶套装。</summary>
        [Theory]
        [InlineData(3, 1)]
        [InlineData(2, 1)]
        [InlineData(7, 2)]
        [InlineData(5, 2)]
        public void When_full_only_a_blast_hurts_it(int health, int size)
        {
            var sandbox = new Sandbox(TestBoard.Config(new[] { "?..", "...", "..." }, custom: Make(health, Beside, DamageKinds.Explosion, size)));
            Assert.False(sandbox.Hit(0, DamageKinds.Splash));
            Assert.True(sandbox.Hit(0, DamageKinds.Explosion));
            Assert.Equal(health - 1, TestBoard.HealthAt(sandbox.State, 0, 0));
            Assert.True(sandbox.Hit(0, DamageKinds.Splash));   // 打过一次，旁边的消除也伤得到
        }

        /// <summary>没有「按格受伤」的，挨着两格也好，盖住四格也好，一次攻击只扣一点。</summary>
        [Fact]
        public void A_match_beside_it_only_hurts_it_once_it_is_open()
        {
            Assert.Equal(7, TestBoard.HealthAt(Open(PerfumeBox, "?.R", "..R", "SSR"), 0, 0));
            Assert.Equal(5, TestBoard.HealthAt(Open(PerfumeBox, 6, "?.R", "..R", "SSR"), 0, 0));
            Assert.Equal(new[] { 6 }, Click(Open(PerfumeBox, "?.*", "..S"), 2, 0));
        }

        /// <summary>打不动它，也照样挡住铺在下面的。</summary>
        [Fact]
        public void A_blow_it_refuses_does_not_reach_what_is_below()
        {
            var sandbox = new Sandbox(TestBoard.Config(new[] { "?" }, ground: new[] { "s" }, custom: Make(3, Beside, DamageKinds.Splash)));
            Assert.False(sandbox.Hit(0, DamageKinds.Explosion));
            Assert.Equal((3, 2), (TestBoard.HealthAt(sandbox.State, 0, 0), TestBoard.GroundAt(sandbox.State, 0)));
        }

        /// <summary>板栗能换、会掉，护盾跟着它走。</summary>
        [Fact]
        public void One_that_falls_keeps_its_shield()
            => Assert.Equal(2, TestBoard.HealthAt(Open(Make(2, Beside, DamageKinds.Explosion, more: new[] { C<Swappable>(), C<Fallable>() }), "?SS", "RRR", "SSS"), 0, 1));

        // ---- 铺在地面的 ----

        [Fact]
        public void A_full_marble_is_not_hurt_by_what_matches_above_it()
        {
            GameState Lay(string[] main, params string[] ground) => runner.NewGame(TestBoard.Config(main, custom: Marble, ground: ground), 1);
            Assert.Equal(2, TestBoard.GroundAt(Lay(new[] { "RRR" }, "?.."), 0));

            var state = Lay(new[] { "@RSS", "SSSR" }, ".?..", "....");   // 彩球清色也不行
            runner.Step(state, PlayerInput.Swap(0, 1));
            Assert.Equal(".", TestBoard.Draw(state)[0].Substring(0, 1));
            Assert.Equal(2, TestBoard.GroundAt(state, 1));

            state = Lay(new[] { "R*SS" }, "?...");
            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(1, TestBoard.GroundAt(state, 0));

            state = runner.NewGame(TestBoard.Config(new[] { "RRR" }, custom: Marble, ground: new[] { "?.." }).Set(TestBoard.Opening<Health>(1)), 1);
            Assert.Equal(0, TestBoard.GroundAt(state, 0));   // 裂过的，匹配就打得掉
        }

        // ---- 和别的规则一起 ----

        [Fact]
        public void Healing_it_back_brings_the_shield_back()
        {
            var sandbox = new Sandbox(TestBoard.Config(new[] { "?" }, custom: Make(3, Beside, DamageKinds.Explosion)));
            sandbox.Hit(0, DamageKinds.Explosion);
            Assert.False(ShieldSystem.IsUp(sandbox.State.World, sandbox.State.Board.Top(0)));
            BoardActions.Heal(sandbox.State, sandbox.State.Board.Top(0), 1);
            Assert.True(ShieldSystem.IsUp(sandbox.State.World, sandbox.State.Board.Top(0)));
            Assert.False(sandbox.Hit(0, DamageKinds.Splash));
        }

        /// <summary>可匹配的，护盾不吃「匹配」时就不参与匹配，不会一直连着消不掉。</summary>
        [Fact]
        public void A_shield_against_matches_keeps_it_out_of_them()
        {
            var red = Make(2, Under, DamageKinds.Explosion, more: C(new PieceColor { Options = Colors.Red, Matchable = YesNo.Yes }));
            Assert.Equal(new[] { "RRR" }, TestBoard.Draw(Open(red, "?RR")));
            Assert.Equal(new[] { "..." }, TestBoard.Draw(Open(red, 1, "?RR")));
        }

        /// <summary>炸药桶套装：打空了才飞，一共三次。</summary>
        [Fact]
        public void A_barrel_set_flies_three_times_when_it_is_gone()
        {
            var fly = C(new Seek { Order = new SeekOrder(TestBoard.Usual), Count = 3, Kind = DamageKinds.Explosion, Area = new Area(AreaShape.Square, 3), Damage = 1 });
            var state = Open(Make(5, Beside, DamageKinds.Explosion, 2, more: fly), 1, "?.*SS", "..SSS", "SSSSS", "SSSSx");
            Click(state, 2, 0);
            Assert.Equal(3, state.Events.Count(e => e.Kind == EventKind.Flew));
        }

        // ---- 「扣血」的目标 ----

        /// <summary>打掉护盾的那几点不算：国际象棋满血 11，只算 10；挨打照样算。</summary>
        [Fact]
        public void What_the_shield_takes_is_not_counted_as_lost()
        {
            int chess = TestBoard.Pieces.Count;
            Sandbox Lay(params Goal[] goals)
            {
                var config = TestBoard.Config(new[] { "?.", ".." }, custom: Chess);
                config.Level.Goals = goals;
                return new Sandbox(config);
            }
            int[] Left(Sandbox sandbox) => sandbox.State.Goals.Select(goal => goal.Left).ToArray();

            var sandbox = Lay(new Goal(chess, CountKind.HealthLost, Goal.All), new Goal(chess, CountKind.HealthLost, 3), new Goal(chess, CountKind.Struck, 9));
            Assert.Equal(new[] { 10, 3, 9 }, Left(sandbox));
            Assert.True(sandbox.Hit(0, DamageKinds.Explosion));   // 只开了柜门
            Assert.Equal(new[] { 10, 3, 8 }, Left(sandbox));
            Assert.True(sandbox.Hit(0, DamageKinds.Explosion));
            Assert.Equal(new[] { 9, 2, 7 }, Left(sandbox));
            for (int i = 0; i < 9; i++) Assert.True(sandbox.Hit(0, DamageKinds.Explosion));
            Assert.Equal(new[] { 0, 0, 0 }, Left(sandbox));
        }

        // ---- 写错了 ----

        [Theory]
        [InlineData(1, DamageKinds.Match, "要都在「血量」的「吃哪类伤害」里")]
        [InlineData(3, DamageKinds.Explosion, "要比「血量」的「最大值」小")]
        public void Mistakes_are_explained(int count, DamageKinds first, string message)
            => Assert.Contains(message, Assert.Single(PieceFile.Check(PieceFile.Write(Make(3, Beside, first, count: count)), "shielded")));

        [Fact]
        public void It_needs_health_that_runs_out()
        {
            var endless = new PieceDef("shielded", "蜂巢", new Blueprint(C(new Health { Max = 2, Takes = Beside, KeepsHealth = YesNo.Yes }), C(new Shield { Count = 1, Takes = Beside })));
            Assert.Contains("护盾永远打不掉", Assert.Single(PieceFile.Check(PieceFile.Write(endless), "shielded")));
            Assert.Empty(PieceFile.Check(PieceFile.Write(Chess), "shielded"));
        }
    }
}
