using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>关卡文件读了再写要一样；每一颗单独设的开局值要管用。</summary>
    public class LevelTests
    {
        static readonly PieceDef[] Pieces =
        {
            Piece("fruit", Layer.Main, 1, Set(new Health { Max = 1, Takes = DamageKinds.Match }), Set(new PieceColor { Options = Colors.Red | Colors.Blue, Matchable = YesNo.Yes }), Set<Fallable>()),
            Piece("box", Layer.Main, 1, Set(new Health { Max = 3, Takes = DamageKinds.Splash })),
            Piece("big", Layer.Main, 2, Set(new Health { Max = 9, Takes = DamageKinds.Splash })),
            Piece("rocket", Layer.Main, 1, Set(new Health { Max = 1, Takes = DamageKinds.Explosion }), Set(new PieceAxis { Options = Axes.Horizontal | Axes.Vertical })),
            Piece("ice", Layer.Cover, 1, Set(new Health { Max = 2, Takes = DamageKinds.Match })),
        };

        const string Full = "{\n  \"名字\": \"样样都有\",\n  \"步数\": 12,\n  \"颜色\": [\"红\", \"蓝\"],\n  \"补充\": { \"fruit\": 3 },\n"
            + "  \"图例\": {\n    \"A\": { \"棋子\": \"fruit\", \"开局颜色\": \"红\" },\n    \"B\": \"fruit\",\n    \"C\": { \"棋子\": \"box\", \"开局血量\": 2 },\n    \"D\": \"box\",\n"
            + "    \"E\": { \"棋子\": \"big\", \"开局血量\": 5 },\n    \"F\": { \"棋子\": \"rocket\", \"开局方向\": \"竖\" },\n    \"G\": { \"棋子\": \"ice\", \"开局血量\": 1 },\n    \"H\": \"ice\"\n  },\n"
            + "  \"棋盘\": [\n    \"AB? \",\n    \"CDE.\",\n    \"F...\"\n  ],\n  \"覆盖\": [\n    \"GH..\",\n    \"....\",\n    \"....\"\n  ]\n}\n";

        static PieceDef Piece(string id, Layer layer, int size, params ComponentValue[] components) => new PieceDef(id, id, new Blueprint(components), layer, size, size);
        static ComponentValue Set<T>(T value = default) where T : unmanaged => GameComponents.All.Value(value);

        static LevelDef Read(string text)
        {
            var errors = new List<string>();
            var level = LevelFile.Read(text, "test", Pieces, errors);
            Assert.Empty(errors);
            return level;
        }

        static GameConfig Config(LevelDef level, params ReplaceRule[] replaces) => new GameConfig(Pieces, new BoardRules(new MatchRule[0], replaces: replaces), level);

        [Fact]
        public void A_level_is_written_the_way_it_was_read() => Assert.Equal(Full, LevelFile.Write(Read(Full), Pieces));

        /// <summary>手写的关卡用编辑器存一遍，内容不能变，不然旧录像就对不上了。</summary>
        [Fact]
        public void Every_level_in_the_game_survives_the_editor()
        {
            var files = ContentFiles.FromDirectory(Repo.Path("Assets/HotUpdate/Content"));
            var pieces = new ContentPack(files).PieceDefs;
            foreach (var (name, text) in files.Where(file => file.Key.StartsWith("levels/")))
            {
                var errors = new List<string>();
                Assert.Equal(text.Replace("\r\n", "\n"), LevelFile.Write(LevelFile.Read(text, name, pieces, errors), pieces));
            }
        }

        /// <summary>同一种棋子设成很多样子，字符不够用时接着往后拿。</summary>
        [Fact]
        public void There_are_always_enough_letters()
        {
            var many = Piece("many", Layer.Main, 1, Set(new Health { Max = 100, Takes = DamageKinds.Match }));
            var level = new LevelDef { Name = "多", Width = 10, Height = 10, Moves = 1, Colors = Colors.Red, Exists = Enumerable.Repeat(true, 100).ToArray() };
            level.Placements = Enumerable.Range(0, 100).Select(cell => new Placement(0, cell, TestBoard.Opening<Health>(cell + 1))).ToArray();
            var errors = new List<string>();
            var read = LevelFile.Read(LevelFile.Write(level, new[] { many }), "many", new[] { many }, errors);
            Assert.Empty(errors);
            Assert.Equal(Enumerable.Range(1, 100), read.Placements.Select(p => (int)p.Openings.Single().Value));
        }

        /// <summary>说清楚哪里不对；读得出来的照样给，关卡编辑器才能打开它来修。</summary>
        [Fact]
        public void A_level_with_mistakes_says_why()
        {
            var errors = new List<string>();
            var level = LevelFile.Read(Full.Replace("\"box\", \"开局血量\": 2", "\"box\", \"开局血量\": 4"), "levels/a", Pieces, errors);
            Assert.Equal("levels/a 的「图例」：box的「开局血量」要在 1 到 3 之间", Assert.Single(errors));
            Assert.NotEmpty(level.Placements);
            Assert.Null(LevelFile.Read("{}", "levels/b", Pieces, errors));
        }

        /// <summary>设过的照设的来，没设的血量是满的，颜色和方向随机。</summary>
        [Fact]
        public void Each_piece_starts_the_way_the_level_says()
        {
            var state = new BoardRunner().NewGame(Config(Read(Full.Replace("AB? ", "AB. "))), 1);
            int At(int x, int y) => state.World.Get<Health>(state.Board.At(Layer.Main, state.Board.Cell(x, y))).Current;
            Assert.Equal((2, 3, 5), (At(0, 1), At(1, 1), At(2, 1)));
            Assert.Equal((1, 2), (TestBoard.HealthAt(state, 0, 0), TestBoard.HealthAt(state, 1, 0)));
            Assert.Equal(Colors.Red, state.World.Get<PieceColor>(state.Board.At(Layer.Main, 0)).Value);
            Assert.Equal(Axes.Vertical, state.World.Get<PieceAxis>(state.Board.At(Layer.Main, state.Board.Cell(0, 2))).Value);
        }

        /// <summary>整局换掉的棋子，单独设过的能留就留，新的设不了就照平常来。</summary>
        [Fact]
        public void A_replaced_piece_keeps_only_what_it_can_have()
        {
            // 箱子换成火箭：血量最多是 1，设的 2 不能要。
            var state = new BoardRunner().NewGame(Config(Read(Full), new ReplaceRule("k", 1, 3), new ReplaceRule("k", 3, 1)), 1, new[] { "k" });
            var entity = state.Board.At(Layer.Main, 4);
            Assert.Equal(3, state.World.Get<Unit>(entity).Piece);
            Assert.Equal(1, state.World.Get<Health>(entity).Current);
            // 火箭换成箱子：它没有方向，血量没设过，是满的。
            entity = state.Board.At(Layer.Main, 8);
            Assert.Equal((1, 3), (state.World.Get<Unit>(entity).Piece, state.World.Get<Health>(entity).Current));
        }

        /// <summary>编辑时看的是刚摆好的样子：随机的空着，下面空了也不掉。</summary>
        [Fact]
        public void Laying_a_level_out_does_not_start_it()
        {
            var state = Sandbox.Lay(Config(Read(Full)));
            Assert.True(state.Board.At(Layer.Main, 2).IsNone);
            Assert.False(state.Board.At(Layer.Main, 0).IsNone);
            Assert.Equal(8, state.World.Count);
            Assert.Empty(state.Events);
        }
    }
}
