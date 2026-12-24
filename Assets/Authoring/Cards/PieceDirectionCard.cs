using System;
using Match3.Game;

namespace Match3.Authoring
{
    /// <summary>「方向-四向」没有参数，每一颗朝哪边在关卡里单独设。</summary>
    [Serializable]
    public sealed class PieceDirectionCard : ComponentCard<PieceDirection> { }
}
