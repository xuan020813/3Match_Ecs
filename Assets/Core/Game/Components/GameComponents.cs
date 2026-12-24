using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>全部玩法组件。写了新组件就在末尾加一行，被依赖的排在前面。</summary>
    public static class GameComponents
    {
        public static readonly ComponentSet All = new ComponentSet()
            .Add<Unit>()
            .Add<Health>()
            .Add<PieceColor>()
            .Add<HitPerCell>()
            .Add<Swappable>()
            .Add<Fallable>()
            .Add<Trigger>()
            .Add<Explosion>()
            .Add<Seek>()
            .Add<PieceAxis>()
            .Add<ColorBall>()
            .Add<PieceGroup>()
            .Add<PieceDirection>()
            .Add<LooseCover>()
            .Add<Passage>()
            .Add<ClearTogether>()
            .Add<Chain>()
            .Add<PieceGoal>()
            .Add<Shield>()
            .Add<Regen>()
            .Add<ColorHit>()
            .Add<Container>()
            .Add<ExitCollect>()
            .Add<Climb>()
            .Add<Belt>()
            .Add<Spread>()
            .Add<Producer>()
            .Add<Becomes>()
            .Add<Hides>()
            .Add<BlastStop>()
            .Add<RollUp>();
    }
}
