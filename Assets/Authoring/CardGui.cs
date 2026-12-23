#if UNITY_EDITOR
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>卡片面板用的控件。参数的名字和范围都来自组件上的 [Field]，卡片里只说画哪个、用哪种控件。</summary>
    public sealed class CardGui
    {
        readonly SerializedProperty value;
        readonly ComponentType component;

        public CardGui(SerializedProperty card, ComponentType component)
        {
            value = card.FindPropertyRelative(ComponentCard.ValueField);
            this.component = component;
        }

        public void AllFields()
        {
            foreach (var field in component.Fields) Field(field.MemberName);
        }

        /// <summary>按类型选控件：整数、开关、多选、单选、范围。</summary>
        public void Field(string member)
        {
            var type = Info(member).Type;
            if (type == typeof(int)) Number(member);
            else if (type == typeof(YesNo)) Check(member);
            else if (type == typeof(Area)) AreaGrid(member);
            else if (type.IsDefined(typeof(System.FlagsAttribute), false)) Toggles(member);
            else if (type.IsEnum) Choice(member);
            else EditorGUILayout.HelpBox("还没有写 " + type.Name + " 类型的控件。", MessageType.Warning);
        }

        public void Number(string member)
        {
            var field = Info(member);
            Number(new GUIContent(field.Name), Property(member), field.Min, field.Max);
        }

        /// <summary>一个勾选框。</summary>
        public void Check(string member)
        {
            var property = Property(member);
            bool on = property.intValue == (int)YesNo.Yes;
            bool now = EditorGUILayout.Toggle(Info(member).Name, on);
            if (now != on) property.intValue = (int)(now ? YesNo.Yes : YesNo.No);
        }

        /// <summary>一排可以多选的按钮。<paramref name="tint"/> 给每个选项上色，例如颜色组件。</summary>
        public void Toggles(string member, System.Func<int, Color> tint = null)
        {
            var field = Info(member);
            var property = Property(member);
            var row = EditorGUILayout.GetControlRect();
            row = EditorGUI.PrefixLabel(row, new GUIContent(field.Name));
            var options = Labels.Of(field.Type);
            float width = Mathf.Min(row.width / options.Count, Mathf.Max(56f, options.Max(o => EditorStyles.miniButton.CalcSize(new GUIContent(o.Name)).x) + 6f));
            var background = GUI.backgroundColor;
            for (int i = 0; i < options.Count; i++)
            {
                int bit = options[i].Value;
                bool on = (property.intValue & bit) != 0;
                if (tint != null) GUI.backgroundColor = on ? tint(bit) : background;
                bool now = GUI.Toggle(new Rect(row.x + i * width, row.y, width - 2f, row.height), on, options[i].Name, EditorStyles.miniButton);
                if (now != on) property.intValue ^= bit;
            }
            GUI.backgroundColor = background;
        }

        public void Choice(string member)
        {
            var field = Info(member);
            Choice(field.Name, Property(member), field.Type);
        }

        /// <summary>宽、高两个数字，旁边画出以棋子为中心盖住哪些格子。</summary>
        public void AreaGrid(string member)
        {
            const float Dot = 10f, Gap = 2f;
            const int MaxDrawn = 11;
            var property = Property(member);
            var width = property.FindPropertyRelative(nameof(Area.Width));
            var height = property.FindPropertyRelative(nameof(Area.Height));

            Size(Info(member).Name, width, height);

            int columns = Mathf.Min(width.intValue, MaxDrawn), rows = Mathf.Min(height.intValue, MaxDrawn);
            if (columns < 1 || rows < 1) return;
            var space = EditorGUI.PrefixLabel(EditorGUILayout.GetControlRect(false, rows * (Dot + Gap)), new GUIContent(" "));
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < columns; x++)
                {
                    bool center = x == columns / 2 && y == rows / 2;
                    EditorGUI.DrawRect(new Rect(space.x + x * (Dot + Gap), space.y + y * (Dot + Gap), Dot, Dot),
                        center ? new Color(0.95f, 0.60f, 0.20f) : new Color(0.35f, 0.58f, 0.88f));
                }
        }

        /// <summary>「宽 x 高」一行，至少 1x1。棋子的占格也用它。</summary>
        public static void Size(string label, SerializedProperty width, SerializedProperty height)
        {
            var row = EditorGUI.PrefixLabel(EditorGUILayout.GetControlRect(), new GUIContent(label));
            var indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;
            const float Box = 48f, Cross = 16f;
            Positive(new Rect(row.x, row.y, Box, row.height), width);
            GUI.Label(new Rect(row.x + Box + 3f, row.y, Cross, row.height), "x");
            Positive(new Rect(row.x + Box + Cross, row.y, Box, row.height), height);
            EditorGUI.indentLevel = indent;
        }

        public static void Choice(string label, SerializedProperty property, System.Type type)
        {
            var options = Labels.Of(type);
            int now = options.FindIndex(o => o.Value == property.intValue);
            int next = EditorGUILayout.Popup(label, now, options.Select(o => o.Name).ToArray());
            if (next != now) property.intValue = options[next].Value;
        }

        static void Positive(Rect rect, SerializedProperty property)
        {
            EditorGUI.BeginChangeCheck();
            int next = EditorGUI.DelayedIntField(rect, property.intValue);
            if (EditorGUI.EndChangeCheck()) property.intValue = Mathf.Max(1, next);
        }

        static void Number(GUIContent label, SerializedProperty property, int min, int max)
        {
            EditorGUI.BeginChangeCheck();
            int next = EditorGUILayout.DelayedIntField(label, property.intValue);
            if (EditorGUI.EndChangeCheck()) property.intValue = Mathf.Clamp(next, min, max);
        }

        ComponentField Info(string member) => component.Fields.First(f => f.MemberName == member);
        SerializedProperty Property(string member) => value.FindPropertyRelative(member);
    }
}
#endif
