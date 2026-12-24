using System;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    public class AreaTests
    {
        /// <summary>5×5 的棋盘，右下角缺一格。盖住的格子画成 #。</summary>
        static string Draw(Area area, int cell, int width = 1, int height = 1, Axes axis = Axes.None)
        {
            var board = new BoardRunner().NewGame(TestBoard.Config(new[] { ".....", ".....", ".....", ".....", ".... " }), 1).Board;
            Span<int> cells = new int[board.CellCount];
            var drawn = new char[board.CellCount];
            Array.Fill(drawn, '.');
            foreach (int at in cells.Slice(0, area.Cells(board, cell, width, height, axis, cells))) drawn[at] = '#';
            string all = new string(drawn);
            return string.Join("/", all.Substring(0, 5), all.Substring(5, 5), all.Substring(10, 5), all.Substring(15, 5), all.Substring(20, 5));
        }

        [Theory]
        [InlineData(AreaShape.Cell, 1, 12, "...../...../..#../...../.....")]
        [InlineData(AreaShape.Square, 3, 12, "...../.###./.###./.###./.....")]
        [InlineData(AreaShape.Cross, 3, 12, "...../..#../.###./..#../.....")]
        [InlineData(AreaShape.Cross, 5, 12, "..#../..#../#####/..#../..#..")]
        [InlineData(AreaShape.LineCross, 1, 12, "..#../..#../#####/..#../..#..")]
        [InlineData(AreaShape.LineCross, 1, 6, ".#.../#####/.#.../.#.../.#...")]     // 不像十字，到两头的边为止
        [InlineData(AreaShape.LineCross, 3, 12, ".###./#####/#####/#####/.###.")]
        [InlineData(AreaShape.LineCross, 3, 0, "#####/#####/##.../##.../##...")]     // 出了棋盘的那一条不算
        [InlineData(AreaShape.Cross, 3, 0, "##.../#..../...../...../.....")]        // 靠边的少几格
        [InlineData(AreaShape.Square, 3, 18, "...../...../..###/..###/..##.")]     // 没有格子的地方不算
        public void Every_shape_covers_the_right_cells(AreaShape shape, int size, int cell, string expected)
            => Assert.Equal(expected, Draw(new Area(shape, size), cell));

        [Theory]
        [InlineData(AreaShape.Cell, 1, "...../.##../.##../...../.....")]
        [InlineData(AreaShape.Square, 4, "####./####./####./####./.....")]
        [InlineData(AreaShape.Cross, 4, ".##../####./####./.##../.....")]
        [InlineData(AreaShape.LineCross, 2, ".##../#####/#####/.##../.##..")]
        public void Wide_pieces_are_in_the_middle(AreaShape shape, int size, string expected)
            => Assert.Equal(expected, Draw(new Area(shape, size), 6, 2, 2));

        [Theory]
        [InlineData(Axes.Horizontal, 12, 1, "...../...../#####/...../.....")]
        [InlineData(Axes.Vertical, 12, 1, "..#../..#../..#../..#../..#..")]
        [InlineData(Axes.Vertical, 4, 1, "....#/....#/....#/....#/.....")]     // 没有格子的地方不算
        [InlineData(Axes.Horizontal, 6, 2, "...../#####/#####/...../.....")]
        public void A_line_follows_the_direction(Axes axis, int cell, int side, string expected)
            => Assert.Equal(expected, Draw(new Area(AreaShape.Line), cell, side, side, axis));

        [Fact]
        public void Only_sizes_that_leave_the_same_on_both_sides_can_be_centred()
        {
            Assert.True(new Area(AreaShape.Square, 5).CanCenterOn(1, 1));
            Assert.False(new Area(AreaShape.Cross, 4).CanCenterOn(1, 1));
            Assert.True(new Area(AreaShape.Cross, 4).CanCenterOn(2, 2));
            Assert.False(new Area(AreaShape.LineCross, 2).CanCenterOn(1, 1));
            Assert.True(new Area(AreaShape.Line, 4).CanCenterOn(1, 1));   // 整排不看大小
        }
    }
}
