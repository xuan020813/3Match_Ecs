using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>出口、出生格是关卡给格子做的标记，见 <see cref="LevelDef.ExitCells"/>。收走是离场，不是死亡。</summary>
    [Serializable, Component("到出口收集", "该组件允许棋子到了出口格就被收走，计入「到出口」的目标。掉过去、换过去、自己走过去都算；盖着东西时不收。"), Requires(typeof(Swappable))]
    public struct ExitCollect
    {
        /// <summary>目标还差的比场上有的多，才补。</summary>
        [Field("收走后补一只")] public YesNo Refills;
    }
}
