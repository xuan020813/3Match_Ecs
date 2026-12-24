using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>「往上走」：什么时候走。看哪种棋子，选了「消除指定棋子时」才用得到。</summary>
    [Serializable]
    public sealed class ClimbCard : ComponentCard<Climb>
    {
        [SerializeField] PieceAsset cleared;

        public override IEnumerable<PieceAsset> References => Value.When == ClimbTime.EachCleared ? new[] { cleared } : Enumerable.Empty<PieceAsset>();

        protected override Climb Resolve(Climb value, Func<PieceAsset, PieceRef> find)
        {
            if (value.When == ClimbTime.EachCleared) value.Cleared = find(cleared);
            return value;
        }

#if UNITY_EDITOR
        public override void DrawInspector(CardGui gui)
        {
            gui.Choice(nameof(Climb.When));
            if (gui.Read(nameof(Climb.When)) == (int)ClimbTime.EachCleared) gui.Piece(nameof(Climb.Cleared), nameof(cleared), "（还没有选）");
        }
#endif
    }
}
