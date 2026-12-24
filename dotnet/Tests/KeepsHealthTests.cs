using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>「血量」勾了「不扣血」：挨打照样算数，就是不扣血。</summary>
    public class KeepsHealthTests
    {
        static readonly PieceDef Hive = Make(DamageKinds.Splash | DamageKinds.Explosion);

        static PieceDef Make(DamageKinds takes, YesNo keeps = YesNo.Yes, params ComponentValue[] more)
            => new PieceDef("hive", "蜂巢", new Blueprint(more.Prepend(GameComponents.All.Value(new Health { Max = 2, Takes = takes, KeepsHealth = keeps }))));

        sealed class Counter : IOnHurt, IOnEmptied, IOnDied
        {
            public int Hurt, Emptied, Died;
            static bool Is(GameState state, Entity entity) => state.Config.Pieces[state.World.Get<Unit>(entity).Piece].Id == "hive";
            void IOnHurt.OnHurt(GameState state, Entity entity, in Attack attack, DamageKinds kind, int cell) { if (Is(state, entity)) Hurt++; }
            bool IOnEmptied.OnEmptied(GameState state, Entity entity) { if (Is(state, entity)) Emptied++; return false; }
            void IOnDied.OnDied(GameState state, Entity entity) { if (Is(state, entity)) Died++; }
        }

        readonly Counter counter = new Counter();
        readonly BoardRunner runner;
        public KeepsHealthTests() { runner = new BoardRunner(GameSystems.Reactions.Append(counter).ToArray()); }

        static int[] Left(StepResult result, int cell) => result.Events.Where(e => e.Kind == EventKind.Damaged && e.To == cell).Select(e => e.Value).ToArray();

        [Fact]
        public void It_is_hit_every_time_but_never_runs_out()
        {
            var state = runner.NewGame(TestBoard.Config(new[] { "?***" }, custom: Hive), 1);
            var result = runner.Step(state, PlayerInput.Click(1));   // 三个炸弹里，两个炸得到它
            Assert.Equal(new[] { 2, 2 }, Left(result, 0));
            Assert.Equal((2, 0, 0), (counter.Hurt, counter.Emptied, counter.Died));
            Assert.Equal(2, TestBoard.HealthAt(state, 0, 0));
        }

        [Fact]
        public void It_is_hit_by_a_match_beside_it()
        {
            runner.NewGame(TestBoard.Config(new[] { "?RRR" }, custom: Hive), 1);
            Assert.Equal((1, 0), (counter.Hurt, counter.Died));
        }

        /// <summary>自己触发的那一下也算挨打，也不扣。</summary>
        [Fact]
        public void Setting_itself_off_costs_nothing()
        {
            var piece = Make(DamageKinds.Explosion, YesNo.Yes, GameComponents.All.Value(new Trigger { OnClick = YesNo.Yes }));
            var state = runner.NewGame(TestBoard.Config(new[] { "?" }, custom: piece), 1);
            for (int i = 1; i <= 3; i++)
            {
                Assert.Equal(new[] { 2 }, Left(runner.Step(state, PlayerInput.Click(0)), 0));
                Assert.Equal((i, 0), (counter.Hurt, counter.Died));
            }
        }

        /// <summary>打一格的伤害被它接住，地面没事；换成会扣血的也一样挡，它没了以后才打得到。</summary>
        [Theory]
        [InlineData(YesNo.Yes, 2)]
        [InlineData(YesNo.No, 1)]
        public void It_shields_what_is_below(YesNo keeps, int left)
        {
            var sandbox = new Sandbox(TestBoard.Config(new[] { "?" }, ground: new[] { "s" }, custom: Make(DamageKinds.Explosion, keeps)));
            for (int i = 0; i < 3; i++) Assert.True(sandbox.Hit(0, DamageKinds.Explosion));
            Assert.Equal(left, TestBoard.GroundAt(sandbox.State, 0));
        }

        [Fact]
        public void The_preview_cannot_knock_it_out()
        {
            var sandbox = new Sandbox(TestBoard.Config(new[] { "?S" }, custom: Hive));
            Assert.Equal(Reject.NotClickable, sandbox.Destroy(0).Reject);
            Assert.Equal(2, sandbox.State.World.Count);
        }

        /// <summary>没有勾就不写出来，旧的内容文件一个字都不用改。</summary>
        [Fact]
        public void The_file_only_mentions_it_when_it_is_on()
        {
            Assert.Contains("\"血量\": { \"最大值\": 2, \"吃哪类伤害\": [\"爆炸\"], \"不扣血\": true }", PieceFile.Write(Make(DamageKinds.Explosion)));
            Assert.Contains("\"血量\": { \"最大值\": 2, \"吃哪类伤害\": [\"爆炸\"] }", PieceFile.Write(Make(DamageKinds.Explosion, YesNo.No)));
            Assert.Empty(PieceFile.Check(PieceFile.Write(Make(DamageKinds.Explosion)), "hive"));
        }

        /// <summary>能参与匹配又消不掉，就会一直匹配下去，所以不让这样配。</summary>
        [Fact]
        public void It_cannot_take_part_in_matches()
        {
            var piece = Make(DamageKinds.Match, YesNo.Yes, GameComponents.All.Value(new PieceColor { Options = Colors.Red, Matchable = YesNo.Yes }));
            Assert.Contains("就不能勾「不扣血」", Assert.Single(PieceFile.Check(PieceFile.Write(piece), "hive")));
        }
    }
}
