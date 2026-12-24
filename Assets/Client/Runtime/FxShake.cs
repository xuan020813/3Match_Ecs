using Match3.Ecs;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>挂在特效预制体上：这个特效一放出来，整个棋盘跟着抖。</summary>
    [DisallowMultipleComponent]
    public sealed class FxShake : MonoBehaviour
    {
        [Tooltip("最多偏离原位多少格")]
        [SerializeField, Label("抖多大"), Min(0f)] float range = 0.06f;
        [SerializeField, Label("抖多久"), Min(0f)] float seconds = 0.15f;
        [SerializeField, Label("晚多久开始"), Min(0f)] float delay;

        public float Range => range;
        public float Delay => delay;
        /// <summary>从放出来算，到什么时候停。</summary>
        public float End => delay + seconds;
    }
}
