#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>卡片和弹出面板的样子。颜色都取自 Unity 自己的面板，深色和浅色皮肤各一套。</summary>
    public static class CardStyles
    {
        public const float Radius = 6f;

        /// <summary>窗口的底色，比卡片深一点，卡片里嵌的列表也用它。</summary>
        public static Color Window => Gray(0.22f, 0.78f);
        static Color Back => Gray(0.25f, 0.83f);
        /// <summary>标题条，列表里的目录也用它。</summary>
        public static Color Bar => Gray(0.295f, 0.89f);
        public static Color Border => Gray(0.137f, 0.62f);
        public static Color Divider => Gray(0.17f, 0.70f);
        /// <summary>选中的那一行。</summary>
        public static Color Selected => EditorGUIUtility.isProSkin ? new Color(0.17f, 0.36f, 0.53f) : new Color(0.60f, 0.77f, 0.95f);
        static Color Dash => Gray(0.48f, 0.48f);
        static Color Gray(float dark, float light)
        {
            float value = EditorGUIUtility.isProSkin ? dark : light;
            return new Color(value, value, value);
        }

        static GUIStyle frame, body, title, fold, about, note, warning, tip, hint, slot, remove, add;
        public static GUIStyle Frame => frame ??= new GUIStyle { margin = new RectOffset(3, 3, 0, 8) };
        public static GUIStyle Body => body ??= new GUIStyle { padding = new RectOffset(10, 10, 5, 8) };
        public static GUIStyle Title => title ??= new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(2, 0, 0, 0), margin = new RectOffset() };
        public static GUIStyle Fold => fold ??= new GUIStyle(EditorStyles.foldout) { fontStyle = FontStyle.Bold, padding = new RectOffset(16, 0, 0, 0), alignment = TextAnchor.MiddleLeft };
        public static GUIStyle About => about ??= new GUIStyle(EditorStyles.wordWrappedMiniLabel) { margin = new RectOffset(3, 3, 0, 5) };
        public static GUIStyle Note => note ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight, clipping = TextClipping.Ellipsis };
        public static GUIStyle Warning => warning ??= new GUIStyle(Note) { normal = { textColor = EditorGUIUtility.isProSkin ? new Color(0.95f, 0.76f, 0.32f) : new Color(0.55f, 0.38f, 0f) } };
        public static GUIStyle Tip => tip ??= new GUIStyle(Note) { alignment = TextAnchor.MiddleLeft };
        public static GUIStyle Hint => hint ??= new GUIStyle(EditorStyles.centeredGreyMiniLabel) { alignment = TextAnchor.MiddleLeft };
        /// <summary>空格子里的提示。</summary>
        public static GUIStyle Slot => slot ??= new GUIStyle(EditorStyles.objectField) { normal = { textColor = EditorStyles.centeredGreyMiniLabel.normal.textColor }, clipping = TextClipping.Ellipsis };
        public static GUIStyle Remove => remove ??= new GUIStyle(EditorStyles.iconButton) { fixedWidth = 0f, fixedHeight = 0f, fontSize = 14, alignment = TextAnchor.MiddleCenter, padding = new RectOffset() };
        public static GUIStyle Add => add ??= new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter };

        public static void DrawFrame(Rect frame, Rect bar, bool hasBody)
        {
            const float Inner = Radius - 1f;
            float below = hasBody ? 0f : Inner;
            Fill(frame, Border, Vector4.one * Radius);
            Fill(new Rect(frame.x + 1f, frame.y + 1f, frame.width - 2f, frame.height - 2f), Back, Vector4.one * Inner);
            Fill(new Rect(bar.x + 1f, bar.y + 1f, bar.width - 2f, bar.height - 2f), Bar, new Vector4(Inner, Inner, below, below));
            if (hasBody) EditorGUI.DrawRect(new Rect(bar.x + 1f, bar.yMax - 1f, bar.width - 2f, 1f), Divider);
        }

        /// <summary>弹出面板：上面一条放搜索框，没有就不留；下面放内容。系统小窗切不出圆角，所以是直角。</summary>
        public static void DrawPanel(Rect rect, float barHeight = 0f)
        {
            EditorGUI.DrawRect(rect, Border);
            EditorGUI.DrawRect(new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, rect.height - 2f), Back);
            if (barHeight <= 0f) return;
            EditorGUI.DrawRect(new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, barHeight - 2f), Bar);
            EditorGUI.DrawRect(new Rect(rect.x + 1f, rect.y + barHeight - 1f, rect.width - 2f, 1f), Divider);
        }

        /// <summary>先画一圈实线，再用窗口的底色隔一段擦掉一段；圆角不擦。</summary>
        public static void DrawDashed(Rect rect)
        {
            const float Step = 7f, Gap = 3f;
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Dash, Vector4.one, Vector4.one * Radius);
            for (float x = rect.x + Radius + Step - Gap; x < rect.xMax - Radius - Gap; x += Step)
            {
                EditorGUI.DrawRect(new Rect(x, rect.y, Gap, 1f), Window);
                EditorGUI.DrawRect(new Rect(x, rect.yMax - 1f, Gap, 1f), Window);
            }
            for (float y = rect.y + Radius + Step - Gap; y < rect.yMax - Radius - Gap; y += Step)
            {
                EditorGUI.DrawRect(new Rect(rect.x, y, 1f, Gap), Window);
                EditorGUI.DrawRect(new Rect(rect.xMax - 1f, y, 1f, Gap), Window);
            }
        }

        static void Fill(Rect rect, Color color, Vector4 radii)
            => GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, Vector4.zero, radii);

        // ---- 弹出面板里的一行：名字、右边的灰字、下面的说明 ----

        public const float OptionPadX = 11f;
        const float OptionPadY = 6f, OptionName = 18f;

        /// <param name="textWidth">说明多宽换行，要和 <see cref="OptionHeight"/> 用的一样。</param>
        public static void DrawOption(Rect row, string name, string note, string about, float textWidth, bool enabled, bool selected, bool first)
        {
            if (selected) EditorGUI.DrawRect(row, Selected);
            else if (!first) EditorGUI.DrawRect(new Rect(row.x, row.y, row.width, 1f), Divider);
            var top = new Rect(row.x + OptionPadX, row.y + OptionPadY, row.width - 2f * OptionPadX, OptionName);
            using (new EditorGUI.DisabledScope(!enabled))
            {
                GUI.Label(top, name, Title);
                GUI.Label(top, note, Note);
                GUI.Label(new Rect(top.x, top.yMax, textWidth, row.height - OptionName - 2f * OptionPadY), about, About);
            }
        }

        public static float OptionHeight(string about, float textWidth) => OptionName + Mathf.Ceil(About.CalcHeight(new GUIContent(about), textWidth)) + 2f * OptionPadY;
    }
}
#endif
