using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>棋子的数据：基础信息，下面一个组件一张卡片，最后是「添加组件」。预制体不在这里配，在棋子窗口的右边。</summary>
    [CustomEditor(typeof(PieceAsset))]
    public sealed class PieceAssetEditor : UnityEditor.Editor
    {
        PieceAsset piece;
        SerializedProperty cards;

        /// <summary>正画在棋子窗口里。</summary>
        internal bool InWindow { get; set; }

        void OnEnable()
        {
            piece = (PieceAsset)target;
            cards = serializedObject.FindProperty("cards");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            if (piece.HasBrokenCards)
            {
                EditorGUILayout.HelpBox("有组件读不出来：它的代码被删掉或改了名。先把代码改回来，再编辑这个棋子。", MessageType.Error);
                return;
            }

            EditorGUILayout.PropertyField(serializedObject.FindProperty("displayName"), new GUIContent("名字"));
            CardGui.Size("占格", serializedObject.FindProperty("width"), serializedObject.FindProperty("height"));
            CardGui.Choice("层", serializedObject.FindProperty("layer"), typeof(Layer));
            if (!InWindow && GUILayout.Button("在棋子窗口里配预制体")) PieceWindow.Open(piece);
            EditorGUILayout.Space();

            ComponentType removed = null;
            for (int i = 0; i < cards.arraySize; i++)
                if (DrawCard(cards.GetArrayElementAtIndex(i), piece.Cards[i])) removed = piece.Cards[i].Component;

            EditorGUILayout.Space();
            DrawAddButton();
            serializedObject.ApplyModifiedProperties();
            DrawProblems();
            if (removed != null) Remove(removed);
        }

        /// <summary>返回 true 表示点了移除。</summary>
        bool DrawCard(SerializedProperty property, ComponentCard card)
        {
            var component = card.Component;
            bool remove;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (component.Fields.Count == 0) EditorGUILayout.LabelField(component.Name, EditorStyles.boldLabel, GUILayout.MinWidth(80f));
                    else property.isExpanded = !EditorGUILayout.Foldout(!property.isExpanded, component.Name, true, EditorStyles.foldoutHeader);   // 默认展开
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(Links(component), EditorStyles.miniLabel);
                    remove = GUILayout.Button(new GUIContent("×", "移除「" + component.Name + "」"), EditorStyles.miniButton, GUILayout.Width(22f));
                }
                if (component.Fields.Count > 0 && !property.isExpanded)
                    using (new EditorGUI.IndentLevelScope())
                        card.DrawInspector(new CardGui(property, component));
            }
            return remove;
        }

        string Links(ComponentType component)
        {
            var parts = new List<string>();
            if (component.Requires.Count > 0) parts.Add("需要：" + Names(component.Requires));
            var dependents = piece.DependentsOf(component);
            if (dependents.Count > 0) parts.Add("被依赖：" + Names(dependents));
            return string.Join("　", parts);
        }

        void DrawAddButton()
        {
            var rect = GUILayoutUtility.GetRect(new GUIContent("添加组件"), GUI.skin.button, GUILayout.Height(26f));
            rect = new Rect(rect.center.x - 90f, rect.y, 180f, rect.height);
            if (!EditorGUI.DropdownButton(rect, new GUIContent("添加组件"), FocusType.Keyboard, new GUIStyle(GUI.skin.button))) return;

            var menu = new GenericMenu();
            foreach (var component in GameComponents.All.Types)
            {
                if (component.Type == typeof(Unit) || piece.Has(component)) continue;   // 基础信息每个棋子都有，由棋盘填
                var along = Missing(component).ToList();
                string label = component.Name + (along.Count == 0 ? "" : "（带上" + Names(along) + "）");
                var chosen = component;
                menu.AddItem(new GUIContent(label), false, () => Change("添加" + chosen.Name, () => piece.Add(chosen)));
            }
            if (menu.GetItemCount() == 0) menu.AddDisabledItem(new GUIContent("全部组件都加上了"));
            menu.DropDown(rect);
        }

        /// <summary>加这个组件时要一起带上的，包括依赖的依赖。</summary>
        IEnumerable<ComponentType> Missing(ComponentType component)
            => component.Requires.Where(needed => !piece.Has(needed)).SelectMany(needed => Missing(needed).Append(needed)).Distinct();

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
            serializedObject.Update();
        }

        void DrawProblems()
        {
            string path = AssetDatabase.GetAssetPath(piece);
            if (path != "" && !PieceExport.IsPiece(path))
                EditorGUILayout.HelpBox("这个棋子要放在 " + PieceAsset.PathOf(piece.name) + "，放在别处游戏读不到。", MessageType.Warning);
            foreach (var problem in PieceExport.Problems(piece))
                EditorGUILayout.HelpBox(problem, MessageType.Error);
        }

        static string Names(IEnumerable<ComponentType> components) => string.Join("、", components.Select(c => c.Name));
    }
}
