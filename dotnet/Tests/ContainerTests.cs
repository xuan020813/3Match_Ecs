using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>「内含物」：壳里装着另一颗，壳被消除后它在原地出现；勾了「里面的参与匹配」，它在壳里也能和旁边的连上。</summary>
    public class ContainerTests
    {
        const DamageKinds Beside = DamageKinds.Splash | DamageKinds.Explosion;

        static ComponentValue C<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);
        static int Id(string id) => TestBoard.IndexOf(id);
        static readonly int Shell = TestBoard.Pieces.Count;

        /// <summary>能装测试里全部占一格的棋子，还有它自己。</summary>
        static readonly PieceSet Everything = PieceSet.Of(Enumerable.Range(0, Shell).Where(i => BoardRules.CanMake(TestBoard.Pieces[i])).Append(Shell).Select(PieceRef.To));
        static PieceDef Make(string id, YesNo matches, params ComponentValue[] more) => new PieceDef(id, "壳", new Blueprint(more.Append(C(new Container { Allowed = Everything, Matches = matches }))));

        static readonly PieceDef Crate = Make("crate", YesNo.No, C(new Health { Max = 3, Takes = Beside }));
        static readonly PieceDef Cage = Make("cage", YesNo.Yes, C(new Health { Max = 1, Takes = DamageKinds.Explosion }));
        static readonly PieceDef MagicChain = Make("magic-chain", YesNo.Yes);
        static readonly PieceDef DryadChest = Make("dryad-chest", YesNo.No, C(new Health { Max = 3, Takes = Beside }), C<Swappable>(), C<Fallable>());
        /// <summary>吃「匹配」的壳，一下就碎，还能换位置。现在没有这种棋子，用来试最难的情形。</summary>
        static readonly PieceDef Glass = Make("glass", YesNo.Yes, C(new Health { Max = 1, Takes = DamageKinds.Match }), C<Swappable>());

        static Opening Holds(int piece, params Opening[] inner) => new Opening(GameComponents.All.Get<Container>().Openings.Single(), PieceRef.To(piece), inner);
        static Opening Holds(Colors color) => Holds(0, TestBoard.Opening<PieceColor>((int)color));
        static Opening Starts(int health) => TestBoard.Opening<Health>(health);

        /// <summary>记下上场时通知了谁，那时在不在棋盘上。</summary>
        sealed class Witness : IOnSpawned
        {
            public readonly List<(Entity, bool)> Seen = new List<(Entity, bool)>();
            void IOnSpawned.OnSpawned(GameState state, Entity entity) => Seen.Add((entity, state.World.Get<Unit>(entity).OnBoard));
        }

        readonly Witness witness = new Witness();
        readonly BoardRunner runner;
        public ContainerTests() { runner = new BoardRunner(GameSystems.Reactions.Append(witness).ToArray()); }

        static GameConfig Config(PieceDef shell, Opening[] openings, params string[] main) => TestBoard.Config(main, custom: shell, rules: TestBoard.BallRules).Set(openings);
        GameState Open(PieceDef shell, Opening[] openings, params string[] main) => runner.NewGame(Config(shell, openings, main), 1);
        GameState Open(PieceDef shell, Colors inside, params string[] main) => Open(shell, new[] { Holds(inside) }, main);
        static Entity Inside(GameState state, int cell) => state.World.Get<Container>(state.Board.Top(cell)).Held;
        static GameEvent[] Of(IEnumerable<GameEvent> events, EventKind kind) => events.Where(e => e.Kind == kind).ToArray();

        // ---- 壳碎了，里面的出来 ----

        /// <summary>木箱：三下打掉，里面的在原地出现，事件说得出是从哪个壳里出来的。</summary>
        [Fact]
        public void When_the_shell_is_gone_what_is_inside_appears_in_its_place()
        {
            var sandbox = new Sandbox(Config(Crate, new[] { Holds(Colors.Blue) }, "S?S"));
            Entity shell = sandbox.State.Board.Top(1), inside = Inside(sandbox.State, 1);
            for (int left = 2; left > 0; left--)
            {
                sandbox.Hit(1, DamageKinds.Splash);
                Assert.Equal((left, shell), (TestBoard.HealthAt(sandbox.State, 1, 0), sandbox.State.Board.Top(1)));
            }
            sandbox.Hit(1, DamageKinds.Explosion);
            Assert.Equal(new[] { "SBS" }, TestBoard.Draw(sandbox.State));
            Assert.Equal(inside, sandbox.State.Board.Top(1));

            var events = sandbox.State.Events.ToList();
            var e = Assert.Single(Of(events, EventKind.Released));
            Assert.Equal((inside, shell, 1, 1, 0, Colors.Blue), (e.Entity, e.Other, e.From, e.To, e.Piece, e.Traits.Color));
            Assert.Equal(EventKind.Died, events[events.IndexOf(e) - 1].Kind);
        }

        /// <summary>打碎壳的那一次打不到它，下一次就打得到。</summary>
        [Fact]
        public void The_blow_that_opens_the_shell_does_not_reach_it_but_the_next_one_does()
        {
            var one = new[] { Starts(1), Holds(Colors.Red) };
            var state = Open(Crate, one, "?S*", "SSS");
            runner.Step(state, PlayerInput.Click(2));
            Assert.Equal(new[] { "RS.", "SSS" }, TestBoard.Draw(state));

            state = Open(Crate, one, "?S*", "SS*");
            runner.Step(state, PlayerInput.Click(2));
            Assert.Equal(new[] { ".S.", "SS." }, TestBoard.Draw(state));
        }

        [Fact]
        public void An_empty_shell_leaves_nothing()
        {
            var state = Open(Crate, new[] { Starts(1) }, "?S*");
            Assert.True(Inside(state, 0).IsNone);
            runner.Step(state, PlayerInput.Click(2));
            Assert.Equal(new[] { ".S." }, TestBoard.Draw(state));
        }

        /// <summary>里面那一颗自己单独设的都算数，里面还能再套一层。</summary>
        [Fact]
        public void What_was_set_on_the_pieces_inside_is_kept()
        {
            var state = Open(Crate, new[] { Starts(1), Holds(Shell, Starts(2), Holds(Id("rocket"), TestBoard.Opening<PieceAxis>((int)Axes.Vertical))) }, "?");
            Assert.Equal(3, state.World.Count);
            var sandbox = new Sandbox(Config(Crate, new[] { Starts(1), Holds(Shell, Starts(2), Holds(Id("rocket"), TestBoard.Opening<PieceAxis>((int)Axes.Vertical))) }, "?"));
            sandbox.Hit(0, DamageKinds.Splash);
            Assert.Equal(2, TestBoard.HealthAt(sandbox.State, 0, 0));
            sandbox.Hit(0, DamageKinds.Splash);
            sandbox.Hit(0, DamageKinds.Splash);
            Assert.Equal(new[] { "|" }, TestBoard.Draw(sandbox.State));
            Assert.Equal(1, sandbox.State.World.Count);
        }

        // ---- 还在壳里的时候 ----

        /// <summary>换不动、点不动、不会掉，别的也掉不进来。露出来以后照常。</summary>
        [Fact]
        public void Inside_the_shell_it_cannot_be_moved_or_set_off()
        {
            var state = Open(Crate, new[] { Starts(1), Holds(Id("bomb")) }, "RS", "?S", ".S");
            Assert.Equal(new[] { "RS", "?S", ".S" }, TestBoard.Draw(state));
            Assert.Equal(Reject.NotClickable, runner.Step(state, PlayerInput.Click(2)).Reject);
            Assert.Equal(Reject.NotSwappable, runner.Step(state, PlayerInput.Swap(2, 0)).Reject);

            var sandbox = new Sandbox(Config(Crate, new[] { Starts(1), Holds(Id("bomb")) }, "RS", "?S", ".S"));
            sandbox.Hit(2, DamageKinds.Splash);
            Assert.Equal(new[] { ".S", "RS", "*S" }, TestBoard.Draw(sandbox.State));
        }

        /// <summary>壳挡住铺在地上的，里面是可匹配的也一样。</summary>
        [Fact]
        public void The_ground_is_shielded_until_the_shell_is_gone()
        {
            var state = runner.NewGame(TestBoard.Config(new[] { "R?R" }, custom: Cage, ground: new[] { "sss" }).Set(Holds(Colors.Red)), 1);
            Assert.Equal(new[] { 1, 2, 1 }, Enumerable.Range(0, 3).Select(cell => TestBoard.GroundAt(state, cell)));
        }

        /// <summary>造好的时候就通知过上场，露出来不再通知；没露出来以前不在棋盘上。</summary>
        [Fact]
        public void It_is_made_at_the_opening_and_stays_off_the_board()
        {
            var state = Open(Crate, new[] { Starts(1), Holds(Id("fruit")) }, "?S*");
            Entity shell = state.Board.Top(0), inside = Inside(state, 0);
            Assert.Equal((true, false), (state.World.Get<Unit>(shell).OnBoard, state.World.Get<Unit>(inside).OnBoard));
            var color = state.World.Get<PieceColor>(inside).Value;
            Assert.NotEqual(Colors.None, color);   // 没有指定的颜色当场就抽好了

            runner.Step(state, PlayerInput.Click(2));
            Assert.Equal((true, color), (state.World.Get<Unit>(inside).OnBoard, state.World.Get<PieceColor>(inside).Value));
            Assert.Equal(new[] { (inside, false) }, witness.Seen.Where(seen => seen.Item1 == inside));
        }

        /// <summary>还没有露出来的，回合结束时什么也不做。</summary>
        [Fact]
        public void Nothing_happens_to_it_at_the_turn_end()
        {
            var lamp = new PieceDef("lamp", "灯", new Blueprint(C(new Health { Max = 2, Takes = Beside }), C<Regen>(), C(new PieceColor { Options = TestBoard.AllColors }), C(new ColorHit { Kind = ColorHitKind.Changing })));
            var plain = Config(Crate, new[] { Holds(Id("fruit")) }, "?SSS*S*");
            var config = new GameConfig(plain.Pieces.Append(lamp).ToArray(), plain.Rules, plain.Level).Set(Holds(Shell + 1, Starts(1), TestBoard.Opening<PieceColor>((int)Colors.Red)));
            var state = runner.NewGame(config, 1);
            var inside = Inside(state, 0);
            runner.Step(state, PlayerInput.Click(4));
            Assert.Equal((1, Colors.Red), (state.World.Get<Health>(inside).Current, state.World.Get<PieceColor>(inside).Value));
            Assert.DoesNotContain(state.Events, e => e.Entity == inside);
        }

        // ---- 不参与匹配的：木箱 ----

        [Fact]
        public void Inside_a_crate_it_is_not_there_for_matches_and_color_balls()
        {
            Assert.Equal(new[] { "R?R" }, TestBoard.Draw(Open(Crate, Colors.Red, "R?R")));

            // 露在外面的黄有两个，红只有一个；箱子里的红不算。
            var state = Open(Crate, Colors.Red, "YSSSS@", "?S?SRS", "YSSSSS");
            var attack = Of(runner.Step(state, PlayerInput.Click(5)).Events, EventKind.Attacked).Last();
            Assert.Equal(Colors.Yellow, attack.Traits.Color);
            Assert.False(Inside(state, 6).IsNone);
        }

        /// <summary>带颜色的木箱：看壳的颜色，不看里面的。</summary>
        [Fact]
        public void A_colored_crate_goes_by_its_own_color()
        {
            var colored = Make("crate", YesNo.No, C(new Health { Max = 3, Takes = Beside }), C(new PieceColor { Options = TestBoard.AllColors }));
            int After(Colors shell) => TestBoard.HealthAt(Open(colored, new[] { TestBoard.Opening<PieceColor>((int)shell), Holds(Colors.Blue) }, "?RRR"), 0, 0);
            Assert.Equal((2, 3), (After(Colors.Red), After(Colors.Blue)));
        }

        // ---- 参与匹配的：笼子、魔法锁链 ----

        /// <summary>和旁边的同色照样连上，另外两颗消掉，它自己留着，而且只连这一次。</summary>
        [Fact]
        public void A_caged_piece_joins_a_match_and_stays()
        {
            foreach (var shell in new[] { Cage, MagicChain })
            {
                var state = Open(shell, Colors.Red, "RY?S", "SRSS", "SSSS");
                Assert.Equal(Reject.None, runner.Step(state, PlayerInput.Swap(1, 5)).Reject);
                Assert.Equal(new[] { "..?S", "SYSS", "SSSS" }, TestBoard.Draw(state));
                Assert.False(Inside(state, 2).IsNone);
            }
        }

        /// <summary>一颗都不会消的形状不算匹配；有一颗会消的就算。</summary>
        [Fact]
        public void A_shape_in_which_nothing_would_clear_is_not_a_match()
        {
            Assert.Equal(new[] { "???" }, TestBoard.Draw(Open(MagicChain, Colors.Red, "???")));
            Assert.Equal(new[] { "??." }, TestBoard.Draw(Open(MagicChain, Colors.Red, "??R")));

            // 换过去只连上一排锁着的，等于没有效果。
            var state = Open(MagicChain, Colors.Red, "???S", "RYSS");
            Assert.Equal(Reject.NoEffect, runner.Step(state, PlayerInput.Swap(4, 5)).Reject);
            Assert.False(runner.AnyMove(state) || MatchSystem.MatchesAt(state, 0));
        }

        /// <summary>一组照它含有的形状里最靠前的那一行合成，锁着的占一格也算；整个都锁着的形状不算在里面。</summary>
        [Fact]
        public void Locked_pieces_count_for_what_a_match_makes()
        {
            for (ulong seed = 0; seed < 20; seed++)
            {
                var state = runner.NewGame(Config(MagicChain, new[] { Holds(Colors.Red) }, "R?RR"), seed);
                Assert.Equal((3, '?'), (TestBoard.Draw(state)[0].Count(letter => letter != '|'), TestBoard.Draw(state)[0][1]));   // 竖火箭放在空出来的三格里
            }
            // 中间锁着的四格是田字，本来合成无人机；上下两排各靠外面的一颗才连上，都只算三个一排。
            Assert.Equal(new[] { "S??.", ".??S" }, TestBoard.Draw(Open(MagicChain, Colors.Red, "S??R", "R??S")));
        }

        /// <summary>开局盖着冰的笼子：先打冰，冰没了它就只是留着。</summary>
        [Fact]
        public void A_cover_on_the_shell_is_hit_first()
        {
            var state = runner.NewGame(TestBoard.Config(new[] { "R?R" }, cover: new[] { ".i." }, custom: Cage).Set(Holds(Colors.Red)), 1);
            Assert.Equal(1, TestBoard.HealthAt(state, 1, 0));
            Assert.Equal(new[] { ".?." }, TestBoard.Draw(state));
        }

        /// <summary>炸开以后就是普通的一颗，当场就能连上。</summary>
        [Fact]
        public void Out_of_the_cage_it_matches_like_any_other()
        {
            var state = Open(Cage, new[] { Holds(Id("fruit"), TestBoard.Opening<PieceColor>((int)Colors.Red)) }, "SRRSS", "S?SSS", "SSS*S");
            runner.Step(state, PlayerInput.Click(13));
            Assert.Equal(new[] { "S..SS", "SRSSS", "SSS.S" }, TestBoard.Draw(state));
        }

        /// <summary>彩球数得到它，也打得到它那一格，只是笼子不吃「匹配」。</summary>
        [Fact]
        public void A_color_ball_sees_a_caged_piece()
        {
            var state = Open(Cage, Colors.Red, "?S?SY@", "SSSSSS", "RSSSYS");
            var result = runner.Step(state, PlayerInput.Click(5));
            Assert.Equal(Colors.Red, Of(result.Events, EventKind.Attacked).Last().Traits.Color);   // 红三个，黄两个
            Assert.Equal(new[] { "?S?SY.", "SSSSSS", ".SSSYS" }, TestBoard.Draw(state));
        }

        /// <summary>彩球加炸弹：装着东西的不会被换成炸弹，吃「匹配」的壳就照平常挨一下。</summary>
        [Fact]
        public void Neither_the_shell_nor_what_it_holds_is_turned_into_something_else()
        {
            GameState After(PieceDef shell)
            {
                var state = Open(shell, Colors.Red, "?SSSS@*", "SSSSSSS", "SSSSSSS");
                runner.Step(state, PlayerInput.Swap(5, 6));
                return state;
            }
            Assert.Equal('?', TestBoard.Draw(After(MagicChain))[0][0]);
            Assert.Equal('R', TestBoard.Draw(After(Glass))[0][0]);
        }

        /// <summary>寻路只看壳：笼子当障碍，可以选；锁链打不动，从来不选；箱子里装着炸弹也照样选箱子。</summary>
        [Fact]
        public void Seeking_only_looks_at_the_shell()
        {
            int Target(PieceDef shell, Opening inside)
            {
                var state = Open(shell, new[] { inside }, "fS?SR");
                return Of(runner.Step(state, PlayerInput.Click(0)).Events, EventKind.Flew).Single().To;
            }
            Assert.Equal((2, 4, 2), (Target(Cage, Holds(Colors.Red)), Target(MagicChain, Holds(Colors.Red)), Target(Crate, Holds(Id("bomb")))));
        }

        // ---- 合成的落点 ----

        /// <summary>壳被匹配打碎，里面的当场露出来占住那一格：合成的不放那里，哪怕那是玩家换到的终点。</summary>
        [Fact]
        public void What_a_match_makes_never_lands_on_a_piece_that_just_came_out()
        {
            for (ulong seed = 0; seed < 20; seed++)
            {
                var state = runner.NewGame(Config(Glass, new[] { Holds(Colors.Red) }, "RRYR", "SS?S", "SSSS"), seed);
                var shell = state.Board.Top(6);
                var result = runner.Step(state, PlayerInput.Swap(6, 2));
                Assert.Equal(Reject.None, result.Reject);
                Assert.Equal('R', TestBoard.Draw(state)[0][2]);
                Assert.Equal((1, 2), (TestBoard.Draw(state)[0].Count(letter => letter == '|'), TestBoard.Draw(state)[0].Count(letter => letter == '.')));
                Assert.DoesNotContain(Of(result.Events, EventKind.Merged), e => e.Entity == shell);   // 它没有跟着合过去
            }
        }

        /// <summary>整组都是这样的壳：全露出来，这一次什么也不生成；露出来的再连一次才生成。</summary>
        [Fact]
        public void When_every_cell_is_taken_again_nothing_is_made()
        {
            var state = Open(Glass, new[] { Holds(Colors.Red) }, "SSSS", "?R??", "S?SS");
            Assert.Equal(Reject.None, runner.Step(state, PlayerInput.Swap(5, 9)).Reject);
            Assert.Single(Of(state.Events, EventKind.Spawned));
            Assert.Equal((1, 3), (TestBoard.Draw(state)[1].Count(letter => letter == '|'), TestBoard.Draw(state)[1].Count(letter => letter == '.')));
        }

        // ---- 树妖宝箱 ----

        [Fact]
        public void A_chest_moves_with_what_it_holds_and_leaves_it_where_it_dies()
        {
            var rocket = new[] { Starts(1), Holds(Id("rocket"), TestBoard.Opening<PieceAxis>((int)Axes.Horizontal)) };
            Assert.Equal(Reject.NoEffect, runner.Step(Open(DryadChest, rocket, "?R"), PlayerInput.Swap(0, 1)).Reject);   // 换得动，只是没有效果

            var state = Open(DryadChest, rocket, "?SS", ".SS", "RRY", "SSR");   // 先落到底下空着的那一格
            Assert.Equal(new[] { ".SS", "?SS", "RRY", "SSR" }, TestBoard.Draw(state));
            Assert.False(state.World.Get<Unit>(Inside(state, 3)).OnBoard);
            runner.Step(state, PlayerInput.Swap(8, 11));   // 旁边消了三个，它碎了，火箭接着往下落
            Assert.Equal(new[] { ".SS", ".SS", "-..", "SSY" }, TestBoard.Draw(state));
        }

        /// <summary>没有设的随机装一种：开着替换表时换成对应的那种，自己也带「内含物」的不抽。</summary>
        [Fact]
        public void An_unset_chest_gets_a_random_piece()
        {
            var pool = PieceSet.Of(new[] { Id("bomb"), Id("ball"), Id("drone"), Shell }.Select(PieceRef.To));
            var chest = new PieceDef("dryad-chest", "树妖宝箱", new Blueprint(C(new Container { Allowed = pool, Random = YesNo.Yes })));
            var config = TestBoard.Config(new[] { "?" }, custom: chest, rules: TestBoard.SuperRules);
            HashSet<int> Seen(params string[] keys) => Enumerable.Range(0, 60).Select(seed =>
            {
                var state = runner.NewGame(config, (ulong)seed, keys);
                return state.World.Get<Unit>(Inside(state, 0)).Piece;
            }).ToHashSet();
            Assert.Equal(new[] { Id("bomb"), Id("ball"), Id("drone") }.ToHashSet(), Seen());
            Assert.Equal(new[] { Id("bomb"), Id("super-ball"), Id("drone") }.ToHashSet(), Seen("super"));

            config.Set(Holds(Id("drone")));
            Assert.Equal(new[] { Id("drone") }.ToHashSet(), Seen());   // 设了的照设的
        }

        // ---- 壳不是被打掉的 ----

        /// <summary>壳离场，里面的跟着没有，也没有事件；被顶替是死亡，露出来的也一起被顶替。</summary>
        [Fact]
        public void When_the_shell_leaves_what_it_holds_is_gone_and_when_it_is_replaced_both_die()
        {
            var state = Open(Crate, new[] { Holds(Shell, Holds(Colors.Red)) }, "?");
            Assert.Equal(3, state.World.Count);
            BoardActions.Turn(state, state.Board.Top(0), Id("stone"));
            Assert.Equal((1, "S"), (state.World.Count, TestBoard.Draw(state)[0]));
            Assert.Equal(new[] { EventKind.Left, EventKind.Spawned }, state.Events.Select(e => e.Kind));

            state = Open(Crate, new[] { Holds(Shell, Holds(Colors.Red)) }, "?");
            BoardActions.Release(state, Entity.None, 0, Id("stone"), 0);
            Assert.Equal((1, "S"), (state.World.Count, TestBoard.Draw(state)[0]));
            Assert.Equal(3, Of(state.Events, EventKind.Died).Count(e => e.Value == state.Events.Last().Value));
        }

        /// <summary>还在壳里的，谁叫它死也没有反应。</summary>
        [Fact]
        public void It_cannot_die_while_it_is_off_the_board()
        {
            var state = Open(Crate, Colors.Red, "?");
            Lifecycle.Die(state, Inside(state, 0));
            Assert.Equal((2, 0), (state.World.Count, state.Events.Count));
        }

        // ---- 开局 ----

        /// <summary>锁着的随机水果也会避开，不会一上来就连成形状；指定了颜色的不动。</summary>
        [Fact]
        public void The_opening_avoids_matches_with_locked_pieces()
        {
            for (ulong seed = 0; seed < 60; seed++)   // 旁边两颗指定了是红的，只有锁着的能换
                Assert.Equal(new[] { "R?R" }, TestBoard.Draw(runner.NewGame(Config(MagicChain, new[] { Holds(Id("fruit")) }, "R?R"), seed)));

            var cells = Enumerable.Range(0, 49).ToArray();
            var reds = new[] { 8, 9, 22, 36 };
            for (ulong seed = 0; seed < 60; seed++)
            {
                var config = new GameConfig(TestBoard.Pieces.Append(MagicChain).ToArray(), TestBoard.BallRules, new LevelDef
                {
                    Id = "locked", Width = 7, Height = 7, Moves = 10, Colors = Colors.Red | Colors.Yellow | Colors.Green | Colors.Blue,
                    Exists = cells.Select(_ => true).ToArray(), Spawns = new[] { new SpawnWeight(0, 1) },
                    Placements = cells.Where(cell => cell % 5 != 0).Select(cell => reds.Contains(cell) ? new Placement(Shell, cell, Holds(Colors.Red))
                        : cell % 2 == 0 ? new Placement(Shell, cell, Holds(Id("fruit"))) : new Placement(0, cell)).ToArray(),
                    RandomCells = cells.Where(cell => cell % 5 == 0).ToArray(),
                });
                var state = runner.NewGame(config, seed);
                int shells = cells.Count(cell => state.World.Has<Container>(state.Board.Top(cell)));
                Assert.Equal(49 + shells, state.World.Count);
                Assert.All(Enumerable.Range(0, state.World.Count), i => Assert.InRange(state.World.At(i).Id, 1, 49 + shells));   // 没有消过再补
                Assert.All(reds, cell => Assert.Equal(Colors.Red, state.World.Get<PieceColor>(Inside(state, cell)).Value));
                Assert.All(cells, cell => Assert.False(MatchSystem.MatchesAt(state, cell)));
            }
        }

        /// <summary>随便玩一阵：在棋盘上的都在它写的那一格，不在的正好各装在一个壳里；重来一遍结果一样。</summary>
        [Fact]
        public void Every_piece_is_either_on_the_board_or_in_one_shell()
        {
            foreach (var shell in new[] { Crate, Cage, MagicChain, DryadChest, Glass })
            {
                var plain = TestBoard.Random(7, 7, bombs: 6, rules: TestBoard.BallRules, colors: Colors.Red | Colors.Yellow | Colors.Green | Colors.Blue, also: new[] { "ball", "drone", "rocket" });
                plain.Level.RandomCells = plain.Level.RandomCells.Where(cell => cell % 4 != 0).ToArray();
                plain.Level.Placements = Enumerable.Range(0, 49).Where(cell => cell % 4 == 0).Select(cell => new Placement(Shell, cell, Holds(Id(cell % 8 == 0 ? "fruit" : "bomb")))).ToArray();
                var config = new GameConfig(plain.Pieces.Append(shell).ToArray(), plain.Rules, plain.Level);
                GameState a = runner.NewGame(config, 5), b = new BoardRunner().NewGame(config, 5);
                Rng first = new Rng(3), second = new Rng(3);
                int steps = 0;
                for (; steps < 60 && RandomPlayer.TryStep(runner, a, ref first, out _, out var result); steps++)
                {
                    RandomPlayer.TryStep(runner, b, ref second, out _, out var same);
                    Assert.Equal(result.Checksum, same.Checksum);
                    Check(a);
                }
                Assert.True(steps > 10, shell.Id + " 只走了 " + steps + " 步");
            }
        }

        static void Check(GameState state)
        {
            var held = new List<Entity>();
            var off = new List<Entity>();
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                var unit = state.World.Get<Unit>(entity);
                if (unit.OnBoard) Assert.Equal(entity, state.Board.At(unit.Layer, unit.Cell));
                else off.Add(entity);
                if (state.World.TryGet(entity, out Container container) && !container.Held.IsNone) held.Add(container.Held);
            }
            Assert.Equal(off.OrderBy(entity => entity.Id), held.OrderBy(entity => entity.Id));
        }

        // ---- 内容文件 ----

        static readonly PieceDef[] Known = { TestBoard.Fruit, new PieceDef("block", "障碍", new Blueprint(), width: 2, height: 2) };

        static string[] Errors(PieceDef shell, string key = "fruit")
        {
            string text = PieceFile.Write(shell, TestBoard.Pieces.Append(shell).ToArray());
            var files = Known.ToDictionary(piece => "pieces/" + piece.Id, piece => PieceFile.Write(piece, Known));
            int from = text.IndexOf("[", text.IndexOf("能装哪几种")), to = text.IndexOf("]", from);
            files["pieces/" + shell.Id] = text.Substring(0, from) + "[\"" + key + "\"]" + text.Substring(to + 1);
            files["rules"] = "{ \"匹配\": [], \"替换\": [], \"组合\": [] }";
            try { return new ContentPack(files).PieceDefs.Count == 3 ? new string[0] : null; }
            catch (ContentException e) { return e.Errors.ToArray(); }
        }

        [Fact]
        public void Mistakes_in_a_piece_are_explained()
        {
            foreach (var shell in new[] { Crate, Cage, MagicChain, DryadChest }) Assert.Empty(Errors(shell));
            Assert.Contains("只能选棋子层上占 1x1 的棋子，障碍不行", Assert.Single(Errors(Crate, "block")));

            var holds = C(new Container { Allowed = Everything });
            Assert.Contains("「内含物」现在只支持棋子层上占 1x1 的棋子", Assert.Single(Errors(new PieceDef("big", "大箱子", new Blueprint(holds), width: 2, height: 2))));
            Assert.Contains("「内含物」现在只支持棋子层上占 1x1 的棋子", Assert.Single(Errors(new PieceDef("lid", "罩子", new Blueprint(holds), Layer.Cover))));
            var health = C(new Health { Max = 1, Takes = DamageKinds.Match });
            Assert.Contains("分不清是谁在匹配", Assert.Single(Errors(Make("a", YesNo.Yes, health, C(new PieceColor { Options = Colors.Red, Matchable = YesNo.Yes })))));
            Assert.Contains("不然会一直匹配下去", Assert.Single(Errors(Make("a", YesNo.Yes, C(new Health { Max = 1, Takes = DamageKinds.Match, KeepsHealth = YesNo.Yes })))));
        }

        /// <summary>关卡里写的一路摆到棋盘上；换掉的棋子，装在里面的也跟着换。</summary>
        [Fact]
        public void A_level_file_says_what_is_inside()
        {
            var pieces = TestBoard.Pieces.Append(Crate).ToArray();
            const string Text = "{ \"名字\": \"测试\", \"步数\": 1, \"颜色\": [\"红\", \"蓝\"], \"补充\": {}, \"图例\": { \"a\": { \"棋子\": \"crate\", \"里面装着\": { \"棋子\": \"fruit\", \"开局颜色\": \"蓝\" } },"
                + " \"b\": { \"棋子\": \"crate\", \"开局血量\": 1, \"里面装着\": \"ball\" }, \"c\": \"crate\" }, \"棋盘\": [ \"abc\" ] }";
            var errors = new List<string>();
            var level = LevelFile.Read(Text, "test", pieces, errors);
            Assert.Empty(errors);
            var state = runner.NewGame(new GameConfig(pieces, TestBoard.SuperRules, level), 1, new[] { "super" });
            Assert.Equal((0, Colors.Blue), (state.World.Get<Unit>(Inside(state, 0)).Piece, state.World.Get<PieceColor>(Inside(state, 0)).Value));
            Assert.Equal((Id("super-ball"), 1), (state.World.Get<Unit>(Inside(state, 1)).Piece, TestBoard.HealthAt(state, 1, 0)));
            Assert.True(Inside(state, 2).IsNone);

            LevelFile.Read(Text.Replace("\"ball\"", "\"block\""), "test", pieces, errors);
            Assert.Contains("壳的「里面装着」能选的有：", Assert.Single(errors));
        }
    }
}
