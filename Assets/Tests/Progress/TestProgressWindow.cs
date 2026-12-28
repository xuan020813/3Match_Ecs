using System;
using System.Linq;
using System.Reflection;
using Match3.Authoring;
using Match3.Authoring.Editor;
using UnityEditor;
using UnityEngine;

namespace Match3.Tests.Progress
{
    /// <summary>测试进度：跑到第几项，现在是哪一项，还要多久，哪几项没通过。</summary>
    sealed class TestProgressWindow : EditorWindow
    {
        const float BarHeight = 15f, ThinBar = 6f, RowHeight = 24f, Edge = 10f;
        const float KindWidth = 60f, CountWidth = 68f, TimeWidth = 42f, ResultWidth = 60f, Gap = 10f;

        static Color Green => EditorGUIUtility.isProSkin ? new Color(0.31f, 0.60f, 0.36f) : new Color(0.33f, 0.66f, 0.39f);
        static Color Track => EditorGUIUtility.isProSkin ? new Color(0.165f, 0.165f, 0.165f) : new Color(0.65f, 0.65f, 0.65f);
        static Color GoodText => EditorGUIUtility.isProSkin ? new Color(0.49f, 0.77f, 0.53f) : new Color(0.10f, 0.42f, 0.16f);
        static Color BadText => EditorGUIUtility.isProSkin ? new Color(0.90f, 0.54f, 0.50f) : new Color(0.68f, 0.12f, 0.09f);

        GUIStyle headline, good, bad, link;
        Vector2 scroll;
        bool moving;   // 上次画的时候还在跑

        [MenuItem("Match3/测试进度", priority = 3)]
        static void Open() => GetWindow<TestProgressWindow>("测试进度").minSize = new Vector2(400f, 200f);

        /// <summary>
        /// 马上画一遍。编辑模式的测试会占住整个 Unity，等它自己来画，现在这一项的名字要跑完才看得到。
        /// 马上画的办法没有公开，换了版本找不到时就等它自己来画。
        /// </summary>
        public static void DrawNow()
        {
            foreach (var window in Resources.FindObjectsOfTypeAll<TestProgressWindow>())
                if (repaintNow != null) repaintNow.Invoke(window, null);
                else window.Repaint();
        }

        static readonly MethodInfo repaintNow = typeof(EditorWindow).GetMethod("RepaintImmediately", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null);

        /// <summary>一秒来十次。跑完还要再画一次。</summary>
        void OnInspectorUpdate()
        {
            bool moves = TestProgress.instance.Latest.State == RunState.Running;
            if (moves || moving) Repaint();
            moving = moves;
        }

