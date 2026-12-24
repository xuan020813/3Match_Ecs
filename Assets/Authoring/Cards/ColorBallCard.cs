using System;
using System.Collections.Generic;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>「彩球」：选几种颜色，直接消除还是转换为哪种棋子。</summary>
    [Serializable]
    public sealed class ColorBallCard : ComponentCard<ColorBall>
    {
        [SerializeField] PieceAsset into;

        public override IEnumerable<PieceAsset> References { get { yield return into; } }

        protected override ColorBall Resolve(ColorBall value, Func<PieceAsset, PieceRef> find)
        {
            value.Into = find(into);
            return value;
        }

#if UNITY_EDITOR
        public override void DrawInspector(CardGui gui)
        {
            gui.Number(nameof(ColorBall.Count));
            gui.Piece(nameof(ColorBall.Into), nameof(into), "不转换，直接消除");
        }
#endif
    }
}
