using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 哪些格子还被动画或特效占着。下落的棋子要等自己经过的格子都空出来才动，没有关系的不受影响。
    /// 只影响播放的先后，不影响核心算出的结果。
    /// </summary>
    public sealed class CellHolds
    {
        readonly float[] until;

        public CellHolds(int cells) { until = new float[cells]; }

        /// <summary>全部格子最晚什么时候空出来。</summary>
        public float Last { get; private set; }

        public void Hold(int cell, float untilTime)
        {
            until[cell] = Mathf.Max(until[cell], untilTime);
            Last = Mathf.Max(Last, untilTime);
        }

        /// <summary>这一格什么时候空出来。</summary>
        public float Until(int cell) => until[cell];
    }
}
