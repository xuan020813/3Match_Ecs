using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>地面层：铺在棋子下面，不占位置；上面的挡不挡得住伤害，看上面是什么。</summary>
    public class GroundTests
    {
        readonly BoardRunner runner = new BoardRunner();

        GameState Open(string[] main, string[] ground, string[] cover = null, bool refill = false, BoardRules rules = null, PieceDef custom = null)
            => runner.NewGame(TestBoard.Config(main, cover, refill, rules: rules, custom: custom, ground: ground), 1);

        static int[] Grounds(GameState state) => Enumerable.Range(0, state.Board.CellCount).Select(cell => TestBoard.GroundAt(state, cell)).ToArray();

        // ---- 什么时候挨打 ----

        [Fact]
        public void A_match_hurts_the_fruits_and_the_ground_under_them()
        {
            var state = Open(new[] { "RRR", "SSS" }, new[] { "ss.", "sss" });
            Assert.Equal(new[] { "...", "SSS" }, TestBoard.Draw(state));
            Assert.Equal(new[] { 1, 1, 0, 2, 2, 2 }, Grounds(state));   // 挨着的格子只受溅射，雪不吃
        }

        /// <summary>先打上面的，全部打完再打地面；整件事还是一次攻击。</summary>
        [Fact]
        public void The_ground_comes_last_in_the_same_attack()
        {
            var state = Open(new[] { "RRGR", "SSSS" }, new[] { "s...", "...." });
            var events = runner.Step(state, PlayerInput.Swap(2, 3)).Events.Where(e => e.Kind != EventKind.Swapped).ToArray();
            Assert.Equal(EventKind.Attacked, events[0].Kind);
            Assert.Single(events, e => e.Kind == EventKind.Attacked);
            Assert.Equal((EventKind.Damaged, 0, 1), (events.Last().Kind, events.Last().To, events.Last().Value));
            Assert.Equal(3, events.Count(e => e.Kind == EventKind.Died));
        }

        /// <summary>空的、可匹配的、能触发的，下面的地面跟着挨打；障碍和盖着东西的都挡住。</summary>
        [Fact]
        public void What_lies_above_decides_whether_a_blast_reaches_the_ground()
        {
            // 中间的炸弹炸 5×5，左下角的水果上盖着冰。水果 0、空格 1、另一个炸弹 5、炸弹自己 6 打得到；箱子、石头、铁块、绿障碍、冰都挡住。
            var state = Open(new[] { "R.xS", "n*gt", "RSSS" }, new[] { "ssss", "ssss", "ssss" }, cover: new[] { "....", "....", "i..." });
            Assert.All(Grounds(state), health => Assert.Equal(2, health));
            runner.Step(state, PlayerInput.Click(5));
            Assert.Equal(new[] { 1, 1, 2, 2, 1, 1, 2, 2, 2, 2, 2, 2 }, Grounds(state));
        }

        [Fact]
        public void A_cover_takes_the_match_and_shields_the_ground()
        {
            var state = Open(new[] { "RRR" }, new[] { "sss" }, cover: new[] { ".i." });
            Assert.Equal(new[] { 1, 2, 1 }, Grounds(state));
        }

        /// <summary>连着炸两遍：第一遍打掉盖着的，第二遍才到地面。</summary>
        [Fact]
        public void The_second_blast_reaches_what_the_first_uncovered()
        {
            var state = Open(new[] { "?GGS" }, new[] { ".ss." }, cover: new[] { ".b.." }, custom: TestBoard.Blaster(2));
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal((2, 2), (TestBoard.GroundAt(state, 1), TestBoard.GroundAt(state, 2)));   // 罩子不吃爆炸，一直挡着；右边那格炸不到

            state = Open(new[] { "?SS", "GSS", "SSS" }, new[] { "...", "s..", "..." }, cover: new[] { "...", "w..", "..." }, custom: TestBoard.Blaster(2));
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(1, TestBoard.GroundAt(state, 3));
            Assert.Equal(".SS", TestBoard.Draw(state)[1]);
        }

        [Fact]
        public void A_wide_ground_counts_one_attack_once()
        {
            var state = Open(new[] { "RRR", "SSS" }, new[] { "u..", "..." });
            Assert.Equal(8, TestBoard.GroundAt(state, 4));
        }

        [Fact]
        public void A_piece_that_sets_itself_off_only_hurts_the_ground_by_its_blast()
        {
            var state = Open(new[] { "f.x", "SSS" }, new[] { "s..", "..." });   // 只飞、不炸，飞去打箱子
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(2, TestBoard.GroundAt(state, 0));

            state = Open(new[] { "*.S", "SSS" }, new[] { "s..", "..." });
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(1, TestBoard.GroundAt(state, 0));
        }

        /// <summary>
        /// 还没有轮到自己触发，就先被别的打掉了：那一下不能落到这一格剩下的东西上。
        /// 稳炸弹打中彩球+炸弹和横火箭：红的先换成炸弹，火箭再把它炸掉，这时才轮到它自己触发。
        /// </summary>
        [Fact]
        public void One_that_is_gone_before_it_sets_itself_off_leaves_the_ground_alone()
        {
            string[] main = { "1n-SSSR.", "SSSSSSSS" };
            var state = Open(main, new[] { "......u.", "........" });
            runner.Step(state, PlayerInput.Click(1));
            Assert.Equal(7, TestBoard.GroundAt(state, 6));   // 火箭一下，换出来的炸弹炸一下

            var plate = new PieceDef("plate", "铺板", new Blueprint(), Layer.Ground);   // 没有血量的，以前会出错
            state = Open(main, new[] { "......?.", "........" }, custom: plate);
            Assert.Equal(Reject.None, runner.Step(state, PlayerInput.Click(1)).Reject);
        }

        /// <summary>彩球打掉的水果，下面的地面跟着挨打；换成炸弹的那一下不算，后来炸的才算。</summary>
        [Fact]
        public void The_ball_reaches_the_ground_but_a_conversion_does_not()
        {
            var state = Open(new[] { "@RSS", "SSSR" }, new[] { "ssss", "ssss" });
            runner.Step(state, PlayerInput.Swap(0, 1));
            Assert.Equal(new[] { 1, 1, 2, 2, 2, 2, 2, 1 }, Grounds(state));

            // 变出来的只会飞，不会炸，都飞去打箱子：地面一点没少。
            state = Open(new[] { "@dxS", "SSSR" }, new[] { "ssss", "ssss" }, rules: TestBoard.BallRules);
            runner.Step(state, PlayerInput.Swap(0, 1));
            Assert.Contains(state.Events, e => e.Kind == EventKind.Flew || e.Kind == EventKind.Left);
            Assert.Equal(new[] { 2, 2, 2, 2, 2, 2, 2, 2 }, Grounds(state));
        }

        // ---- 不占位置 ----

        [Fact]
        public void Pieces_fall_refill_swap_and_match_over_the_ground_as_if_it_were_not_there()
        {
            var bare = TestBoard.Random(7, 7, colors: Colors.Red | Colors.Yellow | Colors.Green | Colors.Blue, bombs: 5, rules: TestBoard.DroneRules());
            var level = bare.Level;
            var floor = new PieceDef("floor", "地板", new Blueprint(), Layer.Ground);   // 没有血量，什么都改变不了
            var pieces = bare.Pieces.Append(floor).ToArray();
            var laid = new GameConfig(pieces, bare.Rules, new LevelDef
            {
                Id = level.Id, Width = level.Width, Height = level.Height, Moves = level.Moves, Colors = level.Colors, Exists = level.Exists,
                RandomCells = level.RandomCells, Spawns = level.Spawns, Placements = Enumerable.Range(0, 49).Select(cell => new Placement(pieces.Length - 1, cell)).ToArray(),
            });
            var a = runner.NewGame(bare, 9);
            var b = runner.NewGame(laid, 9);
            Assert.Equal(98, b.World.Count);
            var rng = new Rng(4);
            int legal = 0;
            for (int step = 0; step < 300; step++)
            {
                int cell = rng.Range(49);
                var input = rng.Range(4) == 0 ? PlayerInput.Click(cell) : PlayerInput.Swap(cell, rng.Range(2) == 0 ? cell + 1 : cell + 7);
                var reject = runner.Step(a, input).Reject;
                Assert.Equal(reject, runner.Step(b, input).Reject);
                Assert.Equal(TestBoard.Draw(a), TestBoard.Draw(b));
                if (reject == Reject.None) legal++;
            }
            Assert.True(legal > 40, "只走成了 " + legal + " 步");
            Assert.All(Enumerable.Range(0, 49), cell => Assert.False(b.Board.At(Layer.Ground, cell).IsNone));
        }

        [Fact]
        public void The_ground_is_neither_clicked_nor_swapped()
        {
            var state = Open(new[] { "R..", "SSS" }, new[] { ".s.", "..." });
            Assert.Equal(Reject.NotClickable, runner.Step(state, PlayerInput.Click(1)).Reject);
            Assert.Equal(Reject.NotSwappable, runner.Step(state, PlayerInput.Swap(0, 1)).Reject);
        }

        /// <summary>空格上的雪也飞得过去。它不算障碍，所以有箱子先打箱子；只比血量时，比的是雪的。</summary>
        [Theory]
        [InlineData("..", "s.", false, 1)]
        [InlineData(".x", "s.", false, 2)]
        [InlineData(".x", "s.", true, 1)]
        [InlineData(".R", "s.", true, 2)]
        [InlineData("..", "..", true, -1)]
        public void A_flight_may_go_for_bare_ground(string main, string ground, bool healthOnly, int end)
        {
            var seeker = TestBoard.Seeker(new Area(AreaShape.Cell), healthOnly ? new[] { SeekRule.LowestHealth } : TestBoard.Usual);
            var state = runner.NewGame(TestBoard.Config(new[] { "?" + main }, custom: seeker, ground: new[] { "." + ground }), 1);
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(end, state.Events.Where(e => e.Kind == EventKind.Flew).Select(e => e.To).DefaultIfEmpty(-1).Single());
            if (end == 1) Assert.Equal(1, TestBoard.GroundAt(state, 1));
        }

        /// <summary>吃不了这类伤害的地面不选。</summary>
        [Fact]
        public void A_flight_never_goes_for_bare_ground_it_cannot_hurt()
        {
            var board = new GroupBoard().Add('m', GroupBoard.Piece("moss", "苔藓", Layer.Ground, GameComponents.All.Value(new Health { Max = 1, Takes = DamageKinds.Match })));
            var state = runner.NewGame(board.Config(new[] { "f." }, ground: new[] { ".m" }), 1);
            runner.Step(state, PlayerInput.Click(0));
            Assert.DoesNotContain(state.Events, e => e.Kind == EventKind.Flew);
        }

        /// <summary>雪是目标时，空格上的和水果底下的一样好；箱子压着的打不到，不算。</summary>
        [Fact]
        public void Bare_ground_counts_for_the_goal_like_ground_under_a_fruit()
        {
            var seeker = TestBoard.Seeker(new Area(AreaShape.Cell), SeekRule.Goal);
            var config = TestBoard.Config(new[] { "?.RxG" }, custom: seeker, ground: new[] { ".sss." });
            config.Level.Goals = new[] { new Goal(TestBoard.IndexOf("snow"), CountKind.Cleared, 3) };
            var ends = Enumerable.Range(1, 40).Select(seed =>
            {
                var state = runner.NewGame(config, (ulong)seed);
                runner.Step(state, PlayerInput.Click(0));
                return state.Events.Single(e => e.Kind == EventKind.Flew).To;
            });
            Assert.Equal(new[] { 1, 2 }, ends.Distinct().OrderBy(cell => cell));
        }

        /// <summary>寻路飞到的那一格，上面的和地面一起挨打。</summary>
        [Fact]
        public void A_flight_reaches_the_ground_where_it_lands()
        {
            var state = Open(new[] { "fSG" }, new[] { "..s" });
            runner.Step(state, PlayerInput.Click(0));
            Assert.Equal(1, TestBoard.GroundAt(state, 2));
        }

        // ---- 编辑器里试 ----

        [Fact]
        public void The_sandbox_can_place_hit_and_destroy_the_ground()
        {
            int snow = TestBoard.IndexOf("snow");
            var sandbox = new Sandbox(TestBoard.Config(new[] { "RS", "SS" }));
            Assert.True(sandbox.Fits(snow, 0));   // 上面有水果也放得下
            sandbox.Place(snow, 0, default);
            Assert.False(sandbox.Fits(snow, 0));
            Assert.False(sandbox.Hit(0, DamageKinds.Splash));
            Assert.True(sandbox.Hit(0, DamageKinds.Match));
            Assert.Equal((1, 3 + 1), (TestBoard.GroundAt(sandbox.State, 0), sandbox.State.World.Count));   // 水果没了

            Assert.Equal(Reject.None, sandbox.Destroy(0).Reject);
            Assert.Equal(3, sandbox.State.World.Count);
            Assert.Equal(Reject.NotClickable, sandbox.Destroy(0).Reject);   // 空格
        }

        // ---- 关卡文件 ----

        const string Snow = "{ \"名字\": \"雪面\", \"占格\": \"1x1\", \"层\": \"地面层\", \"组件\": { \"血量\": { \"最大值\": 2, \"吃哪类伤害\": [\"匹配\", \"爆炸\"] } } }";

        static Dictionary<string, string> Files(string ground)
        {
            var files = ContentFiles.FromDirectory(Repo.Path("Assets/HotUpdate/Content"));
            files["pieces/test-snow"] = Snow;
            files["levels/test"] = "{ \"名字\": \"测试\", \"步数\": 5, \"颜色\": [\"红\", \"黄\", \"绿\", \"蓝\"], \"补充\": { \"fruit\": 1 },"
                + "\"图例\": { \"s\": \"test-snow\", \"t\": { \"棋子\": \"test-snow\", \"开局血量\": 1 }, \"r\": { \"棋子\": \"fruit\", \"开局颜色\": \"红\" } },"
                + "\"棋盘\": [ \"r? \", \"???\" ], \"地面\": " + ground + " }";
            return files;
        }

        [Fact]
        public void A_level_can_have_a_ground_under_its_pieces()
        {
            var content = new ContentPack(Files("[ \"st.\", \"..s\" ]"));
            var state = new BoardRunner().NewGame(content.Level("test"), 1);
            Assert.Equal(new[] { 2, 1, 0, 0, 0, 2 }, Grounds(state));
            Assert.Equal(5, Enumerable.Range(0, 6).Count(cell => !state.Board.Top(cell).IsNone));

            // 写出来再读，还是一样。
            var errors = new List<string>();
            var level = LevelFile.Read(LevelFile.Write(content.Level("test").Level, content.PieceDefs), "test", content.PieceDefs, errors);
            Assert.Empty(errors);
            Assert.Equal(content.Level("test").Level.Placements.Select(p => (p.Piece, p.Cell, p.Openings.Count)).OrderBy(p => p), level.Placements.Select(p => (p.Piece, p.Cell, p.Openings.Count)).OrderBy(p => p));
        }

        [Theory]
        [InlineData("[ \"..s\", \"...\" ]", "第 1 行第 3 格放不下雪面")]   // 没有格子
        [InlineData("[ \"r..\", \"...\" ]", "第 1 行第 1 格的水果不在这一层")]
        [InlineData("[ \"s..\" ]", "「覆盖」「地面」要和「棋盘」一样大")]
        [InlineData("[ \"?..\", \"...\" ]", "第 1 行第 1 格的 ? 在「图例」里没有")]
        public void Mistakes_in_the_ground_are_reported(string ground, string message)
            => Assert.Contains(Assert.Throws<ContentException>(() => new ContentPack(Files(ground))).Errors, error => error.Contains(message));

        [Fact]
        public void A_ground_piece_cannot_match_or_be_set_off()
        {
            var files = Files("[ \"s..\", \"...\" ]");
            files["pieces/test-snow"] = Snow.Replace("\"组件\": {", "\"组件\": { \"触发\": { \"点击时\": true, \"交换时\": false }, \"颜色\": { \"哪几种\": [\"红\"], \"可匹配\": true },");
            var errors = Assert.Throws<ContentException>(() => new ContentPack(files)).Errors;
            Assert.Contains(errors, error => error.Contains("地面层的棋子不参与匹配"));
            Assert.Contains(errors, error => error.Contains("地面层的棋子点不到"));
        }
    }
}
