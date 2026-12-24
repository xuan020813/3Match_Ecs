using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>没了的时候放的特效，可以每种颜色不一样：死亡、被吃掉、自己离场都放。没有血量的也会这样没，所以每个棋子都有。</summary>
    [DisallowMultipleComponent, Label("死亡")]
    public sealed class DeathView : PieceViewPart
    {
        [SerializeField, Label("死亡特效"), CanBeEmpty] GameObject fx;
        [SerializeField, Label("按颜色（没配的用上面那个）")] ByColor<GameObject> fxByColor;
        [SerializeField, Label("速度"), Min(0.01f)] float speed = 1f;

        GameObject shown;

        public override void OnShow(PieceDef piece, Traits traits, int health) => OnRecolored(traits);

        public override void OnRecolored(Traits traits)
        {
            shown = fxByColor[traits.Color];
            if (shown == null) shown = fx;
        }

        public override bool OnDied(FxPool pool)
        {
            if (shown == null) return false;
            pool.Play(shown, speed, transform.localPosition);
            return true;
        }

        public override void PrepareFx(FxPool pool, int each)
        {
            if (fx != null) pool.Prepare(fx, speed, each);
            foreach (var one in fxByColor.All) if (one != null) pool.Prepare(one, speed, each);
        }
    }
}
