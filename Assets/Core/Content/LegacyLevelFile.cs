using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Match3.Game;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Match3.Content
{
    /// <summary>
    /// Legacy 文件里的一颗：<c>[编号, 血量, 标签, 值, 标签, 值…]</c>。格子已经换成我们的数法，第 0 行在最上面。
    /// 占多格的每一格都有一颗，靠「部位」分。出口、草地、补充口也是这样写的，各有各的编号。
    /// </summary>
    sealed class LegacyPiece
    {
        // 标签，全部的见旧工程的 PieceAttributeKeys.cs
        public const int Group = 1, Facing = 2, Part = 3, Color = 5, GemKind = 6, Inside = 7, ColorList = 10, Axis = 12;
        const int State = 16, Size = 17, InsideAxis = 18;
        // 「部位」的几个值
        public const int Head = 2, Rest = 99;
        const int Closed = 1, Vertical = 2;

        /// <summary>
        /// 旧工程后来把开关、横竖、部位都改成了标签，编号少了几个，存出来的文件两种写法都有。
        /// 我们这里一种棋子一个编号更好认，所以都换回原来的编号。
        /// </summary>
        static readonly Dictionary<(int Code, int Tag, int Value), int> OldCodes = new Dictionary<(int Code, int Tag, int Value), int>
        {
            [(LegacyCode.Beehive, State, Closed)] = LegacyCode.BeehiveClosed,
            [(LegacyCode.Cauldron, State, Closed)] = LegacyCode.CauldronClosed,
            [(LegacyCode.AcornBox, State, Closed)] = LegacyCode.AcornBoxClosed,
            [(LegacyCode.Lantern, State, Closed)] = LegacyCode.LanternOff,
            [(LegacyCode.SnowballMachine, State, Closed)] = LegacyCode.SnowballMachineClosed,
            [(LegacyCode.Rocket, Axis, Vertical)] = LegacyCode.RocketVertical,
            [(LegacyCode.MonsterBook, Part, Rest)] = LegacyCode.ConnectionPoint,
            [(LegacyCode.Harvester, Part, Rest)] = LegacyCode.Wheat,
        };

        /// <summary>「里面装着」原来是另一套编号，从 1 数，都换成棋子的编号。</summary>
        static readonly int[] OldInsides =
        {
            0, LegacyCode.HermitCrab, LegacyCode.Rocket, LegacyCode.RocketVertical, LegacyCode.Bomb, LegacyCode.Rainbow, LegacyCode.Drone,
            LegacyCode.RandomBooster, LegacyCode.Rabbit, LegacyCode.Fox,
        };

        readonly Dictionary<int, int> tags = new Dictionary<int, int>();

        LegacyPiece(int code, int health, int x, int y) { Code = code; Health = health; X = x; Y = y; }

        /// <returns>写坏了就是 null。</returns>
        public static LegacyPiece From(JToken json, int x = -1, int y = -1)
        {
            var numbers = LegacyJson.Rows(json, "serializableCustomDataList").Select(number => LegacyJson.IntOf(number, 0)).ToList();
            if (numbers.Count < 2) return null;
            var piece = new LegacyPiece(numbers[0], numbers[1], x, y);
            for (int i = 2; i + 1 < numbers.Count; i += 2) piece.tags[numbers[i]] = numbers[i + 1];
            piece.Tidy();
            return piece;
        }

        public int Code { get; private set; }
        public int Health { get; }
        /// <summary>补充表里的不在棋盘上，是 −1。</summary>
        public int X { get; }
        public int Y { get; }
        public bool OnBoard => X >= 0;
        /// <summary>没有这个标签就是 0。</summary>
        public int this[int tag] => tags.TryGetValue(tag, out int value) ? value : 0;

        /// <summary>里面装着的那一颗。</summary>
        public LegacyPiece Inner(int code) => new LegacyPiece(code, 1, X, Y);

        void Tidy()
        {
            foreach (var tag in tags) if (OldCodes.TryGetValue((Code, tag.Key, tag.Value), out int old)) { Code = old; break; }
            if (Code == LegacyCode.BirdFeather) { Code = LegacyCode.Gem; tags[GemKind] = 1; }
            if (Code == LegacyCode.StackedGem) { Code = LegacyCode.Gem; tags[GemKind] = this[Size] + 1; }
            if (Code == LegacyCode.Coin) { Code = LegacyCode.Gem; tags[Color] = LegacyColor.Coin; }
            int inside = this[Inside];
            if (inside > 0 && inside < OldInsides.Length) tags[Inside] = OldInsides[inside];
            else if (inside == LegacyCode.Rocket && this[InsideAxis] == Vertical) tags[Inside] = LegacyCode.RocketVertical;
        }
    }

    /// <summary>补充表里的一样。</summary>
    sealed class LegacyTableItem
    {
        public LegacyPiece Piece;
        /// <summary>几颗；「权重」的 −1 是不限。</summary>
        public int Count;
        /// <summary>「权重」占几份，「概率」是百分之几。</summary>
        public int Share;
        public int Fewest, Most;
    }

    sealed class LegacyTable
    {
        public int Id, Rounds;
        public RefillPick Pick;
        public List<LegacyTableItem> Items;
    }

    /// <summary>Legacy 的颜色编号。</summary>
    static class LegacyColor
    {
        public const int Random = 7, Coin = 8;
        static readonly Colors[] Known = { Colors.None, Colors.Red, Colors.Green, Colors.Blue, Colors.Yellow, Colors.Purple, Colors.Pink };

        /// <summary>不是一种具体的颜色就是 None。</summary>
        public static Colors Of(int number) => number > 0 && number < Known.Length ? Known[number] : Colors.None;
    }

    /// <summary>
    /// Legacy 关卡文件里用得到的几项，数字和编号都照原样；棋盘裁到用到的那一块。
    /// 缺的、写坏的当作没有写，不抛异常。
    /// </summary>
    sealed class LegacyFile
    {
        /// <summary>棋盘最多这么宽、这么高，写在外面的 Legacy 自己也不要。</summary>
        const int Side = 11;
        /// <summary>份数、个数再大也只当作这么多，加起来才不会超出整数。</summary>
        const int Plenty = 1000000;

        readonly JToken data;
        readonly ILookup<(int X, int Y, int Code), LegacyPiece> at;

        /// <summary>不是 Legacy 的关卡文件就是 null，<paramref name="problem"/> 说明为什么。</summary>
        public static JObject Parse(string text, out string problem)
        {
            problem = null;
            try
            {
                using (var reader = new JsonTextReader(new StringReader((text ?? "").TrimStart('\uFEFF'))) { DateParseHandling = DateParseHandling.None })
                    if (JToken.ReadFrom(reader) is JObject json && json["data"] is JObject && json["layout"] is JObject layout && layout["fieldInfoList"] is JArray) return json;
                problem = "不是旧工程的关卡文件";
            }
            catch (JsonException e) { problem = "文件写坏了：" + e.Message; }
            return null;
        }

        public LegacyFile(JObject json, LegacyLost lost)
        {
            var cells = LegacyJson.Rows(json["layout"], "fieldInfoList")
                .Select(cell => (X: LegacyJson.Int(LegacyJson.Get(cell, "pos"), "x", -1), Y: LegacyJson.Int(LegacyJson.Get(cell, "pos"), "y", -1), Rows: LegacyJson.Rows(cell, "buildingInfoList").ToList()))
                .Where(cell => cell.X >= 0 && cell.X < Side && cell.Y >= 0 && cell.Y < Side).ToList();
            var used = cells.Where(cell => cell.Rows.Any(row => LegacyPiece.From(row)?.Code == LegacyCode.Field)).ToList();
            if (used.Count == 0) { Exists = new bool[0]; return; }

            int left = used.Min(cell => cell.X), top = used.Max(cell => cell.Y);
            Width = used.Max(cell => cell.X) - left + 1;
            Height = top - used.Min(cell => cell.Y) + 1;
            Exists = new bool[Width * Height];
            foreach (var cell in used) Exists[(top - cell.Y) * Width + cell.X - left] = true;
            if (cells.Except(used).Any(cell => cell.Rows.Count > 0)) lost.Add("棋盘外面的棋子", "有的棋子原来放在没有格子的地方，去掉了");
            Pieces = used.SelectMany(cell => cell.Rows.Select(row => LegacyPiece.From(row, cell.X - left, top - cell.Y))).Where(piece => piece != null && piece.Code != LegacyCode.Field).ToList();
            at = Pieces.ToLookup(piece => (piece.X, piece.Y, piece.Code));

            data = json["data"];
            Moves = LegacyJson.Int(data, "moves", 0);
            if (Moves < 1) { lost.Add("步数", "原来写的是 " + Moves + "，先当作 1 步"); Moves = 1; }

            var gems = Amounts("gems").Where(gem => gem.Amount > 0).ToList();
            Gems = gems.Where(gem => LegacyColor.Of(gem.Type) != Colors.None).Select(gem => (LegacyColor.Of(gem.Type), Math.Min(Plenty, gem.Amount))).ToList();
            long all = gems.Sum(gem => (long)gem.Amount), coins = gems.Where(gem => gem.Type == LegacyColor.Coin).Sum(gem => (long)gem.Amount);
            if (coins > 0) lost.AddCoin("随机的颜色里原来每 " + all + " 份有 " + coins + " 份是金币，现在由别的颜色照比例分");

            Goals = Amounts("objectives");
            GroupGoals = LegacyJson.Rows(data, "itemObjectives").Select(row => (LegacyJson.Int(row, "building"), LegacyJson.Int(row, "buildingId"), LegacyJson.Int(row, "type"), LegacyJson.Int(row, "amount"))).ToList();
            Tables = LegacyJson.Rows(data, "emitterSpawns_V2").Select(TableFrom).ToList();
            Ratios = new LegacyTable { Pick = RefillPick.ByChance, Items = LegacyJson.Rows(data, "spawnRatios_V2").Select(row => ItemFrom(row, RefillPick.ByChance, counts: true, most: 0)).ToList() };
        }

        public int Moves { get; }
        /// <summary>开放的颜色，各占几份，照文件的先后。同一种可能写了两遍。</summary>
        public List<(Colors Color, int Share)> Gems { get; }
        public List<(int Type, int Amount)> Goals { get; }
        /// <summary>给一组写的收集要求：哪种棋子的第几组，收集什么，几个。</summary>
        public List<(int Code, int Group, int Type, int Amount)> GroupGoals { get; }
        public List<LegacyTable> Tables { get; }
        /// <summary>没有用表的补充口合用的一张，里面可能一样都没有。</summary>
        public LegacyTable Ratios { get; }
        public int Width { get; }
        public int Height { get; }
        public bool[] Exists { get; }
        public List<LegacyPiece> Pieces { get; } = new List<LegacyPiece>();

        /// <summary>这一格里这个编号的，没有就是 null。</summary>
        public LegacyPiece At(int x, int y, int code) => at[(x, y, code)].FirstOrDefault();

        /// <summary>给一种棋子单独写的那个数，没有写就是 0。</summary>
        public int ConfigOf(int code) => LegacyJson.Rows(data, "customPieceConfigs").Where(row => LegacyJson.Int(row, "pieceType") == code).Select(row => LegacyJson.Int(row, "configValue")).FirstOrDefault();

        List<(int Type, int Amount)> Amounts(string key) => LegacyJson.Rows(data, key).Select(row => (LegacyJson.Int(row, "type"), LegacyJson.Int(row, "amount"))).ToList();

        static LegacyTable TableFrom(JToken json)
        {
            int type = LegacyJson.Int(json, "type");
            var pick = type == 1 ? RefillPick.ByShare : type == 2 ? RefillPick.ByChance : RefillPick.InOrder;
            bool counts = LegacyJson.Flag(json, "isCheckBoard", false);
            return new LegacyTable { Id = LegacyJson.Int(json, "id", 1), Rounds = LegacyJson.Int(json, "loopTimes"), Pick = pick, Items = LegacyJson.Rows(json, "itemList").Select(row => ItemFrom(row, pick, counts)).ToList() };
        }

        /// <param name="counts">看不看盘面上有几颗。</param>
        /// <param name="most">没有写盘面最多几颗，就是这么多。</param>
        static LegacyTableItem ItemFrom(JToken json, RefillPick pick, bool counts, int most = 99) => new LegacyTableItem
        {
            Piece = LegacyPiece.From(LegacyJson.Get(json, "buildingInfo")),
            Count = pick == RefillPick.ByShare && !LegacyJson.Flag(json, "isLimitNum", true) ? -1 : Math.Min(Plenty, LegacyJson.Int(json, "num")),
            Share = Math.Min(Plenty, LegacyJson.Int(json, pick == RefillPick.ByShare ? "weight" : "probability")),
            Fewest = counts ? Math.Max(0, LegacyJson.Int(json, "minSpawn")) : 0,
            Most = counts ? LegacyJson.Int(json, "maxSpawn", most) : int.MaxValue,
        };
    }

    /// <summary>读 Legacy 的文件：缺了、类型不对，都给一个平常的值。</summary>
    static class LegacyJson
    {
        public static JToken Get(JToken json, string key) => (json as JObject)?[key];

        public static IEnumerable<JToken> Rows(JToken json, string key) => Get(json, key) as JArray ?? Enumerable.Empty<JToken>();

        public static int Int(JToken json, string key, int otherwise = 0) => IntOf(Get(json, key), otherwise);

        /// <summary>有的数字在文件里写成了文字。</summary>
        public static int IntOf(JToken json, int otherwise)
            => json is JValue value && int.TryParse(Convert.ToString(value.Value, CultureInfo.InvariantCulture), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number) ? number : otherwise;

        public static bool Flag(JToken json, string key, bool otherwise) => Get(json, key) is JValue value && value.Value is bool flag ? flag : otherwise;
    }
}
