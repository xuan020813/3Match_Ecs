using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Content
{
    /// <summary>把 Legacy 的棋子放上我们的棋盘：几格连成一条的先连好，再理清同一格里叠着的，哪颗装在哪颗里面，哪颗放不下。</summary>
    sealed class LegacyBoard
    {
        /// <summary>要放的一颗，格子是左上角那一格。</summary>
        sealed class Put
        {
            public LegacyMade Made;
            public LegacyPiece From;
            public int X, Y;
            public (int Width, int Height) Size => Made.Def.SizeFacing(GroupChecks.FacingOf(Made.Openings));
        }

        /// <summary>头朝着哪边，身子就往哪边一节一节接过去的。</summary>
        static readonly Dictionary<int, string> Chains = new Dictionary<int, string>
        {
            [LegacyCode.GemCutter] = "gem-cutter", [LegacyCode.MintCart] = "mint-cart", [LegacyCode.VaseMaker] = "vase-maker",
        };

        readonly LegacyFile file;
        readonly LegacyPieces made;
        readonly LegacyLost lost;
        readonly List<Put> puts = new List<Put>();

        public LegacyBoard(LegacyFile file, LegacyPieces made, LegacyLost lost) { this.file = file; this.made = made; this.lost = lost; }

        public void Fill(LevelDef level)
        {
            var exits = new SortedSet<int>();
            var births = new SortedSet<int>();
            var waters = new SortedSet<int>();
            foreach (var old in file.Pieces)
                switch (old.Code)
                {
                    case LegacyCode.BirdExit: case LegacyCode.TurtleExit: case LegacyCode.FrogExit: exits.Add(CellOf(old.X, old.Y)); break;
                    case LegacyCode.BirdSpawn: births.Add(CellOf(old.X, old.Y)); break;
                    case LegacyCode.Grass: waters.Add(CellOf(old.X, old.Y)); break;
                    case LegacyCode.AnchorLauncher: AddAnchorLauncher(old); break;
                    case LegacyCode.Entrance: case LegacyCode.TableEntrance: break;   // 见 LegacyRefill
                    case LegacyCode.GemCutter: case LegacyCode.MintCart: case LegacyCode.VaseMaker: case LegacyCode.Harvester: case LegacyCode.Wheat: break;   // 下面连起来放
                    default: Add(made.Convert(old), old, old.X, old.Y); break;
                }
            foreach (int code in Chains.Keys) AddChains(code);
            AddHarvesters();
            Hold();

            var random = new List<int>();
            var placements = new List<Placement>();
            var taken = new Dictionary<Layer, Put[]>();
            foreach (var layer in puts.GroupBy(put => put.Made.Def.Layer))
            {
                taken[layer.Key] = new Put[level.Exists.Length];
                foreach (var put in layer.OrderBy(GivesWay))
                {
                    if (!Take(put, taken[layer.Key])) continue;
                    if (put.Made.IsRandomFruit) random.Add(CellOf(put.X, put.Y));
                    else placements.Add(new Placement(put.Made.Index, CellOf(put.X, put.Y), put.Made.Openings));
                }
            }
            if (taken.TryGetValue(Layer.Ground, out var ground))
                foreach (var old in file.Pieces.Where(old => old.Code == LegacyCode.Grass && ground[CellOf(old.X, old.Y)] != null))
                {
                    waters.Remove(CellOf(old.X, old.Y));
                    lost.Add("叠在一起的棋子", "草地和" + ground[CellOf(old.X, old.Y)].Made.Def.Name + "叠在一格，我们只能留一样，去掉了草地", old);
                }
            level.Placements = placements.OrderBy(p => made.LayerOf(p.Piece)).ThenBy(p => p.Cell).ToList();   // 和读取器读出来的先后一样
            level.RandomCells = random.OrderBy(cell => cell).ToList();
            level.ExitCells = exits.ToList();
            level.BirthCells = births.ToList();
            level.WaterCells = waters.ToList();
        }

        int CellOf(int x, int y) => y * file.Width + x;

        void Add(LegacyMade piece, LegacyPiece from, int x, int y)
        {
            if (piece != null) puts.Add(new Put { Made = piece, From = from, X = x, Y = y });
        }

        static (int X, int Y) StepOf(Directions facing)
            => facing == Directions.Up ? (0, -1) : facing == Directions.Right ? (1, 0) : facing == Directions.Down ? (0, 1) : facing == Directions.Left ? (-1, 0) : (0, 0);

        /// <summary>两格各写了一颗，我们只写左上角那一格。</summary>
        void AddAnchorLauncher(LegacyPiece old)
        {
            if (old[LegacyPiece.Part] != LegacyPiece.Head) return;
            var (x, y) = StepOf(LegacyPieces.FacingOf(old));
            // 身子在头的前面还是后面，两种都有
            var rest = new[] { file.At(old.X + x, old.Y + y, old.Code), file.At(old.X - x, old.Y - y, old.Code) }
                .FirstOrDefault(one => one != null && one != old && one[LegacyPiece.Part] != LegacyPiece.Head && one[LegacyPiece.Group] == old[LegacyPiece.Group]) ?? old;
            Add(LegacyPieces.Facing(Link("anchor-launcher", old, made.GroupOf(old.Code, old[LegacyPiece.Group])), old), old, Math.Min(old.X, rest.X), Math.Min(old.Y, rest.Y));
        }

        /// <summary>编在一组里的一节。</summary>
        LegacyMade Link(string id, LegacyPiece old, int group) => made.Make(id, old)?.With("组号", group);

        void AddChains(int code)
        {
            var all = file.Pieces.Where(old => old.Code == code).ToList();
            var linked = new HashSet<LegacyPiece>();
            foreach (var head in all.Where(old => old[LegacyPiece.Part] == LegacyPiece.Head))
            {
                int group = made.GroupOf(code, linked.Count);
                var (x, y) = StepOf(LegacyPieces.FacingOf(head));
                for (var link = head; link != null && linked.Add(link);)
                {
                    Add(LegacyPieces.Facing(Link(Chains[code], link, group), link), link, link.X, link.Y);
                    link = file.At(link.X + x, link.Y + y, code);
                    // 接到下一个头为止，同一排可以前后放两条
                    if (link != null && (link[LegacyPiece.Part] == LegacyPiece.Head || link[LegacyPiece.Facing] != head[LegacyPiece.Facing])) link = null;
                }
            }
            foreach (var alone in all.Where(old => !linked.Contains(old))) lost.Add("断开的棋子", made.NameOf(Chains[code]) + "有几节接不到头，去掉了", alone);
        }

        /// <summary>麦子跟着收割机，每一格自己写着下一格在哪边。</summary>
        void AddHarvesters()
        {
            var linked = new HashSet<LegacyPiece>();
            foreach (var harvester in file.Pieces.Where(old => old.Code == LegacyCode.Harvester))
            {
                int group = made.GroupOf(LegacyCode.Harvester, linked.Count);
                for (var link = harvester; link != null && linked.Add(link);)
                {
                    Add(Link(link == harvester ? "harvester" : "wheat", link, group), link, link.X, link.Y);
                    var (x, y) = StepOf(LegacyPieces.FacingOf(link));
                    link = file.At(link.X + x, link.Y + y, LegacyCode.Wheat);
                }
            }
            foreach (var alone in file.Pieces.Where(old => old.Code == LegacyCode.Wheat && !linked.Contains(old))) lost.Add("断开的棋子", made.NameOf("wheat") + "有几格接不到收割机，去掉了", alone);
        }

        /// <summary>木箱、笼子这些不会掉的容器，和同一格里的另一颗在 Legacy 里是叠着放的，我们写成装在里面。</summary>
        void Hold()
        {
            foreach (var holder in puts.Where(put => put.Made.Has<Container>() && !put.Made.Has<Fallable>()).ToList())
            {
                var inside = puts.Where(put => put != holder && put.X == holder.X && put.Y == holder.Y && put.Made.Def.Layer == holder.Made.Def.Layer).OrderBy(put => put.Made.IsRandomFruit).FirstOrDefault();
                if (inside == null || !puts.Contains(holder)) continue;
                holder.Made.Holding(inside.Made);
                puts.Remove(inside);
            }
        }

        /// <summary>
        /// 同一层叠在一格的只能留一样，这些让给别的：会掉的棋子；箭靶和奖杯外面的幕布，没有了箭靶，架子就永远消不掉；架子底下的地面。
        /// </summary>
        static bool GivesWay(Put put)
        {
            switch (put.Made.Def.Layer)
            {
                case Layer.Main: return put.Made.Has<Fallable>();
                case Layer.Cover: return put.From.Code == LegacyCode.Curtain;
                default: return !put.Made.Has<PieceGroup>();
            }
        }

        bool Take(Put put, Put[] taken)
        {
            var (width, height) = put.Size;
            string name = put.Made.Def.Name;
            if (put.X + width > file.Width || put.Y + height > file.Height) { lost.Add("放不下的棋子", name + "有一部分在棋盘外面，去掉了", put.From); return false; }
            var cells = Enumerable.Range(0, width * height).Select(i => CellOf(put.X + i % width, put.Y + i / width)).ToList();
            if (cells.Any(cell => !file.Exists[cell])) { lost.Add("放不下的棋子", name + "有一部分在没有格子的地方，去掉了", put.From); return false; }
            var other = cells.Select(cell => taken[cell]).FirstOrDefault(one => one != null);
            if (other != null) { lost.Add("叠在一起的棋子", other.Made.Def.Name + "和" + name + "叠在一格，我们只能留一样，去掉了" + name, put.From); return false; }
            foreach (int cell in cells) taken[cell] = put;
            return true;
        }
    }
}
