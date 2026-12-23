using System;
using Match3.Game;

namespace Match3.Authoring
{
    /// <summary>「寻路优先级」：一个数值，越大越先被选中。</summary>
    [Serializable]
    public sealed class SeekPriorityCard : ComponentCard<SeekPriority> { }
}
