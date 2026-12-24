using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>链条：从尾巴往回收、头往尾巴走、两端都是头。</summary>
    public class ChainTests
    {
        static ComponentValue Set<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);
        static ComponentValue Chained(ChainKind kind) => Set(new Chain { Kind = kind });
        static Opening Facing(Directions side) => TestBoard.Opening<PieceDirection>((int)side);

        static readonly PieceDef Cutter = GroupBoard.Piece("cutter", "宝石切割机", GroupBoard.Hard, GroupBoard.Numbered, Set<PieceDirection>(), Chained(ChainKind.TailRetracts));
        static readonly PieceDef Harvester = GroupBoard.Piece("harvester", "收割机", GroupBoard.Hard, GroupBoard.Numbered, Chained(ChainKind.HeadWalks));
        static readonly PieceDef Wheat = GroupBoard.Piece("wheat", "麦子", GroupBoard.Numbered);
        static readonly PieceDef Book = GroupBoard.Piece("book", "妖怪书", GroupBoard.Hard, GroupBoard.Numbered, Chained(ChainKind.BothEnds));
        static readonly PieceDef Point = GroupBoard.Piece("point", "连接点", GroupBoard.Numbered);

        /// <summary>
        /// 宝石切割机照它朝着的那边写成 <c>&lt; &gt; ^ v</c>，都是第 1 组；<c>]</c> 是第 2 组朝右的。
        /// <c>H</c>、<c>W</c> 是第 1 组的收割机和麦子，<c>M</c>、<c>O</c> 是第 1 组的妖怪书和连接点。
        /// </summary>
        static GroupBoard Chains() => new GroupBoard().Add('>', Cutter, 1, Facing(Directions.Right)).Add('<', Cutter, 1, Facing(Directions.Left))
            .Add('^', Cutter, 1, Facing(Directions.Up)).Add('v', Cutter, 1, Facing(Directions.Down)).Add(']', Cutter, 2, Facing(Directions.Right))
            .Add('H', Harvester, 1).Add('W', Wheat, 1).Add('M', Book, 1).Add('O', Point, 1);

        /// <summary>把报的数写成「Eaten wheat@3」这样，挨打也记下是哪一颗。它登记在最后，所以链条变完才轮到它。</summary>
        sealed class Listener : IOnCounted, IOnHurt
        {
            public readonly List<string> Log = new List<string>();
            void IOnCounted.OnCounted(GameState state, in Counted count) => Log.Add(count.Kind + " " + state.Config.Pieces[count.Piece].Id + "@" + count.Cell);
            void IOnHurt.OnHurt(GameState state, Entity entity, in Attack attack, DamageKinds kind, int cell) => Log.Add("hurt " + state.Config.Pieces[state.World.Get<Unit>(entity).Piece].Id + "@" + cell);
        }

        readonly Listener listener = new Listener();
        readonly BoardRunner runner;
        readonly GroupBoard board = Chains();
        GameState state;

        public ChainTests() { runner = new BoardRunner(GameSystems.Reactions.Append(listener).ToArray()); }

        void Open(string[] main, string[] ground = null) => state = runner.NewGame(board.Config(main, ground: ground), 1);
        StepResult Click(int cell) => runner.Step(state, PlayerInput.Click(cell));
        /// <summary>凭空炸这一格一下。</summary>
        void Hit(int cell) => runner.Hit(state, cell, DamageKinds.Explosion, 1);
        string[] Log(string id) => listener.Log.Where(line => line.Contains(id)).ToArray();

        // ---- 从尾巴往回收 ----

        /// <summary>打到头、中间、最末一节，收掉的都是最末一节，别的都不动。</summary>
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(3)]
        public void Any_hit_takes_the_last_section(int hit)
        {
            Open(new[] { "||||S", ">>>>S" });
            Click(hit);
            Assert.Equal(">>>..", board.Draw(state)[1]);
            Assert.Equal(new[] { "Struck cutter@" + (5 + hit), "hurt cutter@" + (5 + hit), "Cleared cutter@8" }.OrderBy(line => line), Log("cutter").OrderBy(line => line));
        }

        [Fact]
        public void One_blast_over_the_whole_chain_takes_one_section_from_each_chain()
        {
            Open(new[] { ">>>", "S*S", "]]]" });
            Click(4);
            Assert.Equal(new[] { ">>.", "...", "]]." }, board.Draw(state));
        }

        [Fact]
        public void A_heavy_blow_takes_one_section_as_well()
        {
            var heavy = GroupBoard.Piece("heavy", "重炸", GroupBoard.Health(1), Set(new Trigger { OnClick = YesNo.Yes }), Set(new Explosion { Area = new Area(AreaShape.Square, 3), Damage = 5, Count = 1 }));
            board.Add('?', heavy);
            Open(new[] { "?>>>" });
            Click(0);
            Assert.Equal(".>>.", board.Draw(state)[0]);
        }

        /// <summary>同时的两组匹配是两次攻击，各收一节；一组匹配挨着好几节，只收一节。</summary>
        [Fact]
        public void Two_matches_take_two_sections()
        {
            Open(new[] { "RRRBBB", ">>>>>>" });
            Assert.Equal(">>>>..", board.Draw(state)[1]);
            Open(new[] { "RRRSSS", ">>>>>>" });
            Assert.Equal(">>>>>.", board.Draw(state)[1]);
        }

        /// <summary>只剩头时还在，再打一下才没。</summary>
        [Fact]
        public void The_head_alone_takes_one_more_hit()
        {
            Open(new[] { "||S", ">>S", "|SS" });
            Click(1);
            Assert.Equal(">..", board.Draw(state)[1]);
            Click(0);
            Assert.Equal("...", board.Draw(state)[1]);
            Assert.Equal(new[] { "Cleared cutter@4", "Cleared cutter@3" }, listener.Log.Where(line => line.StartsWith("Cleared cutter")));
        }

        [Fact]
        public void A_chain_may_turn_corners()
        {
            Open(new[] { "->v", "S<<" });
            Click(0);
            Assert.Equal(new[] { ".>>", "..>" }, board.Draw(state));   // 画的时候不分朝向
        }

        /// <summary>剩下的几节挡住底下；最末一节收掉以后，同一支火箭打到那一格，就打到底下。</summary>
        [Fact]
        public void The_sections_shield_what_is_below_until_they_are_gone()
        {
            Open(new[] { "->>>" }, new[] { "ssss" });
            Click(0);
            Assert.Equal(new[] { 1, 2, 2, 1 }, Enumerable.Range(0, 4).Select(cell => TestBoard.GroundAt(state, cell)));
        }

        /// <summary>打到的就是最末一节，这一下它自己用掉了。</summary>
        [Fact]
        public void The_section_that_was_hit_uses_the_blow_up()
        {
            Open(new[] { "SS|", ">>>" }, new[] { "...", "sss" });
            Click(2);
            Assert.Equal((">>.", 2), (board.Draw(state)[1], TestBoard.GroundAt(state, 5)));
        }

        /// <summary>中途缺了一节，排不出先后，打了也不变。</summary>
        [Fact]
        public void A_broken_chain_no_longer_reacts()
        {
            Open(new[] { "|SS", ">>>" });
            Lifecycle.Leave(state, state.Board.Top(4));
            Click(0);
            Assert.Equal(">.>", board.Draw(state)[1]);
        }

        // ---- 头往尾巴走 ----

        /// <summary>吃掉的先报数、离场，头再搬过去；麦子不算死亡。</summary>
        [Fact]
        public void The_head_eats_the_next_one_and_takes_its_place()
        {
            Open(new[] { "S|SS", "SHWW" });
            var head = state.Board.Top(5);
            var events = Click(1).Events.SkipWhile(e => e.Kind != EventKind.Damaged || e.Entity != head).ToArray();
            Assert.Equal("..HW", board.Draw(state)[1]);
            Assert.Equal(new[] { EventKind.Damaged, EventKind.Left, EventKind.Moved }, events.Select(e => e.Kind));
            Assert.Equal((head, 5, 6), (events[2].Entity, events[2].From, events[2].To));
            Assert.Equal(new[] { "Eaten wheat@6" }, Log("wheat"));
            Assert.Equal(new[] { "Struck harvester@5", "hurt harvester@5" }, Log("harvester"));
        }

        [Fact]
        public void A_match_beside_the_head_moves_it_too()
        {
            Open(new[] { "RRRS", "SHWW" });
            Assert.Equal("..HW", board.Draw(state)[1]);
        }

        /// <summary>麦子自己打不坏，打到它头也不动。</summary>
        [Fact]
        public void Hitting_what_it_eats_does_nothing()
        {
            Open(new[] { "SS|S", "SHWW" });
            Click(2);
            Assert.Equal(".HWW", board.Draw(state)[1]);
        }

        /// <summary>同一次攻击只走一格，火箭接着经过它的新位置也一样。</summary>
        [Fact]
        public void One_attack_moves_it_one_step()
        {
            Open(new[] { "-HWWW" });
            Click(0);
            Assert.Equal("..HWW", board.Draw(state)[0]);
            Assert.Single(Log("Struck harvester"));

            Open(new[] { "SHWWW", "SS*SS" });
            Click(7);
            Assert.Equal("..HWW", board.Draw(state)[0]);
        }

        /// <summary>连着炸两遍是两次攻击：第一遍走开了，第二遍打到原来那一格底下，又走一格。</summary>
        [Fact]
        public void The_next_attack_reaches_below_where_it_was()
        {
            board.Add('?', TestBoard.Blaster(2));
            Open(new[] { "SHWWW", "S?SSS" }, new[] { ".s...", "....." });
            Click(6);
            Assert.Equal(("...HW", 1), (board.Draw(state)[0], TestBoard.GroundAt(state, 1)));
        }

        /// <summary>路线可以转弯。吃完最后一格，头也没了，算被消除。</summary>
        [Fact]
        public void It_follows_the_route_to_the_end_and_goes()
        {
            Open(new[] { "SHW", "S.W", "SWW" });
            foreach (var (at, expected) in new[] { (1, new[] { "..H", "..W", ".WW" }), (2, new[] { "...", "..H", ".WW" }), (5, new[] { "...", "...", ".WH" }), (8, new[] { "...", "...", "..." }) })
            {
                Hit(at);
                Assert.Equal(expected, board.Draw(state));
            }
            Assert.Equal(new[] { "Eaten wheat@2", "Eaten wheat@5", "Eaten wheat@8", "Eaten wheat@7" }, Log("wheat"));
            Assert.Equal("Cleared harvester@7", Log("harvester").Last());
        }

        /// <summary>头在最后一格消失以后，同一支火箭接着打到那一格底下。</summary>
        [Fact]
        public void Once_it_is_gone_the_same_rocket_reaches_below()
        {
            Open(new[] { "-HW" }, new[] { ".ss" });
            Click(0);
            Assert.Equal((2, 1), (TestBoard.GroundAt(state, 1), TestBoard.GroundAt(state, 2)));
        }

        // ---- 两端都是头 ----

        [Fact]
        public void Each_end_walks_towards_the_other_when_it_is_hit()
        {
            Open(new[] { "MOOOM" });
            Hit(0);
            Assert.Equal(".MOOM", board.Draw(state)[0]);
            Hit(4);
            Assert.Equal(".MOM.", board.Draw(state)[0]);
            Assert.Equal(new[] { "Eaten point@1", "Eaten point@3" }, Log("point"));
        }

        /// <summary>两头碰上，一起消除，各算一颗。</summary>
        [Theory]
        [InlineData(0)]
        [InlineData(2)]
        public void When_they_meet_both_go(int hit)
        {
            Open(new[] { "MOMS" });
            Hit(hit);
            Assert.Equal("....", board.Draw(state)[0]);
            Assert.Equal(2, Log("Cleared book").Length);
            Assert.Single(Log("Struck"));
        }

        /// <summary>一次爆炸盖住两头，各走一格；走进来的那一格也在爆炸里，不会再走一次。</summary>
        [Theory]
        [InlineData("MOOOM", ".MOM.", 2)]
        [InlineData("MOOMS", ".....", 2)]
        [InlineData("SMOMS", ".....", 1)]   // 先挨打的一走就碰上，另一头没轮到就没了
        public void One_blast_over_both_ends_moves_each_of_them_once(string route, string left, int struck)
        {
            Open(new[] { route, "SS*SS" });
            Click(7);
            Assert.Equal(left, board.Draw(state)[0]);
            Assert.Equal(struck, Log("Struck book").Length);
        }

        // ---- 配错了 ----

        [Fact]
        public void Wrong_pieces_are_reported()
        {
            foreach (var piece in new[] { Cutter, Harvester, Wheat, Book, Point }) Assert.Empty(board.ErrorsOf(piece));
            string One(params ComponentValue[] components) => Assert.Single(board.ErrorsOf(GroupBoard.Piece("odd", "怪", components)));
            Assert.Contains("「链条」需要「编号」", One(GroupBoard.Hard, Chained(ChainKind.HeadWalks)));
            Assert.Contains("「血量」要勾「不扣血」", One(GroupBoard.Health(1), GroupBoard.Numbered, Chained(ChainKind.HeadWalks)));
            Assert.Contains("就需要「方向-四向」", One(GroupBoard.Hard, GroupBoard.Numbered, Chained(ChainKind.TailRetracts)));
        }

        [Theory]
        [InlineData(">>v", "S<<")]
        [InlineData(">SS", "SSS")]
        [InlineData("HWW", "SSW")]
        [InlineData("MOO", "SSM")]
        public void Good_chains_pass(string top, string bottom) => Assert.Empty(board.ErrorsOf(new[] { top, bottom }));

        [Theory]
        [InlineData(">S>", "SSS", "第 1 行第 3 格的宝石切割机断开了")]
        [InlineData(">v", "^<", "首尾接成了一圈")]
        [InlineData(">>v", "SS^", "第 1 行第 3 格的宝石切割机分了岔")]
        [InlineData("HSW", "SSS", "第 1 行第 3 格的麦子断开了，和头接不上")]
        [InlineData("WHW", "SSS", "第 1 行第 2 格的收割机分了岔")]
        [InlineData("HWW", "SWW", "分了岔")]
        [InlineData("HWH", "SSS", "头只能有一颗")]
        [InlineData("HSS", "SSS", "没有给它吃的")]
        [InlineData("MOO", "SSS", "两端各要有一颗头")]
        [InlineData("MMO", "SSS", "第 1 行第 2 格的妖怪书是头，要放在另一端")]
        [InlineData("MMS", "SSS", "没有给它吃的")]
        [InlineData("HMW", "SSS", "一组只能是一条")]
        [InlineData(">>W", "SSS", "第 1 行第 3 格的麦子和「链条」编在一组，选了「从尾巴往回收」的，每一节都要带「链条」")]
        public void Wrong_chains_are_reported(string top, string bottom, string problem) => Assert.Contains(problem, Assert.Single(board.ErrorsOf(new[] { top, bottom })));

        [Fact]
        public void Every_section_needs_a_number_a_place_of_its_own_and_has_to_stay_there()
        {
            board.Add('0', Harvester).Add('F', GroupBoard.Piece("loose", "松的麦子", GroupBoard.Numbered, Set<Fallable>()), 1).Add('U', GroupBoard.Piece("low", "低的麦子", Layer.Ground, GroupBoard.Numbered), 1);
            Assert.Contains("第 1 行第 1 格的收割机有「链条」，要设「组号」", Assert.Single(board.ErrorsOf(new[] { "0S" })));
            Assert.Contains("第 1 行第 2 格的松的麦子和「链条」编在一组，不能有「可交换」「可下落」", Assert.Single(board.ErrorsOf(new[] { "HF" })));
            Assert.Contains("低的麦子和「链条」编在一组，要和收割机在同一层", Assert.Single(board.ErrorsOf(new[] { "H." }, ground: new[] { ".U" })));
        }

        /// <summary>目标「被吃掉」只给会被吃的：有「编号」，自己不是链条，又有哪种链条会往前吃。</summary>
        [Fact]
        public void Only_what_a_chain_eats_can_be_a_goal_to_eat()
        {
            var pieces = new[] { Wheat, Harvester, Cutter };
            Assert.Equal(new[] { true, false, false }, pieces.Select(piece => ChainOrder.Feeds(piece, pieces)));
            Assert.False(ChainOrder.Feeds(Wheat, new[] { Wheat, Cutter }));
        }
    }
}
