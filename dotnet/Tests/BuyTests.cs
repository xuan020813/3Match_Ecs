using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>买步：步数用完了，加几步接着玩，可以送几颗特殊棋子。</summary>
    public class BuyTests
    {
        /// <summary>彩球的规则，再加上炸弹：匹配表里没有它，写进胜利秀，这一局里就会有它。</summary>
        static readonly ShowRule[] Bomb = { new ShowRule(TestBoard.IndexOf("bomb"), 1) };
        static readonly BoardRules Usual = new BoardRules(TestBoard.BallRules.Matches, TestBoard.BallRules.Combines, show: Bomb),
            Shuffling = new BoardRules(TestBoard.BallRules.Matches, TestBoard.BallRules.Combines, shuffles: true, show: Bomb);
        readonly BoardRunner runner = new BoardRunner();

        static Goal Fruit(int count) => new Goal(0, CountKind.Cleared, count);

        /// <summary>按钮按一下花一步，别的什么也不发生：按完就输。</summary>
        GameState Lost(string[] main, string[] cover = null, int goal = 99, ulong seed = 1)
        {
            var state = runner.NewGame(MovingBoard.Config(main, cover, moves: 1, rules: Usual, goals: new[] { Fruit(goal) }), seed);
            Assert.Equal(Outcome.OutOfMoves, runner.Step(state, MovingBoard.Press(state)).Outcome);
            return state;
        }

        static GameEvent[] Of(GameState state, EventKind kind) => state.Events.Where(e => e.Kind == kind).ToArray();
        static int CountOf(GameState state, string id) => Enumerable.Range(0, state.Board.CellCount).Select(cell => state.Board.At(Layer.Main, cell)).Count(one => !one.IsNone && state.Config.Pieces[state.World.Get<Unit>(one).Piece].Id == id);

        // ---- 加步数 ----

        [Fact]
        public void Buying_moves_lets_the_game_go_on()
        {
            var state = Lost(new[] { "ZRYG" });
            var result = runner.Step(state, PlayerInput.Buy(5));
            Assert.Equal((Reject.None, Outcome.Playing, 5, 2), (result.Reject, result.Outcome, result.MovesLeft, state.StepCount));
            Assert.Equal((EventKind.Bought, 5), (Assert.Single(state.Events).Kind, state.Events[0].Value));
            Assert.Equal(new[] { "ZRYG" }, MovingBoard.Draw(state));

            // 用完了还可以再买，几次都行。
            for (int i = 0; i < 5; i++) result = runner.Step(state, MovingBoard.Press(state));
            Assert.Equal((Outcome.OutOfMoves, 0), (result.Outcome, result.MovesLeft));
            Assert.Equal((Outcome.Playing, 3), (runner.Step(state, PlayerInput.Buy(3)).Outcome, state.MovesLeft));
        }

        /// <summary>还在玩的、已经赢了的、走不了而输的，都不能买；一次买的步数要在 1 到 99 之间。局面不变。</summary>
        [Fact]
        public void Only_a_game_out_of_moves_can_be_continued()
        {
            void Refused(GameState state, PlayerInput input, Reject expected = Reject.CannotBuy)
            {
                var before = (state.Checksum(), state.Outcome, state.MovesLeft, state.StepCount);
                Assert.Equal(expected, runner.Step(state, input).Reject);
                Assert.Equal(before, (state.Checksum(), state.Outcome, state.MovesLeft, state.StepCount));
                Assert.Empty(state.Events);
            }
            GameState Open(string[] main, int goal, BoardRules rules) => runner.NewGame(MovingBoard.Config(main, rules: rules, goals: new[] { Fruit(goal) }), 1);

            Refused(Open(new[] { "ZRYG" }, 99, TestBoard.Rules), PlayerInput.Buy(5));
            var won = Open(new[] { "RRBR" }, 3, TestBoard.Rules);
            Assert.Equal(Outcome.Won, runner.Step(won, PlayerInput.Swap(2, 3)).Outcome);
            Refused(won, PlayerInput.Buy(5));
            var stuck = Open(new[] { "RYG" }, 3, Shuffling);
            Assert.Equal(Outcome.Stuck, stuck.Outcome);
            Refused(stuck, PlayerInput.Buy(5));

            var lost = Lost(new[] { "ZRYG" });
            foreach (int moves in new[] { 0, -1, 100, int.MaxValue }) Refused(lost, PlayerInput.Buy(moves));
            Refused(lost, PlayerInput.Buy(5, Enumerable.Repeat("bomb", 100).ToArray()));
            // 没有这种棋子的，放不进一格的，这一局里不会出现的，不是特殊棋子的。
            foreach (var gift in new[] { "nothing", "", "block", "ice", "steady-bomb", "fruit", "iron" }) Refused(lost, PlayerInput.Buy(5, "rocket", gift), Reject.NoGift);
        }

        /// <summary>买步不是回合：传送、回血这些不走。</summary>
        [Fact]
        public void Buying_is_not_a_turn()
        {
            var turns = new Turns();
            var counting = new BoardRunner(GameSystems.Reactions.Append(turns).ToArray());
            var state = counting.NewGame(MovingBoard.Config(new[] { "ZRYG" }, moves: 1, rules: Usual, goals: new[] { Fruit(9) }), 1);
            counting.Step(state, MovingBoard.Press(state));
            Assert.Equal(1, turns.Ends);
            counting.Step(state, PlayerInput.Buy(5, "bomb"));
            Assert.Equal(1, turns.Ends);
        }

        sealed class Turns : IOnTurnEnd
        {
            public int Ends;
            public void OnTurnEnd(GameState state) => Ends++;
        }

        // ---- 送棋子 ----

        /// <summary>送的换掉普通棋子，换掉的不算收集到。</summary>
        [Fact]
        public void Gifts_replace_plain_pieces()
        {
            var state = Lost(new[] { "ZRYGxB" }, new[] { ".....i" }, goal: 9);
            runner.Step(state, PlayerInput.Buy(5, "bomb", "ball"));
            var rewards = Of(state, EventKind.Rewarded);
            Assert.Equal(new[] { (TestBoard.IndexOf("bomb"), -1), (TestBoard.IndexOf("ball"), -1) }, rewards.Select(e => (e.Piece, e.Value)));
            Assert.All(rewards, e => Assert.InRange(e.To, 1, 3));
            Assert.Equal((1, 1, 0), (CountOf(state, "bomb"), CountOf(state, "ball"), state.GiftsWaiting));
            Assert.Equal(9, state.Goals[0].Left);
        }

        /// <summary>火箭是横是竖，买的时候抽，两种都有。</summary>
        [Fact]
        public void A_rocket_comes_either_way()
        {
            var seen = new HashSet<Axes>();
            for (ulong seed = 1; seed <= 20; seed++)
            {
                var state = Lost(new[] { "ZRYG" }, seed: seed);
                runner.Step(state, PlayerInput.Buy(5, "rocket"));
                seen.Add(Assert.Single(Of(state, EventKind.Spawned)).Traits.Axis);
            }
            Assert.Equal(new[] { Axes.Horizontal, Axes.Vertical }, seen.OrderBy(axis => axis));
        }

        /// <summary>带着 key 开局的，送的也照「替换」换。</summary>
        [Fact]
        public void The_keys_replace_gifts_too()
        {
            var state = runner.NewGame(MovingBoard.Config(new[] { "ZRYG" }, moves: 1, rules: TestBoard.SuperRules, goals: new[] { Fruit(9) }), 1, new[] { "super" });
            runner.Step(state, MovingBoard.Press(state));
            Assert.True(runner.Step(state, PlayerInput.Buy(5, "ball")).Legal);
            Assert.Equal((0, 1), (CountOf(state, "ball"), CountOf(state, "super-ball")));
        }

        // ---- 没有地方放 ----

        /// <summary>树叶盖着三颗水果，炸弹炸开以后才有地方。</summary>
        static readonly string[] Main = { "Z*RYGx" }, Leaves = { "..lll." };

        /// <summary>先放得下几颗放几颗，其余的等着；走完一步有地方了再放，先送的先放。</summary>
        [Fact]
        public void Gifts_without_room_wait_for_it()
        {
            var state = Lost(new[] { "Z*RYGxB" }, new[] { "..lll.." });
            runner.Step(state, PlayerInput.Buy(5, "ball", "rocket", "bomb"));
            Assert.Equal((1, 2), (CountOf(state, "ball"), state.GiftsWaiting));
            ulong waiting = state.Checksum();

            // 按一下按钮，还是没有地方：接着等。
            runner.Step(state, MovingBoard.Press(state));
            Assert.Equal(2, state.GiftsWaiting);
            Assert.NotEqual(waiting, state.Checksum());

            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(new[] { TestBoard.IndexOf("rocket"), TestBoard.IndexOf("bomb") }, Of(state, EventKind.Rewarded).Select(e => e.Piece));
            Assert.All(Of(state, EventKind.Rewarded), e => Assert.InRange(e.To, 2, 4));
            Assert.Equal(0, state.GiftsWaiting);
            Assert.True(state.Events.ToList().FindIndex(e => e.Kind == EventKind.Rewarded) > state.Events.ToList().FindLastIndex(e => e.Kind == EventKind.Died), "先算完这一步再放");
        }

        /// <summary>步数用完了还留着，再买的排在后面；赢了、走不了了就不要了。</summary>
        [Fact]
        public void Waiting_gifts_outlive_the_moves_but_not_the_game()
        {
            var state = Lost(Main, Leaves);
            runner.Step(state, PlayerInput.Buy(1, "rocket"));
            Assert.Equal(1, state.GiftsWaiting);
            Assert.Equal(Outcome.OutOfMoves, runner.Step(state, PlayerInput.Click(1)).Outcome);
            Assert.Equal((1, 0), (state.GiftsWaiting, Of(state, EventKind.Rewarded).Length));   // 最后一步不放
            runner.Step(state, PlayerInput.Buy(5, "bomb"));
            Assert.Equal(new[] { TestBoard.IndexOf("rocket"), TestBoard.IndexOf("bomb") }, Of(state, EventKind.Rewarded).Select(e => e.Piece));

            state = Lost(new[] { "Z*RYGx", "tRRBRt" }, new[] { "..lll.", "......" }, goal: 3);
            runner.Step(state, PlayerInput.Buy(5));
            Assert.Equal(Outcome.Won, runner.Step(state, PlayerInput.Swap(9, 10)).Outcome);
            Assert.Equal(0, state.GiftsWaiting);
        }

        /// <summary>等着的和是横是竖都算进校验码。</summary>
        [Fact]
        public void What_is_waiting_is_part_of_the_board()
        {
            ulong After(params string[] gifts)
            {
                var state = Lost(Main, Leaves);
                runner.Step(state, PlayerInput.Buy(5, gifts));
                Assert.Equal(gifts.Length, state.GiftsWaiting);
                return state.Checksum();
            }
            Assert.Equal(6, new[] { After(), After("bomb"), After("ball"), After("bomb", "ball"), After("ball", "bomb"), After("rocket") }.Distinct().Count());
        }

        // ---- 走不了 ----

        /// <summary>最后一步走完已经走不了：买的时候洗牌。送的棋子点一下就能走，就不用洗。洗不出来的，买了也输。</summary>
        [Fact]
        public void A_board_without_a_move_is_shuffled_when_moves_are_bought()
        {
            GameState Open(params string[] main)
            {
                var state = runner.NewGame(MovingBoard.Config(main, moves: 1, rules: Shuffling, goals: new[] { Fruit(99) }), 1);
                Assert.Equal(Outcome.OutOfMoves, runner.Step(state, PlayerInput.Swap(2, 3)).Outcome);
                Assert.False(runner.AnyMove(state));
                return state;
            }
            var some = Open("RRBR...", "YBGYBGY");
            Assert.Equal(Outcome.Playing, runner.Step(some, PlayerInput.Buy(5)).Outcome);
            Assert.Single(Of(some, EventKind.Shuffled));
            Assert.True(runner.AnyMove(some));

            some = Open("RRBR...", "YBGYBGY");
            Assert.Equal(Outcome.Playing, runner.Step(some, PlayerInput.Buy(5, "bomb")).Outcome);
            Assert.Empty(Of(some, EventKind.Shuffled));

            // 洗也洗不出来的，买了也是马上输，所以不卖，要送一颗的也不卖。
            var none = Open("RRBR.", "YBGYG");
            Assert.Equal((Outcome.OutOfMoves, false), (none.Outcome, runner.CanBuy(none)));
            foreach (var gifts in new[] { new string[0], new[] { "bomb" } }) Assert.Equal(Reject.CannotBuy, runner.Step(none, PlayerInput.Buy(5, gifts)).Reject);
            Assert.Equal(Outcome.OutOfMoves, none.Outcome);
        }

        // ---- 录像 ----

        [Fact]
        public void Buying_is_written_into_the_replay()
        {
            var replay = new Replay { ContentVersion = "x", Level = "demo" };
            replay.Add(PlayerInput.Buy(5), 1);
            replay.Add(PlayerInput.Buy(10, "rocket", "bomb", "bomb"), 2);
            string json = replay.ToJson();
            Assert.Contains("\"buy 5 0000000000000001\"", json);
            Assert.Contains("\"buy 10 rocket bomb bomb 0000000000000002\"", json);
            var back = Replay.Parse(json);
            Assert.Equal(json, back.ToJson());
            Assert.Equal((InputKind.Buy, 10), (back.Steps[1].Input.Kind, back.Steps[1].Input.Moves));
            Assert.Equal(new[] { "rocket", "bomb", "bomb" }, back.Steps[1].Input.Gifts);
        }

        [Theory]
        [InlineData("buy")]
        [InlineData("buy 5")]
        [InlineData("buy -5 1")]
        [InlineData("buy 99999999999 1")]
        [InlineData("buy rocket 1")]
        [InlineData("buy 5 rocket")]
        public void Broken_purchases_are_refused(string step)
            => Assert.Throws<FormatException>(() => Replay.Parse("{\"rules\":1,\"content\":\"x\",\"level\":\"demo\",\"seed\":\"1\",\"keys\":[],\"steps\":[\"" + step + "\"]}"));
    }
}
