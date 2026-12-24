using Match3.Ecs;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 棋子的一个样子，挂在外观预制体的根上。几个样子就是几个预制体，只用一张图的也一样；什么时候用哪个，由 <see cref="LookView"/> 选。
    /// <para>根下面固定两个子物体：<c>Body</c> 是本体，一张图或者一个会动的特效；<c>Outline</c> 是描边，平常关着。
    /// 交换、下落这些动画动的是它外面那一层，两边互不影响。</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PieceLook : MonoBehaviour
    {
        [SerializeField, Label("描边")] SpriteRenderer outline;
        [Tooltip("本体会动才有")]
        [SerializeField, Label("播放器"), CanBeEmpty] FxClipPlayer player;
        [Tooltip("停在它的最后一帧，要把别的片段改过的都还原")]
        [SerializeField, Label("平常"), CanBeEmpty] AnimationClip rest;
        [SerializeField, Label("生成"), CanBeEmpty] AnimationClip made;
        [SerializeField, Label("落地"), CanBeEmpty] AnimationClip land;

        internal void Rest()
        {
            Highlight(false);
            if (player != null && rest != null) player.Play(rest, rest.length);
        }

        internal void Made() => Perform(made);
        /// <summary>刚生成就掉下来的，让生成的动画播完。</summary>
        internal void Land() { if (player != null && (player.Clip != made || player.Finished)) Perform(land); }
        /// <summary>播这一段，直到下一次上场。空着就不动。</summary>
        internal void Perform(AnimationClip clip) { if (player != null && clip != null) player.Play(clip); }
        internal void Highlight(bool on) { if (outline != null) outline.gameObject.SetActive(on); }
    }
}
