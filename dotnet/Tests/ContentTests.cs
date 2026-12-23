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
        static Dictionary<string, string> Files() => ContentFiles.FromDirectory(Repo.Path("Assets/Resources/Content"));

        static Dictionary<string, string> With(string file, string from, string to)
        {
            var files = Files();
            Assert.Contains(from, files[file]);
            files[file] = files[file].Replace(from, to);
            return files;
        }

        static string OnlyError(Dictionary<string, string> files) => Assert.Single(Assert.Throws<ContentException>(() => new ContentPack(files)).Errors);

        /// <summary>说明第 5 节的表格：炸弹那一列就是这些，一个不多一个不少。</summary>
        [Fact]
        public void The_bomb_file_says_exactly_what_the_table_says()
        {
            var bomb = new ContentPack(Files()).PieceDefs.Single(p => p.Id == "bomb");
            Assert.Equal(new[] { "可下落", "可交换", "可点击引爆", "交换时引爆", "死亡时攻击", "血量" }.OrderBy(n => n),
                bomb.Components.Values.Select(v => v.Type.Name).OrderBy(n => n));
            Assert.True(bomb.Components.TryGet(out Health health));
            Assert.Equal((1, DamageKinds.Skill), (health.Max, health.Takes));
            Assert.True(bomb.Components.TryGet(out AttackOnDeath attack));
            Assert.Equal((5, 5, 1), (attack.Area.Width, attack.Area.Height, attack.Damage));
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
            Assert.NotEqual(original, Version(With("pieces/bomb", "5x5", "7x7")));
            Assert.NotEqual(original, Version(With("levels/demo", "\"步数\": 30", "\"步数\": 31")));

            var files = Files();
            files["levels/other"] = files["levels/demo"];
            foreach (var name in files.Keys.ToList()) files[name] = "\uFEFF" + files[name].Replace("\n", "\r\n");
            Assert.Equal(original, Version(files));   // 换行、文件头标记和别的关卡都不影响
        }

        [Theory]
        [InlineData("pieces/bomb", "\"5x5\"", "\"4x5\"", "没法以占 1x1 的棋子为中心")]
        [InlineData("pieces/bomb", "\"5x5\"", "5", "「范围」要写成 5x5 这样")]
        [InlineData("pieces/bomb", "\"伤害\": 1", "\"伤害\": 1.5", "「伤害」要写整数，不小于 1")]
        [InlineData("pieces/bomb", "\"伤害\": 1", "\"伤害\": 99999999999999999999", "「伤害」要写整数")]
        [InlineData("pieces/bomb", "可点击引爆", "可点击引暴", "没有「可点击引暴」这个组件")]
        [InlineData("pieces/bomb", "\"可下落\": {}", "\"可下落\": { \"快\": 1 }", "不认识「快」")]
        [InlineData("pieces/bomb", "[\"技能\"]", "[\"魔法\"]", "能选的有：连线、波及、技能")]
        [InlineData("pieces/bomb", "棋子层", "覆盖层", "「可交换」现在只支持棋子层上占 1x1 的棋子")]
        [InlineData("pieces/fruit", "    \"颜色\": { \"哪几种\": [\"红\", \"黄\", \"绿\", \"蓝\", \"紫\", \"粉\"] },\n", "", "「参与连线」需要「颜色」")]
        [InlineData("pieces/fruit", "\"初始值\": 1", "\"初始值\": 0", "不小于 1")]
        [InlineData("levels/demo", "\"fruit\": 98", "\"apple\": 98", "没有「apple」这个棋子")]
        [InlineData("levels/demo", "\"图例\": { \"B\": \"bomb\" }", "\"图例\": { \"B\": { \"棋子\": \"bomb\", \"颜色\": \"红\" } }", "炸弹没有这种颜色")]
        [InlineData("rules", "[\"###\"]", "[\"#\"]", "至少要有两个 #")]
        public void Mistakes_are_explained(string file, string from, string to, string message)
        {
            var errors = Assert.Throws<ContentException>(() => new ContentPack(With(file, from, to))).Errors;
            Assert.Contains(errors, e => e.StartsWith(file) && e.Contains(message));
        }

        [Fact]
        public void A_component_written_twice_is_an_error()
            => Assert.StartsWith("pieces/bomb：读不了", OnlyError(With("pieces/bomb", "\"可下落\": {}", "\"可下落\": {}, \"可下落\": {}")));

        [Fact]
        public void Pieces_can_be_layered_wide_and_coloured_in_a_level()
        {
            var files = Files();
            files["pieces/test-ice"] = "{ \"名字\": \"冰\", \"占格\": \"1x1\", \"层\": \"覆盖层\", \"组件\": { \"血量\": { \"初始值\": 2, \"吃哪类伤害\": [\"连线\"] } } }";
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
