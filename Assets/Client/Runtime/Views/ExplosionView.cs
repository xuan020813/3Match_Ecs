using System.Collections.Generic;
using System.Linq;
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
        [Tooltip("左右换组合成的，看用掉的那颗火箭是横是竖。没配的用上面那个，长短也照上面那个算")]
        [SerializeField, Label("左右换成的前摇"), CanBeEmpty] ByAxis<GameObject> windUpSideways;
        [Tooltip("上下换组合成的，看用掉的那颗火箭是横是竖。没配的用上面那个，长短也照上面那个算")]
        [SerializeField, Label("上下换成的前摇"), CanBeEmpty] ByAxis<GameObject> windUpUpright;
        [SerializeField, Label("前摇速度"), Min(0.01f)] float windUpSpeed = 1f;

        [Tooltip("要炸好几遍的，炸完一遍，过多久再炸下一遍")]
        [SerializeField, Label("每遍间隔"), Min(0f)] float interval = 0.5f;
        [Tooltip("两遍之间放这个，到下一遍炸开为止")]
        [SerializeField, Label("间隔特效"), CanBeEmpty] GameObject between;

        GameObject shown, chosen;   // 这一颗用的爆炸特效、前摇特效
        Directions front;   // 只往前面打的，前面是哪边
        Joined joined;
        static readonly List<JoinedPicture> pictures = new List<JoinedPicture>();

        public override string[] UnusedBy(PieceDef piece)
        {
            var unused = new List<string>();
            if (!piece.Components.TryGet(out PieceAxis _)) unused.Add(nameof(fxByAxis));
            if (!piece.Components.TryGet(out Explosion explosion) || explosion.Count < 2) unused.AddRange(new[] { nameof(interval), nameof(between) });
            if (windUp == null) unused.AddRange(new[] { nameof(windUpSideways), nameof(windUpUpright) });
            return unused.ToArray();
        }

        public override void OnShow(PieceDef piece, Traits traits, int health)
        {
            shown = fxByAxis.Or(traits.Axis, fx);
            chosen = windUp;
            joined = default;
            front = piece.Components.TryGet(out Explosion explosion) && explosion.Area.NeedsDirection ? traits.Direction : Directions.None;
        }

        public override void OnJoined(Joined newJoined) => joined = newJoined;

        public override void OnCombined(Axes used, Axes across) => chosen = (across == Axes.Horizontal ? windUpSideways : windUpUpright).Or(used, windUp);

        public override float SecondsBeforeDying(FxPool pool) => windUp == null ? 0f : pool.SecondsOf(windUp, windUpSpeed);

        public override void OnDying(bool hit, FxPool pool)
        {
            if (windUp == null) return;
            View.Gem.gameObject.SetActive(false);
            pool.Play(chosen, windUpSpeed, transform.localPosition, pool.SecondsOf(windUp, windUpSpeed));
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
        public void PlayAgain(FxPool pool)
        {
            Played = shown == null ? null : pool.Play(shown, speed, transform.localPosition + (front == Directions.None ? Vector3.zero : View.Front));
            if (Played == null) return;
            BlastView.Shoot(Played, front);
            Played.GetComponentsInChildren(true, pictures);   // 几颗连成一条的，飞出去的也照样连着，例如滚木
            foreach (var one in pictures) one.Show(joined);
        }

        /// <summary>最近炸的那一遍放出来的特效。没有配就是 null。</summary>
        public GameObject Played { get; private set; }

        public override void PrepareFx(FxPool pool, int each)
        {
            foreach (var one in fxByAxis.With(fx)) pool.Prepare(one, speed, each);
            if (windUp != null) foreach (var one in windUpSideways.With(windUp).Union(windUpUpright.With(windUp))) pool.Prepare(one, windUpSpeed, 1);
            if (between != null) pool.Prepare(between, 1f, each);
        }
    }
}
