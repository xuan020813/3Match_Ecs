using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>同组消除：有一颗被打掉、全组都打空了、某种棋子都没了。</summary>
    public class ClearTogetherTests
    {
        static ComponentValue Together(ClearWhen when, PieceRef kind = default) => GameComponents.All.Value(new ClearTogether { When = when, Kind = kind });
        static ComponentValue Set<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);
        static Opening Left(int health) => TestBoard.Opening<Health>(health);

        readonly BoardRunner runner = new BoardRunner();

        static int[] Cells(StepResult result, EventKind kind) => result.Events.Where(e => e.Kind == kind).Select(e => e.To).ToArray();
        static int[] Grounds(GameState state) => Enumerable.Range(0, state.Board.CellCount).Select(cell => TestBoard.GroundAt(state, cell)).ToArray();

        // ---- 有一颗被打掉 ----

        static readonly PieceDef Mine = GroupBoard.Piece("mine", "水雷", GroupBoard.Health(5), GroupBoard.Numbered, Together(ClearWhen.OneGone));

        /// <summary><c>1</c>、<c>2</c> 是两组满血的，<c>a</c>、<c>b</c> 是这两组只剩一点的，<c>0</c> 是没有编组的。</summary>
        static GroupBoard Mines() => new GroupBoard().Add('1', Mine, 1).Add('2', Mine, 2).Add('a', Mine, 1, Left(1)).Add('b', Mine, 2, Left(1)).Add('0', Mine, 0, Left(1));

        [Fact]
        public void The_last_blow_on_one_clears_its_whole_group_and_no_other()
        {
            var board = Mines();
            var state = runner.NewGame(board.Config(new[] { "1S2S0", "SSSSS", "-aSSS", "1S2S0" }), 1);
            var result = runner.Step(state, PlayerInput.Click(10));
            Assert.Equal(new[] { "..2.0", ".....", ".....", "..2.0" }, board.Draw(state));
            Assert.Equal(new[] { 10, 11, 0, 15 }, Cells(result, EventKind.Died));   // 被打掉的先，跟着走的照编号
            Assert.Equal(new[] { 10, 11 }, Cells(result, EventKind.Damaged));   // 跟着走的没有挨打
        }

        sealed class Tally : IOnCounted
        {
            public readonly List<(CountKind, int)> Counts = new List<(CountKind, int)>();
            void IOnCounted.OnCounted(GameState state, in Counted counted) => Counts.Add((counted.Kind, counted.Cell));
        }

        /// <summary>跟着走的也算被消除，计入目标，只是没有挨打。</summary>
        [Fact]
        public void The_ones_taken_along_count_as_cleared()
        {
            var tally = new Tally();
            var counting = new BoardRunner(GameSystems.Reactions.Append(tally).ToArray());
            counting.Step(counting.NewGame(Mines().Config(new[] { "-a", "S1" }), 1), PlayerInput.Click(0));
            Assert.Equal(new[] { 0, 1, 3 }, tally.Counts.Where(count => count.Item1 == CountKind.Cleared).Select(count => count.Item2));
            Assert.Equal(new[] { 0, 1 }, tally.Counts.Where(count => count.Item1 == CountKind.Struck).Select(count => count.Item2));
        }

        [Fact]
        public void A_blow_that_is_not_the_last_costs_one_point_and_moves_nobody()
        {
            var state = runner.NewGame(Mines().Config(new[] { "-1S", "SSa" }), 1);
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal((4, 1), (TestBoard.HealthAt(state, 1, 0), TestBoard.HealthAt(state, 2, 1)));
        }

        /// <summary>旁边的匹配也打得动。</summary>
        [Fact]
        public void A_match_beside_it_counts_too()
        {
            var board = Mines();
            Assert.Equal(new[] { "....", "...." }, board.Draw(runner.NewGame(board.Config(new[] { "aRRR", "SSS1" }), 1)));
        }

        [Fact]
        public void One_in_no_group_goes_alone()
        {
            var board = Mines();
            var state = runner.NewGame(board.Config(new[] { "-0", "S0" }), 1);
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(new[] { "..", ".0" }, board.Draw(state));
        }

        /// <summary>同一支火箭后面打到的格，水雷已经跟着走了，就打到底下；前面打过的、刚打掉的，这一下已经用掉了。</summary>
        [Fact]
        public void The_same_rocket_reaches_below_the_ones_already_gone()
        {
            var state = runner.NewGame(Mines().Config(new[] { "-1a12" }, ground: new[] { "sssss" }), 1);
            var result = runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(new[] { 1, 2, 2, 1, 2 }, Grounds(state));
            Assert.Single(result.Events, e => e.Kind == EventKind.Attacked && e.Damage == DamageKinds.Explosion);
        }

        /// <summary>底下露出来的还在，下一次照常挨打。</summary>
        [Fact]
        public void One_that_still_stands_shields_what_is_below()
        {
            var state = runner.NewGame(Mines().Config(new[] { "-1", "-1" }, ground: new[] { ".s", ".s" }), 1);
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(new[] { 0, 2, 0, 2 }, Grounds(state));
        }

        /// <summary>盖在上面的跟着走了，露出来的水果和它底下的雪接着挨这一下。</summary>
        [Fact]
        public void What_a_cover_leaves_behind_is_hit_as_well()
        {
            var lid = GroupBoard.Piece("lid-mine", "盖着的水雷", Layer.Cover, GroupBoard.Health(1), GroupBoard.Numbered, Together(ClearWhen.OneGone));
            var state = runner.NewGame(new GroupBoard().Add('m', lid, 1).Config(new[] { "-RGB" }, new[] { ".mm." }, new[] { ".sss" }), 1);
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(new[] { ".R.." }, TestBoard.Draw(state));
            Assert.Equal(new[] { 0, 2, 1, 1 }, Grounds(state));
        }

        /// <summary>跟着走的也是死亡：自己的爆炸照样发动。</summary>
        [Fact]
        public void The_ones_taken_along_set_off_their_own_effects()
        {
            var charge = GroupBoard.Piece("charge", "炸药", GroupBoard.Health(1), GroupBoard.Numbered, Together(ClearWhen.OneGone), Set(new Explosion { Area = new Area(AreaShape.Cross, 3), Damage = 1, Count = 1 }));
            var state = runner.NewGame(new GroupBoard().Add('c', charge, 3).Config(new[] { "-cSS", "SSSx", "SSxc" }), 1);
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal((8, 8), (TestBoard.HealthAt(state, 3, 1), TestBoard.HealthAt(state, 2, 2)));
        }

        // ---- 全组都打空了 ----

        static PieceDef Gem = GroupBoard.Piece("gem", "变色宝石", Set(new Health { Max = 1, Takes = DamageKinds.Splash | DamageKinds.Explosion }),
            Set(new PieceColor { Options = TestBoard.AllColors, Matchable = YesNo.No }), GroupBoard.Numbered, Together(ClearWhen.AllEmptied));
        static Opening Colored(Colors color) => TestBoard.Opening<PieceColor>((int)color);

        /// <summary><c>r</c>、<c>y</c> 是一组里红的和黄的，<c>z</c> 是另一组红的，<c>0</c> 是没有编组的红的。</summary>
        static GroupBoard Gems() => new GroupBoard().Add('r', Gem, 1, Colored(Colors.Red)).Add('y', Gem, 1, Colored(Colors.Yellow)).Add('z', Gem, 2, Colored(Colors.Red)).Add('0', Gem, 0, Colored(Colors.Red));

        [Fact]
        public void The_first_to_be_emptied_wait_for_the_last()
        {
            var board = Gems();
            var state = runner.NewGame(board.Config(new[] { "|S|S|", "rSySz", "SSSSS" }), 1);
            var first = runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(new[] { ".....", "r.r.z", "....." }, board.Draw(state));
            Assert.Equal((0, 1), (TestBoard.HealthAt(state, 0, 1), TestBoard.HealthAt(state, 2, 1)));
            Assert.Equal(new[] { 0 }, Cells(first, EventKind.Died));

            var last = runner.Step(state, PlayerInput.Click(2));
            Assert.Equal(new[] { ".....", "....z", "....." }, board.Draw(state));
            Assert.Equal(new[] { 2, 5, 7 }, Cells(last, EventKind.Died));
        }

        /// <summary>同色的匹配在旁边才打得动，颜色不对的打不动。</summary>
        [Fact]
        public void Only_a_match_of_its_own_color_empties_it()
        {
            var state = runner.NewGame(Gems().Config(new[] { "rRRRy", "SSSSS" }), 1);
            Assert.Equal((0, 1), (TestBoard.HealthAt(state, 0, 0), TestBoard.HealthAt(state, 4, 0)));
        }

        /// <summary>打空了还留着的不再挨打，但还占着格子，挡住下面。</summary>
        [Fact]
        public void One_that_waits_takes_no_more_blows_but_still_shields()
        {
            var state = runner.NewGame(Gems().Config(new[] { "S|S", "SrS", "SSy" }, ground: new[] { "...", ".s.", "..." }), 1);
            runner.Hit(state, 4, DamageKinds.Explosion, 1);
            Assert.Equal(0, TestBoard.HealthAt(state, 1, 1));
            var again = runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(new[] { 1 }, Cells(again, EventKind.Damaged));
            Assert.Equal(2, TestBoard.GroundAt(state, 4));
        }

        /// <summary>最后一颗打空后，要等这一轮打完才清：接着爆的炸弹还打不到底下。清完才下落。</summary>
        [Fact]
        public void The_group_goes_when_the_round_is_over_and_before_anything_falls()
        {
            var state = runner.NewGame(Gems().Config(new[] { "RSS", "r**", "SSS" }, ground: new[] { "...", "s..", "..." }), 1);
            var result = runner.Step(state, PlayerInput.Click(4));
            Assert.Equal(2, TestBoard.GroundAt(state, 3));
            Assert.Equal(new[] { 4, 0, 5, 3 }, Cells(result, EventKind.Died));
            Assert.Equal(EventKind.Died, result.Events.Last().Kind);
        }

        [Fact]
        public void What_was_held_up_falls_in_after_the_group_is_gone()
        {
            var state = runner.NewGame(Gems().Config(new[] { "GSS", "r-S", "SSS" }), 1);
            runner.Step(state, PlayerInput.Click(4));
            Assert.Equal(new[] { ".SS", "G.S", "SSS" }, TestBoard.Draw(state));
        }

        [Fact]
        public void One_that_waits_for_nobody_just_goes()
        {
            var board = Gems();
            var state = runner.NewGame(board.Config(new[] { "0-S", "0SS" }), 1);
            var result = runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(new[] { "...", "0.." }, board.Draw(state));
            Assert.Equal(new[] { 1, 0 }, Cells(result, EventKind.Died));
        }

        // ---- 某种棋子都没了 ----

        /// <summary>箭靶盖在箭靶架上。<c>1</c>、<c>2</c> 是两组箭靶，<c>A</c>、<c>B</c> 是它们的架子，<c>C</c> 那一组只有架子。</summary>
        static GroupBoard Targets(Layer rack = Layer.Main, int health = 1)
        {
            var board = new GroupBoard();
            var target = GroupBoard.Piece("target", "箭靶", Layer.Cover, GroupBoard.Health(health), GroupBoard.Numbered);
            board.Add('1', target, 1).Add('2', target, 2);
            var holder = GroupBoard.Piece("rack", "箭靶架", rack, GroupBoard.Hard, GroupBoard.Numbered, Together(ClearWhen.KindGone, board.Ref("target")));
            return board.Add('A', holder, 1).Add('B', holder, 2).Add('C', holder, 3);
        }

        [Fact]
        public void The_last_target_takes_the_racks_of_its_group_along()
        {
            var board = Targets();
            var state = runner.NewGame(board.Config(new[] { "|S|S|S", "ASASBC", "SASSSS" }, new[] { "......", "1.1.2.", "......" }), 1);
            var first = runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(new[] { "......", "A.A.BC", ".A...." }, board.Draw(state));   // 还有一颗箭靶
            Assert.Equal(new[] { 0, 6 }, Cells(first, EventKind.Died));

            var last = runner.Step(state, PlayerInput.Click(2));
            Assert.Equal(new[] { "......", "....BC", "......" }, board.Draw(state));
            Assert.Equal(new[] { 2, 8, 6, 8, 13 }, Cells(last, EventKind.Died));
        }

        /// <summary>架子怎么打都打不坏，也挡住下面。开局就没有箭靶的，一直都在。</summary>
        [Fact]
        public void A_rack_cannot_be_broken_and_shields_what_is_below()
        {
            var board = Targets();
            var state = runner.NewGame(board.Config(new[] { "-AC", "-SS" }, ground: new[] { ".ss", "..." }), 1);
            var result = runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(new[] { ".AC", "..." }, board.Draw(state));
            Assert.Equal(new[] { 2, 2 }, new[] { TestBoard.GroundAt(state, 1), TestBoard.GroundAt(state, 2) });
            Assert.Equal(new[] { 0, 1, 2 }, Cells(result, EventKind.Damaged));
        }

        /// <summary>奖杯架铺在地面上，奖杯要打两下。</summary>
        [Fact]
        public void The_racks_may_lie_on_the_ground()
        {
            var board = Targets(Layer.Ground, health: 2);
            var state = runner.NewGame(board.Config(new[] { "S|S", "S.S", "SSS" }, new[] { "...", ".1.", "..." }, new[] { "...", ".A.", ".AB" }), 1);
            runner.Hit(state, 4, DamageKinds.Explosion, 1);
            Assert.Equal(new[] { "...", ".A.", ".AB" }, board.Draw(state, Layer.Ground));
            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(new[] { "...", "...", "..B" }, board.Draw(state, Layer.Ground));
        }

        // ---- 配错了 ----

        [Fact]
        public void Wrong_settings_are_reported()
        {
            var board = Targets();
            Assert.Empty(board.ErrorsOf(Mine));
            Assert.Empty(board.ErrorsOf(Gem));
            string One(params ComponentValue[] components) => Assert.Single(board.ErrorsOf(GroupBoard.Piece("odd", "怪", components)));
            Assert.Contains("「同组消除」需要「编号」", One(GroupBoard.Health(1), Together(ClearWhen.OneGone)));
            Assert.Contains("就需要「血量」", One(GroupBoard.Numbered, Together(ClearWhen.AllEmptied)));
            Assert.Contains("不能勾「不扣血」", One(GroupBoard.Hard, GroupBoard.Numbered, Together(ClearWhen.AllEmptied)));
            Assert.Contains("就要选「哪种棋子」", One(GroupBoard.Numbered, Together(ClearWhen.KindGone)));
            Assert.Contains("只有选了「某种棋子都没了」", One(GroupBoard.Numbered, Together(ClearWhen.OneGone, board.Ref("target"))));
            Assert.Contains("选了石头，它没有「编号」", One(GroupBoard.Numbered, Together(ClearWhen.KindGone, board.Ref("stone"))));
        }

        [Fact]
        public void A_rack_whose_group_has_no_target_is_reported()
        {
            var board = Targets();
            Assert.Empty(board.ErrorsOf(new[] { "AB" }, new[] { "12" }));
            Assert.Equal("test：组号 3 里有箭靶架，却没有箭靶，它永远不会消除。加上一颗，或者去掉箭靶架的组号", Assert.Single(board.ErrorsOf(new[] { "AC" }, new[] { "1." })));
        }

        [Fact]
        public void The_file_only_names_the_kind_when_there_is_one()
            => Assert.Contains("\"同组消除\": { \"什么条件\": \"有一颗被打掉\" }", PieceFile.Write(Mine));
    }
}
