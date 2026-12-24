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
        [Tooltip("掉第一格用多久，往后越来越快")]
        [SerializeField, Min(0.01f)] float fall = 0.13f;
        [Tooltip("放出来的棋子飞过去用多久，远近都一样，所以同时放出的同时落下")]
        [SerializeField, Min(0.01f)] float release = 0.35f;
        [Tooltip("放出来的棋子飞的时候，比起点和终点的连线最多高出几格")]
        [SerializeField, Min(0f)] float releaseHeight = 1.2f;
        [Tooltip("原地放出来的，从小变大用多久")]
        [SerializeField, Min(0.01f)] float grow = 0.15f;
        [Tooltip("搬到别的格用多久，远近都一样")]
        [SerializeField, Min(0.01f)] float move = 0.2f;

        public float Swap => swap;
        public float Merge => merge;
        public float Shrink => shrink;
        public float Spread => spread;
        public float Release => release;
        public float ReleaseHeight => releaseHeight;
        public float Grow => grow;
        public float Move => move;
        /// <summary>一次下落里，走完第几步时过了多久。一步走一行。</summary>
        public float Fall(int steps) => fall * Mathf.Sqrt(steps);
    }
}
