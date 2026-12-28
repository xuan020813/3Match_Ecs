using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>
    /// 一种道具，在棋子窗口的「道具」里编辑。都放在 <see cref="Folder"/> 里，文件名就是道具的编号，写在录像里。
    /// <para>玩法数据只在这里改：保存时自动导出成内容文件，游戏和后端读的都是导出的那份。游戏运行时只从这里取图标、特效和先后。</para>
    /// </summary>
    [CreateAssetMenu(menuName = "Match3/道具", fileName = "booster")]
    public sealed class BoosterAsset : ScriptableObject
    {
        public const string Folder = "Assets/HotUpdate/Boosters";

        [SerializeField] string displayName = "";
        [SerializeField] BoosterPick pick;
        [SerializeField] BoosterTargets targets;
        [SerializeField] bool endsTurn = true;
        [SerializeReference] List<ComponentCard> effects = new List<ComponentCard>();

        [SerializeField] Sprite icon;
        [SerializeField] GameObject fx;
        [SerializeField, Min(0f)] float hitAt;
        [SerializeField] int order;

        public string DisplayName => displayName;
        public BoosterPick Pick => pick;
        public BoosterTargets Targets => targets;
        public bool EndsTurn => endsTurn;
        public IReadOnlyList<ComponentCard> Effects => effects;

        public Sprite Icon => icon;
        /// <summary>用的时候播在选的那一格上，没有就不播。</summary>
        public GameObject Fx => fx;
        /// <summary>特效播到第几秒算敲到，棋盘上的事从这时开始。</summary>
        public float HitAt => hitAt;
        /// <summary>在道具栏里排第几，小的在前。不导出。</summary>
        public int Order => order;

        /// <summary>核心认识的道具定义。</summary>
        /// <param name="pieces">参数里选的棋子，变成它在这里排第几个。不在里面的当作没有选。</param>
        public BoosterDef ToDef(IReadOnlyList<PieceAsset> pieces = null)
            => new BoosterDef(name, displayName, pick, new Blueprint(effects.Select(card => card.ToValue(pieces))), targets, endsTurn);

        /// <summary>参数里选的棋子。选过又被删掉的也在里面，那时它等于 null。</summary>
        public IEnumerable<(ComponentCard Card, PieceAsset Piece)> References
            => effects.Where(card => card != null).SelectMany(card => card.References.Where(piece => !PieceAsset.IsUnset(piece)), (card, piece) => (card, piece));

        /// <summary>道具栏里的先后，一样的按编号。</summary>
        public static IEnumerable<BoosterAsset> Sorted(IEnumerable<BoosterAsset> boosters) => boosters.OrderBy(booster => booster.order).ThenBy(booster => booster.name, System.StringComparer.Ordinal);

#if UNITY_EDITOR
        /// <summary>有卡片的代码被删掉或改了名，读不出来了。</summary>
        public bool HasBrokenCards => effects.Contains(null);

        public bool Has(ComponentType effect) => effects.Any(card => card != null && card.Component == effect);

        /// <summary>加一种效果，照 <see cref="BoosterEffects.All"/> 的先后放。</summary>
        public void Add(ComponentType effect)
        {
            if (Has(effect)) return;
            effects.Add(ComponentCard.New(effect));
            var known = BoosterEffects.All.ToList();
            effects.Sort((a, b) => known.IndexOf(a.Component).CompareTo(known.IndexOf(b.Component)));
        }

        public void Remove(ComponentType effect) => effects.RemoveAll(card => card != null && card.Component == effect);
#endif
    }
}
