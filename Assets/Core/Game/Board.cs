using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 棋盘的格子：哪些格子存在，从哪几格补充，有没有水，每一格每一层是谁。格子编号是 行 × 宽 + 列，第 0 行在最上面。
    /// </summary>
    public sealed class Board
    {
        public const int LayerCount = 3;

        readonly bool[] exists;
        readonly bool[] entrances;
        readonly bool[] water;
        readonly Entity[] units;   // 第几层 × 格数 + 格，最下面的地面层是第 0 层

        internal Board(LevelDef level)
        {
            Width = level.Width;
            Height = level.Height;
            CellCount = Width * Height;
            exists = (bool[])level.Exists.Clone();
            entrances = EntrancesOf(level);
            water = new bool[CellCount];
            foreach (int cell in level.WaterCells) AddWater(cell);
            units = new Entity[CellCount * LayerCount];
        }

        public int Width { get; }
        public int Height { get; }
        public int CellCount { get; }

        public int Cell(int x, int y) => y * Width + x;
        public int X(int cell) => cell % Width;
        public int Y(int cell) => cell / Width;
        public bool Inside(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;
        public bool Exists(int cell) => cell >= 0 && cell < CellCount && exists[cell];

        /// <summary>
        /// 这一格是补充口：空了就从正上方补一颗进来。它把这一列在自己上面断开，上面的掉不进来。没有「补充」的关卡一格也没有。
        /// </summary>
        public bool IsEntrance(int cell) => entrances[cell];

        /// <summary>关卡没有写，就是每一列最上面那一格。</summary>
        bool[] EntrancesOf(LevelDef level)
        {
            var marks = new bool[CellCount];
            if (level.Spawns.Count == 0) return marks;
            foreach (var entrance in level.Entrances ?? Array.Empty<Entrance>()) marks[entrance.Cell] = true;
            for (int x = 0; level.Entrances == null && x < Width; x++)
            {
                int top = x;
                while (top < CellCount && !exists[top]) top += Width;
                if (top < CellCount) marks[top] = true;
            }
            return marks;
        }

        /// <summary>有几格有水。只会变多，不会变少。一格都没有的关卡，凡是和水有关的都不用算。</summary>
        public int WaterCount { get; private set; }

        /// <summary>这一格有没有水。它是格子自己的，上面的棋子来来去去都不影响；怎么铺上的见 <see cref="WaterSystem"/>。</summary>
        public bool HasWater(int cell) => water[cell];

        internal void AddWater(int cell)
        {
            if (water[cell]) return;
            water[cell] = true;
            WaterCount++;
        }

        public Entity At(Layer layer, int cell) => units[StartOf(layer) + cell];

        /// <summary>这一格最上层的棋子，不算地面。挨打、交换、点击都看它。能不能落进来另外算，见 <see cref="FallSystem"/>。</summary>
        public Entity Top(int cell)
        {
            var cover = At(Layer.Cover, cell);
            return cover.IsNone ? At(Layer.Main, cell) : cover;
        }

        /// <summary>这一格看得见的最上面那个，上面空着就是地面。</summary>
        public Entity TopOrGround(int cell)
        {
            var top = Top(cell);
            return top.IsNone ? At(Layer.Ground, cell) : top;
        }

        int StartOf(Layer layer) => (layer - Layer.Ground) * CellCount;

        /// <summary>两格上下左右紧挨着。</summary>
        public bool Adjacent(int a, int b)
        {
            int dx = X(a) - X(b), dy = Y(a) - Y(b);
            return dx * dx + dy * dy == 1;
        }

        /// <summary>在前 <paramref name="count"/> 格后面，接上它们上下左右的格子，每格只写一次。返回一共几格。</summary>
        internal int AddNeighbours(Span<int> cells, int count)
        {
            Span<bool> taken = stackalloc bool[CellCount];
            taken.Clear();
            for (int i = 0; i < count; i++) taken[cells[i]] = true;
            int total = count;
            for (int i = 0; i < count; i++)
            {
                int x = X(cells[i]), y = Y(cells[i]);
                Add(x, y - 1, cells, taken, ref total);
                Add(x - 1, y, cells, taken, ref total);
                Add(x + 1, y, cells, taken, ref total);
                Add(x, y + 1, cells, taken, ref total);
            }
            return total;
        }

        void Add(int x, int y, Span<int> cells, Span<bool> taken, ref int total)
        {
            if (!Inside(x, y) || taken[Cell(x, y)]) return;
            taken[Cell(x, y)] = true;
            cells[total++] = Cell(x, y);
        }

        /// <summary>它要占的每一格都在棋盘里，而且它那一层还空着。</summary>
        internal bool IsFree(in Unit unit)
        {
            for (int y = 0; y < unit.Height; y++)
                for (int x = 0; x < unit.Width; x++)
                {
                    int column = X(unit.Cell) + x, row = Y(unit.Cell) + y;
                    if (unit.Cell < 0 || !Inside(column, row)) return false;
                    int cell = Cell(column, row);
                    if (!Exists(cell) || !At(unit.Layer, cell).IsNone) return false;
                }
            return true;
        }

        internal void Put(Entity entity, in Unit unit) => Fill(unit, entity);
        internal void Take(in Unit unit) => Fill(unit, Entity.None);

        void Fill(in Unit unit, Entity entity)
        {
            int start = StartOf(unit.Layer) + unit.Cell;
            for (int y = 0; y < unit.Height; y++)
                for (int x = 0; x < unit.Width; x++)
                    units[start + y * Width + x] = entity;
        }

        /// <summary>
        /// 不加地面：每个棋子在哪一层哪一格，<see cref="Unit"/> 里已经有了。这样没有地面的关卡，校验码和加这一层以前一样。
        /// 水也一样，一格都没有就什么也不加。
        /// </summary>
        internal void AddTo(ref Checksum checksum)
        {
            for (int i = StartOf(Layer.Main); i < units.Length; i++) checksum.Add(units[i].Id);
            if (WaterCount == 0) return;
            checksum.Add(WaterCount);
            for (int cell = 0; cell < CellCount; cell++) if (water[cell]) checksum.Add(cell);
        }
    }
}
