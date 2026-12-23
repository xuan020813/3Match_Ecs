using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Match3.Client
{
    /// <summary>
    /// 一次性特效的动画播放器：每次激活（含从对象池取出）都把 <see cref="clip"/> 从头播一遍。
    /// <para>片段不循环时，播完停在最后一帧。子物体上的粒子由片段激活，激活时自动开始播。</para>
    /// </summary>
    [RequireComponent(typeof(Animator))]
    [DisallowMultipleComponent]
    public sealed class FxClipPlayer : MonoBehaviour
    {
        [SerializeField] private AnimationClip clip;

        private PlayableGraph _graph;

        private float _speed = 1f;

        public AnimationClip Clip => clip;

        /// <summary>时间轴的播放速度倍率（1 是原速）。放出来之后再设也生效。</summary>
        public float Speed
        {
            get => _speed;
            set
            {
                _speed = value;
                if (_graph.IsValid() && _graph.GetRootPlayableCount() > 0) _graph.GetRootPlayable(0).SetSpeed(value);
            }
        }

        private void OnEnable()
        {
            if (clip == null) return;
            var animator = GetComponent<Animator>();
            AnimationPlayableUtilities.PlayClip(animator, clip, out _graph);
            _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            if (_graph.GetRootPlayableCount() > 0) _graph.GetRootPlayable(0).SetSpeed(_speed);
            _graph.Evaluate(0f);   // 激活当帧就落到第 0 帧，不露出上次回池时的末帧状态
        }

        private void OnDisable()
        {
            if (_graph.IsValid()) _graph.Destroy();
        }
    }
}
