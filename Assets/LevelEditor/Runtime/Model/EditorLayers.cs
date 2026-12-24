using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;

namespace Match3.LevelEditor
{
    /// <summary>层栏上的一层。</summary>
    sealed class EditorLayer
    {
        public EditorLayer(string id, string name, string glyph, bool custom, Func<PieceDef, bool> has) { Id = id; Name = name; Glyph = glyph; Custom = custom; Has = has; }

        public string Id { get; }
        public string Name { get; }
        /// <summary>空的就用画出来的图形。</summary>
        public string Glyph { get; }
        /// <summary>自己加的，不是原来就有的。</summary>
        public bool Custom { get; }
        /// <summary>这种棋子算不算在这一层。null 是开局随机放的，算在棋子层。</summary>
        public Func<PieceDef, bool> Has { get; }
        public bool Hidden;
        public bool Locked;
    }

    /// <summary>
    /// 层栏的状态：哪些藏起来、哪些锁着、哪一层置顶。藏着的和锁着的都改不了；置顶时别的层变灰，橡皮也只擦这一层。
    /// 一个棋子可以又在棋子层、又在几个自定义层里，只要有一层藏着或锁着就算。
    /// </summary>
    sealed class EditorLayers
    {
        /// <summary>自定义层最多几个，层栏第二行放得下这么多。</summary>
        public const int MostCustom = 5;
        /// <summary>空出 F5 给试玩。地面层、标记是后来加的，用 F11、F12，别的层就都不用换键。</summary>
        static readonly string[] Keys = { "F2", "F3", "F4", "F11", "F12", "F6", "F7", "F8", "F9", "F10" };

        readonly List<EditorLayer> all = new List<EditorLayer>
        {
            new EditorLayer("cells", "格子", "▦", false, _ => false),
            new EditorLayer("main", "棋子层", "●", false, piece => piece == null || piece.Layer == Layer.Main),
            new EditorLayer("cover", "覆盖层", "▢", false, piece => piece != null && piece.Layer == Layer.Cover),
            new EditorLayer("ground", "地面层", "▤", false, piece => piece != null && piece.Layer == Layer.Ground),
            new EditorLayer("marks", "标记", "", false, _ => false),
        };

        public IReadOnlyList<EditorLayer> All => all;
        public EditorLayer Cells => all[0];
        /// <summary>出口、出生格、有水，里面没有棋子。</summary>
        public EditorLayer Marks => all[4];
        /// <summary>标记没有藏起来，也没有因为别的层置顶而变灰。</summary>
        public bool MarksShown => !Marks.Hidden && (Focus == null || Focus == Marks);
        /// <summary>置顶的那一层，null 是都照原样。</summary>
        public EditorLayer Focus { get; private set; }

        /// <summary>换成这些自定义层，编号没变的还记着是不是藏着、锁着。</summary>
        public void SetCustom(IEnumerable<EditorLayer> custom)
        {
            var old = all.Where(layer => layer.Custom).ToDictionary(layer => layer.Id);
            all.RemoveAll(layer => layer.Custom);
            foreach (var layer in custom.Take(MostCustom))
            {
                if (old.TryGetValue(layer.Id, out var was)) { layer.Hidden = was.Hidden; layer.Locked = was.Locked; }
                all.Add(layer);
            }
            Focus = Focus == null ? null : all.Find(layer => layer.Id == Focus.Id);
        }

        public string KeyOf(EditorLayer layer) => Keys[all.IndexOf(layer)];

        /// <summary>点一下置顶，再点一次回到全部。</summary>
        public void Toggle(EditorLayer layer) => Focus = Focus == layer ? null : layer;
        public void ShowAll() => Focus = null;

        /// <summary>F1 回到全部，其余是各层；没有对应的层就返回 false。</summary>
        public bool Press(string key)
        {
            if (key == "F1") { ShowAll(); return true; }
            var layer = all.Find(one => KeyOf(one) == key);
            if (layer != null) Toggle(layer);
            return layer != null;
        }

        // ---- 一种棋子现在怎么样，null 都是开局随机放的 ----

        public bool Visible(PieceDef piece) => !all.Exists(layer => layer.Hidden && layer.Has(piece));
        public bool Locked(PieceDef piece) => all.Exists(layer => layer.Locked && layer.Has(piece));
        /// <summary>在置顶的那一层里；没有置顶的就都算。</summary>
        public bool InFocus(PieceDef piece) => Focus == null || Focus.Has(piece);

        /// <summary>为什么不能动它，能动就是 null。</summary>
        public string WhyNot(PieceDef piece) => all.Where(layer => layer.Has(piece)).Select(WhyNot).FirstOrDefault(why => why != null);

        public static string WhyNot(EditorLayer layer) => layer.Locked ? "「" + layer.Name + "」锁着" : layer.Hidden ? "「" + layer.Name + "」藏着" : null;
    }
}
