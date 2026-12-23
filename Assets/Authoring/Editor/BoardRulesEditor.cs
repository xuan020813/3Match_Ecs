using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>棋盘规则的面板：上面是匹配表，拖动排先后；下面是组合表。</summary>
    [CustomEditor(typeof(BoardRulesAsset))]
    public sealed class BoardRulesEditor : UnityEditor.Editor
    {
        const int Side = 5;   // 形状最多涂 5×5
        const float Line = 20f, CheckWidth = 60f, ProductWidth = 190f, Gap = 8f;
        static readonly Color EmptyDot = new Color(0.5f, 0.5f, 0.5f, 0.25f);

        ReorderableList matches, combines;
        List<PieceAsset> pieces = new List<PieceAsset>();
        string[] names = Array.Empty<string>();
        IReadOnlyList<string> problems = Array.Empty<string>();
        int checkedAt = -1;

        void OnEnable()
        {
            matches = ListOf("matches", 18f, DrawMatchHeader, DrawMatch, index => HeightOf(matches.serializedProperty.GetArrayElementAtIndex(index)), NewMatch);
            combines = ListOf("combines", 0f, null, DrawCombine, _ => Line + 6f, NewCombine);
            Refresh();
            EditorApplication.projectChanged += Refresh;
        }

        void OnDisable() => EditorApplication.projectChanged -= Refresh;

        ReorderableList ListOf(string property, float headerHeight, ReorderableList.HeaderCallbackDelegate header, ReorderableList.ElementCallbackDelegate draw,
            ReorderableList.ElementHeightCallbackDelegate height, Action<SerializedProperty> fill)
            => new ReorderableList(serializedObject, serializedObject.FindProperty(property), true, headerHeight > 0f, true, true)
            {
                showDefaultBackground = false,   // 外面已经有卡片了
                drawElementBackgroundCallback = (rect, index, active, focused) => DrawRowBack(rect, index, active, focused, line: index > 0 || headerHeight > 0f),
                drawFooterCallback = rect => DrawFooter(rect, property == "matches" ? matches : combines),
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

        static void DrawRowBack(Rect rect, int index, bool active, bool focused, bool line)
        {
            ReorderableList.defaultBehaviours.DrawElementBackground(rect, index, active, focused, true);
            if (line && Event.current.type == EventType.Repaint) EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 1f), new Color(0f, 0f, 0f, 0.25f));
        }

        /// <summary>右下角的加一行、删掉选中的那行。</summary>
        static void DrawFooter(Rect rect, ReorderableList list)
        {
            const float Size = 20f;
            if (GUI.Button(new Rect(rect.xMax - 2f * Size - 4f, rect.y, Size, Size), EditorGUIUtility.IconContent("Toolbar Plus", "|加一行"), EditorStyles.iconButton))
                list.onAddCallback(list);   // 加的是空行，不照抄上一行
            using (new EditorGUI.DisabledScope(list.index < 0 || list.index >= list.count))
                if (GUI.Button(new Rect(rect.xMax - Size, rect.y, Size, Size), EditorGUIUtility.IconContent("Toolbar Minus", "|删掉选中的一行"), EditorStyles.iconButton))
                    ReorderableList.defaultBehaviours.DoRemoveButton(list);
        }

        /// <summary>棋子增减或改了名字。</summary>
        void Refresh()
        {
            pieces = PieceLibrary.All();
            // 下拉框里同名的会并成一项，所以重名的带上编号。
            names = pieces.Select(piece => pieces.Count(other => other.DisplayName == piece.DisplayName) > 1 || piece.DisplayName.Length == 0
                ? piece.DisplayName + "（" + piece.name + "）" : piece.DisplayName).ToArray();
            checkedAt = -1;
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            using (new CardScope("匹配", "越靠上越优先", "同色摆成形状就消除。拖左边的把手换先后；一组匹配最多生成一个棋子。")) matches.DoLayoutList();
            using (new CardScope("组合", "谁拖谁都一样", "玩家把两个棋子互换时，两个都消失，在终点生成新的并立即触发。")) combines.DoLayoutList();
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
            row.FindPropertyRelative("trigger").boolValue = false;
        }

        /// <summary>一行里各栏的位置：形状、可旋转、可镜像、生成棋子、立即触发。</summary>
        static Rect[] Columns(Rect row)
        {
            float x = row.x;
            Rect Next(float width)
            {
                var column = new Rect(x, row.y, width, Line);
                x += width + Gap;
                return column;
            }
            return new[] { Next(Side * CardGui.DotStep), Next(CheckWidth), Next(CheckWidth), Next(ProductWidth), Next(CheckWidth) };
        }

        static void DrawMatchHeader(Rect rect)
        {
            const float Handle = 14f;   // 和下面每一行的把手对齐
            var columns = Columns(new Rect(rect.x + Handle, rect.y, rect.width, rect.height));
            string[] titles = { "形状", "可旋转", "可镜像", "生成棋子", "立即触发" };
            for (int i = 0; i < titles.Length; i++) GUI.Label(columns[i], titles[i], EditorStyles.miniLabel);
        }

        void DrawMatch(Rect rect, int index, bool active, bool focused)
        {
            var row = matches.serializedProperty.GetArrayElementAtIndex(index);
            var columns = Columns(new Rect(rect.x, rect.y + 3f, rect.width, rect.height));
            Paint(columns[0], row.FindPropertyRelative("shape"));
            Check(columns[1], row.FindPropertyRelative("rotate"));
            Check(columns[2], row.FindPropertyRelative("mirror"));
            var product = row.FindPropertyRelative("product");
            ChoosePiece(columns[3], product, "不生成，只消除");
            if (IsUnset(product)) GUI.Label(columns[4], "—", EditorStyles.centeredGreyMiniLabel);
            else Check(columns[4], row.FindPropertyRelative("trigger"));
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
                ChoosePiece(new Rect(x, rect.y + 3f, width, Line), row.FindPropertyRelative(name), "（没有选）");
                x += width;
            }
            void Label(string text, float room)
            {
                GUI.Label(new Rect(x, rect.y + 2f, room, Line), text, EditorStyles.centeredGreyMiniLabel);
                x += room;
            }
        }

        // ---- 选棋子 ----

        static bool IsUnset(SerializedProperty piece) => piece.objectReferenceValue == null && piece.objectReferenceInstanceIDValue == 0;

        void ChoosePiece(Rect rect, SerializedProperty property, string nothing)
        {
            int now = IsUnset(property) ? 0 : 1 + pieces.IndexOf(property.objectReferenceValue as PieceAsset);
            var options = names.Prepend(nothing).ToList();
            if (now == 0 && !IsUnset(property)) { now = options.Count; options.Add("（已经删掉）"); }
            int next = EditorGUI.Popup(rect, now, options.ToArray());
            if (next != now) property.objectReferenceValue = next == 0 ? null : pieces[next - 1];
        }
    }
}
