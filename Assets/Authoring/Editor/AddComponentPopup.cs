using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>
    /// 点「添加组件」弹出来的面板：一行一个组件，带说明，可以搜。
    /// 点一下就加上，面板不关，可以连着加；点外面或按 Esc 才关。
    /// </summary>
    sealed class AddComponentPopup : PopupWindowContent
    {
        const float SearchHeight = 32f, NameHeight = 18f, PadX = 11f, PadY = 6f, ScrollbarWidth = 14f;
        const float LeastWidth = 300f, MostHeight = 480f;
        const string SearchField = "搜组件";

        readonly PieceAsset piece;
        readonly Action<ComponentType> add;
        readonly float width;
        readonly List<ComponentType> components;   // 没加的在前；开着的时候顺序不变，刚点过的那行不会跳走
        string search = "";
        ComponentType chosen;   // 蓝色的那行，只会是还没加的
        Vector2 scroll, size;

        public AddComponentPopup(PieceAsset piece, float width, Action<ComponentType> add)
        {
            this.piece = piece;
            this.add = add;
            this.width = Mathf.Max(LeastWidth, width);
            // 基础信息每个棋子都有，由棋盘填。
            components = GameComponents.All.Types.Where(component => component.Type != typeof(Unit)).OrderBy(piece.Has).ToList();
        }

        public override void OnOpen() => editorWindow.wantsMouseMove = true;

        /// <summary>打开时有多高就一直多高，搜索时不跟着变。</summary>
        public override Vector2 GetWindowSize()
        {
            if (size == default) size = new Vector2(width, Mathf.Min(MostHeight, SearchHeight + components.Sum(HeightOf) + 2f));
            return size;
        }

        public override void OnGUI(Rect rect)
        {
            var shown = components.Where(Matches).ToList();
            var open = shown.Where(component => !piece.Has(component)).ToList();
            HandleKeys(shown, open);
            if (Event.current.type == EventType.Repaint) CardStyles.DrawPanel(rect, SearchHeight);
            DrawSearch(new Rect(PadX - 2f, 7f, rect.width - 2f * PadX + 4f, SearchHeight - 12f));

            var view = new Rect(1f, SearchHeight, rect.width - 2f, rect.height - SearchHeight - 1f);
            if (shown.Count == 0) GUI.Label(new Rect(view.x, view.y, view.width, 40f), "没有找到", EditorStyles.centeredGreyMiniLabel);
            float tall = shown.Sum(HeightOf), wide = tall > view.height ? view.width - ScrollbarWidth : view.width;
            using var scrolled = new GUI.ScrollViewScope(view, scroll, new Rect(0f, 0f, view.width - ScrollbarWidth, tall));
            scroll = scrolled.scrollPosition;
            float y = 0f;
            foreach (var component in shown)
            {
                var row = new Rect(0f, y, wide, HeightOf(component));
                DrawRow(row, component, first: y == 0f);
                y += row.height;
            }
        }

        void DrawSearch(Rect rect)
        {
            GUI.SetNextControlName(SearchField);
            string now = EditorGUI.TextField(rect, search, EditorStyles.toolbarSearchField);
            if (now != search)
            {
                search = now;
                scroll = Vector2.zero;
                chosen = search.Trim().Length == 0 ? null : components.FirstOrDefault(component => Matches(component) && !piece.Has(component));   // 打完字直接回车就能加
            }
            if (search.Length == 0) GUI.Label(new Rect(rect.x + 18f, rect.y, rect.width, rect.height), "搜名字或说明", CardStyles.Hint);
            if (GUI.GetNameOfFocusedControl() != SearchField) EditorGUI.FocusTextInControl(SearchField);   // 一直可以直接打字
        }

        void DrawRow(Rect row, ComponentType component, bool first)
        {
            bool has = piece.Has(component);
            var now = Event.current;
            if (now.type == EventType.MouseMove && row.Contains(now.mousePosition)) Choose(has ? null : component);
            if (component == chosen) EditorGUI.DrawRect(row, CardStyles.Selected);
            else if (!first) EditorGUI.DrawRect(new Rect(row.x, row.y, row.width, 1f), CardStyles.Divider);

            var along = Missing(component).ToList();
            string note = has ? "✓ 已添加" : along.Count == 0 ? "" : "一起带上：" + PieceAssetEditor.Names(along);
            var name = new Rect(row.x + PadX, row.y + PadY, row.width - 2f * PadX, NameHeight);
            using (new EditorGUI.DisabledScope(has))
            {
                GUI.Label(name, component.Name, CardStyles.Title);
                GUI.Label(name, note, CardStyles.Note);
                GUI.Label(new Rect(name.x, name.yMax, TextWidth, row.height - NameHeight - 2f * PadY), component.About, CardStyles.About);
                if (GUI.Button(row, GUIContent.none, GUIStyle.none)) Add(component, next: null);
            }
        }

        /// <summary>上下键选，回车加，Esc 关。要赶在搜索框之前收，不然会被它吃掉；正在用输入法拼字时留给输入法。</summary>
        void HandleKeys(List<ComponentType> shown, List<ComponentType> open)
        {
            var now = Event.current;
            if (now.type != EventType.KeyDown || Input.compositionString.Length > 0) return;
            int at = open.IndexOf(chosen);
            switch (now.keyCode)
            {
                case KeyCode.DownArrow: Go(at + 1); break;
                case KeyCode.UpArrow: Go(at < 0 ? open.Count - 1 : at - 1); break;
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                    if (at >= 0) Add(chosen, next: at + 1 < open.Count ? open[at + 1] : null);
                    break;
                case KeyCode.Escape: editorWindow.Close(); break;
                default: return;
            }
            now.Use();

            void Go(int to)
            {
                if (open.Count == 0) return;
                Choose(open[Mathf.Clamp(to, 0, open.Count - 1)]);
                // 滚到看得见的地方。
                float top = shown.TakeWhile(component => component != chosen).Sum(HeightOf), room = size.y - SearchHeight - 1f;
                scroll.y = Mathf.Clamp(scroll.y, top + HeightOf(chosen) - room, top);
            }
        }

        void Choose(ComponentType component)
        {
            if (chosen == component) return;
            chosen = component;
            editorWindow.Repaint();
        }

        void Add(ComponentType component, ComponentType next)
        {
            add(component);
            chosen = next != null && !piece.Has(next) ? next : null;   // 也可能刚刚一起带上了
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();   // 后面的棋子窗口也要跟着变
        }

        bool Matches(ComponentType component)
        {
            string text = search.Trim();
            return Has(component.Name) || Has(component.About);
            bool Has(string value) => value.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>加这个组件时要一起带上的，包括依赖的依赖。</summary>
        IEnumerable<ComponentType> Missing(ComponentType component)
            => component.Requires.Where(needed => !piece.Has(needed)).SelectMany(needed => Missing(needed).Append(needed)).Distinct();

        /// <summary>给滚动条留出位置，出不出现说明都在同一处换行。</summary>
        float TextWidth => width - 2f * PadX - ScrollbarWidth;
        float HeightOf(ComponentType component) => NameHeight + Mathf.Ceil(CardStyles.About.CalcHeight(new GUIContent(component.About), TextWidth)) + 2f * PadY;
    }
}
