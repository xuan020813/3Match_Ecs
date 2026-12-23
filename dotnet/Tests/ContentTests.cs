using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    public class ContentTests
    {
        static Dictionary<string, string> Files() => ContentFiles.FromDirectory(Repo.Path("Assets/HotUpdate/Content"));

        /// <summary>只在测试里有的棋子，用来试水果用不到的组件和参数。</summary>
        const string Blaster = "{ \"名字\": \"爆破\", \"占格\": \"1x1\", \"层\": \"棋子层\", \"组件\": { \"血量\": { \"最大值\": 1, \"吃哪类伤害\": [\"爆炸\"] },"
            + " \"可下落\": {}, \"可交换\": {}, \"可点击引爆\": {}, \"死亡时攻击\": { \"范围\": \"5x5\", \"伤害\": 1 } } }";

        static Dictionary<string, string> With(string file, string from, string to)
        {
            var files = Files();
            files["pieces/test-blaster"] = Blaster;
            Assert.Contains(from, files[file]);
            files[file] = files[file].Replace(from, to);
            return files;
        }

        static string OnlyError(Dictionary<string, string> files) => Assert.Single(Assert.Throws<ContentException>(() => new ContentPack(files)).Errors);

        /// <summary>说明第 5 节的表格：水果那一列就是这些，一个不多一个不少。</summary>
        [Fact]
        public void The_fruit_file_says_exactly_what_the_table_says()
        {
            var fruit = Assert.Single(new ContentPack(Files()).PieceDefs);
            Assert.Equal(new[] { "血量", "颜色", "可交换", "可下落" }, fruit.Components.Values.Select(v => v.Type.Name));
            Assert.True(fruit.Components.TryGet(out PieceColor color));
            Assert.Equal((TestBoard.AllColors, YesNo.Yes), (color.Options, color.Matchable));
            Assert.True(fruit.Components.TryGet(out Health health));
            Assert.Equal((1, DamageKinds.Explosion), (health.Max, health.Takes));
        }

        /// <summary>内容文件都是从 Unity 的棋子资产导出的，所以读进来再写出去要一字不差。</summary>
        [Fact]
        public void Exported_files_come_back_the_same()
        {
            var files = Files();
            foreach (var piece in new ContentPack(files).PieceDefs)
                Assert.Equal(files["pieces/" + piece.Id].Replace("\r\n", "\n"), PieceFile.Write(piece));
        }

        [Fact]
        public void Every_component_can_be_written_and_read_back()
        {
            foreach (var piece in TestBoard.Pieces)
            {
                string text = PieceFile.Write(piece);
                Assert.Empty(PieceFile.Check(text, piece.Id));
                var files = new Dictionary<string, string> { ["rules"] = Files()["rules"], ["pieces/x"] = text };
                Assert.Equal(text, PieceFile.Write(Assert.Single(new ContentPack(files).PieceDefs)));
            }
            var odd = new PieceDef("odd", "引\"号", new Blueprint(GameComponents.All.Value(new Health { Max = 0 })));
            Assert.Equal(2, PieceFile.Check(PieceFile.Write(odd), "odd").Count);   // 最大值太小、伤害一种都没选
        }

        [Fact]
        public void The_demo_level_opens_full()
        {
            var config = new ContentPack(Files()).Level("demo");
            var state = new BoardRunner().NewGame(config, 1);
            Assert.Equal(81, state.World.Count);
            Assert.Equal(30, state.MovesLeft);
        }

        [Fact]
        public void The_version_follows_the_content_that_matters()
        {
            string Version(Dictionary<string, string> files) => new ContentPack(files).Level("demo").Version;
            string original = Version(Files());
            Assert.NotEqual(original, Version(With("pieces/fruit", "\"最大值\": 1", "\"最大值\": 2")));
            Assert.NotEqual(original, Version(With("levels/demo", "\"步数\": 30", "\"步数\": 31")));

            var files = Files();
            files["levels/other"] = files["levels/demo"];
            foreach (var name in files.Keys.ToList()) files[name] = "\uFEFF" + files[name].Replace("\n", "\r\n");
            Assert.Equal(original, Version(files));   // 换行、文件头标记和别的关卡都不影响
        }

        [Theory]
        [InlineData("pieces/test-blaster", "\"5x5\"", "\"4x5\"", "没法以占 1x1 的棋子为中心")]
        [InlineData("pieces/test-blaster", "\"5x5\"", "5", "「范围」要写成 5x5 这样")]
        [InlineData("pieces/test-blaster", "\"伤害\": 1", "\"伤害\": 1.5", "「伤害」要写整数，不小于 1")]
        [InlineData("pieces/test-blaster", "\"伤害\": 1", "\"伤害\": 99999999999999999999", "「伤害」要写整数")]
        [InlineData("pieces/test-blaster", "可点击引爆", "可点击引暴", "没有「可点击引暴」这个组件")]
        [InlineData("pieces/test-blaster", "\"可下落\": {}", "\"可下落\": { \"快\": 1 }", "不认识「快」")]
        [InlineData("pieces/test-blaster", "[\"爆炸\"]", "[\"魔法\"]", "能选的有：匹配、邻格匹配、爆炸")]
        [InlineData("pieces/test-blaster", "棋子层", "覆盖层", "「可交换」现在只支持棋子层上占 1x1 的棋子")]
        [InlineData("pieces/test-blaster", "\"血量\": { \"最大值\": 1, \"吃哪类伤害\": [\"爆炸\"] },", "", "「可点击引爆」需要「血量」")]
        [InlineData("pieces/fruit", "\"血量\": { \"最大值\": 1, \"吃哪类伤害\": [\"爆炸\"] },", "", "「颜色」需要「血量」")]
        [InlineData("pieces/fruit", "\"可匹配\": true", "\"可匹配\": \"是\"", "「可匹配」要写 true 或 false")]
        [InlineData("pieces/fruit", "\"最大值\": 1", "\"最大值\": 0", "不小于 1")]
        [InlineData("levels/demo", "\"fruit\": 1", "\"apple\": 1", "没有「apple」这个棋子")]
        [InlineData("levels/demo", "\"棋盘\":", "\"图例\": { \"B\": { \"棋子\": \"test-blaster\", \"颜色\": \"红\" } }, \"棋盘\":", "爆破没有这种颜色")]
        [InlineData("rules", "[\"###\"]", "[\"#\"]", "至少要有两个 #")]
        public void Mistakes_are_explained(string file, string from, string to, string message)
        {
            var errors = Assert.Throws<ContentException>(() => new ContentPack(With(file, from, to))).Errors;
            Assert.Contains(errors, e => e.StartsWith(file) && e.Contains(message));
        }

        [Fact]
        public void A_component_written_twice_is_an_error()
            => Assert.StartsWith("pieces/test-blaster：读不了", OnlyError(With("pieces/test-blaster", "\"可下落\": {}", "\"可下落\": {}, \"可下落\": {}")));

        [Fact]
        public void Pieces_can_be_layered_wide_and_coloured_in_a_level()
        {
            var files = Files();
            files["pieces/test-ice"] = "{ \"名字\": \"冰\", \"占格\": \"1x1\", \"层\": \"覆盖层\", \"组件\": { \"血量\": { \"最大值\": 2, \"吃哪类伤害\": [\"匹配\"] } } }";
            files["pieces/test-block"] = "{ \"名字\": \"障碍\", \"占格\": \"2x2\", \"层\": \"棋子层\", \"组件\": {} }";
            files["levels/test"] = "{ \"名字\": \"测试\", \"步数\": 5, \"颜色\": [\"红\", \"黄\", \"绿\", \"蓝\"], \"补充\": { \"fruit\": 1 },"
                + "\"图例\": { \"r\": { \"棋子\": \"fruit\", \"颜色\": \"红\" }, \"i\": \"test-ice\", \"X\": \"test-block\" },"
                + "\"棋盘\": [ \"r? \", \"X.?\", \"..?\" ], \"覆盖\": [ \"i..\", \"...\", \"...\" ] }";
            var state = new BoardRunner().NewGame(new ContentPack(files).Level("test"), 1);
            var board = state.Board;
            Assert.Equal(Colors.Red, state.World.Get<PieceColor>(board.At(Layer.Main, 0)).Value);
            Assert.NotEqual(board.At(Layer.Main, 0), board.Top(0));
            Assert.Equal(board.Top(3), board.Top(7));
            Assert.False(board.Exists(2));

            files["levels/test"] = files["levels/test"].Replace("X.?", "X??");
            Assert.Contains("第 2 行第 2 格被占多格的棋子盖住了", OnlyError(files));
        }
    }
}
