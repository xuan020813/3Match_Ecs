#if UNITY_EDITOR
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>几处可以拖动排先后的列表共用的部分。</summary>
    public static class ListParts
    {
        public static void DrawRowBack(Rect rect, int index, bool active, bool focused, bool line)
        {
            ReorderableList.defaultBehaviours.DrawElementBackground(rect, index, active, focused, true);
            if (line && Event.current.type == EventType.Repaint) EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 1f), new Color(0f, 0f, 0f, 0.25f));
        }

        /// <summary>右下角的加一行、删掉选中的那行。</summary>
        public static void DrawButtons(Rect rect, ReorderableList list, bool canAdd = true)
        {
            using (new EditorGUI.DisabledScope(!canAdd))
                if (GUI.Button(new Rect(rect.xMax - 2f * ButtonSize - 4f, rect.y, ButtonSize, ButtonSize), EditorGUIUtility.IconContent("Toolbar Plus", "|加一行"), EditorStyles.iconButton))
                {
                    list.onAddCallback(list);   // 加的是空行，不照抄上一行
                    list.onChangedCallback?.Invoke(list);
                }
            using (new EditorGUI.DisabledScope(list.index < 0 || list.index >= list.count))
                if (GUI.Button(new Rect(rect.xMax - ButtonSize, rect.y, ButtonSize, ButtonSize), EditorGUIUtility.IconContent("Toolbar Minus", "|删掉选中的一行"), EditorStyles.iconButton))
                {
                    ReorderableList.defaultBehaviours.DoRemoveButton(list);
                    list.onChangedCallback?.Invoke(list);
                }
        }

        const float ButtonSize = 20f;
        /// <summary>两个按钮一共占多宽。</summary>
        public const float ButtonsWidth = 2f * ButtonSize + 4f;
    }
}
#endif
