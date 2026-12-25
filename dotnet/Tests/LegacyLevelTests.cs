using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using Xunit;

namespace Match3.Tests
{
    /// <summary>
    /// 把 Legacy 的关卡换成我们的。每一段文字都是照着 Legacy 的格式手写的一小关，格子写成 <c>Cell(列, 行, "编号,血量,标签,值…")</c>，
    /// 行和 Legacy 一样从下往上数。
    /// </summary>
    public class LegacyLevelTests
    {
        static readonly ContentPack Pack = new ContentPack(ContentFiles.FromDirectory(Repo.Path("Assets/HotUpdate/Content")));
        static readonly IReadOnlyList<PieceDef> Pieces = Pack.PieceDefs;

        const string RedGreen = "{ \"type\": \"1\", \"amount\": 20 }, { \"type\": \"2\", \"amount\": 20 }";
        const string Exit = "77,1", FrogExit = "101,1";

        static string Cell(int x, int y, params string[] pieces)
            => "{ \"pos\": { \"x\": " + x + ", \"y\": " + y + " }, \"buildingInfoList\": [ " + string.Join(", ", pieces.Append("74,1").Select(Info)) + " ] }";

        static string Info(string numbers) => "{ \"serializableCustomDataList\": [ " + numbers + " ] }";

        /// <summary>一整块空格子，从第 0 列第 0 行起；另外写了的那几格用写的。</summary>
        static string[] Field(int width, int height, params string[] cells)
        {
            var empty = Enumerable.Range(0, width * height).Select(i => (X: i % width, Y: i / width)).Where(at => !cells.Any(cell => cell.StartsWith("{ \"pos\": { \"x\": " + at.X + ", \"y\": " + at.Y + " }")));
            return cells.Concat(empty.Select(at => Cell(at.X, at.Y))).ToArray();
        }

        static string Text(string data, params string[] cells) => Text(RedGreen, data, cells);
        static string Text(string gems, string data, string[] cells)
            => "{ \"data\": { \"moves\": 20, \"gems\": [ " + gems + " ]" + (data == "" ? "" : ", " + data) + " }, \"layout\": { \"fieldInfoList\": [ " + string.Join(", ", cells) + " ] }, \"cv\": 1, \"sv\": 46 }";

        static string Goals(params (int Type, int Amount)[] goals) => "\"objectives\": [ " + string.Join(", ", goals.Select(goal => "{ \"type\": \"" + goal.Type + "\", \"amount\": " + goal.Amount + " }")) + " ]";

        static string Table(int id, int type, string items, int rounds = 0, bool counts = false)
            => "{ \"id\": " + id + ", \"type\": " + type + ", \"loopTimes\": " + rounds + ", \"isCheckBoard\": " + (counts ? "true" : "false") + ", \"itemList\": [ " + items + " ] }";
        static string Item(string piece, int num = 0, bool limit = false, int weight = 0, int chance = 0, int min = 0, int max = 0)
            => "{ \"buildingInfo\": " + Info(piece) + ", \"num\": " + num + ", \"isLimitNum\": " + (limit ? "true" : "false") + ", \"weight\": " + weight + ", \"probability\": " + chance + ", \"minSpawn\": " + min + ", \"maxSpawn\": " + max + " }";
        static string Tables(params string[] tables) => "\"emitterSpawns_V2\": [ " + string.Join(", ", tables) + " ]";

        /// <summary>换过来，再写成我们的文件读一遍：没有错，而且和写之前一样。</summary>
        static LevelDef Read(string text, out List<LostPart> lost)
        {
            lost = new List<LostPart>();
            var level = LegacyLevel.Read(text, "试", Pieces, lost);
            var errors = new List<string>();
            string written = LevelFile.Write(level, Pieces);
            var back = LevelFile.Read(written, "", Pieces, errors);
            Assert.Empty(errors);
            Assert.Equal(written, LevelFile.Write(back, Pieces));
            Assert.Equal(Show(level), Show(back));
            return level;
        }

        /// <summary>什么都不丢。</summary>
        static LevelDef Whole(string text)
        {
            var level = Read(text, out var lost);
            Assert.Empty(lost.Select(part => part.Title + "：" + part.Detail));
            return level;
        }

        static string Lost(string text, string title)
        {
            Read(text, out var lost);
            return lost.Single(part => part.Title == title).Detail;
        }

