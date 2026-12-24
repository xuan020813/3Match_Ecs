using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>「产出」：什么时候，放出什么，几个，放在哪。铺草地的不放棋子，「范围」只有「周围一片」用得到；用不到的不显示，也不导出。</summary>
    [Serializable]
    public sealed class ProducerCard : ComponentCard<Producer>
    {
        [SerializeField] List<PieceAsset> pieces = new List<PieceAsset>();

        public override IEnumerable<PieceAsset> References => Value.Waters == YesNo.Yes ? Enumerable.Empty<PieceAsset>() : pieces;

        protected override Producer Resolve(Producer value, Func<PieceAsset, PieceRef> find)
        {
            if (value.Waters == YesNo.Yes) (value.Count, value.SameColor) = (0, YesNo.No);
            else value.Pieces = PieceSet.Of(pieces.Select(find));
            if (value.Where != ProduceWhere.Around) value.Area = default;
            return value;
        }

#if UNITY_EDITOR
        protected override Producer Blank => new Producer { Count = 1, Area = new Area(AreaShape.Square, 3) };

        public override void DrawInspector(CardGui gui)
        {
            bool waters = gui.Read(nameof(Producer.Waters)) == (int)YesNo.Yes;
            gui.Choice(nameof(Producer.When));
            if (!waters) gui.Pieces(nameof(Producer.Pieces), nameof(pieces));
            gui.Check(nameof(Producer.Waters));
            if (!waters)
            {
                gui.Check(nameof(Producer.SameColor));
                gui.Number(nameof(Producer.Count));
            }
            gui.Choice(nameof(Producer.Where));
            if (gui.Read(nameof(Producer.Where)) == (int)ProduceWhere.Around) gui.AreaGrid(nameof(Producer.Area));
        }
#endif
    }
}
