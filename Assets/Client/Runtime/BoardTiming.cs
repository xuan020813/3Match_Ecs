using System;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 棋盘移动棋子的快慢，单位都是秒；还有哪些事要等整个棋盘。动画和特效的快慢在各棋子的预制体上。
    /// <para>怎么等只影响播放的先后，不影响核心算出的结果。改了从下一步起就生效。</para>
    /// </summary>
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
        [Tooltip("洗牌时，全部棋子一起滑到新的格子用多久，远近都一样")]
        [SerializeField, Min(0.01f)] float shuffle = 1f;

        [Tooltip("胜利秀里、买步送棋子时，换好一颗，隔多久换下一颗；都换好了也隔这么久才引爆")]
        [SerializeField, Min(0f)] float reward = 0.1f;

        [Header("要不要等整个棋盘")]
        [Tooltip("下落。勾上：等这一轮全部打完，包括飞得最远的无人机。不勾：只等自己和要经过的格子，哪一列打完了哪一列先掉")]
        [SerializeField] bool fallsWaitForAll = false;
        [Tooltip("落下来以后的下一轮。勾上：等全部棋子落稳。不勾：要打的那几颗落稳了就打，别处可以还在掉")]
        [SerializeField] bool roundsWaitForAll = false;
        [Tooltip("说不出是哪一颗引起的，例如传送带、蔓延，回合结束时的回血、换色、重新藏。勾上：等前面的全部打完。不勾：只等它自己、要去的格子，和核心记录里排在它前面的那一件")]
        [SerializeField] bool othersWaitForAll = false;

        public float Swap => swap;
        public float Merge => merge;
        public float Shrink => shrink;
        public float Spread => spread;
        public float Release => release;
        public float ReleaseHeight => releaseHeight;
        public float Grow => grow;
        public float Move => move;
        public float Shuffle => shuffle;
        public float Reward => reward;
        public bool FallsWaitForAll => fallsWaitForAll;
        public bool RoundsWaitForAll => roundsWaitForAll;
        public bool OthersWaitForAll => othersWaitForAll;
        /// <summary>一次下落里，走完第几步时过了多久。一步走一行。</summary>
        public float Fall(int steps) => fall * Mathf.Sqrt(steps);
    }
}
