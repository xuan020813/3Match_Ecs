using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 自己会动的主图，例如转着的螺旋桨。交换、下落这些动画只能动位置和大小，要一张一张换图的放在这里，
    /// 由子物体上的 <see cref="FxClipPlayer"/> 播，两边互不影响。
    /// </summary>
    [DisallowMultipleComponent, Label("帧动画")]
    public sealed class BodyView : PieceViewPart
    {
        [SerializeField, Label("播放器")] FxClipPlayer player;
        [Tooltip("停在它的最后一帧，要把别的片段改过的都还原")]
        [SerializeField, Label("平常")] AnimationClip rest;
        [SerializeField, Label("生成")] AnimationClip made;
        [SerializeField, Label("落地")] AnimationClip land;

        public override void OnShow(PieceDef piece, Colors color)
        {
            if (rest != null) player.Play(rest, rest.length);
        }

        public override void OnMade()
        {
            if (made != null) player.Play(made);
        }

        /// <summary>刚生成就掉下来的，让生成的动画播完。</summary>
        public override void OnLand()
        {
            if (land != null && (player.Clip != made || player.Finished)) player.Play(land);
        }
    }
}
