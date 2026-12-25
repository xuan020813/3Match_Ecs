using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>往上走：什么时候走，走到哪里，什么时候走不了。</summary>
    public class ClimbTests
    {
        readonly BoardRunner runner = new BoardRunner();

        GameState Open(string[] main, string[] cover = null, int[] exits = null, int[] births = null, bool refill = false, params Goal[] goals)
            => runner.NewGame(MovingBoard.Config(main, cover, refill: refill, exits: exits, births: births, goals: goals), 1);

        StepResult Press(GameState state) => runner.Step(state, MovingBoard.Press(state));

        static (int From, int To)[] Moves(GameState state) => state.Events.Where(e => e.Kind == EventKind.Moved).Select(e => (e.From, e.To)).ToArray();

        // ---- 每回合一次 ----

        [Fact]
        public void A_frog_trades_places_with_the_one_above_every_turn()
        {
            var state = Open(new[] { "GS", "BS", "FZ" });
            Press(state);
            Assert.Equal(new[] { "GS", "FS", "BZ" }, MovingBoard.Draw(state));
            var moves = state.Events.Where(e => e.Kind == EventKind.Moved).ToArray();
            Assert.Equal(new[] { (4, 2), (2, 4) }, Moves(state));
            Assert.Equal(moves[0].Value, moves[1].Value);   // 两颗换位置是同一批
            Press(state);
            Assert.Equal(new[] { "FS", "GS", "BZ" }, MovingBoard.Draw(state));
            Press(state);   // 到顶了
            Assert.Equal(new[] { "FS", "GS", "BZ" }, MovingBoard.Draw(state));
        }

        /// <summary>这回合往下掉过的不走，下一回合又走。</summary>
        [Fact]
        public void One_that_fell_this_turn_rests()
        {
            var state = Open(new[] { "GSG", "FSF", "fSB", "SxZ" });
            runner.Step(state, PlayerInput.Click(6));   // 左边下面空了，掉下来一格；右边那只没有动过
            Assert.Equal(new[] { ".SF", "GSG", "FSB", "SxZ" }, MovingBoard.Draw(state));
            Press(state);
            Assert.Equal(new[] { ".SF", "FSG", "GSB", "SxZ" }, MovingBoard.Draw(state));
        }

        /// <summary>走完以后连消的，照样算在这回合里；它又跟着落下来，也不会再走一次。</summary>
        [Fact]
        public void It_moves_once_even_when_the_turn_goes_on()
        {
            var state = Open(new[] { "SSSS", "YSSS", "FYYZ" });
            Press(state);   // 黄的换下来，正好连成一行
            Assert.Equal(new[] { (8, 4), (4, 8) }, Moves(state));
            Assert.Equal(3, state.Events.Count(e => e.Kind == EventKind.Died));
            Assert.Equal(new[] { "SSSS", ".SSS", "F..Z" }, MovingBoard.Draw(state));
        }

        /// <summary>看的是回合开始时在哪一格：玩家把它换到下面去的，这回合不走；换到旁边的，换到上面又落回来的，照走。</summary>
        [Theory]
        [InlineData(3, 6, "GSS/FSS/-SS", ".SS/GSS/FSS")]
        [InlineData(3, 4, "GGS/F-S/SSS", ".FS/GGS/SSS")]
        [InlineData(6, 3, "GSS/-SS/FSS", ".SS/FSS/GSS")]
        public void What_counts_is_where_it_stood_when_the_turn_began(int from, int to, string main, string expected)
        {
            var state = Open(main.Split('/'));
            Assert.Equal(Reject.None, runner.Step(state, PlayerInput.Swap(from, to)).Reject);
            Assert.Equal(expected.Split('/'), MovingBoard.Draw(state));
        }

        /// <summary>几只叠着的，上面的先走，下面的跟着走。</summary>
        [Fact]
        public void The_upper_ones_go_first()
        {
            var state = Open(new[] { "GS", "FS", "FZ" });
            Press(state);
            Assert.Equal(new[] { "FS", "FS", "GZ" }, MovingBoard.Draw(state));
        }

        /// <summary>刚从上面掉进来的，这回合不走。</summary>
        [Fact]
        public void One_that_just_came_in_rests()
        {
            var config = MovingBoard.Config(new[] { "|SS", "GSS", "SSS" }, refill: true);
            config.Level.Spawns = new[] { new SpawnWeight(MovingBoard.IndexOf("frog"), 1) };
            var state = runner.NewGame(config, 1);
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(new[] { "FSS", "FSS", "SSS" }, MovingBoard.Draw(state));
            Assert.Empty(Moves(state));
        }

        // ---- 走不走得了 ----

        [Theory]
        [InlineData("S", ".")]   // 换不动的
        [InlineData("x", ".")]
        [InlineData("G", "i")]   // 上面盖着
        [InlineData(".", "l")]   // 空着，但是盖着
        public void A_blocked_frog_stays(string above, string cover)
        {
            var state = Open(new[] { above + "S", "FZ" }, cover: new[] { cover + ".", ".." });
            Press(state);
            Assert.Equal(new[] { above + "S", "FZ" }, MovingBoard.Draw(state));
        }

        [Theory]
        [InlineData("i")]
        [InlineData("l")]
        [InlineData("j")]
        public void A_covered_frog_stays(string cover)
        {
            var state = Open(new[] { "GS", "FZ" }, cover: new[] { "..", cover + "." });
            Press(state);
            Assert.Equal(new[] { "GS", "FZ" }, MovingBoard.Draw(state));
        }

        /// <summary>下落能穿过去的，往上也一次越过去，连着几个桥洞也行。压住了的桥洞、没有格子的地方都过不去。</summary>
        [Fact]
        public void It_goes_through_whatever_a_fall_goes_through()
        {
            var state = Open(new[] { "GS", "HS", "HS", "FZ" });
            Press(state);
            Assert.Equal(new[] { "FS", "HS", "HS", "GZ" }, MovingBoard.Draw(state));

            state = Open(new[] { "GS", "HS", "FZ" }, cover: new[] { "..", "l.", ".." });
            Press(state);
            Assert.Equal(new[] { "FS", "HS", "GZ" }, MovingBoard.Draw(state));

            state = Open(new[] { "GS", "HS", "FZ" }, cover: new[] { "..", "i.", ".." });
            Press(state);
            Assert.Equal(new[] { "GS", "HS", "FZ" }, MovingBoard.Draw(state));

            state = Open(new[] { "GS", " S", "HS", "FZ" });
            Press(state);
            Assert.Equal(new[] { "GS", " S", "HS", "FZ" }, MovingBoard.Draw(state));

            state = Open(new[] { "HS", "FZ" });   // 上面全是桥洞，没有地方去
            Press(state);
            Assert.Equal(new[] { "HS", "FZ" }, MovingBoard.Draw(state));
        }

        /// <summary>不是玩家换的，换到的炸弹不会触发。</summary>
        [Fact]
        public void Trading_places_with_a_bomb_does_not_set_it_off()
        {
            var state = Open(new[] { "*S", "FZ" });
            Press(state);
            Assert.Equal(new[] { "FS", "*Z" }, MovingBoard.Draw(state));
        }

        /// <summary>走上出口的当时就收。上面本来空着的也一样，不会先落回去。</summary>
        [Theory]
        [InlineData("G", "G")]
        [InlineData(".", ".")]
        public void A_frog_that_reaches_the_exit_is_collected(string above, string left)
        {
            var state = Open(new[] { above + "S", "FZ" }, exits: new[] { 0 }, goals: new Goal(MovingBoard.IndexOf("frog"), CountKind.Exited, 1));
            Assert.Equal(Outcome.Won, Press(state).Outcome);
            Assert.Equal(new[] { ".S", left + "Z" }, MovingBoard.Draw(state));
        }

        // ---- 消除指定棋子时 ----

        /// <summary>一轮里消掉几根走几格：空着就走进去，有棋子就换位置，都在下落之前。</summary>
        [Fact]
        public void A_bird_climbs_once_for_each_feather()
        {
            var state = Open(new[] { "SSSY", "SSSG", "-rrB", "SSSW" });
            runner.Step(state, PlayerInput.Click(8));   // 横火箭把蓝的也打掉了
            Assert.Equal(new[] { (15, 11), (11, 7), (7, 11) }, Moves(state));
            Assert.True(FirstIndex(state, EventKind.Moved) < FirstIndex(state, EventKind.Fell));
            Assert.Equal(new[] { "SSS.", "SSSW", "...Y", "SSSG" }, MovingBoard.Draw(state));
        }

        static int FirstIndex(GameState state, EventKind kind) => Enumerable.Range(0, state.Events.Count).First(i => state.Events[i].Kind == kind);

        /// <summary>上一轮的不留到下一轮。</summary>
        [Fact]
        public void Only_feathers_of_this_round_count()
        {
            var state = Open(new[] { "SSY", "|SG", "rSB", "SSW", "|ZS" });
            runner.Step(state, PlayerInput.Click(3));
            Assert.Equal(new[] { (11, 8), (8, 11) }, Moves(state));
            Press(state);
            Assert.Empty(Moves(state));
        }

        /// <summary>只有最上面那一只走。它走不动，那一根就作废，不让给下一只，哪怕下一只上面正好空着。</summary>
        [Fact]
        public void Only_the_highest_bird_climbs()
        {
            var state = Open(new[] { "SSSG", "SSSW", "-rSB", "SSSW" });
            runner.Step(state, PlayerInput.Click(8));
            Assert.Equal(new[] { (7, 3), (3, 7) }, Moves(state));

            state = Open(new[] { "SSSS", "SSSW", "-rSB", "SSSW" });
            runner.Step(state, PlayerInput.Click(8));
            Assert.Empty(Moves(state));
        }

        /// <summary>被盖着的不算，轮到下面那一只。</summary>
        [Fact]
        public void A_covered_bird_is_passed_over()
        {
            var state = Open(new[] { "SSG", "SSW", "SSG", "SSW", "-rS" }, cover: new[] { "...", "..i", "...", "...", "..." });
            runner.Step(state, PlayerInput.Click(12));
            Assert.Equal(new[] { (11, 8), (8, 11) }, Moves(state));
        }

        [Fact]
        public void Other_pieces_that_die_do_not_move_it()
        {
            var state = Open(new[] { "SSG", "-RW" });
            runner.Step(state, PlayerInput.Click(3));
            Assert.Empty(Moves(state));
        }

        /// <summary>打完 → 走 → 收 → 补：走到出口的先收走，补出来的盖掉一根羽毛，又推着它自己走一格。</summary>
        [Fact]
        public void Climbing_exit_and_birth_follow_each_other()
        {
            var state = Open(new[] { "SGS", "SWS", "-rS", "GSS", "rSS" }, exits: new[] { 1 }, births: new[] { 12 }, goals: new Goal(MovingBoard.IndexOf("bird"), CountKind.Exited, 5));
            runner.Step(state, PlayerInput.Click(6));
            var kinds = state.Events.Where(e => e.Kind == EventKind.Moved || e.Kind == EventKind.Exited || e.Kind == EventKind.Released).Select(e => (e.Kind, e.To));
            Assert.Equal(new[] { (EventKind.Moved, 1), (EventKind.Moved, 4), (EventKind.Exited, 1), (EventKind.Released, 12), (EventKind.Moved, 9), (EventKind.Moved, 12) }, kinds);
        }

        // ---- 棋子文件 ----

        static IReadOnlyList<string> ErrorsOf(string climb, string more = "\"可交换\": {}, ")
            => PieceFile.Check("{ \"名字\": \"鸟\", \"占格\": \"1x1\", \"层\": \"棋子层\", \"组件\": { " + more + "\"往上走\": " + climb + " } }", "a", MovingBoard.Pieces);

        [Fact]
        public void The_named_piece_goes_with_the_time_it_belongs_to()
        {
            Assert.Empty(ErrorsOf("{ \"什么时候走\": \"每回合一次\" }"));
            Assert.Empty(ErrorsOf("{ \"什么时候走\": \"消除指定棋子时\", \"指定棋子\": \"feather\" }"));
            Assert.Contains("就要选「指定棋子」", Assert.Single(ErrorsOf("{ \"什么时候走\": \"消除指定棋子时\" }")));
            Assert.Contains("就不能再选「指定棋子」", Assert.Single(ErrorsOf("{ \"什么时候走\": \"每回合一次\", \"指定棋子\": \"feather\" }")));
            Assert.Contains("「往上走」需要「可交换」", Assert.Single(ErrorsOf("{ \"什么时候走\": \"每回合一次\" }", "")));
        }
    }
}
