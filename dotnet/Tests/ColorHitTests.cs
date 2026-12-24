using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>「颜色受击」：颜色对得上、还有剩的才打得动，打一下用掉一次；要变换的每回合结束时换下一种。</summary>
    public class ColorHitTests
    {
        const DamageKinds Beside = DamageKinds.Splash | DamageKinds.Explosion;

        static ComponentValue C<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);
        static PieceDef Make(ColorHitKind kind, int health, int size, params ComponentValue[] more) => new PieceDef("colored", "看颜色的", new Blueprint(
            more.Append(C(new Health { Max = health, Takes = Beside })).Append(C(new ColorHit { Kind = kind }))), width: size, height: size);

        static readonly ComponentValue AnyColor = C(new PieceColor { Options = TestBoard.AllColors });
        static readonly PieceDef MushroomBox = Make(ColorHitKind.Fixed, 4, 2);
        static readonly PieceDef CandleBox = Make(ColorHitKind.Changing, 6, 3, AnyColor);
        static readonly PieceDef Gem = Make(ColorHitKind.Changing, 1, 1, AnyColor);

        static Opening Times(ColorCounts counts) => new Opening(GameComponents.All.Get<ColorHit>().Openings.Single(), counts);
        static Opening Starts(Colors color) => TestBoard.Opening<PieceColor>((int)color);
        static readonly Opening OneOfEach = Times(new ColorCounts { Red = 1, Yellow = 1, Green = 1, Blue = 1 });

        /// <summary>记下「打空时」问到了谁，都让它们留下。</summary>
        sealed class Keeper : IOnEmptied
        {
            public bool On;
            bool IOnEmptied.OnEmptied(GameState state, Entity entity) => On && state.World.Has<ColorHit>(entity);
        }

        readonly Keeper keeper = new Keeper();
        readonly BoardRunner runner;
        public ColorHitTests() { runner = new BoardRunner(GameSystems.Reactions.Append(keeper).ToArray()); }

        GameState Open(PieceDef piece, Opening[] openings, params string[] main) => runner.NewGame(TestBoard.Config(main, custom: piece).Set(openings), 1);
        static Entity Find(GameState state) => Enumerable.Range(0, state.World.Count).Select(state.World.At).Single(entity => state.World.Has<ColorHit>(entity));
        static ColorCounts Counts(GameState state) => state.World.Get<ColorHit>(Find(state)).Counts;
        static int Blood(GameState state) => state.World.Get<Health>(Find(state)).Current;
        static Colors Color(GameState state) => state.World.Get<PieceColor>(Find(state)).Value;
        static (Colors, int)[] Spent(IEnumerable<GameEvent> events) => events.Where(e => e.Kind == EventKind.ColorSpent).Select(e => (e.Traits.Color, e.Value)).ToArray();

        // ---- 固定颜色 ----

        /// <summary>蘑菇箱：颜色对得上就拿走一个那种颜色的罐子。挨着两格也只算一次。</summary>
        [Fact]
        public void A_match_of_a_color_it_has_uses_one_up()
        {
            var state = Open(MushroomBox, new[] { OneOfEach }, "?.R", "..R", "SSR");
            Assert.Equal((3, Colors.Yellow | Colors.Green | Colors.Blue), (Blood(state), Counts(state).Left));

            state = Open(MushroomBox, new[] { OneOfEach }, "R?.Y", "R..Y", "RSSY");   // 两组，各拿各的
            Assert.Equal((2, Colors.Green | Colors.Blue), (Blood(state), Counts(state).Left));
        }

        [Theory]
        [InlineData(4, "P?.P", "P..P", "PSSP")]   // 没有紫的
        [InlineData(3, "R?.R", "R..R", "RSSR")]   // 只有一个红的，后一组打不动
        public void A_match_of_any_other_color_does_nothing(int left, params string[] main) => Assert.Equal(left, Blood(Open(MushroomBox, new[] { OneOfEach }, main)));

        [Fact]
        public void A_blow_it_refuses_does_not_reach_what_is_below()
        {
            var state = runner.NewGame(TestBoard.Config(new[] { "?P", ".P", "SP" }, custom: new PieceDef("colored", "看颜色的", Gem.Components), ground: new[] { "ss", ".s", ".." }).Set(Starts(Colors.Red)), 1);
            Assert.Equal((1, 2, 1), (Blood(state), TestBoard.GroundAt(state, 0), TestBoard.GroundAt(state, 1)));
        }

        /// <summary>爆炸没有颜色，哪种有剩就用哪种。事件说得出用掉的是谁，紧跟在挨打后面。</summary>
        [Fact]
        public void A_blast_uses_up_any_color_that_is_left()
        {
            var state = Open(MushroomBox, new[] { Times(new ColorCounts { Red = 1, Pink = 3 }) }, "?.*", "..*");
            var events = runner.Step(state, PlayerInput.Click(2)).Events.ToList();
            Assert.Equal(2, Spent(events).Length);
            Assert.All(events.Where(e => e.Kind == EventKind.ColorSpent), e => Assert.Equal((EventKind.Damaged, e.Entity), (events[events.IndexOf(e) - 1].Kind, events[events.IndexOf(e) - 1].Entity)));
            Assert.Equal((2, 2L), (Blood(state), Counts(state).Total));

            var picked = new HashSet<Colors>();
            for (ulong seed = 0; seed < 40; seed++)
            {
                state = runner.NewGame(TestBoard.Config(new[] { "?.*", "..S" }, custom: MushroomBox).Set(OneOfEach), seed);
                picked.Add(Assert.Single(Spent(runner.Step(state, PlayerInput.Click(2)).Events)).Item1);
            }
            Assert.Equal(4, picked.Count);
        }

        /// <summary>超级彩球的一次攻击带着两种颜色，箱子两种都有，也只用掉一种。</summary>
        [Fact]
        public void An_attack_of_two_colors_uses_up_only_one()
        {
            var picked = new HashSet<Colors>();
            for (ulong seed = 0; seed < 20; seed++)
            {
                var state = runner.NewGame(TestBoard.Config(new[] { "?.RY", "..YS", "SSR%" }, custom: MushroomBox).Set(Times(new ColorCounts { Red = 1, Yellow = 1, Blue = 2 })), seed);
                var spent = Spent(runner.Step(state, PlayerInput.Swap(11, 10)).Events);
                Assert.Equal((3, 0), (Blood(state), Assert.Single(spent).Item2));
                picked.Add(spent[0].Item1);
            }
            Assert.Equal(new HashSet<Colors> { Colors.Red, Colors.Yellow }, picked);
        }

        /// <summary>液体炸药箱：全用完就没了，打全盘。</summary>
        [Fact]
        public void When_all_is_used_up_it_is_gone_and_goes_off()
        {
            var box = Make(ColorHitKind.Fixed, 8, 2, C(new Explosion { Area = new Area(AreaShape.Board), Damage = 1, Count = 1 }));
            var state = Open(box, new[] { TestBoard.Opening<Health>(1), Times(new ColorCounts { Red = 1 }) }, "R?.x", "R..S", "RSSS");
            Assert.Equal(new[] { "...x", "...S", ".SSS" }, TestBoard.Draw(state));
            Assert.Equal(8, TestBoard.HealthAt(state, 3, 0));
        }

        /// <summary>没有写次数的，一点血一次，只用这一关有的颜色。</summary>
        [Fact]
        public void Without_settings_it_gets_a_random_color_for_each_point()
        {
            var config = TestBoard.Config(new[] { "?.", ".." }, custom: Make(ColorHitKind.Fixed, 8, 2)).Set(TestBoard.Opening<Health>(5));
            config.Level.Colors = Colors.Red | Colors.Blue;
            var all = Enumerable.Range(0, 20).Select(seed => Counts(runner.NewGame(config, (ulong)seed))).ToList();
            Assert.All(all, counts => Assert.Equal((5L, 5), (counts.Total, counts.Red + counts.Blue)));
            Assert.True(all.Select(counts => counts.Red).Distinct().Count() > 2);
        }

        /// <summary>次数比血少：用完以后只剩爆炸打得动。</summary>
        [Fact]
        public void With_no_color_left_only_a_blast_hurts_it()
        {
            var state = Open(MushroomBox, new[] { Times(new ColorCounts { Red = 1 }) }, "R?.*", "R..S", "RSSS");
            Assert.Equal((3, Colors.None), (Blood(state), Counts(state).Left));
            Assert.Empty(Spent(runner.Step(state, PlayerInput.Click(3)).Events));
            Assert.Equal(2, Blood(state));
        }

        /// <summary>按格受伤的，挨着两格就用掉两次；只剩一次的，第二格打不动。</summary>
        [Theory]
        [InlineData(2, 2)]
        [InlineData(1, 3)]
        public void Hit_per_cell_it_stops_when_the_color_runs_out(int red, int left)
            => Assert.Equal(left, Blood(Open(Make(ColorHitKind.Fixed, 4, 2, C<HitPerCell>()), new[] { Times(new ColorCounts { Red = red, Blue = 2 }) }, "?.R", "..R", "SSR")));

        // ---- 回合结束时变换 ----

        // 稳炸弹炸 3×3，互相炸不到，远的只是用来走一步。

        /// <summary>照红黄绿蓝紫粉的先后，只在这一关开放的里面轮，到头了回到第一种。</summary>
        [Fact]
        public void It_turns_to_the_next_open_color_at_every_turn_end()
        {
            var config = TestBoard.Config(new[] { "?..S", "...S", "...S", "SSSS", "nSnS", "SSSS", "nSnS" }, custom: CandleBox).Set(Starts(Colors.Red));
            config.Level.Colors = Colors.Red | Colors.Green | Colors.Purple;
            var state = runner.NewGame(config, 1);
            Assert.Equal(Colors.Red, Color(state));   // 开局不变
            var rng = state.Rng.State;
            var seen = new[] { 16, 18, 24, 26 }.Select(cell =>
            {
                var last = runner.Step(state, PlayerInput.Click(cell)).Events.Last();   // 全停下来以后才换
                Assert.Equal((EventKind.Recolored, Color(state)), (last.Kind, last.Traits.Color));
                return Color(state);
            });
            Assert.Equal(new[] { Colors.Green, Colors.Purple, Colors.Red, Colors.Green }, seen.ToArray());
            Assert.Equal((6, rng), (Blood(state), state.Rng.State));   // 不抽随机数
        }

        /// <summary>打不打得动看它现在的颜色，次数不限；爆炸不看颜色。</summary>
        [Fact]
        public void Only_its_present_color_and_blasts_hurt_it()
        {
            Assert.Equal(5, Blood(Open(CandleBox, new[] { Starts(Colors.Red) }, "R?..", "R...", "R...")));
            Assert.Equal(6, Blood(Open(CandleBox, new[] { Starts(Colors.Blue) }, "R?..", "R...", "R...")));

            var state = Open(CandleBox, new[] { Starts(Colors.Blue) }, "?..*", "...S", "...S");
            Assert.Empty(Spent(runner.Step(state, PlayerInput.Click(3)).Events));   // 不限次数，就没有用掉什么
            Assert.Equal((5, Colors.Purple), (Blood(state), Color(state)));
        }

        /// <summary>写了次数的，跳过用完的；只剩一种就一直是它，都用完了也不再变。</summary>
        [Fact]
        public void With_limited_times_it_skips_what_is_used_up()
        {
            string[] main = { "?..R", "...R", "...R", "SSSS", "nSnS" };
            var state = Open(CandleBox, new[] { Starts(Colors.Red), Times(new ColorCounts { Red = 1, Blue = 2, Pink = 1 }) }, main);
            Assert.Equal((5, Colors.Red, Colors.Blue | Colors.Pink), (Blood(state), Color(state), Counts(state).Left));
            var seen = new[] { 16, 18 }.Select(cell => { runner.Step(state, PlayerInput.Click(cell)); return Color(state); });
            Assert.Equal(new[] { Colors.Blue, Colors.Pink }, seen.ToArray());

            state = Open(CandleBox, new[] { Starts(Colors.Red), Times(new ColorCounts { Red = 1 }) }, main);
            runner.Step(state, PlayerInput.Click(16));
            Assert.Equal(Colors.Red, Color(state));
            Assert.DoesNotContain(state.Events, e => e.Kind == EventKind.Recolored);
        }

        /// <summary>随机到的颜色一次都没有，开局就轮到下一种有的。</summary>
        [Fact]
        public void It_never_starts_with_a_color_it_cannot_be_hit_by()
        {
            for (ulong seed = 0; seed < 20; seed++)
                Assert.Equal(Colors.Green, Color(runner.NewGame(TestBoard.Config(new[] { "?S" }, custom: Gem).Set(Times(new ColorCounts { Green = 1 })), seed)));
        }

        /// <summary>变色宝石：颜色打掉以后留在原地，等整组打完，这时不再变，也不再挨打。</summary>
        [Fact]
        public void One_that_is_empty_but_stays_does_not_change_any_more()
        {
            keeper.On = true;
            var state = Open(Gem, new[] { Starts(Colors.Red) }, "R?SS", "RSnS", "RSSS", "SSSS", "SSnS");
            Assert.Equal((0, Colors.Red), (Blood(state), Color(state)));
            runner.Step(state, PlayerInput.Click(18));
            runner.Step(state, PlayerInput.Click(6));
            Assert.Equal((0, Colors.Red), (Blood(state), Color(state)));
            Assert.DoesNotContain(state.Events, e => e.Kind == EventKind.Damaged && e.Entity == Find(state));
        }

        // ---- 写错了 ----

        [Fact]
        public void Mistakes_in_a_piece_are_explained()
        {
            string Error(PieceDef piece) => Assert.Single(PieceFile.Check(PieceFile.Write(piece), "colored"));
            Assert.Contains("就不要再加「颜色」", Error(Make(ColorHitKind.Fixed, 4, 2, AnyColor)));
            Assert.Contains("就需要「颜色」", Error(Make(ColorHitKind.Changing, 4, 2)));
            Assert.Contains("只管匹配和溅射", Error(new PieceDef("colored", "看颜色的", new Blueprint(C(new Health { Max = 1, Takes = DamageKinds.Explosion }), C(new ColorHit())))));
            foreach (var piece in new[] { MushroomBox, CandleBox, Gem }) Assert.Empty(PieceFile.Check(PieceFile.Write(piece), "colored"));
        }

        [Theory]
        [InlineData("\"颜色次数\": { \"红\": 3, \"蓝\": 1 }", null)]
        [InlineData("\"颜色次数\": { \"红\": 3, \"蓝\": 2 }", "看颜色的的「颜色次数」加起来是 5，开局只有 4 点血，多出来的永远用不到")]
        [InlineData("\"开局血量\": 2, \"颜色次数\": { \"红\": 3 }", "加起来是 3，开局只有 2 点血")]
        public void A_level_cannot_give_more_times_than_it_has_health(string settings, string message)
        {
            var errors = new List<string>();
            string text = "{ \"名字\": \"测试\", \"步数\": 1, \"颜色\": [\"红\"], \"补充\": {}, \"图例\": { \"m\": { \"棋子\": \"colored\", " + settings + " } }, \"棋盘\": [ \"m.\", \"..\" ] }";
            LevelFile.Read(text, "test", new[] { MushroomBox }, errors);
            if (message == null) Assert.Empty(errors);
            else Assert.Contains(message, Assert.Single(errors));
        }
    }
}
