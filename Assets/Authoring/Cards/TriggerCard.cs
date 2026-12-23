using System;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Authoring
{
    /// <summary>「触发」：什么时候触发，两个勾选框。</summary>
    [Serializable]
    public sealed class TriggerCard : ComponentCard<Trigger>
    {
#if UNITY_EDITOR
        protected override Trigger Blank => new Trigger { OnClick = YesNo.Yes };
#endif
    }
}