        static string Show(int piece, IReadOnlyList<Opening> openings)
            => Pieces[piece].Id + string.Concat(openings.OrderBy(opening => opening.Field.Name, System.StringComparer.Ordinal).Select(opening => " " + opening.Field.Name + "=" + (opening.Value is PieceRef inside ? "(" + Show(inside.Index, opening.Inner) + ")" : ValueOf(opening.Value))));
        static string ValueOf(object value) => value is ColorCounts counts ? string.Join("+", new[] { Colors.Red, Colors.Green, Colors.Blue }.Select(color => counts[color])) : value.ToString();
        /// <summary>棋子照「行,列 编号 单独设的」写，行从上往下数。</summary>
        static string[] Show(LevelDef level) => level.Placements.Select(p => p.Cell / level.Width + "," + p.Cell % level.Width + " " + Show(p.Piece, p.Openings)).ToArray();
        static string[] ShowGoals(LevelDef level) => level.Goals.Select(goal => (goal.OfCells ? "草地" : Pieces[goal.Piece].Id) + " " + goal.Kind + " " + (goal.IsAll ? "全部" : goal.Count.ToString()) + (goal.Colors == Colors.None ? "" : " " + goal.Colors)).ToArray();
        static string[] ShowGroups(LevelDef level) => level.Groups.Select(group => group.Group + "：" + string.Join("，", group.Collects.Select(collect => Pieces[collect.Piece].Id + " " + collect.Color + " " + collect.Count))).ToArray();
        static string[] ShowTables(LevelDef level) => level.Tables.Select(table => table.Letter + " " + table.Pick + " " + table.Rounds + "：" + string.Join("，", table.Items.Select(item =>
            Show(item.Piece, item.Openings) + " " + item.Count + "/" + item.Share + "/" + item.Fewest + "/" + (item.Most == int.MaxValue ? "不限" : item.Most.ToString())))).ToArray();
        static string[] ShowEntrances(LevelDef level) => level.Entrances.Select(one => one.Cell + (one.Table == Entrance.NoTable ? "" : ":" + level.Tables[one.Table].Letter)).ToArray();

        // ---- 认不认得，读不读得出 ----

        [Fact]
        public void Is_tells_legacy_files_from_others()
        {
            string legacy = Text("", Cell(0, 0));
            Assert.True(LegacyLevel.Is(legacy));
            Assert.True(LegacyLevel.Is("\uFEFF" + legacy));
            Assert.True(LegacyLevel.Is(Text("", new string[0])));   // 只看样子
            Assert.False(LegacyLevel.Is("{ \"名字\": \"试\", \"步数\": 9, \"颜色\": [\"红\"], \"补充\": {}, \"棋盘\": [\"..\"] }"));
            Assert.False(LegacyLevel.Is("{ \"data\": { \"moves\": 1 }, \"board\": [] }"));
            Assert.False(LegacyLevel.Is("{ \"data\": 1, \"layout\": { \"fieldInfoList\": [] } }"));
            Assert.False(LegacyLevel.Is("[ 1, 2 ]"));
            Assert.False(LegacyLevel.Is(legacy.Substring(0, legacy.Length / 2)));
            Assert.False(LegacyLevel.Is("第一关"));
            Assert.False(LegacyLevel.Is(""));
            Assert.False(LegacyLevel.Is(null));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("第一关")]
        [InlineData("{ \"data\": { \"moves\": 3")]
        [InlineData("{ \"data\": {}, \"layout\": {} }")]
        [InlineData("{ \"data\": {}, \"layout\": { \"fieldInfoList\": [] } }")]
        [InlineData("{ \"data\": {}, \"layout\": { \"fieldInfoList\": [ null, 1, { \"pos\": 3 }, { \"pos\": { \"x\": 0, \"y\": 99 }, \"buildingInfoList\": [ { \"serializableCustomDataList\": [ 74, 1 ] } ] } ] } }")]
        public void A_file_without_a_board_says_why(string text)
        {
            var lost = new List<LostPart>();
            Assert.Null(LegacyLevel.Read(text, "试", Pieces, lost));
            Assert.Equal("读不了", Assert.Single(lost).Title);
        }

        /// <summary>写坏的几项当作没有写，别的照样读出来。</summary>
        [Fact]
        public void Broken_entries_are_skipped()
        {
            const string Data = "\"objectives\": { }, \"itemObjectives\": [ 5, null ], \"spawnRatios_V2\": 3, \"emitterSpawns_V2\": [ null, { \"id\": 1, \"type\": \"x\", \"itemList\": [ null, { \"buildingInfo\": 4 } ] } ], \"customPieceConfigs\": null";
            string text = Text("null, 7, { \"type\": \"1\", \"amount\": \"20\" }, { \"type\": \"2\", \"amount\": 99999999999 }", Data,
                new[] { "{ \"pos\": { \"x\": \"0\", \"y\": 0 }, \"buildingInfoList\": [ null, { }, { \"serializableCustomDataList\": [ 58 ] }, { \"serializableCustomDataList\": [ \"58\", 1, 5 ] }, " + Info("74,1") + " ] }", Cell(1, 0, "43,1,1,1") });
            var level = Whole(text);
            Assert.Equal(new[] { "0,0 bomb" }, Show(level));
            Assert.Equal(Colors.Red, level.Colors);
        }

