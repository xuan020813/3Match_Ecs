using System;
using Match3.Game;

namespace Match3.Authoring
{
    /// <summary>「按格受伤」没有参数，面板上只有名字和依赖。</summary>
    [Serializable]
    public sealed class HitPerCellCard : ComponentCard<HitPerCell> { }
}
