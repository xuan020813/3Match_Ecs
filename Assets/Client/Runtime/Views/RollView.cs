using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 整片往上卷掉一排：每一颗的图往上冲过头，再弹回来，正好矮一排。
    /// 超出原来那一片的要挡住，所以图上的「遮罩交互」要选「只在遮罩里显示」，遮罩每格一个，不跟着动。
    /// </summary>
    [ViewOf(typeof(RollUp)), DisallowMultipleComponent, Label("卷起一排")]
    public sealed class RollView : PieceViewPart
    {
        /// <summary>前面这一段往上冲，剩下的弹回来。</summary>
        const float Up = 0.8f;

        [Tooltip("0 就是当场不见，照「死亡」演")]
        [SerializeField, Label("卷多久"), Min(0f)] float seconds;
        [Tooltip("一共往上多少格，再弹回到一格")]
        [SerializeField, Label("冲多高"), Min(1f)] float height = 1.2f;
        [Tooltip("一格大小的图，盖住的地方才看得见")]
        [SerializeField, Label("每格的遮罩"), CanBeEmpty] Sprite mask;
        [Tooltip("最上面一排才有，不跟着卷")]
        [SerializeField, Label("顶上的横杆"), CanBeEmpty] GameObject rail;

        GameObject shownRail;

        public float Seconds => seconds;

        protected override void OnAttached()
        {
            if (mask != null)
            {
                var hole = new GameObject("Mask").AddComponent<SpriteMask>();
                hole.transform.SetParent(transform, false);
                hole.sprite = mask;
            }
            if (rail != null) shownRail = Instantiate(rail, transform, false);
        }

        public override void OnShow(PieceDef piece, Traits traits, int health) => View.Gem.localPosition = Vector3.zero;
        public override void OnJoined(Joined joined) { if (shownRail != null) shownRail.SetActive((joined.Sides & Directions.Up) == 0); }

        /// <summary>自己的图往上卷一格，卷完回到原位。</summary>
        internal void Roll(Tweens tweens, float start, System.Action done = null)
        {
            var gem = View.Gem;
            tweens.Move(gem, new Vector3(0f, height), start, seconds * Up, _ => tweens.Move(gem, Vector3.up, start + seconds * Up, seconds * (1f - Up), __ =>
            {
                gem.localPosition = Vector3.zero;
                done?.Invoke();
            }));
        }
    }
}
