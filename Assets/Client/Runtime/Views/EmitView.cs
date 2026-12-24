using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>放出别的棋子时，自己这边怎么演。放出来的那些自己拖着什么，在它们的「被放出来」里配。</summary>
    [ViewOf(typeof(Producer)), DisallowMultipleComponent, Label("放出别的")]
    public sealed class EmitView : PieceViewPart
    {
        [Tooltip("自己演完以后，再等多久才动身")]
        [SerializeField, Label("先等多久"), Min(0f)] float wait;
        [Tooltip("动身时在自己正中放一次")]
        [SerializeField, Label("特效"), CanBeEmpty] GameObject fx;
        [Tooltip("放出来的不飞，从自己和落点的中间放大着铺过去，用这么久；0 就照平常飞过去。铺草地的，是铺草的特效这样过去")]
        [SerializeField, Label("铺开多久"), Min(0f)] float spreadSeconds;

        public float Wait => wait;
        public float SpreadSeconds => spreadSeconds;
        public GameObject Fx => fx;

        public override void PrepareFx(FxPool pool, int each) { if (fx != null) pool.Prepare(fx, 1f, 1); }
    }
}
