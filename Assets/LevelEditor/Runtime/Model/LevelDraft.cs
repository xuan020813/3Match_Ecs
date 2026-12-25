using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.LevelEditor
{
    /// <summary>一格开局时是什么。上面摆着棋子的算 Empty。</summary>
    enum Ground { Hole, Empty, Random }

    /// <summary>摆好的一个棋子。</summary>
    sealed class Placed
    {
        public PieceDef Piece;
        /// <summary>左上角那一格。</summary>
        public Vector2Int At;
        /// <summary>单独设过的几项，没有的就照默认。</summary>
        public List<Opening> Settings = new List<Opening>();

        public RectInt Area => LevelDraft.AreaOf(Piece, At, Settings);
        public Placed Clone() => new Placed { Piece = Piece, At = At, Settings = Settings.ToList() };
    }

    /// <summary>「补充」里的一种。</summary>
    struct Spawn
    {
        public PieceDef Piece;
        public int Weight;
    }

    /// <summary>
    /// 正在编辑的关卡。这里只管摆放的规矩：同一层不重叠，占多格的不出界。能不能玩，写成文件再读一遍才知道，见 <see cref="LevelFiles.Check"/>。
    /// 编号不在这里，由 <see cref="LevelSession"/> 记着：不然「另存为」以后再撤销，编号会变回原来的，存盘就盖掉了原来那一关。
    /// </summary>
    sealed partial class LevelDraft
    {
        /// <summary>画面上最多放得下几列、几行。</summary>
        public const int MostWidth = 11, MostHeight = 9;

        /// <summary>全部颜色，照名字的先后。</summary>
        public static readonly IReadOnlyList<(string Name, int Value)> AllColors = Labels.Of(typeof(Colors));

        readonly IReadOnlyList<PieceDef> all;
        readonly List<Placed> pieces = new List<Placed>();
        readonly HashSet<Vector2Int>[] marks = CellMarks.Tinted.Select(_ => new HashSet<Vector2Int>()).ToArray();   // 照 CellMark 排，补充口另外记
        Ground[] ground = new Ground[0];

        /// <param name="all">全部棋子，和关卡文件里说的一样。</param>
        public LevelDraft(IReadOnlyList<PieceDef> all) { this.all = all; }

        public string Name = "";
        public int Moves = 30;
        public Colors Colors = AllColors.Aggregate(Colors.None, (sum, color) => sum | (Colors)color.Value);
        public List<Spawn> Spawns = new List<Spawn>();
        /// <summary>关卡目标，先后就是显示的先后。棋子写的是在全部棋子里排第几个。</summary>
        public List<Goal> Goals = new List<Goal>();
        public int Width { get; private set; }
        public int Height { get; private set; }
        public IReadOnlyList<Placed> Pieces => pieces;

        public LevelDraft Clone()
        {
            var copy = new LevelDraft(all) { Name = Name, Moves = Moves, Colors = Colors, Spawns = Spawns.ToList(), Width = Width, Height = Height, ground = (Ground[])ground.Clone(), Goals = Goals.ToList(), groups = groups.ToList(),
                ColorShares = ColorShares, Entrances = Entrances == null ? null : new Dictionary<Vector2Int, int>(Entrances), Tables = Tables.ToList() };
            copy.pieces.AddRange(pieces.Select(one => one.Clone()));
            foreach (var mark in CellMarks.Tinted) copy.marks[(int)mark].UnionWith(marks[(int)mark]);
            return copy;
        }

        // ---- 看 ----

        /// <summary>左上角在 <paramref name="at"/> 时占哪几格，朝左、朝右的横过来。</summary>
        /// <param name="piece">null 是开局随机放一个「补充」里的，占一格。</param>
        /// <param name="settings">单独设过的几项，朝哪边在里面；没有就是 null。</param>
        public static RectInt AreaOf(PieceDef piece, Vector2Int at, IEnumerable<Opening> settings)
        {
            var (width, height) = piece == null ? (1, 1) : piece.SizeFacing(PieceSettings.FacingOf(piece, settings ?? Array.Empty<Opening>()));
            return new RectInt(at.x, at.y, width, height);
        }

        public bool Inside(Vector2Int at) => at.x >= 0 && at.y >= 0 && at.x < Width && at.y < Height;
        public Ground GroundAt(Vector2Int at) => ground[at.y * Width + at.x];
        public IEnumerable<Vector2Int> Cells(Ground which)
            => Enumerable.Range(0, ground.Length).Where(cell => ground[cell] == which).Select(cell => new Vector2Int(cell % Width, cell / Width));

        /// <summary>没有自己指定补充口时，补充口是空的。</summary>
        public IEnumerable<Vector2Int> Cells(CellMark which) => which != CellMark.Entrance ? marks[(int)which] : Entrances == null ? Enumerable.Empty<Vector2Int>() : Entrances.Keys;
        public bool Has(CellMark mark, Vector2Int at) => mark != CellMark.Entrance ? marks[(int)mark].Contains(at) : Entrances != null && Entrances.ContainsKey(at);

        /// <summary>这一格上面的棋子，从最上层往下排。</summary>
        public List<Placed> At(Vector2Int at) => pieces.Where(one => one.Area.Contains(at)).OrderByDescending(one => one.Piece.Layer).ToList();

        /// <summary>要把它摆在这里，会换掉哪几个。</summary>
        /// <param name="piece">null 是开局随机放一个「补充」里的。</param>
        public List<Placed> Under(PieceDef piece, Vector2Int at, IEnumerable<Opening> settings = null)
        {
            var area = AreaOf(piece, at, settings);
            var layer = piece == null ? Layer.Main : piece.Layer;
            return pieces.Where(one => one.Piece.Layer == layer && one.Area.Overlaps(area)).ToList();
        }

        /// <summary>为什么摆不下；摆得下就是 null。</summary>
        public string WhyNot(PieceDef piece, Vector2Int at, IEnumerable<Opening> settings = null)
        {
            var area = AreaOf(piece, at, settings);
            string why = WhyNotOn(piece, area);
            if (why != null) return why;
            var half = Under(piece, at, settings).Find(one => !Covers(area, one.Area));
            return half == null ? null : "只盖住了" + half.Piece.Name + "的一部分";
        }

        /// <summary>这几格本身为什么放不了它，不管上面有没有别的棋子。</summary>
        string WhyNotOn(PieceDef piece, RectInt area)
        {
            foreach (var cell in area.allPositionsWithin)
            {
                if (!Inside(cell)) return "出了棋盘";
                if (GroundAt(cell) == Ground.Hole) return "下面有洞";
                if (piece?.Layer == Layer.Ground && Has(CellMark.Water, cell)) return "有水的格子铺不了地面";
            }
            return null;
        }

        /// <summary>为什么不能标在这里，能标就是 null。水和地面层的棋子只能留一样，读关卡时也会查。</summary>
        public string WhyNot(CellMark mark, Vector2Int at)
        {
            if (!Inside(at)) return "出了棋盘";
            if (GroundAt(at) == Ground.Hole) return "这里是洞";
            var under = mark == CellMark.Water ? At(at).Find(one => one.Piece.Layer == Layer.Ground) : null;
            return under == null ? null : "地面上铺着" + under.Piece.Name;
        }

        static bool Covers(RectInt big, RectInt small) => small.xMin >= big.xMin && small.yMin >= big.yMin && small.xMax <= big.xMax && small.yMax <= big.yMax;

        // ---- 改 ----

        /// <summary>摆一个，它正好盖得住的同层棋子换掉。放不下就不动，返回 false。</summary>
        /// <param name="piece">null 是开局随机放一个「补充」里的。</param>
        public bool Put(PieceDef piece, Vector2Int at, IEnumerable<Opening> settings = null)
        {
            if (WhyNot(piece, at, settings) != null) return false;
            foreach (var one in Under(piece, at, settings)) pieces.Remove(one);
            if (piece == null) Set(at, Ground.Random);
            else
            {
                var made = new Placed { Piece = piece, At = at };
                if (settings != null) made.Settings.AddRange(settings);
                pieces.Add(made);
                Agree(made, null);
                Clear(made);
            }
            return true;
        }

        /// <summary>它占着的格子不再随机放。</summary>
        void Clear(Placed one)
        {
            if (one.Piece.Layer == Layer.Main) foreach (var cell in one.Area.allPositionsWithin) Set(cell, Ground.Empty);
        }

        public void Remove(Placed one) => pieces.Remove(one);

        /// <param name="table">补充口用第几张补充表，别的标记不看。</param>
        public void Mark(CellMark mark, Vector2Int at, int table = Entrance.NoTable)
        {
            if (mark != CellMark.Entrance) { marks[(int)mark].Add(at); return; }
            ChooseEntrances();
            Entrances[at] = table;
        }

        /// <summary>这一格的标记全去掉。</summary>
        public void Unmark(Vector2Int at)
        {
            foreach (var cells in marks) cells.Remove(at);
            Entrances?.Remove(at);
        }

        /// <summary>这一格不再随机放。</summary>
        public void Unrandom(Vector2Int at) { if (GroundAt(at) == Ground.Random) Set(at, Ground.Empty); }

        /// <summary>挖成没有格子的地方，上面的都去掉，占多格的碰到一格就整个去掉；或者填回来。</summary>
        public void SetHole(Vector2Int at, bool hole)
        {
            if (hole == (GroundAt(at) == Ground.Hole)) return;
            if (hole)
            {
                foreach (var one in At(at)) pieces.Remove(one);
                Unmark(at);
            }
            Set(at, hole ? Ground.Hole : Ground.Empty);
        }

        void Set(Vector2Int at, Ground what) => ground[at.y * Width + at.x] = what;

        /// <summary>左上角不动。多出来的格子是 <paramref name="added"/>，放不下的棋子去掉。</summary>
        public void Resize(int width, int height, Ground added = Ground.Random)
        {
            width = Mathf.Clamp(width, 1, MostWidth);
            height = Mathf.Clamp(height, 1, MostHeight);
            var next = new Ground[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++) next[y * width + x] = Inside(new Vector2Int(x, y)) ? GroundAt(new Vector2Int(x, y)) : added;
            ground = next;
            Width = width;
            Height = height;
            foreach (var cells in marks) cells.RemoveWhere(at => !Inside(at));
            if (Entrances != null) foreach (var at in Entrances.Keys.Where(at => !Inside(at)).ToList()) Entrances.Remove(at);   // 去光了也不是 null：那样又成了每一列都补
            var board = new RectInt(0, 0, width, height);
            foreach (var one in pieces.Where(one => !Covers(board, one.Area)).ToList())
            {
                pieces.Remove(one);
                if (one.Piece.Layer != Layer.Main) continue;
                foreach (var cell in one.Area.allPositionsWithin) if (board.Contains(cell)) Set(cell, added);
            }
        }

        // ---- 和核心的关卡互相转换 ----

        public void Load(LevelDef level)
        {
            Name = level.Name;
            Moves = level.Moves;
            Colors = level.Colors;
            Width = level.Width;
            Height = level.Height;
            ground = level.Exists.Select(exists => exists ? Ground.Empty : Ground.Hole).ToArray();
            foreach (int cell in level.RandomCells) ground[cell] = Ground.Random;
            pieces.Clear();
            pieces.AddRange(level.Placements.Select(one => new Placed
            {
                Piece = all[one.Piece],
                At = new Vector2Int(one.Cell % Width, one.Cell / Width),
                Settings = one.Openings.ToList(),
            }));
            Spawns = level.Spawns.Select(spawn => new Spawn { Piece = all[spawn.Piece], Weight = spawn.Weight }).ToList();
            foreach (var (mark, cells) in new[] { (CellMark.Exit, level.ExitCells), (CellMark.Birth, level.BirthCells), (CellMark.Water, level.WaterCells) })
            {
                marks[(int)mark].Clear();
                marks[(int)mark].UnionWith(cells.Select(cell => new Vector2Int(cell % Width, cell / Width)));
            }
            ColorShares = level.ColorShares;
            Entrances = level.Entrances?.ToDictionary(one => new Vector2Int(one.Cell % Width, one.Cell / Width), one => one.Table);
            Tables = level.Tables.ToList();
            Goals = level.Goals.ToList();
            groups = level.Groups.ToList();
            Tidy();
        }

        public LevelDef ToDef() => new LevelDef
        {
            Name = Name,
            Width = Width,
            Height = Height,
            Moves = Moves,
            Colors = Colors,
            Exists = ground.Select(one => one != Ground.Hole).ToArray(),
            RandomCells = Cells(Ground.Random).Select(IndexOf).ToArray(),
            Placements = pieces.OrderBy(one => one.Piece.Layer).ThenBy(one => IndexOf(one.At)).Select(one => new Placement(IndexOf(one.Piece), IndexOf(one.At), one.Settings.ToArray())).ToArray(),
            Spawns = Spawns.Select(spawn => new SpawnWeight(IndexOf(spawn.Piece), spawn.Weight)).OrderBy(spawn => spawn.Piece).ToArray(),
            ExitCells = CellsOf(CellMark.Exit),
            BirthCells = CellsOf(CellMark.Birth),
            WaterCells = CellsOf(CellMark.Water),
            ColorShares = ColorShares,
            Entrances = Entrances?.Select(one => new Entrance(IndexOf(one.Key), one.Value)).OrderBy(one => one.Cell).ToArray(),
            Tables = Tables.ToArray(),
            Goals = Goals.ToArray(),
            Groups = groups.ToArray(),
        };

        int[] CellsOf(CellMark mark) => Cells(mark).Select(IndexOf).OrderBy(cell => cell).ToArray();

        int IndexOf(Vector2Int at) => at.y * Width + at.x;

        int IndexOf(PieceDef piece)
        {
            for (int i = 0; i < all.Count; i++) if (all[i] == piece) return i;
            throw new ArgumentException("不是这份内容里的棋子：" + piece.Id);
        }
    }
}
