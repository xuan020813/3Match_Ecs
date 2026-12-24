using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>「产出」：被消除时、每挨一下、打空时放出别的棋子。</summary>
    public class ProducerTests
    {
        const DamageKinds Beside = DamageKinds.Splash | DamageKinds.Explosion, Under = DamageKinds.Match | DamageKinds.Explosion;

        static ComponentValue C<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);
        static Opening Starts(int health) => TestBoard.Opening<Health>(health);
        static Opening Total(int count) => TestBoard.Opening<Producer>(count);
        static Opening Facing(Directions side) => TestBoard.Opening<PieceDirection>((int)side);

        static readonly PieceDef Medal = GroupBoard.Piece("medal", "勋章", GroupBoard.Health(1), C<Swappable>(), C<Fallable>());
        static readonly PieceDef Vase = GroupBoard.Piece("vase", "花瓶", GroupBoard.Health(2));
        static readonly PieceDef Turtle = GroupBoard.Piece("turtle", "乌龟", C<Swappable>());
        static readonly PieceDef Claw = GroupBoard.Piece("claw", "爪子", GroupBoard.Health(1));
        static readonly PieceDef Leaves = GroupBoard.Piece("leaves", "树叶", Layer.Cover, GroupBoard.Health(1), C(new LooseCover { Itself = CoverMove.Stays }));
        static readonly PieceDef Hive = GroupBoard.Piece("hive", "蜂巢", GroupBoard.Hard);
        static readonly PieceDef Wheat = GroupBoard.Piece("wheat", "麦子", GroupBoard.Numbered);

        static PieceRef Basic(string id) => PieceRef.To(TestBoard.IndexOf(id));
        static ComponentValue Makes(ProduceWhen when, ProduceWhere where, int count, params PieceRef[] pieces) => C(new Producer { When = when, Where = where, Count = count, Pieces = PieceSet.Of(pieces) });
        static ComponentValue Spreads(int size, PieceRef piece) => C(new Producer { Area = new Area(AreaShape.Square, size), Pieces = PieceSet.Of(new[] { piece }) });

        static readonly PieceDef Sculpture = new PieceDef("ice-sculpture", "冰雕", new Blueprint(GroupBoard.Health(5), Spreads(4, Basic("snow"))), width: 2, height: 2);
        static readonly PieceDef SnowMachine = GroupBoard.Piece("snowball-machine", "雪球机", GroupBoard.Health(3), GroupBoard.Numbered, Makes(ProduceWhen.Emptied, ProduceWhere.Anywhere, 3, Basic("snow")));

        static PieceDef Stacked(string id, int count) => GroupBoard.Piece(id, "叠层宝石", C(new Health { Max = 1, Takes = Under }), C<Swappable>(), C<Fallable>(),
            C(new PieceColor { Options = TestBoard.AllColors, Matchable = YesNo.Yes, Irreplaceable = YesNo.Yes }),
            C(new Producer { Where = ProduceWhere.Anywhere, Count = count, SameColor = YesNo.Yes, Pieces = PieceSet.Of(new[] { Basic("fruit") }) }));

        /// <summary>带着勋章、勋章盒和勋章箱：<c>M</c>、<c>H</c>、<c>V</c>、<c>A</c>。</summary>
        static GroupBoard Medals()
        {
            var board = new GroupBoard().Add('M', Medal);
            var makes = Makes(ProduceWhen.Cleared, ProduceWhere.Anywhere, 2, board.Ref("medal"));
            board.Add('H', new PieceDef("box-h", "横向勋章盒", new Blueprint(GroupBoard.Health(2), C<Fallable>(), makes), width: 2), 0, Starts(1));
            board.Add('V', new PieceDef("box-v", "竖向勋章盒", new Blueprint(GroupBoard.Health(2), C<Fallable>(), makes), height: 2), 0, Starts(1));
            return board.Add('A', new PieceDef("medal-case", "勋章箱", new Blueprint(GroupBoard.Health(4), Makes(ProduceWhen.Cleared, ProduceWhere.Anywhere, 1, board.Ref("box-h"), board.Ref("box-v"))), width: 2, height: 2), 0, Starts(1));
        }

        /// <summary>花瓶是 <c>u</c>，朝左、最末一节在右边的花瓶制造机是 <c>&gt;</c>，都是第 1 组。</summary>
        static GroupBoard Vases()
        {
            var board = new GroupBoard().Add('u', Vase);
            return board.Add('>', GroupBoard.Piece("vase-maker", "花瓶制造机", GroupBoard.Hard, GroupBoard.Numbered, C<PieceDirection>(), C(new Chain { Kind = ChainKind.TailRetracts }),
                Makes(ProduceWhen.Struck, ProduceWhere.Anywhere, 1, board.Ref("vase"))), 1, Facing(Directions.Right));
        }

        static Goal All(GroupBoard board, string id, CountKind kind = CountKind.Cleared) => new Goal(board.IndexOf(id), kind, Goal.All);
        static Sandbox Open(GameConfig config, params Goal[] goals) { config.Level.Goals = goals; return new Sandbox(config); }
        static int[] Left(Sandbox sandbox) => sandbox.State.Goals.Select(goal => goal.Left).ToArray();
        static GameEvent[] Released(Sandbox sandbox) => sandbox.State.Events.Where(e => e.Kind == EventKind.Released).ToArray();
        static int[] Grounds(GameState state) => Enumerable.Range(0, state.Board.CellCount).Select(cell => TestBoard.GroundAt(state, cell)).ToArray();
        static void Hit(Sandbox sandbox, int cell, int times = 1) { for (int i = 0; i < times; i++) Assert.True(sandbox.Hit(cell, DamageKinds.Explosion)); }

        // ---- 放满周围一片 ----

        /// <summary>
        /// 冰雕：4×4 里地面空着的都铺，不管上面是什么；已有不满血的补满，满的不变。上面是永远打不掉的就不铺：没有血量的、不扣血的、打空会回满的；
        /// 自己走得开的、和别的一组等着被带走的、目标完成后会离场的除外。
        /// </summary>
        [Fact]
        public void An_ice_sculpture_covers_the_ground_around_it()
        {
            var board = new GroupBoard().Add('I', Sculpture, 0, Starts(1)).Add('h', Hive).Add('M', SnowMachine).Add('T', Turtle).Add('W', Wheat, 1).Add('L', GroupBoard.Piece("mailbox", "猫头鹰信箱", GroupBoard.Hard, C(new Becomes { GoalDone = Fate.Leaves }))).Add('a', TestBoard.Pieces[TestBoard.IndexOf("snow")], 0, Starts(1));
            var sandbox = Open(board.Config(new[] { "xShMS", "TI..S", "W..xS", "L*xgS", "xxxxS" }, new[] { ".....", ".....", "...b.", ".....", "....." }, new[] { "a....", ".....", ".....", "..s..", "....." }), new Goal(board.IndexOf("mailbox"), CountKind.Struck, 9));
            Hit(sandbox, 6);
            Assert.Equal(new[] { 2, 0, 0, 0, 0, 2, 2, 2, 2, 0, 2, 2, 2, 2, 0, 2, 2, 2, 2, 0, 0, 0, 0, 0, 0 }, Grounds(sandbox.State));
            Assert.Equal(2, sandbox.State.World.Get<Health>(sandbox.State.Board.At(Layer.Ground, 0)).Current);

            var released = Released(sandbox);
            Assert.Equal(11, released.Length);
            Assert.Single(released.Select(e => (e.From, e.Other, e.Value)).Distinct());   // 同一批，从左上角那一格放出
            Assert.Equal(0, Assert.Single(sandbox.State.Events, e => e.Kind == EventKind.Healed).To);
        }

        /// <summary>盆栽：3×3 里除了已经有覆盖物的，都盖上树叶，空格和固定的也盖。死的那一下打不到刚撒的。</summary>
        [Fact]
        public void A_bonsai_scatters_leaves_where_nothing_is_covered()
        {
            var board = new GroupBoard().Add('l', Leaves);
            board.Add('P', GroupBoard.Piece("bonsai", "盆栽", GroupBoard.Health(2), C<Swappable>(), C<Fallable>(), Spreads(3, board.Ref("leaves"))), 0, Starts(1));
            var sandbox = Open(board.Config(new[] { ".SxS", "SPSS", "tRxS" }, new[] { "..i.", "l...", "...." }));
            Hit(sandbox, 5);
            Assert.Equal(new[] { "ll..", "lll.", "lll." }, board.Draw(sandbox.State, Layer.Cover));
            Assert.Equal(7, Released(sandbox).Length);
        }

        // ---- 全盘随机 ----

        /// <summary>叠层宝石：换掉的只有没盖着的、异色的普通宝石，空格也算。正好这么多就全用上，不抽随机数。</summary>
        [Fact]
        public void Stacked_gems_turn_other_gems_into_their_color()
        {
            var board = new GroupBoard().Add('T', Stacked("stacked", 3), 0, TestBoard.Opening<PieceColor>((int)Colors.Red)).Add('F', Stacked("other", 3), 0, TestBoard.Opening<PieceColor>((int)Colors.Green));
            var sandbox = Open(board.Config(new[] { "TSGSRSF", "SYS*SGS" }, new[] { ".......", ".....i." }));
            ulong random = sandbox.State.Rng.State;
            var red = sandbox.State.Board.Top(4);
            Hit(sandbox, 0);
            Assert.Equal(new[] { "RSRSRSG", "SRS*SGS" }, TestBoard.Draw(sandbox.State));
            Assert.Equal((red, random), (sandbox.State.Board.Top(4), sandbox.State.Rng.State));
        }

        /// <summary>同时没了的几颗，先没的先放，后一颗看前一颗放完的盘面。</summary>
        [Fact]
        public void The_first_to_go_releases_first()
        {
            var board = new GroupBoard().Add('T', Stacked("stacked", 3), 0, TestBoard.Opening<PieceColor>((int)Colors.Red)).Add('F', Stacked("other", 3), 0, TestBoard.Opening<PieceColor>((int)Colors.Green));
            var sandbox = Open(board.Config(new[] { "TSFS&" }));
            sandbox.Destroy(4);
            Assert.Equal(new[] { "GSGSG" }, TestBoard.Draw(sandbox.State));
            Assert.Equal(new[] { Colors.Red, Colors.Red, Colors.Red, Colors.Green, Colors.Green, Colors.Green }, Released(sandbox).Select(e => e.Traits.Color));
            Assert.Equal(2, Released(sandbox).Select(e => e.Value).Distinct().Count());
        }

        /// <summary>格子比要放的多，随机挑，一格只用一次；种子一样，结果就一样。</summary>
        [Fact]
        public void With_more_room_than_needed_the_cells_are_drawn()
        {
            string[] Play()
            {
                var board = new GroupBoard().Add('T', Stacked("stacked", 5), 0, TestBoard.Opening<PieceColor>((int)Colors.Red));
                var sandbox = Open(board.Config(new[] { "TSGSYSB", "SPSGSYS", "KSBSPSG" }));
                Hit(sandbox, 0);
                return TestBoard.Draw(sandbox.State);
            }
            Assert.Equal(5, string.Concat(Play()).Count(letter => letter == 'R'));
            Assert.Equal(Play(), Play());
        }

        /// <summary>勋章箱：横的、竖的各一个，两格都要放得下。「清除全部勋章」开局就算 4 颗，放出来不变多，每一步都是场上真有的数。</summary>
        [Fact]
        public void A_medal_case_counts_as_the_four_medals_it_leads_to()
        {
            var board = Medals();
            var sandbox = Open(board.Config(new[] { "A.R", "..S", "GSS", "YSS" }), All(board, "medal"), All(board, "box-h"));
            Assert.Equal(new[] { 4, 1 }, Left(sandbox));
            Hit(sandbox, 0);
            Assert.Equal(4, Left(sandbox)[0]);
            Assert.Equal(new[] { "box-h", "box-v" }, Released(sandbox).Select(e => sandbox.State.Config.Pieces[e.Piece].Id));
            Assert.DoesNotContain(sandbox.State.Events, e => e.Kind == EventKind.GoalChanged);
        }

        /// <summary>地方不够就少放，没有放成的从「全部」里去掉。</summary>
        [Fact]
        public void What_finds_no_room_is_taken_off_the_goal()
        {
            var board = Medals();
            var sandbox = Open(board.Config(new[] { "A.S", "..S" }), All(board, "medal"));
            Assert.Equal(new[] { 4 }, Left(sandbox));
            Hit(sandbox, 0);   // 2×2 里放了一个横的，竖的就放不下
            Assert.Equal(new[] { "...", "HH." }, board.Draw(sandbox.State));
            Assert.Equal(new[] { 2 }, Left(sandbox));
        }

        [Fact]
        public void A_medal_box_leaves_two_medals_anywhere()
        {
            var board = Medals();
            var sandbox = Open(board.Config(new[] { "RSSS", "SVSS", "S.SS", "SSSG" }), All(board, "medal"));
            Assert.Equal(new[] { 2 }, Left(sandbox));
            Hit(sandbox, 5);
            Assert.Equal(2, string.Concat(board.Draw(sandbox.State)).Count(letter => letter == 'M'));
            Assert.Equal(new[] { 2 }, Left(sandbox));
        }

        /// <summary>寻路按「关卡目标」选的时候，还没有拆的盒子也算能推进。</summary>
        [Fact]
        public void A_seeker_goes_for_what_will_release_the_goal()
        {
            var board = Medals().Add('?', TestBoard.Seeker(new Area(AreaShape.Cell), SeekRule.Goal));
            var sandbox = Open(board.Config(new[] { "?xxH.xx" }), All(board, "medal"));
            sandbox.Destroy(0);
            Assert.Contains(sandbox.State.Events.Single(e => e.Kind == EventKind.Flew).To, new[] { 3, 4 });
        }

        // ---- 从最上面往下 ----

        /// <summary>乌龟窝：先放满最上面一行，剩下的在下一行里抽。</summary>
        [Fact]
        public void A_turtle_nest_starts_from_the_top_row()
        {
            var board = new GroupBoard().Add('T', Turtle);
            board.Add('N', new PieceDef("nest", "乌龟窝", new Blueprint(GroupBoard.Health(5), Makes(ProduceWhen.Cleared, ProduceWhere.FromTop, 3, board.Ref("turtle"))), width: 2, height: 2), 0, Starts(1));
            var sandbox = Open(board.Config(new[] { "SRSSYS", "GSBSGS", "SN.SSS", "S..SRB" }));
            Hit(sandbox, 13);
            var drawn = board.Draw(sandbox.State);
            Assert.Equal(".T..T.", drawn[0]);
            Assert.Equal(1, drawn[1].Count(letter => letter == 'T'));
            Assert.Equal(3, Released(sandbox).Length);
        }

        // ---- 每挨一下 ----

        /// <summary>花瓶制造机：一下一只，一直到收完。「清除全部花瓶」开局就算进去，放出来的不另加。</summary>
        [Fact]
        public void A_vase_maker_makes_one_for_every_section()
        {
            var board = Vases();
            var sandbox = Open(board.Config(new[] { ">>>S", "RSGS", "SYSB" }), All(board, "vase"), All(board, "vase", CountKind.HealthLost));
            Assert.Equal(new[] { 3, 6 }, Left(sandbox));
            for (int made = 1; made <= 3; made++)
            {
                Hit(sandbox, 0);
                Assert.Equal(made, string.Concat(board.Draw(sandbox.State)).Count(letter => letter == 'u'));
                Assert.Equal(new[] { 3, 6 }, Left(sandbox));
            }
            Assert.DoesNotContain('>', string.Concat(board.Draw(sandbox.State)));
        }

        /// <summary>没有地方放，这一下照样收一节，少的那一只从总数里去掉。</summary>
        [Fact]
        public void Without_room_the_section_still_goes()
        {
            var board = Vases();
            var sandbox = Open(board.Config(new[] { ">>", "SS" }, new[] { ".b", ".." }), All(board, "vase"));
            Hit(sandbox, 0);
            Assert.Empty(Released(sandbox));
            Assert.Equal(new[] { ">.", ".." }, board.Draw(sandbox.State));
            Assert.Equal(new[] { 1 }, Left(sandbox));
        }

        // ---- 打空时 ----

        /// <summary>坩埚：第三下放出爪子，血回满，还是原来那一颗。同一轮里多挨的都不算，也照样挡着。</summary>
        [Fact]
        public void A_cauldron_releases_when_emptied_and_fills_up_again()
        {
            var board = new GroupBoard().Add('c', Claw);
            board.Add('U', GroupBoard.Piece("cauldron", "炼金坩埚", GroupBoard.Health(3), Makes(ProduceWhen.Emptied, ProduceWhere.Anywhere, 3, board.Ref("claw"))));
            board.Add('?', TestBoard.Blaster(5));
            var sandbox = Open(board.Config(new[] { "?USSS", "SSRGc" }, ground: new[] { ".s...", "....." }), All(board, "claw"));
            Assert.Equal(new[] { 1 }, Left(sandbox));   // 没有总数的算不准，放出来才算
            var cauldron = sandbox.State.Board.Top(1);
            Assert.Equal(2, TestBoard.GroundAt(sandbox.State, 1));
            sandbox.Destroy(0);
            Assert.Equal((cauldron, 3), (sandbox.State.Board.Top(1), TestBoard.HealthAt(sandbox.State, 1, 0)));
            Assert.Equal(new[] { 2, 1, 0 }, sandbox.State.Events.Where(e => e.Kind == EventKind.Damaged && e.Entity == cauldron).Select(e => e.Value));
            Assert.Equal(3, Released(sandbox).Length);
            Assert.Equal(3, sandbox.State.Events.Single(e => e.Kind == EventKind.Healed).Value);
            Assert.Equal((2, 4), (TestBoard.GroundAt(sandbox.State, 1), Left(sandbox)[0]));
        }

        /// <summary>雪球机：同一组合用一个总数，「清除全部雪面」把剩下的先算进去。只铺在空的、上面换得动的格，已有的不补满。</summary>
        [Fact]
        public void Snowball_machines_share_what_is_left()
        {
            var board = new GroupBoard().Add('M', SnowMachine, 1, Total(4), Starts(1)).Add('T', Turtle).Add('a', TestBoard.Pieces[TestBoard.IndexOf("snow")], 0, Starts(1));
            var sandbox = Open(board.Config(new[] { "MSxRS", "MSTSS", "BxG.*" }, new[] { ".....", ".....", "i...." }, new[] { "...a.", ".....", "....." }), All(board, "snow"), All(board, "snow", CountKind.HealthLost));
            Assert.Equal(new[] { 5, 9 }, Left(sandbox));
            Hit(sandbox, 0);
            Assert.Equal(3, Released(sandbox).Length);
            Assert.Equal(new[] { 1, 1 }, new[] { 0, 5 }.Select(cell => sandbox.State.World.Get<Producer>(sandbox.State.Board.Top(cell)).Left));
            Assert.Equal(new[] { 5, 9 }, Left(sandbox));

            Hit(sandbox, 5);
            Assert.Single(Released(sandbox));   // 还剩一个，正好也只剩一格
            Assert.Equal(new[] { 0, 0, 0, 1, 0, 0, 0, 2, 0, 0, 0, 0, 2, 2, 2 }, Grounds(sandbox.State));
            Assert.Equal(new[] { 5, 9 }, Left(sandbox));
            Hit(sandbox, 5, 3);   // 放完了，只是回满
            Assert.Empty(Released(sandbox));
            Assert.Equal(3, TestBoard.HealthAt(sandbox.State, 0, 1));
        }

        /// <summary>没有地方铺，总数不减。</summary>
        [Fact]
        public void Without_room_nothing_is_used_up()
        {
            var board = new GroupBoard().Add('M', SnowMachine, 0, Total(4), Starts(1));
            var sandbox = Open(board.Config(new[] { "MSx" }), All(board, "snow"));
            Hit(sandbox, 0);
            Assert.Equal((4, 3), (sandbox.State.World.Get<Producer>(sandbox.State.Board.Top(0)).Left, TestBoard.HealthAt(sandbox.State, 0, 0)));
            Assert.Equal(new[] { 4 }, Left(sandbox));
        }

        // ---- 草地 ----

        static readonly PieceDef Flowerbed = new PieceDef("flowerbed", "花丛", new Blueprint(GroupBoard.Health(3), C(new Producer { Waters = YesNo.Yes, Area = new Area(AreaShape.Square, 4) })), width: 2, height: 2);
        static GroupBoard Flowers() => new GroupBoard().Add('f', Flowerbed, 0, Starts(1));

        static Sandbox OpenWet(GameConfig config, int[] water, params Goal[] goals) { config.Level.WaterCells = water; return Open(config, goals); }

        /// <summary>花丛：4×4 里打得到地面的都铺上草地，它自己原来那四格也是。挡着的、盖着的、有雪面的、已经有的都跳过，铺上的计入目标。</summary>
        [Fact]
        public void A_flowerbed_waters_the_cells_around_it()
        {
            var sandbox = OpenWet(Flowers().Config(new[] { "RxRYR", "Yf.BG", "R..*R", "GBGBG", "RYRYR" }, new[] { "...b.", ".....", ".....", ".....", "....." }, new[] { ".....", ".....", ".....", "s....", "....." }), new[] { 2 }, Goal.AllWatered);
            Hit(sandbox, 6);
            Assert.Equal(new[] { 0, 5, 6, 7, 8, 10, 11, 12, 13, 16, 17, 18 }, sandbox.State.Events.Where(e => e.Kind == EventKind.Watered).Select(e => e.To));
            Assert.Equal((24 - 12, 13), (Left(sandbox)[0], sandbox.State.Board.WaterCount));
        }

        /// <summary>只有被消除才洒水，离场的不洒。</summary>
        [Fact]
        public void A_flowerbed_that_leaves_waters_nothing()
        {
            var sandbox = Open(Flowers().Config(new[] { "f.R", "..Y" }));
            Lifecycle.Leave(sandbox.State, sandbox.State.Board.Top(0));
            Hit(sandbox, 2);
            Assert.Equal(0, sandbox.State.Board.WaterCount);
        }

        /// <summary>有水的格不铺雪面，铺满一片的、全盘挑的都一样。</summary>
        [Fact]
        public void Nothing_is_laid_on_water()
        {
            var board = new GroupBoard().Add('I', Sculpture, 0, Starts(1)).Add('M', SnowMachine, 0, Starts(1));
            var sandbox = OpenWet(board.Config(new[] { "RYRY", "GI.B", "B..G", "YRYR" }), new[] { 0, 5, 15 });
            Hit(sandbox, 5);
            Assert.Equal(new[] { 0, 5, 15 }, Enumerable.Range(0, 16).Where(cell => TestBoard.GroundAt(sandbox.State, cell) == 0));

            sandbox = OpenWet(board.Config(new[] { "MYRGB" }), new[] { 1, 2, 3 });
            Hit(sandbox, 0);
            Assert.Equal(new[] { 4 }, Released(sandbox).Select(e => e.To));
        }

        /// <summary>铺满草地：打空又回满的，占着的那格不用铺；以后会打得掉、会离场的要铺，等目标完成才离场的，关卡里要有那条目标。</summary>
        [Fact]
        public void Cells_of_what_never_goes_need_no_grass()
        {
            int first = TestBoard.Pieces.Count;
            int Dry(PieceDef piece, int group = 0, params Goal[] goals)
            {
                var board = new GroupBoard().Add('p', piece, group).Add('o', GroupBoard.Piece("open", "打开的", GroupBoard.Health(1)));
                return Left(OpenWet(board.Config(new[] { "Rp" }), new int[0], goals.Prepend(Goal.AllWatered).ToArray()))[0];
            }
            Assert.Equal(1, Dry(SnowMachine, 1));
            Assert.Equal(1, Dry(GroupBoard.Piece("cauldron", "炼金坩埚", GroupBoard.Health(4), Makes(ProduceWhen.Emptied, ProduceWhere.Anywhere, 3, Basic("fruit")))));
            Assert.Equal(2, Dry(GroupBoard.Piece("shut", "合上的", C(new Becomes { EachTurn = Fate.Turns(PieceRef.To(first + 1)) }))));
            var mailbox = GroupBoard.Piece("mailbox", "猫头鹰信箱", GroupBoard.Hard, C(new Becomes { GoalDone = Fate.Leaves }));
            Assert.Equal(1, Dry(mailbox));
            Assert.Equal(2, Dry(mailbox, 0, new Goal(first, CountKind.Struck, 1)));
        }

        // ---- 配置 ----

        /// <summary>用不到的不用写，也不报错；写出来再读回去一样。</summary>
        [Fact]
        public void What_is_not_needed_can_be_left_out()
        {
            var board = Medals();
            Assert.Empty(board.ErrorsOf(Sculpture));
            Assert.Empty(board.ErrorsOf(SnowMachine));
            Assert.Empty(board.ErrorsOf(Flowerbed));
            foreach (var at in new[] { "box-h", "medal-case" }) Assert.Empty(board.ErrorsOf(board.Config(new[] { "M" }).Pieces[board.IndexOf(at)]));
            Assert.Empty(board.ErrorsOf(Stacked("stacked", 3)));
            Assert.Empty(board.ErrorsOf(GroupBoard.Piece("odd", "多写了范围", GroupBoard.Health(1), C(new Producer { Where = ProduceWhere.Anywhere, Area = new Area(AreaShape.Square, 4), Pieces = PieceSet.Of(new[] { Basic("fruit") }) }))));
        }

        [Fact]
        public void Mistakes_in_a_piece_are_told()
        {
            var board = Medals();
            string One(params ComponentValue[] components) => Assert.Single(board.ErrorsOf(GroupBoard.Piece("odd", "怪", components)));
            var health = GroupBoard.Health(1);
            Assert.Contains("要选「放出什么」，或者勾「铺上草地」", One(health, C<Producer>()));
            Assert.Contains("就不要再选「放出什么」", One(health, C(new Producer { Waters = YesNo.Yes, Pieces = PieceSet.Of(new[] { Basic("snow") }) })));
            Assert.Contains("整片都铺", One(health, C(new Producer { Waters = YesNo.Yes, Where = ProduceWhere.Anywhere })));
            Assert.Contains("永远打不空", One(GroupBoard.Hard, Makes(ProduceWhen.Emptied, ProduceWhere.Anywhere, 1, Basic("fruit"))));
            Assert.Contains("没法以占 1x1 的棋子为中心", One(health, Spreads(4, Basic("snow"))));
            Assert.Contains("就需要「方向-横竖」", One(health, C(new Producer { Area = new Area(AreaShape.Line), Pieces = PieceSet.Of(new[] { Basic("snow") }) })));
            Assert.Contains("「产出」的范围不能选「向前一排」", One(health, C(new Producer { Area = new Area(AreaShape.Ahead), Pieces = PieceSet.Of(new[] { Basic("snow") }) })));
            Assert.Contains("就需要「颜色」", One(health, C(new Producer { SameColor = YesNo.Yes, Pieces = PieceSet.Of(new[] { Basic("fruit") }) })));
            Assert.Contains("自己有的颜色勋章都要有", One(health, C(new PieceColor { Options = Colors.Red }), C(new Producer { SameColor = YesNo.Yes, Pieces = PieceSet.Of(new[] { board.Ref("medal") }) })));
            Assert.Contains("不在棋子层的只能占 1x1，大雪不行", One(health, Spreads(3, Basic("wide-snow"))));
        }

        /// <summary>放出来的又放出它自己，隔着一种也看得出来。</summary>
        [Fact]
        public void A_loop_is_told()
        {
            var board = new GroupBoard().Add('M', Medal);
            int next = board.IndexOf("medal") + 1;
            var egg = GroupBoard.Piece("egg", "蛋", GroupBoard.Health(1), Makes(ProduceWhen.Cleared, ProduceWhere.Anywhere, 1, PieceRef.To(next + 1)));
            var hen = GroupBoard.Piece("hen", "鸡", GroupBoard.Health(1), Makes(ProduceWhen.Cleared, ProduceWhere.Anywhere, 1, PieceRef.To(next)));
            board.Add('e', egg).Add('h', hen);
            Assert.Contains("放出来的又会放出蛋，没有个完", Assert.Single(board.ErrorsOf(egg)));
            Assert.Contains("放出来的又会放出鸡，没有个完", Assert.Single(board.ErrorsOf(hen)));
        }

        [Fact]
        public void Mistakes_about_the_total_are_told()
        {
            var board = Medals().Add('1', SnowMachine, 1, Total(4)).Add('2', SnowMachine, 1, Total(5)).Add('3', SnowMachine, 1).Add('4', SnowMachine, 2, Total(9)).Add('I', Sculpture, 0, Total(3));
            Assert.Empty(board.ErrorsOf(new[] { "1144" }));
            Assert.Contains("组号 1 的几颗合用一个总数", Assert.Single(board.ErrorsOf(new[] { "124" })));
            Assert.Contains("组号 1 的几颗合用一个总数", Assert.Single(board.ErrorsOf(new[] { "134" })));
            Assert.Contains("冰雕不能写「一共能放几个」", Assert.Single(board.ErrorsOf(new[] { "I.", ".." })));
        }
    }
}
