using System;
using Match3.Game;

namespace Match3.Authoring
{
    /// <summary>「方向-横竖」：可以是哪几种。</summary>
    [Serializable]
    public sealed class PieceAxisCard : ComponentCard<PieceAxis>
    {
#if UNITY_EDITOR
        protected override PieceAxis Blank => new PieceAxis { Options = Axes.Horizontal | Axes.Vertical };
#endif
    }
}
