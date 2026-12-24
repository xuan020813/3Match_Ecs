using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>自己被别的棋子放出来时：路上拖着什么，落下来放什么。</summary>
    [DisallowMultipleComponent, Label("被放出来")]
    public sealed class ReleaseView : PieceViewPart
    {
        /// <summary>落地以后，拖尾再留一会儿才收，免得一下子没了。</summary>
        const float Linger = 0.3f;

        [SerializeField, Label("拖尾"), CanBeEmpty] GameObject trail;
        [SerializeField, Label("拖尾按颜色（没配的用上面那个）")] ByColor<GameObject> trailByColor;
        [SerializeField, Label("落地特效"), CanBeEmpty] GameObject landing;
        [SerializeField, Label("落地按颜色（没配的用上面那个）")] ByColor<GameObject> landingByColor;
        [Tooltip("不是飞过去的：在原地变大，或者从旁边那格长过来")]
        [SerializeField, Label("长出来的特效"), CanBeEmpty] GameObject grown;

        Colors color;

        public override void OnShow(PieceDef piece, Traits traits, int health) => color = traits.Color;

        public override void OnReleased(bool flies, float seconds, FxPool fx)
        {
            var prefab = flies ? Or(trailByColor[color], trail) : grown;
            if (prefab == null) return;
            if (flies) fx.PlayWith(View, prefab, 1f, seconds: seconds + Linger);
            else fx.Play(prefab, 1f, transform.localPosition);
        }

        public override void OnReleaseLanded(FxPool fx)
        {
            var prefab = Or(landingByColor[color], landing);
            if (prefab != null) fx.Play(prefab, 1f, transform.localPosition);
        }

        static GameObject Or(GameObject own, GameObject common) => own != null ? own : common;

        public override void PrepareFx(FxPool fx, int each)
        {
            foreach (var one in new[] { trail, landing, grown }) if (one != null) fx.Prepare(one, 1f, 1);
            foreach (var some in new[] { trailByColor, landingByColor }) foreach (var one in some.All) if (one != null) fx.Prepare(one, 1f, 1);
        }
    }
}
