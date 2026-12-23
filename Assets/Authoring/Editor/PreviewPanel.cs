using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Match3.Authoring.Editor
{
    /// <summary>预览区：左边是舞台，右边选时刻、播放、调速度，下面是时间轴，最后一行固定是「占用该格」。</summary>
    sealed class PreviewPanel : IDisposable
    {
        const float StageSize = 168f, RowHeight = 18f, LabelWidth = 70f, SecondsWidth = 46f;
        const int MostRows = 5;   // 死亡时最多：特效、落下、下落动画、落地动画，再留一行

        PreviewStage stage;
        PieceAsset piece;
        PreviewMoment moment = PreviewMoment.Die;
        PreviewDirection direction;
        Colors color;
        float speed = 1f, time;
        bool playing;
        double last;
        int version;

        public bool Playing => playing;

        public void Dispose()
        {
            stage?.Dispose();
            stage = null;
        }

        public void Draw(PieceAsset target, PieceView prefab)
        {
            if (target.HasBrokenCards) return;
            Refresh(target, prefab);
            Tick();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox, GUILayout.Height(StageSize + 8f)))
            {
                var picture = GUILayoutUtility.GetRect(StageSize, StageSize, GUILayout.Width(StageSize), GUILayout.Height(StageSize));
                if (Event.current.type == EventType.Repaint)
                {
                    stage.Draw(picture);
                    if (time < stage.Held) DrawHeldCell(picture);
                }
                using (new EditorGUILayout.VerticalScope())
                {
                    DrawControls();
                    GUILayout.FlexibleSpace();
                    DrawTimeline(prefab);
                }
            }
        }

        /// <summary>换了棋子、改了预制体上的参数，就重新搭舞台，停在原来那一刻。</summary>
        void Refresh(PieceAsset target, PieceView prefab)
        {
            if (piece != target)
            {
                piece = target;
                time = 0f;
                playing = false;
                Dispose();
            }
            int now = EditorUtility.GetDirtyCount(target) + prefab.GetComponentsInChildren<Component>(true).Where(component => component != null).Sum(EditorUtility.GetDirtyCount);
            if (stage != null && now == version) return;
            version = now;
            Dispose();
            var def = piece.ToDef();
            var colors = ColorsOf(def);
            if (!colors.Contains(color)) color = colors.FirstOrDefault();
            var board = Object.FindAnyObjectByType<BoardView>();   // 打开着游戏场景，就用场景里调过的快慢
            stage = new PreviewStage(prefab, def, board != null ? board.Timing : new BoardTiming(), moment, direction, color,
                colors.Count == 0 ? Colors.None : colors[(colors.IndexOf(color) + 1) % colors.Count]);
            time = Mathf.Min(time, stage.Length);
            stage.Seek(time);
        }

        static List<Colors> ColorsOf(PieceDef def)
            => def.Components.TryGet(out PieceColor options)
                ? Labels.Of(typeof(Colors)).Select(label => (Colors)label.Value).Where(one => (options.Options & one) != 0).ToList()
                : new List<Colors>();

        void Tick()
        {
            if (!playing || Event.current.type != EventType.Repaint) return;
            double now = EditorApplication.timeSinceStartup;
            time = Mathf.Min(time + (float)(now - last) * speed, stage.Length);
            last = now;
            stage.Seek(time);
            if (time >= stage.Length) playing = false;
        }

        void DrawControls()
        {
            EditorGUI.BeginChangeCheck();
            moment = (PreviewMoment)GUILayout.Toolbar((int)moment, Labels.Of(typeof(PreviewMoment)).Select(label => label.Name).ToArray(), EditorStyles.miniButton);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (moment == PreviewMoment.Swap || moment == PreviewMoment.Blocked)
                    direction = (PreviewDirection)EditorGUILayout.Popup((int)direction, Labels.Of(typeof(PreviewDirection)).Select(label => label.Name).ToArray());
                var colors = ColorsOf(piece.ToDef());
                if (colors.Count > 0)
                {
                    var names = Labels.Of(typeof(Colors)).Where(label => colors.Contains((Colors)label.Value)).Select(label => label.Name).ToArray();
                    color = colors[Mathf.Max(0, EditorGUILayout.Popup(colors.IndexOf(color), names))];
                }
            }
            if (EditorGUI.EndChangeCheck())
            {
                time = 0f;
                playing = false;
                version = -1;   // 下次重新搭舞台
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(playing ? "暂停" : "播放", GUILayout.Width(48f)))
                {
                    if (!playing && time >= stage.Length) time = 0f;
                    playing = !playing;
                    last = EditorApplication.timeSinceStartup;
                }
                float labelWidth = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 30f;
                speed = Mathf.Max(0.01f, EditorGUILayout.FloatField(new GUIContent("速度", "只影响预览，1 是游戏里的快慢"), speed, GUILayout.Width(72f)));
                EditorGUIUtility.labelWidth = labelWidth;
                GUILayout.FlexibleSpace();
                GUILayout.Label(time.ToString("0.00") + " / " + stage.Length.ToString("0.00") + " 秒", EditorStyles.miniLabel);
            }
        }

        void DrawTimeline(PieceView prefab)
        {
            int rows = Mathf.Max(MostRows, stage.Spans.Count);
            var all = GUILayoutUtility.GetRect(0f, (rows + 1) * RowHeight, GUILayout.ExpandWidth(true));
            var bars = new Rect(all.x + LabelWidth, all.y, all.width - LabelWidth - SecondsWidth, all.height);
            for (int i = 0; i < stage.Spans.Count; i++)
            {
                var span = stage.Spans[i];
                var row = new Rect(all.x, all.y + i * RowHeight, all.width, RowHeight);
                GUI.Label(row, span.Label, EditorStyles.miniLabel);
                DrawBar(bars, row, span.Start, span.Seconds, new Color(0.35f, 0.58f, 0.88f, 0.85f));
                GUI.Label(new Rect(bars.xMax + 4f, row.y, SecondsWidth, RowHeight), span.Seconds.ToString("0.00"), EditorStyles.miniLabel);
            }

            var last = new Rect(all.x, all.yMax - RowHeight, all.width, RowHeight);
            EditorGUI.DrawRect(new Rect(last.x, last.y - 1f, last.width, 1f), new Color(0.5f, 0.5f, 0.5f, 0.4f));
            DrawHold(prefab, last, bars);
            Scrub(new Rect(bars.x, bars.y, bars.width, bars.height));
            EditorGUI.DrawRect(new Rect(bars.x + bars.width * time / stage.Length, bars.y, 1f, bars.height), EditorStyles.label.normal.textColor);
        }

        /// <summary>占用多久是单独的参数，和特效、动画多长都没有关系。</summary>
        void DrawHold(PieceView prefab, Rect row, Rect bars)
        {
            var data = new SerializedObject(prefab);
            var seconds = data.FindProperty("holdSeconds");
            if (moment == PreviewMoment.Die) DrawBar(bars, row, 0f, seconds.floatValue, new Color(0.93f, 0.65f, 0.20f, 0.9f));
            else GUI.Label(new Rect(bars.x + 4f, row.y, bars.width, row.height), "死亡时才占用", EditorStyles.centeredGreyMiniLabel);

            var label = EditorGUI.BeginProperty(row, new GUIContent("占用该格", "死亡以后，上面的棋子隔多少秒才能掉过这一格"), seconds);
            EditorGUI.BeginChangeCheck();
            GUI.Label(new Rect(row.x, row.y, LabelWidth, row.height), label, EditorStyles.miniBoldLabel);
            float value = EditorGUI.FloatField(new Rect(bars.xMax + 2f, row.y + 1f, SecondsWidth - 2f, row.height - 2f), seconds.floatValue, EditorStyles.miniTextField);
            if (EditorGUI.EndChangeCheck()) seconds.floatValue = Mathf.Max(0f, value);
            EditorGUI.EndProperty();
            data.ApplyModifiedProperties();
        }

        void DrawBar(Rect bars, Rect row, float start, float seconds, Color tint)
        {
            float scale = bars.width / stage.Length;
            EditorGUI.DrawRect(new Rect(bars.x + start * scale, row.y + 4f, Mathf.Max(1f, seconds * scale), RowHeight - 8f), tint);
        }

        /// <summary>在时间轴上点或拖，看那一刻。</summary>
        void Scrub(Rect area)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive);
            var now = Event.current;
            switch (now.GetTypeForControl(id))
            {
                case EventType.MouseDown when area.Contains(now.mousePosition) && now.button == 0:
                    GUIUtility.hotControl = id;
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    now.Use();
                    return;
                default:
                    return;
            }
            playing = false;
            time = Mathf.Clamp01((now.mousePosition.x - area.x) / area.width) * stage.Length;
            stage.Seek(time);
            now.Use();
        }

        /// <summary>还占着的格子描一圈，颜色和时间轴上那一条一样。</summary>
        void DrawHeldCell(Rect picture)
        {
            float cell = picture.width / 3f;
            Handles.DrawSolidRectangleWithOutline(new Rect(picture.center.x - cell / 2f + 1f, picture.center.y - cell / 2f + 1f, cell - 2f, cell - 2f), Color.clear, new Color(0.93f, 0.65f, 0.20f));
        }
    }
}
