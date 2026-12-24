using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>爆炸的特效；要先蓄力的，还有爆炸前的那一段。往外波及的快慢是整个棋盘一样的，在 <see cref="BoardTiming"/> 里。</summary>
    [DisallowMultipleComponent, Label("爆炸"), ViewOf(typeof(Explosion))]
    public sealed class ExplosionView : PieceViewPart
    {
        [SerializeField, Label("爆炸特效")] GameObject fx;
        [SerializeField, Label("速度"), Min(0.01f)] float speed = 1f;
        [Tooltip("爆炸之前先放这个，放完才爆炸，这段时间棋子自己不显示。不需要就空着")]
        [SerializeField, Label("前摇特效"), CanBeEmpty] GameObject windUp;
        [SerializeField, Label("前摇速度"), Min(0.01f)] float windUpSpeed = 1f;

        GameObject shown;

        public override void OnShow(PieceDef piece, Traits traits)
        {
            View.Main.gameObject.SetActive(true);
            shown = AxisView.Pick(this, traits.Axis, axis => axis.Blasts, fx);
        }

        public override float OnDying(FxPool pool)
        {
            if (windUp == null) return 0f;
            View.Main.gameObject.SetActive(false);
            pool.Play(windUp, windUpSpeed, transform.localPosition);
            return pool.SecondsOf(windUp, windUpSpeed);
        }

        public override bool OnDied(FxPool pool)
        {
            if (shown != null) pool.Play(shown, speed, transform.localPosition);
            return shown != null || windUp != null;
        }

        public override void PrepareFx(FxPool pool, int each)
        {
            foreach (var one in AxisView.Choices(this, axis => axis.Blasts, fx)) pool.Prepare(one, speed, each);
            if (windUp != null) pool.Prepare(windUp, windUpSpeed, each);
        }
    }
}
