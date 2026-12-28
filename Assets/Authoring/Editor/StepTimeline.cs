using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>动画监视里的时间轴：一颗棋子一行，点一段看它的来龙去脉。只看，不能改。</summary>
    sealed class StepTimeline
    {
        const float RowHeight = 18f, LabelWidth = 150f, HeadHeight = 34f, LeastTick = 56f, LeastBar = 3f;
        const float MostZoom = 40f;

        static readonly Color PlainColor = new Color(0.35f, 0.58f, 0.88f), ChainColor = new Color(0.66f, 0.55f, 0.84f), OtherColor = new Color(0.50f, 0.50f, 0.50f, 0.55f), NowColor = new Color(0.93f, 0.45f, 0.25f);
        static readonly Color LineColor = new Color(0.5f, 0.5f, 0.5f, 0.35f), FaintColor = new Color(0.5f, 0.5f, 0.5f, 0.15f);

        readonly HashSet<Clip> open = new HashSet<Clip>();   // 点开了的那几行
        readonly Dictionary<Clip, Rect> places = new Dictionary<Clip, Rect>();   // 每一段画在哪里
        Vector2 scroll;
        float zoom = 1f;
        GUIStyle barLabel, besideLabel, nameLabel, headLabel, waitLabel;

        /// <summary>选中的是哪一段，没有就是 null。</summary>
        public Clip Selected { get; private set; }
        /// <summary>选中的那一段的来龙去脉，没有选中就是空的。</summary>
        public HashSet<PlannedAct> Chain { get; private set; } = new HashSet<PlannedAct>();
        public bool OnlyChain, OnlyPiece;

        /// <summary>换一步看。</summary>
        public void Reset()
        {
            Select(null, null);
            open.Clear();
            scroll = Vector2.zero;
            zoom = 1f;
        }

        void Select(RecordedStep step, Clip clip)
        {
            Selected = clip;
            Chain.Clear();
            if (clip?.Plan == null) return;
            Chain.UnionWith(RecordedStep.Before(clip.Plan));
            Chain.UnionWith(step.After(clip.Plan));
        }

        /// <param name="now">播到了第几秒，已经是过去的就是 null。</param>
        public void Draw(Rect area, RecordedStep step, float? now)
        {
            PrepareStyles();
            var rows = Rows(step);
            var body = new Rect(area.x, area.y + HeadHeight, area.width, area.height - HeadHeight);
            float bars = area.width - LabelWidth - 16f, width = bars * zoom, height = rows.Count * RowHeight + 4f, length = Mathf.Max(step.Length, 0.1f), scale = (width - 8f) / length;
            Zoom(area, bars, length);

            var view = new Rect(body.x + LabelWidth, body.y, body.width - LabelWidth, body.height);
            var content = new Rect(0f, 0f, width, height);
            DrawHead(new Rect(view.x, area.y, bars, HeadHeight), step, scale, length);
            DrawNames(new Rect(body.x, body.y, LabelWidth, body.height), rows);

            scroll = GUI.BeginScrollView(view, scroll, content);
            places.Clear();
            for (int i = 0; i < rows.Count; i++) Place(rows[i].Row, i * RowHeight, scale);
            if (Event.current.type == EventType.Repaint)
            {
                foreach (float at in RoundsOf(step)) EditorGUI.DrawRect(new Rect(at * scale, 0f, 1f, Mathf.Max(height, view.height)), LineColor);
                for (int i = 0; i < rows.Count; i++) DrawRow(step, rows[i].Row, i * RowHeight, width, scale);
                DrawArrows(step);
                if (now is float time) EditorGUI.DrawRect(new Rect(time * scale, 0f, 2f, Mathf.Max(height, view.height)), NowColor);
            }
            Pick(step, rows, content.height > view.height ? content : new Rect(0f, 0f, width, view.height));
            GUI.EndScrollView();
        }

        // ---- 哪几行 ----

        List<(StepRow Row, int Depth)> Rows(RecordedStep step)
        {
            var rows = new List<(StepRow, int)>();
            foreach (var row in StepRow.Of(step, Shows))
            {
                rows.Add((row, 0));
                if (row.Members.Count > 0 && open.Contains(row.Key)) rows.AddRange(row.Members.Select(member => (member, 1)));
            }
            return rows;
        }

        bool Shows(Clip clip)
        {
            if (Selected == null) return true;
            if (OnlyChain && Selected.Plan != null && (clip.Plan == null || !Chain.Contains(clip.Plan))) return false;
            return !OnlyPiece || clip.Who.Entity == Selected.Who.Entity && clip.IsUse == Selected.IsUse;
        }

        // ---- 画 ----

        /// <summary>每一轮从哪里开始，下落从哪里开始。</summary>
        static IEnumerable<float> RoundsOf(RecordedStep step) => HeadsOf(step).Select(head => head.At);

        static IEnumerable<(float At, string Name)> HeadsOf(RecordedStep step)
            => step.Clips.Where(clip => clip.Plan != null).GroupBy(clip => (clip.Round, clip.Falls)).Select(part => (part.Min(clip => clip.Start), part.Key.Falls ? "下落" : "第 " + part.Key.Round + " 轮")).OrderBy(head => head.Item1);

        void DrawHead(Rect rect, RecordedStep step, float scale, float length)
        {
            GUI.BeginClip(rect);
            float right = float.MinValue;
            foreach (var (at, name) in HeadsOf(step))
            {
                var label = new GUIContent(name);
                float x = at * scale - scroll.x;
                if (x < right) continue;   // 挤不下，留给前一个
                GUI.Label(new Rect(x + 2f, 0f, 80f, 16f), label, headLabel);
                right = x + headLabel.CalcSize(label).x + 6f;
            }
            float tick = TickOf(scale);
            for (float at = 0f; at <= length + 0.001f; at += tick)
            {
                float x = at * scale - scroll.x;
                EditorGUI.DrawRect(new Rect(x, HeadHeight - 4f, 1f, 4f), LineColor);
                GUI.Label(new Rect(x + 2f, 16f, 60f, 16f), at.ToString(tick < 0.1f ? "0.00" : "0.0"), EditorStyles.miniLabel);
            }
            GUI.EndClip();
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), LineColor);
        }

        /// <summary>隔多久标一次，字才不会挤在一起。</summary>
        /// <param name="scale">一秒多宽。</param>
        internal static float TickOf(float scale)
        {
            foreach (float tick in new[] { 0.05f, 0.1f, 0.2f, 0.5f, 1f, 2f, 5f }) if (tick * scale >= LeastTick) return tick;
            return 10f;
        }

        void DrawNames(Rect rect, List<(StepRow Row, int Depth)> rows)
        {
            GUI.BeginClip(rect);
            for (int i = 0; i < rows.Count; i++)
            {
                var (row, depth) = rows[i];
                var place = new Rect(4f + depth * 14f, i * RowHeight - scroll.y, rect.width - 6f - depth * 14f, RowHeight);
                if (row.Members.Count == 0) GUI.Label(new Rect(place.x + 14f, place.y, place.width - 14f, place.height), new GUIContent(row.Name, row.Name), nameLabel);
                else if (EditorGUI.Foldout(place, open.Contains(row.Key), row.Name, true) != open.Contains(row.Key) && !open.Remove(row.Key)) open.Add(row.Key);
            }
            GUI.EndClip();
        }

        void Place(StepRow row, float y, float scale)
        {
            foreach (var bar in row.Bars)
            {
                var place = new Rect(bar.Start * scale, y + 2f, Mathf.Max(LeastBar, (bar.End - bar.Start) * scale - 1f), RowHeight - 4f);
                foreach (var clip in bar.Clips) places[clip] = place;   // 点开以后，后面自己的那一行顶替合在一起的
            }
        }

        void DrawRow(RecordedStep step, StepRow row, float y, float width, float scale)
        {
            EditorGUI.DrawRect(new Rect(0f, y + RowHeight - 1f, width, 1f), FaintColor);
            for (int i = 0; i < row.Bars.Count; i++)
            {
                var bar = row.Bars[i];
                var place = new Rect(bar.Start * scale, y + 2f, Mathf.Max(LeastBar, (bar.End - bar.Start) * scale - 1f), RowHeight - 4f);
                bool chained = bar.Clips.Any(clip => clip.Plan != null && Chain.Contains(clip.Plan)), chosen = Selected != null && bar.Clips.Contains(Selected);
                if (row.Falls || chosen) DrawWait(step, bar, i == 0 ? StartOf(step, bar) : row.Bars[i - 1].End, y, scale);
                var tint = Selected == null ? PlainColor : chained || chosen ? ChainColor : OtherColor;
                bool missed = step.Finished && bar.Clips.All(clip => !clip.Played);
                if (missed) Frame(place, tint);
                else EditorGUI.DrawRect(place, tint);
                if (chosen) Frame(new Rect(place.x - 1f, place.y - 1f, place.width + 2f, place.height + 2f), EditorStyles.label.normal.textColor);
                var name = new GUIContent(bar.Name, TipOf(step, bar));
                float wide = barLabel.CalcSize(name).x, room = (i + 1 < row.Bars.Count ? row.Bars[i + 1].Start * scale : width) - place.xMax;
                if (wide <= place.width) GUI.Label(place, name, missed ? waitLabel : barLabel);
                else if (wide <= room) GUI.Label(new Rect(place.x, place.y, place.width + wide, place.height), name, besideLabel);   // 写不下，写在后面
                else GUI.Label(place, new GUIContent("", name.tooltip));
            }
        }

        /// <summary>这一轮从什么时候开始，等是从那时算起的。</summary>
        static float StartOf(RecordedStep step, StepRow.Bar bar) => step.Clips.Where(clip => clip.Plan != null && clip.Round == bar.Clips[0].Round).Min(clip => clip.Start);

        /// <summary>动身之前空着的那一段。</summary>
        void DrawWait(RecordedStep step, StepRow.Bar bar, float from, float y, float scale)
        {
            var first = bar.Clips.OrderBy(clip => clip.Start).First();
            if (!(first.Plan?.Held is Wait held)) return;
            var gap = new Rect(from * scale + 1f, y + 2f, (bar.Start - from) * scale - 3f, RowHeight - 4f);
            if (gap.width < 8f) return;
            var dash = new Color(0.6f, 0.6f, 0.6f, 0.8f);
            for (float x = gap.x; x < gap.xMax; x += 6f)
            {
                float across = Mathf.Min(3f, gap.xMax - x);
                EditorGUI.DrawRect(new Rect(x, gap.y, across, 1f), dash);
                EditorGUI.DrawRect(new Rect(x, gap.yMax - 1f, across, 1f), dash);
            }
            var text = new GUIContent(first.Falls && held.Kind == WaitKind.Rest ? "等这一轮打完" : "等" + step.DoerOf(held.By.Act, held.By.Who) + RecordedStep.NameOf(held.By.Act, held.By.Who));
            if (waitLabel.CalcSize(text).x <= gap.width) GUI.Label(gap, text, waitLabel);
        }

        static string TipOf(RecordedStep step, StepRow.Bar bar)
            => string.Join("\n", bar.Clips.OrderBy(clip => clip.Start).Take(12).Select(clip => step.DoerOf(clip.Act, clip.Who) + " " + RecordedStep.NameOf(clip.Act, clip.Who) + "：" + clip.Start.ToString("0.00") + " 秒开始" + (clip.Seconds > 0f ? "，" + clip.Seconds.ToString("0.00") + " 秒" : ""))) + (bar.Clips.Count > 12 ? "\n……" : "");

        /// <summary>选中的链条里，谁引起了谁。</summary>
        void DrawArrows(RecordedStep step)
        {
            if (Selected == null) return;
            Handles.color = ChainColor;
            foreach (var act in Chain)
            {
                if (!(act.Held is Wait held) || !Chain.Contains(held.By)) continue;
                if (!places.TryGetValue(step.ClipOf(held.By), out var from) || !places.TryGetValue(step.ClipOf(act), out var to) || Mathf.Abs(from.y - to.y) < 1f) continue;
                float x = Mathf.Max(from.x + 2f, Mathf.Min(from.xMax, to.x) - 6f), y = to.center.y;
                var corner = new Vector3(x, y);
                Handles.DrawAAPolyLine(2f, new Vector3(x, to.y > from.y ? from.yMax : from.y), corner);
                if (to.x - x < 4f) continue;
                var tip = new Vector3(to.x - 1f, y);
                Handles.DrawAAPolyLine(2f, corner, tip);
                Handles.DrawAAPolyLine(2f, tip + new Vector3(-4f, -3f), tip, tip + new Vector3(-4f, 3f));
            }
            Handles.color = Color.white;
        }

        static void Frame(Rect rect, Color tint)
        {
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 1f), tint);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), tint);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, 1f, rect.height), tint);
            EditorGUI.DrawRect(new Rect(rect.xMax - 1f, rect.y, 1f, rect.height), tint);
        }

        // ---- 手势 ----

        /// <summary>点一段就选中它，点空的地方就不选了。合在一起的，选里面最早的那一颗。</summary>
        void Pick(RecordedStep step, List<(StepRow Row, int Depth)> rows, Rect area)
        {
            var now = Event.current;
            if (now.type != EventType.MouseDown || now.button != 0 || !area.Contains(now.mousePosition)) return;
            int at = (int)(now.mousePosition.y / RowHeight);
            Clip under = null;
            if (at < rows.Count)
                foreach (var bar in rows[at].Row.Bars)
                    if (places.TryGetValue(bar.Clips[0], out _) && Near(bar, now.mousePosition.x)) under = bar.Clips.OrderBy(clip => clip.Start).First();
            Select(step, under == Selected ? null : under);
            now.Use();

            bool Near(StepRow.Bar bar, float x)
            {
                float scale = (area.width - 8f) / Mathf.Max(step.Length, 0.1f);
                return x >= bar.Start * scale - 2f && x <= Mathf.Max(bar.Start * scale + LeastBar, bar.End * scale) + 2f;
            }
        }

        /// <summary>Ctrl 加滚轮放大，鼠标指着的那一刻不动。</summary>
        void Zoom(Rect area, float bars, float length)
        {
            var now = Event.current;
            if (now.type != EventType.ScrollWheel || !now.control || !area.Contains(now.mousePosition)) return;
            float x = now.mousePosition.x - area.x - LabelWidth, at = (scroll.x + x) / zoom;
            zoom = Mathf.Clamp(zoom * Mathf.Pow(1.1f, -now.delta.y), 1f, MostZoom);
            scroll.x = Mathf.Max(0f, at * zoom - x);
            now.Use();
        }

        void PrepareStyles()
        {
            if (barLabel != null) return;
            nameLabel = new GUIStyle(EditorStyles.label) { clipping = TextClipping.Clip };
            headLabel = new GUIStyle(EditorStyles.miniBoldLabel);
            barLabel = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, padding = new RectOffset(2, 2, 0, 0) };
            barLabel.normal.textColor = barLabel.hover.textColor = new Color(0.08f, 0.09f, 0.16f);
            besideLabel = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight, padding = new RectOffset(2, 2, 0, 0) };
            waitLabel = new GUIStyle(EditorStyles.centeredGreyMiniLabel) { padding = new RectOffset(2, 2, 0, 0) };
        }
    }
}
