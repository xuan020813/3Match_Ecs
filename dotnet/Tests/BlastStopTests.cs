using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>「阻挡爆炸」：橡子挡住从来源出发的直线，后面的格不再挨打。</summary>
    public class BlastStopTests
    {
        static ComponentValue Set<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);
        static readonly ComponentValue Click = Set(new Trigger { OnClick = YesNo.Yes });

        static ComponentValue Stops(BlastShapes shapes) => Set(new BlastStop { Shapes = shapes });
        static ComponentValue Blast(AreaShape shape, int size = 1) => Set(new Explosion { Area = new Area(shape, size), Damage = 1, Count = 1 });

        static readonly PieceDef Acorn = GroupBoard.Piece("acorn", "橡子", GroupBoard.Health(1), Set<Swappable>(), Set<Fallable>(), Stops(BlastShapes.Line | BlastShapes.LineCross));

        readonly BoardRunner runner = new BoardRunner();
        readonly GroupBoard board = new GroupBoard().Add('a', Acorn);
        GameState state;

        void Open(string[] main, string[] cover = null, string[] ground = null, BoardRules rules = null) => state = runner.NewGame(board.Config(main, cover, ground, rules: rules), 1);

        /// <summary>打到了哪几格，从小到大。发动它自己的那一下不算。</summary>
        static int[] Cells(System.Collections.Generic.IEnumerable<GameEvent> events)
            => events.Where(e => e.Kind == EventKind.Damaged && e.Damage == DamageKinds.Explosion).Select(e => e.To).OrderBy(cell => cell).ToArray();

        int[] Fire(int cell) => Cells(runner.Step(state, PlayerInput.Click(cell)).Events);

        /// <summary>凭空炸掉中间那一颗组合出来的，返回它打到的格子画成的图。箱子血厚，打不掉，所以不会动。</summary>
        string[] Burst(int cell)
        {
            runner.Hit(state, cell, DamageKinds.Explosion, 1);
            var hit = Cells(state.Events.SkipWhile(e => e.Kind != EventKind.Attacked || e.Entity.IsNone));
            return Enumerable.Range(0, state.Board.Height).Select(y => string.Concat(Enumerable.Range(0, state.Board.Width).Select(x => hit.Contains(state.Board.Cell(x, y)) ? '#' : '.'))).ToArray();
        }

        // ---- 直线停在它这里 ----

        /// <summary>橡子挨这一下就没了，后面的没事；另一头照样打到边。</summary>
        [Fact]
        public void A_line_stops_at_an_acorn()
        {
            Open(new[] { "GR-RaGR" });
            Assert.Equal(new[] { 0, 1, 3, 4 }, Fire(2));
            Assert.Equal(".....GR", TestBoard.Draw(state)[0]);
            Open(new[] { "S|S", "SaS", "SGS" });
            Assert.Equal(new[] { 4 }, Fire(1));
        }

        /// <summary>被冰盖着时不挡：冰少一层，线继续往前。</summary>
        [Fact]
        public void A_covered_acorn_lets_the_line_through()
        {
            Open(new[] { "-aGR" }, cover: new[] { ".i.." });
            Assert.Equal(new[] { 1, 2, 3 }, Fire(0));
            Assert.Equal(1, TestBoard.HealthAt(state, 1, 0));
            Assert.False(state.Board.At(Layer.Main, 1).IsNone);
        }

        /// <summary>轮到这次攻击时它还在才挡：前一支火箭打掉它，后一支就过去了。</summary>
        [Fact]
        public void Once_it_is_gone_the_next_line_goes_on()
        {
            Open(new[] { "--aGR" });
            Assert.Equal(new[] { 1, 2, 3, 4 }, Fire(0));
        }

        [Fact]
        public void A_cross_of_lines_stops_in_each_direction_by_itself()
        {
            Open(new[] { "xxxxx", "xxaxx", "xx+ax", "xxxxx", "xxxxx" });
            Assert.Equal(new[] { ".....", "..#..", "##.#.", "..#..", "..#.." }, Burst(12));
        }

        /// <summary>火箭+炸弹的每一条都从自己的起点出发。起点上就是橡子的，这一条两头都停；别的条打得到的格照样打。</summary>
        [Fact]
        public void Each_shifted_line_starts_from_its_own_cell()
        {
            Open(new[] { "xxxxx", "xxxxx", "xx#ax", "xxxxx", "xxxxx" });
            Assert.Equal(new[] { ".##..", "#####", "##.#.", "#####", ".##.." }, Burst(12));
        }

        /// <summary>占多格的，每一行各走各的。</summary>
        [Fact]
        public void A_wide_piece_has_one_line_for_each_row()
        {
            var ship = new PieceDef("ship", "船", new Blueprint(GroupBoard.Health(1), Set(new PieceAxis { Options = Axes.Horizontal }), Blast(AreaShape.Line)), width: 2, height: 2);
            board.Add('W', ship);
            Open(new[] { "xxW.axx", "xa..xxx" });
            Assert.Equal(new[] { "##..#..", ".#..###" }, Burst(2));
        }

        // ---- 挡不住的 ----

        /// <summary>方形、向前一排都不挡，打掉它继续往前。</summary>
        [Fact]
        public void Bombs_and_anchors_are_not_stopped()
        {
            Open(new[] { "*aGR" });
            Assert.Equal(new[] { 1, 2 }, Fire(0));
            var log = GroupBoard.Piece("log", "滚木", GroupBoard.Health(1), Click, Set<PieceDirection>(), Blast(AreaShape.Ahead));
            board.Add('M', log, 0, TestBoard.Opening<PieceDirection>((int)Directions.Right));
            Open(new[] { "MaaGR" });
            Assert.Equal(new[] { 1, 2, 3, 4 }, Fire(0));
        }

        /// <summary>只挡选了的那几种。</summary>
        [Theory]
        [InlineData(BlastShapes.Line, 1, 4)]
        [InlineData(BlastShapes.LineCross, 4, 1)]
        public void Only_the_chosen_shapes_are_stopped(BlastShapes shapes, int byLine, int byCross)
        {
            board.Add('A', GroupBoard.Piece("wall", "墙", GroupBoard.Hard, Stops(shapes)));
            Open(new[] { "-Axxx" });
            Assert.Equal(byLine, Fire(0).Length);
            Open(new[] { "+Axxx" });
            Assert.Equal(byCross == 1 ? "#" : "####", Burst(0)[0].Trim('.'));
        }

        // ---- 寻路 ----

        /// <summary>带着火箭落地的，挡在后面的格既不算进比较，也打不到。</summary>
        [Fact]
        public void A_seeker_counts_only_what_its_line_can_reach()
        {
            board.Add('F', TestBoard.Seeker(new Area(AreaShape.Line), Axes.Horizontal, SeekRule.Obstacle)).Add('e', GroupBoard.Piece("plain", "普通障碍", GroupBoard.Health(1)));
            int[] Lands(string row)
            {
                Open(new[] { "FSSSSS", row, "xxxxSS" });
                return Fire(0);
            }
            Assert.Equal(new[] { 6, 7, 8, 9, 10 }, Lands("xxexxS"));
            Assert.Equal(new[] { 12, 13, 14, 15 }, Lands("xxaxxS"));   // 橡子的左边、右边都只打得到三格
        }

        /// <summary>正好落在橡子上，两头都不走。</summary>
        [Fact]
        public void Landing_on_an_acorn_hits_only_the_acorn()
        {
            board.Add('F', TestBoard.Seeker(new Area(AreaShape.LineCross, 1), SeekRule.LowestHealth));
            Open(new[] { "FSSSS", "Sxaxx" });
            Assert.Equal(new[] { 7 }, Fire(0));
        }

        // ---- 橡子别的规则 ----

        /// <summary>能换，但是自己不匹配；挨着的消掉，它跟着没。</summary>
        [Fact]
        public void An_acorn_can_be_swapped_and_goes_with_a_match_beside_it()
        {
            Open(new[] { "RaRS", "SRSS" });
            var result = runner.Step(state, PlayerInput.Swap(1, 5));
            Assert.True(result.Legal);
            Assert.Equal(new[] { "...S", "S.SS" }, board.Add('S', TestBoard.Pieces[TestBoard.IndexOf("stone")]).Draw(state));

            Open(new[] { "aGaS", "SaSS" });
            Assert.False(runner.Step(state, PlayerInput.Swap(1, 5)).Legal);   // 三颗橡子连成一排不算
        }

        [Fact]
        public void Mistakes_are_explained()
        {
            Assert.Empty(board.ErrorsOf(Acorn));
            Assert.Contains("地面层的棋子铺在最下面，挡不住爆炸", Assert.Single(board.ErrorsOf(GroupBoard.Piece("tile", "地砖", Layer.Ground, GroupBoard.Health(1), Stops(BlastShapes.Line)))));
            Assert.Contains("整排、行列十字", Assert.Single(board.ErrorsOf(GroupBoard.Piece("nothing", "什么都不挡", GroupBoard.Health(1), Stops(0)))));
        }

        /// <summary>挡住了就到不了后面：不往后铺水，后面的水也带不出来。</summary>
        [Theory]
        [InlineData("-RaRR", "#....", "##...")]
        [InlineData("-RxRR", "#....", "##.##")]
        [InlineData("RRa-R", "#....", "#....")]
        [InlineData("RRx-R", ".#...", "##...")]
        public void Water_does_not_get_past_it(string main, string water, string wet)
        {
            var config = board.Config(new[] { main });
            config.Level.WaterCells = Enumerable.Range(0, 5).Where(x => water[x] == '#').ToArray();
            state = runner.NewGame(config, 1);
            runner.Step(state, PlayerInput.Click(main.IndexOf('-')));
            Assert.Equal(wet, string.Concat(Enumerable.Range(0, 5).Select(cell => state.Board.HasWater(cell) ? '#' : '.')));
        }
    }
}