        // ---- 棋盘 ----

        [Fact]
        public void The_board_is_cropped_and_turned_over()
        {
            var level = Whole(Text("", Cell(3, 7, "51,1,5,1"), Cell(4, 7, "51,1,5,7"), Cell(3, 5, "58,1")));
            Assert.Equal((2, 3, 20, "试", ""), (level.Width, level.Height, level.Moves, level.Name, level.Id));
            Assert.Equal(new[] { true, true, false, false, true, false }, level.Exists);
            Assert.Equal(new[] { "0,0 fruit 开局颜色=Red", "0,1 fruit", "2,0 bomb" }, Show(level));
            Assert.Equal("fruit", Pieces[Assert.Single(level.Spawns).Piece].Id);
        }

        /// <summary>颜色随机的水果一定是水果。写成「随机」的格子会照「补充」抽，往「补充」里加了别的，开局就不一样了。</summary>
        [Fact]
        public void A_fruit_of_any_color_stays_a_fruit()
        {
            var level = Whole(Text("", Cell(0, 0, "51,1,5,7"), Cell(1, 0, "51,1,5,7"), Cell(2, 0, "51,1,5,7")));
            Assert.Equal(new[] { "0,0 fruit", "0,1 fruit", "0,2 fruit" }, Show(level));
            Assert.Empty(level.RandomCells);

            level.Spawns = new[] { new SpawnWeight(Pieces.ToList().FindIndex(piece => piece.Id == "bomb"), 1) };
            var state = new BoardRunner().NewGame(new GameConfig(Pieces, Pack.BoardRules, level, "v"), 1);
            Assert.All(Enumerable.Range(0, 3), cell => Assert.Equal("fruit", Pieces[state.World.Get<Unit>(state.Board.At(Layer.Main, cell)).Piece].Id));
        }

        /// <summary>每一种写法：旧编号，后来改成标签的，单独设的。</summary>
        [Theory]
        [InlineData("51,1,5,3", "fruit 开局颜色=Blue")]
        [InlineData("51,1,5,2,6,1", "bird-feather 开局颜色=Green")]
        [InlineData("105,1,5,2", "bird-feather 开局颜色=Green")]
        [InlineData("51,1,5,7,6,3", "stacked-medium")]
        [InlineData("107,1,5,1,17,3", "stacked-big 开局颜色=Red")]
        [InlineData("2,1", "crate 开局血量=1")]
        [InlineData("2,2,5,1", "colored-crate 开局血量=2 开局颜色=Red")]
        [InlineData("57,1,12,1", "rocket 开局方向=Horizontal")]
        [InlineData("57,1,12,2", "rocket 开局方向=Vertical")]
        [InlineData("70,1", "rocket 开局方向=Vertical")]
        [InlineData("14,1", "beehive")]
        [InlineData("15,1", "beehive-closed")]
        [InlineData("14,1,16,1", "beehive-closed")]
        [InlineData("66,1", "lantern 开局血量=1")]
        [InlineData("66,1,16,1", "lantern")]
        [InlineData("67,1", "lantern")]
        [InlineData("56,3,7,1", "duck-egg 里面有东西=Yes")]
        [InlineData("56,3,7,108", "duck-egg 里面有东西=Yes")]
        [InlineData("69,1,7,3", "dryad-chest 开局血量=1 里面装着=(rocket 开局方向=Vertical)")]
        [InlineData("69,1,7,57,18,1", "dryad-chest 开局血量=1 里面装着=(rocket 开局方向=Horizontal)")]
        [InlineData("69,1,7,111", "dryad-chest 开局血量=1")]
        [InlineData("1,3", "cobweb")]
        [InlineData("36,2", "marble")]
        public void One_piece(string old, string ours) => Assert.Equal(new[] { "0,0 " + ours }, Show(Whole(Text("", Cell(0, 0, old), Cell(1, 0)))));

        [Fact]
        public void Marks_go_to_their_own_lists()
        {
            var level = Whole(Text("", Cell(0, 1, "75,1"), Cell(1, 1, "20,1"), Cell(0, 0, "76,1"), Cell(1, 0, "101,1", "20,1")));
            Assert.Equal(new[] { 0 }, level.BirthCells);
            Assert.Equal(new[] { 1, 3 }, level.WaterCells);
            Assert.Equal(new[] { 2, 3 }, level.ExitCells);
            Assert.Empty(level.Placements);
        }

