using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>下落和落地的动画。</summary>
    [DisallowMultipleComponent, Label("下落"), ViewOf(typeof(Fallable))]
    public sealed class FallView : PieceViewPart
    {
        [SerializeField, Label("下落")] ViewClip drop = new ViewClip();
        [SerializeField, Label("落地")] ViewClip land = new ViewClip();

        protected override void OnAttached()
        {
            drop.AddTo(View);
            land.AddTo(View);
        }

        public override void OnDrop() => drop.Play(View);
        public override void OnLand() => land.Play(View);
    }
}
