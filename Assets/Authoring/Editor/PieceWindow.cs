using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>浏览和编辑全部棋子：最左边是列表，选中的棋子分两栏，左边数据，右边预制体。</summary>
    public sealed class PieceWindow : EditorWindow
    {
        const float ListWidth = 200f, RowHeight = 44f, PictureSize = 36f;

        [SerializeField] PieceAsset selected;
        [SerializeField] string search = "";
        [SerializeField] Vector2 listScroll, dataScroll;

        readonly Dictionary<PieceAsset, (int Edits, bool Unready)> checks = new Dictionary<PieceAsset, (int, bool)>();
        List<PieceAsset> pieces = new List<PieceAsset>();
        readonly PrefabPane prefabPane = new PrefabPane();
        UnityEditor.Editor inspector;

        [MenuItem("Match3/棋子", priority = 0)]
        static void Open()
        {
            var window = GetWindow<PieceWindow>("棋子");
            window.minSize = new Vector2(960f, 480f);
        }

        public static void Open(PieceAsset piece)
        {
            Open();
            GetWindow<PieceWindow>().Select(piece);
        }

        void OnEnable() => Reload();
        void OnDisable()
        {
            DestroyImmediate(inspector);
            prefabPane.Clear();
        }

        void OnProjectChange()
        {
            Reload();
            Repaint();
        }

        void Reload()
        {
            pieces = PieceLibrary.All();
            checks.Clear();
            prefabPane.Clear();   // 预制体可能重新导入过
            if (!pieces.Contains(selected)) selected = pieces.FirstOrDefault();
        }

        void OnGUI()
        {
            DrawToolbar();
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(ListWidth))) DrawList();
                DrawDivider();
                using (new EditorGUILayout.VerticalScope()) DrawSelected();
            }
            if (AssetPreview.IsLoadingAssetPreviews() || prefabPane.Playing) Repaint();
        }

        void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var create = new GUIContent("新建");
                var rect = GUILayoutUtility.GetRect(create, EditorStyles.toolbarButton, GUILayout.Width(50f));
                if (GUI.Button(rect, create, EditorStyles.toolbarButton)) PopupWindow.Show(rect, new NewPiecePopup(Select));
                GUILayout.FlexibleSpace();
                GUILayout.Label(pieces.Count + " 个", EditorStyles.miniLabel);
            }
        }

        void DrawList()
        {
            EditorGUILayout.Space(4f);
            search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
            if (search.Length == 0 && Event.current.type == EventType.Repaint)
            {
                var hint = GUILayoutUtility.GetLastRect();
                hint.xMin += 16f;
                GUI.Label(hint, "搜名字、编号或组件", EditorStyles.centeredGreyMiniLabel);
            }
            using (var view = new EditorGUILayout.ScrollViewScope(listScroll))
            {
                listScroll = view.scrollPosition;
                var shown = pieces.Where(Matches).ToList();
                foreach (var piece in shown) DrawRow(piece);
                if (shown.Count == 0) EditorGUILayout.LabelField(pieces.Count == 0 ? "还没有棋子" : "没有找到", EditorStyles.centeredGreyMiniLabel);
            }
        }

        bool Matches(PieceAsset piece)
        {
            string text = search.Trim();
            return text.Length == 0 || Has(piece.name) || Has(piece.DisplayName) || piece.Cards.Any(card => card != null && Has(card.Component.Name));
            bool Has(string value) => value.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        void DrawRow(PieceAsset piece)
        {
            var rect = GUILayoutUtility.GetRect(0f, RowHeight, GUILayout.ExpandWidth(true));
            if (piece == selected) EditorGUI.DrawRect(rect, EditorGUIUtility.isProSkin ? new Color(0.17f, 0.36f, 0.53f) : new Color(0.60f, 0.77f, 0.95f));
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none)) Select(piece);

            float y = rect.y + (RowHeight - PictureSize) / 2f;
            DrawPicture(new Rect(rect.x + 6f, y, PictureSize, PictureSize), piece);
            float x = rect.x + PictureSize + 14f, width = rect.width - PictureSize - 40f;
            GUI.Label(new Rect(x, y, width, 18f), TitleOf(piece), EditorStyles.label);
            GUI.Label(new Rect(x, y + 18f, width, 16f), piece.name, EditorStyles.miniLabel);
            if (Unready(piece)) GUI.Label(new Rect(rect.xMax - 24f, rect.y + 13f, 18f, 18f), new GUIContent(EditorGUIUtility.IconContent("console.warnicon.sml").image, "还没配好，没有导出"));
        }

        void DrawSelected()
        {
            if (selected == null) { GUILayout.FlexibleSpace(); return; }
            EditorGUILayout.Space(6f);
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawPicture(GUILayoutUtility.GetRect(PictureSize, PictureSize, GUILayout.Width(PictureSize)), selected);
                using (new EditorGUILayout.VerticalScope())
                {
                    EditorGUILayout.LabelField(TitleOf(selected), EditorStyles.boldLabel);
                    EditorGUILayout.LabelField(selected.name + ".asset", EditorStyles.miniLabel);
                }
                if (GUILayout.Button("在工程里定位", GUILayout.Width(96f)))
                {
                    Selection.activeObject = selected;
                    EditorGUIUtility.PingObject(selected);
                }
                if (GUILayout.Button("删除", GUILayout.Width(50f))) Delete(selected);
            }
            EditorGUILayout.Space(6f);
            float labelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 84f;
            float dataWidth = Mathf.Clamp((position.width - ListWidth) * 0.45f, 290f, 440f);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(dataWidth))) DrawData();
                DrawDivider();
                using (new EditorGUILayout.VerticalScope()) prefabPane.Draw(selected);
            }
            EditorGUIUtility.labelWidth = labelWidth;
        }

        void DrawData()
        {
            using (var view = new EditorGUILayout.ScrollViewScope(dataScroll))
            {
                dataScroll = view.scrollPosition;
                UnityEditor.Editor.CreateCachedEditor(selected, null, ref inspector);
                if (inspector is PieceAssetEditor editor) editor.InWindow = true;
                inspector.OnInspectorGUI();
            }
        }

        static void DrawDivider() => EditorGUI.DrawRect(GUILayoutUtility.GetRect(1f, 1f, GUILayout.Width(1f), GUILayout.ExpandHeight(true)), new Color(0f, 0f, 0f, 0.35f));

        void Select(PieceAsset piece)
        {
            if (!pieces.Contains(piece)) Reload();
            selected = piece;
            dataScroll = Vector2.zero;
            prefabPane.Clear();
            GUIUtility.keyboardControl = 0;   // 正在输入的框不要把旧内容写到新选中的棋子上
            Repaint();
        }

        void Delete(PieceAsset piece)
        {
            var broken = PieceLibrary.BrokenWithout(piece.name);
            string message = "把 " + piece.name + ".asset 移到系统回收站，导出的内容文件一起删掉。预制体和图不会删。"
                             + (broken.Count == 0 ? "" : "\n\n注意，删掉以后游戏会读不出关卡：\n" + string.Join("\n", broken));
            if (EditorUtility.DisplayDialog("删除「" + TitleOf(piece) + "」", message, "删除", "取消") && PieceLibrary.Delete(piece)) Reload();
            GUIUtility.ExitGUI();
        }

        /// <summary>只有改过以后才重新检查。</summary>
        bool Unready(PieceAsset piece)
        {
            int edits = EditorUtility.GetDirtyCount(piece);
            if (checks.TryGetValue(piece, out var last) && last.Edits == edits) return last.Unready;
            bool unready = PieceExport.Problems(piece).Count > 0 || !PieceExport.IsPiece(AssetDatabase.GetAssetPath(piece));
            checks[piece] = (edits, unready);
            return unready;
        }

        static string TitleOf(PieceAsset piece) => piece.DisplayName.Length == 0 ? "（没有名字）" : piece.DisplayName;

        static void DrawPicture(Rect rect, PieceAsset piece)
        {
            EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 0.18f));
            if (piece.Prefab == null) { DrawFallback(rect, piece); return; }
            var sprite = piece.Prefab.GetComponentsInChildren<SpriteRenderer>(true).Select(renderer => renderer.sprite).FirstOrDefault(s => s != null);
            if (sprite == null) return;
            var picture = AssetPreview.GetAssetPreview(sprite);
            if (picture != null) GUI.DrawTexture(rect, picture, ScaleMode.ScaleToFit);
        }

        /// <summary>和游戏里的 Fallback 一样：边框和名字。</summary>
        static void DrawFallback(Rect rect, PieceAsset piece)
        {
            var color = EditorStyles.miniLabel.normal.textColor;
            Handles.DrawSolidRectangleWithOutline(rect, Color.clear, color);
            var style = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, padding = new RectOffset() };
            style.fontSize = Mathf.Clamp(Mathf.FloorToInt((rect.width - 4f) / Mathf.Max(1, piece.DisplayName.Length)), 6, 12);
            GUI.Label(rect, piece.DisplayName, style);
        }

        /// <summary>点「新建」弹出来的小窗：填编号和名字。</summary>
        sealed class NewPiecePopup : PopupWindowContent
        {
            readonly Action<PieceAsset> created;
            string id = "", displayName = "";

            public NewPiecePopup(Action<PieceAsset> created) { this.created = created; }

            public override Vector2 GetWindowSize() => new Vector2(300f, 118f);

            public override void OnGUI(Rect rect)
            {
                float labelWidth = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 40f;
                bool enter = Event.current.type == EventType.KeyDown && Event.current.keyCode is KeyCode.Return or KeyCode.KeypadEnter;
                EditorGUILayout.Space(4f);
                id = EditorGUILayout.TextField(new GUIContent("编号", "也是文件名，关卡里用它指这个棋子"), id).Trim();
                displayName = EditorGUILayout.TextField("名字", displayName);
                EditorGUIUtility.labelWidth = labelWidth;

                string problem = id.Length == 0 ? null : PieceLibrary.ProblemWithId(id);
                GUILayout.Label(problem ?? "", EditorStyles.wordWrappedMiniLabel, GUILayout.Height(28f));
                using (new EditorGUI.DisabledScope(id.Length == 0 || problem != null))
                    if (!GUILayout.Button("创建") && !(enter && GUI.enabled)) return;
                editorWindow.Close();
                created(PieceLibrary.Create(id, displayName.Trim()));
                GUIUtility.ExitGUI();
            }
        }
    }
}
