using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Content
{
    /// <summary>Legacy 的棋子编号，全部的见旧工程的 Building.cs。写在 <see cref="LegacyPieces"/> 对照表里、别处用不到的不列。</summary>
    static class LegacyCode
    {
        public const int Crate = 2, Portal = 3, ColorWheel = 6, Entrance = 7, MushroomBox = 12, Beehive = 14, BeehiveClosed = 15, Tile = 19, Grass = 20, HiddenItem = 21, GemCutter = 22,
            TargetRack = 26, Target = 27, Curtain = 28, Rope = 30, TurtleSpawn = 31, Cauldron = 34, CauldronClosed = 35, Conveyor = 39, MonsterBook = 41, TableEntrance = 43,
            Flowerbed = 44, IceSculpture = 45, MintCart = 46, TurtleNest = 47, Gem = 51, Rainbow = 55, DuckEgg = 56, Rocket = 57, Bomb = 58, Drone = 59, AcornBox = 63, AcornBoxClosed = 64,
            Lantern = 66, LanternOff = 67, DryadChest = 69, RocketVertical = 70, PackagedGummy = 72, Field = 74, BirdSpawn = 75, BirdExit = 76, TurtleExit = 77, ConnectionPoint = 78,
            SnowballMachine = 79, SnowballMachineClosed = 80, SeaMine = 82, Harvester = 83, Wheat = 84, RabbitHole = 85, TrophyRack = 87, Trophy = 88, Shrub = 89, VaseMaker = 90,
            Bonsai = 91, Nail = 93, RollingLog = 94, AnchorLauncher = 95, HamsterBox = 96, ColorChangingGem = 97, RollerBlind = 98, FrogExit = 101, LiquidExplosiveBox = 102,
            BirdFeather = 105, Coin = 106, StackedGem = 107, HermitCrab = 108, Rabbit = 109, Fox = 110, RandomBooster = 111, TestImage = 99999;
    }

    /// <summary>换好的一颗，还没有放到哪一格。</summary>
    sealed class LegacyMade
    {
        readonly LegacyPiece from;
        readonly LegacyLost lost;
        readonly List<Opening> openings = new List<Opening>();

        public LegacyMade(int index, PieceDef def, LegacyPiece from, LegacyLost lost) { Index = index; Def = def; this.from = from; this.lost = lost; }

        /// <summary>在棋子列表里排第几个。</summary>
        public int Index { get; }
        public PieceDef Def { get; }
        public Opening[] Openings => openings.ToArray();
        /// <summary>颜色随机的水果。它和 <see cref="LevelDef.RandomCells"/> 不是一回事：那种格子照「补充」抽，不一定是水果。</summary>
        public bool IsRandomFruit => Def.Id == LegacyPieces.Fruit && openings.Count == 0;

        public bool Has<T>() where T : unmanaged => Def.Components.TryGet(out T _);

        /// <param name="field">「开局颜色」这样的名字，见 <see cref="OpeningAttribute"/>。</param>
        public LegacyMade With(string field, object value)
        {
            var opening = new Opening(GameComponents.All.FindOpening(field), value);
            if (Def.Components.Allows(opening)) openings.Add(opening);
            else lost.Add(field, Def.Name + "原来是 " + FieldCodec.Write(opening.Value, opening.Field.Type, one: true) + "，我们设不了，照平常的来", from);
            return this;
        }

        /// <summary>满的和没有血量的都不用写。</summary>
        public LegacyMade Blood(int health) => health > 0 && Def.Components.TryGet(out Health own) && health != own.Max ? With("开局血量", health) : this;

        /// <summary>里面装上另一颗，装不了的就空着。</summary>
        public LegacyMade Holding(LegacyMade inside)
        {
            var opening = new Opening(GameComponents.All.FindOpening("里面装着"), PieceRef.To(inside.Index), inside.Openings);
            if (Def.Components.Allows(opening)) openings.Add(opening);
            else lost.Add("装在里面的棋子", Def.Name + "里不能装" + inside.Def.Name + "，里面的去掉了", from);
            return this;
        }
    }

    /// <summary>
    /// Legacy 的一颗换成我们的哪一种、单独设哪几项。棋盘上的、补充表里的、装在里面的都来这里换。
    /// 链条和锚头发射器要几格连起来看，在 <see cref="LegacyBoard"/>。
    /// </summary>
    sealed class LegacyPieces
    {
        public const string Fruit = "fruit";

        /// <summary>除了血量什么都不用设的。占多格的只认左上角那一格。</summary>
        static readonly Dictionary<int, string> Plain = new Dictionary<int, string>
        {
            [1] = "cobweb", [4] = "breakable-stone", [5] = "weapon-rack", [10] = "bridge-arch", [11] = "bamboo", [13] = "armor-suit", [LegacyCode.Beehive] = "beehive", [LegacyCode.BeehiveClosed] = "beehive-closed",
            [16] = "leaves", [17] = "statue", [18] = "chess", [29] = "owl-mailbox", [32] = "red-tile", [33] = "perfume-box", [LegacyCode.CauldronClosed] = "cauldron-closed", [36] = "marble", [37] = "gummy-maker",
            [38] = "gummy", [40] = "snow-field", [42] = "ice", [LegacyCode.Flowerbed] = "flowerbed", [LegacyCode.IceSculpture] = "ice-sculpture", [LegacyCode.TurtleNest] = "turtle-nest", [48] = "cage", [49] = "magic-key",
            [50] = "magic-chain", [52] = "bird", [53] = "turtle", [54] = "acorn", [LegacyCode.Rainbow] = "rainbow", [LegacyCode.Bomb] = "bomb", [LegacyCode.Drone] = "drone", [60] = "vase", [61] = "cactus", [62] = "flower-pot",
            [LegacyCode.AcornBox] = "acorn-box", [LegacyCode.AcornBoxClosed] = "acorn-box-closed", [65] = "armored-crab", [LegacyCode.LanternOff] = "lantern", [68] = "haystack", [71] = "cauldron-claw",
            [LegacyCode.SnowballMachineClosed] = "snowball-machine-closed", [86] = "chestnut", [LegacyCode.Bonsai] = "bonsai", [92] = "bat-niche", [LegacyCode.Nail] = "nail", [LegacyCode.HamsterBox] = "hamster-box",
            [99] = "explosive-barrel-set", [100] = "hopping-frog", [103] = "candle-box", [104] = "super-rainbow",
        };

        /// <summary>水果的「宝石种类」，0 是平常的水果。</summary>
        static readonly string[] Gems = { Fruit, "bird-feather", "stacked-small", "stacked-medium", "stacked-big" };

        readonly LegacyFile file;
        readonly IReadOnlyList<PieceDef> pieces;
        readonly LegacyLost lost;
        readonly Dictionary<(int Code, int Id), int> groups = new Dictionary<(int Code, int Id), int>();

        public LegacyPieces(LegacyFile file, IReadOnlyList<PieceDef> pieces, LegacyLost lost) { this.file = file; this.pieces = pieces; this.lost = lost; }

        /// <summary>第几个是这个编号，没有就是 −1。</summary>
        public int Find(string id)
        {
            for (int i = 0; i < pieces.Count; i++) if (pieces[i].Id == id) return i;
            lost.Add("没有的棋子", "工程里没有 " + id + "，去掉了");
            return -1;
        }

        public LegacyMade Make(string id, LegacyPiece old)
        {
            int index = Find(id);
            return index < 0 ? null : new LegacyMade(index, pieces[index], old, lost);
        }

        public Layer LayerOf(int index) => pieces[index].Layer;

        public string NameOf(string id) => pieces.FirstOrDefault(piece => piece.Id == id)?.Name ?? id;

        /// <summary>Legacy 一种棋子各编各的组，我们全盘一起编，从 1 数。</summary>
        public int GroupOf(int code, int id) => groups.TryGetValue((code, id), out int group) ? group : groups[(code, id)] = groups.Count + 1;

        /// <returns>没有要放的就是 null：占多格的其余几格，和我们没有的。</returns>
        public LegacyMade Convert(LegacyPiece old)
        {
            int code = old.Code;
            bool rest = old[LegacyPiece.Part] == LegacyPiece.Rest;
            if (Plain.TryGetValue(code, out string id)) return rest ? null : Make(id, old)?.Blood(code == LegacyCode.LanternOff ? 0 : old.Health);
            LegacyMade Grouped(string kind, int owner) => Make(kind, old)?.With("组号", GroupOf(owner, old[LegacyPiece.Group]));
            switch (code)
            {
                case LegacyCode.Gem: return Gem(old);
                case LegacyCode.Crate: return Crate(old);
                case LegacyCode.Rocket: return Make("rocket", old)?.With("开局方向", Axes.Horizontal);
                case LegacyCode.RocketVertical: return Make("rocket", old)?.With("开局方向", Axes.Vertical);
                case LegacyCode.Lantern: return Make("lantern", old)?.Blood(1);   // 灭了的才是满血
                case LegacyCode.Cauldron: return Make("cauldron", old)?.Blood(old.Health - 1);   // Legacy 的最后一点血是关上以后的
                case LegacyCode.MushroomBox: return rest ? null : ColorBox("mushroom-box", 1, old);
                case LegacyCode.LiquidExplosiveBox: return rest ? null : ColorBox("liquid-explosive-box", 2, old);
                case LegacyCode.PackagedGummy: return rest ? null : Make(old[LegacyPiece.Axis] == (int)Axes.Vertical ? "packaged-gummy-vertical" : "packaged-gummy-horizontal", old)?.Blood(old.Health);

                case LegacyCode.TargetRack: return Grouped("target-rack", code);
                case LegacyCode.TrophyRack: return Facing(Grouped("trophy-rack", code), old);
                case LegacyCode.Target: return OnRack("target", LegacyCode.TargetRack, old);
                case LegacyCode.Trophy: return OnRack("trophy", LegacyCode.TrophyRack, old);
                case LegacyCode.Curtain: return Grouped("curtain", code);
                case LegacyCode.RollerBlind: return Grouped("roller-blind", code);
                case LegacyCode.Conveyor: return Facing(Grouped("conveyor", code), old);
                case LegacyCode.RollingLog: return Facing(Grouped("rolling-log", code), old);
                case LegacyCode.MonsterBook: return Grouped("monster-book", code);
                case LegacyCode.ConnectionPoint: return Grouped("monster-book-connection-point", LegacyCode.MonsterBook);
                case LegacyCode.SeaMine: return Grouped("sea-mine", code)?.Blood(old.Health);
                case LegacyCode.ColorChangingGem: return Colored(Grouped("color-changing-gem", code), old);
                case LegacyCode.SnowballMachine: return SnowballMachine(old);

                case LegacyCode.DuckEgg: return Hiding(Make("duck-egg", old)?.Blood(old.Health), LegacyCode.HermitCrab, old);
                case LegacyCode.Shrub: return Hiding(Make("shrub", old)?.Blood(old.Health), LegacyCode.Fox, old);
                case LegacyCode.RabbitHole:
                    var hole = Hiding(Make("rabbit-hole", old), LegacyCode.Rabbit, old);
                    int again = file.ConfigOf(code);
                    return again > 0 ? hole?.With("每回合藏几颗", again) : hole;
                case LegacyCode.DryadChest: return DryadChest(old);

                case LegacyCode.Portal:
                    int pairs = file.Pieces.Where(piece => piece.Code == code).Select(piece => (piece[LegacyPiece.Group] + 1) / 2).Distinct().Count();   // 1 通到 2，3 通到 4
                    lost.Add("传送门", "原来有 " + pairs + " 对，我们还没有传送门，都去掉了", old);
                    return null;
                case LegacyCode.Rope: lost.Add("绳子", "原来这几格的边上拉着绳子，隔着它换不动也掉不过去。我们还没有绳子，都去掉了", old); return null;
                case LegacyCode.TurtleSpawn: lost.Add("乌龟出生格", "我们还没有乌龟出生格，都去掉了。旧工程现在的规则也没有用到它", old); return null;
                case LegacyCode.ColorWheel: lost.Add("色轮", Deleted, old); return null;
                case LegacyCode.Tile: lost.Add("瓷砖", Deleted, old); return null;
                case LegacyCode.HiddenItem: lost.Add("隐藏物", Deleted, old); return null;
                case LegacyCode.TestImage: lost.Add("测试图片", "只是试画面用的，去掉了", old); return null;
                default: lost.Add("不认得的棋子", "原来的编号是 " + code + "，去掉了", old); return null;
            }
        }

        const string Deleted = "旧工程自己也删掉了这种棋子，原来放着的都去掉了";

        LegacyMade Gem(LegacyPiece old)
        {
            int kind = old[LegacyPiece.GemKind];
            if (old[LegacyPiece.Color] == LegacyColor.Coin) lost.AddCoin("金币颜色的棋子改成了随机颜色", old);
            return Colored(Make(kind > 0 && kind < Gems.Length ? Gems[kind] : Fruit, old), old);
        }

        LegacyMade Crate(LegacyPiece old)
        {
            int color = old[LegacyPiece.Color];
            if (color == LegacyColor.Coin) lost.AddCoin("金币颜色的木箱改成了普通的木箱", old);
            return Colored(Make(color > 0 && color <= LegacyColor.Random ? "colored-crate" : "crate", old), old)?.Blood(old.Health);
        }

        /// <summary>没有指定颜色的就是随机的，不用写。</summary>
        static LegacyMade Colored(LegacyMade made, LegacyPiece old)
        {
            var color = LegacyColor.Of(old[LegacyPiece.Color]);
            return color == Colors.None ? made : made?.With("开局颜色", color);
        }

        public static LegacyMade Facing(LegacyMade made, LegacyPiece old)
        {
            var facing = FacingOf(old);
            return facing == Directions.None ? made : made?.With("开局朝向", facing);
        }

        public static Directions FacingOf(LegacyPiece old)
        {
            switch (old[LegacyPiece.Facing])
            {
                case 1: return Directions.Up;
                case 2: return Directions.Right;
                case 3: return Directions.Down;
                case 4: return Directions.Left;
                default: return Directions.None;
            }
        }

        /// <summary>箭靶、奖杯自己没有写是哪一组，看同一格的架子。</summary>
        LegacyMade OnRack(string id, int rackCode, LegacyPiece old)
        {
            var made = Make(id, old)?.Blood(old.Health);
            var rack = old.OnBoard ? file.At(old.X, old.Y, rackCode) : null;
            return rack == null ? made : made?.With("组号", GroupOf(rackCode, rack[LegacyPiece.Group]));
        }

        /// <summary>里面有没有要拿出来的 <paramref name="wanted"/>。</summary>
        LegacyMade Hiding(LegacyMade made, int wanted, LegacyPiece old)
        {
            int inside = old[LegacyPiece.Inside];
            if (made == null || inside == 0) return made;
            if (inside == wanted) return made.With("里面有东西", YesNo.Yes);
            lost.Add("藏着的东西", made.Def.Name + "里原来藏着编号 " + inside + " 的，我们只能藏它自己的那一种，去掉了", old);
            return made;
        }

        LegacyMade DryadChest(LegacyPiece old)
        {
            var chest = Make("dryad-chest", old)?.Blood(old.Health);
            int inside = old[LegacyPiece.Inside];
            var held = inside == 0 || inside == LegacyCode.RandomBooster ? null : Convert(old.Inner(inside));   // 没有写的就是随机的
            return held == null ? chest : chest?.Holding(held);
        }

        LegacyMade SnowballMachine(LegacyPiece old)
        {
            var machine = Make("snowball-machine", old)?.With("组号", GroupOf(old.Code, 0));   // 全盘的雪球机合用一个总数
            int total = file.ConfigOf(old.Code);
            if (total > 0) machine?.With("一共能放几个", total);
            else lost.Add("雪球机", "原来没有写一共放几个，现在不限", old);
            return machine?.Blood(old.Health - 1);   // 和坩埚一样，最后一点血是关上以后的
        }

        /// <summary>要用指定颜色打的箱子。没有写哪几种的，Legacy 开局时从份数最多的颜色拿起，每种 <paramref name="each"/> 次，装满为止。</summary>
        LegacyMade ColorBox(string id, int each, LegacyPiece old)
        {
            var box = Make(id, old);
            if (box == null || !box.Def.Components.TryGet(out Health health)) return box;
            var colors = new List<Colors>();
            for (uint list = (uint)old[LegacyPiece.ColorList]; list != 0; list >>= 4) colors.Add(LegacyColor.Of((int)(list & 15)));   // 四位一种
            if (colors.Count == 0) colors = file.Gems.OrderByDescending(gem => gem.Share).SelectMany(gem => Enumerable.Repeat(gem.Color, each)).ToList();
            var counts = new ColorCounts();
            foreach (var color in colors.Where(color => color != Colors.None).Take(health.Max)) counts[color]++;
            return counts.Total == 0 ? box : box.With("颜色次数", counts).Blood((int)counts.Total);
        }
    }
}
