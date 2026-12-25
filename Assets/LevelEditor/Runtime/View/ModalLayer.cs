using System;
using UnityEngine.UIElements;

namespace Match3.LevelEditor
{
    /// <summary>
    /// 对话框：半透明的一层盖住整个界面，中间一个框。同一时间只开一个。先关掉再做选的那件事，所以里面可以接着开下一个。
    /// </summary>
    sealed class ModalLayer : VisualElement
    {
        readonly VisualElement body = new VisualElement(), buttons = new VisualElement();
        readonly Label title = new Label();
        Action canceled;

        public ModalLayer()
        {
            AddToClassList("modal");
            style.display = DisplayStyle.None;
            var box = new VisualElement();
            box.AddToClassList("modal-box");
            title.AddToClassList("modal-title");
            buttons.AddToClassList("modal-buttons");
            box.Add(title);
            box.Add(body);
            box.Add(buttons);
            Add(box);
        }

        public bool IsOpen { get; private set; }

        /// <param name="onCancel">点「取消」或按 Esc。</param>
        /// <param name="actions">按钮。返回 false 就先不关，例如填的东西不对。</param>
        public void Open(string heading, VisualElement content, Action onCancel, params (string Label, Func<bool> Do)[] actions) => Show(heading, content, onCancel, "取消", actions);

        /// <summary>打开以后，左下角再加一个。点了不会自己关。</summary>
        public void AddLeft(string label, Action click)
        {
            AddButton(label, click, 0);
            buttons[0].AddToClassList("modal-button--left");
        }

        /// <summary>一句话加几个选择，最后总有一个「取消」。</summary>
        public void Ask(string heading, string message, Action onCancel, params (string Label, Action Then)[] choices)
        {
            Open(heading, Text(message), onCancel);
            for (int i = 0; i < choices.Length; i++)
            {
                var then = choices[i].Then;
                AddButton(choices[i].Label, () => { Close(); then(); }, i);
            }
        }

        public void Alert(string heading, string message) => Alert(heading, Text(message));

        /// <summary>给人看的，最后一个按钮是「知道了」。</summary>
        public void Alert(string heading, VisualElement content, params (string Label, Func<bool> Do)[] actions) => Show(heading, content, null, "知道了", actions);

        void AddButton(string label, Action click, int at = -1)
        {
            var button = new Button(click) { text = label };
            button.AddToClassList("modal-button");
            buttons.Insert(at < 0 ? buttons.childCount : at, button);
        }

        /// <summary>可能很长的一段，多了在里面滚。</summary>
        public static ScrollView Scrolling(params VisualElement[] lines)
        {
            var list = new ScrollView();
            list.AddToClassList("modal-list");
            foreach (var line in lines) list.Add(line);
            return list;
        }

        public static Label Text(string message)
        {
            var text = new Label(message);
            text.AddToClassList("modal-text");
            return text;
        }

        void Show(string heading, VisualElement content, Action onCancel, string leave, (string Label, Func<bool> Do)[] actions)
        {
            title.text = heading;
            body.Clear();
            body.Add(content);
            buttons.Clear();
            canceled = onCancel;
            foreach (var (label, action) in actions) AddButton(label, () => { if (action()) Close(); });
            AddButton(leave, Cancel);
            IsOpen = true;
            style.display = DisplayStyle.Flex;
            BringToFront();
        }

        public void Cancel()
        {
            var then = canceled;
            Close();
            then?.Invoke();
        }

        public void Close()
        {
            IsOpen = false;
            canceled = null;
            style.display = DisplayStyle.None;
            body.Clear();
            buttons.Clear();
        }
    }
}
