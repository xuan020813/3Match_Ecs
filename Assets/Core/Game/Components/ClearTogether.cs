using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>看的都是同一组的，见 <see cref="Groups"/>；离场的是带「同组消除」的每一颗自己。</summary>
    public enum ClearWhen
    {
        [Label("有一颗被打掉", "同组随便哪一颗被打掉，它马上跟着消除。")] OneGone,
        [Label("全组都打空了", "自己打空了先留在原地，等同组选了这一条的都打空，一起消除。")] AllEmptied,
        [Label("某种棋子都没了", "同组的那种棋子最后一颗被打掉，它马上跟着消除。")] KindGone,
    }

    /// <summary>被带走的也是死亡：照样算被消除，自己的爆炸这些效果照样发动。</summary>
    [Serializable, Component("同组消除", "该组件允许棋子在同组满足条件时一起被消除。"), Requires(typeof(PieceGroup))]
    public struct ClearTogether
    {
        [Field("什么条件")] public ClearWhen When;
        /// <summary>只有条件是「某种棋子都没了」才选。</summary>
        [Field("哪种棋子", Optional = true)] public PieceRef Kind;
    }
}
