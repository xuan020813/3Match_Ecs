using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 外观里自己有颜色的一格，例如蘑菇箱里的一个蘑菇：颜色用掉了，这一格就空了。
    /// 本体里放几个就有几格，先后照它们在本体里排的。
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(FxClipPlayer))]
    public sealed class ColorSlot : MonoBehaviour
    {
        [Tooltip("预制体上放着哪张图，不知道是什么颜色时就画哪张")]
        [SerializeField, Label("图画在")] SpriteRenderer picture;
        [SerializeField, Label("每种颜色")] ByColor<Sprite> pictures;
        [SerializeField, Label("有颜色时")] AnimationClip full;
        [Tooltip("播完停在空了的样子")]
        [SerializeField, Label("用掉时")] AnimationClip spent;

        FxClipPlayer player;
        Sprite sample;

        /// <param name="color">是什么颜色，空了就是 None。</param>
        internal void Show(Colors color)
        {
            Prepare();
            if (color != Colors.None) picture.sprite = pictures[color];
            Settle(color == Colors.None ? spent : full);
        }

        /// <summary>不知道是什么颜色，照预制体上的画。</summary>
        internal void ShowSample()
        {
            Prepare();
            picture.sprite = sample;
            Settle(full);
        }

        internal void Spend()
        {
            Prepare();
            player.Play(spent);
        }

        void Settle(AnimationClip clip) => player.Play(clip, clip.length);

        void Prepare()
        {
            if (player != null) return;
            player = GetComponent<FxClipPlayer>();
            sample = picture.sprite;
        }
    }
}
