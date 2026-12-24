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
        [SerializeField, Label("生成"), CanBeEmpty] AnimationClip made;
        [SerializeField, Label("落地"), CanBeEmpty] AnimationClip land;

        public override bool GivesLook => player != null;

        public override void OnShow(PieceDef piece, Traits traits)
        {
            player.gameObject.SetActive(!(View.TryGetComponent(out AxisView axis) && axis.HasBody(traits.Axis)));   // 有的方向用自己的
            Clips.Rest();
        }

        public override void OnMade() => Clips.Made();
        public override void OnLand() => Clips.Land();
        /// <summary>播别的画面组件指定的一段，直到下一次上场。</summary>
        internal void Perform(AnimationClip clip) => player.Play(clip);

        BodyClips Clips => new BodyClips(player, rest, made, land);
    }

    /// <summary>会动的本体，在各个时刻播哪一段。</summary>
    readonly struct BodyClips
    {
        readonly FxClipPlayer player;
        readonly AnimationClip rest, made, land;

        public BodyClips(FxClipPlayer player, AnimationClip rest, AnimationClip made, AnimationClip land)
        {
            this.player = player;
            this.rest = rest;
            this.made = made;
            this.land = land;
        }

        public void Rest() { if (rest != null) player.Play(rest, rest.length); }
        public void Made() { if (made != null) player.Play(made); }
        /// <summary>刚生成就掉下来的，让生成的动画播完。</summary>
        public void Land() { if (land != null && (player.Clip != made || player.Finished)) player.Play(land); }
    }
}
