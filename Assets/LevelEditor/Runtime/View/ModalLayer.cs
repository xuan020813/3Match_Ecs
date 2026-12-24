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
        public void Open(string heading, VisualElement content, Action onCancel, params (string Label, Func<bool> Do)[] actions)
        {
            title.text = heading;
            body.Clear();
            body.Add(content);
            buttons.Clear();
            canceled = onCancel;
            foreach (var (label, action) in actions) AddButton(label, () => { if (action()) Close(); });
            AddButton("取消", Cancel);
            Show();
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

        public void Alert(string heading, string message)
        {
            Open(heading, Text(message), null);
            buttons.Clear();
            AddButton("知道了", Cancel);
        }

        void AddButton(string label, Action click, int at = -1)
        {
            var button = new Button(click) { text = label };
            button.AddToClassList("modal-button");
            buttons.Insert(at < 0 ? buttons.childCount : at, button);
        }

        static Label Text(string message)
        {
            var text = new Label(message);
            text.AddToClassList("modal-text");
            return text;
        }

        void Show()
        {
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
