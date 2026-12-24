using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>从尾巴往回收的链条，挨一下怎么缩短。每一节长什么样，在外观里按头、中间、尾选。</summary>
    [ViewOf(typeof(Chain)), DisallowMultipleComponent, Label("缩短")]
    public sealed class ChainView : PieceViewPart
    {
        [Tooltip("最末一节往前一节缩回去；0 就是当场不见，照「死亡」演")]
        [SerializeField, Label("缩多久"), Min(0f)] float seconds;
        [Tooltip("最末一节照原样滑过去，盖住前一节，看起来像整条短了一截；不勾就压扁。前一节是头的，总是压扁")]
        [SerializeField, Label("整节滑过去")] bool slides;
        [Tooltip("最末一节在缩的时候，头以外的每一节播这一段，播完回到平常")]
        [SerializeField, Label("每节跟着播"), CanBeEmpty] AnimationClip body;
        [Tooltip("最末一节在缩的时候，头的本体播这一段，播完回到平常")]
        [SerializeField, Label("头跟着播"), CanBeEmpty] AnimationClip head;
        [SerializeField, Label("缩的时候在头上放"), CanBeEmpty] GameObject headFx;
        [SerializeField, Label("缩完在尾上放"), CanBeEmpty] GameObject tailFx;

        public float Seconds => seconds;
        internal bool Slides => slides;

        /// <summary>自己不是头，最末一节开始往回缩。</summary>
        internal void PlayAlong() { if (body != null && View.Look != null) View.Look.Act(body); }

        /// <summary>自己是头，最末一节开始往回缩。</summary>
        public override void OnShortened(FxPool fx)
        {
            if (head != null && View.Look != null) View.Look.Act(head);
            if (headFx != null) fx.PlayWith(View, headFx, 1f);
        }

        internal void PlayFolded(FxPool fx, Vector3 at) { if (tailFx != null) fx.Play(tailFx, 1f, at); }

        public override void PrepareFx(FxPool fx, int each) { foreach (var one in new[] { headFx, tailFx }) if (one != null) fx.Prepare(one, 1f, 1); }
    }
}
