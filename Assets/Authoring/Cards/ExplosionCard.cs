using System;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Authoring
{
    /// <summary>「爆炸」：范围画成格子，一眼看出盖住哪里。勾了「打到空」，次数就只能是 1，不显示。</summary>
    [Serializable]
    public sealed class ExplosionCard : ComponentCard<Explosion>
    {
        protected override Explosion Resolve(Explosion value, Func<PieceAsset, PieceRef> find)
        {
            if (value.UntilEmpty == YesNo.Yes) value.Count = 1;
            return value;
        }

#if UNITY_EDITOR
        protected override Explosion Blank => new Explosion { Area = new Area(AreaShape.Square, 3), Damage = 1, Count = 1 };

        public override void DrawInspector(CardGui gui)
        {
            gui.AreaGrid(nameof(Explosion.Area), "形状");
            gui.Number(nameof(Explosion.Damage));
            gui.Check(nameof(Explosion.UntilEmpty));
            if (gui.Read(nameof(Explosion.UntilEmpty)) != (int)YesNo.Yes) gui.Number(nameof(Explosion.Count));
        }
#endif
    }
}
