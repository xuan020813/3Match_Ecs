using System;
using Match3.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Match3.LevelEditor
{
    /// <summary>按钮上的小图形，用线条画，因为中文字体里没有这些字。坐标都按 20 × 20 写。</summary>
    static class Glyphs
    {
        /// <summary>吸管。</summary>
        public static VisualElement Dropper(float size, Color color, float lineWidth = 1.5f)
            => Vector(size, color, lineWidth, (p, k) =>
            {
                Poly(p, k, true, (13, 3), (17, 7), (15, 9), (11, 5));
                Poly(p, k, false, (12, 6), (5, 13), (4, 16), (7, 15), (14, 8));
            });

        /// <summary>橡皮。</summary>
        public static VisualElement Eraser(float size, Color color)
            => Vector(size, color, 1.6f, (p, k) =>
            {
                Poly(p, k, true, (3, 13), (10, 6), (16, 12), (11, 17), (6, 17));
                Poly(p, k, false, (7, 17), (17, 17));
            });

        /// <summary>销毁：虚线方框加叉。</summary>
        public static VisualElement Destroy(float size, Color color)
            => Vector(size, color, 1.6f, (p, k) =>
            {
                var corners = new (float, float)[] { (3, 3), (17, 3), (17, 17), (3, 17), (3, 3) };
                for (int i = 0; i < 4; i++)
                {
                    var (ax, ay) = corners[i];
                    var (bx, by) = corners[i + 1];
                    float len = Mathf.Abs(bx - ax) + Mathf.Abs(by - ay);
                    for (float s = 0; s < len; s += 5)
                    {
                        float e = Mathf.Min(len, s + 3);
                        Poly(p, k, false, (ax + (bx - ax) * s / len, ay + (by - ay) * s / len), (ax + (bx - ax) * e / len, ay + (by - ay) * e / len));
                    }
                }
                Poly(p, k, false, (6, 6), (14, 14));
                Poly(p, k, false, (14, 6), (6, 14));
            });

        /// <summary>齿轮，配置。</summary>
        public static VisualElement Gear(float size, Color color)
            => Vector(size, color, 1.6f, (p, k) =>
            {
                var ring = new (float X, float Y)[17];
                for (int i = 0; i <= 16; i++)
                {
                    float a = i * Mathf.PI * 2f / 16f;
                    ring[i] = (10f + 4.5f * Mathf.Cos(a), 10f + 4.5f * Mathf.Sin(a));
                }
                Poly(p, k, false, ring);
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4f;
                    Poly(p, k, false, (10f + 6.5f * Mathf.Cos(a), 10f + 6.5f * Mathf.Sin(a)), (10f + 8.5f * Mathf.Cos(a), 10f + 8.5f * Mathf.Sin(a)));
                }
            });

        /// <summary>眼睛（层的显示/隐藏）。</summary>
        public static VisualElement Eye(float size, Color color)
            => Vector(size, color, 1.5f, (p, k) =>
            {
                var lid = new (float X, float Y)[19];
                for (int i = 0; i <= 8; i++)
                {
                    float t = i / 8f;
                    float x = 2f + 16f * t, d = 5.5f * Mathf.Sin(t * Mathf.PI);
                    lid[i] = (x, 10f - d);
                    lid[17 - i] = (x, 10f + d);
                }
                lid[18] = lid[0];
                Poly(p, k, false, lid);
                Poly(p, k, true, Circle(10f, 10f, 2.6f, 10));
            });

        /// <summary>锁（层的锁定）。</summary>
        public static VisualElement Lock(float size, Color color)
            => Vector(size, color, 1.5f, (p, k) =>
            {
                Poly(p, k, true, (4.5f, 9.5f), (15.5f, 9.5f), (15.5f, 17f), (4.5f, 17f));
                var shackle = new (float X, float Y)[9];
                for (int i = 0; i <= 8; i++)
                {
                    float a = Mathf.PI * i / 8f;
                    shackle[i] = (10f - 3.5f * Mathf.Cos(a), 6.5f - 3.5f * Mathf.Sin(a));
                }
                Poly(p, k, false, (6.5f, 9.5f), shackle[0]);
                Poly(p, k, false, shackle);
                Poly(p, k, false, shackle[8], (13.5f, 9.5f));
                Poly(p, k, false, (10f, 12.5f), (10f, 14.5f));
            });

        /// <summary>叉（删除这一层）。</summary>
        public static VisualElement Cross(float size, Color color)
            => Vector(size, color, 1.7f, (p, k) =>
            {
                Poly(p, k, false, (5, 5), (15, 15));
                Poly(p, k, false, (15, 5), (5, 15));
            });

        /// <summary>三道横线（“☰ 详情”）。</summary>
        public static VisualElement Menu(float size, Color color)
            => Vector(size, color, 1.7f, (p, k) =>
            {
                Poly(p, k, false, (4, 5), (16, 5));
                Poly(p, k, false, (4, 10), (16, 10));
                Poly(p, k, false, (4, 15), (16, 15));
            });

        /// <summary>小旗，标记。</summary>
        public static VisualElement Flag(float size, Color color)
            => Vector(size, color, 1.6f, (p, k) => Poly(p, k, false, (5, 18), (5, 3), (15, 3), (12, 7), (15, 11), (5, 11)));

        /// <summary>往门外走，出口。</summary>
        public static VisualElement Exit(float size, Color color)
            => Vector(size, color, 1.9f, (p, k) =>
            {
                Poly(p, k, false, (8, 4), (4, 4), (4, 16), (8, 16));
                Poly(p, k, false, (9, 10), (17, 10));
                Poly(p, k, false, (13, 6), (17, 10), (13, 14));
            });

        /// <summary>加号，出生格。</summary>
        public static VisualElement Plus(float size, Color color)
            => Vector(size, color, 1.9f, (p, k) =>
            {
                Poly(p, k, false, (10, 4), (10, 16));
                Poly(p, k, false, (4, 10), (16, 10));
            });

        /// <summary>水滴，有水。</summary>
        public static VisualElement Drop(float size, Color color)
            => Vector(size, color, 1.9f, (p, k) =>
            {
                p.BeginPath();
                p.MoveTo(new Vector2(10, 3) * k);
                p.BezierCurveTo(new Vector2(7, 8) * k, new Vector2(5, 10) * k, new Vector2(5, 13) * k);
                for (int i = 1; i < 12; i++)
                {
                    float a = Mathf.PI * i / 12f;
                    p.LineTo(new Vector2(10f - 5f * Mathf.Cos(a), 13f + 5f * Mathf.Sin(a)) * k);
                }
                p.LineTo(new Vector2(15, 13) * k);
                p.BezierCurveTo(new Vector2(15, 10) * k, new Vector2(13, 8) * k, new Vector2(10, 3) * k);
                p.ClosePath();
                p.Stroke();
            });

        /// <summary>实心的三角，朝下，补充口。</summary>
        public static VisualElement Down(float size, Color color)
            => Vector(size, color, 1.9f, (p, k) =>
            {
                Poly(p, k, true, (4, 6), (16, 6), (10, 15));
                p.fillColor = color;
                p.Fill();
            });

        /// <summary>指着一边的箭头。</summary>
        public static VisualElement Arrow(float size, Color color, Directions direction)
            => Vector(size, color, 2.2f, (p, k) =>
            {
                (float, float) Turned(float x, float y) => direction == Directions.Right ? (20 - y, x) : direction == Directions.Down ? (20 - x, 20 - y) : direction == Directions.Left ? (y, 20 - x) : (x, y);
                Poly(p, k, false, Turned(10, 17), Turned(10, 3));
                Poly(p, k, false, Turned(4, 9), Turned(10, 3), Turned(16, 9));
            });

        /// <summary>勾，完成了。</summary>
        public static VisualElement Tick(float size, Color color)
            => Vector(size, color, 2.4f, (p, k) => Poly(p, k, false, (4, 10.5f), (8.5f, 15), (16, 6)));

        static (float X, float Y)[] Circle(float cx, float cy, float r, int n)
        {
            var pts = new (float X, float Y)[n];
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                pts[i] = (cx + r * Mathf.Cos(a), cy + r * Mathf.Sin(a));
            }
            return pts;
        }

        static VisualElement Vector(float size, Color color, float lineWidth, Action<Painter2D, float> draw)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList("icon-vector");
            e.style.width = size; e.style.height = size;
            e.generateVisualContent += ctx =>
            {
                var r = e.contentRect;
                if (r.width <= 0 || r.height <= 0) return;
                var p = ctx.painter2D;
                float k = Mathf.Min(r.width, r.height) / 20f;
                p.strokeColor = color;
                p.lineWidth = lineWidth * k;
                p.lineJoin = LineJoin.Round;
                p.lineCap = LineCap.Round;
                draw(p, k);
            };
            return e;
        }

        static void Poly(Painter2D p, float scale, bool close, params (float X, float Y)[] points)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(points[0].X * scale, points[0].Y * scale));
            for (int i = 1; i < points.Length; i++) p.LineTo(new Vector2(points[i].X * scale, points[i].Y * scale));
            if (close) p.ClosePath();
            p.Stroke();
        }
    }
}