        /// <summary>占多格的，其余几格的「部位」是 99，只写左上角那一格。</summary>
        [Fact]
        public void A_big_piece_is_written_once()
        {
            var level = Whole(Text("", Cell(0, 1, "18,4"), Cell(1, 1, "18,4,3,99"), Cell(0, 0, "18,4,3,99"), Cell(1, 0, "18,4,3,99"), Cell(2, 1, "72,2,12,2"), Cell(2, 0, "72,2,12,2,3,99")));
            Assert.Equal(new[] { "0,0", "0,2" }, Show(level).Select(line => line.Split(' ')[0]));
            Assert.Equal(new[] { "chess", "packaged-gummy-vertical" }, level.Placements.Select(p => Pieces[p.Piece].Id));
        }

        /// <summary>没有写哪几种颜色的，从份数最多的颜色拿起。</summary>
        [Fact]
        public void A_colour_box_takes_the_open_colours()
        {
            string[] cells = { Cell(0, 1, "12,4"), Cell(1, 1, "12,4,3,99"), Cell(0, 0, "12,4,3,99"), Cell(1, 0, "12,4,3,99") };
            Assert.Equal(new[] { "0,0 mushroom-box 开局血量=2 颜色次数=1+1+0" }, Show(Whole(Text("", cells))));
            cells[0] = Cell(0, 1, "12,4,10," + (1 + (3 << 4) + (3 << 8)));   // 四位一种：红、蓝、蓝
            Assert.Equal(new[] { "0,0 mushroom-box 开局血量=3 颜色次数=1+0+2" }, Show(Whole(Text("", cells))));
        }

        // ---- 几格连在一起的 ----

        /// <summary>同一列前后两条，不会接成一条，也不会叠在一格。</summary>
        [Fact]
        public void Two_chains_in_a_row_stay_apart()
        {
            var level = Whole(Text("", Cell(0, 0, "22,1,2,1,3,2"), Cell(0, 1, "22,1,2,1,3,1"), Cell(0, 2, "22,1,2,1,3,2"), Cell(0, 3, "22,1,2,1,3,1")));
            Assert.Equal(new[] { "0,0 gem-cutter 开局朝向=Up 组号=2", "1,0 gem-cutter 开局朝向=Up 组号=2", "2,0 gem-cutter 开局朝向=Up 组号=1", "3,0 gem-cutter 开局朝向=Up 组号=1" }, Show(level));
        }

        [Fact]
        public void A_chain_part_without_a_head_is_dropped()
        {
            string text = Text("", Cell(0, 0, "46,1,2,2,3,2"), Cell(1, 0, "46,1,2,2,3,1"), Cell(3, 0, "46,1,2,2,3,1"), Cell(2, 0));
            Assert.EndsWith("有几节接不到头，去掉了：第 1 行第 4 格", Lost(text, "断开的棋子"));
            Assert.Equal(2, Read(text, out _).Placements.Count);
        }

        [Fact]
        public void Wheat_follows_its_own_directions()
        {
            var level = Whole(Text("", Field(2, 3, Cell(0, 2, "83,1,2,2"), Cell(1, 2, "84,1,2,3"), Cell(1, 1, "83,1,2,3,3,99"), Cell(1, 0, "84,1,2,4"), Cell(0, 0, "84,1,2,4"))));
            Assert.Equal(new[] { "0,0 harvester 组号=1", "0,1 wheat 组号=1", "1,1 wheat 组号=1", "2,0 wheat 组号=1", "2,1 wheat 组号=1" }, Show(level));
        }

        /// <summary>两种棋子的第 1 组不是同一组；箭靶跟着同一格的架子。</summary>
        [Fact]
        public void Groups_are_numbered_over_the_whole_board()
        {
            const string Data = "\"itemObjectives\": [ { \"building\": 28, \"buildingId\": 1, \"type\": 8, \"amount\": 5 }, { \"building\": 28, \"buildingId\": 1, \"type\": 7, \"amount\": 3 }, { \"building\": 28, \"buildingId\": 1, \"type\": 8, \"amount\": 2 } ]";
            var level = Whole(Text(Data, Cell(0, 0, "27,1", "26,1,1,1"), Cell(1, 0, "28,1,1,1"), Cell(2, 0, "27,1", "26,1,1,2")));
            Assert.Equal(new[] { "0,0 target-rack 组号=1", "0,2 target-rack 组号=3", "0,0 target 组号=1", "0,1 curtain 组号=2", "0,2 target 组号=3" }, Show(level));
            Assert.Equal(new[] { "2：fruit Green 7，fruit Red 3" }, ShowGroups(level));
        }

        /// <summary>组写的先后就是优先级。</summary>
        [Fact]
        public void Wanted_things_keep_the_order_of_the_file()
        {
            const string Data = "\"itemObjectives\": [ { \"building\": 28, \"buildingId\": 2, \"type\": 7, \"amount\": 5 }, { \"building\": 28, \"buildingId\": 1, \"type\": 7, \"amount\": 3 } ]";
            Assert.Equal(new[] { "2：fruit Red 5", "1：fruit Red 3" }, ShowGroups(Whole(Text(Data, Cell(0, 0, "28,1,1,1"), Cell(1, 0, "28,1,1,2")))));
        }

