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

        /// <summary>改掉已经记下的一件：做到一半就要先占住先后，做完才知道结果的，用它补上。</summary>
        public void Replace(int index, in T item)
        {
            if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
            items[index] = item;
        }

        public void Clear() => Count = 0;

        /// <summary>只留下最前面的几件。</summary>
        public void KeepFirst(int count)
        {
            if (count < 0 || count > Count) throw new ArgumentOutOfRangeException(nameof(count));
            Count = count;
        }

        public IEnumerator<T> GetEnumerator()
        {
            for (int i = 0; i < Count; i++) yield return items[i];
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
