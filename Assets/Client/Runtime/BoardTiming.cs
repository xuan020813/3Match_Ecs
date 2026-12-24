using System;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>棋盘移动棋子的快慢，单位都是秒。动画和特效的快慢在各棋子的预制体上。</summary>
    [Serializable]
    public sealed class BoardTiming
    {
        [Tooltip("交换时移动一格用多久")]
        [SerializeField, Min(0.01f)] float swap = 0.15f;
        [Tooltip("合成时，几个棋子滑到一起用多久")]
        [SerializeField, Min(0.01f)] float merge = 0.15f;
        [Tooltip("没有死亡特效的，或只是离场的，缩小消失用多久")]
        [SerializeField, Min(0.01f)] float shrink = 0.15f;
        [Tooltip("爆炸往外波及，每远一格晚多久")]
        [SerializeField, Min(0f)] float spread = 0.05f;
        [Tooltip("掉一格用多久；掉得越远，平均越快")]
        [SerializeField, Min(0.01f)] float fall = 0.13f;

        public float Swap => swap;
        public float Merge => merge;
        public float Shrink => shrink;
        public float Spread => spread;
        public float Fall(float cells) => fall * Mathf.Sqrt(Mathf.Max(1f, cells));
    }
}
