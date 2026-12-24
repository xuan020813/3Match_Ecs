using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>到出口收集：什么时候收，收走以后补在哪里。</summary>
    public class ExitTests
    {
        readonly BoardRunner runner = new BoardRunner();

        static Goal Exited(string id, int count) => new Goal(MovingBoard.IndexOf(id), CountKind.Exited, count);

        GameState Open(string[] main, int[] exits, string[] cover = null, string[] ground = null, int[] births = null, int moves = 10, bool refill = false, params Goal[] goals)
            => runner.NewGame(MovingBoard.Config(main, cover, ground, refill, moves, exits: exits, births: births, goals: goals), 1);

        StepResult Press(GameState state) => runner.Step(state, MovingBoard.Press(state));

        static int[] Exits(GameState state) => state.Events.Where(e => e.Kind == EventKind.Exited).Select(e => e.To).ToArray();
        static int[] Births(GameState state) => state.Events.Where(e => e.Kind == EventKind.Released).Select(e => e.To).ToArray();

        // ---- 什么时候收 ----

        [Fact]
        public void A_turtle_that_falls_onto_the_exit_leaves_and_counts_once()
        {
            var state = Open(new[] { "TSS", "GSS", "GRG", "RGR", "SSS" }, new[] { 9 }, goals: Exited("turtle", 2));
            var turtle = state.Board.Top(0);
            runner.Step(state, PlayerInput.Swap(9, 10));   // 三个绿的竖着连上，乌龟一路落到底
            Assert.Equal(new[] { ".SS", ".SS", ".RG", ".RR", "SSS" }, MovingBoard.Draw(state));
            var told = state.Events.Where(e => e.Entity == turtle && e.Kind != EventKind.Fell).Select(e => e.Kind);
            Assert.Equal(new[] { EventKind.Exited, EventKind.GoalChanged, EventKind.Left }, told);   // 不是死亡
            Assert.Equal(1, state.Goals[0].Left);
        }

        /// <summary>换到出口上，当场就收：下面那一行消掉了，它也不会先落下去。</summary>
        [Fact]
        public void A_turtle_swapped_onto_the_exit_leaves_before_it_falls_on()
        {
            var state = Open(new[] { "SRS", "RTR", "SSS" }, new[] { 1 });
            var turtle = state.Board.Top(4);
            runner.Step(state, PlayerInput.Swap(4, 1));
            Assert.Equal(new[] { 1 }, Exits(state));
            Assert.DoesNotContain(state.Events, e => e.Kind == EventKind.Fell && e.Entity == turtle);
            Assert.Equal(new[] { "S.S", "...", "SSS" }, MovingBoard.Draw(state));
        }

        [Fact]
        public void Only_pieces_that_look_for_the_exit_are_taken()
        {
            var state = Open(new[] { "TRZ" }, new[] { 1 });
            Press(state);
            Assert.Equal(new[] { "TRZ" }, MovingBoard.Draw(state));
        }

        /// <summary>盖着东西就不收，打掉以后才收。</summary>
        [Theory]
        [InlineData("i")]
        [InlineData("l")]
        [InlineData("j")]
        public void A_covered_turtle_stays(string cover)
        {
            var state = Open(new[] { "TZS" }, new[] { 0 }, cover: new[] { cover + ".." });
            Press(state);
            Assert.Equal("TZS", MovingBoard.Draw(state)[0]);
            Lifecycle.Leave(state, state.Board.Top(0));
            Press(state);
            Assert.Equal(".ZS", MovingBoard.Draw(state)[0]);
        }

        /// <summary>开局就在出口上的先留着，第一次操作时才收，目标才数得到。开局自己消了一组，也不收。</summary>
        [Fact]
        public void One_that_starts_on_the_exit_waits_for_the_first_action()
        {
            var state = Open(new[] { "TZ.", "RRR" }, new[] { 0, 3 }, goals: Exited("turtle", 1));
            Assert.Equal(new[] { ".Z.", "T.." }, MovingBoard.Draw(state));
            Assert.Equal(1, state.Goals[0].Left);
            Assert.Equal(Outcome.Won, Press(state).Outcome);
        }

        /// <summary>同一列叠着的，走一个落一个，中间没有新的匹配，也在同一步里全部收走；这正好是最后一步，也算赢。</summary>
        [Fact]
        public void A_stack_leaves_one_after_another_in_the_same_action()
        {
            var state = Open(new[] { "TSS", "TSS", "TSS", "TSS", "SSZ" }, new[] { 9 }, moves: 1, goals: Exited("turtle", 4));
            var result = Press(state);
            Assert.Equal(new[] { 9, 9, 9, 9 }, Exits(state));
            Assert.Equal((Outcome.Won, 0), (result.Outcome, result.MovesLeft));
        }

        /// <summary>第二轮匹配以后才落到出口的，也不用等到下一步。</summary>
        [Fact]
        public void One_that_arrives_during_a_cascade_leaves_in_the_same_action()
        {
            var state = Open(new[] { "TSR", "RRf", "SSx" }, new[] { 3 }, moves: 1, goals: Exited("turtle", 1));
            var result = runner.Step(state, PlayerInput.Click(5));   // 只飞的那颗走了，红的落下来连成一行，乌龟再落下去
            Assert.Equal(new[] { 3 }, Exits(state));
            Assert.Equal(Outcome.Won, result.Outcome);
        }

        // ---- 挨打 ----

        /// <summary>它自己打不坏，也不挡着地面。</summary>
        [Fact]
        public void A_blast_goes_through_it_to_the_ground()
        {
            var state = Open(new[] { "*TS" }, new int[0], ground: new[] { ".ss" });
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(".TS", MovingBoard.Draw(state)[0]);
            Assert.Equal((1, 2), (TestBoard.GroundAt(state, 1), TestBoard.GroundAt(state, 2)));
        }

        // ---- 补一只 ----

        /// <summary>目标还差的比场上有的多，才补。</summary>
        [Theory]
        [InlineData(3, 1)]
        [InlineData(2, 0)]
        [InlineData(1, 0)]
        [InlineData(0, 0)]
        public void A_new_one_is_born_only_while_the_goal_needs_more_than_there_are(int goal, int born)
        {
            var state = Open(new[] { "WSZ", "S.S", "SWS" }, new[] { 0 }, births: new[] { 4 }, goals: goal == 0 ? new Goal[0] : new[] { Exited("bird", goal) });
            Press(state);
            Assert.Equal(new[] { 0 }, Exits(state));
            Assert.Equal(born, Births(state).Length);
            Assert.Equal(new[] { ".SZ", born == 1 ? "SWS" : "S.S", "SWS" }, MovingBoard.Draw(state));
        }

        /// <summary>收走一只只补一只，哪怕目标差得更多；不补的那种就是不补。</summary>
        [Fact]
        public void Each_one_taken_is_replaced_by_one()
        {
            var state = Open(new[] { "WTZ", "SSS", "..." }, new[] { 0, 1 }, births: new[] { 6, 7, 8 }, goals: new[] { Exited("bird", 9), Exited("turtle", 9) });
            Press(state);
            Assert.Equal(new[] { 0, 1 }, Exits(state));
            Assert.Single(Births(state));
            Assert.Equal(1, MovingBoard.Draw(state)[2].Count(letter => letter == 'W'));
        }

        /// <summary>先挑空格和普通棋子，再挑羽毛，最后才挑能触发的；前面的有一格就不看后面的。</summary>
        [Theory]
        [InlineData("SSr*G", new[] { 4 })]
        [InlineData("SSr*.", new[] { 4 })]
        [InlineData("GSr*.", new[] { 0, 4 })]
        [InlineData("SSr*T", new[] { 2 })]
        [InlineData("SST*x", new[] { 3 })]
        public void Cells_are_chosen_from_the_first_tier_that_has_any(string births, int[] expected)
        {
            var seen = new HashSet<int>();
            for (ulong seed = 1; seed <= 20; seed++)
            {
                var state = runner.NewGame(MovingBoard.Config(new[] { births, "SSSSS", "WSSSZ" }, exits: new[] { 10 }, births: new[] { 0, 1, 2, 3, 4 }, goals: new[] { Exited("bird", 5) }), seed);
                Press(state);
                seen.Add(Assert.Single(Births(state)));
            }
            Assert.Equal(expected, seen.OrderBy(cell => cell));
        }

        /// <summary>盖着东西的棋子不能顶替；空着的格子，上面盖着东西也能补。</summary>
        [Theory]
        [InlineData("GR", "i.", 1)]
        [InlineData(".x", "i.", 0)]
        public void Covered_pieces_are_left_alone_but_covered_empty_cells_are_not(string births, string cover, int expected)
        {
            var state = Open(new[] { births + "SS", "SSWZ" }, new[] { 6 }, cover: new[] { cover + "..", "...." }, births: new[] { 0, 1 }, goals: Exited("bird", 5));
            Press(state);
            Assert.Equal(new[] { expected }, Births(state));
        }

        /// <summary>没有地方就先欠着，以后哪一步空出来了再补；欠着的也是局面的一部分。</summary>
        [Fact]
        public void One_that_cannot_be_born_yet_is_owed()
        {
            var state = Open(new[] { "WS*", "ZxS" }, new[] { 0 }, births: new[] { 4 }, goals: Exited("bird", 5));
            ulong before = state.Rng.State;
            Press(state);
            Assert.Equal(new[] { 0 }, Exits(state));
            Assert.Empty(Births(state));
            Assert.Equal(before, state.Rng.State);   // 没有地方就不抽随机数
            ulong owing = state.Checksum();
            state.Owed.Clear();
            Assert.NotEqual(owing, state.Checksum());
            state.Owed.Add(MovingBoard.IndexOf("bird"));

            Press(state);
            Assert.Empty(Births(state));
            Lifecycle.Leave(state, state.Board.Top(4));
            Press(state);
            Assert.Equal(new[] { 4 }, Births(state));
            Press(state);
            Assert.Empty(Births(state));   // 补过就不欠了
        }

        /// <summary>被顶替的炸弹照样爆炸，都算在这一轮里。</summary>
        [Fact]
        public void A_replaced_bomb_still_goes_off()
        {
            var state = Open(new[] { "WS*x", "ZSSS" }, new[] { 0 }, births: new[] { 2 }, goals: Exited("bird", 5));
            Press(state);
            Assert.Equal(new[] { ".SWx", "ZSSS" }, MovingBoard.Draw(state));
            Assert.Equal(8, TestBoard.HealthAt(state, 3, 0));
        }

        // ---- 关卡文件 ----

        static List<string> ErrorsOf(string piece, int count, string marks)
        {
            var errors = new List<string>();
            LevelFile.Read("{ \"名字\": \"a\", \"步数\": 1, \"颜色\": [\"红\"], \"补充\": {}, \"图例\": { \"T\": \"turtle\", \"W\": \"bird\", \"R\": \"fruit\" }, "
                + "\"目标\": [{ \"棋子\": \"" + piece + "\", \"计\": \"到出口\", \"数量\": " + count + " }], " + marks + "\"棋盘\": [\"TWR\"] }", "test", MovingBoard.Pieces, errors);
            return errors;
        }

        [Theory]
        [InlineData("fruit", 1, "\"出口\": [\"#..\"], ", "水果没有「到出口收集」")]
        [InlineData("turtle", 1, "", "就要在「出口」里至少标一格")]
        [InlineData("bird", 2, "\"出口\": [\"#..\"], ", "目标要 2 个小鸟，盘面上只有 1 个，收走以后要补，就要在「出生格」里至少标一格")]
        public void A_goal_that_nobody_can_reach_is_refused(string piece, int count, string marks, string expected)
            => Assert.Contains(expected, Assert.Single(ErrorsOf(piece, count, marks)));

        [Theory]
        [InlineData("turtle", 1, "\"出口\": [\"#..\"], ")]
        [InlineData("bird", 1, "\"出口\": [\"#..\"], ")]
        [InlineData("bird", 2, "\"出口\": [\"#..\"], \"出生格\": [\"..#\"], ")]
        public void A_goal_that_can_be_reached_is_read(string piece, int count, string marks) => Assert.Empty(ErrorsOf(piece, count, marks));
    }
}
