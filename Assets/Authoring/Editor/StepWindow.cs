using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>
    /// 动画监视：游戏或试玩在跑的时候，看每一步里谁在什么时候演、在等谁。开着才记，关了就不记。
    /// </summary>
    public sealed class StepWindow : EditorWindow
    {
        const string Title = "动画监视";
        const float DetailHeight = 128f, LookEvery = 0.5f, RepaintEvery = 1f / 30f;

        /// <summary>这三样总是写出来，没有等过也写「没有」。</summary>
        static readonly WaitKind[] Usual = { WaitKind.Cause, WaitKind.Own, WaitKind.Cell };
        static readonly WaitKind[] Rare = { WaitKind.Together, WaitKind.Rest };

        readonly StepRecorder recorder = new StepRecorder();
        readonly StepTimeline timeline = new StepTimeline();
        [SerializeField] bool follow = true;
        [SerializeField] float speed = 1f;
        BoardView board;
        RecordedStep shown;
        bool stopAtNext;   // 播到下一件就停
        float? usual;      // 这里动手之前，游戏本来多快；没有动过就是 null
        bool moving;       // 上次画的时候还在播
        double nextLook, nextRepaint;
        Vector2 detailScroll;
        GUIStyle holding;

        [MenuItem("Match3/动画监视", priority = 2)]
        static void Open() => GetWindow<StepWindow>(Title).minSize = new Vector2(620f, 320f);

        void OnEnable()
        {
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            recorder.Acted += OnActed;
        }

        void OnDisable()
        {
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            recorder.Acted -= OnActed;
            recorder.Follow(null);
            LetGo();
        }

        void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.ExitingPlayMode) return;
            LetGo();
            recorder.Follow(null);
            Repaint();
        }

        /// <summary>整个游戏的快慢，0 是停住。</summary>
        void Run(float pace)
        {
            usual ??= Time.timeScale;
            Time.timeScale = pace;
        }

        /// <summary>改过快慢的，放手之前还原。</summary>
        void LetGo()
        {
            stopAtNext = false;
            if (usual is float before) Time.timeScale = before;
            usual = null;
        }

        // ---- 跟着游戏 ----

        void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            double now = EditorApplication.timeSinceStartup;
            if (board == null && now >= nextLook)
            {
                board = FindAnyObjectByType<BoardView>();
                nextLook = now + LookEvery;
            }
            recorder.Follow(board == null ? null : board.Player);
            recorder.Tick();
            if (speed != 1f && Time.timeScale > 0f && Time.timeScale != speed) Run(speed);   // 试玩的单步、倍速会改它

            var latest = recorder.Steps.LastOrDefault();
            if (latest != shown && (follow || shown == null || !recorder.Steps.Contains(shown))) Show(latest);
            bool moves = shown != null && recorder.TimeOf(shown) != null;
            if (moves ? now < nextRepaint : !moving) return;   // 播完还要再画一次，把线收掉
            moving = moves;
            nextRepaint = now + RepaintEvery;
            Repaint();
        }

        void OnActed()
        {
            if (!stopAtNext) return;
            stopAtNext = false;
            Run(0f);
            Repaint();
        }

        void Show(RecordedStep step)
        {
            shown = step;
            timeline.Reset();
            Repaint();
        }

        // ---- 画 ----

        void OnGUI()
        {
            DrawSteps();
            DrawFilters();
            if (shown == null)
            {
                GUILayout.FlexibleSpace();
                GUILayout.Label("开始游戏或者关卡编辑器的试玩，走一步，这里就会出现它的时间轴。", EditorStyles.centeredGreyMiniLabel);
                GUILayout.FlexibleSpace();
                return;
            }
            timeline.Draw(GUILayoutUtility.GetRect(0f, 10000f, 0f, 10000f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true)), shown, recorder.TimeOf(shown));
            DrawDetail();
        }

        void DrawSteps()
        {
            var steps = (List<RecordedStep>)recorder.Steps;
            int at = steps.IndexOf(shown);
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                using (new EditorGUI.DisabledScope(at <= 0)) if (GUILayout.Button(new GUIContent("‹", "前一步"), EditorStyles.toolbarButton, GUILayout.Width(22f))) Turn(at - 1);
                GUILayout.Label(shown == null ? "还没有走" : shown.Name, EditorStyles.boldLabel, GUILayout.ExpandWidth(false));
                using (new EditorGUI.DisabledScope(at < 0 || at == steps.Count - 1)) if (GUILayout.Button(new GUIContent("›", "后一步"), EditorStyles.toolbarButton, GUILayout.Width(22f))) Turn(at + 1);
                GUILayout.Space(6f);
                GUILayout.Label(shown == null ? "" : shown.Title, EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
                {
                    bool paused = EditorApplication.isPlaying && Time.timeScale == 0f;
                    if (GUILayout.Button(paused ? "继续" : "暂停", EditorStyles.toolbarButton, GUILayout.Width(44f)))
                    {
                        stopAtNext = false;
                        Run(paused ? speed : 0f);
                    }
                    if (GUILayout.Button(new GUIContent("下一件", "播到下一个动画开始就停"), EditorStyles.toolbarButton, GUILayout.Width(52f)))
                    {
                        stopAtNext = true;
                        Run(speed);
                    }
                    GUILayout.Label(new GUIContent("速度", "整个游戏的快慢，1 是平常的。关掉这个窗口就还原"), EditorStyles.miniLabel, GUILayout.ExpandWidth(false));
                    EditorGUI.BeginChangeCheck();
                    float wanted = EditorGUILayout.DelayedFloatField(speed, EditorStyles.toolbarTextField, GUILayout.Width(40f));
                    if (EditorGUI.EndChangeCheck())
                    {
                        speed = Mathf.Clamp(wanted, 0.01f, 10f);
                        if (Time.timeScale > 0f) Run(speed);
                    }
                }
            }

            void Turn(int to)
            {
                follow = to == steps.Count - 1 && follow;
                Show(steps[to]);
            }
        }

        void DrawFilters()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                follow = GUILayout.Toggle(follow, new GUIContent("跟着最新一步", "走了新的一步，就换成看新的"), EditorStyles.toolbarButton, GUILayout.ExpandWidth(false));
                GUILayout.Space(6f);
                timeline.OnlyChain = GUILayout.Toggle(timeline.OnlyChain, new GUIContent("只看选中的链条", "先在下面点一段。拖住它的，和它拖住的，才画出来"), EditorStyles.toolbarButton, GUILayout.ExpandWidth(false));
                timeline.OnlyPiece = GUILayout.Toggle(timeline.OnlyPiece, new GUIContent("只看选中的棋子", "先在下面点一段。只画这一颗在这一步里做的事"), EditorStyles.toolbarButton, GUILayout.ExpandWidth(false));
                GUILayout.FlexibleSpace();
                if (shown != null) GUILayout.Label(new GUIContent("共 " + shown.Length.ToString("0.00") + " 秒", "Ctrl 加滚轮放大时间轴"), EditorStyles.miniLabel, GUILayout.ExpandWidth(false));
            }
        }

        // ---- 选中的那一段 ----

        void DrawDetail()
        {
            holding ??= new GUIStyle(EditorStyles.miniLabel) { fontStyle = FontStyle.Bold, normal = { textColor = EditorGUIUtility.isProSkin ? new Color(0.95f, 0.75f, 0.40f) : new Color(0.55f, 0.34f, 0.02f) } };
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Height(DetailHeight)))
            {
                var clip = timeline.Selected;
                if (clip == null)
                {
                    GUILayout.Label("点一段动画，看它在等什么、又拖住了谁。", EditorStyles.miniLabel);
                    return;
                }
                detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
                GUILayout.Label(shown.DoerOf(clip.Act, clip.Who) + " · " + RecordedStep.NameOf(clip.Act, clip.Who) + " · " + Seconds(clip.Start) + "开始" + (clip.Seconds > 0f ? "，演 " + Seconds(clip.Seconds) : ""), EditorStyles.boldLabel);
                if (shown.Finished && !clip.Played) GUILayout.Label("没有演：轮到它的时候，这颗棋子已经不在了。", EditorStyles.miniLabel);
                if (clip.Plan == null) GUILayout.Label("跟着前一件一起来的，没有另外等什么。", EditorStyles.miniLabel);
                else if (clip.Plan.Waits.Count == 0) GUILayout.Label("什么也没有等，这一步一开始就演。", EditorStyles.miniLabel);
                else
                {
                    foreach (var kind in Usual.Concat(Rare)) DrawWaits(clip.Plan, kind);
                    var path = RecordedStep.Before(clip.Plan);
                    GUILayout.Label(string.Join(" → ", path.Select(act => shown.DoerOf(act.Act, act.Who) + RecordedStep.NameOf(act.Act, act.Who) + " " + Relative(act.At))), EditorStyles.wordWrappedMiniLabel);
                }
                EditorGUILayout.EndScrollView();
            }
        }

        void DrawWaits(PlannedAct act, WaitKind kind)
        {
            var waits = act.Waits.Where(wait => wait.Kind == kind).OrderByDescending(wait => wait.Until).ToList();
            if (waits.Count == 0 && !Usual.Contains(kind)) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("等" + RecordedStep.NameOf(kind), EditorStyles.miniLabel, GUILayout.Width(110f));
                if (waits.Count == 0)
                {
                    GUILayout.Label("没有", EditorStyles.miniLabel);
                    return;
                }
                var last = waits[0];
                GUILayout.Label(shown.DoerOf(last.By.Act, last.By.Who) + RecordedStep.NameOf(last.By.Act, last.By.Who) + (waits.Count > 1 ? "，还有 " + (waits.Count - 1) + " 件更早的" : ""), EditorStyles.miniLabel, GUILayout.Width(260f));
                GUILayout.Label("到 " + Relative(last.Until) + " 秒", EditorStyles.miniLabel, GUILayout.Width(70f));
                if (act.Held is Wait held && held.By == last.By && held.Kind == kind) GUILayout.Label("最晚，由它决定", holding);
                GUILayout.FlexibleSpace();
            }
        }

        string Relative(float time) => (time - shown.Plan.Began).ToString("0.00");

        static string Seconds(float time) => time.ToString("0.00") + " 秒";
    }
}