        [Theory]
        [InlineData(1, "1,0", "0,0")]   // 头朝上，身子在下面
        [InlineData(3, "0,0", "0,0")]
        public void An_anchor_launcher_is_written_at_its_top_left(int facing, string head, string at)
        {
            const string Data = "\"itemObjectives\": [ { \"building\": 95, \"buildingId\": 1, \"type\": 7, \"amount\": 5 } ]";
            int row = head == "0,0" ? 1 : 0;
            var level = Whole(Text(Data, Cell(0, row, "95,1,1,1,2," + facing + ",3,2"), Cell(0, 1 - row, "95,1,1,1,2," + facing + ",3,1"), Cell(1, 0), Cell(1, 1)));
            Assert.Equal(at + " anchor-launcher 开局朝向=" + (facing == 1 ? "Up" : "Down") + " 组号=1", Assert.Single(Show(level)));
        }

        [Fact]
        public void Snowball_machines_share_one_total()
        {
            var level = Whole(Text("\"customPieceConfigs\": [ { \"pieceType\": 79, \"configValue\": 12 } ]", Cell(0, 0, "79,4"), Cell(1, 0, "79,3")));
            Assert.Equal(new[] { "0,0 snowball-machine 一共能放几个=12 组号=1", "0,1 snowball-machine 一共能放几个=12 开局血量=2 组号=1" }, Show(level));
            Assert.Contains("现在不限", Lost(Text("", Cell(0, 0, "79,4")), "雪球机"));
        }

        // ---- 叠在一格的 ----

        [Fact]
        public void What_shares_a_cell_with_a_crate_goes_inside()
        {
            var level = Whole(Text("", Cell(0, 0, "51,1,5,2", "2,1"), Cell(1, 0, "48,1", "51,1,5,7"), Cell(2, 0, "2,1", "57,1,12,1", "1,3")));
            Assert.Equal(new[] { "0,0 crate 开局血量=1 里面装着=(fruit 开局颜色=Green)", "0,1 cage 里面装着=(fruit)", "0,2 crate 开局血量=1 里面装着=(rocket 开局方向=Horizontal)", "0,2 cobweb" }, Show(level));
            Assert.Empty(level.RandomCells);
        }

        [Fact]
        public void What_does_not_fit_inside_is_dropped()
        {
            string text = Text("", Cell(0, 0, "2,1", "10,1"), Cell(1, 0));
            Assert.Equal("木箱里不能装桥洞，里面的去掉了：第 1 行第 1 格", Lost(text, "装在里面的棋子"));
            Assert.Equal(new[] { "0,0 crate 开局血量=1" }, Show(Read(text, out _)));
        }

        /// <summary>没有了箭靶，架子就消不掉，所以让幕布走。</summary>
        [Fact]
        public void Only_one_of_a_layer_stays_in_a_cell()
        {
            const string Data = "\"itemObjectives\": [ { \"building\": 28, \"buildingId\": 1, \"type\": 7, \"amount\": 5 } ]";
            string text = Text(Data, Cell(0, 0, "28,1,1,1", "26,1,1,1", "27,1"), Cell(1, 0, "14,1", "51,1,5,7"));
            var level = Read(text, out var lost);
            Assert.Equal(new[] { "target-rack", "beehive", "target" }, level.Placements.Select(p => Pieces[p.Piece].Id));
            Assert.Empty(level.RandomCells);
            Assert.Empty(level.Groups);
            Assert.Equal(new[] { "叠在一起的棋子", "收集要求" }, lost.Select(part => part.Title));
            Assert.Equal("蜂巢和水果叠在一格，我们只能留一样，去掉了水果：第 1 行第 2 格；箭靶和幕布叠在一格，我们只能留一样，去掉了幕布：第 1 行第 1 格", string.Join("；", lost[0].Detail.Split('；').OrderByDescending(line => line, System.StringComparer.Ordinal)));
        }

        [Fact]
        public void A_big_piece_that_sticks_out_is_dropped()
        {
            Assert.Contains("有一部分在棋盘外面", Lost(Text("", Cell(0, 0, "18,4"), Cell(1, 0)), "放不下的棋子"));
            Assert.Contains("有一部分在没有格子的地方", Lost(Text("", Cell(0, 1, "18,4"), Cell(1, 1), Cell(0, 0)), "放不下的棋子"));
        }

        // ---- 颜色、补充 ----

