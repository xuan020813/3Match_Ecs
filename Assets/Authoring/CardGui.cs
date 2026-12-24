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
        readonly SerializedProperty card, value;
        readonly ComponentType component;
        readonly PieceChooser pieces;

        public CardGui(SerializedProperty card, ComponentType component, PieceChooser pieces)
        {
            this.card = card;
            this.pieces = pieces;
            value = card.FindPropertyRelative(ComponentCard.ValueField);
            this.component = component;
        }

        public void AllFields()
        {
            foreach (var field in component.Fields) Field(field.MemberName);
        }

        /// <summary>
        /// 按类型选控件：整数、开关、多选、单选、范围、终点规则、几种棋子。
        /// 选棋子的，卡片上存着它们的字段和参数同名，只是头一个字母小写。
        /// </summary>
        public void Field(string member)
        {
            var info = Info(member);
            var type = info.Type;
            if (type == typeof(int)) Number(member);
            else if (type == typeof(YesNo)) Check(member);
            else if (type == typeof(Area)) AreaGrid(member);
            else if (type == typeof(SeekOrder)) SeekOrderList.Draw(info.Name, Property(member));
            else if (type == typeof(PieceSet)) Pieces(member, char.ToLowerInvariant(member[0]) + member.Substring(1));
            else if (!info.One && type.IsDefined(typeof(System.FlagsAttribute), false)) Toggles(member);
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
            Choice(field.Name, Property(member), field.Type, field.Except);
        }

        /// <summary>选一种棋子。</summary>
        /// <param name="stored">卡片上存着这个棋子的那个字段。组件里的只有运行时才有。</param>
        /// <param name="nothing">没有选的时候写什么。</param>
        public void Piece(string member, string stored, string nothing)
            => pieces.Draw(EditorGUILayout.GetControlRect(), card.FindPropertyRelative(stored), nothing, Info(member).Name);

        /// <summary>到了时候怎么办：不变、离场，还是某种棋子。选了「某种棋子」，下面多一行选是哪一种。</summary>
        /// <param name="stored">卡片上存着它的那个 <see cref="FateChoice"/>。</param>
        public void Fate(string member, string stored)
        {
            var choice = card.FindPropertyRelative(stored);
            var kind = choice.FindPropertyRelative("kind");
            Choice(Info(member).Name, kind, typeof(FateChoice.Kinds));
            if (kind.intValue == (int)FateChoice.Kinds.Turns) pieces.Draw(EditorGUILayout.GetControlRect(), choice.FindPropertyRelative("into"), "（还没有选）", " ");
        }

        /// <summary>选几种棋子，一种一行，不分先后。每行右边的减号去掉这一行，最后一行的加号添一行。</summary>
        /// <param name="stored">卡片上存着这些棋子的那个列表。组件里的只有运行时才有。</param>
        public void Pieces(string member, string stored)
        {
            const float Button = 20f;
            var list = card.FindPropertyRelative(stored);
            int removed = -1;
            for (int i = 0; i <= list.arraySize; i++)
            {
                var row = EditorGUI.PrefixLabel(EditorGUILayout.GetControlRect(), new GUIContent(i == 0 ? Info(member).Name : " "));
                var button = new Rect(row.xMax - Button, row.y, Button, row.height);
                if (i < list.arraySize)
                {
                    row.width -= Button + 2f;
                    pieces.Draw(row, list.GetArrayElementAtIndex(i), "（还没有选）");
                    if (GUI.Button(button, EditorGUIUtility.IconContent("Toolbar Minus", "|去掉这一行"), EditorStyles.iconButton)) removed = i;
                    continue;
                }
                if (i == 0) GUI.Label(row, "一种也没有选", CardStyles.Tip);
                if (!GUI.Button(button, EditorGUIUtility.IconContent("Toolbar Plus", "|加一行"), EditorStyles.iconButton)) continue;
                list.arraySize++;
                list.GetArrayElementAtIndex(i).objectReferenceValue = null;   // 新的一行会照抄上一行
                break;
            }
            if (removed < 0) return;
            list.GetArrayElementAtIndex(removed).objectReferenceValue = null;
            list.DeleteArrayElementAtIndex(removed);
        }

        /// <summary>形状和大小各一行，下面画出盖住哪些格子，中间橙色的是中心。「整排」横竖都画，因为要看那一颗的方向；「全盘」画满。</summary>
        /// <param name="label">第一行叫什么，不写就用 [Field] 上的名字。</param>
        public void AreaGrid(string member, string label = null)
        {
            const int Longest = 7, MaxDrawn = 11;
            var property = Property(member);
            var shape = property.FindPropertyRelative(nameof(Area.Shape));
            var size = property.FindPropertyRelative(nameof(Area.Size));
            Choice(label ?? Info(member).Name, shape, typeof(AreaShape));
            var area = new Area((AreaShape)shape.intValue, size.intValue);
            bool lines = area.Shape == AreaShape.LineCross;
            if (area.HasSize) Number(lines ? new GUIContent("宽", "横竖两条，各有几格宽") : new GUIContent("大小", "宽和高是几格"), size, 1, int.MaxValue);
            if (area.Shape == AreaShape.Cell) return;
            if (area.Shape == AreaShape.Ahead)
            {
                // 照朝上的画。最下面是它自己，不在范围里，画得淡一些。
                var ahead = EditorGUI.PrefixLabel(EditorGUILayout.GetControlRect(false, Longest * DotStep), new GUIContent(" "));
                for (int y = 0; y < Longest; y++) EditorGUI.DrawRect(DotAt(ahead, 0, y), y < Longest - 1 ? DotColor : new Color(SelfColor.r, SelfColor.g, SelfColor.b, 0.4f));
                return;
            }

            // 到头的画得比那一条宽一些，看得出是十字。
            bool all = area.Shape == AreaShape.Board;
            int side = Mathf.Min(area.Shape == AreaShape.Line || all ? Longest : lines ? Mathf.Max(Longest - 1 + area.Size % 2, area.Size + 2) : area.Size, MaxDrawn);
            var space = EditorGUI.PrefixLabel(EditorGUILayout.GetControlRect(false, side * DotStep), new GUIContent(" "));
            if (area.Shape != AreaShape.Line)
            {
                int arm = area.Shape == AreaShape.Cross ? 1 : area.Size, from = side / 2 - arm / 2;
                Dots(0, side, side, (x, y) => all || area.Shape == AreaShape.Square || x >= from && x < from + arm || y >= from && y < from + arm);
                return;
            }
            Dots(0, side, side, (x, y) => y == side / 2);
            GUI.Label(new Rect(space.x + side * DotStep, space.y + side / 2 * DotStep - 4f, 2f * DotStep, 16f), "或", EditorStyles.centeredGreyMiniLabel);
            Dots(side + 2, 1, side, (x, y) => true);

            void Dots(int left, int columns, int rows, System.Func<int, int, bool> has)
            {
                for (int y = 0; y < rows; y++)
                    for (int x = 0; x < columns; x++)
                        if (has(x, y)) EditorGUI.DrawRect(DotAt(space, left + x, y), x == columns / 2 && y == rows / 2 ? SelfColor : DotColor);
            }
        }

        /// <summary>用小格子画形状时，一格占多大。</summary>
        public const float DotStep = 12f;
        public static readonly Color DotColor = new Color(0.35f, 0.58f, 0.88f);
        static readonly Color SelfColor = new Color(0.95f, 0.60f, 0.20f);
        public static Rect DotAt(Rect space, int x, int y) => new Rect(space.x + x * DotStep, space.y + y * DotStep, DotStep - 2f, DotStep - 2f);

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

        public static void Choice(string label, SerializedProperty property, System.Type type, int except = Labels.All)
        {
            var options = Labels.Of(type, except);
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

        /// <summary>这个参数现在填的是什么，枚举和开关也是数字。用来决定要不要画别的参数。</summary>
        public int Read(string member) => Property(member).intValue;

        ComponentField Info(string member) => component.Fields.First(f => f.MemberName == member);
        SerializedProperty Property(string member) => value.FindPropertyRelative(member);
    }
}
#endif
