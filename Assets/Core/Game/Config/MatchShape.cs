using System;
using System.Collections.Generic;

namespace Match3.Game
{
    /// <summary>一种能消除的形状。默认连同旋转后的样子；镜像要单独打开。</summary>
    public sealed class MatchShape
    {
        /// <param name="rows">从上到下的每一行，<c>#</c> 是形状里的格子，其他字符不管。</param>
        public MatchShape(IReadOnlyList<string> rows, bool rotate = true, bool mirror = false)
        {
            Rotate = rotate;
            Mirror = mirror;
            var cells = new List<(int X, int Y)>();
            for (int y = 0; y < rows.Count; y++)
                for (int x = 0; x < rows[y].Length; x++)
                    if (rows[y][x] == '#') cells.Add((x, y));
            if (cells.Count < 2) throw new ArgumentException("形状至少要有两格。");
            if (!Connected(cells)) throw new ArgumentException("形状里的格子要上下左右连成一片。");

            var variants = new List<Variant>();
            for (int m = 0; m < (mirror ? 2 : 1); m++)
            {
                for (int r = 0; r < (rotate ? 4 : 1); r++)
                {
                    var variant = new Variant(cells);
                    if (!variants.Exists(v => v.SameAs(variant))) variants.Add(variant);
                    for (int i = 0; i < cells.Count; i++) cells[i] = (-cells[i].Y, cells[i].X);
                }
                for (int i = 0; i < cells.Count; i++) cells[i] = (-cells[i].X, cells[i].Y);
            }
            Variants = variants;
        }

        public bool Rotate { get; }
        public bool Mirror { get; }
        /// <summary>这个形状在棋盘上可以有的全部样子，不重复。</summary>
        public IReadOnlyList<Variant> Variants { get; }

        static bool Connected(List<(int X, int Y)> cells)
        {
            var reached = new List<(int X, int Y)> { cells[0] };
            for (int i = 0; i < reached.Count; i++)
                foreach (var cell in cells)
                    if (Math.Abs(cell.X - reached[i].X) + Math.Abs(cell.Y - reached[i].Y) == 1 && !reached.Contains(cell)) reached.Add(cell);
            return reached.Count == cells.Count;
        }

        /// <summary>有这个形状的地方，就一定也有 <paramref name="other"/>。</summary>
        public bool AlwaysHas(MatchShape other)
        {
            foreach (var mine in Variants)
            {
                bool has = false;
                foreach (var theirs in other.Variants) has |= mine.Contains(theirs);
                if (!has) return false;
            }
            return true;
        }

        /// <summary>一种具体的样子：从左上角算起占哪些格。第一个是没有转过的。</summary>
        public sealed class Variant
        {
            internal Variant(List<(int X, int Y)> cells)
            {
                int left = int.MaxValue, top = int.MaxValue;
                foreach (var (x, y) in cells) { left = Math.Min(left, x); top = Math.Min(top, y); }
                var moved = new List<(int X, int Y)>();
                foreach (var (x, y) in cells)
                {
                    moved.Add((x - left, y - top));
                    Width = Math.Max(Width, x - left + 1);
                    Height = Math.Max(Height, y - top + 1);
                }
                moved.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
                Cells = moved.ToArray();
            }

            public (int X, int Y)[] Cells { get; }
            public int Width { get; }
            public int Height { get; }

            /// <summary>自己里面放得下 <paramref name="other"/>，两个一样也算。</summary>
            public bool Contains(Variant other)
            {
                for (int top = 0; top <= Height - other.Height; top++)
                    for (int left = 0; left <= Width - other.Width; left++)
                        if (Array.TrueForAll(other.Cells, cell => Array.IndexOf(Cells, (cell.X + left, cell.Y + top)) >= 0)) return true;
                return false;
            }

            internal bool SameAs(Variant other)
            {
                if (Cells.Length != other.Cells.Length) return false;
                for (int i = 0; i < Cells.Length; i++) if (Cells[i] != other.Cells[i]) return false;
                return true;
            }
        }
    }
}
