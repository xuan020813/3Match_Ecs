using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>同色连成形状时一起被消除。有哪些形状由棋盘规则定，不由棋子定。</summary>
    [Serializable, Component("参与连线"), Requires(typeof(PieceColor))]
    public struct Matchable { }
}
