using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>传送：哪几格连成一条，什么时候整条不动，只送指定棋子的怎么挡住别的。</summary>
    public class BeltTests
    {
        readonly BoardRunner runner = new BoardRunner();

        GameState Open(string[] main, string[] ground, string[] cover = null, string[] groups = null, bool refill = false, int[] exits = null, int[] births = null, params Goal[] goals)
            => runner.NewGame(MovingBoard.Config(main, cover, ground, refill, exits: exits, births: births, goals: goals, groups: groups), 1);

        StepResult Press(GameState state) => runner.Step(state, MovingBoard.Press(state));

        static (int From, int To)[] Moves(GameState state) => state.Events.Where(e => e.Kind == EventKind.Moved).Select(e => (e.From, e.To)).ToArray();

        static string CoversOf(GameState state) => string.Concat(Enumerable.Range(0, state.Board.CellCount).Select(cell => state.Board.At(Layer.Cover, cell).IsNone ? '.' : '#'));

        // ---- 送一格 ----

        /// <summary>整条一起动，最后一格的回到第一格，都是同一批。什么都没掉也照样送。</summary>
        [Fact]
        public void Everything_moves_one_cell_and_the_last_goes_back_to_the_start()
        {
            var state = Open(new[] { "RBGZ" }, new[] { ">>>." });
            Assert.Equal(new[] { "RBGZ" }, MovingBoard.Draw(state));   // 开局不送
            Press(state);
            Assert.Equal(new[] { "GRBZ" }, MovingBoard.Draw(state));
            Assert.Equal(new[] { (0, 1), (1, 2), (2, 0) }, Moves(state));
            Assert.Single(state.Events.Where(e => e.Kind == EventKind.Moved).Select(e => e.Value).Distinct());
            Press(state);
            Press(state);
            Assert.Equal(new[] { "RBGZ" }, MovingBoard.Draw(state));
        }

        [Fact]
        public void A_loop_goes_round()
        {
            var state = Open(new[] { "RGS", "BYZ" }, new[] { ">v.", "^<." });
            Press(state);
            Assert.Equal(new[] { "BRS", "YGZ" }, MovingBoard.Draw(state));
        }

        /// <summary>空着的位置也跟着往前。</summary>
        [Fact]
        public void Empty_places_move_along()
        {
            var state = Open(new[] { "R.GZ" }, new[] { ">>>." });
            Press(state);
            Assert.Equal(new[] { "GR.Z" }, MovingBoard.Draw(state));
        }

        [Fact]
        public void A_match_it_makes_belongs_to_the_same_turn()
        {
            var state = Open(new[] { "SRSS", "RBRZ", "SSSS" }, new[] { ".v..", ".^..", "...." });
            Press(state);
            Assert.Equal(new[] { "S.SS", ".B.Z", "SSSS" }, MovingBoard.Draw(state));
            Assert.Equal(3, state.Events.Count(e => e.Kind == EventKind.Died));
        }

        // ---- 整条不动 ----

        [Theory]
        [InlineData("RxGZ", "....")]   // 有一颗搬不动
        [InlineData("RBGZ", ".i..")]   // 有一颗被压住
        [InlineData("R.GZ", ".i..")]   // 空着，可是压着东西，进不去
        [InlineData("RBGZ", ".jl.")]   // 跟着走的冰送过去，那里已经盖着树叶
        public void One_that_cannot_move_stops_the_whole_belt(string main, string cover)
        {
            var state = Open(new[] { main }, new[] { ">>>." }, cover: new[] { cover });
            Press(state);
            Assert.Equal(new[] { main }, MovingBoard.Draw(state));
            Assert.Empty(Moves(state));
        }

        [Fact]
        public void Wide_pieces_stop_it_too()
        {
            var state = Open(new[] { "Ro.Z", "S..S" }, new[] { ">>>.", "...." });
            Press(state);
            Assert.Empty(Moves(state));
        }

        /// <summary>树叶留在原格，下面的照样送走；跟着走的冰一起走。</summary>
        [Fact]
        public void Covers_stay_or_follow_as_they_do_in_a_fall()
        {
            var state = Open(new[] { "RBGZ" }, new[] { ">>>." }, cover: new[] { "l..." });
            Press(state);
            Assert.Equal((new[] { "GRBZ" }[0], "#..."), (MovingBoard.Draw(state)[0], CoversOf(state)));

            state = Open(new[] { "RBGZ" }, new[] { ">>>." }, cover: new[] { "jj.." });
            Press(state);
            Assert.Equal(("GRBZ", ".##."), (MovingBoard.Draw(state)[0], CoversOf(state)));
            Assert.Equal(new[] { (0, 1), (0, 1), (1, 2), (1, 2), (2, 0) }, Moves(state));
        }

        // ---- 连成一条 ----

        /// <summary>组号不一样就是两条，各走各的，一条不动不影响另一条。</summary>
        [Fact]
        public void Numbers_tell_neighbouring_belts_apart()
        {
            var state = Open(new[] { "RBGYZ" }, new[] { ">>>>." }, groups: new[] { "1122." });
            Press(state);
            Assert.Equal(new[] { "BRYGZ" }, MovingBoard.Draw(state));

            state = Open(new[] { "RxGYZ" }, new[] { ">>>>." }, groups: new[] { "1122." });
            Press(state);
            Assert.Equal(new[] { "RxYGZ" }, MovingBoard.Draw(state));
        }

        /// <summary>写了组号的，中间缺一节就整条不动；没有写的，断开以后就是两条。</summary>
        [Fact]
        public void A_numbered_belt_with_a_missing_link_stops()
        {
            foreach (var (group, expected) in new[] { ("11111.", "RBGYPZ"), ("......", "BRGPYZ") })
            {
                var state = Open(new[] { "RBGYPZ" }, new[] { ">>>>>." }, groups: new[] { group });
                Lifecycle.Leave(state, state.Board.At(Layer.Ground, 2));
                Press(state);
                Assert.Equal(new[] { expected }, MovingBoard.Draw(state));
            }
        }

        [Fact]
        public void A_belt_that_two_others_feed_does_not_move()
        {
            var state = Open(new[] { "RBGZ", "SYSS" }, new[] { ">>>.", ".^.." });
            Press(state);
            Assert.Empty(Moves(state));
        }

        // ---- 只送指定的 ----

        /// <summary>奖杯在覆盖层，跟着奖杯架走；没有奖杯的位置空着，也往前。</summary>
        [Fact]
        public void A_rack_carries_only_its_own_piece()
        {
            var state = Open(new[] { "...Z" }, new[] { ")))." }, cover: new[] { "J.J." });
            Press(state);
            Assert.Equal("##..", CoversOf(state));
            Press(state);
            Assert.Equal(".##.", CoversOf(state));

            state = Open(new[] { "...Z" }, new[] { ")))." }, cover: new[] { "J.i." });   // 混进了别的
            Press(state);
            Assert.Equal("#.#.", CoversOf(state));
        }

        /// <summary>空着的奖杯架谁也进不去：直着落不进去，也不从上面穿过去；斜着滑不进去；也不在这里补充。下面空着的从旁边补。</summary>
        [Fact]
        public void Nothing_falls_or_drops_into_a_rack()
        {
            string[] rack = { "...", ")..", "..." };
            Assert.Equal(new[] { "RSS", ".SS", ".SS" }, MovingBoard.Draw(Open(new[] { "RSS", ".SS", ".SS" }, rack)));
            Assert.Equal(new[] { "SRS", ".SS", "SSS" }, MovingBoard.Draw(Open(new[] { "SRS", ".SS", "SSS" }, rack)));
            Assert.Equal(new[] { "S.S", "RSS", "SSS" }, MovingBoard.Draw(Open(new[] { "SRS", ".SS", "SSS" }, null)));   // 没有奖杯架就滑得进去
            Assert.Equal(new[] { ".SS", ".RS", "GSS" }, MovingBoard.Draw(Open(new[] { "RSS", ".GS", ".SS" }, rack)));

            var state = Open(new[] { "...", "...", "..." }, new[] { "(..", "...", "..." }, refill: true);
            Assert.True(state.Board.Top(0).IsNone);
            Assert.All(Enumerable.Range(1, 8), cell => Assert.False(state.Board.Top(cell).IsNone));
        }

        /// <summary>奖杯打掉以后，那一格照样不让进。</summary>
        [Fact]
        public void The_rack_still_keeps_others_out_when_the_trophy_is_gone()
        {
            var state = Open(new[] { "GSZ", ".SS", "SSS" }, new[] { "...", ")..", "..." }, cover: new[] { "...", "J..", "..." });
            Lifecycle.Die(state, state.Board.Top(3));
            Press(state);
            Assert.Equal(new[] { "GSZ", ".SS", "SSS" }, MovingBoard.Draw(state));
        }

        [Fact]
        public void Climbing_and_birth_stay_out_of_a_rack()
        {
            var state = Open(new[] { ".S", "FZ" }, new[] { "A.", ".." });
            Press(state);
            Assert.Empty(Moves(state));

            state = Open(new[] { "WS.", "Z.S" }, new[] { "..A", "..." }, exits: new[] { 0 }, births: new[] { 2 }, goals: new Goal(MovingBoard.IndexOf("bird"), CountKind.Exited, 5));
            Press(state);
            Assert.DoesNotContain(state.Events, e => e.Kind == EventKind.Released);
        }

        // ---- 先后 ----

        /// <summary>往上走的先，只送指定棋子的其次，都送的最后；刚走上来的接着被送走。出口在送完以后才看。</summary>
        [Fact]
        public void Climbers_go_first_then_racks_then_belts()
        {
            var state = Open(new[] { "BGSZ", "FSSS", "..SS" }, new[] { ">>..", "....", ")).." }, cover: new[] { "....", "....", "J..." }, exits: new[] { 0, 1 });
            Press(state);
            Assert.Equal(new[] { (4, 0), (0, 4), (8, 9), (0, 1), (1, 0) }, Moves(state));
            Assert.Equal(new[] { 1 }, state.Events.Where(e => e.Kind == EventKind.Exited).Select(e => e.To));
        }

        // ---- 文件 ----

        static IReadOnlyList<string> PieceErrors(string belt, string layer = "地面层", string size = "1x1")
            => PieceFile.Check("{ \"名字\": \"带\", \"占格\": \"" + size + "\", \"层\": \"" + layer + "\", \"组件\": { \"方向-四向\": {}, \"传送\": " + belt + " } }", "belt", MovingBoard.Pieces);

        [Fact]
        public void The_piece_file_is_checked()
        {
            Assert.Empty(PieceErrors("{}"));
            Assert.Empty(PieceErrors("{ \"只送哪种棋子\": \"trophy\" }"));
            Assert.Contains("现在只能选覆盖层上占 1x1 的棋子，水果不行", Assert.Single(PieceErrors("{ \"只送哪种棋子\": \"fruit\" }")));
            Assert.Contains("只能给地面层上占 1x1 的棋子加", Assert.Single(PieceErrors("{}", layer: "棋子层")));
            Assert.Contains("只能给地面层上占 1x1 的棋子加", Assert.Single(PieceErrors("{}", size: "2x2")));
        }

        static List<string> LevelErrors(string main, string ground)
        {
            string Belt(string letter, string piece, string direction, int group) => "\"" + letter + "\": { \"棋子\": \"" + piece + "\", \"组号\": " + group + ", \"开局朝向\": \"" + direction + "\" }, ";
            var errors = new List<string>();
            LevelFile.Read("{ \"名字\": \"a\", \"步数\": 1, \"颜色\": [\"红\"], \"补充\": { \"fruit\": 1 }, \"图例\": { "
                + Belt(">", "belt", "右", 1) + Belt("}", "belt", "右", 2) + Belt("^", "belt", "上", 1) + Belt(")", "rack", "右", 3) + "\"o\": \"block\", \"R\": \"fruit\" }, "
                + "\"棋盘\": [" + Rows(main) + "], \"地面\": [" + Rows(ground) + "] }", "test", MovingBoard.Pieces, errors);
            return errors;
        }

        static string Rows(string grid) => string.Join(", ", grid.Split('/').Select(row => "\"" + row + "\""));

        [Theory]
        [InlineData("RRR/RRR", ">>./...")]
        [InlineData("RRR/RRR", ">}}/...")]
        [InlineData("R../RRR", ".))/...")]
        public void Belts_that_join_up_are_read(string main, string ground) => Assert.Empty(LevelErrors(main, ground));

        [Theory]
        [InlineData("RRR/RRR", ">.>/...", 2, "开始的「传送」连不成一条")]    // 同一个组号，中间断了
        [InlineData("RRR/RRR", ">>./.^.", 2, "开始的「传送」连不成一条")]    // 有一格两边都接进来
        [InlineData("R?./RRR", ".))/...", 1, "第 1 行第 2 格只容得下奖杯，棋盘里要写成 .")]
        [InlineData("R.R/RRR", ".))/...", 1, "第 1 行第 3 格只容得下奖杯，不能放水果")]
        [InlineData("Ro./R..", ".../.).", 1, "第 2 行第 2 格只容得下奖杯，不能放障碍")]
        public void Belts_that_do_not_are_explained(string main, string ground, int count, string expected)
        {
            var errors = LevelErrors(main, ground);
            Assert.Equal(count, errors.Count);
            Assert.Contains(errors, error => error.Contains(expected));
        }
    }
}
