using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>「阻挡爆炸」能选的范围，都是从来源出发的直线，见 <see cref="AreaShape"/>。</summary>
    [Flags]
    public enum BlastShapes
    {
        [Label("整排")] Line = 1,
        [Label("行列十字")] LineCross = 2,
    }

    /// <summary>
    /// 自己照样挨打。爆炸和寻路的范围都认，怎么走见 <see cref="BlastLines"/>。「向前一排」不管选了什么都挡不住。
    /// </summary>
    [Serializable, Component("阻挡爆炸", "该组件允许棋子挡住打到它的爆炸：从来源出发的那一条线停在它这一格，后面的格不再挨打。自己被盖住时不挡。")]
    public struct BlastStop
    {
        [Field("挡哪些范围")] public BlastShapes Shapes;
    }
}
