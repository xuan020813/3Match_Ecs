using Match3.Ecs;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>自己没有挨打，被带着抖一下：红瓦片。</summary>
    [DisallowMultipleComponent, Label("跟着抖")]
    public sealed class QuiverView : PieceViewPart
    {
        [Tooltip("周围 8 格里，同一种的没了一颗")]
        [SerializeField, Label("旁边没了")] ViewClip beside = new ViewClip();
        [Tooltip("和它同一格的棋子掉走，或者掉进来")]
        [SerializeField, Label("棋子掉过")] ViewClip passed = new ViewClip();

        protected override void OnAttached()
        {
            beside.AddTo(View);
            passed.AddTo(View);
        }

        /// <summary>正在抖的，不重新开始。</summary>
        internal void Quiver(bool fallen)
        {
            if (!beside.IsPlaying(View) && !passed.IsPlaying(View)) (fallen ? passed : beside).Play(View);
        }
    }
}
