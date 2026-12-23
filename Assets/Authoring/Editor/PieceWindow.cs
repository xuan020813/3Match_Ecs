using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>浏览和编辑全部棋子：最左边是列表，选中的棋子分两栏，左边数据，右边预制体。中间的分割线可以拖。列表最上面是棋盘规则。</summary>
    public sealed class PieceWindow : EditorWindow
    {
        const float RowHeight = 44f, PictureSize = 36f;
        const float DividerWidth = 7f, LeastList = 120f, LeastData = 300f, LeastPrefab = 480f;

        [SerializeField] PieceAsset selected;
        [SerializeField] bool showRules;   // 右边现在是棋盘规则，不是棋子
        [SerializeField] string search = "";
        [SerializeField] Vector2 listScroll, dataScroll;
        [SerializeField] float listWidth = 200f, dataWidth;   // 数据栏是 0 就还没有拖过，跟着窗口大小走

        readonly Dictionary<PieceAsset, (int Edits, bool Unready)> checks = new Dictionary<PieceAsset, (int, bool)>();
        List<PieceAsset> pieces = new List<PieceAsset>();
        readonly PrefabPane prefabPane = new PrefabPane();
        UnityEditor.Editor inspector;
        Vector2 pressedAt;

        [MenuItem("Match3/棋子", priority = 0)]
        static void Open()
        {
            var window = GetWindow<PieceWindow>("棋子");
            window.minSize = new Vector2(1100f, 520f);
        }

        public static void Open(PieceAsset piece)
        {
            Open();
            GetWindow<PieceWindow>().Select(piece);
        }

        /// <summary>打开棋盘规则。</summary>
        public static void OpenRules()
        {
            Open();
            GetWindow<PieceWindow>().SelectRules();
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
            var (list, data) = Columns();
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(list))) DrawList();
                if (DragDivider(out float x))
                {
                    // 只在列表和数据之间分，右边的预制体栏不动。
                    listWidth = Mathf.Clamp(x, LeastList, list + data - LeastData);
                    dataWidth = list + data - listWidth;
                }
                using (new EditorGUILayout.VerticalScope())
                {
                    if (showRules) DrawRules();
                    else DrawSelected(list, data);
                }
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
            DrawRulesRow();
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
            if (piece == selected && !showRules) EditorGUI.DrawRect(rect, CardStyles.Selected);
            HandleRow(rect, piece);

            float y = rect.y + (RowHeight - PictureSize) / 2f;
            DrawPicture(new Rect(rect.x + 6f, y, PictureSize, PictureSize), piece);
            float x = rect.x + PictureSize + 14f, width = rect.width - PictureSize - 40f;
            GUI.Label(new Rect(x, y, width, 18f), TitleOf(piece), EditorStyles.label);
            GUI.Label(new Rect(x, y + 18f, width, 16f), piece.name, EditorStyles.miniLabel);
            if (Unready(piece)) GUI.Label(new Rect(rect.xMax - 24f, rect.y + 13f, 18f, 18f), new GUIContent(EditorGUIUtility.IconContent("console.warnicon.sml").image, "还没配好，没有导出"));
        }

        void DrawRulesRow()
        {
            var rect = GUILayoutUtility.GetRect(0f, 30f, GUILayout.ExpandWidth(true));
            if (showRules) EditorGUI.DrawRect(rect, CardStyles.Selected);
            GUI.Label(new Rect(rect.x + 8f, rect.y, rect.width - 8f, rect.height), "棋盘规则", new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleLeft });
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none)) SelectRules();
            EditorGUI.DrawRect(GUILayoutUtility.GetRect(0f, 1f, GUILayout.ExpandWidth(true)), new Color(0.5f, 0.5f, 0.5f, 0.4f));
        }

        void DrawRules()
        {
            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("棋盘规则", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("棋子之间的关系。棋子自己是什么样，点左边的棋子去改。", EditorStyles.miniLabel);
            EditorGUILayout.Space(6f);
            using (var view = new EditorGUILayout.ScrollViewScope(dataScroll))
            {
                dataScroll = view.scrollPosition;
                var rules = RulesExport.Asset;
                if (rules == null)
                {
                    EditorGUILayout.HelpBox("找不到 " + BoardRulesAsset.Path + "。", MessageType.Error);
                    return;
                }
                UnityEditor.Editor.CreateCachedEditor(rules, null, ref inspector);
                inspector.OnInspectorGUI();
            }
        }

        /// <summary>点一下选中，拖出去可以放到预览的棋盘上。</summary>
        void HandleRow(Rect rect, PieceAsset piece)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive, rect);
            var now = Event.current;
            switch (now.GetTypeForControl(id))
            {
                case EventType.MouseDown when now.button == 0 && rect.Contains(now.mousePosition):
                    GUIUtility.hotControl = id;
                    pressedAt = now.mousePosition;
                    now.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id && (now.mousePosition - pressedAt).sqrMagnitude > 16f:
                    GUIUtility.hotControl = 0;
                    DragAndDrop.PrepareStartDrag();
                    DragAndDrop.objectReferences = new UnityEngine.Object[] { piece };
                    DragAndDrop.StartDrag(TitleOf(piece));
                    now.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    now.Use();
                    if (rect.Contains(now.mousePosition)) Select(piece);
                    break;
            }
        }

        /// <summary>列表和数据两栏现在多宽，剩下的都给预制体。窗口缩小时，哪一栏都不会窄到用不了。</summary>
        (float List, float Data) Columns()
        {
            float room = position.width - 2f * DividerWidth - LeastPrefab;
            float list = Mathf.Clamp(listWidth, LeastList, Mathf.Max(LeastList, room - LeastData));
            float data = dataWidth > 0f ? dataWidth : Mathf.Clamp((position.width - list) * 0.45f, LeastData, 440f);
            return (list, Mathf.Clamp(data, LeastData, Mathf.Max(LeastData, room - list)));
        }

        void DrawSelected(float list, float data)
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
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(data))) DrawData();
                if (DragDivider(out float x))
                {
                    listWidth = list;
                    dataWidth = Mathf.Clamp(x - list - DividerWidth, LeastData, Mathf.Max(LeastData, position.width - list - 2f * DividerWidth - LeastPrefab));
                }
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

        /// <summary>一条能左右拖的分割线。正在拖就返回 true，<paramref name="x"/> 是它的左边应该到哪里。</summary>
        static bool DragDivider(out float x)
        {
            var grip = GUILayoutUtility.GetRect(DividerWidth, 1f, GUIStyle.none, GUILayout.Width(DividerWidth), GUILayout.ExpandHeight(true));
            int id = GUIUtility.GetControlID(FocusType.Passive);
            var now = Event.current;
            x = now.mousePosition.x - DividerWidth / 2f;
            EditorGUIUtility.AddCursorRect(grip, MouseCursor.ResizeHorizontal, id);
            switch (now.GetTypeForControl(id))
            {
                case EventType.Repaint:
                    bool held = GUIUtility.hotControl == id;
                    EditorGUI.DrawRect(new Rect(grip.x + 3f, grip.y, 1f, grip.height), held ? new Color(0.35f, 0.58f, 0.88f) : new Color(0f, 0f, 0f, 0.35f));
                    break;
                case EventType.MouseDown when now.button == 0 && grip.Contains(now.mousePosition):
                    GUIUtility.hotControl = id;
                    now.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    now.Use();
                    return true;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    now.Use();
                    break;
            }
            return false;
        }

        void Select(PieceAsset piece)
        {
            if (!pieces.Contains(piece)) Reload();
            selected = piece;
            Switch(rules: false);
        }

        void SelectRules() => Switch(rules: true);

        void Switch(bool rules)
        {
            showRules = rules;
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
            var outline = piece.Prefab.TryGetComponent(out PieceView view) ? view.Outline : null;
            var sprite = piece.Prefab.GetComponentsInChildren<SpriteRenderer>(true).Where(renderer => renderer != outline).Select(renderer => renderer.sprite).FirstOrDefault(s => s != null);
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
