using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 触发就是直接扣自己 1 点血，不问它吃哪类伤害。被消除以后做什么，由「爆炸」「寻路」决定。
    /// </summary>
    [Serializable, Component("触发", "该组件允许棋子在被点击或交换时触发自己。"), Requires(typeof(Health))]
    public struct Trigger
    {
        [Field("点击时")] public YesNo OnClick;
        /// <summary>不用连成线，换过去就触发。要有「可交换」。</summary>
        [Field("交换时")] public YesNo OnSwap;
    }
}
