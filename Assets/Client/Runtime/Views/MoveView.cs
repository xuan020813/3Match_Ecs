using Match3.Ecs;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>搬到别的格时自己怎么动：小鸟飞、青蛙跳、收割机往前开。没有挂的，匀滑地平移过去。</summary>
    [DisallowMultipleComponent, Label("搬动")]
    public sealed class MoveView : PieceViewPart
    {
        [Tooltip("0 就用棋盘的")]
        [SerializeField, Label("走一次多久"), Min(0f)] float seconds;
        [Tooltip("路上最高离地多少格")]
        [SerializeField, Label("跳多高"), Min(0f)] float height;
        [Tooltip("在本体上播，播完回到平常")]
        [SerializeField, Label("动身时播")] BySide<AnimationClip> clips;
        [Tooltip("跟着它走")]
        [SerializeField, Label("路上的特效")] BySide<GameObject> trail;
        [SerializeField, Label("到了播"), CanBeEmpty] AnimationClip arrive;
        [SerializeField, Label("到了放"), CanBeEmpty] GameObject arriveFx;

        public float Seconds => seconds;
        public float Height => height;

        public override void OnMove(Vector3 direction, FxPool fx)
        {
            var (clip, prefab) = (clips[direction], trail[direction]);
            if (clip != null && View.Look != null) View.Look.Act(clip);
            if (prefab != null) fx.PlayWith(View, prefab, 1f);
        }

        public override void OnArrived(FxPool fx)
        {
            if (arrive != null && View.Look != null) View.Look.Act(arrive);
            if (arriveFx != null) fx.Play(arriveFx, 1f, transform.localPosition);
        }

        public override void PrepareFx(FxPool fx, int each)
        {
            foreach (var one in trail.All) if (one != null) fx.Prepare(one, 1f, 1);
            if (arriveFx != null) fx.Prepare(arriveFx, 1f, 1);
        }
    }
}
