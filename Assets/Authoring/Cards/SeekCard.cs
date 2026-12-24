using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>「寻路」：选哪里、飞几次、落地打什么。</summary>
    [Serializable]
    public sealed class SeekCard : ComponentCard<Seek>
    {
        [SerializeField] List<PieceAsset> pieces = new List<PieceAsset>();

        public override IEnumerable<PieceAsset> References => pieces;

        protected override Seek Resolve(Seek value, Func<PieceAsset, PieceRef> find)
        {
            value.Pieces = PieceSet.Of(pieces.Select(find));
            return value;
        }

#if UNITY_EDITOR
        protected override Seek Blank => new Seek
        {
            Order = new SeekOrder(new[] { SeekRule.Cover, SeekRule.Goal, SeekRule.Obstacle, SeekRule.Indirect, SeekRule.ExplosionOnly, SeekRule.LowestHealth }),
            Count = 1,
            Kind = DamageKinds.Explosion,
            Area = new Area(AreaShape.Cell),
            Damage = 1,
        };
#endif
    }
}
