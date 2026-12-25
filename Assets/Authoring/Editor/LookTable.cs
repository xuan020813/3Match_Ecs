using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Match3.Authoring.Editor
{
    /// <summary>
    /// 「外观」卡片里的表：左边是什么时候，右边是用哪个外观预制体。
    /// 描边和动画存在外观预制体自己身上，在这里改的就是它。
    /// </summary>
    sealed class LookTable
    {
        const float Space = 4f, RemoveWidth = 16f;
        static readonly (string Name, float Share)[] Columns = { ("什么时候", 1.35f), ("本体", 1.75f), ("描边", 1.1f), ("平常", 1f), ("生成", 1f), ("落地", 1f) };
        static readonly string[] Clips = { "rest", "made", "land" };

        readonly SerializedObject table;
        readonly Dictionary<Object, SerializedObject> open = new Dictionary<Object, SerializedObject>();   // 外观，和里面的描边
        bool canAdd;
        int checkedAt = -1;   // 全部棋子一共改过几次的时候算的

        public LookTable(LookView view) { table = new SerializedObject(view); }

        public LookView View => (LookView)table.targetObject;

        public void Draw(PieceAsset piece)
        {
            table.Update();
            DrawHeader();
            var rows = table.FindProperty("rows");
            DrawRow(piece, table.FindProperty("common"), row => GUI.Label(row, new GUIContent("默认", "下面没有一行合适时用它"), EditorStyles.miniLabel), "look");
            int removed = -1;
            for (int i = 0; i < rows.arraySize; i++)
            {
                var row = rows.GetArrayElementAtIndex(i);
                if (DrawRow(piece, row.FindPropertyRelative("look"), rect => DrawWhen(rect, piece, row), SuffixOf(row), removable: true)) removed = i;
            }
            if (removed >= 0) rows.DeleteArrayElementAtIndex(removed);
            piece.ToDef().Components.TryGet(out PieceColor color);
            if (OptionsOf(typeof(Colors), (int)color.Options).Count > 1)
                DrawRow(piece, table.FindProperty("random"), rect => GUI.Label(rect, new GUIContent("随机颜色", "关卡编辑器里，颜色留着随机的画它；空着就随便挑一种颜色来画。不会打进包"), EditorStyles.miniLabel), "random", editorOnly: true);

            if (CanAdd(piece) && CardScope.AddButton("加一行：颜色、方向、血量、里面有没有东西不同时，换个样子", out _)) AddMenu(piece, rows).ShowAsContext();
            table.ApplyModifiedProperties();
            GUILayout.Label("描边和动画存在外观预制体里，用同一个外观的棋子会一起变。", CardStyles.About);
        }

        // ---- 一行 ----

        static Rect[] Split(Rect row)
        {
            float each = (row.width - RemoveWidth - Columns.Length * Space) / Columns.Sum(column => column.Share), x = row.x;
            var cells = new Rect[Columns.Length];
            for (int i = 0; i < cells.Length; i++)
            {
                cells[i] = new Rect(x, row.y, each * Columns[i].Share, row.height);
                x = cells[i].xMax + Space;
            }
            return cells;
        }

        static void DrawHeader()
        {
            var cells = Split(EditorGUILayout.GetControlRect());
            for (int i = 0; i < cells.Length; i++) GUI.Label(cells[i], Columns[i].Name, EditorStyles.miniLabel);
        }

        /// <returns>点了这一行的移除。</returns>
        bool DrawRow(PieceAsset piece, SerializedProperty slot, Action<Rect> when, string name, bool removable = false, bool editorOnly = false)
        {
            var row = EditorGUILayout.GetControlRect();
            var cells = Split(row);
            when(cells[0]);
            DrawBody(cells[1], piece, slot, piece.name + "-" + name, editorOnly);
            var look = slot.objectReferenceValue as PieceLook;
            if (look != null) DrawInside(cells, look);
            return removable && GUI.Button(new Rect(row.xMax - RemoveWidth, row.y, RemoveWidth, row.height), new GUIContent("×", "去掉这一行。外观预制体还在"), CardStyles.Remove);
        }

        /// <summary>描边和三段动画，改的是外观预制体。</summary>
        void DrawInside(Rect[] cells, PieceLook look)
        {
            var data = Open(look);
            if (data.FindProperty("outline").objectReferenceValue is SpriteRenderer outline)
            {
                var picture = Open(outline);
                Field(cells[2], picture.FindProperty("m_Sprite"), "被彩球射中时亮出来");
                picture.ApplyModifiedProperties();
            }
            for (int i = 0; i < Clips.Length; i++)
            {
                var clip = data.FindProperty(Clips[i]);
                Field(cells[3 + i], clip, i == 0 ? "停在它的最后一帧，要把别的片段改过的都还原" : i == 1 ? "合成、组合出来时播一遍" : "掉下来落地时播一遍");
                if (clip.objectReferenceValue != null) LookPrefab.AddPlayer(data);
            }
            data.ApplyModifiedProperties();
        }

        SerializedObject Open(Object one)
        {
            if (open.TryGetValue(one, out var data)) data.Update();
            else open.Add(one, data = new SerializedObject(one));
            return data;
        }

        static void Field(Rect rect, SerializedProperty property, string tooltip)
        {
            Slot.Field(rect, GUIContent.none, property, brief: true);
            var now = property.objectReferenceValue;
            GUI.Label(rect, new GUIContent("", now == null ? tooltip : now.name + "\n" + tooltip));   // 格子窄，名字看不全
        }

        // ---- 本体 ----

        void DrawBody(Rect rect, PieceAsset piece, SerializedProperty slot, string name, bool editorOnly)
        {
            var now = slot.objectReferenceValue as PieceLook;
            var chosen = Slot.Look(rect, now == null ? null : now.gameObject);
            if (now != null) GUI.Label(rect, new GUIContent("", now.name + "\n拖一张图或一个特效进来就换掉本体；双击打开，能手动调位置和大小"));
            if (chosen == (now == null ? null : now.gameObject)) return;
            if (chosen == null) { slot.objectReferenceValue = null; return; }
            if (chosen is GameObject ready && ready.TryGetComponent(out PieceLook look)) { slot.objectReferenceValue = look; return; }

            string problem = LookPrefab.ProblemWith(chosen);
            if (problem != null) EditorUtility.DisplayDialog("不能放在这里", problem + "。", "知道了");
            else if (now != null && IsOwn(piece, now)) LookPrefab.SetBody(now, chosen);
            else
            {
                slot.objectReferenceValue = LookPrefab.Create(chosen, piece.name, name, editorOnly);
                table.ApplyModifiedProperties();
            }
            open.Clear();
            GUIUtility.ExitGUI();
        }

        /// <summary>只有这一行在用，换了本体不会改到别的。</summary>
        bool IsOwn(PieceAsset piece, PieceLook look)
            => AssetDatabase.GetAssetPath(look).StartsWith(PiecePrefab.ArtFolder + "/" + piece.name + "/", StringComparison.Ordinal)
               && View.All.Count(one => one == look) == 1 && PiecePrefab.WhoElseUses(piece, look).Count == 0;

        // ---- 什么时候 ----

        /// <summary>一格里写着几个条件，点开能改。</summary>
        static void DrawWhen(Rect rect, PieceAsset piece, SerializedProperty row)
        {
            string text = TextOf(row);
            if (!EditorGUI.DropdownButton(rect, new GUIContent(text.Length == 0 ? "选条件" : text, "几行都合适时，用条件最多的那一行"), FocusType.Passive, EditorStyles.miniPullDown)) return;
            var menu = new GenericMenu();
            foreach (var condition in ConditionsOf(piece))
            {
                int now = row.FindPropertyRelative(condition.Field).intValue;
                menu.AddItem(new GUIContent(condition.Name + "/不管"), now == 0, () => Set(row, condition.Field, 0));
                foreach (var (name, value) in condition.Options) menu.AddItem(new GUIContent(condition.Name + "/" + name), now == value, () => Set(row, condition.Field, value));
            }
            if (menu.GetItemCount() == 0) menu.AddDisabledItem(new GUIContent("这个棋子没有颜色、方向、几点血，也不藏东西，不是链条"));
            menu.DropDown(rect);

            static void Set(SerializedProperty row, string field, int value)
            {
                row.serializedObject.Update();
                row.FindPropertyRelative(field).intValue = value;
                row.serializedObject.ApplyModifiedProperties();
            }
        }

        static string TextOf(SerializedProperty row)
        {
            var parts = new List<string>();
            foreach (var (field, type) in new[] { ("color", typeof(Colors)), ("axis", typeof(Axes)), ("direction", typeof(Directions)), ("filled", typeof(Filled)), ("part", typeof(ChainPart)), ("walked", typeof(Walked)) })
            {
                int value = row.FindPropertyRelative(field).intValue;
                if (value != 0) parts.Add(Labels.Of(type).First(label => label.Value == value).Name);
            }
            int health = row.FindPropertyRelative("health").intValue;
            if (health != 0) parts.Add("血量 " + Mathf.Max(0, health));
            return string.Join(" · ", parts);
        }

        /// <summary>新做的外观预制体，文件名后面接什么。</summary>
        static string SuffixOf(SerializedProperty row)
        {
            var color = (Colors)row.FindPropertyRelative("color").intValue;
            var axis = (Axes)row.FindPropertyRelative("axis").intValue;
            var direction = (Directions)row.FindPropertyRelative("direction").intValue;
            var filled = (Filled)row.FindPropertyRelative("filled").intValue;
            var part = (ChainPart)row.FindPropertyRelative("part").intValue;
            var walked = (Walked)row.FindPropertyRelative("walked").intValue;
            int health = row.FindPropertyRelative("health").intValue;
            var parts = new[]
            {
                color == Colors.None ? "" : color.ToString(), axis == Axes.None ? "" : axis.ToString(), direction == Directions.None ? "" : direction.ToString(),
                health == 0 ? "" : Mathf.Max(0, health).ToString(), filled == 0 ? "" : filled.ToString(), part == 0 ? "" : part.ToString(), walked == 0 ? "" : walked == Walked.Yes ? "walked" : "still",
            };
            return string.Join("-", parts.Where(one => one.Length > 0).DefaultIfEmpty("look")).ToLowerInvariant();
        }

        struct Condition
        {
            public string Field, Name, All;
            public List<(string Name, int Value)> Options;
        }

        /// <summary>这种棋子的样子会因为什么而不同。只有一种可能的不列。</summary>
        static IEnumerable<Condition> ConditionsOf(PieceAsset piece)
        {
            var def = piece.ToDef();
            def.Components.TryGet(out PieceColor color);
            def.Components.TryGet(out PieceAxis axis);
            def.Components.TryGet(out Health health);
            bool walks = def.Components.TryGet(out Chain chain) && chain.Kind != ChainKind.TailRetracts;
            bool chained = def.Components.TryGet(out Chain _) || ChainOrder.Feeds(def, PieceLibrary.All().Where(other => !other.HasBrokenCards).Select(other => other.ToDef()));
            var all = new[]
            {
                new Condition { Field = "color", Name = "颜色", All = "每种颜色一行", Options = OptionsOf(typeof(Colors), (int)color.Options) },
                new Condition { Field = "axis", Name = "方向", All = "横竖各一行", Options = OptionsOf(typeof(Axes), (int)axis.Options) },
                new Condition { Field = "direction", Name = "朝向", All = "每个朝向一行", Options = OptionsOf(typeof(Directions), def.Components.TryGet(out PieceDirection _) || chained ? ~0 : 0) },
                new Condition { Field = "health", Name = "血量", All = "每少一点一行", Options = HealthsOf(def, health.Max) },
                new Condition { Field = "filled", Name = "里面", All = "有的、空的各一行", Options = OptionsOf(typeof(Filled), def.Components.TryGet(out Hides _) ? ~0 : 0) },
                new Condition { Field = "part", Name = "哪一节", All = "头、中间、尾各一行", Options = OptionsOf(typeof(ChainPart), chained ? ~0 : 0) },
                new Condition { Field = "walked", Name = "走过没有", All = "走过的、没走的各一行", Options = OptionsOf(typeof(Walked), walks ? ~0 : 0) },
            };
            return all.Where(condition => condition.Options.Count > (condition.Field == "health" ? 0 : 1));   // 满血就是「默认」，不列
        }

        /// <summary>打空了会留着的，才有「剩 0 点」。0 已经用来表示不管，所以存成 −1。</summary>
        static List<(string Name, int Value)> HealthsOf(PieceDef piece, int most)
        {
            var options = Enumerable.Range(1, Mathf.Max(0, most - 1)).Reverse().Select(left => ("剩 " + left + " 点", left)).ToList();
            bool stays = (piece.Components.TryGet(out ClearTogether together) && together.When == ClearWhen.AllEmptied) || (piece.Components.TryGet(out Producer producer) && producer.When == ProduceWhen.Emptied);
            if (stays) options.Add(("剩 0 点", -1));
            return options;
        }

        static List<(string Name, int Value)> OptionsOf(Type type, int options)
            => Labels.Of(type).Where(label => (options & label.Value) != 0).Select(label => (label.Name, label.Value)).ToList();

        /// <summary>有没有能加的行。接不接在链条上要看全部棋子，所以改过才重新算。</summary>
        bool CanAdd(PieceAsset piece)
        {
            int edits = PieceLibrary.All().Sum(EditorUtility.GetDirtyCount);
            if (edits != checkedAt) canAdd = ConditionsOf(piece).Any();
            checkedAt = edits;
            return canAdd;
        }

        static GenericMenu AddMenu(PieceAsset piece, SerializedProperty rows)
        {
            var menu = new GenericMenu();
            foreach (var condition in ConditionsOf(piece))
            {
                menu.AddItem(new GUIContent(condition.Name + "/" + condition.All), false, () => Add(condition.Field, condition.Options.Select(option => option.Value)));
                foreach (var (name, value) in condition.Options) menu.AddItem(new GUIContent(condition.Name + "/" + name), false, () => Add(condition.Field, new[] { value }));
            }
            return menu;

            void Add(string field, IEnumerable<int> values)
            {
                rows.serializedObject.Update();
                foreach (int value in values)
                {
                    rows.arraySize++;
                    var row = rows.GetArrayElementAtIndex(rows.arraySize - 1);   // Unity 会照抄前一行
                    foreach (string one in new[] { "color", "axis", "direction", "health", "filled", "part", "walked" }) row.FindPropertyRelative(one).intValue = one == field ? value : 0;
                    row.FindPropertyRelative("look").objectReferenceValue = null;
                }
                rows.serializedObject.ApplyModifiedProperties();
            }
        }
    }
}
