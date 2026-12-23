using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>
    /// 一种棋子，在 Inspector 里编辑。全部直接放在 <see cref="Folder"/> 里，不分子文件夹，文件名就是棋子的编号。
    /// 预制体、图、特效不放在这里，在 Assets/HotUpdate/Art/Pieces。
    /// <para>玩法数据只在这里改：保存时自动导出成内容文件，游戏和后端读的都是导出的那份。
    /// 游戏运行时只从这里取预制体，没有选就用 Fallback。</para>
    /// </summary>
    [CreateAssetMenu(menuName = "Match3/棋子", fileName = "piece")]
    public sealed class PieceAsset : ScriptableObject
    {
        public const string Folder = "Assets/HotUpdate/Pieces";
        public static string PathOf(string id) => Folder + "/" + id + ".asset";

        [SerializeField] string displayName = "";
        [SerializeField, Min(1)] int width = 1;
        [SerializeField, Min(1)] int height = 1;
        [SerializeField] Layer layer;
        [SerializeField] GameObject prefab;
        [SerializeReference] List<ComponentCard> cards = new List<ComponentCard>();

        public string DisplayName => displayName;
        public GameObject Prefab => prefab;
        public IReadOnlyList<ComponentCard> Cards => cards;

        /// <summary>核心认识的棋子定义。</summary>
        public PieceDef ToDef() => new PieceDef(name, displayName, new Blueprint(cards.Select(card => card.ToValue())), layer, width, height);

#if UNITY_EDITOR
        /// <summary>有卡片的代码被删掉或改了名，读不出来了。</summary>
        public bool HasBrokenCards => cards.Contains(null);

        public bool Has(ComponentType component) => cards.Any(card => card != null && card.Component == component);

        /// <summary>加一个组件，它依赖的也一起带上。</summary>
        public void Add(ComponentType component)
        {
            if (Has(component)) return;
            foreach (var needed in component.Requires) Add(needed);
            cards.Add(ComponentCard.New(component));
            cards.Sort((a, b) => a.Component.Index.CompareTo(b.Component.Index));
        }

        /// <summary>移除一个组件，依赖它的也一起移除。</summary>
        public void Remove(ComponentType component)
        {
            foreach (var other in DependentsOf(component)) Remove(other);
            cards.RemoveAll(card => card.Component == component);
        }

        /// <summary>这个棋子身上，直接依赖 <paramref name="component"/> 的组件。</summary>
        public List<ComponentType> DependentsOf(ComponentType component)
            => cards.Where(card => card != null && card.Component.Requires.Contains(component)).Select(card => card.Component).ToList();
#endif
    }
}
