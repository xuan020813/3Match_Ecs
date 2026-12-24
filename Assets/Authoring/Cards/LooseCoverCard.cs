using System;
using Match3.Game;

namespace Match3.Authoring
{
    /// <summary>「盖着也能落」：自己留在原格，还是跟着走。</summary>
    [Serializable]
    public sealed class LooseCoverCard : ComponentCard<LooseCover> { }
}
