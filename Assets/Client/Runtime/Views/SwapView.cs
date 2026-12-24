using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>交换时，和对面换不动时的动画。</summary>
    [DisallowMultipleComponent, Label("交换"), ViewOf(typeof(Swappable))]
    public sealed class SwapView : PieceViewPart
    {
        [SerializeField, Label("交换")] ViewClips4 swap = new ViewClips4();
        [SerializeField, Label("换不动")] ViewClips4 blocked = new ViewClips4();

        protected override void OnAttached()
        {
            swap.AddTo(View);
            blocked.AddTo(View);
        }

        public override void OnSwap(Vector3 direction) => swap.Play(View, direction);
        public override void OnBlocked(Vector3 direction) => blocked.Play(View, direction);
    }
}
