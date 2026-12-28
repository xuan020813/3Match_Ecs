using System;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>道具的数据：先是怎么用，再一种效果一张卡片，和棋子的组件用同一份。画面那张卡片在棋子窗口里画在右边。</summary>
    [CustomEditor(typeof(BoosterAsset))]
    public sealed class BoosterAssetEditor : UnityEditor.Editor
    {
        const float AddHeight = 28f;

        BoosterAsset booster;
        SerializedProperty effects;
        PieceChooser chooser;

        /// <summary>正画在棋子窗口里。</summary>
        internal bool InWindow { get; set; }

        void OnEnable()
        {
            booster = (BoosterAsset)target;
            effects = serializedObject.FindProperty("effects");
            Refresh();
            EditorApplication.projectChanged += Refresh;
        }

        void OnDisable() => EditorApplication.projectChanged -= Refresh;

        void Refresh() => chooser = new PieceChooser(PieceLibrary.All());

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            if (booster.HasBrokenCards)
            {
                EditorGUILayout.HelpBox("有效果读不出来：它的代码被删掉或改了名。先把代码改回来，再编辑这个道具。", MessageType.Error);
                return;
            }

            DrawBasics();
            ComponentType removed = null;
            for (int i = 0; i < effects.arraySize; i++)
                if (DrawCard(effects.GetArrayElementAtIndex(i), booster.Effects[i])) removed = booster.Effects[i].Component;
            var added = DrawAdd();
            serializedObject.ApplyModifiedProperties();
            if (!InWindow) DrawLook();
            DrawProblems();
            if (removed != null) Change("移除" + removed.Name, () => booster.Remove(removed));
            if (added != null) Change("添加" + added.Name, () => booster.Add(added));
        }

        void DrawBasics()
        {
            var name = serializedObject.FindProperty("displayName");
            using (var box = new CardScope("道具", about: "怎么用，能用在哪里。", open: !name.isExpanded))   // 默认展开
            {
                name.isExpanded = !box.Open;
                if (!box.Open) return;
                EditorGUILayout.PropertyField(name, new GUIContent("名字"));
                var pick = serializedObject.FindProperty("pick");
                Choice("怎么选", pick, typeof(BoosterPick));
                if (pick.intValue == (int)BoosterPick.Cell) Choice("能选哪些", serializedObject.FindProperty("targets"), typeof(BoosterTargets));
                Noted("算一个回合", serializedObject.FindProperty("endsTurn"), 18f, "传送带、蔓延这些会跟着走一次");
                if (!InWindow && GUILayout.Button("在棋子窗口里试")) PieceWindow.Open(booster);
            }
        }

        /// <summary>图标、特效和敲到的时刻。改了直接写进资产。</summary>
        internal void DrawLook()
        {
            serializedObject.Update();
            using (new CardScope("道具画面"))
            {
                Slot.Field(EditorGUILayout.GetControlRect(), new GUIContent("图标"), serializedObject.FindProperty("icon"), Slot.Optional);
                Slot.Field(EditorGUILayout.GetControlRect(), new GUIContent("特效", "用的时候播在选的那一格上"), serializedObject.FindProperty("fx"), Slot.Optional);
                Noted("敲到的时刻", serializedObject.FindProperty("hitAt"), 60f, "秒", "特效播到第几秒算敲到，棋盘上的事从这时开始");
                Noted("排第几", serializedObject.FindProperty("order"), 60f, "道具栏里从左到右", "小的在前");
            }
            serializedObject.ApplyModifiedProperties();
        }

        /// <summary>一排按钮选一个，说明在鼠标停上去时看。</summary>
        static void Choice(string label, SerializedProperty property, Type type)
        {
            var row = EditorGUI.PrefixLabel(EditorGUILayout.GetControlRect(), new GUIContent(label));
            var options = Labels.Of(type);
            int now = options.FindIndex(option => option.Value == property.intValue);
            int next = GUI.Toolbar(row, now, options.Select(option => new GUIContent(option.Name, Labels.AboutOf(type, option.Value))).ToArray(), EditorStyles.miniButton);
            if (next != now) property.intValue = options[next].Value;
        }

        /// <summary>一个参数，后面用灰字写着它管什么。</summary>
        /// <param name="width">参数自己多宽，不算名字。</param>
        static void Noted(string label, SerializedProperty property, float width, string note, string tip = "")
        {
            var row = EditorGUILayout.GetControlRect();
            float taken = EditorGUIUtility.labelWidth + width;
            EditorGUI.PropertyField(new Rect(row.x, row.y, taken, row.height), property, new GUIContent(label, tip));
            GUI.Label(new Rect(row.x + taken + 4f, row.y, row.width - taken - 4f, row.height), note, CardStyles.Hint);
        }

        /// <summary>和棋子的组件一样画，只是说明换成它在道具上做什么。返回 true 表示点了移除。</summary>
        bool DrawCard(SerializedProperty property, ComponentCard card)
        {
            var effect = card.Component;
            bool folds = effect.Fields.Count > 0;
            using (var box = new CardScope(effect.Name, "", BoosterEffects.AboutOf(effect), folds ? !property.isExpanded : (bool?)null, "移除「" + effect.Name + "」"))
            {
                if (folds)
                {
                    property.isExpanded = !box.Open;   // 默认展开
                    if (box.Open) card.DrawInspector(new CardGui(property, effect, chooser));
                }
                return box.Removed;
            }
        }

        /// <summary>还没有的效果都写在这一条里，点哪个就加哪个，返回点了的。</summary>
        ComponentType DrawAdd()
        {
            var missing = BoosterEffects.All.Where(effect => !booster.Has(effect)).ToList();
            if (missing.Count == 0) return null;
            var bar = GUILayoutUtility.GetRect(0f, AddHeight, CardStyles.Frame, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(bar, CardStyles.Bar);
            var head = new GUIContent("添加效果：");
            var widths = missing.Select(effect => CardStyles.Add.CalcSize(new GUIContent(effect.Name)).x).ToList();
            float first = CardStyles.Add.CalcSize(head).x, gap = Mathf.Clamp((bar.width - first - widths.Sum()) / missing.Count, 0f, 12f);
            float x = bar.x + Mathf.Max(0f, (bar.width - first - widths.Sum() - gap * (missing.Count - 1)) / 2f);   // 整句放在正中
            GUI.Label(new Rect(x, bar.y, first, bar.height), head, CardStyles.Add);
            x += first;
            ComponentType added = null;
            for (int i = 0; i < missing.Count; i++)
            {
                var place = new Rect(x, bar.y, widths[i], bar.height);
                EditorGUIUtility.AddCursorRect(place, MouseCursor.Link);
                if (GUI.Button(place, new GUIContent(missing[i].Name, BoosterEffects.AboutOf(missing[i])), CardStyles.Add)) added = missing[i];
                x += widths[i] + gap;
            }
            return added;
        }

        void Change(string name, Action change)
        {
            Undo.RegisterCompleteObjectUndo(booster, name);
            change();
            EditorUtility.SetDirty(booster);
            serializedObject.Update();
            GUIUtility.ExitGUI();   // 卡片多了或者少了，这一次的排版已经不对
        }

        void DrawProblems()
        {
            string path = AssetDatabase.GetAssetPath(booster);
            if (path != "" && !BoosterExport.IsBooster(path))
                EditorGUILayout.HelpBox("这个道具要放在 " + BoosterAsset.Folder + " 里，放在别处游戏读不到。", MessageType.Warning);
            foreach (var problem in BoosterEdits.ProblemsOf(booster))
                EditorGUILayout.HelpBox(problem, MessageType.Error);
        }
    }
}
