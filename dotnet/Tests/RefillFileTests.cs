using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>关卡文件里的颜色份数、补充口、补充表。</summary>
    public class RefillFileTests
    {
        static readonly IReadOnlyList<PieceDef> Pieces = new ContentPack(ContentFiles.FromDirectory(Repo.Path("Assets/HotUpdate/Content"))).PieceDefs;

        const string Head = "{ \"名字\": \"试\", \"步数\": 9, \"颜色\": [\"红\", \"绿\"], \"补充\": { \"fruit\": 1 }, \"棋盘\": [\"...\", \". .\", \"...\"]";
        const string Table = "\"挑法\": \"份数\", \"棋子\": [ { \"放\": \"vase\", \"份数\": 2 } ]";

        static LevelDef Read(string text, out List<string> errors)
        {
            errors = new List<string>();
            return LevelFile.Read(text, "试", Pieces, errors);
        }

        static LevelDef Good(string more)
        {
            var level = Read(Head + more + " }", out var errors);
            Assert.Empty(errors);
            return level;
        }

        static string IdOf(RefillItem item) => Pieces[item.Piece].Id;

        [Fact]
        public void Nothing_written_means_the_top_cells_and_even_colours()
        {
            var level = Good("");
            Assert.Null(level.Entrances);
            Assert.Empty(level.Tables);
            Assert.Equal(Colors.None, level.ColorShares.Left);
            string text = LevelFile.Write(level, Pieces);
            Assert.DoesNotContain("补充口", text);
            Assert.DoesNotContain("补充表", text);
        }

        [Theory]
        [InlineData("{ \"红\": 20, \"绿\": 5 }", 20, 5)]
        [InlineData("{ \"红\": 20, \"绿\": 20 }", 0, 0)]   // 一样多就是没有份数
        public void Colours_can_have_shares(string colors, int red, int green)
        {
            var level = Read(Head.Replace("[\"红\", \"绿\"]", colors) + " }", out var errors);
            Assert.Empty(errors);
            Assert.Equal((Colors.Red | Colors.Green, red, green), (level.Colors, level.ColorShares.Red, level.ColorShares.Green));
        }

        [Fact]
        public void Entrances_and_their_tables_are_read()
        {
            var level = Good(", \"补充口\": [\"#.2\", \"...\", \".1.\"], \"补充表\": {"
                + " \"2\": { \"挑法\": \"顺序\", \"循环\": 3, \"棋子\": [ { \"放\": { \"棋子\": \"fruit\", \"开局颜色\": \"红\" }, \"个数\": 4 }, { \"放\": \"vase\", \"个数\": 1 } ] },"
                + " \"1\": { \"挑法\": \"概率\", \"棋子\": [ { \"放\": \"haystack\", \"概率\": 30, \"盘面最少\": 1, \"盘面最多\": 2 } ] } }");
            Assert.Equal(new[] { (0, Entrance.NoTable), (2, 1), (7, 0) }, level.Entrances.Select(one => (one.Cell, one.Table)));
            var (chance, order) = (level.Tables[0], level.Tables[1]);
            Assert.Equal(('1', RefillPick.ByChance, 1), (chance.Letter, chance.Pick, chance.Rounds));
            var item = Assert.Single(chance.Items);
            Assert.Equal(("haystack", 0, 30, 1, 2), (IdOf(item), item.Count, item.Share, item.Fewest, item.Most));
            Assert.Equal(('2', RefillPick.InOrder, 3, 5), (order.Letter, order.Pick, order.Rounds, order.RoundLength));
            Assert.Equal(new[] { ("fruit", 4, 1), ("vase", 1, 0) }, order.Items.Select(one => (IdOf(one), one.Count, one.Openings.Count)));
        }

        [Fact]
        public void Written_levels_come_back_the_same()
        {
            var level = Good(", \"补充口\": [\"A.#\", \"...\", \"...\"], \"补充表\": { \"A\": { \"挑法\": \"份数\", \"棋子\": [ { \"放\": \"vase\", \"份数\": 2, \"个数\": 24, \"盘面最少\": 1, \"盘面最多\": 3 }, { \"放\": { \"棋子\": \"fruit\", \"开局颜色\": \"绿\" }, \"份数\": 5 } ] } }");
            level.ColorShares = new ColorCounts { Red = 3, Green = 1 };
            string text = LevelFile.Write(level, Pieces);
            var back = Read(text, out var errors);
            Assert.Empty(errors);
            Assert.Equal(text, LevelFile.Write(back, Pieces));
            Assert.Equal((24, 2, 1, 3), (back.Tables[0].Items[0].Count, back.Tables[0].Items[0].Share, back.Tables[0].Items[0].Fewest, back.Tables[0].Items[0].Most));
            Assert.Equal((3, 1), (back.ColorShares.Red, back.ColorShares.Green));
        }

        [Theory]
        [InlineData(", \"补充口\": [\"#..\", \".#.\", \"...\"]", "那里没有格子")]
        [InlineData(", \"补充口\": [\"#1.\", \"...\", \"...\"]", "在「补充表」里没有")]
        [InlineData(", \"补充口\": [\"#..\"]", "一样大")]
        [InlineData(", \"补充表\": { \"1\": { " + Table + " } }", "哪几格用它")]
        [InlineData(", \"补充口\": [\"#..\", \"...\", \"...\"], \"补充表\": { \"#\": { " + Table + " } }", "要是一个字符")]
        [InlineData(", \"补充口\": [\"1..\", \"...\", \"...\"], \"补充表\": { \"1\": { \"挑法\": \"份数\", \"棋子\": [] } }", "至少要写一样")]
        [InlineData(", \"补充口\": [\"1..\", \"...\", \"...\"], \"补充表\": { \"1\": { \"挑法\": \"概率\", \"棋子\": [ { \"放\": \"vase\", \"概率\": 101 } ] } }", "不能超过 100")]
        [InlineData(", \"补充口\": [\"1..\", \"...\", \"...\"], \"补充表\": { \"1\": { \"挑法\": \"顺序\", \"棋子\": [ { \"放\": \"vase\", \"份数\": 1, \"个数\": 1 } ] } }", "不认识「份数」")]
        [InlineData(", \"补充口\": [\"1..\", \"...\", \"...\"], \"补充表\": { \"1\": { \"挑法\": \"份数\", \"棋子\": [ { \"放\": \"vase\", \"份数\": 1, \"盘面最少\": 3, \"盘面最多\": 2 } ] } }", "不能比「盘面最多」大")]
        [InlineData(", \"补充口\": [\"1..\", \"...\", \"...\"], \"补充表\": { \"1\": { \"挑法\": \"顺序\", \"棋子\": [ { \"放\": \"mushroom-box\", \"个数\": 1 } ] } }", "只能补充棋子层上占 1x1 的棋子")]
        [InlineData(", \"目标\": [ { \"棋子\": \"vase\", \"计\": \"消除\", \"数量\": \"全部\" } ], \"补充口\": [\"1..\", \"...\", \"...\"], \"补充表\": { \"1\": { " + Table + " } }", "「数量」要写整数")]
        public void Mistakes_are_explained(string more, string message)
        {
            Read(Head + more + " }", out var errors);
            Assert.Contains(errors, error => error.Contains(message));
        }

        [Fact]
        public void Entrances_need_something_to_fall_back_on()
        {
            Read(Head.Replace("{ \"fruit\": 1 }", "{}") + ", \"补充口\": [\"#..\", \"...\", \"...\"] }", out var errors);
            Assert.Contains("「补充」就不能是空的", Assert.Single(errors));
        }
    }
}
