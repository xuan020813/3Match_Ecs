using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Match3.LevelEditor
{
    /// <summary>
    /// 关卡编辑器开着时，Game 窗口里的按键不给 Unity 自己的快捷键用。不然 Ctrl+S、X 会被它先收走，
    /// Ctrl+Z 更糟：关卡没动，撤销的是别处的资产。
    /// <para>就是 Game 窗口工具栏上那个快捷键开关。只改这一次的，不改存下来的偏好。</para>
    /// </summary>
    static class UnityShortcuts
    {
        static readonly FieldInfo Ignored = typeof(EditorWindow).Assembly.GetType("UnityEditor.ShortcutManagement.ShortcutIntegration")?.GetField("s_IgnoreWhenPlayModeFocused", BindingFlags.Static | BindingFlags.NonPublic);

        static bool? before;   // 没有让开时是 null

        public static void StepAside()
        {
            if (before != null) return;
            if (Ignored == null || Ignored.FieldType != typeof(bool))
            {
                Debug.LogWarning("关卡编辑器：这个版本的 Unity 关不掉它自己的快捷键，请在 Game 窗口的工具栏上关掉，不然 Ctrl+Z 撤销的是别处的改动。");
                return;
            }
            before = (bool)Ignored.GetValue(null);
            Ignored.SetValue(null, true);
        }

        public static void ComeBack()
        {
            if (before == null) return;
            Ignored.SetValue(null, before.Value);
            before = null;
        }
    }
}
