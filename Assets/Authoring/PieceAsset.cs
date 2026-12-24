using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>
    /// 一种棋子，在 Inspector 里编辑。都放在 <see cref="Folder"/> 里，子文件夹随便分，只是为了好找；文件名就是棋子的编号，全部棋子里不能重复。
    /// 预制体、图、特效不放在这里，在 Assets/HotUpdate/Art/Pieces。
    /// <para>玩法数据只在这里改：保存时自动导出成内容文件，游戏和后端读的都是导出的那份。
    /// 游戏运行时只从这里取预制体。预制体由编辑器自动建好，见 PiecePrefab。</para>
    /// </summary>
    [CreateAssetMenu(menuName = "Match3/棋子", fileName = "piece")]
    public sealed class PieceAsset : ScriptableObject
    {
        public const string Folder = "Assets/HotUpdate/Pieces";

        [SerializeField] string displayName = "";
        [SerializeField, Min(1)] int width = 1;
        [SerializeField, Min(1)] int height = 1;
        [SerializeField] Layer layer;
        [SerializeField] bool brush = true;
        [SerializeField] GameObject prefab;
        [SerializeReference] List<ComponentCard> cards = new List<ComponentCard>();

        public string DisplayName => displayName;
        public GameObject Prefab => prefab;
        /// <summary>独立笔刷：做关卡时能不能单独摆它。组合出来的那些不能，它们只在玩的时候出现。只给编辑器用，不导出。</summary>
        public bool IsBrush => brush;
        public IReadOnlyList<ComponentCard> Cards => cards;

        /// <summary>核心认识的棋子定义。</summary>
        /// <param name="pieces">参数里选的别的棋子，变成它在这里排第几个。不在里面的当作没有选。</param>
        public PieceDef ToDef(IReadOnlyList<PieceAsset> pieces = null)
            => new PieceDef(name, displayName, new Blueprint(cards.Select(card => card.ToValue(pieces))), layer, width, height);

        /// <summary>参数里选的别的棋子。选过又被删掉的也在里面，那时它等于 null。</summary>
        public IEnumerable<(ComponentCard Card, PieceAsset Piece)> References
            => cards.Where(card => card != null).SelectMany(card => card.References.Where(piece => !IsUnset(piece)), (card, piece) => (card, piece));

        /// <summary>这一格从来没有选过棋子。选过以后又被删掉的不算，那是一个问题。</summary>
        public static bool IsUnset(PieceAsset piece) => ReferenceEquals(piece, null) || (piece == null && piece.GetInstanceID() == 0);

#if UNITY_EDITOR
        /// <summary>编号是 <paramref name="id"/> 的资产在哪里，不管在哪个子文件夹。没有就是空的，多于一个就是重复了。</summary>
        public static string[] PathsOf(string id)
        {
            if (!System.IO.Directory.Exists(Folder)) return new string[0];
            return System.IO.Directory.GetFiles(Folder, id + ".asset", System.IO.SearchOption.AllDirectories)
                .Select(path => path.Replace('\\', '/')).OrderBy(path => path, System.StringComparer.Ordinal).ToArray();
        }

        /// <summary>同上，没有就是 null。</summary>
        public static string PathOf(string id) => PathsOf(id).FirstOrDefault();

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
