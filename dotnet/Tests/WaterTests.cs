using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>水：谁带着，铺到哪里，铺满算不算完成。盘面照 <see cref="TestBoard"/>，有没有水另外画一张，<c>#</c> 是有。</summary>
    public class WaterTests
    {
        /// <summary>打完一轮时让测试改局面，再数通知过几次目标完成。</summary>
        sealed class Probe : IOnAttacksDone, IOnGoalDone
        {
            public Action<GameState> AttacksDone;
            public int Told;

            void IOnAttacksDone.OnAttacksDone(GameState state)
            {
                var action = AttacksDone;
                AttacksDone = null;   // 只做一次
                action?.Invoke(state);
            }

            void IOnGoalDone.OnGoalDone(GameState state, in Goal goal) => Told++;
        }

        readonly Probe probe = new Probe();
        readonly BoardRunner runner;

        public WaterTests() { runner = new BoardRunner(GameSystems.Reactions.Append(probe).ToArray()); }

        static readonly ComponentSet C = GameComponents.All;
        static readonly ComponentValue Once = C.Value(new Health { Max = 1, Takes = DamageKinds.Explosion }), Clickable = C.Value(new Trigger { OnClick = YesNo.Yes });

        static GameConfig Level(string[] main, string[] water, string[] ground = null, string[] cover = null, BoardRules rules = null, PieceDef custom = null, Goal[] goals = null, bool refill = false)
        {
            var config = TestBoard.Config(main, cover, refill, rules: rules, custom: custom, ground: ground);
            config.Level.WaterCells = string.Concat(water).Select((letter, cell) => (letter, cell)).Where(at => at.letter == '#').Select(at => at.cell).ToArray();
            config.Level.Goals = goals ?? new Goal[0];
            return config;
        }

        GameState Open(string[] main, string[] water, string[] ground = null, string[] cover = null, BoardRules rules = null, PieceDef custom = null, Goal[] goals = null)
            => runner.NewGame(Level(main, water, ground, cover, rules, custom, goals), 1);

        static string[] Wet(GameState state)
            => Enumerable.Range(0, state.Board.Height).Select(y => string.Concat(Enumerable.Range(0, state.Board.Width).Select(x => state.Board.HasWater(state.Board.Cell(x, y)) ? '#' : '.'))).ToArray();

        static int[] Laid(GameState state) => state.Events.Where(e => e.Kind == EventKind.Watered).Select(e => e.To).ToArray();

        /// <summary>走一步，看最后哪些格有水。每一格新铺上的正好有一条事件。</summary>
        string[] After(GameState state, PlayerInput input)
        {
            var before = string.Concat(Wet(state));
            Assert.Equal(Reject.None, runner.Step(state, input).Reject);
            var after = string.Concat(Wet(state));
            Assert.Equal(Enumerable.Range(0, before.Length).Where(cell => before[cell] != after[cell]), Laid(state).OrderBy(cell => cell));
            Assert.Equal(after.Count(letter => letter == '#'), state.Board.WaterCount);
            return Wet(state);
        }

        string[] Click(int cell, string[] main, string[] water, string[] ground = null, string[] cover = null, BoardRules rules = null, PieceDef custom = null)
            => After(Open(main, water, ground, cover, rules, custom), PlayerInput.Click(cell));

        string[] Swap(int from, int to, string[] main, string[] water, string[] ground = null, string[] cover = null, BoardRules rules = null)
            => After(Open(main, water, ground, cover, rules), PlayerInput.Swap(from, to));

        // ---- 一次攻击带不带，铺到哪里 ----

        /// <summary>打到底的格才铺：空的、可匹配的、能触发的；障碍和盖着东西的都挡住。和雪面挨不挨打一样，见 <see cref="GroundTests"/>。</summary>
        [Fact]
        public void A_blast_that_starts_wet_lays_water_wherever_it_reaches_the_ground()
        {
            string[] main = { "R.xS", "n*gt", "RSSS" }, cover = { "....", "....", "i..." };
            Assert.Equal(new[] { "##..", "##..", "...." }, Click(5, main, new[] { "....", ".#..", "...." }, cover: cover));
            Assert.Equal(new[] { "....", "....", "...." }, Click(5, main, new[] { "....", "....", "...." }, cover: cover));
        }

        /// <summary>打一整片的，外圈有水的格只管它自己。</summary>
        [Fact]
        public void A_wet_cell_at_the_edge_of_a_blast_does_not_spread()
            => Assert.Equal(new[] { "#....", "....." }, Click(7, new[] { ".....", "..*.." }, new[] { "#....", "....." }));

        /// <summary>先打完，再铺。画面照着先后播。</summary>
        [Fact]
        public void The_water_comes_after_everything_else_the_attack_did()
        {
            var state = Open(new[] { "R*Y" }, new[] { ".#." });
            var bomb = state.Board.Top(1);
            runner.Step(state, PlayerInput.Click(1));
            var blast = state.Events.SkipWhile(e => e.Kind != EventKind.Attacked || e.Damage != DamageKinds.Explosion).Select(e => (e.Kind, e.To)).ToArray();
            Assert.Equal(new[] { (EventKind.Attacked, 1), (EventKind.Damaged, 0), (EventKind.Died, 0), (EventKind.Damaged, 2), (EventKind.Died, 2), (EventKind.Watered, 0), (EventKind.Watered, 2) }, blast);
            Assert.All(state.Events.Where(e => e.Kind == EventKind.Watered), e => Assert.Equal(bomb, e.Entity));
        }

        /// <summary>这一下才打开的格还铺不上，再来一下才行。地面上铺着的也一样。</summary>
        [Theory]
        [InlineData(1, "#.")]
        [InlineData(2, "##")]
        public void What_this_very_hit_opened_stays_dry(int blasts, string wet)
            => Assert.Equal(new[] { wet + "." }, Click(0, new[] { "?gS" }, new[] { "#.." }, custom: TestBoard.Blaster(blasts)));

        [Theory]
        [InlineData(1, "#.")]
        [InlineData(2, "#.")]   // 雪有 2 点血，第二遍打掉，那一遍还铺不上
        [InlineData(3, "##")]
        public void Something_on_the_ground_keeps_the_water_out(int blasts, string wet)
            => Assert.Equal(new[] { wet + "." }, Click(0, new[] { "?RS" }, new[] { "#.." }, ground: new[] { ".s." }, custom: TestBoard.Blaster(blasts)));

        /// <summary>占多格的，自己占的格有一格有水就算。</summary>
        [Theory]
        [InlineData(0)]
        [InlineData(5)]
        public void A_wide_piece_starts_wet_if_any_of_its_cells_is(int cell)
        {
            var barrel = new PieceDef("barrel", "桶", new Blueprint(Once, Clickable, C.Value(new Explosion { Area = new Area(AreaShape.Board), Damage = 1, Count = 1 })), width: 2, height: 2);
            string[] main = { "?..R", "...S" }, water = { "....", "...." };
            water[cell / 4] = water[cell / 4].Remove(cell % 4, 1).Insert(cell % 4, "#");
            Assert.Equal(new[] { "####", "###." }, Click(0, main, water, custom: barrel));
        }

        // ---- 往两头打的 ----

        [Theory]
        [InlineData("-RYGB", "..#..", "..###")]    // 走到有水的格才带上，前面的不补
        [InlineData("-RxGB", "..#..", "..#..")]    // 挡住了，碰不到它底下的水
        [InlineData("-RxGB", ".#...", ".#.##")]    // 带着水的穿过去接着铺
        [InlineData("RY-GB", ".#...", "##...")]    // 两头各走各的
        [InlineData("RY-GB", "..#..", "#####")]
        public void A_line_picks_water_up_on_its_way_out(string main, string water, string wet)
            => Assert.Equal(new[] { wet }, Click(main.IndexOf('-'), new[] { main }, new[] { water }));

        [Fact]
        public void A_column_does_the_same()
            => Assert.Equal(new[] { ".#", ".#", "..", ".." }, Click(5, new[] { "SR", "SY", "S|", "SG" }, new[] { "..", ".#", "..", ".." }));

        /// <summary>
        /// 三行三列的十字，中心在正中间，它上面那一格有水。三行先走：第二行带上了，铺满一行；三列后走，走到第二行时已经有水，再带到最上面。
        /// </summary>
        [Fact]
        public void Lanes_run_one_after_another()
            => Assert.Equal(new[] { ".###.", "#####", ".....", ".....", "....." },
                Swap(11, 12, new[] { ".....", ".....", ".-*..", ".SS..", "....." }, new[] { ".....", "..#..", ".....", ".....", "....." }, rules: TestBoard.RocketRules));

        // ---- 从哪里出发 ----

        /// <summary>被引爆的只看自己那一格：引爆它的那一次铺上了就带，铺不上就不带。</summary>
        [Theory]
        [InlineData(null, "..#")]
        [InlineData("..s", "...")]
        public void A_piece_set_off_by_another_only_looks_at_its_own_cell(string snow, string end)
        {
            string[] main = { "SSR", "-.|", "SSY" };
            Assert.Equal(new[] { end, snow == null ? "###" : "##.", end }, Click(3, main, new[] { "...", "#..", "..." }, ground: snow == null ? null : new[] { "...", snow, "..." }));
        }

        /// <summary>换出来的两格都看，不管拖的是哪一颗；点出来的只看自己。它自己那一格铺着雪，不会有水。</summary>
        [Fact]
        public void A_swapped_piece_also_looks_at_the_cell_it_was_swapped_with()
        {
            string[] ground = { "s....", "....." }, water = { ".#...", "....." }, spread = { ".##..", "....." };
            Assert.Equal(spread, Swap(1, 0, new[] { "R*G..", "SSSSS" }, water, ground));
            Assert.Equal(spread, Swap(0, 1, new[] { "R*G..", "SSSSS" }, water, ground));
            Assert.Equal(water, Click(0, new[] { "*RG..", "SSSSS" }, water, ground));
        }

        // ---- 组合 ----

        /// <summary>火箭+火箭、火箭+炸弹的每一排各走各的，不看另一格；中心有水就全都带。</summary>
        [Fact]
        public void A_cross_of_lines_only_looks_at_its_center()
        {
            string[] main = { "SYS", "-|G", "SBS" };
            Assert.Equal(new[] { "...", "#..", "..." }, Swap(3, 4, main, new[] { "...", "#..", "..." }, rules: TestBoard.RocketRules));
            Assert.Equal(new[] { ".#.", "###", ".#." }, Swap(3, 4, main, new[] { "...", ".#.", "..." }, rules: TestBoard.RocketRules));
        }

        [Fact]
        public void The_whole_board_is_watered_by_two_wet_balls()
            => Assert.Equal(new[] { "###.", "#..#" }, Swap(0, 1, new[] { "@@RS", "YxtB" }, new[] { "#...", "...." }, rules: TestBoard.BallRules));

        // ---- 寻路 ----

        /// <summary>出发的地方有水，落点就铺；出发的地方是干的，落点有水也不会带到别处。</summary>
        [Theory]
        [InlineData("#....", "##..#")]
        [InlineData(".....", ".....")]
        [InlineData("....#", "....#")]
        public void A_flight_carries_the_water_from_where_it_took_off(string water, string wet)
            => Assert.Equal(new[] { wet }, Click(0, new[] { "d...R" }, new[] { water }));

        /// <summary>落下来还要打一片的：起点或落点有水，这一片都铺；落点被挡住就捡不到。</summary>
        [Theory]
        [InlineData("?S.R.", "#....", "#.###")]
        [InlineData("?S.R.", "...#.", "..###")]
        [InlineData("?S.R.", "..#..", "..#..")]
        [InlineData("?S.g.", "...#.", "...#.")]
        [InlineData("?S.g.", "#....", "#.#.#")]
        public void A_flight_that_hits_an_area_can_pick_it_up_where_it_lands(string main, string water, string wet)
            => Assert.Equal(new[] { wet }, Click(0, new[] { main }, new[] { water }, custom: TestBoard.Seeker(new Area(AreaShape.Square, 3), SeekRule.LowestHealth)));

        [Fact]
        public void A_line_at_the_end_of_a_flight_goes_out_from_there()
            => Assert.Equal(new[] { "......", "....##" }, Click(0, new[] { "?SSSSS", "..R..." }, new[] { "......", "....#." }, custom: TestBoard.Seeker(new Area(AreaShape.Line), Axes.Horizontal, SeekRule.LowestHealth)));

        /// <summary>
        /// 带着火箭的无人机：交换的两格有一格有水，起飞那一下和落点都带。拖过去的终点铺着雪，自己那一格不会有水，看得出另一格一直记着。
        /// </summary>
        [Fact]
        public void A_combined_piece_remembers_both_cells_until_it_lands()
        {
            string[] main = { "d-...", "SSSSS", "..R.." }, ground = { ".u...", ".....", "....." };
            Assert.Equal(new[] { "#....", ".....", "#####" }, Swap(0, 1, main, new[] { "#....", ".....", "....." }, ground, rules: TestBoard.RocketRules));
            Assert.Equal(new[] { ".....", ".....", "....." }, Swap(0, 1, main, new[] { ".....", ".....", "....." }, ground, rules: TestBoard.RocketRules));
        }

        [Fact]
        public void All_three_flights_of_two_drones_carry_it()
        {
            string[] main = { "dd...", "SSSSS", "R.Y.B" };
            Assert.Equal(new[] { "###..", ".....", "#.#.#" }, Swap(0, 1, main, new[] { "#....", ".....", "....." }, rules: TestBoard.DroneRules()));
            Assert.Equal(new[] { ".....", ".....", "#...." }, Swap(0, 1, main, new[] { ".....", ".....", "#...." }, rules: TestBoard.DroneRules()));
        }

        // ---- 匹配 ----

        /// <summary>这一组里，或者交换的另一格，有一格有水就全铺上；旁边受溅射的不算。</summary>
        [Theory]
        [InlineData("..#.", "....", "####", "....")]
        [InlineData("....", "..#.", "####", "..#.")]   // 换上去的红色原来站的地方
        [InlineData("....", "#...", "....", "#...")]   // 只是挨着
        public void One_wet_cell_waters_the_whole_match(string top, string bottom, string wetTop, string wetBottom)
            => Assert.Equal(new[] { wetTop, wetBottom }, Swap(2, 6, new[] { "RRGR", "YBRB" }, new[] { top, bottom }));

        /// <summary>盖着冰的参与匹配，但是打不到底：它底下的水带不出来，也铺不上。</summary>
        [Fact]
        public void A_covered_member_neither_gives_nor_takes()
        {
            string[] main = { "RRGR", "YBRB" }, ice = { "i...", "...." };
            Assert.Equal(new[] { "#...", "...." }, Swap(2, 6, main, new[] { "#...", "...." }, cover: ice));
            Assert.Equal(new[] { ".###", "...." }, Swap(2, 6, main, new[] { ".#..", "...." }, cover: ice));
        }

        /// <summary>一次换出两组，一组一组地算：先算的一组铺湿了交换的那一格，后一组也就带上了。</summary>
        [Theory]
        [InlineData(".....", "#....", ".....", "###..")]
        [InlineData("#....", ".....", "###..", "###..")]
        public void Two_matches_of_one_swap_are_watered_in_turn(string top, string bottom, string wetTop, string wetBottom)
            => Assert.Equal(new[] { wetTop, wetBottom }, Swap(2, 7, new[] { "RRGSS", "GGRSS" }, new[] { top, bottom }));

        /// <summary>红色换下来连成三个，把一排铺湿，包括炸弹原来站的那一格；炸弹在这以后才出发，所以带着水。</summary>
        [Fact]
        public void A_match_made_by_the_swap_wets_the_way_for_the_bomb()
            => Assert.Equal(new[] { "..#.#", "###.#" }, Swap(7, 2, new[] { "SSRS.", "RR*SY" }, new[] { ".....", "#...." }));

        /// <summary>盖在上面的被同组的带走了，这一下接着打到底下的，也就打到了底。</summary>
        [Fact]
        public void A_cell_uncovered_before_its_turn_is_reached()
        {
            var together = new[] { GroupBoard.Health(1), GroupBoard.Numbered, C.Value(new ClearTogether { When = ClearWhen.OneGone }) };
            var board = new GroupBoard().Add('a', GroupBoard.Piece("low", "下", together), group: 1).Add('b', GroupBoard.Piece("lid2", "上", Layer.Cover, together), group: 1);
            var config = board.Config(new[] { "a*R" }, cover: new[] { "..b" });
            config.Level.WaterCells = new[] { 1 };
            Assert.Equal(new[] { ".##" }, After(runner.NewGame(config, 1), PlayerInput.Click(1)));
        }

        // ---- 彩球 ----

        /// <summary>自己或交换的另一格有水：选中的颜色和自己那一格都铺，挨着的不铺。别处有水的不算。</summary>
        [Theory]
        [InlineData("#...", "....", "##..", "...#")]
        [InlineData("....", "...#", "....", "...#")]
        public void A_wet_ball_waters_every_piece_it_clears(string top, string bottom, string wetTop, string wetBottom)
            => Assert.Equal(new[] { wetTop, wetBottom }, Swap(0, 1, new[] { "@R.S", "SS.R" }, new[] { top, bottom }));

        /// <summary>换成别的棋子的格也铺，地面上有东西的不铺，那里的地面也不挨打。换出来的都飞去打箱子。</summary>
        [Fact]
        public void A_conversion_waters_the_cells_it_changes()
        {
            var state = Open(new[] { "@dxR", "SSSR" }, new[] { "#...", "...." }, ground: new[] { "....", "...s" }, rules: TestBoard.BallRules);
            Assert.Equal(new[] { "#..#", "...." }, After(state, PlayerInput.Swap(0, 1)));
            Assert.Equal(2, TestBoard.GroundAt(state, 7));
        }

        /// <summary>换出来的各看各的：终点那一颗跟着玩家，两格都看；别处的只看自己那一格。</summary>
        [Fact]
        public void Only_the_piece_at_the_end_of_the_swap_keeps_the_other_cell()
            => Assert.Equal(new[] { "#.##........" }, Swap(0, 1, new[] { "@*........R." }, new[] { "#..........." }, ground: new[] { ".s........s." }, rules: TestBoard.BallRules));

        // ---- 格子自己的状态 ----

        /// <summary>棋子怎么掉、怎么补、怎么消都和水无关，随机数也一样；只有校验码不同，因为水算局面。</summary>
        [Fact]
        public void Water_changes_nothing_but_itself()
        {
            var plain = TestBoard.Random(7, 7, colors: Colors.Red | Colors.Yellow | Colors.Green | Colors.Blue, bombs: 5, rules: TestBoard.BallRules, also: new[] { "rocket", "drone", "ball" });
            var level = plain.Level;
            var laid = new GameConfig(plain.Pieces, plain.Rules, new LevelDef
            {
                Id = level.Id, Width = level.Width, Height = level.Height, Moves = level.Moves, Colors = level.Colors, Exists = level.Exists,
                RandomCells = level.RandomCells, Spawns = level.Spawns, WaterCells = new[] { 24 },
            });
            GameState a = runner.NewGame(plain, 5), b = runner.NewGame(laid, 5);
            var picker = new Rng(5);
            for (int step = 0; step < 60; step++)
            {
                int cell = picker.Range(49);
                var input = picker.Range(3) == 0 ? PlayerInput.Click(cell) : PlayerInput.Swap(cell, picker.Range(2) == 0 ? cell + 1 : cell + 7);
                Assert.Equal(runner.Step(a, input).Reject, runner.Step(b, input).Reject);
                Assert.Equal(TestBoard.Draw(a), TestBoard.Draw(b));
                Assert.Equal(a.Rng.State, b.Rng.State);
                Assert.DoesNotContain(a.Events, e => e.Kind == EventKind.Watered);
                Assert.Equal(a.Events.Select(e => e.ToString()), b.Events.Where(e => e.Kind != EventKind.Watered).Select(e => e.ToString()));
                Assert.NotEqual(a.Checksum(), b.Checksum());
            }
            Assert.Equal((0, 49), (a.Board.WaterCount, b.Board.WaterCount));   // 走得够久，总会铺满
        }

        [Fact]
        public void The_checksum_knows_which_cells_are_wet()
        {
            ulong Sum(string water) => Open(new[] { "R*Y" }, new[] { water }).Checksum();
            Assert.Equal(5, new[] { "...", "#..", ".#.", "##.", "###" }.Select(Sum).Distinct().Count());
            Assert.Equal(Sum("..."), runner.NewGame(TestBoard.Config(new[] { "R*Y" }), 1).Checksum());
        }

        // ---- 别的系统铺 ----

        /// <summary>给几格一起铺：没有格子的、有水的、地面上有东西的、上面挡着的都跳过，照样有事件、算进目标。</summary>
        [Fact]
        public void Other_systems_can_lay_water_too()
        {
            var state = Open(new[] { "R.xY ", "*SSSS" }, new[] { "...#.", "....." }, ground: new[] { ".s...", "....." }, goals: new[] { Goal.AllWatered });
            Assert.Equal(4 + 1 - 1, state.Goals[0].Left);   // 水果、雪面、箱子、炸弹；石头那四格永远铺不上
            probe.AttacksDone = s => BoardActions.Water(s, Entity.None, new[] { 0, 1, 2, 3, 4, 5 });
            Assert.Equal(new[] { "#..#.", "#...." }, After(state, PlayerInput.Click(5)));
            Assert.Equal(new[] { 0, 5 }, Laid(state));
            Assert.Equal(new[] { (0, 3), (5, 2) }, state.Events.Where(e => e.Kind == EventKind.GoalChanged).Select(e => (e.From, e.Value)));
        }

        // ---- 目标：铺满 ----

        /// <summary>每铺一格少一个，铺完就赢。</summary>
        [Fact]
        public void The_level_is_won_once_everything_is_watered()
        {
            var state = Open(new[] { "R*Y" }, new[] { ".#." }, goals: new[] { Goal.AllWatered });
            Assert.Equal(2, state.Goals[0].Left);
            var result = runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(Outcome.Won, result.Outcome);
            Assert.Equal(1, probe.Told);
            var changes = state.Events.Where(e => e.Kind == EventKind.GoalChanged).ToArray();
            Assert.Equal(new[] { (0, 0, 1), (0, 2, 0) }, changes.Select(e => (e.To, e.From, e.Value)));
            Assert.All(changes, e => Assert.True(e.Entity.IsNone));
        }

        /// <summary>打得掉的障碍、雪面下面也要铺；永远占着地面的不用。</summary>
        [Theory]
        [InlineData("RxS.", "....", null, 3)]
        [InlineData("RxS.", "#...", null, 2)]
        [InlineData("R...", "....", "sss.", 4)]
        [InlineData("R *.", "....", null, 3)]     // 没有的格子
        [InlineData("RY?.", "....", null, 3)]     // 不扣血的打不掉
        public void Cells_that_can_never_be_watered_do_not_count(string main, string water, string ground, int left)
        {
            var hive = new PieceDef("hive", "蜂巢", new Blueprint(C.Value(new Health { Max = 1, Takes = DamageKinds.Splash | DamageKinds.Explosion, KeepsHealth = YesNo.Yes })));
            Assert.Equal(left, Open(new[] { main }, new[] { water }, ground == null ? null : new[] { ground }, custom: hive, goals: new[] { Goal.AllWatered }).Goals[0].Left);
        }

        /// <summary>没有血量，但是会掉、能换、跟着同组离场的，不算永远占着。铺在地上又打不掉的才算。</summary>
        [Fact]
        public void Pieces_that_can_leave_do_not_block_their_cell_for_good()
        {
            int Left(Layer layer, params ComponentValue[] components)
                => Open(new[] { "R?" }, new[] { ".." }, custom: new PieceDef("odd", "怪棋", new Blueprint(components), layer), goals: new[] { Goal.AllWatered }).Goals[0].Left;
            Assert.Equal(1, Left(Layer.Main));
            Assert.Equal(2, Left(Layer.Main, C.Value<Fallable>()));
            Assert.Equal(2, Left(Layer.Main, C.Value<Swappable>()));
            Assert.Equal(2, Left(Layer.Main, C.Value<PieceGroup>()));
            Assert.Equal(1, Left(Layer.Ground));
        }

        /// <summary>占着的离开了、又来了新的，都重新数。</summary>
        [Fact]
        public void The_count_follows_what_blocks_the_ground()
        {
            var state = Open(new[] { "SSx*" }, new[] { "...." }, goals: new[] { Goal.AllWatered });
            Assert.Equal(2, state.Goals[0].Left);
            probe.AttacksDone = s => Lifecycle.Leave(s, s.Board.Top(0));
            runner.Step(state, PlayerInput.Click(3));
            Assert.Equal(3, state.Goals[0].Left);

            state = Open(new[] { "R.x*" }, new[] { "...." }, goals: new[] { Goal.AllWatered });
            Assert.Equal(4, state.Goals[0].Left);
            probe.AttacksDone = s => BoardActions.Release(s, Entity.None, 0, TestBoard.IndexOf("stone"), 1);
            runner.Step(state, PlayerInput.Click(3));
            Assert.Equal(3, state.Goals[0].Left);
        }

        /// <summary>开局整盘换棋子时，这一条不跟着换。</summary>
        [Fact]
        public void The_goal_survives_a_replacement()
        {
            var state = runner.NewGame(Level(new[] { "@.S" }, new[] { "#.." }, rules: TestBoard.SuperRules, goals: new[] { Goal.AllWatered }), 1, new[] { "super" });
            Assert.Equal((Goal.NoPiece, 1), (state.Goals[0].Goal.Piece, state.Goals[0].Left));
            Assert.True(state.Board.HasWater(0));
        }

        // ---- 寻路选终点 ----

        int[] Ends(string main, string water, Goal[] goals, params SeekRule[] order)
        {
            var ends = new HashSet<int>();
            for (ulong seed = 0; seed < 60; seed++)
            {
                var state = runner.NewGame(Level(new[] { main }, new[] { water }, custom: TestBoard.Seeker(new Area(AreaShape.Cell), order), goals: goals), seed);
                runner.Step(state, PlayerInput.Click(0));
                ends.UnionWith(state.Events.Where(e => e.Kind == EventKind.Flew).Select(e => e.To));
            }
            return ends.OrderBy(cell => cell).ToArray();
        }

        /// <summary>要铺满草地时，有水的格当成目标，空着的也能去；被挡住的不算。没有这条目标，或者没有选「关卡目标」，就和没有水一样。</summary>
        [Fact]
        public void A_flight_goes_for_wet_cells_while_the_grass_is_wanted()
        {
            var grass = new[] { Goal.AllWatered };
            Assert.Equal(new[] { 1, 3 }, Ends("?.RYx", ".#.##", grass, SeekRule.Goal));
            Assert.Equal(new[] { 2, 3, 4 }, Ends("?.RYx", ".#.##", new Goal[0], SeekRule.Goal));
            Assert.Equal(new[] { 2, 3 }, Ends("?.RYx", ".#.##", grass, SeekRule.LowestHealth));
            Assert.Equal(new[] { 1, 3 }, Ends("?.RYx", ".#.##", grass, SeekRule.LowestHealth, SeekRule.Goal));
            Assert.Equal(new[] { 2, 3 }, Ends("?.RY", ".#.#", new[] { new Goal(TestBoard.IndexOf("fruit"), CountKind.Cleared, 9) }, SeekRule.Goal));
        }

        // ---- 关卡文件 ----

        static readonly PieceDef[] Pieces =
        {
            new PieceDef("fruit", "水果", TestBoard.Fruit.Components),
            new PieceDef("snow", "雪面", new Blueprint(Once), Layer.Ground),
        };

        const string File = "{\n  \"名字\": \"草地\",\n  \"步数\": 12,\n  \"颜色\": [\"红\"],\n  \"补充\": { \"fruit\": 1 },\n  \"图例\": {\n    \"A\": \"snow\"\n  },\n"
            + "  \"目标\": [\n    { \"计\": \"铺满草地\", \"数量\": \"全部\" },\n    { \"棋子\": \"fruit\", \"颜色\": [\"红\"], \"计\": \"消除\", \"数量\": 20 }\n  ],\n"
            + "  \"棋盘\": [\n    \"...\"\n  ],\n  \"地面\": [\n    \"A..\"\n  ],\n  \"有水\": [\n    \".#.\"\n  ]\n}\n";

        static List<string> ErrorsOf(string text, out LevelDef level)
        {
            var errors = new List<string>();
            level = LevelFile.Read(text, "test", Pieces, errors);
            return errors;
        }

        [Fact]
        public void The_goal_is_written_the_way_it_was_read()
        {
            Assert.Empty(ErrorsOf(File, out var level));
            Assert.Equal(new[] { (Goal.NoPiece, CountKind.Watered, Goal.All), (0, CountKind.Cleared, 20) }, level.Goals.Select(goal => (goal.Piece, goal.Kind, goal.Count)));
            Assert.Equal(File, LevelFile.Write(level, Pieces));
        }

        [Theory]
        [InlineData("\"数量\": \"全部\"", "\"数量\": 5", "test 的「目标」第 1 个：草地要铺满全盘才算完成，「数量」只能写 \"全部\"")]
        [InlineData("{ \"计\": \"铺满草地\"", "{ \"棋子\": \"fruit\", \"计\": \"铺满草地\"", "test 的「目标」第 1 个：不认识「棋子」，能写的有：计、数量")]
        [InlineData("\"棋子\": \"fruit\", \"颜色\": [\"红\"], \"计\": \"消除\", \"数量\": 20", "\"计\": \"铺满草地\", \"数量\": \"全部\"", "test 的「目标」第 2 个：和前面的重复了")]
        [InlineData("\"A..\"", "\".A.\"", "「有水」标在了第 1 行第 2 格，那里地面上已经铺了棋子，两样只能留一样")]
        public void Mistakes_are_explained(string from, string to, string message)
        {
            Assert.Contains(from, File);
            Assert.Contains(ErrorsOf(File.Replace(from, to), out _), error => error.Contains(message));
        }
    }
}
