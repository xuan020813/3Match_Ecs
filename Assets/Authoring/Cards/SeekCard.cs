using System;
using Match3.Game;

namespace Match3.Authoring
{
    /// <summary>「寻路」：选哪里、飞几次、落地打什么。</summary>
    [Serializable]
    public sealed class SeekCard : ComponentCard<Seek>
    {
#if UNITY_EDITOR
        protected override Seek Blank => new Seek
        {
            Order = new SeekOrder(new[] { SeekRule.Cover, SeekRule.Goal, SeekRule.Obstacle, SeekRule.ExplosionOnly, SeekRule.LowestHealth }),
            Count = 1,
            Kind = DamageKinds.Explosion,
            Area = new Area(AreaShape.Cell),
            Damage = 1,
        };
#endif
    }
}
