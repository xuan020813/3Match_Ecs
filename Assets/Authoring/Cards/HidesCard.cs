using System;
using Match3.Game;

namespace Match3.Authoring
{
    /// <summary>「藏着东西」：什么时候拿出来，每回合结束时怎么办。里面有没有在关卡里单独设。</summary>
    [Serializable]
    public sealed class HidesCard : ComponentCard<Hides> { }
}
