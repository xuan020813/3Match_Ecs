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
    /// <para>固定三层：根由棋盘移动，停在自己占的那块地方的正中；子物体 <c>Gem</c> 由交换、下落这些动画动；再里面是 <see cref="LookView"/> 选出来的外观。
    /// 图没有对准格子的，在预制体里挪 <c>Gem</c>，也可以转、缩放，对这种棋子的全部外观都算数。</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PieceView : MonoBehaviour
    {
        /// <summary>比覆盖层还高；比普通棋子高，但是在石头这样的障碍下面。</summary>
        const string TopLayer = "Window", OverLayer = "SuperGem";
        /// <summary>地面层画在格子上面、棋子下面，覆盖层画在棋子上面。</summary>
        const string GroundLayer = "Tile", CoverLayer = "Chain";
        /// <summary>普通的棋子在这一层。</summary>
        const string PieceLayer = "Gems";
        /// <summary>遮罩多宽多高，比一颗棋子连同它的特效大就行。</summary>
        const float MaskSize = 6f;
        static Sprite block;

        [SerializeField, Label("动画动的那一层")] Transform gem;
        [SerializeField, Label("动画播放器")] Animation anim;

        [Tooltip("死亡以后，上面的棋子隔多久才能掉过这一格。和特效多长无关")]
        [SerializeField, Label("占用该格"), Min(0f)] float holdSeconds = 0.15f;

        [Header("已经搬来，等做到目标和提示时再用")]
        [Label("收集特效")] public GameObject collectFx;
        [Label("速度"), Min(0.01f)] public float collectSpeed = 1f;
        [Label("提示动画")] public AnimationClip highlightClip;
        [Label("速度"), Min(0.01f)] public float highlightSpeed = 1f;

        // 全部的；这种棋子用得上的。不存：不然编辑器重新编译以后，预制体上的会从没有变成空的一串
        [System.NonSerialized] PieceViewPart[] parts, acting;
        PieceDef shown;
        LookView look;
        Transform stand;                 // 外观放在这里面
        SortingGroup group;              // 整个并成一组来排画的先后；棋子层平常用不着，各种图和特效各有各的先后
        SpriteMask mask;                 // 只画一部分时才开着，用到时才建
        readonly List<Renderer> clipped = new List<Renderer>();   // 这时只在遮罩里画的
        readonly Dictionary<(AnimationClip, float), string> guests = new Dictionary<(AnimationClip, float), string>();   // 别的棋子让它播的，登记以后叫什么

        public Transform Gem => gem;
        internal Transform Stand => stand;
        /// <summary>这一颗占几格宽、几格高，朝左朝右的已经横过来了。</summary>
        public (int Width, int Height) Size { get; private set; }
        /// <summary>有朝向的，最前面那一格离正中多远。没有朝向，或者往前只占一格的，就是 0。</summary>
        internal Vector3 Front { get; private set; }
        public LookView Look => look;
        /// <summary>第几次上场。棋子物体会重复使用，靠它认出是不是还是那一颗。</summary>
        internal int Life { get; private set; }
        /// <summary>死亡以后还占着这一格多少秒。</summary>
        public float HoldSeconds => holdSeconds;
        /// <summary>有东西可看。上场以后才准，不同的颜色、方向、血量用的外观不一样。</summary>
        public bool HasLook => look != null && look.Shown != null;

        void Awake() => Prepare();

        /// <summary>创建后调用一次。编辑器里预览时 Awake 不会执行，由预览来调用。</summary>
        public void Prepare()
        {
            if (parts != null) return;
            stand = Settle();
            look = GetComponent<LookView>();
            acting = parts = GetComponents<PieceViewPart>().OrderBy(part => part is FallbackView).ToArray();   // 占位的放最后，别的都摆好了才知道要不要它
            foreach (var part in parts) part.Attach(this);
        }

        /// <summary>
        /// 预制体里挪过 <c>Gem</c> 的，挪了多少改放在它里面的一层上，外观就放在那一层里。
        /// 不能留在 <c>Gem</c> 上：动画写的是它从原位动到哪里，一播就没了。
        /// </summary>
        Transform Settle()
        {
            if (gem.localPosition == Vector3.zero && gem.localRotation == Quaternion.identity && gem.localScale == Vector3.one) return gem;
            var inner = new GameObject("Offset").transform;
            inner.SetParent(gem, false);
            (inner.localPosition, inner.localRotation, inner.localScale) = (gem.localPosition, gem.localRotation, gem.localScale);
            (gem.localPosition, gem.localRotation, gem.localScale) = (Vector3.zero, Quaternion.identity, Vector3.one);
            return inner;
        }

        /// <summary>成为这种棋子、这一颗的颜色、方向和血量的样子，回到没有动画的状态。</summary>
        /// <param name="health">还有几点血，没有血量的是 0。</param>
        public void Show(PieceDef piece, Traits traits, int health = 0)
        {
            if (shown != piece)
            {
                shown = piece;
                acting = parts.Where(part => part.Serves(piece)).ToArray();
            }
            Size = piece.SizeFacing(traits.Direction);
            Front = Facing.StepOf(traits.Direction) * ((piece.Height - 1) / 2f);
            Life++;
            ShowWhole();
            Lower();
            Rest();
            gem.gameObject.SetActive(true);   // 上次死亡之前可能藏起来过
            foreach (var part in acting) part.OnShow(piece, traits, health);
        }

        public void PlayMade() { foreach (var part in acting) part.OnMade(); }
        internal void PlayCombined(Axes used, Axes across) { foreach (var part in acting) part.OnCombined(used, across); }
        /// <param name="direction">往哪边换，y 向上。</param>
        public void PlaySwap(Vector3 direction) { foreach (var part in acting) part.OnSwap(direction); }
        public void PlayBlocked(Vector3 direction) { foreach (var part in acting) part.OnBlocked(direction); }
        public void PlayDrop() { foreach (var part in acting) part.OnDrop(); }
        public void PlayLand() { foreach (var part in acting) part.OnLand(); }
        /// <param name="left">还剩几点血。是 0 的，打空了还留着。</param>
        public void PlayHurt(int left, FxPool fx) { foreach (var part in acting) part.OnHurt(left, fx); }
        /// <param name="health">回完以后有几点血。</param>
        public void PlayHealed(int health, FxPool fx = null)
        {
            foreach (var part in acting) part.OnHealed(health);
            Change(ChangeKind.Healed, fx);
        }

        /// <param name="traits">换完以后的颜色和方向。</param>
        public void PlayRecolored(Traits traits, FxPool fx = null)
        {
            foreach (var part in acting) part.OnRecolored(traits);
            Change(ChangeKind.Recolored, fx);
        }

        /// <param name="full">里面藏着东西。</param>
        /// <param name="kind">是怎么变的；0 是上场时就这样。</param>
        /// <param name="way">里面的往哪边跑。</param>
        public void PlayFilled(bool full, ChangeKind kind = 0, FxPool fx = null, Directions way = Directions.None)
        {
            foreach (var part in acting) part.OnFilled(full, opening: kind == 0);
            if (kind != 0) Change(kind, fx, way);
        }

        void Change(ChangeKind kind, FxPool fx, Directions way = Directions.None) { if (fx != null) foreach (var part in acting) part.OnChanged(kind, way, fx); }

        public void PlayJoined(Joined joined) { foreach (var part in acting) part.OnJoined(joined); }
        internal void PlayShortened(FxPool fx) { foreach (var part in acting) part.OnShortened(fx); }
        internal void PlayReleased(bool flies, float seconds, FxPool fx) { foreach (var part in acting) part.OnReleased(flies, seconds, fx); }
        internal void PlayReleaseLanded(FxPool fx) { foreach (var part in acting) part.OnReleaseLanded(fx); }
        /// <param name="skipped">动身前要先演的，这次有多少秒不演。</param>
        public void PlayMove(Vector3 direction, FxPool fx, float skipped = 0f) { foreach (var part in acting) part.OnMove(direction, skipped, fx); }
        internal void PlayArrived(FxPool fx) { foreach (var part in acting) part.OnArrived(fx); }
        internal void PlayTurning(FxPool fx) { foreach (var part in acting) part.OnTurning(fx); }

        /// <param name="left">每种颜色还剩几次；null 是没有次数，或者还没定。</param>
        public void PlayColorsLeft(ColorCounts? left) { foreach (var part in acting) part.OnColorsLeft(left); }
        /// <param name="left">这种颜色还剩几次。</param>
        public void PlayColorSpent(Colors color, int left) { foreach (var part in acting) part.OnColorSpent(color, left); }

        /// <param name="left">每一条还差几个。</param>
        /// <param name="place">牌子挂在哪里；null 是挂在同一片的别的棋子上。</param>
        public void PlayGoal(IReadOnlyList<Collect> collects, IReadOnlyList<int> left, GoalPlace? place) { foreach (var part in acting) part.OnGoal(collects, left, place); }
        public void PlayCollected(int line, int left, FxPool fx) { foreach (var part in acting) part.OnCollected(line, left, fx); }

        /// <summary>死亡之前要先演多久，没有要演的就是 0。还没有上场的，问它的预制体。</summary>
        public float SecondsBeforeDying(FxPool fx, PieceDef piece)
        {
            float seconds = 0f;
            foreach (var part in acting ?? GetComponents<PieceViewPart>().Where(part => part.Serves(piece))) seconds = Mathf.Max(seconds, part.SecondsBeforeDying(fx));
            return seconds;
        }

        /// <param name="hit">挨打的就是它，不是跟着别的一起死亡的。</param>
        public void PlayDying(bool hit, FxPool fx) { foreach (var part in acting) part.OnDying(hit, fx); }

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
            if (look != null) look.Highlight(true);
        }

        /// <summary>不再亮着，回到没有动画的状态。</summary>
        internal void Calm() => Rest();

        /// <summary>整个盖到别的棋子上面，直到 <see cref="Lower"/>，或者下一次上场。</summary>
        internal void Raise() => Draw(TopLayer, short.MaxValue);

        /// <summary>只比普通的棋子高一点，例如缩回去的一节盖住前一节，头上的零件还在它上面。</summary>
        internal void Lift() => Draw(OverLayer, short.MaxValue);

        /// <summary>装在壳里的：画在棋子层下面，直到 <see cref="Lower"/>。</summary>
        internal void Tuck() => Draw(GroundLayer, 1);

        /// <summary>放回自己平常的那一层。</summary>
        internal void Lower()
        {
            if (shown.Layer != Layer.Main) Draw(shown.Layer == Layer.Ground ? GroundLayer : CoverLayer, 0);
            else if (group != null) group.enabled = false;
        }

        /// <summary>
        /// 只画 <paramref name="top"/> 以下的，直到 <see cref="ShowWhole"/>，或者下一次上场。这条线不跟着棋子动，所以棋子动了要再调用一次。
        /// 遮罩只管同一组里的，免得别的棋子从这里露出来，所以先并成一组。遮不住的那几样，这时整个不画。
        /// </summary>
        /// <param name="top">在父物体里有多高。</param>
        internal void ShowBelow(float top)
        {
            if (mask == null) mask = MakeMask();
            if (!mask.enabled)
            {
                mask.enabled = true;
                if (group == null || !group.enabled) Draw(PieceLayer, 0);
                foreach (var one in GetComponentsInChildren<Renderer>(true)) if (one != mask) Clip(one);
            }
            mask.transform.position = transform.parent.TransformPoint(new Vector3(transform.localPosition.x, top));
        }

        /// <summary>整个都画。</summary>
        internal void ShowWhole()
        {
            if (mask == null || !mask.enabled) return;
            mask.enabled = false;
            foreach (var one in clipped)
                if (one.forceRenderingOff) one.forceRenderingOff = false;
                else if (one is SpriteRenderer sprite) sprite.maskInteraction = SpriteMaskInteraction.None;
                else ((ParticleSystemRenderer)one).maskInteraction = SpriteMaskInteraction.None;
            clipped.Clear();
            if (group.sortingLayerName == PieceLayer) group.enabled = false;   // 是为了遮才并的
        }

        void Clip(Renderer one)
        {
            bool reached = one.GetComponentInParent<SortingGroup>(true) == group;   // 里面自己又并了一组的，遮罩管不到
            if (reached && one is SpriteRenderer sprite && sprite.maskInteraction == SpriteMaskInteraction.None) sprite.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
            else if (reached && one is ParticleSystemRenderer particles && particles.maskInteraction == SpriteMaskInteraction.None) particles.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
            else one.forceRenderingOff = true;
            clipped.Add(one);
        }

        SpriteMask MakeMask()
        {
            var made = new GameObject("Mask").AddComponent<SpriteMask>();
            made.transform.SetParent(transform, false);
            made.transform.localScale = new Vector3(MaskSize, MaskSize, 1f);
            made.sprite = block != null ? block : block = MakeBlock();
            made.enabled = false;
            return made;
        }

        /// <summary>一格大小的一整块，原点在上边的正中。</summary>
        static Sprite MakeBlock()
        {
            var made = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 1f), 1f, 0, SpriteMeshType.FullRect);
            made.hideFlags = HideFlags.HideAndDontSave;   // 大家合用，换场景也留着
            return made;
        }

        /// <summary>整个并成一组，画在这一层。</summary>
        void Draw(string sortingLayer, int order)
        {
            if (group == null && !TryGetComponent(out group)) group = gameObject.AddComponent<SortingGroup>();
            group.sortingLayerName = sortingLayer;
            group.sortingOrder = order;
            group.enabled = true;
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

        internal bool IsPlaying(string name) => name != null && anim.IsPlaying(name);

        void Rest()
        {
            if (look != null) look.Highlight(false);
            if (anim == null) return;
            anim.Stop();
            gem.localPosition = Vector3.zero;
            gem.localRotation = Quaternion.identity;
            gem.localScale = Vector3.one;
        }
    }
}
