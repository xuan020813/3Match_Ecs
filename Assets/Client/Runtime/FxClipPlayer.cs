using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Match3.Client
{
    /// <summary>
    /// 动画片段播放器：每次激活（含从对象池取出）都把 <see cref="clip"/> 从头播一遍，也可以用 <see cref="Play"/> 换一个播。
    /// <para>片段不循环时，播完停在最后一帧。子物体上的粒子由片段激活，激活时自动开始播。</para>
    /// </summary>
    [RequireComponent(typeof(Animator))]
    [DisallowMultipleComponent]
    public sealed class FxClipPlayer : MonoBehaviour
    {
        [SerializeField] private AnimationClip clip;

        private PlayableGraph _graph;

        private float _speed = 1f;

        private float _time;

        private AnimationClip _then;

        public AnimationClip Clip => clip;

        /// <summary>时间轴的播放速度倍率（1 是原速）。放出来之后再设也生效。</summary>
        public float Speed
        {
            get => _speed;
            set
            {
                _speed = value;
                if (HasGraph) _graph.GetRootPlayable(0).SetSpeed(value);
            }
        }

        /// <summary>片段播到第几秒。编辑器里没有在运行，由预览往前拨。</summary>
        public float Time
        {
            get => HasGraph ? (float)_graph.GetRootPlayable(0).GetTime() : _time;
            set => _time = value;
        }

        public bool Finished => clip == null || (!clip.isLooping && Time >= clip.length);

        private bool HasGraph => _graph.IsValid() && _graph.GetRootPlayableCount() > 0;

        /// <summary>换成 <paramref name="next"/>，从第 <paramref name="from"/> 秒开始播。</summary>
        /// <param name="then">播完接着播哪一段；没有就停在最后一帧。</param>
        public void Play(AnimationClip next, float from = 0f, AnimationClip then = null)
        {
            clip = next;
            _then = then;
            _time = from;
            if (Application.isPlaying && isActiveAndEnabled) Begin();   // 否则等激活时，或由预览来播
        }

        /// <summary>播完了，就接着播下一段。编辑器里没有在运行，由预览来问。</summary>
        public void Continue()
        {
            if (_then != null && Finished) Play(_then, Time - clip.length);
        }

        private void Update() => Continue();

        private void OnEnable()
        {
            _time = 0f;
            Begin();
        }

        private void OnDisable() => End();

        private void Begin()
        {
            End();
            if (clip == null) return;
            AnimationPlayableUtilities.PlayClip(GetComponent<Animator>(), clip, out _graph);
            _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            if (HasGraph)
            {
                _graph.GetRootPlayable(0).SetTime(_time);
                _graph.GetRootPlayable(0).SetSpeed(_speed);
            }
            _graph.Evaluate(0f);   // 当帧就落到开始的样子，不露出上次回池时的末帧状态
        }

        private void End()
        {
            if (_graph.IsValid()) _graph.Destroy();
        }
    }
}
