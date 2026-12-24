using System.Collections.Generic;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 彩球：对着选中的棋子一根一根射出光线，射中的亮着等，全部射完再一起消除。
    /// 「转换为」别的棋子时，射中就变，全部变完再一起触发。
    /// </summary>
    [DisallowMultipleComponent, Label("彩球"), ViewOf(typeof(ColorBall))]
    public sealed class ColorBallView : PieceViewPart
    {
        [Tooltip("射的时候本体播这个，一直播到射完。本体会动才有用")]
        [SerializeField, Label("发射动画"), CanBeEmpty] AnimationClip run;
        [SerializeField, Label("光线")] GameObject ray;
        [SerializeField, Label("射中特效"), CanBeEmpty] GameObject hit;
        [Tooltip("被射中的棋子播这个，同时亮出描边，一直到消除")]
        [SerializeField, Label("射中后动作")] ViewClip charge;
        [SerializeField, Label("收尾特效"), CanBeEmpty] GameObject finish;
        [SerializeField, Label("每根间隔"), Min(0.01f)] float interval = 0.13f;
        [Tooltip("每根最多早或晚这么久，不那么整齐。同一根每次都一样")]
        [SerializeField, Label("间隔的出入"), Min(0f)] float jitter;
        [SerializeField, Label("飞多久"), Min(0.01f)] float fly = 0.2f;
        [Tooltip("最后一根射出去以后，再过多久一起消除")]
        [SerializeField, Label("射完再等"), Min(0f)] float wait = 0.7f;

        /// <summary>第几根什么时候射出去，从 0 数。</summary>
        internal float StartOf(int shot) => shot * interval + (shot == 0 ? 0f : Mathf.Min(jitter, interval * 0.45f) * Mathf.Sin(shot * 12.9f));
        internal float LandingOf(int shot) => StartOf(shot) + fly;
        /// <summary>射这么多根，一共演多久。</summary>
        internal float SecondsFor(int shots) => shots == 0 ? 0f : Mathf.Max(StartOf(shots) + wait, LandingOf(shots - 1));

        internal void PlayRun() { if (View.Look != null) View.Look.Perform(run); }

        internal void Shoot(FxPool fx, Tweens tweens, Vector3 to, float start)
        {
            if (ray != null) tweens.Move(fx.Play(ray, 1f, transform.localPosition).transform, to, start, fly);
        }

        internal void Strike(FxPool fx, PieceView struck)
        {
            if (hit != null) fx.Play(hit, 1f, struck.transform.localPosition);
            struck.LightUp(charge);
        }

        public override bool OnDied(FxPool pool)
        {
            if (finish != null) pool.Play(finish, 1f, transform.localPosition);
            return finish != null;
        }

        public override void PrepareFx(FxPool pool, int each)
        {
            foreach (var one in new[] { ray, hit, finish }) if (one != null) pool.Prepare(one, 1f, each);
        }

        /// <summary>
        /// 射的先后：绕着它排成一圈，再每次跳过几个，这样相邻的两根总是朝着不同的方向。
        /// 不用随机，同样的盘面每次看到的都一样。
        /// </summary>
        /// <param name="places">每个目标相对于它的位置。</param>
        /// <returns>第几根射第几个。</returns>
        internal static List<int> OrderOf(IReadOnlyList<Vector3> places)
        {
            var circle = new List<int>();
            for (int i = 0; i < places.Count; i++) circle.Add(i);
            circle.Sort((a, b) =>
            {
                int byAngle = AngleOf(places[a]).CompareTo(AngleOf(places[b]));
                return byAngle != 0 ? byAngle : a.CompareTo(b);
            });
            var order = new List<int>();
            for (int at = 0; circle.Count > 0; circle.RemoveAt(at))
            {
                if (order.Count > 0) at = (at + Mathf.Max(1, circle.Count * 2 / 5)) % circle.Count;
                order.Add(circle[at]);
            }
            return order;

            static float AngleOf(Vector3 place) => Mathf.Atan2(place.x, place.y);
        }
    }
}
