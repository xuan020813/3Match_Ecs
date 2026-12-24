using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>「同组消除」：什么条件。等哪种棋子，选了「某种棋子都没了」才用得到。</summary>
    [Serializable]
    public sealed class ClearTogetherCard : ComponentCard<ClearTogether>
    {
        [SerializeField] PieceAsset kind;

        public override IEnumerable<PieceAsset> References => Value.When == ClearWhen.KindGone ? new[] { kind } : Enumerable.Empty<PieceAsset>();

        protected override ClearTogether Resolve(ClearTogether value, Func<PieceAsset, PieceRef> find)
        {
            if (value.When == ClearWhen.KindGone) value.Kind = find(kind);
            return value;
        }

#if UNITY_EDITOR
        public override void DrawInspector(CardGui gui)
        {
            gui.Choice(nameof(ClearTogether.When));
            if (gui.Read(nameof(ClearTogether.When)) == (int)ClearWhen.KindGone) gui.Piece(nameof(ClearTogether.Kind), nameof(kind), "（还没有选）");
        }
#endif
    }
}
