using System;
using Match3.Ecs;

namespace Match3.Game
{
    public enum ChainKind
    {
        [Label("两端都是头", "打到哪一头，哪一头往中间走一格，吃掉那一格。两头碰上，整条消除。")] BothEnds,
        [Label("头往尾巴走", "打一下头，它往前走一格，吃掉那一格。吃完了，头也消除。")] HeadWalks,
        [Label("从尾巴往回收", "打到哪一节，都是最末一节消除。只剩头时再打一下，头也消除。")] TailRetracts,
    }

    /// <summary>
    /// 组号相同的是一条，从头到尾怎么排见 <see cref="ChainOrder"/>。前两种只有头带它，给它吃的几节只要有「编号」；「从尾巴往回收」的每一节都带。
    /// 挨打变的是长短，不是血量，所以「血量」要勾「不扣血」。
    /// </summary>
    [Serializable, Component("链条", "该组件允许棋子和组号相同的连成一条，挨打时照类型变短。同一次攻击打中几节都只算一下，两端都是头的各算各的。"), Requires(typeof(Health), typeof(PieceGroup))]
    public struct Chain
    {
        [Field("类型")] public ChainKind Kind;
    }
}
