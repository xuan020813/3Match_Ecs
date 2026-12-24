using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>棋子的数据：先是基础信息，再一个组件一张卡片，最后是「添加组件」。预制体不在这里配，在棋子窗口的右边。</summary>
    [CustomEditor(typeof(PieceAsset))]
    public sealed class PieceAssetEditor : UnityEditor.Editor
    {
        PieceAsset piece;
        SerializedProperty cards;
        PieceChooser chooser;

        /// <summary>正画在棋子窗口里。</summary>
        internal bool InWindow { get; set; }

        void OnEnable()
        {
            piece = (PieceAsset)target;
            cards = serializedObject.FindProperty("cards");
            Refresh();
            EditorApplication.projectChanged += Refresh;
        }

        void OnDisable() => EditorApplication.projectChanged -= Refresh;

        void Refresh() => chooser = new PieceChooser(PieceLibrary.All());

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            if (piece.HasBrokenCards)
            {
                EditorGUILayout.HelpBox("有组件读不出来：它的代码被删掉或改了名。先把代码改回来，再编辑这个棋子。", MessageType.Error);
                return;
            }

            DrawBasics();
            ComponentType removed = null;
            for (int i = 0; i < cards.arraySize; i++)
                if (DrawCard(cards.GetArrayElementAtIndex(i), piece.Cards[i])) removed = piece.Cards[i].Component;

            DrawAddButton();
            serializedObject.ApplyModifiedProperties();
            DrawProblems();
            if (removed != null) Remove(removed);
        }

        void DrawBasics()
        {
            var name = serializedObject.FindProperty("displayName");
            using (var box = new CardScope("基础信息", open: !name.isExpanded))   // 默认展开
            {
                name.isExpanded = !box.Open;
                if (!box.Open) return;
                EditorGUILayout.PropertyField(name, new GUIContent("名字"));
                CardGui.Size("占格", serializedObject.FindProperty("width"), serializedObject.FindProperty("height"));
                CardGui.Choice("层", serializedObject.FindProperty("layer"), typeof(Layer));
                Brush(serializedObject.FindProperty("brush"));
                if (!InWindow && GUILayout.Button("在棋子窗口里配画面")) PieceWindow.Open(piece);
                DrawMentions();
            }
        }

        /// <summary>勾选框，后面写着它管什么。</summary>
        static void Brush(SerializedProperty property)
        {
            var row = EditorGUILayout.GetControlRect();
            EditorGUI.PropertyField(new Rect(row.x, row.y, EditorGUIUtility.labelWidth + 18f, row.height), property, new GUIContent("独立笔刷"));
            row.xMin += EditorGUIUtility.labelWidth + 20f;
            GUI.Label(row, "能在关卡里单独摆", EditorStyles.miniLabel);
        }

        /// <summary>棋盘规则里提到这个棋子的地方，只能看，点一下去规则里改。</summary>
        void DrawMentions()
        {
            foreach (var (shape, text) in RulesExport.MentionsOf(piece))
            {
                var lines = shape == null ? new string[0] : shape.Where(line => line.Contains('#')).ToArray();
                int left = lines.Length == 0 ? 0 : lines.Min(line => line.IndexOf('#')), columns = lines.Length == 0 ? 0 : lines.Max(line => line.LastIndexOf('#')) + 1 - left;
                var row = EditorGUI.PrefixLabel(EditorGUILayout.GetControlRect(false, Mathf.Max(EditorGUIUtility.singleLineHeight, lines.Length * CardGui.DotStep)), new GUIContent("棋盘规则"));
                EditorGUIUtility.AddCursorRect(row, MouseCursor.Link);
                if (GUI.Button(row, new GUIContent("", "去棋盘规则里改"), GUIStyle.none)) PieceWindow.OpenRules();
                if (lines.Length > 0)
                {
                    GUI.Label(new Rect(row.x, row.y, 16f, row.height), "由", EditorStyles.linkLabel);
                    row.xMin += 18f;
                    for (int y = 0; y < lines.Length; y++)
                        for (int x = 0; x < columns; x++)
                            if (left + x < lines[y].Length && lines[y][left + x] == '#') EditorGUI.DrawRect(CardGui.DotAt(row, x, y), CardGui.DotColor);
                    row.xMin += columns * CardGui.DotStep + 4f;
                }
                GUI.Label(row, text, EditorStyles.linkLabel);
            }
        }

        /// <summary>返回 true 表示点了移除。</summary>
        bool DrawCard(SerializedProperty property, ComponentCard card)
        {
            var component = card.Component;
            bool folds = component.Fields.Count > 0;
            using (var box = new CardScope(component.Name, Links(card), component.About, folds ? !property.isExpanded : (bool?)null, "移除「" + component.Name + "」"))
            {
                if (folds)
                {
                    property.isExpanded = !box.Open;   // 默认展开
                    if (box.Open) card.DrawInspector(new CardGui(property, component, chooser));
                }
                return box.Removed;
            }
        }

        string Links(ComponentCard card)
        {
            var component = card.Component;
            var parts = new List<string>();
            var needs = component.Requires.ToList();
            object value = card.ToValue(null).Boxed;
            if (component.Fields.Any(field => field.Type == typeof(Area) && ((Area)field.Get(value)).NeedsAxis)) needs.Add(GameComponents.All.Get<PieceAxis>());
            if (component.Fields.Any(field => field.Type == typeof(Area) && ((Area)field.Get(value)).NeedsDirection)) needs.Add(GameComponents.All.Get<PieceDirection>());
            if (needs.Count > 0) parts.Add("需要：" + Names(needs));
            var dependents = piece.DependentsOf(component);
            if (dependents.Count > 0) parts.Add("被依赖：" + Names(dependents));
            return string.Join("　", parts);
        }

        void DrawAddButton()
        {
            if (!CardScope.AddButton("添加组件", out var rect)) return;
            rect.yMax += 3f;   // 和按钮之间留一点空
            PopupWindow.Show(rect, new AddComponentPopup(piece, rect.width, component => Change("添加" + component.Name, () => piece.Add(component))));
        }

        void Remove(ComponentType component)
        {
            var dependents = piece.DependentsOf(component);
            if (dependents.Count == 0 || EditorUtility.DisplayDialog("移除「" + component.Name + "」",
                    Names(dependents) + " 需要「" + component.Name + "」，要一起移除。", "一起移除", "取消"))
                Change("移除" + component.Name, () => piece.Remove(component));
            GUIUtility.ExitGUI();
        }

        void Change(string name, System.Action change)
        {
            Undo.RegisterCompleteObjectUndo(piece, name);
            change();
            EditorUtility.SetDirty(piece);
            PiecePrefab.Sync(piece, undoable: true);
            serializedObject.Update();
        }

        void DrawProblems()
        {
            string path = AssetDatabase.GetAssetPath(piece);
            if (path != "" && !PieceExport.IsPiece(path))
                EditorGUILayout.HelpBox("这个棋子要放在 " + PieceAsset.Folder + " 或它的子文件夹里，放在别处游戏读不到。", MessageType.Warning);
            foreach (var problem in PieceExport.Problems(piece))
                EditorGUILayout.HelpBox(problem, MessageType.Error);
        }

        internal static string Names(IEnumerable<ComponentType> components) => string.Join("、", components.Select(c => c.Name));
    }
}
