using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>「棋子目标」：能收集哪些。收集什么、几个，在关卡里给每一组写。</summary>
    [Serializable]
    public sealed class PieceGoalCard : ComponentCard<PieceGoal>
    {
        [SerializeField] List<PieceAsset> allowed = new List<PieceAsset>();

        public override IEnumerable<PieceAsset> References => allowed;

        protected override PieceGoal Resolve(PieceGoal value, Func<PieceAsset, PieceRef> find)
        {
            value.Allowed = PieceSet.Of(allowed.Select(find));
            return value;
        }
    }
}
