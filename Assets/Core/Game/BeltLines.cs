using System.Collections.Generic;

namespace Match3.Game
{
    /// <summary>一格上的传送。没有的就是 default。</summary>
    public readonly struct BeltCell
    {
        public BeltCell(PieceRef only, int group, Directions direction) { Only = only; Group = group; Direction = direction; }

        public readonly PieceRef Only;
        /// <summary>组号，0 是没有写。</summary>
        public readonly int Group;
        public readonly Directions Direction;

        public bool Exists => Direction != Directions.None;
        public bool Joins(BeltCell other) => other.Exists && other.Group == Group && other.Only.Index == Only.Index;
    }

    /// <summary>
    /// 哪几格传送连成一条：每一格接到它朝着的那一格，那里也要有传送，组号和「只送哪种棋子」都一样。不用是同一种棋子。
    /// 读关卡和送的时候都来问，所以认法一样。
    /// </summary>
    public static class BeltLines
    {
        /// <param name="belts">每格一个。</param>
        /// <param name="broken">连不成一条的，每一段的第一格写在这里：有一格同时有两格接进来，或者写了同一个组号却没有全部连在一起。</param>
        /// <returns>连好了的每一条，从头到尾经过的格子。首尾相接的，从哪一格开始都一样。</returns>
        public static List<List<int>> Find(BeltCell[] belts, int width, List<int> broken = null)
        {
            int[] next = new int[belts.Length], before = new int[belts.Length], feeds = new int[belts.Length];
            for (int cell = 0; cell < belts.Length; cell++) before[cell] = -1;
            for (int cell = 0; cell < belts.Length; cell++)
            {
                next[cell] = NextOf(belts, width, cell);
                if (next[cell] < 0) continue;
                before[next[cell]] = cell;
                feeds[next[cell]]++;
            }

            var lines = new List<List<int>>();
            var seen = new bool[belts.Length];
            for (int cell = 0; cell < belts.Length; cell++)
            {
                if (!belts[cell].Exists || seen[cell]) continue;
                int head = cell;
                while (before[head] >= 0 && before[head] != cell) head = before[head];
                var line = new List<int>();
                bool whole = true;
                for (int at = head; at >= 0 && !seen[at]; at = next[at])
                {
                    seen[at] = true;
                    line.Add(at);
                    whole &= next[at] < 0 || feeds[next[at]] == 1;
                }
                if (whole && (belts[cell].Group == 0 || line.Count == CountOf(belts, belts[cell]))) lines.Add(line);
                else broken?.Add(line[0]);
            }
            return lines;
        }

        /// <summary>接到哪一格，没有就是 −1。</summary>
        static int NextOf(BeltCell[] belts, int width, int cell)
        {
            int x = cell % width, to = -1;
            switch (belts[cell].Direction)
            {
                case Directions.Up: to = cell - width; break;
                case Directions.Down: to = cell + width; break;
                case Directions.Left: to = x > 0 ? cell - 1 : -1; break;
                case Directions.Right: to = x < width - 1 ? cell + 1 : -1; break;
            }
            return to >= 0 && to < belts.Length && belts[cell].Joins(belts[to]) ? to : -1;
        }

        static int CountOf(BeltCell[] belts, BeltCell like)
        {
            int count = 0;
            foreach (var belt in belts) if (like.Joins(belt)) count++;
            return count;
        }
    }
}
