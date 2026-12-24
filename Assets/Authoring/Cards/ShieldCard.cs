using System;
using Match3.Game;

namespace Match3.Authoring
{
    /// <summary>「护盾」：前几点血，那时吃哪类伤害。</summary>
    [Serializable]
    public sealed class ShieldCard : ComponentCard<Shield>
    {
#if UNITY_EDITOR
        protected override Shield Blank => new Shield { Count = 1, Takes = DamageKinds.Explosion };
#endif
    }
}
