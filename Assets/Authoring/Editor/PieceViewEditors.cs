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
        public override void OnInspectorGUI() => Draw(serializedObject);

        /// <param name="hidden">不在这里画的参数。</param>
        internal static void Draw(SerializedObject data, params string[] hidden)
        {
            data.Update();
            var property = data.GetIterator();
            for (bool first = true; property.NextVisible(first); first = false)
            {
                if (property.name == "m_Script" || System.Array.IndexOf(hidden, property.name) >= 0) continue;
                var field = data.targetObject.GetType().GetField(property.name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var with = field?.GetCustomAttribute<OnlyWithAttribute>();
                if (with != null && !((Component)data.targetObject).TryGetComponent(with.Part, out _)) continue;
                var label = new GUIContent(field?.GetCustomAttribute<LabelAttribute>()?.Name ?? property.displayName, property.tooltip);
                if (property.propertyType != SerializedPropertyType.ObjectReference) { EditorGUILayout.PropertyField(property, label, true); continue; }
                var rect = EditorGUILayout.GetControlRect(true, EditorGUI.GetPropertyHeight(property, label));
                Slot.Field(rect, label, property, field?.IsDefined(typeof(CanBeEmptyAttribute)) == true ? Slot.Optional : "");
            }
            data.ApplyModifiedProperties();
        }
    }

    /// <summary>放资源的格子，空着的时候写着该拖什么进来。</summary>
    static class Slot
    {
        public const string Optional = "，可以不填";
        const float PickerWidth = 19f;

        /// <param name="more">接在提示后面的话。</param>
        /// <param name="brief">格子窄，只写可以不填。</param>
        public static void Field(Rect rect, GUIContent label, SerializedProperty property, string more = "", bool brief = false)
        {
            EditorGUI.PropertyField(rect, property, label);
            if (property.objectReferenceValue == null) DrawHint(rect, label, brief ? "可以不填" : HintFor(property.type), more);
        }

        /// <summary>还没有存过的一格，返回现在选的。</summary>
        public static Object Unset(Rect rect, GUIContent label, System.Type type)
        {
            var chosen = EditorGUI.ObjectField(rect, label, null, type, false);
            DrawHint(rect, label, HintFor(type.Name), "");
            return chosen;
        }

        static string HintFor(string type) => type.Contains("Sprite") ? "拖图到这里" : type.Contains("AnimationClip") ? "拖动画到这里" : "拖特效到这里";

        /// <summary>不是哪个参数，由调用的人来存。返回现在选的。</summary>
        public static GameObject Prefab(GUIContent label, GameObject value, string more = "")
        {
            var rect = EditorGUILayout.GetControlRect();
            var chosen = (GameObject)EditorGUI.ObjectField(rect, label, value, typeof(GameObject), false);
            if (value == null) DrawHint(rect, label, HintFor(nameof(GameObject)), more);
            return chosen;
        }

        /// <summary>盖住 Unity 写的 None，右边选资源的小圆圈留着。正拖着东西时不盖，好看清能不能放。</summary>
        static void DrawHint(Rect rect, GUIContent label, string hint, string more)
        {
            if (Event.current.type != EventType.Repaint || DragAndDrop.objectReferences.Length > 0) return;
            if (label.text.Length > 0) rect.xMin += EditorGUIUtility.labelWidth + 2f;
            rect.yMin = rect.yMax - EditorGUIUtility.singleLineHeight;   // 上面可能还有 [Header]
            var text = new GUIContent(hint + more);
            using (new GUI.ClipScope(new Rect(rect.x, rect.y, rect.width - PickerWidth, rect.height)))
                CardStyles.Slot.Draw(new Rect(0f, 0f, rect.width, rect.height), text, false, false, false, false);
        }
    }

    /// <summary>多一栏「主图」，它其实存在子物体上。</summary>
    [CustomEditor(typeof(PieceView))]
    public sealed class PieceViewEditor : PieceViewPartEditor
    {
        public override void OnInspectorGUI()
        {
            var view = (PieceView)target;
            if (view.Main != null) DrawSprite(view.Main, "主图", "");
            base.OnInspectorGUI();
        }

        internal static void DrawSprite(SpriteRenderer renderer, string name, string more)
        {
            var data = new SerializedObject(renderer);
            Slot.Field(EditorGUILayout.GetControlRect(), new GUIContent(name), data.FindProperty("m_Sprite"), more);
            data.ApplyModifiedProperties();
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
            var chosen = Slot.Unset(cell, new GUIContent(label), fieldInfo.FieldType.GetGenericArguments()[0]);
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

    /// <summary>一行：名字，横的一格，竖的一格。</summary>
    [CustomPropertyDrawer(typeof(ByAxis<>))]
    sealed class ByAxisDrawer : PropertyDrawer
    {
        const float LetterWidth = 18f;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            const float Name = 64f;   // 右边要放两格，名字留窄一些
            bool optional = fieldInfo.IsDefined(typeof(CanBeEmptyAttribute), false);
            EditorGUI.LabelField(new Rect(position.x, position.y, Name, position.height), label);
            var row = new Rect(position.x + Name, position.y, position.width - Name, position.height);
            Rows.Field(Rows.Part(row, 0, 2), "横", LetterWidth, property.FindPropertyRelative("horizontal"), optional);
            Rows.Field(Rows.Part(row, 1, 2), "竖", LetterWidth, property.FindPropertyRelative("vertical"), optional);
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
            Slot.Field(new Rect(row.x, row.y, row.width - Speed - 6f, row.height), GUIContent.none, property.FindPropertyRelative("clip"));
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

        public static void Field(Rect rect, string label, float labelWidth, SerializedProperty property, bool optional = false)
        {
            float before = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = labelWidth;
            if (property.propertyType == SerializedPropertyType.ObjectReference) Slot.Field(rect, new GUIContent(label), property, brief: optional);
            else EditorGUI.PropertyField(rect, property, new GUIContent(label));
            EditorGUIUtility.labelWidth = before;
        }
    }
}
