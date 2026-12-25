using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>关卡里能写的各种东西：每颗单独设的各种值、里面装着的棋子、格子标记、给一组写的收集要求。</summary>
    public class LevelContentTests
    {
        const Colors RedBlue = Colors.Red | Colors.Blue;
        const int Fruit = 0, Rocket = 1, Crate = 2, Super = 5;

        static readonly PieceDef[] Pieces =
        {
            Piece("fruit", "水果", Set(new Health { Max = 1, Takes = DamageKinds.Match }), Set(new PieceColor { Options = RedBlue, Matchable = YesNo.Yes })),
            Piece("rocket", "火箭", Set(new Health { Max = 1, Takes = DamageKinds.Explosion }), Set(new PieceAxis { Options = Axes.Horizontal | Axes.Vertical })),
            Piece("crate", "木箱", Set(new TestHolder { Allowed = SetOf(0, 1, 2) })),
            Piece("box", "蘑菇箱", Set(new TestCounts { Options = RedBlue })),
            Piece("log", "滚木", Set<PieceGroup>(), Set<PieceDirection>(), Set(new PieceGoal { Allowed = SetOf(0, 1, 5) })),
            Piece("super", "超级火箭", Set(new Health { Max = 1, Takes = DamageKinds.Explosion })),
            Piece("small-crate", "小木箱", Set(new TestHolder { Allowed = SetOf(0) })),
        };

        static PieceDef Piece(string id, string name, params ComponentValue[] components) => new PieceDef(id, name, new Blueprint(components));
        static ComponentValue Set<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);
        static PieceSet SetOf(params int[] pieces) => PieceSet.Of(pieces.Select(PieceRef.To));

        const string Full = "{\n  \"名字\": \"样样都有\",\n  \"步数\": 12,\n  \"颜色\": [\"红\", \"蓝\"],\n  \"补充\": {},\n  \"图例\": {\n"
            + "    \"A\": { \"棋子\": \"crate\", \"装着\": \"fruit\" },\n"
            + "    \"B\": { \"棋子\": \"crate\", \"装着\": { \"棋子\": \"fruit\", \"开局颜色\": \"红\" } },\n"
            + "    \"C\": { \"棋子\": \"crate\", \"装着\": { \"棋子\": \"crate\", \"装着\": { \"棋子\": \"rocket\", \"开局方向\": \"竖\" } } },\n"
            + "    \"D\": { \"棋子\": \"box\", \"每色次数\": { \"红\": 2, \"蓝\": 1 }, \"藏着\": true },\n"
            + "    \"E\": { \"棋子\": \"box\", \"藏着\": false },\n"
            + "    \"F\": { \"棋子\": \"log\", \"组号\": 1000, \"开局朝向\": \"左\" },\n"
            + "    \"G\": { \"棋子\": \"log\", \"组号\": 1 }\n  },\n"
            + "  \"组\": [\n    { \"组号\": 1000, \"收集\": [ { \"棋子\": \"fruit\", \"颜色\": \"红\", \"数量\": 10 }, { \"棋子\": \"rocket\", \"数量\": 2 } ] },\n"
            + "    { \"组号\": 1, \"收集\": [ { \"棋子\": \"fruit\", \"数量\": 3 } ] }\n  ],\n"
            + "  \"棋盘\": [\n    \"ABC\",\n    \"DEF\",\n    \"G. \"\n  ],\n"
            + "  \"出口\": [\n    \"...\",\n    \"...\",\n    \"##.\"\n  ],\n  \"出生格\": [\n    \"#..\",\n    \"...\",\n    \"...\"\n  ],\n  \"有水\": [\n    \"...\",\n    \".##\",\n    \"...\"\n  ]\n}\n";

        static LevelDef Read(string text)
        {
            var errors = new List<string>();
            var level = LevelFile.Read(text, "test", Pieces, errors);
            Assert.Empty(errors);
            return level;
        }

        static string[] ErrorsOf(string from, string to)
        {
            Assert.Contains(from, Full);
            var errors = new List<string>();
            LevelFile.Read(Full.Replace(from, to), "test", Pieces, errors);
            return errors.ToArray();
        }

        static object ValueOf(LevelDef level, int cell, string name) => level.Placements.Single(p => p.Cell == cell).Openings.Single(opening => opening.Field.Name == name).Value;

        [Fact]
        public void Everything_is_written_the_way_it_was_read() => Assert.Equal(Full, LevelFile.Write(Read(Full), Pieces));

        /// <summary>没有用到的都不写出来，旧的关卡文件和版本号就不变。</summary>
        [Fact]
        public void What_is_not_used_is_not_written()
        {
            const string Plain = "{\n  \"名字\": \"空\",\n  \"步数\": 1,\n  \"颜色\": [\"红\"],\n  \"补充\": {},\n  \"棋盘\": [\n    \"..\"\n  ]\n}\n";
            Assert.Equal(Plain, LevelFile.Write(Read(Plain), Pieces));
        }

        /// <summary>编辑器设的先后不一定和文件一样，写出来都一样。</summary>
        [Fact]
        public void The_order_things_were_set_in_does_not_matter()
        {
            var level = Read(Full);
            level.Placements = level.Placements.Select(p => new Placement(p.Piece, p.Cell, p.Openings.Reverse().ToArray())).ToArray();
            Assert.Equal(Full, LevelFile.Write(level, Pieces));
        }

        [Fact]
        public void Each_kind_of_value_reaches_the_board()
        {
            var level = Read(Full);
            Assert.Equal((1000, Directions.Left), (ValueOf(level, 5, "组号"), ValueOf(level, 5, "开局朝向")));
            var state = Sandbox.Lay(new GameConfig(Pieces, new BoardRules(new MatchRule[0]), level));
            T At<T>(int cell) where T : unmanaged => state.World.Get<T>(state.Board.At(Layer.Main, cell));

            var counts = At<TestCounts>(3);
            Assert.Equal((2, 1, 0, RedBlue), (counts.Counts[Colors.Red], counts.Counts[Colors.Blue], counts.Counts[Colors.Pink], counts.Counts.Left));
            Assert.Equal((YesNo.Yes, YesNo.No), (counts.Hidden, At<TestCounts>(4).Hidden));
            Assert.Equal((1000, 1), (At<PieceGroup>(5).Number, At<PieceGroup>(6).Number));
            Assert.Equal((Directions.Left, Directions.Up), (At<PieceDirection>(5).Value, At<PieceDirection>(6).Value));
            Assert.Equal((Fruit, Fruit, Crate), (At<TestHolder>(0).Inside.Index, At<TestHolder>(1).Inside.Index, At<TestHolder>(2).Inside.Index));
        }

        /// <summary>里面那一颗自己单独设的，组件里存不下，从这里取，照它能造出那一颗。</summary>
        [Fact]
        public void What_was_set_on_the_piece_inside_can_be_read_back()
        {
            var level = Read(Full);
            Assert.Empty(level.Placements[0].Openings.Single().Inner);
            var red = level.Placements[1].Openings.Single().Inner;
            Assert.True(Pieces[Fruit].Components.With(red).TryGet(out PieceColor color));
            Assert.Equal(Colors.Red, color.Value);

            var inner = level.Placements[2].Openings.Single().Inner.Single();
            Assert.Equal((Rocket, Axes.Vertical), (((PieceRef)inner.Value).Index, inner.Inner.Single().Value));
        }

        [Fact]
        public void Marks_and_groups_are_listed()
        {
            var level = Read(Full);
            Assert.Equal((new[] { 6, 7 }, new[] { 0 }, new[] { 4, 5 }), (level.ExitCells.ToArray(), level.BirthCells.ToArray(), level.WaterCells.ToArray()), new Cells());
            Assert.Equal(new[] { 1000, 1 }, level.Groups.Select(group => group.Group));   // 先后就是优先级
            Assert.Equal(new[] { (Fruit, Colors.Red, 10), (Rocket, Colors.None, 2) }, level.Groups[0].Collects.Select(c => (c.Piece, c.Color, c.Count)));
            Assert.Equal((Fruit, Colors.None, 3), level.Groups[1].Collects.Select(c => (c.Piece, c.Color, c.Count)).Single());
        }

        sealed class Cells : IEqualityComparer<(int[], int[], int[])>
        {
            public bool Equals((int[], int[], int[]) a, (int[], int[], int[]) b) => a.Item1.SequenceEqual(b.Item1) && a.Item2.SequenceEqual(b.Item2) && a.Item3.SequenceEqual(b.Item3);
            public int GetHashCode((int[], int[], int[]) cells) => 0;
        }

        // ---- 替换 ----

        static GameState Replaced(string text, int from, int to)
            => new BoardRunner().NewGame(new GameConfig(Pieces, new BoardRules(new MatchRule[0], replaces: new[] { new ReplaceRule("k", from, to) }), Read(text)), 1, new[] { "k" });

        /// <summary>里面装的、要收集的也换。箱子没有写能装换出来的那种，也照样装着：限制只管关卡里怎么写。</summary>
        [Fact]
        public void The_piece_inside_and_the_ones_to_collect_are_replaced_too()
        {
            var state = Replaced(Full, Rocket, Super);
            var level = state.Config.Level;
            Assert.Equal(Crate, state.World.Get<TestHolder>(state.Board.At(Layer.Main, 2)).Inside.Index);
            var inner = level.Placements[2].Openings.Single().Inner.Single();
            Assert.Equal(Super, ((PieceRef)inner.Value).Index);
            Assert.Empty(inner.Inner);   // 换出来的没有方向，设过的就不要了
            Assert.Equal(new[] { Fruit, Super }, level.Groups[0].Collects.Select(c => c.Piece));

            state = Replaced(Full, Fruit, Super);
            Assert.Equal(Super, state.World.Get<TestHolder>(state.Board.At(Layer.Main, 0)).Inside.Index);
            Assert.Equal((Super, Colors.None, 10), state.Config.Level.Groups[0].Collects.Select(c => (c.Piece, c.Color, c.Count)).First());   // 它没有颜色，就什么颜色都算
        }

        /// <summary>箱子自己换掉以后，新的装不了的就空着。</summary>
        [Fact]
        public void A_replaced_holder_keeps_only_what_it_can_hold()
        {
            var state = Replaced(Full, Crate, 6);
            int Inside(int cell) => state.World.Get<TestHolder>(state.Board.At(Layer.Main, cell)).Inside.Index;
            Assert.Equal((Fruit, Fruit, -1), (Inside(0), Inside(1), Inside(2)));
            Assert.Equal(Colors.Red, state.Config.Level.Placements[1].Openings.Single().Inner.Single().Value);
        }

        // ---- 写错了 ----

        [Theory]
        [InlineData("\"装着\": \"fruit\"", "\"装着\": \"box\"", "test 的「图例」：木箱的「装着」能选的有：水果、火箭、木箱")]
        [InlineData("\"装着\": \"fruit\"", "\"装着\": \"apple\"", "test 的「图例」 的「A」：没有「apple」这个棋子")]
        [InlineData("\"装着\": \"fruit\"", "\"装着\": 1", "test 的「图例」 的「A」：「装着」要写棋子的编号，或者写成 { \"棋子\": 编号, … }")]
        [InlineData("\"装着\": \"fruit\"", "\"装着\": null", "「装着」要写棋子的编号")]
        [InlineData("\"开局颜色\": \"红\"", "\"开局颜色\": \"绿\"", "test 的「图例」 的「B」：水果的「开局颜色」能选的有：红、蓝")]
        [InlineData("\"开局颜色\": \"红\"", "\"开局方向\": \"横\"", "test 的「图例」 的「B」：水果没有「方向-横竖」，不能写「开局方向」")]
        [InlineData("\"开局颜色\": \"红\"", "\"大小\": 3", "不认识「大小」，能写的有：棋子、开局血量、开局颜色、开局方向、组号、开局朝向")]
        [InlineData("{ \"红\": 2, \"蓝\": 1 }", "{ \"红\": 2, \"绿\": 1 }", "蘑菇箱的「每色次数」能选的有：红、蓝")]
        [InlineData("{ \"红\": 2, \"蓝\": 1 }", "{ \"红\": 0 }", "「每色次数」要写成 { \"红\": 2, \"蓝\": 1 } 这样，至少一种，次数不小于 1，能选的有：红、黄、绿、蓝、紫、粉")]
        [InlineData("{ \"红\": 2, \"蓝\": 1 }", "{ \"金\": 1 }", "「每色次数」要写成")]
        [InlineData("{ \"红\": 2, \"蓝\": 1 }", "{}", "「每色次数」要写成")]
        [InlineData("{ \"红\": 2, \"蓝\": 1 }", "[\"红\"]", "「每色次数」要写成")]
        [InlineData("\"藏着\": true", "\"藏着\": \"是\"", "「藏着」要写 true 或 false")]
        [InlineData("\"组号\": 1 }", "\"组号\": 0 }", "「组号」要写整数，不小于 1")]
        [InlineData("\"开局朝向\": \"左\"", "\"开局朝向\": \"横\"", "「开局朝向」能选的有：上、下、左、右")]
        [InlineData("\"##.\"\n  ],\n  \"出生格\"", "\"###\"\n  ],\n  \"出生格\"", "「出口」标在了第 3 行第 3 格，那里没有格子")]
        [InlineData("\".##\"", "\".##.\"", "「出口」「出生格」「有水」「补充口」也是")]
        [InlineData("\".##\"", "\".x#\"", "「有水」第 2 行第 2 格的 x 看不懂，有就写 #，没有就写 .")]
        [InlineData("\"组号\": 1, ", "\"组号\": 1000, ", "test 的「组」第 2 个：组号 1000 前面已经写过了")]
        [InlineData("\"组号\": 1, ", "\"组号\": 7, ", "test：「组」里写了组号 7，盘面上没有哪颗棋子是这个组号")]
        [InlineData("\"组号\": 1, ", "", "test 的「组」第 2 个：缺少「组号」")]
        [InlineData("\"颜色\": \"红\", \"数量\"", "\"颜色\": \"绿\", \"数量\"", "test 的「组」第 1 个 的「收集」第 1 个：水果没有这种颜色")]
        [InlineData("\"颜色\": \"红\", \"数量\"", "\"颜色\": \"金\", \"数量\"", "「颜色」能选的有：红、黄、绿、蓝、紫、粉")]
        [InlineData("\"rocket\", \"数量\"", "\"rocket\", \"颜色\": \"红\", \"数量\"", "test 的「组」第 1 个 的「收集」第 2 个：火箭没有这种颜色")]
        [InlineData("\"rocket\", \"数量\"", "\"rock\", \"数量\"", "没有「rock」这个棋子")]
        [InlineData("\"rocket\", \"数量\": 2", "\"fruit\", \"颜色\": \"红\", \"数量\": 2", "和前面的重复了")]
        [InlineData("\"数量\": 3", "\"数量\": 0", "「数量」要写不小于 1 的整数")]
        [InlineData("[ { \"棋子\": \"fruit\", \"数量\": 3 } ]", "[]", "「收集」至少要写一条")]
        public void Mistakes_are_explained(string from, string to, string message) => Assert.Contains(ErrorsOf(from, to), error => error.Contains(message));

        /// <summary>装在里面的棋子有组号，也算用到了。</summary>
        [Fact]
        public void A_group_inside_another_piece_counts()
        {
            var pieces = Pieces.ToArray();
            pieces[Crate] = Piece("crate", "木箱", Set(new TestHolder { Allowed = SetOf(0, 1, 2, 4) }));
            string text = Full.Replace("\"装着\": \"fruit\"", "\"装着\": { \"棋子\": \"log\", \"组号\": 7 }").Replace("{ \"组号\": 1, ", "{ \"组号\": 7, ")
                .Replace("{ \"棋子\": \"log\", \"组号\": 1 }", "\"box\"");
            var errors = new List<string>();
            LevelFile.Read(text, "test", pieces, errors);
            Assert.Empty(errors);
        }

        // ---- 棋子的参数 ----

        /// <summary>选了几种棋子的参数，照编号的先后写，和给的棋子列表怎么排无关：Unity 导出时和游戏读回来时排得不一样。</summary>
        [Fact]
        public void Several_pieces_are_written_in_the_order_of_their_ids()
        {
            string Write(PieceDef[] pieces) => PieceFile.Write(Piece("crate", "木箱", Set(new TestHolder { Allowed = PieceSet.Of(pieces.Where(p => p.Id != "log").Select(p => PieceRef.To(System.Array.IndexOf(pieces, p)))) })), pieces);
            string text = Write(Pieces);
            Assert.Contains("\"测试装着\": { \"能装\": [\"box\", \"crate\", \"fruit\", \"rocket\", \"small-crate\", \"super\"] }", text);
            Assert.Equal(text, Write(Pieces.Reverse().ToArray()));
            Assert.Empty(PieceFile.Check(text, "crate", Pieces));
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("\"fruit\"")]
        [InlineData("[\"fruit\", \"apple\"]")]
        [InlineData("[\"fruit\", \"fruit\"]")]
        public void Several_pieces_written_wrong_are_explained(string value)
        {
            string text = PieceFile.Write(Pieces[Crate], Pieces).Replace("[\"crate\", \"fruit\", \"rocket\"]", value);
            Assert.StartsWith("crate 的「组件」 的「测试装着」：「能装」要写成一串棋子的编号，至少一个，每个最多写一次，能选的有：fruit、", Assert.Single(PieceFile.Check(text, "crate", Pieces)));
        }

        /// <summary>可省略的参数是默认值就不写，没写也读得进。</summary>
        [Fact]
        public void Optional_parameters_are_left_out()
        {
            var none = Piece("a", "甲", Set<TestCounts>());
            Assert.Contains("\"测试次数\": {}", PieceFile.Write(none, Pieces));
            Assert.Empty(PieceFile.Check(PieceFile.Write(none, Pieces), "a", Pieces));
            Assert.Contains("\"测试次数\": { \"能有\": [\"红\"], \"能换成\": [\"rocket\"] }", PieceFile.Write(Piece("a", "甲", Set(new TestCounts { Options = Colors.Red, Others = SetOf(1) })), Pieces));
        }

        [Fact]
        public void A_set_remembers_which_pieces_are_in_it()
        {
            var chosen = new[] { 0, 31, 32, 63, 200, 255 };
            var set = SetOf(chosen);
            Assert.Equal(chosen, set.ToList());
            Assert.False(set.Has(-1) || set.Has(1) || set.Has(256));
            Assert.Empty(PieceSet.Of(new[] { PieceRef.To(-1) }).ToList());
            Assert.Throws<System.ArgumentOutOfRangeException>(() => SetOf(256));
        }

        [Fact]
        public void Too_many_kinds_of_pieces_are_refused()
        {
            var files = Enumerable.Range(0, 257).ToDictionary(i => "pieces/p" + i, i => PieceFile.Write(Piece("p", "棋", Set<Fallable>())));
            Assert.Contains("棋子有 257 种，最多 256 种", Assert.Single(Assert.Throws<ContentException>(() => new ContentPack(files)).Errors));
        }
    }
}
