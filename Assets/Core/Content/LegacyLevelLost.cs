using System.Collections.Generic;
using System.Linq;

namespace Match3.Content
{
    /// <summary>一边转换一边记没有带过来的。同一个标题合成一条，同一句话只写一遍，后面接着是哪几格。</summary>
    sealed class LegacyLost
    {
        sealed class Line
        {
            public string Title, What;
            public readonly SortedSet<(int Y, int X)> Cells = new SortedSet<(int Y, int X)>();
            public bool InTables;
        }

        readonly List<Line> lines = new List<Line>();

        /// <param name="at">说的是哪一颗，和哪一颗都没有关系就不写。</param>
        public void Add(string title, string what, LegacyPiece at = null)
        {
            var line = lines.Find(one => one.Title == title && one.What == what);
            if (line == null) lines.Add(line = new Line { Title = title, What = what });
            if (at == null) return;
            if (at.OnBoard) line.Cells.Add((at.Y, at.X));
            else line.InTables = true;
        }

        public void AddCoin(string what, LegacyPiece at = null)
        {
            Add("金币", "我们还没有金币");
            Add("金币", what, at);
        }

        public IEnumerable<LostPart> ToParts() => lines.GroupBy(line => line.Title).Select(part => new LostPart(part.Key, string.Join("；", part.Select(TextOf))));

        static string TextOf(Line line)
        {
            var places = line.Cells.GroupBy(cell => cell.Y).Select(row => "第 " + (row.Key + 1) + " 行第 " + string.Join("、", row.Select(cell => cell.X + 1)) + " 格").ToList();
            if (line.InTables) places.Add("补充表里");
            return places.Count == 0 ? line.What : line.What + "：" + string.Join("、", places);
        }
    }
}
