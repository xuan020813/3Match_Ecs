using System;
using Match3.Game;

namespace Match3.Authoring
{
    /// <summary>「死亡时攻击」：范围画成格子，一眼看出盖住哪里。</summary>
    [Serializable]
    public sealed class AttackOnDeathCard : ComponentCard<AttackOnDeath>
    {
#if UNITY_EDITOR
        public override void DrawInspector(CardGui gui)
        {
            gui.AreaGrid(nameof(AttackOnDeath.Area));
            gui.Number(nameof(AttackOnDeath.Damage));
        }
#endif
    }
}
