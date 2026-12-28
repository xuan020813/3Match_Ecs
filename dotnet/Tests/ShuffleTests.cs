using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>洗牌：一步都走不了时，普通棋子在它们自己占的格子里重新排；怎么排都走不了，就输了。</summary>
    public class ShuffleTests
    {
        static readonly BoardRules Rules = With(TestBoard.Rules);
        readonly BoardRunner runner = new BoardRunner();

        static BoardRules With(BoardRules rules) => new BoardRules(rules.Matches, rules.Combines, rules.Replaces, shuffles: true);

        GameState Open(string[] main, string[] cover = null, ulong seed = 1, int moves = 10, bool refill = false, params Goal[] goals)
        {
            var config = MovingBoard.Config(main, cover, moves: moves, refill: refill, rules: Rules, goals: goals);
            return runner.NewGame(config, seed);
        }

        static Goal Fruit(int count) => new Goal(0, CountKind.Cleared, count);

        /// <summary>每种颜色各几颗，和放在哪里没有关系。</summary>
        static string ColorsOf(IEnumerable<string> rows) => string.Concat(string.Concat(rows).Where(char.IsUpper).OrderBy(letter => letter));

        // ---- 什么时候洗 ----

        /// <summary>换一下消掉三个红的，剩下的一步都走不了。</summary>
        static readonly string[] OneMoveLeft = { "RRBR...", "YBGYBGY" };

        [Fact]
        public void A_board_without_a_move_is_shuffled_in_the_same_step()
        {
            var state = Open(OneMoveLeft);
            Assert.Equal(OneMoveLeft, MovingBoard.Draw(state));
            var result = runner.Step(state, PlayerInput.Swap(2, 3));
            Assert.Equal((Reject.None, Outcome.Playing, 9), (result.Reject, result.Outcome, result.MovesLeft));
            Assert.True(runner.AnyMove(state));
            Assert.Equal("BBBGGYYY", ColorsOf(MovingBoard.Draw(state)));
            Assert.Equal("...B...", new string(MovingBoard.Draw(state)[0].Select(letter => letter == '.' ? '.' : 'B').ToArray()));   // 空着的还是空着

            // 先说一声要洗牌，后面全是同一批的搬动。
            var events = state.Events.SkipWhile(e => e.Kind != EventKind.Shuffled).ToList();
            Assert.Single(events, e => e.Kind == EventKind.Shuffled);
            var moves = events.Skip(1).ToList();
            Assert.All(moves, e => Assert.Equal(EventKind.Moved, e.Kind));
            Assert.Single(moves.Select(e => e.Value).Distinct());
            Assert.All(moves, e => Assert.NotEqual(e.From, e.To));
            Assert.Equal(moves.Select(e => e.From).OrderBy(cell => cell), moves.Select(e => e.To).OrderBy(cell => cell));
        }

        [Fact]
        public void A_board_with_a_move_is_left_alone()
        {
            var state = Open(new[] { "RRBR...", "YBYYBGY" });
            runner.Step(state, PlayerInput.Swap(2, 3));
            Assert.DoesNotContain(state.Events, e => e.Kind == EventKind.Shuffled);
        }

        /// <summary>已经赢了、步数用完了的，不用再洗。</summary>
        [Theory]
        [InlineData(3, 10, Outcome.Won)]
        [InlineData(9, 1, Outcome.OutOfMoves)]
        public void A_finished_game_is_not_shuffled(int goal, int moves, Outcome outcome)
        {
            var state = Open(OneMoveLeft, moves: moves, goals: Fruit(goal));
            Assert.Equal(outcome, runner.Step(state, PlayerInput.Swap(2, 3)).Outcome);
            Assert.DoesNotContain(state.Events, e => e.Kind == EventKind.Shuffled);
        }

        /// <summary>规则里没有打开的就不洗，也不会因为走不了而结束：手搭的小棋盘照旧。</summary>
        [Fact]
        public void Boards_put_together_by_hand_are_not_shuffled()
        {
            var state = runner.NewGame(TestBoard.Config(OneMoveLeft), 1);
            Assert.Equal(Outcome.Playing, runner.Step(state, PlayerInput.Swap(2, 3)).Outcome);
            Assert.DoesNotContain(state.Events, e => e.Kind == EventKind.Shuffled);
            Assert.False(runner.AnyMove(state));
            Assert.True(new ContentPack(ContentFiles.FromDirectory(Repo.Path("Assets/HotUpdate/Content"))).BoardRules.Shuffles);
        }

        /// <summary>开局就走不了的，开局就洗好，玩家看不到。</summary>
        [Fact]
        public void An_opening_without_a_move_is_shuffled_before_anyone_sees_it()
        {
            var state = Open(new[] { "YBGYBGY" });
            Assert.True(runner.AnyMove(state));
            Assert.Equal("BBGGYYY", ColorsOf(MovingBoard.Draw(state)));
            Assert.Equal((Outcome.Playing, 10, 0), (state.Outcome, state.MovesLeft, state.Events.Count));
        }

        // ---- 洗哪些 ----

        /// <summary>只有普通棋子换地方：羽毛、箱子、被冰盖住的都不动。</summary>
        [Fact]
        public void Only_plain_pieces_change_places()
        {
            string[] main = { "YBGr.GY", "xBtYGBR" }, cover = { "i......", "......." };
            var orders = new HashSet<string>();
            for (ulong seed = 1; seed <= 20; seed++)
            {
                var state = Open(main, cover, seed);
                string all = string.Concat(MovingBoard.Draw(state));
                Assert.Equal(("Y", "r.", "x", "t"), (all.Substring(0, 1), all.Substring(3, 2), all.Substring(7, 1), all.Substring(9, 1)));
                Assert.Equal(ColorsOf(main), ColorsOf(MovingBoard.Draw(state)));
                Assert.True(runner.AnyMove(state));
                orders.Add(all);
            }
            Assert.True(orders.Count > 5);
        }

        /// <summary>同样的种子洗出来的一样，录像才对得上。</summary>
        [Fact]
        public void The_same_seed_shuffles_the_same_way()
        {
            ulong After(ulong seed)
            {
                var state = Open(OneMoveLeft, seed: seed);
                return new BoardRunner().Step(state, PlayerInput.Swap(2, 3)).Checksum;
            }
            for (ulong seed = 1; seed <= 10; seed++) Assert.Equal(After(seed), After(seed));
        }

        // ---- 洗完连上的 ----

        /// <summary>两种颜色排得很挤，怎么洗都会有现成连上的：照常消，算进目标，不另外花步数。</summary>
        [Fact]
        public void What_lines_up_by_itself_is_cleared_and_counts()
        {
            string[] crowded = { "YYBY.....", "ttttttttt", "RRGGRRGGR", "ttttttttt", "GGRRGGRRG", "ttttttttt", "RRGGRRGGR", "ttttttttt", "GGRRGGRRG" };
            int won = 0;
            for (ulong seed = 1; seed <= 10; seed++)
            {
                var state = Open(crowded, seed: seed, goals: Fruit(6));
                var result = runner.Step(state, PlayerInput.Swap(2, 3));
                Assert.Equal(9, result.MovesLeft);
                Assert.Contains(state.Events, e => e.Kind == EventKind.Shuffled);
                int cleared = state.Events.Count(e => e.Kind == EventKind.Died);
                Assert.Equal(cleared >= 6 ? Outcome.Won : Outcome.Playing, result.Outcome);
                if (result.Outcome == Outcome.Won) won++;
            }
            Assert.InRange(won, 5, 10);
        }

        // ---- 洗不出来 ----

        /// <summary>同一种颜色凑不出三个，怎么排都没有用：一颗也不动，这一局输了。</summary>
        [Fact]
        public void The_game_is_lost_when_no_order_has_a_move()
        {
            var state = Open(new[] { "RRBR.", "YBGYG" });
            var result = runner.Step(state, PlayerInput.Swap(2, 3));
            Assert.Equal((Reject.None, Outcome.Stuck, 9), (result.Reject, result.Outcome, result.MovesLeft));
            Assert.Equal(new[] { "...B.", "YBGYG" }, MovingBoard.Draw(state));
            Assert.DoesNotContain(state.Events, e => e.Kind == EventKind.Shuffled);
            Assert.Equal(Reject.GameOver, runner.Step(state, PlayerInput.Swap(5, 6)).Reject);
        }

        [Fact]
        public void An_opening_no_order_can_help_is_lost_from_the_start()
        {
            var state = Open(new[] { "YBGYBG" });
            Assert.Equal(Outcome.Stuck, state.Outcome);
            Assert.Equal(new[] { "YBGYBG" }, MovingBoard.Draw(state));
        }

        /// <summary>
        /// 走不了的盘面，和把每一种排法都试一遍比：它说洗不出来的，真的一种都没有；洗得出来的，洗完真的有能走的，或者正好连上了。
        /// </summary>
        [Fact]
        public void It_finds_a_move_exactly_when_some_order_has_one()
        {
            var match = new MatchSystem(new MergeSystem());
            var shuffle = new ShuffleSystem(match);
            var picker = new Rng(5);
            int possible = 0, impossible = 0;
            for (int game = 0; game < 1500; game++)
            {
                // 没有打开洗牌的规则，所以摆出来是什么样就是什么样。
                int width = 3 + picker.Range(3), height = 1 + picker.Range(2);
                string[] main = Random(ref picker, width, height, "RRGGBYrtx."), cover = Random(ref picker, width, height, ".......i");
                var state = runner.NewGame(MovingBoard.Config(main, cover), 1);
                if (match.Any(state) || runner.AnyMove(state)) continue;
                var loose = Enumerable.Range(0, state.Board.CellCount).Where(cell => MatchSystem.ColorAt(state, cell) != Colors.None && BoardActions.CanBeReplaced(state, cell)).ToArray();
                if (loose.Length > 6) continue;
                bool any = false;
                foreach (var order in Orders(state, loose)) any |= !match.Any(state) && runner.AnyMove(state);
                string before = string.Concat(MovingBoard.Draw(state)), board = string.Join("/", main) + " " + string.Join("/", cover);
                if (!shuffle.Run(state))
                {
                    Assert.False(any, board);
                    Assert.Equal(before, string.Concat(MovingBoard.Draw(state)));
                    impossible++;
                    continue;
                }
                Assert.True(match.Any(state) || runner.AnyMove(state), board);
                possible++;
            }
            Assert.True(possible > 100 && impossible > 100, possible + " " + impossible);
        }

        static string[] Random(ref Rng picker, int width, int height, string letters)
        {
            var rows = new string[height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++) rows[y] += letters[picker.Range(letters.Length)];
            return rows;
        }

        /// <summary>这几格上的棋子的每一种排法，一种一种摆在棋盘上；最后放回原来的样子。</summary>
        static IEnumerable<int> Orders(GameState state, int[] cells, int from = 0)
        {
            if (from == cells.Length) { yield return 0; yield break; }
            for (int i = from; i < cells.Length; i++)
            {
                Exchange(state, cells[from], cells[i]);
                foreach (int one in Orders(state, cells, from + 1)) yield return one;
                Exchange(state, cells[from], cells[i]);
            }
        }

        static void Exchange(GameState state, int a, int b)
        {
            if (a != b) BoardActions.Exchange(state, state.Board.Top(a), state.Board.Top(b));
        }
    }
}
