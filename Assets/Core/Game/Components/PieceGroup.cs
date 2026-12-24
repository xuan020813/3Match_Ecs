using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>它自己没有效果，只给要看同组的组件读。</summary>
    [Serializable, Component("编号", "该组件允许棋子和组号相同的棋子算作一组，不用是同一种棋子。组号在关卡里每颗单独设。它自己没有效果，只给别的组件看。")]
    public struct PieceGroup
    {
        /// <summary>0 是不和谁一组。</summary>
        [NonSerialized, Opening("组号", "不和谁一组")] public int Number;
    }
}
