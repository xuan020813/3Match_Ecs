using System;
using System.Collections.Generic;

namespace Match3.Client
{
    /// <summary>排好了时间的事。同一时刻的，先排的先做。</summary>
    sealed class Agenda
    {
        readonly List<(float At, Action<float> Act)> entries = new List<(float, Action<float>)>();
        int done;

        public bool Empty => entries.Count == 0;

        /// <param name="act">参数是原定的时间。每帧才看一次，真正做的时候可能已经晚了一点。</param>
        public void Add(float at, Action<float> act)
        {
            int place = entries.Count;
            while (place > done && entries[place - 1].At > at) place--;
            entries.Insert(place, (at, act));
        }

        /// <summary>到 <paramref name="now"/> 为止，下一件该做的事；没有就返回 false。</summary>
        public bool TryTake(float now, out float at, out Action<float> act)
        {
            (at, act) = done < entries.Count ? entries[done] : default;
            if (act == null || at > now) return false;
            if (++done == entries.Count) Clear();
            return true;
        }

        public void Clear()
        {
            entries.Clear();
            done = 0;
        }
    }
}
