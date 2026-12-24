using Match3.Ecs;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>自己被消除，会让别的棋子走一格的，例如羽毛和小鸟：先跳到它身上，它才动身。</summary>
    [DisallowMultipleComponent, Label("飞去叫别的")]
    public sealed class CallView : PieceViewPart
    {
        [SerializeField, Label("一秒几格"), Min(0.1f)] float speed = 9f;
        [Tooltip("路上最高多出多少格")]
        [SerializeField, Label("跳多高"), Min(0f)] float height = 2f;
        [Tooltip("跟着它走")]
        [SerializeField, Label("路上的特效"), CanBeEmpty] GameObject trail;
        [SerializeField, Label("到了放"), CanBeEmpty] GameObject hit;
        [Tooltip("到了以后，再过多久那一颗才动身")]
        [SerializeField, Label("到了再等"), Min(0f)] float wait = 0.5f;

        internal float Height => height;
        internal float Wait => wait;

        /// <summary>跳过去要多久，按先上后下的两段直线算。</summary>
        internal float SecondsFor(Vector3 from, Vector3 to)
        {
            var top = (from + to) / 2f + Vector3.up * height;
            return (Vector3.Distance(from, top) + Vector3.Distance(top, to)) / speed;
        }

        internal void Leave(FxPool fx, float seconds) { if (trail != null) fx.PlayWith(View, trail, 1f, seconds: seconds); }
        internal void Arrive(FxPool fx) { if (hit != null) fx.Play(hit, 1f, transform.localPosition); }

        public override void PrepareFx(FxPool fx, int each) { foreach (var one in new[] { trail, hit }) if (one != null) fx.Prepare(one, 1f, 1); }
    }
}
