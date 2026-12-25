using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.ShortcutManagement;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>浏览和编辑全部棋子：最左边是列表，选中的棋子分两栏，左边数据，右边画面。中间的分割线可以拖。列表最上面是棋盘规则。</summary>
    public sealed class PieceWindow : EditorWindow
    {
        const string Title = "棋子";
        const float PictureSize = 36f;
        const float DividerWidth = 7f, LeastList = 120f, LeastData = 300f, LeastPrefab = 480f;

        [SerializeField] PieceAsset selected;
        [SerializeField] bool showRules;   // 右边现在是棋盘规则，不是棋子
        [SerializeField] PieceList list = new PieceList();
        [SerializeField] Vector2 dataScroll;
        [SerializeField] float listWidth = 200f, dataWidth;   // 数据栏是 0 就还没有拖过，跟着窗口大小走

        readonly PieceEdits edits = new PieceEdits();
        readonly PrefabPane prefabPane;
        readonly PiecePictures pictures;
        UnityEditor.Editor inspector;

        PieceWindow()
        {
            prefabPane = new PrefabPane(edits);
            pictures = new PiecePictures(edits);
        }

        [MenuItem("Match3/棋子", priority = 0)]
        static void Open()
        {
            var window = GetWindow<PieceWindow>(Title);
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

        void OnEnable()
        {
            list.Selected += Select;
            list.Changed += Reload;
            Reload();
        }

        void OnDisable()
        {
            list.Selected -= Select;
            list.Changed -= Reload;
            DestroyImmediate(inspector);
            prefabPane.Clear();
            pictures.Dispose();
        }

        void OnProjectChange()
        {
            Reload();
            Repaint();
        }

        void Reload()
        {
            list.Reload();
            edits.Forget();
            prefabPane.Refresh();
            pictures.Refresh(list.Pieces.ToList());
            if (!list.Pieces.Contains(selected)) selected = list.Pieces.FirstOrDefault();
        }

        /// <summary>一秒十次。玩的时候不看，免得游戏跟着卡。</summary>
        void OnInspectorUpdate()
        {
            if (!EditorApplication.isPlaying && edits.LookOn(list.Pieces, 2.0)) Repaint();
        }

        void OnGUI()
        {
            if (Event.current.type == EventType.Layout && selected != null) edits.Look(selected);
            DrawToolbar();
            var (listed, data) = Columns();
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(listed)))
                {
                    DrawRulesRow();
                    EditorGUILayout.Space(4f);
                    list.Draw(this, showRules ? null : selected, pictures, edits);
                }
                if (DragDivider(out float x))
                {
                    // 只在列表和数据之间分，右边的预制体栏不动。
                    listWidth = Mathf.Clamp(x, LeastList, listed + data - LeastData);
                    dataWidth = listed + data - listWidth;
                }
                using (new EditorGUILayout.VerticalScope())
                {
                    if (showRules) DrawRules();
                    else DrawSelected(listed, data);
                }
            }
            if (pictures.MakeNext() || prefabPane.Playing) Repaint();
        }

        void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var create = new GUIContent("新建");
                var rect = GUILayoutUtility.GetRect(create, EditorStyles.toolbarDropDown, GUILayout.Width(56f));
                if (EditorGUI.DropdownButton(rect, create, FocusType.Passive, EditorStyles.toolbarDropDown)) list.ShowNew(rect, selected);
                bool unsaved = RulesUnsaved || list.Pieces.Any(edits.IsUnsaved);
                if (Event.current.type == EventType.Layout) titleContent.text = unsaved ? Title + "*" : Title;
                using (new EditorGUI.DisabledScope(!unsaved))
                    if (GUILayout.Button(new GUIContent("保存", "Ctrl+S。全部棋子、预制体和棋盘规则一起存，名字后面带 * 的就是还没存的"), EditorStyles.toolbarButton, GUILayout.Width(48f)))
                    {
                        Save();
                        GUIUtility.ExitGUI();
                    }
                GUILayout.FlexibleSpace();
                GUILayout.Label(list.Pieces.Count + " 个", EditorStyles.miniLabel);
            }
        }

        static bool RulesUnsaved => RulesExport.Asset != null && EditorUtility.IsDirty(RulesExport.Asset);

        /// <summary>只在这个窗口有焦点时管用，别处的 Ctrl+S 还是 Unity 自己的。</summary>
        [Shortcut("Match3/保存棋子", typeof(PieceWindow), KeyCode.S, ShortcutModifiers.Action)]
        static void Save(ShortcutArguments pressed) => ((PieceWindow)pressed.context).Save();

        void Save()
        {
            PieceLibrary.Save();
            edits.Forget();
            bool held = list.Pieces.Any(piece => PieceExport.Problems(piece).Count > 0)
                        || (RulesExport.Asset != null && RulesExport.Problems(RulesExport.Asset, out _).Count > 0);
            ShowNotification(new GUIContent(held ? "已保存，但有的没配好，没有导出，原因看控制台" : "已保存"), held ? 3.0 : 0.8);
        }

        void DrawRulesRow()
        {
            var rect = GUILayoutUtility.GetRect(0f, 30f, GUILayout.ExpandWidth(true));
            if (showRules) EditorGUI.DrawRect(rect, CardStyles.Selected);
            GUI.Label(new Rect(rect.x + 8f, rect.y, rect.width - 8f, rect.height), RulesUnsaved ? "棋盘规则 *" : "棋盘规则", new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleLeft });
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

        /// <summary>列表和数据两栏现在多宽，剩下的都给预制体。窗口缩小时，哪一栏都不会窄到用不了。</summary>
        (float List, float Data) Columns()
        {
            float room = position.width - 2f * DividerWidth - LeastPrefab;
            float listed = Mathf.Clamp(listWidth, LeastList, Mathf.Max(LeastList, room - LeastData));
            float data = dataWidth > 0f ? dataWidth : Mathf.Clamp((position.width - listed) * 0.45f, LeastData, 440f);
            return (listed, Mathf.Clamp(data, LeastData, Mathf.Max(LeastData, room - listed)));
        }

        void DrawSelected(float listed, float data)
        {
            if (selected == null) { GUILayout.FlexibleSpace(); return; }
            EditorGUILayout.Space(6f);
            using (new EditorGUILayout.HorizontalScope())
            {
                pictures.Draw(GUILayoutUtility.GetRect(PictureSize, PictureSize, GUILayout.Width(PictureSize)), selected);
                using (new EditorGUILayout.VerticalScope())
                {
                    EditorGUILayout.LabelField(PieceList.TitleOf(selected), EditorStyles.boldLabel);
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
                    listWidth = listed;
                    dataWidth = Mathf.Clamp(x - listed - DividerWidth, LeastData, Mathf.Max(LeastData, position.width - listed - 2f * DividerWidth - LeastPrefab));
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
            if (!list.Pieces.Contains(piece)) Reload();
            list.Reveal(piece);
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
            string message = "把 " + piece.name + ".asset 移到系统回收站，导出的内容文件一起删掉。" + (PieceLibrary.TakesPrefab(piece) ? "预制体还没配过，也一起移过去。" : "预制体和图不会删。")
                             + (broken.Count == 0 ? "" : "\n\n注意，删掉以后游戏会读不出关卡：\n" + string.Join("\n", broken));
            if (EditorUtility.DisplayDialog("删除「" + PieceList.TitleOf(piece) + "」", message, "删除", "取消") && PieceLibrary.Delete(piece)) Reload();
            GUIUtility.ExitGUI();
        }
    }
}
