using System;
using System.Collections.Generic;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>「传送」：只送哪种棋子，不选就是能动的都送。朝哪边在关卡里单独设。</summary>
    [Serializable]
    public sealed class BeltCard : ComponentCard<Belt>
    {
        [SerializeField] PieceAsset only;

        public override IEnumerable<PieceAsset> References { get { yield return only; } }

        protected override Belt Resolve(Belt value, Func<PieceAsset, PieceRef> find)
        {
            value.Only = find(only);
            return value;
        }

#if UNITY_EDITOR
        public override void DrawInspector(CardGui gui) => gui.Piece(nameof(Belt.Only), nameof(only), "能动的都送");
#endif
    }
}
