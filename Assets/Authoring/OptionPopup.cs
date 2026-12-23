#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>从枚举里选一项的下拉面板，每一项都带 [Label] 上的说明。选中就关，按 Esc 也关。</summary>
    sealed class OptionPopup : PopupWindowContent
    {
        const float LeastWidth = 250f;

        readonly Type type;
        readonly List<(string Name, int Value)> options;
        readonly Func<int, string> whyNot;
        readonly Action<int> choose;
        readonly float width;
        int pointed;   // 蓝色的那行

        /// <param name="now">现在选的，打开时是蓝色的。</param>
        /// <param name="whyNot">这一项为什么不能选，写在右边；能选就返回空字符串。</param>
        public OptionPopup(Type type, int now, float width, Func<int, string> whyNot, Action<int> choose)
        {
            this.type = type;
            this.whyNot = whyNot;
            this.choose = choose;
            this.width = Mathf.Max(LeastWidth, width);
            options = Labels.Of(type);
            pointed = now;
        }

        public override void OnOpen() => editorWindow.wantsMouseMove = true;
        public override Vector2 GetWindowSize() => new Vector2(width, options.Sum(option => HeightOf(option.Value)) + 2f);

        public override void OnGUI(Rect rect)
        {
            var now = Event.current;
            if (now.type == EventType.KeyDown && now.keyCode == KeyCode.Escape) { editorWindow.Close(); return; }
            if (now.type == EventType.Repaint) CardStyles.DrawPanel(rect);
            float y = 1f;
            foreach (var (name, value) in options)
            {
                var row = new Rect(1f, y, rect.width - 2f, HeightOf(value));
                string reason = whyNot(value);
                bool can = reason.Length == 0;
                if (now.type == EventType.MouseMove && can && value != pointed && row.Contains(now.mousePosition))
                {
                    pointed = value;
                    editorWindow.Repaint();
                }
                CardStyles.DrawOption(row, name, reason, Labels.AboutOf(type, value), TextWidth, can, selected: value == pointed, first: y == 1f);
                using (new EditorGUI.DisabledScope(!can))
                    if (GUI.Button(row, GUIContent.none, GUIStyle.none))
                    {
                        choose(value);
                        editorWindow.Close();
                    }
                y += row.height;
            }
        }

        float TextWidth => width - 2f * CardStyles.OptionPadX - 2f;
        float HeightOf(int value) => CardStyles.OptionHeight(Labels.AboutOf(type, value), TextWidth);
    }
}
#endif
