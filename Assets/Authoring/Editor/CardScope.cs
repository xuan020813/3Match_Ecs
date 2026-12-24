using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>
    /// 棋子窗口里通用的卡片：上面一条标题，下面是内容。数据、画面、棋盘规则都用它。
    /// 折叠时收起内容，只留标题和那句说明；没有说明的就只剩标题。
    /// </summary>
    sealed class CardScope : GUI.Scope
    {
        const float BarHeight = 25f, Inset = 9f, RemoveSize = 18f;

        readonly bool hierarchyMode, hasBody;

        /// <summary>内容要不要画。</summary>
        public bool Open { get; }
        /// <summary>点了右上角的移除。</summary>
        public bool Removed { get; }

        /// <param name="note">标题右边的灰字，放不下就省略，鼠标停上去看全。</param>
        /// <param name="warn">灰字改成黄的，提醒人来处理。</param>
        /// <param name="about">内容的第一行，折叠时也看得到。</param>
        /// <param name="open">现在是不是展开的；空着就是不能折叠。</param>
        /// <param name="remove">移除按钮的提示；空着就没有这个按钮。</param>
        public CardScope(string title, string note = "", string about = "", bool? open = null, string remove = null, bool warn = false)
        {
            hierarchyMode = EditorGUIUtility.hierarchyMode;
            EditorGUIUtility.hierarchyMode = false;   // 在 Unity 自己的 Inspector 里，折叠箭头会往左伸到卡片外面

            var frame = EditorGUILayout.BeginVertical(CardStyles.Frame);
            var bar = GUILayoutUtility.GetRect(0f, BarHeight, GUILayout.ExpandWidth(true));
            // 先看点没点标题，再决定画不画内容；背景用上一次的样子，差一帧看不出来。
            if (Event.current.type == EventType.Repaint) CardStyles.DrawFrame(frame, bar, open != false || about.Length > 0);

            var row = new Rect(bar.x + Inset, bar.y, bar.width - 2f * Inset, bar.height);
            if (remove != null)
            {
                var button = new Rect(bar.xMax - RemoveSize - 5f, bar.y + (bar.height - RemoveSize) / 2f, RemoveSize, RemoveSize);
                Removed = GUI.Button(button, new GUIContent("×", remove), CardStyles.Remove);
                row.xMax = button.x - 4f;
            }
            var name = new GUIContent(title);
            float taken = CardStyles.Title.CalcSize(name).x + (open == null ? 0f : 16f) + 10f;
            if (note.Length > 0) GUI.Label(new Rect(row.x + taken, row.y, Mathf.Max(0f, row.width - taken), row.height), new GUIContent(note, note), warn ? CardStyles.Warning : CardStyles.Note);

            if (open is bool was) Open = EditorGUI.Foldout(new Rect(row.x, row.y + (row.height - 18f) / 2f, row.width, 18f), was, name, true, CardStyles.Fold);
            else
            {
                Open = true;
                GUI.Label(row, name, CardStyles.Title);
            }

            hasBody = Open || about.Length > 0;
            if (!hasBody) return;
            EditorGUILayout.BeginVertical(CardStyles.Body);
            if (about.Length > 0) GUILayout.Label(about, CardStyles.About);
        }

        protected override void CloseScope()
        {
            if (hasBody) EditorGUILayout.EndVertical();
            EditorGUILayout.EndVertical();
            EditorGUIUtility.hierarchyMode = hierarchyMode;
        }

        /// <summary>一整行宽的虚线按钮，用来加一项。返回 true 表示点了，<paramref name="rect"/> 是它的位置，面板从这里弹出来。</summary>
        public static bool AddButton(string text, out Rect rect)
        {
            rect = GUILayoutUtility.GetRect(0f, 28f, CardStyles.Frame, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                CardStyles.DrawDashed(rect);
                CardStyles.Add.Draw(rect, new GUIContent("＋ " + text), 0);
            }
            EditorGUIUtility.AddCursorRect(rect, MouseCursor.Link);
            return GUI.Button(rect, GUIContent.none, GUIStyle.none);
        }
    }
}
