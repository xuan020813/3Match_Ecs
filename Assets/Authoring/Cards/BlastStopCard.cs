using System;
using Match3.Game;

namespace Match3.Authoring
{
    /// <summary>「阻挡爆炸」：挡哪几种一直打到边的范围。</summary>
    [Serializable]
    public sealed class BlastStopCard : ComponentCard<BlastStop>
    {
#if UNITY_EDITOR
        protected override BlastStop Blank => new BlastStop { Shapes = BlastShapes.Line | BlastShapes.LineCross };
#endif
    }
}
