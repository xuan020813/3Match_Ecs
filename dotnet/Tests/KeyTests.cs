using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>寻路的「指定棋子」「直接消除」：魔法钥匙打开魔法锁链。</summary>
    public class KeyTests
    {
        static ComponentValue Set<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);

        readonly BoardRunner runner = new BoardRunner();
        readonly GroupBoard board = new GroupBoard();
        GameState state;

        /// <summary><c>k</c> 是魔法钥匙。魔法锁链照里面的水果写成小写的 <c>r</c>、<c>g</c>、<c>b</c>，没有「血量」；<c>e</c> 是空的。</summary>
        public KeyTests()
        {
            var chain = GroupBoard.Piece("magic-chain", "魔法锁链", Set(new Container { Allowed = PieceSet.Of(new[] { board.Ref("fruit") }), Matches = YesNo.Yes }));
            foreach (var (letter, color) in new[] { ('r', Colors.Red), ('g', Colors.Green), ('b', Colors.Blue) })
                board.Add(letter, chain, 0, new Opening(GameComponents.All.Get<Container>().Openings.Single(), board.Ref("fruit"), new[] { TestBoard.Opening<PieceColor>((int)color) }));
            board.Add('e', chain);
            board.Add('k', GroupBoard.Piece("magic-key", "魔法钥匙", GroupBoard.Health(1), Set<Swappable>(), Set<Fallable>(), Fly(new[] { "magic-chain" }, YesNo.Yes)));
        }

        ComponentValue Fly(string[] ids, YesNo destroys, int count = 1, Area? area = null, params SeekRule[] order) => Set(new Seek
        {
            Pieces = PieceSet.Of(ids.Select(board.Ref)), Destroys = destroys, Count = count, Kind = DamageKinds.Explosion, Damage = 1, Area = area ?? new Area(AreaShape.Cell), Order = new SeekOrder(order),
        });

        /// <summary>点一下就飞的，写成 <c>F</c>。</summary>
        void AddFlyer(ComponentValue seek) => board.Add('F', GroupBoard.Piece("flyer-of-choice", "专飞的", GroupBoard.Health(1), Set(new Trigger { OnClick = YesNo.Yes }), seek));

        void Open(string[] main, string[] cover = null, string[] ground = null, ulong seed = 1) => state = runner.NewGame(board.Config(main, cover, ground), seed);
        StepResult Click(int cell) => runner.Step(state, PlayerInput.Click(cell));
        void Hit(int cell) => runner.Hit(state, cell, DamageKinds.Explosion, 1);
        int[] Ends() => state.Events.Where(e => e.Kind == EventKind.Flew).Select(e => e.To).ToArray();
        int Chains() => string.Concat(board.Draw(state)).Count(letter => letter == 'r');

        // ---- 钥匙和锁链 ----

        /// <summary>旁边消掉打掉钥匙，随机打开一道，里面的留在原地；另一道还锁着。两道都可能被选中。</summary>
        [Fact]
        public void A_key_opens_one_random_chain()
        {
            var opened = new HashSet<int>();
            for (ulong seed = 0; seed < 30; seed++)
            {
                Open(new[] { "RRBSS", "kSRSS", "SSSgb" }, seed: seed);
                runner.Step(state, PlayerInput.Swap(2, 7));
                Assert.True(state.Board.Top(5).IsNone);
                Assert.Equal(1, Chains());
                int end = Assert.Single(Ends());
                Assert.Equal(end == 13 ? Colors.Green : Colors.Blue, state.World.Get<PieceColor>(state.Board.Top(end)).Value);
                opened.Add(end);
            }
            Assert.Equal(new[] { 13, 14 }, opened.OrderBy(cell => cell));
        }

        /// <summary>打开算消除一颗，不算挨打；里面的不挨这一下，铺在下面的也没事。</summary>
        [Fact]
        public void Opening_a_chain_hurts_nothing_else()
        {
            Open(new[] { "kSg" }, ground: new[] { "..s" });
            var chain = state.Board.Top(2);
            Hit(0);
            Assert.Single(state.Events, e => e.Kind == EventKind.Died && e.Entity == chain);
            Assert.DoesNotContain(state.Events, e => e.Kind == EventKind.Damaged && e.To == 2);
            Assert.Equal(("..G", 2), (TestBoard.Draw(state)[0].Replace('S', '.'), TestBoard.GroundAt(state, 2)));
            var kinds = state.Events.Select(e => e.Kind).ToList();
            Assert.Equal(EventKind.Attacked, kinds[kinds.IndexOf(EventKind.Flew) + 1]);
        }

        /// <summary>没有锁链可开，钥匙就这样没了，也不抽随机数。</summary>
        [Fact]
        public void Without_a_chain_the_key_is_simply_gone()
        {
            Open(new[] { "kSxG" });
            var before = state.Rng.State;
            Hit(0);
            Assert.True(state.Board.Top(0).IsNone);
            Assert.Empty(Ends());
            Assert.Equal((before, 9), (state.Rng.State, TestBoard.HealthAt(state, 2, 0)));
        }

        /// <summary>打不开锁链的：里面的匹配、旁边的消除、爆炸。它也挡住里面的和下面的，无人机不选它。</summary>
        [Fact]
        public void Nothing_else_opens_a_chain()
        {
            Open(new[] { "RRG", "SbR" }, ground: new[] { "...", ".s." });
            Assert.True(runner.Step(state, PlayerInput.Swap(2, 5)).Legal);
            Hit(4);
            Assert.Equal((1, 2), (Chains(), TestBoard.GroundAt(state, 4)));

            Open(new[] { "dSrSS", "SSSSG" });
            Click(0);
            Assert.Equal(new[] { 9 }, Ends());
        }

        /// <summary>锁着的参与匹配：旁边两颗消掉，它和锁链都留着。</summary>
        [Fact]
        public void A_locked_fruit_lends_its_color_and_stays()
        {
            Open(new[] { "rGR", "SRS" });
            Assert.True(runner.Step(state, PlayerInput.Swap(1, 4)).Legal);
            Assert.Equal("?..", TestBoard.Draw(state)[0]);
            Assert.Equal(1, Chains());
        }

        /// <summary>盖着东西的锁链也打得开，不然钥匙用完了它就再也打不开。盖着的照常挨一下。</summary>
        [Fact]
        public void A_covered_chain_can_be_opened()
        {
            Open(new[] { "kSg" }, cover: new[] { "..i" });
            Hit(0);
            Assert.Equal((0, 1), (Chains(), TestBoard.HealthAt(state, 2, 0)));
            Assert.Equal(Colors.Green, state.World.Get<PieceColor>(state.Board.At(Layer.Main, 2)).Value);
        }

        /// <summary>钥匙能换、会掉，自己不匹配。</summary>
        [Fact]
        public void The_key_moves_like_a_fruit_but_never_matches()
        {
            Open(new[] { "kGk", "SkS" });
            Assert.False(runner.Step(state, PlayerInput.Swap(1, 4)).Legal);
            Open(new[] { "RkRe", "SRSS" });
            Assert.True(runner.Step(state, PlayerInput.Swap(1, 5)).Legal);   // 换下去，挨着消掉的一颗
            Assert.Equal(new[] { "....", "...." }, board.Draw(state));
            Open(new[] { "k", "G", "S" });
            Hit(1);
            Assert.Equal(new[] { ".", "k", "." }, board.Draw(state));
        }

        // ---- 两个参数各自的规则 ----

        [Fact]
        public void Each_flight_picks_again()
        {
            AddFlyer(Fly(new[] { "magic-chain" }, YesNo.Yes, count: 3));
            Open(new[] { "Frgb" });
            Click(0);
            Assert.Equal(new[] { 1, 2, 3 }, Ends().OrderBy(end => end));
            Assert.Equal(".RGB", TestBoard.Draw(state)[0]);
            Open(new[] { "FrgS" });
            Click(0);
            Assert.Equal(2, Ends().Length);
        }

        /// <summary>只指定、不直接消除的，照常挨打；几颗里还是照终点规则挑。</summary>
        [Fact]
        public void Chosen_pieces_are_still_ranked_and_hit_as_usual()
        {
            AddFlyer(Fly(new[] { "box", "ice" }, YesNo.No, order: SeekRule.Cover));
            Open(new[] { "FtxG" }, cover: new[] { "...i" });
            Click(0);
            Assert.Equal(3, Assert.Single(Ends()));
            Assert.Equal(1, TestBoard.HealthAt(state, 3, 0));
            Open(new[] { "Ftxg" });
            Click(0);
            Assert.Equal((2, 8), (Assert.Single(Ends()), TestBoard.HealthAt(state, 2, 0)));
        }

        /// <summary>没有指定时，照常选打得动的；选中的不管剩几点血、扣不扣血，都没了，范围里别的只挨一下。</summary>
        [Fact]
        public void Destroying_ignores_health_only_where_it_lands()
        {
            AddFlyer(Fly(new string[0], YesNo.Yes, area: new Area(AreaShape.Cross, 3), order: SeekRule.Obstacle));
            Open(new[] { "FSxxx" });
            Click(0);
            Assert.Equal(3, Assert.Single(Ends()));
            Assert.True(state.Board.Top(3).IsNone);
            Assert.Equal((8, 8), (TestBoard.HealthAt(state, 2, 0), TestBoard.HealthAt(state, 4, 0)));

            board.Add('H', GroupBoard.Piece("statue", "石像", GroupBoard.Hard));
            Open(new[] { "FSHS" });
            Click(0);
            Assert.Equal("....", board.Draw(state)[0]);
        }

        // ---- 内容 ----

        [Fact]
        public void Mistakes_are_explained()
        {
            Assert.Empty(board.ErrorsOf(GroupBoard.Piece("key", "钥匙", GroupBoard.Health(1), Fly(new[] { "magic-chain" }, YesNo.Yes))));
            Assert.Contains("「指定棋子」选了魔法锁链，它不吃这类伤害", Assert.Single(board.ErrorsOf(GroupBoard.Piece("key", "钥匙", GroupBoard.Health(1), Fly(new[] { "magic-chain" }, YesNo.No)))));
        }

        /// <summary>没有用到就不写出来，所以旧的内容文件不会变。</summary>
        [Fact]
        public void The_options_are_left_out_of_the_file_when_they_are_not_used()
        {
            string plain = PieceFile.Write(TestBoard.Pieces[TestBoard.IndexOf("drone")], TestBoard.Pieces).ToString();
            Assert.DoesNotContain("指定棋子", plain);
            Assert.DoesNotContain("直接消除", plain);
        }
    }
}
