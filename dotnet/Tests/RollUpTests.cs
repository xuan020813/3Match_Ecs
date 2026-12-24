using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>「整片收起」：卷帘，打一下整片收掉最下面一排。</summary>
    public class RollUpTests
    {
        static ComponentValue Set<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);

        static PieceDef Make(ComponentValue health, int size = 1)
            => new PieceDef("roller-blind", "卷帘", new Blueprint(health, GroupBoard.Numbered, Set<RollUp>(), Set(new LooseCover { Itself = CoverMove.Stays })), Layer.Cover, size, size);
        static readonly PieceDef Blind = Make(GroupBoard.Hard);

        readonly BoardRunner runner = new BoardRunner();
        /// <summary><c>1</c>、<c>2</c>、<c>3</c> 是三组卷帘，<c>0</c> 是没有组号的。</summary>
        readonly GroupBoard board = new GroupBoard().Add('1', Blind, 1).Add('2', Blind, 2).Add('3', Blind, 3).Add('0', Blind);
        GameState state;

        void Open(string[] main, params string[] cover) => state = runner.NewGame(board.Config(main, cover), 1);
        string[] Blinds => board.Draw(state, Layer.Cover);
        void Hit(int cell) => runner.Hit(state, cell, DamageKinds.Explosion, 1);

        // ---- 收哪一排 ----

        /// <summary>旁边消一次，挨着两颗也只收最下面一排；露出来的水果还在，上面那一排不变。</summary>
        [Fact]
        public void A_match_beside_it_lifts_the_lowest_row()
        {
            Open(new[] { "RRBG", "GBRY", "BGBY" }, "....", "11..", "11..");
            Assert.True(runner.Step(state, PlayerInput.Swap(2, 6)).Legal);
            Assert.Equal(new[] { "....", "11..", "...." }, Blinds);
            Assert.Equal("BG", TestBoard.Draw(state)[2].Substring(0, 2));
        }

        /// <summary>打到哪一颗都一样；最下面一排可以是断开的两截。收到最后一排就没了。</summary>
        [Theory]
        [InlineData(0)]
        [InlineData(4)]
        [InlineData(6)]
        public void Any_hit_lifts_the_same_row(int hit)
        {
            Open(new[] { "SSS", "SSS", "SSS" }, "111", "111", "1.1");
            Hit(hit);
            Assert.Equal(new[] { "111", "111", "..." }, Blinds);
            Assert.Equal(new[] { 6, 8 }, state.Events.Where(e => e.Kind == EventKind.Died).Select(e => e.To).OrderBy(cell => cell));
            Hit(1);
            Hit(1);
            Assert.Equal(new[] { "...", "...", "..." }, Blinds);
        }

        /// <summary>一次爆炸打到两组，各收一排；没打到的那一组不动。</summary>
        [Fact]
        public void One_blast_lifts_one_row_of_each_group()
        {
            Open(new[] { "SS*SS", "SSSSS", "SSSSS", "SSSSS" }, ".....", "11.22", "11.22", "11333");
            runner.Step(state, PlayerInput.Click(2));
            Assert.Equal(new[] { ".....", "11.22", "11...", "..333" }, Blinds);
        }

        /// <summary>同编号没有连着的不是一片，在更下面也不收。</summary>
        [Fact]
        public void Pieces_that_do_not_touch_are_another_sheet()
        {
            Open(new[] { "SSSS", "SSSS", "SSSS" }, "11..", "11..", "...1");
            Hit(0);
            Assert.Equal(new[] { "11..", "....", "...1" }, Blinds);
        }

        /// <summary>一次攻击同时打中同编号的两片，也只收一排。</summary>
        [Fact]
        public void One_attack_lifts_one_row_of_a_number_even_if_it_is_in_two_sheets()
        {
            Open(new[] { "S+SS" }, "1.11");
            Hit(1);
            Assert.Equal(new[] { "..11" }, Blinds);
        }

        /// <summary>一次交换同时连成两组是两次攻击，收两排。</summary>
        [Fact]
        public void Two_matches_lift_two_rows()
        {
            Open(new[] { "RRBRBB", "SSSSSS", "SSSSSS", "SSSSSS" }, "......", "111111", "111111", "111111");
            runner.Step(state, PlayerInput.Swap(2, 3));
            Assert.Equal(new[] { "......", "111111", "......", "......" }, Blinds);
        }

        [Fact]
        public void Without_a_number_each_goes_by_itself()
        {
            Open(new[] { "SS", "SS" }, "00", "00");
            Hit(1);
            Assert.Equal(new[] { "0.", "00" }, Blinds);
        }

        // ---- 盖着的 ----

        [Fact]
        public void What_is_below_cannot_be_swapped_or_found_by_a_ball()
        {
            Open(new[] { "RRG", "SSR" }, "...", "..1");
            Assert.False(runner.Step(state, PlayerInput.Swap(2, 5)).Legal);
            Open(new[] { "G@RSR" }, "....1");
            Assert.True(runner.Step(state, PlayerInput.Swap(1, 2)).Legal);
            Assert.False(state.Board.At(Layer.Main, 4).IsNone);
            Assert.Equal(new[] { "....1" }, Blinds);
        }

        /// <summary>前面的格收掉了下面一排，后面的格就打到露出来的。下面空了，盖着的照样落下去，卷帘留在原格。</summary>
        [Fact]
        public void A_later_cell_of_the_same_blast_hits_what_came_out()
        {
            Open(new[] { "S|S", "SGS", "SRS" }, "...", ".1.", ".1.");
            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(new[] { "...", ".1.", "..." }, Blinds);
            Assert.Equal(new[] { "S.S", "S.S", "SGS" }, TestBoard.Draw(state));
        }

        /// <summary>无人机可以选卷帘自己，打掉的是卷帘，下面的水果还在。</summary>
        [Fact]
        public void A_seeker_may_choose_the_blind()
        {
            Open(new[] { "dSRSG" }, "..1..");
            var result = runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(2, Assert.Single(result.Events, e => e.Kind == EventKind.Flew).To);
            Assert.Equal(".SRSG", TestBoard.Draw(state)[0]);
            Assert.Equal(new[] { "....." }, Blinds);
        }

        /// <summary>锚的每一下都算新的一次，一直收到那一格露出来，再打露出来的。</summary>
        [Fact]
        public void An_anchor_lifts_until_its_cell_is_bare()
        {
            var ship = GroupBoard.Piece("ship", "船", GroupBoard.Health(1), Set<PieceDirection>(), Set(new Explosion { Area = new Area(AreaShape.Ahead), Damage = 1, Count = 1, UntilEmpty = YesNo.Yes }));
            board.Add('A', ship, 0, TestBoard.Opening<PieceDirection>((int)Directions.Right));
            Open(new[] { "SSSS", "AGSS", "SSSS" }, ".111", ".111", ".111");
            Hit(4);
            Assert.Equal(new[] { ".111", "....", "...." }, Blinds);
            Assert.True(state.Board.Top(5).IsNone);
        }

        [Fact]
        public void Mistakes_are_explained()
        {
            Assert.Empty(board.ErrorsOf(Blind));
            Assert.Contains("「血量」要勾「不扣血」", Assert.Single(new GroupBoard().ErrorsOf(Make(GroupBoard.Health(1)))));
            Assert.Contains("「整片收起」只能给占 1x1 的棋子加", Assert.Single(new GroupBoard().ErrorsOf(Make(GroupBoard.Hard, 2))));
        }
    }
}
