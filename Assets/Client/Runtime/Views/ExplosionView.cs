using System.Collections.Generic;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>爆炸的特效；要先蓄力的，还有爆炸前的那一段；要炸好几遍的，还有两遍之间的那一段。往外波及的快慢是整个棋盘一样的，在 <see cref="BoardTiming"/> 里。</summary>
    [DisallowMultipleComponent, Label("爆炸"), ViewOf(typeof(Explosion))]
    public sealed class ExplosionView : PieceViewPart
    {
        [SerializeField, Label("爆炸特效")] GameObject fx;
        [Tooltip("横竖不一样的才配。没配的用上面那个")]
        [SerializeField, Label("按方向"), CanBeEmpty] ByAxis<GameObject> fxByAxis;
        [SerializeField, Label("速度"), Min(0.01f)] float speed = 1f;
        [Tooltip("爆炸之前先放这个，放完才爆炸，这段时间棋子自己不显示。不需要就空着")]
        [SerializeField, Label("前摇特效"), CanBeEmpty] GameObject windUp;
        [SerializeField, Label("前摇速度"), Min(0.01f)] float windUpSpeed = 1f;

        [Tooltip("要炸好几遍的，炸完一遍，过多久再炸下一遍")]
        [SerializeField, Label("每遍间隔"), Min(0f)] float interval = 0.5f;
        [Tooltip("两遍之间放这个，到下一遍炸开为止")]
        [SerializeField, Label("间隔特效"), CanBeEmpty] GameObject between;

        GameObject shown;
        Directions front;   // 只往前面打的，前面是哪边

        public override string[] UnusedBy(PieceDef piece)
        {
            var unused = new List<string>();
            if (!piece.Components.TryGet(out PieceAxis _)) unused.Add(nameof(fxByAxis));
            if (!piece.Components.TryGet(out Explosion explosion) || explosion.Count < 2) unused.AddRange(new[] { nameof(interval), nameof(between) });
            return unused.ToArray();
        }

        public override void OnShow(PieceDef piece, Traits traits, int health)
        {
            shown = fxByAxis.Or(traits.Axis, fx);
            front = piece.Components.TryGet(out Explosion explosion) && explosion.Area.NeedsDirection ? traits.Direction : Directions.None;
        }

        public override float SecondsBeforeDying(FxPool pool) => windUp == null ? 0f : pool.SecondsOf(windUp, windUpSpeed);

        public override void OnDying(FxPool pool)
        {
            if (windUp == null) return;
            View.Gem.gameObject.SetActive(false);
            pool.Play(windUp, windUpSpeed, transform.localPosition);
        }

        public override bool OnDied(FxPool pool)
        {
            PlayAgain(pool);
            return shown != null || windUp != null;
        }

        /// <summary>炸完一遍，过多久炸下一遍。</summary>
        internal float Interval => interval;

        /// <summary>炸完一遍，等着炸下一遍。</summary>
        internal void PlayBetween(FxPool pool)
        {
            if (between != null) pool.Play(between, 1f, transform.localPosition, interval);
        }

        /// <summary>炸一遍。再炸的时候棋子早就不见了，只有特效。</summary>
        internal void PlayAgain(FxPool pool)
        {
            Played = shown == null ? null : pool.Play(shown, speed, transform.localPosition);
            if (Played != null) BlastView.Shoot(Played, front);
        }

        /// <summary>最近炸的那一遍放出来的特效。没有配就是 null。</summary>
        internal GameObject Played { get; private set; }

        public override void PrepareFx(FxPool pool, int each)
        {
            foreach (var one in fxByAxis.With(fx)) pool.Prepare(one, speed, each);
            if (windUp != null) pool.Prepare(windUp, windUpSpeed, each);
            if (between != null) pool.Prepare(between, 1f, each);
        }
    }
}
