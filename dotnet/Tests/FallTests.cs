using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>
    /// 下落和补充：先直后斜，谁先谁后，事件够不够画面照着播。
    /// 除了 <see cref="TestBoard"/> 里有的，覆盖层上 <c>l</c> 是树叶（盖着也能落，留在原格），<c>k</c> 是冻冰（盖着也能落，跟着走）；
    /// 棋子层上 <c>p</c> 是换得动的桥洞（下落通道），<c>h</c>、<c>v</c> 是横的、竖的勋章盒（占两格，可下落），写在左上角那一格，另一格写点。
    /// </summary>
    public class FallTests
    {
        static ComponentValue Set<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);

        static readonly (char Letter, PieceDef Piece)[] Own =
        {
            ('l', new PieceDef("leaves", "树叶", new Blueprint(Set(new Health { Max = 1, Takes = DamageKinds.Splash | DamageKinds.Explosion }), Set(new LooseCover { Itself = CoverMove.Stays })), Layer.Cover)),
            ('k', new PieceDef("frost", "冻冰", new Blueprint(Set(new Health { Max = 3, Takes = DamageKinds.Match | DamageKinds.Explosion }), Set(new LooseCover { Itself = CoverMove.Follows })), Layer.Cover)),
            ('p', new PieceDef("arch", "桥洞", new Blueprint(Set<Passage>(), Set<Swappable>()))),
            ('h', new PieceDef("wide", "横勋章盒", new Blueprint(Set(new Health { Max = 2, Takes = DamageKinds.Splash | DamageKinds.Explosion }), Set<Fallable>()), width: 2)),
            ('v', new PieceDef("tall", "竖勋章盒", new Blueprint(Set(new Health { Max = 2, Takes = DamageKinds.Splash | DamageKinds.Explosion }), Set<Fallable>()), height: 2)),
        };

        /// <param name="entrances">补充口在哪几格，不给就是每一列最上面那一格。</param>
        static GameConfig Config(string[] main, string[] cover = null, bool refill = false, int moves = 10, int[] entrances = null)
        {
            var known = new[] { main, cover }.Select(grid => grid?.Select(row => string.Concat(row.Select(c => Own.Any(own => own.Letter == c) ? '.' : c))).ToArray()).ToArray();
            var config = TestBoard.Config(known[0], known[1], refill, moves);
            config.Level.Entrances = entrances?.Select(cell => new Entrance(cell)).ToArray();
            config.Level.Placements = config.Level.Placements.Concat(new[] { main, cover }.Where(grid => grid != null).SelectMany(grid => string.Concat(grid)
                .Select((c, cell) => (Kind: Array.FindIndex(Own, own => own.Letter == c), Cell: cell)).Where(put => put.Kind >= 0)
                .Select(put => new Placement(TestBoard.Pieces.Count + put.Kind, put.Cell)))).ToArray();
            return new GameConfig(TestBoard.Pieces.Concat(Own.Select(own => own.Piece)).ToArray(), config.Rules, config.Level);
        }

        /// <summary>照关卡摆好，只跑一次下落，不匹配。</summary>
        static GameState Fall(string[] main, string[] cover = null, bool refill = false, ulong draws = 0, int[] entrances = null)
        {
            var state = new BoardRunner().Lay(Config(main, cover, refill, entrances: entrances));
            for (ulong i = 0; i < draws; i++) state.Rng.Range(2);
            new FallSystem().Run(state);
            return state;
        }

        /// <summary>画出棋子层，这里自己加的也用自己的字母。</summary>
        static string[] Draw(GameState state) => TestBoard.Draw(state).Select((row, y) => string.Concat(row.Select((letter, x) => letter == '?' ? LetterOf(state, Layer.Main, state.Board.Cell(x, y)) : letter))).ToArray();

        /// <summary>覆盖层上每一格是谁，没有就是点。</summary>
        static string[] Covers(GameState state) => Enumerable.Range(0, state.Board.Height)
            .Select(y => string.Concat(Enumerable.Range(0, state.Board.Width).Select(x => LetterOf(state, Layer.Cover, state.Board.Cell(x, y))))).ToArray();

        static char LetterOf(GameState state, Layer layer, int cell)
        {
            var piece = state.Board.At(layer, cell);
            return piece.IsNone ? '.' : Own[state.World.Get<Unit>(piece).Piece - TestBoard.Pieces.Count].Letter;
        }

        /// <summary>每条下落写成：从哪到哪 @第几步起。补进来的前面加 +。</summary>
        static string[] Moves(GameState state) => state.Events.Select(e => (e.Kind == EventKind.Spawned ? "+" : "") + e.From + "→" + e.To + " @" + e.Value).ToArray();

        // ---- 先直后斜 ----

        [Fact]
        public void A_piece_drops_then_slides_under_what_is_in_the_way_then_drops_again()
        {
            var state = Fall(new[]
            {
                "SR",
                "S.",
                "S.",
                ".S",
                ".S",
            });
            Assert.Equal(new[] { "S.", "S.", "S.", ".S", "RS" }, TestBoard.Draw(state));
            Assert.Equal(new[] { "1→5 @1", "5→6 @3", "6→8 @4" }, Moves(state));
        }

        [Fact]
        public void The_left_one_goes_before_the_right_one()
            => Assert.Equal(new[] { ".SG", "SRS" }, TestBoard.Draw(Fall(new[] { "RSG", "S.S" })));

        [Fact]
        public void A_piece_that_could_slide_either_way_goes_to_the_right()
            => Assert.Equal(new[] { "S.S", ".SR" }, TestBoard.Draw(Fall(new[] { "SRS", ".S." })));

        /// <summary>自己下面还空着，就先直落，不斜着走。</summary>
        [Fact]
        public void A_piece_with_room_below_does_not_slide()
        {
            Assert.Equal(new[] { ".S", "..", "RS" }, TestBoard.Draw(Fall(new[] { "RS", "..", ".S" })));
            Assert.Equal(new[] { ".S", "p.", "R." }, Draw(Fall(new[] { "RS", "p.", ".." })));   // 隔着下落通道也一样
        }

        /// <summary>正上方还有能掉下来的，旁边的不抢，哪怕它一步就能到。</summary>
        [Fact]
        public void The_neighbour_waits_while_something_can_still_come_from_above()
        {
            var state = Fall(new[] { "R.", ".G", ".S", ".S" });
            Assert.Equal(new[] { "..", ".G", ".S", "RS" }, TestBoard.Draw(state));
        }

        /// <summary>挡着的下面隔了一格：左上那一列还有能绕进来的，右边的 B 就不抢最下面那一格。</summary>
        [Fact]
        public void The_neighbour_also_waits_for_what_comes_around()
        {
            Assert.Equal(new[] { "...", ".S.", "SRB", "SGS" }, TestBoard.Draw(Fall(new[] { "R..", "GS.", "S.B", "S.S" })));
            Assert.Equal(new[] { "...", ".S.", "BRS", "SGS" }, TestBoard.Draw(Fall(new[] { "..R", ".SG", "B.S", "S.S" })));
        }

        /// <summary>没有补充的关卡里，上面什么都没有挡着的一列，空着就空着。</summary>
        [Fact]
        public void Nothing_slides_into_a_column_that_is_open_to_the_top()
            => Assert.Equal(new[] { ".R", ".G" }, TestBoard.Draw(Fall(new[] { ".R", ".G" })));

        // ---- 没有格子的地方 ----

        /// <summary>直着也穿不过去：上面的停在那里，或者从旁边绕；底下那一格算上面挡住了，从旁边补。</summary>
        [Fact]
        public void Nothing_falls_past_a_hole()
        {
            Assert.Equal(new[] { "R", " ", "." }, TestBoard.Draw(Fall(new[] { "R", " ", "." })));
            Assert.Equal(new[] { ".S", " .", ".R" }, TestBoard.Draw(Fall(new[] { "RS", " .", ".." })));
            Assert.Equal(new[] { "..", " .", "GR" }, TestBoard.Draw(Fall(new[] { ".G", " R", ".." })));
            Assert.Equal(new[] { "R", "p", " ", "." }, Draw(Fall(new[] { "R", "p", " ", "." })));   // 通道底下就是没有格子的地方，出不去
        }

        /// <summary>顶上就没有格子的也算挡住了，没有补充的关卡也一样。</summary>
        [Fact]
        public void A_hole_at_the_top_also_counts_as_in_the_way()
            => Assert.Equal(new[] { " .", "RS" }, TestBoard.Draw(Fall(new[] { " R", ".S" })));

        // ---- 补充 ----

        /// <summary>没有格子的地方，下面不是补充口：那一段只能从旁边滑进来，滑不到的就空着，不会一直等。</summary>
        [Fact]
        public void Below_a_hole_pieces_only_come_from_the_side()
        {
            var state = Fall(new[] { "..", " .", ".." }, refill: true);
            Assert.DoesNotContain('.', string.Concat(TestBoard.Draw(state)));
            var last = state.Events.Last(e => e.To == 4);
            Assert.Equal((EventKind.Fell, 3), (last.Kind, last.From));

            state = Fall(new[] { ".S.", " S ", "..." }, refill: true);
            Assert.Equal(new[] { 6, 7, 8 }, Gaps(state));   // 两边都到不了
        }

        /// <summary>没有格子的地方，下面就是补充口：从补充口正上方那一行进来，后面的一颗等前面的让开。</summary>
        [Fact]
        public void An_entrance_below_a_hole_lets_new_pieces_in_there()
        {
            var state = Fall(new[] { ".", " ", ".", "." }, refill: true, entrances: new[] { 0, 2 });
            Assert.DoesNotContain(".", TestBoard.Draw(state));
            Assert.Equal(new[] { "+1→3 @1", "+-1→0 @1", "+1→2 @2" }, Moves(state));
        }

        /// <summary>补充口上面有棋子，也不掉进来；它上面那一格空了，没有人补，也从旁边滑。</summary>
        [Fact]
        public void An_entrance_cuts_its_column()
        {
            var state = Fall(new[] { "R", ".", "." }, refill: true, entrances: new[] { 1 });
            Assert.Equal(new[] { "+0→2 @1", "+0→1 @2" }, Moves(state));
            Assert.Equal('R', TestBoard.Draw(state)[0][0]);
            Assert.Equal(new[] { "v", "v" }, Draw(Fall(new[] { "v", ".", "." }, refill: true, entrances: new[] { 2 })).Take(2));   // 占两格的也过不去
        }

        /// <summary>最上面一格不是补充口：从左上、右上滑不进来的就空着，下面的照样从旁边补。</summary>
        [Fact]
        public void A_top_cell_that_is_not_an_entrance_stays_empty()
        {
            var state = Fall(new[] { "..", "..", ".." }, refill: true, entrances: new[] { 1 });
            Assert.Equal(new[] { 0 }, Gaps(state));
            Assert.All(state.Events.Where(e => e.Kind == EventKind.Spawned), e => Assert.Equal(1, state.Board.X(e.To)));
            Assert.Equal(new[] { 0, 1, 2 }, Gaps(Fall(new[] { ".", ".", ".", "." }, refill: true, entrances: new[] { 3 })));
        }

        /// <summary>写明每一列最上面那一格，和没有写完全一样。</summary>
        [Fact]
        public void Writing_the_top_cells_changes_nothing()
        {
            for (ulong seed = 0; seed < 300; seed++)
            {
                var random = new Rng(seed);
                var main = Pair(Scatter(ref random, "RYGBPKRY......SSxphv "));
                int width = main[0].Length;
                var tops = Enumerable.Range(0, width * main.Length).Where(cell => string.Concat(main)[cell] != ' ' && Enumerable.Range(0, cell / width).All(y => main[y][cell % width] == ' ')).ToArray();
                Assert.Equal(Moves(Fall(main, refill: true, draws: seed)), Moves(Fall(main, refill: true, draws: seed, entrances: tops)));
            }
        }

        static int[] Gaps(GameState state) => Enumerable.Range(0, state.Board.CellCount).Where(cell => state.Board.Exists(cell) && state.Board.At(Layer.Main, cell).IsNone).ToArray();

        [Fact]
        public void New_pieces_slide_in_under_what_is_in_the_way()
        {
            var state = Fall(new[] { "S.", ".S" }, refill: true);
            Assert.Equal(new[] { "+-1→1 @1", "1→2 @2", "+-2→1 @1" }, Moves(state));
            Assert.Equal(state.Events[0].Entity, state.Events[1].Entity);
        }

        [Fact]
        public void New_pieces_fill_everything_they_can_reach()
        {
            var state = Fall(new[]
            {
                ".....",
                ".SS..",
                ".....",
                "SSS..",
                ".....",
            }, refill: true);
            Assert.Equal(new[] { 20, 21 }, Gaps(state));   // 左下角这两格的斜上方也都是石头，到不了
        }

        // ---- 盖着也能落 ----

        /// <summary>留在原格的：下面的掉走，上面的落进来，再补进来的也穿得过去，它自己不动。</summary>
        [Fact]
        public void Pieces_fall_out_from_and_in_under_a_cover_that_stays()
        {
            var state = Fall(new[] { "Y", "R", "." }, new[] { ".", "l", "." });
            Assert.Equal(new[] { ".", "Y", "R" }, TestBoard.Draw(state));
            Assert.Equal(new[] { ".", "l", "." }, Covers(state));
            Assert.Equal(2, state.Events.Count);

            state = Fall(new[] { ".", ".", "." }, new[] { "l", "l", "." }, refill: true);
            Assert.DoesNotContain(".", TestBoard.Draw(state));
            Assert.Equal(new[] { "l", "l", "." }, Covers(state));
        }

        /// <summary>斜着滑也一样：从树叶底下滑得出来，也滑得进树叶底下。</summary>
        [Fact]
        public void Pieces_slide_out_from_and_in_under_a_cover_that_stays()
        {
            var state = Fall(new[] { "SR", ".S" }, new[] { ".l", "l." });
            Assert.Equal(new[] { "S.", "RS" }, TestBoard.Draw(state));
            Assert.Equal(new[] { ".l", "l." }, Covers(state));
        }

        /// <summary>跟着走的：下面那一颗怎么走，它就怎么走，各有各的事件。</summary>
        [Fact]
        public void A_cover_that_follows_goes_wherever_its_piece_goes()
        {
            var state = Fall(new[] { "SR", "S.", ".S" }, new[] { ".k", "..", ".." });
            Assert.Equal(new[] { "S.", "S.", "RS" }, TestBoard.Draw(state));
            Assert.Equal(new[] { "..", "..", "k." }, Covers(state));
            Assert.Equal(new[] { "1→3 @1", "1→3 @1", "3→4 @2", "3→4 @2" }, Moves(state));
            Assert.Equal(new[] { Layer.Main, Layer.Cover, Layer.Main, Layer.Cover }, state.Events.Select(e => state.World.Get<Unit>(e.Entity).Layer));
        }

        /// <summary>下面没有棋子的，自己不会掉；落进来一颗以后，就跟着这一颗走。</summary>
        [Fact]
        public void A_cover_over_nothing_waits_for_a_piece_and_then_follows_it()
        {
            Assert.Equal(new[] { "k", "." }, Covers(Fall(new[] { ".", "." }, new[] { "k", "." })));
            var state = Fall(new[] { "R", ".", "." }, new[] { ".", "k", "." });
            Assert.Equal(new[] { ".", ".", "R" }, TestBoard.Draw(state));
            Assert.Equal(new[] { ".", ".", "k" }, Covers(state));
            Assert.Equal(new[] { "0→2 @1", "1→2 @2" }, Moves(state));
        }

        /// <summary>一格只有一个覆盖物：带着冰的落不进树叶底下，就停在上面，树叶底下由旁边的滑进来。</summary>
        [Fact]
        public void A_piece_with_its_own_cover_does_not_go_under_another()
        {
            var state = Fall(new[] { "RG", ".Y", ".S" }, new[] { "k.", "..", "l." });
            Assert.Equal(new[] { "..", "RG", "YS" }, TestBoard.Draw(state));
            Assert.Equal(new[] { "..", "k.", "l." }, Covers(state));
        }

        /// <summary>没有「盖着也能落」的，压住下面的，空格也落不进来。</summary>
        [Fact]
        public void Any_other_cover_still_holds_everything()
            => Assert.Equal(new[] { "R", ".", "G", "." }, TestBoard.Draw(Fall(new[] { "R", ".", "G", "." }, new[] { ".", "i", "i", "." })));

        /// <summary>树叶底下的换不动，也不参与匹配；旁边匹配一次，树叶就没了。</summary>
        [Fact]
        public void A_cover_that_stays_still_takes_the_hits()
        {
            var runner = new BoardRunner();
            var state = runner.NewGame(Config(new[] { "RRG", "YGR", "GGY" }, new[] { "...", "..l", "..." }), 1);
            Assert.Equal(Reject.NotSwappable, runner.Step(state, PlayerInput.Swap(2, 5)).Reject);
            state = runner.NewGame(Config(new[] { "YRG", "RYR", "GGY" }, new[] { "...", "..l", "..." }), 1);
            Assert.Equal(Reject.NoEffect, runner.Step(state, PlayerInput.Swap(1, 4)).Reject);   // 换成 R R R，但右边那颗在树叶底下
            state = runner.NewGame(Config(new[] { "RGR", "YRY", "GYG" }, new[] { "...", "l..", "..." }), 1);
            Assert.Equal(Reject.None, runner.Step(state, PlayerInput.Swap(1, 4)).Reject);
            Assert.Equal(new[] { "...", "...", "..." }, Covers(state));
        }

        /// <summary>内容写错了，读的时候就要说清楚怎么改。</summary>
        static void Complains(PieceDef piece, string message)
            => Assert.Contains(PieceFile.Check(PieceFile.Write(piece, TestBoard.Pieces), piece.Id, TestBoard.Pieces), problem => problem.Contains(message));

        static void Accepts(PieceDef piece) => Assert.Empty(PieceFile.Check(PieceFile.Write(piece, TestBoard.Pieces), piece.Id, TestBoard.Pieces));

        [Fact]
        public void A_loose_cover_has_to_be_a_cover()
        {
            PieceDef Cover(CoverMove itself, Layer layer, int width) => new PieceDef("test", "试", new Blueprint(Set(new LooseCover { Itself = itself })), layer, width, 1);
            Complains(Cover(CoverMove.Stays, Layer.Main, 1), "「盖着也能落」只能给覆盖层的棋子加");
            Complains(Cover(CoverMove.Follows, Layer.Cover, 2), "要占多格，就选「留在原格」");
            Accepts(Cover(CoverMove.Stays, Layer.Cover, 2));
            Assert.All(Own, own => Accepts(own.Piece));
        }

        // ---- 下落通道 ----

        /// <summary>连着几个也一次穿过去，一行还是一步，后面的跟得上；不能停在里面。</summary>
        [Fact]
        public void Pieces_fall_through_a_passage_and_never_stop_in_it()
        {
            var state = Fall(new[] { "R", "G", "p", "p", "." });
            Assert.Equal(new[] { ".", "R", "p", "p", "G" }, Draw(state));
            Assert.Equal(new[] { "1→4 @1", "0→1 @1" }, Moves(state));
            Assert.Equal(new[] { "R", "p" }, Draw(Fall(new[] { "R", "p" })));
        }

        /// <summary>它自己那一格不补；在最顶上时，从它下面那一格补。</summary>
        [Fact]
        public void New_pieces_come_in_below_a_passage_at_the_top()
        {
            var state = Fall(new[] { "p", ".", "." }, refill: true);
            Assert.Equal('p', Draw(state)[0][0]);
            Assert.DoesNotContain(".", Draw(state));
            Assert.Equal(new[] { "+-1→2 @1", "+-2→1 @1" }, Moves(state));

            state = Fall(new[] { "R", "p", ".", "." }, refill: true, entrances: new[] { 1 });   // 中间的补充口也一样
            Assert.Equal(new[] { "R", "p" }, Draw(state).Take(2));
            Assert.Equal(new[] { "+0→3 @1", "+0→2 @2" }, Moves(state));
        }

        /// <summary>斜着滑不进去，也不从它那里斜着滑出来。</summary>
        [Fact]
        public void Nothing_slides_into_or_out_of_a_passage()
        {
            Assert.Equal(new[] { "SR", "pS" }, Draw(Fall(new[] { "SR", "pS" })));
            Assert.Equal(new[] { "SR", "Sp", ".S" }, Draw(Fall(new[] { "SR", "Sp", ".S" })));
        }

        /// <summary>桥洞上盖着压得住的，就过不去了；盖着树叶的照样能过。</summary>
        [Fact]
        public void A_cover_that_holds_also_closes_a_passage()
        {
            Assert.Equal(new[] { "R", "p", "." }, Draw(Fall(new[] { "R", "p", "." }, new[] { ".", "i", "." })));
            Assert.Equal(new[] { ".", "p", "R" }, Draw(Fall(new[] { "R", "p", "." }, new[] { ".", "l", "." })));
            Assert.Equal(new[] { ".", "p", "R" }, Draw(Fall(new[] { "R", "p", "." }, new[] { "k", "l", "." })));
        }

        /// <summary>桥洞换到了别处，通道也跟着换过去。</summary>
        [Fact]
        public void The_passage_moves_with_the_piece()
        {
            var runner = new BoardRunner();
            var state = runner.NewGame(Config(new[] { "YGB", "RSS", "pRR" }), 1);
            Assert.Equal(Reject.None, runner.Step(state, PlayerInput.Swap(3, 6)).Reject);
            Assert.Equal(new[] { ".GB", "pSS", "Y.." }, Draw(state));
        }

        /// <summary>补下来的就是通道时，后面的改从它下面那一格补，不会卡住。</summary>
        [Fact]
        public void A_passage_that_comes_in_from_the_top_works_right_away()
        {
            var config = Config(new[] { ".", ".", "." });
            config.Level.Spawns = new[] { new SpawnWeight(TestBoard.Pieces.Count + Array.FindIndex(Own, own => own.Letter == 'p'), 1) };
            var state = new BoardRunner().Lay(config);
            new FallSystem().Run(state);
            Assert.Equal(new[] { "p", "p", "p" }, Draw(state));
            Assert.Equal(new[] { "+-1→0 @1", "+-2→1 @1", "+-3→2 @1" }, Moves(state));
        }

        [Fact]
        public void A_passage_has_to_be_a_piece_that_stays()
        {
            Complains(new PieceDef("test", "试", new Blueprint(Set<Passage>()), Layer.Cover), "「下落通道」只能给棋子层的棋子加");
            Complains(new PieceDef("test", "试", new Blueprint(Set<Passage>(), Set<Fallable>())), "「下落通道」和「可下落」不能一起加");
        }

        // ---- 占两格的 ----

        /// <summary>下面整条都空了才一起落；差一格也不动，那一格由旁边的滑进来。</summary>
        [Fact]
        public void A_wide_piece_falls_only_when_the_whole_strip_below_is_empty()
        {
            var state = Fall(new[] { "h.", "..", ".." });
            Assert.Equal(new[] { "..", "..", "hh" }, Draw(state));
            Assert.Equal(new[] { "0→4 @1" }, Moves(state));

            Assert.Equal(new[] { "hh", "S." }, Draw(Fall(new[] { "h.", "S." })));
            Assert.Equal(new[] { "hh.", "S.R" }, Draw(Fall(new[] { "h.R", "S.." })));
            Assert.Equal(new[] { "hh.", "SRS" }, Draw(Fall(new[] { "h.R", "S.S" })));
        }

        /// <summary>竖着的，新旧两格可以重叠，一行一行往下。</summary>
        [Fact]
        public void A_tall_piece_falls_through_its_own_cells()
        {
            var state = Fall(new[] { "R", "v", ".", ".", "." });
            Assert.Equal(new[] { ".", ".", "R", "v", "v" }, Draw(state));
            Assert.Equal(new[] { "1→3 @1", "0→2 @1" }, Moves(state));
        }

        /// <summary>下面两颗在同一步里走开，它就跟着走；还能落的时候，旁边的不抢它下面的格子。</summary>
        [Fact]
        public void A_wide_piece_keeps_up_with_what_falls_below_it()
        {
            var state = Fall(new[] { "h..", "R.G", "..S", "S.S" });
            Assert.Equal(new[] { "...", "..G", "hhS", "SRS" }, Draw(state));
            Assert.Equal(new[] { "3→6 @1", "0→6 @1", "6→10 @2" }, Moves(state));
        }

        /// <summary>两格下面隔着的一样远才过得去；不斜着滑，所以挡住了就停在原处。</summary>
        [Fact]
        public void A_wide_piece_crosses_a_passage_only_when_both_halves_can()
        {
            Assert.Equal(new[] { "..", "pp", "hh" }, Draw(Fall(new[] { "h.", "pp", ".." })));
            Assert.Equal(new[] { "hh", "p.", ".." }, Draw(Fall(new[] { "h.", "p.", ".." })));
            Assert.Equal(new[] { "v", "v", "p", "." }, Draw(Fall(new[] { "v", ".", "p", "." })));
            Assert.Equal(new[] { "hh", "  ", ".." }, Draw(Fall(new[] { "h.", "  ", ".." })));
            Assert.Equal(new[] { "hh", " .", ".." }, Draw(Fall(new[] { "h.", " .", ".." })));
            Assert.Equal(new[] { ".hh", "..S" }, Draw(Fall(new[] { ".h.", "..S" })));
        }

        /// <summary>压住其中一格，整颗就掉不了；跟着走的覆盖物，两格上的都跟着走。</summary>
        [Fact]
        public void Covers_on_a_wide_piece_hold_it_or_follow_it()
        {
            Assert.Equal(new[] { "hh", ".." }, Draw(Fall(new[] { "h.", ".." }, new[] { ".i", ".." })));
            var state = Fall(new[] { "h.", ".." }, new[] { "kk", ".." });
            Assert.Equal(new[] { "..", "hh" }, Draw(state));
            Assert.Equal(new[] { "..", "kk" }, Covers(state));
            Assert.Equal(3, state.Events.Count);

            state = Fall(new[] { "v", ".", "." }, new[] { "k", "k", "." });
            Assert.Equal(new[] { ".", "k", "k" }, Covers(state));
            state = Fall(new[] { "v", ".", "." }, new[] { "k", "l", "." });
            Assert.Equal(new[] { "k", "l", "." }, Covers(state));
            Assert.Equal(new[] { "v", "v", "." }, Draw(state));   // 带着冰的那一格，去不了树叶那一格
        }

        [Fact]
        public void Only_pieces_of_up_to_two_cells_can_fall()
        {
            PieceDef Sized(int width, int height, Layer layer = Layer.Main) => new PieceDef("test", "试", new Blueprint(Set<Fallable>()), layer, width, height);
            Accepts(Sized(2, 1));
            Accepts(Sized(1, 2));
            foreach (var piece in new[] { Sized(2, 2), Sized(3, 1), Sized(1, 1, Layer.Cover) })
                Complains(piece, "「可下落」现在只支持棋子层上占 1x1、1x2、2x1 的棋子");
        }

        // ---- 随机的盘面 ----

        /// <summary>没有东西挡路时，和每一列自己掉、自己补一样：一颗只有一段，全部从第 1 步开始。有补充的，一列顶上缺几格也一样。</summary>
        [Fact]
        public void With_nothing_in_the_way_every_piece_falls_once_straight_down()
        {
            for (ulong seed = 0; seed < 300; seed++)
            {
                var random = new Rng(seed);
                bool refill = random.Range(2) == 0;
                var main = Scatter(ref random, "RYG...");
                for (int x = 0; refill && x < main[0].Length; x++)
                    for (int y = random.Range(4) - 2; y >= 0; y--) if (y < main.Length) main[y] = main[y].Remove(x, 1).Insert(x, " ");
                var expected = new List<string>();
                for (int x = 0; x < main[0].Length; x++)
                {
                    int landing = main.Length, entrance = 0;
                    void Land(int from, string prefix)
                    {
                        do landing--; while (landing >= 0 && main[landing][x] == ' ');
                        if (landing >= 0 && landing != from) expected.Add(prefix + (from < 0 ? from : from * main[0].Length + x) + "→" + (landing * main[0].Length + x) + " @1");
                    }
                    for (int y = main.Length - 1; y >= 0; y--) if (main[y][x] != '.' && main[y][x] != ' ') Land(y, "");
                    while (refill && landing > 0) Land(--entrance, "+");
                }
                Assert.Equal(expected.OrderBy(move => move), Moves(Fall(main, refill: refill)).OrderBy(move => move));
            }
        }

        /// <summary>落完以后，哪一格空着都说得出为什么；同一个种子两次一样；只看事件就能播，哪一刻都不会有两颗在同一格。</summary>
        [Fact]
        public void Whatever_the_board_every_gap_has_a_reason_and_the_events_play_back()
        {
            int gaps = 0, slides = 0, pauses = 0;
            for (ulong seed = 0; seed < 3000; seed++)
            {
                var random = new Rng(seed);
                bool refill = random.Range(4) > 0;
                var main = Pair(Scatter(ref random, "RYGBPKRY......SSxphv "));
                var cover = main.Select(row => string.Concat(row.Select(c => c == ' ' || random.Range(4) > 0 ? '.' : "illkk"[random.Range(5)]))).ToArray();
                var cells = string.Concat(main);
                var entrances = !refill || random.Range(3) == 0 ? null : Enumerable.Range(0, cells.Length).Where(cell => cells[cell] != ' ' && random.Range(cell < main[0].Length ? 2 : 6) == 0).ToArray();
                var state = Fall(main, cover, refill, seed, entrances);
                try
                {
                    gaps += CheckGaps(state);
                    var again = Fall(main, cover, refill, seed, entrances);
                    Assert.Equal(state.Checksum(), again.Checksum());
                    Assert.Equal(string.Join("\n", state.Events), string.Join("\n", again.Events));
                    var play = new Playback(new BoardRunner().Lay(Config(main, cover, refill, entrances: entrances)));
                    play.Run(state);
                    slides += play.Slides;
                    pauses += play.Pauses;
                }
                catch (Exception problem)
                {
                    throw new Exception("种子 " + seed + "\n" + string.Join("\n", main) + "\n覆盖\n" + string.Join("\n", cover) + "\n补充口 " + string.Join(" ", entrances ?? new int[0]) + "\n落成\n" + string.Join("\n", Draw(state)) + "\n" + string.Join("\n", state.Events), problem);
                }
            }
            Assert.True(gaps > 500 && slides > 5000 && pauses > 200, gaps + " 个空格，" + slides + " 次斜着滑，" + pauses + " 次停下又走");
        }

        /// <summary>整局里也一样：有合成、爆炸、连消，每一批下落都接得上。</summary>
        [Fact]
        public void Whole_games_play_back_from_their_events()
        {
            var runner = new BoardRunner();
            for (ulong seed = 0; seed < 30; seed++)
            {
                var random = new Rng(seed);
                var main = Pair(Scatter(ref random, "RYGBPK....**Sphv ", 9, 9));
                var cover = main.Select(row => string.Concat(row.Select(c => c == ' ' || random.Range(5) > 0 ? '.' : "ilk"[random.Range(3)]))).ToArray();
                var cells = string.Concat(main);
                var entrances = seed % 3 == 0 ? null : Enumerable.Range(0, cells.Length).Where(cell => cells[cell] != ' ' && random.Range(cell < 9 ? 2 : 8) == 0).ToArray();
                var state = runner.NewGame(Config(main, cover, refill: true, moves: 1000, entrances: entrances), seed);
                for (int i = 0; i < 40; i++)
                {
                    var play = new Playback(state);
                    if (!RandomPlayer.TryStep(runner, state, ref random, out _, out _)) break;
                    play.Run(state);
                    CheckGaps(state);
                }
            }
        }

        /// <summary>每格从 <paramref name="letters"/> 里随便挑一个。</summary>
        static string[] Scatter(ref Rng random, string letters, int width = 0, int height = 0)
        {
            var rows = new string[height > 0 ? height : 1 + random.Range(9)];
            if (width == 0) width = 1 + random.Range(7);
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < width; x++) rows[y] += letters[random.Range(letters.Length)];
            return rows;
        }

        /// <summary>给占两格的腾出另外那一格；腾不出来就换成普通的。</summary>
        static string[] Pair(string[] rows)
        {
            var cells = rows.Select(row => row.ToCharArray()).ToArray();
            var taken = new HashSet<(int, int)>();
            for (int y = 0; y < cells.Length; y++)
                for (int x = 0; x < cells[y].Length; x++)
                {
                    if (taken.Contains((x, y)) || (cells[y][x] != 'h' && cells[y][x] != 'v')) continue;
                    var other = cells[y][x] == 'h' ? (X: x + 1, Y: y) : (X: x, Y: y + 1);
                    if (other.X == cells[y].Length || other.Y == cells.Length || cells[other.Y][other.X] == ' ' || !taken.Add(other)) cells[y][x] = 'R';
                    else cells[other.Y][other.X] = '.';
                }
            return cells.Select(row => new string(row)).ToArray();
        }

        /// <summary>每一个空格，正上方和两侧斜上都没有能来的。返回有几个空格。</summary>
        static int CheckGaps(GameState state)
        {
            var board = state.Board;
            bool refill = state.Config.Level.Spawns.Count > 0;
            bool Lets(int cell) => board.At(Layer.Cover, cell).IsNone || state.World.Has<LooseCover>(board.At(Layer.Cover, cell));
            bool Follows(int cell) => state.World.TryGet(board.At(Layer.Cover, cell), out LooseCover cover) && cover.Itself == CoverMove.Follows;
            bool Free(int cell) => board.Exists(cell) && board.At(Layer.Main, cell).IsNone && Lets(cell);
            bool Through(int cell) => board.Exists(cell) && Lets(cell) && !Free(cell) && state.World.Has<Passage>(board.At(Layer.Main, cell));
            // 下面能停的那一格；没有格子的地方、补充口都过不去，返回 −1
            int Below(int cell)
            {
                do cell += board.Width; while (cell < board.CellCount && Through(cell) && !board.IsEntrance(cell));
                return cell < board.CellCount && board.Exists(cell) && !board.IsEntrance(cell) ? cell : -1;
            }
            bool Fits(int from, int to) => board.At(Layer.Cover, from).IsNone || board.At(Layer.Cover, to).IsNone || !Follows(from);
            bool CanCome(int from, int to)
            {
                var piece = board.At(Layer.Main, from);
                if (piece.IsNone || !state.World.Has<Fallable>(piece) || !Lets(from)) return false;
                var unit = state.World.Get<Unit>(piece);
                if (unit.IsSingleCell) return Fits(from, to);
                if (board.X(from) != board.X(to)) return false;
                var body = Enumerable.Range(0, board.CellCount).Where(cell => board.At(Layer.Main, cell) == piece).ToList();
                return body.All(cell => Lets(cell) && Below(cell) == cell + to - from
                    && (body.Contains(cell + to - from) ? Follows(cell + to - from) || Fits(cell, cell + to - from) : Free(cell + to - from) && Fits(cell, cell + to - from)));
            }
            int gaps = 0;
            for (int cell = 0; cell < board.CellCount; cell++)
            {
                if (!board.Exists(cell) || !Free(cell)) continue;
                gaps++;
                int up = cell, top = cell;
                while (!board.IsEntrance(up) && (up -= board.Width) >= 0 && Through(up)) { }
                Assert.False(up >= 0 && ((board.IsEntrance(up) && (up == cell || Through(up))) || CanCome(up, cell)), "第 " + cell + " 格的正上方还有能来的");
                while ((top -= board.Width) >= 0 && (Through(top) || Free(top))) { }
                if (top < 0 && !refill) continue;   // 没有补充，上面也没有挡着
                foreach (int side in new[] { -1, 1 })
                {
                    int x = board.X(cell) + side, y = board.Y(cell) - 1;
                    if (board.Inside(x, y) && board.Exists(board.Cell(x, y)) && !Through(board.Cell(x, y))) Assert.False(CanCome(board.Cell(x, y), cell), "第 " + cell + " 格的斜上方还有能来的");
                }
            }
            return gaps;
        }

        /// <summary>
        /// 像画面那样，只看事件把棋子搬一遍：同一批下落照同一个时钟，一步一行。每走一步都看有没有两颗在同一层的同一格，下落通道那一格除外。
        /// </summary>
        sealed class Playback
        {
            readonly Board board;
            readonly Dictionary<Entity, (int X, int Y, Layer Layer)> at = new Dictionary<Entity, (int, int, Layer)>();
            readonly HashSet<Entity> passages = new HashSet<Entity>(), wide = new HashSet<Entity>(), tall = new HashSet<Entity>();
            public int Slides, Pauses;

            /// <param name="before">事件发生以前的盘面。</param>
            public Playback(GameState before)
            {
                board = before.Board;
                foreach (var (entity, unit) in Units(before)) at.Add(entity, Of(unit.Cell, unit.Layer));
                passages.UnionWith(at.Keys.Where(before.World.Has<Passage>));
                wide.UnionWith(at.Keys.Where(entity => before.World.Get<Unit>(entity).Width == 2));
                tall.UnionWith(at.Keys.Where(entity => before.World.Get<Unit>(entity).Height == 2));
            }

            static IEnumerable<(Entity, Unit)> Units(GameState state) => Enumerable.Range(0, state.World.Count)
                .Select(i => state.World.At(i)).Select(entity => (entity, state.World.Get<Unit>(entity))).Where(u => u.Item2.Layer != Layer.Ground);

            (int X, int Y, Layer) Of(int cell, Layer layer = Layer.Main) => (board.X(cell), board.Y(cell), layer);

            /// <summary>它现在占的格子。</summary>
            IEnumerable<(int X, int Y, Layer Layer)> Cells(Entity entity)
            {
                var (x, y, layer) = at[entity];
                yield return (x, y, layer);
                if (wide.Contains(entity)) yield return (x + 1, y, layer);
                if (tall.Contains(entity)) yield return (x, y + 1, layer);
            }

            static bool Falls(GameEvent e) => e.Kind == EventKind.Fell || (e.Kind == EventKind.Spawned && e.Value > 0);

            /// <summary>放完，盘面要和核心算出来的一样。</summary>
            public void Run(GameState after)
            {
                var events = after.Events.ToList();
                for (int i = 0; i < events.Count; i++)
                {
                    var e = events[i];
                    if (Falls(e))
                    {
                        var batch = events.Skip(i).TakeWhile(Falls).ToList();
                        Drop(batch);
                        i += batch.Count - 1;
                    }
                    else if (e.Kind == EventKind.Swapped) (at[e.Entity], at[e.Other]) = (at[e.Other], at[e.Entity]);
                    else if (e.Kind == EventKind.Spawned) at.Add(e.Entity, Of(e.To));
                    else if (e.Kind == EventKind.Died || e.Kind == EventKind.Left) at.Remove(e.Entity);
                }
                Assert.Equal(Units(after).ToDictionary(u => u.Item1, u => Of(u.Item2.Cell, u.Item2.Layer)), at);
            }

            void Drop(List<GameEvent> batch)
            {
                var left = batch.GroupBy(e => e.Entity).ToDictionary(g => g.Key, g => new Queue<GameEvent>(g));
                var walking = new Dictionary<Entity, GameEvent>();
                var through = new HashSet<(int, int)>(passages.Where(at.ContainsKey).Select(entity => (at[entity].X, at[entity].Y)));
                for (int step = 1; left.Count > 0 || walking.Count > 0; step++)
                {
                    Assert.True(step < 200, "一直没有播完");
                    var crossing = new HashSet<(int, int, Layer)>();
                    foreach (var (entity, segments) in left.ToList())
                    {
                        if (walking.ContainsKey(entity)) continue;
                        var e = segments.Peek();
                        Assert.True(e.Value >= step, "还没走到就要走下一段：" + e);
                        if (e.Value > step) { Pauses++; continue; }
                        if (e.Kind == EventKind.Spawned) at.Add(entity, (board.X(e.To), e.From, Layer.Main));   // 动身才出现，这一步走完就在补充口里了
                        else Assert.Equal(Of(e.From, at[entity].Layer), at[entity]);
                        walking.Add(entity, segments.Dequeue());
                        if (segments.Count == 0) left.Remove(entity);
                    }
                    foreach (var (entity, e) in walking.ToList())
                    {
                        var (x, y, layer) = at[entity];
                        int side = board.X(e.To) - x;
                        if (side != 0)
                        {
                            Slides++;
                            Assert.Equal((1, y + 1), (Math.Abs(side), board.Y(e.To)));
                            Assert.True(crossing.Add((Math.Min(x, x + side), y, layer)), "两颗在半空交叉：" + e);
                        }
                        at[entity] = (x + side, y + 1, layer);
                        if (y + 1 == board.Y(e.To)) walking.Remove(entity);
                    }
                    var shared = at.SelectMany(p => Cells(p.Key).Select(cell => new KeyValuePair<Entity, (int X, int Y, Layer Layer)>(p.Key, cell))).GroupBy(p => p.Value).FirstOrDefault(g => g.Count() > 1 && !through.Contains((g.Key.X, g.Key.Y)));
                    Assert.True(shared == null, "第 " + step + " 步走完，两颗在同一格：" + (shared == null ? "" : shared.Key + " " + string.Join(" ", shared.Select(p => p.Key))));
                }
            }
        }
    }
}
