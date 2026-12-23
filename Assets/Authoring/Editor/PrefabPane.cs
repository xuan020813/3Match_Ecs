using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using Match3.Ecs;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>棋子窗口的右边：最上面选预制体，中间预览，下面是预制体上各个画面组件的 Inspector。没有选时下面什么也不画。</summary>
    sealed class PrefabPane
    {
        readonly Dictionary<Component, UnityEditor.Editor> editors = new Dictionary<Component, UnityEditor.Editor>();
        readonly PreviewPanel preview = new PreviewPanel();
        SerializedObject data;
        Vector2 scroll;

        /// <summary>预览正在播，窗口要不停重画。</summary>
        public bool Playing => preview.Playing;

        public void Draw(PieceAsset piece)
        {
            if (data == null || data.targetObject != piece) data = new SerializedObject(piece);
            data.Update();
            using (new EditorGUILayout.HorizontalScope())
            {
                float labelWidth = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 48f;
                var prefab = data.FindProperty("prefab");
                EditorGUILayout.ObjectField(prefab, typeof(GameObject), new GUIContent("预制体"));
                EditorGUIUtility.labelWidth = labelWidth;
                if (piece.Prefab == null && GUILayout.Button(new GUIContent("从底板新建", "在 " + PieceLibrary.PrefabPathOf(piece.name) + " 新建并选上；已经有了就直接选上"), GUILayout.Width(80f)))
                    prefab.objectReferenceValue = PieceLibrary.CreatePrefab(piece);
            }
            data.ApplyModifiedProperties();

            if (piece.Prefab == null)
            {
                Clear();
                EditorGUILayout.LabelField("没有选预制体，游戏里用 Fallback：只有边框和名字。", EditorStyles.wordWrappedMiniLabel);
                return;
            }
            if (!piece.Prefab.TryGetComponent(out PieceView root))
            {
                EditorGUILayout.HelpBox("这个预制体的根上没有 PieceView，不能当棋子用。", MessageType.Error);
                return;
            }
            preview.Draw(piece, root);
            using (var view = new EditorGUILayout.ScrollViewScope(scroll))
            {
                scroll = view.scrollPosition;
                DrawComponents(piece, root);
            }
        }

        /// <summary>换了棋子，或窗口关掉时调用。</summary>
        public void Clear()
        {
            foreach (var editor in editors.Values) Object.DestroyImmediate(editor);
            editors.Clear();
            preview.Dispose();
            scroll = Vector2.zero;
        }

        void DrawComponents(PieceAsset piece, PieceView root)
        {
            var prefab = piece.Prefab;
            var parts = prefab.GetComponents<PieceViewPart>();
            foreach (var missing in PieceLibrary.MissingParts(piece, prefab))
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    GUILayout.Label("「" + PieceLibrary.ComponentOf(missing).Name + "」还没有画面", EditorStyles.wordWrappedLabel);
                    if (!GUILayout.Button("加到预制体", GUILayout.Width(80f))) continue;
                    PieceLibrary.AddPart(prefab, missing);
                    Clear();
                    GUIUtility.ExitGUI();
                }
            foreach (var part in parts.OrderBy(part => PieceLibrary.ComponentOf(part.GetType())?.Index ?? int.MaxValue))
            {
                var component = PieceLibrary.ComponentOf(part.GetType());
                DrawComponent(part, component?.Name ?? part.GetType().Name,
                    component == null || piece.Has(component) ? "" : "左边没有这个组件，用不上");
            }
            DrawComponent(root, "公用", "");
        }

        /// <summary>重写了哪些时刻，就响应哪些。</summary>
        static string RespondsTo(System.Type part)
        {
            var names = Moments.Where(moment => part.GetMethod(moment.Method)?.DeclaringType == part).Select(moment => moment.Name).ToArray();
            return names.Length == 0 ? "" : "响应：" + string.Join("、", names);
        }

        static readonly (string Method, string Name)[] Moments =
        {
            (nameof(PieceViewPart.OnShow), "上场"),
            (nameof(PieceViewPart.OnSwap), "交换"),
            (nameof(PieceViewPart.OnBlocked), "换不动"),
            (nameof(PieceViewPart.OnDrop), "下落"),
            (nameof(PieceViewPart.OnLand), "落地"),
            (nameof(PieceViewPart.OnDied), "死亡"),
        };

        void DrawComponent(Component component, string title, string note)
        {
            if (!editors.TryGetValue(component, out var editor))
            {
                editors[component] = editor = UnityEditor.Editor.CreateEditor(component);
                if (editor is PieceViewEditor common) common.Hidden = "holdSeconds";   // 在时间轴最下面一行改
            }
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool open = EditorGUILayout.Foldout(UnityEditorInternal.InternalEditorUtility.GetIsInspectorExpanded(component), title, true, EditorStyles.foldoutHeader);
                    UnityEditorInternal.InternalEditorUtility.SetIsInspectorExpanded(component, open);
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(note.Length > 0 ? note : RespondsTo(component.GetType()), EditorStyles.miniLabel);
                }
                if (!UnityEditorInternal.InternalEditorUtility.GetIsInspectorExpanded(component)) return;
                editor.OnInspectorGUI();
            }
        }
    }
}
