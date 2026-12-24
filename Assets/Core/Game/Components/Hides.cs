using System;
using Match3.Ecs;

namespace Match3.Game
{
    public enum FindWhen
    {
        [Label("被消除时")] Cleared,
        [Label("挨打时", "拿出来以后里面就空了，空的照样挨打、照样挡住下面")] Struck,
    }

    public enum HideNext
    {
        [Label("不变")] Stays,
        [Label("重新藏", "先全部清空，再从全盘这种棋子里随机挑几颗藏进去，几颗在关卡里写")] Again,
        [Label("跑到相连的", "只剩 1 点血、露出来了的，在上下左右紧挨着的同种棋子之间跑，最多三步")] Runs,
    }

    /// <summary>藏的只是「有没有」，不是另一颗棋子；要放出一颗棋子的用 <see cref="Container"/>。拿出来就报一笔「拿出」。</summary>
    [Serializable, Component("藏着东西", "该组件允许棋子里面藏着一个东西，拿出来就计入关卡目标的「拿出」。里面有没有，在关卡里每颗单独设。"), Requires(typeof(Health))]
    public struct Hides
    {
        [Field("什么时候拿出来")] public FindWhen When;
        [Field("每回合结束时", Optional = true)] public HideNext Next;
        [NonSerialized, Opening("里面有东西", "没有")] public YesNo Has;
        /// <summary>「重新藏」一次藏几颗，0 当作 1。同一种的每一颗都一样。</summary>
        [NonSerialized, Opening("每回合藏几颗", "1 颗")] public int Count;
    }
}
