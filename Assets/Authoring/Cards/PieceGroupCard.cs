using System;
using Match3.Game;

namespace Match3.Authoring
{
    /// <summary>「编号」没有参数，每一颗的组号在关卡里单独设。</summary>
    [Serializable]
    public sealed class PieceGroupCard : ComponentCard<PieceGroup> { }
}
