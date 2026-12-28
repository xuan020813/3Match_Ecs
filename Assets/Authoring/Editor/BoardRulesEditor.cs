using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>棋盘规则的面板：匹配表，拖动排先后；替换表，也是；下面是组合表，最下面是胜利秀。</summary>
    [CustomEditor(typeof(BoardRulesAsset))]
    public sealed class BoardRulesEditor : UnityEditor.Editor
    {
        const int Side = 5;   // 形状最多涂 5×5
        const float Line = 20f, CheckWidth = 60f, ProductWidth = 170f, AxisWidth = 58f, ShareWidth = 58f, HeaderHeight = 18f, Gap = 8f;
        static readonly Color EmptyDot = new Color(0.5f, 0.5f, 0.5f, 0.25f);

        ReorderableList matches, replaces, combines, show;
        PieceChooser pieces;
        IReadOnlyList<string> problems = Array.Empty<string>();
        int checkedAt = -1;

        void OnEnable()
        {
            matches = ListOf("matches", HeaderHeight, DrawMatchHeader, DrawMatch, index => HeightOf(matches.serializedProperty.GetArrayElementAtIndex(index)), NewMatch);
            replaces = ListOf("replaces", 0f, null, DrawReplace, _ => Line + 6f, NewReplace);
            combines = ListOf("combines", 0f, null, DrawCombine, _ => Line + 6f, NewCombine);
            show = ListOf("show", HeaderHeight, DrawShowHeader, DrawShow, _ => Line + 6f, NewShow);
            Refresh();
            EditorApplication.projectChanged += Refresh;
        }

        void OnDisable() => EditorApplication.projectChanged -= Refresh;

        ReorderableList ListOf(string property, float headerHeight, ReorderableList.HeaderCallbackDelegate header, ReorderableList.ElementCallbackDelegate draw,
            ReorderableList.ElementHeightCallbackDelegate height, Action<SerializedProperty> fill)
        {
            var made = new ReorderableList(serializedObject, serializedObject.FindProperty(property), true, headerHeight > 0f, true, true)
            {
                showDefaultBackground = false,   // 外面已经有卡片了
                drawElementBackgroundCallback = (rect, index, active, focused) => ListParts.DrawRowBack(rect, index, active, focused, line: index > 0 || headerHeight > 0f),
                headerHeight = headerHeight,
                drawHeaderCallback = header,
                drawElementCallback = draw,
                elementHeightCallback = height,
                onAddCallback = list =>
                {
                    int at = list.serializedProperty.arraySize++;
                    fill(list.serializedProperty.GetArrayElementAtIndex(at));
                    list.index = at;
                },
            };
            made.drawFooterCallback = rect => ListParts.DrawButtons(rect, made);
            return made;
        }

        /// <summary>棋子增减或改了名字。</summary>
        void Refresh()
        {
            pieces = new PieceChooser(PieceLibrary.All());
            checkedAt = -1;
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            using (new CardScope("匹配", "越靠上越优先", "同色摆成形状就消除。拖左边的把手换先后；一组匹配最多生成一个棋子。")) matches.DoLayoutList();
            using (new CardScope("替换", "开局时定下，整局不变", "开局带着这个 key，原来的棋子就全部换成另一种：合成、组合出来的，关卡里摆好的，补充下来的都算。该不该带，由关卡外面判断。几行都符合时，用靠上的。")) replaces.DoLayoutList();
            using (new CardScope("组合", "谁拖谁都一样", "玩家把两个棋子互换时，两个都消失，在终点生成新的并立即触发。")) combines.DoLayoutList();
            using (new CardScope("胜利秀", "过关后，剩下的一步换一颗", "过关时还剩几步，就随机换几颗普通棋子，全部放好以后一起引爆。每一颗照份数抽一种。一行都没有，就没有胜利秀。")) show.DoLayoutList();
            serializedObject.ApplyModifiedProperties();

            int edits = EditorUtility.GetDirtyCount(target);
            if (checkedAt != edits) problems = RulesExport.Problems((BoardRulesAsset)target, out _);
            checkedAt = edits;
            foreach (var problem in problems) EditorGUILayout.HelpBox(problem, MessageType.Error);
        }

        // ---- 匹配表 ----

        static void NewMatch(SerializedProperty row)
        {
            Write(row.FindPropertyRelative("shape"), new bool[Side, Side]);
            row.FindPropertyRelative("rotate").boolValue = true;
            row.FindPropertyRelative("mirror").boolValue = false;
            row.FindPropertyRelative("product").objectReferenceValue = null;
            row.FindPropertyRelative("axis").intValue = 0;
            row.FindPropertyRelative("trigger").boolValue = false;
        }

        /// <summary>一行里各栏的位置：形状、可旋转、可镜像、生成棋子、方向、立即触发。</summary>
        static Rect[] MatchColumns(Rect row) => Columns(row, Side * CardGui.DotStep, CheckWidth, CheckWidth, ProductWidth, AxisWidth, CheckWidth);

        static void DrawMatchHeader(Rect rect) => DrawTitles(rect, MatchColumns, "形状", "可旋转", "可镜像", "生成棋子", "方向", "立即触发");

        static Rect[] Columns(Rect row, params float[] widths)
        {
            float x = row.x;
            return widths.Select(width =>
            {
                var column = new Rect(x, row.y, width, Line);
                x += width + Gap;
                return column;
            }).ToArray();
        }

        static void DrawTitles(Rect rect, Func<Rect, Rect[]> place, params string[] titles)
        {
            const float Handle = 14f;   // 和下面每一行的把手对齐
            var columns = place(new Rect(rect.x + Handle, rect.y, rect.width, rect.height));
            for (int i = 0; i < titles.Length; i++) GUI.Label(columns[i], titles[i], EditorStyles.miniLabel);
        }

        void DrawMatch(Rect rect, int index, bool active, bool focused)
        {
            var row = matches.serializedProperty.GetArrayElementAtIndex(index);
            var columns = MatchColumns(new Rect(rect.x, rect.y + 3f, rect.width, rect.height));
            Paint(columns[0], row.FindPropertyRelative("shape"));
            Check(columns[1], row.FindPropertyRelative("rotate"));
            Check(columns[2], row.FindPropertyRelative("mirror"));
            var product = row.FindPropertyRelative("product");
            pieces.Draw(columns[3], product, "不生成，只消除");
            ChooseAxis(columns[4], row.FindPropertyRelative("axis"), product.objectReferenceValue as PieceAsset);
            if (PieceChooser.IsUnset(product)) Nothing(columns[5]);
            else Check(columns[5], row.FindPropertyRelative("trigger"));
        }

        static void Nothing(Rect rect) => GUI.Label(rect, "—", EditorStyles.centeredGreyMiniLabel);

        /// <summary>生成的棋子分横竖才能选，只列它有的那几种。</summary>
        static void ChooseAxis(Rect rect, SerializedProperty property, PieceAsset product)
        {
            var own = BoardRulesAsset.AxesOf(product);
            if (own == Axes.None) { Nothing(rect); return; }
            var options = Labels.Of(typeof(Axes)).Where(option => (option.Value & (int)own) != 0).Prepend(("随机", 0)).ToList();
            int now = Mathf.Max(0, options.FindIndex(option => option.Item2 == property.intValue));
            int next = EditorGUI.Popup(rect, now, options.Select(option => option.Item1).ToArray());
            if (next != now) property.intValue = options[next].Item2;
        }

        static void Check(Rect rect, SerializedProperty property)
        {
            bool now = EditorGUI.Toggle(new Rect(rect.x + 10f, rect.y, 18f, rect.height), property.boolValue);
            if (now != property.boolValue) property.boolValue = now;
        }

        /// <summary>画到涂了的最后一行，再多留一行空的可以往下涂。</summary>
        static int RowsShown(SerializedProperty shape)
        {
            int last = 0;
            for (int y = 0; y < shape.arraySize && y < Side; y++)
                if (shape.GetArrayElementAtIndex(y).stringValue.Contains('#')) last = y;
            return Mathf.Clamp(last + 2, 2, Side);
        }

        static float HeightOf(SerializedProperty row) => Mathf.Max(Line, RowsShown(row.FindPropertyRelative("shape")) * CardGui.DotStep) + 8f;

        /// <summary>点一格涂上或擦掉。</summary>
        static void Paint(Rect rect, SerializedProperty shape)
        {
            var on = Read(shape);
            int rows = RowsShown(shape);
            var now = Event.current;
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < Side; x++)
                {
                    var dot = CardGui.DotAt(rect, x, y);
                    EditorGUI.DrawRect(dot, on[x, y] ? CardGui.DotColor : EmptyDot);
                    if (now.type != EventType.MouseDown || now.button != 0 || !dot.Contains(now.mousePosition)) continue;
                    on[x, y] = !on[x, y];
                    Write(shape, on);
                    now.Use();
                }
        }

        static bool[,] Read(SerializedProperty shape)
        {
            var on = new bool[Side, Side];
            for (int y = 0; y < shape.arraySize && y < Side; y++)
            {
                string line = shape.GetArrayElementAtIndex(y).stringValue;
                for (int x = 0; x < line.Length && x < Side; x++) on[x, y] = line[x] == '#';
            }
            return on;
        }

        static void Write(SerializedProperty shape, bool[,] on)
        {
            shape.arraySize = Side;
            for (int y = 0; y < Side; y++) shape.GetArrayElementAtIndex(y).stringValue = string.Concat(Enumerable.Range(0, Side).Select(x => on[x, y] ? '#' : '.'));
        }

        // ---- 替换表 ----

        static void NewReplace(SerializedProperty row)
        {
            row.FindPropertyRelative("key").stringValue = "";
            foreach (var name in new[] { "from", "to" }) row.FindPropertyRelative(name).objectReferenceValue = null;
        }

        void DrawReplace(Rect rect, int index, bool active, bool focused)
        {
            const float When = 48f, Then = 26f, Into = 40f;
            var row = replaces.serializedProperty.GetArrayElementAtIndex(index);
            float width = Mathf.Min(150f, (rect.width - When - Then - Into) / 3f), x = rect.x;
            Label("当带有", When);
            var key = row.FindPropertyRelative("key");
            EditorGUI.BeginChangeCheck();
            string next = EditorGUI.DelayedTextField(new Rect(x, rect.y + 3f, width, EditorGUIUtility.singleLineHeight), key.stringValue);
            if (EditorGUI.EndChangeCheck()) key.stringValue = next.Trim();
            x += width;
            Label("时，", Then);
            Choose("from");
            Label("换成", Into);
            Choose("to");

            void Choose(string name)
            {
                pieces.Draw(new Rect(x, rect.y + 3f, width, Line), row.FindPropertyRelative(name), "（没有选）");
                x += width;
            }
            void Label(string text, float room)
            {
                GUI.Label(new Rect(x, rect.y + 2f, room, Line), text, EditorStyles.centeredGreyMiniLabel);
                x += room;
            }
        }

        // ---- 组合表 ----

        static void NewCombine(SerializedProperty row)
        {
            foreach (var name in new[] { "first", "second", "product" }) row.FindPropertyRelative(name).objectReferenceValue = null;
        }

        void DrawCombine(Rect rect, int index, bool active, bool focused)
        {
            const float Sign = 20f;
            var row = combines.serializedProperty.GetArrayElementAtIndex(index);
            float width = Mathf.Min(150f, (rect.width - 2f * Sign - CheckWidth) / 3f), x = rect.x;
            Choose("first");
            Label("＋", Sign);
            Choose("second");
            Label("→", Sign);
            Choose("product");
            Label("立即触发", CheckWidth);

            void Choose(string name)
            {
                pieces.Draw(new Rect(x, rect.y + 3f, width, Line), row.FindPropertyRelative(name), "（没有选）");
                x += width;
            }
            void Label(string text, float room)
            {
                GUI.Label(new Rect(x, rect.y + 2f, room, Line), text, EditorStyles.centeredGreyMiniLabel);
                x += room;
            }
        }

        // ---- 胜利秀 ----

        static void NewShow(SerializedProperty row)
        {
            row.FindPropertyRelative("piece").objectReferenceValue = null;
            row.FindPropertyRelative("axis").intValue = 0;
            row.FindPropertyRelative("share").intValue = 10;
        }

        /// <summary>一行里各栏的位置：棋子、方向、份数、大约占多少。</summary>
        static Rect[] ShowColumns(Rect row) => Columns(row, ProductWidth, AxisWidth, ShareWidth, ShareWidth);

        static void DrawShowHeader(Rect rect) => DrawTitles(rect, ShowColumns, "棋子", "方向", "份数", "大约");

        void DrawShow(Rect rect, int index, bool active, bool focused)
        {
            var rows = show.serializedProperty;
            var row = rows.GetArrayElementAtIndex(index);
            var columns = ShowColumns(new Rect(rect.x, rect.y + 3f, rect.width, rect.height));
            var piece = row.FindPropertyRelative("piece");
            pieces.Draw(columns[0], piece, "（没有选）");
            ChooseAxis(columns[1], row.FindPropertyRelative("axis"), piece.objectReferenceValue as PieceAsset);
            var share = row.FindPropertyRelative("share");
            EditorGUI.BeginChangeCheck();
            int next = EditorGUI.DelayedIntField(new Rect(columns[2].x, columns[2].y, columns[2].width, EditorGUIUtility.singleLineHeight), share.intValue);
            if (EditorGUI.EndChangeCheck()) share.intValue = Mathf.Max(1, next);
            GUI.Label(columns[3], PercentOf(Enumerable.Range(0, rows.arraySize).Select(i => rows.GetArrayElementAtIndex(i).FindPropertyRelative("share").intValue), share.intValue), EditorStyles.miniLabel);
        }

        /// <summary>这么多份大约占百分之几，例如「30%」；不到百分之一的写「不到 1%」。</summary>
        internal static string PercentOf(IEnumerable<int> all, int share)
        {
            double part = share / Math.Max(1d, all.Sum(one => (double)one)) * 100d;
            return part > 0d && part < 1d ? "不到 1%" : Math.Round(part, MidpointRounding.AwayFromZero) + "%";
        }
    }
}