        void OnGUI()
        {
            headline ??= new GUIStyle(EditorStyles.label) { fontSize = 15 };
            good ??= Tinted(CardStyles.Tip, GoodText);
            bad ??= Tinted(CardStyles.Tip, BadText);
            link ??= new GUIStyle(EditorStyles.label) { normal = { textColor = BadText }, hover = { textColor = BadText }, clipping = TextClipping.Ellipsis };

            var progress = TestProgress.instance;
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset((int)Edge, (int)Edge, 10, 6) });
            DrawLatest(progress);
            GUILayout.Space(10f);
            using (new CardScope("最近一次", "两种各记一次，关掉 Unity 前都在"))
            {
                DrawRow("编辑模式", progress.Edit, line: false);
                DrawRow("场景测试", progress.Play, line: true);
            }
            DrawFailed(progress);
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndScrollView();
        }

        static GUIStyle Tinted(GUIStyle style, Color color) => new GUIStyle(style) { normal = { textColor = color }, hover = { textColor = color } };

        void DrawLatest(TestProgress progress)
        {
            var run = progress.Latest;
            double now = TestProgress.Now;
            var row = EditorGUILayout.GetControlRect(false, 22f);
            var clock = new GUIContent(ProgressText.Clock(run, now, progress.Times));
            float width = EditorStyles.miniLabel.CalcSize(clock).x + 6f;   // 会省略的样式量出来只有省略号那么宽
            GUI.Label(new Rect(row.x, row.y, row.width - width, row.height), ProgressText.Headline(progress.LatestKind, run), headline);
            GUI.Label(new Rect(row.xMax - width, row.y, width, row.height), clock, CardStyles.Note);
            DrawBar(EditorGUILayout.GetControlRect(false, BarHeight), run.Part);

            var below = EditorGUILayout.GetControlRect(false, 18f);
            if (run.State == RunState.Never) GUI.Label(below, "从哪里开始跑都会显示在这里，也可以点「Window → General → Test Runner」。", CardStyles.Tip);
            if (run.Current.Length == 0) return;
            const float Seconds = 56f;
            GUI.Label(new Rect(below.x, below.y, below.width - Seconds, below.height), new GUIContent("现在这一项：" + run.Current, run.Current), CardStyles.Tip);
            GUI.Label(new Rect(below.xMax - Seconds, below.y, Seconds, below.height), run.CurrentElapsed(now).ToString("0.0") + " 秒", CardStyles.Note);
        }

        static void DrawBar(Rect rect, float part)
        {
            EditorGUI.DrawRect(rect, Track);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, Mathf.Round(rect.width * part), rect.height), Green);
        }

        void DrawRow(string kind, TestRun run, bool line)
        {
            var row = EditorGUILayout.GetControlRect(false, RowHeight);
            if (line) EditorGUI.DrawRect(new Rect(row.x, row.y - 1f, row.width, 1f), CardStyles.Divider);
            float right = row.xMax;
            Rect Last(float width)
            {
                right -= width;
                var cell = new Rect(right, row.y, width, row.height);
                right -= Gap;
                return cell;
            }
            var result = run.State == RunState.Done ? run.Failed.Count > 0 ? bad : good : CardStyles.Tip;
            GUI.Label(Last(ResultWidth), ProgressText.Result(run), result);
            Rect time = Last(TimeWidth), count = Last(CountWidth);
            GUI.Label(new Rect(row.x, row.y, KindWidth, row.height), kind);
            float from = row.x + KindWidth + Gap;
            DrawBar(new Rect(from, row.y + (row.height - ThinBar) / 2f, Mathf.Max(0f, right - from), ThinBar), run.Part);
            if (run.State == RunState.Never) return;
            GUI.Label(count, run.Finished + " / " + run.Total, CardStyles.Tip);
            GUI.Label(time, ProgressText.Minutes(run.Elapsed(TestProgress.Now)), CardStyles.Tip);
        }

        void DrawFailed(TestProgress progress)
        {
            var failed = progress.Edit.Failed.Concat(progress.Play.Failed).ToList();
            if (failed.Count == 0) return;
            using (new CardScope("没通过的 " + failed.Count + " 项", "一出错马上列出来，点一下打开那段代码"))
                foreach (var test in failed)
                {
                    var row = EditorGUILayout.GetControlRect(false, 36f);
                    if (test != failed[0]) EditorGUI.DrawRect(new Rect(row.x, row.y - 1f, row.width, 1f), CardStyles.Divider);
                    EditorGUIUtility.AddCursorRect(row, MouseCursor.Link);
                    GUI.Label(new Rect(row.x, row.y + 1f, row.width, 18f), new GUIContent(test.name, test.name), link);
                    GUI.Label(new Rect(row.x, row.y + 18f, row.width, 16f), new GUIContent(test.message, test.message), CardStyles.Tip);
                    if (GUI.Button(row, GUIContent.none, GUIStyle.none)) Show(test);
                }
        }

        void Show(FailedTest test)
        {
            if (TestPlace.Find(test) is (string file, int line)) AssetDatabase.OpenAsset(AssetDatabase.LoadMainAssetAtPath(file), line);
            else ShowNotification(new GUIContent("找不到这一项写在哪里"));
        }
    }
}
