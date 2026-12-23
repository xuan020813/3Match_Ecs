using System;
using System.Collections.Generic;

namespace Match3.Ecs
{
    /// <summary>按发生的先后记下事件，给画面照着播放。地方重复使用，不为每一步新建。</summary>
    public sealed class EventLog<T> : IReadOnlyList<T> where T : struct
    {
        T[] items = new T[256];

        public int Count { get; private set; }

        public T this[int index] => index >= 0 && index < Count ? items[index] : throw new ArgumentOutOfRangeException(nameof(index));

        public void Add(in T item)
        {
            if (Count == items.Length) Array.Resize(ref items, Count * 2);
            items[Count++] = item;
        }

        public void Clear() => Count = 0;

        public IEnumerator<T> GetEnumerator()
        {
            for (int i = 0; i < Count; i++) yield return items[i];
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
