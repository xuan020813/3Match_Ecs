using System.Reflection;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>画面组件的 Inspector：参数用 [Label] 上的名字，其余照 Unity 的来。</summary>
    [CustomEditor(typeof(PieceViewPart), true)]
    public class PieceViewPartEditor : UnityEditor.Editor
    {
        /// <summary>不在这里画的参数。</summary>
        internal string Hidden { get; set; }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var property = serializedObject.GetIterator();
            for (bool first = true; property.NextVisible(first); first = false)
            {
                if (property.name == "m_Script" || property.name == Hidden) continue;
                var label = target.GetType().GetField(property.name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetCustomAttribute<LabelAttribute>();
                EditorGUILayout.PropertyField(property, new GUIContent(label?.Name ?? property.displayName), true);
            }
            serializedObject.ApplyModifiedProperties();
        }
    }

    /// <summary>多一栏「默认图」，也就是主图上的图：没有颜色的棋子靠它显示，列表里的缩略图也是它。</summary>
    [CustomEditor(typeof(PieceView))]
    public sealed class PieceViewEditor : PieceViewPartEditor
    {
        public override void OnInspectorGUI()
        {
            var main = ((PieceView)target).Main;
            if (main != null)
            {
                var renderer = new SerializedObject(main);
                EditorGUILayout.PropertyField(renderer.FindProperty("m_Sprite"), new GUIContent("默认图", "没有「颜色」的棋子就显示这张；有「颜色」的上场时会换掉"));
                renderer.ApplyModifiedProperties();
            }
            base.OnInspectorGUI();
        }
    }

    /// <summary>名字下面，每种颜色一格，一行两格。</summary>
    [CustomPropertyDrawer(typeof(ByColor<>))]
    sealed class ByColorDrawer : PropertyDrawer
    {
        const float LetterWidth = 18f;

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
            => Rows.HeightOf(1 + (Labels.Of(typeof(Colors)).Count + 1) / 2);

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var rows = new Rows(position);
            EditorGUI.LabelField(rows.Next(), label);
            var colors = Labels.Of(typeof(Colors));
            var items = property.FindPropertyRelative("items");
            for (int i = 0; i < colors.Count; i += 2)
            {
                var row = rows.Next();
                for (int j = i; j < i + 2 && j < colors.Count; j++)
                {
                    var cell = Rows.Part(row, j - i, 2);
                    int at = ByColor<Object>.IndexOf((Colors)colors[j].Value);
                    if (at < items.arraySize) Rows.Field(cell, colors[j].Name, LetterWidth, items.GetArrayElementAtIndex(at));
                    else DrawUnset(cell, colors[j].Name, items, at);
                }
            }
        }

        /// <summary>还没有存过这一格。真的填了东西才加长，免得只是打开看看就改动了预制体。</summary>
        void DrawUnset(Rect cell, string label, SerializedProperty items, int at)
        {
            float before = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = LetterWidth;
            var chosen = EditorGUI.ObjectField(cell, label, null, fieldInfo.FieldType.GetGenericArguments()[0], false);
            EditorGUIUtility.labelWidth = before;
            if (chosen == null) return;
            while (items.arraySize <= at)
            {
                items.arraySize++;
                items.GetArrayElementAtIndex(items.arraySize - 1).objectReferenceValue = null;   // Unity 会照抄前一个
            }
            items.GetArrayElementAtIndex(at).objectReferenceValue = chosen;
        }
    }

    /// <summary>一行：动画，速度。</summary>
    [CustomPropertyDrawer(typeof(ViewClip))]
    sealed class ViewClipDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            const float Speed = 74f;
            var row = EditorGUI.PrefixLabel(position, label);
            EditorGUI.PropertyField(new Rect(row.x, row.y, row.width - Speed - 6f, row.height), property.FindPropertyRelative("clip"), GUIContent.none);
            Rows.Field(new Rect(row.xMax - Speed, row.y, Speed, row.height), "速度", 30f, property.FindPropertyRelative("speed"));
        }
    }

    /// <summary>名字和速度一行，下面上下、左右各一行。</summary>
    [CustomPropertyDrawer(typeof(ViewClips4))]
    sealed class ViewClips4Drawer : PropertyDrawer
    {
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) => Rows.HeightOf(3);

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            const float Speed = 74f, Letter = 18f;
            var rows = new Rows(position);
            var row = rows.Next();
            EditorGUI.LabelField(row, label);
            Rows.Field(new Rect(row.xMax - Speed, row.y, Speed, row.height), "速度", 30f, property.FindPropertyRelative("speed"));
            row = rows.Next();
            Rows.Field(Rows.Part(row, 0, 2), "上", Letter, property.FindPropertyRelative("up"));
            Rows.Field(Rows.Part(row, 1, 2), "下", Letter, property.FindPropertyRelative("down"));
            row = rows.Next();
            Rows.Field(Rows.Part(row, 0, 2), "左", Letter, property.FindPropertyRelative("left"));
            Rows.Field(Rows.Part(row, 1, 2), "右", Letter, property.FindPropertyRelative("right"));
        }
    }

    /// <summary>把一块地方分成一行一行、一格一格。</summary>
    struct Rows
    {
        static float Step => EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;
        Rect next;

        public Rows(Rect all) { next = new Rect(all.x, all.y, all.width, EditorGUIUtility.singleLineHeight); }

        public static float HeightOf(int rows) => rows * Step - EditorGUIUtility.standardVerticalSpacing;

        public Rect Next()
        {
            var row = next;
            next.y += Step;
            return row;
        }

        public static Rect Part(Rect row, int index, int count)
        {
            const float Space = 8f;
            float width = (row.width - Space * (count - 1)) / count;
            return new Rect(row.x + index * (width + Space), row.y, width, row.height);
        }

        public static void Field(Rect rect, string label, float labelWidth, SerializedProperty property)
        {
            float before = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = labelWidth;
            EditorGUI.PropertyField(rect, property, new GUIContent(label));
            EditorGUIUtility.labelWidth = before;
        }
    }
}
