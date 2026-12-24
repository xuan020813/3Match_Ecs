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

        /// <summary>
        /// 放外观的格子：除了预制体，图也能拖进来。返回现在选的，图还是图，由调用的人去做成外观。
        /// </summary>
        public static Object Look(Rect rect, GameObject value)
        {
            var dragged = DragAndDrop.objectReferences.Length == 1 ? DragAndDrop.objectReferences[0] : null;
            var now = Event.current;
            if ((now.type == EventType.DragUpdated || now.type == EventType.DragPerform) && (dragged is Sprite || dragged is Texture2D) && rect.Contains(now.mousePosition))
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                bool dropped = now.type == EventType.DragPerform;
                if (dropped) DragAndDrop.AcceptDrag();
                now.Use();
                return dropped ? dragged : value;
            }
            var chosen = EditorGUI.ObjectField(rect, value, typeof(GameObject), false);
            if (value == null) DrawHint(rect, GUIContent.none, "拖图或特效到这里", "");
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

    [CustomEditor(typeof(PieceView))]
    public sealed class PieceViewEditor : PieceViewPartEditor { }

    [CustomEditor(typeof(PieceLook))]
    public sealed class PieceLookEditor : PieceViewPartEditor { }

    [CustomEditor(typeof(ColorSlot))]
    public sealed class ColorSlotEditor : PieceViewPartEditor { }

    [CustomEditor(typeof(GoalTag))]
    public sealed class GoalTagEditor : PieceViewPartEditor { }

    [CustomEditor(typeof(SpriteNumber))]
    public sealed class SpriteNumberEditor : PieceViewPartEditor { }

    [CustomEditor(typeof(JoinedPicture))]
    public sealed class JoinedPictureEditor : PieceViewPartEditor { }

    [CustomEditor(typeof(FxShake))]
    public sealed class FxShakeEditor : PieceViewPartEditor { }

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

    /// <summary>两行：剩几点血，特效，偏多少；哪种颜色，跟不跟着走。</summary>
    [CustomPropertyDrawer(typeof(HurtView.Row))]
    sealed class HurtRowDrawer : PropertyDrawer
    {
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) => Rows.HeightOf(2);

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            const float Left = 52f, Gap = 6f;
            var rows = new Rows(position);
            var first = rows.Next();
            Rows.Field(new Rect(first.x, first.y, Left, first.height), "剩", 18f, property.FindPropertyRelative("left"));
            Rows.Placed(new Rect(first.x + Left + Gap, first.y, first.width - Left - Gap, first.height), property);
            var second = rows.Next();
            second.xMin += Left + Gap;
            Rows.Field(Rows.Part(second, 0, 2), "只在颜色", 52f, property.FindPropertyRelative("color"));
            Rows.Field(Rows.Part(second, 1, 2), "跟着棋子走", 66f, property.FindPropertyRelative("follows"));
        }
    }

    /// <summary>三行：特效，偏多少；哪个朝向，哪种颜色；哪边没有连着，整片几格。</summary>
    [CustomPropertyDrawer(typeof(DeathView.Row))]
    sealed class DeathRowDrawer : PropertyDrawer
    {
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) => Rows.HeightOf(3);

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var rows = new Rows(position);
            Rows.Placed(rows.Next(), property);
            var second = rows.Next();
            Rows.Field(Rows.Part(second, 0, 2), "只在朝向", 52f, property.FindPropertyRelative("direction"));
            Rows.Field(Rows.Part(second, 1, 2), "只在颜色", 52f, property.FindPropertyRelative("color"));
            var third = rows.Next();
            Rows.Field(Rows.Part(third, 0, 2), "没连着的边", 66f, property.FindPropertyRelative("open"));
            Rows.Field(Rows.Part(third, 1, 2), "整片几格", 52f, property.FindPropertyRelative("whole"));
        }
    }

    /// <summary>一行：从哪边转到哪边，动画。</summary>
    [CustomPropertyDrawer(typeof(MoveView.Turn))]
    sealed class TurnDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var row = new Rows(position).Next();
            Rows.Field(Rows.Part(row, 0, 3), "从", 18f, property.FindPropertyRelative("from"));
            Rows.Field(Rows.Part(row, 1, 3), "到", 18f, property.FindPropertyRelative("to"));
            Rows.Field(Rows.Part(row, 2, 3), "播", 18f, property.FindPropertyRelative("clip"));
        }
    }

    /// <summary>一行：什么时候，特效。</summary>
    [CustomPropertyDrawer(typeof(ChangeView.Row))]
    sealed class ChangeRowDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.PropertyField(Rows.Part(position, 0, 2), property.FindPropertyRelative("when"), GUIContent.none);
            Slot.Field(Rows.Part(position, 1, 2), GUIContent.none, property.FindPropertyRelative("fx"));
        }
    }

    /// <summary>一行：特效，第几秒。</summary>
    [CustomPropertyDrawer(typeof(TurnView.Cue))]
    sealed class TurnCueDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            const float At = 84f;
            Slot.Field(new Rect(position.x, position.y, position.width - At - 6f, position.height), GUIContent.none, property.FindPropertyRelative("fx"));
            Rows.Field(new Rect(position.xMax - At, position.y, At, position.height), "第几秒", 42f, property.FindPropertyRelative("at"));
        }
    }

    /// <summary>名字下面，上下、左右各一行。</summary>
    [CustomPropertyDrawer(typeof(BySide<>))]
    sealed class BySideDrawer : PropertyDrawer
    {
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) => Rows.HeightOf(3);

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            const float Letter = 18f;
            var rows = new Rows(position);
            EditorGUI.LabelField(rows.Next(), label);
            var row = rows.Next();
            Rows.Field(Rows.Part(row, 0, 2), "上", Letter, property.FindPropertyRelative("up"), optional: true);
            Rows.Field(Rows.Part(row, 1, 2), "下", Letter, property.FindPropertyRelative("down"), optional: true);
            row = rows.Next();
            Rows.Field(Rows.Part(row, 0, 2), "左", Letter, property.FindPropertyRelative("left"), optional: true);
            Rows.Field(Rows.Part(row, 1, 2), "右", Letter, property.FindPropertyRelative("right"), optional: true);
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

        /// <summary>特效，和离正中多远。</summary>
        public static void Placed(Rect rect, SerializedProperty property)
        {
            const float Offset = 108f;
            var offset = property.FindPropertyRelative("offset");
            Slot.Field(new Rect(rect.x, rect.y, rect.width - Offset - 6f, rect.height), GUIContent.none, property.FindPropertyRelative("fx"));
            var place = new Rect(rect.xMax - Offset, rect.y, Offset, rect.height);
            Field(Part(place, 0, 2), "右", 18f, offset.FindPropertyRelative("x"));
            Field(Part(place, 1, 2), "上", 18f, offset.FindPropertyRelative("y"));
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
