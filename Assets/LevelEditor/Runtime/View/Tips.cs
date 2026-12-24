using UnityEngine;
using UnityEngine.UIElements;

namespace Match3.LevelEditor
{
    /// <summary>鼠标停一会儿，显示那个东西的 tooltip。UI Toolkit 只在编辑器窗口里自带提示，运行时要自己做。</summary>
    sealed class Tips
    {
        const long Wait = 450;

        readonly VisualElement root;
        readonly Label label = new Label { pickingMode = PickingMode.Ignore };
        VisualElement about;
        IVisualElementScheduledItem waiting;

        public Tips(VisualElement root)
        {
            this.root = root;
            label.AddToClassList("tip");
            root.Add(label);
            Hide();
            root.RegisterCallback<PointerOverEvent>(e => Over(e.target as VisualElement), TrickleDown.TrickleDown);
            root.RegisterCallback<PointerDownEvent>(_ => Hide(), TrickleDown.TrickleDown);
        }

        void Over(VisualElement target)
        {
            while (target != null && string.IsNullOrEmpty(target.tooltip)) target = target.parent;
            if (target == about) return;
            Hide();
            about = target;
            if (about != null) waiting = root.schedule.Execute(Show).StartingIn(Wait);
        }

        void Hide()
        {
            waiting?.Pause();
            about = null;
            label.style.display = DisplayStyle.None;
        }

        /// <summary>挨着它，朝屏幕中间的那一边，这样不会出界。</summary>
        void Show()
        {
            if (about.panel == null) { Hide(); return; }   // 这会儿已经重画，不在了
            const float Gap = 6f;
            var place = root.WorldToLocal(about.worldBound);
            var size = root.layout.size;
            bool left = place.center.x < size.x / 2f, top = place.center.y < size.y / 2f;
            label.style.left = left ? place.xMin : StyleKeyword.Auto;
            label.style.right = left ? StyleKeyword.Auto : size.x - place.xMax;
            label.style.top = top ? place.yMax + Gap : StyleKeyword.Auto;
            label.style.bottom = top ? StyleKeyword.Auto : size.y - place.yMin + Gap;
            label.text = about.tooltip;
            label.style.display = DisplayStyle.Flex;
            label.BringToFront();
        }
    }
}
