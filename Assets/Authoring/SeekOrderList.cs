#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>
    /// 「终点规则」的列表：拖左边的把手换先后，点名字换成别的，右下角加减。
    /// <para><see cref="SeekOrder"/> 是几个固定的位置，不是数组，Unity 的列表不能直接绑上去：
    /// 每次画之前读进 <see cref="rules"/>，改了再写回去。</para>
    /// </summary>
    sealed class SeekOrderList
    {
        const float RowHeight = 21f, FooterHeight = 22f, NumberWidth = 16f;
        const string Hint = "前一项分不出才比下一项，都一样就随机";
        static readonly string[] Slots = { nameof(SeekOrder.First), nameof(SeekOrder.Second), nameof(SeekOrder.Third), nameof(SeekOrder.Fourth), nameof(SeekOrder.Fifth), nameof(SeekOrder.Sixth) };

        readonly List<SeekRule> rules = new List<SeekRule>();
        readonly ReorderableList list;
        SerializedProperty property;
        Object owner;

        public SeekOrderList()
        {
            list = new ReorderableList(rules, typeof(SeekRule), true, false, true, true)
            {
                showDefaultBackground = false,
                headerHeight = 0f,
                elementHeight = RowHeight,
                footerHeight = FooterHeight,
                drawElementBackgroundCallback = (rect, index, active, focused) => ListParts.DrawRowBack(rect, index, active, focused, line: index > 0),
                drawElementCallback = (rect, index, active, focused) => DrawRow(rect, index),
                drawNoneElementCallback = rect => GUI.Label(rect, "没有比较项，完全随机", CardStyles.Tip),
                drawFooterCallback = DrawFooter,
                onAddCallback = _ => { rules.Add(Unused().First()); list.index = rules.Count - 1; },
                onChangedCallback = _ => Write(),
            };
        }

        public static void Draw(string label, SerializedProperty property)
        {
            // 选中了哪行、正在拖哪行，要从上一次画留到下一次。
            int id = GUIUtility.GetControlID(FocusType.Passive);
            ((SeekOrderList)GUIUtility.GetStateObject(typeof(SeekOrderList), id)).DrawAll(label, property);
        }

        void DrawAll(string label, SerializedProperty property)
        {
            if (owner != property.serializedObject.targetObject) list.index = -1;   // 换了一个棋子
            owner = property.serializedObject.targetObject;
            this.property = property;
            Read();
            var rect = EditorGUI.PrefixLabel(EditorGUILayout.GetControlRect(false, list.GetHeight() + 2f), new GUIContent(label));
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(rect, CardStyles.Border);
                EditorGUI.DrawRect(new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, rect.height - 2f), CardStyles.Window);
            }
            list.DoList(new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, rect.height - 2f));
        }

        void DrawRow(Rect rect, int index)
        {
            if (index >= rules.Count) return;
            GUI.Label(new Rect(rect.x, rect.y, NumberWidth, rect.height), (index + 1).ToString());
            var button = new Rect(rect.x + NumberWidth, rect.y + (rect.height - EditorGUIUtility.singleLineHeight) / 2f, rect.width - NumberWidth, EditorGUIUtility.singleLineHeight);
            if (!EditorGUI.DropdownButton(button, new GUIContent(NameOf(rules[index]), Labels.AboutOf(typeof(SeekRule), (int)rules[index])), FocusType.Passive, EditorStyles.popup)) return;
            list.index = index;
            PopupWindow.Show(button, new OptionPopup(typeof(SeekRule), (int)rules[index], button.width,
                rule => { int at = rules.IndexOf((SeekRule)rule); return at < 0 || at == index ? "" : "已经在第 " + (at + 1) + " 行"; },
                rule => Replace(index, (SeekRule)rule)));
        }

        void DrawFooter(Rect rect)
        {
            if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 1f), CardStyles.Divider);
            var row = new Rect(rect.x + 6f, rect.y + 1f, rect.width - 10f, rect.height - 1f);
            GUI.Label(new Rect(row.x, row.y, row.width - ListParts.ButtonsWidth - 4f, row.height), new GUIContent(Hint, Hint), CardStyles.Tip);
            ListParts.DrawButtons(row, list, canAdd: Unused().Any());
        }

        /// <summary>面板是另一个窗口，选好时棋子的面板不在画，所以要自己存进去。</summary>
        void Replace(int index, SeekRule rule)
        {
            property.serializedObject.Update();
            Read();
            if (index >= rules.Count) return;
            rules[index] = rule;
            Write();
            property.serializedObject.ApplyModifiedProperties();
            InternalEditorUtility.RepaintAllViews();
        }

        void Read()
        {
            rules.Clear();
            foreach (var slot in Slots)
            {
                int rule = property.FindPropertyRelative(slot).intValue;
                if (rule != (int)SeekRule.None) rules.Add((SeekRule)rule);
            }
        }

        void Write()
        {
            for (int i = 0; i < Slots.Length; i++) property.FindPropertyRelative(Slots[i]).intValue = (int)(i < rules.Count ? rules[i] : SeekRule.None);
        }

        IEnumerable<SeekRule> Unused() => Labels.Of(typeof(SeekRule)).Select(option => (SeekRule)option.Value).Where(rule => !rules.Contains(rule));
        static string NameOf(SeekRule rule) => Labels.Of(typeof(SeekRule)).Find(option => option.Value == (int)rule).Name;
    }
}
#endif
