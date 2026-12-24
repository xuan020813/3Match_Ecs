using System;
using System.Collections.Generic;
using Match3.Ecs;
using Match3.Game;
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
        [Serializable]
        public struct Along
        {
            [SerializeField, Label("播放器")] FxClipPlayer player;
            [SerializeField, Label("播什么")] AnimationClip clip;
            [Tooltip("空着就停在最后一帧")]
            [SerializeField, Label("播完接着"), CanBeEmpty] AnimationClip then;

            internal void Play() => player.Play(clip, then: then);
        }

        [SerializeField, Label("描边")] SpriteRenderer outline;
        [Tooltip("本体会动才有")]
        [SerializeField, Label("播放器"), CanBeEmpty] FxClipPlayer player;
        [Tooltip("停在它的最后一帧，要把别的片段改过的都还原")]
        [SerializeField, Label("平常"), CanBeEmpty] AnimationClip rest;
        [SerializeField, Label("生成"), CanBeEmpty] AnimationClip made;
        [SerializeField, Label("落地"), CanBeEmpty] AnimationClip land;
        [Tooltip("挨了一下成为这个样子时播，播完回到「平常」。所以它要从上一级的样子演起")]
        [SerializeField, Label("挨打"), CanBeEmpty] AnimationClip hurt;
        [Tooltip("本体里别的播放器，挨打时也各播一段")]
        [SerializeField, Label("挨打时一起播")] List<Along> along = new List<Along>();

        ColorSlot[] slots;

        internal void Rest()
        {
            Highlight(false);
            if (player != null && rest != null) player.Play(rest, rest.length);
        }

        internal void Made() => Perform(made);
        /// <summary>刚生成就掉下来的，让生成的动画播完。</summary>
        internal void Land() { if (player != null && (player.Clip != made || player.Finished)) Perform(land); }
        internal void Hurt()
        {
            if (player != null && hurt != null) player.Play(hurt, then: rest);
            foreach (var one in along) one.Play();
        }

        /// <summary>播这一段，直到下一次上场。空着就不动。</summary>
        internal void Perform(AnimationClip clip) { if (player != null && clip != null) player.Play(clip); }

        /// <summary>本体里自己有颜色的那几格。</summary>
        /// <param name="colors">每一格是什么颜色，空了的、排不到的都没有颜色。null 是不知道，照预制体上的画。</param>
        internal void Paint(IReadOnlyList<Colors> colors)
        {
            slots ??= GetComponentsInChildren<ColorSlot>(true);
            for (int i = 0; i < slots.Length; i++)
                if (colors == null) slots[i].ShowSample();
                else slots[i].Show(i < colors.Count ? colors[i] : Colors.None);
        }

        /// <summary>用掉第 <paramref name="slot"/> 格的颜色。</summary>
        internal void Spend(int slot) { if (slot < slots.Length) slots[slot].Spend(); }

        internal void Highlight(bool on) { if (outline != null) outline.gameObject.SetActive(on); }
    }
}
