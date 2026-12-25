using System;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>爆炸的「向前一排」和「打到空」：锚头发射器、滚木。</summary>
    public class AheadTests
    {
        const DamageKinds Beside = DamageKinds.Splash | DamageKinds.Explosion;

        static ComponentValue Set<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);
        static Opening Facing(Directions side) => TestBoard.Opening<PieceDirection>((int)side);
        static ComponentValue Roll(YesNo untilEmpty) => Set(new Explosion { Area = new Area(AreaShape.Ahead), Damage = 1, Count = 1, UntilEmpty = untilEmpty });
        static ComponentValue Collects(params PieceRef[] pieces) => Set(new PieceGoal { Allowed = PieceSet.Of(pieces) });

        /// <summary>打空时回满血留下，像炼金坩埚；死的时候在原地放出一颗，像会产出的。</summary>
        sealed class Helper : IOnEmptied, IOnDied
        {
            static bool Is(GameState state, Entity entity, string id) => state.Config.Pieces[state.World.Get<Unit>(entity).Piece].Id == id;
            bool IOnEmptied.OnEmptied(GameState state, Entity entity)
            {
                if (!Is(state, entity, "cauldron")) return false;
                BoardActions.Heal(state, entity, 9);
                return true;
            }
            void IOnDied.OnDied(GameState state, Entity entity)
            {
                if (Is(state, entity, "egg")) BoardActions.Release(state, entity, state.World.Get<Unit>(entity).Cell, 0, state.World.Get<Unit>(entity).Cell, Colors.Pink);
            }
        }

        readonly BoardRunner runner = new BoardRunner(GameSystems.Reactions.Append(new Helper()).ToArray());
        readonly GroupBoard board = new GroupBoard();
        GameState state;

        /// <summary>
        /// 锚头发射器照朝着的那边写成 <c>&gt; &lt; ^ v</c>，都是第 1 组，收集水果；<c>A</c> 是第 2 组朝右的。滚木 <c>L</c>、<c>M</c> 是第 1 组朝上、朝右的，收集钉子；<c>N</c> 是打两下的钉子，<c>n</c> 是打一下的。
        /// <c>h</c> 是三点血的石头，<c>H</c> 是打不坏的，<c>O</c> 是占四格打不坏的，<c>C</c> 是按格受伤、五点血的占四格的，<c>P</c> 是前一点血算护盾的。<c>K</c> 是打空会回满的，<c>E</c> 是死了会在原地放出水果的。
        /// </summary>
        public AheadTests()
        {
            board.Add('h', GroupBoard.Piece("rubble", "碎石", GroupBoard.Health(3))).Add('H', GroupBoard.Piece("statue", "石像", GroupBoard.Hard))
                .Add('N', GroupBoard.Piece("nail", "钉子", GroupBoard.Health(2))).Add('n', GroupBoard.Piece("short-nail", "短钉子", GroupBoard.Health(1)))
                .Add('O', new PieceDef("wide-statue", "大石像", new Blueprint(GroupBoard.Hard), width: 2, height: 2))
                .Add('C', new PieceDef("chess", "国际象棋", new Blueprint(GroupBoard.Health(5), Set<HitPerCell>(), Set(new Shield { Count = 1, Takes = Beside })), width: 2, height: 2))
                .Add('P', GroupBoard.Piece("chestnut", "板栗", GroupBoard.Health(3), Set(new Shield { Count = 1, Takes = DamageKinds.Explosion })))
                .Add('K', GroupBoard.Piece("cauldron", "炼金坩埚", GroupBoard.Health(2))).Add('E', GroupBoard.Piece("egg", "蛋", GroupBoard.Health(1)));
            var launcher = GroupBoard.Piece("launcher", "锚头发射器", GroupBoard.Hard, GroupBoard.Numbered, Set<PieceDirection>(), Collects(board.Ref("fruit")), Roll(YesNo.Yes));
            var log = GroupBoard.Piece("log", "滚木", GroupBoard.Hard, GroupBoard.Numbered, Set<PieceDirection>(), Collects(board.Ref("nail"), board.Ref("short-nail")), Roll(YesNo.No));
            board.Add('>', launcher, 1, Facing(Directions.Right)).Add('<', launcher, 1, Facing(Directions.Left)).Add('^', launcher, 1, Facing(Directions.Up)).Add('v', launcher, 1, Facing(Directions.Down))
                .Add('A', launcher, 2, Facing(Directions.Right)).Add('L', log, 1, Facing(Directions.Up)).Add('M', log, 1, Facing(Directions.Right));
        }

        /// <summary>占 1×2 的发射器朝着这一边，写成 <c>T</c>，字符在左上角那一格。朝左、朝右就占 2×1。</summary>
        void AddTall(Directions side) => board.Add('T', new PieceDef("tall", "锚头发射器", new Blueprint(GroupBoard.Hard, GroupBoard.Numbered, Set<PieceDirection>(), Collects(board.Ref("fruit")), Roll(YesNo.Yes)), width: 1, height: 2), 1, Facing(side));

        GroupGoal Wants(int group, string id, int count) => new GroupGoal(group, new[] { new Collect(board.IndexOf(id), count) });

        /// <summary>收集一颗水果就够。红水果都放在左上角，炸掉它，锚就射出去。</summary>
        StepResult Launch(string[] main, string[] ground = null)
        {
            state = runner.NewGame(board.Config(main, ground: ground, goals: new[] { Wants(1, "fruit", 1), Wants(2, "fruit", 9) }), 1);
            return Hit(0);
        }

        StepResult Hit(int cell)
        {
            runner.Hit(state, cell, DamageKinds.Explosion, 1);
            return new StepResult(Reject.None, state.Events, state.Outcome, state.MovesLeft, 0);
        }

        /// <summary>锚、滚木打的每一下：打到哪一格，剩几点血。</summary>
        static (int Cell, int Left)[] Blows(StepResult result)
            => result.Events.SkipWhile(e => e.Kind != EventKind.Attacked || e.Entity.IsNone).Where(e => e.Kind == EventKind.Damaged).Select(e => (e.To, e.Value)).ToArray();
        static int[] Cells(StepResult result) => Blows(result).Select(blow => blow.Cell).ToArray();
        static GameEvent[] Shots(StepResult result) => result.Events.Where(e => e.Kind == EventKind.Attacked && !e.Entity.IsNone).ToArray();
        int Ground(int cell) => TestBoard.GroundAt(state, cell);

        // ---- 向前一排 ----

        /// <summary>5×5，右下角缺一格。写成从近到远的格子编号。</summary>
        [Theory]
        [InlineData(Directions.Up, 1, 1, "7 2")]
        [InlineData(Directions.Down, 1, 1, "17 22")]
        [InlineData(Directions.Left, 1, 1, "11 10")]
        [InlineData(Directions.Right, 1, 1, "13 14")]
        [InlineData(Directions.None, 1, 1, "")]
        [InlineData(Directions.Right, 2, 2, "14 19")]      // 和棋子一样宽，从它的边上算起
        [InlineData(Directions.Down, 2, 2, "22 23")]
        [InlineData(Directions.Up, 2, 1, "7 8 2 3")]
        [InlineData(Directions.Left, 1, 2, "11 16 10 15")]
        public void It_goes_from_the_next_cell_to_the_edge(Directions direction, int width, int height, string expected)
        {
            var on = runner.NewGame(TestBoard.Config(new[] { ".....", ".....", ".....", ".....", ".... " }), 1).Board;
            Span<int> cells = new int[on.CellCount];
            int count = new Area(AreaShape.Ahead).Cells(on, 12, width, height, Axes.None, cells, direction);
            Assert.Equal(expected, string.Join(" ", cells.Slice(0, count).ToArray()));
        }

        /// <summary>中间没有格子的地方穿过去；紧靠着边的，一格也打不到。</summary>
        [Fact]
        public void It_crosses_holes_and_may_have_nothing_in_front()
        {
            Assert.Equal(new[] { 6, 8 }, Cells(Launch(new[] { "RSSSS", ">H HS" })));
            Assert.Empty(Cells(Launch(new[] { "RSSSS", "SSSH>" })));
            Assert.Single(Shots(Launch(new[] { "RSSSS", "SSSH>" })));
        }

        // ---- 锚头发射器 ----

        [Fact]
        public void The_launcher_waits_until_it_has_enough()
        {
            state = runner.NewGame(board.Config(new[] { "RSR", ">>G" }, goals: Wants(1, "fruit", 2)), 1);
            Assert.Empty(Shots(Hit(0)));
            Assert.Equal(">>.", board.Draw(state)[1]);
            Assert.NotEmpty(Shots(Hit(2)));
            Assert.Equal("...", board.Draw(state)[1]);
            Assert.True(state.Board.Top(5).IsNone);
        }

        /// <summary>两格只射一次，从前面那一格射。不管哪一格的编号小、朝哪边。</summary>
        [Theory]
        [InlineData("RSSSS", "H>>HH", 7, 8, 9)]
        [InlineData("RSSSS", "HH<<H", 7, 6, 5)]
        [InlineData("RSSSS", "HAA>H", 8, 9)]      // 隔壁是别的组，各算各的
        public void Two_cells_fire_once_from_the_front(string first, string second, int from, params int[] cells)
        {
            var result = Launch(new[] { first, second });
            var shot = Assert.Single(Shots(result));
            Assert.Equal((from, state.Board.At(Layer.Main, from), second.Contains('<') ? Directions.Left : Directions.Right), (shot.To, Entity.None, shot.Traits.Direction));
            Assert.Equal(cells, Cells(result));
        }

        /// <summary>一颗就占两格的也一样：占的格子跟着朝向转，只射一次，从最前面打出去，只有一格宽。</summary>
        [Theory]
        [InlineData(Directions.Right, "RSSSS/HT.HH", "...../.TT..", 8, 9)]
        [InlineData(Directions.Left, "RSSSS/HHT.H", "...../..TT.", 6, 5)]
        [InlineData(Directions.Up, "RHS/SHS/STS/S.S", ".../.../.T./.T.", 4, 1)]
        [InlineData(Directions.Down, "RTS/S.S/SHS/SHS", ".T./.T./.../...", 7, 10)]
        public void One_piece_of_two_cells_turns_with_its_facing(Directions side, string rows, string shown, params int[] cells)
        {
            AddTall(side);
            state = runner.NewGame(board.Config(rows.Split('/'), goals: Wants(1, "fruit", 1)), 1);
            Assert.Equal(shown.Split('/'), board.Draw(state).Select(row => string.Concat(row.Select(letter => letter == 'T' ? 'T' : '.'))));
            var result = Hit(0);
            Assert.Equal(side, Assert.Single(Shots(result)).Traits.Direction);
            Assert.Equal(cells, Cells(result));
        }

        /// <summary>放不放得下，也照转过来以后的算。</summary>
        [Theory]
        [InlineData(Directions.Right, "RS/T.", true)]
        [InlineData(Directions.Right, "RT/..", false)]     // 右边出界
        [InlineData(Directions.Left, "R./TS", false)]      // 右边有石头
        [InlineData(Directions.Up, "RT/S.", true)]
        [InlineData(Directions.Down, "R./T.", false)]      // 下面出界
        public void A_level_is_read_with_the_turned_cells(Directions side, string rows, bool fits)
        {
            AddTall(side);
            var errors = board.ErrorsOf(rows.Split('/'), goals: Wants(1, "fruit", 1));
            if (fits) Assert.Empty(errors); else Assert.Contains(errors, error => error.Contains("放不下"));
        }

        [Fact]
        public void It_fires_up_and_down_as_well()
        {
            Assert.Equal(new[] { 4, 1 }, Cells(Launch(new[] { "RHS", "SHS", "S^S", "S^S" })));
            Assert.Equal(new[] { 7, 10 }, Cells(Launch(new[] { "RvS", "SvS", "SHS", "SHS" })));
        }

        /// <summary>打不坏，挡住下面，打到它也不会射。</summary>
        [Fact]
        public void A_blast_does_nothing_to_the_launcher()
        {
            state = runner.NewGame(board.Config(new[] { "R>G" }, ground: new[] { "sss" }, goals: Wants(1, "fruit", 1)), 1);
            Assert.Empty(Shots(Hit(1)));
            Assert.Equal((".>.", 2), (board.Draw(state)[0], Ground(1)));
        }

        // ---- 打到空 ----

        /// <summary>三点血的打三下，接着打后面的；只有一条 Attacked。</summary>
        [Fact]
        public void The_anchor_stays_on_a_cell_until_it_is_empty()
        {
            var result = Launch(new[] { "RSSSS", ">h.GH" });
            Assert.Equal(new[] { (6, 2), (6, 1), (6, 0), (8, 0), (9, 1) }, Blows(result));
            Assert.Single(Shots(result));
        }

        /// <summary>打掉一层接着打下一层：木箱两下、里面的水果一下、铺在地上的雪两下。</summary>
        [Fact]
        public void It_goes_down_through_every_layer()
        {
            board.Add('X', GroupBoard.Piece("crate", "木箱", GroupBoard.Health(2), Set(new Container { Allowed = PieceSet.Of(new[] { board.Ref("fruit") }) })), 0,
                new Opening(GameComponents.All.Get<Container>().Openings.Single(), board.Ref("fruit"), new[] { TestBoard.Opening<PieceColor>((int)Colors.Blue) }));
            Assert.Equal(new[] { (4, 1), (4, 0), (4, 0), (4, 1), (4, 0) }, Blows(Launch(new[] { "RSS", ">XS" }, new[] { "...", ".s." })));
            Assert.Equal(new[] { 0, 0 }, new[] { state.Board.Top(4).Id, Ground(4) });
        }

        /// <summary>盖在上面的先打掉，再打下面的。</summary>
        [Fact]
        public void It_takes_the_cover_off_first()
        {
            state = runner.NewGame(board.Config(new[] { "RSS", ">GS" }, cover: new[] { "...", ".i." }, goals: Wants(1, "fruit", 1)), 1);
            Assert.Equal(new[] { (4, 1), (4, 0), (4, 0) }, Blows(Hit(0)));
        }

        /// <summary>打不坏的、不吃爆炸的，挨一下就过去，下面的没事；没有东西、只有雪的格照样打。</summary>
        [Fact]
        public void What_cannot_break_is_struck_once_and_keeps_shielding()
        {
            var result = Launch(new[] { "RSSSS", ">HSG." }, new[] { ".....", ".ssss" });
            Assert.Equal(new[] { (6, 1), (8, 0), (8, 1), (8, 0), (9, 1), (9, 0) }, Blows(result));
            Assert.Equal(new[] { 2, 2, 0, 0 }, new[] { 6, 7, 8, 9 }.Select(Ground));
        }

        /// <summary>打空以后又回满的，等于没有变，不再接着打。</summary>
        [Fact]
        public void What_fills_up_again_is_not_hit_forever()
        {
            Assert.Equal(new[] { (6, 1), (6, 0), (8, 0) }, Blows(Launch(new[] { "RSSSS", ">KSGS" })));
            Assert.Equal(2, TestBoard.HealthAt(state, 1, 1));
        }

        /// <summary>锚到了以后才在这一格出现的不打。</summary>
        [Fact]
        public void What_appears_meanwhile_is_not_hit()
        {
            Assert.Equal(new[] { 6, 8 }, Cells(Launch(new[] { "RSSSS", ">ESGS" })));
            Assert.Equal(Colors.Pink, state.World.Get<PieceColor>(state.Board.Top(6)).Value);
        }

        /// <summary>护盾没了也算变了；平常「打掉护盾的那一次只算一下」，锚的每一下都是新的一次。</summary>
        [Fact]
        public void A_broken_shield_counts_as_a_change()
        {
            Assert.Equal(new[] { (6, 2), (6, 1), (6, 0) }, Blows(Launch(new[] { "RSSSS", ">PSSS" })));
        }

        /// <summary>占多格打不坏的，盖住两格也只挨一下；按格受伤、有护盾的，在第一格就一直打到没了。</summary>
        [Fact]
        public void A_wide_piece_is_struck_from_one_cell_only()
        {
            Assert.Equal(new[] { (6, 1), (8, 0) }, Blows(Launch(new[] { "RSSSS", ">O.GS", "S..SS" })));
            Assert.Equal(new[] { (6, 4), (6, 3), (6, 2), (6, 1), (6, 0), (8, 0) }, Blows(Launch(new[] { "RSSSS", ">C.GS", "S..SS" })));
        }

        /// <summary>每一下都算新的一次，切割机一直收到那一格空。</summary>
        [Fact]
        public void A_chain_retracts_until_the_cell_is_empty()
        {
            AddChains();
            var result = Launch(new[] { "RSSS", ">bbb" });
            Assert.Equal(new[] { 5, 5, 5 }, Cells(result));
            Assert.Equal(new[] { 7, 6, 5 }, result.Events.Where(e => e.Kind == EventKind.Died && e.To > 4).Select(e => e.To).ToArray());
        }

        /// <summary>收割机走开以后，接着打它原来那一格下面的；同一只锚追上它，不再让它走一格。</summary>
        [Fact]
        public void A_head_that_walks_away_is_struck_once()
        {
            AddChains();
            var result = Launch(new[] { "RSSSS", ">JWWS" }, new[] { ".....", ".sss." });
            Assert.Equal(new[] { 6, 6, 6, 8, 8 }, Cells(result));
            Assert.Equal(new[] { 0, 2, 0 }, new[] { 6, 7, 8 }.Select(Ground));
            Assert.Equal(".JW.", board.Draw(state)[1].Substring(1));
        }

        /// <summary>麦子只是铺好的路，挡不住下面，平常的爆炸也一样；连接点挡得住。</summary>
        [Fact]
        public void The_path_of_a_walking_head_does_not_shield()
        {
            AddChains();
            Launch(new[] { "RSSSS", ">WWSS", "SSJSS" }, new[] { ".....", ".ss..", "....." });
            Assert.Equal((0, 0), (Ground(6), Ground(7)));

            state = runner.NewGame(board.Config(new[] { "JW", "BQ", "SB" }, ground: new[] { "ss", "ss", ".." }), 1);
            Hit(1);
            Hit(3);
            Assert.Equal((1, 2), (Ground(1), Ground(3)));
        }

        /// <summary><c>b</c> 是第 5 组朝右的宝石切割机，<c>J</c>、<c>W</c> 是第 6 组的收割机和麦子，<c>B</c>、<c>Q</c> 是第 7 组的妖怪书和连接点。</summary>
        void AddChains()
        {
            ComponentValue Chained(ChainKind kind) => Set(new Chain { Kind = kind });
            board.Add('b', GroupBoard.Piece("cutter", "宝石切割机", GroupBoard.Hard, GroupBoard.Numbered, Set<PieceDirection>(), Chained(ChainKind.TailRetracts)), 5, Facing(Directions.Right))
                .Add('J', GroupBoard.Piece("harvester", "收割机", GroupBoard.Hard, GroupBoard.Numbered, Chained(ChainKind.HeadWalks)), 6).Add('W', GroupBoard.Piece("wheat", "麦子", GroupBoard.Numbered), 6)
                .Add('B', GroupBoard.Piece("book", "妖怪书", GroupBoard.Hard, GroupBoard.Numbered, Chained(ChainKind.BothEnds)), 7).Add('Q', GroupBoard.Piece("point", "连接点", GroupBoard.Numbered), 7);
        }

        // ---- 滚木 ----

        /// <summary>并排的两节各滚一排，每一格只打一下。</summary>
        [Fact]
        public void Each_section_of_a_log_rolls_its_own_row()
        {
            state = runner.NewGame(board.Config(new[] { "ShG", "SHS", "nLL" }, goals: Wants(1, "short-nail", 1)), 1);
            var result = Hit(6);
            Assert.Equal(new[] { 7, 8 }, Shots(result).Select(shot => shot.To));
            Assert.Equal(new[] { (4, 1), (1, 2), (2, 0) }, Blows(result));
            Assert.Equal("...", board.Draw(state)[2]);
        }

        /// <summary>钉子打伤了不算，打掉才算。</summary>
        [Fact]
        public void Only_a_nail_that_is_gone_releases_the_log()
        {
            state = runner.NewGame(board.Config(new[] { "NSS", "MGG" }, goals: Wants(1, "nail", 1)), 1);
            Assert.Empty(Shots(Hit(0)));
            Assert.Equal(new[] { 4, 5 }, Cells(Hit(0)));
        }

        // ---- 内容 ----

        [Fact]
        public void Mistakes_are_explained()
        {
            PieceDef Ship(Explosion explosion, params ComponentValue[] more) => GroupBoard.Piece("ship", "船", more.Append(GroupBoard.Health(1)).Append(Set(explosion)).ToArray());
            var ahead = new Explosion { Area = new Area(AreaShape.Ahead), Damage = 1, Count = 1, UntilEmpty = YesNo.Yes };
            Assert.Empty(board.ErrorsOf(Ship(ahead, Set<PieceDirection>())));
            Assert.Contains("「爆炸」的范围选了「向前一排」，就需要「方向-四向」", Assert.Single(board.ErrorsOf(Ship(ahead))));
            ahead.Count = 2;
            Assert.Contains("「次数」就写 1", Assert.Single(board.ErrorsOf(Ship(ahead, Set<PieceDirection>()))));
            var seeker = GroupBoard.Piece("seeker", "寻路", GroupBoard.Health(1), Set<PieceDirection>(), Set(new Seek { Count = 1, Kind = DamageKinds.Explosion, Damage = 1, Area = new Area(AreaShape.Ahead) }));
            Assert.Contains("「寻路」的伤害范围不能选「向前一排」", Assert.Single(board.ErrorsOf(seeker)));
        }

        /// <summary>没有勾就不写出来，所以旧的内容文件不会变。</summary>
        [Fact]
        public void The_option_is_left_out_of_the_file_when_it_is_off()
        {
            string Text(YesNo untilEmpty) => PieceFile.Write(GroupBoard.Piece("ship", "船", GroupBoard.Health(1), Set<PieceDirection>(), Roll(untilEmpty)), TestBoard.Pieces).ToString();
            Assert.DoesNotContain("打到空", Text(YesNo.No));
            Assert.Contains("打到空", Text(YesNo.Yes));
            Assert.Contains("向前一排", Text(YesNo.Yes));
        }

        // ---- 带水 ----

        /// <summary>照实际打到的铺：打碎石头、雪面以后就到底了；打不坏的那一格碰不到底，不铺也不带，后面的照样走。</summary>
        [Theory]
        [InlineData("#.....", "###.#.")]
        [InlineData("..#...", "..#.#.")]
        [InlineData("...#..", "...#..")]
        [InlineData("......", "......")]
        public void An_anchor_lays_water_wherever_it_got_to_the_ground(string water, string wet)
            => Assert.Equal(wet, Watered(Wants(1, "fruit", 1), water, ">GhHGS"));

        /// <summary>只打一下的，这一下才打开的格铺不上，和别的爆炸一样。</summary>
        [Fact]
        public void A_log_lays_water_like_any_other_blast()
            => Assert.Equal("###.#.", Watered(Wants(1, "short-nail", 1), "#.....", "MGnnGS", 8, ground: "......"));

        /// <summary>第二行照着画，第一行只有左上角是水果；打一下 <paramref name="hit"/>，看第二行哪些格有水。</summary>
        string Watered(GroupGoal goal, string water, string row, int hit = 0, string ground = ".s....")
        {
            var config = board.Config(new[] { "RSSSSS", row }, ground: new[] { "......", ground }, goals: goal);
            config.Level.WaterCells = Enumerable.Range(0, 6).Where(x => water[x] == '#').Select(x => 6 + x).ToArray();
            state = runner.NewGame(config, 1);
            Hit(hit);
            return string.Concat(Enumerable.Range(6, 6).Select(cell => state.Board.HasWater(cell) ? '#' : '.'));
        }
    }
}
