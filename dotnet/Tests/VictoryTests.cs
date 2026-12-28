using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>胜利秀：赢了以后，剩下的一步换一颗特殊棋子，全部放好再一起引爆。</summary>
    public class VictoryTests
    {
        static readonly int Bomb = TestBoard.IndexOf("bomb"), Rocket = TestBoard.IndexOf("rocket");
        static readonly ShowRule[] Usual = { new ShowRule(Rocket, 30, Axes.Horizontal), new ShowRule(Rocket, 30, Axes.Vertical), new ShowRule(Bomb, 40) };
        readonly BoardRunner runner = new BoardRunner();

        static BoardRules With(BoardRules rules, bool shuffles = false, ShowRule[] show = null) => new BoardRules(rules.Matches, rules.Combines, rules.Replaces, shuffles, show ?? Usual);

        static Goal Fruit(int count) => new Goal(0, CountKind.Cleared, count);

        /// <summary>换 2、3 两格，消掉三个红的就赢。</summary>
        static readonly string[] OneSwap = { "RRBR...", "YBGYBGY" };

        GameState Open(string[] main, string[] cover = null, int moves = 4, ulong seed = 1, bool refill = false, int goal = 3, BoardRules rules = null, ShowRule[] show = null)
            => runner.NewGame(MovingBoard.Config(main, cover, moves: moves, refill: refill, rules: With(rules ?? TestBoard.Rules, show: show), goals: new[] { Fruit(goal) }), seed);

        static List<GameEvent> ShowOf(GameState state) => state.Events.SkipWhile(e => e.Kind != EventKind.ShowStarted).ToList();
        static GameEvent[] Of(IEnumerable<GameEvent> events, EventKind kind) => events.Where(e => e.Kind == kind).ToArray();

        // ---- 放几颗，怎么放 ----

        /// <summary>赢的那一步已经扣掉，还剩几步就放几颗；结算用的剩余步数不变。</summary>
        [Fact]
        public void Every_move_left_becomes_one_reward()
        {
            var state = Open(OneSwap);
            var result = runner.Step(state, PlayerInput.Swap(2, 3));
            Assert.Equal((Outcome.Won, 3, 3, 1), (result.Outcome, result.MovesLeft, state.MovesLeft, state.StepCount));

            var show = ShowOf(state);
            Assert.Equal(3, show[0].Value);
            // 一颗接一颗：说一声，原来的离场，新的出现。
            for (int i = 0; i < 3; i++)
            {
                GameEvent reward = show[1 + 3 * i], left = show[2 + 3 * i], made = show[3 + 3 * i];
                Assert.Equal((EventKind.Rewarded, 2 - i), (reward.Kind, reward.Value));
                Assert.Equal((EventKind.Left, EventKind.Spawned, reward.To, reward.To, reward.Piece), (left.Kind, made.Kind, left.To, made.To, made.Piece));
                Assert.Contains(reward.Piece, new[] { Bomb, Rocket });
            }
            // 全部放好才引爆，而且先一起触发，谁也不等谁。
            Assert.Equal(EventKind.AllSetOff, show[10].Kind);
            Assert.Single(Of(show, EventKind.AllSetOff));
            var made3 = Of(show, EventKind.Spawned).Select(e => e.Entity).ToArray();
            Assert.Equal(made3.OrderBy(one => one.Id), Of(show, EventKind.Attacked).Take(3).Select(e => e.Entity).OrderBy(one => one.Id));
            Assert.All(Of(show, EventKind.Attacked).Take(3), e => Assert.Equal(DamageKinds.None, e.Damage));
            Assert.All(made3, one => Assert.Contains(show, e => e.Kind == EventKind.Died && e.Entity == one));
        }

        /// <summary>换掉的不算收集到，炸掉的照常算。</summary>
        [Fact]
        public void What_a_reward_replaces_is_not_counted()
        {
            var state = Open(new[] { "RRBR", "YBGY" }, show: new[] { new ShowRule(TestBoard.IndexOf("rocket"), 1, Axes.Horizontal) }, moves: 2, goal: 3);
            var counted = new List<Counted>();
            var counting = new BoardRunner(GameSystems.Reactions.Append(new Counting(counted)).ToArray());
            state = counting.NewGame(state.Config, 1);
            counting.Step(state, PlayerInput.Swap(2, 3));
            int turned = Of(ShowOf(state), EventKind.Left).Length, blown = Of(ShowOf(state), EventKind.Died).Count(e => e.Entity.Id <= 8);
            Assert.Equal(1, turned);
            Assert.True(blown > 0);
            Assert.Equal(3 + blown, counted.Count(one => one.Kind == CountKind.Cleared && one.Piece == 0));
        }

        sealed class Counting : IOnCounted
        {
            readonly List<Counted> all;
            public Counting(List<Counted> all) { this.all = all; }
            public void OnCounted(GameState state, in Counted counted) => all.Add(counted);
        }

        /// <summary>照份数抽，横竖分开算；写在第几行都一样有机会。</summary>
        [Fact]
        public void The_shares_decide_what_comes()
        {
            var counts = new Dictionary<(int, Axes), int>();
            for (ulong seed = 1; seed <= 1000; seed++)
            {
                var state = Open(OneSwap, seed: seed);
                runner.Step(state, PlayerInput.Swap(2, 3));
                foreach (var e in Of(ShowOf(state), EventKind.Spawned)) counts[(e.Piece, e.Traits.Axis)] = counts.GetValueOrDefault((e.Piece, e.Traits.Axis)) + 1;
            }
            Assert.Equal(3000, counts.Values.Sum());
            Assert.InRange(counts[(Rocket, Axes.Horizontal)], 800, 1000);
            Assert.InRange(counts[(Rocket, Axes.Vertical)], 800, 1000);
            Assert.InRange(counts[(Bomb, Axes.None)], 1100, 1300);
        }

        /// <summary>只换普通棋子：盖着的、箱子、羽毛、特殊棋子都不换。</summary>
        [Fact]
        public void Only_plain_pieces_are_replaced()
        {
            for (ulong seed = 1; seed <= 30; seed++)
            {
                var state = Open(new[] { "RRBR.xrt", "YBGYBG*Y" }, new[] { "........", "ii......" }, moves: 4, seed: seed);
                runner.Step(state, PlayerInput.Swap(2, 3));
                Assert.All(Of(ShowOf(state), EventKind.Rewarded).Take(3), e => Assert.Contains(e.To, new[] { 3, 10, 11, 12, 13, 15 }));
            }
        }

        // ---- 一起引爆 ----

        /// <summary>原来就在场上的也一起；被盖住的不动。</summary>
        [Fact]
        public void What_was_already_there_goes_off_too()
        {
            var state = Open(new[] { "RRBR...........", "YBG*BGYBtttttt/" }, new[] { "...............", "..............i" }, moves: 1);
            var result = runner.Step(state, PlayerInput.Swap(2, 3));
            Assert.Equal((Outcome.Won, 0), (result.Outcome, result.MovesLeft));
            var show = ShowOf(state);
            Assert.Equal((EventKind.ShowStarted, 0, EventKind.AllSetOff), (show[0].Kind, show[0].Value, show[1].Kind));
            Assert.Contains(show, e => e.Kind == EventKind.Died && e.To == 18);
            Assert.False(state.Board.At(Layer.Main, 29).IsNone);
            Assert.False(state.Board.At(Layer.Cover, 29).IsNone);
        }

        /// <summary>一步没有剩，场上也没有可引爆的，就直接结算。</summary>
        [Fact]
        public void Nothing_to_show_means_no_show()
        {
            var state = Open(OneSwap, moves: 1);
            Assert.Equal(Outcome.Won, runner.Step(state, PlayerInput.Swap(2, 3)).Outcome);
            Assert.Empty(ShowOf(state));

            state = Open(new[] { "RRBR", "iiii" }.Select(row => row.Replace('i', 't')).ToArray(), moves: 5, goal: 3);
            runner.Step(state, PlayerInput.Swap(2, 3));   // 剩一颗蓝的，有地方放
            Assert.Single(Of(ShowOf(state), EventKind.Rewarded));
        }

        [Fact]
        public void Rules_without_a_show_end_right_away()
        {
            var state = Open(new[] { "RRBR...", "YBG*BGY" }, show: new ShowRule[0]);
            Assert.Equal((Outcome.Won, 3), (runner.Step(state, PlayerInput.Swap(2, 3)).Outcome, state.MovesLeft));
            Assert.Empty(ShowOf(state));
            Assert.False(state.Board.At(Layer.Main, 10).IsNone);
        }

        // ---- 没有地方放 ----

        /// <summary>放到一半满了：先引爆一次腾地方，补下来的接着放。</summary>
        [Fact]
        public void A_full_board_goes_off_once_to_make_room()
        {
            var state = Open(new[] { "RRBR" }, moves: 12, refill: true);
            var result = runner.Step(state, PlayerInput.Swap(2, 3));
            Assert.Equal(11, result.MovesLeft);
            var show = ShowOf(state);
            Assert.Equal(Enumerable.Range(0, 11).Reverse(), Of(show, EventKind.Rewarded).Select(e => e.Value));
            Assert.InRange(Of(show, EventKind.AllSetOff).Length, 3, 11);
            Assert.Equal(EventKind.Rewarded, show[1].Kind);
            // 引爆和引爆之间，地方是放满了的。
            int since = 0;
            foreach (var e in show)
            {
                if (e.Kind == EventKind.Rewarded) since++;
                if (e.Kind != EventKind.AllSetOff) continue;
                Assert.InRange(since, 1, 4);
                since = 0;
            }
        }

        /// <summary>引爆了还是没有地方，剩下的就不放了，步数照样算给玩家。</summary>
        [Fact]
        public void The_rest_is_given_up_when_there_is_no_room_at_all()
        {
            var state = Open(new[] { "RRBR", "tttt" }, moves: 9);
            var result = runner.Step(state, PlayerInput.Swap(2, 3));
            Assert.Equal((Outcome.Won, 8), (result.Outcome, result.MovesLeft));
            Assert.Equal(new[] { 7 }, Of(ShowOf(state), EventKind.Rewarded).Select(e => e.Value));
            Assert.Single(Of(ShowOf(state), EventKind.AllSetOff));
        }

        // ---- 引爆以后 ----

        /// <summary>补下来的换过颜色，刚落稳时不在任何形状里；记下的颜色就是它真正的颜色。只有原来的棋子自己凑成的才会消。</summary>
        [Fact]
        public void What_falls_in_does_not_match_by_itself()
        {
            int matched = 0, stayed = 0;
            for (ulong seed = 1; seed <= 400; seed++)
            {
                var config = TestBoard.Random(9, 9, moves: 6, colors: (Colors)31, rules: With(TestBoard.RocketRules));
                config.Level.Goals = new[] { Fruit(9) };
                var state = runner.NewGame(config, seed);
                var picker = new Rng(seed);
                while (state.Outcome == Outcome.Playing && RandomPlayer.TryStep(runner, state, ref picker, out _, out _)) { }
                if (state.Outcome != Outcome.Won) continue;

                var fresh = new HashSet<Entity>();
                var colors = new Dictionary<Entity, Colors>();
                bool falling = false;
                foreach (var e in ShowOf(state))
                {
                    bool falls = e.Kind == EventKind.Fell || (e.Kind == EventKind.Spawned && e.Value > 0);
                    if (falls && !falling) fresh.Clear();
                    falling = falls;
                    if (e.Kind == EventKind.Spawned && e.Value > 0) fresh.Add(e.Entity);
                    if (e.Kind == EventKind.Spawned) colors[e.Entity] = e.Traits.Color;
                    if (e.Kind != EventKind.Damaged || e.Damage != DamageKinds.Match) continue;
                    Assert.DoesNotContain(e.Entity, fresh);
                    matched++;
                }
                foreach (var (entity, color) in colors) if (state.World.IsAlive(entity)) Assert.Equal(color, Traits.Of(state.World, entity).Color);
                Assert.Single(Of(ShowOf(state), EventKind.AllSetOff));   // 只引爆一次
                stayed += Enumerable.Range(0, 81).Count(cell => TriggerSystem.IsLoaded(state, cell));
                Assert.False(state.Showing);
            }
            Assert.True(matched > 0 && stayed > 0, matched + " 颗旧的自己消了，" + stayed + " 颗后来合成的留着");
        }

        /// <summary>颜色少，有时怎么换都会连上，那就随它去，照常消：一样停得下来。</summary>
        [Fact]
        public void A_level_with_few_colors_still_ends()
        {
            for (ulong seed = 1; seed <= 50; seed++)
            {
                var config = TestBoard.Random(6, 6, moves: 12, colors: Colors.Red | Colors.Yellow | Colors.Green, bombs: 5, rules: With(TestBoard.RocketRules));
                config.Level.Goals = new[] { Fruit(9) };
                var state = runner.NewGame(config, seed);
                var picker = new Rng(seed);
                while (state.Outcome == Outcome.Playing) Assert.True(RandomPlayer.TryStep(runner, state, ref picker, out _, out _));
                Assert.Equal((Outcome.Won, state.MovesLeft), (state.Outcome, Of(ShowOf(state), EventKind.Rewarded).Length));
            }
        }

        /// <summary>胜利秀不是玩家的回合：传送、回血这些不多走一次。</summary>
        [Fact]
        public void The_show_is_not_a_turn()
        {
            var turns = new Turns();
            var counting = new BoardRunner(GameSystems.Reactions.Append(turns).ToArray());
            var state = counting.NewGame(Open(OneSwap).Config, 1);
            counting.Step(state, PlayerInput.Swap(2, 3));
            Assert.NotEmpty(ShowOf(state));
            Assert.Equal((1, 1), (turns.Firsts, turns.Ends));
        }

        sealed class Turns : IOnFirstFall, IOnTurnEnd
        {
            public int Firsts, Ends;
            public void OnFirstFall(GameState state) => Firsts++;
            public void OnTurnEnd(GameState state) => Ends++;
        }

        /// <summary>洗牌时正好连上、完成了目标的，也有胜利秀。</summary>
        [Fact]
        public void Winning_by_a_shuffle_gets_the_show_too()
        {
            string[] crowded = { "YYBY.....", "ttttttttt", "RRGGRRGGR", "ttttttttt", "GGRRGGRRG", "ttttttttt", "RRGGRRGGR", "ttttttttt", "GGRRGGRRG" };
            int won = 0;
            for (ulong seed = 1; seed <= 10; seed++)
            {
                var state = runner.NewGame(MovingBoard.Config(crowded, rules: With(TestBoard.Rules, shuffles: true), goals: new[] { Fruit(6) }), seed);
                runner.Step(state, PlayerInput.Swap(2, 3));
                if (state.Outcome != Outcome.Won) continue;
                won++;
                Assert.Contains(state.Events.TakeWhile(e => e.Kind != EventKind.ShowStarted), e => e.Kind == EventKind.Shuffled);
                Assert.Equal(9, Of(ShowOf(state), EventKind.Rewarded).Length);
                Assert.Equal(9, state.MovesLeft);
            }
            Assert.True(won > 0);
        }

        /// <summary>带着 key 开局，奖励里写的也跟着换。</summary>
        [Fact]
        public void The_keys_replace_rewards_too()
        {
            var rules = With(TestBoard.SuperRules, show: new[] { new ShowRule(TestBoard.IndexOf("ball"), 1) });
            var config = MovingBoard.Config(OneSwap, moves: 2, rules: rules, goals: new[] { Fruit(3) });
            foreach (var (keys, id) in new[] { (new string[0], "ball"), (new[] { "super" }, "super-ball") })
            {
                var state = runner.NewGame(config, 1, keys);
                runner.Step(state, PlayerInput.Swap(2, 3));
                Assert.Equal(TestBoard.IndexOf(id), Assert.Single(Of(ShowOf(state), EventKind.Rewarded)).Piece);
                Assert.Contains(TestBoard.IndexOf(id), PiecesInPlay.Of(state.Config));
            }
        }
    }
}