        [Fact]
        public void Colour_shares_are_written_only_when_they_differ()
        {
            Assert.Equal(Colors.None, Whole(Text("", Cell(0, 0))).ColorShares.Left);
            var level = Whole(Text("{ \"type\": \"1\", \"amount\": 30 }, { \"type\": \"2\", \"amount\": 20 }, { \"type\": \"3\", \"amount\": 0 }", "", new[] { Cell(0, 0) }));
            Assert.Equal(Colors.Red | Colors.Green, level.Colors);
            Assert.Equal((30, 20, 0), (level.ColorShares.Red, level.ColorShares.Green, level.ColorShares.Blue));
        }

        [Fact]
        public void Entrances_are_written_only_when_they_are_not_the_tops()
        {
            Assert.Null(Whole(Text("", Cell(0, 1, "7,1"), Cell(0, 0), Cell(1, 0, "7,1"))).Entrances);
            Assert.Equal(new[] { "0" }, ShowEntrances(Whole(Text("", Cell(0, 1, "7,1"), Cell(0, 0), Cell(1, 0)))));
            Assert.Equal(new[] { "0", "2", "3" }, ShowEntrances(Whole(Text("", Cell(0, 1, "7,1"), Cell(0, 0, "7,1"), Cell(1, 0, "7,1")))));
            Assert.Empty(Whole(Text("", Cell(0, 0))).Entrances);
        }

        /// <summary>顺序。没有用到的表不要，同一个号写了两遍的用前面那张，放不出来的那几样不写。</summary>
        [Fact]
        public void A_loop_becomes_an_ordered_table()
        {
            string data = Tables(Table(5, 0, Item("68,1", num: 1), rounds: 1), Table(3, 0, Item("68,1", num: 6) + ", " + Item("60,1") + ", " + Item("51,1,5,1", num: 2), rounds: 2, counts: true), Table(3, 0, Item("60,1", num: 1), rounds: 1));
            var level = Whole(Text(data, Cell(0, 0, "43,1,1,3"), Cell(1, 0, "7,1")));
            Assert.Equal(new[] { "1 InOrder 2：haystack 6/0/0/不限，fruit 开局颜色=Red 2/0/0/不限" }, ShowTables(level));
            Assert.Equal(new[] { "0:1", "1" }, ShowEntrances(level));
        }

        [Fact]
        public void Weights_become_a_table_of_shares()
        {
            string items = Item("57,1,12,2", num: 3, limit: true, weight: 10, min: 1, max: 4) + ", " + Item("51,1,5,7", num: 3, weight: 40, max: 99) + ", " + Item("60,1", weight: 0, max: 9) + ", " + Item("60,1", limit: true, weight: 5, max: 9);
            Assert.Equal(new[] { "1 ByShare 1：rocket 开局方向=Vertical 3/10/0/不限，fruit 0/40/0/不限" }, ShowTables(Whole(Text(Tables(Table(1, 1, items, rounds: 4)), Cell(0, 0, "43,1,1,1")))));
            Assert.Equal(new[] { "1 ByShare 1：rocket 开局方向=Vertical 3/10/1/4，fruit 0/40/0/99" }, ShowTables(Whole(Text(Tables(Table(1, 1, items, counts: true)), Cell(0, 0, "43,1,1,1")))));
        }

        /// <summary>概率是 0、又写了最少几颗的，只在不够时补。</summary>
        [Fact]
        public void Chances_become_a_table_of_chances()
        {
            string items = Item("59,1", chance: 100, min: 2, max: 5) + ", " + Item("60,2", chance: 0, min: 3, max: 8) + ", " + Item("68,1", chance: 0, max: 8) + ", " + Item("58,1", chance: 20);
            Assert.Equal(new[] { "1 ByChance 1：drone 0/100/2/5，vase 0/100/3/3" }, ShowTables(Whole(Text(Tables(Table(1, 2, items, counts: true)), Cell(0, 0, "43,1,1,1")))));
            Assert.Equal(new[] { "1 ByChance 1：drone 0/100/0/不限，bomb 0/20/0/不限" }, ShowTables(Whole(Text(Tables(Table(1, 2, items)), Cell(0, 0, "43,1,1,1")))));
        }

        /// <summary>没有用表的补充口合用一张。没有补充口用到就不写。</summary>
        [Fact]
        public void Spawn_ratios_are_the_table_of_plain_entrances()
        {
            string data = "\"spawnRatios_V2\": [ { \"buildingInfo\": " + Info("53,1") + ", \"probability\": 30, \"minSpawn\": 1, \"maxSpawn\": 4 } ]";
            var level = Whole(Text(data, Cell(0, 0, "7,1"), Cell(1, 0, "7,1")));
            Assert.Equal(new[] { "1 ByChance 1：turtle 0/30/1/4" }, ShowTables(level));
            Assert.Equal(new[] { "0:1", "1:1" }, ShowEntrances(level));
            Assert.Empty(Whole(Text(data, Cell(0, 0))).Tables);
        }

