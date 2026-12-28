using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Match3.LevelEditor
{
    /// <summary>盖在棋子上面的记号，一次给全，没有的就是空的。</summary>
    sealed class BoardNotes
    {
        /// <summary>没有格子的地方；开局才随机放的格子。</summary>
        public IEnumerable<Vector2Int> Holes = Enumerable.Empty<Vector2Int>(), Random = Enumerable.Empty<Vector2Int>();
        /// <summary>锁着的棋子，画淡一点。</summary>
        public IEnumerable<RectInt> Locked = Enumerable.Empty<RectInt>();
        public IEnumerable<(Vector2Int At, CellMark Mark)> Marks = Enumerable.Empty<(Vector2Int, CellMark)>();
        /// <summary>补充口用哪张表，照「补充」来的是空的。</summary>
        public IEnumerable<(Vector2Int At, string Table)> Entrances = Enumerable.Empty<(Vector2Int, string)>();
        /// <summary>补充口不是自己指定的，画淡一点。</summary>
        public bool UsualEntrances;
        /// <summary>编了组的棋子各盖住哪一片。</summary>
        public IEnumerable<(RectInt Area, int Group)> Groups = Enumerable.Empty<(RectInt, int)>();
        /// <summary>写了颜色次数的棋子。</summary>
        public IEnumerable<(RectInt Area, ColorCounts Counts)> Counts = Enumerable.Empty<(RectInt, ColorCounts)>();
        /// <summary>棋子右下角摆什么。</summary>
        public IEnumerable<(RectInt Area, IEnumerable<VisualElement> Badges)> Badges = Enumerable.Empty<(RectInt, IEnumerable<VisualElement>)>();
    }

    /// <summary>框的边怎么画。</summary>
    enum Edge
    {
        /// <summary>没有边，整格盖住，用来压暗。别的框都画在它上面。</summary>
        None,
        Thin, Solid, Dashed,
    }

    /// <summary>
    /// 界面上棋盘所在的那一块：棋盘永远在正中间，格子多大由外面定。棋子和格子不在这里，由相机画在界面下面，
    /// <see cref="Align"/> 让相机正好对上。这里管把指针变成第几格，和画盖在棋子上面的记号、框。
    /// </summary>
    sealed class BoardFrame : VisualElement
    {
        /// <summary>格子的颜色，盖上去就像变淡了。</summary>
        public static readonly Color CellColor = new Color(0.21f, 0.29f, 0.45f);

        struct Highlight
        {
            public RectInt[] Areas;
            public Color Tint;
            public float Fill;
            public Edge Edge;
        }

        readonly Dictionary<string, Highlight> highlights = new Dictionary<string, Highlight>();
        readonly List<Vector2Int> holes = new List<Vector2Int>();
        readonly List<RectInt> dimmed = new List<RectInt>();
        readonly List<(Vector2Int At, CellMark Mark, int Nth)> marked = new List<(Vector2Int, CellMark, int)>();   // Nth：这一格的第几种
        readonly Dictionary<Vector2Int, int> grouped = new Dictionary<Vector2Int, int>();
        readonly VisualElement marks = new VisualElement { pickingMode = PickingMode.Ignore };

        public BoardFrame()
        {
            generateVisualContent += Draw;
            Add(marks);
        }

        public int Columns { get; private set; } = 1;
        public int Rows { get; private set; } = 1;
        /// <summary>一格多大，界面上的像素。</summary>
        public float Cell { get; private set; }
        Vector2 Origin => new Vector2(Mathf.Round((layout.width - Columns * Cell) / 2f), Mathf.Round((layout.height - Rows * Cell) / 2f));

        public void Fit(int columns, int rows, float cell)
        {
            if (Columns == columns && Rows == rows && Cell == cell) return;
            Columns = columns;
            Rows = rows;
            Cell = cell;
            MarkDirtyRepaint();
        }

        /// <summary>指针在哪一格，棋盘外面也往外数。</summary>
        /// <param name="position">界面坐标，指针事件里的那种。</param>
        public Vector2Int At(Vector2 position)
        {
            var local = (this.WorldToLocal(position) - Origin) / Mathf.Max(1f, Cell);
            return new Vector2Int(Mathf.FloorToInt(local.x), Mathf.FloorToInt(local.y));
        }

        /// <summary>让相机里的棋盘正好落在这一块上。棋盘的中心在世界原点，一格是一个单位。</summary>
        public void Align(Camera camera)
        {
            float height = panel.visualTree.layout.height;
            if (!(height > 0f) || Cell <= 0f) return;
            var center = this.LocalToWorld(Origin + new Vector2(Columns, Rows) * Cell / 2f);
            var middle = new Vector2(panel.visualTree.layout.width, height) / 2f;
            camera.orthographicSize = height / 2f / Cell;
            camera.transform.position = new Vector3((middle.x - center.x) / Cell, (center.y - middle.y) / Cell, -10f);
        }

        // ---- 画 ----

        public Rect RectOf(RectInt cells) => new Rect(Origin + (Vector2)cells.position * Cell, (Vector2)cells.size * Cell);

        /// <summary>同一个 <paramref name="name"/> 的换掉。一个区域都没有就是不画。</summary>
        /// <param name="tint">边的颜色，里面也用它。</param>
        /// <param name="fill">里面有多不透明。</param>
        public void Mark(string name, IEnumerable<RectInt> areas, Color tint, float fill, Edge edge = Edge.Solid)
        {
            highlights[name] = new Highlight { Areas = areas.ToArray(), Tint = tint, Fill = fill, Edge = edge };
            MarkDirtyRepaint();
        }

        /// <summary>这个名字现在标着哪些区域。</summary>
        public IReadOnlyList<RectInt> Marked(string name) => highlights.TryGetValue(name, out var one) ? one.Areas : new RectInt[0];

        public void Unmark(string name) { if (highlights.Remove(name)) MarkDirtyRepaint(); }

        /// <summary>重写棋盘上的记号。先 <see cref="Fit"/>，字的大小跟着格子。</summary>
        public void Write(BoardNotes notes)
        {
            holes.Clear();
            holes.AddRange(notes.Holes);
            dimmed.Clear();
            dimmed.AddRange(notes.Locked);
            marked.Clear();
            grouped.Clear();
            marks.Clear();
            foreach (var at in notes.Random)
            {
                var label = Text("?", "mark--random", Cell * 0.42f);
                var place = RectOf(new RectInt(at, Vector2Int.one));
                (label.style.left, label.style.top, label.style.width, label.style.height) = (place.x, place.y, place.width, place.height);
            }
            var under = new HashSet<Vector2Int>();   // 上边有一条的，别的字往下让
            foreach (var (at, table) in notes.Entrances)
            {
                under.Add(at);
                Bar(RectOf(new RectInt(at, Vector2Int.one)), table).style.opacity = notes.UsualEntrances ? 0.55f : 1f;
            }
            float Below(Vector2Int at) => under.Contains(at) ? Cell * 0.22f : 0f;
            foreach (var (at, mark) in notes.Marks.OrderBy(one => one.Mark))
            {
                int nth = marked.Count(one => one.At == at);
                marked.Add((at, mark, nth));
                var tag = Tag(CellMarks.TagOf(mark), MarkLooks.LineOf(mark));
                var place = RectOf(new RectInt(at, Vector2Int.one));
                (tag.style.right, tag.style.top) = (layout.width - place.xMax + Cell * 0.04f, place.yMin + Below(at) + Cell * (0.03f + 0.24f * nth));
            }
            foreach (var (area, group) in notes.Groups)
            {
                foreach (var cell in area.allPositionsWithin) grouped[cell] = group;
                var tag = Tag(group + " 组", MarkLooks.OfGroup(group));
                var place = RectOf(area);
                (tag.style.left, tag.style.top) = (place.xMin + Cell * 0.03f, place.yMin + Below(area.position) + Cell * 0.03f);
            }
            foreach (var (area, counts) in notes.Counts) Dots(RectOf(area), counts);
            foreach (var (area, badges) in notes.Badges)
            {
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("mark-badges");
                foreach (var badge in badges) row.Add(badge);
                var place = RectOf(area);
                (row.style.right, row.style.bottom) = (layout.width - place.xMax + Cell * 0.05f, layout.height - place.yMax + Cell * 0.05f);
                marks.Add(row);
            }
            marks.style.position = Position.Absolute;
            marks.style.left = marks.style.top = marks.style.right = marks.style.bottom = 0f;
            MarkDirtyRepaint();
        }

        Label Tag(string text, Color back)
        {
            var tag = Text(text, "mark--tag", Cell * 0.15f);
            tag.style.height = Mathf.Max(10f, Cell * 0.22f);
            tag.style.backgroundColor = back;
            tag.style.color = MarkLooks.Ink;
            return tag;
        }

        /// <summary>补充口：贴着格子上边的一条，三角后面是用哪张表。</summary>
        VisualElement Bar(Rect place, string table)
        {
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("mark-entrance");
            float edge = Cell * 0.035f, height = Mathf.Max(10f, Cell * 0.2f);
            (bar.style.left, bar.style.top, bar.style.width, bar.style.height) = (place.x + edge, place.y + edge, place.width - edge * 2f, height);
            bar.style.backgroundColor = MarkLooks.LineOf(CellMark.Entrance);
            bar.Add(Glyphs.Down(Mathf.Round(height * 0.72f), MarkLooks.Ink));
            if (table.Length > 0)
            {
                var letter = new Label(table) { pickingMode = PickingMode.Ignore };
                letter.AddToClassList("mark-entrance-table");
                letter.style.fontSize = Mathf.Max(8f, Mathf.Round(height * 0.86f));
                letter.style.color = MarkLooks.Ink;
                bar.Add(letter);
            }
            marks.Add(bar);
            return bar;
        }

        /// <summary>一种颜色一个小圆点，照颜色的先后排成一行，挤不下就小一点。让出右下角的那一行。</summary>
        void Dots(Rect place, ColorCounts counts)
        {
            var colors = LevelDraft.AllColors.Where(color => counts[(Colors)color.Value] > 0).ToList();
            float step = Mathf.Min(Cell * 0.6f, place.width * 0.9f / colors.Count), size = step * 0.67f;
            for (int i = 0; i < colors.Count; i++)
            {
                var color = (Colors)colors[i].Value;
                var dot = Text(colors[i].Name + counts[color], "mark--dot", size * 0.42f);
                (dot.style.left, dot.style.top) = (place.center.x + step * (i - (colors.Count - 1) / 2f) - size / 2f, place.yMax - Cell * 0.3f - size);
                dot.style.width = dot.style.height = size;
                dot.style.borderTopLeftRadius = dot.style.borderTopRightRadius = dot.style.borderBottomLeftRadius = dot.style.borderBottomRightRadius = size / 2f;
                dot.style.backgroundColor = MarkLooks.Of(color);
            }
        }

        Label Text(string text, string look, float size)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("mark");
            label.AddToClassList(look);
            label.style.fontSize = Mathf.Max(8f, Mathf.Round(size));
            marks.Add(label);
            return label;
        }

        void Draw(MeshGenerationContext context)
        {
            var painter = context.painter2D;
            foreach (var area in dimmed) Outline(painter, area, Color.clear, Faded(CellColor, 0.6f));
            foreach (var hole in holes) Outline(painter, new RectInt(hole, Vector2Int.one), new Color(1f, 1f, 1f, 0.12f), Color.clear);
            foreach (var (at, mark, nth) in marked) Frame(painter, at, MarkLooks.LineOf(mark), nth);
            foreach (var one in grouped) Surround(painter, one.Key, one.Value);
            foreach (var one in highlights.Values.OrderBy(one => one.Edge))
                foreach (var area in one.Areas)
                    if (one.Edge != Edge.None) Outline(painter, area, one.Tint, Faded(one.Tint, one.Fill), one.Edge);
                    else
                    {
                        painter.fillColor = Faded(one.Tint, one.Fill);
                        Fill(painter, RectOf(area));
                    }
        }

        static Color Faded(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);

        /// <summary>贴着格子的圆角框，一格有好几种就一个套一个。</summary>
        void Frame(Painter2D painter, Vector2Int at, Color line, int nth)
        {
            float width = Mathf.Max(1.5f, Cell * 0.03f), inset = Cell * 0.035f + width * nth, radius = Mathf.Max(1f, Cell * 0.14f - width * nth);
            var rect = RectOf(new RectInt(at, Vector2Int.one));
            Vector2 a = rect.min + Vector2.one * inset, c = rect.max - Vector2.one * inset, b = new Vector2(c.x, a.y), d = new Vector2(a.x, c.y);
            painter.BeginPath();
            painter.MoveTo(a + Vector2.right * radius);
            painter.ArcTo(b, c, radius);
            painter.ArcTo(c, d, radius);
            painter.ArcTo(d, a, radius);
            painter.ArcTo(a, b, radius);
            painter.ClosePath();
            painter.strokeColor = line;
            painter.lineWidth = width;
            painter.Stroke();
        }

        /// <summary>画这一格里靠着外面的几条边，挨着的同一组就连成一圈。只有斜对面不是同一组的，角上补一小块。</summary>
        void Surround(Painter2D painter, Vector2Int at, int group)
        {
            bool Same(int x, int y) => grouped.TryGetValue(at + new Vector2Int(x, y), out int other) && other == group;
            float width = Mathf.Max(2f, Cell * 0.04f);
            var rect = RectOf(new RectInt(at, Vector2Int.one));
            painter.fillColor = MarkLooks.OfGroup(group);
            if (!Same(0, -1)) Fill(painter, new Rect(rect.xMin, rect.yMin, rect.width, width));
            if (!Same(0, 1)) Fill(painter, new Rect(rect.xMin, rect.yMax - width, rect.width, width));
            if (!Same(-1, 0)) Fill(painter, new Rect(rect.xMin, rect.yMin, width, rect.height));
            if (!Same(1, 0)) Fill(painter, new Rect(rect.xMax - width, rect.yMin, width, rect.height));
            foreach (int x in new[] { -1, 1 })
                foreach (int y in new[] { -1, 1 })
                    if (Same(x, 0) && Same(0, y) && !Same(x, y)) Fill(painter, new Rect(x < 0 ? rect.xMin : rect.xMax - width, y < 0 ? rect.yMin : rect.yMax - width, width, width));
        }

        static void Fill(Painter2D painter, Rect rect)
        {
            painter.BeginPath();
            painter.MoveTo(rect.min);
            painter.LineTo(new Vector2(rect.xMax, rect.yMin));
            painter.LineTo(rect.max);
            painter.LineTo(new Vector2(rect.xMin, rect.yMax));
            painter.ClosePath();
            painter.Fill();
        }

        void Outline(Painter2D painter, RectInt area, Color line, Color fill, Edge edge = Edge.Solid)
        {
            var rect = RectOf(area);
            rect.min += Vector2.one * 1.5f;
            rect.max -= Vector2.one * 1.5f;
            painter.BeginPath();
            painter.MoveTo(rect.min);
            painter.LineTo(new Vector2(rect.xMax, rect.yMin));
            painter.LineTo(rect.max);
            painter.LineTo(new Vector2(rect.xMin, rect.yMax));
            painter.ClosePath();
            painter.fillColor = fill;
            painter.Fill();
            painter.strokeColor = line;
            painter.lineWidth = edge == Edge.Thin ? 1f : edge == Edge.Dashed ? 1.5f : 2f;
            if (edge == Edge.Dashed)
            {
                Vector2 b = new Vector2(rect.xMax, rect.yMin), d = new Vector2(rect.xMin, rect.yMax);
                painter.BeginPath();
                Dash(painter, rect.min, b);
                Dash(painter, b, rect.max);
                Dash(painter, rect.max, d);
                Dash(painter, d, rect.min);
            }
            painter.Stroke();
        }

        /// <summary>一条边分成单数段，隔一段画一段，所以两头的角上都有线。</summary>
        void Dash(Painter2D painter, Vector2 from, Vector2 to)
        {
            float size = Mathf.Max(4f, Cell * 0.08f);
            int parts = Mathf.RoundToInt(Vector2.Distance(from, to) / size / 2f) * 2 + 1;
            for (int i = 0; i < parts; i += 2)
            {
                painter.MoveTo(Vector2.Lerp(from, to, (float)i / parts));
                painter.LineTo(Vector2.Lerp(from, to, (i + 1f) / parts));
            }
        }
    }
}
