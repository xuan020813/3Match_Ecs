using System;
using Match3.Game;

namespace Match3.Authoring
{
    /// <summary>「爆炸」：范围画成格子，一眼看出盖住哪里。</summary>
    [Serializable]
    public sealed class ExplosionCard : ComponentCard<Explosion>
    {
#if UNITY_EDITOR
        protected override Explosion Blank => new Explosion { Area = new Area(AreaShape.Square, 3), Damage = 1, Count = 1 };

        public override void DrawInspector(CardGui gui)
        {
            gui.AreaGrid(nameof(Explosion.Area), "形状");
            gui.Number(nameof(Explosion.Damage));
            gui.Number(nameof(Explosion.Count));
        }
#endif
    }
}