        /// <summary>表的先后照 Legacy 的号，字符从 1 数到 9，再用字母。一格里两种补充口都有的，带表的算数；没有那张表的，当作平常的补充口。</summary>
        [Fact]
        public void Tables_get_letters_in_order()
        {
            string data = Tables(Enumerable.Range(1, 10).Reverse().Select(id => Table(id, 0, Item("60,1", num: id), rounds: 1)).ToArray());
            var cells = Enumerable.Range(1, 10).Select(id => Cell(id - 1, 0, "7,1", "43,1,1," + id)).Append(Cell(10, 0, "43,1,1,44")).ToArray();
            var level = Whole(Text(data, cells));
            Assert.Equal("123456789A", string.Concat(level.Tables.Select(table => table.Letter)));
            Assert.Equal(Enumerable.Range(1, 10), level.Tables.Select(table => table.Items[0].Count));
            Assert.Equal("9:A,10", string.Join(",", ShowEntrances(level).Skip(9)));
        }

        [Fact]
        public void What_can_not_be_refilled_is_dropped()
        {
            string text = Text(Tables(Table(1, 0, Item("1,1", num: 1) + ", " + Item("3,1,1,1", num: 1), rounds: 1)), Cell(0, 0, "43,1,1,1"));
            Assert.EndsWith("去掉了：补充表里", Lost(text, "补充表里的棋子"));
            Assert.EndsWith("都去掉了：补充表里", Lost(text, "传送门"));
            Assert.Empty(Read(text, out _).Tables);
        }

        // ---- 目标 ----

        [Fact]
        public void Goals_count_everything_when_they_can()
        {
            var level = Whole(Text(Goals((1, 9), (8, 15), (18, 6), (4, 2), (24, 0)), Field(2, 2, Cell(0, 0, "2,1", "51,1,5,7"), Cell(1, 0, "14,1"), Cell(0, 1, "53,1", "75,1"), Cell(1, 1, Exit))));
            Assert.Equal(new[] { "crate Cleared 全部", "fruit Cleared 15 Green", "beehive Struck 6", "turtle Exited 2" }, ShowGoals(level));
        }

        /// <summary>还会掉下来的数不出一共有几个，用文件里写的。没有补充口用到的表不算。</summary>
        [Fact]
        public void A_goal_for_something_that_keeps_falling_is_a_number()
        {
            string tables = Tables(Table(1, 0, Item("60,1", num: 5), rounds: 1), Table(2, 0, Item("68,1", num: 5), rounds: 1));
            var level = Whole(Text(Goals((14, 7), (24, 1)) + ", " + tables, Cell(0, 0, "43,1,1,1"), Cell(1, 0, "60,1"), Cell(2, 0, "68,1")));
            Assert.Equal(new[] { "vase Cleared 7", "haystack Cleared 全部" }, ShowGoals(level));
        }

        [Fact]
        public void A_repeated_goal_is_kept_once() => Assert.Equal(new[] { "acorn Cleared 全部" }, ShowGoals(Whole(Text(Goals((19, 3), (19, 5)), Cell(0, 0, "54,1")))));

        /// <summary>Legacy 看到这些棋子就自己加上目标。已经写了的不会加两遍，写的个数也不算。</summary>
        [Fact]
        public void Some_pieces_bring_their_own_goal()
        {
            string[] Of(string data, params string[] cells) => ShowGoals(Whole(Text(data, Field(3, 2, cells))));
            string[] Big(string code) => new[] { Cell(0, 1, code), Cell(1, 1, code + ",3,99"), Cell(0, 0, code + ",3,99"), Cell(1, 0, code + ",3,99") };

            Assert.Equal(new[] { "草地 Watered 全部" }, Of("", Cell(0, 0, "20,1")));
            Assert.Equal(new[] { "草地 Watered 全部" }, Of(Goals((20, 0)), Big("44,3")));
            Assert.Equal(new[] { "ice-sculpture Cleared 全部", "snow-field Cleared 全部" }, Of(Goals((45, 1)), Big("45,5")));
            Assert.Equal(new[] { "turtle Exited 全部" }, Of(Goals((4, 1)), Big("47,5").Append(Cell(2, 0, Exit)).ToArray()));
            Assert.Equal(new[] { "leaves Cleared 全部" }, Of("", Cell(0, 0, "91,2")));
            Assert.Equal(new[] { "hamster-box Cleared 全部" }, Of("", Big("96,4")));
            Assert.Equal(new[] { "monster-book-connection-point Eaten 全部" }, Of("", Cell(0, 0, "41,1,1,1,2,2"), Cell(1, 0, "78,1,1,1,2,2"), Cell(2, 0, "41,1,1,1,2,4")));
        }

