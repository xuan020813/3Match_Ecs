using System;
using Match3.Game;

namespace Match3.Authoring
{
    /// <summary>「颜色受击」：选一种类型。每种颜色能打几次在关卡里单独设。</summary>
    [Serializable]
    public sealed class ColorHitCard : ComponentCard<ColorHit> { }
}
