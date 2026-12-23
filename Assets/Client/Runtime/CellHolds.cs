using System.Collections.Generic;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 哪些格子还被动画或特效占着。下落的棋子要等自己经过的格子都空出来才动，别的列不受影响。
    /// 只影响播放的先后，不影响核心算出的结果。
    /// </summary>
    public sealed class CellHolds
    {
        readonly Board board;
        readonly float[] until;
        // 每一列里离得最近的、下面那个正要下落的棋子：从第几行开始，什么时候动。
        readonly int[] belowRow;
        readonly float[] belowStart;

        public CellHolds(Board board)
        {
            this.board = board;
            until = new float[board.CellCount];
            belowRow = new int[board.Width];
            belowStart = new float[board.Width];
        }

        /// <summary>全部格子最晚什么时候空出来。</summary>
        public float Last { get; private set; }

        public void Hold(int cell, float untilTime)
        {
            until[cell] = Mathf.Max(until[cell], untilTime);
            Last = Mathf.Max(Last, untilTime);
        }

        /// <summary>接下来要问新的一批下落。</summary>
        public void BeginFalls()
        {
            for (int x = 0; x < belowRow.Length; x++) belowRow[x] = int.MaxValue;
        }

        /// <summary>这次下落最早什么时候能动。同一列里要从下往上问，核心给出的就是这个先后。</summary>
        public float StartOf(in GameEvent fall)
        {
            int x = board.X(fall.To), to = board.Y(fall.To);
            int from = fall.Kind == EventKind.Fell ? board.Y(fall.From) : fall.From;   // 新补充的从棋盘上面进来，是负数
            float start = 0f;
            for (int y = Mathf.Max(from, 0); y <= to; y++) start = Mathf.Max(start, until[board.Cell(x, y)]);
            if (to >= belowRow[x]) start = Mathf.Max(start, belowStart[x]);   // 下面那个还没让开，不能先掉到它身上
            belowRow[x] = from;
            belowStart[x] = start;
            return start;
        }
    }
}
