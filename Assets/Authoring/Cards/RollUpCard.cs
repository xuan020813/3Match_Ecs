using System;
using Match3.Game;

namespace Match3.Authoring
{
    /// <summary>「整片收起」没有参数，面板上只有名字和依赖。</summary>
    [Serializable]
    public sealed class RollUpCard : ComponentCard<RollUp> { }
}
