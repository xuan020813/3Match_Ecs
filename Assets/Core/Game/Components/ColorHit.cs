using System;
using Match3.Ecs;

namespace Match3.Game
{
    public enum ColorHitKind
    {
        [Label("固定颜色", "关卡里每颗单独写哪几种颜色、各几次，用完为止")] Fixed,
        [Label("回合结束时变换", "现在是哪一种看「颜色」，每回合结束时换成这一关的下一种")] Changing,
    }

    /// <summary>
    /// 匹配和溅射带着颜色，要这种颜色还有剩的才打得动；爆炸没有颜色，都打得动。打动一次用掉一次。
    /// <para>和「颜色」的分工：现在是哪一种颜色存在「颜色」里，画面、收集都看它；这里只存每种颜色还剩几次。
    /// 「固定颜色」的同时有好几种，所以没有「颜色」；「回合结束时变换」的一次只有一种，所以要有。</para>
    /// </summary>
    [Serializable, Component("颜色受击", "该组件允许棋子只被颜色对得上的匹配和溅射打动，打一下用掉一次。爆炸没有颜色，随机用掉一次。"), Requires(typeof(Health))]
    public struct ColorHit
    {
        [Field("类型")] public ColorHitKind Kind;
        /// <summary>每种颜色还剩几次。</summary>
        [NonSerialized, Opening("颜色次数", "固定颜色的随机，变换的不限次数")] public ColorCounts Counts;
        /// <summary>有没有次数限制。「回合结束时变换」又没有写次数的就没有，<see cref="Counts"/> 一直是空的。</summary>
        [NonSerialized] public YesNo Limited;
    }
}