        /// <summary>钉子要等盘面上有滚木才加；只在补充表里的也算，没有补充口用到也算。</summary>
        [Fact]
        public void Nails_bring_a_goal_only_with_a_log()
        {
            const string Wants = "\"itemObjectives\": [ { \"building\": 94, \"buildingId\": 1, \"type\": 56, \"amount\": 3 } ]";
            Assert.Empty(ShowGoals(Whole(Text("", Cell(0, 0, "93,2")))));
            var level = Whole(Text(Wants + ", " + Tables(Table(1, 0, Item("93,1", num: 1), rounds: 1)), Cell(0, 0, "94,1,1,1,2,2"), Cell(1, 0, "94,1,1,1,2,2")));
            Assert.Equal(new[] { "rolling-log Cleared 全部" }, ShowGoals(level));
            Assert.Equal(new[] { "1：nail None 3" }, ShowGroups(level));
        }

        // ---- 没有带过来的 ----

        [Fact]
        public void Each_kind_of_loss_is_one_entry_with_its_cells()
        {
            string text = Text("", Field(5, 3, Cell(4, 0, "3,1,1,1"), Cell(0, 2, "3,1,1,2"), Cell(2, 2, "3,1,1,3"), Cell(1, 1, "3,1,1,4"), Cell(0, 0, "30,1", "31,1")));
            Read(text, out var lost);
            Assert.Equal(new[] { "传送门", "绳子", "乌龟出生格" }, lost.Select(part => part.Title));
            Assert.Equal("原来有 2 对，我们还没有传送门，都去掉了：第 1 行第 1、3 格、第 2 行第 2 格、第 3 行第 5 格", lost[0].Detail);
        }

        [Fact]
        public void Pieces_legacy_deleted_itself_say_so()
        {
            string text = Text(Goals((3, 4)), Cell(0, 0, "6,1"), Cell(1, 0, "19,1", "21,1"), Cell(2, 0, "123,1"));
            var level = Read(text, out var lost);
            Assert.Equal(new[] { "色轮", "瓷砖", "隐藏物", "不认得的棋子", "目标" }, lost.Select(part => part.Title));
            Assert.All(lost.Take(3), part => Assert.StartsWith("旧工程自己也删掉了", part.Detail));
            Assert.Equal("原来的编号是 123，去掉了：第 1 行第 3 格", lost[3].Detail);
            Assert.Empty(level.Placements);
            Assert.Empty(level.Goals);
        }

        [Fact]
        public void Coins_become_ordinary_pieces()
        {
            string text = Text(RedGreen + ", { \"type\": \"8\", \"amount\": 10 }", Goals((13, 30), (7, 5)), new[] { Cell(0, 0, "51,1,5,8"), Cell(1, 0, "2,1,5,8"), Cell(2, 0, "106,1") });
            var level = Read(text, out var lost);
            var coins = Assert.Single(lost);
            Assert.Equal("金币", coins.Title);
            Assert.Equal("我们还没有金币；随机的颜色里原来每 50 份有 10 份是金币，现在由别的颜色照比例分；金币颜色的棋子改成了随机颜色：第 1 行第 1、3 格；金币颜色的木箱改成了普通的木箱：第 1 行第 2 格；目标里原来要收集 30 个金币，去掉了", coins.Detail);
            Assert.Equal(new[] { "0,0 fruit", "0,1 crate 开局血量=1", "0,2 fruit" }, Show(level));
            Assert.Equal(new[] { "fruit Cleared 5 Red" }, ShowGoals(level));
            Assert.Equal(Colors.None, level.ColorShares.Left);
        }

        [Fact]
        public void A_value_out_of_range_is_left_as_usual()
        {
            string text = Text("", Cell(0, 0, "69,9903"), Cell(1, 0));
            Assert.Equal("树妖宝箱原来是 9903，我们设不了，照平常的来：第 1 行第 1 格", Lost(text, "开局血量"));
            Assert.Equal(new[] { "0,0 dryad-chest" }, Show(Read(text, out _)));
        }

        /// <summary>一关用得到的都写上，随便从哪里切断都不抛异常。</summary>
        [Fact]
        public void A_cut_off_file_never_throws()
        {
            string text = Text(Goals((1, 9)) + ", " + Tables(Table(1, 1, Item("60,1", weight: 1))), Cell(0, 0, "2,1", "51,1,5,7"), Cell(1, 0, "43,1,1,1"));
            for (int length = 0; length < text.Length; length++)
            {
                var lost = new List<LostPart>();
                Assert.Null(LegacyLevel.Read(text.Substring(0, length), "试", Pieces, lost));
                Assert.False(LegacyLevel.Is(text.Substring(0, length)));
                Assert.Single(lost);
            }
        }
    }
}
