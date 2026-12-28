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
    /// <summary>
    /// 预览区：左边是能直接上手玩的棋盘，右边是刚才那个手势的时间轴，最后一行固定是「占用该格」。
    /// 从棋子列表拖上来的只作参考，能改的始终只有本棋子。试道具也用它，不同的地方在 PreviewPanel.Booster.cs。
    /// </summary>
    sealed partial class PreviewPanel : IDisposable
    {
        const float StageSize = 270f, RowHeight = 18f, LabelWidth = 84f, SecondsWidth = 34f;
        const int LargestBoard = 20;

        /// <summary>点一下做什么：第一个是销毁，后面是每一种伤害。</summary>
        static readonly (string Name, int Value)[] Clicks = Labels.Of(typeof(DamageKinds)).Prepend(("销毁", (int)DamageKinds.None)).ToArray();

        static readonly Color OwnColor = new Color(0.35f, 0.58f, 0.88f), OtherColor = new Color(0.66f, 0.55f, 0.84f), HoldColor = new Color(0.93f, 0.65f, 0.20f);

        readonly PieceEdits edits;
        readonly List<PreviewMove> done = new List<PreviewMove>();
        PreviewMove? gesture;   // 时间轴上的这一个
        PreviewStage stage;
        PieceAsset piece;
        int width = 5, height = 5, version;
        float speed = 1f, time;
        bool playing;
        double lastTick;
        int click;   // Clicks 里的第几个
        readonly HashSet<string> keys = new HashSet<string>();   // 开局带着的
        int pressed = -1, hovered = -1, landing = -1;
        Vector2 scroll;
        GUIStyle ownLabel, otherLabel, holdLabel, spanLabel;

        public PreviewPanel(PieceEdits edits) { this.edits = edits; }

        public bool Playing => playing && stage != null;   // 换去看别的了，就不用再重画

        public void Dispose()
        {
            stage?.Dispose();
            stage = null;
        }

        public void Draw(PieceAsset target, PieceView prefab)
        {
            if (target.HasBrokenCards) return;
            Refresh(target);
            Draw(HandleBoard, DrawBoard, () =>
            {
                DrawControls();
                DrawTimeline(prefab);
            });
        }

        /// <param name="handle">棋盘上的鼠标怎么算。</param>
        /// <param name="paint">棋盘上画什么。</param>
        /// <param name="beside">棋盘右边是什么。</param>
        void Draw(Action<Rect, float> handle, Action<Rect, float> paint, Action beside)
        {
            Tick();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox, GUILayout.Height(StageSize + 8f)))
            {
                float cell = StageSize / Mathf.Max(width, height);
                var picture = GUILayoutUtility.GetRect(cell * width, cell * height, GUILayout.Width(cell * width), GUILayout.Height(cell * height));
                handle(picture, cell);
                if (Event.current.type == EventType.Repaint) paint(picture, cell);
                GUILayout.Space(4f);
                using (new EditorGUILayout.VerticalScope()) beside();
            }
        }

        /// <summary>换了棋子就从头来；改了数据或预制体，就照原来的手势重演，停在原来那一刻。</summary>
        void Refresh(PieceAsset target)
        {
            if (piece != target)
            {
                piece = target;
                Clear();
            }
            Rebuild(edits.VersionOf(target), timing => new PreviewStage(piece, width, height, timing, keys));
        }

        /// <param name="now">改过几次，没有变就不用重搭。</param>
        void Rebuild(int now, Func<BoardTiming, PreviewStage> make)
        {
            if (RulesExport.Asset != null) now += EditorUtility.GetDirtyCount(RulesExport.Asset);
            if (stage != null && now == version) return;
            version = now;
            Dispose();
            var board = Object.FindAnyObjectByType<BoardView>();   // 打开着游戏场景，就用场景里调过的快慢
            stage = make(board != null ? board.Timing : new BoardTiming());
            stage.Show(done, gesture);
            time = Mathf.Min(time, stage.Timeline.Length);
            stage.Seek(time);
        }

        /// <summary>棋盘上只留本棋子。</summary>
        void Clear()
        {
            done.Clear();
            gesture = null;
            time = 0f;
            playing = false;
            Dispose();
        }

        void Tick()
        {
            if (!playing || Event.current.type != EventType.Repaint) return;
            double now = EditorApplication.timeSinceStartup;
            time = Mathf.Min(time + (float)(now - lastTick) * speed, stage.Timeline.Length);
            lastTick = now;
            stage.Seek(time);
            if (time >= stage.Timeline.Length) playing = false;
        }

        void Play()
        {
            if (time >= stage.Timeline.Length) time = 0f;
            playing = stage.Timeline.Length > 0f;
            lastTick = EditorApplication.timeSinceStartup;
        }

        // ---- 手势 ----

        /// <summary>时间轴停在开头，手势就还没有做，下一个会顶替它。什么也没播的手势一放下就算做完，比如正好放在落点上。</summary>
        bool GestureDone => gesture != null && (time > 0f || stage.Timeline.Length <= 0f);

        /// <summary>眼前的局面是做完哪些事以后的。</summary>
        IEnumerable<PreviewMove> DoneSoFar => GestureDone ? done.Append(gesture.Value) : done;

        void KeepGesture()
        {
            if (GestureDone) done.Add(gesture.Value);
            gesture = null;
        }

        void Do(PreviewMove move)
        {
            KeepGesture();
            gesture = move;
            time = 0f;
            stage.Show(done, gesture);
            Play();
        }

        void HandleBoard(Rect picture, float cell)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive);
            var now = Event.current;
            bool inside = picture.Contains(now.mousePosition);
            int under = CellUnder(picture, cell);
            switch (now.GetTypeForControl(id))
            {
                case EventType.MouseDown when inside && now.button == 0:
                    GUIUtility.hotControl = id;
                    GUIUtility.keyboardControl = 0;
                    pressed = stage.PieceAt(stage.Replay(DoneSoFar), under) != null ? under : -1;
                    now.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    if (pressed >= 0 && under >= 0 && Adjacent(pressed, under))
                    {
                        Do(PreviewMove.Swap(pressed, under));
                        pressed = -1;
                    }
                    now.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    if (pressed >= 0 && under == pressed) Do(click == 0 ? PreviewMove.Destroy(pressed) : PreviewMove.Hit(pressed, (DamageKinds)Clicks[click].Value));
                    pressed = -1;
                    now.Use();
                    break;
                case EventType.ScrollWheel when inside:
                    Turn(under, now.delta.y > 0f ? 1 : -1);
                    now.Use();
                    break;
                case EventType.DragUpdated when inside:
                case EventType.DragPerform when inside:
                    var dragged = DragAndDrop.objectReferences.OfType<PieceAsset>().FirstOrDefault();
                    if (dragged == null) break;
                    if (hovered != under)
                    {
                        hovered = under;
                        landing = stage.LandingOf(DoneSoFar, dragged, under, NextLook(dragged, under));
                    }
                    DragAndDrop.visualMode = landing >= 0 ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
                    if (now.type == EventType.DragPerform && landing >= 0)
                    {
                        DragAndDrop.AcceptDrag();
                        Do(PreviewMove.Place(dragged, under, NextLook(dragged, under)));
                    }
                    if (now.type == EventType.DragPerform) hovered = landing = -1;
                    now.Use();
                    break;
                case EventType.DragUpdated:
                case EventType.DragExited:
                    hovered = landing = -1;
                    break;
            }
        }

        /// <summary>鼠标指着哪一格，不在棋盘上是 −1。</summary>
        int CellUnder(Rect picture, float cell)
        {
            var at = Event.current.mousePosition;
            return picture.Contains(at) ? Mathf.Min((int)((at.y - picture.y) / cell), height - 1) * width + Mathf.Min((int)((at.x - picture.x) / cell), width - 1) : -1;
        }

        bool Adjacent(int a, int b) => Mathf.Abs(a % width - b % width) + Mathf.Abs(a / width - b / width) == 1;

        /// <summary>新放的棋子轮着用各种颜色和方向，免得一放上去就连成线。朝那边放不下的跳过。</summary>
        Traits NextLook(PieceAsset placed, int cell)
        {
            var looks = stage.LooksOf(placed);
            int first = DoneSoFar.Count(move => move.Kind == PreviewMove.Kinds.Place) + 1;
            return Enumerable.Range(first, looks.Count).Select(i => looks[i % looks.Count]).FirstOrDefault(look => stage.LandingOf(DoneSoFar, placed, cell, look) >= 0);
        }

        /// <summary>滚轮：换成下一种颜色、方向，朝那边放不下的跳过。</summary>
        void Turn(int cell, int step)
        {
            var sandbox = stage.Replay(DoneSoFar);
            var target = stage.PieceAt(sandbox, cell);
            if (target == null) return;
            var looks = stage.LooksOf(target);
            if (looks.Count < 2) return;
            var entity = sandbox.State.Board.TopOrGround(cell);
            cell = sandbox.State.World.Get<Unit>(entity).Cell;   // 占多格的，转了以后指着的那一格不一定还是它
            int at = looks.IndexOf(Traits.Of(sandbox.State.World, entity));
            var fitting = Enumerable.Range(1, looks.Count - 1).Select(i => looks[((at + step * i) % looks.Count + looks.Count) % looks.Count]).Where(look => sandbox.Change(cell, look)).Take(1).ToList();
            if (fitting.Count == 0) return;
            var next = PreviewMove.Change(cell, fitting[0]);
            KeepGesture();
            if (done.Count > 0 && done[done.Count - 1].Kind == PreviewMove.Kinds.Change && done[done.Count - 1].Cell == cell) done.RemoveAt(done.Count - 1);
            done.Add(next);
            time = 0f;
            playing = false;
            stage.Show(done, null);
        }

        // ---- 画 ----

        void DrawBoard(Rect picture, float cell)
        {
            stage.Draw(picture);
            float dot = Mathf.Clamp(cell * 0.12f, 2.5f, 7f);
            foreach (var corner in stage.Others)
            {
                var center = new Vector3(picture.x + (corner.x + 0.36f) * cell, picture.y + (corner.y - 0.36f) * cell);
                if (!picture.Contains(center)) continue;
                Handles.color = new Color(0.13f, 0.17f, 0.28f);
                Handles.DrawSolidDisc(center, Vector3.forward, dot + 1f);
                Handles.color = OtherColor;
                Handles.DrawSolidDisc(center, Vector3.forward, dot);
            }
            Handles.color = Color.white;   // 下面的颜色会和它相乘
            if (stage.FocusArea is Rect own)
                Handles.DrawSolidRectangleWithOutline(new Rect(picture.x + own.x * cell + 1f, picture.y + own.y * cell + 1f, own.width * cell - 2f, own.height * cell - 2f), Color.clear, OwnColor);
            if (stage.HeldCell >= 0) Outline(stage.HeldCell, HoldColor);
            if (hovered < 0) return;
            if (landing >= 0 && landing != hovered) Outline(landing, new Color(OtherColor.r, OtherColor.g, OtherColor.b, 0.6f));
            Outline(hovered, landing >= 0 ? OtherColor : new Color(0.85f, 0.30f, 0.28f));

            void Outline(int at, Color tint)
                => Handles.DrawSolidRectangleWithOutline(new Rect(picture.x + at % width * cell + 1f, picture.y + at / width * cell + 1f, cell - 2f, cell - 2f), new Color(tint.r, tint.g, tint.b, 0.12f), tint);
        }

        void DrawControls()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawPlayback("棋盘上只留本棋子");
                GUILayout.FlexibleSpace();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                Label(new GUIContent("棋盘", "几列、几行。改了会重置棋盘；格子越少，看得越大"));
                EditorGUI.BeginChangeCheck();
                int columns = EditorGUILayout.DelayedIntField(width, GUILayout.Width(32f));
                Label(new GUIContent("×"));
                int rows = EditorGUILayout.DelayedIntField(height, GUILayout.Width(32f));
                if (EditorGUI.EndChangeCheck())
                {
                    width = Mathf.Clamp(columns, 1, LargestBoard);
                    height = Mathf.Clamp(rows, 1, LargestBoard);
                    Clear();
                    GUIUtility.ExitGUI();
                }
                GUILayout.FlexibleSpace();
                DrawTime();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                Label(new GUIContent("点击", "点棋盘上的棋子会做什么。选一种伤害，就对那一格造成 1 点这种伤害，不带颜色，也不波及旁边"));
                click = GUILayout.Toolbar(click, Clicks.Select(option => option.Name).ToArray(), EditorStyles.miniButton, GUILayout.MaxWidth(Clicks.Length * 46f));
                GUILayout.FlexibleSpace();
            }
            DrawKeys();
            GUILayout.Label(stage.Timeline.Title, EditorStyles.wordWrappedLabel);
        }

        /// <summary>重置、重播、速度。</summary>
        /// <param name="reset">重置以后棋盘上是什么。</param>
        void DrawPlayback(string reset)
        {
            if (GUILayout.Button(new GUIContent("重置", reset), GUILayout.Width(48f)))
            {
                Clear();
                GUIUtility.ExitGUI();
            }
            using (new EditorGUI.DisabledScope(stage.Timeline.Length <= 0f))
                if (GUILayout.Button(playing ? "暂停" : "重播", GUILayout.Width(48f)))
                {
                    if (playing) playing = false;
                    else Play();
                }
            Label(new GUIContent("速度", "只影响预览，1 是游戏里的快慢"));
            speed = Mathf.Max(0.01f, EditorGUILayout.FloatField(speed, GUILayout.Width(40f)));
        }

        void DrawTime() => GUILayout.Label(time.ToString("0.00") + " / " + stage.Timeline.Length.ToString("0.00") + " 秒", EditorStyles.miniLabel, GUILayout.ExpandWidth(false));

        static void Label(GUIContent text) => GUILayout.Label(text, GUILayout.ExpandWidth(false));

        /// <summary>替换表里有几个 key 就列几个，勾上就是开局带着它。</summary>
        void DrawKeys()
        {
            var used = RulesExport.Asset == null ? new List<string>() : RulesExport.Asset.Replaces.Select(row => row.key).Where(key => key.Length > 0).Distinct().ToList();
            if (used.Count == 0) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("开局带有", "棋盘规则的「替换」照它换棋子。只管合成、组合出来的，自己拖上来的不换"), GUILayout.ExpandWidth(false));
                foreach (var key in used)
                {
                    if (GUILayout.Toggle(keys.Contains(key), key, GUILayout.ExpandWidth(false)) == keys.Contains(key)) continue;
                    if (!keys.Remove(key)) keys.Add(key);
                    Dispose();   // 换一局，照原来的手势重演
                    GUIUtility.ExitGUI();
                }
                GUILayout.FlexibleSpace();
            }
        }

        void DrawTimeline(PieceView prefab)
        {
            PrepareStyles();
            var timeline = stage.Timeline;
            var all = GUILayoutUtility.GetRect(0f, 10000f, RowHeight * 4f, 10000f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));   // 上面剩下的都给它
            var last = new Rect(all.x, all.yMax - RowHeight, all.width, RowHeight);
            var body = new Rect(all.x, all.y, all.width, all.height - RowHeight - 3f);

            int rows = (timeline.Own.Count > 0 ? timeline.Own.Count + 1 : 0) + timeline.Others.Count;
            float contentHeight = rows * RowHeight;
            bool scrolls = contentHeight > body.height;
            float rowWidth = all.width - (scrolls ? 14f : 0f);
            var bars = new Rect(all.x + LabelWidth, all.y, Mathf.Max(1f, rowWidth - LabelWidth - SecondsWidth), all.height);

            if (rows == 0) DrawHint(body);
            scroll = GUI.BeginScrollView(body, scroll, new Rect(0f, 0f, rowWidth, contentHeight));
            float y = 0f;
            if (timeline.Own.Count > 0) GUI.Label(NextRow(), "本棋子", ownLabel);
            foreach (var row in timeline.Own) DrawRow(NextRow(), row, "  " + row.Name, EditorStyles.miniLabel, OwnColor, named: false);
            if (timeline.Own.Count > 0 && timeline.Others.Count > 0) EditorGUI.DrawRect(new Rect(0f, y, rowWidth, 1f), new Color(0.5f, 0.5f, 0.5f, 0.4f));
            foreach (var row in timeline.Others) DrawRow(NextRow(), row, row.Name, otherLabel, OtherColor, named: true);
            GUI.EndScrollView();

            EditorGUI.DrawRect(new Rect(last.x, last.y - 2f, last.width, 1f), new Color(0.5f, 0.5f, 0.5f, 0.4f));
            DrawHold(prefab, last, bars);
            if (timeline.Length <= 0f) return;
            Scrub(bars);
            EditorGUI.DrawRect(new Rect(bars.x + bars.width * time / timeline.Length, bars.y, 1f, bars.height), EditorStyles.label.normal.textColor);

            Rect NextRow()
            {
                var row = new Rect(0f, y, rowWidth, RowHeight);
                y += RowHeight;
                return row;
            }
            void DrawRow(Rect row, PreviewTimeline.Row item, string label, GUIStyle style, Color tint, bool named)
            {
                string detail = string.Join("\n", item.Spans.Select(span => span.Name + "：" + span.Start.ToString("0.00") + " 秒开始，" + span.Seconds.ToString("0.00") + " 秒"));
                GUI.Label(row, new GUIContent(label, detail), style);
                foreach (var span in item.Spans)
                {
                    var bar = BarOf(row, bars.x - all.x, bars.width, span.Start, span.Seconds);
                    EditorGUI.DrawRect(bar, tint);
                    if (named && bar.width > 24f) GUI.Label(bar, span.Name, spanLabel);
                }
                GUI.Label(new Rect(bars.x - all.x + bars.width + 4f, row.y, SecondsWidth, RowHeight), item.Seconds.ToString("0.00"), EditorStyles.miniLabel);
            }
        }

        void DrawHint(Rect body)
        {
            string hint = !stage.FocusFits ? "棋盘太小，放不下这个棋子。"
                : !stage.FocusAlive ? "本棋子已经没了。点「重置」，或从最左边再拖一个上来。"
                : "从最左边把棋子拖上来，它只作参考。\n拖向旁边是交换，拖向空格是换不动。\n点一下是销毁，也可以在上面选一种伤害来打。\n滚轮换颜色、横竖。";
            GUI.Label(body, hint, EditorStyles.wordWrappedMiniLabel);
        }

        /// <summary>占用多久是单独的参数，和特效、动画多长都没有关系。</summary>
        void DrawHold(PieceView prefab, Rect row, Rect bars)
        {
            var data = new SerializedObject(prefab);
            var seconds = data.FindProperty("holdSeconds");
            var timeline = stage.Timeline;
            if (!stage.FocusHolds) GUI.Label(new Rect(bars.x, row.y, bars.width, row.height), "地面层不占位置，用不着", EditorStyles.centeredGreyMiniLabel);
            else if (timeline.DiedAt >= 0f)
            {
                var bar = BarOf(row, bars.x, bars.width, timeline.DiedAt, timeline.HoldSeconds);
                EditorGUI.DrawRect(bar, HoldColor);
                for (float y = bars.y; y < bar.y; y += 6f) EditorGUI.DrawRect(new Rect(bar.xMax - 1f, y, 1f, 3f), HoldColor);   // 从这一刻起，上面的可以掉下来
            }
            else GUI.Label(new Rect(bars.x, row.y, bars.width, row.height), "死亡时才占用", EditorStyles.centeredGreyMiniLabel);

            var label = EditorGUI.BeginProperty(row, new GUIContent("占用该格", "死亡以后，上面的棋子隔多少秒才能掉过这一格"), seconds);
            EditorGUI.BeginChangeCheck();
            GUI.Label(new Rect(row.x, row.y, LabelWidth, row.height), label, holdLabel);
            float value = EditorGUI.FloatField(new Rect(row.xMax - SecondsWidth, row.y + 1f, SecondsWidth, row.height - 2f), seconds.floatValue, EditorStyles.miniTextField);
            if (EditorGUI.EndChangeCheck()) seconds.floatValue = Mathf.Max(0f, value);
            EditorGUI.EndProperty();
            data.ApplyModifiedProperties();
        }

        Rect BarOf(Rect row, float x, float barsWidth, float start, float seconds)
        {
            float scale = barsWidth / stage.Timeline.Length;
            return new Rect(x + start * scale, row.y + 3f, Mathf.Max(1f, seconds * scale - 1f), RowHeight - 6f);   // 留一条缝，挨着的两段分得开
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
            time = Mathf.Clamp01((now.mousePosition.x - area.x) / area.width) * stage.Timeline.Length;
            stage.Seek(time);
            now.Use();
        }

        void PrepareStyles()
        {
            if (ownLabel != null) return;
            bool dark = EditorGUIUtility.isProSkin;
            ownLabel = Tinted(EditorStyles.miniLabel, dark ? new Color(0.56f, 0.74f, 0.96f) : new Color(0.10f, 0.35f, 0.66f));
            otherLabel = Tinted(EditorStyles.miniLabel, dark ? new Color(0.79f, 0.70f, 0.92f) : new Color(0.40f, 0.26f, 0.62f));
            holdLabel = Tinted(EditorStyles.miniLabel, dark ? new Color(0.95f, 0.75f, 0.40f) : new Color(0.55f, 0.34f, 0.02f));
            spanLabel = Tinted(EditorStyles.miniLabel, new Color(0.15f, 0.13f, 0.36f));
            spanLabel.alignment = TextAnchor.MiddleCenter;
            spanLabel.padding = new RectOffset();
            spanLabel.fontSize = 9;
            besideLabel = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(4, 4, 0, 0) };
            insideLabel = Tinted(besideLabel, new Color(0.93f, 0.92f, 0.88f));

            GUIStyle Tinted(GUIStyle from, Color color)
            {
                var style = new GUIStyle(from);
                style.normal.textColor = style.hover.textColor = color;
                return style;
            }
        }
    }
}
