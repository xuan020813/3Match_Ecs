using Match3.Ecs;
using Match3.Game;
using UnityEngine;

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

        PieceViewPart[] parts;

        public SpriteRenderer Main => main;
        public SpriteRenderer Outline => outline;
        /// <summary>死亡以后还占着这一格多少秒。</summary>
        public float HoldSeconds => holdSeconds;

        void Awake() => Prepare();

        /// <summary>创建后调用一次。编辑器里预览时 Awake 不会执行，由预览来调用。</summary>
        public void Prepare()
        {
            if (parts != null) return;
            parts = GetComponents<PieceViewPart>();
            foreach (var part in parts) part.Attach(this);
        }

        /// <summary>成为这种棋子、这种颜色的样子，回到没有动画的状态。</summary>
        public void Show(PieceDef piece, Colors color)
        {
            Rest();
            foreach (var part in parts) part.OnShow(piece, color);
        }

        public void PlayMade() { foreach (var part in parts) part.OnMade(); }
        /// <param name="direction">往哪边换，y 向上。</param>
        public void PlaySwap(Vector3 direction) { foreach (var part in parts) part.OnSwap(direction); }
        public void PlayBlocked(Vector3 direction) { foreach (var part in parts) part.OnBlocked(direction); }
        public void PlayDrop() { foreach (var part in parts) part.OnDrop(); }
        public void PlayLand() { foreach (var part in parts) part.OnLand(); }

        /// <summary>在自己的位置放死亡特效；没有配特效就返回 false。</summary>
        public bool PlayRemove(FxPool fx)
        {
            bool played = false;
            foreach (var part in parts) played |= part.OnDied(fx);
            return played;
        }

        /// <summary>给会用到的特效各备几份。在预制体上调用，那时 Awake 还没有执行过。</summary>
        public void PrepareFx(FxPool fx, int each)
        {
            foreach (var part in GetComponents<PieceViewPart>()) part.PrepareFx(fx, each);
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
            if (anim == null) return;
            anim.Stop();
            main.transform.localPosition = Vector3.zero;
            main.transform.localRotation = Quaternion.identity;
            main.transform.localScale = Vector3.one;
        }
    }
}
