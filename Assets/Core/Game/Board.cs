using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 棋盘的格子：哪些格子存在，每一格每一层是谁。格子编号是 行 × 宽 + 列，第 0 行在最上面。
    /// </summary>
    public sealed class Board
    {
        public const int LayerCount = 2;

        readonly bool[] exists;
        readonly Entity[] units;   // 层 × 格数 + 格

        internal Board(LevelDef level)
        {
            Width = level.Width;
            Height = level.Height;
            CellCount = Width * Height;
            exists = (bool[])level.Exists.Clone();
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

        public Entity At(Layer layer, int cell) => units[(int)layer * CellCount + cell];

        /// <summary>这一格最上层的棋子。挨打、交换、点击都只看它。</summary>
        public Entity Top(int cell)
        {
            for (int layer = LayerCount - 1; layer >= 0; layer--)
            {
                var entity = units[layer * CellCount + cell];
                if (!entity.IsNone) return entity;
            }
            return Entity.None;
        }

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

        internal void Put(Entity entity, in Unit unit) => Fill(unit, entity);
        internal void Take(in Unit unit) => Fill(unit, Entity.None);

        void Fill(in Unit unit, Entity entity)
        {
            int start = (int)unit.Layer * CellCount + unit.Cell;
            for (int y = 0; y < unit.Height; y++)
                for (int x = 0; x < unit.Width; x++)
                    units[start + y * Width + x] = entity;
        }

        internal void AddTo(ref Checksum checksum)
        {
            for (int i = 0; i < units.Length; i++) checksum.Add(units[i].Id);
        }
    }
}
