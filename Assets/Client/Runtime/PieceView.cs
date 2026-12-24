using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;
using UnityEngine.Rendering;

namespace Match3.Client
{
    /// <summary>
    /// 挂在棋子预制体的根上。自己不管长什么样，只把棋盘播到的时刻转给同一个物体上的 <see cref="PieceViewPart"/>，
    /// 并保证同一时间只播一个动画。
    /// <para>位置由棋盘移动，动画片段只动子物体 <c>Gem</c>（主图）的形状。</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PieceView : MonoBehaviour
    {
        [SerializeField, Label("主图")] SpriteRenderer main;
        [SerializeField, Label("描边")] SpriteRenderer outline;
        [SerializeField, Label("动画播放器")] Animation anim;

        [Tooltip("死亡以后，上面的棋子隔多久才能掉过这一格。和特效多长无关")]
        [SerializeField, Label("占用该格"), Min(0f)] float holdSeconds = 0.15f;

        [Header("已经搬来，等做到目标和提示时再用")]
        [Label("收集特效")] public GameObject collectFx;
        [Label("速度"), Min(0.01f)] public float collectSpeed = 1f;
        [Label("提示动画")] public AnimationClip highlightClip;
        [Label("速度"), Min(0.01f)] public float highlightSpeed = 1f;

        PieceViewPart[] parts, acting;   // 全部的；这种棋子用得上的
        PieceDef shown;
        Sprite common, commonOutline;
        SortingGroup raised;
        readonly Dictionary<(AnimationClip, float), string> guests = new Dictionary<(AnimationClip, float), string>();   // 别的棋子让它播的，登记以后叫什么

        public SpriteRenderer Main => main;
        public SpriteRenderer Outline => outline;
        /// <summary>死亡以后还占着这一格多少秒。</summary>
        public float HoldSeconds => holdSeconds;
        /// <summary>有东西可看：有图，或者有会动的本体。上场以后才准，图可能是上场时才换上的。</summary>
        public bool HasLook => main.sprite != null || acting.Any(part => part.GivesLook);

        void Awake() => Prepare();

        /// <summary>创建后调用一次。编辑器里预览时 Awake 不会执行，由预览来调用。</summary>
        public void Prepare()
        {
            if (parts != null) return;
            common = main.sprite;
            if (outline != null) commonOutline = outline.sprite;
            acting = parts = GetComponents<PieceViewPart>().OrderBy(part => part is FallbackView).ToArray();   // 占位的放最后，别的都摆好了才知道要不要它
            foreach (var part in parts) part.Attach(this);
        }

        /// <summary>成为这种棋子、这一颗的颜色和方向的样子，回到没有动画的状态。</summary>
        public void Show(PieceDef piece, Traits traits)
        {
            if (shown != piece)
            {
                shown = piece;
                acting = parts.Where(part => part.Serves(piece)).ToArray();
            }
            if (raised != null) raised.enabled = false;
            Rest();
            main.sprite = common;
            if (outline != null) outline.sprite = commonOutline;
            foreach (var part in acting) part.OnShow(piece, traits);
        }

        public void PlayMade() { foreach (var part in acting) part.OnMade(); }
        /// <param name="direction">往哪边换，y 向上。</param>
        public void PlaySwap(Vector3 direction) { foreach (var part in acting) part.OnSwap(direction); }
        public void PlayBlocked(Vector3 direction) { foreach (var part in acting) part.OnBlocked(direction); }
        public void PlayDrop() { foreach (var part in acting) part.OnDrop(); }
        public void PlayLand() { foreach (var part in acting) part.OnLand(); }

        /// <summary>死亡之前要先演多久，没有要演的就是 0。还没有上场的，问它的预制体。</summary>
        public float SecondsBeforeDying(FxPool fx, PieceDef piece)
        {
            float seconds = 0f;
            foreach (var part in acting ?? GetComponents<PieceViewPart>().Where(part => part.Serves(piece))) seconds = Mathf.Max(seconds, part.SecondsBeforeDying(fx));
            return seconds;
        }

        public void PlayDying(FxPool fx) { foreach (var part in acting) part.OnDying(fx); }

        /// <summary>在自己的位置放死亡特效；没有配特效就返回 false。</summary>
        public bool PlayRemove(FxPool fx)
        {
            bool played = false;
            foreach (var part in acting) played |= part.OnDied(fx);
            return played;
        }

        /// <summary>给会用到的特效各备几份。在预制体上调用，那时 Awake 还没有执行过。</summary>
        public void PrepareFx(FxPool fx, int each)
        {
            foreach (var part in GetComponents<PieceViewPart>()) part.PrepareFx(fx, each);
        }

        /// <summary>被彩球射中：亮出描边，播这个动画，直到 <see cref="Calm"/>。</summary>
        internal void LightUp(ViewClip clip)
        {
            var key = (clip.Clip, clip.Speed);
            if (!guests.TryGetValue(key, out string name)) guests.Add(key, name = AddClip(clip.Clip, clip.Speed));
            Play(name);
            if (outline != null) outline.gameObject.SetActive(true);
        }

        /// <summary>不再亮着，回到没有动画的状态。</summary>
        internal void Calm() => Rest();

        /// <summary>换掉「公用」里的图。空着的不换。</summary>
        internal void Dress(Sprite newMain, Sprite newOutline)
        {
            if (newMain != null) main.sprite = newMain;
            if (newOutline != null && outline != null) outline.sprite = newOutline;
        }

        /// <summary>整个盖到别的棋子上面，直到下一次上场。各种棋子的图和特效各有各的先后，要并成一组才能一起提上来；描边本来就在最上面，照它的来。</summary>
        internal void Raise()
        {
            if (raised == null) raised = gameObject.AddComponent<SortingGroup>();
            var top = outline != null ? outline : main;
            raised.sortingLayerID = top.sortingLayerID;
            raised.sortingOrder = top.sortingOrder;
            raised.enabled = true;
        }

        /// <summary>登记一个动画，返回播放时用的名字；没有动画就是 null。</summary>
        internal string AddClip(AnimationClip clip, float speed)
        {
            if (anim == null || clip == null) return null;
            string name = clip.name + "#" + anim.GetClipCount();   // 同一个片段可以用不同的速度登记几次
            anim.AddClip(clip, name);
            anim[name].speed = speed;
            return name;
        }

        /// <summary>停下正在播的，从头播这个。</summary>
        internal void Play(string name)
        {
            Rest();
            if (name != null) anim.Play(name);
        }

        void Rest()
        {
            if (outline != null) outline.gameObject.SetActive(false);
            if (anim == null) return;
            anim.Stop();
            main.transform.localPosition = Vector3.zero;
            main.transform.localRotation = Quaternion.identity;
            main.transform.localScale = Vector3.one;
        }
    }
}
