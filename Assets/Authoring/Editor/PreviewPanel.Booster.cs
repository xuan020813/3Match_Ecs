using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>试道具：棋盘是摆满的，点哪里就用在哪里，右边是道具自己的特效和它引起的事。鼠标指着的，画出会打到哪几格。</summary>
    sealed partial class PreviewPanel
    {
        const float TickHeight = 16f;

        static readonly Color Gold = new Color(1f, 215 / 255f, 106 / 255f), PaleGold = new Color(1f, 215 / 255f, 106 / 255f, 0.55f);
        static readonly Color UseColor = new Color(0.42f, 0.35f, 0.18f), CauseColor = new Color(0.42f, 0.25f, 0.23f), FallColor = new Color(0.23f, 0.33f, 0.40f);

        readonly List<BoosterHit> hits = new List<BoosterHit>();
        BoosterAsset booster;
        BoosterPick pick;
        int first = -1;   // 「换两格」先点好了哪一格
        (int Under, int From, int Moves, PreviewStage Stage) looked;   // 框是照什么画的
        GUIStyle insideLabel, besideLabel;

        /// <summary>道具要已经配好，没配好的用起来不知道会怎样。</summary>
        public void Draw(BoosterAsset target)
        {
            Refresh(target);
            Draw(HandleUse, (picture, cell) =>
            {
                stage.Draw(picture);
                DrawHits(picture, cell);
            }, () =>
            {
                DrawUseControls();
                DrawUse();
            });
        }

        void Refresh(BoosterAsset target)
        {
            if (booster != target || pick != target.Pick)   // 换了一种选法，原来做过的就都不成立了
            {
                (booster, pick) = (target, target.Pick);
                pressed = first = -1;
                Clear();
            }
            Rebuild(BoosterEdits.VersionOf(target), timing => new PreviewStage(booster, timing));
        }

        // ---- 鼠标 ----

        /// <summary>「点一格」点一下就用；「换两格」拖一下，或者先后点挨着的两格。</summary>
        void HandleUse(Rect picture, float cell)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive);
            var now = Event.current;
            int under = CellUnder(picture, cell);
            Look(under);
            switch (now.GetTypeForControl(id))
            {
                case EventType.MouseDown when under >= 0 && now.button == 0:
                    GUIUtility.hotControl = id;
                    GUIUtility.keyboardControl = 0;
                    pressed = under;
                    now.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    if (pick == BoosterPick.Pair && pressed >= 0 && under >= 0 && Adjacent(pressed, under)) Use(pressed, under);
                    now.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    if (pressed >= 0 && under == pressed) Click(under);
                    pressed = -1;
                    now.Use();
                    break;
            }
        }

        void Click(int cell)
        {
            if (pick == BoosterPick.Cell) Use(cell);
            else if (pick == BoosterPick.Pair && first >= 0 && Adjacent(first, cell)) Use(first, cell);
            else if (pick == BoosterPick.Pair) first = first != cell && stage.CanPick(DoneSoFar, cell) ? cell : -1;
        }

        void Use(int cell = -1, int to = -1)
        {
            pressed = first = -1;
            Do(PreviewMove.Use(cell, to));
        }

        /// <summary>会打到哪几格。要重演一遍才知道，所以指着的、先点好的、局面都没有变就不重新问。正在播的时候不画。</summary>
        void Look(int under)
        {
            var type = Event.current.type;
            if (type is not (EventType.Repaint or EventType.MouseMove or EventType.MouseLeaveWindow)) return;
            if (type == EventType.MouseLeaveWindow) under = -1;
            (int Under, int From, int Moves, PreviewStage Stage) now = (under, pressed >= 0 ? pressed : first, playing ? -1 : DoneSoFar.Count(), stage);
            if (now == looked) return;
            looked = now;
            hits.Clear();
            if (type != EventType.Repaint) HandleUtility.Repaint();
            int from = now.From >= 0 ? now.From : under;
            if (playing || from < 0 || pick == BoosterPick.None) return;
            if (pick == BoosterPick.Cell) stage.Look(DoneSoFar, PreviewMove.Use(under), hits);
            else if (under >= 0 && Adjacent(from, under)) stage.Look(DoneSoFar, PreviewMove.Use(from, under), hits);
            if (hits.Count == 0 && pick == BoosterPick.Pair && stage.CanPick(DoneSoFar, from)) hits.Add(new BoosterHit(from, false));   // 另一格还没有指好
        }

        // ---- 画 ----

        /// <summary>和关卡编辑器的试玩一样：实线是打中的，虚线是顺带的。爆炸打一大片时，指着的那一格亮一点。</summary>
        void DrawHits(Rect picture, float cell)
        {
            bool wide = booster.Has(BoosterEffects.TypeOf(typeof(Explosion))) && hits.Count(hit => !hit.Passing) > 1;
            foreach (var hit in hits.OrderBy(hit => hit.Cell == looked.Under))   // 指着的画在最上面
            {
                var rect = new Rect(picture.x + hit.Cell % width * cell + 1f, picture.y + hit.Cell / width * cell + 1f, cell - 2f, cell - 2f);
                bool pale = wide && hit.Cell != looked.Under;
                EditorGUI.DrawRect(rect, new Color(Gold.r, Gold.g, Gold.b, hit.Passing ? 0.08f : pale ? 0.12f : 0.2f));
                if (hit.Passing) Frame(rect, Gold, 1f, dash: 5f);
                else if (pale) Frame(rect, PaleGold, 1f);
                else Frame(rect, Gold, 2f);
            }
        }

        /// <param name="dash">虚线一段多长，0 就是实线。</param>
        static void Frame(Rect rect, Color tint, float thick, float dash = 0f)
        {
            float step = dash > 0f ? 2f * dash : Mathf.Max(rect.width, rect.height);
            float length = dash > 0f ? dash : step;
            for (float x = rect.x; x < rect.xMax; x += step)
            {
                float across = Mathf.Min(length, rect.xMax - x);
                EditorGUI.DrawRect(new Rect(x, rect.y, across, thick), tint);
                EditorGUI.DrawRect(new Rect(x, rect.yMax - thick, across, thick), tint);
            }
            for (float y = rect.y; y < rect.yMax; y += step)
            {
                float down = Mathf.Min(length, rect.yMax - y);
                EditorGUI.DrawRect(new Rect(rect.x, y, thick, down), tint);
                EditorGUI.DrawRect(new Rect(rect.xMax - thick, y, thick, down), tint);
            }
        }

        void DrawUseControls()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawPlayback("棋盘重新摆满");
                GUILayout.FlexibleSpace();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (pick == BoosterPick.None && GUILayout.Button("用一次", GUILayout.Width(60f))) Use();
                GUILayout.Label(pick == BoosterPick.Cell ? "点棋盘就用一次，时间排在下面" : pick == BoosterPick.Pair ? "拖一下，或者先后点挨着的两格，时间排在下面" : "时间排在下面", EditorStyles.wordWrappedMiniLabel);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(stage.Timeline.Title, EditorStyles.wordWrappedLabel);
                DrawTime();
            }
        }

        /// <summary>一件事一行，名字写在那一段上，写不下就写在旁边。</summary>
        void DrawUse()
        {
            PrepareStyles();
            var timeline = stage.Timeline;
            var all = GUILayoutUtility.GetRect(0f, 10000f, RowHeight * 4f, 10000f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));   // 上面剩下的都给它
            if (timeline.Length <= 0f) return;
            var rows = timeline.Own.Select(row => (Row: row, Tint: UseColor)).Concat(timeline.Others.Select(row => (Row: row, Tint: row.Falls ? FallColor : CauseColor))).ToList();
            var body = new Rect(all.x, all.y + TickHeight, all.width, all.height - TickHeight);
            float tall = rows.Count * RowHeight, wide = all.width - (tall > body.height ? 14f : 0f), scale = wide / timeline.Length;

            float tick = StepTimeline.TickOf(scale);
            for (float at = 0f; at < timeline.Length; at += tick)
            {
                EditorGUI.DrawRect(new Rect(all.x + at * scale, all.y, 1f, all.height), new Color(0.5f, 0.5f, 0.5f, 0.3f));
                GUI.Label(new Rect(all.x + at * scale + 2f, all.y, 40f, TickHeight), at.ToString(tick < 0.1f ? "0.00" : "0.0"), EditorStyles.miniLabel);
            }
            scroll = GUI.BeginScrollView(body, scroll, new Rect(0f, 0f, wide, tall));
            for (int i = 0; i < rows.Count; i++) DrawUseRow(new Rect(0f, i * RowHeight, wide, RowHeight), rows[i].Row, rows[i].Tint, scale);
            GUI.EndScrollView();

            float hit = all.x + timeline.HitAt * scale;
            for (float y = body.y; timeline.HitAt > 0f && y < body.yMax; y += 6f) EditorGUI.DrawRect(new Rect(hit, y, 1f, 3f), Gold);
            if (timeline.HitAt > 0f) GUI.Label(new Rect(hit - 3f, body.y, 7f, body.height), new GUIContent("", "敲到的时刻：" + timeline.HitAt.ToString("0.00") + " 秒"));

            var bars = new Rect(all.x, all.y, wide, all.height);
            Scrub(bars);
            EditorGUI.DrawRect(new Rect(bars.x + time * scale, bars.y, 1f, bars.height), EditorStyles.label.normal.textColor);
        }

        void DrawUseRow(Rect row, PreviewTimeline.Row item, Color tint, float scale)
        {
            Rect BarAt(PreviewTimeline.Span span) => new Rect(span.Start * scale, row.y + 1f, Mathf.Max(2f, span.Seconds * scale - 1f), row.height - 2f);

            foreach (var span in item.Spans) EditorGUI.DrawRect(BarAt(span), tint);
            string detail = string.Join("\n", item.Spans.Select(span => span.Name + "：" + span.Start.ToString("0.00") + " 秒开始，" + span.Seconds.ToString("0.00") + " 秒"));
            GUI.Label(row, new GUIContent("", detail));
            var name = new GUIContent(item.Name, detail);
            float needs = insideLabel.CalcSize(name).x;
            Rect head = BarAt(item.Spans[0]), tail = BarAt(item.Spans[item.Spans.Count - 1]);
            if (needs <= head.width) GUI.Label(head, name, insideLabel);
            else if (tail.xMax + needs <= row.xMax) GUI.Label(new Rect(tail.xMax, row.y, needs, row.height), name, besideLabel);
            else GUI.Label(new Rect(Mathf.Max(0f, head.x - needs), row.y, needs, row.height), name, besideLabel);
        }
    }
}
