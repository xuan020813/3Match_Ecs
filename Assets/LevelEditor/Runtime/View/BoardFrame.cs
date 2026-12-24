using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Match3.LevelEditor
{
    /// <summary>
    /// 界面上棋盘所在的那一块：棋盘永远在正中间，格子多大由外面定。棋子和格子不在这里，由相机画在界面下面，
    /// <see cref="Align"/> 让相机正好对上。这里管把指针变成第几格，和画盖在棋子上面的记号、框。
    /// </summary>
    sealed class BoardFrame : VisualElement
    {
        struct Highlight
        {
            public RectInt[] Areas;
            public Color Tint;
            public float Fill;
        }

        readonly Dictionary<string, Highlight> highlights = new Dictionary<string, Highlight>();
        readonly List<Vector2Int> holes = new List<Vector2Int>();
        readonly List<RectInt> dimmed = new List<RectInt>();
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
        public void Mark(string name, IEnumerable<RectInt> areas, Color tint, float fill)
        {
            highlights[name] = new Highlight { Areas = areas.ToArray(), Tint = tint, Fill = fill };
            MarkDirtyRepaint();
        }

        public void Unmark(string name) { if (highlights.Remove(name)) MarkDirtyRepaint(); }

        /// <summary>重写棋盘上的字和洞。</summary>
        /// <param name="locked">锁着的棋子，画淡一点。</param>
        /// <param name="random">开局才随机放的格子。</param>
        /// <param name="badges">棋子盖住哪一片，右下角写什么。</param>
        public void Write(IEnumerable<Vector2Int> noCells, IEnumerable<RectInt> locked, IEnumerable<Vector2Int> random, IEnumerable<(RectInt Area, string Text)> badges)
        {
            holes.Clear();
            holes.AddRange(noCells);
            dimmed.Clear();
            dimmed.AddRange(locked);
            marks.Clear();
            foreach (var at in random)
            {
                var label = Text("?", "mark--random", Cell * 0.42f);
                var place = RectOf(new RectInt(at, Vector2Int.one));
                (label.style.left, label.style.top, label.style.width, label.style.height) = (place.x, place.y, place.width, place.height);
            }
            foreach (var (area, text) in badges)
            {
                var label = Text(text, "mark--badge", Cell * 0.2f);
                var place = RectOf(area);
                (label.style.right, label.style.bottom) = (layout.width - place.xMax + Cell * 0.05f, layout.height - place.yMax + Cell * 0.05f);
            }
            marks.style.position = Position.Absolute;
            marks.style.left = marks.style.top = marks.style.right = marks.style.bottom = 0f;
            MarkDirtyRepaint();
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
            foreach (var area in dimmed) Outline(painter, area, Color.clear, new Color(0.21f, 0.29f, 0.45f, 0.6f));   // 格子的颜色，盖上去就像变淡了
            foreach (var hole in holes) Outline(painter, new RectInt(hole, Vector2Int.one), new Color(1f, 1f, 1f, 0.12f), Color.clear);
            foreach (var one in highlights.Values)
                foreach (var area in one.Areas) Outline(painter, area, one.Tint, new Color(one.Tint.r, one.Tint.g, one.Tint.b, one.Fill));
        }

        void Outline(Painter2D painter, RectInt area, Color line, Color fill)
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
            painter.lineWidth = 2f;
            painter.Stroke();
        }
    }
}
