using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 寻路：棋子死亡以后，从原地飞出去的是什么、怎么飞、落地放什么特效。
    /// 飞的时候棋子已经不在了，所以这些都从预制体上读。
    /// </summary>
    [DisallowMultipleComponent, Label("寻路"), ViewOf(typeof(Seek))]
    public sealed class SeekView : PieceViewPart
    {
        [SerializeField, Label("飞行的样子")] GameObject flyer;
        [Tooltip("横竖不一样的才配。没配的用上面那个")]
        [SerializeField, Label("按方向"), CanBeEmpty] ByAxis<GameObject> flyerByAxis;
        [SerializeField, Label("落地特效")] GameObject hit;
        [Tooltip("横竖不一样的才配。没配的用上面那个")]
        [SerializeField, Label("按方向"), CanBeEmpty] ByAxis<GameObject> hitByAxis;
        [SerializeField, Label("落地特效速度"), Min(0.01f)] float hitSpeed = 1f;

        [Tooltip("爆炸都打完以后，隔多少秒起飞")]
        [SerializeField, Label("起飞前等"), Min(0f)] float delay = 0.05f;
        [Tooltip("同时飞出去几个时，前后落地至少隔多少秒")]
        [SerializeField, Label("落地间隔"), Min(0f)] float interval = 0.1f;

        [Header("快慢：飞得越远越快")]
        [Tooltip("离得最近时，一秒几格")]
        [SerializeField, Label("最慢"), Min(0.1f)] float slowest = 4f;
        [Tooltip("离得够远时，一秒几格")]
        [SerializeField, Label("最快"), Min(0.1f)] float fastest = 13f;
        [Tooltip("离开几格就用最快的速度")]
        [SerializeField, Label("最快要几格"), Min(0.1f)] float farthest = 13f;
        [Tooltip("横轴是过了多少时间，竖轴是走了多少路")]
        [SerializeField, Label("起步和落地")] AnimationCurve ease = new AnimationCurve(new Keyframe(0f, 0f, 0.38f, 0.38f), new Keyframe(1f, 1f, 1.38f, 1.38f));

        [Header("路线")]
        [Tooltip("往旁边弯出去多远，按起点到终点的距离算")]
        [SerializeField, Label("弯多少"), Min(0f)] float bend = 0.3f;
        [SerializeField, Label("最少弯几格"), Min(0f)] float leastBend = 1f;
        [SerializeField, Label("最多弯几格"), Min(0f)] float mostBend = 3f;
        [Tooltip("横轴是过了多少时间，竖轴是原来的几倍大")]
        [SerializeField, Label("大小")] AnimationCurve zoom = new AnimationCurve(
            new Keyframe(0f, 1f, 0f, 0f), new Keyframe(0.21f, 1.47f, 0f, 0f), new Keyframe(0.85f, 1.47f, 0f, 0f), new Keyframe(1f, 1f, -3.5f, -3.5f));
        [Tooltip("横着每飞一格，往前歪多少度")]
        [SerializeField, Label("每格歪几度")] float tilt = 2f;
        [SerializeField, Label("最少歪几度"), Min(0f)] float leastTilt = 10f;

        public override string[] UnusedBy(PieceDef piece)
            => piece.Components.TryGet(out PieceAxis _) ? base.UnusedBy(piece) : new[] { nameof(flyerByAxis), nameof(hitByAxis) };

        public float Delay => delay;
        public float Interval => interval;
        internal AnimationCurve Ease => ease;
        internal AnimationCurve Zoom => zoom;

        /// <summary>弯出去最远的那一点。</summary>
        internal Vector3 CornerOf(Vector3 from, Vector3 to, bool toLeft)
        {
            var forward = (to - from).normalized;
            return from + (forward + Flight.Side(forward, toLeft)) * Mathf.Clamp(Vector3.Distance(from, to) * bend, leastBend, mostBend);
        }

        /// <summary>照平常的快慢要飞多久。没有配样子，或者就在原地，就是 0，直接落地。</summary>
        /// <param name="axis">这一颗的方向，横竖可以有不同的样子。</param>
        /// <param name="toLeft">往前进方向的左边弯，不是就往右。</param>
        internal float SecondsFor(Axes axis, Vector3 from, Vector3 to, bool toLeft)
        {
            float distance = Vector3.Distance(from, to);
            if (FlyerOf(axis) == null || distance < 0.01f) return 0f;
            var corner = CornerOf(from, to, toLeft);
            return (Vector3.Distance(from, corner) + Vector3.Distance(corner, to)) / Mathf.Lerp(slowest, fastest, distance / farthest);
        }

        /// <summary>飞出去一个。</summary>
        /// <param name="seconds">飞多久。要等别的演完才能落地时，会比平常久。</param>
        internal Flight Launch(FxPool fx, Axes axis, Vector3 from, Vector3 to, bool toLeft, float seconds)
        {
            float across = from.x - to.x;
            float turn = Mathf.Abs(across) < 0.01f ? 0f : Mathf.Sign(across) * Mathf.Max(leastTilt, Mathf.Abs(across) * tilt);
            return new Flight(this, fx.Play(FlyerOf(axis), 1f, from, seconds), from, CornerOf(from, to, toLeft), to, toLeft, turn, seconds);
        }

        GameObject FlyerOf(Axes axis) => flyerByAxis.Or(axis, flyer);

        /// <summary>落地。返回放出来的特效，没有配就是 null。</summary>
        internal GameObject PlayHit(FxPool fx, Axes axis, Vector3 at)
        {
            var shown = hitByAxis.Or(axis, hit);
            if (shown == null) return null;
            var played = fx.Play(shown, hitSpeed, at);
            BlastView.Shoot(played);
            return played;
        }

        public override void PrepareFx(FxPool pool, int each)
        {
            foreach (var one in flyerByAxis.With(flyer)) pool.Prepare(one, 1f, each);
            foreach (var one in hitByAxis.With(hit)) pool.Prepare(one, hitSpeed, each);
        }
    }
}
