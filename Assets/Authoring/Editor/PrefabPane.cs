using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Match3.Client;
using Match3.Ecs;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring.Editor
{
    /// <summary>
    /// 棋子窗口的右边：最上面选沿用谁的外观，中间预览，下面是一张张画面卡片，跟着左边的数据组件增减，人只往格子里拖东西。
    /// 改的都直接存在预制体上，怎么增减在 <see cref="PiecePrefab"/>。
    /// </summary>
    sealed class PrefabPane
    {
        /// <summary>一张画面卡片。</summary>
        sealed class Card
        {
            public PieceViewPart Part;
            public SerializedObject Data;
            public string Title, Note;
            public bool Used, Configured;
            public int Version;   // 改过几次，没变就不用重新比
            /// <summary>数据里没有了，但还有别的棋子要用，所以不能移除。</summary>
            public string NeededBy;
        }

        readonly PreviewPanel preview = new PreviewPanel();
        readonly Dictionary<GameObject, string> names = new Dictionary<GameObject, string>();
        List<Card> cards = new List<Card>();
        List<GameObject> parents;   // 可以沿用哪些
        HashSet<Type> known;   // 上一次有哪些画面组件，换了棋子就重新算
        SerializedObject common;
        BodyView body;
        SerializedObject bodyData;
        Vector2 scroll;

        /// <summary>预览正在播，窗口要不停重画。</summary>
        public bool Playing => preview.Playing;

        public void Draw(PieceAsset piece)
        {
            if (piece.Prefab == null)
            {
                Clear();
                EditorGUILayout.LabelField("还没有预制体，游戏里只有边框和名字。", EditorStyles.wordWrappedMiniLabel);
                if (GUILayout.Button("生成预制体", GUILayout.Width(90f))) PiecePrefab.SetPrefab(piece, PiecePrefab.Create(piece.name, piece));
                return;
            }
            if (!piece.Prefab.TryGetComponent(out PieceView root))
            {
                EditorGUILayout.HelpBox("预制体 " + piece.Prefab.name + " 的根上没有 PieceView，不能当棋子用。", MessageType.Error);
                if (GUILayout.Button("换成自动生成的", GUILayout.Width(110f))) PiecePrefab.SetPrefab(piece, PiecePrefab.Create(piece.name, piece));
                return;
            }
            if (Event.current.type == EventType.Layout)
            {
                PiecePrefab.Sync(piece, undoable: false);   // 在别处改过数据，或者撤销过
                Collect(piece, root);
            }
            DrawParent(piece.Prefab);
            preview.Draw(piece, root);
            using (var view = new EditorGUILayout.ScrollViewScope(scroll))
            {
                scroll = view.scrollPosition;
                DrawCommon(piece, root);
                foreach (var card in cards) DrawCard(piece, card);
            }
        }

        /// <summary>换了棋子，或窗口关掉时调用。</summary>
        public void Clear()
        {
            Refresh();
            known = null;
            scroll = Vector2.zero;
        }

        /// <summary>预制体可能重新导入过，都重新读一遍。看到哪里还是哪里。</summary>
        public void Refresh()
        {
            cards.Clear();
            names.Clear();
            parents = null;
            common = bodyData = null;
            body = null;
            preview.Dispose();
        }

        /// <summary>有哪些卡片。一次重画里要一直不变，所以只在排版时算。</summary>
        void Collect(PieceAsset piece, PieceView root)
        {
            if (common == null || common.targetObject != root) common = new SerializedObject(root);
            if (!root.TryGetComponent(out BodyView found)) body = null;
            else if (body != found || bodyData == null) bodyData = new SerializedObject(body = found);

            var before = cards;
            cards = new List<Card>();
            var baseParts = AssetDatabase.LoadAssetAtPath<GameObject>(PiecePrefab.Base).GetComponents<PieceViewPart>().Select(part => part.GetType()).ToList();
            foreach (var part in root.GetComponents<PieceViewPart>()
                         .Where(part => !(part is BodyView) && !(part is FallbackView))
                         .OrderBy(part => baseParts.Contains(part.GetType())).ThenBy(part => PiecePrefab.ComponentOf(part.GetType())?.Index ?? int.MaxValue))
            {
                var last = before.FirstOrDefault(old => old.Part == part);
                int version = EditorUtility.GetDirtyCount(part);
                bool used = PiecePrefab.IsUsed(piece, part), configured = last != null && last.Version == version ? last.Configured : PiecePrefab.IsConfigured(part);
                if (known != null && !known.Contains(part.GetType()) && PrefabUtility.GetCorrespondingObjectFromSource(part) == null)
                    SessionState.SetBool(KeyOf(piece, part.GetType().Name), true);   // 刚加上的，展开等人往里放
                if (!used && !configured) continue;   // 沿用来的，但这个棋子没有对应的数据
                var card = new Card
                {
                    Part = part,
                    Data = last?.Data ?? new SerializedObject(part),
                    Version = version,
                    Title = part.GetType().GetCustomAttribute<LabelAttribute>()?.Name ?? part.GetType().Name,
                    Used = used,
                    Configured = configured,
                };
                if (!used) card.NeededBy = string.Join("、", PiecePrefab.WhoElseNeeds(piece, part).Select(PieceList.TitleOf));
                card.Note = NoteOf(card);
                cards.Add(card);
            }
            known = new HashSet<Type>(root.GetComponents<PieceViewPart>().Select(part => part.GetType()));
        }

        string NameOf(GameObject prefab) => names.TryGetValue(prefab, out string name) ? name : names[prefab] = PiecePrefab.NameOf(prefab);

        string NoteOf(Card card)
        {
            if (!card.Used) return card.NeededBy.Length == 0 ? "数据里没有了" : "数据里没有了，" + card.NeededBy + "还在用";
            var component = PiecePrefab.ComponentOf(card.Part.GetType());
            string from = component == null ? "" : "来自「" + component.Name + "」";
            if (card.Configured) return from;
            var source = PrefabUtility.GetCorrespondingObjectFromSource(card.Part);
            return from + (source == null ? "，还没有配" : "，用" + NameOf(source.gameObject) + "的");
        }

        // ---- 外观沿用 ----

        void DrawParent(GameObject prefab)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var parent = PiecePrefab.ParentOf(prefab);
                parents ??= PiecePrefab.ParentChoices(prefab);
                int now = parents.IndexOf(parent);
                var label = new GUIContent("外观沿用", "没有自己配的地方，就和它一样；它改了也跟着变");
                using (new EditorGUI.DisabledScope(parent == null))
                {
                    int chosen = EditorGUILayout.Popup(label, now, parents.Select(NameOf).ToArray());
                    if (chosen != now) SetParent(prefab, parents[chosen]);
                }
                if (GUILayout.Button(new GUIContent("打开预制体", "要手动调位置、大小时用。平时不用打开"), GUILayout.Width(78f))) AssetDatabase.OpenAsset(prefab);
            }
        }

        void SetParent(GameObject prefab, GameObject parent)
        {
            string problem = PiecePrefab.ProblemWithRebuilding(prefab);
            if (problem != null) EditorUtility.DisplayDialog("不能换", problem + "。", "知道了");
            else
            {
                PiecePrefab.SetParent(prefab, parent);
                Refresh();
            }
            GUIUtility.ExitGUI();
        }

        // ---- 卡片 ----

        void DrawCommon(PieceAsset piece, PieceView root)
        {
            using (var box = Open("公用", "每个棋子都有", piece, "公用", true))
            {
                if (!box.Open) return;
                bool colored = piece.Has(Game.GameComponents.All.Get<Game.PieceColor>());
                string byColor = colored ? "，按颜色的在「颜色」里配" : "";
                PieceViewEditor.DrawSprite(root.Main, "主图", body != null ? "。有本体动画，可以空着" : byColor);
                if (root.Outline != null) PieceViewEditor.DrawSprite(root.Outline, "描边", byColor);
                DrawBody(piece.Prefab);
                PieceViewPartEditor.Draw(common, "main", "outline", "anim", "holdSeconds");   // 前三个是底板搭好的；占用该格在时间轴最下面一行改
            }
        }

        void DrawBody(GameObject prefab)
        {
            var now = PiecePrefab.BodyOf(prefab);
            var chosen = Slot.Prefab(new GUIContent("本体动画", "自己会动的主图，例如转着的螺旋桨。选好以后下面能配它在各个时刻播哪一段"), now, Slot.Optional);
            if (chosen != now)
            {
                string problem = chosen == null ? null : PiecePrefab.ProblemWithBody(chosen);
                if (problem != null) EditorUtility.DisplayDialog("不能放在这里", problem + "。", "知道了");
                else
                {
                    PiecePrefab.SetBody(prefab, chosen);
                    Refresh();
                }
                GUIUtility.ExitGUI();
            }
            if (body == null) return;
            EditorGUI.indentLevel++;
            PieceViewPartEditor.Draw(bodyData, "player");
            EditorGUI.indentLevel--;
        }

        void DrawCard(PieceAsset piece, Card card)
        {
            // 沿用来的、没配过的先收起来，自己配过的展开。
            using (var box = Open(card.Title, card.Note, piece, card.Part.GetType().Name, card.Configured, warn: !card.Used))
            {
                if (!box.Open) return;
                string responds = RespondsTo(card.Part.GetType());
                if (responds.Length > 0) GUILayout.Label(responds, CardStyles.About);
                PieceViewPartEditor.Draw(card.Data, card.Part.UnusedBy(piece.ToDef()));
                if (card.Used || card.NeededBy.Length > 0 || !GUILayout.Button("移除这张卡片")) return;
                PiecePrefab.Remove(card.Part);
                cards.Clear();
                GUIUtility.ExitGUI();
            }
        }

        /// <summary>能折叠的卡片，人折叠过就记着，关掉 Unity 才忘。</summary>
        static CardScope Open(string title, string note, PieceAsset piece, string key, bool first, bool warn = false)
        {
            key = KeyOf(piece, key);
            bool open = SessionState.GetBool(key, first);
            var box = new CardScope(title, note, open: open, warn: warn);
            if (box.Open != open) SessionState.SetBool(key, box.Open);
            return box;
        }

        static string KeyOf(PieceAsset piece, string key) => "Match3.Card." + piece.name + "." + key;

        /// <summary>重写了哪些时刻，就响应哪些。</summary>
        static string RespondsTo(Type part)
        {
            var names = Moments.Where(moment => part.GetMethod(moment.Method)?.DeclaringType == part).Select(moment => moment.Name).ToArray();
            return names.Length == 0 ? "" : "响应：" + string.Join("、", names);
        }

        static readonly (string Method, string Name)[] Moments =
        {
            (nameof(PieceViewPart.OnShow), "上场"),
            (nameof(PieceViewPart.OnMade), "生成"),
            (nameof(PieceViewPart.OnSwap), "交换"),
            (nameof(PieceViewPart.OnBlocked), "换不动"),
            (nameof(PieceViewPart.OnDrop), "下落"),
            (nameof(PieceViewPart.OnLand), "落地"),
            (nameof(PieceViewPart.OnDying), "前摇"),
            (nameof(PieceViewPart.OnDied), "死亡"),
        };
    }
}
