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
            + " \"可下落\": {}, \"可交换\": {}, \"触发\": { \"点击时\": true, \"交换时\": true }, \"爆炸\": { \"范围\": \"方形 5\", \"伤害\": 1, \"次数\": 1 },"
            + " \"寻路\": { \"终点规则\": [\"覆盖物\", \"血量最少\"], \"次数\": 1, \"伤害类型\": \"爆炸\", \"伤害范围\": \"单格\", \"伤害\": 2 } } }";

        /// <summary>试棋盘规则的错误时用这一份，策划改了真正的规则也不影响。</summary>
        const string Rules = "{ \"匹配\": [ { \"形状\": [\"##\", \"##\"], \"可旋转\": false, \"可镜像\": false, \"生成\": \"drone\", \"立即触发\": false },"
            + " { \"形状\": [\"###\"], \"可旋转\": true, \"可镜像\": false } ], \"替换\": [ { \"key\": \"k\", \"棋子\": \"rainbow\", \"换成\": \"bomb\" } ], \"组合\": [ { \"棋子\": [\"drone\", \"drone\"], \"生成\": \"double-drone\" } ] }";

        static Dictionary<string, string> With(string file, string from, string to)
        {
            var files = Files();
            files["pieces/test-blaster"] = Blaster;
            if (file == "rules") files[file] = Rules;
            Assert.Contains(from, files[file]);
            files[file] = files[file].Replace(from, to);
            return files;
        }

        static string OnlyError(Dictionary<string, string> files) => Assert.Single(Assert.Throws<ContentException>(() => new ContentPack(files)).Errors);

        /// <summary>策划要在卡片上看到每个组件是做什么的。</summary>
        [Fact]
        public void Every_component_a_piece_can_have_says_what_it_does()
            => Assert.All(GameComponents.All.Types.Where(type => type.Type != typeof(Unit)), type => Assert.StartsWith("该组件允许", type.About));

        /// <summary>说明第 5 节的表格：水果那一列就是这些，一个不多一个不少。</summary>
        [Fact]
        public void The_fruit_file_says_exactly_what_the_table_says()
        {
            var fruit = new ContentPack(Files()).PieceDefs.Single(piece => piece.Id == "fruit");
            Assert.Equal(new[] { "血量", "颜色", "可交换", "可下落" }, fruit.Components.Values.Select(v => v.Type.Name));
            Assert.True(fruit.Components.TryGet(out PieceColor color));
            Assert.Equal((TestBoard.AllColors, YesNo.Yes), (color.Options, color.Matchable));
            Assert.True(fruit.Components.TryGet(out Health health));
            Assert.Equal((1, DamageKinds.Match | DamageKinds.Explosion), (health.Max, health.Takes));
        }

        /// <summary>无人机炸十字，飞一次；双无人机不能换也不能点，生成出来就触发，飞三次。</summary>
        [Fact]
        public void The_drones_and_the_rules_say_what_was_agreed()
        {
            var pack = new ContentPack(Files());
            int drone = pack.PieceDefs.ToList().FindIndex(piece => piece.Id == "drone"), two = pack.PieceDefs.ToList().FindIndex(piece => piece.Id == "double-drone");
            foreach (var (piece, times) in new[] { (drone, 1), (two, 3) })
            {
                Assert.True(pack.PieceDefs[piece].Components.TryGet(out Explosion blast));
                Assert.Equal((AreaShape.Cross, 3, 1), (blast.Area.Shape, blast.Area.Size, blast.Damage));
                Assert.True(pack.PieceDefs[piece].Components.TryGet(out Seek seek));
                Assert.Equal((times, DamageKinds.Explosion, AreaShape.Cell, 1), (seek.Count, seek.Kind, seek.Area.Shape, seek.Damage));
                Assert.Equal(new[] { SeekRule.Cover, SeekRule.Goal, SeekRule.Obstacle, SeekRule.Indirect, SeekRule.ExplosionOnly, SeekRule.LowestHealth }, seek.Order.ToList());
            }
            Assert.True(pack.PieceDefs[drone].Components.TryGet(out Trigger trigger));
            Assert.Equal((YesNo.Yes, YesNo.Yes), (trigger.OnClick, trigger.OnSwap));
            Assert.False(pack.PieceDefs[two].Components.TryGet(out Trigger _));

            Assert.Contains(drone, pack.BoardRules.Matches.Select(rule => rule.Product));
            Assert.Equal(two, pack.BoardRules.ProductOf(drone, drone));
        }

        /// <summary>火箭照自己的方向打一整排；两个火箭打一横一竖，和炸弹打三横三竖，和无人机带着方向飞过去再打。</summary>
        [Fact]
        public void The_rockets_and_the_rules_say_what_was_agreed()
        {
            var pack = new ContentPack(Files());
            int Find(string id) => pack.PieceDefs.ToList().FindIndex(piece => piece.Id == id);
            int rocket = Find("rocket"), two = Find("rocket-rocket"), bomb = Find("rocket-bomb"), drone = Find("drone-rocket");
            foreach (var (piece, shape, size, turns) in new[] { (rocket, AreaShape.Line, 1, true), (two, AreaShape.LineCross, 1, false), (bomb, AreaShape.LineCross, 3, false), (drone, AreaShape.Cross, 3, true) })
            {
                var components = pack.PieceDefs[piece].Components;
                Assert.True(components.TryGet(out Explosion blast));
                Assert.Equal((shape, size, 1), (blast.Area.Shape, blast.Area.Size, blast.Damage));
                Assert.Equal(turns, components.TryGet(out PieceAxis axis));
                if (turns) Assert.Equal(Axes.Horizontal | Axes.Vertical, axis.Options);
                Assert.Equal(piece == rocket, components.TryGet(out Trigger _));
                Assert.Equal(piece == rocket, components.TryGet(out Swappable _));
            }
            Assert.True(pack.PieceDefs[drone].Components.TryGet(out Seek seek));
            Assert.Equal((1, DamageKinds.Explosion, AreaShape.Line, 1), (seek.Count, seek.Kind, seek.Area.Shape, seek.Damage));

            Assert.Equal(new[] { Axes.Vertical, Axes.Horizontal }, pack.BoardRules.Matches.Where(rule => rule.Product == rocket).Select(rule => rule.Axis));
            Assert.Equal(two, pack.BoardRules.ProductOf(rocket, rocket));
            Assert.Equal(bomb, pack.BoardRules.ProductOf(rocket, Find("bomb")));
            Assert.Equal(drone, pack.BoardRules.ProductOf(Find("drone"), rocket));
        }

        /// <summary>彩球直接消除一种颜色；和炸弹、火箭、无人机组合时把它们全变成那一种，两个彩球打全盘。</summary>
        [Fact]
        public void The_balls_and_the_rules_say_what_was_agreed()
        {
            var pack = new ContentPack(Files());
            int Find(string id) => pack.PieceDefs.ToList().FindIndex(piece => piece.Id == id);
            int ball = Find("rainbow"), two = Find("rainbow-rainbow"), bomb = Find("rainbow-bomb"), rocket = Find("rainbow-rocket"), drone = Find("rainbow-drone"), plain = Find("plain-drone");
            int super = Find("super-rainbow"), superBomb = Find("super-rainbow-bomb"), superRocket = Find("super-rainbow-rocket"), superDrone = Find("super-rainbow-drone"), twice = Find("super-rainbow-rainbow");
            foreach (var (piece, into, count) in new[]
                     {
                         (ball, -1, 1), (bomb, Find("bomb"), 1), (rocket, Find("rocket"), 1), (drone, plain, 1),
                         (super, -1, 2), (superBomb, Find("bomb"), 2), (superRocket, Find("rocket"), 2), (superDrone, plain, 2),
                     })
            {
                var components = pack.PieceDefs[piece].Components;
                Assert.True(components.TryGet(out ColorBall colors));
                Assert.Equal(into, colors.Into.IsNone ? -1 : colors.Into.Index);
                Assert.Equal(count, colors.Count);
                Assert.Equal(piece == ball || piece == super, components.TryGet(out Trigger _));
                Assert.Equal(piece == ball || piece == super, components.TryGet(out Swappable _));
                Assert.False(components.TryGet(out Explosion _));
            }
            Assert.True(pack.PieceDefs[two].Components.TryGet(out Explosion blast));
            Assert.Equal((AreaShape.Board, 1, 1), (blast.Area.Shape, blast.Damage, blast.Count));
            Assert.True(pack.PieceDefs[twice].Components.TryGet(out blast));
            Assert.Equal((AreaShape.Board, 1, 2), (blast.Area.Shape, blast.Damage, blast.Count));
            Assert.False(pack.PieceDefs[two].Components.TryGet(out ColorBall _));

            // 彩球+无人机变出来的那种，除了起飞时不炸十字，和无人机一样。
            Assert.False(pack.PieceDefs[plain].Components.TryGet(out Explosion _));
            Assert.True(pack.PieceDefs[plain].Components.TryGet(out Seek seek));
            Assert.True(pack.PieceDefs[Find("drone")].Components.TryGet(out Seek same));
            Assert.Equal(same, seek);
            Assert.True(pack.PieceDefs[plain].Components.TryGet(out Trigger _));

            Assert.Equal(ball, pack.BoardRules.Matches[0].Product);   // 先看五连，再看别的形状
            Assert.Equal(two, pack.BoardRules.ProductOf(ball, ball));
            Assert.Equal(bomb, pack.BoardRules.ProductOf(Find("bomb"), ball));
            Assert.Equal(rocket, pack.BoardRules.ProductOf(ball, Find("rocket")));
            Assert.Equal(drone, pack.BoardRules.ProductOf(ball, Find("drone")));
            Assert.Equal(-1, pack.BoardRules.ProductOf(ball, plain));

            var replace = Assert.Single(pack.BoardRules.Replaces);
            Assert.Equal(("super_ball", ball, super), (replace.Key, replace.From, replace.To));
            Assert.Equal(new[] { twice, twice, superBomb, superRocket, superDrone },
                new[] { super, ball, Find("bomb"), Find("rocket"), Find("drone") }.Select(other => pack.BoardRules.ProductOf(super, other)));
        }

        /// <summary>胜利秀放什么照 Legacy：横竖火箭各三成，炸弹四成。没有写「胜利秀」的也读得了，就是没有这一段。</summary>
        [Fact]
        public void The_show_is_read()
        {
            var pack = new ContentPack(Files());
            Assert.Equal(new[] { ("rocket", Axes.Horizontal, 30), ("rocket", Axes.Vertical, 30), ("bomb", Axes.None, 40) },
                pack.BoardRules.Show.Select(row => (pack.PieceDefs[row.Piece].Id, row.Axis, row.Share)));
            Assert.Empty(new ContentPack(With("rules", "\"组合\"", "\"组合\"")).BoardRules.Show);
        }

        /// <summary>内容文件都是从 Unity 的资产导出的，所以读进来再写出去要一字不差。</summary>
        [Fact]
        public void Exported_files_come_back_the_same()
        {
            var files = Files();
            var pack = new ContentPack(files);
            foreach (var piece in pack.PieceDefs)
                Assert.Equal(files["pieces/" + piece.Id].Replace("\r\n", "\n"), PieceFile.Write(piece, pack.PieceDefs));
            Assert.Equal(files["rules"].Replace("\r\n", "\n"), RulesFile.Write(pack.BoardRules, pack.PieceDefs));
        }

        [Fact]
        public void Every_component_can_be_written_and_read_back()
        {
            foreach (var piece in TestBoard.Pieces)
            {
                string text = PieceFile.Write(piece, TestBoard.Pieces);
                Assert.Empty(PieceFile.Check(text, piece.Id, TestBoard.Pieces));
            }
            // 一起读，编号和先后跟原来不一样，选的棋子还是那一个。
            var files = TestBoard.Pieces.ToDictionary(piece => "pieces/" + piece.Id, piece => PieceFile.Write(piece, TestBoard.Pieces));
            files["rules"] = "{ \"匹配\": [], \"替换\": [], \"组合\": [] }";
            var pack = new ContentPack(files);
            Assert.All(pack.PieceDefs, piece => Assert.Equal(files["pieces/" + piece.Id], PieceFile.Write(piece, pack.PieceDefs)));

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
        [InlineData("pieces/test-blaster", "方形 5", "方形 4", "没法以占 1x1 的棋子为中心")]
        [InlineData("pieces/test-blaster", "单格", "十字 2", "没法以一格为中心")]
        [InlineData("pieces/test-blaster", "\"方形 5\"", "5", "「范围」要写成 单格、方形 3、十字 3、整排、行列十字 3、全盘、向前一排 这样")]
        [InlineData("pieces/test-blaster", "方形 5", "方形", "「范围」要写成")]
        [InlineData("pieces/test-blaster", "方形 5", "行列十字 2", "没法以占 1x1 的棋子为中心")]
        [InlineData("pieces/test-blaster", "方形 5", "整排", "「爆炸」的范围选了「整排」，就需要「方向-横竖」")]
        [InlineData("pieces/test-blaster", "单格", "整排", "「寻路」的范围选了「整排」，就需要「方向-横竖」")]
        [InlineData("pieces/test-blaster", "\"可下落\": {}", "\"方向-横竖\": { \"哪几种\": [] }", "「哪几种」至少要选一个：横、竖")]
        [InlineData("pieces/test-blaster", "单格", "单格 3", "「伤害范围」要写成")]
        [InlineData("pieces/test-blaster", "\"伤害类型\": \"爆炸\"", "\"伤害类型\": [\"爆炸\"]", "能选的有：匹配、爆炸")]
        [InlineData("pieces/test-blaster", "\"伤害类型\": \"爆炸\"", "\"伤害类型\": \"溅射\"", "能选的有：匹配、爆炸")]
        [InlineData("pieces/test-blaster", "[\"覆盖物\", \"血量最少\"]", "\"覆盖物\"", "「终点规则」要写成一串，排在前面的先比，每项最多写一次，能选的有：覆盖物、障碍、只吃爆炸、血量最少、关卡目标")]
        [InlineData("pieces/test-blaster", "\"血量最少\"", "\"覆盖物\"", "每项最多写一次")]
        [InlineData("pieces/test-blaster", "\"血量最少\"", "\"血量最多\"", "每项最多写一次")]
        [InlineData("pieces/test-blaster", "\"点击时\": true, \"交换时\": true", "\"点击时\": false, \"交换时\": false", "至少要勾一个")]
        [InlineData("pieces/test-blaster", "\"可交换\": {},", "", "勾了「交换时」，就需要「可交换」")]
        [InlineData("pieces/test-blaster", "\"伤害\": 1", "\"伤害\": 1.5", "「伤害」要写整数，不小于 1")]
        [InlineData("pieces/test-blaster", "\"伤害\": 1", "\"伤害\": 99999999999999999999", "「伤害」要写整数")]
        [InlineData("pieces/test-blaster", "触发", "触法", "没有「触法」这个组件")]
        [InlineData("pieces/test-blaster", "\"可下落\": {}", "\"可下落\": { \"快\": 1 }", "不认识「快」")]
        [InlineData("pieces/test-blaster", "[\"爆炸\"]", "[\"魔法\"]", "能选的有：匹配、溅射、爆炸")]
        [InlineData("pieces/test-blaster", "棋子层", "覆盖层", "「可交换」现在只支持棋子层上占 1x1 的棋子")]
        [InlineData("pieces/test-blaster", "\"血量\": { \"最大值\": 1, \"吃哪类伤害\": [\"爆炸\"] },", "", "「触发」需要「血量」")]
        [InlineData("pieces/fruit", "\"血量\": { \"最大值\": 1, \"吃哪类伤害\": [\"匹配\", \"爆炸\"] },", "", "「颜色」需要「血量」")]
        [InlineData("pieces/fruit", "[\"匹配\", \"爆炸\"]", "[\"爆炸\"]", "「颜色」勾了「可匹配」，「血量」的「吃哪类伤害」就要选「匹配」")]
        [InlineData("pieces/fruit", "\"可匹配\": true", "\"可匹配\": \"是\"", "「可匹配」要写 true 或 false")]
        [InlineData("pieces/fruit", "\"最大值\": 1", "\"最大值\": 0", "不小于 1")]
        [InlineData("levels/demo", "\"fruit\": 1", "\"apple\": 1", "没有「apple」这个棋子")]
        [InlineData("levels/demo", "\"棋盘\":", "\"图例\": { \"B\": { \"棋子\": \"test-blaster\", \"开局颜色\": \"红\" } }, \"棋盘\":", "爆破没有「颜色」，不能写「开局颜色」")]
        [InlineData("levels/demo", "\"棋盘\":", "\"图例\": { \"B\": { \"棋子\": \"test-blaster\", \"开局方向\": \"横\" } }, \"棋盘\":", "爆破没有「方向-横竖」，不能写「开局方向」")]
        [InlineData("levels/demo", "\"棋盘\":", "\"图例\": { \"B\": { \"棋子\": \"fruit\", \"开局血量\": 2 } }, \"棋盘\":", "水果的「开局血量」要在 1 到 1 之间")]
        [InlineData("levels/demo", "\"棋盘\":", "\"图例\": { \"B\": { \"棋子\": \"fruit\", \"开局血量\": 0 } }, \"棋盘\":", "「开局血量」要写整数，不小于 1")]
        [InlineData("levels/demo", "\"棋盘\":", "\"图例\": { \"B\": { \"棋子\": \"fruit\", \"颜色\": \"红\" } }, \"棋盘\":", "不认识「颜色」，能写的有：棋子、开局血量、开局颜色、开局方向")]
        [InlineData("levels/demo", "\"棋盘\":", "\"图例\": { \"B\": { \"棋子\": \"fruit\", \"开局颜色\": [\"红\"] } }, \"棋盘\":", "「开局颜色」能选的有：红")]
        [InlineData("rules", "[\"###\"]", "[\"#\"]", "第 2 个：形状至少要有两格")]
        [InlineData("rules", "[\"###\"]", "[\"##.#\"]", "连成一片")]
        [InlineData("rules", "[\"###\"]", "[\"###\", \"##.\"]", "永远轮不到：有这个形状的地方，一定先符合第 1 行")]
        [InlineData("rules", "\"立即触发\": false", "\"立即触发\": 1", "「立即触发」要写 true 或 false")]
        [InlineData("rules", "\"可镜像\": false }", "\"可镜像\": false, \"立即触发\": true }", "没有「生成」棋子")]
        [InlineData("rules", "\"可镜像\": false }", "\"可镜像\": false, \"方向\": \"横\" }", "没有「生成」棋子，就不能写「方向」")]
        [InlineData("rules", "\"生成\": \"drone\"", "\"生成\": \"drone\", \"方向\": \"横\"", "无人机不能写这个「方向」")]
        [InlineData("rules", "\"生成\": \"drone\"", "\"生成\": \"drone\", \"方向\": \"斜\"", "「方向」能选的有：横、竖")]
        [InlineData("rules", "\"生成\": \"drone\"", "\"生成\": \"dron\"", "没有「dron」这个棋子")]
        [InlineData("pieces/test-blaster", "\"伤害\": 1, \"次数\": 1", "\"伤害\": 1, \"次数\": 0", "「次数」")]
        [InlineData("rules", "\"key\": \"k\"", "\"key\": \"\"", "「key」不能是空的")]
        [InlineData("rules", "\"key\": \"k\"", "\"key\": \"a b\"", "里面也不能有空格")]
        [InlineData("rules", "\"换成\": \"bomb\"", "\"换成\": \"rainbow\"", "换成的就是它自己")]
        [InlineData("rules", "\"换成\": \"bomb\"", "\"换成\": \"bom\"", "没有「bom」这个棋子")]
        [InlineData("rules", "\"换成\": \"bomb\"", "\"换成\": \"fruit\"", "有颜色，就要包括彩球的全部颜色")]
        [InlineData("rules", "\"换成\": \"bomb\" }", "\"换成\": \"bomb\" }, { \"key\": \"k\", \"棋子\": \"rainbow\", \"换成\": \"drone\" }", "同一个 key，彩球写了两次")]
        [InlineData("rules", "\"替换\"", "\"替代\"", "缺少「替换」")]
        [InlineData("rules", "[\"drone\", \"drone\"]", "[\"drone\"]", "要写两个编号")]
        [InlineData("rules", "[\"drone\", \"drone\"]", "[\"drone\", \"double-drone\"]", "没有「可交换」")]
        [InlineData("rules", "\"组合\"", "\"胜利秀\": [ { \"棋子\": \"drone\" } ], \"组合\"", "缺少「份数」")]
        [InlineData("rules", "\"组合\"", "\"胜利秀\": [ { \"棋子\": \"drone\", \"份数\": 0 } ], \"组合\"", "「份数」要写不小于 1 的整数")]
        [InlineData("rules", "\"组合\"", "\"胜利秀\": [ { \"棋子\": \"drone\", \"份数\": 1000001 } ], \"组合\"", "「份数」最多 1000000")]
        [InlineData("rules", "\"组合\"", "\"胜利秀\": [ { \"份数\": 1 } ], \"组合\"", "缺少「棋子」")]
        [InlineData("rules", "\"组合\"", "\"胜利秀\": [ { \"棋子\": \"dron\", \"份数\": 1 } ], \"组合\"", "没有「dron」这个棋子")]
        [InlineData("rules", "\"组合\"", "\"胜利秀\": [ { \"棋子\": \"drone\", \"方向\": \"横\", \"份数\": 1 } ], \"组合\"", "无人机不能写这个「方向」")]
        [InlineData("rules", "\"组合\"", "\"胜利秀\": [ { \"棋子\": \"fruit\", \"份数\": 1 } ], \"组合\"", "没有「触发」，放好以后不会一起引爆")]
        [InlineData("rules", "\"组合\"", "\"胜利秀\": [ { \"棋子\": \"double-drone\", \"份数\": 1 } ], \"组合\"", "没有「可交换」，放好以后不会一起引爆")]
        [InlineData("rules", "\"组合\"", "\"胜利秀\": [ { \"棋子\": \"drone\", \"份数\": 1 }, { \"棋子\": \"drone\", \"份数\": 2 } ], \"组合\"", "第 2 个：无人机写了两次")]
        public void Mistakes_are_explained(string file, string from, string to, string message)
        {
            var errors = Assert.Throws<ContentException>(() => new ContentPack(With(file, from, to))).Errors;
            Assert.Contains(errors, e => e.StartsWith(file) && e.Contains(message));
        }

        /// <summary>带着 key 开局时换成的那一种，也要能引爆。</summary>
        [Fact]
        public void What_a_key_makes_of_the_show_has_to_go_off_too()
        {
            var files = With("rules", "\"组合\"", "\"胜利秀\": [ { \"棋子\": \"rainbow\", \"份数\": 1 } ], \"组合\"");
            Assert.Single(new ContentPack(files).BoardRules.Show);
            files["rules"] = files["rules"].Replace("\"换成\": \"bomb\"", "\"换成\": \"double-drone\"");
            Assert.Contains(Assert.Throws<ContentException>(() => new ContentPack(files)).Errors, e => e.Contains("「胜利秀」第 1 个：带着 k 开局，它会换成双无人机，放好以后不会一起引爆"));
        }

        /// <summary>原来的能触发，换成的就也要能，不然「立即触发」和组合到了那一局就不管用。</summary>
        [Fact]
        public void A_replacement_has_to_be_able_to_die_like_the_original()
        {
            var files = With("rules", "\"换成\": \"bomb\"", "\"换成\": \"test-stone\"");
            files["pieces/test-stone"] = "{ \"名字\": \"石头\", \"占格\": \"1x1\", \"层\": \"棋子层\", \"组件\": {} }";
            Assert.Contains("石头没有「血量」", OnlyError(files));
        }

        /// <summary>「转换为」选的棋子，要能放进一格，还要能触发。</summary>
        [Theory]
        [InlineData(", \"转换为\": \"bomb\"", "", "缺少「转换为」")]
        [InlineData("\"颜色数\": 1, ", "", "缺少「颜色数」")]
        [InlineData("\"颜色数\": 1", "\"颜色数\": 7", "「颜色数」")]
        [InlineData("\"bomb\"", "\"bom\"", "「转换为」没有「bom」这个棋子。不选就写 null，能选的有：")]
        [InlineData("\"bomb\"", "\"\"", "没有「」这个棋子")]
        [InlineData("\"bomb\"", "1", "没有「1」这个棋子")]
        [InlineData("\"bomb\"", "\"test-block\"", "只能选棋子层上占 1x1 的棋子，障碍不行")]
        [InlineData("\"bomb\"", "\"test-block\"", "选了障碍，它没有「血量」，转换以后触发不了")]
        [InlineData("1x1", "3x3", "自己就要在棋子层上占 1x1")]
        public void A_ball_that_cannot_turn_pieces_is_explained(string from, string to, string message)
        {
            const string Ball = "{ \"名字\": \"球\", \"占格\": \"1x1\", \"层\": \"棋子层\", \"组件\": { \"血量\": { \"最大值\": 1, \"吃哪类伤害\": [\"爆炸\"] }, \"彩球\": { \"颜色数\": 1, \"转换为\": \"bomb\" } } }";
            var files = Files();
            files["pieces/test-block"] = "{ \"名字\": \"障碍\", \"占格\": \"2x2\", \"层\": \"棋子层\", \"组件\": {} }";
            files["pieces/test-ball"] = Ball;
            Assert.NotEmpty(new ContentPack(files).PieceDefs);
            files["pieces/test-ball"] = Ball.Replace("\"bomb\"", "null");
            Assert.NotEmpty(new ContentPack(files).PieceDefs);

            files["pieces/test-ball"] = Ball.Replace(from, to);
            var errors = Assert.Throws<ContentException>(() => new ContentPack(files)).Errors;
            Assert.Contains(errors, e => e.StartsWith("pieces/test-ball") && e.Contains(message));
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
                + "\"图例\": { \"r\": { \"棋子\": \"fruit\", \"开局颜色\": \"红\" }, \"i\": \"test-ice\", \"X\": \"test-block\" },"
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
