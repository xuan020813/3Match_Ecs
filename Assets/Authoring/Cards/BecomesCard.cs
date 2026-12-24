using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>「变成」：到了哪个时候，变成什么。</summary>
    [Serializable]
    public sealed class BecomesCard : ComponentCard<Becomes>
    {
        [SerializeField] FateChoice eachTurn, goalDone, spent;
        [SerializeField] PieceAsset whose;

        public override IEnumerable<PieceAsset> References => new[] { eachTurn, goalDone, spent }.Where(choice => choice.Turns).Select(choice => choice.Into).Append(whose);

        protected override Becomes Resolve(Becomes value, Func<PieceAsset, PieceRef> find)
        {
            value.EachTurn = eachTurn.ToFate(find);
            value.GoalDone = goalDone.ToFate(find);
            value.Whose = find(whose);
            value.Spent = spent.ToFate(find);
            return value;
        }

#if UNITY_EDITOR
        public override void DrawInspector(CardGui gui)
        {
            gui.Fate(nameof(Becomes.EachTurn), nameof(eachTurn));
            gui.Fate(nameof(Becomes.GoalDone), nameof(goalDone));
            gui.Piece(nameof(Becomes.Whose), nameof(whose), "它自己的");
            gui.Check(nameof(Becomes.Waits));
            gui.Fate(nameof(Becomes.Spent), nameof(spent));
        }
#endif
    }
}
