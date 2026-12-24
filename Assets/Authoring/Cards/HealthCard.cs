using System;
using Match3.Game;

namespace Match3.Authoring
{
    /// <summary>「血量」：最大值，一排可以多选的伤害种类，下面是挨了打扣不扣血。</summary>
    [Serializable]
    public sealed class HealthCard : ComponentCard<Health>
    {
#if UNITY_EDITOR
        public override void DrawInspector(CardGui gui)
        {
            gui.Number(nameof(Health.Max));
            gui.Toggles(nameof(Health.Takes));
            gui.Check(nameof(Health.KeepsHealth));
        }
#endif
    }
}
