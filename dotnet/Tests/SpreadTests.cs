using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>蔓延：什么时候长，长到哪里。</summary>
    public class SpreadTests
    {
        readonly BoardRunner runner = new BoardRunner();

        GameState Open(string[] main, string[] cover = null, ulong seed = 1, string[] ground = null, params Goal[] goals)
            => runner.NewGame(MovingBoard.Config(main, cover, ground, goals: goals), seed);

        StepResult Press(GameState state) => runner.Step(state, MovingBoard.Press(state));

        static GameEvent[] Grown(GameState state) => state.Events.Where(e => e.Kind == EventKind.Released).ToArray();

        // ---- 长到哪里 ----

        /// <summary>每回合长一颗，原来的是被顶替的：不算收集到，算死亡。开局不长。</summary>
        [Fact]
        public void One_neighbour_turns_into_it_every_turn()
        {
            var state = Open(new[] { "RSS", "MSZ" }, goals: new Goal(0, CountKind.Cleared, 1));
            var bamboo = state.Board.Top(3);
            Assert.Equal(new[] { "RSS", "MSZ" }, MovingBoard.Draw(state));
            Press(state);
            Assert.Equal(new[] { "MSS", "MSZ" }, MovingBoard.Draw(state));
            var grown = Assert.Single(Grown(state));
            Assert.Equal((bamboo, 3, 0), (grown.Other, grown.From, grown.To));
            Assert.Equal(grown.Value, state.Events.Single(e => e.Kind == EventKind.Died).Value);
            Assert.Equal(1, state.Goals[0].Left);
        }

        /// <summary>上下有得长就不看左右；上下没有了才轮到左右。</summary>
        [Fact]
        public void Up_and_down_come_before_left_and_right()
        {
            var seen = new HashSet<int>();
            for (ulong seed = 1; seed <= 20; seed++)
            {
                var state = Open(new[] { "SRS", "GMB", "SYZ" }, seed: seed);
                Press(state);
                seen.Add(Assert.Single(Grown(state)).To);
            }
            Assert.Equal(new[] { 1, 7 }, seen.OrderBy(cell => cell));

            seen.Clear();
            for (ulong seed = 1; seed <= 20; seed++)
            {
                var state = Open(new[] { "SSS", "GMB", "SSZ" }, seed: seed);
                Press(state);
                seen.Add(Assert.Single(Grown(state)).To);
            }
            Assert.Equal(new[] { 3, 5 }, seen.OrderBy(cell => cell));
        }

        /// <summary>不管有几颗，全盘一回合只长一颗，也只抽一次随机数。</summary>
        [Fact]
        public void The_whole_board_grows_one()
        {
            var state = Open(new[] { "RSGSB", "MSMSM", "SSSSZ" });
            var rng = state.Rng;
            Press(state);
            Assert.Single(Grown(state));
            rng.Range(3);
            Assert.Equal(rng.State, state.Rng.State);
        }

        /// <summary>只换普通棋子：炸弹、羽毛、乌龟、箱子、盖着的都不换，空格也不长。没有得换就不抽随机数。</summary>
        [Theory]
        [InlineData("*", ".")]
        [InlineData("r", ".")]
        [InlineData("T", ".")]
        [InlineData("x", ".")]
        [InlineData("R", "i")]
        [InlineData("R", "l")]
        [InlineData(".", ".")]
        public void Only_plain_uncovered_pieces_are_taken(string neighbour, string cover)
        {
            var state = Open(new[] { "SSS", "M" + neighbour + "Z", "SSS" }, cover: new[] { "...", "." + cover + ".", "..." });
            ulong before = state.Rng.State;
            Press(state);
            Assert.Empty(Grown(state));
            Assert.Equal(before, state.Rng.State);
        }

        /// <summary>它自己被盖着，照样长。</summary>
        [Fact]
        public void A_covered_one_still_spreads()
        {
            var state = Open(new[] { "RSS", "MSZ" }, cover: new[] { "...", "i.." });
            Press(state);
            Assert.Single(Grown(state));
        }

        // ---- 什么时候不长 ----

        /// <summary>这回合打掉过一颗，别处的也不长；下一回合又长。</summary>
        [Fact]
        public void Losing_one_stops_all_of_them_for_the_turn()
        {
            var state = Open(new[] { "SRSMG", "RBRSS", "SMSSZ" });
            runner.Step(state, PlayerInput.Swap(1, 6));   // 三个红的消掉，溅射打掉下面那颗竹子
            Assert.Equal(new[] { "S.SMG", "...SS", "SBSSZ" }, MovingBoard.Draw(state));
            Assert.Empty(Grown(state));
            Press(state);
            Assert.Equal(new[] { 4 }, Grown(state).Select(e => e.To));
        }

        /// <summary>第一次下落以后，连消里才打掉的，这回合已经长过了。</summary>
        [Fact]
        public void Losing_one_later_in_the_turn_comes_too_late()
        {
            var state = Open(new[] { "SSRSSG", "RRxMSM", "SSSSSZ" });
            With(s => Lifecycle.Leave(s, s.Board.Top(8))).Step(state, MovingBoard.Press(state));   // 箱子没了，红的落下来连成一行，溅射打掉旁边的竹子
            Assert.Equal(new[] { "SS.SSM", "....SM", "SSSSSZ" }, MovingBoard.Draw(state));
            Assert.Equal(new[] { 5 }, Grown(state).Select(e => e.To));
            Assert.Contains(state.Events, e => e.Kind == EventKind.Died && e.To == 9);
        }

        /// <summary>被顶替掉的也算少了一颗。</summary>
        [Fact]
        public void Being_replaced_counts_as_a_loss()
        {
            var state = Open(new[] { "SRSMG", "SMSSZ" });
            int stone = TestBoard.IndexOf("stone");
            With(s => BoardActions.Release(s, Entity.None, 6, stone, 6)).Step(state, MovingBoard.Press(state));   // 左边那颗竹子
            Assert.Contains(Grown(state), e => e.Piece == stone);
            Assert.DoesNotContain(Grown(state), e => e.Piece == MovingBoard.IndexOf("bamboo"));
        }

        /// <summary>第一次「一轮打完」时做一件事，在还没有下落的时候。</summary>
        static BoardRunner With(Action<GameState> once) => new BoardRunner(GameSystems.Reactions.Append(new Once { Do = once }).ToArray());

        sealed class Once : IOnAttacksDone
        {
            public Action<GameState> Do;

            void IOnAttacksDone.OnAttacksDone(GameState state)
            {
                var act = Do;
                Do = null;
                act?.Invoke(state);
            }
        }

        // ---- 先后 ----

        /// <summary>传送带先送，再长：换掉的是送过来的那一颗。</summary>
        [Fact]
        public void Belts_go_before_it_grows()
        {
            var state = Open(new[] { "SSSS", "GBMS", "SZSS" }, ground: new[] { "....", ">>..", "...." });
            var green = state.Board.Top(4);
            Press(state);
            Assert.Equal(new[] { "SSSS", "BMMS", "SZSS" }, MovingBoard.Draw(state));
            Assert.Contains(state.Events, e => e.Kind == EventKind.Died && e.Entity == green);
        }

        [Fact]
        public void It_must_be_a_single_cell_piece_on_the_main_layer()
        {
            IReadOnlyList<string> Errors(string size, string layer) => PieceFile.Check("{ \"名字\": \"竹\", \"占格\": \"" + size + "\", \"层\": \"" + layer + "\", \"组件\": { \"蔓延\": {} } }", "a", MovingBoard.Pieces);
            Assert.Empty(Errors("1x1", "棋子层"));
            Assert.Contains("「蔓延」只支持棋子层上占 1x1 的棋子", Assert.Single(Errors("2x2", "棋子层")));
            Assert.Contains("「蔓延」只支持棋子层上占 1x1 的棋子", Assert.Single(Errors("1x1", "覆盖层")));
        }
    }
}
