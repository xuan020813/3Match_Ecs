using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 挂在一整片棋子正中的牌子：要收集什么颜色，还差几个。
    /// <para>牌子的正中就是整片的正中，绳子的长短跟着整片有多高。动画动的是中间的那几层，摆位置和动画互不影响。</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GoalTag : MonoBehaviour
    {
        [SerializeField, Label("牌子")] SpriteRenderer plate;
        [SerializeField, Label("每种颜色")] ByColor<Sprite> plates;
        [SerializeField, Label("什么颜色都算")] Sprite any;
        [SerializeField, Label("还差几个")] SpriteNumber number;
        [Tooltip("钉在整片最上面的那一头，它的原点到上边是半格")]
        [SerializeField, Label("挂钩")] Transform hook;
        [Tooltip("晃动绕着它转，下面是绳子和牌子")]
        [SerializeField, Label("绳子的上端")] Transform pivot;
        [Tooltip("牌子和数字一起")]
        [SerializeField, Label("牌子的正中")] Transform face;
        [Tooltip("竖着放，原点在上端，往下平铺")]
        [SerializeField, Label("绳子")] SpriteRenderer rope;
        [Tooltip("绳子的上端比挂钩的原点高多少，藏在挂钩后面")]
        [SerializeField, Label("绳子藏进挂钩")] float tucked = 0.33f;
        [Tooltip("绳子的下端比牌子的正中高多少")]
        [SerializeField, Label("绳子到牌子")] float reach = 0.38f;
        [SerializeField, Label("播放器")] FxClipPlayer player;
        [SerializeField, Label("收集到一个")] AnimationClip collected;
        [SerializeField, Label("拉下来")] AnimationClip pulled;

        public int Left => number.Value;

        /// <param name="height">这一片有几格高。只有一格高的没有地方画绳子，只有牌子。</param>
        internal void Show(Colors color, int left, int height)
        {
            gameObject.SetActive(left > 0);
            if (left <= 0) return;
            plate.sprite = color == Colors.None ? any : plates[color];
            number.Show(left);
            bool hangs = height > 1;
            hook.gameObject.SetActive(hangs);
            rope.gameObject.SetActive(hangs);
            hook.localPosition = new Vector3(hook.localPosition.x, height / 2f - 0.5f, 0f);
            float top = hook.localPosition.y + tucked;
            pivot.localPosition = new Vector3(0f, top, 0f);
            face.localPosition = new Vector3(0f, -top, 0f);
            player.Play(collected, collected.length);   // 停在没有动的样子
            LateUpdate();
        }

        /// <summary>又收集到了，还差 <paramref name="left"/> 个。</summary>
        internal void Count(int left)
        {
            number.Show(left);
            player.Play(collected);
        }

        internal void Pull() => player.Play(pulled);

        /// <summary>牌子被拉下来时，绳子跟着变长。</summary>
        void LateUpdate() => rope.size = new Vector2(rope.size.x, pivot.localPosition.y - reach - face.parent.localPosition.y);
    }
}
