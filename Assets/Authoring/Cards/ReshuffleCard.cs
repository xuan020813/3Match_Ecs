using System;
using Match3.Game;

namespace Match3.Authoring
{
    /// <summary>「洗牌」：只有道具才有，没有参数。</summary>
    [Serializable]
    public sealed class ReshuffleCard : ComponentCard<Reshuffle> { }
}
